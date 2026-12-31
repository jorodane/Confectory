using static Check;

sealed partial class Scenarios
{
    public async Task NativePublicReturn()
    {
        string source=Path.Combine(tools.Root,"native-public-return"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$public-return:done";
        await tools.Emit(source,"--emit-overlay-native-public-return-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(int expected)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=result["stdout"].S();
                That(output.Contains("public-branch="+expected+";data=17",StringComparison.Ordinal)&&output.Contains("ordinary=17",StringComparison.Ordinal)&&
                    output.Split("public-action",StringSplitOptions.None).Length==3,"Public result did not preserve native ordinary return or execution: "+output);
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        string exit=Page.State(graph,"$graph")+".saved.graph.exits.done";
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await p.Confirm(graph,marker,"success");await r.Wait(Page.State(graph,marker)+".input.disabled");
            That((await p.Eval("[..."+Page.State(graph,marker)+".input.options].some(o=>o.value==='success'&&o.textContent==='완료')"))!.GetValue<bool>(),"Declared branch label not presented");
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(graph,marker,"failure");await q.Input(graph,marker,"none");await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,marker,"초안 취소");await p.Button(graph,marker);await p.Confirm(graph,marker,"failure");await r.Confirm(graph,marker,"failure");
            await r.Wait(exit+".executionBranch==='failure'&&"+exit+".value.constant===17");
            await p.Input(graph,marker,"none");await RejectSubmit(p,graph,marker,"not-declared",store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                 line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                 line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Public return Save opened source or compiler/project DLL");
        }
        Directory.Move(source,source+"-offline");await Run(13);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Confirm(graph,marker,"failure");
            await p.Button(graph,marker,"값 그룹 Undo 저장");await p.Confirm(graph,marker,"success");
            await p.Wait(exit+".executionBranch==='success'&&"+exit+".value.constant===17");
        }
        await Run(7);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Save(graph,marker,"none","none");await p.Wait(exit+".value.constant===17");
        }
        await Run(0);Same(source+"-offline",original);
        pass("native existing public execution return selection preserves ordinary return and IInvoke, stable branch names/IDs, target-only rebuttal, invalid branch refusal, restart, Undo and actual IExecutionInvoke Build/Run");
    }
}
