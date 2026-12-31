using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class FinalBuildSmoke
{
    public static void Run(string root, string targetManifest)
    {
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"), lib=Path.Combine(root,"lib"), workspace=Path.Combine(root,"work");
        Directory.CreateDirectory(app); Directory.CreateDirectory(lib);
        const string a="Final.App::", l="Final.Lib::";
        void Write(string dir,string file,string source)=>File.WriteAllText(Path.Combine(dir,file),source);
        Write(lib,"pack.cpack","pack Final.Lib version \"1\" { element Add function \"add.celem\"; element AddBody implementation \"add-body.celem\"; element Double function \"double.celem\"; element DoubleBody implementation \"double-body.celem\"; element Unused function \"unused.celem\"; element UnusedBody implementation \"unused-body.celem\"; }");
        Write(lib,"add.celem",$"function {l}Add (long n) -> long {{ provide {l}Add with {l}AddBody; }}");
        Write(lib,"add-body.celem",$"implementation {l}AddBody for {l}Add (long n) -> long {{ body common \"add.csbody\"; }}");
        Write(lib,"add.csbody","return n+1;");
        Write(lib,"double.celem",$"function {l}Double (long n) -> long {{ provide {l}Double with {l}DoubleBody; }}");
        Write(lib,"double-body.celem",$"implementation {l}DoubleBody for {l}Double (long n) -> long {{ body common \"double.csbody\"; }}");
        Write(lib,"double.csbody","return n*2;");
        Write(lib,"unused.celem",$"function {l}Unused () -> int {{ provide {l}Unused with {l}UnusedBody; }}");
        Write(lib,"unused-body.celem",$"implementation {l}UnusedBody for {l}Unused () -> int {{ body common \"missing.csbody\"; }}");
        string manifest=Path.Combine(app,"project.cproj");
        Write(app,"project.cproj","project Final.App version \"1\" { standalone true; entry Final.App::Main; registry Final.Lib \"../lib/pack.cpack\"; dependency Final.Lib version \"1\"; registry Confectory.Build.DotNet "+JsonSerializer.Serialize(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux; element Main function \"main.celem\"; element MainBody implementation \"main-body.celem\"; element Schema schema \"schema.celem\"; element Settings object \"settings.celem\"; always Final.App::Settings; }");
        Write(app,"main.celem",$"function {a}Main () -> int {{ provide {a}Main with {a}MainBody; }}");
        Write(app,"main-body.celem",$"implementation {a}MainBody for {a}Main () -> int {{ import {l}Add as Add (long) -> long; import {l}Double as Double (long) -> long; body common \"main.csbody\"; }}");
        Write(app,"main.csbody","Console.WriteLine(calls.Add.Invoke(3)+\",\"+calls.Double.Invoke(4)); return 0;");
        Write(app,"schema.celem",$"schema {a}Schema {{ field Count single general long; }}");
        Write(app,"settings.celem",$"object {a}Settings {{ use schema {a}Schema; data Count = 7; }}");
        var originals=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        using var ws=new LegacyWorkspace(manifest,workspace);
        TypedLegacyArtifact Incremental(string name,int expected)
        {
            var r=ws.CompileTyped(l+name,l+name+"Body","portable");
            Check(r.Success && r.CompilerInvocations==expected,"incremental "+name+" compiler="+expected);
            return r.Artifact!;
        }
        var add=Incremental("Add",1);
        var twice=Incremental("Double",1);
        Check(Incremental("Add",0).Id==add.Id,"incremental warm reuse");
        Check(!Directory.Exists(Path.Combine(app,".confectory")),"incremental compilation does not create final build state");
        string Revision()=>LegacyWorkspace.InspectSource(manifest).Revision;
        JsonObject Final(string label,int contracts,int packs,int? links,string target="portable",bool modsEnabled=false)
        {
            var sw=Stopwatch.StartNew();
            var report=modsEnabled ? LegacyFinalBuild.Build(manifest,target,Revision(),modsEnabled:true)
                : LegacyFinalBuild.Build(manifest,target,Revision());
            sw.Stop();
            var stats=report["statistics"]!;
            int Count(string operation)=>stats["targetInvocations"]?[operation]?.GetValue<int>()??0;
            int c=Count("compile-contract"),p=Count("compile-pack"),k=Count("link");
            Check(c==contracts && p==packs && (links is null || k==links),"final "+label+" contract/pack/link="+c+"/"+p+"/"+k+" elapsed ms="+sw.ElapsedMilliseconds);
            File.WriteAllText(Path.Combine(root,label+"-report.json"),report.ToJsonString(new JsonSerializerOptions{WriteIndented=true}));
            return report;
        }
        void Run(JsonObject report,string expected)
        {
            var command=report["run"]!.AsArray().Select(x=>x!.GetValue<string>()).ToArray();
            var result=Processes.Run(command);
            Check(result.ExitCode==0 && result.Stdout.Trim()==expected,"actual packaged entry "+expected);
        }
        string Output(JsonObject report)=>report["output"]!.GetValue<string>();
        JsonNode Catalog(JsonObject report)=>JsonNode.Parse(File.ReadAllText(report["publicCatalog"]!.GetValue<string>()))!;
        using (var draft=new LegacyWorkspace(manifest,Path.Combine(root,"overlay")))
        {
            using var draftValue=JsonDocument.Parse("99");
            var overlayRevision=draft.SaveScalar(a+"Settings","Count",draftValue.RootElement,draft.Inspect().Revision).Revision;
            try { LegacyFinalBuild.Build(manifest,"portable",overlayRevision); throw new Exception("Expected overlay refusal"); }
            catch(InvalidOperationException e) { Check(e.Message.Contains("Stale",StringComparison.Ordinal),"overlay revision cannot publish a final build"); }
        }
        try { LegacyFinalBuild.Build(manifest,"portable","stale"); throw new Exception("Expected stale revision refusal"); }
        catch(InvalidOperationException e) { Check(e.Message.Contains("Stale",StringComparison.Ordinal),"stale final Build refused before target dispatch"); }
        Check(!Directory.Exists(Path.Combine(app,".confectory","cache")),"stale request does not create compiler cache");
        using (var lease=new FileStream(Path.Combine(app,".confectory","source-transaction.lock"),FileMode.Open,FileAccess.ReadWrite,FileShare.None))
        {
            try { LegacyFinalBuild.Build(manifest,"portable",Revision()); throw new Exception("Expected lease refusal"); }
            catch(IOException) { Check(true,"competing source writer lease refused"); }
        }
        var cold=Final("cold",2,2,1); Run(cold,"4,8");
        var catalog=Catalog(cold);
        Check(catalog["abi"]!.GetValue<string>()==Generation.Abi && cold["artifactLayout"]!.GetValue<string>()==Builder.ArtifactLayout,"original ABI and physical layout");
        var functions=catalog["functions"]!.AsArray();
        var bodies=catalog["implementations"]!.AsArray();
        string Assembly(JsonArray rows,string id)=>rows.Single(x=>x!["id"]!.GetValue<string>()==id)!["assembly"]!.GetValue<string>();
        Check(Assembly(functions,l+"Add")==Assembly(functions,l+"Double") && Assembly(functions,l+"Add")!=Assembly(functions,a+"Main"),"two function contracts share owner pack DLL");
        Check(Assembly(bodies,l+"AddBody")==Assembly(bodies,l+"DoubleBody") && Assembly(bodies,l+"AddBody")!=Assembly(bodies,a+"MainBody"),"two implementations share owner pack DLL");
        var dlls=Directory.GetFiles(Output(cold),"*.dll",SearchOption.AllDirectories).Select(Path.GetFileName).ToArray();
        Check(dlls.Length==5 && dlls.Count(x=>x!.StartsWith("Contracts_",StringComparison.Ordinal))==2 &&
            dlls.Count(x=>x!.StartsWith("Pack_",StringComparison.Ordinal))==2 &&
            dlls.Count(x=>x=="Confectory.App.dll")==1 && dlls.All(x=>!x!.EndsWith(".ref.dll",StringComparison.Ordinal)),"physical final package contains two contract, two implementation and one app DLL");
        Check(bodies.All(x=>x!["id"]!.GetValue<string>()!=l+"UnusedBody"),"unselected missing body pruned");
        Check(catalog["coreProvidesRuntimeModLoader"]!.GetValue<bool>()==false,"existing mod-loader boundary retained");
        Check(originals.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"final build and Run leave source bytes unchanged");
        var warm=Final("warm",0,0,0); Run(warm,"4,8");
        var enabled=Final("mod-enabled",0,0,1,modsEnabled:true); Run(enabled,"4,8");
        var enabledCatalog=Catalog(enabled);
        Check(!catalog["modsEnabled"]!.GetValue<bool>() && enabledCatalog["modsEnabled"]!.GetValue<bool>() &&
            !enabledCatalog["coreProvidesRuntimeModLoader"]!.GetValue<bool>() &&
            !enabledCatalog["elements"]!.AsArray().Single(x=>x!["id"]!.GetValue<string>()==a+"Settings")!["externalModInheritanceAllowed"]!.GetValue<bool>(),
            "saved revision exposes build intent without enabling a loader or granting absent inheritance policy");
        Check(originals.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"both build modes preserve sources");
        Write(lib,"add.csbody","return n+2;");
        using var arg=JsonDocument.Parse("[3]");
        Check(ws.RunTyped(add.Id,arg.RootElement).Value.GetInt64()==4,"saved body edit does not change previously compiled incremental artifact");
        var revised=Incremental("Add",1);
        Check(ws.RunTyped(revised.Id,arg.RootElement).Value.GetInt64()==5 && Incremental("Double",0).Id==twice.Id,"only changed incremental function rebuilds");
        var body=Final("body",0,1,1); Run(body,"5,8"); Run(cold,"4,8");
        Check(body["statistics"]!["compiledPacks"]!.AsArray().Single()!.GetValue<string>()=="Final.Lib","only owning implementation pack recompiled");
        ws.Dispose();
        var beforeSave=Directory.GetFiles(Path.Combine(app,".confectory"),"*.dll",SearchOption.AllDirectories).ToDictionary(p=>p,p=>JsonData.HashBytes(File.ReadAllBytes(p)));
        using var data=JsonDocument.Parse("9");
        var save=DirectScalarSave.Save(manifest,a+"Settings","Count",data.RootElement,Revision());
        Check(save.Changed && Directory.GetFiles(Path.Combine(app,".confectory"),"*.dll",SearchOption.AllDirectories).Length==beforeSave.Count && beforeSave.All(p=>File.Exists(p.Key)&&JsonData.HashBytes(File.ReadAllBytes(p.Key))==p.Value),"ordinary direct Save leaves built DLL bytes unchanged");
        var dataBuild=Final("data",0,0,1); Run(dataBuild,"5,8");
        var settings=Catalog(dataBuild)["elements"]!.AsArray().Single(x=>x!["id"]!.GetValue<string>()==a+"Settings")!;
        Check(settings["typedData"]!["Count"]!["scalar"]!.GetValue<long>()==9,"explicit final catalog observes saved data");
        Write(lib,"add.celem",$"function {l}Add (long value) -> long {{ provide {l}Add with {l}AddBody; }}");
        var contract=Final("contract",1,2,1); Run(contract,"5,8");
        var linux=Final("linux",2,2,1,"linux"); Run(linux,"5,8");
        Write(lib,"add.csbody","return invalid;");
        string latest=Path.Combine(app,".confectory","outputs","portable","latest.json");
        byte[] prior=File.ReadAllBytes(latest);
        try { Final("invalid",0,0,null); throw new Exception("Expected compile failure"); }
        catch(BuildError e) { Check(e.Diagnostic.Code=="TARGET_FAILURE","legacy compiler rejects invalid body"); }
        Check(File.ReadAllBytes(latest).SequenceEqual(prior),"failed final build retains latest successful report");
        Run(contract,"5,8"); Run(cold,"4,8");
        Console.WriteLine("PASS explicit legacy final pack Build and incremental boundary");
    }
    private static void Check(bool value,string label) { if(!value) throw new Exception(label); Console.WriteLine("PASS "+label); }
}
