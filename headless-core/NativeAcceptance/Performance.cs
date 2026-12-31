using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    record PerfCase(string Source,Dictionary<string,string> Original);
    record PerfRun(int LocalObjects,Dictionary<string,double[]> Samples,Dictionary<string,int>? Trace);
    static JsonNode Stats(double[] raw)
    {
        var sorted=raw.Order().ToArray();int n=sorted.Length;
        return JsonSerializer.SerializeToNode(new{n,median=Math.Round((sorted[(n-1)/2]+sorted[n/2])/2,3),
            p95_nearest_rank=Math.Round(sorted[(int)Math.Ceiling(.95*n)-1],3),samples=raw.Select(x=>Math.Round(x,3)).ToArray()})!;
    }
    public async Task Performance(Action<string> record)
    {
        var cases=new Dictionary<int,PerfCase>();
        foreach(int count in new[]{10,400})
        {
            string source=Path.Combine(tools.Root,"perf-"+count+"-source");await tools.Emit(source);
            string folder=Path.Combine(source,"perf");Directory.CreateDirectory(folder);
            HostTools.WriteFixtureText(Path.Combine(folder,"schema.celem"),"schema Integrated.App::Perfdata { field Count single general int; field Label single general string; }");
            var declarations=new List<string>{"element Perfdata schema \"perf/schema.celem\";"};
            for(int i=0;i<count;i++)
            {
                string name=$"Perf{i:0000}";
                declarations.Add($"element {name} object \"perf/{name}.celem\";");
                HostTools.WriteFixtureText(Path.Combine(folder,name+".celem"),$"object Integrated.App::{name} {{ use schema Integrated.App::Perfdata; data Count = {i}; data Label = \"unchanged\"; }}");
            }
            string project=Path.Combine(source,"project.cproj"),text=File.ReadAllText(project);
            HostTools.WriteFixtureText(project,text[..text.LastIndexOf('}')]+ "\n"+string.Join("\n",declarations)+"\n}");
            cases.Add(count,new(source,Snapshot(source)));
        }
        var runs=new List<PerfRun>();int iteration=0;
        foreach(int count in new[]{10,400,400,10})runs.Add(await Perf(cases[count],count,iteration++.ToString(),false));
        var audits=new List<Dictionary<string,int>>();var auditTraces=new List<string>();
        if(OperatingSystem.IsLinux())
        {
            foreach(int count in new[]{10,400})audits.Add((await Perf(cases[count],count,"audit",true,auditTraces)).Trace!);
            // A cumulative run's evidence directory also contains earlier
            // explicit Build/Run and approved WASM renderer traces. Only
            // the four actually owned performance edit/restart processes
            // are relevant to this ordinary-Save audit.
            That(auditTraces.Count==4&&auditTraces.Distinct(StringComparer.Ordinal).Count()==4,"Missing distinct performance edit/restart trace receipts");
            record("TRACE performance: four exact edit/restart traces; earlier sections excluded");
            foreach(string trace in auditTraces)
            {
                var lines=File.ReadAllLines(trace);
                That(lines.Count(x=>x.Contains("execve(",StringComparison.Ordinal))==1,"Unexpected compiler/process launch in editing host trace");
                That(!lines.Any(x=>x.Contains("csc.dll",StringComparison.Ordinal)||(x.Contains(".dll",StringComparison.Ordinal)&&x.Contains(tools.Root,StringComparison.Ordinal))),"Unexpected project DLL open during edit/restart");
            }
            pass("Linux owned-process syscall audit: no compiler process or project DLL opens; no original source opens after readiness");
        }
        var summary=new JsonObject();
        foreach(int count in new[]{15,405})
        {
            var chosen=runs.Where(r=>r.LocalObjects==count).ToArray();var stats=new JsonObject();
            foreach(string key in chosen[0].Samples.Keys)stats[key]=Stats(chosen.SelectMany(r=>r.Samples[key]).ToArray());
            summary[count.ToString()]=stats;
            record("PERF "+count+" local objects: "+string.Join(", ",stats.Select(x=>$"{x.Key} median={x.Value!["median"]!.ToJsonString()} p95={x.Value["p95_nearest_rank"]!.ToJsonString()}")));
        }
        That(runs.SelectMany(r=>r.Samples["journal_frame_bytes"]).Distinct().Count()==1,"Frame size depends on unrelated objects");
        That(runs.SelectMany(r=>r.Samples["warm_open_response_bytes"]).Distinct().Count()==1,"Selected response size depends on unrelated objects");
        File.WriteAllText(Path.Combine(tools.Evidence,"integrated-performance.json"),
            JsonSerializer.Serialize(new{host=Environment.OSVersion.Platform.ToString(),method="native CDP DOM MutationObserver and Resource Timing, reverse-order runs; separate Linux syscall audit",
                linux_audits_small_large=OperatingSystem.IsLinux()?audits:null,runs,summary},new JsonSerializerOptions{WriteIndented=true}));
        pass("integrated 15/405-object timing, same six panels, single-field confirmed frames and restart");
    }
    async Task<PerfRun> Perf(PerfCase fixture,int count,string iteration,bool audit,List<string>? auditTraces=null)
    {
        string source=fixture.Source,store=Path.Combine(tools.Root,$"perf-{count}-{iteration}-store");
        var (digest,approvalMs)=await tools.Inspect(source,store);
        var ids=Enumerable.Range(0,6).Select(i=>Id($"Perf{i:0000}")).ToArray();
        var samples=new Dictionary<string,List<double>>();
        void Add(string key,double value){if(!samples.TryGetValue(key,out var values))samples[key]=values=[];values.Add(value);}
        Add("approval_ms",approvalMs);int saves=audit?2:6;string? trace;long traceOffset=0;
        string baseline=Path.Combine(store,"baseline.json");string baselineHash;
        await using(var server=await tools.Server(source,store,digest,trace:audit))
        {
            Add("admission_ms",server.Admission);Add("save_dispatch_prepare_ms",server.SaveDispatchPrepareMs);trace=server.Trace;if(trace is not null)traceOffset=new FileInfo(trace).Length;
            baselineHash=Convert.ToHexString(SHA256.HashData(ReadObservedBytes(baseline)));Add("baseline_bytes",new FileInfo(baseline).Length);
            await using var p=await browser.NewPage(server.Url);await using var q=await browser.NewPage(server.Url);
            await p.Eval("performance.setResourceTimingBufferSize(4096)");
            await p.Fill("document.querySelector('#token')",server.Token("writerA"));
            var connect=await p.Timed(Page.WorkspaceReady,"document.querySelector('#connect').click()");
            Add("connect_ms",connect["ms"].D());var connectResources=await Resources(p,connect["start"].D(),"/api/connect");
            Add("connect_response_bytes",connectResources.Single()["bytes"].D());
            await q.Login(server.Token("reader"));await q.Open(ids[0]);
            string firstReady=Page.State(ids[0],"Count")+"&&!"+Page.State(ids[0],"Count")+".input.disabled";
            var first=await p.Timed(firstReady,Page.OpenAction(ids[0]));Add("first_editable_ms",first["ms"].D());Add("first_read_response_bytes",(await Resources(p,first["start"].D(),"/api/read")).Single()["bytes"].D());
            await p.Input(ids[0],"Count","42");await p.Input(ids[0],"Count","0");await p.Close(ids[0]);
            string allReady=J(ids)+".every(id=>windows.get(id)?.fields.has('Count')&&!windows.get(id).fields.get('Count').input.disabled)";
            string openAll="for(const id of "+J(ids)+"){document.querySelector('#objects').value=id;document.querySelector('#open').click()}";
            Add("six_parallel_editable_ms",(await p.Timed(allReady,openAll))["ms"].D());
            for(int i=0;i<saves;i++)
            {
                await p.Close(ids[5]);
                var opened=await p.Timed(Page.State(ids[5],"Count")+"&&!"+Page.State(ids[5],"Count")+".input.disabled",Page.OpenAction(ids[5]));
                Add("warm_reopen_ms",opened["ms"].D());
                var reopenRequests=await p.Eval("performance.getEntriesByType('resource').filter(r=>r.startTime>="+opened["start"].D().ToString("R",CultureInfo.InvariantCulture)+"&&['/api/read','/api/close'].includes(new URL(r.name).pathname)).length");
                That(reopenRequests.I()==0,"Cached reopen performed network read");Add("warm_open_response_bytes",0);
                int value=100+i;
                await q.Eval("(()=>{window.perfPeer=null;const obs=new MutationObserver(()=>{if("+Page.State(ids[0],"Count")+".saved.value==="+value+"){window.perfPeer=performance.timeOrigin+performance.now();obs.disconnect()}});obs.observe(document.body,{subtree:true,childList:true,attributes:true,characterData:true})})()");
                await p.Input(ids[0],"Count",value.ToString());
                That((await q.Eval(Page.State(ids[0],"Count")+".saved.value")).I()!=value,"Draft leaked");
                string state=Page.State(ids[0],"Count");
                var saved=await p.Timed(state+".saved.value==="+value+"&&!"+state+".input.disabled&&!"+state+".dirty",state+".save.click()");
                Add("save_ui_ms",saved["ms"].D());
                var resources=await Resources(p,saved["start"].D(),"/api/submit");
                var submit=resources.Single(r=>r["path"].S()=="/api/submit");
                var propose=resources.Single(r=>r["path"].S()=="/api/propose");
                double ack=submit["end"].D()-saved["start"].D();
                Add("save_durable_ack_ms",ack);
                Add(i==0?"first_save_ui_ms":"warm_save_ui_ms",saved["ms"].D());
                Add(i==0?"first_save_durable_ack_ms":"warm_save_durable_ack_ms",ack);
                Add("save_response_bytes",submit["bytes"].D()+propose["bytes"].D());
                await q.Wait("window.perfPeer!==null");Add("peer_visible_ms",(await q.Eval("window.perfPeer")).D()-saved["epoch"].D());
                await q.Confirm(ids[0],"Count",value);
                That((await p.Eval(Page.State(ids[1],"Count")+".input.value")).S()=="1"&&(await p.Eval(Page.State(ids[0],"Label")+".input.value")).S()=="unchanged","Other field changed");
            }
        }
        That(baselineHash==Convert.ToHexString(SHA256.HashData(ReadObservedBytes(baseline))),"Baseline bytes changed");
        var frames=Frames(store);That(frames.Count==saves,"Unexpected perf journal records");
        for(int i=0;i<frames.Count;i++)
        {
            var change=frames[i].Commit["Changes"]!.AsArray().Single()!;
            That(change["Target"]!["ObjectId"].S()==ids[0]&&change["Target"]!["FieldId"].S()=="Count"&&change["BaseVersion"].I()==i+1&&change["Value"].I()==100+i,"Unexpected perf delta");
            Add("journal_frame_bytes",frames[i].Size);
        }
        Same(source,fixture.Original);
        Dictionary<string,int>? traceResult=null;
        if(trace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset)).Split('\n');
            int original=lines.Count(x=>x.Contains(source+"/",StringComparison.Ordinal)||x.Contains(source+"\"",StringComparison.Ordinal));
            int executions=lines.Count(x=>x.Contains("execve(",StringComparison.Ordinal));
            int dlls=lines.Count(x=>x.Contains(".dll",StringComparison.Ordinal)&&x.Contains(tools.Root,StringComparison.Ordinal));
            That(original==0&&executions==0&&dlls==0&&!lines.Any(x=>x.Contains("csc.dll",StringComparison.Ordinal)),"Warm trace unexpectedly reopened source or compiler");
            traceResult=new(){{"original_source_open_calls",original},{"compiler_execve",executions},{"project_dll_open_calls",dlls}};
        }
        string? resumeTrace;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:audit))
        {
            resumeTrace=server.Trace;await using var reader=await Login(server,"reader");await reader.Open(ids[0]);await reader.Confirm(ids[0],"Count",99+saves);
        }
        if(resumeTrace is not null)That(!File.ReadAllText(resumeTrace).Contains(source+"/",StringComparison.Ordinal),"Restart read original source");
        if(auditTraces is not null)
        {
            That(audit&&trace is not null&&resumeTrace is not null,"Performance trace receipt unavailable");
            auditTraces.Add(trace!);auditTraces.Add(resumeTrace!);
        }
        return new(count+5,samples.ToDictionary(x=>x.Key,x=>x.Value.ToArray()),traceResult);
    }
    static async Task<JsonNode[]> Resources(Page page,double start,string endpoint)
    {
        string time=start.ToString("R",CultureInfo.InvariantCulture);
        string filter="performance.getEntriesByType('resource').filter(r=>r.startTime>="+time+"&&new URL(r.name).pathname.startsWith('/api/'))";
        await page.Wait(filter+".some(r=>new URL(r.name).pathname==="+J(endpoint)+")");
        var records=(await page.Eval(filter+".map(r=>({path:new URL(r.name).pathname,bytes:r.decodedBodySize,end:r.responseEnd}))"))!.AsArray().Select(x=>x!).ToArray();
        return endpoint=="/api/submit"?records:records.Where(x=>x["path"].S()==endpoint).ToArray();
    }
}
