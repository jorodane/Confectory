using System.Diagnostics;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Explicit local operator-selected runtime data only. No browser path,
// editor journal, compiler, export or arbitrary runtime handle persistence.
internal static class RuntimeCheckpointLaunch
{
    const string RootName="CONFECTORY_RUNTIME_CHECKPOINT_ROOT",IdName="CONFECTORY_RUNTIME_CHECKPOINT_ID",BindingName="CONFECTORY_RUNTIME_CHECKPOINT_BINDING";
    const string Prefix="CONFECTORY_RUNTIME_CHECKPOINT_";
    static bool Ambient(string name)=>name.StartsWith(Prefix,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
    internal static string RequireRoot(string path)
    {
        if(!Path.IsPathFullyQualified(path))throw new InvalidDataException("Absolute host-selected runtime checkpoint directory required");
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if(!Directory.Exists(root)||PackPaths.Resolve(root)!=root||new DirectoryInfo(root).LinkTarget is not null)
            throw new IOException("Existing unlinked runtime checkpoint directory required");
        _=Binding(root);
        return root;
    }
    internal static string Binding(string root)
    {
        if(OperatingSystem.IsLinux())
        {
            var stat=LinuxSourceFiles.ObserveOwnedDirectory(root);
            return JsonData.Digest(new{platform="linux",stat.Uid,stat.Inode,stat.DeviceMajor,stat.DeviceMinor});
        }
        if(OperatingSystem.IsWindows())
        {
            using var handle=WindowsFixtureFiles.Open(root,true,pinDirectory:true);
            var id=WindowsFixtureFiles.DirectoryIdentity(handle);
            return JsonData.Digest(new{platform="windows",id.Volume,id.High,id.Low});
        }
        throw new PlatformNotSupportedException("Native desktop runtime checkpoint storage required");
    }
    internal static string Identity(string project,string source,string store,string root)=>JsonData.Digest(new{project,source,store,root});
    internal static void RemoveAmbient(ProcessStartInfo start)
    {
        foreach(string name in start.Environment.Keys.Where(Ambient).ToArray())start.Environment.Remove(name);
    }
    internal static void Apply(ProcessStartInfo start,string root,string identity,string binding)
    {
        root=RequireRoot(root);
        if(Binding(root)!=binding)throw new IOException("Approved runtime checkpoint directory identity changed");
        start.Environment[RootName]=root;start.Environment[IdName]=identity;start.Environment[BindingName]=binding;
    }
    internal static Dictionary<string,string>? TakeLaunchEnvironment()
    {
        string? root=Environment.GetEnvironmentVariable(RootName),identity=Environment.GetEnvironmentVariable(IdName),binding=Environment.GetEnvironmentVariable(BindingName);
        foreach(string name in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(Ambient).ToArray())
            Environment.SetEnvironmentVariable(name,null);
        if(root is null&&identity is null&&binding is null)return null;
        if(root is null||identity is not {Length:64}||!identity.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new InvalidDataException("Exact host-owned runtime checkpoint identity required");
        root=RequireRoot(root);
        if(binding is null||Binding(root)!=binding)throw new IOException("Approved runtime checkpoint directory identity changed");
        return new(StringComparer.Ordinal){{RootName,root},{IdName,identity}};
    }
}
