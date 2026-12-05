using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task<string> RelocationChoice(Page page,string graph,string op,string source,string from,string to)
    {
        string state=Page.State(graph,"$cell-relocate");
        string select="[..."+state+".input.options].map(o=>o.value).find(v=>{try{const c=JSON.parse(v);return c.op==="+J(op)+"&&c.source==="+J(source)+"&&c.from==="+J(from)+"&&c.to==="+J(to)+"&&c.version==="+state+".saved.version}catch{return false}})";
        await page.Wait(select+"!==undefined");
        return (await page.Eval(select)).S();
    }

    public async Task NativeRelocation()
    {
        string source=Path.Combine(tools.Root,"native-relocation"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-relocation-fixture");
        string[] scope=[Pair,"group","--authored","--compound-children"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string group="",copy="";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(Pair);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            const string slot="insert:after:middle",marker="$cell-relocate";
            await CompoundDraft(p,Pair,slot,LogBody("copy alpha"),LogBody("copy beta"));
            await p.Button(Pair,slot);await r.Confirm(Pair,slot,CompoundValue(LogBody("copy alpha"),LogBody("copy beta")));
            var g=await Graph(r,Pair,"group",2);group=Order(g)[3];
            await p.Save(Pair,"node:"+group+"/first",LogBody("copy alpha latest"),LogBody("copy alpha latest"));
            string move=await RelocationChoice(p,Pair,"move",group,"tailRoot","finish");
            await q.Input(Pair,"node:"+group+"/first","return;");
            await p.Input(Pair,marker,move);await Rebut(p,q,Pair,marker,Pair,marker,store);
            await q.Button(Pair,"node:"+group+"/first","초안 취소");
            await p.Button(Pair,marker);await r.Confirm(Pair,marker,move);
            g=await Graph(r,Pair,"group",3);
            That(Order(g).SequenceEqual(["before","group","after","middle","tailRoot",group,"finish","typed"]),"Move changed identity or order");
            await r.Confirm(Pair,"node:"+group+"/first",LogBody("copy alpha latest"));
            string duplicate=await RelocationChoice(p,Pair,"copy",group,"after","middle");
            await p.Save(Pair,marker,duplicate,duplicate);g=await Graph(r,Pair,"group",4);
            copy=Order(g)[3];That(copy!=group&&Order(g)[6]==group,"Compound copy identity/order");
            var leaves=Order(Node(g,copy)["graph"]!);
            That(leaves.Length==2&&!leaves.Contains("first")&&!leaves.Contains("second"),"Copied leaf IDs not remapped");
            await r.Confirm(Pair,"node:"+copy+"/"+leaves[0],LogBody("copy alpha latest"));
            await r.Confirm(Pair,"node:"+copy+"/"+leaves[1],LogBody("copy beta"));
            await p.Save(Pair,"node:"+copy+"/"+leaves[0],LogBody("clone alpha"),LogBody("clone alpha"));
            string invalid=await RelocationChoice(p,Pair,"move","middle",group,"finish");
            await p.Input(Pair,marker,invalid);
            await RejectSubmit(p,Pair,marker,invalid,store,"Native movement/copy dependency or exact source/destination is incompatible; draft retained",409);
            await p.Button(Pair,marker,"초안 취소");
            string ordinary=await RelocationChoice(p,Pair,"move","after","tailRoot",group);
            await p.Save(Pair,marker,ordinary,ordinary);
            g=await Graph(r,Pair,"group",5);That(Order(g).SequenceEqual(["before","group",copy,"middle","tailRoot","after",group,"finish","typed"]),"Ordinary move identity");
            string ordinaryCopy=await RelocationChoice(p,Pair,"copy","middle","after",group);
            await p.Save(Pair,marker,ordinaryCopy,ordinaryCopy);
            g=await Graph(r,Pair,"group",6);string clonedMiddle=Order(g)[6];That(clonedMiddle!="middle","Ordinary copy ID");
            await r.Confirm(Pair,"node:"+clonedMiddle,"return 42;");
            string typedCopy=await RelocationChoice(p,Pair,"copy","typed",clonedMiddle,group);
            await p.Save(Pair,marker,typedCopy,typedCopy);
            g=await Graph(r,Pair,"group",7);
            string typedGroup=Order(g)[7];var typed=Node(g,typedGroup)["graph"]!;var typedChildren=Order(typed);
            That(typedChildren.Length==2&&typedChildren[0]!="inner"&&typedChildren[1]!="tail"&&Node(typed,typedChildren[1])["arguments"]!["x"]!["node"].S()==typedChildren[0],"Internal typed binding remap");
            await r.Confirm(Pair,"node:"+typedGroup+"/"+typedChildren[0],"return 17;");
            await ProposeRefusal(p,Pair,marker,0,409);
            await TargetOnly(p);Same(source,original);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Ordinary relocation accessed original/compiler/project DLL");
            }
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var built=await Build(store,revision,digest,"portable");
        try{string output=built["stdout"].S();That(output.Contains("clone alpha",StringComparison.Ordinal)&&output.Contains("copy alpha latest",StringComparison.Ordinal)&&output.IndexOf("clone alpha",StringComparison.Ordinal)<output.IndexOf("copy alpha latest",StringComparison.Ordinal)&&output.Split("typed private=17",StringSplitOptions.None).Length==3&&output.Contains("typed root=42",StringComparison.Ordinal),"Copy or move not executed in native order");}
        finally{DeleteBuild(built,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Pair);
            for(int i=8;i<=10;i++)
            {
                string step=await RelocationChoice(p,Pair,"undo","","","");
                await p.Save(Pair,"$cell-relocate",step,step);await Graph(p,Pair,"group",i);
            }
            string undo=await RelocationChoice(p,Pair,"undo","","","");
            await p.Save(Pair,"$cell-relocate",undo,undo);
            That(!Order(await Graph(p,Pair,"group",11)).Contains(copy),"Copy Undo did not remove subtree");
            undo=await RelocationChoice(p,Pair,"undo","","","");
            await p.Save(Pair,"$cell-relocate",undo,undo);
            That(Order(await Graph(p,Pair,"group",12)).SequenceEqual(["before","group","after",group,"middle","tailRoot","finish","typed"]),"Move Undo did not restore original order");
            await p.Confirm(Pair,"node:"+group+"/first",LogBody("copy alpha latest"));
        }
        var relocations=Frames(store).Where(frame=>frame.Commit["Changes"]![0]!["Target"]!["FieldId"].S()=="$cell-relocate").ToArray();
        That(relocations.Length==10&&relocations.Select(frame=>frame.Commit["Changes"]!.AsArray().Count).SequenceEqual([1,3,1,2,3,1,1,1,1,1]),
            "Move, copy group and Undo must each be one exact receipt");
        var restored=await Build(store,revision+5,digest,"portable");
        try{That(!restored["stdout"].S().Contains("clone alpha",StringComparison.Ordinal)&&restored["stdout"].S().Contains("copy alpha latest",StringComparison.Ordinal),"Undo runtime output");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native ordinary/compound movement preserves identities, typed internal copy remap and producer ordering refusal, latest sources, peer draft rebuttal, grouped restart Undo and explicit Build");
    }
}
