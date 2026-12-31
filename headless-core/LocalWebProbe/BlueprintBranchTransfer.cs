using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Native scope-transfer/transfer planners prove the exclusive execution
// lanes. No free-form edge edits or guessed data/storage remaps.
internal sealed class BlueprintBranchTransfer
{
    public const string Field="$scope-transfer";
    readonly ObservedBlueprint observed;
    sealed record Lane(string Id,string Anchor,string Port,string Exit,string[] Order);
    sealed record Command(string Op,string Source,string From,string To,string Port,string Lane,string Anchor,string Side,long Version);
    internal sealed record Projection(JsonObject Graph,Dictionary<string,byte[]> Sources);
    readonly List<Projection> prior=[];
    public bool Active=>prior.Count!=0;
    public long Version{get;private set;}
    public string Value{get;private set;}="$unconnected";
    public BlueprintBranchTransfer(ObservedBlueprint observed){this.observed=observed;}
    static string S(JsonNode? node,string key)=>node![key]!.GetValue<string>();
    static bool Case(Lane lane)=>lane.Id.StartsWith("case:",StringComparison.Ordinal);
    static JsonObject Query(JsonObject graph,string action,JsonArray? edits=null)=>BlueprintCellRegion.Query(new JsonObject
        {["action"]=action,["graph"]=graph.DeepClone(),["edits"]=edits??new JsonArray()});
    static (Lane[] Lanes,HashSet<string> Movable)? Read(JsonObject graph)
    {
        try
        {
            var options=Query(graph,"scope-transfer-options");
            var lanes=options["lanes"]!.AsArray().Select(row=>new Lane(S(row,"id"),S(row,"anchor"),S(row,"port"),S(row,"exit"),
                row!["order"]!.AsArray().Select(item=>item!.GetValue<string>()).ToArray())).ToArray();
            return(lanes,options["movable"]!.AsArray().Select(item=>item!.GetValue<string>()).ToHashSet(StringComparer.Ordinal));
        }
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or InvalidDataException){return null;}
    }
    static string Text(Command command)=>JsonSerializer.Serialize(command,new JsonSerializerOptions(JsonSerializerDefaults.Web));
    IEnumerable<Command> Commands(JsonObject graph)
    {
        if(Active)yield return new("undo","","","","","","","",Version);
        if(prior.Count>=8||Read(graph) is not { } scope)yield break;
        foreach(var source in scope.Movable.Order(StringComparer.Ordinal))
        {
            var from=scope.Lanes.Single(lane=>lane.Order.Contains(source));
            foreach(var to in scope.Lanes.Where(lane=>lane.Id!=from.Id&&(Case(lane)||Case(from))))
            {
                // Represent exact native gaps. The root entry gap is usable
                // in the selector, and has a separate local endpoint target.
                for(int i=0;i<=to.Order.Length;i++)
                {
                    string left=i==0?to.Anchor:to.Order[i-1],right=i==to.Order.Length?to.Exit:to.Order[i];
                    string port=i==0?to.Port:"next";
                    string anchor=i<to.Order.Length?to.Order[i]:i>0?to.Order[i-1]:
                        to.Id=="root-before"?to.Exit:to.Id=="root-after"?to.Anchor:"$empty";
                    string side=i<to.Order.Length||i==0&&to.Id!="root-after"?"before":"after";
                    yield return new("move",source,left,right,port,to.Id,anchor,side,Version);
                }
            }
        }
    }
    public string[] Choices(JsonObject graph)=>new[]{Value}.Concat(Commands(graph).Select(Text)).Distinct(StringComparer.Ordinal).Take(256).ToArray();
    public bool Admitted(JsonObject graph)=>Version!=0||Read(graph) is not null&&Commands(graph).Any();
    static JsonObject Edge(string from,string port,string to)=>new(){["action"]="route",["node"]=from,["port"]=port,["to"]=to};
    JsonObject? Candidate(JsonObject graph,Command command)
    {
        if(Read(graph) is not { } scope)return null;
        var source=scope.Lanes.Single(lane=>lane.Order.Contains(command.Source));
        var target=scope.Lanes.Single(lane=>lane.Id==command.Lane);
        if(Case(source)!=Case(target))return Query(graph,"scope-transfer",new JsonArray(new JsonObject
        {
            ["action"]="crossCase",["node"]=command.Source,["definition"]=new JsonObject
            {["lane"]=command.Lane,["anchor"]=command.Anchor,["side"]=command.Side}
        }))["graph"]!.AsObject();
        if(!Case(source)||!Case(target))return null;
        var edits=new JsonArray();
        foreach(var lane in scope.Lanes.Where(Case))
        {
            var order=lane.Order.Where(id=>id!=command.Source).ToList();
            if(lane.Id==target.Id)
            {
                int index=command.From==lane.Anchor&&command.Port==lane.Port?0:order.IndexOf(command.From)+1;
                if(index<0||index>order.Count)return null;
                order.Insert(index,command.Source);
            }
            edits.Add(Edge(lane.Anchor,lane.Port,order.FirstOrDefault()??lane.Exit));
            for(int i=0;i<order.Count;i++)edits.Add(Edge(order[i],"next",i+1<order.Count?order[i+1]:lane.Exit));
        }
        var result=graph.DeepClone().AsObject();result["edges"]=Query(graph,"transfer",edits)["edges"]!.DeepClone();return result;
    }
    public Projection? Prepare(JsonObject graph,Dictionary<string,byte[]> sources,string value)
    {
        try
        {
            var command=Commands(graph).Take(255).SingleOrDefault(command=>Text(command)==value);
            if(command is null)return null;
            if(command.Op=="undo")return prior.Count==0?null:prior[^1];
            if(Candidate(graph,command) is not { } candidate)return null;
            var implementation=new Parser(observed.ImplementationWithCalls(candidate),"<scope-transfer>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=candidate.DeepClone(),
                ["featureContracts"]=observed.Contracts(candidate),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var hashes=definitions["nodes"]!.AsArray().ToDictionary(row=>S(row,"id"),row=>S(row,"definitionHash"),StringComparer.Ordinal);
            var records=new Dictionary<string,byte[]>(sources,StringComparer.Ordinal);
            foreach(var (key,bytes) in sources)
            {
                if(!hashes.TryGetValue(key,out var hash))return null;
                var record=ObservedBlueprint.ParseObject(bytes);
                if(record["definitionHash"]?.ToString()==hash)continue;
                // The native planner permits only one independent void
                // node to change branch ownership. All other ABI identities
                // and exact source records must remain intact.
                if(key!=command.Source||record.Count!=4||record["node"]?.ToString()!=key)return null;
                record["definitionHash"]=hash;records[key]=Encoding.UTF8.GetBytes(record.ToJsonString());
            }
            _=(observed with{Sources=records}).Lower(candidate);
            return new(candidate,records);
        }
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or InvalidDataException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
    public void Apply(JsonObject graph,Dictionary<string,byte[]> sources,string value,Projection projection)
    {
        if(JsonNode.Parse(value)?["op"]?.ToString()=="undo")prior.RemoveAt(prior.Count-1);
        else prior.Add(new(graph,sources));
        Version++;Value=value;
    }
}
