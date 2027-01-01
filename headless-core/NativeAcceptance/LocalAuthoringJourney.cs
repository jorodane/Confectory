using static Check;

sealed partial class Scenarios
{
    // One actual blank project, one Home session, one semantic history.
    // Distinguish native source package from separately compiled runtime.
    public async Task LocalAuthoringJourney()
    {
        string workspace=Path.Combine(tools.Root,"authoring journey 한글");
        var prepared=await tools.Probe("--prepare-local-editor-new",workspace,"Journey");
        string source=Path.GetDirectoryName(prepared["project"].S())!,store=prepared["store"].S(),approval=prepared["approval"].S();
        var original=Snapshot(source);
        const string ns="Project.Journey::",main=ns+"MainBody",obj=ns+"Counter",schema=ns+"Counterdata",concept=ns+"Device",category=ns+"Devices",
            native=ns+"Twice_Body",blueprint=ns+"Adjust_Body",view=ns+"Dashboard";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string slot,string expression)=>"document.querySelector("+J("iframe[data-project='"+slot+"']")+").contentWindow.eval("+J(expression)+")";
        string Model(string slot)=>"editors.get("+J(slot)+")";
        async Task<Page> Open(HomeHost host,string slot)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector("+J("#project-list [data-open-project='"+slot+"']")+")");await p.Wait(Model(slot)+"?.ready===true");
            return p;
        }
        async Task OpenDoc(Page p,string slot,string id)
        {
            await p.Wait(Inside(slot,"catalogEntries.has("+J(id)+")"));
            await p.Eval(Inside(slot,Page.OpenAction(id)));await p.Wait(Inside(slot,"windows.has("+J(id)+")"));
        }
        async Task<string> CreateForm(Page p,string field)
        {
            await p.Click(Inside("project",E("finder-create")));
            await p.Click(Inside("project","document.querySelector("+J("[data-create-field='"+field+"']")+")"));
            await p.Wait(Inside("project","activePanel!==null&&documents.get(activePanel)?.fields.has("+J(field)+")"));
            return (await p.Eval(Inside("project","activePanel"))).S();
        }
        async Task FillForm(Page p,string anchor,string field,string selector,string text)
            =>await p.Fill(Inside("project",Page.Field(anchor,field)+".querySelector("+J(selector)+")"),text);
        async Task SaveForm(Page p,string anchor,string field,string newId)
        {
            await p.Click(Inside("project",Page.State(anchor,field)+".save"));
            await p.Wait(Inside("project","catalogEntries.has("+J(newId)+")&&!"+Page.State(anchor,field)+".pending"));
        }
        async Task Save(Page p,string slot,string id,string field,string input,object? expected)
        {
            string s=Page.State(id,field);
            await p.Fill(Inside(slot,s+".input"),input);await p.Click(Inside(slot,s+".save"));
            await p.Wait(Inside(slot,s+"?.saved&&JSON.stringify("+s+".saved.value)===JSON.stringify("+J(expected)+")&&!"+s+".pending"));
        }
        async Task CheckField(Page p,string slot,string id,string field,object? expected)
        {
            await OpenDoc(p,slot,id);
            await p.Wait(Inside(slot,"JSON.stringify("+Page.State(id,field)+"?.saved.value)===JSON.stringify("+J(expected)+")"));
        }
        async Task<string> Job(HomeHost host,Page p,string slot,string button,string output)
        {
            var before=host.Results;
            await p.Click(E(button));
            await p.Wait(Model(slot)+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(Model(slot)+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(host.Results==before,"Build/Run executed without explicit exact approval");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(Model(slot)+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            if(output.Length!=0)await p.Wait("jobLogs.get("+J(job)+")?.includes("+J(output)+")");
            return job;
        }
        async Task<string[]> GameCode(HomeHost host,Page page)
        {
            var path=await host.Artifact(await Job(host,page,"project","build",""));
            var dir=Path.GetDirectoryName(Directory.GetFiles(path,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
            return Directory.GetFiles(dir,"*.dll").Select(f=>Path.GetFileName(f)+"="+
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).Order(StringComparer.Ordinal).ToArray();
        }
        string assetPath=Path.Combine(tools.Root,"journey note.txt");const string assetText="Confirmed local asset 한글";
        HostTools.WriteFixtureText(assetPath,assetText);
        string asset="",mainBody="";int revision=0;int resourceRevision=1;
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Open(host,"project");
            That((await p.Eval(E("helper-toggle")+".hidden&&homeCatalog.agentConnectionsAvailable===false"))!.GetValue<bool>(),"Blank project unexpectedly requires AI");
            long ordinaryOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            string anchor=await CreateForm(p,"semantic:new");
            async Task CreateDeclaration(string kind,string name,string id)
            {
                await FillForm(p,anchor,"semantic:new","[data-part='semantic-kind']",kind);
                await FillForm(p,anchor,"semantic:new","[data-part='semantic-name']",name);
                await FillForm(p,anchor,"semantic:new","[data-part='semantic-description']",name+" description");
                if(kind=="category")await FillForm(p,anchor,"semantic:new","[data-part='semantic-group']","concept");
                await SaveForm(p,anchor,"semantic:new",id);
            }
            await CreateDeclaration("category","Devices",category);await CreateDeclaration("concept","Device",concept);
            await OpenDoc(p,"project",category);
            string rel="document.querySelector("+J(".window[data-id='"+category+"'] .relation-picker")+")";
            await p.Fill(Inside("project",rel+".querySelector('[data-part=relation-kind]')"),"contain");
            await p.Fill(Inside("project",rel+".querySelector('[data-part=relation-target]')"),concept);
            await p.Click(Inside("project",rel+".querySelector('button')"));
            await Save(p,"project",category,Relation("contain",concept),"true",true);

            // Define a game state by name. Object defaults and live edits
            // select the confirmed identity, even after a rename and reorder.
            const string mood=ns+"Mood",avatar=ns+"Avatar";
            const string createKind="kind:new",members="$kind-members";
            string InProject(string expr)=>Inside("project",expr);
            await p.Click(InProject("document.querySelector('#finder-areas [data-area=info]')"));
            anchor=await CreateForm(p,createKind);
            string KindPart(string id,string key,string selector)=>InProject(Page.Field(id,key)+".querySelector("+J(selector)+")");
            await FillForm(p,anchor,createKind,"[data-part=kind-name]","Mood");
            foreach(string name in new[]{"Idle","Moving","Discard"}){
                await p.Click(KindPart(anchor,createKind,"[data-enum-add]"));
                await FillForm(p,anchor,createKind,".kind-row:last-child input",name);
            }
            await p.Click(KindPart(anchor,createKind,".kind-row:last-child [data-enum-remove]"));
            await SaveForm(p,anchor,createKind,mood);
            await OpenDoc(p,"project",mood);
            string declaration=Page.State(mood,members);
            await p.Wait(InProject(declaration+".saved.value&&"+declaration+".input.hidden"));
            var options=Parse((await p.Eval(InProject(declaration+".saved.value"))).S());
            string idle=options[0]!["id"].S(),moving=options[1]!["id"].S();
            That(idle!=moving&&options.AsArray().Count==2,"Member identity mismatch");
            await FillForm(p,mood,members,".kind-row:first-child input","Moving");
            await p.Wait(InProject(declaration+".save.disabled"));
            await FillForm(p,mood,members,".kind-row:first-child input","Resting");
            await p.Eval(KindPart(mood,members,".kind-row")+".focus()");
            await p.KeyPress("ArrowDown","ArrowDown",40);
            await p.Wait(InProject("JSON.parse("+declaration+".input.value)[1].id==="+J(idle)));
            await p.Click(InProject(declaration+".save"));
            await p.Wait(InProject("!"+declaration+".dirty&&enumOptions("+J(mood)+")?.[1]?.name==='Resting'"));
            await p.Click(KindPart(mood,members,"[data-enum-add]"));
            await FillForm(p,mood,members,".kind-row:last-child input","Unused");
            await p.Click(KindPart(mood,members,".kind-row:last-child [data-enum-icon]"));
            await p.Click(KindPart(mood,members,".kind-icon [data-icon-glyph='★']"));
            await p.Click(InProject(declaration+".save"));
            await p.Wait(InProject("!"+declaration+".dirty&&enumOptions("+J(mood)+")?.[2]?.icon==='★'"));
            string withIcon=(await p.Eval(InProject(declaration+".saved.value"))).S();
            async Task RemoveUnused()
            {
                await p.Click(KindPart(mood,members,".kind-row:last-child [data-enum-remove]"));
                await p.Click(InProject(declaration+".save"));
                await p.Wait(InProject("!"+declaration+".dirty&&enumOptions("+J(mood)+")?.length===2"));
            }
            await RemoveUnused();
            await p.Click(InProject(declaration+".dataUndo"));
            await p.Wait(InProject("!"+declaration+".dirty&&"+declaration+".saved.value==="+J(withIcon)));
            await RemoveUnused();
            Console.WriteLine("KIND icon, confirmed retirement and inverse restore preserve the original IDs and order");
            await p.Click(InProject("document.querySelector(\"#finder-areas [data-area='']\")"));
            anchor=await CreateForm(p,"object:new");
            await FillForm(p,anchor,"object:new","[data-part=schema-name]","Actordata");
            await FillForm(p,anchor,"object:new","[data-part=name]","Avatar");
            for(int i=0;i<2;i++){
                await FillForm(p,anchor,"object:new",$"[data-field-name='{i}']",i==0?"Current":"History");
                await FillForm(p,anchor,"object:new",$"[data-field-type='{i}']","native:"+(i==0?"single":"multiple")+":enum:"+mood);
                string picker=$"[data-field-value='{i}'] + div [data-enum-choice]";
                await FillForm(p,anchor,"object:new",picker,idle);
                if(i==1)await FillForm(p,anchor,"object:new",picker+"[aria-label='항목 추가']",moving);
            }
            await SaveForm(p,anchor,"object:new",avatar);
            await CheckField(p,"project",avatar,"Current",J(idle));
            await CheckField(p,"project",avatar,"History",J(new[]{idle,moving}));
            await FillForm(p,avatar,"Current","[data-enum-choice]",moving);
            await p.Click(InProject(Page.State(avatar,"Current")+".save"));
            await CheckField(p,"project",avatar,"Current",J(moving));
            Console.WriteLine("KIND named creation, draft deletion, duplicate blocked, reorder and rename, scalar and list selections, confirmed selection change");

            // Build a compound with a reference through the same object form.
            // Select by declaration, then use the nested controls again on the saved object.
            const string roster=ns+"Roster",scene=ns+"Scene";
            async Task StartObject(string schema,string name)
            {
                anchor=await CreateForm(p,"object:new");
                await FillForm(p,anchor,"object:new","[data-part=schema-name]",schema);
                await FillForm(p,anchor,"object:new","[data-part=name]",name);
            }
            async Task SetType(int index,string name,string type)
            {
                await FillForm(p,anchor,"object:new",$"[data-field-name='{index}']",name);
                await FillForm(p,anchor,"object:new",$"[data-field-type='{index}']","native:single:"+type);
            }
            async Task SelectAvatar(string selector)
            {
                await p.Click(KindPart(anchor,"object:new",selector));
                string pick="document.querySelector('[data-member-picker]')";
                var search=InProject(pick+".querySelector('input')");
                var list=InProject(pick+".querySelector('select[size]')");
                await p.Fill(search,"Avatar");
                await p.Wait(list+"?.options.length===1&&"+list+".options[0].value==="+J(avatar));
                await p.Fill(list,avatar);
                await p.Click(InProject(pick+".querySelector('[data-member-connect]')"));
                await p.Wait(InProject("!"+pick));
            }
            await StartObject("Rosterdata","Roster");
            await SetType(0,"Actor","reference:"+ns+"Actordata");
            await SelectAvatar("[data-field-value='0'] + div [data-object-reference]");
            await SetType(1,"State","enum:"+mood);
            await FillForm(p,anchor,"object:new","[data-field-value='1'] + div [data-enum-choice]",moving);
            await SaveForm(p,anchor,"object:new",roster);
            await p.Wait(InProject("nominalAuthoringChoices.some(x=>x.contract?.type==="+J(ns+"Rosterdata")+")"));
            await StartObject("Scenedata","Scene");
            await SetType(0,"Cast","compound:"+ns+"Rosterdata");
            const string pickerRoot="[data-field-value='0'] + div ";
            await p.Click(KindPart(anchor,"object:new",pickerRoot+"button"));
            await p.Click(KindPart(anchor,"object:new",pickerRoot+"[data-typed-add*=Actor]"));
            await SelectAvatar(pickerRoot+"[data-object-reference]");
            await p.Click(KindPart(anchor,"object:new",pickerRoot+"[data-typed-add*=State]"));
            await FillForm(p,anchor,"object:new",pickerRoot+"[data-enum-choice]",moving);
            await SaveForm(p,anchor,"object:new",scene);
            await OpenDoc(p,"project",scene);
            string cast=Page.State(scene,"Cast");
            await p.Wait(InProject( Page.Field(scene,"Cast")+".querySelector('[data-object-reference]')?.value==="+J(avatar)));
            await FillForm(p,scene,"Cast","[data-enum-choice]",idle);
            await p.Click(InProject(cast+".save"));
            await p.Wait(InProject("!"+cast+".dirty&&JSON.parse("+cast+".saved.value).State==="+J(idle)));
            await p.Click(InProject(cast+".dataUndo"));
            await p.Wait(InProject("!"+cast+".dirty&&JSON.parse("+cast+".saved.value).State==="+J(moving)+"&&JSON.parse("+cast+".saved.value).Actor.$ref==="+J(avatar)));
            Console.WriteLine("KIND nested object reference and enum, visual initial values and ordinary group Undo");
            // The native asset copy is explicit and produces a stable ID, not
            // a browser-supplied or original absolute path.
            await p.Click(E("resource-toggle"));await p.Wait(Model("project")+".resources?.revision===0");
            await p.ChooseFile("#resource-file",assetPath);await p.Wait(Model("project")+".resourceDraft!=null");
            await p.Click(E("resource-import"));await p.Wait(Model("project")+".resources.revision===1&&"+Model("project")+".resourceDraft===null");
            asset=(await p.Eval(Model("project")+".resources.items[0].id")).S();
            await p.Click(E("resource-close"));
            anchor=await CreateForm(p,"object:new");
            foreach(var (selector,value) in new[]{("[data-part='schema-name']","Counterdata"),("[data-part='name']","Counter"),
                ("[data-field-name='0']","Count"),("[data-field-value='0']","3"),("[data-field-name='1']","Asset"),
                ("[data-field-type='1']","string"),("[data-field-value='1']",asset)})
                await FillForm(p,anchor,"object:new",selector,value);
            await SaveForm(p,anchor,"object:new",obj);
            await CheckField(p,"project",obj,"Asset",asset);
            await Save(p,"project",obj,"Count","9",9);
            await p.Wait(Inside("project","catalogEntries.has("+J(schema)+")"));

            await p.Click(Inside("project","document.querySelector('#finder-areas [data-area=feature]')"));
            anchor=await CreateForm(p,"function:new");
            await p.Wait(Inside("project",Page.State(anchor,"function:new")+".functionForm.mode.value==='unbound'"));
            await p.Click(Inside("project","document.querySelector(\"#finder-areas [data-area='']\")"));
            async Task CreateFunction(string name,string id,bool graph,string body)
            {
                await FillForm(p,anchor,"function:new","[data-part='function-kind']",graph?"blueprint":"csharp");
                await FillForm(p,anchor,"function:new","[data-part='function-name']",name);
                await FillForm(p,anchor,"function:new","[data-parameter-name='0']","n");
                await FillForm(p,anchor,"function:new","[data-part='function-source']",body);
                await SaveForm(p,anchor,"function:new",id);
            }
            await CreateFunction("Twice",native,false,"return n * 2;");
            await CreateFunction("Adjust",blueprint,true,"return n + 1;");
            await OpenDoc(p,"project",native);await Save(p,"project",native,"body:common","return n * 3;","return n * 3;");
            await OpenDoc(p,"project",blueprint);await Save(p,"project",blueprint,"node:result","return n + 2;","return n + 2;");

            // No dependency or managed pack was created. The ProjectPack
            // owns the requirement, its common implementation and the receiver.
            const string slot=ns+"Reward",rules=ns+"Rules",bound=ns+"Resolve",attach="$module-attachment";
            await p.Viewport(1680,1020);
            anchor=await CreateForm(p,"function:new");
            await p.Wait(InProject(Page.State(anchor,"function:new")+".functionForm.mode.querySelector('option[value=module-provider]:enabled')"));
            await FillForm(p,anchor,"function:new","[data-part=function-kind]","module-provider");
            await FillForm(p,anchor,"function:new","[data-part=function-name]","Reward");
            await FillForm(p,anchor,"function:new","[data-parameter-name='0']","points");
            await FillForm(p,anchor,"function:new","[data-part=function-source]","return points + 7;");
            await SaveForm(p,anchor,"function:new",slot);
            await p.Wait(InProject("moduleChoices.some(c=>c.function==="+J(slot)+")"));
            await p.Click(InProject("document.querySelector('#finder-areas [data-area=module]')"));
            await p.Click(InProject(E("finder-create")));
            await p.Click(InProject("document.querySelector('[data-declaration-kind=module]')"));
            await p.Wait(InProject("documents.get(activePanel)?.fields.get('contract:new')?.contractForm.kind.value==='module'"));
            anchor=(await p.Eval(InProject("activePanel"))).S();
            await FillForm(p,anchor,"contract:new","[data-part=contract-name]","Rules");
            await FillForm(p,anchor,"contract:new","[data-add-requirement]",slot);
            await FillForm(p,anchor,"contract:new","[data-requirement]",slot+"_Body");
            await p.Eval(InProject(Page.State(anchor,"contract:new")+".contractRows.scrollIntoView({block:'center'})"));
            await p.Capture(Path.Combine(tools.Evidence,"function-rules.png"));
            await SaveForm(p,anchor,"contract:new",rules);
            await p.Click(InProject("document.querySelector(\"#finder-areas [data-area='']\")"));
            await OpenDoc(p,"project",obj);
            string attachment=Page.State(obj,attach);
            await FlowPointer(p,InProject(attachment+".methodButton"),"object module");
            await p.Fill(InProject("document.querySelector('dialog[data-method-picker][open] input')"),"Rules");
            string choice=InProject("document.querySelector("+J("[data-method-choice='"+rules+"']")+")");
            await p.Wait(choice);
            await p.Capture(Path.Combine(tools.Evidence,"function-attach.png"));
            await FlowPointer(p,choice,"select Rules");
            await p.Wait(InProject(attachment+".dirty&&!"+attachment+".save.disabled"));
            await FlowPointer(p,InProject(attachment+".save"),"attach module");
            await p.Wait(InProject(attachment+".saved.value==="+J(rules)+"&&!"+attachment+".pending"));
            string scope="document.querySelector("+J("[data-method-scope='"+obj+"']")+")";
            await FlowPointer(p,InProject(scope+".querySelector('summary')"),"receiver methods");
            string bind=scope+".querySelector('[data-method-bind]')";
            await p.Wait(InProject(bind+"?.dataset.methodBind==="+J(slot)));
            await FlowPointer(p,InProject(scope+".querySelector('input')"),"receiver call name");
            await p.CommitText("Resolve");
            await p.Wait(InProject(scope+".querySelector('input').value==='Resolve'"));
            await FlowPointer(p,InProject(bind),"save receiver call");
            try{await p.Wait(InProject("catalogEntries.has("+J(bound)+")"),10);}
            catch(TimeoutException){
                Console.WriteLine("PROJECT receiver status "+await p.Eval(InProject(scope+"?.innerText")));
                Console.WriteLine("PROJECT requests "+await p.Eval(InProject("performance.getEntriesByType('resource').filter(e=>/api\\/(propose|submit)$/.test(e.name)).slice(-3).map(e=>[e.name.split('/').pop(),e.responseStatus])")));
                await p.Capture(Path.Combine(tools.Evidence,"function-timeout.png"));throw;
            }
            await p.Capture(Path.Combine(tools.Evidence,"function-bound.png"));
            Console.WriteLine("PROJECT local requirement and implementation, Rules on Counter, Resolve bound with no managed pack");

            await OpenDoc(p,"project",concept);
            var chooser="document.querySelector("+J(".window[data-id='"+concept+"'] .relation-picker")+")";
            string target=chooser+".querySelector('[data-part=relation-target]')";
            await p.Fill(InProject(chooser+".querySelector('[data-part=relation-kind]')"),"contain");
            await p.Wait(InProject("![..."+target+".options].some(o=>o.value==="+J(obj)+")"));
            await p.Fill(InProject(chooser+".querySelector('[data-part=relation-kind]')"),"use");
            await p.Fill(InProject(target),obj);
            await p.Wait(InProject(target+".selectedOptions[0]?.textContent.includes('Counter')"));
            await p.Click(InProject(chooser+".querySelector('button')"));
            await Save(p,"project",concept,Relation("use",obj),"true",true);
            await p.Capture(Path.Combine(tools.Evidence,"function-concept.png"));
            Console.WriteLine("PROJECT Device uses Counter, no implicit containment");
            // The clean-project path must also offer a native View creation
            // route, even though no object existed at baseline admission.
            That((await p.Eval(Inside("project","[...catalogEntries.values()].some(e=>e.operations.includes('create-view'))")))!.GetValue<bool>(),"Blank project cannot create a View after its first confirmed object");
            anchor=await CreateForm(p,"view:new");
            await FillForm(p,anchor,"view:new","[data-part='view-id']","Dashboard");
            await FillForm(p,anchor,"view:new","[data-part='view-name']","Counter dashboard");
            await FillForm(p,anchor,"view:new","[data-part='view-target']",obj);
            await FillForm(p,anchor,"view:new","[data-part='view-menu']","element-view-card");
            await SaveForm(p,anchor,"view:new",view);
            await OpenDoc(p,"project",view);
            await FillForm(p,view,"$view-settings","[data-part='view-name']","Counter dashboard 한글");
            await p.Click(Inside("project",Page.State(view,"$view-settings")+".save"));
            await p.Wait(Inside("project","availableProjectViews().some(v=>v.id==="+J(view)+"&&v.title==='Counter dashboard 한글')"));
            await BrowseView(p,view,inside:x=>Inside("project",x));
            await p.Wait(Inside("project","viewInstances.size===1"));
            string mirror="[...viewInstances.values()][0].mirrors.get('Count')";
            await p.Fill(Inside("project",mirror+".input"),"10");
            await p.Click(Inside("project",mirror+".actions.get('save')"));
            await CheckField(p,"project",obj,"Count",10);

            // Reuse a named value through a normal project View. A rename
            // updates the caption, without committing the pending selection.
            const string actorView=ns+"Actorview";
            anchor=await CreateForm(p,"view:new");
            await FillForm(p,anchor,"view:new","[data-part=view-id]","Actorview");
            await FillForm(p,anchor,"view:new","[data-part=view-name]","Actor");
            await FillForm(p,anchor,"view:new","[data-part=view-target]",avatar);
            await FillForm(p,anchor,"view:new","[data-part=view-menu]","element-view-card");
            await SaveForm(p,anchor,"view:new",actorView);
            await BrowseView(p,actorView,inside:InProject);
            string current=Page.State(avatar,"Current");
            string actor="[...viewInstances.values()].find(v=>v.instanceView==="+J(actorView)+")?.mirrors.get('Current')";
            string pick=actor+"?.section.querySelector('[data-enum-choice]')";
            await p.Wait(InProject(pick+"?.selectedOptions[0]?.textContent==='Moving'"));
            await p.Fill(InProject(pick),idle);
            await p.Wait(InProject(current+".dirty&&"+current+".input.value==="+J(J(idle))));
            await FillForm(p,mood,members,".kind-row:last-child input","Waiting");
            await p.Click(InProject(declaration+".save"));
            await p.Wait(InProject(pick+"?.selectedOptions[0]?.textContent==='Waiting'&&"+current+".dirty&&"+current+".saved.value==="+J(J(moving))));
            await p.Click(InProject(actor+".actions.get('reset')"));
            await p.Wait(InProject(pick+"?.value==="+J(moving)+"&&!"+current+".dirty"));
            Console.WriteLine("KIND View follows renamed member, same private draft and rollback, no change to the confirmed value");

            // Native app consumes the confirmed data and two independently
            // authored functions. Asset bytes appear only in explicit
            // runtime export; the exact selected stable ID is data.
            mainBody=TextareaValue($$"""
                using var catalog = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
                foreach(var element in catalog.RootElement.GetProperty("elements").EnumerateArray()){
                    if(element.GetProperty("id").GetString()!="{{obj}}")continue;
                    var data=element.GetProperty("typedData");
                    int n=data.GetProperty("Count").GetProperty("scalar").GetInt32();
                    string id=data.GetProperty("Asset").GetProperty("scalar").GetString()!;
                    Console.WriteLine("journey="+calls.Resolve.Invoke(calls.Adjust.Invoke(calls.Twice.Invoke(n))));
                    Console.WriteLine("asset-id="+id);
                    if(Guid.TryParseExact(id,"N",out _)){
                        string path=System.IO.Path.Combine(AppContext.BaseDirectory,"assets",id);
                        if(System.IO.File.Exists(path))Console.WriteLine("asset="+System.IO.File.ReadAllText(path));
                    }
                }
                return 0;
                """);
            await OpenDoc(p,"project",main);await Save(p,"project",main,"body:common",mainBody,mainBody);
            revision=Frames(store).Count;
            await p.Wait(Model("project")+".info.revision==="+revision);
            That(host.Results==0,"Ordinary editing triggered a Build/Run");
            if(host.Trace is { } trace)
            {
                var warm=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)ordinaryOffset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains("csc.dll",StringComparison.Ordinal)&&
                    !warm.Contains(source+"/",StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Ordinary authoring accessed original source, compiler or project DLL");
            }
            Same(source,original);
            // Leave an unsaved different value: explicit approved jobs must
            // still consume the last confirmed project.
            await p.Fill(Inside("project",Page.State(obj,"Count")+".input"),"99");
            var code=await GameCode(host,p);
            await p.Fill(InProject(pick),idle);
            await p.Click(InProject(actor+".actions.get('save')"));
            await CheckField(p,"project",avatar,"Current",J(idle));
            revision++;
            await p.Wait(Model("project")+".info.revision==="+revision);
            var changed=await GameCode(host,p);
            var timing=host.ViewBuildTiming().Last();
            That(code.Length>0&&code.SequenceEqual(changed)&&timing["Revision"].I()==revision&&timing["compiled"].I()==0,
                "Changing a Kind value rebuilt the game");
            Console.WriteLine("KIND selected Waiting via project View, compile/link 0, identical "+code.Length+" game DLLs");
            await Job(host,p,"project","run","journey=39");
            That((await p.Eval(Inside("project",Page.State(obj,"Count")+".dirty&&"+Page.State(obj,"Count")+".input.value==='99'")))!.GetValue<bool>()&&Frames(store).Count==revision,"Build/Run mutated or dropped draft");
            await p.Click(Inside("project",Page.State(obj,"Count")+".reset"));
            Console.WriteLine("PROJECT Count=10 via Dashboard, Twice then Adjust then Resolve=39; draft 99 stayed private");
            await Job(host,p,"project","runtime-export","");
        }
        Same(source,original);
        string runtime=Directory.GetDirectories(prepared["exportRoot"].S()).Single();
        That(System.IO.File.ReadAllText(Path.Combine(runtime,"assets",asset))==assetText,"Runtime export lost selected resource");
        var run=await tools.Command(tools.Dotnet,[Path.Combine(runtime,"Confectory.App.dll")],useTemp:true);
        That(run.Code==0&&run.Out.Contains("journey=39")&&run.Out.Contains("asset="+assetText),"Exported native execution differs: "+run.Out+run.Err);

        // Reopen the original managed history, then use the existing
        // explicit native source package path to restore a new project.
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Open(host,"project");await CheckField(p,"project",obj,"Count",10);
            await CheckField(p,"project",native,"body:common","return n * 3;");
            await CheckField(p,"project",blueprint,"node:result","return n + 2;");
            await CheckField(p,"project",view,"$view-target",obj);
        }
        string sourceApproval=(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),approval))["sourceApproval"].S();
        string package=Path.Combine(tools.Root,"journey package"),restored=Path.Combine(tools.Root,"journey restored");
        var exported=await tools.Probe("--export-local-editor-package",store,revision.ToString(),resourceRevision.ToString(),approval,sourceApproval,package);
        var packageBytes=Snapshot(package);
        That(!exported["compiled"]!.GetValue<bool>()&&!exported["executed"]!.GetValue<bool>(),"Source package implicitly compiled");
        var restore=await tools.Probe("--restore-local-editor-package",package,exported["digest"].S(),restored);
        await using(var host=await StartHome(restore["catalog"].S()))
        {
            await using var p=await Open(host,"restored");
            await OpenDoc(p,"restored","Project.Journey::Avatar");
            await p.Wait(Inside("restored",Page.Field("Project.Journey::Avatar","Current")+".querySelector('[data-enum-choice]')?.selectedOptions[0]?.textContent==='Waiting'"));
            await p.Wait(Inside("restored","[..."+Page.Field("Project.Journey::Avatar","$data:History")+".querySelectorAll('[data-enum-choice]')].map(el=>el.selectedOptions[0].textContent).join(',')==='Waiting,Moving'"));
            Console.WriteLine("KIND restored source package preserved Waiting and [Waiting, Moving] in scalar and array editors");
            await CheckField(p,"restored",obj,"Count",10);await CheckField(p,"restored",obj,"Asset",asset);
            await CheckField(p,"restored",native,"body:common","return n * 3;");
            // Re-admitted imported graph IDs and source may differ only in
            // container representation; native node source must remain.
            await CheckField(p,"restored",blueprint,"node:result","return n + 2;");
            await CheckField(p,"restored",view,"$view-target",obj);
            await p.Wait(Inside("restored","availableProjectViews().some(v=>v.id==="+J(view)+"&&v.title==='Counter dashboard 한글')"));
            await p.Wait(Inside("restored","catalogEntries.has("+J(concept)+")&&catalogEntries.has("+J(category)+")&&catalogEntries.has("+J(schema)+")"));
            await p.Click(E("resource-toggle"));await p.Wait(Model("restored")+".resources?.items.some(a=>a.id==="+J(asset)+")");
            await p.Click("document.querySelector("+J("[data-resource-id='"+asset+"']")+")");await p.Wait(Model("restored")+".resourceRead?.preview==="+J(assetText));
            await p.Click(E("resource-close"));
            await Job(host,p,"restored","run","journey=39");
            await Save(p,"restored",obj,"Count","11",11);
            // Run submits the revision visible in Home, which follows the document Save receipt.
            Console.WriteLine("PROJECT Home revision on Count save "+await p.Eval(Model("restored")+".info.revision"));
            await p.Wait(Model("restored")+".info.revision===1&&!document.getElementById('run').disabled");
            await Job(host,p,"restored","run","journey=42");
            Console.WriteLine("PROJECT restored Count=11, same receiver call returned 42");
            That(Frames(restore["store"].S()).Count==1,"Restored project not independently editable");
        }
        Same(package,packageBytes);Same(source,original);That(Frames(store).Count==revision,"Export/restore changed original history");
        pass("single AI-free new local project: category/concept/schema/object, C# and Blueprint authoring, native View draft/save, managed asset stable ID, exact approved Build/Run and exported runtime, native source package restore and independent continued editing");
    }
}
