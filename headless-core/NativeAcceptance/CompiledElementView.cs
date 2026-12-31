using System.Text;
using System.Diagnostics;
using static Check;

sealed partial class Scenarios
{
    public async Task CompiledElementView()
    {
        string bundle=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE")??throw new InvalidOperationException("Prepare and approve the client-local ElementView bundle first");
        string approval=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST")??throw new InvalidOperationException("Exact ElementView bundle digest required");
        var verified=await tools.Probe("--verify-element-view",bundle,approval);
        That(verified["valid"]!.GetValue<bool>()&&verified["resources"].I()>1,"Native browser bundle unavailable");
        await tools.Refuse("--verify-element-view",bundle,new string('0',64));
        await tools.Refuse("--prepare-element-view",bundle);
        string tampered=Path.Combine(tools.Root,"tampered-view-bundle");Directory.CreateDirectory(tampered);
        foreach(string file in Directory.GetFiles(bundle,"*",SearchOption.AllDirectories))
        {
            string target=Path.Combine(tampered,Path.GetRelativePath(bundle,file));Directory.CreateDirectory(Path.GetDirectoryName(target)!);File.Copy(file,target);
        }
        File.AppendAllText(Path.Combine(tampered,"app.js"),"\n// altered disposable renderer\n");
        await tools.Refuse("--verify-element-view",tampered,approval);
        Directory.Delete(tampered,true);
        string source=Path.Combine(tools.Root,"compiled-view-project"),store=source+"-store",obj=Id("Anchorone"),other=Id("Anchortwo"),
            card=Id("Nativecard"),table=Id("Nativetable"),second=Id("Nativeother");
        await tools.Emit(source);
        // The base integrated pair has Count only. Add a genuine independent
        // native field to both consumers before admission for peer merge.
        Append(source,"pair-schema.celem","field Name single general string;");
        Append(source,"anchorone.celem","data Name = \"Original\";");
        Append(source,"anchortwo.celem","data Name = \"Other\";");
        Append(source,"project.cproj","""
            element Nativecard view "native-card.celem";
            element Nativetable view "native-table.celem";
            element Nativeother view "native-other.celem";
            """);
        Write(source,"native-card.celem",$"view {card} {{ use object {obj}; value editorName = \"Compiled card\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"native-table.celem",$"view {table} {{ use object {obj}; value editorName = \"Compiled table\"; value editorWindow = \"element-view-table\"; }}");
        Write(source,"native-other.celem",$"view {second} {{ use object {other}; value editorName = \"Independent object\"; value editorWindow = \"element-view-card\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string ViewRow(string id)=>"viewInstances.get("+J(id)+")";
        string Native(string id)=>"nativeElementViews.get("+ViewRow(id)+")";
        string Mirror(string id,string field)=>ViewRow(id)+".mirrors.get("+J(field)+")";
        async Task<string> OpenView(Page page,string view)
        {
            var before=(await page.Eval("[...viewInstances.keys()]"))!.AsArray().Select(item=>item.S()).ToArray();
            await BrowseView(page,view);
            await page.Wait("viewInstances.size==="+(before.Length+1));
            string result=(await page.Eval("[...viewInstances.keys()].find(id=>!"+J(before)+".includes(id))")).S();
            await page.Wait(Native(result)+"?.handle&&"+Native(result)+".panel.dataset.nativeView",120);
            return result;
        }
        async Task CloseView(Page page,string id)
        {
            await page.Click("[..."+ViewRow(id)+".card.querySelectorAll('button')].find(b=>b.textContent==='닫기')");
            await page.Wait("!viewInstances.has("+J(id)+")");
        }
        string Content(string id)=>Native(id)+".panel.textContent";
        async Task AssertText(Page page,string id,string value,string state)
        {
            await page.Wait(Native(id)+"?.result&&"+Content(id)+".includes("+J(value)+")&&"+Content(id)+".includes("+J(state)+")");
        }
        await using var p=await browser.NewPage("about:blank");
        int port;string first,secondInstance,third;double coldMs=0,warmMs=0,preparedFirstMs=0,pendingEditMs=0;int rendererBytes=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);
            // Real throttled static WASM transfer keeps the native module
            // pending while the ordinary authorized editor remains usable.
            await p.ThrottleNetwork(4_000_000);
            var preparing=Stopwatch.StartNew();await p.Login(server.Token("writerA"));
            await p.Wait("nativeViewPreparation==='loading'&&nativeElementViewRuntime===null");
            var pending=Stopwatch.StartNew();
            await p.Open(obj);await p.Input(obj,"Count","19");
            That((await p.Eval("nativeViewPreparation==='loading'&&nativeElementViewRuntime===null&&"+Page.State(obj,"Count")+".dirty&&!"+Page.State(obj,"Count")+".input.disabled"))!.GetValue<bool>(),
                "Ordinary editor waited on pending native renderer");
            pendingEditMs=pending.Elapsed.TotalMilliseconds;
            await p.Button(obj,"Count","초안 취소");await p.Confirm(obj,"Count",3);
            await p.ThrottleNetwork(-1);await p.Wait("nativeViewPreparation==='ready'&&nativeElementViewRuntime&&nativeViewCall('stats').views===0",120);
            coldMs=preparing.Elapsed.TotalMilliseconds;
            That((await p.Eval("nativeElementViewAvailable"))!.GetValue<bool>(),"Approved native renderer not admitted");
            That((await p.Eval("(async()=>{const r=await fetch('/renderer/elementview/"+new string('0',64)+"/app.js');return r.status})()")).I()==404,"Stale renderer identity served");
            // Warm loading is explicit local static module startup; no
            // project source / compilation or renderer instance endpoint.
            var timing=Stopwatch.StartNew();first=await OpenView(p,card);preparedFirstMs=timing.Elapsed.TotalMilliseconds;
            rendererBytes=(await p.Eval("performance.getEntriesByType('resource').filter(e=>e.name.includes('/renderer/elementview/'+nativeElementViewIdentity+'/')).reduce((n,e)=>n+e.transferSize,0)")).I();
            await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            That((await limited.Eval("projectViews.length===0&&nativeElementViews.size===0&&nativeElementViewRuntime===null&&nativeViewPreparation==='idle'"))!.GetValue<bool>(),"Limited role received unauthorized native projection");
            string qv=await OpenView(q,card);string rv=await OpenView(r,card);
            That((await p.Eval("nativeViewCall('stats').browser===true&&nativeViewCall('stats').views===1"))!.GetValue<bool>(),"Actual WASM managed ElementView runtime missing");
            That((await p.Eval("performance.getEntriesByType('resource').some(e=>e.name.includes('/renderer/elementview/')&&e.name.endsWith('.wasm'))"))!.GetValue<bool>(),"Browser did not load actual WASM runtime");
            await Monitor(p);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            int nativeRequests=(await p.Eval("performance.getEntriesByType('resource').filter(e=>e.name.includes('/renderer/elementview/')).length")).I();
            timing.Restart();secondInstance=await OpenView(p,table);warmMs=timing.Elapsed.TotalMilliseconds;
            That((await p.Eval("recorded.length===0&&nativeViewCall('stats').views===2&&"+Native(first)+".handle!=="+Native(secondInstance)+".handle&&"+Native(first)+".result.info[2]==='card'&&"+Native(secondInstance)+".result.info[2]==='table'"))!.GetValue<bool>(),"Cached independent native View opening sent server state or shared handle");
            string firstHandle=(await p.Eval(Native(first)+".handle")).S(),secondHandle=(await p.Eval(Native(secondInstance)+".handle")).S();
            int widthBefore=(await p.Eval(Native(first)+".result.layout[2]")).I(),otherWidth=(await p.Eval(Native(secondInstance)+".result.layout[2]")).I();
            await p.Click(ViewRow(first)+".width");
            await p.Wait(Native(first)+".result.layout[2]!=="+widthBefore);
            That((await p.Eval(Native(first)+".handle==="+J(firstHandle)+"&&"+Native(secondInstance)+".result.layout[2]==="+otherWidth+"&&nativeViewCall('stats').resized>0"))!.GetValue<bool>(),"Native resize replaced another View or failed to invoke Input");
            await p.Fill(Mirror(first,"Count")+".input","28");
            await AssertText(p,first,"Count = 28","dirty");await AssertText(p,secondInstance,"Count = 28","dirty");
            await AssertText(q,qv,"Count = 3","clean");await AssertText(r,rv,"Count = 3","clean");
            That((await p.Eval("recorded.length===0&&"+Mirror(secondInstance,"Count")+".input.value==='28'&&"+Native(first)+".handle==="+J(firstHandle)))!.GetValue<bool>(),"Draft was sent or native handle was rebuilt");
            // Primary project View uses the same compiled provider and
            // canonical field input; explicit Universal fallback closes
            // only its native handle without touching the aliases.
            await BrowseView(p,card,false);
            string primary="nativeElementViews.get(windows.get("+J(obj)+"))";
            await p.Wait(primary+"?.handle&&"+primary+".panel.textContent.includes('Count = 28')");
            await p.Click("windows.get("+J(obj)+").viewToolbar.querySelector('[data-universal-view]')");
            await p.Wait("!"+primary);
            That((await p.Eval("nativeViewCall('stats').views===2&&recorded.length===0&&"+Page.State(obj,"Count")+".dirty"))!.GetValue<bool>(),"'Universal' fallback touched shared draft");
            await p.Close(obj);
            // Load one different object. This is one ordinary authorized read,
            // not a renderer command or window registration.
            third=await OpenView(p,second);
            await p.Fill(Mirror(third,"Count")+".input","89");
            await AssertText(p,third,"Count = 89","dirty");await AssertText(p,first,"Count = 28","dirty");
            // Native Bind is independently verified over two existing local
            // authorized snapshots. Project-declared target rebind retains
            // its separate explicit confirmed declaration semantics.
            That((await p.Eval("(()=>{const v=nativeViewCall('create',{id:"+J(obj)+",mode:'card',width:320,height:600,status:'local'});const b=nativeViewCall('bind',{view:v.view,id:"+J(other)+",status:'local'});const ok=b.info[1]==="+J(other)+"&&b.view===v.view&&b.labels[2].includes('89');nativeViewCall('close',{view:v.view});return ok&&nativeViewCall('stats').bound===1})()"))!.GetValue<bool>(),"'Bind' did not reuse actual local native View");
            await CloseView(p,first);
            That((await p.Eval("nativeViewCall('stats').views===2&&"+Native(secondInstance)+".handle==="+J(secondHandle)+"&&"+Mirror(secondInstance,"Count")+".input.value==='28'"))!.GetValue<bool>(),"'Close' discarded another View or canonical draft");
            first=await OpenView(p,card);
            That((await p.Eval(Native(first)+".handle!=="+J(firstHandle)+"&&"+Mirror(first,"Count")+".input.value==='28'&&recorded.filter(r=>r.path==='/api/read').length===1"))!.GetValue<bool>(),"'Reopen' did not reuse the local shared draft");
            // A separate peer change must preserve the local Count draft,
            // then ordinary direct Save updates every native projection.
            await q.Open(obj);await q.Save(obj,"Name","Peer name","Peer name");
            await p.Wait(Mirror(first,"Name")+".input.value==='Peer name'");await AssertText(p,first,"Count = 28","dirty");
            await p.Click(Mirror(secondInstance,"Count")+".actions.get('save')");
            await p.Wait(Mirror(first,"Count")+".field.saved.value===28&&!"+Mirror(first,"Count")+".field.dirty");
            await AssertText(p,first,"Count = 28","clean");await AssertText(p,secondInstance,"Count = 28","clean");
            await AssertText(q,qv,"Count = 28","clean");await AssertText(r,rv,"Count = 28","clean");
            That((await r.Eval(Mirror(rv,"Count")+".input.disabled"))!.GetValue<bool>(),"'Read-only' native projection granted write");
            await p.Click(Mirror(third,"Count")+".actions.get('save')");await p.Wait(Mirror(third,"Count")+".field.saved.value===89");
            await TargetOnly(p);
            That((await p.Eval("performance.getEntriesByType('resource').filter(e=>e.name.includes('/renderer/elementview/')).length==="+nativeRequests+"&&nativeViewCall('stats').views===3"))!.GetValue<bool>(),"'Warm' View operations reloaded compiled resources");
            if(server.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Warm compiled View/Save accessed original source/compiler/project DLL");
            }
            await p.Eval("rememberLayout()");
        }
        Same(source,original);That(Frames(store).Count==3,"Native View changed unrelated project history");
        // Reconnect the same browser context to a host that has withdrawn
        // the approved compiled module. Existing canonical controls survive,
        // native handles and the old executable client authority must not.
        await p.Wait("!connected");
        Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",null);
        ProbeServer noBundle;
        try{noBundle=await tools.Server(source,store,digest,resume:true,port:port,trace:true);}
        finally{Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",bundle);}
        await using(noBundle)
        {
            await p.Login(noBundle.Token("writerA"));
            await p.Wait("connected&&!nativeElementViewAvailable&&nativeElementViews.size===0&&nativeElementViewRuntime===null");
            await p.Wait(Mirror(first,"Count")+".input.value==='28'&&"+Mirror(third,"Count")+".input.value==='89'");
            That((await p.Eval("(async()=>{const r=await fetch('/renderer/elementview/"+approval+"/app.js');return r.status})()")).I()==404,"Withdrawn renderer remained served");
        }
        await p.Wait("!connected");
        await using(var server=await tools.Server(source,store,digest,resume:true,port:port,trace:true))
        {
            await p.Login(server.Token("writerA"));
            await p.Wait("viewInstances.size===3&&nativeElementViewRuntime&&nativeViewCall('stats').views===3",120);
            await AssertText(p,first,"Count = 28","clean");await AssertText(p,third,"Count = 89","clean");
            // Use the normal close path. Never navigate away from an
            // active session while restored documents are still loading.
            await p.Wait("!closeNeedsWarning()&&!unsettled()");
            await p.Click("document.querySelector('#disconnect')");
            await p.Wait("!connected&&document.querySelector('#workspace').hidden");
            Console.WriteLine("Compiled View session closed with three restored presentations");
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            Console.WriteLine("Compiled View workspace reopened");
            await p.Wait("viewInstances.size===3&&nativeElementViewRuntime&&nativeViewCall('stats').views===3",120);
            await AssertText(p,first,"Count = 28","clean");await AssertText(p,secondInstance,"Count = 28","clean");await AssertText(p,third,"Count = 89","clean");
            That((await p.Eval("[...viewInstances.values()].filter(v=>v.source.id==="+J(obj)+").every(v=>v.source===documents.get("+J(obj)+"))"))!.GetValue<bool>(),"'Restore' duplicated canonical data");
        }
        // Explicit project Build/Run stays separate from renderer prepare.
        var receipt=await Build(store,3,digest,"portable");
        try{That(receipt["executed"]!.GetValue<bool>(),"Explicit confirmed native Build/Run unavailable");}
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        Same(source,original);
        File.WriteAllText(Path.Combine(tools.Evidence,"elementview-performance.json"),J(new{host=Environment.OSVersion.Platform.ToString(),throttledPreparationMs=coldMs,pendingOrdinaryEditMs=pendingEditMs,preparedFirstViewMs=preparedFirstMs,warmSecondViewMs=warmMs,rendererTransferBytes=rendererBytes,
            method="actual authorized preload at 4MB/s then throttle removed; edit while pending, native handle count zero before first View; same-context cached first/second View; warm resource reload zero",bundleBytes=verified["bytes"]!.GetValue<long>()}));
        pass("actual precompiled browser WASM ElementView native Create/Bind/Poll/Layout/Labels/Input/Close over local shared canonical drafts, independent resize/close/reopen, peer and read-only projection, target-only Save, restart/restore, explicit native project Build/Run; zero warm server compiler/project DLL/source access");
        await CompiledPackForms();
    }
}
