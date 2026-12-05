using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Emits a disposable normal-format fixture for the acceptance harness.
internal static class DeclaredBlueprintFixture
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
            new(InformationStructs.Type(ns+"::Rules"),"rules")],InformationStructs.Type(ns+"::Mood"));
        Console.WriteLine(JsonSerializer.Serialize(Files(false,ns,"Relay","RelayBody","relay",signature,"return mood;")));
    }

    internal static Dictionary<string,string> PlainIo()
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
        graph["feature"]=featureId;graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),
            ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),
            ["bodyTarget"]="common"
        });
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        string hash=definitions["nodes"]!.AsArray().Single(node=>node?["id"]?.ToString()=="seed")!["definitionHash"]!.GetValue<string>();
        return new()
        {
            ["alpha/pair.celem"]=feature,["alpha/pair-body.celem"]=implementation,["alpha/graph.json"]=graph.ToJsonString(),
            ["alpha/seed.node.json"]=JsonSerializer.Serialize(new{schema=1,node="seed",definitionHash=hash,source="return x;"})
        };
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

    internal static Dictionary<string,string> NativeAsync()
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
        return RootFiles(id,feature,source,"async.graph.json","start.celem","start-body.celem",graph,new()
        {["task"]="Console.WriteLine(\"async-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"async-after\"); return 0;",["complete_a"]="Console.WriteLine(\"completion-a\"); return;",["complete_b"]="Console.WriteLine(\"completion-b\"); return;",["continuation"]="Console.WriteLine(\"async-continuation\"); return;"});
    }

    static Dictionary<string,string> RootFiles(string id,string feature,string implementation,string graphPath,string featurePath,string implementationPath,
        JsonObject graph,Dictionary<string,string> bodies)
    {
        graph["feature"]=id;graph["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement());
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=feature,["graph"]=graph.DeepClone(),
            ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),
            ["bodyTarget"]="common"
        });
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidOperationException(definitions.ToJsonString());
        var files=new Dictionary<string,string>{{featurePath,feature},{implementationPath,implementation},{graphPath,graph.ToJsonString()}};
        string prefix=DeclarationInventory.DirectoryPart(graphPath);
        foreach(var node in graph["nodes"]!.AsArray().OfType<JsonObject>())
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
