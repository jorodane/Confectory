using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Confectory.Core;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;

[SupportedOSPlatform("windows")]
internal sealed class WindowsProjectSource : IDisposable
{
    const int MaxFiles = 512;
    const int MaxFileBytes = 4 * 1024 * 1024;
    const int MaxBytes = 16 * 1024 * 1024;
    readonly string root;
    readonly SecurityIdentifier owner;
    readonly SecurityIdentifier? defaultOwner;
    readonly List<SafeFileHandle> ancestors = [];
    readonly Dictionary<string, SafeFileHandle> directories = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, Observation> documents = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<WindowsFixtureFiles.Identity> identities = [];
    int totalBytes;

    sealed record Observation(FileStream Handle, WindowsFixtureFiles.Fact Fact);

    public WindowsProjectSource(string root, string destination)
    {
        this.root = root;
        using var identity = WindowsIdentity.GetCurrent();
        owner = identity.User ?? throw new IOException("Windows account has no SID");
        defaultOwner = identity.Owner;
        try
        {
            WindowsFixtureFiles.PinNtfsParent(root, ancestors, pinDirectory: true);
            Pin(root);
            var sourceIdentity = WindowsFixtureFiles.DirectoryIdentity(directories[root]);
            var storeParents = new List<SafeFileHandle>();
            try
            {
                WindowsFixtureFiles.PinNtfsParent(destination, storeParents, pinDirectory: true);
                if (storeParents.Any(handle => WindowsFixtureFiles.DirectoryIdentity(handle) == sourceIdentity))
                    throw new IOException("Project source and overlay store must be disjoint");
            }
            finally
            {
                foreach (var handle in storeParents) handle.Dispose();
            }
        }
        catch { Dispose(); throw; }
    }

    void Pin(string path)
    {
        if (!directories.ContainsKey(path))
            directories.Add(path, WindowsFixtureFiles.Open(path, directory: true, pinDirectory: true));
    }

    public byte[] Observe(string relative)
    {
        string path = Path.GetFullPath(Path.Combine(root, relative));
        if (documents.ContainsKey(path) || documents.Count == MaxFiles)
            throw new InvalidDataException("Duplicate import path or file budget exceeded");
        string current = root;
        string parent = Path.GetDirectoryName(path)!;
        string relativeParent = Path.GetRelativePath(root, parent);
        if (relativeParent != ".")
        {
            foreach (string component in relativeParent.Split(Path.DirectorySeparatorChar))
            {
                current = Path.Combine(current, component);
                Pin(current);
            }
        }
        var handle = new FileStream(WindowsFixtureFiles.Open(path, directory: false, readOnlySource: true), FileAccess.Read);
        try
        {
            var observedOwner=handle.GetAccessControl().GetOwner(typeof(SecurityIdentifier));
            if (!Equals(observedOwner, owner))
                throw new IOException("Import requires locally owned files (owner_not_current_user; "+
                    "owner_matches_token_default=" + (defaultOwner is not null&&Equals(observedOwner,defaultOwner)) +
                    "; token_default_is_current_user=" + Equals(defaultOwner,owner) +
                    "; owner_is_administrators_group=" + (observedOwner is SecurityIdentifier sid&&sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)) + ")");
            var fact = WindowsFixtureFiles.Capture(handle, maxBytes: Math.Min(MaxFileBytes, MaxBytes - totalBytes));
            if (!identities.Add(fact.Id)) throw new InvalidDataException("Duplicate import file identity");
            totalBytes += fact.Bytes.Length;
            documents.Add(path, new(handle, fact));
            return fact.Bytes;
        }
        catch { handle.Dispose(); throw; }
    }

    public byte[] ReadObserved(string path) =>
        documents.TryGetValue(Path.GetFullPath(path), out var observed) ? observed.Fact.Bytes :
            throw new IOException("Unobserved import source");

    public string Authority(string projectFile) => JsonData.Digest(new
    {
        root, projectFile,
        files = documents.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(pair =>
            new { path = Path.GetRelativePath(root, pair.Key), pair.Value.Fact.Id, pair.Value.Fact.Attributes,
                acl = JsonData.HashBytes(pair.Value.Fact.Security), hash = JsonData.HashBytes(pair.Value.Fact.Bytes) })
    });

    public void VerifyCurrent()
    {
        foreach (var (path, pinned) in directories)
        {
            using var current = WindowsFixtureFiles.Open(path, directory: true, pinDirectory: true);
            if (WindowsFixtureFiles.DirectoryIdentity(pinned) != WindowsFixtureFiles.DirectoryIdentity(current))
                throw new IOException("Observed Windows directory changed");
        }
        foreach (var (path, observed) in documents)
        {
            using var current = new FileStream(WindowsFixtureFiles.Open(path, directory: false, readOnlySource: true), FileAccess.Read);
            if (!WindowsFixtureFiles.Same(observed.Fact, WindowsFixtureFiles.Capture(current, maxBytes: MaxFileBytes)))
                throw new IOException("Observed Windows import source changed");
        }
    }

    public void Dispose()
    {
        foreach (var observed in documents.Values) observed.Handle.Dispose();
        foreach (var handle in directories.Values.Reverse()) handle.Dispose();
        foreach (var handle in ancestors.AsEnumerable().Reverse()) handle.Dispose();
    }
}
