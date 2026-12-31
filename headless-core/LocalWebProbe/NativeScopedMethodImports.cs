using Confectory.Core;

// Exact direct same-Module native method import closure. These are the
// consumer's other required slots, not guessed C# references or scopes.
internal static class NativeScopedMethodImports
{
    internal sealed record Proof(string Module,Dictionary<string,Import> Imports,Dictionary<string,string> Contracts);
    public static Element? Module(Element implementation,IReadOnlyDictionary<string,Element> declarations)
    {
        if(implementation.Parent is not null||implementation.Function is not { } function||
            implementation.Imports.Count is <1 or >8||implementation.Bodies.Count!=1||
            implementation.Bodies.GetValueOrDefault("common")?.SourceKind!="csharp"||
            !declarations.TryGetValue(function,out var feature)||feature.Kind!="function"||feature.Parent is not null||feature.Provides.Count!=0||
            feature.Signature is not { } signature||!FunctionCreation.CopySignature(signature)||signature.Format()!=implementation.Signature?.Format()||
            feature.Modules.Count!=0||feature.Uses.Count!=0||feature.Contains.Count!=0||feature.Includes.Count!=0||feature.Values.Count!=0||
            implementation.Modules.Count!=0||implementation.Uses.Count!=0||implementation.Contains.Count!=0||implementation.Includes.Count!=0||implementation.Provides.Count!=0)return null;
        string owner=PackPaths.Namespace(implementation.Id);
        if(PackPaths.Namespace(function)!=owner||implementation.Imports.Any(row=>row.Value.Scope is not null||row.Value.Origin!=implementation.Id||
            row.Value.Id==function||PackPaths.Namespace(row.Value.Id)!=owner))return null;
        var modules=declarations.Values.Where(module=>module.Kind=="module"&&module.Parent is null&&module.Includes.Count==0&&PackPaths.Namespace(module.Id)==owner&&
            module.Requires.TryGetValue(function,out var own)&&own.Origin==module.Id&&own.Signature.Matches(feature.Signature)&&
            module.Defaults.TryGetValue(function,out var selected)&&selected.Id==implementation.Id&&
            module.Defaults.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(module.Requires.Keys)&&
            implementation.Imports.Values.All(import=>module.Requires.TryGetValue(import.Id,out var requirement)&&requirement.Origin==module.Id&&
                requirement.Signature.Matches(import.Signature)&&declarations.TryGetValue(import.Id,out var called)&&called.Kind=="function"&&
                called.Parent is null&&called.Provides.Count==0&&called.Signature?.Matches(import.Signature)==true&&
                module.Defaults.TryGetValue(import.Id,out var bound)&&declarations.TryGetValue(bound.Id,out var provider)&&
                PackPaths.Namespace(provider.Id)==owner&&provider.Kind=="implementation"&&provider.Parent is null&&provider.Imports.Count==0&&
                provider.Function==called.Id&&provider.Signature?.Matches(called.Signature)==true&&provider.Bodies.ContainsKey("common")&&
                provider.Bodies.Values.All(body=>body.SourceKind=="csharp"))).ToArray();
        return modules is [var exact]?exact:null;
    }
}
