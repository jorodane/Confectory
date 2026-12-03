using static Check;

sealed partial class Scenarios
{
    static async Task DraftSemantic(Page p,string anchor,string kind,string name,string description,string group="concept")
    {
        string form=Page.Field(anchor,"semantic:new");
        await p.Fill(form+".querySelector('[data-part=\"semantic-kind\"]')",kind);
        await p.Fill(form+".querySelector('[data-part=\"semantic-name\"]')",name);
        await p.Fill(form+".querySelector('[data-part=\"semantic-description\"]')",description);
        if(kind=="category")await p.Fill(form+".querySelector('[data-part=\"semantic-group\"]')",group);
    }
    public async Task SemanticCreation()
    {
        string source=Path.Combine(tools.Root,"semantic-creation"),store=source+"-store";
        await tools.Emit(source);
        string anchor=Id("Anchorone"),body=Id("StartBody"),category=Id("Newgroup"),concept=Id("Newconcept");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            await p.Open(anchor);await q.Open(anchor);await q.Open(body);await r.Open(anchor);
            That((await r.Eval(Page.State(anchor,"semantic:new")+".input.disabled"))!.GetValue<bool>(),"Reader could create semantic declarations");
            await Monitor(p);await Monitor(q);
            await DraftSemantic(p,anchor,"category","Newgroup","Group","info");
            await DraftFunction(q,body,"Newgroup","return n;");
            await Rebut(p,q,anchor,"semantic:new",body,"function:new",store);
            That((await p.Eval(Page.State(anchor,"semantic:new")+".dirty"))!.GetValue<bool>(),"Rebut lost category draft");
            await q.Button(body,"function:new","초안 취소");
            await DraftSemantic(q,anchor,"concept","Newconcept","Concept");
            await p.Button(anchor,"semantic:new");await q.Button(anchor,"semantic:new");
            await p.Wait("!"+Page.State(anchor,"semantic:new")+".pending&&!"+Page.State(anchor,"semantic:new")+".dirty");
            await q.Wait("!"+Page.State(anchor,"semantic:new")+".pending&&!"+Page.State(anchor,"semantic:new")+".dirty");
            await p.Open(category);await q.Open(category);await r.Open(category);await p.Open(concept);await q.Open(concept);
            await p.Confirm(category,"$description","Group");await p.Confirm(category,"$browser-group","info");
            await q.Confirm(concept,"$description","Concept");
            That((await p.Eval(Page.State(category,"$browser-group")+".input.disabled"))!.GetValue<bool>(),"Immutable category group writable");
            await p.Input(category,"$description","Updated category");await q.Input(category,"$description","Other draft");
            await Rebut(p,q,category,"$description",category,"$description",store);
            await Consent(p,q,category,"$description",category,"$description");
            await r.Confirm(category,"$description","Updated category");
            That((await q.Eval(Page.State(category,"$description")+".input.value")).S()=="Other draft","Description draft lost");
            await q.Button(category,"$description","초안 취소");
            await PickRelation(p,category,"contain",concept);
            string relation=Relation("contain",concept);
            await p.Save(category,relation,"true",true);await q.Confirm(category,relation,true);
            await r.Wait(Nav(category,"contain",concept)+"!==null");
            await ProposeRefusal(p,category,"$semantic-presence",0,403);
            await ProposeRefusal(p,anchor,"semantic:create:concept:Newgroup",0,409);
            await ProposeRefusal(q,body,"function:create:Newgroup",0,409);
            That(await Api(limited,"/api/read",new{id=category})==403,"Restricted member accessed new declaration");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==4,"Only two declaration creations, one description update and their direct edge should commit");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");
            await p.Open(category);await p.Open(concept);
            await p.Confirm(category,"$description","Updated category");await p.Confirm(category,"$browser-group","info");
            await p.Confirm(concept,"$description","Concept");
            await p.Confirm(category,Relation("contain",concept),true);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string manifest=File.ReadAllText(Path.Combine(output,"project.cproj"));
            That(manifest.Contains("element Newgroup category",StringComparison.Ordinal)&&manifest.Contains("element Newconcept concept",StringComparison.Ordinal),"Native registration absent");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newgroup.celem")).Contains("description \"Updated category\";",StringComparison.Ordinal),"Updated category not reconstructed");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newgroup.celem")).Contains("contain concept "+concept+";",StringComparison.Ordinal),"Created-only relation not reconstructed");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Newconcept.celem")).Contains("concept "+concept,StringComparison.Ordinal),"Concept not reconstructed");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native category/concept declaration creation, cross-kind namespace draft overlap, disjoint atomic commits, description conflict, restart and native explicit reconstruction");
    }
}
