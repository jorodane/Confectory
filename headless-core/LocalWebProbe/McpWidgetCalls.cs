using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// Imported ProjectPack declarations have a fixed named signature. Never resolve
// a label, unbound provider, scoped implementation or caller-supplied C# here.
internal sealed partial class FunctionCreation
{
    Dictionary<string,(string Name,FunctionSignature Signature)> widgetFunctions=new(StringComparer.Ordinal);

    // Keep these out of Widget state/literal and Blueprint composition menus.
    readonly Dictionary<string,(string Name,FunctionSignature Signature)> arrayFunctions=new(StringComparer.Ordinal);
    bool TryExpression(string id,out (string Name,FunctionSignature Signature) value)=>
        arrayFunctions.TryGetValue(id,out value)||widgetFunctions.TryGetValue(id,out value);

    // A project-owned frame composition is NOT a registry entry and
    // grants no synchronous private Action or additional pack rights.
    readonly Dictionary<string,PackCall> frameFunctions=new(StringComparer.Ordinal);
    static bool InitialDelay(JsonElement value)=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out var number)&&number>=0;
    static string FrameClause(Composition? chain)
    {
        if(chain?.Mode is not {} mode)return "";
        var contract=chain.ExecutionTarget is {} executionTarget?JsonSerializer.Serialize(new{schema=4,completion="done",frame=mode,executionTarget})
            :chain.Layout?.IntervalInputs is {Length:>0} intervals
            ?JsonSerializer.Serialize(new{schema=3,completion="done",frame=mode,intervalInputs=intervals})
            :JsonSerializer.Serialize(new{schema=2,completion="done",frame=mode});
        return "value blueprintAsync = "+JsonSerializer.Serialize(contract)+"; ";
    }

    readonly HashSet<string> importedCells=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> frameDeclarations=new(StringComparer.Ordinal);
    void ObserveFrame(string name,FunctionSignature sig,Composition chain)
    {
        string id=Qualified(name);
        if(chain.Mode is not {} mode){
            frameFunctions.Remove(id);
            frameDeclarations.Remove(id);
            return;
        }
        var source=FeatureSource(name,sig,chain:chain);
        var declaration=new Parser(source,"<frame-composition>").ParseElement();
        frameDeclarations[id]=source;
        frameFunctions[id]=new(id,"",name,sig,Qualified(name+"_Body"),
            new(StringComparer.Ordinal),new("done",mode,FeatureBlueprint.ContractHash(declaration),
                chain.Layout?.IntervalInputs is {Length:>0} intervals?intervals:null));
    }
    void ObserveImports(RevisionCommit commit)
    {
        foreach(var c in commit.Changes)
            if(MarkerName(c.Target) is {} name&&(c.Target==Marker(name)||BlueprintMarker(c.Target)&&(Shape(c.Value,"calls","type")||ValidPanelImports()))&&
                commit.Changes.Any(row=>row.Target==ImportTarget(name))&&
                Read(Qualified(name),c.Value,BlueprintMarker(c.Target)) is {Signature:var sig}&&(Primitive(sig.Return)||ArrayReturn(sig))&&
                sig.Args.All(a=>(a.Mode==null||(BlueprintMarker(c.Target)||commit.WorkerOrigin?.Helper=="local-mcp")&&a.IsOut)&&(Primitive(a.Type)||ValueArrayContract.Supports(a.Type)||BlueprintMarker(c.Target)&&InformationReferences.IsType(a.Type)||!BlueprintMarker(c.Target)&&ExpressionPin(a))))
            {
                if(!BlueprintMarker(c.Target)&&!ArrayReturn(sig)&&sig.Args.Any(p=>ValueArrayContract.Supports(p.Type))){
                    arrayFunctions[Qualified(name)]=(name,sig);continue;
                }
                widgetFunctions[Qualified(name)]=(name,sig);
                if(BlueprintMarker(c.Target)&&!Shape(c.Value,"calls","type"))importedCells.Add(Qualified(name));
                else if(BlueprintMarker(c.Target)){
                    var calls=c.Value.GetProperty("calls");
                    if(Compose(c.Value)?.Chain is {} chain)ObserveFrame(name,sig,chain);
                    composed.Add(Qualified(name),calls.Clone());
                }
            }
    }

    internal RevisionChange[]? WidgetFunctionPlan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains,Func<RevisionTarget,bool>? visible=null,Func<RevisionTarget,bool>? writable=null)
    {
        if(BlueprintMarker(target))
            return installed!=null&&Compose(value,visible,writable:writable)!=null&&Plan(target,value,contains) is {Length:5} chain?chain:null;
        if(MarkerName(target) is not {} name||target!=Marker(name)||
            Read(Qualified(name),value) is not {} def||def.Signature.Args.Count is <1 or >4||
            !(Primitive(def.Signature.Return)||ArrayReturn(def.Signature))||def.Signature.Args.Any(a=>a.Mode!=null&&!a.IsOut||!(Primitive(a.Type)||ExpressionPin(a))||
                a.Name=="calls"||!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(a.Name))||
            !ExpressionBody(def.Signature,def.Text))return null;
        return Plan(target,value,contains) is {Length:4} plan?plan:null;
    }

    // A source is the stable ID of the object owning Initial. A button
    // forwarding another object's state is not an additional state.
    string? StateName(string? id,string type)
    {
        if(installed==null||id==null||Archived(id))return null;
        if(instances.TryGetValue(id,out var state))return type==state.Type?Symbol(state):null;
        if(AllPages().FirstOrDefault(p=>Root(p)==id) is {} page)return page.HasState&&type==page.Type?DefaultSymbol(page):null;
        return Extra(id) is {Source:null} owner&&owner.Type==type?owner.State:null;
    }
    static string? StringAt(JsonElement item,string key)=>item.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
    sealed record Call(string Function,string Destination,string[] Arguments,string? Enabled,string? NextCondition,string[] Outputs,PackCall? Async=null,int CancelAfter=0,bool CancelOnRepeat=false)
    {
        // Bind the exact async contract emitted by Core. A synchronous
        // import is never called or waited on in this adapter.
        internal string BeginFrame(int index,string transition,int fault,int canceled){
            var pack=Async!;
            bool cooperative=pack.Frame!.Mode=="cooperative";
            var contract=cooperative?BlueprintAsync.CancelInterface(pack.Id):BlueprintAsync.Interface(pack.Id);
            var args=string.Join(",",Arguments.Where(x=>!x.StartsWith("out ",StringComparison.Ordinal)));
            if(cooperative)args=BlueprintAsync.WithArgument("lifetime!.Token",args);
            var writes=pack.Signature.Args.Where(a=>a.IsOut).Select((a,i)=>"state_"+Outputs[i]+"=result."+a.Name+";");
            return $$"""
                case {{index}}:{
                    failurePage={{fault}};cancelPage={{canceled}};
                    deadline={{(CancelAfter==0?"long.MaxValue":"Environment.TickCount64+"+CancelAfter+"L")}};
                    {{(cooperative?"lifetime=new System.Threading.CancellationTokenSource();":"")}}
                    var task=(({{contract}})calls.{{Function}}).InvokeAsync({{args}});
                    outstanding=task;
                    publish=()=>{
                        var result=task.GetAwaiter().GetResult();
                        state_{{Destination}}=result.{{BlueprintAsync.ReturnName(pack.Signature)}};
                        {{string.Concat(writes)}}{{transition}}
                    };
                    break;
                }
                """;
        }
        internal string Code{
            get{
                if(Async!=null)throw new InvalidOperationException("Frame owner required");
                var invoke="calls."+Function+".Invoke("+string.Join(",",Arguments)+");";
                if(Outputs.Length==0)return "state_"+Destination+"="+invoke;
                // No state is passed by reference. Even a provider that throws
                // after assigning an out parameter cannot publish half a result.
                var writes=Outputs.Select((state,i)=>"state_"+state+"=widgetOut"+i+";");
                return "{var widgetReturn="+invoke+"state_"+Destination+"=widgetReturn;"+string.Concat(writes)+"}";
            }
        }
    }
    Call? ResolveCall(JsonElement value,(string Name,FunctionSignature Signature)? candidate=null,
        Func<string,string,JsonElement,string>? publish=null,Func<string?,string,string?>? variable=null)
    {
        variable??=StateName;
        if(value.ValueKind!=JsonValueKind.Object||StringAt(value,"$ref") is not {} id)return null;
        List<string> fields=["$ref","signature","arguments","result"];
        if(value.TryGetProperty("waitMilliseconds",out var wait)){
            if(wait.ValueKind!=JsonValueKind.Number||!wait.TryGetInt32(out var delay)||delay<=0)return null;
            fields.Add("waitMilliseconds");
        }
        if(value.TryGetProperty("next",out _)){
            if(StringAt(value,"next") is not {} next||!IsGameRoot(next))return null;
            fields.Add("next");
        }
        PackCall? asynchronous=null;
        int cancelAfter=0;bool cancelOnRepeat=false;
        (string Name,FunctionSignature Signature) f;
        if(candidate is {} symbol&&id==Qualified(symbol.Name))f=symbol;
        else if(!widgetFunctions.TryGetValue(id,out f)){
            if(!packCalls.TryGetValue(id,out var pack)||StringAt(value,"packVersion")!=pack.Version)return null;
            fields.Add("packVersion");f=(pack.Alias,pack.Signature);
        }
        if((frameFunctions.GetValueOrDefault(id)??packCalls.GetValueOrDefault(id)) is {Frame:{} frame} provider){
                if(StringAt(value,"frameContract")!=frame.Contract)return null;
                asynchronous=provider;
                fields.Add("frameContract");
                foreach(var route in new[]{"onFault","onCanceled"})
                    if(value.TryGetProperty(route,out _)){
                        if(StringAt(value,route) is not {} page||!IsGameRoot(page))return null;
                        fields.Add(route);
                    }
                if(value.TryGetProperty("cancelOnRepeat",out var repeat)){
                    if(frame.Mode!="cooperative"||repeat.ValueKind!=JsonValueKind.True)return null;
                    cancelOnRepeat=true;fields.Add("cancelOnRepeat");
                }
                if(value.TryGetProperty("cancelAfterMilliseconds",out var timeout)){
                    if(frame.Mode!="cooperative"||timeout.ValueKind!=JsonValueKind.Number||
                        !timeout.TryGetInt32(out cancelAfter)||cancelAfter<=0)return null;
                    fields.Add("cancelAfterMilliseconds");
                }
        }
        // Conditions are reads of confirmed scalar slots. Never invoke code to
        // draw a frame, check a hit or decide whether an action may run.
        string? enabled=null,after=null;
        if(value.TryGetProperty("enabledWhen",out _)){
            if((enabled=variable(StringAt(value,"enabledWhen"),"bool"))==null)return null;
            fields.Add("enabledWhen");
        }
        if(value.TryGetProperty("nextWhen",out _)){
            if(!fields.Contains("next")||StringAt(value,"nextWhen") is not {} condition)return null;
            if(condition=="$result"){
                if(f.Signature.Return!="bool")return null;
                condition=StringAt(value,"result")??"";
            }
            if((after=variable(condition,"bool"))==null)return null;
            fields.Add("nextWhen");
        }
        // A second destination requires the same call's bool result. Never
        // dispatch again to obtain a predicate, or infer a branch from a label.
        if(value.TryGetProperty("nextElse",out _)){
            if(StringAt(value,"nextWhen")!="$result"||StringAt(value,"nextElse") is not {} other||
                !IsGameRoot(other)||other==StringAt(value,"next"))return null;
            fields.Add("nextElse");
        }
        int count=f.Signature.Args.Count(a=>a.IsOut);
        JsonElement outputs=default;
        if(count!=0){
            if(!value.TryGetProperty("outputs",out outputs)||outputs.ValueKind!=JsonValueKind.Array||
               outputs.GetArrayLength()!=count)return null;
            fields.Add("outputs");
        }
        if(!Shape(value,fields.ToArray())||StringAt(value,"signature")!=f.Signature.Format()||
            variable(StringAt(value,"result"),f.Signature.Return) is not {} destination||
            value.GetProperty("arguments") is not {ValueKind:JsonValueKind.Array} args||
            args.GetArrayLength()!=f.Signature.Args.Count-count)return null;
        var inputs=new List<string>();
        var destinations=new List<string>();
        var used=new HashSet<string>(StringComparer.Ordinal){destination};
        int index=0;
        foreach(var a in f.Signature.Args){
            if(a.IsOut){
                var pin=outputs[destinations.Count];
                if(!Shape(pin,"name","state")||StringAt(pin,"name")!=a.Name||
                   variable(StringAt(pin,"state"),a.Type) is not {} state||!used.Add(state))return null;
                inputs.Add("out "+a.Type+" widgetOut"+destinations.Count);
                destinations.Add(state);
                continue;
            }
            if(a.Mode!=null)return null;
            var row=args[index++];
            if(row.ValueKind!=JsonValueKind.Object||StringAt(row,"name")!=a.Name)return null;
            if(InformationReferences.IsType(a.Type)){
                if(asynchronous!=null||!Shape(row,"name","supplier")||StringAt(row,"supplier") is not {} actual||
                   Witness(id,a.Name) is not {} required||!AcceptsSource(required,actual)||
                   LiveSource(actual,null)?.Signature.Return!=a.Type)return null;
                inputs.Add("calls."+PackAlias(actual)+".Invoke()");
            }
            else if(a.Type==ManagedReference.ClrType){
                if(!referenceCalls.TryGetValue(id,out var profile)||ReferenceValue(row) is not {} r||
                    profile.Inputs[index-1] is not {} pin||r.Kind!=pin.Kind||r.Format!=pin.Format)return null;
                inputs.Add("new global::"+ManagedReference.ClrType+"{Id="+JsonSerializer.Serialize(r.Id)+
                    ",Hash="+JsonSerializer.Serialize(r.Hash)+",Kind="+JsonSerializer.Serialize(r.Kind)+
                    ",Format="+JsonSerializer.Serialize(r.Format)+"}");
            }
            else if(ValueArrayContract.Supports(a.Type)){
                if(!composed.ContainsKey(id)&&!packCalls.ContainsKey(id)&&!ArrayReturn(f.Signature))return null;
                // A pack cannot mutate the caller's state through an input alias.
                if(Shape(row,"name","source")&&variable(StringAt(row,"source"),a.Type) is {} snapshot){
                    inputs.Add("("+a.Type+")state_"+snapshot+".Clone()");
                    continue;
                }
                if(!Shape(row,"name","literal"))return null;
                try{
                    var values=ValueArrayContract.Decode(a.Type,row.GetProperty("literal"));
                    inputs.Add(publish?.Invoke(a.Name,a.Type,row.GetProperty("literal"))??
                        "new "+a.Type+"{"+string.Join(",",values.Cast<object>().Select(v=>JsonSerializer.Serialize(v)))+"}");
                }catch(InvalidDataException){return null;}
            }
            else if(Shape(row,"name","source")&&variable(StringAt(row,"source"),a.Type) is {} source)inputs.Add("state_"+source);
            else if(Shape(row,"name","literal")&&row.GetProperty("literal") is {} literal&&InitialValue(a.Type,literal)&&
                    !(asynchronous?.Frame?.IntervalInputs?.Contains(a.Name)==true&&literal.GetInt32()<0))
                inputs.Add(publish!=null?publish(a.Name,a.Type,literal):a.Type=="int"?literal.GetInt32().ToString(System.Globalization.CultureInfo.InvariantCulture):JsonSerializer.Serialize(literal));
            else return null;
        }
        return new(f.Name,destination,inputs.ToArray(),enabled,after,destinations.ToArray(),asynchronous,cancelAfter,cancelOnRepeat);
    }
    internal bool CanRoute(JsonElement value,Func<RevisionTarget,bool> visible,bool media=false,ScreenDefinition? declaring=null)=>
        Navigation(value) is {} screen?visible(new(screen,"DocumentTitle")):IsManagedCall(value)==media&&
        ResolveCall(value,variable:declaring==null?StateName:(id,type)=>ScreenVariable(declaring,id,type))!=null&&VisibleArguments(value,visible)&&
        new[]{"next","nextElse","onFault","onCanceled"}.All(port=>StringAt(value,port) is not {} to||visible(new(to,"DocumentTitle")))&&CanUseFunction(StringAt(value,"$ref")!,visible);

    object[] CallOptions(Func<RevisionTarget,bool> visible,Func<RevisionTarget,bool> siteVisible)=>widgetFunctions.Where(pair=>!frameFunctions.ContainsKey(pair.Key)&&!pair.Value.Signature.Args.Any(a=>a.IsOut))
        .Select(pair=>(pair.Key,pair.Value,dependencies:Dependencies(pair.Key,visible)))
        .Where(pair=>pair.dependencies!=null)
        .OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>(object)new{pair.dependencies,
            id=pair.Key,moduleCall=BoundSlot(pair.Key),signature=pair.Value.Signature.Format(),inputs=pair.Value.Signature.Args.Select(a=>new{a.Name,a.Type}),
            result=pair.Value.Signature.Return,origin="project",calls=composed.TryGetValue(pair.Key,out var steps)?(JsonElement?)steps:null})
        .Concat(packCalls.Values.Where(p=>p.Frame==null&&!referenceCalls.ContainsKey(p.Id)&&!p.Signature.Args.Any(a=>a.IsOut)&&visible(EntryBody)).Select(p=>(object)new{
            id=p.Id,p.FrameSafe,origin="pack",pack=PackPaths.Namespace(p.Id),packVersion=p.Version,
            implementation=p.Implementation,targets=p.Targets,signature=p.Signature.Format(),dispatch=VirtualTable(p.Id,siteVisible),
            inputs=p.Signature.Args.Select(a=>new{a.Name,a.Type}),result=p.Signature.Return})).ToArray();
}

