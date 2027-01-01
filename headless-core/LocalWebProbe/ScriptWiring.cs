using System.Text.Json;
using Confectory.Headless.Core;

// Project wiring is a confirmed read model. The editor and MCP both address
// one existing port, never an arbitrary node, source file or replacement graph.
internal sealed partial class TargetCollaborationProbe
{
    sealed record ScriptPin(string Id,string Field,string Caller,string Cell,string Function,string Name,
        string Type,string Kind,long Version,JsonElement Value,string[] Related,string[] Sources,string? LocalName);
    bool PinScope(Role role,BlueprintScopeIndex.Scope scope)=>
        MenuOwner(role)&&scope.Insertion is {PrivateStructure:false}&&!scope.ReadOnlyTopology&&scope.Observed?.ScopedProviderProof!=true&&
        ActiveEntry(role,scope.Id)&&CanReceive(role,scope.ViewTarget)&&blueprints.TargetGraphs.ActiveScope(scope.Id)&&
        semantic?.TypedTransfer?.Destination(scope.Id)==null;

    ScriptPin? Pin(Role role,BlueprintScopeIndex.Scope scope,BlueprintInsertion.Binding b)
    {
        var t=b.Target;
        var insertion=scope.Insertion!;
        if(!insertion.SupportsType(b.ValueType)||t.FieldId.Length>128||
            insertion.TypeOwner(b.ValueType) is {} contract&&!ActiveEntry(role,contract)||
            !CanReceive(role,t)||!blueprints.Available(t,journal)||!MayWrite(new Session("",role),t))return null;
        string function=b.Owner?.Call?["feature"]?.ToString()??"";
        if(function!=""&&!ActiveEntry(role,function))return null;
        var saved=insertion.BindingValue(b,journal);
        string caller=Describe(role,scope.Id).Document?.Function??scope.Id;
        string cell=b.Owner?.Key??b.ValueNode??b.LocalId??"return";
        string kind=b.LocalId!=null?"variable":b.Owner?.IsSet==true||t.FieldId.StartsWith("$set-binding:",StringComparison.Ordinal)?"assignment":
            b.Owner!=null||b.ArgumentPort!=null?"argument":"output";
        var related=new HashSet<string>(StringComparer.Ordinal);
        var sources=new HashSet<string>(StringComparer.Ordinal);
        if(insertion.TypeOwner(b.ValueType) is {} owner)related.Add(owner);
        if(b.Owner?.Parent is {Length:>0} parent)related.Add(parent);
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
        if(b.Owner?.Call?["iteration"]!=null){
            related.Add("repeat");related.Add("반복");
            related.Add(b.Owner.Call["intent"]!.ToString());
        }
        if(b.Owner?.KindConstant?.Read is {} read){
            if(!read.Owners.All(id=>ActiveEntry(role,id)))return null;
            related.Add(read.Label);related.Add(read.Schema);
            if(read.ObjectId is {} ownerId&&Describe(role,ownerId).DisplayName is {} label)related.Add(label);
        }
        if(b.LocalId!=null||kind=="assignment"){
            var destination=b.Owner?.Set?["local"]?.ToString()??b.Name;
            related.Add(destination);
            related.Add(insertion.LocalLabel(destination));
        }
        foreach(var id in new[]{scope.Id,caller,function}.Where(id=>id!=""&&ActiveEntry(role,id)))
            if(Describe(role,id).DisplayName is {Length:>0} label)related.Add(label);
        return new(scope.Id,t.FieldId,caller,cell,function==""?b.Owner?.Local?.Id??"":function,b.Name,
            b.ValueType,kind,saved.Version,saved.Value.Clone(),related.ToArray(),sources.ToArray(),b.LocalId==null?null:insertion.LocalLabel(b.LocalId));
    }
    IEnumerable<ScriptPin> ScriptPins(Role role)
    {
        foreach(var scope in blueprints.Scopes.OrderBy(s=>s.Id,StringComparer.Ordinal)){
            if(!PinScope(role,scope))continue;
            foreach(var b in scope.Insertion!.Bindings().OrderBy(b=>b.Target.FieldId,StringComparer.Ordinal))
                if(Pin(role,scope,b) is {} pin)yield return pin;
        }
    }

