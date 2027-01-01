using System.Text.Json;
using Confectory.Headless.Core;

// Participants can work on a shared implementation without receiving the
// screen catalog, object values, other method bodies or private tools.
internal sealed partial class FunctionCreation
{
    internal string? FlowFor(string element) => composed.ContainsKey(element)?element:
        composed.Keys.FirstOrDefault(id=>GraphTarget(widgetFunctions[id].Name).ObjectId==element);
    internal bool PeerRecipe(string id,Func<RevisionTarget,bool> visible,JsonElement? replacement=null)
    {
        if(!composed.TryGetValue(id,out var current)||!LinearCalls(current)||
            !widgetFunctions.TryGetValue(id,out var fn)||!visible(GraphTarget(fn.Name))||
            !visible(NodeTarget(fn.Name))||Dependencies(id,visible) is not {} dependencies||
            dependencies.Any(x=>references.ContainsKey(x)||referenceCalls.ContainsKey(x)))return false;
        foreach(var dependency in dependencies.Append(id)){
            if(packCalls.TryGetValue(dependency,out var pack)&&
                (!linkedPackSites.TryGetValue(dependency,out var linked)||
                 linked.Any(site=>!visible(new(site,SemanticDeclarationCreation.Description)))||
                 !visible(new(dependency,SemanticDeclarationCreation.Description))||
                 !visible(new(pack.Implementation,SemanticDeclarationCreation.Description))))return false;
            if(composed.TryGetValue(dependency,out var body))
                foreach(var step in RecipeSteps(body))
                    if(step.TryGetProperty("receiverScope",out var scope)&&
                       (ResolveDispatch(scope,StringAt(step,"id")!,visible) is not {} dispatch||
                        !visible(new(dispatch.Implementation,SemanticDeclarationCreation.Description))))return false;
        }
        if(replacement is not {} next)return true;
        if(!LinearCalls(next)||current[0].TryGetProperty("executionTarget",out _)||
           next[0].TryGetProperty("executionTarget",out _)||next[0].TryGetProperty("async",out _)!=current[0].TryGetProperty("async",out _))return false;
        // Preserve the approved set of capabilities, including nested and
        // scoped calls. A changed dependency set needs the owner route.
        static HashSet<(string?,string?)> Sites(JsonElement calls)=>RecipeSteps(calls)
            .Select(s=>(StringAt(s,"id"),s.TryGetProperty("receiverScope",out var d)?StringAt(d,"binding"):null)).ToHashSet();
        return Sites(current).SetEquals(Sites(next));
    }

    internal object? SharedRecipe(RevisionJournal journal,string id,Func<RevisionTarget,bool> visible)
    {
        if(!PeerRecipe(id,visible))return null;
        var keys=RecipeSteps(composed[id]).Select(x=>StringAt(x,"id")!).Append(id).ToHashSet();
        var chain=Connections(journal,visible,id).SingleOrDefault();
        if(chain==null)return null;
        var functions=keys.Order(StringComparer.Ordinal).Select(key=>{
            var pack=packCalls.GetValueOrDefault(key);
            var signature=pack?.Signature??widgetFunctions[key].Signature;
            return new{id=key,origin=pack==null?"project":"pack",packVersion=pack?.Version,targets=pack?.Targets,dispatch=VirtualTable(key,visible),
                signature=signature.Format(),frameSafe=pack?.FrameSafe==true,frame=pack?.Frame??frameFunctions.GetValueOrDefault(key)?.Frame,
                inputs=signature.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type}).ToArray(),
                outputs=signature.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}).ToArray(),result=signature.Return};
        }).ToArray();
        var receiverScopes=RecipeSteps(composed[id]).Where(x=>x.TryGetProperty("receiverScope",out _))
            .Select(x=>new{function=StringAt(x,"id"),receiverScope=x.GetProperty("receiverScope")}).ToArray();
        return new{editComposition=true,compositions=new[]{chain},receiverScopes,
            functions=functions.Where(x=>x.outputs.Length==0&&x.frame==null),
            outputFunctions=functions.Where(x=>x.outputs.Length>0||x.frame!=null),
            compose=new{linear=new{minCalls=2,maxCalls=MaxCalls,maxDepth=MaxLayoutDepth,maxNodes=MaxNodes,maxLocals=MaxLocals,maxInputs=4}}};
    }
}

