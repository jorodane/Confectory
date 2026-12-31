using Confectory.Headless.Legacy;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

// Additional result ports are display-only. Their type comes from the live signature.
internal sealed record HelperReadout(string Source,string Label,string Type);

// Home explicitly pairs one live Helper and one client-owned Action.
// No message, conversation context, browser object or Worker is projected here.
internal sealed partial class LocalMcpBridge
{
    internal sealed record ChatControl(string Name,string Label,string Kind);
    sealed record ChatPanel(string Title,string Button,string Result,ChatControl[] Controls,string? ResultSource=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        HelperReadout[]? Readouts=null);
    sealed class ChatBinding(string actor,string instance,Registration registration,Func<bool> permitted)
    {
        public readonly string Id=Guid.NewGuid().ToString("N");
        public readonly string Actor=actor,Instance=instance;
        public readonly Registration Action=registration;
        public string? UnitIdentity;
        public bool FixedPanel {get;init;}
        public volatile bool Closed;
        public int Version,Sequence,MenuVersion;
        public volatile MenuPlacement? Menu;
        public MenuPlacement? ProposedMenu;
        public void SetMenu(Scope s,MenuPlacement? next){
            var previous=Menu;
            Menu=next;
            if(previous!=null)foreach(var run in s.EditorRuns.Values)
                if(run.MenuTicket==previous.Ticket)run.Call.Detach();
        }
        public void ForgetMenu(Scope s,string? viewId=null){
            if(viewId!=null&&Menu?.View.ViewId!=viewId&&ProposedMenu?.View.ViewId!=viewId)return;
            if(viewId==null||Menu?.View.ViewId==viewId)SetMenu(s,null);
            ProposedMenu=null;
            MenuVersion++;
        }
        public ChatPanel? Panel;
        public JsonElement? Inputs;
        public volatile Invocation? Run;
        public bool Current(Scope s)=>!Closed&&permitted()&&Live(s,Action);
        public void Clear(){Run?.Detach();Run=null;Inputs=null;Sequence++;}
        public object Read()=>new{binding=Id,Actor,Version,Sequence,Panel,FixedPanel,MenuVersion,menu=Menu?.Describe(),proposedMenu=ProposedMenu?.Describe(),
            snapshot=Inputs is null?null:new{Inputs,invocation=Run?.View()}};
    }

    static string? ShelfIdentity(Scope s,Registration r)=>
        s.Chats.Values.SingleOrDefault(b=>ReferenceEquals(b.Action,r)&&b.Current(s))?.UnitIdentity;

    static object? ChatStatus(Scope s,Registration r)
    {
        return s.Chats.Values.FirstOrDefault(b=>b.Action==r&&b.Current(s))?.Read();
    }

    static JsonObject ReadoutSchema()=>new(){
        ["type"]="array",["minItems"]=1,["items"]=new JsonObject{
            ["type"]="object",["additionalProperties"]=false,["required"]=new JsonArray("source","label"),
            ["properties"]=new JsonObject{["source"]=String(128),["label"]=String(48)}}};

    static HelperReadout[]? ParseReadouts(Registration r,JsonObject args,string? primary)
    {
        if(!args.ContainsKey("readouts"))return null;
        var contract=r.Tool.Declaration;
        if(args["readouts"] is not JsonArray {Count:>0} rows||rows.Count>contract.Outputs.Length)
            throw new InvalidDataException("Choose distinct additional result ports");
        var used=new HashSet<string>(StringComparer.Ordinal){primary??"$return"};
        return rows.Select(row=>{
            if(row is not JsonObject pin)throw new InvalidDataException();
            Shape(pin,"source","label");
            var name=Text(pin,"source",128);
            if(!used.Add(name))throw new InvalidDataException("Duplicate result port");
            return new HelperReadout(name,ControlLabel(pin,"label",48),contract.ResultType(name));
        }).ToArray();
    }

    static JsonObject WithReadouts(Registration r,JsonObject args,HelperReadout[]? pins)
    {
        if(pins!=null){
            if(pins.Any(p=>r.Tool.Declaration.ResultType(p.Source)!=p.Type))
                throw new InvalidDataException("Display port type changed");
            args["readouts"]=JsonSerializer.SerializeToNode(pins.Select(p=>new{p.Source,p.Label}),Web);
        }
        return args;
    }

