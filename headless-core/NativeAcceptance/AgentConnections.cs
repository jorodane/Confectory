using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task AgentConnections()
    {
        string agents=Path.Combine(tools.Root,"independent-agent-store"),config=agents+"-home.json";
        string dll=Path.GetFullPath(tools.Dll),digest=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(dll))).ToLowerInvariant();
        object Install(string id,string mode,bool wrong=false)=>new{id,label="Owned "+id,executable=dll,sha256=wrong?new string('0',64):digest,fixtureMode=mode};
        string versionOutput=Path.Combine(tools.Root,"owned-agent-version-install");
        var versionBuild=await tools.Command(tools.Dotnet,["build","headless-core/TestFixtures/AgentVersionFixture","-c","Release","--output",versionOutput,"--nologo","--disable-build-servers"]);
        That(versionBuild.Code==0,"Owned version executable fixture build failed");
        string nativeExecutable=Path.Combine(versionOutput,OperatingSystem.IsWindows()?"codex.exe":"codex");
        byte[] nativeBytes=File.ReadAllBytes(nativeExecutable);
        string nativeHash=Convert.ToHexString(SHA256.HashData(nativeBytes)).ToLowerInvariant();
        var installations=new[]{Install("ready","ready"),Install("mcp","mcp-enabled"),Install("old","unsupported-version"),Install("hang","hang"),Install("wrong","ready",true),
            (object)new{id="native",label="Owned version executable",executable=nativeExecutable,sha256=nativeHash}};
        var agentSettings=new{store=agents,installations};
        bool waitForLease=Environment.GetEnvironmentVariable("CONFECTORY_TEST_AGENT_LEASE")=="1";
        const string codex="Confectory.Agent.Codex::Connection",responses="Confectory.Agent.Responses::Connection",mock="Confectory.Local::DeterministicFixture";
        File.WriteAllText(config,J(new{projects=Array.Empty<object>(),agentConnections=agentSettings}));
        async Task<Page> Connect(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#agent-toggle')");await p.Wait("agentSnapshot!==null&&agentDraft!==null");
            return p;
        }
        async Task Choose(Page p,string id)
        {
            await p.Fill("document.querySelector('#agent-select')",id);
            await p.Wait("agentSelected==="+J(id));
        }
        async Task New(Page p,string id,string provider,string method,string installation="")
        {
            await p.Click("document.querySelector('#agent-new')");
            await p.Fill("document.querySelector('#agent-id')",id);
            await p.Fill("document.querySelector('#agent-label')","Profile "+id);
            await p.Fill("document.querySelector('#agent-provider')",provider);
            await p.Fill("document.querySelector('#agent-method')",method);
            if(installation.Length>0)await p.Fill("document.querySelector('#agent-field-executable')",installation);
            await p.Click("document.querySelector('#agent-save')");
            await p.Wait("agentSelected==="+J(id)+"&&agentVersion===1&&!agentDirty");
        }
        async Task CheckProfile(Page p,string id,string expected)
        {
            await Choose(p,id);
            await p.Click("document.querySelector('#agent-approve-offline')");
            await p.Click("document.querySelector('#agent-check')");
            await p.Wait("agentSaved()?.state==="+J(expected)+"&&!agentSending",30);
        }
        async Task<string> Post(Page p,string route,object body)=> (await p.Eval("(async()=>String((await fetch("+J(route)+",{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(body))+"})).status))()")).S();
        await using(var host=await StartHome(config))
        {
            await using var p=await Connect(host);
            That((await p.Eval("homeCatalog.projects.length===0&&agentSnapshot.providers.some(p=>p.id==="+J(codex)+"&&p.methods.length===3)&&agentSnapshot.providers.some(p=>p.id==="+J(responses)+")"))!.GetValue<bool>(),"Independent native provider declarations unavailable");
            That((await p.Eval("agentSnapshot.installations.every(i=>Object.keys(i).sort().join(',')==='id,kind,label')"))!.GetValue<bool>(),"Host installation path/digest exposed");
            await New(p,"cli",codex,"local-cli","ready");
            await p.Fill("document.querySelector('#agent-field-model')","unsaved-local-profile");
            await p.Click("document.querySelector('#agent-new')");await Choose(p,"cli");
            That((await p.Eval("agentDirty&&agentDraft.model==='unsaved-local-profile'"))!.GetValue<bool>(),"Independent profile draft lost on selection change");
            await p.Click("document.querySelector('#agent-reset')");
            That((await p.Eval("agentSaved().state==='configured'&&document.querySelector('#agent-check').disabled&&document.querySelector('#agent-field-managedHome').disabled"))!.GetValue<bool>(),"Configuration silently authorized process or login");
            That(await Post(p,"/home/agents/check",new{id="cli",version=1,approveOffline=false})=="409","Unchecked process approval accepted");
            await CheckProfile(p,"cli","fixture-protocol-verified");
            That((await p.Eval("agentSaved().fixtureProtocol&&agentSaved().accountStatus==='not-checked'&&!agentSaved().liveAllowed&&!agentSaved().localRunAllowed"))!.GetValue<bool>(),"Offline fixture represented as live connection");
            await p.Fill("document.querySelector('#agent-field-model')","gpt-local-example");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===2&&agentSaved().state==='configured'");
            That(await Post(p,"/home/agents/check",new{id="cli",version=1,approveOffline=true})=="409","Stale profile authorized a check");
            await p.Fill("document.querySelector('#agent-method')","desktop-ide");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===3");
            That((await p.Eval("agentSaved().profile.installation==='ready'&&document.querySelector('#agent-field-sessionSocket').disabled"))!.GetValue<bool>(),"Method change lost inactive installation or enabled foreign socket");
            await CheckProfile(p,"cli","configured-only");
            await p.Fill("document.querySelector('#agent-method')","chatgpt-work");
            await p.Fill("document.querySelector('#agent-field-workspaceTriggerId')","agtch_local_fixture");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===4");
            await CheckProfile(p,"cli","configured-only");
            await p.Fill("document.querySelector('#agent-method')","local-cli");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===5");
            That((await p.Eval("agentSaved().profile.workspaceTriggerId==='agtch_local_fixture'"))!.GetValue<bool>(),"Inactive settings not retained");
            // Unapproved literal credentials and arbitrary installation paths never enter the journal.
            string synthetic="sk-fake-fixture-not-a-key";
            await p.Fill("document.querySelector('#agent-field-credentialReference')",synthetic);
            await p.Click("document.querySelector('#agent-save')");await p.Wait("document.querySelector('#agent-error').textContent.includes('credential reference')");
            That(!Encoding.UTF8.GetString(ReadObservedBytes(Path.Combine(agents,"confirmed.journal"))).Contains(synthetic),"Literal credential written");
            That(await Post(p,"/home/agents/save",new{profile=new{id="invalid",label="Invalid",provider=codex,method="local-cli",installation="unapproved"},version=0})=="409","Unapproved installation accepted");
            await p.Click("document.querySelector('#agent-reset')");
            await Choose(p,"cli");
            await New(p,"native",codex,"local-cli","native");await CheckProfile(p,"native","installation-compatible");
            That((await p.Eval("agentSaved().fixtureProtocol===false&&!agentSaved().liveAllowed&&agentSaved().accountStatus==='not-checked'"))!.GetValue<bool>(),"Version-only executable check expanded authority");
            That(await Post(p,"/home/agents/auth/begin",new{id="native",version=1,approve=true})=="409","Version-only executable authorized authentication");
            File.AppendAllText(nativeExecutable,"changed-fixture");await CheckProfile(p,"native","refused");File.WriteAllBytes(nativeExecutable,nativeBytes);
            await New(p,"mcp",codex,"local-cli","mcp");await CheckProfile(p,"mcp","fixture-policy-refused");
            await New(p,"old",codex,"local-cli","old");await CheckProfile(p,"old","unsupported-version");
            await New(p,"wrong",codex,"local-cli","wrong");await CheckProfile(p,"wrong","refused");
            await New(p,"hang",codex,"local-cli","hang");
            await CheckProfile(p,"hang","timeout");
            await p.Click("document.querySelector('#agent-approve-offline')");await p.Click("document.querySelector('#agent-check')");
            await p.Wait("agentSaved().state==='checking'&&!agentSending");
            await p.Click("document.querySelector('#agent-cancel')");await p.Wait("agentSaved().state==='cancelled'&&!agentSending");
            await Task.Delay(400);await p.Click("document.querySelector('#agent-refresh')");await p.Wait("agentSaved().state==='cancelled'");
            await p.Click("document.querySelector('#agent-approve-offline')");await p.Click("document.querySelector('#agent-check')");await p.Wait("agentSaved().state==='checking'&&!agentSending");
            await p.Fill("document.querySelector('#agent-field-executable')","ready");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===2&&agentSaved().state==='configured'");
            await Task.Delay(400);await p.Click("document.querySelector('#agent-refresh')");await p.Wait("agentSaved().state==='configured'");
            await CheckProfile(p,"hang","fixture-protocol-verified");
            await New(p,"local",mock,"local");await CheckProfile(p,"local","local-ready");
            await New(p,"responses",responses,"http");
            await p.Fill("document.querySelector('#agent-field-credentialReference')","env:CONFECTORY_AI_TEST");
            await p.Click("document.querySelector('#agent-save')");await p.Wait("agentVersion===2");
            await CheckProfile(p,"responses","configured-only");
            That((await p.Eval("!agentSnapshot.liveAllowed&&agentSnapshot.bindings.length===0"))!.GetValue<bool>(),"Global profile unexpectedly bound or enabled external provider");
        }
        string source=Path.Combine(tools.Root,"agent-bound-source"),projectStore=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,projectStore);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Bound fixture",root=source,store=projectStore,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}},agentConnections=agentSettings,globalHelpers=waitForLease?agents+"-global":null}));
        await using(var host=await StartHome(config))
        {
            await host.ParticipantReply("owner shared "+secret,true);
            await using var p=await Connect(host);
            That((await p.Eval("agentSnapshot.profiles.length===8&&agentSnapshot.profiles.every(p=>p.state==='configured')&&agentSnapshot.bindings.length===0"))!.GetValue<bool>(),"Saved global profile or session expiry boundary differs");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            That(await Post(p,"/home/supervision/open",new{id="shared"})=="409","Unbound project started supervision");
            await CheckProfile(p,"cli","fixture-protocol-verified");
            await p.Click("document.querySelector('#agent-bind')");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==='cli')");
            That(await Post(p,"/home/supervision/open",new{id="shared"})=="409","Offline external profile permitted runtime");
            await CheckProfile(p,"local","local-ready");
            await p.Click("document.querySelector('#agent-bind')");await p.Wait("agentSnapshot.bindings.some(b=>b.project==='shared'&&b.id==='local'&&b.localRunAllowed)");
            var invite=await host.ParticipantReply("invite shared Guest viewer",true);
            await using var guest=await browser.NewPage(host.Url+"project/shared/");
            await guest.Fill("document.querySelector('#token')",invite["invitation"].S());await guest.Click("document.querySelector('#join')");await guest.Wait("connected");
            var guestDenied=await guest.Eval("(async()=>String((await fetch('/home/agents/catalog',{headers:{Authorization:'Bearer '+token}})).status))()");
            That(guestDenied.S()=="401","Guest read private Agent profile");
            await p.Click("document.querySelector('#agent-close')");
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");await p.Eval("document.querySelector('#helper-diagnostics').open=true");
            const string state="editors.get('shared').helperState";
            await p.Wait(state+"?.state==='ready'",120);
            string E(string id)=>"document.querySelector("+J("#"+id)+")";
            await p.Viewport(1280,900);
            await p.PointerClick(E("agent-toggle"));await p.Wait("!agentSending&&!document.querySelector('#agent-panel').hidden");
            await p.PointerClick(E("agent-new"));await p.PointerClick(E("agent-id"));await p.Fill(E("agent-id"),"unsaved");
            await p.Hover(E("agent-save"));
            // Keep the real hit test through both directions of the resize,
            // including when the Helper is active behind the connection form.
            foreach(var (width,height) in new[]{(900,720),(1280,900),(900,720)})
            {
                await p.Viewport(width,height);await p.Hover(E("agent-label"));await p.Hover(E("agent-save"));
            }
            That((await p.Eval("agentDirty&&agentDraft.id==='unsaved'&&!document.querySelector('#helper-panel').hidden"))!.GetValue<bool>(),"Agent form lost draft or displaced the project Helper");
            await p.PointerClick(E("agent-close"));await p.Viewport(1280,900);
            That(await Post(p,"/home/agents/disconnect",new{id="local",version=1})=="409"&&await Post(p,"/home/agents/bind",new{project="shared",id="cli",version=5})=="409","Active supervision changed connection authority");
            await p.Fill("document.querySelector('#helper-action')","talk");
            await p.Fill("document.querySelector('#helper-actor')","chief");
            await p.Fill("document.querySelector('#helper-text')","Bound local hello");
            await p.Click("document.querySelector('#helper-send')");
            await p.Wait(state+".runtime?.conversation.includes('Bound local hello')");
            // Same connected project, consecutive real Send gestures. No
            // scope/permission calls, diagnostic action, or second approval.
            await p.Eval("(()=>{const f=window.fetch;window.chatPosts=[];window.fetch=(url,options)=>{if(options?.method==='POST')chatPosts.push([url,JSON.parse(options.body).action]);return f(url,options)}})()");
            foreach(var message in new[]{"Immediate project question","Same current project"})
            {
                await p.Fill(E("helper-chat-input"),message);
                await p.Click(E("helper-chat-send"));
                await p.Wait(state+".runtime.conversation.includes("+J(message)+")&&"+E("helper-chat-input")+".value===''");
            }
            That((await p.Eval("chatPosts.length===2&&chatPosts.every(([url,action])=>url==='/home/supervision/command'&&action==='talk')"))!.GetValue<bool>(),
                "Project Send repeated consent or produced an extra command");
            if(waitForLease)
            {
                // No change to the product clock or the ten-minute readiness lease.
                await p.Click(E("global-helper-toggle"));await p.Wait(E("global-profile")+".options.length===1");
                await p.Click(E("global-start"));await p.Wait("globalState?.state==='ready'",150);
                await p.Fill(E("global-recruit-id"),"mentor");await p.Fill(E("global-personality"),"calm");
                await p.Fill(E("global-speciality"),"conversation");await p.Click(E("global-recruit"));
                await p.Wait("globalSelected==='mentor'&&!globalSending&&!globalState.pending");
                await p.Fill(E("global-message"),"before expiry");await p.Click(E("global-send"));
                await p.Wait("globalState?.runtime?.historyStatus==='saved'&&!globalSending&&!globalState.pending");
                Console.WriteLine("LEASE waiting for native local-ready expiry");
                var deadline=System.Diagnostics.Stopwatch.StartNew();
                while(!(await p.Eval("request('/home/agents/catalog').then(r=>r.profiles.some(x=>x.profile.id==='local'&&x.state==='expired'))"))!.GetValue<bool>())
                {
                    That(deadline.Elapsed.TotalSeconds<630,"Mock connection never expired");
                    await Task.Delay(2000);
                }
                int globalSequence=(await p.Eval("globalState.sequence")).I(),projectSequence=(await p.Eval(state+".sequence")).I();
                await p.Fill(E("global-message"),"expired global input");await p.Click(E("global-send"));
                await p.Wait(E("global-error")+".textContent.includes('expired')&&!globalSending");
                await p.Fill(E("helper-chat-input"),"expired project input");await p.Click(E("helper-chat-send"));
                await p.Wait(E("helper-chat-status")+".textContent.includes('만료')&&!editors.get('shared').helperSending");
                That((await p.Eval("globalState.sequence==="+globalSequence+"&&globalState.runtime.view.history.length===1&&"+state+".sequence==="+projectSequence+
                    "&&"+E("global-message")+".value==='expired global input'&&"+E("helper-chat-input")+".value==='expired project input'"))!.GetValue<bool>(),
                    "Expired Send dispatched or lost its draft");
                await p.Click(E("global-close"));await p.Wait("globalState.state==='closed'",120);
                pass("actual 600-second offline readiness expiry refused global and project Send before dispatch and retained both inputs");
            }
            That(Frames(projectStore).Count==0,"Agent profile or Helper talk changed project data");
            await p.Fill("document.querySelector('#helper-action')","close");await p.Click("document.querySelector('#helper-send')");await p.Wait(state+".state==='closed'",120);
            await p.Click("document.querySelector('#agent-toggle')");await Choose(p,"local");
            await p.Click("document.querySelector('#agent-disconnect')");
            try{await p.Wait("agentSaved().state==='disconnected'&&!agentSending");}
            catch(TimeoutException error){throw new InvalidOperationException("Disconnect after observed native closure: "+
                (await p.Eval("({agent:agentSaved()?.state,error:document.querySelector('#agent-error').textContent,supervision:"+state+".state})"))!.ToJsonString(),error);}
            That(await Post(p,"/home/supervision/open",new{id="shared"})=="409","Disconnected binding silently reopened");
            Same(source,original);
        }
        pass("independent native Agent profiles with no project, explicit offline fixture protocol/version-only executable, protocol/MCP refusal/cancel/timeout and credential/path guards, stale/restart evidence, project-scoped binding and actual local Helper conversation, active connection fencing and guest denial");
    }
}
