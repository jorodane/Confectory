using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Native, deliberately small initial graph: one typed authored code cell
// followed by the original return exit. No graph-specific compiler or UI
// schema is introduced. Source text is not compiled during creation.
internal sealed record CreatedBlueprint(JsonObject Graph,string DefinitionHash)
{
    public const string Node="result";
    public static CreatedBlueprint Create(string featureSource,string implementationSource,string recordFile,string bodyTarget="common",FunctionCreation.Composition? chain=null)
    {
        var feature=new Parser(featureSource,"<created-blueprint-feature>").ParseElement();
        var implementation=new Parser(implementationSource,"<created-blueprint-implementation>").ParseElement();
        var signature=feature.Signature!;
        var arguments=new JsonObject();
        foreach(var argument in signature.Args.Where(arg=>!arg.IsOut))arguments[argument.Name]=new JsonObject{["input"]=argument.Name};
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
        // The native export nodes distinguish named out snapshots from
        // the single CLR return. Ref arguments bind the caller's real
        // input storage; no synthetic copy or invented default ref.
        foreach(var parameter in signature.Args.Where(arg=>arg.IsOut))
        {
            string export="export_"+parameter.Name;
            var edges=graph["edges"]!.AsArray();
            edges[^1]!["to"]=export;
            edges.Add(new JsonObject{["from"]=export,["to"]="exit:return",["port"]="next"});
            graph["nodes"]!.AsArray().Add(new JsonObject
            {
                ["id"]=export,["kind"]="export",["control"]="next",["intent"]="Export "+parameter.Name,
                ["output"]=parameter.Name,
                ["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(parameter.Type,"value")],"void")),
                ["arguments"]=new JsonObject{["value"]=new JsonObject{["node"]=Node,["output"]=parameter.Name}}
            });
        }
        chain?.Populate(graph);
        // Node definitions alone do not validate the execution graph. For
        // writable locals ask the core to check dominance and iteration
        // boundaries before admitting a proposal. Only the terminal code
        // record is still pending at this point. Describe also returns hashes.
        bool validateFlow=chain?.Layout?.HasAssignments==true;
        var definitions=FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]=validateFlow?"featureBlueprintDescribe":"featureBlueprintNodes",["featureSource"]=featureSource,["graph"]=graph.DeepClone(),
            ["featureContracts"]=chain==null?new JsonObject():JsonSerializer.SerializeToNode(chain.Contracts),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"]=bodyTarget
        });
        if(definitions["state"]?.ToString()!=(validateFlow?"needs-implementation":"node-definitions")||definitions["nodes"] is not JsonArray nodes||
            nodes.SingleOrDefault(node=>node?["id"]?.ToString()==Node)?["definitionHash"]?.GetValue<string>() is not { } hash)
            throw new InvalidDataException("Initial native Blueprint could not be admitted");
        return new(graph,hash);
    }
    public byte[] Record(string text)=>JsonSerializer.SerializeToUtf8Bytes(new {schema=1,node=Node,definitionHash=DefinitionHash,source=text});
    public static string InitialSource(FunctionSignature signature)=>
        string.Concat(signature.Args.Where(arg=>arg.IsOut).Select(arg=>arg.Name+" = "+(arg.Type switch
        {
            "int"=>"0", "bool"=>"false", "string"=>"\"\"", _=>throw new InvalidDataException("Unsupported initial output type")
        })+";\n"))+InitialSource(signature.Return);
    public static string InitialSource(string type)=>type switch
    {
        "int"=>"return 0;", "bool"=>"return false;", "string"=>"return \"\";", "void"=>"return;",
        _=>throw new InvalidDataException("Unsupported initial return type")
    };
}
