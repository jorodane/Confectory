using Confectory.Core;
using Confectory.Headless.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

// The pack owns the parameter metadata. The client cannot supply a handle,
// filesystem path, provider, or an unapproved resource value.
internal sealed record MediaPin(string Name,string Type,string? Kind=null,string? Format=null);
internal sealed record MediaContract(MediaPin[] Inputs,MediaPin[] Outputs,string Returns);
internal sealed record MediaFunction(string Id,string Parameter,string Type,string Signature,string PackVersion,
    string Implementation,SortedDictionary<string,string> Targets,string Result,string Kind,MediaContract Contract,bool Replace);

internal sealed partial class FunctionCreation
{
    readonly Dictionary<string,MediaContract> referenceCalls=new(StringComparer.Ordinal);
    static MediaContract? ReferenceProfile(Registry registry,Element f)
    {
        const string ns="Confectory.ResourceTypes";
        if(f.Parent!=null||f.Signature is not {Return:"int",Args.Count:>=1 and <=4} sig||
           !sig.Args.Any(a=>a.Type==ManagedReference.ClrType)||BlueprintAsync.Has(f)||
           BlueprintExecutionBranches.Has(f)||f.Provides.Count!=1||
           registry.Packs.GetValueOrDefault(ns)?.Version!="1"||
           registry.Packs[PackPaths.Namespace(f.Id)].Dependencies.GetValueOrDefault(ns)?.Version!="1"||
           !ManagedReference.Compatible(registry.Get(ManagedReference.Schema,"schema",f.Id)))return null;
        string? Tag(string key)=>f.Values.GetValueOrDefault(key)?.Value is {ValueKind:JsonValueKind.String} tag?tag.GetString():null;
        var inputs=new List<MediaPin>();var outputs=new List<MediaPin>();
        foreach(var a in sig.Args){
            if(a.Mode!=null&&!a.IsOut)return null;
            if(Primitive(a.Type)){
                (a.IsOut?outputs:inputs).Add(new(a.Name,a.Type));
                continue;
            }
            if(a.Mode!=null||a.Type!=ManagedReference.ClrType)return null;
            // Preserve v1 unary declarations. Mixed signatures must name
            // each exact pin, including when their CLR types are identical.
            string suffix=sig.Args.Count==1?"":"_"+a.Name;
            var kind=Tag("resourceKind"+suffix);var format=Tag("resourceFormat"+suffix);
            if((kind,format) is not (("image","png") or ("file","wav")))return null;
            inputs.Add(new(a.Name,a.Type,kind,format));
        }
        return new(inputs.ToArray(),outputs.ToArray(),sig.Return);
    }

    internal static bool IsManagedCall(JsonElement v)=>v.ValueKind==JsonValueKind.Object&&
        v.TryGetProperty("arguments",out var a)&&a.ValueKind==JsonValueKind.Array&&
        a.EnumerateArray().Any(row=>row.ValueKind==JsonValueKind.Object&&row.TryGetProperty("resource",out _));

    static ManagedReference? ReferenceValue(JsonElement row)
    {
        if(row.ValueKind!=JsonValueKind.Object||!Shape(row,"name","resource")||
           row.GetProperty("resource") is not {ValueKind:JsonValueKind.Object} r||
           !Shape(r,"id","hash","kind","format"))return null;
        var value=new ManagedReference(StringAt(r,"id")??"",StringAt(r,"hash")??"",StringAt(r,"kind")??"",StringAt(r,"format")??"");
        return value.Valid()?value:null;
    }
    internal static IEnumerable<ManagedReference> ReferencesOf(JsonElement v)=>
        IsManagedCall(v)?v.GetProperty("arguments").EnumerateArray().Select(ReferenceValue).OfType<ManagedReference>():[];
    IEnumerable<ManagedReference> CallResources(RevisionJournal journal)
    {
        if(installed==null)yield break;
        foreach(var page in AllPages())
        foreach(var b in PageButtons(page))
        foreach(var r in ReferencesOf(journal.Get(new(Control(page,b),"Action")).Value))yield return r;
    }
    internal IEnumerable<RigAssetCatalog.PictureRef> CallPictures(RevisionJournal journal)=>
        CallResources(journal).Where(r=>r.Format=="png").Select(r=>new RigAssetCatalog.PictureRef(r.Id,r.Hash))
            .Concat(GameWidgets?.Pictures(journal)??[]).Distinct();
    internal IEnumerable<WidgetLayouts.WaveRef> CallSounds(RevisionJournal journal)=>
        CallResources(journal).Where(r=>r.Format=="wav").Select(r=>new WidgetLayouts.WaveRef(r.Id,r.Hash));

