using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // A DOM click can succeed through a floating Review panel. Hit-test both
    // documents before sending real Chromium pointer events to the editor.
    static async Task FlowPointer(Page p,string selector,string label,bool context=false)
    {
        await p.Wait("!!("+selector+")");
        var pos=await p.Eval("((el)=>{"+"""
            el.scrollIntoView({block:'center',inline:'nearest',behavior:'instant'});
            const doc=el.ownerDocument,frame=doc.defaultView.frameElement,r=el.getBoundingClientRect();
            const x=r.left+r.width/2,y=r.top+r.height/2,f=frame.getBoundingClientRect();
            const px=f.left+frame.clientLeft+x,py=f.top+frame.clientTop+y;
            const inner=doc.elementFromPoint(x,y),outer=document.elementFromPoint(px,py);
            return {x:px,y:py,inner:el.contains(inner),outer:outer===frame,cover:outer?.id,inside:inner?.id};
            """+"})("+selector+")");
        Console.WriteLine("POINTER "+label+" "+pos!.ToJsonString());
        That(pos["inner"]!.GetValue<bool>()&&pos["outer"]!.GetValue<bool>(),"Control obscured: "+label);
        if(context)await p.PointerContextAt(pos["x"].D(),pos["y"].D());
        else await p.PointerClickAt(pos["x"].D(),pos["y"].D());
    }

    static async Task ReviewPanel(Page p,bool open)
    {
        const string panel="document.getElementById('mcp-panel').hidden";
        if((await p.Eval(panel))!.GetValue<bool>()==open)
            await p.Click(open?"document.getElementById('mcp-toggle')":"document.getElementById('mcp-panel-close')");
        await p.Wait((open?"!":"")+panel);
    }

    public Task LocalMcpBlocks()=>PanelScenario(true,editableInput:true,extraPacks:true,eventFlow:true,blocks:true);
    async Task EditBlocks(Page p,NativeMcpClient client,string scopeId,string store,string draft,Func<string,bool,Task> review)
    {
        const string projectId="shared",model="editors.get('shared')",flow="Blank.Panel::Twosteps",boost="Blank.Panel::Boost";
        var graph=Page.State(flow+"_Body","$graph");
        string Element(string id)=>ChainInside("document.getElementById("+J(id)+")");
        async Task<JsonNode> Read()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        JsonNode Plan(JsonNode data)=>data["compositions"]!.AsArray().Single(x=>x!["id"].S()==flow)!;
        var spec=await Read();
        That(spec["compose"]!["linear"]!["layout"].S().Contains("merge_"),"Missing structured contract");
        async Task Open(){
            var edit=ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_2')?.box.querySelector('[data-execution-step]')");
            await p.Wait(edit);await p.Click(edit);await p.Wait(Element("linear-fn-step_2"));
        }
        async Task Commit(int n,bool inverse=false){
            await FlowPointer(p,Element(inverse?"chain-undo":"chain-save"),"commit "+n);
            await p.Wait(model+".info.revision==="+n+"&&"+ChainInside("!$('chain-editor')&&"+graph+".saved.version==="+(n-7)));
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&Frames(store).Last().Commit["WorkerOrigin"]==null,"Not a direct pair");
        }
        async Task Pin(string id,string value)=>await p.Fill(Element(id),value);
        await ReviewPanel(p,false);
        await Open();
        await p.Click(Element("linear-repeat-step_1"));
        await Pin("linear-iteration-step_1","count");
        await Pin("linear-value-step_1-count","3");
        await Pin("linear-source-step_1-step","index:step_1");
        await Pin("linear-carry-step_1","amount");
        await p.Click(Element("linear-expand-loop-step_1"));
        await p.Wait(Element("linear-source-step_1-amount")+".value==='node:in_group_1.seed'&&"+
            Element("linear-source-step_1-step")+".value==='node:loop_group_1.item'&&"+
            Element("linear-source-step_2-amount")+".value==='node:group_1'&&"+
            Element("linear-value-group_1-count")+".value==='3'");
        await p.Click(Element("linear-add-step_1"));
        await Pin("linear-fn-step_3",boost);
        await Pin("linear-source-step_3-amount","node:step_1");
        await Pin("linear-source-step_3-step","constant");
        await Pin("linear-value-step_3-step","1");
        await p.Wait("!"+Element("chain-save")+".disabled");
        await p.Click(Element("linear-remove-group_1"));
        await p.Wait(ChainInside("!$('linear-fn-step_1')&&!$('linear-fn-step_3')&&$('chain-save').disabled"));
        await p.Click(ChainInside("document.querySelector('[data-restore-sequence]')"));
        await p.Wait(ChainInside("$('linear-fn-step_1')&&$('linear-fn-step_3')&&!$('chain-save').disabled"));
        Console.WriteLine("BLOCKS expanded single iteration and inserted a second call, retaining index, seed and consumer");
        await p.Click(Element("chain-cancel"));await p.Wait("!"+Element("chain-editor"));
        await Open();
        await p.Click(Element("linear-pair-step_1"));
        await p.Wait(Element("linear-ungroup-group_1"));await p.Click(Element("linear-ungroup-group_1"));
        await p.Click(Element("chain-cancel"));await p.Wait("!"+Element("chain-editor"));
        await Open();
        await FlowPointer(p,Element("linear-group-step_1"),"group");await FlowPointer(p,Element("linear-if-group_1"),"branch");
        await p.Click(Element("port-add-group_1-inputs"));
        await Pin("port-name-group_1-inputs-0","basevalue");
        await Pin("linear-source-group_1-inputs-0-value","input:amount");
        await Pin("linear-source-step_1-amount","node:in_group_1.basevalue");
        await p.Click(Element("port-add-group_1-outputs"));
        await Pin("port-name-group_1-outputs-0","gain");
        await Pin("linear-source-group_1-outputs-0-value","node:step_1");
        await p.Fill(Element("linear-fn-step_3"),FlipId);
        await p.Fill(Element("linear-source-step_3-prior"),"node:group_1.gain");
        foreach(var i in new[]{4,5}){
            await p.Fill(Element("linear-fn-step_"+i),boost);
            await p.Fill(Element("linear-source-step_"+i+"-amount"),"node:group_1");
            await p.Fill(Element("linear-source-step_"+i+"-step"),"constant");
            await p.Fill(Element("linear-value-step_"+i+"-step"),"0");
        }
        await p.Click(Element("port-add-step_3-outputs"));
        await Pin("port-name-step_3-outputs-0","points");
        await Pin("linear-source-step_3-outputs-0-yes","node:step_4");
        await Pin("linear-source-step_3-outputs-0-no","node:step_5");
        await p.Click(Element("port-add-step_3-outputs"));
        await Pin("port-name-step_3-outputs-1","ready");
        await Pin("port-type-step_3-outputs-1","bool");
        foreach(string arm in new[]{"yes","no"}){
            await Pin("linear-source-step_3-outputs-1-"+arm,"constant");
            await Pin("linear-value-step_3-outputs-1-"+arm,arm=="yes"?"true":"false");
        }
        await Pin("linear-source-step_2-amount","node:merge_step_3.points");
        await p.Wait(ChainInside("document.querySelector('[data-value-source=\"merge_step_3.points\"] button')"));
        await p.Click(LayoutElement("[data-value-source='merge_step_3.points'] span button"));
        await p.Wait(ChainInside("document.activeElement===$('linear-source-step_2-amount')"));
        await Pin("port-name-step_3-outputs-1","points");
        That((await p.Eval(Element("port-name-step_3-outputs-1")+".value")).S()=="ready","Duplicate name rewired a different output");
        await Pin("port-name-step_3-outputs-0","total");
        await p.Wait(Element("linear-source-step_2-amount")+".value==='node:merge_step_3.total'");
        await Pin("port-name-step_3-outputs-0","points");
        Console.WriteLine("PORTS direct group input, output, branch points and ready "+await p.Eval(ChainInside("$('chain-editor').querySelector('output')?.textContent")));
        That((await p.Eval(ChainInside("!$('chain-save').disabled&&!Array.from($('linear-source-step_2-amount').options).some(o=>o.value==='node:step_4')")))!.GetValue<bool>(),"Bad join choices");
        await p.Click(Element("linear-up-step_3"));
        That((await p.Eval(Element("chain-save")+".disabled"))!.GetValue<bool>(),"Broken order allowed");
        const string back="document.querySelector('[data-restore-sequence]')";
        await p.Click(ChainInside(back));
        await p.Click(Element("linear-remove-step_3"));await p.Click(ChainInside(back));
        await p.Click(ChainInside("document.querySelector('[data-redo-sequence]')"));
        That((await p.Eval(ChainInside("!$('linear-fn-step_4')&&$('chain-save').disabled")))!.GetValue<bool>(),"Redo failed");
        await p.Click(ChainInside(back));
        await FlowPointer(p,LayoutElement("[data-source-grip='merge_step_3.ready']"),"typed branch result");
        await FlowPointer(p,LayoutElement("[data-output-create-local]"),"new local after join");
        await p.Fill(LayoutElement("[data-output-local-name]"),"Branch ready");
        await p.KeyPress("Enter","Enter",13);
        await p.Wait(Element("linear-source-write_1-value")+"?.value==='node:merge_step_3.ready'&&"+
            Element("linear-type-var_1")+".value==='bool'&&"+Element("linear-initial-var_1")+".value==='false'");
        await p.Capture(Path.Combine(tools.Evidence,"output-branch.png"));
        await Commit(9);
        var saved=Plan(await Read());var calls=saved["calls"]!.DeepClone().AsArray();
        That(calls[0]!["layout"]![0]!["group"].S()=="group_1"&&calls[0]!["layout"]![1]!["guard"].S()=="step_3","Missing layout");
        Console.WriteLine("BLOCKS Home event composition: wrap, insert branch, move, delete, draft Undo/Redo, direct Save r9");
        await Open();await Commit(10,true);
        That(JsonNode.DeepEquals(Plan(await Read())["calls"],Plan(spec)["calls"]),"Incomplete undo");
        await Open();await Commit(11,true);
        That(JsonNode.DeepEquals(Plan(await Read())["calls"],calls),"Incomplete inverse");
        Task<JsonNode> Stage(JsonArray seq,int revision=11,bool error=true)=>client.Tool("workspace_stage_function",new{
            scopeId,projectId,site=literalRoot,name="Twosteps",function=flow,signature=saved["signature"].S(),revision,type="int",calls=seq},error);
        var block=calls[0]!["layout"]![1]!;
        block["yes"]=new JsonArray(new JsonObject{["guard"]="step_6",["yes"]=new JsonArray("step_7"),["no"]=new JsonArray("step_8")},"step_4");
        var guard=calls[1]!.DeepClone();guard["cell"]="step_6";guard["arguments"]!["prior"]=new JsonObject{["constant"]=-1};
        var yes=calls[2]!.DeepClone();yes["cell"]="step_7";yes["arguments"]!["step"]!["constant"]=50;
        var no=calls[2]!.DeepClone();no["cell"]="step_8";
        calls[2]!["arguments"]!["amount"]!["node"]="merge_step_6";
        calls.Insert(2,guard);calls.Insert(3,yes);calls.Insert(4,no);
        foreach(var bad in new[]{"step_1","step_7","step_2","merge_step_6","step_3"}){
            var invalid=calls.DeepClone().AsArray();invalid[6]!["arguments"]!["amount"]!["node"]=bad;await Stage(invalid);
        }
        var mismatch=calls.DeepClone().AsArray();mismatch[4]=calls[2]!.DeepClone();mismatch[4]!["cell"]="step_8";await Stage(mismatch);
        var deep=calls.DeepClone().AsArray();var leaf=new JsonArray("step_7");
        for(int i=0;i<15;i++)leaf=new JsonArray(new JsonObject{["group"]="group_n"+i,["children"]=leaf});
        deep[0]!["layout"]![1]!["yes"]![0]!["yes"]=leaf;await Stage(deep);
        var missing=calls.DeepClone().AsArray();missing[0]!["layout"]![1]!["no"]=new JsonArray();await Stage(missing);
        var duplicate=calls.DeepClone().AsArray();duplicate[0]!["layout"]![1]!["no"]![0]="step_4";await Stage(duplicate);
        var wrong=calls.DeepClone().AsArray();wrong[2]!["packVersion"]="2";await Stage(wrong);
        await Stage(calls,10);
        JsonObject Prior(string node)=>new(){["node"]=node};
        JsonObject Call(string id,string key,JsonObject bindings){
            var f=spec[id==SplitId?"outputFunctions":"functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
            return new(){["id"]=id,["signature"]=f["signature"].S(),["packVersion"]=f["packVersion"].S(),["cell"]=key,["arguments"]=bindings};
        }
        var tree=calls[0]!["layout"]!.AsArray();var group=tree[0]!;
        var child=new JsonArray("step_1");
        for(int i=0;i<4;i++)child=new JsonArray(new JsonObject{["group"]="group_n"+i,["children"]=child});
        group["children"]=child;group["outputs"]![0]!["value"]=Prior("group_n3");
        foreach(var (arm,cell,source,index) in new[]{("yes","step_9","step_4",6),("no","step_10","step_5",8)}){
            block[arm]!.AsArray().Add(cell);
            calls.Insert(index,Call(SplitId,cell,new(){["n"]=Prior(source),["delta"]=new JsonObject{["constant"]=1}}));
            block["outputs"]![0]![arm]=Prior(cell+".bonus");
            block["outputs"]![1]![arm]=Prior(cell+".active");
        }
        calls[9]!["arguments"]!["step"]!["constant"]=0;
        calls.Add(Call("Test.Numeric::Finish","step_11",new(){["n"]=Prior("step_2"),["ready"]=new JsonObject{["local"]="var_1"}}));
        tree.Add("step_11");
        // Both branch exits keep their int scalar and named ports after a bool write.
        foreach(var (arm,cell) in new[]{("yes","step_9"),("no","step_10")})
            block[arm]!.AsArray().Add(new JsonObject{["set"]="write_"+arm,["local"]="var_1",["value"]=Prior(cell+".active")});
        foreach(var key in new[]{"step_10.active","step_9.bonus","merge_step_3.ready"}){
            var invalid=calls.DeepClone().AsArray();
            invalid[0]!["layout"]![1]!["yes"]!.AsArray().Last()!["value"]=Prior(key);
            await Stage(invalid);
        }
        var noResult=calls.DeepClone().AsArray();
        noResult[0]!["layout"]![1]!["no"]=new JsonArray(new JsonObject{["set"]="write_only",["local"]="var_1",["value"]=new JsonObject{["constant"]=false}});
        await Stage(noResult);
        Console.WriteLine("PORTS arm tail stores, rejected sibling, wrong type, forward join and absent return");
        foreach(string bad in new[]{"step_9.active","step_10.bonus","step_9.missing","step_2"}){
            var invalid=calls.DeepClone().AsArray();invalid[0]!["layout"]![1]!["outputs"]![0]!["yes"]=Prior(bad);await Stage(invalid);
        }
        var absent=calls.DeepClone().AsArray();absent[0]!["layout"]![1]!["outputs"]![1]!.AsObject().Remove("no");await Stage(absent);
        Console.WriteLine("PORTS rejected missing arm, output type, name, sibling, forward reference");
        var task=(await Stage(calls,11,false))["task"].S();
        await ReviewPanel(p,true);
        await review(task,true);
        await p.Wait("document.querySelector('[data-review-sequence]')?.textContent.includes('합류 → merge_step_6')");
        await p.Wait("document.querySelector('[data-review-sequence]')?.textContent.includes('step_9.bonus')");
        await p.Click("document.getElementById('worker-approve')");await p.Wait(model+".info.revision===12");
        var final=Plan(await Read());
        That(JsonNode.DeepEquals(final["calls"],calls)&&final["execution"]!["edges"]!.AsArray().Count(e=>e!["port"].S()=="true")==2,"Lost nested edges");
        var split=final["cells"]!.AsArray().Single(x=>x!["id"].S()=="step_9")!;
        That(split["named"]![0]!["source"].S()=="step_9.bonus"&&split["named"]![1]!["type"].S()=="bool","Lost typed outputs");
        await ReviewPanel(p,false);
        await p.Fill(Element("catalog-search"),"step_8");
        await p.Click(ChainInside("[...document.querySelectorAll('#browse-list [data-finder-call]')].find(b=>b.dataset.finderCall==="+J(gainId)+"&&b.textContent.includes('step_8'))"));
        await p.Wait(ChainInside(graph+".row.blueprintUI.containers.get('node:step_8').box.dataset.selected==='true'"));
        That((await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Draft lost");
        var port=ChainInside(graph+".row.blueprintUI.containers.get('node:step_8').box.querySelector('[data-execution-step]')");
        await p.Wait(port+"?.textContent.includes('step_3 참 › step_6 거짓')");await p.Click(port);
        await p.Wait(Element("linear-source-step_3-outputs-1-no")+"?.value==='node:step_10.active'");
        await p.Wait(Element("linear-source-step_8-amount")+"?.value==='node:group_1'");
        await p.Click(Element("chain-cancel"));await p.Wait("!"+Element("chain-editor"));
        var declared=calls.DeepClone().AsArray();
        declared[0]!["exports"]=JsonNode.Parse("""[{"name":"points","type":"int","node":"merge_step_3.points"},{"name":"ready","type":"bool","node":"merge_step_3.ready"}]""");
        async Task<JsonNode> Offer(bool error)=>await client.Tool("workspace_stage_function",new{
            scopeId,projectId,site=literalRoot,name="Exposed",revision=12,type="int",calls=declared},error);
        declared[0]!["exports"]![0]!["node"]="step_9.bonus";await Offer(true);
        declared[0]!["exports"]![0]!["node"]="merge_step_3.points";
        // Author a typed write, using the same layout that is later inspected
        // by the owner. Hidden branch outputs cannot be smuggled into a local.
        That(spec["compose"]!["linear"]!["locals"].S().Contains("write_"),"Missing assignment contract");
        declared[0]!["locals"]!.AsArray().Add(JsonNode.Parse("""{"id":"var_extra","name":"추가","type":"int","initial":{"constant":1}}"""));
        var rows=declared[0]!["layout"]!.AsArray();
        var at=rows.IndexOf(rows.Single(n=>n is JsonValue&&n.S()=="step_2"));
        var write=new JsonObject{["set"]="write_delta",["local"]="var_extra",["value"]=Prior("step_9.bonus")};
        rows.Insert(at,write);
        declared.Single(n=>n!["cell"].S()=="step_2")!["arguments"]!["step"]=new JsonObject{["local"]="var_extra"};
        await Offer(true);
        write["value"]=new JsonObject{["constant"]=true};await Offer(true);
        write["value"]=new JsonObject{["constant"]=0};
        rows.Insert(at,write.DeepClone());await Offer(true);rows.RemoveAt(at);
        var offered=(await Offer(false))["task"].S();
        await ReviewPanel(p,true);
        await review(offered,true);
        await p.Wait("document.querySelector('[data-review-sequence]')?.textContent.includes('write_delta] 변수 저장 var_extra ← 0')");
        Console.WriteLine("LOCAL assignment rejected private source, wrong type and duplicate ID; owner inspected write_delta");
        await p.Click("document.getElementById('worker-reject')");
        await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(offered)+"&&x.rejected)");
        Console.WriteLine("PORTS MCP exact typed out keys, private arm export rejected, both joined exports proposed then declined");
        That(Frames(store).Count==12,"Inspecting nested pin created changes");
        Console.WriteLine("BLOCKS Home review outline, type and nesting checks, nested cell path and reopened input");
        Console.WriteLine("BLOCKS r10 Undo r11 inverse r12 approved nested MCP, bad scope/order/version/stale rejected, exact Finder step_8, private draft kept");
    }
}
