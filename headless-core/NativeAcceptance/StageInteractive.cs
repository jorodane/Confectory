using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task StageInteractive()
    {
        string source=Path.Combine(tools.Root,"stage-interactive-native"),store=source+"-store",config=source+"-home.json";
        await StageFixture(source,true);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="stage",label="Stage interactive",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,interactiveStage=true}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=stage]').contentWindow.eval("+J(expression)+")";
        await using var p=await browser.NewPage("about:blank");await using var host=await StartHome(config);
        await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=stage]')");
        await p.Wait("editors.get('stage')?.ready===true&&!document.querySelector('#stage-run').hidden");
        async Task<string> Prepare(int revision)
        {
            await p.Click("document.querySelector('#stage-run')");
            await p.Wait("editors.get(selected).jobs.some(job=>job.kind==='stage'&&job.state==='awaiting-approval')");
            string id=(await p.Eval("editors.get(selected).jobs.find(job=>job.kind==='stage'&&job.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["interactiveStage"]!.GetValue<bool>()&&review["revision"].I()==revision,"Interactive mode absent from exact approval");
            var before=await p.Eval("(async()=>{const r=await fetch('/home/stage',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",action:'create',slot:'A',value:'1',expectedSequence:0})});return r.status})()");
            That(before.I()==409,"Stage control permitted before approval");
            await host.Command("approve "+id+" "+review["approval"].S());return id;
        }
        string id=await Prepare(0);
        string Job()=>"editors.get(selected).jobs.find(j=>j.id==="+J(id)+")";
        async Task Ready()
        {
            await p.Wait("['interactive','failed','cancelled'].includes("+Job()+".state)",120);
            var state=(await p.Eval(Job()))!;
            That(state["state"].S()=="interactive","Native Stage did not reach actual input-ready state: "+state["message"].S());
            await p.Wait(Job()+".runtime?.sequence===0");
        }
        await Ready();
        string State(string slot)=>Job()+".runtime.states.find(s=>s.slot==="+J(slot)+")";
        string Row(string slot)=>"document.querySelector('[data-stage-slot="+slot+"]')";
        int sequence=0;
        async Task Action(string slot,string action,string? value=null)
        {
            if(value is not null)await p.Fill(Row(slot)+".querySelector('[data-stage-value]')",value);
            await p.Click(Row(slot)+".querySelector('[data-stage-action="+action+"]')");
            sequence++;await p.Wait(Job()+".runtime.sequence==="+sequence+"&&"+Job()+".runtime.accepted&&!"+Job()+".runtimePending");
        }
        await Action("A","create","9223372036854775806");await Action("B","create","5");
        await Action("A","enter");await Action("B","enter");
        string old=(await p.Eval(State("A")+".epoch")).S();
        await Action("A","subscribe");await Action("A","poll");
        That((await p.Eval(State("A")+".subscribed&&"+State("A")+".observedValue===null"))!.GetValue<bool>(),"Native observer should start at current revision");
        await Action("A","write","9223372036854775807");
        That((await p.Eval(State("A")+".value==='9223372036854775807'&&"+State("B")+".value==='5'"))!.GetValue<bool>(),"Exact Stage integer or independent model lost");
        await Action("A","poll");
        That((await p.Eval(State("A")+".subscribed&&"+State("A")+".observedValue==='9223372036854775807'&&"+State("B")+".observedValue===null"))!.GetValue<bool>(),"Native subscription projection differs");
        await Action("A","advance","30");
        That((await p.Eval(State("A")+".fixedSteps===3&&"+State("B")+".fixedSteps===null"))!.GetValue<bool>(),"Native cadence differs");
        await Action("A","advance","1000");
        That((await p.Eval(State("A")+".fixedSteps===8"))!.GetValue<bool>(),"Native fixed catch-up is not bounded");
        await Action("A","transition-keep");
        That((await p.Eval(State("A")+".status==='active'&&"+State("B")+".status==='active'"))!.GetValue<bool>(),"Keep transition did not preserve both");
        await p.Eval("request('/home/stage',{job:"+J(id)+",action:'transition-stop',slot:'A',epoch:"+State("A")+".epoch,otherEpoch:'0',expectedSequence:"+sequence+"})");
        sequence++;await p.Wait(Job()+".runtime.sequence==="+sequence+"&&!"+Job()+".runtime.accepted&&"+Job()+".runtime.reason==='stale target epoch'");
        await Action("A","transition-stop");
        That((await p.Eval(State("A")+".status==='stopped'&&"+State("A")+".subscribed&&"+State("B")+".status==='active'"))!.GetValue<bool>(),"Stop transition or retained observer differs");
        var staleSequence=await p.Eval("(async()=>{const r=await fetch('/home/stage',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",action:'enter',slot:'A',epoch:"+State("A")+".epoch,expectedSequence:0})});return r.status})()");
        That(staleSequence.I()==409,"Old Stage command sequence was accepted");
        // Native epoch rejection, not UI-only disabling.
        await p.Eval("request('/home/stage',{job:"+J(id)+",action:'write',slot:'A',epoch:"+J(old)+",value:'1',expectedSequence:"+sequence+"})");
        sequence++;await p.Wait(Job()+".runtime.sequence==="+sequence+"&&!"+Job()+".runtime.accepted&&"+Job()+".runtime.reason==='stale epoch'");
        await Action("B","write","6");await Action("A","enter");
        That((await p.Eval(State("A")+".value==='9223372036854775807'&&"+State("A")+".epoch!=="+J(old)+"&&"+State("B")+".value==='6'"))!.GetValue<bool>(),"Stage preserved return or isolation failed");
        await Action("A","write","10");await Action("A","poll");
        That((await p.Eval(State("A")+".observedValue==='10'"))!.GetValue<bool>(),"Observer did not see returned model update");
        await Action("A","unsubscribe");
        That((await p.Eval("!"+State("A")+".subscribed&&"+State("A")+".observedValue===null&&"+State("A")+".value==='10'"))!.GetValue<bool>(),"Unsubscribe affected Stage-owned state");
        await Action("A","close");That((await p.Eval(State("A")+".status==='closed'&&"+State("B")+".status==='active'"))!.GetValue<bool>(),"Stage close affected independent instance");
        var denied=await p.Eval("(async()=>{const foreign="+Inside("token")+";return (await fetch('/home/stage',{method:'POST',headers:{Authorization:'Bearer '+foreign,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",action:'finish',slot:'',expectedSequence:0})})).status})()");
        That(denied.I()==401,"Project writer token controlled host runtime");
        // Ordinary editor Save remains independent of the running revision.
        await p.Eval(Inside("openObject("+J(Settings)+")"));await p.Wait(Inside("windows.has("+J(Settings)+")"));
        long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await p.Fill(Inside(Page.State(Settings,"Count")+".input"),"25");await p.Click(Inside(Page.State(Settings,"Count")+".save"));
        await p.Wait(Inside(Page.State(Settings,"Count")+".saved.value===25"));await p.Wait("editors.get(selected).info.revision===1");
        That((await p.Eval(Job()+".revision===0&&"+State("B")+".value==='6'"))!.GetValue<bool>(),"Live runtime was rebound to a later editor revision");
        if(host.Trace is { } trace)
        {
            string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+"/",StringComparison.Ordinal),"Ordinary Save restarted or reread runtime/project");
        }
        await p.Click("document.querySelector('#stage-finish')");await p.Wait(Job()+".state==='completed'",120);
        That((await p.Eval(Job()+".runtime.states.every(s=>s.status==='closed')"))!.GetValue<bool>(),"Stage Finish did not close all native slots");
        // A new explicitly approved session has no stale runtime handles.
        id=await Prepare(1);await Ready();await p.Wait(Job()+".runtime.states.every(s=>s.status==='closed')",120);
        await p.Click("document.querySelector('#stop')");await p.Wait(Job()+".state==='cancelled'",120);
        That(Frames(store).Count==1,"Runtime controls wrote the project journal");
        // An ordinary text Save can change the entry. The separate Stage
        // mode must still reject an approved but no longer exact adapter.
        string main=W("MainBody"),changed=StageInteractiveAdapter.Source.Replace("\r\n","\n")+"\n// changed adapter";
        await p.Eval(Inside("openObject("+J(main)+")"));await p.Wait(Inside("windows.has("+J(main)+")"));
        await p.Fill(Inside(Page.State(main,"body:common")+".input"),changed);
        await p.Click(Inside(Page.State(main,"body:common")+".save"));
        await p.Wait(Inside(Page.State(main,"body:common")+".saved.value==="+J(changed)));await p.Wait("editors.get(selected).info.revision===2");
        id=await Prepare(2);
        await p.Wait(Job()+".state==='failed'",120);
        That((await p.Eval(Job()+".message.includes('exact trusted adapter')&&!"+Job()+".runtime"))!.GetValue<bool>(),"Modified adapter entered interactive runtime");
        That(Frames(store).Count==2&&host.Results==1,"Refused runtime executed or mutated editor journal");
        Same(source,original);
        pass("actual browser native Stage interactive exact approval, typed two-slot owner lifecycle/stale epoch/isolation, exact wide value, native transitions/cadence/non-owning observer lifecycle, ephemeral runtime independent from confirmed Save, authority, graceful Finish/owned Stop and changed-adapter refusal");
    }
}
