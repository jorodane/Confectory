using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task GlobalHelper()
    {
        string profiles=Path.Combine(tools.Root,"global-helper-agent-profiles"),global=profiles+"-helpers",config=profiles+"-home.json";
        var settings=new{store=profiles};
        File.WriteAllText(config,J(new{projects=Array.Empty<object>(),agentConnections=settings,globalHelpers=global}));
        string state="globalState.runtime";
        async Task Click(Page p,string name)=>await p.Click("document.querySelector('#global-"+name+"')");
        async Task Fill(Page p,string name,string value)=>await p.Fill("document.querySelector('#global-"+name+"')",value);
        async Task<Page> Home(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");return p;
        }
        async Task Mock(Page p,bool create)
        {
            await p.Click("document.querySelector('#agent-toggle')");await p.Wait("agentSnapshot!==null");
            if(create)
            {
                await p.Click("document.querySelector('#agent-new')");await p.Fill("document.querySelector('#agent-id')","local");
                await p.Fill("document.querySelector('#agent-label')","Native local mock");
                await p.Click("document.querySelector('#agent-save')");await p.Wait("agentSelected==='local'&&agentVersion===1&&!agentSending");
            }
            await p.Click("document.querySelector('#agent-approve-offline')");await p.Click("document.querySelector('#agent-check')");
            await p.Wait("agentSaved()?.state==='local-ready'&&!agentSending");await p.Click("document.querySelector('#agent-close')");
        }
        async Task Open(Page p)
        {
            await p.Click("document.querySelector('#global-helper-toggle')");await p.Wait("document.querySelector('#global-profile').options.length===1");
            await Click(p,"start");await p.Wait("['ready','failed'].includes(globalState?.state)",120);
            That((await p.Eval("globalState.state==='ready'"))!.GetValue<bool>(),"Global native Helper did not start");
        }
        async Task Command(Page p,string button,bool accepted=true)
        {
            await p.Wait("!globalSending&&!globalState.pending&&globalPendingSequence===null");int seq=(await p.Eval("globalState.sequence")).I()+1;
            await Click(p,button);await p.Wait("globalState?.sequence==="+seq+"&&!globalState.pending&&!globalSending&&globalPendingSequence===null",30);
            if(button!="close")That((await p.Eval(state+".accepted"))!.GetValue<bool>()==accepted,"Global native action differs: "+button);
        }
        async Task Recruit(Page p,string id,string personality)
        {
            await Fill(p,"recruit-id",id);await Fill(p,"personality",personality);await Fill(p,"speciality","global conversation");
            await Command(p,"recruit");
        }
        async Task Select(Page p,string id)
        {
            int seq=(await p.Eval("globalState.sequence")).I()+1;await Fill(p,"selected",id);await p.Wait(state+".selected==="+J(id)+"&&globalState.sequence>="+seq+"&&!globalState.pending&&!globalSending&&globalPendingSequence===null");
        }
        async Task Remember(Page p,string id,string value)
        {
            await Fill(p,"memory-id",id);await Fill(p,"memory",value);await Command(p,"remember");
        }
        async Task Prepare(Page p,string input,bool common=false)
        {
            await Fill(p,"message",input);
            if((await p.Eval("document.querySelector('#global-common').checked"))!.GetValue<bool>()!=common)await Click(p,"common");
            await p.Wait("!globalSending&&!globalState.pending&&globalPendingSequence===null");
            int seq=(await p.Eval("globalState.sequence")).I()+1;
            // Common memory still goes through the visible confirmation.
            // Exercise the original optional explicit preview API separately.
            if(common){await p.Eval("document.querySelector('#global-message').focus()");await p.Enter();}
            else await p.Eval("globalCommand('prepare',{text:"+J(input)+"})");
            await p.Wait("globalState?.sequence==="+seq+"&&!globalState.pending&&!globalSending&&globalPendingSequence===null",30);
            That((await p.Eval(state+".prepared.request.context.projectId===''&&"+state+".prepared.request.message==="+J(input)))!.GetValue<bool>(),"Global request scope differs");
        }
        async Task<JsonNode> Post(Page p,string path,object body)
        {
            return (await p.Eval("(async()=>{const r=await fetch("+J(path)+",{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(body))+"});return {status:r.status,body:await r.json().catch(()=>null)}})()"))!;
        }
        string HistoryPath(string id)=>Path.Combine(global,"history",Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id))).ToLowerInvariant()+".json");
        await using(var host=await StartHome(config))
        {
            await using var p=await Home(host);
            That(!Directory.Exists(global)&&(await Post(p,"/home/global-helper/open",new{id="local",version=1}))["status"].I()==409,"Unapproved global startup");
            await Mock(p,true);await Open(p);
            That((await p.Eval("homeCatalog.projects.length===0&&"+state+".projectId===''&&"+state+".helpers.length===0"))!.GetValue<bool>(),"Global Helper required project");
            await Recruit(p,"chief","global personality");await Remember(p,"memo","global-common-marker");
            await Prepare(p,"first global message");
            That((await p.Eval(state+".prepared.request.context.memory.length===0&&"+state+".prepared.request.history.length===0"))!.GetValue<bool>()&&!File.Exists(HistoryPath("chief")),"Preparation included common memory or ran provider");
            await Command(p,"cancel");
            That(!File.Exists(HistoryPath("chief"))&&(await p.Eval("document.querySelector('#global-message').value==='first global message'"))!.GetValue<bool>(),"Cancel lost draft or persisted turn");
            await Prepare(p,"first global message");string prior=(await p.Eval(state+".prepared.id")).S();
            var forged=await Post(p,"/home/global-helper/command",new{action="approve",expectedSequence=(await p.Eval("globalState.sequence")).I(),helper="chief",other="wrong"});
            That(forged["status"].I()==200,"Native command transport failed");await p.Wait("!globalState.pending&&"+state+".accepted===false");
            That(!File.Exists(HistoryPath("chief")),"Forged preview persisted turn");
            int firstSequence=(await p.Eval("globalState.sequence")).I();
            object Direct(string profile,bool common)=>new{action="send",expectedSequence=firstSequence,helper="chief",profile,version=1,text="out of scope",common};
            That((await Post(p,"/home/global-helper/command",Direct("other",false)))["status"].I()==409&&
                (await Post(p,"/home/global-helper/command",Direct("local",true)))["status"].I()==400&&!File.Exists(HistoryPath("chief")),
                "Send bypassed active profile or common-memory approval");
            await Fill(p,"message","first global message");
            await p.Eval("document.querySelector('#global-message').focus()");await p.Enter();
            await p.Wait("globalState.sequence==="+(firstSequence+1)+"&&!globalState.pending&&!globalSending&&globalPendingSequence===null");
            That((await p.Eval(state+".prepared===null&&"+state+".view.history.length===1&&document.querySelector('#global-message').value===''&&document.querySelector('#global-approve').hidden"))!.GetValue<bool>(),
                "Ordinary Enter did not send exactly once without extra approval");
            That((await p.Eval(state+".reply.includes('first global message')&&"+state+".reply.includes('history: 0, common: 0')&&"+state+".historyStatus==='saved'"))!.GetValue<bool>(),"Native global provider reply absent");
            await Prepare(p,"second global message",true);
            That((await p.Eval(state+".prepared.request.context.memory.length===1&&"+state+".prepared.request.context.memory[0].text==='global-common-marker'&&"+state+".prepared.request.history.length===1"))!.GetValue<bool>(),"Exact explicit common/history context absent");
            await Command(p,"approve");
            That((await p.Eval(state+".reply.includes('history: 1, common: 1')&&"+state+".view.history.length===2"))!.GetValue<bool>(),"Confirmed global history missing");
            That((await p.Eval("!document.querySelector('#global-common').checked"))!.GetValue<bool>(),"One-time common memory choice carried forward");
            await Prepare(p,"stale global message",true);
            string historyFile=HistoryPath("chief");byte[] approvedHistory=File.ReadAllBytes(historyFile);
            File.AppendAllText(historyFile," ");
            byte[] changedHistory=File.ReadAllBytes(historyFile);
            await Command(p,"approve",false);
            That(File.ReadAllBytes(historyFile).SequenceEqual(changedHistory)&&
                (await p.Eval("document.querySelector('#global-message').value==='stale global message'&&"+state+".reply===''"))!.GetValue<bool>(),
                "Stale global history approval sent or overwrote data");
            File.WriteAllBytes(historyFile,approvedHistory);
            await Recruit(p,"CHIEF","independent case-sensitive identity");await Select(p,"CHIEF");
            That((await p.Eval("!$('global-common').checked&&!$('global-message').value&&!$('global-memory').value&&!$('global-memory-id').value&&!$('global-history').textContent"))!.GetValue<bool>(),
                "Global helper inherited another composer's private text, history or grant");
            await Select(p,"chief");
            That((await p.Eval("$('global-message').value==='stale global message'&&$('global-memory').value==='global-common-marker'&&!$('global-common').checked"))!.GetValue<bool>(),
                "Returning to the exact helper lost its private input or reused one-turn consent");
            await Select(p,"CHIEF");await Prepare(p,"other helper");
            That((await p.Eval(state+".prepared.request.history.length===0&&"+state+".prepared.request.context.memory.length===0"))!.GetValue<bool>(),"Distinct global Helper leaked private history");
            await Command(p,"approve");That(File.Exists(HistoryPath("CHIEF"))&&File.Exists(HistoryPath("chief")),"Case-distinct history collision");
            await Fill(p,"message","repeat");await Command(p,"send");
            That((await p.Eval(state+".prepared===null&&"+state+".view.history.length===2&&"+state+".reply.includes('history: 1, common: 0')"))!.GetValue<bool>(),
                "Same-scope button Send required another approval");
            // An acknowledgement must not delete a newer edit even when
            // the user types exactly the same text again.
            await Fill(p,"message","same again");
            int next=(await p.Eval("globalState.sequence")).I()+1;
            await p.Eval("(()=>{const field=document.querySelector('#global-message');document.querySelector('#global-send').click();field.value='same again';field.dispatchEvent(new Event('input',{bubbles:true}))})()");
            await p.Wait("globalState.sequence==="+next+"&&!globalState.pending&&!globalSending&&globalPendingSequence===null");
            That((await p.Eval(state+".view.history.length===3&&document.querySelector('#global-message').value==='same again'"))!.GetValue<bool>(),
                "A late Send receipt deleted a newer identical draft");
            That((await Post(p,"/home/agents/disconnect",new{id="local",version=1}))["status"].I()==409,"Active global Agent profile was not fenced");
            await Command(p,"close");
        }
        string source=profiles+"-project",store=source+"-store",fresh=profiles+"-fresh",freshStore=fresh+"-store",second=profiles+"-second",secondStore=second+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string creator=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),digest=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(creator))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new object[]{new{id="shared",label="Project Helper",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=digest,localSupervision=true},
            new{id="plain",label="AI-free project",root=fresh,store=freshStore,templateName="Plain"},
            new{id="second",label="Second project Helper",root=second,store=secondStore,templateName="Second",collaborationOwnerHash=digest,localSupervision=true}},agentConnections=settings,globalHelpers=global}));
        var globalBefore=Snapshot(global);
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+creator,true);await host.ParticipantReply("owner second "+creator,true);
            await using var p=await Home(host);await Mock(p,false);await Open(p);await Select(p,"chief");
            That((await p.Eval(state+".view.history.length===2&&"+state+".view.context.memory.length===0"))!.GetValue<bool>(),"Global history replay or default memory exclusion failed");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            // Global session and explicit project binding have different authority.
            That((await Post(p,"/home/supervision/open",new{id="shared"}))["status"].I()==409,"Global session authorized project Helper");
            await p.Click("document.querySelector('#agent-toggle')");await p.Click("document.querySelector('#agent-bind')");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==='local')");
            await p.Click("document.querySelector('#agent-close')");await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");
            const string projectState="editors.get('shared').helperState";
            await p.Wait(projectState+"?.state==='ready'",120);
            await p.Click("document.querySelector('#helper-operations>summary')");
            await p.Fill("document.querySelector('#helper-action')","remember-project");await p.Fill("document.querySelector('#helper-other')","p-memo");
            await p.Fill("document.querySelector('#helper-text')","project-only-marker");await p.Click("document.querySelector('#helper-send')");
            await p.Wait(projectState+".runtime?.conversationContext?.memory.some(m=>m.text==='project-only-marker')");
            That((await p.Eval(projectState+".runtime.conversationContext.profile.personality==='calm'&&!JSON.stringify("+projectState+".runtime.conversationContext).includes('global-common-marker')"))!.GetValue<bool>(),"Global profile or memory entered project Helper");
            await Prepare(p,"global while project open",true);
            That((await p.Eval("!JSON.stringify("+state+".prepared.request).includes('project-only-marker')&&"+state+".prepared.request.context.profile.personality==='global personality'"))!.GetValue<bool>(),"Project memory entered global context");
            await Command(p,"cancel");await Command(p,"close");
            await p.Fill("document.querySelector('#helper-action')","close");await p.Click("document.querySelector('#helper-send')");await p.Wait(projectState+".state==='closed'",120);
            await p.Click("document.querySelector('#home-button')");await p.Click("document.querySelector('#project-list [data-open-project=second]')");await p.Wait("editors.get('second')?.ready===true");
            await p.Click("document.querySelector('#agent-toggle')");await p.Click("document.querySelector('#agent-bind')");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='second'&&b.id==='local')");
            await p.Click("document.querySelector('#agent-close')");await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");
            const string otherState="editors.get('second').helperState";
            await p.Wait(otherState+"?.state==='ready'",120);
            await p.Click("document.querySelector('#helper-operations>summary')");
            await p.Click("document.querySelector('[data-helper-id=chief]')");await p.Click("document.querySelector('[data-helper-id=chief]')");
            await p.Wait(otherState+".runtime?.conversationContext!==null&&"+otherState+".runtime?.conversationContext!==undefined");
            That((await p.Eval(otherState+".runtime.conversationContext.memory.length===0&&"+otherState+".runtime.conversationContext.projectId!=="+projectState+".runtime.conversationContext.projectId"))!.GetValue<bool>(),"Separate projects reused Helper memory/identity");
            await p.Fill("document.querySelector('#helper-action')","close");await p.Click("document.querySelector('#helper-send')");await p.Wait(otherState+".state==='closed'",120);
            await p.Click("document.querySelector('#home-button')");await p.Click("document.querySelector('#project-list [data-open-project=plain]')");await p.Wait("editors.get('plain')?.ready===true");
            That((await p.Eval("document.querySelector('#helper-toggle').hidden&&homeCatalog.projects.find(p=>p.id==='plain').localSupervision===false"))!.GetValue<bool>()&&!Directory.Exists(Path.Combine(freshStore,"supervision")),"AI-free project started Helper");
            await p.Click("document.querySelector('#settings-toggle')");await p.Wait("editors.get('plain').settings!==null");
            That((await p.Eval("editors.get('plain').settings.packs.every(p=>!['Confectory.Agent','Confectory.Helper','Confectory.WorkerTasks','Confectory.Augment','Confectory.Save'].includes(p.namespace))"))!.GetValue<bool>(),
                "AI-free runtime acquired editor/AI pack dependency");
            await p.Click("document.querySelector('#settings-toggle')");
            var initial=Snapshot(fresh);string main="Project.Plain::MainBody",field=Page.State(main,"body:common");
            string Inside(string exp)=>"document.querySelector('iframe[data-project=plain]').contentWindow.eval("+J(exp)+")";
            await p.Eval(Inside(Page.OpenAction(main)));await p.Wait(Inside("windows.has("+J(main)+")"));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            string body="Console.WriteLine(\"AI-free run\"); return 0;";
            await p.Fill(Inside(field+".input"),body);await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value==="+J(body)+"&&!"+field+".dirty"));
            That(Frames(freshStore).Count==1&&Frames(freshStore).Last().Commit["WorkerOrigin"] is null,"AI-free direct Save altered authority");
            Same(fresh,initial);Same(source,original);Same(global,globalBefore);
            if(host.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains("csc.dll",StringComparison.Ordinal)&&
                    !warm.Contains(global,StringComparison.Ordinal)&&!warm.Contains(profiles+"/",StringComparison.Ordinal)&&
                    !warm.Contains(fresh+"/",StringComparison.Ordinal),"AI-free ordinary Save touched compiler, Agent/Helper or source storage");
            }
            // The iframe durable receipt precedes Home's asynchronous
            // confirmed revision projection. Explicit Run must submit
            // revision 1, not the previous Home revision.
            await p.Wait("selected==='plain'&&editors.get('plain').info.revision===1&&!document.querySelector('#run').disabled");
            await p.Click("document.querySelector('#run')");
            try{await p.Wait("editors.get('plain').jobs.some(j=>j.state==='awaiting-approval')");}
            catch(TimeoutException error)
            {
                var runObservation=await p.Eval("(()=>{const e=editors.get('plain');return {selected,revision:e?.info?.revision,requesting:e?.requesting,target:e?.target,disabled:document.querySelector('#run').disabled,status:document.querySelector('#status').textContent,jobs:e?.jobs.map(j=>({state:j.state,revision:j.revision}))}})()");
                throw new TimeoutException("AI-free explicit Run approval not reached: "+runObservation,error);
            }
            string job=(await p.Eval("editors.get('plain').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait("editors.get('plain').jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            await p.Wait("jobLogs.get("+J(job)+")?.includes('AI-free run')");
            That(!Directory.Exists(Path.Combine(freshStore,"supervision"))&&Frames(store).Count==0,"AI-free Build created Helper state or project memory mutated project");
            Same(fresh,initial);Same(source,original);Same(global,globalBefore);
        }
        pass("native one-action global Send/Enter, exact profile, newer draft retained, independent global Helper recruitment, separate explicit common/context preview and actual completed Agent reply, history persistence/cancel/identity isolation, project Helper separation and AI-free project direct Save and explicit Build/Run");
    }
}
