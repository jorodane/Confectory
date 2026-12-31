using System.Text.Json.Nodes;

// A selection token identifies a public transfer contract, never a resource.
// Only the owner can resolve its exact private sources and mint MediaEdges.
internal sealed record MediaOffer(string Token,long Revision,long Resources,string[] Targets,string Screen,string Label,MediaSlot[] Slots)
{
    public MediaSlot Caller=>Slots[0];
    public MediaFunction Destination=>Caller.Function!;
    public bool Initial=>!Destination.Replace;
    public bool Matches(MediaCatalog catalog)=>Revision==catalog.Revision&&Resources==catalog.ResourceRevision&&
        Targets.SequenceEqual(catalog.Targets)&&Slots.All(catalog.Slots.Contains);
}

internal sealed partial class TargetCollaborationProbe
{
    internal (long Revision,long Resources) MediaVersions()
    {
        lock(gate)return (journal.Revision,Resources(false)?.ConfirmedRevision??0);
    }

    internal MediaOffer[] PublicMediaOffers(string caller,long revision,string? query,string? after)
    {
        lock(gate){
            var role=McpRole();
            if(!McpAvailable||journal.IsUncertain||revision!=journal.Revision)
                throw new LocalMcpBridge.McpRefusal("media_changed");
            var targets=CurrentHomeTargets();
            var slots=FunctionSlots(role).Where(x=>x.Id==caller&&(x.Transfer!=null||x.Function is {Replace:false})).ToArray();
            if(slots.Length==0||targets.Length==0||
               !McpTargetVisible(role,new(caller,"Text"))||!McpTargetVisible(role,new(slots[0].Panel!,"DocumentTitle")))throw new LocalMcpBridge.McpRefusal("operation_refused");
            string label=journal.Get(new(caller,"Text")).Value.GetString()!;
            string screen=journal.Get(new(slots[0].Panel!,"DocumentTitle")).Value.GetString()!;
            return slots.GroupBy(t=>t.Function!.Id,StringComparer.Ordinal)
                .Where(g=>(query==null||g.Key.Contains(query,StringComparison.OrdinalIgnoreCase))&&
                    (after==null||string.CompareOrdinal(g.Key,after)>0))
                .OrderBy(g=>g.Key,StringComparer.Ordinal).Take(9)
                .Select(g=>new MediaOffer(Guid.NewGuid().ToString("N"),revision,Resources(false)?.ConfirmedRevision??0,
                    targets,screen,label,g.ToArray())).ToArray();
        }
    }

