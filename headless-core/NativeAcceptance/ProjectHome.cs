using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    sealed class HomeHost(Process process,Task stderr,Task output,ConcurrentQueue<string> lines,string url,string token,string? trace):IAsyncDisposable
    {
        public string Url=>url;
        public string Token=>token;
        public int Port=>new Uri(url).Port;
        public string? Trace=>trace;
        public int Results=>lines.Count(line=>line.StartsWith("HOME_RESULT ",StringComparison.Ordinal));
        public int ConfigurationReplies=>lines.Count(line=>line.StartsWith("HOME_CONFIGURATION",StringComparison.Ordinal));
        public async Task<JsonNode> Checkpoint(string command,bool accept)
        {
            string[] Replies()=>lines.Where(line=>line.StartsWith("HOME_CHECKPOINT ",StringComparison.Ordinal)||line.StartsWith("HOME_CHECKPOINT_REFUSED ",StringComparison.Ordinal)).ToArray();
            int before=Replies().Length;await Command(command);
            for(int i=0;i<1500;i++)
            {
                var replies=Replies();
                if(replies.Length>before)
                {
                    string prefix=accept?"HOME_CHECKPOINT ":"HOME_CHECKPOINT_REFUSED ";
                    That(replies[before].StartsWith(prefix,StringComparison.Ordinal),"Unexpected checkpoint receipt: "+replies[before]);
                    return Parse(replies[before][prefix.Length..]);
                }
                if(process.HasExited)throw new IOException("Home exited before checkpoint receipt");
                await Task.Delay(20);
            }
            throw new TimeoutException("Checkpoint receipt unavailable");
        }
        public async Task<JsonNode> Configuration(string command,bool accept)
        {
            int before=ConfigurationReplies;await Command(command);
            for(int i=0;i<500;i++)
            {
                var replies=lines.Where(line=>line.StartsWith("HOME_CONFIGURATION",StringComparison.Ordinal)).ToArray();
                if(replies.Length>before)
                {
                    string prefix=accept?"HOME_CONFIGURATION ":"HOME_CONFIGURATION_REFUSED ";
                    That(replies[before].StartsWith(prefix,StringComparison.Ordinal),"Unexpected configuration response: "+replies[before]);
                    return Parse(replies[before][prefix.Length..]);
                }
                if(process.HasExited)throw new IOException("Home exited before configuration receipt");
                await Task.Delay(20);
            }
            throw new TimeoutException("Configuration receipt unavailable");
        }
        public async Task<JsonNode> PackReply(string command,string expected)
        {
            string[] Replies()=>lines.Where(line=>line.StartsWith("HOME_PACK_INSPECT ",StringComparison.Ordinal)||
                line.StartsWith("HOME_PACK_COMMITTED ",StringComparison.Ordinal)||line.StartsWith("HOME_PACK_REFUSED ",StringComparison.Ordinal)).ToArray();
            int before=Replies().Length;await Command(command);
            for(int i=0;i<1000;i++)
            {
                var replies=Replies();
                if(replies.Length>before)
                {
                    string prefix="HOME_PACK_"+expected+" ";
                    That(replies[before].StartsWith(prefix,StringComparison.Ordinal),"Unexpected pack reply: "+replies[before]);
                    return Parse(replies[before][prefix.Length..]);
                }
                if(process.HasExited)throw new IOException("Home exited before pack receipt");
                await Task.Delay(20);
            }
            throw new TimeoutException("Pack inspection/approval unavailable");
        }
        public async Task<JsonNode> ParticipantReply(string command,bool accept)
        {
            string[] Replies()=>lines.Where(line=>line.StartsWith("HOME_PARTICIPANT ",StringComparison.Ordinal)||line.StartsWith("HOME_PARTICIPANT_REFUSED ",StringComparison.Ordinal)).ToArray();
            int before=Replies().Length;await Command(command);
            for(int i=0;i<1000;i++)
            {
                var replies=Replies();
                if(replies.Length>before)
                {
                    string prefix=accept?"HOME_PARTICIPANT ":"HOME_PARTICIPANT_REFUSED ";
                    That(replies[before].StartsWith(prefix,StringComparison.Ordinal),"Unexpected participant command outcome");
                    return Parse(replies[before][prefix.Length..]);
                }
                if(process.HasExited)throw new IOException("Home exited before participant receipt");
                await Task.Delay(20);
            }
            throw new TimeoutException("Participant receipt unavailable");
        }
        public async Task<int> FrameProcess(string id)
        {
            for(int i=0;i<500;i++)
            {
                foreach(string line in lines.Where(line=>line.StartsWith("HOME_FRAME_PROCESS ",StringComparison.Ordinal)))
                {var row=Parse(line[19..]);if(row["job"].S()==id)return row["pid"].I();}
                await Task.Delay(20);
            }
            throw new TimeoutException("Owned native frame process receipt unavailable");
        }
        public async Task<string> Artifact(string id)
        {
            for(int i=0;i<500;i++)
            {
                foreach(string line in lines.Where(line=>line.StartsWith("HOME_RESULT ",StringComparison.Ordinal)))
                {var item=Parse(line[12..]);if(item["job"].S()==id)return item["artifact"].S();}
                await Task.Delay(20);
            }
            throw new TimeoutException("Host artifact receipt unavailable");
        }
        public async Task<JsonNode> Review(string id)
        {
            for(int i=0;i<1000;i++)
            {
                foreach(string line in lines.Where(line=>line.StartsWith("HOME_REVIEW ",StringComparison.Ordinal)))
                {
                    var review=Parse(line[12..]);if(review["job"].S()==id)return review;
                }
                if(process.HasExited)throw new IOException("Home exited before host review");
                await Task.Delay(40);
            }
            throw new TimeoutException("Host exact approval not prepared");
        }
        public async Task Command(string line){await process.StandardInput.WriteLineAsync(line);await process.StandardInput.FlushAsync();}
        public async ValueTask DisposeAsync()
        {
            await OwnedProcesses.Stop(process);await output;await stderr;process.Dispose();
        }
    }
    async Task<HomeHost> StartHome(string config,int? port=null,IReadOnlyDictionary<string,string>? environment=null,bool traceLinux=true)
    {
        if(port is null){using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;}
        var arguments=new[]{tools.Dotnet,tools.Dll,"--local-project-home",config,port.Value.ToString()};
        string? trace=OperatingSystem.IsLinux()&&traceLinux?Path.Combine(tools.Evidence,"home-"+Guid.NewGuid().ToString("N")+".trace"):null;
        var process=trace is null?tools.Start(arguments[0],arguments.Skip(1),useTemp:true,interactive:true,environment:environment):
            tools.Start("strace",new[]{"-f","-e","trace=execve,openat,openat2,open","-o",trace}.Concat(arguments),useTemp:true,interactive:true,environment:environment);
        var stderr=process.StandardError.ReadToEndAsync();var lines=new ConcurrentQueue<string>();
        try
        {
            string? line=await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(120));
            That(line?.StartsWith("HOME_READY ",StringComparison.Ordinal)==true,"Home did not start: "+(process.HasExited?await stderr:line));
            string token=Parse(line![11..])["token"].S();
            var output=Task.Run(async()=>{while(await process.StandardOutput.ReadLineAsync() is { } next)lines.Enqueue(next);});
            string url=$"http://127.0.0.1:{port}/";using var client=new HttpClient(){Timeout=TimeSpan.FromSeconds(2)};
            for(int i=0;;i++){try{using var reply=await client.GetAsync(url);if(reply.IsSuccessStatusCode)break;}catch(HttpRequestException){}
                if(i==100)throw new IOException("Home HTTP readiness");await Task.Delay(50);}
            return new(process,stderr,output,lines,url,token,trace);
        }
        catch{await OwnedProcesses.Stop(process);process.Dispose();throw;}
    }

    public async Task ProjectHome()
    {
        string source=Path.Combine(tools.Root,"home source 한글"),store=Path.Combine(tools.Root,"home-store"),
            fresh=Path.Combine(tools.Root,"new project 한글"),freshStore=Path.Combine(tools.Root,"fresh-home-store"),config=Path.Combine(tools.Root,"home-catalog.json");
        await tools.Emit(source);Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable;");var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new object[]{
            new{id="existing",label="Existing project",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval},
            new{id="fresh",label="New local project",root=fresh,store=freshStore,templateName="Fresh"}}}));
        string graph=Id("FirstBody"),obj=Id("Anchorone"),main="Project.Fresh::MainBody";
        string Frame(string id)=>"document.querySelector("+J("iframe[data-project='"+id+"']")+")";
        string Inside(string id,string expression)=>Frame(id)+".contentWindow.eval("+J(expression)+")";
        // The field object itself is not serialized across the CDP boundary;
        // use direct same-origin DOM references inside the expression.
        async Task OpenDocument(Page page,string id,string subject)
        {
            await page.Wait(Inside(id,"[...document.querySelector('#objects').options].some(o=>o.value==="+J(subject)+")"));
            await page.Eval(Inside(id,Page.OpenAction(subject)));await page.Wait(Inside(id,"windows.has("+J(subject)+")"));
        }
        async Task Input(Page page,string id,string subject,string field,string text)=>await page.Fill(Inside(id,Page.State(subject,field)+".input"),text);
        async Task Save(Page page,string id,string subject,string field,string text,object value)
        {
            await Input(page,id,subject,field,text);await page.Click(Inside(id,Page.State(subject,field)+".save"));
            await page.Wait(Inside(id,"JSON.stringify("+Page.State(subject,field)+".saved.value)===JSON.stringify("+J(value)+")&&!"+Page.State(subject,field)+".pending"));
        }
        async Task LoginHome(Page page,HomeHost host)
        {
            await page.Navigate(host.Url);await page.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await page.Fill("document.querySelector('#home-token')",host.Token);await page.Click("document.querySelector('#home-connect')");
            await page.Wait("!document.querySelector('#catalog').hidden");
        }
        async Task OpenProject(Page page,string id)
        {
            await page.Click("document.querySelector("+J("#project-list [data-open-project='"+id+"']")+")");
            await page.Wait("editors.get("+J(id)+")?.ready===true&&selected==="+J(id));
        }
        async Task<string> RequestJob(Page page,bool execute=true)
        {
            await page.Click("document.querySelector("+J(execute?"#run":"#build")+")");
            await page.Wait("editors.get(selected).jobs.some(job=>job.state==='awaiting-approval')");
            return(await page.Eval("editors.get(selected).jobs.find(job=>job.state==='awaiting-approval').id")).S();
        }
        async Task Approve(HomeHost host,string id)
        {
            var review=await host.Review(id);await host.Command("approve "+id+" "+review["approval"].S());
        }
        string JobState(string id,string state)=>"editors.get(selected).jobs.some(job=>job.id==="+J(id)+"&&job.state==="+J(state)+")";
        async Task LogOutput(Page page,string id,string value)
        {
            await page.Wait(JobState(id,"completed"),120);
            await page.Wait("jobLogs.get("+J(id)+")?.includes("+J(value)+")");
        }
        int port;Dictionary<string,string>? freshOriginal=null;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginHome(p,host);
            var boundary=(await p.Eval("""
                (async()=>{
                  const auth={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'};
                  const get=await fetch('/home/catalog');
                  const unknown=await fetch('/home/open',{method:'POST',headers:auth,body:JSON.stringify({id:'missing'})});
                  const arbitrary=await fetch('/home/open',{method:'POST',headers:auth,body:JSON.stringify({id:'existing',root:'not-an-authorized-path'})});
                  return [get.status,unknown.status,arbitrary.status];
                })()
                """))!.AsArray().Select(x=>x.I()).ToArray();
            That(boundary.SequenceEqual([401,404,400]),"Home authentication/path boundary");
            await OpenProject(p,"existing");
            That((await p.Eval("document.querySelector('#build-profile-label').hidden"))!.GetValue<bool>(),"Unapproved development layout shown");
            int unauthorisedLayout=(await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'existing',revision:0,target:'portable',execute:false,functionBuild:true})})).status)()")).I();
            That(unauthorisedLayout==400,"Browser enabled unapproved development layout");
            await OpenDocument(p,"existing",graph);await OpenDocument(p,"existing",obj);
            await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait("document.querySelector('[data-pack=\"Integrated.Lib\"]')!==null&&document.querySelector('[data-target=windows]')!==null");
            That((await p.Eval("editors.get('existing').settings.namespace==='Integrated.App'&&editors.get('existing').settings.packs.some(p=>p.namespace==='Integrated.Lib'&&p.version==='1'&&p.direct)&&!JSON.stringify(editors.get('existing').settings).includes('pack.cpack')"))!.GetValue<bool>(),"Approved settings projection missing native pack identity or exposed source paths");
            var settingsRefusals=(await p.Eval("""
                (async()=>[(await fetch('/home/settings?id=existing')).status,(await fetch('/home/settings?id=missing',{headers:{Authorization:'Bearer '+homeToken}})).status])()
                """))!.AsArray().Select(x=>x.I()).ToArray();
            That(settingsRefusals.SequenceEqual([401,404]),"Project settings authority boundary");
            await p.Fill("document.querySelector('#run-target')","windows");
            That((await p.Eval("localStorage.getItem(targetKey('existing'))==='windows'"))!.GetValue<bool>(),"Target preference not local");
            That(Frames(store).Count==0,"Settings navigation changed native journal");
            await p.Click("document.querySelector('#settings-toggle')");
            await Input(p,"existing",obj,"Count","81");await p.Eval(Inside("existing","window.heldHomeInput="+Page.State(obj,"Count")+".input"));
            await p.Click("document.querySelector('#project-close')");await p.Wait("document.querySelector('#status').textContent.includes('미저장')");
            await p.Click("document.querySelector('#home-button')");await OpenProject(p,"fresh");
            That(Directory.Exists(fresh)&&Directory.Exists(freshStore),"Native home creation did not publish actual project");
            await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait("document.querySelector('[data-namespace=\"Project.Fresh\"]')!==null");
            That((await p.Eval("!document.querySelector('[data-pack=\"Integrated.Lib\"]')&&document.querySelector('#run-target').value==='portable'"))!.GetValue<bool>(),"Pack settings or target preference crossed project");
            await p.Click("document.querySelector('#settings-toggle')");
            freshOriginal=Snapshot(fresh);
            var crossed=await p.Eval("(async()=>{const foreign="+Inside("existing","token")+";return (await fetch('/project/fresh/api/connect',{method:'POST',headers:{Authorization:'Bearer '+foreign,'Content-Type':'application/json'},body:'{}'})).status})()");
            That(crossed.I()==401,"Project token crossed project boundary");
            await OpenDocument(p,"fresh",main);
            long ordinaryOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Save(p,"fresh",main,"body:common","Console.WriteLine(\"fresh home run\"); return 0;","Console.WriteLine(\"fresh home run\"); return 0;");
            await p.Click("document.querySelector('[data-editor=existing]')");
            await p.Wait("document.querySelector('#run-target').value==='windows'");
            await p.Fill("document.querySelector('#run-target')","portable");
            That((await p.Eval(Inside("existing",Page.State(obj,"Count")+".dirty&&"+Page.State(obj,"Count")+".input===window.heldHomeInput&&window.heldHomeInput.value==='81'")))!.GetValue<bool>(),"Project navigation destroyed unrelated draft");
            await Save(p,"existing",graph,"node:before","return 42;","return 42;");
            await p.Wait("editors.get(selected).info.revision===1");
            if(host.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)ordinaryOffset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains("csc.dll",StringComparison.Ordinal)&&
                    !warm.Contains(Path.GetDirectoryName(source)+"/home source ",StringComparison.Ordinal)&&!warm.Contains(Path.GetDirectoryName(fresh)+"/new project ",StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Ordinary home Save performed compiler, project DLL or original source access");
            }
            await Input(p,"existing",graph,"node:before","return 99;");
            string job=await RequestJob(p);
            var review=await host.Review(job);
            That(review["revision"].I()==1&&review["authored"]!.ToJsonString().Contains("return 42;",StringComparison.Ordinal)&&host.Results==0&&!review["authored"]!.ToJsonString().Contains("return 99;",StringComparison.Ordinal),"Execution happened before exact host approval or inspection included an unsaved source");
            await host.Command("approve "+job+" "+new string('0',64));
            await p.Wait(JobState(job,"awaiting-approval"));
            That(host.Results==0,"Wrong host approval executed");
            // A new confirmed edit while the host considers the earlier
            // request must not change that already captured revision.
            await Save(p,"existing",graph,"node:before","return 43;","return 43;");
            await p.Wait("editors.get(selected).info.revision===2");
            await host.Command("approve "+job+" "+review["approval"].S());
            await LogOutput(p,job,"first=42");
            That(!((await p.Eval("jobLogs.get("+J(job)+")")).S()).Contains("first=43",StringComparison.Ordinal),"Execution silently used newer revision");
            That((await p.Eval(Inside("existing",Page.State(obj,"Count")+".dirty")))!.GetValue<bool>(),"Run altered unrelated draft");
            // Stale and unknown-target requests cannot run or bind to
            // a newer confirmed revision.
            var rejected=await p.Eval("""
                (async()=>{const headers={Authorization:'Bearer '+homeToken,'Content-Type':'application/json'};
                  const stale=await fetch('/home/run',{method:'POST',headers,body:JSON.stringify({id:'existing',revision:0,target:'portable',execute:true})});
                  const bad=await fetch('/home/run',{method:'POST',headers,body:JSON.stringify({id:'existing',revision:2,target:'not-a-target',execute:true})});
                  return {status:stale.status,id:(await stale.json()).id,bad:bad.status};})()
                """);
            That(rejected?["status"].I()==200&&rejected["bad"].I()==400,"Run target/revision request boundary");
            await p.Wait(JobState(rejected!["id"].S(),"failed"));
            // Stop an unapproved request; even the exact old approval
            // cannot execute after cancellation.
            string cancelled=await RequestJob(p);var pending=await host.Review(cancelled);
            await p.Click("document.querySelector('#stop')");await p.Wait(JobState(cancelled,"cancelled"));
            await host.Command("approve "+cancelled+" "+pending["approval"].S());That(host.Results==1,"Cancelled job executed");
            // A physically changed private snapshot cannot be approved
            // merely by retaining its former revision and source digest.
            var priorSnapshots=Directory.GetDirectories(tools.BuildTemp,"confectory-home-snapshot-*").ToHashSet();
            string tampered=await RequestJob(p);var tamperReview=await host.Review(tampered);
            string snapshot=Directory.GetDirectories(tools.BuildTemp,"confectory-home-snapshot-*").Single(path=>!priorSnapshots.Contains(path));
            string journal=Path.Combine(snapshot,"confirmed.journal");byte[] bytes=File.ReadAllBytes(journal);bytes[^1]^=1;File.WriteAllBytes(journal,bytes);
            await host.Command("approve "+tampered+" "+tamperReview["approval"].S());await p.Wait(JobState(tampered,"failed"),120);
            That(host.Results==1,"Changed approved snapshot executed");
            // Invalid authored source persists as text, but the exact
            // approved build fails with a real diagnostic and no Run.
            await Save(p,"existing",graph,"node:before","return MissingName;","return MissingName;");
            await p.Wait("editors.get(selected).info.revision===3");
            string invalid=await RequestJob(p);await Approve(host,invalid);await p.Wait(JobState(invalid,"failed"),120);
            That((await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(invalid)+").message.includes('CS0103')"))!.GetValue<bool>()&&host.Results==1,"Invalid source silently ran or diagnostic missing");
            string issueRow="document.querySelector("+J("[data-issue-job=\""+invalid+"\"]")+")",issueFilter="document.querySelector('#issue-filter')";
            await p.Eval(Inside("existing","document.querySelector('#issue-inbox').open=true"));
            await p.Wait(Inside("existing",issueRow+"!==null&&"+issueRow+".textContent.includes('긴급')"));
            await p.Click(Inside("existing","[..."+issueRow+".querySelectorAll('button')].find(b=>b.textContent==='확인 처리')"));
            await p.Wait(Inside("existing",issueRow+"===null"));
            await p.Fill(Inside("existing",issueFilter),"resolved");await p.Wait(Inside("existing",issueRow+"?.textContent.includes('확인됨')"));
            await p.Click(Inside("existing","[..."+issueRow+".querySelectorAll('button')].find(b=>b.textContent==='처리 취소')"));
            await p.Fill(Inside("existing",issueFilter),"critical");await p.Wait(Inside("existing",issueRow+"!==null"));
            await p.Click(Inside("existing","[..."+issueRow+".querySelectorAll('button')].find(b=>b.textContent==='무시')"));
            await p.Fill(Inside("existing",issueFilter),"ignored");await p.Wait(Inside("existing",issueRow+"?.textContent.includes('무시됨')"));
            await p.Click(Inside("existing","[..."+issueRow+".querySelectorAll('button')].find(b=>b.textContent==='실제 로그 열기')"));
            await p.Wait("!document.querySelector('#logs').hidden&&"+JobState(invalid,"failed"));
            That(host.Results==1&&(await p.Eval("editors.get(selected).info.revision===3"))!.GetValue<bool>(),"Issue disposition modified project or retried job");
            await p.Fill(Inside("existing",issueFilter),"all");
            await Save(p,"existing",graph,"node:before","return 43;","return 43;");
            // Real approved job Stop uses the owned process tree.
            string body="System.Threading.Thread.Sleep(60000); Console.WriteLine(\"not completed\"); return 0;";
            await OpenDocument(p,"existing",Id("StartBody"));await Save(p,"existing",Id("StartBody"),"body:common",body,body);
            await p.Wait("editors.get(selected).info.revision===5");
            string running=await RequestJob(p);await Approve(host,running);await p.Wait(JobState(running,"executing"));
            // A separate project's Build can complete while this Run is
            // active. Its hidden tab must track lifecycle without closing
            // or polling the editor documents or leaking the other job.
            await p.Click("document.querySelector('[data-editor=fresh]')");
            await p.Wait("document.querySelector('[data-editor=existing]').dataset.jobState==='executing'");
            await p.Wait("editors.get(selected).info.revision===1");
            string backgroundBuild=await RequestJob(p,false);var backgroundApproval=await host.Review(backgroundBuild);
            await p.Click("document.querySelector('[data-editor=existing]')");
            await host.Command("approve "+backgroundBuild+" "+backgroundApproval["approval"].S());
            await p.Wait("document.querySelector('[data-editor=fresh]').dataset.jobState==='completed'",120);
            That((await p.Eval("document.querySelector('[data-editor=existing]').dataset.jobState==='executing'"))!.GetValue<bool>(),"Another project's build disturbed current runtime");
            await p.Click("document.querySelector('#stop')");await p.Wait(JobState(running,"cancelled"),120);
            That(host.Results==2,"Stopped runtime reported success or the independent Build was lost");
            // Logs are independent from editor input and Build is explicit.
            await p.Click(Inside("existing",Page.State(obj,"Count")+".reset"));await p.Fill("document.querySelector('#run-target')","windows");await p.Click("document.querySelector('[data-editor=fresh]')");
            await p.Wait("selected==='fresh'&&editors.get(selected).info.revision===1");
            string build=await RequestJob(p,false);await Approve(host,build);await p.Wait(JobState(build,"completed"),120);
            string run=await RequestJob(p);await Approve(host,run);await LogOutput(p,run,"fresh home run");
            That((await p.Eval("!document.querySelector('#logs').hidden&&!editors.get('fresh').frame.hidden"))!.GetValue<bool>(),"Logs blocked project editor");
            await p.Capture(Path.Combine(tools.Evidence,"project-home-logs.png"));
            await p.Click("document.querySelector('#project-close')");await p.Wait("!editors.has('fresh')");
            Same(source,original);Same(fresh,freshOriginal);
        }
        Directory.Move(source,source+"-offline");Directory.Move(fresh,fresh+"-offline");
        await using(var host=await StartHome(config,port))
        {
            await LoginHome(p,host);
            That((await p.Eval("recentIds().includes('existing')&&recentIds().includes('fresh')&&JSON.parse(localStorage.getItem(recentKey())).every(id=>['existing','fresh'].includes(id))"))!.GetValue<bool>(),"Recent project IDs not restored or stored extra data");
            await OpenProject(p,"existing");await OpenDocument(p,"existing",graph);
            await p.Wait("document.querySelector('#run-target').value==='windows'");
            await p.Click("document.querySelector('#settings-toggle')");await p.Wait("document.querySelector('[data-pack=\"Integrated.Lib\"]')!==null");
            await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait(Inside("existing",Page.State(graph,"node:before")+".saved.value==='return 43;'"));
            await p.Click("document.querySelector('#home-button')");await OpenProject(p,"fresh");await OpenDocument(p,"fresh",main);
            await p.Wait(Inside("fresh",Page.State(main,"body:common")+".saved.value.includes('fresh home run')"));
            Same(source+"-offline",original);Same(fresh+"-offline",freshOriginal!);
            if(OperatingSystem.IsLinux())
            {
                string journal=Path.Combine(freshStore,"confirmed.journal");byte[] physical=File.ReadAllBytes(journal);physical[^1]^=1;
                File.WriteAllBytes(journal,physical);
                await p.Click("document.querySelector('#run')");
                await p.Wait("editors.get(selected).jobs.some(job=>job.state==='failed')&&editors.get(selected).info.uncertain");
                That(File.ReadAllBytes(journal).AsSpan().SequenceEqual(physical),"Live corrupt journal evidence was overwritten");
            }
        }
        pass("actual host-approved project home new/open/recent, isolated approved pack/target settings and local preferences, independent editor lifecycle, exact current snapshot Build/Run with separate console approval, newer edit isolation, wrong/cancelled approval and tamper refusal, independent background Build and Run/Stop tab lifecycle, Logs and source-offline restart");
    }
}
