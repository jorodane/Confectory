using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using static Check;

sealed partial class Scenarios
{
    // Only the disposable Delta fixture. Do not copy the host console, review
    // payloads, process arguments or the browser's credentials into evidence.
    static string DeltaCause(string reason)
    {
        var details=new List<string>();
        foreach(string raw in reason.Split('\n'))
        {
            string line=raw.Trim();
            if(line.Length==0)continue;
            if(line.StartsWith("at ",StringComparison.Ordinal))
            {
                var method=Regex.Match(line,@"^at ([A-Za-z0-9_.+<>]+)\(");
                if(method.Success)details.Add("at "+method.Groups[1].Value);
            }
            else if(details.Count==0||line.StartsWith("--->",StringComparison.Ordinal)||
                Regex.IsMatch(line,@"\b(?:CS\d{4}|[A-Z_]{3,40}): "))
            {
                // Preserve localized system errors, including the suffix after
                // quoted executable and working-directory names on Windows.
                line=Regex.Replace(line,@"'[^']*'|""[^""]*""","<value>");
                line=Regex.Replace(line,@"(?:[A-Za-z]:[\\/]|(?<!\w)[\\/]).*?\(\d+,\d+\): ","<source> ");
                line=Regex.Replace(line,@"(?:[A-Za-z]:[\\/]|(?<!\w)[\\/]).*","<path>");
                line=Regex.Replace(line,@"(?i)\b(?:bearer|token|password|secret|authorization|credential|api[_-]?key)\b.*","<private>");
                line=Regex.Replace(line,@"[a-zA-Z0-9_+=-]{32,}","<id>");
                details.Add(line[..Math.Min(400,line.Length)]);
            }
            if(details.Count==8)break;
        }
        return details.Count==0?"No matching HOME_JOB_FAILURE received.":string.Join(Environment.NewLine,details);
    }

