using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    // Existing explicitly async public root. A direct ordinary zero-input
    // void leaf may be explicitly enabled as a native Task with authored
    // body. The exact inverse is available only before completion wiring
    // or another body change; no implicit await/whole-function migration.
    static bool SyncLeafEligible(JsonObject node)=>node["kind"]?.ToString()=="code"&&node["control"]?.ToString()=="next"&&
        node["async"] is null&&node["implementationContext"] is null&&node["executionEnum"] is null&&
        node[BlueprintCompletionBranch.Metadata] is null&&node[BlueprintCompletionAdapter.Metadata] is null&&
        node["signature"]?["return"]?.ToString()=="void"&&node["signature"]?["args"] is JsonArray args&&args.Count==0&&
        node["arguments"] is JsonObject arguments&&arguments.Count==0;
    static JsonObject AsyncContract(JsonObject node)
    {
        var contract=new JsonObject{["enabled"]=node["async"]?.GetValue<bool>()==true};
        if(node["waitMilliseconds"] is JsonValue delay)contract["waitMilliseconds"]=delay.DeepClone();
        if(node["asyncRepeat"] is JsonObject repeat)contract["asyncRepeat"]=repeat.DeepClone();
        return contract;
    }
    EnumPlan? PrepareAsync(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(ReadEnum(edit,value) is not { } data||data["enabled"] is not JsonValue selected||!selected.TryGetValue<bool>(out bool enabled)||
                source.Value.ValueKind!=JsonValueKind.String||source.Value.GetString() is not { } currentBody||
                data["definitionHash"]?.ToString()!=Hash(edit.Node)||data["sourceHash"]?.ToString()!=SourceHash(currentBody))return null;
            var prior=AsyncContract(Node(edit.Node));
            if(prior["enabled"]!.GetValue<bool>()==enabled)return null;
            string body=data["source"]!.GetValue<string>();
            var graph=current.DeepClone().AsObject();
            var changed=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==edit.Node);
            if(enabled)
            {
                if(!SyncLeafEligible(changed))return null;
                if(data.ContainsKey("asyncRepeat")){
                    if(data["asyncRepeat"] is not JsonObject repeat)return null;
                    changed["asyncRepeat"]=repeat.DeepClone(); // validated by FeatureBlueprint before publishing
                }
                if(data.ContainsKey("waitMilliseconds"))
                {
                    if(data["waitMilliseconds"] is not JsonValue wait||!wait.TryGetValue<int>(out int ms)||ms<1)return null;
                    changed["waitMilliseconds"]=ms;
                }
                BlueprintCompletionBranch.Set(changed,true,BlueprintTree.SourceId(observed.Implementation+"/body:"+observed.BodyTarget,edit.Node));
            }
            else
            {
                if(!previousEnums.TryGetValue(edit.Target,out var old)||old.Version!=source.Version||
                    old.Contract["enabled"]?.GetValue<bool>()!=false||old.Body!=body||
                    changed[BlueprintCompletionBranch.Metadata] is not null||changed[BlueprintCompletionAdapter.Metadata] is not null||
                    graph["edges"]!.AsArray().Any(edge=>edge?["from"]?.ToString()==edit.Node&&edge?["port"]?.ToString()=="completion"))return null;
                if(data.ContainsKey("waitMilliseconds")||data.ContainsKey("asyncRepeat"))return null;
                changed.Remove("asyncRepeat");
                changed.Remove("waitMilliseconds");
                changed.Remove("async");
                if(!SyncLeafEligible(changed))return null;
            }
            var implementation=new Parser(observed.ImplementationWithCalls(graph),"<async-node-reapplication>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
                ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var hashes=definitions["nodes"]!.AsArray().ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["definitionHash"]!.GetValue<string>(),StringComparer.Ordinal);
            if(!hashes.TryGetValue(edit.Node,out var hash)||currentSources.Keys.Where(id=>id!=edit.Node).Any(id=>!hashes.TryGetValue(id,out var other)||other!=Hash(id)))return null;
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[edit.Node]);record["definitionHash"]=hash;record["source"]=body;
            sources[edit.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            _=(observed with{Sources=sources}).Lower(graph);
            if(CreateRoutes(graph,sources) is not { } nextRoutes)return null;
            return new(graph,sources,prior,currentBody,source.Version+1,edit,nextRoutes);
        }
        catch(Exception e)when(e is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
}
