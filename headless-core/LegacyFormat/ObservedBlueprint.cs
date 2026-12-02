using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Detached, direct project-owned synchronous Blueprint. This is declaration
// and node-record validation only; it never assembles or executes authored code.
internal sealed record ObservedBlueprint(string Implementation, string Cell,
    string FeatureSource, string ImplementationSource, byte[] GraphBytes,
    Dictionary<string, byte[]> Sources)
{
    // Runtime-only catalog derived from the approved baseline and validated
    // function creation receipts. It never changes the stored baseline format.
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyDictionary<string,string>? CallContracts { get; init; }

    public JsonObject Contracts(JsonObject graph)
    {
        var contracts=new JsonObject();
        foreach(string id in BlueprintTree.Nodes(graph).Where(entry=>entry.Node["kind"]?.ToString()=="call")
            .Select(entry=>entry.Node["feature"]!.GetValue<string>()).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if(CallContracts is null||!CallContracts.TryGetValue(id,out var source))
                throw new InvalidDataException("Unknown admitted Blueprint call contract");
            contracts[id]=source;
        }
        return contracts;
    }

    // Builder requires the canonical typed imports in the physical implementation
    // declaration. Derive them exclusively from the visible confirmed native graph.
    public string ImplementationWithCalls(JsonObject graph)
    {
        string source=ImplementationSource;
        var implementation=new Parser(source,"<observed-implementation>").ParseElement();
        foreach(var (id,contract) in Contracts(graph))
        {
            var feature=new Parser(contract!.GetValue<string>(),"<admitted-call>").ParseElement();
            string alias=FeatureBlueprint.ImportAlias(id);
            if(implementation.Imports.TryGetValue(alias,out var prior))
            {
                if(prior.Id!=id||prior.Scope is not null||!prior.Signature.Matches(feature.Signature))
                    throw new InvalidDataException("Conflicting canonical Blueprint import");
                continue;
            }
            source=LegacyDirectDataEdit.InsertStatement(source,$"import {id} as {alias} {feature.Signature!.Format(false)};");
        }
        return source;
    }

    internal static JsonObject ParseObject(byte[] bytes)
    {
        using var doc = JsonDocument.Parse(bytes);
        void Unique(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                var names = new HashSet<string>(StringComparer.Ordinal);
                foreach (var property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate Blueprint JSON property");
                    Unique(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (var item in element.EnumerateArray()) Unique(item);
        }
        Unique(doc.RootElement);
        return JsonNode.Parse(bytes)?.AsObject() ?? throw new InvalidDataException("Blueprint object required");
    }

    public (string BodyHash, string[] Nodes) Lower(JsonObject graph)
    {
        var implementation = new Parser(ImplementationWithCalls(graph), "<observed-implementation>").ParseElement();
        var records = new JsonObject();
        var nodes = BlueprintTree.Nodes(graph).Where(item => item.Node["kind"]?.ToString() == "code").ToArray();
        foreach (var item in nodes) records[item.Key] = ParseObject(Sources[item.Key]);
        var result = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintAssemble", ["featureSource"] = FeatureSource,
            ["graph"] = graph.DeepClone(), ["featureContracts"] = Contracts(graph),
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"] = "common", ["implementations"] = records
        });
        if (result["state"]?.ToString() != "source-assembled")
            throw new InvalidDataException("Selected Blueprint could not be lowered");
        return (result["bodyHash"]!.GetValue<string>(), nodes.Select(item => item.Key).ToArray());
    }

    public void Verify()
    {
        var feature = new Parser(FeatureSource, "<observed-feature>").ParseElement();
        var implementation = new Parser(ImplementationSource, "<observed-implementation>").ParseElement();
        if (feature.Kind != "function" || implementation.Kind != "implementation" ||
            implementation.Id != Implementation || implementation.Function != feature.Id ||
            feature.Parent is not null || implementation.Parent is not null ||
            feature.Signature is null || !feature.Signature.Matches(implementation.Signature) ||
            feature.Provides.Count != 1 || !feature.Provides.TryGetValue(feature.Id, out var provided) ||
            provided.Id != Implementation || implementation.Imports.Count != 0 ||
            implementation.Tool is not null || implementation.Bodies.Count != 1 ||
            !implementation.Bodies.TryGetValue("common", out var body) || body.SourceKind != "blueprint")
            throw new InvalidDataException("Direct single-function common Blueprint required");

        var graph = ParseObject(GraphBytes);
        if (graph["profile"]?.ToString() != FeatureBlueprint.NestedProfile ||
            graph["feature"]?.ToString() != feature.Id ||
            graph["contractHash"]?.ToString() != FeatureBlueprint.ContractHash(feature) ||
            !BlueprintCellRemoval.Options(graph).Contains(Cell, StringComparer.Ordinal) ||
            graph["nodes"]!.AsArray().Single(node => node?["id"]?.ToString() == Cell)?["kind"]?.ToString() != "graph")
            throw new InvalidDataException("Selected owned serial compound is not removable");

        var entries = BlueprintTree.Nodes(graph).ToArray();
        if (entries.Any(entry => entry.Node["kind"]?.ToString() is not ("code" or "graph")) ||
            entries.Count(entry => entry.Node["kind"]?.ToString() == "code") != Sources.Count)
            throw new InvalidDataException("Only authored code leaves and serial compounds supported");
        Check(graph);
        Check(BlueprintCellRemoval.Remove(graph, Cell));

        void Check(JsonObject view)
        {
            var definitions = FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"] = "featureBlueprintNodes", ["featureSource"] = FeatureSource,
                ["graph"] = view.DeepClone(), ["featureContracts"] = new JsonObject(),
                ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
                ["bodyTarget"] = "common"
            });
            if (definitions["state"]?.ToString() != "node-definitions")
                throw new InvalidDataException("Unsupported Blueprint node definitions");
            var nodes = definitions["nodes"]!.AsArray().Concat(definitions["nestedNodes"]?.AsArray() ?? new JsonArray());
            foreach (var entry in BlueprintTree.Nodes(view).Where(item => item.Node["kind"]?.ToString() == "code"))
            {
                if (!Sources.TryGetValue(entry.Key, out var bytes))
                    throw new InvalidDataException("Missing retained Blueprint node");
                var record = ParseObject(bytes);
                var definition = nodes.SingleOrDefault(node => node?["id"]?.ToString() == entry.Key);
                if (record.Count != 4 || record["schema"]?.GetValue<int>() != 1 ||
                    record["node"]?.ToString() != entry.Node["id"]?.ToString() ||
                    record["source"] is not JsonValue source || !source.TryGetValue<string>(out _) ||
                    definition is null || record["definitionHash"] is not JsonValue hash ||
                    !hash.TryGetValue<string>(out var digest) || digest != definition["definitionHash"]?.ToString())
                    throw new InvalidDataException("Stale or unsupported Blueprint node record");
            }
        }
    }
}
