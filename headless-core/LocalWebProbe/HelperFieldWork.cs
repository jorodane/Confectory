using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

internal sealed record FieldEdit(string Field,string Type,long Version,JsonElement Before,JsonElement Value);
internal sealed record ObjectWork(string Id,string Schema,string Owner,FieldEdit[] Fields)
{
    public TargetCollaborationProbe.McpChange[] Changes()=>Fields.Select(f=>
        new TargetCollaborationProbe.McpChange(Id,f.Field,f.Version,f.Value)).ToArray();
}

internal sealed partial class TargetCollaborationProbe
{
    internal object DiscoverObjects(string name,bool readOnly)
    {
        lock(gate)
        {
            var role=McpRole();
            var match=name.Trim().Normalize();
            if(match.Length==0)throw new InvalidDataException();
            var hits=role.Read.Where(id=>CatalogContains(id)&&semantic?.Retired(id)!=true)
                .Order(StringComparer.Ordinal).Select(id=>(id,e:Describe(role,id)))
                .Where(o=>o.e.Kind=="object"&&!o.e.Inherited&&o.e.Schema is {} schema&&role.Read.Contains(schema)&&
                    (o.e.DisplayName??o.id.Split("::").Last()).Normalize().Contains(match,StringComparison.OrdinalIgnoreCase))
                .Take(9).ToArray();
            return new{matches=hits.Take(8).Select(o=>new{o.id,name=o.e.DisplayName??o.id.Split("::").Last(),o.e.Schema,
                canPropose=!readOnly&&journal.Targets(o.id).Any(k=>McpTargetVisible(role,k)&&WorkerTargetAllowed(k))}).ToArray(),
                more=hits.Length>8,next="workspace_inspect"};
        }
    }

    // Per-field optimistic concurrency: unrelated saves may advance the journal.
    // Neither inherited nor dependency-coupled fields enter this independent group.
    internal (ObjectWork Input,WorkerScalarProposal Proposal) PlanFields(string id,string schema,McpChange[] changes,string[] types,long? resultRevision=null)
    {
        lock(gate)
        {
            var role=McpRole();
            if(resultRevision is {} revision&&revision!=journal.Revision)throw new InvalidOperationException("Invocation expired");
            if(!role.Read.Contains(id)||!role.Read.Contains(schema)||!CatalogContains(id)||!CatalogContains(schema)||
               semantic?.Retired(id)==true||semantic?.Retired(schema)==true||
               Describe(role,id) is not {Kind:"object",Inherited:false,Owner:not null} e||e.Schema!=schema||
               changes.Length!=types.Length||changes.Length is <1 or >8)
                throw new InvalidOperationException("Direct object and schema required");
            var fields=new List<FieldEdit>();
            foreach(var c in changes){
                var key=new RevisionTarget(id,c.Field);
                if(c.Id!=id||!McpTargetVisible(role,key)||!WorkerTargetAllowed(key)||descriptors[key].Type!=types[fields.Count])
                    throw new InvalidOperationException("Independent scalar required");
                var prior=journal.Get(key);
                fields.Add(new(c.Field,types[fields.Count],c.Version,prior.Value.Clone(),c.Value.Clone()));
            }
            var input=new ObjectWork(id,schema,e.Owner,fields.ToArray());
            if(JsonSerializer.SerializeToUtf8Bytes(input).Length>6144)throw new InvalidDataException("Field order too large");
            return (input,CaptureMcpProposal(changes) with{Atomic=true});
        }
    }

    bool AssignedGroup(RevisionHistoryEntry entry)=>entry.WorkerOrigin is {Projection:null,HumanSupport:null,Dependencies:null} origin&&
        entry.Changes.Length is >=2 and <=8&&
        (origin.Helper=="local-mcp"&&origin.Task=="mcp-"+origin.Worker&&
            // Use the approved receipt, never the proposed selection. The
            // normal Undo planner must still match every current version.
            (entry.Changes.All(c=>McpLinkWritable(c.Target))||
             entry.Changes.All(c=>c.Before!=null&&WorkerTargetAllowed(c.Target)&&
                IndependentTableTarget(new Session("",roles[Tokens["writerA"]]),c.Target)))||
        entry.Changes.All(c=>WorkerTargetAllowed(c.Target))&&
        ((origin.Task.StartsWith("fields-",StringComparison.Ordinal)&&Guid.TryParseExact(origin.Task[7..],"N",out _)&&
          entry.Changes.All(c=>c.Target.ObjectId==entry.Changes[0].Target.ObjectId))||
         (origin.Helper=="local-mcp"&&origin.Task.StartsWith("results-",StringComparison.Ordinal)&&
          Guid.TryParseExact(origin.Task[8..],"N",out _))));
}

