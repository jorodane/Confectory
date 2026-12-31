using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native existing root flow editing; implementation definitions are
// re-bound only by an explicit grouped enum + authored body receipt.
internal sealed partial class BlueprintRouteEditor
{
    public const string Type="route",Unconnected="$unconnected",EnumType="execution-enum-edit",CodeType="node-contract-edit",AsyncType="async-node-edit",WrapperType="captured-wrapper-edit",RootAsyncType="root-async-edit",PublicRootType="root-branches-edit";
    public sealed record Route(RevisionTarget Target,string From,string Port,string Initial,string[] Choices,bool PropertyInput=false,string? PropertyLife=null,string? PropertyNode=null,string? To=null,string Scope="",bool PropertyConsumer=false);
    public sealed record EnumEdit(RevisionTarget Target,string Node,RevisionTarget Source,bool Code=false,bool Async=false,bool Wrapper=false,bool RootAsync=false,bool RootPublic=false);
    public sealed record RecordRebind(string Node,string OriginalHash,string Hash,string Source);
    sealed record EnumPlan(JsonObject Graph,Dictionary<string,byte[]> Sources,JsonObject Prior,string Body,long SourceVersion,EnumEdit Edit,Dictionary<RevisionTarget,Route> Routes,string? FeatureSource=null);
    readonly ObservedBlueprint observed;
    readonly BlueprintBranchTransfer transfer;
    (Guid Id,string Value,BlueprintBranchTransfer.Projection Projection)? preparedTransfer;
    RevisionTarget TransferTarget=>new(observed.ScopeId,BlueprintBranchTransfer.Field);
    public bool IsTransfer(RevisionTarget target)=>target==TransferTarget;
    public bool TransferActive=>transfer.Active;
    readonly bool HasHelperRegion;
    public CapturedRootAsync? RootAsync{get;}
    public bool TracksTransfer=>!HasHelperRegion&&!observed.IsPropertyGraph&&current["profile"]?.ToString()==FeatureBlueprint.SwitchProfile;
    public bool Available(RevisionTarget target)=>IsInner(target)?InnerAvailable(target):
        (RootAsync is null||target!=RootAsync.Target||RootAsync.Enabled)&&InnerSourceAvailable(target)&&!InnerBlocksContract(target)&&(!transfer.Active||IsTransfer(target)||Find(target) is null&&FindEnum(target) is null);
    Route? TransferRoute()=>publicReturns.Count==0&&!HasInnerEdits&&!HasCodeEdits&&!HasHelperRegion&&!observed.IsPropertyGraph&&transfer.Admitted(current)?new(TransferTarget,"","","$unconnected",transfer.Choices(current)):null;
    Dictionary<string,byte[]> currentSources;
    JsonObject current;
    readonly Dictionary<RevisionTarget,Route> routes=new();
    readonly HashSet<RevisionTarget> allRoutes=new();
    readonly Dictionary<RevisionTarget,Route> propertyLife=new(),propertyInputCache=new();
    sealed record RemovedProperty(JsonObject Node,JsonObject Incoming,JsonObject Outgoing,int NodeIndex,int IncomingIndex,int OutgoingIndex,string Selection);
    readonly Dictionary<RevisionTarget,RemovedProperty> propertyArchives=new();
    const string Included="$included";
    static string Qualified(string scope,string id)=>scope.Length==0?id:scope+"/"+id;
    static string LocalId(string key)=>key[(key.LastIndexOf('/')+1)..];
    static string PropertyId(string scope,string from,string port,string to)=>"p_"+JsonData.HashBytes(Encoding.UTF8.GetBytes(
        scope.Length==0&&port=="next"?from+"\n"+to:scope+"\n"+from+"\n"+port+"\n"+to)).ToLowerInvariant()[..16];
    static bool PropertyPort(string? port)=>port is "next" or "true" or "false" or "default"||port?.StartsWith("case:",StringComparison.Ordinal)==true;
    readonly HashSet<string> originalPropertyNodes=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,EnumEdit> enums=new();
    readonly Dictionary<string,Dictionary<string,JsonObject>> knownMembers=new(StringComparer.Ordinal);
    readonly Dictionary<(string From,string Port),int> originalEdgeOrder;
    readonly Dictionary<RevisionTarget,string> previous=new();
    readonly Dictionary<RevisionTarget,(JsonObject Contract,string Body,long Version)> previousEnums=new();
    (Guid Commit,RevisionTarget Target,string Before,JsonObject Graph)? prepared;
    (Guid Commit,EnumPlan Plan)? preparedEnum;
    BlueprintRouteEditor(ObservedBlueprint observed,JsonObject graph,string? graphPath=null,Func<string,bool>? reserved=null,CapturedRootAsync? rootAsync=null)
    {
        this.observed=observed;RootAsync=rootAsync;HasHelperRegion=observed.Sources.Values.Any(bytes=>ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"));transfer=new(observed);current=graph;currentSources=new(observed.Sources,StringComparer.Ordinal);
        if(observed.IsPropertyGraph)originalPropertyNodes.UnionWith(BlueprintTree.Nodes(graph)
            .Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())).Select(entry=>entry.Key));
        originalEdgeOrder=graph["edges"]!.AsArray().Select((edge,index)=>(Key:(edge!["from"]!.GetValue<string>(),edge["port"]!.GetValue<string>()),Index:index))
            .ToDictionary(row=>row.Key,row=>row.Index);
        if(rootAsync is not null)
        {
            enums.Add(rootAsync.Target,new(rootAsync.Target,rootAsync.Node,rootAsync.Body,RootAsync:!rootAsync.PublicBranches,RootPublic:rootAsync.PublicBranches));
            if(rootAsync.PublicBranches)foreach(var member in BlueprintExecutionBranches.Read(new Parser(rootAsync.Before,"<root-public>").ParseElement()).OfType<JsonObject>())
                publicMembers.Add(member["id"]!.GetValue<string>(),member.DeepClone().AsObject());
            return;
        }
        // Direct synchronous native code enums only; private/public
        // wrapper/async contracts remain separate scopes.
        if(graph["profile"]?.ToString()==FeatureBlueprint.SwitchProfile)
            foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>node["kind"]?.ToString()=="code"&&
                node["control"]?.ToString()=="switch"&&node["executionEnum"] is JsonObject&&node["implementationContext"] is null&&
                node["signature"]?["return"]?.ToString()=="void"))
            {
                string id=node["id"]!.GetValue<string>();
                if(!currentSources.ContainsKey(id))continue;
                var target=new RevisionTarget(observed.ScopeId,"$execution-enum:"+id);
                enums.Add(target,new(target,id,new(observed.ScopeId,"node:"+id)));
                knownMembers[id]=Members(Contract(id)).ToDictionary(row=>row["id"]!.GetValue<string>(),row=>row.DeepClone().AsObject(),StringComparer.Ordinal);
            }
        if(graph["profile"]?.ToString()==FeatureBlueprint.SwitchProfile)
            foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(CodeEligible))
            {
                string id=node["id"]!.GetValue<string>();
                if(!currentSources.TryGetValue(id,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))continue;
                var target=new RevisionTarget(observed.ScopeId,"$node-contract:"+id);
                enums.Add(target,new(target,id,new(observed.ScopeId,"node:"+id),Code:true));
            }
        if(graph["profile"]?.ToString()==BlueprintAsync.Profile)
            foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(SyncLeafEligible))
            {
                string id=node["id"]!.GetValue<string>();
                if(!currentSources.TryGetValue(id,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))continue;
                var target=new RevisionTarget(observed.ScopeId,"$async-node:"+id);
                enums.Add(target,new(target,id,new(observed.ScopeId,"node:"+id),Async:true));
            }
        AdmitCapturedWrappers(graph);
        AdmitPublicReturns(graph);
        AdmitInner(graph,graphPath,reserved);
    }
    public static BlueprintRouteEditor? Admit(ObservedBlueprint observed,JsonObject? confirmedGraph=null,string? graphPath=null,Func<string,bool>? reserved=null,CapturedRootAsync? rootAsync=null)
    {
        if(observed.Cell.Length!=0)return null;
        var graph=confirmedGraph?.DeepClone().AsObject()??ObservedBlueprint.ParseObject(observed.GraphBytes);
        bool wrapperScope=observed.ImportedCalls&&!observed.ScopedNativeProof&&!observed.ScopedProviderProof&&graph["profile"]?.ToString()==FeatureBlueprint.MethodsProfile;
        if(!wrapperScope&&!observed.IsPropertyGraph&&graph["profile"]?.ToString() is not (FeatureBlueprint.SwitchProfile or BlueprintAsync.Profile))return null;
        if(graph["nodes"]!.AsArray().Count>16||graph["edges"]!.AsArray().Count>32)return null;
        if(observed.IsPropertyGraph&&(BlueprintTree.Nodes(graph).Count()>32||PropertyPortBudget(graph)>64))return null;
        var result=new BlueprintRouteEditor(observed,graph,graphPath,reserved,rootAsync);
        if((observed.IsPropertyGraph?result.CreatePropertyInputs():wrapperScope||rootAsync is not null?new Dictionary<RevisionTarget,Route>():result.CreateRoutes(graph,result.currentSources)) is not { } routes)return null;
        if(observed.IsPropertyGraph)
        {
            result.CreatePropertyLifecycle();
            result.RefreshPropertyRoutes();
        }
        else result.InstallRoutes(routes);
        return result.routes.Count==0&&result.enums.Count==0&&result.innerSlots.Count==0&&result.publicReturns.Count==0&&result.TransferRoute() is null?null:result;
    }

    // Rebind a confirmed native property descriptor without resetting the
    // route journal. Retained insertion selections and removal archives are
    // immutable receipts; a schema edit must not silently reinterpret them.
    // New choices may use the new contract, but already selected/archived
    // records must retain their exact field identity/hash.
    public BlueprintRouteEditor? RebindPropertyContracts(ObservedBlueprint next,JsonObject graph)
    {
        if(!observed.IsPropertyGraph||!next.IsPropertyGraph||transfer.Active||enums.Count!=0||
            BlueprintTree.Nodes(graph).Count()>32||PropertyPortBudget(graph)>64)return null;
        bool Matches(JsonObject node)
        {
            if(!FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString()))return false;
            string? owner=node["propertyOwner"]?.ToString(),field=node["field"]?.ToString();
            return owner is not null&&field is not null&&next.NativePropertyContracts?[owner]?["fields"] is JsonArray fields&&
                fields.Any(row=>row?["name"]?.ToString()==field&&row?["hash"]?.ToString()==node["fieldContractHash"]?.ToString());
        }
        bool ExactSelection(string value)=>!value.StartsWith('{')||JsonNode.Parse(value) is JsonObject node&&Matches(node);
        if(propertyArchives.Values.Any(archive=>!Matches(archive.Node)||!ExactSelection(archive.Selection))||
            propertySelections.Values.Any(value=>!ExactSelection(value))||
            previous.Where(row=>propertyLife.ContainsKey(row.Key)).Any(row=>!ExactSelection(row.Value)))return null;
        var rebound=new BlueprintRouteEditor(next,graph.DeepClone().AsObject());
        rebound.originalPropertyNodes.Clear();rebound.originalPropertyNodes.UnionWith(originalPropertyNodes);
        rebound.allRoutes.UnionWith(allRoutes);
        foreach(var (key,route) in propertyInputCache)rebound.propertyInputCache.Add(key,route);
        foreach(var (key,value) in previous)rebound.previous.Add(key,value);
        foreach(var (key,value) in propertySelections)rebound.propertySelections.Add(key,value);
        foreach(var (key,value) in propertyArchives)rebound.propertyArchives.Add(key,value);
        // Build choices from the *current* verified topology. Do not create
        // new insertion identities on edges that did not exist before the
        // migration. Temporarily unavailable original edges retain only
        // still-valid choices for a later exact restoration.
        var choices=new BlueprintRouteEditor(next,graph.DeepClone().AsObject());
        choices.CreatePropertyLifecycle();
        foreach(var (key,route) in propertyLife)
        {
            if(propertySelections.ContainsKey(key)||propertyArchives.ContainsKey(key)||route.PropertyLife=="presence")
                rebound.propertyLife.Add(key,route);
            else
            {
                var currentChoices=choices.propertyLife.GetValueOrDefault(key)?.Choices??[];
                var allowed=route.Choices.Where(ExactSelection).Concat(currentChoices).Distinct(StringComparer.Ordinal).ToArray();
                rebound.propertyLife.Add(key,route with{Choices=allowed});
            }
        }
        if(rebound.propertyLife.Count+PropertyPortBudget(graph)>64)return null;
        rebound.RefreshPropertyRoutes();
        return rebound;
    }
    public bool RetainsPropertyField(string schema,string field)
    {
        bool Matches(JsonObject node)=>node["field"]?.ToString()==field&&
            node["propertyOwner"]?.ToString() is { } owner&&
            observed.NativePropertyContracts?[owner]?["fields"] is JsonArray rows&&
            rows.Any(row=>row?["name"]?.ToString()==field&&row?["origin"]?.ToString()==schema);
        bool SelectionMatches(string value)=>value.StartsWith('{')&&JsonNode.Parse(value) is JsonObject node&&Matches(node);
        return propertyArchives.Values.Any(archive=>Matches(archive.Node)||SelectionMatches(archive.Selection))||
            propertySelections.Values.Any(SelectionMatches)||previous.Where(row=>propertyLife.ContainsKey(row.Key)).Any(row=>SelectionMatches(row.Value));
    }
    public IEnumerable<RevisionTarget> PropertyRevisionTargets()=>allRoutes.Concat(propertyLife.Keys).Distinct();
    static int PropertyPortBudget(JsonObject graph)=>BlueprintTree.Nodes(graph)
        .Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())||entry.Node["kind"]?.ToString() is "code" or "call" or "graph")
        .Sum(entry=>entry.Node["signature"]?["args"]?.AsArray().Count??0);
    // Scope identities come from the original tree, not positions in JSON.
    IEnumerable<(string Path,JsonObject Graph,FunctionSignature Signature)> PropertyScopes(JsonObject root)
    {
        yield return ("",root,new Parser(observed.FeatureSource,"<property-feature>").ParseElement().Signature!);
        foreach(var entry in BlueprintTree.Nodes(root).Where(entry=>entry.Node["kind"]?.ToString()=="graph"))
            if(entry.Node["graph"] is JsonObject graph&&ObservedBlueprint.PropertyProfile(graph["profile"]?.ToString()))
                yield return (entry.Key,graph,entry.Node["signature"]!.Deserialize<FunctionSignature>(JsonData.Options)
                    ??throw new InvalidDataException("Native private signature required"));
    }
    // Property and consuming argument bindings are independent stable
    // targets. Only exact compatible inputs/outputs in the same scope are
    // offered, and native pure lowering proves dominance, reference mode,
    // return type and the existing authored node definition.
    Dictionary<RevisionTarget,Route> CreatePropertyInputs()
    {
        var result=new Dictionary<RevisionTarget,Route>();
        foreach(var (path,graph,signature) in PropertyScopes(current))
        {
            var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
            var sources=nodes.Where(node=>node["kind"]?.ToString() is "property" or "property-ref").ToArray();
            foreach(var node in nodes.Where(node=>FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())||
                node["kind"]?.ToString() is "code" or "call" or "graph"))
            {
                bool property=FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString());
                string id=node["id"]!.GetValue<string>(),key=Qualified(path,id);
                foreach(var arg in node["signature"]!["args"]!.AsArray())
                {
                    string port=arg!["name"]!.GetValue<string>(),type=arg["type"]!.GetValue<string>();
                    string? mode=arg["mode"]?.ToString();
                    if(mode=="out"||node["arguments"]?[port] is not JsonObject binding)continue;
                    string initial=binding.ToJsonString();
                    var target=new RevisionTarget(observed.ScopeId,(property?"$property-binding:":"$property-consumer:")+key+":"+port);
                    var route=new Route(target,id,port,initial,[],true,Scope:path,PropertyConsumer:!property);
                    var candidates=property&&mode is null?signature.Args.Where(p=>!p.IsOut&&p.Type==type&&p.Mode is null)
                        .Select(p=>new JsonObject{["input"]=p.Name}.ToJsonString()):Enumerable.Empty<string>();
                    // Never bind a declaration as an object handle, invent
                    // a conversion, or use a non-ref output for ref input.
                    candidates=candidates.Concat(sources.Where(source=>source["id"]?.ToString()!=id&&
                        source["signature"]?["return"]?.ToString()==type&&(mode!="ref"||source["kind"]?.ToString()=="property-ref")&&
                        observed.PropertySourceCompatible(source,node,port))
                        .Select(source=>new JsonObject{["node"]=source["id"]!.GetValue<string>()}.ToJsonString()));
                    propertyInputCache.TryGetValue(target,out var cached);
                    string[] choices=candidates.Append(initial).Concat(cached is null?[]:[cached.Initial]).Distinct(StringComparer.Ordinal)
                        .Where(value=>value==initial||Candidate(route,value) is not null).ToArray();
                    if(choices.Length>1||cached is not null)
                    {
                        route=route with{Initial=cached?.Initial??initial,Choices=choices};
                        propertyInputCache[target]=route;result.Add(target,route);
                    }
                }
            }
        }
        return result;
    }
    // Native lifecycle: each original eligible edge reserves one stable
    // identity inside its scope. Existing branch ownership/port is
    // preserved, including case returns, and private signatures own inputs.
    void CreatePropertyLifecycle()
    {
        int budget=0;
        foreach(var (path,graph,signature) in PropertyScopes(current))
        {
            var inputs=signature.Args.Where(p=>!p.IsOut&&p.Mode is null).ToArray();
            var receivers=inputs.Where(p=>p.Type=="object").ToArray();
            if(inputs.Length>16||receivers.Length>4||graph["nodes"]!.AsArray().Count>16||graph["edges"]!.AsArray().Count>32)continue;
            var template=new List<JsonObject>();
            var profile=graph["profile"]!.GetValue<string>();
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
                        if(template.Count>32)break;
                    }
                }
            }
            var edges=graph["edges"]!.AsArray().OfType<JsonObject>().Where(e=>PropertyPort(e["port"]?.ToString())).ToArray();
            if(template.Count>32||budget+template.Count*edges.Length>512)continue;
            budget+=template.Count*edges.Length;
            foreach(var edge in edges)
            {
                string from=edge["from"]!.GetValue<string>(),to=edge["to"]!.GetValue<string>(),port=edge["port"]!.GetValue<string>(),id=PropertyId(path,from,port,to);
                if(graph["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==id))continue;
                var target=new RevisionTarget(observed.ScopeId,"$property-insert:"+Qualified(path,from)+":"+(port=="next"?"":port+":")+Qualified(path,to));
                var route=new Route(target,from,port,Unconnected,[],PropertyLife:"insert",PropertyNode:Qualified(path,id),To:to,Scope:path);
                var source=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==from);
                string? owner=source["control"]?.ToString()=="switch"&&port!="next"?from:source["branchOwner"]?.GetValue<string>();
                string[] choices=template.Select(item=>{var clone=item.DeepClone().AsObject();clone["id"]=id;if(owner is not null)clone["branchOwner"]=owner;return clone.ToJsonString();})
                    .Where(value=>PropertyCandidate(route,value) is not null).Prepend(Unconnected).ToArray();
                if(choices.Length>1)propertyLife.Add(target,route with{Choices=choices});
            }
        }
        AddPropertyPresence();
        if(propertyLife.Count+PropertyPortBudget(current)>64)propertyLife.Clear();
    }
    void AddPropertyPresence()
    {
        foreach(var (path,graph,_) in PropertyScopes(current))
        foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())))
        {
            string id=node["id"]!.GetValue<string>(),key=Qualified(path,id);
            if(!originalPropertyNodes.Contains(key))continue;
            var target=new RevisionTarget(observed.ScopeId,"$property-presence:"+key);
            if(propertyLife.ContainsKey(target))continue;
            var route=new Route(target,id,"",Included,[Included,Unconnected],PropertyLife:"presence",PropertyNode:key,Scope:path);
            if(propertyLife.Count+PropertyPortBudget(current)<64&&PropertyCandidate(route,Unconnected) is not null)propertyLife.Add(target,route);
        }
    }
    void RefreshPropertyRoutes()
    {
        var next=CreatePropertyInputs();
        AddPropertyPresence();
        foreach(var pair in propertyLife)next.Add(pair.Key,pair.Value);
        InstallRoutes(next);
    }
    // A private child has its own local node IDs. Its external inputs are
    // described by the parent's arguments, so never compare bare IDs
    // inside a different scope.
    static bool Refers(JsonNode? value,string id)=>value switch
    {
        JsonObject obj=>obj["node"]?.ToString()==id||obj["branchOwner"]?.ToString()==id||obj.Where(pair=>pair.Key!="graph").Any(pair=>Refers(pair.Value,id)),
        JsonArray array=>array.Any(item=>Refers(item,id)),_=>false
    };
    RemovedProperty? Removal(JsonObject root,Route route,string selection)
    {
        var graph=BlueprintTree.Select(root,route.Scope);
        string id=LocalId(route.PropertyNode!);
        var nodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
        var node=nodes.OfType<JsonObject>().SingleOrDefault(item=>item["id"]?.ToString()==id);
        if(node is null||!FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())||node["control"]?.ToString()!="next"||
            graph["entry"]?.ToString()==id||
            nodes.Where(item=>item!=node).Any(item=>Refers(item,id))||
            graph.Where(pair=>pair.Key is not ("nodes" or "edges")).Any(pair=>Refers(pair.Value,id)))return null;
        var incoming=edges.OfType<JsonObject>().Where(item=>item["to"]?.ToString()==id).ToArray();
        var outgoing=edges.OfType<JsonObject>().Where(item=>item["from"]?.ToString()==id).ToArray();
        if(incoming.Length!=1||outgoing.Length!=1||!PropertyPort(incoming[0]["port"]?.ToString())||outgoing[0]["port"]?.ToString()!="next")return null;
        return new(node.DeepClone().AsObject(),incoming[0].DeepClone().AsObject(),outgoing[0].DeepClone().AsObject(),
            nodes.IndexOf(node),edges.IndexOf(incoming[0]),edges.IndexOf(outgoing[0]),selection);
    }
    static JsonObject? ExactEdge(JsonArray edges,string from,string to,string port)=>edges.OfType<JsonObject>().SingleOrDefault(
        item=>item["from"]?.ToString()==from&&item["to"]?.ToString()==to&&item["port"]?.ToString()==port);
    JsonObject? PropertyCandidate(Route route,string selection)
    {
        try
        {
            var root=current.DeepClone().AsObject();var graph=BlueprintTree.Select(root,route.Scope);
            var nodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
            string id=LocalId(route.PropertyNode!);
            bool present=nodes.OfType<JsonObject>().Any(item=>item["id"]?.ToString()==id);
            if(selection==Unconnected)
            {
                if(!present||Removal(root,route,Destination(route)) is not { } removed)return null;
                var incoming=ExactEdge(edges,removed.Incoming["from"]!.GetValue<string>(),id,removed.Incoming["port"]!.GetValue<string>())!;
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
                    var bypass=ExactEdge(edges,from,to,saved.Incoming["port"]!.GetValue<string>());if(bypass is null)return null;
                    bypass["to"]=id;
                    edges.Insert(Math.Min(saved.OutgoingIndex,edges.Count),saved.Outgoing.DeepClone());
                    nodes.Insert(Math.Min(saved.NodeIndex,nodes.Count),saved.Node.DeepClone());
                }
                else
                {
                    if(route.PropertyLife!="insert")return null;
                    var edge=ExactEdge(edges,route.From,route.To!,route.Port);if(edge is null)return null;
                    var node=JsonNode.Parse(selection)!.AsObject();if(node["id"]?.ToString()!=id)return null;
                    edge["to"]=id;edges.Insert(edges.IndexOf(edge)+1,new JsonObject{["from"]=id,["to"]=route.To,["port"]="next"});
                    nodes.Add(node);
                }
            }
            if(BlueprintTree.Nodes(root).Count()>32||propertyLife.Count+PropertyPortBudget(root)>64)return null;
            _=observed.Lower(root);return root;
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
    JsonObject Contract(EnumEdit edit)=>edit.RootPublic?PublicRootContract():edit.RootAsync?RootAsyncContract():edit.Wrapper?WrapperContract(Node(edit.Node)):edit.Async?AsyncContract(Node(edit.Node)):edit.Code?CodeContract(Node(edit.Node)):Contract(edit.Node);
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
            var target=new RevisionTarget(observed.ScopeId,"$route:"+from+":"+port);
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
            if(IsPublicReturn(route.Target))return PublicReturnCandidate(route,destination,graph,sources??currentSources);
            if(route.PropertyLife is not null)return PropertyCandidate(route,destination);
            if(route.PropertyInput)
            {
                var node=BlueprintTree.Select(graph,route.Scope)["nodes"]!.AsArray().OfType<JsonObject>().Single(item=>item["id"]?.ToString()==route.From);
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
    public IEnumerable<Route> Routes=>(transfer.Active?routes.Values.Select(route=>route with{Choices=route.Choices.Append(Destination(route)).Distinct(StringComparer.Ordinal).ToArray()}):routes.Values).Concat(TransferRoute() is { } marker?[marker]:[]).Concat(InnerRoutes()).Concat(publicReturns.Values);
    public IEnumerable<EnumEdit> Enums=>enums.Values;
    public bool HasEnumEdits=>previousEnums.Count!=0;
    public Route? Find(RevisionTarget target)=>IsTransfer(target)?TransferRoute():innerSlots.TryGetValue(target,out var inner)?InnerRoute(inner):publicReturns.GetValueOrDefault(target)??routes.GetValueOrDefault(target);
    public EnumEdit? FindEnum(RevisionTarget target)=>enums.GetValueOrDefault(target);
    public EnumEdit? EnumForSource(RevisionTarget target)=>enums.Values.SingleOrDefault(edit=>edit.Source==target);
    public RevisionTarget[] Related(RevisionTarget target)=>innerSlots.TryGetValue(target,out var inner)?InnerRelated(inner):IsTransfer(target)?
        routes.Keys.Concat(enums.Keys).Concat(innerSlots.Keys).Concat(observed.Sources.Keys.Select(key=>new RevisionTarget(observed.ScopeId,"node:"+key))).Distinct().ToArray():
        Find(target) is { } route?
        // Property inputs change one typed binding, never topology or
        // contract. The native lowerer revalidates the current entire
        // graph before each separate commit; disjoint bindings can merge.
        route.PropertyLife is not null?routes.Keys.Where(key=>key!=target).ToArray():
        route.PropertyInput?PropertyBindingDependencies(route):
        routes.Keys.Concat(enums.Keys).Where(key=>key!=target).ToArray():
        FindEnum(target) is { } edit?[edit.Source,..routes.Keys,..enums.Keys.Where(key=>key!=target)]:
        EnumForSource(target) is {Code:false,Async:false} owner?[owner.Target]:[];
    RevisionTarget[] PropertyBindingDependencies(Route route)
    {
        var targets=route.Choices.Where(value=>value.StartsWith('{')).Select(value=>JsonNode.Parse(value)?["node"]?.ToString())
            .OfType<string>().Select(id=>Qualified(route.Scope,id)).Append(Qualified(route.Scope,route.From)).ToHashSet(StringComparer.Ordinal);
        return propertyLife.Values.Where(life=>targets.Contains(life.PropertyNode!)).Select(life=>life.Target).ToArray();
    }
    public bool PropertyProjection(RevisionTarget target)=>propertyLife.ContainsKey(target)||Find(target)?.PropertyInput==true;
    public JsonObject View()=>current.DeepClone().AsObject();
    public long Revision(RevisionJournal journal)=>allRoutes.Concat(enums.Keys).Concat(innerSlots.Keys).Concat(publicReturns.Keys).Append(TransferTarget).Where(journal.Contains).Sum(key=>journal.Get(key).Version);
    public string? Previous(RevisionTarget target)=>previous.GetValueOrDefault(target);
    public RevisionValue Value(Route route,RevisionJournal journal)=>IsTransfer(route.Target)?new(transfer.Version,JsonSerializer.SerializeToElement(transfer.Value)):
        transfer.Active?new(journal.Contains(route.Target)?journal.Get(route.Target).Version:0,JsonSerializer.SerializeToElement(Destination(route))):
        journal.Contains(route.Target)?journal.Get(route.Target):new(0,JsonSerializer.SerializeToElement(route.Initial));
    string Destination(Route route)=>innerSlots.TryGetValue(route.Target,out var inner)?InnerDestination(inner):IsPublicReturn(route.Target)?PublicReturnValue(route):route.PropertyLife is not null?PropertySelection(route):route.PropertyInput?BlueprintTree.Select(current,route.Scope)["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==route.From)["arguments"]![route.Port]!.ToJsonString():current["edges"]!.AsArray().OfType<JsonObject>().SingleOrDefault(item=>item["from"]?.ToString()==route.From&&item["port"]?.ToString()==route.Port)?["to"]?.GetValue<string>()??Unconnected;
    string Hash(string node)=>ObservedBlueprint.ParseObject(currentSources[node])["definitionHash"]!.GetValue<string>();
    static string SourceHash(string source)=>JsonData.HashBytes(Encoding.UTF8.GetBytes(source)).ToLowerInvariant();
    JsonElement Payload(EnumEdit edit,JsonObject contract,string body,string currentBody)
    {
        var payload=contract.DeepClone().AsObject();
        payload["source"]=body;payload["definitionHash"]=DefinitionHash(edit);payload["sourceHash"]=SourceHash(currentBody);
        return JsonSerializer.SerializeToElement(payload.ToJsonString());
    }
    public RevisionValue EnumValue(EnumEdit edit,RevisionJournal journal)
    {
        string body=journal.Get(edit.Source).Value.GetString()!;
        return new(journal.Contains(edit.Target)?journal.Get(edit.Target).Version:0,Payload(edit,Contract(edit),body,body));
    }
    public JsonElement? EnumPrevious(EnumEdit edit,RevisionJournal journal)
    {
        if(!previousEnums.TryGetValue(edit.Target,out var prior)||journal.Get(edit.Source).Version!=prior.Version)return null;
        return Payload(edit,prior.Contract,prior.Body,journal.Get(edit.Source).Value.GetString()!);
    }
    static JsonObject? ReadEnum(EnumEdit edit,JsonElement value)
    {
        try
        {
            if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=100000} text)return null;
            using var doc=JsonDocument.Parse(text);
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||!doc.RootElement.EnumerateObject().Select(row=>row.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(edit.RootPublic?new[]{"branch","definitionHash","members","source","sourceHash"}:edit.RootAsync?new[]{"completion","definitionHash","enabled","source","sourceHash"}:edit.Wrapper?new[]{"after","contractHash","definitionHash","helpers","source","sourceHash"}:edit.Async?new[]{"asyncRepeat","definitionHash","enabled","source","sourceHash","waitMilliseconds"}.Where(k=>k is not ("asyncRepeat" or "waitMilliseconds")||doc.RootElement.TryGetProperty(k,out _)).ToArray():edit.Code?new[]{"arguments","definitionHash","signature","source","sourceHash"}:new[]{"definitionHash","members","primary","source","sourceHash"}))return null;
            var data=JsonNode.Parse(text)!.AsObject();
            if(data["source"] is not JsonValue body||!body.TryGetValue<string>(out var source)||!AuthoredSourceTarget.Valid(source))return null;
            return data;
        }
        catch(Exception error) when(error is JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    static bool KeysEqual(JsonObject left,JsonObject right)=>JsonNode.DeepEquals(left,right);
    EnumPlan? PrepareEnum(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        if(edit.RootPublic)return PreparePublicRoot(edit,value,source);
        if(edit.RootAsync)return PrepareRootAsync(edit,value,source);
        if(edit.Wrapper)return PrepareWrapper(edit,value,source);
        if(edit.Async)return PrepareAsync(edit,value,source);
        if(edit.Code)return PrepareCode(edit,value,source);
        try
        {
            if(ReadEnum(edit,value) is not { } data||source.Value.ValueKind!=JsonValueKind.String||source.Value.GetString() is not { } currentBody||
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
                ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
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
    public IEnumerable<object> ConfirmedEnums()=>enums.Values.Where(edit=>!edit.Code&&!edit.Async&&!edit.Wrapper&&!edit.RootAsync&&!edit.RootPublic&&previousEnums.ContainsKey(edit.Target))
        .Select(edit=>new {target=edit.Target,definitionHash=Hash(edit.Node),contract=Contract(edit.Node).DeepClone()});
    public RecordRebind[] Rebindings(RevisionJournal journal)=>currentSources.Keys.Where(observed.Sources.ContainsKey).Select(id=>
        new RecordRebind(id,ObservedBlueprint.ParseObject(observed.Sources[id])["definitionHash"]!.GetValue<string>(),Hash(id),
            journal.Contains(new(observed.ScopeId,"node:"+id))?journal.Get(new(observed.ScopeId,"node:"+id)).Value.GetString()!:
            DirectNodeSave.RegionLiteral(currentSources[id],"source").Text))
        .Where(row=>row.Hash!=row.OriginalHash).ToArray();
    public bool Valid(RevisionTarget target,JsonElement value)=>InnerSource(target)?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!):FindEnum(target) is { } edit?ReadEnum(edit,value) is not null:
        Find(target) is { } route&&value.ValueKind==JsonValueKind.String&&route.Choices.Contains(value.GetString(),StringComparer.Ordinal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal,Func<string,bool>? reserved=null)
    {
        if(!Available(target))return null;
        if(innerSlots.TryGetValue(target,out var inner))
            return Valid(target,value)?PrepareInner(inner,value.GetString()!,journal.Contains(target)?journal.Get(target).Version:0,
                key=>journal.Contains(key)?journal.Get(key):null,reserved)?.Changes:null;
        if(IsTransfer(target))return Valid(target,value)&&transfer.Prepare(current,currentSources,value.GetString()!) is not null?[new(target,transfer.Version,value)]:null;
        if(FindEnum(target) is { } edit)
        {
            var source=journal.Get(edit.Source);
            if(PrepareEnum(edit,value,source) is not { } plan)return null;
            return [new(target,journal.Contains(target)?journal.Get(target).Version:0,value),
                new(edit.Source,source.Version,JsonSerializer.SerializeToElement(ReadEnum(edit,value)!["source"]!.GetValue<string>()))];
        }
        return Valid(target,value)&&Find(target) is { } route&&Destination(route)!=value.GetString()&&Candidate(route,value.GetString()!) is not null?
            [new(target,Value(route,journal).Version,value)]:null;
    }
    public bool AllowsEnumTouch(RevisionCommit commit,RevisionTarget target)=>
        commit.Changes.Length==3&&innerSlots.TryGetValue(commit.Changes[0].Target,out var inner)&&
            (target==inner.Original&&commit.Changes[1].Target==target||target==inner.Child&&commit.Changes[2].Target==target)||
        commit.Changes.Length==2&&FindEnum(commit.Changes[0].Target) is { } edit&&
        target==edit.Source&&commit.Changes[1].Target==target;
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<string,bool>? reserved=null)
    {
        prepared=null;preparedEnum=null;preparedTransfer=null;preparedInner=null;
        if(commit.Changes.Any(change=>IsInner(change.Target)))return ValidateInner(commit,state,reserved);
        if(commit.Changes.Any(change=>IsTransfer(change.Target)))
        {
            if(commit.Changes is not [var delta]||!IsTransfer(delta.Target)||delta.BaseVersion!=transfer.Version||!Valid(delta.Target,delta.Value)||
                transfer.Prepare(current,currentSources,delta.Value.GetString()!) is not { } projection)return false;
            preparedTransfer=(commit.Id,delta.Value.GetString()!,projection);return true;
        }
        if(commit.Changes.Any(change=>!Available(change.Target)))return false;
        if(commit.Changes.Any(change=>FindEnum(change.Target) is not null))
        {
            if(commit.Changes is not [var change,var body]||FindEnum(change.Target) is not { } edit||body.Target!=edit.Source||
                !state.TryGetValue(edit.Source,out var source)||body.BaseVersion!=source.Version||ReadEnum(edit,change.Value) is not { } data||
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
        if(ApplyInner(commit))return;
        if(preparedTransfer is { } moved&&moved.Id==commit.Id)
        {
            transfer.Apply(current,currentSources,moved.Value,moved.Projection);
            current=moved.Projection.Graph;currentSources=moved.Projection.Sources;
            preparedTransfer=null;return;
        }
        if(preparedEnum is { } e&&e.Commit==commit.Id)
        {
            var plan=e.Plan;current=plan.Graph;currentSources=plan.Sources;
            if(plan.Edit.RootAsync||plan.Edit.RootPublic)RootAsync!.Apply(plan.FeatureSource??throw new InvalidDataException("Missing root contract"));
            if(plan.Edit.RootPublic)foreach(var member in PublicRootContract()["members"]!.AsArray().OfType<JsonObject>())
                publicMembers.TryAdd(member["id"]!.GetValue<string>(),member.DeepClone().AsObject());
            previousEnums[plan.Edit.Target]=(plan.Prior,plan.Body,plan.SourceVersion);
            if(!plan.Edit.Code&&!plan.Edit.Async&&!plan.Edit.Wrapper&&!plan.Edit.RootAsync&&!plan.Edit.RootPublic)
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
        else
        {
            current=routePlan.Graph;
            if(observed.IsPropertyGraph)RefreshPropertyRoutes();
        }
        prepared=null;
    }
}
