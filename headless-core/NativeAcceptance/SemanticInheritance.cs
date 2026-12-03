using static Check;

sealed partial class Scenarios
{
    public async Task SemanticInheritance()
    {
        string source=Path.Combine(tools.Root,"semantic-inheritance"),store=source+"-store";
        await tools.Emit(source);
        string a=Id("Parentone"),b=Id("Parenttwo"),child=Id("Childcategory"),root=Id("Rootcategory"),wrong=Id("Wrongkind"),unsafeId=Id("Unsafecategory"),variation=Id("Newvariation"),anchor=Id("Anchorone");
        const string field="$extends",desc="$description";
        Append(source,"project.cproj","""
            element Parentone category "parent-one.celem";
            element Parenttwo category "parent-two.celem";
            element Childcategory category "child-category.celem";
            element Rootcategory category "root-category.celem";
            element Wrongkind concept "wrong-kind.celem";
            element Unsafecategory category "unsafe-category.celem";
            always Integrated.App::Childcategory; always Integrated.App::Rootcategory;
            """);
        Write(source,"parent-one.celem",$"category {a} {{ description \"One\"; }}");
        Write(source,"parent-two.celem",$"category {b} {{ description \"Two\"; value editorBrowserGroup = \"info\"; }}");
        Write(source,"child-category.celem",$"category {child} extends // parent trivia\n {a} {{ description \"Child\"; value editorBrowserGroup = \"concept\"; value editorFolder = {J(a)}; }}");
        Write(source,"root-category.celem",$"category {root}{{ description \"Root\"; }}");
        Write(source,"wrong-kind.celem",$"concept {wrong} {{ description \"Wrong kind\"; }}");
        Write(source,"unsafe-category.celem",$"category {unsafeId} {{ use object {anchor}; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{a,b,child,root})await page.Open(id);
            await p.Open(anchor);await p.Open(unsafeId);await Monitor(p);await Monitor(q);
            That((await p.Eval("!"+Page.State(unsafeId,field)))!.GetValue<bool>(),"Executable-relationship ancestry admitted");
            That((await r.Eval(Page.State(child,field)+".input.disabled"))!.GetValue<bool>(),"Reader can edit native parent");
            await p.Input(child,field,b);await q.Input(child,field,"");
            await Rebut(p,q,child,field,child,field,store);await Consent(p,q,child,field,child,field);
            await r.Confirm(child,field,b);
            await r.Wait(Nav(child,"extends",b)+"!==null&&"+Nav(b,"derived",child)+"!==null&&"+Nav(a,"derived",child)+"===null");
            That((await r.Eval(Nav(child,"editor-folder",a)+"!==null"))!.GetValue<bool>(),"Inheritance conflated with classification");
            That((await q.Eval(Page.State(child,field)+".input.value")).S()=="","Peer parent draft lost");
            await q.Button(child,field);await q.Wait(Page.State(child,field)+".state.textContent.includes('stale_revision')");await q.Button(child,field,"초안 취소");
            foreach(string invalid in new[]{child,wrong,unsafeId})
            {
                var before=Snapshot(store);await p.Input(b,field,invalid);await p.Button(b,field);
                await p.Wait(Page.State(b,field)+".state.textContent.includes('inheritance_invalid')");Same(store,before);
                await p.Button(b,field,"초안 취소");
            }
            // A variation is a native declaration plus its direct parent in
            // the same confirmed receipt; no separate hidden parent commit.
            await DraftSemantic(p,anchor,"category","Newvariation","Variation","concept");
            await p.Fill(Page.Field(anchor,"semantic:new")+".querySelector('[data-part=\"semantic-parent\"]')",b);
            await p.Button(anchor,"semantic:new");await p.Wait(Listed(variation));await q.Wait(Listed(variation));
            await p.Open(variation);await q.Open(variation);await q.Confirm(variation,field,b);
            await q.Wait(Nav(variation,"extends",b)+"!==null&&"+Nav(b,"derived",variation)+"!==null");
            await PickRelation(p,b,"contain",variation);
            string cycle=Relation("contain",variation);await p.Input(b,cycle,"true");await p.Button(b,cycle);
            await p.Wait(Page.State(b,cycle)+".state.textContent.includes('relationship_invalid')");await p.Button(b,cycle,"초안 취소");
            await q.Input(child,desc,"Independent draft");
            await p.Save(child,field,"","");
            That((await q.Eval(Page.State(child,desc)+".input.value")).S()=="Independent draft","Parent detach lost unrelated draft");
            await q.Save(child,desc,"Independent draft","Independent draft");
            await p.Save(root,field,b,b);await p.Save(root,field,"","");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==6,"Only six valid parent/variation/description commits expected");
        Directory.Move(source,source+"-offline");
        var detached=await Build(store,revision,digest,"portable");
        try
        {
            string output=detached["output"].S(),actual=File.ReadAllText(Path.Combine(output,"child-category.celem"));
            That(!actual.Contains("extends",StringComparison.Ordinal)&&actual.Contains("// parent trivia",StringComparison.Ordinal)&&
                actual.Contains("value editorFolder = "+J(a),StringComparison.Ordinal),"Detach must preserve native trivia and separate classification");
            That(File.ReadAllText(Path.Combine(output,"root-category.celem"))==$"category {root}{{ description \"Root\"; }}","Root attachment round trip changed native bytes");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newvariation.celem")).Contains("extends "+b,StringComparison.Ordinal),"Variation native parent missing");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(detached,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{child,b,variation})await page.Open(id);
            await p.Confirm(child,field,"");await p.Confirm(variation,field,b);await p.Confirm(child,desc,"Independent draft");
            await p.Button(child,field,"상속 Undo 저장");await r.Confirm(child,field,b);
            await r.Wait(Nav(child,"extends",b)+"!==null");
        }
        That(Frames(store).Count==revision+1,"Parent group undo should be one delta");
        var restored=await Build(store,revision+1,digest,"portable");
        try
        {
            string actual=File.ReadAllText(Path.Combine(restored["output"].S(),"child-category.celem"));
            That(actual.Contains("extends "+b,StringComparison.Ordinal)&&actual.Contains("// parent trivia",StringComparison.Ordinal)&&actual.Contains("description \"Independent draft\";",StringComparison.Ordinal),"Explicit parent undo or independent description lost");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native metadata-only inheritance/reparent/detach and single restore, atomic variation, cycle/wrong-kind/unsafe-parent refusal, independent drafts and offline native Build");
    }
}
