using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class LocalMcpBridge
{
    // A proposal is tied to the exact private editor. Approval freezes a new
    // declaration for this project grant. No chat binding or UI receipt is copied.
    sealed record WorkshopOffer(string Key,string Label,Registration Author,HelperEditor Source,string? ProjectView=null);
    sealed record WorkshopItem(string Key,string Audience,string? Recipient,Registration Owner,HelperEditor View)
    {
        internal bool Visible(string client)=>Audience=="helpers"||Audience=="one"&&Recipient==client;
    }
    static JsonObject WorkshopSchema()=>new(){["actionId"]=String(32),["viewId"]=String(32),["label"]=String(48)};
    static bool CurrentOffer(Scope s,WorkshopOffer p)=>(p.ProjectView!=null||s.Editors.GetValueOrDefault(p.Source.ViewId)==p.Source)&&
        s.AllowActions&&s.Channel==null&&Live(s,p.Author);
    static void PruneWorkshop(Scope s)
    {
        foreach(var p in s.WorkshopOffers.Values.Where(p=>!CurrentOffer(s,p)).ToArray())s.WorkshopOffers.Remove(p.Key);
        foreach(var item in s.Workshop.Values.Where(item=>!Live(s,item.Owner)).ToArray())Withdraw(s,item);
    }
    static void Withdraw(Scope s,WorkshopItem item)
    {
        s.Workshop.Remove(item.Key);
        item.Owner.Disconnect();
        foreach(var r in s.Actions.Values.Where(r=>r.WorkshopKey==item.Key||r.Roots?.Any(root=>root.WorkshopKey==item.Key)==true))
            r.Disconnect();
    }
    static HelperEditor PublicForm(HelperEditor source,string name,string id,string action)=>
        new(id,action,name,source.Layout,"실행",source.Example,source.Schema,source.Output,null,
            source.Controls.Select((c,i)=>c with{Label=c.Name.Length<=48?c.Name:"입력 "+(i+1)}).ToArray(),source.ResultSource,
            source.Readouts?.Select((p,i)=>p with{Label=p.Source.Length<=48?p.Source:"출력 "+(i+1)}).ToArray());

    static object WorkshopSpec(HelperAction tool,HelperEditor view)=>new{
        label=view.Title,view.Schema,view.Layout,tool.Owner,tool.Function,tool.Provider,tool.Signature,tool.Target,tool.Revision,
        inputs=view.Controls.Select(c=>new{c.Name,c.Type,c.Field}),view.Output,view.ResultSource,view.Readouts,
        resultType=tool.Declaration.ResultType(view.ResultSource),tool.Declaration.ReturnType,tool.Declaration.Outputs,
        effects=tool.Blueprint?"compiled_calls_may_have_effects":"approved_function",lifetime="current_grant_and_revision"};

    static object RequestWorkshop(Scope s,string client,JsonObject action,bool preview=false)
    {
        var r=WorkshopSource(s,client,action);
        string? project=null;
        HelperEditor view;
        string name;
        if(action.ContainsKey("projectView")){
            Shape(action,"operation","actionId","projectView");
            project=Text(action,"projectView");
            view=s.State.ReopenEditor(project,r.Tool);
            name=view.Title;
        }else{
            Shape(action,"operation","actionId","viewId","label");
            name=ControlLabel(action,"label",48);
            view=OwnedEditor(s,r,action);
        }
        var form=PublicForm(view,name,"","");
        s.State.ViewFields(form,form.Example,r.Tool,checkOnly:true,forClient:true);
        var declaration=WorkshopSpec(r.Tool,form);
        if(preview)return new{effect="request_workshop_command",declaration,requires=new[]{"owner_audience_review"},
            copiesPrivateLabels=false,projectChanged=false,willInvoke=false};
        PruneWorkshop(s);
        if(s.WorkshopOffers.Count>=12||s.WorkshopOffers.Values.Any(p=>project==null?p.Source==view:p.ProjectView==project))
            throw new McpRefusal("workshop_pending");
        string key=Guid.NewGuid().ToString("N");
        s.WorkshopOffers.Add(key,new(key,name,r,view,project));
        return new{pending=true,declaration};
    }

    static object? OwnerWorkshop(Scope? s)
    {
        if(s is not {AllowActions:true,Channel:null})return null;
        PruneWorkshop(s);
        return new{
            pending=s.WorkshopOffers.Values.Select(p=>new{p.Key,p.Source.Example,
                spec=WorkshopSpec(p.Author.Tool,PublicForm(p.Source,p.Label,"",""))}).ToArray(),
            items=s.Workshop.Values.Select(i=>new{i.Key,i.View.Example,i.Audience,spec=WorkshopSpec(i.Owner.Tool,i.View)}).ToArray()};
    }

    static IResult DecideWorkshop(Scope s,ViewRequest req)
    {
        if(s.Channel!=null||req.RequestId!=null||req.MenuTicket!=null)return Results.Conflict();
        PruneWorkshop(s);
        if(req.Operation=="workshop-withdraw"){
            if(req.Inputs!=null||!s.Workshop.TryGetValue(req.ViewId,out var item)||req.ObjectId!=item.View.Example)return Results.Conflict();
            Withdraw(s,item);
            return Results.Json(new{withdrawn=true});
        }
        if(!s.WorkshopOffers.TryGetValue(req.ViewId,out var offer)||req.ObjectId!=offer.Source.Example)return Results.Conflict();
        if(req.Operation=="workshop-decline"&&req.Inputs==null){
            s.WorkshopOffers.Remove(offer.Key);
            return Results.Json(new{declined=true});
        }
        if(req.Operation!="workshop-approve"||req.Inputs is not {} args||s.Workshop.Count>=8)return Results.Conflict();
        try{
            Shape(args,"audience","pairCode");
            string audience=Text(args,"audience",16);
            string? recipient=null;
            if(audience=="one"){
                string code=Text(args,"pairCode",32);
                recipient=s.PairCodes.Single(t=>t.Value==code).Key;
            }else if(audience is not ("owner" or "helpers")||args.ContainsKey("pairCode"))return Results.Conflict();
            var source=offer.Author;
            var tool=source.Tool with{WorkshopCopy=true};
            var key=Guid.NewGuid().ToString("N");
            var owner=new Registration(Guid.NewGuid().ToString("N"),"","workshop",source.Proposal,tool,Active:source.Active);
            var view=PublicForm(offer.Source,offer.Label,key,owner.Id);
            s.State.ViewFields(view,view.Example,tool,checkOnly:true,forClient:true);
            if(!CurrentOffer(s,offer)||!Live(s,owner))return Results.Conflict();
            s.Workshop.Add(key,new(key,audience,recipient,owner,view));
            s.WorkshopOffers.Remove(offer.Key);
            return Results.Json(new{installed=true});
        }catch(Exception e) when(e is McpRefusal or InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException or ArgumentException){
            return Results.Conflict();
        }
    }

    static bool FitsWorkshop(Scope s,WorkshopItem item,string example)
    {
        if(s.Channel!=null||!Live(s,item.Owner))return false;
        try{
            s.State.ViewFields(item.View,example,item.Owner.Tool,checkOnly:true,forClient:true);
            return true;
        }catch(Exception e) when(e is InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException){return false;}
    }
    static IEnumerable<object> WorkshopMatches(Scope s,string client,string example,string[] words,string? target)
    {
        foreach(var item in s.Workshop.Values){
            var tool=item.Owner.Tool;var v=item.View;
            if(!item.Visible(client)||target!=null&&target!=tool.Target||!FitsWorkshop(s,item,example))continue;
            string search=string.Join(" ",v.Title,v.Schema,tool.Function,tool.Provider,tool.Signature,v.Output,
                string.Join(" ",v.Controls.Select(c=>c.Name+" "+c.Field))).Normalize();
            if(!words.All(w=>search.Contains(w,StringComparison.OrdinalIgnoreCase)))continue;
            yield return new{declaration=WorkshopSpec(tool,v),registration=new{operation="useWorkshop",key=item.Key,example,tool.Revision}};
        }
    }
    static object UseWorkshop(Scope s,string client,JsonObject args)
    {
        Shape(args,"operation","key","example","revision");
        var example=Text(args,"example");
        if(!s.Workshop.TryGetValue(Text(args,"key",32),out var item)||!item.Visible(client)||
           args["revision"]?.GetValue<long>()!=item.Owner.Tool.Revision||!FitsWorkshop(s,item,example))
            throw new McpRefusal("workshop_unavailable");
        // Each recipient gets fresh, private handles and their own editable view.
        // The host grant and every downstream registration expire together.
        var tool=item.Owner.Tool;
        var existing=s.Actions.Values.FirstOrDefault(r=>r.Client==client&&r.WorkshopKey==item.Key&&Live(s,r));
        if(existing==null&&s.Actions.Count>=32)throw new McpRefusal("operation_refused");
        var r=existing??new Registration(Guid.NewGuid().ToString("N"),client,"workshop",null,tool,
            Active:()=>Live(s,item.Owner)){WorkshopKey=item.Key};
        if(existing==null)s.Actions.Add(r.Id,r);
        try{
            var form=Template(item.View) with{Example=example};
            var plan=PlanEditor(s,client,EditorArgs(r,form));
            var chat=WithReadouts(r,JsonSerializer.SerializeToNode(new{operation="requestChat",actionId=r.Id,
                form.Title,form.Button,result="결과",form.ResultSource,controls=form.Controls.Select(c=>new{c.Name,c.Label,
                    kind=tool.Declaration.DefaultControl(c.Name)})},Web)!.AsObject(),form.Readouts);
            _=ParsePanel(r,chat);
            InstallEditors(s,[plan],false);
            return new{actionId=r.Id,plan.View.ViewId,chatProposal=chat,
                next="Query workspace_changes(actionId,viewId,example) for invokeView. Optional chatProposal needs a separate owner review."};
        }catch{
            if(existing==null)s.Actions.Remove(r.Id);
            throw;
        }
    }
}
