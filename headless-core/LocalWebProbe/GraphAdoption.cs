using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

// Projection during approval and journal replay. No provisional name is
// installed in the live import set. Each command retains its lexical proof.
internal sealed partial class FunctionCreation
{
    internal static bool GraphRows(JsonElement? rows)=>rows is {ValueKind:JsonValueKind.Array} r&&
        r.GetArrayLength()>0&&r[0].ValueKind==JsonValueKind.Object&&r[0].TryGetProperty("uses",out _);
    internal static bool PublishedGraphs(RevisionChange[] changes)=>changes.Length>=6&&changes[4].Target.FieldId==Rewire&&
        changes[4].Value.ValueKind==JsonValueKind.Object&&changes[4].Value.TryGetProperty("adopt",out _);

    static IEnumerable<(string Owner,JsonObject Row)> CallRows(JsonArray root)
    {
        return root[0]!["localFunctions"]!=null ? LocalRows(root) : root.Select(r=>("$root",r!.AsObject()));
    }
    object[] SelectableCells(JsonElement calls)
    {
        if(!LinearCalls(calls))return [];
        var root=JsonNode.Parse(calls.GetRawText())!.AsArray();
        return CallRows(root).Where(x=>x.Row["cell"]!=null&&x.Row["id"]?.ToString() is {} id&&
            widgetFunctions.TryGetValue(id,out var f)&&!frameFunctions.ContainsKey(id)&&BoundSlot(id)==null&&
            f.Signature.Args.All(p=>Primitive(p.Type))).Select(x=>(object)new{owner=x.Owner,
                cell=x.Row["cell"]!.ToString(),function=x.Row["id"]!.ToString(),signature=x.Row["signature"]!.ToString()}).ToArray();
    }
    JsonElement? MapGraph(JsonElement calls,JsonElement uses,string published,FunctionSignature contract)
    {
        if(!LinearCalls(calls)||uses.ValueKind!=JsonValueKind.Array||uses.GetArrayLength()==0)return null;
        var root=JsonNode.Parse(calls.GetRawText())!.AsArray();
        var sites=CallRows(root).Where(x=>x.Row["cell"]!=null)
            .ToDictionary(x=>(x.Owner,x.Row["cell"]!.ToString()),x=>x.Row);
        var remaps=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal);
        foreach(var use in uses.EnumerateArray()){
            if(!Shape(use,"owner","cell","function","signature","pins")||
                StringAt(use,"function") is not {} old||StringAt(use,"owner") is not {} owner||
                StringAt(use,"cell") is not {} cell||!sites.Remove((owner,cell),out var row)||
                row["id"]?.ToString()!=old||!widgetFunctions.TryGetValue(old,out var f)||
                frameFunctions.ContainsKey(old)||BoundSlot(old)!=null||f.Signature.Return!=contract.Return||
                StringAt(use,"signature")!=f.Signature.Format()||row["signature"]?.ToString()!=f.Signature.Format()||
                row["arguments"] is not JsonObject args||use.GetProperty("pins") is not {ValueKind:JsonValueKind.Object} pins||
                !Shape(pins,f.Signature.Args.Select(p=>p.Name).ToArray())||f.Signature.Args.Count!=contract.Args.Count)return null;
            var names=new HashSet<string>(StringComparer.Ordinal);
            var mapped=new JsonObject();
            if(!remaps.TryGetValue(owner,out var outputs))remaps[owner]=outputs=new(StringComparer.Ordinal);
            foreach(var p in f.Signature.Args){
                if(StringAt(pins,p.Name) is not {} to||!names.Add(to)||
                    !contract.Args.Any(a=>a.Name==to&&a.Mode==p.Mode&&a.Type==p.Type))return null;
                if(p.IsOut)outputs.Add(cell+"."+p.Name,cell+"."+to);
                else mapped.Add(to,args[p.Name]!.DeepClone());
            }
            row["id"]=published;row["signature"]=contract.Format();row["arguments"]=mapped;
        }
        foreach(var (owner,names) in remaps){
            if(owner=="$root")MapSources(root,"node",names);
            else{
                var def=root[0]!["localFunctions"]!.AsArray().OfType<JsonObject>().Single(x=>x["id"]!.ToString()==owner);
                MapSources(def["calls"],"node",names);
                MapSources(def["exports"],"node",names);
            }
        }
        return JsonSerializer.SerializeToElement(root);
    }

    internal RevisionChange[]? AdoptGraphs(string name,RevisionChange[] declaration,JsonElement rows,long revision,
        Func<RevisionTarget,RevisionValue?> get,Func<RevisionTarget,bool>? visible=null,Func<RevisionTarget,bool>? writable=null)
    {
        var id=Qualified(name);
        if(declaration.Length!=4||rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength() is <1 or >30||
           Read(id,declaration[0].Value) is not {Signature:var next}||next.Args.Any(a=>!Primitive(a.Type))||
           widgetFunctions.ContainsKey(id))return null;
        var projection=(FunctionCreation)MemberwiseClone();
        projection.widgetFunctions=new(widgetFunctions,StringComparer.Ordinal){[id]=(name,next)};
        bool Access(RevisionTarget t)=>t==ContractTarget(name)||t==BodyTarget(name)||visible?.Invoke(t)!=false;
        var changed=new HashSet<string>(StringComparer.Ordinal);
        var result=new List<RevisionChange>();
        foreach(var row in rows.EnumerateArray()){
            if(!Shape(row,"body","version","signature","uses")||StringAt(row,"body") is not {} caller||
               !changed.Add(caller)||!composed.TryGetValue(caller,out var current)||
               StringAt(row,"signature")!=widgetFunctions[caller].Signature.Format()||
               row.GetProperty("version") is not {ValueKind:JsonValueKind.Number} token||!token.TryGetInt64(out long v))return null;
            RevisionTarget key=new(caller,Rewire);
            if(writable?.Invoke(key)==false||(get(key)?.Version??0)!=v||
               MapGraph(current,row.GetProperty("uses"),id,next) is not {} calls)return null;
            var command=JsonSerializer.SerializeToElement(new{revision,signature=StringAt(row,"signature"),calls});
            if(projection.PlanRewire(key,command,revision,get,visible==null?null:Access,true,writable) is not [var edit,var graph])return null;
            result.Add(edit with{Value=JsonSerializer.SerializeToElement(new{revision,signature=StringAt(row,"signature"),calls,adopt=row})});
            result.Add(graph);
        }
        return projection.SharedContracts(result.Where(c=>c.Target.FieldId==Rewire).ToArray())?result.ToArray():null;
    }

    bool ReplayGraphs(RevisionCommit frame,RevisionChange[] declaration,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,string name)
    {
        var changes=frame.Changes[4..];
        if(changes.Length%2!=0||FlowPairs(changes).Count()*2!=changes.Length||
           FlowPairs(changes).Any(p=>!Shape(p.Command.Value,"revision","signature","calls","adopt")))return false;
        var rows=JsonSerializer.SerializeToElement(FlowPairs(changes).Select(p=>p.Command.Value.GetProperty("adopt")));
        return AdoptGraphs(name,declaration,rows,frame.Revision-1,t=>state.GetValueOrDefault(t)) is {} exact&&
            exact.Length==changes.Length&&exact.Zip(changes).All(p=>p.First.Target==p.Second.Target&&
                p.First.BaseVersion==p.Second.BaseVersion&&JsonElement.DeepEquals(p.First.Value,p.Second.Value));
    }
}
