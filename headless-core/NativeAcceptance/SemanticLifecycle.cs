using static Check;

sealed partial class Scenarios
{
    public async Task SemanticLifecycle()
    {
        string source=Path.Combine(tools.Root,"semantic-lifecycle"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        string empty=W("Emptycategory"),linked=W("Linkedconcept"),owner=W("Ownerconcept"),created=W("Newcategory");
        const string presence="$semantic-presence",desc="$description";
        Append(source,"project.cproj","""
            element Emptycategory category "empty-category.celem";
            element Linkedconcept concept "linked-concept.celem";
            element Ownerconcept concept "owner-concept.celem";
            always Sample.Warehouse::Ownerconcept;
            """);
        Write(source,"empty-category.celem",$"category {empty} {{ description \"Original\"; value editorBrowserGroup = \"concept\"; }}");
        Write(source,"linked-concept.celem",$"concept {linked} {{ description \"Referenced\"; }}");
        Write(source,"owner-concept.celem",$"concept {owner} {{ use concept {linked}; }}");
        string[] scope=["--schema-object-create="+Settings];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{Settings,empty,linked})await page.Open(id);
            await Monitor(p);await Monitor(q);
            That((await p.Eval(Page.State(linked,presence)+".input.disabled"))!.GetValue<bool>(),"Referenced declaration deletion permitted");
            await ProposeRefusal(p,linked,presence,1,403);
            await p.Save(empty,desc,"Updated before delete","Updated before delete");
            await q.Input(empty,desc,"Unsaved peer");
            await p.Input(empty,presence,"false");
            await Rebut(p,q,empty,presence,empty,presence,store,"선언 삭제 저장");
            await Consent(p,q,empty,presence,empty,presence,"선언 삭제 저장");
            await r.Confirm(empty,presence,false);
            await q.Wait("windows.get("+J(empty)+").semanticRetired&&"+Page.State(empty,desc)+".input.disabled");
            That((await q.Eval(Page.State(empty,desc)+".input.value")).S()=="Unsaved peer","Peer retired declaration draft lost");
            await ProposeRefusal(q,empty,desc,2,403);
            await q.Save(Settings,"Count","77",77);
            await DraftSemantic(p,Settings,"category","Newcategory","Created, retained","concept");
            await p.Button(Settings,"semantic:new");await p.Wait(Listed(created));await q.Wait(Listed(created));
            await p.Open(created);await q.Open(created);
            await p.Input(created,presence,"false");await p.Button(created,presence,"선언 삭제 저장");await p.Confirm(created,presence,false);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==5,"Expected deletion, independent field and creation commit count");
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable",authored:false);
        try
        {
            string output=removed["output"].S();
            string manifest=File.ReadAllText(Path.Combine(output,"project.cproj"));
            That(!manifest.Contains("element Emptycategory",StringComparison.Ordinal)&&!manifest.Contains("element Newcategory",StringComparison.Ordinal)&&
                manifest.Contains("element Linkedconcept",StringComparison.Ordinal),"Retired declarations not omitted");
            That(!File.Exists(Path.Combine(output,"empty-category.celem"))&&!File.Exists(Path.Combine(output,"overlay-declaration-Newcategory.celem")),"Retired native source materialized");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"reader");
            foreach(var page in new[]{p,q})foreach(var id in new[]{empty,created,Settings})await page.Open(id);
            await p.Confirm(empty,presence,false);await p.Confirm(created,presence,false);
            await p.Confirm(empty,desc,"Updated before delete");await p.Confirm(Settings,"Count",77);
            await p.Input(empty,presence,"true");await p.Button(empty,presence,"선언 그룹 Undo 저장");await q.Confirm(empty,presence,true);
            await p.Input(created,presence,"true");await p.Button(created,presence,"선언 그룹 Undo 저장");await q.Confirm(created,presence,true);
            await q.Confirm(created,desc,"Created, retained");
            That((await p.Eval("!windows.get("+J(empty)+").semanticRetired&&!"+Page.State(empty,desc)+".input.disabled"))!.GetValue<bool>(),"Undo did not restore editable declaration");
            await ProposeRefusal(p,empty,presence,2,409,"stale_revision");
            // A newly confirmed inheritance edge must prevent retirement of
            // its parent, even though the original proof found it isolated.
            await p.Save(created,"$extends",empty,empty);await q.Confirm(created,"$extends",empty);
            var before=Snapshot(store);await p.Input(empty,presence,"false");await p.Button(empty,presence,"선언 삭제 저장");
            await p.Wait(Page.State(empty,presence)+".state.textContent.includes('semantic_dependency')");Same(store,before);
            await p.Button(empty,presence,"초안 취소");
            await p.Save(created,"$extends","","");await q.Confirm(created,"$extends","");
        }
        That(Frames(store).Count==revision+4,"Two group Undo commits and two native parent edge commits expected");
        var restored=await Build(store,revision+4,digest,"portable",authored:false);
        try
        {
            string output=restored["output"].S();
            That(File.ReadAllText(Path.Combine(output,"empty-category.celem")).Contains("description \"Updated before delete\";",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"overlay-declaration-Newcategory.celem")).Contains("description \"Created, retained\";",StringComparison.Ordinal),"Grouped Undo did not reconstruct latest description and native form");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("closed-proof isolated existing/new semantic declaration retirement and single grouped Undo, referenced refusal, client draft preservation, source-offline restart and native removed/restored Build");
    }
}