internal sealed partial class TargetCollaborationProbe
{
    bool FlowVisible(Role role,RevisionTarget t)=>role.Read.Contains(t.ObjectId)&&CatalogContains(t.ObjectId)&&
        semantic?.Retired(t.ObjectId)!=true&&functions?.PrivateSlots?.IsActive(t.ObjectId)!=false&&
        t.FieldId!="Action"&&t.FieldId!="Initial";
    bool PeerEdit(Role role,RevisionTarget target)
    {
        if(target.FieldId!=FunctionCreation.Rewire||!role.Participant||!role.Write||homeApproval==null||
           functions?.IsRewire(target)!=true||journal.IsUncertain||functions.GameWidgets!=Widgets||
           collaboration?.FindMember(role.Name) is not {Revoked:false,Mode:"editor"})return false;
        string body=functions.BodyOf(target.ObjectId).ObjectId;
        bool Writable(string id)=>role.Read.Contains(id)&&(role.AllowedWrites==null||role.AllowedWrites.Contains(id));
        // Existing general project grants alone never open owner-only authoring.
        // Opt in by explicitly granting the implementation in a permitted path.
        return Writable(body)&&Writable(target.ObjectId)&&role.Flows?.Contains(body)==true&&
            functions.PeerRecipe(target.ObjectId,t=>FlowVisible(role,t));
    }
    string? SharedFlow(Role role,string element)=>role.Participant&&role.Write&&functions?.FlowFor(element) is {} id&&
        PeerEdit(role,new(id,FunctionCreation.Rewire))?id:null;
    RevisionChange[]? PeerPlan(Session author,RevisionTarget target,JsonElement request)
    {
        if(!PeerEdit(author.Role,target))return null;
        bool Allowed(RevisionTarget t)=>FlowVisible(author.Role,t);
        var changes=functions!.RewirePlan(target,request,journal.Revision,t=>journal.Contains(t)?journal.Get(t):null,Allowed);
        return changes is [var cmd,_]&&functions.PeerRecipe(target.ObjectId,Allowed,cmd.Value.GetProperty("calls"))?changes:null;
    }
}

internal sealed partial class FunctionCreation
{
    internal JsonElement ConfirmedRecipe(string id)=>composed[id];
    internal JsonElement? PriorFlow(string id,long revision)=>
        previousCalls.TryGetValue(id,out var calls)&&widgetFunctions.TryGetValue(id,out var fn)?
        JsonSerializer.SerializeToElement(new{revision,signature=fn.Signature.Format(),calls}):null;

    // Recipe/graph pairs first, then explicitly selected independent fields.
    static bool FlowReceipt(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,int count)=>
        commit.Changes.Length==count||commit.WorkerOrigin==null&&
        commit.Changes.Skip(count).All(c=>c.Target.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)&&
            state.TryGetValue(c.Target,out var old)&&old.Version==c.BaseVersion&&!JsonElement.DeepEquals(old.Value,c.Value));
}

internal sealed partial class TargetCollaborationProbe
{
    bool FlowBundle(Role role,TargetBasis[] group,TargetBasis[]? basis)
    {
        if(!integrated||!role.Write||journal.IsUncertain||basis is {Length:>0}||group.Length is <2 or >=64||
           group.Any(i=>i==null||string.IsNullOrEmpty(i.Id)||string.IsNullOrEmpty(i.Field))||
           group.Select(Key).Distinct().Count()!=group.Length)return false;
        int n=group.TakeWhile(i=>i.Field==FunctionCreation.Rewire).Count();
        return n>0&&n+group.Length<=64&&group.Take(n).All(i=>functions?.IsRewire(Key(i))==true&&
            (role.Participant?PeerEdit(role,Key(i)):WidgetOwner(role)))&&
            group.Skip(n).All(i=>ProjectedValue(role,Key(i))&&descriptors.TryGetValue(Key(i),out var d)&&d.Writable&&
                (role.AllowedWrites==null||ScalarPermission(role,Key(i))));
    }
    bool CurrentFlowBundle(Session s,TargetBasis[] group,TargetBasis[] basis)=>
        FlowBundle(s.Role,group,basis)&&group.All(i=>Version(Key(i))==i.Version&&
            (i.Field==FunctionCreation.Rewire?MayWrite(s,Key(i)):CurrentTableTarget(s,Key(i),false)));

    GroupUndoPlan? FlowInverse(Session author,long revision)
    {
        if(revision<1||journal.RetainedHistorySince(revision) is not [var entry,..]||entry.Revision!=revision||
           entry.Author!=author.Role.Name||entry.WorkerOrigin is not (null or {Helper:"local-mcp"})||entry.Changes.Length<3)return null;
        if(entry.WorkerOrigin!=null&&entry.Changes.Length>=8&&functions?.MarkerName(entry.Changes[0].Target)!=null&&
            entry.Changes[4].Target.FieldId==FunctionCreation.Rewire)
            entry=entry with{Changes=entry.Changes[4..]};
        if(functions?.IsRewire(entry.Changes[0].Target)!=true||
           entry.Changes.Any(c=>!journal.Contains(c.Target)||journal.Get(c.Target).Version!=c.After.Version))return null;
        var changes=new List<RevisionChange>();
        for(int i=0;i<entry.Changes.Length;i++){
            var c=entry.Changes[i];
            if(functions.IsRewire(c.Target)){
                if(++i>=entry.Changes.Length||functions.PriorFlow(c.Target.ObjectId,journal.Revision) is not {} prior||
                   PlanChain(author,c.Target,prior) is not [_,var graph]||entry.Changes[i].Target!=graph.Target||
                   entry.Changes[i].Before is not {} before||!JsonElement.DeepEquals(graph.Value,before.Value))return null;
                changes.Add(new(c.Target,c.After.Version,prior));
            }else if(c.Before is {} data)changes.Add(new(c.Target,c.After.Version,data.Value));
            else return null;
        }
        var group=changes.Select(BasisOf).ToArray();
        return CurrentFlowBundle(author,group,[])?new(group,[],changes.ToArray()):null;
    }
}
