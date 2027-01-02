using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task HomeRuntimeExport()
    {
        string initial=Path.Combine(tools.Root,"launch source 한글"),workspace=Path.Combine(tools.Root,"launch workspace 한글");
        var fixture=await tools.Probe("--prepare-local-editor-example",initial);
        string source=Path.GetDirectoryName(fixture["project"].S())!,manifest=fixture["project"].S(),store=Path.Combine(workspace,"managed");
        var sourceBytes=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,workspace,project:manifest);
        await tools.Refuse("--prepare-local-editor-project",source,manifest,workspace,new string('0',64));
        That(!Directory.Exists(workspace),"Wrong admission created workspace");
        var prepared=await tools.Probe("--prepare-local-editor-project",source,manifest,workspace,approval);
        That(!Directory.Exists(store),"Preparing launcher implicitly admitted project");
        await tools.Refuse("--prepare-local-editor-project",source,manifest,workspace,approval);
        Same(source,sourceBytes);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('project')",obj="Project.CounterStudio::Counter";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=project]').contentWindow.eval("+J(expression)+")";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=project]')");
            await p.Wait(model+"?.ready===true");return p;
        }
        string a=Path.Combine(tools.Root,"export a.txt"),b=Path.Combine(tools.Root,"export b.txt");
        HostTools.WriteFixtureText(a,"first approved asset");HostTools.WriteFixtureText(b,"later independent asset");
        string assetId="",packagePath="";
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Owner(host);
            await p.Wait("!"+E("runtime-export")+".hidden&&!"+E("runtime-export")+".disabled");
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            await p.ChooseFile("#resource-file",a);await p.Wait(model+".resourceDraft?.file.name==='export a.txt'");
            await p.Click(E("resource-import"));await p.Wait(model+".resources?.revision===1&&"+model+".resourceDraft===null");
            assetId=(await p.Eval(model+".resources.items[0].id")).S();
            await p.Click(E("resource-close"));
            var field=Page.State(obj,"Count");
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside(field+".saved.value===3"));
            await p.Fill(Inside(field+".input"),"9");await p.Click(Inside(field+".save"));await p.Wait(Inside(field+".saved.value===9"));
            await p.Wait(model+".info.revision===1");await p.Fill(Inside(field+".input"),"99");
            await p.Click(E("runtime-export"));await p.Wait(model+".jobs.some(j=>j.kind==='export'&&j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.kind==='export').id")).S();
            var review=await host.Review(job);packagePath=review["exportPath"].S();
            That(review["resourceRevision"].I()==1&&review["revision"].I()==1&&review["execute"]!.GetValue<bool>()==false&&
                review["resourceDigest"].S().Length==64&&Path.GetDirectoryName(packagePath)==prepared["exportRoot"].S()&&!Directory.Exists(packagePath)&&host.Results==0,
                "Export before explicit approval or wrong captured revision/output");
            // A later resource import changes the live ledger only.
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===1");
            await p.ChooseFile("#resource-file",b);await p.Wait(model+".resourceDraft?.file.name==='export b.txt'");
            await p.Click(E("resource-import"));await p.Wait(model+".resources?.revision===2&&"+model+".resourceDraft===null");
            await p.Click(E("resource-close"));
            await host.Command("approve "+job+" "+new string('0',64));
            That(!Directory.Exists(packagePath),"Wrong approval published output");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            That(host.Results==1&&Directory.Exists(packagePath)&&File.ReadAllBytes(Path.Combine(packagePath,"assets",assetId)).AsSpan().SequenceEqual(File.ReadAllBytes(a))&&Directory.GetFiles(Path.Combine(packagePath,"assets")).Length==1,
                "Approved export consumed later asset revision");
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==='99'&&"+field+".saved.value===9")))!.GetValue<bool>()&&Frames(store).Count==1,"Export saved or discarded local draft");
            var exported=Directory.GetFiles(packagePath,"*",SearchOption.AllDirectories);
            foreach(string file in exported){
                That(Path.GetFileName(file) is not ("run-output.js" or "player.html" or "player.js"),"Editor viewer shipped with game");
                var bytes=File.ReadAllBytes(file);
                foreach(string marker in new[]{"data-run-debug","run-guides","run-development"})
                    That(bytes.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(marker))<0&&
                         bytes.AsSpan().IndexOf(System.Text.Encoding.Unicode.GetBytes(marker))<0,"Development UI in export");
            }
            Console.WriteLine("EXPORT checked "+exported.Length+" files without editor guides");
            var receipt=Parse(File.ReadAllText(Path.Combine(packagePath,"runtime-package.json")));
            That(receipt["resourceRevision"].I()==1&&receipt["revision"].I()==1&&receipt["executed"]!.GetValue<bool>()==false,"Export receipt differs");
            var run=await tools.Command(tools.Dotnet,[Path.Combine(packagePath,"Confectory.App.dll")],useTemp:true);
            That(run.Code==0&&run.Out.Contains("Counter: 9",StringComparison.Ordinal),"Exported confirmed package run differs");
            await p.Click(Inside(field+".reset"));await p.Wait(Inside("!"+field+".dirty"));
            // The browser may specify neither a host path nor an
            // obsolete resource revision, and editor credentials cannot
            // request host-owned exports.
            var unauthorized=await p.Eval(Inside("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+token,'Content-Type':'application/json'},body:JSON.stringify({id:'project',revision:1,target:'portable',execute:false,resourceRevision:2})})).status)()"));
            That(unauthorized.I()==401,"Editor credential could export a runtime");
            var badPath=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'project',revision:1,target:'portable',execute:false,resourceRevision:2,exportPath:'forbidden'})})).status)()");
            That(badPath.I()==400,"Browser path was admitted");
            var stale=await p.Eval("request('/home/run',{id:'project',revision:1,target:'portable',execute:false,resourceRevision:0})");
            string staleJob=stale!["id"].S();await p.Wait(model+".jobs.some(j=>j.id==="+J(staleJob)+"&&j.state==='failed')");
            That(host.Results==1&&Directory.GetDirectories(prepared["exportRoot"].S()).Length==1,"Stale export produced output");
            Same(source,sourceBytes);
        }
        await using(var host=await StartHome(prepared["catalog"].S()))
        {
            await using var p=await Owner(host);await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside(Page.State(obj,"Count")+".saved.value===9"));
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===2");
            That(Directory.Exists(packagePath)&&Frames(store).Count==1,"Launcher restart changed confirmed data or export");
        }
        string newWorkspace=Path.Combine(tools.Root,"new launch workspace");
        var fresh=await tools.Probe("--prepare-local-editor-new",newWorkspace,"FreshLaunch");
        await using(var host=await StartHome(fresh["catalog"].S()))
        {
            await using var p=await Owner(host);That(Directory.Exists(fresh["store"].S()),"New native project not admitted");
            await p.Wait("!"+E("runtime-export")+".hidden");
        }
        Same(source,sourceBytes);
        pass("host-selected real-format launch preparation with exact approval/no overwrite, new native workspace, actual Home runtime Export approval, captured asset/data revision isolation, local draft retained, stale/path/editor credential refusal and native execution/restart");
    }
}