    internal IEnumerable<MediaSlot> ReferenceSlots(RevisionJournal journal,Func<RevisionTarget,bool> visible)
    {
        if(referenceCalls.Count==0||!HasWidgetScope(journal,visible)||!visible(EntryBody))yield break;
        foreach(var page in AllPages())
        foreach(var btn in PageButtons(page)){
            string id=Control(page,btn),panel=Root(page);
            var key=new RevisionTarget(id,"Action");
            var current=journal.Get(key);
            bool replace=IsManagedCall(current.Value);
            if(!visible(key)||StringAt(current.Value,"$ref") is not {} prior||
               (replace?ResolveCall(current.Value)==null:
                RequiresBinding(id)||!Shape(current.Value,"$ref")||!VisibleScreenFunction(prior,visible)))continue;
            string result=replace?StringAt(current.Value,"result")!:panel;
            if(!visible(new(result,"Initial"))||StateName(result,"int")==null)continue;
            foreach(var (name,contract) in referenceCalls){
                var pack=packCalls[name];
                if(replace&&name!=prior){
                    var previous=packCalls[prior];
                    if(!CompatibleMedia(previous,pack)||!CanUseFunction(name,visible)||!CanUseFunction(prior,visible))continue;
                    var from=referenceCalls[prior];
                    for(int index=0;index<contract.Inputs.Length;index++){
                        var pin=contract.Inputs[index];
                        if(pin.Format==null||ReferenceValue(current.Value.GetProperty("arguments")[index]) is not {} r)continue;
                        yield return new(id,"Action",current.Version,pin.Format,id,panel,prior,
                            new(name,pin.Name,pin.Type,pack.Signature.Format(),pack.Version,pack.Implementation,pack.Targets,
                                result,pin.Kind!,contract,true),Transfer:new(from.Inputs[index].Name,r.Id,r.Hash,previous.Version,from));
                    }
                    continue;
                }
                foreach(var arg in contract.Inputs.Where(a=>a.Format!=null))
                    yield return new(id,"Action",current.Version,arg.Format!,id,panel,prior,
                        new(name,arg.Name,arg.Type,pack.Signature.Format(),pack.Version,pack.Implementation,pack.Targets,
                            result,arg.Kind!,contract,replace));
                if(!replace)continue;
                string label=journal.Get(new(id,"Text")).Value.GetString()!;
                foreach(var (pins,field,direction) in new[]{(contract.Inputs,"arguments","input"),(contract.Outputs,"outputs","output")}){
                    foreach(var pin in pins.Where(p=>p.Format==null)){
                        var selected=current.Value.GetProperty(field).EnumerateArray().Single(x=>StringAt(x,"name")==pin.Name);
                        yield return new(id,"Action",current.Version,"binding",id,panel,prior,
                            new(name,pin.Name,pin.Type,pack.Signature.Format(),pack.Version,pack.Implementation,pack.Targets,
                                result,direction,contract,true),new(direction,label,selected.GetRawText()));
                    }
                }
            }
        }
    }

    // CLR types alone cannot distinguish e.g. two reference pins with reversed formats.
    bool CompatibleMedia(PackCall from,PackCall to)=>
        from.Id!=to.Id&&from.Signature.Matches(to.Signature)&&
        referenceCalls.TryGetValue(from.Id,out var prior)&&referenceCalls.TryGetValue(to.Id,out var next)&&
        prior.Inputs.Select(p=>(p.Kind,p.Format)).SequenceEqual(next.Inputs.Select(p=>(p.Kind,p.Format)));

    internal JsonElement? TransferMedia(MediaEdge[] edges,RevisionJournal journal)
    {
        var slot=edges[0].Slot;
        var key=new RevisionTarget(slot.Id,"Action");
        var before=journal.Get(key).Value;
        if(slot.Function is not {} fn||StringAt(before,"$ref") is not {} old||old!=slot.Action||
           !packCalls.TryGetValue(old,out var prior)||!packCalls.TryGetValue(fn.Id,out var next)||
           !CompatibleMedia(prior,next)||ResolveCall(before)==null||
           edges.Any(e=>e.Slot.Function?.Id!=fn.Id||e.Slot.Action!=old||e.Slot.Transfer==null)||
           edges.Select(e=>e.Slot.Function!.Parameter).Distinct(StringComparer.Ordinal).Count()!=edges.Length||
           edges.Length!=fn.Contract.Inputs.Count(p=>p.Format!=null))return null;
        // Every edge has just been matched against its exact live slot and source
        // by MediaCurrent. Reuse the standard rebind, preserving all other fields.
        var value=Rebind(before,next);
        return WidgetValue(key,value)?value:null;
    }

