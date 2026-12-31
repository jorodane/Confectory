using static Check;

sealed partial class Scenarios
{
    public async Task HomePackFirst()
    {
        // Static, already-approved managed scopes. No grant/import command.
        const string ns="Twin.Shared",schema=ns+"::Counterdata",one=ns+"::Counterone",two=ns+"::Countertwo",three=ns+"::Counterthree",form="object:new";
        string config=Path.Combine(tools.Root,"first-pack.json"),anchor=Id("Anchorone");
        string Root(string id)=>Path.Combine(tools.Root,"first-"+id);
        string Store(string id)=>Root(id)+"-store";
        var projects=new List<object>();
        foreach(var id in new[]{"origin","alpha","beta"})
        {
            var root=Root(id);var store=Store(id);await tools.Emit(root);
            foreach(var pack in new[]{"Twin.Shared","Twin.Idle"})
            {
                Directory.CreateDirectory(Path.Combine(root,pack));
                Append(root,"project.cproj",$"registry {pack} \"{pack}/pack.cpack\";"+(pack==ns?$" dependency {pack} version \"1\";":""));
                Write(root,pack+"/pack.cpack",$"pack {pack} version \"1\" {{ }}");
            }
            bool managed=id!="origin";
            var (approval,_)=managed?await tools.Inspect(root,store,["--integrated","--managed-packs="+ns,"--managed-authoring"]):await tools.Inspect(root,store);
            projects.Add(new{id,label="Twin",root,store,projectFile=Path.Combine(root,"project.cproj"),approval,managedPacks=managed?ns:null,managedAuthoring=managed});
        }
        File.WriteAllText(config,J(new{projects}));
        var sources=new[]{"origin","alpha","beta"}.ToDictionary(Root,id=>Snapshot(Root(id)));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string id,string code)=>Q("iframe[data-project="+id+"]")+".contentWindow.eval("+J(code)+")";
        string B(string code)=>In("beta",code);
        string E(string css)=>B(Q(css));
        string Item(string id,string name=ns)=>Q("[data-pack-project='"+id+"'][data-pack-name='"+name+"']");
        string field=Page.State(anchor,form),draft=Page.State(anchor,"Count"),storeB=Store("beta");
        string Part(string css)=>B(Page.Field(anchor,form)+".querySelector("+J(css)+")");
        async Task Login(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof $('home-connect')?.onclick==='function'");
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!$('catalog').hidden");await p.Click(Q("#home-packs-tab"));await p.Fill(Q("#home-pack-search"),ns);await p.Click(Q("#home-pack-submit"));
        }
        async Task Open(Page p,string id)
        {
            await p.Click(Q("[data-pack-connect="+id+"]"));await p.Wait("editors.get("+J(id)+")?.ready&&selected==="+J(id));
        }
        async Task Back(Page p,string id="beta")
        {
            await p.Click(Q("#home-pack-return"));await p.Wait(Item(id)+"!==null&&selected===null");
        }
        async Task Start(Page p)
        {
            await p.Click(Item("beta"));await p.Click(Q("#home-pack-first"));
            await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.pack.value==="+J(ns)+"&&"+field+".objectForm.pack.disabled&&"+field+".objectForm.mode.disabled&&"+field+".dirty"));
        }
        async Task OpenDeclaration(Page p,string id)
        {
            await p.Click(Item("beta"));await p.Wait("[...$('home-pack-declaration').options].some(x=>x.value==="+J(id)+")");
            await p.Fill(Q("#home-pack-declaration"),id);await p.Click(Q("#home-pack-edit"));
            await p.Wait("selected==='beta'&&"+B("activePanel==="+J(id)));
        }
        async Task PickSchema(Page p)
        {
            await p.Click(Item("beta"));
            await p.Fill(Q("#home-pack-declaration"),one);
            await Check(p,"$('home-pack-reuse').hidden","Object offered as a schema");
            await p.Fill(Q("#home-pack-declaration"),schema);await p.Click(Q("#home-pack-reuse"));
        }
        async Task Reuse(Page p)
        {
            await PickSchema(p);
            await p.Wait("selected==='beta'&&"+B(field+"?.objectForm.schemaName.readOnly&&"+field+".objectForm.mode.disabled&&"+field+".objectForm.definition?.id==="+J(schema)+"&&"+field+".objectForm.mode.value==='reuse'"));
        }
        async Task Draft(Page p,string count)
        {
            await p.Fill(Part("[data-part=schema-name]"),"Counterdata");
            await p.Fill(Part("[data-part=name]"),"Counterone");
            await p.Fill(Part("[data-field-name='0']"),"Count");
            await p.Fill(Part("[data-field-value='0']"),count);
        }
        async Task Check(Page p,string js,string message)=>That((await p.Eval(js))!.GetValue<bool>(),message);
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            await Open(p,"origin");await p.Fill(In("origin",Q("#catalog-search")),"Anchorone");
            await p.Click(In("origin",Q("[data-browse-id='"+anchor+"']")));await p.Fill(In("origin",draft+".input"),"81");
            await Back(p,"origin");await p.Click(Item("origin"));
            await Check(p,"!$('home-pack-first')&&!$('home-pack-edit')&&!$('home-pack-reuse')","External empty pack offered creation");
            await Open(p,"alpha");await Back(p,"alpha");await Open(p,"beta");await Back(p);
            await p.Fill(Q("#home-pack-search"),"Twin.Idle");await p.Click(Q("#home-pack-submit"));await p.Click(Item("beta","Twin.Idle"));
            await Check(p,"!$('home-pack-first')&&!$('home-pack-edit')&&!$('home-pack-reuse')","Registered-only empty pack offered creation");
            await p.Click(Q("#home-pack-mine"));await p.Fill(Q("#home-pack-search"),ns);await p.Click(Q("#home-pack-submit"));
            await Check(p,"$('home-pack-list').children.length===2&&"+Item("alpha")+".textContent!=="+Item("beta")+".textContent","Identical pack names ambiguous");
            await Start(p);await Draft(p,"4");await p.Click(B(field+".reset"));
            await p.Wait(B("!"+field+".dirty&&!"+field+".objectForm.pack.disabled&&"+field+".objectForm.pack.value===''"));
            That(Frames(storeB).Count==0,"Cancel created a declaration");
            // Existing Finder draft must survive attempted redirection to a different owner.
            await p.Fill(Part("[data-part=name]"),"Localdraft");await Back(p);
            await p.Click(Q("#home-pack-first"));await p.Wait("$('home-pack-status').textContent.includes('다른 생성 초안')");
            await p.Click(Q("[data-editor=beta]"));await Check(p,B(field+".objectForm.name.value==='Localdraft'&&!"+field+".objectForm.pack.value"),"Overwrote Finder draft");
            await p.Click(B(field+".reset"));await p.Click(Q("#home-button"));await p.Click(Q("#home-packs-tab"));
            await Start(p);await Draft(p,"bad");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('초기 값')"));
            await Check(p,B("!catalogEntries.has("+J(one)+")&&!catalogEntries.has("+J(schema)+")"),"Partial creation");
            That(Frames(storeB).Count==0,"Invalid input wrote a partial group");
            await p.Fill(Part("[data-field-value='0']"),"7");await Back(p);await Start(p);
            await Check(p,Part("[data-field-value='0']")+".value==='7'","Pair draft changed on resume");
            await p.Click(B(field+".save"));
            await p.Wait(B("!"+field+".dirty&&catalogEntries.get("+J(one)+")?.ownership==='managed-pack'&&catalogEntries.get("+J(schema)+")?.ownership==='managed-pack'"));
            var frames=Frames(storeB);
            var changes=frames.Single().Commit["Changes"]!.AsArray();
            string[] addresses=changes.Select(x=>x!["Target"]!["ObjectId"].S()+"|"+x["Target"]!["FieldId"].S()).ToArray();
            That(addresses.Length==4&&addresses.ToHashSet().SetEquals([anchor+"|pair:create:"+ns+"/Counterdata:"+ns+"/Counterone",schema+"|$declaration",one+"|$declaration",one+"|Count"]),"Expected one exact four-target pair");
            // A claim with no prior declaration has no table inverse.
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=1');return false}catch(e){return e.message.includes('undo_stale')}})()"),"Unexpected declaration inverse");
            await Back(p);await Check(p,"!$('home-pack-first')&&$('home-pack-search').value==="+J(ns),"Populated pack still empty");
            await OpenDeclaration(p,schema);await p.Wait(B("windows.get(activePanel).fields.has('$definition')"));
            await Back(p);await OpenDeclaration(p,one);await p.Wait(B(Page.State(one,"Count")+".saved.value===7"));
            await Check(p,B("windows.get(activePanel).schema==="+J(schema)+"||catalogEntries.get(activePanel).schema==="+J(schema)),"Wrong schema link");
            await p.Click(E("#finder-create"));await p.Click(E("[data-create-field='object:new']"));
            await p.Fill(Part("[data-part=mode]"),"reuse");
            await p.Fill(Part("[data-part=schema-name]"),ns+"/Counterdata");await p.Fill(Part("[data-part=name]"),"Countertwo");
            await p.Fill(Part("[data-initial-field=Count]"),"12");await p.Click(B(field+".save"));
            await p.Wait(B("catalogEntries.has("+J(two)+")&&!"+field+".pending"));
            await p.Fill(E("#catalog-search"),"Counter");
            foreach(string id in new[]{one,two})await p.Click(E("[data-select-id='"+id+"']"));
            await p.Click(E("#table-open"));await p.Wait(B("tableState.open&&!tableState.loading&&tableState.ids.length===2"));
            var key=(await p.Eval(B("tableOptions().find(c=>c.name==='Count').key"))).S();
            await p.Fill(E("#table-column"),key);await p.Click(E("#table-add-column"));
            foreach(string id in new[]{one,two})
            {
                var row="#table-body [data-table-row='"+id+"'] ";
                await p.Click(E(row+"th input"));await p.Fill(E(row+"[data-table-field=Count] input"),"30");
            }
            await p.Fill(E("#table-fill-column"),key);await p.Click(E("#table-save-selected"));
            await p.Wait(B("tableGroup===null&&tableState.lastGroupRevision===3"));
            await p.Click(E("#table-undo-group"));await p.Wait(B("!tableState.undoLoading&&tableGroup===null&&tableState.lastGroupRevision===4"));
            That(Frames(storeB).Count==4&&Frames(storeB).Skip(2).All(f=>f.Commit["Changes"]!.AsArray().Count==2),"Value group or inverse split");
            await p.Click(E("#table-close"));await Back(p);
            await p.Click(Item("alpha"));await Check(p,"!!$('home-pack-first')&&!$('home-pack-edit')&&!$('home-pack-reuse')","Other same-name pack changed");
            await p.Click(Q("[data-editor=origin]"));await p.Wait(In("origin","activePanel==="+J(anchor)+"&&"+draft+".dirty&&"+draft+".input.value==='81'"));
            That(Frames(Store("alpha")).Count==0&&Frames(Store("origin")).Count==0&&host.Results==0,"Wrote to sibling or triggered Run");

