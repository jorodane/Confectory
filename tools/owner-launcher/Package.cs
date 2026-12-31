using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

static class Package
{
    static readonly string RuntimeRoot=Path.GetFullPath(Path.Join(RuntimeEnvironment.GetRuntimeDirectory(),"..","..",".."));
    internal static string DotNet=>Path.Join(RuntimeRoot,OperatingSystem.IsWindows()?"dotnet.exe":"dotnet");
    internal static string ChildDirectory=>OperatingSystem.IsWindows()?Environment.SystemDirectory:RuntimeRoot;

    internal static void CheckDirectory(string path)
    {
        if(OperatingSystem.IsWindows()) WindowsLocalPath.Native(path);
        for(var dir=new DirectoryInfo(path);dir!=null;dir=dir.Parent)
            if((File.GetAttributes(dir.FullName)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
                throw new IOException("A real directory without junctions or links is required");
    }

    internal static void Prepare()
    {
        if(!File.Exists(DotNet) || !Directory.EnumerateDirectories(Path.Join(RuntimeRoot,"sdk"),"10.*").Any() ||
           !Directory.EnumerateDirectories(Path.Join(RuntimeRoot,"shared","Microsoft.AspNetCore.App"),"10.*").Any())
            throw new IOException("The .NET 10 SDK and ASP.NET Core 10 must be installed beside the selected runtime.");
        foreach(var key in new[]{"DOTNET_CLI_TELEMETRY_OPTOUT","DOTNET_NOLOGO","DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE"})
            Environment.SetEnvironmentVariable(key,"1");
        foreach(var key in new[]{"DOTNET_GENERATE_ASPNET_CERTIFICATE","DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"})
            Environment.SetEnvironmentVariable(key,"false");
        foreach(var key in new[]{"ASPNETCORE_URLS","ASPNETCORE_HTTP_PORTS","ASPNETCORE_HTTPS_PORTS"})
            Environment.SetEnvironmentVariable(key,null);
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    internal static string BrowserProfile(string work)
    {
        var data=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        CheckDirectory(data);
        var identity=new UTF8Encoding(false,true).GetBytes(work);
        var root=Path.Join(data,"Confectory-Isolated-Packs");
        Directory.CreateDirectory(root);
        CheckDirectory(root);
        var profile=Path.Join(root,Convert.ToHexStringLower(SHA256.HashData(identity)));
        var key=Path.Join(profile,"workspace");
        bool fresh=!Directory.Exists(profile);
        Directory.CreateDirectory(profile);
        CheckDirectory(profile);
        if(fresh){using var marker=WindowsOwnedFile.CreateNew(key);marker.Write(identity);}
        if((File.GetAttributes(key)&FileAttributes.ReparsePoint)!=0 ||
           new FileInfo(key).Length!=identity.Length || !File.ReadAllBytes(key).SequenceEqual(identity))
            throw new IOException("Browser profile identity mismatch");
        return profile;
    }
}
