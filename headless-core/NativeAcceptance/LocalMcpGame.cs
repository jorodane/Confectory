using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpGame()
    {
        const string project="shared",model="editors.get('shared')",ns="Sample.Screens::",entry=ns+"MainBody",
            function=ns+"Momentum",provider=function+"_Body",field="body:common";
        string source=Path.Combine(tools.Root,"mcp-game"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        CopyWidgetProject(source);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Game authoring",root=source,
            store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,frameRuntime=true}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(model+"?.ready===true");await p.Fill(UI("run-target"),target);return p;
        }
        async Task<string> Job(HomeHost host,Page p,string kind)
        {
            await p.Wait(model+".jobs.some(j=>j.kind==="+J(kind)+"&&['awaiting-approval','failed'].includes(j.state))",100);
            string id=(await p.Eval(model+".jobs.find(j=>j.kind==="+J(kind)+").id")).S();
            string state=model+".jobs.find(j=>j.id==="+J(id)+").state";
            That((await p.Eval(state)).S()=="awaiting-approval","Preparation failed "+host.FailureReason(id));
            var review=await host.Review(id);
            That(review["revision"].I()==1&&review["target"].S()==target,"Wrong revision/target");
            if(kind=="context")That(review["context"]!["function"].S()==function&&review["context"]!["args"]![0].I()==4,"Wrong context");
            else That(review["authored"]!.ToJsonString().Contains("calls.Momentum.Invoke(calls.Activate.Invoke(value))")&&
                !review["authored"]!.ToJsonString().Contains("987654"),"Wrong confirmed sources");
            await host.Command("approve "+id+" "+review["approval"].S());
            string expected=kind=="frame"?"running":"completed";
            await p.Wait("['"+expected+"','failed','cancelled'].includes("+state+")",180);
            That((await p.Eval(state)).S()==expected,kind+" failed "+host.FailureReason(id));
            return id;
        }
        string artifact="";
        await using(var host=await StartHome(config,environment:env))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env)))
        {
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var p=await Owner(host);await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
            async Task<string> Scope()=>(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            string scopeId=await Scope();
            const string stage="workspace_stage_function";
            That(!(await client.Names()).Contains(stage)&&(await client.Tool("workspace_list",new{scopeId,projectId=project}))["gameFunction"]==null,"Read-only grant exposed creation");
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active&&"+model+".mcpState.shareStatus");
            scopeId=await Scope();
            var catalog=await client.Tool("workspace_list",new{scopeId,projectId=project});
            var game=catalog["gameFunction"]??throw new IOException("Missing game authoring contract");
            var sites=game["sites"]!.AsArray().Where(s=>s!["function"]?.ToString()=="Confectory.UIOrder::Activate").ToArray();
            That(game["entry"].S()==entry&&sites.Length==2&&sites[0]!["type"].S()=="int"&&sites[0]!["id"].S()!=sites[1]!["id"].S(),"Missing distinct calls "+game);
            string site=sites[0]!["id"].S();
            const string formula="amount * 2 + 1";
            Task<JsonNode> Stage(bool error=true,string name="Momentum",string? at=null,string type="int",string expression=formula,int revision=0,string projectId=project)=>
                client.Tool(stage,new{scopeId,projectId,revision,name,site=at??site,input="amount",type,expression},error);
            await Stage(name:"Main");await Stage(at:site+"x");await Stage(type:"bool",expression:"!amount");
            await Stage(expression:"amount == 0");await Stage(expression:"System.Environment.TickCount");
            await Stage(expression:"amount; return 4");await Stage(projectId:"other");await Stage(revision:1);
            var task=(await Stage(false))["task"].S();
            var stale=(await Stage(false,name:"Otherbonus"))["task"].S();
            Task<JsonNode> Status(string key)=>client.Tool("workspace_changes",new{scopeId,projectId=project,task=key});
            string text=Page.State(entry,field),other=ns+"ActivateBody",draft=Page.State(other,field);
            foreach(string id in new[]{entry,other}){
                await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));
            }
            await p.Fill(Inside(text+".input"),"return 0;");await p.Fill(Inside(draft+".input"),"return 987654;");
            await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
            await p.Wait(UI("worker-group-review")+".textContent.includes('calls.Momentum.Invoke(calls.Activate.Invoke(value))')");
            await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
            That(Frames(store).Count==0,"Draft conflict bypassed");
            Console.WriteLine("GAME sites=2 read-only, invalid type/expression, duplicate, project, stale, draft conflict: refused");
            await p.Click(Inside(text+".reset"));await p.Click(UI("worker-approve"));
            await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r1')");
            await p.Wait(Inside(text+".saved.value.includes('calls.Momentum.Invoke(')"));
            var commit=Frames(store).Single().Commit;
            That(commit["WorkerOrigin"]!["Helper"].S()=="local-mcp"&&commit["Changes"]!.AsArray().Count==5&&
                !(await Status(stale))[0]!["review"]!["current"]!.GetValue<bool>()&&
                (await Status(task))[0]!["actionOptions"]!.AsArray().Count==0&&(await p.Eval(model+".jobs.length")).I()==0,"Atomic receipt mismatch");
            await Stage(at:sites[1]!["id"].S(),revision:1,name:"After");
            var refreshed=await client.Tool("workspace_list",new{scopeId,projectId=project});
            var second=refreshed["gameFunction"]!["sites"]!.AsArray().Single(s=>s!["alias"]?.ToString()=="Activate")!;
            await Stage(at:second["id"].S(),revision:1);
            That(Frames(store).Count==1,"Duplicate function ID accepted");
            var read=await client.Tool("workspace_read",new{scopeId,projectId=project,id=provider,field});
            That(read["value"].S()=="return "+formula+";","New confirmed body not visible");
            await p.Wait(model+".info.revision===1&&!"+UI("build")+".disabled");
            Console.WriteLine("GAME reviewed 5 targets in r1, no auto build "+function+"(int amount) -> int");
            await p.Click(UI("build"));artifact=await host.Artifact(await Job(host,p,"build"));
            var spec=(await Status(task))[0]!["actionOptions"]!.AsArray().Single()!;
            That(spec["function"].S()==function&&spec["provider"].S()==provider&&spec["inputSchema"]!["properties"]!["amount"]!["type"].S()=="integer","Tool projection mismatch");
            Task<JsonNode> Submit(object action,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},error);
            string actionId=(await Submit(new{operation="register",task,revision=1,target,owner=function,function,provider}))["actionId"].S();
            await Submit(new{operation="invoke",actionId,inputs=new{amount=true}},true);
            string requestId=(await Submit(new{operation="invoke",actionId,inputs=new{amount=4}}))["requestId"].S();
            string row="document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"]')";
            await p.Wait(row+"?.textContent.includes('int amount = 4')");await p.Click(row+".querySelector('[data-accept=true]')");
            await Job(host,p,"context");await p.Wait(row+"?.textContent.includes('반환값 9')");
            var actual=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,requestId});
            That(actual["value"].I()==9&&actual["status"].S()=="completed"&&(await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Result or unrelated draft changed");
            Console.WriteLine("GAME approved private Action amount=4 returned 9; unrelated private draft retained");
        }
        Same(source,original);
        await using(var host=await StartHome(config,environment:env))
        await using(var p=await Owner(host))
        {
            await p.Wait(model+".info.revision===1");
            await p.Eval(Inside(Page.OpenAction(provider)));
            await p.Wait(Inside(Page.State(provider,field)+"?.saved.value==='return amount * 2 + 1;'"));
            await p.PointerClick(UI("run"));string playerJob=await Job(host,p,"frame");
            string? player=null;
            for(int i=0;i<100&&player is null;i++){
                var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                player=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                    row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                if(player is null)await Task.Delay(100);
            }
            That(player!=null,"Missing player");
            var session=(await browser.Send("Target.attachToTarget",new{targetId=player,flatten=true}))["sessionId"].S();
            await using var game=new Page(browser,session,null);
            await browser.Send("Page.bringToFront",session:session);
            await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                "&&runOutput?.surfaceCursor&&runOutput.video&&canvas.width===300&&job.frame.inputEnabled&&document.activeElement===canvas",45);
            async Task Press(string key,string code,int vk,int seq,int score){
                await game.KeyPress(key,code,vk);
                int width=1+(score-1)*6;
                await game.Wait("job.frame.inputAck==="+seq+"&&job.frame.inputOutcome==='applied'&&(()=>{const data=canvas.getContext('2d').getImageData(0,0,180,1).data;let w=0;while(w<180&&data[w*4]===32&&data[w*4+1]===208)w++;return w==="+width+"})()",25);
                Console.WriteLine("GAME Play "+code+" ack="+seq+" state="+score+" width="+width);
            }
            await Press("Enter","Enter",13,1,3);await Press(" ","Space",32,2,9);
            That((await p.Eval("!runOutput"))!.GetValue<bool>()&&Frames(store).Count==1,"Editor state leaked into Play");
            await browser.Send("Target.closeTarget",new{targetId=player});
            await p.Wait(model+".jobs.find(j=>j.id==="+J(playerJob)+").state==='completed'",40);
        }
        Same(source,original);
        // The owner-enrolled catalog forbids export. Exercise only this disposable
        // developer-owned build's real modular payload, with no project or host.
        var app=Directory.GetFiles(artifact,"Confectory.App.dll",SearchOption.AllDirectories).Single();
        var output=Path.GetDirectoryName(app)!;
        var standalone=Path.Combine(tools.Root,"player-only");
        Directory.CreateDirectory(standalone);
        foreach(var path in Directory.GetFiles(output))
        {
            string file=Path.GetFileName(path);
            if(!(file.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||file is "run" or "Confectory.App.runtimeconfig.json" or "public-linkage.json" or "connection-preview-v1.json"))continue;
            var bytes=File.ReadAllBytes(path);
            foreach(var marker in new[]{secret,hash,"987654","Confectory.Mcp","tools-v1-","personal-helper-tools-v1",instances,"LocalWebProbe","NativeAcceptance","chatFixture"})
                That(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker))<0&&bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(marker))<0,"Unexpected private artifact "+file);
            File.Copy(path,Path.Combine(standalone,file));
        }
        var linkage=File.ReadAllText(Path.Combine(standalone,"public-linkage.json"));
        That(linkage.Contains(function)&&linkage.Contains(provider)&&linkage.Contains(ns+"Primary")&&Directory.GetFiles(standalone,"Pack_*.dll").Length>0,"Missing runtime declarations");
        var run=await tools.Command(tools.Dotnet,[Path.Combine(standalone,"Confectory.App.dll"),"--check-input","Enter","Space"]);
        That(run.Code==0&&run.Out.Contains("value=3 ")&&run.Out.Contains("value=9 "),"Isolated runtime mismatch "+run.Err+run.Out);
        Console.WriteLine("GAME isolated modular payload files="+Directory.GetFiles(standalone).Length+" "+run.Out.Trim());
        pass("MCP new public function, exact reviewed post-call, approved private inspection and independent player");
    }
    public async Task LocalMcpFirst()
    {
        // Only the entry function and a scalar player record. No action owner,
        // existing gameplay function, incoming import, or project View.
        const string project="shared",model="editors.get('shared')",ns="Tiny.App::",player=ns+"Player",function=ns+"Initial",provider=function+"_Body";
        string source=Path.Combine(tools.Root,"mcp-first"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        Write(source,"project.cproj","""
            project Tiny.App version "1" {
              standalone true; entry Tiny.App::Start;
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element PlayerSchema schema "player-schema.celem"; element Player object "player.celem"; always Tiny.App::Player;
              element Start function "start.celem"; element StartBody implementation "start-body.celem";
            }
            """);
        Write(source,"player-schema.celem","schema Tiny.App::PlayerSchema { field Count single general int; }");
        Write(source,"player.celem","object Tiny.App::Player { use schema Tiny.App::PlayerSchema; data Count = 7; }");
        Write(source,"start.celem","function Tiny.App::Start () -> int { provide Tiny.App::Start with Tiny.App::StartBody; }");
        Write(source,"start-body.celem","""implementation Tiny.App::StartBody for Tiny.App::Start () -> int { body common "start.csbody"; }""");
        Write(source,"start.csbody","""
            int points = 3;
            const int limit = 9;
            Console.WriteLine("initial=" + points + " limit=" + limit);
            return 0;
            """);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),
            hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="First function",root=source,
            store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        await using var host=await StartHome(config,environment:env);
        await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await host.ParticipantReply("owner shared "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
        await p.Wait(model+"?.ready===true");await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");
        await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
        await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active&&"+model+".mcpState.shareStatus");
        string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
        var catalog=await client.Tool("workspace_list",new{scopeId,projectId=project});
        var at=catalog["gameFunction"]!["sites"]!.AsArray().Single()!;
        That(at["state"].S()=="points"&&at["kind"].S()=="initial-value"&&at["call"].S()=="3","Wrong entry or const site");
        Task<JsonNode> Stage(string name)=>client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision=catalog["revision"].I(),
            name,site=at["id"].S(),input="baseAmount",type=at["type"].S(),expression="baseAmount + 5"});
        async Task Review(string task){
            await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
        }
        string cancel=(await Stage("Discard"))["task"].S();
        await Review(cancel);await p.Click(UI("worker-reject"));await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel)+"&&x.rejected)");
        That(Frames(store).Count==0,"Rejected declaration created a target");
        string task=(await Stage("Initial"))["task"].S();
        await Review(task);await p.Click(UI("worker-approve"));
        await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r1')");
        await p.Wait(model+".info.revision===1&&!"+UI("run")+".disabled");
        async Task<string> Approved(string expected)
        {
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",90);
            string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var receipt=await host.Review(id);
            That(receipt["revision"].I()==1&&receipt["execute"]!.GetValue<bool>(),"Incorrect approval");
            await host.Command("approve "+id+" "+receipt["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(id)+"&&['completed','failed'].includes(j.state))",150);
            await p.Wait("finalJobLogs.has("+J(id)+")");
            var log=(await p.Eval("jobLogs.get("+J(id)+")")).S();
            That(log.Contains(expected),"Approved output differs "+log);
            return await host.Artifact(id);
        }
        await p.Click(UI("run"));await Approved("initial=8");
        var meta=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=function});
        That(meta["function"]!["provider"].S()==provider,"Missing created function spec");
        Console.WriteLine("GAME only Start initially; rejection left r0; approved Initial(3)=8");
        Task<JsonNode> Submit(object action)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action});
        string actionId=(await Submit(new{operation="register",task,revision=1,target="portable",owner=function,function,provider}))["actionId"].S();
        const string privateTitle="PrivateInitialProbe";
        var view=await Submit(new{operation="registerView",actionId,example=player,schema=ns+"PlayerSchema",title=privateTitle,
            layout="element-view-card",button="검사",output="Count",controls=new[]{new{name="baseAmount",label="기준",field="Count"}}});
        string viewId=view["viewId"].S();
        That((await client.Names()).Contains(OpenDocumentTool),"No approved navigation");
        await client.Tool(OpenDocumentTool,new{scopeId,projectId=project,objectId=player,value=0},true);
        await client.Tool(OpenDocumentTool,new{scopeId,projectId=project,objectId=player+"Missing"},true);
        await client.Tool(OpenDocumentTool,new{scopeId,projectId="elsewhere",objectId=player},true);
        await ReviewPanel(p,false);
        await VisitDocument(client,scopeId,function);
        await VisitDocument(client,scopeId,player);
        await VisitDocument(client,scopeId,player);
        await p.Wait(Inside("windows.has("+J(function)+")&&windows.has("+J(player)+")"));
        await p.Viewport(780,493);
        await p.Wait(Inside("innerWidth===780"));
        That((await p.Eval("$('logs').hidden&&!editors.get(selected).conversation.open"))!.GetValue<bool>(),"Run stole document space");
        await p.Capture(Path.Combine(tools.Evidence,"revealed.png"));
        await p.PointerClick(UI("logs-toggle"));
        if((await p.Eval("$('logs').hidden"))!.GetValue<bool>())await FlowPointer(p,Inside("$('tab-logs')"),"direct Logs");
        await p.Wait(Inside("$('chat-preview').textContent.includes('completed')&&$('chat-preview').offsetHeight>0"));
        string area="(()=>{const frame=$('editor-frames'),bar=editors.get(selected).frame.contentDocument.getElementById('conversation-bar');"+
            "return {room:frame.clientHeight,panel:bar.offsetHeight,overflow:document.documentElement.scrollHeight-innerHeight}})()";
        var metrics=(await p.Eval(area))!;
        Console.WriteLine("SHORT "+metrics.ToJsonString());
        That(metrics["panel"].I()<=Math.Max(72,metrics["room"].I()-280)+1&&metrics["overflow"].I()<=1,"Short display displaced the workspace");
        await p.Capture(Path.Combine(tools.Evidence,"short-logs.png"));
        await FlowPointer(p,Inside("$('chat-window')"),"expand short Logs");
        await p.Wait("!$('logs').hidden&&$('job-list').childElementCount>0&&$('logs').offsetWidth===460");
        await p.Capture(Path.Combine(tools.Evidence,"short-expanded.png"));
        await FlowPointer(p,Inside("$('chat-dock')"),"redock short Logs");
        await p.Wait("$('logs').hidden&&"+Inside("$('chat-preview').textContent.includes('completed')"));
        var menu=Inside("windows.get("+J(player)+").menu");
        await FlowPointer(p,menu,"short window");
        await p.Wait(Inside("$('window-popup').matches(':popover-open')"));
        await p.Viewport(840,580);
        await p.Wait(Inside("innerWidth===840&&$('window-popup').matches(':popover-open')&&$('window-popup').contains(document.activeElement)"));
        await p.Capture(Path.Combine(tools.Evidence,"short-popup.png"));
        await p.Escape();await p.Wait(Inside("document.activeElement===windows.get("+J(player)+").menu"));
        await FlowPointer(p,Inside("$('chat-grip')"),"short collapse");
        await p.Wait("$('logs').hidden");
        await p.Viewport(780,493);await p.Wait(Inside("innerWidth===780"));
        await OpenPrivateDocument(p,player,viewId,pointer:true,revealed:true);
        Console.WriteLine("DOCUMENT helper opened authored function and object, owner chose private View");
        string panel="document.querySelector('[data-helper-object=\""+player+"\"]')";
        await p.Wait(Inside(panel+"?.textContent.includes('Count 확정값 7')"));
        await p.Click(Inside(panel+".querySelector('[data-helper-run]')"));
        await Approved("Result: 12");
        await p.Wait(Inside(panel+".textContent.includes('반환값 12 · Count')"));
        await p.Click(Inside(panel+".querySelector('[data-helper-cancel]')"));
        That(Frames(store).Count==1&&(await client.Tool("workspace_read",new{scopeId,projectId=project,id=player,field="Count"}))["value"].I()==7,"View wrote project");
        await p.Click(UI("run"));var artifact=await Approved("initial=8");
        string output=Path.GetDirectoryName(Directory.GetFiles(artifact,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
        foreach(var file in Directory.GetFiles(output)){
            var bytes=File.ReadAllBytes(file);
            foreach(var marker in new[]{privateTitle,scopeId,actionId,viewId,secret,hash,"personal-helper-tools-v1","LocalWebProbe"})
                That(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker))<0&&bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(marker))<0,"Private data in game payload");
        }
        Same(source,original);
        Console.WriteLine("GAME same Function via private View Initial(7)=12, cancelled, r1 preserved; approved game rerun initial=8, private markers absent");
        pass("MCP first new function in minimal project, owner rejection, approval, private View, unchanged game and separation");
    }
}
