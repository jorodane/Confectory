using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;

internal sealed class TargetStorageException(string code, Exception? cause = null) : IOException(code, cause)
{
    public string Code { get; } = code;
    public int? NativeCode { get; } = cause switch
    {
        Win32Exception native => native.NativeErrorCode,
        { InnerException: Win32Exception native } => native.NativeErrorCode,
        not null when OperatingSystem.IsWindows() && (cause.HResult & unchecked((int)0xffff0000)) == unchecked((int)0x80070000)
            => cause.HResult & 0xffff,
        _ => null
    };

    public static T At<T>(string code, Func<T> operation)
    {
        try { return operation(); }
        catch (Exception error) when (error is not TargetStorageException && error is (IOException or UnauthorizedAccessException))
        {
            string reason = OperatingSystem.IsWindows() && error is WindowsFixtureFiles.Rejected rejected ? code + "." + rejected.Code : code;
            throw new TargetStorageException(reason, error);
        }
    }

    public static void At(string code, Action operation) => At(code, () => { operation(); return true; });
}

internal abstract class TargetFieldFile
{
    // Return the bytes independently observed after replacement.
    public abstract byte[] Replace(byte[] bytes);
}

internal abstract class TargetFieldStore : IDisposable
{
    public static TargetFieldStore Create(string directory)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (OperatingSystem.IsLinux()) return new LinuxTargetFieldStore(root);
        if (OperatingSystem.IsWindows()) return new WindowsTargetFieldStore(root);
        throw new PlatformNotSupportedException();
    }

    public abstract TargetFieldFile CreateField(string name, byte[] bytes);
    public abstract void CompleteInitialization();
    public abstract void Dispose();

    protected static void WriteNew(string path, byte[] bytes, UnixFileMode? mode = null)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (OperatingSystem.IsLinux() && mode.HasValue) options.UnixCreateMode = mode.Value;
        using var stream = new FileStream(path, options);
        stream.Write(bytes);
        stream.Flush(true);
    }
}

[SupportedOSPlatform("linux")]
internal sealed class LinuxTargetFieldStore : TargetFieldStore
{
    const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    const UnixFileMode FileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    readonly string root, leasePath;
    readonly FileStream lease;

    public LinuxTargetFieldStore(string root)
    {
        this.root = root;
        LinuxSourceFiles.RequireDirectories(Path.GetDirectoryName(root)!);
        LinuxSourceFiles.CreatePrivateDirectory(root);
        leasePath = Path.Combine(root, ".writer");
        WriteNew(leasePath, [], FileMode);
        lease = LinuxSourceFiles.AcquireLease(leasePath);
    }

    public override TargetFieldFile CreateField(string name, byte[] bytes)
    {
        string path = Path.Combine(root, name);
        WriteNew(path, bytes, FileMode);
        return new Field(this, path, LinuxSourceFiles.Capture(path));
    }

    public override void CompleteInitialization() => LinuxSourceFiles.FlushDirectory(root);
    public override void Dispose() => lease.Dispose();

