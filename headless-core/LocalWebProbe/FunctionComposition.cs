using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class FunctionCreation
{
    // A creation receipt, not a runtime evaluator. Resolve against the same
    // approved imports as a button. The builder receives native call cells.
    internal sealed record Callee(string Id,FunctionSignature Signature,string Declaration,FrameProvider? Frame=null,string? OnCompletionOf=null,string? LocalMode=null,ReadPort? Receiver=null,ScopeDispatch? ReceiverScope=null,OutputAdapter? Store=null,bool Live=false,bool Targeted=false,bool FrameSafe=false)
    {
        internal string NativeId=>Store?.Id??Id;
        internal string? Mode=>Frame?.Mode??LocalMode;
        internal bool AcceptsMode(string? mode,bool explicitMode)=>Mode==mode||
            explicitMode&&mode=="cooperative"&&Mode==null&&FrameSafe&&ReceiverScope==null;
    }
    internal sealed record Composition(Callee First,Callee Second,string? Input,Callee? Join=null,
        IReadOnlyDictionary<string,string>? Sources=null,Callee? Guard=null,Callee? Before=null,
        IReadOnlyDictionary<string,JsonElement>? Bindings=null,
        IReadOnlyList<(string Cell,Callee Function)>? Linear=null,JsonElement? Exports=null,CallLayout? Layout=null,string? ExecutionMode=null,string? ExecutionTarget=null)
    {
        // Each role is a call occurrence. Only the typed import is shared.
        internal IEnumerable<(string Cell,Callee Function)> Sites
        {
            get
            {
                if(Linear!=null){
                    foreach(var site in Linear)yield return site;
                    yield break;
                }
                if(Before!=null)yield return ("before",Before);
                if(Guard!=null)yield return ("guard",Guard);
                yield return ("first",First);
                yield return ("second",Second);
                if(Join!=null)yield return ("join",Join);
            }
        }
        internal string? Mode=>ExecutionMode??First.Mode;
        internal IEnumerable<Callee> Steps=>Sites.Select(s=>s.Function).Concat(Layout?.Imports??[]);
        IEnumerable<Callee> Declarations=>Steps.Where(x=>!x.Id.StartsWith("$local:",StringComparison.Ordinal)).DistinctBy(s=>s.NativeId,StringComparer.Ordinal);
        internal Dictionary<string,string> Contracts=>Declarations.ToDictionary(s=>s.NativeId,s=>s.Declaration,StringComparer.Ordinal);
        internal IReadOnlyDictionary<string,string> ReceiverBindings=>Declarations.Where(c=>c.ReceiverScope!=null).ToDictionary(c=>c.Id,c=>c.ReceiverScope!.Owner,StringComparer.Ordinal);
        internal string Imports=>string.Concat(Declarations.Select(c=>
            $"import {c.NativeId} as {FeatureBlueprint.ImportAlias(c.NativeId)} {c.Signature.Format(false)}{(c.ReceiverScope is {} scope?" in "+scope.Owner:"")}; "));
        internal object[] Review()=>Sites.Select(site=>(object)new{
            localFunctions=site.Cell==Linear?.First().Cell?Layout?.LocalFunctions:null,
            localFunctionId=Layout?.LocalCalls.TryGetValue(site.Cell,out var def)==true?StringAt(def,"id"):null,
            cell=site.Cell,locals=site.Cell==Linear?.First().Cell?Layout?.Declarations:null,layout=site.Cell==Linear?.First().Cell?Layout?.Document:null,site.Function.Id,site.Function.Receiver,outputStore=site.Function.Store?.Binding,site.Function.ReceiverScope,site.Function.OnCompletionOf,frameMode=site.Function.Mode??Mode,signature=site.Function.Signature.Format(),
            // A group or merge result has no call occurrence of its own.
            // Keep these additional bindings on the layout's first record.
            blockExports=Layout!=null&&site.Cell==Linear![0].Cell?
                Exports?.EnumerateArray().Where(p=>!StringAt(p,"node")!.StartsWith("step_",StringComparison.Ordinal)).ToArray():null,
            exports=Exports?.EnumerateArray().Where(p=>StringAt(p,"node")!.Split('.')[0]==site.Cell).ToArray(),
            arguments=Bindings?.TryGetValue(site.Cell,out var map)==true?(JsonElement?)map:null,
            path=Guard==null?null:site.Cell switch{"first"=>"true","second"=>"false",_=>site.Cell},
            fromPrevious=site.Cell=="second"?Input:null,sources=site.Cell=="join"?Sources:null
        }).ToArray();
        internal void Populate(JsonObject graph)
        {
            var nodes=graph["nodes"]!.AsArray();
            var edges=graph["edges"]!.AsArray();
            graph["entry"]="first";
            var code=nodes[0]!;
            code["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new((Join??Second).Signature.Return,"value")],(Join??Second).Signature.Return));
            code["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]=Join==null?"second":"join"}};
            void Insert(string id,Callee call,string next)
            {
                var args=new JsonObject();
                int index=0;
                foreach(var p in call.Signature.Args.Where(a=>!a.IsOut))
                    args[p.Name]=Bindings!=null&&Bindings.TryGetValue(id,out var mapped)?
                        JsonNode.Parse(mapped.GetProperty(p.Name).GetRawText()):
                        id=="join"?(Guard==null?new JsonObject{["node"]=Sources![p.Name]}:
                        Sources![p.Name]=="selected"?new JsonObject{["local"]="selected"}:new JsonObject{["input"]=Sources[p.Name]}):
                        id=="second"&&p.Name==Input?new JsonObject{["node"]="first"}:
                        new JsonObject{["input"]=(id=="guard"?"g":id=="first"||Guard!=null?"a":"b")+index++};
                nodes.Insert(0,new JsonObject{["id"]=id,["kind"]="call",["control"]="next",
                    ["intent"]="Call "+call.Id,["feature"]=call.NativeId,
                    ["signature"]=FeatureBlueprint.SignatureDocument(call.Signature),["arguments"]=args});
                edges.Insert(0,new JsonObject{["from"]=id,["port"]="next",["to"]=next});
            }
            if(Linear!=null)
            {
                graph["entry"]=Linear[0].Cell;
                var last=Linear[^1];
                code["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(last.Function.Signature.Return,"value")],last.Function.Signature.Return));
                code["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]=last.Cell}};
                // The terminal code cell returns the last typed result. Named export
                // cells consume completed call results directly, without rerunning a call.
                if(Exports is {} exports)
                    foreach(var pin in exports.EnumerateArray()){
                        var export=nodes.Single(n=>n!["kind"]!.ToString()=="export"&&n["output"]!.ToString()==StringAt(pin,"name"))!;
                        export["arguments"]!["value"]=new JsonObject{["node"]=StringAt(pin,"node")};
                    }
                string next=CreatedBlueprint.Node;
                for(int i=Linear.Count-1;i>=0;i--){
                    var step=Linear[i];
                    Insert(step.Cell,step.Function,next);
                    next=step.Cell;
                }
                Layout?.Populate(graph);
                if(Mode!=null){
                    graph["profile"]=BlueprintAsync.Profile;
                    // Completion is an explicit child occurrence. Its normal
                    // branch return rejoins the parent's main continuation.
                    foreach(var (key,call) in Linear.Reverse()){
                        if(call.OnCompletionOf is not {} owner)continue;
                        var from=edges.SingleOrDefault(e=>e!["from"]!.ToString()==owner&&e["port"]!.ToString()=="next");
                        var to=edges.SingleOrDefault(e=>e!["from"]!.ToString()==key&&e["port"]!.ToString()=="next");
                        if(from?["to"]?.ToString()!=key||to==null||owner==key)
                            throw new InvalidDataException("Completion needs its exact preceding call in the same block");
                        nodes.Single(n=>n!["id"]!.ToString()==key)!["branchOwner"]=owner;
                        from["to"]=to["to"]!.DeepClone();
                        edges.Remove(to);
                        edges.Add(new JsonObject{["from"]=owner,["port"]="completion",["to"]=key});
                    }
                }
                return;
            }
            if(Guard!=null)
            {
                // Both and only incoming edges to join pass through an assignment.
                // The required native initializer is unreachable as a join value.
                string type=First.Signature.Return;
                JsonNode initial=type switch{"int"=>JsonValue.Create(0),"bool"=>JsonValue.Create(false),
                    "string"=>JsonValue.Create(""),_=>throw new InvalidDataException("Unsupported branch type")};
                graph["locals"]=new JsonArray(new JsonObject{["id"]="selected",["name"]="Selected result",
                    ["type"]=type,["initial"]=new JsonObject{["constant"]=initial}});
                graph["entry"]="guard";
                void Arm(string id,Callee call)
                {
                    string write="set_"+id;
                    nodes.Insert(0,new JsonObject{["id"]=write,["kind"]="set",["control"]="next",
                        ["local"]="selected",["intent"]="Store "+id+" result",
                        ["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(type,"value")],"void")),
                        ["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]=id}}});
                    edges.Insert(0,new JsonObject{["from"]=write,["port"]="next",["to"]="join"});
                    Insert(id,call,write);
                }
                Insert("join",Join!,CreatedBlueprint.Node);
                Arm("second",Second);
                Arm("first",First);
                Insert("guard",Guard,"first");
                nodes[0]!["control"]="branch";
                edges[0]!["port"]="true";
                edges.Insert(1,new JsonObject{["from"]="guard",["port"]="false",["to"]="second"});
                if(Before!=null){
                    graph["entry"]="before";
                    Insert("before",Before,"guard");
                }
                return;
            }
            if(Join!=null)Insert("join",Join,CreatedBlueprint.Node);
            Insert("second",Second,Join==null?CreatedBlueprint.Node:"join");
            Insert("first",First,"second");
        }
    }

    readonly Dictionary<string,string> packDeclarations=new(StringComparer.Ordinal);
    readonly Dictionary<string,JsonElement> composed=new(StringComparer.Ordinal);
    RevisionTarget CallableSource(string name)=>SourceTarget(name,composed.ContainsKey(Qualified(name))||importedCells.Contains(Qualified(name)));

    // Only accepted recipes enter composed. Check their current dependencies,
    // not the historical creation marker or a list supplied by a client.
    // Keep the traversal iterative and visit shared subgraphs once per root.
    string[]? Dependencies(string root,Func<RevisionTarget,bool>? visible,string? replacing=null,IReadOnlyDictionary<string,JsonElement>? overlay=null,bool provider=false,Func<RevisionTarget,bool>? writable=null)
    {
        var active=new HashSet<string>(StringComparer.Ordinal);
        var done=new HashSet<string>(StringComparer.Ordinal);
        var work=new Stack<(string Id,bool Exit)>();
        work.Push((root,false));
        while(work.TryPop(out var frame))
        {
            var id=frame.Id;
            if(frame.Exit){active.Remove(id);done.Add(id);continue;}
            if(done.Contains(id))continue;
            if(id==replacing||!active.Add(id))return null;
            work.Push((id,true));
            // A method gets its only receiver from the caller. Never follow
            // a nested receiver back into method validation, even on replay.
            if(provider&&(references.ContainsKey(id)||frameFunctions.ContainsKey(id)||
                referenceCalls.ContainsKey(id)||virtualTables.ContainsKey(id)))return null;
            if(!provider&&LiveSource(id,visible)!=null)continue;
            if(!provider&&Readable(id,visible,out var read)){
                done.Add(read.Reference!.Port!.Supplier);
                if(read.Reference.Port.Method is {} method)work.Push((method.Function,false));
                continue;
            }
            if(packCalls.ContainsKey(id)){
                if(visible?.Invoke(EntryBody)==false)return null;
                continue;
            }
            if(!VisibleModuleCall(id,visible))return null;
            if(!widgetFunctions.TryGetValue(id,out var local)||
               visible?.Invoke(ContractTarget(local.Name))==false||
               visible?.Invoke(CallableSource(local.Name))==false)return null;
            if(!composed.TryGetValue(id,out var calls))continue;
            if(overlay!=null&&overlay.TryGetValue(id,out var edited))calls=edited;
            if(visible?.Invoke(GraphTarget(local.Name))==false)return null;
            if(LinearCalls(calls))foreach(var param in calls[0].GetProperty("parameters").EnumerateArray())
                if(StringAt(param,"supplier") is {} witness)work.Push((witness,false));
            foreach(var step in RecipeSteps(calls))
            {
                if(StringAt(step,"id") is not {} child)return null;
                if(packCalls.TryGetValue(child,out var pack)){
                    if(provider&&pack.Frame!=null||step.TryGetProperty("receiverScope",out var dispatch)&&(provider||ResolveDispatch(dispatch,child,visible)==null))return null;
                    if(StringAt(step,"packVersion")!=pack.Version||StringAt(step,"signature")!=pack.Signature.Format()||
                       StringAt(step,"frameContract")!=pack.Frame?.Contract)return null;
                }else if(!provider&&references.ContainsKey(child)){
                    var projection=Readable(child,visible,out var field)?field:LiveSource(child,visible);
                    if(projection==null)return null;
                    if(writable!=null&&Targeted(step)&&projection.Reference?.Port is {} port){
                        if(step.TryGetProperty("outputStore",out var store)&&!writable(new(port.Owner,StringAt(store,"field")!))||
                           port.Method is {Write:not "$none"}&&!writable(new(port.Owner,port.Field)))return null;
                    }
                    if(step.TryGetProperty("packVersion",out _)||StringAt(step,"signature")!=projection.Signature.Format())return null;
                }else if(!widgetFunctions.TryGetValue(child,out var callee)||
                    step.TryGetProperty("packVersion",out _)||StringAt(step,"signature")!=callee.Signature.Format()||
                    StringAt(step,"frameContract")!=frameFunctions.GetValueOrDefault(child)?.Frame?.Contract)return null;
                work.Push((child,false));
            }
        }
        done.Remove(root);
        return done.Order(StringComparer.Ordinal).ToArray();
    }
    internal bool CanUseFunction(string id,Func<RevisionTarget,bool> visible)=>Dependencies(id,visible)!=null;

    // Stable native graph slots. Existing records without cell labels only
    // admitted distinct functions. Never guess an occurrence by function ID.
    static string[] CompositionCells(int count)=>count switch{
        2=>["first","second"],3=>["first","second","join"],
        4=>["guard","first","second","join"],5=>["before","guard","first","second","join"],
        _=>throw new InvalidDataException("Unknown composition layout")};

    internal static bool LinearCalls(JsonElement steps)=>steps.ValueKind==JsonValueKind.Array&&steps.GetArrayLength()>0&&
        steps[0].ValueKind==JsonValueKind.Object&&steps[0].TryGetProperty("parameters",out _);

    static IEnumerable<JsonElement> RecipeSteps(JsonElement steps)
    {
        foreach(var row in steps.EnumerateArray())if(!Private(row))yield return row;
        static bool Private(JsonElement row)=>StringAt(row,"id")?.StartsWith("$local:",StringComparison.Ordinal)==true;
        if(steps[0].TryGetProperty("localFunctions",out var defs))
            foreach(var def in defs.EnumerateArray())
                if(def.TryGetProperty("calls",out var child))
                    foreach(var call in child.EnumerateArray())if(!Private(call))yield return call;
    }
    static bool ValidSite(JsonElement step,Callee fn,out string key,out JsonElement pins)
    {
        key=StringAt(step,"cell")??"";
        pins=step.GetProperty("arguments");
        return fn.Signature.Args.All(p=>Primitive(p.Type)?p.Mode==null||p.IsOut:
                p.Mode==null&&fn.Frame==null&&(ValueArrayContract.Supports(p.Type)||InformationReferences.IsType(p.Type)))&&
            (fn.Live||Primitive(fn.Signature.Return)||fn.Frame==null&&ValueArrayContract.Supports(fn.Signature.Return))&&
            System.Text.RegularExpressions.Regex.IsMatch(key,@"\Astep_[a-z0-9_]{1,24}\z")&&
            Shape(pins,fn.Signature.Args.Where(p=>!p.IsOut).Select(p=>p.Name).ToArray());
    }

    // Keep the public inputs with the recipe, independent of argument order.
    // Only a completed, earlier cell can supply a value. There are no implicit
    // calls, branches, default inputs or inferred conversions in this shape.
    Definition? SequenceSignature(JsonElement header,string? type,bool arrays)
    {
        var parameters=header.GetProperty("parameters");
        if(!Primitive(type)&&!(arrays&&ValueArrayContract.Supports(type))||parameters.ValueKind!=JsonValueKind.Array||parameters.GetArrayLength() is <1 or >4||
           parameters.EnumerateArray().Any(x=>!(Shape(x,"name","type")&&(Primitive(StringAt(x,"type"))||arrays&&ValueArrayContract.Supports(StringAt(x,"type")))||
                arrays&&Shape(x,"name","type","supplier")&&StringAt(x,"supplier") is {} id&&
                LiveSource(id,null) is {} witness&&witness.Signature.Return==StringAt(x,"type"))))return null;
        bool named=header.TryGetProperty("exports",out var exports);
        var args=JsonNode.Parse(parameters.GetRawText())!.AsArray();
        foreach(var arg in args)arg!.AsObject().Remove("supplier");
        if(named){
            if(exports.ValueKind!=JsonValueKind.Array||exports.GetArrayLength()==0||
               exports.GetArrayLength()+args.Count>4)return null;
            foreach(var pin in exports.EnumerateArray()){
                if(!Shape(pin,"name","type","node")||StringAt(pin,"name") is not {} name||
                   !Primitive(StringAt(pin,"type"))||StringAt(pin,"node")==null)return null;
                args.Add(new JsonObject{["name"]=name,["type"]=StringAt(pin,"type"),["mode"]="out"});
            }
        }
        var declaration=Read(Qualified("Sequence"),JsonSerializer.SerializeToElement(new{parameters=args,returns=type,source="return value;"}),sequence:true);
        if(declaration==null||declaration.Signature.Args.Any(p=>p.Name=="calls"||
            !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(p.Name)||
            Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetKeywordKind(p.Name)!=Microsoft.CodeAnalysis.CSharp.SyntaxKind.None))return null;
        return declaration;
    }

    Definition? Sequential(JsonElement steps,string? type,Func<JsonElement,string[],Callee?> lookup,Func<RevisionTarget,bool>? visible)
    {
        bool asynchronous=steps[0].TryGetProperty("async",out var setting);
        if(asynchronous&&setting.ValueKind!=JsonValueKind.True)return null;
        string? target=StringAt(steps[0],"executionTarget");
        bool routed=steps[0].TryGetProperty("executionTarget",out _);
        if(routed&&(!seatPolicy||!asynchronous||visible?.Invoke(EntryBody)==false||
            target!="server"&&(!duplexPolicy||target is not ("client" or "remote"))))return null;
        var declaration=SequenceSignature(steps[0],type,true);
        if(declaration==null)return null;
        bool named=steps[0].TryGetProperty("exports",out var exports);
        bool privateCalls=steps[0].TryGetProperty("localFunctions",out _);
        bool declared=steps[0].TryGetProperty("locals",out var declarations);
        bool structured=steps[0].TryGetProperty("layout",out var layout);
        var slots=new List<(string Cell,Callee Function)>();
        var maps=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        var outputs=new HashSet<string>(StringComparer.Ordinal);
        foreach(var step in steps.EnumerateArray())
        {
            var keys=new List<string>{"arguments"};
            if(slots.Count==0){
                keys.Add("parameters");
                if(asynchronous)keys.Add("async");
                if(routed)keys.Add("executionTarget");
                if(named)keys.Add("exports");
                if(declared)keys.Add("locals");
                if(privateCalls)keys.Add("localFunctions");
                if(structured)keys.Add("layout");
            }
            if(step.ValueKind==JsonValueKind.Object&&step.TryGetProperty("localFunctionId",out _))keys.Add("localFunctionId");
            if(lookup(step,keys.ToArray()) is not {} fn||!ValidSite(step,fn,out var key,out var pins)||!outputs.Add(key))return null;
            maps.Add(key,pins.Clone());
            slots.Add((key,fn));
        }
        if(!CheckTargets(steps,slots,visible))return null;
        // A declared array needs a typed consumer. CallLayout verifies
        // the exact pin type and execution scope before publishing the graph.
        if(declaration.Signature.Args.Any(p=>ValueArrayContract.Supports(p.Type)&&
            !(structured&&ArrayUse(layout,p.Name))&&!maps.Values.Any(pins=>pins.EnumerateObject()
                .Any(arg=>Shape(arg.Value,"input")&&StringAt(arg.Value,"input")==p.Name))))return null;
        static bool ArrayUse(JsonElement list,string name,int depth=0)=>depth<=MaxLayoutDepth&&list.ValueKind==JsonValueKind.Array&&
            list.EnumerateArray().Any(t=>t.ValueKind==JsonValueKind.Object&&(
                (t.TryGetProperty("items",out var a)||t.TryGetProperty("loop",out var lp)&&lp.ValueKind==JsonValueKind.Object&&lp.TryGetProperty("items",out a))&&Shape(a,"input")&&StringAt(a,"input")==name||
                new[]{"yes","no","children"}.Any(k=>t.TryGetProperty(k,out var nested)&&ArrayUse(nested,name,depth+1))));
        int completionDepth=0;
        foreach(var site in slots){
            completionDepth=site.Function.OnCompletionOf==null?0:completionDepth+1;
            if(completionDepth>8)return null;
        }
        // Old receipts infer the frame from a homogeneous sequence. Only an
        // explicit function setting admits synchronous value calculations.
        var mode=asynchronous?"cooperative":slots[0].Function.Mode;
        if(slots.Any(s=>!s.Function.AcceptsMode(mode,asynchronous))||mode!=null&&
           (declaration.Signature.Args.Any(a=>a.Name==BlueprintAsync.Token)||
            slots.Any(s=>s.Function.OnCompletionOf is {} owner&&
                !slots.Any(parent=>parent.Cell==owner&&parent.Function.Frame!=null))))return null;
        var tree=CallLayout.Read(steps,layout,slots,maps,declaration.Signature,named?exports:null,declared?declarations:null,new CallLayout.Library(lookup),true,mode!=null);
        // FeatureBlueprint uses one import alias per public feature per implementation.
        // Two scopes need two separate functions. Never silently use the first.
        if(tree==null||slots.Select(s=>s.Function).Concat(tree.Imports).GroupBy(fn=>fn.Id,StringComparer.Ordinal)
           .Any(g=>g.Select(fn=>fn.ReceiverScope).Distinct().Skip(1).Any()))return null;
        // RoomControls owns only the authenticated seat, never a project
        // receiver. Keep the bounded calculation independent of game state.
        if(routed&&(privateCalls||declared||structured&&layout.EnumerateArray().Any(v=>v.ValueKind!=JsonValueKind.String)||
           declaration.Signature.Return!="int"||declaration.Signature.Args.Count>4||
           declaration.Signature.Args.Any(p=>p.Type!="int")||
           slots.Any(s=>!s.Function.FrameSafe||s.Function.ReceiverScope!=null||binaryCalls.Contains(s.Function.Id))))return null;
        bool lower=privateCalls||structured||declared||slots.Any(s=>s.Function.Signature.Args.Any(p=>p.IsOut));
        return new(declaration.Signature,"return value;",true,new(slots[0].Function,slots[slots.Count>1?1:0].Function,null,
            Bindings:maps,Linear:slots,Exports:named?exports.Clone():null,Layout:lower?tree:null,ExecutionMode:mode,ExecutionTarget:target));
    }

    Definition? Compose(JsonElement request,Func<RevisionTarget,bool>? visible=null,string? replacing=null,Func<RevisionTarget,bool>? writable=null)
    {
        if(installed==null||!ProjectWidgetScope||!Shape(request,"calls","type")||
            request.GetProperty("calls") is not {ValueKind:JsonValueKind.Array} steps||steps.GetArrayLength() is <1 or >MaxCalls)return null;
        bool linear=LinearCalls(steps);
        if(steps.GetArrayLength()==1&&(!linear||!steps[0].TryGetProperty("localFunctionId",out _)))return null;
        bool named=steps[0].ValueKind==JsonValueKind.Object&&steps[0].TryGetProperty("cell",out _);
        if(!linear){
            if(steps.GetArrayLength()>5)return null;
            var cells=CompositionCells(steps.GetArrayLength());
            var ids=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<cells.Length;i++){
                var step=steps[i];
                if(step.ValueKind!=JsonValueKind.Object||StringAt(step,"id") is not {} id)return null;
                if(named?StringAt(step,"cell")!=cells[i]:!ids.Add(id))return null;
            }
        }
        bool merge=steps.GetArrayLength()==3;
        var signatures=new Dictionary<string,Callee>(StringComparer.Ordinal);
        if(linear&&steps[0].TryGetProperty("localFunctions",out var table)){
            if(table.ValueKind!=JsonValueKind.Array||table.GetArrayLength()>32)return null;
            foreach(var def in table.EnumerateArray()){
                if(def.ValueKind!=JsonValueKind.Object)return null;
                if(!def.TryGetProperty("parameters",out _))continue;
                var id="$local:"+StringAt(def,"id");
                var mode=StringAt(def,"frameMode");
                if(def.TryGetProperty("frameMode",out _)&&mode is not ("cooperative" or "completion")||
                   SequenceSignature(def,StringAt(def,"type"),false) is not {} d||
                   mode!=null&&d.Signature.Args.Any(p=>p.Name==BlueprintAsync.Token)||
                   !signatures.TryAdd(id,new(id,d.Signature,"",LocalMode:mode)))return null;
            }
        }
        Callee? Lookup(JsonElement step,params string[] extra)
        {
            if(step.ValueKind!=JsonValueKind.Object||StringAt(step,"id") is not {} id)return null;
            List<string> keys=["id","signature"];
            if(named)keys.Add("cell");
            keys.AddRange(extra);
            Callee result;
            if(signatures.TryGetValue(id,out var lexical)){
                if(StringAt(step,"localFunctionId")!=id[7..])return null;
                if(lexical.LocalMode!=null){
                    if(StringAt(step,"frameMode")!=lexical.LocalMode)return null;
                    keys.Add("frameMode");
                }
                result=lexical;
            }else if(linear&&LiveSource(id,visible) is {} live){
                result=new(id,live.Signature,FeatureSource(id.Split("::").Last(),live.Signature),Live:true);
            }else if(linear&&Readable(id,visible,out var projection)){
                if(replacing!=null&&projection.Reference!.Port!.Method is {} method&&
                   Dependencies(method.Function,visible,replacing,provider:true)==null)return null;
                OutputAdapter? store=null;
                if(step.TryGetProperty("outputStore",out var binding)){
                    if(step.TryGetProperty("localFunctionId",out _)||
                       (store=BindOutput(id,projection,binding,visible,writable))==null)return null;
                    keys.Add("outputStore");
                }
                bool targeted=Targeted(step);
                if(targeted&&(step.TryGetProperty("localFunctionId",out _)||
                   (store=TargetAdapter(id,projection,store,writable))==null))return null;
                var signature=store?.Function.Definition.Signature??projection.Signature;
                result=new(id,signature,FeatureSource(store?.Function.Name??id.Split("::").Last(),signature),
                    Receiver:projection.Reference!.Port,Store:store,Targeted:targeted);
            }else if(packCalls.TryGetValue(id,out var pack)||frameFunctions.TryGetValue(id,out pack)){
                bool project=frameFunctions.ContainsKey(id);
                if(project){
                    if(Dependencies(id,visible,replacing,writable:writable)==null)return null;
                }else{
                    keys.Add("packVersion");
                    if(referenceCalls.ContainsKey(id)||!linear&&pack.Signature.Args.Any(a=>a.IsOut)||StringAt(step,"packVersion")!=pack.Version||visible?.Invoke(EntryBody)==false)return null;
                }
                if(pack.Frame is {} frame){
                    if(!linear||StringAt(step,"frameContract")!=frame.Contract)return null;
                    keys.Add("frameContract");
                    if(step.TryGetProperty("onCompletionOf",out _)){
                        if(StringAt(step,"onCompletionOf")==null)return null;
                        keys.Add("onCompletionOf");
                    }
                    if(frame.IntervalInputs is {} intervals&&step.TryGetProperty("arguments",out var map)&&map.ValueKind==JsonValueKind.Object)
                        foreach(var key in intervals)
                            if(map.TryGetProperty(key,out var pin)&&Shape(pin,"constant")&&!InitialDelay(pin.GetProperty("constant")))return null;
                }
                ScopeDispatch? dispatch=null;
                if(step.TryGetProperty("receiverScope",out var selected)){
                    if(project||!linear||step.TryGetProperty("localFunctionId",out _)||
                       (dispatch=ResolveDispatch(selected,id,visible))==null)return null;
                    keys.Add("receiverScope");
                }
                result=new(id,pack.Signature,project?frameDeclarations[id]:packDeclarations[id],pack.Frame,StringAt(step,"onCompletionOf"),ReceiverScope:dispatch,FrameSafe:pack.FrameSafe);
            }else{
                if(!widgetFunctions.TryGetValue(id,out var local)||!linear&&local.Signature.Args.Any(a=>a.IsOut)||Dependencies(id,visible,replacing,writable:writable)==null)return null;
                result=new(id,local.Signature,FeatureSource(local.Name,local.Signature));
            }
            if(!linear&&ValueArrayContract.Supports(result.Signature.Return)||
               (!linear||step.TryGetProperty("localFunctionId",out _))&&result.Signature.Args.Any(a=>InformationReferences.IsType(a.Type)))return null;
            var original=result.Targeted?Reference(id)!.Signature:result.Signature;
            return Shape(step,keys.ToArray())&&StringAt(step,"signature")==original.Format()?result:null;
        }
        if(linear)return Sequential(steps,StringAt(request,"type"),Lookup,visible);
        if(steps.GetArrayLength()>=4)
        {
            int offset=steps.GetArrayLength()-4;
            var before=offset==1?Lookup(steps[0],"arguments"):null;
            if(offset==1&&before==null)return null;
            var left=steps[offset+1];var right=steps[offset+2];
            bool explicitPins=offset==1||left.ValueKind==JsonValueKind.Object&&left.TryGetProperty("arguments",out _)||
                right.ValueKind==JsonValueKind.Object&&right.TryGetProperty("arguments",out _);
            string[] armKeys=explicitPins?["port","arguments"]:["port"];
            if(Lookup(steps[offset]) is not {} guard||guard.Signature.Return!="bool"||
               Lookup(left,armKeys) is not {} yes||StringAt(left,"port")!="true"||
               Lookup(right,armKeys) is not {} no||StringAt(right,"port")!="false"||
               Lookup(steps[offset+3],"arguments") is not {} end||end.Signature.Args.Count is <1 or >4||
               !Primitive(yes.Signature.Return)||yes.Signature.Return!=no.Signature.Return||
               !yes.Signature.Args.Select(x=>x.Type).SequenceEqual(no.Signature.Args.Select(x=>x.Type))||
               StringAt(request,"type")!=end.Signature.Return)return null;
            var inputs=yes.Signature.Args.Select((p,i)=>new Parameter(p.Type,"a"+i))
                .Concat(guard.Signature.Args.Select((p,i)=>new Parameter(p.Type,"g"+i))).ToList();
            var bindings=steps[offset+3].GetProperty("arguments");
            if(inputs.Count is <1 or >4||!Shape(bindings,end.Signature.Args.Select(p=>p.Name).ToArray()))return null;

            // The only optional predecessor dominates the guard and both arms.
            // A branch never reads itself, its sibling, the local or the join.
            Dictionary<string,JsonElement> maps=new(StringComparer.Ordinal);
            bool usesBefore=false;
            bool Bind(string cell,Callee callee,JsonElement step)
            {
                var map=step.GetProperty("arguments");
                if(!Shape(map,callee.Signature.Args.Select(p=>p.Name).ToArray()))return false;
                foreach(var p in callee.Signature.Args)
                {
                    var v=map.GetProperty(p.Name);
                    if(Shape(v,"input")&&StringAt(v,"input") is {} key&&inputs.Any(x=>x.Name==key&&x.Type==p.Type))continue;
                    if(Shape(v,"constant")&&InitialValue(p.Type,v.GetProperty("constant")))continue;
                    if(cell!="before"&&before?.Signature.Return==p.Type&&Shape(v,"node")&&StringAt(v,"node")=="before")
                        usesBefore=true;
                    else return false;
                }
                maps.Add(cell,map.Clone());
                return true;
            }
            if(before!=null&&!Bind("before",before,steps[0])||
               explicitPins&&(!Bind("first",yes,left)||!Bind("second",no,right))||
               before!=null&&!usesBefore)return null;
            Dictionary<string,string> pins=new(StringComparer.Ordinal);
            foreach(var p in end.Signature.Args)
            {
                var source=bindings.GetProperty(p.Name);
                if(Shape(source,"local")&&StringAt(source,"local")=="selected"&&p.Type==yes.Signature.Return)
                    pins.Add(p.Name,"selected");
                else if(Shape(source,"input")&&StringAt(source,"input") is {} key&&inputs.Any(x=>x.Name==key&&x.Type==p.Type))
                    pins.Add(p.Name,key);
                else return null;
            }
            if(!pins.ContainsValue("selected"))return null;
            return new(new FunctionSignature(inputs,end.Signature.Return),"return value;",true,new(yes,no,null,end,pins,guard,before,explicitPins?maps:null));
        }
        if(Lookup(steps[0]) is not {} a||Lookup(steps[1],merge?[]:["input"]) is not {} b)return null;
        Callee? join=null;
        Dictionary<string,string>? sources=null;
        string? input=null;
        if(merge)
        {
            // A straight-line native graph. Every source must dominate the join,
            // and repeated uses read the same cell, never a second invocation.
            join=Lookup(steps[2],"arguments");
            if(join==null||join.Signature.Args.Count is <2 or >4)return null;
            var map=steps[2].GetProperty("arguments");
            if(!Shape(map,join.Signature.Args.Select(p=>p.Name).ToArray()))return null;
            sources=new(StringComparer.Ordinal);
            foreach(var pin in join.Signature.Args)
            {
                var binding=map.GetProperty(pin.Name);
                if(!Shape(binding,"node")||StringAt(binding,"node") is not ("first" or "second"))return null;
                string source=StringAt(binding,"node")!;
                if((source=="first"?a:b).Signature.Return!=pin.Type)return null;
                sources.Add(pin.Name,source);
            }
            if(!sources.ContainsValue("first")||!sources.ContainsValue("second"))return null;
        }
        else
        {
            input=StringAt(steps[1],"input");
            if(input==null||!b.Signature.Args.Any(p=>p.Name==input&&p.Type==a.Signature.Return))return null;
        }
        var result=(join??b).Signature.Return;
        if(StringAt(request,"type")!=result)return null;
        var args=a.Signature.Args.Select((p,i)=>new Parameter(p.Type,"a"+i)).Concat(
            b.Signature.Args.Where(p=>p.Name!=input).Select((p,i)=>new Parameter(p.Type,"b"+i))).ToList();
        if(args.Count is <1 or >4)return null;
        return new(new FunctionSignature(args,result),"return value;",true,new(a,b,input,join,sources));
    }
}
