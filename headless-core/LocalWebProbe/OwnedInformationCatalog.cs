using Confectory.Core;

// Owner/path facts derive only from admitted native declarations. A
// valid marker alone does not prove that a schema is attached at that
// path. Preserve ambiguous/archived declarations; grant no new reuse.
// This admission index does not mutate native data or inspect authored C#.
internal sealed class OwnedInformationCatalog
{
    public sealed record Info(string Owner,string[] Path,bool Active);
    readonly Dictionary<string,Info> paths=new(StringComparer.Ordinal);
    readonly HashSet<string> privateTypes=new(StringComparer.Ordinal);
    public bool PrivateType(string id)=>privateTypes.Contains(id);
    public void Register(string id,Info info){privateTypes.Add(id);paths[id]=info;}
    public Info? Visible(string id,Func<string,bool> permit)=>
        paths.GetValueOrDefault(id) is { } info&&permit(info.Owner)?info:null;
    public static OwnedInformationCatalog Admit(Registry registry)
    {
        var result=new OwnedInformationCatalog();
        var entries=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(locator=>locator.Value.Kind is "schema" or "object").Select(locator=>
            (Element:registry.Get(pack.Namespace+"::"+locator.Key),Locator:locator.Value.Path))).ToDictionary(row=>row.Element.Id,StringComparer.Ordinal);
        var declarations=entries.Values.Select(row=>row.Element).ToArray();
        var uses=declarations.SelectMany(row=>row.Uses.Select(use=>(use.Id,Owner:row.Id))).ToLookup(row=>row.Id,row=>row.Owner,StringComparer.Ordinal);
        var parents=declarations.Select(row=>row.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var markers=declarations.Where(row=>row.Kind=="schema"&&row.Values.ContainsKey(OwnedInformationIdentity.Marker)).ToArray();
        foreach(var schema in markers)result.privateTypes.Add(schema.Id); // malformed markers also stay nonreusable
        foreach(var schema in markers)
        {
            if(OwnedInformationIdentity.Read(schema) is not { } address||
                !entries.TryGetValue(address.Owner,out var owner)||owner.Element.Kind is not ("schema" or "object")||
                PackPaths.Namespace(owner.Element.Id)!=PackPaths.Namespace(schema.Id))continue;
            var root=owner.Element;
            if(root.Parent is not null)continue;
            Element current;
            if(root.Kind=="schema")current=root;
            else
            {
                // Current native objects may attach multiple *separate*
                // property schema sources. Prefer the exact per-property
                // marker/locator and owner edge. Never infer ownership
                // from a display name or an arbitrary applied schema.
                string key=address.Path[0]=="$properties"&&address.Path.Length==2?address.Path[1]:address.Path[0];
                string propertyId=OwnedInformationIdentity.ChildId(root.Id,["$properties",key]);
                if(entries.TryGetValue(propertyId,out var property)&&
                    OwnedInformationIdentity.Matches(property.Element,root.Id,["$properties",key])&&
                    property.Locator=="elements/"+propertyId[(PackPaths.Namespace(propertyId).Length+2)..]+".celem")
                {
                    if(property.Element.Parent is not null||property.Element.Fields.Count!=1||!property.Element.Fields.ContainsKey(key)||
                        uses[propertyId].Any(id=>id!=root.Id)||parents.Contains(root.Id)||parents.Contains(propertyId))continue;
                    bool attached=root.Uses.Any(use=>use.Id==propertyId&&use.Kind=="schema"&&use.Origin==root.Id);
                    if(address.Path[0]=="$properties")
                    {
                        if(schema.Id==propertyId)result.paths.Add(schema.Id,new(address.Owner,address.Path,attached));
                        continue;
                    }
                    current=property.Element;
                    if(!attached)
                    {
                        // Detached native definitions are retained, but
                        // must never be advertised as active.
                        if(KnownChain(current,address.Path,out _))result.paths.Add(schema.Id,new(address.Owner,address.Path,false));
                        continue;
                    }
                }
                else
                {
                    if(root.Uses is not [var use]||use.Kind!="schema"||use.Origin!=root.Id||
                        !entries.TryGetValue(use.Id,out var rootSchema)||rootSchema.Element.Kind!="schema"||
                        PackPaths.Namespace(use.Id)!=PackPaths.Namespace(root.Id))continue;
                    result.privateTypes.Add(use.Id);
                    if(rootSchema.Element.Parent is not null||uses[use.Id].Any(id=>id!=root.Id)||parents.Contains(root.Id)||parents.Contains(use.Id))continue;
                    current=rootSchema.Element;
                }
            }
            if(KnownChain(current,address.Path,out bool active))result.paths.Add(schema.Id,new(address.Owner,address.Path,active));
            bool KnownChain(Element container,string[] path,out bool active)
            {
                active=true;
                for(int i=0;i<path.Length;i++)
                {
                    var prefix=path.Take(i+1).ToArray();
                    string child=OwnedInformationIdentity.ChildId(address.Owner,prefix);
                    if(!entries.TryGetValue(child,out var declaration)||
                        !OwnedInformationIdentity.Matches(declaration.Element,address.Owner,prefix)||
                        declaration.Locator!="elements/"+child[(PackPaths.Namespace(child).Length+2)..]+".celem")return false;
                    if(!container.Fields.TryGetValue(path[i],out var field)||field.Origin!=container.Id||
                        field.Kind!="compound"||field.Type!=child)active=false;
                    container=declaration.Element;
                }
                return true;
            }
        }
        return result;
    }
}
