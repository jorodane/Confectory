using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Native, deliberately small initial graph: one typed authored code cell
// followed by the original return exit. No graph-specific compiler or UI
// schema is introduced. Source text is not compiled during creation.
internal sealed record CreatedBlueprint(JsonObject Graph,string DefinitionHash)
{
    public const string Node="result";
    public static CreatedBlueprint Create(string featureSource,string implementationSource,string recordFile)
    {
        var feature=new Parser(featureSource,"<created-blueprint-feature>").ParseElement();
        var implementation=new Parser(implementationSource,"<created-blueprint-implementation>").ParseElement();
        var signature=feature.Signature!;
        var arguments=new JsonObject();
        foreach(var argument in signature.Args)arguments[argument.Name]=new JsonObject{["input"]=argument.Name};
        var graph=new JsonObject
        {
            ["schema"]=1,["profile"]=FeatureBlueprint.NestedProfile,["feature"]=feature.Id,
            ["contractHash"]=FeatureBlueprint.ContractHash(feature),["entry"]=Node,
            ["nodes"]=new JsonArray(new JsonObject
            {
                ["id"]=Node,["kind"]="code",["control"]="next",["intent"]="Function result",
                ["implementation"]=recordFile,["signature"]=FeatureBlueprint.SignatureDocument(signature),["arguments"]=arguments
            }),
            ["edges"]=new JsonArray(new JsonObject{["from"]=Node,["to"]="exit:return",["port"]="next"}),
            ["exits"]=new JsonObject{["return"]=signature.Return=="void"?null:new JsonObject{["node"]=Node}}
        };
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=featureSource,["graph"]=graph.DeepClone(),
            ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"]="common"
        });
        if(definitions["state"]?.ToString()!="node-definitions"||definitions["nodes"] is not JsonArray {Count:1} nodes||
            nodes[0]?["id"]?.ToString()!=Node||nodes[0]?["definitionHash"]?.GetValue<string>() is not { } hash)
            throw new InvalidDataException("Initial native Blueprint could not be admitted");
        return new(graph,hash);
    }
    public byte[] Record(string text)=>JsonSerializer.SerializeToUtf8Bytes(new {schema=1,node=Node,definitionHash=DefinitionHash,source=text});
    public static string InitialSource(string type)=>type switch
    {
        "int"=>"return 0;", "bool"=>"return false;", "string"=>"return \"\";", "void"=>"return;",
        _=>throw new InvalidDataException("Unsupported initial return type")
    };
}