    sealed class Field(LinuxTargetFieldStore store, string path, LinuxSourceFiles.Fact accepted) : TargetFieldFile
    {
        public override byte[] Replace(byte[] bytes)
        {
            LinuxSourceFiles.RequireDirectories(store.root);
            if (File.GetUnixFileMode(store.root) != Private) throw new IOException("Private store changed");
            LinuxSourceFiles.VerifyLease(store.leasePath, store.lease);
            var original = TargetStorageException.At("field_observation_failed", () => LinuxSourceFiles.Capture(path));
            if (!LinuxSourceFiles.Same(accepted, original)) throw new TargetStorageException("field_changed");
            string stage = Path.Combine(store.root, ".stage-" + Guid.NewGuid().ToString("N"));
            WriteNew(stage, bytes, FileMode);
            var staged = LinuxSourceFiles.Capture(stage);
            if (staged.Stat.Mode != original.Stat.Mode || staged.Stat.Uid != original.Stat.Uid ||
                staged.Stat.Gid != original.Stat.Gid || !staged.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Staged field metadata changed");
            LinuxSourceFiles.FlushDirectory(store.root);
            LinuxSourceFiles.VerifyLease(store.leasePath, store.lease);
            if (!LinuxSourceFiles.Same(original, LinuxSourceFiles.Capture(path)) ||
                !LinuxSourceFiles.Same(staged, LinuxSourceFiles.Capture(stage)))
                throw new IOException("Field changed before replacement");
            LinuxSourceFiles.Replace(stage, path);
            LinuxSourceFiles.FlushDirectory(store.root);
            var actual = LinuxSourceFiles.Capture(path);
            if (!LinuxSourceFiles.SameIdentity(staged.Stat, actual.Stat) || actual.Stat.Mode != staged.Stat.Mode ||
                actual.Stat.Uid != staged.Stat.Uid || actual.Stat.Gid != staged.Stat.Gid ||
                !actual.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Persisted field verification failed");
            accepted = actual;
            return actual.Bytes;
        }
    }
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsTargetFieldStore : TargetFieldStore
{
    readonly string root;
    readonly List<SafeFileHandle> directories = [];
    readonly WindowsFixtureFiles.Identity identity;
    readonly byte[] security;

    [StructLayout(LayoutKind.Sequential)]
    struct SecurityAttributes
    {
        public int Length;
        public IntPtr Descriptor;
        public int InheritHandle;
    }

    public WindowsTargetFieldStore(string root)
    {
        this.root = root;
        try
        {
            WindowsFixtureFiles.PinNtfsParent(root, directories, pinDirectory: true);
            using var user = WindowsIdentity.GetCurrent();
            var sid = user.User ?? throw new IOException("Windows account has no SID");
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

    void VerifyDirectory()
    {
        using var current = WindowsFixtureFiles.Open(root, true, pinDirectory: true);
        if (WindowsFixtureFiles.DirectoryIdentity(current) != identity ||
            !new DirectoryInfo(root).GetAccessControl().GetSecurityDescriptorBinaryForm().AsSpan().SequenceEqual(security))
            throw new IOException("Private Windows fixture changed");
    }

    public override TargetFieldFile CreateField(string name, byte[] bytes)
    {
        VerifyDirectory();
        string path = Path.Combine(root, name);
        WriteNew(path, bytes);
        return new Field(this, path, WindowsFixtureFiles.CapturePath(path));
    }

    public override void CompleteInitialization() => VerifyDirectory();

    public override void Dispose()
    {
        for (int i = directories.Count - 1; i >= 0; i--) directories[i].Dispose();
        directories.Clear();
    }

    sealed class Field(WindowsTargetFieldStore store, string path, WindowsFixtureFiles.Fact accepted) : TargetFieldFile
    {
        public override byte[] Replace(byte[] bytes)
        {
            TargetStorageException.At("store_verification_failed", store.VerifyDirectory);
            using (TargetStorageException.At("write_access_failed", () =>
                WindowsFixtureFiles.Open(path, false, requireWrite: true))) { }
            using var originalHandle = TargetStorageException.At("field_open_failed", () =>
                WindowsFixtureFiles.ReadHandle(path, allowDelete: true));
            var original = TargetStorageException.At("field_observation_failed", () =>
                WindowsFixtureFiles.Capture(originalHandle));
            if (!WindowsFixtureFiles.Same(accepted, original))
                throw new TargetStorageException("field_changed");

            // Keep both the replacement and its backup alongside the original.
            // Crossing an inheritance boundary during replacement can change
            // the security descriptor of the previous record.
            string operation = Path.Combine(store.root, ".replace-" + Guid.NewGuid().ToString("N"));
            string stage = operation + ".candidate";
            string backup = operation + ".previous";
            TargetStorageException.At("stage_write_failed", () => WriteNew(stage, bytes));
            var staged = TargetStorageException.At("stage_observation_failed", () => WindowsFixtureFiles.CapturePath(stage));
            TargetStorageException.At("store_verification_failed", store.VerifyDirectory);
            TargetStorageException.At("pre_replace_observation_failed", () =>
            {
                if (!staged.Bytes.AsSpan().SequenceEqual(bytes) ||
                    !WindowsFixtureFiles.Same(original, WindowsFixtureFiles.CapturePath(path, allowDelete: true)) ||
                    !WindowsFixtureFiles.Same(staged, WindowsFixtureFiles.CapturePath(stage)))
                    throw new TargetStorageException("pre_replace_changed");
            });

            TargetStorageException.At("replace_failed", () => File.Replace(stage, path, backup, ignoreMetadataErrors: false));
            var previous = TargetStorageException.At("backup_observation_failed", () =>
                WindowsFixtureFiles.CapturePath(backup, allowDelete: true));
            using var actualHandle = TargetStorageException.At("replacement_open_failed", () =>
                WindowsFixtureFiles.ReadHandle(path));
            var actual = TargetStorageException.At("replacement_observation_failed", () =>
                WindowsFixtureFiles.Capture(actualHandle));
            TargetStorageException.At("store_verification_failed", store.VerifyDirectory);
            if (previous.Id != original.Id)
                throw new TargetStorageException("backup_identity_mismatch");
            if (previous.Attributes != original.Attributes)
                throw new TargetStorageException("backup_attributes_mismatch");
            if (!previous.Security.AsSpan().SequenceEqual(original.Security))
                throw new TargetStorageException("backup_acl_mismatch");
            if (previous.ModifiedHigh != original.ModifiedHigh || previous.ModifiedLow != original.ModifiedLow)
                throw new TargetStorageException("backup_timestamp_mismatch");
            if (!previous.Bytes.AsSpan().SequenceEqual(original.Bytes))
                throw new TargetStorageException("backup_bytes_mismatch");
            if (actual.Id != staged.Id)
                throw new TargetStorageException("replacement_identity_mismatch");
            if (actual.Attributes != original.Attributes)
                throw new TargetStorageException("replacement_attributes_mismatch");
            if (!actual.Security.AsSpan().SequenceEqual(original.Security))
                throw new TargetStorageException("replacement_acl_mismatch");
            if (!actual.Bytes.AsSpan().SequenceEqual(bytes))
                throw new TargetStorageException("replacement_bytes_mismatch");
            accepted = actual;
            return actual.Bytes;
        }
    }
}
