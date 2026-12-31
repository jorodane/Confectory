using Confectory.Core;
using Confectory.Headless.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

// Imported project functions have immutable public contracts. Publish a new
// symbol and move only the approved call edges. Other imported, inherited,
// compiled and private consumers continue to see the old symbol.
internal sealed partial class FunctionCreation
{
    bool PortableEdge(string id,JsonElement call,out FunctionSignature signature)
    {
        signature=null!;
        if(!widgetFunctions.TryGetValue(id,out var old)||BoundSlot(id)!=null||
           frameFunctions.ContainsKey(id)||IsManagedCall(call)||ResolveCall(call)==null||
           old.Signature.Args.Any(p=>!Primitive(p.Type)))return false;
        signature=old.Signature;
        return true;
    }

    // Pin correspondence is a complete typed permutation (including out).
    // No inference from position, label, or equal runtime values.
    internal RevisionChange[]? Adopt(string name,RevisionChange[] declaration,JsonElement rows,
        RevisionJournal journal,Func<RevisionTarget,bool> allowed)
    {
        if(rows.ValueKind!=JsonValueKind.Array||rows.GetArrayLength() is <1 or >60||
           declaration.Length!=4||Read(Qualified(name),declaration[0].Value) is not {Signature:var next}||
           next.Args.Any(a=>!Primitive(a.Type)))return null;
        var result=new List<RevisionChange>();
        var unique=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in rows.EnumerateArray()){
            if(row.ValueKind!=JsonValueKind.Object||!Shape(row,"id","version","function","signature","pins")||StringAt(row,"id") is not {} id||
               !unique.Add(id)||StringAt(row,"function") is not {} from||
               row.GetProperty("version") is not {ValueKind:JsonValueKind.Number} v||!v.TryGetInt64(out long version)||
               row.GetProperty("pins") is not {ValueKind:JsonValueKind.Object} pins)return null;
            RevisionTarget t=new(id,"Action");
            if(!allowed(t)||!journal.Contains(t)||journal.Get(t) is not {Value:var call} old||
               old.Version!=version||StringAt(call,"$ref")!=from||!WidgetValue(t,call)||
               !PortableEdge(from,call,out var prior)||prior.Format()!=StringAt(row,"signature")||
               prior.Return!=next.Return||prior.Args.Count!=next.Args.Count||pins.EnumerateObject().Count()!=next.Args.Count)return null;
            var copy=JsonNode.Parse(call.GetRawText())!.AsObject();
            copy["$ref"]=Qualified(name);copy["signature"]=next.Format();
            foreach(bool output in new[]{false,true}){
                var key=output?"outputs":"arguments";
                var mapped=new Dictionary<string,JsonObject>(StringComparer.Ordinal);
                int index=0;
                foreach(var p in prior.Args.Where(a=>a.IsOut==output)){
                    if(StringAt(pins,p.Name) is not {} target||
                       !next.Args.Any(a=>a.Name==target&&a.Type==p.Type&&a.Mode==p.Mode))return null;
                    var port=copy[key]![index++]!.DeepClone().AsObject();
                    port["name"]=target;
                    if(!mapped.TryAdd(target,port))return null;
                }
                if(index==0)continue;
                copy[key]=new JsonArray(next.Args.Where(p=>p.IsOut==output).Select(p=>(JsonNode)mapped[p.Name]).ToArray());
            }
            var value=JsonSerializer.SerializeToElement(copy);
            if(ResolveCall(value,(name,next))==null)return null;
            result.Add(new(t,version,value));
        }
        return result.ToArray();
    }

    // Validate the whole new declaration against the pre-commit inventory.
    // Recheck preserved pin payloads on replay, without installing a speculative
    // function into any live catalog.
    internal bool Adoption(RevisionCommit frame,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var c=frame.Changes;
        if(c.Length is <5 or >64||(c[4].Target.FieldId!="Action"&&!PublishedGraphs(c))||
           frame.Author!="owner"||frame.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null}||
           MarkerName(c[0].Target) is not {} name||Marker(name)!=c[0].Target||
           WidgetFunctionPlan(c[0].Target,c[0].Value,state.ContainsKey) is not {Length:4} exact||
           !exact.Zip(c).All(p=>p.First.Target==p.Second.Target&&p.Second.BaseVersion==0&&JsonElement.DeepEquals(p.First.Value,p.Second.Value))||
           Read(Qualified(name),c[0].Value) is not {Signature:var next}||next.Args.Any(p=>!Primitive(p.Type)))return false;
        if(PublishedGraphs(c))return ReplayGraphs(frame,exact,state,name);
        foreach(var edge in c.Skip(4)){
            if(edge.Target.FieldId!="Action"||!state.TryGetValue(edge.Target,out var old)||old.Version!=edge.BaseVersion||
               !WidgetValue(edge.Target,old.Value)||StringAt(old.Value,"$ref") is not {} from||
               !PortableEdge(from,old.Value,out var prior)||prior.Return!=next.Return||
               StringAt(edge.Value,"$ref")!=Qualified(name)||ResolveCall(edge.Value,(name,next))==null)return false;
            static JsonObject Rest(JsonElement value){
                var o=JsonNode.Parse(value.GetRawText())!.AsObject();
                foreach(var key in new[]{"$ref","signature","arguments","outputs"})o.Remove(key);
                return o;
            }
            if(!JsonNode.DeepEquals(Rest(old.Value),Rest(edge.Value)))return false;
            foreach(bool output in new[]{false,true}){
                var key=output?"outputs":"arguments";
                static JsonObject Payload(JsonElement v,string key,int index){
                    var o=JsonNode.Parse(v.GetProperty(key)[index].GetRawText())!.AsObject();
                    o.Remove("name");return o;
                }
                var ports=prior.Args.Where(p=>p.IsOut==output).Select((p,i)=>(p.Type,data:Payload(old.Value,key,i))).ToList();
                int index=0;
                foreach(var p in next.Args.Where(p=>p.IsOut==output)){
                    var data=Payload(edge.Value,key,index++);
                    int at=ports.FindIndex(x=>x.Type==p.Type&&JsonNode.DeepEquals(x.data,data));
                    if(at<0)return false;
                    ports.RemoveAt(at);
                }
                if(ports.Count!=0)return false;
            }
        }
        return true;
    }
}

