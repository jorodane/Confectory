using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpPaced()=>PanelScenario(true,editableInput:true,paced:true);
    async Task<int> AuthorPaced(Page p,NativeMcpClient client,string scopeId,string store,Func<string,bool,Task> review)
    {
        const string projectId="shared",model="editors.get('shared')",timing="Confectory.Timing::DelayValue",flow="Blank.Panel::Paced";
        async Task<JsonNode> Read()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        JsonNode Function(JsonNode spec,string id)=>spec["outputFunctions"]!.AsArray().SingleOrDefault(f=>f!["id"].S()==id)
            ??throw new InvalidOperationException("Missing public function "+id+" "+spec["outputFunctions"]);
        var provider=Function(await Read(),timing);
        JsonNode Step(int i,string source,object add)=>Parse(J(new{cell="step_"+i,id=timing,signature=provider["signature"].S(),
            packVersion=provider["packVersion"].S(),frameContract=provider["frame"]!["contract"].S(),
            arguments=new{amount=new{binary=new{@operator="+",operands=new object[]{new{node=source},add}}},milliseconds=new{constant=60}}}));
        var calls=new JsonArray(Step(1,"in_group_1.seed",new{node="loop_group_1.item"}),Step(2,"step_1",new{constant=1}));
        calls[0]!["parameters"]=Parse(J(new[]{new{name="start",type="int"},new{name="gap",type="int"}}));
        calls[0]!["layout"]=Parse(J(new[]{new{group="group_1",children=new[]{"step_1","step_2"},
            inputs=new[]{new{name="seed",type="int",value=new{input="start"}}},
            loop=new{count=new{constant=2},carry="seed",intervalMilliseconds=new{input="gap"}}}}));
        calls[0]!["locals"]=Parse(J(new[]{new{id="var_last",name="Last",type="int",initial=new{constant=0}}}));
        calls[0]!["layout"]!.AsArray().Add(Parse(J(new{set="write_last",local="var_last",value=new{node="group_1"}})));
        Task<JsonNode> Stage(JsonNode steps,bool fail)=>client.Tool("workspace_stage_function",
            new{scopeId,projectId,site=literalRoot,revision=1,name="Paced",type="int",calls=steps},fail);
        var bad=calls.DeepClone();bad[0]!["layout"]![0]!["loop"]!["intervalMilliseconds"]=new JsonObject{["constant"]=-1};
        await Stage(bad,true);
        var stale=calls.DeepClone();stale[1]!["frameContract"]="stale";await Stage(stale,true);
        var proposed=await Stage(calls,false);
        await review(proposed["task"].S(),true);That(Frames(store).Count==1,"Unapproved timing changes");
        await p.Click("document.querySelector('#worker-approve')");await p.Wait(model+".info.revision===2");
        var fn=Function(await Read(),flow);
        That(fn["frame"]!["intervalInputs"]!.AsArray().Single().S()=="gap","Missing public interval");
        Console.WriteLine("PACED two approved async calls, scoped counter, public gap");
        await ReviewPanel(p,false);
        string Item(string id)=>LayoutElement("#"+id);
        string graph=Page.State(flow+"_Body","$graph");
        await p.Eval(ChainInside(Page.OpenAction(flow+"_Body")));
        async Task Open(){
            // A Home revision may arrive before the updated call buttons.
            await p.Wait(ChainInside("callFinder.body("+J(flow+"_Body")+")?.revision")+"==="+model+".info.revision");
            var edit=ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_2')?.box.querySelector('[data-execution-step]')");
            await p.Wait(edit);await p.Click(edit);
            await p.Wait(Item("linear-gap-source-group_1")+"?.value==='gap'");
        }
        await Open();
        await p.Fill(Item("linear-gap-source-group_1"),"");
        await p.Wait(Item("chain-save")+".disabled&&"+LayoutElement("#chain-editor output")+".textContent.includes('간격 입력')");
        await p.Fill(Item("linear-gap-source-group_1"),"gap");
        await p.Fill(Item("linear-source-group_1-inputs-0-value"),"constant");
        await p.Fill(Item("linear-value-group_1-inputs-0-value"),"2");
        await p.Fill(Item("linear-value-step_2-milliseconds"),"100");
        await p.Click(LayoutElement("[data-keep-flow]"));await p.Wait("!"+Item("chain-editor"));
        That(Frames(store).Count==2,"Private draft escaped to journal");
        await Open();
        await p.Fill(Item("linear-value-group_1-count"),"3");
        await p.Fill(Item("linear-value-step_2-milliseconds"),"90");
        await p.Capture(Path.Combine(tools.Evidence,"paced-editor.png"));
        await FlowPointer(p,Item("chain-save"),"timed group");
        await p.Wait(model+".info.revision===3&&!"+Item("chain-editor"));
        calls[0]!["layout"]![0]!["loop"]!["count"]!["constant"]=3;
        calls[1]!["arguments"]!["milliseconds"]!["constant"]=90;
        await Open();
        var conflict=LayoutElement("[data-flow-conflict]");
        await p.Wait(conflict);
        That((await p.Eval(ChainInside("document.querySelectorAll('[data-flow-conflict]').length===1&&document.querySelector('[data-flow-conflict]').dataset.flowConflict.includes('milliseconds')")))!.GetValue<bool>(),"Wrong conflict boundary");
        await p.Click(LayoutElement("[data-flow-choice]"));await p.Click(LayoutElement("[data-save-flows]"));
        await p.Wait(LayoutElement("#chain-editor output")+".textContent.includes('선택')");
        That(Frames(store).Count==3,"Unresolved edit escaped to journal");
        await p.Fill(conflict,"mine");
        await FlowPointer(p,LayoutElement("[data-save-flows]"),"resolve timed draft");
        await p.Wait(model+".info.revision===4&&!"+Item("chain-editor"));
        async Task<JsonNode> Saved()=>(await Read())["compositions"]!.AsArray().Single(x=>x!["id"].S()==flow)!["calls"]!;
        var merged=calls.DeepClone();merged[0]!["layout"]![0]!["inputs"]![0]!["value"]=new JsonObject{["constant"]=2};
        merged[1]!["arguments"]!["milliseconds"]!["constant"]=100;
        That(JsonNode.DeepEquals(await Saved(),merged),"Lost an independent change or conflict choice");
        await Open();await FlowPointer(p,Item("chain-undo"),"timed group undo");
        await p.Wait(model+".info.revision===5&&!"+Item("chain-editor"));
        That(JsonNode.DeepEquals(await Saved(),calls)&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Wrong timed group Undo");
        Console.WriteLine("PACED count and seed merged, one overlap resolved, one Undo restored both calls");
        // Start from a real synchronous public function, not a synthetic
        // await instruction. The clock and both calculations use pack pins.
        const string carry="Blank.Panel::Carry",offset="Confectory.IntegerOffset::Apply";
        var add=(await Read())["functions"]!.AsArray().Single(x=>x!["id"].S()==offset)!;
        That(add["frameSafe"]!.GetValue<bool>(),"Unmarked frame calculation");
        JsonNode Add(int i,object source,int amount)=>Parse(J(new{cell="step_"+i,id=offset,
            signature=add["signature"].S(),packVersion=add["packVersion"].S(),
            arguments=new{amount=source,step=new{constant=amount}}}));
        var sync=new JsonArray(Add(1,new{input="amount"},0),Add(2,new{node="step_1"},10));
        sync[0]!["parameters"]=Parse(J(new[]{new{name="amount",type="int"},new{name="milliseconds",type="int"}}));
        sync[0]!["exports"]=Parse(J(new[]{new{name="echo",type="int",node="step_1"}}));
        async Task Accept(JsonNode offer,int revision){
            await ReviewPanel(p,true);await review(offer["task"].S(),true);
            That(Frames(store).Count==revision-1,"Unapproved async edit");
            await p.Click("document.querySelector('#worker-approve')");await p.Wait(model+".info.revision==="+revision);
            await ReviewPanel(p,false);
        }
        await Accept(await client.Tool("workspace_stage_function",new{scopeId,projectId,site=literalRoot,revision=5,
            name="Carry",type="int",calls=sync}),6);
        string body=Page.State(carry+"_Body","$graph");
        await p.Eval(ChainInside(Page.OpenAction(carry+"_Body")));
        async Task EditCarry(){
            await p.Wait(ChainInside("callFinder.body("+J(carry+"_Body")+")?.revision")+"==="+model+".info.revision");
            var edit=ChainInside(body+"?.row.blueprintUI?.containers.get('node:step_1')?.box.querySelector('[data-execution-step]')");
            await p.Wait(edit);await p.Click(edit);await p.Wait(Item("linear-async"));
        }
        async Task SaveCarry(int revision,bool undo){
            await FlowPointer(p,Item(undo?"chain-undo":"chain-save"),"async commit "+revision);
            await p.Wait(model+".info.revision==="+revision+"&&!"+Item("chain-editor"));
            var receipt=Frames(store).Last().Commit;
            That(receipt["Changes"]!.AsArray().Count==2&&receipt["WorkerOrigin"]==null,"Not a direct graph pair");
        }
        await EditCarry();
        await FlowPointer(p,Item("linear-async"),"function async");
        await FlowPointer(p,Item("linear-add-step_1"),"insert wait");
        const string picker="[data-function-picker=linear-fn-step_3]";
        await FlowPointer(p,LayoutElement(picker+" summary"),"find provider");
        await p.Fill(LayoutElement(picker+" [data-function-query]"),"대기");
        await FlowPointer(p,LayoutElement(picker+" [data-call-choice='"+timing+"']"),"wait");
        await p.Fill(Item("linear-source-step_3-amount"),"node:step_1");
        await p.Fill(Item("linear-source-step_3-milliseconds"),"input:milliseconds");
        await p.Fill(Item("linear-source-step_2-amount"),"node:step_3");
        await FlowPointer(p,Item("linear-async"),"disable with live wait");
        await p.Wait(Item("linear-async")+".checked&&"+LayoutElement("#chain-editor output")+".textContent.includes('제거')");
        await p.Capture(Path.Combine(tools.Evidence,"paced-switch.png"));
        await SaveCarry(7,false);
        var delayed=Function(await Read(),carry);
        That(delayed["calls"]![0]!["async"]!.GetValue<bool>()&&delayed["frame"]!["mode"].S()=="cooperative","Missing public execution mode");
        await EditCarry();await SaveCarry(8,true);
        That(JsonNode.DeepEquals(Function(await Read(),carry)["calls"],sync),"Conversion Undo lost synchronous body");
        await EditCarry();await SaveCarry(9,true);
        That(JsonNode.DeepEquals(Function(await Read(),carry),delayed),"Conversion Redo lost frame ABI");
        // Read the named result, deliberately different from the return.
        var nested=calls.DeepClone();
        // A new named out changes the occurrence contract. Replace the
        // occurrence and its consumers together, never mutate a pinned pin.
        nested[0]!["cell"]="step_read";
        nested[0]!["layout"]![0]!["children"]![0]="step_read";
        nested[0]!["id"]=carry;nested[0]!["signature"]=delayed["signature"]!.DeepClone();
        nested[0]!.AsObject().Remove("packVersion");
        nested[0]!["arguments"]!["milliseconds"]!["constant"]=400;
        nested[1]!["arguments"]!["amount"]!["binary"]!["operands"]![0]!["node"]="step_read.echo";
        Task<JsonNode> Rewire(bool fail)=>client.Tool("workspace_stage_function",new{scopeId,projectId,site=literalRoot,
            name="Paced",function=flow,signature=fn["signature"].S(),revision=9,type="int",calls=nested},fail);
        await Rewire(true);
        nested[0]!["frameContract"]=delayed["frame"]!["contract"]!.DeepClone();
        await Accept(await Rewire(false),10);
        await client.Tool("workspace_stage_function",new{scopeId,projectId,site=literalRoot,name="Carry",
            function=carry,signature=delayed["signature"].S(),revision=10,type="int",calls=sync},true);
        That(JsonNode.DeepEquals(await Saved(),nested),"Incorrect nested frame binding");
        Console.WriteLine("PACED async switch, named output, direct Undo/Redo, stale ABI rejected, approved nested call pinned");
        await OpenInputButton(p,2);
        await p.Fill(Item("widget-call-function"),flow);
        await p.Fill(LayoutElement("[data-call-input=start]"),literalRoot);
        await p.Fill(LayoutElement("[data-call-input=gap]"),"literal");
        var gap=LayoutElement("[data-call-literal=gap]");
        await p.Fill(gap,"-1");await p.Click(Item("widget-call-apply"));
        await p.Wait(LayoutElement("#widget-call-editor output")+".textContent.includes('0')");
        await p.Fill(gap,"600");await p.Fill(Item("widget-call-result"),literalRoot);
        await p.Click(Item("widget-call-interrupt"));await p.Click(Item("widget-call-apply"));
        await p.Wait(ChainInside("layoutDirty().length===1&&!$('layout-save').disabled"));
        await p.Click(Item("layout-save"));await p.Wait(model+".info.revision===11");
        var binding=(await Read())["controls"]!.AsArray().Single(x=>x!["id"].S()==gainId)!["binding"]!;
        That(binding["cancelOnRepeat"]!.GetValue<bool>()&&binding["frameContract"].S()==fn["frame"]!["contract"].S(),"Wrong timed binding");
        Console.WriteLine("PACED cooperative button linked after owner Save");
        return 11;
    }

    async Task PlayPaced(Page game,Func<int,int,Task> state)
    {
        string label="Array.from(canvas.getContext('2d').getImageData(16,85,448,75).data).reduce((a,b)=>a+b,0)";
        var idle=await game.Eval(label);
        await game.KeyPress("Enter","Enter",13);
        await game.Wait("job.frame.inputAck===1&&"+label+"!=="+J(idle));
        await game.Capture(Path.Combine(tools.Evidence,"paced-running.png"));
        await game.KeyPress("Enter","Enter",13);await state(2,0);
        await game.Wait(label+"==="+J(idle));
        await Task.Delay(1750);await state(2,0);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        await game.KeyPress("Enter","Enter",13);await state(3,6);
        That(timer.ElapsedMilliseconds>=2550,"Missing cooperative calls or gap");
        await game.KeyPress("Enter","Enter",13);await state(4,12);
        Console.WriteLine("PACED canceled with no write, then 0 -> 6 -> 12 via isolated Play");
        // A different real key must be acknowledged while the call is still
        // pending, then consumed in FIFO order after it completes.
        var resting=await game.Eval(label);
        await game.KeyPress("Enter","Enter",13);
        await game.Wait("job.frame.inputAck===5&&"+label+"!=="+J(resting));
        await game.KeyPress(" ","Space",32);
        await state(6,12);
        await state(6,0);
        Console.WriteLine("PACED queued Space while waiting, acknowledged at 12 and applied reset after completion");
    }
}
