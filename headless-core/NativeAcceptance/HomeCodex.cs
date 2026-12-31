using System.Diagnostics;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task RegisterAndRestart(string config,Func<HomeHost,Task<Page>> owner,string store)
    {
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();
        string cli=Path.Combine(Directory.CreateDirectory(Path.Combine(tools.Root,"owned client")).FullName,"codex");
        string account=Directory.CreateDirectory(Path.Combine(tools.Root,"isolated-account")).FullName;
        string Quote(string value)=>"'"+value.Replace("'","'\\''")+"'";
        string script="#!/bin/sh\nif [ \"$1\" = '--version' ]; then\n"+
            "  if [ -f \"$0.compatible\" ]; then echo 'codex-cli 0.159.0-alpha.3'; else echo 'codex-cli 0.159.2'; fi\n  exit 0\nfi\n"+
            "if [ ! -f \"$0.login\" ]; then exec "+Quote(Path.GetFullPath(tools.Dotnet))+" "+Quote(tools.Dll)+" --owned-codex-chat-peer --signed-out --helper-loop-peer \"$@\"; fi\n"+
            "exec "+Quote(Path.GetFullPath(tools.Dotnet))+" "+Quote(tools.Dll)+" --owned-codex-chat-peer --helper-loop-peer \"$@\"\n";
        string digest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(script))).ToLowerInvariant();
        string initial=File.ReadAllText(config);
        That(!initial.Contains("codexClients"),"Pre-registered client");
        string instances=JsonNode.Parse(initial)!["mcpInstances"].S();
        var environment=new Dictionary<string,string>(McpEnvironment()!){{"CONFECTORY_CODEX",cli},{"CODEX_HOME",account}};
        await using var host=await StartHome(config,environment:environment);
        await host.ParticipantReply("owner shared "+new string('a',64),false);
        using(var http=new HttpClient())
        {
            http.DefaultRequestHeaders.Authorization=new("Bearer",host.Token);
            using var locked=await http.PostAsync(host.Url+"home/mcp/helper",new StringContent(J(new{id="shared",actor="chief",operation="open"}),System.Text.Encoding.UTF8,"application/json"));
            That((int)locked.StatusCode==404,"Wrong creator reached enrollment");
        }
        await using var page=await owner(host);
        const string e="editors.get('shared')",c=e+".channel",l=c+".launcher";
        string UI(string id)=>"document.getElementById("+J(id)+")";
        async Task Status(string status)=>await page.Wait(l+"?.status==="+J(status)+"&&!"+l+".active&&!"+e+".channelBusy");
        await page.Click(UI("helper-toggle"));await page.Click(UI("helper-start"));
        await page.Wait(e+".helperState?.state==='ready'&&"+e+".helperState.pending===null&&"+e+".helperSelected==='chief'",120);
        await page.Click(UI("channel")+".querySelector('summary')");await page.Click(UI("channel-open"));
        await page.Wait(c+"?.canEnroll&&!"+l+"&&"+c+".readOnly&&!"+c+".bound");
        const string form=c+".enrollment";
        Task Stage(string status)=>page.Wait(form+"?.status==="+J(status)+"&&!"+e+".channelBusy");
        async Task Select(string result="identified")
        {
            await page.Click(UI("enrol"));await Stage("select");
            await page.Fill(UI("enrol-exe"),"dedicated");await page.Fill(UI("enrol-home"),"selected");
            await page.Click(UI("enrol-pin"));await Stage(result);
        }
        async Task Cancel()
        {
            await page.Click(UI("enrol-cancel"));await page.Wait("!"+form+"&&!"+e+".channelBusy");
        }
        async Task Verify(string outcome)
        {
            await Select();await page.Click(UI("enrol-check"));await Stage("compatible");
            await page.Click(UI("enrol-account"));await Stage(outcome);
        }
        async Task Refuse(string change)
        {
            var rejected=await page.Eval("request('/home/mcp/helper',{id:'shared',actor:'chief',version:"+c+
                ".version,binding:"+c+".binding,since:"+c+".serial,operation:'enrol-save',installation:'dedicated',profile:'selected',model:'owned-protocol-fixture',"+change+"}).then(()=>false,e=>[403,404,409].includes(e.status))");
            That(rejected!.GetValue<bool>(),"Stale or foreign enrollment accepted");
        }
        await Select("missing");await Cancel();
        void ReplaceStub(string code)
        {
            string replacement=cli+"-replacement";
            File.WriteAllText(replacement,code);
            File.SetUnixFileMode(replacement,UnixFileMode.UserRead|UnixFileMode.UserExecute);
            File.Move(replacement,cli,true);
        }
        ReplaceStub(script);
        await Select();
        That((await page.Eval(UI("enrol-hash")+".textContent")).S().Contains(digest),"Incorrect installation fingerprint");
        await page.Click(UI("enrol-check"));await Stage("unsupported-version");
        That((await page.Eval(UI("enrol-notice")+".textContent")).S().Contains("0.159.2"),"Incorrect version notice");
        await Cancel();File.WriteAllText(cli+".compatible","");
        await Verify("login");await Cancel();
        File.WriteAllText(cli+".login","");
        await Verify("models");
        await Refuse("id:'another'");await Refuse("actor:'other'");await Refuse("model:'absent'");
        await Refuse("since:0");await Refuse("installation:'/tmp/codex'");
        await Cancel();
        That(!Directory.EnumerateDirectories(instances,"client-v1-*").Any(),"Cancel created a profile");
        pass("ENROLL no catalog entry, wrong owner/project/helper, paths and stale model denied, signed-out and unsupported version, cancel without private writes");
        async Task Save()
        {
            await page.Fill(UI("enrol-model"),"owned-protocol-fixture");await page.Click(UI("enrol-save"));
        }
        await Verify("models");ReplaceStub(script+"# replaced before save\n");await Save();await Stage("changed");await Cancel();
        That(!Directory.EnumerateDirectories(instances,"client-v1-*").Any(),"Stale save created a profile");
        ReplaceStub(script);await Verify("models");await Save();await Status("available");
        string journal=Path.Combine(Directory.EnumerateDirectories(instances,"client-v1-*").Single(),"confirmed.journal");
        byte[] before=File.ReadAllBytes(journal);
        await Verify("models");await Cancel();
        That(before.SequenceEqual(File.ReadAllBytes(journal)),"Cancelled edit changed the profile");
        script+="# approved replacement\n";ReplaceStub(script);
        await page.Click(UI("inspect-client"));await Status("changed");
        await Verify("models");await Save();await Status("available");
        var content=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(journal));
        That(content.Contains("owned-protocol-fixture")&&content.Contains("sha256")&&!content.Contains("NOT A REAL ACCOUNT")&&
            !content.Contains(host.Token)&&!content.Contains("login")&&!content.Contains("grant")&&File.ReadAllText(config)==initial&&
            Frames(store).Count==0,"Project write, secret or grant in declaration");
        pass("ENROLL explicit private save, changed bytes blocked before save and reconnect, cancelled replacement and approved re-registration");
        File.Move(cli,cli+".held");
        await page.Click(UI("inspect-client"));await Status("missing");
        File.Move(cli+".held",cli);File.Move(cli+".compatible",cli+".pending");
        await page.Click(UI("inspect-client"));await Status("unsupported-version");
        That((await page.Eval(UI("saved-client-state")+".textContent")).S().Contains("0.159.2"),"Unclear unsupported version");
        File.Move(cli+".pending",cli+".compatible");
        await page.Click(UI("inspect-client"));await Status("installation-compatible");
        ReplaceStub(script+"# replaced\n");
        await page.Click(UI("start-client"));await Status("changed");
        That(!(await page.Eval(c+".bound"))!.GetValue<bool>(),"Started replaced executable");
        ReplaceStub(script);
        pass("REJOIN missing file, observed 0.159.2 refused, exact version matched, changed bytes refused before pairing");
        async Task Connect()
        {
            await page.Click(UI("inspect-client"));await Status("installation-compatible");
            await page.Click(UI("start-client"));await page.Wait(c+".bound&&"+c+".codex?.step==='check'");
            That((await page.Eval("request('/home/mcp/helper',{id:'shared',actor:'chief',operation:'start-client',version:"+c+".version,binding:"+c+".binding,since:"+c+".serial}).then(()=>false,e=>e.status===409)"))!.GetValue<bool>(),"Duplicate launch");
            await page.Click(UI("codex-allow"));await page.Wait(c+".waiting&&"+c+".codex.phase==='ready'");
            That((await page.Eval(c+".readOnly&&!"+c+".tools.includes('workspace_stage_widget')"))!.GetValue<bool>(),"Read-only grant escaped");
        }
        await Connect();await page.Click(UI("stop-client"));await Status("stopped");
        await Connect();await page.Click(UI("channel-close"));await page.Wait(c+"===null");
        await page.Click(UI("channel-open"));await page.Wait(c+"?.launcher?.status==='available'");
        await Connect();That(Frames(store).Count==0,"Install check wrote project");
        await host.GracefulQuit();
        pass("REJOIN stop and reconnect, duplicate denied, read-only, grant revoked, host stopped while waiting");
    }

    async Task Onboard(HomeHost host,Page p,NativeMcpClient client,NativeMcpClient peer,string store,
        Func<HomeHost,Page,string,Task<string>> job,Func<HomeHost,Page,int,Task> play,Action advance)
    {
        if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("Owned Linux app-server peer required");
        const string editor="editors.get('shared')",channel=editor+".channel",panel=channel+"?.codex";
        string UI(string id)=>"document.getElementById("+J(id)+")";
        const string prompt="두 점 더하기와 세 배 버튼이 있는 게임을 만들어 줘";
        string account=Directory.CreateDirectory(Path.Combine(tools.Root,"isolated-account")).FullName;
        string Quote(string value)=>"'"+value.Replace("'","'\\''")+"'";
        string wrapper=Path.Combine(tools.Root,"owned-cli");
        string signedOut=wrapper+"-signed-out";
        foreach(var path in new[]{wrapper,signedOut})
        {
            File.WriteAllText(path,"#!/bin/sh\nexec "+Quote(Path.GetFullPath(tools.Dotnet))+" "+Quote(tools.Dll)+
                " --owned-codex-chat-peer "+(path==signedOut?"--signed-out ":"")+"--helper-loop-peer \"$@\"\n");
            File.SetUnixFileMode(path,UnixFileMode.UserExecute|UnixFileMode.UserRead);
        }
        string engine=(await client.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        async Task WithClient(string cli,Func<Process,Task> action)
        {
            // No stdin confirmations: all decisions go through the owner's Home page.
            using var process=tools.Start(tools.Dotnet,[adapter,"--codex-home",Path.Combine(tools.Root,"mcp-panel-instances"),
                engine,"shared","chief",cli,account,"owned-protocol-fixture"],environment:McpEnvironment());
            try
            {
                await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
                var line=await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
                That(line?.StartsWith("PAIR ")==true,"Missing client pairing");
                await p.Fill(UI("channel-code"),line![5..]);await p.Click(UI("channel-bind"));
                await action(process);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
                var output=await process.StandardOutput.ReadToEndAsync()+await process.StandardError.ReadToEndAsync();
                That(!output.Contains("NOT A REAL ACCOUNT")&&!output.Contains(prompt)&&!output.Contains(host.Token),"Private client data in diagnostics");
            }
            finally{if(!process.HasExited)await OwnedProcesses.Stop(process);}
        }
        async Task Decide(string step,bool allow=true)
        {
            await p.Wait(panel+"?.step==="+J(step)+"&&"+panel+".decision&&"+channel+".bound");
            await p.Click(UI(allow?"codex-allow":"codex-deny"));
        }
        async Task Send(string text)
        {
            await p.Wait(channel+".waiting&&"+panel+".phase==='ready'");
            await p.Fill(UI("helper-chat-input"),text);await p.Click(UI("helper-chat-send"));
            await p.Wait(panel+".step==='send'&&"+panel+".decision");
        }
        await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
        await p.Wait(editor+".helperState?.state==='ready'&&"+editor+".helperState.pending===null&&"+editor+".helperSelected==='chief'",120);
        await p.Click(UI("channel")+".querySelector('summary')");
        await p.Click(UI("channel-write"));await p.Click(UI("channel-open"));
        await p.Wait(channel+"?.version>0&&"+UI("channel-target")+".textContent.includes("+J(engine)+")");
        await WithClient(wrapper+".absent",async child=>{
            await p.Wait(channel+".detached&&"+panel+"?.installation==='missing'&&"+UI("codex-advice")+".textContent.includes('없습니다')");
        });
        await WithClient(signedOut,async child=>{
            await Decide("check");await p.Wait(channel+".detached&&"+panel+".phase==='login'&&"+UI("codex-advice")+".textContent.includes('codex login')");
        });
        await WithClient(wrapper,async child=>{
            await Decide("check",false);await p.Wait(channel+".detached&&"+panel+".phase==='cancelled'");
        });
        pass("ONBOARD missing installation, account/read without login, declined check and fresh pairing, no account data in Home");
        await WithClient(wrapper,async child=>{
            await Decide("check");await Send("보내지 않을 입력");
            await p.Fill(UI("helper-chat-input"),"남아야 할 비공개 초안");
            await Decide("send",false);
            await p.Wait(channel+".reply?.includes('취소')&&"+channel+".events.length===0");
            That((await p.Eval(UI("helper-chat-input")+".value")).S()=="남아야 할 비공개 초안","Lost text on cancel");
            await Send("빈 프로젝트의 진입점을 알려줘");
            await p.Click(UI("channel-detach"));await p.Wait(channel+".detached&&"+channel+".recovery");
        });
        await WithClient(wrapper,async child=>{
            await Decide("check");await Decide("finish");
            await p.Wait(channel+".reply?.includes('재실행하지')&&"+channel+".events.length===0");
            await Send("응답 전에 종료");
            await Decide("send");
            await p.Wait(channel+".detached&&"+channel+".recovery&&"+panel+".phase==='provider-error'&&"+
                UI("codex-advice")+".textContent.includes('중단')");
            That(Frames(store).Count==0,"Provider failure changed the journal");
            pass("ONBOARD provider exit before completion, no proposal or retry, recover in a new process");
        });
        {
            await p.Wait(channel+".launcher?.status==='available'&&!"+channel+".launcher.active");
            await p.Click(UI("inspect-client"));await p.Wait(channel+".launcher.status==='installation-compatible'");
            await p.Click(UI("start-client"));
            await Decide("check");await Decide("finish");
            await p.Wait(channel+".reply?.includes('재실행하지')&&"+channel+".events.length===1");
            await Send(prompt);
            var stale=await p.Eval("request('/home/mcp/helper',{id:'shared',actor:'chief',operation:'allow',version:"+channel+".version,binding:"+channel+".binding,previous:"+channel+".turn,step:'send',decision:'old'}).then(()=>false,e=>e.status===409)");
            That(stale!.GetValue<bool>()&&Frames(store).Count==0,"Stale permission accepted");
            string scopeId=(await peer.Tool("confectory_status",new{}))["scope"]!["id"].S();
            await peer.Tool("workspace_helper",new{operation="report",result="verified",scopeId,projectId="shared"},true);
            That((await p.Eval(channel+".events.length===0&&"+editor+".jobs.length===0&&"+UI("codex-question")+".textContent.includes("+J(prompt)+")"))!.GetValue<bool>(),"Premature tool activity");
            pass("ONBOARD Home per-request decline, unsent text, revoked approval, re-pair status only and stale/peer denial");
            await Decide("send");
            await p.Wait(panel+".step==='finish'&&"+channel+".tasks.length===1",45);
            string task=(await p.Eval(channel+".tasks[0]")).S();
            That(Frames(store).Count==0&&(await p.Eval(editor+".jobs.length")).I()==0,"Implicit approval or Build");
            await p.Click(UI("channel-review"));await p.Wait(editor+".mcpState?.proposals.some(q=>q.task==="+J(task)+")&&!"+editor+".mcpSending");
            await p.Fill(UI("mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,editor+".workerReview.native");
            await p.Click(UI("worker-approve"));await p.Wait(editor+".info.revision===1&&!"+UI("build")+".disabled");
            await p.Wait(channel+".progress.tasks[0].confirmedRevision===1");
            await p.Click(UI("build"));await host.Artifact(await job(host,p,"build"));
            await p.Wait(channel+".progress.tasks[0].build?.status==='completed'");
            await play(host,p,2);
            await p.Wait(channel+".progress.tasks[0].approvedResult?.operation==='run'");
            await p.Click(UI("helper-toggle"));
            await p.Wait(UI("codex-receipts")+".textContent.includes('Play r1')&&"+UI("codex-receipts")+".textContent.includes('Build r1')");
            await Decide("finish");
            await p.Wait(channel+".reply?.includes('게임 화면 제안 완료')&&"+UI("channel-result")+".textContent.includes('run completed r1')&&"+channel+".waiting");
            That(Frames(store).Count==1&&!(await p.Eval(channel+".codex"))!.ToJsonString().Contains("ACCOUNT"),"Unexpected commit or account disclosure");
            await Send("점수와 버튼을 유지하고 A키로 준비 상태를 전환하게 해 줘");
            await Decide("send");
            await p.Wait(panel+".step==='finish'&&"+channel+".tasks.length===1",45);
            string extra=(await p.Eval(channel+".tasks[0]")).S();
            That(extra!=task&&Frames(store).Count==1,"Unexpected automatic or repeated edit");
            await p.Click(UI("channel-review"));await p.Wait(editor+".mcpState?.proposals.some(q=>q.task==="+J(extra)+")&&!"+editor+".mcpSending");
            await p.Fill(UI("mcp-proposals"),extra);await OpenFreshReview(p,"mcp-review-open",extra,editor+".workerReview.native");
            await p.Click(UI("worker-approve"));await p.Wait(editor+".info.revision===2&&!"+UI("build")+".disabled");
            advance();
            await p.Wait(channel+".progress.tasks[0].confirmedRevision===2");
            await p.Click(UI("build"));await host.Artifact(await job(host,p,"build"));
            await p.Wait(channel+".progress.tasks[0].build?.status==='completed'");
            await play(host,p,2);
            await p.Wait(channel+".progress.tasks[0].approvedResult?.operation==='run'");
            await p.Click(UI("helper-toggle"));await Decide("finish");
            await p.Wait(channel+".reply?.includes('전환 버튼 제안 완료')&&"+UI("channel-result")+".textContent.includes('run completed r2')");
            pass("ONBOARD follow-up from Home chat, confirmed widget discovery, new state, button and public function r2, approved Build/Play");
            await p.Click(UI("channel-close"));await p.Wait(channel+"===null");
            pass("ONBOARD Home consent to owned app-server, live workspace_list + workspace_stage_widget, owner r1, approved Build/Play and actual receipt in chat");
            pass("REJOIN saved profile reused after restart and manual interruption, fresh checks, no automatic replay");
        }
    }
}
