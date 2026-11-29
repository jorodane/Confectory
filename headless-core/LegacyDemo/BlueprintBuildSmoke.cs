using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class BlueprintBuildSmoke
{
    private const string A="Bp.App::", L="Bp.Lib::", M="Confectory.ObjectModel::";
    static JsonObject Sig(string result, params Parameter[] args)=>FeatureBlueprint.SignatureDocument(new(args.ToList(),result));
    static JsonObject Bind(string key,string value)=>new(){[key]=value};
    static JsonObject Edge(string from,string to,string port="next")=>new(){["from"]=from,["to"]=to,["port"]=port};
    static JsonObject Graph(string entry,JsonArray nodes,JsonArray edges,JsonObject exits)=>new()
    {
        ["schema"]=1,["profile"]=FeatureBlueprint.PropertyProfile,["entry"]=entry,["nodes"]=nodes,["edges"]=edges,["exits"]=exits
    };
    static JsonObject Code(string id,JsonObject sig,JsonObject args)=>new()
    {
        ["id"]=id,["kind"]="code",["control"]="next",["intent"]="Execute "+id,["signature"]=sig,["arguments"]=args,["implementation"]=id+".node.json"
    };
    static string Quote(string s)=>JsonSerializer.Serialize(s);
    public static void Run(string root,string targetManifest,string objectManifest)
    {
        if(Directory.Exists(root)&&Directory.EnumerateFileSystemEntries(root).Any())throw new IOException("Fresh directory required");
        string app=Path.Combine(root,"app"),lib=Path.Combine(root,"lib");
        Directory.CreateDirectory(app);Directory.CreateDirectory(lib);
        void Write(string dir,string file,string value)=>File.WriteAllText(Path.Combine(dir,file),value);
        string manifest=Path.Combine(app,"project.cproj");
        string feature=$"function {L}Evaluate (object target,int replacement,bool enabled) -> int {{ provide {L}Evaluate with {L}EvaluateBody; }}";
        string twice=$"function {L}Double (int value) -> int {{ provide {L}Double with {L}DoubleBody; }}";
        string objectRoot=Path.GetDirectoryName(Path.GetFullPath(objectManifest))!;
        var contracts=new JsonObject{[L+"Double"]=twice};
        foreach(string name in new[]{"Read","Write"})contracts[M+name]=File.ReadAllText(Path.Combine(objectRoot,name+".celem"));
        string Import(string id)=>$"import {id} as {FeatureBlueprint.ImportAlias(id)} "+new Parser(contracts[id]!.ToString(),"<contract>").ParseElement().Signature!.Format(false)+";";
        string implementation=$"implementation {L}EvaluateBody for {L}Evaluate (object target,int replacement,bool enabled) -> int {{ "+Import(M+"Read")+Import(M+"Write")+Import(L+"Double")+"blueprint common \"evaluate.graph.json\";}";
        Write(lib,"pack.cpack","pack Bp.Lib version \"1\" { dependency Confectory.ObjectModel version \"0.1.0\"; element Evaluate function \"evaluate.celem\"; element EvaluateBody implementation \"evaluate-body.celem\"; element Double function \"double.celem\"; element DoubleBody implementation \"double-body.celem\"; element Vitals schema \"vitals.celem\"; element Monster object \"monster.celem\"; }");
        Write(lib,"evaluate.celem",feature);Write(lib,"evaluate-body.celem",implementation);
        Write(lib,"double.celem",twice);
        Write(lib,"double-body.celem",$"implementation {L}DoubleBody for {L}Double (int value) -> int {{ body common \"double.csbody\"; }}");
        Write(lib,"double.csbody","Console.WriteLine(\"double \"+value);return value*2;");
        Write(lib,"vitals.celem",$"schema {L}Vitals {{ field health single general int; }}");
        Write(lib,"monster.celem",$"object {L}Monster {{ use schema {L}Vitals; data health = 999; }}");
        Write(app,"project.cproj","project Bp.App version \"1\" { standalone true; entry Bp.App::Main; registry Bp.Lib \"../lib/pack.cpack\"; dependency Bp.Lib version \"1\"; registry Confectory.Build.DotNet "+Quote(Path.GetFullPath(targetManifest))+"; dependency Confectory.Build.DotNet version \"0.1.0\"; registry Confectory.ObjectModel "+Quote(Path.GetFullPath(objectManifest))+"; dependency Confectory.ObjectModel version \"0.1.0\"; target portable Confectory.Build.DotNet::Portable; element Main function \"main.celem\"; element MainBody implementation \"main-body.celem\"; element CountedRead implementation \"counted.celem\"; element Settings object \"settings.celem\"; element SettingsSchema schema \"settings-schema.celem\"; always Bp.App::Settings; }");
        Write(app,"main.celem",$"function {A}Main () -> int {{ provide {A}Main with {A}MainBody; provide {M}Read with {A}CountedRead; }}");
        Write(app,"main-body.celem",$"implementation {A}MainBody for {A}Main () -> int {{ import {L}Evaluate as Evaluate (object,int,bool) -> int; import {M}Create as Create (string,string[],object[]) -> object; body common \"main.csbody\"; }}");
        Write(app,"counted.celem",$"implementation {A}CountedRead for {M}Read (object target,string owner,string field,string contractHash) -> object {{ import {M}Access as Access (object,string,string,string,object,bool) -> object; body common \"counted.csbody\"; }}");
        Write(app,"counted.csbody","Console.WriteLine(\"read\");return calls.Access.Invoke(target,owner,field,contractHash,null!,false);");
        Write(app,"settings-schema.celem",$"schema {A}SettingsSchema {{ field Count single general long; }}");
        Write(app,"settings.celem",$"object {A}Settings {{ use schema {A}SettingsSchema; data Count = 7; }}");
        var stats=new BuildStatistics();
        var registry=new Registry(manifest,new Documents("",stats,File.ReadAllBytes),stats);
        var descriptor=RuntimeObjectContracts.Describe(registry,L+"Monster");
        var field=descriptor["fields"]!.AsArray().Single(n=>n!["name"]!.ToString()=="health")!;
        string fieldId=field["id"]!.ToString();
        var write=Code("write",Sig("void",new("object","target"),new("int","value")),new(){["target"]=Bind("input","instance"),["value"]=Bind("input","replacement")});
        write["imports"]=new JsonArray(M+"Write");
        var read=new JsonObject{["id"]="read",["kind"]="property",["control"]="next",["intent"]="Read health at this node",["propertyOwner"]=L+"Monster",["field"]="health",["fieldContractHash"]=field["hash"]!.DeepClone(),["signature"]=Sig("int",new Parameter("object","target")),["arguments"]=new JsonObject{["target"]=Bind("input","instance")}};
        var call=new JsonObject{["id"]="call",["kind"]="call",["control"]="next",["intent"]="Double the read value",["feature"]=L+"Double",["signature"]=Sig("int",new Parameter("int","value")),["arguments"]=new JsonObject{["value"]=Bind("node","read")}};
        var child=Graph("write",new JsonArray(write,read,call),new JsonArray(Edge("write","read"),Edge("read","call"),Edge("call","exit:done")),new(){["done"]=Bind("node","call")});
        var guard=Code("guard",Sig("bool",new Parameter("bool","enabled")),new(){["enabled"]=Bind("input","enabled")});guard["control"]="branch";
        var composite=new JsonObject{["id"]="box",["kind"]="graph",["control"]="next",["intent"]="Explicit private write/read/call",["signature"]=Sig("int",new("object","instance"),new("int","replacement")),["arguments"]=new JsonObject{["instance"]=Bind("input","target"),["replacement"]=Bind("input","replacement")},["graph"]=child};
        var graph=Graph("guard",new JsonArray(guard,composite),new JsonArray(Edge("guard","box","true"),Edge("guard","exit:skip","false"),Edge("box","exit:done")),new(){["skip"]=new JsonObject{["constant"]=-1},["done"]=Bind("node","box")});
        graph["feature"]=L+"Evaluate";graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        foreach(var leaf in BlueprintTree.Nodes(graph).Where(e=>e.Node["kind"]!.ToString()=="code"))leaf.Node["implementation"]=leaf.Key.Replace('/','-')+".node.json";
        var request=new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),["featureContracts"]=contracts.DeepClone(),["propertyContracts"]=new JsonObject{[L+"Monster"]=descriptor.DeepClone()},["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<implementation>").ParseElement()),["bodyTarget"]="common"};
        var definitions=FeatureBlueprint.Execute(request);
        Check(definitions["state"]!.ToString()=="node-definitions","original node definitions");
        var all=definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]!.AsArray()).ToArray();
        var records=new Dictionary<string,JsonObject>();
        foreach(var pair in new Dictionary<string,string>{["guard"]="Console.WriteLine(\"guard \"+enabled);return enabled;",["box/write"]="Console.WriteLine(\"write \"+value);"+FeatureBlueprint.ImportAlias(M+"Write")+".Invoke(target,"+Quote(fieldId)+",value);"})
        {
            var def=all.Single(n=>n!["id"]!.ToString()==pair.Key)!;
            var record=new JsonObject{["schema"]=1,["node"]=pair.Key.Split('/')[^1],["definitionHash"]=def["definitionHash"]!.DeepClone(),["source"]=pair.Value};
            records[pair.Key]=record;Write(lib,pair.Key.Replace('/','-')+".node.json",record.ToJsonString());
        }
        Write(lib,"evaluate.graph.json",graph.ToJsonString());
        Write(app,"main.csbody","object o=calls.Create.Invoke("+Quote(descriptor.ToJsonString())+",new[]{"+Quote(fieldId)+"},new object[]{10});Console.WriteLine(\"result \"+calls.Evaluate.Invoke(null!,99,false));Console.WriteLine(\"result \"+calls.Evaluate.Invoke(o,20,true));Console.WriteLine(\"result \"+calls.Evaluate.Invoke(o,30,true));return 0;");
        string expected="guard False\nresult -1\nguard True\nwrite 20\nread\ndouble 20\nresult 40\nguard True\nwrite 30\nread\ndouble 30\nresult 60";
        string Revision()=>LegacyWorkspace.InspectSource(manifest).Revision;
        void Run(JsonObject report,string value)
        {
            var result=Processes.Run(report["run"]!.AsArray().Select(n=>n!.GetValue<string>()).ToArray());
            Check(result.ExitCode==0&&result.Stdout.Trim().Replace("\r\n","\n",StringComparison.Ordinal)==value,"actual ordered graph output");
        }
        var originals=Directory.GetFiles(app).Concat(Directory.GetFiles(lib)).ToDictionary(p=>p,File.ReadAllBytes);
        using (var incremental=new LegacyWorkspace(manifest,Path.Combine(root,"incremental")))
        {
            var compiled=incremental.CompileTyped(L+"Double",L+"DoubleBody","portable");
            Check(compiled.Success&&compiled.CompilerInvocations==1,"ordinary C# function still independently compiles");
            try { incremental.CompileTyped(L+"Evaluate",L+"EvaluateBody","portable"); throw new Exception("Expected explicit typed graph refusal"); }
            catch(InvalidOperationException) { Check(true,"graph function not accepted by independent typed compiler"); }
        }
        // The original public CompilePack seam accepts a singleton selection.
        // This is a compiler proof, not a runnable shared closure: physical
        // singleton assemblies still carry their owning pack assembly name.
        string latest=Path.Combine(app,".confectory","outputs","portable","latest.json");
        (JsonObject Artifact, BuildStatistics Stats) Selected()
        {
            var builder=new Builder(manifest,"portable");
            var implementation=builder.Registry.Effective(L+"EvaluateBody");
            var planner=new Planner(builder.Registry,"portable");
            planner.Bind(L+"Evaluate",L+"Evaluate");
            Check(planner.Bindings.Values.Any(b=>b.Implementation==implementation.Id),"original selected provider");
            var report=builder.CompilePack("Bp.Lib",new[]{implementation});
            return (report,builder.Statistics);
        }
        var single=Selected();
        Check(single.Stats.CompiledImplementations.SequenceEqual(new[]{L+"EvaluateBody"}),"singleton compile excludes imported and unrelated implementations");
        Check(single.Artifact["implementations"]!.AsArray().Single()!.ToString()==L+"EvaluateBody","singleton artifact includes selected implementation only");
        string singlePath=single.Artifact["assembly"]!.ToString();
        byte[] singleBytes=File.ReadAllBytes(singlePath);
        var warmSingle=Selected();
        Check(warmSingle.Artifact["key"]!.ToString()==single.Artifact["key"]!.ToString() &&
            warmSingle.Stats.CompiledImplementations.Count==0 && warmSingle.Stats.CompiledContracts.Count==0,
            "unchanged singleton compilation reuses assembly and contracts");
        var dependencyBuilder=new Builder(manifest,"portable");
        var dependency=dependencyBuilder.CompilePack("Bp.Lib",new[]{dependencyBuilder.Registry.Effective(L+"DoubleBody")});
        string dependencyPath=dependency["assembly"]!.ToString();
        byte[] dependencyBytes=File.ReadAllBytes(dependencyPath);
        Check(dependencyBuilder.Statistics.CompiledImplementations.SequenceEqual(new[]{L+"DoubleBody"}),"explicit dependency singleton compile");
        Check(singlePath!=dependencyPath &&
            System.Reflection.AssemblyName.GetAssemblyName(singlePath).FullName==
            System.Reflection.AssemblyName.GetAssemblyName(dependencyPath).FullName,
            "distinct singleton payloads have the same pack CLR identity");
        Check(!File.Exists(latest),"singleton proof does not publish executable");
        var build=LegacyFinalBuild.Build(manifest,"portable",Revision());
        Run(build,expected);
        var receipt=build["blueprints"]![L+"EvaluateBody"]!;
        Check(receipt["compilerValidated"]!.GetValue<bool>()&&receipt["profile"]!.ToString()==FeatureBlueprint.PropertyProfile,"original lowering and compiler receipt");
        Check(receipt["inputs"]!.AsArray().Any(n=>n!["path"]!.ToString().EndsWith("box-write.node.json",StringComparison.Ordinal)),"private leaf observed");
        Check(originals.All(p=>File.ReadAllBytes(p.Key).SequenceEqual(p.Value)),"graph and source bytes unchanged");
        var oracle=new Builder(manifest,"portable").Build("");
        Run(oracle,expected);
        Check(oracle["key"]!.ToString()==build["key"]!.ToString()&&oracle["implementationArtifacts"]!.ToJsonString()==build["implementationArtifacts"]!.ToJsonString(),"matches original Builder key and physical artifacts");
        byte[] prior=File.ReadAllBytes(latest);
        void Reject(string code,string? detail=null)
        {
            try{Selected();throw new Exception("Expected singleton graph refusal");}
            catch(BuildError e){Check(e.Diagnostic.Code==code,"singleton compiler diagnostic agrees");}
            Check(File.ReadAllBytes(singlePath).SequenceEqual(singleBytes),"failed singleton compile preserves prior assembly bytes");
            string message;
            try{LegacyFinalBuild.Build(manifest,"portable",Revision());throw new Exception("Expected graph refusal");}
            catch(BuildError e)
            {
                Check(e.Diagnostic.Code==code && (detail is null || e.Message.Contains(detail,StringComparison.Ordinal)),
                    "legacy diagnostic "+code+(detail is null?"":" / "+detail));
                message=e.Message;
            }
            try{new Builder(manifest,"portable").Build("");throw new Exception("Expected original Builder refusal");}
            catch(BuildError e){Check(e.Diagnostic.Code==code && (code=="TARGET_FAILURE" || e.Message==message),"original Builder diagnostic agrees");}
            Check(File.ReadAllBytes(latest).SequenceEqual(prior),"failed Build keeps latest successful report");
            Run(build,expected);
        }
        var malformed=graph.DeepClone().AsObject();malformed["edges"]![0]!["to"]="guard";
        Write(lib,"evaluate.graph.json",malformed.ToJsonString());Reject("BLUEPRINT_NOT_READY","GRAPH_CYCLE_PROFILE_UNSUPPORTED");
        malformed=graph.DeepClone().AsObject();malformed["exits"]!["done"]=new JsonObject{["constant"]="invalid"};
        Write(lib,"evaluate.graph.json",malformed.ToJsonString());Reject("BLUEPRINT_NOT_READY");
        Write(lib,"evaluate.graph.json",graph.ToJsonString());
        var invalid=records["box/write"].DeepClone().AsObject();invalid["source"]="return missing_value;";
        Write(lib,"box-write.node.json",invalid.ToJsonString());Reject("TARGET_FAILURE");
        Write(lib,"box-write.node.json",records["box/write"].ToJsonString());
        using var doc=JsonDocument.Parse("9");
        var save=DirectScalarSave.Save(manifest,A+"Settings","Count",doc.RootElement,Revision());
        Check(save.Changed&&File.ReadAllBytes(latest).SequenceEqual(prior),"ordinary Save does not publish a build");
        var dataBuild=LegacyFinalBuild.Build(manifest,"portable",Revision());Run(dataBuild,expected);
        Check((dataBuild["statistics"]!["targetInvocations"]?["compile-pack"]?.GetValue<int>()??0)==0,"data-only final Build reuses implementation packs");
        var changed=records["box/write"].DeepClone().AsObject();
        changed["source"]=changed["source"]!.ToString().Replace(",value);",",value+1);",StringComparison.Ordinal);
        Write(lib,"box-write.node.json",changed.ToJsonString());
        var changedSingle=Selected();
        Check(changedSingle.Stats.CompiledImplementations.SequenceEqual(new[]{L+"EvaluateBody"}) &&
            changedSingle.Stats.CompiledContracts.Count==0 &&
            changedSingle.Artifact["key"]!.ToString()!=single.Artifact["key"]!.ToString(),
            "changed graph node compiles selected implementation only");
        Check(File.ReadAllBytes(singlePath).SequenceEqual(singleBytes),"changed singleton keeps prior assembly");
        var warmDependency=new Builder(manifest,"portable");
        var reusedDependency=warmDependency.CompilePack("Bp.Lib",new[]{warmDependency.Registry.Effective(L+"DoubleBody")});
        Check(warmDependency.Statistics.CompiledImplementations.Count==0 && warmDependency.Statistics.CompiledContracts.Count==0 &&
            reusedDependency["key"]!.ToString()==dependency["key"]!.ToString() &&
            File.ReadAllBytes(dependencyPath).SequenceEqual(dependencyBytes),"unchanged C# dependency singleton reused");
        var nodeBuild=LegacyFinalBuild.Build(manifest,"portable",Revision());
        Run(nodeBuild,expected.Replace("double 20\nresult 40","double 21\nresult 42",StringComparison.Ordinal).Replace("double 30\nresult 60","double 31\nresult 62",StringComparison.Ordinal));
        Check(nodeBuild["statistics"]!["compiledPacks"]!.AsArray().Single()!.ToString()=="Bp.Lib" &&
            nodeBuild["statistics"]!["compiledContractPacks"]!.AsArray().Count==0,"node body edit rebuilds only owning implementation pack");
        Run(build,expected);
        Console.WriteLine("PASS existing Blueprint branch/composite/typed property and C# execution");
    }
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("PASS "+label);}
}
