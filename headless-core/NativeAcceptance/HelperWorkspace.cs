using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task HelperWorkspace()
    {
        string source=Path.Combine(tools.Root,"helper-workspace-source"),store=source+"-store",other=source+"-other",otherStore=other+"-store",config=source+"-home.json";
        await tools.Emit(source);await tools.Emit(other);
        // Identical display names in the project and a registered dependency.
        Append(source,"project.cproj","element External object \"local.celem\"; always Integrated.App::External;");
        Write(source,"local.celem","object Integrated.App::External { use schema Integrated.App::PairSchema; data Count = 123; }");
        var original=Snapshot(source);var otherOriginal=Snapshot(other);
        var(approval,_)=await tools.Inspect(source,store);var(otherApproval,_)=await tools.Inspect(other,otherStore);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{
            new{id="shared",label="Helper workspace",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true},
            new{id="other",label="Independent project",root=other,store=otherStore,projectFile=Path.Combine(other,"project.cproj"),approval=otherApproval,collaborationOwnerHash=hash,localSupervision=false}}}));
        const string State="editors.get('shared').helperState",Runtime=State+".runtime";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Tile(string id)=>"document.querySelector("+J("[data-helper-id="+id+"]")+")";
        string obj=Id("Anchorone");
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner shared "+secret,true);await host.ParticipantReply("owner other "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        await p.Viewport(1280,900);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
        string Local(string css)=>Inside("document.querySelector("+J(css)+")");
        async Task Find(string mode,string term)
        {
            await p.Click(Local("#find-placement"));
            await p.Fill(Local(".find-placement select"),mode);
            await p.Fill(Local(".find-placement input"),term);
        }
        foreach(string pack in new[]{"Integrated.Lib","Integrated.App"})
        {
            await Find("name","External");
            string hits="[...document.querySelectorAll('.find-placement div button')].filter(b=>b.querySelector('strong').textContent==='External')";
            await p.Wait(Inside(hits+".length===2"));
            await p.Click(Inside(hits+".find(b=>b.textContent.includes("+J(pack)+"))"));
            await p.Wait(Inside("activePanel==="+J(pack+"::External")+"&&windows.get(activePanel)?.header.classList.contains('desk-match')"));
            string count=Page.State(pack+"::External","Count");
            That((await p.Eval(Inside(count+".saved.value==="+(pack=="Integrated.Lib"?"9":"123"))))!.GetValue<bool>(),"Name search selected the other pack's value");
            await p.Click(Local("#desk-find-hit button:last-child"));
            await p.Click(Inside("[...windows.get(activePanel).card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        }
        await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
        await p.Capture(Path.Combine(tools.Evidence,"workspace.png"));
        var frameRect=await p.Eval("document.querySelector('iframe').getBoundingClientRect().toJSON()");
        await p.PointerClick(E("helper-toggle"));await p.PointerClick(E("helper-start"));await p.Wait(State+"?.state==='ready'",120);
        That((await p.Eval("!document.querySelector('#helper-diagnostics,#worker-review-diagnostic,#helper-epoch,#helper-actor,#helper-action option[value=talk],#helper-action option[value=release]')&&document.querySelector('#home-participants [data-helper-id=chief]')!==null"))!.GetValue<bool>(),"Diagnostic surface initially exposed");
        That((await p.Eval("JSON.stringify(document.querySelector('iframe').getBoundingClientRect().toJSON())==="+J(frameRect!.ToJsonString())))!.GetValue<bool>(),"Helper displaced workspace");
        await p.Hover(Tile("chief"));await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('coordination')");
        That((await p.Eval("document.querySelector('#helper-profile-hover').textContent.includes('calm')"))!.GetValue<bool>(),"Native personality absent");
        await p.PointerClick(E("helper-character-display"));await p.Hover(Tile("chief"));
        await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('coordination')&&!document.querySelector('#helper-profile-hover').textContent.includes('calm')");
        That((await p.Eval("localStorage.getItem('confectory-helper-character-display-v1')==='off'"))!.GetValue<bool>(),"Character display local preference not stored");
        await p.Hover(E("helper-profile-hover"));await Task.Delay(350);That((await p.Eval("!document.querySelector('#helper-profile-hover').hidden"))!.GetValue<bool>(),"Hover did not survive card transition");
        await p.Hover("document.querySelector('h1')");await p.Wait("document.querySelector('#helper-profile-hover').hidden");
        await p.Hover(Tile("chief"));await p.Wait("!document.querySelector('#helper-profile-hover').hidden");await p.Escape();await p.Wait("document.querySelector('#helper-profile-hover').hidden");
        // Escape leaves the pointer on the tile. Leave and re-enter before testing
        // the real transition from Home into the project frame.
        const string frame="document.querySelector('iframe[data-project=shared]')";
        await p.Hover(frame);await p.Hover(Tile("chief"));await p.Wait("!document.querySelector('#helper-profile-hover').hidden");
        await p.Hover(frame);await p.Wait(E("helper-profile-hover")+".hidden",4);
        await p.Fill(E("helper-chat-input"),"first");await p.Eval(E("helper-chat-input")+".focus()");
        int seq=(await p.Eval(State+".sequence")).I();
        await p.Enter(true);await p.Wait(E("helper-chat-input")+".value==='first\\n'");
        await p.Eval(E("helper-chat-input")+".dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',isComposing:true,bubbles:true}))");
        That((await p.Eval(State+".sequence==="+seq+"&&"+State+".pending===null"))!.GetValue<bool>(),"Shift/IME submitted");
        await p.Fill(E("helper-chat-input"),"direct local question");
        // The click and navigation are in one UI turn, before the native reply.
        await p.Eval(E("helper-chat-input")+".dispatchEvent(new KeyboardEvent('keydown',{key:'Enter',bubbles:true,cancelable:true}));"+E("helper-toggle")+".click()");
        await p.Wait(State+".sequence==="+(seq+1)+"&&"+State+".pending===null&&editors.get('shared').helperUnread.has('chief')",45);
        await p.Wait("document.querySelector('[data-editor=shared]').dataset.unread==='1'");
        await p.Click(E("helper-toggle"));await p.Wait(E("helper-chat-history")+".textContent.includes('direct local question')&&"+E("helper-chat-input")+".value===''&&editors.get('shared').helperUnread.size===0");
        await p.Fill(E("helper-chat-input"),"keyboard submit");await p.Eval(E("helper-chat-input")+".focus()");await p.Enter();
        await p.Wait(E("helper-chat-history")+".textContent.includes('keyboard submit')&&"+E("helper-chat-input")+".value===''&&"+State+".pending===null",45);
        That((await p.Eval(Runtime+".conversationContext.profile.personality==='calm'&&"+Runtime+".conversationContext.profile.speciality==='coordination'"))!.GetValue<bool>(),"Display toggle altered native request context");
        await p.PointerClick(E("helper-character-display"));
        await p.PointerClick(Tile("chief"));await p.Wait(E("helper-panel")+".hidden");
        await p.PointerClick(Tile("chief"));await p.Wait("!"+E("helper-panel")+".hidden");
        await p.Capture(Path.Combine(tools.Evidence,"chat.png"));
        await p.Viewport(390,780);
        await p.PointerClick(Tile("chief"));await p.PointerClick(Tile("chief"));
        await p.Wait(E("helper-chat-history")+".textContent.includes('keyboard submit')&&!"+E("helper-panel")+".hidden");
        That((await p.Eval("document.documentElement.scrollWidth<=innerWidth&&document.querySelector('#helper-panel').scrollWidth<=document.querySelector('#helper-panel').clientWidth"))!.GetValue<bool>(),"Horizontal overflow in narrow Helper chat");
        await p.Capture(Path.Combine(tools.Evidence,"narrow.png"));
        await p.Viewport(1280,900);
        await p.PointerClick("document.querySelector('#helper-operations>summary')");
        async Task Command(string action,string actor="chief",string team="chief",string task="",string target="",string field="",string text="")
        {
            await p.Wait(State+".pending===null");int next=(await p.Eval(State+".sequence")).I()+1;
            await SupervisionFixture(p,new{action,task,actor,team,target,field,epoch=1,text,extra="layout"});await p.Wait(State+".sequence==="+next+"&&"+State+".pending===null",45);
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),action+" failed");
        }
        await p.Fill(E("helper-action"),"recruit");await p.Fill(E("helper-team"),"layout");
        await p.Fill(E("helper-text"),"careful");await p.Fill(E("helper-extra"),"layout");
        await p.PointerClick(E("helper-send"));await p.Wait(Tile("layout")+"!==null&&"+State+".pending===null");
        await p.PointerClick("document.querySelector('#helper-operations>summary')");
        await p.PointerClick(Tile("chief"));
        await Command("assign-proposal",task:"assigned",target:obj,field:"Count",text:"Assigned object");
        await p.Wait(Tile("chief")+".querySelector('.worker-dot')!==null&&"+Inside("windows.get("+J(obj)+").titleElement.querySelector('[data-assigned-helper=chief]')!==null"));
        string secondObj=Id("Anchortwo");
        await Command("assign-proposal",task:"assigned-second",target:secondObj,field:"Count",text:"Second object task");
        await Command("start",task:"assigned");await Command("start",task:"assigned-second");
        await p.Wait(Runtime+".tasks.filter(t=>['assigned','assigned-second'].includes(t.task)&&t.status==='running'&&typeof t.worker==='string').length===2");
        await p.Hover(Tile("chief"));await p.Wait("document.querySelector('#helper-profile-hover [data-supervision-relation=chief]')?.textContent.includes('chief → chief')");
        string WorkerDot(string task)=>"document.querySelector('#helper-profile-hover button[data-worker-task="+task+"]')";
        const string detail="document.querySelector('#helper-profile-hover .worker-hover-detail')";
        await p.Hover(WorkerDot("assigned"));
        await p.Wait(detail+".dataset.workerTask==='assigned'&&"+detail+".textContent.includes('Assigned object')&&"+detail+".textContent.includes('running')&&"+detail+".querySelector('[data-worker-target-id]').dataset.workerTargetId==="+J(obj));
        await p.Hover(WorkerDot("assigned-second"));
        await p.Wait(detail+".dataset.workerTask==='assigned-second'&&"+detail+".textContent.includes('Second object task')&&"+detail+".querySelector('[data-worker-target-id]').dataset.workerTargetId==="+J(secondObj));
        That(!(await p.Eval(Inside("windows.has("+J(secondObj)+")")))!.GetValue<bool>(),"Worker target visibility depended on opening target");
        That((await p.Eval(detail+".querySelector('[data-worker-target-id]').dataset.workerTargetField==='Count'&&"+detail+".querySelectorAll('[data-worker-target-id]').length===1"))!.GetValue<bool>(),"Worker hover changed exact semantic target");
        // A location uses the admitted owner editor. It never copies a value from the task.
        const string location="document.querySelector('.worker-hover-detail [data-worker-target-id] button')";
        await p.Capture(Path.Combine(tools.Evidence,"worker.png"));
        await p.PointerClick(location);
        string secondField=Page.State(secondObj,"Count");
        await p.Wait(Inside("windows.has("+J(secondObj)+")&&document.activeElement==="+secondField+".input"));
        await p.Fill(Inside(secondField+".input"),"775");
        await p.Capture(Path.Combine(tools.Evidence,"document.png"));
        await p.Click(Inside("[...windows.get("+J(secondObj)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        await p.Wait(Inside("!windows.has("+J(secondObj)+")"));
        await Find("workers","Second object task");
        await p.Wait(Inside("document.querySelectorAll('.find-placement div button').length===1&&!document.querySelector('.find-placement').textContent.includes('775')"));
        await p.Click(Local(".find-placement div button"));
        await p.Wait(Inside("windows.has("+J(secondObj)+")&&"+secondField+".input.value==='775'&&"+secondField+".section.classList.contains('desk-match')"));
        await p.Click(Local("#desk-find-hit button:last-child"));
        await p.Click(Inside("[...windows.get("+J(secondObj)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
        await p.Wait(Inside("!windows.has("+J(secondObj)+")"));
        await p.Hover(Tile("chief"));await p.Hover(WorkerDot("assigned-second"));await p.PointerClick(location);
        await p.Wait(Inside("windows.has("+J(secondObj)+")&&"+secondField+".dirty&&"+secondField+".input.value==='775'"));
        await Command("cancel",task:"assigned-second");
        await Command("release",task:"assigned");
        for(int i=0;i<20;i++){if((await p.Eval(Runtime+".tasks.find(t=>t.task==='assigned').status==='awaiting-verification'"))!.GetValue<bool>())break;await Command("refresh");}
        await p.Wait(Runtime+".tasks.find(t=>t.task==='assigned-second').status==='cancelled'&&"+Tile("chief")+".querySelectorAll('.worker-dot').length===1");
        await p.Wait(Inside("!helperAssignments.has("+J(secondObj)+")&&"+secondField+".dirty&&"+secondField+".input.value==='775'"));
        await Find("workers","Second object task");
        await p.Wait(Inside("document.querySelectorAll('.find-placement div button').length===0"));
        await p.Click(Local(".find-placement form button"));
        await p.Click(Inside(secondField+".reset"));
        await p.PointerClick(Tile("chief"));
        await p.Wait(E("helper-review-task")+".value==='assigned'&&!"+E("worker-review-open")+".disabled");
        await p.Hover(frame);await p.Hover(Tile("chief"));await p.Hover(WorkerDot("assigned"));
        That((await p.Eval(WorkerDot("assigned")+".dataset.tone==='review'&&"+WorkerDot("assigned-second")+"===null"))!.GetValue<bool>(),"Inactive Worker remained in live profile");
        await p.PointerClick("document.querySelector('[data-worker-review=assigned]')");await p.Wait("!document.querySelector('#worker-review').hidden&&document.querySelector('#worker-review-title').textContent.includes('Anchorone / Count')");
        await p.Fill(E("helper-chat-input"),"chief unsent");
        await p.Click(Tile("layout"));await p.Wait(State+".pending===null&&editors.get('shared').helperSelected==='layout'");
        await p.Fill(E("helper-chat-input"),"other helper unsent");await p.Click(Tile("chief"));
        That((await p.Eval(E("helper-chat-input")+".value==='chief unsent'"))!.GetValue<bool>(),"Switch lost Helper-specific input");
        await p.Click(E("helper-toggle"));await p.Click(E("home-button"));
        await p.Click("document.querySelector('#project-list [data-open-project=other]')");await p.Wait("editors.get('other')?.ready===true");
        That((await p.Eval(E("helper-toggle")+".hidden"))!.GetValue<bool>(),"AI-free project leaked Helper");
        var invite=await host.ParticipantReply("invite shared Peer editor",true);
        await using var peer=await browser.NewPage(host.Url+"project/shared/");
        await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected&&chatAvailable");
        await peer.Eval("document.querySelector('#shared-chat').open=true");await peer.Fill("document.querySelector('#chat-input')","peer message on another project");
        await peer.Eval("document.querySelector('#chat-input').focus()");await peer.Enter();await peer.Wait("document.querySelector('#chat-status').textContent==='확정 전달'");
        await p.Wait("editors.get('shared').chatUnread===1&&document.querySelector('[data-editor=shared]').dataset.unread==='1'");
        await p.Click("document.querySelector('[data-editor=shared]')");
        await p.Wait(Inside("chatUnread===1&&document.querySelector('#chat-messages').textContent.includes('peer message on another project')"));
        await p.Click(E("participants-toggle"));await p.Wait("document.querySelector('[data-participant-id]')!==null");
        await p.Hover("document.querySelector('[data-participant-id]')");await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('편집자')");
        await p.Escape();await p.Wait("document.querySelector('#helper-profile-hover').hidden");await p.Click(E("participant-panel-close"));
        await p.Eval(Inside("document.querySelector('#shared-chat').open=true"));await p.Wait("editors.get('shared').chatUnread===0");
        await p.Fill(Inside("document.querySelector('#chat-input')"),"private unsent chat");
        string chat=Inside("document.querySelector('#chat-input')");
        var height=(await p.Eval(chat+".clientHeight")).I();
        await p.PointerClick(E("logs-toggle"));
        That((await p.Eval("!document.querySelector('#logs').hidden&&!document.body.innerText.includes('Project panel hidden')&&"+
            Inside("!document.body.innerText.includes('Project panel hidden')&&document.querySelector('#chat-messages').innerText.includes('peer message on another project')")+
            "&&"+chat+".clientHeight==="+height))!.GetValue<bool>()&&height>=32,"Logs or diagnostics compressed project chat");
        await p.PointerClick(E("logs-toggle"));
        That((await p.Eval(Inside("document.querySelector('#shared-chat').open&&document.querySelector('#chat-input').value==='private unsent chat'")))!.GetValue<bool>(),"Logs displaced chat state");
        await p.Click(E("helper-toggle"));await p.Wait(E("helper-chat-input")+".value==='chief unsent'");await p.Click(Tile("layout"));await p.Wait(E("helper-chat-input")+".value==='other helper unsent'");
        That(Frames(store).Count==0&&Frames(otherStore).Count==0,"Conversation or presentation mutated project");Same(source,original);Same(other,otherOriginal);
        pass("Home workspace search distinguishes same-name pack objects and navigates a live Worker target without replacing its draft, compact Helper profile and distinct actual Worker status/semantic location hover, closed-target visibility and task/assignment badges, hover transition and dismissal, direct Enter/Shift/IME chat with unread response, per-Helper drafts, project-scoped peer unread across navigation, Logs-independent chat, AI-free workspace and confirmed data isolation");
    }
}
