using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    // Native retained-code wrapping, not decompilation. First support the
    // ordinary direct owned next leaves in existing native Switch frames;
    // preserve their exact value/ref/out signature and outer storage mode.
    // No inferred source rewrite, context or execution-selector lift.
    const string InnerPrefix="$inner-flow:",InnerCode="code",InnerGraph="flow";
    sealed record InnerSlot(RevisionTarget Target,RevisionTarget Original,RevisionTarget Child,string Node,string Relative,string Path,string Nonce);
    sealed record InnerArchive(JsonObject Definition,byte[] OriginalRecord,BlueprintInsertion.SourceRecord Record,
        string Text,long OriginalVersion,long ChildVersion,bool Active);
    sealed record InnerPlan(InnerSlot Slot,InnerArchive Archive,JsonObject Graph,Dictionary<string,byte[]> Sources,
        Dictionary<RevisionTarget,Route> Routes,RevisionChange[] Changes);
    readonly Dictionary<RevisionTarget,InnerSlot> innerSlots=new();
    readonly Dictionary<RevisionTarget,InnerArchive> innerArchives=new();
    (Guid Id,InnerPlan Plan)? preparedInner;
    bool HasInnerEdits=>innerArchives.Count!=0;
    void AdmitInner(JsonObject graph,string? graphPath,Func<string,bool>? reserved)
    {
        if(publicReturns.Count!=0||graphPath is null||reserved is null||graph["profile"]?.ToString()!=FeatureBlueprint.SwitchProfile)return;
        foreach(var entry in BlueprintTree.Nodes(graph).Where(entry=>InnerEligible(entry.Node)))
        {
            string id=entry.Key;
            string scope=InnerParent(id);
            if(BlueprintTree.Select(graph,scope)["profile"]?.ToString()!=FeatureBlueprint.SwitchProfile)continue;
            if(!currentSources.TryGetValue(id,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))continue;
            string nonce=JsonData.HashBytes(Encoding.UTF8.GetBytes(observed.ScopeId+"\n"+id+"\nretained-code")).ToLowerInvariant()[..32];
            string relative="nodes/internal_"+nonce+".node.json",directory=DeclarationInventory.DirectoryPart(graphPath);
            string path=directory.Length==0?relative:directory+"/"+relative;
            if(reserved(path))continue;
            var target=new RevisionTarget(observed.ScopeId,InnerPrefix+id);
            innerSlots.Add(target,new(target,new(observed.ScopeId,"node:"+id),new(observed.ScopeId,"node:"+id+"/body"),id,relative,path,nonce));
        }
    }
    static string InnerParent(string key)=>key.Contains('/')?key[..key.LastIndexOf('/')]:string.Empty;
    JsonObject InnerNode(string key)=>BlueprintTree.Select(current,InnerParent(key))["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==LocalId(key));
    static bool InnerType(string? value)=>value is "int" or "long" or "double" or "bool" or "string";
    static bool InnerEligible(JsonObject node)=>node["kind"]?.ToString()=="code"&&node["control"]?.ToString()=="next"&&
        node["implementationContext"] is null&&node["sourceIdentity"] is null&&node["async"]?.GetValue<bool>()!=true&&
        node["signature"] is JsonObject sig&&(sig["return"]?.ToString()=="void"||InnerType(sig["return"]?.ToString()))&&
        sig["args"] is JsonArray args&&args.Count<=8&&args.All(arg=>arg is JsonObject p&&p.Count is 2 or 3&&
            InnerType(p["type"]?.ToString())&&(p["mode"]?.ToString() is null or "ref" or "out"))&&node["arguments"] is JsonObject&&
        node["retainedCode"] is null&&node["executionEnum"] is null&&node["postCall"] is null&&node["contextBoundary"] is null;
    public bool IsInner(RevisionTarget target)=>innerSlots.ContainsKey(target);
    InnerSlot? InnerForSource(RevisionTarget t)=>innerSlots.Values.SingleOrDefault(slot=>slot.Original==t||slot.Child==t);
    bool InnerActive(InnerSlot slot)=>innerArchives.GetValueOrDefault(slot.Target)?.Active==true;
    public bool InnerSource(RevisionTarget target)=>InnerForSource(target) is { } slot&&target==slot.Child;
    public bool InnerSourceActive(RevisionTarget target)=>InnerForSource(target) is { } slot&&target==slot.Child&&InnerActive(slot);
    public bool InnerSourceAvailable(RevisionTarget target)=>InnerForSource(target) is not { } slot||
        (target==slot.Original?!InnerActive(slot):InnerActive(slot));
    bool InnerBlocksContract(RevisionTarget target)=>FindEnum(target) is { } edit&&InnerForSource(edit.Source) is { } slot&&InnerActive(slot);
    bool InnerAvailable(RevisionTarget target)=>!transfer.Active&&(innerArchives.TryGetValue(target,out var archive)?
        archive.Active||InnerEligible(InnerNode(innerSlots[target].Node)):InnerEligible(InnerNode(innerSlots[target].Node)));
    string InnerDestination(InnerSlot slot)=>InnerActive(slot)?InnerGraph:InnerCode;
    Route InnerRoute(InnerSlot slot)=>new(slot.Target,slot.Node,"",InnerCode,InnerAvailable(slot.Target)?[InnerCode,InnerGraph]:[InnerDestination(slot)]);
    IEnumerable<Route> InnerRoutes()=>innerSlots.Values.Select(InnerRoute);
    RevisionTarget[] InnerRelated(InnerSlot slot)=>innerArchives.ContainsKey(slot.Target)?[slot.Original,slot.Child]:[slot.Original];
    public RevisionTarget[] InnerAffected(RevisionTarget target)=>innerSlots.TryGetValue(target,out var slot)?[slot.Original,slot.Child]:[];
    public IEnumerable<RevisionTarget> InnerSourceFields()=>innerArchives.Keys.SelectMany(key=>new[]{innerSlots[key].Original,innerSlots[key].Child});
    public IEnumerable<BlueprintInsertion.SourceRecord> InnerRecords()=>innerArchives.Values.Where(row=>row.Active).Select(row=>row.Record);
    public IEnumerable<string> InnerReservedPaths()=>innerArchives.Values.Select(row=>row.Record.Path);
    InnerPlan? PrepareInner(InnerSlot slot,string selected,long version,Func<RevisionTarget,RevisionValue?> get,Func<string,bool>? reserved)
    {
        try
        {
            if(!InnerAvailable(slot.Target)||selected==InnerDestination(slot)||get(slot.Original) is not { } saved||
                saved.Value.ValueKind!=JsonValueKind.String||saved.Value.GetString() is not { } body||!AuthoredSourceTarget.Valid(body))return null;
            var previous=innerArchives.GetValueOrDefault(slot.Target);
            var child=get(slot.Child);
            if(previous is not null&&(child is null||child.Version!=previous.ChildVersion||
                child.Value.GetString()!=previous.Text||saved.Version!=previous.OriginalVersion||body!=previous.Text))return null;
            var graph=current.DeepClone().AsObject();
            var frame=BlueprintTree.Select(graph,InnerParent(slot.Node));
            int index=frame["nodes"]!.AsArray().IndexOf(frame["nodes"]!.AsArray().Single(row=>row?["id"]?.ToString()==LocalId(slot.Node)));
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            InnerArchive next;
            if(selected==InnerGraph)
            {
                if(previous is null&&(child is not null||reserved is null||reserved(slot.Path)))return null;
                var before=InnerNode(slot.Node);
                if(!InnerEligible(before))return null;
                var record=DirectNodeSave.ReplaceSource(sources[slot.Node],body);
                var outer=before.DeepClone().AsObject();outer["kind"]="graph";outer.Remove("implementation");
                var inner=before.DeepClone().AsObject();inner["id"]="body";inner.Remove("branchOwner");inner.Remove("forwardCallerStorage");
                inner["implementation"]=slot.Relative;
                var args=before["signature"]!["args"]!.AsArray();
                if(args.Any(arg=>arg?["mode"]?.ToString() is "ref" or "out"))inner["forwardCallerStorage"]=true;
                inner["arguments"]=new JsonObject(args.Where(arg=>arg?["mode"]?.ToString()!="out").Select(arg=>
                    new KeyValuePair<string,JsonNode?>(arg!["name"]!.GetValue<string>(),new JsonObject{["input"]=arg["name"]!.DeepClone()})));
                var nodes=new JsonArray(inner);var edges=new JsonArray();
                string returns=before["signature"]!["return"]!.GetValue<string>();
                if(returns!="void")
                {
                    nodes.Add(new JsonObject{["id"]="return",["kind"]="export",["intent"]="기존 C# 반환값 유지",["control"]="next",["output"]="return",
                        ["signature"]=new JsonObject{["args"]=new JsonArray(new JsonObject{["name"]="value",["type"]=returns}),["return"]="void"},
                        ["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]="body"}}});
                    edges.Add(new JsonObject{["from"]="body",["port"]="next",["to"]="return"});
                }
                outer["graph"]=new JsonObject{["schema"]=1,["profile"]=frame["profile"]!.DeepClone(),["entry"]="body",
                    ["nodes"]=nodes,["edges"]=edges,["exits"]=new JsonObject()};
                outer["retainedCode"]=new JsonObject{["version"]=1,["nonce"]=slot.Nonce,
                    ["sourceId"]=BlueprintTree.SourceId(observed.Implementation+"/body:"+observed.BodyTarget,slot.Node),
                    ["sourceTextHash"]=JsonData.HashBytes(record).ToLowerInvariant(),["definition"]=before.DeepClone()};
                frame["nodes"]![index]=outer;
                var implementation=new Parser(observed.ImplementationWithCalls(graph),"<retained-code-flow>").ParseElement();
                var definitions=FeatureBlueprint.Execute(new JsonObject
                {
                    ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
                    ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
                });
                if(definitions["state"]?.ToString()!="node-definitions")return null;
                var hashes=definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray()??new JsonArray())
                    .ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["definitionHash"]!.GetValue<string>(),StringComparer.Ordinal);
                string childKey=slot.Node+"/body";
                if(!hashes.TryGetValue(childKey,out var hash)||currentSources.Keys.Where(id=>id!=slot.Node&&id!=childKey)
                    .Any(id=>!hashes.TryGetValue(id,out var unchanged)||unchanged!=Hash(id)))return null;
                var generatedRecord=new BlueprintInsertion.SourceRecord(slot.Child,"body",childKey,slot.Path,hash);
                sources[slot.Node]=record;sources[childKey]=generatedRecord.Record(body);
                next=new(before.DeepClone().AsObject(),record,generatedRecord,body,saved.Version+1,(child?.Version??0)+1,true);
            }
            else if(selected==InnerCode&&previous is {Active:true}&&child is not null)
            {
                if(InnerNode(slot.Node)["retainedCode"]?["nonce"]?.ToString()!=slot.Nonce)return null;
                frame["nodes"]![index]=previous.Definition.DeepClone();
                sources[slot.Node]=previous.OriginalRecord;sources.Remove(previous.Record.Key);
                next=previous with{OriginalVersion=saved.Version+1,ChildVersion=child.Version+1,Active=false};
            }
            else return null;
            _=(observed with{Sources=sources}).Lower(graph);
            if(CreateRoutes(graph,sources) is not { } routes)return null;
            return new(slot,next,graph,sources,routes,[new(slot.Target,version,JsonSerializer.SerializeToElement(selected)),
                new(slot.Original,saved.Version,saved.Value.Clone()),new(slot.Child,child?.Version??0,JsonSerializer.SerializeToElement(body))]);
        }
        catch(Exception e)when(e is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
    bool ValidateInner(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<string,bool>? reserved)
    {
        if(commit.Changes is not [var marker,var original,var child]||!innerSlots.TryGetValue(marker.Target,out var slot)||
            marker.Value.ValueKind!=JsonValueKind.String||marker.BaseVersion!=(state.GetValueOrDefault(marker.Target)?.Version??0)||
            PrepareInner(slot,marker.Value.GetString()!,marker.BaseVersion,key=>state.GetValueOrDefault(key),reserved) is not { } plan||
            !plan.Changes.Zip(commit.Changes).All(x=>x.First.Target==x.Second.Target&&x.First.BaseVersion==x.Second.BaseVersion&&JsonElement.DeepEquals(x.First.Value,x.Second.Value)))return false;
        preparedInner=(commit.Id,plan);return true;
    }
    bool ApplyInner(RevisionCommit commit)
    {
        if(preparedInner is not { } prepared||prepared.Id!=commit.Id)return false;
        var plan=prepared.Plan;previous[plan.Slot.Target]=plan.Archive.Active?InnerCode:InnerGraph;
        innerArchives[plan.Slot.Target]=plan.Archive;current=plan.Graph;currentSources=plan.Sources;
        InstallRoutes(plan.Routes);preparedInner=null;return true;
    }
}
