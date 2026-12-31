using System.Text;
using System.Text.Json.Nodes;

namespace Confectory.Core;

// Build-scoped, immutable observations. This never edits graph/node/legacy sources.
internal sealed class BlueprintCompilation(Registry registry, string target, TargetTool tool, Func<string,byte[]>? capturedBytes=null)
{
    private readonly Dictionary<string, string> nodeOwners = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> observations = new(StringComparer.Ordinal);
    private readonly HashSet<string> missingSources = new(StringComparer.Ordinal);
    public JsonObject Receipts { get; } = new();
    public Dictionary<string, string> Members { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, FunctionSignature> EntrySignatures { get; } = new(StringComparer.Ordinal);
    public JsonArray Nodes { get; } = new();
    public JsonArray Warnings {
        get { var rows=new JsonArray();foreach(var pair in Receipts)foreach(var warning in (pair.Value?["warnings"]?.AsArray()??new JsonArray()).Concat(pair.Value?["nestedWarnings"]?.AsArray()??new JsonArray())){var row=warning!.DeepClone().AsObject();row["implementation"]=pair.Key;row["graphPath"]=pair.Value!["graphMap"]?["path"]?.DeepClone();rows.Add(row);}return rows; }
    }

    private string Read(string path)
    {
        byte[] bytes;
        try { bytes = capturedBytes?.Invoke(path)??File.ReadAllBytes(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        { throw new BuildError("BLUEPRINT_SOURCE_READ", ex.Message, new(path)); }
        string hash = JsonData.HashBytes(bytes);
        if (observations.TryGetValue(path, out var prior) && prior != hash)
            throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Input changed during this build", new(path));
        observations[path] = hash;
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException ex) { throw new BuildError("BLUEPRINT_SOURCE_READ", ex.Message, new(path)); }
    }

    private string Contract(string id)
    {
        var known = registry.Get(id, "function");
        string root = Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(id)])!;
        string path = PackPaths.Owned(root, registry.Packs[PackPaths.Namespace(id)].Elements[id.Split("::")[1]].Path);
        string source = Read(path);
        var current = new Parser(source, path).ParseElement();
        if (current.Kind != "function" || current.Id != id || FeatureBlueprint.ContractHash(current) != FeatureBlueprint.ContractHash(known))
            throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Function contract changed after planning", new(path));
        return source;
    }

