using System.Text.Json;
using System.Text.Json.Nodes;

// The project index never contains private UI. Join its schema projection with
// the requesting client's one live registration only for this response.
internal sealed partial class TargetCollaborationProbe
{
    internal void CheckAdaptation(HelperEditor source,string example,string schema,HelperAction tool)
    {
        lock(gate)
        {
            var role=McpRole();
            if(DirectEditorSchema(role,source.Example,tool)!=source.Schema||
               DirectEditorSchema(role,example,tool)!=schema||
               Describe(role,example).Owner!=Describe(role,source.Example).Owner)
                throw new InvalidOperationException("Direct object scope changed");
        }
    }
    internal object BindingImpact(HelperAction tool,string example,JsonElement addition,
        IEnumerable<HelperEditor> editors,object? chat)
    {
        lock(gate)
        {
            var role=McpRole();
            string schema=DirectEditorSchema(role,example,tool);
            if(ProjectImpact(role,schema,addition) is not {} impact)throw new InvalidOperationException();
            var views=editors.Where(v=>v.Schema==schema).Select(v=>{
                // A template may also serve other instances. Check both before
                // offering any binding, without returning their contents.
                ViewFields(v,example,tool);
                return new{v.ViewId,inputs=v.Controls.Select(c=>new{port=c.Name,c.Type,c.Field}).ToArray(),
                    result=new{source=v.ResultSource??"$return",field=v.Output,type=tool.Declaration.ResultType(v.ResultSource)},
                    v.Readouts,caption=v.Caption};
            }).ToArray();
            return new{tool.Function,tool.Signature,tool.Revision,example,impact,views,chat,
                directAction="explicit arguments only",requiredRebindings=0,
                next="Check impact.addition.operation. Only the owner can confirm the field. Keep desired templates explicitly in Home before changing revision. Rebuild and reconnect eligible tools with owner approval. Recheck workspace_changes(actionId,example) before rebindView. Graphs may require fresh review."};
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    static object AdditionImpact(Scope s,Registration r,JsonObject args)
    {
        Shape(args,"scopeId","projectId","actionId","example","checkAddition");
        if(!Live(s,r)||s.ReadOnly||args["checkAddition"] is not JsonObject field)
            throw new McpRefusal("operation_refused");
        Shape(field,"name","type","value");
        var panel=s.Chats.Values.FirstOrDefault(b=>b.Action==r&&b.Current(s))?.Panel;
        var chat=panel==null?null:new{inputs=panel.Controls.Select(c=>c.Name).ToArray(),
            panel.Readouts,result=panel.ResultSource??"$return",source="controls only",fieldBindings=0};
        try{
            return s.State.BindingImpact(r.Tool,Text(args,"example"),JsonSerializer.SerializeToElement(field),
                s.Editors.Values.Where(v=>v.ActionId==r.Id),chat);
        }catch(InvalidOperationException){throw new McpRefusal("direct_view_unavailable");}
    }

    // Copy presentation and control order only. The source handle is never
    // rebound across schemas and no values, ownership or grants are cloned.
    static JsonObject AdaptSchema()
    {
        var schema=RebindRow(true);
        schema.Remove("readouts");
        schema["links"]!["minItems"]=1;
        schema["example"]=String(512);
        schema["schema"]=String(512);
        schema["links"]!["items"]!["properties"]!.AsObject().Remove("source");
        return schema;
    }
    static object AdaptEditor(Scope s,string client,JsonObject args,bool preview=false)
    {
        Shape(args,"operation","actionId","viewId","example","schema","links");
        var r=Require(s,client,Text(args,"actionId",32));
        if(!Live(s,r)||r.Tool.References!=null||!s.Editors.TryGetValue(Text(args,"viewId",32),out var source)||
           source.ActionId!=r.Id)throw new McpRefusal("view_changed_or_busy");
        var example=Text(args,"example");
        var schema=Text(args,"schema");
        if(source.Schema==schema||args["links"] is not JsonArray {Count:>=1 and <=10} links)
            throw new McpRefusal("new_schema_required");
        s.State.CheckAdaptation(source,example,schema,r.Tool);
        var required=source.Controls.Where(c=>c.Field!=null).Select(c=>c.Name).ToHashSet(StringComparer.Ordinal);
        required.Add("$result");
        if(source.Caption!=null)required.Add("$caption");
        var fields=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var item in links){
            if(item is not JsonObject link)throw new McpRefusal("binding_contract");
            Shape(link,"port","field");
            var port=Text(link,"port",128);
            if(!required.Remove(port))throw new McpRefusal("binding_contract");
            fields.Add(port,Text(link,"field",128));
        }
        if(required.Count>0)throw new McpRefusal("binding_contract");
        var candidate=source with{Example=example,Schema=schema,Output=fields["$result"],Caption=fields.GetValueOrDefault("$caption"),
            Controls=source.Controls.Select(c=>c with{Field=fields.GetValueOrDefault(c.Name)}).ToArray()};
        var plan=PlanEditor(s,client,EditorArgs(r,Template(candidate)));
        return InstallEditors(s,[plan],preview)[0];
    }

    static object RemoveEditor(Scope s,Registration r,HelperEditor view,bool preview=false)
    {
        if(view.ActionId!=r.Id||!Live(s,r)||s.EditorRuns.Values.Any(run=>run.View==view.ViewId&&
              run.Call.Result.Status is "preparing" or "awaiting-approval" or "executing"))
            throw new McpRefusal("view_changed_or_busy");
        var report=new{effect="remove_session_view",view.ViewId,view.Schema,view.Title,
            removed=!preview,otherViewsChanged=false,chatChanged=false,shelfChanged=false,projectChanged=false};
        if(!preview)s.Editors.Remove(view.ViewId);
        return report;
    }
    static object RemoveEditor(Scope s,string client,JsonObject args,bool preview=false)
    {
        Shape(args,"operation","actionId","viewId");
        var r=Require(s,client,Text(args,"actionId",32));
        if(!s.Editors.TryGetValue(Text(args,"viewId",32),out var view))
            throw new McpRefusal("view_changed_or_busy");
        return RemoveEditor(s,r,view,preview);
    }

    static JsonObject RebindRow(bool adapt=false)
    {
        var displays=ReadoutSchema();
        displays["minItems"]=0;
        var row=new JsonObject{
        ["readouts"]=displays,
        ["actionId"]=String(32),["viewId"]=String(32),
        ["links"]=new JsonObject{["type"]="array",["minItems"]=0,["maxItems"]=10,
            ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                ["required"]=new JsonArray("port","field"),["properties"]=new JsonObject{
                    ["port"]=String(128),["field"]=String(128),["source"]=String(128)}}}};
        if(!adapt){
            row["inputActionId"]=String(32);
            row["links"]!["items"]!["properties"]!["field"]=new JsonObject{
                ["oneOf"]=new JsonArray(String(128),new JsonObject{["type"]="null"})};
        }
        return row;
    }
    static JsonObject RebindSchema()
    {
        var row=RebindRow();
        row["also"]=new JsonObject{["type"]="array",["minItems"]=1,["maxItems"]=7,
            ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
                ["required"]=new JsonArray("actionId","viewId","links"),["properties"]=RebindRow()}};
        return row;
    }

    // The opaque view handle pins the whole previous declaration. Derive the
    // rest on the server so callers never have to resubmit unrelated fields.
    static object RebindEditor(Scope s,string client,JsonObject args,bool preview=false)
    {
        Shape(args,"operation","actionId","viewId","links","readouts","also","inputActionId");
        var plans=new List<EditorPlan>{PlanRebind(s,client,args)};
        if(!args.ContainsKey("also"))return CommitRebind(s,[plans[0]],preview)[0];
        if(args["also"] is not JsonArray {Count:>=1 and <=7} others)throw new McpRefusal("binding_contract");
        foreach(var item in others){
            if(item is not JsonObject row)throw new McpRefusal("binding_contract");
            Shape(row,"actionId","viewId","links","readouts","inputActionId");
            plans.Add(PlanRebind(s,client,row));
        }
        if(plans.Select(p=>p.Previous!.ViewId).Distinct().Count()!=plans.Count)throw new McpRefusal("binding_contract");
        var changed=CommitRebind(s,plans.ToArray(),preview);
        return new{views=changed,atomic=true,chatChanged=false,shelfChanged=false,projectChanged=false};
    }
    // A named result is a complete, already linked Action. Never recombine
    // individual receipts, transport their values or bind by function name.
    static bool CompatibleInputs(Scope s,Registration current,Registration next)=>
        current.Client==next.Client&&(current.Id==next.Id||current.Saved==null&&next.Saved==null)&&(current.Tool.Linked?.Destination??current.Id)==(next.Tool.Linked?.Destination??next.Id)
        &&current.Tool.Target==next.Tool.Target&&current.Tool.Revision==next.Tool.Revision&&Live(s,next);
    static HelperControl[] FreeControls(HelperEditor view,Registration next)
    {
        var pins=next.Tool.Declaration.Inputs;
        var kept=view.Controls.Where(c=>pins.Any(p=>p.Name==c.Name&&p.Type==c.Type)).ToList();
        foreach(var p in pins)
            if(!kept.Any(c=>c.Name==p.Name))
                kept.Add(new(p.Name,p.Type,p.Name.Length<=48?p.Name:"입력 "+(kept.Count+1),null));
        return kept.ToArray();
    }
    static string ChoiceKey(HelperEditor view,Registration next)=>Convert.ToHexString(
        System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(view.ViewId+":"+next.Id)));
    static IEnumerable<Registration> Variants(Scope s,HelperEditor view,Registration current)=>
        s.Actions.Values.Where(n=>n.Tool.Declaration.Inputs.Length is >0 and <=8&&CompatibleInputs(s,current,n));
    static object[] InputModes(Scope s,HelperEditor view,Registration r)=>Variants(s,view,r)
        .Select(n=>(object)new{key=ChoiceKey(view,n),selected=n.Id==r.Id,
            inputs=FreeControls(view,n).Select(c=>new{c.Name,c.Field,c.Type}),
            pins=n.Tool.Linked?.Labels()}).ToArray();

    // One reversible binding operation per client in this live scope. Store
    // declarations only. Stale handles do not come back even on undo.
    sealed record EditorChange(HelperEditor[] Current,HelperEditor[] Restore,bool Redo);
    static object[] CommitRebind(Scope s,EditorPlan[] plans,bool preview,bool redo=false)
    {
        var response=InstallEditors(s,plans,preview);
        if(!preview)s.EditorChanges[plans[0].Owner.Client]=new(
            plans.Select(p=>p.View).ToArray(),plans.Select(p=>p.Previous!).ToArray(),redo);
        return response;
    }
    static EditorChange? History(Scope s,Registration r,HelperEditor view)
    {
        if(!s.EditorChanges.TryGetValue(r.Client,out var change)||!change.Current.Contains(view))return null;
        foreach(var v in change.Current)
            if(!s.Editors.ContainsKey(v.ViewId))return null;
        foreach(var v in change.Current.Concat(change.Restore))
            if(!s.Actions.TryGetValue(v.ActionId,out var a)||a.Client!=r.Client||!Live(s,a))return null;
        return change;
    }
    static void ReplayChange(Scope s,Registration r,HelperEditor view,bool redo,string instance)
    {
        if(History(s,r,view) is not {} change||change.Redo!=redo)throw new McpRefusal("view_changed_or_busy");
        var plans=change.Current.Zip(change.Restore,(now,prior)=>{
            var current=Require(s,r.Client,now.ActionId);
            var next=Require(s,r.Client,prior.ActionId);
            if(!CompatibleInputs(s,current,next))throw new McpRefusal("binding_contract");
            var args=EditorArgs(next,Template(prior));
            args["replaceViewId"]=now.ViewId;
            var plan=PlanEditor(s,r.Client,args,current);
            s.State.ViewFields(plan.View,now==view?instance:now.Example,next.Tool,checkOnly:true);
            return plan;
        }).ToArray();
        CommitRebind(s,plans,false,!redo);
    }

    static EditorPlan PlanRebind(Scope s,string client,JsonObject args)
    {
        var r=Require(s,client,Text(args,"actionId",32));
        if(!Live(s,r)||!s.Editors.TryGetValue(Text(args,"viewId",32),out var view)||view.ActionId!=r.Id||
           args["links"] is not JsonArray {Count:<=10} links)
            throw new McpRefusal("view_changed_or_busy");
        var next=args.ContainsKey("inputActionId")?Require(s,client,Text(args,"inputActionId",32)):r;
        if(!CompatibleInputs(s,r,next))throw new McpRefusal("binding_contract");
        var controls=FreeControls(view,next);
        var fields=new Dictionary<string,string?>(StringComparer.Ordinal);
        var source=view.ResultSource;
        foreach(var item in links){
            if(item is not JsonObject link)throw new McpRefusal("binding_contract");
            Shape(link,"port","field","source");
            var port=Text(link,"port",128);
            string? field=link.ContainsKey("field")&&link["field"]==null&&port is not ("$result" or "$caption")
                ?null:Text(link,"field",128);
            var old=port switch{
                "$caption"=>view.Caption,
                "$result"=>view.Output,
                _=> (controls.SingleOrDefault(c=>c.Name==port)??throw new McpRefusal("binding_contract")).Field
            };
            if(link.ContainsKey("source")){
                if(port!="$result")throw new McpRefusal("binding_contract");
                source=Text(link,"source",128);
            }
            if((field==old&&(port!="$result"||(source??"$return")== (view.ResultSource??"$return")))||!fields.TryAdd(port,field))throw new McpRefusal("binding_contract");
        }
        var candidate=JsonSerializer.SerializeToNode(new{actionId=next.Id,replaceViewId=view.ViewId,view.Title,view.Layout,
            view.Button,view.Example,view.Schema,resultSource=source,output=fields.GetValueOrDefault("$result",view.Output),
            caption=fields.GetValueOrDefault("$caption")??view.Caption,
            controls=controls.Select(c=>new{c.Name,c.Label,field=fields.GetValueOrDefault(c.Name,c.Field)})},Web)!.AsObject();
        // Omission preserves every display. An explicit list replaces the
        // additional ports in the same transaction as the primary binding.
        if(!args.ContainsKey("readouts"))WithReadouts(next,candidate,view.Readouts);
        else if(args["readouts"] is not JsonArray {Count:0})
            candidate["readouts"]=args["readouts"]?.DeepClone();
        var plan=PlanEditor(s,client,candidate,r);
        if(next.Id==r.Id&&links.Count==0&&(view.Readouts??[]).SequenceEqual(plan.View.Readouts??[]))
            throw new McpRefusal("binding_contract");
        return plan;
    }
}
