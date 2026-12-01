using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text.Json;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed record TargetProjectField(string Name, string Type, bool Writable, JsonElement Value);
internal sealed record TargetProjectObject(string Id, TargetProjectField[] Fields);
internal sealed record TargetProjectBaseline(string Name, string SourceAuthority, TargetProjectObject[] Objects)
{
    const int MaxBytes = 4 * 1024 * 1024;
    const string BaselineName = "baseline.json";

    public static bool Valid(string type, JsonElement value) => type switch
    {
        "int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
        "string" => value.ValueKind == JsonValueKind.String,
        "bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        _ => false
    };

    [SupportedOSPlatform("linux")]
    public static byte[] Import(string sourceRoot, string project, string store)
    {
        string source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceRoot));
        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(store));
        static bool Contains(string root, string path) =>
            Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar)[0] != "..";
        if (Contains(source, destination) || Contains(destination, source))
            throw new IOException("Project source and overlay store must be disjoint");

        using var imported = new ReadOnlyProjectImport(source, project, inspection: true);
        var objects = imported.ObjectIds.Select(id => imported.ReadObject(id)!).ToArray();
        var parents = objects.Select(item => item.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var projection = objects.Select(item =>
        {
            bool ownedLeaf = item.Id.StartsWith(imported.Namespace + "::", StringComparison.Ordinal) && !parents.Contains(item.Id);
            var scalar = item.Fields
                .Where(field => field is { Kind: "general", Cardinality: "single", HasValue: true } &&
                    field.Scalar is { } value && Valid(field.Type, value))
                .Select(field => new TargetProjectField(field.Name, field.Type,
                    ownedLeaf && field.DatumOrigin == item.Id && AdmissibleEdit(field.Type, field.Scalar!.Value),
                    field.Scalar!.Value))
                .ToArray();
            return new TargetProjectObject(item.Id, scalar);
        }).ToArray();
        imported.VerifyCurrent();
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new TargetProjectBaseline(imported.Name, imported.SourceAuthority, projection));
        if (bytes.Length > MaxBytes) throw new IOException("Overlay baseline exceeds byte limit");
        return bytes;
    }

    public static bool AdmissibleEdit(string type, JsonElement value) =>
        Valid(type, value) && (type != "string" || value.GetString()!.Length <= 1024);

    [SupportedOSPlatform("linux")]
    public static (TargetProjectBaseline Baseline, string SchemaIdentity, Action Verify) Open(
        TargetJournalDirectory directory, string store, byte[]? imported)
    {
        directory.VerifyDirectory();
        string path = Path.Combine(Path.GetFullPath(store), BaselineName);
        if (imported is not null)
        {
            using var stream = new FileStream(path, new FileStreamOptions {
                Mode = FileMode.CreateNew, Access = FileAccess.Write,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite });
            stream.Write(imported);
            stream.Flush(true);
        }
        var observed = LinuxSourceFiles.Capture(path);
        if ((observed.Stat.Mode & 0x1ff) != 0x180 ||
            imported is not null && !observed.Bytes.AsSpan().SequenceEqual(imported))
            throw new IOException("Overlay baseline verification failed");
        var baseline = JsonSerializer.Deserialize<TargetProjectBaseline>(observed.Bytes) ??
            throw new InvalidDataException("Missing overlay baseline");
        var metadata = observed.Stat;
        return (baseline, "project-overlay-v1/" + Convert.ToHexString(SHA256.HashData(observed.Bytes)),
            () => LinuxSourceFiles.VerifyMetadata(path, metadata));
    }
}
