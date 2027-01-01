using Confectory.Headless.Core;
using System.Text.Json;
using System.Text.Json.Nodes;


// A grant is one exact edge, never a set of interchangeable sources and targets.
// It is transient, owned by one MCP connection and contains no filesystem path.
internal sealed record MediaSource(string Id,string Name,string Format,string Hash);
// A pin grant describes exactly one scalar row. Raw JSON is used for stable
// equality on re-read, and never includes the containing Action or assets.
internal sealed record BindingPin(string Direction,string Label,
    [property:System.Text.Json.Serialization.JsonIgnore] string Row)
{
    public JsonElement Current=>JsonSerializer.Deserialize<JsonElement>(Row);
}
// Owner authorizes a specific existing resource at one compatible replacement
// pin. This is neither permission to change the resource nor to edit its siblings.
internal sealed record MediaTransfer(string Parameter,string Source,string Hash,string Version,MediaContract Contract);
internal sealed record MediaSlot(string Id,string Field,long Version,string Format,string? Button,string? Panel,string? Action,MediaFunction? Function=null,BindingPin? Pin=null,MediaTransfer? Transfer=null);
internal sealed record MediaCatalog(long Revision,long ResourceRevision,string[] Targets,MediaSource[] Sources,MediaSlot[] Slots);
internal sealed record MediaEdge(string Link,long Revision,long ResourceRevision,MediaSource? Source,MediaSlot Slot,string[] Targets)
{
    internal volatile bool Withdrawn;
    internal JsonElement Value()=>Source==null?throw new InvalidOperationException():JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{id=Source.Id,hash=Source.Hash}));
}
internal sealed record FieldSource(string Parameter,string Link);
internal sealed record MediaCall(string Id,string FunctionId,JsonElement? Binding,FieldSource[] FromFields);
internal sealed record MediaPlan(MediaEdge[] Links,Func<bool> Active,JsonElement? Binding=null,MediaCall[]? Calls=null,bool Transfer=false)
{
    // Review order matches CurrentMediaCalls: one complete Action, then one
    // row per direct property. Shared assets alone never imply a dependency.
    internal MediaEdge[] Fields=>Links.Where(e=>e.Slot.Function==null)
        .OrderBy(e=>e.Slot.Id,StringComparer.Ordinal).ThenBy(e=>e.Slot.Field,StringComparer.Ordinal).ToArray();
    internal bool Selectable=>Calls!=null&&Calls.Length+Fields.Length>1;
    internal int[] Units(){
        var fields=Fields;
        var ids=Enumerable.Range(0,Calls!.Length+fields.Length).ToArray();
        for(int i=0;i<Calls.Length;i++)
            foreach(var source in Calls[i].FromFields){
                int j=Array.FindIndex(fields,e=>e.Link==source.Link);
                if(j<0)throw new InvalidOperationException("No matching source field");
                int a=ids[i],b=ids[Calls.Length+j];
                for(int k=0;k<ids.Length;k++)if(ids[k]==b)ids[k]=a;
            }
        return ids;
    }
    internal MediaPlan SelectRows(int[] selected){
        var groups=Units();
        if(selected.Length==0||selected.Distinct().Count()!=selected.Length||
           selected.Any(i=>i<0||i>=groups.Length)||
           groups.Select((g,i)=>(g,i)).GroupBy(x=>x.g).Any(unit=>unit.Select(x=>selected.Contains(x.i)).Distinct().Count()>1))
            throw new InvalidOperationException("Select complete dependency groups");
        var calls=Calls!.Where((c,i)=>selected.Contains(i)).ToArray();
        var properties=Fields.Where((e,i)=>selected.Contains(Calls!.Length+i));
        var pins=Links.Where(e=>e.Slot.Function!=null&&calls.Any(c=>c.Id==e.Slot.Id));
        return this with{Calls=calls,Links=pins.Concat(properties).ToArray()};
    }
}

