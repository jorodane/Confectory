using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task FirstRuntimeView()=>FirstRuntimeView(false);
    public Task FirstPackView()=>FirstRuntimeView(true);
    async Task FirstRuntimeView(bool typed)
    {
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
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));
            const string card="document.querySelector('[data-project-id=shared]')";
            await p.Wait(card+"!=null");
            if(fresh){
                That(!Directory.Exists(source)&&!Directory.Exists(store),"Opening Home created a project");
                await p.PointerClick(card+".querySelector('summary')");
                await p.PointerClick(card+".querySelector('[data-project-packs]')");
                if(typed)await p.PointerClick(card+".querySelector('[data-function-packs]')");
            }
            await p.PointerClick(card+".querySelector('[data-open-project]')");
            await p.Wait(model+"?.ready===true",60);
            return p;
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Open(host,true))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,
            [Path.Combine(tools.Repo,"headless-core/LocalWebProbe/bin/Release/net10.0/Confectory.Mcp.dll"),"--instances",instances],
            useTemp:true,interactive:true,environment:env)))
        {
            That(Frames(store).Count==0&&File.ReadAllText(Path.Combine(source,"main.csbody")).Trim()=="return 0;"&&
                Directory.GetFiles(source,"*.celem").Length==2,"Project was not empty");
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
                That(Frames(store).Count==revision-1,"Proposal wrote before approval");
                await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision==="+revision);
                That(Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Lost origin");
                Console.WriteLine("SCREEN reviewed r"+revision);
            }
            const string stage="workspace_stage_widget";
            if(typed){
                var spec=(await List())["blankPanel"]!;
                JsonNode Contract(string id)=>spec["functions"]!.AsArray().Single(f=>f!["id"].S()==id)!;
                var format=Contract("Confectory.Language::NumberText");
                var hit=Contract("Confectory.BaseUI::RoundedHit");
                var number=new JsonObject{["$ref"]=format["id"].S(),["signature"]=format["signature"].S(),["packVersion"]=format["packVersion"].S(),
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="number",literal=123456},new{name="locale",literal="ko"}})),
                    ["result"]="Text",["outputs"]=JsonNode.Parse(J(new[]{new{name="length",state="Length"}}))};
                var inside=new JsonObject{["$ref"]=hit["id"].S(),["signature"]=hit["signature"].S(),["packVersion"]=hit["packVersion"].S(),
                    ["arguments"]=JsonNode.Parse(J(new object[]{new{name="bounds",literal=new[]{0,0,30,30}},new{name="radius",literal=2},
                        new{name="x",source="Length"},new{name="y",literal=15}})),["result"]="Inside"};
                var draft=new{scopeId,projectId,revision=0,entry=spec["entry"].S(),screen="Meter",state="Length",type="int",initial=3,
                    states=new object[]{new{id="Text",label="Text",type="string",initial="-"},new{id="Inside",label="Inside",type="bool",initial=false}},
                    buttons=new[]{new{id="Format",label="Format",key="Enter",binding=number},new{id="Check",label="Check",key="Space",binding=inside}}};
                await client.Tool(stage,draft with{revision=1},true);
                foreach(var path in new[]{("signature","bad"),("packVersion","wrong"),("result","Missing"),("result","Inside")}){
                    var copy=number.DeepClone().AsObject();copy[path.Item1]=path.Item2;
                    await client.Tool(stage,draft with{buttons=[draft.buttons[0] with{binding=copy},draft.buttons[1]]},true);
                }
                var wrong=inside.DeepClone().AsObject();wrong["arguments"]![0]!["literal"]![2]="30";
                await client.Tool(stage,draft with{buttons=[draft.buttons[0],draft.buttons[1] with{binding=wrong}]},true);
                await Review(await client.Tool(stage,draft),1);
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
            That(Frames(store).Count==(typed?1:2)&&widget["controls"]!.AsArray().Count==(typed?2:1),"Wrong initial View");
            var jobs=new HashSet<string>();
            async Task<string[]> Build(){
                await p.Wait("!"+UI("build")+".disabled");await p.PointerClick(UI("build"));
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
            var before=await Build();
            if(typed){
                string id=widget["controls"]![0]!["id"].S();
                var top=await client.Tool("workspace_read",new{scopeId,projectId,id,field="Y"});
                await Review(await client.Tool("workspace_stage",new{scopeId,projectId,
                    changes=new[]{new{id,field="Y",version=top["version"].I(),value=90}}}),2,false);
                That(before.SequenceEqual(await Build())&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Position rebuilt code");
                Console.WriteLine("SCREEN Y 100 → 90, same DLLs, compile/link 0");
            }
            var field=await client.Tool("workspace_read",new{scopeId,projectId,id=root,field="Initial"});
            await Review(await client.Tool("workspace_stage",new{scopeId,projectId,revision=2,
                changes=new[]{new{id=root,field="Initial",version=field["version"].I(),value=5}}}),3,false);
            That(before.Length>0&&before.SequenceEqual(await Build())&&host.ViewBuildTiming().Last()["compiled"].I()==0,"Data change rebuilt code");
            Console.WriteLine("SCREEN Initial 3 → 5, same "+before.Length+" DLLs, compile/link 0");
            await host.GracefulQuit();
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Open(host,false)){
            await p.Wait(model+".info.revision===3&&"+model+".playerAvailable");
            await p.PointerClick(UI("run"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",90);
            string job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.state==='running')",120);
            var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
            string player=targets.Single(r=>r!["type"].S()=="page"&&r["title"].S()=="Confectory · Play")!["targetId"].S();
            var session=(await browser.Send("Target.attachToTarget",new{targetId=player,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await browser.Send("Page.bringToFront",session:session);
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&document.readyState==='complete'&&typeof runOutput!=='undefined'&&runOutput?.surfaceCursor&&canvas.width===480&&job?.frame?.inputEnabled&&document.activeElement===canvas",45);
            async Task Score(int seq,int score){
                await game.Wait("job.frame.inputAck==="+seq+"&&(()=>{const data=canvas.getContext('2d').getImageData(0,0,480,1).data;let w=0;while(w<480&&data[w*4]===32&&data[w*4+1]===208)w++;return w==="+(score*8)+"})()",25);
                Console.WriteLine("SCREEN Play "+seq+" = "+score);
            }
            await Score(0,5);await game.KeyPress("Enter","Enter",13);await Score(1,typed?7:9);
            if(typed){
                await game.KeyPress(" ","Space",32);
                await Score(2,7);
            }
            await game.Capture(Path.Combine(tools.Evidence,"function-screen.png"));
            Console.WriteLine("SCREEN closing player");
            try{await game.PointerClick(UI("quit"));}
            catch(Browser.TargetDetached){Console.WriteLine("SCREEN player detached during click");}
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')");
            That(!(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray().Any(t=>t!["targetId"].S()==player),"Play window stayed open");
            Console.WriteLine("SCREEN player closed and Home completed");
            That(Frames(store).Count==3,"Play mutated data");
            await host.GracefulQuit();
        }
        pass(typed?"Pack calls, array input, typed state, named output, layout and value publication and restart Play":"New project, local pack selection, MCP function, first runtime View, data-only build and restart Play");
    }
}
