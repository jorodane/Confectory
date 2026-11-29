using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class SharedCompositeSmoke
{
    const string N = "Shared.Composite::";
    static JsonObject Sig(string type, params Parameter[] args) => FeatureBlueprint.SignatureDocument(new(args.ToList(),type));
    static JsonObject Bind(string key, string value) => new(){[key]=value};
    static JsonObject Edge(string from,string to,string port="next") => new(){["from"]=from,["to"]=to,["port"]=port};
    static JsonObject Graph(string entry,JsonArray nodes,JsonArray edges,JsonObject exits) => new()
    {
        ["schema"]=1,["profile"]=FeatureBlueprint.NestedProfile,["entry"]=entry,["nodes"]=nodes,["edges"]=edges,["exits"]=exits
    };
    static JsonObject Call(string id,string function,JsonObject signature,JsonObject args,string control="next") => new()
    {
        ["id"]=id,["kind"]="call",["control"]=control,["intent"]="Invoke "+id,["feature"]=N+function,["signature"]=signature,["arguments"]=args
    };
    public static void Run(string root,string targetManifest)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"), work=Path.Combine(root,"work");
        Directory.CreateDirectory(app);
        string manifest=Path.Combine(app,"project.cproj");
        void Write(string file,string content)=>File.WriteAllText(Path.Combine(app,file),content);
        string Decl(string name,string signature)=>$"function {N}{name} {signature} {{ provide {N}{name} with {N}{name}Body; }}";
        string feature=Decl("Evaluate","(int value,bool enabled) -> int");
        string Import(string name,string signature)=>$"import {N}{name} as {FeatureBlueprint.ImportAlias(N+name)} {signature};";
        string entries=string.Join(" ",new[]{"Evaluate","Guard","Step","Main"}.Select(name=>$"element {name} function \"{name}.celem\"; element {name}Body implementation \"{name}-body.celem\";"));
        Write("project.cproj","project Shared.Composite version \"1\" { standalone true; entry Shared.Composite::Main; registry Confectory.Build.DotNet "+JsonSerializer.Serialize(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; "+entries+" }");
        Write("Evaluate.celem",feature);
        Write("Evaluate-body.celem",$"implementation {N}EvaluateBody for {N}Evaluate (int value,bool enabled) -> int {{ "+Import("Guard","(bool) -> bool")+Import("Step","(int) -> int")+"blueprint common \"graph.json\"; }");
        Write("Guard.celem",Decl("Guard","(bool enabled) -> bool"));
        Write("Guard-body.celem",$"implementation {N}GuardBody for {N}Guard (bool enabled) -> bool {{ body common \"guard.csbody\"; }}");
        // The predicate itself runs; the false path must never invoke Step.
        Write("guard.csbody","Console.WriteLine(\"guard \"+enabled);return enabled;");
        Write("Step.celem",Decl("Step","(int value) -> int"));
        Write("Step-body.celem",$"implementation {N}StepBody for {N}Step (int value) -> int {{ body common \"step.csbody\"; }}");
        Write("step.csbody","Console.WriteLine(\"step \"+value);return value+1;");
        Write("Main.celem",Decl("Main","() -> int"));
        Write("Main-body.celem",$"implementation {N}MainBody for {N}Main () -> int {{ import {N}Evaluate as Evaluate (int,bool) -> int; body common \"main.csbody\"; }}");
        Write("main.csbody","Console.WriteLine(\"result \"+calls.Evaluate.Invoke(5,false));Console.WriteLine(\"result \"+calls.Evaluate.Invoke(5,true));return 0;");
        var child=Graph("first",new JsonArray(
            Call("first","Step",Sig("int",new Parameter("int","value")),new(){["value"]=Bind("input","value")}),
            Call("second","Step",Sig("int",new Parameter("int","value")),new(){["value"]=Bind("node","first")})),
            new JsonArray(Edge("first","second"),Edge("second","exit:done")),new(){["done"]=Bind("node","second")});
        var composite=new JsonObject{["id"]="box",["kind"]="graph",["control"]="next",["intent"]="Run nested calls",
            ["signature"]=Sig("int",new Parameter("int","value")),["arguments"]=new JsonObject{["value"]=Bind("input","value")},["graph"]=child};
        var graph=Graph("guard",new JsonArray(Call("guard","Guard",Sig("bool",new Parameter("bool","enabled")),
            new(){["enabled"]=Bind("input","enabled")},"branch"),composite),
            new JsonArray(Edge("guard","box","true"),Edge("guard","exit:skip","false"),Edge("box","exit:done")),
            new(){["skip"]=new JsonObject{["constant"]=-1},["done"]=Bind("node","box")});
        graph["feature"]=N+"Evaluate";graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        Write("graph.json",graph.ToJsonString());
        using var ws=new LegacyWorkspace(manifest,work);
        SharedLegacyClosure Build(int count)
        {
            var r=ws.CompileShared(N+"Evaluate","portable");
            if(!r.Success)throw new Exception(r.Diagnostics);
            Check(r.CompilerInvocations==count,"compiler invocations "+count+" / "+string.Join(", ",r.BuiltOwners));
            return r.Closure!;
        }
        void Run(SharedLegacyClosure closure,bool enabled,int result,string trace)
        {
            using var input=JsonDocument.Parse(enabled?"[5,true]":"[5,false]");
            var original=Console.Out;using var capture=new StringWriter();int value;
            try{Console.SetOut(capture);value=ws.RunShared(closure.Id,input.RootElement).Value.GetInt32();}
            finally{Console.SetOut(original);}
            Check(value==result&&capture.ToString().Trim().Replace("\r\n","\n")==trace,"explicit branch "+enabled+" / "+result);
        }
        void Oracle(int result,string trace)
        {
            var report=LegacyFinalBuild.Build(manifest,"portable",LegacyWorkspace.InspectSource(manifest).Revision);
            var run=Processes.Run(report["run"]!.AsArray().Select(n=>n!.ToString()).ToArray());
            Check(run.ExitCode==0&&run.Stdout.Trim().Replace("\r\n","\n")=="guard False\nresult -1\n"+trace+"\nresult "+result,"original final Build branch and composite output");
        }
        var first=Build(5);
        Run(first,false,-1,"guard False");Run(first,true,7,"guard True\nstep 5\nstep 6");Oracle(7,"guard True\nstep 5\nstep 6");
        Check(Build(0).Id==first.Id,"warm composite closure reused");
        var changed=graph.DeepClone().AsObject();changed["nodes"]![1]!["graph"]!["nodes"]![1]!["arguments"]!["value"]=new JsonObject{["constant"]=20};
        Write("graph.json",changed.ToJsonString());
        var second=Build(2);
        Check(first.Binaries.Where(b=>b.Role=="contract"||b.Owner==N+"StepBody"||b.Owner==N+"GuardBody").All(b=>second.Binaries.Contains(b)),"composite edit preserves all other implementations and contract");
        Run(second,false,-1,"guard False");Run(second,true,21,"guard True\nstep 5\nstep 20");Oracle(21,"guard True\nstep 5\nstep 20");
        var broken=graph.DeepClone().AsObject();broken["nodes"]![1]!["graph"]!["edges"]![0]!["to"]="first";
        Write("graph.json",broken.ToJsonString());
        try{ws.CompileShared(N+"Evaluate","portable");throw new Exception("Malformed composite accepted");}
        catch(BuildError e){Check(e.Diagnostic.Code=="BLUEPRINT_NOT_READY"&&e.Message.Contains("GRAPH_CYCLE_PROFILE_UNSUPPORTED"),"nested graph rejected with original diagnostic");}
        var unsupported=graph.DeepClone().AsObject();unsupported["nodes"]![1]!["graph"]!["nodes"]![0]!["kind"]="code";
        Write("graph.json",unsupported.ToJsonString());
        try{ws.CompileShared(N+"Evaluate","portable");throw new Exception("Unsupported nested node accepted");}
        catch(InvalidOperationException e){Check(e.Message.Contains("only original synchronous call nodes"),"nested code record explicitly rejected");}
        Run(first,true,7,"guard True\nstep 5\nstep 6");Run(second,false,-1,"guard False");Run(second,true,21,"guard True\nstep 5\nstep 20");
        var authored=graph.DeepClone().AsObject();
        var leaf=authored["nodes"]![1]!["graph"]!["nodes"]![1]!.AsObject();
        leaf["kind"]="code";leaf.Remove("feature");leaf["implementation"]="box-second.node.json";
        string implSource=File.ReadAllText(Path.Combine(app,"Evaluate-body.celem"));
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=authored.DeepClone(),
            ["featureContracts"]=new JsonObject{[N+"Guard"]=File.ReadAllText(Path.Combine(app,"Guard.celem")),[N+"Step"]=File.ReadAllText(Path.Combine(app,"Step.celem"))},
            ["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implSource,"<fixture>").ParseElement()),["bodyTarget"]="common"
        });
        Check(definitions["state"]!.ToString()=="node-definitions","original authored node definition");
        var definition=definitions["nestedNodes"]!.AsArray().Single(n=>n!["id"]!.ToString()=="box/second");
        var record=new JsonObject{["schema"]=1,["node"]="second",["definitionHash"]=definition!["definitionHash"]!.DeepClone(),
            ["source"]="Console.WriteLine(\"authored \"+value);return value*3;"};
        Write("graph.json",authored.ToJsonString());Write("box-second.node.json",record.ToJsonString());
        var authoredCompilation=ws.CompileShared(N+"Evaluate","portable");
        Check(authoredCompilation.Success&&authoredCompilation.CompilerInvocations==2&&authoredCompilation.TargetCompileRequests==1,"authored graph and link only; original target validates node");
        var third=authoredCompilation.Closure!;
        Check(second.Binaries.Where(b=>b.Role=="contract"||b.Role=="implementation"&&b.Owner!=N+"EvaluateBody").All(b=>third.Binaries.Contains(b)),"authored node keeps other implementations");
        Run(third,false,-1,"guard False");Run(third,true,18,"guard True\nstep 5\nauthored 6");Oracle(18,"guard True\nstep 5\nauthored 6");
        var warm=ws.CompileShared(N+"Evaluate","portable");
        Check(warm.Success&&warm.CompilerInvocations==0&&warm.TargetCompileRequests==0&&warm.Closure!.Id==third.Id,"authored node warm compile zero");
        var badRecord=record.DeepClone().AsObject();badRecord["source"]="return missing_value;";
        Write("box-second.node.json",badRecord.ToJsonString());
        Run(third,true,18,"guard True\nstep 5\nauthored 6");
        var failed=ws.CompileShared(N+"Evaluate","portable");
        Check(!failed.Success&&failed.Closure is null&&failed.TargetCompileRequests==1,"invalid authored C# rejected only on explicit Compile");
        badRecord["source"]="int __fg_reserved=1;return __fg_reserved;";
        Write("box-second.node.json",badRecord.ToJsonString());
        failed=ws.CompileShared(N+"Evaluate","portable");
        Check(!failed.Success&&failed.Diagnostics.Contains("NODE_RESERVED_NAME"),"original authored node identifier validation retained");
        Run(third,true,18,"guard True\nstep 5\nauthored 6");
        var aliasGraph=authored.DeepClone().AsObject();
        var aliasNode=aliasGraph["nodes"]![1]!["graph"]!["nodes"]![1]!.DeepClone().AsObject();aliasNode["id"]="alias";
        aliasGraph["nodes"]![1]!["graph"]!["nodes"]!.AsArray().Add(aliasNode);Write("graph.json",aliasGraph.ToJsonString());
        try{ws.CompileShared(N+"Evaluate","portable");throw new Exception("Alias accepted");}
        catch(IOException e){Check(e.Message.Contains("one unlinked project-owned record"),"shared node path refused");}
        Write("graph.json",authored.ToJsonString());
        record["source"]="Console.WriteLine(\"authored \"+value);return value*4;";
        Write("box-second.node.json",record.ToJsonString());
        var fourth=Build(2);
        Run(fourth,true,24,"guard True\nstep 5\nauthored 6");Oracle(24,"guard True\nstep 5\nauthored 6");
        Run(third,true,18,"guard True\nstep 5\nauthored 6");
        ws.Dispose();
        using var reopened=new LegacyWorkspace(manifest,work);
        using var input=JsonDocument.Parse("[5,true]");
        Check(reopened.RunShared(fourth.Id,input.RootElement).Value.GetInt32()==24,"reopened authored composite closure");
        Console.WriteLine("PASS bounded branch/composite shared closure");
    }
    static void Check(bool value,string label){if(!value)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
