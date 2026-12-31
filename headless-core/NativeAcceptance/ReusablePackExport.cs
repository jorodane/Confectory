using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusablePackExport()
    {
        string source=Path.Combine(tools.Root,"reusable-author"),store=source+"-store",destination=source+"-export",consumer=source+"-consumer";
        const string ns="Integrated.Lib",dependency="Support.Lib",body=ns+"::ExternalBody",graph=ns+"::ManagedgraphBody";
        await tools.Emit(source);
        foreach(var (owner,dir,value) in new[]{(dependency,"support",40),("Unrelated.Lib","unrelated",5)})
        {
            Directory.CreateDirectory(Path.Combine(source,dir));
            Append(source,"project.cproj",$"registry {owner} \"{dir}/pack.cpack\"; dependency {owner} version \"1\";");
            Write(source,dir+"/pack.cpack",$"pack {owner} version \"1\" {{ element Calc function \"calc.celem\"; element Calcbody implementation \"calcbody.celem\"; }}");
            Write(source,dir+"/calc.celem",$"function {owner}::Calc () -> int {{ provide {owner}::Calc with {owner}::Calcbody; }}");
            Write(source,dir+"/calcbody.celem",$"implementation {owner}::Calcbody for {owner}::Calc () -> int {{ body common \"calc.csbody\"; }}");
            Write(source,dir+"/calc.csbody",$"return {value};");
        }
        Append(source,"lib/pack.cpack",$"dependency {dependency} version \"1\";");
        Append(source,"lib/body.celem",$"import {dependency}::Calc as Calc () -> int;");
        Write(source,"lib/external.csbody","return calls.Calc.Invoke();");
        await tools.Emit(Path.Combine(source,"lib"),"--emit-overlay-managed-blueprint-fixture");
        Append(source,"lib/pack.cpack","element Managedgraph function \"graph/pair.celem\"; element ManagedgraphBody implementation \"graph/pair-body.celem\";");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string anchor=Id("Anchorone");
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(var page in new[]{p,q})foreach(string id in new[]{body,graph,anchor,ns+"::External"})await page.Open(id);
            await p.Save(body,"body:common","return calls.Calc.Invoke()+2;","return calls.Calc.Invoke()+2;");await q.Confirm(body,"body:common","return calls.Calc.Invoke()+2;");
            await q.Save(graph,"node:before","return 57;","return 57;");await p.Confirm(graph,"node:before","return 57;");
            await p.Save(ns+"::External","Count","31",31);await q.Confirm(ns+"::External","Count",31);
            await DraftSemantic(p,anchor,"concept","Exported","Reusable declaration");
            await p.Fill(Page.Field(anchor,"semantic:new")+".querySelector('[data-part=semantic-pack]')",ns);await p.Button(anchor,"semantic:new");
            await p.Wait(Listed(ns+"::Exported"));
            Same(source,original);
        }
        int revision=Frames(store).Count;
        string approval=(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest))["sourceApproval"].S();
        var baseline=Snapshot(store);
        Directory.Move(source,source+"-offline");
        await tools.Refuse("--export-reusable-native-pack",store,revision.ToString(),digest,"-",ns,destination);
        await tools.Refuse("--export-reusable-native-pack",store,revision.ToString(),digest,approval,"Unrelated.Lib",destination);
        await tools.Refuse("--export-reusable-native-pack",store,(revision-1).ToString(),digest,approval,ns,destination);
        That(!Directory.Exists(destination),"Rejected export published partial directory");
        var receipt=await tools.Probe("--export-reusable-native-pack",store,revision.ToString(),digest,approval,ns,destination);
        That(receipt["compiled"]!.GetValue<bool>()==false&&receipt["executed"]!.GetValue<bool>()==false&&receipt["revision"].I()==revision,"Source export compiled/executed or wrong revision");
        byte[] receiptBytes=File.ReadAllBytes(Path.Combine(destination,"reusable-pack.json"));
        That(Convert.ToHexString(SHA256.HashData(receiptBytes)).ToLowerInvariant()==receipt["digest"].S(),"Exact export receipt digest differs");
        var exported=Parse(System.Text.Encoding.UTF8.GetString(receiptBytes));
        That(exported["packs"]!.AsArray().Select(row=>row!["namespace"].S()).Order().SequenceEqual(new[]{ns,dependency}.Order()),"Reusable pack closure includes wrong namespace");
        foreach(var row in exported["packs"]!.AsArray())
            foreach(var file in row!["files"]!.AsArray())
            {
                byte[] bytes=File.ReadAllBytes(Path.Combine(destination,file!["path"].S()));
                That(bytes.Length==file["size"].I()&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==file["hash"].S(),"Reusable native file digest differs");
            }
        That(Directory.EnumerateFiles(destination,"*",SearchOption.AllDirectories).All(path=>!path.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith(".cproj",StringComparison.OrdinalIgnoreCase)&&!path.Contains("Unrelated.Lib",StringComparison.Ordinal)),"Reusable pack contains unrelated project/tool");
        string lib=Path.Combine(destination,"packs",ns);
        That(File.ReadAllText(Path.Combine(lib,"external.csbody")).Contains("+2;",StringComparison.Ordinal)&&
            File.ReadAllText(Path.Combine(lib,"object.celem")).Contains("data Count = 31",StringComparison.Ordinal)&&
            File.Exists(Path.Combine(lib,"overlay-declaration-Exported.celem")),"Confirmed managed source/data absent");
        await tools.Refuse("--export-reusable-native-pack",store,revision.ToString(),digest,approval,ns,destination);Same(store,baseline);Same(source+"-offline",original);
        var exportedBytes=Snapshot(destination);
        // Independent native-format project; register the exact exported
        // pack manifests rather than the previous fixture source.
        await tools.Emit(consumer);
        string project=Path.Combine(consumer,"project.cproj");
        Write(consumer,"project.cproj",File.ReadAllText(project).Replace("lib/pack.cpack","reusable/packs/Integrated.Lib/pack.cpack",StringComparison.Ordinal));
        Append(consumer,"project.cproj",$"registry {dependency} \"reusable/packs/{dependency}/pack.cpack\";");
        Append(consumer,"start-body.celem",$"import {ns}::Managedgraph as Managedgraph () -> int;");
        Write(consumer,"start.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var e in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(e.GetProperty("id").GetString()=="Integrated.Lib::External")
                    Console.WriteLine("data="+e.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32());
            Console.WriteLine("external="+calls.Externalfn.Invoke()); Console.WriteLine("graph="+calls.Managedgraph.Invoke()); return 0;
            """);
        foreach(string file in Directory.EnumerateFiles(destination,"*",SearchOption.AllDirectories))
        {
            string relative=Path.GetRelativePath(destination,file);
            if(relative=="reusable-pack.json")continue;
            string path=Path.Combine(consumer,"reusable",relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);File.Copy(file,path);
        }
        string consumerStore=consumer+"-store";var consumerBefore=Snapshot(consumer);
        var(consumerDigest,_)=await tools.Inspect(consumer,consumerStore);
        await using(var server=await tools.Server(consumer,consumerStore,consumerDigest))
        {
            await using var page=await Login(server,"reader");await page.Open(ns+"::External");await page.Confirm(ns+"::External","Count",31);
        }
        var registration=await tools.Probe("--verify-reusable-native-registration",consumerStore,consumerDigest,destination,receipt["digest"].S());
        That(registration["verified"]!.GetValue<bool>(),"Original reusable receipt registration compatibility");
        var built=await Build(consumerStore,0,consumerDigest,"portable");
        try
        {
            string stdout=built["stdout"].S();
            That(stdout.Contains("external=42",StringComparison.Ordinal)&&stdout.Contains("graph=57",StringComparison.Ordinal)&&stdout.Contains("data=31",StringComparison.Ordinal),"Independent native pack execution differs: "+stdout);
            Same(consumer,consumerBefore);Same(destination,exportedBytes);Same(source+"-offline",original);
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        pass("explicit reusable managed native pack source export at exact confirmed revision, dependency closure and file hashes, no compiler/execute, stale/unauthorized/overwrite refusal, independent native project re-registration Build/Run of C# Blueprint and confirmed data");
    }
}