internal sealed partial class LocalMcpBridge
{
    static JsonObject FieldArray(bool outputs)
    {
        var fields=new JsonObject{["field"]=String(128),["version"]=new JsonObject{["type"]="integer",["minimum"]=0}};
        if(outputs)fields["source"]=String(128);
        else fields["value"]=new JsonObject{["type"]=new JsonArray("integer","string","boolean")};
        return new(){["type"]="array",["minItems"]=1,["maxItems"]=8,["items"]=new JsonObject{
            ["type"]="object",["properties"]=fields,["additionalProperties"]=false,
            ["required"]=new JsonArray("field","version",outputs?"source":"value")}};
    }

    static object OfferFields(Scope s,HelperChannel h,JsonObject args)
    {
        Shape(args,"scopeId","projectId","id","schema","fields");
        var id=Text(args,"id");var schema=Text(args,"schema");
        if(s.ReadOnly||h.Assignment!=null||!h.CanAssign()||h.Host.BindingEpoch(h.Actor) is not {} epoch||
            h.ObjectSelection!=(id,schema)||args["fields"] is not JsonArray {Count:>=1 and <=8} rows)
            throw new McpRefusal("operation_refused");
        var changes=new List<TargetCollaborationProbe.McpChange>();
        var types=new List<string>();
        foreach(var item in rows){
            if(item is not JsonObject row)throw new InvalidDataException();
            Shape(row,"field","version","value");
            string field=Text(row,"field",128);
            if(!h.ReadFields.TryGetValue(field,out var pin)||pin.Version!=row["version"]?.GetValue<long>()||
               row["value"] is not JsonValue literal||literal.TryGetValue<string>(out var text)&&h.Sensitive(text,s))
                throw new McpRefusal("operation_refused");
            changes.Add(new(id,field,pin.Version,JsonSerializer.SerializeToElement(literal)));
            types.Add(pin.Type);
        }
        var plan=s.State.PlanFields(id,schema,changes.ToArray(),types.ToArray());
        var order=h.Assignment=new(plan.Input,epoch);
        h.Events.Add("workspace_stage_assignment · 객체 속성 묶음 승인 대기");h.Pulse();
        return new{assignment=order.Id,role="object-fields",phase=order.Phase,count=rows.Count,staged=false,reviewRequired=true};
    }

    // Existing action scope only. Never accepts a caller-supplied output value
    // or reads an editor/chat invocation. The completed tool is not run again.
    static object StageOutputs(Scope s,string client,JsonObject action,bool preview=false)
    {
        if(action.ContainsKey("bindings"))return StageResults(s,client,action,preview);
        Shape(action,"operation","actionId","requestId","id","schema","fields");
        var registration=Require(s,client,Text(action,"actionId",32));
        var key=Text(action,"requestId",32);
        if(s.ReadOnly||!Live(s,registration)||s.Proposals.Count>=24||
            !s.Invocations.TryGetValue(key,out var call)||call.ActionId!=registration.Id||!call.Current||
            call.Result is not {Status:"completed",Value:{} result}||call.OutputsSubmitted||
            action["fields"] is not JsonArray {Count:>=1 and <=8} rows)
            throw new McpRefusal("operation_refused");
        var declaration=registration.Tool.Declaration;
        var origins=new Dictionary<string,string>(StringComparer.Ordinal);
        var id=Text(action,"id");
        var types=new List<string>();
        var changes=new List<TargetCollaborationProbe.McpChange>();
        foreach(var item in rows){
            if(item is not JsonObject row)throw new InvalidDataException();
            Shape(row,"field","version","source");
            var source=Text(row,"source",128);
            if(!origins.TryAdd(Text(row,"field",128),source))throw new InvalidDataException("Duplicate destination");
            types.Add(declaration.ResultType(source));
            var value=OutputValue(declaration,source,result);
            changes.Add(new(id,Text(row,"field",128),row["version"]?.GetValue<long>()??throw new InvalidDataException(),value));
        }
        var plan=s.State.PlanFields(id,Text(action,"schema"),changes.ToArray(),types.ToArray(),registration.Tool.Revision);
        if(preview)return new{effect="propose_confirmed_fields",id,plan.Input.Schema,
            fields=plan.Input.Fields.Select(f=>new{source=origins[f.Field],f.Field,f.Type,f.Version}).ToArray(),
            requires=new[]{"project_review"},invalidateOnCommit="all_current_revision_actions_and_views",
            approvalEffect="one_change_group",executesAgain=false};
        var task="fields-"+Guid.NewGuid().ToString("N");
        s.Proposals.Add(task,plan.Proposal with{Task=task,OutputSources=origins,PublicFunction=registration.Tool.Function});
        s.Authors.Add(task,client);
        call.OutputsSubmitted=true;
        return new{task,staged=true,count=rows.Count,reviewRequired=true};
    }
}
