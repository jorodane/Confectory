using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task AgentChat()
    {
        string agents=Path.Combine(tools.Root,"chat-agent-store"),config=agents+"-home.json";
        string dll=Path.GetFullPath(tools.Dll),digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))).ToLowerInvariant();
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string source=agents+"-source",store=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        var modes=new[]{"helper-chat"};
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Owned turn fixture",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}},
            agentConnections=new{store=agents,installations=modes.Select(mode=>new{id=mode,label="Owned "+mode,executable=dll,sha256=digest,fixtureMode=mode}).ToArray()}}));
        string obj=Id("Anchorone");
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
        const string mode="helper-chat",editor="editors.get('shared')",state=editor+".helperState";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Tile(string id)=>"document.querySelector("+J("[data-helper-id="+id+"]")+")";
        await Click("new");await Fill("id",mode);await Fill("label","Owned chat");
        await Fill("provider","Confectory.Agent.Codex::Connection");await Fill("method","local-cli");
        await Fill("field-executable",mode);await Fill("field-model","owned-protocol-fixture");await Fill("field-credentialReference","codex:managed");
        await Click("save");await p.Wait("agentSelected==="+J(mode)+"&&agentVersion===1&&!agentSending");
        await Click("approve-offline");await Click("check");await p.Wait("agentSaved()?.state==='fixture-protocol-verified'&&!agentSending",30);
        await Click("bind");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==="+J(mode)+"&&!b.chatFixture)&&!agentSending");
        That((await p.Eval("request('/home/supervision/open',{id:'shared'}).then(()=>false,()=>true)"))!.GetValue<bool>(),"Profile binding bypassed fixture authentication");
        await Click("auth-approve");await Click("auth-begin");await p.Wait("agentAuthentication()?.state==='pending-fixture'&&!agentSending");
        await Click("device-approve");await Click("auth-complete");await p.Wait("agentAuthentication()?.state==='authenticated-fixture'&&agentSnapshot.bindings.some(b=>b.chatFixture)&&!agentSending");
        That((await Post("scope/grant",new{project="shared",id=mode,version=1,@object=obj,field="Count",read=true,draft=true,approve=true}))["status"].I()!=200,"Chat gained scalar authority");
        await Click("toggle");await p.Click(E("helper-toggle"));await p.Click(E("helper-start"));
        await p.Wait(state+"?.state==='ready'&&"+state+".provider==='codex-stdio-fixture'",120);
        That((await p.Eval("request('/home/supervision/command',{id:'shared',action:'talk',actor:'missing',text:'test',expectedSequence:"+state+".sequence}).then(()=>false,()=>true)"))!.GetValue<bool>(),"Unknown Helper dispatched");
        await p.Eval(E("helper-diagnostics")+".open=true");
        foreach(var (name,value) in new[]{("action","recruit"),("actor","chief"),("team","layout"),("text","careful"),("extra","layout"),("epoch","1")})await p.Fill(E("helper-"+name),value);
        await p.Click(E("helper-send"));await p.Wait(Tile("layout")+"!==null&&"+state+".pending===null");
        async Task Select(string name)
        {
            await p.Click(Tile(name));
            await p.Wait(editor+".helperSelected==="+J(name)+"&&"+editor+".helperContexts.has("+J(name)+")&&!"+editor+".helperSending&&"+state+".pending===null");
        }
        async Task Send(string text)
        {
            await p.Fill(E("helper-chat-input"),text);
            await p.Wait("!"+E("helper-chat-send")+".disabled");
            await p.Click(E("helper-chat-send"));
        }
        async Task Reply(string helper,string text)
        {
            await Send(text);
            await p.Wait("!"+editor+".helperSending",30);
            await p.Wait(state+".pending===null");
            That((await p.Eval(E("helper-chat-history")+".textContent.includes("+J("Codex fixture / "+helper+" / "+text)+")&&"+E("helper-chat-input")+".value===''"))!.GetValue<bool>(),
                "Chat delivery failed "+(await p.Eval(E("helper-chat-status")+".textContent")).S());
        }
        await Select("layout");await Reply("layout","선택한 Helper");await Reply("layout","second");
        await Select("chief");That(!(await p.Eval(E("helper-chat-history")+".textContent.includes('second')"))!.GetValue<bool>(),"Peer history leaked");
        await Reply("chief","chief turn");
        int before=(await p.Eval(state+".sequence")).I();
        await Send("ui-hold");await p.Wait(state+".chatTurn?.state==='responding'&&!"+E("helper-chat-cancel")+".hidden",25);
        var stale=await p.Eval(state+".chatTurn");
        await p.Click(E("helper-chat-cancel"));
        await p.Wait("!"+editor+".helperSending&&!"+state+".chatTurn&&"+E("helper-chat-status")+".textContent.includes('중단')");
        That((await p.Eval(state+".sequence==="+before+"&&"+E("helper-chat-input")+".value==='ui-hold'&&!"+E("helper-chat-history")+".textContent.includes('ui-hold')"))!.GetValue<bool>(),"Cancelled chat published");
        await Reply("chief","after stop");
        await Send("ui-hold");await p.Wait(state+".chatTurn?.state==='responding'",25);
        That((await Post("turn/cancel",new{project="shared",scope=stale!["scope"].S(),turn=stale["turn"].S()}))["status"].I()==409,"Stale stop accepted");
        That((await Post("auth/revoke",new{id=mode,version=1}))["status"].I()==200,"Revoke failed");
        await p.Wait("!"+editor+".helperSending&&!"+state+".chatTurn");
        await p.Wait(state+".provider==='codex-stdio-fixture'&&!"+state+".chatReady");
        await Send("after revoke");await p.Wait("!"+editor+".helperSending&&"+E("helper-chat-status")+".textContent.includes('만료')");
        That((await p.Eval(state+".sequence==="+(before+1)+"&&"+E("helper-chat-input")+".value==='after revoke'"))!.GetValue<bool>(),"Revoked chat delivered or draft lost");
        Same(source,original);That(Frames(store).Count==0,"Chat changed project");
        pass("Project Home to native Codex stdio adapter with owned peer only, selected Helper isolation, repeated Send, scoped stop, retry, stale stop and revoke, no scalar scope or project changes");
    }
}
