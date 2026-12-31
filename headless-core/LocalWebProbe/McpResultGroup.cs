using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

// Session-only dependency evidence. No execution capability, raw input or private panel
// is put in the journal. The normal owner review still commits exactly its frozen deltas.
internal sealed record ResultPin(int Call,string Function,string Provider,string Signature,string Target,long Revision,
    string Source,string Type,string Id,string? Schema,string Field,long Version);
internal sealed record ResultGroup(ResultPin[] Pins,ToolProof[] Proofs,Func<bool> Authorized);
internal sealed record ResultInput(ResultPin Pin,HelperAction Tool,string Worker,JsonElement Value);

internal sealed partial class TargetCollaborationProbe
{
    bool OutputDestination(Role role,RevisionTarget key,string? schema)
    {
        if(!McpTargetVisible(role,key)||!WorkerTargetAllowed(key))return false;
        if(schema==null)
            return key.FieldId=="Initial"&&functions?.InstanceLabel(key.ObjectId)!=null&&MenuOwner(role);
        return role.Read.Contains(schema)&&CatalogContains(schema)&&semantic?.Retired(schema)!=true&&
               Describe(role,key.ObjectId) is {Kind:"object",Inherited:false,Owner:not null} e&&e.Schema==schema;
    }

    internal WorkerScalarProposal? PlanResults(ResultInput[] rows,Func<bool> authorized,bool contractsOnly)
    {
        lock(gate)
        {
            var role=McpRole();
            var keys=new HashSet<RevisionTarget>();
            var changes=new List<McpChange>();
            var proofs=new Dictionary<int,ToolProof>();
            if(!authorized())throw new LocalMcpBridge.McpRefusal("operation_refused");
            foreach(var row in rows){
                var p=row.Pin;
                if(p.Target!=rows[0].Pin.Target||p.Revision!=journal.Revision)
                    throw new LocalMcpBridge.McpRefusal("result_contract");
                var key=new RevisionTarget(p.Id,p.Field);
                if(!keys.Add(key))throw new LocalMcpBridge.McpRefusal("duplicate_destination");
                if(!OutputDestination(role,key,p.Schema))throw new LocalMcpBridge.McpRefusal("result_destination");
                if(descriptors[key].Type!=p.Type||(!contractsOnly&&!Valid(key,row.Value)))throw new LocalMcpBridge.McpRefusal("result_type");
                if(Version(key)!=p.Version)throw new LocalMcpBridge.McpRefusal("field_conflict");
                if(!contractsOnly&&JsonElement.DeepEquals(journal.Get(key).Value,row.Value))
                    throw new LocalMcpBridge.McpRefusal("unchanged_result");
                if(!proofs.ContainsKey(p.Call)){
                    var (proof,tool)=ResolveTool(row.Worker,row.Tool.Owner,p.Provider,p.Function,p.Target);
                    if(tool.Signature!=p.Signature||tool.Revision!=p.Revision||
                       !row.Tool.Declaration.Inputs.SequenceEqual(tool.Declaration.Inputs)||
                       !row.Tool.Declaration.Outputs.SequenceEqual(tool.Declaration.Outputs)||
                       tool.Declaration.ReturnType!=row.Tool.Declaration.ReturnType)
                        throw new LocalMcpBridge.McpRefusal("result_contract");
                    proofs.Add(p.Call,proof);
                }
                if(!contractsOnly)changes.Add(new(p.Id,p.Field,p.Version,row.Value.Clone()));
            }
            if(contractsOnly)return null;
            var group=new ResultGroup(rows.Select(r=>r.Pin).ToArray(),proofs.Values.ToArray(),authorized);
            return CaptureMcpProposal(changes.ToArray()) with{Atomic=true,Results=group,Task="results-"+Guid.NewGuid().ToString("N")};
        }
    }

    // Re-resolve the actual approved provider on review and again on commit. A simple
    // expression may survive unrelated edits. Graphs and pack routes retain their
    // existing stricter revision requirement. None of these checks re-execute code.
    string? ResultBlocker(ResultGroup? group)
    {
        if(group==null)return null;
        if(!group.Authorized())return "permission_lost";
        try{
            var role=McpRole();
            foreach(var p in group.Pins){
                var key=new RevisionTarget(p.Id,p.Field);
                if(!OutputDestination(role,key,p.Schema)||descriptors[key].Type!=p.Type)return "result_destination";
                if(Version(key)!=p.Version)return "field_conflict";
            }
            foreach(var proof in group.Proofs)
                if(ResolveTool(proof.Worker,proof.Owner,proof.Provider,proof.Function,proof.Target).Proof!=proof)
                    return "result_contract";
            return null;
        }
        catch(Exception e) when(e is InvalidOperationException or InvalidDataException or KeyNotFoundException or ArgumentException or JsonException)
        {return "result_contract";}
    }
}

