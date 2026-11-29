using System.Text;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// The pure public lowering seam is reusable without reproducing the internal
// Builder's file-based node ownership machinery. Restrict to the original
// synchronous call and private composite profiles: there are no separate node source records,
// property observations, helpers, or target-only node syntax checks to omit.
internal static class SharedBlueprint
{
    internal sealed record Lowered(string Code, string Evidence);
    internal static Lowered Lower(LegacyRead read, Element implementation, Body body,
        string path, string target, TargetTool tool)
    {
        var registry = read.Registry!;
        var feature = registry.Get(implementation.Function!, "function");
        if (body.Origin != implementation.Id || BlueprintAsync.Has(feature) ||
            BlueprintExecutionBranches.Has(feature))
            throw new InvalidOperationException("Direct synchronous Blueprint body required");
        if (tool.Element.Id != "Confectory.Build.DotNet::" + (target == "portable" ? "Portable" : "Linux") ||
            Path.GetFileName(tool.Path) != "Confectory.Build.DotNet.dll" ||
            target is not ("portable" or "linux") ||
            !tool.Element.Options.TryGetValue("mode", out var mode) || mode != target ||
            tool.Info["blueprintProfile"]?.ToString() != FeatureBlueprint.Profile)
            throw new InvalidOperationException("Original .NET Blueprint target required");
        byte[] bytes = read.Read(path);
        var graph = JsonNode.Parse(new UTF8Encoding(false, true).GetString(bytes))?.AsObject()
            ?? throw new InvalidDataException("Blueprint graph object required");
        int remaining = 256;
        bool Supported(JsonObject current, int depth)
        {
            string? profile = current["profile"]?.ToString();
            if (depth > 8 || profile is not (FeatureBlueprint.Profile or FeatureBlueprint.NestedProfile) ||
                (tool.Info["blueprintProfile"]?.ToString() != profile &&
                    !(tool.Info["blueprintProfiles"] is JsonArray profiles && profiles.Any(p => p?.ToString() == profile))) ||
                current["nodes"] is not JsonArray nodes ||
                current.Any(p => p.Key is not ("schema" or "profile" or "feature" or "contractHash" or "entry" or "nodes" or "edges" or "exits")))
                return false;
            foreach (var item in nodes)
            {
                if (--remaining < 0 || item is not JsonObject node ||
                    node["control"]?.ToString() is not ("next" or "branch"))
                    return false;
                bool composite = node["kind"]?.ToString() == "graph";
                if (node["kind"]?.ToString() != "call" && !composite ||
                    node.Any(p => p.Key is not ("id" or "kind" or "control" or "intent" or "signature" or "arguments") &&
                        p.Key != (composite ? "graph" : "feature")))
                    return false;
                if (composite && (profile != FeatureBlueprint.NestedProfile ||
                    node["signature"]?["args"] is not JsonArray args || args.Any(p => p?["mode"] is not null) ||
                    node["graph"] is not JsonObject child || !Supported(child, depth + 1)))
                    return false;
            }
            return true;
        }
        if (!Supported(graph, 0))
            throw new InvalidOperationException("Independent Blueprint supports only original synchronous call nodes and private call composites; authored node records and advanced profiles require final Build");
        var contracts = new JsonObject();
        string Source(string id) => new UTF8Encoding(false, true).GetString(read.Read(read.ElementPath(id)));
        foreach (var import in implementation.Imports.Values)
            contracts[import.Id] = Source(import.Id);
        var result = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintAssemble",
            ["featureSource"] = Source(feature.Id),
            ["graph"] = graph,
            ["featureContracts"] = contracts,
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"] = implementation.Bodies.First(p => p.Value == body).Key,
            ["propertyContracts"] = new JsonObject(),
            ["implementations"] = new JsonObject()
        });
        if (result["state"]?.ToString() != "source-assembled")
            throw new BuildError("BLUEPRINT_NOT_READY", result.ToJsonString(), new(path));
        foreach (var imported in result["imports"]!.AsArray())
            if (imported!["binding"]?.ToString() != "canonical" ||
                !implementation.Imports.TryGetValue(imported["alias"]!.ToString(), out var declared) ||
                declared.Id != imported["feature"]!.ToString())
                throw new BuildError("BLUEPRINT_IMPORT", "Declare exact typed Blueprint import", implementation.Loc);
        // Nested lowering uses the original explicit interface-entry wrapper
        // even for ordinary by-value signatures; pass the declared function
        // signature just as Builder.CompilePack does.
        bool explicitEntry = result["explicitEntry"]!.GetValue<bool>();
        if (result["nodeSources"]!.AsArray().Count != 0 ||
            (explicitEntry && graph["profile"]?.ToString() != FeatureBlueprint.NestedProfile) ||
            result["members"]!.ToString().Length != 0)
            throw new InvalidOperationException("Unsupported independent Blueprint lowering output");
        string code = Generation.ImplementationSource(implementation, result["body"]!.ToString(), "graph:" + feature.Id,
            entry: explicitEntry ? feature.Signature : null, feature: feature);
        string evidence = JsonData.Digest(new { feature = feature.Id, target, tool = tool.Identity,
            graph = JsonData.HashBytes(bytes), generator = result["generator"]!.ToString(), bodyHash = result["bodyHash"]!.ToString() });
        return new(code, evidence);
    }
}
