using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task EmptyRuntimeView()=>FirstRuntimeView(false,empty:true);
    static async Task<long> PlayerControl(Page game,string op,string mode,int commands=1)
    {
        const string acknowledged="!player.frameSending&&!job.frame.pending&&job.frame.connected&&job.frame.outcome==='applied'";
        int previous=(await game.Eval("job.frame.ack")).I();
        string button="document.getElementById('frame-"+op+"')";
        await game.Wait("!"+button+".disabled&&"+button+".offsetWidth>0");
        await game.PointerClick(button);
        await game.Wait(acknowledged+"&&job.frame.mode==="+J(mode)+"&&job.frame.ack==="+(previous+commands),20);
        return long.Parse((await game.Eval("job.frame.frame")).S());
    }

    async Task CheckPlayerFrames(Page game,bool audio)
    {
        Task<long> Control(string op,string mode,int commands=1)=>PlayerControl(game,op,mode,commands);
        long paused=await Control("pause","paused");
        if(audio)await game.Wait("runOutput.context.state==='suspended'");
        var rect=await game.Eval("surfaceFit(canvas)");
        await game.PointerClickAt(rect!["left"].D()+rect["width"].D()*90/640,rect["top"].D()+rect["height"].D()*116/360);
        await game.KeyPress(audio?"a":"Enter",audio?"KeyA":"Enter",audio?65:13);
        await Task.Delay(650);
        That((await game.Eval("job.frame.frame==='"+paused+"'&&job.frame.inputSequence===0&&job.frame.inputAck===0&&runOutput.inputs.length===0"))!.GetValue<bool>(),
            "Paused Play advanced or retained input");
        That(await Control("step","paused")==paused+1&&await Control("step","paused")==paused+2,"Step did not advance exactly once");
        await game.Capture(Path.Combine(tools.Evidence,"play-paused.png"));
        if(audio)That((await game.Eval("runOutput.context.state==='suspended'"))!.GetValue<bool>(),"Step restarted audio");
        await Control("resume","running");
        await game.Wait("document.activeElement===canvas&&BigInt(job.frame.frame)>"+(paused+2)+"n");
        long stopped=await Control("step","paused",2);
        await Task.Delay(600);
        That(stopped>paused+2&&(await game.Eval("job.frame.frame==='"+stopped+"'&&job.frame.inputAck===0"))!.GetValue<bool>(),
            "Step from running did not leave Play paused");
        await Control("resume","running");
        await game.Wait("document.activeElement===canvas&&job.frame.inputAck===0"+(audio?"&&runOutput.context.state==='running'":""));
        Console.WriteLine($"PLAY pause {paused}, steps {paused+1}, {paused+2}, running step {stopped}, no buffered input, resumed, audio={audio}");
    }

    public Task FirstRuntimeView()=>FirstRuntimeView(false);
    public Task FirstActorView()=>FirstRuntimeView(false,io:true,actors:true);
    public Task FirstIOView()=>FirstRuntimeView(false,io:true);
    public Task FirstImageView()=>FirstRuntimeView(false,pictures:true);
    public Task FirstPackView()=>FirstRuntimeView(true);
    public Task FirstObjectView()=>FirstRuntimeView(false,true);
    public Task LiveObjectView()=>FirstRuntimeView(false,true,true);
    public Task ListObjectView()=>FirstRuntimeView(false,true,true,true);
    async Task FirstRuntimeView(bool typed,bool objects=false,bool live=false,bool lists=false,bool pictures=false,bool io=false,bool actors=false,bool empty=false)
    {
        int finalRevision=empty?15:actors?26:io?17:pictures?17:lists?31:live?24:objects?8:typed?7:5;
        var source=Path.Combine(tools.Root,"new world");
        var store=source+"-store";var instances=source+"-connections";var config=source+".json";
        const string projectId="shared",model="editors.get('shared')";
        string secret=Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Workshop",root=source,store,
            templateName="Field",frameRuntime=true,collaborationOwnerHash=Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(secret)))}}}));
        var env=McpEnvironment();
        string UI(string id)=>"document.getElementById("+J(id)+")";
        async Task<Page> Open(HomeHost host,bool fresh)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            if(live)await p.Viewport(lists?1440:780,lists?960:493);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));
            const string card="document.querySelector('[data-project-id=shared]')";
            await p.Wait(card+"!=null");
            if(fresh){
                That(!Directory.Exists(source)&&!Directory.Exists(store),"Opening Home created a project");
                const string toggle="document.querySelector('[data-pack-draft-toggle]')";
                await p.PointerClick(card+".querySelector('[data-project-packs]')");
                await p.Wait(toggle+"?.disabled&&document.querySelectorAll('#home-pack-list button').length===2");
                async Task Pick(string name)
                {
                    await p.PointerClick(UI("home-pack-local"));
                    await p.Fill(UI("home-pack-search"),"Confectory."+name);
                    await p.PointerClick(UI("home-pack-submit"));
                    await p.PointerClick("document.querySelector('[data-pack-name=\"Confectory."+name+"\"]')");
                    await p.Wait(toggle+"?.getAttribute('aria-pressed')==='false'");
                    await p.PointerClick(toggle);
                }
                if(empty||io){
                    foreach(string[] ids in new[]{new[]{"Confectory.UIOrder@0.1.0"},new[]{"Confectory.RunSurface@9"},
                        new[]{"Confectory.Timing@0.1.0","Confectory.Timing@0.1.0"},new[]{"Private.Tools@1"}})
                        That((await p.Eval("request('/home/open-new',{id:'shared',packs:"+J(ids)+"}).then(()=>false,e=>e.status===409)"))!.GetValue<bool>(),
                            "Unknown, duplicate or incomplete selection accepted");
                    await Pick("Timing");
                    await p.PointerClick(UI("home-pack-star"));
                    await p.PointerClick(UI("home-pack-favorite"));
                    await p.Wait(toggle+"?.getAttribute('aria-pressed')==='true'");
                    await p.PointerClick(toggle);
                    await p.PointerClick(UI("home-pack-star"));
                    await p.PointerClick(UI("home-pack-mine"));
                    That((await p.Eval(UI("home-pack-list")+".childElementCount")).I()==0,"Private pack exposed");
                }
                foreach(string pack in new[]{"UIOrder","RunSurface","RenderAuthoring","InputOutput","RunAudio","Language"})await Pick(pack);
                if(typed||objects||io||empty)await Pick("IntegerOffset");
                if(typed||objects||io)await Pick("Timing");
                if(typed||objects){await Pick("IntegerScale");await Pick("ObjectModel");}
                await p.PointerClick(UI("home-pack-installed"));
                if(empty||io){
                    await p.Fill(UI("home-pack-search"),"FrameControl");
                    await p.PointerClick(UI("home-pack-submit"));
                    await p.Wait(toggle+"?.disabled&&"+UI("home-pack-detail")+".textContent.includes('RunSurface')");
                    await p.Capture(Path.Combine(tools.Evidence,"pack-dependency.png"));
                    await p.Fill(UI("home-pack-search"),"");
                    await p.PointerClick(UI("home-pack-submit"));
                    await p.Capture(Path.Combine(tools.Evidence,"pack-selection.png"));
                }
                That(!Directory.Exists(source)&&!Directory.Exists(store),"Selection published a draft");
                await p.PointerClick(UI("home-pack-connect")+".querySelector('[data-open-project]')");
            }
            else await p.PointerClick(card+".querySelector('[data-open-project]')");
            await p.Wait(model+"?.ready===true",60);
            if(empty||io){
                var packs=(await p.Eval("request('/home/pack-list?id=shared').then(r=>r.packs.filter(p=>p.registered).map(p=>p.namespace))"))!
                    .AsArray().Select(v=>v.S()).Order().ToArray();
                var names=new List<string>{"RuntimeBase","BaseUI","WindowPlacement","UIOrder","FrameControl","RunSurface",
                    "RenderAuthoring","InputOutput","RunAudio","Language","IntegerOffset","IntegerRange","Build.DotNet"};
                if(io)names.Add("Timing");
                That(packs.SequenceEqual(names.Select(x=>"Confectory."+x).Order()),"Different packs than chosen: "+J(packs));
                Console.WriteLine($"PACK {(fresh?"create":"reopen")} exact {packs.Length} registered, Timing {io}, no IntegerScale");
            }
            return p;
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Open(host,true))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,
            [Path.Combine(tools.Repo,"headless-core/LocalWebProbe/bin/Release/net10.0/Confectory.Mcp.dll"),"--instances",instances],
            useTemp:true,interactive:true,environment:env)))
        {
            That(Frames(store).Count==0&&File.ReadAllText(Path.Combine(source,"main.csbody")).Trim()=="return 0;"&&
                Directory.GetFiles(source,"*.celem").Length==3&&File.Exists(Path.Combine(source,"ContentLanguage.celem")),"Project was not empty");
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
            async Task<string> Grant(){
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
                return (await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            }
            string scopeId=await Grant();
            Task<JsonNode> List()=>client.Tool("workspace_list",new{scopeId,projectId});
            That((await List())["blankPanel"]==null,"Reader offered creation");
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(UI("mcp-readonly"));scopeId=await Grant();
            async Task Review(JsonNode proposal,int revision,bool native=true){
                string task=proposal["task"].S();
                await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
                await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
                await p.Fill(UI("mcp-proposals"),task);
                await OpenFreshReview(p,"mcp-review-open",task,model+(native?".workerReview.native":".workerReview.mcp"));
                if((await p.Eval(model+".workerReview.selectableCalls===true"))!.GetValue<bool>()){
                    await p.Wait(UI("worker-approve")+".disabled");
                    await p.Click(UI("worker-group-review")+".querySelector('[data-worker-index]')");
                }
                That(Frames(store).Count==revision-1,"Proposal wrote before approval");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+revision);
                // Home can observe the revision before the iframe sends its
                // commit notice. Groups return a receipt to Home. A single
                // value is committed in the original object document.
                if(typed||empty&&!native)await p.Wait("((r)=>r?.task==="+J(task)+"&&((r.native||r.group)?r.confirmedRevision==="+revision+
                    ":document.querySelector('iframe[data-project=shared]').contentWindow.eval('documents').get(r.target)?.fields.get(r.field)?.saved.version===r.version+1))("+model+".workerReview)");
                That(Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Lost origin");
                Console.WriteLine("SCREEN reviewed r"+revision);
            }
            const string stage="workspace_stage_widget";
            if(empty||io){
                var calls=(await List())["blankPanel"]!["functions"]!.AsArray();
                That(calls.Any(f=>f!["id"].S()=="Confectory.IntegerOffset::Apply"&&f["packVersion"].S()=="1")&&
                    calls.Any(f=>f!["id"].S()=="Confectory.Timing::DelayValue")==io&&
                    !calls.Any(f=>f!["id"].S().StartsWith("Confectory.IntegerScale::",StringComparison.Ordinal)),
                    "Helper callable scope differs from selection");
                Console.WriteLine("PACK stdio MCP callable versions match selection");
            }
            if(empty){
                var blank=(await List())["blankPanel"]!;
                That(blank["emptyDocument"]!.GetValue<bool>(),"Missing empty View");
                var draft=new{scopeId,projectId,revision=0,entry=blank["entry"].S(),screen="Sheet",buttons=Array.Empty<object>()};
                await client.Tool(stage,new{draft.scopeId,draft.projectId,draft.entry,draft.screen,draft.revision,draft.buttons,state="Hidden"},true);
                await Review(await client.Tool(stage,draft),1);
                var view=(await List())["widget"]!;
                var second=new{scopeId,projectId,revision=1,root=view["root"].S(),id="Leaf",title="Leaf",buttons=Array.Empty<object>()};
                await client.Tool("workspace_stage_screen",new{second.scopeId,second.projectId,second.revision,second.root,second.id,second.title,second.buttons,initial=1},true);
                await Review(await client.Tool("workspace_stage_screen",second),2);
            }else if(typed){
                var spec=(await List())["blankPanel"]!;
                That(spec["stateTypes"]!.AsArray().Any(t=>t.S()=="int[]")&&spec["widgetButtonCounts"]!.AsArray().Any(n=>n.I()==4),
                    "Missing value arrays or layout capacity");
                var create=new{scopeId,projectId,revision=0,root=spec["entry"].S(),id="Axis",label="Axis",type="int",initial=15};
                await client.Tool("workspace_stage_state",create with{type="object"},true);
                await Review(await client.Tool("workspace_stage_state",create),1);
                spec=(await List())["blankPanel"]!;
                string axis=spec["states"]!.AsArray().Single()!["id"].S();
                JsonNode Contract(string id)=>spec["functions"]!.AsArray().Single(f=>f!["id"].S()==id)!;
                var format=Contract("Confectory.Language::NumberText");
                var hit=Contract("Confectory.BaseUI::RoundedHit");
                var delay=Contract("Confectory.Timing::DelayValue");
                var wait=new JsonObject{["$ref"]=delay["id"].S(),["signature"]=delay["signature"].S(),["packVersion"]=delay["packVersion"].S(),
                    ["frameContract"]=delay["frame"]!["contract"].S(),["cancelOnRepeat"]=true,
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="amount",literal=21},new{name="milliseconds",literal=1400}})),
                    ["result"]=axis};
                var number=new JsonObject{["$ref"]=format["id"].S(),["signature"]=format["signature"].S(),["packVersion"]=format["packVersion"].S(),
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="number",literal=123456},new{name="locale",literal="ko"}})),
                    ["result"]="Text",["outputs"]=JsonNode.Parse(J(new[]{new{name="length",state=axis}}))};
                var inside=new JsonObject{["$ref"]=hit["id"].S(),["signature"]=hit["signature"].S(),["packVersion"]=hit["packVersion"].S(),
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="bounds",source="Bounds"},new{name="radius",literal=2},
                        new{name="x",source="Length"},new{name="y",source=axis}})),["result"]="Inside"};
                var draft=new{scopeId,projectId,revision=1,entry=spec["entry"].S(),screen="Meter",state="Length",type="int",initial=3,
                    states=new object[]{new{id="Spare",label="Spare",type="int",initial=1},new{id="Text",label="Text",type="string",initial="-"},new{id="Inside",label="Inside",type="bool",initial=false},
                        new{id="Bounds",label="Bounds",type="int[]",initial=new[]{0,0,30,30}}},
                    buttons=new[]{new{id="Format",label="Format",key="Enter",binding=number},new{id="Check",label="Check",key="Space",binding=inside},
                        new{id="Wait",label="Wait",key="KeyA",binding=wait}}};
                await client.Tool(stage,draft with{revision=0},true);
                foreach(var path in new[]{("signature","bad"),("packVersion","wrong"),("result","Missing"),("result","Inside")}){
                    var copy=number.DeepClone().AsObject();copy[path.Item1]=path.Item2;
                    await client.Tool(stage,draft with{buttons=[draft.buttons[0] with{binding=copy},draft.buttons[1]]},true);
                }
                var wrong=inside.DeepClone().AsObject();wrong["arguments"]![0]!["source"]="Length";
                await client.Tool(stage,draft with{buttons=[draft.buttons[0],draft.buttons[1] with{binding=wrong}]},true);
                wrong=inside.DeepClone().AsObject();wrong["arguments"]![3]!["source"]="Foreign::Axis";
                await client.Tool(stage,draft with{buttons=[draft.buttons[0],draft.buttons[1] with{binding=wrong}]},true);
                var invalid=wait.DeepClone().AsObject();invalid["frameContract"]="changed";
                await client.Tool(stage,draft with{buttons=[draft.buttons[0],draft.buttons[1],draft.buttons[2] with{binding=invalid}]},true);
                await client.Tool(stage,draft with{states=[draft.states[0],draft.states[1],new{id="Bounds",label="Bounds",type="int[]",initial=new object[]{0,0,"30",30}}]},true);
                await Review(await client.Tool(stage,draft),2);
            }else{
                var catalog=await List();var declaration=catalog["declareFunction"]!;
                await Review(await client.Tool(declaration["operation"].S(),new{scopeId,projectId,revision=0,site=declaration["site"].S(),
                    name="Charge",type="int",parameters=new[]{new{name="amount",type="int"}},expression="amount + 4"}),1);
                var blank=(await List())["blankPanel"]!;
                var choice=blank["actions"]!.AsArray().Single()!;
                var action=new{id="Press",key="Enter",label="Charge",function=choice["function"].S(),input=choice["input"].S(),signature=choice["signature"].S()};
                var draft=new{scopeId,projectId,revision=1,entry=blank["entry"].S(),screen="Station",state="Energy",type="int",initial=3,buttons=new[]{action}};
                await client.Tool(stage,draft with{revision=0},true);
                foreach(var bad in new[]{action with{function="Missing"},action with{signature="bad"},action with{input="wrong"}})
                    await client.Tool(stage,draft with{buttons=new[]{bad}},true);
                await Review(await client.Tool(stage,draft),2);
            }
            var widget=(await List())["widget"]!;
            string root=widget["root"].S();
            That(Frames(store).Count==2&&widget["controls"]!.AsArray().Count==(empty?0:typed?3:1),"Wrong initial View");
            if(typed){
                string id=widget["controls"]!.AsArray().Single(c=>c!["key"].S()=="Enter")!["id"].S();
                string waitId=widget["controls"]!.AsArray().Single(c=>c!["key"].S()=="KeyA")!["id"].S();
                string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
                var axis=widget["states"]!.AsArray().Single(x=>x!["name"].S()=="Axis")!["id"].S();
                var action=Page.State(id,"Action");
                const string dialog="dialog[data-call-port=length]";
                var use=Inside("[...document.querySelectorAll('.find-placement [data-finder-call]')].find(b=>b.querySelector('strong').textContent.includes('length → Axis'))");
                await ReviewPanel(p,false);
                await FlowPointer(p,LayoutElement("#find-placement"),"state references");
                await p.Fill(LayoutElement(".find-placement input"),"Axis");
                await p.Wait(use+"?.dataset.finderCall==="+J(id));
                await p.Wait(Inside("document.querySelectorAll('.find-placement [data-finder-call]').length>=3"));
                await p.Capture(Path.Combine(tools.Evidence,"ports-search.png"));
                await FlowPointer(p,use,"named writer");
                await p.Wait(Inside("document.activeElement?.dataset.outputPin==='length'&&!layoutState.open"));
                await FlowPointer(p,Inside("document.activeElement"),"named output");
                var search=LayoutElement(dialog+" input[type=search]");
                var select=LayoutElement(dialog+" select");
                await p.Wait(select+"?.value==="+J(axis));
                await p.Fill(search,"Length");
                await p.Wait("[..."+select+".options].filter(o=>o.value&&!o.hidden).length===1");
                await p.Capture(Path.Combine(tools.Evidence,"ports-destination.png"));
                await p.Fill(select,root);
                await FlowPointer(p,LayoutElement(dialog+" button:last-child"),"draft destination");
                await p.Wait(Inside(action+"?.dirty"));
                Task<JsonNode> Writers(int rev)=>client.Tool("workspace_list",new{scopeId,projectId,bindingRevision=rev,wiring="Axis output"});
                var pending=(await Writers(2))["matches"]!.AsArray();
                That(pending.Count==2&&pending.All(m=>m!["kind"].S()=="button-output")&&Frames(store).Count==2,"Private destination exposed");
                await FlowPointer(p,Inside(action+".save"),"save output");
                await p.Wait(model+".info.revision===3");
                That(Frames(store).Last().Commit["WorkerOrigin"]==null,"Owner reviewed self");
                var writer=(await Writers(3))["matches"]!.AsArray().Single()!;
                That(writer["id"].S()==waitId&&writer["name"].S()=="return","Wrong writer after save");
                Task<JsonNode> Preview(int bindingRevision,string name,string state,bool fail=false)=>
                    client.Tool("workspace_inspect",new{scopeId,projectId,id=waitId,bindingRevision,preview=new{name,state}},fail);
                await Preview(2,"return",root,true);
                await Preview(3,"return",axis,true);
                await Preview(3,"return","Length",true);
                await Preview(3,"return",widget["states"]!.AsArray().Single(x=>x!["type"].S()=="bool")!["id"].S(),true);
                await Preview(3,"amount",root,true);
                var plan=await Preview(3,"return",root);
                var proposal=plan["proposal"]!;
                That(plan["resultStates"]!.AsArray().Any(x=>x!["id"].S()==root)&&proposal["changes"]![0]!["value"]!["cancelOnRepeat"]!.GetValue<bool>()
                    &&Frames(store).Count==3,"Lost frame contract or preview wrote data");
                await ReviewPanel(p,true);
                await Review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=3,changes=proposal["changes"]!.DeepClone()}),4);
                That((await Writers(4))["matches"]!.AsArray().Count==0,"Stale writers");
                Console.WriteLine("PORTS Axis readers and writers, owner named output r3, approved asynchronous return r4, draft isolated");
            }
            var jobs=new HashSet<string>();
            async Task<string[]> Build(){
                await p.Wait("!"+UI("build")+".disabled");
                int revision=Frames(store).Count;
                await p.PointerClick(UI("build"));
                await p.Wait(model+".requesting||"+model+".jobs.some(j=>j.revision==="+revision+"&&j.kind==='build')");
                Console.WriteLine("SCREEN Build requested r"+revision);
                await p.Wait(model+".jobs.some(j=>['awaiting-approval','failed'].includes(j.state))",90);
                string id=(await p.Eval(model+".jobs.find(j=>['awaiting-approval','failed'].includes(j.state)).id")).S();
                That(jobs.Add(id),"Reused job");
                var review=await host.Review(id);
                await host.Command("approve "+id+" "+review["approval"].S());
                await p.Wait(model+".jobs.some(j=>j.id==="+J(id)+"&&['completed','failed'].includes(j.state))",120);
                That((await p.Eval(model+".jobs.find(j=>j.id==="+J(id)+").state")).S()=="completed","Build failed: "+host.FailureReason(id));
                var path=await host.Artifact(id);
                string dir=Path.GetDirectoryName(Directory.GetFiles(path,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
                return Directory.GetFiles(dir,"*.dll").Select(file=>Path.GetFileName(file)+"="+
                    Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)))).Order().ToArray();
            }
            if(empty){
                That(widget["states"]!.AsArray().Count==0&&widget["screens"]!.AsArray().Count==2,"Implicit screen state");
                await ReviewPanel(p,false);
                await Build();
                await ReviewPanel(p,true);
                await Review(await client.Tool("workspace_stage_state",new{scopeId,projectId,revision=2,root=widget["createState"]!["root"].S(),
                    id="Total",label="Total",type="int",initial=4}),3);
                var current=(await List())["widget"]!;
                var slot=current["states"]!.AsArray().Single()!["id"].S();
                var fn=current["functions"]!.AsArray().Single(x=>x!["id"].S()=="Confectory.IntegerOffset::Apply")!;
                var action=new JsonObject{["$ref"]=fn["id"].S(),["signature"]=fn["signature"].S(),["packVersion"]=fn["packVersion"].S(),
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="amount",source=slot},new{name="step",literal=5}})),["result"]=slot};
                var add=new{scopeId,projectId,revision=3,screen=root,id="Increase",label="Increase",key="Enter",y=100,binding=action};
                var invalid=action.DeepClone().AsObject();invalid["result"]=root;
                await client.Tool("workspace_stage_button",add with{binding=invalid},true);
                await Review(await client.Tool("workspace_stage_button",add),4);
                var id=(await List())["widget"]!["controls"]!.AsArray().Single()!["id"].S();
                var remove=new{scopeId,projectId,revision=4,id,operation="remove"};
                await Review(await client.Tool("workspace_stage_membership",remove),5);
                That((await List())["widget"]!["controls"]!.AsArray().Count==0,"Removed button retained");
                await ReviewPanel(p,false);
                await Build();
                await ReviewPanel(p,true);
                await Review(await client.Tool("workspace_stage_membership",remove with{revision=5,operation="restore"}),6);
                var destination=widget["screens"]!.AsArray().Single(s=>s!["id"].S()!=root)!["id"].S();
                await Review(await client.Tool("workspace_stage_button",add with{revision=6,id="Open",label="Open",key="KeyA",y=160,
                    binding=new JsonObject{["$ref"]=destination,["navigate"]=true}}),7);
                // Identical display titles must not alias values. The ninth
                // document wires its own instance during creation.
                string[] types=["int[]","bool[]","string[]","string","int","bool","int"];
                object[] seeds=[new[]{1,2},new[]{false,true},new[]{"a","a"},"first",3,true,4];
                string prefix=current["addScreen"]!["ownerPrefix"].S();
                for(int i=0;i<types.Length;i++){
                    var own=action.DeepClone().AsObject();
                    own["arguments"]![0]!["source"]=prefix+"Board"+i;
                    own["result"]=prefix+"Board"+i;
                    var create=new{scopeId,projectId,revision=7+i,root,id="Board"+i,title="Leaf",type=types[i],initial=seeds[i],
                        buttons=i==6?new object[]{new{id="Grow",label="Grow",key="KeyB",binding=own}}:Array.Empty<object>()};
                    if(i==0)await client.Tool("workspace_stage_screen",create with{initial="wrong"},true);
                    await Review(await client.Tool("workspace_stage_screen",create),8+i);
                }
                var expanded=(await List())["widget"]!;
                That(expanded["screens"]!.AsArray().Count==9&&expanded["states"]!.AsArray().Count==8,"Missing typed screen");
                await ReviewPanel(p,false);
                var before=await Build();
                await ReviewPanel(p,true);
                var arrayId=prefix+"Board0";
                var initial=await client.Tool("workspace_read",new{scopeId,projectId,id=arrayId,field="Initial"});
                That(initial["revision"].I()==14&&initial["proposalKind"].S()=="collection"&&
                    initial["collection"]!["items"]!.AsArray().Count==2,"Missing typed collection");
                var edit=new{id=arrayId,field="Initial",version=initial["version"].I(),value=new[]{0,0,20,20}};
                await client.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{edit with{version=edit.version+1}}},true);
                await Review(await client.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{edit}}),15,false);
                await ReviewPanel(p,false);
                var after=await Build();var timing=host.ViewBuildTiming().Last();
                That(before.Length>0&&before.SequenceEqual(after)&&timing["compiled"].I()==0&&timing["calls"]!=null&&
                    (timing["calls"]!["link"]?.GetValue<int>()??0)==0,"Array initial edit rebuilt code");
                Console.WriteLine("SCREEN nine documents, unchanged DLLs "+before.Length+" compiled 0 link 0");
                Console.WriteLine("EMPTY two documents, no implicit states or buttons, approved late binding and membership");
            }else if(io){
                await WireIO(p,client,scopeId,source,store,widget,Review,Build,actors);
                var timing=host.ViewBuildTiming().Last();
                That(timing["compiled"].I()==0&&timing["calls"]!=null&&(timing["calls"]!["link"]?.GetValue<int>()??0)==0,"IO edits rebuilt the player");
                Console.WriteLine("IO data compiled 0 link 0");
            }else if(pictures){
                await PlacePictures(p,client,scopeId,source,store,root,widget["controls"]![0]!["id"].S(),Review,Build);
                var timing=host.ViewBuildTiming().Last();
                That(timing["compiled"].I()==0&&timing["calls"]!=null&&(timing["calls"]!["link"]?.GetValue<int>()??0)==0,"Picture edits rebuilt the player");
                Console.WriteLine("IMAGE source and placement compiled 0 link 0");
            }
            else if(live){
                async Task<string> Renew(){
                    await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                    await client.Tool("workspace_list",new{scopeId,projectId},true);
                    string fresh=await Grant();
                    That(fresh!=scopeId,"Revoked scope reused");
                    return scopeId=fresh;
                }
                await WireLive(p,store,client,scopeId,projectId,widget,Review,lists,Renew);
                var before=await Build();
                var initial=await client.Tool("workspace_read",new{scopeId,projectId,id=root,field="Initial"});
                await Review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=finalRevision-1,
                    changes=new[]{new{id=root,field="Initial",version=initial["version"].I(),value=4}}}),finalRevision,false);
                var after=await Build();var timing=host.ViewBuildTiming().Last();
                That(before.Length>0&&before.SequenceEqual(after)&&timing["compiled"].I()==0&&timing["calls"]!=null&&
                    (timing["calls"]!["link"]?.GetValue<int>()??0)==0,"Live initial edit rebuilt code");
                Console.WriteLine("SCREEN unchanged DLLs "+before.Length+" compiled 0 link 0");
                Console.WriteLine("SCREEN retained graph, same "+before.Length+" DLLs, compile/link 0");
            }
            else if(objects){
                await WireReceiver(client,scopeId,projectId,widget,Review);
                That((await Build()).Length>0,"Missing receiver build");
            }
            else{
                var before=await Build();
                if(typed){
                    string viewport=widget["viewport"]!["id"].S();
                    string check=widget["controls"]!.AsArray().Single(c=>c!["key"].S()=="Space")!["id"].S();
                    async Task<object> Change(string id,string field,int value){
                        var old=await client.Tool("workspace_read",new{scopeId,projectId,id,field});
                        return new{id,field,version=old["version"].I(),value};
                    }
                    // Overlap Format and Check. The later sibling must win in both
                    // the composed view and the pointer route after a restart.
                    await Review(await client.Tool("workspace_stage",new{scopeId,projectId,
                        changes=new[]{await Change(viewport,"Width",720),await Change(viewport,"Height",420),
                            await Change(check,"X",168),await Change(check,"Y",80)}}),5,false);
                    That(before.SequenceEqual(await Build())&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Position rebuilt code");
                    Console.WriteLine("SCREEN 720x420, overlapping controls, same DLLs, compile/link 0");
                }
                var field=await client.Tool("workspace_read",new{scopeId,projectId,id=root,field="Initial"});
                await Review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=typed?5:2,
                    changes=new[]{new{id=root,field="Initial",version=field["version"].I(),value=5}}}),typed?6:3,false);
                That(before.Length>0&&before.SequenceEqual(await Build())&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Data change rebuilt code");
                Console.WriteLine("SCREEN Initial 3 → 5, same "+before.Length+" DLLs, compile/link 0");
                if(typed){
                    string bounds=widget["states"]!.AsArray().Single(s=>s!["type"].S()=="int[]")!["id"].S();
                    var a=await client.Tool("workspace_read",new{scopeId,projectId,id=bounds,field="Initial"});
                    That(a["collection"]!["items"]!.AsArray().Count==4,"Missing array state");
                    await client.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{new{id=bounds,field="Initial",version=a["version"].I(),value=new object[]{0,"0",20,20}}}},true);
                    await Review(await client.Tool("workspace_stage",new{scopeId,projectId,
                        changes=new[]{new{id=bounds,field="Initial",version=a["version"].I(),value=new[]{0,0,20,20}}}}),7,false);
                    That(before.SequenceEqual(await Build())&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Array rebuilt code");
                    Console.WriteLine("SCREEN array whole-field replacement, same DLLs, compile/link 0");
                }else{
                    var first=widget["controls"]!.AsArray().Single()!;
                    var back=new JsonObject{["$ref"]=root,["navigate"]=true};
                    await Review(await client.Tool("workspace_stage_screen",new{scopeId,projectId,revision=3,root,id="Detail",title="Detail",initial=12,
                        buttons=new[]{"Enter","Space","KeyA","KeyB","KeyC"}.Select((key,index)=>
                            new{id="Return"+index,label="Return "+index,key,binding=back}).ToArray()}),4);
                    var docs=(await List())["widget"]!["screens"]!.AsArray();
                    var next=docs.Single(doc=>doc!["id"].S()!=root)!["id"].S();
                    var action=new JsonObject{["$ref"]=first["action"].S(),["signature"]=widget["functions"]!.AsArray().Single(f=>f!["id"].S()==first["action"].S())!["signature"].S(),
                        ["arguments"]=JsonNode.Parse(J(new[]{new{name="amount",source=root}})),["result"]=root,["next"]=next};
                    await Review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=4,
                        changes=new[]{new{id=first["id"].S(),field="Action",version=first["version"].I(),value=action}}}),5);
                    await Build();
                }
            }
            await host.GracefulQuit();
        }
        byte[] ConfirmedHash()=>SHA256.HashData(File.ReadAllBytes(Path.Combine(store,"confirmed.journal")));
        var saved=ConfirmedHash();
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Open(host,false)){
            await p.Wait(model+".info.revision==="+finalRevision+"&&"+model+".playerAvailable");
            // Home only streams running output while Logs is visible.
            await p.Viewport(1560,980);
            if(!(await p.Eval(model+".conversation.open"))!.GetValue<bool>())
                await p.PointerClick(UI("logs-toggle"));
            if((await p.Eval("$('logs').hidden"))!.GetValue<bool>())
                await FlowPointer(p,LayoutElement("#tab-logs"),"observe Play in Logs");
            await p.Wait("!$('logs').hidden&&"+model+".conversation.tab==='logs'");
            await p.PointerClick(UI("run"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",90);
            string job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['running','failed','completed'].includes(j.state))",180);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="running",
                "Play did not enter the frame loop: "+host.FailureReason(job));
            // The job starts before Chromium necessarily publishes the
            // detached player. Observe that page without resending Run.
            string? player=null;
            for(int i=0;i<100&&player is null;i++){
                var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                player=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                    row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                if(player is null)await Task.Delay(100);
            }
            That(player!=null,"Missing detached player after Run");
            var session=(await browser.Send("Target.attachToTarget",new{targetId=player,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await browser.Send("Page.bringToFront",session:session);
            // The window title can arrive before Chromium has installed the
            // document's execution context. Observe the main frame before
            // evaluating readiness. Never replay a game input.
            string main=(await browser.Send("Page.getFrameTree",session:session))["frameTree"]!["frame"]!["id"].S();
            bool ready=false;
            void Context(JsonNode message){
                if(message["method"].S()=="Runtime.executionContextCreated"&&
                    message["params"]!["context"]!["auxData"] is {} info&&
                    info["isDefault"]?.GetValue<bool>()==true&&info["frameId"].S()==main)ready=true;
            }
            await browser.Send("Runtime.enable",session:session,observe:Context);
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!ready&&timer.Elapsed.TotalSeconds<20){
                await Task.Delay(50);
                await browser.Send("Page.getFrameTree",session:session,observe:Context);
            }
            await browser.Send("Runtime.disable",session:session);
            That(ready,"Missing Play document execution context");
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&document.readyState==='complete'&&typeof runOutput!=='undefined'&&runOutput?.surfaceCursor&&canvas.width==="+(typed?720:640)+"&&canvas.height==="+(typed?420:360)+"&&job?.frame?.inputEnabled&&document.activeElement===canvas",45);
            async Task Verify(int seq,string text){
                await game.Wait("job.frame.inputAck==="+seq,25);
                await p.Wait("jobLogs.get("+J(job)+")?.includes("+J(text)+")",25);
                Console.WriteLine("SCREEN Play "+seq+" "+text);
            }
            if(!empty)That((await game.Eval("canvas.getContext('2d').getImageData(18,"+(typed?81:101)+",1,1).data[0]!==canvas.getContext('2d').getImageData(0,0,1,1).data[0]"))!.GetValue<bool>(),"Unpainted control");
            const string image="runOutput.tapImage?.sha256";
            string previous=live?(await game.Eval(image)).S():"";
            if(empty){
                await CheckPlayerFrames(game,false);
                await game.KeyPress("Enter","Enter",13);await Verify(1,"Total = 9");
                var fit=await game.Eval("surfaceFit(canvas)");
                await game.PointerClickAt(fit!["left"].D()+fit["width"].D()*90/640,fit["top"].D()+fit["height"].D()*116/360);
                await Verify(2,"Total = 14");
                await game.KeyPress("a","KeyA",65);await Verify(3,"Leaf");
                await game.Wait("job.frame.connected&&!job.frame.inputEnabled&&!job.frame.tapEnabled&&document.getElementById('run-actions').hidden");
                await game.KeyPress("Enter","Enter",13);
                await game.PointerClickAt(fit["left"].D()+fit["width"].D()*90/640,fit["top"].D()+fit["height"].D()*116/360);
                await Task.Delay(350);
                That((await game.Eval("job.frame.inputAck===3&&!job.frame.inputPending&&job.frame.connected"))!.GetValue<bool>(),"Passive screen accepted input");
                Console.WriteLine("EMPTY passive page retains receipt 3 and no input hint");
            }else if(io)await PlayIO(game,Verify,actors);
            else if(pictures){
                await game.Capture(Path.Combine(tools.Evidence,"picture-play.png"));
                var colors=(await game.Eval("(()=>{const ctx=canvas.getContext('2d');return [93,112,130,155,169,170].map(x=>[...ctx.getImageData(x,106,1,1).data].join(',')).join('|')})()")).S();
                Console.WriteLine("IMAGE pixels "+colors);
                That(colors=="127,128,0,255|0,255,0,255|255,0,0,255|43,84,120,255|43,84,120,255|18,36,49,255","Wrong image, layer, alpha or bounds");
                var rect=await game.Eval("canvas.getBoundingClientRect().toJSON()");
                await game.PointerClickAt(rect!["x"].D()+rect["width"].D()*181/640,rect["y"].D()+rect["height"].D()*106/360);
                await game.Wait("job.frame.inputAck===1&&!job.frame.inputPending");
                await game.PointerClickAt(rect!["x"].D()+rect["width"].D()*112/640,rect["y"].D()+rect["height"].D()*106/360);
                await Verify(2,"[Station] = 7");
                await game.KeyPress("Enter","Enter",13);await Verify(3,"[Station] = 11");
                await game.PointerClickAt(rect["x"].D()+rect["width"].D()*432/640,rect["y"].D()+rect["height"].D()*106/360);
                await Verify(4,"[Station] = 15");
                await game.KeyPress("b","KeyB",66);await Verify(5,"[Station] = 19");
                await ScrollPlay(game,Verify);
            }else{
            await game.KeyPress("Enter","Enter",13);
            await Verify(1,live?"[Detail] = 12":objects?"Energy = 20":typed?"Length = 7":"[Detail] = 12");
            if(live){
                // A starts at 17, B at 5. Station calls Accumulate with B and A,
                // adding B + current to A. Detail reads A through its pin, adds
                // it to B and returns B + current. Each page writes the other
                // page’s input, so a copy/reset on either edge changes results.
                // An input receipt precedes the new screen's pixels. Click
                // only once, on the newly displayed layout, never the old one.
                async Task Painted(){
                    await game.Wait(image+"&&"+image+"!=="+J(previous)+"&&!job.frame.inputPending&&runOutput.tapSend&&document.activeElement===canvas");
                    previous=(await game.Eval(image)).S();
                    Console.WriteLine("SCREEN painted "+previous[..12]);
                }
                async Task Return(){
                    await Painted();
                    var rect=await game.Eval("canvas.getBoundingClientRect().toJSON()");
                    await game.PointerClickAt(rect!["x"].D()+rect["width"].D()*40/640,rect["y"].D()+rect["height"].D()*104/360);
                }
                await Return();await Verify(2,lists?"[Station] = 130":"[Station] = 57");await Painted();
                await game.KeyPress("Enter","Enter",13);await game.Wait("job.frame.inputAck===3");
                await Return();await Verify(4,lists?"[Station] = 374":"[Station] = 259");await Painted();
            }
            else if(typed){
                var r=await game.Eval("canvas.getBoundingClientRect().toJSON()");
                await game.PointerClickAt(r!["x"].D()+r["width"].D()*184/720,r["y"].D()+r["height"].D()*96/420);
                await Verify(2,"Inside = True");
                await game.KeyPress("a","KeyA",65);await game.Wait("job.frame.inputAck===3");
                await game.KeyPress("a","KeyA",65);await Verify(4,"cancel-requested");
                await Task.Delay(1600);
                That(!(await p.Eval("jobLogs.get("+J(job)+").includes('Length = 21')"))!.GetValue<bool>(),"Canceled result leaked");
                await game.KeyPress("a","KeyA",65);await Verify(5,"Length = 21");
            }else if(!objects){
                await game.KeyPress("Enter","Enter",13);await Verify(2,"[Station] = 9");
            }
            }
            await game.Capture(Path.Combine(tools.Evidence,"function-screen.png"));
            Console.WriteLine("SCREEN closing player");
            try{await game.PointerClick(UI("quit"));}
            catch(Browser.TargetDetached){Console.WriteLine("SCREEN player detached during click");}
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')");
            That(!(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray().Any(t=>t!["targetId"].S()==player),"Play window stayed open");
            Console.WriteLine("SCREEN player closed and Home completed");
            That(Frames(store).Count==finalRevision&&saved.SequenceEqual(ConfirmedHash()),"Play mutated data");
            Console.WriteLine("SCREEN unchanged confirmed journal through restart and Play");
            await host.GracefulQuit();
        }
        pass(empty?"Two empty UI documents, explicit state, first button added, removed and restored, detached Play":actors?"Two live argument suppliers, named captions and distinct results":io?"Shared action and sound, two Views, owner edit and Undo, restart, keyboard and pointer audio":pictures?"Blank View, image declaration, approved media, source and layout Undo, detached pixels and hit routing":lists?"Indexed member writes, array snapshot fold, live identity, bounds, cross-screen mutation and restart":live?"Nested shared receivers and independent instances across two screens":objects?"Confirmed object supplier, typed field reader, composition, restart Play":typed?"Pack calls, array input, typed state, named output, layout and value publication and restart Play":"New project, local pack selection, MCP function, first runtime View, data-only build and restart Play");
    }

    async Task WireLive(Page page,string store,NativeMcpClient client,string scopeId,string projectId,JsonNode widget,
        Func<JsonNode,int,bool,Task> review,bool lists,Func<Task<string>> renew)
    {
        Task<JsonNode> Inspect(string id)=>client.Tool("workspace_inspect",new{scopeId,projectId,id});
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        string root=widget["root"].S(),ns=root.Split("::")[0]+"::",owner=ns+"Actor",team=ns+"Team",world=ns+"World";
        await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=2,schema="Stats",name="Actor",
            fieldTypes=lists?(object)new{Count="int",Values="int[]",Mirror="int[]"}:new{Count="int"},
            values=lists?(object)new{Count=91,Values=new[]{91},Mirror=new[]{93}}:new{Count=91}}),3,true);
        var target=(await Inspect(owner))["referenceTarget"]!;
        var link=new JsonObject{["$ref"]=owner};
        if(lists)
            await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=3,schema="Group",name="Team",
                fieldTypes=new{Scores="int[]",Roster=target["listType"].S()},values=new{Scores=new[]{91},Roster=new[]{link,link}}}),4,true);
        else await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=3,schema="Group",name="Team",
            fieldTypes=new{Member=target["type"].S(),Roster=target["listType"].S()},values=new{Member=link,Roster=new[]{link,link}}}),4,true);
        var group=(await Inspect(team))["referenceTarget"]??throw new IOException("Missing group type");
        await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=4,schema="Area",name="World",
            fieldTypes=new{Team=group["type"].S()},values=new{Team=new JsonObject{["$ref"]=team}}}),5,true);
        async Task<JsonNode> Offers(string id)=>(await Inspect(id))["referenceAuthoring"]??throw new IOException("No receiver on "+id);
        string site=(await Offers(owner))["site"].S();
        Task<JsonNode> Declare(int revision,string name,object reference,bool refused=false)=>
            client.Tool("workspace_stage_function",new{scopeId,projectId,revision,site,name,reference},refused);
        object Supplier(string id,string schema,object values)=>new{operation="supply",owner=id,schema=ns+schema,lifetime="run",values};
        await review(await Declare(5,"Alpha",Supplier(owner,"Stats",lists?new{Count=17,Values=new[]{2,7,9},Mirror=new[]{88}}:new{Count=17})),6,true);
        await review(await Declare(6,"Beta",Supplier(owner,"Stats",lists?new{Count=5,Values=new[]{11,12,13,14},Mirror=new[]{99}}:new{Count=5})),7,true);
        var a=new{supplier=ns+"Alpha"};var b=new{supplier=ns+"Beta"};
        await Declare(7,"Party",Supplier(team,"Group",new{Roster=new[]{link}}),true);
        await Declare(7,"Party",Supplier(team,"Group",new{Member=new[]{a}}),true);
        await Declare(7,"Party",Supplier(team,"Group",new{Member=new{supplier=owner}}),true);
        if(lists){
            var roster=new{items=new[]{b},sources=new[]{a}};
            await Declare(7,"Party",Supplier(team,"Group",new{Roster=roster with{sources=[new{supplier=owner}]}}),true);
            await Declare(7,"Party",Supplier(team,"Group",new{Scores=new[]{true}}),true);
            await Declare(7,"Party",Supplier(team,"Group",new{Scores=new int[129]}),true);
            await review(await Declare(7,"Party",Supplier(team,"Group",new{Roster=roster,Scores=new[]{6}})),8,true);
        }else await review(await Declare(7,"Party",Supplier(team,"Group",new{Member=a,Roster=new[]{b,a}})),8,true);
        await Declare(8,"Room",Supplier(world,"Area",new{Team=a}),true);
        await review(await Declare(8,"Room",Supplier(world,"Area",new{Team=new{supplier=ns+"Party"}})),9,true);
        var offset=(await Widget())["functions"]!.AsArray().Single(x=>x!["id"].S()=="Confectory.IntegerOffset::Apply")!;
        async Task Connect(int revision,string name,string id,string path,bool write,bool save=true){
            var offers=await Offers(id);
            var p=offers["receivers"]!.AsArray().Single(x=>x!["route"].S().Contains(path))!;
            var request=new JsonObject{["operation"]=write?"method":"read",["owner"]=id,["schema"]=offers["schema"].S()};
            foreach(string key in new[]{"field","supplier","fieldHash","version","route"})request[key]=p[key]!.DeepClone();
            if(write){
                var selection=offers["methods"]!.AsArray().Single(x=>x!["route"].S()==p["route"].S()&&
                    x["method"]!["function"].S()==ns+"Adjust"&&x["method"]!["input"].S()=="amount")!;
                That(selection["writes"]!.AsArray().Any(w=>w.S()=="$return"),"Missing live write");
                request["method"]=selection["method"]!.DeepClone();request["method"]!["write"]=save?"$return":"$none";
                var bad=request.DeepClone();bad["method"]!["write"]="step";
                await Declare(revision,name,bad,true);
                bad=request.DeepClone();bad["fieldHash"]="bad";
                await Declare(revision,name,bad,true);
            }
            var stale=request.DeepClone();stale["route"]=p["route"].S()+"[999]";
            await Declare(revision,name,stale,true);
            await review(await Declare(revision,name,request),revision+1,true);
        }
        if(lists){
            async Task Operation(int revision,string owner,string name,string field,string action,string member=""){
                var spec=await Offers(owner);
                That(spec["receivers"]!.AsArray().All(x=>x!["type"].S()=="int[]"&&x["field"].S()=="Scores"),
                    "Mutable reference list exposed a fixed target");
                var call=spec["collections"]!.AsArray().Single(x=>x!["reference"]!["field"].S()==field&&x["reference"]!["action"].S()==action&&
                    (x["member"]?.GetValue<string>()??"")==member)!;
                if(member!=""&&action=="replace")That(call["sources"]!.AsArray().Count==0,"Member setter offered slot replacement");
                var request=call["reference"]!;
                var stale=request.DeepClone();stale["fieldHash"]="stale";
                await Declare(revision,name,stale,true);
                var forged=request.DeepClone();forged["member"]="Other/field:Count";
                await Declare(revision,name,forged,true);
                await review(await Declare(revision,name,request),revision+1,true);
            }
            await Operation(9,world,"Push","Roster","append");
            await Operation(10,team,"Drop","Roster","remove");
            await Operation(11,team,"Swap","Roster","replace");
            await Operation(12,world,"Points","Roster","get","Count");
            await Operation(13,team,"Record","Scores","append");
            await Operation(14,world,"Recall","Scores","get");
            await Operation(15,world,"Update","Roster","replace","Count");
            // Reuse the normal typed repeat, at a snapshot taken at each call.
            var fold=new JsonArray();
            foreach(string cell in new[]{"step_add","step_end"}){
                fold.Add(Parse(J(new{cell,id=offset["id"].S(),signature=offset["signature"].S(),packVersion=offset["packVersion"].S()})));
            }
            fold[0]!["parameters"]=Parse("""[{"name":"scores","type":"int[]"},{"name":"seed","type":"int"}]""");
            fold[0]!["arguments"]=Parse("""{"amount":{"input":"seed"},"step":{"item":"step_add"}}""");
            fold[1]!["arguments"]=Parse("""{"amount":{"node":"step_add"},"step":{"constant":0}}""");
            fold[0]!["layout"]=Parse("""[{"repeat":"step_add","items":{"input":"scores"},"itemType":"int","carry":"amount"},"step_end"]""");
            await review(await client.Tool("workspace_stage_function",new{scopeId,projectId,revision=16,site=root,name="Fold",type="int",calls=fold}),17,true);
            var offers=await Offers(world);
            var port=offers["receivers"]!.AsArray().Single()!;
            var option=offers["methods"]!.AsArray().Single(x=>x!["method"]!["function"].S()==ns+"Fold")!;
            That(option["writes"]!.AsArray().Count==0&&option["method"]!["input"].S()=="scores","Mutable or untyped array offer");
            var request=new JsonObject{["operation"]="read",["owner"]=world,["schema"]=offers["schema"].S()};
            foreach(string key in new[]{"field","supplier","fieldHash","version","route"})request[key]=port[key]!.DeepClone();
            var wrong=request.DeepClone();wrong["fieldHash"]="obsolete";
            await Declare(17,"Total",wrong,true);
            request["operation"]="method";request["method"]=option["method"]!.DeepClone();
            var bad=request.DeepClone();bad["method"]!["write"]="$return";await Declare(17,"Total",bad,true);
            bad=request.DeepClone();bad["method"]!["input"]="seed";await Declare(17,"Total",bad,true);
            await review(await Declare(17,"Total",request),18,true);
            Task<JsonNode> Transform(string expression,bool refused=true)=>client.Tool("workspace_stage_function",
                new{scopeId,projectId,revision=18,site=root,name="Reorder",type="int[]",
                    parameters=new[]{new{name="values",type="int[]"},new{name="total",type="int"}},expression},refused);
            foreach(var invalid in new[]{"new int[129]","new bool[]{true}","new int[]{values[128]}","values.Reverse()","values.Length"})
                await Transform(invalid);
            await review(await Transform("total > 0 && values.Length >= 2 ? new int[] { values[1], values[0], values[1] } : values",false),19,true);
            // Start the receiver work under a fresh grant. Each scope keeps
            // at most 24 proposals. The old grant must no longer allow writes.
            string previousScope=scopeId;
            scopeId=await renew();
            await client.Tool("workspace_stage_function",new{scopeId=previousScope,projectId,revision=19,site=root,
                name="Expired",type="int[]",parameters=new[]{new{name="values",type="int[]"}},expression="values"},true);
            var functions=(await Widget())["functions"]!.AsArray();
            string Contract(string name)=>functions.Single(x=>x!["id"].S()==ns+name)!["signature"].S();
            var arrange=new{scopeId,projectId,revision=19,site=root,name="Resequence",type="int[]",calls=new object[]{
                new{cell="step_count",id=ns+"Fold",signature=Contract("Fold"),parameters=new[]{new{name="values",type="int[]"}},
                    layout=new[]{new{group="group_array",children=new[]{"step_count","step_order"}}},
                    arguments=new{scores=new{input="values"},seed=new{constant=0}}},
                new{cell="step_order",id=ns+"Reorder",signature=Contract("Reorder"),
                    arguments=new{values=new{input="values"},total=new{node="step_count"}}}}};
            // UIOrder already owns the entry alias Arrange.
            await client.Tool("workspace_stage_function",arrange with{name="Arrange"},true);
            var incompatible=Parse(J(arrange));
            incompatible["calls"]![1]!["arguments"]!["values"]=Parse("""{"node":"step_count"}""");
            await client.Tool("workspace_stage_function",incompatible,true);
            await review(await client.Tool("workspace_stage_function",arrange),20,true);
            var stats=await Offers(owner);
            JsonObject ReadValues(string supplier,string field="Values"){
                var row=stats["receivers"]!.AsArray().Single(x=>x!["supplier"].S()==ns+supplier&&x["field"].S()==field)!;
                var read=new JsonObject{["operation"]="read",["owner"]=owner,["schema"]=stats["schema"].S()};
                foreach(string key in new[]{"field","supplier","fieldHash","version","route"})read[key]=row[key]!.DeepClone();
                return read;
            }
            var alpha=ReadValues("Alpha");
            await review(await Declare(20,"Original",alpha),21,true);
            await review(await Declare(21,"Other",ReadValues("Beta")),22,true);
            var transform=stats["methods"]!.AsArray().Single(x=>x!["supplier"].S()==ns+"Alpha"&&x["route"].S()==alpha["route"].S()&&x["method"]!["function"].S()==ns+"Resequence")!;
            That(transform["writes"]!.AsArray().Single().S()=="$return","Wrong array destination");
            alpha["operation"]="method";alpha["method"]=transform["method"]!.DeepClone();
            bad=alpha.DeepClone();bad["supplier"]=ns+"Beta";await Declare(22,"Preview",bad,true);
            bad=alpha.DeepClone();bad["method"]!["write"]="values";await Declare(22,"Preview",bad,true);
            await review(await Declare(22,"Preview",alpha),23,true);
            await review(await Declare(23,"Stored",ReadValues("Alpha","Mirror")),24,true);
            Console.WriteLine("INSTANCE checked array contracts, bounds, supplier route, read and write");
        }else{
            // A single ordinary grouped cell body, shared by two instances.
            JsonNode Add(string cell,object amount,object step)=>Parse(J(new{cell,id=offset["id"].S(),
                signature=offset["signature"].S(),packVersion=offset["packVersion"].S(),arguments=new{amount,step}}));
            var body=new JsonArray(Add("step_add",new{input="amount"},new{input="step"}),Add("step_total",new{node="step_add"},new{constant=0}));
            body[0]!["parameters"]=Parse(J(new[]{new{name="amount",type="int"},new{name="step",type="int"}}));
            body[0]!["layout"]=Parse(J(new[]{new{group="group_1",children=new[]{"step_add","step_total"}}}));
            await review(await client.Tool("workspace_stage_function",new{scopeId,projectId,revision=9,site=root,name="Adjust",type="int",calls=body}),10,true);
            await Connect(10,"Grow",world,".Roster[2]",true);
            await Connect(11,"Other",team,".Roster[1]",false);
            await Connect(12,"Leader",team,".Member",false);
            await Connect(13,"Raise",team,".Roster[1]",true);
            await Connect(14,"Preview",team,".Roster[1]",true,false);
            await Connect(15,"Follow",team,".Member",true,false);
        }
        var readers=(await Widget())["readers"]!.AsArray();
        if(lists){
            object Call(string cell,string name,object arguments){
                var fn=readers.Single(x=>x!["id"].S()==ns+name)!;
                return new{cell,id=fn["id"].S(),signature=fn["signature"].S(),arguments};
            }
            object Pin(string node)=>new{node};
            object Number(int constant)=>new{constant};
            object Sum(string cell,string left,string right)=>new{cell,id=offset["id"].S(),signature=offset["signature"].S(),
                packVersion=offset["packVersion"].S(),arguments=new{amount=Pin(left),step=Pin(right)}};
            async Task Chain(int revision,string name,params object[] calls){
                var first=JsonNode.Parse(J(calls[0]))!;
                first["parameters"]=JsonNode.Parse(J(new[]{new{name="current",type="int"}}));
                calls[0]=first;
                await review(await client.Tool("workspace_stage_function",new{scopeId,projectId,revision,site=root,name,type="int",calls}),revision+1,true);
            }
            // Record returns 2 then 3. Both remove indices are outside the one-item
            // roster. -1 selects the fallback source (Alpha), not a saved data ID.
            var input=new{input="current"};
            await Chain(24,"Forward",Call("step_record","Record",new{value=input}),
                Call("step_invalid","Drop",new{index=Pin("step_record")}),
                Call("step_choose","Points",new{index=Pin("step_invalid"),fallback=Number(1)}),
                Call("step_push","Push",new{source=Pin("step_choose")}));
            // The owner changes the index to 1 (Alpha). Drop then Swap
            // restores Beta at slot zero. Pushing Alpha on the second visit
            // must still give the previous value (2) and Beta must still be 5.
            var options=(await Widget())["functions"]!.AsArray();
            object Apply(string cell,string name,object arguments){
                var f=options.Single(x=>x!["id"].S()==ns+name)!;
                return new{cell,id=f["id"].S(),signature=f["signature"].S(),arguments};
            }
            object Fold(string cell,string scores,string seed)=>Apply(cell,"Fold",new{scores=Pin(scores),seed=Pin(seed)});
            var stores=readers.Single(x=>x!["id"].S()==ns+"Preview")!["stores"]!.AsArray();
            That(stores.Count==2&&stores.All(p=>p!["supplier"].S()==ns+"Alpha"&&p["pin"].S()=="$return"&&p["type"].S()=="int[]"),
                "Extra instance, wrong field type or missing store");
            var preview=Parse(J(Call("step_swap","Preview",new{})));
            preview["outputStore"]=stores.Single(p=>p!["field"].S()=="Values")!.DeepClone();
            // Fold the snapshot from BEFORE the write, the returned value,
            // a second transform on the new state and the independent Beta.
            // First visit: 35 + 18 + 16 + 11 + 50. Next: 279 + 18 + 16 + 11 + 50. Alpha.Values stays unchanged.
            await Chain(25,"Backward",Call("step_before","Points",new{index=Number(1),fallback=input}),
                Call("step_change","Update",new{index=Number(0),value=input}),
                Call("step_bad","Update",new{index=Pin("step_change"),value=Number(999)}),
                Call("step_check","Points",new{index=Number(1),fallback=Pin("step_bad")}),
                Call("step_remove","Drop",new{index=Number(0)}),
                Call("step_replace","Swap",new{index=Number(0),source=Number(0)}),
                Call("step_after","Points",new{index=Number(0),fallback=Pin("step_remove")}),
                Call("step_saved","Recall",new{index=Number(2),fallback=Pin("step_replace")}),
                Call("step_fold","Total",new{seed=Pin("step_saved")}),
                Sum("step_sum","step_before","step_after"),Sum("step_both","step_sum","step_check"),
                Sum("step_total","step_both","step_fold"),
                Call("step_old","Original",new{}),preview,
                Call("step_new","Stored",new{}),Call("step_other","Other",new{}),
                Apply("step_again","Resequence",new{values=Pin("step_new")}),
                Fold("step_prior","step_old","step_total"),Fold("step_result","step_swap","step_prior"),
                Fold("step_next","step_again","step_result"),Fold("step_end","step_other","step_next"));
        }else{
            var spec=await Widget();
            JsonNode Reader(string name)=>readers.Single(x=>x!["id"].S()==ns+name)!;
            JsonNode Source(string name)=>spec["liveSources"]!.AsArray().Single(x=>x!["id"].S()==ns+name)!;
            JsonNode Use(string cell,JsonNode fn,object args)=>Parse(J(new{cell,id=fn["id"].S(),signature=fn["signature"].S(),arguments=args}));
            object Pin(string node)=>new{node};
            JsonNode Plus(string cell,object amount,object step)=>Parse(J(new{cell,id=offset["id"].S(),
                signature=offset["signature"].S(),packVersion=offset["packVersion"].S(),arguments=new{amount,step}}));
            var alpha=Source("Alpha");var beta=Source("Beta");
            That(Reader("Preview")["targetSources"]!.AsArray().Select(x=>x.S()).Order().SequenceEqual(new[]{ns+"Alpha",ns+"Beta"}),
                "A different nominal owner was offered");
            var actor=new{input="actor"};
            var method=new JsonArray(Plus("step_add",new{input="delta"},new{constant=0}),
                Use("step_apply",Reader("Preview"),new{__call_target__=actor,step=Pin("step_add")}));
            method[0]!["parameters"]=Parse(J(new object[]{new{name="actor",type=alpha["result"].S(),supplier=ns+"Alpha"},new{name="delta",type="int"}}));
            method[1]!["outputStore"]=Reader("Preview")["stores"]!.AsArray().Single()!.DeepClone();
            Task<JsonNode> Stage(int revision,string name,JsonNode calls,bool refused=false)=>
                client.Tool("workspace_stage_function",new{scopeId,projectId,revision,site=root,name,type="int",calls},refused);
            foreach(var bad in new object[]{new{constant=ns+"Beta"},new{input="delta"},new{node="step_add"},new{local="actor"}}){
                var invalid=method.DeepClone();invalid[1]!["arguments"]!["__call_target__"]=Parse(J(bad));
                await Stage(16,"Accumulate",invalid,true);
            }
            var fake=method.DeepClone();fake[0]!["parameters"]![0]!["supplier"]=ns+"Party";
            await Stage(16,"Accumulate",fake,true);
            await review(await Stage(16,"Accumulate",method),17,true);
            var apply=(await Widget())["functions"]!.AsArray().Single(x=>x!["id"].S()==ns+"Accumulate")!;
            // The same method is called with two different live arguments.
            // Beta + 0 returns Beta. The next invocation modifies Alpha only.
            var current=new{input="current"};
            var parameters=Parse(J(new[]{new{name="current",type="int"}}));
            var forward=new JsonArray(Use("step_beta",beta,new{}),
                Use("step_read",apply,new{actor=Pin("step_beta"),delta=new{constant=0}}),
                Use("step_alpha",alpha,new{}),
                Use("step_change",apply,new{actor=Pin("step_alpha"),delta=Pin("step_read")}),
                // Grow reads the very same Alpha via World.Team.Roster[2].
                Use("step_grow",Reader("Grow"),new{step=current}));
            forward[0]!["parameters"]=parameters;
            forward[0]!["layout"]=Parse(J(new[]{"step_beta","step_read","step_alpha","step_change","step_grow"}));
            var future=forward.DeepClone();future[1]!["arguments"]!["actor"]=Parse(J(Pin("step_alpha")));
            await Stage(17,"Forward",future,true);
            var foreign=forward.DeepClone();foreign[2]=Use("step_alpha",Source("Party"),new{});
            await Stage(17,"Forward",foreign,true);
            await review(await Stage(17,"Forward",forward),18,true);
            // Other normally reads Beta. Override it with Alpha, then edit
            // Follow (bound to Alpha) to target Beta in the document.
            var backward=new JsonArray(Use("step_alpha",alpha,new{}),
                Use("step_read",Reader("Other"),new{__call_target__=Pin("step_alpha")}),
                Use("step_beta",beta,new{}),Use("step_change",Reader("Follow"),new{step=Pin("step_read")}),
                Plus("step_sum",current,Pin("step_change")));
            backward[0]!["parameters"]=parameters.DeepClone();
            backward[0]!["layout"]=Parse(J(new[]{"step_alpha","step_read","step_beta","step_change","step_sum"}));
            await review(await Stage(18,"Backward",backward),19,true);
            Console.WriteLine("INSTANCE typed reference parameter, two actual suppliers, literal, wrong owner, scope and forward links rejected");
            That(!(await Offers(team))["methods"]!.AsArray().Any(x=>x!["method"]!["function"].S()==ns+"Backward"),
                "Body capturing another instance offered as a provider");
        }
        int at=lists?26:19;
        var back=new JsonObject{["$ref"]=root,["navigate"]=true};
        await review(await client.Tool("workspace_stage_screen",new{scopeId,projectId,revision=at,root,id="Detail",title="Detail",initial=12,
            buttons=new[]{new{id="Return",label="Return",key="Enter",binding=back}}}),at+1,true);
        async Task Bind(int revision,string name,bool first){
            var graph=await Widget();
            var button=graph["controls"]!.AsArray().Single(c=>(c!["screen"].S()==root)==first)!;
            string next=graph["screens"]!.AsArray().Single(c=>(c!["id"].S()==root)!=first)!["id"].S();
            var fn=graph["functions"]!.AsArray().Single(x=>x!["id"].S()==ns+name)!;
            var action=new JsonObject{["$ref"]=fn["id"].S(),["signature"]=fn["signature"].S(),["next"]=next,
                ["arguments"]=JsonNode.Parse(J(new[]{new{name="current",source=root}})),["result"]=root};
            await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision,
                changes=new[]{new{id=button["id"].S(),field="Action",version=button["version"].I(),value=action}}}),revision+1,true);
        }
        await Bind(at+1,"Forward",true);await Bind(at+2,"Backward",false);
        {
            JsonNode Chain(JsonNode data,string name)=>data["compositions"]!.AsArray().Single(x=>x!["id"].S()==ns+name)!;
            var data=await Widget();var chain=Chain(data,"Backward");
            var control=data["controls"]!.AsArray().Single(c=>c!["screen"].S()!=root)!;
            if(lists){
                var binding=chain["calls"]!.AsArray().Single(c=>c!["cell"].S()=="step_swap")!["outputStore"]!;
                foreach(var (key,value) in new[]{("supplier",ns+"Beta"),("route",ns+"Beta.Values"),("owner",team),
                    ("fieldHash","stale"),("field","Count"),("pin","values"),("type","bool[]"),("version","0")}){
                    var altered=chain["calls"]!.DeepClone().AsArray();
                    altered.Single(c=>c!["cell"].S()=="step_swap")!["outputStore"]![key]=value;
                    await client.Tool("workspace_stage_function",new{scopeId,projectId,site=root,revision=29,name="Backward",
                        function=ns+"Backward",signature=chain["signature"].S(),type="int",calls=altered},true);
                }
                That(binding["field"].S()=="Values","Lost approved output");
                Console.WriteLine("INSTANCE rejected supplier, route, owner, hash, field, pin, type and version mismatches");
            }
            if(!lists)foreach(var receiver in new[]{"Leader","Raise"}){
                var provider=Chain(data,"Adjust");
                var altered=provider["calls"]!.DeepClone().AsArray();
                var fn=readers.Single(r=>r!["id"].S()==ns+receiver)!;
                altered.Add(new JsonObject{["cell"]="step_extra",["id"]=fn["id"].S(),["signature"]=fn["signature"].S(),
                    ["arguments"]=receiver=="Leader"?new JsonObject():Parse(J(new{step=new{node="step_total"}}))});
                altered[0]!["layout"]![0]!["children"]!.AsArray().Add("step_extra");
                await client.Tool("workspace_stage_function",new{scopeId,projectId,site=root,revision=22,name="Adjust",
                    function=ns+"Adjust",signature=provider["signature"].S(),type="int",calls=altered},true);
            }
            await ReviewPanel(page,false);
            await page.Fill(LayoutElement("#catalog-search"),lists?"Update":"Adjust");
            var hit=ChainInside("[...document.querySelectorAll('#browse-list [data-finder-call]')].find(b=>b.dataset.finderCall==="+J(control["id"].S())+"&&b.textContent.includes('step_change'))");
            await FlowPointer(page,hit,"find method");
            string graph=Page.State(chain["body"].S(),"$graph");
            await page.Wait(ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_change')?.box.dataset.selected==='true'"));
            await page.Capture(Path.Combine(tools.Evidence,"property-cell.png"));
            await FlowPointer(page,ChainInside(graph+"?.row.blueprintUI?.containers.get('node:step_change')?.box.querySelector('[data-execution-step]')"),"method cell");
            var expected=chain["calls"]!.DeepClone();
            if(lists){
                var index=LayoutElement("#linear-value-step_change-index");
                await page.Wait(index+"?.value==='0'");
                await FlowPointer(page,index,"live member index");
                await page.Fill(index,"1");
                await page.Wait(LayoutElement("#chain-save")+".disabled===false");
                await page.Capture(Path.Combine(tools.Evidence,"property-index.png"));
                expected[1]!["arguments"]!["index"]!["constant"]=1;
                var source=LayoutElement("#linear-source-step_result-scores");
                await page.Wait(source+"?.value==='node:step_swap'");
                await FlowPointer(page,LayoutElement("[data-source-grip=step_swap]"),"array result");
                var storeArray=LayoutElement("[data-store-target$='/field:Mirror']");
                await page.Wait(LayoutElement("[data-store-target$='/field:Values'][aria-current=true]"));
                await page.Fill(LayoutElement("[aria-label='저장 대상 검색']"),"Mirror");
                await page.Wait(ChainInside("document.querySelectorAll('[data-store-target]:not([hidden])').length===1"));
                await page.Wait(storeArray);
                await page.Wait(ChainInside("!document.querySelector('[data-output-create-local]')"));
                await page.Capture(Path.Combine(tools.Evidence,"property-array.png"));
                await FlowPointer(page,storeArray,"replace Alpha values");
                await FlowPointer(page,LayoutElement("[data-source-grip=step_swap]"),"stored array");
                await FlowPointer(page,LayoutElement("[data-output-store=none]"),"detach array");
                await FlowPointer(page,LayoutElement("[data-restore-sequence]"),"restore array");
                await page.Wait(source+"?.value==='node:step_swap'");
                expected.AsArray().Single(x=>x!["cell"].S()=="step_swap")!["outputStore"]=
                    readers.Single(x=>x!["id"].S()==ns+"Preview")!["stores"]!.AsArray().Single(p=>p!["field"].S()=="Mirror")!.DeepClone();
            }else{
                const string select="#linear-property-step_change";
                await page.Wait(LayoutElement(select)+"?.value==="+J(ns+"Follow"));
                var targetSelect=LayoutElement("#linear-source-step_change-__call_target__");
                await page.Wait(targetSelect+"?.options.length===3");
                await FlowPointer(page,targetSelect,"target object");
                await page.Fill(targetSelect,"node:step_beta");
                await page.Wait(targetSelect+"?.value==='node:step_beta'");
                await page.Capture(Path.Combine(tools.Evidence,"property-target.png"));
                async Task Output()=>await FlowPointer(page,LayoutElement("[data-source-grip=step_change]"),"return");
                await Output();
                await page.Wait(LayoutElement("[data-store-target$='/field:Count']"));
                await page.Capture(Path.Combine(tools.Evidence,"property-output.png"));
                await FlowPointer(page,LayoutElement("[data-store-target$='/field:Count']"),"write Beta");
                await Output();
                await FlowPointer(page,LayoutElement("[data-output-store=none]"),"detach");
                await page.Wait(targetSelect+"?.value==='node:step_beta'");
                await FlowPointer(page,LayoutElement("[data-restore-sequence]"),"restore method");
                await page.Wait(targetSelect+"?.value==='node:step_beta'");
                var stores=readers.Single(x=>x!["id"].S()==ns+"Follow")!["stores"]!.AsArray();
                var edited=expected.AsArray().Single(c=>c!["cell"].S()=="step_change")!;
                edited["arguments"]!["__call_target__"]=new JsonObject{["node"]="step_beta"};
                edited["outputStore"]=stores.Single()!.DeepClone();
            }
            int beforeSave=at+3;
            That(Frames(store).Count==beforeSave&&JsonNode.DeepEquals(chain["calls"],Chain(await Widget(),"Backward")["calls"]),"Draft escaped");
            await FlowPointer(page,LayoutElement("#chain-save"),"save method");
            await page.Wait("editors.get('shared').info.revision==="+(beforeSave+1)+"&&!"+LayoutElement("#chain-editor"));
            That(JsonNode.DeepEquals(expected,Chain(await Widget(),"Backward")["calls"])&&
                Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,
                "Method swap changed unrelated wiring");
            await ReviewPanel(page,true);
            Console.WriteLine(lists?"INSTANCE dynamic index 1, array return, detach, Undo, paired Save r30":"INSTANCE grouped Adjust, selected Beta, return write, detach, Undo, paired Save r23");
        }
        if(lists)That((await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Values"}))["value"]![0].I()==91&&
            (await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Mirror"}))["value"]![0].I()==93,
            "Receiver changed the declaration array");
        if(lists)That((await client.Tool("workspace_read",new{scopeId,projectId,id=team,field="Scores"}))["value"]![0].I()==91,
            "Supply changed the declaration array");
        That((await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Count"}))["value"].I()==91,
            "Live graph changed confirmed declaration");
    }

    static async Task WireReceiver(NativeMcpClient client,string scopeId,string projectId,JsonNode widget,
        Func<JsonNode,int,bool,Task> review)
    {
        Task<JsonNode> Inspect(string id)=>client.Tool("workspace_inspect",new{scopeId,projectId,id});
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        string root=widget["root"].S(),ns=root.Split("::")[0]+"::",owner=ns+"Actor";
        await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=2,schema="Stats",name="Actor",
            fieldTypes=new{Count="int"},values=new{Count=91}}),3,true);
        var target=(await Inspect(owner))["referenceTarget"]!;
        var link=new JsonObject{["$ref"]=owner};
        await review(await client.Tool("workspace_stage_object",new{scopeId,projectId,revision=3,schema="Group",name="Team",
            fieldTypes=new{Member=target["type"].S(),Roster=target["listType"].S()},values=new{Member=link,Roster=new[]{link,link}}}),4,true);
        async Task<JsonNode> Offers()=>(await Inspect(owner))["referenceAuthoring"]??throw new IOException("Object provider absent");
        var site=(await Offers())["site"].S();
        Task<JsonNode> Declare(int revision,string name,object reference,bool refused=false)=>
            client.Tool("workspace_stage_function",new{scopeId,projectId,revision,site,name,reference},refused);
        await review(await Declare(4,"Spawn",new{operation="supply",owner,schema=ns+"Stats",field="Count",initial=17}),5,true);
        var port=(await Offers())["receivers"]!.AsArray().Single()!;
        var read=new{operation="read",owner,schema=ns+"Stats",field="Count",supplier=port["supplier"].S(),
            fieldHash=port["fieldHash"].S(),version=port["version"].S()};
        await Declare(5,"Points",read with{fieldHash="stale"},true);
        await Declare(5,"Points",read with{owner=ns+"Team"},true);
        await review(await Declare(5,"Points",read),6,true);
        var graph=await Widget();
        var reader=graph["readers"]!.AsArray().Single()!;
        var add=graph["functions"]!.AsArray().Single(x=>x!["id"].S()=="Confectory.IntegerOffset::Apply")!;
        var cells=new object[]{
            new{cell="step_points",id=reader["id"].S(),signature=reader["signature"].S(),
                parameters=new[]{new{name="current",type="int"}},arguments=new{}},
            new{cell="step_total",id=add["id"].S(),signature=add["signature"].S(),packVersion=add["packVersion"].S(),
                arguments=new{amount=new{input="current"},step=new{node="step_points"}}}};
        await review(await client.Tool("workspace_stage_function",new{scopeId,projectId,revision=6,
            site=root,name="Total",type="int",calls=cells}),7,true);
        var total=(await Widget())["functions"]!.AsArray().Single(x=>x!["id"].S()==ns+"Total")!;
        var button=graph["controls"]!.AsArray().Single()!;
        var action=new JsonObject{["$ref"]=total["id"].S(),["signature"]=total["signature"].S(),
            ["arguments"]=JsonNode.Parse(J(new[]{new{name="current",source=root}})),["result"]=root};
        await review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=7,
            changes=new[]{new{id=button["id"].S(),field="Action",version=button["version"].I(),value=action}}}),8,true);
        That((await client.Tool("workspace_read",new{scopeId,projectId,id=owner,field="Count"}))["value"].I()==91,
            "Supplier changed confirmed object data");
    }
}