    bool FieldVisible(string graph,string id)=>!blueprints.CapturedReturns.IsChangedFeature(id)&&roles.Values.Where(r=>r.Read.Contains(graph)).All(r=>ActiveEntry(r,id));
    static string SourceLabel(BlueprintInsertion insertion,BlueprintInsertion.Slot slot,BlueprintInsertion.FieldRead read)=>
        read.Input.StartsWith("node:",StringComparison.Ordinal)&&insertion.OutputSource(slot,read.Input[5..]) is {} id?id+" · ":"";

    object[] ScriptOutputs(BlueprintInsertion.Slot slot)
    {
        var insertion=blueprints.Insertion(slot.Target)!;
        return insertion.SlotOutputs(slot,journal).Select(output=>(object)new{output.Name,output.Type,output.Label,
            operations=insertion.OutputChoices(slot,output,id=>FieldVisible(slot.Target.ObjectId,id))
                .Select(r=>new{label=SourceLabel(insertion,slot,r)+r.Label,r.InputType,r.Command}).ToArray()}).ToArray();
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
            if(words[0]=="extract-flow"){
                if(words.Length is not (4 or 5)||offset!=0||revision==null||readOnly||
                   PreviewExtract(new Session("",role),words[1],words[2],words[3],words.ElementAtOrDefault(4),revision.Value) is not {} plan)
                    throw new LocalMcpBridge.McpRefusal("invalid_flow_range_or_contract");
                return plan;
            }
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
                foreach(var scope in blueprints.Scopes.Where(scope=>PinScope(role,scope)).OrderBy(scope=>scope.Id,StringComparer.Ordinal)){
                    var local=scope.Insertion!;
                    if(blueprints.IsRelocation(local.Relocation.Target)&&blueprints.Available(local.Relocation.Target,journal)&&
                        MayWrite(new Session("",role),local.Relocation.Target)&&CanReceive(role,local.Relocation.Target)&&
                        Basis(local.Relocation.Target).All(t=>CanReceive(role,Key(t)))){
                        var graph=scope.View(journal);
                        long version=Version(local.Relocation.Target);
                        var replacements=local.Relocation.Replacements(graph).ToDictionary(p=>(p.Name,p.Cell));
                        foreach(string command in local.RelocationChoices(journal)){
                            var value=JsonSerializer.SerializeToElement(command);
                            if(local.Relocation.SequenceContract(value,version,graph) is not {} contract)continue;
                            using var details=JsonDocument.Parse(command);
                            var fields=details.RootElement;
                            var ports=fields.GetProperty("op").GetString()=="replace"?
                                replacements.GetValueOrDefault((fields.GetProperty("source").GetString()!,fields.GetProperty("from").GetString()!)):null;
                            var label=BlueprintRelocation.SequenceTitle(value,ports);
                            if(!Match(scope.Id+" region 지역 함수 "+label+" "+command+" "+contract))continue;
                            var change=new{id=scope.Id,field=BlueprintRelocation.Field,version=Version(local.Relocation.Target),value};
                            yield return new{kind="region",id=scope.Id,label,contract,ports,proposal=new{revision=journal.Revision,changes=new[]{change}}};
                        }
                    }
                    foreach(var slot in blueprints.Slots(scope.Id,journal).Where(slot=>!journal.Contains(slot.Target)&&
                        slot.Target.FieldId.Length<=128&&MayWrite(new Session("",role),slot.Target)&&CanReceive(role,slot.Target))){
                        foreach(var read in scope.Insertion!.ChoicesAt(slot,id=>FieldVisible(scope.Id,id)&&ActiveEntry(role,id),journal)
                            .Where(read=>Match(scope.Id+" "+read.Op+" "+SourceLabel(scope.Insertion,slot,read)+read.Label+" "+
                                (read.ObjectId is {} obj?Describe(role,obj).DisplayName:"")+" "+string.Join(" ",read.Owners)))){
                            yield return new{id=scope.Id,field=slot.Target.FieldId,name=read.Path,read.Type,kind="schema-field",
                                label=SourceLabel(scope.Insertion,slot,read)+read.Label,read.Input,read.Schema,read.Op,read.ObjectId,slot.From,slot.To,frame=slot.Parent,version=0,
                                inspect=new{id=scope.Id,pinField=slot.Target.FieldId,bindingRevision=journal.Revision},pinValue=read.Command};
                        }
                    }
                }
                foreach(var b in functions?.VisibleBindings(journal,t=>McpTargetVisible(role,t))??[]){
                    string fn=b.Binding.GetProperty("$ref").GetString()!;
                    foreach(var arg in b.Binding.GetProperty("arguments").EnumerateArray()){
                        var name=arg.GetProperty("name").GetString()!;
                        var type=b.Signature.Args.Single(a=>a.Name==name).Type;
                        var labels=functions!.WiringLabels(arg.TryGetProperty("source",out var source)?source.GetString():null,journal);
                        if(Match(string.Join(" ",b.Id,b.Label,b.Screen,fn,name,type,arg.GetRawText(),string.Join(" ",labels))))
                            yield return new{b.Id,b.Screen,b.Label,field="Action",function=fn,name,type,kind="button",related=labels,
                                version=Version(new(b.Id,"Action")),inspect=new{id=b.Id,bindingRevision=journal.Revision}};
                    }
                    foreach(var (name,type,state) in b.Writes()){
                        var labels=functions!.WiringLabels(state,journal);
                        string kind=name=="return"?"반환 결과":"출력";
                        if(Match(string.Join(" ",b.Id,b.Label,b.Screen,fn,name,type,kind,"output",string.Join(" ",labels))))
                            yield return new{b.Id,b.Screen,b.Label,field="Action",function=fn,name,type,kind="button-output",related=labels,
                                version=Version(new(b.Id,"Action")),inspect=new{id=b.Id,bindingRevision=journal.Revision}};
                    }
                }
            }
            var rows=Hits().Skip(offset).Take(17).ToArray();
            return new{revision=journal.Revision,readOnly,matches=rows.Take(16),next=rows.Length>16?(int?)(offset+16):null,
                nextStep="For region hits use the exact proposal with workspace_stage. For other hits use workspace_inspect with inspect. For script pins choose an option and preview pinValue. Button inputs use preview {name,source} or {name,literal}. For button-output use preview {name,state} with a different listed state ID from outputs[].states or resultStates for return. Send proposal to workspace_stage for owner review."};
        }
    }

    ScriptPin? CurrentPin(Role role,RevisionTarget target)=>
        blueprints.FindScope(target.ObjectId) is {} scope&&PinScope(role,scope)&&
        scope.Insertion!.FindBinding(target) is {} b?Pin(role,scope,b):null;

    static void RequirePinChange(ScriptPin pin,JsonElement value,BlueprintInsertion insertion,BlueprintInsertion.Binding binding)
    {
        if(JsonElement.DeepEquals(pin.Value,value))throw new LocalMcpBridge.McpRefusal("pin_unchanged");
        if(!insertion.Valid(binding.Target,value))
            throw new LocalMcpBridge.McpRefusal(value.ValueKind!=JsonValueKind.Object?"pin_shape":
                value.TryGetProperty("constant",out _)?"pin_literal":value.TryGetProperty("node",out _)?"pin_producer":"pin_contract");
    }

    bool PinGroup(TargetBasis[] group)=>group.Length is >=2 and <=8&&group[0]!=null&&
        group.All(item=>item!=null&&item.Id==group[0].Id&&blueprints.FindBinding(Key(item))!=null);

    TargetBasis[] PinBasis(TargetBasis[] group)
    {
        var edited=group.Select(Key).ToHashSet();
        return edited.SelectMany(key=>Basis(key).Concat(Affected(key))).Where(row=>!edited.Contains(Key(row)))
            .Distinct().OrderBy(row=>row.Id,StringComparer.Ordinal).ThenBy(row=>row.Field,StringComparer.Ordinal).ToArray();
    }
    bool CurrentPinGroup(Session author,TargetBasis[] group,TargetBasis[] basis)=>
        !journal.IsUncertain&&PinGroup(group)&&MenuOwner(author.Role)&&group.Length+basis.Length<=64&&
        group.Select(Key).Distinct().Count()==group.Length&&group.All(item=>CurrentPin(author.Role,Key(item))?.Version==item.Version)&&
        basis.SequenceEqual(PinBasis(group))&&basis.All(item=>CanReceive(author.Role,Key(item)));

    bool PinPlan(RevisionChange[] changes)=>blueprints.Insertion(changes[0].Target) is {} insertion&&
        insertion.VerifyBindingSet(changes,key=>journal.Contains(key)?journal.Get(key):null);

    // Return identities and versions only. Values remain in the browser until
    // peers have had the opportunity to object to the whole dependency set.
    IResult PreparePins(Session author,TargetBasis[] targets)
    {
        if(!MenuOwner(author.Role))return Results.StatusCode(403);
        if(targets.Any(item=>item==null||item.Id is not {Length:>0 and <=512}||item.Field is not {Length:>0 and <=128})||
            !PinGroup(targets))return Results.BadRequest(new{error="같은 공개 함수에서 편집할 수 있는 연결 2~8개를 선택하세요."});
        var basis=PinBasis(targets);
        return CurrentPinGroup(author,targets,basis)?Results.Json(new{targets,basis}):
            Results.Conflict(new{error="연결 대상이나 의존 관계가 변경되었습니다. 초안을 유지하고 새로 확인하세요."});
    }

    GroupUndoPlan? PinInverse(Session author,RevisionHistoryChange[] rows,RevisionHistoryEntry[] history)
    {
        var group=rows.Select(row=>new TargetBasis(row.Target.ObjectId,row.Target.FieldId,row.After.Version)).ToArray();
        var basis=PinBasis(group);
        if(!CurrentPinGroup(author,group,basis))return null;
        var locked=group.Concat(basis).Select(Key).ToHashSet();
        if(history.Skip(1).Any(h=>h.Changes.Any(change=>locked.Contains(change.Target))))return null;
        // A port's unedited initial value lives in the admitted graph. The
        // first confirmed delta can therefore have no prior journal record.
        var inverse=rows.Select(row=>new RevisionChange(row.Target,row.After.Version,
            row.Before?.Value??blueprints.FindBinding(row.Target)!.Initial)).ToArray();
        return PinPlan(inverse)?new(group,basis,inverse):null;
    }

    internal object InspectPin(string id,string field,long revision,JsonElement? candidate,bool readOnly)
    {
        lock(gate){
            var role=McpRole();var target=new RevisionTarget(id,field);
            if(revision==journal.Revision&&blueprints.Find(target) is {} slot&&!journal.Contains(target)&&
                blueprints.FindScope(id) is {} scope&&PinScope(role,scope)&&MayWrite(new Session("",role),target)&&CanReceive(role,target)&&
                blueprints.Available(target,journal)){
                var reads=scope.Insertion!.ChoicesAt(slot,owner=>FieldVisible(id,owner)&&ActiveEntry(role,owner),journal).ToArray();
                if(reads.Length==0)throw new LocalMcpBridge.McpRefusal("pin_contract");
                object? insert=null;
                if(candidate is {} command){
                    if(readOnly)throw new LocalMcpBridge.McpRefusal("read_only");
                    if(NativeMcpPlan("script-field",target,command,role)==null)throw new LocalMcpBridge.McpRefusal("pin_contract");
                    insert=new{revision,changes=new[]{new{id,field,version=0,value=command}}};
                }
                return new{revision,id,field,slot.From,slot.To,options=reads.Select(r=>new{label=SourceLabel(scope.Insertion,slot,r)+r.Label,r.Type,r.Op,r.ObjectId,pinValue=r.Command}).ToArray(),
                    canPropose=!readOnly,proposal=insert};
            }
            if(revision!=journal.Revision||CurrentPin(role,target) is not {} pin)
                throw new LocalMcpBridge.McpRefusal("pin_stale");
            var insertion=blueprints.Insertion(target)!;
            var b=insertion.FindBinding(target)!;
            object? proposal=null;
            if(candidate is {} value){
                if(readOnly)throw new LocalMcpBridge.McpRefusal("read_only");
                RequirePinChange(pin,value,insertion,b);
                if(NativeMcpPlan("script-pin",target,value,role)==null)throw new LocalMcpBridge.McpRefusal("pin_graph");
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
            return new{revision,pin,options,typeOwner=insertion.TypeOwner(b.ValueType),array=b.ValueType.EndsWith("[]",StringComparison.Ordinal),
                frame=b.Owner?.Parent??"",mode=b.Mode,expression=BlueprintInsertion.SupportsExpression(b),
                canPropose=!readOnly,proposal};
        }
    }
}

internal sealed partial class BlueprintInsertion
{
    internal string LocalLabel(string id)=>expanded["locals"]?.AsArray().FirstOrDefault(x=>x?["id"]?.ToString()==id)?["name"]?.ToString()??id;
    internal string? SourceFeature(Binding b,string name){
        var slot=Producer(b,name)?.Inserted;
        return slot?.Call?["feature"]?.ToString()??slot?.KindConstant?.Id;
    }
}

internal sealed partial class FunctionCreation
{
    internal string[] WiringLabels(string? source,RevisionJournal journal)
    {
        if(installed==null||source==null||!StateIds(installed).Contains(source))return [];
        return [source,journal.Get(new(source,"State")).Value.GetString()!];
    }
}
