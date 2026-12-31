using System.Text.Json;
using Confectory.Core;

// An explicit public Function returning a typed handle. Neither a selection ID
// nor an Information value is a source of instances.
internal sealed record ContextReferenceSource(string Owner,string Function,string Provider,string Signature,string ReturnType)
{
    public static bool Eligible(Manifest project,Element owner,Element function,Element implementation)
    {
        bool Local(string id)=>PackPaths.Namespace(id)==project.Namespace;
        return Local(owner.Id)&&Local(function.Id)&&Local(implementation.Id)&&
            project.Dependencies.ContainsKey("Confectory.ObjectModel")&&owner.Provides.TryGetValue(function.Id,out var supplied)&&
            supplied.Id==implementation.Id&&function.Signature is {Args.Count:0} signature&&
            InformationReferences.IsType(signature.Return)&&!signature.Return.EndsWith("[]",StringComparison.Ordinal)&&
            NativeContextAction.Direct(function)&&function.Provides.Count==1&&
            function.Provides.TryGetValue(function.Id,out var self)&&self.Id==implementation.Id&&
            implementation.Function==function.Id&&signature.Matches(implementation.Signature)&&
            NativeContextAction.Direct(implementation,allowImports:true)&&implementation.Provides.Count==0&&
            implementation.Imports.Count==1&&implementation.Imports.Values.Single() is {Id:"Confectory.ObjectModel::Create",Scope:null}&&
            implementation.Bodies.Count>0&&implementation.Bodies.Values.All(body=>body.SourceKind=="csharp");
    }

    public static ContextReferenceSource Read(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Object||value.EnumerateObject().Count()!=1||
            !value.TryGetProperty("$reference",out var row)||row.ValueKind!=JsonValueKind.Object||
            row.EnumerateObject().Count()!=5)
            throw new InvalidDataException("Explicit selected reference Function required");
        string Field(string key)=>row.TryGetProperty(key,out var field)&&field.ValueKind==JsonValueKind.String&&
            field.GetString() is {Length:>0 and <=1024} text?text:throw new InvalidDataException("Exact reference Function required");
        return new(Field("owner"),Field("function"),Field("provider"),Field("signature"),Field("returnType"));
    }
}
