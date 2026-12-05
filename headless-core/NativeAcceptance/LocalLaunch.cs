using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalLaunch()
    {
        string workspace=Path.Combine(tools.Root,"local launch 한글");
        var prepared=await tools.Probe("--prepare-local-editor-new",workspace,"Launch");
        string config=prepared["catalog"].S(),store=prepared["store"].S(),source=Path.GetDirectoryName(prepared["project"].S())!;
        var original=Snapshot(source);
        // Invalid slots never start a listener or publish a launch ticket.
        using(var listener=new TcpListener(IPAddress.Loopback,0))
        {
            listener.Start();int unused=((IPEndPoint)listener.LocalEndpoint).Port;
            await tools.Refuse("--launch-local-editor",config,unused.ToString(),"missing","--no-browser");
            var occupied=await tools.Command(tools.Dotnet,[tools.Dll,"--launch-local-editor",config,unused.ToString(),"project","--no-browser"],useTemp:true);
            That(occupied.Code!=0&&!occupied.Out.Contains("HOME_READY",StringComparison.Ordinal)&&!occupied.Out.Contains("HOME_LAUNCH",StringComparison.Ordinal),"Port collision published readiness");
        }
        async Task<(System.Diagnostics.Process Process,Task Output,Task<string> Error,JsonNode Launch,JsonNode Ready)> Start()
        {
            using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();int port=((IPEndPoint)listener.LocalEndpoint).Port;listener.Stop();
            var process=tools.Start(tools.Dotnet,[tools.Dll,"--launch-local-editor",config,port.ToString(),"project","--no-browser"],useTemp:true,interactive:true);
            var lines=new ConcurrentQueue<string>();var error=process.StandardError.ReadToEndAsync();
            var output=Task.Run(async()=>{while(await process.StandardOutput.ReadLineAsync() is { } line)lines.Enqueue(line);});
            try
            {
                for(int i=0;i<200;i++)
                {
                    if(lines.FirstOrDefault(line=>line.StartsWith("HOME_LAUNCH ",StringComparison.Ordinal)) is { } launch&&
                        lines.FirstOrDefault(line=>line.StartsWith("HOME_READY ",StringComparison.Ordinal)) is { } ready)
                        return(process,output,error,Parse(launch["HOME_LAUNCH ".Length..]),Parse(ready["HOME_READY ".Length..]));
                    if(process.HasExited)throw new IOException("Local launch exited: "+await error);
                    await Task.Delay(50);
                }
                throw new TimeoutException("Local launch readiness not reached");
            }
            catch{await OwnedProcesses.Stop(process);await output;await error;process.Dispose();throw;}
        }
        async Task Quit((System.Diagnostics.Process Process,Task Output,Task<string> Error,JsonNode Launch,JsonNode Ready) host)
        {
            await host.Process.StandardInput.WriteLineAsync("quit");await host.Process.StandardInput.FlushAsync();
            await host.Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await host.Output;That(host.Process.ExitCode==0,"Host quit failed: "+await host.Error);
        }
        const string model="editors.get('project')";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=project]').contentWindow.eval("+J(expression)+")";
        var first=await Start();string firstUrl=first.Launch["url"].S();
        try
        {
            That(!firstUrl.Contains(first.Ready["token"].S(),StringComparison.Ordinal),"Launch URL exposed host bearer");
            // A foreign origin cannot consume a valid local ticket.
            using(var client=new HttpClient())
            {
                var uri=new Uri(firstUrl);
                using var request=new HttpRequestMessage(HttpMethod.Post,uri.GetLeftPart(UriPartial.Authority)+"/home/launch");
                request.Headers.Add("Origin","http://localhost:1024");
                request.Content=new StringContent(J(new{ticket=uri.Fragment["#launch=".Length..]}),System.Text.Encoding.UTF8,"application/json");
                using var response=await client.SendAsync(request);
                That(response.StatusCode==HttpStatusCode.Forbidden,"Foreign origin consumed launch ticket");
            }
            await using var p=await browser.NewPage(firstUrl);
            await p.Wait(model+"?.ready===true");
            That((await p.Eval("location.hash===''&&location.search===''&&selected==='project'&&"+E("login")+".hidden"))!.GetValue<bool>(),"Launch did not directly open approved project or remove fragment");
            await using(var peer=await browser.NewPage(firstUrl))
            {
                await peer.Wait(E("status")+".textContent.includes('만료')");
                That((await peer.Eval("!"+E("login")+".hidden&&location.hash===''&&homeToken===''&&editors.size===0"))!.GetValue<bool>(),"Replayed launch gained host authority");
            }
            var bad=await p.Eval("(async()=> (await fetch('/home/launch',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({ticket:'0'.repeat(48)})})).status)()");
            That(bad.I()==403,"Wrong launch ticket accepted");
            // Create actual confirmed data and retain an unrelated local
            // draft; quitting the host must never submit the draft.
            await p.Click(Inside("document.querySelector('#finder-create')"));
            await p.Click(Inside("document.querySelector('[data-create-field=\"object:new\"]')"));
            await p.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has('object:new')"));
            string anchor=(await p.Eval(Inside("activePanel"))).S(),form=Page.Field(anchor,"object:new"),obj="Project.Launch::Note";
            foreach(var (selector,value) in new[]{("[data-part=\"schema-name\"]","Noteschema"),("[data-part=\"name\"]","Note"),("[data-field-name=\"0\"]","Count"),("[data-field-value=\"0\"]","11")})
                await p.Fill(Inside(form+".querySelector("+J(selector)+")"),value);
            await p.Click(Inside(Page.State(anchor,"object:new")+".save"));
            await p.Wait(Inside("catalogEntries.has("+J(obj)+")"));
            await p.Eval(Inside(Page.OpenAction(obj)));string field=Page.State(obj,"Count");
            await p.Wait(Inside(field+".saved.value===11"));await p.Fill(Inside(field+".input"),"99");
            await p.Wait(model+".info.revision===1");await p.Click(E("build"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            await Quit(first);
            That(Frames(store).Count==1,"Graceful quit committed unsaved input");Same(source,original);
        }
        finally{if(!first.Process.HasExited)await OwnedProcesses.Stop(first.Process);await first.Output;await first.Error;first.Process.Dispose();}
        var second=await Start();
        try
        {
            That(second.Launch["url"].S()!=firstUrl,"Restart reused launch ticket");
            await using var p=await browser.NewPage(second.Launch["url"].S());await p.Wait(model+"?.ready===true");
            const string obj="Project.Launch::Note";await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside(Page.State(obj,"Count")+".saved.value===11"));
            // Closing stdin is a distinct launcher-owned lifecycle.
            second.Process.StandardInput.Close();await second.Process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            That(second.Process.ExitCode==0&&Frames(store).Count==1,"Launch EOF did not stop safely");Same(source,original);
        }
        finally{if(!second.Process.HasExited)await OwnedProcesses.Stop(second.Process);await second.Output;await second.Error;second.Process.Dispose();}
        pass("native launch entry readiness, one-use local browser fragment, approved direct project, replay/wrong-slot/foreign-origin/port-collision refusal, graceful quit/EOF and durable restart without implicit Save or Run");
    }
}
