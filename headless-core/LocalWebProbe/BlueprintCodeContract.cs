using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRouteEditor
{
    // Same confirmed node definition and body receipt as native enum
    // reapplication, but an ordinary input contract. No textual rewriting,
    // implicit conversions, inferred connections, or compiler on Save.
    bool HasCodeEdits=>enums.Values.Any(edit=>edit.Code&&previousEnums.ContainsKey(edit.Target));
    static bool CodeEligible(JsonObject node)=>node["kind"]?.ToString()=="code"&&node["control"]?.ToString()=="next"&&
        node["implementationContext"] is null&&node["forwardCallerStorage"]?.GetValue<bool>()!=true&&node["async"]?.GetValue<bool>()!=true&&
        node["signature"] is JsonObject signature&&signature["return"]?.ToString() is "void" or "int" or "bool" or "string"&&
        signature["args"] is JsonArray args&&args.Count<=4&&args.All(arg=>arg is JsonObject p&&p.Count==2&&p["type"]?.ToString() is "int" or "bool" or "string")&&
        node["arguments"] is JsonObject;
    static JsonObject CodeContract(JsonObject node)=>new()
    {
        ["signature"]=node["signature"]!.DeepClone(),["arguments"]=node["arguments"]!.DeepClone()
    };
    static bool InputLiteral(JsonObject arg,JsonNode? value)
    {
        if(value is not JsonObject binding||binding.Count!=1||binding["constant"] is not JsonValue literal)return false;
        return arg["type"]?.ToString() switch
        {
            "int"=>literal.TryGetValue<int>(out _),
            "bool"=>literal.TryGetValue<bool>(out _),
            "string"=>literal.TryGetValue<string>(out var text)&&AuthoredSourceTarget.Valid(text),
            _=>false
        };
    }
    EnumPlan? PrepareCode(EnumEdit edit,JsonElement value,RevisionValue source)
    {
        try
        {
            if(ReadEnum(edit,value) is not { } data||source.Value.ValueKind!=JsonValueKind.String||source.Value.GetString() is not { } currentBody||
                data["definitionHash"]?.ToString()!=Hash(edit.Node)||data["sourceHash"]?.ToString()!=SourceHash(currentBody))return null;
            var prior=CodeContract(Node(edit.Node));
            if(data["signature"] is not JsonObject signature||signature.Count!=2||
                signature["return"]?.GetValue<string>()!=prior["signature"]!["return"]!.GetValue<string>()||
                signature["args"] is not JsonArray nextArgs||nextArgs.Count>4||data["arguments"] is not JsonObject arguments||
                arguments.Count!=nextArgs.Count||nextArgs.Any(arg=>arg is not JsonObject row||row.Count!=2||
                    row["type"]?.ToString() is not ("int" or "bool" or "string")||row["name"] is not JsonValue name||
                    !name.TryGetValue<string>(out var id)||!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-zA-Z_][a-zA-Z_0-9]{0,31}\z")||
                    !arguments.ContainsKey(id)))return null;
            string body=data["source"]!.GetValue<string>();
            var next=new JsonObject{["signature"]=signature.DeepClone(),["arguments"]=arguments.DeepClone()};
            var oldArgs=prior["signature"]!["args"]!.AsArray();
            var oldNames=oldArgs.Select(arg=>arg!["name"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
            var retained=nextArgs.Where(arg=>oldNames.Contains(arg!["name"]!.GetValue<string>())).ToArray();
            var added=nextArgs.Where(arg=>!oldNames.Contains(arg!["name"]!.GetValue<string>())).ToArray();
            bool add=nextArgs.Count==oldArgs.Count+1&&added.Length==1&&retained.Length==oldArgs.Count&&
                retained.Zip(oldArgs).All(pair=>JsonNode.DeepEquals(pair.First,pair.Second))&&
                oldNames.All(name=>JsonNode.DeepEquals(prior["arguments"]![name],arguments[name]))&&
                InputLiteral(added[0]!.AsObject(),arguments[added[0]!["name"]!.GetValue<string>()]);
            bool undo=previousEnums.TryGetValue(edit.Target,out var old)&&source.Version==old.Version&&
                JsonNode.DeepEquals(old.Contract,next)&&body==old.Body;
            if((!add&&!undo)||JsonNode.DeepEquals(next,prior))return null;
            var graph=current.DeepClone().AsObject();
            var changed=graph["nodes"]!.AsArray().OfType<JsonObject>().Single(node=>node["id"]?.ToString()==edit.Node);
            changed["signature"]=signature.DeepClone();changed["arguments"]=arguments.DeepClone();
            if(!CodeEligible(changed))return null;
            var implementation=new Parser(observed.ImplementationWithCalls(graph),"<node-contract-reapply>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
                ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var hashes=definitions["nodes"]!.AsArray().ToDictionary(row=>row!["id"]!.GetValue<string>(),row=>row!["definitionHash"]!.GetValue<string>(),StringComparer.Ordinal);
            if(!hashes.TryGetValue(edit.Node,out var hash)||currentSources.Keys.Where(id=>id!=edit.Node).Any(id=>!hashes.TryGetValue(id,out var unchanged)||unchanged!=Hash(id)))return null;
            var sources=new Dictionary<string,byte[]>(currentSources,StringComparer.Ordinal);
            var record=ObservedBlueprint.ParseObject(sources[edit.Node]);record["definitionHash"]=hash;record["source"]=body;
            sources[edit.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            _=(observed with{Sources=sources}).Lower(graph);
            if(CreateRoutes(graph,sources) is not { } routes)return null;
            return new(graph,sources,prior,currentBody,source.Version+1,edit,routes);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
}
