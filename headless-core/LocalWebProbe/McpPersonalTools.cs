using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

// Private declarations, never credentials, calls, arguments, message history or source.
// The worker ID points at an already reviewed project journal entry.
internal sealed record ToolProof(string Worker,string Owner,string Provider,string Function,string Signature,string Target,
    string ReturnType,string ContractHash,string ImplementationHash,string BodyHash,string Baseline,
    string PackVersions,string TargetId);

internal sealed partial class TargetCollaborationProbe
{
    internal (ToolProof Proof,HelperAction Tool) WiringProof(ContextChoice choice,string target)
    {
        lock(gate){
            if(journal.Revision==choice.Revision&&InstalledProvider(choice.Function,target) is {Binary:{} binary} registration&&
               choice.Owner==binary.Function&&choice.Provider==binary.Provider&&choice.Signature==binary.Signature.Format()){
                var approved=new ToolProof("",choice.Owner,choice.Provider,choice.Function,choice.Signature,target,
                    binary.Closure.ReturnType,binary.Contract,registration.Snapshot.Digest,binary.Closure.Id,homeApproval!,
                    binary.Namespace+"@"+binary.Version,binary.TargetId);
                return (approved,new(choice.Owner,choice.Function,choice.Provider,choice.Signature,choice.Revision,
                    target,binary.Action()){ExistingContext=true});
            }
            if(journal.Revision!=choice.Revision||journal.LatestWorker(choice.Provider) is not {} receipt)
                throw new InvalidOperationException("Reviewed provider required");
            var (proof,tool)=ResolveTool(receipt.Origin.Worker,choice.Owner,choice.Provider,choice.Function,target);
            if(tool.Signature!=choice.Signature||tool.Revision!=choice.Revision)
                throw new InvalidOperationException("Provider changed");
            return (proof,tool);
        }
    }
    internal long ToolRevision {get{lock(gate)return journal.IsUncertain?-1:journal.Revision;}}

