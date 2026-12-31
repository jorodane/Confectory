using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class SharedSmoke
{
    public static void Run(string root)
    {
        if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any()) throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"), lib=Path.Combine(root,"lib"), work=Path.Combine(root,"work");
        Directory.CreateDirectory(app); Directory.CreateDirectory(lib);
        const string caller="Shared.App::Caller", callee="Shared.Lib::Bump";
        string payload=InformationStructs.Type("Shared.Lib::Payload"), kind=InformationStructs.Type("Shared.Lib::Mood");
        string module=InformationStructs.Type("Shared.Lib::Rules");
        string signature=$"({payload} item, {kind} mood) -> {payload}";
        void Write(string dir,string file,string source)=>File.WriteAllText(Path.Combine(dir,file),source);
        Write(lib,"pack.cpack","pack Shared.Lib version \"1\" { element Payload schema \"payload.celem\"; element Mood enum \"mood.celem\"; element Bump function \"bump.celem\"; element BumpBody implementation \"bump-body.celem\"; element Rules module \"rules.celem\"; element Probe function \"probe.celem\"; element ProbeBody implementation \"probe-body.celem\"; }");
        Write(lib,"payload.celem","schema Shared.Lib::Payload { field Count single general long; field Text single general string; }");
        Write(lib,"mood.celem","enum Shared.Lib::Mood { value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues="+JsonSerializer.Serialize("[{\"id\":\"ready\",\"name\":\"Ready\"}]")+"; value editorEnumNumbers="+JsonSerializer.Serialize("{\"ready\":12}")+"; }");
        Write(lib,"bump.celem",$"function {callee} {signature} {{ provide {callee} with Shared.Lib::BumpBody; }}");
        Write(lib,"bump-body.celem",$"implementation Shared.Lib::BumpBody for {callee} {signature} {{ body common \"bump.csbody\"; }}");
        Write(lib,"bump.csbody","item.Count += (int)mood; return item;");
        Write(lib,"rules.celem",$"module Shared.Lib::Rules {{ require {callee} ({payload}, {kind}) -> {payload}; }}");
        Write(lib,"probe.celem",$"function Shared.Lib::Probe ({module} rules) -> bool {{ provide Shared.Lib::Probe with Shared.Lib::ProbeBody; }}");
        Write(lib,"probe-body.celem",$"implementation Shared.Lib::ProbeBody for Shared.Lib::Probe ({module} rules) -> bool {{ body common \"probe.csbody\"; }}");
        Write(lib,"probe.csbody",$"var t = typeof({module}); var m = t.GetMethod(\"{ModuleInterfaces.Member(callee)}\")!; return t.IsInterface && m.GetParameters()[0].ParameterType == typeof({payload}) && m.GetParameters()[1].ParameterType == typeof({kind}) && t.Assembly == typeof({payload}).Assembly;");
        Write(app,"project.cproj","project Shared.App version \"1\" { registry Shared.Lib \"../lib/pack.cpack\"; dependency Shared.Lib version \"1\"; target portable Shared.App::Tool; element Tool buildtarget \"tool.celem\"; element Caller function \"caller.celem\"; element CallerBody implementation \"caller-body.celem\"; }");
        Write(app,"tool.celem","buildtarget Shared.App::Tool { tool \"not-executed.dll\"; }");
        Write(app,"caller.celem",$"function {caller} {signature} {{ provide {caller} with Shared.App::CallerBody; }}");
        Write(app,"caller-body.celem",$"implementation Shared.App::CallerBody for {caller} {signature} {{ import {callee} as Bump ({payload}, {kind}) -> {payload}; import Shared.Lib::Probe as Probe ({module}) -> bool; body common \"caller.csbody\"; }}");
        // The struct and enum cross an actual interface call, not JSON conversion.
        // Reflection checks that both implementations' parameter types are the
        // very same CLR Type instances in this execution session.
        Write(app,"caller.csbody","var p = calls.Bump.GetType().GetMethod(\"Invoke\")!.GetParameters(); if (p[0].ParameterType != item.GetType() || p[1].ParameterType != mood.GetType()) throw new InvalidOperationException(\"CLR identity split\"); if (!calls.Probe.Invoke(null!)) throw new InvalidOperationException(\"Module contract mismatch\"); item = calls.Bump.Invoke(item, mood); item.Count += 1; return item;");
        string manifest=Path.Combine(app,"project.cproj");
        var sources=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        using var ws=new LegacyWorkspace(manifest,work);
        using var input=JsonDocument.Parse("[{\"Count\":10,\"Text\":\"keep\"},\"ready\"]");
        SharedLegacyClosure Build(int count)
        {
            var r=ws.CompileShared(caller,"portable");
            if(!r.Success) throw new Exception(r.Diagnostics);
            Check(r.CompilerInvocations==count,"compiler count "+count+": "+string.Join(", ",r.BuiltOwners));
            return r.Closure!;
        }
        void Run(SharedLegacyClosure closure,long n)
        {
            var value=ws.RunShared(closure.Id,input.RootElement).Value;
            Check(value.GetProperty("Count").GetInt64()==n && value.GetProperty("Text").GetString()=="keep","shared type identity and cross-pack call "+n);
        }
        ActionUnits.Report Private(ActionUnits.Unit[] prior,int expected,long n)
        {
            using var writer=new StringWriter();
            var code=new ActionUnits(writer,prior);
            using var runner=new LegacyWorkspace(manifest,Path.Combine(root,Guid.NewGuid().ToString("N"))){PrivateUnits=code};
            var c=runner.CompileShared(caller,"portable");
            if(!c.Success)throw new InvalidOperationException(c.Diagnostics);
            code.Seal();
            var report=JsonSerializer.Deserialize<ActionUnits.Report>(writer.ToString())!;
            var value=runner.RunShared(c.Closure!.Id,input.RootElement).Value;
            Check(c.CompilerInvocations==expected&&report.Compiled==expected&&report.Reused==6-expected&&value.GetProperty("Count").GetInt64()==n,
                $"private shared {n} count={expected} reuse={report.Reused} hash={report.Code} built="+string.Join(",",c.BuiltOwners));
            return report;
        }
        var cold=Private([],6,23);
        var warm=Private(cold.Units,0,23);
        Check(warm.Code==cold.Code,"private shared byte identity");
        var first=Build(6);
        Check(first.Binaries.Count(b=>b.Role=="contract")==2 && first.Binaries.Count(b=>b.Role=="implementation")==3,"two pack contracts and independent implementations");
        Run(first,23);
        try { ws.CompileShared(caller,"missing"); throw new Exception("Expected target rejection"); } catch(InvalidOperationException) {}
        try { ws.CompileShared("Shared.Lib::Probe","portable"); throw new Exception("Expected module entry rejection"); }
        catch(InvalidOperationException e) { Check(e.Message.Contains("Module interface values",StringComparison.Ordinal),"module entry rejected explicitly"); }
        Run(first,23);
        Check(Build(0).Id==first.Id,"warm closure reuse");
        Check(sources.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"compile/run source bytes unchanged");
        Write(lib,"bump.csbody","item.Count += (int)mood + 10; return item;");
        Run(first,23);
        var changed=Private(warm.Units,2,33);
        Check(changed.Units.IntersectBy(warm.Units.Select(u=>u.Hash),u=>u.Hash).Count()==4,
            "unchanged implementation and contract hashes retained");
        var second=Build(2);
        Check(first.Binaries.Where(b=>b.Role=="contract" || b.Owner=="Shared.App::CallerBody" || b.Owner=="Shared.Lib::ProbeBody").All(b=>second.Binaries.Contains(b)),"body edit preserves contracts and unrelated implementation");
        Run(second,33);
        Write(lib,"bump.csbody","return broken;");
        var failed=ws.CompileShared(caller,"portable");
        Check(!failed.Success && failed.Closure is null && failed.CompilerInvocations==1,"invalid body not published");
        Run(first,23); Run(second,33);
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        Check(reopened.RunShared(second.Id,input.RootElement).Value.GetProperty("Count").GetInt64()==33,"last-good closure reopen");
        string noDependency=Path.Combine(app,"no-dependency.cproj");
        File.WriteAllText(noDependency,File.ReadAllText(manifest).Replace("dependency Shared.Lib version \"1\";","",StringComparison.Ordinal));
        try { using var bad=new LegacyWorkspace(noDependency,Path.Combine(root,"bad")); bad.CompileShared(caller,"portable"); throw new Exception("Expected missing dependency rejection"); }
        catch(BuildError e) { Check(e.Diagnostic.Code=="UNDECLARED_DEPENDENCY","missing dependency rejected"); }
        var corrupt=second.Binaries.Single(b=>b.Role=="implementation" && b.Owner=="Shared.Lib::BumpBody");
        File.WriteAllBytes(Path.Combine(work,"shared-execution",corrupt.Name+".dll"),[1,2,3]);
        try { reopened.RunShared(second.Id,input.RootElement); throw new Exception("Expected integrity refusal"); }
        catch(InvalidDataException) {}
        Check(reopened.RunShared(first.Id,input.RootElement).Value.GetProperty("Count").GetInt64()==23,"corrupt new DLL does not affect old closure");
        Console.WriteLine("PASS shared legacy contract closure");
    }
    private static void Check(bool value,string label) { if(!value) throw new Exception(label); Console.WriteLine("PASS "+label); }
}
