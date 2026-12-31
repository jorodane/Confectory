using System.Text.Json.Nodes;
using Confectory.Core;

// The original ImplementationCopy selected C# -> native method-context
// Blueprint shape, using the exact already-confirmed donor rather than
// a user supplied file path. This is definition derivation only.
internal static class NativeWholeImplementationCopy
{
    public static CreatedBlueprint Create(string featureSource,string implementationSource,string recordFile,string donor,string sourceIdentity,string bodyOrigin,string? bodyTarget=null,Dictionary<string,string>? contextContracts=null)
    {
        var feature=new Parser(featureSource,"<copy-public-contract>").ParseElement();
        var implementation=new Parser(implementationSource,"<copy-private-provider>").ParseElement();
        var signature=implementation.Signature!;string target=bodyTarget??implementation.Bodies.Single().Key;
        if(!implementation.Bodies.TryGetValue(target,out var selected)||selected.SourceKind!="blueprint")throw new InvalidDataException("Exact copied implementation target required");
        if(feature.Kind!="function"||feature.Parent is not null||feature.Provides.Count!=0||
            implementation.Kind!="implementation"||implementation.Id==donor||implementation.Function!=feature.Id||
            implementation.Parent is not null||implementation.Imports.Count!=0&&contextContracts is null||!signature.Matches(feature.Signature)||
            signature.Args.Any(arg=>arg.Mode is not (null or "ref" or "out")||arg.Type is not ("int" or "bool" or "string"))||
            signature.Return is not ("int" or "bool" or "string" or "void"))
            throw new InvalidDataException("Exact independent primitive scoped provider copy required");
        string id=CreatedBlueprint.Node;
        var context=FeatureBlueprint.ImplementationContext(implementation);
        var arguments=new JsonObject();
        foreach(var argument in signature.Args.Where(arg=>!arg.IsOut))arguments[argument.Name]=new JsonObject{["input"]=argument.Name};
        var graph=new JsonObject
        {
            ["schema"]=1,["profile"]=signature.Args.Any(arg=>arg.Mode is "ref" or "out")?FeatureBlueprint.ExternalRefsProfile:FeatureBlueprint.ImplicitProfile,["feature"]=feature.Id,
            ["contractHash"]=FeatureBlueprint.ContractHash(feature),["entry"]=id,
            ["nodes"]=new JsonArray(new JsonObject{
                ["id"]=id,["kind"]="code",["control"]="next",["intent"]="기존 구현 복사",
                ["signature"]=FeatureBlueprint.SignatureDocument(signature),["arguments"]=arguments,["implementation"]=recordFile,
                ["implementationContext"]=context.DeepClone(),["sourceIdentity"]=sourceIdentity}),
            ["edges"]=new JsonArray(new JsonObject{["from"]=id,["port"]="next",["to"]="exit:return"}),
            ["exits"]=new JsonObject{["return"]=signature.Return=="void"?null:new JsonObject{["node"]=id}},
            ["copySource"]=new JsonObject{["implementation"]=donor,["target"]=target,["bodyOrigin"]=bodyOrigin,["sourceKind"]="csharp"}
        };
        var definitions=FeatureBlueprint.Execute(new JsonObject{
            ["operation"]="featureBlueprintNodes",["featureSource"]=featureSource,
            ["graph"]=graph.DeepClone(),["featureContracts"]=contextContracts is null?new JsonObject():new JsonObject(contextContracts.Select(row=>new KeyValuePair<string,JsonNode?>(row.Key,JsonValue.Create(row.Value)))),
            ["implementationContext"]=context.DeepClone(),["bodyTarget"]=target});
        if(definitions["state"]?.ToString()!="node-definitions"||definitions["nodes"] is not JsonArray rows||
            rows.SingleOrDefault(node=>node?["id"]?.ToString()==id)?["definitionHash"]?.GetValue<string>() is not { } hash)
            throw new InvalidDataException("Native whole implementation copy could not be admitted");
        return new(graph,hash);
    }
}
