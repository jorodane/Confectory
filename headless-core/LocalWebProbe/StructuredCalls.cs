using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal sealed partial class FunctionCreation
{
    // An ordered partition of the existing call occurrences. No extra execution
    // language: lower to the same native branch edges, local stores and calls.
    // MultiOutputProfile includes terminal/export nodes. The JSON envelope
    // nests each layout level twice, with additional review and journal wrappers.
    internal const int MaxNodes=256, MaxLocals=64, MaxCalls=MaxNodes-1, MaxLayoutDepth=16;
    internal sealed class CallLayout
    {
        readonly Dictionary<string,string> locals=new(StringComparer.Ordinal);
        readonly List<(string Id,string Target,JsonObject Source)> stores=[];
        readonly List<(string From,string Port,string To)> edges=[];
        readonly HashSet<string> guards=new(StringComparer.Ordinal);
        // Literal count, one synchronous call per iteration. Keep the
        // source occurrence in the recipe even when it expands to zero calls.
        readonly Dictionary<string,int> repeats=new(StringComparer.Ordinal);
        readonly Dictionary<string,JsonObject> iterations=new(StringComparer.Ordinal);
        readonly Dictionary<string,JsonObject> repeatBlocks=new(StringComparer.Ordinal);
        internal string[] IntervalInputs=>repeatBlocks.Values
            .Select(block=>block["intervalMilliseconds"]?["input"]?.ToString()).OfType<string>()
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        readonly Dictionary<string,string> blockItems=new(StringComparer.Ordinal);
        static string Iteration(string cell,int i)=>i==0?cell:"iter_"+i.ToString(System.Globalization.CultureInfo.InvariantCulture)+"_"+cell;
        string entry="",result="",returnType="";
        readonly Dictionary<string,JsonObject> declared=new(StringComparer.Ordinal);
        internal bool HasAssignments {get;private set;}
        internal JsonElement? Declarations {get;private set;}
        internal JsonElement? Document {get;private set;}
        static JsonObject ReadValue(string key)=>new(){["node"]=key};
        static string Alias(string id,string name)=>id+"."+name;
        // Synchronous local functions share the owner's import table, never its
        // variable scope. Bind actuals once in declared order before entering the
        // body, even if a formal is read twice or unused in its expression.
        internal JsonElement? LocalFunctions {get;private set;}
        internal readonly Dictionary<string,JsonElement> LocalCalls=new(StringComparer.Ordinal);
        readonly Dictionary<string,JsonObject> bodies=new(StringComparer.Ordinal);
        // A definition lives in the enclosing recipe. Every invocation checks the
        // same lexical table, but owns a separate execution scope and variable set.
        internal sealed class Library(Func<JsonElement,string[],Callee?> lookup)
        {
            internal readonly Dictionary<string,JsonElement> Definitions=new(StringComparer.Ordinal);
            internal readonly HashSet<string> Active=new(StringComparer.Ordinal), Used=new(StringComparer.Ordinal);
            internal int Calls,Stores,Slots;
            internal Callee? Resolve(JsonElement row,List<string> keys)=>lookup(row,keys.ToArray());
        }
        sealed record Body(List<(string Cell,Callee Function)> Sites,Dictionary<string,JsonElement> Pins,
            CallLayout Plan,Dictionary<string,string> Formals,JsonElement? Exports);
        readonly HashSet<string> loopStores=new(StringComparer.Ordinal);
        readonly Dictionary<string,Body> nested=new(StringComparer.Ordinal);
        internal IEnumerable<Callee> Imports=>nested.Values.SelectMany(b=>b.Sites.Select(s=>s.Function).Concat(b.Plan.Imports));
        readonly Dictionary<string,string> returned=new(StringComparer.Ordinal);
        bool ReadBody(string key,JsonElement calls,Callee anchor,Library lib,bool independent,JsonElement? exports)
        {
            if(calls.ValueKind!=JsonValueKind.Array||calls.GetArrayLength() is <1 or >MaxCalls||
                (lib.Calls+=calls.GetArrayLength()-1)>MaxCalls)return false;
            var inner=new List<(string Cell,Callee Function)>();
            var pins=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            if(calls[0].ValueKind!=JsonValueKind.Object)return false;
            bool structured=calls[0].TryGetProperty("layout",out var layout);
            bool declared=calls[0].TryGetProperty("locals",out var variables);
            foreach(var row in calls.EnumerateArray()){
                if(row.ValueKind!=JsonValueKind.Object)return false;
                List<string> keys=["arguments"];
                if(inner.Count==0){
                    if(structured)keys.Add("layout");
                    if(declared)keys.Add("locals");
                }
                if(row.TryGetProperty("localFunctionId",out _))keys.Add("localFunctionId");
                // Inline only a sequential await under the caller's existing
                // frame lifetime. No detached task or implicit completion edge.
                if(lib.Resolve(row,keys) is not {} fn||!fn.AcceptsMode(anchor.Mode,independent)||fn.OnCompletionOf!=null||
                   fn.Live||fn.Targeted||fn.Signature.Args.Any(a=>InformationReferences.IsType(a.Type))||
                   !ValidSite(row,fn,out var cell,out var args)||!pins.TryAdd(cell,args.Clone()))return false;
                inner.Add((cell,fn));
            }
            // Keep the final call as the actual call site, including all named
            // outputs. An arbitrary last arm is not a guaranteed output provider.
            var last=inner[^1];
            if(!independent){
                if(last.Function.Id!=anchor.Id||calls[inner.Count-1].TryGetProperty("localFunctionId",out _))return false;
                if(structured){
                    if(layout.ValueKind!=JsonValueKind.Array)return false;
                    var producer=layout.EnumerateArray().LastOrDefault(t=>t.ValueKind!=JsonValueKind.Object||!t.TryGetProperty("set",out _));
                    if(producer.ValueKind!=JsonValueKind.String||producer.GetString()!=last.Cell)return false;
                }
            }
            var parameters=anchor.Signature.Args.Where(p=>!p.IsOut).ToList();
            var signature=new FunctionSignature(parameters,anchor.Signature.Return);
            var body=Read(calls,layout,inner,pins,signature,exports,declared?variables:null,lib,frame:anchor.Mode!=null);
            if(body==null||!independent&&body.result!=last.Cell)return false;
            // An anchored call normally doubles as its caller's continuation.
            // With trailing writes its control (possibly a branch) must wait for
            // those writes. Project the same ABI through the usual scoped exit.
            if(!independent&&structured&&layout.EnumerateArray().Last().ValueKind==JsonValueKind.Object){
                exports=JsonSerializer.SerializeToElement(anchor.Signature.Args.Where(p=>p.IsOut)
                    .Select(p=>new{name=p.Name,type=p.Type,node=Alias(last.Cell,p.Name)}));
                independent=true;
            }
            if(independent){
                // One store for each output, including the ordinary return. The
                // terminal set retains the occurrence id and continuation.
                foreach(var pin in (exports?.EnumerateArray().ToArray()??[])){
                    var name=StringAt(pin,"name")!;
                    returned.Add(Alias(key,name),PrivateKey(key,"pin_"+name));
                }
                returned.Add(key,PrivateKey(key,"return"));
                int extra=1+(exports?.GetArrayLength()??0);
                if((lib.Stores+=extra)>MaxNodes||(lib.Slots+=extra)>MaxLocals)return false;
            }
            nested.Add(key,new(inner,pins,body,new(StringComparer.Ordinal),exports));
            return true;
        }
        bool ResolveLocals(JsonElement steps,List<(string Cell,Callee Function)> sites,Library lib,bool root)
        {
            if(root){
                lib.Calls=sites.Count;
                if(!steps[0].TryGetProperty("localFunctions",out var defs))
                    return !steps.EnumerateArray().Any(s=>s.TryGetProperty("localFunctionId",out _));
                if(defs.ValueKind!=JsonValueKind.Array||defs.GetArrayLength() is <1 or >32)return false;
                var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach(var def in defs.EnumerateArray()){
                    if(def.ValueKind!=JsonValueKind.Object||StringAt(def,"id") is not {} id||
                       !Guid.TryParseExact(id,"N",out var guid)||guid.ToString("N")!=id||
                       !lib.Definitions.TryAdd(id,def.Clone())||StringAt(def,"name") is not {Length:>0 and <=60} name||
                       name!=name.Trim()||name.Any(char.IsControl)||!labels.Add(name))return false;
                }
                LocalFunctions=defs.Clone();
            }
            for(int i=0;i<sites.Count;i++){
                var row=steps[i];
                if(!row.TryGetProperty("localFunctionId",out _))continue;
                var (key,fn)=sites[i];
                if(fn.Frame!=null||StringAt(row,"localFunctionId") is not {} id||
                   !lib.Definitions.TryGetValue(id,out var def)||!lib.Active.Add(id))return false;
                bool sequence=def.TryGetProperty("calls",out var calls);
                string[] fields=["id","name","feature","signature",sequence?"calls":"arguments"];
                bool independent=def.TryGetProperty("parameters",out _);
                JsonElement? exports=null;
                if(independent){
                    fields=["id","name","parameters","type","calls"];
                    if(fn.LocalMode!=null)fields=[..fields,"frameMode"];
                    if(def.TryGetProperty("exports",out var pins)){
                        fields=[..fields,"exports"];exports=pins;
                    }
                    if(fn.Id!="$local:"+id||!Shape(def,fields))return false;
                }else{
                    if(row.TryGetProperty("packVersion",out _))fields=[..fields,"packVersion"];
                    if(!Shape(def,fields)||StringAt(def,"feature")!=fn.Id||StringAt(def,"signature")!=fn.Signature.Format()||
                       StringAt(def,"packVersion")!=StringAt(row,"packVersion"))return false;
                }
                var args=fn.Signature.Args.Where(p=>!p.IsOut).ToArray();
                if(args.Length is <1 or >8)return false;
                if(sequence){
                    if(!ReadBody(key,calls,fn,lib,independent,exports))return false;
                }else{
                    var body=def.GetProperty("arguments");
                    if(!Shape(body,args.Select(a=>a.Name).ToArray()))return false;
                    foreach(var arg in args)
                        if(!EvaluateShape(body.GetProperty(arg.Name),arg.Type,v=>
                            Shape(v,"constant")?InitialValue(arg.Type,v.GetProperty("constant")):
                            Shape(v,"input")&&args.Any(a=>a.Name==StringAt(v,"input")&&a.Type==arg.Type),0,out _))return false;
                }
                lib.Active.Remove(id);
                lib.Used.Add(id);
                LocalCalls.Add(key,def);
            }
            return !root||lib.Used.Count==lib.Definitions.Count;
        }
        string Prepare(string key,Callee fn,JsonElement actuals,HashSet<string> used)
        {
            if(!LocalCalls.TryGetValue(key,out var def))return key;
            HasAssignments=true;
            var next=key;
            var args=fn.Signature.Args.Where(a=>!a.IsOut).ToArray();
            var slots=new Dictionary<string,string>(StringComparer.Ordinal);
            for(int i=args.Length-1;i>=0;i--){
                var pin=args[i];
                string slot="arg_"+key+"_"+i,writer="bind_"+key+"_"+i;
                slots.Add(pin.Name,slot);
                locals.Add(slot,pin.Type);
                used.Add(slot);
                stores.Add((writer,slot,JsonNode.Parse(actuals.GetProperty(pin.Name).GetRawText())!.AsObject()));
                edges.Add((writer,"next",next));
                next=writer;
            }
            if(nested.TryGetValue(key,out var child)){
                foreach(var slot in slots)child.Formals.Add(slot.Key,slot.Value);
                bodies.Add(key,new JsonObject());
                return next;
            }
            void Rebind(JsonObject operand){
                if(operand["input"] is {} source){
                    operand["local"]=slots[source.ToString()];
                    operand.Remove("input");
                }else if(operand["binary"]?["operands"] is JsonArray children)
                    foreach(var child in children)Rebind(child!.AsObject());
            }
            var body=JsonNode.Parse(def.GetProperty("arguments").GetRawText())!.AsObject();
            foreach(var pin in body)Rebind(pin.Value!.AsObject());
            bodies.Add(key,body);
            return next;
        }
        internal static CallLayout? Read(JsonElement steps,JsonElement layout,List<(string Cell,Callee Function)> sites,
            Dictionary<string,JsonElement> pins,FunctionSignature declaration,JsonElement? exports,JsonElement? declarations,Library lib,bool rootScope=false,bool frame=false)
        {
            frame|=sites[0].Function.Mode!=null;
            var scoped=layout.ValueKind!=JsonValueKind.Undefined;
            var plan=new CallLayout{Document=scoped?layout.Clone():null};
            if(!plan.ResolveLocals(steps,sites,lib,rootScope))return null;
            // Keep author ids separate from generated in_*, group_* and merge_* stores.
            if(declarations is {} list){
                if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength() is <1 or >MaxLocals)return null;
                foreach(var row in list.EnumerateArray()){
                    if(!Shape(row,"id","type","name","initial")||
                       StringAt(row,"id") is not {} id||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\Avar_[A-Za-z0-9_]{1,124}\z")||
                       StringAt(row,"name") is not {Length:<=256} label||string.IsNullOrWhiteSpace(label)||
                       StringAt(row,"type") is not {} type||!Primitive(type)||
                       !row.TryGetProperty("initial",out var initial)||!Shape(initial,"constant")||
                       !InitialValue(type,initial.GetProperty("constant"))||!plan.locals.TryAdd(id,type))return null;
                    plan.declared.Add(id,JsonNode.Parse(row.GetRawText())!.AsObject());
                }
                plan.Declarations=list.Clone();
            }
            if(!scoped)layout=JsonSerializer.SerializeToElement(sites.Select(s=>s.Cell));
            int cursor=0,blocks=0,expanded=sites.Count;
            var used=new HashSet<string>(StringComparer.Ordinal);
            var names=new HashSet<string>(declaration.Args.Select(a=>a.Name),StringComparer.Ordinal);
            bool Source(JsonElement v,string expected,Dictionary<string,string> scope)
            {
                if(Shape(v,"constant"))return InitialValue(expected,v.GetProperty("constant"));
                if(Shape(v,"input"))return declaration.Args.Any(a=>!a.IsOut&&a.Name==StringAt(v,"input")&&a.Type==expected);
                if(!Shape(v,"node")||StringAt(v,"node") is not {} prior||scope.GetValueOrDefault(prior)!=expected)return false;
                used.Add(prior);return true;
            }
            bool Operand(JsonElement v,string type,Dictionary<string,string> scope,int depth,out int? number)=>
                EvaluateShape(v,type,p=>Shape(p,"local")
                    ? StringAt(p,"local") is {} id&&plan.declared.ContainsKey(id)&&plan.locals[id]==type
                    : Source(p,type,scope),depth,out number);
            bool Take(string? id,Dictionary<string,string> scope,bool guard,out string type)
            {
                type="";
                if(cursor>=sites.Count||sites[cursor].Cell!=id)return false;
                var fn=sites[cursor++].Function;
                // Validate every input before publishing any output.
                foreach(var p in fn.Signature.Args.Where(a=>!a.IsOut))
                    if(fn.Frame?.IntervalInputs?.Contains(p.Name)==true
                        ? !Source(pins[id!].GetProperty(p.Name),p.Type,scope)
                        : !Operand(pins[id!].GetProperty(p.Name),p.Type,scope,0,out _))return false;
                foreach(var p in fn.Signature.Args.Where(a=>a.IsOut))
                    if(guard||!scope.TryAdd(Alias(id!,p.Name),p.Type))return false;
                type=fn.Signature.Return;
                return true;
            }
            bool Block(JsonElement item,string[] required,params string[] optional)=>
                item.ValueKind==JsonValueKind.Object&&Shape(item,required.Concat(optional.Where(k=>item.TryGetProperty(k,out _))).ToArray());
            // Each exposed pin has a stable scoped address. Its source is
            // validated in the corresponding predecessor, never in the union.
            bool Ports(JsonElement item,string key,string prefix,Dictionary<string,string> target,
                Dictionary<string,string> left,Dictionary<string,string>? right,out List<(string Slot,JsonObject A,JsonObject? B)> writes)
            {
                writes=[];
                if(!item.TryGetProperty(key,out var list))return true;
                if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength() is <1 or >MaxLocals)return false;
                foreach(var p in list.EnumerateArray()){
                    bool accumulated=key=="outputs"&&item.TryGetProperty("loop",out _);
                    if(!Shape(p,accumulated?["name","type","value","carry"]:right==null?["name","type","value"]:["name","type","yes","no"])||
                       StringAt(p,"name") is not {} name||!System.Text.RegularExpressions.Regex.IsMatch(name,@"\A[a-z][A-Za-z0-9_]{0,31}\z")||
                       StringAt(p,"type") is not {} type||!Primitive(type))return false;
                    var slot=Alias(prefix,name);
                    var a=p.GetProperty(right==null?"value":"yes");
                    if(!Operand(a,type,left,0,out _)||!plan.locals.TryAdd(slot,type)||!target.TryAdd(slot,type))return false;
                    JsonObject? b=null;
                    if(right!=null){
                        var v=p.GetProperty("no");
                        if(!Operand(v,type,right,0,out _))return false;
                        b=JsonNode.Parse(v.GetRawText())!.AsObject();
                    }
                    writes.Add((slot,JsonNode.Parse(a.GetRawText())!.AsObject(),b));
                }
                return true;
            }
            // Write named values on their own incoming edge before the
            // original scalar store. The continuation sees all or none.
            string Prefix(List<(string Slot,JsonObject A,JsonObject? B)> pins,string prefix,string next,bool other=false)
            {
                for(int i=pins.Count-1;i>=0;i--){
                    var (target,a,b)=pins[i];
                    string id="pin_"+prefix+"_"+target;
                    plan.stores.Add((id,target,other?b!:a));
                    plan.edges.Add((id,"next",next));next=id;
                }
                return next;
            }
            (string Start,string Tail,string Value,string Type)? Walk(JsonElement list,Dictionary<string,string> scope,int depth,bool inLoop=false)
            {
                if(depth>MaxLayoutDepth||list.ValueKind!=JsonValueKind.Array||list.GetArrayLength() is <1 or >MaxCalls)return null;
                string start="",tail="",value="",type="";
                int remaining=list.GetArrayLength();
                foreach(var item in list.EnumerateArray()){
                    remaining--;
                    if(frame&&item.ValueKind==JsonValueKind.Object&&(item.TryGetProperty("guard",out _)||item.TryGetProperty("repeat",out _)))return null;
                    // An authored assignment is an execution node, never a call or
                    // a published value. Advance the execution tail only. An
                    // enclosing return, join or carry reads the last producer.
                    if(Block(item,["set","local","value"])){
                        if(StringAt(item,"set") is not {} writer||
                           !System.Text.RegularExpressions.Regex.IsMatch(writer,@"\Awrite_[a-z0-9_]{1,24}\z")||
                           !names.Add(writer)||StringAt(item,"local") is not {} slot||
                           !plan.declared.ContainsKey(slot)||
                           !Operand(item.GetProperty("value"),plan.locals[slot],scope,0,out _))return null;
                        plan.HasAssignments=true;
                        if(inLoop)plan.loopStores.Add(slot);
                        plan.stores.Add((writer,slot,JsonNode.Parse(item.GetProperty("value").GetRawText())!.AsObject()));
                        if(start=="")start=writer;else Link(tail,writer);
                        tail=writer;
                        continue;
                    }
                    if((Block(item,["repeat","items","itemType"],"carry")||
                        Block(item,["repeat","count"],"carry")&&item.GetProperty("count").ValueKind==JsonValueKind.Object)
                        &&StringAt(item,"repeat") is {} loop){
                        if(cursor>=sites.Count||sites[cursor].Cell!=loop)return null;
                        var call=sites[cursor++].Function;
                        bool array=item.TryGetProperty("items",out var source);
                        string element=array?StringAt(item,"itemType")??"":"int";
                        if(!Primitive(element)||call.Signature.Args.Any(a=>a.Mode!=null))return null;
                        if(!array)source=item.GetProperty("count");
                        if(array&&Shape(source,"constant")){
                            try{ValueArrayContract.Decode(element+"[]",source.GetProperty("constant"));}
                            catch(InvalidDataException){return null;}
                        }else if(array&&!Shape(source,"input")||
                            !Source(source,array?element+"[]":"int",scope))return null;
                        if(!array&&Shape(source,"constant")&&source.GetProperty("constant").GetInt32() is <0 or >MaxCalls)return null;
                        string? carry=StringAt(item,"carry");
                        if(item.TryGetProperty("carry",out _)&&(carry==null||
                            !call.Signature.Args.Any(p=>p.Type==call.Signature.Return&&p.Name==carry)))return null;
                        bool readsItem=false;
                        foreach(var arg in call.Signature.Args){
                            var pin=pins[loop].GetProperty(arg.Name);
                            var kind=array?"item":"index";
                            if(Shape(pin,kind)){
                                if(arg.Type!=element||StringAt(pin,kind)!=loop||arg.Name==carry)return null;
                                readsItem=true;
                            }else if(!Source(pin,arg.Type,scope))return null;
                        }
                        if(!readsItem||remaining==0&&carry==null)return null;
                        var spec=JsonNode.Parse(item.GetRawText())!.AsObject();
                        spec.Remove("repeat");plan.iterations.Add(loop,spec);
                        if(start=="")start=loop;else Link(tail,loop);
                        tail=loop;
                        if(carry!=null){
                            type=call.Signature.Return;value=loop;scope.Add(loop,type);
                        }else {used.Add(loop);value=type="";}
                        continue;
                    }
                    if(Block(item,["repeat","count"])&&StringAt(item,"repeat") is {} bodyId){
                        // No final iteration value is guaranteed. Require a
                        // continuation in this scope, even for a nonzero count.
                        var raw=item.GetProperty("count");
                        if(remaining==0||raw.ValueKind!=JsonValueKind.Number||!raw.TryGetInt32(out int count)||
                           count<0||count>MaxCalls||cursor>=sites.Count||sites[cursor].Cell!=bodyId||
                           (expanded+=count-1)>MaxCalls)return null;
                        var call=sites[cursor++].Function;
                        if(call.Signature.Args.Any(a=>a.IsOut))return null;
                        foreach(var arg in call.Signature.Args){
                            var pin=pins[bodyId].GetProperty(arg.Name);
                            if(Shape(pin,"index")){
                                if(arg.Type!="int"||StringAt(pin,"index")!=bodyId)return null;
                            }else if(!Source(pin,arg.Type,scope))return null;
                        }
                        plan.repeats.Add(bodyId,count);used.Add(bodyId);value=type="";
                        for(int i=0;i<count;i++){
                            string id=Iteration(bodyId,i);
                            if(start=="")start=id;else Link(tail,id);
                            tail=id;
                        }
                        continue;
                    }
                    string first,last;
                    if(item.ValueKind==JsonValueKind.String){
                        first=last=value=item.GetString()!;
                        // Completion owns the immediately following occurrence in this list.
                        // A flattened order is insufficient at a nested block boundary.
                        var position=list.GetArrayLength()-remaining-1;
                        if(cursor>=sites.Count||sites[cursor].Function.OnCompletionOf is {} owner&&
                            (position==0||list[position-1].ValueKind!=JsonValueKind.String||list[position-1].GetString()!=owner))return null;
                        if(!Take(value,scope,false,out type))return null;
                        first=plan.Prepare(value,sites[cursor-1].Function,pins[value],used);
                    }else if(Block(item,["group","children"],"inputs","outputs","loop")&&StringAt(item,"group") is {} group){
                        var inside=new Dictionary<string,string>(scope,StringComparer.Ordinal);
                        if(++blocks>MaxLocals||!System.Text.RegularExpressions.Regex.IsMatch(group,@"\Agroup_[a-z0-9_]{1,20}\z")||
                           !names.Add(group)||!Ports(item,"inputs","in_"+group,inside,scope,null,out var input))return null;
                        string? seed=null;
                        var localItem="loop_"+group+".item";
                        if(item.TryGetProperty("loop",out var loopSpec)){
                            if(!(Block(loopSpec,["count","carry"],"intervalMilliseconds")||
                                 Block(loopSpec,["items","itemType","carry"],"intervalMilliseconds"))||
                                loopSpec.TryGetProperty("intervalMilliseconds",out var gap)&&
                                (!frame||!(Shape(gap,"constant")&&InitialDelay(gap.GetProperty("constant"))||
                                    Shape(gap,"input")&&Source(gap,"int",scope)))||
                                StringAt(loopSpec,"carry") is not {} carryName)return null;
                            seed=Alias("in_"+group,carryName);
                            if(!input.Any(pin=>pin.Slot==seed))return null;
                            string element="int";
                            if(loopSpec.TryGetProperty("items",out var items)){
                                element=StringAt(loopSpec,"itemType")??"";
                                if(!Primitive(element))return null;
                                if(Shape(items,"constant")){
                                    try{ValueArrayContract.Decode(element+"[]",items.GetProperty("constant"));}
                                    catch(InvalidDataException){return null;}
                                }else if(!Shape(items,"input")||!Source(items,element+"[]",scope))return null;
                            }else{
                                var count=loopSpec.GetProperty("count");
                                if(!Source(count,"int",scope)||Shape(count,"constant")&&count.GetProperty("constant").GetInt32() is <0 or >MaxCalls)return null;
                            }
                            inside.Add(localItem,element);
                        }
                        if(Walk(item.GetProperty("children"),inside,depth+1,inLoop||seed!=null) is not {} body||
                           !Ports(item,"outputs",group,scope,inside,null,out var output))return null;
                        first=Prefix(input,"enter",body.Start);last="store_"+group;value=group;type=body.Type;
                        if(seed!=null){
                            if(!used.Contains(localItem)||!used.Contains(seed)||plan.locals[seed]!=type)return null;
                            var spec=JsonNode.Parse(loopSpec.GetRawText())!.AsObject();
                            spec.Remove("carry");spec["start"]=body.Start;spec["seed"]=seed;
                            if(output.Count>0){
                                var pairs=new JsonArray();
                                var taken=new HashSet<string>(StringComparer.Ordinal){seed};
                                foreach(var port in item.GetProperty("outputs").EnumerateArray()){
                                    if(StringAt(port,"carry") is not {} sourceName)return null;
                                    string origin=Alias("in_"+group,sourceName),slot=Alias(group,StringAt(port,"name")!);
                                    if(!input.Any(p=>p.Slot==origin)||!taken.Add(origin)||!used.Contains(origin)||
                                       plan.locals[origin]!=plan.locals[slot])return null;
                                    pairs.Add(new JsonObject{["seed"]=origin,["local"]=slot});
                                }
                                spec["carries"]=pairs;
                            }
                            plan.repeatBlocks.Add(last,spec);plan.blockItems.Add(localItem,last);
                        }
                        plan.locals.Add(group,type);
                        plan.stores.Add((last,group,ReadValue(body.Value)));
                        Link(body.Tail,Prefix(output,"leave",last));used.Add(body.Value);
                    }else if(Block(item,["guard","yes","no"],"outputs")&&StringAt(item,"guard") is {} guard){
                        var guardIndex=cursor;value="merge_"+guard;
                        var a=new Dictionary<string,string>(scope,StringComparer.Ordinal);
                        var b=new Dictionary<string,string>(scope,StringComparer.Ordinal);
                        if(++blocks>MaxLocals||!Take(guard,scope,true,out var test)||test!="bool"||!names.Add(value)||
                           Walk(item.GetProperty("yes"),a,depth+1,inLoop) is not {} yes||
                           Walk(item.GetProperty("no"),b,depth+1,inLoop) is not {} no||yes.Type!=no.Type||
                           !Ports(item,"outputs",value,scope,a,b,out var output))return null;
                        first=plan.Prepare(guard,sites[guardIndex].Function,pins[guard],used);type=yes.Type;last="join_"+guard;
                        plan.guards.Add(guard);plan.locals.Add(value,type);
                        void Arm(string port,(string Start,string Tail,string Value,string Type) arm){
                            var write=port+"_"+guard;
                            plan.edges.Add((guard,port,arm.Start));Link(arm.Tail,Prefix(output,port,write,port=="false"));
                            plan.stores.Add((write,value,ReadValue(arm.Value)));used.Add(arm.Value);
                        }
                        Arm("true",yes);Arm("false",no);
                    }else return null;
                    if(start=="")start=first;
                    else Link(tail,first);
                    scope.Add(value,type);tail=last;
                    if(plan.locals.Count>MaxLocals)return null;
                }
                return value==""?null:(start,tail,value,type);
            }
            void Link(string tail,string to){
                if(tail.StartsWith("join_",StringComparison.Ordinal)){
                    plan.edges.Add(("true_"+tail[5..],"next",to));plan.edges.Add(("false_"+tail[5..],"next",to));
                }else plan.edges.Add((tail,"next",to));
            }
            var root=new Dictionary<string,string>(StringComparer.Ordinal);
            if(Walk(layout,root,0) is not {} seq||cursor!=sites.Count||plan.LocalCalls.Count!=plan.bodies.Count||seq.Type!=declaration.Return)return null;
            if(exports is {} outputs)foreach(var pin in outputs.EnumerateArray()){
                var key=StringAt(pin,"node")!;
                if(root.GetValueOrDefault(key)!=StringAt(pin,"type"))return null;
                used.Add(key);
            }
            plan.returnType=seq.Type;plan.entry=seq.Start;plan.result=seq.Value;used.Add(seq.Value);Link(seq.Tail,CreatedBlueprint.Node);
            var consumed=used.Select(k=>k.Split('.')[0]).ToHashSet(StringComparer.Ordinal);
            // An explicit execution layout can keep a side-effecting call
            // after its last store is disconnected. Inferred dataflow still
            // requires connected results. Block inputs always need a reader.
            if(!scoped&&sites.Any(s=>!consumed.Contains(s.Cell))||
               plan.locals.Keys.Any(k=>k.StartsWith("in_",StringComparison.Ordinal)&&!used.Contains(k))||
               expanded+plan.stores.Count+1+(exports?.GetArrayLength()??0)>MaxNodes)return null;
            // Count each expansion, including initialisation on loop re-entry.
            if((lib.Slots+=plan.locals.Count)>MaxLocals||
               (lib.Stores+=plan.stores.Count+expanded-sites.Count+(rootScope?0:plan.declared.Count-plan.loopStores.Count))+
                    lib.Calls+1+(exports?.GetArrayLength()??0)>MaxNodes)return null;
            return plan;
        }

        // Keep the existing FeatureBlueprint binding tree. Check each leaf
        // against the scope before this call, including both boolean inputs.
        internal static bool EvaluateShape(JsonElement v,string type,Func<JsonElement,bool> leaf,int depth,out int? number)
        {
            number=null;
            if(!Shape(v,"binary")){
                if(!leaf(v))return false;
                if(type=="int"&&Shape(v,"constant"))number=v.GetProperty("constant").GetInt32();
                return true;
            }
            var expr=v.GetProperty("binary");
            if(depth>=12||!Shape(expr,"operator","operands")||StringAt(expr,"operator") is not {} op||
               expr.GetProperty("operands") is not {ValueKind:JsonValueKind.Array} args||args.GetArrayLength()!=2||
               !EvaluateShape(args[0],type,leaf,depth+1,out var a)||!EvaluateShape(args[1],type,leaf,depth+1,out var b))return false;
            if(type=="bool")return op is "AND" or "OR" or "XOR";
            if(type=="string")return op=="+";
            if(type!="int"||op is not ("+" or "-" or "*" or "/" or "%")||op is "/" or "%"&&b==0)return false;
            // Reject a statically invalid checked expression before Review.
            if(a is int x&&b is int y){
                try{checked{number=op switch{"+"=>x+y,"-"=>x-y,"*"=>x*y,"/"=>x/y,_=>x%y};}}
                catch(ArithmeticException){return false;}
            }
            return true;
        }

        // Compile into existing IR. Keep the outer occurrence and its outgoing
        // control/ports intact. Only its private argument stores enter this body.
        void Inline(JsonObject graph,string key,Body body)
        {
            var nodes=graph["nodes"]!.AsArray();
            var lines=graph["edges"]!.AsArray();
            var values=graph["locals"]!.AsArray();
            var terminal=nodes.Single(n=>n!["id"]!.ToString()==key)!;
            var inner=new JsonArray(new JsonObject{["id"]=CreatedBlueprint.Node,["kind"]="code",["arguments"]=new JsonObject()});
            foreach(var (cell,fn) in body.Sites)
                inner.Add(new JsonObject{["id"]=cell,["kind"]="call",["control"]="next",["intent"]="Call "+fn.Id,
                    ["feature"]=fn.NativeId,["signature"]=FeatureBlueprint.SignatureDocument(fn.Signature),
                    ["arguments"]=JsonNode.Parse(body.Pins[cell].GetRawText())});
            bool independent=returned.ContainsKey(key);
            var projections=new List<(string Node,string Slot,string Type)>();
            if(independent){
                if(body.Exports is {} pins)
                    foreach(var pin in pins.EnumerateArray()){
                        var name=StringAt(pin,"name")!;
                        var id="project_"+name;
                        projections.Add((id,returned[Alias(key,name)],StringAt(pin,"type")!));
                        inner.Add(new JsonObject{["id"]=id,["kind"]="export",
                            ["arguments"]=new JsonObject{["value"]=ReadValue(StringAt(pin,"node")!)}});
                    }
                projections.Add((CreatedBlueprint.Node,returned[key],body.Plan.returnType));
            }
            var sub=new JsonObject{["nodes"]=inner,["edges"]=new JsonArray()};
            body.Plan.Populate(sub);
            string Scoped(string s)=>!independent&&s==body.Plan.result?key:PrivateKey(key,s);
            void Rename(JsonObject obj,string field){
                if(obj[field] is {} v)obj[field]=Scoped(v.ToString());
            }
            void Operand(JsonObject value){
                if(value["input"] is {} formal){
                    value["local"]=body.Formals[formal.ToString()];
                    value.Remove("input");
                    return;
                }
                foreach(var name in new[]{"node","local","blockItem","index","item"})Rename(value,name);
                if(value["binary"]?["operands"] is JsonArray children)
                    foreach(var child in children)Operand(child!.AsObject());
            }
            string start=Scoped(body.Plan.entry);
            foreach(var local in sub["locals"]?.AsArray()??new JsonArray()){
                var copy=local!.DeepClone().AsObject();
                var old=copy["id"]!.ToString();
                Rename(copy,"id");values.Add(copy);
                // Graph locals have invocation lifetime. An inline call in a loop
                // must also reset each declared variable on every iteration.
                // Iteration-owned stores are assigned inside the loop on every
                // path before use. The native dominance check forbids external writes.
                if(!body.Plan.declared.ContainsKey(old)||body.Plan.loopStores.Contains(old))continue;
                var reset=Scoped("reset_"+old);
                nodes.Add(new JsonObject{["id"]=reset,["kind"]="set",["control"]="next",["local"]=Scoped(old),
                    ["intent"]="Initialize "+old,["signature"]=FeatureBlueprint.SignatureDocument(
                        new FunctionSignature([new(body.Plan.locals[old],"value")],"void")),
                    ["arguments"]=new JsonObject{["value"]=copy["initial"]!.DeepClone()}});
                lines.Add(new JsonObject{["from"]=reset,["port"]="next",["to"]=start});
                start=reset;
            }
            lines.Single(l=>l!["from"]!.ToString()=="bind_"+key+"_"+(body.Formals.Count-1)&&l["to"]!.ToString()==key)!["to"]=start;
            string exit=key;
            for(int i=projections.Count-1;i>=0;i--){
                var (id,slot,type)=projections[i];
                var value=inner.Single(n=>n!["id"]!.ToString()==id)!["arguments"]!["value"]!.DeepClone().AsObject();
                Operand(value);
                JsonNode init=ValueArrayContract.Supports(type)?new JsonArray():type switch{"int"=>JsonValue.Create(0),"bool"=>JsonValue.Create(false),_=>JsonValue.Create("")};
                values.Add(new JsonObject{["id"]=slot,["name"]=slot,["type"]=type,["initial"]=new JsonObject{["constant"]=init}});
                var writer=id==CreatedBlueprint.Node?key:Scoped(id);
                var node=writer==key?terminal.AsObject():new JsonObject{["id"]=writer,["control"]="next",["intent"]="Output "+id};
                node.Remove("feature");
                node["kind"]="set";node["local"]=slot;
                node["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(type,"value")],node["control"]?.ToString()=="branch"?"bool":"void"));
                node["arguments"]=new JsonObject{["value"]=value};
                if(writer==key)continue;
                nodes.Add(node);
                lines.Add(new JsonObject{["from"]=writer,["port"]="next",["to"]=exit});
                exit=writer;
            }
            foreach(var line in sub["edges"]!.AsArray()){
                bool final=line!["to"]!.ToString()==CreatedBlueprint.Node;
                if(final&&!independent)continue;
                var copy=line.DeepClone().AsObject();
                Rename(copy,"from");
                if(final)copy["to"]=exit;else Rename(copy,"to");
                lines.Add(copy);
            }
            foreach(var n in inner){
                var id=n!["id"]!.ToString();
                if(id==CreatedBlueprint.Node||n["kind"]!.ToString()=="export")continue;
                var copy=n.DeepClone().AsObject();
                foreach(var arg in copy["arguments"]!.AsObject())Operand(arg.Value!.AsObject());
                if(!independent&&id==body.Plan.result){
                    terminal["arguments"]=copy["arguments"]!.DeepClone();
                    terminal["intent"]=terminal["intent"]+" / "+id;
                    continue;
                }
                Rename(copy,"id");Rename(copy,"local");
                foreach(var tag in new[]{"repeatBlock","iteration"}){
                    if(copy[tag] is not JsonObject repeat)continue;
                    Rename(repeat,"start");Rename(repeat,"seed");
                    if(repeat["count"] is JsonObject count)Operand(count);
                    if(repeat["carries"] is JsonArray carries)
                        foreach(var pair in carries){Rename(pair!.AsObject(),"local");Rename(pair.AsObject(),"seed");}
                }
                nodes.Add(copy);
            }
        }
        internal static string PrivateKey(string parent,string id)=>
            "inner_"+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(parent+"/"+id)));
        internal void Populate(JsonObject graph)
        {
            var nodes=graph["nodes"]!.AsArray();var lines=graph["edges"]!.AsArray();
            JsonObject Lower(JsonObject raw){
                if(raw["binary"]?["operands"] is JsonArray operands){
                    for(int i=0;i<operands.Count;i++){
                        var child=operands[i]!.AsObject();
                        var lowered=Lower(child);
                        if(!ReferenceEquals(child,lowered))operands[i]=lowered;
                    }
                    return raw;
                }
                if(raw["node"]?.ToString() is not {} key)return raw;
                if(returned.TryGetValue(key,out var slot))return new JsonObject{["local"]=slot};
                if(blockItems.TryGetValue(key,out var end))return new JsonObject{["blockItem"]=end};
                if(locals.ContainsKey(key))return new JsonObject{["local"]=key};
                int dot=key.IndexOf('.');
                return dot<0?raw:new JsonObject{["node"]=key[..dot],["output"]=key[(dot+1)..]};
            }
            var values=new JsonArray();if(locals.Count>0)graph["locals"]=values;graph["entry"]=entry;
            foreach(var (key,type) in locals){
                if(declared.TryGetValue(key,out var row)){values.Add(row.DeepClone());continue;}
                JsonNode init=ValueArrayContract.Supports(type)?new JsonArray():type switch{"int"=>JsonValue.Create(0),"bool"=>JsonValue.Create(false),_=>JsonValue.Create("")};
                values.Add(new JsonObject{["id"]=key,["name"]=key,["type"]=type,["initial"]=new JsonObject{["constant"]=init}});
            }
            var calls=nodes.Where(n=>n!["kind"]!.ToString()=="call").Select(n=>n!["id"]!.ToString()).ToHashSet();
            for(int i=lines.Count-1;i>=0;i--)if(calls.Contains(lines[i]!["from"]!.ToString()))lines.RemoveAt(i);
            // Expand only after validating the entire layout, including
            // skipped calls, against the project contracts and node budget.
            for(int at=nodes.Count-1;at>=0;at--){
                var template=nodes[at]!.AsObject();
                string key=template["id"]!.ToString();
                if(!repeats.TryGetValue(key,out int count))continue;
                nodes.RemoveAt(at);
                for(int i=count-1;i>=0;i--){
                    var copy=template.DeepClone().AsObject();copy["id"]=Iteration(key,i);
                    copy["intent"]="Iteration "+i.ToString(System.Globalization.CultureInfo.InvariantCulture)+" of "+key;
                    var args=copy["arguments"]!.AsObject();
                    foreach(var pin in args.ToArray())if(pin.Value?["index"]!=null)
                        args[pin.Key]=new JsonObject{["constant"]=i};
                    nodes.Insert(at,copy);
                }
            }
            foreach(var n in nodes){
                var id=n!["id"]!.ToString();
                if(LocalCalls.TryGetValue(id,out var definition)){
                    n["arguments"]=bodies[id].DeepClone();
                    n["intent"]="Local "+StringAt(definition,"id")+" "+StringAt(definition,"name");
                }
                if(iterations.TryGetValue(id,out var iteration)){
                    var copy=iteration.DeepClone().AsObject();
                    if(copy["count"] is JsonObject bound&&Lower(bound) is {} lowered&&!ReferenceEquals(lowered,bound))
                        copy["count"]=lowered;
                    n["iteration"]=copy;
                }
                if(guards.Contains(id))n["control"]="branch";
                if(id==CreatedBlueprint.Node){
                    n["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(returnType,"value")],returnType));
                    n["arguments"]!["value"]=new JsonObject{["node"]=result};
                }
                foreach(var pin in n["arguments"]!.AsObject().ToArray())
                    if(pin.Value is JsonObject v&&Lower(v) is {} lowered&&!ReferenceEquals(lowered,v))n["arguments"]![pin.Key]=lowered;
            }
            foreach(var (id,target,source) in stores)
            {
                var store=new JsonObject{["id"]=id,["kind"]="set",["control"]="next",["local"]=target,["intent"]="Store "+target,
                    ["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(locals[target],"value")],"void")),
                    ["arguments"]=new JsonObject{["value"]=Lower(source)}};
                if(repeatBlocks.TryGetValue(id,out var spec)){
                    var block=spec.DeepClone().AsObject();
                    if(block["count"] is JsonObject count&&Lower(count) is {} lowered&&!ReferenceEquals(count,lowered))
                        block["count"]=lowered;
                    store["repeatBlock"]=block;
                }
                nodes.Add(store);
            }
            foreach(var (from,port,to) in edges)lines.Add(new JsonObject{["from"]=from,["port"]=port,["to"]=to});
            foreach(var (key,body) in nested)Inline(graph,key,body);
        }
    }
}
