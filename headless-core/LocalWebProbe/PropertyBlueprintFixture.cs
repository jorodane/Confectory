using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

internal sealed partial record ReconstructionInputs
{
    // Disposable acceptance fixture only. Original ObjectModel source is
    // embedded byte-for-byte; the graph uses its actual CLR storage ABI.
    public static void EmitPropertyFixture(bool nested=false,bool references=false)
    {
        const string n="Integrated.Property::",model="Confectory.ObjectModel::";
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        void Add(string path,string source)=>files.Add(path,Encoding.UTF8.GetBytes(source));
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})files.Add("target/"+name,Resource(name));
        var assembly=typeof(ReconstructionInputs).Assembly;
        foreach(string name in assembly.GetManifestResourceNames().Where(name=>name.StartsWith("PropertyFixture.",StringComparison.Ordinal)))
        {
            using var stream=assembly.GetManifestResourceStream(name)!;using var copy=new MemoryStream();stream.CopyTo(copy);
            files.Add("model/"+name["PropertyFixture.".Length..],copy.ToArray());
        }
        string Q(string value)=>JsonSerializer.Serialize(value);
        var signature="(object target, object alternate, bool enabled, int replacement) -> int";
        string feature=$"function {n}Evaluate {signature} {{ provide {n}Evaluate with {n}EvaluateBody; }}";
        string Import(string id,string sig,string? alias=null)=>$"import {id} as {alias??FeatureBlueprint.ImportAlias(id)} {sig};";
        string implementation=$"implementation {n}EvaluateBody for {n}Evaluate {signature} {{ "
            +Import(model+"Read","(object,string,string,string) -> object")+Import(model+"Set","(object,string,string,string,object) -> void")
            +Import(model+"RefCell","(object,string,string,string) -> object")+"blueprint common \"graph.json\"; }";
        Add("project.cproj",$$"""
            project Integrated.Property version "1" {
              standalone true; entry {{n}}Main;
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              registry Confectory.ObjectModel "model/pack.cpack"; dependency Confectory.ObjectModel version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element Vitals schema "vitals.celem"; element Monster object "monster.celem"; element Other object "other.celem";
              element Evaluate function "evaluate.celem"; element EvaluateBody implementation "evaluate-body.celem";
              element Main function "main.celem"; element MainBody implementation "main-body.celem";
            }
            """);
        Add("vitals.celem",$"schema {n}Vitals {{ field health single general int; }}");
        Add("monster.celem",$"object {n}Monster {{ use schema {n}Vitals; data health = 999; }}");
        Add("other.celem",$"object {n}Other {{ use schema {n}Vitals; data health = 777; }}");
        Add("evaluate.celem",feature);Add("evaluate-body.celem",implementation);
        Add("main.celem",$"function {n}Main () -> int {{ provide {n}Main with {n}MainBody; }}");
        Add("main-body.celem",$"implementation {n}MainBody for {n}Main () -> int {{ "+
            Import(n+"Evaluate","(object,object,bool,int) -> int","Evaluate")+Import(model+"Create","(string,string[],object[]) -> object","Create")+
            Import(model+"Read","(object,string,string,string) -> object","Read")+"body common \"main.csbody\"; }");
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-property-fixture-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();var registry=new Registry(Path.Combine(root,"project.cproj"),new Documents("",stats,path=>
            files[Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/')]),stats);
        var contract=RuntimeObjectContracts.Describe(registry,n+"Monster");
        var other=RuntimeObjectContracts.Describe(registry,n+"Other");
        var field=contract["fields"]!.AsArray().Single()!;
        string fieldId=Q(field["id"]!.ToString()),hash=Q(field["hash"]!.ToString()),owner=Q(n+"Monster");
        Add("main.csbody",$$"""
            object first=calls.Create.Invoke({{Q(contract.ToJsonString())}},new[]{ {{fieldId}} },new object[]{10});
            object second=calls.Create.Invoke({{Q(contract.ToJsonString())}},new[]{ {{fieldId}} },new object[]{70});
            object wrong=calls.Create.Invoke({{Q(other.ToJsonString())}},new[]{ {{fieldId}} },new object[]{90});
            Console.WriteLine("skip="+calls.Evaluate.Invoke(null!,null!,false,30));
            Console.WriteLine("first="+calls.Evaluate.Invoke(first,second,true,30));
            Console.WriteLine("first-live="+calls.Read.Invoke(first,{{owner}},{{fieldId}},{{hash}}));
            Console.WriteLine("second-live="+calls.Read.Invoke(second,{{owner}},{{fieldId}},{{hash}}));
            try {calls.Evaluate.Invoke(wrong,second,true,30);throw new Exception("wrong owner accepted");}catch(InvalidOperationException){Console.WriteLine("wrong-owner-refused");}
            return 0;
            """);
        JsonObject Bind(string key,string value)=>new(){[key]=value};
        JsonObject Sig(string result,params Parameter[] parameters)=>JsonSerializer.SerializeToNode(new FunctionSignature(parameters.ToList(),result),JsonData.Options)!.AsObject();
        JsonObject Code(string id,string intent,JsonObject signature,JsonObject args,string control="next")=>
            new(){["id"]=id,["kind"]="code",["intent"]=intent,["control"]=control,["implementation"]=id+".node.json",["signature"]=signature,["arguments"]=args};
        JsonObject Property(string id,string kind)=>new(){["id"]=id,["kind"]=kind,["control"]="next",["intent"]=kind+" health",
            ["propertyOwner"]=n+"Monster",["field"]="health",["fieldContractHash"]=field["hash"]!.DeepClone(),
            ["signature"]=kind=="property-set"?Sig("void",new("object","target"),new("int","value")):Sig("int",new Parameter("object","target")),
            ["arguments"]=kind=="property-set"?new JsonObject{["target"]=Bind("input","target"),["value"]=new JsonObject{["constant"]=20}}:new JsonObject{["target"]=Bind("input","target")}};
        JsonObject Edge(string from,string to,string port="next")=>new(){["from"]=from,["to"]=to,["port"]=port};
        var graph=new JsonObject{
            ["schema"]=1,["profile"]=FeatureBlueprint.PropertyRefProfile,["feature"]=n+"Evaluate",
            ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement()),["entry"]="guard",
            ["nodes"]=new JsonArray(Code("guard","Check receiver branch",Sig("bool",new Parameter("bool","enabled")),new(){["enabled"]=Bind("input","enabled")},"branch"),
                Property("read","property"),Property("cell","property-ref"),Property("write","property-set"),
                Code("consume","Use actual ref storage",Sig("int",new("int","snapshot"),new("int","a","ref")),new(){["snapshot"]=Bind("node","read"),["a"]=Bind("node","cell")})),
            ["edges"]=new JsonArray(Edge("guard","read","true"),Edge("guard","exit:skip","false"),Edge("read","cell"),Edge("cell","write"),Edge("write","consume"),Edge("consume","exit:done")),
            ["exits"]=new JsonObject{["skip"]=new JsonObject{["constant"]=-1},["done"]=Bind("node","consume")}};
        if(nested)
        {
            var child=graph;child.Remove("feature");child.Remove("contractHash");
            var sig=new Parser(feature,"<fixture>").ParseElement().Signature!;
            var args=new JsonObject();
            foreach(var arg in sig.Args)args[arg.Name]=Bind("input",arg.Name);
            graph=new JsonObject{["schema"]=1,["profile"]=FeatureBlueprint.PropertyRefProfile,["feature"]=n+"Evaluate",
                ["contractHash"]=FeatureBlueprint.ContractHash(new Parser(feature,"<fixture>").ParseElement()),["entry"]="box",
                ["nodes"]=new JsonArray(new JsonObject{["id"]="box",["kind"]="graph",["control"]="next",["intent"]="Native private property scope",
                    ["signature"]=JsonSerializer.SerializeToNode(sig,JsonData.Options),["arguments"]=args,["graph"]=child}),
                ["edges"]=new JsonArray(Edge("box","exit:done")),["exits"]=new JsonObject{["done"]=Bind("node","box")}};
        }
        var imports=new JsonObject();
        foreach(var (alias,import) in new Parser(implementation,"<fixture>").ParseElement().Imports)
            imports[import.Id]=Encoding.UTF8.GetString(files["model/"+import.Id.Split("::")[1]+".celem"]);
        var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=feature,
            ["graph"]=graph.DeepClone(),["featureContracts"]=imports,["propertyContracts"]=new JsonObject{[n+"Monster"]=contract.DeepClone()},
            ["implementationContext"]=FeatureBlueprint.ImplementationContext(new Parser(implementation,"<fixture>").ParseElement()),["bodyTarget"]="common"});
        if(definitions["state"]?.ToString()!="node-definitions")throw new InvalidDataException(definitions.ToJsonString());
        foreach(var row in new Dictionary<string,string>{{"guard","return enabled;"},{"consume","a += 1; return snapshot * 100 + a;"}})
        {
            string hashValue=(nested?definitions["nestedNodes"]:definitions["nodes"])!.AsArray()
                .Single(node=>node?["id"]?.ToString()==(nested?"box/"+row.Key:row.Key))!["definitionHash"]!.GetValue<string>();
            Add(row.Key+".node.json",JsonSerializer.Serialize(new{schema=1,node=row.Key,definitionHash=hashValue,source=row.Value}));
        }
        Add("graph.json",graph.ToJsonString());
        if(references)
        {
            void Extend(string path,string text)=>files[path]=Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(files[path]).TrimEnd()[..^1]+text+" }");
            Extend("project.cproj"," element Series schema \"series.celem\"; element Sample object \"sample.celem\";");
            Add("series.celem",$"schema {n}Series {{ field total single general int; field CountList multiple general int; field Flags multiple general bool; field Notes multiple general string; field Members multiple reference {n}Vitals; field Vacant multiple reference {n}Vitals; }}");
            Add("sample.celem",$"object {n}Sample {{ use schema {n}Series; value editorContextMenu = true; data total = 0; data Members = [{n}Other,{n}Monster,{n}Other]; data Vacant = []; data CountList = [3,1,3]; data Flags = [false,true]; data Notes = [\"x\",\"y\"]; }}");
            string type=InformationReferences.Type(n+"Vitals");
            string reference=Q(RuntimeObjectContracts.DescribeReference(registry,n+"Vitals").ToJsonString());
            void Register(string path,string name,string parameters,string source,bool supplier)
            {
                string fn=n+name,provider=fn+"Body";
                Extend("project.cproj",$" element {name} function \"{name}.celem\"; element {name}Body implementation \"{name}Body.celem\";");
                Extend(path,$" provide {fn} with {provider};");
                Add(name+".celem",$"function {fn} {parameters} {{ provide {fn} with {provider}; }}");
                var dependency=supplier?Import(model+"Create","(string,string[],object[]) -> object","Create"):"";
                Add(name+"Body.celem",$"implementation {provider} for {fn} {parameters} {{ {dependency} body common \"{name}.csbody\"; }}");
                Add(name+".csbody",source);
            }
            foreach(var path in new[]{"monster.celem","other.celem"})Extend(path," value editorContextMenu = true;");
            string Supply(JsonObject metadata)=>$$"""
                var handle=calls.Create.Invoke({{Q(metadata.ToJsonString())}},new[]{ {{fieldId}} },new object[]{10});
                return {{type}}.Bind(handle,{{reference}});
                """;
            Register("monster.celem","Supply","() -> "+type,Supply(contract),true);
            Register("monster.celem","Mismatch","() -> "+type,Supply(other),true);
            Register("other.celem","Another","() -> "+type,Supply(other),true);
            Register("monster.celem","Measure",$"({type} first, int amount, {type} second, {type} third) -> int",
                """return object.ReferenceEquals(first.Target,second.Target)&&!object.ReferenceEquals(first.Target,third.Target)?amount+7:-1;""",false);
            Register("sample.celem","MeasureList",$"({type}[] ordered, int[] weights) -> int",
                """
                if(ordered.Length==0)return weights.Length;
                if(ordered.Length!=3 || !object.ReferenceEquals(ordered[0].Target,ordered[2].Target) ||
                   object.ReferenceEquals(ordered[0].Target,ordered[1].Target) ||
                   ordered[0].Owner!="Integrated.Property::Other" || ordered[1].Owner!="Integrated.Property::Monster")return -1;
                return weights.Length==3?weights[0]*100+weights[1]*10+weights[2]:-2;
                """,false);
            Register("monster.celem","Compare",$"({type} first, {type} second, {type} third, {InformationStructs.Type(n+"Vitals")} baseline) -> string",
                """return first.Owner+"|"+third.Owner+"|"+object.ReferenceEquals(first.Target,second.Target)+"|"+object.ReferenceEquals(first.Target,third.Target)+"|"+baseline.health;""",false);
        }
        Console.WriteLine(JsonSerializer.Serialize(files));
    }
}
