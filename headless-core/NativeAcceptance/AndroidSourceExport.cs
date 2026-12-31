using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task AndroidSourceExport()
    {
        string source=Path.Combine(tools.Root,"android-source"),store=source+"-store",config=source+"-home.json",output=source+"-exports";
        await tools.Emit(source);Directory.CreateDirectory(output);
        Append(source,"project.cproj","target android Confectory.Build.DotNet::Portable;");
        Append(source,"bonus-body.celem","body android \"bonus-android.csbody\";");
        Write(source,"bonus-android.csbody","return 77;");
        AndroidResourceFixture(source,"Integrated.App");
        var original=Snapshot(source);var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="android",label="Android local source export",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,runtimeExportRoot=output}}}));
        const string model="editors.get('android')",body="Integrated.App::StartBody";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=android]').contentWindow.eval("+J(expression)+")";
        string field=Page.State(body,"body:common");
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));
            await p.Wait("!"+E("catalog")+".hidden");await p.Click("document.querySelector('[data-open-project=android]')");
            await p.Wait(model+"?.ready===true");return p;
        }
        string confirmed=AndroidRead(true)+"Console.WriteLine(\"android-confirmed=\" + calls.Bonus.Invoke()); return 0;",draft="Console.WriteLine(\"unconfirmed-android\"); return 7;";
        string package="",pin="";
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Fill(E("run-target"),"android");
            await p.Wait(E("run")+".disabled&&"+E("build")+".disabled&&!"+E("runtime-export")+".disabled&&"+E("runtime-export")+".textContent==='Android Source Export'");
            foreach(var request in new[]{J(new{id="android",revision=0,target="android",execute=true,resourceRevision=0}),J(new{id="android",revision=0,target="android",execute=false})})
            {
                var refused=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(request)+"})).status)()");
                That(refused.I()==400,"Unscoped Android Run/build admitted");
            }
            await p.Eval(Inside(Page.OpenAction(body)));await p.Wait(Inside(field+"?.saved"));
            await p.Fill(Inside(field+".input"),confirmed);await p.Click(Inside(field+".save"));
            await p.Wait(Inside(field+".saved.value==="+J(confirmed)));await p.Wait(model+".info.revision===1");
            await p.Fill(Inside(field+".input"),draft);
            await p.Click(E("runtime-export"));await p.Wait(model+".jobs.some(j=>j.kind==='export'&&j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.kind==='export').id")).S();
            var review=await host.Review(job);
            That(review["target"].S()=="android"&&review["revision"].I()==1&&review["resourceRevision"].I()==0&&!review["execute"]!.GetValue<bool>()&&!Directory.Exists(review["exportPath"].S()),"Android approved source request differs");
            await host.Command("approve "+job+" "+new string('0',64));
            That(!Directory.Exists(review["exportPath"].S()),"Wrong approval published source");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",180);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Android export failed: "+await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").message"));
            var exported=await host.Result(job);package=exported["artifact"].S();pin=exported["digest"].S();
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==="+J(draft)+"&&"+field+".saved.value==="+J(confirmed))))!.GetValue<bool>(),"Source export discarded or saved draft");
            That(Frames(store).Count==1,"Source export changed journal");
            Same(source,original);
        }
        var receipt=Parse(File.ReadAllText(Path.Combine(package,"runtime-package.json")));
        That(receipt["target"].S()=="android"&&receipt["revision"].I()==1&&receipt["resourceRevision"].I()==0&&receipt["managedCompiled"]!.GetValue<bool>()&&!receipt["androidAppCompiled"]!.GetValue<bool>()&&!receipt["apkProduced"]!.GetValue<bool>()&&!receipt["executed"]!.GetValue<bool>(),"Android package receipt differs");
        foreach(var item in receipt["files"]!.AsArray())
        {
            string file=Path.Combine(package,item!["path"].S());
            That(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant()==item["sha256"].S(),"Source export file hash differs");
        }
        var report=Parse(File.ReadAllText(Path.Combine(package,"export-report.json")));
        That(report["bodySelections"]!.AsArray().Any(x=>x!["id"].S()=="Integrated.App::BonusBody"&&x["selection"].S()=="android"),"Android implementation not selected");
        var managed=Directory.GetFiles(Path.Combine(package,"Managed"),"*.dll").Select(File.ReadAllBytes).ToArray();
        That(managed.Any(x=>x.AsSpan().IndexOf(Encoding.Unicode.GetBytes("android-confirmed="))>=0)&&!managed.Any(x=>x.AsSpan().IndexOf(Encoding.Unicode.GetBytes("unconfirmed-android"))>=0),"Compiled managed output differs from confirmation");
        That(File.Exists(Path.Combine(package,"Generated","PackEntry.cs"))&&!Directory.GetFiles(package,"*",SearchOption.AllDirectories).Any(f=>Path.GetExtension(f) is ".apk" or ".aab"),"Unexpected packaged Android app");
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Eval(Inside(Page.OpenAction(body)));await p.Wait(Inside(field+".saved.value==="+J(confirmed)));
            That(Frames(store).Count==1&&Directory.Exists(package),"Android source export/restart changed state");
            await AndroidAssetDraft(p,"android","Integrated.App",true);
            await p.Fill(E("run-target"),"android");await p.Click(E("runtime-export"));
            await p.Wait(model+".jobs.some(j=>j.kind==='export'&&j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.kind==='export'&&j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(review["revision"].I()==2&&review["resourceRevision"].I()==2,"Nonempty resource revision was not bound");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",180);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Android asset export failed "+await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").message"));
            var published=await host.Result(job);package=published["artifact"].S();pin=published["digest"].S();
            That(Frames(store).Count==2&&Directory.GetDirectories(output).Length==2&&
                (await p.Eval(model+".resourceDraft?.file.name==='not-confirmed.png'"))!.GetValue<bool>(),"Asset draft or declaration journal changed");
            AndroidAssetPackage(package,true);
        }
        Same(source,original);
        pass("Home explicit Android source-only export exact confirmed revision and selected target body, real managed compilation and file receipts, no APK/device execution or silent asset omission, local draft and source preserved across restart");
        await AndroidBundle(package,pin);
    }
}
