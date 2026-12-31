using System.Diagnostics;
using static Check;

sealed partial class Scenarios
{
    // Only the owned stdio peer is started. Its answer depends on a live
    // workspace_list result and it can deliberately drop a staged turn.
    async Task ExternalHelper(Page p,NativeMcpClient client,string store)
    {
        if(!OperatingSystem.IsLinux())return;
        const string channel="editors.get('shared').channel";
        string UI(string id)=>"document.getElementById("+J(id)+")";
        string dir=Directory.CreateDirectory(Path.Combine(tools.Root,"owned-account")).FullName;
        string cli=Path.Combine(tools.Root,"owned-client");
        string Quote(string value)=>"'"+value.Replace("'","'\\''")+"'";
        File.WriteAllText(cli,"#!/bin/sh\nexec "+Quote(Path.GetFullPath(tools.Dotnet))+" "+Quote(tools.Dll)+
            " --owned-codex-chat-peer --helper-loop-peer \"$@\"\n");
        File.SetUnixFileMode(cli,UnixFileMode.UserRead|UnixFileMode.UserExecute);
        var engine=(await client.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        Process Launch()=>tools.Start(tools.Dotnet,[adapter,"--codex-helper",Path.Combine(tools.Root,"mcp-panel-instances"),
            engine,"shared","chief",cli,dir,"owned-protocol-fixture"],interactive:true,environment:McpEnvironment());
        async Task<string> Until(Process child,string match)
        {
            for(int i=0;i<8;i++)
            {
                string? line=await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
                if(line==null)throw new IOException("External peer stopped before "+match+" "+await child.StandardError.ReadToEndAsync());
                if(line.Contains(match,StringComparison.Ordinal))return line;
            }
            throw new IOException("Client missing "+match);
        }
        async Task Start(Process child)
        {
            await Until(child,"[CHECK]");await child.StandardInput.WriteLineAsync("CHECK");
            string pair=await Until(child,"PAIR ");
            await p.Fill(UI("channel-code"),pair[5..]);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
            await Until(child,"[START]");await child.StandardInput.WriteLineAsync("START");
        }
        await p.Click(UI("channel")+".querySelector('summary')");
        await p.Click(UI("channel-write"));await p.Click(UI("channel-open"));await p.Wait(channel+"?.version>0");
        using(var child=Launch())
        {
            try
            {
                await Start(child);
                async Task Send(string text,string confirm)
                {
                    await p.Wait(channel+".waiting");
                    await p.Fill(UI("helper-chat-input"),text);await p.Click(UI("helper-chat-send"));
                    await Until(child,"[SEND]");await child.StandardInput.WriteLineAsync(confirm);
                }
                await Send("보내지 않기","CANCEL");
                await p.Wait(channel+".reply?.includes('취소')&&"+channel+".events.length===0");
                await Send("빈 프로젝트의 진입점을 알려줘","SEND");
                await p.Wait(channel+".reply?.includes('Blank.Panel::Entry')&&"+channel+".events.length===1");
                pass("CLIENT pinned synthetic app-server, explicit cancel and consent, dynamic tool over real adapter, answer in same Home chat");
                await Send("화면 제안 뒤 연결 끊기","SEND");
                await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(40));
                await p.Wait(channel+".detached&&"+channel+".recovery");
                That((await p.Eval(channel+".tasks.length")).I()==1,"Expected staged Widget before lost completion: "+
                    (await p.Eval(channel+".events.join(',')")).S());
            }
            finally{if(!child.HasExited)await OwnedProcesses.Stop(child);}
        }
        string task=(await p.Eval(channel+".tasks[0]")).S();
        using(var child=Launch())
        {
            try
            {
                await Start(child);
                string status=await Until(child,"RECOVERY ");
                That(status.Contains(task)&&!status.Contains("message")&&!status.Contains("prompt"),"Recovery leaked content or missed pending task");
                await Until(child,"[FINISH]");await child.StandardInput.WriteLineAsync("FINISH");
                await p.Wait(channel+".reply?.includes('확정 미확인')&&"+channel+".waiting&&"+channel+".tasks.length===1");
                That(Frames(store).Count==0,"Interrupted turn was automatically committed");
                await p.Click(UI("channel-close"));await p.Wait(channel+"===null");
                await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));
                pass("CLIENT loss after real widget proposal, explicit new binding, resume task only without retry, revoke interrupts wait");
            }
            finally{if(!child.HasExited)await OwnedProcesses.Stop(child);}
        }
        await p.Eval(UI("channel")+".open=false");
    }
}
