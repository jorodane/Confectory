using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    // Seed the native test provider via the real sequence-checked dispatcher.
    // The product has no arbitrary command form or simulated source-edit buttons.
    static async Task SupervisionFixture(Page p,object payload)
    {
        await p.Wait("!editors.get(selected).helperSending&&editors.get(selected).helperState.pending===null");
        await p.Eval("(async command=>{const editor=editors.get(selected);return (command.action.startsWith('assign')?sendAssignment:sendHelperCommand)(editor,command)})("+J(payload)+")");
    }

    public async Task LocalSupervision()
    {
        await tools.Probe("--prepare-workspace3d");
        string source=Path.Combine(tools.Root,"native-supervision-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string instances=source+"-instances";
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP adapter build failed "+build.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id="shared",label="Supervision",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string State="editors.get('shared').helperState",Runtime=State+".runtime",obj=Id("Anchorone");
        string Task(string id)=>Runtime+".tasks.find(t=>t.task==="+J(id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait("editors.get('shared')?.ready===true");return p;
        }
        async Task Ready(Page p)
        {
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");
            await p.Wait(State+"&&['ready','failed'].includes("+State+".state)",120);
            await p.Click("document.querySelector('#helper-operations>summary')");
            That((await p.Eval(State+".state==='ready'"))!.GetValue<bool>(), "Native supervision failed to reach ready state");
        }
        async Task Command(Page p,string action,string actor="chief",string team="",string task="",int epoch=0,string other="",string text="",string extra="",bool accept=true)
        {
            await p.Wait(State+".state==='ready'&&"+State+".pending===null");
            int sequence=(await p.Eval(State+".sequence")).I()+1;
            await SupervisionFixture(p,new{action,task,actor,team,epoch,other,text,extra,target=action=="assign-proposal"?obj:"",field=action=="assign-proposal"?"Count":""});
            if(action=="close")
            {await p.Wait(State+".state==='closed'",120);return;}
            await p.Wait(State+".sequence==="+sequence+"&&"+State+".pending===null",45);
            That((await p.Eval(Runtime+".accepted==="+J(accept)))!.GetValue<bool>(),"Unexpected native supervision operation outcome: "+action+" / "+(await p.Eval(Runtime+".reason")).S());
        }
        async Task Complete(Page p,string actor,string team,string task,int epoch)
        {
            await Command(p,"release",actor,team,task,epoch);
            for(int i=0;i<20;i++)
            {
                if((await p.Eval(Task(task)+".status==='awaiting-verification'"))!.GetValue<bool>())return;
                await Command(p,"refresh");
            }
            throw new TimeoutException("Native deterministic worker did not complete");
        }
        await using(var host=await StartHome(config,environment:env))
        {
            await using var p=await Owner(host);
            await host.ParticipantReply("invite shared Blocked viewer",false);
            await host.ParticipantReply("room shared open",true);
            var invitation=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/shared/");
            await guest.Fill("document.querySelector('#token')",invitation["invitation"].S());await guest.Click("document.querySelector('#join')");
            await guest.Wait("connected");
            That(await Api(guest,"/home/participants?id=shared")==401&&await Api(guest,"/home/supervision/status?id=shared")==401&&await Api(guest,"/home/supervision/open",new{id="shared"})==401,"Guest received owner-only authority information");
            await p.Click("document.querySelector('#participants-toggle')");
            await p.Wait("document.querySelector('#participant-list').textContent.includes('Reader · 읽기 전용')&&editors.get('shared').participants?.members.some(m=>m.id.startsWith('Reader-')&&m.mode==='viewer')&&document.querySelector('#participant-audit').textContent.includes('읽기 전용')");
            That((await p.Eval("!JSON.stringify(editors.get('shared').participants).includes('credentialHash')"))!.GetValue<bool>(),"Participant audit exposed credential digest");
            await p.Click("document.querySelector('#participant-list [data-participant-id^=Reader-]')");
            await p.Fill("document.querySelector('#participant-action')","revoke");
            await p.Click("document.querySelector('#participant-preview')");await p.Click("document.querySelector('#participant-confirm')");
            await p.Wait("editors.get('shared').participants?.members.some(m=>m.id.startsWith('Reader-')&&m.revoked)");
            await p.Click("document.querySelector('#participants-toggle')");
            await Ready(p);
            That((await p.Eval(Runtime+".helpers.some(h=>h.helper==='chief')&&"+Runtime+".tasks.length===0"))!.GetValue<bool>(),"Main Helper not initialized");
            await Command(p,"recruit",team:"foreman",text:"calm",extra:"rendering");
            await Command(p,"assign",team:"chief",task:"chief-task",text:"Main Helper diagnostic");
            await Command(p,"assign",actor:"foreman",team:"foreman",task:"work",epoch:1,text:"Verify camera marker");
            await Command(p,"augment",actor:"chief");
            That((await p.Eval(Runtime+".augmentAllowed"))!.GetValue<bool>(),"Chief Augment authorization denied");
            await Command(p,"augment",actor:"foreman",accept:false);
            That((await p.Eval("!"+Runtime+".augmentAllowed"))!.GetValue<bool>(),"Ordinary Helper gained Augment authority");
            await Command(p,"remember-project",actor:"foreman",other:"note",text:"Only this Helper's project note");
            await Command(p,"remember-project",actor:"foreman",other:"note",text:"Only this Helper's project note");
            await Command(p,"remember-project",actor:"foreman",other:"note",text:"conflicting note",accept:false);
            await Command(p,"start",actor:"foreman",team:"foreman",task:"work",epoch:1);
            string worker=(await p.Eval(Task("work")+".worker")).S(),run=(await p.Eval(Task("work")+".run")).S();
            // The pack renderer uses the actual native WorkerTasks GUID-N
            // and its currently observed status, not a generated demo actor.
            await p.Wait(Inside("officeSource().helpers.some(h=>h.id==='foreman'&&h.workers.some(w=>w.id==="+J(worker)+"))"));
            await p.Eval(Inside("document.querySelector('#office-open').click()"));
            await p.Wait(Inside("document.querySelector('#office-host').dataset.officeStatus==='ready'&&[...document.querySelectorAll('.office-worker-label')].some(label=>label.dataset.officeId.includes("+J(worker)+"))"),45);
            That((await p.Eval(Inside("!JSON.stringify(officeSource().helpers).includes('personality')&&!JSON.stringify(officeSource().helpers).includes('Only this Helper')")))!.GetValue<bool>(),"Office projection exposed private Helper fields");
            await p.Eval(Inside("document.querySelector('#office-panels').click()"));
            await p.Wait(Inside("document.querySelector('#office-host').hidden"));
            await Command(p,"detach",actor:"foreman",team:"foreman",epoch:1,text:"unreachable");
            await Command(p,"recover",team:"foreman",other:"temporary",accept:false);
            await Command(p,"detach",actor:"foreman",team:"foreman",epoch:1,text:"failed");
            await Command(p,"recover",team:"foreman",other:"temporary");
            That((await p.Eval(Runtime+".leases.foreman.controller==='temporary'&&"+Runtime+".leases.foreman.epoch===2&&"+
                Runtime+".helpers.some(h=>h.helper==='temporary'&&h.speciality==='rendering')&&"+Task("work")+".worker==="+J(worker)+"&&"+Task("work")+".run==="+J(run)))!.GetValue<bool>(),"Replacement did not preserve worker, run, profile and epoch");
            const string Dot="document.querySelectorAll('#helper-roster [data-worker-task=work]')";
            await p.Wait(Dot+".length===1&&"+Dot+"[0].closest('[data-helper-id]').dataset.helperId==='temporary'");
            await p.Hover("document.querySelector('[data-helper-id=temporary]')");
            await p.Hover("document.querySelector('#helper-profile-hover button[data-worker-task=work]')");
            await p.Wait("document.querySelector('.worker-hover-detail small').title.includes("+J(worker)+")&&document.querySelector('.worker-hover-detail').textContent.includes('담당 foreman / 현재 temporary')");
            await p.Escape();
            await Command(p,"release",actor:"foreman",team:"foreman",task:"work",epoch:1,accept:false);
            await Complete(p,"temporary","foreman","work",2);
            await Command(p,"reject",actor:"temporary",team:"foreman",task:"work",epoch:2);
            That((await p.Eval(Task("work")+".status==='awaiting-verification'&&"+Task("work")+".verification.includes('Rejected')&&"+Task("work")+".progress==='validated-result'"))!.GetValue<bool>(),"Review rejection did not retain result");
            await Command(p,"verify",actor:"temporary",team:"foreman",task:"work",epoch:2);
            That((await p.Eval(Task("work")+".status==='completed'"))!.GetValue<bool>(),"Native completion policy not applied");
            await p.Wait(Dot+".length===0&&document.querySelector('#helper-tasks [data-task-id=work]').textContent.includes('completed')");
            await Command(p,"handoff",actor:"temporary",team:"foreman",epoch:2,other:"foreman");
            That((await p.Eval(Runtime+".leases.foreman.controller==='foreman'&&"+Runtime+".leases.foreman.epoch===3"))!.GetValue<bool>(),"Explicit original handoff differs");
            await Command(p,"assign",actor:"foreman",team:"foreman",task:"second",epoch:3,text:"Ordinary Helper own worker");
            await Command(p,"start",actor:"chief",team:"chief",task:"chief-task",epoch:1);
            await Complete(p,"chief","chief","chief-task",1);
            await Command(p,"verify",actor:"chief",team:"chief",task:"chief-task",epoch:1);
            var taskStore=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")));
            var workerRequest=Parse(taskStore["tasks"]!["work"]!["executionRequest"].S());
            var chiefRequest=Parse(taskStore["tasks"]!["chief-task"]!["executionRequest"].S());
            That(workerRequest["input"]?["context"]?["memory"]!.AsArray().Any(m=>m?["memoryID"].S()=="memo-note")==true&&
                chiefRequest["input"]?["context"]?["memory"]!.AsArray().Count==0,"Worker dispatch did not use owning Helper scoped context");
            await Command(p,"context",actor:"chief");
            That((await p.Eval(Runtime+".conversationContext.helper==='chief'&&"+Runtime+".conversationContext.memory.length===0"))!.GetValue<bool>(),"Other Helper memory leaked");
            await Command(p,"talk",actor:"foreman",text:"Local question");
            That((await p.Eval(Runtime+".conversationHelper==='foreman'&&"+Runtime+".conversation.includes('Local question')&&"+Runtime+".tasks.length===3&&"+Runtime+".counts.open===3&&"+Runtime+".conversation.includes('project entries: 1')&&"+Runtime+".conversationContext.memory.length===2"))!.GetValue<bool>(),"Helper Talk or native execution lineage differs");
            string UI(string id)=>"document.getElementById("+J(id)+")";
            const string model="editors.get('shared')",channel=model+".channel",bridge="workspace_helper",projectId="shared";
            string Ledger()=>Path.Combine(store,"supervision","tasks","tasks.json");
            string Lease=Runtime+".leases.chief";
            NativeMcpClient Adapter()=>new(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
            await using var originalClient=Adapter();
            await using var successor=Adapter();
            async Task Connect(NativeMcpClient c){
                var discovery=await c.Tool("confectory_instances",new{});
                await c.Tool("confectory_connect",new{instanceId=discovery["instances"]![0]!["instanceId"].S()});
            }
            foreach(var c in new[]{originalClient,successor}){await c.Initialize();await Connect(c);}
            async Task<string> Pair(NativeMcpClient c,string actor,bool write){
                if(!(await p.Eval(model+".helperOpen&&"+model+".helperSelected==="+J(actor)))!.GetValue<bool>())
                    await p.Click("document.querySelector('[data-helper-id="+actor+"]')");
                await p.Wait(model+".helperSelected==="+J(actor)+"&&"+State+".pending===null&&!"+model+".helperSending");
                await p.Eval(UI("channel")+".open=true");
                await p.Wait("!"+UI("channel-open")+".disabled");
                if((await p.Eval(UI("channel-write")+".checked"))!.GetValue<bool>()!=write)await p.Click(UI("channel-write"));
                await p.Click(UI("channel-open"));await p.Wait(channel+"?.version>0");
                string scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
                string proof=(await c.Tool(bridge,new{scopeId,projectId,operation="pair"}))["code"].S();
                await p.Fill(UI("channel-code"),proof);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
                That((await p.Eval("!"+channel+".turn&&!"+channel+".reply&&"+channel+".tasks.length===0"))!.GetValue<bool>(),"Inherited turn or receipts");
                return scopeId;
            }
            async Task Leave(){
                await p.Click(UI("channel-close"));await p.Wait(channel+"===null&&!"+model+".channelBusy");
            }
            await Command(p,"remember-project",other:"hidden",text:"private-chief-context");
            await Command(p,"assign-proposal",team:"chief",task:"review",text:"Check Count");
            await Command(p,"start",team:"chief",task:"review",epoch:1);
            await Complete(p,"chief","chief","review",1);
            await Command(p,"assign",team:"chief",task:"left",text:"Prepare remaining check");
            await Command(p,"assign",team:"chief",task:"live",text:"Check independent milestone");
            var old=await Pair(originalClient,"chief",true);
            await p.Fill(UI("helper-chat-input"),"chief-only-message");await p.Click(UI("helper-chat-send"));await p.Wait(channel+".turn!=null");
            await originalClient.Tool(bridge,new{scopeId=old,projectId,operation="receive"});
            await p.Fill(UI("helper-chat-input"),"chief-only-draft");
            await Command(p,"start",team:"chief",task:"live",epoch:1);
            string liveRun=(await p.Eval(Task("live")+".run")).S();
            string liveWorker=(await p.Eval(Task("live")+".worker")).S();
            await host.ParticipantReply("room shared close",true);
            await host.ParticipantReply("invite shared Blocked viewer",false);
            That(!(await host.ParticipantReply("participants shared",true))["roomOpen"]!.GetValue<bool>(),"Room still admitting while local Worker runs");
            await originalClient.Tool("confectory_disconnect",new{});await p.Wait(channel+"?.detached");
            await Leave();
            await p.Wait("!"+UI("chief-end")+".disabled");
            await p.Click(UI("chief-end"));await p.Wait("!"+Lease+".connected&&"+State+".pending===null");
            await Command(p,"release",team:"chief",task:"live",epoch:1,accept:false);
            await Command(p,"recover",team:"chief",other:"missing",accept:false);
            await Command(p,"assign",team:"chief",task:"stale",text:"Must not assign",accept:false);
            var denied=await Pair(successor,"foreman",false);
            await successor.Tool(bridge,new{scopeId=denied,projectId,operation="claim"},true);
            await successor.Tool(bridge,new{scopeId=denied,projectId,operation="worklog"},true);
            await Leave();
            string scopeId=await Pair(successor,"foreman",true);
            await Connect(originalClient);
            await originalClient.Tool(bridge,new{scopeId=old,projectId,operation="worklog"},true);
            await originalClient.Tool(bridge,new{scopeId,projectId,operation="claim"},true);
            await successor.Tool(bridge,new{scopeId,projectId,operation="claim",helper="chief"},true);
            await successor.Tool(bridge,new{scopeId,projectId,operation="claim"});
            await successor.Tool(bridge,new{scopeId,projectId,operation="worklog"},true);
            await p.Wait("!"+UI("accept-chief")+".hidden");
            string acceptPayload="{id:'shared',actor:'foreman',operation:'accept-chief',version:"+channel+".version,binding:"+channel+".binding,since:"+channel+".serial,decision:"+channel+".claim.id}";
            That((await p.Eval("request('/home/mcp/helper',{..."+acceptPayload+",actor:'temporary'}).then(()=>false,e=>e.status===409)"))!.GetValue<bool>(),"Wrong claimant accepted");
            var race=await p.Eval("Promise.all([0,1].map(()=>request('/home/mcp/helper',"+acceptPayload+").then(()=>200,e=>e.status))).then(xs=>xs.sort().join(','))");
            That(race.S()=="200,409","Concurrent acceptance "+race);
            await p.Wait(Lease+".controller==='foreman'&&"+Lease+".epoch===2&&"+State+".pending===null");
            var log=await successor.Tool(bridge,new{scopeId,projectId,operation="worklog"});
            That(log["work"]!.AsArray().Count==4&&log["controller"]!.GetValue<bool>()&&!log.ToJsonString().Contains("chief-only")&&
                !log.ToJsonString().Contains("context")&&!log.ToJsonString().Contains("Only this Helper")&&!log.ToJsonString().Contains("request")&&
                (await p.Eval(Task("live")+".run==="+J(liveRun)+"&&"+Task("live")+".worker==="+J(liveWorker)+"&&"+Task("left")+".status==='ready'"))!.GetValue<bool>(),"Worker changed or private data copied");
            await successor.Tool(bridge,new{scopeId,projectId,operation="request-work",task="chief-task"},true);
            await successor.Tool(bridge,new{scopeId,projectId,operation="request-work",task="work"},true);
            await Command(p,"start","foreman","chief","chief-task",2,accept:false);
            await Command(p,"augment","foreman",accept:false);
            await Command(p,"start","chief","chief","left",1,accept:false);
            await Complete(p,"foreman","chief","live",2);
            await Command(p,"verify","foreman","chief","live",2);
            await successor.Tool(bridge,new{scopeId,projectId,operation="request-work",task="left"});
            await p.Wait(UI("helper-tasks")+".textContent.includes('도우미 요청')&&"+Task("left")+".status==='ready'");
            if(!(await p.Eval(UI("helper-operations")+".open"))!.GetValue<bool>())await p.Click(UI("helper-operations")+".querySelector('summary')");
            await p.Click("document.querySelector('[data-chief-task=left][data-step=start]')");
            await p.Wait(Task("left")+".status==='running'&&"+State+".pending===null");
            await Complete(p,"foreman","chief","left",2);
            var durable=Parse(File.ReadAllText(Ledger()));
            That(Parse(durable["tasks"]!["left"]!["executionRequest"].S())["input"]!["context"]==null&&
                durable["journal"]!.AsArray().Count(e=>e!["kind"].S()=="worker-started"&&e["task"].S()=="chief-task")==1,"Inherited memory or replay");
            await Leave();await successor.Tool(bridge,new{scopeId,projectId,operation="worklog"},true);
            string back=await Pair(originalClient,"chief",false);
            var history=await originalClient.Tool(bridge,new{scopeId=back,projectId,operation="worklog"});
            That(!history["controller"]!.GetValue<bool>()&&history["work"]!.AsArray().Count(w=>w!["verified"]!.GetValue<bool>())==2&&
                history["work"]!.AsArray().Single(w=>w!["task"].S()=="live")!["verifiedBy"].S()=="foreman"&&
                history["work"]!.AsArray().Single(w=>w!["task"].S()=="left")!["startedBy"].S()=="foreman"&&
                history["work"]!.AsArray().All(w=>w!["adoption"]==null)&&
                history["work"]!.AsArray().Single(w=>w!["task"].S()=="left")!["needsReview"]!.GetValue<bool>()&&
                (await p.Eval(UI("helper-chat-input")+".value==='chief-only-draft'"))!.GetValue<bool>(),"Missing history or draft");
            await Leave();
            if(!(await p.Eval(UI("helper-operations")+".open"))!.GetValue<bool>())await p.Click(UI("helper-operations")+".querySelector('summary')");
            await p.Wait("!"+UI("chief-return")+".disabled");await p.Click(UI("chief-return"));
            await p.Wait(Lease+".epoch===3&&"+Lease+".controller==='chief'");
            pass("CHIEF two independent MCP adapters, disconnected turn, explicit owner transfer, one winner, same Worker/run, verified work not replayed, private draft and memory isolated, unverified retained, observer history, explicit return");
            // Worker result verification never commits project data.
            That(Frames(store).Count==0,"Native mock task implicitly changed project");
            long traceOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            await p.Fill(Inside(Page.State(obj,"Count")+".input"),"37");await p.Click(Inside(Page.State(obj,"Count")+".save"));
            await p.Wait(Inside(Page.State(obj,"Count")+".saved.value===37"));
            That(Frames(store).Count==1,"Ordinary Save did not remain independent");
            if(host.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Ordinary Save compiled/reopened project while supervision active");
            }
            await OpenPendingWorkerReview(p,"review","!editors.get('shared').workerReview.current");
            That((await p.Eval("document.querySelector('#worker-approve').disabled"))!.GetValue<bool>()&&Frames(store).Count==1,"Stale worker edit actionable after owner Save");
            pass("CHIEF sole visitor revoked, original local owner saved directly, unconfirmed peer delta stale");
            await Command(p,"close");
            Same(source,original);
        }
        await using(var host=await StartHome(config,environment:env))
        {
            await using var p=await Owner(host);await Ready(p);
            That((await p.Eval(Task("work")+".status==='completed'&&"+Task("chief-task")+".status==='completed'&&"+Task("second")+".status==='ready'&&"+
                Runtime+".leases.foreman.epoch===3&&"+Runtime+".counts.open===0"))!.GetValue<bool>(),"Restart lost native tasks or replayed provider calls");
            await p.PointerClick("document.querySelector('[data-helper-id=foreman]')");
            await p.Wait("document.querySelector('#helper-chat-history').textContent.includes('Local question')&&"+State+".pending===null");
            That((await p.Eval(Runtime+".conversationContext.memory.length===2&&"+Runtime+".conversationContext.memory.every(m=>m.scope==='project')&&document.querySelector('#helper-context').textContent.includes('Only this Helper')&&!document.querySelector('#helper-context').textContent.includes('Local question')&&"+Runtime+".counts.open===0"))!.GetValue<bool>(),"Scoped private conversation did not reopen without provider replay");
            That((await p.Eval(Task("live")+".status==='completed'&&"+Task("left")+".status==='awaiting-verification'&&"+Runtime+".leases.chief.controller==='chief'&&"+Runtime+".leases.chief.epoch===3"))!.GetValue<bool>(),"Restart replayed work or controller");
            string worker=(await p.Eval(Task("work")+".worker")).S();
            await Command(p,"talk",actor:worker,text:"No direct Worker chat",accept:false);
            await Command(p,"close");Same(source,original);
        }
        pass("owner-visible participant audit and actual native Workspace3D Worker identity projection, native local Helper/Agent/WorkerTasks mock sidecar, chief own Worker and exclusive Augment authority, ordinary supervision, unreachable refusal and explicit temporary epoch recovery retaining live lineage, review/reject/verify, original handoff, Helper-only scoped durable conversation and memory, project Save isolation and no restart replay");
    }
}
