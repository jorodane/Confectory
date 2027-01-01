using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpExtraction()=>PanelScenario(true,editableInput:true,extraPacks:true,eventFlow:true,blocks:true,extractFlow:true);
    async Task ExtractFlow(Page p,NativeMcpClient client,string scopeId,string store,string draft,Func<string,bool,Task> review)
    {
        const string projectId="shared",model="editors.get('shared')",flow="Blank.Panel::Twosteps",published="Blank.Panel::Pairscore",other="Blank.Panel::Forward";
        string graph=Page.State(flow+"_Body","$graph");
        string El(string id)=>ChainInside("document.getElementById("+J(id)+")");
        string status=ChainInside("document.querySelector('#chain-editor > output')?.textContent");
        async Task<JsonNode> Catalog()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        async Task<JsonNode> Current()=> (await Catalog())["compositions"]!.AsArray().Single(x=>x!["id"].S()==flow)!;
        async Task Open(){
            await ReviewPanel(p,false);
            // A Home revision may arrive before the updated call buttons.
            await p.Wait(ChainInside("callFinder.body("+J(flow+"_Body")+")?.revision")+"==="+model+".info.revision");
            var edit=ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_2')?.box.querySelector('[data-execution-step]')");
            await p.Wait(edit);await p.Click(edit);await p.Wait(El("linear-fn-step_2"));
        }
        async Task Saved(int n){
            try{await p.Wait(model+".info.revision==="+n+"&&!"+El("chain-editor"),15);}
            catch{Console.WriteLine("EXTRACT save "+await p.Eval(status));throw;}
            That(Frames(store).Count==n,"Unexpected frame count");
        }
        async Task Commit(int n,bool inverse=false){
            await FlowPointer(p,El(inverse?"chain-undo":"chain-save"),"save extracted calls "+n);
            await Saved(n);
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&Frames(store).Last().Commit["WorkerOrigin"]==null,"Expected one owner recipe/graph pair");
        }
        async Task Approve(string task,int n){
            await ReviewPanel(p,true);await review(task,true);
            That(Frames(store).Count==n-1,"Premature helper write");
            await p.Click("document.getElementById('worker-approve')");await Saved(n);
            await ReviewPanel(p,false);
        }
        Task<JsonNode> Preview(string range,int rev,bool error=false)=>client.Tool("workspace_list",new{scopeId,projectId,wiring="extract-flow "+flow+" "+range,bindingRevision=rev},error);
        var before=await Current();
        await Preview("step_4 step_5",12,true);
        var preview=await Preview("step_4 step_9",12);
        Console.WriteLine("EXTRACT preview "+preview["contract"]);
        await Open();
        await FlowPointer(p,El("extract-step_4")+".querySelector('summary')","select range");
        await p.Fill(El("extract-end-step_4"),"step_9");
        await FlowPointer(p,El("extract-preview-step_4"),"extract branch");
        string name=ChainInside("document.querySelector('#chain-editor [aria-label=\"지역 함수 이름\"]')");
        try{await p.Wait(name,8);}catch{Console.WriteLine("EXTRACT issue "+await p.Eval(ChainInside("document.querySelector('#extract-step_4 [role=status]')?.textContent"))+" "+await p.Eval(status));throw;}
        await p.Fill(name,"Score");
        await p.Fill(El("linear-value-step_call1-step"),"1");
        await p.Capture(Path.Combine(tools.Evidence,"extraction.png"));
        Console.WriteLine("EXTRACT owner draft "+await p.Eval(status));
        await Commit(13);
        var first=await Current();
        var id=first["calls"]![0]!["localFunctions"]![0]!["id"].S();
        await Open();await Commit(14,true);
        That(JsonNode.DeepEquals(before["calls"],(await Current())["calls"]),"Grouped Undo lost an arm or output");
        await Open();await Commit(15,true);
        That(JsonNode.DeepEquals(first["calls"],(await Current())["calls"]),"Grouped redo lost definition");
        await Preview("step_5 step_10 "+id,13,true);
        var swap=await Preview("step_5 step_10 "+id,15);
        var next=swap["calls"]!.AsArray();
        var reused=next.Single(c=>c!["cell"].S()==swap["cell"].S())!;
        reused["arguments"]!["step"]!["constant"]=1;
        Task<JsonNode> Stage(JsonNode calls,int revision,bool error=false)=>client.Tool("workspace_stage_function",new{
            scopeId,projectId,site=literalRoot,name="Twosteps",function=flow,signature=before["signature"].S(),revision,type="int",calls},error);
        var invalid=next.DeepClone();
        invalid[0]!["layout"]![1]!["outputs"]![0]!["no"]=new JsonObject{["node"]="step_call1.bonus"};
        await Stage(invalid,15,true);
        await Approve((await Stage(next,15))["task"].S(),16);
        That((await Current())["localContracts"]![0]!["uses"]!.AsArray().Count==2,"Shared definition was split");
        Console.WriteLine("EXTRACT approved second arm, stale and opposite-arm output refused");
        await Open();
        await FlowPointer(p,El("publish-"+id)+".parentElement.querySelector('summary')","public copy");
        await p.Fill(El("publish-name-"+id),"Pairscore");
        await FlowPointer(p,El("publish-"+id),"save public copy");
        await Saved(17);
        var spec=await Catalog();
        var pub=spec["outputFunctions"]!.AsArray().Single(f=>f!["id"].S()==published)!;
        var boost=spec["functions"]!.AsArray().Single(f=>f!["id"].S()=="Blank.Panel::Boost")!;
        var body=JsonNode.Parse("""
        [{"cell":"step_a","id":"Blank.Panel::Pairscore","parameters":[{"name":"amount","type":"int"},{"name":"step","type":"int"}],
          "arguments":{"amount":{"input":"amount"},"step":{"input":"step"}},
          "exports":[{"name":"bonus","type":"int","node":"step_a.bonus"},{"name":"active","type":"bool","node":"step_a.active"}]},
         {"cell":"step_b","id":"Blank.Panel::Boost","arguments":{"amount":{"node":"step_a"},"step":{"constant":0}}}]
        """)!;
        body[0]!["signature"]=pub["signature"].S();body[1]!["signature"]=boost["signature"].S();
        // A local ending in a write must forward the same scalar and
        // both named pins. The first call runs for effects without a store.
        var localId=Guid.NewGuid().ToString("N");
        var inner=JsonNode.Parse("""
        [{"cell":"step_ignore","layout":["step_ignore","step_score",{"set":"write_last","local":"var_last","value":{"node":"step_score.active"}}],
          "locals":[{"id":"var_last","name":"Ready","type":"bool","initial":{"constant":false}}],
          "arguments":{"n":{"constant":37},"ready":{"constant":true}}},
         {"cell":"step_score","arguments":{"amount":{"input":"amount"},"step":{"input":"step"}}}]
        """)!;
        var effect=spec["functions"]!.AsArray().Single(f=>f!["id"].S()=="Test.Numeric::Finish")!;
        inner[0]!["id"]=effect["id"].S();inner[0]!["signature"]=effect["signature"].S();inner[0]!["packVersion"]=effect["packVersion"].S();
        inner[1]!["id"]=published;inner[1]!["signature"]=pub["signature"].S();
        body[0]!["localFunctions"]=new JsonArray(new JsonObject{["id"]=localId,["name"]="Forward score",
            ["feature"]=published,["signature"]=pub["signature"].S(),["calls"]=inner});
        body[0]!["localFunctionId"]=localId;
        var offer=await client.Tool("workspace_stage_function",new{scopeId,projectId,site=literalRoot,name="Forward",type="int",revision=17,calls=body});
        await Approve(offer["task"].S(),18);
        var forward=(await Catalog())["compositions"]!.AsArray().Single(x=>x!["id"].S()==other)!;
        var projected=forward["cells"]!.AsArray().Single(x=>x!["id"].S()=="step_a")!;
        That(projected["output"].S()=="int"&&projected["named"]!.AsArray().Count==2&&
            projected["function"].S()==published,"Local exit hid the anchored call ABI");
        Console.WriteLine("EXTRACT local terminal bool store retained int return and two named outputs");
        await Open();
        await p.Fill(El("linear-fn-step_call2"),other);
        await p.Wait(El("linear-value-step_call2-step")+".value==='1'&&"+El("linear-source-step_call2-amount")+".value==='node:group_1'");
        await FlowPointer(p,El("forward-"+id)+".parentElement.querySelector('summary')","share public body");
        await p.Fill(El("forward-name-"+id),published);
        await FlowPointer(p,El("forward-"+id),"preserve local pins");
        await Commit(19);
        var shared=(await Current())["calls"]![0]!["localFunctions"]![0]!;
        That(shared["id"].S()==id&&shared["calls"]!.AsArray().Single()!["id"].S()==published,
            "Local forwarding lost identity or published reference");
        That((await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Independent draft lost");
        Console.WriteLine("EXTRACT true via local → Pairscore, false via Forward → Pairscore, typed arguments and two named outputs retained");
    }
}
