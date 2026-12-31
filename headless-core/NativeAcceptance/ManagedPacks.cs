using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedPacks()
    {
        string source=Path.Combine(tools.Root,"managed-packs"),store=source+"-store";
        await tools.Emit(source);
        const string first="Integrated.Lib::External",second="Managed.Other::Item",external="Unmanaged.Library::Item";
        string root=Id("Anchorone");
        const string body="Integrated.Lib::ExternalBody",graph="Integrated.Lib::ManagedgraphBody";
        foreach(var (ns,dir) in new[]{("Managed.Other","managed"),("Unmanaged.Library","unmanaged")})
        {
            Directory.CreateDirectory(Path.Combine(source,dir));
            Append(source,"project.cproj",$"registry {ns} \"{dir}/pack.cpack\"; dependency {ns} version \"1\"; always {ns}::Item;");
            Write(source,dir+"/pack.cpack",$"pack {ns} version \"1\" {{ element Data schema \"schema.celem\"; element Item object \"item.celem\"; }}");
            Write(source,dir+"/schema.celem",$"schema {ns}::Data {{ field Count single general int; field Name single general string; field Flag single general bool; }}");
            Write(source,dir+"/item.celem",$"object {ns}::Item {{ use schema {ns}::Data; data Count = 8; data Name = \"initial\"; data Flag = false; }}");
        }
        await tools.Emit(Path.Combine(source,"lib"),"--emit-overlay-managed-blueprint-fixture");
        Append(source,"lib/pack.cpack","element Managedgraph function \"graph/pair.celem\"; element ManagedgraphBody implementation \"graph/pair-body.celem\";");
        Append(source,"start-body.celem","import Integrated.Lib::Managedgraph as Managedgraph () -> int;");
        Write(source,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(e.GetProperty("id").GetString() is "Integrated.Lib::External" or "Managed.Other::Item" or "Unmanaged.Library::Item" or "Integrated.App::Anchorone")
                    Console.WriteLine(e.GetProperty("id").GetString()+"="+e.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32());
            Console.WriteLine("managed-csharp="+calls.Externalfn.Invoke());
            Console.WriteLine("managed-graph="+calls.Managedgraph.Invoke());
            return 0;
            """);
        var original=Snapshot(source);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib,Managed.Other","--managed-authoring"];
        var (plain,_)=await tools.Inspect(source,store);
        var (dataOnly,_)=await tools.Inspect(source,store,scope[..^1]);
        var (digest,_)=await tools.Inspect(source,store,scope);
        That(dataOnly!=digest,"Existing managed data approval silently gained authoring");
        string dataStore=store+"-data-only";
        await tools.Refuse("--inspect-overlay-reconstruction",source,Path.Combine(source,"project.cproj"),dataStore,"--integrated","--managed-authoring");
        await using(var oldScope=await tools.Server(source,dataStore,dataOnly,scope:scope[..^1]))
        {
            await using var page=await Login(oldScope,"writerA");await page.Open(body);await page.Open(root);await page.Open(first);
            That((await page.Eval("!catalogEntries.get("+J(body)+").canWrite&&"+Page.State(first,"Count")+".canWrite&&"+Page.Field(root,"semantic:new")+".querySelector('[data-part=semantic-pack]').options.length===1"))!.GetValue<bool>(),
                "Managed data-only scope silently gained authored or creation capability");
        }

        That(plain!=digest,"Managed authority was not bound in the approval digest");
        foreach(string bad in new[]{"Integrated.App","Confectory.Build.DotNet","Missing.Pack","Managed.Other,Integrated.Lib","Integrated.Lib,Integrated.Lib"})
        {
            var rejected=await tools.Command(tools.Dotnet, [tools.Dll,"--inspect-overlay-reconstruction",source,Path.Combine(source,"project.cproj"),store,"--integrated","--managed-packs="+bad]);
            That(rejected.Code!=0&&!Directory.Exists(store),"Invalid managed pack selection was admitted");
        }
        await using(var server=await tools.Server(source,store,digest,trace:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{first,second,external,root})await page.Open(id);
            That((await p.Eval("catalogEntries.get("+J(first)+").ownership==='managed-pack'&&catalogEntries.get("+J(second)+").ownership==='managed-pack'&&catalogEntries.get("+J(external)+").ownership==='registered-pack'&&catalogEntries.get("+J(root)+").ownership==='local'"))!.GetValue<bool>(),"Ownership projection mismatch");
            That((await p.Eval(Page.State(external,"Count")+".input.disabled&&"+Page.State(first,"Count")+".canWrite&&"+Page.State(second,"Flag")+".canWrite"))!.GetValue<bool>(),"Managed field capability mismatch");
            That((await r.Eval(Page.State(first,"Count")+".input.disabled"))!.GetValue<bool>(),"Reader acquired managed write");
            That(await Api(limited,"/api/read",new{id=second})==403,"Restricted observer acquired managed data");
            await ProposeRefusal(p,external,"Count",1,403);
            await ProposeRefusal(r,first,"Count",1,403);
            foreach(var page in new[]{p,q,r}){await page.Open(body);await page.Open(graph);}
            That((await p.Eval(Page.State(graph,"group")+".canWrite&&"+Page.State(graph,"node:before")+".canWrite&&"+Page.State(body,"body:common")+".canWrite"))!.GetValue<bool>(),"Managed graph topology or source authority mismatch");
            await ProposeRefusal(r,graph,"group",1,403);
            await ProposeRefusal(r,body,"body:common",1,403);
            await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Input(first,"Count","19");await q.Input(first,"Count","20");
            await Rebut(p,q,first,"Count",first,"Count",store);
            await Consent(p,q,first,"Count",first,"Count");
            await r.Confirm(first,"Count",19);
            That((await q.Eval(Page.State(first,"Count")+".input.value")).S()=="20","Managed overlap lost local input");
            await q.Button(first,"Count","초안 취소");
            await p.Input(root,"Count","31");await q.Input(second,"Count","42");
            await p.Button(root,"Count");await q.Button(second,"Count");
            await r.Confirm(root,"Count",31);await r.Confirm(second,"Count",42);
            await p.Save(second,"Name","updated","updated");await r.Confirm(second,"Name","updated");
            await q.Save(second,"Flag","true",true);await r.Confirm(second,"Flag",true);
            await p.Input(body,"body:common","return 43;");await q.Input(body,"body:common","return 44;");
            await Rebut(p,q,body,"body:common",body,"body:common",store);
            await Consent(p,q,body,"body:common",body,"body:common");
            await r.Confirm(body,"body:common","return 43;");
            await q.Button(body,"body:common","초안 취소");
            await p.Save(graph,"node:before","return 57;","return 57;");await r.Confirm(graph,"node:before","return 57;");
            const string childBody="Console.WriteLine(\"managed-child\"); return;";
            await q.Save(graph,"node:group/inner",childBody,childBody);
            await r.Confirm(graph,"node:group/inner",childBody);await p.Confirm(graph,"node:group/inner",childBody);
            string groupState=Page.State(graph,"group");
            async Task ReadyGroup()
            {
                // The next proposer, not just an observing reader, must
                // have the exact confirmed child versions and clean basis.
                await p.Wait("!"+groupState+".dirty&&!"+groupState+".pending&&JSON.stringify("+groupState+".baseBasis)===JSON.stringify(currentBasis("+groupState+"))");
            }
            await ReadyGroup();
            await Toggle(p,graph,"group",false);
            try{await p.Confirm(graph,"group",false);await r.Confirm(graph,"group",false);}
            catch(TimeoutException error){throw new InvalidOperationException("Managed group delete projection: "+await p.Eval("({status:"+groupState+".state.textContent,pending:!!"+groupState+".pending,dirty:"+groupState+".dirty,base:"+groupState+".base,basisCurrent:JSON.stringify("+groupState+".baseBasis)===JSON.stringify(currentBasis("+groupState+"))})"),error);}
            await ReadyGroup();await Toggle(p,graph,"group",true);await p.Confirm(graph,"group",true);await r.Confirm(graph,"group",true);
            await p.Confirm(graph,"node:group/inner",childBody);await r.Confirm(graph,"node:group/inner",childBody);
            const string callSlot="insert:after:exit:return";
            var ownCall=await CallDraft(p,graph,callSlot,"Integrated.Lib::Externalfn",new());await p.Button(graph,callSlot);await r.Confirm(graph,callSlot,ownCall);
            string created=Id("Manageddefault"),managedConcept="Integrated.Lib::Manageddefault";
            await DraftSemantic(p,root,"concept","Manageddefault","Project default");
            await DraftSemantic(q,root,"concept","Manageddefault","Managed owner");
            await q.Fill(Page.Field(root,"semantic:new")+".querySelector('[data-part=semantic-pack]')","Integrated.Lib");
            await p.Button(root,"semantic:new");await q.Button(root,"semantic:new");
            await p.Wait("catalogEntries.has("+J(created)+")&&catalogEntries.has("+J(managedConcept)+")");
            await q.Wait("catalogEntries.has("+J(created)+")&&catalogEntries.has("+J(managedConcept)+")");
            That((await p.Eval("catalogEntries.get("+J(created)+").owner==='Integrated.App'"))!.GetValue<bool>(),"Default creation moved to a managed dependency");
            await p.Open(managedConcept);await q.Open(managedConcept);
            That((await p.Eval("catalogEntries.get("+J(managedConcept)+").owner==='Integrated.Lib'&&catalogEntries.get("+J(managedConcept)+").ownership==='managed-pack'"))!.GetValue<bool>(),"Alternate owner not preserved");
            await p.Save(managedConcept,"$description","Managed edited","Managed edited");await q.Confirm(managedConcept,"$description","Managed edited");
            await ProposeRefusal(p,root,"semantic:create:concept:Unmanaged.Library/Invalid",0,403);
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Managed edits accessed source or compiler/project DLL");
            }
            Same(source,original);
        }
        int revision=Frames(store).Count;That(revision==14,"Only confirmed data, source, graph and semantic changes should commit");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"reader");
            foreach(string id in new[]{first,second,external,root})await p.Open(id);
            await p.Confirm(first,"Count",19);await p.Confirm(second,"Count",42);await p.Confirm(second,"Name","updated");
            await p.Confirm(second,"Flag",true);await p.Confirm(root,"Count",31);await p.Confirm(external,"Count",8);
            await p.Open(body);await p.Open(graph);await p.Open("Integrated.Lib::Manageddefault");
            await p.Confirm(body,"body:common","return 43;");await p.Confirm(graph,"node:before","return 57;");
            await p.Confirm("Integrated.Lib::Manageddefault","$description","Managed edited");
        }
        // The normal Home entry reads the same exact managed scope and
        // source-offline journal; a missing scope cannot silently widen it.
        string config=Path.Combine(tools.Root,"managed-packs-home.json");
        File.WriteAllText(config,J(new{projects=new[]{new{id="sample",label="Managed packs",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest,managedPacks="Integrated.Lib,Managed.Other",managedAuthoring=true}}}));
        await using(var host=await StartHome(config))
        {
            await using var page=await browser.NewPage(host.Url);
            await page.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await page.Fill("document.querySelector('#home-token')",host.Token);
            await page.Click("document.querySelector('#home-connect')");await page.Wait("!document.querySelector('#catalog').hidden");
            await page.Click("document.querySelector('[data-open-project=sample]')");await page.Wait("editors.get('sample')?.ready===true");
            await page.Click("document.querySelector('#settings-toggle')");
            await page.Wait("editors.get('sample').settings?.managedPacks==='Integrated.Lib,Managed.Other'");
            await page.Click("document.querySelector('#settings-packs')");
            await page.Wait("document.querySelector('[data-pack]')!==null");
            That((await page.Eval("document.querySelector('[data-pack=\"Integrated.Lib\"]')?.textContent.includes('관리 팩')"))!.GetValue<bool>(),"Home did not expose exact management scope");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var stdout=receipt["stdout"].S();
            foreach(string expected in new[]{first+"=19",second+"=42",external+"=8",root+"=31"})That(stdout.Contains(expected,StringComparison.Ordinal),"Actual managed Build/Run did not see "+expected);
            That(stdout.Contains("managed-csharp=43",StringComparison.Ordinal)&&stdout.Contains("managed-graph=57",StringComparison.Ordinal)&&stdout.Contains("managed-child",StringComparison.Ordinal),"Actual managed authored Build/Run mismatch");
            string output=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(output,"lib","graph","pair-body.celem")).Contains("import Integrated.Lib::Externalfn",StringComparison.Ordinal),"Managed graph call was not reconstructed in the native owning implementation");
            That(File.ReadAllText(Path.Combine(output,"lib","pack.cpack")).Contains("element Manageddefault concept",StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"lib","overlay-declaration-Manageddefault.celem")).Contains("Managed edited",StringComparison.Ordinal),"Managed declaration registration or metadata reconstruction mismatch");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native explicit managed pack authority, two managed dependency packs and ProjectPack primitive data, unauthorized pack and reader refusal, target-only overlap/rebut and independent confirmed deltas, no ordinary source/build access, managed C# and Blueprint node/compound/call structure with grouped Undo, explicit alternate semantic declaration creation, offline replay and native Build/Run");
    }
}
