using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyScope()
    {
        const string graph="Integrated.Property::EvaluateBody",branch="$property-insert:box/guard:true:box/read",
            read="$property-insert:box/read:box/cell",reference="$property-insert:box/cell:box/write",
            snapshot="$property-consumer:box/consume:snapshot",alias="$property-consumer:box/consume:a";
        string source=Path.Combine(tools.Root,"native-property-scope"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-nested-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string State(string field)=>Page.State(graph,field);
        string Shape="JSON.stringify("+State("$graph")+".saved.graph)";
        string Nodes=State("$graph")+".saved.graph.nodes.find(n=>n.id==='box').graph.nodes";
        async Task Run(int value,int first,int second)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Replace("\r\n","\n").Contains($"skip=-1\nfirst={value}\nfirst-live={first}\nsecond-live={second}\nwrong-owner-refused",StringComparison.Ordinal),"Native nested branch/consumer execution differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        async Task<string> Option(Page p,string target,string kind)
        {
            await p.Wait(State(target)+"?.input.options.length>1");
            return (await p.Eval("[..."+State(target)+".input.options].map(o=>o.value).find(v=>v.startsWith('{')&&JSON.parse(v).kind==="+J(kind)+"&&JSON.parse(v).arguments.target.input==='target')"))!.S();
        }
        string branchSpec="",readSpec="",refSpec="",readId="",refId="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);
            await p.Wait(State("$graph")+".saved.graph.nodes.some(n=>n.id==='box')");
            await p.Wait(State(branch)+"?.input.options.length>1");
            string initial=(await p.Eval(Shape)).S();
            branchSpec=await Option(p,branch,"property-set");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(graph,branch,branchSpec,branchSpec);await q.Confirm(graph,branch,branchSpec);
            string branched=(await p.Eval(Shape)).S();
            That((await p.Eval(State("$graph")+".saved.graph.nodes[0].graph.edges.some(e=>e.from==='guard'&&e.port==='true'&&e.to==="+J(Parse(branchSpec)["id"].S())+")"))!.GetValue<bool>(),"Original branch port was not preserved");
            await p.Save(graph,branch,"$unconnected","$unconnected");await p.Wait(Shape+"==="+J(initial));
            await p.Save(graph,branch,branchSpec,branchSpec);await p.Wait(Shape+"==="+J(branched));
            await TargetOnly(p);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Ordinary nested branch editing accessed original/compiler/project DLL");
            }
        }
        await Run(3021,21,70);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await Monitor(p);await Monitor(q);
            readSpec=await Option(p,read,"property");refSpec=await Option(p,reference,"property-ref");
            readId=Parse(readSpec)["id"].S();refId=Parse(refSpec)["id"].S();
            await p.Save(graph,read,readSpec,readSpec);await q.Confirm(graph,read,readSpec);
            await p.Save(graph,reference,refSpec,refSpec);await q.Confirm(graph,reference,refSpec);
            string readTarget="$property-binding:box/"+readId+":target",refTarget="$property-binding:box/"+refId+":target",alternate=J(new{input="alternate"});
            await p.Save(graph,readTarget,alternate,alternate);await p.Save(graph,refTarget,alternate,alternate);
            string readBinding=J(new{node=readId}),refBinding=J(new{node=refId});
            // The output menu uses exact same-scope/typed/native candidates,
            // not raw node IDs from another scope.
            string card="windows.get("+J(graph)+").card";
            await p.Wait(State(snapshot)+"?.input.options.length>1&&"+State(alias)+"?.input.options.length>1");
            That((await p.Eval("[..."+State(alias)+".input.options].some(o=>o.value==="+J(refBinding)+")&&![..."+State(alias)+".input.options].some(o=>o.value==="+J(readBinding)+")"))!.GetValue<bool>(),"Value read incorrectly offered for live ref consumer");
            That((await p.Eval("!windows.get("+J(graph)+").fields.has('$property-consumer:box:target')"))!.GetValue<bool>(),"Private output leaked to outer scope");
            await p.Click(card+".querySelector("+J("[data-cell-id='box/"+readId+"'] [data-output-pin=return]")+")");
            await p.Click("document.querySelector("+J("[data-binding-field='"+snapshot+"']")+")");
            await p.Wait(State(snapshot)+".dirty&&"+State(snapshot)+".input.value==="+J(readBinding));
            await q.Input(graph,snapshot,readBinding);
            await Rebut(p,q,graph,snapshot,graph,snapshot,store);
            await q.Button(graph,snapshot,"초안 취소");await p.Button(graph,snapshot);await q.Confirm(graph,snapshot,readBinding);
            await p.Save(graph,alias,refBinding,refBinding);await q.Confirm(graph,alias,refBinding);
            await p.Wait(Nodes+".some(n=>n.id==='consume'&&n.arguments.a.node==="+J(refId)+"&&n.arguments.snapshot.node==="+J(readId)+")");
            int frames=Frames(store).Count;string exact=(await p.Eval(Shape)).S();
            await p.Input(graph,reference,"$unconnected");await p.Button(graph,reference);
            await p.Wait("!"+State(reference)+".pending&&"+State(reference)+".dirty");
            That(Frames(store).Count==frames&&(await p.Eval(Shape)).S()==exact,"Consumed reference removal changed confirmed graph");
            await p.Button(graph,reference,"초안 취소");
            await TargetOnly(p);Same(source,original);
        }
        await Run(7071,20,71);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Save(graph,alias,J(new{node="cell"}),J(new{node="cell"}));
            await p.Save(graph,snapshot,J(new{node="read"}),J(new{node="read"}));
            await p.Wait(Nodes+".some(n=>n.id==='consume'&&n.arguments.a.node==='cell'&&n.arguments.snapshot.node==='read')");
            string exact=(await p.Eval(Shape)).S();
            foreach(var (target,spec,id) in new[]{(reference,refSpec,refId),(read,readSpec,readId)})
            {
                await p.Save(graph,target,"$unconnected","$unconnected");await p.Wait(Nodes+".every(n=>n.id!=="+J(id)+")");
                await p.Save(graph,target,spec,spec);await p.Wait(Shape+"==="+J(exact));
            }
            await p.Confirm(graph,"$property-binding:box/"+readId+":target",J(new{input="alternate"}));
            await p.Confirm(graph,"$property-binding:box/"+refId+":target",J(new{input="alternate"}));
        }
        Directory.Move(source,source+"-offline");await Run(3021,21,70);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(graph);await p.Confirm(graph,branch,branchSpec);
            await p.Confirm(graph,read,readSpec);await p.Confirm(graph,reference,refSpec);
            await p.Confirm(graph,alias,J(new{node="cell"}));await p.Confirm(graph,snapshot,J(new{node="read"}));
        }
        Same(source+"-offline",original);
        pass("native nested property branch insertion/delete/Undo preserves explicit port and scope, new value/ref output typed consumer binding from actual pin menu, same-target rebuttal and consumed removal guard, real alternate instance behavior, exact restoration and source-offline replay");
    }
}
