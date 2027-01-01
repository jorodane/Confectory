namespace Confectory.Core;

public sealed partial class Builder
{
    // Host-supplied, already approved target artifacts. No filesystem import
    // directive is added to the project language. Only the selected adapter
    // can reference its own entry assembly at compile time.
    public sealed record ProviderFile(string Path,string Hash);
    public sealed record ProviderReference(string Target,string TargetId,string Version,string Function,
        string Implementation,string Signature,string Receipt,string Entry,ProviderFile[] Files);
    public IReadOnlyDictionary<string,ProviderReference>? Providers { get; init; }

    ProviderReference? ProviderFor(string ns,Element[] selected)
    {
        if(Providers==null||!Providers.TryGetValue(ns,out var p))return null;
        if(p.Target!=Target||p.TargetId!=Registry.Project.Targets[Target].Id||
           !Registry.Project.Dependencies.TryGetValue(ns,out var dep)||dep.Version!=p.Version||
           Registry.Packs[ns].Version!=p.Version||selected is not [var impl]||
           impl.Id!=p.Implementation||impl.Function!=p.Function||impl.Signature?.Format()!=p.Signature||
           impl.Imports.Count!=0||impl.Bodies.Count!=1||!impl.Bodies.ContainsKey(Target)||
           p.Files.Count(f=>f.Path==p.Entry)!=1)
            throw new BuildError("PROVIDER_CONTRACT","Selected provider does not match the approved target contract");
        CheckFiles(p);
        return p;
    }

    static void CheckFiles(ProviderReference provider,string? output=null)
    {
        foreach(var file in provider.Files){
            string path=output==null?file.Path:Path.Combine(output,Path.GetFileName(file.Path));
            if(!Path.IsPathFullyQualified(path)||PackPaths.Resolve(path)!=path||
               !path.EndsWith(".dll",StringComparison.Ordinal)||JsonData.HashBytes(File.ReadAllBytes(path))!=file.Hash)
                throw new BuildError("PROVIDER_ARTIFACT","Selected provider assembly changed");
        }
    }
}
