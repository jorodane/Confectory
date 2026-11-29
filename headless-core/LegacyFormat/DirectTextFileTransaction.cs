using Confectory.Core;
namespace Confectory.Headless.Legacy;

[System.Runtime.Versioning.SupportedOSPlatform("linux")]
internal static class DirectTextFileTransaction
{
    internal sealed record Observation<T>(string Path, LinuxSourceFiles.Fact Fact, T Snapshot, string Revision, string Boundary);
    internal static (bool Changed, T Snapshot) Save<T>(string source, string expectedRevision,
        Func<string, Observation<T>> observe, Func<Observation<T>, byte[]> prepare)
    {
        string manifest = Path.GetFullPath(source);
        string root = Path.GetDirectoryName(manifest)!;
        LinuxSourceFiles.RequireDirectories(root);
        if (PackPaths.Resolve(manifest) != manifest) throw new IOException("Project manifest may not be linked");
        string metadata = Path.Combine(root, ".confectory");
        if (new DirectoryInfo(metadata).LinkTarget is not null) throw new IOException("Source lease directory may not be linked");
        Directory.CreateDirectory(metadata);
        LinuxSourceFiles.RequireDirectories(metadata);
        string leasePath = Path.Combine(metadata, "source-transaction.lock");
        using var lease = LinuxSourceFiles.AcquireLease(leasePath);
        var original = observe(manifest);
        if (original.Revision != expectedRevision) throw new InvalidOperationException("Stale text source revision; text retained");
        byte[] bytes = prepare(original);
        if (bytes.Length > 4 * 1024 * 1024) throw new ArgumentException("Body exceeds direct Save byte budget");
        void CheckCurrent()
        {
            LinuxSourceFiles.VerifyLease(leasePath, lease);
            var fresh = observe(manifest);
            if (fresh.Path != original.Path || fresh.Revision != expectedRevision ||
                !LinuxSourceFiles.Same(original.Fact, fresh.Fact))
                throw new IOException("Body or declaration changed before Save; text retained");
        }
        if (bytes.AsSpan().SequenceEqual(original.Fact.Bytes))
        {
            CheckCurrent();
            return (false, original.Snapshot);
        }
        string path = original.Path, dir = Path.GetDirectoryName(path)!;
        string temp = Path.Combine(dir, ".headless-body-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool created = false, replaced = false;
        try
        {
            using (var stream = new FileStream(temp, new FileStreamOptions { Access = FileAccess.Write,
                Mode = FileMode.CreateNew, Share = FileShare.None, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
            {
                created = true;
                stream.Write(bytes);
                File.SetUnixFileMode(temp, (UnixFileMode)(original.Fact.Stat.Mode & 0x1ff));
                stream.Flush(true);
            }
            var staged = LinuxSourceFiles.Capture(temp);
            if (staged.Stat.Mode != original.Fact.Stat.Mode || staged.Stat.Uid != original.Fact.Stat.Uid ||
                staged.Stat.Gid != original.Fact.Stat.Gid || !staged.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Cannot preserve ordinary body metadata and exact bytes");
            LinuxSourceFiles.FlushDirectory(dir);
            CheckCurrent();
            if (!LinuxSourceFiles.Same(staged, LinuxSourceFiles.Capture(temp))) throw new IOException("Staged body changed");
            LinuxSourceFiles.Replace(temp, path);
            replaced = true;
            LinuxSourceFiles.FlushDirectory(dir);
            var reopened = observe(manifest);
            if (reopened.Path != path || !LinuxSourceFiles.SameIdentity(staged.Stat, reopened.Fact.Stat) ||
                reopened.Fact.Stat.Mode != staged.Stat.Mode || reopened.Fact.Stat.Uid != staged.Stat.Uid ||
                reopened.Fact.Stat.Gid != staged.Stat.Gid || !reopened.Fact.Bytes.AsSpan().SequenceEqual(bytes) ||
                reopened.Boundary != original.Boundary)
                throw new IOException("Body or declaration changed before acknowledgement");
            return (true, reopened.Snapshot);
        }
        catch (Exception error) when (replaced)
        {
            throw new DirectSaveOutcomeException("Body was replaced but verification failed; inspect before retrying", error);
        }
        finally { if (created && !replaced && File.Exists(temp)) File.Delete(temp); }
    }
}
