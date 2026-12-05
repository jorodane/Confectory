using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native existing root flow editing; implementation definitions are
// re-bound only by an explicit grouped enum + authored body receipt.
internal sealed class BlueprintRouteEditor
{
    public const string Type="route",Unconnected="$unconnected",EnumType="execution-enum-edit";
    public sealed record Route(RevisionTarget Target,string From,string Port,string Initial,string[] Choices,bool PropertyInput=false,string? PropertyLife=null,string? PropertyNode=null,string? To=null);
    public sealed record EnumEdit(RevisionTarget Target,string Node,RevisionTarget Source);
    public sealed record RecordRebind(string Node,string OriginalHash,string Hash,string Source);
    sealed record EnumPlan(JsonObject Graph,Dictionary<string,byte[]> Sources,JsonObject Prior,string Body,long SourceVersion,EnumEdit Edit,Dictionary<RevisionTarget,Route> Routes);
    readonly ObservedBlueprint observed;
    Dictionary<string,byte[]> currentSources;
    JsonObject current;
    readonly Dictionary<RevisionTarget,Route> routes=new();
    readonly HashSet<RevisionTarget> allRoutes=new();
    readonly Dictionary<RevisionTarget,Route> propertyLife=new(),propertyInputCache=new();
    sealed record RemovedProperty(JsonObject Node,JsonObject Incoming,JsonObject Outgoing,int NodeIndex,int IncomingIndex,int OutgoingIndex,string Selection);
    readonly Dictionary<RevisionTarget,RemovedProperty> propertyArchives=new();
    const string Included="$included";
    static string PropertyId(string from,string to)=>"p_"+JsonData.HashBytes(Encoding.UTF8.GetBytes(from+"\n"+to)).ToLowerInvariant()[..16];
    readonly Dictionary<RevisionTarget,EnumEdit> enums=new();
    readonly Dictionary<string,Dictionary<string,JsonObject>> knownMembers=new(StringComparer.Ordinal);
    readonly Dictionary<(string From,string Port),int> originalEdgeOrder;
    readonly Dictionary<RevisionTarget,string> previous=new();
    readonly Dictionary<RevisionTarget,(JsonObject Contract,string Body,long Version)> previousEnums=new();
    (Guid Commit,RevisionTarget Target,string Before,JsonObject Graph)? prepared;
    (Guid Commit,EnumPlan Plan)? preparedEnum;
    BlueprintRouteEditor(ObservedBlueprint observed,JsonObject graph)
    {
        this.observed=observed;current=graph;currentSources=new(observed.Sources,StringComparer.Ordinal);
        originalEdgeOrder=graph["edges"]!.AsArray().Select((edge,index)=>(Key:(edge!["from"]!.GetValue<string>(),edge["port"]!.GetValue<string>()),Index:index))
            .ToDictionary(row=>row.Key,row=>row.Index);
        // Direct synchronous native code enums only; private/public
        // wrapper/async contracts remain separate scopes.
        if(graph["profile"]?.ToString()==FeatureBlueprint.SwitchProfile)
            foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>node["kind"]?.ToString()=="code"&&
                node["control"]?.ToString()=="switch"&&node["executionEnum"] is JsonObject&&node["implementationContext"] is null&&
                node["signature"]?["return"]?.ToString()=="void"))
            {
                string id=node["id"]!.GetValue<string>();
                if(!currentSources.ContainsKey(id))continue;
                var target=new RevisionTarget(observed.Implementation,"$execution-enum:"+id);
                enums.Add(target,new(target,id,new(observed.Implementation,"node:"+id)));
                knownMembers[id]=Members(Contract(id)).ToDictionary(row=>row["id"]!.GetValue<string>(),row=>row.DeepClone().AsObject(),StringComparer.Ordinal);
            }
    }
    public static BlueprintRouteEditor? Admit(ObservedBlueprint observed)
    {
        if(observed.Cell.Length!=0)return null;
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        if(!observed.IsPropertyGraph&&graph["profile"]?.ToString() is not (FeatureBlueprint.SwitchProfile or BlueprintAsync.Profile))return null;
        if(graph["nodes"]!.AsArray().Count>16||graph["edges"]!.AsArray().Count>32)return null;
        var result=new BlueprintRouteEditor(observed,graph);
        if((observed.IsPropertyGraph?result.CreatePropertyInputs():result.CreateRoutes(graph,result.currentSources)) is not { } routes)return null;
        if(observed.IsPropertyGraph)
        {
            result.CreatePropertyLifecycle();
            result.RefreshPropertyRoutes();
        }
        else result.InstallRoutes(routes);
        return result.routes.Count==0&&result.enums.Count==0?null:result;
    }

    // The existing graph transaction/lowering path also serves exact
    // property argument binding changes. Only existing feature inputs
    // of the exact native type, or the original binding, are offered.
    // In particular an object receiver is never a declaration ID.
    Dictionary<RevisionTarget,Route> CreatePropertyInputs()
    {
        var signature=new Parser(observed.FeatureSource,"<property-feature>").ParseElement().Signature!;
        var result=new Dictionary<RevisionTarget,Route>();
        foreach(var node in current["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())))
        {
            string id=node["id"]!.GetValue<string>();
            foreach(var arg in node["signature"]!["args"]!.AsArray())
            {
                string port=arg!["name"]!.GetValue<string>(),type=arg["type"]!.GetValue<string>();
                var binding=node["arguments"]![port]!;
                string initial=binding.ToJsonString();
                var target=new RevisionTarget(observed.Implementation,"$property-binding:"+id+":"+port);
                var route=new Route(target,id,port,initial,[],true);
                string[] choices=signature.Args.Where(p=>!p.IsOut&&p.Type==type&&p.Mode is null)
                    .Select(p=>new JsonObject{["input"]=p.Name}.ToJsonString()).Append(initial).Distinct(StringComparer.Ordinal)
                    .Where(value=>value==initial||Candidate(route,value) is not null).ToArray();
                if(propertyInputCache.TryGetValue(target,out var cached))
                    result.Add(target,cached);
                else if(choices.Length>1)
                {
                    route=route with{Choices=choices};propertyInputCache.Add(target,route);result.Add(target,route);
                }
            }
        }
        return result;
    }
    // Native lifecycle has no authored file to synthesize. Every offered
    // cell is a native property definition with exact admitted owner/field
    // and typed feature-input bindings. One fixed identity per original
    // edge; a removed cell's latest confirmed node and edge pair is retained.
    void CreatePropertyLifecycle()
    {
        var signature=new Parser(observed.FeatureSource,"<property-feature>").ParseElement().Signature!;
        var inputs=signature.Args.Where(p=>!p.IsOut&&p.Mode is null).ToArray();
        var receivers=inputs.Where(p=>p.Type=="object").ToArray();
        if(inputs.Length>16||receivers.Length>4)return;
        var template=new List<JsonObject>();
        var profile=current["profile"]!.GetValue<string>();
        foreach(var (owner,contract) in observed.NativePropertyContracts!)
        foreach(var field in contract!["fields"]!.AsArray().OfType<JsonObject>())
        {
            if(!ObservedBlueprint.SupportedPropertyField(field))continue;
            string type=field["clrType"]!.GetValue<string>();
            foreach(string kind in new[]{"property","property-set","property-ref"})
            {
                string accessor=kind=="property"?FeatureBlueprint.PropertyReader:kind=="property-set"?FeatureBlueprint.PropertySetter:FeatureBlueprint.PropertyRefAccessor;
                if(!observed.NativePropertyImports!.ContainsKey(accessor)||
                    kind=="property-set"&&!FeatureBlueprint.SupportsPropertySets(profile)||
                    kind=="property-ref"&&(profile!=FeatureBlueprint.PropertyRefProfile||!FeatureBlueprint.SafeFieldRef(field)))continue;
                bool write=kind=="property-set";
                var values=write?inputs.Where(p=>p.Type==type).Select(p=>p.Name).ToArray():new[]{""};
                foreach(var receiver in receivers)
                foreach(string value in values)
                {
                    var args=new List<Parameter>{new("object","target")};
                    if(write)args.Add(new(type,"value"));
                    var bindings=new JsonObject{["target"]=new JsonObject{["input"]=receiver.Name}};
                    if(write)bindings["value"]=new JsonObject{["input"]=value};
                    template.Add(new JsonObject{["kind"]=kind,["control"]="next",["intent"]=kind+" "+field["name"]!.ToString(),
                        ["propertyOwner"]=owner,["field"]=field["name"]!.DeepClone(),["fieldContractHash"]=field["hash"]!.DeepClone(),
                        ["signature"]=JsonSerializer.SerializeToNode(new FunctionSignature(args,write?"void":type),JsonData.Options),
                        ["arguments"]=bindings});
                    if(template.Count>32)return; // bounded, no guessed truncation
                }
            }
        }
        var edges=current["edges"]!.AsArray().OfType<JsonObject>().Where(e=>e["port"]?.ToString()=="next").ToArray();
        if(template.Count*edges.Length>256)return;
        foreach(var node in current["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())))
        {
            string id=node["id"]!.GetValue<string>();
            var target=new RevisionTarget(observed.Implementation,"$property-presence:"+id);
            var route=new Route(target,id,"",Included,[Included,Unconnected],PropertyLife:"presence",PropertyNode:id);
            if(PropertyCandidate(route,Unconnected) is not null)propertyLife.Add(target,route);
        }
        foreach(var edge in edges)
        {
            string from=edge["from"]!.GetValue<string>(),to=edge["to"]!.GetValue<string>(),id=PropertyId(from,to);
            if(current["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==id))continue;
            var target=new RevisionTarget(observed.Implementation,"$property-insert:"+from+":"+to);
            var route=new Route(target,from,"next",Unconnected,[],PropertyLife:"insert",PropertyNode:id,To:to);
            string[] choices=template.Select(item=>{var clone=item.DeepClone().AsObject();clone["id"]=id;return clone.ToJsonString();})
                .Where(value=>PropertyCandidate(route,value) is not null).Prepend(Unconnected).ToArray();
            if(choices.Length>1)propertyLife.Add(target,route with{Choices=choices});
        }
        if(propertyLife.Count+propertyInputCache.Count>64)propertyLife.Clear();
    }
    void RefreshPropertyRoutes()
    {
        var next=CreatePropertyInputs();
        foreach(var pair in propertyLife)next.Add(pair.Key,pair.Value);
        InstallRoutes(next);
    }
    static bool Refers(JsonNode? value,string id)=>value switch
    {
        JsonObject obj=>obj["node"]?.ToString()==id||obj["branchOwner"]?.ToString()==id||obj.Any(pair=>Refers(pair.Value,id)),
        JsonArray array=>array.Any(item=>Refers(item,id)),_=>false
    };
    RemovedProperty? Removal(JsonObject graph,Route route,string selection)
    {
        string id=route.PropertyNode!;
        var nodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
        var node=nodes.OfType<JsonObject>().SingleOrDefault(item=>item["id"]?.ToString()==id);
        if(node is null||!FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())||node["control"]?.ToString()!="next"||
            node["branchOwner"] is not null||graph["entry"]?.ToString()==id||
            nodes.Where(item=>item!=node).Any(item=>Refers(item,id))||
            graph.Where(pair=>pair.Key is not ("nodes" or "edges")).Any(pair=>Refers(pair.Value,id)))return null;
        var incoming=edges.OfType<JsonObject>().Where(item=>item["to"]?.ToString()==id).ToArray();
        var outgoing=edges.OfType<JsonObject>().Where(item=>item["from"]?.ToString()==id).ToArray();
        if(incoming.Length!=1||outgoing.Length!=1||incoming[0]["port"]?.ToString()!="next"||outgoing[0]["port"]?.ToString()!="next")return null;
        return new(node.DeepClone().AsObject(),incoming[0].DeepClone().AsObject(),outgoing[0].DeepClone().AsObject(),
            nodes.IndexOf(node),edges.IndexOf(incoming[0]),edges.IndexOf(outgoing[0]),selection);
    }
    static JsonObject? ExactEdge(JsonArray edges,string from,string to,string port)=>edges.OfType<JsonObject>().SingleOrDefault(
        item=>item["from"]?.ToString()==from&&item["to"]?.ToString()==to&&item["port"]?.ToString()==port);
    JsonObject? PropertyCandidate(Route route,string selection)
    {
        try
        {
            var graph=current.DeepClone().AsObject();var nodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
            string id=route.PropertyNode!;
            bool present=nodes.OfType<JsonObject>().Any(item=>item["id"]?.ToString()==id);
            if(selection==Unconnected)
            {
                if(!present||Removal(graph,route,Destination(route)) is not { } removed)return null;
                var incoming=ExactEdge(edges,removed.Incoming["from"]!.GetValue<string>(),id,"next")!;
                var outgoing=ExactEdge(edges,id,removed.Outgoing["to"]!.GetValue<string>(),"next")!;
                edges.Remove(outgoing);incoming["to"]=removed.Outgoing["to"]!.DeepClone();nodes.RemoveAt(removed.NodeIndex);
            }
            else
            {
                if(present||nodes.Count>=16||edges.Count>=32)return null;
                if(propertyArchives.TryGetValue(route.Target,out var saved))
                {
                    if(selection!=saved.Selection)return null;
                    string from=saved.Incoming["from"]!.GetValue<string>(),to=saved.Outgoing["to"]!.GetValue<string>();
                    var bypass=ExactEdge(edges,from,to,"next");if(bypass is null)return null;
                    bypass["to"]=id;
                    edges.Insert(Math.Min(saved.OutgoingIndex,edges.Count),saved.Outgoing.DeepClone());
                    nodes.Insert(Math.Min(saved.NodeIndex,nodes.Count),saved.Node.DeepClone());
                }
                else
                {
                    if(route.PropertyLife!="insert")return null;
                    var edge=ExactEdge(edges,route.From,route.To!,"next");if(edge is null)return null;
                    var node=JsonNode.Parse(selection)!.AsObject();if(node["id"]?.ToString()!=id)return null;
                    edge["to"]=id;edges.Insert(edges.IndexOf(edge)+1,new JsonObject{["from"]=id,["to"]=route.To,["port"]="next"});
                    nodes.Add(node);
                }
            }
            if(propertyLife.Count+nodes.OfType<JsonObject>().Count(node=>FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString()))*2>64)return null;
            _=observed.Lower(graph);return graph;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException){return null;}
    }
    // The durable journal determines the selected insertion record. The
    // exact prior node is retained across subsequent deletion and replay.
    readonly Dictionary<RevisionTarget,string> propertySelections=new();
    string PropertySelection(Route route)=>propertySelections.GetValueOrDefault(route.Target,route.Initial);
    public bool PropertyLifecycle(RevisionTarget target)=>propertyLife.ContainsKey(target);
    static JsonObject[] Members(JsonObject contract)=>contract["members"]!.AsArray().OfType<JsonObject>().ToArray();
    JsonObject Node(string id)=>current["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==id);
    JsonObject Contract(string id)=>Node(id)["executionEnum"]!.AsObject();
    Dictionary<RevisionTarget,Route>? CreateRoutes(JsonObject graph,Dictionary<string,byte[]> sources)
    {
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
        var edges=graph["edges"]!.AsArray().OfType<JsonObject>().ToArray();
        string[] destinations=nodes.Select(node=>node["id"]!.GetValue<string>())
            .Concat(graph["exits"]!.AsObject().Select(exit=>"exit:"+exit.Key))
            .Concat(nodes.Where(node=>node["control"]?.ToString()=="switch"||node["async"]?.GetValue<bool>()==true)
                .Select(node=>"return:"+node["id"]!.GetValue<string>()))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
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
        var result=new Dictionary<RevisionTarget,Route>();
        foreach(var (from,port) in ports.OrderBy(pair=>pair.From,StringComparer.Ordinal).ThenBy(pair=>pair.Port,StringComparer.Ordinal))
        {
            if(!(port is "next" or "completion" or "default"||port.StartsWith("case:",StringComparison.Ordinal)))continue;
            var target=new RevisionTarget(observed.Implementation,"$route:"+from+":"+port);
            var edge=edges.SingleOrDefault(item=>item["from"]?.ToString()==from&&item["port"]?.ToString()==port);
            if(edge is null&&port=="next")continue;
            string to=edge?["to"]?.GetValue<string>()??Unconnected;
            var route=new Route(target,from,port,to,[]);
            var options=port=="next"?destinations:destinations.Append(Unconnected);
            string[] choices=options.Where(value=>value==to||Candidate(route,value,graph,sources) is not null).Append(to).Distinct(StringComparer.Ordinal).ToArray();
            if(choices.Length>1)result.Add(target,route with {Choices=choices});
        }
        return result;
    }
    void InstallRoutes(Dictionary<RevisionTarget,Route> next)
    {
        routes.Clear();
        foreach(var (key,route) in next){routes.Add(key,route);allRoutes.Add(key);}
    }
    JsonObject? Candidate(Route route,string destination,JsonObject? basis=null,Dictionary<string,byte[]>? sources=null)
    {
        try
        {
            var graph=(basis??current).DeepClone().AsObject();
            if(route.PropertyLife is not null)return PropertyCandidate(route,destination);
            if(route.PropertyInput)
            {
                var node=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(item=>item["id"]?.ToString()==route.From);
                node["arguments"]![route.Port]=JsonNode.Parse(destination);
                _=(observed with {Sources=sources??currentSources}).Lower(graph);
                return graph;
            }
            var edges=graph["edges"]!.AsArray();
            var edge=edges.OfType<JsonObject>().SingleOrDefault(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port);
            if(destination==Unconnected)
            {
                if(route.Port=="next")return null;
                if(edge is not null)edges.Remove(edge);
            }
            else if(edge is null)
            {
                var added=new JsonObject{["from"]=route.From,["port"]=route.Port,["to"]=destination};
                int order=originalEdgeOrder.GetValueOrDefault((route.From,route.Port),int.MaxValue);
                var successor=edges.OfType<JsonObject>().FirstOrDefault(item=>originalEdgeOrder.GetValueOrDefault(
                    (item["from"]!.GetValue<string>(),item["port"]!.GetValue<string>()),int.MaxValue)>order);
                if(successor is null)edges.Add(added);else edges.Insert(edges.IndexOf(successor),added);
            }
            else edge["to"]=destination;
            _=(observed with {Sources=sources??currentSources}).Lower(graph);
            return graph;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
    }
    public IEnumerable<Route> Routes=>routes.Values;
    public IEnumerable<EnumEdit> Enums=>enums.Values;
    public bool HasEnumEdits=>previousEnums.Count!=0;
    public Route? Find(RevisionTarget target)=>routes.GetValueOrDefault(target);
    public EnumEdit? FindEnum(RevisionTarget target)=>enums.GetValueOrDefault(target);
    public EnumEdit? EnumForSource(RevisionTarget target)=>enums.Values.SingleOrDefault(edit=>edit.Source==target);
    public RevisionTarget[] Related(RevisionTarget target)=>Find(target) is { } route?
        // Property inputs change one typed binding, never topology or
        // contract. The native lowerer revalidates the current entire
        // graph before each separate commit; disjoint bindings can merge.
        route.PropertyLife is not null?routes.Keys.Where(key=>key!=target).ToArray():
        route.PropertyInput?propertyLife.Values.Where(life=>life.PropertyNode==route.From).Select(life=>life.Target).ToArray():
        routes.Keys.Concat(enums.Keys).Where(key=>key!=target).ToArray():
        FindEnum(target) is { } edit?[edit.Source,..routes.Keys,..enums.Keys.Where(key=>key!=target)]:
        EnumForSource(target) is { } owner?[owner.Target]:[];
    public JsonObject View()=>current.DeepClone().AsObject();
    public long Revision(RevisionJournal journal)=>allRoutes.Concat(enums.Keys).Where(journal.Contains).Sum(key=>journal.Get(key).Version);
    public string? Previous(RevisionTarget target)=>previous.GetValueOrDefault(target);
    public RevisionValue Value(Route route,RevisionJournal journal)=>journal.Contains(route.Target)?journal.Get(route.Target):new(0,JsonSerializer.SerializeToElement(route.Initial));
    string Destination(Route route)=>route.PropertyLife is not null?PropertySelection(route):route.PropertyInput?Node(route.From)["arguments"]![route.Port]!.ToJsonString():current["edges"]!.AsArray().OfType<JsonObject>().SingleOrDefault(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port)?["to"]?.GetValue<string>()??Unconnected;
    string Hash(string node)=>ObservedBlueprint.ParseObject(currentSources[node])["definitionHash"]!.GetValue<string>();
    static string SourceHash(string source)=>JsonData.HashBytes(Encoding.UTF8.GetBytes(source)).ToLowerInvariant();
    JsonElement Payload(EnumEdit edit,JsonObject contract,string body,string currentBody)=>JsonSerializer.SerializeToElement(new JsonObject
    {
        ["primary"]=contract["primary"]!.DeepClone(),["members"]=contract["members"]!.DeepClone(),
        ["source"]=body,["definitionHash"]=Hash(edit.Node),["sourceHash"]=SourceHash(currentBody)
    }.ToJsonString());
    public RevisionValue EnumValue(EnumEdit edit,RevisionJournal journal)
    {
        string body=journal.Get(edit.Source).Value.GetString()!;
        return new(journal.Contains(edit.Target)?journal.Get(edit.Target).Version:0,Payload(edit,Contract(edit.Node),body,body));
    }
    public JsonElement? EnumPrevious(EnumEdit edit,RevisionJournal journal)
    {
        if(!previousEnums.TryGetValue(edit.Target,out var prior)||journal.Get(edit.Source).Version!=prior.Version)return null;
        return Payload(edit,prior.Contract,prior.Body,journal.Get(edit.Source).Value.GetString()!);
    }
    static JsonObject? ReadEnum(JsonElement value)
    {
        try
        {
            if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=100000} text)return null;
            using var doc=JsonDocument.Parse(text);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.EnumerateObject().Select(row=>row.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[]{"definitionHash","members","primary","source","sourceHash"}))return null;
            var data=JsonNode.Parse(text)!.AsObject();
            if(data["source"] is not JsonValue body||!body.TryGetValue<string>(out var source)||!AuthoredSourceTarget.Valid(source))return null;
            return data;
        }
        catch(Exception error) when(error is JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    static bool KeysEqual(JsonObject left,JsonObject right)=>JsonNode.DeepEquals(left,right);
    EnumPlan? PrepareEnum(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(ReadEnum(value) is not { } data||source.Value.ValueKind!=JsonValueKind.String||source.Value.GetString() is not { } currentBody||
                data["definitionHash"]?.ToString()!=Hash(edit.Node)||data["sourceHash"]?.ToString()!=SourceHash(currentBody))return null;
            var prior=Contract(edit.Node);
            var native=BlueprintEnumContract.Validate(new JsonObject
            {
                ["schema"]=1,["kind"]="execution-enum-proposal",["sourceId"]=edit.Source.ObjectId+"/"+edit.Source.FieldId,
                ["definitionHash"]=Hash(edit.Node),["sourceHash"]=SourceHash(currentBody),
                ["primary"]=data["primary"]?.DeepClone(),["members"]=data["members"]?.DeepClone()
            });
            var next=new JsonObject{["primary"]=native["primary"]!.DeepClone(),["members"]=native["members"]!.DeepClone()};
            if(next["primary"]?.ToString()!=prior["primary"]?.ToString())return null;
            var a=Members(prior);var b=Members(next);
            var old=a.ToDictionary(row=>row["id"]!.GetValue<string>(),StringComparer.Ordinal);
            var updated=b.ToDictionary(row=>row["id"]!.GetValue<string>(),StringComparer.Ordinal);
            var added=updated.Keys.Except(old.Keys,StringComparer.Ordinal).ToArray();
            var removed=old.Keys.Except(updated.Keys,StringComparer.Ordinal).ToArray();
            if(added.Length+removed.Length!=1||
                a.Where(row=>updated.ContainsKey(row["id"]!.GetValue<string>())).Select(row=>row["id"]!.GetValue<string>()).SequenceEqual(
                b.Where(row=>old.ContainsKey(row["id"]!.GetValue<string>())).Select(row=>row["id"]!.GetValue<string>()))==false||
                old.Keys.Intersect(updated.Keys,StringComparer.Ordinal).Any(id=>!KeysEqual(old[id],updated[id])))return null;
            if(removed.Any(id=>current["edges"]!.AsArray().Any(edge=>edge?["from"]?.ToString()==edit.Node&&edge?["port"]?.ToString()=="case:"+id)))return null;
            if(added.Any(id=>knownMembers[edit.Node].TryGetValue(id,out var known)&&!KeysEqual(known,updated[id])))return null;
            // Bound native route proof budget, including optional ports.
            if(current["edges"]!.AsArray().Count+current["nodes"]!.AsArray().OfType<JsonObject>().Sum(node=>
                (node["id"]?.ToString()==edit.Node?b.Length:(node["executionEnum"]?["members"]?.AsArray().Count??0))+2)>64)return null;
            var graph=current.DeepClone().AsObject();
            graph["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==edit.Node)["executionEnum"]=next;
            var implementation=new Parser(observed.ImplementationWithCalls(graph),"<enum-reapply>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
                ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]="common"
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var hashes=definitions["nodes"]!.AsArray().ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["definitionHash"]!.GetValue<string>(),StringComparer.Ordinal);
            if(!hashes.TryGetValue(edit.Node,out var hash)||currentSources.Keys.Where(id=>id!=edit.Node).Any(id=>!hashes.TryGetValue(id,out var unchanged)||unchanged!=Hash(id)))return null;
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[edit.Node]);record["definitionHash"]=hash;record["source"]=data["source"]!.GetValue<string>();
            sources[edit.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            _=(observed with {Sources=sources}).Lower(graph);
            if(CreateRoutes(graph,sources) is not { } nextRoutes)return null;
            return new(graph,sources,prior.DeepClone().AsObject(),currentBody,source.Version+1,edit,nextRoutes);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException){return null;}
    }
    public IEnumerable<object> ConfirmedEnums()=>enums.Values.Where(edit=>previousEnums.ContainsKey(edit.Target))
        .Select(edit=>new {target=edit.Target,definitionHash=Hash(edit.Node),contract=Contract(edit.Node).DeepClone()});
    public RecordRebind[] Rebindings(RevisionJournal journal)=>enums.Values.Select(edit=>
        new RecordRebind(edit.Node,ObservedBlueprint.ParseObject(observed.Sources[edit.Node])["definitionHash"]!.GetValue<string>(),Hash(edit.Node),journal.Get(edit.Source).Value.GetString()!))
        .Where(row=>row.Hash!=row.OriginalHash).ToArray();
    public bool Valid(RevisionTarget target,JsonElement value)=>FindEnum(target) is not null?ReadEnum(value) is not null:
        Find(target) is { } route&&value.ValueKind==JsonValueKind.String&&route.Choices.Contains(value.GetString(),StringComparer.Ordinal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)
    {
        if(FindEnum(target) is { } edit)
        {
            var source=journal.Get(edit.Source);
            if(PrepareEnum(edit,value,source) is not { } plan)return null;
            return [new(target,journal.Contains(target)?journal.Get(target).Version:0,value),
                new(edit.Source,source.Version,JsonSerializer.SerializeToElement(ReadEnum(value)!["source"]!.GetValue<string>()))];
        }
        return Valid(target,value)&&Find(target) is { } route&&Destination(route)!=value.GetString()&&Candidate(route,value.GetString()!) is not null?
            [new(target,Value(route,journal).Version,value)]:null;
    }
    public bool AllowsEnumTouch(RevisionCommit commit,RevisionTarget target)=>commit.Changes.Length==2&&FindEnum(commit.Changes[0].Target) is { } edit&&
        target==edit.Source&&commit.Changes[1].Target==target;
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        prepared=null;preparedEnum=null;
        if(commit.Changes.Any(change=>FindEnum(change.Target) is not null))
        {
            if(commit.Changes is not [var change,var body]||FindEnum(change.Target) is not { } edit||body.Target!=edit.Source||
                !state.TryGetValue(edit.Source,out var source)||body.BaseVersion!=source.Version||ReadEnum(change.Value) is not { } data||
                body.Value.ValueKind!=JsonValueKind.String||body.Value.GetString()!=data["source"]!.GetValue<string>()||
                PrepareEnum(edit,change.Value,source) is not { } plan)return false;
            preparedEnum=(commit.Id,plan);return true;
        }
        if(!commit.Changes.Any(change=>Find(change.Target) is not null))return true;
        if(commit.Changes is not [var routeChange]||!Valid(routeChange.Target,routeChange.Value)||Find(routeChange.Target) is not { } route||
            Destination(route)==routeChange.Value.GetString()||Candidate(route,routeChange.Value.GetString()!)is not { } graph)return false;
        prepared=(commit.Id,routeChange.Target,Destination(route),graph);return true;
    }
    public void ObserveApplied(RevisionCommit commit)
    {
        if(preparedEnum is { } e&&e.Commit==commit.Id)
        {
            var plan=e.Plan;current=plan.Graph;currentSources=plan.Sources;
            previousEnums[plan.Edit.Target]=(plan.Prior,plan.Body,plan.SourceVersion);
            foreach(var member in Members(Contract(plan.Edit.Node)))knownMembers[plan.Edit.Node].TryAdd(member["id"]!.GetValue<string>(),member.DeepClone().AsObject());
            InstallRoutes(plan.Routes);
            preparedEnum=null;return;
        }
        if(prepared is not { } routePlan||routePlan.Commit!=commit.Id)return;
        previous[routePlan.Target]=routePlan.Before;
        if(propertyLife.TryGetValue(routePlan.Target,out var life))
        {
            string selected=commit.Changes.Single().Value.GetString()!;
            if(selected==Unconnected)
            {
                propertyArchives[life.Target]=Removal(current,life,routePlan.Before)??throw new InvalidDataException("Confirmed property removal proof lost");
            }
            propertySelections[life.Target]=selected;
            if(life.PropertyLife=="insert"&&selected!=Unconnected)
                propertyLife[life.Target]=life with{Choices=[Unconnected,selected]};
            current=routePlan.Graph;RefreshPropertyRoutes();
        }
        else current=routePlan.Graph;
        prepared=null;
    }
}
