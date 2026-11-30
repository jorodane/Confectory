using System.Globalization;
using System.Runtime.Versioning;
using System.Text.Json;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

/// <summary>Linux loopback probe storage for explicitly selected scalar fields on one object.</summary>
[SupportedOSPlatform("linux")]
public sealed class ManagedProjectImport : IDisposable
{
    const int GenerationLimit = 32;
    const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    const string Pending = ".pending";
    const string StagePrefix = ".confectory-import-stage-";
    const string Writer = ".writer";
    const string Proof = ".import-receipt.json";
    readonly ReadOnlyProjectImport original;
    readonly string root, parent, authority, selectedFile;
    readonly FileStream lease;
    readonly string targetPath;
    readonly Action<string>? checkpoint;
    int generation;
    string stamp = "";
    bool blocked;

    sealed record FileProof(string Path, ulong Inode, uint Major, uint Minor, ushort Mode, uint Uid, uint Gid, string Hash);
    sealed record Receipt(string Authority, int Generation, JsonElement Value, FileProof[] Files, string? Field = null);
    sealed record Intent(string Authority, int Generation, string Previous, string Candidate, string Stage);
    sealed class InspectionError(string code, string message) : IOException(message)
    {
        public string Code { get; } = code;
    }

    sealed record RecoveryPlan(string Pending, string Resolution, bool Moved, string Stage);
    public sealed record InspectionResult(string State, string Reason);
    sealed record Candidate(Receipt Receipt, LegacyLoadedProject? View, string Stamp);

    public string Name => original.Name;
    public string Owner { get; }
    public IReadOnlyDictionary<string, string> Fields { get; }
    public IReadOnlyList<LoadedSchema> Schemas => original.Schemas;
    public IReadOnlyList<string> ObjectIds => original.ObjectIds;
    public LegacyLoadedProject View { get; private set; } = null!;

    public ManagedProjectImport(string sourceRoot, string projectFile, string storage, string owner, string field,
        Action<string>? checkpoint = null)
        : this(sourceRoot, projectFile, storage, owner, field, checkpoint, inspection: false) { }

    public static InspectionResult InspectStore(string sourceRoot, string projectFile, string storage, string owner, string field)
    {
        try
        {
            using var store = new ManagedProjectImport(sourceRoot, projectFile, storage, owner, field, null, inspection: true);
            var entries = store.ObserveChain();
            var plan = store.PlanRecovery(entries);
            if (plan is null)
            {
                _ = store.ReadChain(entries, load: true);
                return new("healthy", "verified-generation-chain");
            }
            return new("recoverable", plan.Moved ? "published-candidate-verified" : "staged-candidate-verified");
        }
        catch (InspectionError error) { return new("blocked", error.Code); }
        catch (JsonException) { return new("blocked", "malformed-evidence"); }
        catch (Exception error) when (IsVerificationError(error))
        { return new("blocked", "verification-failed"); }
    }

    static bool IsVerificationError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or BuildError or
            ArgumentException or InvalidOperationException or KeyNotFoundException or NotSupportedException or JsonException;

