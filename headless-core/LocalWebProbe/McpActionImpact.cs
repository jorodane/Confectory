using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

internal sealed partial class LocalMcpBridge
{
    // Use the live registration's existing admission rules. A successful check is
    // neither a capability nor a reservation. Every actual submission checks again.
    static (ContextInvocation Context,ViewOrigin? Origin) PlanInvocation(Scope s,Registration r,JsonObject action)
    {
        if(Text(action,"operation",16)=="invokeView")return PlanViewInvocation(s,r,action);
        Shape(action,"operation","actionId","inputs");
        if(action["inputs"] is not JsonObject inputs)throw new McpRefusal("operation_refused");
        return (ValidateInvocation(s,r,inputs),null);
    }
    static ContextInvocation ValidateInvocation(Scope s,Registration r,JsonObject inputs)
    {
        if(!Live(s,r)||s.Invocations.Count>=16)
            throw new McpRefusal("operation_refused");
        return s.State.ValidateHomeContext(r.Tool.Bind(inputs),r.Tool.Revision,r.Tool);
    }

    static object PreviewInvocation(Scope s,Registration r,JsonObject action)
    {
        var (_,viewSource)=PlanInvocation(s,r,action);
        var d=r.Tool.Declaration;
        return new{effect="queue_invocation",viewSource,requires=new[]{"owner_forward","host_execution_approval"},
            inputs=d.Inputs.Select(p=>new{p.Name,p.Type}).ToArray(),d.ReturnType,
            outputs=d.Outputs.Select(p=>new{p.Name,p.Type}).ToArray(),
            sideEffects=r.Tool.SentenceProgram!=null?"approved_context_provider":r.Tool.References!=null?"selected_providers_may_have_effects":r.Tool.Blueprint?"compiled_calls_may_have_effects":r.Tool.Declaration.Outputs.Length>0?"typed_output_expressions":"single_return_expression"};
    }

    static object PreviewAction(Scope s,Registration r,JsonObject candidate)
    {
        string op=Text(candidate,"operation",16);
        try{
            object impact=op switch{
                "rebindView"=>RebindEditor(s,r.Client,candidate,true),
                "adaptView"=>AdaptEditor(s,r.Client,candidate,true),
                "removeView"=>RemoveEditor(s,r.Client,candidate,true),
                "registerView"=>RegisterEditor(s,r.Client,candidate,true),
                "setChat" or "removeChat"=>ChangeChat(s,r.Client,candidate,true),
                "requestWorkshop"=>RequestWorkshop(s,r.Client,candidate,true),
                "requestMenu"=>RequestMenu(s,r.Client,candidate,true),
                "requestChat"=>RequestPanel(s,r.Client,candidate,true),
                "linkInputs"=>ConnectResults(s,r.Client,candidate,true),
                "invoke" or "invokeView"=>PreviewInvocation(s,r,candidate),
                "stageOutputs"=>StageOutputs(s,r.Client,candidate,true),
                _=>throw new McpRefusal("unsupported_preview")
            };
            return new{valid=true,operation=op,actionId=r.Id,r.Tool.Function,r.Tool.Signature,r.Tool.Provider,
                r.Tool.Target,r.Tool.Revision,impact,staged=false,executed=false,granted=false,shelfChanged=false};
        }
        catch(Exception ex) when(ex is McpRefusal or InvalidOperationException or InvalidDataException or
                 JsonException or ArgumentException or FormatException or OverflowException or KeyNotFoundException){
            string reason=ex is McpRefusal refusal?refusal.Code:"contract_mismatch";
            string next=reason switch{
                "duplicate_destination"=>"Select each destination ID and field only once.",
                "result_type"=>"Match the declared output name or $return and exact destination type.",
                "field_conflict"=>"Read the current target again and review its version. Do not retry an old call automatically.",
                "result_destination"=>"Inspect the exact writable direct field and schema, or an independent state Initial.",
                "unchanged_result"=>"Remove unchanged destinations.",
                "result_unavailable"=>"Check the same client's completed headless invocation and its revision. Never rerun automatically.",
                "result_contract"=>"Check the approved function, provider, target and current revision.",
                "panel_locked"=>"Only the approved panel is allowed. Ask the owner to disconnect it before any new binding.",
                "panel_request_closed"=>"A request was already made or a binding exists. Check action status. Do not resend.",
                "view_changed_or_busy"=>"Wait for execution to finish and check the current view ID and binding version.",
                "new_schema_required"=>"For the same schema reuse the existing View. For a different direct schema list every bound input, $result and any $caption.",
                "binding_contract"=>"Specify each required port once, matching the field type on the destination schema.",
                "unsupported_preview"=>"Check workspace_changes(actionId) for supported actions.",
                _=>op switch{
                    "adaptView" or "removeView" or "registerView" or "rebindView"=>"Check the current view ID, direct schema, inputs and result type with workspace_changes(actionId,example).",
                    "stageOutputs"=>"Use one completed headless call, distinct current field versions and exact result names.",
                    "invokeView"=>"Refresh workspace_changes(actionId, viewId, example). Fill only manual inputs and preserve all confirmed versions.",
                    "invoke"=>"Check named arguments against spec.inputSchema and the current execution grant.",
                    _=>"Check exact input controls, selected result, current binding and version. Without a binding use requestChat."
                }
            };
            return new{valid=false,reason,next,staged=false,executed=false,granted=false};
        }
    }

