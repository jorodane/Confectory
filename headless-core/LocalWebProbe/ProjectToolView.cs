using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

// Whitelist declaration data. A View may describe a function, never a loan,
// an invocation, a private caption, a default argument or an audience.
internal sealed record ProjectToolView(string Owner,string Function,string Provider,string Signature,string Target,
    string Proof,string Schema,ProjectToolView.Pin[] Inputs,string Output,string? ResultSource,string[] Readouts)
{
    internal sealed record Pin(string Name,string? Field);
    internal static string Stamp(ToolProof proof)=>WorkerSourceRecipe.Hash(JsonSerializer.Serialize(proof with{Worker=""}));
    internal string Summary()=>Function+" · "+Signature+" · "+Provider+" ("+Target+") · "+
        string.Join(", ",Inputs.Select(i=>i.Name+" ← "+(i.Field??"입력")))+" · "+Output+" ← "+(ResultSource??"$return")+
        (Readouts.Length==0?"":" · "+string.Join(", ",Readouts));
    internal static ProjectToolView? Parse(string text)
    {
        try{
            var v=JsonSerializer.Deserialize<ProjectToolView>(text);
            return v is {Inputs.Length:>=1 and <=8,Readouts:not null,Proof.Length:64,Schema.Length:>0,Output.Length:>0,
                Owner.Length:>0,Function.Length:>0,Provider.Length:>0,Signature.Length:>0,Target.Length:>0}&&
                v.Inputs.All(p=>p is {Name.Length:>0})&&v.Inputs.Any(p=>p.Field!=null)&&
                v.Readouts.All(p=>!string.IsNullOrWhiteSpace(p))&&JsonSerializer.Serialize(v)==text?v:null;
        }catch(JsonException){return null;}
    }
    internal bool Matches(HelperAction a)=>Owner==a.Owner&&Function==a.Function&&Provider==a.Provider&&Signature==a.Signature&&Target==a.Target;
}

internal sealed partial class TargetCollaborationProbe
{
    string EditorStamp(ToolProof proof,HelperAction tool)
    {
        var stamp=ProjectToolView.Stamp(proof);
        if(!ContextGraph(tool.Declaration))return stamp;
        if(journal.FindWorker(proof.Worker) is not {} receipt||
            functions?.GraphContract(journal,tool.Function,receipt.Revision,tool.Target) is not {} contract)
            throw new InvalidOperationException("Reviewed graph or target provider changed");
        return WorkerSourceRecipe.Hash(stamp+"|"+contract);
    }
    internal string CaptureEditor(HelperAction a,HelperEditor v)
    {
        lock(gate){
            var (proof,tool)=WiringProof(new(a.Owner,a.Function,a.Provider,a.Signature,a.Revision),a.Target);
            return JsonSerializer.Serialize(new ProjectToolView(a.Owner,a.Function,a.Provider,a.Signature,a.Target,
                EditorStamp(proof,tool),v.Schema,v.Controls.Select(c=>new ProjectToolView.Pin(c.Name,c.Field)).ToArray(),
                v.Output,v.ResultSource,v.Readouts?.Select(p=>p.Source).ToArray()??[]));
        }
    }

    // Re-resolve on proposal, inspection and reuse. Never infer a function
    // from the View title or silently switch providers after a pack update.
    (ProjectToolView Spec,HelperEditor View)? ResolveEditor(string? text,string destination,string title,string layout)
    {
        if(text==null||ProjectToolView.Parse(text) is not {} v||title.Length>48||NativeProjectView.Layout(layout)==null)return null;
        try{
            var choice=new ContextChoice(v.Owner,v.Function,v.Provider,v.Signature,journal.Revision);
            if(LoanedContext(choice,v.Target) is not {} d||d.Inputs.Length!=v.Inputs.Length||
               v.Inputs.DistinctBy(p=>p.Name).Count()!=d.Inputs.Length||
               v.Readouts.Append(v.ResultSource??"$return").Distinct().Count()!=v.Readouts.Length+1)return null;
            var (proof,tool)=WiringProof(choice,v.Target);
            if(!v.Matches(tool)||EditorStamp(proof,tool)!=v.Proof)return null;
            return CheckedForm(v,destination,title,layout,tool);
        }catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or ArgumentException or JsonException){return null;}
    }
    (ProjectToolView Spec,HelperEditor View)? CheckedForm(ProjectToolView v,string destination,string title,string layout,HelperAction tool)
    {
        try{
            var d=tool.Declaration;
            var controls=v.Inputs.Select(p=>{
                var input=d.Inputs.Single(i=>i.Name==p.Name);
                if(p.Field==null)_=d.DefaultControl(p.Name);
                return new HelperControl(p.Name,input.Type,p.Name,p.Field);
            }).ToArray();
            var readouts=v.Readouts.Select(p=>new HelperReadout(p,p,d.ResultType(p))).ToArray();
            var form=new HelperEditor("","",title,layout,"실행",destination,v.Schema,v.Output,null,controls,
                v.ResultSource,readouts.Length==0?null:readouts);
            ViewFields(form,destination,tool,checkOnly:true,forClient:true);
            return (v,form);
        }catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or ArgumentException or JsonException){return null;}
    }

    internal HelperEditor ReopenEditor(string id,HelperAction tool)
    {
        lock(gate){
            var role=McpRole();var menu=ViewMenu(role);
            if(tool.ExistingContext&&tool.Revision==journal.Revision&&Shareable(role,menu,id)&&menu[id] is {Renderer:{} layout} view&&
                ResolveEditor(EditorBindingFor(view,view.Target),view.Target,view.Title,layout) is {} resolved&&resolved.Spec.Matches(tool))
                return resolved.View;
            throw new InvalidOperationException("Current project View and approved matching function required");
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    static Registration WorkshopSource(Scope s,string client,JsonObject action)
    {
        var r=Require(s,client,Text(action,"actionId",32));
        if(!s.AllowActions||s.Channel!=null||r.Saved!=null||r.WorkshopKey!=null||r.Proposal==null&&!r.Tool.ExistingContext||
           r.Tool.Linked!=null||r.Tool.SentenceProgram!=null||r.Tool.References!=null||r.Tool.Declaration.HasReferences||!Live(s,r))
            throw new McpRefusal("workshop_source_unavailable");
        return r;
    }
    static HelperEditor OwnedEditor(Scope s,Registration r,JsonObject action)=>
        s.Editors.TryGetValue(Text(action,"viewId",32),out var view)&&view.ActionId==r.Id?view:
            throw new McpRefusal("workshop_source_unavailable");

    static string? EditorBinding(Scope s,string client,JsonObject args)
    {
        if(!args.ContainsKey("actionId")&&!args.ContainsKey("viewId"))return null;
        var r=WorkshopSource(s,client,args);
        var v=OwnedEditor(s,r,args);
        if(v.Example!=Text(args,"object")||v.Schema!=Optional(args,"schema")||v.Layout!=Text(args,"renderer",32)||
           args.ContainsKey("template"))throw new McpRefusal("workshop_source_unavailable");
        return s.State.CaptureEditor(r.Tool,v);
    }
}
