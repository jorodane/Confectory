using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Emits a disposable normal-format fixture for the acceptance harness.
internal static class DeclaredBlueprintFixture
{
    public static void Write() => Console.WriteLine(JsonSerializer.Serialize(Files()));

    internal static Dictionary<string, string> Files(bool expanded=false)
    {
        const string featureId = "Sample.Warehouse::Pair";
        const string implementationId = "Sample.Warehouse::PairBody";
        const string feature = "function " + featureId + " () -> int { provide " + featureId + " with " + implementationId + "; }";
        const string implementation = "implementation " + implementationId + " for " + featureId + " () -> int { blueprint common \"graph.json\"; }";
        var graph = CompoundDraft.Read();
        graph["feature"] = featureId;
        graph["contractHash"] = FeatureBlueprint.ContractHash(new Parser(feature, "<fixture>").ParseElement());
        graph["nodes"]!.AsArray()[1]!["id"] = "group";
        graph["edges"]!.AsArray()[0]!["to"] = "group";
        graph["edges"]!.AsArray()[1]!["from"] = "group";

        if(expanded)
        {
            var rootNodes=graph["nodes"]!.AsArray();var edges=graph["edges"]!.AsArray();
            edges.RemoveAt(edges.Count-1);
            string prior="after";
            foreach(string name in new[]{"middle","tailRoot","finish"})
            {
                rootNodes.Add(new JsonObject{["id"]=name,["kind"]="code",["control"]="next",
                    ["implementation"]=name+".node.json",["signature"]=new JsonObject{["args"]=new JsonArray(),["return"]="void"},
                    ["arguments"]=new JsonObject()});
                edges.Add(new JsonObject{["from"]=prior,["to"]=name,["port"]="next"});prior=name;
            }
            edges.Add(new JsonObject{["from"]=prior,["to"]="exit:return",["port"]="next"});
        }
        foreach (var item in BlueprintTree.Nodes(graph)) item.Node["intent"] = "Fixture " + item.Key;

        var definitions = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintNodes", ["featureSource"] = feature,
            ["graph"] = graph.DeepClone(), ["featureContracts"] = new JsonObject(),
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(new Parser(implementation, "<fixture>").ParseElement()),
            ["bodyTarget"] = "common"
        });
        if (definitions["state"]?.ToString() != "node-definitions")
            throw new InvalidOperationException(definitions.ToJsonString());
        var nodes = definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray() ?? new JsonArray());
        var files = new Dictionary<string, string>
        {
            ["pair.celem"] = feature,
            ["pair-body.celem"] = implementation,
            ["graph.json"] = graph.ToJsonString()
        };
        foreach (var item in BlueprintTree.Nodes(graph).Where(item => item.Node["kind"]?.ToString() == "code"))
        {
            var definition = nodes.Single(node => node?["id"]?.ToString() == item.Key);
            files.Add(item.Node["implementation"]!.GetValue<string>(), new JsonObject
            {
                ["schema"] = 1, ["node"] = item.Node["id"]!.DeepClone(),
                ["definitionHash"] = definition!["definitionHash"]!.DeepClone(),
                ["source"] = item.Key == "before" ? "return 11;" : "return;"
            }.ToJsonString());
        }
        return files;
    }
}
