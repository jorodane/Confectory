using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ImportedManagedContracts()
    {
        string source=Path.Combine(tools.Root,"imported-managed-contracts"),store=source+"-store",anchor=Id("Anchorone");
        const string ns="Integrated.Lib",kind=ns+"::Mood",module=ns+"::Existingrules",slot=ns+"::Ruleslot",a=ns+"::Rulebodya",b=ns+"::Rulebodyb",owner=ns+"::External";
        await tools.Emit(source);
        string members=J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}}),
            edited=J(new[]{new{id="done",name="Completed"},new{id="ready",name="Ready now"}}),
            peer=J(new[]{new{id="ready",name="Available"},new{id="done",name="Done"}}),
            numbers=J(new Dictionary<string,int>{{"ready",12},{"done",23}}),
            originalKind=$"enum {kind} {{\n  // Keep exact original metadata and formatting.\n  value editorEnumProfile = \"nominal-members-native-v2\";\n  value editorEnumValues = {J(members)};\n  value editorEnumNumbers = {J(numbers)};\n}}\n",
            originalModule=$"module {module} {{\n  // Preserve the existing contract.\n  require {slot} (int) -> int;\n  default {slot} with {a};\n}}\n";
        Append(source,"lib/pack.cpack","element Mood enum \"mood.celem\"; element Existingrules module \"rules.celem\"; element Ruleslot function \"rule-slot.celem\"; element Rulebodya implementation \"rule-a.celem\"; element Rulebodyb implementation \"rule-b.celem\";");
        Write(source,"lib/mood.celem",originalKind);Write(source,"lib/rules.celem",originalModule);
        Write(source,"lib/rule-slot.celem",$"function {slot} (int input) -> int {{ }}");
        Write(source,"lib/rule-a.celem",$"implementation {a} for {slot} (int input) -> int {{ body common \"rule-a.csbody\"; }}");
        Write(source,"lib/rule-b.celem",$"implementation {b} for {slot} (int input) -> int {{ body common \"rule-b.csbody\"; }}");
        Write(source,"lib/rule-a.csbody","return input + 2;");Write(source,"lib/rule-b.csbody","return input + 3;");
        Append(source,"lib/object.celem",$"module {module};");
        Append(source,"other-schema.celem",$"field Mood single enum {kind};");Append(source,"other.celem","data Mood = \"ready\";");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string provider="$module-default:"+slot;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{kind,module,anchor,Id("Other"),owner})await page.Open(id);
            await p.Confirm(kind,"$kind-members",members);await p.Confirm(module,provider,a);
            var before=Parse((await p.Eval(Page.State(kind,"$definition")+".input.value")).S())["contract"]!;
            string shape=before["shapeHash"].S();
            await Monitor(p);await Monitor(q);
            await p.Input(kind,"$kind-members",edited);await q.Input(kind,"$kind-members",peer);
            await Rebut(p,q,kind,"$kind-members",kind,"$kind-members",store);
            await q.Button(kind,"$kind-members","초안 취소");await p.Button(kind,"$kind-members");await r.Confirm(kind,"$kind-members",edited);
            await r.Wait("JSON.parse("+Page.State(kind,"$definition")+".input.value).contract.members.some(m=>m.name==='Completed')");
            var after=Parse((await r.Eval(Page.State(kind,"$definition")+".input.value")).S())["contract"]!;
            That(after["shapeHash"].S()==shape&&after["members"]!.AsArray().Single(row=>row!["id"].S()=="ready")!["value"].I()==12&&
                after["members"]!.AsArray().Single(row=>row!["id"].S()=="done")!["value"].I()==23,"Captured enum identity changed");
            await p.Input(kind,"$kind-members",peer);
            await RejectSubmit(p,kind,"$kind-members",J(new[]{new{id="ready",name="Ready"},new{id="done",name="Done"},new{id="new",name="New"}}),store,"Invalid field value");
            await p.Button(kind,"$kind-members","초안 취소");
            await q.Save(module,provider,b,b);await p.Confirm(module,provider,b);
            await ProposeRefusal(p,module,"$module-requirements",0,403);
            await ProposeRefusal(p,kind,"$semantic-presence",0,403);
            That(await Api(limited,"/api/read",new{id=kind})==403,"Restricted reader received captured Kind");
            await p.Confirm(Id("Other"),"Mood","ready");
            await p.Save(owner,"Count","25",25);await q.Confirm(owner,"Count",25);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                    !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Captured contract Save accessed source/compiler");
            }
        }
        int revision=Frames(store).Count;That(revision==3,"Only confirmed captured changes expected");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"reader");
            await p.Open(kind);await p.Open(module);await p.Open(owner);
            await p.Confirm(kind,"$kind-members",edited);await p.Confirm(module,provider,b);await p.Confirm(owner,"Count",25);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(output,"lib","mood.celem"))==originalKind.Replace(J(members),J(edited),StringComparison.Ordinal),"Captured Kind source changed outside exact literal");
            That(File.ReadAllText(Path.Combine(output,"lib","rules.celem"))==originalModule.Replace(a,b,StringComparison.Ordinal),"Captured module source changed outside exact default token");
            var build=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(build.Code==0,"Native module harness build");
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            string workspace=Path.Combine(tools.Root,"imported-module-execution");
            var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(output,"project.cproj"),workspace,owner,module,"portable"],useTemp:true);
            That(compiled.Code==0,"Native captured module compile: "+compiled.Err+" "+compiled.Out);
            var closure=Parse(compiled.Out)["Closure"]!;
            That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==slot&&row["Implementation"].S()==b),"Captured owner runtime binding changed incorrectly");
            var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(output,"project.cproj"),workspace,closure["Id"].S(),slot,"[5]"],useTemp:true);
            That(run.Code==0&&Parse(run.Out)["Value"].I()==8,"Actual captured module dispatch differs");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("captured managed Kind exact shape/labels and Module default provider migration with existing consumer, target-only conflict, stale/ABI refusal, source-offline replay, native Build/Run and exact original byte preservation");
    }
}
