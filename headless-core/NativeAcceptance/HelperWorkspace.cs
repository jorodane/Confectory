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
        await p.Wait("editors.get('shared').helperSelected==='chief'&&!"+E("helper-panel")+".hidden");
        await p.Fill(E("helper-chat-input"),"private follow-up");
        await p.PointerClick(Tile("chief"));await p.Wait(E("helper-panel")+".hidden");
        await Command("assign-proposal",task:"assigned",target:obj,field:"Count",text:"Assigned object");
        await p.Wait(Tile("chief")+".querySelector('.worker-dot')!==null&&"+Inside("windows.get("+J(obj)+").titleElement.querySelector('[data-assigned-helper=chief]')!==null"));
        await FlowPointer(p,Inside("windows.get("+J(obj)+").titleElement.querySelector('[data-assigned-helper=chief] button')"),"document to supervisor");
        await p.Wait("document.activeElement==="+E("helper-chat-input")+"&&editors.get('shared').helperSelected==='chief'&&"+E("helper-chat-input")+".value==='private follow-up'");
        await p.Capture(Path.Combine(tools.Evidence,"location-chat.png"));
        await p.Fill(E("helper-chat-input"),"");
        await p.PointerClick(Tile("chief"));await p.Wait(E("helper-panel")+".hidden");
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
        That((await p.Eval("!$('helper-chat-input').value&&!$('helper-chat-history').textContent&&!$('helper-context').textContent&&!$('worker-before').textContent"))!.GetValue<bool>(),"Stale personal content in other project");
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
        await p.PointerClick(E("logs-toggle"));await p.Wait("editors.get('shared').chatUnread===0");
        string chat=Local("#chat-input");
        await p.Wait(Inside("$('shared-chat').open&&$('tab-chat').getAttribute('aria-pressed')==='true'"));
        await p.Fill(chat,"private unsent chat");
        await p.Eval(Inside("window.composer=$('chat-input');const files=new DataTransfer();files.items.add(new File(['private'], 'personal.txt'));$('chat-file').files=files.files;void 0"));
        await p.Capture(Path.Combine(tools.Evidence,"project-chat.png"));
        async Task Layout(string value)
        {
            await p.PointerClick(E("app-language"));
            await p.PointerClick("document.querySelector('#conversation-layout input[value="+value+"]')");
            await p.PointerClick("document.querySelector('#language-preferences button')");
        }
        async Task DragChat(string selector,int dx,int dy)
        {
            var point=await p.Eval(Inside("(()=>{const el=$('"+selector+"');"+"""
                const r=el.getBoundingClientRect(),f=frameElement.getBoundingClientRect();
                const x=r.x+r.width/2,y=r.y+r.height/2;
                if(!el.contains(document.elementFromPoint(x,y))||parent.document.elementFromPoint(f.x+x,f.y+y)!==frameElement)
                  throw Error('Covered drag handle '+el.id);
                return {x:f.x+x,y:f.y+y};
                """+"})()"));
            var x=point!["x"].D();var y=point["y"].D();
            await p.MouseContact(x,y,true);
            await p.MoveHeld(x+dx/2,y+dy/2);await p.MoveHeld(x+dx,y+dy);await p.MouseContact(x+dx,y+dy,false);
        }
        const string bar="$('conversation-bar')";
        const string intact="composer===$('chat-input')&&composer.value==='private unsent chat'&&$('chat-file').files[0].name==='personal.txt'";
        await Layout("split");
        await p.Wait(Inside(bar+".offsetWidth===320&&$('chat-grip').getAttribute('aria-orientation')==='vertical'"));
        await DragChat("chat-grip",-86,0);
        await p.Wait(Inside(bar+".offsetWidth===406&&$('workspace').getBoundingClientRect().right<="+bar+".getBoundingClientRect().left+1&&"+intact));
        await p.Wait(Inside("$('finder').getBoundingClientRect().right<=$('workspace-surface').getBoundingClientRect().left+1"));
        await FlowPointer(p,Inside(secondField+".input"),"edit next to split chat");
        await p.Wait(Inside("document.activeElement==="+secondField+".input&&"+intact));
        await p.Capture(Path.Combine(tools.Evidence,"project-split.png"));
        await FlowPointer(p,Local("#chat-window"),"detach chat");
        await p.Wait(Inside("document.activeElement===composer&&"+intact+"&&"+bar+".offsetWidth===460"));
        await DragChat("chat-window-head",-230,60);await DragChat("chat-resize",44,32);
        await p.Wait(Inside(bar+".offsetLeft===innerWidth-714&&"+bar+".offsetWidth===504&&"+bar+".offsetHeight===472&&"+intact));
        await p.Capture(Path.Combine(tools.Evidence,"project-floating.png"));
        await FlowPointer(p,chat,"floating composer");await p.Escape();
        await p.Wait("document.activeElement===$('logs-toggle')&&"+Inside(bar+".hidden"));
        await p.PointerClick(E("logs-toggle"));
        await p.Wait(Inside(bar+".dataset.place==='window'&&"+bar+".offsetWidth===504&&"+intact));
        await FlowPointer(p,Local("#tab-logs"),"project log");
        await p.Wait("!$('logs').hidden&&!$('job-list').childElementCount&&"+Inside("$('shared-chat').hidden&&!$('chat-input').getClientRects().length"));
        await peer.Fill(E("chat-input"),"message during logs");await peer.Eval(E("chat-input")+".focus()");await peer.Enter();
        await p.Wait("editors.get('shared').chatUnread===1&&"+Inside("$('tab-chat').textContent.includes('1')"));
        await p.Capture(Path.Combine(tools.Evidence,"project-log.png"));
        await p.PointerClick("document.querySelector('[data-editor=other]')");
        await p.Wait("selected==='other'&&!$('helper-chat-input').value&&!$('helper-chat-history').textContent&&!$('worker-before').textContent&&!$('job-list').childElementCount");
        That((await p.Eval("editors.get('other').frame.contentWindow.eval(\"!$('chat-input').value&&!$('chat-file').files.length&&!$('chat-messages').textContent\")"))!.GetValue<bool>(),"Project exposed another composer or attachment");
        await p.PointerClick("document.querySelector('[data-editor=shared]')");
        await p.Wait("selected==='shared'&&!$('logs').hidden&&editors.get('shared').chatUnread===1");
        await p.Wait(Inside(bar+".dataset.place==='window'&&"+intact));
        await FlowPointer(p,Local("#chat-dock"),"dock with unread chat");
        await p.Wait("editors.get('shared').chatUnread===1&&!$('logs').hidden&&$('logs').offsetWidth===399&&"+
            Inside(bar+".offsetWidth===406&&document.activeElement===$('chat-window')"));
        await Layout("bottom");
        await p.Wait("editors.get('shared').chatUnread===1&&"+Inside(bar+".dataset.place==='bottom'&&"+intact));
        await FlowPointer(p,Local("#tab-chat"),"restore project chat");
        await p.Wait("$('logs').hidden&&editors.size===2&&editors.get('shared').chatUnread===0&&"+Inside("$('shared-chat').open&&composer===$('chat-input')&&composer.value==='private unsent chat'&&$('chat-file').files[0].name==='personal.txt'"));
        await FlowPointer(p,Local("#chat-grip"),"minimize");
        await p.Wait(Inside("$('shared-chat').hidden&&!$('conversation-bar').hidden"));
        await peer.Fill(E("chat-input"),"new while folded");await peer.Eval(E("chat-input")+".focus()");await peer.Enter();
        await p.Wait("editors.get('shared').chatUnread===1&&"+Inside("$('chat-preview').textContent.includes('new while folded')&&"+bar+".offsetHeight===72"));
        That((await p.Eval(Inside("!/unsent|personal.txt|keyboard submit|message during logs/.test($('chat-preview').textContent)")))!.GetValue<bool>(),"Private or older text in collapsed preview");
        await p.Capture(Path.Combine(tools.Evidence,"project-minimized.png"));
        await FlowPointer(p,Local("#chat-grip"),"restore");
        await p.Wait(Inside("!$('shared-chat').hidden&&composer.value==='private unsent chat'"));
        await p.Viewport(390,780);
        await p.Wait("editors.get('shared').chatUnread===0&&"+Inside(bar+".dataset.place==='summary'&&$('chat-preview').children.length===2&&$('chat-preview').textContent.includes('message during logs')&&$('chat-preview').textContent.includes('new while folded')"));
        await p.Capture(Path.Combine(tools.Evidence,"mobile-preview.png"));
        await FlowPointer(p,Local("#chat-preview"),"mobile preview");
        await p.Wait(Inside("$('conversation-bar').hasAttribute('data-sheet')&&$('shared-chat').open&&$('shared-chat').scrollWidth<=$('shared-chat').clientWidth+1&&document.documentElement.scrollWidth<=innerWidth"));
        await FlowPointer(p,chat,"mobile draft");
        await p.Wait(Inside("document.activeElement===composer&&composer.value==='private unsent chat'"));
        That((await p.Eval("Array.from($('helper-roster').children).every(tile=>tile.getBoundingClientRect().right<=$('participants-toggle').getBoundingClientRect().left)"))!.GetValue<bool>(),"Overlapping helper and participant controls");
        That((await p.Eval(Inside("Math.abs($('shared-chat').getBoundingClientRect().bottom-innerHeight)<2")))!.GetValue<bool>(),"Mobile composer inherited guest height");
        await p.Capture(Path.Combine(tools.Evidence,"project-narrow.png"));
        await FlowPointer(p,Local("#tab-logs"),"mobile logs");
        await p.Wait("!$('logs').hidden&&$('logs').hasAttribute('data-sheet')&&Math.abs($('logs').getBoundingClientRect().bottom-innerHeight)<2");
        await p.Capture(Path.Combine(tools.Evidence,"mobile-logs.png"));
        await FlowPointer(p,Local("#chat-grip"),"mobile dismiss");
        await p.Wait("$('logs').hidden&&document.activeElement===$('logs-toggle')&&"+Inside(bar+".dataset.place==='summary'"));
        await p.PointerClick(Tile("chief"));
        await p.Wait("document.activeElement===$('helper-chat-input')&&$('helper-chat-input').value==='chief unsent'");
        await p.PointerClick(E("logs-toggle"));
        await p.Wait("$('helper-panel').hidden&&!$('logs').hidden");
        await FlowPointer(p,Local("#tab-chat"),"mobile restore chat");
        await p.Wait(Inside("composer===$('chat-input')&&composer.value==='private unsent chat'&&$('chat-file').files[0].name==='personal.txt'"));
        await FlowPointer(p,chat,"mobile chat escape");
        await p.Escape();
        await p.Wait("document.activeElement===$('logs-toggle')&&"+Inside(bar+".dataset.place==='summary'"));
        await p.PointerClick(Tile("chief"));await p.Wait("document.activeElement===$('helper-chat-input')");
        await p.Escape();await p.Wait("$('helper-panel').hidden&&document.activeElement==="+Tile("chief")+"&&$('helper-profile-hover').hidden");
        await p.Viewport(1280,900);
        await p.PointerClick(Tile("chief"));await p.Wait("document.activeElement===$('helper-chat-input')");
        await FlowPointer(p,Local("#issue-toggle"),"return to editor from unpinned helper");
        await p.Wait("$('helper-panel').hidden&&"+Inside("$('issue-inbox').open"));
        await p.Escape();
        Console.WriteLine("DOCK 320 to 406, detached 460x440 moved and resized 504x472, closed, reopened, restored split, unread while folded, one and two line previews");
        Console.WriteLine("MOBILE sheet, grip, Escape, helper card focus return, same composer, attachment and separate helper draft");
        Console.WriteLine("CHAT two projects, same composer and file, real unread while viewing logs, collapse, narrow and private helper isolation");
        await p.Click(E("helper-toggle"));await p.Wait(E("helper-chat-input")+".value==='chief unsent'");await p.Click(Tile("layout"));await p.Wait(E("helper-chat-input")+".value==='other helper unsent'");
        That(Frames(store).Count==0&&Frames(otherStore).Count==0,"Conversation or presentation mutated project");Same(source,original);Same(other,otherOriginal);
        pass("Home workspace search distinguishes same-name pack objects and navigates a live Worker target without replacing its draft, compact Helper profile and distinct actual Worker status/semantic location hover, closed-target visibility and task/assignment badges, hover transition and dismissal, direct Enter/Shift/IME chat with unread response, per-Helper drafts, project-scoped peer unread across navigation, Logs-independent chat, AI-free workspace and confirmed data isolation");
    }
}
