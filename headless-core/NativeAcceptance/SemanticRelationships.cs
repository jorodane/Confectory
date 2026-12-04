using static Check;

sealed partial class Scenarios
{
    static string Relation(string kind,string to)=>"$"+kind+":"+to;
    static async Task PickRelation(Page page,string source,string relation,string destination)
    {
        string picker="document.querySelector("+J(".window[data-id=\""+source+"\"] .relation-picker")+")";
        await page.Fill(picker+".querySelector('[data-part=\"relation-kind\"]')",relation);
        await page.Fill(picker+".querySelector('[data-part=\"relation-target\"]')",destination);
        await page.Click(picker+".querySelector('button')");
    }
    public async Task SemanticRelationships()
    {
        string source=Path.Combine(tools.Root,"semantic-relationships"),store=source+"-store";
        await tools.Emit(source);
        string a=Id("Foldera"),b=Id("Folderb"),parent=Id("Parentconcept"),child=Id("Childconcept");
        string contains=Relation("contain",b),back=Relation("contain",a),useB=Relation("use",b),useA=Relation("use",a);
        Append(source,"project.cproj","""
            element Foldera category "foldera.celem";
            element Folderb category "folderb.celem";
            element Parentconcept concept "parentconcept.celem";
            element Childconcept concept "childconcept.celem";
            always Integrated.App::Foldera; always Integrated.App::Parentconcept; always Integrated.App::Childconcept;
            """);
        Write(source,"foldera.celem",$"category {a} {{ description \"A\"; contain // keep comment\n category {b}; }}");
        Write(source,"folderb.celem",$"category {b} {{ description \"B\"; }}");
        Write(source,"parentconcept.celem",$"concept {parent} {{ description \"Parent\"; }}");
        Write(source,"childconcept.celem",$"concept {child} extends {parent} {{ description \"Child\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{a,b,parent,child})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Confirm(a,contains,true);
            await PickRelation(q,b,"contain",a);await q.Input(b,back,"true");await q.Button(b,back);
            await q.Wait(Page.State(b,back)+".state.textContent.includes('relationship_invalid')");
            await q.Button(b,back,"초안 취소");
            await PickRelation(p,parent,"contain",child);
            string inheritanceCycle=Relation("contain",child);
            await p.Input(parent,inheritanceCycle,"true");await p.Button(parent,inheritanceCycle);
            await p.Wait(Page.State(parent,inheritanceCycle)+".state.textContent.includes('relationship_invalid')");
            await p.Button(parent,inheritanceCycle,"초안 취소");
            That(Frames(store).Count==0,"Cycle was committed");
            if(OperatingSystem.IsWindows())
            {
                // The actual active server still denies a second write
                // handle even though the test observer can read frames.
                bool refused=false;
                try{using var unexpected=new FileStream(Path.Combine(store,"confirmed.journal"),FileMode.Open,FileAccess.Write,FileShare.ReadWrite);}
                catch(IOException){refused=true;}
                That(refused&&Frames(store).Count==0,"Live journal second-writer exclusion or read-only observation differs");
            }
            await PickRelation(p,a,"use",b);await PickRelation(q,a,"use",b);
            await p.Input(a,useB,"true");await q.Input(a,useB,"true");
            await Rebut(p,q,a,useB,a,useB,store);await Consent(p,q,a,useB,a,useB);
            await r.Confirm(a,useB,true);await q.Confirm(a,useB,true);
            await PickRelation(q,b,"use",a);await q.Input(b,useA,"true");
            await p.Input(a,contains,"false");
            await p.Button(a,contains);await q.Button(b,useA);
            await r.Confirm(a,contains,false);await r.Confirm(b,useA,true);
            await r.Wait(Nav(a,"contain",b)+"===null&&"+Nav(b,"contained-by",a)+"===null&&"+Nav(a,"use",b)+"!==null&&"+Nav(b,"use",a)+"!==null");
            await ProposeRefusal(r,a,contains,2,403);
            await ProposeRefusal(p,a,Relation("use",Id("Missing")),0,403);
            await ProposeRefusal(p,a,contains,1,409,"stale_revision");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==3,"Only native independent relation changes should commit");
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable");
        try
        {
            string output=removed["output"].S();
            string changed=File.ReadAllText(Path.Combine(output,"foldera.celem"));
            That(changed.Contains("// keep comment",StringComparison.Ordinal)&&!changed.Contains("contain",StringComparison.Ordinal)&&changed.Contains("use category "+b+";",StringComparison.Ordinal),"Exact native relation removal and comment preservation");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{a,b})await page.Open(id);
            await p.Confirm(a,contains,false);await p.Confirm(a,useB,true);await p.Confirm(b,useA,true);
            await p.Save(a,contains,"true",true);await r.Confirm(a,contains,true);
            await r.Wait(Nav(a,"contain",b)+"!==null&&"+Nav(b,"contained-by",a)+"!==null");
        }
        That(Frames(store).Count==4,"Undo accepted once");
        var restored=await Build(store,4,digest,"portable");
        try
        {
            string output=restored["output"].S();
            string actual=File.ReadAllText(Path.Combine(output,"foldera.celem"));
            That(actual.Contains("contain // keep comment",StringComparison.Ordinal)&&actual.Contains("use category "+b+";",StringComparison.Ordinal),"Native original relation restored and independent reference preserved");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native local semantic use/contain add/remove/restore, use cycles allowed, containment/inheritance cycles refused, target-only peer drafts, independent commits, restart and Build");
    }
}