    // This notice belongs to one registration, not a user-supplied actor.
    // Only Home selects the recipient and approves the exact displayed declaration.
    sealed class PanelOffer(ChatPanel panel)
    {
        public readonly string Id=Guid.NewGuid().ToString("N");
        public readonly ChatPanel Panel=panel;
        public string State="pending";
    }

    static JsonObject PanelRequestSchema()
    {
        var fields=ChatSchema(true);
        fields.Remove("binding");fields.Remove("version");
        return fields;
    }
    static object RequestPanel(Scope s,string client,JsonObject args,bool preview=false)
    {
        Shape(args,["operation",..PanelRequestSchema().Select(p=>p.Key)]);
        var r=Require(s,client,Text(args,"actionId",32));
        if(!Live(s,r)||r.Saved!=null||r.PanelRequest!=null||s.Chats.Values.Any(b=>b.Action==r))
            throw new McpRefusal("panel_request_closed");
        var panel=ParsePanel(r,args);
        if(preview)return new{effect="request_fixed_panel",requires=new[]{"owner_install_exact_panel"},
            proposed=panel,resultType=r.Tool.Declaration.ResultType(panel.ResultSource),ongoingEdit=false,
            readback="explicitly_shared_controls_and_selected_result_only",executionApproval="separate"};
        r.PanelRequest=new(panel);
        return new{requested=true,granted=false,installed=false,ownerStep="Select a Helper in Home and review this exact panel."};
    }

    static string PanelDigest(Registration r,PanelOffer offer,string owner,string instance)=>
        JsonData.Digest(new{owner,instance,action=r.Id,offer.Id,offer.Panel,r.Tool.Revision,r.Tool.Signature,r.Tool.Target});

    static object? PendingPanel(Registration r,string owner,string instance)=>
        r.PanelRequest is {State:"pending"} q?
            new{q.Panel,digest=PanelDigest(r,q,owner,instance),resultType=r.Tool.Declaration.ResultType(q.Panel.ResultSource)}:null;

    static IResult DecidePanel(Scope s,ChatRequest req,ChatBinding? bound,string owner,string instance,Func<bool> permitted)
    {
        if(bound!=null||req.ActionId is not {} id||!s.Actions.TryGetValue(id,out var r)||!Live(s,r)||
           r.PanelRequest is not {State:"pending"} q||s.Chats.Values.Any(b=>b.Action==r)||
           req.Digest!=PanelDigest(r,q,owner,instance)||!permitted())return Results.Conflict();
        if(req.Operation=="decline-panel"){
            q.State="declined";
            return Results.Json(new{installed=false});
        }
        s.Chats.Add(req.Actor,new(req.Actor,instance,r,permitted){Panel=q.Panel,Version=1,FixedPanel=true});
        q.State="installed";
        return Results.Json(new{installed=true});
    }
}
