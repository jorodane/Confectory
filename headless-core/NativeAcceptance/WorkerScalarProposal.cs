using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    static async Task OpenDiagnosticWorkerReview(Page p,string task,string condition="true")
    {
        await p.Fill("document.querySelector('#helper-task')",task);
        await OpenFreshReview(p,"worker-review-diagnostic",task,condition);
    }

    static async Task OpenFreshReview(Page p,string button,string task,string condition)
    {
        // Reopening a rejected task keeps its previous card visible during the
        // request. Approval belongs to the exact review instance shown.
        await p.Eval("void(window.previousWorkerReview=editors.get('shared').workerReview)");
        try
        {
            await p.Click("document.querySelector("+J("#"+button)+")");
            await p.Wait("editors.get('shared').workerReview!==window.previousWorkerReview&&"+
                "editors.get('shared').workerReview?.task==="+J(task)+"&&!document.querySelector('#worker-review').hidden&&("+condition+")");
        }
        finally{await p.Eval("delete window.previousWorkerReview");}
    }

    public async Task WorkerScalarProposal()
    {
        await tools.Probe("--prepare-workspace3d");
        string source=Path.Combine(tools.Root,"worker-scalar-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Worker proposal",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string State="editors.get('shared').helperState",Runtime=State+".runtime",obj=Id("Anchorone"),field=Page.State(obj,"Count");
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        string Task(string id)=>Runtime+".tasks.find(t=>t.task==="+J(id)+")";
        const string idea="Check the selected count before adjusting the curve";
        string view=Runtime+".augmentation";
        string planned=Runtime+".tasks.find(t=>t.specification.goal==="+J(idea)+")";
        async Task PlanButton(Page p,string selector)
        {
            await p.Wait(State+".pending===null");
            int next=(await p.Eval(State+".sequence")).I()+1;
            await p.Click("document.querySelector("+J(selector)+")");
            await p.Wait(State+".sequence==="+next+"&&"+State+".pending===null");
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),"Plan action refused "+selector+" "+(await p.Eval(Runtime+".reason")).S());
        }
        async Task RefusedPlan(Page p,string action,string actor,string task="",string other="",string extra="",string text="Not authorized")
        {
            await p.Wait(State+".pending===null");
            int prior=(await p.Eval(State+".sequence")).I();
            var request=new{id="shared",action,actor,task,other,extra,expectedSequence=prior,text};
            await p.Eval("request('/home/supervision/command',"+J(request)+")");
            await p.Wait(State+".sequence==="+(prior+1)+"&&"+State+".pending===null");
            That(!(await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),"Unexpected plan authority for "+action);
        }
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");await p.Eval("document.querySelector('#helper-diagnostics').open=true");
            // A clean native sidecar compiles its approved local packs.
            // Wait for the observable terminal startup transition, with a
            // bounded cold-build budget (not a delay or a simulated ready).
            await p.Wait(State+"&&['ready','failed'].includes("+State+".state)",240);
            That((await p.Eval(State+".state==='ready'"))!.GetValue<bool>(),"Native Worker process not ready");return p;
        }
        async Task Command(Page p,string action,string task="",string target="",string property="",int epoch=1,string actor="chief",string other="",bool accepted=true,string group="")
        {
            await p.Wait(State+".state==='ready'&&"+State+".pending===null");
            int sequence=(await p.Eval(State+".sequence")).I()+1;
            foreach(var (name,value) in new[]{("action",action),("actor",actor),("other",other),("team","chief"),("task",task),("target",target),("field",property),("epoch",epoch.ToString(System.Globalization.CultureInfo.InvariantCulture)),("targets",group),("text","Propose one confirmed scalar change")})
                await p.Fill("document.querySelector('#helper-"+name+"')",value);
            await p.Click("document.querySelector('#helper-send')");
            if(action=="close"){await p.Wait(State+".state==='closed'");return;}
            await p.Wait(State+".sequence==="+sequence+"&&"+State+".pending===null",45);
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>()==accepted,"Native command result differs: "+action+" "+(await p.Eval(Runtime+".reason")).S());
        }
        async Task Complete(Page p,string task)
        {
            await Command(p,"assign-proposal",task,obj,"Count");
            await Command(p,"start",task);await Command(p,"release",task);
            for(int i=0;i<20;i++)
            {
                if((await p.Eval(Task(task)+".status==='awaiting-verification'"))!.GetValue<bool>())return;
                await Command(p,"refresh",task);
            }
            throw new TimeoutException("Worker did not produce actual scalar result");
        }
        async Task Group(Page p,string task)
        {
            await Command(p,"assign-group",task,group:obj+" | Count\n"+Id("Anchortwo")+" | Count");
            await Command(p,"start",task);await Command(p,"release",task);
            for(int i=0;i<20;i++)
            {
                if((await p.Eval(Task(task)+".status==='awaiting-verification'"))!.GetValue<bool>())return;
                await Command(p,"refresh",task);
            }
            throw new TimeoutException("Worker group result unavailable");
        }
        int after;
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            var invitation=await host.ParticipantReply("invite shared Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill("document.querySelector('#token')",invitation["invitation"].S());await peer.Click("document.querySelector('#join')");
            await peer.Wait("connected");await peer.Open(obj);
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            int before=(await p.Eval(Inside(field+".saved.value"))).I();after=before+1;
            await Complete(p,"scalar");
            // Real badge sources, not injected mock issue records.
            string badge="document.querySelector('#issue-count')",mailbox="document.querySelector('#issue-mailbox')";
            async Task Badge(int count,string? level=null,string? rgb=null)
            {
                string condition=badge+".textContent==="+J(count==0?"":count.ToString())+"&&"+badge+".hidden==="+(count==0?"true":"false")+
                    "&&"+mailbox+".dataset.mailbox==="+J(count==0?"empty":"filled")+
                    "&&"+mailbox+".textContent==="+J(count==0?"📭":"📬")+
                    (level is null?"&&!"+badge+".hasAttribute('data-severity')":"&&"+badge+".dataset.severity==="+J(level)+"&&getComputedStyle("+badge+").backgroundColor==="+J(rgb));
                await p.Wait(Inside(condition));
            }
            await Badge(1,"normal","rgb(255, 219, 163)");
            That((await p.Eval(Inside("(()=>{const buttons=[...document.querySelectorAll('#project-actions button:not([hidden])')],r=buttons[0].getBoundingClientRect();return buttons.length===3&&buttons.every(b=>{const rect=b.getBoundingClientRect();return rect.width===r.width&&rect.height===r.height&&rect.width===rect.height&&getComputedStyle(b).borderRadius==='50%'})})()")))!.GetValue<bool>(),"Mailbox not common circular project action");
            var failed=await p.Eval("(async()=>{const r=await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared',revision:9999,target:'portable',execute:false})});return await r.json()})()");
            string failedId=failed!["id"].S(),failedRow="document.querySelector("+J("[data-issue-job=\""+failedId+"\"]")+")";
            await Badge(2,"critical","rgb(255, 139, 149)");
            await p.Click(Inside("document.querySelector('#issue-toggle')"));await p.Wait(Inside(failedRow+"!==null"));
            await p.Click(Inside("[..."+failedRow+".querySelectorAll('button')].find(b=>b.textContent==='확인 처리')"));
            await Badge(1,"normal","rgb(255, 219, 163)");
            string badgeOther=Id("Anchortwo"),badgeField=Page.State(badgeOther,"Count");
            await p.Eval(Inside(Page.OpenAction(badgeOther)));await p.Wait(Inside("windows.has("+J(badgeOther)+")"));
            await peer.Open(badgeOther);await p.Fill(Inside(badgeField+".input"),"71");await peer.Input(badgeOther,"Count","72");await peer.Button(badgeOther,"Count");
            await p.Wait(Inside(badgeField+".incoming?.needsDecision===true"));
            // Resolved critical is retained in history but excluded from
            // the two unresolved high+normal incidents and palette.
            await Badge(2,"high","rgb(245, 185, 111)");
            await p.Fill(Inside("document.querySelector('#issue-filter')"),"resolved");await p.Wait(Inside(failedRow+"?.textContent.includes('확인됨')"));
            await Badge(2,"high","rgb(245, 185, 111)");
            await p.Fill(Inside("document.querySelector('#issue-filter')"),"all");
            await p.Click(Inside(badgeField+".deny"));await peer.Wait("!"+Page.State(badgeOther,"Count")+".pending");
            await Badge(1,"normal","rgb(255, 219, 163)");
            await p.Click(Inside(badgeField+".reset"));await peer.Button(badgeOther,"Count","초안 취소");
            That(Frames(store).Count==0,"Badge test committed a cancelled overlap or failed job");
            string actualWorker=(await p.Eval(Task("scalar")+".worker")).S();
            await p.Wait(Inside("officeSource().helpers.some(h=>h.workers.some(w=>w.id==="+J(actualWorker)+"&&w.targets.includes("+J(obj)+")))"));
            await p.Click(Inside("document.querySelector('#office-open')"));
            await p.Wait(Inside("document.querySelector('#office-host').dataset.officeStatus==='ready'"),45);
            await p.Fill(Inside("document.querySelector('#office-work-target')"),obj);
            await p.Wait(Inside("document.querySelector("+J("[data-office-observed-worker=\""+actualWorker+"\"]")+")!==null"));
            await p.Click(Inside("document.querySelector('[data-office-observed-worker="+J(actualWorker)+"]')"));
            await p.Wait(Inside("document.querySelector('.office-radial-name')?.textContent.includes("+J("Worker "+actualWorker[..12])+")"));
            await p.Click(Inside("document.querySelector('#office-work-open')"));
            await p.Wait(Inside("document.querySelector('#office-host').hidden&&windows.has("+J(obj)+")"));
            await p.Eval(Inside("document.querySelector('#issue-inbox').open=true"));
            await p.Wait(Inside("document.querySelector('[data-issue-task=scalar]')!==null"));
            await p.Click(Inside("document.querySelector('[data-issue-task=scalar] button')"));
            await p.Wait("editors.get('shared').workerReview?.task==='scalar'&&!document.querySelector('#worker-review').hidden");
            That((await peer.Eval("document.querySelectorAll('[data-issue-task]').length===0"))!.GetValue<bool>(),"Worker owner inbox exposed to guest");
            That((await p.Eval("document.querySelector('#worker-review-title').textContent.includes('Anchorone / Count')&&"+
                "document.querySelector('#worker-before').textContent.endsWith("+J(before.ToString())+")&&document.querySelector('#worker-after').textContent.endsWith("+J(after.ToString())+")"))!.GetValue<bool>(),"Worker review lacks actual friendly field and before/after");
            That(Frames(store).Count==0,"Worker result wrote project before review");
            var premature=await p.Eval("(async()=>String((await fetch('/home/supervision/command',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared',action:'verify-proposal',expectedSequence:"+State+".sequence,actor:'chief',task:'scalar',epoch:1})})).status))()");
            That(premature.S()=="409","Worker verified without confirmed delta");
            await p.Fill(Inside(field+".input"),"88");await p.Click("document.querySelector('#worker-approve')");
            await p.Wait("document.querySelector('#worker-review-status').textContent.includes('미저장 초안 보존')");
            That((await p.Eval(Inside(field+".input.value==='88'&&"+field+".dirty")) )!.GetValue<bool>(),"Review discarded existing owner draft");
            await p.Click(Inside(field+".reset"));
            await peer.Input(obj,"Count","77");await peer.Close(obj);
            await peer.Eval("(()=>{window.workerNotices=[];const original=window.fetch;window.fetch=async(path,options)=>{const response=await original(path,options);if(path.startsWith(apiBase+'/api/events')&&response.ok)response.clone().json().then(r=>workerNotices.push(...r.events));return response}})()");
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(obj)+").fields.get('Count').incoming?.needsDecision===true");
            That((await peer.Eval("workerNotices.filter(n=>n.kind==='proposal').every(n=>!('value' in n)&&!('before' in n)&&!('after' in n)&&!('workerReview' in n))"))!.GetValue<bool>(),"Worker preflight disclosed proposed content");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside("!"+field+".pending&&"+field+".dirty"));
            That(Frames(store).Count==0,"Peer rebuttal committed Worker proposal");
            await p.Click(Inside(field+".save"));
            await peer.Wait("documents.get("+J(obj)+").fields.get('Count').incoming?.needsDecision===true");
            await OpenDiagnosticWorkerReview(p,"scalar");
            int rejection=(await p.Eval(State+".sequence")).I()+1;
            await p.Click("document.querySelector('#worker-reject')");
            await p.Wait(State+".sequence==="+rejection+"&&"+State+".pending===null&&"+Runtime+".accepted");
            await p.Wait(Inside("!"+field+".pending&&"+field+".dirty"));
            That(Frames(store).Count==0,"Owner review rejection did not withdraw pending proposal");
            await p.Click(Inside(field+".reset"));await OpenDiagnosticWorkerReview(p,"scalar");
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(obj)+").fields.get('Count').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Inside(field+".saved.value==="+after+"&&!"+field+".pending"));
            var commit=Frames(store).Single().Commit;
            That(commit["WorkerOrigin"]?["Task"].S()=="scalar"&&commit["WorkerOrigin"]?["Helper"].S()=="chief"&&commit["Author"].S()=="owner","Confirmed provenance differs");
            await peer.Open(obj);
            That((await peer.Eval(field+".input.value==='77'&&"+field+".dirty"))!.GetValue<bool>(),"Peer approval lost local draft");
            await peer.Button(obj,"Count","초안 취소");await peer.Confirm(obj,"Count",after);
            await OpenDiagnosticWorkerReview(p,"scalar","editors.get('shared').workerReview.confirmedRevision===1");
            That((await p.Eval("editors.get('shared').workerReview.confirmedRevision===1&&!editors.get('shared').workerReview.current"))!.GetValue<bool>(),"Review receipt differs");
            await Command(p,"verify-proposal","scalar");
            That((await p.Eval(Task("scalar")+".status==='completed'"))!.GetValue<bool>(),"Actual receipt did not verify native Worker");
            await Badge(0);
            await Complete(p,"stale");await OpenDiagnosticWorkerReview(p,"stale");
            // Normal human Save remains direct, no Worker review.
            await p.Fill(Inside(field+".input"),"42");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===42"));
            That(Frames(store).Count==2&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Ordinary human Save gained Worker review provenance");
            await OpenDiagnosticWorkerReview(p,"stale","!editors.get('shared').workerReview.current");That((await p.Eval("!editors.get('shared').workerReview.current&&document.querySelector('#worker-approve').disabled"))!.GetValue<bool>(),"Stale Worker review still actionable");
            await Command(p,"augment-open",target:obj,property:"Count",actor:"foreman",accepted:false);
            await Command(p,"augment-open",target:obj,property:"Count");
            await Command(p,"augment-reroll");
            await p.Wait(view+".cards.length===3&&document.querySelectorAll('#augment-cards article').length===3");
            That((await p.Eval(view+".cards.every(c=>c.scope[0].metadata.Count===42&&c.eligibility==='current')&&"+view+".cards.flatMap(c=>c.changes).length===1&&"+view+".cards[1].changes[0].field==='Count'&&"+view+".cards[1].changes[0].value===43"))!.GetValue<bool>(),"Augment scope does not match confirmed selected field");
            int tasks=(await p.Eval(Runtime+".tasks.length")).I();
            string card=(await p.Eval(view+".cards[0].id")).S();
            await p.Click("document.querySelector('#augment-cards article button')");
            await p.Wait(Runtime+".tasks.length==="+(tasks+1)+"&&"+view+".selections===1");
            That((await p.Eval(Runtime+".tasks.some(t=>t.task.startsWith('augment-')&&t.status==='ready')"))!.GetValue<bool>(),"Card did not create actual native ready Task");
            await Command(p,"augment-select",other:card);
            That((await p.Eval(Runtime+".tasks.length==="+(tasks+1)))!.GetValue<bool>(),"Duplicate card created another task");
            await p.Click("document.querySelector('#augment-skip')");
            await p.Wait(view+".current===null&&"+view+".cards.length===0");
            await Command(p,"augment-reroll");
            string oldCard=(await p.Eval(view+".cards[0].id")).S();
            await p.Fill(Inside(field+".input"),"43");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===43"));
            await RefusedPlan(p,"augment-decision","chief",other:oldCard,extra:"reject");
            await Command(p,"augment-select",other:oldCard,accepted:false);
            That((await p.Eval(Runtime+".tasks.length==="+(tasks+1)+"&&"+view+".cards[0].eligibility==='stale-proposal'"))!.GetValue<bool>(),"Stale Augment selection became Task");
            That(Frames(store).Count==3&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Augment selection changed confirmed project");
            string second=Id("Anchortwo"),secondField=Page.State(second,"Count");
            await peer.Open(second);int secondBefore=(await peer.Eval(secondField+".saved.value")).I();
            await Group(p,"group");
            await p.Hover("document.querySelector('[data-helper-id=chief]')");
            await p.Hover("document.querySelector('#helper-profile-hover button[data-worker-task=group]')");
            await p.Wait("JSON.stringify([...document.querySelectorAll('.worker-hover-detail [data-worker-target-id]')].map(li=>[li.dataset.workerTargetId,li.dataset.workerTargetField]))==="+J(J(new[]{new[]{obj,"Count"},new[]{second,"Count"}})));
            That((await peer.Eval("!helperAssignments.size&&!issueWorker.length"))!.GetValue<bool>(),"Helper targets left the owner workspace");
            await p.PointerClick("document.querySelector('[data-worker-review=group]')");
            await p.Wait("editors.get('shared').workerReview?.task==='group'&&!document.querySelector('#worker-review').hidden");
            await p.Wait("document.querySelectorAll('#worker-group-review input').length===2");
            await p.Eval(Inside(Page.OpenAction(second)));await p.Wait(Inside("windows.has("+J(second)+")"));
            await p.Fill(Inside(secondField+".input"),"92");
            await p.Click("document.querySelector('#worker-approve')");
            await p.Wait("document.querySelector('#worker-review-status').textContent.includes('미저장 초안')");
            That((await p.Eval(Inside(secondField+".dirty&&"+secondField+".input.value==='92'")) )!.GetValue<bool>()&&Frames(store).Count==3,"Group review lost owner secondary draft");
            await p.Click(Inside(secondField+".reset"));
            await peer.Input(second,"Count","91");await peer.Close(second);
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(second)+").fields.get('Count').incoming?.needsDecision===true");
            await peer.Wait("workerNotices.some(n=>n.kind==='proposal'&&n.group&&n.affected.length===2&&n.affected.every(t=>Object.keys(t).sort().join(',')==='field,id,version'))");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside("workerGroup===null"));That(Frames(store).Count==3,"Rejected group partially committed");
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(second)+").fields.get('Count').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Inside("workerGroup===null&&"+field+".saved.value===44&&"+secondField+".saved.value==="+(secondBefore+1)));
            var grouped=Frames(store).Last().Commit;
            That(Frames(store).Count==4&&grouped["Changes"]!.AsArray().Count==2&&grouped["WorkerOrigin"]?["Task"].S()=="group","Worker group not one typed commit");
            await Command(p,"verify-proposal","group");
            await peer.Open(second);That((await peer.Eval(secondField+".dirty&&"+secondField+".input.value==='91'"))!.GetValue<bool>(),"Group approval lost peer draft");
            await peer.Button(second,"Count","초안 취소");
            await Group(p,"partial");await OpenDiagnosticWorkerReview(p,"partial");
            await p.Click("document.querySelectorAll('#worker-group-review input')[1]");
            await p.Click("document.querySelector('#worker-approve')");
            await p.Wait(Inside("workerGroup===null&&"+field+".saved.value===45"));
            That(Frames(store).Count==5&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&
                (await p.Eval(Inside(secondField+".saved.value==="+(secondBefore+1))))!.GetValue<bool>(),"Partial selection changed omitted field");
            await OpenDiagnosticWorkerReview(p,"partial","editors.get('shared').workerReview.confirmedRevision===5");
            That((await p.Eval("!editors.get('shared').workerReview.complete&&document.querySelector('#worker-review-status').textContent.includes('일부 채택')"))!.GetValue<bool>(),"Partial falsely marked complete");
            var partialVerify=await p.Eval("(async()=>String((await fetch('/home/supervision/command',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'shared',action:'verify-proposal',expectedSequence:"+State+".sequence,actor:'chief',task:'partial',epoch:1})})).status))()");
            That(partialVerify.S()=="409","Partial verified full Worker completion");
            // Plan directly from an open editor without entering raw IDs or
            // using the diagnostics form. A parked field value stays private.
            await p.Eval("document.querySelector('#helper-diagnostics').open=false");
            await p.Fill(Inside(field+".input"),"897");
            string scope=J(new[]{obj,"Count"});
            await p.Wait("[...document.querySelector('#augment-scope').options].some(o=>o.value==="+J(scope)+")");
            await p.Fill("document.querySelector('#augment-scope')",scope);
            await PlanButton(p,"#augment-open");
            await RefusedPlan(p,"augment-exact","foreman");
            await PlanButton(p,"#augment-exact");
            await p.Wait("document.querySelector('#augment-capture').textContent.includes('Count = 45')");
            var item=await p.Eval(Runtime+".exactItem");
            That(item?["id"].S()==obj&&item["metadata"]!.AsObject().Count==1&&item["metadata"]?["Count"].I()==45&&
                item["state"].S()=="clean"&&item["revision"].I()==(await p.Eval(Inside(field+".saved.version"))).I(),
                "ExactlyYogi did not capture the sole confirmed field");
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==='897'")))!.GetValue<bool>(),"Capture touched the local draft");
            await p.Fill("document.querySelector('#augment-direction')","look at scale");
            await PlanButton(p,"#augment-reroll");
            await p.Wait(view+".cards.length===3&&"+view+".cards.every(c=>c.summary.includes('look at scale')&&c.scope[0].metadata.Count===45)");
            string batch=(await p.Eval(view+".current")).S();
            int calls=(await p.Eval(Runtime+".counts.open")).I();
            await RefusedPlan(p,"augment-custom","foreman");
            string firstCard=(await p.Eval(view+".cards[0].id")).S(),secondCard=(await p.Eval(view+".cards[1].id")).S(),
                thirdCard=(await p.Eval(view+".cards[2].id")).S();
            string Row(string id)=>"[data-augment-card="+id+"]";
            async Task Note(string id,string reason)=>await p.Fill("document.querySelector('"+Row(id)+" [data-decision-reason]')",reason);
            int decisions=(await p.Eval(view+".decisions[0].number")).I();
            await RefusedPlan(p,"augment-decision","foreman",other:firstCard,extra:"hold");
            await RefusedPlan(p,"augment-decision","chief",other:firstCard,extra:"hold",text:" ");
            await RefusedPlan(p,"augment-decision","chief",task:firstCard,other:firstCard,extra:"replace");
            await RefusedPlan(p,"augment-decision","chief",task:oldCard,other:firstCard,extra:"replace");
            That((await p.Eval(view+".decisions[0].number")).I()==decisions,"Refused command wrote a decision");
            await Note(firstCard,"Wait for balance data");
            await PlanButton(p,Row(firstCard)+" [data-decide=hold]");
            await p.Wait(view+".decisions[0].kind==='hold'&&"+view+".cards[0].disposition==='hold'");
            await Note(secondCard,"Outside the current direction");
            await PlanButton(p,Row(secondCard)+" [data-decide=reject]");
            await RefusedPlan(p,"augment-select","chief",other:secondCard);
            await Note(firstCard,"Try the narrower approach");
            await p.Fill("document.querySelector('"+Row(firstCard)+" select')",thirdCard);
            await PlanButton(p,Row(firstCard)+" [data-decide=replace]");
            await RefusedPlan(p,"augment-select","chief",other:firstCard);
            await p.Wait(view+".decisions[0].replacement==="+view+".cards[2].title&&"+view+".decisions[0].kind==='replace'");
            That((await p.Eval(view+".selections===1&&"+view+".activeImplementedTags.length===0&&"+view+".cards[2].assigned===false"))!.GetValue<bool>(),
                "Direction/replacement fabricated a Task or a tag");
            await p.Fill("document.querySelector('#augment-idea')",idea);
            await PlanButton(p,"#augment-add");
            await p.Wait(view+".custom.length===1&&"+view+".current==="+J(batch)+"&&!document.querySelector('#augment-idea').value");
            await PlanButton(p,"#augment-skip");
            await p.Wait(view+".current===null&&"+view+".cards.length===0&&"+view+".custom.length===1");
            await Note((await p.Eval(view+".custom[0].id")).S(),"Keep the smaller scope");
            await PlanButton(p,"#augment-custom article button");
            await p.Wait(view+".decisions[0].reason==='Keep the smaller scope'&&"+view+".activeImplementedTags.length===0");
            await RefusedPlan(p,"augment-decision","chief",other:(await p.Eval(view+".custom[0].id")).S(),extra:"reject");
            await p.Wait(planned+"?.status==='ready'&&"+planned+".specification.semanticTargets[0].metadata.Count===45");
            string plan=(await p.Eval(planned+".task")).S();
            var selection=(await p.Eval(planned+".specification.augment")).S();
            await RefusedPlan(p,"augment-archive","foreman",other:(await p.Eval(view+".custom[0].id")).S());
            await RefusedPlan(p,"augment-cancel","foreman",plan,selection);
            await RefusedPlan(p,"augment-cancel","chief",plan,"wrong-selection");
            That((await p.Eval(planned+".status==='ready'&&"+view+".custom.length===1"))!.GetValue<bool>(),
                "Invalid cancellation or archive altered a selection");
            await PlanButton(p,"#augment-custom [data-archive-idea]");
            await p.Wait(view+".custom.length===0&&"+planned+".status==='ready'");
            await p.Click(Inside("[...windows.get("+J(obj)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            await p.Wait(Inside("!windows.has("+J(obj)+")"));
            await p.Click("document.querySelector('[data-augment-task="+plan+"] [data-plan-field=Count]')");
            await p.Wait(Inside(field+"?.dirty&&"+field+".input.value==='897'&&document.activeElement==="+field+".input"));
            await p.Click(Inside(field+".reset"));
            await p.Eval("document.querySelector('#helper-diagnostics').open=true");
            await Command(p,"start",plan,accepted:false);
            await Command(p,"cancel",plan,accepted:false);
            await p.Fill("document.querySelector('[data-withdraw-reason="+plan+"]')","No work needed after review");
            await PlanButton(p,"[data-augment-task="+plan+"] [data-cancel-plan]");
            await p.Wait(view+".decisions[0].kind==='withdraw'&&"+view+".activeImplementedTags.length===0");
            await p.Wait(planned+".status==='cancelled'&&!document.querySelector('[data-augment-task="+plan+"]')");
            That((await p.Eval(Runtime+".counts.open==="+calls+"&&"+view+".selections===2"))!.GetValue<bool>()&&Frames(store).Count==5,
                "Narrative plan opened a provider, lost its selection or committed project state");
            await Command(p,"close");Same(source,original);
            var checkpoint=await host.Checkpoint("checkpoint shared 5",true);
            That(checkpoint["revision"].I()==5&&Frames(store).Count==5,"Worker checkpoint altered original journal");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Wait("editors.get('shared').info.checkpointReplay?.status==='restored'");
            That((await p.Eval("editors.get('shared').info.checkpointReplay.prefixRevision===5&&editors.get('shared').info.checkpointReplay.validatedFrames>=3"))!.GetValue<bool>(),"Worker commits skipped original validation or prefix lost");
            That((await p.Eval(Task("scalar")+".status==='completed'&&"+Task("stale")+".status==='awaiting-verification'&&"+Task("group")+".status==='completed'&&"+Task("partial")+".status==='awaiting-verification'"))!.GetValue<bool>(),"Worker review lineage lost on restart");
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            That((await p.Eval(Inside("catalogEntries.get("+J(obj)+").responsibleHelper==='chief'&&"+field+".saved.value===45")) )!.GetValue<bool>(),"Worker origin or later human value lost on replay");
            await Command(p,"augment-open",target:obj,property:"Count");
            await p.Eval("document.querySelector('#augment-history').open=true");
            await p.Wait("document.querySelector('#augment-decisions').textContent.includes('No work needed after review')&&document.querySelector('#augment-tags').textContent.includes('없음')");
            string history=(await p.Eval("document.querySelector('#augment-decisions').textContent")).S();
            That(history.Contains("Wait for balance data")&&history.Contains("Outside the current direction")&&history.Contains("Try the narrower approach")&&
                history.Contains("Keep the smaller scope")&&!history.Contains("897"),"Missing decisions or private draft in reopened history");
            await PlanButton(p,"#augment-older");
            await p.Wait("document.querySelector('#augment-decisions').textContent.includes('look at scale')");
            await PlanButton(p,"#augment-latest");
            await p.Wait(view+".decisions[0].kind==='withdraw'");
            await Command(p,"augment-open",target:Id("Anchortwo"),property:"Count");
            That((await p.Eval(view+".decisions.length===0&&"+view+".cards.length===0"))!.GetValue<bool>(),"Decision history crossed object scopes");
            await Command(p,"augment-open",target:obj,property:"Count");
            That((await p.Eval(Runtime+".augmentation.selections===2&&"+Runtime+".augmentation.custom.length===0&&"+planned+".status==='cancelled'&&"+
                Runtime+".tasks.filter(t=>t.task.startsWith('augment-')&&t.status==='ready').length===1"))!.GetValue<bool>(),"Augment selection lineage lost on restart");
            // One supported typed change uses the same selected Task from
            // assignment through human review, scoped confirmation and verification.
            await PlanButton(p,"#augment-reroll");
            await p.Wait("document.querySelector('#augment-cards article:nth-child(2)').textContent.includes('45 → 46')");
            await PlanButton(p,"#augment-cards article:nth-child(2) button");
            string typed=(await p.Eval(Runtime+".tasks.find(t=>t.specification.augment&&t.specification.workerTarget).task")).S();
            string Action(string name)=>"[data-augment-task="+typed+"] [data-implementation="+name+"]";
            That((await p.Eval(Task(typed)+".status==='ready'&&"+view+".activeImplementedTags.length===0"))!.GetValue<bool>()&&Frames(store).Count==5,"Selection applied or tagged an idea");
            await PlanButton(p,Action("start"));await PlanButton(p,Action("release"));
            for(int attempt=0;attempt<20&&(await p.Eval(Task(typed)+".status")).S()=="running";attempt++)await PlanButton(p,Action("refresh"));
            await p.Wait(Task(typed)+".status==='awaiting-verification'");
            await Command(p,"verify",typed,accepted:false);
            var early=await p.Eval("(async()=>{try{await request('/home/supervision/command',{id:'shared',action:'verify-proposal',epoch:1,actor:'chief',task:"+J(typed)+",expectedSequence:"+State+".sequence});return false}catch{return true}})()");
            That(early!.GetValue<bool>()&&Frames(store).Count==5,"Unconfirmed proposal verified");
            await p.Click("document.querySelector("+J(Action("review"))+")");
            await p.Wait("editors.get('shared').workerReview?.task==="+J(typed)+"&&editors.get('shared').workerReview.current");
            await p.Click("document.querySelector('#worker-approve')");
            await p.Wait(Inside(field+".saved.value===46&&!"+field+".pending"));
            That(Frames(store).Count==6&&Frames(store).Last().Commit["WorkerOrigin"]?["Task"].S()==typed&&
                (await p.Eval(view+".activeImplementedTags.length===0&&"+Task(typed)+".status==='awaiting-verification'"))!.GetValue<bool>(),"Confirmation alone granted a tag");
            await Command(p,"verify-proposal",typed,actor:"foreman",accepted:false);
            await p.Click("document.querySelector("+J(Action("review"))+")");
            await p.Wait("editors.get('shared').workerReview?.confirmedRevision===6");
            await PlanButton(p,Action("verify-proposal"));
            await p.Wait(view+".activeImplementedTags.join(',')==='local,review'&&"+view+".decisions[0].kind==='implemented'&&"+view+".decisions[0].revision===6");
            await Command(p,"verify-proposal",typed);
            That((await p.Eval(view+".decisions.filter(d=>d.kind==='implemented').length===1&&"+Task(typed)+".status==='completed'"))!.GetValue<bool>(),"Duplicate verification event");
            await Command(p,"close");Same(source,original);
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            await Command(p,"augment-open",target:obj,property:"Count");
            await p.Wait(view+".activeRevision===6&&document.querySelector('#augment-tags').textContent.includes('local, review')&&document.querySelector('#augment-decisions').textContent.includes('확정 r6')");
            await Command(p,"augment-open",target:Id("Anchortwo"),property:"Count");
            That((await p.Eval(view+".activeImplementedTags.length===0&&"+view+".decisions.length===0"))!.GetValue<bool>(),"Foreign scope inherited tags");
            await Command(p,"augment-open",target:obj,property:"Count");
            await p.Fill(Inside(field+".input"),"47");
            That((await p.Eval(view+".activeRevision===6"))!.GetValue<bool>(),"Local draft mutated tags");
            await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===47"));
            await p.Wait(view+".activeImplementedTags.length===0&&document.querySelector('#augment-tags').textContent.includes('없음')&&"+view+".decisions[0].revision===6");
            await p.Fill(Inside(field+".input"),"46");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===46"));
            await Command(p,"augment-open",target:obj,property:"Count");
            That((await p.Eval(view+".activeImplementedTags.length===0&&"+view+".decisions[0].revision===6"))!.GetValue<bool>()&&Frames(store).Count==8,"Same value restored an obsolete tag or rewrote history");
            await Command(p,"close");Same(source,original);
        }
        pass("verified typed Augment history and live tag invalidation across restart, actual deterministic native Worker typed scalar proposal, friendly before/after, owner local draft protection, closed-peer target-only rebut/approval, exact confirmed provenance and receipt verification, stale review refusal, normal human Save, chief-only native Augment scoped direction/hold/reject/replace/withdraw history, restart pagination, no unverified tags and stale refusal, group atomic commit/partial selection, real unresolved severity badge and mailbox transitions, and restart");
    }
}
