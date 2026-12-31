using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PackConfiguration()
    {
        string source=Path.Combine(tools.Root,"pack-selection"),store=source+"-store",config=source+"-home.json";
        await LegacyFixture(source,closed:true);
        const string ns="Optional.Greeting",entry=ns+"::Start";
        Append(source,"project.cproj",$"""
            registry {ns} "optional/pack.cpack";
            target windows Confectory.Build.DotNet::Portable;
            """);
        Directory.CreateDirectory(Path.Combine(source,"optional"));
        Write(source,"optional/pack.cpack",$"pack {ns} version \"1.2.3\" {{ element Start function \"start.celem\"; element StartBody implementation \"start-body.celem\"; }}");
        Write(source,"optional/start.celem",$"function {entry} () -> int {{ provide {entry} with {ns}::StartBody; }}");
        Write(source,"optional/start-body.celem",$"implementation {ns}::StartBody for {entry} () -> int {{ body common \"start.csbody\"; }}");
        Write(source,"optional/start.csbody","Console.WriteLine(\"pack-entry\"); return 0;");
        Write(source,"main.csbody","Console.WriteLine(\"base-entry\"); return 0;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="sample",label="Pack selection",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,configurationPack=ns}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=sample]').contentWindow.eval("+J(expression)+")";
        async Task LoginOpen(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=sample]')");
            await p.Wait("editors.get('sample')?.ready===true");
            await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait("editors.get('sample').settings?.configurationPack==="+J(ns));
        }
        string SettingsState(long revision,string mode)=>"editors.get('sample').info.revision==="+revision+"&&editors.get('sample').settings?.mode==="+J(mode)+"&&editors.get('sample').settings.configurationVersion===editors.get('sample').info.configurationVersion";
        async Task<string> RunEntry(Page p,HomeHost host,long revision,string expected,string entryId,string mode,bool registered,bool direct)
        {
            await p.Click("document.querySelector('#run')");
            await p.Wait("editors.get(selected).jobs.some(job=>job.state==='awaiting-approval')");
            string id=(await p.Eval("editors.get(selected).jobs.find(job=>job.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["revision"].I()==revision&&review["authored"]!["projectConfiguration"]!["entry"].S()==entryId&&
                review["authored"]!["projectConfiguration"]!["mode"].S()==mode,"Host review did not name exact native configuration");
            await host.Command("approve "+id+" "+review["approval"].S());
            await p.Wait("editors.get(selected).jobs.some(job=>job.id==="+J(id)+"&&job.state==='completed')",120);
            await p.Wait("jobLogs.get("+J(id)+")?.includes("+J(expected)+")");
            string root=await host.Artifact(id),manifest=File.ReadAllText(Path.Combine(root,"project.cproj"));
            That(manifest.Contains("registry "+ns+" ",StringComparison.Ordinal)==registered&&
                manifest.Contains("dependency "+ns+" version \"1.2.3\";",StringComparison.Ordinal)==direct&&
                manifest.Contains("entry "+entryId+";",StringComparison.Ordinal),"Actual native manifest differed from confirmed configuration");
            return root;
        }
        async Task FavoriteState(Page p,bool registered,bool add=false)
        {
            string row="document.querySelector('[data-pack-project=sample][data-pack-name=\""+ns+"\"]')";
            await p.Click("$('home-button')");await p.Click("$('home-packs-tab')");
            await p.Wait("!$('home-pack-status').textContent.includes('확인 중')");
            await p.Click("$('home-pack-local')");await p.Click(row);
            if(add){await p.Click("$('home-pack-star')");await p.Wait("$('home-pack-star')?.getAttribute('aria-pressed')==='true'");}
            if(!registered)That((await p.Eval("!$('home-pack-star')&&$('home-pack-detail').innerText.includes('미등록 후보')"))!.GetValue<bool>(),"Unregistered manifest still eligible");
            await p.Click("$('home-pack-favorite')");
            if(registered){
                await p.Click(row);
                That((await p.Eval("!$('home-pack-edit')&&$('home-pack-star').getAttribute('aria-pressed')==='true'"))!.GetValue<bool>(),"Read-only pack gained editing or lost favorite");
            }else That((await p.Eval("!"+row+"&&$('home-pack-detail').hidden&&!$('home-pack-edit')"))!.GetValue<bool>(),"Removed registration retained favorite actions");
            await p.Click("document.querySelector('[data-editor=sample]')");
        }
        int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginOpen(p,host);
            That((await p.Eval("(()=>{const model=editors.get('sample').settings,pack=model.packs.find(p=>p.namespace==="+J(ns)+");return pack.registered&&!pack.required&&!pack.direct&&pack.declarations.some(d=>d.kind==='function'&&d.count===1)&&pack.declarations.some(d=>d.kind==='implementation'&&d.count===1)&&model.packs.some(p=>p.activeTargetMappings.includes('portable'))&&!!document.querySelector('[data-pack-summary=current]')&&!JSON.stringify(model).includes('pack.cpack')})()"))!.GetValue<bool>(),"Registered inventory did not distinguish dependency, declarations and mapped target");
            await p.Wait(Inside("typeof openObject==='function'"));
            await p.Eval(Inside("openObject("+J(Settings)+")"));await p.Wait(Inside("windows.has("+J(Settings)+")"));
            // An ordinary browser cannot write this host-owned target.
            var forbidden=await p.Eval(Inside("(async()=>{const r=await fetch('/project/sample/api/propose',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id:'Sample.Warehouse::<project>',field:'$project-configuration',version:0})});return r.status})()"));
            That(forbidden.I()==403,"Browser obtained host-only configuration authority");
            await p.Fill(Inside(Page.State(Settings,"Count")+".input"),"123");
            await FavoriteState(p,true,true);That(Frames(store).Count==0,"Favorite changed initial configuration");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await host.Configuration("configure sample 0 invented portable",false);
            await host.Configuration("configure sample 0 disabled portable",true);
            await p.Wait(SettingsState(1,"disabled"));
            await p.Wait(Inside("catalogEntries.get("+J(entry)+")?.ownership==='approved-candidate'"));
            await p.Wait("document.querySelector('#run-target').options.length===1&&document.querySelector('#run-target').value==='portable'");
            That((await p.Eval("(()=>{const p=editors.get('sample').settings.packs.find(p=>p.namespace==="+J(ns)+");return !p.registered&&!p.required&&p.requiredBy.length===0})()"))!.GetValue<bool>(),"Disabled pack still registered or marked required");
            await host.Configuration("configure sample 0 entry portable",false);
            await host.Configuration("configure sample 1 entry linux",false);
            That(Frames(store).Count==1&&host.Results==0,"Stale/target refusal or configuration triggered execution");
            if(host.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+"/",StringComparison.Ordinal)&&!text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Host configuration compiled or reopened source");
            }
            That((await p.Eval(Inside(Page.State(Settings,"Count")+".dirty&&"+Page.State(Settings,"Count")+".input.value==='123'")))!.GetValue<bool>(),"Host configuration lost unrelated draft");
            await FavoriteState(p,false);That(Frames(store).Count==1,"Unregistered favorite wrote a change");
            var rejected=await p.Eval("request('/home/run',{id:'sample',revision:1,target:'windows',execute:true})");
            string rejectedId=rejected!["id"].S();
            await p.Wait("editors.get(selected).jobs.some(job=>job.id==="+J(rejectedId)+"&&job.state==='failed')");
            That(host.Results==0,"Removed registered target executed");
            await RunEntry(p,host,1,"base-entry",W("Main"),"disabled",false,false);
            await host.Configuration("configure sample 1 installed portable,windows",true);
            await p.Wait(SettingsState(2,"installed"));
            await p.Wait(Inside("catalogEntries.get("+J(entry)+")?.ownership==='registered-pack'"));
            That((await p.Eval("(()=>{const model=editors.get('sample').settings,p=model.packs.find(p=>p.namespace==="+J(ns)+");return p.direct&&p.required&&p.requiredBy.includes(model.namespace)})()"))!.GetValue<bool>(),"Installed dependency not displayed");
            await FavoriteState(p,true);
            await RunEntry(p,host,2,"base-entry",W("Main"),"installed",true,true);
            await host.Configuration("configure sample 2 entry portable,windows",true);
            await p.Wait(SettingsState(3,"entry"));
            await RunEntry(p,host,3,"pack-entry",entry,"entry",true,true);
            await p.Click(Inside(Page.State(Settings,"Count")+".save"));
            await p.Wait(Inside(Page.State(Settings,"Count")+".saved.value===123&&!"+Page.State(Settings,"Count")+".dirty"));
            await p.Wait("editors.get('sample').info.revision===4");
            That(Frames(store).Count==4&&Frames(store).All(frame=>frame.Commit["Changes"]!.AsArray().Count==1),"Configuration and ordinary Save were not independent atomic deltas");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config,port))
        {
            await LoginOpen(p,host);await p.Wait(SettingsState(4,"entry"));
            await p.Eval(Inside("openObject("+J(Settings)+")"));await p.Wait(Inside("windows.has("+J(Settings)+")"));
            await p.Wait(Inside(Page.State(Settings,"Count")+".saved.value===123"));
            await FavoriteState(p,true);
            await RunEntry(p,host,4,"pack-entry",entry,"entry",true,true);
            await host.Configuration("configure sample 4 disabled portable",true);
            await p.Wait(SettingsState(5,"disabled"));
            await FavoriteState(p,false);
            await RunEntry(p,host,5,"base-entry",W("Main"),"disabled",false,false);
            Same(source+"-offline",original);
        }
        pass("personal favorite excluded on unregister and restored on explicit reauthorization through host restart, native host-selected isolated local pack disable/install/dependency/entry and target selection, single confirmed delta, browser authority/stale refusal, retained drafts, exact Build/Run and source-offline replay");
    }
}
