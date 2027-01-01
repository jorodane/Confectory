using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string literalRoot="Blank.Panel::Widget__Board",gainId=literalRoot+"__Left";
    static Task<JsonNode> StageInputs(NativeMcpClient client,string scopeId,string entry,string other="Reset",object? pins=null,bool error=false,string tool="workspace_stage_widget")=>
        client.Tool(tool,new{scopeId,projectId="shared",revision=0,entry,screen="Board",state="Points",type="int",initial=0,
            buttons=new object[]{
                new{id="Left",key="Enter",label="획득",function="Boost",input="amount",expression="amount + step",
                    literals=pins??new[]{new{name="step",literal=2}}},
                new{id="Right",key="Space",label="초기화",function=other,input="n",expression="n * 0"}}},error);

    static async Task CheckInputs(NativeMcpClient client,string scopeId,string entry,JsonNode spec)
    {
        var tool=await client.Descriptor(spec["editableDocument"].S());
        var buttons=tool["inputSchema"]!["properties"]!["buttons"]!;
        var legacy=(await client.Descriptor("workspace_stage_panel"))["inputSchema"]!["properties"]!["buttons"]!;
        // The bridge also covers new UIOrder screens. This fixture uses
        // the old 300px layout, with four slots for typed calls, two inline.
        That(buttons["minItems"].I()==1&&buttons["maxItems"].I()==7&&legacy["minItems"].I()==2&&
            spec["widgetButtonCounts"]!.AsArray().Select(x=>x.I()).SequenceEqual(new[]{1,2,3,4}),
            "Widget action cardinality or legacy contract differs");
        var schema=tool["inputSchema"]!["properties"]!["buttons"]!["items"]!["properties"]!["literals"]!;
        That(schema["maxItems"].I()==3&&schema["items"]!["properties"]!["literal"]!["type"].S()=="integer"&&
            spec["widgetInputs"].S().Contains("literals"),"Widget input schema not discoverable");
        foreach(object bad in new object[]{Array.Empty<int>(),new[]{new{name="step",literal=true}},new[]{new{name="amount",literal=3}},
            new[]{new{name="step",literal=2},new{name="step",literal=4}},new[]{new{name="step",literal=2147483648L}},
            new[]{new{name="calls",literal=2}},new[]{new{name="unused",literal=2}}})
            await StageInputs(client,scopeId,entry,pins:bad,error:true);
        await StageInputs(client,scopeId,entry,error:true,tool:"workspace_stage_panel");
        Console.WriteLine("LITERAL tools/list + blankPanel; bad name, duplicate, missing, range, type and legacy panel refused");
    }

    static string LayoutElement(string selector)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J("document.querySelector("+J(selector)+")")+")";
    static async Task OpenInputButton(Page p,int expected)
    {
        string Find(string selector)=>LayoutElement(selector);
        await p.Fill(Find("#catalog-search"),literalRoot);
        string root=Find("[data-select-id='"+literalRoot+"']");
        await p.Wait(root);
        if(!(await p.Eval(root+".checked"))!.GetValue<bool>())await p.Click(root);
        await p.Wait("!"+Find("#layout-open")+".disabled");
        await p.Click(Find("#layout-open"));
        var row=Find("[data-layout-select='"+gainId+"']");
        // The hierarchy can render temporary rows before uiCatalog.open
        // replaces the selection. Wait for the actual document first.
        await p.Wait("document.querySelector('iframe[data-project=shared]').contentWindow.eval("+
            J("uiCatalog.root==="+J(literalRoot)+"&&!layoutState.loading&&layoutState.ids.has("+J(gainId)+")")+")");
        await p.Wait(row);
        if(!(await p.Eval(row+".checked"))!.GetValue<bool>())await p.Click(row);
        await p.Wait(row+"?.checked");
        var edit=Find("[data-call-edit='"+gainId+"']");
        await p.Wait(edit+"&&!"+edit+".disabled");
        await p.Click(edit);
        await p.Wait(Find("#widget-call-function")+"?.value==='Blank.Panel::Boost'&&"+Find("[data-call-literal=step]")+"?.value==="+J(expected.ToString())+
            "&&"+Find("#widget-call-result")+".value==="+J(literalRoot));
    }

    // Start at a normal confirmed event, not a pre-built graph.
    async Task AuthorEvent(Page p,NativeMcpClient client,string scopeId,string store,string draft,bool storeResult)
    {
        const string projectId="shared",model="editors.get('shared')",flow="Blank.Panel::Twosteps";
        string Field()=>Page.State(gainId,"Action");
        string Control(string css)=>ChainInside(Field()+"?.section.querySelector("+J(css)+")");
        string Item(string id)=>LayoutElement("#"+id);
        async Task<JsonNode> Current()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        JsonNode Button(JsonNode spec)=>spec["controls"]!.AsArray().Single(b=>b!["id"].S()==gainId)!;
        var spec=await Current();var before=Button(spec)["binding"]!.DeepClone();
        await p.Fill(Item("catalog-search"),"획득");
        await p.Click(ChainInside("[...document.querySelectorAll('#browse-list .browse-open')].find(b=>b.textContent.includes('획득'))"));
        async Task Create(){
            await p.Wait(Control("[data-input-pin=step]"));
            await p.Click(ChainInside(Field()+".row.menu"));
            await p.Click(LayoutElement("#window-popup [data-sequence-from]"));
        }
        await Create();
        await p.Wait(Item("linear-source-step_1-step")+"?.value==='input:step'");
        await p.Click(Item("chain-cancel"));await p.Wait("!"+Item("chain-editor"));
        That(Frames(store).Count==6,"Opening event flow saved data");
        await Create();await p.Wait(Item("linear-name"));
        await p.Fill(Item("linear-name"),"Twosteps");
        await p.Fill(Item("linear-fn-step_2"),before["$ref"].S());
        if(storeResult){
            await ReviewPanel(p,false);
            string Edit(string selector)=>LayoutElement("#chain-editor "+selector);
            await FlowPointer(p,Edit("[data-source-grip=step_1]"),"step output");
            await FlowPointer(p,Edit("[data-output-create-local]"),"create from output");
            await p.Fill(Edit("[data-output-local-name]"),"Points copy");
            await p.KeyPress("Enter","Enter",13);
            var variable=Edit("[data-local-id=var_1] input");
            await p.Wait(variable+"?.value==='Points copy'&&"+Item("linear-type-var_1")+".value==='int'&&"+
                Item("linear-source-write_1-value")+".value==='node:step_1'");
            await FlowPointer(p,Edit("[data-restore-sequence]"),"undo store");
            await p.Wait("!"+variable+"&&!"+Item("linear-write-target-write_1"));
            await FlowPointer(p,Edit("[data-redo-sequence]"),"redo store");
            await p.Wait(variable+"?.value==='Points copy'&&"+Item("linear-write-target-write_1")+".value==='var_1'");
            await p.Fill(Item("linear-source-step_2-amount"),"local:var_1");
            await p.Fill(variable,"Intermediate");
            await p.Wait(variable+"?.value==='Intermediate'&&"+Item("linear-source-step_2-amount")+".value==='local:var_1'");
            That(Frames(store).Count==6&&!((await Current())["compositions"]?.AsArray().Any(c=>c!["id"].S()==flow)??false),"Draft exposed");
            await p.Capture(Path.Combine(tools.Evidence,"output-game.png"));
        }else await p.Fill(Item("linear-source-step_2-amount"),"node:step_1");
        await p.Fill(Item("linear-source-step_2-step"),"constant");
        await p.Fill(Item("linear-value-step_2-step"),"1");
        if(storeResult){
            string Edit(string selector)=>LayoutElement("#chain-editor "+selector);
            async Task Menu(int step)=>await FlowPointer(p,Edit("[data-source-grip=step_"+step+"]"),"output "+step);
            await Menu(1);
            await FlowPointer(p,Edit("[data-output-store=none]"),"disconnect only store");
            await p.Wait("!"+Item("linear-write-target-write_1")+"&&"+Item("linear-source-step_2-amount")+
                ".value==='local:var_1'&&"+Item("linear-fn-step_1")+"&&!"+Item("chain-save")+".disabled");
            await FlowPointer(p,Edit("[data-restore-sequence]"),"undo disconnect");
            await Menu(2);
            await FlowPointer(p,Edit("[data-store-target=var_1]"),"store terminal return");
            await p.Wait(Item("linear-source-write_2-value")+"?.value==='node:step_2'&&!"+Item("chain-save")+".disabled");
            await Menu(2);
            await p.Capture(Path.Combine(tools.Evidence,"output-terminal.png"));
            await FlowPointer(p,Edit("[data-output-store=none]"),"clear terminal store");
            await p.Wait("!"+Item("linear-write-target-write_2")+"&&"+Item("linear-write-target-write_1")+".value==='var_1'");
            await FlowPointer(p,Edit("[data-restore-sequence]"),"undo terminal detach");
            await FlowPointer(p,Edit("[data-redo-sequence]"),"redo terminal detach");
            await p.Wait("!"+Item("linear-write-target-write_2"));
            await FlowPointer(p,Edit("[data-restore-sequence]"),"restore terminal store");
            await p.Wait(Item("linear-source-write_2-value")+"?.value==='node:step_2'&&!"+Item("chain-save")+".disabled");
            That(Frames(store).Count==6,"Premature output write");
        }
        await p.Click(Item("chain-save"));
        await p.Wait(model+".info.revision===7&&!"+Item("chain-editor"));
        var ready=await Current();
        var plan=ready["compositions"]!.AsArray().Single(c=>c!["id"].S()==flow)!;
        That(JsonNode.DeepEquals(Button(ready),Button(spec))&&plan["uses"]!.AsArray().Count==0&&
            plan["execution"]!["entry"].S()=="step_1"&&plan["cells"]![1]!["pins"]!["amount"]![storeResult?"local":"node"].S()==(storeResult?"var_1":"step_1"),"Unexpected event migration");
        if(storeResult){
            var sequence=plan["calls"]![0]!;
            That(sequence["locals"]![0]!["name"].S()=="Intermediate"&&sequence["layout"]![1]!["value"]!["node"].S()=="step_1"&&
                sequence["layout"]![1]!["local"].S()=="var_1"&&sequence["layout"]![3]!["value"]!["node"].S()=="step_2","MCP did not see the exact local write");
            Console.WriteLine("LOCAL step_1 -> int Intermediate -> step_2, one draft Undo/Redo, confirmed MCP read");
        }
        var pick=ChainInside(Field()+".input");
        await p.Wait("[..."+pick+".options].some(o=>o.value==="+J(flow)+")");
        await p.Fill(pick,flow);await p.Wait(ChainInside(Field()+".dirty"));
        That(Frames(store).Count==7,"Rebinding auto-saved");
        await p.Click(ChainInside(Field()+".save"));await p.Wait(model+".info.revision===8");
        var bound=await Current();before["$ref"]=flow;
        That(JsonNode.DeepEquals(Button(bound)["binding"],before)&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&
            Frames(store).Last().Commit["WorkerOrigin"]==null,"Bindings lost");
        await p.Fill(Item("catalog-search"),"step_2");
        var result=ChainInside("[...document.querySelectorAll('#browse-list [data-finder-call]')].find(b=>b.dataset.finderCall==="+J(gainId)+"&&b.textContent.includes('step_2'))");
        await p.Click(result);
        var graph=Page.State(plan["body"].S(),"$graph");
        await p.Wait(ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_2')?.box.dataset.selected==='true'"));
        That((await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>()&&Frames(store).Count==8,"Finder disturbed draft or history");
        Console.WriteLine("EVENT from ordinary call > separate graph r7 > explicit single binding r8; exact second occurrence via Finder; client confirmed graph");
    }
    const string GainRequest="획득 버튼을 누르면 2점이 아니라 3점씩 오르게 해줘";
    async Task EditInputs(Page p,NativeMcpClient client,string scopeId,string store,string draft,Func<string,bool,Task> review,bool extraPacks)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>LayoutElement(selector);
        async Task<JsonNode> Binding(int expected){
            var widget=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
            var control=widget["controls"]!.AsArray().Single(x=>x!["id"].S()==gainId)!;
            var action=control["binding"]!;
            var inputs=action["arguments"]!;
            That(action["$ref"].S()=="Blank.Panel::Boost"&&action["signature"].S()=="(int amount, int step) -> int"&&
                inputs[0]!["source"].S()==literalRoot&&inputs[1]!["name"].S()=="step"&&inputs[1]!["literal"].I()==expected&&
                action["result"].S()==literalRoot&&!control["compatible"]!.AsArray().Any(x=>x.S()=="Blank.Panel::Boost"),"Invalid binding "+action);
            return control;
        }
        Task<JsonNode> Propose(JsonNode control,int revision,int step,bool error=false){
            var value=control["binding"]!.DeepClone();value["arguments"]![1]!["literal"]=step;
            return client.Tool("workspace_stage",new{scopeId,projectId,revision,
                changes=new[]{new{id=gainId,field="Action",version=control["version"].I(),value}}},error);
        }
        var tools=await client.Descriptor("workspace_list");
        That(tools["inputSchema"]!["properties"]!["goal"]!=null,"Missing goal tool");
        int toolBytes=client.ReplyBytes,start=client.Requests;
        var matches=await client.Tool("workspace_list",new{scopeId,projectId,goal=GainRequest});
        int searchSize=client.PayloadBytes,searchWire=client.ReplyBytes;
        var hit=matches["matches"]!.AsArray().Single()!;
        That(hit["label"].S()=="획득"&&hit["id"].S()==gainId&&hit["literals"]![0].S()=="step"&&
            matches["revision"].I()==1&&matches["widget"]==null&&!matches.ToJsonString().Contains("::Boost"),"Wrong match");
        var contract=await client.Tool(matches["next"].S(),new{scopeId,projectId,id=hit["id"].S(),bindingRevision=matches["revision"].I()});
        int detailSize=client.PayloadBytes,detailWire=client.ReplyBytes,requests=client.Requests-start;
        That(requests==2&&contract["inputs"]![1]!["type"].S()=="int"&&contract["resultType"].S()=="int"&&
            contract["binding"]!["arguments"]![1]!["literal"].I()==2&&contract["stage"].S()=="workspace_stage","Missing typed inputs");
        var full=await client.Tool("workspace_list",new{scopeId,projectId});
        That(full["widget"]!["functions"]!.AsArray().Any(f=>f!["id"].S()==MathId)==extraPacks&&
            searchSize<1024&&detailSize<2048&&searchSize+detailSize<client.PayloadBytes,"Unexpected catalog");
        Console.WriteLine($"DISCOVERY extraPacks={extraPacks} calls={requests} UTF8 payload/wire goal={searchSize}/{searchWire} contract={detailSize}/{detailWire} full={client.PayloadBytes}/{client.ReplyBytes} tools/list wire={toolBytes}");
        var cross=await client.Tool("workspace_list",new{scopeId,projectId,goal=GainRequest,screenId="Other.Panel::Widget__Board"});
        That(cross["matches"]!.AsArray().Count==0,"Screen mismatch");
        await client.Tool("workspace_list",new{scopeId,projectId="elsewhere",goal=GainRequest},true);
        await client.Tool("workspace_inspect",new{scopeId,projectId,id=literalRoot,bindingRevision=1},true);
        Task<JsonNode> Preview(int bindingRevision,string name,object literal,bool fail=false)=>
            client.Tool("workspace_inspect",new{scopeId,projectId,id=gainId,bindingRevision,preview=new{name,literal}},fail);
        await Preview(1,"step","3",true);await Preview(1,"amount",3,true);await Preview(1,"step",2,true);
        await Preview(1,"step",2147483648L,true);await Preview(1,"missing",3,true);
        var uses=await client.Tool("workspace_list",new{scopeId,projectId,wiring="Points"});
        var routes=uses["matches"]!.AsArray().Where(row=>row!["id"].S()==gainId).ToArray();
        var reader=routes.Single(row=>row!["kind"].S()=="button")!;
        That(routes.Length==2&&routes.Single(row=>row!["kind"].S()=="button-output")!["name"].S()=="return","Missing state writer");
        That(reader["name"].S()=="amount"&&reader["related"]!.AsArray().Any(x=>x.S()==literalRoot),"Wrong state reader");
        var wiring=await client.Tool("workspace_list",new{scopeId,projectId,wiring="Step"});
        var wire=wiring["matches"]!.AsArray().Single(row=>row!["id"].S()==gainId&&row["name"].S()=="step")!;
        That(wire["kind"].S()=="button"&&wire["function"].S()=="Blank.Panel::Boost"&&
            contract["inputs"]![1]!["states"]!.AsArray().Any(x=>x!["id"].S()==literalRoot),"Missing typed state choice");
        await client.Tool("workspace_inspect",new{scopeId,projectId,id=gainId,bindingRevision=1,preview=new{name="step",source=gainId}},true);
        var mapped=await client.Tool("workspace_inspect",new{scopeId,projectId,id=gainId,bindingRevision=1,preview=new{name="step",source=literalRoot}});
        var changed=mapped["proposal"]!["changes"]![0]!["value"]!["arguments"]![1]!;
        That(changed["literal"]==null&&changed["source"].S()==literalRoot&&Frames(store).Count==1,"State connection changed the journal");
        Console.WriteLine("WIRING Step found by argument only, exact state source offered and previewed");
        var pending=await client.Tool("workspace_changes",new{scopeId,projectId});
        var preview=await Preview(1,"step",3);
        var proposed=preview["proposal"]!;
        That(proposed["changes"]![0]!["value"]!["arguments"]![1]!["literal"].I()==3&&
            (await client.Tool("workspace_changes",new{scopeId,projectId})).AsArray().Count==pending.AsArray().Count&&
            Frames(store).Count==1,"Preflight had side effects");
        Task<JsonNode> Stage(JsonNode plan)=>client.Tool(contract["stage"].S(),new{scopeId,projectId,revision=plan["revision"],changes=plan["changes"]});
        string declined=(await Stage(proposed))["task"].S();
        await review(declined,true);await p.Click("document.getElementById('worker-reject')");
        await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(declined)+"&&x.rejected)");
        That(Frames(store).Count==1,"Owner rejection changed state");
        var before=await Binding(2);
        // Exercise the caption-only route when unrelated packs are present.
        // The platform/control ID is used only to assert the journal target.
        const string noLayout="!layoutState.open&&!document.querySelector('#widget-call-editor')";
        if(extraPacks){
            // The human search path must work before any layout is open.
            await ReviewPanel(p,false);
            await p.Click(Find("#find-placement"));
            await p.Fill(Find(".find-placement input"),"Step");
            string caller=Inside("[...document.querySelectorAll('.find-placement [data-finder-call]')].find(b=>b.textContent.includes('획득')&&b.textContent.includes('step = 2'))");
            await p.Wait(caller+"?.dataset.finderCall==="+J(gainId));
            await FlowPointer(p,caller,"Step Finder");
            await p.Wait(Inside(noLayout+"&&document.activeElement?.dataset.inputPin==='step'&&document.activeElement.textContent.includes('2')"));
            That(Frames(store).Count==1,"Searching wrote to the journal");
            Console.WriteLine("FINDER Step > confirmed caller > focused literal 2, cancel unchanged");
            await p.Click(Find("#find-placement"));
            await p.Fill(Find(".find-placement input"),"Points");
            await p.Wait(caller+"?.dataset.finderCall==="+J(gainId));
            await FlowPointer(p,caller,"Points Finder");
            await p.Wait(Inside(noLayout+"&&document.activeElement?.dataset.inputPin==='amount'"));
            await p.Click(Find("#find-placement"));
            await p.Fill(Find(".find-placement input"),"Points");
            var writer=Inside("[...document.querySelectorAll('.find-placement [data-finder-call]')].find(b=>b.textContent.includes('획득')&&b.querySelector('strong').textContent.includes('반환 결과'))");
            await FlowPointer(p,writer,"Points writer");
            await p.Wait(Inside(noLayout+"&&document.activeElement?.dataset.outputPin==='return'"));
            That(Frames(store).Count==1,"Inspecting a state use saved the call");
            Console.WriteLine("FINDER Points > matching caller > focused amount input, cancel unchanged");
        }
        await OpenInputButton(p,2);
        string input=Find(extraPacks?"#widget-call-editor [data-call-literal]:not([hidden])":"[data-call-literal=step]");
        await p.Wait(input+"?.value==='2'&&"+input+".getAttribute('aria-label').includes('step')");
        await p.Fill(input,"2147483648");await p.Click(Find("#widget-call-apply"));
        await p.Wait(Find("#widget-call-editor output")+".textContent.includes('32')");
        await p.Fill(input,"3");await p.Click(Find("#widget-call-cancel"));
        await p.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));
        async Task Change(int revision){
            await p.Click(Find("[data-call-edit='"+gainId+"']"));
            await p.Wait(input+"?.value==='2'");
            await p.Fill(input,"3");await p.Click(Find("#widget-call-apply"));
            await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            That(Frames(store).Count==revision-1,"Unexpected auto-save");await Binding(2);
            await p.Click(Find("#layout-save"));await p.Wait(model+".info.revision==="+revision+"&&!"+Find("#layout-undo")+".disabled");
            var frame=Frames(store).Last().Commit;
            var change=frame["Changes"]!.AsArray().Single()!;
            That(frame["WorkerOrigin"]==null&&change["Target"]!["ObjectId"].S()==gainId&&change["Target"]!["FieldId"].S()=="Action","Owner scope");
            await Binding(3);
        }
        await Change(2);await p.Click(Find("#layout-undo"));await p.Wait(model+".info.revision===3&&"+Inside("!layoutDirty().length"));
        await Binding(2);
        if(extraPacks){
            await p.Click(Find("#layout-close"));
            await p.Viewport(1440,1020);
            await p.Fill(Find("#catalog-search"),"획득");
            var opener=Find("#browse-list [data-browse-id='"+gainId+"']");
            await FlowPointer(p,Find("#catalog-search"),"search catalogue");
            await FlowPointer(p,opener,"open event document");
            var cell=Find("[data-event-call='"+gainId+"']");
            var pin=cell+".querySelector('[data-input-pin=step]')";
            await p.Wait(cell+"?.getClientRects().length&&"+pin+"?.textContent.includes('2')");
            // Earlier visits can leave other drafts above the tab. Use the
            // title menu in stacking order, retaining each document and draft.
            var floating=await p.Eval(Inside("[...windows.values()].filter(r=>r.detached&&livePanel(r)).sort((a,b)=>b.z-a.z).map(r=>r.id)"));
            foreach(var panel in floating!.AsArray()){
                string window="windows.get("+J(panel.S())+")";
                await FlowPointer(p,Inside(window+".menu"),"floating document menu");
                await FlowPointer(p,Find("#window-popup [data-location=place]"),"place document on canvas");
                await p.Wait(Inside("!documentTab&&placedHere("+window+")"));
            }
            // Place a second copy exclusively through Finder. Returning by
            // a call hit must keep that location, including when it is a tab.
            await p.ProjectPointer(opener,Find("#workspace-surface"),destinationY:31);
            const string placed="[data-property-placement] ";
            string copy=Find(placed+"[data-event-call='"+gainId+"'] [data-input-pin=step]");
            string menu=Find(placed+".panel-actions [aria-haspopup=menu]");
            await p.Wait(copy+"?.textContent.includes('2')");
            await FlowPointer(p,menu,"placed document menu");
            await FlowPointer(p,Find("#window-popup [data-location=tab]"),"placed document tab");
            await p.Wait(Inside("windows.get(documentTab)?.source===documents.get("+J(gainId)+")"));
            await p.Fill(Find("#catalog-search"),"Step");
            await p.Wait(opener+"?.textContent.includes('획득')");
            await FlowPointer(p,opener,"return to call in tab");
            await p.Wait(Inside("document.activeElement===document.querySelector('[data-property-placement] [data-input-pin=step]')"));
            await FlowPointer(p,copy,"placed event input");
            var literal=Find("dialog[data-call-port=step] input");
            await p.Wait(literal+"?.value==='2'");
            await FlowPointer(p,literal,"event literal");
            await p.Fill(literal,"3");await p.Click(Find("dialog[data-call-port=step] button:last-child"));
            await p.Wait(Inside("!document.querySelector('dialog[data-call-port]')||!!document.querySelector('dialog[data-call-port] output')?.textContent"));
            That((await p.Eval(Inside("!document.querySelector('dialog[data-call-port]')")))!.GetValue<bool>(),"Port refused "+await p.Eval(Inside("document.querySelector('dialog[data-call-port] output')?.textContent")));
            await p.Wait(pin+".textContent.includes('3')");
            await Binding(2);
            await p.Wait(copy+".textContent.includes('3')");
            // Dragging from a document detaches the existing editor. Its
            // draft and command target must survive the trip to the canvas.
            var activeTab=Find(".space-slot [data-document=true][aria-current=true]");
            await p.ProjectPointer(activeTab,Find("#workspace-surface"),cancel:true,destinationY:31);
            await p.Wait(Inside("!!documentTab&&!document.querySelector('#floating-windows .window')"));
            await p.ProjectPointer(activeTab,Find("#workspace-surface"),destinationY:31);
            await p.Wait(Inside("!documentTab&&document.querySelector('#floating-windows [data-property-placement] [data-input-pin=step]')?.textContent.includes('3')"));
            await Binding(2);
            That(Frames(store).Count==3,"Switching host saved an event");
            var save=Find(placed+"[data-mirror-field=Action] [data-mirror-action=save]");
            await FlowPointer(p,save,"save placed draft");
            await p.Wait(model+".info.revision===4");
            await Binding(3);
            await FlowPointer(p,menu,"return to canvas");
            await FlowPointer(p,Find("#window-popup [data-location=place]"),"place document");
            await p.Wait(Inside("!documentTab&&document.querySelectorAll('[data-event-call=\\\""+gainId+"\\\"] [data-input-pin=step]').length===2"));
            await FlowPointer(p,Find(placed+".panel-actions button:last-child"),"close second placement");
            await p.Wait(Inside("!document.querySelector('[data-property-placement]')"));
            await p.Fill(Find("#catalog-search"),"획득");
            Console.WriteLine("CELL confirmed caller > step pin > draft, user Save, MCP reads 3");
        }else{await Change(4);await p.Click(Find("#layout-close"));}
        await Propose(before,1,4,true);
        await Preview(1,"step",3,true);await Binding(3);
        var refreshed=await Preview(4,"step",4);
        That(refreshed["binding"]!["arguments"]![1]!["literal"].I()==3,"Stale binding");
        string task=(await Stage(refreshed["proposal"]!))["task"].S();
        if(extraPacks)await ReviewPanel(p,true);
        await review(task,true);await Binding(3);
        await p.Click("document.getElementById('worker-approve')");await p.Wait(model+".info.revision===5");
        await Binding(4);
        // Home's revision and the editor's subscription advance independently.
        // Observe the approved value in the actual document before Undo.
        if(extraPacks)await p.Wait(Find("[data-event-call='"+gainId+"'] [data-input-pin=step]")+"?.textContent.includes('4')");
        await p.Click(Find("#history-toggle"));await p.Wait(Find("[data-call-undo='5']"));await p.Click(Find("[data-call-undo='5']"));
        await p.Wait(model+".info.revision===6");await Binding(3);
        That(Frames(store).Skip(1).All(x=>x.Commit["Changes"]!.AsArray().Single()!["Target"]!["ObjectId"].S()==gainId)&&
            (await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Other changes or draft lost");
        Console.WriteLine("LITERAL "+(extraPacks?"탐색 > 획득 > step":"Finder > UIOrder > Action")+" : cancel, Save 3, Undo 2, Save 3; MCP stale refused, re-read, approved 4, Undo 3; only one button changed");
    }
}
