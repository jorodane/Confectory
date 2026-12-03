using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native existing next/case/completion destinations and optional edge presence.
// Stable node IDs, enum/async contracts, node-record hashes and declared
// port identities do not change. The native lowerer is the proof, not a new flow model.
internal sealed class BlueprintRouteEditor
{
    public const string Type="route",Unconnected="$unconnected";
    public sealed record Route(RevisionTarget Target,string From,string Port,string Initial,string[] Choices);
    readonly ObservedBlueprint observed;
    JsonObject current;
    readonly Dictionary<RevisionTarget,Route> routes=new();
    readonly Dictionary<(string From,string Port),int> originalEdgeOrder;
    readonly Dictionary<RevisionTarget,string> previous=new();
    (Guid Commit,RevisionTarget Target,string Before,JsonObject Graph)? prepared;
    BlueprintRouteEditor(ObservedBlueprint observed,JsonObject graph)
    {
        this.observed=observed;current=graph;
        originalEdgeOrder=graph["edges"]!.AsArray().Select((edge,index)=>(Key:(edge!["from"]!.GetValue<string>(),edge["port"]!.GetValue<string>()),Index:index))
            .ToDictionary(row=>row.Key,row=>row.Index);
    }
    public static BlueprintRouteEditor? Admit(ObservedBlueprint observed)
    {
        if(observed.Cell.Length!=0)return null;
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        if(graph["profile"]?.ToString() is not (FeatureBlueprint.SwitchProfile or BlueprintAsync.Profile))return null;
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
        var edges=graph["edges"]!.AsArray().OfType<JsonObject>().ToArray();
        // A bounded per-graph proof budget for this first editor slice.
        // Larger native graphs keep the existing immutable topology.
        if(nodes.Length>16||edges.Length>32)return null;
        var result=new BlueprintRouteEditor(observed,graph);
        string[] destinations=nodes.Select(node=>node["id"]!.GetValue<string>())
            .Concat(graph["exits"]!.AsObject().Select(exit=>"exit:"+exit.Key))
            .Concat(nodes.Where(node=>node["control"]?.ToString()=="switch"||node["async"]?.GetValue<bool>()==true)
                .Select(node=>"return:"+node["id"]!.GetValue<string>()))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        // Native enum member IDs already define optional case ports;
        // an async declaration already defines its completion port. The
        // editor may bind/unbind those edges, never invent a new port ID.
        var ports=edges.Where(edge=>edge.Count==3).Select(edge=>(
            From:edge["from"]!.GetValue<string>(),Port:edge["port"]!.GetValue<string>())).ToHashSet();
        foreach(var node in nodes)
        {
            string id=node["id"]!.GetValue<string>();
            if(node["control"]?.ToString()=="switch"&&node["executionEnum"]?["members"] is JsonArray members)
            {
                foreach(var member in members)ports.Add((id,"case:"+member!["id"]!.GetValue<string>()));
                ports.Add((id,"default"));
            }
            if(node["async"]?.GetValue<bool>()==true)ports.Add((id,"completion"));
        }
        if(ports.Count>64)return null;
        foreach(var (from,port) in ports.OrderBy(pair=>pair.From,StringComparer.Ordinal).ThenBy(pair=>pair.Port,StringComparer.Ordinal))
        {
            if(!(port is "next" or "completion" or "default"||port.StartsWith("case:",StringComparison.Ordinal)))continue;
            var target=new RevisionTarget(observed.Implementation,"$route:"+from+":"+port);
            var edge=edges.SingleOrDefault(item=>item["from"]?.ToString()==from&&item["port"]?.ToString()==port);
            if(edge is null&&port=="next")continue;
            string to=edge?["to"]?.GetValue<string>()??Unconnected;
            var route=new Route(target,from,port,to,[]);
            var options=port=="next"?destinations:destinations.Append(Unconnected);
            string[] choices=options.Where(value=>value==to||result.Candidate(route,value) is not null).Append(to).Distinct(StringComparer.Ordinal).ToArray();
            if(choices.Length>1)result.routes.Add(target,route with {Choices=choices});
        }
        return result.routes.Count==0?null:result;
    }
    JsonObject? Candidate(Route route,string destination)
    {
        try
        {
            var graph=current.DeepClone().AsObject();
            var edges=graph["edges"]!.AsArray();
            var edge=edges.OfType<JsonObject>().SingleOrDefault(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port);
            if(destination==Unconnected)
            {
                if(route.Port=="next")return null;
                if(edge is not null)edges.Remove(edge);
            }
            else if(edge is null)
            {
                // Restoring a captured explicit edge also restores its
                // original relative position, without moving other edges.
                var added=new JsonObject{["from"]=route.From,["port"]=route.Port,["to"]=destination};
                int order=originalEdgeOrder.GetValueOrDefault((route.From,route.Port),int.MaxValue);
                var successor=edges.OfType<JsonObject>().FirstOrDefault(item=>originalEdgeOrder.GetValueOrDefault(
                    (item["from"]!.GetValue<string>(),item["port"]!.GetValue<string>()),int.MaxValue)>order);
                if(successor is null)edges.Add(added);else edges.Insert(edges.IndexOf(successor),added);
            }
            else edge["to"]=destination;
            _=observed.Lower(graph);
            return graph;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
    }
    public IEnumerable<Route> Routes=>routes.Values;
    public Route? Find(RevisionTarget target)=>routes.GetValueOrDefault(target);
    public RevisionTarget[] Related(RevisionTarget target)=>Find(target) is null?[]:routes.Keys.Where(key=>key!=target).ToArray();
    public JsonObject View()=>current.DeepClone().AsObject();
    public long Revision(RevisionJournal journal)=>routes.Keys.Where(journal.Contains).Sum(key=>journal.Get(key).Version);
    public string? Previous(RevisionTarget target)=>previous.GetValueOrDefault(target);
    public RevisionValue Value(Route route,RevisionJournal journal)=>journal.Contains(route.Target)?journal.Get(route.Target):new(0,JsonSerializer.SerializeToElement(route.Initial));
    string Destination(Route route)=>current["edges"]!.AsArray().OfType<JsonObject>().SingleOrDefault(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port)?["to"]?.GetValue<string>()??Unconnected;
    public bool Valid(RevisionTarget target,JsonElement value)=>Find(target) is { } route&&value.ValueKind==JsonValueKind.String&&
        route.Choices.Contains(value.GetString(),StringComparer.Ordinal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>
        Valid(target,value)&&Find(target) is { } route&&Destination(route)!=value.GetString()&&Candidate(route,value.GetString()!) is not null?
        [new(target,Value(route,journal).Version,value)]:null;
    public bool ValidateCommit(RevisionCommit commit)
    {
        prepared=null;
        if(!commit.Changes.Any(change=>Find(change.Target) is not null))return true;
        if(commit.Changes is not [var change]||!Valid(change.Target,change.Value)||Find(change.Target) is not { } route||
            Destination(route)==change.Value.GetString()||Candidate(route,change.Value.GetString()!)is not { } graph)return false;
        prepared=(commit.Id,change.Target,Destination(route),graph);return true;
    }
    public void ObserveApplied(RevisionCommit commit)
    {
        if(prepared is not { } plan||plan.Commit!=commit.Id)return;
        previous[plan.Target]=plan.Before;current=plan.Graph;prepared=null;
    }
}
