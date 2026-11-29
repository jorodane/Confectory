using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record DirectBodySnapshot(string Implementation, string BodyTarget, string Text, string Revision, string BodyHash, bool HasBom);
public sealed record DirectBodySaveResult(bool Changed, DirectBodySnapshot Body);

// Existing C# source text only; neither compilation nor activation belongs here.
public static class DirectBodySave
{
    private sealed record Observation(LegacyRead Read, string Path, LinuxSourceFiles.Fact Fact, DirectBodySnapshot Snapshot);

    public static DirectBodySnapshot Inspect(string source, string implementation, string bodyTarget)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct body Save is Linux-only");
        return Observe(source, implementation, bodyTarget).Snapshot;
    }

    public static DirectBodySaveResult Save(string source, string implementation, string bodyTarget, string text, string expectedRevision)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Direct body Save is Linux-only");
        string manifest = Path.GetFullPath(source);
        string root = Path.GetDirectoryName(manifest)!;
        LinuxSourceFiles.RequireDirectories(root);
        if (PackPaths.Resolve(manifest) != manifest) throw new IOException("Project manifest may not be linked");
        string metadata = Path.Combine(root, ".confectory");
        if (new DirectoryInfo(metadata).LinkTarget is not null) throw new IOException("Source lease directory may not be linked");
        Directory.CreateDirectory(metadata);
        LinuxSourceFiles.RequireDirectories(metadata);
        string leasePath = Path.Combine(metadata, "source-transaction.lock");
        using var lease = LinuxSourceFiles.AcquireLease(leasePath);
        var original = Observe(manifest, implementation, bodyTarget);
        if (original.Snapshot.Revision != expectedRevision) throw new InvalidOperationException("Stale body source revision; text retained");
        // A leading BOM belongs to the original encoding, not submitted text.
        if (text.StartsWith('\uFEFF') || text.Contains('\0')) throw new ArgumentException("Submit body text without BOM or NUL");
        byte[] bytes = LegacyRead.Encode(text, original.Snapshot.HasBom);
        if (bytes.Length > 4 * 1024 * 1024) throw new ArgumentException("Body exceeds direct Save byte budget");
        void CheckCurrent()
        {
            LinuxSourceFiles.VerifyLease(leasePath, lease);
            var fresh = Observe(manifest, implementation, bodyTarget);
            if (fresh.Path != original.Path || fresh.Snapshot.Revision != expectedRevision ||
                !LinuxSourceFiles.Same(original.Fact, fresh.Fact))
                throw new IOException("Body or declaration changed before Save; text retained");
        }
        if (bytes.AsSpan().SequenceEqual(original.Fact.Bytes))
        {
            CheckCurrent();
            return new(false, original.Snapshot);
        }
        string path = original.Path, dir = Path.GetDirectoryName(path)!;
        string temp = Path.Combine(dir, ".headless-body-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false, replaced = false;
        try
        {
            using (var stream = new FileStream(temp, new FileStreamOptions { Access = FileAccess.Write,
                Mode = FileMode.CreateNew, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
            {
                created = true;
                stream.Write(bytes);
                File.SetUnixFileMode(temp, (UnixFileMode)(original.Fact.Stat.Mode & 0x1ff));
                stream.Flush(true);
            }
            var staged = LinuxSourceFiles.Capture(temp);
            if (staged.Stat.Mode != original.Fact.Stat.Mode || staged.Stat.Uid != original.Fact.Stat.Uid ||
                staged.Stat.Gid != original.Fact.Stat.Gid || !staged.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Cannot preserve ordinary body metadata and exact bytes");
            LinuxSourceFiles.FlushDirectory(dir);
            CheckCurrent();
            if (!LinuxSourceFiles.Same(staged, LinuxSourceFiles.Capture(temp))) throw new IOException("Staged body changed");
            LinuxSourceFiles.Replace(temp, path);
            replaced = true;
            LinuxSourceFiles.FlushDirectory(dir);
            var reopened = Observe(manifest, implementation, bodyTarget);
            if (reopened.Path != path || !LinuxSourceFiles.SameIdentity(staged.Stat, reopened.Fact.Stat) ||
                reopened.Fact.Stat.Mode != staged.Stat.Mode || reopened.Fact.Stat.Uid != staged.Stat.Uid ||
                reopened.Fact.Stat.Gid != staged.Stat.Gid || !reopened.Fact.Bytes.AsSpan().SequenceEqual(bytes) ||
                reopened.Read.Snapshot.Revision != original.Read.Snapshot.Revision)
                throw new IOException("Body or declaration changed before acknowledgement");
            return new(true, reopened.Snapshot);
        }
        catch (Exception error) when (replaced)
        {
            throw new DirectSaveOutcomeException("Body was replaced but verification failed; inspect before retrying", error);
        }
        finally { if (created && !replaced && File.Exists(temp)) File.Delete(temp); }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static Observation Observe(string source, string implementation, string bodyTarget)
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
        return new(read, path, fact, new(implementation, bodyTarget, text, revision, hash, LegacyRead.HasBom(fact.Bytes)));
    }
}
