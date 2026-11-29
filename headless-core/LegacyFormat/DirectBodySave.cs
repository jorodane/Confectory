using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record DirectBodySnapshot(string Implementation, string BodyTarget, string Text, string Revision, string BodyHash, bool HasBom);
public sealed record DirectBodySaveResult(bool Changed, DirectBodySnapshot Body);

// Existing C# source text only; neither compilation nor activation belongs here.
public static class DirectBodySave
{

    public static DirectBodySnapshot Inspect(string source, string implementation, string bodyTarget)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct body Save is Linux-only");
        return Observe(source, implementation, bodyTarget).Snapshot;
    }

    public static DirectBodySaveResult Save(string source, string implementation, string bodyTarget, string text, string expectedRevision)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct body Save is Linux-only");
        var result = DirectTextFileTransaction.Save(source, expectedRevision,
            manifest => { if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException(); return Observe(manifest, implementation, bodyTarget); }, original =>
            {
                if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
                if (text.StartsWith('\uFEFF') || text.Contains('\0')) throw new ArgumentException("Submit body text without BOM or NUL");
                return LegacyRead.Encode(text, original.Snapshot.HasBom);
            });
        return new(result.Changed, result.Snapshot);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static DirectTextFileTransaction.Observation<DirectBodySnapshot> Observe(string source, string implementation, string bodyTarget)
    {
        string manifest = Path.GetFullPath(source);
        if (PackPaths.Resolve(manifest) != manifest) throw new IOException("Project manifest may not be linked");
        var read = new LegacyRead(manifest, null, LinuxSourceFiles.ReadSnapshot);
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required");
        if (PackPaths.Namespace(implementation) != registry.Project.Namespace) throw new InvalidOperationException("Foreign body is read-only");
        var element = registry.Get(implementation, "implementation");
        if (!element.Bodies.TryGetValue(bodyTarget, out var body) || body.SourceKind != "csharp" || body.Origin != implementation)
            throw new InvalidOperationException("Explicit directly declared C# body variant required; no target fallback");
        string PathOf(Body b) => PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(b.Origin)])!, b.Path, b.Loc);
        string path = PathOf(body), root = Path.GetDirectoryName(manifest)!;
        string lexical = Path.GetFullPath(Path.Combine(root, body.Path));
        string relative = Path.GetRelativePath(root, lexical);
        if (Path.IsPathRooted(body.Path) || relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) ||
            relative.StartsWith(".confectory/", StringComparison.Ordinal) || !lexical.EndsWith(".csbody", StringComparison.Ordinal) ||
            path != lexical || PackPaths.Resolve(lexical) != lexical)
            throw new IOException("Existing unlinked project-owned .csbody required");
        if (read.Snapshot.Elements.Any(e => e.Path == path) || read.Snapshot.Packs.Any(p => p.Path == path))
            throw new IOException("Body aliases a registered declaration");

        int uses = 0;
        foreach (var row in read.Snapshot.Elements.Where(e => e.Declaration.Kind == "implementation"))
        {
            foreach (var selected in registry.Effective(row.Declaration.Id).Bodies.Values)
                if (PathOf(selected) == path) uses++;
            foreach (var graph in row.Declaration.Bodies.Values.Where(b => b.SourceKind == "blueprint"))
            {
                string graphPath = PathOf(graph);
                try { _ = File.GetAttributes(graphPath); }
                catch (FileNotFoundException) { continue; }
                catch (DirectoryNotFoundException) { continue; }
                var document = JsonNode.Parse(read.Read(graphPath))?.AsObject() ?? throw new InvalidDataException("Cannot prove graph source ownership");
                foreach (var node in BlueprintTree.Nodes(document))
                    if (node.Node["kind"]?.ToString() == "code" && node.Node["implementation"] is JsonValue f &&
                        PackPaths.Owned(Path.GetDirectoryName(graphPath)!, f.GetValue<string>()) == path)
                        throw new IOException("Body aliases a Blueprint node record");
            }
        }
        if (uses != 1) throw new IOException("Body is shared by multiple effective implementation variants");
        var fact = LinuxSourceFiles.Capture(path);
        string text = LegacyRead.Decode(fact.Bytes), hash = JsonData.HashBytes(fact.Bytes);
        if (text.Contains('\0')) throw new InvalidDataException("Body contains NUL");
        read.VerifySources();
        string revision = JsonData.Digest(new { declarations = read.Snapshot.Revision, implementation, bodyTarget, path, hash });
        return new(path, fact, new(implementation, bodyTarget, text, revision, hash, LegacyRead.HasBom(fact.Bytes)), revision, read.Snapshot.Revision);
    }
}
