using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class SharedBlueprintSmoke
{
    private const string N="Shared.Graph::";
    public static void Run(string root,string targetManifest)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),work=Path.Combine(root,"work");
        Directory.CreateDirectory(app);
        string manifest=Path.Combine(app,"project.cproj");
        void Write(string file,string text)=>File.WriteAllText(Path.Combine(app,file),text);
        string quote(string text)=>JsonSerializer.Serialize(text);
        string function=$"function {N}Evaluate (int value) -> int {{ provide {N}Evaluate with {N}EvaluateBody; }}";
        string step=$"function {N}Step (int value) -> int {{ provide {N}Step with {N}StepBody; }}";
        string alias=FeatureBlueprint.ImportAlias(N+"Step");
        Write("project.cproj","project Shared.Graph version \"1\" { standalone true; entry Shared.Graph::Main; registry Confectory.Build.DotNet "+quote(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; element Evaluate function \"evaluate.celem\"; element EvaluateBody implementation \"evaluate-body.celem\"; element Step function \"step.celem\"; element StepBody implementation \"step-body.celem\"; element Main function \"main.celem\"; element MainBody implementation \"main-body.celem\"; }");
        Write("evaluate.celem",function);
        Write("evaluate-body.celem",$"implementation {N}EvaluateBody for {N}Evaluate (int value) -> int {{ import {N}Step as {alias} (int) -> int; blueprint common \"graph.json\"; }}");
        Write("step.celem",step);
        Write("step-body.celem",$"implementation {N}StepBody for {N}Step (int value) -> int {{ body common \"step.csbody\"; }}");
        Write("step.csbody","Console.WriteLine(\"step \"+value); return value+1;");
        Write("main.celem",$"function {N}Main () -> int {{ provide {N}Main with {N}MainBody; }}");
        Write("main-body.celem",$"implementation {N}MainBody for {N}Main () -> int {{ import {N}Evaluate as Evaluate (int) -> int; body common \"main.csbody\"; }}");
        Write("main.csbody","Console.WriteLine(\"result \"+calls.Evaluate.Invoke(5));return 0;");
        JsonObject Node(string id,string source,string value)=>new()
        {
            ["id"]=id,["kind"]="call",["control"]="next",["intent"]="Call Step",
            ["feature"]=N+"Step",["signature"]=FeatureBlueprint.SignatureDocument(new([new("int","value")],"int")),
            ["arguments"]=new JsonObject{["value"]=new JsonObject{[source]=value}}
        };
        var graph=new JsonObject
        {
            ["schema"]=1,["profile"]=FeatureBlueprint.Profile,["feature"]=N+"Evaluate",
            ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(function,"<fixture>").ParseElement()),
            ["entry"]="first",["nodes"]=new JsonArray(Node("first","input","value"),Node("second","node","first")),
            ["edges"]=new JsonArray(new JsonObject{["from"]="first",["to"]="second",["port"]="next"},
                new JsonObject{["from"]="second",["to"]="exit:done",["port"]="next"}),
            ["exits"]=new JsonObject{["done"]=new JsonObject{["node"]="second"}}
        };
        Write("graph.json",graph.ToJsonString());
        using var ws=new LegacyWorkspace(manifest,work);
        using var input=JsonDocument.Parse("[5]");
        SharedLegacyClosure Build(int count)
        {
            var r=ws.CompileShared(N+"Evaluate","portable");
            if(!r.Success)throw new Exception(r.Diagnostics);
            Check(r.CompilerInvocations==count,"compiler invocations "+count+" / "+string.Join(", ",r.BuiltOwners));
            return r.Closure!;
        }
        void Run(SharedLegacyClosure closure,int result,string trace)
        {
            var original=Console.Out;using var capture=new StringWriter();
            int value;
            try {Console.SetOut(capture);value=ws.RunShared(closure.Id,input.RootElement).Value.GetInt32();}
            finally {Console.SetOut(original);}
            Check(value==result&&capture.ToString().Trim().Replace("\r\n","\n")==trace,"independent explicit Run output "+result);
        }
        void Oracle(int result,string trace)
        {
            var report=LegacyFinalBuild.Build(manifest,"portable",LegacyWorkspace.InspectSource(manifest).Revision);
            var run=Processes.Run(report["run"]!.AsArray().Select(n=>n!.ToString()).ToArray());
            Check(run.ExitCode==0&&run.Stdout.Trim().Replace("\r\n","\n")==trace+"\nresult "+result,"original final Build output");
        }
        var first=Build(4);
        var implementations=first.Binaries.Where(b=>b.Role=="implementation").ToArray();
        Check(implementations.Length==2&&implementations.Select(b=>b.Name).Distinct().Count()==2&&
            first.Binaries.Count(b=>b.Role=="contract")==1,"separate same-pack implementation identities and one contract");
        Check(implementations.All(b=>System.Reflection.AssemblyName.GetAssemblyName(Path.Combine(work,"shared-execution",b.Name+".dll")).Name==b.Name),"identity assigned at emission");
        Check(first.Binaries.All(b=>b.Owner!=N+"MainBody"),"unrelated implementation excluded");
        Run(first,7,"step 5\nstep 6");Oracle(7,"step 5\nstep 6");
        Check(Build(0).Id==first.Id,"unchanged closure cache");
        var changed=graph.DeepClone().AsObject();
        changed["nodes"]![1]!["arguments"]!["value"]=new JsonObject{["constant"]=20};
        Write("graph.json",changed.ToJsonString());
        Run(first,7,"step 5\nstep 6");
        var second=Build(2);
        Check(first.Binaries.Where(b=>b.Role=="contract"||b.Owner==N+"StepBody").All(b=>second.Binaries.Contains(b)),"node-only change preserves contract and dependency");
        Run(second,21,"step 5\nstep 20");Oracle(21,"step 5\nstep 20");
        var invalid=graph.DeepClone().AsObject();invalid["edges"]![0]!["to"]="first";
        Write("graph.json",invalid.ToJsonString());
        try {ws.CompileShared(N+"Evaluate","portable");throw new Exception("Invalid graph accepted");}
        catch(BuildError e){Check(e.Diagnostic.Code=="BLUEPRINT_NOT_READY","original invalid graph diagnostic");}
        Run(first,7,"step 5\nstep 6");Run(second,21,"step 5\nstep 20");
        var unsupported=graph.DeepClone().AsObject();unsupported["nodes"]![0]!["kind"]="code";
        Write("graph.json",unsupported.ToJsonString());
        try {ws.CompileShared(N+"Evaluate","portable");throw new Exception("Out-of-scope node accepted");}
        catch(InvalidOperationException e){Check(e.Message.Contains("only original synchronous call nodes",StringComparison.Ordinal),"external code node path is explicitly unsupported");}
        Run(second,21,"step 5\nstep 20");
        Write("graph.json",changed.ToJsonString());
        Write("step.csbody","return missing_value;");
        var failed=ws.CompileShared(N+"Evaluate","portable");
        Check(!failed.Success&&failed.Closure is null,"invalid dependency source preserves closure");
        Run(second,21,"step 5\nstep 20");
        Write("step.csbody","Console.WriteLine(\"step \"+value); return value+2;");
        var third=Build(2);
        Check(second.Binaries.Where(b=>b.Role=="contract"||b.Owner==N+"EvaluateBody").All(b=>third.Binaries.Contains(b)),"dependency edit preserves Blueprint binary");
        Run(third,22,"step 5\nstep 20");Oracle(22,"step 5\nstep 20");
        Run(first,7,"step 5\nstep 6");
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        Check(reopened.RunShared(third.Id,input.RootElement).Value.GetInt32()==22,"reopened explicit closure");
        Console.WriteLine("PASS bounded synchronous Blueprint shared closure");
    }
    private static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