internal sealed partial class TargetCollaborationProbe
{
    bool DirectMedia(RevisionTarget t)=>Widgets?.IsImage(t)==true||Widgets?.IsSound(t)==true;
    bool MediaHistory(RevisionHistoryEntry entry)=>entry.WorkerOrigin is {Helper:"local-mcp"} o&&entry.Changes.Length is >=1 and <=8&&
        entry.Changes.Any(c=>DirectMedia(c.Target))&&
        entry.Changes.All(c=>DirectMedia(c.Target)?c.Before?.Value.GetString()=="":
            o.Task=="mcp-"+o.Worker&&GameButton(c.Target)&&FunctionCreation.IsManagedCall(c.After.Value))&&
        (o.Task=="media-"+o.Worker||o.Task=="mcp-"+o.Worker);

    bool MediaSlotAvailable(Role role,RevisionTarget t)=>MediaSlotEligible(role,t)&&journal.Get(t).Value.GetString()=="";
    bool MediaSlotEligible(Role role,RevisionTarget t)=>DirectMedia(t)&&
        WidgetOwner(role)&&role.Read.Contains(t.ObjectId)&&CatalogContains(t.ObjectId)&&semantic?.Retired(t.ObjectId)!=true&&
        journal.Contains(t)&&CanReadField(role,t)&&creation?.Available(t,journal)!=false&&
        descriptors.TryGetValue(t,out var field)&&field.Type=="string"&&field.Writable&&
        MayWrite(new Session("",role),t)&&Basis(t).Length==0&&Affected(t).Length==0&&
        journal.Get(t).Value.ValueKind==JsonValueKind.String;

    // Called under gate only for the inspected object. Expose structural use,
    // never match against private resource bytes, other scopes or draft values.
    object[] MediaProperties(Role role,string id,bool readOnly,IEnumerable<MediaEdge> edges)
    {
        if(Widgets is not {} w)return [];
        bool sprite=w.IsSprite(id);
        return journal.Targets(id).Where(t=>(DirectMedia(t)||sprite&&t.FieldId=="SourceImage")&&
            CanReadField(role,t)&&creation?.Available(t,journal)!=false).Select(t=>{
            var slot=DescribeMedia(t);
            bool bound=journal.Get(t).Value.GetString()!="";
            bool eligible=!readOnly&&!sprite&&MediaSlotAvailable(role,t);
            var grants=eligible?edges.Where(e=>e.Slot==slot&&MediaCurrent(e)).ToArray():[];
            var uses=sprite?w.ImageSlots.Where(k=>w.IsImage(k)&&role.Read.Contains(k.ObjectId)&&CatalogContains(k.ObjectId)&&
                semantic?.Retired(k.ObjectId)!=true&&journal.Contains(k)&&CanReadField(role,k)&&
                journal.Get(k).Value.GetString()=="sprite:"+id).Take(17).ToArray():[];
            return (object)new{slot.Field,slot.Format,slot.Version,bound,slot.Button,slot.Panel,slot.Action,
                consumers=uses.Take(16).Select(k=>new{k.ObjectId,k.FieldId}).ToArray(),more=uses.Length>16,
                relatedFields=w.IsSound(t)?journal.Targets(id).Where(k=>w.IsRegion(k)&&CanReadField(role,k)).Select(k=>k.FieldId).ToArray():[],
                permission=readOnly?"read_only":!eligible?"owner_edit_only":grants.Length>0?"review_required":"owner_source_selection",
                next=eligible?grants.Length==0?"workspace_list(media=true)":"workspace_stage_media":null,
                links=grants.Select(e=>new{e.Link,compatibleInputs=edges.Where(pin=>pin.Slot.Function!=null&&pin.Source==e.Source&&
                    pin.Slot.Format==slot.Format&&MediaCurrent(pin)).Select(pin=>new{pin.Link,caller=pin.Slot.Id,
                        function=pin.Slot.Function!.Id,pin.Slot.Function.Parameter}).ToArray()}).ToArray()};
        }).ToArray();
    }

