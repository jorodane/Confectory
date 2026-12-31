using System.Text.Json;
using Confectory.Headless.Core;

// Project wiring is a confirmed read model. The editor and MCP both address
// one existing port, never an arbitrary node, source file or replacement graph.
internal sealed partial class TargetCollaborationProbe
{
    sealed record ScriptPin(string Id,string Field,string Caller,string Cell,string Function,string Name,
        string Type,string Kind,long Version,JsonElement Value,string[] Related,string[] Sources);
    bool PinScope(Role role,BlueprintScopeIndex.Scope scope)=>
        MenuOwner(role)&&scope.Insertion is {PrivateStructure:false}&&!scope.ReadOnlyTopology&&scope.Observed?.ScopedProviderProof!=true&&
        ActiveEntry(role,scope.Id)&&CanReceive(role,scope.ViewTarget)&&blueprints.TargetGraphs.ActiveScope(scope.Id)&&
        semantic?.TypedTransfer?.Destination(scope.Id)==null;

    ScriptPin? Pin(Role role,BlueprintScopeIndex.Scope scope,BlueprintInsertion.Binding b)
    {
        var t=b.Target;
        if(b.ValueType is not ("int" or "string" or "bool")||t.FieldId.Length>128||
            !CanReceive(role,t)||!blueprints.Available(t,journal)||!MayWrite(new Session("",role),t))return null;
        string function=b.Owner?.Call?["feature"]?.ToString()??"";
        if(function!=""&&!ActiveEntry(role,function))return null;
        var insertion=scope.Insertion!;
        var saved=insertion.BindingValue(b,journal);
        string caller=Describe(role,scope.Id).Document?.Function??scope.Id;
        string cell=b.Owner?.Key??b.ValueNode??b.LocalId??"return";
        string kind=b.LocalId!=null?"variable":b.Owner?.IsSet==true||t.FieldId.StartsWith("$set-binding:",StringComparison.Ordinal)?"assignment":
            b.Owner!=null||b.ArgumentPort!=null?"argument":"output";
        var related=new HashSet<string>(StringComparer.Ordinal);
        var sources=new HashSet<string>(StringComparer.Ordinal);
        void Trace(JsonElement value)
        {
            if(value.ValueKind!=JsonValueKind.Object)return;
            if(value.TryGetProperty("binary",out var bin)&&bin.TryGetProperty("operands",out var parts)){
                foreach(var part in parts.EnumerateArray())Trace(part);
            }
            if(value.TryGetProperty("node",out var node)){
                var source=insertion.SourceFeature(b,node.GetString()!);
                if(source!=null&&ActiveEntry(role,source))sources.Add(source);
            }
            if(value.TryGetProperty("local",out var local))related.Add(insertion.LocalLabel(local.GetString()!));
        }
        Trace(saved.Value);
        if(b.LocalId!=null||kind=="assignment"){
            var destination=b.Owner?.Set?["local"]?.ToString()??b.Name;
            related.Add(destination);
            related.Add(insertion.LocalLabel(destination));
        }
        foreach(var id in new[]{scope.Id,caller,function}.Where(id=>id!=""&&ActiveEntry(role,id)))
            if(Describe(role,id).DisplayName is {Length:>0} label)related.Add(label);
        return new(scope.Id,t.FieldId,caller,cell,function==""?b.Owner?.Local?.Id??"":function,b.Name,
            b.ValueType,kind,saved.Version,saved.Value.Clone(),related.ToArray(),sources.ToArray());
    }
    IEnumerable<ScriptPin> ScriptPins(Role role)
    {
        foreach(var scope in blueprints.Scopes.OrderBy(s=>s.Id,StringComparer.Ordinal)){
            if(!PinScope(role,scope))continue;
            foreach(var b in scope.Insertion!.Bindings().OrderBy(b=>b.Target.FieldId,StringComparer.Ordinal))
                if(Pin(role,scope,b) is {} pin)yield return pin;
        }
    }

    IResult HomeScriptPins(Session session)
    {
        if(!MenuOwner(session.Role)||journal.IsUncertain)return Results.StatusCode(403);
        return Results.Json(new{revision=journal.Revision,pins=ScriptPins(session.Role).ToArray()});
    }

