using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// A reviewed addition owns a new public function, its import and a button.
// An existing state is addressed by the object owning Initial, never by title.
internal sealed partial class FunctionCreation
{
    const string BindingMarker="$widget-binding-v1";
    internal sealed record Binding(string Root,Button Button,int Y,string Type,string State,string? Source,JsonElement? Initial);
    readonly List<Binding> bindings=[];
    IEnumerable<Button> Buttons(Panel p)=>p.Buttons.Concat(bindings.Select(b=>b.Button));
    Binding? Extra(string id)=>installed is {} p?bindings.SingleOrDefault(b=>Control(p,b.Button)==id):null;
    internal string ValueType(string id)=>AllPages().FirstOrDefault(page=>Root(page)==id)?.Type??instances.GetValueOrDefault(id)?.Type??Extra(id)?.Type??"int";
    static bool SafeLabel(string? text)=>text is {Length:<=32}&&!text.Any(c=>char.IsControl(c)||c is '\u2028' or '\u2029');
    static bool InitialValue(string type,JsonElement value)=>type switch{
        "int"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _),
        "bool"=>value.ValueKind is JsonValueKind.True or JsonValueKind.False,
        "string"=>value.ValueKind==JsonValueKind.String&&SafeLabel(value.GetString()),_=>false};
    internal string[] WidgetActions(string id)=>installed is {} p&&!RequiresBinding(id)?
        Buttons(p).Where(b=>!RequiresBinding(Control(p,b))&&b.Literals==null&&ValueType(Control(p,b))==ValueType(id)).Select(b=>ContractTarget(b.Function).ObjectId).ToArray():[];
    const int PanelHeight=300, FirstTop=80, ButtonHeight=54;
    const int LegacyCapacity=(PanelHeight-FirstTop)/ButtonHeight;
    // Entry, receipt, viewport and root use 21 journal rows. Each control
    // declares 17 fields. Independent state slots only consume three.
    const int ControlFields=17,InitialFields=21,StateFields=3;
    internal const int InitialCapacity=(RevisionJournal.MaxDeclarationRows-InitialFields)/ControlFields;
    int CapacityAfterStates(int count)=>(RevisionJournal.MaxDeclarationRows-InitialFields-StateFields*count)/(ControlFields+(IOSurface?2:0));
    int[] ButtonCounts(int max)=>Enumerable.Range(IOSurface?0:1,max+(IOSurface?1:0)).ToArray();
    int[] InitialCounts=>ButtonCounts(LayoutSurface?InitialCapacity:LegacyCapacity);
    int[] ScreenCounts=>ButtonCounts(LayoutSurface?CapacityAfterStates(0):2);
    static int Height(Panel page,int index)=>index<page.Buttons.Length?ButtonHeight:36;
    static int InitialTop(int count,int index)=>index==0||count<=2?index*100:
        FirstTop+(index-1)*(PanelHeight-FirstTop-ButtonHeight)/(count-1);
    bool Separate(Panel page,int[] tops)=>LayoutSurface||tops.Select((top,i)=>tops.Take(i).Select((y,j)=>top>=y+Height(page,j)||y>=top+Height(page,i)).All(x=>x)).All(x=>x);
    internal bool VisibleScreenFunction(string id,Func<RevisionTarget,bool> visible)=>
        widgetFunctions.ContainsKey(id)&&CanUseFunction(id,visible);
    internal string? WidgetRoot=>installed==null?null:Root(installed);
    internal bool HasWidgetScope(RevisionJournal journal,Func<RevisionTarget,bool> visible)=>
        installed!=null&&PanelKeys(journal)!=null&&WidgetDocuments(journal).All(row=>row.Fields.All(f=>visible(new(row.Id,f.Name))||
            f.Name=="Image"||f.Name=="Action"&&IsManagedCall(journal.Get(new(row.Id,f.Name)).Value)));
    IEnumerable<string> StateIds(Panel first)=>AllPages().Where(page=>page.HasState).Select(Root)
        .Concat(instances.Keys.Where(id=>!Archived(id)))
        .Concat(bindings.Where(x=>x.Source==null).Select(x=>Control(first,x.Button)));

    // Same confirmed owners as widget.states, without their initial values,
    // the other controls, or any private editing context.
    internal object BindingStates(RevisionJournal journal,MediaSlot slot,string? query,string? after)
    {
        if(installed==null||slot.Function is not {} fn||slot.Pin is not {} pin)throw new InvalidOperationException();
        var matches=StateIds(installed).Where(id=>StateName(id,fn.Type)!=null&&(pin.Direction!="output"||id!=fn.Result))
            .Select(id=>new{id,type=fn.Type,label=journal.Get(new(id,"State")).Value.GetString()!})
            .Where(s=>query==null||s.id==query||s.label.Contains(query,StringComparison.OrdinalIgnoreCase))
            .Where(s=>after==null||StringComparer.Ordinal.Compare(s.id,after)>0)
            .OrderBy(s=>s.id,StringComparer.Ordinal).Take(9).ToArray();
        return new{revision=journal.Revision,parameter=fn.Parameter,pin.Direction,fn.Type,states=matches.Take(8).ToArray(),
            after=matches.Length>8?matches[7].id:null,validate="workspace_stage_media preview=true checks the complete call before submission"};
    }
    internal object? BindingSpec(RevisionJournal journal,Func<RevisionTarget,bool> visible,bool write,bool owner=false,Func<RevisionTarget,bool>? siteVisible=null,Func<RevisionTarget,bool>? writable=null)
    {
        if(installed is not {} p||!HasWidgetScope(journal,visible)||
           AllPages().Any(page=>PageButtons(page).Any(b=>!VisibleArguments(journal.Get(new(Control(page,b),"Action")).Value,visible))))return null;
        var buttons=PageButtons(p).ToArray();
        JsonElement Get(string id,string key)=>journal.Get(new(id,key)).Value;
        RevisionTarget Input(string id)=>InputSource(id,t=>journal.Get(t).Value);
        if(IOSurface&&AllPages().Any(page=>PageButtons(page).Any(b=>!visible(Input(Control(page,b))))))return null;
        var states=StateIds(p);
        var labels=Displays(Get(Root(p),DisplayField))!;
        var viewport=Root(p)+"__Viewport";
        var tops=buttons.Select(b=>Get(Control(p,b),"Y").GetInt32()).ToArray();
        return new{viewport=LayoutSurface?new{id=viewport,width=Get(viewport,"Width"),height=Get(viewport,"Height")}:null,
            membership=write?MembershipSpec(journal):null,root=Root(p),entry=Anchor,screen=Get(Root(p),"DocumentTitle"),states=states.Select(id=>new{
            id,independent=instances.ContainsKey(id),type=ValueType(id),name=Get(id,"State"),initial=Get(id,"Initial"),version=journal.Get(new(id,"Initial")).Version}).ToArray(),
            navigation="Action {$ref:confirmed destination screen ID,navigate:true} only. No call or write. Different screen required.",
            displayRule=LayoutSurface?"StatusLabels: up to six non-interactive text overlays at viewport x,y (0..8191), width 1..8192. Use exactly one {value}. Geometry on screens and controls uses workspace_stage, integer Width/Height 1..8192, X/Y offsets, AnchorX/Y and PivotX/Y percentages and sibling Order. Viewport pixel budget 8847360.":"workspace_stage with revision, field StatusLabels, version=displayVersion, value=JSON string of up to six rows [{id,state,type,x,y,width,format}]. id [A-Z][a-z0-9]{0,31}, exact existing state id and type, x>=0, width>=64, x+width<=480, y=5..276, height 24. No overlap with buttons or labels. Exactly one {value} in <=32 chars. Replaces auto heading when present.",
            screens=AllPages().Select(page=>new{id=Root(page),displayVersion=journal.Get(new(Root(page),DisplayField)).Version,
                labels=Displays(Get(Root(page),DisplayField)),title=Get(Root(page),"DocumentTitle"),addButton=write?ButtonOptions(page,journal):null}).ToArray(),
            addScreen=write&&CanAddScreen?new{stateTypes=StateTypes,ownerPrefix=ScreenPrefix,tool="workspace_stage_screen",root=Root(p),keys=Keys,buttonCounts=ScreenCounts,
                functions=WidgetActions(Root(p)).Where(id=>VisibleScreenFunction(id,visible)),
                rule="Use a listed button count with distinct keys. For a typed initial use type and address this screen as ownerPrefix + id. Use either function (listed unary int) or binding (all other state, function and destination IDs must be confirmed). After approval use screens[].addButton for more."}:null,
            inputActions=InputContract(write),
            controls=AllPages().SelectMany(page=>PageButtons(page).Select((btn,i)=>{
                string id=Control(page,btn);
                string? original=RequiresBinding(id)||Navigation(Get(id,"Action"))!=null?null:i<page.Buttons.Length?Root(page):bindings[i-page.Buttons.Length].Source??id;
                var binding=Get(id,"Action");
                bool mapped=binding.TryGetProperty("arguments",out var inputs);
                return new{id,screen=Root(page),
                    inputAction=IOSurface?Get(id,"InputAction").GetString():null,soundCue=IOSurface?Get(id,"SoundCue").GetString():null,
                    inputActionVersion=IOSurface?journal.Get(new(id,"InputAction")).Version:0,soundCueVersion=IOSurface?journal.Get(new(id,"SoundCue")).Version:0,
                    Key=journal.Get(Input(id)).Value,directKey=IOSurface?Get(id,"KeyCode"):(JsonElement?)null,inputVersion=journal.Get(new(id,"KeyCode")).Version,label=Get(id,"Text"),x=Get(id,"X"),y=Get(id,"Y").GetInt32(),width=Get(id,"Width"),height=Get(id,"Height"),order=Get(id,"Order"),
                    state=!mapped?original:inputs.GetArrayLength()==1?StringAt(inputs[0],"source"):null,
                    result=mapped?StringAt(binding,"result"):original,defaultState=original,
                    action=Navigation(binding)==null?StringAt(binding,"$ref"):null,navigate=Navigation(binding),managed=IsManagedCall(binding),binding=!owner&&IsManagedCall(binding)?(JsonElement?)null:binding,version=journal.Get(new(id,"Action")).Version,compatible=WidgetActions(id)};
            })).ToArray(),
            functions=CallOptions(visible,siteVisible??visible),
            receiverScopes=DispatchOptions(visible),
            receiverScopeRule="Optional receiverScope on a pack cell or an attached frame module requirement. The frame binding pins the contract, not the current override. Copy the exact record for the function. Resolves the selected object and inherited provide at build. All uses of this function in one implementation must agree.",
            outputFunctions=packCalls.Values.Where(f=>(owner||write||!binaryCalls.Contains(f.Id))&&visible(EntryBody)&&(referenceCalls.ContainsKey(f.Id)?
                    owner&&UsedPackCalls(journal).Contains(f):f.Frame!=null&&(!virtualTables.ContainsKey(f.Id)||VirtualTable(f.Id,siteVisible??visible)!=null)||f.Frame==null&&f.Signature.Args.Any(a=>a.IsOut)))
                .OrderBy(f=>f.Id,StringComparer.Ordinal).Select(f=>(object)new{id=f.Id,signature=f.Signature.Format(),
                    origin="pack",f.EditorName,f.FrameSafe,pack=PackPaths.Namespace(f.Id),packVersion=f.Version,implementation=f.Implementation,targets=f.Targets,
                    frame=f.Frame,dispatch=VirtualTable(f.Id,siteVisible??visible),managed=referenceCalls.ContainsKey(f.Id),inputs=f.Signature.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type}),
                    outputs=f.Signature.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}),result=f.Signature.Return})
                .Concat(widgetFunctions.Where(p=>(frameFunctions.ContainsKey(p.Key)||p.Value.Signature.Args.Any(a=>a.IsOut))&&CanUseFunction(p.Key,visible))
                    .OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>(object)new{id=p.Key,origin="project",frame=frameFunctions.GetValueOrDefault(p.Key)?.Frame,
                        signature=p.Value.Signature.Format(),result=p.Value.Signature.Return,
                        inputs=p.Value.Signature.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type}),
                        outputs=p.Value.Signature.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}),
                        dependencies=Dependencies(p.Key,visible),calls=composed.TryGetValue(p.Key,out var steps)?(JsonElement?)steps:null})).ToArray(),
            outputRule="For Widget Action. For outputFunctions bind arguments to inputs in order, result to the return state, outputs:[{name,state}] to every named out in order. Exact types and distinct destination IDs. Published together after a successful call, before nextWhen.",
            liveSources=LiveSources(visible).ToArray(),targetRule="For synchronous Action object inputs use {name,supplier} from the parameter witness liveSources.accepts. No literal IDs. In linear synchronous cells: Call an approved liveSource with {}. Use its result as arguments.__call_target__:{node:cell} on a reader with matching targetSources. Or declare a parameter {name,type:source.result,supplier:source.id} and pass {input:name}. The supplier specifies required initialized fields only. Pass a compatible live source listed in accepts. No literal, loose ID, arbitrary path or unbound reference.",
            readers=Readers(visible,writable:write?writable:null),readerRule="Use id, signature and exact arguments in synchronous linear calls. Read-only projections use {}. For receiver.method the selected input comes from the receiver (shared for this run when route is present, otherwise fresh), write=$none is read only, other writes read back the selected output on that instance. For a read-only run method copy one exact readers[].stores[] as outputStore on that call to store its pin on the same receiver. Omit to detach. Other occurrences and the original method stay unchanged. Reuse {node:cell} or {node:cell.output}. No automatic Action grant or stored field snapshot.",
            compositions=Connections(journal,visible),
            editComposition=write?"workspace_stage_function with site=root, name=local name, function=full composition ID, signature=unchanged public signature, type=result, revision and calls as in compose. Inspect cells and uses first.":null,
            compose=write?new{tool="workspace_stage_function",site=Root(p),
                linear=new{minCalls=2,maxCalls=MaxCalls,maxDepth=MaxLayoutDepth,maxNodes=MaxNodes,maxLocals=MaxLocals,maxInputs=4,revision=journal.Revision,
                    localEdit="Use workspace_stage_function with current revision, site, name, type, function, signature and localEdit instead of calls. From compositions[].localContracts choose {id,signature,uses:[{owner,cell}]} (owner $root or enclosing local GUID). Add inputs and outputs, each ordered [{from:oldName,name:newName,type:oldType}] mapping every existing port exactly once, [] for no outputs. For a strict subset only, explicitly supply split:{id:fresh lower GUID N,name:unique} to keep all other calls on the original. Keeps return, execution, mode and types. Review required.",
                    localFunctions="Optional calls[0].localFunctions (1..32). Each {id:lowercase GUID N,name:unique 1..60,feature:exact public id,signature,packVersion if pack,arguments} defines a synchronous private function with identical signature. Transform its own formal inputs (1..8 scalar) via input, constant or binary only. No implicit captures, recursion, frame or single-call repeat. Set localFunctionId on matching calls (including guards and group bodies); keep their exact public id, signature, packVersion and actual arguments. Bind each argument once in order (one local and store per actual); returns and named outputs pass through. Every definition needs a reachable caller. Instead of arguments use calls: a scoped synchronous sequence with implicit formal parameters, optional first-row locals and layout, no exports or nested declarations. Other localFunctionId calls use the same document table. Cycles are rejected. End with a direct unconditional call to feature using the exact ABI to forward return and all named outputs. Alternatively declare an independent synchronous {id,name,parameters:[{name,type}],type,calls,exports?:[{name,type,node}]}. Use 1..4 scalar inputs (int/bool/string), inputs + named outputs <=4. Return the last guaranteed value of type, export only visible matching sources. No required final function. Invoke as {id:$local:<guidN>,localFunctionId:<guidN>,signature:(int x, out bool flag) -> int,cell,arguments} with exact ordered signature, no packVersion. A sync bool return without named outputs can guard a branch. Use a visible int return as count:{node:cell}, and visible returns in typed binary operands. For async set frameMode on both definition and occurrence to the same cooperative or completion mode as the owner and all body calls. Use approved frame pack calls with exact frameContract. Sequential await only, no completion edges to/from or inside local calls, no single-call repeat. Budget counts every expansion and output store.",
                    locals="Optional calls[0].locals: 1..remaining maxLocals including port stores. Each {id:var_[A-Za-z0-9_]{1,124},name:nonblank <=256,type:int|bool|string,initial:{constant:typedValue}} is per invocation. Bind {local:id} anywhere an operand is supported. Write via a sequence item {set:unique write_[a-z0-9_]{1,24},local:declaredId,value:typedOperand}. To store an output put its write immediately after the producer in the same sequence, including at the end. Remove only that write to detach. Keep the explicit layout for calls executed for effects. Trailing writes preserve the last guaranteed return, branch and named outputs. Never split a completion edge. Reads see the latest executed assignment, otherwise initial. Never write generated ports. Within a repeated block assign on all paths before reading each trip and use carry/output ports to escape. No implicit conversions or aliasing.",
                    binaryOperand="Compound input/output values, both yes/no merge sources and ordinary call arguments (also in a group, loop body or branch), except timing pins and single-call repeat: {binary:{operator:'+',operands:[{node:'step_first'},{constant:2}]}}. Depth <=12. Both operands use the exact pin type and existing scope. int checked + - * / % (truncate toward zero), bool AND OR XOR (both evaluated), string +. Not for count, interval or export.",
                    personalFrameAction="Composed async Action requires Linux host, linux target, named outputs, owner permission and approval for each invocation.",
                    serverCalls=seatPolicy&&visible(EntryBody),ownerCalls=duplexPolicy&&visible(EntryBody),
                    executionTarget="Default local (omit). When serverCalls: calls[0].executionTarget=server with async=true uses the authenticated owning seat of an independent RoomControls Play. When ownerCalls: client executes on the authenticated owning Play even on a direct owner call, remote on the opposite side. Host delivery requires exactly one nominated seat in this open room. No ownerless fallback or multicast. Straight frameSafe pack calculations only, int inputs and result, up to four total input/out pins. No object, private Action, loop, local or scoped provider. Rebind callers before switching.",
                    frameChain="Set calls[0].async=true for cooperative execution with frameSafe calculations and approved pack or project outputFunctions. Pin each async cell with frameContract=frame.contract. Without the setting keep uniform mode. Remove waits and async calls before removing the setting. Rewire mode only on an unbound function. A group loop may set intervalMilliseconds:{constant:nonnegativeInt} or {input:publicIntName}. Names of public interval pins are fixed on creation. Add onCompletionOf:precedingCellId to the immediate next call in the same list for a completion branch. Nested adjacent completion calls (up to 8) finish inside out before continuation. Fault or cancellation propagates without publishing results. Group carries and named exports apply. Bind the resulting project frame.contract on an Action. Only cooperative supports cancelAfterMilliseconds.",
                    repeatGroup="Use group with children and inputs. Add loop:{count:{input:name}|{constant:N}|{node:prior},carry:inputName} or loop:{items:{input:arrayName}|{constant:[...]},itemType:int|bool|string,carry:inputName}. Seed the named group input once. Inside, use {node:'in_GROUP.inputName'} for previous return and {node:'loop_GROUP.item'} for the current element or zero-based index, replacing GROUP by the full group id. Connect both. Last return must match seed type. Empty gives seed. Nested groups, branches and repeats allowed. A nested graph has 65280 total loop trips per function invocation over the paths taken. Exceeding it fails before entering that loop, without rollback of prior calls. Optional group outputs:[{name,type,value,carry:inputName}] with distinct matching group inputs. Every iteration reads all prior values before publishing the tuple. Outside read {node:GROUP} and {node:'GROUP.name'}. Empty returns each seed.",
                    countRepeat="In layout use {repeat:cell,count:N} before a continuation in the same sequence. Nonnegative constant int only. One synchronous call without out parameters. Arguments may also bind {index:cell} to an int on that call only (0..N-1). No result escapes. Zero skips the body. Each iteration costs one execution node. For runtime loops use {repeat:cell,count:{input:name}|{node:prior}|{constant:N}} with {index:cell} or {repeat:cell,itemType:int|bool|string,items:{constant:[...]}|{input:arrayName}} with {item:cell}. Connect at least one matching item on the synchronous call, no interval. Widget array inputs bind ordered literals or a matching state snapshot. One snapshot, 0..255 counts, 0..128 ordered elements including duplicates. Optional carry:argumentName uses that pin as seed, then the prior return. Only carry exposes the result as {node:cell}; empty gives seed. No ref/out or async body.",
                    layout="Optional calls[0].layout is a sequence of cell IDs, {group:'group_x',children:sequence} or {guard:boolCellId,yes:sequence,no:sequence}. List each call once in depth-first order (guard, yes, no). Unique group_[a-z0-9_]{1,20}. Nonempty sequences only. Budget counts every call, terminal, export and store node. Each block needs a local plus one per pin. Branch stores occur in both arms. Read earlier visible outputs via node. Final scalar escapes a group (node=group ID) or matching arms (node=merge_ + guard ID). Never reference guard or private children outside scope. First call still declares parameters and any exports.",
                    ports="Use outputs:[{name,type,yes:source,no:source}] on a branch, outputs:[{name,type,value:source}] or inputs:[{name,type,value:source}] on a group. Source is {input:name}, {constant:value} or {node:key}. Pin names [a-z][A-Za-z0-9_]{0,31}. Use group_id.name, merge_guardId.name and inside only in_group_id.name. Both arms must supply every output. Explicit group inputs must be used. Earlier visible values remain available. Scalar outputFunctions with named out pins are valid non-guard calls, except managed resources. Pass only inputs. Reuse their out values as step_id.name. Public exports use the same keys.",
                    exports="Optional calls[0].exports:[{name,type,node}] at creation. Use distinct public names, exact scalar types and visible top-level cell or named pin keys. Inputs plus outputs <=4. Keep names, order and types fixed on edit. Bind the new function via outputFunctions.",
                    rule="For a straight line put parameters:[{name,type}] (1-4 distinct named public inputs) on calls[0] only. Each call has a unique cell matching step_[a-z0-9_]{1,24}, exact id, signature, packVersion for packs, and arguments mapping every pin to {input:name}, {constant:value} or {node:earlierCell} of the same type. int32, bool, single-line string up to 32 UTF-16 units. A flat int[], bool[] or string[] pin takes an exact input or earlier result, not a scalar literal. A same-type array return requires one array input, no out/ref, synchronous calls. Use every intermediate result. Last return feeds result. On edit keep public ABI and retained cell types."},
                cellOrder=new{pair=CompositionCells(2),join=CompositionCells(3),branch=CompositionCells(4),withBefore=CompositionCells(5)},
                repeat="For fixed layouts use cell on EVERY call matching cellOrder to repeat a function ID. id and signature identify the public function, cell identifies the invocation in this body. Reuse node values by cell, not function. Each executed cell invokes once. Unlabelled calls must have distinct IDs.",
                hierarchy="Confirmed project compositions are callable by exact id and signature. See functions[].dependencies for transitive IDs and compositions[].callers for direct calling cells. A replacement cannot call itself or a function depending on it. Each explicit call cell runs at its own execution position.",
                branch=new{pinOrder=new[]{"before","guard","first","second","join"},
                    pins="Optional before call. To bind per arm set arguments on BOTH first and second (and on before if present). Map every named argument to exactly one of {input:'a0'}, {constant:typed value} or {node:'before'} of the matching type. before takes inputs or constants only and must be used. No arm-to-arm links. Constants are int32, bool, single-line string up to 32 UTF-16 units. See branch.bindable for current per-pin choices. Without before, omitting both maps preserves positional inputs.",
                    order=new[]{"guard","first","second","join"},rule="Use four calls with exact id, signature and packVersion for packs. guard returns bool. first has port 'true', second has port 'false'. Both arms have matching ordered input types and identical result type. Shared arm inputs a0,... then guard inputs g0,... (1-4 total). Only one arm runs, writing its result to local selected. Bind each named join pin (1-4) in arguments to {local:'selected'} or {input:'a0'} etc of exact type. Use selected at least once. type is join return."},
                join=new{order=new[]{"first","second","join"},rule="Alternatively supply three calls. First and second each take their own public arguments a0,... b0,... (1-4 total). The third takes 2-4 inputs. Map every named pin in its arguments to {node:'first'} or {node:'second'} of the exact type. Use both, reuse allowed. Type is the join return. Include exact id, signature and packVersion for packs."},
                rule="calls: two calls from functions. Include exact id and signature, packVersion for packs. Second also specifies input receiving the first scalar return. type = second return. Remaining inputs in declaration order a0,... then b0,... (1-4 total). No expression."}:null,
            asyncFrame="Only outputFunctions with frame. Bind frameContract exactly to frame.contract. frame.intervalInputs names existing int inputs in ms between completed loop trips. Nonnegative only. Cancellation interrupts cooperative delays before publication. Serial owner join on a permitted frame before next input is applied. Only mode cooperative accepts optional cancelOnRepeat:true (press the same live button again to request cancellation, no duplicate invocation) and cancelAfterMilliseconds (positive int, elapsed after invocation, request only). Never use frame calls in a sync chain or personal Action.",
            waitMilliseconds="Optional event wait before reading call inputs. Positive Int32 milliseconds. Input receipt is not completion. Frame FIFO (16), invalidated individually on leaving the screen or disabling the control, no replay on exit. Does not interrupt a running pack call.",
            conditions=new{onFault="Optional other screen ID for a faulted frame call. No results published.",onCanceled="Optional other screen ID after confirmed cancellation only. Discarded results do not transition.",enabledWhen="bool state ID before call",nextWhen="bool state ID after assignment, or $result for a bool return. Requires next.",nextElse="Only with nextWhen=$result. Set next (true) and nextElse (false) to distinct other screen IDs. Omit nextElse to stay on false.",omitted="always"},
            createState=write?NewStateSpec():null,
            add=write&&bindings.Count<2&&buttons.Length<4?new{tool="workspace_stage_binding",keys=FreeKeys(p,journal),
                freeY=SuggestedRows(p,journal,tops,labels),types=new[]{"int","bool","string"},
                rule="Fresh state: state and typed initial. Existing: source=state owner ID only. Each button creates a public unary function of the same type. For string use literal (max 32), otherwise expression. Names [A-Z][a-z0-9]{0,31}."}:null};
    }
    IEnumerable<RevisionChange> BindingRows(Panel p,Binding b,int index)
    {
        var id=Control(p,b.Button);
        RevisionChange Item(string field,object value)=>new(new(id,field),0,JsonSerializer.SerializeToElement(value));
        yield return Item(BindingMarker,b);
        foreach(var row in WidgetRows(p with{Buttons=[b.Button]}).Where(x=>x.Target.ObjectId==id))
            yield return row.Target.FieldId switch{
                "Id"=>Item("Id",LayoutSurface?index+p.Buttons.Length:index+2),"Order"=>Item("Order",index+1),"Y"=>Item("Y",b.Y),"Height"=>Item("Height",Height(p,index)),_=>row};
        if(b.Source==null){
            yield return Item("State",b.State);
            yield return Item("Initial",b.Initial!.Value);
        }
        else yield return Item("StateOwner",b.Source);
    }
    internal RevisionChange[]? BindingPlan(Binding binding,Func<RevisionTarget,bool> contains,Func<RevisionTarget,RevisionValue> get)
    {
        if(installed is not {} p||binding.Root!=Root(p)||get(EntryBody).Value.GetString()!=WidgetEntry(p)||
            binding.Button is not {} b||b.Literals!=null||bindings.Count>=2||!ValidTop(binding.Y)||
            !SafeLabel(b.Label)||string.IsNullOrWhiteSpace(b.Label)||!Keys.Contains(b.Key)||
            b.Input is null or "calls"||!Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(b.Input)||
            !CanName(b.Function)||b.Expression==null)return null;
        var buttons=PageButtons(p).ToArray();
        if(!LayoutSurface&&!Fits(Displays(get(new(Root(p),DisplayField)).Value)!,binding.Y,36)||!AddKeys(get,p,b)||!Separate(p,[..buttons.Select(a=>get(new(Control(p,a),"Y")).Value.GetInt32()),binding.Y]))return null;
        var used=new HashSet<string>(buttons.SelectMany(x=>new[]{x.Id,x.Function}).Concat([p.Screen,p.State,"Viewport"])
            .Concat(bindings.Where(x=>x.Source==null).Select(x=>x.State)),StringComparer.Ordinal);
        bool New(string id)=>id is {Length:>=1 and <=32}&&char.IsAsciiLetterUpper(id[0])&&id.Skip(1).All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c))&&used.Add(id);
        if(!New(b.Id)||!New(b.Function))return null;
        if(binding.Source is {} source){
            if(binding.State!=""||binding.Initial!=null||StateName(source,binding.Type)==null||ValueType(source)!=binding.Type)return null;
        }else if(!New(binding.State)||binding.Initial is not {} seed||!InitialValue(binding.Type,seed))return null;
        bool literal=binding.Type=="string";
        if(literal?!SafeLabel(b.Expression):b.Expression.Length is <1 or >512||b.Expression.Any(char.IsControl))return null;
        var value=JsonSerializer.SerializeToElement(new{parameters=new[]{new{name=b.Input,type=binding.Type}},returns=binding.Type,
            source="return "+(literal?JsonSerializer.Serialize(b.Expression):b.Expression)+";"});
        if(Plan(Marker(b.Function),value,contains) is not {Length:4} plan||Read(Qualified(b.Function),value) is not {} def||
            !literal&&!McpFunctionExpression.Accepts(def.Signature,def.Text))return null;
        var rows=BindingRows(p,binding,bindings.Count+2).ToArray();
        if(rows.Any(x=>!WidgetSlot(x.Target)||contains(x.Target)||names.Contains(x.Target.ObjectId)||names.Contains(x.Target.ObjectId[(projectNamespace.Length+2)..])))return null;
        return [..plan,..rows];
    }
    static bool IsBinding(RevisionCommit c)=>c.Changes.Length>4&&c.Changes[4].Target.FieldId==BindingMarker;
    bool ValidBinding(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(c.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})return false;
        try{
            return c.Changes[4].Value.Deserialize<Binding>() is {} b&&BindingPlan(b,state.ContainsKey,t=>state[t]) is {} plan&&
                plan.Length==c.Changes.Length&&plan.Zip(c.Changes).All(pair=>pair.First.Target==pair.Second.Target&&
                    pair.Second.BaseVersion==0&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }catch(JsonException){return false;}
    }
    void InstallBinding(Binding b)
    {
        var id=Control(installed!,b.Button);
        WidgetSchemas.Add(id,WidgetLayouts.Button);
        GameWidgets!.CaptionedButtons.Add(id);
        bindings.Add(b);
        approvedPanel=(WidgetEntry(installed!),Buttons(installed!).Select(a=>a.Key).ToArray());
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpBinding(FunctionCreation.Binding binding,long revision)
    {
        lock(gate){
            if(functions==null||!McpName(binding.Button.Function))throw new InvalidOperationException("Exact widget required");
            return CaptureNativeMcp("widget-binding",functions.Marker(binding.Button.Function),JsonSerializer.SerializeToElement(binding),revision);
        }
    }
}
