using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;

internal abstract class TargetJournalDirectory : IDisposable
{
    const string BaselineName = "baseline.json";
    protected readonly string root;
    protected string BaselinePath => Path.Combine(root, BaselineName);
    protected TargetJournalDirectory(string root) => this.root = root;
    public static TargetJournalDirectory Open(string path, bool create)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (OperatingSystem.IsLinux()) return new LinuxTargetJournalDirectory(root, create);
        if (OperatingSystem.IsWindows()) return new WindowsTargetJournalDirectory(root, create);
        throw new PlatformNotSupportedException();
    }
    public abstract FileStream OpenJournal(bool create);
    public abstract (byte[] Bytes, Action Verify) OpenBaseline(byte[]? initial);
    public abstract void VerifyJournal(FileStream stream);
    public abstract void VerifyDirectory();
    public abstract void CompleteInitialization();
    public abstract void Dispose();
}

[SupportedOSPlatform("linux")]
internal sealed class LinuxTargetJournalDirectory : TargetJournalDirectory
{
    const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    readonly string leasePath;
    readonly FileStream lease;

    public LinuxTargetJournalDirectory(string root, bool create) : base(root)
    {
        LinuxSourceFiles.RequireDirectories(Path.GetDirectoryName(root)!);
        if (create) LinuxSourceFiles.CreatePrivateDirectory(root);
        VerifyPermissions();
        leasePath = Path.Combine(root, ".writer");
        if (create)
        {
            using var marker = new FileStream(leasePath, new FileStreamOptions {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = PrivateFile });
            marker.Flush(true);
        }
        if (!File.Exists(leasePath)) throw new IOException("Writer marker is missing");
        lease = LinuxSourceFiles.AcquireLease(leasePath, existing: true);
    }

    void VerifyPermissions()
    {
        LinuxSourceFiles.RequireDirectories(root);
        if (File.GetUnixFileMode(root) != Private) throw new IOException("Private journal directory required");
    }

    public override void VerifyDirectory()
    {
        VerifyPermissions();
        LinuxSourceFiles.VerifyLease(leasePath, lease);
    }

    public override FileStream OpenJournal(bool create)
    {
        VerifyDirectory();
        string path = Path.Combine(root, "confirmed.journal");
        if (!create && new FileInfo(path).LinkTarget is not null) throw new IOException("Linked journal");
        var options = new FileStreamOptions { Mode = create ? FileMode.CreateNew : FileMode.Open,
            Access = FileAccess.ReadWrite, Share = FileShare.Read, BufferSize = 0 };
        if (create) options.UnixCreateMode = PrivateFile;
        if (!create) LinuxSourceFiles.RequireOrdinaryPath(path);
        var stream = new FileStream(path, options);
        try { VerifyJournal(stream); return stream; }
        catch { stream.Dispose(); throw; }
    }

    public override (byte[] Bytes, Action Verify) OpenBaseline(byte[]? initial)
    {
        VerifyDirectory();
        if (initial is not null)
        {
            using var stream = new FileStream(BaselinePath, new FileStreamOptions {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = PrivateFile });
            stream.Write(initial);
            stream.Flush(true);
        }
        var fact = LinuxSourceFiles.Capture(BaselinePath);
        if ((fact.Stat.Mode & 0x1ff) != (int)PrivateFile) throw new IOException("Private baseline file required");
        var metadata = fact.Stat;
        return (fact.Bytes, () => LinuxSourceFiles.VerifyMetadata(BaselinePath, metadata));
    }

    public override void VerifyJournal(FileStream stream)
    {
        VerifyDirectory();
        string path = Path.Combine(root, "confirmed.journal");
        LinuxSourceFiles.VerifyLease(path, stream);
        if (File.GetUnixFileMode(path) != PrivateFile) throw new IOException("Private journal file required");
    }

    public override void CompleteInitialization()
    {
        LinuxSourceFiles.FlushDirectory(root);
        LinuxSourceFiles.FlushDirectory(Path.GetDirectoryName(root)!);
    }

    public override void Dispose() => lease.Dispose();
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsTargetJournalDirectory : TargetJournalDirectory
{
    readonly List<SafeFileHandle> directories = [];
    readonly WindowsFixtureFiles.Identity identity;
    readonly byte[] security;
    byte[]? journalSecurity;
    FileStream? baselineHandle;

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public int InheritHandle;
    }