    MediaSlot DescribeMedia(RevisionTarget t)
    {
        // Follow the existing PressedBinding → ButtonLayout → Panel/Action
        // references. Never infer a function argument from its spelling.
        string? Related(string? id,string field)
        {
            if(id==null)return null;
            var key=new RevisionTarget(id,field);
            if(!journal.Contains(key)||!CanReadField(McpRole(),key))return null;
            var value=journal.Get(key).Value;
            if(value.ValueKind==JsonValueKind.String)value=TypedDataCatalog.NativeText(value);
            return value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("$ref",out var r)&&
                r.GetString() is {} name&&McpRole().Read.Contains(name)&&CatalogContains(name)?name:null;
        }
        bool sound=Widgets!.IsSound(t);
        string? button=sound?Related(t.ObjectId,"Button"):Widgets.CopyType(t.ObjectId)==WidgetLayouts.Button?t.ObjectId:null;
        return new(t.ObjectId,t.FieldId,Version(t),sound?"wav":"png",button,Related(button??(Widgets.CopyType(t.ObjectId)==WidgetLayouts.Image?t.ObjectId:null),"Panel"),Related(button,"Action"));
    }

    IEnumerable<MediaSlot> FunctionSlots(Role role)=>functions?.GameWidgets!=null&&functions.GameWidgets==Widgets&&WidgetOwner(role)
        ?functions.ReferenceSlots(journal,t=>McpTargetVisible(role,t,true)).Where(s=>MayWrite(new Session("",role),new(s.Id,s.Field))):[];

    internal MediaCatalog MediaChoices()
    {
        lock(gate)
        {
            var role=McpRole();
            if(!WidgetOwner(role)||Widgets is not {} w)throw new InvalidOperationException("Owner Widget required");
            var ledger=Resources(false);
            var sources=new List<MediaSource>();
            if(ledger!=null){
                sources.AddRange(ledger.Pictures().Select(p=>new MediaSource(p.Id,p.Name,"png",p.Hash)));
                sources.AddRange(ledger.Waves().Select(p=>new MediaSource(p.Id,p.Name,"wav",p.Hash)));
            }
            var slots=w.ImageSlots.Concat(w.SoundSlots.Select(id=>new RevisionTarget(id,"Sound")))
                .Where(t=>MediaSlotAvailable(role,t)).Select(DescribeMedia).Concat(FunctionSlots(role)).ToArray();
            return new(journal.Revision,ledger?.ConfirmedRevision??0,CurrentHomeTargets(),sources.ToArray(),slots);
        }
    }

    internal bool MediaCurrent(MediaEdge edge)
    {
        lock(gate)
        {
            if(edge.Withdrawn||edge.Revision!=journal.Revision||Resources(false) is not {} ledger||
                ledger.ConfirmedRevision!=edge.ResourceRevision||!edge.Targets.SequenceEqual(CurrentHomeTargets()))return false;
            var slot=edge.Slot;var source=edge.Source;
            var key=new RevisionTarget(slot.Id,slot.Field);
            if(slot.Pin!=null)return source==null&&slot.Function is {Replace:true}&&FunctionSlots(McpRole()).Contains(slot);
            if(source==null)return false;
            if(slot.Transfer is {} transfer&&(source.Id!=transfer.Source||source.Hash!=transfer.Hash))return false;
            if(slot.Function!=null)return source.Format==slot.Format&&FunctionSlots(McpRole()).Contains(slot)&&
                ledger.VerifyReference(new(source.Id,source.Hash,slot.Function.Kind,slot.Format));
            if(!MediaSlotAvailable(McpRole(),key)||DescribeMedia(key)!=slot||slot.Format!=source.Format)return false;
            return Widgets!.IsImage(key)?source.Format=="png"&&ledger.VerifyPictures([new(source.Id,source.Hash)]):
                source.Format=="wav"&&ledger.VerifyWave(new(source.Id,source.Hash));
        }
    }

