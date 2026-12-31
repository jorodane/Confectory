using System.Text.Json;
using System.Text.Json.Nodes;

// A work order is not a proposal or an edit grant. Only the owner can send
// this one confirmed Action to a bounded native Worker. The provider gets
// neither the Helper's prompt/context nor the expected output.
internal sealed record BindingWork(string Id,string ScreenId,string Label,long Revision,long Version,
    JsonElement Binding,string Name,string Type,JsonElement Literal);

internal sealed partial class TargetCollaborationProbe
{
    internal (BindingWork Input,JsonElement Expected) PlanBindingWork(string id,long revision,string name,JsonElement literal)
    {
        lock(gate)
        {
            var view=JsonSerializer.SerializeToElement(McpBinding(id,revision,false,name,literal),LocalSupervisionHost.DependencyJson);
            var input=view.GetProperty("inputs").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==name);
            var order=new BindingWork(id,view.GetProperty("screenId").GetString()!,view.GetProperty("label").GetString()!,
                revision,view.GetProperty("version").GetInt64(),view.GetProperty("binding"),name,input.GetProperty("type").GetString()!,literal);
            var expected=view.GetProperty("proposal").GetProperty("changes")[0];
            if(JsonSerializer.SerializeToUtf8Bytes(order).Length>8192||expected.GetRawText().Length>8192)
                throw new InvalidDataException("Binding exceeds assignment capacity");
            return (order,expected);
        }
    }
}

