using Confectory.Core;
using System.Text.Json.Nodes;

namespace Confectory.Headless.Legacy;

// Shared declaration admission rules. The caller supplies bounded, observed bytes.
internal sealed record DeclarationInventory(string ProjectFile, string Name,
    IReadOnlyList<string> ObjectIds, IReadOnlyList<string> SchemaIds, ObservedBlueprint? Blueprint)
{
    public static DeclarationInventory Read(string root, string selectedFile, Func<string, byte[]> observe, string? implementationId = null, string? cell = null)
    {
        string selected = Path.GetFullPath(selectedFile);
        string projectFile = Path.GetRelativePath(root, selected).Replace(Path.DirectorySeparatorChar, '/');
        _ = OwnedRelative("", projectFile, ".cproj");

        var project = ReadManifest(projectFile, "project");
        var schemaIds = new HashSet<string>(StringComparer.Ordinal);
        var manifests = new List<(string File, Manifest Value)> { (projectFile, project) };
        foreach (var (name, locator) in project.Registry)
        {
            string path = OwnedRelative(DirectoryPart(projectFile), locator.Path, ".cpack");
            var pack = ReadManifest(path, "pack");
            if (pack.Namespace != name)
                throw new InvalidDataException("Pack namespace does not match its local registration");
            manifests.Add((path, pack));
        }

        var executable = new List<(Element Element, string Text)>();
        foreach (var (file, manifest) in manifests)
        {
            foreach (var (name, locator) in manifest.Elements)
            {
                bool selectedExecutable = implementationId is not null && file == projectFile &&
                    locator.Kind is "function" or "implementation";
                if (locator.Kind is not ("schema" or "object") && !selectedExecutable)
                    throw new InvalidDataException(implementationId is null ? "Import supports schema and object declarations only" :
                        "Unsupported declaration in selected Blueprint import scope");
                string path = OwnedRelative(DirectoryPart(file), locator.Path, ".celem");
                string text = LegacyRead.Decode(observe(path));
                var declaration = new Parser(text, path).ParseElement();
                if (declaration.Kind != locator.Kind || declaration.Id != manifest.Namespace + "::" + name)
                    throw new InvalidDataException("Declaration does not match its local registration");
                if (selectedExecutable) { executable.Add((declaration, text)); continue; }
                if (declaration.Bodies.Count != 0 || declaration.Tool is not null || declaration.Imports.Count != 0)
                    throw new InvalidDataException("Executable declaration inputs are outside the import scope");
                if (locator.Kind == "schema") schemaIds.Add(declaration.Id);
            }
        }
        ObservedBlueprint? blueprint = null;
        if (implementationId is not null)
        {
            if (cell is null || executable.Count != 2)
                throw new InvalidDataException("Select one project-local function and implementation");
            var selectedBody = executable.SingleOrDefault(row => row.Element.Kind == "implementation" && row.Element.Id == implementationId);
            var feature = executable.SingleOrDefault(row => row.Element.Kind == "function");
            if (selectedBody.Element is null || feature.Element is null ||
                selectedBody.Element.Bodies.Count != 1 ||
                !selectedBody.Element.Bodies.TryGetValue("common", out var body) || body.SourceKind != "blueprint")
                throw new InvalidDataException("Selected direct common Blueprint required");
            string graphPath = BlueprintPath(DirectoryPart(projectFile), body.Path);
            byte[] graphBytes = observe(graphPath);
            var graph = ObservedBlueprint.ParseObject(graphBytes);
            var sources = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var entry in BlueprintTree.Nodes(graph).Where(item => item.Node["kind"]?.ToString() == "code"))
            {
                string file = entry.Node["implementation"]?.GetValue<string>() ??
                    throw new InvalidDataException("Missing authored node record");
                if (!file.EndsWith(".node.json", StringComparison.Ordinal))
                    throw new InvalidDataException("Expected authored node record");
                sources.Add(entry.Key, observe(BlueprintPath(DirectoryPart(graphPath), file)));
            }
            blueprint = new(implementationId, cell, feature.Text, selectedBody.Text, graphBytes, sources);
            blueprint.Verify();
        }
        return new(projectFile, string.IsNullOrWhiteSpace(project.Description) ? project.Namespace : project.Description,
            manifests.SelectMany(pair => pair.Value.Elements.Where(item => item.Value.Kind == "object")
                .Select(item => pair.Value.Namespace + "::" + item.Key)).Order(StringComparer.Ordinal).ToArray(),
            schemaIds.Order(StringComparer.Ordinal).ToArray(), blueprint);

        Manifest ReadManifest(string file, string kind)
        {
            var manifest = new Parser(LegacyRead.Decode(observe(file)), file).ParseManifest();
            if (manifest.Kind != kind)
                throw new InvalidDataException($"Expected {kind} manifest");
            if (manifest.Entry is not null || manifest.Targets.Count != 0 || manifest.Always.Count != 0 || manifest.SupportsStandalone)
                throw new InvalidDataException("Standalone, entry, always and target declarations are outside the import scope");
            return manifest;
        }
    }

    public Dictionary<string,LoadedObject> ProjectObjects(LegacyLoadedProject loaded)
    {
        var objects = new Dictionary<string,LoadedObject>(StringComparer.Ordinal);
        foreach (string id in ObjectIds)
        {
            var value = loaded.ReadObject(id);
            // ReadObject already validates the complete native schema. The
            // object-reference reader is for object references only, not
            // function-implementation data that uses the same datum token.
            foreach (var field in value.Fields.Where(f => f.Kind=="reference"&&f.Reference is not null))
                _ = loaded.ReadReference(id, field.Name);
            objects.Add(id, value);
        }
        return objects;
    }

    internal static string DirectoryPart(string path) => Path.GetDirectoryName(path) ?? "";

    internal static string BlueprintPath(string parent, string path)
    {
        string relative = OwnedRelative(parent, path, ".json");
        if (relative.Split(Path.DirectorySeparatorChar).Any(part =>
            string.Equals(part, ".confectory", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Blueprint source must be outside editor metadata");
        return relative;
    }

    internal static string OwnedRelative(string parent, string path, string extension)
    {
        if (Path.IsPathRooted(path) || path.Contains('\\') ||
            path.Split('/').Any(part => part.Length == 0 || part is ".." or "." ||
                (OperatingSystem.IsWindows() && !WindowsComponent(part))) ||
            !string.Equals(Path.GetExtension(path), extension, StringComparison.Ordinal))
            throw new InvalidDataException($"Expected an in-root relative {extension} path without traversal");
        return Path.Combine(parent, path);
    }

    internal static bool WindowsComponent(string component)
    {
        if (component.Any(c => c < 32 || "<>:\"|?*".Contains(c)) ||
            component.EndsWith('.') || component.EndsWith(' ')) return false;
        string stem = component.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is not ("CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") &&
            !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
                stem.StartsWith("LPT", StringComparison.Ordinal)) && "0123456789¹²³".Contains(stem[3]));
    }
}
