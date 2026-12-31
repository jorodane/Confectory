using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeNestedRefFlow()
    {
        string source=Path.Combine(tools.Root,"native-nested-ref-flow"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$inner-flow:group/work",body="node:group/work",child="node:group/work/body";
        const string originalBody="n += 5; total = n * 2; return total + n;",newBody="n += 7; total = n * 2; return total + n;";
        await tools.Emit(source,"--emit-overlay-native-nested-ref-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(string expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Trim().Replace("\r\n","\n")==expected,"Native nested ref/out flow result differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string node=Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='group').graph.nodes.find(n=>n.id==='work')";
        async Task Flow(Page p,bool active)
        {
            await p.Confirm(graph,marker,active?"flow":"code");await p.Wait(node+".kind==="+J(active?"graph":"code"));
            if(active)await p.Wait(node+".graph.nodes.length===2&&"+node+".graph.nodes[0].forwardCallerStorage===true&&"+node+".graph.nodes[1].kind==='export'");
            await p.Wait(Page.State(graph,body)+".input.disabled==="+(active?"true":"false"));
        }
        const string before="plain=10,30,20\nagain=10,30,20\nalias=20,40",after="plain=12,36,24\nagain=12,36,24\nalias=24,48";
        await using(var baselineServer=await tools.Server(source,store,digest)) { }
        await Run(before);
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await ExpandNativeContract(p,graph,marker);await p.Confirm(graph,body,originalBody);
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(graph,marker,"flow");await q.Input(graph,body,newBody);await q.Close(graph);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Private flow draft sent");
            await p.Button(graph,marker);await q.Wait("documents.get("+J(graph)+").fields.get("+J(body)+").incoming?.needsDecision");
            await q.Open(graph);await q.Button(graph,body,"반박");await p.Wait(Pending(graph,marker));
            That(Frames(store).Count==0,"Rebutted private flow partly committed");await q.Button(graph,body,"초안 취소");
            await p.Button(graph,marker);await Flow(p,true);await p.Confirm(graph,child,originalBody);await r.Confirm(graph,child,originalBody);
            That(Frames(store).Count==1&&Frames(store).Single().Commit["Changes"]!.AsArray().Count==3,"Nested flow not one receipt");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Nested retained flow Save accessed source/compiler");
        }
        Directory.Move(source,source+"-offline");await Run(before);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await Flow(p,true);
            await p.Save(graph,marker,"code","code");await Flow(p,false);
        }
        await Run(before);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await Flow(p,false);
            await p.Save(graph,marker,"flow","flow");await Flow(p,true);await p.Save(graph,child,newBody,newBody);
            await p.Input(graph,marker,"code");await RejectSubmit(p,graph,marker,"code",store,"Invalid field value");await p.Confirm(graph,child,newBody);
        }
        await Run(after);Same(source+"-offline",original);
        pass("captured nested native ref/out action retained flow keeps qualified identities, same aliased storage and typed return, target-only closed draft rebuttal, one group, restart, grouped Undo/redo, stale child inverse refusal and actual Build/Run");
    }
}
