using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // Native import scope is part of the binding. No object ID is evaluated
    // as a runtime value, and no implementation path comes from the client.
    internal sealed record ScopeDispatch(string Owner,string Origin,string Implementation,string Binding);
    readonly Dictionary<(string Owner,string Feature),ScopeDispatch> dispatches=[];
    readonly Dictionary<string,string[]> scopeSites=new(StringComparer.Ordinal);
    void AdmitScopes(Registry registry)
    {
        var project=registry.Project;
        foreach(var (name,locator) in project.Elements.Where(e=>e.Value.Kind=="object"))
        {
            string id=project.Namespace+"::"+name;
            try
            {
                var effective=registry.Effective(id);
                // Some admitted objects have no standalone description target.
                // Require a current readable content site on both ends.
                scopeSites[id]=effective.Data.Keys.Append(SemanticDeclarationCreation.Description).ToArray();
                foreach(var (feature,provider) in effective.Provides)
                {
                    if(!packCalls.TryGetValue(feature,out var pack)||pack.Frame!=null||referenceCalls.ContainsKey(feature)||
                       PackPaths.Namespace(provider.Id)!=PackPaths.Namespace(feature))continue;
                    var implementation=registry.Get(provider.Id,"implementation",provider.Origin??id);
                    if(implementation.Parent!=null||implementation.Imports.Count!=0||implementation.Function!=feature||
                       !pack.Signature.Matches(implementation.Signature))continue;
                    var targets=new SortedDictionary<string,string>(StringComparer.Ordinal);
                    foreach(var target in project.Targets.Keys)
                    {
                        var plan=new Planner(registry,target);
                        plan.Bind(id,feature);
                        if(plan.Bindings[new(id,feature)].Implementation!=provider.Id||
                           (implementation.Bodies.GetValueOrDefault(target)??implementation.Bodies.GetValueOrDefault("common"))?.SourceKind!="csharp")break;
                        targets.Add(target,implementation.Bodies.ContainsKey(target)?target:"common");
                    }
                    if(targets.Count==0||targets.Count!=project.Targets.Count)continue;
                    string origin=provider.Origin??id;
                    if(PackPaths.Namespace(origin)!=project.Namespace)continue;
                    string binding=WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{
                        id,origin,feature,pack.Version,signature=pack.Signature.Format(),implementation=provider.Id,targets}));
                    dispatches[(id,feature)]=new(id,origin,provider.Id,binding);
                }
            }
            catch(BuildError){ /* No scope instead of a fallback to an unverified provider. */ }
        }
    }
    bool VisibleDispatch(ScopeDispatch d,Func<RevisionTarget,bool>? visible)=>
        visible==null||scopeSites.TryGetValue(d.Owner,out var own)&&own.Any(f=>visible(new(d.Owner,f)))&&
                       scopeSites.TryGetValue(d.Origin,out var from)&&from.Any(f=>visible(new(d.Origin,f)));
    // The stamp identifies a required slot, not its current override. An
    // explicit assignment may change the body without rewriting caller data.
    ScopeDispatch? FrameScope(string owner,string feature,Func<RevisionTarget,bool>? visible)
    {
        if(moduleContracts?.PublicPacks.GetValueOrDefault(feature) is not {Frame:{} frame} pack||
           moduleContracts.SlotOrigin(owner,feature) is not {} origin||
           visible!=null&&(!visible(EntryBody)||!visible(new(owner,ContractAuthoring.Attachment))))return null;
        var binding=WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{
            owner,origin,feature,pack.Version,pack.Implementation,frame.Contract,pack.Targets}));
        return new(owner,origin,pack.Implementation,binding);
    }
    ScopeDispatch? ResolveDispatch(JsonElement data,string feature,Func<RevisionTarget,bool>? visible)=>
        data.ValueKind==JsonValueKind.Object&&Shape(data,"owner","origin","implementation","binding")&&
        StringAt(data,"owner") is {} id&&
        (dispatches.TryGetValue((id,feature),out var prior)&&VisibleDispatch(prior,visible)?prior:FrameScope(id,feature,visible)) is {} d&&
        StringAt(data,"origin")==d.Origin&&StringAt(data,"implementation")==d.Implementation&&
        StringAt(data,"binding")==d.Binding?d:null;
    IEnumerable<object> FrameScopes(Func<RevisionTarget,bool> visible)
    {
        if(moduleContracts==null||!visible(EntryBody))yield break;
        foreach(var (owner,module) in moduleContracts.Attachments)
            foreach(var feature in moduleContracts.RequirementsOf(module))
                if(FrameScope(owner,feature,visible) is {} d)
                    yield return new{function=feature,receiverScope=d,module=true};
    }
    object[] DispatchOptions(Func<RevisionTarget,bool> visible)=>dispatches
        .Where(x=>visible(EntryBody)&&VisibleDispatch(x.Value,visible))
        .OrderBy(x=>x.Key.Feature,StringComparer.Ordinal).ThenBy(x=>x.Key.Owner,StringComparer.Ordinal)
        .Select(x=>(object)new{function=x.Key.Feature,receiverScope=x.Value}).Concat(FrameScopes(visible)).ToArray();
}