    internal (ToolProof Proof,HelperAction Tool) ResolveTool(string worker,string owner,string provider,string function,string target)
    {
        lock(gate)
        {
            var field=new RevisionTarget(provider,"body:common");
            if(owner!=function&&CurrentPackAction(owner,worker,target) is {} external&&
                external.Function==function&&external.Provider==provider&&HomeSettings(null) is {} project)
            {
                var dependencies=string.Join(", ",project.Packs.Where(p=>p.Registered&&p.Required)
                    .OrderBy(p=>p.Namespace,StringComparer.Ordinal).Select(p=>p.Namespace+"@"+p.Version));
                // Match the journal encoding even when MCP supplied unescaped JSON.
                var route=JsonSerializer.Serialize(journal.Get(new(owner,"Action")).Value);
                var packProof=new ToolProof(worker,owner,provider,function,external.Signature,target,external.Declaration.ReturnType,
                    WorkerSourceRecipe.Hash(external.Signature),WorkerSourceRecipe.Hash(provider),
                    WorkerSourceRecipe.Hash(route+"|"+external.PackBody),homeApproval!,
                    project.Namespace+"@"+project.Version+" "+dependencies+" "+function+"@"+external.PackVersion,
                    project.Targets.Single(t=>t.Enabled&&t.Name==target).Id);
                return (packProof,external);
            }
            // Recheck the reviewed graph and all current suppliers. The shelf
            // proof alone is never an executable lease.
            if(owner==function&&OperatingSystem.IsLinux()&&target is ("linux" or "portable")&&
                CurrentGameAction(function,worker) is {Outputs.Length:>0} chain&&(chain.FrameMode==null||target=="linux")&&chain.Provider==provider&&journal.Contains(new(provider,"$graph"))&&
                CurrentHomeTargets().Contains(target,StringComparer.Ordinal)&&HomeSettings(null) is {} config)
            {
                var versionsKey=string.Join(", ",config.Packs.Where(p=>p.Registered&&p.Required&&!catalog.ViewSettings.PresentationOnly(p.Namespace))
                    .OrderBy(p=>p.Namespace,StringComparer.Ordinal).Select(p=>p.Namespace+"@"+p.Version));
                var graph=new RevisionTarget(provider,"$graph");
                var approved=new ToolProof(worker,owner,provider,function,chain.Signature,target,chain.ReturnType,
                    WorkerSourceRecipe.Hash(chain.Signature),WorkerSourceRecipe.Hash(provider),
                    WorkerSourceRecipe.Hash(journal.Get(graph).Value.GetString()!),homeApproval!,
                    config.Namespace+"@"+config.Version+" "+versionsKey,config.Targets.Single(t=>t.Enabled&&t.Name==target).Id);
                return (approved,new(owner,function,provider,chain.Signature,journal.Revision,target,chain,true));
            }
            if(owner==function&&journal.Contains(field)&&CurrentGameAction(function,worker) is {} self&&self.Provider==provider&&
                CurrentHomeTargets().Contains(target,StringComparer.Ordinal)&&HomeSettings(null) is {} home)
            {
                var created=new ToolProof(worker,owner,provider,function,self.Signature,target,self.ReturnType,
                    WorkerSourceRecipe.Hash(self.Signature),WorkerSourceRecipe.Hash(provider),
                    WorkerSourceRecipe.Hash(journal.Get(field).Value.GetString()!),homeApproval!,home.Namespace+"@"+home.Version,
                    home.Targets.Single(t=>t.Enabled&&t.Name==target).Id);
                return (created,new(owner,function,provider,self.Signature,journal.Revision,target,self));
            }
            if(journal.FindWorker(worker) is not {WorkerOrigin:{Helper:"local-mcp",Projection:not null},Changes:[var change]}||
                change.Target!=field||McpExpression(field) is not {} rule||rule.Proof.Function!=function||
                Version(field)!=change.BaseVersion+1||!JsonElement.DeepEquals(journal.Get(field).Value,change.Value)||
                change.Value.GetString() is not {} body||!rule.Accepts(body)||!CurrentHomeTargets().Contains(target,StringComparer.Ordinal)||
                HomeSettings(null) is not {} settings)
                throw new InvalidOperationException("Confirmed helper implementation unavailable");
            var role=McpRole();
            var exact=ContextFunctions(role,owner).Single(a=>a.Supported&&!a.HasReferences&&a.Owner==owner&&a.Function==function&&
                a.Provider==provider&&a.Signature==rule.Signature.Format()&&a.Inputs.SequenceEqual(rule.Signature.Args)&&
                a.ReturnType==rule.Signature.Return);
            if(!ContextFunctions(role,null).Any(a=>a.Supported&&!a.HasReferences&&a.Owner==owner&&a.Function==function&&
                a.Provider==provider&&a.Signature==exact.Signature))throw new InvalidOperationException("Action no longer exposed");
            var versions=new[]{owner,provider,function}.Select(id=>id.Split("::")[0]).Distinct(StringComparer.Ordinal)
                .Order(StringComparer.Ordinal).Select(ns=>ns+"@"+(ns==settings.Namespace?settings.Version:
                    settings.Packs.Single(p=>p.Namespace==ns&&p.Registered&&p.Required).Version));
            var proof=new ToolProof(worker,owner,provider,function,exact.Signature,target,exact.ReturnType,rule.Proof.ContractHash,
                rule.Proof.ImplementationHash,WorkerSourceRecipe.Hash(body),homeApproval!,string.Join(", ",versions),
                settings.Targets.Single(t=>t.Enabled&&t.Name==target).Id);
            return (proof,new(owner,function,provider,exact.Signature,journal.Revision,target,exact));
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    sealed record ObjectTemplate(string Title,string Layout,string Button,string Example,string Schema,
        string Output,string? Caption,HelperControl[] Controls,string? ResultSource=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        HelperReadout[]? Readouts=null);
    sealed record SavedTool(string Id,string Name,ToolProof Proof,ObjectTemplate? Editor,ChatPanel? Chat,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        Wiring? Wiring=null);
    // A source is a call position, not a saved receipt. Multiple ports of one
    // call share a position. Two calls of the same function remain distinct.
    sealed record PortLink(int Call,string Source,string Type,string Input);
    sealed record Wiring(ToolProof[] Calls,PortLink[] Ports);
    sealed record OfferedWiring(string Owner,string Actor,string Instance,SavedTool Row,long Revision,Func<bool> Permitted);
    static bool WellFormed(SavedTool item)
    {
        if(item.Wiring is not {} wire)return true;
        return wire is {Calls.Length:>0,Ports.Length:>0}&&wire.Calls.Length<=wire.Ports.Length&&
            wire.Calls.All(p=>p!=null&&p.Target==item.Proof.Target&&p.Baseline==item.Proof.Baseline)&&
            wire.Ports.All(p=>p is {Input.Length:>0,Source.Length:>0,Type.Length:>0})&&
            wire.Ports.DistinctBy(p=>p.Input).Count()==wire.Ports.Length&&
            wire.Ports.Select(p=>p.Call).Distinct().SequenceEqual(Enumerable.Range(0,wire.Calls.Length));
    }
    static object Endpoint(ToolProof p)=>new{p.Owner,p.Function,p.Provider,p.Signature,p.Target};
    static object? Routes(Wiring? wire)=>wire==null?null:new{calls=wire.Calls.Select(Endpoint).ToArray(),wire.Ports};
    static bool SameWire(Wiring? a,Wiring? b)=>a==null?b==null:
        b!=null&&a.Calls.SequenceEqual(b.Calls)&&a.Ports.SequenceEqual(b.Ports);

    // Require a current explicit loan. A proof in the private shelf confers
    // neither project visibility nor a Build or invocation approval.
    static (ToolProof Proof,HelperAction Tool) VerifyEndpoint(Scope s,string owner,string function,string provider,string signature,string target,long revision)
    {
        var pick=new TargetCollaborationProbe.ContextChoice(owner,function,provider,signature,revision);
        if(!s.AllowActions||s.Channel!=null||s.Closed||s.Expires<=DateTimeOffset.UtcNow||
           s.Context!=pick&&!s.Additional.Contains(pick)||
           !s.Builds.TryGetValue(target,out var build)||build.Status!="completed"||build.Revision!=revision||
           s.State.LoanedContext(pick,target)==null)throw new InvalidOperationException("Approve each current function and build first");
        return s.State.WiringProof(pick,target);
    }
    static bool Authorized(Scope s,OfferedWiring offer)
    {
        if(!offer.Permitted()||s.State.ToolRevision!=offer.Revision||offer.Row.Wiring is not {} wire)return false;
        try{
            var verified=new Dictionary<ToolProof,HelperAction>();
            foreach(var p in wire.Calls.Prepend(offer.Row.Proof).Distinct()){
                var (proof,tool)=VerifyEndpoint(s,p.Owner,p.Function,p.Provider,p.Signature,p.Target,offer.Revision);
                if(proof!=p)return false;
                verified.Add(p,tool);
            }
            var inputs=verified[offer.Row.Proof].Declaration.Inputs;
            return wire.Ports.All(pin=>inputs.Any(i=>i.Mode==null&&i.Name==pin.Input&&i.Type==pin.Type)&&
                verified[wire.Calls[pin.Call]].Declaration.ResultType(pin.Source)==pin.Type);
        }catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or ArgumentException or JsonException){return false;}
    }
    static (ToolProof Destination,Wiring Layout)? DescribeWiring(Scope s,Registration? registration)
    {
        if(registration?.Tool.Linked is not {} map||registration.Roots?.Any(r=>r.Tool.WorkshopCopy)==true||!Live(s,registration))return null;
        var client=registration.Client;
        ToolProof Prove(string id){
            var r=Require(s,client,id);
            var t=r.Tool;
            if(!Live(s,r)||!t.ExistingContext||t.Linked!=null||t.References!=null||t.SentenceProgram!=null||
               t.Target!=registration.Tool.Target||t.Revision!=registration.Tool.Revision)
                throw new InvalidOperationException("Use individually authorized public functions");
            return VerifyEndpoint(s,t.Owner,t.Function,t.Provider,t.Signature,t.Target,t.Revision).Proof;
        }
        try{
            var calls=map.Pins.DistinctBy(p=>p.RequestId).ToArray();
            var ports=map.Pins.Select(pin=>new PortLink(Array.FindIndex(calls,c=>c.RequestId==pin.RequestId),
                pin.Source,pin.Type,pin.Input)).ToArray();
            return (Prove(map.Destination),new(calls.Select(pin=>Prove(pin.ActionId)).ToArray(),ports));
        }catch(Exception e) when(e is McpRefusal or InvalidOperationException or InvalidDataException or KeyNotFoundException or ArgumentException or JsonException){return null;}
    }
    static string PairClient(Scope s,ChatRequest req)=>
        req.PairCode is {Length:32}&&s.PairCodes.SingleOrDefault(x=>x.Value==req.PairCode).Key is {} client
        ?client:throw new InvalidOperationException("Fresh client pairing required");

    static bool Matches(Scope s,Registration r,string client,SavedTool row)=>
        r.Client==client&&r.Saved==null&&r.PanelRequest is not {State:"pending"}&&
        !s.Chats.Values.Any(b=>b.Action==r)&&DescribeWiring(s,r) is {} current&&
        current.Destination==row.Proof&&SameWire(current.Layout,row.Wiring);
    static void RequireOffer(Scope s,string client,string owner,string actor,string instance,SavedTool row)
    {
        if(!s.WiringOffers.TryGetValue(client,out var offer)||offer.Owner!=owner||offer.Actor!=actor||
           offer.Instance!=instance||JsonData.Digest(offer.Row)!=JsonData.Digest(row)||!Authorized(s,offer))
            throw new InvalidOperationException("Authorize the current declaration again");
    }
    static object? PairedWiring(Scope s,string client)
    {
        if(!s.WiringOffers.TryGetValue(client,out var offer)||!Authorized(s,offer))return null;
        var row=offer.Row;
        return new{offer.Revision,destination=Endpoint(row.Proof),routes=Routes(row.Wiring),
            next="Use registerContext for matching contracts. Invoke each calls[] entry separately with fresh inputs. Link the new requestIds by zero-based call using linkInputs. The owner selects the resulting action in Home."};
    }

    sealed record Shelf(long Version,SavedTool[] Items);

    // Same private writer lease/baseline and optimistic commit model as Home cards.
    // A single bounded array makes replacing a bundle atomic across both Views.
    static readonly RevisionTarget ShelfKey=new("personal","tools");
    static bool ValidShelf(RevisionTarget key,JsonElement value)
    {
        if(key!=ShelfKey||value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>16)return false;
        var tools=value.Deserialize<SavedTool[]>(Web)!;
        return tools.All(t=>t is {Name.Length:>0 and <=64,Proof:not null}&&Guid.TryParseExact(t.Id,"N",out _)&&
            t.Editor is null or {Controls.Length:>=1 and <=8}&&(t.Chat is null or {Controls.Length:>=1 and <=8}||t.Wiring!=null&&t.Chat is {Controls.Length:0})&&WellFormed(t))&&
            tools.DistinctBy(t=>t.Id).Count()==tools.Length&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(tools,Web));
    }

