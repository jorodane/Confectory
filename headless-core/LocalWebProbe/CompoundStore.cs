using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using Confectory.Core;

sealed class CompoundStore : IDisposable
{
    public const string LeaseId = "compound-structure";
    const string WriterFile = ".writer";
    const string OriginalDirectory = "original";
    const string AuthorityFile = ".authority";
    const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    static readonly Dictionary<string, byte[]> OriginalRecords = BlueprintTree.Nodes(CompoundDraft.Read())
        .Where(cell => cell.Node["implementation"] is not null)
        .ToDictionary(cell => cell.Node["implementation"]!.GetValue<string>(), cell =>
            JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = 1, node = cell.Key,
                source = cell.Key == "before" ? "return 0;" : "return;"
            }), StringComparer.Ordinal);
    readonly string root;
    readonly FileStream writer;
    readonly Action<string> boundary;
    int latest;
    bool blocked;

    public sealed record Snapshot(int Generation, string Graph, string? Undo);
    sealed record Receipt(int Generation, string SnapshotHash);

    static byte[] StateBytes(int generation)
    {
        var original = CompoundDraft.Read();
        string originalText = original.ToJsonString();
        string graph = generation == 1 ? BlueprintCellRemoval.Remove(original, CompoundDraft.Cell).ToJsonString() : originalText;
        return JsonSerializer.SerializeToUtf8Bytes(new Snapshot(generation, graph, generation == 1 ? originalText : null));
    }

    public static void Prepare(string directory)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        if (PackPaths.Resolve(directory) != directory) throw new IOException("Unlinked private path required");
        Directory.CreateDirectory(directory, Private);
        CheckDirectory(directory);
        if (Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException("An empty server-owned compound directory is required");
        var originals = Path.Combine(directory, OriginalDirectory);
        Directory.CreateDirectory(originals, Private);
        foreach (var (file, bytes) in OriginalRecords) WriteNew(Path.Combine(originals, file), bytes);
        WriteNew(Path.Combine(directory, WriterFile), []);
        WriteNew(Path.Combine(directory, "0.snapshot"), StateBytes(0));
        WriteNew(Path.Combine(directory, AuthorityFile), AuthorityBytes(directory));
        SyncDirectory(originals);
        SyncDirectory(directory);
        SyncDirectory(Path.GetDirectoryName(directory)!);
    }

    public CompoundStore(string directory, Action<string> boundary)
    {
        root = directory;
        this.boundary = boundary;
        CheckDirectory(root);
        string path = PathOf(WriterFile);
        CheckFile(path);
        writer = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        try { latest = Reopen(recover: true).Generation; }
        catch { writer.Dispose(); throw; }
    }

    public void Dispose() => writer.Dispose();

    string PathOf(string name) => Path.Combine(root, name);
    static string Name(int number, string suffix) => number.ToString(CultureInfo.InvariantCulture) + suffix;

    static void CheckDirectory(string path)
    {
        if (!OperatingSystem.IsLinux() || PackPaths.Resolve(path) != path ||
            !Directory.Exists(path) || File.GetUnixFileMode(path) != Private || (Observe(path).Mode & 0xf000) != 0x4000)
            throw new IOException("Private, unlinked Linux compound directory required");
    }

    static void CheckFile(string path)
    {
        var file = new FileInfo(path);
        var attributes = file.Attributes;
        if (attributes.HasFlag(FileAttributes.Directory) || attributes.HasFlag(FileAttributes.ReparsePoint) ||
            file.LinkTarget is not null || file.Length > 65536 ||
            !OperatingSystem.IsLinux() || (Observe(path).Mode & 0xf000) != 0x8000 ||
            File.GetUnixFileMode(path) != (UnixFileMode.UserRead | UnixFileMode.UserWrite))
            throw new IOException("Unexpected compound storage file");
    }

    static byte[] AuthorityBytes(string root)
    {
        var paths = new[] { WriterFile, "0.snapshot" }.Concat(
            OriginalRecords.Keys.Order(StringComparer.Ordinal).Select(file => OriginalDirectory + "/" + file));
        return JsonSerializer.SerializeToUtf8Bytes(paths.Select(path =>
        {
            var identity = Observe(Path.Combine(root, path));
            return new { path, identity.DeviceMajor, identity.DeviceMinor, identity.Inode, identity.Mode };
        }));
    }

    byte[] ReadExpected(string path, byte[] expected)
    {
        CheckFile(path);
        byte[] bytes = File.ReadAllBytes(path);
        if (!bytes.AsSpan().SequenceEqual(expected)) throw new IOException("Compound storage bytes changed");
        return bytes;
    }

    static byte[] ReceiptBytes(int generation, byte[] snapshot) =>
        JsonSerializer.SerializeToUtf8Bytes(new Receipt(generation, JsonData.HashBytes(snapshot)));

    Snapshot Reopen(bool recover = false)
    {
        CheckDirectory(root);
        string lockPath = PathOf(WriterFile);
        CheckFile(lockPath);
        if (writer.Length != 0 || Observe(lockPath).Links != 1) throw new IOException("Compound writer marker changed");
        string fd = writer.SafeFileHandle.DangerousGetHandle().ToInt64().ToString(CultureInfo.InvariantCulture);
        if (new FileInfo("/proc/self/fd/" + fd).LinkTarget != lockPath)
            throw new IOException("Compound writer lease was displaced");
        var originals = PathOf(OriginalDirectory);
        CheckDirectory(originals);
        var originalNames = Directory.GetFileSystemEntries(originals).Select(Path.GetFileName).ToHashSet();
        if (!originalNames.SetEquals(OriginalRecords.Keys)) throw new IOException("Retained sources changed");
        foreach (var (file, recordBytes) in OriginalRecords)
        {
            string path = Path.Combine(originals, file);
            _ = ReadExpected(path, recordBytes);
            if (Observe(path).Links != 1) throw new IOException("Retained source was aliased");
        }

        var names = Directory.GetFileSystemEntries(root).Select(Path.GetFileName).ToHashSet();
        names.Remove(WriterFile);
        if (!names.Remove(AuthorityFile)) throw new IOException("Compound authority missing");
        _ = ReadExpected(PathOf(AuthorityFile), AuthorityBytes(root));
        names.Remove(OriginalDirectory);
        if (!names.Remove("0.snapshot")) throw new IOException("Compound baseline missing");
        byte[] bytes = ReadExpected(PathOf("0.snapshot"), StateBytes(0));
        for (int generation = 1; generation <= 2; generation++)
        {
            bool pending = names.Remove(Name(generation, ".pending"));
            bool sealPending = names.Remove(Name(generation, ".seal-pending"));
            bool staged = names.Remove(Name(generation, ".stage"));
            bool committed = names.Remove(Name(generation, ".snapshot"));
            bool sealedReceipt = names.Remove(Name(generation, ".receipt"));
            if (!staged)
            {
                if (committed || sealedReceipt || sealPending || names.Count != 0) throw new IOException("Compound evidence missing");
                if (pending) _ = ReadExpected(PathOf(Name(generation, ".pending")), StateBytes(generation));
                break;
            }
            if (pending) throw new IOException("Conflicting compound stage");
            byte[] expected = StateBytes(generation);
            _ = ReadExpected(PathOf(Name(generation, ".stage")), expected);
            if (!committed)
            {
                if (sealedReceipt || sealPending || names.Count != 0) throw new IOException("Committed compound snapshot missing");
                break;
            }
            string snapshotPath = PathOf(Name(generation, ".snapshot"));
            bytes = ReadExpected(snapshotPath, expected);
            var sourceIdentity = Observe(PathOf(Name(generation, ".stage")));
            var committedIdentity = Observe(snapshotPath);
            if (sourceIdentity.Inode != committedIdentity.Inode ||
                sourceIdentity.DeviceMajor != committedIdentity.DeviceMajor ||
                sourceIdentity.DeviceMinor != committedIdentity.DeviceMinor ||
                sourceIdentity.Links != 2 || committedIdentity.Links != 2)
                throw new IOException("Published inode no longer matches the staged snapshot");
            if (sealedReceipt)
            {
                if (sealPending) throw new IOException("Conflicting compound receipt");
                _ = ReadExpected(PathOf(Name(generation, ".receipt")), ReceiptBytes(generation, bytes));
            }
            else
            {
                if (!recover || names.Count != 0) throw new IOException("Incomplete compound receipt chain");
                // Verify the already published snapshot before creating its receipt.
                Seal(generation, bytes);
                break;
            }
        }
        if (names.Count != 0) throw new IOException("Unknown file in private compound storage");
        return JsonSerializer.Deserialize<Snapshot>(bytes) ?? throw new IOException("Snapshot missing");
    }

    public Snapshot Read()
    {
        if (blocked) throw new IOException("Compound storage is blocked");
        try
        {
            var snapshot = Reopen();
            if (snapshot.Generation != latest) throw new IOException("Compound generation changed outside this writer");
            return snapshot;
        }
        catch { blocked = true; throw; }
    }

    public Snapshot Commit(int generation, string command)
    {
        var current = Read();
        if (generation != current.Generation || (generation, command) is not ((0, "delete") or (1, "undo")))
            throw new InvalidOperationException("현재 구조 리비전에서 가능한 명령만 저장할 수 있습니다.");
        int next = generation + 1;
        byte[] bytes = StateBytes(next);
        string stage = PathOf(Name(next, ".stage"));
        string temp = PathOf(Name(next, ".pending"));
        try
        {
            if (File.Exists(stage)) _ = ReadExpected(stage, bytes);
            else
            {
                if (File.Exists(temp)) _ = ReadExpected(temp, bytes);
                else WriteNew(temp, bytes);
                boundary("stage-written");
                RenameNew(temp, stage);
                SyncDirectory(root);
            }
            boundary("staged");
            if (Read().Generation != generation) throw new IOException("Compound base changed");
            // Atomic no-replace publication: the original staging inode remains as evidence.
            if (Link(stage, PathOf(Name(next, ".snapshot"))) != 0)
                throw new IOException("Compound snapshot publication failed");
            boundary("published");
            SyncDirectory(root);
            _ = ReadExpected(PathOf(Name(next, ".snapshot")), bytes);
            Seal(next, bytes);
            boundary("receipt");
            var reopened = Reopen();
            if (reopened.Generation != next) throw new IOException("Compound reopen did not observe publication");
            latest = next;
            return reopened;
        }
        catch { blocked = true; throw; }
    }

    void Seal(int generation, byte[] bytes)
    {
        string pending = PathOf(Name(generation, ".seal-pending"));
        byte[] receipt = ReceiptBytes(generation, bytes);
        if (File.Exists(pending)) _ = ReadExpected(pending, receipt);
        else WriteNew(pending, receipt);
        boundary("receipt-written");
        RenameNew(pending, PathOf(Name(generation, ".receipt")));
        SyncDirectory(root);
    }

    static void WriteNew(string path, byte[] data)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
        using var stream = new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
        stream.Write(data);
        stream.Flush(true);
    }

    static void RenameNew(string from, string to)
    {
        if (RenameAt2(-100, from, -100, to, 1) != 0)
            throw new IOException("Compound no-replace rename failed");
    }

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    struct Statx
    {
        [FieldOffset(16)] public uint Links;
        [FieldOffset(20)] public uint Uid;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }

    static Statx Observe(string path)
    {
        if (Stat(-100, path, 0x100, 0x7ff, out var result) != 0 || result.Uid != EffectiveUid())
            throw new IOException("Unexpected compound storage owner");
        return result;
    }
    [DllImport("libc", EntryPoint = "geteuid")] static extern uint EffectiveUid();
    [DllImport("libc", EntryPoint = "statx")] static extern int Stat(int fd, string path, int flags, uint mask, out Statx result);
    [DllImport("libc", EntryPoint = "renameat2")] static extern int RenameAt2(int fromFd, string from, int toFd, string to, uint flags);

    static void SyncDirectory(string path)
    {
        int fd = Open(path, 0x10000 | 0x20000 | 0x80000);
        if (fd < 0) throw new IOException("Open compound directory for sync failed");
        try { if (Fsync(fd) != 0) throw new IOException("Sync compound directory failed"); }
        finally { _ = Close(fd); }
    }

    [DllImport("libc", EntryPoint = "open")] static extern int Open(string path, int flags);
    [DllImport("libc", EntryPoint = "fsync")] static extern int Fsync(int fd);
    [DllImport("libc", EntryPoint = "close")] static extern int Close(int fd);
    [DllImport("libc", EntryPoint = "link")] static extern int Link(string existing, string created);
}