    // Validate the entire decision under the same project lock. No grant is
    // published until every selected row and every prerequisite still matches.
    internal void CheckMediaDecision(MediaOffer[] offers,MediaEdge[] edges)
    {
        lock(gate){
            if(!McpAvailable||journal.IsUncertain||offers.Length==0)throw new InvalidOperationException();
            var catalog=MediaChoices();
            if(!offers.All(o=>o.Matches(catalog))||!edges.All(MediaCurrent))throw new InvalidOperationException();
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    sealed record AccessRow(MediaOffer Offer,MediaEdge Edge);
    sealed class AccessBatch(MediaOffer[] choices,AccessRow[] rows,MediaEdge[] reused,string? purpose)
    {
        internal readonly string Id=Guid.NewGuid().ToString("N");
        internal readonly MediaOffer[] Offers=choices;
        internal readonly AccessRow[] Rows=rows;
        internal readonly MediaEdge[] Reused=reused;
        internal readonly string? Purpose=purpose;
        internal string State="pending";
        internal MediaEdge[] Issued=[];
    }

    static void RefreshAccess(Scope s,MediaClient owner)
    {
        var versions=s.State.MediaVersions();
        foreach(var item in owner.Offers.Values.Where(o=>(o.Revision,o.Resources)!=versions).ToArray())
            owner.Offers.Remove(item.Token);
        owner.Batches.RemoveAll(b=>!owner.Offers.ContainsKey(b.Offers[0].Token));
        // Polling Home after a commit must not revoke the caller's status-only
        // receipt. MediaCurrent already rejects every outdated link. Prune the
        // grant budget only when handling a new explicit request.
    }

    static object DiscoverAccess(Scope s,MediaClient owner,JsonObject args)
    {
        Shape(args,"scopeId","projectId","media","forCaller","bindingRevision","query","after");
        RefreshAccess(s,owner);
        var page=s.State.PublicMediaOffers(Text(args,"forCaller"),args["bindingRevision"]?.GetValue<long>()??-1,
            Optional(args,"query",128),Optional(args,"after",512));
        var options=page.Take(8).Select(candidate=>{
            var slot=candidate.Caller;var fn=candidate.Destination;
            var match=owner.Offers.Values.SingleOrDefault(x=>x.Slots.SequenceEqual(candidate.Slots)&&x.Targets.SequenceEqual(candidate.Targets));
            if(match==null){
                if(owner.Offers.Count>=128)throw new McpRefusal("operation_refused");
                owner.Offers.Add(candidate.Token,match=candidate);
            }
            var missing=match.Slots.Where(pin=>!owner.Edges.Values.Any(e=>e.Slot==pin&&s.State.MediaCurrent(e)))
                .Select(pin=>pin.Function!.Parameter).ToArray();
            var decision=owner.Batches.LastOrDefault(b=>b.Offers.Contains(match));
            // No source, previous binding, current state, destination object or
            // resource metadata crosses this boundary.
            return new{offer=match.Token,button=slot.Id,match.Label,match.Screen,match.Revision,
                initial=match.Initial,prior=slot.Transfer is {} previous?new{id=slot.Action,previous.Version,previous.Contract}:null,
                function=new{fn.Id,fn.PackVersion,fn.Signature,fn.Implementation,fn.Targets,fn.Contract},
                missing,status=missing.Length==0?"ready":decision?.State??"needed"};
        }).ToArray();
        return new{owner.Code,options,after=page.Length>8?page[7].Destination.Id:null,
            next="For initial inputs use workspace_stage_media requestAccess=[1–4 initial offers] and purpose (why the function needs these formats, no IDs or secrets). For transfers use requestAccess=[offer,...]. Check this listing after owner review. When ready use media=true query=button ID for granted links. For multiple initial calls supply exact bindings by id and functionId. Access does not approve changes."};
    }

    static object RequestMediaAccess(Scope s,string client,JsonObject args)
    {
        Shape(args,"scopeId","projectId","requestAccess","purpose");
        if(s.ReadOnly||!s.Media.TryGetValue(client,out var owner)||args["requestAccess"] is not JsonArray {Count:>=1 and <=4} list)
            throw new McpRefusal("operation_refused");
        RefreshAccess(s,owner);
        var offers=list.Select(n=>n?.GetValue<string>() is string id&&owner.Offers.TryGetValue(id,out var o)?o:
            throw new McpRefusal("media_changed")).OrderBy(o=>o.Caller.Id,StringComparer.Ordinal).ToArray();
        if(offers.DistinctBy(o=>o.Caller.Id).Count()!=offers.Length)throw new McpRefusal("duplicate_destination");
        // Initial assignments and transfers have different contracts and consent text.
        string? purpose=null;
        if(offers.Any(o=>o.Initial)){
            if(!offers.All(o=>o.Initial))throw new McpRefusal("mixed_media_operations");
            purpose=Text(args,"purpose",160).Trim();
            if(purpose.Length==0||purpose.Any(c=>char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
                throw new McpRefusal("invalid_purpose");
        }else if(args.ContainsKey("purpose"))throw new McpRefusal("operation_refused");
        var catalog=s.State.MediaChoices();
        if(!offers.All(o=>o.Matches(catalog)))throw new McpRefusal("media_changed");
        owner.Prune(catalog);
        var missing=new List<AccessRow>();var reused=new List<MediaEdge>();
        foreach(var o in offers){
            if(owner.Edges.Values.Any(e=>e.Slot.Id==o.Caller.Id&&e.Slot.Field=="Action"&&!o.Slots.Contains(e.Slot)))
                throw new McpRefusal("conflicting_grant");
            foreach(var slot in o.Slots){
                var existing=owner.Edges.Values.SingleOrDefault(e=>e.Slot==slot);
                if(existing!=null){
                    if(!s.State.MediaCurrent(existing))throw new McpRefusal("media_changed");
                    reused.Add(existing);continue;
                }
                MediaSource? source=null;
                if(slot.Transfer is {} t)
                    source=catalog.Sources.SingleOrDefault(a=>a.Id==t.Source&&a.Hash==t.Hash&&a.Format==slot.Format)
                        ??throw new McpRefusal("media_changed");
                missing.Add(new(o,new(Guid.NewGuid().ToString("N"),o.Revision,o.Resources,source,slot,o.Targets)));
            }
        }
        if(missing.Count==0)return new{status="ready",requested=0,reused=reused.Count};
        var prior=owner.Batches.SingleOrDefault(b=>b.Offers.SequenceEqual(offers));
        if(prior!=null){
            if(prior.Purpose!=purpose)throw new McpRefusal("check_existing_request");
            return new{status=prior.State,ticket=prior.Id,requested=0,reused=reused.Count};
        }
        if(owner.Batches.Count>=8||missing.Count+owner.Edges.Count>8||
            owner.Batches.Any(b=>b.Rows.Any(row=>missing.Any(x=>x.Edge.Slot==row.Edge.Slot||
                b.State=="pending"&&x.Edge.Slot.Id==row.Edge.Slot.Id))))
            throw new McpRefusal("check_existing_request");
        var batch=new AccessBatch(offers,missing.ToArray(),reused.ToArray(),purpose);
        owner.Batches.Add(batch);
        return new{status=batch.State,ticket=batch.Id,requested=batch.Rows.Length,reused=reused.Count};
    }

    static object[] OwnerAccessStatus(Scope? s)
    {
        if(s==null||s.ReadOnly)return [];
        var views=new List<object>();
        foreach(var owner in s.Media.Values.Where(c=>c.Batches.Count!=0)){
            RefreshAccess(s,owner);
            foreach(var b in owner.Batches.Where(b=>b.State=="pending"||b.Issued.Length!=0)){
                var first=b.Offers[0];
                views.Add(new{ticket=b.Id,status=b.State,first.Initial,b.Purpose,helper=s.Channel?.Actor,owner.Code,first.Revision,first.Targets,
                    reused=b.Reused.Length,rows=b.Rows.Where(r=>b.State=="pending"||b.Issued.Any(e=>e.Link==r.Edge.Link)).Select(r=>{
                        var slot=r.Edge.Slot;
                        return new{key=r.Edge.Link,r.Offer.Label,r.Offer.Screen,button=slot.Id,slot.Format,
                            source=b.State=="pending"?r.Edge.Source:b.Issued.Single(e=>e.Link==r.Edge.Link).Source,
                            from=slot.Action,previous=slot.Transfer?.Parameter,fn=slot.Function!.Id,slot.Function.PackVersion,
                            slot.Function.Parameter,slot.Function.Signature,slot.Function.Implementation,
                            outputs=slot.Transfer is {} t?t.Contract.Outputs.Zip(slot.Function.Contract.Outputs,(x,y)=>new{from=x.Name,to=y.Name}).ToArray():null,
                            initialOutputs=r.Offer.Initial?slot.Function.Contract.Outputs.Select(x=>x.Name).ToArray():null};
                    }).ToArray()});
            }
        }
        return views.ToArray();
    }

    static object DecideMediaAccess(Scope s,MediaRequest request)
    {
        var owner=s.Media.Values.SingleOrDefault(c=>c.Batches.Any(t=>t.Id==request.Ticket))??throw new InvalidOperationException();
        RefreshAccess(s,owner);
        var b=owner.Batches.SingleOrDefault(t=>t.Id==request.Ticket)??throw new InvalidOperationException();
        bool initial=b.Offers[0].Initial;
        if(request.Operation=="accessChoices"){
            if(!initial||b.State!="pending"||request.Selected!=null||request.Picks!=null)throw new InvalidOperationException();
            var catalog=s.State.MediaChoices();
            if(!b.Offers.All(o=>o.Matches(catalog)))throw new InvalidOperationException();
            // Resolved on explicit owner interaction only. No list, count or
            // availability is returned by the public discovery/status tools.
            return new{sources=catalog.Sources.Where(a=>b.Rows.Any(r=>r.Edge.Slot.Format==a.Format)).ToArray()};
        }
        if(request.Operation=="withdrawAccess"){
            if(b.Issued.Length==0||request.Selected!=null||request.Picks!=null)throw new InvalidOperationException();
            foreach(var edge in b.Issued){edge.Withdrawn=true;owner.Edges.Remove(edge.Link);}
            b.Issued=[];b.State="withdrawn";return new{withdrawn=true};
        }
        if(b.State!="pending"||request.Selected is not {Length:<=8} keys||keys.Distinct().Count()!=keys.Length)
            throw new InvalidOperationException();
        var issued=b.Rows.Where(row=>keys.Contains(row.Edge.Link)).Select(row=>row.Edge).ToArray();
        if(issued.Length!=keys.Length)throw new InvalidOperationException();
        if(initial&&keys.Length>0){
            if(request.Picks is not {} picks||picks.Length!=keys.Length||
               picks.Any(x=>x==null)||picks.DistinctBy(x=>x.Key).Count()!=keys.Length)throw new InvalidOperationException();
            var catalog=s.State.MediaChoices();
            for(int i=0;i<issued.Length;i++){
                var edge=issued[i];
                var pick=picks.SingleOrDefault(p=>p.Key==edge.Link)??throw new InvalidOperationException();
                var source=catalog.Sources.SingleOrDefault(a=>a.Format==edge.Slot.Format&&a.Id==pick.Source&&a.Hash==pick.Hash)
                    ??throw new InvalidOperationException();
                issued[i]=edge with{Source=source};
            }
        }else if(request.Picks!=null)throw new InvalidOperationException();
        if(issued.Length!=0){
            if(owner.Edges.Count+issued.Length>8||b.Reused.Any(e=>!owner.Edges.ContainsKey(e.Link))||
                b.Rows.Any(row=>owner.Edges.Values.Any(e=>e.Slot.Id==row.Edge.Slot.Id&&e.Slot.Field=="Action"&&
                    (e.Slot.Function?.Id!=row.Edge.Slot.Function!.Id||e.Slot.Function!.Parameter==row.Edge.Slot.Function.Parameter))))
                throw new InvalidOperationException();
            s.State.CheckMediaDecision(b.Offers,[..b.Reused,..issued]);
            foreach(var edge in issued)owner.Edges.Add(edge.Link,edge);
        }
        b.Issued=issued;
        b.State=issued.Length==0?"denied":issued.Length==b.Rows.Length?"granted":"partial";
        return new{status=b.State,allowed=issued.Length};
    }
}
