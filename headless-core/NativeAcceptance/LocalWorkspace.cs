using static Check;

sealed partial class Scenarios
{
    public async Task LocalWorkspace()
    {
        string source=Path.Combine(tools.Root,"local-workspace"),store=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string obj=Id("Other"),fresh=Id("Anchortwo"),graph=Id("FirstBody"),child="node:group/tail";
        string Closed(string id,string field)=>"documents.get("+J(id)+")?.fields.get("+J(field)+")";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await Monitor(p);await Monitor(q);await Monitor(limited);
            await p.Open(obj);
            That(await Api(limited,"/api/read",new{id=obj})==403,"Hidden read allowed");
            await p.Save(obj,"Flag","true",true);
            await q.Wait("notices.some(n=>n.id==="+J(obj)+"&&n.field==='Flag'&&n.kind==='committed')");
            That((await q.Eval("documents.size===0&&recorded.some(r=>r.path==='/api/vote'&&r.body.approve)"))!.GetValue<bool>(),"Unopened authorized participant did not automatically pass");
            That((await limited.Eval("!notices.some(n=>n.id==="+J(obj)+")"))!.GetValue<bool>(),"Hidden object proposal/delta leaked");
            await q.Open(obj);await q.Confirm(obj,"Flag",true);
            int reads=(await q.Eval("recorded.filter(r=>r.path==='/api/read').length")).I();
            for(int i=0;i<3;i++){await q.Close(obj);await q.Open(obj);}
            That((await q.Eval("recorded.filter(r=>r.path==='/api/read').length")).I()==reads&&
                (await q.Eval("!recorded.some(r=>r.path==='/api/close'||r.path==='/api/open')"))!.GetValue<bool>(),"Panel lifecycle sent a server transition");
            int traffic=(await q.Eval("recorded.length")).I();
            await q.Input(obj,"Name","local only");await q.Close(obj);
            That((await q.Eval("recorded.length")).I()==traffic&&
                (await q.Eval("dirtyObjects.has("+J(obj)+")&&!windows.has("+J(obj)+")"))!.GetValue<bool>(),"Closed draft sent data or disappeared");
            await p.Save(obj,"Flag","false",false);
            await q.Wait(Closed(obj,"Flag")+".saved.value===false");
            That((await q.Eval(Closed(obj,"Name")+".input.value")).S()=="local only","Disjoint cached draft lost");
            var before=Snapshot(store);
            int submits=(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I();
            await p.Input(obj,"Name","peer name");await p.Button(obj,"Name");
            await q.Wait(Closed(obj,"Name")+".incoming?.needsDecision===true&&!windows.has("+J(obj)+")");
            await q.Eval("document.querySelector('#issue-inbox').open=true");
            await q.Wait("document.querySelector('[data-issue-proposal]')?.textContent.includes('Other / Name')&&issueObservation.awaiting.length===1");
            That((await q.Eval("issueObservation.awaiting[0].remainingMs>0&&issueObservation.awaiting[0].remainingMs<=25000&&!('value' in issueObservation.awaiting[0])"))!.GetValue<bool>(),"Issue deadline or target-only contract differs");
            await q.Click("[...document.querySelectorAll('#issue-active button')].find(b=>b.textContent==='반박')");
            await p.Wait("!"+Page.State(obj,"Name")+".pending");Same(store,before);
            await q.Wait("issueObservation.rebuttals.length===1&&document.querySelector('[data-issue-receipt]')!==null");
            await p.Eval("document.querySelector('#issue-inbox').open=true");await p.Wait("issueObservation.rebuttals.length===1");
            await limited.Eval("document.querySelector('#issue-inbox').open=true");await limited.Wait("document.querySelector('#issue-status').textContent.includes('현재 세션')");
            That((await limited.Eval("issueObservation.rebuttals.length===0&&issueObservation.awaiting.length===0"))!.GetValue<bool>(),"Unrelated scoped reader received incident");
            That((await q.Eval("document.querySelector('#issue-count').textContent===''&&"+Closed(obj,"Name")+".dirty"))!.GetValue<bool>(),"Rebuttal receipt counted as pending or lost draft");
            await q.Eval("document.querySelector('#issue-inbox').open=false");await p.Eval("document.querySelector('#issue-inbox').open=false");
            That((await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I()==submits,"Value submitted before closed-panel rebuttal");
            await p.Button(obj,"Name");await q.Wait(Closed(obj,"Name")+".incoming?.needsDecision===true");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");await p.Confirm(obj,"Name","peer name");
            await q.Wait(Closed(obj,"Name")+".saved.value==='peer name'&&"+Closed(obj,"Name")+".dirty");
            await q.Open(obj);That((await q.Eval(Page.State(obj,"Name")+".input.value")).S()=="local only","Consent discarded draft");
            await q.Close(obj);
            // Group removal reaches the closed descendant draft, even
            // though the server has never been told which panels exist.
            await p.Open(graph);await q.Open(graph);await q.Input(graph,child,"return; // local child");await q.Close(graph);
            before=Snapshot(store);
            await p.Input(graph,"group","false");await p.Button(graph,"group","복합 셀 삭제 저장");
            await q.Wait(Closed(graph,child)+".incoming?.needsDecision===true");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait("!"+Page.State(graph,"group")+".pending");Same(store,before);
            await q.Open(graph);await q.Button(graph,child,"초안 취소");await q.Close(graph);await p.Button(graph,"group","초안 취소");
            // An actual selected snapshot response is delayed after the
            // server read. Same-subject changes still vote and converge.
            await p.Eval("(()=>{const original=window.fetch;window.fetch=async(path,options)=>{const response=await original(path,options);if(path==='/api/read'&&JSON.parse(options.body).id==="+J(fresh)+"){window.heldRead=true;await new Promise(resolve=>window.releaseRead=resolve);window.fetch=original}return response}})()");
            // Opening now returns a promise. The response is deliberately
            // held until the other participant has saved on this target.
            await p.Eval("void "+Page.OpenAction(fresh));await p.Wait("window.heldRead===true");
            await q.Open(fresh);await q.Save(fresh,"Count","37",37);
            await p.Eval("window.releaseRead()");await p.Open(fresh);await p.Confirm(fresh,"Count",37);
            // Force the actual replay-floor rejection rather than pretend a
            // disconnected client is still a voter. Local dirty data stays.
            await q.Eval("(()=>{const original=window.fetch;window.fetch=async(path,options)=>{if(path.startsWith('/api/events')){window.fetch=original;return original('/api/events?after=-1',options)}return original(path,options)}})()");
            await q.Wait("!connected");await p.Save(obj,"Name","while offline","while offline");
            await q.Click("document.querySelector('#connect')");
            await q.Wait("connected&&!documents.get("+J(obj)+").reloading&&"+Closed(obj,"Name")+".saved.value==='while offline'");
            That((await q.Eval(Closed(obj,"Name")+".dirty&&"+Closed(obj,"Name")+".input.value==='local only'&&!windows.has("+J(obj)+")"))!.GetValue<bool>(),"Reconnect lost parked draft or base");
            await q.Open(obj);await q.Button(obj,"Name");await q.Wait(Page.State(obj,"Name")+".state.textContent.includes('stale_revision')");
            await q.Button(obj,"Name","초안 취소");await q.Confirm(obj,"Name","while offline");
            await TargetOnly(p);
            That((await q.Eval("recorded.filter(r=>r.path==='/api/vote').every(r=>Object.keys(r.body).every(k=>['proposal','id','field','version','approve'].includes(k)))"))!.GetValue<bool>(),"Client draft disclosure in votes");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(obj);await r.Confirm(obj,"Name","while offline");await r.Open(fresh);await r.Confirm(fresh,"Count",37);
        }
        Same(source+"-offline",original);
        pass("local workspace cache, zero panel open/close transitions, dirty-object then stable-target client voting including hidden panels and grouped descendants, stateless read race, permission and replay reconnect with parked draft");
    }
}
