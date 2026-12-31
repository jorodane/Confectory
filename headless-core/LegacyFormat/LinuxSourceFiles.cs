using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Confectory.Headless.Legacy;

// Narrow Linux file identity and metadata checks adapted from the repository's
// existing DurableLocalDataExchange primitive. No receipt journal or retries
// after an uncertain rename are used by this cooperative save path.
[SupportedOSPlatform("linux")]
internal static class LinuxSourceFiles
{
    private const int AtFdcwd = -100, AtNoFollow = 0x100, AtEmptyPath = 0x1000;
    private const int NonBlock = 0x800, DirectoryFlag = 0x10000, NoFollow = 0x20000, CloseOnExec = 0x80000;
    private const uint BasicStats = 0x7ff;
    private const int MaxBytes = 4 * 1024 * 1024;

    [StructLayout(LayoutKind.Explicit, Size = 256)]
    internal struct LinuxStatx
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Links;
        [FieldOffset(20)] public uint Uid;
        [FieldOffset(24)] public uint Gid;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(40)] public ulong Size;
        [FieldOffset(96)] public long ChangeSeconds;
        [FieldOffset(104)] public uint ChangeNanos;
        [FieldOffset(112)] public long ModifySeconds;
        [FieldOffset(120)] public uint ModifyNanos;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }

    internal sealed record Fact(LinuxStatx Stat, byte[] Bytes);
    internal static void RequireDirectories(string path)
    {
        for (DirectoryInfo? entry = new(path); entry is not null; entry = entry.Parent)
            if (!entry.Exists || entry.LinkTarget is not null || (entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Existing unlinked directory required");
    }

    internal static LinuxStatx ObserveOwnedDirectory(string path)
    {
        RequireDirectories(path);
        var status=StatPath(path);
        if((status.Mode&0xf000)!=0x4000||status.Uid!=EffectiveUid()||(status.Mode&0x12)!=0||
            (status.Mode&0x1c0)!=0x1c0)
            throw new IOException("Locally owned non-shared writable directory required");
        return status;
    }

    internal static void RequireOrdinaryPath(string path) => RequireOrdinary(StatPath(path));

    private static void RequireOrdinary(LinuxStatx status)
    {
        if ((status.Mode & 0xf000) != 0x8000 || status.Links != 1 || status.Uid != EffectiveUid() ||
            (status.Mode & 0x80) == 0 || (status.Mode & 0xe00) != 0)
            throw new UnauthorizedAccessException("Owner-writable regular file with one link and ordinary mode required");
    }

    internal static Fact Capture(string path) => ReadFact(path, true);
    internal static byte[] ReadSnapshot(string path) => ReadFact(path, false).Bytes;

    internal static Fact CaptureImportSource(string path)
    {
        RequireDirectories(Path.GetDirectoryName(path)!);
        if (new FileInfo(path).LinkTarget is not null)
            throw new IOException("Linked source file is outside the import scope");
        if (!File.Exists(path))
            throw new FileNotFoundException("Registered import file is missing", path);
        var fact = ReadFact(path, false);
        if (fact.Stat.Links != 1 || fact.Stat.Uid != EffectiveUid())
            throw new IOException("Import requires an owned regular file with one link");
        return fact;
    }

    private static Fact ReadFact(string path, bool forWrite)
    {
        RequireDirectories(Path.GetDirectoryName(path)!);
        using var handle = OpenOwned(path, NonBlock | NoFollow | CloseOnExec);
        var before = StatFd(handle);
        if (forWrite) RequireOrdinary(before);
        else if ((before.Mode & 0xf000) != 0x8000) throw new IOException("Regular source file required");
        if (before.Size > MaxBytes) throw new IOException("Source exceeds direct save budget");
        using var stream = new FileStream(handle, FileAccess.Read);
        byte[] bytes = new byte[(int)before.Size];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Source changed during read");
        if (forWrite && ListAttributes(path, IntPtr.Zero, 0) != 0)
            throw new UnauthorizedAccessException("Extended source attributes require a metadata-preserving writer");
        var after = StatFd(handle);
        if (!Stable(before, after) || !Stable(after, StatPath(path)))
            throw new IOException("Source identity changed during read");
        return new(after, bytes);
    }

    internal static void VerifyMetadata(string path, LinuxStatx expected)
    {
        var current = StatPath(path);
        RequireOrdinary(current);
        if (!Stable(expected, current)) throw new IOException("Pinned source metadata changed");
    }

    internal static bool Same(Fact a, Fact b) => Stable(a.Stat, b.Stat) && a.Bytes.AsSpan().SequenceEqual(b.Bytes);
    internal static bool SameIdentity(LinuxStatx a, LinuxStatx b) =>
        a.DeviceMajor == b.DeviceMajor && a.DeviceMinor == b.DeviceMinor && a.Inode == b.Inode;

    private static bool Stable(LinuxStatx a, LinuxStatx b) =>
        SameIdentity(a, b) && a.Size == b.Size && a.Mode == b.Mode && a.Uid == b.Uid && a.Gid == b.Gid &&
        a.Links == b.Links && a.ChangeSeconds == b.ChangeSeconds && a.ChangeNanos == b.ChangeNanos &&
        a.ModifySeconds == b.ModifySeconds && a.ModifyNanos == b.ModifyNanos;

    internal static FileStream AcquireLease(string path, bool inspection = false, bool existing = false)
    {
        RequireDirectories(Path.GetDirectoryName(path)!);
        if (new FileInfo(path).LinkTarget is not null) throw new IOException("Source lease cannot be linked");
        // A preexisting special file must not be opened for writing.
        if (File.Exists(path)) RequireOrdinary(StatPath(path));
        FileStream lease;
        try { lease = new FileStream(path, inspection || existing ? FileMode.Open : FileMode.OpenOrCreate,
            inspection ? FileAccess.Read : FileAccess.ReadWrite, FileShare.None); }
        catch (IOException error) { throw new IOException("Source lease is busy or unavailable; input retained", error); }
        try
        {
            var status = StatFd(lease.SafeFileHandle);
            RequireOrdinary(status);
            if (!SameIdentity(status, StatPath(path))) throw new IOException("Source lease identity changed");
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }

    internal static void VerifyLease(string path, FileStream lease)
    {
        var status = StatFd(lease.SafeFileHandle);
        RequireOrdinary(status);
        if (!SameIdentity(status, StatPath(path))) throw new IOException("Source lease identity changed");
    }

    internal static void Replace(string temporary, string destination)
    {
        // Same-directory Linux rename is atomic. Unlike a high-level move,
        // this operation cannot fall back to a file copy across devices.
        if (Rename(temporary, destination) != 0) throw Error("Atomic source replacement");
    }

    internal static void CreatePrivateDirectory(string path)
    {
        if (Mkdir(path, 0x1c0) != 0) throw Error("Create private staging directory");
    }

    internal static void PublishDirectory(string from, string to) => PublishEntry(from, to);

    internal static void PublishEntry(string from, string to)
    {
        // Explicit no-replace publication: even an empty destination created
        // by a competing process must never be overwritten.
        if (RenameAt2(AtFdcwd, from, AtFdcwd, to, 1) != 0)
            throw Error("Atomic no-replace publication");
    }

    internal static void FlushDirectory(string path)
    {
        RequireDirectories(path);
        using var handle = OpenOwned(path, DirectoryFlag | NoFollow | CloseOnExec);
        if (Sync(Fd(handle)) != 0) throw Error("Flush source directory");
    }

    private static SafeFileHandle OpenOwned(string path, int flags)
    {
        int fd = Open(path, flags);
        if (fd < 0) throw Error("Open owned source");
        return new SafeFileHandle((IntPtr)fd, ownsHandle: true);
    }

    private static int Fd(SafeFileHandle handle) => checked((int)handle.DangerousGetHandle());
    private static IOException Error(string operation) => new($"{operation} failed (errno {Marshal.GetLastPInvokeError()})");
    private static LinuxStatx StatPath(string path) => Stat(AtFdcwd, path, AtNoFollow);
    private static LinuxStatx StatFd(SafeFileHandle handle) => Stat(Fd(handle), "", AtEmptyPath | AtNoFollow);
    private static LinuxStatx Stat(int fd, string path, int flags)
    {
        if (Statx(fd, path, flags, BasicStats, out var status) != 0 || (status.Mask & 0x3df) != 0x3df)
            throw Error("Read exact Linux file identity");
        return status;
    }

    [DllImport("libc", EntryPoint = "statx", SetLastError = true)] private static extern int Statx(int fd, string path, int flags, uint mask, out LinuxStatx stat);
    [DllImport("libc", EntryPoint = "open", SetLastError = true)] private static extern int Open(string path, int flags);
    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)] private static extern int Sync(int fd);
    [DllImport("libc", EntryPoint = "rename", SetLastError = true)] private static extern int Rename(string from, string to);
    [DllImport("libc", EntryPoint = "mkdir", SetLastError = true)] private static extern int Mkdir(string path, uint mode);
    [DllImport("libc", EntryPoint = "renameat2", SetLastError = true)] private static extern int RenameAt2(int oldFd, string from, int newFd, string to, uint flags);
    [DllImport("libc", EntryPoint = "geteuid")] private static extern uint EffectiveUid();
    [DllImport("libc", EntryPoint = "llistxattr", SetLastError = true)] private static extern nint ListAttributes(string path, IntPtr list, nuint size);
}