    ManagedProjectImport(string sourceRoot, string projectFile, string storage, string owner, string field,
        Action<string>? checkpoint, bool inspection)
    {
        this.checkpoint = checkpoint;
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(storage));
        sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceRoot));
        parent = Path.GetDirectoryName(root)!;
        LinuxSourceFiles.RequireDirectories(parent);
        static bool Within(string ancestor, string candidate) =>
            Path.GetRelativePath(ancestor, candidate).Split(Path.DirectorySeparatorChar)[0] != "..";
        if (Within(sourceRoot, root) || Within(root, sourceRoot))
            throw new IOException("Working storage must be disjoint from the source");
        if (inspection && !Directory.Exists(root))
            throw new InspectionError("store-missing", "Working copy does not exist");
        try { original = new(sourceRoot, projectFile, inspection); }
        catch (Exception error) when (inspection && IsVerificationError(error))
        { throw new InspectionError("source-unavailable-or-invalid", "Selected source could not be verified"); }
        try
        {
            Owner = owner;
            selectedFile = original.ProjectFile;
            var names = field.Split(',').Order(StringComparer.Ordinal).ToArray();
            var objectView = original.ReadObject(owner);
            if (objectView is null || !owner.StartsWith(original.Namespace + "::", StringComparison.Ordinal) ||
                names.Distinct(StringComparer.Ordinal).Count() != names.Length)
                throw new InspectionError("source-or-scope-mismatch", "Select an owned local object and unique existing fields");
            var fields = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string name in names)
            {
                var target = objectView.Fields.SingleOrDefault(f => f.Name == name);
                if (target is not { Kind: "general", Cardinality: "single", HasValue: true } ||
                    target.DatumOrigin != owner || target.Scalar is not { } scalar || !Matches(target.Type, scalar))
                    throw new InspectionError("source-or-scope-mismatch", "Select existing local int, string or bool data");
                fields.Add(name, target.Type);
            }
            Fields = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(fields);
            var manifest = new Parser(LegacyRead.Decode(original.Sources[selectedFile].Bytes), selectedFile).ParseManifest();
            string local = owner[(original.Namespace.Length + 2)..];
            targetPath = Path.Combine(Path.GetDirectoryName(selectedFile) ?? "", manifest.Elements[local].Path);
            authority = JsonData.Digest(new { scope = original.SourceAuthority, owner, field = string.Join(',', names) });
            if (!inspection && !Directory.Exists(root)) Initialize();
            RequirePrivate(root);
            string leasePath = Path.Combine(root, Writer);
            if (!File.Exists(leasePath)) throw new InspectionError("writer-marker-missing", "Working copy writer marker is missing");
            try { lease = LinuxSourceFiles.AcquireLease(leasePath, inspection); }
            catch (Exception error) when (inspection && IsVerificationError(error))
            { throw new InspectionError("writer-busy-or-unavailable", "Working copy writer is unavailable"); }
            try
            {
                if (inspection) return;
                Recover();
                var reopened = Reopen();
                generation = reopened.Receipt.Generation;
                stamp = reopened.Stamp;
                View = reopened.View!;
            }
            catch { lease.Dispose(); throw; }
        }
        catch { original.Dispose(); throw; }
    }

    static string GenerationName(int number) => "data-" + number.ToString("D4", CultureInfo.InvariantCulture);
    static string PublishedName(int number) => GenerationName(number) + ".published";
    static byte[] Publication(string stamp) => System.Text.Encoding.ASCII.GetBytes(stamp);

    static void RequirePrivate(string directory)
    {
        LinuxSourceFiles.RequireDirectories(directory);
        if (File.GetUnixFileMode(directory) != Private) throw new IOException("Private working directory required");
    }

    void Initialize()
    {
        string stage = NewStage();
        try
        {
            string data = Path.Combine(stage, GenerationName(0));
            LinuxSourceFiles.CreatePrivateDirectory(data);
            WriteNew(Path.Combine(stage, Writer), []);
            CopySources(data, original.Sources);
            var loaded = LegacyLoadedProject.Open(Path.Combine(data, selectedFile));
            string field = Fields.Keys.First();
            WriteReceipt(data, 0, field, loaded.ReadScalar(Owner, field));
            var initial = Inspect(data, 0);
            WriteNew(Path.Combine(stage, PublishedName(0)), Publication(initial.Stamp));
            original.VerifyCurrent();
            LinuxSourceFiles.FlushDirectory(stage);
            LinuxSourceFiles.PublishDirectory(stage, root);
            LinuxSourceFiles.FlushDirectory(parent);
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    string NewStage()
    {
        string path = Path.Combine(parent, StagePrefix + Guid.NewGuid().ToString("N"));
        LinuxSourceFiles.CreatePrivateDirectory(path);
        return path;
    }

    static void WriteNew(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
        file.Write(bytes);
        file.Flush(true);
    }

    static void CopySources(string destination, IReadOnlyDictionary<string, LinuxSourceFiles.Fact> sources)
    {
        foreach (var (path, source) in sources)
            WriteNew(Path.Combine(destination, path), source.Bytes);
    }

    Dictionary<string, LinuxSourceFiles.Fact> Capture(string directory, bool receiptExists)
    {
        RequirePrivate(directory);
        var expected = original.Sources.Keys.ToHashSet(StringComparer.Ordinal);
        if (receiptExists) expected.Add(Proof);
        var result = new Dictionary<string, LinuxSourceFiles.Fact>(StringComparer.Ordinal);
        void Walk(string path)
        {
            LinuxSourceFiles.RequireDirectories(path);
            foreach (string child in Directory.EnumerateFileSystemEntries(path))
            {
                string relative = Path.GetRelativePath(directory, child);
                if (Directory.Exists(child))
                {
                    if (!expected.Any(file => file.StartsWith(relative + "/", StringComparison.Ordinal)))
                        throw new IOException("Unexpected directory in managed generation");
                    Walk(child);
                }
                else
                {
                    if (!expected.Remove(relative)) throw new IOException("Unexpected file in managed generation");
                    if (relative != Proof) result.Add(relative, LinuxSourceFiles.CaptureImportSource(child));
                }
            }
        }
        Walk(directory);
        if (expected.Count != 0) throw new IOException("Managed generation file is missing");
        return result;
    }

    void VerifyDependencies(IReadOnlyDictionary<string, LinuxSourceFiles.Fact> files)
    {
        foreach (var (path, file) in files)
            if (path != targetPath && !file.Bytes.AsSpan().SequenceEqual(original.Sources[path].Bytes))
                throw new InspectionError("dependency-evidence-changed", "A managed dependency was modified");
    }

    static FileProof[] Describe(IReadOnlyDictionary<string, LinuxSourceFiles.Fact> files) =>
        files.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
            new FileProof(pair.Key, pair.Value.Stat.Inode, pair.Value.Stat.DeviceMajor,
                pair.Value.Stat.DeviceMinor, pair.Value.Stat.Mode, pair.Value.Stat.Uid, pair.Value.Stat.Gid,
                JsonData.HashBytes(pair.Value.Bytes))).ToArray();

    void WriteReceipt(string directory, int version, string field, JsonElement value)
    {
        var files = Capture(directory, receiptExists: false);
        VerifyDependencies(files);
        WriteNew(Path.Combine(directory, Proof), JsonSerializer.SerializeToUtf8Bytes(
            new Receipt(authority, version, value, Describe(files), field)));
        foreach (string folder in Directory.GetDirectories(directory, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length)) LinuxSourceFiles.FlushDirectory(folder);
        LinuxSourceFiles.FlushDirectory(directory);
    }

    Candidate Inspect(string directory, int version, bool load = true)
    {
        byte[] proof = LinuxSourceFiles.CaptureImportSource(Path.Combine(directory, Proof)).Bytes;
        var receipt = JsonSerializer.Deserialize<Receipt>(proof) ?? throw new IOException("Missing generation receipt");
        var files = Capture(directory, receiptExists: true);
        if (receipt.Generation != version || receipt.Files is null ||
            !Describe(files).SequenceEqual(receipt.Files))
            throw new InspectionError("generation-evidence-changed", "Working copy identity, source or generation changed");
        if (receipt.Authority != authority)
        {
            bool sourceChanged = version == 0 && files.Any(pair =>
                !pair.Value.Bytes.AsSpan().SequenceEqual(original.Sources[pair.Key].Bytes));
            throw new InspectionError(sourceChanged ? "source-content-changed" : "source-or-scope-mismatch",
                "Selected source or scope differs from working copy authority");
        }
        VerifyDependencies(files);
        string? field = receipt.Field ?? (Fields.Count == 1 ? Fields.Keys.First() : null);
        if (field is null || !Fields.TryGetValue(field, out var type) || !Matches(type, receipt.Value))
            throw new IOException("Invalid managed receipt field or value");
        var reopened = load ? LegacyLoadedProject.Open(Path.Combine(directory, selectedFile)) : null;
        if (reopened is not null && !JsonElement.DeepEquals(reopened.ReadScalar(Owner, field), receipt.Value))
            throw new IOException("Reopened value differs from the receipt");
        return new(receipt, reopened, JsonData.HashBytes(proof));
    }

    string[] ObserveChain()
    {
        RequirePrivate(root);
        LinuxSourceFiles.VerifyLease(Path.Combine(root, Writer), lease);
        VerifyOriginal();
        return Directory.GetFileSystemEntries(root).Select(Path.GetFileName)
            .Where(name => name != Writer).Cast<string>().Order(StringComparer.Ordinal).ToArray();
    }

    static string ChainStamp(IEnumerable<string> stamps) => JsonData.Digest(stamps.ToArray());

    Candidate Reopen(bool load = true) => ReadChain(ObserveChain(), load);

    Candidate ReadChain(string[] entries, bool load)
    {
        if (entries.Length % 2 != 0 || entries.Length is < 2 or > GenerationLimit * 2 ||
            !entries.SequenceEqual(Enumerable.Range(0, entries.Length / 2)
                .SelectMany(index => new[] { GenerationName(index), PublishedName(index) })))
            throw new InspectionError(entries.Any(entry => entry.EndsWith(".published", StringComparison.Ordinal) &&
                !entries.Contains(entry[..^".published".Length])) ? "published-generation-missing" : "invalid-generation-chain",
                "Unexpected or incomplete generation chain");
        int count = entries.Length / 2;
        var stamps = new List<string>(count);
        Candidate? latest = null;
        for (int index = 0; index < count; index++)
        {
            latest = Inspect(Path.Combine(root, GenerationName(index)), index, load && index == count - 1);
            byte[] marker = LinuxSourceFiles.CaptureImportSource(Path.Combine(root, PublishedName(index))).Bytes;
            if (!marker.AsSpan().SequenceEqual(Publication(latest.Stamp)))
            {
                var intent = DecodeIntent(marker);
                if (intent.Authority != authority || intent.Generation != index || intent.Previous != ChainStamp(stamps) ||
                    intent.Candidate != latest.Stamp)
                    throw new InspectionError("publication-marker-mismatch", "Saved generation publication marker changed");
            }
            stamps.Add(latest.Stamp);
        }
        return latest! with { Stamp = ChainStamp(stamps) };
    }

    Intent DecodeIntent(byte[] bytes)
    {
        var intent = JsonSerializer.Deserialize<Intent>(bytes);
        if (intent is null || !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(intent)) ||
            intent.Generation is < 1 or >= GenerationLimit ||
            intent.Stage is null || !intent.Stage.StartsWith(StagePrefix, StringComparison.Ordinal) ||
            !Guid.TryParseExact(intent.Stage[StagePrefix.Length..], "N", out var id) ||
            intent.Stage != StagePrefix + id.ToString("N"))
            throw new InspectionError("invalid-publication-intent", "Invalid managed publication intent");
        return intent;
    }

    void VerifyOriginal()
    {
        try { original.VerifyCurrent(); }
        catch (Exception error) when (IsVerificationError(error))
        { throw new InspectionError("source-changed-during-verification", "Source changed during verification"); }
    }

    RecoveryPlan? PlanRecovery(string[] entries)
    {
        if (!entries.Contains(Pending)) return null;

        string pending = Path.Combine(root, Pending);
        var intent = DecodeIntent(LinuxSourceFiles.CaptureImportSource(pending).Bytes);
        string name = GenerationName(intent.Generation);
        bool moved = entries.Contains(name);
        var old = ReadChain(entries.Where(entry => entry != Pending && entry != name).ToArray(), load: true);
        if (intent.Authority != authority || old.Receipt.Generation + 1 != intent.Generation || old.Stamp != intent.Previous)
            throw new InspectionError("previous-generation-conflict", "Publication intent does not match the previous generation");

        string stage = Path.Combine(parent, intent.Stage);
        bool staged = Directory.EnumerateFileSystemEntries(parent, intent.Stage)
            .Any(path => Path.GetFileName(path) == intent.Stage);
        if (moved == staged)
            throw new InspectionError(moved ? "ambiguous-candidates" : "candidate-missing", "Expected exactly one managed publication candidate");
        string candidatePath = moved ? Path.Combine(root, name) : stage;
        if (Inspect(candidatePath, intent.Generation).Stamp != intent.Candidate)
            throw new InspectionError("candidate-mismatch", "Managed publication candidate changed");
        VerifyOriginal();
        LinuxSourceFiles.VerifyLease(Path.Combine(root, Writer), lease);
        // Preserve an unpublished candidate and its evidence outside the active chain.
        string resolution = moved ? Path.Combine(root, PublishedName(intent.Generation)) :
            Path.Combine(stage, ".aborted-intent.json");
        return new(pending, resolution, moved, stage);
    }

    void Recover()
    {
        var plan = PlanRecovery(ObserveChain());
        if (plan is null) return;
        checkpoint?.Invoke("before-recovery-resolution");
        LinuxSourceFiles.PublishEntry(plan.Pending, plan.Resolution);
        if (!plan.Moved) LinuxSourceFiles.FlushDirectory(plan.Stage);
        LinuxSourceFiles.FlushDirectory(root);
    }

    public void VerifyCurrent()
    {
        if (blocked) throw new IOException("Working copy blocked; operator inspection required");
        try
        {
            var current = Reopen(load: false);
            if (current.Receipt.Generation != generation || current.Stamp != stamp)
                throw new IOException("Unexpected working generation change");
        }
        catch { blocked = true; throw; }
    }

    static bool Matches(string type, JsonElement value) => type switch
    {
        "int" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out _),
        "string" => value.ValueKind == JsonValueKind.String,
        "bool" => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        _ => false
    };

    public LoadedDataSaveResult Save(string field, JsonElement input)
    {
        VerifyCurrent();
        if (!Fields.TryGetValue(field, out var type) || !Matches(type, input))
            throw new ArgumentException("The value must match the selected field type");
        if (generation + 1 >= GenerationLimit) throw new InvalidOperationException("Working copy generation limit reached");
        string stage = NewStage();
        bool intentPublished = false;
        try
        {
            var previous = Capture(Path.Combine(root, GenerationName(generation)), receiptExists: true);
            VerifyDependencies(previous);
            CopySources(stage, previous);
            var staged = LegacyLoadedProject.Open(Path.Combine(stage, selectedFile));
            var result = staged.SaveData(Owner, field, input);
            if (!result.Receipt.Changed) return result with { View = View };
            // This marker belongs only to the finished, private staged SaveData operation.
            string metadata = Path.Combine(stage, ".confectory");
            File.Delete(Path.Combine(metadata, "source-transaction.lock"));
            Directory.Delete(metadata);
            int next = generation + 1;
            WriteReceipt(stage, next, field, input);
            var candidate = Inspect(stage, next);
            VerifyCurrent();
            string pending = Path.Combine(root, Pending);
            string temporaryIntent = Path.Combine(parent, ".confectory-import-intent-" + Guid.NewGuid().ToString("N"));
            var intent = new Intent(authority, next, stamp, candidate.Stamp, Path.GetFileName(stage));
            WriteNew(temporaryIntent, JsonSerializer.SerializeToUtf8Bytes(intent));
            LinuxSourceFiles.FlushDirectory(parent);
            LinuxSourceFiles.PublishEntry(temporaryIntent, pending);
            intentPublished = true;
            LinuxSourceFiles.FlushDirectory(root);
            checkpoint?.Invoke("before-publish");
            LinuxSourceFiles.PublishDirectory(stage, Path.Combine(root, GenerationName(next)));
            LinuxSourceFiles.FlushDirectory(parent);
            LinuxSourceFiles.FlushDirectory(root);
            checkpoint?.Invoke("after-publish");
            LinuxSourceFiles.PublishEntry(pending, Path.Combine(root, PublishedName(next)));
            LinuxSourceFiles.FlushDirectory(root);
            var reopened = Reopen();
            if (reopened.Receipt.Generation != next || reopened.Receipt.Field != field ||
                !JsonElement.DeepEquals(reopened.Receipt.Value, input))
                throw new IOException("Published working copy could not be reopened");
            generation = next;
            stamp = reopened.Stamp;
            View = reopened.View!;
            return result with { View = View };
        }
        catch when (intentPublished) { blocked = true; throw; }
        finally { if (!intentPublished && Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    public void Dispose() { lease.Dispose(); original.Dispose(); }
}
