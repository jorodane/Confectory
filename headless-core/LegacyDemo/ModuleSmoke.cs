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
        L("Available","function",$"function {l}Available {named} {{ provide {l}Available with {l}AvailableBody; }}");
        L("AvailableBody","implementation",$"implementation {l}AvailableBody for {l}Available {named} {{ body common \"available.csbody\"; body linux \"available-linux.csbody\"; }}");
        Body("available","item.Count += 7; return item;");
        Body("available-linux","item.Count += 8; return item;");
        L("Pipeline","function",$"function {l}Pipeline {named} {{ provide {l}Pipeline with {l}PipelineBody; }}");
        L("PipelineBody","implementation",$"implementation {l}PipelineBody for {l}Pipeline {named} {{ import {other} as Step (int) -> int; body common \"pipeline.csbody\"; }}");
        Body("pipeline","item.Count += calls.Step.Invoke(2); return item;");
        L("Loop","function",$"function {l}Loop {named} {{ provide {l}Loop with {l}LoopBody; }}");
        L("LoopBody","implementation",$"implementation {l}LoopBody for {l}Loop {named} {{ import {l}Loop as Again {unnamed}; body common \"loop.csbody\"; }}");
        Body("loop","return item;");
        L("ForeignHolder","schema",$"schema {l}ForeignHolder {{ field Link single reference {l}Payload; }}");
        L("ForeignTarget","object",$"object {l}ForeignTarget {{ use schema {l}Payload; data Count = 60; data Text = \"foreign\"; }}");
        L("ForeignParent","object",$"object {l}ForeignParent {{ module {rules}; use schema {l}ForeignHolder; data Link = {l}ForeignTarget; }}");
        File.WriteAllText(Path.Combine(lib,"pack.cpack"),"pack Mod.Lib version \"1\" { "+string.Join(" ",libRows)+" }");
        A("TargetSchema","schema",$"schema {a}TargetSchema {{ field Count single general long; }}");
        A("DerivedSchema","schema",$"schema {a}DerivedSchema extends {a}TargetSchema {{ }}");
        A("HolderSchema","schema",$"schema {a}HolderSchema {{ field Link single reference {a}TargetSchema; field Local single general long; }}");
        A("TargetBase","object",$"object {a}TargetBase {{ use schema {a}DerivedSchema; data Count = 44; }}");
        A("TargetChild","object",$"object {a}TargetChild extends {a}TargetBase {{ data Count = 45; }}");
        A("WrongTarget","object",$"object {a}WrongTarget {{ }}");
        A("Default","object",$"object {a}Default {{ module {rules}; use schema {a}HolderSchema; data Link = {a}TargetChild; data Local = 7; }}");
        A("Explicit","object",$"object {a}Explicit {{ module {rules}; provide {adjust} with {l}OverrideBody; }}");
        A("Resolved","object",$"object {a}Resolved {{ module {rules}; module {l}Conflict; provide {adjust} with {l}OverrideBody; }}");
        A("TargetOnly","object",$"object {a}TargetOnly {{ module {rules}; provide {adjust} with {l}TargetOnlyBody; }}");
        A("Ambiguous","object",$"object {a}Ambiguous {{ module {rules}; module {l}Conflict; }}");
        A("Missing","object",$"object {a}Missing {{ module {l}MissingRules; }}");
        A("Unattached","object",$"object {a}Unattached {{ }}");
        A("ForeignChild","object",$"object {a}ForeignChild extends {l}ForeignParent {{ }}");
        A("InheritedDefault","object",$"object {a}InheritedDefault extends {a}Default {{ }}");
        A("InheritedExplicit","object",$"object {a}InheritedExplicit extends {a}Explicit {{ }}");
        A("ChildChoice","object",$"object {a}ChildChoice extends {a}Explicit {{ provide {adjust} with {l}DefaultBody; }}");
        A("ChildRef","object",$"object {a}ChildRef extends {a}Default {{ data Link = {a}TargetBase; }}");
        A("MissingParent","object",$"object {a}MissingParent extends {a}Absent {{ }}");
        A("UsesPipeline","object",$"object {a}UsesPipeline {{ module {rules}; provide {adjust} with {l}Pipeline; provide {other} with {l}UnusedBody; }}");
        A("UsesLoop","object",$"object {a}UsesLoop {{ module {rules}; provide {adjust} with {l}Loop; }}");
        A("Linked","object",$"object {a}Linked {{ module {rules}; provide {adjust} with {l}Available; }}");
        A("DerivedLink","object",$"object {a}DerivedLink extends {a}Linked {{ }}");
        A("InvalidLink","object",$"object {a}InvalidLink {{ module {rules}; provide {adjust} with {other}; }}");
        A("WrongImplementation","object",$"object {a}WrongImplementation {{ module {rules}; provide {adjust} with {l}AvailableBody; }}");
        A("CycleA","object",$"object {a}CycleA extends {a}CycleB {{ }}");
        A("CycleB","object",$"object {a}CycleB extends {a}CycleA {{ }}");
        A("WrongReference","object",$"object {a}WrongReference extends {a}Default {{ data Link = {a}WrongTarget; }}");
        A("MissingReference","object",$"object {a}MissingReference extends {a}Default {{ data Link = {a}Absent; }}");
        A("WrongKind","object",$"object {a}WrongKind extends {a}Default {{ data Link = {a}TargetSchema; }}");
        A("Tool","buildtarget",$"buildtarget {a}Tool {{ tool \"not-executed.dll\"; }}");
        string manifest=Path.Combine(app,"project.cproj");
        File.WriteAllText(manifest,"project Mod.App version \"1\" { registry Mod.Lib \"../lib/pack.cpack\"; dependency Mod.Lib version \"1\"; target portable Mod.App::Tool; target linux Mod.App::Tool; "+string.Join(" ",appRows)+" }");
        var original=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        using var ws=new LegacyWorkspace(manifest,work);
        using var input=JsonDocument.Parse("[{\"Count\":10,\"Text\":\"keep\"},\"ready\"]");
        using var integer=JsonDocument.Parse("[2]");
        Registry OracleRegistry()
        {
            var statistics=new BuildStatistics();
            return new Registry(manifest,new Documents("",statistics,File.ReadAllBytes),statistics);
        }
        Planner Oracle(string owner,string module,string target)
        {
            var registry=OracleRegistry();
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
        void Reference(string owner,string target,string origin,long count,string schema=a+"TargetSchema")
        {
            var registry=OracleRegistry();
            var datum=registry.Effective(owner).Data["Link"];
            _=SchemaContracts.Validate(registry,owner);
            var result=ws.ReadReference(owner,"Link");
            Check(result.Target==target && result.DatumOrigin==origin && result.Schema==schema &&
                result.Target==datum.Reference && result.DatumOrigin==datum.Origin,"typed reference matches effective legacy data "+owner);
            Check(ws.ReadScalar(result.Target,"Count").GetInt64()==count,"referenced object scalar "+count);
        }
        Reference(a+"InheritedDefault",a+"TargetChild",a+"Default",45);
        Reference(a+"ChildRef",a+"TargetBase",a+"ChildRef",44);
        Reference(a+"ForeignChild",l+"ForeignTarget",l+"ForeignParent",60,l+"Payload");
        Check(!Directory.Exists(Path.Combine(work,"shared-execution")) && !Directory.Exists(Path.Combine(work,"execution")),
            "reference reads do not create compiler artifacts");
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
        var inheritedDefault=Build(a+"InheritedDefault","portable",1);
        Run(inheritedDefault,27);
        var inheritedExplicit=Build(a+"InheritedExplicit","portable",1);
        Run(inheritedExplicit,110);
        Run(Build(a+"InheritedExplicit","linux",1),210);
        var childChoice=Build(a+"ChildChoice","portable",1);
        Run(childChoice,27);
        Run(Build(a+"ChildChoice","linux",0),27);
        Run(Build(a+"InheritedDefault","linux",0),27);
        Run(Build(a+"ForeignChild","portable",1),27);
        Check(Build(a+"InheritedDefault","portable",0).Id==inheritedDefault.Id,"inherited closure warm reuse");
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
        Reject(a+"MissingParent",rules,"MISSING_ELEMENT");
        Reject(a+"CycleA",rules,"INHERITANCE_CYCLE");
        Reject(a+"WrongReference",rules,"SCHEMA_REFERENCE");
        Reject(a+"MissingReference",rules,"MISSING_ELEMENT");
        Reject(a+"WrongKind",rules,"ELEMENT_KIND");
        void RejectReference(string owner,string code)
        {
            try { _=SchemaContracts.Validate(OracleRegistry(),owner); throw new Exception("Expected oracle refusal"); }
            catch(BuildError e) { Check(e.Diagnostic.Code==code,"reference oracle "+code); }
            try { ws.ReadReference(owner,"Link"); throw new Exception("Expected reference refusal"); }
            catch(BuildError e) { Check(e.Diagnostic.Code==code,"headless reference "+code); }
        }
        RejectReference(a+"WrongReference","SCHEMA_REFERENCE");
        RejectReference(a+"MissingReference","MISSING_ELEMENT");
        RejectReference(a+"WrongKind","ELEMENT_KIND");
        RejectReference(a+"MissingParent","MISSING_ELEMENT");
        RejectReference(a+"CycleA","INHERITANCE_CYCLE");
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
        Reject(a+"UsesLoop",rules,"MODULE_CONTRACT");
        var pipeline=ws.CompileModule(a+"UsesPipeline",rules,"portable");
        if(!pipeline.Success)throw new Exception(pipeline.Diagnostics);
        Check(ws.RunModule(pipeline.Closure!.Id,other,integer.RootElement).Value.GetInt32()==-999&&
            ws.RunModule(pipeline.Closure.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==15,
            "receiver override does not capture a public pipeline import");
        Reject(a+"InvalidLink",rules,"MODULE_CONTRACT");
        Reject(a+"WrongImplementation",rules,"IMPLEMENTATION_ID");
        foreach(var (receiver,platform,expected) in new[]{("Linked","portable",17),("DerivedLink","linux",18)})
        {
            var result=ws.CompileModule(a+receiver,rules,platform);
            if(!result.Success)throw new Exception(result.Diagnostics);
            var linked=result.Closure!;
            Check(linked.Slots!.Single(s=>s.Function==adjust).Implementation==l+"AvailableBody","independent provider binding");
            Run(linked,expected);
            if(receiver=="Linked")
            {
                var shared=ws.CompileModule(a+"DerivedLink",rules,platform);
                var unit=linked.Binaries.Single(b=>b.Owner==l+"AvailableBody");
                Check(shared.Success&&shared.Closure!.Binaries.Contains(unit)&&
                    shared.BuiltOwners.All(id=>!id.StartsWith("implementation:",StringComparison.Ordinal)),
                    "shared provider DLL "+unit.Hash+" reused without recompilation across receivers");
                Run(shared.Closure!,expected);
                Body("available","item.Count += 9; return item;");
                var updated=ws.CompileModule(a+receiver,rules,platform);
                Check(updated.Success&&updated.CompilerInvocations==2&&
                    updated.BuiltOwners.Contains("implementation:"+l+"AvailableBody")&&
                    updated.BuiltOwners.Contains("link:"+a+receiver),
                    "body edit compiles only provider + link "+string.Join(", ",updated.BuiltOwners));
                Run(updated.Closure!,19);
                Run(linked,expected);
            }
            Console.WriteLine($"PASS existing public implementation {receiver} {platform} => {expected}");
        }
        Body("default","return invalid;");
        var failed=ws.CompileModule(a+"Default",rules,"portable");
        Check(!failed.Success && failed.Closure is null && failed.CompilerInvocations==1,"failed build did not publish closure");
        Run(changed,37); Run(first,27); Run(inheritedDefault,27); Run(childChoice,27);
        Body("override-linux","return invalid;");
        var targetFailure=ws.CompileModule(a+"Explicit",rules,"linux");
        Check(!targetFailure.Success && targetFailure.CompilerInvocations==1,"invalid selected target does not fall back to common");
        Run(explicitCommon,110); Run(explicitLinux,210);
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        Check(reopened.RunModule(changed.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==37,"last good module closure reopened");
        Check(reopened.RunModule(explicitLinux.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==210,"independent explicit target closure reopened");
        Check(reopened.RunModule(inheritedDefault.Id,adjust,input.RootElement).Value.GetProperty("Count").GetInt64()==27,"inherited closure reopened");
        Check(reopened.ReadReference(a+"InheritedDefault","Link").Target==a+"TargetChild","inherited reference reopened");
        // The negative diagnostic declarations intentionally make a whole
        // project Save invalid. Use a separate valid copied source fixture.
        string validRoot=Path.Combine(root,"valid-source"), validApp=Path.Combine(validRoot,"app"), validLib=Path.Combine(validRoot,"lib");
        Directory.CreateDirectory(validApp); Directory.CreateDirectory(validLib);
        foreach(var file in Directory.GetFiles(app)) File.Copy(file,Path.Combine(validApp,Path.GetFileName(file)));
        foreach(var file in Directory.GetFiles(lib)) File.Copy(file,Path.Combine(validLib,Path.GetFileName(file)));
        string validManifest=Path.Combine(validApp,"project.cproj");
        string manifestText=File.ReadAllText(validManifest);
        foreach(string name in new[]{"MissingParent","CycleA","CycleB","WrongReference","MissingReference","WrongKind","UsesLoop","InvalidLink","WrongImplementation"})
            manifestText=manifestText.Replace($"element {name} object \"{name}.celem\";","",StringComparison.Ordinal);
        File.WriteAllText(validManifest,manifestText);
        var beforeSave=Directory.GetFiles(validApp).Concat(Directory.GetFiles(validLib)).ToDictionary(p=>p,File.ReadAllBytes);
        using var value=JsonDocument.Parse("46");
        var revision=LegacyWorkspace.InspectSource(validManifest).Revision;
        var saved=DirectScalarSave.Save(validManifest,a+"TargetChild","Count",value.RootElement,revision);
        Check(saved.Changed,"ordinary direct scalar save in valid copied inheritance fixture");
        string changedPath=Path.Combine(validApp,"TargetChild.celem");
        Check(beforeSave.Where(p=>p.Key!=changedPath).All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),
            "ordinary save leaves ancestry, reference, other sources and bodies unchanged");
        string validWork=Path.Combine(root,"valid-work");
        using var copy=new LegacyWorkspace(validManifest,validWork);
        Check(copy.ReadReference(a+"InheritedDefault","Link").DatumOrigin==a+"Default" &&
            copy.ReadScalar(a+"TargetChild","Count").GetInt64()==46,"saved target resolves after reopen without flattening");
        Check(!Directory.Exists(Path.Combine(validWork,"shared-execution")) && !Directory.Exists(Path.Combine(validWork,"execution")),
            "ordinary Save and reference read create no execution artifacts");
        Console.WriteLine("PASS legacy module binding and interface invocation, inherited scopes and reference resolution");
    }
    private static void Check(bool value,string label) { if(!value) throw new Exception(label); Console.WriteLine("PASS "+label); }
}
