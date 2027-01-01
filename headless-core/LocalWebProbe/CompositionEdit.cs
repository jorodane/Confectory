using Confectory.Headless.Legacy;
using Confectory.Core;
using System.Text.Json;
using Confectory.Headless.Core;

// The creation record never changes. Each later edit pairs an exact typed
// recipe with the canonical graph derived from it. No source text is accepted.
internal sealed partial class FunctionCreation
{
    internal const string Rewire="$composition-calls-v1";
    readonly Dictionary<string,JsonElement> previousCalls=new(StringComparer.Ordinal);
    internal bool IsRewire(RevisionTarget t)=>t.FieldId==Rewire&&composed.ContainsKey(t.ObjectId);
    internal bool ChainField(RevisionTarget t,JsonElement value)=>
        IsRewire(t)&&(Shape(value,"revision","signature","calls","adopt")||Shape(value,"revision","signature","calls")||
            Shape(value,"revision","signature","localEdit")||Shape(value,"revision","signature","localEdit","calls"))||
        NewGraph(t) is {} key&&composed.ContainsKey(Qualified(key))&&value.ValueKind==JsonValueKind.String;
    Definition? Replacement(string id,JsonElement calls,Func<RevisionTarget,bool>? visible=null,Func<RevisionTarget,bool>? writable=null)
    {
        if(!composed.TryGetValue(id,out var prior)||!widgetFunctions.TryGetValue(id,out var fn))return null;
        // A formal reference contract cannot silently change beneath a caller.
        if(fn.Signature.Args.Any(a=>InformationReferences.IsType(a.Type))&&
            (!LinearCalls(calls)||!JsonElement.DeepEquals(prior[0].GetProperty("parameters"),calls[0].GetProperty("parameters"))))return null;
        var def=Compose(JsonSerializer.SerializeToElement(new{calls,type=fn.Signature.Return}),visible,id,writable);
        return def?.Signature.Format()==fn.Signature.Format()?def:null;
    }
    internal RevisionChange[]? RewirePlan(RevisionTarget t,JsonElement request,long revision,
        Func<RevisionTarget,RevisionValue?> get,Func<RevisionTarget,bool>? visible=null,Func<RevisionTarget,bool>? writable=null)=>
        PlanRewire(t,request,revision,get,visible,false,writable);

