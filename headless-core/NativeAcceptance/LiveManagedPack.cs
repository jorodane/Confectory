using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task LiveManagedPack()
    {
        const string ns="Project.Livepack",o1="Reuse.First",o2="Reuse.Second",anchor=ns+"::MainBody",
            rootObj=ns+"::Counter",first=o1+"::Counter",second=o2+"::Counter";
        string root=Path.Combine(tools.Root,"live managed workspace");
        var prepared=await tools.Probe("--prepare-local-editor-new",root,"Livepack");
        string source=Path.GetDirectoryName(prepared["project"].S())!,store=prepared["store"].S(),approval=prepared["approval"].S();
        var original=Snapshot(source);
        string E(string name)=>"document.querySelector("+J("#"+name)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=project]').contentWindow.eval("+J(expression)+")";
        const string model="editors.get('project')";
        async Task<Page> Open(HomeHost host)
        {
            var page=await browser.NewPage(host.Url);
            await page.Fill(E("home-token"),host.Token);await page.Click(E("home-connect"));await page.Wait("!"+E("catalog")+".hidden");
            await page.Click("document.querySelector('[data-open-project=project]')");await page.Wait(model+"?.ready===true");return page;
        }
        async Task OpenDoc(Page page,string id)
        {
            await page.Wait(Inside("catalogEntries.has("+J(id)+")"));
            await page.Eval(Inside(Page.OpenAction(id)));
            await page.Wait(Inside("windows.has("+J(id)+")"));
        }
        async Task<string> Form(Page p,string field)
        {
            await p.Click(Inside(E("finder-create")));await p.Click(Inside("document.querySelector("+J("[data-create-field='"+field+"']")+")"));
            await p.Wait(Inside("activePanel!==null&&documents.get(activePanel)?.fields.has("+J(field)+")"));
            return (await p.Eval(Inside("activePanel"))).S();
        }
        async Task Fill(Page p,string id,string field,string selector,string value)=>
            await p.Fill(Inside(Page.Field(id,field)+".querySelector("+J(selector)+")"),value);
        async Task Create(Page p,string id,string owner,string obj,int count)
        {
            string f="object:new";
            That((await p.Eval(Inside(Page.Field(id,f)+".querySelector('[data-part=object-pack]').value"))).S()=="","ProjectPack default changed");
            if(owner.Length!=0)await Fill(p,id,f,"[data-part=object-pack]",owner);
            await Fill(p,id,f,"[data-part=schema-name]","Counterdata");
            await Fill(p,id,f,"[data-part=name]","Counter");
            await Fill(p,id,f,"[data-field-name='0']","Count");
            await Fill(p,id,f,"[data-field-value='0']",count.ToString());
            await p.Click(Inside(Page.State(id,f)+".save"));
            await p.Wait(Inside("catalogEntries.has("+J(obj)+")&&!"+Page.State(id,f)+".pending"));
        }
        async Task Confirm(Page p,string id,string field,object? expected)
        {
            await OpenDoc(p,id);await p.Wait(Inside("JSON.stringify("+Page.State(id,field)+"?.saved.value)===JSON.stringify("+J(expected)+")"));
        }
        async Task Save(Page p,string id,string field,string input,object? expected)
        {
            await OpenDoc(p,id);string st=Page.State(id,field);await p.Fill(Inside(st+".input"),input);await p.Click(Inside(st+".save"));await Confirm(p,id,field,expected);
        }
        async Task<string> Inspect(HomeHost host,Page p,string owner,int rev)
        {
            await p.Wait(model+".info.revision==="+rev);
            if((await p.Eval(E("project-settings")+".hidden"))!.GetValue<bool>())await p.Click(E("settings-toggle"));
            await p.Click(E("settings-packs"));await p.Wait(E("managed-pack-name")+"!==null");
            await p.Fill(E("managed-pack-name"),owner);
            await p.Click(E("settings-general"));await p.Click(E("settings-packs"));
            That((await p.Eval(E("managed-pack-name")+".value")).S()==owner,"Pack name lost on tab switch");
            await p.Click(E("managed-pack-inspect"));
            string command=(await p.Eval(E("managed-pack-command")+".textContent")).S();
            That(command==$"inspect-managed-pack project {owner} {rev}","Home command is not bound to current project revision");
            var review=await host.PackReply(command,"INSPECT");
            That(review["kind"].S()=="managed-empty"&&review["owner"].S()==owner&&review["revision"].I()==rev,"Grant inspection differs");
            return review["approval"].S();
        }
        async Task CreateManagedFunction(Page p,string owner,string text)
        {
            string form=await Form(p,"function:new");
            That((await p.Eval(Inside(Page.Field(form,"function:new")+".querySelector('[data-part=function-pack]').value"))).S()=="","Function default owner differs");
            await Fill(p,form,"function:new","[data-part=function-pack]",owner);
            await p.Wait(Inside(Page.Field(form,"function:new")+".querySelector('[data-part=function-kind]').value==='unbound'"));
            await Fill(p,form,"function:new","[data-part=function-name]","Evaluate");
            await Fill(p,form,"function:new","[data-part=function-source]",text);
            await p.Click(Inside(Page.State(form,"function:new")+".save"));
            await p.Wait(Inside("catalogEntries.get("+J(owner+"::Evaluate_Body")+")?.ownership==='managed-pack'"));
        }
        async Task CreateManagedBlueprint(Page p,string owner)
        {
            string form=await Form(p,"function:new");
            await Fill(p,form,"function:new","[data-part=function-pack]",owner);
            await Fill(p,form,"function:new","[data-part=function-kind]","blueprint");
            await Fill(p,form,"function:new","[data-part=function-name]","Blend");
            await Fill(p,form,"function:new","[data-part=function-source]","return 0;");
            await p.Click(Inside(Page.State(form,"function:new")+".save"));
            await p.Wait(Inside("catalogEntries.get("+J(owner+"::Blend_Body")+")?.ownership==='managed-pack'"));
            await OpenDoc(p,owner+"::Blend_Body");
        }
        async Task Insert(Page p,string graph,string field,string function)
        {
            string form=Page.Field(graph,field);
            await p.Fill(Inside(form+".querySelector('[data-part=insert-kind]')"),"call");
            await p.Wait(Inside("[..."+form+".querySelector('[data-part=call-feature]').options].some(x=>x.value==="+J(function)+")"));
            await p.Fill(Inside(form+".querySelector('[data-part=call-feature]')"),function);
            await p.Click(Inside(Page.State(graph,field)+".save"));
            await p.Wait(Inside(Page.State(graph,field)+"?.saved.value?.feature==="+J(function)+"&&!"+Page.State(graph,field)+".pending"));
        }
        int revision=0;
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Open(host);await using var q=await Open(host);
            string pf=await Form(p,"object:new");await Create(p,pf,"",rootObj,3);
            await Confirm(q,rootObj,"Count",3);
            string st=Page.State(rootObj,"Count");
            string stale=await Inspect(host,p,o1,1);
            await Save(q,rootObj,"Count","4",4);
            await host.PackReply($"approve-managed-pack project {o1} 1 {stale}","REFUSED");
            string valid=await Inspect(host,p,o1,2);
            await host.PackReply($"approve-managed-pack project {o1} 2 {new string('0',64)}","REFUSED");
            That(Frames(store).Count==2,"Inspection or rejected approval changed history");
            await host.PackReply("inspect-managed-pack project Confectory.Bad 2","REFUSED");
            await host.PackReply($"inspect-managed-pack project {ns} 2","REFUSED");
            // Unrelated local input stays private; only pack options update.
            await q.Fill(Inside(st+".input"),"99");
            await q.Wait(Inside(st+".dirty"));
            string qf=await Form(q,"object:new");
            await Fill(q,qf,"object:new","[data-part=schema-name]","Otherdata");
            await Fill(q,qf,"object:new","[data-part=name]","Other");
            const string monitor="""
                (()=>{window.ownerWire=[];window.ownerNotices=[];const savedFetch=window.fetch;
                window.fetch=async function(path,options){if(options?.method==='POST'&&options.body)ownerWire.push({path,body:JSON.parse(options.body)});
                const response=await savedFetch(path,options);if(path.includes('/api/events')&&response.ok)response.clone().json().then(data=>ownerNotices.push(...data.events));return response}})()
                """;
            await p.Eval(Inside(monitor));await q.Eval(Inside(monitor));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            valid=await Inspect(host,p,o1,2);
            var receipt=await host.PackReply($"approve-managed-pack project {o1} 2 {valid}","COMMITTED");
            That(receipt["revision"].I()==3&&!receipt["compiled"]!.GetValue<bool>()&&!receipt["executed"]!.GetValue<bool>(),"Grant receipt differs");
            await p.Wait(model+".settings?.managedPacks==="+J(o1));
            await p.Wait(E("settings-content")+".querySelector("+J("[data-pack='"+o1+"']")+")!==null");
            string ownerOptions=Page.Field(qf,"object:new")+".querySelector('[data-part=object-pack]')";
            await q.Wait(Inside("[..."+ownerOptions+".options].some(o=>o.value==="+J(o1)+")"));
            That((await q.Eval(Inside(st+".dirty&&"+st+".input.value==='99'&&"+Page.Field(qf,"object:new")+".querySelector('[data-part=name]').value==='Other'&&"+ownerOptions+".value===''")))!.GetValue<bool>(),"Owner event changed existing local draft or default");
            await host.PackReply($"approve-managed-pack project {o1} 2 {valid}","REFUSED");
            await host.PackReply("inspect-managed-pack project reuse.first 3","REFUSED");
            // A browser may never authorize the pseudo-project grant.
            var status=await p.Eval(Inside("(async()=> (await fetch(apiBase+'/api/propose',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:"+J(J(new{id=ns+"::<project>",field="$project-managed-pack:Reuse.Forged",version=0}))+"})).status)()"));
            That(status.I()==403,"Browser grant attempt returned HTTP "+status.I());
            await Create(p,pf,o1,first,7);
            await Confirm(q,first,"Count",7);
            await OpenDoc(p,first);
            string mf=Page.State(first,"Count");int before=Frames(store).Count;
            await q.Fill(Inside(mf+".input"),"44");await q.Wait(Inside(mf+".dirty"));
            await p.Fill(Inside(mf+".input"),"8");await p.Click(Inside(mf+".save"));
            await q.Wait(Inside(mf+".incoming?.needsDecision===true"));
            await q.Click(Inside(mf+".deny"));await p.Wait(Inside("!"+mf+".pending"));
            That(Frames(store).Count==before&&(await p.Eval(Inside(mf+".dirty&&"+mf+".input.value==='8'")))!.GetValue<bool>()&&
                (await q.Eval(Inside(mf+".dirty&&"+mf+".input.value==='44'")))!.GetValue<bool>(),"Managed overlap rebuttal lost a local draft or partly committed");
            await q.Click(Inside(mf+".reset"));await q.Wait(Inside("!"+mf+".dirty"));
            await p.Click(Inside(mf+".save"));await Confirm(q,first,"Count",8);
            string sf=await Form(p,"semantic:new");
            await Fill(p,sf,"semantic:new","[data-part=semantic-kind]","concept");await Fill(p,sf,"semantic:new","[data-part=semantic-name]","Entry");
            await Fill(p,sf,"semantic:new","[data-part=semantic-pack]",o1);await p.Click(Inside(Page.State(sf,"semantic:new")+".save"));
            await p.Wait(Inside("catalogEntries.get("+J(o1+"::Entry")+")?.ownership==='managed-pack'"));
            string kf=await Form(p,"kind:new");
            await Fill(p,kf,"kind:new","[data-part=kind-name]","Status");
            await p.Click(Inside(Page.Field(kf,"kind:new")+".querySelector('[data-enum-add]')"));
            await Fill(p,kf,"kind:new","[data-enum-name]","Ready");
            await Fill(p,kf,"kind:new","[data-part=kind-pack]",o1);await p.Click(Inside(Page.State(kf,"kind:new")+".save"));
            await p.Wait(Inside("catalogEntries.get("+J(o1+"::Status")+")?.ownership==='managed-pack'"));
            string cf=await Form(p,"contract:new");
            await Fill(p,cf,"contract:new","[data-part=contract-kind]","schema");await Fill(p,cf,"contract:new","[data-part=contract-name]","Info");
            await Fill(p,cf,"contract:new","[data-part=contract-definition]",J(new[]{new{name="Count",type="int"}}));
            await Fill(p,cf,"contract:new","[data-part=contract-pack]",o1);await p.Click(Inside(Page.State(cf,"contract:new")+".save"));
            await p.Wait(Inside("catalogEntries.get("+J(o1+"::Info")+")?.ownership==='managed-pack'"));
            await CreateManagedBlueprint(p,o1);await OpenDoc(q,o1+"::Blend_Body");
            await CreateManagedFunction(p,o1,"Console.WriteLine(\"first-function\"); return 8;");
            await Save(p,o1+"::Evaluate_Body","body:common","Console.WriteLine(\"first-function=8\"); return 8;","Console.WriteLine(\"first-function=8\"); return 8;");
            await q.Wait(Inside("documents.get("+J(o1+"::Blend_Body")+").callCatalog.some(x=>x.id==="+J(o1+"::Evaluate")+")"));
            const string newBody="Console.WriteLine(\"managed-blueprint-first\"); return 0;";
            string cellState=Page.State(o1+"::Blend_Body","node:result");
            await OpenDoc(p,o1+"::Blend_Body");
            await q.Fill(Inside(cellState+".input"),"return 22;");
            await q.Wait(Inside(cellState+".dirty"));
            await p.Fill(Inside(cellState+".input"),newBody);
            int beforeCell=Frames(store).Count;
            await p.Click(Inside(cellState+".save"));await q.Wait(Inside(cellState+".incoming?.needsDecision===true"));
            await q.Click(Inside(cellState+".deny"));await p.Wait(Inside("!"+cellState+".pending"));
            That(Frames(store).Count==beforeCell&&(await p.Eval(Inside(cellState+".dirty")))!.GetValue<bool>()&&(await q.Eval(Inside(cellState+".dirty")))!.GetValue<bool>(),
                "Managed Blueprint peer rebuttal lost either draft or committed");
            await q.Click(Inside(cellState+".reset"));await q.Wait(Inside("!"+cellState+".dirty"));
            await p.Click(Inside(cellState+".save"));await Confirm(q,o1+"::Blend_Body","node:result",newBody);
            await Insert(p,o1+"::Blend_Body","insert:result:exit:return",o1+"::Evaluate");
            int next=Frames(store).Count;
            string approved=await Inspect(host,p,o2,next);
            await host.PackReply($"approve-managed-pack project {o2} {next} {approved}","COMMITTED");
            await p.Wait(Inside("[..."+Page.Field(pf,"object:new")+".querySelector('[data-part=object-pack]').options].some(o=>o.value==="+J(o2)+")"));
            await Create(p,pf,o2,second,13);
            await Confirm(q,second,"Count",13);
            await CreateManagedFunction(p,o2,"Console.WriteLine(\"second-function=13\"); return 13;");
            // A pack is a load boundary. Explicit typed calls from the
            // root graph require both packs; registering a pack must not
            // make every unused declaration a runtime root.
            const string graph=ns+"::Usepack_Body";
            string ff=await Form(p,"function:new");
            await Fill(p,ff,"function:new","[data-part=function-kind]","blueprint");
            await Fill(p,ff,"function:new","[data-part=function-name]","Usepack");
            await Fill(p,ff,"function:new","[data-part=function-source]","return 0;");
            await p.Click(Inside(Page.State(ff,"function:new")+".save"));await OpenDoc(p,graph);
            await CreateManagedBlueprint(p,o2);
            await Insert(p,o2+"::Blend_Body","insert:result:exit:return",o2+"::Evaluate");
            string firstCatalog="documents.get("+J(o1+"::Blend_Body")+").callCatalog";
            await q.Wait(Inside(firstCatalog+".some(x=>x.id==="+J(o1+"::Evaluate")+")"));
            That((await q.Eval(Inside(firstCatalog+".every(x=>x.id.startsWith("+J(o1+"::")+"))")))!.GetValue<bool>(),
                "Sibling or root function leaked into managed graph call choices");
            await Insert(p,graph,"insert:result:exit:return",o1+"::Blend");
            string graphValue=Page.State(graph,"$graph")+".saved.graph";
            await p.Wait(Inside(graphValue+"?.nodes.some(node=>node.kind==='call'&&node.feature==="+J(o1+"::Blend")+")"));
            string cell=(await p.Eval(Inside(graphValue+".nodes.find(node=>node.kind==='call'&&node.feature==="+J(o1+"::Blend")+").id"))).S();
            await Insert(p,graph,"insert:"+cell+":exit:return",o2+"::Blend");
            string body=TextareaValue($$"""
                using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
                int Read(string id)=>System.Linq.Enumerable.First(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32();
                Console.WriteLine("use="+calls.Usepack.Invoke());
                Console.WriteLine("root="+Read("{{rootObj}}"));
                return 0;
                """);
            await Save(p,anchor,"body:common",body,body);
            await p.Wait(Inside("ownerWire.some(row=>row.path.endsWith('/api/propose'))"));
            That((await p.Eval(Inside("ownerWire.filter(row=>row.path.endsWith('/api/propose')).every(row=>Object.keys(row.body).every(k=>['id','field','version','basis'].includes(k))&&(row.body.basis??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))")))!.GetValue<bool>(),"Proposal included draft values");
            await q.Wait(Inside("ownerNotices.some(row=>row.kind==='proposal')"));
            That((await q.Eval(Inside("ownerNotices.filter(row=>row.kind==='proposal').every(row=>Object.keys(row).every(k=>['kind','proposal','id','field','version','participant','vote','affected'].includes(k))&&(row.affected??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))")))!.GetValue<bool>(),"Peer proposal notice included unexpected values");
            revision=Frames(store).Count;Same(source,original);
            That(host.Results==0&&(await q.Eval(Inside(st+".dirty&&"+st+".input.value==='99'")))!.GetValue<bool>(),"Registration or Save executed or removed unrelated draft");
            if(host.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Managed registration/Save accessed original source/compiler/project DLL");
            }
            var checkpoint=await host.Checkpoint($"checkpoint project {revision}",true);
            That(checkpoint["revision"].I()==revision,"Checkpoint missed confirmed owner state");
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Open(host);
            await Confirm(p,rootObj,"Count",4);await Confirm(p,first,"Count",8);await Confirm(p,second,"Count",13);
            string form=await Form(p,"object:new");
            await p.Wait(Inside("[..."+Page.Field(form,"object:new")+".querySelector('[data-part=object-pack]').options].map(o=>o.value).join(',')==="+J(","+o1+","+o2)));
            await p.Click(E("run"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",180);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Reconstructed live owner Run failed: "+host.FailureReason(job));
            await p.Wait("jobLogs.get("+J(job)+")?.includes('root=4')&&jobLogs.get("+J(job)+")?.includes('first-function=8')&&jobLogs.get("+J(job)+")?.includes('second-function=13')&&jobLogs.get("+J(job)+")?.includes('managed-blueprint-first')");
            string artifact=await host.Artifact(job);
            foreach(var (owner,count) in new[]{(o1,8),(o2,13)})
            {
                string pack=Directory.GetDirectories(artifact,"reusable-*").Single(path=>File.ReadAllText(Path.Combine(path,"pack.cpack")).Contains("pack "+owner+" ",StringComparison.Ordinal));
                That(File.ReadAllText(Path.Combine(pack,"overlay-object-Counter.celem")).Contains("data Count = "+count,StringComparison.Ordinal),"Confirmed managed value not reconstructed in its native owner");
                string manifest=File.ReadAllText(Path.Combine(pack,"pack.cpack"));
                That(manifest.Contains("element Evaluate function ",StringComparison.Ordinal)&&manifest.Contains("element Blend function ",StringComparison.Ordinal),"Managed functions were not registered in their native owner");
                That(Directory.EnumerateFiles(pack,"*.graph.json",SearchOption.AllDirectories).Any(file=>File.ReadAllText(file).Contains(owner+"::Evaluate",StringComparison.Ordinal)),"Managed graph did not preserve its own call");
            }
        }
        string authored=(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),approval))["sourceApproval"].S();
        var export=await tools.Probe("--export-reusable-native-pack",store,revision.ToString(),approval,authored,o1,root+"-export");
        That(export["compiled"]?.GetValue<bool>()!=true&&Frames(store).Count==revision,"Reusable export changed confirmed history");
        Same(source+"-offline",original);
        pass("live native Home host-approved empty managed packs, exact stale/duplicate/forged scope refusal, open local owner choices, target-only notices and peer rebuttal/private drafts, same-name independent schema/object and Concept/Kind/Information, checkpoint/source-offline replay, owner-scoped direct managed Blueprint creation and actual nested cross-pack Function/Blueprint Build/Run, reusable native export");
    }
}
