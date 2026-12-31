using Confectory.Core;

// Exact local native provider ancestry. A child does not own inherited
// source, and a shared Blueprint must retain the declaring parameter and
// import context. No cross-pack or inferred provider rewrite.
internal static class InheritedImplementationProof
{
    public static Element[]? Chain(string implementation,IReadOnlyDictionary<string,Element> declarations,string owner)
    {
        bool Local(string id)=>PackPaths.Namespace(id)==owner;
        if(!declarations.TryGetValue(implementation,out var selected)||selected.Kind!="implementation"||
            !Local(selected.Id)||selected.Function is not { } function||!Local(function)||
            !declarations.TryGetValue(function,out var feature)||feature.Kind!="function"||feature.Signature is null)return null;
        bool scoped=feature.Provides.Count==0;
        if(!scoped&&(feature.Provides.Count!=1||!feature.Provides.ContainsKey(function)))return null;
        string signature=feature.Signature.Format();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        for(Element? f=feature;f is not null;)
        {
            if(!seen.Add(f.Id)||!Local(f.Id)||f.Kind!="function"||f.Signature?.Format()!=signature||
                f.Values.Count!=0||f.Requires.Count!=0||f.Defaults.Count!=0)return null;
            if(f.Parent is null)break;
            if(!declarations.TryGetValue(f.Parent,out f))return null;
        }
        seen.Clear();var chain=new List<Element>();string? id=scoped?implementation:feature.Provides[function].Id;
        while(id is not null)
        {
            if(!seen.Add(id)||!Local(id)||!declarations.TryGetValue(id,out var body)||body.Kind!="implementation"||
                body.Function!=function||body.Signature?.Format()!=signature||body.Imports.Count!=0||body.Tool is not null||
                body.Bodies.Values.Any(b=>b.Origin!=body.Id))return null;
            chain.Add(body);id=body.Parent;
        }
        // A common graph's effective context cannot be silently changed by a
        // second common implementation in the same ancestry. Native target
        // overrides remain distinct and can safely fall back to the owner.
        if(chain.Count(body=>body.Bodies.ContainsKey("common"))>1&&
            chain.Any(body=>body.Bodies.GetValueOrDefault("common")?.SourceKind=="blueprint"))return null;
        if(scoped)
        {
            if(feature.Parent is not null||feature.Modules.Count!=0||feature.Uses.Count!=0||feature.Contains.Count!=0||feature.Includes.Count!=0||
                !declarations.Values.Any(module=>module.Kind=="module"&&Local(module.Id)&&module.Parent is null&&module.Includes.Count==0&&
                    module.Requires.TryGetValue(function,out var requirement)&&requirement.Origin==module.Id&&feature.Signature.Matches(requirement.Signature)&&
                    module.Defaults.TryGetValue(function,out var scopedDefault)&&chain.Any(body=>body.Id==scopedDefault.Id)))return null;
            // The existing exact chain must have the native slot's same
            // method context. No imported/scoped calls are invented.
            if(chain.Any(body=>body.Bodies.Values.Any(b=>b.SourceKind!="csharp")))return null;
        }
        int position=chain.FindIndex(body=>body.Id==implementation);
        if(position<0||!chain.Skip(position).Any(body=>body.Bodies.ContainsKey("common")))return null;
        return chain.Skip(position).ToArray();
    }
}
