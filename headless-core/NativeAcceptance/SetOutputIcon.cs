using System.Text.Json.Nodes;
using static Check;
sealed partial class Scenarios
{
    public async Task SetOutputIcon()
    {
        string source=Path.Combine(tools.Root,"native-set-output-icon"),store=source+"-store",graph=Id("FirstBody");
        const string icon="$node-icon:assign";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");
        string path=Path.Combine(source,"alpha","graph.json");
        var native=JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var assign=native["nodes"]!.AsArray().Single(node=>node!["id"]!.S()=="assign")!.AsObject();
        assign["local"]="counter";assign["outputLocal"]="counter";
        HostTools.WriteFixture(path,System.Text.Encoding.UTF8.GetBytes(native.ToJsonString()));
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await Monitor(p);
            await p.Save(graph,icon,"⚙","⚙");await q.Confirm(graph,icon,"⚙");
            await p.Wait("windows.get("+J(graph)+").card.querySelector('[data-pin-icon=assign]')?.textContent==='⚙'");
            That((await p.Eval("!windows.get("+J(graph)+").card.querySelector('[data-cell-icon=assign]')"))!.GetValue<bool>(), "Set icon changed action card instead of own output pin");
            That(Frames(store).Count==1,"Set own output icon not one presentation receipt");
            await TargetOnly(p);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Confirm(graph,icon,"⚙");
        }
        var result=await Build(store,1,digest,"portable",execute:true);
        try
        {
            var rebuilt=JsonNode.Parse(File.ReadAllText(Path.Combine(result["output"].S(),"alpha","graph.json")))!.AsObject()["nodes"]!.AsArray().Single(n=>n!["id"]!.S()=="assign")!;
            That(rebuilt["icon"]!.S()=="⚙"&&rebuilt["local"]!.S()=="counter"&&rebuilt["outputLocal"]!.S()=="counter","Native Set output identity changed");
        }
        finally{DeleteBuild(result,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native direct self-storage Set output icon (stored port), exact storage and execution contract, peer delta and offline Build/Run");
    }
}
