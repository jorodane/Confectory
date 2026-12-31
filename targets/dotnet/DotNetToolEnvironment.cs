using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using System.Security.Cryptography;
using System.Text.Json;

// This is the .NET target's own fingerprint contract. The Home child can
// verify the SDK for a prior link without installing or executing a compiler.
internal static class DotNetToolEnvironment
{
    internal sealed record Sdk(string DotNet, string Compiler, string[] Framework, string Runtime);
    internal static string Hash(string path)
    {
        using var input=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(input)).ToLowerInvariant();
    }
    private static Version VersionKey(string path) => Version.TryParse(Path.GetFileName(path), out var value) ? value : new Version(0, 0);
    private static string Resolve(string path)
    {
        var file = new FileInfo(Path.GetFullPath(path)); return file.ResolveLinkTarget(true)?.FullName ?? file.FullName;
    }
    internal static Sdk FindSdk()
    {
        string? executable = Environment.GetEnvironmentVariable("CONFECTORY_DOTNET");
        if (string.IsNullOrEmpty(executable) && Environment.ProcessPath is string process && Path.GetFileNameWithoutExtension(process) == "dotnet") executable = process;
        if (string.IsNullOrEmpty(executable))
        {
            string filename = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
            string? rootHint = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            executable = rootHint is not null && File.Exists(Path.Combine(rootHint, filename)) ? Path.Combine(rootHint, filename) : null;
            executable ??= (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator).Select(p => Path.Combine(p, filename)).FirstOrDefault(File.Exists);
        }
        if (string.IsNullOrEmpty(executable) || !File.Exists(executable)) throw new InvalidOperationException("Install the .NET 10 SDK or set CONFECTORY_DOTNET to its dotnet executable");
        string dotnet = Resolve(executable), root = Path.GetDirectoryName(dotnet)!;
        string sdkRoot = Path.Combine(root, "sdk");
        string? sdk = Directory.Exists(sdkRoot) ? Directory.EnumerateDirectories(sdkRoot, "10.*").Where(p => File.Exists(Path.Combine(p, "Roslyn", "bincore", "csc.dll"))).OrderBy(VersionKey).LastOrDefault() : null;
        if (sdk is null) throw new InvalidOperationException("The target pack requires an installed .NET 10 SDK, not only a runtime");
        string refsRoot = Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref");
        string? refs = Directory.Exists(refsRoot) ? Directory.EnumerateDirectories(refsRoot, "10.*").OrderBy(VersionKey).LastOrDefault() : null;
        if (refs is null) throw new InvalidOperationException("The SDK has no .NET 10 reference pack");
        string[] framework = Directory.GetFiles(Path.Combine(refs, "ref", "net10.0"), "*.dll").Order(StringComparer.Ordinal).ToArray();
        string runtimeRoot = Path.Combine(root, "shared", "Microsoft.NETCore.App");
        string? runtime = Directory.Exists(runtimeRoot) ? Directory.EnumerateDirectories(runtimeRoot, "10.*").OrderBy(VersionKey).LastOrDefault() : null;
        if (framework.Length == 0 || runtime is null) throw new InvalidOperationException("The SDK has no complete .NET 10 references/runtime");
        return new(dotnet, Path.Combine(sdk, "Roslyn", "bincore", "csc.dll"), framework, runtime);
    }
    internal static string Stamp(Sdk sdk)=>Stamp(sdk,Hash);
    internal static string Stamp(Sdk sdk,Func<string,string> read)
    {
        object[] FileHashes(IEnumerable<string> paths)=>paths.Select(p=>(object)new[]{Path.GetFileName(p),read(p)}).ToArray();
        var identity = new
        {
            version = 2, roslyn=FileHashes(new[]{typeof(Compilation).Assembly.Location,typeof(CSharpCompilation).Assembly.Location}), compiler = FileHashes(Directory.GetFiles(Path.GetDirectoryName(sdk.Compiler)!, "*.dll").Order(StringComparer.Ordinal)), framework = FileHashes(sdk.Framework),
            hostBinary = read(sdk.DotNet), runtime = new[] { Path.GetFileName(sdk.Runtime), read(Path.Combine(sdk.Runtime, "System.Private.CoreLib.dll")) },
            platform=Environment.OSVersion.Platform.ToString()
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity))).ToLowerInvariant();
    }
}
