using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ImportedLifecycle()
    {
        string source=Path.Combine(tools.Root,"imported-lifecycle"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        Append(source,"project.cproj","""
            element SharedSchema schema "shared-schema.celem"; element SharedOne object "shared-one.celem"; element SharedTwo object "shared-two.celem";
            always Sample.Warehouse::SharedOne; always Sample.Warehouse::SharedTwo;
            element RefSchema schema "ref-schema.celem"; element RefOne object "ref-one.celem"; element RefTwo object "ref-two.celem";
            element HolderSchema schema "holder-schema.celem"; element Holder object "holder.celem";
            always Sample.Warehouse::Holder; always Sample.Warehouse::RefTwo;
            """);
        foreach(string prefix in new[]{"Shared","Ref"})
        {
            Write(source,prefix.ToLowerInvariant()+"-schema.celem",$"schema {W(prefix+"Schema")} {{ field Count single general int; field Label single general string; }}");
            foreach(var (suffix,count) in new[]{("One",3),("Two",7)})
                Write(source,prefix.ToLowerInvariant()+"-"+suffix.ToLowerInvariant()+".celem",$"object {W(prefix+suffix)} {{ use schema {W(prefix+"Schema")}; data Count = {count}; data Label = \"{suffix}\"; }}");
        }
        Write(source,"holder-schema.celem",$"schema {W("HolderSchema")} {{ field Link single reference {W("RefSchema")}; }}");
        Write(source,"holder.celem",$"object {W("Holder")} {{ use schema {W("HolderSchema")}; data Link = {W("RefOne")}; }}");
        var original=Snapshot(source);string[] scope=["--schema-object-create="+Settings];var(digest,_)=await tools.Inspect(source,store,scope);
        string first=W("SharedOne"),second=W("SharedTwo");
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(Settings);await page.Open(first);await page.Open(second);}
            foreach(string target in new[]{"object:presence:RefSchema:RefOne","object:presence:SettingsSchema:Settings","object:presence:SharedSchema:RefOne"})
                await ProposeRefusal(p,Settings,target,0,403);
            await Monitor(p);await Monitor(q);
            await FormMode(p,Settings,"field","SharedSchema");await Define(p,Settings,0,"Bonus","int","5");
            await FormMode(q,Settings,"field","SharedSchema");await Define(q,Settings,0,"Bonus","int","9");
            await Rebut(p,q,Settings,"object:new",Settings,"object:new",store);await q.Button(Settings,"object:new","초안 취소");
            await q.Close(Settings);await p.Input(first,"Count","11");await q.Input(second,"Count","22");
            await p.Button(Settings,"object:new");
            await r.Confirm(first,"Bonus",5);await r.Confirm(second,"Bonus",5);await FormReady(p,Settings);
            await q.Wait("notices.some(n=>n.kind==='proposal'&&n.field==='schema:field:SharedSchema:Bonus'&&n.affected?.length===4)");
            var affected=await q.Eval("notices.findLast(n=>n.kind==='proposal'&&n.field==='schema:field:SharedSchema:Bonus').affected.map(a=>a.id+'|'+a.field)");
            That(affected!.AsArray().Select(x=>x.S()).ToHashSet().SetEquals([Settings+"|schema:field:SharedSchema:Bonus",W("SharedSchema")+"|Bonus",first+"|Bonus",second+"|Bonus"]),"Exact affected shared field targets");
            That((await p.Eval(Page.State(first,"Count")+".input.value")).S()=="11"&&(await q.Eval(Page.State(second,"Count")+".input.value")).S()=="22","Unrelated scalar draft discarded during evolution");
            await p.Save(first,"Bonus","8",8);await p.Button(first,"Count");await r.Confirm(first,"Count",11);
            await q.Button(second,"Count");await r.Confirm(second,"Count",22);
            await ProposeRefusal(p,Settings,"schema:field:SharedSchema:Other",0,409,"stale_revision");
            await q.Input(first,"Count","99");await q.Input(second,"Label","independent");
            await FormMode(p,Settings,"delete-object","SharedSchema","SharedOne");
            await Rebut(p,q,Settings,"object:new",first,"Count",store);await Consent(p,q,Settings,"object:new",first,"Count");
            await r.Wait("!"+Listed(first));await q.Wait(Page.State(first,"Count")+".removed===true");
            await FormReady(p,Settings);
            That((await q.Eval(Page.State(first,"Count")+".input.value")).S()=="99","Imported object draft lost");
            await q.Button(second,"Label");await r.Confirm(second,"Label","independent");
            await ProposeRefusal(p,Settings,"schema:field:SharedSchema:Extra",2,409,"pending_object_undo");
            await ProposeRefusal(p,Settings,"object:presence:SharedSchema:SharedOne",1,409,"stale_revision");
            Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable",authored:false);
        try
        {
            That(!File.Exists(Path.Combine(removed["output"].S(),"shared-one.celem")),"Deleted imported declaration reconstructed");
            That(Element(removed,second)["typedData"]!["Count"]!["scalar"].I()==22&&Element(removed,W("RefOne"))["id"].S()==W("RefOne"),"Referenced/unrelated data changed");
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await p.Open(Settings);
            await FormMode(p,Settings,"restore-object","SharedSchema","SharedOne");await p.Button(Settings,"object:new");await FormReady(p,Settings);
            await p.Open(first);await q.Open(first);await p.Confirm(first,"Count",11);await p.Confirm(first,"Bonus",8);
            await p.Save(first,"Count","33",33);await q.Confirm(first,"Count",33);
            await q.Input(first,"Count","77");await FormMode(p,Settings,"delete-object","SharedSchema","SharedOne");
            await Consent(p,q,Settings,"object:new",first,"Count");await FormReady(p,Settings);
            await FormMode(p,Settings,"restore-object","SharedSchema","SharedOne");await Consent(p,q,Settings,"object:new",first,"Count");
            await q.Confirm(first,"Count",33);await FormReady(p,Settings);That((await q.Eval(Page.State(first,"Count")+".input.value")).S()=="77","Repeated imported object Undo lost draft");
            await q.Button(first,"Count");await q.Wait(Page.State(first,"Count")+".state.textContent.includes('stale_revision')");
            await p.Wait("windows.get("+J(Settings)+").schemas.get('SharedSchema')?.fieldLifecycle===true");
            await p.Open(second);await FormMode(p,Settings,"rename","SharedSchema");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Label");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"1\"]')","Title");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);
            await p.Confirm(first,"Title","One");await p.Confirm(second,"Title","independent");
            await p.Save(second,"Title","latest","latest");
        }
        var restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try{That(Element(restored,first)["typedData"]!["Count"]!["scalar"].I()==33&&Element(restored,first)["typedData"]!["Bonus"]!["scalar"].I()==8&&
            Element(restored,second)["typedData"]!["Title"]!["scalar"].S()=="latest"&&Element(restored,second)["typedData"]!["Label"] is null,"Imported archive/rename restore");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Settings);await p.Open(first);await p.Open(second);
            await FormMode(p,Settings,"rename","SharedSchema");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"0\"]')","Title");
            await p.Fill(Page.Field(Settings,"object:new")+".querySelector('[data-field-name=\"1\"]')","Label");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);await p.Confirm(second,"Label","latest");
        }
        restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try{That(Element(restored,second)["typedData"]!["Label"]!["scalar"].S()=="latest"&&Element(restored,second)["typedData"]!["Title"] is null,"Local captured inverse lost latest values");}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("imported object deletion and repeated Undo, reference/anchor refusal, exact captured local field rename/inverse, latest values and native reconstructed registration");
    }

    public async Task PairReuse()
    {
        string source=Path.Combine(tools.Root,"pair-reuse"),store=source+"-store";
        await LegacyFixture(source);
        var original=Snapshot(source);string[] scope=[Pair,"group","--schema-object-create="+Settings];var(digest,_)=await tools.Inspect(source,store,scope);
        string first=W("Firstobject"),second=W("Secondobject"),other=W("Otherobject"),arrayReuse=W("Arrayreuse");
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(Settings);
            await Monitor(p);await Monitor(q);
            await FormMode(p,Settings,"pair","Newschema","Firstobject");await Define(p,Settings,0,"Count","int","3");await Define(p,Settings,1,"Name","string","첫번째");await Define(p,Settings,2,"Wide","long","9223372036854775807");
            await FormMode(q,Settings,"pair","Otherkind","Otherobject");await Define(q,Settings,0,"Enabled","bool","true");await Define(q,Settings,1,"Numbers","long[]","[9007199254740993,-4]");
            await p.Button(Settings,"object:new");await q.Button(Settings,"object:new");
            await r.Wait(Listed(first)+"&&"+Listed(other));await FormReady(p,Settings);await FormReady(q,Settings);
            await p.Open(first);await r.Open(first);await r.Open(other);
            await r.Confirm(other,"Enabled",true);await r.Confirm(first,"Name","첫번째");await r.Confirm(first,"Wide","9223372036854775807");
            await p.Open(other);await q.Open(other);
            await r.Confirm(other,"Numbers","[9007199254740993,-4]");
            await p.Input(other,"Numbers","[1]");await RejectSubmit(p,other,"Numbers","[9223372036854775808]",store,"Invalid field value");
            await p.Button(other,"Numbers","초안 취소");
            await p.Save(other,"Numbers","[-9223372036854775808,0]","[-9223372036854775808,0]");
            await r.Confirm(other,"Numbers","[-9223372036854775808,0]");
            await FormMode(q,Settings,"reuse","Otherkind","Arrayreuse");await Initial(q,Settings,"Enabled","false");await Initial(q,Settings,"Numbers","[9223372036854775807]");
            await q.Button(Settings,"object:new");await FormReady(q,Settings);await r.Open(arrayReuse);await r.Confirm(arrayReuse,"Numbers","[9223372036854775807]");
            await ProposeRefusal(p,Settings,"schema:remove:Newschema:Count",0,409,"reference_unverified");
            await ProposeRefusal(p,Settings,"object:presence:Newschema:Firstobject",0,409,"reference_unverified");
            // Sole consumer field creation and reusing its current schema.
            await FormMode(p,Settings,"field","Newschema");await Define(p,Settings,0,"Bonus","bool","true");await p.Button(Settings,"object:new");await r.Confirm(first,"Bonus",true);await FormReady(p,Settings);
            await ProposeRefusal(p,Settings,"reuse:create:Newschema:Staleobject",0,409,"stale_revision");
            await FormMode(p,Settings,"reuse","Newschema","Secondobject");await Initial(p,Settings,"Count","5");await Initial(p,Settings,"Name","second");await Initial(p,Settings,"Wide","9007199254740993");await Initial(p,Settings,"Bonus","false");
            await FormMode(q,Settings,"field","Newschema");await Define(q,Settings,0,"Competing","int","9");
            await Rebut(p,q,Settings,"object:new",Settings,"object:new",store);
            await q.Button(Settings,"object:new","초안 취소");
            await p.Button(Settings,"object:new");await FormReady(p,Settings);await r.Open(second);await r.Confirm(second,"Bonus",false);
            await p.Open(second);
            // A shared schema field update is atomic for all live consumers.
            await FormMode(p,Settings,"field","Newschema");await Define(p,Settings,0,"Extra","double","17.25");await p.Button(Settings,"object:new");
            await r.Confirm(first,"Extra","17.25");await r.Confirm(second,"Extra","17.25");await FormReady(p,Settings);
            await p.Save(first,"Count","11",11);await r.Confirm(first,"Count",11);await TargetOnly(p);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(first);await r.Open(second);await r.Confirm(first,"Extra","17.25");await r.Confirm(second,"Bonus",false);await r.Confirm(second,"Wide","9007199254740993");await r.Open(other);await r.Confirm(other,"Numbers","[-9223372036854775808,0]");await r.Open(arrayReuse);await r.Confirm(arrayReuse,"Numbers","[9223372036854775807]");
        }
        var receipt=await Build(store,revision,digest,"portable",authored:false);
        try
        {
            That(Element(receipt,first)["typedData"]!["Count"]!["scalar"].I()==11&&Element(receipt,second)["typedData"]!["Extra"]!["scalar"]!.GetValue<double>()==17.25,"Pair/reuse Build catalog");
            That(Element(receipt,first)["typedData"]!["Wide"]!["scalar"]!.GetValue<long>()==long.MaxValue&&
                Element(receipt,second)["typedData"]!["Wide"]!["scalar"]!.GetValue<long>()==9007199254740993L&&
                Element(receipt,other)["typedData"]!["Numbers"]!["items"]![0]!["scalar"]!.GetValue<long>()==long.MinValue&&
                Element(receipt,arrayReuse)["typedData"]!["Numbers"]!["items"]![0]!["scalar"]!.GetValue<long>()==long.MaxValue,
                "Wide/array native reconstruction lost precision");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("independent atomic schema/object pairs, wide/array typed initial values and edits, reuse and shared schema evolution, authored reference-proof refusal and restart/Build");
    }
}
