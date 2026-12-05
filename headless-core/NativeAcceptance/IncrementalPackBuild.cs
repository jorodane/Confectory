using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task IncrementalPackBuild()
    {
        string source=Path.Combine(tools.Root,"incremental-pack"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        // Source path is an observable C# compiler input. Prove the reuse
        // seam does not erase or rewrite CallerFilePath.
        Write(source,"lib/external.csbody","static string Origin([System.Runtime.CompilerServices.CallerFilePath] string path=\"\") => path; Console.WriteLine(\"origin=\"+Origin()); return 30;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="inc",label="Incremental",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=inc]').contentWindow.eval("+J(expression)+")";
        string obj=Id("Anchorone"),body=Id("BonusBody");
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=inc]')");await p.Wait("editors.get('inc')?.ready");
        async Task Open(string id){await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
        async Task Save(string id,string field,string text,object expected)
        {
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Fill(Inside(Page.State(id,field)+".input"),text);await p.Click(Inside(Page.State(id,field)+".save"));
            await p.Wait(Inside("JSON.stringify("+Page.State(id,field)+".saved.value)===JSON.stringify("+J(expected)+")&&!"+Page.State(id,field)+".pending"));
            if(host.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(")&&!warm.Contains(source+Path.DirectorySeparatorChar)&&!warm.Contains("confectory-approved-pack-cache-")&&!warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Ordinary Save entered compiler/project DLL/pack cache/original");
            }
        }
        async Task<JsonNode> Run(int revision,bool execute=true,bool fails=false)
        {
            await p.Wait("editors.get('inc').info.revision==="+revision);
            await p.Click("document.querySelector('#"+(execute?"run":"build")+"')");
            await p.Wait("editors.get('inc').jobs.some(j=>j.state==='awaiting-approval')");
            string id=(await p.Eval("editors.get('inc').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);That(review["revision"].I()==revision,"Exact revision");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job="editors.get('inc').jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed'].includes("+job+".state)",120);
            That((await p.Eval(job+".state")).S()==(fails?"failed":"completed"),"Unexpected build status "+(await p.Eval(job+".message")).S());
            if(fails)return new JsonObject();
            string artifact=await host.Artifact(id);return Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
        }
        string[] Packs(JsonNode receipt,string field)=>receipt["report"]!["statistics"]![field]!.AsArray().Select(x=>x.S()).ToArray();
        int Compiles(JsonNode receipt)=>receipt["report"]!["statistics"]!["targetInvocations"]!["compile-pack"].I();
        string Origin(JsonNode receipt)=>receipt["stdout"].S().Split('\n').Single(x=>x.StartsWith("origin=")).TrimEnd('\r')[7..];
        await Open(obj);await Open(body);
        var first=await Run(0);
        That(Packs(first,"compiledPacks").ToHashSet().SetEquals(["Integrated.App","Integrated.Lib"])&&Compiles(first)==2,"Initial actual pack compilation");
        string origin=Origin(first);
        That(origin.Contains("confectory-approved-pack-cache-")&&File.ReadAllBytes(origin).SequenceEqual(File.ReadAllBytes(Path.Combine(source,"lib/external.csbody"))),"Actual CallerFilePath source capsule");
        await Save(obj,"Count","17",17);
        var second=await Run(1);
        That(Packs(second,"compiledPacks").SequenceEqual(["Integrated.App"])&&Packs(second,"reusedPacks").SequenceEqual(["Integrated.Lib"])&&Compiles(second)==1&&Origin(second)==origin&&
            Packs(second,"reusedContractPacks").ToHashSet().SetEquals(["Integrated.App","Integrated.Lib"]),"Native imported pack or contract reuse absent");
        await Save(body,"body:common","return 29;","return 29;");
        var third=await Run(2);
        That(Packs(third,"reusedPacks").SequenceEqual(["Integrated.Lib"])&&Compiles(third)==1&&third["stdout"].S().Contains("bonus=29; external=30")&&Origin(third)==origin,"Authored edit recompiled unrelated import or returned old body");
        var explicitBuild=await Run(2,false);
        That(Packs(explicitBuild,"reusedPacks").SequenceEqual(["Integrated.Lib"])&&Compiles(explicitBuild)==1&&explicitBuild["executed"]!.GetValue<bool>()==false,"Explicit Build-only did not use native pack cache");
        // Target identity is a native Builder key, not a host-platform guess.
        await p.Fill("document.querySelector('#run-target')",OperatingSystem.IsLinux()?"linux":"windows");
        var differentTarget=await Run(2,false);
        That(Compiles(differentTarget)==2&&Packs(differentTarget,"reusedPacks").Length==0,"Different target incorrectly reused old implementation");
        await p.Fill("document.querySelector('#run-target')","portable");
        // Retain prior linked artifact and refuse changed stable cache evidence.
        string oldOutput=third["output"].S();
        string originalCapsule=File.ReadAllText(origin);File.WriteAllText(origin,"return -1;");
        await Run(2,false,true);
        var fourth=await Run(2);
        That(Compiles(fourth)==2&&fourth["stdout"].S().Contains("bonus=29; external=30")&&Origin(fourth)!=origin&&File.ReadAllText(origin)=="return -1;"&&Directory.Exists(oldOutput),"Changed cache evidence was executed, overwritten or last good output lost");
        await Save(body,"body:common","return MissingName;","return MissingName;");
        await Run(3,false,true);
        That(Directory.Exists(oldOutput),"Failed Build removed last successful output");
        var oldCommand=third["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
        var oldRun=await tools.Command(oldCommand[0],oldCommand.Skip(1),useTemp:true);
        That(oldRun.Code==0&&oldRun.Out.Contains("bonus=29; external=30"),"Previously successful linked artifact no longer executes");
        await Save(body,"body:common","return 31;","return 31;");
        var final=await Run(4);
        That(final["stdout"].S().Contains("bonus=31; external=30")&&File.ReadAllText(origin)!=""&&originalCapsule.Contains("return 30;"),"Recovery Build used stale artifact");
        Same(source,original);
        File.WriteAllText(Path.Combine(tools.Evidence,"incremental-pack-build.json"),J(new{cold=first["report"]!["statistics"],warmData=second["report"]!["statistics"],warmCode=third["report"]!["statistics"],warmBuild=explicitBuild["report"]!["statistics"],differentTarget=differentTarget["report"]!["statistics"],afterRefusal=fourth["report"]!["statistics"]}));
        pass("Native explicit incremental pack Build: cold 2, warm data 1, warm code 1; unchanged imported pack and contracts reused, actual CallerFilePath stable, Build-only reuse, different target cold, changed evidence refused, cold retry and invalid source preserve previous artifacts, ordinary Save zero compiler/cache/original");
    }
}
