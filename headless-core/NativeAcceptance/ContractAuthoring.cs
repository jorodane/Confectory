using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ContractAuthoring()
    {
        string source=Path.Combine(tools.Root,"contract-authoring"),store=source+"-store",anchor=Id("Anchorone"),caller=Id("StartBody"),
            info=Id("Independent"),twin=Id("Twininfo"),owner=Id("Instance"),module=Id("Rulesnew"),
            slot=Id("Rateslot"),providerA=Id("Ratebodya"),providerB=Id("Ratebodyb"),
            slotTwo=Id("Totalslot"),providerC=Id("Totalbodya"),providerD=Id("Totalbodyb");
        await tools.Emit(source);
        string Symbol(string id)=>"E"+Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(J(id)))).ToLowerInvariant()[..24];
        string Clr(string id,string space="Information")=>$"Confectory.{space}.{Symbol(id.Split("::")[0])}.{Symbol(id)}";
        string val=Clr(info),reference=Clr(info,"Reference"),twinVal=Clr(twin),twinRef=Clr(twin,"Reference"),moduleType=Clr(module),payload=Clr(Id("BaseSchema"));
        Append(source,"project.cproj","""
            element Rateslot function "rate-slot.celem";
            element Ratebodya implementation "rate-a.celem";
            element Ratebodyb implementation "rate-b.celem";
            element Totalslot function "total-slot.celem";
            element Totalbodya implementation "total-a.celem";
            element Totalbodyb implementation "total-b.celem";
            """);
        Write(source,"rate-slot.celem",$"function {slot} ({payload} input) -> int {{ }}");
        Write(source,"rate-a.celem",$"implementation {providerA} for {slot} ({payload} input) -> int {{ body common \"rate-a.csbody\"; }}");
        Write(source,"rate-b.celem",$"implementation {providerB} for {slot} ({payload} input) -> int {{ body common \"rate-b.csbody\"; }}");
        Write(source,"rate-a.csbody","return input.Count + 10;");Write(source,"rate-b.csbody","return input.Count + 12;");
        Write(source,"total-slot.celem",$"function {slotTwo} (int input) -> int {{ }}");
        Write(source,"total-a.celem",$"implementation {providerC} for {slotTwo} (int input) -> int {{ body common \"total-a.csbody\"; }}");
        Write(source,"total-b.celem",$"implementation {providerD} for {slotTwo} (int input) -> int {{ body common \"total-b.csbody\"; }}");
        Write(source,"total-a.csbody","return input + 2;");Write(source,"total-b.csbody","return input + 4;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string initial=J(new[]{new{name="Count",type="int"}}),expanded=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"}}),
            tooLate=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"},new{name="Extra",type="bool"}}),
            slots=J(new[]{new{function=slot,provider=providerA},new{function=slotTwo,provider=providerC}}),providerField="$module-default:"+slot,secondProviderField="$module-default:"+slotTwo,fields="$information-fields",attachment="$module-attachment";
        async Task Draft(Page page,string kind,string name,string definition)
        {
            string form=Page.Field(anchor,"contract:new");
            await page.Fill(form+".querySelector('[data-part=\"contract-kind\"]')",kind);
            await page.Fill(form+".querySelector('[data-part=\"contract-name\"]')",name);
            await page.Fill(form+".querySelector('[data-part=\"contract-definition\"]')",definition);
        }
        async Task Create(Page page,Page peer,string kind,string name,string definition)
        {await Draft(page,kind,name,definition);await page.Button(anchor,"contract:new");await peer.Wait(Listed(Id(name)));await page.Wait("!"+Page.State(anchor,"contract:new")+".dirty&&!"+Page.State(anchor,"contract:new")+".pending");}
        async Task Function(Page p,Page r,string name,string[] types,string body)
        {
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=\"function-name\"]')",name);
            await p.Fill(form+".querySelector('[data-part=\"return-type\"]')","bool");
            for(int i=0;i<types.Length;i++)
            {
                await p.Fill(form+$".querySelector('[data-parameter-name=\"{i}\"]')","arg"+i);
                await p.Fill(form+$".querySelector('[data-parameter-type=\"{i}\"]')",types[i]);
            }
            await p.Fill(form+".querySelector('[data-part=\"function-source\"]')",body);
            await p.Button(caller,"function:new");await r.Wait(Listed(Id(name+"_Body")));
            await p.Wait("!"+Page.State(caller,"function:new")+".dirty&&!"+Page.State(caller,"function:new")+".pending");
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r}){await page.Open(anchor);await page.Open(caller);}
            await Monitor(p);await Monitor(q);await Monitor(limited);
            await Draft(p,"schema","Independent",initial);
            string kindForm=Page.Field(anchor,"kind:new");await q.Fill(kindForm+".querySelector('[data-part=\"kind-name\"]')","Independent");
            await q.Fill(kindForm+".querySelector('[data-part=\"kind-members\"]')",J(new[]{new{id="yes",name="Yes"}}));
            await Rebut(p,q,anchor,"contract:new",anchor,"kind:new",store);await q.Button(anchor,"kind:new","초안 취소");
            await p.Button(anchor,"contract:new");await r.Wait(Listed(info));await p.Wait("!"+Page.State(anchor,"contract:new")+".pending");
            foreach(var page in new[]{p,q,r})await page.Open(info);
            await r.Confirm(info,fields,initial);
            await p.Wait("schemaEditBootstrap.get('Independent')?.nominal===true");
            await FormMode(q,anchor,"reuse","Independent","Olddraft");await Initial(q,anchor,"Count","9");
            await p.Input(info,fields,expanded);await Rebut(p,q,info,fields,anchor,"object:new",store);
            await q.Button(anchor,"object:new","초안 취소");
            await p.Button(info,fields);await r.Confirm(info,fields,expanded);
            await p.Wait("schemaEditBootstrap.get('Independent')?.fields.Label==='string'");
            await Create(p,r,"schema","Twininfo",expanded);
            await FormMode(q,anchor,"reuse","Independent","Instance");await Initial(q,anchor,"Count","17");await Initial(q,anchor,"Label","native");
            await p.Input(info,fields,tooLate);await Rebut(q,p,anchor,"object:new",info,fields,store);
            await p.Button(info,fields,"초안 취소");
            await q.Button(anchor,"object:new");await FormReady(q,anchor);await r.Open(owner);await r.Confirm(owner,"Count",17);await r.Confirm(owner,"Label","native");
            await p.Open(owner);await p.Save(owner,"Count","23",23);await r.Confirm(owner,"Count",23);
            await ProposeRefusal(p,info,fields,2,403); // populated contract cannot grow
            await Create(q,r,"module","Rulesnew",slots);
            foreach(var page in new[]{p,q,r})await page.Open(module);
            await r.Confirm(module,providerField,providerA);await r.Confirm(module,secondProviderField,providerC);
            var contract=Parse((await p.Eval(Page.State(module,"$definition")+".input.value")).S());
            string shape=contract["nominal"]!["ShapeHash"]?.S()??contract["nominal"]!["shapeHash"].S();
            await p.Input(module,providerField,providerB);
            await RejectSubmit(p,module,providerField,Id("BonusBody"),store,"Invalid field value");await p.Button(module,providerField,"초안 취소");
            await p.Wait("[..."+Page.State(owner,attachment)+".input.options].some(o=>o.value==="+J(module)+")");
            await p.Save(owner,attachment,module,module);await r.Confirm(owner,attachment,module);
            await p.Wait(Page.State(owner,attachment)+".input.disabled");
            var attachBytes=Snapshot(store);var priorAttach=(await p.Eval("recorded.findLast(r=>r.path==='/api/submit'&&r.body.field==="+J(attachment)+").body"))!;
            That(await Api(p,"/api/submit",priorAttach)==200,"Exact attachment receipt retry refused");Same(store,attachBytes);
            await p.Wait("functionTypeChoices.some(t=>t.type==="+J(twinRef)+")&&functionTypeChoices.some(t=>t.type==="+J(moduleType)+")");
            await Function(p,r,"Checktypes",[val,reference,twinVal,twinRef],$"return typeof({val}).IsValueType && typeof({reference}).IsValueType && typeof({val})!=typeof({twinVal}) && typeof({reference})!=typeof({twinRef}) && arg0.Count==0 && !arg1.IsBound;");
            await Function(p,r,"Checkmodule",[moduleType],$"return typeof({moduleType}).IsInterface && typeof({moduleType}).GetMethods().Length==2 && global::System.Array.Exists(typeof({moduleType}).GetMethods(), method => method.GetParameters()[0].ParameterType==typeof({payload}));");
            string body=$"Console.WriteLine(\"types=\"+calls.Checktypes.Invoke(default({val}),default({reference}),default({twinVal}),default({twinRef}))); Console.WriteLine(\"module=\"+calls.Checkmodule.Invoke(null!)); return 0;";
            await p.Save(caller,"body:common",body,body);await r.Confirm(caller,"body:common",body);
            await ProposeRefusal(p,twin,fields,1,403); // actual native signature now depends on it
            await p.Input(module,providerField,providerB);await q.Input(module,providerField,providerB);
            await Rebut(p,q,module,providerField,module,providerField,store);await q.Button(module,providerField,"초안 취소");
            await q.Input(module,secondProviderField,providerD);
            await p.Button(module,providerField);await q.Button(module,secondProviderField);
            await r.Confirm(module,providerField,providerB);await r.Confirm(module,secondProviderField,providerD);
            var after=Parse((await r.Eval(Page.State(module,"$definition")+".input.value")).S());
            That((after["nominal"]!["ShapeHash"]?.S()??after["nominal"]!["shapeHash"].S())==shape,"Provider edit changed module CLR shape");
            That(await Api(limited,"/api/read",new{id=info})==403&&!(await limited.Eval("notices.some(n=>n.id==="+J(module)+")"))!.GetValue<bool>(),"Nominal contract permission leak");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");await p.Open(info);await p.Confirm(info,fields,expanded);
            await p.Open(owner);await p.Confirm(owner,"Count",23);await p.Confirm(owner,attachment,module);
            await p.Open(module);await p.Confirm(module,providerField,providerB);await p.Confirm(module,secondProviderField,providerD);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["stdout"]?.S()??receipt["runOutput"]?.S()??receipt.ToJsonString();
            That(output.Contains("types=True",StringComparison.Ordinal)&&output.Contains("module=True",StringComparison.Ordinal),"Actual generated nominal CLR execution differs: "+output);
            var report=receipt["report"]!;
            string bindings=report["bindings"]!.ToJsonString();
            That(bindings.Contains(owner,StringComparison.Ordinal)&&bindings.Contains(providerB,StringComparison.Ordinal)&&bindings.Contains(providerD,StringComparison.Ordinal),"Selected default provider missing from native bindings");
            string folder=receipt["output"].S();
            // Existing headless native module Compile/Run, explicitly on the
            // disposable reconstructed tree, not the ordinary editor Save.
            var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(build.Code==0,"Legacy module harness build: "+build.Err);
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            string workspace=Path.Combine(tools.Root,"contract-module-execution");
            var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(folder,"project.cproj"),workspace,owner,module,"portable"],useTemp:true);
            That(compiled.Code==0,"Explicit native module Compile failed: "+compiled.Err+" "+compiled.Out);
            var closure=Parse(compiled.Out)["Closure"]!;
            That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slot&&row["Implementation"].S()==providerB)&&
                closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slotTwo&&row["Implementation"].S()==providerD),"Module closure picked wrong provider");
            var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,closure["Id"].S(),slot,"[{\"Count\":5}]"],useTemp:true);
            That(run.Code==0&&Parse(run.Out)["Value"].I()==17,"Actual typed module dispatch failed: "+run.Err+" "+run.Out);
            var runTwo=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,closure["Id"].S(),slotTwo,"[5]"],useTemp:true);
            That(runTwo.Code==0&&Parse(runTwo.Out)["Value"].I()==9,"Actual independent module dispatch failed: "+runTwo.Out);
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("standalone native Information creation/additive-before-use, distinct struct/reference CLR signatures, typed Module declaration and default selection, object attachment, target-only draft conflict, restart and actual Build/Run/module dispatch");
    }
}
