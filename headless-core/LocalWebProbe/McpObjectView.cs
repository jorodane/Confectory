using Confectory.Headless.Legacy;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// A client may supply data bindings, never script, HTML, file names or permissions.
// Ownership stays with its live Action. No journal or durable pack View is created.
internal sealed record HelperControl(string Name,string Type,string Label,string? Field);
internal sealed record HelperEditor(string ViewId,string ActionId,string Title,string Layout,string Button,
    string Example,string Schema,string Output,string? Caption,HelperControl[] Controls,string? ResultSource=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        HelperReadout[]? Readouts=null)
{
    public object Describe(HelperAction action)=>new{ViewId,ActionId,Title,Layout,Button,Example,Schema,Output,Caption,Controls,
        inputLinks=action.Linked?.Labels(),referencePins=action.References?.Pins,referenceFields=action.References?.Fields,action.Function,action.Owner,action.Provider,action.Target,action.Revision,ResultSource,Readouts,returnType=action.Declaration.ResultType(ResultSource),lifetime="session"};
}

internal sealed partial class TargetCollaborationProbe
{
    internal sealed record ViewField(string Field,string Type,long Version,JsonElement Value);
    // Discovery exposes declarations only. Use the same owner, schema and field
    // checks again on admission, opening the window and accepting a call.
    string DirectEditorSchema(Role role,string id,HelperAction? tool)
    {
        if(tool!=null&&(tool.References!=null&&id!=tool.Owner||journal.Revision!=tool.Revision)||!role.Read.Contains(id)||!CatalogContains(id)||semantic?.Retired(id)==true||
           Describe(role,id) is not {Kind:"object",Inherited:false,Owner:not null,Schema:{} schema}||
           !role.Read.Contains(schema)||!CatalogContains(schema)||semantic?.Retired(schema)==true)
            throw new InvalidOperationException("Direct object or current grant unavailable");
        return schema;
    }
    bool EditorField(Role role,RevisionTarget key)=>McpTargetVisible(role,key)&&WorkerTargetAllowed(key)&&
        (descriptors[key].Type!="string"||journal.Get(key).Value.GetString()?.Length<=160);

    string? ArrayField(RevisionTarget key)=>CanReplaceCollection(key)?CollectionType(key)+"[]":null;
    internal (string Schema,Dictionary<string,string[]> Fields,bool Truncated) EditorSurface(string example,HelperAction? tool=null)
    {
        lock(gate)
        {
            var role=McpRole();
            var schema=DirectEditorSchema(role,example,tool);
            var fields=journal.Targets(example).OrderBy(t=>t.FieldId,StringComparer.Ordinal)
                .Where(k=>EditorField(role,k)||ArrayField(k)!=null).Take(129).ToArray();
            // Do not choose between same-type fields or infer a binding by label.
            var choices=fields.Take(128).GroupBy(k=>ArrayField(k)??descriptors[k].Type)
                .ToDictionary(g=>g.Key,g=>g.Select(k=>k.FieldId).ToArray(),StringComparer.Ordinal);
            return (schema,choices,fields.Length>128);
        }
    }
    static string[] EditorKinds(string type)=>type=="int"?["integer"]:type=="bool"?["toggle","choice"]:ValueArrayContract.Supports(type)?[type]:[];
    internal static string? EditorReason(NativeContextAction d,Dictionary<string,string[]> choices)=>
        d.Inputs.Length is <1 or >8||d.Inputs.Any(p=>EditorKinds(p.Type).Length==0)?"requires_1_to_8_supported_inputs":
        !d.Inputs.Any(i=>choices.ContainsKey(i.Type))?"no_direct_input_field":
        !choices.ContainsKey(d.ReturnType)&&!d.Outputs.Any(o=>choices.ContainsKey(o.Type))?"no_direct_result_field":null;