internal sealed partial class TargetCollaborationProbe
{
    bool GameDisplay(RevisionTarget target)=>target.FieldId==FunctionCreation.DisplayField&&functions?.IsGameRoot(target.ObjectId)==true;
    bool GameButton(RevisionTarget target)=>GameDisplay(target)||target.FieldId=="Action"&&
        functions?.WidgetSchemas.GetValueOrDefault(target.ObjectId)==WidgetLayouts.Button;

    internal WorkerScalarProposal McpWidgetCalls(McpChange[] changes,long revision)
    {
        lock(gate){
            if(changes.Length is <1 or >4||changes.Any(c=>c==null||c.Id==null||(c.Field=="Action"?c.Value.ValueKind!=JsonValueKind.Object:c.Field is not (FunctionCreation.DisplayField or "KeyCode" or "InputAction" or "SoundCue")||c.Value.ValueKind!=JsonValueKind.String)))
                throw new InvalidOperationException("Expected Action, KeyCode, InputAction, SoundCue or StatusLabels");
            return CaptureNativeMcp("widget-call",new(changes[0].Id,changes[0].Field),JsonSerializer.SerializeToElement(changes),revision);
        }
    }
    internal WorkerScalarProposal McpComposition(string root,string name,JsonElement calls,string type,long revision)
    {
        lock(gate){
            if(functions==null||!McpName(name)||root!=functions.WidgetRoot)throw new InvalidOperationException("Confirmed game function scope required");
            return CaptureNativeMcp("widget-function",functions.Marker(name,true),JsonSerializer.SerializeToElement(new{calls,type}),revision);
        }
    }
    // A registered project entry already owns the normal function creation
    // marker + signature + common implementation + import transaction. It
    // needs no Widget, sample body or game-specific runtime pack.
    bool IndependentDeclaration(Role role)=>functions is {WidgetRoot:null} f&&MenuOwner(role)&&
        !journal.IsUncertain&&McpTargetVisible(role,f.EntryBody)&&MayWrite(new Session("",role),f.EntryBody)&&
        Basis(f.EntryBody).Length==0&&Affected(f.EntryBody).Length==0&&
        targetBodies?.Slots(f.Anchor,journal).Any(s=>journal.Contains(s.Target))!=true;

