using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record CopyObjectCreateResult(string Project, string Object, string ElementPath, string Revision);

// Original source is read-only. The two new declarations become visible as
// one validated source-copy directory, not as an in-place multi-file commit.
public static class CopyObjectCreate
{
    public static CopyObjectCreateResult Create(string source, string destination, string name, string? schema, string expectedRevision)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Staged object creation is Linux-only");
        string manifest = Path.GetFullPath(source), root = Path.GetDirectoryName(manifest)!;
        string dest = Path.GetFullPath(destination), parent = Path.GetDirectoryName(dest)!;
        LinuxSourceFiles.RequireDirectories(root);
        LinuxSourceFiles.RequireDirectories(parent);
        if (PackPaths.Resolve(manifest) != manifest || PackPaths.Resolve(dest) != dest ||
            Inside(root, dest) || Inside(dest, root) || root == dest)
            throw new IOException("Unlinked disjoint source and new destination required");
        RequireAbsent(dest);
        if (!Regex.IsMatch(name, "^[A-Za-z_][A-Za-z_0-9]*$", RegexOptions.CultureInvariant))
            throw new ArgumentException("Explicit simple local element identifier required");

        var read = new LegacyRead(manifest, null, LinuxSourceFiles.ReadSnapshot);
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required");
        if (read.Snapshot.Revision != expectedRevision) throw new InvalidOperationException("Stale source revision");
        if (registry.Project.Elements.ContainsKey(name)) throw new InvalidOperationException("Element ID already registered");
        string id = registry.Project.Namespace + "::" + name, file = name + ".celem";
        string newSource = $"object {id} {{ " + (schema is null ? "" : $"use schema {schema}; ") + "}\n";
        var probe = new Parser(newSource, "<new-object>").ParseElement();
        if (probe.Id != id || probe.Kind != "object" || probe.Data.Count != 0 ||
            probe.Uses.Count != (schema is null ? 0 : 1) || (schema is not null && probe.Uses[0].Id != schema))
            throw new ArgumentException("Existing object grammar and optional schema required");
        if (schema is not null) _ = registry.Get(schema, "schema", id);
        RegistryValidation.Validate(registry, registry.Project.Targets.Keys.FirstOrDefault() ?? "common");

        // Only portable self-contained source trees: absolute/outside
        // registries and locators would make the copy point back at originals.
        foreach (var pack in read.Snapshot.Packs)
        {
            if (!Inside(root, pack.Path) || pack.Manifest.Registry.Values.Any(r => !PortableRelative(r.Path)) ||
                pack.Manifest.Elements.Values.Any(l => !PortableRelative(l.Path)))
                throw new InvalidOperationException("Self-contained relative source registrations required");
        }
        foreach (var element in read.Snapshot.Elements)
            if (element.Declaration.Bodies.Values.Any(b => !PortableRelative(b.Path)) ||
                element.Declaration.Tool is string tool && !PortableRelative(tool))
                throw new InvalidOperationException("Absolute body/tool locator is outside source-copy scope");

        var original = Capture(root);
        string manifestRelative = Path.GetFileName(manifest);
        if (!original.TryGetValue(manifestRelative, out var manifestBytes) ||
            !manifestBytes.AsSpan().SequenceEqual(read.Original(manifest)))
            throw new IOException("Source manifest changed during snapshot");
        if (original.ContainsKey(file) || Directory.Exists(Path.Combine(root, file)))
            throw new IOException("New object source path already exists");
        foreach (var pack in read.Snapshot.Packs)
            if (!original.TryGetValue(Path.GetRelativePath(root, pack.Path), out var bytes) || JsonData.HashBytes(bytes) != pack.SourceHash)
                throw new IOException("Registered manifest outside copied source inventory");
        foreach (var element in read.Snapshot.Elements)
            if (!original.TryGetValue(Path.GetRelativePath(root, element.Path), out var bytes) || JsonData.HashBytes(bytes) != element.SourceHash)
                throw new IOException("Registered element outside copied source inventory");

