using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using static SaveTiming.Phase;

[SupportedOSPlatform("windows")]
internal static class WindowsFixtureFiles
{
    internal sealed class Rejected(string code) : IOException(code)
    {
        public string Code { get; } = code;
    }

    const uint Reparse = 0x400, DirectoryFlag = 0x10;
    const uint OpenReparse = 0x00200000, BackupSemantics = 0x02000000;
    const uint ReadAccess = 0x80000000;
    const uint ShareRead = 1, ShareWrite = 2, ShareDelete = 4;
    const uint OpenExisting = 3;

    [StructLayout(LayoutKind.Sequential)]
    struct FileInfoNative
    {
        public uint Attributes, CreatedLow, CreatedHigh, AccessLow, AccessHigh,
            ModifiedLow, ModifiedHigh, Volume, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
    }

    internal readonly record struct Identity(uint Volume, uint High, uint Low);
    internal sealed record Fact(Identity Id, uint Attributes, uint ModifiedHigh, uint ModifiedLow, byte[] Security, byte[] Bytes);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security,
        uint disposition, uint flags, IntPtr template);
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInfoNative info);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool CreateDirectoryW(string name, IntPtr security);

    internal static IOException Error(string operation) => new(operation, new Win32Exception(Marshal.GetLastWin32Error()));
    static FileInfoNative Info(SafeFileHandle handle, SaveTiming? timing = null)
    {
        using var measured = SaveTiming.Measure(timing, FileIdentity);
        if (!GetFileInformationByHandle(handle, out var info)) throw Error("Cannot observe Windows file identity");
        return info;
    }
    static Identity Id(FileInfoNative info) => new(info.Volume, info.IndexHigh, info.IndexLow);

    internal static SafeFileHandle Open(string path, bool directory, bool allowDelete = false, bool requireWrite = false, SaveTiming? timing = null, bool pinDirectory = false, bool shareWrite = false, bool attributesOnly = false, bool readOnlySource = false)
    {
        uint share = directory ? ShareRead | ShareWrite : ShareRead | (allowDelete ? ShareDelete : 0) | (shareWrite ? ShareWrite : 0);
        SafeFileHandle handle;
        using (SaveTiming.Measure(timing, FileOpen))
        {
            handle = CreateFileW(WindowsLocalPath.Native(path), attributesOnly || directory && !pinDirectory ? 0 : ReadAccess | (requireWrite ? 0x40000000u : 0), share, IntPtr.Zero, OpenExisting,
                OpenReparse | (directory ? BackupSemantics : 0), IntPtr.Zero);
            if (handle.IsInvalid) { var error = Error("Cannot open Windows source"); handle.Dispose(); throw error; }
        }
        try
        {
            var info = Info(handle, timing);
            if ((info.Attributes & Reparse) != 0) throw new Rejected("reparse_point");
            if (((info.Attributes & DirectoryFlag) != 0) != directory) throw new Rejected("wrong_file_type");
            if (!directory && info.Links != 1) throw new Rejected("link_count");
            var allowed = FileAttributes.Archive | FileAttributes.Normal |
                (readOnlySource ? FileAttributes.ReadOnly : 0);
            if (!directory && (info.Attributes & ~(uint)allowed) != 0)
                throw new Rejected("file_attributes");
            return handle;
        }
        catch { handle.Dispose(); throw; }
    }

    internal static Fact Capture(FileStream stream, SaveTiming? timing = null, int maxBytes = 16 * 1024 * 1024)
    {
        using var measured = SaveTiming.Measure(timing, FileCapture);
        var before = Info(stream.SafeFileHandle, timing);
        if (before.SizeHigh != 0 || before.SizeLow > maxBytes)
            throw new IOException("Windows fixture file exceeds observation budget");
        byte[] bytes = new byte[before.SizeLow];
        using (SaveTiming.Measure(timing, FileRead))
        {
            stream.Position = 0;
            stream.ReadExactly(bytes);
        }
        var after = Info(stream.SafeFileHandle, timing);
        if (Id(before) != Id(after) || before.Attributes != after.Attributes || before.Links != 1 || after.Links != 1 ||
            before.ModifiedHigh != after.ModifiedHigh || before.ModifiedLow != after.ModifiedLow ||
            before.SizeHigh != after.SizeHigh || before.SizeLow != after.SizeLow)
            throw new IOException("Windows source changed during observation");
        byte[] security;
        using (SaveTiming.Measure(timing, FileAcl))
            security = stream.GetAccessControl().GetSecurityDescriptorBinaryForm();
        return new(Id(after), after.Attributes, after.ModifiedHigh, after.ModifiedLow, security, bytes);
    }

    internal static bool Same(Fact left, Fact right, SaveTiming? timing = null)
    {
        using var measured = SaveTiming.Measure(timing, FactCompare);
        return left.Id == right.Id && left.Attributes == right.Attributes &&
            left.ModifiedHigh == right.ModifiedHigh && left.ModifiedLow == right.ModifiedLow &&
            left.Security.AsSpan().SequenceEqual(right.Security) && left.Bytes.AsSpan().SequenceEqual(right.Bytes);
    }
    internal static FileStream ReadHandle(string path, bool allowDelete = false, SaveTiming? timing = null) => new(Open(path, false, allowDelete, timing: timing), FileAccess.Read);
    internal static Fact CapturePath(string path, bool allowDelete = false, SaveTiming? timing = null)
    {
        using var stream = ReadHandle(path, allowDelete, timing);
        return Capture(stream, timing);
    }

    internal static void VerifyReplacement(Fact original, Fact staged, Fact previous, Fact actual,
        byte[] bytes, SaveTiming? timing = null)
    {
        if (!Same(original, previous, timing) || actual.Id != staged.Id || actual.Attributes != original.Attributes ||
            !actual.Security.AsSpan().SequenceEqual(original.Security) || !actual.Bytes.AsSpan().SequenceEqual(bytes))
            throw new IOException("Windows replacement evidence mismatch");
    }

    internal static void VerifyOpenFile(SafeFileHandle handle)
    {
        var info = Info(handle);
        if (info.Links != 1 || (info.Attributes & ~(uint)(FileAttributes.Archive | FileAttributes.Normal)) != 0)
            throw new IOException("Ordinary unlinked Windows journal required");
    }

    internal static void VerifyMetadata(FileStream stream, Fact expected)
    {
        VerifyOpenFile(stream.SafeFileHandle);
        var current = Info(stream.SafeFileHandle);
        if (Id(current) != expected.Id || current.Attributes != expected.Attributes ||
            current.SizeHigh != 0 || current.SizeLow != expected.Bytes.Length ||
            current.ModifiedHigh != expected.ModifiedHigh || current.ModifiedLow != expected.ModifiedLow ||
            !stream.GetAccessControl().GetSecurityDescriptorBinaryForm().AsSpan().SequenceEqual(expected.Security))
            throw new IOException("Windows baseline metadata changed");
    }

    internal static Identity DirectoryIdentity(SafeFileHandle handle) => Id(Info(handle));

    internal static void CreateFreshDirectory(string path, IntPtr security = default)
    {
        if (!CreateDirectoryW(WindowsLocalPath.Native(path), security)) throw Error("Fresh Windows fixture directory required");
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public int InheritHandle;
    }

    internal static void CreatePrivateDirectory(string path, SecurityIdentifier sid)
    {
        var acl = new DirectorySecurity();
        acl.SetOwner(sid);
        acl.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        acl.AddAccessRule(new FileSystemAccessRule(sid, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        byte[] descriptor = acl.GetSecurityDescriptorBinaryForm();
        var pinned = GCHandle.Alloc(descriptor, GCHandleType.Pinned);
        try
        {
            var native = new SecurityAttributes { Length = Marshal.SizeOf<SecurityAttributes>(), Descriptor = pinned.AddrOfPinnedObject() };
            IntPtr pointer = Marshal.AllocHGlobal(native.Length);
            try
            {
                Marshal.StructureToPtr(native, pointer, false);
                CreateFreshDirectory(path, pointer);
            }
            finally { Marshal.FreeHGlobal(pointer); }
        }
        finally { pinned.Free(); }
    }

    internal static void PinNtfsParent(string root, List<SafeFileHandle> handles, bool pinDirectory = false)
    {
        string volume = Path.GetPathRoot(root)!;
        if (volume.Length != 3 || volume[1] != ':' || new DriveInfo(volume).DriveType != DriveType.Fixed ||
            new DriveInfo(volume).DriveFormat != "NTFS")
            throw new IOException("Windows acceptance requires a local fixed NTFS volume");
        string parent = Path.GetDirectoryName(root) ?? throw new IOException("Fresh fixture directory required");
        string current = volume;
        handles.Add(Open(current, true, pinDirectory: pinDirectory));
        foreach (string part in parent[volume.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            handles.Add(Open(current, true, pinDirectory: pinDirectory));
        }
    }
}
