using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Core;

internal sealed partial class LocalMcpBridge
{
    sealed record PackNeed(string Pack,string Function,string Target,string Proof);
    sealed record PackTicket(string Id,string Proof,long Revision,PackNeed[] Needs);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PackDecision(string Id,string Operation,string Proof,string? Ticket=null);

    object RequestPack(Scope current,string client,JsonObject args)
    {
        if(current.ReadOnly)throw new McpRefusal("read_only");
        JsonObject[] rows;
        if(args.ContainsKey("needs")){
            Shape(args,"scopeId","projectId","revision","needs");
            if(args["needs"] is not JsonArray {Count:>=1 and <=8} array)throw new McpRefusal("operation_refused");
            rows=array.Select(n=>n as JsonObject??throw new McpRefusal("operation_refused")).ToArray();
            foreach(var row in rows)Shape(row,"pack","version","function","target","proof");
        }else{
            Shape(args,"scopeId","projectId","revision","pack","version","function","target","proof");
            rows=[args];
        }
        var offers=current.State.PackOffers();
        long revision=args["revision"]?.GetValue<long>()??-1;
        var needs=rows.Select(row=>{
            var pack=Text(row,"pack");
            string function=Text(row,"function"),target=Text(row,"target",80);
            if(offers.SingleOrDefault(o=>o.Pack==pack) is not {Active:false} offer||
               Text(row,"version",80)!=offer.Version||revision!=offer.Revision||Text(row,"proof",128)!=offer.Proof||
               !offer.Targets.Contains(target)||!offer.Functions.Any(f=>f.Id==function))
                throw new McpRefusal("operation_refused");
            return new PackNeed(pack,function,target,offer.Proof);
        }).OrderBy(n=>n.Pack,StringComparer.Ordinal).ToArray();
        if(needs.DistinctBy(n=>n.Pack).Count()!=needs.Length)throw new McpRefusal("operation_refused");
        var proof=needs.Length==1?needs[0].Proof:JsonData.Digest(needs);
        foreach(var expired in current.PackTickets.Where(x=>x.Value.Revision!=revision).ToArray())
            current.PackTickets.Remove(expired.Key);
        if(current.PackTickets.TryGetValue(client,out var old)){
            if(!old.Needs.SequenceEqual(needs))throw new McpRefusal("operation_refused");
            return new{ticket=old.Id,requested=true,granted=false};
        }
        if(current.PackTickets.Count>=8)throw new McpRefusal("operation_refused");
        var ticket=new PackTicket(Guid.NewGuid().ToString("N"),proof,revision,needs);
        current.PackTickets[client]=ticket;
        return new{ticket=ticket.Id,requested=true,granted=false};
    }

    static object? OwnerPackStatus(Scope? current)
    {
        if(current is not {ReadOnly:false}||!current.State.CanRequestPack)return null;
        var offers=current.State.PackOffers();
        var active=offers.Where(o=>o.Active).ToArray();
        var rows=current.PackTickets.Values.Where(t=>t.Needs.All(n=>offers.Any(o=>!o.Active&&o.Proof==n.Proof)))
            .Select(t=>{
                var requested=t.Needs.Select(n=>offers.Single(o=>o.Proof==n.Proof)).ToArray();
                var deps=requested.SelectMany(o=>o.Dependencies).Where(d=>!requested.Any(o=>o.Pack==d.Namespace))
                    .GroupBy(d=>d.Namespace).Select(g=>new{g.First().Namespace,g.First().Version,g.First().AlreadyRequired,
                        parents=g.SelectMany(d=>d.Parents).Distinct().Order(StringComparer.Ordinal)});
                return new{t.Id,t.Proof,t.Revision,t.Needs,requested[0].Targets,dependencies=deps};
            }).ToArray();
        if(active.Length==0&&rows.Length==0)return null;
        return new{retained=active.Any(o=>o.Retained),rows,
            packs=offers.Where(o=>o.Active||rows.Any(r=>r.Needs.Any(n=>n.Proof==o.Proof))).Select(o=>new{
                o.Pack,o.Version,o.Proof,o.Active,o.Retained,o.Revision,impact=o.Active?current.State.PackImpact(o.Pack,true):null,functions=o.Functions.Select(f=>new{f.Id,f.Signature})}).ToArray()};
    }

    internal object OwnerPack(PackDecision request)
    {
        lock(gate){
            Expire();
            if(scope is not {ReadOnly:false} current||current.Project!=request.Id)throw new InvalidOperationException();
            if(request.Operation=="withdraw"&&request.Ticket==null)
                return current.State.SetPackUse([request.Proof],false);
            var found=current.PackTickets.SingleOrDefault(p=>p.Value.Id==request.Ticket&&p.Value.Proof==request.Proof);
            if(found.Key==null)throw new InvalidOperationException();
            if(request.Operation=="reject"){
                current.PackTickets.Remove(found.Key);
                return new{rejected=true};
            }
            if(request.Operation!="approve")throw new InvalidOperationException();
            var change=current.State.SetPackUse(found.Value.Needs.Select(n=>n.Proof).ToArray(),true);
            current.PackTickets.Clear();
            return change;
        }
    }
}
