using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task HelperWorkspace()
    {
        string source=Path.Combine(tools.Root,"helper-workspace-source"),store=source+"-store",other=source+"-other",otherStore=other+"-store",config=source+"-home.json";
        await tools.Emit(source);await tools.Emit(other);var original=Snapshot(source);var otherOriginal=Snapshot(other);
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
        await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
        var frameRect=await p.Eval("document.querySelector('iframe').getBoundingClientRect().toJSON()");
        await p.Click(E("helper-toggle"));await p.Click(E("helper-start"));await p.Wait(State+"?.state==='ready'",120);
        That((await p.Eval("!document.querySelector('#helper-diagnostics').open&&document.querySelector('#helper-send').offsetParent===null"))!.GetValue<bool>(),"Diagnostic surface initially exposed");
        That((await p.Eval("JSON.stringify(document.querySelector('iframe').getBoundingClientRect().toJSON())==="+J(frameRect!.ToJsonString())))!.GetValue<bool>(),"Helper displaced workspace");
        await p.Hover(Tile("chief"));await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('coordination')");
        That((await p.Eval("document.querySelector('#helper-profile-hover').textContent.includes('calm')"))!.GetValue<bool>(),"Native personality absent");
        await p.PointerClick(E("helper-character-display"));await p.Hover(Tile("chief"));
        await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('coordination')&&!document.querySelector('#helper-profile-hover').textContent.includes('calm')");
        That((await p.Eval("localStorage.getItem('confectory-helper-character-display-v1')==='off'"))!.GetValue<bool>(),"Character display local preference not stored");
        await p.Hover(E("helper-profile-hover"));await Task.Delay(350);That((await p.Eval("!document.querySelector('#helper-profile-hover').hidden"))!.GetValue<bool>(),"Hover did not survive card transition");
        await p.Hover("document.querySelector('h1')");await p.Wait("document.querySelector('#helper-profile-hover').hidden");
        await p.Hover(Tile("chief"));await p.Wait("!document.querySelector('#helper-profile-hover').hidden");await p.Escape();await p.Wait("document.querySelector('#helper-profile-hover').hidden");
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
        await p.Eval(E("helper-diagnostics")+".open=true");
        async Task Command(string action,string actor="chief",string team="chief",string task="",string target="",string field="",string text="")
        {
            await p.Wait(State+".pending===null");int next=(await p.Eval(State+".sequence")).I()+1;
            foreach(var (name,value) in new[]{("action",action),("actor",actor),("team",team),("task",task),("target",target),("field",field),("text",text),("extra","layout"),("epoch","1")})await p.Fill(E("helper-"+name),value);
            await p.Click(E("helper-send"));await p.Wait(State+".sequence==="+next+"&&"+State+".pending===null",45);
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),action+" failed");
        }
        await Command("recruit",team:"layout",text:"careful");
        await Command("assign-proposal",task:"assigned",target:obj,field:"Count",text:"Assigned object");
        await p.Wait(Tile("chief")+".querySelector('.worker-dot')!==null&&"+Inside("windows.get("+J(obj)+").titleElement.querySelector('[data-assigned-helper=chief]')!==null"));
        await p.Hover(Tile("chief"));await p.Wait("document.querySelector('#helper-profile-hover [data-supervision-relation=chief]')?.textContent.includes('chief → chief')");
        await p.Escape();
        await Command("start",task:"assigned");await Command("release",task:"assigned");
        for(int i=0;i<20;i++){if((await p.Eval(Runtime+".tasks.find(t=>t.task==='assigned').status==='awaiting-verification'"))!.GetValue<bool>())break;await Command("refresh");}
        await p.Eval(E("helper-diagnostics")+".open=false");
        await p.Wait(E("helper-review-task")+".value==='assigned'&&!"+E("worker-review-open")+".disabled");
        await p.Click(E("worker-review-open"));await p.Wait("!document.querySelector('#worker-review').hidden&&document.querySelector('#worker-review-title').textContent.includes('Anchorone / Count')");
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
        await p.Hover("document.querySelector('[data-participant-id]')");await p.Wait("!document.querySelector('#helper-profile-hover').hidden&&document.querySelector('#helper-profile-hover').textContent.includes('editor')");
        await p.Escape();await p.Wait("document.querySelector('#helper-profile-hover').hidden");await p.Click(E("participant-panel-close"));
        await p.Eval(Inside("document.querySelector('#shared-chat').open=true"));await p.Wait("editors.get('shared').chatUnread===0");
        await p.Fill(Inside("document.querySelector('#chat-input')"),"private unsent chat");
        await p.Click(E("logs-toggle"));
        That((await p.Eval(Inside("document.querySelector('#shared-chat').open&&document.querySelector('#chat-input').value==='private unsent chat'")))!.GetValue<bool>(),"Logs displaced chat state");
        await p.Click(E("helper-toggle"));await p.Wait(E("helper-chat-input")+".value==='chief unsent'");await p.Click(Tile("layout"));await p.Wait(E("helper-chat-input")+".value==='other helper unsent'");
        That(Frames(store).Count==0&&Frames(otherStore).Count==0,"Conversation or presentation mutated project");Same(source,original);Same(other,otherOriginal);
        pass("compact Helper profile and task/assignment badges, hover transition and dismissal, direct Enter/Shift/IME chat with unread response, per-Helper drafts, project-scoped peer unread across navigation, Logs-independent chat, AI-free workspace and confirmed data isolation");
    }
}
