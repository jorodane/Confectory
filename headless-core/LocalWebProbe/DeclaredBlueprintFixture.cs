using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Emits a disposable normal-format fixture for the acceptance harness.
internal static partial class DeclaredBlueprintFixture
{
    public static void Write() => Console.WriteLine(JsonSerializer.Serialize(Files()));
    public static void WriteNominal()
    {
        const string ns="Integrated.App";
        var signature=new FunctionSignature([
            new(InformationStructs.Type(ns+"::Mood"),"mood"),
            new(InformationStructs.Type(ns+"::Twin"),"twin"),
            new(InformationReferences.Type(ns+"::Infoa"),"first"),
            new(InformationReferences.Type(ns+"::Infob"),"second"),
            new(InformationStructs.Type(ns+"::Rules"),"rules"),
            new(InformationStructs.Type(ns+"::Payload"),"payload")],InformationStructs.Type(ns+"::Mood"));
        var files=Files(false,ns,"Relay","RelayBody","relay",signature,"return mood;");
        // Exercise a real bound instance. Its live value differs from the
        // declaration datum, and the foreign object has an identical field.
        const string schema=ns+"::Infoa",actor=ns+"::Actor";
        files["infoa.celem"]=$"schema {schema} {{ field Count single general int; }}";
        files["actor.celem"]=$"object {actor} {{ use schema {schema}; data Count = 999; }}";
        const string hub=ns+"::Hub",party=ns+"::Party";
        files["hub.celem"]=$"schema {hub} {{ field Leader single reference {schema}; field Members multiple reference {schema}; }}";
        files["party.celem"]=$"object {party} {{ use schema {hub}; }}";
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"live-choices-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();
        var registry=new Registry(Path.Combine(root,"project.cproj"),new Documents("",stats,path=>Encoding.UTF8.GetBytes(
            Path.GetFileName(path)=="project.cproj"?"""
                project Integrated.App version "1" {
                  standalone true; element Party object "party.celem"; element Hub schema "hub.celem"; element Actor object "actor.celem"; element Infoa schema "infoa.celem";
                }
                """:files[Path.GetFileName(path)])),stats);
        var owner=RuntimeObjectContracts.Describe(registry,actor);
        var reference=RuntimeObjectContracts.DescribeReference(registry,schema);
        files["spawn.csbody"]=$$"""
            var actor=calls.Create.Invoke({{JsonSerializer.Serialize(owner.ToJsonString())}},new string[]{"Integrated.App::Infoa/field:Count"},new object[]{37});
            return {{InformationReferences.Type(schema)}}.Bind(actor,{{JsonSerializer.Serialize(reference.ToJsonString())}});
            """;
        files["wrap.csbody"]=$$"""
            var party=calls.Create.Invoke({{JsonSerializer.Serialize(RuntimeObjectContracts.Describe(registry,party).ToJsonString())}},
                new string[]{"Integrated.App::Hub/field:Leader","Integrated.App::Hub/field:Members"},new object[]{hero.Target,new object[]{hero.Target} });
            return {{InformationReferences.Type(hub)}}.Bind(party,{{JsonSerializer.Serialize(RuntimeObjectContracts.DescribeReference(registry,hub).ToJsonString())}});
            """;
        Console.WriteLine(JsonSerializer.Serialize(files));
    }

