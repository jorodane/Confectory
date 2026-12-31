using static Check;

sealed partial class Scenarios
{
    public async Task ReferenceLifetime()
    {
        string source=Path.Combine(tools.Root,"reference-lifetime"),store=source+"-store";
        await LegacyFixture(source,closed:true);
        Append(source,"project.cproj","""
            element RefSchema schema "ref-schema.celem"; element RefOne object "ref-one.celem"; element RefTwo object "ref-two.celem";
            element HolderSchema schema "holder-schema.celem"; element Holder object "holder.celem";
            element NestedSchema schema "nested-schema.celem";
            always Sample.Warehouse::Holder; always Sample.Warehouse::RefOne; always Sample.Warehouse::RefTwo;
            """);
        string first=W("RefOne"),second=W("RefTwo"),holder=W("Holder");
        Write(source,"ref-schema.celem",$"schema {W("RefSchema")} {{ field Count single general int; field Label single general string; }}");
        Write(source,"ref-one.celem",$"object {first} {{ use schema {W("RefSchema")}; data Count = 3; data Label = \"one\"; }}");
        Write(source,"ref-two.celem",$"object {second} {{ use schema {W("RefSchema")}; data Count = 7; data Label = \"two\"; }}");
        Write(source,"nested-schema.celem",$"schema {W("NestedSchema")} {{ field Link single reference {W("RefSchema")}; field Other single general int; }}");
        Write(source,"holder-schema.celem",$"schema {W("HolderSchema")} {{ field Link single reference {W("RefSchema")}; field Nested single compound {W("NestedSchema")}; field Links multiple reference {W("RefSchema")}; }}");
        Write(source,"holder.celem",$"object {holder} {{ use schema {W("HolderSchema")}; data Link = {first}; data Nested = {{ Link = {first}; Other = 42; }}; data Links = [{first}, {first}, {second}]; }}");
        async Task Uses(Page page,int count,int prior)
        {
            var report=await page.Eval("call('/api/reference-uses?kind=impact&source='+encodeURIComponent("+J(first)+"))");
            That(report!["current"]!.AsArray().Count==count&&report["history"]!.AsArray().Count==prior&&
                report["deletion"].S()==(count==0?"check-retirement":"reference_in_use")&&
                report["current"]!.AsArray().All(x=>x!["source"].S()==holder),"Closed roots inconsistent "+report);
        }
        string Ref(string id)=>"{\"$ref\":"+J(id)+"}";
        string[] scope=["--integrated-data-only"];
        var original=Snapshot(source);
        // Literal-only admission does not silently make arbitrary bodies
        // read-only proof. Replacing even the entry with nonliteral authored
        // code must reject this explicitly selected capability.
        Write(source,"main.csbody","return 1 + 1;");
        var refusal=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",source,Path.Combine(source,"project.cproj"),store,..scope],timeout:30,useTemp:true);
        That(refusal.Code!=0&&refusal.Err.Contains("data-only lifetime",StringComparison.Ordinal)&&!Directory.Exists(store),"Opaque body accepted by closed data-only scope");
        Write(source,"main.csbody","return 0;");Same(source,original);
        var(digest,_)=await tools.Inspect(source,store,scope);
        string marker="object:presence:RefSchema:RefOne",path="$path:Nested/Link";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(holder);await page.Open(first);await page.Open(second);}
            await p.Open(holder); // anchor is lexically first local leaf
            // Imported eligibility is now dynamic: the target is known but
            // all confirmed incoming roots must be released or retargeted.
            await ProposeRefusal(p,holder,marker,0,409,"reference_in_use");
            await ProposeRefusal(p,holder,"schema:field:RefSchema:Extra",0,409,"reference_unverified");
            await ProposeRefusal(r,holder,marker,0,403);
            await Uses(r,3,0);
            await Monitor(p);await Monitor(q);
            await p.Save(holder,"Link",second,new Dictionary<string,string>{{"$ref",second}});
            await ProposeRefusal(p,holder,marker,0,409,"reference_in_use");
            await Uses(r,2,1);
            await q.Input(holder,path,Ref(second));await q.Button(holder,path);await r.Confirm(holder,path,Datum(true,Ref(second)));
            await ProposeRefusal(p,holder,marker,0,409,"reference_in_use");
            await Uses(r,1,2);
            await DataSave(p,holder,"Links",true,"["+Ref(first)+","+Ref(second)+"]");
            await ProposeRefusal(p,holder,marker,0,409,"reference_in_use");
            await DataSave(p,holder,"Links",true,"["+Ref(second)+"]");
            await r.Confirm(holder,"Link",new Dictionary<string,string>{{"$ref",second}});
            // A local draft pointing to the old object is not sent to the
            // server during preflight; it cannot resurrect a retired target.
            await q.Input(holder,"Link",first);
            await Uses(r,0,3);
            await q.Input(first,"Count","99");await p.Input(second,"Count","22");
            await FormMode(p,holder,"delete-object","RefSchema","RefOne");
            await Rebut(p,q,holder,"object:new",holder,"object:new",store);
            await Consent(p,q,holder,"object:new",holder,"object:new");
            await FormReady(p,holder);await r.Wait("!"+Listed(first));
            That((await r.Eval("call('/api/reference-uses?kind=impact&source='+encodeURIComponent("+J(first)+")).then(()=>0,e=>e.status)")).I()==403,"Retired location exposed");
            var before=Snapshot(store);
            await q.Button(holder,"Link");await q.Wait(Page.State(holder,"Link")+".state.textContent.includes('Confirmed reference or retired target')");
            Same(store,before);
            await q.Input(holder,path,Ref(first));await q.Button(holder,path);
            await q.Wait(Page.State(holder,path)+".state.textContent.includes('Confirmed reference or retired target')");
            Same(store,before);
            That((await q.Eval(Page.State(holder,"Link")+".dirty&&"+Page.State(first,"Count")+".dirty"))!.GetValue<bool>(),"Retirement discarded local draft");
            await p.Button(second,"Count");await r.Confirm(second,"Count",22);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable",authored:false);
        try
        {
            That(!File.Exists(Path.Combine(removed["output"].S(),"ref-one.celem")),"Retired object reconstructed");
            var data=Element(removed,holder)["typedData"]!;
            That(data["Link"]!["reference"].S()==second&&data["Nested"]!["members"]!["Link"]!["reference"].S()==second&&
                 data["Links"]!["items"]![0]!["reference"].S()==second&&Element(removed,second)["typedData"]!["Count"]!["scalar"].I()==22,"Independent references or values lost");
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(holder);
            That(!(await p.Eval("[..."+Page.State(holder,"Link")+".input.options].some(option=>option.value==="+J(first)+")"))!.GetValue<bool>(),"Retired target appeared in new selector");
            await FormMode(p,holder,"restore-object","RefSchema","RefOne");await p.Button(holder,"object:new");await FormReady(p,holder);
            await p.Open(first);await p.Confirm(first,"Count",3);await p.Confirm(first,"Label","one");
            // Reopen fetches the current authoritative picker.
            await p.Close(holder);await p.Open(holder);
            await p.Wait("[..."+Page.State(holder,"Link")+".input.options].some(o=>o.value==="+J(first)+"&&!o.disabled)");
            await Uses(p,0,3);
            await p.Save(holder,"Link",first,new Dictionary<string,string>{{"$ref",first}});
            await Uses(p,1,2);
            Console.WriteLine("IMPACT closed roots 3 -> 2 -> 1 -> 0, prior only, retired hidden, restart and restore, new direct link");
            await ProposeRefusal(p,holder,marker,2,409,"reference_in_use");
        }
        var restored=await Build(store,Frames(store).Count,digest,"portable",authored:false);
        try{That(Element(restored,first)["typedData"]!["Count"]!["scalar"].I()==3&&Element(restored,holder)["typedData"]!["Link"]!["reference"].S()==first,"Grouped restore or new reference lost");Same(source+"-offline",original);}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("closed integrated data-only native incoming direct/compound/array reference index, blocked then permitted object deletion and grouped Undo, retired target refusal, independent draft and data, restart and actual Build");
    }
}