internal sealed partial class LocalMcpBridge
{
    static JsonObject ResultBindings()=>new(){
        ["type"]="array",["minItems"]=2,["maxItems"]=8,
        ["description"]="One atomic owner review. First actionId matches outer actionId. Completed calls from this client only. Use schemaId as schema for direct object fields. Omit schema only for an independent state Initial.",
        ["items"]=new JsonObject{["type"]="object",["additionalProperties"]=false,
            ["required"]=new JsonArray("actionId","requestId","source","id","field","version"),
            ["properties"]=new JsonObject{["actionId"]=String(32),["requestId"]=String(32),["source"]=String(128),
                ["id"]=String(512),["schema"]=String(512),["field"]=String(128),
                ["version"]=new JsonObject{["type"]="integer",["minimum"]=0}}}};

    static object StageResults(Scope s,string client,JsonObject action,bool preview)
    {
        Shape(action,"operation","actionId","bindings");
        if(s.ReadOnly||!s.AllowActions||s.Proposals.Count>=24||action["bindings"] is not JsonArray {Count:>=2 and <=8} rows)
            throw new McpRefusal("operation_refused");
        bool contractsOnly=preview&&rows.All(n=>n is JsonObject row&&!row.ContainsKey("requestId"));
        var calls=new List<(Registration Owner,Invocation? Call)>();
        var mapped=new List<ResultInput>();
        foreach(var item in rows){
            if(item is not JsonObject row)throw new InvalidDataException();
            Shape(row,"actionId","requestId","source","id","schema","field","version");
            var id=Text(row,"actionId",32);
            if(mapped.Count==0&&Text(action,"actionId",32)!=id)throw new McpRefusal("operation_refused");
            var r=Require(s,client,id);
            if(r.Tool.SessionOnly||r.Proposal==null&&r.Saved==null)throw new McpRefusal("result_contract");
            Invocation? call=null;
            JsonElement value=default;
            if(!Live(s,r))throw new McpRefusal("result_contract");
            if(!contractsOnly){
                if(!row.ContainsKey("requestId")||!s.Invocations.TryGetValue(Text(row,"requestId",32),out call)||
                   call.ActionId!=id||!call.Current||call.OutputsSubmitted||
                   call.Result is not {Status:"completed",Value:{} completed})
                    throw new McpRefusal("result_unavailable");
                value=completed;
            }
            int index=calls.FindIndex(c=>c.Owner==r&&c.Call==call);
            if(index<0){index=calls.Count;calls.Add((r,call));}
            var t=r.Tool;
            var source=Text(row,"source",128);
            string type;
            try{type=t.Declaration.ResultType(source);}catch(InvalidDataException){throw new McpRefusal("result_type");}
            var pin=new ResultPin(index+1,t.Function,t.Provider,t.Signature,t.Target,t.Revision,source,type,
                Text(row,"id"),row.ContainsKey("schema")?Text(row,"schema"):null,Text(row,"field",128),
                row["version"]?.GetValue<long>()??throw new InvalidDataException());
            mapped.Add(new(pin,t,r.Proposal?.Worker??r.Saved!.Proof.Worker,contractsOnly?default:OutputValue(t.Declaration,source,value)));
        }
        var owners=calls.Select(c=>c.Owner).ToArray();
        bool Authorized()=>!s.Closed&&s.Expires>DateTimeOffset.UtcNow&&owners.All(r=>!r.Disconnected&&r.Active?.Invoke()!=false);
        var proposal=s.State.PlanResults(mapped.ToArray(),Authorized,contractsOnly);
        if(proposal==null){
            if(!preview||!contractsOnly)throw new McpRefusal("operation_refused");
            return new{effect="contracts_only",requires=new[]{"owner_forward","host_execution_approval","project_review"},
                actions=owners.Select((r,i)=>new{call=i+1,r.Tool.Function,r.Tool.Signature,r.Tool.Provider,
                    r.Tool.Declaration.Inputs,r.Tool.Declaration.ReturnType,r.Tool.Declaration.Outputs,r.Tool.PackVersion,r.Tool.Target}).ToArray(),
                fields=mapped.Select(row=>row.Pin).ToArray(),valuesChecked=false,
                next="Preview invoke inputs separately. After explicit approvals add a completed requestId to every binding and preview again."};
        }
        if(preview)return new{effect="propose_confirmed_fields",requires=new[]{"project_review"},
            calls=calls.Count,fields=proposal.Results!.Pins,approvalEffect="one_change_group",
            invalidateOnCommit="all_current_revision_actions_and_views",executesAgain=false};
        s.Proposals.Add(proposal.Task,proposal);
        s.Authors.Add(proposal.Task,client);
        foreach(var pair in calls)pair.Call!.OutputsSubmitted=true;
        return new{proposal.Task,staged=true,count=rows.Count,reviewRequired=true};
    }

