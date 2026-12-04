using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task AgentAuthorization()
    {
        string agents=Path.Combine(tools.Root,"auth-agent-store"),config=agents+"-home.json";
        string dll=Path.GetFullPath(tools.Dll),digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))).ToLowerInvariant();
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string source=agents+"-source",store=source+"-store",second=agents+"-second",secondStore=second+"-store";
        await tools.Emit(source);await tools.Emit(second);
        var original=Snapshot(source);var secondOriginal=Snapshot(second);
        var(approval,_)=await tools.Inspect(source,store);var(secondApproval,_)=await tools.Inspect(second,secondStore);
        object Project(string id,string root,string journal,string approved)=>new{id,label=id,root,store=journal,projectFile=Path.Combine(root,"project.cproj"),approval=approved,collaborationOwnerHash=hash,localSupervision=true};
        File.WriteAllText(config,J(new{projects=new[]{Project("shared",source,store,approval),Project("other",second,secondStore,secondApproval)},
            agentConnections=new{store=agents,fixtureScopeSeconds=15,installations=new[]{new{id="ready",label="Owned protocol fixture",executable=dll,sha256=digest,fixtureMode="ready"}}}}));
        string obj=Id("Anchorone"),other=Id("Anchortwo"),field=Page.State(obj,"Count");
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);await host.ParticipantReply("owner other "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#agent-toggle')");await p.Wait("agentSnapshot!==null");
            await p.Eval("document.querySelector('#agent-auth-panel').open=true");
            return p;
        }
        async Task<JsonNode> Post(Page p,string route,object body)
        {
            return (await p.Eval("(async()=>{const r=await fetch('/home/agents/"+route+"',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(body))+"});return {status:r.status,body:await r.json().catch(()=>null)}})()"))!;
        }
        async Task Click(Page p,string name)=>await p.Click("document.querySelector('#agent-"+name+"')");
        async Task Fill(Page p,string name,string value)=>await p.Fill("document.querySelector('#agent-"+name+"')",value);
        async Task Auth(Page p)
        {
            await Click(p,"auth-approve");await Click(p,"auth-begin");await p.Wait("agentAuthentication()?.state==='pending-fixture'&&!agentSending");
            string challenge=(await p.Eval("agentAuthentication().challenge")).S();
            That((await Post(p,"auth/complete",new{id="cli",version=1,challenge="wrong",approve=true}))["status"].I()==409,"Forged challenge accepted");
            That((await Post(p,"auth/complete",new{id="cli",version=1,challenge,approve=false}))["status"].I()==409,"Missing device approval accepted");
            await Click(p,"device-approve");await Click(p,"auth-complete");await p.Wait("agentAuthentication()?.state==='authenticated-fixture'&&!agentSending");
        }
        object Scope(bool draft,bool approve,string project="shared",string? target=null)=>new{project,id="cli",version=1,@object=target??obj,field="Count",read=true,draft,approve};
        object Use(string scope,bool draft,string project="shared",string? target=null)=>new{project,scope,@object=target??obj,field="Count",draft};
        string key="";
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await Click(p,"new");await Fill(p,"id","cli");await Fill(p,"label","Fixture CLI");
            await Fill(p,"provider","Confectory.Agent.Codex::Connection");await Fill(p,"method","local-cli");await Fill(p,"field-executable","ready");
            await Click(p,"save");await p.Wait("agentSelected==='cli'&&agentVersion===1&&!agentSending");
            That((await Post(p,"auth/begin",new{id="cli",version=1,approve=true}))["status"].I()==409,"Unverified profile authorized");
            await Click(p,"approve-offline");await Click(p,"check");await p.Wait("agentSaved()?.state==='fixture-protocol-verified'&&!agentSending",30);
            await Auth(p);
            That((await Post(p,"auth/begin",new{id="cli",version=1,approve=false}))["body"]?["state"].S()=="authenticated-fixture","Previously authorized global session prompted again");
            That((await Post(p,"scope/grant",Scope(true,true)))["status"].I()==409,"Unbound admitted project accepted scope");
            That((await Post(p,"scope/grant",Scope(true,true,"missing")))["status"].I()==403,"Unadmitted project accepted scope");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            That((await Post(p,"scope/grant",Scope(true,true)))["status"].I()==409,"Authentication silently granted project access");
            await Click(p,"bind");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==='cli')&&!agentSending");
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside("windows.has("+J(obj)+")"));
            int before=(await p.Eval(Inside(field+".saved.value"))).I();
            await p.Fill(Inside(field+".input"),"71");
            await Fill(p,"scope-object",obj);await Fill(p,"scope-field","Count");
            That((await Post(p,"scope/grant",Scope(false,false)))["status"].I()==409,"Unapproved read accepted");
            await Click(p,"scope-approve");await Click(p,"scope-grant");await p.Wait("agentScope()?.read&&!agentScope().draft&&!agentSending");
            key=(await p.Eval("agentScope().scope")).S();
            var repeated=await Post(p,"scope/grant",Scope(false,false));
            That(repeated["status"].I()==200&&repeated["body"]!["scope"].S()==key,"Exact authorized scope required repeated consent");
            That((await Post(p,"scope/use",Use(key,true)))["status"].I()==409,"Read scope permitted candidate");
            That((await Post(p,"scope/use",Use(key,false,target:other)))["status"].I()==409,"Different object leaked");
            That((await Post(p,"scope/use",Use(key,false,"other")))["status"].I()==409,"Cross project access");
            await Click(p,"scope-read");await p.Wait("document.querySelector('#agent-scope-result').textContent.includes('basis')&&!agentSending");
            That((await p.Eval("JSON.parse(document.querySelector('#agent-scope-result').textContent).basis.before")).I()==before,"Read disclosed unconfirmed draft");
            That((await Post(p,"scope/grant",Scope(true,false)))["status"].I()==409,"Privilege expanded without consent");
            await Click(p,"scope-draft");await Click(p,"scope-approve");await Click(p,"scope-grant");await p.Wait("agentScope()?.draft&&!agentSending");
            string old=key;key=(await p.Eval("agentScope().scope")).S();
            That(old!=key&&(await Post(p,"scope/use",Use(old,false)))["status"].I()==409,"Superseded scope retained");
            await Click(p,"scope-preview");await p.Wait("document.querySelector('#agent-scope-result').textContent.includes('candidate')&&!agentSending");
            That((await p.Eval("JSON.parse(document.querySelector('#agent-scope-result').textContent).candidate")).I()==before+1&&Frames(store).Count==0,"Preview was wrong or wrote project");
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==='71'")))!.GetValue<bool>(),"Preview lost owner input");
            await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===71&&!"+field+".dirty"));
            That(Frames(store).Count==1&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Ordinary owner Save gained review");
            var latest=await Post(p,"scope/use",Use(key,true));
            That(latest["status"].I()==200&&latest["body"]!["basis"]!["before"].I()==71&&latest["body"]!["candidate"].I()==72,"Current scope failed to observe confirmed update");
            var invite=await host.ParticipantReply("invite shared Guest viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/shared/");
            await guest.Fill("document.querySelector('#token')",invite["invitation"].S());await guest.Click("document.querySelector('#join')");await guest.Wait("connected");
            That((await guest.Eval("(async()=>String((await fetch('/home/agents/catalog',{headers:{Authorization:'Bearer '+token}})).status))()")).S()=="401","Guest read private auth");
            await p.Click("document.querySelector('#home-button')");await p.Click("document.querySelector('#project-list [data-open-project=other]')");await p.Wait("editors.get('other')?.ready===true");
            That((await Post(p,"scope/use",Use(key,false,"other")))["status"].I()==409,"Opened second project reused scope");
            await p.Wait("selected==='other'");await Click(p,"bind");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='other')&&!agentSending");
            var secondGrant=await Post(p,"scope/grant",Scope(false,true,"other"));
            That(secondGrant["status"].I()==200,"Independent project scope refused");
            await p.Wait("agentSnapshot.scopes.some(s=>s.project==='other')",10);
            string secondKey=secondGrant["body"]!["scope"].S();
            await Click(p,"scope-revoke");await p.Wait("!agentScope()&&!agentSending");
            That((await Post(p,"scope/use",Use(secondKey,false,"other")))["status"].I()==409,"Revoked scope active");
            await p.Wait("!agentSnapshot.scopes.some(s=>s.project==='shared')",30);
            That((await Post(p,"scope/use",Use(key,false)))["status"].I()==409,"Expired scope active");
            var renewed=await Post(p,"scope/grant",Scope(true,true));That(renewed["status"].I()==200,"New explicit scope refused");
            key=renewed["body"]!["scope"].S();
            await Click(p,"auth-revoke");await p.Wait("agentAuthentication()?.state==='not-authenticated'&&!agentSending");
            That((await Post(p,"scope/use",Use(key,false)))["status"].I()==409,"Global revocation did not revoke scope");
            await Auth(p);
            That((await Post(p,"scope/use",Use(key,false)))["status"].I()==409,"Reauthentication revived old scope");
            var restartGrant=await Post(p,"scope/grant",Scope(true,true));That(restartGrant["status"].I()==200,"Restart scope fixture setup failed");
            key=restartGrant["body"]!["scope"].S();
            await Click(p,"disconnect");await p.Wait("agentSaved()?.state==='disconnected'&&!agentSending");
            That((await Post(p,"scope/use",Use(key,false)))["status"].I()==409,"Disconnect retained project scope");
            await Click(p,"approve-offline");await Click(p,"check");await p.Wait("agentSaved()?.state==='fixture-protocol-verified'&&!agentSending",30);
            await Auth(p);
            var freshGrant=await Post(p,"scope/grant",Scope(true,true));That(freshGrant["status"].I()==200,"Current rechecked scope refused");
            key=freshGrant["body"]!["scope"].S();
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            That((await p.Eval("agentSnapshot.authentication.every(a=>a.state==='not-authenticated')&&agentSnapshot.scopes.length===0&&agentSnapshot.bindings.length===0"))!.GetValue<bool>(),"Auth or scope was persisted");
            That((await Post(p,"scope/use",Use(key,false)))["status"].I()==409,"Restart accepted old scope");
        }
        Same(source,original);Same(second,secondOriginal);That(Frames(store).Count==1&&Frames(secondStore).Count==0,"Scoped fixture changed unrelated persistent data");
        pass("owned fixture device authorization, exact scope reuse and read/draft split, current confirmed read and local-only preview, project/guest/stale/revoke/expiry/restart fences, unchanged ordinary Save and original sources");
    }
}