    internal static Dictionary<string,string> PlainIo(bool localActions=false)
    {
        const string featureId="Integrated.App::First",implementationId="Integrated.App::FirstBody";
        const string feature="function "+featureId+" (ref int n, out int total) -> int { provide "+featureId+" with "+implementationId+"; }";
        const string implementation="implementation "+implementationId+" for "+featureId+" (ref int n, out int total) -> int { blueprint common \"alpha/graph.json\"; }";
        var graph=JsonNode.Parse("""
        {
          "schema":1,"profile":"sync-acyclic-nested-v1","entry":"seed",
          "locals":[
            {"id":"counter","name":"Counter","type":"int","initial":{"constant":3}},
            {"id":"borrowed","name":"Borrowed","type":"int","source":{"input":"n"}}
          ],
          "nodes":[
            {"id":"seed","kind":"code","control":"next","intent":"Snapshot","implementation":"seed.node.json",
             "signature":{"args":[{"name":"x","type":"int"}],"return":"int"},"arguments":{"x":{"local":"counter"}}},
            {"id":"assign","kind":"set","control":"next","intent":"Set borrowed","local":"borrowed",
             "signature":{"args":[{"name":"value","type":"int"}],"return":"void"},"arguments":{"value":{"constant":8}}},
            {"id":"out_total","kind":"export","control":"next","intent":"Export total","output":"total",
             "signature":{"args":[{"name":"value","type":"int"}],"return":"void"},"arguments":{"value":{"local":"borrowed"}}}
          ],
          "edges":[{"from":"seed","to":"assign","port":"next"},{"from":"assign","to":"out_total","port":"next"},{"from":"out_total","to":"exit:return","port":"next"}],
          "exits":{"return":{"node":"seed"}}
        }
        """)!.AsObject();
        if(localActions)
        {
            var next=graph["nodes"]![0]!.DeepClone();
            next["id"]="follow";next["implementation"]="follow.node.json";
            next["arguments"]!["x"]=new JsonObject{["node"]="seed"};
            graph["nodes"]!.AsArray().Insert(1,next);
            graph["edges"]![0]!["to"]="follow";
            graph["edges"]!.AsArray().Insert(1,new JsonObject{["from"]="follow",["port"]="next",["to"]="assign"});
            graph["exits"]!["return"]!["node"]="follow";
        }
        graph["feature"]=featureId;graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),
            ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),
            ["bodyTarget"]="common"
        });
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        string Code(string id,string source)=>JsonSerializer.Serialize(new{schema=1,node=id,
            definitionHash=definitions["nodes"]!.AsArray().Single(node=>node?["id"]?.ToString()==id)!["definitionHash"]!.GetValue<string>(),source});
        var files=new Dictionary<string,string>
        {
            ["alpha/pair.celem"]=feature,["alpha/pair-body.celem"]=implementation,["alpha/graph.json"]=graph.ToJsonString(),
            ["alpha/seed.node.json"]=Code("seed",localActions?"return x + 1;":"return x;")
        };
        if(localActions)files.Add("alpha/follow.node.json",Code("follow","return x + 1;"));
        return files;
    }

    internal static Dictionary<string,string> NativeNestedRef()
    {
        const string id="Integrated.App::First",implementation="Integrated.App::FirstBody";
        string feature=$"function {id} (ref int n, out int total) -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} (ref int n, out int total) -> int {{ blueprint common \"alpha/graph.json\"; }}";
        var signature=JsonNode.Parse("""{"args":[{"name":"n","type":"int","mode":"ref"},{"name":"total","type":"int","mode":"out"}],"return":"int"}""")!.AsObject();
        var args=new JsonObject{["n"]=new JsonObject{["input"]="n"}};
        JsonObject Export(string from)=>new(){["id"]="return",["kind"]="export",["control"]="next",["intent"]="Keep typed result",["output"]="return",
            ["signature"]=new JsonObject{["args"]=new JsonArray(new JsonObject{["name"]="value",["type"]="int"}),["return"]="void"},
            ["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]=from}}};
        var leaf=new JsonObject{["id"]="work",["kind"]="code",["control"]="next",["intent"]="Use exact caller storage",
            ["signature"]=signature.DeepClone(),["arguments"]=args.DeepClone(),["implementation"]="work.node.json",["forwardCallerStorage"]=true};
        var inner=new JsonObject{["schema"]=1,["profile"]=FeatureBlueprint.SwitchProfile,["entry"]="work",
            ["nodes"]=new JsonArray(leaf,Export("work")),["edges"]=new JsonArray(new JsonObject{["from"]="work",["port"]="next",["to"]="return"}),["exits"]=new JsonObject()};
        var group=new JsonObject{["id"]="group",["kind"]="graph",["control"]="next",["intent"]="Native existing private frame",
            ["signature"]=signature.DeepClone(),["arguments"]=args.DeepClone(),["graph"]=inner,["forwardCallerStorage"]=true};
        var graph=new JsonObject{["schema"]=1,["profile"]=FeatureBlueprint.SwitchProfile,["feature"]=id,
            ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<nested-ref-fixture>").ParseElement()),["entry"]="group",
            ["nodes"]=new JsonArray(group),["edges"]=new JsonArray(new JsonObject{["from"]="group",["port"]="next",["to"]="exit:return"}),
            ["exits"]=new JsonObject{["return"]=new JsonObject{["node"]="group"}}};
        var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),
            ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(source,"<nested-ref-fixture>").ParseElement()),["bodyTarget"]="common"});
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        string hash=definitions["nestedNodes"]!.AsArray().Single(row=>row?["id"]?.ToString()=="group/work")!["definitionHash"]!.GetValue<string>();
        return new(){["alpha/pair.celem"]=feature,["alpha/pair-body.celem"]=source,["alpha/graph.json"]=graph.ToJsonString(),
            ["alpha/work.node.json"]=JsonSerializer.Serialize(new{schema=1,node="work",definitionHash=hash,source="n += 5; total = n * 2; return total + n;"})};
    }

    internal static Dictionary<string,string> NativeSwitch()
    {
        const string id="Integrated.App::First",implementation="Integrated.App::FirstBody";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"alpha/graph.json\"; }}";
        var graph=JsonNode.Parse("""
        {
          "schema":1,"profile":"sync-acyclic-switch-v1","entry":"choose",
          "nodes":[
            {"id":"choose","kind":"code","control":"switch","intent":"Choose route","implementation":"choose.node.json",
             "signature":{"args":[],"return":"void"},"arguments":{},
             "executionEnum":{"primary":"next","members":[{"id":"next","name":"None","value":0},{"id":"yes","name":"Yes","value":1},{"id":"no","name":"No","value":2}]}},
            {"id":"yes","kind":"code","control":"next","branchOwner":"choose","intent":"Yes route","implementation":"yes.node.json","signature":{"args":[],"return":"void"},"arguments":{}},
            {"id":"no","kind":"code","control":"next","branchOwner":"choose","intent":"No route","implementation":"no.node.json","signature":{"args":[],"return":"void"},"arguments":{}},
            {"id":"after","kind":"code","control":"next","intent":"Continuation","implementation":"after.node.json","signature":{"args":[],"return":"void"},"arguments":{}}
          ],
          "edges":[{"from":"choose","to":"after","port":"next"},{"from":"choose","to":"yes","port":"case:yes"},{"from":"choose","to":"no","port":"case:no"},
                   {"from":"yes","to":"return:choose","port":"next"},{"from":"no","to":"return:choose","port":"next"},{"from":"after","to":"exit:return","port":"next"}],
          "exits":{"return":{"constant":0}}
        }
        """)!.AsObject();
        return RootFiles(id,feature,source,"alpha/graph.json","alpha/pair.celem","alpha/pair-body.celem",
            graph,new(){["choose"]="return Result.Yes;",["yes"]="Console.WriteLine(\"switch-yes\"); return;",["no"]="Console.WriteLine(\"switch-no\"); return;",["after"]="Console.WriteLine(\"switch-after\"); return;"});
    }

    internal static Dictionary<string,string> NativePublicReturn()
    {
        const string id="Integrated.App::First",implementation="Integrated.App::FirstBody";
        var metadata=new JsonObject{["schema"]=1,["branches"]=new JsonArray(
            new JsonObject{["id"]="success",["name"]="완료",["value"]=7},
            new JsonObject{["id"]="failure",["name"]="실패",["value"]=13})};
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; value blueprintExecutionBranches = {JsonSerializer.Serialize(metadata.ToJsonString())}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"alpha/graph.json\"; }}";
        var graph=JsonNode.Parse("""
            {"schema":2,"profile":"sync-acyclic-switch-v1","executionExitMode":true,"entry":"action",
             "nodes":[{"id":"action","kind":"code","control":"next","intent":"Original public action","implementation":"action.node.json","signature":{"args":[],"return":"void"},"arguments":{}}],
             "edges":[{"from":"action","to":"exit:done","port":"next"}],
             "exits":{"done":{"executionBranch":"success","value":{"constant":17}}}}
            """)!.AsObject();
        return RootFiles(id,feature,source,"alpha/graph.json","alpha/pair.celem","alpha/pair-body.celem",graph,
            new(){["action"]="Console.WriteLine(\"public-action\"); return;"});
    }

    internal static Dictionary<string,string> NativeEntrySync()
    {
        const string id="Integrated.App::Start",implementation="Integrated.App::StartBody";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"entry.graph.json\"; }}";
        var graph=JsonNode.Parse("""
            {"schema":1,"profile":"sync-acyclic-switch-v1","entry":"action",
             "nodes":[{"id":"action","kind":"code","control":"next","intent":"Explicit entry action","implementation":"entry.node.json","signature":{"args":[],"return":"int"},"arguments":{}}],
             "edges":[{"from":"action","to":"exit:return","port":"next"}],"exits":{"return":{"node":"action"}}}
            """)!.AsObject();
        return RootFiles(id,feature,source,"entry.graph.json","start.celem","start-body.celem",graph,new(){["action"]="return 0;"});
    }

    internal static Dictionary<string,string> NativeAsync(bool nestedRoutes=false)
    {
        const string id="Integrated.App::Start",implementation="Integrated.App::StartBody";
        string metadata=JsonSerializer.Serialize(JsonSerializer.Serialize(new{schema=1,completion="completion"}));
        string feature=$"function {id} () -> int {{ value blueprintAsync = {metadata}; provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"async.graph.json\"; }}";
        var graph=JsonNode.Parse("""
        {
          "schema":1,"profile":"async-acyclic-switch-v1","entry":"task",
          "nodes":[{"id":"task","kind":"code","control":"next","async":true,"intent":"Await work","implementation":"task.node.json",
            "signature":{"args":[],"return":"int"},"arguments":{}},
            {"id":"complete_a","kind":"code","control":"next","branchOwner":"task","intent":"Completion A","implementation":"complete_a.node.json","signature":{"args":[],"return":"void"},"arguments":{}},
            {"id":"complete_b","kind":"code","control":"next","branchOwner":"task","intent":"Completion B","implementation":"complete_b.node.json","signature":{"args":[],"return":"void"},"arguments":{}},
            {"id":"continuation","kind":"code","control":"next","intent":"Continuation","implementation":"continuation.node.json","signature":{"args":[],"return":"void"},"arguments":{}}],
          "edges":[{"from":"task","to":"continuation","port":"next"},{"from":"task","to":"complete_a","port":"completion"},
                   {"from":"complete_a","to":"return:task","port":"next"},{"from":"complete_b","to":"return:task","port":"next"},{"from":"continuation","to":"exit:return","port":"next"}],
          "exits":{"return":{"node":"task"}}
        }
        """)!.AsObject();
        var bodies=new Dictionary<string,string>
        {["task"]="Console.WriteLine(\"async-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"async-after\"); return 0;",["complete_a"]="Console.WriteLine(\"completion-a\"); return;",["complete_b"]="Console.WriteLine(\"completion-b\"); return;",["continuation"]="Console.WriteLine(\"async-continuation\"); return;"};
        if(nestedRoutes)
        {
            // A completion child can itself own a completion branch. Reuse
            // captions across both levels, never IDs within this graph.
            var nodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
            JsonNode Node(string id)=>nodes.Single(n=>n!["id"]!.ToString()==id)!;
            Node("complete_a")["async"]=true;
            bodies["complete_a"]="await global::System.Threading.Tasks.Task.Delay(5); Console.WriteLine(\"completion-a\"); return;";
            foreach(var (childId,template,owner) in new[]{("nested_done","complete_a","complete_a"),("nested_next","continuation","task")})
            {
                var n=Node(template).DeepClone();n["id"]=childId;n["implementation"]=childId+".node.json";n["branchOwner"]=owner;
                nodes.Add(n);bodies[childId]=(childId=="nested_done"?"await global::System.Threading.Tasks.Task.Delay(5); ":"")+"Console.WriteLine(\""+childId+"\"); return;";
                edges.Add(new JsonObject{["from"]=childId,["port"]="next",["to"]="return:"+owner});
            }
            edges.Single(e=>e!["from"]!.ToString()=="complete_a")!["to"]="nested_next";
            edges.Add(new JsonObject{["from"]="complete_a",["port"]="completion",["to"]="nested_done"});
        }
        return RootFiles(id,feature,source,"async.graph.json","start.celem","start-body.celem",graph,bodies);
    }

    // Test-only native reusable target graph fixture. Each target owns a
    // separate physical graph and node records, with the real target
    // context passed to the existing native definition generator.
    internal static void WriteReusableAsyncVariants()
    {
        const string ns="Reuse.Flows",id=ns+"::Run",implementation=ns+"::RunBody";
        string metadata=JsonSerializer.Serialize(JsonSerializer.Serialize(new{schema=1,completion="completion"}));
        string feature=$"function {id} () -> int {{ value blueprintAsync = {metadata}; provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"common/graph.json\"; blueprint windows \"windows/graph.json\"; blueprint linux \"linux/graph.json\"; }}";
        var template=NativeAsync();
        var files=new Dictionary<string,string>{{"run.celem",feature},{"run-body.celem",source}};
        foreach(string target in new[]{"common","windows","linux"})
        {
            var graph=JsonNode.Parse(template["async.graph.json"])!.AsObject();
            var bodies=new Dictionary<string,string>();
            foreach(var node in graph["nodes"]!.AsArray())
            {
                string name=node!["id"]!.GetValue<string>();
                bodies[name]=name=="task"?$"Console.WriteLine(\"{target}-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"{target}-after\"); return 0;":
                    JsonNode.Parse(template[name+".node.json"])!["source"]!.GetValue<string>();
            }
            foreach(var row in RootFiles(id,feature,source,target+"/graph.json","run.celem","run-body.celem",graph,bodies,target))
                if(row.Key is not ("run.celem" or "run-body.celem"))files.Add(row.Key,row.Value);
        }
        Console.WriteLine(JsonSerializer.Serialize(files.ToDictionary(row=>row.Key,row=>System.Text.Encoding.UTF8.GetBytes(row.Value),StringComparer.Ordinal)));
    }

    internal static void WriteLocalSerialVariants(bool managed=false)
    {
        string id=managed?"Integrated.Lib::Variant":"Integrated.App::Start",implementation=id+"Body";
        string featureFile=managed?"variant.celem":"start.celem",implementationFile=managed?"variant-body.celem":"start-body.celem";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"variant-common/graph.json\"; blueprint windows \"variant-windows/graph.json\"; blueprint linux \"variant-linux/graph.json\"; }}";
        var files=new Dictionary<string,string>{{featureFile,feature},{implementationFile,source}};
        foreach(string target in new[]{"common","windows","linux"})
        {
            var graph=JsonNode.Parse("""
            {"schema":1,"profile":"sync-acyclic-nested-v1","entry":"result",
             "nodes":[{"id":"result","kind":"code","control":"next","intent":"Result","implementation":"result.node.json","signature":{"args":[],"return":"int"},"arguments":{}}],
             "edges":[{"from":"result","to":"exit:return","port":"next"}],"exits":{"return":{"node":"result"}}}
            """)!.AsObject();
            foreach(var row in RootFiles(id,feature,source,"variant-"+target+"/graph.json",featureFile,implementationFile,graph,new()
                {["result"]=$"Console.WriteLine(\"{target}-original\"); return 0;"},target))
                if(row.Key!=featureFile&&row.Key!=implementationFile)files.Add(row.Key,row.Value);
        }
        Console.WriteLine(JsonSerializer.Serialize(files.ToDictionary(row=>row.Key,row=>System.Text.Encoding.UTF8.GetBytes(row.Value),StringComparer.Ordinal)));
    }

    internal static void WriteReusableLifecycleCaller()
    {
        const string id="Integrated.App::Forward",implementation="Integrated.App::ForwardBody";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"forward/graph.json\"; }}";
        var graph=JsonNode.Parse("""
            {"schema":1,"profile":"sync-acyclic-nested-v1","entry":"result",
             "nodes":[{"id":"result","kind":"code","control":"next","intent":"Initial result","implementation":"result.node.json","signature":{"args":[],"return":"int"},"arguments":{}}],
             "edges":[{"from":"result","to":"exit:return","port":"next"}],"exits":{"return":{"node":"result"}}}
            """)!.AsObject();
        var files=RootFiles(id,feature,source,"forward/graph.json","forward.celem","forward-body.celem",graph,new(){["result"]="return 0;"});
        Console.WriteLine(JsonSerializer.Serialize(files.ToDictionary(row=>row.Key,row=>System.Text.Encoding.UTF8.GetBytes(row.Value),StringComparer.Ordinal)));
    }

    internal static void WriteReusableLifecycleVariants()
    {
        const string id="Reuse.Variants::Evaluate",implementation="Reuse.Variants::EvaluateBody";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"variant-common/graph.json\"; blueprint windows \"variant-windows/graph.json\"; blueprint linux \"variant-linux/graph.json\"; }}";
        var files=new Dictionary<string,string>{{"feature.celem",feature},{"implementation.celem",source}};
        foreach(var (target,value) in new[]{("common",11),("windows",22),("linux",33)})
        {
            var graph=JsonNode.Parse("""
                {"schema":1,"profile":"sync-acyclic-nested-v1","entry":"result",
                 "nodes":[{"id":"result","kind":"code","control":"next","implementation":"result.node.json","signature":{"args":[],"return":"int"},"arguments":{}}],
                 "edges":[{"from":"result","to":"exit:return","port":"next"}],"exits":{"return":{"node":"result"}}}
                """)!.AsObject();
            graph["nodes"]![0]!["intent"]=target+" result";
            foreach(var row in RootFiles(id,feature,source,"variant-"+target+"/graph.json","feature.celem","implementation.celem",graph,new()
                {["result"]="return "+value+";"},target))
                if(row.Key is not ("feature.celem" or "implementation.celem"))files.Add(row.Key,row.Value);
        }
        Console.WriteLine(JsonSerializer.Serialize(files.ToDictionary(row=>row.Key,row=>System.Text.Encoding.UTF8.GetBytes(row.Value),StringComparer.Ordinal)));
    }

    internal static void WriteReusableLive()
    {
        const string id="Reuse.Live::Compute",implementation="Reuse.Live::ComputeBody";
        string feature=$"function {id} () -> int {{ use object Reuse.Live::Counter; use object Reuse.Live::Render; provide {id} with {implementation}; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ blueprint common \"graph/graph.json\"; }}";
        var graph=JsonNode.Parse("""
        {"schema":1,"profile":"sync-acyclic-nested-v1","entry":"result",
         "nodes":[{"id":"result","kind":"code","control":"next","intent":"Reusable result","implementation":"result.node.json","signature":{"args":[],"return":"int"},"arguments":{}}],
         "edges":[{"from":"result","to":"exit:return","port":"next"}],"exits":{"return":{"node":"result"}}}
        """)!.AsObject();
        var files=RootFiles(id,feature,source,"graph/graph.json","compute.celem","compute-body.celem",graph,new()
        {["result"]="Console.WriteLine(\"reusable graph run\"); return 57;"});
        Console.WriteLine(JsonSerializer.Serialize(files.ToDictionary(row=>row.Key,row=>System.Text.Encoding.UTF8.GetBytes(row.Value),StringComparer.Ordinal)));
    }

    internal static Dictionary<string,string> ImportedCall(bool wrapper=false)
    {
        const string id="Integrated.App::Start",implementation=id+"Body",called="Integrated.App::Bonus";
        string feature=$"function {id} () -> int {{ provide {id} with {implementation}; }}";
        string callee=$"function {called} (int amount, out int count) -> int {{ provide {called} with {called}Body; value editorArgumentNames = {JsonSerializer.Serialize(JsonSerializer.Serialize(new{amount="수량",count="개수"}))}; value editorReturnName = \"합계\"; }}";
        string source=$"implementation {implementation} for {id} () -> int {{ import {called} as {FeatureBlueprint.ImportAlias(called)} (int, out int) -> int; blueprint common \"call.graph.json\"; }}";
        var graph=JsonNode.Parse("""
        {"schema":1,"profile":"sync-acyclic-implicit-out-v1","entry":"invoke",
         "nodes":[{"id":"invoke","kind":"call","control":"next","intent":"Invoke known function","feature":"Integrated.App::Bonus",
           "signature":{"args":[{"name":"provided","type":"int"},{"name":"reported","type":"int","mode":"out"}],"return":"int"},"arguments":{"provided":{"constant":7}}},
          {"id":"display","kind":"code","control":"next","intent":"Print results","implementation":"call-display.node.json",
           "signature":{"args":[{"name":"result","type":"int"},{"name":"count","type":"int"}],"return":"int"},
           "arguments":{"result":{"node":"invoke"},"count":{"node":"invoke","output":"reported"}}}],
         "edges":[{"from":"invoke","to":"display","port":"next"},{"from":"display","to":"exit:return","port":"next"}],
         "exits":{"return":{"node":"display"}}}
        """)!.AsObject();
        if(wrapper)
        {
            graph["profile"]=FeatureBlueprint.MethodsProfile;
            var after=BlueprintCallAfter.Prepare(new Parser(callee,"<wrapper-fixture>").ParseElement(),
                source:"return Add(@originalResult);",helpers:"private static int Add(int value) { return value + 1; }");
            graph["nodes"]![0]!["postCall"]=new JsonObject{["contractHash"]=after["contractHash"]!.DeepClone(),
                ["source"]=after["source"]!.DeepClone(),["helpers"]=after["helpers"]!.DeepClone()};
        }
        var files=RootFiles(id,feature,source,"call.graph.json","start.celem","start-body.celem",graph,
            new(){["display"]="Console.WriteLine(result + \"/\" + count); return 0;"},featureContracts:new(){[called]=callee});
        files["bonus.celem"]=callee;
        files["bonus-body.celem"]=$"implementation {called}Body for {called} (int amount, out int count) -> int {{ body common \"bonus.csbody\"; }}";
        files["bonus.csbody"]="count=amount; return amount+1;";
        return files;
    }

    internal static Dictionary<string,string> ScopedNestedCopy()
    {
        const string id="Integrated.Lib::Workslot",implementation="Integrated.Lib::GraphDonor";
        string feature=$"function {id} (int value) -> int {{ }}";
        string source=$"implementation {implementation} for {id} (int value) -> int {{ blueprint common \"work.graph.json\"; }}";
        var graph=CompoundDraft.Read();
        graph["feature"]=id;graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        graph["nodes"]![1]!["id"]="group";graph["edges"]![0]!["to"]="group";graph["edges"]![1]!["from"]="group";
        graph["nodes"]![0]!["signature"]=new JsonObject{["args"]=new JsonArray(new JsonObject{["name"]="v",["type"]="int"}),["return"]="int"};
        graph["nodes"]![0]!["arguments"]=new JsonObject{["v"]=new JsonObject{["input"]="value"}};
        foreach(var entry in BlueprintTree.Nodes(graph))entry.Node["intent"]="Owned "+entry.Key;
        var definitions=FeatureBlueprint.Execute(new JsonObject{
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),["featureContracts"]=new JsonObject(),
            ["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(source,"<fixture>").ParseElement()),["bodyTarget"]="common"});
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        var rows=definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray()??new JsonArray()).ToDictionary(row=>row!["id"]!.GetValue<string>());
        var files=new Dictionary<string,string>{{"lib/work.celem",feature},{"lib/work-body.celem",source},{"lib/work.graph.json",graph.ToJsonString()}};
        foreach(var entry in BlueprintTree.Nodes(graph).Where(row=>row.Node["kind"]?.ToString()=="code"))
        {
            string text=entry.Key switch{"before"=>"return v + 2;","group/inner"=>"Console.WriteLine(\"inner-old\"); return;","group/tail"=>"Console.WriteLine(\"tail-old\"); return;",_=>"return;"};
            files.Add("lib/"+entry.Node["implementation"]!.GetValue<string>(),new JsonObject{["schema"]=1,["node"]=entry.Node["id"]!.DeepClone(),
                ["definitionHash"]=rows[entry.Key]!["definitionHash"]!.DeepClone(),["source"]=text}.ToJsonString());
        }
        files["lib/work-rules.celem"]=$"module Integrated.Lib::Rules {{ require {id} (int) -> int; default {id} with {implementation}; }}";
        return files;
    }

    internal static Dictionary<string,string> ScopedGraphCopy(bool variants=false,bool closed=false,bool methods=false)
    {
        const string id="Integrated.Lib::Workslot",implementation="Integrated.Lib::GraphDonor",called="Integrated.Lib::Scale";
        string feature=$"function {id} (int value) -> int {{ }}";
        string callee=$"function {called} (int amount, out int extra) -> int {{ provide {called} with {called}Body; }}";
        string source=$"implementation {implementation} for {id} (int value) -> int {{ import {called} as {FeatureBlueprint.ImportAlias(called)} (int, out int) -> int; "+
            (variants?string.Join(" ",new[]{"common","windows","linux"}.Select(target=>$"blueprint {target} \"work-{target}/graph.json\";")):"blueprint common \"work.graph.json\";")+" }";
        var graph=JsonNode.Parse("""
        {"schema":1,"profile":"sync-acyclic-implicit-out-v1","entry":"seed",
         "nodes":[{"id":"seed","kind":"code","control":"next","intent":"Seed","implementation":"work-seed.node.json",
            "signature":{"args":[{"name":"v","type":"int"}],"return":"int"},"arguments":{"v":{"input":"value"}}},
          {"id":"invoke","kind":"call","control":"next","intent":"Invoke native typed scale","feature":"Integrated.Lib::Scale",
           "signature":{"args":[{"name":"provided","type":"int"},{"name":"reported","type":"int","mode":"out"}],"return":"int"},
           "arguments":{"provided":{"node":"seed"}}},
          {"id":"result","kind":"code","control":"next","intent":"Combine results","implementation":"work-result.node.json",
           "signature":{"args":[{"name":"result","type":"int"},{"name":"extra","type":"int"}],"return":"int"},
           "arguments":{"result":{"node":"invoke"},"extra":{"node":"invoke","output":"reported"}}}],
         "edges":[{"from":"seed","to":"invoke","port":"next"},{"from":"invoke","to":"result","port":"next"},
                  {"from":"result","to":"exit:return","port":"next"}],
         "exits":{"return":{"node":"result"}}}
        """)!.AsObject();
        if(methods)graph["profile"]=FeatureBlueprint.MethodsProfile;
        if(closed)
        {
            // Real native ordinary captured import, with closed literal
            // bodies so the existing ABI dependency proof remains true.
            // Keep the old ref/out specimen unchanged for its own tests.
            callee=$"function {called} (int amount) -> int {{ provide {called} with {called}Body; }}";
            source=source.Replace("(int, out int)","(int)",StringComparison.Ordinal);
            var invoke=graph["nodes"]![1]!.AsObject();invoke["signature"]!["args"]!.AsArray().RemoveAt(1);
            var result=graph["nodes"]![2]!.AsObject();result["signature"]!["args"]!.AsArray().RemoveAt(1);result["arguments"]!.AsObject().Remove("extra");
        }
        Dictionary<string,string> files;
        if(variants)
        {
            files=new(){{"lib/work.celem",feature},{"lib/work-body.celem",source}};
            foreach(var (target,add) in new[]{("common",2),("windows",10),("linux",20)})
                foreach(var row in RootFiles(id,feature,source,"lib/work-"+target+"/graph.json","lib/work.celem","lib/work-body.celem",graph.DeepClone().AsObject(),
                    closed?new(){["seed"]="return 7;",["result"]=$"return {17+add};"}:new(){["seed"]=$"return v + {add};",["result"]="return result + extra;"},target,new(){[called]=callee}))
                    if(!files.ContainsKey(row.Key))files.Add(row.Key,row.Value);
        }
        else files=RootFiles(id,feature,source,"lib/work.graph.json","lib/work.celem","lib/work-body.celem",graph,
            new(){["seed"]="return v + 2;",["result"]="return result + extra;"},featureContracts:new(){[called]=callee});
        files["lib/scale.celem"]=callee;
        files["lib/scale-body.celem"]=$"implementation {called}Body for {called} {(closed?"(int amount)":"(int amount, out int extra)")} -> int {{ body common \"scale.csbody\"; }}";
        files["lib/scale.csbody"]=closed?"return 3;":"extra=amount*2; return amount+1;";
        files["lib/work-rules.celem"]=$"module Integrated.Lib::Rules {{ require {id} (int) -> int; default {id} with {implementation}; }}";
        return files;
    }

    static Dictionary<string,string> RootFiles(string id,string feature,string implementation,string graphPath,string featurePath,string implementationPath,
        JsonObject graph,Dictionary<string,string> bodies,string bodyTarget="common",JsonObject? featureContracts=null)
    {
        graph["feature"]=id;graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),
            ["featureContracts"]=featureContracts??new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),
            ["bodyTarget"]=bodyTarget
        });
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        var files=new Dictionary<string,string>{{featurePath,feature},{implementationPath,implementation},{graphPath,graph.ToJsonString()}};
        string prefix=DeclarationInventory.DirectoryPart(graphPath);
        foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>node["kind"]?.ToString()=="code"))
        {
            string name=node["id"]!.GetValue<string>(),path=node["implementation"]!.GetValue<string>();
            string hash=definitions["nodes"]!.AsArray().Single(row=>row?["id"]?.ToString()==name)!["definitionHash"]!.GetValue<string>();
            files.Add(prefix.Length==0?path:prefix+"/"+path,JsonSerializer.Serialize(new{schema=1,node=name,definitionHash=hash,source=bodies[name]}));
        }
        return files;
    }

    internal static Dictionary<string, string> Files(bool expanded=false,string ns="Sample.Warehouse",string featureName="Pair",string implementationName="PairBody",string directory="",FunctionSignature? typed=null,string? typedBody=null,bool relocationTyped=false)
    {
        string featureId = ns+"::"+featureName;
        string implementationId = ns+"::"+implementationName;
        string prefix=directory.Length==0?"":directory+"/";
        string signature=typed?.Format()??"() -> int";
        string feature = "function " + featureId + " "+signature+" { provide " + featureId + " with " + implementationId + "; }";
        string implementation = "implementation " + implementationId + " for " + featureId + " "+signature+" { blueprint common \""+prefix+"graph.json\"; }";
        var graph = CompoundDraft.Read();
        graph["feature"] = featureId;
        graph["contractHash"] = FeatureBlueprint.ContractHash(new Parser(feature, "<fixture>").ParseElement());
        graph["nodes"]!.AsArray()[1]!["id"] = "group";
        graph["edges"]!.AsArray()[0]!["to"] = "group";
        graph["edges"]!.AsArray()[1]!["from"] = "group";
        if(typed is not null)
        {
            var before=graph["nodes"]!.AsArray()[0]!.AsObject();
            before["signature"]=FeatureBlueprint.SignatureDocument(typed);
            before["arguments"]=new JsonObject(typed.Args.Select(arg=>new KeyValuePair<string,JsonNode?>(arg.Name,new JsonObject{["input"]=arg.Name})));
        }

        if(expanded)
        {
            var rootNodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
            edges.RemoveAt(edges.Count-1);
            string prior="after";
            foreach(string name in new[]{"middle","tailRoot","finish"})
            {
                rootNodes.Add(new JsonObject{["id"]=name,["kind"]="code",["control"]="next",
                    ["implementation"]=name+".node.json",["signature"]=new JsonObject{["args"]=new JsonArray(),["return"]="void"},
                    ["arguments"]=new JsonObject()});
                edges.Add(new JsonObject{["from"]=prior,["to"]=name,["port"]="next"});prior=name;
            }
            edges.Add(new JsonObject{["from"]=prior,["to"]="exit:return",["port"]="next"});
        }
        if(relocationTyped)
        {
            var extra=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(n=>n["id"]?.ToString()=="group").DeepClone().AsObject();
            extra["id"]="typed";
            foreach(var leaf in extra["graph"]!["nodes"]!.AsArray())leaf!["implementation"]="typed-"+leaf["id"]!.ToString()+".node.json";
            graph["nodes"]!.AsArray().Add(extra);
            graph["edges"]!.AsArray().Last()!["to"]="typed";
            graph["edges"]!.AsArray().Add(new JsonObject{["from"]="typed",["to"]="exit:return",["port"]="next"});
            var entries=BlueprintTree.Nodes(graph).ToDictionary(row=>row.Key,row=>row.Node,StringComparer.Ordinal);
            foreach(var (producer,consumer,local) in new[]{("middle","tailRoot","middle"),("typed/inner","typed/tail","inner")})
            {
                entries[producer]["signature"]!["return"]="int";
                entries[consumer]["signature"]!["args"]=new JsonArray(new JsonObject{["name"]="x",["type"]="int"});
                entries[consumer]["arguments"]=new JsonObject{["x"]=new JsonObject{["node"]=local}};
            }
        }
        foreach (var item in BlueprintTree.Nodes(graph)) item.Node["intent"] = "Fixture " + item.Key;

        var definitions = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintNodes", ["featureSource"] = feature,
            ["graph"] = graph.DeepClone(), ["featureContracts"] = new JsonObject(),
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(new Parser(implementation, "<fixture>").ParseElement()),
            ["bodyTarget"] = "common"
        });
        if (definitions["state"]?.ToString() != "node-definitions")
            throw new InvalidOperationException(definitions.ToJsonString());
        var nodes = definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray() ?? new JsonArray());
        var files = new Dictionary<string, string>
        {
            [prefix+"pair.celem"] = feature,
            [prefix+"pair-body.celem"] = implementation,
            [prefix+"graph.json"] = graph.ToJsonString()
        };
        foreach (var item in BlueprintTree.Nodes(graph).Where(item => item.Node["kind"]?.ToString() == "code"))
        {
            var definition = nodes.Single(node => node?["id"]?.ToString() == item.Key);
            files.Add(prefix+item.Node["implementation"]!.GetValue<string>(), new JsonObject
            {
                ["schema"] = 1, ["node"] = item.Node["id"]!.DeepClone(),
                ["definitionHash"] = definition!["definitionHash"]!.DeepClone(),
                ["source"] = item.Key == "before" ? typedBody??"return 11;" : relocationTyped?item.Key switch{"middle"=>"return 42;","typed/inner"=>"return 17;","tailRoot"=>"Console.WriteLine(\"typed root=\"+x); return;","typed/tail"=>"Console.WriteLine(\"typed private=\"+x); return;",_=>"return;"}:"return;"
            }.ToJsonString());
        }
        return files;
    }
}
