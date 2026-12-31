using System.Text.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Headless.Legacy;

internal sealed partial class LocalMcpBridge
{
    // A client owns its provider login. The editor authorizes one local adapter,
    // not a provider credential or the supervisor's private transcript.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ChannelRequest(string Id,string Actor,string Operation,long Version=0,
        string? Code=null,string? Text=null,bool Propose=false,string? Previous=null,int Minutes=15,long? Since=null,long? Binding=null,string? Decision=null,string? Step=null,string? Installation=null,string? Profile=null,string? Model=null);
    sealed class HelperChannel(string actor,string session,Func<bool> permitted,Func<string?,object> notices,
        LocalSupervisionHost host,Func<bool> canAssign)
    {
        public LocalSupervisionHost Host=>host;
        public bool CanAssign()=>canAssign();
        public (string Id,long Epoch,int Sequence)? Claim;
        public string? SuggestedTask;
        public Assignment? Assignment;
        public (string Id,string Schema)? ObjectSelection;
        public Dictionary<string,(long Version,string Type)> ReadFields=new(StringComparer.Ordinal);
        public void ClearSelection(){Inspected=null;ObjectSelection=null;ReadFields.Clear();}
        public (string Id,long Revision)? Inspected;
        public object Notices(string? task)=>notices(task);
        public string Actor=>actor;
        public string Session=>session;
        public bool Permitted()=>permitted();
        public readonly Dictionary<string,string> Pending=new(StringComparer.Ordinal);
        public readonly Dictionary<string,CodexPanel> Candidates=new(StringComparer.Ordinal);
        public CodexPanel? Panel;
        public SavedClient? Saved;
        public string Owner="";
        public long SavedVersion;
        public bool Configured;
        public Enrollment? Setup;
        public CancellationTokenSource? LaunchStop;
        public string LaunchStatus="available";
        public string? VersionSeen;
        public object? Launcher()=>Saved is {} item ? new{item.Installation.Id,item.Installation.Label,item.Model,
            expected=AgentConnectionDeclarations.SupportedCodexVersion,observed=VersionSeen,status=LaunchStatus,
            active=LaunchStop!=null}:null;
        public string? Client,Turn,Prompt,Reply;
        public bool ProposalRequested;
        public byte[]? UsedCodeHash;
        public bool Sensitive(string text,Scope scope)
        {
            if(new[]{scope.Id,Client,Turn}.Any(id=>id!=null&&text.Contains(id,StringComparison.OrdinalIgnoreCase)))return true;
            foreach(System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(text,"[a-fA-F0-9]{16}"))
                if(UsedCodeHash!=null&&CryptographicOperations.FixedTimeEquals(UsedCodeHash,CodeHash(match.Value)))return true;
            return false;
        }
        public static byte[] CodeHash(string code)=>SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(code.ToUpperInvariant()));
        public int Sequence;
        public long Version,Binding;
        public readonly Dictionary<string,ApprovedReceipt> FinishedBuilds=new(StringComparer.Ordinal);
        public string? Waiting;
        public readonly Dictionary<string,int> Changes=new(StringComparer.Ordinal);
        public TaskCompletionSource Signal=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Pulse()
        {
            var prior=Signal;Signal=new(TaskCreationOptions.RunContinuationsAsynchronously);
            Version++;prior.TrySetResult();
        }
        public int Change(Scope s,string task)=>Changes.GetValueOrDefault(task)+(s.Proposals[task].Confirmed?.Task.IsCompleted==true?1:0);
        public void UpdateTask(string task){Changes[task]=Changes.GetValueOrDefault(task)+1;Pulse();}
        public bool Received,Detached,Recovery;
        public readonly HashSet<string> Accessible=new(StringComparer.Ordinal);
        public readonly HashSet<string> Submissions=new(StringComparer.Ordinal);
        public int Attempts;
        public readonly List<string> Events=[];
        public readonly HashSet<string> Tasks=new(StringComparer.Ordinal);
    }
    static bool Message(string? text)=>text is { Length:>0 and <=2048 }&&!string.IsNullOrWhiteSpace(text)&&
        !text.Any(c=>char.IsControl(c)&&c is not ('\n' or '\r' or '\t'));
    // Detach invalidates the complete client generation, including in-flight
    // responses and unconsumed approvals. Only the owner may bind a new peer.
    // A consumed message is never delivered twice, even if its response was lost.
    static void Detach(Scope s,HelperChannel h)
    {
        foreach(var p in s.Proposals.Values)s.State.WithdrawWorkerReviews(p.Task);
        foreach(var client in s.Media.Values)client.Clear();
        s.Media.Clear();s.BuildSuggestion=null;
        s.Id=Guid.NewGuid().ToString("N");
        h.LaunchStop?.Cancel();
        h.Assignment=null;h.Claim=null;h.SuggestedTask=null;h.ClearSelection();h.Detached=true;h.Recovery=h.Received&&h.Reply==null;
        h.Client=null;h.Waiting=null;h.Pending.Clear();h.Candidates.Clear();h.Attempts=0;
        h.Accessible.IntersectWith(h.Tasks);
        h.Pulse();
    }
    static void Bind(HelperChannel h,string client)
    {
        h.Panel=h.Candidates.GetValueOrDefault(client);
        h.Candidates.Clear();
        h.UsedCodeHash=HelperChannel.CodeHash(h.Pending[client]);
        h.Client=client;
        h.Binding++;
        h.Detached=false;
        h.Pending.Clear();
        h.Pulse();
    }
    static object Progress(Scope s,HelperChannel h)=>new{
        projectId=s.Project,helper=h.Actor,sequence=h.Sequence,turn=h.Turn,s.ReadOnly,
        phase=h.Reply!=null?"answered":h.Recovery?"interrupted":h.Received?"processing":h.Turn!=null?"queued":"ready",
        tasks=h.Tasks.Select(t=>new{task=t,change=h.Change(s,t),rejected=s.Rejected.Contains(t),
            mediaReview=s.Proposals[t].Media?.Calls==null?null:s.State.MediaStatus(s.Proposals[t]),
            confirmedRevision=s.State.McpConfirmed(s.Proposals[t]),build=h.FinishedBuilds.GetValueOrDefault(t),
            approvedResult=s.Receipts.GetValueOrDefault(t)}).ToArray()
    };
    public IResult UseChannel(ChannelRequest r,string label,TargetCollaborationProbe state,string session,Func<bool> permitted,string owner,Func<string?,object> notices,
        LocalSupervisionHost host,Func<bool> canAssign)
    {
        lock(gate)
        {
            Expire();
            if(disposed||stopping||!permitted())return Results.StatusCode(403);
            if(r.Operation=="open")
            {
                if(scope!=null||r.Version!=0||r.Minutes is not (1 or 15))return Results.Conflict();
                var channel=new HelperChannel(r.Actor,session,permitted,notices,host,canAssign){Owner=owner};
                channel.Saved=savedClients.SingleOrDefault(x=>x.Project==r.Id&&x.Helper==r.Actor);
                channel.Configured=channel.Saved!=null;
                if(!channel.Configured)(channel.SavedVersion,channel.Saved)=PrivateClient(channel,r.Id);
                scope=new(r.Id,label,state,!r.Propose,r.Propose,false){Channel=channel,Expires=DateTimeOffset.UtcNow.AddMinutes(r.Minutes)};
                scopeVersion++;
            }
            if(scope is not {Channel:{} h} s||s.Project!=r.Id||s.State!=state||h.Actor!=r.Actor||h.Session!=session||h.Owner!=owner||
                (r.Operation!="open"&&scopeVersion!=r.Version))return Results.Conflict();
            switch(r.Operation)
            {
                case "open":case "status":RefreshAssignment(h);break;
                case "close":RevokeLocked();return Results.Json(new{closed=true});
                case "accept-chief":
                    if(s.ReadOnly||h.Client==null||!h.CanAssign()||h.Claim is not {} transfer||
                        transfer.Id!=r.Decision||r.Binding!=h.Binding||r.Since!=h.Version||
                        !host.Transfer(h.Actor,transfer.Epoch,transfer.Sequence))return Results.Conflict();
                    h.Claim=null;h.Pulse();break;
                case "assign-work":case "discard-work":case "stage-work":
                    if(!DecideAssignment(s,h,r))return Results.Conflict();
                    break;
                case "allow":case "deny":
                    if(h.Panel?.Choose(r,h)!=true)return Results.Conflict();
                    break;
                case "enrol":case "enrol-cancel":case "enrol-pin":case "enrol-check":case "enrol-account":case "enrol-save":
                    if(!Configure(s,h,r))return Results.Conflict();
                    break;
                case "inspect-client":case "start-client":
                    if(h.Setup!=null||h.Saved is not {} saved||r.Since!=h.Version||r.Binding!=h.Binding||h.Client!=null||
                        h.LaunchStop!=null||!launcher.IsCompleted||cleanupUncertain||
                        r.Operation=="start-client"&&h.LaunchStatus!="installation-compatible")return Results.Conflict();
                    h.LaunchStop=new();h.LaunchStatus=r.Operation=="start-client"?"starting":"diagnosing";h.Pulse();
                    launcher=Task.Run(()=>Launch(s,h,saved,r.Operation=="start-client"));
                    break;
                case "stop-client":
                    if(r.Binding!=h.Binding||h.LaunchStop==null||h.Client==null&&r.Since!=h.Version)return Results.Conflict();
                    if(h.Client!=null)Detach(s,h);else h.LaunchStop.Cancel();
                    h.Pulse();break;
                case "detach":
                    if(h.Client==null||r.Since!=h.Version)return Results.Conflict();
                    Detach(s,h);break;
                case "bind":
                    if(h.Client!=null||h.LaunchStop!=null||h.Setup!=null)return Results.Conflict();
                    var client=h.Pending.FirstOrDefault(p=>p.Value==r.Code).Key;
                    if(client==null){if(++h.Attempts>=5)RevokeLocked();return Results.StatusCode(403);}
                    Bind(h,client);break;
                case "send":
                    if(h.Panel is {} panel&&panel.Phase!="ready"||h.Client==null||r.Binding!=h.Binding||!Message(r.Text)||h.Sensitive(r.Text!,s)||r.Previous!=h.Turn||h.Turn!=null&&h.Reply==null)return Results.Conflict();
                    h.Assignment=null;h.ClearSelection();h.Turn=Guid.NewGuid().ToString("N");h.Prompt=r.Text;h.ProposalRequested=h.Received=h.Recovery=false;h.Submissions.Clear();h.Reply=null;h.Events.Clear();h.Tasks.Clear();h.Sequence++;h.Pulse();break;
                default:return Results.BadRequest();
            }
            var tools=((JsonObject[])Tools()).Select(t=>t["name"]!.GetValue<string>()).Where(n=>n!="workspace_helper").ToArray();
            return Results.Json(new{instance,h.SuggestedTask,claim=h.Claim is {} pending?new{pending.Id,pending.Epoch,pending.Sequence}:null,assignment=h.Assignment?.View(),canEnroll=!h.Configured&&h.Turn==null&&h.Client==null,enrollment=h.Setup?.Info(),launcher=h.Launcher(),codex=h.Panel?.View(),progress=Progress(s,h),version=scopeVersion,serial=h.Version,h.Binding,h.Detached,h.Recovery,waiting=h.Waiting!=null,bound=h.Client!=null,s.ReadOnly,s.Expires,tools,
                turn=h.Turn,prompt=h.Prompt,received=h.Received,reply=h.Reply,h.ProposalRequested,events=h.Events.ToArray(),tasks=h.Tasks.ToArray()});
        }
    }

    static bool ChannelTool(string name)=>name is "workspace_request_build" or "workspace_request_pack" or "workspace_stage_media" or "workspace_stage_assignment" or "workspace_request_proposal" or "workspace_list" or "workspace_inspect" or "workspace_read" or
        "workspace_stage_membership" or "workspace_stage_button" or "workspace_stage_screen" or "workspace_stage_state" or "workspace_stage_binding" or "workspace_stage_widget" or "workspace_stage_method" or "workspace_stage_function" or "workspace_stage" or "workspace_stage_field" or "workspace_stage_view_layout" or "workspace_stage_view_target" or "workspace_stage_view" or "workspace_stage_object" or
        "workspace_stage_declaration" or "workspace_stage_relation" or "workspace_changes";
    static JsonObject[] ChannelTools(List<JsonObject> all,bool readOnly,bool assign)
    {
        var tools=all.Where(t=>ChannelTool(t["name"]!.GetValue<string>())).ToList();
        if(readOnly)tools.Add(Descriptor("workspace_request_proposal",
            "Once per active read-only turn, ask the owner to reconnect for project proposals and approved job status. Notification only. Never grants access, stages, executes or replays work.",new()));
        if(!readOnly&&assign)tools.Add(Descriptor("workspace_stage_assignment",
            "Optional one local Worker. For one direct object use workspace_inspect(id), workspace_read for each scalar, then id, schema, fields [{field,version,value}] (1-8 atomic changes). For a game button first workspace_inspect(id,bindingRevision) in this turn. Request owner assignment of one existing Widget literal by exact declared name and type. No state inputs or code. Returns assignment ID. Read workspace_changes(assignment) for phase and proposal task. Owner dispatch and ordinary Review are separate.",
            new(){["schema"]=String(512),["fields"]=FieldArray(false),["id"]=String(512),["bindingRevision"]=new JsonObject{["type"]="integer",["minimum"]=0},
                ["name"]=String(128),["literal"]=new JsonObject{["type"]=new JsonArray("integer","boolean","string")}},
            "id"));
        foreach(var tool in tools)
        {
            var schema=tool["parameters"]!;
            schema["properties"]!["turn"]=String(32);schema["required"]!.AsArray().Add("turn");
            if(tool["name"]!.GetValue<string>()=="workspace_stage_assignment")
                schema["oneOf"]=new JsonArray(new JsonObject{["required"]=new JsonArray("schema","fields")},
                    new JsonObject{["required"]=new JsonArray("bindingRevision","name","literal")});
            if(tool["name"]!.GetValue<string>()=="workspace_changes")
            {
                if(!readOnly&&assign)schema["properties"]!["assignment"]=String(64);
                schema["properties"]!["workerIndex"]=new JsonObject{["type"]="boolean",["const"]=true};
                schema["properties"]!["workerTask"]=String(64);
                tool["description"]="Current turn proposals and latest approved Build/Run receipt. With assignment, read phase and staged task ID for the current work order. With task, check a previous proposal in this same channel. Instead pass workerIndex=true for own monitored task IDs only, or workerTask for your explicitly monitored active assignment: confirmed metadata-changed, contract-changed, target-changed or overlap IDs only. No logs.";
            }
        }
        tools.Add(Descriptor("workspace_helper","Use confectory_status scope. pair: give code privately to owner. After binding, worklog reads the chief team work ledger for the original chief or approved controller. A newly paired project Helper may request claim after owner-confirmed loss with a proposal grant. Only owner acceptance transfers supervision, never execution or credentials. A current controller may request-work by task ID to highlight a remaining assignment for owner action. Does not execute or approve. After binding use session for sequence, phase and exact receipts. interrupted: status and reply only, never replay. For queued use sequence-1. Otherwise wait with after=0 (then previous sequence) for next message, or receive manually. For proposal updates wait with turn, task and after=change (initially 0). On idle re-arm with same cursor. Never auto-approve. reply ends this turn.",new(){
            ["operation"]=new JsonObject{["type"]="string",["enum"]=new JsonArray("pair","report","session","receive","wait","reply","worklog","claim","request-work")},
            ["model"]=String(96),["installation"]=String(16),["helper"]=String(64),
            ["result"]=String(32),["step"]=String(12),["decision"]=String(32),
            ["task"]=String(64),["after"]=new JsonObject{["type"]="integer",["minimum"]=0},
            ["seconds"]=new JsonObject{["type"]="integer",["minimum"]=1,["maximum"]=90,["default"]=45},
            ["turn"]=String(32),["text"]=String(2048)},"operation"));
        return tools.ToArray();
    }
    object ChannelCall(Scope s,HelperChannel h,string name,string call,JsonObject args)
    {
        var client=call[..32];
        if(name=="workspace_helper")
        {
            string op=Text(args,"operation",16);
            if(op=="pair"&&h.Client==null)
            {
                CodexPanel? candidate=null;
                if(args.ContainsKey("installation"))candidate=DescribeClient(h,args);
                else Shape(args,"scopeId","projectId","operation");
                if(!h.Pending.TryGetValue(client,out var code))
                {
                    if(h.Pending.Count>=8)throw new McpRefusal("operation_refused");
                    do code=Convert.ToHexString(RandomNumberGenerator.GetBytes(8));while(h.Pending.ContainsValue(code));
                    h.Pending.Add(client,code);
                    if(candidate!=null)h.Candidates.Add(client,candidate);
                }
                return new{code};
            }
            if(op=="report"&&client==h.Client&&h.Panel!=null)return h.Panel.Report(h,args);
            if(op=="wait"&&args.ContainsKey("step"))
            {
                Shape(args,"scopeId","projectId","operation","step","decision","turn");
                string step=Text(args,"step",12),decision=Text(args,"decision",32);
                if(!Guid.TryParseExact(decision,"N",out _))throw new McpRefusal("operation_refused");
                if(step=="bind")
                {
                    if(client!=h.Client&&!h.Candidates.ContainsKey(client))throw new McpRefusal("operation_refused");
                    return new ChannelWait(s,h,null,null,0,60,s.Id,null,decision,client);
                }
                if(h.Client!=client||h.Panel==null)throw new McpRefusal("operation_refused");
                h.Panel.Ask(h,step,decision,Optional(args,"turn",32));
                return new ChannelWait(s,h,null,h.Turn,0,60,s.Id,null,decision);
            }
            if(op=="request-work"&&client==h.Client){
                Shape(args,"scopeId","projectId","operation","task");
                var id=Text(args,"task",64);
                if(s.ReadOnly||h.Recovery||!h.CanAssign()||!h.Host.Remaining(h.Actor,id))throw new McpRefusal("operation_refused");
                h.SuggestedTask=id;h.Pulse();
                return new{task=id,executed=false,ownerActionRequired=true};
            }
            if(op=="worklog"&&client==h.Client){
                Shape(args,"scopeId","projectId","operation");
                return h.Host.ChiefWork(h.Actor,s.State)??throw new McpRefusal("operation_refused");
            }
            if(op=="claim"&&client==h.Client){
                Shape(args,"scopeId","projectId","operation");
                if(s.ReadOnly||!h.CanAssign()||h.Recovery||h.Host.ClaimBasis(h.Actor) is not {} basis)
                    throw new McpRefusal("operation_refused");
                if(h.Claim is not {} prior||prior.Epoch!=basis.Epoch||prior.Sequence!=basis.Sequence){
                    h.Claim=(Guid.NewGuid().ToString("N"),basis.Epoch,basis.Sequence);h.Pulse();
                }
                return new{pending=true,granted=false};
            }
            if(op=="session"&&client==h.Client)
            {
                Shape(args,"scopeId","projectId","operation");
                return Progress(s,h);
            }
            if(op=="wait"&&client==h.Client)
            {
                Shape(args,"scopeId","projectId","operation","turn","task","after","seconds");
                int after=args["after"]?.GetValue<int>()??-1,seconds=args["seconds"]?.GetValue<int>()??45;
                string? task=Optional(args,"task",64);
                bool guard=task==null&&args.ContainsKey("turn");
                if(guard)
                {
                    if(after!=0||seconds is <1 or >90||!h.Received||h.Reply!=null||Text(args,"turn",32)!=h.Turn)
                        throw new McpRefusal("operation_refused");
                    return new ChannelWait(s,h,null,h.Turn,0,seconds,s.Id,null);
                }
                if(h.Waiting!=null||h.Panel!=null&&task==null&&h.Panel.Phase!="ready"||after<0||seconds is <1 or >90||
                    (task==null?args.ContainsKey("turn"):!h.Tasks.Contains(task)||!h.Received||h.Reply!=null||Text(args,"turn",32)!=h.Turn))
                    throw new McpRefusal("operation_refused");
                h.Waiting=call;h.Pulse();
                return new ChannelWait(s,h,task,h.Turn,after,seconds,s.Id,call);
            }
            if(client!=h.Client||h.Turn==null||h.Reply!=null)throw new McpRefusal("operation_refused");
            if(op=="receive")
            {
                Shape(args,"scopeId","projectId","operation");
                if(h.Panel!=null||h.Waiting!=null||h.Received)throw new McpRefusal("operation_refused");
                h.Received=true;h.Pulse();
                return new{turn=h.Turn,message=h.Prompt,s.ReadOnly};
            }
            Shape(args,"scopeId","projectId","operation","turn","text");
            var text=args["text"]?.GetValue<string>();
            if(h.Assignment?.Phase is "offered" or "sent")throw new McpRefusal("operation_refused");
            if(op!="reply"||!h.Received||Text(args,"turn",32)!=h.Turn||!Message(text)||
                h.Sensitive(text!,s))throw new McpRefusal("operation_refused");
            if(h.Panel is {} panel)
            {
                if(panel.Phase is not ("finishing" or "cancelled")&&
                    !(panel.Phase=="running"&&h.Tasks.Count==0))throw new McpRefusal("operation_refused");
                panel.Phase="ready";
            }
            h.Reply=text;h.Pulse();return new{delivered=true,sequence=h.Sequence};
        }
        if(client!=h.Client||!h.Received||h.Reply!=null||Text(args,"turn",32)!=h.Turn||
            !ChannelTool(name)||args.ContainsKey("action")||h.Events.Count>=128)throw new McpRefusal("operation_refused");
        args.Remove("turn");
        if(name=="workspace_changes"&&args.ContainsKey("assignment"))
        {
            Shape(args,"scopeId","projectId","assignment");
            if(s.ReadOnly||h.Assignment is not {} work||work.Id!=Text(args,"assignment",64)||!h.CanAssign())
                throw new McpRefusal("operation_refused");
            RefreshAssignment(h);
            return new{assignment=work.Id,phase=work.Phase,task=work.Phase=="staged"?work.Id:null};
        }
        if(name=="workspace_changes"&&(args.ContainsKey("workerTask")||args.ContainsKey("workerIndex")))
        {
            if(h.Recovery||h.Panel is {} panelState&&panelState.Phase!="running")throw new McpRefusal("operation_refused");
            if(args.ContainsKey("workerIndex"))
            {
                Shape(args,"scopeId","projectId","workerIndex");
                if(args["workerIndex"]?.GetValue<bool>()!=true)throw new McpRefusal("operation_refused");
                return h.Notices(null);
            }
            Shape(args,"scopeId","projectId","workerTask");
            return h.Notices(Text(args,"workerTask",64));
        }
        if(name=="workspace_changes")
        {
            Shape(args,"scopeId","projectId","task");
            string? filter=Optional(args,"task",64);
            return s.Proposals.Keys.Where(t=>filter==null?h.Tasks.Contains(t):filter==t&&h.Accessible.Contains(t)).Select(t=>new{task=t,change=h.Change(s,t),rejected=s.Rejected.Contains(t),
            mediaReview=s.Proposals[t].Media?.Calls==null?null:s.State.MediaStatus(s.Proposals[t]),
                confirmedRevision=s.State.McpConfirmed(s.Proposals[t]),approvedResult=s.Receipts.GetValueOrDefault(t)}).ToArray();
        }
        if(h.Recovery||h.Panel is {} control&&control.Phase!="running")throw new McpRefusal("operation_refused");
        if(name=="workspace_stage_assignment")return args.ContainsKey("fields")?OfferFields(s,h,args):OfferAssignment(s,h,args);
        if(name=="workspace_request_proposal")
        {
            // A fixed, private notice only. No free text or project writes. Owner
            // must revoke and pair a fresh scope, then send a new request.
            Shape(args,"scopeId","projectId");
            if(!s.ReadOnly||h.ProposalRequested)throw new McpRefusal("operation_refused");
            h.ProposalRequested=true;h.Pulse();
            return new{requested=true,granted=false,reconnectRequired=true};
        }
        bool stage=name.StartsWith("workspace_stage",StringComparison.Ordinal)&&
            !(name=="workspace_stage_media"&&args.ContainsKey("requestAccess"));
        // Keep even uncertain calls reserved. Recovery reads actual receipts only.
        if(stage&&!h.Submissions.Add(Convert.ToHexString(SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(name+"\n"+args.ToJsonString())))))
            throw new McpRefusal("operation_refused");
        try
        {
            var result=WorkspaceCall(s,name,call,args);
            if(name=="workspace_inspect"){
                h.ClearSelection();
                if(args["bindingRevision"] is {} revision)h.Inspected=(Text(args,"id"),revision.GetValue<long>());
                else if(!s.ReadOnly){
                    var spec=JsonSerializer.SerializeToElement(result,Web);
                    if(spec.GetProperty("kind").GetString()=="object"&&spec.GetProperty("schemaId").GetString() is {} schema)
                        h.ObjectSelection=(Text(args,"id"),schema);
                }
            }
            if(name=="workspace_read"&&h.ObjectSelection is {} active&&active.Id==Text(args,"id")){
                var pin=JsonSerializer.SerializeToElement(result,Web);
                if(pin.GetProperty("proposalKind").GetString()=="scalar"&&h.ReadFields.Count<128)
                    h.ReadFields[Text(args,"field",128)]=(pin.GetProperty("version").GetInt64(),pin.GetProperty("type").GetString()!);
            }
            if(stage&&s.Calls.TryGetValue(call,out var proposal)){h.Tasks.Add(proposal.Task);h.Accessible.Add(proposal.Task);NotifyCommit(s,h,proposal.Task);}
            h.Events.Add(name+" ✓");h.Pulse();return result;
        }
        catch{h.Events.Add(name+" · 거부");h.Pulse();throw;}
    }

    sealed record ChannelWait(Scope Scope,HelperChannel Channel,string? TaskId,string? Turn,int After,int Seconds,string Epoch,string? Call,string? Decision=null,string? PairClient=null);

    // Register under gate, then wait without holding it. Recheck ownership and
    // cursor on every wake, including send-before-wait and concurrent revoke.
    async Task<object> AwaitChannel(ChannelWait w,CancellationToken token)
    {
        var h=w.Channel;
        using var limit=CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(TimeSpan.FromSeconds(w.Seconds));
        try
        {
            while(true)
            {
                Task signal;
                lock(gate)
                {
                    token.ThrowIfCancellationRequested();Expire();
                    if(scope!=w.Scope||scope.Id!=w.Epoch||disposed)throw new McpRefusal("scope_changed");
                    if(w.PairClient is {} binding)
                    {
                        if(binding==h.Client&&h.Panel!=null)return new{kind="bound"};
                        if(!h.Candidates.ContainsKey(binding))throw new McpRefusal("scope_changed");
                    }
                    else if(w.Decision is {} decision)
                    {
                        if(h.Panel==null||h.Turn!=w.Turn)throw new McpRefusal("scope_changed");
                        if(h.Panel.Consume(h,decision) is {} answer)return answer;
                    }
                    else if(w.Call==null)
                    {
                        if(h.Turn!=w.Turn||h.Reply!=null)throw new McpRefusal("scope_changed");
                    }
                    else if(w.TaskId is {} task)
                    {
                        int change=h.Change(scope,task);
                        if(w.Turn!=h.Turn||h.Reply!=null||w.After>change)throw new McpRefusal("operation_refused");
                        if(change>w.After)return new{kind="update",task,change,turn=h.Turn,rejected=scope.Rejected.Contains(task),
                            mediaReview=scope.Proposals[task].Media?.Calls==null?null:scope.State.MediaStatus(scope.Proposals[task]),
                            confirmedRevision=scope.State.McpConfirmed(scope.Proposals[task]),approvedResult=scope.Receipts.GetValueOrDefault(task)};
                    }
                    else if(h.Turn!=null&&h.Reply==null)
                    {
                        if(w.After!=h.Sequence-1||h.Received)throw new McpRefusal("operation_refused");
                        h.Received=true;if(h.Panel!=null)h.Panel.Phase="requested";
                        return new{kind="message",projectId=scope.Project,helper=h.Actor,sequence=h.Sequence,turn=h.Turn,message=h.Prompt,scope.ReadOnly};
                    }
                    else if(w.After!=h.Sequence)throw new McpRefusal("operation_refused");
                    if(limit.IsCancellationRequested)return new{kind="idle",after=w.After};
                    // Review only issues a short-lived authorization. Watch the
                    // actual commit, without taking the bridge lock in the writer.
                    signal=h.Signal.Task;
                    if(w.TaskId is {} key&&w.After==0&&scope.Proposals[key].Confirmed is {} commit)
                        signal=Task.WhenAny(signal,commit.Task);
                }
                try{await signal.WaitAsync(limit.Token);}
                catch(OperationCanceledException) when(!token.IsCancellationRequested){}
            }
        }
        finally
        {
            lock(gate)
            {
                if(w.Call!=null&&h.Waiting==w.Call){h.Waiting=null;h.Pulse();}
                if(token.IsCancellationRequested&&scope==w.Scope&&scope.Id==w.Epoch&&h.Panel!=null&&h.Client!=null&&
                    (w.PairClient==h.Client||w.PairClient==null&&(w.Decision!=null||w.Call!=null)))Detach(scope,h);
            }
        }
    }

    internal async Task WaitForDisplay(ChannelRequest r,CancellationToken token)
    {
        Task signal;
        lock(gate)
        {
            Expire();
            if(scope is not {Channel:{} h} s||r.Id!=s.Project||h.Actor!=r.Actor||
                r.Version!=scopeVersion||r.Since!=h.Version)return;
            signal=h.Signal.Task;
        }
        try{await signal.WaitAsync(TimeSpan.FromSeconds(60),token);}
        catch(TimeoutException){}
    }
}
