using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    JsonObject RootAsyncContract()
    {
        var feature=new Parser(RootAsync!.Current,"<root-async-current>").ParseElement();
        return new(){["enabled"]=BlueprintAsync.Has(feature),["completion"]=BlueprintAsync.Read(feature)?["completion"]?.GetValue<string>()??"completion"};
    }
    EnumPlan? PrepareRootAsync(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(RootAsync is not {Enabled:true} binding||ReadEnum(edit,value) is not { } data||
                data["enabled"] is not JsonValue selected||!selected.TryGetValue<bool>(out bool enabled)||
                data["completion"] is not JsonValue choice||!choice.TryGetValue<string>(out var completion)||
                source.Value.ValueKind!=JsonValueKind.String||source.Value.GetString() is not { } currentBody||
                data["definitionHash"]?.ToString()!=Hash(edit.Node)||data["sourceHash"]?.ToString()!=SourceHash(currentBody))return null;
            var prior=RootAsyncContract();if(prior["enabled"]!.GetValue<bool>()==enabled)return null;
            string body=data["source"]!.GetValue<string>();
            var graph=current.DeepClone().AsObject();
            var node=graph["nodes"]!.AsArray().OfType<JsonObject>().Single();
            if(enabled)
            {
                BlueprintCompletionBranch.Set(node,true,BlueprintTree.SourceId(observed.Implementation+"/body:"+observed.BodyTarget,edit.Node));
            }
            else
            {
                if(!previousEnums.TryGetValue(edit.Target,out var old)||old.Version!=source.Version||old.Body!=body||
                    old.Contract["enabled"]?.GetValue<bool>()!=false||completion!=old.Contract["completion"]?.GetValue<string>()||node["completionBranch"] is not null||
                    graph["edges"]!.AsArray().Any(edge=>edge?["port"]?.ToString()=="completion"))return null;
                node.Remove("async");
            }
            string featureSource=binding.Source(enabled,completion);
            var feature=new Parser(featureSource,"<root-async-candidate>").ParseElement();
            graph["profile"]=enabled?BlueprintAsync.Profile:FeatureBlueprint.SwitchProfile;
            graph["contractHash"]=FeatureBlueprint.ContractHash(feature);
            var next=observed with{FeatureSource=featureSource};
            var implementation=new Parser(next.ImplementationWithCalls(graph),"<root-async-candidate>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=featureSource,
                ["graph"]=graph.DeepClone(),["featureContracts"]=next.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=next.BodyTarget});
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            string hash=definitions["nodes"]!.AsArray().Single(row=>row?["id"]?.ToString()==edit.Node)!["definitionHash"]!.GetValue<string>();
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[edit.Node]);record["definitionHash"]=hash;record["source"]=body;
            sources[edit.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            _=(next with{Sources=sources}).Lower(graph);
            return new(graph,sources,prior,currentBody,source.Version+1,edit,new(),featureSource);
        }
        catch(Exception e)when(e is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
}
