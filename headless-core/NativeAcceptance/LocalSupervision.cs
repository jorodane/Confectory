using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalSupervision()
    {
        await tools.Probe("--prepare-workspace3d");
        string source=Path.Combine(tools.Root,"native-supervision-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Supervision",root=source,store,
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
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");await p.Eval("document.querySelector('#helper-diagnostics').open=true");
            await p.Wait(State+"&&['ready','failed'].includes("+State+".state)",120);
            That((await p.Eval(State+".state==='ready'"))!.GetValue<bool>(), "Native supervision failed to reach ready state");
        }
        async Task Command(Page p,string action,string actor="chief",string team="",string task="",int epoch=0,string other="",string text="",string extra="",bool accept=true)
        {
            await p.Wait(State+".state==='ready'&&"+State+".pending===null");
            int sequence=(await p.Eval(State+".sequence")).I()+1;
            foreach(var (field,value) in new[]{("action",action),("actor",actor),("team",team),("task",task),("epoch",epoch.ToString(System.Globalization.CultureInfo.InvariantCulture)),("other",other),("text",text),("extra",extra)})
                await p.Fill("document.querySelector('#helper-"+field+"')",value);
            await p.Click("document.querySelector('#helper-send')");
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
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            var invitation=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/shared/");
            await guest.Fill("document.querySelector('#token')",invitation["invitation"].S());await guest.Click("document.querySelector('#join')");
            await guest.Wait("connected");
            That(await Api(guest,"/home/participants?id=shared")==401&&await Api(guest,"/home/supervision/status?id=shared")==401&&await Api(guest,"/home/supervision/open",new{id="shared"})==401,"Guest received owner-only authority information");
            await p.Click("document.querySelector('#participants-toggle')");
            await p.Wait("document.querySelector('#participant-list').textContent.includes('Reader-')&&document.querySelector('#participant-audit').textContent.includes('viewer')");
            That((await p.Eval("!JSON.stringify(editors.get('shared').participants).includes('credentialHash')"))!.GetValue<bool>(),"Participant audit exposed credential digest");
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
            await Command(p,"release",actor:"foreman",team:"foreman",task:"work",epoch:1,accept:false);
            await Complete(p,"temporary","foreman","work",2);
            await Command(p,"reject",actor:"temporary",team:"foreman",task:"work",epoch:2);
            That((await p.Eval(Task("work")+".status==='awaiting-verification'&&"+Task("work")+".verification.includes('Rejected')&&"+Task("work")+".progress==='validated-result'"))!.GetValue<bool>(),"Review rejection did not retain result");
            await Command(p,"verify",actor:"temporary",team:"foreman",task:"work",epoch:2);
            That((await p.Eval(Task("work")+".status==='completed'"))!.GetValue<bool>(),"Native completion policy not applied");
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
            await Command(p,"close");
            Same(source,original);
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);await Ready(p);
            That((await p.Eval(Task("work")+".status==='completed'&&"+Task("chief-task")+".status==='completed'&&"+Task("second")+".status==='ready'&&"+
                Runtime+".leases.foreman.epoch===3&&"+Runtime+".counts.open===0"))!.GetValue<bool>(),"Restart lost native tasks or replayed provider calls");
            await Command(p,"context",actor:"foreman");
            That((await p.Eval(Runtime+".conversationContext.memory.length===2&&"+Runtime+".conversationContext.memory.every(m=>m.scope==='project')&&document.querySelector('#helper-context').textContent.includes('Local question')&&"+Runtime+".counts.open===0"))!.GetValue<bool>(),"Scoped private conversation did not reopen without provider replay");
            string worker=(await p.Eval(Task("work")+".worker")).S();
            await Command(p,"talk",actor:worker,text:"No direct Worker chat",accept:false);
            await Command(p,"close");Same(source,original);
        }
        pass("owner-visible participant audit and actual native Workspace3D Worker identity projection, native local Helper/Agent/WorkerTasks mock sidecar, chief own Worker and exclusive Augment authority, ordinary supervision, unreachable refusal and explicit temporary epoch recovery retaining live lineage, review/reject/verify, original handoff, Helper-only scoped durable conversation and memory, project Save isolation and no restart replay");
    }
}
