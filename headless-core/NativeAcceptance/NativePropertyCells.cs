using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyCells()
    {
        const string graph="Integrated.Property::EvaluateBody",owner="Integrated.Property::Monster",field="node:consume";
        const string prior="a += 1; return snapshot * 100 + a;",next="a += 5; return snapshot * 100 + a;";
        string source=Path.Combine(tools.Root,"native-property-cells"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        // Wrong field contract and wrong receiver type must fail at import,
        // not after a browser accepted a graph or through a fallback build.
        foreach(bool hash in new[]{true,false})
        {
            string broken=source+(hash?"-hash":"-target");
            await tools.Emit(broken,"--emit-overlay-native-property-fixture");
            var candidate=Parse(File.ReadAllText(Path.Combine(broken,"graph.json")));
            if(hash)candidate["nodes"]![1]!["fieldContractHash"]=new string('0',64);
            else candidate["nodes"]![1]!["arguments"]!["target"]=Parse(J(new{input="enabled"}));
            Write(broken,"graph.json",candidate.ToJsonString());var bytes=Snapshot(broken);
            await tools.Refuse("--inspect-overlay-reconstruction",broken,Path.Combine(broken,"project.cproj"),broken+"-store","--integrated");
            That(!Directory.Exists(broken+"-store"),"Invalid native property graph created store");Same(broken,bytes);
        }
        async Task Run(int snapshot,int live)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string stdout=receipt["stdout"].S().Replace("\r\n","\n");
                That(stdout.Contains($"skip=-1\nfirst={snapshot*100+live}\nfirst-live={live}\nsecond-live=70\nwrong-owner-refused",StringComparison.Ordinal),
                    "Actual branch/read/set/ref instance behavior differs: "+stdout);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            await p.Open(graph);await r.Open(graph);await p.Open(owner);
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.filter(n=>n.kind.startsWith('property')).length===3");
            string selector="windows.get("+J(graph)+").card.querySelector(";
            foreach(var (id,kind) in new[]{("read","property"),("cell","property-ref"),("write","property-set")})
            {
                string box=selector+J("[data-cell-id='"+id+"']")+")";
                await p.Wait(box+"?.dataset.kind==="+J(kind)+"&&"+box+".dataset.propertyOwner==="+J(owner));
                That((await p.Eval(box+".textContent.includes('런타임 인스턴스')"))!.GetValue<bool>(),"Property receiver mislabeled");
            }
            await p.Confirm(graph,field,prior);await p.Confirm(owner,"health",999);
            var preview=await p.Eval("(async()=>await call('/api/preview',{id:"+J(graph)+"}))()");
            That(preview!["body"].S().Contains("StrongBox",StringComparison.Ordinal)||preview["members"].S().Contains("StrongBox",StringComparison.Ordinal),"Native ref lowering not exposed");
            That(Frames(store).Count==0,"Opening native property graph changed revision");
        }
        await Run(10,21);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await p.Open(owner);await r.Open(owner);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await q.Input(graph,field,prior+" // peer draft");await p.Input(graph,field,next);
            await Rebut(p,q,graph,field,graph,field,store);
            await q.Button(graph,field,"초안 취소");await p.Button(graph,field);await r.Confirm(graph,field,next);await p.Confirm(graph,field,next);
            string binding="$property-binding:write:value",replacement=J(new{input="replacement"}),
                receiver="$property-binding:read:target",alternate=J(new{input="alternate"});
            await p.Wait(Page.State(graph,binding)+".input.options.length===2");
            await q.Wait(Page.State(graph,receiver)+".input.options.length===2");
            await q.Input(graph,receiver,alternate);
            await p.Save(graph,binding,replacement,replacement);await r.Confirm(graph,binding,replacement);
            That((await q.Eval(Page.State(graph,receiver)+".dirty&&"+Page.State(graph,receiver)+".input.value==="+J(alternate)))!.GetValue<bool>(),
                "Disjoint binding confirmation erased local receiver draft");
            // Actual same-target overlap still needs the client's explicit
            // rebuttal; after cancelling its own draft, the prior author
            // can proceed without self-review.
            await p.Input(graph,receiver,alternate);
            await Rebut(q,p,graph,receiver,graph,receiver,store);
            await p.Button(graph,receiver,"초안 취소");await q.Button(graph,receiver);
            await r.Confirm(graph,receiver,alternate);await q.Confirm(graph,receiver,alternate);
            await ProposeRefusal(p,owner,"schema:field:Vitals:Unsafe",0,409,"property_contract_migration_required");
            await p.Save(owner,"health","1234",1234);await r.Confirm(owner,"health",1234);
            await TargetOnly(p);await TargetOnly(q);That(Frames(store).Count==4,"Expected exactly four independent durable edits");Same(source,original);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Ordinary property editor Save accessed original or compiler/project DLL");
            }
        }
        Directory.Move(source,source+"-offline");await Run(70,35);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Open(owner);
            await p.Confirm(graph,field,next);await p.Confirm(owner,"health",1234);
            await p.Confirm(graph,"$property-binding:read:target",J(new{input="alternate"}));
            await p.Confirm(graph,"$property-binding:write:value",J(new{input="replacement"}));
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.kind==='property-ref')");
        }
        Same(source+"-offline",original);
        pass("native imported property read/set/ref cells and explicit receiver binding presentation, stale contract and wrong typed receiver refused, actual skipped branch and live ref alias to instance, independent runtime instance unchanged, wrong owner refused, target-only confirmed body, typed property binding and data edits with peer draft retention, zero ordinary source/compiler and source-offline restart and Build");
    }
}
