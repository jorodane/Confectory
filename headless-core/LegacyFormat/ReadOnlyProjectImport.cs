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
    readonly Dictionary<string, LoadedObject> objects;
    bool blocked;
    long totalBytes;

    internal string ProjectFile { get; }
    internal ObservedBlueprint? Blueprint { get; }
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

    internal ReadOnlyProjectImport(string projectRoot, string selectedFile, bool inspection, string? implementation = null, string? cell = null,
        Func<Func<string, byte[]>, DeclarationInventory>? admit = null)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(projectRoot));
        LinuxSourceFiles.RequireDirectories(root);
        string selected = Path.GetFullPath(selectedFile);
        byte[] ObserveBytes(string path) => Observe(path).Bytes;
        var inventory = admit is null
            ? DeclarationInventory.Read(root, selected, ObserveBytes, implementation, cell)
            : admit(ObserveBytes);
        Blueprint = inventory.Blueprint;
        ProjectFile = inventory.ProjectFile;
        VerifySources();

        if (!inspection) copy = CreateCopy();
        try
        {
            var loaded = copy is null
                ? LegacyLoadedProject.OpenObserved(selected, path =>
                    sources.TryGetValue(Path.GetRelativePath(root, path), out var fact) ? fact.Bytes :
                        throw new IOException("Unobserved import source"))
                : LegacyLoadedProject.Open(Path.Combine(copy.FullName, ProjectFile));
            if (admit is not null) loaded.ValidateForBuild("portable");
            objects = inventory.ProjectObjects(loaded);
            Schemas = inventory.SchemaIds.Select(loaded.ReadSchema).ToArray();
            ObjectIds = inventory.ObjectIds;
            Namespace = loaded.Namespace;
            Name = inventory.Name;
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
