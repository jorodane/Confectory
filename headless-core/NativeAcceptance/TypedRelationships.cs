using static Check;

sealed partial class Scenarios
{
    public async Task TypedRelationships()
    {
        string source=Path.Combine(tools.Root,"typed-relationships"),store=source+"-store";
        await tools.Emit(source);
        string other=Id("Other"),category=Id("Relatedcategory"),bonus=Id("Bonus"),originalBody=Id("BonusBody"),
            alternate=Id("Alternatebonus"),context=Id("Contextbonus"),wrong=Id("StartBody"),shared=Id("Anchorone");
        const string field="Provider";
        Append(source,"project.cproj","""
            element Relatedcategory category "related-category.celem";
            element Alternatebonus implementation "alternate-bonus.celem";
            element Contextbonus implementation "context-bonus.celem";
            """);
        Write(source,"related-category.celem",$"category {category} {{ description \"Related\"; }}");
        Write(source,"alternate-bonus.celem",$"implementation {alternate} for {bonus} () -> int {{ body common \"alternate-bonus.csbody\"; }}");
        Write(source,"alternate-bonus.csbody","return 55;");
        Write(source,"context-bonus.celem",$"implementation {context} for {bonus} () -> int {{ import {bonus} as Bonus () -> int; body common \"context-bonus.csbody\"; }}");
        Write(source,"context-bonus.csbody","return calls.Bonus.Invoke();");
        Append(source,"other-schema.celem",$"field {field} single function {bonus};");
        Append(source,"other.celem",$"data {field} = {originalBody};");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(e.GetProperty("id").GetString()=="Integrated.App::Other")
                    Console.WriteLine("provider="+e.GetProperty("typedData").GetProperty("Provider").GetProperty("reference").GetString());
            Console.WriteLine("default="+calls.Bonus.Invoke()); return 0;
            """);
        string use=Relation("use",category),contain=Relation("contain",other),cycle=Relation("contain",category);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{other,category})await page.Open(id);
            await p.Open(shared);await Monitor(p);await Monitor(q);
            await p.Confirm(other,field,Ref(originalBody));
            var choices=(await p.Eval("[..."+Page.State(other,field)+".input.options].map(option=>option.value)"))!.AsArray().Select(x=>x.S()).ToHashSet();
            That(choices.SetEquals([originalBody,alternate]),"Wrong-contract or context-dependent implementation admitted");
            That((await r.Eval(Page.State(other,field)+".input.disabled"))!.GetValue<bool>(),"Reader writable function reference");
            await ProposeRefusal(limited,other,field,1,403);
            await ProposeRefusal(p,shared,Relation("use",category),0,403);
            await ProposeRefusal(p,other,Relation("use",Id("OtherSchema")),0,403);
            await p.Input(other,field,alternate);
            await RejectSubmit(p,other,field,Ref(wrong),store,"Invalid field value");
            await RejectSubmit(p,other,field,Ref(context),store,"Invalid field value");
            await RejectSubmit(p,other,field,Ref(bonus),store,"Invalid field value");
            await PickRelation(q,other,"use",category);await q.Input(other,use,"true");
            await p.Button(other,field);await q.Button(other,use);
            await r.Confirm(other,field,Ref(alternate));await r.Confirm(other,use,true);
            await r.Wait(Nav(other,"use",category)+"!==null&&"+Nav(category,"used-by",other)+"!==null");
            await p.Click(Page.Field(other,field)+".querySelector('[data-part=\"reference-open\"]')");await p.Wait("windows.has("+J(alternate)+")");
            await PickRelation(p,category,"contain",other);await p.Save(category,contain,"true",true);
            await PickRelation(q,other,"contain",category);await q.Input(other,cycle,"true");await q.Button(other,cycle);
            await q.Wait(Page.State(other,cycle)+".state.textContent.includes('relationship_invalid')");await q.Button(other,cycle,"초안 취소");
            await q.Input(other,"Name","Unrelated draft");
            await p.Save(other,use,"false",false);
            That((await q.Eval(Page.State(other,"Name")+".input.value")).S()=="Unrelated draft","Independent object value draft lost");
            await q.Save(other,"Name","Unrelated draft","Unrelated draft");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==5,"Only actual function reference, object relation and independent value edits commit");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,r})foreach(var id in new[]{other,category})await page.Open(id);
            await p.Confirm(other,field,Ref(alternate));await p.Confirm(other,use,false);await p.Confirm(category,contain,true);
            await p.Save(other,use,"true",true);await r.Confirm(other,use,true);
            await r.Wait(Nav(other,"use",category)+"!==null&&"+Nav(category,"contain",other)+"!==null");
        }
        That(Frames(store).Count==revision+1,"Native edge Undo not one revision");
        var receipt=await Build(store,revision+1,digest,"portable");
        try
        {
            string output=receipt["output"].S(),native=File.ReadAllText(Path.Combine(output,"other.celem"));
            That(native.Contains("use schema "+Id("OtherSchema")+";",StringComparison.Ordinal)&&native.Contains("use category "+category+";",StringComparison.Ordinal)&&
                native.Contains("data "+field+" = "+alternate+";",StringComparison.Ordinal),"Native object relationship or typed implementation reference missing");
            That(File.ReadAllText(Path.Combine(output,"related-category.celem")).Contains("contain object "+other+";",StringComparison.Ordinal),"Native category-object containment missing");
            That(receipt["stdout"].S().Contains("provider="+alternate,StringComparison.Ordinal)&&receipt["stdout"].S().Contains("default=2",StringComparison.Ordinal),
                "Runtime linked catalog reference/default provider separation lost");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native owned object–category use/contain, exact function-implementation reference selection, wrong-contract/context/structural refusals, independent data, restart/Undo and actual Build/Run");
    }
}
