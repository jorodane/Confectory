using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class TypedSmoke
{
    public static void Run(string root)
    {
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Fresh directory required");
        string app = Path.Combine(root,"app"), work = Path.Combine(root,"work"), lib = Path.Combine(root,"lib");
        Directory.CreateDirectory(app); Directory.CreateDirectory(lib);
        const string ns = "Typed.App::";
        string manifest = Path.Combine(app,"project.cproj");
        string info = InformationStructs.Type("Typed.Lib::Payload"), kind = InformationStructs.Type("Typed.Lib::Mood");
        File.WriteAllText(Path.Combine(lib,"pack.cpack"),"pack Typed.Lib version \"1\" { element Payload schema \"payload.celem\"; element Mood enum \"mood.celem\"; }");
        File.WriteAllText(Path.Combine(lib,"payload.celem"),"schema Typed.Lib::Payload { field Count single general long; field Note single general string; }");
        File.WriteAllText(Path.Combine(lib,"mood.celem"),"enum Typed.Lib::Mood { value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues="+JsonSerializer.Serialize("[{\"id\":\"ready\",\"name\":\"Ready\"}]")+"; value editorEnumNumbers="+JsonSerializer.Serialize("{\"ready\":12}")+"; }");
        var rows = new List<string>();
        void Add(string name,string sig,string body)
        {
            rows.Add($"element {name} function \"{name}.celem\"; element {name}Body implementation \"{name}Body.celem\";");
            File.WriteAllText(Path.Combine(app,name+".celem"),$"function {ns}{name} {sig} {{ provide {ns}{name} with {ns}{name}Body; }}");
            File.WriteAllText(Path.Combine(app,name+"Body.celem"),$"implementation {ns}{name}Body for {ns}{name} {sig} {{ body common \"{name}.csbody\"; }}");
            File.WriteAllText(Path.Combine(app,name+".csbody"),body);
        }
        Add("Zero","() -> int","return 42;");
        Add("Mix","(int n, long big, string text, bool yes, float f, double d) -> string","return yes ? text + (n + big + (long)f + (long)d) : \"no\";");
        Add("Flag","(bool flag) -> bool","return !flag;");
        Add("Void","(string text) -> void","if (text.Length == 0) throw new ArgumentException();");
        Add("Info",$"({info} item, long step) -> {info}","item.Count += step; return item;");
        Add("Kind",$"({kind} item) -> {kind}","return item;");
        Add("Unsupported","(ref int n) -> int","return n;");
        Add("Mismatch","(int n) -> int","return n;");
        File.WriteAllText(Path.Combine(app,"MismatchBody.celem"),$"implementation {ns}MismatchBody for {ns}Mismatch (long n) -> int {{ body common \"Mismatch.csbody\"; }}");
        File.WriteAllText(Path.Combine(app,"ZeroBody.celem"),$"implementation {ns}ZeroBody for {ns}Zero () -> int {{ body common \"Zero.csbody\"; body linux \"ZeroLinux.csbody\"; }}");
        File.WriteAllText(Path.Combine(app,"ZeroLinux.csbody"),"return 91;");
        File.WriteAllText(Path.Combine(app,"tool.celem"),"buildtarget Typed.App::Tool { tool \"not-executed.dll\"; }");
        File.WriteAllText(manifest,"project Typed.App version \"1\" { registry Typed.Lib \"../lib/pack.cpack\"; dependency Typed.Lib version \"1\"; target portable Typed.App::Tool; target linux Typed.App::Tool; element Tool buildtarget \"tool.celem\"; "+string.Join(" ",rows)+" }");
        var initial = Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(path=>path,File.ReadAllBytes);
        using var ws = new LegacyWorkspace(manifest,work);
        TypedLegacyArtifact Compile(string name,int invocations=1)
        {
            var result=ws.CompileTyped(ns+name,ns+name+"Body","portable");
            if(!result.Success) throw new Exception(result.Diagnostics);
            Check(result.CompilerInvocations==invocations,"compiler count "+name);
            return result.Artifact!;
        }
        JsonElement Run(TypedLegacyArtifact a,string args)
        {
            using var doc=JsonDocument.Parse(args);
            return ws.RunTyped(a.Id,doc.RootElement).Value;
        }
        // Independent invocation workspaces. Only compiler units cross the boundary.
        ActionUnits.Report Private(ActionUnits.Unit[] units,string target,int expected,int count)
        {
            using var writer=new StringWriter();
            var code=new ActionUnits(writer,units);
            using var runner=new LegacyWorkspace(manifest,Path.Combine(root,Guid.NewGuid().ToString("N"))){PrivateUnits=code};
            var c=runner.CompileTyped(ns+"Zero",ns+"ZeroBody",target);
            code.Seal();
            var report=JsonSerializer.Deserialize<ActionUnits.Report>(writer.ToString())!;
            using var args=JsonDocument.Parse("[]");
            Check(c.Success&&c.CompilerInvocations==count&&report.Compiled==count&&report.Reused==1-count&&
                runner.RunTyped(c.Artifact!.Id,args.RootElement).Value.GetInt32()==expected,"private typed "+target+" -> "+expected+" count="+count+" hash="+report.Code);
            return report;
        }
        var initialCode=Private([],"portable",42,1);
        Private(initialCode.Units,"linux",91,1);
        var poisoned=initialCode.Units[0] with{Image=[0]};
        try{Private([poisoned],"portable",42,0);throw new Exception("Tampered unit accepted");}
        catch(InvalidDataException){Console.WriteLine("PASS private cache altered bytes rejected");}
        Private(initialCode.Units,"portable",42,0);
        var zero=Compile("Zero"); Check(Run(zero,"[]").GetInt32()==42,"zero");
        var mix=Compile("Mix"); Check(Run(mix,"[2,3,\"sum=\",true,4,5]").GetString()=="sum=14","multi");
        var flag=Compile("Flag"); Check(!Run(flag,"[true]").GetBoolean(),"bool");
        var v=Compile("Void"); Check(Run(v,"[\"ok\"]").ValueKind==JsonValueKind.Null,"void");
        var payload=Compile("Info"); Check(Run(payload,"[{\"Count\":7,\"Note\":\"hello\"},5]").GetProperty("Count").GetInt64()==12,"struct");
        var mood=Compile("Kind"); Check(Run(mood,"[\"ready\"]").GetString()=="ready","enum");
        Reject(()=>Run(mix,"[true]")); Reject(()=>Run(flag,"[1]")); Reject(()=>Run(payload,"[{\"Count\":7},5]")); Reject(()=>Run(mood,"[\"unknown\"]"));
        Reject(()=>Compile("Unsupported"));
        Reject(()=>Compile("Mismatch"));
        Reject(()=>ws.CompileTyped(ns+"Zero",ns+"MixBody","portable"));
        Reject(()=>ws.CompileTyped(ns+"Zero",ns+"ZeroBody","missing"));
        var selected=ws.CompileTyped(ns+"Zero",ns+"ZeroBody","linux");
        Check(selected.Success && selected.Artifact!.BodyTarget=="linux" && Run(selected.Artifact,"[]").GetInt32()==91,"target override");
        Check(zero.BodyTarget=="common","common fallback");
        Check(initial.All(pair=>File.ReadAllBytes(pair.Key).SequenceEqual(pair.Value)),"compile and run leave source bytes identical");
        Check(Compile("Zero",0).Id==zero.Id,"warm reuse");
        string file=Path.Combine(app,"Zero.csbody");
        File.WriteAllText(file,"return 43;");
        var nextCode=Private(initialCode.Units,"portable",43,1);
        Check(nextCode.Code!=initialCode.Code,"private typed body invalidation");
        Private(nextCode.Units,"portable",43,0);
        Check(Run(zero,"[]").GetInt32()==42,"edited source does not run");
        var next=Compile("Zero"); Check(next.Id!=zero.Id && Run(next,"[]").GetInt32()==43,"changed body");
        Check(Compile("Mix",0).Id==mix.Id,"unrelated artifact reuse");
        Check(ws.CompileTyped(ns+"Zero",ns+"ZeroBody","linux").CompilerInvocations==0,"other target reuse");
        File.WriteAllText(file,"return broken;");
        Check(!ws.CompileTyped(ns+"Zero",ns+"ZeroBody","portable").Success,"failed compile");
        Check(Run(next,"[]").GetInt32()==43 && Run(zero,"[]").GetInt32()==42,"last good receipts");
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        using var empty=JsonDocument.Parse("[]");
        Check(reopened.RunTyped(next.Id,empty.RootElement).Value.GetInt32()==43,"reopen");
        string badManifest=Path.Combine(app,"no-dependency.cproj");
        File.WriteAllText(badManifest,File.ReadAllText(manifest).Replace("dependency Typed.Lib version \"1\";","",StringComparison.Ordinal));
        Reject(()=> { using var bad=new LegacyWorkspace(badManifest,Path.Combine(root,"no-dependency-work")); bad.CompileTyped(ns+"Info",ns+"InfoBody","portable"); });
        string corrupt=Path.Combine(work,"typed-execution",next.Id+".dll");
        File.WriteAllBytes(corrupt,[1,2,3]);
        try { reopened.RunTyped(next.Id,empty.RootElement); throw new Exception("Expected integrity error"); }
        catch(InvalidDataException) {}
        Check(reopened.RunTyped(zero.Id,empty.RootElement).Value.GetInt32()==42,"corrupt artifact refused, unrelated prior receipt usable");
        Console.WriteLine("PASS typed legacy signatures, nominal values, explicit cache and last-good reopen");
    }
    static void Check(bool condition,string message) { if(!condition) throw new Exception(message); Console.WriteLine("PASS "+message); }
    static void Reject(Action action) { try { action(); } catch(Exception e) when(e is ArgumentException or InvalidOperationException or BuildError or System.Reflection.TargetInvocationException) { return; } throw new Exception("Expected refusal"); }
}
