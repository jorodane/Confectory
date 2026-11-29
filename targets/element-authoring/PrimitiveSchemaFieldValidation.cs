using Confectory.Core;
using System.Text;
using System.Text.Json.Nodes;

// A single primitive schema field can be confirmed from source metadata
// when no generated native contract or authored Blueprint consumes the change.
internal static class PrimitiveSchemaFieldValidation
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    internal static JsonObject Check(string project, string id, string relative, string baseline, string after, string requestedTarget, Func<Element, string> format)
    {
        static JsonObject Ineligible() => new() { ["eligible"] = false };
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        project = Path.GetFullPath(project);
        string root = Path.GetDirectoryName(project)!;
        string schemaPath = Path.GetFullPath(Path.Combine(root, relative));
        var observed = new Dictionary<string, byte[]>(comparer);
        long totalBytes = 0;

        string Lexical(string path)
        {
            if (!string.Equals(PackPaths.Resolve(path), path, comparison))
                throw new ArgumentException("Schema proof requires lexical sources");
            for (FileSystemInfo? part = new FileInfo(path); part is not null; part = part is FileInfo file ? file.Directory : ((DirectoryInfo)part).Parent)
                if (part.LinkTarget is not null) throw new ArgumentException("Linked schema proof source");
            return path;
        }

        byte[] Observe(string path)
        {
            if (observed.TryGetValue(path, out var known)) return known;
            var file = new FileInfo(Lexical(path));
            if (!file.Exists || file.Length > 1048576 || observed.Count >= 1000) throw new ArgumentException("Schema proof source budget");
            byte[] bytes = File.ReadAllBytes(path);
            totalBytes += bytes.Length;
            if (bytes.Length > 1048576 || totalBytes > 16 * 1048576) throw new ArgumentException("Schema proof byte budget");
            observed.Add(path, bytes);
            return bytes;
        }

        static string Text(byte[] bytes)
        {
            var span = bytes.AsSpan();
            return StrictUtf8.GetString(span.StartsWith("\uFEFF"u8) ? span[3..] : span);
        }

        try
        {
            if (Path.IsPathRooted(relative) || !schemaPath.StartsWith(root + Path.DirectorySeparatorChar, comparison)) return Ineligible();
            var manifest = new Parser(Text(Observe(project)), project).ParseManifest();
            string prefix = manifest.Namespace + "::";
            if (manifest.Kind != "project" || !manifest.Targets.ContainsKey(requestedTarget) || !id.StartsWith(prefix, StringComparison.Ordinal) ||
                !manifest.Elements.TryGetValue(id[prefix.Length..], out var locator) || locator.Kind != "schema" || locator.Path != relative)
                return Ineligible();

            byte[] original = Observe(schemaPath);
            if (JsonData.HashBytes(original) != baseline) return Ineligible();
            byte[] proposed = StrictUtf8.GetBytes(after);
            if (proposed.Length > 1048576) return Ineligible();

            var before = new Parser(Text(original), schemaPath).ParseElement();
            var next = new Parser(after, schemaPath).ParseElement();
            if (before.Id != id || next.Id != id || before.Kind != "schema" || next.Kind != "schema" ||
                before.Parent is not null || next.Parent is not null || before.Contains.Count != 0 || next.Contains.Count != 0)
                return Ineligible();

            var added = next.Fields.Keys.Except(before.Fields.Keys, StringComparer.Ordinal).ToArray();
            var removed = before.Fields.Keys.Except(next.Fields.Keys, StringComparer.Ordinal).ToArray();
            if (added.Length + removed.Length != 1) return Ineligible();
            bool removing = removed.Length != 0;
            string changedField = removing ? removed[0] : added[0];
            var fields = removing ? before.Fields : next.Fields;
            if (fields[changedField] is not { Kind: "general", Cardinality: "single" }) return Ineligible();
            fields.Remove(changedField);
            foreach (var element in new[] { before, next })
            {
                element.Values.Remove(InformationDefaults.Prefix + changedField);
                element.Values.Remove("editorFieldName_" + changedField);
                element.Values.Remove("editorFieldIcon_" + changedField);
            }
            // The first editor default may introduce the format marker.
            if (!before.Values.ContainsKey(InformationDefaults.Marker) && added.Length == 1)
                next.Values.Remove(InformationDefaults.Marker);
            if (format(before) != format(next)) return Ineligible();

            var stats = new BuildStatistics();
            var registry = new Registry(project, new Documents("", stats, path =>
                string.Equals(path, schemaPath, comparison) ? proposed : Observe(path)), stats);
            foreach (var registration in manifest.Registry.Values)
                Lexical(Path.GetFullPath(Path.Combine(root, registration.Path)));

            foreach (var (target, targetReference) in manifest.Targets)
            {
                // An extension target can make its own use of schema metadata.
                if (targetReference.Id is not ("Confectory.Build.DotNet::Linux" or "Confectory.Build.DotNet::Portable"))
                    return Ineligible();
                var platform = registry.Effective(registry.Get(targetReference.Id, "buildtarget",
                    manifest.Namespace + "::<project>", targetReference.Loc).Id);
                if (platform.Tool != "bin/Release/net10.0/Confectory.Build.DotNet.dll") return Ineligible();
                RegistryValidation.Validate(registry, target);
                var plan = new Planner(registry, target).Plan();
                // Removal from reachable data could change an authored runtime lookup.
                if (removing && plan.Reached.Contains(id)) return Ineligible();
            }

            foreach (var (ns, pack) in registry.Packs)
            foreach (var (local, declaration) in pack.Elements)
            {
                string directory = Path.GetDirectoryName(registry.Paths[ns])!;
                Lexical(Path.GetFullPath(Path.Combine(directory, declaration.Path)));
                var declarationId = ns + "::" + local;
                if (registry.Get(declarationId).Parent == id) return Ineligible();
                var element = registry.Effective(declarationId);
                foreach (var body in element.Bodies.Values)
                {
                    if (body.SourceKind != "csharp") return Ineligible();
                    string bodyRoot = Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!;
                    string bodyPath = Path.GetFullPath(Path.Combine(bodyRoot, body.Path));
                    if (!string.Equals(PackPaths.Owned(bodyRoot, body.Path), bodyPath, comparison)) return Ineligible();
                    string source = Text(Observe(bodyPath));
                    if (removing && source.Contains(changedField, StringComparison.Ordinal)) return Ineligible();
                }
                if (element.Signature is null) continue;
                foreach (string type in InformationStructs.SignatureTypes(element.Signature))
                    if (InformationStructs.ResolveAll(registry, type, element.Id).Any(contract => contract.Id == id))
                        return Ineligible();
            }

            return new JsonObject
            {
                ["eligible"] = true,
                ["pagedReadProof"] = observed.Count > 235,
                ["checks"] = new JsonArray(new JsonObject { ["path"] = relative, ["hash"] = baseline }),
                ["reads"] = new JsonArray(observed.Where(row => !string.Equals(row.Key, schemaPath, comparison))
                    .Select(row => (JsonNode)new JsonObject { ["path"] = row.Key, ["hash"] = JsonData.HashBytes(row.Value) }).ToArray())
            };
        }
        catch (Exception error) when (error is BuildError or ArgumentException or IOException or UnauthorizedAccessException or
                                      InvalidOperationException or System.Text.Json.JsonException or KeyNotFoundException)
        {
            return Ineligible();
        }
    }
}