    // Selected native property cells may introduce CLR value types
    // absent from the public function signature. Observe the same graph
    // bytes that Assemble will verify, not a separate source inventory.
    public string[] PropertySignatureTypes(string path)
    {
        var graph=JsonNode.Parse(Read(path))?.AsObject()??throw new BuildError("BLUEPRINT_GRAPH","Graph object required",new(path));
        return BlueprintTree.Nodes(graph).Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString()))
            .SelectMany(entry=>InformationStructs.SignatureTypes(
                System.Text.Json.JsonSerializer.Deserialize<FunctionSignature>(entry.Node["signature"],JsonData.Options)
                ??throw new BuildError("BLUEPRINT_GRAPH","Property node signature required",new(path))))
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    public string Assemble(Element implementation, Body body, string path, string? nodeId = null)
    {
        // The implementation selection and imports belong to normal declaration review/planning.
        for (Element? owner = registry.Get(implementation.Id); owner is not null; owner = owner.Parent is null ? null : registry.Get(owner.Parent))
        {
            string source = Read(owner.Loc.File);
            var current = new Parser(source, owner.Loc.File).ParseElement();
            if (JsonData.Digest(current) != JsonData.Digest(owner))
                throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Implementation declaration changed after planning", owner.Loc);
        }
        foreach (string manifest in registry.Paths.Values)
        {
            var current = new Parser(Read(manifest), manifest).ParseManifest();
            if (JsonData.Digest(current) != registry.ManifestDigests[manifest]) throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Manifest changed after selection", new(manifest));
        }
        for (Element? owner = registry.Get(tool.Element.Id); owner is not null; owner = owner.Parent is null ? null : registry.Get(owner.Parent))
        {
            var current = new Parser(Read(owner.Loc.File), owner.Loc.File).ParseElement();
            if (JsonData.Digest(current) != JsonData.Digest(owner)) throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Target declaration changed after selection", owner.Loc);
        }
        var graph = JsonNode.Parse(Read(path))?.AsObject() ?? throw new BuildError("BLUEPRINT_GRAPH", "Graph object required", new(path));
        string requestedProfile=graph["profile"]?.GetValue<string>()??"";
        if(tool.Info["blueprintProfile"]?.ToString()!=requestedProfile&&!(tool.Info["blueprintProfiles"] is JsonArray profiles&&profiles.Any(p=>p?.ToString()==requestedProfile)))throw new BuildError("BLUEPRINT_TARGET_UNSUPPORTED","Selected compiler does not validate this Blueprint profile",body.Loc);
        if(requestedProfile==VirtualCall.FrameProfile){
            if(nodeId!=null)throw new BuildError("FRAME_DISPATCH_NODE","Dispatch rows are scoped calls, not editable node sources",body.Loc);
            var observed=new HashSet<string>(StringComparer.Ordinal);
            var site=VirtualCall.VerifyFrame(registry,implementation,graph,id=>{
                if(!observed.Add(id))return true;
                var known=registry.Get(id);
                var parsed=new Parser(Read(known.Loc.File),known.Loc.File).ParseElement();
                if(JsonData.Digest(parsed)!=JsonData.Digest(known))
                    throw new BuildError("BLUEPRINT_SOURCE_CHANGED","Dispatch dependency changed after selection",known.Loc);
                return true;
            });
            string Relative(string file)=>Path.GetRelativePath(Path.GetDirectoryName(registry.ProjectPath)!,file).Replace('\\','/');
            Receipts[implementation.Id]=System.Text.Json.JsonSerializer.SerializeToNode(new{
                state="source-assembled",profile=requestedProfile,feature=implementation.Function,target,
                compilerIdentity=tool.Identity,graphMap=new{path=Relative(path),sha256=observations[path]},
                inputs=observations.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new{path=Relative(p.Key),sha256=p.Value}),
                nodes=site.Site.Alternatives.Select((a,i)=>new{id="VirtualCase"+i,includedInSource=true,receiver=a.Receiver,implementation=a.Implementation}),
                sourceMap=site.Site.Alternatives.Select((a,i)=>new{node="VirtualCase"+i,path=Relative(path),jsonPointer="/nodes/"+i})
            });
            EnsureUnchanged();
            return site.Site.Body;
        }
        var implementations = new JsonObject();
        var nodePaths = new HashSet<string>(StringComparer.Ordinal);
        var tree = BlueprintTree.Nodes(graph).ToDictionary(e => e.Key, StringComparer.Ordinal);
        foreach (string nestedProfile in tree.Values.Where(e => e.Node["kind"]?.ToString()=="graph").Select(e=>e.Node["graph"]!["profile"]!.ToString()).Distinct(StringComparer.Ordinal))
            if(tool.Info["blueprintProfile"]?.ToString()!=nestedProfile&&!(tool.Info["blueprintProfiles"] is JsonArray nestedProfiles&&nestedProfiles.Any(p=>p?.ToString()==nestedProfile)))throw new BuildError("BLUEPRINT_TARGET_UNSUPPORTED","Selected compiler does not validate private graph profile "+nestedProfile,body.Loc);
        foreach (var entry in tree.Values)
        {
            var node = entry.Node;
            if (node?["kind"]?.ToString() != "code") continue;
            string id = node["id"]?.GetValue<string>() ?? throw new BuildError("BLUEPRINT_GRAPH", "Node ID required", new(path));
            if (node["implementation"] is not JsonValue file) continue; // Missing stays explicit, never synthesized.
            string nodePath = PackPaths.Owned(Path.GetDirectoryName(path)!, file.GetValue<string>());
            // Effective inherited bodies retain their declaring origin. A child is not a new
            // owner of the same inherited node file. Independently declared bodies still
            // have distinct origins and cannot alias another implementation's records.
            string ownerKey = body.Origin + "/" + (FeatureBlueprint.SupportsPrivateGraphs(graph["profile"]?.ToString()) ? path+"/" : "") + entry.Key;
            if (nodeOwners.TryGetValue(nodePath, out var owner) && owner != ownerKey) throw new BuildError("BLUEPRINT_NODE_OWNERSHIP", "Node source belongs to another feature node", new(nodePath));
            nodeOwners[nodePath] = ownerKey;
            if (!nodePaths.Add(nodePath)) throw new BuildError("BLUEPRINT_NODE_OWNERSHIP", "Each node owns a separate implementation file", new(nodePath));
            if (!File.Exists(nodePath)) { missingSources.Add(nodePath); continue; }
            var record = JsonNode.Parse(Read(nodePath))?.AsObject() ?? throw new BuildError("BLUEPRINT_NODE", "Node record object required", new(nodePath));
            if (record["schema"]?.GetValue<int>() != 1 || record["node"]?.ToString() != id)
                throw new BuildError("BLUEPRINT_NODE_OWNERSHIP", "Node record schema and stable node ID must match", new(nodePath));
            implementations[entry.Key] = record;
        }
        var contracts = new JsonObject();
        foreach (string id in implementation.Imports.Values.Select(i => i.Id).Distinct(StringComparer.Ordinal)) contracts[id] = Contract(id);
        var propertyContracts = RuntimeObjectContracts.ForGraph(registry, implementation.Id, graph);
        foreach(string id in propertyContracts.SelectMany(p=>p.Value!["dependencies"]!.AsArray().Select(n=>n!.ToString())).Distinct(StringComparer.Ordinal))
        {
            var known=registry.Get(id);var parsed=new Parser(Read(known.Loc.File),known.Loc.File).ParseElement();
            if(JsonData.Digest(parsed)!=JsonData.Digest(known))throw new BuildError("BLUEPRINT_SOURCE_CHANGED","Property declaration changed after planning",known.Loc);
        }
        var bodyContext = FeatureBlueprint.ImplementationContext(implementation);
        if (body.Origin != implementation.Id)
        {
            if(tree.Values.Any(e => e.Node["implementationContext"] is not null))
            {
                // Inherited native records retain the declaring parent's context and hash.
                // The selected child's native boundary must match exactly.
                var declared = FeatureBlueprint.ImplementationContext(registry.Effective(body.Origin));
                var selected = declared.DeepClone().AsObject(); selected["implementation"] = implementation.Id;
                if (!JsonNode.DeepEquals(bodyContext, selected))
                    throw new BuildError("BLUEPRINT_INHERITED_CONTEXT", "Inherited Blueprint native parameters or imports differ; select an explicit compatible body", body.Loc);
                bodyContext = declared;
            }
            else
            {
                // Nested private definitions include the source owner's path
                // even without explicitly context-bound cells. Keep the selected
                // invocation's imports and signature, but retain the physical
                // ancestor identity so its node records are not re-hashed.
                bodyContext["implementation"] = body.Origin;
            }
        }
        var request = new JsonObject
        {
            ["operation"] = nodeId is null ? "featureBlueprintAssemble" : "featureBlueprintNodeProbe", ["node"] = nodeId, ["featureSource"] = Contract(implementation.Function!),
            ["implementationContext"] = bodyContext, ["bodyTarget"] = implementation.Bodies.First(p=>p.Value==body).Key, ["graph"] = graph, ["featureContracts"] = contracts, ["propertyContracts"] = propertyContracts, ["implementations"] = implementations
        };
        var result = FeatureBlueprint.Execute(request, out string? repairFeature);
        if (result["state"]?.ToString() != (nodeId is null ? "source-assembled" : "node-source-assembled"))
        {
            bool owned = repairFeature is not null && repairFeature == implementation.Function &&
                implementation.Parent is null && body.Origin == implementation.Id &&
                PackPaths.Namespace(implementation.Id) == registry.Project.Namespace;
            throw new BuildError("BLUEPRINT_NOT_READY", result.ToJsonString(), new(path))
            { BlueprintRepairFeature = owned ? repairFeature : null };
        }
        foreach (var import in result["imports"]!.AsArray())
        {
            string alias = import!["alias"]!.GetValue<string>(), feature = import["feature"]!.GetValue<string>();
            if (import["binding"]?.ToString() == "implementation-context") continue; // Exact aliases/scopes are fenced by the context definition above.
            if (!implementation.Imports.TryGetValue(alias, out var declared) || declared.Id != feature)
                throw new BuildError("BLUEPRINT_IMPORT", "Declare typed import " + feature + " as " + alias + " before building", implementation.Loc);
        }
        foreach (var node in result["nodeSources"]!.AsArray()) Nodes.Add(node!.DeepClone());
        var receipt = result.DeepClone().AsObject();
        receipt.Remove("body"); receipt.Remove("nodeSources"); receipt.Remove("members");
        if (result["members"]?.GetValue<string>() is { Length: > 0 } members) Members[implementation.Id] = members;
        if (result["explicitEntry"]?.GetValue<bool>() == true)
        {
            EntrySignatures[implementation.Id] = registry.Get(implementation.Function!, "function").Signature!;
        }
        receipt["state"] = result["state"]!.DeepClone();
        receipt["target"] = target;
        receipt["graphMap"]!["path"] = Path.GetRelativePath(Path.GetDirectoryName(registry.ProjectPath)!, path).Replace('\\', '/');
        receipt["compilerIdentity"] = tool.Identity;
        receipt["inputs"] = new JsonArray(observations.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => (JsonNode)new JsonObject
        {
            ["path"] = Path.GetRelativePath(Path.GetDirectoryName(registry.ProjectPath)!, p.Key).Replace('\\', '/'), ["sha256"] = p.Value
        }).ToArray());
        receipt["missingInputs"] = new JsonArray(missingSources.Order(StringComparer.Ordinal).Select(path => (JsonNode)new JsonObject
        {
            ["path"] = Path.GetRelativePath(Path.GetDirectoryName(registry.ProjectPath)!, path).Replace('\\', '/'), ["status"] = "missing"
        }).ToArray());
        // Node markers include stable ID and implementation content hash; JSON source pointer is explicit.
        foreach (var map in receipt["sourceMap"]!.AsArray())
        {
            string id = map!["node"]!.GetValue<string>();
            var entry = tree[id];
            var definition = entry.Node;
            bool code = definition["kind"]!.ToString() == "code";
            string sourcePath = code ? PackPaths.Owned(Path.GetDirectoryName(path)!, definition["implementation"]!.GetValue<string>()) : path;
            map["path"] = Path.GetRelativePath(Path.GetDirectoryName(registry.ProjectPath)!, sourcePath).Replace('\\', '/');
            map["sourceSha256"] = observations[sourcePath];
            map["jsonPointer"] = code ? "/source" : entry.Pointer;
            if(code && result["nodeSources"]!.AsArray().Single(n=>n!["id"]!.ToString()==id)?["helpers"]?.GetValue<string>() is { Length: > 0 })
                map["helperRegion"]=new JsonObject { ["marker"]=map["marker"]!.ToString()+"/helpers", ["jsonPointer"]="/helpers" };
        }
        Receipts[implementation.Id] = receipt;
        EnsureUnchanged();
        return result["body"]!.GetValue<string>();
    }

    public void EnsureUnchanged(bool verifyCompiler = false)
    {
        if (verifyCompiler && tool.CurrentIdentity() != tool.Identity)
            throw new BuildError("BLUEPRINT_COMPILER_CHANGED", "Compiler profile changed during this build; retain the prior artifact", tool.Element.Loc);
        foreach (string path in missingSources)
            if (File.Exists(path)) throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "A previously missing node source appeared during this build", new(path));
        foreach (var (path, hash) in observations)
        {
            byte[] bytes;
            try { bytes = capturedBytes?.Invoke(path)??File.ReadAllBytes(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { throw new BuildError("BLUEPRINT_SOURCE_CHANGED", ex.Message, new(path)); }
            if (hash != JsonData.HashBytes(bytes))
                throw new BuildError("BLUEPRINT_SOURCE_CHANGED", "Preserve the prior artifact; rebuild the new input explicitly", new(path));
        }
    }
}
