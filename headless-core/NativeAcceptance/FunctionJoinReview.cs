using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpJoin()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true);
    public Task LocalMcpBranch()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true,branchJoin:true);
    public Task LocalMcpPins()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true,branchJoin:true,pinMaps:true);
    public Task LocalMcpNest()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true,branchJoin:true,pinMaps:true,nested:true);
    public Task LocalMcpRepeat()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true,branchJoin:true,pinMaps:true,nested:true,repeat:true);
    public Task LocalMcpLinear()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,joinCalls:true,branchJoin:true,pinMaps:true,nested:true,repeat:true,linear:true);
    const string LineId="Blank.Panel::Line";
    const string TwiceId="Blank.Panel::Twice",DuoId="Blank.Panel::Duo";
    const string TraceId="Test.Numeric::Trace",ScaleId="Blank.Panel::Scale",LevelId="Blank.Panel::Level";
    const string PeerBoost="Test.Second::Boost",PackMerge="Test.Numeric::Merge",ProjectMerge="Blank.Panel::Merge";
    static void JoinPacks(string root,bool conditional,bool nested)
    {
        string numeric=Path.Combine(root,"packs","Numeric");
        string pack=File.ReadAllText(Path.Combine(numeric,"pack.cpack"));
        Write(numeric,"pack.cpack",pack.Insert(pack.LastIndexOf('}'),"""
            element Merge function "Merge.celem";
            element Collect implementation "Collect.celem";
            """));
        const string sig="(int left, int right, int echo) -> int";
        Write(numeric,"Merge.celem",$"function Test.Numeric::Merge {sig} {{ provide Test.Numeric::Merge with Test.Numeric::Collect; }}");
        Write(numeric,"Collect.celem",$"implementation Test.Numeric::Collect for Test.Numeric::Merge {sig} {{ body common \"Collect.csbody\"; }}");
        if(nested){
            var doc=File.ReadAllText(Path.Combine(numeric,"pack.cpack"));
            Write(numeric,"pack.cpack",doc.Insert(doc.LastIndexOf('}'),"element Trace function \"Trace.celem\"; element Record implementation \"Record.celem\"; "));
            Write(numeric,"Trace.celem","function Test.Numeric::Trace (int n) -> int { provide Test.Numeric::Trace with Test.Numeric::Record; }");
            Write(numeric,"Record.celem","implementation Test.Numeric::Record for Test.Numeric::Trace (int n) -> int { body common \"Record.csbody\"; }");
            Write(numeric,"Record.csbody","System.Console.WriteLine(\"Nested \"+n); return n-1;");
        }
        if(conditional){
            Write(numeric,"Invert.csbody","System.Console.WriteLine(prior ? \"Guard false\" : \"Guard true\"); return !prior;");
            Write(numeric,"Linux.csbody","System.Console.WriteLine(\"Arm true \"+n); return n+delta;");
            Write(Path.Combine(root,"packs","Second"),"Common.csbody","System.Console.WriteLine(\"Arm false \"+n); return n-delta;");
            Write(numeric,"Collect.csbody","System.Console.WriteLine(\"Merge \"+left+\",\"+right+\",\"+echo); return left+right-echo;");
            return;
        }
        // These providers share a sequence counter only inside the synthetic
        // game process. A repeated evaluation or reordered step fails the run.
        string Step(int offset)=>$$"""
            var domain=System.AppDomain.CurrentDomain;
            int at=(int)(domain.GetData("join.trace")??0);
            if(at%3!={{offset}}||at>=9)throw new System.InvalidOperationException("Out of order or duplicated");
            domain.SetData("join.trace",at+1);
            """;
        Write(numeric,"Linux.csbody",Step(0)+"""
            System.Console.WriteLine("Join A "+n+"+"+delta);
            return n+delta;
            """);
        Write(Path.Combine(root,"packs","Second"),"Common.csbody",Step(1)+"""
            System.Console.WriteLine("Join B "+n+"-"+delta);
            return n-delta;
            """);
        Write(numeric,"Collect.csbody",Step(2)+"""
            System.Console.WriteLine("Join C "+left+","+right+","+echo);
            if(at==8)throw new System.InvalidOperationException("Deliberate join failure");
            return left+right+echo;
            """);
    }

    async Task<string> CreateJoin(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review,string draft,bool conditional,bool pinMaps,bool nested,bool repeat,bool linear)
    {
        const string projectId="shared",model="editors.get('shared')",tool="workspace_stage_function",site=BoardId;
        string UI(string id)=>"document.getElementById("+J(id)+")";
        async Task<JsonNode> Read()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Read();
        JsonNode Fn(string id)=>spec["functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonNode Chain()=>spec["compositions"]!.AsArray().Single(x=>x!["id"].S()==ChainId)!;
        async Task<string> Accept(JsonNode proposal,int r){
            var task=proposal["task"].S();
            await review(task,true);await p.Click(UI("worker-approve"));
            await p.Wait(model+".info.revision==="+r);
            That(Frames(store).Count==r,"Wrong group");spec=await Read();return task;
        }
        That(spec["compose"]!["join"]!["order"]!.AsArray().Count==3,"Missing discovery");
        if(conditional)That(spec["compose"]!["branch"]!["order"]!.AsArray().Select(x=>x.S()).SequenceEqual(new[]{"guard","first","second","join"}),"Missing conditional contract");
        int shift=pinMaps?1:0,tail=conditional?3+shift:2;
        if(pinMaps)That(spec["compose"]!["branch"]!["pinOrder"]![0].S()=="before","No predecessor contract");
        string initial=conditional?"a0":"first",edited=conditional?"a1":"second";
        string Echo()=>Chain()["cells"]![tail]!["pins"]!["echo"]![conditional?"input":"node"].S();
        await Accept(await client.Tool(tool,new{scopeId,projectId,site,revision=1,name="Merge",type="int",
            parameters=new[]{"left","right","echo"}.Select(name=>new{name,type="int"}),expression="left + right + echo"}),2);
        JsonObject Step(string id){
            var f=Fn(id);var step=new JsonObject{["id"]=id,["signature"]=f["signature"].S()};
            if(f["packVersion"]!=null)step["packVersion"]=f["packVersion"].S();
            return step;
        }
        JsonArray Calls(string last=ProjectMerge,string echo="first",string second=PeerBoost){
            var end=Step(last);
            if(conditional){
                var a=Step(MathId);a["port"]="true";
                var b=Step(second);b["port"]="false";
                end["arguments"]=new JsonObject{["left"]=new JsonObject{["local"]="selected"},
                    ["right"]=new JsonObject{["input"]="a0"},["echo"]=new JsonObject{["input"]=echo=="first"?initial:echo}};
                if(pinMaps){
                    var prior=Step("Blank.Panel::Boost");
                    prior["arguments"]=new JsonObject{["amount"]=new JsonObject{["input"]="a0"}};
                    a["arguments"]=new JsonObject{["n"]=new JsonObject{["node"]="before"},
                        ["delta"]=new JsonObject{["constant"]=last==PackMerge?3:0}};
                    b["arguments"]=new JsonObject{["n"]=new JsonObject{["input"]="a0"},
                        ["delta"]=new JsonObject{["constant"]=2}};
                    return new JsonArray(prior,Step(FlipId),a,b,end);
                }
                return new JsonArray(Step(FlipId),a,b,end);
            }
            end["arguments"]=new JsonObject{["left"]=new JsonObject{["node"]="first"},["right"]=new JsonObject{["node"]="second"},
                ["echo"]=new JsonObject{["node"]=echo}};
            return new JsonArray(Step(MathId),Step(second),end);
        }
        Task<JsonNode> Declare(JsonArray calls,bool error=true,int revision=2)=>client.Tool(tool,new{scopeId,projectId,site,revision,name="Combine",type="int",calls},error);
        await Declare(Calls(echo:"join"));await Declare(Calls(echo:"outer/first"));await Declare(Calls(second:FlipId));
        await Declare(Calls(second:MathId));await Declare(Calls(),revision:1);
        var missing=Calls();missing[tail]!["arguments"]!.AsObject().Remove("right");await Declare(missing);
        if(conditional){
            foreach(string key in new[]{"first","second","join","set_first","foreign/selected"}){
                var bad=Calls();bad[tail]!["arguments"]!["left"]=new JsonObject{["node"]=key};await Declare(bad);
            }
            var bypass=Calls();bypass[tail]!["arguments"]!["left"]=new JsonObject{["input"]="a1"};await Declare(bypass);
            var ports=Calls();ports[2+shift]!["port"]="true";await Declare(ports);
            var wrong=Calls();wrong[shift]=Step(ProjectMerge);await Declare(wrong);
            var local=Calls();local[tail]!["arguments"]!["left"]!["local"]="missing";await Declare(local);
            await Declare(Calls(echo:"g0"));
        }else{var one=Calls();one[2]!["arguments"]!["right"]!["node"]="first";await Declare(one);}
        var branch=Calls();branch[1+shift]!["control"]="branch";await Declare(branch);
        var foreign=Calls();foreign[1+shift]!["id"]="Test.Idle::Boost";await Declare(foreign);
        var version=Calls();version[shift]!["packVersion"]="2";await Declare(version);
        if(pinMaps){
            foreach(var source in new JsonObject[]{
                new(){["node"]="second"},new(){["node"]="first"},new(){["node"]="join"},new(){["node"]="missing"},
                new(){["input"]="g0"},new(){["input"]="a2"},new(){["constant"]="3"},new(){["constant"]=false},
                new(){["constant"]=2147483648L},new(){["constant"]=1.5},new(){["constant"]=1,["input"]="a1"}}){
                var invalid=Calls();invalid[2]!["arguments"]!["delta"]=source;await Declare(invalid);
            }
            var cycle=Calls();cycle[0]!["arguments"]!["amount"]=new JsonObject{["node"]="before"};await Declare(cycle);
            var unused=Calls();unused[2]!["arguments"]!["n"]=new JsonObject{["input"]="a0"};await Declare(unused);
            var partial=Calls();partial[3]!.AsObject().Remove("arguments");await Declare(partial);
            var swapped=Calls();swapped[0]!["id"]="Blank.Panel::Combine";await Declare(swapped);
            Console.WriteLine("PINS rejected wrong arm, scope, cycle, wrong literal type/range, missing, unused and foreign source");
        }
        That(Frames(store).Count==2,"Invalid join saved");
        Console.WriteLine("JOIN rejected self cycle, foreign scope, conditional source, missing or unused pin, type, duplicate, version, unavailable pack, stale");
        await Accept(await Declare(Calls(),false),3);
        That(Chain()["cells"]!.AsArray().Count==tail+1&&Echo()==initial&&
            Chain()["cells"]![shift]!["output"].S()==(conditional?"bool":"int"),"Missing typed graph");
        if(conditional){
            var route=Chain()["branch"]!;
            That(route["entry"].S()==(pinMaps?"before":"guard")&&route["guaranteed"]![0]!["local"].S()=="selected"&&
                route["stores"]!.AsArray().Select(x=>x!["source"]!["node"].S()).SequenceEqual(new[]{"first","second"})&&
                route["edges"]!.AsArray().Count==8+shift&&Chain()["cells"]![tail]!["pins"]!["left"]!["local"].S()=="selected","Missing branch proof");
        }
        if(pinMaps){
            var options=Chain()["branch"]!["bindable"]!.AsArray();
            JsonNode Options(string cell)=>options.Single(o=>o!["cell"].S()==cell)!["inputs"]![0]!;
            That(Options("before")["nodes"]!.AsArray().Count==0&&Options("first")["nodes"]!.AsArray().Single().S()=="before"&&
                Options("second")["inputs"]!.AsArray().Select(x=>x.S()).SequenceEqual(new[]{"a0","a1"})&&
                Chain()["cells"]![2]!["pins"]!["delta"]!["constant"].I()==0,"Unsafe discovery or zero missing");
        }
        await CheckJoin(p,initial,ProjectMerge,"return value;",conditional);
        string cell=Page.State(ChainId+"_Body","node:result");
        await p.Fill(ChainInside(cell+".input"),"return value + 1;");
        await p.Click(ChainInside(cell+".save"));
        await p.Wait(model+".info.revision===4&&"+ChainInside("!"+cell+".dirty"));
        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"User Save reviewed");
        await Accept(await client.Tool("workspace_stage_state",new{scopeId,projectId,revision=4,root=spec["createState"]!["root"].S(),id="Flag",label="조건",type="bool",initial=false}),5);
        object Edit(string suffix,JsonObject value){
            string id=site+"__"+suffix;
            return new{id,field="Action",version=spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!["version"].I(),value};
        }
        var call=new JsonObject{["$ref"]=ChainId,["signature"]=Fn(ChainId)["signature"].S(),["result"]=site,["enabledWhen"]=FlagId,
            ["arguments"]=new JsonArray(new JsonObject{["name"]="a0",["source"]=site},new JsonObject{["name"]="a1",["literal"]=1},
                new JsonObject{["name"]="b0",["source"]=site},new JsonObject{["name"]="b1",["literal"]=1})};
        if(conditional){
            call.Remove("enabledWhen");
            var args=call["arguments"]!.AsArray();
            args.RemoveAt(3);args[2]=new JsonObject{["name"]="g0",["source"]=FlagId};
        }
        var flip=new JsonObject{["$ref"]=FlipId,["signature"]=Fn(FlipId)["signature"].S(),["packVersion"]="1",["result"]=FlagId,
            ["arguments"]=new JsonArray(new JsonObject{["name"]="prior",["source"]=FlagId})};
        await Accept(await client.Tool("workspace_stage",new{scopeId,projectId,revision=5,changes=new[]{Edit("Left",call),Edit("Right",flip)}}),6);
        var controls=spec["controls"]!.DeepClone();
        var sig=Fn(ChainId)["signature"].S();
        Task<JsonNode> Proposal(int revision)=>client.Tool(tool,new{scopeId,projectId,site,revision,name="Combine",function=ChainId,
            signature=sig,type="int",calls=Calls(PackMerge,edited)});
        var old=await Proposal(6);
        string graph=Page.State(ChainId+"_Body","$graph");
        async Task Dialog(){
            await p.Click(ChainInside(graph+".row.blueprintUI.chain"));
            await p.Wait(ChainInside(UI("chain-source-echo")+"?.value"));
        }
        async Task Save(string id,int r){
            await p.Click(ChainInside(UI(id)));
            await p.Wait(model+".info.revision==="+r+"&&"+ChainInside("!$('chain-editor')&&"+graph+".saved.version==="+(r-(r>=13?7:5))));
            var commit=Frames(store).Last().Commit;
            That(commit["WorkerOrigin"]==null&&commit["Changes"]!.AsArray().Count==2,"Expected user graph pair");
            spec=await Read();
        }
        if(pinMaps){
            var flow=Chain()["execution"]!;
            That(JsonNode.DeepEquals(flow["edges"],Chain()["branch"]!["edges"])&&flow["entry"].S()=="before","Branch execution edges differ");
            await p.Eval(ChainInside(Page.OpenAction(site+"__Left")));
            var jump=ChainInside(Page.State(site+"__Left","Action")+"?.section.querySelector('[data-execution-body]')");
            await p.Click(jump);
            var prior=ChainInside(graph+"?.row.blueprintUI?.containers.get('node:before')?.box.querySelector('[data-execution-port=amount]')");
            await p.Click(prior);
            await p.Wait(ChainInside("document.activeElement.id==='chain-before-amount'"));
            Console.WriteLine("FLOW branch event > confirmed entry and conditional edges, focused predecessor argument");
        }else await Dialog();
        if(pinMaps){
            That((await p.Eval(ChainInside("Array.from($('chain-first-n').options,o=>o.value).join(',')===',a0,a1,before,constant'&&$('chain-first-n').value==='before'&&$('chain-first-delta-literal').value==='0'&&$('chain-second-n').value==='a0'")) )!.GetValue<bool>(),"Unsafe pin choices");
            await p.Fill(ChainInside(UI("chain-first-delta-literal")),"2147483648");
            That((await p.Eval(ChainInside(UI("chain-save")+".disabled&&$('chain-first-delta-literal').getAttribute('aria-invalid')==='true'")))!.GetValue<bool>(),"Invalid int accepted");
            await p.Fill(ChainInside(UI("chain-first-delta-literal")),"-2147483648");
            That((await p.Eval(ChainInside("!$('chain-save').disabled")))!.GetValue<bool>(),"Valid int refused");
        }
        await p.Fill(ChainInside(UI(conditional?"chain-source-left":"chain-source-right")),initial);
        That((await p.Eval(ChainInside(UI("chain-save")+".disabled")))!.GetValue<bool>(),"Unused input allowed");
        await p.Click(ChainInside(UI("chain-cancel")));await p.Wait(ChainInside("!$('chain-editor')"));
        That(Frames(store).Count==6,"Cancel changed graph");
        await Dialog();
        if(conditional){
            await p.Fill(ChainInside(UI("chain-first")),PeerBoost);
            That((await p.Eval(ChainInside("!"+UI("chain-save")+".disabled")))!.GetValue<bool>(),"Repeated arm refused");
            await p.Fill(ChainInside(UI("chain-second")),MathId);
        }
        if(pinMaps){
            await p.Fill(ChainInside(UI("chain-second-n")),"before");
            await p.Fill(ChainInside(UI("chain-first-n")),"a1");
            await p.Fill(ChainInside(UI("chain-second-delta-literal")),"-4");
        }
        await p.Fill(ChainInside(UI("chain-source-echo")),edited);await Save("chain-save",7);
        That(Echo()==edited&&(!conditional||Chain()["cells"]![1+shift]!["function"].S()==PeerBoost)&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=old["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale or wrong pin");
        if(pinMaps)That(Chain()["cells"]![2]!["pins"]!["n"]!["input"].S()=="a1"&&
            Chain()["cells"]![3]!["pins"]!["n"]!["node"].S()=="before"&&Chain()["cells"]![3]!["pins"]!["delta"]!["constant"].I()==-4,"Saved pins missing");
        await Dialog();await Save("chain-undo",8);
        if(pinMaps)That(Chain()["cells"]![2]!["pins"]!["n"]!["node"].S()=="before"&&
            Chain()["cells"]![3]!["pins"]!["n"]!["input"].S()=="a0"&&Chain()["cells"]![2]!["pins"]!["delta"]!["constant"].I()==0,"Undo lost original pins");
        That(Echo()==initial&&(!conditional||Chain()["cells"]![1+shift]!["function"].S()==MathId),"Group undo");
        var accepted=await Accept(await Proposal(8),9);
        That(Chain()["cells"]![tail]!["function"].S()==PackMerge&&Chain()["uses"]!.AsArray().Count==1&&Fn(ChainId)["signature"].S()==sig&&
            JsonNode.DeepEquals(controls,spec["controls"])&&(await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Caller, draft or public contract changed");
        Console.WriteLine("JOIN graph r3, owner result r4, gated Action r6, pin Save r7 + stale, pair Undo r8, approved pack join r9, caller and draft intact");
        if(pinMaps)That(Chain()["cells"]![2]!["pins"]!["delta"]!["constant"].I()==3,"Proposal not applied");
        if(!nested)return accepted;

        // The child recipes are separately approved public functions. No
        // inlining into Combine or executable text from the helper.
        JsonArray Pair(string source){
            var trace=Step(TraceId);trace["input"]="n";return new(Step(source),trace);
        }
        async Task Create(string name,string child,int r){
            await Accept(await client.Tool(tool,new{scopeId,projectId,site,revision=r-1,name,type="int",calls=Pair(child)}),r);
        }
        await Create("Scale","Blank.Panel::Boost",10);
        await Create("Level",ScaleId,11);
        var lower=Fn(LevelId)["dependencies"]!.AsArray().Select(x=>x.S()).Order().ToArray();
        That(lower.SequenceEqual(new[]{ScaleId,"Blank.Panel::Boost",TraceId}.Order()),"Nested dependency visibility");
        Task<JsonNode> Change(string id,int revision,JsonArray calls,bool error=true)=>client.Tool(tool,
            new{scopeId,projectId,site,revision,name=id.Split("::")[1],function=id,signature=Fn(id)["signature"].S(),type="int",calls},error);
        await Change(ScaleId,11,Pair(ScaleId));await Change(ScaleId,11,Pair(LevelId));
        var mismatch=Pair(ScaleId);mismatch[0]!["signature"]="(bool a0) -> int";await Change(LevelId,11,mismatch);
        var badPack=Pair(ScaleId);badPack[1]!["packVersion"]="2";await Change(LevelId,11,badPack);
        await Change(LevelId,10,Pair("Blank.Panel::Boost"));
        That(Frames(store).Count==11,"Cycle, stale or wrong signature changed graph");
        JsonArray Nested(int delta){
            var calls=Calls(PackMerge,edited);
            var node=Step(LevelId);node["arguments"]=new JsonObject{["a0"]=new JsonObject{["input"]="a0"}};
            calls[0]=node;calls[2]!["arguments"]!["delta"]!["constant"]=delta;
            return calls;
        }
        await Accept(await Change(ChainId,11,Nested(3),false),12);
        JsonNode Caller(string id)=>spec["compositions"]!.AsArray().Single(x=>x!["id"].S()==id)!["callers"]!.AsArray().Single()!;
        That(Caller(ScaleId)["function"].S()==LevelId&&Caller(ScaleId)["cell"].S()=="first"&&
            Caller(LevelId)["function"].S()==ChainId&&Caller(LevelId)["cell"].S()=="before","Caller scope");
        var staleNest=await Change(ChainId,12,Nested(4),false);
        await Dialog();
        That((await p.Eval(ChainInside("$('chain-before').value==="+J(LevelId)+"&&$('chain-before-a0').value==='a0'")))!.GetValue<bool>(),"Nested picker");
        await p.Fill(ChainInside(UI("chain-before")),ScaleId);
        await Save("chain-save",13);
        That(Chain()["cells"]![0]!["function"].S()==ScaleId&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=staleNest["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Wrong nested Save or stale proposal");
        await Dialog();await Save("chain-undo",14);
        That(Chain()["cells"]![0]!["function"].S()==LevelId,"Nested undo");
        var last=await Accept(await Change(ChainId,14,Nested(4),false),15);
        That(Fn(ChainId)["signature"].S()==sig&&JsonNode.DeepEquals(controls,spec["controls"])&&
            JsonNode.DeepEquals(Fn(LevelId)["calls"],Pair(ScaleId))&&JsonNode.DeepEquals(Fn(ScaleId)["calls"],Pair("Blank.Panel::Boost"))&&
            (await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Nested dependency or draft changed");
        Console.WriteLine("NEST Scale r10, Level r11, Combine r12, direct and indirect cycles, ABI and version refused, user Save r13 + stale, Undo r14, reviewed r15");
        if(!repeat)return last;

        JsonArray Label(JsonArray steps,params string[] ids){
            for(int i=0;i<ids.Length;i++)steps[i]!["cell"]=ids[i];
            return steps;
        }
        JsonArray Twice()=>Label(Pair(TraceId),"first","second");
        Task<JsonNode> New(string name,int revision,JsonArray calls,bool error=true)=>
            client.Tool(tool,new{scopeId,projectId,site,revision,name,type="int",calls},error);
        foreach(string key in new[]{"first","outer/second","join",""}){
            var bad=Twice();bad[1]!["cell"]=key;await New("Twice",15,bad);
        }
        var mixed=Twice();mixed[1]!.AsObject().Remove("cell");await New("Twice",15,mixed);
        var wrongSig=Twice();wrongSig[1]!["signature"]="(int n) -> bool";await New("Twice",15,wrongSig);
        var unavailable=Twice();unavailable[1]!["packVersion"]="0";await New("Twice",15,unavailable);
        await Accept(await New("Twice",15,Twice(),false),16);
        JsonArray Duo(string right){
            var end=Step(PackMerge);
            end["arguments"]=new JsonObject{["left"]=new JsonObject{["node"]="first"},
                ["right"]=new JsonObject{["node"]=right},["echo"]=new JsonObject{["node"]="second"}};
            return Label(new JsonArray(Step(TwiceId),Step(TwiceId),end),"first","second","join");
        }
        foreach(string bad in new[]{TwiceId,"join","before","outer/first"})await New("Duo",16,Duo(bad));
        await Accept(await New("Duo",16,Duo("second"),false),17);
        JsonNode Recipe(string id)=>spec["compositions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        var readers=Recipe(TwiceId)["callers"]!.AsArray();
        That(readers.All(x=>x!["function"].S()==DuoId)&&readers.Select(x=>x!["cell"].S()).Order().SequenceEqual(new[]{"first","second"})&&
            Recipe(DuoId)["cells"]![0]!["pins"]!["a0"]!["input"].S()=="a0"&&
            Recipe(DuoId)["cells"]![1]!["pins"]!["a0"]!["input"].S()=="b0","Invocation identities collapsed");
        var outdated=await Change(DuoId,17,Duo("first"),false);
        string duoGraph=Page.State(DuoId+"_Body","$graph");
        await p.Eval(ChainInside(Page.OpenAction(DuoId+"_Body")));
        await p.Wait(ChainInside(duoGraph+"?.row.blueprintUI.chain"));
        async Task EditDuo(bool undo,int r){
            await p.Click(ChainInside(duoGraph+".row.blueprintUI.chain"));
            await p.Wait(ChainInside("$('chain-source-right')?.value==="+J(undo?"first":"second")));
            That((await p.Eval(ChainInside("$('chain-first').value==="+J(TwiceId)+"&&$('chain-second').value==="+J(TwiceId)+
                "&&['first','second'].every(id=>Array.from($('chain-source-right').options).some(o=>o.value===id&&o.text.includes('['+id+']')))")))!.GetValue<bool>(),"Ambiguous call picker");
            if(!undo)await p.Fill(ChainInside(UI("chain-source-right")),"first");
            await p.Click(ChainInside(UI(undo?"chain-undo":"chain-save")));
            await p.Wait(model+".info.revision==="+r+"&&"+ChainInside("!$('chain-editor')&&"+duoGraph+".saved.version==="+(r-16)));
            var commit=Frames(store).Last().Commit;
            spec=await Read();
            That(commit["WorkerOrigin"]==null&&commit["Changes"]!.AsArray().Count==2&&
                JsonNode.DeepEquals(Fn(DuoId)["calls"],Duo(undo?"second":"first")),"Wrong occurrence or owner pair");
        }
        await EditDuo(false,18);
        That(!(await client.Tool("workspace_changes",new{scopeId,projectId,task=outdated["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Old Duo proposal current");
        await EditDuo(true,19);
        await Accept(await Change(DuoId,19,Duo("first"),false),20);
        JsonArray Both(){
            var steps=Nested(4);
            for(int i=2;i<=3;i++){
                var node=Step(DuoId);
                node["port"]=i==2?"true":"false";
                node["arguments"]=new JsonObject{["a0"]=i==2?new JsonObject{["node"]="before"}:new JsonObject{["input"]="a0"},
                    ["b0"]=new JsonObject{["constant"]=i==2?-1:2}};
                steps[i]=node;
            }
            return Label(steps,"before","guard","first","second","join");
        }
        var sibling=Both();sibling[3]!["arguments"]!["a0"]=new JsonObject{["node"]="first"};await Change(ChainId,20,sibling);
        var final=await Accept(await Change(ChainId,20,Both(),false),21);
        That(Fn(ChainId)["signature"].S()==sig&&JsonNode.DeepEquals(controls,spec["controls"])&&
            JsonNode.DeepEquals(Fn(TwiceId)["calls"],Twice())&&JsonNode.DeepEquals(Fn(DuoId)["calls"],Duo("first"))&&
            JsonNode.DeepEquals(Fn(ChainId)["calls"],Both())&&
            (await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Caller, cells or draft lost");
        Console.WriteLine("REPEAT stable first/second, pack pair r16, project pair r17, owner Save r18 stale proposal, Undo r19, reviewed r20 and arms r21, invalid IDs, scope, ABI and version refused");
        if(!linear)return final;

        // Create a second composition as an ordinary user, without a review task.
        Task Click(string id)=>p.Click(ChainInside(UI(id)));
        Task Fill(string id,string value)=>p.Fill(ChainInside(UI(id)),value);
        await p.Eval(ChainInside("finderSelection.clear();finderSelection.add("+J(site)+");renderSelection()"));
        await Click("layout-open");
        await Click("layout-linear");
        await Fill("linear-name","Solo");
        await Fill("linear-arg-0","score");
        await Fill("linear-fn-step_1",TraceId);
        await Fill("linear-source-step_1-n","input:score");
        await Fill("linear-fn-step_2",TraceId);
        await Fill("linear-source-step_2-n","node:step_1");
        await Click("chain-save");
        try{await p.Wait(model+".info.revision===22&&"+ChainInside("!$('chain-editor')"));}
        catch(TimeoutException){
            Console.WriteLine("LINEAR editor r"+await p.Eval(model+".info.revision")+" · "+await p.Eval(ChainInside("$('chain-editor')?.querySelector('output')?.textContent??'closed'")));
            throw;
        }
        await Click("layout-close");
        spec=await Read();
        That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Fn("Blank.Panel::Solo")["inputs"]![0]!["name"].S()=="score","Public input lost or reviewed");
        Console.WriteLine("LINEAR owner declared Solo(score) at r22");
        JsonObject Node(string key)=>new(){["node"]="step_"+key};
        JsonArray Line(bool extra){
            JsonObject Item(string key,string id,JsonObject args){
                var o=Step(id);o["cell"]="step_"+key;o["arguments"]=args;return o;
            }
            var start=Item("root",TraceId,new(){["n"]=new JsonObject{["input"]="x"}});
            start["parameters"]=JsonNode.Parse("""[{"name":"x","type":"int"},{"name":"y","type":"int"}]""");
            var calls=new JsonArray(start,Item("left",TraceId,new(){["n"]=Node("root")}),
                Item("right","Blank.Panel::Boost",new(){["amount"]=Node("root")}),
                Item("sum",PackMerge,new(){["left"]=Node("left"),["right"]=Node(extra?"1":"right"),["echo"]=new JsonObject{["input"]="y"}}),
                Item("sub",TraceId,new(){["n"]=Node("sum")}),Item("plus","Blank.Panel::Boost",new(){["amount"]=Node("sub")}),
                Item("end",TraceId,new(){["n"]=Node("plus")}));
            if(extra)calls.Insert(3,Item("1",TraceId,new(){["n"]=Node("right")}));
            return calls;
        }
        foreach(string id in new[]{"step_left","step_plus","step_unknown","outer/step_root","first"}){
            var bad=Line(false);bad[1]!["arguments"]!["n"]!["node"]=id;await New("Line",22,bad);
        }
        var nine=Line(true);nine.Add(nine[7]!.DeepClone());nine[8]!["cell"]="step_nine";nine[8]!["arguments"]!["n"]=Node("end");await New("Nine",22,nine,false);
        var badLiteral=Line(false);badLiteral[0]!["arguments"]!["n"]=new JsonObject{["constant"]=false};await New("Line",22,badLiteral);
        var dup=Line(false);dup[2]!["cell"]="step_left";await New("Line",22,dup);
        var unusedResult=Line(false);unusedResult[3]!["arguments"]!["right"]=Node("left");await New("Line",22,unusedResult);
        var badInputs=Line(false);badInputs[0]!["parameters"]![1]!["name"]="x";await New("Line",22,badInputs);
        That(Frames(store).Count==22,"Partial linear creation");
        await Accept(await New("Line",22,Line(false),false),23);
        var lineSig=Fn(LineId)["signature"].S();
        var oldLine=await Change(LineId,23,Line(true),false);
        var lineGraph=Page.State(LineId+"_Body","$graph");
        await p.Eval(ChainInside(Page.OpenAction(LineId+"_Body")));
        async Task EditLine(){
            await p.Click(ChainInside(lineGraph+".row.blueprintUI.chain"));
            await p.Wait(ChainInside("$('linear-source-step_left-n')?.value==='node:step_root'"));
        }
        await EditLine();
        await Click("linear-remove-step_right");
        That((await p.Eval(ChainInside("$('chain-save').disabled")))!.GetValue<bool>(),"Dangling source retained");
        await Click("chain-cancel");await p.Wait(ChainInside("!$('chain-editor')"));
        await EditLine();
        await Click("linear-add-step_right");await Fill("linear-fn-step_1",TraceId);
        await Fill("linear-source-step_1-n","node:step_right");
        await Fill("linear-source-step_sum-right","node:step_1");
        That((await p.Eval(ChainInside("!$('linear-add-step_1').disabled&&!Array.from($('linear-source-step_left-n').options).some(o=>o.value==='node:step_sum')")))!.GetValue<bool>(),"Forward link or arbitrary eight-call limit");
        await Click("chain-save");
        await p.Wait(model+".info.revision===24&&"+ChainInside("!$('chain-editor')&&"+lineGraph+".saved.version===2"));
        spec=await Read();
        That(Frames(store).Last().Commit["WorkerOrigin"]==null&&JsonNode.DeepEquals(Fn(LineId)["calls"],Line(true))&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=oldLine["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Lost stable call or stale proposal");
        await EditLine();await Click("chain-undo");
        await p.Wait(model+".info.revision===25&&"+ChainInside("!$('chain-editor')&&"+lineGraph+".saved.version===3"));
        spec=await Read();
        That(JsonNode.DeepEquals(Fn(LineId)["calls"],Line(false))&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Linear Undo");
        var abi=Line(true);abi[0]!["parameters"]![1]!["name"]="z";abi[4]!["arguments"]!["echo"]!["input"]="z";
        await Change(LineId,25,abi);
        await Accept(await Change(LineId,25,Line(true),false),26);
        var arms=Both();var selected=Step(LineId);selected["port"]="true";
        selected["arguments"]=new JsonObject{["x"]=new JsonObject{["node"]="before"},["y"]=new JsonObject{["constant"]=-1}};
        arms[2]=selected;selected["cell"]="first";
        var latest=await Accept(await Change(ChainId,26,arms,false),27);
        That(Recipe(LineId)["cellOrder"]!.AsArray().Count==8&&Fn(LineId)["signature"].S()==lineSig&&
            JsonNode.DeepEquals(Fn(DuoId)["calls"],Duo("first"))&&Fn(ChainId)["signature"].S()==sig&&
            JsonNode.DeepEquals(controls,spec["controls"])&&(await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Linear caller or draft changed");
        Console.WriteLine("LINEAR MCP r23 seven cells, cancel dangling removal, insert and rewire r24, stale invalid, pair Undo r25, approved eight cells r26, true arm only r27");
        return latest;
    }
    static async Task CheckJoin(Page p,string source,string callee,string text,bool conditional=false)
    {
        string id=ChainId+"_Body",nodes=Page.State(id,"$graph")+".saved.graph.nodes";
        await p.Eval(ChainInside(Page.OpenAction(id)));
        string join=nodes+".find(n=>n.id==='join')";
        await p.Wait(ChainInside(Page.State(id,"node:result")+"?.saved.value==="+J(text)+"&&"+join+"?.feature==="+J(callee)+"&&"+join+".arguments.echo."+(conditional?"input":"node")+"==="+J(source)));
    }
}
