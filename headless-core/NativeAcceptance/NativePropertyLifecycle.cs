using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyLifecycle()
    {
        const string graph="Integrated.Property::EvaluateBody",write="$property-presence:write",
            setter="$property-insert:write:consume",reader="$property-insert:read:cell",reference="$property-insert:cell:write";
        string source=Path.Combine(tools.Root,"native-property-lifecycle"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(int first,int live,int second)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Replace("\r\n","\n").Contains($"skip=-1\nfirst={first}\nfirst-live={live}\nsecond-live={second}\nwrong-owner-refused",StringComparison.Ordinal),"Runtime property lifecycle result: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        async Task<string> Option(Page page,string field,string kind)
        {
            await page.Wait(Page.State(graph,field)+"?.input.options.length>1");
            return (await page.Eval("[..."+Page.State(graph,field)+".input.options].map(o=>o.value).find(v=>v.startsWith('{')&&JSON.parse(v).kind==="+J(kind)+"&&JSON.parse(v).field==='health'&&JSON.parse(v).arguments.target.input==='target')"))!.S();
        }
        string setSpec="",readSpec="",refSpec="",inserted="";
        string Shape="JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)";
        string originalGraph="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await Monitor(p);await Monitor(q);
            await p.Wait(Page.State(graph,write)+"?.input.options.length===2");
            originalGraph=(await p.Eval(Shape)).S();
            That((await p.Eval("!windows.get("+J(graph)+").fields.has('$property-presence:read')&&!windows.get("+J(graph)+").fields.has('$property-presence:cell')"))!.GetValue<bool>(),"Dependent property output exposed deletion");
            await ProposeRefusal(p,graph,"$property-presence:cell",0,403);
            await p.Save(graph,write,"$unconnected","$unconnected");await q.Confirm(graph,write,"$unconnected");
            // The scalar removal receipt and asynchronous native graph
            // projection have independent arrival boundaries. Assert both
            // clients observe the graph removal, rather than sampling the
            // previous graph during the receipt/render interval.
            foreach(var page in new[]{p,q})
                await page.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.every(n=>n.id!=='write')");
            Same(source,original);
        }
        await Run(1011,11,70);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(graph,write,"$included","$included");await q.Confirm(graph,write,"$included");
            await p.Wait(Shape+"==="+J(originalGraph));
            setSpec=await Option(p,setter,"property-set");readSpec=await Option(p,reader,"property");refSpec=await Option(p,reference,"property-ref");
            inserted=Parse(setSpec)["id"].S();
            // A still-connected peer's unsaved binding is part of the
            // structural dependency scope and must not silently disappear.
            await q.Input(graph,"$property-binding:write:value",J(new{input="replacement"}));
            await p.Input(graph,write,"$unconnected");await Rebut(p,q,graph,write,graph,write,store);
            await p.Button(graph,write,"초안 취소");await q.Button(graph,"$property-binding:write:value","초안 취소");
            await p.Save(graph,setter,setSpec,setSpec);
            await q.Confirm(graph,setter,setSpec);
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.id==="+J(inserted)+")");
            // Read and ref insertion on distinct original serial edges.
            await p.Save(graph,reader,readSpec,readSpec);await p.Save(graph,reference,refSpec,refSpec);
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.length===8");
            await TargetOnly(p);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&!warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary lifecycle Save accessed original/compiler/project DLL");
            }
            Same(source,original);
        }
        await Run(1031,31,70);
        string binding="$property-binding:"+inserted+":target",alternate=J(new{input="alternate"});
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Save(graph,binding,alternate,alternate);
            // A scalar binding acknowledgement precedes the native graph
            // projection. Snapshot only after the exact receiver is visible.
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==="+J(inserted)+").arguments.target.input==='alternate'");
            string exact=(await p.Eval(Shape)).S();
            await p.Save(graph,setter,"$unconnected","$unconnected");
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.every(n=>n.id!=="+J(inserted)+")");
            await p.Save(graph,setter,setSpec,setSpec);await p.Wait(Shape+"==="+J(exact));
            await p.Confirm(graph,binding,alternate);
            // Delete and restore the remaining generated read/ref nodes too.
            foreach(var (target,spec) in new[]{(reader,readSpec),(reference,refSpec)})
            {await p.Save(graph,target,"$unconnected","$unconnected");await p.Save(graph,target,spec,spec);}
            await p.Wait(Shape+"==="+J(exact));Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await Run(1021,21,30);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(graph);await p.Confirm(graph,binding,alternate);
            await p.Confirm(graph,setter,setSpec);await p.Confirm(graph,reader,readSpec);await p.Confirm(graph,reference,refSpec);
        }
        Same(source+"-offline",original);
        pass("native property read/set/ref cell insertion, safe delete and exact grouped restoration, dependent output refusal, overlapping binding draft rebuttal, retained edited receiver on Undo, real runtime effects and restart, zero ordinary source/compiler");
    }
}