    Shelf ShelfAccess(string owner,Func<Shelf,SavedTool[]>? update=null)
    {
        PrivateDirectory(instances,false);
        string root=Path.Combine(instances,"tools-v1-"+owner);
        bool create=!Directory.Exists(root)&&!File.Exists(root)&&new DirectoryInfo(root).LinkTarget is null;
        var empty=new Shelf(0,[]);
        if(create&&update is null)return empty;
        // Validate a first save before creating its private directory.
        var first=create?update!(empty):null;
        using var dir=TargetJournalDirectory.Open(root,create);
        var marker=JsonSerializer.SerializeToUtf8Bytes(new{schema=1,purpose="personal-helper-tools",owner},Web);
        var (bytes,verify)=dir.OpenBaseline(create?marker:null);
        if(!bytes.AsSpan().SequenceEqual(marker))throw new InvalidDataException("Private tool namespace changed");
        using var file=dir.OpenJournal(create);
        if(file.Length>16*1024*1024)throw new InvalidDataException("Private tool journal too large");
        var journal=new RevisionJournal(file,create,"personal-helper-tools-v1/"+owner,
            new Dictionary<RevisionTarget,RevisionValue>{{ShelfKey,new(0,JsonSerializer.SerializeToElement(empty.Items,Web))}},
            ValidShelf,()=>{dir.VerifyJournal(file);verify();},recoverIncompleteTail:false,
            validateCommit:(c,_)=>c.Author=="owner"&&c.WorkerOrigin is null&&c.Changes.Length==1&&c.Revision<=256);
        if(create)dir.CompleteInitialization();
        var stored=journal.Get(ShelfKey);
        var current=new Shelf(stored.Version,stored.Value.Deserialize<SavedTool[]>(Web)!);
        if(update is null)return current;
        var next=first??update(current);
        var value=JsonSerializer.SerializeToElement(next,Web);
        if(!ValidShelf(ShelfKey,value)||stored.Version>=256||file.Length+value.GetRawText().Length*4L+4096>16*1024*1024)
            throw new InvalidOperationException("Private tool limit exceeded");
        journal.Commit(Guid.NewGuid(),"owner",[new(ShelfKey,stored.Version,value)]);
        return new(stored.Version+1,next);
    }

