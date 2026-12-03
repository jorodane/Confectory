using static Check;

sealed partial class Scenarios
{
    public async Task SemanticMetadata()
    {
        string source=Path.Combine(tools.Root,"semantic-metadata"),store=source+"-store";
        await tools.Emit(source);
        string a=Id("Foldera"),b=Id("Folderb"),other=Id("Othergroup"),parent=Id("Parentconcept"),child=Id("Childconcept"),newId=Id("Newfolder"),anchor=Id("Anchorone");
        const string desc="$description",folder="$editor-folder";
        Append(source,"project.cproj","""
            element Foldera category "foldera.celem";
            element Folderb category "folderb.celem";
            element Othergroup category "othergroup.celem";
            element Parentconcept concept "parentconcept.celem";
            element Childconcept concept "childconcept.celem";
            always Integrated.App::Foldera; always Integrated.App::Folderb; always Integrated.App::Childconcept;
            """);
        string originalA=$"category {a} {{ // description \"ignore\";\n description \"Original A\"; value editorBrowserGroup = \"concept\"; contain concept {child}; }}";
        Write(source,"foldera.celem",originalA);
        Write(source,"folderb.celem",$"category {b} {{ value editorBrowserGroup = \"concept\"; }}");
        Write(source,"othergroup.celem",$"category {other} {{ value editorBrowserGroup = \"info\"; }}");
        Write(source,"parentconcept.celem",$"concept {parent} {{ description \"Parent\"; }}");
        string originalChild=$"concept {child} extends {parent} {{ description \"Child\"; value editorFolder = {J(a)}; use object {anchor}; }}";
        Write(source,"childconcept.celem",originalChild);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{a,b,child})await page.Open(id);
            await p.Open(anchor);await Monitor(p);await Monitor(q);
            That((await r.Eval(Page.State(a,desc)+".input.disabled&&"+Page.State(a,folder)+".input.disabled"))!.GetValue<bool>(),"Reader writable metadata");
            That(await Api(limited,"/api/open",new{id=a})==403,"Restricted declaration access");
            await p.Input(a,desc,"Updated category");await q.Input(a,desc,"Peer draft");
            await Rebut(p,q,a,desc,a,desc,store);await Consent(p,q,a,desc,a,desc);
            await r.Confirm(a,desc,"Updated category");await q.Button(a,desc,"초안 취소");
            // Move classification only. Both reverse edges update live,
            // while contain/use/extends remain exact.
            await p.Save(child,folder,b,b);await r.Confirm(child,folder,b);
            await r.Wait(Nav(child,"editor-folder",b)+"!==null&&"+Nav(b,"classified-member",child)+"!==null&&"+Nav(a,"classified-member",child)+"===null");
            That((await r.Eval(Nav(child,"extends",parent)+"!==null&&"+Nav(a,"contain",child)+"!==null&&"+Nav(child,"use",anchor)+"!==null"))!.GetValue<bool>(),"Classification changed semantic relations");
            await p.Save(a,folder,b,b);
            var before=Snapshot(store);
            await q.Input(b,folder,a);await q.Button(b,folder);
            await q.Wait(Page.State(b,folder)+".state.textContent.includes('classification_invalid')");
            That((await q.Eval(Page.State(b,folder)+".dirty"))!.GetValue<bool>(),"Cycle rejection lost draft");Same(store,before);
            await q.Button(b,folder,"초안 취소");
            await q.Input(b,folder,other);await q.Button(b,folder);
            await q.Wait(Page.State(b,folder)+".state.textContent.includes('classification_invalid')");Same(store,before);
            await q.Button(b,folder,"초안 취소");
            await ProposeRefusal(q,child,folder,1,409,"stale_revision");
            // Independent draft and creation of new compatible category.
            await DraftSemantic(p,anchor,"category","Newfolder","New folder","concept");
            await p.Button(anchor,"semantic:new");
            await p.Wait(Listed(newId));await q.Wait(Listed(newId));
            await p.Open(newId);await q.Open(newId);
            await p.Save(newId,folder,b,b);await p.Save(child,folder,newId,newId);
            await r.Confirm(child,folder,newId);
            await q.Confirm(newId,folder,b);
            // Explicit root movement is not an inheritance change.
            await q.Save(a,folder,"","");await r.Confirm(a,folder,"");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==7,"Exact metadata, classification and creation commit count");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");
            foreach(var id in new[]{a,b,child,newId})await p.Open(id);
            await p.Confirm(a,desc,"Updated category");await p.Confirm(a,folder,"");
            await p.Confirm(child,folder,newId);await p.Confirm(newId,folder,b);
            await p.Wait(Nav(child,"editor-folder",newId)+"!==null&&"+Nav(child,"extends",parent)+"!==null&&"+Nav(a,"contain",child)+"!==null");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string rebuilt=File.ReadAllText(Path.Combine(output,"foldera.celem"));
            That(rebuilt.Contains("// description \"ignore\";",StringComparison.Ordinal)&&rebuilt.Contains("description \"Updated category\";",StringComparison.Ordinal)&&rebuilt.Contains("contain concept "+child+";",StringComparison.Ordinal),"Only native metadata should change");
            That(File.ReadAllText(Path.Combine(output,"childconcept.celem"))==originalChild.Replace(J(a),J(newId),StringComparison.Ordinal),"Source classification literal not exact");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newfolder.celem")).Contains("value editorFolder = "+J(b)+";",StringComparison.Ordinal),"New category folder missing");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("existing/new semantic metadata and classification, live reverse links, cycle and group refusal, stale/peer draft preservation, offline replay and native Build");
    }
}