    // A change of execution ABI is a declaration change, even though its
    // value pins are identical. Include dormant buttons and the immutable
    // creation receipts that are reconstructed during a subsequent build.
    bool CanSwitchExecution(string id,Func<RevisionTarget,RevisionValue?> get)
    {
        if(BoundSlot(id)!=null||moduleContracts?.UsesStandalone(id)==true||
           references.Values.Any(d=>d.Reference?.Port?.Method?.Function==id))return false;
        foreach(var (caller,recipe) in composed){
            if(caller==id)continue;
            if(RecipeSteps(recipe).Any(s=>StringAt(s,"id")==id)||
               get(Marker(widgetFunctions[caller].Name,true)) is {} creation&&
               creation.Value.TryGetProperty("calls",out var original)&&RecipeSteps(original).Any(s=>StringAt(s,"id")==id))return false;
        }
        foreach(var page in AllPages())
            foreach(var button in (page==installed?Buttons(page):page.Buttons).Concat(Additions(page).Select(ControlLayout)))
                if(get(new(Control(page,button),"Action")) is {} action&&StringAt(action.Value,"$ref")==id)return false;
        return true;
    }
    RevisionChange[]? PlanRewire(RevisionTarget t,JsonElement request,long revision,
        Func<RevisionTarget,RevisionValue?> get,Func<RevisionTarget,bool>? visible,bool provedPermutation,Func<RevisionTarget,bool>? writable=null)
    {
        if(!IsRewire(t)||!ChainField(t,request)||request.TryGetProperty("adopt",out _)||request.GetProperty("revision") is not {ValueKind:JsonValueKind.Number} rev||
            !rev.TryGetInt64(out var at)||at!=revision)return null;
        var id=t.ObjectId;
        var fn=widgetFunctions[id];
        var graph=GraphTarget(fn.Name);
        var contract=ContractTarget(fn.Name);
        bool mapping=request.TryGetProperty("localEdit",out var move);
        if(mapping){
            if(MoveLocalPorts(composed[id],move) is not {} mapped||
               request.TryGetProperty("calls",out var supplied)&&!JsonElement.DeepEquals(mapped,supplied))return null;
            request=JsonSerializer.SerializeToElement(new{revision,signature=StringAt(request,"signature"),localEdit=move,calls=mapped});
        }
        var calls=request.GetProperty("calls");
        // A history swap is permitted only for the exact previous recipe.
        bool restoring=previousCalls.TryGetValue(id,out var previous)&&JsonElement.DeepEquals(previous,calls);
        if(StringAt(request,"signature")!=fn.Signature.Format()||get(contract)?.Value.GetString()!=fn.Signature.Format()||
           get(graph) is not {} old||visible?.Invoke(contract)==false||visible?.Invoke(graph)==false||
           visible?.Invoke(NodeTarget(fn.Name))==false||get(NodeTarget(fn.Name))==null||
           Replacement(id,composed[id],visible) is not {} before||Replacement(id,calls,visible,writable) is not {} after)return null;
        // Keep each call boundary as well as the public ABI, even when a
        // coordinated pair of substitutions could hide a changed inner type.
        static bool Compatible(Callee a,Callee b)=>a.Signature.Return==b.Signature.Return&&
            a.Signature.Args.Skip(a.Targeted?1:0).Select(p=>(p.Type,p.Mode,p.IsOut?p.Name:null))
                .SequenceEqual(b.Signature.Args.Skip(b.Targeted?1:0).Select(p=>(p.Type,p.Mode,p.IsOut?p.Name:null)));
        // Interval input names are part of the public frame contract. A body
        // edit must not silently change a button's pinned cancellation ABI.
        if(before.Chain!.Mode!=null&&after.Chain!.Mode!=null&&composed[id][0].TryGetProperty("async",out _)&&
           !calls[0].TryGetProperty("async",out _))return null;
        if(FrameClause(before.Chain)!=FrameClause(after.Chain)){
            if(before.Chain!.Linear==null||after.Chain!.Linear==null||mapping||provedPermutation||
               before.Chain.Mode!=null&&after.Chain.Mode!=null&&before.Chain.ExecutionTarget==after.Chain.ExecutionTarget||
               before.Chain.Layout?.IntervalInputs is {Length:>0}||after.Chain.Layout?.IntervalInputs is {Length:>0}||
               after.Chain.Mode!=null&&!calls[0].TryGetProperty("async",out _)||
               before.Chain.Mode!=null&&!composed[id][0].TryGetProperty("async",out _)||
               !CanSwitchExecution(id,get))return null;
        }
        // A public module supplier must stay independent through every import,
        // including a transitive body being edited behind a different caller.
        if(moduleContracts!=null&&moduleContracts.Overrides.Values.Any(root=>
            composed.ContainsKey(root)&&(root==id||Dependencies(root,null)?.Contains(id)==true))&&
           after.Chain!.Steps.Any(step=>step.Receiver!=null||step.ReceiverScope!=null||!IndependentCall(step.Id)))return null;
        if(!ValidMethodBodies(new Dictionary<string,JsonElement>{{id,calls}}))return null;
        // Check new authoring requests; replay remains compatible with earlier journals.
        if(visible!=null&&!mapping&&!restoring&&!SamePortContracts(composed[id],calls))return null;
        if(before.Chain!.Linear is {} oldSteps){
            if(after.Chain!.Linear is not {} next)return null;
            var byId=oldSteps.ToDictionary(s=>s.Cell,s=>s.Function,StringComparer.Ordinal);
            if(!provedPermutation&&!mapping&&!restoring&&next.Any(s=>byId.TryGetValue(s.Cell,out var prior)&&!Compatible(prior,s.Function)))return null;
        }else if(after.Chain!.Linear!=null||(before.Chain.Guard==null)!=(after.Chain.Guard==null)||
           (before.Chain.Before==null)!=(after.Chain.Before==null)||
           (before.Chain.Join==null)!=(after.Chain.Join==null)||
           !before.Chain.Steps.Zip(after.Chain.Steps).All(pair=>Compatible(pair.First,pair.Second)))return null;
        string text;
        try{
            text=Blueprint(fn.Name,after).Graph.ToJsonString();
            if(old.Value.GetString()!=Blueprint(fn.Name,before).Graph.ToJsonString()||old.Value.GetString()==text&&!mapping&&!restoring&&before.Chain.Imports==after.Chain.Imports)return null;
        }catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException){return null;}
        return [new(t,get(t)?.Version??0,request),new(graph,old.Version,JsonSerializer.SerializeToElement(text))];
    }
    // A lexical rename may have the same lowered positional argument slots.
    // Touch only its paired graph. ExactRewire still reconstructs both values,
    // checks graph versions and restricts history to the exact previous body.
    internal bool PortGraphTouch(RevisionCommit commit,RevisionTarget target)
    {
        foreach(var pair in FlowPairs(commit.Changes))
            if(pair.Graph.Target==target)return CanTouch(commit with{Changes=[pair.Command,pair.Graph]},target);
        return false;
    }
    bool CanTouch(RevisionCommit commit,RevisionTarget target)=>
        commit.Changes is [var cmd,var graph]&&graph.Target==target&&IsRewire(cmd.Target)&&
        widgetFunctions.TryGetValue(cmd.Target.ObjectId,out var fn)&&target==GraphTarget(fn.Name)&&
        cmd.Value.ValueKind==JsonValueKind.Object&&cmd.Value.TryGetProperty("calls",out var calls)&&
        (cmd.Value.TryGetProperty("localEdit",out _)||
         composed.TryGetValue(cmd.Target.ObjectId,out var prior)&&
         Replacement(cmd.Target.ObjectId,prior)?.Chain is {} oldChain&&
         Replacement(cmd.Target.ObjectId,calls)?.Chain is {} newChain&&oldChain.Imports!=newChain.Imports||
         previousCalls.TryGetValue(cmd.Target.ObjectId,out var previous)&&JsonElement.DeepEquals(previous,calls));
    internal bool ExactRewire(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var pairs=FlowPairs(commit.Changes).ToArray();
        if(pairs.Length==0||commit.Changes.Length>64||!FlowReceipt(commit,state,pairs.Length*2))return false;
        foreach(var pair in pairs)
            if(!ExactPair(commit with{Changes=[pair.Command,pair.Graph]},state))return false;
        if(pairs.Any(p=>ChangesExecution(p.Command))&&(commit.Author!="owner"||commit.Changes.Length!=2))return false;
        return SharedContracts(pairs.Select(p=>p.Command).ToArray());
    }
    internal IEnumerable<(RevisionChange Command,RevisionChange Graph)> FlowPairs(RevisionChange[] changes)
    {
        for(int i=0;i+1<changes.Length&&IsRewire(changes[i].Target);i+=2)
            yield return (changes[i],changes[i+1]);
    }
    // Resolve only reachable contracts against a read-only overlay. Two
    // individually acyclic replacements may form a cycle together.
    internal bool SharedContracts(RevisionChange[] commands)
    {
        if(commands.Length<2)return true;
        // A new caller in the same batch must not pin the outgoing ABI.
        if(commands.Any(ChangesExecution))return false;
        var overlay=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        foreach(var c in commands)
            if(!overlay.TryAdd(c.Target.ObjectId,c.Value.GetProperty("calls")))return false;
        return ValidMethodBodies(overlay)&&overlay.Keys.All(id=>Dependencies(id,null,overlay:overlay)!=null);
    }
    bool ChangesExecution(RevisionChange cmd)=>
        FrameClause(Replacement(cmd.Target.ObjectId,cmd.Value.GetProperty("calls"))?.Chain)
        !=FrameClause(Replacement(cmd.Target.ObjectId,composed[cmd.Target.ObjectId])?.Chain);
    bool ExactPair(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        (commit.Author=="owner"&&commit.WorkerOrigin is null or {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}||
         commit.WorkerOrigin==null&&System.Text.RegularExpressions.Regex.IsMatch(commit.Author,@"\A[\p{L}\p{Nd}_-]{1,48}-[0-9A-F]{12}\z")&&
         commit.Changes is [var peer,_,..]&&IsRewire(peer.Target)&&peer.Value.ValueKind==JsonValueKind.Object&&
         peer.Value.TryGetProperty("calls",out _))&&
        commit.Changes is [var cmd,var graph,..]&&RewirePlan(cmd.Target,cmd.Value,commit.Revision-1,t=>state.GetValueOrDefault(t)) is [var a,var b]&&
        (commit.Author=="owner"||PeerRecipe(cmd.Target.ObjectId,_=>true,cmd.Value.GetProperty("calls")))&&
        a.BaseVersion==cmd.BaseVersion&&JsonElement.DeepEquals(cmd.Value,a.Value)&&graph.Target==b.Target&&graph.BaseVersion==b.BaseVersion&&JsonElement.DeepEquals(graph.Value,b.Value);
    internal ObservedBlueprint RewiredGraph(RevisionChange cmd)
    {
        var id=cmd.Target.ObjectId;
        string name=widgetFunctions[id].Name;
        var def=Replacement(id,cmd.Value.GetProperty("calls"))!;
        var graph=Blueprint(name,def);
        return new ObservedBlueprint(NodeTarget(name).ObjectId,"",FeatureSource(name,def.Signature,chain:def.Chain),ImplementationSource(name,def),
            Confectory.Headless.Legacy.LegacyRead.Encode(graph.Graph.ToJsonString(),false),
            new(StringComparer.Ordinal){[CreatedBlueprint.Node]=graph.Record(def.Text)})
            {ImportedCalls=true,CallContracts=def.Chain!.Contracts,ReceiverBindings=def.Chain!.ReceiverBindings};
    }
    bool IndependentCall(string id)
    {
        if(moduleContracts==null||moduleContracts.Standalone(id)==null)return false;
        if(!composed.TryGetValue(id,out var calls))return true;
        return Dependencies(id,null) is {} deps&&deps.Append(id).All(x=>moduleContracts.Standalone(x)!=null&&
            (!composed.TryGetValue(x,out var recipe)||!RecipeSteps(recipe).Any(s=>s.TryGetProperty("receiverScope",out _))));
    }
    readonly Dictionary<string,long> pairedFlowRevisions=new(StringComparer.Ordinal);
    void ObserveRewire(RevisionChange cmd,long pairedRevision)
    {
        var id=cmd.Target.ObjectId;
        if(pairedRevision>0)pairedFlowRevisions[id]=pairedRevision;
        else pairedFlowRevisions.Remove(id);
        previousCalls[id]=composed[id];
        composed[id]=cmd.Value.GetProperty("calls").Clone();
        var def=Replacement(id,composed[id])??throw new InvalidDataException("Invalid confirmed composition");
        ObserveFrame(widgetFunctions[id].Name,def.Signature,def.Chain!);
        if(moduleContracts?.Standalone(id)!=null){
            var name=widgetFunctions[id].Name;
            moduleContracts.ObserveRecipe(new Parser(FeatureSource(name,def.Signature,chain:def.Chain),"<confirmed-call>").ParseElement(),
                new Parser(ImplementationSource(name,def),"<confirmed-recipe>").ParseElement());
        }
    }
    // Present the same confirmed declaration in the document and caller
    // index. Keep native imports private to the immutable build graph.
    internal System.Text.Json.Nodes.JsonObject DocumentGraph(System.Text.Json.Nodes.JsonObject graph)
    {
        if(graph["feature"]?.ToString() is not {} id||!composed.TryGetValue(id,out var calls)||
            !RecipeSteps(calls).Any(s=>Targeted(s)||s.TryGetProperty("outputStore",out _)))return graph;
        var copy=graph.DeepClone().AsObject();
        ProjectOutputs(id,copy);
        return copy;
    }
    void ProjectOutputs(string id,System.Text.Json.Nodes.JsonObject graph)
    {
        var calls=composed[id];
        if(!RecipeSteps(calls).Any(s=>Targeted(s)||s.TryGetProperty("outputStore",out _)))return;
        var adapters=Replacement(id,calls)!.Chain!.Steps.Where(s=>s.Store!=null)
            .DistinctBy(s=>s.NativeId).ToDictionary(s=>s.NativeId,s=>s.Id);
        foreach(var node in graph["nodes"]!.AsArray())
            if(node?["feature"]?.ToString() is {} key&&adapters.TryGetValue(key,out var original))node["feature"]=original;
    }
    internal object[] Connections(RevisionJournal journal,Func<RevisionTarget,bool> visible,string? single=null)
    {
        // Use a single confirmed graph per permitted implementation for the
        // caller index, Home and MCP. Never derive order from cell names.
        var readable=composed.Keys.Where(id=>(single==null||single==id)&&CanUseFunction(id,visible)&&visible(GraphTarget(widgetFunctions[id].Name)))
            .ToDictionary(id=>id,id=>ObservedBlueprint.ParseObject(System.Text.Encoding.UTF8.GetBytes(
                journal.Get(GraphTarget(widgetFunctions[id].Name)).Value.GetString()!)),StringComparer.Ordinal);
        foreach(var (key,graph) in readable)ProjectOutputs(key,graph);
        var callers=readable.Keys.SelectMany(id=>{
            var nodes=readable[id]["nodes"]!.AsArray();
            // Index each confirmed use by occurrence, not by function name.
            // The same callee may be invoked twice with different destinations.
            static IEnumerable<System.Text.Json.Nodes.JsonObject> Leaves(System.Text.Json.Nodes.JsonNode? value){
                if(value is not System.Text.Json.Nodes.JsonObject v)yield break;
                if(v["node"]!=null)yield return v;
                if(v["binary"]?["operands"] is System.Text.Json.Nodes.JsonArray args)
                    foreach(var child in args)foreach(var leaf in Leaves(child))yield return leaf;
            }
            var reads=nodes.SelectMany(n=>n!["arguments"]!.AsObject()
                .SelectMany(arg=>Leaves(arg.Value).Select(leaf=>(arg.Key,leaf)))
                .Select(arg=>new{from=arg.leaf["node"]!.ToString(),source=arg.leaf["output"]?.ToString()??"$return",
                    cell=n["id"]!.ToString(),kind=n["kind"]!.ToString(),pin=arg.Key,
                    target=n["output"]?.ToString()??n["local"]?.ToString()})).ToLookup(x=>x.from,StringComparer.Ordinal);
            return nodes.Where(n=>n!["kind"]!.ToString()=="call").Select(n=>new{
                function=id,cell=n!["id"]!.ToString(),callee=n["feature"]!.ToString(),
                consumers=reads[n["id"]!.ToString()].ToArray()});
        }).ToLookup(x=>x.callee,StringComparer.Ordinal);
        return composed.Where(c=>readable.ContainsKey(c.Key))
            .Select(c=>(Recipe:c,Chain:Replacement(c.Key,c.Value,visible)?.Chain))
            .Where(item=>item.Chain!=null).Select(item=>{
            var c=item.Recipe;
            var fn=widgetFunctions[c.Key];
            RevisionTarget t=new(c.Key,Rewire);
            var graph=GraphTarget(fn.Name);
            var uses=AllPages().SelectMany(page=>PageButtons(page).Select(b=>new{screen=Root(page),button=Control(page,b)}))
                .Where(x=>visible(new(x.button,"Action"))&&StringAt(journal.Get(new(x.button,"Action")).Value,"$ref")==c.Key)
                .Select(x=>{
                    var binding=journal.Get(new(x.button,"Action")).Value;
                    var destinations=new List<object>();
                    if(binding.TryGetProperty("outputs",out var outputs))
                        foreach(var pin in outputs.EnumerateArray()){
                            var state=StringAt(pin,"state")!;
                            if(visible(new(state,"Initial")))destinations.Add(new{source=StringAt(pin,"name"),state});
                        }
                    if(StringAt(binding,"result") is {} result&&visible(new(result,"Initial")))
                        destinations.Add(new{source="$return",state=result});
                    return new{x.screen,x.button,destinations};
                }).ToArray();
            var doc=readable[c.Key];
            var nodes=doc["nodes"]!.AsArray();
            bool linear=LinearCalls(c.Value);
            // A local exit can be a return store, including an anchored
            // call with trailing writes. Use its checked occurrence ABI
            // for discovery instead of the internal store signature.
            var actuals=c.Value.EnumerateArray().Where(row=>row.TryGetProperty("localFunctionId",out _))
                .ToDictionary(row=>StringAt(row,"cell")!,row=>System.Text.Json.Nodes.JsonNode.Parse(row.GetProperty("arguments").GetRawText()),StringComparer.Ordinal);
            var privateSites=item.Chain!.Sites.Where(site=>actuals.ContainsKey(site.Cell))
                .ToDictionary(site=>site.Cell,site=>site.Function,StringComparer.Ordinal);
            var projected=nodes.Where(n=>n!["kind"]!.ToString()=="call"||privateSites.ContainsKey(n["id"]!.ToString())).Select(n=>{
                if(!privateSites.TryGetValue(n!["id"]!.ToString(),out var local))return n;
                var copy=n.DeepClone();
                copy["signature"]=FeatureBlueprint.SignatureDocument(local.Signature);
                copy["feature"]=local.Id;
                return copy;
            });
            return (object)new{linear,canSwitchExecution=linear&&single==null&&CanSwitchExecution(c.Key,t=>journal.Contains(t)?journal.Get(t):null),id=c.Key,body=graph.ObjectId,signature=fn.Signature.Format(),field=t.FieldId,
                execution=new{version=journal.Get(graph).Version,entry=doc["entry"],edges=doc["edges"]},
                version=journal.Contains(t)?journal.Get(t).Version:0,revision=journal.Revision,cellOrder=linear?c.Value.EnumerateArray().Select(step=>StringAt(step,"cell")!).ToArray():CompositionCells(c.Value.GetArrayLength()),calls=c.Value,adoptable=SelectableCells(c.Value),localContracts=LocalPortIndex(c.Value),callers=callers[c.Key].ToArray(),
                pairedRevision=pairedFlowRevisions.GetValueOrDefault(c.Key),
                previous=previousCalls.TryGetValue(c.Key,out var old)&&Replacement(c.Key,old,visible)!=null&&(single==null||PeerRecipe(c.Key,visible,old))?(JsonElement?)old:null,
                branch=!linear&&c.Value.GetArrayLength()>=4?new{entry=doc["entry"],edges=doc["edges"],
                    bindable=nodes.Where(n=>n!["id"]!.ToString() is "first" or "second" or "before").Select(n=>{
                        var id=n!["id"]!.ToString();
                        var prior=nodes.SingleOrDefault(x=>x!["id"]!.ToString()=="before");
                        return new{cell=id,inputs=n["signature"]!["args"]!.AsArray().Select(arg=>{
                            var type=arg!["type"]!.ToString();
                            return new{pin=arg["name"],type,
                                inputs=fn.Signature.Args.Where(p=>p.Type==type).Select(p=>p.Name).ToArray(),
                                nodes=id!="before"&&prior?["signature"]?["return"]?.ToString()==type?new[]{"before"}:Array.Empty<string>(),
                                constant=Primitive(type)};
                        }).ToArray()};
                    }).ToArray(),
                    stores=nodes.Where(n=>n!["kind"]!.ToString()=="set").Select(n=>new{id=n!["id"],source=n["arguments"]!["value"],local=n["local"],repeatBlock=n["repeatBlock"]}),
                    guaranteed=doc["locals"]!.AsArray().Select(l=>new{local=l!["id"],type=l["type"],at="join"})}:null,
                cells=projected.Select(n=>new{id=n!["id"],function=n["feature"],exitStore=n["kind"]!.ToString()=="set",pins=actuals.GetValueOrDefault(n["id"]!.ToString(),n["arguments"]),iteration=n["iteration"],output=n["signature"]!["return"],
                    named=n["signature"]!["args"]!.AsArray().Where(a=>a!["mode"]?.ToString()=="out")
                        .Select(a=>new{name=a!["name"],type=a["type"],source=n["id"]+"."+a["name"]}).ToArray()}).ToArray(),uses};
        }).ToArray();
    }
}
internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpRewire(string function,string signature,JsonElement calls,long revision,string site,string name,string type,bool localEdit=false)
    {
        lock(gate){
        if(functions==null||site!=functions.WidgetRoot||!McpName(name)||functions.ContractTarget(name).ObjectId!=function||
            FunctionCreation.ParseSignature(function,signature)?.Return!=type)throw new InvalidOperationException("Exact composition required");
        return CaptureNativeMcp("composition-edit",new(function,FunctionCreation.Rewire),
            localEdit?JsonSerializer.SerializeToElement(new{revision,signature,localEdit=calls}):
                JsonSerializer.SerializeToElement(new{revision,signature,calls}),revision);
        }
    }
    RevisionChange[]? PlanChain(Session author,RevisionTarget t,JsonElement request)=>
        author.Role.Participant?PeerPlan(author,t,request):WidgetOwner(author.Role)&&functions!=null&&functions.GameWidgets==Widgets&&MayWrite(author,t)&&
        functions.HasWidgetScope(journal,k=>McpTargetVisible(author.Role,k))?
        functions.RewirePlan(t,request,journal.Revision,k=>journal.Contains(k)?journal.Get(k):null,k=>McpTargetVisible(author.Role,k),k=>MayWrite(author,k)):null;
    IResult ChainEditor(Session author,string? requested)
    {
        if(author.Role.Participant)return requested!=null&&SharedFlow(author.Role,requested) is {} id&&
            functions!.SharedRecipe(journal,id,t=>FlowVisible(author.Role,t)) is {} limited?Results.Json(limited):Results.StatusCode(403);
        var role=author.Role;
        return WidgetOwner(role)&&functions!=null&&functions.GameWidgets==Widgets&&
            functions.BindingSpec(journal,k=>McpTargetVisible(role,k),true,siteVisible:t=>FlowVisible(role,t),writable:t=>MayWrite(author,t)) is {} spec?
            Results.Json(spec):Results.StatusCode(403);
    }
}