    static object Paired(Scope s,string client,JsonObject args)
    {
        Shape(args,"scopeId","projectId","pairCode");
        if(!s.AllowActions||!s.PairCodes.TryGetValue(client,out var code)||code!=Text(args,"pairCode",32))
            throw new McpRefusal("operation_refused");
        return new{wiring=PairedWiring(s,client),tools=s.Actions.Values.Where(r=>r.Client==client&&r.Saved!=null&&Live(s,r))
            .Select(r=>new{toolId=r.Saved!.Id,r.Saved.Name,actionId=r.Id,r.Tool.Function,r.Tool.Target,r.Tool.Revision}).ToArray()};
    }

    // Identity comes from the current Home profile and the owner-confirmed
    // shelf entry, never the helper's chosen label or the transient client.
    static string UnitIdentity(string owner,SavedTool row)=>JsonData.Digest(new{
        owner,row.Id,contract=row.Proof with {Worker=""}});

    static ObjectTemplate Template(HelperEditor v)=>new(v.Title,v.Layout,v.Button,v.Example,v.Schema,v.Output,v.Caption,v.Controls,v.ResultSource,v.Readouts);
    static object DescribeSaved(SavedTool row)=>new{toolId=row.Id,row.Name,row.Proof.Owner,row.Proof.Function,row.Proof.Signature,
        row.Proof.Provider,row.Proof.Target,row.Proof.PackVersions,row.Editor,row.Chat,routes=Routes(row.Wiring)};

