using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // Same visibility as the full Widget catalog, without enumerating the
    // project's other imports, implementations, creation options or states.
    internal sealed record BoundButton(string Screen,string Id,string Label,JsonElement Binding,FunctionSignature Signature,bool External)
    {
        // One Action is one transaction. Never offer a destination already
        // written by a different port in this invocation.
        internal IEnumerable<(string Name,string Type,string State)> Writes()
        {
            yield return ("return",Signature.Return,Binding.GetProperty("result").GetString()!);
            if(!Binding.TryGetProperty("outputs",out var outputs))yield break;
            foreach(var pin in outputs.EnumerateArray()){
                string name=pin.GetProperty("name").GetString()!;
                yield return (name,Signature.Args.Single(a=>a.IsOut&&a.Name==name).Type,pin.GetProperty("state").GetString()!);
            }
        }
    }
    internal IEnumerable<BoundButton> VisibleBindings(RevisionJournal journal,Func<RevisionTarget,bool> visible,string? screen=null,bool discover=false)
    {
        if(!HasWidgetScope(journal,visible))yield break;
        foreach(var page in AllPages()){
            string root=Root(page);
            if(screen!=null&&root!=screen)continue;
            foreach(var button in PageButtons(page)){
                string id=Control(page,button);
                var value=journal.Get(new(id,"Action")).Value;
                if(!value.TryGetProperty("arguments",out _)||!CanRoute(value,visible,discover&&IsManagedCall(value)))continue;
                string function=StringAt(value,"$ref")!;
                bool external=!widgetFunctions.TryGetValue(function,out var local);
                yield return new(root,id,journal.Get(new(id,"Text")).Value.GetString()!,value,
                    external?packCalls[function].Signature:local.Signature,external);
            }
        }
    }

    internal object[] PinStates(string type,RevisionJournal journal,IEnumerable<string>? occupied=null)=>installed==null?[]:
        StateIds(installed).Where(id=>StateName(id,type)!=null&&occupied?.Contains(id)!=true)
            .Select(id=>(object)new{id,label=journal.Get(new(id,"State")).Value.GetString()}).ToArray();
    internal JsonElement ConnectOutput(BoundButton button,string name,string state)
    {
        var pin=button.Writes().Single(w=>w.Name==name);
        if(StateName(state,pin.Type)==null||button.Writes().Any(w=>w.State==state))
            throw new InvalidDataException("Unknown, incompatible or occupied output state");
        var updated=JsonNode.Parse(button.Binding.GetRawText())!;
        if(name=="return")updated["result"]=state;
        else updated["outputs"]!.AsArray().Single(row=>row!["name"]!.GetValue<string>()==name)!["state"]=state;
        return JsonSerializer.SerializeToElement(updated);
    }
    internal JsonElement ConnectState(BoundButton button,string name,string source)
    {
        var pin=button.Signature.Args.Single(a=>!a.IsOut&&a.Name==name);
        if(StateName(source,pin.Type)==null)throw new InvalidDataException("No matching state");
        var updated=JsonNode.Parse(button.Binding.GetRawText())!;
        var input=updated["arguments"]!.AsArray().Single(row=>row!["name"]!.GetValue<string>()==name)!.AsObject();
        if(!input.Remove("literal")&&!input.ContainsKey("source"))throw new InvalidDataException("State or literal required");
        input["source"]=source;
        return JsonSerializer.SerializeToElement(updated);
    }
    internal static JsonElement ReplaceLiteral(BoundButton button,string name,JsonElement literal)
    {
        var pin=button.Signature.Args.SingleOrDefault(a=>!a.IsOut&&a.Name==name);
        if(pin is null||!InitialValue(pin.Type,literal))throw new InvalidDataException("Invalid input or literal type");
        var updated=JsonNode.Parse(button.Binding.GetRawText())!;
        var input=updated["arguments"]!.AsArray().Single(row=>row!["name"]!.GetValue<string>()==name)!.AsObject();
        if(!input.ContainsKey("literal"))throw new InvalidDataException("State source is not a literal");
        input["literal"]=JsonValue.Create(literal);
        return JsonSerializer.SerializeToElement(updated);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal object McpDiscover(string goal,string? screen,bool readOnly,bool buildResults,bool personalActions,bool channelCanRequest)
    {
        lock(gate)
        {
            var role=McpRole();
            var normalized=goal.Normalize().Trim();
            if(normalized.Length==0)throw new InvalidDataException();
            var hits=(functions?.VisibleBindings(journal,t=>McpTargetVisible(role,t),screen,discover:true)??[])
                .Select(b=>(b.Id,b.Label,b.Screen,b.Binding))
                .Concat((readOnly?Enumerable.Empty<MediaSlot>():FunctionSlots(role))
                    .Where(x=>x.Function is {Replace:false}&&(screen==null||x.Panel==screen))
                    .DistinctBy(x=>x.Id)
                    .Where(x=>McpTargetVisible(role,new(x.Id,"Text"))&&McpTargetVisible(role,new(x.Panel!,"DocumentTitle")))
                    .Select(x=>(Id:x.Id,Label:journal.Get(new(x.Id,"Text")).Value.GetString()!,Screen:x.Panel!,Binding:default(JsonElement))))
                .Where(b=>!string.IsNullOrWhiteSpace(b.Label)&&normalized.Contains(b.Label.Normalize(),StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(b=>b.Label.Normalize().Length).ThenBy(b=>b.Id,StringComparer.Ordinal).Take(4).ToArray();
            var creation=hits.Length==0&&!readOnly&&screen==null&&functions?.EditableDocument is {} tool&&BlankPanel(role)!=null
                ?new{tool,entry=functions.Anchor}:null;
            return new{revision=journal.Revision,access=new{readOnly,buildResults,personalActions,approval="owner",directBuild=false,
                    requestProposal=readOnly&&channelCanRequest?"workspace_request_proposal":null},
                matches=hits.Take(3).Select(b=>b.Binding.ValueKind==JsonValueKind.Undefined?
                    (object)new{id=b.Id,label=b.Label,screenId=b.Screen,screen=journal.Get(new(b.Screen,"DocumentTitle")).Value,
                        initial=true,request="workspace_list media=true, forCaller=button ID, bindingRevision=revision for public contracts. Owner chooses project resources."}:
                    FunctionCreation.IsManagedCall(b.Binding)?
                    (object)new{id=b.Id,label=b.Label,screenId=b.Screen,screen=journal.Get(new(b.Screen,"DocumentTitle")).Value,
                        managed=true,request=readOnly?"proposal scope required":"workspace_list media=true, forCaller=button ID, bindingRevision=revision for compatible Function offers and missing input grants. For single pin edits use query=button ID."}:
                    new{id=b.Id,label=b.Label,screenId=b.Screen,
                    screen=journal.Get(new(b.Screen,"DocumentTitle")).Value,
                    literals=b.Binding.GetProperty("arguments").EnumerateArray().Where(a=>a.TryGetProperty("literal",out _))
                        .Select(a=>a.GetProperty("name")).ToArray()}).ToArray(),more=hits.Length>3,
                next=hits.Length==0?creation?.tool:hits[0].Binding.ValueKind==JsonValueKind.Undefined||FunctionCreation.IsManagedCall(hits[0].Binding)?"workspace_list":"workspace_inspect",entry=creation?.entry};
        }
    }

    internal object McpBinding(string id,long revision,bool readOnly,string? name,JsonElement literal,string? source=null,string? state=null)
    {
        lock(gate)
        {
            var role=McpRole();
            if(revision!=journal.Revision)throw new InvalidOperationException("Stale selection");
            var row=functions?.VisibleBindings(journal,t=>McpTargetVisible(role,t)).SingleOrDefault(b=>b.Id==id)
                ??throw new InvalidOperationException("Unavailable binding");
            var target=new RevisionTarget(id,"Action");
            long version=journal.Get(target).Version;
            bool canPropose=!readOnly&&WidgetOwner(role)&&functions.GameWidgets==Widgets&&GameButton(target)&&MayWrite(new Session("",role),target);
            object? proposal=null;
            if(name!=null){
                if(!canPropose)throw new InvalidOperationException("No proposal grant");
                var value=state!=null?functions!.ConnectOutput(row,name,state):
                    source==null?FunctionCreation.ReplaceLiteral(row,name,literal):functions!.ConnectState(row,name,source);
                var changes=new[]{new McpChange(id,"Action",version,value)};
                if(NativeMcpPlan("widget-call",target,JsonSerializer.SerializeToElement(changes),role)==null)
                    throw new InvalidOperationException("Invalid or unchanged call");
                proposal=new{revision,changes=new[]{new{id,field="Action",version,value}}};
            }
            var writes=row.Writes().ToArray();
            object[]? Destinations(string name,string type)=>canPropose?
                functions!.PinStates(type,journal,writes.Where(w=>w.Name!=name).Select(w=>w.State)):null;
            return new{revision,id,screenId=row.Screen,label=row.Label,version,origin=row.External?"pack":"project",
                binding=row.Binding,inputs=row.Signature.Args.Where(a=>!a.IsOut).Select(a=>new{name=a.Name,type=a.Type,states=canPropose?functions!.PinStates(a.Type,journal):null}).ToArray(),
                outputs=row.Signature.Args.Where(a=>a.IsOut).Select(a=>new{name=a.Name,type=a.Type,states=Destinations(a.Name,a.Type)}).ToArray(),
                resultType=row.Signature.Return,resultStates=Destinations("return",row.Signature.Return),
                canPropose,stage=canPropose?"workspace_stage":null,proposal};
        }
    }
}