    internal object PinStates(MediaEdge edge,string? query,string? after)
    {
        lock(gate){
            if(edge.Slot.Pin==null||!MediaCurrent(edge)||functions==null)throw new LocalMcpBridge.McpRefusal("media_changed");
            return functions.BindingStates(journal,edge.Slot,query,after);
        }
    }

    bool CurrentMedia(MediaPlan plan,WorkerScalarDelta[] deltas)
    {
        if(!plan.Active()||plan.Links.Length!=deltas.Length)return false;
        for(int i=0;i<deltas.Length;i++){
            var link=plan.Links[i];var delta=deltas[i];var slot=link.Slot;
            if(!MediaCurrent(link)||delta.Target.Id!=slot.Id||delta.Target.Field!=slot.Field||
                delta.Target.Version!=slot.Version||!JsonElement.DeepEquals(delta.After,link.Value()))return false;
        }
        return true;
    }

    McpChange[]? CurrentMediaCalls(MediaPlan plan)
    {
        if(!plan.Active()||plan.Links.Length==0||plan.Links.Any(e=>!MediaCurrent(e))||
           functions==null||Resources(false) is not {} ledger)return null;
        var slot=plan.Links[0].Slot;
        if(plan.Calls is {} rows){
            var pins=plan.Links.Where(e=>e.Slot.Function!=null).ToArray();
            var fields=plan.Fields;
            if(plan.Binding!=null||rows.Length>4||plan.Links.Length>8||
               plan.Links.DistinctBy(e=>e.Link).Count()!=plan.Links.Length||
               pins.Any(e=>e.Slot.Function!.Replace!=plan.Transfer||e.Slot.Pin!=null||(e.Slot.Transfer!=null)!=plan.Transfer)||
               rows.DistinctBy(x=>x.Id).Count()!=rows.Length||
               pins.DistinctBy(e=>e.Slot.Id).Count()!=rows.Length||
               fields.DistinctBy(e=>(e.Slot.Id,e.Slot.Field)).Count()!=fields.Length)return null;
            var calls=new List<McpChange>();
            foreach(var binding in rows){
                var links=pins.Where(e=>e.Slot.Id==binding.Id).ToArray();
                // Initial calls may copy the granted field value. Replacements must
                // already use that exact asset. Neither type of link grants the other.
                foreach(var proxy in binding.FromFields){
                    var source=fields.SingleOrDefault(e=>e.Link==proxy.Link);
                    var pin=links.FirstOrDefault(e=>e.Slot.Function!.Parameter==proxy.Parameter);
                    if(source==null||pin==null||source.Source!=pin.Source||source.Slot.Format!=pin.Slot.Format)return null;
                }
                if(links.Length==0||links.Any(e=>e.Slot.Function!.Id!=binding.FunctionId)||
                   (binding.Binding==null)!=plan.Transfer)return null;
                var resolved=plan.Transfer?functions.TransferMedia(links,journal):
                    functions.BindMedia(new(links,plan.Active,binding.Binding),journal);
                if(resolved is not {} call||!FunctionCreation.ReferencesOf(call).All(ledger.VerifyReference))return null;
                var edge=links[0].Slot;
                calls.Add(new(edge.Id,edge.Field,edge.Version,call));
            }
            calls.AddRange(fields.Select(e=>new McpChange(e.Slot.Id,e.Slot.Field,e.Slot.Version,e.Value())));
            return calls.ToArray();
        }
        if(plan.Links.Any(e=>e.Slot.Function==null))return null;
        if(slot.Transfer!=null){
            if(plan.Binding!=null||plan.Links.Any(e=>e.Slot.Transfer==null))return null;
            var calls=new List<McpChange>();
            foreach(var group in plan.Links.GroupBy(e=>e.Slot.Id,StringComparer.Ordinal)){
                var edge=group.First().Slot;
                if(calls.Count>=4||functions.TransferMedia(group.ToArray(),journal) is not {} updated||
                   !FunctionCreation.ReferencesOf(updated).All(ledger.VerifyReference))return null;
                calls.Add(new(edge.Id,edge.Field,edge.Version,updated));
            }
            return calls.ToArray();
        }
        if(plan.Links.Any(e=>e.Slot.Transfer!=null)||functions.BindMedia(plan,journal) is not {} value||
           !FunctionCreation.ReferencesOf(value).All(ledger.VerifyReference))return null;
        return [new(slot.Id,slot.Field,slot.Version,value)];
    }

