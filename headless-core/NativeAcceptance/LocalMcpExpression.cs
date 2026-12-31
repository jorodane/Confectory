using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.Json;
using Confectory.Headless.Core;
using static Check;

sealed partial class Scenarios
{
    // Model an older declaration with the normal revision writer in the disposable
    // fixture only, while no host owns it. Never rewrite a project or a journal frame.
    static string[] OlderToolDeclarations(string instances,bool displays=false)
    {
        var folder=Directory.EnumerateDirectories(instances,"tools-v1-*").Single();
        var owner=Path.GetFileName(folder)["tools-v1-".Length..];
        using var stream=File.Open(Path.Combine(folder,"confirmed.journal"),FileMode.Open,FileAccess.ReadWrite,FileShare.None);
        var key=new RevisionTarget("personal","tools");
        var journal=new RevisionJournal(stream,false,"personal-helper-tools-v1/"+owner,
            new Dictionary<RevisionTarget,RevisionValue>{{key,new(0,JsonSerializer.SerializeToElement(Array.Empty<object>()))}},
            (target,value)=>target==key&&value.ValueKind==JsonValueKind.Array,()=>{},recoverIncompleteTail:false);
        var current=journal.Get(key);
        var rows=JsonNode.Parse(current.Value.GetRawText())!.AsArray();
        That(rows.Count==1,"Expected one updated declaration");
        var ids=new List<string>();
        if(displays){
            var live=rows[0]!;
            That(live["chat"]!["resultSource"].S()=="active"&&live["editor"]!["output"].S()=="Spare"&&
                live["chat"]!["readouts"]![0]!["source"].S()=="bonus"&&live["chat"]!["readouts"]![1]!["source"].S()=="$return",
                "Did not preserve independent mappings");
            foreach(var marker in new[]{"946721","1893447","not-a-tool-argument","snapshot","pairCode","requestId","actionId","binding","invocation","fixedPanel","approval"})
                That(!live.ToJsonString().Contains(marker,StringComparison.OrdinalIgnoreCase),"Saved nondeclarative state "+marker);
        }
        foreach(string field in displays?new[]{"signature","output","port","portType","repeat","editorType"}:new[]{"signature","provider","packVersions","output"}){
            var old=rows[0]!.DeepClone();var id=Guid.NewGuid().ToString("N");ids.Add(id);
            old["id"]=id;old["name"]="old-"+field;
            if(field=="output")old["editor"]!["output"]="RemovedField";
            else if(field=="port")old["chat"]!["readouts"]![0]!["source"]="RemovedOutput";
            else if(field=="repeat")old["chat"]!["readouts"]![0]!["source"]="$return";
            else if(field=="portType")old["chat"]!["readouts"]![0]!["type"]="bool";
            else if(field=="editorType")old["editor"]!["readouts"]![0]!["type"]="int";
            else old["proof"]![field]=field switch{
                "signature"=>"(bool units, int eligible) -> int",
                "provider"=>"Missing.Pack::BonusBody",
                _=>"Integrated.App@0.0.0-obsolete"};
            rows.Add(old);
        }
        journal.Commit(Guid.NewGuid(),"owner",[new(key,current.Version,JsonSerializer.SerializeToElement(rows))]);
        return ids.ToArray();
    }
    public Task LocalMcpExpression()=>FunctionAuthoring(false);
    public Task LocalMcpAction()=>FunctionAuthoring(true);
    public Task LocalMcpView()=>FunctionAuthoring(true,true);
    public Task LocalMcpChat()=>FunctionAuthoring(true,true,true);
    public Task LocalMcpShelf()=>FunctionAuthoring(true,true,true,true);
    async Task FunctionAuthoring(bool actions,bool views=false,bool chat=false,bool shelf=false)
    {
        string source=Path.Combine(tools.Root,"mcp-expression"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        const string project="shared",field="body:common",model="editors.get('shared')";
        await tools.Emit(source);
        if(views){
            Append(source,"project.cproj","""element Sourceview view "sourceview.celem";""");
            Write(source,"sourceview.celem","""view Integrated.App::Sourceview { use object Integrated.App::Anchorone; value editorName = "기본 카드"; value editorWindow = "element-view-card"; }""");
            Write(source,"pair-schema.celem","schema Integrated.App::PairSchema { field Count single general int; field Name single general string; }");
            Write(source,"anchorone.celem","""object Integrated.App::Anchorone { use schema Integrated.App::PairSchema; data Count = 3; data Name = "동일 이름"; }""");
            Write(source,"anchortwo.celem","""object Integrated.App::Anchortwo { use schema Integrated.App::PairSchema; data Count = 4; data Name = "동일 이름"; }""");
        }
        string function=Id("Bonus"),provider=Id("BonusBody"),other=Id("Other");
        Write(source,"bonus.celem",$"function {function} (int units, bool eligible) -> int {{ provide {function} with {provider}; }}");
        Write(source,"bonus-body.celem",$"implementation {provider} for {function} (int units, bool eligible) -> int {{ body common \"bonus.csbody\"; }}");
        Write(source,"bonus.csbody","return units;");
        Write(source,"start-body.celem",File.ReadAllText(Path.Combine(source,"start-body.celem")).Replace("as Bonus ()","as Bonus (int, bool)"));
        Write(source,"start.csbody","Console.WriteLine(\"scores=\"+calls.Bonus.Invoke(2,true)+\",\"+calls.Bonus.Invoke(3,true)+\",\"+calls.Bonus.Invoke(7,false)+\",\"+calls.Bonus.Invoke(8,true)); return 0;");
        string owner=Id("Actionowner");
        bool external=Environment.GetEnvironmentVariable("CONFECTORY_TEST_MCP_OPERATOR")=="1";
        if(actions)
        {
            var path=Path.Combine(source,"project.cproj");var manifest=File.ReadAllText(path);
            HostTools.WriteFixtureText(path,manifest[..manifest.LastIndexOf('}')]+"""
                element Actionowner object "actionowner.celem";
                always Integrated.App::Actionowner;
                }
                """);
            HostTools.WriteFixtureText(Path.Combine(source,"actionowner.celem"),"""
                object Integrated.App::Actionowner {
                  use schema Integrated.App::OtherSchema; data Name = "Tool"; data Flag = false;
                  value editorContextMenu = true; value editorName = "Tool";
                  provide Integrated.App::Bonus with Integrated.App::BonusBody;
                  provide Integrated.App::Start with Integrated.App::StartBody;
                }
                """);
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Expression authoring",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=chat}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Shelf(string key)=>"document.querySelector('[data-shelf="+key+"]')";
        string savedId="",otherSaved="",previousCode="";
        string text=Page.State(provider,field),draft=Page.State(other,"Name");
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(model+"?.ready===true");await p.Click(UI("mcp-toggle"));await p.Wait(model+".mcpState!==null");return p;
        }
        async Task Run(HomeHost host,Page p,string expected,int revision)
        {
            // Project frame and outer Home receive the commit separately.
            Console.WriteLine("Home preflight revision "+(await p.Eval(model+".info.revision")).I()+" expected "+revision);
            await p.Wait(model+".info.revision==="+revision+"&&!"+UI("run")+".disabled");
            await p.Click(UI("run"));
            await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval'&&j.revision==="+revision+")",90);
            var job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(review["revision"].I()==revision&&review["execute"]!.GetValue<bool>(),"Incorrect Build/Run request");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",165);
            await p.Wait("finalJobLogs.has("+J(job)+")");
            var output=(await p.Eval("jobLogs.get("+J(job)+")")).S();
            That(output.Contains(expected),"Incorrect approved run "+output);
            Console.WriteLine("APPROVED Run r"+revision+" "+expected);
        }
        NativeMcpClient Client()=>new(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        const string formula="eligible && units >= 3 ? units * 5 + 7 : 0";
        const string after="return "+formula+";";
        if(chat&&!shelf&&!external)
        {
            await using var freshHost=await StartHome(config,environment:env);
            await using var guest=Client();
            await guest.Initialize();
            var instance=(await guest.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
            await guest.Tool("confectory_connect",new{instanceId=instance});
            await using var page=await Owner(freshHost);
            foreach(var box in new[]{"mcp-readonly","mcp-share-status","mcp-actions","mcp-context-list"})
                await page.PointerClick(UI(box));
            await page.Wait("document.activeElement==="+UI("mcp-context")+"&&"+UI("mcp-context")+".options.length===2");
            await page.PointerClick(UI("mcp-context-filter"));
            await page.Fill(UI("mcp-context-filter"),"not-an-offer");
            await page.Wait(UI("mcp-context")+".options.length===1");
            await page.Fill(UI("mcp-context-filter"),"Integrated bonus eligible");
            await page.Wait(UI("mcp-context")+".options.length===2");
            await page.Eval(UI("mcp-context")+".focus()");
            await page.KeyPress("ArrowDown","ArrowDown",40);
            await page.Wait(model+".mcpContext?.revision===0");
            await page.Capture(Path.Combine(tools.Evidence,"helper-existing.png"));
            await page.PointerClick(UI("mcp-grant"));
            await page.Wait(model+".mcpState.context?.revision===0");
            var scopeId=(await guest.Tool("confectory_status",new{}))["scope"]!["id"].S();
            That((await guest.Descriptor("workspace_changes")).ToJsonString().Contains("contextAction")&&
                 (await guest.Descriptor("workspace_stage")).ToJsonString().Contains("registerContext"),"Undiscoverable registration");
            var sourceView=await guest.Tool("workspace_inspect",new{scopeId,projectId=project,id=Id("Sourceview")});
            var selection=new{scopeId,projectId=project,example=sourceView["projectView"]!["target"].S(),query="Integrated bonus eligible"};
            That((await guest.Tool("workspace_changes",selection))["matches"]!.AsArray().Count==0,"Registered before approved Run");
            await Run(freshHost,page,"scores=2,3,7,8",0);
            var picked=await guest.Tool("workspace_changes",new{scopeId,projectId=project,contextAction=true});
            var action=new{operation="registerContext",owner=picked["owner"].S(),function=picked["function"].S(),
                provider=picked["provider"].S(),signature=picked["signature"].S(),revision=picked["revision"].I(),
                target=picked["approvedTargets"]!.AsArray().Single().S()};
            var fromObject=(await guest.Tool("workspace_changes",selection))["matches"]!.AsArray().Single()!;
            That(JsonNode.DeepEquals(JsonNode.Parse(J(action)),fromObject["registration"]),"Selected different public identity");
            var key=(await guest.Tool("workspace_stage",new{scopeId,projectId=project,action=fromObject["registration"]!.DeepClone()}))["actionId"].S();
            var already=(await guest.Tool("workspace_changes",selection))["matches"]!.AsArray().Single()!;
            That(already["actionId"].S()==key&&already["registration"]==null&&already["next"].S()=="registerView","Registration was duplicated");
            Console.WriteLine("DISCOVER Home filtered by pack + function + port, no offer before Run, exact owner-approved context, one live registration");
            var call=new{scopeId,projectId=project,action=new{operation="invoke",actionId=key,inputs=new{units=28,eligible=false}}};
            var queued=await guest.Tool("workspace_stage",call);
            await page.Wait(model+".mcpState.invocations.some(x=>x.status==='pending')");
            await page.PointerClick(UI("mcp-revoke"));await page.Wait("!"+model+".mcpState.active");
            await guest.Tool("workspace_stage",call,true);
            await guest.Tool("workspace_changes",selection,true);
            That(Frames(store).Count==0&&(await page.Eval(model+".jobs.length")).I()==1,"Private registration executed or edited project");
            Console.WriteLine("CONTEXT untouched r0 real pointer + keyboard, MCP discovery, Run, pending call revoked, zero journal commits");
            await freshHost.GracefulQuit();
        }
        await using(var host=await StartHome(config,environment:env))
        await using(var client=Client())
        {
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var p=await Owner(host);
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.active");
            async Task<string> Scope()=>(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            string scopeId=await Scope();
            var ro=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=provider});
            That(ro["fields"]!.AsArray().All(x=>x!["returnExpression"] is null)&&!(await client.Names()).Contains("workspace_stage"),"Read-only proposal leak");
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));
            if(actions)await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));
            await p.Wait(model+".mcpState.active&&"+model+".mcpState.shareStatus");
            scopeId=await Scope();
            var catalog=await client.Tool("workspace_list",new{scopeId,projectId=project});
            var hit=catalog["rows"]!.AsArray().Single(x=>x!["id"].S()==function)!;
            var decl=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=hit["id"].S()});
            var id=decl["function"]!["provider"].S();
            var impl=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id});
            var slot=impl["fields"]!.AsArray().Single(x=>x!["field"].S()==field)!;
            var rule=slot["returnExpression"]??throw new IOException("Missing authoring contract "+impl);
            That(id==provider&&rule["function"].S()==function&&rule["inputs"]![1]!["type"].S()=="bool","Function declaration mismatch");
            Console.WriteLine("MCP signature "+decl["function"]!["signature"].S()+" -> "+id+" / "+slot["proposalKind"].S());
            var prior=await client.Tool("workspace_read",new{scopeId,projectId=project,id,field});
            int version=prior["version"].I();
            object Value(string expression)=>new{kind=rule["kind"].S(),function,contractHash=rule["contractHash"].S(),implementationHash=rule["implementationHash"].S(),expression};
            Task<JsonNode> Stage(object value,bool error=false,string projectId=project,string? target=null)=>client.Tool("workspace_stage",new{scopeId,projectId,changes=new[]{new{id=target??id,field,version,value}}},error);
            foreach(string invalid in new[]{"notAnInput","units && eligible","eligible","units; return 1","System.Environment.TickCount","units++","eligible ? units : false","units /* hidden */","units + 999999999999","calls.First.Invoke()"})
                await Stage(Value(invalid),true);
            await Stage(Value(formula),true,"elsewhere");await Stage(Value(formula),true,target:Id("StartBody"));
            await Stage(after,true);
            var bad=Parse(J(Value(formula)));bad["contractHash"]=new string('0',64);await Stage(bad,true);
            await p.Eval(Inside(Page.OpenAction(other)));await p.Wait(Inside("windows.has("+J(other)+")"));
            await p.Fill(Inside(draft+".input"),"private note");
            await p.Eval(Inside(Page.OpenAction(provider)));await p.Wait(Inside("windows.has("+J(provider)+")"));
            await p.Fill(Inside(text+".input"),"return units + 1;");
            string stale=(await Stage(Value("units * 2")))["task"].S();
            string task;
            if(external)
            {
                // Optional independent stdio MCP author against this disposable owner only.
                Console.WriteLine("MCP OPERATOR READY "+instances);
                task="";
                for(int i=0;i<300&&task=="";i++){
                    var pending=await client.Tool("workspace_changes",new{scopeId,projectId=project});
                    task=pending.AsArray().SingleOrDefault(v=>v!["review"]!["after"]?.ToString()==after)?["task"]?.ToString()??"";
                    if(task=="")await Task.Delay(500);
                }
                That(task!="","No operator proposal");
            }
            else task=(await Stage(Value(formula)))["task"].S();
            That(Frames(store).Count==0&&prior["value"].S()=="return units;"&&(await p.Eval(model+".jobs.length")).I()==0,"Stage wrote data or ran code");
            await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.mcp");
            That((await p.Eval(model+".workerReview.after")).S()==after&&(await p.Eval(UI("worker-group-review")+".textContent.includes("+J(function)+")"))!.GetValue<bool>(),"Exact review missing");
            await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
            That(Frames(store).Count==0,"Owner draft conflict bypassed");
            await p.Click(Inside(text+".reset"));await p.Click(UI("worker-approve"));
            await p.Wait(Inside(text+".saved.value==="+J(after)));
            async Task<JsonNode> Status(string key)=>(await client.Tool("workspace_changes",new{scopeId,projectId=project,task=key})).AsArray().Single()!;
            That((await Status(task))["review"]!["confirmedRevision"].I()==1&&(await Status(task))["approvedResult"] is null&&
                !(await Status(stale))["review"]!["current"]!.GetValue<bool>(),"Stale or premature receipt");
            await Stage(Value("units + 1"),true);
            var current=await client.Tool("workspace_read",new{scopeId,projectId=project,id,field});
            That(current["value"].S()==after&&current["version"].I()==version+1,"Confirmed version not visible over MCP");
            That((await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='private note'")))!.GetValue<bool>()&&
                Frames(store).Single().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp"&&(await p.Eval(model+".jobs.length")).I()==0,"Draft/provenance mismatch");
            await p.Wait(UI("worker-review-status")+".textContent.includes('확정 r1')&&"+UI("worker-approve")+".disabled");
            That((await Status(task))["actionOptions"]!.AsArray().Count==0,"Premature action offer");
            bool loan=chat&&!shelf&&!external;
            Task<JsonNode> Offered(bool error=false)=>client.Tool("workspace_changes",new{scopeId,projectId=project,contextAction=true},error);
            if(loan){
                await Offered(true);
                var retired=scopeId;
                await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                await p.Click(UI("mcp-context-list"));
                await p.Wait(UI("mcp-context")+".options.length===2");
                await p.Fill(UI("mcp-context"),"0");
                await p.Wait(UI("mcp-context-info")+".textContent.includes("+J(provider)+")");
                await p.Capture(Path.Combine(tools.Evidence,"helper-loan.png"));
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.context?.revision===1");
                scopeId=await Scope();
                That(scopeId!=retired&&(await client.Tool("workspace_changes",new{scopeId,projectId=project})).AsArray().Count==0,"Scope inherited an author task");
                var option=await Offered();
                That(option["function"].S()==function&&option["owner"].S()==owner&&option["provider"].S()==provider&&
                     option["approvedTargets"]!.AsArray().Count==0&&!option.ToJsonString().Contains(formula),"Loan leaked code or approval");
                await client.Tool("workspace_stage",new{scopeId,projectId=project,action=new{operation="registerContext",owner,function,provider,
                    signature=option["signature"].S(),revision=1,target="portable"}},true);
                Console.WriteLine("CONTEXT selected in Home, fresh scope zero proposals, before Build refused");
            }
            await Run(host,p,"scores=0,22,0,47",1);
            if(!loan){
            await p.Wait(UI("worker-review-status")+".textContent.includes('portable run 성공')");
            var receipt=(await Status(task))["approvedResult"]!;
            That((await Status(stale))["approvedResult"] is null,"Unaccepted proposal received another task's result");
            That(receipt["revision"].I()==1&&receipt["status"].S()=="completed"&&receipt["operation"].S()=="run"&&receipt.AsObject().Count==4,"Unexpected share scope "+receipt);
            Console.WriteLine("MCP result "+receipt.ToJsonString());
            }
            if(actions)
            {
                var choice=loan?await Offered():null;
                if(loan)That(choice!["approvedTargets"]!.AsArray().Single().S()=="portable","Wrong target receipt");
                var offered=loan?new JsonArray(choice):(await Status(task))["actionOptions"]!.AsArray();
                That(offered.Count==(external?0:1),"Author-only action offer missing or leaked: "+offered);
                Task<JsonNode> Submit(object action,bool error=false,string projectId=project)=>client.Tool("workspace_stage",new{scopeId,projectId,action},error);
                object Register(long revision=1,string target="portable",string? binding=null)=>loan?
                    new{operation="registerContext",owner,function,provider=binding??provider,revision,target,signature=choice!["signature"].S()}:
                    new{operation="register",task,revision,target,owner,function,provider=binding??provider};
                string actionId="",requestId="";
                Task<JsonNode> Poll()=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,requestId});
                object Invoke(object inputs)=>new{operation="invoke",actionId,inputs};
                string row;
                if(external)
                {
                    await Submit(Register(),true);
                    await p.Wait(model+".mcpState.invocations?.some(v=>v.status==='pending')",60);
                    var pending=await p.Eval(model+".mcpState.invocations.find(v=>v.status==='pending')");
                    actionId=pending!["actionId"].S();requestId=pending["requestId"].S();
                    await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,requestId},error:true);
                }
                else
                {
                    if(loan){
                        var wrong=Parse(J(Register()));wrong["signature"]="(int units) -> bool";await Submit(wrong,true);
                        var forged=Parse(J(Register()));forged["owner"]=other;await Submit(forged,true);
                        await Submit(new{operation="register",task,revision=1,target="portable",owner,function,provider},true);
                    }
                    var spec=loan?(await Submit(Register()))["spec"]!:offered[0]!;
                    if(loan){
                        That(spec["sessionOnly"]!.GetValue<bool>()&&spec["existingContext"]!.GetValue<bool>(),"Unexpected persistence");
                        Console.WriteLine("CONTEXT registered exact approved portable expression, mismatched signature/owner and former task refused");
                    }
                    That(spec["function"].S()==function&&spec["provider"].S()==provider&&spec["owner"].S()==owner&&
                        spec["inputSchema"]!["properties"]!["eligible"]!["type"].S()=="boolean"&&spec["outputSchema"]!["type"].S()=="integer","Incorrect Action signature");
                    await Submit(Register(0),true);await Submit(Register(target:"windows"),true);await Submit(Register(binding:Id("StartBody")),true);
                    await Submit(Register(),true,"elsewhere");
                    var registration=await Submit(Register());actionId=registration["actionId"].S();
                    That((await Submit(Register()))["actionId"].S()==actionId,"Duplicate registration");
                    foreach(object invalid in new object[]{new{units="11",eligible=true},new{units=11,eligible=1},new{units=11},new{units=11,eligible=true,command="x"},new{units=2147483648L,eligible=true}})
                        await Submit(Invoke(invalid),true);
                    requestId=(await Submit(Invoke(new{units=9,eligible=false})))["requestId"].S();
                    var reject="document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"] [data-accept=false]')";
                    await p.Wait("!!"+reject);await p.Click(reject);
                    await p.Wait(model+".mcpState.invocations.find(v=>v.requestId==="+J(requestId)+").status==='rejected'");
                    That((await Poll())["status"].S()=="rejected"&&(await Poll())["value"] is null,"Rejected action leaked a result");
                    requestId=(await Submit(Invoke(new{eligible=true,units=11})))["requestId"].S();
                    That((await Poll())["status"].S()=="pending","Call not awaiting owner");
                }
                row="document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"]')";
                await p.Wait(row+"?.textContent.includes('int units = 11, bool eligible = true')");
                That((await p.Eval(model+".jobs.length")).I()==1&&Frames(store).Count==1,"Action staged a job or edit automatically");
                await p.Click(row+".querySelector('[data-accept=true]')");
                await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                string job=(await p.Eval(model+".jobs.find(j=>j.kind==='context'&&j.state==='awaiting-approval').id")).S();
                var proof=await host.Review(job);var ctx=proof["context"]!;
                That(proof["revision"].I()==1&&proof["target"].S()=="portable"&&ctx["function"].S()==function&&ctx["provider"].S()==provider&&
                    ctx["owner"].S()==owner&&ctx["args"]![0].I()==11&&ctx["args"]![1]!.GetValue<bool>(),"Wrong Action approval basis");
                if(!external)That((await Poll())["status"].S()=="awaiting-approval"&&(await Poll())["value"] is null,"Action bypassed host");
                await host.Command("approve "+job+" "+proof["approval"].S());
                await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",150);
                await p.Wait("finalJobLogs.has("+J(job)+")");
                var log=(await p.Eval("jobLogs.get("+J(job)+")")).S();
                That(log.Contains("Result: 62"),"Action output mismatch "+log);
                await p.Wait(row+"?.textContent.includes('반환값 62')");
                if(!external)
                {
                    var actual=await Poll();That(actual["value"].I()==62&&actual["status"].S()=="completed"&&actual["revision"].I()==1&&actual["stdout"] is null,"No typed MCP result");
                }
                Console.WriteLine("ACTION approved portable r1 "+function+" (11, true) -> 62");
                That(Frames(store).Count==1&&(await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='private note'")))!.GetValue<bool>(),"Action changed project or draft");
                if(external)
                {
                    // The operator sends a second request using the received integer.
                    // Do not revoke while the first result is still in the relay queue.
                    await p.Wait(model+".mcpState.invocations.some(v=>v.actionId==="+J(actionId)+"&&v.inputs[0].value===62&&v.inputs[1].value===false&&v.status==='stale')",45);
                    That((await p.Eval(model+".jobs.length")).I()==2,"Disconnected follow-up started a job");
                    Console.WriteLine("Confirmed Connect reuse of 62, pending call invalid after disconnect");
                }
                else if(views)
                {
                    const string key="Count";
                    var one=Id("Anchorone");var two=Id("Anchortwo");
                    var viewSource=catalog["rows"]!.AsArray().Single(x=>x!["id"].S()==Id("Sourceview"));
                    var blueprint=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=viewSource!["id"].S()}))["projectView"]!;
                    That(blueprint!=null&&blueprint["target"].S()==one,"Confirmed view unavailable");
                    var obj=await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=blueprint!["target"].S()});
                    var meta=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                    var spec=meta["spec"]!;
                    string schema=obj["schemaId"].S();
                    var fieldName=obj["fields"]!.AsArray().Single(x=>x!["field"].S()==key&&x["type"].S()==spec["returnType"].S())!["field"].S();
                    var props=spec["inputSchema"]!["properties"]!.AsObject();
                    string unit=props.Single(x=>x.Value!["type"].S()=="integer").Key;
                    string toggle=props.Single(x=>x.Value!["type"].S()=="boolean").Key;
                    object View(string? scope=null,string? output=null,string? from=null,string? exemplar=null)=>new{
                        operation=meta["viewContract"]!["operation"].S(),actionId,example=exemplar??one,schema=scope??schema,
                        title="수량 계산기",layout=blueprint["renderer"].S(),button="계산",caption="Name",output=output??fieldName,
                        controls=new object[]{new{name=toggle,label="계산 허용"},new{name=unit,label="개수",field=from??fieldName}}};
                    await Submit(View(output:"Name"),true);await Submit(View(from:"Name"),true);
                    await Submit(View(scope:Id("OtherSchema")),true);await Submit(View(exemplar:other),true);
                    await Submit(View(),true,"elsewhere");
                    var pinQuery=new{scopeId,projectId=project,actionId,example=one};
                    var match=(await client.Tool("workspace_changes",pinQuery))["bindings"]!;
                    var boolKinds=match["inputs"]!.AsArray().Single(i=>i!["name"].S()==toggle)!["kinds"]!;
                    That(boolKinds.AsArray().Select(i=>i.S()).SequenceEqual(new[]{"toggle","choice"})&&
                        match["results"]!.AsArray().Single()!["source"].S()=="$return"&&
                        !match.ToJsonString().Contains("동일 이름"),"Wrong control hints or leaked object value");
                    var incompatible=(await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId,example=owner}))["bindings"]!;
                    That(incompatible["reason"].S()=="no_direct_result_field"&&incompatible["next"].S().Contains("invoke"),
                        "No explanation for incompatible result");
                    var added=await Submit(View());string viewId=added["viewId"].S();
                    var lookup=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                    That(lookup["views"]!.AsArray().Single()!["viewId"].S()==viewId&&added["function"].S()==function,"Missing authored template");
                    await using(var peer=Client()){
                        await peer.Initialize();
                        await peer.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                        await peer.Tool("workspace_changes",new{scopeId,projectId=project,actionId},true);
                        await peer.Tool("workspace_changes",pinQuery,true);
                        await peer.Tool("workspace_changes",new{scopeId,projectId=project,actionId,preview=View()},true);
                        await peer.Tool("workspace_stage",new{scopeId,projectId=project,action=View()},true);
                    }
                    string Container(string id)=>"document.querySelector('[data-helper-object=\""+id+"\"]')";
                    string Element(string id,string selector)=>Inside(Container(id)+"?.closest('.window')?.querySelector("+J(selector)+")");
                    string Field(string id)=>"documents.get("+J(id)+").fields.get('Count')";
                    string Button(string id,string part)=>Element(id,"[data-helper-"+part+"]");
                    string Mirror(string id,string part)=>Element(id,"[data-mirror-action="+part+"]");
                    async Task Panel(){
                        if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(UI("mcp-toggle"));
                    }
                    async Task Open(string id){
                        await Panel();
                        await p.Fill("document.querySelector('[data-helper-view=\""+viewId+"\"]')",id);
                        await p.Click("document.querySelector('[data-open-helper=\""+viewId+"\"]')");
                        await p.Wait(Inside(Container(id)+"?.textContent.includes('동일 이름 · "+id+"')"));
                        await p.Wait("!"+model+".mcpOpen");
                    }
                    async Task Close(string id){
                        await p.Click(Inside("[..."+Container(id)+".closest('.window').querySelectorAll('.panel-heading button')].find(b=>b.textContent==='닫기')"));
                        await p.Wait(Inside("!"+Container(id)));
                    }
                    var firstUnit=host.ActionTiming().Single();previousCode=firstUnit["Code"].S();
                    Console.WriteLine("COLD "+J(firstUnit));
                    That(firstUnit["Compiled"].I()==1&&firstUnit["Reused"].I()==0,"Expected one private unit");
                    int observedActions=1;
                    async Task Approved(int count,int result,string? bound=null,string channel="headless"){
                        await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                        var token=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                        var approvalView=await host.Review(token);var invocation=approvalView["context"]!;
                        That(invocation["function"].S()==function&&invocation["provider"].S()==provider&&invocation["args"]![0].I()==count&&invocation["args"]![1]!.GetValue<bool>(),"View submitted wrong inputs");
                        await host.Command("approve "+token+" "+approvalView["approval"].S());
                        await p.Wait(model+".jobs.some(j=>j.id==="+J(token)+"&&j.state==='completed')",150);
                        if(bound!=null)await p.Wait(Inside(Container(bound)+".textContent.includes('반환값 "+result+" · Count')"));
                        var reports=host.ActionTiming();
                        That(reports.Length==++observedActions,"Missing execution receipt");
                        var report=reports.Last();
                        Console.WriteLine("REPEAT "+J(report));
                        That(report["Compiled"].I()==0&&report["Reused"].I()==1&&
                            report["Code"].S()==firstUnit["Code"].S()&&report["stages"]!["replay"].I()==1&&
                            report["stages"]!["stagedFiles"].I()==0,"Repeated private Action reconstructed source or regenerated code");
                        Console.WriteLine("View receipt "+(bound??channel)+" "+function+" ("+count+", true) -> "+result);
                    }
                    await p.Eval(Inside(Page.OpenAction(two)));await p.Wait(Inside("windows.has("+J(two)+")"));
                    async Task RejectRequest(string dest,object inputs){
                        string body=J(new{id=project,viewId,objectId=dest,operation="invoke",inputs,requestId=Guid.NewGuid().ToString("N")});
                        var code=await p.Eval("request('/home/mcp/view',"+body+").then(()=>200,e=>e.status)");
                        That(code.I() is 400 or 409,"Accepted wrong schema or override "+code);
                    }
                    await RejectRequest(other,new{eligible=true});
                    await RejectRequest(one,new{units=135,eligible=true});
                    await RejectRequest(one,new{eligible=1});
                    await Open(one);
                    await p.Click(Button(one,"input"));await p.Click(Button(one,"run"));
                    if(shelf){
                        await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                        var edit=JsonSerializer.SerializeToNode(View())!.AsObject();
                        edit["replaceViewId"]=viewId;
                        edit["button"]="다시 계산";
                        That((await Submit(edit,true))["code"].S()=="view_changed_or_busy","In-flight work replaced");
                        await Approved(3,22,one);
                        viewId=(await Submit(edit))["viewId"].S();
                        await p.Click(Button(one,"apply"));
                        await p.Wait(Inside(Container(one)+".textContent.includes('최신 창')"));
                        That((await p.Eval(Inside("!"+Field(one)+".dirty")))!.GetValue<bool>(),"Applied stale view result");
                        Console.WriteLine("VIEWS single result, typed bool choices, private peer denied, incompatible object explained, busy and stale result refused");
                        That((await p.Eval(Button(one,"cancel")+".disabled"))!.GetValue<bool>(),"Stale result remained active");
                    }else{
                        await Approved(3,22,one);
                        await p.Click(Button(one,"cancel"));
                    }
                    That((await p.Eval(Button(one,"apply")+".disabled&&"+Inside("!"+Field(one)+".dirty")))!.GetValue<bool>(),"Cancel changed data");
                    await Close(one);
                    await Panel();requestId=(await Submit(Invoke(new{eligible=true,units=6})))["requestId"].S();
                    await p.Click("document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"] [data-accept=true]')");
                    await Approved(6,37);
                    That((await Poll())["value"].I()==37,"Closed View lost callable Action");
                    if(chat)
                    {
                        const string state=model+".helperState";
                        string Cmd(string op)=>"document.querySelector('[data-chat-command="+op+"]')";
                        string Control(string name)=>"document.querySelector('[data-chat-field="+name+"]')";
                        string Tile(string name)=>"document.querySelector('[data-helper-id="+name+"]')";
                        string result="document.querySelector('[data-chat-result]')";
                        Task<JsonNode> Inspect()=>client.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                        async Task Talk(string message){
                            await p.Fill(UI("helper-chat-input"),message);await p.Click(UI("helper-chat-send"));
                            await p.Wait(UI("helper-chat-history")+".textContent.includes("+J(message)+")&&"+UI("helper-chat-input")+".value===''&&"+state+".pending===null",40);
                        }
                        That((await Inspect())["chat"] is null,"Implicit chat access");
                        await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                        await p.Wait(state+"?.state==='ready'&&"+state+".pending===null",120);
                        await Talk("private-chief-message");
                        await p.Eval(UI("helper-diagnostics")+".open=true");
                        foreach(var (name,value) in new[]{("action","recruit"),("actor","chief"),("team","layout"),("text","careful"),("extra","layout"),("epoch","1")})await p.Fill(UI("helper-"+name),value);
                        await p.Click(UI("helper-send"));await p.Wait(Tile("layout")+"!==null&&"+state+".pending===null");
                        await p.Eval(UI("helper-diagnostics")+".open=false");
                        await p.Click(Tile("layout"));await p.Wait(model+".helperSelected==='layout'&&"+model+".helperContexts.has('layout')&&"+state+".pending===null");
                        await Talk("private-layout-message");
                        await p.Fill(UI("helper-chat-input"),"unsent-private-layout");
                        await p.Click(Tile("chief"));await p.Wait(state+".pending===null&&"+model+".helperSelected==='chief'");
                        if(shelf){
                            var offer=new{operation="requestChat",actionId,title="요청한 판정",button="확인",result="합계",
                                controls=new[]{new{name=unit,label="수량",kind="integer"},new{name=toggle,label="대상",kind="choice"}}};
                            await client.Tool("workspace_changes",new{scopeId,projectId="other",actionId,preview=offer},true);
                            await Submit(offer);
                            await p.Wait(Cmd("decline-panel")+"!==null&&"+model+".chatTool.actor==='chief'");
                            var pending=(await p.Eval(model+".chatTool.actions.find(a=>a.actionId==="+J(actionId)+").request.digest")).S();
                            var cross=J(new{id=project,actor="layout",operation="approve-panel",instance=(await p.Eval(model+".chatTool.instance")).S(),actionId,digest=pending});
                            That((await p.Eval("request('/home/mcp/chat',"+cross+").then(()=>200,e=>e.status)")).I()==409,"Cross-Helper grant");
                            await p.Click(Cmd("decline-panel"));await p.Wait(Cmd("bind")+"!==null");
                            var denied=await Inspect();
                            That(denied["chat"]==null&&denied["chatRequest"].S()=="declined"&&!denied.ToJsonString().Contains("private-"),
                                "Decline exposed private state or permission");
                            await Submit(offer,true);
                            Console.WriteLine("IMPACT distinct Helper and project refused, owner decline with no access, request replay refused");
                        }
                        await p.Click(Cmd("bind"));
                        await p.Wait(model+".chatTool?.chat?.actor==='chief'");
                        var granted=(await Inspect())["chat"]!;
                        var instance=(await p.Eval(model+".chatTool.instance")).S();
                        async Task RejectChat(string actor,int version,int sequence,string operation="invoke"){
                            string body=J(new{id=project,actor,operation,instance,actionId,binding=granted["binding"].S(),
                                version,sequence,inputs=new{units=77,eligible=true}});
                            var code=await p.Eval("request('/home/mcp/chat',"+body+").then(()=>200,e=>e.status)");
                            That(code.I()==409,"Rejected chat expected "+actor+" "+code);
                        }
                        var binding=granted["binding"].S();
                        object Install(int version,string kind="choice",string? grant=null)=>new{
                            operation="setChat",actionId,binding=grant??binding,version,title="계산 도구",button="계산",result="합계",
                            controls=new[]{new{name=unit,label="수량",kind="integer"},new{name=toggle,label="대상",kind}}};
                        await Submit(Install(0,grant:new string('0',32)),true);
                        await Submit(Install(0,"integer"),true);await Submit(Install(0),true,"other");
                        await using(var outsider=Client()){
                            await outsider.Initialize();
                            await outsider.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
                            await outsider.Tool("workspace_changes",new{scopeId,projectId=project,actionId},true);
                            await outsider.Tool("workspace_stage",new{scopeId,projectId=project,action=Install(0)},true);
                        }
                        await Submit(Install(0));await Submit(Install(0),true);
                        await p.Wait(Control(toggle)+"?.tagName==='SELECT'");
                        await RejectChat("layout",1,1);
                        await RejectChat("chief",0,1);
                        await Talk("chat-still-operates");
                        await p.Fill(UI("helper-chat-input"),"unsent-private-chief");
                        await p.Fill(Control(unit),"0");await p.Fill(Control(toggle),"false");
                        That((await Inspect())["chat"]!["snapshot"] is null,"Unpublished input leaked");
                        await p.Click(Cmd("publish"));await p.Wait(result+"?.textContent.includes('units = 0')");
                        await RejectChat("chief",1,1,"publish");
                        await client.Tool("workspace_changes",new{scopeId,projectId="other",actionId},true);
                        var published=(await Inspect())["chat"]!["snapshot"]!;
                        That(published["inputs"]![unit].I()==0&&!published["inputs"]![toggle]!.GetValue<bool>()&&published["invocation"] is null,"Missing false or zero");
                        await p.Click(Cmd("clear"));await p.Wait(model+".chatTool.chat.snapshot===null");
                        That((await Inspect())["chat"]!["snapshot"] is null&&Frames(store).Count==1&&(await p.Eval(model+".jobs.length")).I()==4,"Cancel or publication saved or invoked");
                        await p.Fill(Control(unit),"7");await p.Fill(Control(toggle),"true");await p.Click(Cmd("invoke"));
                        await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",90);
                        var pendingChat=(await Inspect())["chat"]!["snapshot"]!["invocation"]!;
                        That(pendingChat["value"] is null&&pendingChat["status"].S()=="awaiting-approval","Chat bypassed approval");
                        if(shelf)That((await Submit(Install(1,"toggle"),true))["code"].S()=="view_changed_or_busy","Pending chat replaced");
                        await p.Fill(Control(unit),"999");await p.Fill(Control(toggle),"false");
                        await p.Click(UI("helper-panel-close"));
                        await Approved(7,42,channel:"chat");
                        var observed=await Inspect();var snapshot=observed["chat"]!["snapshot"]!;
                        That(snapshot["inputs"]![unit].I()==7&&snapshot["inputs"]![toggle]!.GetValue<bool>()&&
                            snapshot["invocation"]!["value"].I()==42&&snapshot["invocation"]!["function"].S()==function&&
                            !observed.ToJsonString().Contains("private-")&&!observed.ToJsonString().Contains(":999,")&&!observed.ToJsonString().Contains("chat-still-operates"),"Chat readback mismatch or private leak");
                        await p.Click(UI("helper-toggle"));
                        await p.Wait(result+"?.textContent.includes('합계 42')&&"+Control(unit)+".value==='999'&&"+Control(toggle)+".value==='false'");
                        await p.Click(Tile("layout"));await p.Wait(UI("helper-chat-input")+".value==='unsent-private-layout'&&"+Control(unit)+"===null");
                        That(!(await p.Eval(UI("helper-chat-history")+".textContent.includes('private-chief-message')"))!.GetValue<bool>(),"Private chat leak");
                        await p.Click(Tile("chief"));await p.Wait(UI("helper-chat-input")+".value==='unsent-private-chief'&&"+Control(unit)+"?.value==='999'");
                        await Submit(Install(1,"toggle"));await p.Wait(Control(toggle)+"?.type==='checkbox'");
                        That((await Inspect())["chat"]!["snapshot"] is null,"Old readback survived replacement");
                        That((await p.Eval(Control(unit)+".value==='999'&&"+UI("helper-chat-input")+".value==='unsent-private-chief'"))!.GetValue<bool>(),"Unpublished draft lost");
                        await p.Fill(Control(unit),"12");await p.Click(Cmd("invoke"));
                        await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",90);await p.Click(UI("stop"));
                        await p.Wait(result+"?.textContent.includes('cancelled')");
                        var stopped=(await Inspect())["chat"]!["snapshot"]!["invocation"]!;
                        That(stopped["status"].S()=="cancelled"&&stopped["value"] is null,"Cancelled result leaked");
                        await Submit(new{operation="removeChat",actionId,binding,version=2});
                        await p.Wait(Control(unit)+"===null&&"+Cmd("revoke")+"!==null");
                        await Submit(Install(2),true);await Submit(Install(3));
                        await p.Wait(Control(unit)+"!==null");await p.Click(Cmd("revoke"));await p.Wait(Cmd("bind")+"!==null");
                        await Submit(Install(4),true);
                        That((await Inspect())["chat"] is null&&Frames(store).Count==1&&
                            (await p.Eval(UI("helper-chat-input")+".value==='unsent-private-chief'&&"+Inside(draft+".input.value==='private note'")))!.GetValue<bool>(),"Grant, message or draft isolation failed");
                        await Talk("after-tools");
                        await p.Click(Cmd("bind"));await p.Wait(model+".chatTool?.chat?.actor==='chief'");
                        var renewed=(await Inspect())["chat"]!;
                        That(renewed["binding"].S()!=binding&&renewed["snapshot"] is null,"Reused expired authorization");
                        await Submit(Install(0),true);
                        await Submit(Install(0,grant:renewed["binding"].S()));
                        await p.Wait(Control(unit)+"?.value===''");
                        await p.Fill(Control(unit),"18");await p.Click(Cmd("publish"));
                        await p.Wait(result+"?.textContent.includes('units = 18')");
                        if(shelf){
                            await p.Click(Shelf("open"));await p.Fill(Shelf("name"),"같은 도구");
                            await p.Fill(Shelf("editor"),viewId);
                            await p.Click(Shelf("store"));await p.Click(Shelf("cancel"));
                            That(!Directory.EnumerateDirectories(instances,"tools-v1-*").Any(),"Cancel created durable data");
                            var staleSave=await p.Eval("request('/home/mcp/chat',{id:'shared',actor:'chief',instance:"+model+".chatTool.instance,operation:'library'})");
                            await p.Click(Shelf("store"));await p.Click(Shelf("confirm"));
                            await p.Wait(Shelf("pick")+"?.options.length===2||"+UI("tool-library")+".textContent.includes('거부')");
                            That((await p.Eval(Shelf("pick")+"!==null"))!.GetValue<bool>(),"First store failed "+(await p.Eval(UI("tool-library")+".textContent")).S());
                            savedId=(await p.Eval(Shelf("pick")+".options[1].value")).S();
                            var staleBody=J(new{id=project,actor="chief",operation="store",instance=model,name="stale",digest=staleSave!["digest"].S(),shelfVersion=0});
                            That((await p.Eval("request('/home/mcp/chat',{..."+staleBody+",instance:"+model+".chatTool.instance}).then(()=>200,e=>e.status)")).I()==409,"Old library mutation accepted");
                            await p.Fill(Shelf("name"),"같은 도구");await p.Click(Shelf("store"));await p.Click(Shelf("confirm"));
                            await p.Wait(Shelf("pick")+"?.options.length===3");
                            otherSaved=(await p.Eval(Shelf("pick")+".options[2].value")).S();
                            That(savedId!=otherSaved&&Frames(store).Count==1,"Named tool collision or project edited");
                            await p.Click(Tile("layout"));await p.Wait(model+".helperSelected==='layout'");
                            await p.Click(Shelf("open"));await p.Wait(UI("tool-library")+".textContent.includes('0개')");
                            That((await p.Eval(Shelf("pick")+"===null"))!.GetValue<bool>(),"Other Helper discovered library");
                            await p.Click(Tile("chief"));await p.Wait(model+".helperSelected==='chief'");
                            Console.WriteLine("SHELF PASS owner-only save, cancel, stale request, same names with distinct IDs, second Helper empty");
                        }
                        Console.WriteLine("CHAT PASS explicit Helper binding, private conversations, zero/false publication and clear, closed panel (7,true) -> 42 while current (999,false), toggle replacement, cancellation, removal, revoke");
                    }
                    await Open(one);await Open(two);
                    await p.Click(Button(one,"input"));await p.Click(Button(one,"run"));await Approved(3,22,one);
                    That(!(await p.Eval(Button(two,"input")+".checked"))!.GetValue<bool>(),"Shared control state");
                    await p.Click(Button(two,"input"));await p.Click(Button(two,"run"));await Approved(4,27,two);
                    var privateRequest=(await p.Eval(Inside("typeof helperSubjects==='function'&&"+Container(two)+".dataset.helperObject"))).S();
                    That(privateRequest==two&&(await p.Eval(model+".mcpState.invocations.length")).I()==3,"Private View activity exposed as MCP requests");
                    await p.Fill(Element(one,"[data-mirror-field=Count] input"),"81");
                    await p.Click(Button(one,"apply"));await p.Wait(Inside(Container(one)+".textContent.includes('권한이 변경')"));
                    That((await p.Eval(Inside(Field(one)+".input.value==='81'")))!.GetValue<bool>(),"Changed input was replaced");
                    await p.Click(Mirror(one,"reset"));
                    await p.Click(Button(one,"run"));await Approved(3,22,one);
                    await p.Click(Button(two,"apply"));await p.Wait(Inside(Field(two)+".dirty&&"+Field(two)+".input.value==='27'"));
                    await p.Click(Button(one,"apply"));await p.Wait(Inside(Field(one)+".dirty&&"+Field(one)+".input.value==='22'"));
                    async Task<int> Confirmed(string id)=>(await client.Tool("workspace_read",new{scopeId,projectId=project,id,field=key}))["value"].I();
                    That(await Confirmed(one)==3&&await Confirmed(two)==4&&Frames(store).Count==1,"Preview or Apply wrote the project");
                    var jobsBefore=(await p.Eval(model+".jobs.length")).I();
                    long mark=host.Trace is null?0:new FileInfo(host.Trace).Length;
                    await p.Click(Mirror(one,"save"));await p.Wait(Inside(Field(one)+".saved.value===22"));
                    That((await p.Eval(model+".jobs.length")).I()==jobsBefore,"View data Save submitted a new job");
                    if(host.Trace is { } viewTrace)
                    {
                        string events=Encoding.UTF8.GetString(File.ReadAllBytes(viewTrace).AsSpan(checked((int)mark)));
                        That(!events.Contains("execve(")&&!events.Contains("confectory-approved-pack-cache-")&&
                            !events.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                            "View data Save entered compiler, pack cache or project DLL");
                        Console.WriteLine("View Save trace: no exec, compiler capsule or project DLL access");
                    }
                    That(await Confirmed(one)==22&&await Confirmed(two)==4&&Frames(store).Count==2,"Incorrect scalar Save");
                    await Submit(View(),true);
                    if(chat){
                        var invalidated=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                        if(loan){await Offered(true);await Submit(Register(),true);}
                        That(!invalidated["current"]!.GetValue<bool>()&&invalidated["chat"] is null,"Stale chat leaked across revisions");
                        Console.WriteLine("CHAT PASS renewed binding, stale actor, version, publication and confirmed revision isolation");
                    }
                    await p.Click(Mirror(two,"reset"));await p.Click(Button(two,"run"));
                    await p.Wait(Inside(Container(two)+".textContent.includes('요청 거부')"));
                    That((await p.Eval(model+".jobs.length")).I()==(chat?9:7),"Stale View requested a job");
                    await p.Fill(Element(two,"[data-mirror-field=Count] input"),"32");
                    await p.Click(Button(one,"undo"));await p.Wait(Inside(Field(one)+".dirty&&"+Field(one)+".input.value==='3'"));
                    await p.Click(Mirror(one,"save"));await p.Wait(Inside(Field(one)+".saved.value===3"));
                    That(Frames(store).Count==3&&await Confirmed(one)==3&&await Confirmed(two)==4&&
                        (await p.Eval(Inside(Field(two)+".input.value==='32'&&"+Field(two)+".dirty&&"+draft+".input.value==='private note'")))!.GetValue<bool>(),"Undo or draft isolation failed");
                    await Panel();await p.Wait(model+".mcpState.objectViews.length===0");
                    Console.WriteLine("View PASS exact schema + same names, cancellation, private controls, headless reuse, scalar Save and explicit restore Save r3, stale rejection");
                }
                else
                {
                    string previous=requestId;
                    requestId=(await Submit(Invoke(new{units=0,eligible=false})))["requestId"].S();
                    var cancel="document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"] [data-accept=true]')";
                    await p.Click(cancel);
                    await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                    await p.Click(UI("stop"));
                    await p.Wait(model+".mcpState.invocations.some(v=>v.requestId==="+J(requestId)+"&&v.status==='cancelled')");
                    That((await Poll())["status"].S()=="cancelled"&&(await Poll())["value"] is null,"Cancelled call returned data");
                    requestId=previous;
                    await p.Click(Inside(draft+".save"));await p.Wait(Inside(draft+".saved.value==='private note'"));
                    That((await Poll())["status"].S()=="stale"&&(await Poll())["value"] is null,"Old action result reused on new project revision");
                    await Submit(Invoke(new{units=4,eligible=true}),true);
                }
            }
            else That((await Status(task))["actionOptions"]!.AsArray().Count==0,"Action without explicit permission");
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await client.Tool("workspace_changes",new{scopeId,projectId=project},error:true);
            await host.GracefulQuit();
        }
        await using(var host=await StartHome(config,environment:env))
        {
            await using var p=await Owner(host);
            await p.Eval(Inside(Page.OpenAction(provider)));await p.Wait(Inside(text+".saved.value==="+J(after)));
            That(!(await p.Eval(model+".mcpState.active"))!.GetValue<bool>(),"Grant survived restart");
            if(views){
                That((await p.Eval(model+".mcpState.objectViews.length")).I()==0,"View grant survived restart");
                foreach(var (id,count) in new[]{(Id("Anchorone"),3),(Id("Anchortwo"),4)}){
                    await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside(Page.State(id,"Count")+".saved.value==="+count));
                }
            }
            if(shelf)
            {
                await using var fresh=Client();
                await fresh.Initialize();
                var engines=await fresh.Tool("confectory_instances",new{});
                var connect=new{instanceId=engines["instances"]![0]!["instanceId"].S()};
                await fresh.Tool("confectory_connect",connect);
                await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
                await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
                string scopeId=(await fresh.Tool("confectory_status",new{}))["scope"]!["id"].S();
                Task<JsonNode> Stage(object action,bool error=false)=>fresh.Tool("workspace_stage",new{scopeId,projectId=project,action},error);
                string pairCode=(await Stage(new{operation="requestPair"}))["pairCode"].S();
                var pairing=new{scopeId,projectId=project,pairCode};
                async Task<JsonArray> Discover()=>(await fresh.Tool("workspace_changes",pairing))["tools"]!.AsArray();
                That((await Discover()).Count==0,"Automatic regrant");
                await using(var peer=Client()){
                    await peer.Initialize();await peer.Tool("confectory_connect",connect);
                    await peer.Tool("workspace_changes",pairing,true);
                }
                await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
                await p.Wait(model+".helperState?.state==='ready'&&"+model+".helperSelected==='chief'",120);
                await p.Click(Shelf("open"));await p.Wait(Shelf("pick")+"?.options.length===3");
                await p.Fill(Shelf("pick"),savedId);await p.Fill(Shelf("code"),pairCode);
                await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
                await p.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                That((await Discover()).Count==0&&(await p.Eval(model+".jobs.length")).I()==0,"Restored without fresh Build");
                await Run(host,p,"scores=0,22,0,47",3);
                await p.Fill(Shelf("code"),new string('0',32));
                await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
                await p.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                That((await Discover()).Count==0,"Accepted wrong client");
                await p.Fill(Shelf("code"),pairCode);await p.Click(Shelf("edit-chat"));
                await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
                string number="document.querySelector('[data-chat-field=units]')",toggle="document.querySelector('[data-chat-field=eligible]')";
                await p.Wait(number+"!==null||"+UI("tool-library")+".textContent.includes('연결 거부')");
                var paired=(await Discover()).Single()!;
                That(paired["toolId"].S()==savedId&&paired["function"].S()==function,"Wrong saved function");
                string actionId=paired["actionId"].S();
                Task<JsonNode> Describe()=>fresh.Tool("workspace_changes",new{scopeId,projectId=project,actionId});
                var restored=await Describe();var chatData=restored["chat"]!;
                string viewId=restored["views"]!.AsArray().Single()!["viewId"].S();
                That(chatData["snapshot"] is null&&(await p.Eval(number+".value===''"))!.GetValue<bool>(),"Private input persisted");
                Console.WriteLine("SHELF PASS cold restart, fresh approval and new client required, restored one exact ID without screen state");
                async Task Approve(int count,int value,string mode)
                {
                    await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                    var token=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                    var review=await host.Review(token);var ctx=review["context"]!;
                    That(ctx["function"].S()==function&&ctx["provider"].S()==provider&&ctx["args"]![0].I()==count&&ctx["args"]![1]!.GetValue<bool>(),"Wrong restored arguments");
                    await host.Command("approve "+token+" "+review["approval"].S());
                    await p.Wait(model+".jobs.some(j=>j.id==="+J(token)+"&&j.state==='completed')",150);
                    await p.Wait("finalJobLogs.has("+J(token)+")");
                    That((await p.Eval("jobLogs.get("+J(token)+")")).S().Contains("Result: "+value),"Incorrect runtime output");
                    var samples=host.ActionTiming();
                    var last=samples.Last();
                    Console.WriteLine("RESTORED "+mode+" "+J(last));
                    That(samples[0]["UnitSource"].S()=="disk"&&last["Code"].S()==previousCode&&
                        last["Compiled"].I()==0&&last["Reused"].I()==1,"Cold session or View replacement mixed implementation and data");
                    Console.WriteLine("SHELF Run "+mode+" "+function+" ("+count+", true) -> "+value);
                }
                await p.Fill(number,"9");await p.Fill(toggle,"true");await p.Click("document.querySelector('[data-chat-command=invoke]')");
                await Approve(9,52,"chat");
                That((await Describe())["chat"]!["snapshot"]!["invocation"]!["value"].I()==52,"Missing resumed result");
                await Stage(new{operation="setChat",actionId,binding=chatData["binding"].S(),version=chatData["version"].I(),title="변경한 도구",button="평가",result="출력",
                    controls=new[]{new{name="units",label="개수",kind="integer"},new{name="eligible",label="허용",kind="toggle"}}});
                await p.Wait(toggle+"?.type==='checkbox'");
                await p.Click(Shelf("open"));await p.Fill(Shelf("pick"),savedId);await p.Fill(Shelf("editor"),viewId);
                await p.Click(Shelf("replace"));await p.Click(Shelf("confirm"));
                await p.Wait(UI("tool-library")+".textContent.includes('교체 완료')");
                await p.Click(UI("mcp-toggle"));
                var one=Id("Anchorone");
                await p.Fill("document.querySelector('[data-helper-view=\""+viewId+"\"]')",one);
                await p.Click("document.querySelector('[data-open-helper=\""+viewId+"\"]')");
                string Part(string part)=>Inside("document.querySelector('[data-helper-object=\""+one+"\"]')?.closest('.window')?.querySelector('[data-helper-"+part+"]')");
                await p.Click(Part("input"));await p.Click(Part("run"));await Approve(3,22,"object");
                await p.Click(UI("mcp-toggle"));
                var requestId=(await Stage(new{operation="invoke",actionId,inputs=new{units=10,eligible=true}}))["requestId"].S();
                await p.Click("document.querySelector('#mcp-invocations [data-action-request=\""+requestId+"\"] [data-accept=true]')");
                await Approve(10,57,"headless");
                That((await fresh.Tool("workspace_changes",new{scopeId,projectId=project,actionId,requestId}))["value"].I()==57,"Wrong restored headless result");
                await p.Click(UI("helper-toggle"));await p.Click(Shelf("open"));await p.Fill(Shelf("pick"),otherSaved);
                await p.Click(Shelf("delete"));await p.Click(Shelf("cancel"));await p.Click(Shelf("delete"));await p.Click(Shelf("confirm"));
                await p.Wait(Shelf("pick")+"?.options.length===2");
                That((await Discover()).Count==1&&(await p.Eval(Shelf("pick")+".options[1].value")).S()==savedId,"Deleted wrong tool");
                await p.Click(UI("mcp-toggle"));await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
                await fresh.Tool("workspace_changes",pairing,true);
                Console.WriteLine("SHELF PASS edit, explicit replace, cancel, delete twin, revoke, project unchanged");
            }
            else await Run(host,p,"scores=0,22,0,47",views?3:actions&&!external?2:1);
            await host.GracefulQuit();
        }
        if(shelf){
            var incompatible=OlderToolDeclarations(instances);
            await using var host=await StartHome(config,environment:env);
            await using var p=await Owner(host);
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
            await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));await p.Wait(model+".helperState?.state==='ready'",120);
            await p.Click(Shelf("open"));await p.Wait(Shelf("pick")+"?.options.length===6");
            await p.Fill(Shelf("pick"),savedId);
            That((await p.Eval(UI("tool-library")+".textContent.includes('변경한 도구')&&"+model+".jobs.length===0&&"+model+".mcpState.objectViews.length===0"))!.GetValue<bool>(),"Updated declaration or permission boundary lost");
            var journal=File.ReadAllBytes(Path.Combine(Directory.EnumerateDirectories(instances,"tools-v1-*").Single(),"confirmed.journal"));
            var content=Encoding.UTF8.GetString(journal);
            foreach(var marker in new[]{"private-","chat-still-operates","\"snapshot\"","\"actionId\"","\"invocation\"","\"pairCode\"","\"binding\"","\"requestId\"","\"viewId\"","\"body:common\""})
                That(!content.Contains(marker),"Unexpected runtime field in personal library");
            await using var client=Client();
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            var scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            var pairCode=(await client.Tool("workspace_stage",new{scopeId,projectId=project,action=new{operation="requestPair"}}))["pairCode"].S();
            await Run(host,p,"scores=0,22,0,47",3);
            var route=new{scopeId,projectId=project,pairCode};
            async Task RestoreChoice(string id){
                await p.Fill(Shelf("pick"),id);await p.Fill(Shelf("code"),pairCode);
                await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
            }
            foreach(var id in incompatible){
                await RestoreChoice(id);
                await p.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
                That((await client.Tool("workspace_changes",route))["tools"]!.AsArray().Count==0&&
                    (await p.Eval(model+".jobs.length===1&&!document.querySelector('[data-chat-field]')"))!.GetValue<bool>(),"Partial restore of obsolete declaration");
            }
            await RestoreChoice(savedId);
            await p.Wait("document.querySelector('[data-chat-field=eligible]')?.type==='checkbox'");
            That((await client.Tool("workspace_changes",route))["tools"]!.AsArray().Single()!["toolId"].S()==savedId,"Valid reconnect failed after refused bundles");
            // A saved declaration cannot migrate automatically across body revisions.
            // Use the normal authoring, project approval, build and registration path.
            var firstRegistration=(await client.Tool("workspace_changes",route))["tools"]!.AsArray().Single()!["actionId"].S();
            await p.Click("document.querySelector('[data-chat-command=revoke]')");
            await p.Wait("!"+model+".chatTool?.chat");
            await p.Click(UI("mcp-toggle"));
            await p.Eval(Inside(Page.OpenAction(other)));await p.Wait(Inside("windows.has("+J(other)+")"));
            await p.Fill(Inside(draft+".input"),"personal pending");
            var slot=(await client.Tool("workspace_inspect",new{scopeId,projectId=project,id=provider}))["fields"]!.AsArray().Single(n=>n!["field"].S()==field)!;
            var rule=slot["returnExpression"]!;
            var version=(await client.Tool("workspace_read",new{scopeId,projectId=project,id=provider,field}))["version"].I();
            var value=new{kind=rule["kind"].S(),function,contractHash=rule["contractHash"].S(),implementationHash=rule["implementationHash"].S(),
                expression="eligible && units >= 3 ? units * 6 + 7 : 0"};
            var task=(await client.Tool("workspace_stage",new{scopeId,projectId=project,changes=new[]{new{id=provider,field,version,value}}}))["task"].S();
            Task<JsonNode> Send(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId=project,action},fail);
            var register=new{operation="register",task,revision=4,target="portable",owner,function,provider};
            await Send(register,true);
            await p.Wait("!"+model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(t=>t.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.mcp");
            await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===4");
            await Send(register,true);
            await Run(host,p,"scores=0,25,0,55",4);
            var candidate=(await Send(register))["actionId"].S();
            await Send(new{operation="invoke",actionId=firstRegistration,inputs=new{units=3,eligible=true}},true);
            await p.Click(UI("helper-toggle"));await p.Click(Shelf("open"));await p.Wait(Shelf("pick")+"?.options.length===6");
            await RestoreChoice(savedId);await p.Wait(UI("tool-library")+".textContent.includes('연결 거부')");
            await p.Fill(Shelf("code"),"");
            Console.WriteLine("UPDATE prior restored action and original shelf proof refused after approved new body");
            string post="d=>request('/home/mcp/chat',{id:'shared',actor:'chief',instance:"+model+".chatTool.instance,...d})";
            var library=await p.Eval("("+post+")({operation:'library'})");
            string snapshot=library!["items"]!.ToJsonString();
            var plan=new{operation="review-update",shelfVersion=library["version"].I(),digest=library["digest"].S(),actionId=candidate,toolId=savedId};
            string SendHome(object d)=>"("+post+")("+J(d)+")";
            async Task Refuse(object d)=>That((await p.Eval(SendHome(d)+".then(()=>200,e=>e.status)")).I()==409,"Unexpected implementation change");
            foreach(var id in incompatible)await Refuse(plan with{toolId=id});
            var digest=(await p.Eval(SendHome(plan)))!["digest"].S();
            var commit=plan with{operation="apply-update",digest=digest};
            await Refuse(commit with{digest=new string('0',64)});
            await Refuse(commit with{shelfVersion=0});
            await Refuse(commit with{actionId=firstRegistration});
            await Send(commit,true);
            await p.PointerClick(Shelf("review-update"));await p.Wait(Shelf("update"));await p.Click(Shelf("cancel"));
            That((await p.Eval("("+post+")({operation:'library'})"))!["items"]!.ToJsonString()==snapshot,"Cancel updated shelf");
            await p.PointerClick(Shelf("review-update"));await p.Wait(Shelf("update"));await p.Capture(Path.Combine(tools.Evidence,"review-update.png"));await p.PointerClick(Shelf("update"));
            await p.Wait(UI("tool-library")+".textContent.includes('구현 갱신 완료')");
            await Refuse(commit);
            var refreshed=await p.Eval("("+post+")({operation:'library'})");
            That(refreshed!["version"].I()==plan.shelfVersion+1&&refreshed["items"]!.ToJsonString()==snapshot&&
                (await client.Tool("workspace_changes",route))["tools"]!.AsArray().Count==0&&
                (await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='personal pending'")))!.GetValue<bool>()&&
                Frames(store).Count==4&&host.ActionTiming().Length==0,"Update modified a panel, grant, job, draft or project field");
            Console.WriteLine("UPDATE same shelf ID, unchanged templates and sibling entries, no implicit grants, stale/foreign/missing field refused");
            await RestoreChoice(savedId);
            string units="document.querySelector('[data-chat-field=units]')",flag="document.querySelector('[data-chat-field=eligible]')";
            await p.Wait(flag+"?.type==='checkbox'");
            var renewed=(await client.Tool("workspace_changes",route))["tools"]!.AsArray().Single()!["actionId"].S();
            var info=await client.Tool("workspace_changes",new{scopeId,projectId=project,actionId=renewed});
            That(info["chat"]!["snapshot"]==null&&info["chat"]!["panel"]!["title"].S()=="변경한 도구"&&renewed!=firstRegistration,"Reused private state");
            async Task Result(int expected){
                await p.Wait(model+".jobs.some(j=>j.kind==='context'&&j.state==='awaiting-approval')",90);
                var job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(job);
                That(review["revision"].I()==4&&review["context"]!["function"].S()==function&&review["context"]!["args"]![1]!.GetValue<bool>()&&review["context"]!["args"]![0].I()==(expected-7)/6,"Wrong revision or arguments");
                await host.Command("approve "+job+" "+review["approval"].S());
                await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",150);
                await p.Wait("finalJobLogs.has("+J(job)+")");
                That((await p.Eval("jobLogs.get("+J(job)+")")).S().Contains("Result: "+expected),"Wrong updated result");
                Console.WriteLine("UPDATED "+expected+" "+J(host.ActionTiming().Last()));
            }
            await p.Fill(units,"9");await p.PointerClick(flag);That((await p.Eval(flag+".checked"))!.GetValue<bool>(),"Checkbox did not change");await p.Click("document.querySelector('[data-chat-command=invoke]')");await Result(61);
            var view=info["views"]!.AsArray().Single()!["viewId"].S();
            var one=Id("Anchorone");
            await p.Click(UI("mcp-toggle"));
            string pick="document.querySelector('[data-helper-view=\""+view+"\"]')";
            await p.Wait(pick+"?.options.length>=1");await p.Fill(pick,one);
            await p.Click("document.querySelector('[data-open-helper=\""+view+"\"]')");
            string Part(string part)=>Inside("document.querySelector('[data-helper-object=\""+one+"\"]')?.closest('.window')?.querySelector('[data-helper-"+part+"]')");
            await p.Click(Part("input"));await p.Click(Part("run"));await Result(25);
            var times=host.ActionTiming();
            That(times.Length==2&&times[0]["Compiled"].I()==1&&times[1]["Compiled"].I()==0&&times[1]["Reused"].I()==1&&
                 times[0]["Code"].S()==times[1]["Code"].S()&&times[0]["Code"].S()!=previousCode,"Expected one new implementation");
            That((await client.Tool("workspace_read",new{scopeId,projectId=project,id=one,field="Count"}))["value"].I()==3,"View overwrote instance");
            await p.Click(UI("mcp-toggle"));await p.Click(UI("mcp-revoke"));await p.Wait("!"+model+".mcpState.active");
            await Send(new{operation="invoke",actionId=renewed,inputs=new{units=3,eligible=true}},true);
            await host.GracefulQuit();
            pass("Reviewed implementation upgrade preserves the saved chat, object and drafts. Separate invocation approval, chat 61 and object 25, new code once.");
        }
        if(shelf){
            await using var host=await StartHome(config,environment:env);
            await using var p=await Owner(host);
            await using var client=Client();
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-share-status"));await p.Click(UI("mcp-actions"));
            await p.Click(UI("mcp-grant"));await p.Wait(model+".mcpState.allowActions");
            var scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            var pairCode=(await client.Tool("workspace_stage",new{scopeId,projectId=project,action=new{operation="requestPair"}}))["pairCode"].S();
            var route=new{scopeId,projectId=project,pairCode};
            await Run(host,p,"scores=0,25,0,55",4);
            await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));await p.Wait(model+".helperState?.state==='ready'",120);
            await p.Click(Shelf("open"));await p.Wait(Shelf("pick")+"?.options.length===6");
            await p.Fill(Shelf("pick"),savedId);await p.Fill(Shelf("code"),pairCode);
            await p.Click(Shelf("restore"));await p.Click(Shelf("confirm"));
            await p.Wait("document.querySelector('[data-chat-field=eligible]')?.type==='checkbox'");
            That((await client.Tool("workspace_changes",route))["tools"]!.AsArray().Single()!["toolId"].S()==savedId,"Lost saved upgrade after restart");
            await p.Click(Shelf("open"));await p.Fill(Shelf("pick"),savedId);await p.Click(Shelf("delete"));await p.Click(Shelf("confirm"));
            await p.Wait("!document.querySelector('[data-chat-field]')");
            That((await client.Tool("workspace_changes",route))["tools"]!.AsArray().Count==0,"Deleted binding still live");
            pass("Home rejects obsolete signature, missing provider pack, changed pack version and removed output field atomically, then accepts correct tool and disconnects on deletion");
            await host.GracefulQuit();
            pass("personal tools v1 durable declarations only, exact replacement and deletion survive second restart, no implicit grants");
        }
        Same(source,original);That(Frames(store).Count==(shelf?4:views?3:actions&&!external?2:1),"Unexpected write");
        if(actions)pass("authorized typed helper Action binding, exact host invocation, independent compiled return, scoped visibility and draft isolation");
        pass("live stdio MCP signature discovery, review-only typed function authoring, invalid inputs, stale scope and draft conflicts, exact status, confirmed journal restart and approved Run");
    }
}