    internal object EditorBindings(HelperAction tool,string example)
    {
        lock(gate)
        {
            var (schema,choices,more)=EditorSurface(example,tool);
            var d=tool.Declaration;
            var inputs=d.Inputs.Select((p,index)=>{
                string label=p.Name.Length<=48?p.Name:"입력 "+(index+1);
                var kinds=EditorKinds(p.Type);
                return new{p.Name,p.Type,editor=new{p.Name,label},chat=new{p.Name,label,kind=kinds.FirstOrDefault()},kinds};
            }).ToArray();
            var results=new[]{new{source="$return",type=d.ReturnType}}.Concat(
                d.Outputs.Select(p=>new{source=p.Name,type=p.Type})).ToArray();
            var reason=EditorReason(d,choices);
            return new{example,schema,fieldsByType=choices,more,inputs,results,reason,layouts=NativeProjectView.Layouts,
                next=reason!=null?"workspace_inspect another direct object or use explicit invoke":
                    "registerView: choose a layout from layouts and a field from fieldsByType[type] for at least one editor input. Choose resultSource and same-type output. Optional readouts [{source,label}] display other results without field writes. Optional string caption. To update, pass the current replaceViewId.",
                chatNext="Use chat controls with setChat and an explicit resultSource after owner pairing. Use the binding and version from workspace_changes(actionId)."};
        }
    }
    internal ViewField[] ViewFields(HelperEditor view,string id,HelperAction tool,bool checkOnly=false,bool forClient=false)
    {
        lock(gate)
        {
            var role=McpRole();
            if(DirectEditorSchema(role,id,tool)!=view.Schema||DirectEditorSchema(role,view.Example,tool)!=view.Schema||
               Describe(role,id).Owner!=Describe(role,view.Example).Owner)
                throw new InvalidOperationException("Object or direct schema unavailable");
            var fields=new Dictionary<string,ViewField>(StringComparer.Ordinal);
            void Add(string name,string type)
            {
                var key=new RevisionTarget(id,name);
                if(forClient&&!McpTargetVisible(role,key))throw new InvalidOperationException("Field unavailable");
                if(ValueArrayContract.Supports(type)&&ArrayField(key)==type)
                {
                    var entry=journal.Get(key);
                    var items=TypedDataCatalog.EffectiveNative(entry.Value)!.Value;
                    _=ValueArrayContract.Decode(type,items);
                    if(!checkOnly)fields[name]=new(name,type,entry.Version,items.Clone());
                    return;
                }
                if(!EditorField(role,key)||descriptors[key].Type!=type)
                    throw new InvalidOperationException("Direct editable scalar required");
                if(checkOnly)return;
                var saved=journal.Get(key);
                fields[name]=new(name,type,saved.Version,saved.Value.Clone());
            }
            Add(view.Output,tool.Declaration.ResultType(view.ResultSource));
            foreach(var c in view.Controls)if(c.Field!=null)Add(c.Field,c.Type);
            if(view.Caption!=null)Add(view.Caption,"string");
            return fields.Values.ToArray();
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    sealed record EditorRun(string View,string Object,Invocation Call,string? MenuTicket);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ViewRequest(string Id,string ViewId,string ObjectId,string Operation,
        JsonObject? Inputs=null,string? RequestId=null,string? MenuTicket=null);
    static JsonObject EditorSchema()=>new(){
        ["actionId"]=String(32),["replaceViewId"]=String(32),["example"]=String(512),["schema"]=String(512),["title"]=String(64),
        ["layout"]=new JsonObject{["enum"]=JsonSerializer.SerializeToNode(NativeProjectView.Layouts)},
        ["button"]=String(48),["resultSource"]=String(128),["readouts"]=ReadoutSchema(),["output"]=String(128),["caption"]=String(128),
        ["controls"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=8,
            ["items"]=new JsonObject{["type"]="object",["properties"]=new JsonObject{
                ["name"]=String(128),["label"]=String(48),["field"]=String(128)},
                ["required"]=new JsonArray("name","label"),["additionalProperties"]=false}}
    };
    static string ControlLabel(JsonObject item,string key,int max)
        {
            string label=Text(item,key,max);
            if(string.IsNullOrWhiteSpace(label)||label.Any(c=>char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format))
                throw new InvalidDataException("Visible label required");
            return label;
        }
    sealed record EditorPlan(Registration Owner,HelperEditor View,HelperEditor? Previous)
    {
        public object Impact()=>new{effect=Previous==null?"add_session_view":"replace_session_view",replaceViewId=Previous?.ViewId,
            previous=Previous==null?null:Template(Previous),proposed=Template(View),
            previousAction=Previous?.ActionId,inputActionId=Owner.Id,
            namedInputs=Owner.Tool.Linked?.Labels(),
            resultType=Owner.Tool.Declaration.ResultType(View.ResultSource),
            invalidate=Previous==null?Array.Empty<string>():new[]{"previous_view_handle","unapplied_results"},
            otherViewsChanged=false,chatChanged=false,application="owner_private_draft",requires=Array.Empty<string>()};
    }
    static EditorPlan PlanEditor(Scope s,string client,JsonObject action,Registration? previous=null)
    {
        Shape(action,"operation","actionId","example","schema","title","layout","button","controls","output","caption","resultSource","readouts","replaceViewId");
        var r=Require(s,client,Text(action,"actionId",32));
        var layout=NativeProjectView.Layout(Text(action,"layout",32));
        var args=r.Tool.Declaration.Inputs;
        var replace=action.ContainsKey("replaceViewId")?Text(action,"replaceViewId",32):null;
        if(!Live(s,r)||(replace==null&&s.Editors.Count>=12)||layout is null||
            action["controls"] is not JsonArray {Count:>=1 and <=8} rows||rows.Count!=args.Length)
            throw new McpRefusal("operation_refused");
        var names=new HashSet<string>(StringComparer.Ordinal);
        var controls=new List<HelperControl>();
        foreach(var item in rows)
        {
            if(item is not JsonObject row)throw new InvalidDataException();
            Shape(row,"name","field","label");
            string name=Text(row,"name",128);
            if(!names.Add(name)||!args.Any(a=>a.Name==name))throw new InvalidDataException("Exact parameter required");
            controls.Add(new(name,args.Single(a=>a.Name==name).Type,ControlLabel(row,"label",48),Optional(row,"field",128)));
        }
        if(!controls.Any(c=>c.Field!=null))throw new InvalidDataException("Bind a confirmed property");
        var primary=Optional(action,"resultSource",128);
        var view=new HelperEditor(Guid.NewGuid().ToString("N"),r.Id,ControlLabel(action,"title",64),layout,ControlLabel(action,"button",48),
            Text(action,"example"),Text(action,"schema"),Text(action,"output",128),Optional(action,"caption",128),controls.ToArray(),primary,ParseReadouts(r,action,primary));
        s.State.ViewFields(view,view.Example,r.Tool);
        // Opaque session IDs double as compare-and-swap tokens. An open old
        // window keeps its local draft but cannot invoke or apply a stale result.
        if(replace!=null){
            if(!s.Editors.TryGetValue(replace,out var old)||old.ActionId!=(previous??r).Id||old.Schema!=view.Schema||
               old.Example!=view.Example||EditorBusy(s,replace))
                throw new McpRefusal("view_changed_or_busy");
        }
        return new(r,view,replace==null?null:s.Editors[replace]);
    }
    // All validation and response construction precedes the swap under the
    // bridge gate. A stale revision can never make the new handles executable.
    static object[] InstallEditors(Scope s,EditorPlan[] plans,bool preview)
    {
        var first=plans[0].Owner.Tool;
        if(plans.Any(p=>p.Owner.Tool.Revision!=first.Revision||p.Owner.Tool.Target!=first.Target||!Live(s,p.Owner))||
            plans.Select(p=>p.View.ViewId).Distinct().Count()!=plans.Length||plans.Any(p=>s.Editors.ContainsKey(p.View.ViewId)))
            throw new McpRefusal("operation_refused");
        if(preview)return plans.Select(p=>p.Impact()).ToArray();
        var result=plans.Select(p=>p.View.Describe(p.Owner.Tool)).ToArray();
        foreach(var p in plans){
            if(p.Previous!=null)RetireView(s,p.Previous.ViewId);
            s.Editors.Add(p.View.ViewId,p.View);
        }
        return result;
    }
    static object RegisterEditor(Scope s,string client,JsonObject action,bool preview=false)=>
        InstallEditors(s,[PlanEditor(s,client,action)],preview)[0];
    static object[] OwnerEditors(Scope? s)
    {
        if(s is null)return [];
        var live=s.Editors.Values.Select(v=>s.Actions[v.ActionId]).DistinctBy(r=>r.Id).Where(r=>Live(s,r)).Select(r=>r.Id).ToHashSet();
        return s.Editors.Values.Where(v=>live.Contains(v.ActionId)).Select(v=>v.Describe(s.Actions[v.ActionId].Tool)).ToArray();
    }

    // Start with an actual object, before the caller knows an Action or View ID.
    // The bridge lock protects registrations. Each use still goes through the
    // ordinary register / preview / install / invocation checks.
    static object EditorDiscovery(Scope s,string client,JsonObject args)
    {
        Shape(args,"scopeId","projectId","example","query","target","startAt");
        if(!s.AllowActions||s.Channel!=null||s.ReadOnly)throw new McpRefusal("operation_refused");
        var id=Text(args,"example");
        var words=(Optional(args,"query",128)??"").Normalize().Split(' ',StringSplitOptions.RemoveEmptyEntries);
        var target=Optional(args,"target",16);
        int skip=args["startAt"]?.GetValue<int>()??0;
        if(skip<0)throw new McpRefusal("operation_refused");
        long revision=s.State.ToolRevision;
        if(revision<0)throw new McpRefusal("direct_view_unavailable");
        var (schema,fields,truncated)=s.State.EditorSurface(id);
        var matches=new List<object>();
        var existing=new HashSet<(string,string,string,string,string)>();
        bool NeedsTarget(string name)=>target==null||name==target;
        void Offer(HelperAction tool,Registration? registration,object? create)
        {
            if(tool.Revision!=revision||!NeedsTarget(tool.Target)||tool.References!=null&&tool.Owner!=id)return;
            var key=(tool.Owner,tool.Function,tool.Provider,tool.Signature,tool.Target);
            if(registration==null&&!existing.Add(key))return;
            // Pinned or linked registrations can have different effective pins.
            if(registration!=null&&tool.Linked==null&&tool.References==null)existing.Add(key);
            var d=tool.Declaration;
            var direct=new List<object>();
            var adapt=new List<object>();
            var titles=new List<string>();
            if(registration!=null)foreach(var view in s.Editors.Values.Where(v=>v.ActionId==registration.Id))
            {
                try
                {
                    if(view.Schema==schema){
                        s.State.ViewFields(view,id,tool,checkOnly:true);
                        direct.Add(new{view.ViewId,view.Title,view.Layout,view.Output,view.ResultSource});
                    }
                    else{
                        if(tool.References!=null||!fields.ContainsKey(d.ResultType(view.ResultSource))||
                           view.Caption!=null&&!fields.ContainsKey("string")||
                           view.Controls.Any(c=>c.Field!=null&&!fields.ContainsKey(c.Type)))continue;
                        s.State.CheckAdaptation(view,id,schema,tool);
                        s.State.ViewFields(view,view.Example,tool,checkOnly:true);
                        adapt.Add(new{view.ViewId,view.Title,view.Layout,view.ResultSource});
                    }
                    titles.Add(view.Title);
                }
                catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or JsonException){continue;}
            }
            if(direct.Count==0&&adapt.Count==0&&TargetCollaborationProbe.EditorReason(d,fields)!=null)return;
            string search=string.Join(" ",tool.Owner,tool.Function,tool.Provider,tool.Signature,
                string.Join(" ",titles),string.Join(" ",d.Inputs.Concat(d.Outputs).Select(p=>p.Name))).Normalize();
            if(!words.All(w=>search.Contains(w,StringComparison.OrdinalIgnoreCase)))return;
            matches.Add(new{tool.Function,tool.Owner,tool.Target,tool.Signature,tool.PackVersion,
                actionId=registration?.Id,registration=create,views=direct,templates=adapt,
                next=registration==null?"register":direct.Count>0?"reuse":adapt.Count>0?"adaptView":"registerView"});
        }
        foreach(var r in s.Actions.Values.Where(r=>r.Client==client&&NeedsTarget(r.Tool.Target)&&Live(s,r)))
            Offer(r.Tool,r,null);
        foreach(var (task,receipt) in s.Receipts){
            if(receipt.Revision!=revision||!NeedsTarget(receipt.Target))continue;
            foreach(var t in Options(s,client,task)){
                var registration=new JsonObject{["operation"]="register",["task"]=task,["owner"]=t.Owner,
                    ["function"]=t.Function,["provider"]=t.Provider,["target"]=t.Target,["revision"]=revision};
                if(t.PackVersion!=null){registration["packVersion"]=t.PackVersion;registration["signature"]=t.Signature;}
                Offer(t,null,registration);
            }
        }
        if(s.Context is {} first)foreach(var c in s.Additional.Prepend(first))
            foreach(var (name,build) in s.Builds){
                if(build.Revision!=revision||build.Status!="completed"||!NeedsTarget(name)||
                    s.State.LoanedContext(c,name) is not {} declaration)continue;
                Offer(new(c.Owner,c.Function,c.Provider,c.Signature,revision,name,declaration,s.State.ContextGraph(declaration))
                    {ExistingContext=true},null,new{operation="registerContext",c.Owner,c.Function,c.Provider,c.Signature,revision,target=name});
            }
        if(s.State.ToolRevision!=revision||s.Closed||s.Expires<=DateTimeOffset.UtcNow)
            throw new McpRefusal("direct_view_unavailable");
        var workshop=WorkshopMatches(s,client,id,words,target).ToArray();
        var page=matches.Skip(skip).Take(6).ToArray();
        return new{example=id,schema,revision,fieldsTruncated=truncated,matches=page,workshop,
            startAt=skip+page.Length<matches.Count?skip+page.Length:(int?)null,
            next="Choose only your active Action or send one registration unchanged to workspace_stage(action). Inspect workspace_changes(actionId,example) for typed ports. For a matching view use workspace_changes(actionId,viewId,example) to call with confirmed fields, or preview explicit adaptView links for templates. Calls require approval."};
    }

    // Home-only. Browser inputs and output from UI jobs are not MCP call receipts.
    internal IResult UseEditor(ViewRequest request,Func<Invocation,IResult> submit)
    {
        lock(gate)
        {
            Expire();
            if(disposed||scope is not {AllowActions:true} s||s.Project!=request.Id||
                request.ViewId is null||request.ObjectId is not {Length:>0 and <=512})return Results.Conflict();
            if(request.Operation?.StartsWith("workshop-",StringComparison.Ordinal)==true)return DecideWorkshop(s,request);
            if(request.Operation=="list"&&request.ViewId==""&&request.Inputs==null&&request.RequestId==null){
                // Resolve only current session declarations (bounded by the existing
                // editor limit). Never send example IDs, fields or private values.
                var choices=new List<object>();
                foreach(var item in s.Workshop.Values){
                    if(!FitsWorkshop(s,item,request.ObjectId))continue;
                    var t=item.Owner.Tool;var command=item.View;
                    choices.Add(new{command.ViewId,command.Title,workshop=true,t.Function,t.Target,t.Revision,command.Output});
                }
                foreach(var group in s.Editors.Values.GroupBy(v=>v.ActionId)){
                    if(!s.Actions.TryGetValue(group.Key,out var registration)||!Live(s,registration))continue;
                    var tool=registration.Tool;
                    foreach(var item in group){
                        try{s.State.ViewFields(item,request.ObjectId,tool,checkOnly:true);}
                        catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or JsonException){continue;}
                        var history=History(s,registration,item);
                        var owner=MenuOwner(s,registration,item);
                        choices.Add(new{item.ViewId,item.Title,
                            menu=owner?.Menu is {} menu?new{owner.Actor,menu.Label,menu.Ticket}:null,
                            history=history==null?null:new{history.Redo,titles=history.Current.Select(v=>v.Title)},
                            pins=tool.Linked?.Labels(),item.Layout,item.Output,item.ResultSource,item.Readouts,
                            resultType=tool.Declaration.ResultType(item.ResultSource),tool.Function,tool.Target,tool.Revision,
                            inputs=item.Controls.Select(c=>new{c.Name,c.Field,c.Type})});
                    }
                }
                return Results.Json(choices);
            }
            HelperEditor? view;
            Registration? r;
            if(s.Workshop.TryGetValue(request.ViewId,out var shared)){
                if(request.MenuTicket!=null||request.Operation is not ("open" or "invoke" or "result")||
                   !FitsWorkshop(s,shared,request.ObjectId))return Results.Conflict();
                view=shared.View;r=shared.Owner;
            }else if(!s.Editors.TryGetValue(request.ViewId,out view)||!s.Actions.TryGetValue(view.ActionId,out r)||!Live(s,r))
                return Results.Conflict();
            var menuOwner=request.MenuTicket==null?null:MenuOwner(s,r,view);
            if(request.MenuTicket is {} ticket&&(request.Operation is not ("open" or "invoke" or "result")||
               menuOwner?.Menu?.Ticket!=ticket))return Results.Conflict();
            if(request.Operation is "bindings" or "rebind" or "undoBindings" or "redoBindings"){
                // Owner path. Never accept an Action/client ID, a batch, or a
                // project edit here. Check both the template and this instance.
                if(request.RequestId!=null||s.ReadOnly||s.Channel!=null)return Results.Conflict();
                try{
                    s.State.ViewFields(view,request.ObjectId,r.Tool,checkOnly:true);
                    if(request.Operation=="bindings"&&request.Inputs==null){
                        var contract=JsonSerializer.SerializeToNode(s.State.EditorBindings(r.Tool,request.ObjectId),Web)!.AsObject();
                        contract["modes"]=JsonSerializer.SerializeToNode(InputModes(s,view,r),Web);
                        return Results.Json(contract);
                    }
                    if(request.Operation is "undoBindings" or "redoBindings"&&request.Inputs==null){
                        ReplayChange(s,r,view,request.Operation=="redoBindings",request.ObjectId);
                        return Results.Json(new{restored=true});
                    }
                    if(request.Operation!="rebind"||request.Inputs is not {} change)return Results.BadRequest();
                    Shape(change,"links","readouts","mode");
                    var spec=(JsonObject)change.DeepClone();
                    if(spec.ContainsKey("mode")){
                        var variantKey=Text(spec,"mode",64);
                        spec["inputActionId"]=Variants(s,view,r).Single(n=>ChoiceKey(view,n)==variantKey).Id;
                        spec.Remove("mode");
                    }
                    spec["actionId"]=r.Id;spec["viewId"]=view.ViewId;
                    var plan=PlanRebind(s,r.Client,spec);
                    s.State.ViewFields(plan.View,request.ObjectId,plan.Owner.Tool,checkOnly:true);
                    CommitRebind(s,[plan],false);
                    return Results.Json(new{viewId=plan.View.ViewId});
                }
                catch(Exception e) when(e is McpRefusal or InvalidOperationException or InvalidDataException or
                        JsonException or ArgumentException or KeyNotFoundException){return Results.Conflict();}
            }
            if(request.Operation=="remove"&&request.Inputs==null&&request.RequestId==null){
                s.State.ViewFields(view,request.ObjectId,r.Tool,checkOnly:true);
                try{return Results.Json(RemoveEditor(s,r,view));}
                catch(McpRefusal){return Results.Conflict();}
            }
            var fields=s.State.ViewFields(view,request.ObjectId,r.Tool);
            if(request.Operation=="open"&&request.Inputs is null&&request.RequestId is null)
                return Results.Json(new{presentation=NativeProjectView.ForSession(view.ViewId,view.Title,request.ObjectId,view.Layout),
                    view=view.Describe(r.Tool),fields});
            if(request.Operation=="result"&&request.Inputs is null&&request.RequestId is {} key&&
                s.EditorRuns.TryGetValue(key,out var previous)&&previous.View==view.ViewId&&previous.Object==request.ObjectId&&previous.MenuTicket==request.MenuTicket)
                return Results.Json(previous.Call.View());
            if(request.Operation!="invoke"||request.Inputs is not {} controls||request.RequestId is null||
                !Guid.TryParseExact(request.RequestId,"N",out _)||s.EditorRuns.Count>=32||s.EditorRuns.ContainsKey(request.RequestId))
                return Results.Conflict();
            var args=new JsonObject();
            foreach(var c in view.Controls)
            {
                if(c.Field is {} field)args.Add(c.Name,JsonNode.Parse(fields.Single(f=>f.Field==field).Value.GetRawText()));
                else if(controls[c.Name] is {} input)args.Add(c.Name,input.DeepClone());
                else return Results.BadRequest();
            }
            if(controls.Count!=view.Controls.Count(c=>c.Field==null))return Results.BadRequest();
            var context=s.State.ValidateHomeContext(r.Tool.Bind(args),r.Tool.Revision,r.Tool);
            bool Current()=>menuOwner==null?Live(s,r):menuOwner.Menu?.Ticket==request.MenuTicket&&menuOwner.Current(s);
            var call=new Invocation(r.Client,request.RequestId,r.Id,r.Tool,context,Current,r.Revoked,view.ResultSource,ShelfIdentity(s,r),view.Readouts);
            var result=submit(call);
            if(call.Result.Status!="pending")s.EditorRuns.Add(call.Id,new(view.ViewId,request.ObjectId,call,request.MenuTicket));
            return result;
        }
    }
}
