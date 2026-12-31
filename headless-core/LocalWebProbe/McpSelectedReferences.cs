using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Headless.Core;
using System.Text.Json.Nodes;

// Session-local bindings contain public source declarations, never a live handle.
// A fresh handle is obtained inside each separately approved native invocation.
internal sealed record ReferenceField(string Field,long Version,string? ListOwner=null);
internal sealed record SelectedReferencePlan(NativeContextAction Full,string[] Selection,Dictionary<string,JsonElement> Pins,
    Dictionary<string,ReferenceField> Fields)
{
    internal ContextInvocation Bind(JsonObject values)
    {
        var args=Full.Inputs.Select(i=>Pins.TryGetValue(i.Name,out var pin)?pin:JsonSerializer.SerializeToElement(values[i.Name]));
        return Full.Normalize(new(Full.Owner,Full.Owner,Full.Function,Full.Provider,Full.Signature,
            JsonSerializer.SerializeToElement(args),Selection));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    // No list traversal outside the requested field, no lookup by label or
    // inherited defaults. The selected set is an upper bound, never expanded.
    internal string[] SelectedMembers(string owner,ReferenceField origin,long revision,string schema,string[] selection)
    {
        lock(gate)
        {
            var role=McpRole();
            var source=origin.ListOwner??owner;
            var t=new RevisionTarget(source,origin.Field);
            if(!selection.Contains(source,StringComparer.Ordinal)||PendingPresence(source))
                throw new InvalidOperationException("Select the exact list owner");
            if(journal.IsUncertain||revision!=journal.Revision||!McpTargetVisible(role,t)||!ActiveEntry(role,schema)||
                Version(t)!=origin.Version||!ListField(t)||ListSchema(t)!=schema)
                throw new InvalidOperationException("A current direct list of the exact reference schema is required");
            if(ListValue(t) is not {ValueKind:JsonValueKind.Array} list||
                list.GetArrayLength()>ValueArrayContract.Limit)
                throw new InvalidOperationException("Explicit bounded reference list required");
            if(ReferenceIds(list) is not {} ids||ids.Distinct(StringComparer.Ordinal).Any(id=>
               !selection.Contains(id,StringComparer.Ordinal)||!ActiveEntry(role,id)||PendingPresence(id)||!Applies(role,id,schema)))
                throw new InvalidOperationException("Unselected or unavailable reference member");
            return ids;
        }
    }

    internal NativeContextAction[] ReferenceActions(string owner,string[] selection,long revision,string target)
    {
        lock(gate){
            var role=McpRole();
            if(journal.Revision!=revision||!CurrentHomeTargets().Contains(target,StringComparer.Ordinal)||
                !selection.Contains(owner)||selection.Distinct(StringComparer.Ordinal).Count()!=selection.Length||
                selection.Any(id=>!ActiveEntry(role,id)||Describe(role,id) is not {Kind:"object",Ownership:not "approved-candidate"}))
                throw new InvalidOperationException("Current distinct selected objects required");
            bool Available(string provider)=>catalog.ContextMenu.BodyTargets.TryGetValue(provider,out var bodies)&&
                (!provider.EndsWith("_Body",StringComparison.Ordinal)||functions?.Reference(provider[..^5])==null||ValueArrayContract.Target(target))&&
                (bodies.Contains(target)||bodies.Contains("common"));
            return ContextFunctions(role,owner,selection).Where(a=>a.Owner==owner&&a.HasReferences&&a.Supported&&Available(a.Provider)&&
                a.ReturnType is "int" or "bool"&&a.Contracts!.All(c=>c.IsReference||c.Type is "int" or "bool"||ValueArrayContract.Supports(c.Type)))
                .Select(a=>a.WithSources(a.Sources!.Where(s=>Available(s.Provider)))).Where(a=>a.Supported).ToArray();
        }
    }
}

internal sealed partial class LocalMcpBridge
{
    static object SelectedReferences(Scope s,string client,JsonObject args,bool register)
    {
        if(!s.AllowActions||s.Channel!=null)throw new McpRefusal("operation_refused");
        if(register)Shape(args,"operation","referenceOwner","selection","revision","target","function","provider","signature","pins");
        else Shape(args,"scopeId","projectId","referenceOwner","selection","revision","target","collectionInput");
        var owner=Text(args,"referenceOwner");
        var target=Text(args,"target",16);
        long revision=args["revision"]?.GetValue<long>()??-1;
        if(!s.Builds.TryGetValue(target,out var receipt)||receipt.Revision!=revision||receipt.Status!="completed")
            throw new McpRefusal("current_approved_build_required");
        if(args["selection"] is not JsonArray {Count:>=1 and <=32} ids||
            ids.Any(x=>x is not JsonValue v||!v.TryGetValue<string>(out var id)||id.Length is <1 or >512))
            throw new McpRefusal("invalid_selection");
        var selected=ids.Select(i=>i!.GetValue<string>()).ToArray();
        var options=s.State.ReferenceActions(owner,selected,revision,target);
        if(!register&&args.ContainsKey("collectionInput"))
        {
            if(args["collectionInput"] is not JsonObject ask)throw new McpRefusal("collection_binding_required");
            Shape(ask,"function","input","field","version","listOwner");
            var fn=options.SingleOrDefault(x=>x.Function==Text(ask,"function"))??throw new McpRefusal("reference_contract");
            var input=Text(ask,"input",128);
            int port=Array.FindIndex(fn.Inputs,x=>x.Name==input);
            if(port<0||fn.Contracts![port] is not {IsReferenceArray:true,Information:not null} contract)
                throw new McpRefusal("reference_array_required");
            var origin=new ReferenceField(Text(ask,"field",128),ask["version"]?.GetValue<long>()??-1,Optional(ask,"listOwner"));
            var idsInOrder=s.State.SelectedMembers(owner,origin,revision,contract.Information,selected);
            var membersById=idsInOrder.Distinct(StringComparer.Ordinal).Select(id=>new{
                id,positions=Enumerable.Range(0,idsInOrder.Length).Where(i=>idsInOrder[i]==id),
                choices=fn.Sources!.Where(x=>x.Owner==id&&x.ReturnType==contract.ReferenceType).ToArray()
            }).ToArray();
            return new{referenceOwner=owner,revision,target,fn.Function,fn.Provider,fn.Signature,input,origin.Field,origin.Version,origin.ListOwner,
                schema=contract.Information,indexBase=0,members=membersById,covered=membersById.All(x=>x.choices.Length>0),
                next="Pick one exact source per distinct ID for $collection. No choice means no compatible selected public source. Registration and invocation check all inputs separately."};
        }
        if(!register)return new{referenceOwner=owner,selection=selected,revision,target,
            operation="registerRefs",lifetime="session",requiresHostApproval=true,
            next="Select exact pins by input name, each {$reference:source}, or a JSON array of these for referenceArray. Only exact selected providers. 32 distinct objects including owner, 16384 context bytes. For a direct confirmed list on referenceOwner use {\"$collection\":{\"field\":\"$data:…\",\"version\":0,\"suppliers\":[{\"$reference\":source}]}} with workspace_read version and one source per distinct member. Value inputs stay free. No matches: check selected objects, types and target or use Home context.",
            options=options.Select(a=>new{a.Function,a.Provider,a.Signature,a.ReturnType,
                inputs=a.Inputs.Select((p,i)=>new{p.Name,p.Type,reference=a.Contracts![i].IsReference,referenceArray=a.Contracts[i].IsReferenceArray,
                    element=a.Contracts[i].ReferenceType,collection=a.Contracts[i].IsReferenceArray
                        ?(object)new{kind="selected-providers",ordered=true,duplicates=true,empty=true,required=true,limit=ValueArrayContract.Limit,
                            schema=a.Contracts[i].Information,fieldOwner=owner,reuse="one live handle per owner per invocation"}:HelperAction.ArraySpec(p.Type)}),
                sources=a.Sources})};
        var full=options.SingleOrDefault(a=>a.Function==Text(args,"function")&&a.Provider==Text(args,"provider")&&
            a.Signature==Text(args,"signature",2048))??throw new McpRefusal("reference_contract");
        var refs=full.Inputs.Where((_,i)=>full.Contracts![i].IsReference).ToArray();
        if(args["pins"] is not JsonObject provided||provided.Count!=refs.Length||refs.Any(p=>!provided.ContainsKey(p.Name)))
            throw new McpRefusal("exact_reference_inputs_required");
        var pins=refs.ToDictionary(p=>p.Name,p=>JsonSerializer.SerializeToElement(provided[p.Name]),StringComparer.Ordinal);
        var fields=new Dictionary<string,ReferenceField>(StringComparer.Ordinal);
        for(int i=0;i<full.Inputs.Length;i++)
        {
            var name=full.Inputs[i].Name;
            if(!full.Contracts![i].IsReferenceArray||provided[name] is not JsonObject wrapper)continue;
            Shape(wrapper,"$collection");
            if(wrapper["$collection"] is not JsonObject binding)throw new McpRefusal("collection_binding_required");
            Shape(binding,"field","version","suppliers","listOwner");
            if(binding["suppliers"] is not JsonArray {Count:<=32} choices||
                binding["version"] is not JsonValue v||!v.TryGetValue<long>(out long version)||version<0)
                throw new McpRefusal("invalid_collection_binding");
            var origin=new ReferenceField(Text(binding,"field"),version,Optional(binding,"listOwner"));
            var members=s.State.SelectedMembers(owner,origin,revision,full.Contracts[i].Information!,selected);
            var byOwner=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var choice in choices)
            {
                var pin=JsonSerializer.SerializeToElement(choice);
                var supplier=ContextReferenceSource.Read(pin);
                if(supplier.ReturnType!=full.Contracts[i].ReferenceType||!full.Sources!.Contains(supplier)||
                   !byOwner.TryAdd(supplier.Owner,pin))throw new McpRefusal("invalid_collection_supplier");
            }
            if(!byOwner.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(members))
                throw new McpRefusal("exact_collection_suppliers_required");
            fields.Add(name,origin);
            pins[name]=JsonSerializer.SerializeToElement(members.Select(id=>byOwner[id]));
        }
        var plan=new SelectedReferencePlan(full,selected,pins,fields);
        var free=full with{Inputs=full.Inputs.Where(i=>!pins.ContainsKey(i.Name)).ToArray(),
            Contracts=full.Contracts!.Where(c=>!c.IsReference).ToArray(),Sources=null};
        // Normalize the full call without executing providers or persisting any inputs.
        var probe=new JsonObject();
        foreach(var p in free.Inputs)probe[p.Name]=ValueArrayContract.Supports(p.Type)?new JsonArray():p.Type=="bool"?JsonValue.Create(false):JsonValue.Create(0);
        _=s.State.ValidateHomeContext(plan.Bind(probe),revision);
        var tool=new HelperAction(owner,full.Function,full.Provider,full.Signature,revision,target,free,References:plan);
        bool Current(){
            if(!s.AllowActions||s.Closed||s.State.ToolRevision!=revision||
               !s.Builds.TryGetValue(target,out var build)||build.Revision!=revision||build.Status!="completed")return false;
            try{
                var live=s.State.ReferenceActions(owner,selected,revision,target).SingleOrDefault(a=>
                    a.Function==full.Function&&a.Provider==full.Provider&&a.Signature==full.Signature);
                if(live==null)return false;
                for(int i=0;i<live.Inputs.Length;i++)
                {
                    string name=live.Inputs[i].Name;
                    if(!fields.TryGetValue(name,out var origin))continue;
                    var contract=live.Contracts![i];
                    var members=s.State.SelectedMembers(owner,origin,revision,contract.Information!,selected);
                    if(!members.SequenceEqual(contract.ReferenceItems(pins[name]).Select(item=>item.Owner)))return false;
                }
                _=live.Normalize(plan.Bind(probe));
                return true;
            }catch(Exception error) when(error is InvalidOperationException or InvalidDataException or UnauthorizedAccessException){return false;}
        }
        var registration=new Registration(Guid.NewGuid().ToString("N"),client,"selected",null,tool,
            Active:Current);
        s.Actions.Add(registration.Id,registration);
        return Registered(s,registration);
    }
}