    // Reattesting an existing declaration is distinct from installing a panel
    // or pairing a client. Never infer an implementation from a display name.
    static bool UpdateSource(Scope s,Registration r)=>r.Proposal!=null&&r.Saved==null&&
        r.Tool.PackVersion==null&&!r.Tool.SessionOnly&&r.PanelRequest is not {State:"pending"}&&
        !s.Chats.Values.Any(b=>b.Action==r)&&s.Builds.TryGetValue(r.Tool.Target,out var build)&&
        build.Status=="completed"&&build.Revision==r.Tool.Revision&&Live(s,r);

    static JsonObject EditorArgs(Registration r,ObjectTemplate view)=>
        WithReadouts(r,JsonSerializer.SerializeToNode(new{actionId=r.Id,view.Title,view.Layout,view.Button,view.Example,
            view.Schema,view.Output,view.Caption,view.ResultSource,controls=view.Controls.Select(c=>new{c.Name,c.Label,c.Field})},Web)!.AsObject(),view.Readouts);

    static JsonObject PanelArgs(Registration r,ChatPanel panel)=>WithReadouts(r,JsonSerializer.SerializeToNode(new{
        actionId=r.Id,panel.Title,panel.Button,panel.Result,panel.Controls,panel.ResultSource},Web)!.AsObject(),panel.Readouts);

