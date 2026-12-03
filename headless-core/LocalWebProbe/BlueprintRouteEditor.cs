using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native existing next/case/completion destinations only. The graph's
// stable node IDs, enum/async contract, node-record hashes and port set
// do not change. The native lowerer is the proof, not a new flow model.
internal sealed class BlueprintRouteEditor
{
    public const string Type="route";
    public sealed record Route(RevisionTarget Target,string From,string Port,string Initial,string[] Choices);
    readonly ObservedBlueprint observed;
    JsonObject current;
    readonly Dictionary<RevisionTarget,Route> routes=new();
    readonly Dictionary<RevisionTarget,string> previous=new();
    (Guid Commit,RevisionTarget Target,string Before,JsonObject Graph)? prepared;
    BlueprintRouteEditor(ObservedBlueprint observed,JsonObject graph)
    {
        this.observed=observed;current=graph;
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
        foreach(var edge in edges)
        {
            string from=edge["from"]!.GetValue<string>(),port=edge["port"]!.GetValue<string>(),to=edge["to"]!.GetValue<string>();
            if(edge.Count!=3||!(port is "next" or "completion" or "default"||port.StartsWith("case:",StringComparison.Ordinal)))continue;
            var target=new RevisionTarget(observed.Implementation,"$route:"+from+":"+port);
            var route=new Route(target,from,port,to,[]);
            string[] choices=destinations.Where(value=>value==to||result.Candidate(route,value) is not null).Append(to).Distinct(StringComparer.Ordinal).ToArray();
            if(choices.Length>1)result.routes.Add(target,route with {Choices=choices});
        }
        return result.routes.Count==0?null:result;
    }
    JsonObject? Candidate(Route route,string destination)
    {
        try
        {
            var graph=current.DeepClone().AsObject();
            var edge=graph["edges"]!.AsArray().OfType<JsonObject>().Single(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port);
            edge["to"]=destination;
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
    string Destination(Route route)=>current["edges"]!.AsArray().OfType<JsonObject>().Single(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port)["to"]!.GetValue<string>();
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
