using Confectory.Headless.Legacy;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

// A binding borrows an already declared context provider. No receiver,
// code, pack metadata or project file is created by registration.
internal sealed record InputReceipt(string Input,string Type,string ActionId,string RequestId,string Function,string Provider,
    string Source,JsonElement Value,int CallNumber);
internal sealed record LinkedInputs(string Destination,NativeContextAction Full,InputReceipt[] Pins)
{
    // Pickers and display panels need provenance only. The execution binder
    // still uses exact private receipts, never the human-facing number.
    internal object[] Labels()=>Pins.Select(p=>(object)new{p.Input,p.Type,p.Function,p.Source,p.CallNumber}).ToArray();
}

internal sealed record HelperAction(string Owner,string Function,string Provider,string Signature,
    long Revision,string Target,NativeContextAction Declaration,bool Blueprint=false,string? PackVersion=null,string? PackBody=null,SelectedReferencePlan? References=null)
{
    internal string? SentenceProgram {get;init;}
    internal bool ExistingContext {get;init;}
    internal LinkedInputs? Linked {get;init;}
    internal bool WorkshopCopy {get;init;}
    internal bool SessionOnly=>WorkshopCopy||Linked!=null||ExistingContext||References!=null||SentenceProgram!=null;
    internal static object? ArraySpec(string type)=>ValueArrayContract.Supports(type)
        ?new{kind="values",elementType=type[..^2],ordered=true,duplicates=true,empty=true,required=true,
            limit=ValueArrayContract.Limit,contextBytes=16384,unit="whole-field",referenceItems=false}:null;
    internal static object Schema(string type)=>type switch
    {
        "bool"=>new{type="boolean"},
        "int"=>new{type="integer",minimum=int.MinValue,maximum=int.MaxValue},
        "string"=>new{type="string",maxLength=ValueArrayContract.StringLimit},
        _ when ValueArrayContract.Supports(type)=>new{type="array",items=Schema(type[..^2]),minItems=0,maxItems=ValueArrayContract.Limit},
        _=>throw new InvalidOperationException("Unsupported Action value")
    };
    public object Spec()=>new{Owner,Function,Provider,Signature,Revision,Target,PackVersion,PackBody,Declaration.Inputs,Declaration.ReturnType,Declaration.FrameMode,
        frameLifetime=Declaration.FrameMode==null?null:"One owner-approved invocation per request. Check status and termination. cooperative forwards stop via token. A stopped runner or discarded result does not prove provider cancellation.",
        referencePins=References?.Pins,referenceFields=References?.Fields,selection=References?.Selection,SessionOnly,ExistingContext,inputLinks=Linked?.Pins,SentenceProgram,
        inputSchema=new{type="object",properties=Declaration.Inputs.ToDictionary(i=>i.Name,i=>Schema(i.Type),StringComparer.Ordinal),
            required=Declaration.Inputs.Select(i=>i.Name).ToArray(),additionalProperties=false},
        outputSchema=Schema(Declaration.ReturnType),outputs=Declaration.Outputs,
        outputsSchema=new{type="object",properties=Declaration.Outputs.ToDictionary(p=>p.Name,p=>Schema(p.Type),StringComparer.Ordinal),
            required=Declaration.Outputs.Select(p=>p.Name).ToArray(),additionalProperties=false},effects=SentenceProgram!=null?"approved-context-provider":References!=null?"selected-provider-calls-with-possible-effects":Blueprint?"compiled-calls-with-possible-effects":Declaration.Outputs.Length>0?"typed-output-expressions":"single-return-expression",requiresHostApproval=true};
    public ContextInvocation Bind(JsonObject inputs)
    {
        if(inputs.Count!=Declaration.Inputs.Length||Declaration.Inputs.Any(i=>!inputs.ContainsKey(i.Name)))
            throw new InvalidDataException("Exact named inputs required");
        var callable=Declaration;
        if(Linked is {} map){
            // Supply only the proved values. Keep reference selection and
            // normalization inside the original destination binder.
            inputs=(JsonObject)inputs.DeepClone();
            foreach(var pin in map.Pins)inputs.Add(pin.Input,JsonValue.Create(pin.Value));
            callable=map.Full;
        }
        if(References!=null)return References.Bind(inputs);
        if(SentenceProgram!=null&&(inputs["program"] is not JsonValue program||!program.TryGetValue<string>(out var exact)||exact!=SentenceProgram))
            throw new InvalidDataException("Use the exact approved sentence program");
        var args=JsonSerializer.SerializeToElement(callable.Inputs.Select(i=>inputs[i.Name]).ToArray());
        return callable.Normalize(new(Owner,Owner,Function,Provider,Signature,args));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // Target-specific context calls may borrow a declared provider only if
    // every selectable implementation independently passes the expression
    // allowlist. This does not give the helper write access to those bodies.
    bool VariantContext(Role role,NativeContextAction action)
    {
        if(catalog.ContextMenu.BodyTargets.GetValueOrDefault(action.Provider) is not {Length:>1} targets||
            !targets.Contains("common")||catalog.Document(action.Provider,id=>ActiveEntry(role,id)) is not {} doc||
            doc.Provider!=action.Provider||doc.Implementation!=action.Provider||doc.Function!=action.Function||
            doc.Signature!=action.Signature||doc.Variants.Length!=targets.Length)return false;
        var signature=new Confectory.Core.FunctionSignature(action.Inputs.ToList(),action.ReturnType);
        return doc.Variants.All(v=>{
            var pin=new RevisionTarget(action.Provider,"body:"+v.Target);
            return targets.Contains(v.Target)&&v.SourceKind=="csharp"&&(v.Owner??action.Provider)==action.Provider&&
                McpTargetVisible(role,pin)&&MayWrite(new Session("",role),pin)&&
                journal.Get(pin).Value is {ValueKind:JsonValueKind.String} text&&McpFunctionExpression.Accepts(signature,text.GetString()!);
        });
    }
    internal sealed record ContextChoice(string Owner,string Function,string Provider,string Signature,long Revision);
    internal ContextChoice[] ContextChoices()
    {
        lock(gate)return EligibleContext(null).Select(a=>new ContextChoice(a.Owner,a.Function,a.Provider,a.Signature,journal.Revision)).Distinct().ToArray();
    }
    IEnumerable<NativeContextAction> EligibleContext(ContextChoice? only)
    {
        if(!McpAvailable||journal.IsUncertain||only!=null&&journal.Revision!=only.Revision)yield break;
        var role=McpRole();
        if(functions!=null&&(only==null||only.Owner==only.Function)){
            foreach(var (id,body) in functions.ActionCandidates(only?.Function)){
                if(journal.LatestWorker(body) is not {} receipt||
                   CurrentGameAction(id,receipt.Origin.Worker) is not {Supported:true,HasReferences:false} game||
                   game.Provider!=body||game.Owner!=id||game.Function!=id||
                   only!=null&&(only.Provider!=body||only.Signature!=game.Signature))continue;
                if(CurrentHomeTargets().Any(t=>ContextTarget(game,t)))yield return game;
            }
        }
        foreach(var row in InstalledProviders()){
            var a=row.Binary!.Action();
            if(only==null||only==new ContextChoice(a.Owner,a.Function,a.Provider,a.Signature,journal.Revision))yield return a;
        }
        if(only!=null&&only.Owner==only.Function)yield break;
        foreach(var a in ContextFunctions(role,null))
        {
            if(only!=null&&(a.Owner!=only.Owner||a.Function!=only.Function||a.Provider!=only.Provider||a.Signature!=only.Signature))continue;
            if(!a.Supported||a.HasReferences||a.FrameMode!=null||a.Outputs.Length!=0||
                a.ReturnType is not ("int" or "bool")||a.Inputs.Any(p=>p.Mode!=null||p.Type is not ("int" or "bool")))continue;
            var field=new RevisionTarget(a.Provider,"body:common");
            bool single=McpExpression(field) is {} rule&&rule.Proof.Function==a.Function&&
                a.Signature==rule.Signature.Format()&&a.Inputs.SequenceEqual(rule.Signature.Args)&&a.ReturnType==rule.Signature.Return&&
                journal.Contains(field)&&rule.Accepts(journal.Get(field).Value.GetString()!);
            if(!single&&!VariantContext(role,a)||
                !ContextFunctions(role,a.Owner).Any(b=>b.Supported&&b.Owner==a.Owner&&b.Function==a.Function&&b.Provider==a.Provider))continue;
            yield return a;
        }
    }
    internal bool ContextGraph(NativeContextAction a){
        lock(gate)return a.Owner==a.Function&&journal.Contains(new RevisionTarget(a.Provider,"$graph"));
    }
    bool ContextTarget(NativeContextAction a,string target)
    {
        if(a.Inputs.Any(i=>ValueArrayContract.Supports(i.Type))&&!ValueArrayContract.Target(target))return false;
        if(InstalledProviders().FirstOrDefault(p=>p.Binary!.Function==a.Function)?.Binary is {} binary)
            return binary.Target==target;
        if(!ContextGraph(a))return a.FrameMode==null;
        return OperatingSystem.IsLinux()&&target is ("linux" or "portable")&&
            (a.FrameMode==null||target=="linux"&&a.Outputs.Length>0);
    }
    internal NativeContextAction? LoanedContext(ContextChoice choice,string? target)
    {
        lock(gate){
            if(target!=null&&!CurrentHomeTargets().Contains(target,StringComparer.Ordinal))return null;
            var action=EligibleContext(choice).SingleOrDefault();
            return action!=null&&(target==null||ContextTarget(action,target))?action:null;
        }
    }

    internal HelperAction[] HelperActions(WorkerScalarProposal p,long revision,string target)
    {
        lock(gate)
        {
            if(!p.ExternalMcp||p.Group is not null||journal.IsUncertain||
                journal.Revision!=revision||!CurrentHomeTargets().Contains(target,StringComparer.Ordinal)||
                McpConfirmed(p)!=revision)return [];
            if(OperatingSystem.IsLinux()&&target is ("linux" or "portable")&&
               p.Native is {Kind:"composition-edit" or "widget-function"} edit&&CurrentGameAction(edit.Subject,p.Worker) is {} chain&&
               (chain.FrameMode==null||target=="linux"&&chain.Outputs.Length>0)&&
               (edit.Kind=="composition-edit"||edit.Changes.Length==5&&chain.Outputs.Length!=0))
                return [new(chain.Owner,chain.Function,chain.Provider,chain.Signature,revision,target,chain,true)];
            // This is a loan of an explicitly registered context function for a
            // reviewed display. A translation edit alone is never an execution grant.
            if(p.Native is {Kind:"language",Changes:[var display]}&&presentation.BoundSurface(display.Target)&&
               DisplayAccess(McpRole(),display.Target)&&display.Value.GetString() is {Length:>0} raw){
                using var data=JsonDocument.Parse(raw);
                string id=data.RootElement.GetProperty("sentence").GetString()!;
                var reader=McpRole();
                if(!LanguageVisible(reader,id))return [];
                var program=presentation.CompileSentence(id,t=>journal.Contains(t)?journal.Get(t).Value.GetString():
                    presentation.LanguageMetadata(t)?presentation.Value(t,journal).Value.GetString():null);
                if(program.Length>ValueArrayContract.StringLimit)return [];
                return ContextFunctions(reader,null).Where(a=>a.Supported&&a.Function=="Confectory.Language::Format"&&
                    a.Provider=="Confectory.Language::FormatBody"&&a.ReturnType=="string"&&
                    a.Inputs.Select(i=>i.Name).SequenceEqual(["program","requested","values"])&&
                    a.Inputs.All(i=>i.Type=="string"&&i.Mode==null)&&
                    catalog.ContextMenu.BodyTargets.TryGetValue(a.Provider,out var bodies)&&(bodies.Contains("common")||bodies.Contains(target))&&
                    ContextFunctions(reader,a.Owner).Any(b=>b.Supported&&b.Owner==a.Owner&&b.Function==a.Function&&b.Provider==a.Provider))
                    .Select(a=>new HelperAction(a.Owner,a.Function,a.Provider,a.Signature,revision,target,a){SentenceProgram=program}).ToArray();
            }
            if(p.Native is {Kind:"widget-call"} routes)
                return routes.Changes.Select(c=>CurrentPackAction(c.Target.ObjectId,p.Worker,target)).OfType<HelperAction>().ToArray();
            if(p.Native is {Panel:{} panel}&&functions!=null)
                return panel.Buttons.Select(b=>CurrentGameAction(functions.ContractTarget(b.Function).ObjectId,p.Worker))
                    .OfType<NativeContextAction>().Select(a=>new HelperAction(a.Owner,a.Function,a.Provider,a.Signature,revision,target,a)).ToArray();
            if((p.Native?.Site!=null||p.Native?.Binding!=null||p.Native is {Kind:"widget-function",Changes.Length:4} or {Adoption:not null} or {Kind:"expression-edit"})&&CurrentGameAction(p.Native.Subject,p.Worker) is {} self&&
               (!self.Inputs.Any(i=>ValueArrayContract.Supports(i.Type))||ValueArrayContract.Target(target)))
                return [new(self.Owner,self.Function,self.Provider,self.Signature,revision,target,self)];
            if(p.Delta.Projection is null)return [];
            var basis=p.Delta.Target;
            var field=new RevisionTarget(basis.Id,basis.Field);
            if(McpExpression(field) is not {} rule||rule.Proof!=basis.Source||Version(field)!=basis.Version+1||
                !JsonElement.DeepEquals(journal.Get(field).Value,p.Delta.After))return [];
            var role=McpRole();
            return ContextFunctions(role,null).Where(a=>a.Supported&&!a.HasReferences&&a.Provider==basis.Id&&
                a.Function==rule.Proof.Function&&a.Signature==rule.Signature.Format()&&
                a.Inputs.SequenceEqual(rule.Signature.Args)&&a.ReturnType==rule.Signature.Return&&
                ContextFunctions(role,a.Owner).Any(b=>b.Supported&&b.Owner==a.Owner&&b.Function==a.Function&&b.Provider==a.Provider))
                .Select(a=>new HelperAction(a.Owner,a.Function,a.Provider,a.Signature,revision,target,a)).ToArray();
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    sealed record ApprovedReceipt(long Revision,string Target,string Operation,string Status);
    sealed record Registration(string Id,string Client,string Task,WorkerScalarProposal? Proposal,HelperAction Tool,
        SavedTool? Saved=null,Func<bool>? Active=null)
    {
        public string? WorkshopKey {get;init;}
        public Registration[]? Roots {get;init;}
        public PanelOffer? PanelRequest;
        readonly CancellationTokenSource revoked=new();
        public CancellationToken Revoked=>revoked.Token;
        public bool Disconnected=>revoked.IsCancellationRequested;
        public void Disconnect()=>revoked.Cancel();
    }
    static void ForgetActions(Scope s,string client)
    {
        s.EditorChanges.Remove(client);s.PackTickets.Remove(client);
        if(s.Media.Remove(client,out var media))media.Clear();
        s.PairCodes.Remove(client);s.WiringOffers.Remove(client);
        foreach(var registration in s.Actions.Values.Where(r=>r.Client==client))
            registration.Disconnect();
        foreach(string task in s.Authors.Where(a=>a.Value==client).Select(a=>a.Key).ToArray())
            s.Authors.Remove(task);
        foreach(string key in s.ActionCalls.Keys.Where(k=>k.StartsWith(client+":",StringComparison.Ordinal)).ToArray())
            s.ActionCalls.Remove(key);
    }
    internal sealed record Outcome(string Status,JsonElement? Value=null);
    internal sealed class Invocation(string client,string id,string actionId,HelperAction tool,ContextInvocation context,Func<bool> current,CancellationToken grant,string? resultSource=null,string? identity=null,HelperReadout[]? readouts=null)
    {
        internal string Id=>id;
        internal string Client=>client;
        internal int? CallNumber{get;init;}
        internal ViewOrigin? ViewSource{get;init;}
        readonly CancellationTokenSource detached=new();
        internal void Detach()=>detached.Cancel();
        internal CancellationTokenSource? Watch(CancellationTokenSource job){
            // A revoked registration must also stop an in-flight synchronous runner.
            var watch=CancellationTokenSource.CreateLinkedTokenSource(grant,detached.Token);
            watch.Token.Register(static state=>((CancellationTokenSource)state!).Cancel(),job);
            return watch;
        }
        internal volatile string? Termination;
        internal string? SelectedBody;
        internal string ActionId=>actionId;
        // The authenticated registration client never comes from the tool arguments.
        internal string? ShelfKey=>identity;
        // Stable lookup coordinates only. Authorizing the invocation and
        // matching its current compilation inputs are separate requirements.
        internal string? PublicKey=>PublicIdentity(tool);
        internal static string? PublicIdentity(HelperAction tool)=>tool.Owner==tool.Function&&tool.References==null&&tool.SentenceProgram==null&&
            !tool.Declaration.HasReferences&&tool.PackVersion==null&&
            (tool.Blueprint||tool.ExistingContext&&tool.Declaration.Outputs.Length!=0)
            ?Confectory.Core.JsonData.Digest(new{tool.Function,tool.Provider,tool.Signature,tool.Target,tool.Declaration.FrameMode}):null;
        internal string UnitScope=>CacheScope(client,tool.Linked?.Destination??actionId,tool);
        internal static string CacheScope(string clientId,string registration,HelperAction definition)=>
            Confectory.Core.JsonData.Digest(new{clientId,registration,definition.Function,definition.Provider,definition.Signature,
            definition.Owner,definition.Target,definition.PackVersion,definition.PackBody,definition.Declaration.FrameMode});
        internal bool OutputsSubmitted;
        internal HelperAction Tool=>tool;
        internal ContextInvocation Context=>context;
        internal volatile Outcome Result=new("pending");
        internal bool Current=>current();
        internal void Check()
        {
            if(!Current)throw new InvalidOperationException("Action grant or confirmed revision changed");
        }
        internal void Complete(string status,JsonElement? value)
        {
            Result=new(status,status=="completed"?value:null);
        }
        JsonElement? displayed;
        internal JsonElement ReadResult(JsonNode? value)
        {
            if(value is null)throw new InvalidDataException("Missing typed result");
            static JsonElement Normalize(string type,JsonNode? item)=>ContextValueContract.Shape(type,[]).Normalize(
                JsonSerializer.SerializeToElement(item),[],false);
            var declaration=tool.Declaration;
            if(declaration.Outputs.Length==0)return Normalize(declaration.ReturnType,value);
            if(value is not JsonObject {Count:2} record||record["outputs"] is not JsonObject named||
                named.Count!=declaration.Outputs.Length||!record.ContainsKey("value"))
                throw new InvalidDataException("Missing or unexpected Action outputs");
            var primary=Normalize(declaration.ReturnType,record["value"]);
            var outputs=declaration.Outputs.ToDictionary(p=>p.Name,p=>Normalize(p.Type,named[p.Name]),StringComparer.Ordinal);
            // Never promote display ports to a writable result or to implicit input links.
            if(resultSource!=null){
                JsonElement Pick(string source)=>source=="$return"?primary:outputs[source];
                if(readouts!=null)displayed=JsonSerializer.SerializeToElement(readouts.Select(pin=>new{
                    source=pin.Source,label=pin.Label,type=pin.Type,value=Pick(pin.Source)}));
                return Pick(resultSource);
            }
            return JsonSerializer.SerializeToElement(new {value=primary,outputs});
        }
        internal object View(bool owner=false)
        {
            var outcome=Result;
            if(!Current&&!(Tool.Declaration.FrameMode==null&&owner&&outcome.Status=="completed"))outcome=new("stale");
            var scalar=outcome.Value;
            JsonElement? outputs=null;
            if(resultSource==null&&Tool.Declaration.Outputs.Length!=0&&scalar is {} bundle){
                scalar=bundle.GetProperty("value");outputs=bundle.GetProperty("outputs");
            }
            return new{requestId=Id,selectedBody=outcome.Status=="completed"?SelectedBody:null,CallNumber,ViewSource,ActionId,Tool.Owner,Tool.Function,Tool.Provider,Tool.Target,Tool.Revision,Tool.Signature,
                referenceFields=Tool.References?.Fields,inputLinks=Tool.Linked?.Labels(),inputs=(Tool.References?.Full??Tool.Linked?.Full??Tool.Declaration).Inputs.Select((p,i)=>new{p.Name,p.Type,value=Context.Args[i]}).ToArray(),
                returnType=resultSource==null?Tool.Declaration.ReturnType:Tool.Declaration.ResultType(resultSource),resultSource,outcome.Status,termination=Current?Termination:null,value=scalar,outputs,
                readouts=scalar!=null&&outcome.Status=="completed"&&Current?displayed:null};
        }
    }

    static HelperAction[] Options(Scope s,string client,string task)
    {
        if(!s.AllowActions||!s.Authors.TryGetValue(task,out var author)||client!=author||s.Rejected.Contains(task)||
            !s.Receipts.TryGetValue(task,out var receipt)||receipt.Status!="completed")return [];
        return s.State.HelperActions(s.Proposals[task],receipt.Revision,receipt.Target);
    }
    static bool Live(Scope s,Registration registration)
    {
        var t=registration.Tool;
        return !registration.Disconnected&&!s.Closed&&s.Expires>DateTimeOffset.UtcNow&&
            (registration.Proposal is {} proposal
                ?s.State.HelperActions(proposal,t.Revision,t.Target)
                  .Any(a=>a.Owner==t.Owner&&a.Provider==t.Provider&&a.Function==t.Function&&a.Signature==t.Signature&&a.PackVersion==t.PackVersion&&a.PackBody==t.PackBody)
                :registration.Active?.Invoke()==true&&s.State.ToolRevision==t.Revision);
    }
    static object Registered(Scope s,Registration r)=>new{actionId=r.Id,spec=r.Tool.Spec(),current=Live(s,r)};
    static Registration Require(Scope s,string client,string id)
    {
        if(!s.AllowActions||!s.Actions.TryGetValue(id,out var r)||r.Disconnected||r.Client!=client)throw new McpRefusal("operation_refused");
        return r;
    }
    static object ActionStatus(Scope s,string client,JsonObject args)
    {
        var registration=Require(s,client,Text(args,"actionId",32));
        if(args.ContainsKey("compareRequestId")){
            Shape(args,"scopeId","projectId","actionId","requestId","compareRequestId");
            Invocation Completed(string key){
                if(!s.Invocations.TryGetValue(Text(args,key,32),out var call)||call.Client!=client||
                    call.Result is not {Status:"completed",Value:not null}||call.SelectedBody==null||
                    !call.Current||!Live(s,Require(s,client,call.ActionId)))throw new McpRefusal("operation_refused");
                return call;
            }
            var left=Completed("requestId");var right=Completed("compareRequestId");
            if(left.ActionId!=registration.Id||left.Tool.Target==right.Tool.Target||
                left.Tool.Revision!=right.Tool.Revision||!ContextComparison.Same(left.Context,right.Context)||
                !JsonElement.DeepEquals(left.Context.Args,right.Context.Args))throw new McpRefusal("same_function_inputs_required");
            return new{left=left.View(),right=right.View(),equal=JsonElement.DeepEquals(left.Result.Value!.Value,right.Result.Value!.Value)};
        }
        if(args.ContainsKey("viewId"))return ViewContract(s,registration,args);
        if(args.ContainsKey("checkAddition"))return AdditionImpact(s,registration,args);
        Shape(args,"scopeId","projectId","actionId","requestId","example","preview");
        if(args.ContainsKey("preview")){
            if(args.ContainsKey("example")||args.ContainsKey("requestId")||args["preview"] is not JsonObject candidate||
               Text(candidate,"actionId",32)!=registration.Id||!Live(s,registration))
                throw new McpRefusal("operation_refused");
            return PreviewAction(s,registration,candidate);
        }
        if(args.ContainsKey("example")){
            if(args.ContainsKey("requestId")||!Live(s,registration))throw new McpRefusal("operation_refused");
            // This response deliberately excludes all UI state, including published inputs.
            try{
                return new{actionId=registration.Id,registration.Tool.Function,registration.Tool.Signature,registration.Tool.Revision,
                    bindings=s.State.EditorBindings(registration.Tool,Text(args,"example"))};
            }
            catch(InvalidOperationException){throw new McpRefusal("direct_view_unavailable");}
        }
        if(Optional(args,"requestId",32) is not {} request)return new{actionId=registration.Id,spec=registration.Tool.Spec(),current=Live(s,registration),
            chat=ChatStatus(s,registration),chatRequest=registration.PanelRequest?.State,
            preflight="workspace_changes(actionId, preview: exact action). For 2-8 destinations use stageOutputs.bindings on completed calls. Without a binding, requestChat asks the owner for one immutable panel. With a panel use requestMenu(actionId,viewId,label,binding,version,menuVersion) to propose a private Finder command.",

            outputProposal=registration.Tool.SessionOnly?null:new{operation="stageOutputs",source="approved headless requestId only, select $return or exact output name per direct field",reviewRequired=true},
            viewContract=new{operation="registerView",discover="workspace_changes(actionId, example) for typed field choices and control declarations without values",adapt="adaptView creates another session view on a different direct schema, same owner. Inspect workspace_changes(actionId,example), supply actionId, source viewId, new example and schema, links:[{port,field}] for every currently field-bound input, $result and any $caption. Preserve manual controls and result source. Not for pinned references. removeView takes actionId and viewId and only unregisters that session view.",update="For selected fields use rebindView with links:[{port,field}] and optional source on $result. Change readouts together when promoting a display port. For full replacement replaceViewId must match same action, schema and example. Reopen after update.",lifetime="session",input="bind field for confirmed direct property or omit for typed control",output="owner private draft only",schema=EditorSchema()},
            views=s.Editors.Values.Where(v=>v.ActionId==registration.Id).Select(v=>v.Describe(registration.Tool)).ToArray()};
        if(!s.Invocations.TryGetValue(request,out var item)||item.ActionId!=registration.Id)throw new McpRefusal("operation_refused");
        return item.View();
    }
    static object ContextRegistration(Scope s,string client,JsonObject args,bool register)
    {
        if(!s.AllowActions||s.Channel!=null||s.Context is not {} first)throw new McpRefusal("operation_refused");
        var allowed=s.Additional.Prepend(first);
        if(!register)
        {
            Shape(args,"scopeId","projectId","contextAction");
            if(args["contextAction"]?.GetValue<bool>()!=true)throw new McpRefusal("operation_refused");
            object Describe(TargetCollaborationProbe.ContextChoice c){
                var a=s.State.LoanedContext(c,null)??throw new McpRefusal("context_contract_changed");
                return new{c.Owner,c.Function,c.Provider,c.Signature,c.Revision,a.Inputs,a.ReturnType,a.Outputs,a.FrameMode,
                    blueprint=s.State.ContextGraph(a),
                    approvedTargets=s.Builds.Where(p=>p.Value.Revision==c.Revision&&p.Value.Status=="completed"&&s.State.LoanedContext(c,p.Key)!=null).Select(p=>p.Key).ToArray(),
                    operation="registerContext",sessionOnly=true,requiresHostApproval=true,
                    next="Choose an approved target or ask the owner to Build in this grant. Register the exact identity and revision, then inspect actionId for View and chat bindings."};
            }
            return s.Additional.Length==0?Describe(first):new{choices=allowed.Select(Describe).ToArray()};
        }
        Shape(args,"operation","owner","function","provider","signature","revision","target");
        var pick=allowed.SingleOrDefault(c=>c.Owner==Text(args,"owner")&&c.Function==Text(args,"function")&&
            c.Provider==Text(args,"provider")&&c.Signature==Text(args,"signature",2048))??throw new McpRefusal("current_approved_context_required");
        string target=Text(args,"target",16);
        bool Built()=>s.Builds.TryGetValue(target,out var build)&&build.Revision==pick.Revision&&build.Status=="completed";
        if(pick.Revision!=args["revision"]?.GetValue<long>()||
           !Built()||s.State.LoanedContext(pick,target) is not {} declaration)throw new McpRefusal("current_approved_context_required");
        // Exact immutable owner choices per grant. No borrowed proposal, shelf
        // proof, prior receipts or invocation authority.
        var existing=s.Actions.Values.FirstOrDefault(r=>r.Client==client&&!r.Tool.WorkshopCopy&&r.Tool.ExistingContext&&r.Tool.Linked==null&&r.Tool.Owner==pick.Owner&&
            r.Tool.Function==pick.Function&&r.Tool.Provider==pick.Provider&&r.Tool.Signature==pick.Signature&&r.Tool.Target==target&&Live(s,r));
        if(existing!=null)return Registered(s,existing);
        var tool=new HelperAction(pick.Owner,pick.Function,pick.Provider,pick.Signature,pick.Revision,target,declaration,s.State.ContextGraph(declaration)){ExistingContext=true};
        bool Current()=>!s.Closed&&s.AllowActions&&s.Channel==null&&Built()&&s.State.LoanedContext(pick,target)!=null;
        var created=new Registration(Guid.NewGuid().ToString("N"),client,"context",null,tool,Active:Current);
        s.Actions.Add(created.Id,created);
        return Registered(s,created);
    }

    static object StageAction(Scope s,string call,string fingerprint,JsonObject args)
    {
        Shape(args,"scopeId","projectId","action");
        if(!s.AllowActions||args["action"] is not JsonObject action||s.Calls.ContainsKey(call))throw new McpRefusal("operation_refused");
        if(s.ActionCalls.TryGetValue(call,out var prior))
            return prior.Fingerprint==fingerprint?prior.Reply:throw new McpRefusal("operation_refused");
        if(s.ActionCalls.Count>=48)throw new McpRefusal("operation_refused");
        string client=call[..32];
        object reply;
        switch(Text(action,"operation",16))
        {
            case "linkInputs":reply=ConnectResults(s,client,action,false);break;
            case "registerContext":reply=ContextRegistration(s,client,action,true);break;
            case "registerRefs":reply=SelectedReferences(s,client,action,true);break;
            case "requestPair":
                Shape(action,"operation");
                if(!s.PairCodes.TryGetValue(client,out var code))
                    s.PairCodes.Add(client,code=Guid.NewGuid().ToString("N"));
                reply=new{pairCode=code};break;
            case "register":
                Shape(action,"operation","task","revision","target","owner","function","provider","packVersion","signature");
                string task=Text(action,"task",64);
                var tool=Options(s,client,task).SingleOrDefault(a=>a.Revision==action["revision"]?.GetValue<long>()&&
                    a.Target==Text(action,"target",16)&&a.Owner==Text(action,"owner")&&
                    a.Function==Text(action,"function")&&a.Provider==Text(action,"provider"))
                    ??throw new McpRefusal("operation_refused");
                if(tool.PackVersion!=null
                    ?Text(action,"packVersion",80)!=tool.PackVersion||Text(action,"signature")!=tool.Signature
                    :action.ContainsKey("packVersion")||action.ContainsKey("signature"))
                    throw new McpRefusal("operation_refused");
                var registration=s.Actions.Values.FirstOrDefault(r=>r.Client==client&&r.Task==task&&r.Tool.Owner==tool.Owner&&r.Tool.Target==tool.Target);
                if(registration is null)
                {
                    registration=new(Guid.NewGuid().ToString("N"),client,task,s.Proposals[task],tool);
                    s.Actions.Add(registration.Id,registration);
                }
                reply=Registered(s,registration);break;
            case "requestWorkshop":reply=RequestWorkshop(s,client,action);break;
            case "useWorkshop":reply=UseWorkshop(s,client,action);break;
            case "requestMenu":reply=RequestMenu(s,client,action);break;
            case "requestChat":reply=RequestPanel(s,client,action);break;
            case "setChat":
            case "removeChat":
                reply=ChangeChat(s,client,action);break;
            case "rebindView":reply=RebindEditor(s,client,action);break;
            case "adaptView":reply=AdaptEditor(s,client,action);break;
            case "removeView":reply=RemoveEditor(s,client,action);break;
            case "registerView":
                reply=RegisterEditor(s,client,action);break;
            case "stageOutputs":reply=StageOutputs(s,client,action);break;
            case "invokeView":
            case "invoke":
                var r=Require(s,client,Text(action,"actionId",32));
                var (context,origin)=PlanInvocation(s,r,action);
                var item=new Invocation(r.Client,Guid.NewGuid().ToString("N"),r.Id,r.Tool,context,()=>Live(s,r),r.Revoked,identity:ShelfIdentity(s,r)){
                    // The scope retains all requests until it closes. Count this
                    // client's submissions under the gate, including rejections.
                    ViewSource=origin,CallNumber=1+s.Invocations.Values.Count(i=>i.Client==client)};
                s.Invocations.Add(item.Id,item);
                reply=item.View();break;
            default:throw new McpRefusal("operation_refused");
        }
        s.ActionCalls.Add(call,(fingerprint,reply));
        return reply;
    }
    // Only a Home owner can forward the immutable request to the normal
    // context pipeline. The host must still approve its exact snapshot.
    internal IResult Decide(string project,string id,bool accept,Func<Invocation,IResult> submit)
    {
        lock(gate)
        {
            Expire();
            if(disposed||scope is not {AllowActions:true} s||project!=s.Project||
                !s.Invocations.TryGetValue(id,out var item)||item.Result.Status!="pending"||!item.Current)
                return Results.Conflict();
            if(!accept){item.Result=new("rejected");return Results.Json(new{rejected=true});}
            return submit(item);
        }
    }
    static void OfferActions(List<JsonObject> list,bool context)
    {
        var status=list.Single(t=>t["name"]!.GetValue<string>()=="workspace_changes");
        status["description"]+=" For your confirmed task see actionOptions after a successful approved build. Query actionId for its signature or actionId+example for controls and compatible field IDs, or actionId+requestId for typed invocation status and value.";
        var filters=status["parameters"]!["properties"]!;
        filters["compareRequestId"]=String(32);
        status["description"]+=" For two of your completed typed calls use actionId and requestId of the first plus compareRequestId of the second. Same inputs, provider, selection and revision, different approved targets. Returns selectedBody and value per call, plus equal. Does not start a job.";
        if(context){
            filters["contextAction"]=new JsonObject{["const"]=true};
            status["description"]+=" contextAction:true returns one public contract or choices[] selected by the Home owner, including named outputs and approved targets. Use workspace_stage action registerContext. No edit or task required. Approval per call.";
        }
        filters["referenceOwner"]=String(512);
        JsonObject Selection()=>new(){["type"]="array",["items"]=String(512),["minItems"]=1,["maxItems"]=32,["uniqueItems"]=true};
        filters["selection"]=Selection();filters["revision"]=new JsonObject{["type"]="integer"};filters["target"]=String(16);
        status["description"]+=" After an approved build use referenceOwner, selection (exact IDs including owner), revision and target together to discover session-only registerRefs. For stored lists read the referenceOwner field first. Bind explicit $reference providers per distinct ID via $collection or pin by hand. Never send handles.";
        filters["collectionInput"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
            ["required"]=new JsonArray("function","input","field","version"),["properties"]=new JsonObject{
                ["function"]=String(512),["input"]=String(128),["listOwner"]=String(512),["field"]=String(128),
                ["version"]=new JsonObject{["type"]="integer",["minimum"]=0}}};
        status["description"]+=" Add collectionInput={function,input,field,version} for one reference-array port to see supplier choices by selected member and position. When another selected object owns the field, specify its listOwner in both collectionInput and $collection. Does not bind or invoke.";
        filters["pairCode"]=String(32);
        status["description"]+=" With pairCode alone, discover only tools explicitly restored for this client and the static wiring plan explicitly shared by its owner. The plan has zero-based call positions and named ports, no prior arguments or results.";
        filters["checkAddition"]=AdditionShape();
        status["description"]+=" With actionId and example add checkAddition={name,type,value} for indexed project + own binding impact at that Action revision. Preview rebindView before changing only selected fields.";
        filters["preview"]=new JsonObject{["type"]="object",["description"]="For stageOutputs.bindings omit every requestId to check signatures and permissions before execution. Otherwise submit the exact workspace_stage action for registerView, adaptView, rebindView, removeView, requestWorkshop, requestMenu, requestChat, setChat, removeChat, invoke, invokeView or stageOutputs. Validation only. No grant, invocation or project writes."};
        filters["query"]=String(128);
        filters["startAt"]=new JsonObject{["type"]="integer",["minimum"]=0};
        status["description"]+=" Start from workspace_list(objectName). With example=object ID alone find compatible own Views, templates, Actions and approved registrations. Optional query (pack, function, port or title), target, startAt. workshop[] lists shared declarations for this grant. Send its registration unchanged for a private Action, editable View and optional chatProposal. To offer your own direct editor preview then stage requestWorkshop(actionId,viewId,label). Only the owner selects who may use it.";
        filters["viewId"]=String(32);
        status["description"]+=" With actionId, viewId and example=exact object ID, obtain the invokeView action template, confirmed field versions and manual input schemas without values.";
        filters["example"]=String(512);filters["actionId"]=String(32);filters["requestId"]=String(32);
        var stage=list.Single(t=>t["name"]!.GetValue<string>()=="workspace_stage");
        stage["description"]+=" Use invokeView with the returned action template from workspace_changes(actionId,viewId,example). Fill only manual inputs. Confirmed field inputs are read by version. Same approvals and headless results as invoke. Never reads browser drafts or writes fields.";
        stage["description"]+=" Use linkInputs with destination actionId and links[{input,actionId,requestId,source}] from your completed approved headless calls at the same target and revision. Select an exact output name or $return. Creates a new session action with the remaining inputs. No automatic calls. Use that actionId with invoke, registerView or chat.";
        stage["description"]+=" Or send action instead of changes. Register one offered task binding, then invoke with exact named inputs per inputSchema. Invocation queues a request only. Owner and host approval required. registerView binds a tool to a direct object schema. Read workspace_changes(actionId) for the contract. For external pack options after an approved button rebind, supply the exact packVersion and signature on register. The button owner identifies the grant only. Calls use explicit inputs, never the screen state. One control per input, field for confirmed object property or omit for local input. At least one property. Optional caption is a string field. View is session-only, not an execution grant. After a reviewed same-contract body change and approved build, register the new Action. Only Home can review and refresh an existing saved implementation before fresh pairing. No automatic grant or transfer of private settings. Use requestChat without binding/version to ask for one fixed panel. When the owner instead pairs this Action for ongoing edits in Helper chat, workspace_changes(actionId).chat gives binding and version for setChat or removeChat. Use integer for int, choice or toggle for bool and the declared array type for ordered value inputs. Only explicitly published controls and results are readable, never messages. For a multi-output tool, pass resultSource on registerView and setChat: an exact spec.outputs name or $return. output is the destination object field. Optional readouts [{source,label}] on registerView, requestChat or setChat display distinct other result ports in order from the same approved invocation without extra writes or calls. Headless calls receive value and named outputs together. callNumber labels a request only within this client and session. Use the exact completed requestId for linkInputs. For a completed headless request, stageOutputs maps explicit source names ($return or named output) to object fields by id, schema and current field versions for one owner review. Never re-executes.";
        stage["description"]+=" rebindView uses actionId, current viewId, links:[{port,field}]. Select exact free input names on the new variant, $result (field and optional source=exact output name or $return) or $caption. Optional readouts:[{source,label}] replaces all extra displays in order ([] clears, omitted keeps). Use field:null to release an input to manual entry (keep a confirmed field). inputActionId switches the entire completed result set to an existing linkInputs variant or back to its exact destination. Freed pins default to manual. Use links:[] for display or variant edits. Optional also:[{actionId,viewId,links,readouts?}] updates up to 7 more distinct views on the same client, target and revision atomically. Session only. requestPair returns a session pairCode. Give it to the owner for manual reconnection in their Helper's personal tools after a fresh approved build. No library listing or disk writes.";
        stage["description"]+=" With a live chat panel, requestMenu proposes a session-only Finder command. Use actionId, one viewId of that same Action, label and current chat.binding, version and menuVersion from workspace_changes(actionId). Inspect chat.proposedMenu and chat.menu. Each edit needs owner approval. Opens typed controls only.";
        var schema=stage["parameters"]!;
        schema["required"]=new JsonArray("scopeId","projectId");
        schema["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("changes")},new JsonObject{["required"]=new JsonArray("action")});
        JsonObject Choice(string operation,JsonObject fields)
        {
            fields["operation"]=new JsonObject{["const"]=operation};
            return new(){["type"]="object",["properties"]=fields,["additionalProperties"]=false,
                ["required"]=new JsonArray(fields.Where(f=>f.Key is not ("caption" or "resultSource" or "readouts" or "packVersion" or "replaceViewId" or "also")&&(f.Key!="signature"||operation is "registerRefs" or "registerContext")).Select(f=>(JsonNode?)JsonValue.Create(f.Key)).ToArray())};
        }
        schema["properties"]!["action"]=new JsonObject{["oneOf"]=new JsonArray(
            Choice("requestPair",new JsonObject()),
            Choice("linkInputs",new(){["actionId"]=String(32),["links"]=new JsonObject{["type"]="array",["minItems"]=1,
                ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                    ["required"]=new JsonArray("input","actionId","requestId","source"),
                    ["properties"]=new JsonObject{["input"]=String(128),["actionId"]=String(32),["requestId"]=String(32),["source"]=String(128)}}}}),
            Choice("registerRefs",new(){["referenceOwner"]=String(512),["selection"]=Selection(),["revision"]=new JsonObject{["type"]="integer"},
                ["target"]=String(16),["function"]=String(512),["provider"]=String(512),["signature"]=String(2048),["pins"]=new JsonObject{["type"]="object"}}),
            Choice("register",new(){["task"]=String(64),["revision"]=new JsonObject{["type"]="integer"},["target"]=String(16),
                ["owner"]=String(512),["function"]=String(512),["provider"]=String(512),["packVersion"]=String(80),["signature"]=String(512)}),
            Choice("registerView",EditorSchema()),Choice("rebindView",RebindSchema()),
            Choice("adaptView",AdaptSchema()),Choice("removeView",new(){["actionId"]=String(32),["viewId"]=String(32)}),
            Choice("requestWorkshop",WorkshopSchema()),
            Choice("requestWorkshop",new(){["actionId"]=String(32),["projectView"]=String(512)}),
            Choice("useWorkshop",new(){["key"]=String(32),["example"]=String(512),["revision"]=new JsonObject{["type"]="integer"}}),
            Choice("requestMenu",MenuSchema()),Choice("requestChat",PanelRequestSchema()),Choice("setChat",ChatSchema(true)),Choice("removeChat",ChatSchema(false)),
            Choice("stageOutputs",new(){["actionId"]=String(32),["requestId"]=String(32),["id"]=String(512),
                ["schema"]=String(512),["fields"]=FieldArray(true)}),
            Choice("stageOutputs",new(){["actionId"]=String(32),["bindings"]=ResultBindings()}),
            Choice("invokeView",new(){["actionId"]=String(32),["viewId"]=String(32),["objectId"]=String(512),
                ["revision"]=new JsonObject{["type"]="integer",["minimum"]=0},
                ["versions"]=new JsonObject{["type"]="object",["additionalProperties"]=new JsonObject{["type"]="integer",["minimum"]=0}},
                ["inputs"]=new JsonObject{["type"]="object"}}),
            Choice("invoke",new(){["actionId"]=String(32),["inputs"]=new JsonObject{["type"]="object"}}))};
        if(context)schema["properties"]!["action"]!["oneOf"]!.AsArray().Add(Choice("registerContext",new(){
            ["owner"]=String(512),["function"]=String(512),["provider"]=String(512),["signature"]=String(2048),
            ["revision"]=new JsonObject{["type"]="integer"},["target"]=String(16)}));
    }
}
