using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Deliberately separate from incremental artifacts and overlay edits.
// Calls the actual legacy Builder, which owns the ABI, pack grouping, cache,
// link resources and target packaging. The selected project must be trusted.
public static class LegacyFinalBuild
{
    public static JsonObject Build(string source, string target, string expectedRevision)
        => Build(source, target, expectedRevision, modsEnabled: false);

    public static JsonObject Build(string source, string target, string expectedRevision, bool modsEnabled)
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Explicit final Build is verified only on Linux");
        if (target is not ("portable" or "linux"))
            throw new InvalidOperationException("Only the existing portable and Linux .NET final targets are supported");
        string manifest = Path.GetFullPath(source);
        if (!StringComparer.Ordinal.Equals(PackPaths.Resolve(manifest), manifest))
            throw new IOException("Project manifest may not be linked");
        string root = Path.GetDirectoryName(manifest)!;
        LinuxSourceFiles.RequireDirectories(root);
        string metadata = Path.Combine(root, ".confectory");
        if (new DirectoryInfo(metadata).LinkTarget is not null)
            throw new IOException("Build metadata directory may not be linked");
        Directory.CreateDirectory(metadata);
        LinuxSourceFiles.RequireDirectories(metadata);
        string leasePath = Path.Combine(metadata, "source-transaction.lock");
        using var lease = LinuxSourceFiles.AcquireLease(leasePath);

        var read = new LegacyRead(manifest, null, LinuxSourceFiles.ReadSnapshot);
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required for final Build");
        if (read.Snapshot.Revision != expectedRevision)
            throw new InvalidOperationException("Stale saved source revision");
        if (!registry.Project.SupportsStandalone)
            throw new InvalidOperationException("Standalone ProjectPack required for final Build");
        if (!registry.Project.Targets.TryGetValue(target, out var targetRef))
            throw new BuildError("MISSING_TARGET", $"No build-target mapping for {target}", registry.Project.Loc);
        string expectedTarget = "Confectory.Build.DotNet::" + (target == "portable" ? "Portable" : "Linux");
        var tool = registry.Effective(registry.Get(targetRef.Id, "buildtarget",
            registry.Project.Namespace + "::<project>", targetRef.Loc).Id);
        if (tool.Id != expectedTarget || Path.GetFileName(tool.Tool) != "Confectory.Build.DotNet.dll" ||
            !tool.Options.TryGetValue("mode", out var mode) || mode != target)
            throw new InvalidOperationException("Existing .NET target declaration required");

        // Pre-observe the precise selected body/graph inputs using the existing
        // planner. Do not read or compile unused implementation bodies.
        var plan = new Planner(registry, target).Plan();
        foreach (var implementation in plan.Implementations.Values)
        {
            var body = implementation.Bodies.GetValueOrDefault(target) ?? implementation.Bodies.GetValueOrDefault("common");
            if (body is null || body.SourceKind is not ("csharp" or "blueprint"))
                throw new InvalidOperationException("Selected C# or existing Blueprint body required");
            string path = PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
            _ = read.Read(path);
        }
        read.VerifySources();
        LinuxSourceFiles.VerifyLease(leasePath, lease);

        // All physical compilation, reference assemblies, public linkage and
        // executable packaging remain the legacy implementation and report.
        // Empty presentation-tool argument explicitly disables the optional
        // desktop editor preview resource path.
        var report = new Builder(manifest, target).Build(modsEnabled, editorPresentationTool: "");
        LinuxSourceFiles.VerifyLease(leasePath, lease);
        // The original BlueprintCompilation owns graph traversal, node
        // ownership, definition hashes, missing-node behavior and lowering.
        // Recheck its actual published observation receipt, not a second
        // guessed graph input inventory.
        if (report["blueprints"] is JsonObject blueprints)
            foreach (var item in blueprints)
            {
                foreach (var input in item.Value!["inputs"]!.AsArray())
                {
                    string path = Path.GetFullPath(Path.Combine(root, input!["path"]!.GetValue<string>()));
                    if (JsonData.HashBytes(read.Read(path)) != input["sha256"]!.GetValue<string>())
                        throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Blueprint receipt input changed before final Build acknowledgement", new(path));
                }
                foreach (var missing in item.Value!["missingInputs"]?.AsArray() ?? new JsonArray())
                {
                    string path = Path.GetFullPath(Path.Combine(root, missing!["path"]!.GetValue<string>()));
                    if (File.Exists(path))
                        throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Previously missing Blueprint input appeared before acknowledgement", new(path));
                }
            }
        read.VerifySources();
        return report;
    }
}