    internal WorkerScalarProposal StageMedia(MediaPlan plan)
    {
        lock(gate)
        {
            if(plan.Calls!=null||plan.Links.Any(e=>e.Slot.Function!=null)){
                if(CurrentMediaCalls(plan) is not {} calls||
                   plan.Calls!=null&&!ValidWidgetSave(McpRole(),calls.Select(c=>new RevisionChange(new(c.Id,c.Field),c.Version,c.Value)).ToArray(),true))
                    throw new LocalMcpBridge.McpRefusal("media_changed");
                // The native primary target is the first verified call. Link order
                // is independent of the canonical button order in a selective group.
                return CaptureNativeMcp("widget-call",new(calls[0].Id,calls[0].Field),
                    JsonSerializer.SerializeToElement(calls),plan.Links[0].Revision,media:true) with{Media=plan};
            }
            if(plan.Binding!=null||plan.Links.Select(e=>(e.Slot.Id,e.Slot.Field)).Distinct().Count()!=plan.Links.Length)
                throw new LocalMcpBridge.McpRefusal("duplicate_destination");
            var deltas=plan.Links.Select(e=>new WorkerScalarDelta(
                new(e.Slot.Id,e.Slot.Field,"string",e.Slot.Version,e.Revision,JsonSerializer.SerializeToElement("")),e.Value())).ToArray();
            if(!CurrentMedia(plan,deltas)||!ValidWidgetSave(McpRole(),deltas.Select(d=>
                new RevisionChange(new(d.Target.Id,d.Target.Field),d.Target.Version,d.After)).ToArray(),true))
                throw new LocalMcpBridge.McpRefusal("media_changed");
            string worker=Guid.NewGuid().ToString("N");
            return new("media-"+worker,worker,"local-mcp",deltas[0],"awaiting-verification",deltas,ExternalMcp:true)
                {Atomic=true,Media=plan};
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    internal sealed record SourcePick(string Key,string Source,string Hash);
    internal sealed record MediaRequest(string Id,string Operation,string? Code=null,long? Revision=null,long? ResourceRevision=null,
        string? Source=null,string? Hash=null,string? ObjectId=null,string? Field=null,long? Version=null,string? FunctionId=null,string? Parameter=null,string? Ticket=null,string[]? Selected=null,SourcePick[]? Picks=null);
    sealed class MediaClient
    {
        public readonly string Code=Guid.NewGuid().ToString("N");
        public readonly Dictionary<string,MediaEdge> Edges=new();
        public readonly Dictionary<string,MediaOffer> Offers=new(StringComparer.Ordinal);
        public readonly List<AccessBatch> Batches=[];
        public void Prune(MediaCatalog catalog){
            foreach(var old in Edges.Values.Where(e=>e.Revision!=catalog.Revision||
                e.ResourceRevision!=catalog.ResourceRevision).ToArray()){
                old.Withdrawn=true;
                Edges.Remove(old.Link);
            }
        }
        public void Clear(){foreach(var edge in Edges.Values)edge.Withdrawn=true;Edges.Clear();Offers.Clear();Batches.Clear();}
    }

    public object OwnerMedia(MediaRequest request)
    {
        lock(gate)
        {
            Expire();
            if(scope is not {ReadOnly:false} s||s.Project!=request.Id)throw new InvalidOperationException();
            if(request.Operation is "decideAccess" or "withdrawAccess" or "accessChoices")return DecideMediaAccess(s,request);
            if(request.Operation=="clear"){
                foreach(var client in s.Media.Values)client.Clear();
                s.Media.Clear();
                return new{cleared=true};
            }
            var catalog=s.State.MediaChoices();
            if(request.Operation=="choices")return catalog;
            var owner=s.Media.Values.SingleOrDefault(m=>m.Code==request.Code);
            // Revisions are monotonic, including Undo. Expired grants must
            // not consume the live-edge budget after successive approvals.
            // Proposal history retains its own snapshot and rechecks it.
            if(request.Operation is "allow" or "allowPin")owner?.Prune(catalog);
            var source=catalog.Sources.SingleOrDefault(a=>a.Id==request.Source&&a.Hash==request.Hash);
            var slot=catalog.Slots.SingleOrDefault(t=>t.Id==request.ObjectId&&t.Field==request.Field&&t.Version==request.Version&&t.Function?.Id==request.FunctionId&&t.Function?.Parameter==request.Parameter);
            if(slot==null||owner==null||owner.Edges.Count>=8||
                slot.Transfer is {} transfer&&(source?.Id!=transfer.Source||source.Hash!=transfer.Hash)||catalog.Targets.Length==0||
                (slot.Pin==null?request.Operation!="allow"||source==null||source.Format!=slot.Format:
                    request.Operation!="allowPin"||request.Source!=null||request.Hash!=null)||
                catalog.Revision!=request.Revision||catalog.ResourceRevision!=request.ResourceRevision||
                owner.Edges.Values.Any(e=>e.Slot.Id==slot.Id&&e.Slot.Field==slot.Field&&
                    (e.Slot.Function?.Id!=slot.Function?.Id||e.Slot.Function?.Parameter==slot.Function?.Parameter)&&s.State.MediaCurrent(e)))throw new InvalidOperationException();
            var edge=new MediaEdge(Guid.NewGuid().ToString("N"),catalog.Revision,catalog.ResourceRevision,source,slot,catalog.Targets);
            owner.Edges.Add(edge.Link,edge);
            return new{allowed=true,source,slot};
        }
    }

    object MediaList(Scope s,string client,JsonObject args)
    {
        if(!args.ContainsKey("forCaller"))Shape(args,"scopeId","projectId","media","query","forLink","after");
        if(s.ReadOnly||args["media"]?.GetValue<bool>()!=true)throw new McpRefusal("read_only");
        if(!s.Media.TryGetValue(client,out var owner)){
            if(s.Media.Count>=32)throw new McpRefusal("operation_refused");
            s.Media.Add(client,owner=new());
        }
        if(args.ContainsKey("forCaller"))return DiscoverAccess(s,owner,args);
        var query=Optional(args,"query",128);
        if(args.ContainsKey("forLink")){
            if(!owner.Edges.TryGetValue(Text(args,"forLink",32),out var selected))throw new McpRefusal("operation_refused");
            return s.State.PinStates(selected,query,Optional(args,"after",512));
        }
        if(args.ContainsKey("after"))throw new McpRefusal("operation_refused");
        var links=owner.Edges.Values.Where(e=>query==null||e.Source?.Id==query||e.Slot.Id==query||e.Slot.Function?.Id==query||
                e.Source?.Name.Contains(query,StringComparison.OrdinalIgnoreCase)==true||
                e.Slot.Pin?.Label.Contains(query,StringComparison.OrdinalIgnoreCase)==true)
            .Where(s.State.MediaCurrent).ToArray();
        // Never enumerate ungranted callers. After one explicit grant, compare
        // against the public signature. A query filtering one source must not
        // turn the other authorized links into apparent permission gaps.
        var transferChecks=links.Where(e=>e.Slot.Transfer!=null).DistinctBy(e=>e.Slot.Id).Select(edge=>{
            var slot=edge.Slot;var next=slot.Function!;
            var granted=owner.Edges.Values.Where(e=>e.Slot.Id==slot.Id&&e.Slot.Transfer!=null&&
                e.Slot.Function?.Id==next.Id&&s.State.MediaCurrent(e)).Select(e=>e.Slot.Function!.Parameter).ToHashSet(StringComparer.Ordinal);
            return new{slot.Id,from=slot.Action,to=next.Id,version=next.PackVersion,
                missing=next.Contract.Inputs.Where(p=>p.Format!=null&&!granted.Contains(p.Name)).Select(p=>p.Name).ToArray()};
        }).ToArray();
        return new{owner.Code,links,transferChecks,reviewRequired=true,capability="managed project PNG → empty Image, WAV → empty Sound, or authorized PNG/WAV pins in slot.function.contract. For slot.transfer, check transferChecks.missing by caller ID, then request owner authorization for each existing resource on the new Function. Pass replaceFunctions=true and all granted pins for 1–4 callers without binding. For selective review add bindings=[{id,functionId,fromFields?}]. Match any fromFields parameter to a NEW pin name and a separately granted empty property link for its existing resource. Old and new contract pins correspond by declaration order. First call requires all resource links and binding for scalar arguments and outputs. For slot.pin send only granted changes to binding.arguments or binding.outputs, by parameter name. Use media=true forLink=pin link ID for same-type state names and IDs (query, after optional). Otherwise with replace=true pass only changed links, no binding. Give code to owner in Home MCP. No file access or Function body edits."};
    }

    WorkerScalarProposal MediaProposal(Scope s,string client,JsonObject args)
    {
        Shape(args,"scopeId","projectId","links","binding","bindings","preview","replaceFunctions");
        bool transfer=args["replaceFunctions"]?.GetValue<bool>()??false;
        MediaCall[]? calls=null;
        if(args.ContainsKey("bindings")){
            if(args.ContainsKey("binding")||!transfer&&args.ContainsKey("replaceFunctions")||
                args["bindings"] is not JsonArray {Count:>=1 and <=4} items)throw new McpRefusal("invalid_binding");
            calls=items.Select(item=>{
                if(item is not JsonObject row||(transfer?row.ContainsKey("binding"):row["binding"] is not JsonObject))
                    throw new McpRefusal("invalid_binding");
                Shape(row,"id","functionId","binding","fromFields");
                FieldSource[] sources=[];
                if(row.ContainsKey("fromFields")){
                    if(row["fromFields"] is not JsonArray {Count:>=1 and <=8} itemsToCopy)throw new McpRefusal("invalid_binding");
                    sources=itemsToCopy.Select(item=>{
                        if(item is not JsonObject f)throw new McpRefusal("invalid_binding");
                        Shape(f,"parameter","link");
                        return new FieldSource(Text(f,"parameter",128),Text(f,"link",32));
                    }).ToArray();
                    if(sources.DistinctBy(f=>f.Parameter).Count()!=sources.Length)throw new McpRefusal("invalid_binding");
                }
                return new MediaCall(Text(row,"id"),Text(row,"functionId"),transfer?null:JsonSerializer.SerializeToElement(row["binding"]),sources);
            }).OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        }
        if(args.ContainsKey("binding")&&args["binding"] is not JsonObject)throw new McpRefusal("invalid_binding");
        if(!s.Media.TryGetValue(client,out var owner)||args["links"] is not JsonArray {Count:>=1 and <=8} rows)
            throw new McpRefusal("operation_refused");
        var edges=rows.Select(row=>row?.GetValue<string>() is {Length:32} key&&owner.Edges.TryGetValue(key,out var edge)?
            edge:throw new McpRefusal("operation_refused")).ToArray();
        if(args.ContainsKey("replaceFunctions")&&args["replaceFunctions"] is null||
            edges.Any(e=>(e.Slot.Function!=null||calls==null)&&(e.Slot.Transfer!=null)!=transfer))
            throw new McpRefusal("operation_refused");
        if(calls is {Length:1}&&edges.All(e=>e.Slot.Function!=null))throw new McpRefusal("invalid_binding");
        return s.State.StageMedia(new(edges,()=>!s.Closed&&s.Expires>DateTimeOffset.UtcNow,
            args["binding"]==null?null:JsonSerializer.SerializeToElement(args["binding"]),calls,transfer));
    }
}
