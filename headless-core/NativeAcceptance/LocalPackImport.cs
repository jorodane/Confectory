using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalPackImport()
    {
        string source=Path.Combine(tools.Root,"pack-import-project"),store=source+"-store",config=source+"-home.json";
        await LegacyFixture(source,closed:true);
        string v1=Path.Combine(tools.Root,"pack local 한글 v1"),v2=Path.Combine(tools.Root,"pack local v2"),
            wrong=Path.Combine(tools.Root,"pack incompatible"),reuse=Path.Combine(tools.Root,"pack reused version"),linked=Path.Combine(tools.Root,"pack linked source");
        const string ns="Local.Greeting",entry=ns+"::Start",provider=ns+"::StartBody";
        void Make(string path,string version,string marker,string result="int")
        {
            Directory.CreateDirectory(path);
            Write(path,"pack.cpack",$"pack {ns} version \"{version}\" {{ element Start function \"start.celem\"; element StartBody implementation \"start-body.celem\"; }}");
            Write(path,"start.celem",$"function {entry} () -> {result} {{ provide {entry} with {provider}; }}");
            Write(path,"start-body.celem",$"implementation {provider} for {entry} () -> {result} {{ body common \"start.csbody\"; }}");
            Write(path,"start.csbody","Console.WriteLine("+J(marker)+"); return"+(result=="int"?" 0":"")+";");
        }
        Make(v1,"1.0","local-pack-v1");Make(v2,"2.0","local-pack-v2");
        Make(wrong,"3.0","wrong-contract","void");Make(reuse,"1.0","same-version-tamper");Make(linked,"1.0","linked");
        if(OperatingSystem.IsLinux())
        {
            File.Delete(Path.Combine(linked,"start.csbody"));
            File.CreateSymbolicLink(Path.Combine(linked,"start.csbody"),Path.Combine(v1,"start.csbody"));
        }
        var expectedV1=Snapshot(v1);var expectedV2=Snapshot(v2);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        var local=new[]{new{id="first",root=v1,packFile=Path.Combine(v1,"pack.cpack")},new{id="second",root=v2,packFile=Path.Combine(v2,"pack.cpack")},
            new{id="wrong",root=wrong,packFile=Path.Combine(wrong,"pack.cpack")},new{id="reuse",root=reuse,packFile=Path.Combine(reuse,"pack.cpack")},new{id="linked",root=linked,packFile=Path.Combine(linked,"pack.cpack")}};
        File.WriteAllText(config,J(new{projects=new[]{new{id="sample",label="Local pack",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,configurationPack=ns,localPacks=local}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=sample]').contentWindow.eval("+J(expression)+")";
        async Task LoginOpen(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=sample]')");
            await p.Wait("editors.get('sample')?.ready===true");await p.Click("document.querySelector('#settings-toggle')");
            await p.Wait("!!editors.get('sample').settings");
        }
        string SettingsVersion(string version,long rev)=>"editors.get('sample').info.revision==="+rev+"&&editors.get('sample').settings?.packs.some(p=>p.namespace==="+J(ns)+"&&p.version==="+J(version)+")";
        async Task<JsonNode> Inspect(HomeHost host,string candidate,int rev)=>await host.PackReply($"inspect-pack sample {candidate} {rev}","INSPECT");
        async Task<JsonNode> Approve(HomeHost host,string candidate,int rev,JsonNode receipt,bool accepted=true)
            =>await host.PackReply($"approve-pack sample {candidate} {rev} "+receipt["approval"].S(),accepted?"COMMITTED":"REFUSED");
        async Task<(string Id,JsonNode Review)> Prepare(Page p,HomeHost host,int revision,string version)
        {
            await p.Click("document.querySelector('#run')");
            await p.Wait("editors.get(selected).jobs.some(job=>job.state==='awaiting-approval')");
            string id=(await p.Eval("editors.get(selected).jobs.find(job=>job.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["revision"].I()==revision&&review["authored"]!["projectConfiguration"]!["packVersion"].S()==version&&
                review["authored"]!["projectConfiguration"]!["source"]!["digest"].S().Length==64,"Exact reviewed local pack version missing");
            return (id,review);
        }
        async Task Run(Page p,HomeHost host,(string Id,JsonNode Review) job,string version,string expected)
        {
            await host.Command("approve "+job.Id+" "+job.Review["approval"].S());
            await p.Wait("editors.get(selected).jobs.some(job=>job.id==="+J(job.Id)+"&&['completed','failed','cancelled'].includes(job.state))",120);
            var result=(await p.Eval("editors.get(selected).jobs.find(job=>job.id==="+J(job.Id)+")"))!;
            That(result["state"].S()=="completed","Approved local pack failed: "+result["message"].S());
            await p.Wait("jobLogs.get("+J(job.Id)+")?.includes("+J(expected)+")");
            string artifact=await host.Artifact(job.Id);
            string manifest=File.ReadAllText(Path.Combine(artifact,"project.cproj"));
            That(manifest.Contains("dependency "+ns+" version "+J(version)+";",StringComparison.Ordinal)&&manifest.Contains("entry "+entry+";",StringComparison.Ordinal),"Native materialized pack version mismatch");
        }
        int port;
        await using var page=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginOpen(page,host);
            That((await page.Eval("!editors.get('sample').settings.packs.some(p=>p.namespace==="+J(ns)+")"))!.GetValue<bool>(),"Unapproved pack visible");
            await page.Eval(Inside("openObject("+J(Settings)+")"));await page.Wait(Inside("windows.has("+J(Settings)+")"));
            await page.Fill(Inside(Page.State(Settings,"Count")+".input"),"93");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            if(OperatingSystem.IsLinux())await host.PackReply("inspect-pack sample linked 0","REFUSED");
            var stale=await Inspect(host,"first",0);
            Write(v1,"start.csbody","Console.WriteLine(\"changed after inspection\"); return 0;");
            await Approve(host,"first",0,stale,false);
            Make(v1,"1.0","local-pack-v1");
            var first=await Inspect(host,"first",0);
            That(Frames(store).Count==0&&host.Results==0,"Inspection or rejected approval changed project");
            var receipt=await Approve(host,"first",0,first);
            That(receipt["revision"].I()==1,"Local pack import receipt");
            if(host.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Pack inspection/approval ran compiler, opened project DLL or reread original project");
            }
            await page.Wait(SettingsVersion("1.0",1));
            await page.Wait(Inside("catalogEntries.get("+J(entry)+")?.ownership==='approved-candidate'"));
            await page.Eval(Inside("openObject("+J(entry)+")"));await page.Wait(Inside("windows.has("+J(entry)+")"));
            That((await page.Eval(Inside("!"+Page.State(entry,"$definition")+".canWrite&&!"+Page.State(entry,"$definition")+".saved.value.includes('local-pack-v1')")))!.GetValue<bool>(),"Imported source or writable contract exposed to editor");
            await host.PackReply("inspect-pack sample reuse 1","REFUSED");
            await host.PackReply("inspect-pack sample wrong 1","REFUSED");
            await host.PackReply("inspect-pack sample second 0","REFUSED");
            await host.Configuration("configure sample 1 entry portable",true);
            await page.Wait(SettingsVersion("1.0",2));
            var prior=await Prepare(page,host,2,"1.0");
            // Version replacement during an awaiting-approval execution is
            // an independent append. Old snapshot must still use v1.
            var second=await Inspect(host,"second",2);
            await Approve(host,"second",2,second);
            await page.Wait(SettingsVersion("2.0",3));
            await page.Wait(Inside(Page.State(entry,"$definition")+".saved.value.includes('2.0')"));
            await Run(page,host,prior,"1.0","local-pack-v1");
            var current=await Prepare(page,host,3,"2.0");await Run(page,host,current,"2.0","local-pack-v2");
            That((await page.Eval(Inside(Page.State(Settings,"Count")+".dirty&&"+Page.State(Settings,"Count")+".input.value==='93'")))!.GetValue<bool>(),"Pack import or replacement changed unrelated draft");
            await page.Click(Inside(Page.State(Settings,"Count")+".save"));await page.Wait(Inside(Page.State(Settings,"Count")+".saved.value===93"));
            await page.Wait("editors.get('sample').info.revision===4");
            var history=await page.Eval(Inside("(async()=>await (await fetch('/project/sample/api/history?limit=20',{headers:{Authorization:'Bearer '+token,'X-Target-Session':session}})).json())()"));
            string text=history!.ToJsonString();That(text.Contains("$project-pack-import",StringComparison.Ordinal)&&!text.Contains("start.csbody",StringComparison.Ordinal)&&!text.Contains("local-pack-v2",StringComparison.Ordinal),"Pack history leaked source or omitted receipt");
            var rollback=await Inspect(host,"first",4);await Approve(host,"first",4,rollback);
            await page.Wait(SettingsVersion("1.0",5));
            var restore=await Inspect(host,"second",5);await Approve(host,"second",5,restore);
            await page.Wait(SettingsVersion("2.0",6));
            That(Frames(store).Count==6&&Frames(store).All(frame=>frame.Commit["Changes"]!.AsArray().Count==1),"Import/replace did not use single confirmed frames");
            Same(source,original);Same(v1,expectedV1);Same(v2,expectedV2);
        }
        var firstBytes=Snapshot(v1);var secondBytes=Snapshot(v2);
        Directory.Move(source,source+"-offline");Directory.Move(v1,v1+"-offline");Directory.Move(v2,v2+"-offline");
        await using(var host=await StartHome(config,port))
        {
            await LoginOpen(page,host);await page.Wait(SettingsVersion("2.0",6));
            var job=await Prepare(page,host,6,"2.0");await Run(page,host,job,"2.0","local-pack-v2");
            Same(source+"-offline",original);Same(v1+"-offline",firstBytes);Same(v2+"-offline",secondBytes);
        }
        pass("explicit host local pack capture/approval and compatible atomic replacement, changed-source/stale/version/contract refusal, exact prior/new native artifact execution, read-only projection/redacted history and offline restart");
    }
}
