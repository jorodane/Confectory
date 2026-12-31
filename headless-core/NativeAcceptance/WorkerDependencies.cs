using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WorkerDependencies()
    {
        string source=Path.Combine(tools.Root,"worker-watch"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        await tools.Emit(source);
        string child=Id("Childcategory"),parent=Id("Parentone"),other=Id("Parenttwo"),anchor=Id("Anchorone"),bonus=Id("Bonus");
        Append(source,"project.cproj","""
            element Parentone category "parent-one.celem";
            element Parenttwo category "parent-two.celem";
            element Childcategory category "child-category.celem";
            always Integrated.App::Childcategory;
            """);
        Write(source,"parent-one.celem",$"category {parent} {{ description \"One\"; }}");
        Write(source,"parent-two.celem",$"category {other} {{ description \"Two\"; }}");
        Write(source,"child-category.celem",$"category {child} extends {parent} {{ description \"Child\"; }}");
        var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id="shared",label="Worker",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var environment=McpEnvironment();
        const string editor="editors.get('shared')",state=editor+".helperState",channel=editor+".channel";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string E(string selector)=>"document.querySelector("+J(selector)+")";
        string UI(string id)=>E("#"+id);
        string Flag(string key,string type)=>E("[data-task-id='"+key+"'] [data-task-notice='"+type+"']")+"!==null";
        foreach(bool restart in new[]{false,true})
        {
            await using var host=await StartHome(config,environment:environment);
            await host.ParticipantReply("owner shared "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
            await p.Click(E("#project-list [data-open-project=shared]"));await p.Wait(editor+"?.ready===true");
            await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));await p.Eval(UI("helper-diagnostics")+".open=true");
            await p.Wait(state+"?.state==='ready'&&"+state+".pending===null&&"+editor+".helperSelected==='chief'",240);
            async Task Command(string action,string task,string team="chief",string actor="chief")
            {
                await p.Wait(state+".pending===null");int sequence=(await p.Eval(state+".sequence")).I()+1;
                foreach(var (name,value) in new[]{("action",action),("team",team),("actor",actor),("epoch","1"),("task",task),
                    ("text",team=="chief"?"Review assigned field":"DO-NOT-SHARE"),("extra","layout"),("target",task=="parallel"?Id("Anchortwo"):anchor),("field","Count")})
                    await p.Fill(UI("helper-"+name),value);
                await p.Click(UI("helper-send"));
                if(action=="close"){await p.Wait(state+".state==='closed'");return;}
                await p.Wait(state+".sequence==="+sequence+"&&"+state+".pending===null&&"+state+".runtime.accepted");
            }
            async Task Finish(string task,string actor="chief")
            {
                await Command("release",task,actor,actor);
                // Release opens the provider gate; only Pump via refresh collects the actual proposal.
                string status=state+".runtime.tasks.find(t=>t.task==="+J(task)+").status";
                for(int i=0;i<20;i++)
                {
                    if((await p.Eval(status)).S()=="awaiting-verification")return;
                    await Command("refresh",task,actor,actor);
                }
                throw new TimeoutException("Worker result not collected");
            }
            async Task Select(string id)
            {
                await p.Fill(Inside(E("#catalog-search")),id);
                await p.Click(Inside(E("[data-select-id='"+id+"']")));
            }
            async Task Watch()
            {
                await p.Click(UI("helper-entry-use"));await p.Click(UI("helper-entry-watch"));
                await p.Wait(UI("helper-entry-watch")+".checked");
            }
            async Task Save(string id,string field,string value)
            {
                await p.Eval(Inside(Page.OpenAction(id)));
                await p.Fill(Inside(Page.State(id,field)+"?.input"),value);
                await p.Click(Inside("[..."+Page.Field(id,field)+".querySelectorAll('button')].find(b=>b.textContent==='저장')"));
                await p.Wait(Inside("!"+Page.State(id,field)+".dirty&&"+Page.State(id,field)+".input.value==="+J(value)));
            }
            if(!restart)
            {
                await Select(child);await Select(bonus);await Watch();await Command("assign-proposal","first");
                await p.Wait(state+".taskSignals.first?.length===0");
                await Command("recruit","","layout");
                await Select(child);await Watch();await Command("assign-proposal","second","layout");
                await p.Wait(Flag("first","overlap")+"&&"+Flag("second","overlap"));
                await Watch();await Command("assign-proposal","parallel","layout");
                await Select(child);await Watch();await Command("assign","audit");
                await p.Eval(Inside(Page.OpenAction(Id("Anchortwo"))));await p.Fill(Inside(Page.State(Id("Anchortwo"),"Count")+"?.input"),"90731");
                await Save(child,"$description","Description-private-marker");
                await p.Wait(Flag("first","metadata-changed")+"&&"+state+".taskSignals.second.length===1");
                await Command("start","parallel","layout","layout");await Command("start","first");
                await p.Wait(state+".runtime.tasks.filter(t=>t.status==='running').length===2");
                await Finish("parallel","layout");await Finish("first");
                var tasks=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")))["tasks"]!;
                var independent=Parse(tasks["parallel"]!["executionRequest"].S());
                That(independent["ownerHelper"].S()=="layout"&&independent["input"]!["notices"]!.AsArray().Count==0&&
                    independent["specification"]!["workerTarget"]!["id"].S()==Id("Anchortwo")&&
                    !new[]{child,"90731","Review assigned field","Description-private-marker"}.Any(independent.ToJsonString().Contains),
                    "Unrelated Worker received private/foreign information");
                var request=Parse(tasks["first"]!["executionRequest"].S());
                That(request["input"]!["notices"]!.AsArray().Count==2&&request["specification"]!["publicDependencies"]!["entries"]!.AsArray().Count==2&&
                    !new[]{"90731","DO-NOT-SHARE","Description-private-marker","csbody","implementation"}.Any(request.ToJsonString().Contains),"Private details crossed Worker interface");
                That((await p.Eval(Inside(Page.State(Id("Anchortwo"),"Count")+".dirty")))!.GetValue<bool>(),"Peer draft lost");
                pass("Two simultaneous Workers, independent second Helper, exact overlap and confirmed metadata only on selected contract at real Worker dispatch");
            }
            else await p.Wait(Flag("audit","contract-changed"));
            await p.Eval(UI("helper-diagnostics")+".open=false");
            await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment));
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(UI("channel")+".querySelector('summary')");
            await p.Click(UI("channel-open"));await p.Wait(channel+"?.version>0");
            string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            const string projectId="shared",bridge="workspace_helper";
            string code=(await client.Tool(bridge,new{scopeId,projectId,operation="pair"}))["code"].S();
            await p.Fill(UI("channel-code"),code);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
            await p.Fill(UI("helper-chat-input"),"내 작업의 계약 변경만 확인해 줘.");await p.Click(UI("helper-chat-send"));await p.Wait(channel+".turn!=null");
            string turn=(await client.Tool(bridge,new{scopeId,projectId,operation="receive"}))["turn"].S();
            Task<JsonNode> Changes(string workerTask,bool error=false)=>client.Tool("workspace_changes",new{scopeId,projectId,turn,workerTask},error);
            var index=await client.Tool("workspace_changes",new{scopeId,projectId,turn,workerIndex=true});
            That(index.AsObject().Count==1&&index["assigned"]!.AsArray().Select(t=>t.S()).Order().SequenceEqual(new[]{"audit","first"}),"Foreign task or missing own task");
            await client.Tool("workspace_changes",new{scopeId,projectId,turn,workerIndex=true,workerTask="first"},true);
            await Changes("parallel",true);await Changes("second",true);await Changes("unknown",true);
            await client.Tool("workspace_changes",new{scopeId,projectId="other",turn,workerTask="audit"},true);
            if(!restart)
            {
                That((await Changes("audit"))["notices"]![0]!["kind"].S()=="metadata-changed","No metadata signal");
                async Task<bool> Current()
                {
                    var review=await p.Eval("request('/home/supervision/review',{id:'shared',task:'first',approve:false})");
                    return review!["current"]!.GetValue<bool>();
                }
                That(await Current(),"Non-breaking change blocked same-field review");
                await Save(child,"$extends",other);
                That(!await Current(),"Broken interface allowed approval before target changed");
                That((await Changes("first"))["notices"]!.AsArray().Count==2,"Expected exact conflict and changed contract");
                await Save(anchor,"Count","42");
                await p.Wait(state+".taskSignals.second.some(x=>x.kind==='target-changed')");
                That((await p.Eval(state+".taskSignals.parallel.length===0&&"+Inside(Page.State(Id("Anchortwo"),"Count")+".dirty")))!.GetValue<bool>(),
                    "Foreign notices or peer draft lost");
            }
            var reply=await Changes("audit");
            var notice=reply["notices"]!.AsArray().Single()!;
            That(reply.AsObject().Count==1&&notice.AsObject().Count==3&&notice["id"].S()==child&&notice["field"].S()=="$extends"&&notice["kind"].S()=="contract-changed","Contract signal leaked or was stale");
            await p.Eval(UI("helper-diagnostics")+".open=true");
            var status=await p.Eval("(async()=> (await fetch('/home/supervision/command',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared',expectedSequence:"+state+".sequence,action:'start',actor:'chief',epoch:1,task:'audit'})})).status)()");
            That(status.I()==409&&Frames(store).Count==3,"Stale assignment dispatched or unexpected write");
            if(restart)
            {
                await p.Eval(Inside(Page.OpenAction(anchor)));
                await Select(bonus);await Watch();
                await Command("assign-proposal","solo");await Command("start","solo");await Finish("solo");
                string solo=state+".runtime.tasks.find(t=>t.task==='solo')";
                await OpenDiagnosticWorkerReview(p,"solo",editor+".workerReview.current");
                That(Frames(store).Count==3,"Review caused a write");
                await p.Click(UI("worker-approve"));await p.Wait(Inside(Page.State(anchor,"Count")+".saved.value===43"));
                await Command("verify-proposal","solo");await p.Wait(solo+".status==='completed'");
                That(Frames(store).Count==4&&Frames(store).Last().Commit["WorkerOrigin"]!["Task"].S()=="solo","Missing explicit solo approval");
                await Changes("solo",true);
                pass("Only the assigned single Worker, human review and one verified commit, closed assignment no longer delivered");
            }
            await Command("close","");
            pass("Private MCP read-only channel and owner UI, contract and target changes, no foreign team or project, dispatch refused; restart="+restart);
        }
    }
}