    object? DeclarationSpec(Role role)=>IndependentDeclaration(role)?
        new{operation="workspace_stage_function",site=functions!.Anchor,name="[A-Z][a-z0-9]{0,31}",
            parameters="1-4 distinct {name,type} inputs. int/bool, or direct value arrays with named scalar outputs or one same-type array return.",
            arrays=new{types=new[]{"int[]","bool[]","string[]"},targets=CurrentHomeTargets().Where(ValueArrayContract.Target).ToArray(),
                elementLimit=ValueArrayContract.Limit,stringLimit=ValueArrayContract.StringLimit,contextByteLimit=16384,
                rule="Value snapshots only. Explicit [] is empty. Missing, null and references rejected. Order and duplicates retained. Use .Length or [0] through [127]. Guard indexes with ?: for short arrays. For one array input, return that type using the input or an explicit initializer such as new int[] { values[0] }. Otherwise supply named outputs."},outputs="Optional trailing outputs [{name,type,expression}], 4 total parameters including inputs. Each expression reads inputs only. For edits inspect the function ID.",type="int, bool or the input array type",
            expression="Single return expression without return or semicolon. Named inputs, decimal int, true/false, (), + - * comparisons ! && || ?:, up to 512 characters.",
            effect="Public declaration, common implementation and import only. No call, screen, entry body change or execution. Owner review required."}:null;

