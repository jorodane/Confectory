using System.Text;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// The pure public lowering seam is reusable without reproducing the internal
// Builder's file-based node ownership machinery. Restrict to the original
// synchronous profiles. Authored leaves use the original target validation;
// their registered path/record ownership is checked separately. Property
// observations use the original registry descriptor generator.
internal static class SharedBlueprint
{
    internal sealed record Lowered(string Code, string Evidence, JsonArray? NodeSources);
    // The portable Action compiler needs the same proof as the authoring
    // receipt. An initializer alone never proves a branch produced a value.
    static bool AssignedJoin(JsonObject graph)
    {
        // Acyclic synchronous graphs only. A local can have several stores
        // on disjoint arms, never two on the same path. Intersect the must
        // sets and union the may sets at every join, without enumerating paths.
        if(graph["profile"]?.ToString()!=FeatureBlueprint.NestedProfile||
           graph["locals"] is not JsonArray {Count:>0 and <=64} locals||
           graph["nodes"] is not JsonArray {Count:>0 and <=256} nodes||
           graph["edges"] is not JsonArray {Count:>0 and <=512} edges||
           graph["entry"]?.ToString() is not {} entry)return false;
        var declared=new HashSet<string>(StringComparer.Ordinal);
        foreach(var item in locals)
            if(item is not JsonObject local||local.ContainsKey("source")||
               local["type"]?.ToString() is not ("int" or "bool" or "string")||
               local["id"]?.ToString() is not {} name||!declared.Add(name))return false;
        var cells=new Dictionary<string,JsonObject>(StringComparer.Ordinal);
        foreach(var node in nodes)
            if(node is not JsonObject cell||cell["kind"]?.ToString() is not ("call" or "code" or "export" or "set")||
               cell["id"]?.ToString() is not {} id||id=="exit:return"||!cells.TryAdd(id,cell))return false;
        var incoming=cells.Keys.ToDictionary(id=>id,_=>0);
        var outgoing=cells.Keys.ToDictionary(id=>id,_=>new Dictionary<string,string>());
        foreach(var edge in edges){
            if(edge?["from"]?.ToString() is not {} from||!outgoing.TryGetValue(from,out var ports)||
               edge["port"]?.ToString() is not {} port||edge["to"]?.ToString() is not {} to||
               !ports.TryAdd(port,to))return false;
            if(to!="exit:return"){
                if(!incoming.ContainsKey(to))return false;
                incoming[to]++;
            }
        }
        if(!incoming.TryGetValue(entry,out var count)||count!=0)return false;
        var queue=new Queue<string>();queue.Enqueue(entry);
        var must=new Dictionary<string,HashSet<string>>{[entry]=[]};
        var may=new Dictionary<string,HashSet<string>>{[entry]=[]};
        int seen=0;
        while(queue.TryDequeue(out var id)){
            seen++;
            var cell=cells[id];var ports=outgoing[id];
            if(cell["control"]?.ToString()=="branch" ?
                cell["kind"]?.ToString()!="call"||ports.Count!=2||!ports.ContainsKey("true")||!ports.ContainsKey("false") :
                ports.Count!=1||!ports.ContainsKey("next"))return false;
            if(cell["arguments"] is not JsonObject args||
               args.Any(a=>a.Value?["local"]?.ToString() is {} read&&!must[id].Contains(read)))return false;
            if(cell["iteration"]?["count"]?["local"]?.ToString() is {} bound&&!must[id].Contains(bound))return false;
            if(cell["kind"]?.ToString()=="set"){
                if(cell["local"]?.ToString() is not {} slot||!declared.Contains(slot)||!may[id].Add(slot))return false;
                must[id].Add(slot);
            }
            foreach(var next in ports.Values){
                if(next=="exit:return")continue;
                if(!must.TryGetValue(next,out var common)){
                    must[next]=new(must[id]);may[next]=new(may[id]);
                }else{
                    common.IntersectWith(must[id]);may[next].UnionWith(may[id]);
                }
                if(--incoming[next]==0)queue.Enqueue(next);
            }
        }
        // The core assembler below checks types, exports and node dominance.
        return seen==nodes.Count&&graph["exits"]?["return"]?["node"] is JsonValue;
    }
    internal static Lowered Lower(LegacyRead read, Element implementation, Body body,
        string path, string target, TargetTool tool,bool reviewedFrame=false)
    {
        var registry = read.Registry!;
        var feature = registry.Get(implementation.Function!, "function");
        if (body.Origin != implementation.Id || (reviewedFrame?BlueprintAsync.Frame(feature)==null:BlueprintAsync.Has(feature)) ||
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
        static bool Scalar(string? type) => type is "bool" or "int" or "long" or "float" or "double" or "string";
        int remaining = 256;
        bool Supported(JsonObject current, int depth)
        {
            string? profile = current["profile"]?.ToString();
            bool assigned=depth==0&&current.ContainsKey("locals")&&AssignedJoin(current);
            if (depth > 8 || profile is not (FeatureBlueprint.Profile or FeatureBlueprint.NestedProfile or FeatureBlueprint.PropertySetProfile) ||
                (tool.Info["blueprintProfile"]?.ToString() != profile &&
                    !(tool.Info["blueprintProfiles"] is JsonArray profiles && profiles.Any(p => p?.ToString() == profile))) ||
                current["nodes"] is not JsonArray nodes ||
                current.Any(p => !(assigned&&p.Key=="locals")&&p.Key is not ("schema" or "profile" or "feature" or "contractHash" or "entry" or "nodes" or "edges" or "exits")))
                return false;
            foreach (var item in nodes)
            {
                if (--remaining < 0 || item is not JsonObject node ||
                    node["control"]?.ToString() is not ("next" or "branch"))
                    return false;
                bool composite = node["kind"]?.ToString() == "graph";
                bool codeNode = node["kind"]?.ToString() == "code";
                bool property = node["kind"]?.ToString() is "property" or "property-set";
                bool store=assigned&&node["kind"]?.ToString()=="set";
                bool export = depth == 0 && node["kind"]?.ToString() == "export" &&
                    node["control"]?.ToString() == "next" && node["output"] is JsonValue name &&
                    feature.Signature!.Args.Any(p => p.IsOut && p.Name == name.ToString() && p.Type is "int" or "bool");
                if (!export && !store && node["kind"]?.ToString() != "call" && !composite && !property && !codeNode ||
                    node.Any(p => p.Key is not ("id" or "kind" or "control" or "intent" or "signature" or "arguments") &&
                        !(store && p.Key=="repeatBlock") &&
                        !(p.Key=="iteration" && node["kind"]?.ToString()=="call" && node["control"]?.ToString()=="next") && !(export ? p.Key=="output" : store ? p.Key=="local" : property ? p.Key is "propertyOwner" or "field" or "fieldContractHash" : codeNode ? p.Key == "implementation" : p.Key == (composite ? "graph" : "feature"))))
                    return false;
                if (codeNode && (node["implementation"] is not JsonValue ||
                    node["signature"]?["args"] is not JsonArray codeArgs ||
                    codeArgs.Any(p => p?["mode"] is not null || !Scalar(p?["type"]?.ToString())) ||
                    !(Scalar(node["signature"]?["return"]?.ToString()) || node["signature"]?["return"]?.ToString() == "void"))) return false;
                if (property && (profile != FeatureBlueprint.PropertySetProfile || node["control"]?.ToString() != "next")) return false;
                if (composite && (profile is not (FeatureBlueprint.NestedProfile or FeatureBlueprint.PropertySetProfile) ||
                    node["signature"]?["args"] is not JsonArray args || args.Any(p => p?["mode"] is not null) ||
                    node["graph"] is not JsonObject child || !Supported(child, depth + 1)))
                    return false;
            }
            return true;
        }
        if (reviewedFrame?graph["profile"]?.ToString()!=BlueprintAsync.Profile:!Supported(graph, 0))
            throw new InvalidOperationException("Independent Blueprint supports only original synchronous call nodes, assigned scalar branch joins, private call composites and scalar property get/set and owned authored code nodes; unsupported node records and advanced profiles require final Build");
        var contracts = new JsonObject();
        string Source(string id) => new UTF8Encoding(false, true).GetString(read.Read(read.ElementPath(id)));
        foreach (var import in implementation.Imports.Values)
            contracts[import.Id] = Source(import.Id);
        var propertyContracts = RuntimeObjectContracts.ForGraph(registry, implementation.Id, graph);
        foreach (var item in BlueprintTree.Nodes(graph).Where(e => FeatureBlueprint.IsPropertyNode(e.Node["kind"]?.ToString())))
        {
            var node = item.Node;
            var descriptor = propertyContracts[node["propertyOwner"]!.ToString()]!;
            var field = descriptor["fields"]!.AsArray().SingleOrDefault(f => f?["name"]?.ToString() == node["field"]!.ToString());
            if (field is null || field["kind"]?.ToString() != "general" || field["cardinality"]?.ToString() != "single" ||
                field["type"]?.ToString() is not ("bool" or "int" or "long" or "float" or "double" or "string"))
                throw new InvalidOperationException("Independent property access requires a single general scalar field");
        }
        var records = ReadOwnedNodes(read, implementation, body, path, graph, reviewedFrame);
        var result = FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"] = "featureBlueprintAssemble",
            ["featureSource"] = Source(feature.Id),
            ["graph"] = graph,
            ["featureContracts"] = contracts,
            ["implementationContext"] = FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"] = implementation.Bodies.First(p => p.Value == body).Key,
            ["propertyContracts"] = propertyContracts,
            ["implementations"] = records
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
        var nodeSources = result["nodeSources"]!.AsArray();
        if (nodeSources.Count != records.Count ||
            nodeSources.Any(n => n?["helpers"]?.ToString() != "" || n?["preserveImplementationContext"]?.GetValue<bool>() == true) ||
            (explicitEntry && graph["profile"]?.ToString() is not (FeatureBlueprint.NestedProfile or FeatureBlueprint.PropertySetProfile or BlueprintAsync.Profile)) ||
            !reviewedFrame && result["members"]!.ToString().Length != 0)
            throw new InvalidOperationException("Unsupported independent Blueprint lowering output");
        string code = Generation.ImplementationSource(implementation, result["body"]!.ToString(), "graph:" + feature.Id,
            members:result["members"]!.ToString(),entry: explicitEntry ? feature.Signature : null, feature: feature,
            asyncImports: reviewedFrame?implementation.Imports.Values.Select(i=>i.Id).ToHashSet(StringComparer.Ordinal):null);
        string evidence = JsonData.Digest(new { feature = feature.Id, target, tool = tool.Identity,
            graph = JsonData.HashBytes(bytes), generator = result["generator"]!.ToString(), bodyHash = result["bodyHash"]!.ToString() });
        if (propertyContracts.Count != 0) evidence = JsonData.Digest(new { evidence, properties = propertyContracts.ToJsonString() });
        if (records.Count != 0) evidence = JsonData.Digest(new { evidence, records = records.ToJsonString(), profile = "owned-node-target-v1" });
        return new(code, evidence, records.Count == 0 ? null : nodeSources);
    }
    // Only direct project-owned records; do not borrow an imported or shared
    // node, declaration, implementation body, symlink or hard link. Scan
    // registered raw body variants only when authored records are selected.
    internal static JsonObject ReadOwnedNodes(LegacyRead read, Element implementation, Body body, string graphPath, JsonObject graph,bool reviewedFrame=false)
    {
        var records = new JsonObject();
        var selected = BlueprintTree.Nodes(graph).Where(e => e.Node["kind"]?.ToString() == "code").ToArray();
        if (selected.Length == 0) return records;
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Authored node proof is Linux-only");
        var registry = read.Registry!;
        if (!reviewedFrame && PackPaths.Namespace(implementation.Id) != registry.Project.Namespace)
            throw new InvalidOperationException("Independent authored node requires a project-owned implementation");
        string root = reviewedFrame?Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(implementation.Id)])!:Path.GetDirectoryName(read.Source)!;
        if (Path.IsPathRooted(body.Path) || Path.GetFullPath(Path.Combine(root, body.Path)) != graphPath ||
            !LinuxSourceFiles.Capture(graphPath).Bytes.AsSpan().SequenceEqual(read.Read(graphPath)))
            throw new IOException("Direct project-owned graph source required");
        string BodyPath(Body b) => PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(b.Origin)])!, b.Path, b.Loc);
        var bodyPaths = read.Snapshot.Elements.Where(e => e.Declaration.Kind == "implementation")
            .SelectMany(e => e.Declaration.Bodies.Values).ToArray();
        if (bodyPaths.Count(b => BodyPath(b) == graphPath) != 1)
            throw new IOException("Graph must have one declared body owner");
        var uses = new Dictionary<string,int>(StringComparer.Ordinal);
        foreach (var candidate in bodyPaths.Where(b => b.SourceKind == "blueprint"))
        {
            string path = BodyPath(candidate);
            var document = JsonNode.Parse(read.Read(path))?.AsObject() ?? throw new IOException("Cannot prove registered graph node ownership");
            foreach (var item in BlueprintTree.Nodes(document).Where(e => e.Node["kind"]?.ToString() == "code"))
            {
                if (item.Node["implementation"] is not JsonValue file) continue;
                string nodePath = PackPaths.Owned(Path.GetDirectoryName(path)!, file.GetValue<string>());
                uses[nodePath] = uses.GetValueOrDefault(nodePath) + 1;
            }
        }
        foreach (var item in selected)
        {
            string file = item.Node["implementation"]!.GetValue<string>();
            string lexical = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(graphPath)!, file));
            string path = PackPaths.Owned(Path.GetDirectoryName(graphPath)!, file);
            string relative = Path.GetRelativePath(root, lexical);
            if (Path.IsPathRooted(file) || relative == ".." || relative.StartsWith("../", StringComparison.Ordinal) ||
                relative.StartsWith(".confectory/", StringComparison.Ordinal) || path != lexical ||
                !path.EndsWith(".node.json", StringComparison.Ordinal) || uses.GetValueOrDefault(path) != 1 ||
                bodyPaths.Any(b => BodyPath(b) == path) || read.Snapshot.Elements.Any(e => e.Path == path) ||
                read.Snapshot.Packs.Any(p => p.Path == path))
                throw new IOException("Authored Blueprint node must have one unlinked project-owned record");
            byte[] bytes = read.Read(path);
            if (!LinuxSourceFiles.Capture(path).Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Authored node source changed");
            var record = JsonNode.Parse(new UTF8Encoding(false, true).GetString(bytes))?.AsObject() ??
                throw new InvalidDataException("Node record object required");
            if (record["schema"]?.GetValue<int>() != 1 || record["node"]?.ToString() != item.Node["id"]!.ToString() ||
                record["definitionHash"] is not JsonValue || record["source"] is not JsonValue ||
                record.Any(p => p.Key is not ("schema" or "node" or "definitionHash" or "source")))
                throw new InvalidDataException("Direct authored node record schema, ID and source required");
            records[item.Key] = record;
        }
        return records;
    }
}
