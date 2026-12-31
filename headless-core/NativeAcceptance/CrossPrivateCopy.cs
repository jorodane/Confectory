using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task<string> CrossCopyChoice(Page page,string graph,string source,string scope,string from,string to)
    {
        string state=Page.State(graph,"$cell-relocate");
        string select="[..."+state+".input.options].map(o=>o.value).find(v=>{try{const c=JSON.parse(v);return c.op==='copy'&&c.source==="+J(source)+"&&c.scope==="+J(scope)+"&&c.from==="+J(from)+"&&c.to==="+J(to)+"&&c.version==="+state+".saved.version}catch{return false}})";
        await page.Wait(select+"!==undefined");return (await page.Eval(select)).S();
    }
    public async Task CrossPrivateCopy()
    {
        string source=Path.Combine(tools.Root,"cross-private-copy"),store=source+"-store",graph=Id("FirstBody"),marker="$cell-relocate";
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string other="",clone="",nested="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await p.Viewport(1900,2200);
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await p.Fill("document.querySelector('#workspace-mode')","grid");
            await p.Save(graph,"node:after",LogBody("root marker"),LogBody("root marker"));
            await p.Save(graph,"node:group/inner",LogBody("private marker"),LogBody("private marker"));
            string slot="insert:after:exit:return";
            await CompoundDraft(p,graph,slot,LogBody("other A"),LogBody("other B"));
            await p.Button(graph,slot);await r.Confirm(graph,slot,CompoundValue(LogBody("other A"),LogBody("other B")));
            other=Order(await Graph(r,graph,"group",2))[^1];
            await p.Save(graph,"$node-icon:after","★","★");await p.Save(graph,"$node-icon:group/inner","◆","◆");
            await p.Save(graph,"$node-icon:group","◎","◎");
            string move=await CrossCopyChoice(p,graph,"after","group","inner","tail");
            await Monitor(p);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string row="windows.get("+J(graph)+").card";
            string handle=row+".querySelector('[data-cell-id=after] [data-cell-drag=copy]')";
            string dest=row+".querySelector('[data-edge-scope=group][data-edge-from=inner][data-edge-to=tail]')";
            int before=Frames(store).Count;
            await p.Wait(handle+"?.hidden===false&&"+handle+".disabled===false");
            await p.PointerDragTo(handle,dest);
            await p.Wait(Page.State(graph,marker)+".dirty&&"+Page.State(graph,marker)+".input.value==="+J(move));
            That(Frames(store).Count==before&&(await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Cross-scope copy drag was not local");
            var invalid=Parse(move).AsObject();invalid["source"]="before";
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Native movement/copy dependency or exact source/destination is incompatible; draft retained",409);
            await p.Button(graph,marker);await r.Confirm(graph,marker,move);
            var projected=await Graph(r,graph,"group",3);
            clone=Order(Node(projected,"group")["graph"]!)[1];
            That(clone!="after"&&Order(projected).Contains("after"),"Cross-private copy replaced original");
            await p.Confirm(graph,"node:group/"+clone,LogBody("root marker"));
            await r.Confirm(graph,"$node-icon:group/"+clone,"★");
            await p.Save(graph,"$node-icon:group/"+clone,"🌿","🌿");await r.Confirm(graph,"$node-icon:group/"+clone,"🌿");
            await ProposeRefusal(p,graph,"group",1,409,"mixed_topology_active");
            string outOf=await CrossCopyChoice(p,graph,"group/inner","","after",other);
            await p.Save(graph,marker,outOf,outOf);
            projected=await Graph(r,graph,"group",4);
            string rootCopy=Order(projected)[3];
            await p.Confirm(graph,"node:"+rootCopy,LogBody("private marker"));
            await r.Confirm(graph,"$node-icon:"+rootCopy,"◆");
            string whole=await CrossCopyChoice(p,graph,"group",other,"first","second");
            await p.Save(graph,marker,whole,whole);
            projected=await Graph(r,graph,"group",5);
            var child=Node(projected,other)["graph"]!;nested=Order(child)[1];
            var copied=Node(child,nested)["graph"]!;var leaves=Order(copied);
            That(leaves.Length==3&&!leaves.Contains("inner")&&!leaves.Contains(clone),"Cross-private compound did not remap descendant identities");
            await p.Confirm(graph,"node:"+other+"/"+nested+"/"+leaves[1],LogBody("root marker"));
            await r.Confirm(graph,"$node-icon:"+other+"/"+nested,"◎");
            await r.Confirm(graph,"$node-icon:"+other+"/"+nested+"/"+leaves[0],"◆");
            await r.Confirm(graph,"$node-icon:"+other+"/"+nested+"/"+leaves[1],"🌿");
            await r.Confirm(graph,"$node-icon:after","★");
            await p.Save(graph,"node:"+other+"/"+nested+"/"+leaves[1],LogBody("nested latest"),LogBody("nested latest"));
            await TargetOnly(p);Same(source,original);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Cross-private copy Save accessed original/compiler/DLL");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool copied)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=receipt["stdout"].S();
                That(output.Contains("first=11",StringComparison.Ordinal)&&output.Split("root marker",StringSplitOptions.None).Length==(copied?3:2)&&
                    output.Split("private marker",StringSplitOptions.None).Length==(copied?4:2)&&output.Contains("nested latest",StringComparison.Ordinal)==copied,"Native cross-scope output: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            for(int i=6;i<=8;i++)
            {
                string undo=await RelocationChoice(p,graph,"undo","","","");
                await p.Save(graph,marker,undo,undo);await Graph(p,graph,"group",i);
            }
            var restored=await Graph(p,graph,"group",8);
            await p.Confirm(graph,"$node-icon:after","★");await p.Confirm(graph,"$node-icon:group/inner","◆");
            That(Order(restored).SequenceEqual(["before","group","after",other])&&Order(Node(restored,"group")["graph"]!).SequenceEqual(["inner","tail"])&&
                Order(Node(restored,other)["graph"]!).SequenceEqual(["first","second"]),"Grouped Undo failed to restore exact scopes");
        }
        await Run(false);Same(source+"-offline",original);
        pass("native independent code copy and confirmed icon snapshot into/out of private scope and compound copy into another private scope; actual local drag, typed boundary refusal, remapped descendants and grouped source-offline Undo/Build");
    }
}