    internal WorkerScalarProposal McpWidgetFunction(string root,string name,JsonElement parameters,string type,string expression,long revision,JsonElement? outputs,JsonElement? adopt=null)
    {
        lock(gate){
            if(functions==null||!McpName(name)||root!=(functions.WidgetRoot??functions.Anchor)||expression.Any(char.IsControl)||
                functions.WidgetRoot==null&&(type is not ("int" or "bool")&&!ValueArrayContract.Supports(type)||parameters.ValueKind!=JsonValueKind.Array||
                    parameters.EnumerateArray().Any(p=>p.GetProperty("type").GetString() is not ("int" or "bool")&&!ValueArrayContract.Supports(p.GetProperty("type").GetString()))))
                throw new InvalidOperationException("Confirmed widget and typed expression required");
            var spec=FunctionCreation.Expressions(parameters,outputs,expression);
            if(parameters.EnumerateArray().Any(p=>ValueArrayContract.Supports(p.GetProperty("type").GetString()))&&
               (outputs is null&&!ValueArrayContract.Supports(type)||!CurrentHomeTargets().Any(ValueArrayContract.Target)))
                throw new InvalidOperationException("Named outputs or matching array return and a compatible target required");
            var declaration=JsonSerializer.SerializeToElement(new{parameters=spec.Parameters,returns=type,source=spec.Body});
            return CaptureNativeMcp("widget-function",functions.Marker(name),adopt==null?declaration:
                JsonSerializer.SerializeToElement(new{declaration,adopt}),revision);
        }
    }
}
