using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Confectory.Headless.Contracts;

namespace Confectory.Headless.Core;

// Adapted from Confectory e1a1fa48 targets/dotnet/Program.cs: SDK
// discovery, byte fingerprint and the explicit csc response-file seam.
// No ProjectPack planning, packaging, linking or execution process.
internal sealed class RoslynCompiler
{
    private sealed record Sdk(string DotNet, string Compiler, string[] Framework, string Runtime);
    internal const string Flags = "C#12/nullable/warnings-as-errors/deterministic/library";
    internal const string Adapter = """
        using Confectory.Headless.Contracts;
        public sealed class Entry : IFunction
        {
            private static readonly System.Func<IReadOnlyData, long, long> Body = FunctionBody.Invoke;
            public long Invoke(IReadOnlyData data, long argument) => Body(data, argument);
        }
        """;

    internal sealed record Output(bool Success, string Diagnostics, string Fingerprint, byte[]? Assembly);
    internal int Invocations { get; private set; }
    internal static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    internal static string HashFile(string file) => Hash(File.ReadAllBytes(file));

    private static Version VersionKey(string path) =>
        Version.TryParse(Path.GetFileName(path), out var version) ? version : new Version(0, 0);

    private static Sdk FindSdk()
    {
        string? executable = Environment.GetEnvironmentVariable("CONFECTORY_DOTNET");
        if (string.IsNullOrEmpty(executable) && Environment.ProcessPath is string process &&
            Path.GetFileNameWithoutExtension(process) == "dotnet") executable = process;
        if (string.IsNullOrEmpty(executable))
        {
            string filename = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";
            string? rootHint = Environment.GetEnvironmentVariable("DOTNET_ROOT");
            executable = rootHint is not null && File.Exists(Path.Combine(rootHint, filename)) ? Path.Combine(rootHint, filename) : null;
            executable ??= (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
                .Select(p => Path.Combine(p, filename)).FirstOrDefault(File.Exists);
        }
        if (string.IsNullOrEmpty(executable) || !File.Exists(executable))
            throw new InvalidOperationException("Install .NET 10 SDK or set CONFECTORY_DOTNET");
        var file = new FileInfo(Path.GetFullPath(executable));
        string dotnet = file.ResolveLinkTarget(true)?.FullName ?? file.FullName;
        string root = Path.GetDirectoryName(dotnet)!;
        string sdkRoot = Path.Combine(root, "sdk");
        string? sdk = Directory.Exists(sdkRoot) ? Directory.EnumerateDirectories(sdkRoot, "10.*")
            .Where(p => File.Exists(Path.Combine(p, "Roslyn", "bincore", "csc.dll")))
            .Where(p => VersionKey(p).Major == 10).OrderBy(VersionKey).LastOrDefault() : null;
        string refsRoot = Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref");
        string? refs = Directory.Exists(refsRoot) ? Directory.EnumerateDirectories(refsRoot, "10.*")
            .Where(p => Directory.Exists(Path.Combine(p, "ref", "net10.0")))
            .OrderBy(VersionKey).LastOrDefault() : null;
        string runtimeRoot = Path.Combine(root, "shared", "Microsoft.NETCore.App");
        string? runtime = Directory.Exists(runtimeRoot) ? Directory.EnumerateDirectories(runtimeRoot, "10.*")
            .OrderBy(VersionKey).LastOrDefault() : null;
        if (sdk is null || refs is null || runtime is null) throw new InvalidOperationException("Complete .NET 10 SDK required");
        string[] framework = Directory.GetFiles(Path.Combine(refs, "ref", "net10.0"), "*.dll").Order(StringComparer.Ordinal).ToArray();
        if (framework.Length == 0) throw new InvalidOperationException("Reference pack missing");
        return new(dotnet, Path.Combine(sdk, "Roslyn", "bincore", "csc.dll"), framework, runtime);
    }

    internal static string ContractHash => HashFile(typeof(IFunction).Assembly.Location);

    internal string Fingerprint()
    {
        var sdk = FindSdk();
        var identity = new
        {
            compiler = Directory.GetFiles(Path.GetDirectoryName(sdk.Compiler)!, "*.dll").Order(StringComparer.Ordinal)
                .Select(p => new[] { Path.GetFileName(p), HashFile(p) }).ToArray(),
            framework = sdk.Framework.Select(p => new[] { Path.GetFileName(p), HashFile(p) }).ToArray(),
            hostBinary = HashFile(sdk.DotNet),
            runtime = HashFile(Path.Combine(sdk.Runtime, "System.Private.CoreLib.dll")),
            contract = ContractHash, adapter = Adapter, flags = Flags
        };
        return Hash(JsonSerializer.SerializeToUtf8Bytes(identity));
    }

    internal Output Compile(string source, string scratchRoot) =>
        CompileLibrary(new Dictionary<string, string> { ["FunctionBody.cs"] = source, ["Entry.cs"] = Adapter },
            "Implementation", [], scratchRoot, Fingerprint());

    internal Output CompileLibrary(IReadOnlyDictionary<string, string> sources, string name,
        IReadOnlyList<string> references, string scratchRoot, string fingerprint)
    {
        // Compiler discovery and full fingerprint are rechecked at dispatch.
        if (Fingerprint() != fingerprint) throw new InvalidOperationException("Compiler identity changed during build");
        var sdk = FindSdk();
        string directory = Path.Combine(scratchRoot, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string output = Path.Combine(directory, name + ".dll");
            var args = new List<string> { "-nologo", "-nostdlib+", "-langversion:12", "-deterministic+",
                "-optimize+", "-nullable:enable", "-warnaserror+", "-target:library", "-out:" + output };
            foreach (string path in sdk.Framework.Append(typeof(IFunction).Assembly.Location).Concat(references))
                args.Add("-reference:" + path);
            foreach (var source in sources.OrderBy(row => row.Key, StringComparer.Ordinal))
            {
                string path = Path.Combine(directory, source.Key);
                File.WriteAllText(path, source.Value);
                args.Add(path);
            }
            string response = Path.Combine(directory, "compiler.rsp");
            File.WriteAllLines(response, args.Select(QuoteResponse), new UTF8Encoding(false));
            var start = new ProcessStartInfo(sdk.DotNet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
            start.ArgumentList.Add(sdk.Compiler);
            start.ArgumentList.Add("-noconfig");
            start.ArgumentList.Add("@" + response);
            using var compiler = Process.Start(start) ?? throw new IOException("Could not start C# compiler");
            Invocations++;
            var stdout = compiler.StandardOutput.ReadToEndAsync();
            var stderr = compiler.StandardError.ReadToEndAsync();
            if (!compiler.WaitForExit(90_000))
            {
                compiler.Kill(true);
                compiler.WaitForExit();
                throw new TimeoutException("C# compilation exceeded 90s");
            }
            string diagnostic = (stdout.GetAwaiter().GetResult() + "\n" + stderr.GetAwaiter().GetResult()).Trim();
            return compiler.ExitCode == 0
                ? new(true, diagnostic, fingerprint, File.ReadAllBytes(output))
                : new(false, diagnostic, fingerprint, null);
        }
        finally { Directory.Delete(directory, true); }
    }

    private static string QuoteResponse(string argument)
    {
        if (argument.IndexOfAny(['\r', '\n', '\0', '"']) >= 0 || argument.EndsWith("\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid compiler argument");
        return "\"" + argument + "\"";
    }
}