    // Only completed, typed headless receipts. Neither a private editor result
    // nor chat publication is an input capability. Linking never starts a job.
    static object ConnectResults(Scope s,string client,JsonObject action,bool preview)
    {
        Shape(action,"operation","actionId","links");
        var dest=Require(s,client,Text(action,"actionId",32));
        var tool=dest.Tool;
        var full=tool.Declaration;
        if(!Live(s,dest)||tool.Linked!=null||tool.SentenceProgram!=null||full.HasReferences||
            action["links"] is not JsonArray {Count:>0} links||links.Count>full.Inputs.Length)
            throw new McpRefusal("result_contract");
        var inputs=new Dictionary<string,InputReceipt>(StringComparer.Ordinal);
        var roots=new Dictionary<string,Registration>(StringComparer.Ordinal){{dest.Id,dest}};
        foreach(var node in links){
            if(node is not JsonObject link)throw new McpRefusal("result_type");
            Shape(link,"input","actionId","requestId","source");
            var input=Text(link,"input",128);
            if(inputs.ContainsKey(input))throw new McpRefusal("duplicate_destination");
            var source=Require(s,client,Text(link,"actionId",32));
            var from=source.Tool;
            if(from.Revision!=tool.Revision||from.Target!=tool.Target||!Live(s,source))throw new McpRefusal("result_contract");
            var request=Text(link,"requestId",32);
            if(!s.Invocations.TryGetValue(request,out var call)||call.ActionId!=source.Id||call.Client!=client||call.CallNumber is not int number||!call.Current||
               call.Result is not {Status:"completed",Value:{} result})throw new McpRefusal("result_unavailable");
            string port=Text(link,"source",128),type;
            try{type=from.Declaration.ResultType(port);}catch(InvalidDataException){throw new McpRefusal("result_type");}
            if(!full.Inputs.Any(p=>p.Name==input&&p.Type==type&&p.Mode==null))throw new McpRefusal("result_type");
            inputs.Add(input,new(input,type,source.Id,request,from.Function,from.Provider,port,OutputValue(from.Declaration,port,result).Clone(),number));
            // Collapse a chain of completed calls to distinct root grants, avoiding
            // recursive revalidation of the same dependency along multiple edges.
            foreach(var root in source.Roots??[source])roots.TryAdd(root.Id,root);
        }
        var ordered=full.Inputs.Where(p=>inputs.ContainsKey(p.Name)).Select(p=>inputs[p.Name]).ToArray();
        var open=full with{Inputs=full.Inputs.Where(p=>!inputs.ContainsKey(p.Name)).ToArray(),
            Contracts=full.Contracts?.Where((_,i)=>!inputs.ContainsKey(full.Inputs[i].Name)).ToArray()};
        var derived=tool with{Declaration=open,Linked=new(dest.Id,full,ordered)};
        if(preview)return new{effect="session_action",linked=ordered,remaining=open.Inputs,requiresHostApproval=true,
            next="Pass only remaining inputs. Use registerView with a free confirmed field, or a chat panel. No automatic invocation."};
        var same=s.Actions.Values.FirstOrDefault(r=>r.Client==client&&r.Tool.Linked is {} map&&map.Destination==dest.Id&&
            map.Pins.Select(p=>(p.Input,p.RequestId,p.Source)).SequenceEqual(ordered.Select(p=>(p.Input,p.RequestId,p.Source)))&&Live(s,r));
        if(same!=null)return Registered(s,same);
        var grants=roots.Values.ToArray();
        var created=new Registration(Guid.NewGuid().ToString("N"),client,"linked",null,derived,
            Active:()=>grants.All(r=>Live(s,r))){Roots=grants};
        s.Actions.Add(created.Id,created);
        return Registered(s,created);
    }

    static JsonElement OutputValue(NativeContextAction declaration,string source,JsonElement result)=>
        source!="$return"?result.GetProperty("outputs").GetProperty(source):
            declaration.Outputs.Length==0?result:result.GetProperty("value");
}