    static JsonObject ChatSchema(bool edit)
    {
        var spec=new JsonObject{["actionId"]=String(32),["binding"]=String(32),["version"]=new JsonObject{["type"]="integer",["minimum"]=0}};
        if(edit){
            spec["title"]=String(64);spec["button"]=String(48);spec["result"]=String(48);spec["resultSource"]=String(128);spec["readouts"]=ReadoutSchema();
            spec["controls"]=new JsonObject{["type"]="array",["minItems"]=0,["maxItems"]=8,
                ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                    ["required"]=new JsonArray("name","label","kind"),
                    ["properties"]=new JsonObject{["name"]=String(128),["label"]=String(48),
                        ["kind"]=new JsonObject{["enum"]=JsonSerializer.SerializeToNode(NativeContextAction.ControlNames)}}}};
        }
        return spec;
    }

    static ChatPanel ParsePanel(Registration r,JsonObject args)
    {
        var signature=r.Tool.Declaration.Inputs;
        if(args["controls"] is not JsonArray {Count:<=8} rows||rows.Count!=signature.Length||rows.Count==0&&r.Tool.Linked==null)throw new InvalidDataException();
        var names=new HashSet<string>(StringComparer.Ordinal);
        var list=new List<ChatControl>();
        foreach(var entry in rows)
        {
            if(entry is not JsonObject row)throw new InvalidDataException();
            Shape(row,"name","label","kind");
            var name=Text(row,"name",128);var kind=Text(row,"kind",16);
            if(!names.Add(name)||!signature.Any(a=>a.Name==name&&
                NativeContextAction.InputKinds(a.Type).Contains(kind,StringComparer.Ordinal)))
                throw new InvalidDataException("One matching control per input required");
            list.Add(new(name,ControlLabel(row,"label",48),kind));
        }
        string? source=Optional(args,"resultSource",128);
        _=r.Tool.Declaration.ResultType(source);
        return new(ControlLabel(args,"title",64),ControlLabel(args,"button",48),ControlLabel(args,"result",48),list.ToArray(),source,ParseReadouts(r,args,source));
    }

    static object ChangeChat(Scope s,string client,JsonObject args,bool preview=false)
    {
        bool edit=Text(args,"operation",16)=="setChat";
        Shape(args,["operation",..ChatSchema(edit).Select(pair=>pair.Key)]);
        var r=Require(s,client,Text(args,"actionId",32));
        var key=Text(args,"binding",32);
        var b=s.Chats.Values.SingleOrDefault(x=>x.Id==key&&x.Action==r);
        if(b is null||!b.Current(s)||args["version"]?.GetValue<int>()!=b.Version)
            throw new McpRefusal("operation_refused");
        if(b.FixedPanel)throw new McpRefusal("panel_locked");
        if(b.Run?.Result.Status is "preparing" or "awaiting-approval" or "executing")
            throw new McpRefusal("view_changed_or_busy");
        ChatPanel? panel=null;
        if(edit)panel=ParsePanel(r,args);
        else if(b.Panel is null)throw new InvalidDataException();
        if(preview)return new{effect=edit?"set_chat_panel":"remove_chat_panel",binding=b.Id,b.Version,
            previous=b.Panel,proposed=panel,invalidate=new[]{"published_snapshot","previous_panel_version","object_menu"},
            otherViewsChanged=false,requires=Array.Empty<string>()};
        b.Clear();b.ForgetMenu(s);b.Panel=panel;b.Version++;
        // The idempotency receipt never includes a previously shared snapshot.
        return new{binding=b.Id,b.Version,installed=edit};
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ChatRequest(string Id,string Actor,string Operation,string? Instance=null,string? ActionId=null,
        string? Binding=null,int? Version=null,int? Sequence=null,JsonObject? Inputs=null,
        string? ToolId=null,long? ShelfVersion=null,string? Name=null,string? PairCode=null,string? ViewId=null,string? Digest=null,int? MenuVersion=null);

    internal IResult ChatEditor(ChatRequest req,string instance,string owner,Func<bool> permitted,Action<string,string> promote,Func<Invocation,IResult> submit)
    {
        lock(gate)
        {
            Expire();
            if(disposed||scope is not {AllowActions:true} s||s.Project!=req.Id||!permitted())return Results.Conflict();
            foreach(var pair in s.Chats.ToArray())
                if(!pair.Value.Current(s)){pair.Value.Closed=true;pair.Value.ForgetMenu(s);s.Chats.Remove(pair.Key);}
            s.Chats.TryGetValue(req.Actor,out var b);
            if(req.Operation=="status")
                return Results.Json(new{instance,actions=s.Actions.Values.Where(r=>Live(s,r)&&
                    !s.Chats.Values.Any(other=>other!=b&&other.Action==r))
                    .Select(r=>new{actionId=r.Id,r.Task,inputLinks=r.Tool.Linked?.Labels(),referencePins=r.Tool.References?.Pins,referenceFields=r.Tool.References?.Fields,r.Tool.Function,r.Tool.Signature,r.Tool.Target,r.Tool.Revision,
                        request=b==null?PendingPanel(r,owner,instance):null}).ToArray(),
                    actionId=b?.Action.Id,chat=b?.Read(),
                    parameters=b?.Action.Tool.Declaration.Inputs.Select(i=>new{i.Name,i.Type})});
            if(req.Instance!=instance)return Results.Conflict();
            if(req.Operation is "share-wiring" or "match-wiring" or "library" or "store" or "replace" or "replace-chat" or "restore" or "restore-panel" or "delete" or "review-update" or "apply-update")
                return PersonalTools(s,b,req,instance,owner,permitted,promote);
            if(req.Operation is "approve-panel" or "decline-panel")
                return DecidePanel(s,req,b,owner,instance,permitted);
            if(req.Operation=="bind"&&req.ActionId is {} id&&s.Actions.TryGetValue(id,out var registration)&&
                registration.Saved is null&&registration.PanelRequest is not {State:"pending"}&&Live(s,registration)&&b is null&&!s.Chats.Values.Any(x=>x.Action==registration)){
                s.Chats.Add(req.Actor,new(req.Actor,instance,registration,permitted));
                return Results.Json(new{bound=true});
            }
            if(b is null||b.Id!=req.Binding||b.Instance!=instance||b.Action.Id!=req.ActionId)return Results.Conflict();
            if(req.Operation=="revoke"){
                if(b.FixedPanel&&b.Action.PanelRequest is {} approved)approved.State="revoked";
                if(b.Action.Saved!=null)b.Action.Disconnect();
                b.Closed=true;b.ForgetMenu(s);b.Clear();s.Chats.Remove(req.Actor);
                return Results.Json(new{bound=false});
            }
            if(req.Version!=b.Version||req.Sequence!=b.Sequence||b.Panel is null)return Results.Conflict();
            if(req.Operation is "approve-menu" or "decline-menu" or "revoke-menu")return DecideMenu(s,b,req);
            if(req.Operation=="clear"){b.Clear();return Results.Json(new{cleared=true});}
            if(b.Run?.Result.Status is "preparing" or "awaiting-approval" or "executing")return Results.Conflict();
            if(req.Operation is not ("publish" or "invoke")||req.Inputs is not {} inputs)return Results.BadRequest();
            var tool=b.Action.Tool;
            var context=s.State.ValidateHomeContext(tool.Bind(inputs),tool.Revision,tool);
            var copy=JsonSerializer.SerializeToElement(inputs);
            if(req.Operation=="publish"){
                b.Clear();b.Inputs=copy;return Results.Json(new{published=true});
            }
            string request=Guid.NewGuid().ToString("N");
            var call=new Invocation(b.Action.Client,request,b.Action.Id,tool,context,()=>b.Run?.Id==request&&b.Current(s),b.Action.Revoked,b.Panel.ResultSource,b.UnitIdentity,b.Panel.Readouts);
            // Hold the grant lock through admission. An unsuccessful submission
            // must not replace an existing publication or a running request.
            var prior=b.Run;
            b.Run=call;
            try{
                var result=submit(call);
                if(call.Result.Status!="pending"){b.Inputs=copy;b.Sequence++;}
                return result;
            }
            finally{if(call.Result.Status=="pending")b.Run=prior;}
        }
    }
}
