using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task DevelopmentFunctionBuild()
    {
        const string layout="development-function-assemblies-v1";
        string source=Path.Combine(tools.Root,"development-functions"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string Body(int value)=>"static string Location([System.Runtime.CompilerServices.CallerFilePath] string value=\"\") => value; Console.WriteLine(\"location=\"+Location()); return "+value+";";
        Write(source,"bonus.csbody",Body(2));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="dev",label="Development",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,developmentFunctionBuild=true}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=dev]').contentWindow.eval("+J(expression)+")";
        string obj=Id("Anchorone"),body=Id("BonusBody"),graph=Id("FirstBody"),other=Id("SecondBody"),entry=Id("StartBody"),external="Integrated.Lib::ExternalBody";
        string[] all=[body,graph,other,entry,external];
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=dev]')");await p.Wait("editors.get('dev')?.ready");
        That((await p.Eval("!document.querySelector('#build-profile-label').hidden&&document.querySelector('#build-profile').value==='pack'"))!.GetValue<bool>(),"Development layout must be explicit; final pack remains default");
        await p.Fill("document.querySelector('#build-profile')","function");
        async Task Open(string id){await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
        async Task Save(string id,string field,string text,object expected)
        {
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Fill(Inside(Page.State(id,field)+".input"),text);await p.Click(Inside(Page.State(id,field)+".save"));
            await p.Wait(Inside("JSON.stringify("+Page.State(id,field)+".saved.value)===JSON.stringify("+J(expected)+")&&!"+Page.State(id,field)+".pending"));
            if(host.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(")&&!warm.Contains(source+Path.DirectorySeparatorChar)&&!warm.Contains("confectory-approved-pack-cache-")&&!warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Ordinary Save entered compiler/project DLL/cache/original");
            }
        }
        async Task<JsonNode> Run(int revision,bool execute=true,bool fails=false,bool development=true)
        {
            await p.Wait("editors.get('dev').info.revision==="+revision);
            await p.Click("document.querySelector('#"+(execute?"run":"build")+"')");
            await p.Wait("editors.get('dev').jobs.some(j=>j.state==='awaiting-approval')");
            string id=(await p.Eval("editors.get('dev').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);That(review["revision"].I()==revision&&review["functionBuild"]!.GetValue<bool>()==development,"Exact revision and layout approval");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job="editors.get('dev').jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed'].includes("+job+".state)",120);
            That((await p.Eval(job+".state")).S()==(fails?"failed":"completed"),"Unexpected build status "+(await p.Eval(job+".message")).S());
            if(fails)return new JsonObject();
            string artifact=await host.Artifact(id);
            var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
            That(receipt["report"]!["artifactLayout"].S()==(development?layout:"pack-assemblies-v2")&&receipt["report"]!["mode"].S()==(development?"development":"final"),"Incorrect physical build layout");
            return receipt;
        }
        JsonNode Stats(JsonNode r)=>r["report"]!["statistics"]??new JsonObject();
        string[] Items(JsonNode r,string name)=>Stats(r)[name]!.AsArray().Select(x=>x.S()).ToArray();
        int Count(JsonNode r,string operation)=>Stats(r)["targetInvocations"]?[operation]?.GetValue<int>()??0;
        JsonNode Unit(JsonNode r,string id)=>r["report"]!["implementationArtifacts"]![id.Split("::")[0]]!["implementationArtifacts"]![id]!;
        void ExactUnits(JsonNode r,string[] compiled,string[] reused)
        {
            That(Items(r,"compiledImplementations").ToHashSet().SetEquals(compiled)&&Items(r,"reusedImplementations").ToHashSet().SetEquals(reused)&&Count(r,"compile-pack")==compiled.Length,"Unexpected function build units: "+Stats(r).ToJsonString());
        }
        string Location(JsonNode r)=>r["stdout"].S().Split('\n').Single(line=>line.StartsWith("location=")).TrimEnd('\r')[9..];
        await Open(obj);await Open(body);await Open(graph);
        var cold=await Run(0);
        ExactUnits(cold,all,[]);
        That(all.Take(4).Select(id=>Path.GetFileName(Unit(cold,id)["assembly"].S())).Distinct().Count()==4&&
            all.Take(4).All(id=>Path.GetFileName(Unit(cold,id)["assembly"].S()).StartsWith("Implementation_"))&&
            Path.GetFileName(Unit(cold,external)["assembly"].S()).StartsWith("Implementation_"),"Actual root implementation DLLs are not separate");
        string firstLocation=Location(cold);
        That(firstLocation.Contains("confectory-approved-pack-cache-")&&File.ReadAllBytes(firstLocation).SequenceEqual(File.ReadAllBytes(Path.Combine(source,"bonus.csbody"))),"Actual root body source location differs");
        await Save(obj,"Count","17",17);
        var data=await Run(1);
        ExactUnits(data,[],all);That(Count(data,"compile-contract")==0&&Count(data,"link")==0&&Location(data)==firstLocation,"Data-only Build changed source identity or contracts");
        await Save(body,"body:common",Body(29),Body(29));
        var code=await Run(2);
        ExactUnits(code,[body],all.Where(id=>id!=body).ToArray());
        That(code["stdout"].S().Contains("bonus=29; external=30")&&Location(code)!=firstLocation&&File.ReadAllText(firstLocation)==Body(2),"Root implementation edit failed to retain old exact source");
        string changedLocation=Location(code);
        await Save(graph,"node:before","return 42;","return 42;");
        var node=await Run(3);
        ExactUnits(node,[graph],all.Where(id=>id!=graph).ToArray());
        That(node["stdout"].S().Contains("first=42; second=11; bonus=29")&&Location(node)==changedLocation,"Blueprint edit did not rebuild only owning function");
        foreach(string id in all.Where(id=>id!=graph))That(Unit(code,id)["key"].S()==Unit(node,id)["key"].S(),"Unrelated artifact key changed: "+id);
        foreach(var pair in new[]{("cold",cold),("data",data),("code",code),("node",node)})
            File.WriteAllText(Path.Combine(tools.Evidence,"delta-"+pair.Item1+".json"),
                J(new{cost=pair.Item2["buildCost"],statistics=Stats(pair.Item2)}));
        var warm=await Run(3,false);That(warm["buildTiming"]!["reused"]!.GetValue<bool>()&&Count(warm,"link")==0,"Exact development link was not reused");That(!warm["executed"]!.GetValue<bool>(),"Build executed unexpectedly");
        await p.Fill("document.querySelector('#run-target')",OperatingSystem.IsLinux()?"linux":"windows");
        var target=await Run(3,false);ExactUnits(target,all,[]);That(Count(target,"compile-contract")==5,"Target-specific contract identity not invalidated");
        await p.Fill("document.querySelector('#run-target')","portable");await p.Fill("document.querySelector('#build-profile')","pack");
        var pack=await Run(3,false,development:false);
        That(Count(pack,"compile-pack")==2&&Items(pack,"reusedPacks").Length==0&&
            all.Take(4).Select(id=>Path.GetFileName(Unit(pack,id)["assembly"].S())).Distinct().Count()==1,"Original physical pack DLL distribution changed");
        await p.Fill("document.querySelector('#build-profile')","function");
        var back=await Run(3,false);ExactUnits(back,[],all);
        That(back["buildCost"]!["deferredDlls"].I()>0,"Unused DLL generations were opened");
        // An exact cache receipt, not the user's revision or path name alone.
        File.WriteAllText(changedLocation,"return -1;");
        await Save(obj,"Count","18",18);
        await Run(4,false,true);
        var retry=await Run(4);
        ExactUnits(retry,all,[]);That(retry["stdout"].S().Contains("first=42; second=11; bonus=29")&&File.ReadAllText(changedLocation)=="return -1;","Cold retry changed profile or overwrote suspect evidence");
        await Save(body,"body:common","return MissingName;","return MissingName;");
        await Run(5,false,true);
        var oldCommand=node["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
        var old=await tools.Command(oldCommand[0],oldCommand.Skip(1),useTemp:true);
        That(old.Code==0&&old.Out.Contains("first=42; second=11; bonus=29"),"Previous independently linked function artifact no longer runs");
        await Save(body,"body:common",Body(31),Body(31));
        var final=await Run(6);That(final["stdout"].S().Contains("bonus=31; external=30"),"Corrected approved function Build used stale code");
        Same(source,original);
        File.WriteAllText(Path.Combine(tools.Evidence,"development-function-build.json"),J(new{cold=Stats(cold),data=Stats(data),code=Stats(code),node=Stats(node),warm=Stats(warm),target=Stats(target),pack=Stats(pack),back=Stats(back),retry=Stats(retry)}));
        pass("Host-approved explicit native development function DLL Build: cold five, data zero, one C# and one Blueprint change each one, unchanged zero, target separation, original pack layout, cache evidence refusal and prior artifact, independent ordinary Save");
    }
    public async Task DevelopmentFunctionInvalidation()
    {
        var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo","--disable-build-servers"],timeout:180,useTemp:true);
        That(build.Code==0,"Native development oracle build failed: "+build.Err+build.Out);
        string demo=Path.Combine(tools.Repo,"headless-core","LegacyDemo","bin","Release","net10.0","LegacyDemo.dll");
        string fixture=Path.Combine(tools.Root,"development-function-invalidation");
        var run=await tools.Command(tools.Dotnet,[demo,"development-build-smoke",fixture,Path.Combine(tools.Repo,"targets","dotnet","pack.cpack")],timeout:180,useTemp:true);
        File.WriteAllText(Path.Combine(tools.Evidence,"development-invalidation.log"),run.Out+run.Err);
        That(run.Code==0&&run.Out.Split('\n').Count(line=>line.StartsWith("PASS "))==16,"Native development oracle failed: "+run.Err+run.Out);
        File.Copy(Path.Combine(fixture,"development-oracle.json"),Path.Combine(tools.Evidence,"development-oracle.json"));
        pass("Native development exact compiler input identity: same bytes moved to another path rebuild only selected implementation, changed public contract invalidates provider and caller only, unrelated sibling and library reused, old artifact run preserved");
    }

}
