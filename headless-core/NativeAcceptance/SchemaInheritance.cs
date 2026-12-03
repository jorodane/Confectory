using static Check;

sealed partial class Scenarios
{
    static string DefinitionFields(string id)=>"JSON.parse("+Page.State(id,"$definition")+".saved.value).fields";
    public async Task SchemaInheritance()
    {
        string source=Path.Combine(tools.Root,"schema-inheritance"),store=source+"-store";
        await tools.Emit(source);
        string old=Id("Freebase"),next=Id("Freemid"),leaf=Id("Freeleaf"),bad=Id("Badbase"),card=Id("Badcardinality"),bound=Id("BaseSchema"),anchor=Id("Anchorone");
        const string field="$schema-extends";
        Append(source,"project.cproj","""
            element Freebase schema "free-base.celem";
            element Freemid schema "free-mid.celem";
            element Freeleaf schema "free-leaf.celem";
            element Badbase schema "bad-base.celem";
            element Badcardinality schema "bad-cardinality.celem";
            """);
        Write(source,"free-base.celem",$"schema {old} {{ field Shared single general int; field Old single general bool; }}");
        Write(source,"free-mid.celem",$"schema {next} {{ field Shared single general int; field New multiple general string; }}");
        string originalLeaf=$"schema {leaf} extends // keep parent trivia\n {old} {{ field Shared single general int; field Leaf single general long; }}";
        Write(source,"free-leaf.celem",originalLeaf);
        Write(source,"bad-base.celem",$"schema {bad} {{ field Shared single general string; }}");
        Write(source,"bad-cardinality.celem",$"schema {card} {{ field Shared multiple general int; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{old,next,leaf,bound})await page.Open(id);
            await p.Open(anchor);await q.Open(anchor);await Monitor(p);await Monitor(q);
            await p.Confirm(leaf,field,old);
            That((await p.Eval(Page.State(old,field)+".input.disabled&&!"+Page.State(bound,field)))!.GetValue<bool>(),"Used schema or ancestor editing admitted");
            That((await p.Eval(DefinitionFields(leaf)+".some(f=>f.name==='Old'&&f.origin==="+J(old)+")"))!.GetValue<bool>(),"Effective inherited field missing");
            That((await r.Eval(Page.State(leaf,field)+".input.disabled"))!.GetValue<bool>(),"Reader writable schema parent");
            foreach(string invalid in new[]{leaf,bad,card,bound})
            {
                var before=Snapshot(store);await p.Input(leaf,field,invalid);await p.Button(leaf,field);
                await p.Wait(Page.State(leaf,field)+".state.textContent.includes('schema_inheritance_invalid')");Same(store,before);
                await p.Button(leaf,field,"초안 취소");
            }
            await p.Input(leaf,field,next);await q.Input(leaf,field,"");
            await Rebut(p,q,leaf,field,leaf,field,store);await Consent(p,q,leaf,field,leaf,field);
            await r.Confirm(leaf,field,next);
            await r.Wait(DefinitionFields(leaf)+".some(f=>f.name==='New'&&f.cardinality==='multiple'&&f.origin==="+J(next)+")&&!"+
                DefinitionFields(leaf)+".some(f=>f.name==='Old')");
            await r.Wait(Nav(leaf,"extends",next)+"!==null&&"+Nav(next,"derived",leaf)+"!==null");
            await p.Wait(Page.State(next,field)+".input.disabled&&!"+Page.State(old,field)+".input.disabled");
            That((await q.Eval(Page.State(leaf,field)+".input.value")).S()=="","Peer schema parent draft lost");
            await q.Button(leaf,field);await q.Wait(Page.State(leaf,field)+".state.textContent.includes('stale_revision')");await q.Button(leaf,field,"초안 취소");
            await ProposeRefusal(p,next,field,1,403);
            await ProposeRefusal(p,bound,field,1,403);
            await q.Save(anchor,"Count","87",87);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==2,"Only one native schema parent and unrelated data edit should commit");
        Directory.Move(source,source+"-offline");
        var moved=await Build(store,revision,digest,"portable");
        try
        {
            string output=moved["output"].S(),actual=File.ReadAllText(Path.Combine(output,"free-leaf.celem"));
            That(actual.Contains("extends "+next,StringComparison.Ordinal)&&actual.Contains("// keep parent trivia",StringComparison.Ordinal)&&
                actual.Contains("field Shared single general int;",StringComparison.Ordinal),"Schema parent reconstruction lost its exact local contract");
            That(File.ReadAllText(Path.Combine(output,"free-mid.celem"))==File.ReadAllText(Path.Combine(source+"-offline","free-mid.celem")),"Parent schema modified");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(moved,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{leaf,next,old,anchor})await page.Open(id);
            await p.Confirm(leaf,field,next);await p.Confirm(anchor,"Count",87);
            await p.Button(leaf,field,"상속 Undo 저장");await r.Confirm(leaf,field,old);
            await r.Wait(DefinitionFields(leaf)+".some(f=>f.name==='Old')&&!"+DefinitionFields(leaf)+".some(f=>f.name==='New')");
        }
        That(Frames(store).Count==revision+1,"Schema-parent Undo not a single confirmed revision");
        var restored=await Build(store,revision+1,digest,"portable");
        try
        {
            That(File.ReadAllText(Path.Combine(restored["output"].S(),"free-leaf.celem"))==originalLeaf,"Native schema parent undo not source-exact");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native unbound schema inheritance with exact same-kind/cardinality/type compatibility, effective field and reverse link updates, used/descendant/cycle refusal, peer drafts, restart and Build/Undo");
    }
}
