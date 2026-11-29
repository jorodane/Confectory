using System.Text.Json;
using Confectory.Core;
using NewCore = global::Confectory.Headless.Core;

namespace Confectory.Headless.Legacy;

public sealed partial class LegacyWorkspace
{
    // Explicit compatibility slice for one existing (long) -> long contract.
    // It does not execute the legacy buildtarget tool, legacy entry, imported
    // providers, blueprint graphs or other existing source automatically.
    public LegacyCompilation Compile(string function, string provider, string target)
    {
        lock (gate)
        {
            var read = Read();
            var registry = read.Registry!;
            if (!registry.Project.Targets.TryGetValue(target, out var targetReference))
                throw new InvalidOperationException("Target is not declared by the source ProjectPack");
            string source = registry.Project.Namespace + "::<project>";
            _ = registry.Get(targetReference.Id, "buildtarget", source, targetReference.Loc);
            var declaration = registry.Get(function, "function", source);
            var implementation = registry.Get(provider, "implementation", source);
            _ = registry.Implementation(function, provider, source, implementation.Loc);
            if (declaration.Provides.TryGetValue(function, out var binding) && binding.Id != provider)
                throw new InvalidOperationException("Explicit provider differs from the function's declared provider");
            if (!Supported(declaration) || !Supported(implementation) || implementation.Imports.Count != 0 ||
                declaration.Provides.Keys.Any(id => id != function) || implementation.Provides.Count != 0)
                throw new InvalidOperationException("Unsupported legacy function semantics: only direct synchronous (long) -> long C# bodies without imports, structural dependencies or additional bindings");
            string bodyTarget = implementation.Bodies.ContainsKey(target) ? target : "common";
            if (!implementation.Bodies.TryGetValue(bodyTarget, out var body))
                throw new InvalidOperationException("Missing selected target and common body");
            if (body.SourceKind != "csharp") throw new InvalidOperationException("Blueprint body is outside the compatibility compile slice");
            string bodyPath = PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
            byte[] bodyBytes = read.Read(bodyPath);
            string bodyText = LegacyRead.Decode(bodyBytes);
            // Preserve the body statements and its authored parameter name.
            // The generated outer adapter supplies only the explicit scalar.
            string parameter = implementation.Signature!.Args[0].Name;
            string mapping = JsonSerializer.Serialize(bodyPath);
            string wrapper = $$"""
                // Legacy selection: {{function}} with {{provider}} for {{target}} via {{bodyTarget}}
                using System;
                using Confectory.Headless.Contracts;
                public static class FunctionBody
                {
                    public static long Invoke(IReadOnlyData data, long argument) => Body(argument);
                    private static long Body(long {{parameter}})
                    {
                #line 1 {{mapping}}
                {{bodyText}}
                #line default
                    }
                }
                """;
            read.VerifySources();
            using var project = OpenExecution(create: true);
            if (project.Revision == 0) project.CreateInstance("LegacyInput", project.Revision);
            project.SaveFunction(function, wrapper, project.Revision);
            var result = project.Compile(function, project.Revision);
            if (!result.Success) return new(false, result.Diagnostics, null, project.Counters.CompilerInvocations);
            read.VerifySources();
            var artifact = new LegacyArtifact(function, provider, target, bodyTarget, JsonData.HashBytes(bodyBytes), result.Artifact!);
            var next = Clone();
            next.Artifacts[artifact.Artifact.Id] = artifact;
            Persist(next);
            return new(true, result.Diagnostics, artifact, project.Counters.CompilerInvocations);
        }
    }

    private static bool Supported(Element value) =>
        value.Signature is { Return: "long", Args.Count: 1 } &&
        value.Signature.Args[0].Type == "long" && value.Signature.Args[0].Mode is null &&
        value.Parent is null && value.Modules.Count == 0 && value.Includes.Count == 0 &&
        value.Uses.Count == 0 && value.Contains.Count == 0 && value.Values.Count == 0;

    private NewCore.Project OpenExecution(bool create)
    {
        string directory = Path.Combine(root, "execution");
        if (PackPaths.Resolve(directory) != directory) throw new InvalidOperationException("Execution directory may not be linked");
        if (!create && !File.Exists(Path.Combine(directory, "project.json")))
            throw new InvalidOperationException("Compiled execution workspace is missing");
        return NewCore.Project.Open(directory);
    }

    public NewCore.ExecutionResult Run(string artifactId, long argument)
    {
        lock (gate)
        {
            _ = Read();
            if (!state.Artifacts.TryGetValue(artifactId, out var receipt))
                throw new InvalidOperationException("Explicit successful legacy compilation receipt required");
            using var project = OpenExecution(create: false);
            return project.Execute(receipt.Function, artifactId, "LegacyInput", argument);
        }
    }

    public NewCore.ExecutionResult RunFromObject(string artifactId, string id, string field)
    {
        lock (gate)
        {
            var value = ReadScalar(id, field);
            if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long argument))
                throw new InvalidOperationException("Run input must be a saved integral scalar");
            return Run(artifactId, argument);
        }
    }
}
