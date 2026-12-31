using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    // Exact captured native serial After + its immediately following
    // authored frame. No caller/ABI adaptation, inferred bindings,
    // unapproved declarations, or arbitrary source-region discovery.
    void AdmitCapturedWrappers(JsonObject graph)
    {
        if(!observed.ImportedCalls||observed.ScopedNativeProof||observed.ScopedProviderProof||
            graph["profile"]?.ToString()!=FeatureBlueprint.MethodsProfile)return;
        foreach(var call in graph["nodes"]!.AsArray().OfType<JsonObject>().Where(node=>
            node["kind"]?.ToString()=="call"&&node["control"]?.ToString()=="next"&&node["postCall"] is JsonObject))
        {
            string id=call["id"]!.GetValue<string>();
            var outgoing=graph["edges"]!.AsArray().Where(row=>row?["from"]?.ToString()==id).ToArray();
            if(outgoing is not [var edge]||edge?["port"]?.ToString()!="next"||edge["to"]?.ToString() is not { } next||
                graph["edges"]!.AsArray().Count(row=>row?["to"]?.ToString()==next)!=1||
                graph["nodes"]!.AsArray().OfType<JsonObject>().SingleOrDefault(node=>node["id"]?.ToString()==next) is not { } frame||
                frame["kind"]?.ToString()!="code"||frame["control"]?.ToString()!="next"||
                !currentSources.TryGetValue(next,out var bytes)||ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))continue;
            var source=new RevisionTarget(observed.ScopeId,"node:"+next);
            if(enums.Values.Any(edit=>edit.Source==source))continue;
            var target=new RevisionTarget(observed.ScopeId,"$captured-after:"+id);
            enums.Add(target,new(target,id,source,Wrapper:true));
        }
    }
    static JsonObject WrapperContract(JsonObject call)
    {
        var after=call["postCall"]!.AsObject();
        return new(){["after"]=after["source"]!.DeepClone(),["helpers"]=after["helpers"]!.DeepClone(),["contractHash"]=after["contractHash"]!.DeepClone()};
    }
    string DefinitionHash(EnumEdit edit)=>edit.Wrapper?SourceHash(Node(edit.Node).ToJsonString()):Hash(edit.Node);
    EnumPlan? PrepareWrapper(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(ReadEnum(edit,value) is not { } data||source.Value.ValueKind!=JsonValueKind.String||
                source.Value.GetString() is not { } body||data["definitionHash"]?.ToString()!=DefinitionHash(edit)||
                data["sourceHash"]?.ToString()!=SourceHash(body)||data["after"] is not JsonValue a||
                !a.TryGetValue<string>(out string? after)||!AuthoredSourceTarget.Valid(after)||
                data["helpers"] is not JsonValue h||!h.TryGetValue<string>(out string? helpers)||!AuthoredSourceTarget.Valid(helpers))return null;
            var prior=WrapperContract(Node(edit.Node));
            if(data["contractHash"]?.ToString()!=prior["contractHash"]?.ToString())return null;
            var graph=current.DeepClone().AsObject();
            var call=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==edit.Node);
            string id=call["feature"]!.GetValue<string>();
            var contract=new Parser(observed.Contracts(graph)[id]!.GetValue<string>(),"<captured-after>").ParseElement();
            var prepared=BlueprintCallAfter.Prepare(contract,prior["contractHash"]!.GetValue<string>(),after,helpers);
            call["postCall"]=new JsonObject{["contractHash"]=prepared["contractHash"]!.DeepClone(),["source"]=prepared["source"]!.DeepClone(),["helpers"]=prepared["helpers"]!.DeepClone()};
            var implementation=new Parser(observed.ImplementationWithCalls(graph),"<captured-after>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
                ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var hashes=definitions["nodes"]!.AsArray().ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["definitionHash"]!.GetValue<string>(),StringComparer.Ordinal);
            if(currentSources.Keys.Any(key=>!hashes.TryGetValue(key,out var hash)||hash!=Hash(key)))return null;
            string frame=edit.Source.FieldId["node:".Length..];
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[frame]);record["source"]=data["source"]!.GetValue<string>();
            sources[frame]=Encoding.UTF8.GetBytes(record.ToJsonString());
            if(JsonNode.DeepEquals(graph,current)&&body==data["source"]!.GetValue<string>())return null;
            _=(observed with {Sources=sources}).Lower(graph);
            return new(graph,sources,prior,body,source.Version+1,edit,new());
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException){return null;}
    }
}
