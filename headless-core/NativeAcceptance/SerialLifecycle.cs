using static Check;
sealed partial class Scenarios
{
    public async Task SerialLifecycle()
    {
        string source=Path.Combine(tools.Root,"serial-lifecycle"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-blueprint-lifecycle-fixture");
        string[] scope=[Pair,"group","--authored","--compound-children"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        const string aSlot="insert:after:middle",bSlot="insert:middle:tailRoot";
        string a="",b="";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(Pair);
            await Monitor(p);await Monitor(q);
            await p.Input(Pair,aSlot,LogBody("A"));
            await q.Input(Pair,"cell:presence:middle","false");
            await Rebut(p,q,Pair,aSlot,Pair,aSlot,store);
            await q.Button(Pair,"cell:presence:middle","초안 취소");
            await q.Input(Pair,bSlot,LogBody("B"));
            await p.Button(Pair,aSlot);await q.Button(Pair,bSlot);
            await r.Confirm(Pair,aSlot,LogBody("A"));await r.Confirm(Pair,bSlot,LogBody("B"));
            var graph=await Graph(r,Pair,"group",3);var ids=Order(graph);a=ids[3];b=ids[5];
            That(ids.SequenceEqual(["before","group","after",a,"middle",b,"tailRoot","finish"]),"Native execution insertion positions");
            await ProposeRefusal(p,Pair,"cell:presence:middle",0,409);
            await p.Save(Pair,"node:"+a,LogBody("A latest"),LogBody("A latest"));
            await q.Save(Pair,"node:finish",LogBody("finish latest"),LogBody("finish latest"));
            await q.Input(Pair,"node:"+a,"return;");await q.Input(Pair,"node:"+b,LogBody("B latest"));
            await p.Input(Pair,"cell:presence:"+a,"false");
            await Rebut(p,q,Pair,"cell:presence:"+a,Pair,"cell:presence:"+a,store,"셀 삭제 저장");
            await Consent(p,q,Pair,"cell:presence:"+a,Pair,"cell:presence:"+a,"셀 삭제 저장");
            await r.Confirm(Pair,"cell:presence:"+a,false);
            That((await q.Eval(Page.State(Pair,"node:"+a)+".input.disabled&&"+Page.State(Pair,"node:"+a)+".input.value==='return;'"))!.GetValue<bool>(),"Removed cell draft not parked");
            await q.Button(Pair,"node:"+b);await r.Confirm(Pair,"node:"+b,LogBody("B latest"));
            await Toggle(p,Pair,"cell:presence:finish",false,false);await r.Confirm(Pair,"cell:presence:finish",false);
            await ProposeRefusal(p,Pair,"insert:tailRoot:finish",0,409);
            await ProposeRefusal(p,Pair,"node:"+a,2,409);await TargetOnly(p);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable");
        try{That(removed["stdout"].S().Contains("B latest",StringComparison.Ordinal)&&!removed["stdout"].S().Contains("A latest",StringComparison.Ordinal)&&!removed["stdout"].S().Contains("finish latest",StringComparison.Ordinal),"Deleted cell ran");}
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");foreach(var page in new[]{p,q})await page.Open(Pair);
            await Toggle(p,Pair,"cell:presence:"+a,true,false);await q.Confirm(Pair,"node:"+a,LogBody("A latest"));
            await Toggle(p,Pair,"cell:presence:finish",true,false);await q.Confirm(Pair,"node:finish",LogBody("finish latest"));
            await p.Save(Pair,"node:"+a,LogBody("A second"),LogBody("A second"));
            await q.Input(Pair,"node:"+a,"return;");
            await p.Input(Pair,"cell:presence:"+a,"false");await Consent(p,q,Pair,"cell:presence:"+a,Pair,"cell:presence:"+a,"셀 삭제 저장");
            await q.Confirm(Pair,"cell:presence:"+a,false);
            await p.Input(Pair,"cell:presence:"+a,"true");await Consent(p,q,Pair,"cell:presence:"+a,Pair,"cell:presence:"+a,"셀 Undo 저장");
            await q.Confirm(Pair,"cell:presence:"+a,true);
            await q.Button(Pair,"node:"+a);await q.Wait(Page.State(Pair,"node:"+a)+".state.textContent.includes('stale_revision')");
            await q.Button(Pair,"node:"+a,"초안 취소");await q.Confirm(Pair,"node:"+a,LogBody("A second"));
        }
        var restored=await Build(store,revision+5,digest,"portable");
        try{That(restored["stdout"].S().Contains("A second",StringComparison.Ordinal)&&restored["stdout"].S().Contains("B latest",StringComparison.Ordinal)&&restored["stdout"].S().Contains("finish latest",StringComparison.Ordinal),"Restored serial output");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        var changes=Frames(store).Where(x=>x.Commit["Changes"]![0]!["Target"]!["FieldId"].S()=="cell:presence:"+a).ToArray();
        That(changes.Length==4&&changes.Select(x=>x.Commit["Changes"]![0]!["BaseVersion"].I()).SequenceEqual([0,1,2,3])&&changes.All(x=>x.Commit["Changes"]!.AsArray().Count==1),"Repeated cell lifecycle archive");
        pass("imported ordinary serial insertion at disjoint positions, adjacent overlap and repeated individual deletion/Undo preserve latest body and independent edit, stale refusal and actual removed/restored Build");
    }
}
