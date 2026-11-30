using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Legacy;
using Confectory.Core;

sealed partial class TrustedProject
{
    const string GraphFile = "graph.json";
    const string NodeFile = "box-second.node.json";
    const string NodeId = "box/second";
    const string OriginalNodeText = "return checked(value + 1);";

    byte[] NodeRecord(string text) => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(approved[NodeFile])
        .Replace(JsonSerializer.Serialize(OriginalNodeText), JsonSerializer.Serialize(text), StringComparison.Ordinal));

    public DirectNodeSnapshot InspectNode()
    {
        var node = DirectNodeSave.Inspect(Manifest, Implementation, "common", NodeId);
        if (node.RecordHash != JsonData.HashBytes(NodeRecord(node.Text)))
            throw new IOException("Node record differs outside the approved source token");
        return node;
    }

    public DirectNodeSnapshot SaveNode(string text, string revision)
    {
        _ = InspectNode();
        var result = DirectNodeSave.Save(Manifest, Implementation, "common", NodeId, text, revision);
        if (result.Changed) approval = null;
        return result.Node;
    }

    public bool CanRunNode(string project, DirectNodeSnapshot node) =>
        node.Text == OriginalNodeText || approval == (project, node.Revision, node.RecordHash);

    static readonly string[] ToolFiles =
    [
        "Confectory.Build.DotNet.dll", "Confectory.Build.DotNet.deps.json",
        "Confectory.Build.DotNet.runtimeconfig.json", "Microsoft.CodeAnalysis.dll",
        "Microsoft.CodeAnalysis.CSharp.dll"
    ];

    // Branch and nested two-call composite from LegacyDemo/SharedCompositeSmoke.
    // The probe's Step throws on negative input, making an untaken call observable.
    static Dictionary<string, byte[]> BlueprintFiles()
    {
        string[] fixture =
        [
            "project.cproj", "public.celem", ObjectFile, "evaluate.celem",
            "guard.celem", "guard-body.celem", "guard.csbody",
            "step.celem", "step-body.celem", "step.csbody"
        ];
        var files = fixture.ToDictionary(path => path, path =>
            Resource("LocalWebProbe.BlueprintSample." + path));
        foreach (string name in new[] { "pack.cpack", "portable.celem", "linux.celem" })
            files.Add("target/" + name, Resource("ProbeTarget." + name));

        const string guard = "Probe.App::Guard", step = "Probe.App::Step";
        files["evaluate-body.celem"] = Encoding.UTF8.GetBytes(
            $"implementation {Implementation} for {Entry} (int value,bool enabled) -> int {{ "
            + $"import {guard} as {FeatureBlueprint.ImportAlias(guard)} (bool) -> bool; "
            + $"import {step} as {FeatureBlueprint.ImportAlias(step)} (int) -> int; "
            + "blueprint common \"graph.json\"; }\n");

        static JsonObject Signature(string result, string type, string name) =>
            FeatureBlueprint.SignatureDocument(new([new Parameter(type, name)], result));
        static JsonObject Bind(string source, string value) => new() { [source] = value };
        static JsonObject Edge(string from, string to, string port = "next") =>
            new() { ["from"] = from, ["to"] = to, ["port"] = port };
        static JsonObject Graph(string entry, JsonArray nodes, JsonArray edges, JsonObject exits) => new()
        {
            ["schema"] = 1, ["profile"] = FeatureBlueprint.NestedProfile,
            ["entry"] = entry, ["nodes"] = nodes, ["edges"] = edges, ["exits"] = exits
        };
        static JsonObject Call(string id, string feature, JsonObject signature, JsonObject arguments,
            string control = "next") => new()
        {
            ["id"] = id, ["kind"] = "call", ["control"] = control, ["intent"] = "Invoke " + id,
            ["feature"] = feature, ["signature"] = signature, ["arguments"] = arguments
        };

        var nested = Graph("first", new(
            Call("first", step, Signature("int", "int", "value"), new() { ["value"] = Bind("input", "value") }),
            new JsonObject
            {
                ["id"] = "second", ["kind"] = "code", ["control"] = "next", ["intent"] = "Run authored cell",
                ["signature"] = Signature("int", "int", "value"),
                ["arguments"] = new JsonObject { ["value"] = Bind("node", "first") },
                ["implementation"] = NodeFile
            }),
            new(Edge("first", "second"), Edge("second", "exit:done")),
            new() { ["done"] = Bind("node", "second") });
        var composite = new JsonObject
        {
            ["id"] = "box", ["kind"] = "graph", ["control"] = "next", ["intent"] = "Two calls in order",
            ["signature"] = Signature("int", "int", "value"), ["arguments"] = new JsonObject { ["value"] = Bind("input", "value") },
            ["graph"] = nested
        };
        var graph = Graph("guard", new(
            Call("guard", guard, Signature("bool", "bool", "enabled"), new() { ["enabled"] = Bind("input", "enabled") }, "branch"),
            composite), new(Edge("guard", "box", "true"), Edge("guard", "exit:skip", "false"), Edge("box", "exit:done")),
            new() { ["skip"] = new JsonObject { ["constant"] = -1 }, ["done"] = Bind("node", "box") });
        graph["feature"] = Entry;
        graph["contractHash"] = FeatureBlueprint.ContractHash(
            new Parser(Encoding.UTF8.GetString(files["evaluate.celem"]), "<fixture>").ParseElement());
        string Source(string path) => Encoding.UTF8.GetString(files[path]);
        var definitions = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintNodes", ["featureSource"] = Source("evaluate.celem"),
            ["graph"] = graph.DeepClone(),
            ["featureContracts"] = new JsonObject { [guard] = Source("guard.celem"), [step] = Source("step.celem") },
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(
                new Parser(Source("evaluate-body.celem"), "<fixture>").ParseElement()),
            ["bodyTarget"] = "common"
        });
        if (definitions["state"]?.ToString() != "node-definitions")
            throw new InvalidOperationException("Approved Blueprint node definition failed");
        var definition = definitions["nestedNodes"]!.AsArray().Single(node => node!["id"]!.ToString() == NodeId);
        files[NodeFile] = Encoding.UTF8.GetBytes(new JsonObject
        {
            ["schema"] = 1, ["node"] = "second",
            ["definitionHash"] = definition!["definitionHash"]!.DeepClone(), ["source"] = OriginalNodeText
        }.ToJsonString());
        files[GraphFile] = Encoding.UTF8.GetBytes(graph.ToJsonString());
        return files;
    }

    public static void PrepareBlueprint(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException("Fresh Blueprint fixture directory required");
        Directory.CreateDirectory(directory);
        if (PackPaths.Resolve(directory) != directory)
            throw new IOException("Unlinked Blueprint fixture directory required");
        foreach (var (path, bytes) in BlueprintFiles())
            WriteFixture(directory, path, bytes);
        File.WriteAllText(Path.Combine(directory, ".confectory-web-disposable"), "");
    }

    static void WriteFixture(string root, string path, byte[] bytes)
    {
        string destination = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var file = new FileStream(destination, FileMode.CreateNew);
        file.Write(bytes);
    }

    public string GraphRevision => JsonData.HashBytes(approved[GraphFile]);

    public IResult ReadBlueprint()
    {
        // Approved execution structure only. Never expose compiler artifacts.
        var graph = JsonNode.Parse(approved[GraphFile]);
        return Results.Json(new { graph, revision = GraphRevision });
    }

    static void InstallTarget(string source)
    {
        foreach (string file in ToolFiles)
            WriteFixture(source, "target/bin/Release/net10.0/" + file, Resource("ProbeTarget." + file));
    }
}