    static (ToolProof Proof,string Digest) PlanUpdate(Scope s,ChatRequest req,SavedTool row,string owner,string instance)
    {
        if(row.Wiring!=null||req.ActionId is not {} id||!s.Actions.TryGetValue(id,out var r)||!UpdateSource(s,r)||
            req.PairCode!=null||req.Inputs!=null||req.Name!=null||req.ViewId!=null||req.Binding!=null||
            req.Version!=null||req.Sequence!=null)
            throw new InvalidOperationException("Reviewed implementation required");
        var a=r.Tool;
        var (proof,tool)=s.State.ResolveTool(r.Proposal!.Worker,a.Owner,a.Provider,a.Function,a.Target);
        // Preserve the complete source, pack, provider, ABI and target contract.
        // Only a fresh reviewed proposal and its confirmed body may differ.
        if(tool.Revision!=a.Revision||tool.Signature!=a.Signature||tool.Blueprint!=a.Blueprint||
           row.Proof.Worker==proof.Worker||(row.Proof with{Worker=proof.Worker,BodyHash=proof.BodyHash})!=proof)
            throw new InvalidOperationException("Different declaration or unchanged approval");
        if(row.Editor is {} view){
            var plan=PlanEditor(s,r.Client,EditorArgs(r,view));
            if(!plan.View.Controls.SequenceEqual(view.Controls))throw new InvalidDataException("Object input type changed");
        }
        if(row.Chat is {} panel)_=ParsePanel(r,PanelArgs(r,panel));
        return (proof,JsonData.Digest(new{owner,instance,scope=s.Id,req.ShelfVersion,row,proposal=r.Task,
            action=r.Id,a.Revision,proof}));
    }

    // The Home owner must authorize the exact current client. A pair code is
    // only a routing handle and cannot enumerate, read or execute saved tools.
    static object Restore(Scope s,ChatRequest req,SavedTool row,string instance,string owner,Func<bool> permitted)
    {
        if(req.PairCode is not {Length:32}||s.PairCodes.SingleOrDefault(x=>x.Value==req.PairCode).Key is not {} client||
            s.Chats.ContainsKey(req.Actor)||s.Actions.Count>=32)throw new InvalidOperationException("Check client or disconnect current tool");
        var saved=row.Proof;
        var (proof,tool)=s.State.ResolveTool(saved.Worker,saved.Owner,saved.Provider,saved.Function,saved.Target);
        if(proof!=saved||!s.Builds.TryGetValue(tool.Target,out var build)||build.Status!="completed"||build.Revision!=tool.Revision)
            throw new InvalidOperationException("Recheck declaration and approve current build");
        string action=Guid.NewGuid().ToString("N");
        Registration? input=null;
        if(row.Wiring!=null){
            RequireOffer(s,client,owner,req.Actor,instance,row);
            if(req.ActionId is null||!s.Actions.TryGetValue(req.ActionId,out input)||!Matches(s,input,client,row))
                throw new InvalidOperationException("Choose a fresh, matching result connection");
            tool=input.Tool;
        }
        bool Current()=>permitted()&&(input==null||Live(s,input));
        var registration=new Registration(action,client,"saved-"+row.Id,null,tool,row,Current);
        // Only this fresh owner gesture chooses edit access. Never persist a previous grant.
        var locked=req.Operation=="restore-panel";
        if(locked&&row.Chat==null)throw new InvalidOperationException("A saved panel is required");
        var binding=new ChatBinding(req.Actor,instance,registration,permitted){
            UnitIdentity=UnitIdentity(owner,row),FixedPanel=locked};
        s.Actions.Add(action,registration);s.Chats.Add(req.Actor,binding);
        try
        {
            // Replay the same admission as new declarations under the bridge lock.
            if(row.Editor is {} view){
                RegisterEditor(s,client,EditorArgs(registration,view));
                var parsed=s.Editors.Values.Single(v=>v.ActionId==action);
                if(!parsed.Controls.SequenceEqual(view.Controls))throw new InvalidDataException("Object input type changed");
            }
            if(row.Chat is {} panel){
                binding.Panel=ParsePanel(registration,PanelArgs(registration,panel));
                binding.Version=1;
            }
            if(!binding.Current(s))throw new InvalidOperationException("Grant expired");
            if(row.Wiring!=null)s.WiringOffers.Remove(client);
            return new{restored=row.Id};
        }
        catch
        {
            foreach(var id in s.Editors.Values.Where(v=>v.ActionId==action).Select(v=>v.ViewId).ToArray())s.Editors.Remove(id);
            s.Actions.Remove(action);s.Chats.Remove(req.Actor);throw;
        }
    }

