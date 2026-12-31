using System.Text.Json;
using System.Text.Json.Nodes;

// A client can reuse its own binding on a compatible object. Only the
// committed inputs cross this boundary, never a browser draft or UI receipt.
internal sealed partial class LocalMcpBridge
{
    internal sealed record ViewPin(string Name,string Field,string Type,long Version);
    internal sealed record ViewOrigin(string ViewId,string Title,string ObjectId,string Schema,ViewPin[] Pins);
    sealed record BoundView(ViewOrigin Origin,HelperControl[] Manual,JsonObject Values);

    static BoundView BindView(Scope s,Registration registration,string viewId,string objectId)
    {
        if(!s.AllowActions||s.Channel!=null||!Live(s,registration)||
           !s.Editors.TryGetValue(viewId,out var view)||view.ActionId!=registration.Id)
            throw new McpRefusal("view_unavailable");
        var fields=s.State.ViewFields(view,objectId,registration.Tool,forClient:true)
            .ToDictionary(f=>f.Field,StringComparer.Ordinal);
        var pins=new List<ViewPin>();
        var values=new JsonObject();
        foreach(var c in view.Controls)
        {
            if(c.Field is not {} field)continue;
            var saved=fields[field];
            pins.Add(new(c.Name,field,c.Type,saved.Version));
            values.Add(c.Name,JsonValue.Create(saved.Value));
        }
        if(pins.Count==0||!Live(s,registration))throw new McpRefusal("view_unavailable");
        return new(new(viewId,view.Title,objectId,view.Schema,pins.ToArray()),
            view.Controls.Where(c=>c.Field==null).ToArray(),values);
    }

    static object ViewContract(Scope s,Registration registration,JsonObject args)
    {
        Shape(args,"scopeId","projectId","actionId","example","viewId");
        var view=BindView(s,registration,Text(args,"viewId",32),Text(args,"example"));
        var source=view.Origin;
        var manual=view.Manual.Select(c=>new{c.Name,c.Label,c.Type,schema=HelperAction.Schema(c.Type)}).ToArray();
        return new{source,manual,action=new{operation="invokeView",actionId=registration.Id,
            source.ViewId,source.ObjectId,registration.Tool.Revision,
            versions=source.Pins.ToDictionary(p=>p.Name,p=>p.Version,StringComparer.Ordinal),inputs=new JsonObject()},
            next="Fill only manual inputs by exact name. Preview with workspace_changes(actionId, preview: action), then workspace_stage(action). The owner reviews all confirmed inputs and the host approves execution. Read value and outputs by requestId. No field is written."};
    }

    static (ContextInvocation Context,ViewOrigin Origin) PlanViewInvocation(Scope s,Registration r,JsonObject action)
    {
        Shape(action,"operation","actionId","viewId","objectId","revision","versions","inputs");
        if(action["revision"]?.GetValue<long>()!=r.Tool.Revision||
           action["versions"] is not JsonObject versions||action["inputs"] is not JsonObject inputs)
            throw new McpRefusal("view_contract");
        var bound=BindView(s,r,Text(action,"viewId",32),Text(action,"objectId"));
        if(versions.Count!=bound.Origin.Pins.Length||bound.Origin.Pins.Any(p=>versions[p.Name]?.GetValue<long>()!=p.Version))
            throw new McpRefusal("field_conflict");
        if(inputs.Count!=bound.Manual.Length)throw new McpRefusal("view_contract");
        foreach(var control in bound.Manual)
        {
            if(inputs[control.Name] is not {} input)throw new McpRefusal("view_contract");
            bound.Values.Add(control.Name,input.DeepClone());
        }
        return (ValidateInvocation(s,r,bound.Values),bound.Origin);
    }

    // The bridge gate serializes admission, owner decisions and editor changes.
    // Do not retarget a queued call, or change a binding during execution.
    static bool EditorBusy(Scope s,string id)
    {
        static bool Running(Invocation call)=>call.Result.Status is "preparing" or "awaiting-approval" or "executing";
        return s.EditorRuns.Values.Any(run=>run.View==id&&Running(run.Call))||
            s.Invocations.Values.Any(call=>call.ViewSource?.ViewId==id&&Running(call));
    }

    static void RetireView(Scope s,string id)
    {
        foreach(var call in s.Invocations.Values)
            if(call.ViewSource?.ViewId==id&&call.Result.Status=="pending")call.Complete("stale",null);
        foreach(var b in s.Chats.Values)b.ForgetMenu(s,id);
        s.Editors.Remove(id);
    }
}
