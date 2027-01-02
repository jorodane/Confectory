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
        public string? LastPlayEnd()=>lines.LastOrDefault(x=>x.StartsWith("HOME_PLAY_END ",StringComparison.Ordinal));
        public JsonNode[] ViewBuildTiming()=>lines.Where(l=>l.StartsWith("HOME_BUILD_TIMING ",StringComparison.Ordinal))
            .Select(l=>Parse(l["HOME_BUILD_TIMING ".Length..])).ToArray();
        public JsonNode[] ActionTiming()=>lines.Where(l=>l.StartsWith("HOME_ACTION_TIMING ",StringComparison.Ordinal))
            .Select(l=>Parse(l["HOME_ACTION_TIMING ".Length..])).ToArray();
        public int Results=>lines.Count(line=>line.StartsWith("HOME_RESULT ",StringComparison.Ordinal));
        public string FailureReason(string id)=>lines.Where(line=>line.StartsWith("HOME_JOB_FAILURE ",StringComparison.Ordinal))
            .Select(line=>Parse(line["HOME_JOB_FAILURE ".Length..])).LastOrDefault(row=>row["job"].S()==id)?["reason"]?.GetValue<string>()??"";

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
        readonly HashSet<string> preparedRooms=new(StringComparer.Ordinal);
        public async Task<JsonNode> ParticipantReply(string command,bool accept)
        {
            // Legacy scenarios requesting a valid guest must explicitly host a
            // room first. Negative tests and raw commands never open it.
            if(accept&&command.Split(' ') is ["invite",var project,..]){
                if(!preparedRooms.Contains(project)){
                    await ParticipantReply("room "+project+" open",true);
                }
            }
            string[] Replies()=>lines.Where(line=>line.StartsWith("HOME_PARTICIPANT ",StringComparison.Ordinal)||line.StartsWith("HOME_PARTICIPANT_REFUSED ",StringComparison.Ordinal)).ToArray();
            int before=Replies().Length;await Command(command);
            // Owner unlock also inspects and loads the complete project.
            // Allow the Home startup budget for that single receipt. Never
            // send the command again or change the participant checks.
            var limit=TimeSpan.FromSeconds(command.StartsWith("owner ",StringComparison.Ordinal)?120:20);
            var wait=Stopwatch.StartNew();
            while(wait.Elapsed<limit)
            {
                var replies=Replies();
                if(replies.Length>before)
                {
                    string prefix=accept?"HOME_PARTICIPANT ":"HOME_PARTICIPANT_REFUSED ";
                    That(replies[before].StartsWith(prefix,StringComparison.Ordinal),"Unexpected participant command outcome");
                    if(accept&&command.Split(' ') is ["room",var key,var op]){
                        if(op=="open")preparedRooms.Add(key);else preparedRooms.Remove(key);
                    }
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
        public async Task<string> Artifact(string id) => (await Result(id))["artifact"].S();
        public async Task<JsonNode> Result(string id)
        {
            for(int i=0;i<500;i++)
            {
                foreach(string line in lines.Where(line=>line.StartsWith("HOME_RESULT ",StringComparison.Ordinal)))
                {var item=Parse(line[12..]);if(item["job"].S()==id)return item;}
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
        public async Task GracefulQuit()
        {
            if(process.HasExited)throw new IOException("Home exited before graceful quit");
            await Command("quit");await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(20));
            That(process.ExitCode==0,"Home graceful shutdown failed");
        }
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
            tools.Start("strace",new[]{"-ttt","-f","-e","trace=execve,openat,openat2,open","-o",trace}.Concat(arguments),useTemp:true,interactive:true,environment:environment);
        var stderr=process.StandardError.ReadToEndAsync();var lines=new ConcurrentQueue<string>();
        try
        {
            string? line=await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(120));
            That(line?.StartsWith("HOME_READY ",StringComparison.Ordinal)==true,"Home did not start: "+(process.HasExited?await stderr:line));
            string token=Parse(line![11..])["token"].S();
            var output=Task.Run(async()=>{while(await process.StandardOutput.ReadLineAsync() is { } next)lines.Enqueue(next);});
            string url=$"http://127.0.0.1:{port}/";using var client=new HttpClient(){Timeout=TimeSpan.FromSeconds(2)};
            // HOME_READY means the owned process selected its endpoint, not
            // that the first HTTP response has completed JIT. Retry both
            // transport refusal and the per-request timeout, within one
            // bounded readiness window, and stop on actual process exit.
            var readiness=Stopwatch.StartNew();
            while(true)
            {
                if(process.HasExited)throw new IOException("Home exited before HTTP readiness");
                var remaining=TimeSpan.FromSeconds(30)-readiness.Elapsed;
                if(remaining<=TimeSpan.Zero)throw new IOException("Home HTTP readiness exceeded 30 seconds");
                using var attempt=new CancellationTokenSource(remaining);
                try{using var reply=await client.GetAsync(url,attempt.Token);if(reply.IsSuccessStatusCode)break;}
                catch(HttpRequestException){}
                catch(TaskCanceledException){}
                await Task.Delay(50);
            }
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
            await page.Wait(Inside(id,"catalogIds().has("+J(subject)+")"));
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
            // Enter via the visible Home workspace and the same Finder rows used by the editor.
            string Workbench(string expression)=>Inside("existing",expression);
            async Task FindAndOpen(string subject)
            {
                await p.Fill(Workbench("document.querySelector('#catalog-search')"),subject.Split("::")[1]);
                string link="document.querySelector("+J("[data-browse-id='"+subject+"']")+")";
                await p.Wait(Workbench(link+"?.getClientRects().length>0"));
                await FlowPointer(p,Workbench(link),"open Finder result");await p.Wait(Workbench("activePanel==="+J(subject)));
            }
            if((await p.Eval(Workbench("document.querySelector('#finder').hidden")))!.GetValue<bool>())
                await FlowPointer(p,Workbench("document.querySelector('#finder-toggle')"),"expand Finder from the studio");
            await p.Wait(Workbench("document.querySelector('#finder-areas')?.getClientRects().length>0"));
            That((await p.Eval(Workbench("!document.querySelector('#token').getClientRects().length")))!.GetValue<bool>(),"Home displayed session controls");
            await FindAndOpen(graph);await FindAndOpen(obj);
            // A real pointer visits the Finder between documents in both directions.
            await FlowPointer(p,Workbench("document.querySelector('#visit-back')"),"visit back");
            await p.Wait(Workbench("visits[visitIndex]?.surface==='finder'&&!document.querySelector('#finder').hidden"));
            await FlowPointer(p,Workbench("document.querySelector('#visit-back')"),"visit back");
            await p.Wait(Workbench("activePanel==="+J(graph)));
            await FlowPointer(p,Workbench("document.querySelector('#visit-forward')"),"visit forward");
            await p.Wait(Workbench("visits[visitIndex]?.surface==='finder'&&!document.querySelector('#finder').hidden"));
            await FlowPointer(p,Workbench("document.querySelector('#visit-forward')"),"visit forward");
            await p.Wait(Workbench("activePanel==="+J(obj)+"&&windows.size===2"));
            await p.Click(Workbench("document.querySelector('#finder-toggle')"));
            await p.Wait(Workbench("document.querySelector('#finder').hidden"));
            await p.Click(Workbench("document.querySelector('#finder-toggle')"));
            await p.Fill(Workbench("document.querySelector('#catalog-search')"),"");
            await p.Click("document.querySelector('#settings-toggle')");
            await p.PointerClick("document.querySelector('#settings-packs')");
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
            string Control(string selector)=>Workbench("document.querySelector("+J(selector)+")");
            string row="windows.get("+J(obj)+")";
            // Returning from settings can queue a scroll that dismisses an open popup.
            // Expose the anchor and hit it as the user does, after layout has settled.
            var anchor=await p.Eval(Workbench("(async m=>{m.scrollIntoView({block:'nearest',inline:'nearest'});"+
                "await new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done())));"+
                "const r=m.getBoundingClientRect(),f=window.frameElement,b=f.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;"+
                "return {x:b.left+f.clientLeft+x,y:b.top+f.clientTop+y,hit:m.contains(document.elementFromPoint(x,y))}})("+row+".menu)"));
            That(anchor!["hit"]!.GetValue<bool>(),"Window menu not reachable from Home");
            await p.PointerClickAt(anchor["x"].D(),anchor["y"].D());
            await p.Click(Control("[data-location=tab]"));
            await p.Wait(Workbench("documentTab==="+J(obj)+"&&"+row+".asTab"));
            await p.Click(Control("#space-new"));await p.Fill(Control("#space-name"),"  ");
            await p.Click(Control("#space-form button[type=submit]"));
            await p.Wait(Workbench("document.querySelector('#space-error').textContent.length>0&&spaces.size===1"));
            await p.Fill(Control("#space-name"),"두 번째 작업실");await p.Click(Control("#space-form button[type=submit]"));
            await p.Wait(Workbench("currentSpace!=='root'&&"+row+".card.hidden"));
            await p.Fill(Control("#catalog-search"),"local filter");
            // Layout-only notes, groups and portals must not touch the journal or replace the editor.
            await p.Click(Control("#desk-note"));
            await p.Eval(Workbench("(()=>{const n=document.querySelector('.desk-item [data-note-editor]');n.textContent='개인 위치';n.dispatchEvent(new Event('input',{bubbles:true}))})()"));
            await p.Click(Control("#desk-group"));
            await p.Click(Control("#desk-remove"));
            await p.Wait(Workbench("!document.querySelector('.desk-item[data-kind=group]')"));
            await p.Click(Control("#desk-undo"));
            await p.Wait(Workbench("!!document.querySelector('.desk-item[data-kind=group]')"));
            await p.Click(Control(".desk-item[data-kind=note] header button"));
            await p.Click(Control("#canvas-menu button:first-child"));
            await p.Wait(Workbench("document.querySelector('#desk-document [data-note-editor]')?.textContent==='개인 위치'"));
            await p.Click(Control("[data-note-tab]+button"));
            await p.Wait(Workbench("!documentTab&&currentSpace!=='root'&&document.querySelector('.desk-item [data-note-editor]')?.textContent==='개인 위치'"));
            // Zoom belongs to this workspace, not the shared editor or the parent workspace.
            await p.Click(Control("#desk-zoom"));
            await p.Click(Control("[data-zoom-preset='75']"));
            await p.Click(Control("#desk-zoom"));
            await p.Wait(Workbench("document.querySelector('#grid').style.zoom==='0.75'"));
            await p.Click(Control(".desk-item[data-kind=parent] .enter-space"));
            await p.Wait(Workbench("currentSpace==='root'&&document.querySelector('#desk-zoom').textContent==='100%'"));
            await p.Click(Control(".desk-item[data-kind=portal] .enter-space"));
            await p.Wait(Workbench("currentSpace!=='root'&&document.querySelector('.desk-item [data-note-editor]')?.textContent==='개인 위치'"));
            await p.Wait(Workbench("document.querySelector('#desk-zoom').textContent==='75%'"));
            // At narrow widths the previous document is still open in the overflow list.
            if((await p.Eval(Workbench(row+".tab.closest('.space-slot').hidden")))!.GetValue<bool>())
            {
                await p.Click(Control("#space-more"));
                await p.Click(Workbench("[...document.querySelectorAll('#space-options [role=menuitemradio]')].find(b=>b.textContent===panelName("+row+"))"));
            }
            else await p.Click(Control("[data-panel-id='"+obj+"']"));
            await p.Wait(Workbench("documentTab==="+J(obj)+"&&!"+row+".card.hidden"));
            await p.Click(Workbench(row+".menu"));
            await p.Click(Control("[data-location=place]"));
            await p.Click(Control("#space-parent"));
            await p.Wait(Workbench("currentSpace==='root'&&"+row+".card.hidden&&document.querySelector('#catalog-search').value===''"));
            await FindAndOpen(obj);
            await p.Wait(Workbench("currentSpace!=='root'&&document.querySelector('#catalog-search').value==='local filter'"));
            That((await p.Eval(Workbench("heldHomeInput==="+Page.State(obj,"Count")+".input&&heldHomeInput.value==='81'")))!.GetValue<bool>(),
                "Tab or workspace transition replaced the live draft");
            await p.Click(Workbench(row+".menu"));await p.Click(Control("[data-location=root]"));
            await p.Wait(Workbench("currentSpace==='root'&&!"+row+".asTab&&!"+row+".card.hidden"));
            That(Frames(store).Count==0,"Workspace navigation wrote a project change");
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
            const string backgroundState="document.querySelector('[data-editor=fresh]').dataset.jobState";
            await p.Wait("['completed','failed','cancelled'].includes("+backgroundState+")",120);
            That((await p.Eval(backgroundState))?.GetValue<string>()=="completed","Background build did not complete. "+host.FailureReason(backgroundBuild));
            That((await p.Eval("document.querySelector('[data-editor=existing]').dataset.jobState==='executing'"))!.GetValue<bool>(),"Another project's build disturbed current runtime");
            await p.Click("document.querySelector('#stop')");await p.Wait(JobState(running,"cancelled"),120);
            That(host.Results==2,"Stopped runtime reported success or the independent Build was lost");
            // Logs are independent from editor input and Build is explicit.
            await p.Click(Inside("existing",Page.State(obj,"Count")+".reset"));await p.Fill("document.querySelector('#run-target')","windows");await p.Click("document.querySelector('[data-editor=fresh]')");
            await p.Wait("selected==='fresh'&&editors.get(selected).info.revision===1");
            string build=await RequestJob(p,false);await Approve(host,build);await p.Wait(JobState(build,"completed"),120);
            string run=await RequestJob(p);await Approve(host,run);await LogOutput(p,run,"fresh home run");
            That((await p.Eval("!editors.get('fresh').conversation.open"))!.GetValue<bool>(),"Build or Run opened Logs");
            await p.PointerClick("document.querySelector('#logs-toggle')");
            if((await p.Eval("$('logs').hidden"))!.GetValue<bool>())
                await FlowPointer(p,Inside("fresh","$('tab-logs')"),"read actual output");
            That((await p.Eval("!document.querySelector('#logs').hidden&&!editors.get('fresh').frame.hidden"))!.GetValue<bool>(),"Logs blocked project editor");
            // Select the actual process output. An unchanged Home status refresh must
            // leave the same text node selected, even with the project editor mounted.
            string output="document.querySelector("+J("#job-list [data-job=\""+run+"\"] pre")+")";
            await p.Hover(output);
            That((await p.Eval("(pre=>{const selection=getSelection();selection.selectAllChildren(pre);"+
                "renderProject(editors.get(selected));return pre.isConnected&&selection.toString().includes('fresh home run')&&getComputedStyle(pre).userSelect!=='none'})("+output+")"))!.GetValue<bool>(),"Logs text selection was lost");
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
            await p.Click("document.querySelector('#settings-toggle')");
            await p.PointerClick("document.querySelector('#settings-packs')");
            await p.Wait("document.querySelector('[data-pack=\"Integrated.Lib\"]')!==null");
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