    async Task<Exception> DeltaFailure(HomeHost host,string job,string target,bool bake,string phase,string message)
    {
        // The stdout reader and the browser's terminal job poll run independently.
        string reason=host.FailureReason(job);
        for(int i=0;i<100&&reason.Length==0;i++)
        {
            await Task.Delay(20);
            reason=host.FailureReason(job);
        }
        string category=new[]{"FIXED_LAYOUT","TOOL_EXECUTION","TOOL_PROTOCOL","TARGET_FAILURE",
            "PathTooLongException","Win32Exception","UnauthorizedAccessException","IOException",
            "Native runtime entry differs","Export receipt differs","Desktop export layout differs"}
            .FirstOrDefault(label=>reason.Contains(label,StringComparison.Ordinal))??"unclassified";
        string summary=$"Export failed target={target} layout={(bake?"fixed":"modular")} phase={phase} category={category}";
        const string name="Delta-host-error.txt";
        string text=summary+Environment.NewLine+"HOME_JOB_FAILURE"+Environment.NewLine+DeltaCause(reason);
        try
        {
            using var file=new FileStream(Path.Combine(tools.Evidence,name),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            file.Write(Encoding.UTF8.GetPreamble());
            file.Write(Encoding.UTF8.GetBytes(text+Environment.NewLine));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException)
        {
            return new InvalidOperationException($"{summary} {message} (could not write {name})"+Environment.NewLine+text);
        }
        return new InvalidOperationException($"{summary} {message} (evidence: {name})");
    }

    public async Task FixedRuntimeExport()
    {
        string source=Path.Combine(tools.Root,"layout"),store=source+"-store",config=source+"-home.json",exports=source+"-exports";
        await tools.Emit(source);
        Directory.CreateDirectory(exports);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        Write(source,"lib/body.celem","implementation Integrated.Lib::ExternalBody for Integrated.Lib::Externalfn () -> int { body common \"external.csbody\"; body "+target+" \"chosen.csbody\"; }");
        Write(source,"lib/chosen.csbody","return 63;");
        Write(source,"start.csbody","""
            using var stream=System.Reflection.Assembly.GetEntryAssembly()!.GetManifestResourceStream("public-linkage.json")
                ?? System.IO.File.OpenRead(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json"));
            var data=System.Text.Json.Nodes.JsonNode.Parse(stream)!;
            foreach(var element in data["elements"]!.AsArray())
                if(element!["id"]!.ToString()=="Integrated.App::Anchorone")
                    Console.WriteLine("count="+element["typedData"]!["Count"]!["scalar"]!.GetValue<int>());
            """+"\n"+File.ReadAllText(Path.Combine(source,"start.csbody")));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new[]{new{id="layout",label="Layout",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,runtimeExportRoot=exports}}}));
        const string editor="editors.get('layout')",app="Confectory.App.dll";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=layout]').contentWindow.eval("+J(expression)+")";
        string Control(string id)=>"document.querySelector('#"+id+"')";
        string obj=Id("Anchorone"),body=Id("BonusBody"),flag=Page.State(obj,"$external-mod-inheritance"),code=Page.State(body,"body:common");
        string count=Page.State(obj,"Count");
        string? snapshot=null,sourceApproval=null;
        var paths=new List<string>();
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(Control("home-token"),host.Token);await p.Click(Control("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=layout]')");
            await p.Wait(editor+"?.ready&&!"+Control("runtime-export")+".disabled");
            await p.Fill(Control("run-target"),target);
            await p.Wait("!"+Control("export-layout-label")+".hidden&&"+Control("export-layout")+".value==='modular'");
            foreach(string id in new[]{obj,body})await p.Eval(Inside(Page.OpenAction(id)));
            await p.Wait(Inside(flag+"?.input.type==='checkbox'&&"+code+"?.saved.value==='return 2;'"));
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.Click(Inside(flag+".input"));await p.Click(Inside(flag+".save"));
            await p.Wait(Inside(flag+".saved.value===true&&!"+flag+".pending"));
            await p.Fill(Inside(count+".input"),"17");await p.Click(Inside(count+".save"));
            await p.Wait(Inside(count+".saved.value===17&&!"+count+".pending"));
            await p.Fill(Inside(code+".input"),"return 47;");await p.Click(Inside(code+".save"));
            await p.Wait(Inside(code+".saved.value==='return 47;'&&!"+code+".pending"));
            await p.Wait(editor+".info.revision===3");await p.Fill(Inside(code+".input"),"return 88;");
            if(host.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(")&&!warm.Contains(source+Path.DirectorySeparatorChar)&&!warm.Contains("confectory-approved-pack-cache-")&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),
                    "Save accessed compiler, project DLL, cache or original");
            }
            foreach(string extra in new[]{"resourceRevision:0,modsEnabled:true","resourceRevision:0,sourcePackage:true","functionBuild:true"})
            {
                var status=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({id:'layout',revision:3,target:'portable',execute:false,fixedApplication:true,"+extra+"})})).status)()");
                That(status.I()==400,"Mixed deployment request accepted");
            }
            foreach(int rev in new[]{3,4})
            {
            if(rev==4){
                await p.Fill(Inside(count+".input"),"18");await p.Click(Inside(count+".save"));
                await p.Wait(Inside(count+".saved.value===18&&!"+count+".pending"));
                await p.Wait(editor+".info.revision===4");
                snapshot=sourceApproval=null;
            }
            foreach(bool bake in new[]{false,true})
            {
                await p.Fill(Control("export-layout"),bake?"fixed":"modular");
                await p.Click(Control("runtime-export"));
                await p.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval'||j.state==='failed')",120);
                var prepared=(await p.Eval(editor+".jobs.filter(j=>j.state==='awaiting-approval'||j.state==='failed').map(({id,state,message})=>({id,state,message}))[0]"))!;
                string job=prepared["id"].S();
                if(prepared["state"].S()=="failed")
                    throw await DeltaFailure(host,job,target,bake,"snapshot",prepared["message"].S());
                var review=await host.Review(job);
                string path=review["exportPath"].S();
                snapshot??=review["snapshot"].S();
                sourceApproval??=review["authored"]!["sourceApproval"].S();
                That(review["revision"].I()==rev&&review["resourceRevision"].I()==0&&review["snapshot"].S()==snapshot&&
                    review["fixedApplication"]!.GetValue<bool>()==bake&&!review["modsEnabled"]!.GetValue<bool>()&&
                    review["target"].S()==target&&!Directory.Exists(path)&&host.Results==paths.Count,"Layout, approval or snapshot mismatch");
                await host.Command("approve "+job+" "+review["approval"].S());
                string state=editor+".jobs.find(j=>j.id==="+J(job)+")";
                await p.Wait("['completed','failed'].includes("+state+".state)",150);
                if((await p.Eval(state+".state")).S()!="completed")
                    throw await DeltaFailure(host,job,target,bake,"approved-export",(await p.Eval(state+".message")).S());
                paths.Add(path);
                That((await p.Eval(Inside(code+".dirty&&"+code+".input.value==='return 88;'")))!.GetValue<bool>()&&Frames(store).Count==rev,"Export mutated draft or journal");
            }
            }
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        JsonNode? expected=null;string? output=null;
        foreach(string path in paths)
        {
            int index=paths.IndexOf(path);
            bool bake=index%2==1;
            if(index==2){expected=null;output=null;}
            string root=path+"-relocated";Directory.Move(path,root);
            var receipt=Parse(File.ReadAllText(Path.Combine(root,"runtime-package.json")));
            That(receipt["artifactLayout"].S()==(bake?"dotnet-fixed-external-data-v2":"pack-assemblies-v2")&&
                receipt["revision"].I()==3+index/2&&!receipt["modsEnabled"]!.GetValue<bool>()&&!receipt["executed"]!.GetValue<bool>(),"Runtime package receipt");
            var dlls=Directory.GetFiles(root,"*.dll",SearchOption.AllDirectories).Select(Path.GetFileName).ToArray();
            That(bake?dlls.SequenceEqual(new[]{app}):dlls.Count(n=>n!.StartsWith("Pack_",StringComparison.Ordinal))>=2,"Physical DLL layout");
            var catalog=Parse(File.ReadAllText(Path.Combine(root,"public-linkage.json")));
            var elements=catalog["elements"]!.AsArray().ToDictionary(e=>e!["id"].S());
            That(!catalog["coreProvidesRuntimeModLoader"]!.GetValue<bool>()&&!catalog["modsEnabled"]!.GetValue<bool>()&&
                elements[obj]!["externalModInheritanceAllowed"]!.GetValue<bool>()&&!elements[Id("Anchortwo")]!["externalModInheritanceAllowed"]!.GetValue<bool>()&&
                catalog["implementations"]!.AsArray().Any(e=>e!["id"].S()=="Integrated.Lib::ExternalBody"&&e["bodySelection"].S()==target),"Object policy or target provider lost");
            using var pe=new PEReader(File.OpenRead(Path.Combine(root,app)));
            var metadata=pe.GetMetadataReader();
            That(!metadata.ManifestResources.Any(h=>metadata.GetString(metadata.GetManifestResource(h).Name)=="public-linkage.json"),
                "Fixed object catalog embedding or modular sidecar differs");
            var types=metadata.TypeDefinitions.Select(h=>metadata.GetTypeDefinition(h)).Select(t=>metadata.GetString(t.Namespace)+"."+metadata.GetString(t.Name)).ToHashSet();
            if(bake)That(metadata.AssemblyReferences.All(h=>metadata.GetString(metadata.GetAssemblyReference(h).Name).StartsWith("System.",StringComparison.Ordinal)),"Unexpected non-framework reference");
            foreach(string section in new[]{"functions","implementations","informationTypes"})
                if(catalog[section] is JsonArray rows)foreach(var row in rows)
                {
                    string assembly=row!["assembly"].S();
                    That(dlls.Contains(assembly)&&(assembly==app)==bake,"Catalog assembly absent or incorrect");
                    if(bake&&section!="informationTypes")That(types.Contains(row[section=="functions"?"interfaceType":"implementationType"].S()),"Catalog type absent from integrated assembly");
                    row["assembly"]=app;
                }
            expected??=catalog;
            That(JsonNode.DeepEquals(expected,catalog),"Logical linkage changed between layout choices");
            if(index>=2)
            {
                var operations=receipt["compilation"]!;
                That(operations["contracts"].I()+operations["packs"].I()+operations["links"].I()==0&&operations["reusedLinks"].I()==1,"Export relinked code for data edit");
                string previous=paths[index-2]+"-relocated";
                foreach(var file in dlls)
                    That(File.ReadAllBytes(Path.Combine(root,file!)).SequenceEqual(File.ReadAllBytes(Path.Combine(previous,file!))),"Changed executable "+file);
                var simultaneous=await Task.WhenAll(new[]{previous,root}.Select(dir=>tools.Command(tools.Dotnet,[Path.Combine(dir,app)],useTemp:true)));
                That(simultaneous[0].Code==0&&simultaneous[0].Out.Contains("count=17")&&simultaneous[1].Code==0&&simultaneous[1].Out.Contains("count=18"),"Revision isolation");
                string data=Path.Combine(root,"public-linkage.json");
                var bytes=File.ReadAllBytes(data);
                foreach(var wrong in new byte[]?[]{null,File.ReadAllBytes(Path.Combine(previous,"public-linkage.json")),[123,125]})
                {
                    if(wrong==null)File.Delete(data);else File.WriteAllBytes(data,wrong);
                    var invalid=await tools.Command(tools.Dotnet,[Path.Combine(root,app)],useTemp:true);
                    That(invalid.Code!=0&&!invalid.Out.Contains("count="),"Invalid data entered game code");
                }
                File.WriteAllBytes(data,bytes);
            }
            File.WriteAllText(Path.Combine(tools.Evidence,"split-"+index+".json"),J(receipt));
            var run=target=="linux"?await tools.Command(Path.Combine(root,"run"),[],useTemp:true):await tools.Command(tools.Dotnet,[Path.Combine(root,app)],useTemp:true);
            output??=run.Out;
            That(run.Code==0&&run.Out==output&&run.Out.Contains("count="+(17+index/2),StringComparison.Ordinal)&&run.Out.Contains("bonus=47; external=63",StringComparison.Ordinal),"Relocated output differs "+run.Out+run.Err);
            Console.WriteLine($"LAYOUT {receipt["artifactLayout"].S()} target={target} r{receipt["revision"].I()} DLLs={dlls.Length} {run.Out.Trim().ReplaceLineEndings(" ")}");
        }
        // Existing source approval must still match, even when exporting offline.
        string portable=Path.Combine(exports,"portable");
        await tools.Refuse("--export-local-runtime-fixed",store,"4","0",approval,"portable",new string('0',64),portable);
        That(!Directory.Exists(portable),"Unapproved fixed output published");
        var result=await tools.Probe("--export-local-runtime-fixed",store,"4","0",approval,"portable",sourceApproval!,portable);
        That(result["artifactLayout"].S()=="dotnet-fixed-application-v1"&&Directory.GetFiles(portable,"*.dll").Length==1,"Portable layout");
        File.Delete(Path.Combine(portable,"public-linkage.json"));
        var fallback=await tools.Command(tools.Dotnet,[Path.Combine(portable,app)],useTemp:true);
        That(fallback.Code==0&&fallback.Out.Contains("count=18")&&fallback.Out.Contains("bonus=47; external=30"),"Portable common provider or object differs");
        Same(source+"-offline",original);
        pass("Two confirmed data revisions, modular vs fixed desktop export, actual PE definitions and independent execution, target dependency and object policies preserved");
    }
}