            // Two open projects share qualified IDs. Beta also has a root schema
            // with the same short name but different fields.
            await p.Click(Q("#home-button"));await p.Click(Q("#home-packs-tab"));await p.Click(Item("alpha"));
            await p.Click(Q("#home-pack-first"));await p.Wait("selected==='alpha'");
            string A(string css)=>In("alpha",Page.Field(anchor,form)+".querySelector("+J(css)+")");
            await p.Fill(A("[data-part=schema-name]"),"Counterdata");await p.Fill(A("[data-part=name]"),"Counterone");
            await p.Fill(A("[data-field-name='0']"),"Alphaonly");await p.Click(In("alpha",field+".save"));
            await p.Wait(In("alpha","catalogEntries.has("+J(schema)+")&&!"+field+".dirty"));
            await Back(p,"alpha");await OpenDeclaration(p,one);
            await p.Click(E("#finder-create"));await p.Click(E("[data-create-field='object:new']"));
            await Draft(p,"61");await p.Fill(Part("[data-field-name='0']"),"Rootonly");
            await Back(p);await PickSchema(p);await p.Wait("$('home-pack-status').textContent.includes('다른 생성 초안')");
            await p.Click(Q("[data-editor=beta]"));
            await Check(p,Part("[data-field-name='0']")+".value==='Rootonly'&&"+Part("[data-field-value='0']")+".value==='61'","Same-name root draft replaced");
            await p.Click(B(field+".save"));await p.Wait(B("catalogEntries.has("+J(Id("Counterdata"))+")&&!"+field+".dirty"));
            await p.Click(Q("#home-button"));await p.Click(Q("#home-packs-tab"));
            await Reuse(p);await Check(p,B(field+".objectForm.values.size===1&&"+field+".objectForm.values.has('Count')"),"Wrong same-name schema");
            await p.Fill(Part("[data-part=name]"),"Counterthree");await p.Click(B(field+".reset"));
            await Check(p,B("!"+field+".dirty&&!"+field+".objectForm.schemaName.readOnly&&!"+field+".objectForm.mode.disabled&&!"+field+".objectForm.pack.value"),"Reuse cancellation left locked form");
            That(Frames(storeB).Count==5,"Cancel wrote object");
            await Back(p);await Reuse(p);
            await p.Fill(Part("[data-part=name]"),"lowercase");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('객체 이름')"));
            await p.Fill(Part("[data-part=name]"),"Counterone");
            await p.Fill(Part("[data-initial-field=Count]"),"91");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('stale_revision')&&!"+field+".pending"));
            await Check(p,Part("[data-initial-field=Count]")+".value==='91'&&"+B(field+".dirty"),"Duplicate refusal lost draft");
            await p.Fill(Part("[data-part=name]"),"Counterthree");
            await p.Fill(Part("[data-initial-field=Count]"),"2147483648");await p.Click(B(field+".save"));
            await p.Wait(B(field+".state.textContent.includes('초기 값')"));
            That(Frames(storeB).Count==5,"Invalid reuse wrote object");
            await p.Fill(Part("[data-initial-field=Count]"),"23");
            await Back(p);await p.Click(Item("alpha"));await p.Fill(Q("#home-pack-declaration"),schema);
            await p.Click(Q("#home-pack-reuse"));await p.Wait("selected==='alpha'&&"+In("alpha",field+".objectForm.values.has('Alphaonly')"));
            await p.Click(In("alpha",field+".reset"));await Back(p,"alpha");await Reuse(p);
            await Check(p,Part("[data-initial-field=Count]")+".value==='23'&&"+Part("[data-part=name]")+".value==='Counterthree'","Reuse resume reset draft");
            await p.Click(B(field+".save"));await p.Wait(B("catalogEntries.has("+J(three)+")&&!"+field+".dirty"));
            var saved=Frames(storeB);var targets=saved.Last().Commit["Changes"]!.AsArray().Select(x=>x!["Target"]!["ObjectId"].S()+"|"+x["Target"]!["FieldId"].S()).ToHashSet();
            That(saved.Count==6&&targets.Contains(anchor+"|reuse:create:"+ns+"/Counterdata:"+ns+"/Counterthree")&&targets.Contains(three+"|$declaration")&&targets.Contains(three+"|Count")&&targets.All(k=>k.StartsWith(three+"|")||k.StartsWith(schema+"|")||k.StartsWith(anchor+"|")),"Wrong reuse targets");
            await Check(p,B("(async()=>{try{await call('/api/table-undo?revision=6');return false}catch(e){return e.message.includes('undo_stale')}})()"),"Unexpected reuse inverse");
            await Back(p);await OpenDeclaration(p,three);await p.Wait(B(Page.State(three,"Count")+".saved.value===23"));
            await Back(p);await PickSchema(p);
            await p.Wait(B(field+"?.objectForm.mode.value==='reuse'"));
            await p.Fill(Part("[data-part=name]"),"Pending");await Back(p);
            await p.Click(Q("#home-pack-field"));await p.Wait("$('home-pack-status').textContent.includes('다른 생성 초안')");
            await p.Click(Q("#home-pack-reuse"));await p.Wait("selected==='beta'&&"+Part("[data-part=name]")+".value==='Pending'");
            await p.Click(B(field+".reset"));await Back(p);await p.Click(Q("#home-pack-field"));
            await p.Wait("selected==='beta'&&"+B("document.querySelectorAll('[data-field-scope] [data-consumer]').length===3"));
            await Check(p,B("![...document.querySelectorAll('[data-field-scope] [data-consumer]')].some(el=>!el.dataset.consumer.startsWith('Twin.Shared::'))"),"Field scope included root homonym");
            await p.Click(B(field+".reset"));
            await p.Click(Q("[data-editor=origin]"));await p.Wait(In("origin",draft+".dirty&&"+draft+".input.value==='81'"));
            await p.Click(In("origin",draft+".reset"));
            That(Frames(Store("alpha")).Count==1&&Frames(Store("origin")).Count==0&&host.Results==0,"Reuse leaked to another project");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            await Open(p,"beta");await Back(p);
            await Check(p,"!$('home-pack-first')","Reopened pack was treated as empty");
            await OpenDeclaration(p,schema);await Back(p);await OpenDeclaration(p,one);
            await p.Wait(B(Page.State(one,"Count")+".saved.value===7"));
            await Back(p);await OpenDeclaration(p,two);await p.Wait(B(Page.State(two,"Count")+".saved.value===12"));
            await Back(p);await OpenDeclaration(p,three);
            await p.Wait(B(Page.State(three,"Count")+".saved.value===23&&catalogEntries.get(activePanel).schema==="+J(schema)));
            await Back(p);await Reuse(p);await p.Click(B(field+".reset"));
            That(Frames(storeB).Count==6,"Reopen changed confirmed journal");
        }
        foreach(var pair in sources)Same(pair.Key,pair.Value);
        pass("Home approved empty managed pack, twin owner isolation, external and registry refusal, cancel, conflicting draft, invalid input, r1 exact atomic pair, managed schema/object reopen, absent creation inverse, r2 schema reuse, r3 values and r4 grouped Undo, r5 root homonym, Home reuse cancel, duplicate refusal, validation, draft isolation, r6 qualified object, absent reuse inverse, field scope vs pending reuse, restart");
    }
}
