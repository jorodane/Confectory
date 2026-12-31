using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task AgentTurns()
    {
        string agents=Path.Combine(tools.Root,"turn-agent-store"),config=agents+"-home.json";
        string dll=Path.GetFullPath(tools.Dll),digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))).ToLowerInvariant();
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string source=agents+"-source",store=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        var modes=new[]{"ready","turn-denied-target","turn-denied-tool","turn-invalid-draft","turn-slow","turn-hang"};
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Owned turn fixture",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}},
            agentConnections=new{store=agents,installations=modes.Select(mode=>new{id=mode,label="Owned "+mode,executable=dll,sha256=digest,fixtureMode=mode}).ToArray()}}));
        string obj=Id("Anchorone"),other=Id("Anchortwo"),field=Page.State(obj,"Count"),otherField=Page.State(other,"Count");
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        await using var host=await StartHome(config);
        await host.ParticipantReply("owner shared "+secret,true);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
        await p.Click("document.querySelector('#agent-toggle')");await p.Wait("agentSnapshot!==null");await p.Eval("document.querySelector('#agent-auth-panel').open=true");
        async Task Click(string name)=>await p.Click("document.querySelector('#agent-"+name+"')");
        async Task Fill(string name,string value)=>await p.Fill("document.querySelector('#agent-"+name+"')",value);
        async Task<JsonNode> Post(string route,object body)
        {
            return (await p.Eval("(async()=>{const r=await fetch('/home/agents/"+route+"',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(body))+"});return {status:r.status,body:await r.json().catch(()=>null)}})()"))!;
        }
        object Use(string scope,bool draft,string? target=null)=>new{project="shared",scope,@object=target??obj,field="Count",draft};
        async Task<string> Grant(string id,bool draft)
        {
            var response=await Post("scope/grant",new{project="shared",id,version=1,@object=obj,field="Count",read=true,draft,approve=true});
            That(response["status"].I()==200,"Owned scope grant failed");await Click("refresh");await p.Wait("agentScope()?.draft==="+(draft?"true":"false"));
            return response["body"]!["scope"].S();
        }
        async Task<string> Profile(string mode,bool draft)
        {
            await Click("new");await Fill("id",mode);await Fill("label","Owned "+mode);
            await Fill("provider","Confectory.Agent.Codex::Connection");await Fill("method","local-cli");await Fill("field-executable",mode);
            await Click("save");await p.Wait("agentSelected==="+J(mode)+"&&agentVersion===1&&!agentSending");
            await Click("approve-offline");await Click("check");await p.Wait("agentSaved()?.state==='fixture-protocol-verified'&&!agentSending",30);
            await Click("auth-approve");await Click("auth-begin");await p.Wait("agentAuthentication()?.state==='pending-fixture'&&!agentSending");
            await Click("device-approve");await Click("auth-complete");await p.Wait("agentAuthentication()?.state==='authenticated-fixture'&&!agentSending");
            await Click("bind");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==="+J(mode)+")&&!agentSending");
            return await Grant(mode,draft);
        }
        async Task NoResult()
        {
            await p.Wait("agentTurnPending.size===0&&agentSnapshot.turns.length===0",30);
            That((await p.Eval("document.querySelector('#agent-error').textContent.length>0&&!document.querySelector('#agent-scope-result').textContent"))!.GetValue<bool>(),"Rejected or cancelled turn published a result");
        }
        async Task Start()
        {
            await Click("turn-draft");await p.Wait("agentSnapshot.turns.some(t=>t.project==='shared'&&t.state==='received-confirmed')",20);
        }
        await Fill("scope-object",obj);await Fill("scope-field","Count");
        await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
        int before=(await p.Eval(Inside(field+".saved.value"))).I();
        await p.Fill(Inside(field+".input"),"71");
        string key=await Profile("ready",false);
        That((await Post("turn/run",Use(key,true)))["status"].I()==409,"Read-only scope proposed");
        That((await Post("turn/run",Use(key,false,other)))["status"].I()==409,"Different target authorized");
        await p.Eval("(()=>{const send=window.fetch;window.turnPosts=[];window.fetch=(path,opt)=>{if(path.startsWith('/home/agents/')&&opt?.method==='POST')turnPosts.push(path);return send(path,opt)}})()");
        await Click("turn-read");await p.Wait("!agentTurnPending.size&&document.querySelector('#agent-scope-result').textContent.includes('completed-fixture')");
        var read=(await p.Eval("JSON.parse(document.querySelector('#agent-scope-result').textContent)"))!;
        That(read["calls"].I()==1&&read["basis"]!["before"].I()==before&&read["candidate"] is null,"Read turn disclosed draft or unexpected data");
        await Click("turn-read");
        await p.Wait("!agentTurnPending.size&&document.querySelector('#agent-scope-result').textContent.includes('completed-fixture')");
        That((await p.Eval("agentScope()?.scope==="+J(key)+"&&turnPosts.length===2&&turnPosts.every(p=>p==='/home/agents/turn/run')"))!.GetValue<bool>(),
            "Second in-scope read repeated authorization or replaced the grant");
        key=await Grant("ready",true);await Click("turn-draft");
        await p.Wait("!agentTurnPending.size&&document.querySelector('#agent-scope-result').textContent.includes('completed-fixture')");
        var draft=(await p.Eval("JSON.parse(document.querySelector('#agent-scope-result').textContent)"))!;
        That(draft["calls"].I()==2&&draft["candidate"].I()==before+1&&!draft["confirmed"]!.GetValue<bool>()&&Frames(store).Count==0,"Draft protocol turn committed or differed");
        That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==='71'")))!.GetValue<bool>(),"Turn lost local input");
        foreach(string mode in modes.Skip(1).Take(3))
        {
            key=await Profile(mode,true);
            var denied=await Post("turn/run",Use(key,true));
            That(denied["status"].I()==409&&denied["body"]?["basis"] is null&&denied["body"]?["candidate"] is null,"Disallowed fixture tool/draft response: "+mode+" status="+denied["status"].I());
        }
        key=await Profile("turn-slow",true);
        await Start();
        That((await Post("turn/run",Use(key,true)))["status"].I()==409,"Concurrent duplicate turn accepted");
        await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===71&&!"+field+".dirty"));
        await NoResult();
        That(Frames(store).Count==1&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Actual human Save was not isolated");
        // Unrelated confirmed edit must not cause a global-revision conflict.
        await p.Eval(Inside(Page.OpenAction(other)));await p.Wait(Inside("windows.has("+J(other)+")"));
        await p.Fill(Inside(otherField+".input"),"83");await Start();
        await p.Click(Inside(otherField+".save"));await p.Wait(Inside(otherField+".saved.value===83&&!"+otherField+".dirty"));
        await p.Wait("!agentTurnPending.size&&document.querySelector('#agent-scope-result').textContent.includes('completed-fixture')",30);
        That((await p.Eval("JSON.parse(document.querySelector('#agent-scope-result').textContent).candidate")).I()==72,"Disjoint confirmed Save invalidated exact scalar turn");
        // The same grant spans multiple sends. Replay the *actual* first
        // cancel envelope after the next send reaches the confirmed read.
        await p.Eval("(()=>{const original=window.fetch;window.cancels=[];window.fetch=(path,opt)=>{if(path==='/home/agents/turn/cancel')cancels.push(JSON.parse(opt.body));return original(path,opt)}})()");
        await Start();await Click("turn-cancel");await NoResult();
        await p.Wait("!agentSending&&cancels.length===1");
        That((await p.Eval("document.querySelector('#agent-error').textContent.includes('취소')"))!.GetValue<bool>(),"Missing cancellation reason");
        var firstCancel=(await p.Eval("cancels[0]"))!;
        await Start();
        That((await Post("turn/cancel",firstCancel))["status"].I()==409,"A delayed cancel interrupted a later turn under the same grant");
        await p.Wait("!agentTurnPending.size&&document.querySelector('#agent-scope-result').textContent.includes('completed-fixture')",30);
        That((await p.Eval("agentScope()?.scope==="+J(key)+"&&JSON.parse(document.querySelector('#agent-scope-result').textContent).candidate===72"))!.GetValue<bool>(),
            "Retry lost the active grant or produced an incorrect result");
        await Fill("provider","Confectory.Local::DeterministicFixture");
        That((await p.Eval("!agentScope()&&['turn-read','turn-draft','scope-read','scope-preview'].every(id=>document.querySelector('#agent-'+id).disabled)&&!document.querySelector('#agent-scope-result').textContent"))!.GetValue<bool>(),
            "Changed provider retained dispatch controls for the saved Codex grant");
        await Fill("provider","Confectory.Agent.Codex::Connection");
        await p.Wait("agentScope()?.scope==="+J(key)+"&&!document.querySelector('#agent-turn-draft').disabled");
        await Start();await Click("scope-revoke");await NoResult();
        That((await Post("turn/run",Use(key,true)))["status"].I()==409,"Revoked scope replayed");
        key=await Profile("turn-hang",true);await Start();await NoResult();
        That((await p.Eval("document.querySelector('#agent-error').textContent.includes('초과')&&!document.querySelector('#agent-turn-draft').disabled"))!.GetValue<bool>(),
            "Timeout not distinguished from cancellation or retry disabled");
        await Start();await Click("turn-cancel");await NoResult();
        // Two UI gestures and the deliberately replayed first request.
        That((await p.Eval("agentScope()?.scope==="+J(key)+"&&cancels.length===3&&JSON.stringify(cancels[0])===JSON.stringify(cancels[1])&&"+
            "cancels[2].scope===agentScope().scope&&cancels[0].turn&&cancels[2].turn&&cancels[0].turn!==cancels[2].turn"))!.GetValue<bool>(),
            "Timeout recovery replaced scope, reused a turn id or cancelled automatically");
        That(Frames(store).Count==2,"Fixture process made persistent changes");
        var invite=await host.ParticipantReply("invite shared Guest viewer",true);
        await using var guest=await browser.NewPage(host.Url+"project/shared/");
        await guest.Fill("document.querySelector('#token')",invite["invitation"].S());await guest.Click("document.querySelector('#join')");await guest.Wait("connected");
        That((await guest.Eval("(async()=>String((await fetch('/home/agents/turn/run',{method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:"+J(J(Use(key,true)))+"})).status))()")).S()=="401","Guest accessed scoped fixture turn");
        Same(source,original);
        pass("exact turn cancellation, delayed stop refused, provider switch and timeout recovery, owned protocol fixture turn read and typed draft tools with current exact scope, unauthorized tool/target/value refusal, no local draft disclosure, independent Save and same-target stale refusal, duplicate/cancel/revoke/timeout boundaries, no commit and guest denial");
    }
}
