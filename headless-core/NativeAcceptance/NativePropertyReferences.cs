using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyReferences()
    {
        const string graph="Integrated.LiveReference::EvaluateBody",binding="$property-binding:read_health:target";
        string source=Path.Combine(tools.Root,"native-property-references"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-reference-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string broken=source+"-bad";await tools.Emit(broken,"--emit-overlay-native-property-reference-fixture");
        var candidate=Parse(File.ReadAllText(Path.Combine(broken,"graph.json")));
        candidate["nodes"]![6]!["arguments"]!["target"]=Parse(J(new{node="read_foreign"}));
        Write(broken,"graph.json",candidate.ToJsonString());var bad=Snapshot(broken);
        await tools.Refuse("--inspect-overlay-reconstruction",broken,Path.Combine(broken,"project.cproj"),broken+"-store","--integrated");
        That(!Directory.Exists(broken+"-store"),"Unrelated live reference schema admitted");Same(broken,bad);
        async Task Run(int expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Replace("\r\n","\n").Contains($"health={expected}\npeer-same=True\npeers-same=True\nforeign-refused\nforeign-array-refused\nunchanged=True\nlive-array=True",StringComparison.Ordinal),
                "Native live reference identity or schema validation differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string state=Page.State(graph,binding),chosen=J(new{node="read_peer"}),wrong=J(new{node="read_foreign"});
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Wait(state+"?.input.options.length>1");
            That((await p.Eval("[..."+state+".input.options].some(o=>o.value==="+J(chosen)+")&&![..."+state+".input.options].some(o=>o.value==="+J(wrong)+")"))!.GetValue<bool>(),
                "Native same-CLR-object but wrong schema option was offered");
        }
        await Run(10);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            await p.Open(graph);await r.Open(graph);await Monitor(p);
            await p.Click("windows.get("+J(graph)+").card.querySelector('[data-cell-id=read_peer] [data-output-pin=return]')");
            await p.Click("document.querySelector("+J("[data-binding-field='"+binding+"']")+")");
            await p.Wait(state+".dirty&&"+state+".input.value==="+J(chosen));
            await p.Button(graph,binding);await r.Confirm(graph,binding,chosen);await p.Confirm(graph,binding,chosen);
            await TargetOnly(p);Same(source,original);
        }
        Directory.Move(source,source+"-offline");await Run(70);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(graph);await p.Confirm(graph,binding,chosen);
        }
        Same(source+"-offline",original);
        pass("native single and multiple live ObjectModel reference read/set and actual instance/array identity, unrelated schema rejection before admission and native runtime bad-value refusal, confirmed reference output becomes actual property receiver through typed pin, restart and Build");
    }
}
