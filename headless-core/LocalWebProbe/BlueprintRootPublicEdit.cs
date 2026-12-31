using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    readonly Dictionary<string,JsonObject> publicMembers=new(StringComparer.Ordinal);
    JsonObject PublicRootContract()
    {
        var function=new Parser(RootAsync!.Current,"<public-root-current>").ParseElement();
        return new(){["members"]=BlueprintExecutionBranches.Read(function),
            ["branch"]=current["exits"]!.AsObject().Single().Value!["executionBranch"]!.DeepClone()};
    }
    EnumPlan? PreparePublicRoot(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(RootAsync is not {Enabled:true,PublicBranches:true} binding||ReadEnum(edit,value) is not { } data||
                data["members"] is not JsonArray members||members.Count is <1 or >16||data["branch"] is not JsonValue selected||
                !selected.TryGetValue<string>(out string? branch)||source.Value.ValueKind!=JsonValueKind.String||
                source.Value.GetString() is not { } text||data["source"]!.GetValue<string>()!=text||
                data["definitionHash"]?.ToString()!=Hash(edit.Node)||data["sourceHash"]?.ToString()!=SourceHash(text))return null;
            var prior=PublicRootContract();
            string featureSource=binding.PublicSource(members);
            var feature=new Parser(featureSource,"<public-root-candidate>").ParseElement();
            var next=BlueprintExecutionBranches.Read(feature).OfType<JsonObject>().ToDictionary(row=>row["id"]!.GetValue<string>(),StringComparer.Ordinal);
            var old=prior["members"]!.AsArray().OfType<JsonObject>().ToDictionary(row=>row["id"]!.GetValue<string>(),StringComparer.Ordinal);
            var added=next.Keys.Except(old.Keys,StringComparer.Ordinal).ToArray();var removed=old.Keys.Except(next.Keys,StringComparer.Ordinal).ToArray();
            if(added.Length+removed.Length!=1||old.Keys.Intersect(next.Keys,StringComparer.Ordinal).Any(id=>!JsonNode.DeepEquals(old[id],next[id]))||
                added.Any(id=>publicMembers.TryGetValue(id,out var known)&&!JsonNode.DeepEquals(known,next[id]))||
                !old.Keys.Where(next.ContainsKey).SequenceEqual(next.Keys.Where(old.ContainsKey)))return null;
            var graph=current.DeepClone().AsObject();
            var exits=graph["exits"]!.AsObject();var before=exits.DeepClone().AsObject();
            exits.Single().Value!["executionBranch"]=branch;
            BlueprintExecutionBranches.ValidateReturnSelections(feature,before,exits);
            graph["contractHash"]=FeatureBlueprint.ContractHash(feature);
            var observedNext=observed with{FeatureSource=featureSource};
            var implementation=new Parser(observedNext.ImplementationWithCalls(graph),"<public-root-candidate>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject{["operation"]="featureBlueprintNodes",["featureSource"]=featureSource,
                ["graph"]=graph.DeepClone(),["featureContracts"]=observedNext.Contracts(graph),
                ["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observedNext.BodyTarget});
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            string hash=definitions["nodes"]!.AsArray().Single(row=>row?["id"]?.ToString()==edit.Node)!["definitionHash"]!.GetValue<string>();
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[edit.Node]);record["definitionHash"]=hash;record["source"]=text;
            sources[edit.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            _=(observedNext with{Sources=sources}).Lower(graph);
            return new(graph,sources,prior,text,source.Version+1,edit,new(),featureSource);
        }
        catch(Exception e)when(e is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
}
