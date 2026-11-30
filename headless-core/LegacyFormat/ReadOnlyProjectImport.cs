using System.Runtime.Versioning;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

/// <summary>A bounded, declaration-only copy with an explicitly selected Linux source root.</summary>
[SupportedOSPlatform("linux")]
public sealed class ReadOnlyProjectImport : IDisposable
{
    const int MaxFiles = 512;
    const long MaxBytes = 16 * 1024 * 1024;
    readonly string root;
    readonly DirectoryInfo? copy;
    readonly Dictionary<string, LinuxSourceFiles.Fact> sources = new(StringComparer.Ordinal);
    readonly Dictionary<string, LinuxSourceFiles.Fact> copied = new(StringComparer.Ordinal);
    readonly HashSet<string> schemaIds = new(StringComparer.Ordinal);
    readonly Dictionary<string, LoadedObject> objects = new(StringComparer.Ordinal);
    bool blocked;
    long totalBytes;

    internal string ProjectFile { get; }
    internal IReadOnlyDictionary<string, LinuxSourceFiles.Fact> Sources => sources;
    internal string SourceAuthority => JsonData.Digest(new
    {
        root, ProjectFile,
        files = sources.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
            new { path = pair.Key, pair.Value.Stat.Inode, pair.Value.Stat.DeviceMajor,
                pair.Value.Stat.DeviceMinor, pair.Value.Stat.Mode, pair.Value.Stat.Uid, pair.Value.Stat.Gid,
                hash = JsonData.HashBytes(pair.Value.Bytes) })
    });

    public string Name { get; }
    public string Namespace { get; }
    public IReadOnlyList<LoadedSchema> Schemas { get; }
    public IReadOnlyList<string> ObjectIds { get; }

    public ReadOnlyProjectImport(string projectRoot, string selectedFile)
        : this(projectRoot, selectedFile, inspection: false) { }

    internal ReadOnlyProjectImport(string projectRoot, string selectedFile, bool inspection)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectRoot));
        LinuxSourceFiles.RequireDirectories(root);
        string selected = Path.GetFullPath(selectedFile);
        string projectFile = Path.GetRelativePath(root, selected);
        _ = OwnedRelative("", projectFile, ".cproj");
        ProjectFile = projectFile;
        var project = Manifest(projectFile, "project");
        var manifests = new List<(string File, Manifest Value)> { (projectFile, project) };
        foreach (var (name, locator) in project.Registry)
        {
            string path = OwnedRelative(DirectoryPart(projectFile), locator.Path, ".cpack");
            var pack = Manifest(path, "pack");
            if (pack.Namespace != name)
                throw new InvalidDataException("Pack namespace does not match its local registration");
            manifests.Add((path, pack));
        }

        foreach (var (file, manifest) in manifests)
        {
            foreach (var (name, locator) in manifest.Elements)
            {
                if (locator.Kind is not ("schema" or "object"))
                    throw new InvalidDataException("Import supports schema and object declarations only");
                string path = OwnedRelative(DirectoryPart(file), locator.Path, ".celem");
                var declaration = new Parser(LegacyRead.Decode(Observe(path).Bytes), path).ParseElement();
                if (declaration.Kind != locator.Kind || declaration.Id != manifest.Namespace + "::" + name)
                    throw new InvalidDataException("Declaration does not match its local registration");
                if (declaration.Bodies.Count != 0 || declaration.Tool is not null || declaration.Imports.Count != 0)
                    throw new InvalidDataException("Executable declaration inputs are outside the import scope");
                if (locator.Kind == "schema") schemaIds.Add(declaration.Id);
            }
        }
        VerifySources();

        if (!inspection) copy = CreateCopy();
        try
        {
            var loaded = copy is null
                ? LegacyLoadedProject.OpenObserved(selected, path =>
                    sources.TryGetValue(Path.GetRelativePath(root, path), out var fact) ? fact.Bytes :
                        throw new IOException("Unobserved import source"))
                : LegacyLoadedProject.Open(Path.Combine(copy.FullName, projectFile));
            foreach (string id in manifests.SelectMany(pair => pair.Value.Elements
                         .Where(item => item.Value.Kind == "object")
                         .Select(item => pair.Value.Namespace + "::" + item.Key)))
            {
                var value = loaded.ReadObject(id);
                foreach (var field in value.Fields.Where(f => f.Reference is not null))
                    _ = loaded.ReadReference(id, field.Name);
                objects.Add(id, value);
            }
            Schemas = schemaIds.Order(StringComparer.Ordinal).Select(loaded.ReadSchema).ToArray();
            ObjectIds = objects.Keys.Order(StringComparer.Ordinal).ToArray();
            Namespace = loaded.Namespace;
            Name = string.IsNullOrWhiteSpace(project.Description) ? Namespace : project.Description;
            VerifyCurrent();
        }
        catch { copy?.Delete(recursive: true); throw; }
    }

    DirectoryInfo CreateCopy()
    {
        string temporaryRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
        LinuxSourceFiles.RequireDirectories(temporaryRoot);
        if (Path.GetRelativePath(root, temporaryRoot).Split(Path.DirectorySeparatorChar)[0] != "..")
            throw new IOException("Import workspace must be disjoint from the selected source");
        var copy = Directory.CreateTempSubdirectory("confectory-readonly-import-");
        try
        {
            if (Path.GetRelativePath(root, copy.FullName).Split(Path.DirectorySeparatorChar)[0] != "..")
                throw new IOException("Import workspace must be disjoint from the selected source");
            foreach (var (path, source) in sources)
            {
                string destination = Path.Combine(copy.FullName, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using (var file = new FileStream(destination, new FileStreamOptions
                {
                    Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
                    UnixCreateMode = UnixFileMode.UserRead
                })) file.Write(source.Bytes);
                copied.Add(path, LinuxSourceFiles.CaptureImportSource(destination));
            }
            return copy;
        }
        catch { copy.Delete(recursive: true); throw; }
    }

    static string DirectoryPart(string path) => Path.GetDirectoryName(path) ?? "";

    static string OwnedRelative(string parent, string path, string extension)
    {
        if (Path.IsPathRooted(path) || path.Contains('\\') ||
            path.Split('/').Any(part => part.Length == 0 || part is ".." or ".") ||
            !string.Equals(Path.GetExtension(path), extension, StringComparison.Ordinal))
            throw new InvalidDataException($"Expected an in-root relative {extension} path without traversal");
        return Path.Combine(parent, path);
    }

    LinuxSourceFiles.Fact Observe(string path)
    {
        if (sources.ContainsKey(path) || sources.Count == MaxFiles)
            throw new InvalidDataException("Duplicate import path or file budget exceeded");
        var fact = LinuxSourceFiles.CaptureImportSource(Path.Combine(root, path));
        totalBytes += fact.Bytes.Length;
        if (totalBytes > MaxBytes) throw new InvalidDataException("Import byte budget exceeded");
        sources.Add(path, fact);
        return fact;
    }

    Manifest Manifest(string file, string kind)
    {
        var manifest = new Parser(LegacyRead.Decode(Observe(file).Bytes), file).ParseManifest();
        if (manifest.Kind != kind)
            throw new InvalidDataException($"Expected {kind} manifest");
        if (manifest.Entry is not null || manifest.Targets.Count != 0 || manifest.Always.Count != 0 || manifest.SupportsStandalone)
            throw new InvalidDataException("Standalone, entry, always and target declarations are outside the import scope");
        return manifest;
    }

    void VerifySources() => VerifyFiles(root, sources);

    static void VerifyFiles(string directory, Dictionary<string, LinuxSourceFiles.Fact> files)
    {
        foreach (var (path, before) in files)
            if (!LinuxSourceFiles.Same(before, LinuxSourceFiles.CaptureImportSource(Path.Combine(directory, path))))
                throw new IOException($"Observed import file changed: {path}");
    }

    public void VerifyCurrent()
    {
        if (blocked) throw new IOException("Import blocked after a source or copy change; reimport required");
        try { VerifySources(); if (copy is not null) VerifyFiles(copy.FullName, copied); }
        catch { blocked = true; throw; }
    }

    public LoadedObject? ReadObject(string id) => objects.GetValueOrDefault(id);
    public void Dispose() => copy?.Delete(recursive: true);
}