    public WindowsTargetJournalDirectory(string root, bool create) : base(root)
    {
        try
        {
            WindowsFixtureFiles.PinNtfsParent(root, directories, pinDirectory: true);
            using var user = WindowsIdentity.GetCurrent();
            var sid = user.User ?? throw new IOException("Windows account has no SID");
            if (create)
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
                        WindowsFixtureFiles.CreateFreshDirectory(root, pointer);
                    }
                    finally { Marshal.FreeHGlobal(pointer); }
                }
                finally { pinned.Free(); }
            }
            var handle = WindowsFixtureFiles.Open(root, true, pinDirectory: true);
            directories.Add(handle);
            identity = WindowsFixtureFiles.DirectoryIdentity(handle);
            var observed = new DirectoryInfo(root).GetAccessControl();
            var rules = observed.GetAccessRules(true, true, typeof(SecurityIdentifier));
            if (!Equals(observed.GetOwner(typeof(SecurityIdentifier)), sid) ||
                !observed.AreAccessRulesProtected || rules.Count != 1 ||
                rules[0] is not FileSystemAccessRule { AccessControlType: AccessControlType.Allow } rule ||
                !Equals(rule.IdentityReference, sid))
                throw new IOException("Private Windows fixture ACL required");
            security = observed.GetSecurityDescriptorBinaryForm();
        }
        catch { Dispose(); throw; }
    }

    public override void VerifyDirectory()
    {
        using var current = WindowsFixtureFiles.Open(root, true, pinDirectory: true);
        if (WindowsFixtureFiles.DirectoryIdentity(current) != identity ||
            !new DirectoryInfo(root).GetAccessControl().GetSecurityDescriptorBinaryForm().AsSpan().SequenceEqual(security))
            throw new IOException("Private Windows fixture changed");
    }

    public override FileStream OpenJournal(bool create)
    {
        VerifyDirectory();
        string path = Path.Combine(root, "confirmed.journal");
        if (create)
        {
            using var initial = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            initial.Flush(true);
        }
        var stream = new FileStream(WindowsFixtureFiles.Open(path, false, requireWrite: true), FileAccess.ReadWrite, 1);
        try
        {
            journalSecurity = VerifyPrivateFile(stream);
            VerifyJournal(stream);
            return stream;
        }
        catch { stream.Dispose(); throw; }
    }

    static byte[] VerifyPrivateFile(FileStream stream)
    {
        using var user = WindowsIdentity.GetCurrent();
        var acl = stream.GetAccessControl();
        var rules = acl.GetAccessRules(true, true, typeof(SecurityIdentifier));
        if (!Equals(acl.GetOwner(typeof(SecurityIdentifier)), user.User) || rules.Count != 1 ||
            rules[0] is not FileSystemAccessRule { AccessControlType: AccessControlType.Allow } rule ||
            !Equals(rule.IdentityReference, user.User))
            throw new IOException("Private Windows store file ACL required");
        return acl.GetSecurityDescriptorBinaryForm();
    }

    public override (byte[] Bytes, Action Verify) OpenBaseline(byte[]? initial)
    {
        VerifyDirectory();
        if (initial is not null)
        {
            using var stream = new FileStream(BaselinePath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            stream.Write(initial);
            stream.Flush(true);
        }
        // Keep a delete/write-denying handle throughout the overlay session.
        var handle = WindowsFixtureFiles.ReadHandle(BaselinePath);
        try
        {
            _ = VerifyPrivateFile(handle);
            var fact = WindowsFixtureFiles.Capture(handle, maxBytes: 4 * 1024 * 1024);
            Verify();
            baselineHandle = handle;
            return (fact.Bytes, Verify);

            void Verify()
            {
                using var current = WindowsFixtureFiles.Open(BaselinePath, false, attributesOnly: true);
                if (WindowsFixtureFiles.DirectoryIdentity(current) != fact.Id)
                    throw new IOException("Windows baseline path changed");
                WindowsFixtureFiles.VerifyMetadata(handle, fact);
            }
        }
        catch { handle.Dispose(); throw; }
    }

    public override void VerifyJournal(FileStream stream)
    {
        VerifyDirectory();
        using var current = WindowsFixtureFiles.Open(Path.Combine(root, "confirmed.journal"), false, shareWrite: true, attributesOnly: true);
        WindowsFixtureFiles.VerifyOpenFile(stream.SafeFileHandle);
        if (WindowsFixtureFiles.DirectoryIdentity(current) != WindowsFixtureFiles.DirectoryIdentity(stream.SafeFileHandle) ||
            !stream.GetAccessControl().GetSecurityDescriptorBinaryForm().AsSpan().SequenceEqual(journalSecurity))
            throw new IOException("Windows journal identity or ACL changed");
    }

    public override void CompleteInitialization() => VerifyDirectory();

    public override void Dispose()
    {
        baselineHandle?.Dispose();
        for (int i = directories.Count - 1; i >= 0; i--) directories[i].Dispose();
        directories.Clear();
    }

}