    IResult PersonalTools(Scope s,ChatBinding? binding,ChatRequest req,string instance,string owner,Func<bool> permitted,Action<string,string> promote)
    {
        try
        {
            if(req.Instance!=instance)return Results.Conflict();
            var action=binding?.Action;
            var views=s.Editors.Values.Where(v=>v.ActionId==action?.Id).ToArray();
            var stamp=JsonData.Digest(new{owner,s.Id,instance,binding=binding?.Id,binding?.Version,views});
            if(req.Operation=="library"){
                var shelf=ShelfAccess(owner);
                var activeWire=DescribeWiring(s,action);
                var updates=s.Actions.Values.Where(r=>binding==null&&shelf.Items.Any(item=>
                        item.Wiring==null&&item.Proof.Function==r.Tool.Function&&item.Proof.Provider==r.Tool.Provider&&item.Proof.Owner==r.Tool.Owner&&
                        item.Proof.Target==r.Tool.Target&&item.Proof.Signature==r.Tool.Signature&&r.Proposal?.Worker!=item.Proof.Worker)
                    &&UpdateSource(s,r)).Select(r=>new{actionId=r.Id,r.Task,r.Tool.Function,r.Tool.Provider,r.Tool.Owner,
                        r.Tool.Target,r.Tool.Signature,r.Tool.Revision}).ToArray();
                return Results.Json(new{shelf.Version,digest=stamp,updates,items=shelf.Items.Select(DescribeSaved).ToArray(),
                    current=action is null||action.Tool.SessionOnly&&activeWire==null?null:new{routes=Routes(activeWire?.Layout),action.Tool.Function,action.Tool.Owner,action.Tool.Provider,action.Tool.Signature,
                        action.Tool.Target,action.Tool.Revision,binding!.Panel,
                        editors=views.Select(v=>new{v.ViewId,editor=Template(v)}).ToArray()}});
            }
            if((req.Operation!="apply-update"&&req.Digest!=stamp)||req.ShelfVersion is null)return Results.Conflict();
            SavedTool Find(Shelf shelf)
            {
                if(req.ShelfVersion!=shelf.Version)throw new InvalidOperationException("Stale library");
                return shelf.Items.Single(t=>t.Id==req.ToolId);
            }
            if(req.Operation is "review-update" or "apply-update")
            {
                if(binding!=null)return Results.Conflict();
                if(req.Operation=="review-update"){
                    var old=Find(ShelfAccess(owner));
                    var plan=PlanUpdate(s,req,old,owner,instance);
                    return Results.Json(new{plan.Digest,previous=old.Proof.BodyHash,next=plan.Proof.BodyHash});
                }
                var changed=ShelfAccess(owner,shelf=>{
                    var old=Find(shelf);
                    var plan=PlanUpdate(s,req,old,owner,instance);
                    if(req.Digest!=plan.Digest||!permitted()||!Live(s,s.Actions[req.ActionId!]))
                        throw new InvalidOperationException("Stale approval");
                    return shelf.Items.Select(t=>t.Id==old.Id?old with{Proof=plan.Proof}:t).ToArray();
                });
                return Results.Json(new{changed.Version});
            }
            if(req.Operation is "share-wiring" or "match-wiring"){
                var saved=Find(ShelfAccess(owner));
                var client=PairClient(s,req);
                if(binding!=null||saved.Wiring==null)return Results.Conflict();
                if(req.Operation=="share-wiring"){
                    var offer=new OfferedWiring(owner,req.Actor,instance,saved,s.State.ToolRevision,permitted);
                    if(!Authorized(s,offer))return Results.Conflict();
                    s.WiringOffers[client]=offer;
                    return Results.Json(new{shared=true});
                }
                RequireOffer(s,client,owner,req.Actor,instance,saved);
                return Results.Json(new{matches=s.Actions.Values.Where(r=>Matches(s,r,client,saved))
                    .Select(r=>new{actionId=r.Id,r.Tool.Revision,pins=r.Tool.Linked!.Labels()}).ToArray()});
            }
            if(req.Operation is "restore" or "restore-panel")
                return Results.Json(Restore(s,req,Find(ShelfAccess(owner)),instance,owner,permitted));

            SavedTool? removed=null;
            var updated=ShelfAccess(owner,shelf=>{
                if(shelf.Version!=req.ShelfVersion||!permitted())throw new InvalidOperationException("Stale library");
                var items=shelf.Items.ToList();
                var previous=req.Operation=="store"?null:Find(shelf);
                if(previous!=null){removed=previous;items.Remove(previous);}
                if(req.Operation!="delete"){
                    bool chatOnly=req.Operation=="replace-chat";
                    if(chatOnly&&(previous==null||binding?.Panel==null||req.ViewId!=null||req.Name!=null||
                        req.PairCode!=null||req.ActionId!=null||req.Inputs!=null))
                        throw new InvalidOperationException("Select a saved tool and a current panel");
                    var activeWire=DescribeWiring(s,action);
                    if(binding is null||action is null||action.Tool.SessionOnly&&activeWire==null||binding.Action!=action||!binding.Current(s)||
                        (chatOnly?previous!.Name:req.Name) is not {Length:>0 and <=64} name||name.Trim()!=name||name.Any(char.IsControl)||
                        (previous is null&&req.ToolId!=null))
                        throw new InvalidOperationException("Current tool and name required");
                    var a=action.Tool;
                    var (proof,tool)=s.State.ResolveTool(activeWire?.Destination.Worker??action.Proposal?.Worker??action.Saved!.Proof.Worker,a.Owner,a.Provider,a.Function,a.Target);
                    if(a.Revision!=tool.Revision||action.Saved is {} saved&&saved.Proof!=proof||
                        previous!=null&&(previous.Proof!=proof||!SameWire(previous.Wiring,activeWire?.Layout)))throw new InvalidOperationException("Different function or stale implementation");
                    HelperEditor? v=req.ViewId==null?null:views.Single(v=>v.ViewId==req.ViewId);
                    if(v!=null)s.State.ViewFields(v,v.Example,a);
                    // The server retains the exact saved object mapping even when the live
                    // editor has been removed or another instance is selected in Home.
                    var replacement=chatOnly
                        ?previous! with{Chat=ParsePanel(action,PanelArgs(action,binding.Panel!))}
                        :new SavedTool(previous?.Id??Guid.NewGuid().ToString("N"),name,proof,v==null?null:Template(v),binding.Panel,activeWire?.Layout);
                    if(previous!=null&&JsonData.Digest(previous)==JsonData.Digest(replacement))
                        throw new InvalidOperationException("Unchanged declaration");
                    items.Add(replacement);
                }
                return items.ToArray();
            });
            if(removed!=null){
                foreach(var entry in s.WiringOffers.Where(kv=>kv.Value.Owner==owner&&kv.Value.Row.Id==removed.Id).ToArray())
                    s.WiringOffers.Remove(entry.Key);
                if(req.Operation=="delete")
                    foreach(var restored in s.Actions.Values.Where(r=>r.Saved?.Id==removed.Id))restored.Disconnect();
            }
            if(binding!=null){
                if(req.Operation!="delete"){
                    var saved=updated.Items.Last();
                    var key=UnitIdentity(owner,saved);
                    var registration=binding.Action;
                    binding.UnitIdentity=key;
                    // A tool can be saved after its first successful invocation.
                    if(binding.Current(s))promote(Invocation.CacheScope(registration.Client,registration.Tool.Linked?.Destination??registration.Id,registration.Tool),key);
                }
                else if(binding.UnitIdentity==UnitIdentity(owner,removed!))binding.UnitIdentity=null;
            }
            if(req.Operation=="delete"&&binding is not null&&binding.Action.Saved?.Id==req.ToolId){
                binding.Action.Disconnect();binding.Closed=true;binding.Clear();s.Chats.Remove(req.Actor);
            }
            return Results.Json(new{updated.Version});
        }
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException or IOException or JsonException
            or ArgumentException or McpRefusal or UnauthorizedAccessException or KeyNotFoundException)
        {return Results.Conflict(new{error="Private declaration unavailable or changed"});}
    }
}
