using Confectory.Core;

// Operator-approved manifest projection. Captured once from the same
// immutable baseline as Build; never inspect source paths from a UI read.
internal sealed record HomeProjectSettings(string Namespace,string Version,string Description,
    bool Standalone,string? Entry,HomeProjectSettings.Target[] Targets,HomeProjectSettings.Pack[] Packs,long ConfigurationVersion=0,string? Mode=null,string? ConfigurationPack=null,int CapturedProjectDeclarations=0,string? ManagedPacks=null,bool ManagedAuthoring=false,bool CanCreateManaged=false)
{
    internal sealed record Target(string Name,string Id,bool AvailableOnHost,bool Enabled=true);
    internal sealed record Dependency(string Namespace,string Version);
    internal sealed record DeclarationKind(string Kind,int Count);
    internal sealed record Pack(string Namespace,string Version,string Description,bool Direct,
        Dependency[] Dependencies,DeclarationKind[] Declarations,string[] TargetProviders,
        bool Registered=true,string? SourceDigest=null,bool Required=false,string[]? RequiredBy=null,string[]? ActiveTargetMappings=null);

    internal static Pack CapturePack(Manifest manifest,bool direct,bool registered=true,string? sourceDigest=null)=>
        new(manifest.Namespace,manifest.Version,manifest.Description,direct,
            manifest.Dependencies.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new Dependency(row.Key,row.Value.Version)).ToArray(),
            manifest.Elements.Values.GroupBy(locator=>locator.Kind,StringComparer.Ordinal).OrderBy(group=>group.Key,StringComparer.Ordinal)
                .Select(group=>new DeclarationKind(group.Key,group.Count())).ToArray(),
            manifest.Elements.Where(row=>row.Value.Kind=="buildtarget").Select(row=>manifest.Namespace+"::"+row.Key).Order(StringComparer.Ordinal).ToArray(),
            registered,sourceDigest);

    // This is declared dependency reachability, not a promise of a
    // particular Builder plan or DLL. Registration alone is not use.
    internal static Pack[] ProjectPacks(string project,Pack[] packs,Target[] targets)
    {
        var registered=packs.Where(pack=>pack.Registered).ToDictionary(pack=>pack.Namespace,StringComparer.Ordinal);
        var required=new HashSet<string>(StringComparer.Ordinal);
        var pending=new Queue<string>(registered.Values.Where(pack=>pack.Direct).Select(pack=>pack.Namespace));
        while(pending.TryDequeue(out var id))
            if(registered.TryGetValue(id,out var pack)&&required.Add(id))
                foreach(var dependency in pack.Dependencies)
                    if(registered.TryGetValue(dependency.Namespace,out var provider)&&provider.Version==dependency.Version)
                        pending.Enqueue(dependency.Namespace);
        return packs.OrderBy(pack=>pack.Namespace,StringComparer.Ordinal).Select(pack=>pack with {
            Required=required.Contains(pack.Namespace),
            RequiredBy=registered.Values.Where(consumer=>consumer.Dependencies.Any(dep=>dep.Namespace==pack.Namespace&&dep.Version==pack.Version))
                .Select(consumer=>consumer.Namespace).Concat(pack.Registered&&pack.Direct?[project]:Array.Empty<string>())
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
            ActiveTargetMappings=pack.Registered?targets.Where(target=>target.Enabled&&pack.TargetProviders.Contains(target.Id,StringComparer.Ordinal))
                .Select(target=>target.Name).Order(StringComparer.Ordinal).ToArray():[]
        }).ToArray();
    }

    internal static HomeProjectSettings Capture(ReconstructionInputs inputs)
    {
        var manifests=inputs.CatalogManifests().Select(row=>row.Manifest).ToArray();
        if(manifests is not [var root,..]||root.Kind!="project")
            throw new InvalidDataException("Approved project manifest required");
        var allowed=inputs.ApprovedTargets().ToHashSet(StringComparer.Ordinal);
        return new(root.Namespace,root.Version,root.Description,root.SupportsStandalone,root.Entry,
            root.Targets.OrderBy(row=>row.Key,StringComparer.Ordinal).Where(row=>allowed.Contains(row.Key))
                .Select(row=>new Target(row.Key,row.Value.Id,row.Key!="linux"||OperatingSystem.IsLinux())).ToArray(),
            manifests.Skip(1).Select(item=>CapturePack(item,root.Dependencies.ContainsKey(item.Namespace))).ToArray(),
            CapturedProjectDeclarations:root.Elements.Count,ManagedPacks:inputs.Selection?.ManagedPacks,ManagedAuthoring:inputs.Selection?.ManagedAuthoring==true);
    }
}
