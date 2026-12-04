using Confectory.Core;

// Operator-approved manifest projection. Captured once from the same
// immutable baseline as Build; never inspect source paths from a UI read.
internal sealed record HomeProjectSettings(string Namespace,string Version,string Description,
    bool Standalone,string? Entry,HomeProjectSettings.Target[] Targets,HomeProjectSettings.Pack[] Packs,long ConfigurationVersion=0,string? Mode=null,string? ConfigurationPack=null)
{
    internal sealed record Target(string Name,string Id,bool AvailableOnHost,bool Enabled=true);
    internal sealed record Dependency(string Namespace,string Version);
    internal sealed record Pack(string Namespace,string Version,string Description,bool Direct,
        Dependency[] Dependencies,bool Registered=true,string? SourceDigest=null);

    internal static HomeProjectSettings Capture(ReconstructionInputs inputs)
    {
        var manifests=inputs.CatalogManifests().Select(row=>row.Manifest).ToArray();
        if(manifests is not [var root,..]||root.Kind!="project")
            throw new InvalidDataException("Approved project manifest required");
        var allowed=inputs.ApprovedTargets().ToHashSet(StringComparer.Ordinal);
        return new(root.Namespace,root.Version,root.Description,root.SupportsStandalone,root.Entry,
            root.Targets.OrderBy(row=>row.Key,StringComparer.Ordinal).Where(row=>allowed.Contains(row.Key))
                .Select(row=>new Target(row.Key,row.Value.Id,row.Key!="linux"||OperatingSystem.IsLinux())).ToArray(),
            manifests.Skip(1).OrderBy(item=>item.Namespace,StringComparer.Ordinal)
                .Select(item=>new Pack(item.Namespace,item.Version,item.Description,root.Dependencies.ContainsKey(item.Namespace),
                    item.Dependencies.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new Dependency(row.Key,row.Value.Version)).ToArray())).ToArray());
    }
}
