using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyValues()
    {
        const string graph="Integrated.Values::EvaluateBody",owner="Integrated.Values::Monster",presence="$property-presence:set_detail";
        string source=Path.Combine(tools.Root,"native-property-values"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-value-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        foreach(bool arrayRef in new[]{true,false})
        {
            string broken=source+(arrayRef?"-array-ref":"-wrong-nominal");
            await tools.Emit(broken,"--emit-overlay-native-property-value-fixture");
            var g=Parse(File.ReadAllText(Path.Combine(broken,"graph.json")));
            if(arrayRef)g["nodes"]![1]!["kind"]="property-ref";
            else g["nodes"]![2]!["arguments"]!["value"]=Parse(J(new{input="wrong"}));
            Write(broken,"graph.json",g.ToJsonString());var bytes=Snapshot(broken);
            await tools.Refuse("--inspect-overlay-reconstruction",broken,Path.Combine(broken,"project.cproj"),broken+"-store","--integrated");
            That(!Directory.Exists(broken+"-store"),"Unsupported native property contract admitted");Same(broken,bytes);
        }
        async Task Run(int value,int detail)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Replace("\r\n","\n").Contains($"value={value}\narray-same=True\ndetail={detail}\nstruct-array-same=True\nwrong-array-refused\nwrong-struct-refused",StringComparison.Ordinal),"Actual native array/struct property ABI differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.id==='read_samples'&&n.signature.return==='int[]')");
            That((await p.Eval("windows.get("+J(graph)+").card.querySelector('[data-cell-id=read_detail]').textContent.includes('Confectory.Information.')"))!.GetValue<bool>(),"Nominal property signature not displayed");
            await p.Wait(Page.State(graph,presence)+"?.input.options.length===2");
            await p.Open(owner);
            await p.Confirm(owner,"$path:detail/n",Datum(true,"5"));
            await p.Save(owner,"$path:detail/n","123",Datum(true,"123"));
            await p.Save(owner,"$data:samples","[88,89]",Datum(true,"[88,89]"));
        }
        await Run(30,7);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Save(graph,presence,"$unconnected","$unconnected");
        }
        await Run(26,3); // single compound value remains original, arrays unchanged
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Save(graph,presence,"$included","$included");
        }
        Same(source,original);Directory.Move(source,source+"-offline");await Run(30,7);
        Same(source+"-offline",original);
        pass("native primitive array and compound struct/struct-array property read/set, actual exact CLR nominal identity and reference-preserving arrays, unsupported array ref and same-shape wrong struct refusal, integrated declaration data isolation, deletion/Undo and source-offline Build");
    }
}