internal sealed partial class LocalSupervisionHost
{
    bool Controls(JsonElement current,string actor,long epoch)
    {
        var leases=current.GetProperty("leases");
        return leases.TryGetProperty(actor,out var lease)?
            lease.GetProperty("connected").GetBoolean()&&lease.GetProperty("controller").GetString()==actor&&lease.GetProperty("epoch").GetInt64()==epoch:
            actor=="chief"&&epoch==1;
    }
    internal long? BindingEpoch(string actor)
    {
        lock(gate)
        {
            if(global||state!="ready"||closing||pending!=null||runtime is not {} current)return null;
            var epoch=current.GetProperty("leases").TryGetProperty(actor,out var lease)?lease.GetProperty("epoch").GetInt64():1;
            return Controls(current,actor,epoch)?epoch:null;
        }
    }
    internal bool StartBindingWork(string actor,string task,long epoch,object input,JsonElement expected)
    {
        lock(gate)
        {
            if(BindingEpoch(actor)!=epoch||sequence>=4096||runtime is not {} rt||rt.GetProperty("tasks").GetArrayLength()>=32)
                return false;
            int next=sequence+1;pending=next;
            try{
                // Private wire operation. It is deliberately absent from Command's HTTP allowlist.
                child.StandardInput.WriteLine(JsonSerializer.Serialize(new{sequence=next,action="binding-work",
                    actor,team=actor,task,epoch,input,expected},Web));
                child.StandardInput.Flush();return true;
            }
            catch(Exception e) when(e is IOException or InvalidOperationException)
            {
                state="failed";message="Uncertain assignment delivery; restart required";TryKill();return false;
            }
        }
    }
    // The sidecar settles a bounded job in a single sequence. A busy
    // supervisor is not evidence of lost ownership or failure.
    internal string? BindingFailure(string actor,string task,long epoch,bool sent)
    {
        lock(gate)
        {
            if(pending!=null)return null;
            if(BindingEpoch(actor)!=epoch)return "stale";
            return sent&&BindingResult(actor,task,epoch)==null?"failed":null;
        }
    }
    internal (string Worker,JsonElement Result)? BindingResult(string actor,string task,long epoch)
    {
        lock(gate)
        {
            if(BindingEpoch(actor)!=epoch||runtime is not {} current)return null;
            foreach(var item in current.GetProperty("tasks").EnumerateArray())
                if(item.GetProperty("task").GetString()==task&&item.GetProperty("ownerHelper").GetString()==actor&&
                    item.GetProperty("status").GetString()=="completed"&&item.GetProperty("specification").TryGetProperty("bindingEdit",out _))
                    return (item.GetProperty("worker").GetString()!,JsonSerializer.Deserialize<JsonElement>(item.GetProperty("progress").GetString()!));
            return null;
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    sealed class Assignment(object order,long epoch)
    {
        public string Id {get;}= (order is ObjectWork?"fields-":"input-")+Guid.NewGuid().ToString("N");
        public object Input=>order;
        public long Epoch=>epoch;
        public string Phase="offered";
        public object View()=>order is ObjectWork fields?
            new{assignment=Id,phase=Phase,fields.Id,fields.Schema,fields.Owner,fields.Fields}:Button((BindingWork)order);
        object Button(BindingWork input)=>new{assignment=Id,phase=Phase,input.Id,input.ScreenId,input.Label,input.Revision,input.Version,
            function=input.Binding.GetProperty("$ref"),signature=input.Binding.GetProperty("signature"),
            before=input.Binding.GetProperty("arguments").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==input.Name).GetProperty("literal"),
            input.Name,input.Type,input.Literal};
    }
    static void RefreshAssignment(HelperChannel h)
    {
        if(h.Assignment is not {Phase:"offered" or "sent"} order)return;
        if(h.Host.BindingFailure(h.Actor,order.Id,order.Epoch,order.Phase=="sent") is {} failure)
        {
            order.Phase=failure;
            h.Pulse();
        }
    }
    static object OfferAssignment(Scope s,HelperChannel h,JsonObject args)
    {
        Shape(args,"scopeId","projectId","id","bindingRevision","name","literal");
        string id=Text(args,"id"),name=Text(args,"name",128);
        if(s.ReadOnly||h.Assignment!=null||!h.CanAssign()||h.Host.BindingEpoch(h.Actor) is not {} epoch||
            args["literal"] is not JsonValue literal||args["bindingRevision"]?.GetValue<long>() is not {} revision||
            literal.TryGetValue<string>(out var text)&&h.Sensitive(text,s)||h.Inspected!=(id,revision))throw new McpRefusal("operation_refused");
        var plan=s.State.PlanBindingWork(id,revision,name,JsonSerializer.SerializeToElement(literal));
        var order=h.Assignment=new(plan.Input,epoch);
        h.Events.Add("workspace_stage_assignment · 배정 승인 대기");h.Pulse();
        return new{assignment=order.Id,role="widget-literal",phase=order.Phase,staged=false,reviewRequired=true};
    }
    bool DecideAssignment(Scope s,HelperChannel h,ChannelRequest request)
    {
        if(s.ReadOnly||h.Assignment is not {} a||a.Id!=request.Decision||request.Previous!=h.Turn||request.Binding!=h.Binding||
            request.Since!=h.Version||h.Client==null||!h.Received||h.Recovery||h.Reply!=null||a.Phase is not ("offered" or "sent"))return false;
        if(request.Operation=="discard-work"){
            a.Phase="discarded";h.Pulse();return true;
        }
        if(!h.CanAssign()||h.Panel is {} panel&&panel.Phase!="running"||h.Host.BindingEpoch(h.Actor)!=a.Epoch)return false;
        var original=a.Input;
        try
        {
            (object Input,JsonElement Expected) plan;
            WorkerScalarProposal? fieldsProposal=null;
            if(original is ObjectWork fields){
                var fresh=s.State.PlanFields(fields.Id,fields.Schema,fields.Changes(),fields.Fields.Select(f=>f.Type).ToArray());
                plan=(fresh.Input,JsonSerializer.SerializeToElement(fresh.Input.Changes(),Web));
                fieldsProposal=fresh.Proposal;
            }else{
                var b=(BindingWork)original;
                var pin=s.State.PlanBindingWork(b.Id,b.Revision,b.Name,b.Literal);
                plan=(pin.Input,pin.Expected);
            }
            if(!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(original),JsonSerializer.SerializeToElement(plan.Input)))
                throw new InvalidOperationException("Binding changed");
            if(request.Operation=="assign-work"&&a.Phase=="offered")
            {
                a.Phase=h.Host.StartBindingWork(h.Actor,a.Id,a.Epoch,original,plan.Expected)?"sent":"failed";
                h.Pulse();return true;
            }
            if(request.Operation!="stage-work"||a.Phase!="sent"||s.Proposals.Count>=24||
                h.Host.BindingResult(h.Actor,a.Id,a.Epoch) is not {} result||!JsonElement.DeepEquals(result.Result,plan.Expected))return false;
            var verified=fieldsProposal??s.State.McpWidgetCalls(
                [result.Result.Deserialize<TargetCollaborationProbe.McpChange>(Web)!],((BindingWork)original).Revision);
            var proposal=verified with{Task=a.Id,Worker=result.Worker,Helper=h.Actor,
                Confirmed=new(TaskCreationOptions.RunContinuationsAsynchronously)};
            s.Proposals.Add(a.Id,proposal);s.Authors.Add(a.Id,h.Client);
            h.Tasks.Add(a.Id);h.Accessible.Add(a.Id);a.Phase="staged";NotifyCommit(s,h,a.Id);h.Pulse();return true;
        }
        catch(Exception ex) when(ex is InvalidOperationException or InvalidDataException or JsonException)
        {a.Phase="stale";h.Pulse();return true;}
    }
}
