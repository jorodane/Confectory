using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task AgentReconnect()
    {
        const string codex="Confectory.Agent.Codex::Connection",mock="Confectory.Local::DeterministicFixture";
        var store=Path.Combine(tools.Root,"reconnect-profiles");
        string executable=Path.GetFullPath(tools.Dll),sha256=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(executable))).ToLowerInvariant();
        var installations=new[]{"unsupported-version","hang","ready"}.Select(id=>new{id,label=id,executable,sha256,fixtureMode=id});
        File.WriteAllText(store+".json",J(new{projects=Array.Empty<object>(),agentConnections=new{store,installations}}));
        await using var host=await StartHome(store+".json");
        await using var p=await browser.NewPage(host.Url);
        await p.Fill("document.querySelector('#home-token')",host.Token);
        await p.Click("document.querySelector('#home-connect')");
        string E(string name)=>"document.querySelector('#agent-"+name+"')";
        Task Fill(string name,string value)=>p.Fill(E(name),value);
        Task Click(string name)=>p.Click(E(name));
        async Task Expect(string condition,string reason)
        {
            That((await p.Eval(condition))!.GetValue<bool>(),reason+" · "+(await p.Eval(E("status")+".textContent")).S());
        }
        async Task Save(string profile,int version)
        {
            await Click("save");
            await p.Wait("agentSelected==="+J(profile)+"&&agentVersion==="+version+"&&!agentSending&&!agentDirty");
        }
        async Task Probe(string state)
        {
            await Click("approve-offline");
            await Expect("!"+E("check")+".disabled","Fresh offline check still disabled");
            await Click("check");
            await p.Wait("agentSaved()?.state==="+J(state)+"&&!agentSending",30);
        }
        async Task RoundTrip(string state,string install)
        {
            // No Claude transport is registered. Use the actual second profile
            // backed by the offline mock and the actual provider selector.
            await Fill("select","claude-mock");
            await Expect(E("provider")+".value==="+J(mock)+"&&!"+E("status")+".textContent.includes("+J(state)+")","Codex diagnostic followed mock profile");
            await Fill("select","cli");
            string reason=state switch
            {
                "installation-required"=>"설치가 선택되지 않았습니다",
                "unsupported-version"=>"지원 버전과 일치하지 않습니다",
                "cancelled"=>"확인을 취소했습니다",
                _=>throw new ArgumentException(nameof(state))
            };
            await Click("approve-offline");
            await Fill("provider",mock);
            await Expect("!"+E("approve-offline")+".checked","Codex approval copied to mock");
            await Fill("provider",codex);
            await Expect("!agentDirty&&"+E("field-executable")+".value==="+J(install)+"&&"+E("status")+".textContent.includes("+J(state)+")",
                "Provider round trip lost the confirmed Codex configuration or failure");
            await Expect("!"+E("approve-offline")+".checked&&"+E("check")+".disabled","Consent leaked across providers");
            await Expect(E("status")+".innerText.includes("+J(reason)+")&&"+E("status")+".innerText.includes('다시')",
                "Failure or retry advice missing after return");
        }
        await Click("toggle");await p.Wait("agentDraft!==null");
        await p.Eval("(()=>{let f=window.fetch;window.agentPosts=[];window.fetch=(url,opt)=>{if(opt?.method==='POST')agentPosts.push(url);return f(url,opt)}})()");
        await Fill("id","claude-mock");await Fill("label","Claude Code (local mock)");await Save("claude-mock",1);
        await Click("new");await Fill("id","cli");await Fill("label","Codex");await Fill("provider",codex);
        await Fill("method","local-cli");await Save("cli",1);
        await Probe("installation-required");await RoundTrip("installation-required","");
        await Probe("installation-required");
        await Fill("field-executable","unsupported-version");await Save("cli",2);
        await Probe("unsupported-version");await RoundTrip("unsupported-version","unsupported-version");
        await Probe("unsupported-version");
        await Fill("field-executable","hang");await Save("cli",3);
        await Probe("checking");await Fill("select","claude-mock");
        await Expect(E("cancel")+".disabled","Wrong profile can cancel Codex");
        await Fill("select","cli");await Click("cancel");
        await p.Wait("agentSaved()?.state==='cancelled'&&!agentSending");
        await RoundTrip("cancelled","hang");
        await Probe("checking");await Click("cancel");
        await p.Wait("agentSaved()?.state==='cancelled'&&!agentSending");
        await Fill("field-executable","ready");await Save("cli",4);
        await Probe("fixture-protocol-verified");
        await Fill("field-model","parked-model");await Fill("provider",mock);
        await Fill("select","claude-mock");await Fill("select","cli");await Fill("provider",codex);
        await Expect("agentDirty&&"+E("field-model")+".value==='parked-model'&&"+E("field-executable")+".value==='ready'&&"+E("check")+".disabled",
            "Unsaved settings lost or authorized by provider change");
        await Click("reset");
        await Expect("!agentDirty&&!agentSaved().liveAllowed&&agentSaved().state==='fixture-protocol-verified'&&agentPosts.length===14&&[['save',5],['check',7],['cancel',2]].every(([op,n])=>agentPosts.filter(path=>path==='/home/agents/'+op).length===n)",
            "Switch triggered unexpected activity or stale cancellation overwrote recovery");
        pass("Codex no installation and failed check, profile and provider round trips via local mock, cancel/recheck and successful owned protocol recovery without login");
    }
}
