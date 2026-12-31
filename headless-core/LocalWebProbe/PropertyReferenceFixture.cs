using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

internal sealed partial record ReconstructionInputs
{
    public static void EmitPropertyReferenceFixture(bool mapped=false)
    {
        const string n="Integrated.LiveReference::",model="Confectory.ObjectModel::";
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        void Add(string path,string text)=>files.Add(path,Encoding.UTF8.GetBytes(text));
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})files.Add("target/"+name,Resource(name));
        var assembly=typeof(ReconstructionInputs).Assembly;
        foreach(string name in assembly.GetManifestResourceNames().Where(name=>name.StartsWith("PropertyFixture.",StringComparison.Ordinal)))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;using var copy=new MemoryStream();stream.CopyTo(copy);
            files.Add("model/"+name["PropertyFixture.".Length..],copy.ToArray());
        }
        const string sig="(object target,object peer,object[] peers,object foreign) -> int";
        string feature=$"function {n}Evaluate {sig} {{ provide {n}Evaluate with {n}EvaluateBody; }}";
        string Import(string id,string signature,string? alias=null)=>$"import {id} as {alias??FeatureBlueprint.ImportAlias(id)} {signature};";
        string implementation=$"implementation {n}EvaluateBody for {n}Evaluate {sig} {{ "+
            Import(model+"Read","(object,string,string,string) -> object")+Import(model+"Set","(object,string,string,string,object) -> void")+"blueprint common \"graph.json\"; }";
        Add("project.cproj",$$"""
            project Integrated.LiveReference version "1" {
              standalone true; entry {{n}}Main;
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              registry Confectory.ObjectModel "model/pack.cpack"; dependency Confectory.ObjectModel version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element Vitals schema "vitals.celem"; element ForeignSchema schema "foreign-schema.celem";
              element Monster object "monster.celem"; element Foreign object "foreign.celem";
              element Evaluate function "evaluate.celem"; element EvaluateBody implementation "evaluate-body.celem";
              element Main function "main.celem"; element MainBody implementation "main-body.celem";
            }
            """);
        Add("vitals.celem",$"schema {n}Vitals {{ field health single general int; field peer single reference {n}Vitals; field peers multiple reference {n}Vitals; field foreign single reference {n}ForeignSchema; }}");
        Add("foreign-schema.celem",$"schema {n}ForeignSchema {{ field health single general int; }}");
        Add("monster.celem",$"object {n}Monster {{ use schema {n}Vitals; data health = 999; }}");
        Add("foreign.celem",$"object {n}Foreign {{ use schema {n}ForeignSchema; data health = 888; }}");
        Add("evaluate.celem",feature);Add("evaluate-body.celem",implementation);
        Add("main.celem",$"function {n}Main () -> int {{ provide {n}Main with {n}MainBody; }}");
        Add("main-body.celem",$"implementation {n}MainBody for {n}Main () -> int {{ "+
            Import(n+"Evaluate","(object,object,object[],object) -> int","Evaluate")+
            Import(model+"Create","(string,string[],object[]) -> object","Create")+
            Import(model+"Read","(object,string,string,string) -> object","Read")+
            Import(model+"Set","(object,string,string,string,object) -> void","Set")+"body common \"main.csbody\"; }");
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-native-live-references-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();var registry=new Registry(Path.Combine(root,"project.cproj"),new Documents("",stats,path=>files[Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/')]),stats);
        var contract=RuntimeObjectContracts.Describe(registry,n+"Monster");var foreign=RuntimeObjectContracts.Describe(registry,n+"Foreign");
        JsonObject Field(string name)=>contract["fields"]!.AsArray().OfType<JsonObject>().Single(f=>f["name"]!.GetValue<string>()==name);
        string Q(string value)=>JsonSerializer.Serialize(value);
        string F(string name)=>Q(Field(name)["id"]!.GetValue<string>());
        string H(string name)=>Q(Field(name)["hash"]!.GetValue<string>());
        string owner=Q(n+"Monster"),description=Q(contract.ToJsonString());
        Add("main.csbody",$$"""
            object a=calls.Create.Invoke({{description}},new[]{ {{F("health")}} },new object[]{10});
            object b=calls.Create.Invoke({{description}},new[]{ {{F("health")}} },new object[]{70});
            object c=calls.Create.Invoke({{description}},new[]{ {{F("health")}} },new object[]{80});
            object d=calls.Create.Invoke({{Q(foreign.ToJsonString())}},new[]{ {{Q(foreign["fields"]![0]!["id"]!.GetValue<string>())}} },new object[]{90});
            object[] peers={b,c};
            Console.WriteLine("health="+calls.Evaluate.Invoke(a,b,peers,d));
            Console.WriteLine("peer-same="+ReferenceEquals(b,calls.Read.Invoke(a,{{owner}},{{F("peer")}},{{H("peer")}})));
            Console.WriteLine("peers-same="+ReferenceEquals(peers,calls.Read.Invoke(a,{{owner}},{{F("peers")}},{{H("peers")}})));
            try { calls.Set.Invoke(a,{{owner}},{{F("peer")}},{{H("peer")}},d);throw new Exception("foreign schema accepted"); } catch(ArgumentException){Console.WriteLine("foreign-refused");}
            try { calls.Set.Invoke(a,{{owner}},{{F("peers")}},{{H("peers")}},new object[]{d});throw new Exception("foreign array accepted"); } catch(ArgumentException){Console.WriteLine("foreign-array-refused");}
            Console.WriteLine("unchanged="+(ReferenceEquals(b,calls.Read.Invoke(a,{{owner}},{{F("peer")}},{{H("peer")}}))&&ReferenceEquals(peers,calls.Read.Invoke(a,{{owner}},{{F("peers")}},{{H("peers")}}))));
            peers[0]=c;
            Console.WriteLine("live-array="+ReferenceEquals(((object[])calls.Read.Invoke(a,{{owner}},{{F("peers")}},{{H("peers")}}))[0],c));
            return 0;
            """);
        if(mapped){
            foreach(var (path,source) in DeclaredBlueprintFixture.MappedRegion(false))files[path]=Encoding.UTF8.GetBytes(source);
            string info=InformationStructs.Type(n+"ForeignSchema"),handle=InformationReferences.Type(n+"ForeignSchema");
            var proof=Q(RuntimeObjectContracts.DescribeReference(registry,n+"ForeignSchema").ToJsonString());
            files["main-body.celem"]=Encoding.UTF8.GetBytes($"implementation {n}MainBody for {n}Main () -> int {{ "+
                Import(n+"Evaluate",$"({info},{handle},{handle}[],int[]) -> int","Evaluate")+
                Import(model+"Create","(string,string[],object[]) -> object","Create")+"body common \"main.csbody\"; }");
            files["main.csbody"]=Encoding.UTF8.GetBytes($$"""
                var d=calls.Create.Invoke({{Q(foreign.ToJsonString())}},new[]{ {{Q(foreign["fields"]![0]!["id"]!.GetValue<string>())}} },new object[]{90});
                var who={{handle}}.Bind(d,{{proof}});
                Console.WriteLine("mapped="+calls.Evaluate.Invoke(new {{info}} { health=5 },who,new[]{who},new[]{3,11}));
                return 0;
                """);
            Console.WriteLine(JsonSerializer.Serialize(files));return;
        }
        JsonObject Bind(string key,string value)=>new(){[key]=value};
        JsonObject Signature(string result,params Parameter[] parameters)=>JsonSerializer.SerializeToNode(new FunctionSignature(parameters.ToList(),result),JsonData.Options)!.AsObject();
        JsonObject Property(string id,string kind,string name)
        {
            var field=Field(name);string clr=field["clrType"]!.GetValue<string>();
            return new(){["id"]=id,["kind"]=kind,["control"]="next",["intent"]=kind+" "+name,
                ["propertyOwner"]=n+"Monster",["field"]=name,["fieldContractHash"]=field["hash"]!.DeepClone(),
                ["signature"]=kind=="property-set"?Signature("void",new("object","target"),new(clr,"value")):Signature(clr,new Parameter("object","target")),
                ["arguments"]=kind=="property-set"?new JsonObject{["target"]=Bind("input","target"),["value"]=Bind("input",name)}:new JsonObject{["target"]=Bind("input","target")}};
        }
        var nodes=new JsonArray(Property("set_peer","property-set","peer"),Property("set_peers","property-set","peers"),Property("set_foreign","property-set","foreign"),
            Property("read_peer","property","peer"),Property("read_peers","property","peers"),Property("read_foreign","property","foreign"),Property("read_health","property","health"),
            new JsonObject{["id"]="consume",["kind"]="code",["control"]="next",["intent"]="Verify live references",["implementation"]="consume.node.json",
                ["signature"]=Signature("int",new("object","actual"),new("object[]","actualPeers"),new("object","expected"),new("object[]","expectedPeers"),new("int","health")),
                ["arguments"]=new JsonObject{["actual"]=Bind("node","read_peer"),["actualPeers"]=Bind("node","read_peers"),["expected"]=Bind("input","peer"),["expectedPeers"]=Bind("input","peers"),["health"]=Bind("node","read_health")}});
        var edges=new JsonArray();
        for(int i=0;i<nodes.Count;i++)edges.Add(new JsonObject{["from"]=nodes[i]!["id"]!.ToString(),["to"]=i+1==nodes.Count?"exit:done":nodes[i+1]!["id"]!.ToString(),["port"]="next"});
        var graph=new JsonObject{["schema"]=1,["profile"]=FeatureBlueprint.PropertySetProfile,["feature"]=n+"Evaluate",
            ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement()),["entry"]="set_peer",["nodes"]=nodes,["edges"]=edges,
            ["exits"]=new JsonObject{["done"]=Bind("node","consume")}};
        var imports=new JsonObject();
        foreach(var (_,import) in new Parser(implementation,"<fixture>").ParseElement().Imports)
            imports[import.Id]=Encoding.UTF8.GetString(files["model/"+import.Id.Split("::")[1]+".celem"]);
        var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=feature,
            ["graph"]=graph.DeepClone(),["featureContracts"]=imports,["propertyContracts"]=new JsonObject{[n+"Monster"]=contract.DeepClone()},
            ["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),["bodyTarget"]="common"});
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidDataException(definitions.ToJsonString());
        string hash=definitions["nodes"]!.AsArray().Single(node=>node?["id"]?.ToString()=="consume")!["definitionHash"]!.GetValue<string>();
        Add("consume.node.json",JsonSerializer.Serialize(new{schema=1,node="consume",definitionHash=hash,source="if(!ReferenceEquals(actual,expected)||!ReferenceEquals(actualPeers,expectedPeers)) throw new Exception(\"live reference replaced\");return health;"}));
        Add("graph.json",graph.ToJsonString());Console.WriteLine(JsonSerializer.Serialize(files));
    }
}
