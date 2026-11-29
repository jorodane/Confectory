using System.Text.RegularExpressions;

namespace Confectory.Headless.Core;

public static class QualifiedId
{
    public static void CheckNamespace(string value)
    {
        if (!Regex.IsMatch(value, @"^[A-Za-z_][A-Za-z0-9_]*(\.[A-Za-z_][A-Za-z0-9_]*)*$") || value.Length > 256)
            throw new ArgumentException("Invalid pack namespace");
    }

    public static void Check(string value)
    {
        string[] parts = value.Split("::", StringSplitOptions.None);
        if (parts.Length != 2 || !Regex.IsMatch(parts[1], @"^[A-Za-z_][A-Za-z0-9_]*$") || parts[1].Length > 128)
            throw new ArgumentException("Element requires Namespace::Element identity");
        CheckNamespace(parts[0]);
    }

    public static string Pack(string id)
    {
        Check(id);
        return id[..id.IndexOf("::", StringComparison.Ordinal)];
    }
}

public sealed record PackDefinition(string Namespace, string Version, Dictionary<string, string> Dependencies);
public sealed record FunctionDeclaration(string Id);
public sealed record ImplementationDeclaration(string Id, string FunctionId, string[] ContractUses, Dictionary<string, string> Bodies);
public sealed record ProjectSelection(string Namespace, string[] Targets, Dictionary<string, string> Providers, string Entry);
public sealed record InformationField(string Name, string Type);
public sealed record EnumMember(string Name, long Value);
public sealed record ModuleMethod(string Name, string ReturnType, InformationField[] Parameters);
public sealed record NominalDeclaration(string Id, string Kind, InformationField[] Fields, EnumMember[] Members, ModuleMethod[] Methods);
public sealed record ContractArtifact(string Pack, string AssemblyName, string Key, string AssemblyHash, string[] Types);
public sealed record LinkArtifact(string Id, string BuildKey, string Project, string FunctionId, string ImplementationId, string Target, string BodyTarget,
    string SourceHash, string CompilerFingerprint, string ContractHash, string AssemblyHash,
    ContractArtifact[] Contracts);
public sealed record LinkCompileResult(bool Success, string Diagnostics, LinkArtifact? Artifact, int CompilerInvocations);
public sealed record LinkCatalog(int FormatVersion, string Project, string Target, string Function, string Provider,
    string BodyTarget, string ArtifactId, ContractArtifact[] Contracts, Dictionary<string, string> Types,
    bool CoreProvidesRuntimeModLoader);

internal sealed partial class ProjectState
{
    public Dictionary<string, PackDefinition> Packs { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, FunctionDeclaration> Declarations { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, ImplementationDeclaration> Implementations { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, NominalDeclaration> Nominals { get; set; } = new(StringComparer.Ordinal);
    public ProjectSelection? Selection { get; set; }
    public Dictionary<string, ContractArtifact> ContractArtifacts { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, LinkArtifact> LinkArtifacts { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> LatestLinks { get; set; } = new(StringComparer.Ordinal);
}
