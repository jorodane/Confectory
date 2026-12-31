using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record DirectNodeSnapshot(string Implementation, string BodyTarget, string Node, string Text, string Revision, string RecordHash);
public sealed record DirectNodeSaveResult(bool Changed, DirectNodeSnapshot Node);

// Source text only. Definition hashes, nodes, graph topology and artifacts
// are never written by this command.
public static class DirectNodeSave
{
    public static DirectNodeSnapshot Inspect(string source, string implementation, string bodyTarget, string node)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct node Save is Linux-only");
        return Observe(source, implementation, bodyTarget, node).Snapshot;
    }

    public static DirectNodeSaveResult Save(string source, string implementation, string bodyTarget, string node, string text, string expectedRevision)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct node Save is Linux-only");
        var result = DirectTextFileTransaction.Save(source, expectedRevision,
            manifest => { if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException(); return Observe(manifest, implementation, bodyTarget, node); }, original =>
            {
                if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
                return ReplaceSource(original.Fact.Bytes, text);
            });
        return new(result.Changed, result.Snapshot);
    }

    internal static byte[] ReplaceSource(byte[] bytes, string text)
        => ReplaceRegion(bytes, "source", text, false);

    // Overlay reconstruction only: the legacy direct-file command retains
    // its original strict four-property envelope.
    internal static byte[] ReplaceRegion(byte[] bytes, string region, string text, bool allowHelpers = true)
    {
        if (text.Contains('\0')) throw new ArgumentException("Node text may not contain NUL");
        _ = new UTF8Encoding(false, true).GetBytes(text);
        var literal = RegionLiteral(bytes, region, allowHelpers);
        if (literal.Text == text) return bytes;
        byte[] encoded = JsonSerializer.SerializeToUtf8Bytes(text);
        byte[] candidate = [.. bytes.AsSpan(0, literal.Start), .. encoded, .. bytes.AsSpan(literal.End)];
        if (RegionLiteral(candidate, region, allowHelpers).Text != text)
            throw new InvalidDataException("Candidate node text does not round-trip");
        return candidate;
    }

    // Strict JSON envelope and exact byte offsets. Never reserialize the
    // surrounding record, including escaped property names and formatting.
    internal static (int Start, int End, string Text) SourceLiteral(byte[] bytes)
        => RegionLiteral(bytes, "source", false);

    internal static (int Start, int End, string Text) RegionLiteral(byte[] bytes, string region, bool allowHelpers = true)
    {
        if (region != "source" && !(allowHelpers && region == "helpers"))
            throw new ArgumentException("Known authored region required");
        _ = new UTF8Encoding(false, true).GetString(bytes);
        var reader = new Utf8JsonReader(bytes);
        if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
            throw new InvalidDataException("Node record object required");
        var names = new HashSet<string>(StringComparer.Ordinal);
        (int Start, int End, string Text)? source = null;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
        {
            if (reader.TokenType != JsonTokenType.PropertyName)
                throw new InvalidDataException("Node record property required");
            string name = reader.GetString()!;
            if (!names.Add(name) || (name is not ("schema" or "node" or "definitionHash" or "source") && !(allowHelpers && name == "helpers")))
                throw new InvalidDataException("Unique known node record properties required");
            if (!reader.Read()) throw new InvalidDataException("Node record value required");
            if (name == "schema")
            {
                if (reader.TokenType != JsonTokenType.Number || !reader.TryGetInt32(out int schema) || schema != 1)
                    throw new InvalidDataException("Node record schema 1 required");
            }
            else
            {
                if (reader.TokenType != JsonTokenType.String) throw new InvalidDataException("Node record string required");
                string text = reader.GetString()!;
                if (name == region) source = (checked((int)reader.TokenStartIndex), checked((int)reader.BytesConsumed), text);
            }
        }
        if (reader.TokenType != JsonTokenType.EndObject || reader.Read() || !names.IsSupersetOf(new[]{"schema","node","definitionHash","source"}) || source is null)
            throw new InvalidDataException("Complete single node record required");
        return source.Value;
    }

    private static void RequireUniqueProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate graph property");
                RequireUniqueProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RequireUniqueProperties(item);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static DirectTextFileTransaction.Observation<DirectNodeSnapshot> Observe(string source, string implementation, string bodyTarget, string node)
    {
        string manifest = Path.GetFullPath(source);
        if (PackPaths.Resolve(manifest) != manifest) throw new IOException("Project manifest may not be linked");
        var read = new LegacyRead(manifest, null, LinuxSourceFiles.ReadSnapshot);
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required");
        if (PackPaths.Namespace(implementation) != registry.Project.Namespace)
            throw new InvalidOperationException("Foreign node source is read-only");
        var element = registry.Get(implementation, "implementation");
        if (element.Parent is not null || !element.Bodies.TryGetValue(bodyTarget, out var body) ||
            body.SourceKind != "blueprint" || body.Origin != implementation)
            throw new InvalidOperationException("Explicit directly declared Blueprint body variant required");
        string graphPath = PackPaths.Owned(Path.GetDirectoryName(manifest)!, body.Path, body.Loc);
        byte[] graphBytes = read.Read(graphPath);
        using (var doc = JsonDocument.Parse(graphBytes)) RequireUniqueProperties(doc.RootElement);
        var graph = JsonNode.Parse(graphBytes)?.AsObject() ?? throw new InvalidDataException("Graph object required");
        var item = BlueprintTree.Nodes(graph).SingleOrDefault(e => e.Key == node);
        if (item is null || item.Node["kind"]?.ToString() != "code" || item.Node["implementation"] is not JsonValue file)
            throw new InvalidOperationException("Existing authored node ID required");
        string path = PackPaths.Owned(Path.GetDirectoryName(graphPath)!, file.GetValue<string>());
        var fact = LinuxSourceFiles.Capture(path);
        var literal = SourceLiteral(fact.Bytes);
        var records = SharedBlueprint.ReadOwnedNodes(read, element, body, graphPath, graph);
        if (!read.Read(path).AsSpan().SequenceEqual(fact.Bytes))
            throw new IOException("Node source changed during observation");

        // Pure definition processing, not source assembly or compilation.
        // The graph's current typed node definition must still match the record.
        var contracts = new JsonObject();
        foreach (var imported in element.Imports.Values)
            contracts[imported.Id] = LegacyRead.Decode(read.Read(read.ElementPath(imported.Id)));
        var definitions = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintNodes", ["graph"] = graph,
            ["featureSource"] = LegacyRead.Decode(read.Read(read.ElementPath(element.Function!))),
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(element),
            ["bodyTarget"] = bodyTarget, ["featureContracts"] = contracts,
            ["propertyContracts"] = RuntimeObjectContracts.ForGraph(registry, implementation, graph)
        });
        if (definitions["state"]?.ToString() != "node-definitions")
            throw new InvalidOperationException("Current Blueprint definition is unsupported: " + definitions.ToJsonString());
        var definition = definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray() ?? new JsonArray())
            .SingleOrDefault(n => n?["id"]?.ToString() == node);
        if (definition is null || definition["definitionHash"]?.ToString() != records[node]?["definitionHash"]?.ToString())
            throw new InvalidOperationException("Stale node definition; text retained");
        read.VerifySources();
        string boundary = read.ObservedDigestExcept(path);
        string hash = JsonData.HashBytes(fact.Bytes);
        string revision = JsonData.Digest(new { boundary, implementation, bodyTarget, node, path, hash });
        return new(path, fact, new(implementation, bodyTarget, node, literal.Text, revision, hash), revision, boundary);
    }
}
