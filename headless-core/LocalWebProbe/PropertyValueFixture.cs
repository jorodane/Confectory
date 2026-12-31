using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

internal sealed partial record ReconstructionInputs
{
    public static void EmitPropertyValueFixture(bool migration=false)
    {
        const string n="Integrated.Values::",model="Confectory.ObjectModel::";
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        void Add(string path,string text)=>files.Add(path,Encoding.UTF8.GetBytes(text));
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})files.Add("target/"+name,Resource(name));
        var assembly=typeof(ReconstructionInputs).Assembly;
        foreach(string name in assembly.GetManifestResourceNames().Where(name=>name.StartsWith("PropertyFixture.",StringComparison.Ordinal)))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;using var copy=new MemoryStream();stream.CopyTo(copy);
            files.Add("model/"+name["PropertyFixture.".Length..],copy.ToArray());
        }
        string type=InformationStructs.Type(n+"Info"),twin=InformationStructs.Type(n+"Twin");
        string Sig="(object target,int[] samples,"+type+" detail,"+type+"[] details,"+twin+" wrong) -> int";
        string feature=$"function {n}Evaluate {Sig} {{ provide {n}Evaluate with {n}EvaluateBody; }}";
        string Import(string id,string sig,string? alias=null)=>$"import {id} as {alias??FeatureBlueprint.ImportAlias(id)} {sig};";
        string implementation=$"implementation {n}EvaluateBody for {n}Evaluate {Sig} {{ "+
            Import(model+"Read","(object,string,string,string) -> object")+Import(model+"Set","(object,string,string,string,object) -> void")+
            Import(model+"RefCell","(object,string,string,string) -> object")+"blueprint common \"graph.json\"; }";
        Add("project.cproj",$$"""
            project Integrated.Values version "1" {
              standalone true; entry {{n}}Main;
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              registry Confectory.ObjectModel "model/pack.cpack"; dependency Confectory.ObjectModel version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element Info schema "info.celem"; element Twin schema "twin.celem"; element Vitals schema "vitals.celem";
              element Monster object "monster.celem";
              element Evaluate function "evaluate.celem"; element EvaluateBody implementation "evaluate-body.celem";
              element Main function "main.celem"; element MainBody implementation "main-body.celem";
            }
            """);
        if(migration)
        {
            string text=Encoding.UTF8.GetString(files["project.cproj"]);
            files["project.cproj"]=Encoding.UTF8.GetBytes(text.Insert(text.LastIndexOf('}'),
                $" element InfoBase schema \"info-base.celem\"; element Mood enum \"mood.celem\"; element Other object \"other.celem\"; always {n}Monster; always {n}Other; "));
            Add("info-base.celem",$"schema {n}InfoBase {{ field n single general int; }}");
            Add("info.celem",$"schema {n}Info extends {n}InfoBase {{ }}");
            var rows=new[]{new{id="ready",name="Ready"},new{id="done",name="Done"}};
            var numbers=new Dictionary<string,int>{{"ready",12},{"done",23}};
            Add("mood.celem",$"enum {n}Mood {{ value editorEnumProfile=\"nominal-members-native-v2\"; value editorEnumValues={JsonSerializer.Serialize(JsonSerializer.Serialize(rows))}; value editorEnumNumbers={JsonSerializer.Serialize(JsonSerializer.Serialize(numbers))}; }}");
        }
        else Add("info.celem",$"schema {n}Info {{ field n single general int; }}");
        Add("twin.celem",$"schema {n}Twin {{ field n single general int; }}");
        Add("vitals.celem",$"schema {n}Vitals {{ field health single general int; field samples multiple general int; field detail single compound {n}Info; field details multiple compound {n}Info; "+(migration?$"field mood single enum {n}Mood; ":"")+"}");
        string data="data health = 999; data samples = [99]; data detail = { n = 5; }; data details = [{ n = 8; }]; "+(migration?"data mood = \"ready\"; ":"");
        Add("monster.celem",$"object {n}Monster {{ use schema {n}Vitals; "+data+"}");
        if(migration)Add("other.celem",$"object {n}Other {{ use schema {n}Vitals; "+data.Replace("999","777").Replace("n = 5","n = 6")+"}");
        Add("evaluate.celem",feature);Add("evaluate-body.celem",implementation);
        Add("main.celem",$"function {n}Main () -> int {{ provide {n}Main with {n}MainBody; }}");
        Add("main-body.celem",$"implementation {n}MainBody for {n}Main () -> int {{ "+
            Import(n+"Evaluate",$"(object,int[],{type},{type}[],{twin}) -> int","Evaluate")+
            Import(model+"Create","(string,string[],object[]) -> object","Create")+
            Import(model+"Read","(object,string,string,string) -> object","Read")+
            Import(model+"Set","(object,string,string,string,object) -> void","Set")+"body common \"main.csbody\"; }");
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-property-values-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();var registry=new Registry(Path.Combine(root,"project.cproj"),new Documents("",stats,path=>
            files[Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/')]),stats);
        var contract=RuntimeObjectContracts.Describe(registry,n+"Monster");
        JsonObject Field(string name)=>contract["fields"]!.AsArray().OfType<JsonObject>().Single(f=>f["name"]!.GetValue<string>()==name);
        string Q(string value)=>JsonSerializer.Serialize(value);
        string F(string name)=>Q(Field(name)["id"]!.GetValue<string>());
        string H(string name)=>Q(Field(name)["hash"]!.GetValue<string>());
        string owner=Q(n+"Monster");
        Add("main.csbody",$$"""
            var original=new {{type}} { n=3 };
            var replacement=new {{type}} { n=7 };
            var wrong=new {{twin}} { n=9 };
            var array=new int[]{12,13};
            var details=new {{type}}[]{new {{type}} { n=11 } };
            var first=calls.Create.Invoke({{Q(contract.ToJsonString())}},new[]{ {{F("samples")}},{{F("detail")}},{{F("details")}} },new object[]{new int[]{1},original,new {{type}}[]{original} });
            Console.WriteLine("value="+calls.Evaluate.Invoke(first,array,replacement,details,wrong));
            Console.WriteLine("array-same="+ReferenceEquals(array,calls.Read.Invoke(first,{{owner}},{{F("samples")}},{{H("samples")}})));
            Console.WriteLine("detail="+(({{type}})calls.Read.Invoke(first,{{owner}},{{F("detail")}},{{H("detail")}})).n);
            Console.WriteLine("struct-array-same="+ReferenceEquals(details,calls.Read.Invoke(first,{{owner}},{{F("details")}},{{H("details")}})));
            try { calls.Set.Invoke(first,{{owner}},{{F("samples")}},{{H("samples")}},new long[]{1});throw new Exception("wrong array accepted"); } catch(ArgumentException){Console.WriteLine("wrong-array-refused");}
            try { calls.Set.Invoke(first,{{owner}},{{F("detail")}},{{H("detail")}},wrong);throw new Exception("wrong struct accepted"); } catch(ArgumentException){Console.WriteLine("wrong-struct-refused");}
            return 0;
            """);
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
        var nodes=new JsonArray(Property("set_samples","property-set","samples"),Property("read_samples","property","samples"),
            Property("set_detail","property-set","detail"),Property("read_detail","property","detail"),
            Property("set_details","property-set","details"),Property("read_details","property","details"),
            new JsonObject{["id"]="consume",["kind"]="code",["control"]="next",["intent"]="Use native values",["implementation"]="consume.node.json",
                ["signature"]=Signature("int",new("int[]","samples"),new(type,"detail"),new(type+"[]","details")),
                ["arguments"]=new JsonObject{["samples"]=Bind("node","read_samples"),["detail"]=Bind("node","read_detail"),["details"]=Bind("node","read_details")}});
        if(migration)
        {
            var consume=nodes[^1]!.AsObject();nodes.RemoveAt(nodes.Count-1);
            nodes.Add(Property("read_health","property","health"));
            nodes.Add(Property("read_mood","property","mood"));
            consume["signature"]!["args"]!.AsArray().Add(JsonSerializer.SerializeToNode(new Parameter("int","health"),JsonData.Options));
            consume["signature"]!["args"]!.AsArray().Add(JsonSerializer.SerializeToNode(new Parameter(InformationStructs.Type(n+"Mood"),"mood"),JsonData.Options));
            consume["arguments"]!["health"]=Bind("node","read_health");
            consume["arguments"]!["mood"]=Bind("node","read_mood");nodes.Add(consume);
            files["main.csbody"]=Encoding.UTF8.GetBytes("return 0;");
        }
        var edges=new JsonArray();
        for(int i=0;i<nodes.Count;i++)edges.Add(new JsonObject{["from"]=nodes[i]!["id"]!.ToString(),["to"]=i+1==nodes.Count?"exit:done":nodes[i+1]!["id"]!.ToString(),["port"]="next"});
        var graph=new JsonObject{["schema"]=1,["profile"]=FeatureBlueprint.PropertyRefProfile,["feature"]=n+"Evaluate",
            ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement()),["entry"]="set_samples",["nodes"]=nodes,["edges"]=edges,
            ["exits"]=new JsonObject{["done"]=Bind("node","consume")}};
        var imports=new JsonObject();
        foreach(var (_,import) in new Parser(implementation,"<fixture>").ParseElement().Imports)
            imports[import.Id]=Encoding.UTF8.GetString(files["model/"+import.Id.Split("::")[1]+".celem"]);
        var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=feature,
            ["graph"]=graph.DeepClone(),["featureContracts"]=imports,["propertyContracts"]=new JsonObject{[n+"Monster"]=contract.DeepClone()},
            ["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),["bodyTarget"]="common"});
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidDataException(definitions.ToJsonString());
        string hash=definitions["nodes"]!.AsArray().Single(node=>node?["id"]?.ToString()=="consume")!["definitionHash"]!.GetValue<string>();
        Add("consume.node.json",JsonSerializer.Serialize(new{schema=1,node="consume",definitionHash=hash,source=migration?"return health;":"return samples[0]+detail.n+details[0].n;"}));
        Add("graph.json",graph.ToJsonString());Console.WriteLine(JsonSerializer.Serialize(files));
    }
}
