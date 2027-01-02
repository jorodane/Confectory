using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

static class Check
{
    public static void That(bool ok,string message){if(!ok)throw new InvalidOperationException(message);}
    public static string J(object? value)=>JsonSerializer.Serialize(value);
    // HTML textarea API values normalize CRLF and lone CR to LF. Do
    // not normalize actual confirmed values, journal records, or file bytes.
    public static string TextareaValue(string text)=>text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
    public static JsonNode Parse(string text)=>JsonNode.Parse(text)??throw new InvalidDataException("Missing JSON");
    public static string S(this JsonNode? node)=>node?.GetValue<string>()??throw new InvalidDataException("Missing string");
    public static int I(this JsonNode? node)=>node?.GetValue<int>()??throw new InvalidDataException("Missing integer");
    public static double D(this JsonNode? node)=>node?.GetValue<double>()??throw new InvalidDataException("Missing measurement");
}
sealed class OwnedProcesses
{
    [DllImport("libc",SetLastError=true)]static extern int prctl(int op,ulong value,ulong a,ulong b,ulong c);
    [DllImport("libc",SetLastError=true)]static extern int waitpid(int pid,out int status,int options);
    [DllImport("libc",SetLastError=true)]static extern int kill(int pid,int signal);
    public static void Enable()
    {
        if(OperatingSystem.IsLinux())Check.That(prctl(36,1,0,0,0)==0,"Cannot enable Linux owned-child subreaping");
    }
    public static async Task Stop(Process process)
    {
        if(!process.HasExited){process.Kill(entireProcessTree:true);await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(15));}
    }
    public static async Task<int> Reap()
    {
        if(!OperatingSystem.IsLinux())return 0;
        // All direct children now belong to this isolated console run.
        // Reap only adopted descendants; do not search executable names.
        var clock=Stopwatch.StartNew();int count=0;
        while(clock.Elapsed.TotalSeconds<12)
        {
            int pid=waitpid(-1,out _,1);
            if(pid>0){count++;continue;}
            if(pid<0&&Marshal.GetLastPInvokeError()==10)return count;
            if(clock.Elapsed.TotalSeconds>5)
                foreach(var task in Directory.EnumerateDirectories($"/proc/{Environment.ProcessId}/task"))
                    try{foreach(var child in File.ReadAllText(Path.Combine(task,"children")).Split(' ',StringSplitOptions.RemoveEmptyEntries))
                        if(int.TryParse(child,out var id))kill(id,clock.Elapsed.TotalSeconds>9?9:15);}
                    catch(IOException){}
            await Task.Delay(50);
        }
        var remaining=new HashSet<int>();
        foreach(var task in Directory.EnumerateDirectories($"/proc/{Environment.ProcessId}/task"))
            try{foreach(var child in File.ReadAllText(Path.Combine(task,"children")).Split(' ',StringSplitOptions.RemoveEmptyEntries))
                if(int.TryParse(child,out var id))remaining.Add(id);}catch(IOException){}
        if(remaining.Count==0)return count;
        throw new IOException("Owned Linux descendants remain after bounded cleanup: "+string.Join(",",remaining.Select(id=>id+":"+(File.Exists($"/proc/{id}/comm")?File.ReadAllText($"/proc/{id}/comm").Trim():"exited"))));
    }
}
sealed class HostTools(string repo,string root,string evidence,string dotnet)
{
    public string Root=>root;
    public string Repo=>repo;
    public string Evidence=>evidence;
    public string Dll=>Path.Combine(repo,"headless-core","LocalWebProbe","bin","Release","net10.0","LocalWebProbe.dll");
    public string Dotnet=>dotnet;
    public string BuildTemp=Path.Combine(root,"buildtmp");
    public Process Start(string executable,IEnumerable<string> args,bool useTemp=false,bool interactive=false,IReadOnlyDictionary<string,string>? environment=null)
    {
        var info=new ProcessStartInfo(executable){WorkingDirectory=repo,UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,RedirectStandardInput=interactive,CreateNoWindow=true};
        foreach(var arg in args)info.ArgumentList.Add(arg);
        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"]="0";
        if(useTemp)foreach(var name in new[]{"TMPDIR","TEMP","TMP"})info.Environment[name]=BuildTemp;
        if(environment is not null)foreach(var pair in environment)info.Environment[pair.Key]=pair.Value;
        return Process.Start(info)??throw new IOException("Process start failed");
    }
    public async Task<(int Code,string Out,string Err)> Command(string executable,IEnumerable<string> args,int timeout=180,bool useTemp=false)
    {
        using var p=Start(executable,args,useTemp);
        var stdout=p.StandardOutput.ReadToEndAsync();var stderr=p.StandardError.ReadToEndAsync();
        try{await p.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(timeout));}
        catch{await OwnedProcesses.Stop(p);throw;}
        return(p.ExitCode,await stdout,await stderr);
    }
    public async Task<JsonNode> Probe(params string[] args)
    {
        var result=await Command(dotnet,new[]{Dll}.Concat(args),useTemp:true);
        Check.That(result.Code==0,$"Probe {args[0]} failed ({result.Code}): {result.Err}");
        return Check.Parse(result.Out);
    }
    public async Task Refuse(params string[] args)
    {
        var result=await Command(dotnet,new[]{Dll}.Concat(args),useTemp:true);
        Check.That(result.Code!=0,"Expected refusal: "+args[0]);
    }
    // These writes are limited to generated, disposable acceptance files.
    // Existing fixture edits preserve the owner of the existing file.
    internal static void WriteFixture(string path,byte[] bytes)
    {
        if(OperatingSystem.IsWindows()&&!File.Exists(path))
        {
            using var stream=WindowsOwnedFile.CreateNew(path);
            stream.Write(bytes);stream.Flush(true);
        }
        else File.WriteAllBytes(path,bytes);
    }
    internal static void WriteFixtureText(string path,string text)=>WriteFixture(path,Encoding.UTF8.GetBytes(text));
    public async Task Emit(string source,string command="--emit-overlay-integrated-fixture")
    {
        var fixture=(await Probe(command)).AsObject();
        Directory.CreateDirectory(source);
        foreach(var pair in fixture)
        {
            string path=Path.GetFullPath(Path.Combine(source,pair.Key));
            Check.That(path.StartsWith(Path.GetFullPath(source)+Path.DirectorySeparatorChar,StringComparison.Ordinal),"Fixture path escaped");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);WriteFixture(path,Convert.FromBase64String(pair.Value.S()));
        }
    }
    public async Task<(string Digest,double Ms)> Inspect(string source,string store,string[]? scope=null,string? project=null)
    {
        var sw=Stopwatch.StartNew();
        var info=await Probe(new[]{"--inspect-overlay-reconstruction",source,project??Path.Combine(source,"project.cproj"),store}.Concat(scope??["--integrated"]).ToArray());
        Check.That(!Directory.Exists(store),"Admission inspection unexpectedly wrote store");
        return(info["approval"].S(),sw.Elapsed.TotalMilliseconds);
    }
    public async Task<ProbeServer> Server(string source,string store,string digest,bool resume=false,bool trace=false,int? port=null,string[]? scope=null,string? project=null)
    {
        if(port is null){using var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();port=((IPEndPoint)listener.LocalEndpoint).Port;}
        string[] args=resume?["--resume-project-overlay-test",store,port.Value.ToString()]:
            new[]{"--project-overlay-approved-test",source,project??Path.Combine(source,"project.cproj"),store,digest,port.Value.ToString()}.Concat(scope??["--integrated"]).ToArray();
        string? tracePath=trace&&OperatingSystem.IsLinux()?Path.Combine(evidence,"trace-"+Guid.NewGuid().ToString("N")+".log"):null;
        var sw=Stopwatch.StartNew();
        var command=new[]{dotnet,Dll}.Concat(args);
        var p=tracePath is null?Start(dotnet,new[]{Dll}.Concat(args),true):
            Start("strace",new[]{"-f","-e","trace=execve,openat,openat2,open","-o",tracePath}.Concat(command),true);
        var stderr=p.StandardError.ReadToEndAsync();
        try
        {
            var line=await p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(180));
            Check.That(line?.StartsWith("READY ",StringComparison.Ordinal)==true,"Probe failed to start: "+(p.HasExited?await stderr:"no READY"));
            var receipt=Check.Parse(line![6..]);var tokens=receipt["tokens"]!.AsObject().ToDictionary(x=>x.Key,x=>x.Value.S());
            double prepareMs=receipt["saveDispatchPrepareMs"]?.D()??0;
            var url=$"http://127.0.0.1:{port}/";
            using var client=new HttpClient(){Timeout=TimeSpan.FromSeconds(2)};
            var readiness=Stopwatch.StartNew();
            while(true)
            {
                if(p.HasExited)throw new IOException("Probe exited before HTTP readiness");
                var remaining=TimeSpan.FromSeconds(30)-readiness.Elapsed;
                if(remaining<=TimeSpan.Zero)throw new IOException("Probe HTTP readiness exceeded 30 seconds");
                using var attempt=new CancellationTokenSource(remaining);
                try{using var response=await client.GetAsync(url,attempt.Token);if(response.IsSuccessStatusCode)break;}
                catch(HttpRequestException){}
                catch(TaskCanceledException){}
                await Task.Delay(50);
            }
            return new ProbeServer(p,stderr,url,tokens,tracePath,sw.Elapsed.TotalMilliseconds,source,prepareMs);
        }
        catch{await OwnedProcesses.Stop(p);p.Dispose();throw;}
    }
}
sealed class ProbeServer(Process p,Task<string> stderr,string url,Dictionary<string,string> tokens,string? trace,double admission,string source,double prepareMs):IAsyncDisposable
{
    public string Url=>url;
    public int Port=>new Uri(url).Port;
    public string Token(string role)=>tokens[role];
    public string? Trace=>trace;
    readonly long traceOffset=trace is null?0:new FileInfo(trace).Length;
    public double Admission=>admission;
    public double SaveDispatchPrepareMs=>prepareMs;
    public async ValueTask DisposeAsync()
    {
        await OwnedProcesses.Stop(p);await stderr;p.Dispose();
        if(trace is not null)
        {
            var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset));
            Check.That(!warm.Contains(source+"/",StringComparison.Ordinal)&&!warm.Contains(source+"\"",StringComparison.Ordinal)&&
                !warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains("csc.dll",StringComparison.Ordinal)&&
                !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(Path.GetDirectoryName(source)+"/",StringComparison.Ordinal)),
                "Unexpected original source or compiler access after host readiness");
        }
    }
}
sealed class Browser: IAsyncDisposable
{
    readonly Process process;
    readonly Task<string> stdout,stderr;
    readonly ClientWebSocket socket=new();
    int sequence;
    Browser(Process p){process=p;stdout=p.StandardOutput.ReadToEndAsync();stderr=p.StandardError.ReadToEndAsync();}
    public static string Executable()
    {
        var configured=Environment.GetEnvironmentVariable("CONFECTORY_BROWSER");
        if(!string.IsNullOrEmpty(configured)){Check.That(File.Exists(configured),"Configured browser missing");return configured;}
        var candidates=new List<string>();
        if(OperatingSystem.IsWindows())
        {
            foreach(string folder in new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)})
                if(!string.IsNullOrEmpty(folder)){candidates.Add(Path.Combine(folder,"Microsoft","Edge","Application","msedge.exe"));candidates.Add(Path.Combine(folder,"Google","Chrome","Application","chrome.exe"));}
            string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ms-playwright");
            if(Directory.Exists(cache))foreach(var dir in Directory.GetDirectories(cache,"chromium-*").OrderDescending())
                foreach(var name in new[]{"chrome-win64","chrome-win"})candidates.Add(Path.Combine(dir,name,"chrome.exe"));
        }
        else candidates.AddRange(["/usr/bin/chromium","/usr/bin/chromium-browser","/usr/bin/google-chrome"]);
        return candidates.FirstOrDefault(File.Exists)??throw new IOException("No installed Chromium/Edge/Chrome found. Set CONFECTORY_BROWSER to an existing executable.");
    }
    public static async Task<Browser> Launch(HostTools tools,string? fixtureCertificatePin=null,string? persistentProfile=null)
    {
        string profile=persistentProfile??Path.Combine(tools.Root,"browser-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(profile);
        if(persistentProfile is not null&&File.Exists(Path.Combine(profile,"DevToolsActivePort")))File.Delete(Path.Combine(profile,"DevToolsActivePort"));
        var args=new List<string>{"--headless=new","--remote-debugging-port=0","--remote-debugging-address=127.0.0.1","--user-data-dir="+profile,
            "--no-first-run","--no-default-browser-check","--disable-background-networking","--no-proxy-server","--host-resolver-rules=MAP * ~NOTFOUND, EXCLUDE localhost, EXCLUDE 127.0.0.1"+(fixtureCertificatePin==null?"":", EXCLUDE 127.0.0.2"),"--disable-component-update","--disable-sync","--disable-extensions","--disable-background-timer-throttling","--disable-renderer-backgrounding","--disable-backgrounding-occluded-windows","about:blank"};
        if(OperatingSystem.IsLinux())args.Add("--no-sandbox");
        if(fixtureCertificatePin is not null)args.Add("--ignore-certificate-errors-spki-list="+fixtureCertificatePin);
        var b=new Browser(tools.Start(Executable(),args));
        try
        {
            string portFile=Path.Combine(profile,"DevToolsActivePort");
            // Chromium can create the port file before both lines are flushed.
            string[] lines=[];
            for(int i=0;;i++){
                if(i==200||b.process.HasExited)throw new IOException("Chromium did not publish its endpoint");
                try{if(File.Exists(portFile))lines=File.ReadAllLines(portFile);}
                catch(IOException){lines=[];}
                if(lines.Length==2&&ushort.TryParse(lines[0],out var port)&&port!=0&&
                    lines[1].StartsWith("/devtools/browser/",StringComparison.Ordinal)&&
                    Guid.TryParseExact(lines[1]["/devtools/browser/".Length..],"D",out _))break;
                await Task.Delay(50);
            }
            await b.socket.ConnectAsync(new Uri($"ws://127.0.0.1:{lines[0]}{lines[1]}"),CancellationToken.None);
            return b;
        }
        catch{await b.DisposeAsync();throw;}
    }
    public sealed class TargetDetached(string method):IOException("Target detached during "+method);
    public async Task<JsonNode> Send(string method,object? parameters=null,string? session=null,Action<JsonNode>? observe=null)
    {
        int id=++sequence;
        var message=new Dictionary<string,object?>{{"id",id},{"method",method},{"params",parameters??new{}}};
        if(session is not null)message["sessionId"]=session;
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(40));
        await socket.SendAsync(Encoding.UTF8.GetBytes(Check.J(message)),WebSocketMessageType.Text,true,timeout.Token);
        var buffer=new byte[65536];
        while(true)
        {
            using var data=new MemoryStream();
            WebSocketReceiveResult part;
            do{part=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),timeout.Token);if(part.MessageType==WebSocketMessageType.Close)throw new IOException("Chromium connection closed");data.Write(buffer,0,part.Count);}while(!part.EndOfMessage);
            var response=Check.Parse(Encoding.UTF8.GetString(data.ToArray()));
            if(response["id"]?.GetValue<int>()!=id){
                // A window can close from its own mouseup handler before CDP
                // replies. Never wait on that session until the shared socket aborts.
                if(session!=null&&response["method"]?.GetValue<string>()=="Target.detachedFromTarget"&&
                   response["params"]?["sessionId"]?.GetValue<string>()==session)throw new TargetDetached(method);
                if(observe!=null&&response["sessionId"]?.GetValue<string>()==session)observe(response);
                continue;
            }
            if(response["error"] is { } error)throw new IOException("DevTools "+method+": "+error);
            return response["result"]??new JsonObject();
        }
    }
    public async Task<Page> NewPage(string url)
    {
        var context=(await Send("Target.createBrowserContext"))["browserContextId"].S();
        var target=(await Send("Target.createTarget",new{url="about:blank",browserContextId=context}))["targetId"].S();
        var session=(await Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
        var page=new Page(this,session,context);await page.Navigate(url);return page;
    }
    public async Task<Page> NewPersistentPage(string url)
    {
        var target=(await Send("Target.createTarget",new{url="about:blank"}))["targetId"].S();
        var session=(await Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
        var page=new Page(this,session,null,target);await page.Navigate(url);return page;
    }
    public async ValueTask DisposeAsync()
    {
        if(socket.State==WebSocketState.Open)try{await Send("Browser.close");}catch(Exception e) when(e is IOException or WebSocketException or OperationCanceledException){}
        socket.Dispose();
        try{if(!process.HasExited)await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}
        catch(TimeoutException){await OwnedProcesses.Stop(process);}
        await stdout;await stderr;process.Dispose();
    }
}
sealed class Page(Browser browser,string session,string? context,string? persistentTarget=null): IAsyncDisposable
{
    public Browser Browser=>browser;
    public async Task AcceptDownloads(string folder)=>_ = await browser.Send("Browser.setDownloadBehavior",
        new{behavior="allow",downloadPath=folder,browserContextId=context});
    // Inspect only seat geometry on the live, approved renderer. No product
    // test endpoint, actor reads, task calls or changes to the world.
    int? seatContext;
    public async Task<string> OfficeSeatGeometry(string frame,string expectedPreview="")
    {
        const string group="seat-geometry";
        try
        {
            if(seatContext is null)
            {
                var url=(await Eval(frame+".src")).S();
                var tree=await browser.Send("Page.getFrameTree",session:session);
                var target=tree["frameTree"]!["childFrames"]!.AsArray().Single(f=>f!["frame"]!["url"].S()==url)!["frame"]!["id"].S();
                await browser.Send("Runtime.enable",null,session,ev=>{
                    if(ev["method"]?.GetValue<string>()!="Runtime.executionContextCreated")return;
                    var ctx=ev["params"]!["context"]!;
                    var aux=ctx["auxData"];
                    if(aux?["isDefault"]?.GetValue<bool>()==true&&aux["frameId"].S()==target)seatContext=ctx["id"].I();
                });
                await browser.Send("Runtime.disable",session:session);
                if(seatContext is null)throw new InvalidOperationException("Missing project execution context");
            }
            var prototype=await browser.Send("Runtime.evaluate",new{
                expression="import('/renderer/workspace3d/office-world.js').then(m=>m.OfficeWorld.prototype)",
                contextId=seatContext,awaitPromise=true,objectGroup=group},session);
            var worlds=await browser.Send("Runtime.queryObjects",new{
                prototypeObjectId=prototype["result"]!["objectId"]!.S(),objectGroup=group},session);
            const string projection="""
                function(expectedPreview){
                  const live=this.filter(w=>w.o.world===w&&w.o.active&&!w.disposed);
                  if(live.length!==1)throw Error('Expected one visible world, found '+live.length+' of '+this.length);
                  const w=live[0], rows=w.restSpots.map(s=>{
                    const placement=w.decorations.get(s.propId)||w.o.propGroups.get(s.propId);
                    if(!placement||!s.seated||!s.actionId||s.chair&&s.chair!==placement.group)
                      throw Error('Missing seat attachment');
                    const {group:g,room}=placement;
                    return [s.id,s.propId,s.actionId,s.x,s.z,s.rotation,s.seatHeight,room.id,
                      g.position.x,g.position.z,g.rotation.y,g.scale.x];
                  });
                  if(rows.length!==19||new Set(rows.map(r=>r[0])).size!==19)
                    throw Error('Expected 16 original and three added seats, got '+rows.length);
                  if(expectedPreview){
                    const b=w.o.furnitureBuilder,g=b?.actionPreview,F=globalThis.ConfectoryOfficeFurniture;
                    if(!g||g.parent!==b.scene||b.el.querySelector('[data-builder-seat]').value!==expectedPreview||
                        b.design.actions?.length||g.children.some(c=>b.meshes.includes(c)))
                      throw Error('Missing overlay or preview entered editable data');
                    const arrow=g.children.find(m=>m.material.color.getHexString()==='ffe1a0'&&m.scale.z===1.1);
                    if(!arrow||g.children.length!==12||!g.children.some(m=>m.material.color.getHexString()==='68d6ce')||
                        Math.abs(g.scale.x*F.unit-.5)>1e-9)throw Error('Missing seated pose or direction marker');
                    const dir=arrow.getWorldDirection(g.position.clone());
                    const p=g.position.clone().sub(F.origin(b.design)).multiplyScalar(F.unit);
                    const matching=rows.filter(r=>r[2]===expectedPreview);
                    if(!matching.length)throw Error('No placed seats for '+expectedPreview);
                    for(const [id,,,x,z,angle,h,roomId,lx,lz,turn,scale] of matching){
                      const room=w.o.rooms.get(roomId).group.position,c=Math.cos(turn),s=Math.sin(turn);
                      const deltas=[room.x+lx+scale*(p.x*c+p.z*s)-x,room.z+lz+scale*(p.z*c-p.x*s)-z,
                        p.y*scale-h,Math.atan2(dir.x,dir.z)+turn-angle];
                      if(!deltas.every(d=>Math.abs(d)<1e-9))throw Error('Overlay mismatch '+id+' '+deltas);
                    }
                  }
                  return JSON.stringify(rows);
                }
                """;
            var result=await browser.Send("Runtime.callFunctionOn",new{
                objectId=worlds["objects"]!["objectId"]!.S(),functionDeclaration=projection,arguments=new[]{new{value=expectedPreview}},returnByValue=true},session);
            if(result["exceptionDetails"] is {} error)throw new InvalidOperationException("Seat snapshot failed "+error);
            return result["result"]!["value"]!.S();
        }
        finally{await browser.Send("Runtime.releaseObjectGroup",new{objectGroup=group},session);}
    }

    public async Task<JsonNode?> Eval(string expression)
    {
        var response=await browser.Send("Runtime.evaluate",new{expression,awaitPromise=true,returnByValue=true},session);
        if(response["exceptionDetails"] is { } error)throw new InvalidOperationException("Browser evaluation failed: "+error);
        return response["result"]?["value"]?.DeepClone();
    }
    public async Task Navigate(string url)
    {
        await Eval("window.__nativeNavigationSentinel=true");
        await browser.Send("Page.navigate",new{url},session);
        // The connect element exists before the inline script has bound
        // its handler. A click during that interval is silently lost.
        string expected=url;
        if(Uri.TryCreate(url,UriKind.Absolute,out var launch)&&System.Text.RegularExpressions.Regex.IsMatch(launch.Fragment,@"\A#launch=[a-f0-9]{48}\z"))
            expected=launch.GetLeftPart(UriPartial.Query); // launch fragment is deliberately removed
        if(url!="about:blank")await Wait("window.__nativeNavigationSentinel!==true&&location.href==="+Check.J(expected)+"&&document.readyState!=='loading'&&typeof (document.querySelector('#connect')||document.querySelector('#home-connect'))?.onclick==='function'");
    }
    public async Task NavigateStatic(string url)
    {
        await Eval("window.__nativeNavigationSentinel=true");
        await browser.Send("Page.navigate",new{url},session);
        await Wait("window.__nativeNavigationSentinel!==true&&location.href==="+Check.J(url)+"&&document.readyState!=='loading'",60);
    }
    public async Task ThrottleNetwork(int bytesPerSecond,bool offline=false)
    {
        await browser.Send("Network.enable",session:session);
        await browser.Send("Network.emulateNetworkConditions",new{offline,latency=0,downloadThroughput=bytesPerSecond,uploadThroughput=bytesPerSecond},session);
    }
    public async Task Wait(string condition,int seconds=25)
    {
        var sw=Stopwatch.StartNew();
        while(sw.Elapsed.TotalSeconds<seconds)
        {
            if((await Eval("Boolean("+condition+")"))?.GetValue<bool>()==true)return;
            await Task.Delay(35);
        }
        throw new TimeoutException("UI condition: "+condition);
    }
    public static string Field(string id,string name)=>"document.querySelector("+Check.J(".window[data-id=\""+id+"\"] .field[data-field=\""+name+"\"]")+")";
    public static string State(string id,string name)=>"windows.get("+Check.J(id)+")?.fields.get("+Check.J(name)+")";
    public async Task Fill(string selector,string value)
    {
        await Wait("(()=>{const el="+selector+";return el&&!el.disabled&&!el.closest('fieldset:disabled')})()");
        await Eval("(()=>{const el="+selector+";if(!el||el.disabled||el.closest('fieldset:disabled'))throw Error('Input unavailable');el.value="+Check.J(value)+";el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));})()");
    }
    public async Task Click(string selector)
    {
        const string menu="document.getElementById('project-menu')";
        if(new[]{"settings-toggle","project-close","project-checkpoint-close","run-preview"}.Any(selector.Contains)&&
            (await Eval("(()=>{const menu="+menu+";if(!menu||menu.matches(':popover-open'))return false;try{return menu.contains("+selector+")}catch{return false}})()"))!.GetValue<bool>())
            await Click("document.querySelector('[popovertarget=project-menu]')");
        // The menu may rerender between separate browser calls. Check the
        // current element and click it once in the same event-loop turn.
        await Wait("(()=>{const el="+selector+";if(!el||el.disabled||el.hidden||el.offsetParent===null||el.closest('[inert]'))return false;el.click();return true})()");
    }
    public async Task ChooseFileInFrame(string expression,string path,Func<Task> openPicker)
    {
        await browser.Send("Page.setInterceptFileChooserDialog",new{enabled=true},session);
        try{await openPicker();}
        finally{await browser.Send("Page.setInterceptFileChooserDialog",new{enabled=false},session);}
        var result=await browser.Send("Runtime.evaluate",new{expression},session);
        var objectId=result["result"]?["objectId"]?.GetValue<string>()??throw new InvalidOperationException("File input disappeared: "+result);
        try{await browser.Send("DOM.setFileInputFiles",new{objectId,files=new[]{path}},session);}
        finally{await browser.Send("Runtime.releaseObject",new{objectId},session);}
    }
    public async Task ChooseFile(string selector,string path)
    {
        var document=await browser.Send("DOM.getDocument",session:session);
        int root=document["root"]!["nodeId"].I();
        var node=await browser.Send("DOM.querySelector",new{nodeId=root,selector},session);
        await browser.Send("DOM.setFileInputFiles",new{nodeId=node["nodeId"].I(),files=new[]{path}},session);
    }
    public async Task BringToFront()=>_ = await browser.Send("Page.bringToFront",session:session);
    public async Task Viewport(int width,int height)=>_ = await browser.Send("Emulation.setDeviceMetricsOverride",new{width,height,deviceScaleFactor=1,mobile=false},session);
    async Task<(double X,double Y)> PointerPosition(string selector,bool hover=false)
    {
        await Wait("Boolean("+selector+")");
        // For hover, let the browser dispatch the scroll we requested before
        // entering a tile. A queued panel scroll would dismiss its new card.
        // Keep the real hit test and pointer dispatch after layout settles.
        if(hover)
            await Eval("(async e=>{const {left,top}=e.getBoundingClientRect();e.scrollIntoView({block:'nearest',inline:'nearest'});"+
                "const moved=e.getBoundingClientRect();if(left!==moved.left||top!==moved.top)"+
                "await new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true))))})("+selector+")");
        else await Eval("("+selector+").scrollIntoView({block:'nearest',inline:'nearest'})");
        var point=await Eval("(()=>{const e="+selector+",r=e.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;return {x,y,hit:e.contains(document.elementFromPoint(x,y))}})()");
        Check.That(point?["hit"]?.GetValue<bool>()==true,"Pointer target is not topmost: "+selector);
        return(point!["x"].D(),point["y"].D());
    }
    public async Task HoverAt(double x,double y)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x,y},session);
    }
    public async Task Hover(string selector)
    {
        var(x,y)=await PointerPosition(selector,hover:true);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x,y},session);
    }
    public async Task Enter(bool shift=false)
    {
        int modifiers=shift?8:0;
        await browser.Send("Input.dispatchKeyEvent",new{type="keyDown",key="Enter",code="Enter",windowsVirtualKeyCode=13,modifiers,text="\r"},session);
        await browser.Send("Input.dispatchKeyEvent",new{type="keyUp",key="Enter",code="Enter",windowsVirtualKeyCode=13,modifiers},session);
    }
    public async Task PointerContextMenu(string selector)
    {
        var(x,y)=await PointerPosition(selector);
        await PointerContextAt(x,y);
    }
    public async Task PointerContextAt(double x,double y)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="right",buttons=2,clickCount=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x,y,button="right",buttons=0,clickCount=1},session);
    }
    public async Task PointerClick(string selector)
    {
        var(x,y)=await PointerPosition(selector);
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x,y,button="left",buttons=0,clickCount=1},session);
    }
    public async Task PointerDoubleClick(string selector)
    {
        var(x,y)=await PointerPosition(selector);
        await PointerDoubleClickAt(x,y);
    }
    public async Task PointerDoubleClickAt(double x,double y)
    {
        for(int click=1;click<=2;click++){
            await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=click},session);
            await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x,y,button="left",buttons=0,clickCount=click},session);
        }
    }
    public async Task TouchMode(bool enabled)=>_ = await browser.Send("Emulation.setTouchEmulationEnabled",new{enabled,maxTouchPoints=2},session);
    public async Task TouchPoints(string type,params (int id,double x,double y)[] points)=>
        _ = await browser.Send("Input.dispatchTouchEvent",new{type,touchPoints=points.Select(p=>new{p.id,p.x,p.y}).ToArray()},session);
    public async Task TouchSwipe(double x,double y,double upX,double upY)
    {
        await browser.Send("Emulation.setTouchEmulationEnabled",new{enabled=true},session);
        try{
            await browser.Send("Input.dispatchTouchEvent",new{type="touchStart",touchPoints=new[]{new{x,y,id=1}}},session);
            await browser.Send("Input.dispatchTouchEvent",new{type="touchMove",touchPoints=new[]{new{x=upX,y=upY,id=1}}},session);
            await browser.Send("Input.dispatchTouchEvent",new{type="touchEnd",touchPoints=Array.Empty<object>()},session);
        }finally{await browser.Send("Emulation.setTouchEmulationEnabled",new{enabled=false},session);}
    }
    public async Task WheelAt(double x,double y,int delta,int horizontal=0)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseWheel",x,y,deltaX=horizontal,deltaY=delta},session);
    }
    public async Task PanAt(double x,double y,double dx,double dy,string button)
    {
        await MouseContact(x,y,true,button);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+dx,y=y+dy,button,buttons=button=="right"?2:4},session);
        await MouseContact(x+dx,y+dy,false,button);
    }
    public async Task MoveHeld(double x,double y,int modifiers=0)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x,y,button="left",buttons=1,modifiers},session);
    }
    public async Task MouseButtons(string type,double x,double y,string button,int buttons,int modifiers=0)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type,x,y,button,buttons,modifiers,clickCount=type=="mouseMoved"?0:1},session);
    }
    public async Task MouseContact(double x,double y,bool down,string button="left",int modifiers=0)
    {
        int mask=button switch{"left"=>1,"right"=>2,"middle"=>4,"back"=>8,"forward"=>16,_=>throw new ArgumentException(nameof(button))};
        await browser.Send("Input.dispatchMouseEvent",new{type=down?"mousePressed":"mouseReleased",x,y,button,buttons=down?mask:0,modifiers,clickCount=1},session);
    }
    public async Task TouchContact(double x,double y,bool cancel=false)
    {
        await browser.Send("Emulation.setTouchEmulationEnabled",new{enabled=true},session);
        try{
            await browser.Send("Input.dispatchTouchEvent",new{type="touchStart",touchPoints=new[]{new{x,y,id=1}}},session);
            await browser.Send("Input.dispatchTouchEvent",new{type=cancel?"touchCancel":"touchEnd",touchPoints=Array.Empty<object>()},session);
        }finally{await browser.Send("Emulation.setTouchEmulationEnabled",new{enabled=false},session);}
    }
    public async Task PointerClickAt(double x,double y)
    {
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x,y},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x,y,button="left",buttons=0,clickCount=1},session);
    }
    public async Task PointerDrag(string selector,int dx,int dy)
    {
        var(x,y)=await PointerPosition(selector);
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        for(int i=1;i<=8;i++)await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+dx*i/8.0,y=y+dy*i/8.0,button="left",buttons=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=x+dx,y=y+dy,button="left",buttons=0,clickCount=1},session);
    }
    public async Task DropFinderFiles(string project,int index,params string[] files)
    {
        string frame="document.querySelector('iframe[data-project="+project+"]')";
        string In(string js)=>frame+".contentWindow.eval("+Check.J(js)+")";
        string finders="document.querySelectorAll('[data-finder-window]')";
        if((await Eval(In(finders+".length"))).I()<=index){
            if((await Eval(In("document.querySelector('#finder').hidden")))!.GetValue<bool>())await Click(In("document.querySelector('#finder-toggle')"));
            await Click(In("document.querySelector('#finder-new')"));
        }
        string card=In(finders+"["+index+"]");
        await Wait("!!"+card);
        var point=await Eval("(el=>{el.scrollIntoView({block:'nearest'});const d=el.ownerDocument,f=d.defaultView.frameElement,"+
            "r=el.getBoundingClientRect(),o=f.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+18,X=x+o.left+f.clientLeft,Y=y+o.top+f.clientTop;"+
            "return {x:X,y:Y,hit:el.contains(d.elementFromPoint(x,y))&&document.elementFromPoint(X,Y)===f}})("+card+")");
        Check.That(point!["hit"]!.GetValue<bool>(),"Independent Finder obscured "+point);
        double x=point["x"].D(),y=point["y"].D();
        foreach(string type in new[]{"dragEnter","dragOver","drop"}){
            await browser.Send("Input.dispatchDragEvent",new{type,x,y,data=new{items=Array.Empty<object>(),files,dragOperationsMask=1}},session);
            if(type=="dragOver")await Wait(card+".hasAttribute('data-resource-drop-hint')");
        }
        await Wait("!"+card+".hasAttribute('data-resource-drop-hint')");
    }
    public async Task ProjectDragOffset(string source,int dx,int dy,bool cancel,bool alt,Func<Task> observe)
    {
        var point=await Eval("(e=>{e.scrollIntoView({block:'center',inline:'nearest'});const f=e.ownerDocument.defaultView.frameElement,"+
            "r=e.getBoundingClientRect(),o=f.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2;"+
            "return {x:o.left+f.clientLeft+x,y:o.top+f.clientTop+y,hit:e.ownerDocument.elementFromPoint(x,y)?.outerHTML.slice(0,130),ok:e===e.ownerDocument.elementFromPoint(x,y)}})("+source+")");
        Check.That(point!["ok"]!.GetValue<bool>(),"Handle obscured "+point);
        double x=point["x"].D(),y=point["y"].D();
        int modifiers=alt?1:0;
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1,modifiers},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+dx,y=y+dy,button="left",buttons=1,modifiers},session);
        await observe();
        if(cancel)await Escape();
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=x+dx,y=y+dy,button="left",buttons=0,clickCount=1,modifiers},session);
    }
    // Home embeds the real editor in a same-origin iframe. CDP pointer
    // coordinates are relative to the top-level viewport, including borders.
    public async Task ProjectPointer(string source,string? destination=null,bool cancel=false,int destinationY=50,Func<Task>? beforeRelease=null)
    {
        async Task<(double X,double Y)> Point(string selector,int percent=50)
        {
            await Wait("Boolean("+selector+")");
            var point=await Eval("(e=>{const frame=e.ownerDocument.defaultView.frameElement,offset=frame.getBoundingClientRect(),"+
                "r=e.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height*"+percent+"/100,X=offset.left+frame.clientLeft+x,Y=offset.top+frame.clientTop+y;"+
                "return {x:X,y:Y,hit:document.elementFromPoint(X,Y)===frame&&e.contains(e.ownerDocument.elementFromPoint(x,y))}})("+selector+")");
            Check.That(point!["hit"]!.GetValue<bool>(),"Project pointer obscured "+selector+" "+point);
            return(point["x"].D(),point["y"].D());
        }
        await Eval("("+source+").scrollIntoView({block:'nearest',inline:'nearest'})");
        var (x,y)=await Point(source);
        var (tx,ty)=destination is null?(x,y):await Point(destination,destinationY);
        string button=destination is null?"right":"left";
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x,y},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button,buttons=destination is null?2:1,clickCount=1},session);
        if(destination!=null)for(int i=1;i<=10;i++)
            await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+(tx-x)*i/10,y=y+(ty-y)*i/10,button,buttons=1},session);
        if(beforeRelease!=null)await beforeRelease();
        if(cancel)await Escape();
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=tx,y=ty,button,buttons=0,clickCount=1},session);
    }
    public async Task PointerDragTo(string source,string destination)
    {
        await Eval("("+destination+").scrollIntoView({block:'nearest',inline:'nearest'})");
        var(x,y)=await PointerPosition(source);
        var target=await Eval("(()=>{const e="+destination+",r=e.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;return {x,y,hit:e.contains(document.elementFromPoint(x,y))}})()");
        Check.That(target?["hit"]?.GetValue<bool>()==true,"Drag destination not visible: "+destination);
        double dx=target!["x"].D()-x,dy=target["y"].D()-y;
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        for(int i=1;i<=8;i++)await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+dx*i/8.0,y=y+dy*i/8.0,button="left",buttons=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=x+dx,y=y+dy,button="left",buttons=0,clickCount=1},session);
    }
    public async Task PointerDragViaTab(string source,string tab,string destination)
    {
        var(x,y)=await PointerPosition(source);
        var(tx,ty)=await PointerPosition(tab);
        // Keep the actual source and tab visible together before pressing.
        var(sx,sy)=await PointerPosition(source);x=sx;y=sy;
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        for(int i=1;i<=8;i++)await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+(tx-x)*i/8.0,y=y+(ty-y)*i/8.0,button="left",buttons=1},session);
        await Wait(tab+".getAttribute('aria-selected')==='true'");
        var(dx,dy)=await PointerPosition(destination);
        for(int i=1;i<=8;i++)await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=tx+(dx-tx)*i/8.0,y=ty+(dy-ty)*i/8.0,button="left",buttons=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=dx,y=dy,button="left",buttons=0,clickCount=1},session);
    }
    public async Task Wheel(string selector,int delta)
    {
        var(x,y)=await PointerPosition(selector);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseWheel",x,y,deltaX=0,deltaY=delta},session);
    }
    public async Task Shift(bool down)
    {
        await browser.Send("Input.dispatchKeyEvent",new{type=down?"keyDown":"keyUp",key="Shift",code="ShiftLeft",windowsVirtualKeyCode=16,nativeVirtualKeyCode=16,modifiers=down?8:0},session);
    }
    public async Task PointerDragBackground(string selector,int dx,int dy)
    {
        var result=await Eval("(function(){const view="+selector+";view.scrollIntoView({block:'center'});const r=view.getBoundingClientRect();"+
            "for(const fy of [.1,.2,.5,.8])for(const fx of [.1,.3,.6,.85]){const x=r.left+r.width*fx,y=r.top+r.height*fy,hit=document.elementFromPoint(x,y);"+
            "if(hit&&view.contains(hit)&&!hit.closest('.map-node'))return {x,y};}return null})()");
        Check.That(result is not null,"No visible map background");
        double x=result!["x"].D(),y=result["y"].D();
        await browser.Send("Input.dispatchMouseEvent",new{type="mousePressed",x,y,button="left",buttons=1,clickCount=1},session);
        for(int i=1;i<=8;i++)await browser.Send("Input.dispatchMouseEvent",new{type="mouseMoved",x=x+dx*i/8.0,y=y+dy*i/8.0,button="left",buttons=1},session);
        await browser.Send("Input.dispatchMouseEvent",new{type="mouseReleased",x=x+dx,y=y+dy,button="left",buttons=0,clickCount=1},session);
    }
    public async Task Capture(string path)
    {
        var result=await browser.Send("Page.captureScreenshot",new{format="png",captureBeyondViewport=false},session);
        File.WriteAllBytes(path,Convert.FromBase64String(result["data"].S()));
    }
    public async Task<string> ReadFixtureClipboard()
    {
        await browser.Send("Browser.grantPermissions",new{browserContextId=context??(await browser.Send("Target.getTargetInfo",session:session))["targetInfo"]!["browserContextId"].S(),permissions=new[]{"clipboardReadWrite","clipboardSanitizedWrite"}});
        return (await Eval("navigator.clipboard.readText()")).S();
    }
    public async Task ComposeText(string text)
    {
        await browser.Send("Input.imeSetComposition",new{text,selectionStart=text.Length,selectionEnd=text.Length},session);
    }
    public async Task CommitText(string text)
    {
        await browser.Send("Input.insertText",new{text},session);
    }
    public async Task PhysicalKey(bool down,string key,string code,int virtualKey,int modifiers=0,bool autoRepeat=false)
    {
        await browser.Send("Input.dispatchKeyEvent",new{type=down?"keyDown":"keyUp",key,code,windowsVirtualKeyCode=virtualKey,nativeVirtualKeyCode=virtualKey,modifiers,autoRepeat},session);
    }
    public Task KeyPress(string key,string code,int virtualKey)=>KeyPress(key,code,virtualKey,0);
    public async Task KeyPress(string key,string code,int virtualKey,int modifiers)
    {
        await PhysicalKey(true,key,code,virtualKey,modifiers);
        await PhysicalKey(false,key,code,virtualKey,modifiers);
    }
    public async Task Escape()
    {
        await browser.Send("Input.dispatchKeyEvent",new{type="keyDown",key="Escape",code="Escape",windowsVirtualKeyCode=27},session);
        await browser.Send("Input.dispatchKeyEvent",new{type="keyUp",key="Escape",code="Escape",windowsVirtualKeyCode=27},session);
    }
    public async Task Button(string id,string name,string text="저장")=>await Click("[...("+Field(id,name)+"?.querySelectorAll('button')??[])].find(b=>b.textContent==="+Check.J(text)+")");
    public const string WorkspaceReady="!document.querySelector('#workspace').hidden";
    public async Task Login(string token)
    {
        await Fill("document.querySelector('#token')",token);await Click("document.querySelector('#connect')");
        try{await Wait(WorkspaceReady);}
        catch(TimeoutException error)
        {
            // Retain only the UI status and handler/disabled state, not the
            // bearer token or the contents of the project.
            var state=await Eval("({status:document.querySelector('#status')?.textContent,handler:typeof document.querySelector('#connect')?.onclick,disabled:document.querySelector('#connect')?.disabled})");
            throw new TimeoutException("Login did not reach workspace: "+state,error);
        }
    }
    public static string OpenAction(string id)=>"visitCatalogItem("+Check.J(id)+")";
    public async Task Open(string id){await Wait("catalogIds().has("+Check.J(id)+")");await Eval(OpenAction(id));await Wait("windows.has("+Check.J(id)+")");}
    public async Task Close(string id){await Click("[...windows.get("+Check.J(id)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')");await Wait("!windows.has("+Check.J(id)+")");}
    public async Task Confirm(string id,string field,object? value)=>await Wait(State(id,field)+"?.saved&&JSON.stringify("+State(id,field)+".saved.value)===JSON.stringify("+Check.J(value)+")");
    public async Task Input(string id,string field,string value)=>await Fill(State(id,field)+"?.input",value);
    public async Task Save(string id,string field,string value,object? expected)
    {await Input(id,field,value);await Button(id,field);await Confirm(id,field,expected);await Wait("!"+State(id,field)+".dirty&&!"+State(id,field)+".pending");}
    public async Task<JsonNode> Timed(string condition,string action)
    {
        return (await Eval("new Promise((resolve,reject)=>{const started=performance.now();let observer,timer;const check=()=>{if("+condition+"){observer.disconnect();clearTimeout(timer);resolve({ms:performance.now()-started,start:started,epoch:performance.timeOrigin+started})}};observer=new MutationObserver(check);observer.observe(document.body,{subtree:true,childList:true,attributes:true,characterData:true});timer=setTimeout(()=>{observer.disconnect();reject(Error('UI timeout'))},30000);"+action+";check()})"))!;
    }
    public async ValueTask DisposeAsync()
    {
        // The harness explicitly releases its session; native pagehide
        // delivery is best effort and a vanished writer is otherwise leased.
        try{await Eval("(async()=>{if(session)await call('/api/disconnect',{}).catch(()=>{})})()");}catch{}
        if(context is not null)await browser.Send("Target.disposeBrowserContext",new{browserContextId=context});
        else if(persistentTarget is not null)await browser.Send("Target.closeTarget",new{targetId=persistentTarget});
    }
}
