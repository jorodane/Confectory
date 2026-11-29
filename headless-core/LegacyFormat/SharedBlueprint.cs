using System.Text;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// The pure public lowering seam is reusable without reproducing the internal
// Builder's file-based node ownership machinery. Restrict to the original
// synchronous call-only profile: there are no separate node source records,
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
        if (graph["profile"]?.ToString() != FeatureBlueprint.Profile ||
            graph["nodes"] is not JsonArray nodes || nodes.Count > 256 ||
            graph.Any(p => p.Key is not ("schema" or "profile" or "feature" or "contractHash" or "entry" or "nodes" or "edges" or "exits")) ||
            nodes.Any(n => n is not JsonObject node || node["kind"]?.ToString() != "call" ||
                node.Any(p => p.Key is not ("id" or "kind" or "control" or "intent" or "signature" or "arguments" or "feature"))))
            throw new InvalidOperationException("Independent Blueprint supports only original synchronous call nodes; authored node records and advanced profiles require final Build");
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
        if (result["nodeSources"]!.AsArray().Count != 0 ||
            result["explicitEntry"]!.GetValue<bool>() || result["members"]!.ToString().Length != 0)
            throw new InvalidOperationException("Unsupported independent Blueprint lowering output");
        string code = Generation.ImplementationSource(implementation, result["body"]!.ToString(), "graph:" + feature.Id,
            feature: feature);
        string evidence = JsonData.Digest(new { feature = feature.Id, target, tool = tool.Identity,
            graph = JsonData.HashBytes(bytes), generator = result["generator"]!.ToString(), bodyHash = result["bodyHash"]!.ToString() });
        return new(code, evidence);
    }
}