    internal object FindWiring(string query,int offset,long? revision,bool readOnly)
    {
        lock(gate){
            var role=McpRole();
            var words=query.Normalize().Split(' ',StringSplitOptions.RemoveEmptyEntries);
            if(words.Length==0||offset<0||offset!=0&&revision==null||revision!=null&&revision!=journal.Revision)
                throw new InvalidOperationException("Repeat search at current revision");
            bool Match(string text){
                var normalized=text.Normalize();
                return words.All(w=>normalized.Contains(w,StringComparison.OrdinalIgnoreCase));
            }
            IEnumerable<object> Hits(){
                foreach(var pin in ScriptPins(role)){
                    if(Match(string.Join(" ",pin.Id,pin.Caller,pin.Cell,pin.Function,pin.Name,pin.Type,pin.Kind,
                        string.Join(" ",pin.Related),string.Join(" ",pin.Sources),pin.Value.GetRawText())))
                        yield return new{pin.Id,pin.Field,pin.Name,pin.Version,pin.Type,pin.Kind,pin.Cell,pin.Function,pin.Caller,pin.Related,pin.Sources,
                            inspect=new{id=pin.Id,pinField=pin.Field,bindingRevision=journal.Revision}};
                }
                foreach(var b in functions?.VisibleBindings(journal,t=>McpTargetVisible(role,t))??[]){
                    string fn=b.Binding.GetProperty("$ref").GetString()!;
                    foreach(var arg in b.Binding.GetProperty("arguments").EnumerateArray()){
                        var name=arg.GetProperty("name").GetString()!;
                        var type=b.Signature.Args.Single(a=>a.Name==name).Type;
                        var labels=functions!.WiringLabels(arg,journal);
                        if(Match(string.Join(" ",b.Id,b.Label,b.Screen,fn,name,type,arg.GetRawText(),string.Join(" ",labels))))
                            yield return new{b.Id,b.Screen,b.Label,field="Action",function=fn,name,type,kind="button",related=labels,
                                version=Version(new(b.Id,"Action")),inspect=new{id=b.Id,bindingRevision=journal.Revision}};
                    }
                }
            }
            var rows=Hits().Skip(offset).Take(17).ToArray();
            return new{revision=journal.Revision,readOnly,matches=rows.Take(16),next=rows.Length>16?(int?)(offset+16):null,
                nextStep="Use workspace_inspect with inspect. For script pins choose an option and preview pinValue. Button inputs use preview {name,source} or {name,literal}. Send proposal to workspace_stage for owner review."};
        }
    }

    ScriptPin? CurrentPin(Role role,RevisionTarget target)=>
        blueprints.FindScope(target.ObjectId) is {} scope&&PinScope(role,scope)&&
        scope.Insertion!.FindBinding(target) is {} b?Pin(role,scope,b):null;

    internal object InspectPin(string id,string field,long revision,JsonElement? candidate,bool readOnly)
    {
        lock(gate){
            var role=McpRole();var target=new RevisionTarget(id,field);
            if(revision!=journal.Revision||CurrentPin(role,target) is not {} pin)
                throw new InvalidOperationException("Unavailable port");
            var insertion=blueprints.Insertion(target)!;
            var b=insertion.FindBinding(target)!;
            object? proposal=null;
            if(candidate is {} value){
                if(readOnly||NativeMcpPlan("script-pin",target,value,role)==null)throw new InvalidOperationException("Unavailable wiring");
                proposal=new{revision,changes=new[]{new{id,field,version=pin.Version,value}}};
            }
            object? Example(string key){
                if(key=="constant")return null;
                var parts=key.Split(':',3);
                return parts[0] switch{
                    "input"=>new{input=parts[1]},
                    "local"=>new{local=parts[1]},
                    "node" when parts.Length==3=>new{node=parts[1],output=parts[2]},
                    "node"=>new{node=parts[1]},
                    _=>null};
            }
            var options=insertion.BindingOptions(b,journal).Select(o=>new{o.Key,o.Label,o.SourceCell,o.SourcePort,pinValue=Example(o.Key)}).ToArray();
            return new{revision,pin,options,expression=BlueprintInsertion.SupportsExpression(b),
                canPropose=!readOnly,proposal};
        }
    }
}

internal sealed partial class BlueprintInsertion
{
    internal string LocalLabel(string id)=>expanded["locals"]?.AsArray().FirstOrDefault(x=>x?["id"]?.ToString()==id)?["name"]?.ToString()??id;
    internal string? SourceFeature(Binding b,string name)=>Producer(b,name)?.Inserted?.Call?["feature"]?.ToString();
}

internal sealed partial class FunctionCreation
{
    internal string[] WiringLabels(JsonElement arg,RevisionJournal journal)
    {
        if(installed==null||StringAt(arg,"source") is not {} source||!StateIds(installed).Contains(source))return [];
        return [source,journal.Get(new(source,"State")).Value.GetString()!];
    }
}
