using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class ModuleSmoke
{
    public static void Run(string root)
    {
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"), lib=Path.Combine(root,"lib"), work=Path.Combine(root,"work");
        Directory.CreateDirectory(app); Directory.CreateDirectory(lib);
        const string l="Mod.Lib::", a="Mod.App::", adjust=l+"Adjust", other=l+"Other", rules=l+"Rules";
        string payload=InformationStructs.Type(l+"Payload"), kind=InformationStructs.Type(l+"Mood");
        string named=$"({payload} item, {kind} mood) -> {payload}", unnamed=$"({payload}, {kind}) -> {payload}";
        var libRows=new List<string>(); var appRows=new List<string>();
        void Add(string dir,List<string> rows,string name,string type,string source)
        {
            rows.Add($"element {name} {type} \"{name}.celem\";");
            File.WriteAllText(Path.Combine(dir,name+".celem"),source);
        }
        void L(string name,string type,string source)=>Add(lib,libRows,name,type,source);
        void A(string name,string type,string source)=>Add(app,appRows,name,type,source);
        void Body(string name,string source)=>File.WriteAllText(Path.Combine(lib,name+".csbody"),source);
        L("Payload","schema",$"schema {l}Payload {{ field Count single general long; field Text single general string; }}");
        L("Mood","enum",$"enum {l}Mood {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues="+JsonSerializer.Serialize("[{\"id\":\"ready\",\"name\":\"Ready\"}]")+"; value editorEnumNumbers="+JsonSerializer.Serialize("{\"ready\":12}")+"; }");
        L("Adjust","function",$"function {adjust} {named} {{ }}");
        L("Other","function",$"function {other} (int n) -> int {{ provide {other} with {l}OtherBody; }}");
        L("Missing","function",$"function {l}Missing () -> int {{ }}");
        L("Rules","module",$"module {rules} {{ require {adjust} {unnamed}; default {adjust} with {l}DefaultBody; require {other} (int) -> int; default {other} with {l}UnusedBody; }}");
        L("Conflict","module",$"module {l}Conflict {{ require {adjust} {unnamed}; default {adjust} with {l}OverrideBody; }}");
        L("MissingRules","module",$"module {l}MissingRules {{ require {l}Missing () -> int; }}");
        L("DefaultBody","implementation",$"implementation {l}DefaultBody for {adjust} {named} {{ import {other} as Other (int) -> int; body common \"default.csbody\"; }}");
        Body("default","item.Count += (int)mood + calls.Other.Invoke(2); return item;");
        L("OverrideBody","implementation",$"implementation {l}OverrideBody for {adjust} {named} {{ body common \"override.csbody\"; body linux \"override-linux.csbody\"; }}");
        Body("override","item.Count += 100; return item;");
        Body("override-linux","item.Count += 200; return item;");
        L("TargetOnlyBody","implementation",$"implementation {l}TargetOnlyBody for {adjust} {named} {{ body linux \"target-only.csbody\"; }}");
        Body("target-only","item.Count += 300; return item;");
        L("OtherBody","implementation",$"implementation {l}OtherBody for {other} (int n) -> int {{ body common \"other.csbody\"; }}");
        Body("other","return n + 3;");
        L("UnusedBody","implementation",$"implementation {l}UnusedBody for {other} (int n) -> int {{ body common \"unused.csbody\"; }}");
        Body("unused","return -999;");
        File.WriteAllText(Path.Combine(lib,"pack.cpack"),"pack Mod.Lib version \"1\" { "+string.Join(" ",libRows)+" }");
        A("Default","object",$"object {a}Default {{ module {rules}; }}");
        A("Explicit","object",$"object {a}Explicit {{ module {rules}; provide {adjust} with {l}OverrideBody; }}");
        A("Resolved","object",$"object {a}Resolved {{ module {rules}; module {l}Conflict; provide {adjust} with {l}OverrideBody; }}");
        A("TargetOnly","object",$"object {a}TargetOnly {{ module {rules}; provide {adjust} with {l}TargetOnlyBody; }}");
        A("Ambiguous","object",$"object {a}Ambiguous {{ module {rules}; module {l}Conflict; }}");
        A("Missing","object",$"object {a}Missing {{ module {l}MissingRules; }}");
        A("Unattached","object",$"object {a}Unattached {{ }}");
        A("Tool","buildtarget",$"buildtarget {a}Tool {{ tool \"not-executed.dll\"; }}");
        string manifest=Path.Combine(app,"project.cproj");
        File.WriteAllText(manifest,"project Mod.App version \"1\" { registry Mod.Lib \"../lib/pack.cpack\"; dependency Mod.Lib version \"1\"; target portable Mod.App::Tool; target linux Mod.App::Tool; "+string.Join(" ",appRows)+" }");
        var original=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        using var ws=new LegacyWorkspace(manifest,work);
        using var input=JsonDocument.Parse("[{\"Count\":10,\"Text\":\"keep\"},\"ready\"]");
        using var integer=JsonDocument.Parse("[2]");
        Planner Oracle(string owner,string module,string target)
        {
            var statistics=new BuildStatistics();
            var registry=new Registry(manifest,new Documents("",statistics,File.ReadAllBytes),statistics);
            var planner=new Planner(registry,target);
            foreach(string slot in planner.Module(module).Required.Keys.Order(StringComparer.Ordinal)) planner.Bind(owner,slot);
            return planner;
        }
        SharedLegacyClosure Build(string owner,string target,int expected)
        {
            var oracle=Oracle(owner,rules,target);
            var r=ws.CompileModule(owner,rules,target);
            if(!r.Success) throw new Exception(r.Diagnostics);
            var receipt=r.Closure!;
            Check(r.CompilerInvocations==expected,"compiler count "+expected+": "+string.Join(", ",r.BuiltOwners));
            Check(receipt.Slots!.All(s=>oracle.Bindings[new(owner,s.Function)].Implementation==s.Implementation),"exact legacy Planner selection");
            Check(receipt.Slots!.Single(s=>s.Function==other).Implementation==l+"OtherBody","function explicit provider overrides module default");
            Check(receipt.Binaries.All(b=>b.Owner!=l+"UnusedBody"),"unused default not compiled");
            return receipt;
        }
        void Run(SharedLegacyClosure receipt,long expected)
        {
            var result=ws.RunModule(receipt.Id,adjust,input.RootElement).Value;
            Check(result.GetProperty("Count").GetInt64()==expected && result.GetProperty("Text").GetString()=="keep","actual module interface dispatch "+expected);
            Check(ws.RunModule(receipt.Id,other,integer.RootElement).Value.GetInt32()==5,"second module slot");
        }
        var first=Build(a+"Default","portable",4);
        Run(first,27);
        var detached=Build(a+"Default","portable",0);
        Check(detached.Id==first.Id,"unchanged reuse");
        detached.Slots![0].Parameters[0]="string";
        detached.Binaries[0]=detached.Binaries[1];
        Run(first,27);
        Check(true,"returned receipt mutation cannot alter persisted closure");
        var explicitCommon=Build(a+"Explicit","portable",2);
        Run(explicitCommon,110);
        var explicitLinux=Build(a+"Explicit","linux",2);
        Run(explicitLinux,210);
        var resolved=Build(a+"Resolved","portable",1);
        Run(resolved,110);
        Check(Build(a+"Default","linux",0).Binaries.SequenceEqual(first.Binaries),"common target reuse");
        Check(original.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"all source bytes unchanged");
        void Reject(string owner,string module,string code)
        {
            try { Oracle(owner,module,"portable"); throw new Exception("Oracle should reject"); }
            catch(BuildError e) { Check(e.Diagnostic.Code==code,"oracle "+code); }
            try { ws.CompileModule(owner,module,"portable"); throw new Exception("Core should reject"); }
            catch(BuildError e) { Check(e.Diagnostic.Code==code,"headless "+code); }
        }
        Reject(a+"Ambiguous",rules,"DEFAULT_CONFLICT");
        Reject(a+"Missing",l+"MissingRules","MISSING_IMPLEMENTATION");
        Reject(a+"TargetOnly",rules,"MISSING_TARGET_IMPLEMENTATION");
        try { ws.CompileModule(a+"Unattached",rules,"portable"); throw new Exception("Expected unattached rejection"); }
        catch(InvalidOperationException) {}
        try { ws.RunShared(first.Id,input.RootElement); throw new Exception("Expected execution API mismatch"); }
        catch(InvalidOperationException) {}
        try { ws.RunModule(first.Id,l+"Missing",input.RootElement); throw new Exception("Expected missing slot refusal"); }
        catch(InvalidOperationException) {}
        Body("default","item.Count += (int)mood + calls.Other.Invoke(2) + 10; return item;");
        Run(first,27);
        var changed=Build(a+"Default","portable",2);
        Check(first.Binaries.Where(b=>b.Role=="contract" || b.Owner==l+"OtherBody").All(b=>changed.Binaries.Contains(b)),"body edit preserves contract and unrelated slot DLL");
        Run(changed,37);
        Check(Build(a+"Explicit","portable",0).Id==explicitCommon.Id,"unrelated owner closure unchanged");
        Body("default","return invalid;");
        var failed=ws.CompileModule(a+"Default",rules,"portable");
        Check(!failed.Success && failed.Closure is null && failed.CompilerInvocations==1,"failed build did not publish closure");
        Run(changed,37); Run(first,27);
        Body("override-linux","return invalid;");
        var targetFailure=ws.CompileModule(a+"Explicit",rules,"linux");
        Check(!targetFailure.Success && targetFailure.CompilerInvocations==1,"invalid selected target does not fall back to common");
        Run(explicitCommon,110); Run(explicitLinux,210);
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        Check(reopened.RunModule(changed.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==37,"last good module closure reopened");
        Check(reopened.RunModule(explicitLinux.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==210,"independent explicit target closure reopened");
        Console.WriteLine("PASS legacy module binding and interface invocation");
    }
    private static void Check(bool value,string label) { if(!value) throw new Exception(label); Console.WriteLine("PASS "+label); }
}