    // Keep resource authority and binding authority disjoint. Build from
    // the confirmed Action, never from a client-supplied copy of the call.
    static JsonElement? PatchPins(MediaPlan plan,JsonElement previous)
    {
        if(plan.Binding is not {ValueKind:JsonValueKind.Object} patch||
            plan.Links.Any(e=>e.Slot.Pin==null||e.Source!=null))return null;
        var pending=plan.Links.ToDictionary(e=>e.Slot.Function!.Parameter,StringComparer.Ordinal);
        var call=JsonNode.Parse(previous.GetRawText())!.AsObject();
        foreach(var group in patch.EnumerateObject()){
            if(group.Name is not ("arguments" or "outputs")||group.Value.ValueKind!=JsonValueKind.Array||
                group.Value.GetArrayLength()==0||call[group.Name] is not JsonArray rows)return null;
            bool output=group.Name=="outputs";
            foreach(var edit in group.Value.EnumerateArray()){
                if(edit.ValueKind!=JsonValueKind.Object||StringAt(edit,"name") is not {} name||
                    !pending.Remove(name,out var link)||link.Slot.Pin!.Direction!=(output?"output":"input")||
                    !(output?Shape(edit,"name","state"):Shape(edit,"name","source")||Shape(edit,"name","literal")))return null;
                var old=rows.SingleOrDefault(x=>x!["name"]!.GetValue<string>()==name);
                if(old==null||old["resource"]!=null||JsonElement.DeepEquals(link.Slot.Pin.Current,edit))return null;
                rows[rows.IndexOf(old)]=JsonNode.Parse(edit.GetRawText());
            }
        }
        return pending.Count==0?JsonSerializer.SerializeToElement(call):null;
    }

    // Resolve the complete result once, including unchanged outputs and conditions.
    internal JsonElement? BindMedia(MediaPlan plan,RevisionJournal journal)
    {
        var slot=plan.Links[0].Slot;
        if(slot.Function is not {} fn||plan.Links.Any(e=>e.Slot.Id!=slot.Id||e.Slot.Function?.Id!=fn.Id)||
           plan.Links.DistinctBy(e=>e.Slot.Function!.Parameter).Count()!=plan.Links.Length)return null;
        var key=new RevisionTarget(slot.Id,"Action");
        var previous=journal.Get(key).Value;
        if(plan.Links.Any(e=>e.Slot.Pin!=null))
            return fn.Replace&&PatchPins(plan,previous) is {} edited&&WidgetValue(key,edited)?edited:null;
        JsonObject call;
        if(fn.Replace){
            if(plan.Binding!=null)return null;
            call=JsonNode.Parse(previous.GetRawText())!.AsObject();
        }else{
            call=plan.Binding is {} mapping?JsonNode.Parse(mapping.GetRawText())!.AsObject():new();
            if(call.Any(x=>x.Key is not ("arguments" or "outputs" or "enabledWhen" or "next" or "nextWhen")))return null;
            call["$ref"]=fn.Id;call["signature"]=fn.Signature;call["packVersion"]=fn.PackVersion;call["result"]=fn.Result;
            if(call.ContainsKey("arguments")&&call["arguments"] is not JsonArray)return null;
            var scalars=call["arguments"] as JsonArray??new();
            var args=new JsonArray();int n=0;
            foreach(var pin in fn.Contract.Inputs){
                if(pin.Format==null){
                    if(n>=scalars.Count||scalars[n] is not JsonObject item||item.ContainsKey("resource"))return null;
                    args.Add(item.DeepClone());n++;
                }else args.Add(null);
            }
            if(n!=scalars.Count)return null;
            call["arguments"]=args;
        }
        var rows=call["arguments"]!.AsArray();
        foreach(var edge in plan.Links){
            var input=edge.Slot.Function!;
            int i=Array.FindIndex(fn.Contract.Inputs,p=>p.Name==input.Parameter);
            if(i<0)return null;
            if(edge.Source is not {} source)return null;
            var updated=JsonSerializer.SerializeToNode(new{name=input.Parameter,resource=new{
                id=source.Id,hash=source.Hash,format=source.Format,kind=input.Kind}});
            if(JsonNode.DeepEquals(rows[i],updated))return null;
            rows[i]=updated;
        }
        if(rows.Any(x=>x==null))return null;
        var value=JsonSerializer.SerializeToElement(call);
        return WidgetValue(key,value)?value:null;
    }
}