internal sealed partial class TargetCollaborationProbe
{
    WorkerScalarProposal SelectedEdges(WorkerScalarProposal proposal,int[]? selected)
    {
        var native=proposal.Native!;
        var request=native.Adoption!.Value;
        if(selected is not {Length:>0}||selected.Distinct().Count()!=selected.Length||
           selected.Any(i=>i<0||i>=request.GetArrayLength())||!CurrentWorker(proposal))
            throw new InvalidOperationException("Select current call sites");
        var ordered=selected.Order().ToArray();
        var projected=CaptureNativeMcp("widget-function",native.Changes[0].Target,
            JsonSerializer.SerializeToElement(new{declaration=native.Changes[0].Value,adopt=ordered.Select(i=>request[i])}),
            proposal.Delta.Target.Revision);
        int stride=FunctionCreation.GraphRows(request)?2:1;
        if(!SameChanges(projected.Native!.Changes,[..native.Changes.Take(4),..ordered.SelectMany(i=>native.Changes.Skip(4+i*stride).Take(stride))]))
            throw new InvalidOperationException("Selected call site changed");
        WithdrawWorkerReviews(proposal.Task);
        return proposal with{Native=projected.Native,Delta=projected.Delta};
    }
    bool AdoptionHistory(RevisionHistoryEntry entry)=>entry.WorkerOrigin?.Helper=="local-mcp"&&
        entry.Changes.Length>=5&&functions?.MarkerName(entry.Changes[0].Target)!=null&&
        entry.Changes.Skip(4).All(c=>c.Target.FieldId=="Action"&&c.Before!=null&&WidgetEdit(c.Target));
}