        string changedManifest = LegacyDirectDataEdit.InsertStatement(LegacyRead.Decode(manifestBytes),
            $"element {name} object {JsonSerializer.Serialize(file)};");
        byte[] candidateManifest = LegacyRead.Encode(changedManifest, LegacyRead.HasBom(manifestBytes));
        string stage = Path.Combine(parent, "." + Path.GetFileName(dest) + ".headless-create-" + Guid.NewGuid().ToString("N") + ".pending");
        LinuxSourceFiles.CreatePrivateDirectory(stage);
        bool published = false;
        try
        {
            foreach (var pair in original.Where(p => p.Key != manifestRelative))
                WriteNew(Path.Combine(stage, pair.Key), pair.Value);
            WriteNew(Path.Combine(stage, file), LegacyRead.Encode(newSource, false));
            // The new source and all other files precede its registration.
            string stagedManifest = Path.Combine(stage, manifestRelative);
            WriteNew(stagedManifest, candidateManifest);
            var candidate = new LegacyRead(stagedManifest, null, LinuxSourceFiles.ReadSnapshot);
            RegistryValidation.Validate(candidate.Registry!, candidate.Manifest.Targets.Keys.FirstOrDefault() ?? "common");
            if (candidate.Registry!.Get(id, "object").Data.Count != 0 ||
                candidate.Snapshot.Elements.Length != read.Snapshot.Elements.Length + 1)
                throw new InvalidDataException("Candidate scope mismatch");
            VerifyRelocated(read, candidate, root, stage, id, file, candidateManifest);
            var expected = new Dictionary<string, byte[]>(original, StringComparer.Ordinal)
            { [manifestRelative] = candidateManifest, [file] = LegacyRead.Encode(newSource, false) };
            if (!Same(expected, Capture(stage))) throw new IOException("Staged source bytes differ from admitted copy");
            read.VerifySources();
            if (!Same(original, Capture(root))) throw new IOException("Original source changed during copy; no publication");
            foreach (string dir in Directory.GetDirectories(stage, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length))
                LinuxSourceFiles.FlushDirectory(dir);
            LinuxSourceFiles.FlushDirectory(stage);
            LinuxSourceFiles.PublishDirectory(stage, dest);
            published = true;
            LinuxSourceFiles.FlushDirectory(parent);
            string finalManifest = Path.Combine(dest, manifestRelative);
            var reopened = new LegacyRead(finalManifest, null, LinuxSourceFiles.ReadSnapshot);
            RegistryValidation.Validate(reopened.Registry!, reopened.Manifest.Targets.Keys.FirstOrDefault() ?? "common");
            VerifyRelocated(read, reopened, root, dest, id, file, candidateManifest);
            if (!Same(expected, Capture(dest))) throw new IOException("Published source copy changed");
            return new(finalManifest, id, Path.Combine(dest, file), reopened.Snapshot.Revision);
        }
        catch (Exception error) when (published)
        {
            throw new DirectSaveOutcomeException("New copy was published but acknowledgement failed; inspect destination", error);
        }
        finally { if (!published && Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static bool PortableRelative(string path) =>
        !Path.IsPathRooted(path) && !path.Split('/', StringSplitOptions.RemoveEmptyEntries).Contains("..", StringComparer.Ordinal);

    private static void VerifyRelocated(LegacyRead original, LegacyRead copy, string root, string dest,
        string id, string file, byte[] candidateManifest)
    {
        string Relocate(string path) => Path.Combine(dest, Path.GetRelativePath(root, path));
        if (copy.Snapshot.Packs.Length != original.Snapshot.Packs.Length ||
            copy.Snapshot.Elements.Length != original.Snapshot.Elements.Length + 1 ||
            copy.ElementPath(id) != Path.Combine(dest, file))
            throw new IOException("Copied registration inventory differs");
        foreach (var pack in original.Snapshot.Packs)
        {
            var actual = copy.Snapshot.Packs.Single(p => p.Manifest.Namespace == pack.Manifest.Namespace);
            string hash = pack.Path == original.Source ? JsonData.HashBytes(candidateManifest) : pack.SourceHash;
            if (actual.Path != Relocate(pack.Path) || actual.SourceHash != hash)
                throw new IOException("Copied pack resolves outside the staged source tree");
        }
        var elements = copy.Snapshot.Elements.ToDictionary(e => e.Declaration.Id, StringComparer.Ordinal);
        foreach (var element in original.Snapshot.Elements)
            if (copy.ElementPath(element.Declaration.Id) != Relocate(element.Path) ||
                elements[element.Declaration.Id].SourceHash != element.SourceHash)
                throw new IOException("Copied element differs from the original source inventory");
    }

    private static bool Inside(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return relative != "." && relative != ".." && !relative.StartsWith("../", StringComparison.Ordinal) && !Path.IsPathRooted(relative);
    }

    private static void RequireAbsent(string path)
    {
        try { _ = File.GetAttributes(path); }
        catch (FileNotFoundException) { return; }
        catch (DirectoryNotFoundException) { return; }
        throw new IOException("Destination already exists");
    }

    [System.Runtime.Versioning.SupportedOSPlatform("linux")]
    private static Dictionary<string, byte[]> Capture(string root)
    {
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        long total = 0;
        void Visit(string dir)
        {
            LinuxSourceFiles.RequireDirectories(dir);
            foreach (string path in Directory.EnumerateFileSystemEntries(dir))
            {
                string name = Path.GetFileName(path);
                var attributes = File.GetAttributes(path);
                if (name is ".git" or ".confectory" || (attributes & FileAttributes.Directory) != 0 && name is "bin" or "obj") continue;
                if ((attributes & FileAttributes.ReparsePoint) != 0) throw new IOException("Source links are outside copy scope");
                if ((attributes & FileAttributes.Directory) != 0) { Visit(path); continue; }
                if (Path.GetExtension(path).ToLowerInvariant() is ".dll" or ".exe" or ".apk" or ".pdb") continue;
                if (files.Count >= 32768) throw new IOException("Source copy file limit");
                var bytes = LinuxSourceFiles.ReadSnapshot(path);
                total += bytes.Length;
                if (total > 128L * 1024 * 1024) throw new IOException("Source copy byte limit");
                files.Add(Path.GetRelativePath(root, path), bytes);
            }
        }
        Visit(root);
        return files;
    }

    private static bool Same(Dictionary<string,byte[]> a, Dictionary<string,byte[]> b) =>
        a.Count == b.Count && a.All(p => b.TryGetValue(p.Key, out var bytes) && p.Value.AsSpan().SequenceEqual(bytes));

    private static void WriteNew(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        stream.Write(bytes);
        stream.Flush(true);
    }
}
