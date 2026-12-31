using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PackTransfer()
    {
        string source=Path.Combine(tools.Root,"pack-transfer"),store=source+"-store";
        await tools.Emit(source);
        // Positive closed-body profile: no arbitrary authored runtime reference inference.
        Write(source,"start.csbody","return 0;");
        string anchor=Id("Anchorone"),old=Id("Movable"),next="Integrated.Lib::Movable",other=Id("Related");
        const string marker="semantic:create:concept:Integrated.Lib/Movable:Movable";
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        async Task DraftTransfer(Page page)
        {
            await DraftSemantic(page,anchor,"concept","Movable","Latest");
            string form=Page.Field(anchor,"semantic:new");
            await page.Fill(form+".querySelector('[data-part=semantic-pack]')","Integrated.Lib");
            await page.Fill(form+".querySelector('[data-part=semantic-transfer-source]')","Movable");
        }
        int movedRevision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var limited=await Login(server,"limited");
            await p.Open(anchor);await q.Open(anchor);
            await DraftSemantic(p,anchor,"concept","Movable","Original");await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(old)+")");await p.Open(old);await q.Open(old);
            await p.Save(old,"$description","Latest","Latest");await q.Confirm(old,"$description","Latest");
            await DraftSemantic(p,anchor,"category","Related","Outside");await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(other)+")");await p.Open(other);
            await PickRelation(p,other,"use",old);await p.Save(other,Relation("use",old),"true",true);
            await PickRelation(p,other,"contain",old);await p.Save(other,Relation("contain",old),"true",true);
            await ProposeRefusal(p,anchor,marker,0,409);
            await p.Save(other,Relation("contain",old),"false",false);
            // Transfer proof does not enable standalone deletion.
            await ProposeRefusal(p,old,"$semantic-presence",0,403);
            await Monitor(p);await Monitor(q);
            await DraftTransfer(p);await q.Input(old,"$description","Peer closed draft");await q.Close(old);
            int count=Frames(store).Count;
            await p.Button(anchor,"semantic:new");
            await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Pending(anchor,"semantic:new"));
            That(Frames(store).Count==count,"Rebutted transfer changed journal");
            That((await p.Eval("recorded.every(r=>r.path!=='/api/submit')"))!.GetValue<bool>(),"Transfer value leaked prior to consent");
            await q.Open(old);That((await q.Eval(Page.State(old,"$description")+".input.value")).S()=="Peer closed draft","Rebut lost closed draft");
            await q.Button(old,"$description","초안 취소");
            await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(next)+")&&catalogEntries.get("+J(old)+").kind==='retired-concept'");
            await q.Wait("catalogEntries.has("+J(next)+")&&catalogEntries.get("+J(old)+").kind==='retired-concept'");
            await p.Open(next);await q.Open(next);await p.Confirm(next,"$description","Latest");
            await p.Wait(Nav(other,"use",next)+"!==null&&"+Nav(other,"use",old)+"===null");
            That(Frames(store).Count==count+1,"Transfer was not one frame");
            await ProposeRefusal(p,anchor,marker,0,409);
            await ProposeRefusal(p,old,"$semantic-presence",1,403);
            That(await Api(limited,"/api/read",new{id=next})==403,"Restricted reader accessed destination");
            await q.Save(anchor,"Count","72",72);await p.Confirm(anchor,"Count",72);
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Transfer ordinary Save accessed source/compiler");
            }
            Same(source,original);
        }
        movedRevision=Frames(store).Count;
        var moved=await Build(store,movedRevision,digest,"portable");
        try
        {
            string output=moved["output"].S();
            That(!File.ReadAllText(Path.Combine(output,"project.cproj")).Contains("element Movable concept",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","pack.cpack")).Contains("element Movable concept",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","overlay-declaration-Movable.celem")).Contains("description \"Latest\";",StringComparison.Ordinal),"Native transfer reconstruction differs");
            string referring=File.ReadAllText(Path.Combine(output,"overlay-declaration-Related.celem"));
            That(referring.Contains("use concept "+next+";",StringComparison.Ordinal)&&!referring.Contains("use concept "+old+";",StringComparison.Ordinal),"Native inbound use not retargeted");
        }
        finally{DeleteBuild(moved,tools.BuildTemp);}
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(next);await q.Open(next);await p.Open(old);await q.Open(old);await p.Open(anchor);await p.Open(other);
            await p.Wait(Nav(other,"use",next)+"!==null");
            await p.Confirm(next,"$description","Latest");
            string controls="windows.get("+J(next)+").semanticGroup";
            That(await Api(q,"/api/semantic-group?subject="+Uri.EscapeDataString(next))==409,"Another author could Undo transfer");
            await p.Click(controls+".plan");await p.Wait(controls+".receipt?.targets.length===4&&!"+controls+".confirm.disabled");
            That((await p.Eval(controls+".receipt.values[0]===false&&"+controls+".receipt.values[1]===true"))!.GetValue<bool>(),"Undo not exact mixed inverse");
            await q.Input(next,"$description","Undo draft");await q.Close(next);
            await p.Click(controls+".confirm");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait("tableGroup===null");That(Frames(store).Count==movedRevision,"Rejected inverse partially saved");
            await q.Open(next);That((await q.Eval(Page.State(next,"$description")+".input.value")).S()=="Undo draft","Undo rebut lost input");
            await q.Button(next,"$description","초안 취소");
            await p.Click(controls+".plan");await p.Wait(controls+".receipt?.targets.length===4&&!"+controls+".confirm.disabled");
            await p.Click(controls+".confirm");await p.Wait("tableGroup===null&&catalogEntries.get("+J(old)+").kind==='concept'");
            await q.Wait("catalogEntries.get("+J(next)+").kind==='retired-concept'");
            await p.Confirm(old,"$description","Latest");await p.Confirm(anchor,"Count",72);
            await p.Wait(Nav(other,"use",old)+"!==null&&"+Nav(other,"use",next)+"===null");
        }
        int restored=Frames(store).Count;That(restored==movedRevision+1,"Undo not one frame");
        var receipt=await Build(store,restored,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(output,"project.cproj")).Contains("element Movable concept",StringComparison.Ordinal)&&
                !File.ReadAllText(Path.Combine(output,"lib","pack.cpack")).Contains("element Movable concept",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"overlay-declaration-Movable.celem")).Contains("description \"Latest\";",StringComparison.Ordinal),"Native Undo reconstruction differs");
            string referring=File.ReadAllText(Path.Combine(output,"overlay-declaration-Related.celem"));
            That(referring.Contains("use concept "+old+";",StringComparison.Ordinal)&&!referring.Contains("use concept "+next+";",StringComparison.Ordinal),"Native inbound use not restored");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"reader");await p.Open(old);await p.Confirm(old,"$description","Latest");
            That((await p.Eval("catalogEntries.get("+J(next)+").kind==='retired-concept'"))!.GetValue<bool>(),"Replayed inverse lost tombstone");
        }
        // Category group is native immutable metadata. A later destination
        // edit makes the original receipt stale rather than discarding it.
        string folder=Id("Movedfolder"),movedFolder="Integrated.Lib::Movedfolder";
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);
            await DraftSemantic(p,anchor,"category","Movedfolder","Category description","info");await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(folder)+")");
            await DraftSemantic(p,anchor,"category","Movedfolder","Category description","info");
            string form=Page.Field(anchor,"semantic:new");
            await p.Fill(form+".querySelector('[data-part=semantic-pack]')","Integrated.Lib");
            await p.Fill(form+".querySelector('[data-part=semantic-transfer-source]')","Movedfolder");
            await p.Button(anchor,"semantic:new");await p.Wait("catalogEntries.has("+J(movedFolder)+")");
            await p.Open(movedFolder);await p.Confirm(movedFolder,"$browser-group","info");
            await p.Save(movedFolder,"$description","Destination edited","Destination edited");
            int before=Frames(store).Count;
            That(await Api(p,"/api/semantic-group?subject="+Uri.EscapeDataString(movedFolder))==409,"Undo discarded destination edit");
            That(Frames(store).Count==before,"Stale inverse changed journal");
        }
        var categoryBuild=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            string output=categoryBuild["output"].S();
            That(!File.ReadAllText(Path.Combine(output,"project.cproj")).Contains("element Movedfolder category",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","pack.cpack")).Contains("element Movedfolder category",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","overlay-declaration-Movedfolder.celem")).Contains("editorBrowserGroup = \"info\"",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","overlay-declaration-Movedfolder.celem")).Contains("Destination edited",StringComparison.Ordinal),"Category transfer metadata not reconstructed");
        }
        finally{DeleteBuild(categoryBuild,tools.BuildTemp);}
        // A later source edit must invalidate the proof, including replay.
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);
            await DraftSemantic(p,anchor,"concept","Another","Another candidate");await p.Button(anchor,"semantic:new");
            await p.Wait("catalogEntries.has("+J(Id("Another"))+")");
            string request="semantic:create:concept:Integrated.Lib/Another:Another";
            string body=Id("StartBody");await p.Open(body);
            await p.Save(body,"body:common","return 0+0;","return 0+0;");
            await ProposeRefusal(p,anchor,request,0,409);
        }
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(anchor);
            await ProposeRefusal(p,anchor,"semantic:create:concept:Integrated.Lib/Another:Another",0,409);
            Same(source+"-offline",original);
        }
        pass("native managed pack transfer with exact inbound use: reference/opaque-source guards, target-only closed draft rebut, atomic category/concept, restricted reader, exact author-only group Undo and stale refusal, offline restart and native Build/Run, independent value and original bytes preserved");
    }
}
