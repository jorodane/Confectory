using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string MultiId="Blank.Panel::Distribute",CheckId="Test.Numeric::Check";
    public Task LocalMcpMulti()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,outputs:true,multi:true);
    static void CheckPack(string source)
    {
        string dir=Path.Combine(source,"packs","Numeric"),manifest=Path.Combine(dir,"pack.cpack");
        var text=File.ReadAllText(manifest);
        HostTools.WriteFixtureText(manifest,text.Insert(text.LastIndexOf('}'),
            "element Check function \"Check.celem\"; element Compare implementation \"Compare.celem\"; "));
        Write(dir,"Check.celem","function Test.Numeric::Check (int n) -> bool { provide Test.Numeric::Check with Test.Numeric::Compare; }");
        Write(dir,"Compare.celem","implementation Test.Numeric::Compare for Test.Numeric::Check (int n) -> bool { body common \"Compare.csbody\"; }");
        Write(dir,"Compare.csbody","""
            System.Console.WriteLine("Check "+n);
            if(n==8)throw new System.InvalidOperationException("Deliberate check failure");
            return n<5;
            """);
    }

    // Independent of the UI handlers: both endpoints have to be visible
    // through Home, and the browser must actually deliver the drag.
    static async Task FlowDrag(Page p,string a,string b)
    {
        var result=await p.Eval(ChainInside("(()=>{const a=document.querySelector("+J(a)+"),b=document.querySelector("+J(b)+");"+"""
            if(!a||!b)throw Error("Missing drag endpoint");
            for(const el of [a,b])el.scrollIntoView({block:'center',behavior:'instant'});
            const frame=window.frameElement,offset=frame.getBoundingClientRect();
            return [a,b].map(el=>{
              const r=el.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;
              const px=offset.x+x+frame.clientLeft,py=offset.y+y+frame.clientTop;
              if(!el.contains(document.elementFromPoint(x,y))||parent.document.elementFromPoint(px,py)!==frame)
                throw Error("Drag endpoint covered "+el.outerHTML.slice(0,140)+" "+[px,py,innerWidth,innerHeight]);
              return [px,py];
            });
            """+"})()"));
        var xy=result!.AsArray();
        double x=xy[0]![0].D(),y=xy[0]![1].D(),endX=xy[1]![0].D(),endY=xy[1]![1].D();
        await p.MouseContact(x,y,true);
        await p.MoveHeld((endX+x)/2,(endY+y)/2);
        await p.MoveHeld(endX,endY);
        await p.MouseContact(endX,endY,false);
        Console.WriteLine("DRAG "+a+" -> "+b+" "+xy.ToJsonString());
    }

    async Task ReviewMulti(NativeMcpClient client,Page p,string scopeId,string store,Func<string,int,Task> accept,string draft,Func<string,Task>? created)
    {
        const string projectId="shared",model="editors.get('shared')",site="Blank.Panel::Widget__Board",left=site+"__Left",
            tool="workspace_stage_function";
        async Task<JsonNode> Read()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Read();
        JsonNode Btn()=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==left)!;
        JsonNode Multi()=>spec["outputFunctions"]!.AsArray().Single(x=>x!["id"].S()==MultiId)!;
        JsonArray Plan(int delta=5){
            JsonObject Call(string id,string cell,string args){
                var f=spec["functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
                var item=new JsonObject{["id"]=id,["cell"]=cell,["arguments"]=JsonNode.Parse(args),["signature"]=f["signature"].S()};
                if(f["packVersion"]!=null)item["packVersion"]=f["packVersion"].S();
                return item;
            }
            var first=Call(MathId,"step_bonus","""{"n":{"input":"n"},"delta":{"constant":0}}""");
            first["arguments"]!["delta"]!["constant"]=delta;
            first["parameters"]=JsonNode.Parse("""[{"name":"n","type":"int"},{"name":"delta","type":"int"}]""");
            first["layout"]=JsonNode.Parse("""
                ["step_bonus",{"guard":"step_gate","yes":[{"repeat":"step_log","count":2},{"group":"group_trace","inputs":[{"name":"sum","type":"int","value":{"node":"step_bonus"}},{"name":"prev","type":"int","value":{"constant":0}},{"name":"lag","type":"int","value":{"node":"step_bonus"}}],"loop":{"items":{"constant":[3,6,3]},"itemType":"int","carry":"sum"},"children":[{"guard":"step_trace","yes":[{"group":"group_inner","inputs":[{"name":"total","type":"int","value":{"node":"in_group_trace.sum"}}],"loop":{"items":{"constant":[0]},"itemType":"int","carry":"total"},"children":["step_plus","step_echo"]}],"no":["step_minus"]}],"outputs":[{"name":"mirror","type":"int","carry":"prev","value":{"node":"in_group_trace.lag"}},{"name":"prior","type":"int","carry":"lag","value":{"node":"in_group_trace.prev"}}]},{"repeat":"step_yes","items":{"constant":[-4,5,-4]},"itemType":"int","carry":"n"}],"no":[{"repeat":"step_skip","count":0},"step_no",{"repeat":"step_empty","items":{"constant":[]},"itemType":"int","carry":"n"}],"outputs":[
                    {"name":"number","type":"int","yes":{"node":"group_trace.mirror"},"no":{"node":"step_empty"}},
                    {"name":"flag","type":"bool","yes":{"constant":true},"no":{"constant":false}}]},"step_end"]
                """);
            first["exports"]=JsonNode.Parse("""[{"name":"bonus","type":"int","node":"merge_step_gate.number"},{"name":"active","type":"bool","node":"merge_step_gate.flag"}]""");
            const string arm="""{"n":{"node":"step_bonus"},"delta":{"constant":-1}}""";
            return new(first,Call(CheckId,"step_gate","""{"n":{"input":"n"}}"""),
                Call(CheckId,"step_log","""{"n":{"index":"step_log"}}"""),Call(CheckId,"step_trace","""{"n":{"node":"loop_group_trace.item"}}"""),
                Call(MathId,"step_plus","""{"n":{"node":"in_group_inner.total"},"delta":{"node":"loop_group_inner.item"}}"""),
                Call(MathId,"step_echo","""{"n":{"node":"step_plus"},"delta":{"constant":-1}}"""),
                Call(MathId,"step_minus","""{"n":{"node":"in_group_trace.sum"},"delta":{"constant":-3}}"""),
                Call(MathId,"step_yes","""{"n":{"node":"group_trace"},"delta":{"item":"step_yes"}}"""),
                Call(CheckId,"step_skip","""{"n":{"index":"step_skip"}}"""),Call(MathId,"step_no",arm),
                Call(MathId,"step_empty","""{"n":{"node":"step_no"},"delta":{"item":"step_empty"}}"""),
                Call(MathId,"step_end","""{"n":{"node":"merge_step_gate.number"},"delta":{"input":"delta"}}"""));
        }
        Task<JsonNode> New(JsonArray calls,bool error=true)=>client.Tool(tool,new{scopeId,projectId,site,revision=23,name="Distribute",type="int",calls},error);
        foreach(var bad in new[]{"step_missing","step_gate","outer/step_bonus","result",""}){
            var x=Plan();x[0]!["exports"]![0]!["node"]=bad;await New(x);
        }
        foreach(var name in new[]{"n","active","calls","class"}){
            var x=Plan();x[0]!["exports"]![0]!["name"]=name;await New(x);
        }
        var wrong=Plan();wrong[0]!["exports"]![1]!["node"]="step_yes";await New(wrong);
        wrong=Plan();wrong[0]!["arguments"]!["n"]!["input"]="bonus";await New(wrong);
        wrong=Plan();wrong[0]!["exports"]!.AsArray().Add(JsonNode.Parse("""{"name":"third","type":"int","node":"step_end"}"""));await New(wrong);
        foreach(int count in new[]{-1,255,256}){
            wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![0]!["count"]=count;await New(wrong);
        }
        wrong=Plan();wrong[2]!["arguments"]!["n"]!["index"]="step_skip";await New(wrong);
        wrong=Plan();wrong[3]!["arguments"]!["n"]=JsonNode.Parse("""{"index":"step_log"}""");await New(wrong);
        wrong=Plan();wrong[0]!["layout"]![1]!["outputs"]![1]!["yes"]=JsonNode.Parse("""{"node":"step_log"}""");await New(wrong);
        foreach(var value in new[]{"[1,true]","[0.5]","[null]","[2147483648]","["+string.Join(",",Enumerable.Repeat("0",129))+"]"}){
            wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![1]!["loop"]!["items"]!["constant"]=JsonNode.Parse(value);await New(wrong);
        }
        wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![2]!["carry"]="delta";await New(wrong);
        wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![0]!["count"]=JsonNode.Parse("""{"node":"step_no"}""");await New(wrong);
        wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![0]!["count"]=JsonNode.Parse("""{"node":"step_gate"}""");await New(wrong);
        wrong=Plan();wrong[0]!["layout"]![1]!["no"]![2]!.AsObject().Remove("carry");await New(wrong);
        wrong=Plan();wrong[0]!["layout"]![1]!["no"]![2]!["items"]=JsonNode.Parse("""{"input":"n"}""");await New(wrong);
        foreach(var invalid in new[]{"step_plus","in_group_trace.sum","loop_group_trace.item"}){
            wrong=Plan();wrong[7]!["arguments"]!["n"]!["node"]=invalid;await New(wrong);
        }
        wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![1]!["loop"]!["carry"]="other";await New(wrong);
        wrong=Plan();wrong[5]!["arguments"]!["n"]!["node"]="step_minus";await New(wrong);
        foreach(var invalid in new[]{"sum","lag","absent"}){
            wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![1]!["outputs"]![0]!["carry"]=invalid;await New(wrong);
        }
        foreach(var invalid in new[]{"step_plus","group_inner","loop_group_inner.item","in_group_inner.total"}){
            wrong=Plan();wrong[0]!["layout"]![1]!["yes"]![1]!["outputs"]![0]!["value"]!["node"]=invalid;await New(wrong);
        }
        That(Frames(store).Count==23,"Invalid export changed revision");
        var published=(await New(Plan(),false))["task"].S();
        await accept(published,24);
        if(created!=null)await created(published);
        spec=await Read();
        var signature=Multi()["signature"].S();
        That(Multi()["origin"].S()=="project"&&Multi()["outputs"]!.AsArray().Count==2&&
            !spec["functions"]!.AsArray().Any(x=>x!["id"].S()==MultiId)&&JsonNode.DeepEquals(Multi()["calls"],Plan()),"Multi discovery");
        var binding=Btn()["binding"]!.DeepClone().AsObject();
        binding.Remove("packVersion");binding["$ref"]=MultiId;binding["signature"]=signature;
        binding["arguments"]![1]!["literal"]=-5;
        const string other="Blank.Panel::Widget__More__Left",relayId="Blank.Panel::Relay";
        JsonNode Other()=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==other)!;
        var relay=JsonNode.Parse("""
            [{"cell":"step_source","parameters":[{"name":"n","type":"int"},{"name":"delta","type":"int"}],
              "arguments":{"n":{"input":"n"},"delta":{"input":"delta"}}},
             {"cell":"step_sink","arguments":{"n":{"node":"step_source.bonus"},"delta":{"input":"delta"}}}]
            """)!.AsArray();
        relay[0]!["id"]=MultiId;relay[0]!["signature"]=signature;
        var math=spec["functions"]!.AsArray().Single(x=>x!["id"].S()==MathId)!;
        foreach(var field in new[]{"id","signature","packVersion"})relay[1]![field]=math[field]!.DeepClone();
        Task<JsonNode> CreateRelay(bool error)=>client.Tool(tool,new{scopeId,projectId,site,revision=24,name="Relay",type="int",calls=relay},error);
        relay[1]!["arguments"]!["n"]!["node"]="step_source.active";await CreateRelay(true);
        relay[1]!["arguments"]!["n"]!["node"]="step_source.bonus";
        await accept((await CreateRelay(false))["task"].S(),25);
        spec=await Read();
        var secondEvent=Other()["binding"]!.DeepClone().AsObject();
        secondEvent.Remove("packVersion");secondEvent["$ref"]=relayId;
        secondEvent["signature"]=spec["functions"]!.AsArray().Single(x=>x!["id"].S()==relayId)!["signature"].S();
        secondEvent["arguments"]![1]!["literal"]=-3;
        Task<JsonNode> Wire(JsonObject value,bool error)=>client.Tool("workspace_stage",new{scopeId,projectId,revision=25,
            changes=new[]{new{id=other,field="Action",version=Other()["version"].I(),value=secondEvent},
                new{id=left,field="Action",version=Btn()["version"].I(),value}}},error);
        var badWire=binding.DeepClone().AsObject();badWire.Remove("outputs");await Wire(badWire,true);
        badWire=binding.DeepClone().AsObject();badWire["outputs"]![0]!["name"]="active";await Wire(badWire,true);
        That(Frames(store).Count==25,"Partial two-screen update");
        await accept((await Wire(binding,false))["task"].S(),26);
        spec=await Read();
        Task<JsonNode> Edit(int revision,JsonArray calls,bool error=true)=>client.Tool(tool,new{scopeId,projectId,site,revision,name="Distribute",function=MultiId,signature,type="int",calls},error);
        var abi=Plan(6);abi[0]!["exports"]![0]!["name"]="changed";await Edit(26,abi);
        abi=Plan(6);abi[0]!["exports"]![0]!["type"]="bool";abi[0]!["exports"]![0]!["node"]="merge_step_gate.flag";await Edit(26,abi);
        abi=Plan(6);var pins=abi[0]!["exports"]!.AsArray();var pin=pins[0];pins.RemoveAt(0);pins.Add(pin);await Edit(26,abi);
        abi=Plan(6);abi[0]!["exports"]!.AsArray().RemoveAt(1);await Edit(26,abi);
        var stale=(await Edit(26,Plan(6),false))["task"].S();
        Console.WriteLine("JOINED r24 public named outputs, r25 Relay typed ordinary call, r26 two-screen bind, ABI name/type/order/removal refused");
        string graph=Page.State(MultiId+"_Body","$graph");
        var plan=spec["compositions"]!.AsArray().Single(x=>x!["id"].S()==MultiId)!;
        var flow=plan["execution"]!;
        That(flow["entry"].S()=="step_bonus"&&flow["edges"]!.AsArray().Any(e=>e!["from"].S()=="step_bonus"&&
            e["to"].S()=="step_gate"&&e["port"].S()=="next")&&plan["uses"]![0]!["button"].S()==left,"Missing execution contract");
        That(plan["cells"]!.AsArray().Count(x=>x!["function"].S()==CheckId)==4&&
            plan["cells"]!.AsArray().All(x=>x!["id"].S()!="step_skip"),"Wrong lowered count");
        Console.WriteLine("COUNT two checks inside true arm, zero skipped on false, scope/oversize/negative refused");
        var fold=plan["cells"]!.AsArray().Single(c=>c!["id"].S()=="step_yes")!["iteration"]!;
        That(fold["carry"].S()=="n"&&fold["items"]!["constant"]!.AsArray().Count==3,"Missing iteration");
        Console.WriteLine("COUNT array ordered duplicates, typed seed, empty path and malformed source refusals");
        var consumer=plan["callers"]!.AsArray().Single()!;
        That(consumer["function"].S()==relayId&&consumer["consumers"]![0]!["source"].S()=="bonus"&&
            consumer["consumers"]![0]!["cell"].S()=="step_sink"&&plan["uses"]![0]!["destinations"]![1]!["state"].S()==FlagId,"Impact missing");
        string Element(string id)=>ChainInside("document.getElementById("+J(id)+")");
        string Event(string css)=>ChainInside(Page.State(left,"Action")+"?.section.querySelector("+J(css)+")");
        string Cell(string key,string selector)=>ChainInside(graph+"?.row.blueprintUI?.containers.get("+J("node:"+key)+")?.box.querySelector("+J(selector)+")");
        await p.Eval(ChainInside(Page.OpenAction(left)));
        var jump=Event("[data-execution-body]");
        await p.Wait(jump+"?.dataset.executionBody==="+J(plan["body"].S()));
        await p.Click(ChainInside(Page.State(left,"Action")+".row.menu"));
        var seed=LayoutElement("#window-popup [data-sequence-from]");
        await p.Click(seed);
        await p.Wait(Element("linear-output-node-0")+"?.value==='step_1.bonus'&&"+Element("linear-output-node-1")+"?.value==='step_1.active'");
        await p.Click(Element("chain-cancel"));await p.Wait("!"+Element("chain-editor"));
        await p.Click(jump);
        var edit=Cell("step_bonus","[data-execution-port=delta]");
        await p.Wait(edit+"?.textContent==='5'");
        await p.Click(ChainInside(graph+".row.blueprintUI.eventBack"));
        await p.Click(jump);
        await p.Click(edit);
        await p.Wait(Element("linear-output-node-0")+"?.value==='merge_step_gate.number'");
        That((await p.Eval(ChainInside("document.activeElement.id==='linear-source-step_bonus-delta'")))!.GetValue<bool>(),"Wrong call occurrence");
        Console.WriteLine("FLOW UI "+await p.Eval(ChainInside("(()=>{const d=document.getElementById('chain-editor'),b=d.getBoundingClientRect(),r=document.activeElement.getBoundingClientRect();return JSON.stringify({width:d.clientWidth,content:d.scrollWidth,focus:document.activeElement.id,visible:r.left>=b.left&&r.right<=b.right&&r.top>=b.top&&r.bottom<=b.bottom})})()")));
        await p.Click(Element("linear-remove-step_bonus"));
        That((await p.Eval(Element("chain-save")+".disabled"))!.GetValue<bool>(),"Removed a live producer");
        await p.Click(ChainInside("document.querySelector('[data-restore-sequence]')"));
        await p.Wait(Element("linear-value-step_bonus-delta")+"?.value==='5'");
        var route=ChainInside("document.querySelector('[data-output-destinations=bonus]')");
        await p.Wait(route+"?.textContent.includes('Relay')&&"+route+".textContent.includes('Widget__More')");
        await p.Click(Element("linear-up-step_gate"));
        That((await p.Eval(Element("chain-save")+".disabled"))!.GetValue<bool>(),"Dependency crossed before producer");
        await p.Click(ChainInside("document.querySelector('[data-restore-sequence]')"));
        await p.Fill(Element("linear-value-step_bonus-delta"),"7");
        await p.Fill(Element("linear-value-step_gate-outputs-1-no"),"true");
        await p.Click(Element("linear-group-step_bonus"));
        await FlowPointer(p,Element("linear-toggle"),"collapse outputs");
        await p.Wait(Element("linear-outputs")+".hidden");
        await FlowPointer(p,Element("linear-toggle"),"show outputs");
        await FlowDrag(p,"[data-public-output='0']","[data-source-grip='step_yes']");
        await FlowDrag(p,"[data-public-output='0']","[data-source-grip='merge_step_gate.flag']");
        That((await p.Eval(Element("linear-output-node-0")+".value")).S()=="merge_step_gate.number","Illegal drop");
        await FlowDrag(p,"[data-public-output='0']","[data-source-grip='step_end']");
        await p.Wait(Element("linear-output-node-0")+".value==='step_end'");
        await p.Click(ChainInside("document.querySelector('[data-restore-sequence]')"));
        await p.Wait(Element("linear-output-node-0")+".value==='merge_step_gate.number'");
        await FlowDrag(p,"[data-source-grip='step_end']","[data-public-output='0']");
        await p.Wait(Element("linear-output-node-0")+".value==='step_end'");
        await p.Fill(Element("linear-count-step_log"),"-1");await p.Wait(Element("chain-save")+".disabled");
        await p.Fill(Element("linear-count-step_log"),"3");
        await p.Wait(Element("port-seed-group_trace-outputs-0")+"?.value==='prev'&&"+Element("port-seed-group_trace-outputs-1")+".value==='lag'");
        await p.Fill(Element("linear-item-group_inner-0"),"1");
        await p.Fill(Element("linear-item-group_trace-1"),"2");
        await p.Fill(Element("linear-item-step_yes-1"),"7");
        await p.Fill(Element("linear-iteration-step_log"),"count");
        await p.Fill(Element("linear-source-step_log-count"),"input:n");
        await p.Wait("!"+Element("chain-save")+".disabled");
        Console.WriteLine("DRAG rejected sibling and type, export in both directions, one-step undo and new count");
        await p.Click(Element("chain-save"));
        await p.Wait(model+".info.revision===27&&"+ChainInside("!$('chain-editor')&&"+graph+".saved.version===2"));
        spec=await Read();var owner=Plan(7);owner[0]!["exports"]![0]!["node"]="step_end";
        owner[0]!["layout"]![1]!["outputs"]![1]!["no"]!["constant"]=true;
        owner[0]!["layout"]![0]=JsonNode.Parse("""{"group":"group_1","children":["step_bonus"]}""");
        owner[0]!["layout"]![1]!["yes"]![0]!["count"]=JsonNode.Parse("""{"input":"n"}""");
        owner[0]!["layout"]![1]!["yes"]![2]!["items"]!["constant"]![1]=7;
        owner[0]!["layout"]![1]!["yes"]![1]!["loop"]!["items"]!["constant"]![1]=2;
        owner[0]!["layout"]![1]!["yes"]![1]!["inputs"]![0]!["value"]!["node"]="group_1";
        owner[0]!["layout"]![1]!["yes"]![1]!["inputs"]![2]!["value"]!["node"]="group_1";
        owner[0]!["layout"]![1]!["yes"]![1]!["children"]![0]!["yes"]![0]!["loop"]!["items"]!["constant"]![0]=1;
        owner[9]!["arguments"]!["n"]!["node"]="group_1";
        Console.WriteLine("FLOW event seed retains both outputs, exact call, pin impact, invalid order blocked, literal + grouping + export in one Save");
        That(JsonNode.DeepEquals(Multi()["calls"],owner)&&Frames(store).Last().Commit["WorkerOrigin"]==null&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale}))[0]!["review"]!["current"]!.GetValue<bool>(),"Home Save or stale review");
        async Task Inverse(int rev,int delta,string output,JsonArray expected){
            await p.Wait(edit+"?.textContent==="+J(delta.ToString()));
            await p.Click(edit);await p.Wait(Element("linear-output-node-0")+"?.value==="+J(output));
            await p.Click(Element("chain-undo"));
            await p.Wait(model+".info.revision==="+rev+"&&"+ChainInside("!$('chain-editor')&&"+graph+".saved.version==="+(rev-25)));
            spec=await Read();
            That(JsonNode.DeepEquals(Multi()["calls"],expected)&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Graph inverse "+rev);
        }
        await Inverse(28,7,"step_end",Plan());
        await Inverse(29,5,"merge_step_gate.number",owner);
        await Inverse(30,7,"step_end",Plan());
        var followup=Multi()["calls"]!.DeepClone().AsArray();followup[0]!["arguments"]!["delta"]!["constant"]=6;
        followup[0]!["layout"]![1]!["yes"]![0]!["count"]=JsonNode.Parse("""{"input":"n"}""");
        Console.WriteLine("BLOCK [3,6,3] nested group on true, prev/lag tuple swap, seed and body isolation, owner value edit/Undo/Redo/Undo");
        multiTask=(await Edit(30,followup,false))["task"].S();await accept(multiTask,31);
        spec=await Read();
        That(Multi()["signature"].S()==signature&&JsonNode.DeepEquals(Multi()["calls"],followup)&&JsonNode.DeepEquals(Btn()["binding"],binding)&&JsonNode.DeepEquals(Other()["binding"],secondEvent)&&
            (await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"ABI, caller or draft lost");
        Console.WriteLine("MULTI project r24, two callers r26, direct Save r27, stale rejected, Undo Redo Undo r28-30, MCP readback and follow-up r31");
    }
}
