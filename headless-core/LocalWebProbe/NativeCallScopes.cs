using System.Collections;
using Confectory.Core;

// Native Registry.Get permits a declaration to refer to the same namespace
// or a declared DIRECT dependency. The editor additionally keeps the prior
// exact-version admission rule. This index is built from captured manifests
// and updated only by validated pack registration commits, never by a
// browser-selected path, a draft, or an ordinary source/field Save.
internal sealed class NativeCallScopes
{
    sealed record Owner(string Namespace,string Version,Dictionary<string,string> Dependencies)
    {
        public static Owner From(Manifest pack)=>new(pack.Namespace,pack.Version,
            pack.Dependencies.ToDictionary(row=>row.Key,row=>row.Value.Version,StringComparer.Ordinal));
    }
    readonly Dictionary<string,Owner> baseline=new(StringComparer.Ordinal),live=new(StringComparer.Ordinal),reusable=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> reusableDirect=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> access=new(StringComparer.Ordinal);
    readonly string? project;
    public NativeCallScopes(ReconstructionInputs? input)
    {
        var manifests=input?.CatalogManifests().ToArray()??[];
        project=manifests.FirstOrDefault().Manifest?.Namespace;
        foreach(var (manifest,_) in manifests)baseline.Add(manifest.Namespace,Owner.From(manifest));
        Rebuild();
    }
    void Rebuild()
    {
        var owners=baseline.Values.Concat(live.Values).Concat(reusable.Values).ToDictionary(owner=>owner.Namespace,StringComparer.Ordinal);
        access.Clear();
        foreach(var owner in owners.Values)
        {
            var direct=owner.Dependencies.AsEnumerable();
            if(owner.Namespace==project)direct=direct.Concat(live.Values.Select(pack=>new KeyValuePair<string,string>(pack.Namespace,pack.Version))).Concat(reusableDirect);
            access.Add(owner.Namespace,direct.Where(dep=>owners.TryGetValue(dep.Key,out var pack)&&pack.Version==dep.Value)
                .Select(dep=>dep.Key).Append(owner.Namespace).ToHashSet(StringComparer.Ordinal));
        }
    }
    public void Grant(LiveManagedPack pack)
    {
        live.Add(pack.Namespace,Owner.From(pack.Manifest()));Rebuild();
    }
    public void SyncReusable(IEnumerable<ReusablePackExport.Admission> registrations)
    {
        reusable.Clear();reusableDirect.Clear();
        foreach(var admission in registrations)
        {
            var parts=admission.Parts.ToDictionary(part=>part.Namespace,StringComparer.Ordinal);
            foreach(var (manifest,_) in admission.Inputs.CatalogManifests().Where(row=>parts.ContainsKey(row.Manifest.Namespace)))
                reusable.Add(manifest.Namespace,Owner.From(manifest));
            reusableDirect.Add(admission.Selected,parts[admission.Selected].Version);
        }
        Rebuild();
    }
    bool Allows(string owner,string id)=>access.TryGetValue(owner,out var direct)&&direct.Contains(PackPaths.Namespace(id));
    // All graph operations (including journal replay and explicit lowering)
    // see the SAME dynamic filtered dictionary, not a client-provided list.
    // Lookup is one exact contract, not a catalog scan; enumeration is for
    // explicit call choice projection. A root dependency isn't inherited by
    // one of its dependencies, and transitive dependencies aren't direct.
    public IReadOnlyDictionary<string,string> View(string implementation,IReadOnlyDictionary<string,string> contracts,NominalTypeCatalog? nominal)=>
        new Scoped(this,PackPaths.Namespace(implementation),contracts,nominal);
    sealed class Scoped(NativeCallScopes scope,string owner,IReadOnlyDictionary<string,string> contracts,NominalTypeCatalog? nominal)
        :IReadOnlyDictionary<string,string>
    {
        bool Allowed(string id,string source)
        {
            if(!scope.Allows(owner,id))return false;
            var feature=new Parser(source,"<scoped-call>").ParseElement();
            var signature=feature.Signature!;
            return feature.Id==id&&signature.Args.Select(arg=>arg.Type).Append(signature.Return)
                .All(type=>nominal?.TypeOwner(type) is not { } typeId||scope.Allows(owner,typeId));
        }
        public bool TryGetValue(string key,out string value)
        {
            if(contracts.TryGetValue(key,out var source)&&Allowed(key,source)){value=source;return true;}
            value=null!;return false;
        }
        public bool ContainsKey(string key)=>TryGetValue(key,out _);
        public string this[string key]=>TryGetValue(key,out var value)?value:throw new KeyNotFoundException();
        public IEnumerable<string> Keys=>this.Select(row=>row.Key);
        public IEnumerable<string> Values=>this.Select(row=>row.Value);
        public int Count=>this.Count(_=>true);
        public IEnumerator<KeyValuePair<string,string>> GetEnumerator()=>contracts.Where(row=>Allowed(row.Key,row.Value)).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    }
}
