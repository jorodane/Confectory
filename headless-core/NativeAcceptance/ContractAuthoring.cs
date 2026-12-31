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
        string child=Id("Childrules"),childOwner=Id("Childinstance"),extra=Id("Extraslot"),extraBody=Id("Extrabody"),parentField="$module-extends";
        string side=Id("Siderules"),combined=Id("Combinedrules"),captured=Id("Other"),last=Id("Finalslot"),lastBody=Id("Finalbody"),includes="$module-includes",unused=Id("Unusedrules"),unrelated=Id("Peerrules"),member="$module-member:"+slot;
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
            element Extraslot function "extra-slot.celem";
            element Extrabody implementation "extra-body.celem";
            element Finalslot function "final-slot.celem";
            element Finalbody implementation "final-body.celem";
            """);
        Write(source,"rate-slot.celem",$"function {slot} ({payload} input) -> int {{ }}");
        Write(source,"rate-a.celem",$"implementation {providerA} for {slot} ({payload} input) -> int {{ body common \"rate-a.csbody\"; }}");
        Write(source,"rate-b.celem",$"implementation {providerB} for {slot} ({payload} input) -> int {{ body common \"rate-b.csbody\"; }}");
        Write(source,"rate-a.csbody","return input.Count + 10;");Write(source,"rate-b.csbody","return input.Count + 12;");
        Write(source,"total-slot.celem",$"function {slotTwo} (int input) -> int {{ }}");
        Write(source,"total-a.celem",$"implementation {providerC} for {slotTwo} (int input) -> int {{ body common \"total-a.csbody\"; }}");
        Write(source,"total-b.celem",$"implementation {providerD} for {slotTwo} (int input) -> int {{ body common \"total-b.csbody\"; }}");
        Write(source,"total-a.csbody","return input + 2;");Write(source,"total-b.csbody","return input + 4;");
        Write(source,"extra-slot.celem",$"function {extra} (int input) -> int {{ }}");
        Write(source,"extra-body.celem",$"implementation {extraBody} for {extra} (int input) -> int {{ body common \"extra-body.csbody\"; }}");
        Write(source,"extra-body.csbody","return input + 30;");
        Write(source,"final-slot.celem",$"function {last} (int input) -> int {{ }}");
        Write(source,"final-body.celem",$"implementation {lastBody} for {last} (int input) -> int {{ body common \"final-body.csbody\"; }}");
        Write(source,"final-body.csbody","return input + 40;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string initial=J(new[]{new{name="Count",type="int"}}),expanded=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"}}),
            tooLate=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"},new{name="Extra",type="bool"}}),
            slots=J(new[]{new{function=slot,provider=providerA}}),growth=J(new[]{new{function=slotTwo,provider=providerC}}),requirements="$module-requirements",overrideField="$module-override:"+slot,providerField="$module-default:"+slot,secondProviderField="$module-default:"+slotTwo,fields="$information-fields",attachment="$module-attachment";
        static async Task AddPartField(Page page,string form,string name,string type)
        {
            await page.Click(form+".querySelector('[data-add-part-field]')");
            await page.Fill(form+".querySelector('[data-part-row]:last-child [data-part-name]')",name);
            await page.Fill(form+".querySelector('[data-part-row]:last-child [data-part-type]')",type);
        }
        static async Task AddSlot(Page page,string form,string feature,string implementation)
        {
            await page.Fill(form+".querySelector('[data-add-requirement]')",feature);
            await page.Fill(form+".querySelector("+J("[data-requirement='"+feature+"']")+")",implementation);
        }
        async Task Draft(Page page,string kind,string name,string definition)
        {
            string form=Page.Field(anchor,"contract:new");
            await page.Fill(form+".querySelector('[data-part=\"contract-kind\"]')",kind);
            await page.Fill(form+".querySelector('[data-part=\"contract-name\"]')",name);
            if(kind=="module")
            {
                foreach(var entry in Parse(definition).AsArray())
                    await AddSlot(page,form,entry!["function"].S(),entry["provider"].S());
            }
            else foreach(var entry in Parse(definition).AsArray())
                await AddPartField(page,form,entry!["name"].S(),entry["type"].S());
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
        async Task CheckPorts(Page page)
            {
                var impact=await page.Eval("call('/api/reference-uses?kind=impact&source='+encodeURIComponent("+J(info)+"))");
                var ports=impact!["signatures"]!.AsArray();
                That(ports.Count==2&&ports.All(x=>x!["function"].S()==Id("Checktypes"))&&
                    ports[0]!["type"].S()==val&&ports[1]!["type"].S()==reference&&impact["schemaGuard"].S()=="signature"&&
                    !impact.ToJsonString().Contains(twin),"Confused same shape Information ports "+impact);
                Console.WriteLine("IMPACT public Function nominal struct and reference inputs isolated; exact schema evolution guard");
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
            await AddPartField(p,Page.Field(info,fields),"Label","string");await Rebut(p,q,info,fields,anchor,"object:new",store);
            await q.Button(anchor,"object:new","초안 취소");
            await p.Button(info,fields);await r.Confirm(info,fields,expanded);
            await p.Wait("schemaEditBootstrap.get('Independent')?.fields.Label==='string'");
            await Create(p,r,"schema","Twininfo",expanded);
            foreach(var page in new[]{p,q,r})await page.Wait("windows.get("+J(anchor)+")?.schemas.get('Independent')?.version===2");
            await FormMode(q,anchor,"reuse","Independent","Instance");await Initial(q,anchor,"Count","17");await Initial(q,anchor,"Label","native");
            await p.Input(info,fields,tooLate);await Rebut(q,p,anchor,"object:new",info,fields,store);
            await p.Button(info,fields,"초안 취소");
            await q.Button(anchor,"object:new");await FormReady(q,anchor);await r.Open(owner);await r.Confirm(owner,"Count",17);await r.Confirm(owner,"Label","native");
            await p.Open(owner);await p.Save(owner,"Count","23",23);await r.Confirm(owner,"Count",23);
            await ProposeRefusal(p,info,fields,2,403); // old bare shape editor remains locked
            await FormMode(q,anchor,"reuse","Independent","Childinstance");await Initial(q,anchor,"Count","7");await Initial(q,anchor,"Label","child");
            await q.Button(anchor,"object:new");await FormReady(q,anchor);await q.Open(childOwner);await r.Open(childOwner);
            foreach(var page in new[]{p,q,r})
                await page.Wait("windows.get("+J(anchor)+")?.schemas.get('Independent')?.activeAdd===true&&windows.get("+J(anchor)+")?.schemas.get('Independent')?.consumers===2&&windows.get("+J(anchor)+")?.schemas.get('Independent')?.version===4");
            await FormMode(p,anchor,"field","Independent");await Define(p,anchor,0,"Activeflag","bool","true");
            await FormMode(q,anchor,"field","Independent");await Define(q,anchor,0,"Activeflag","bool","false");
            await Rebut(p,q,anchor,"object:new",anchor,"object:new",store);await q.Button(anchor,"object:new","초안 취소");
            await q.Input(childOwner,"Count","8");
            await p.Button(anchor,"object:new");await FormReady(p,anchor);await r.Confirm(owner,"Activeflag",true);await r.Confirm(childOwner,"Activeflag",true);
            await q.Button(childOwner,"Count");await r.Confirm(childOwner,"Count",8);
            await p.Save(owner,"Activeflag","false",false);await r.Confirm(owner,"Activeflag",false);
            await r.Confirm(owner,"Count",23);await r.Confirm(childOwner,"Count",8);
            await p.Wait("JSON.parse("+Page.State(info,"$definition")+".input.value).fields.some(f=>f.name==='Activeflag')");
            // Keep the original equal-shape nominal identity test and also
            // prove that a structured reference freezes active evolution.
            string fullShape=J(new[]{new{name="Count",type="int"},new{name="Label",type="string"},new{name="Activeflag",type="bool"}});
            await p.Open(twin);await p.Save(twin,fields,fullShape,fullShape);await r.Open(twin);await r.Confirm(twin,fields,fullShape);
            foreach(var page in new[]{p,q,r})
                await page.Wait("windows.get("+J(anchor)+")?.schemas.get('Twininfo')?.fields.Activeflag==='bool'&&windows.get("+J(anchor)+")?.schemas.get('Twininfo')?.version===2");
            await FormMode(q,anchor,"reuse","Twininfo","Twininstance");await Initial(q,anchor,"Count","4");await Initial(q,anchor,"Label","twin");await Initial(q,anchor,"Activeflag","true");
            await q.Button(anchor,"object:new");await FormReady(q,anchor);
            await p.Wait("schemaEditBootstrap.get('Twininfo')?.activeAdd===true");
            await Create(q,r,"schema","Holderinfo",J(new[]{new{name="Link",type="native:single:reference:"+twin}}));
            await p.Wait("schemaEditBootstrap.get('Twininfo')?.activeAdd!==true");
            await ProposeRefusal(p,anchor,"schema:field:Twininfo:Unsafe",3,409,"reference_unverified");
            await Create(p,r,"module","Unusedrules",J(new[]{new{function=slot,provider=providerA},new{function=slotTwo,provider=providerC}}));
            foreach(var page in new[]{p,q,r})await page.Open(unused);
            await p.Save(unused,providerField,providerB,providerB);await q.Confirm(unused,providerField,providerB);
            await q.Input(unused,providerField,providerA);await p.Input(unused,member,"false");
            await Rebut(p,q,unused,member,unused,member,store);
            await Consent(p,q,unused,member,unused,member);await r.Confirm(unused,member,false);
            await r.Wait("!"+Page.State(unused,providerField));
            await q.Wait(Page.State(unused,providerField)+".removed&&"+Page.State(unused,providerField)+".dirty&&"+Page.State(unused,providerField)+".input.value==="+J(providerA));
            await ProposeRefusal(p,unused,providerField,2,403);
            await p.Input(unused,member,"true");await Consent(p,q,unused,member,unused,member);await r.Confirm(unused,member,true);await r.Confirm(unused,providerField,providerB);
            await q.Wait("!"+Page.State(unused,providerField)+".removed&&"+Page.State(unused,providerField)+".dirty&&"+Page.State(unused,providerField)+".input.value==="+J(providerA));
            await q.Button(unused,providerField,"초안 취소");
            await p.Save(unused,member,"false",false);await r.Confirm(unused,member,false);
            await Create(q,r,"module","Rulesnew",slots);
            foreach(var page in new[]{p,q,r})await page.Open(module);
            await r.Confirm(module,providerField,providerA);
            await p.Input(module,providerField,providerB);
            await RejectSubmit(p,module,providerField,Id("BonusBody"),store,"Invalid field value");await p.Button(module,providerField,"초안 취소");
            await p.Wait("[..."+Page.State(owner,attachment)+".input.options].some(o=>o.value==="+J(module)+")");
            await p.Save(owner,attachment,module,module);await r.Confirm(owner,attachment,module);
            await p.Wait("!"+Page.State(owner,attachment)+".input.disabled");
            await q.Open(owner);await r.Wait(Page.State(owner,overrideField)+"!==undefined");
            foreach(var page in new[]{p,q})await AddSlot(page,Page.Field(module,requirements),slotTwo,providerC);
            await Rebut(p,q,module,requirements,module,requirements,store);await q.Button(module,requirements,"초안 취소");
            await p.Button(module,requirements);await r.Confirm(module,requirements,growth);
            await r.Confirm(module,secondProviderField,providerC);
            await r.Wait(Page.State(owner,"$module-override:"+slotTwo)+"!==undefined");
            await p.Wait("JSON.parse("+Page.State(module,"$definition")+".input.value).requirements.length===2");
            var contract=Parse((await p.Eval(Page.State(module,"$definition")+".input.value")).S());
            string shape=contract["nominal"]!["ShapeHash"]?.S()??contract["nominal"]!["shapeHash"].S();
            // Native object-level provider precedence is independent of the
            // module default. Confirm and clear a selection, then retain it.
            await p.Save(owner,overrideField,providerA,providerA);await r.Confirm(owner,overrideField,providerA);
            await p.Save(owner,overrideField,"","");await r.Confirm(owner,overrideField,"");
            await p.Save(owner,overrideField,providerA,providerA);await r.Confirm(owner,overrideField,providerA);

            var attachBytes=Snapshot(store);var priorAttach=(await p.Eval("recorded.findLast(r=>r.path==='/api/submit'&&r.body.field==="+J(attachment)+").body"))!;
            That(await Api(p,"/api/submit",priorAttach)==200,"Exact attachment receipt retry refused");Same(store,attachBytes);
            await p.Wait("functionTypeChoices.some(t=>t.type==="+J(twinRef)+")&&functionTypeChoices.some(t=>t.type==="+J(moduleType)+")");
            await Function(p,r,"Checktypes",[val,reference,twinVal,twinRef],$"return typeof({val}).IsValueType && typeof({reference}).IsValueType && typeof({val})!=typeof({twinVal}) && typeof({reference})!=typeof({twinRef}) && arg0.Count==0 && !arg0.Activeflag && !arg1.IsBound;");
            await CheckPorts(r);
            That((await limited.Eval("call('/api/reference-uses?kind=impact&source='+encodeURIComponent("+J(info)+")).then(()=>0,e=>e.status)")).I()==403,"Limited role saw uses");
            await Function(p,r,"Checkmodule",[moduleType],$"return typeof({moduleType}).IsInterface && typeof({moduleType}).GetMethods().Length==2 && global::System.Array.Exists(typeof({moduleType}).GetMethods(), method => method.GetParameters()[0].ParameterType==typeof({payload}));");
            string body=$"Console.WriteLine(\"types=\"+calls.Checktypes.Invoke(default({val}),default({reference}),default({twinVal}),default({twinRef}))); Console.WriteLine(\"module=\"+calls.Checkmodule.Invoke(null!)); return 0;";
            await p.Save(caller,"body:common",body,body);await r.Confirm(caller,"body:common",body);
            await ProposeRefusal(p,module,requirements,1,403);
            await r.Wait("schemaEditBootstrap.get('Independent')?.activeAdd!==true");
            await ProposeRefusal(p,anchor,"schema:field:Independent:Later",5,409,"reference_unverified");
            await Create(q,r,"module","Childrules",J(new[]{new{function=extra,provider=extraBody}}));
            foreach(var page in new[]{p,q,r})await page.Open(child);
            await p.Wait("[..."+Page.State(child,parentField)+".input.options].some(o=>o.value==="+J(module)+")");
            await p.Input(child,parentField,module);await RejectSubmit(p,child,parentField,child,store,"Invalid field value");
            await p.Save(child,parentField,module,module);await r.Confirm(child,parentField,module);
            await ProposeRefusal(p,child,parentField,1,403);
            var inherited=Parse((await r.Eval(Page.State(child,"$definition")+".input.value")).S());
            That(inherited["requirements"]!.AsArray().Count==3,"Native inherited requirement missing");
            await q.Save(childOwner,attachment,child,child);await r.Confirm(childOwner,attachment,child);
            await r.Wait(Page.State(childOwner,overrideField)+"!==undefined");

            await ProposeRefusal(p,twin,fields,1,403); // actual native signature now depends on it
            await p.Input(module,providerField,providerB);await q.Input(module,providerField,providerB);
            await Rebut(p,q,module,providerField,module,providerField,store);await q.Button(module,providerField,"초안 취소");
            await q.Input(module,secondProviderField,providerD);
            await p.Button(module,providerField);await q.Button(module,secondProviderField);
            await r.Confirm(module,providerField,providerB);await r.Confirm(module,secondProviderField,providerD);
            await r.Wait("JSON.parse("+Page.State(child,"$definition")+".input.value).defaults.some(d=>d.implementation==="+J(providerB)+")");
            await r.Wait("JSON.parse("+Page.State(module,"$definition")+".input.value).defaults.some(d=>d.implementation==="+J(providerB)+")&&JSON.parse("+Page.State(module,"$definition")+".input.value).defaults.some(d=>d.implementation==="+J(providerD)+")");
            var after=Parse((await r.Eval(Page.State(module,"$definition")+".input.value")).S());
            That((after["nominal"]!["ShapeHash"]?.S()??after["nominal"]!["shapeHash"].S())==shape,"Provider edit changed module CLR shape");
            // Native include is distinct from extends. Two disjoint,
            // typed-signature-locked sources supply three inherited slots.
            await Create(q,r,"module","Siderules",J(new[]{new{function=extra,provider=extraBody}}));
            await p.Wait("functionTypeChoices.some(t=>t.type==="+J(Clr(side))+")");
            await Function(p,r,"Lockside",[Clr(side)],$"return typeof({Clr(side)}).IsInterface;");
            await Create(p,r,"module","Combinedrules",J(new[]{new{function=last,provider=lastBody}}));
            foreach(var page in new[]{p,q,r}){await page.Open(combined);await page.Open(captured);}
            string includeList=J(new[]{module,side});
            await p.Input(combined,includes,includeList);
            await RejectSubmit(p,combined,includes,J(new[]{module,module}),store,"Invalid field value");
            await q.Input(combined,includes,includeList);
            await Rebut(p,q,combined,includes,combined,includes,store);await q.Button(combined,includes,"초안 취소");
            await p.Button(combined,includes);await r.Confirm(combined,includes,includeList);
            await p.Wait("JSON.parse("+Page.State(combined,"$definition")+".input.value).requirements.length===4");
            await r.Wait("JSON.parse("+Page.State(combined,"$definition")+".input.value).requirements.length===4");
            // An imported local direct leaf is eligible without changing its
            // baseline declaration. Rebinding keeps all preceding required
            // function IDs and exact owner override targets.
            await p.Save(captured,attachment,module,module);await q.Confirm(captured,attachment,module);await r.Confirm(captured,attachment,module);
            await p.Save(captured,overrideField,providerA,providerA);await q.Confirm(captured,overrideField,providerA);await r.Confirm(captured,overrideField,providerA);
            await p.Wait("[..."+Page.State(captured,attachment)+".input.options].some(o=>o.value==="+J(combined)+")");
            await Create(q,r,"module","Peerrules",J(new[]{new{function=slot,provider=providerA},new{function=slotTwo,provider=providerC}}));
            await p.Input(captured,attachment,combined);
            await RejectSubmit(p,captured,attachment,unrelated,store,"Invalid field value");
            await RejectSubmit(p,captured,attachment,side,store,"Invalid field value");
            await q.Input(captured,overrideField,providerB);
            await Rebut(p,q,captured,attachment,captured,attachment,store);await q.Button(captured,overrideField,"초안 취소");
            await p.Button(captured,attachment);await r.Confirm(captured,attachment,combined);
            await r.Confirm(captured,overrideField,providerA);
            await r.Wait(Page.State(captured,"$module-override:"+last)+"!==undefined");
            await r.Confirm(captured,"Name","initial");
            await ProposeRefusal(p,captured,attachment,1,409,"stale_revision");
            await ProposeRefusal(p,module,member,0,403);
            // Included default projection must follow source changes, while
            // the already confirmed owner-level choice stays untouched.
            await p.Save(module,providerField,providerA,providerA);
            await r.Wait("JSON.parse("+Page.State(combined,"$definition")+".input.value).defaults.some(d=>d.implementation==="+J(providerA)+")");
            await p.Save(module,providerField,providerB,providerB);
            await r.Wait("JSON.parse("+Page.State(combined,"$definition")+".input.value).defaults.some(d=>d.implementation==="+J(providerB)+")");
            await r.Confirm(captured,overrideField,providerA);
            await Function(p,r,"Checkcombined",[Clr(combined)],$"return typeof({Clr(combined)}).IsInterface && typeof({Clr(combined)}).GetMethods().Length==4;");
            string finalBody=body.Replace("return 0;",$"Console.WriteLine(\"combined=\"+calls.Checkcombined.Invoke(null!)); return 0;");
            await p.Save(caller,"body:common",finalBody,finalBody);await r.Confirm(caller,"body:common",finalBody);

            That(await Api(limited,"/api/read",new{id=info})==403&&!(await limited.Eval("notices.some(n=>n.id==="+J(module)+")"))!.GetValue<bool>(),"Nominal contract permission leak");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var removedReceipt=await Build(store,revision,digest,"portable");
        try
        {
            string removed=File.ReadAllText(Path.Combine(removedReceipt["output"].S(),"overlay-contract-Unusedrules.celem"));
            That(!removed.Contains(slot,StringComparison.Ordinal)&&removed.Contains(slotTwo,StringComparison.Ordinal),"Removed requirement present in native reconstruction");
        }
        finally{DeleteBuild(removedReceipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");
            await CheckPorts(p);
            await p.Open(unused);await p.Confirm(unused,member,false);await p.Wait("!"+Page.State(unused,providerField));
            await p.Save(unused,member,"true",true);await p.Confirm(unused,providerField,providerB);
            revision++;
            await p.Open(info);await p.Wait("JSON.parse("+Page.State(info,fields)+".input.value).some(f=>f.name===\"Activeflag\")");
            await p.Open(owner);await p.Confirm(owner,"Count",23);await p.Confirm(owner,"Activeflag",false);await p.Confirm(owner,attachment,module);await p.Confirm(owner,overrideField,providerA);
            await p.Open(module);await p.Confirm(module,providerField,providerB);await p.Confirm(module,secondProviderField,providerD);
            await p.Open(child);await p.Confirm(child,parentField,module);await p.Open(childOwner);await p.Confirm(childOwner,attachment,child);await p.Confirm(childOwner,"Activeflag",true);await p.Confirm(childOwner,"Count",8);
            await p.Open(combined);await p.Confirm(combined,includes,J(new[]{module,side}));await p.Open(captured);await p.Confirm(captured,attachment,combined);await p.Confirm(captured,overrideField,providerA);await p.Confirm(captured,"Name","initial");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["stdout"]?.S()??receipt["runOutput"]?.S()??receipt.ToJsonString();
            That(output.Contains("types=True",StringComparison.Ordinal)&&output.Contains("module=True",StringComparison.Ordinal)&&output.Contains("combined=True",StringComparison.Ordinal),"Actual generated nominal CLR execution differs: "+output);
            var report=receipt["report"]!;
            string bindings=report["bindings"]!.ToJsonString();
            That(bindings.Contains(owner,StringComparison.Ordinal)&&bindings.Contains(childOwner,StringComparison.Ordinal)&&bindings.Contains(providerA,StringComparison.Ordinal)&&bindings.Contains(providerB,StringComparison.Ordinal)&&bindings.Contains(extraBody,StringComparison.Ordinal)&&bindings.Contains(providerD,StringComparison.Ordinal),"Selected default provider missing from native bindings");
            string folder=receipt["output"].S();
            string restored=File.ReadAllText(Path.Combine(folder,"overlay-contract-Unusedrules.celem"));
            That(restored.Contains(slot,StringComparison.Ordinal)&&restored.Contains(providerB,StringComparison.Ordinal),"Native Undo lost archived provider");
            // Existing headless native module Compile/Run, explicitly on the
            // disposable reconstructed tree, not the ordinary editor Save.
            var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(build.Code==0,"Legacy module harness build: "+build.Err);
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            string workspace=Path.Combine(tools.Root,"contract-module-execution");
            var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(folder,"project.cproj"),workspace,owner,module,"portable"],useTemp:true);
            That(compiled.Code==0,"Explicit native module Compile failed: "+compiled.Err+" "+compiled.Out);
            var closure=Parse(compiled.Out)["Closure"]!;
            That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slot&&row["Implementation"].S()==providerA)&&
                closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slotTwo&&row["Implementation"].S()==providerD),"Module closure picked wrong provider");
            var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,closure["Id"].S(),slot,"[{\"Count\":5}]"],useTemp:true);
            That(run.Code==0&&Parse(run.Out)["Value"].I()==15,"Actual typed module dispatch failed: "+run.Err+" "+run.Out);
            var runTwo=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,closure["Id"].S(),slotTwo,"[5]"],useTemp:true);
            That(runTwo.Code==0&&Parse(runTwo.Out)["Value"].I()==9,"Actual independent module dispatch failed: "+runTwo.Out);
            var childCompiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(folder,"project.cproj"),workspace,childOwner,child,"portable"],useTemp:true);
            That(childCompiled.Code==0,"Inherited module Compile: "+childCompiled.Err+" "+childCompiled.Out);
            var childClosure=Parse(childCompiled.Out)["Closure"]!;
            That(childClosure["Slots"]!.AsArray().Count==3,"Inherited module closure omitted slots");
            var childRun=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,childClosure["Id"].S(),slot,"[{\"Count\":5}]"],useTemp:true);
            That(childRun.Code==0&&Parse(childRun.Out)["Value"].I()==17,"Inherited module did not use updated parent default");
            var oldAttachment=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(folder,"project.cproj"),workspace,captured,module,"portable"],useTemp:true);
            That(oldAttachment.Code!=0&&oldAttachment.Err.Contains("Effective module attachment required",StringComparison.Ordinal),"Reconnection did not explicitly retire old direct attachment");
            var combinedCompiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(folder,"project.cproj"),workspace,captured,combined,"portable"],useTemp:true);
            That(combinedCompiled.Code==0,"Included module Compile: "+combinedCompiled.Err+" "+combinedCompiled.Out);
            var combinedClosure=Parse(combinedCompiled.Out)["Closure"]!;
            That(combinedClosure["Slots"]!.AsArray().Count==4,"Included module closure omitted slots");
            var combinedRun=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,combinedClosure["Id"].S(),slot,"[{\"Count\":5}]"],useTemp:true);
            That(combinedRun.Code==0&&Parse(combinedRun.Out)["Value"].I()==15,"Reconnected owner override did not survive");
            var lastRun=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(folder,"project.cproj"),workspace,combinedClosure["Id"].S(),last,"[5]"],useTemp:true);
            That(lastRun.Code==0&&Parse(lastRun.Out)["Value"].I()==45,"Included owner new slot did not execute");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("standalone native Information creation/additive-before-use and active direct consumer evolution, distinct struct/reference CLR signatures, typed Module declaration, additive required slots, native inheritance, multiple includes, unused member removal/Undo, owner provider override, captured owner compatible reconnection and default selection, target-only draft conflict, restart and actual Build/Run/module dispatch");
    }
}
