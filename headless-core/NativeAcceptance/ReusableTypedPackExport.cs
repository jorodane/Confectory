using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusableTypedPackExport()
    {
        const string ns="Integrated.Values",n=ns+"::",model="Confectory.ObjectModel",owner=n+"Monster",
            graph=n+"EvaluateBody",editedGraph="Integrated.Lib::ManagedgraphBody",runtime="Confectory.RuntimeBase";
        string author=Path.Combine(tools.Root,"reusable-typed-author"),store=author+"-store",
            package=author+"-export",consumer=author+"-consumer";
        void Copy(string from,string to)
        {
            foreach(string file in Directory.EnumerateFiles(from,"*",SearchOption.AllDirectories))
            {string path=Path.Combine(to,Path.GetRelativePath(from,file));Directory.CreateDirectory(Path.GetDirectoryName(path)!);HostTools.WriteFixture(path,File.ReadAllBytes(file));}
        }
        await tools.Emit(author);
        Copy(Path.Combine(tools.Repo,"packs","runtime-base"),Path.Combine(author,"runtime-base"));
        await tools.Emit(Path.Combine(author,"typed"),"--emit-overlay-native-property-value-migration-fixture");
        Write(author,"typed/pack.cpack",$$"""
            pack {{ns}} version "1" {
              dependency {{model}} version "0.1.0"; dependency {{runtime}} version "0.1.0";
              element InfoBase schema "info-base.celem"; element Info schema "info.celem"; element Twin schema "twin.celem";
              element Mood enum "mood.celem"; element Vitals schema "vitals.celem";
              element Monster object "monster.celem"; element Other object "other.celem";
              element Evaluate function "evaluate.celem"; element EvaluateBody implementation "evaluate-body.celem";
              element ReadValue function "read-value.celem"; element ReadValueBody implementation "read-value-body.celem";
              element Shared function "shared.celem"; element SharedBody implementation "shared-body.celem"; element SharedChild implementation "shared-child.celem";
              element Rules module "rules.celem"; element RuleSchema schema "rule-schema.celem"; element RuleOwner object "rule-owner.celem";
              element Slot function "slot.celem"; element SlotBody implementation "slot-body.celem";
            }
            """);
        Write(author,"typed/read-value.celem",$"function {n}ReadValue (string objectId, string field) -> long {{ provide {n}ReadValue with {n}ReadValueBody; }}");
        Write(author,"typed/read-value-body.celem",$"implementation {n}ReadValueBody for {n}ReadValue (string objectId, string field) -> long {{ import {runtime}::ReadDeclaredLong as Read (string,string) -> long; body common \"read-value.csbody\"; }}");
        Write(author,"typed/read-value.csbody","return calls.Read.Invoke(objectId,field);");
        Write(author,"typed/shared.celem",$"function {n}Shared () -> int {{ provide {n}Shared with {n}SharedChild; }}");
        Write(author,"typed/shared-body.celem",$"implementation {n}SharedBody for {n}Shared () -> int {{ body common \"shared.csbody\"; }}");
        Write(author,"typed/shared.csbody","return 73;");
        Write(author,"typed/shared-child.celem",$"implementation {n}SharedChild for {n}Shared () -> int extends {n}SharedBody {{ }}");
        Write(author,"typed/rules.celem",$"module {n}Rules {{ require {n}Slot (int) -> int; default {n}Slot with {n}SlotBody; }}");
        Write(author,"typed/rule-schema.celem",$"schema {n}RuleSchema {{ field Count single general int; field Peer single reference {n}Vitals; }}");
        Write(author,"typed/rule-owner.celem",$"object {n}RuleOwner {{ use schema {n}RuleSchema; module {n}Rules; data Count=5; data Peer={owner}; }}");
        Write(author,"typed/slot.celem",$"function {n}Slot (int input) -> int {{ }}");
        Write(author,"typed/slot-body.celem",$"implementation {n}SlotBody for {n}Slot (int input) -> int {{ body common \"slot.csbody\"; }}");
        Write(author,"typed/slot.csbody","return input+3;");
        Append(author,"project.cproj",$"registry {runtime} \"runtime-base/pack.cpack\"; dependency {runtime} version \"0.1.0\";");
        Append(author,"project.cproj",$"registry {ns} \"typed/pack.cpack\"; dependency {ns} version \"1\"; registry {model} \"typed/model/pack.cpack\"; dependency {model} version \"0.1.0\"; always {owner};");
        // The same package includes an explicitly managed, independently
        // editable common Blueprint from another actual dependency.
        await tools.Emit(Path.Combine(author,"lib"),"--emit-overlay-managed-blueprint-fixture");
        Append(author,"lib/pack.cpack","element Managedgraph function \"graph/pair.celem\"; element ManagedgraphBody implementation \"graph/pair-body.celem\";");
        Append(author,"typed/pack.cpack","dependency Integrated.Lib version \"1\";");
        var original=Snapshot(author);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib,Integrated.Values","--managed-authoring"];
        var(digest,_)=await tools.Inspect(author,store,scope);
        await using(var server=await tools.Server(author,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(var page in new[]{p,q})foreach(string id in new[]{owner,graph,editedGraph})await page.Open(id);
            await p.Wait(Page.State(graph,"$graph")+".input.disabled");
            That((await p.Eval("![...windows.get("+J(graph)+").fields.keys()].some(k=>k.startsWith('node:')||k.startsWith('$property-'))"))!.GetValue<bool>(),"External property graph exposed editable controls");
            await p.Save(owner,"health","1001",1001);await q.Confirm(owner,"health",1001);
            await q.Save(editedGraph,"node:before","return 57;","return 57;");await p.Confirm(editedGraph,"node:before","return 57;");
            // Keep a newer private draft out of the package.
            await p.Input(owner,"health","9999");
            That(Frames(store).Count==2,"Unexpected confirmed reusable revisions");Same(author,original);
        }
        int revision=Frames(store).Count;
        string approval=(await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest))["sourceApproval"].S();
        Directory.Move(author,author+"-offline");
        var stored=Snapshot(store);
        await tools.Refuse("--export-reusable-native-pack",store,revision.ToString(),digest,"-",ns,package);
        var exported=await tools.Probe("--export-reusable-native-pack",store,revision.ToString(),digest,approval,ns,package);
        string receiptDigest=exported["digest"].S();byte[] receiptBytes=File.ReadAllBytes(Path.Combine(package,"reusable-pack.json"));
        That(Convert.ToHexString(SHA256.HashData(receiptBytes)).ToLowerInvariant()==receiptDigest,"Exact receipt digest");
        var receipt=Parse(Encoding.UTF8.GetString(receiptBytes));
        That(receipt["packs"]!.AsArray().Select(row=>row!["namespace"].S()).Order().SequenceEqual(new[]{ns,"Integrated.Lib"}.Order()),"Typed export closure");
        var native=receipt["requiredNative"]!.AsArray();
        That(native.Select(row=>row!["namespace"].S()).SequenceEqual(new[]{model,runtime}),"Exact native requirements");
        foreach(var requirement in native)
        {
            string name=requirement!["namespace"].S();
            That(requirement["version"].S()=="0.1.0"&&!Directory.Exists(Path.Combine(package,"packs",name)),"Native pack should be a requirement, not copied or installed");
            foreach(var file in requirement["files"]!.AsArray())
            {
                byte[] bytes=File.ReadAllBytes(Path.Combine(author+"-offline",name==model?"typed/model":"runtime-base",file!["path"].S()));
                That(bytes.Length==file["size"].I()&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==file["hash"].S(),"Independent native requirement hash");
            }
        }
        foreach(var part in receipt["packs"]!.AsArray())foreach(var file in part!["files"]!.AsArray())
        {
            byte[] bytes=File.ReadAllBytes(Path.Combine(package,file!["path"].S()));
            That(bytes.Length==file["size"].I()&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==file["hash"].S(),"Source hash mismatch");
        }
        string lib=Path.Combine(package,"packs",ns);
        That(File.ReadAllText(Path.Combine(lib,"monster.celem")).Contains("data health = 1001",StringComparison.Ordinal)&&
            !File.ReadAllText(Path.Combine(lib,"monster.celem")).Contains("9999",StringComparison.Ordinal)&&
            File.ReadAllBytes(Path.Combine(lib,"graph.json")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(author+"-offline","typed","graph.json"))),
            "Confirmed data or original property graph changed");
        That(Directory.EnumerateFiles(package,"*",SearchOption.AllDirectories).All(path=>!path.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)&&!path.EndsWith(".cproj",StringComparison.OrdinalIgnoreCase))&&
            !exported["compiled"]!.GetValue<bool>()&&!exported["executed"]!.GetValue<bool>(),"Source-only export compiled or included tool");
        var packageBefore=Snapshot(package);
        Same(store,stored);Same(author+"-offline",original);
        // Consumer is a fresh independent native project, which explicitly
        // registers copied managed packs and a separately selected native
        // ObjectModel source. The verifier binds their exact captured bytes.
        await tools.Emit(consumer);
        Copy(Path.Combine(package,"packs"),Path.Combine(consumer,"registered"));
        Copy(Path.Combine(author+"-offline","typed","model"),Path.Combine(consumer,"native-model"));
        Copy(Path.Combine(author+"-offline","runtime-base"),Path.Combine(consumer,"native-runtime"));
        Append(consumer,"project.cproj",$"registry {runtime} \"native-runtime/pack.cpack\"; dependency {runtime} version \"0.1.0\"; element LongSchema schema \"long-schema.celem\"; element LongValue object \"long-value.celem\"; always {Id("LongValue")};");
        Write(consumer,"long-schema.celem",$"schema {Id("LongSchema")} {{ field Count single general long; }}");
        Write(consumer,"long-value.celem",$"object {Id("LongValue")} {{ use schema {Id("LongSchema")}; data Count=123; }}");
        Write(consumer,"project.cproj",File.ReadAllText(Path.Combine(consumer,"project.cproj")).Replace("lib/pack.cpack","registered/Integrated.Lib/pack.cpack",StringComparison.Ordinal));
        Append(consumer,"project.cproj",$"registry {ns} \"registered/{ns}/pack.cpack\"; dependency {ns} version \"1\"; registry {model} \"native-model/pack.cpack\"; dependency {model} version \"0.1.0\"; always {owner};");
        var builtHelper=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
        That(builtHelper.Code==0,"Descriptor helper failed");
        string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
        var described=await tools.Command(tools.Dotnet,[legacy,"describe-property-contract",Path.Combine(consumer,"project.cproj"),owner],useTemp:true);
        That(described.Code==0,"Native consumer property descriptor failed: "+described.Err);
        string descriptor=described.Out.Trim();var fields=Parse(descriptor)["fields"]!.AsArray().ToDictionary(row=>row!["name"].S());
        string info=fields["detail"]!["clrType"].S(),kind=fields["mood"]!["clrType"].S();
        // Use the canonical imported public signature's generated twin type.
        string function=File.ReadAllText(Path.Combine(lib,"evaluate.celem"));
        string args=function[(function.IndexOf('(')+1)..function.IndexOf(')')];
        string twin=args.Split(',')[^1].Trim().Split(' ')[0];
        string member=fields["mood"]!["nativeEnum"]!["members"]!.AsArray().Single(row=>row!["id"].S()=="done")!["clrMember"].S();
        string F(string name)=>J(fields[name]!["id"].S());string H(string name)=>J(fields[name]!["hash"].S());
        Append(consumer,"start-body.celem",$"import {n}Evaluate as Typed (object,int[],{info},{info}[],{twin}) -> int; import {model}::Create as Create (string,string[],object[]) -> object; import {model}::Read as Read (object,string,string,string) -> object; import Integrated.Lib::Managedgraph as Managedgraph () -> int; import {n}ReadValue as ReadValue (string,string) -> long; import {n}Shared as Shared () -> int; import {n}Slot as Rule (int) -> int in {n}RuleOwner;");
        Write(consumer,"start.csbody",$$"""
            object x=calls.Create.Invoke({{J(descriptor)}},new[]{ {{F("health")}},{{F("samples")}},{{F("detail")}},{{F("details")}},{{F("mood")}} },new object[]{10,new int[]{1},new {{info}}{n=3},new {{info}}[]{new {{info}}{n=4} },{{kind}}.{{member}} });
            Console.WriteLine("typed="+calls.Typed.Invoke(x,new int[]{12},new {{info}}{n=7},new {{info}}[]{new {{info}}{n=11} },default));
            Console.WriteLine("detail="+(({{info}})calls.Read.Invoke(x,{{J(owner)}},{{F("detail")}},{{H("detail")}})).n);
            Console.WriteLine("kind="+(int)({{kind}})calls.Read.Invoke(x,{{J(owner)}},{{F("mood")}},{{H("mood")}}));
            Console.WriteLine("graph="+calls.Managedgraph.Invoke());
            Console.WriteLine("inherited="+calls.Shared.Invoke());
            Console.WriteLine("module="+calls.Rule.Invoke(5));
            Console.WriteLine("native="+calls.ReadValue.Invoke({{J(Id("LongValue"))}},"Count")); return 0;
            """);
        string consumerStore=consumer+"-store";var consumerBefore=Snapshot(consumer);
        var(consumerDigest,_)=await tools.Inspect(consumer,consumerStore);
        await using(var server=await tools.Server(consumer,consumerStore,consumerDigest))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Confirm(owner,"health",1001);
            await p.Open(graph);await p.Wait(Page.State(graph,"$graph")+".input.disabled");
        }
        var consumerState=Snapshot(consumerStore);
        await tools.Refuse("--verify-reusable-native-registration",consumerStore,consumerDigest,package,new string('0',64));
        var verification=await tools.Probe("--verify-reusable-native-registration",consumerStore,consumerDigest,package,receiptDigest);
        That(verification["verified"]!.GetValue<bool>()&&!verification["compiled"]!.GetValue<bool>()&&!verification["executed"]!.GetValue<bool>(),"Exact independent registration verification");
        Same(consumerStore,consumerState);
        string packageFile=Path.Combine(lib,"monster.celem");byte[] exactPackage=File.ReadAllBytes(packageFile);
        HostTools.WriteFixture(packageFile,Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(exactPackage)+"\n// changed archive\n"));
        await tools.Refuse("--verify-reusable-native-registration",consumerStore,consumerDigest,package,receiptDigest);
        HostTools.WriteFixture(packageFile,exactPackage);Same(package,packageBefore);
        var run=await Build(consumerStore,0,consumerDigest,"portable");
        try
        {
            string stdout=run["stdout"].S();
            That(stdout.Contains("typed=10",StringComparison.Ordinal)&&stdout.Contains("detail=7",StringComparison.Ordinal)&&stdout.Contains("kind=23",StringComparison.Ordinal)&&stdout.Contains("graph=57",StringComparison.Ordinal)&&stdout.Contains("inherited=73",StringComparison.Ordinal)&&stdout.Contains("native=123",StringComparison.Ordinal)&&stdout.Contains("module=8",StringComparison.Ordinal),"Independent typed pack execution differs: "+stdout);
            var catalog=Parse(File.ReadAllText(run["report"]!["publicCatalog"].S()))["elements"]!.AsArray();
            That(catalog.Single(row=>row!["id"].S()==n+"RuleOwner")!["typedData"]!["Peer"]!["reference"].S()==owner,"Exported native reference identity differs");
        }
        finally{DeleteBuild(run,tools.BuildTemp);}
        Same(consumer,consumerBefore);Same(package,packageBefore);Same(author+"-offline",original);
        // Same-version modified registered source is not the exported pack.
        Write(consumer,"registered/Integrated.Lib/body.celem",File.ReadAllText(Path.Combine(consumer,"registered/Integrated.Lib/body.celem"))+"\n// different source\n");
        string changedStore=consumer+"-changed-store";
        var(changedDigest,_)=await tools.Inspect(consumer,changedStore);
        await using(var server=await tools.Server(consumer,changedStore,changedDigest)){}
        await tools.Refuse("--verify-reusable-native-registration",changedStore,changedDigest,package,receiptDigest);
        // Even an unchanged manifest/version cannot substitute a native pack.
        Write(consumer,"registered/Integrated.Lib/body.celem",File.ReadAllText(Path.Combine(package,"packs/Integrated.Lib/body.celem")));
        Write(consumer,"native-runtime/ReadDeclaredLong.csbody",File.ReadAllText(Path.Combine(consumer,"native-runtime/ReadDeclaredLong.csbody"))+"\n// altered native source\n");
        string nativeChanged=consumer+"-native-changed-store";
        var(nativeChangedDigest,_)=await tools.Inspect(consumer,nativeChanged);
        await using(var server=await tools.Server(consumer,nativeChanged,nativeChangedDigest)){}
        await tools.Refuse("--verify-reusable-native-registration",nativeChanged,nativeChangedDigest,package,receiptDigest);
        Write(consumer,"native-model/Read.csbody",File.ReadAllText(Path.Combine(consumer,"native-model/Read.csbody"))+"\n// altered native source\n");
        await tools.Refuse("--inspect-overlay-reconstruction",consumer,Path.Combine(consumer,"project.cproj"),consumer+"-bad-model-store","--integrated");
        That(!Directory.Exists(consumer+"-bad-model-store"),"Altered ObjectModel admitted");
        pass("native reusable compound/Kind/Module/reference/inherited Information and implementation/property Blueprint source closure, confirmed managed graph/data, exact native ObjectModel and RuntimeBase requirements, fresh registered consumer proof and actual independent Build/Run, stale and altered source refusal, no export compile or original writes");
    }
}
