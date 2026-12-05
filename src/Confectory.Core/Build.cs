using System.ComponentModel;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Confectory.Core;

public sealed class TargetTool
{
    public const int Protocol = 1;
    public Registry Registry { get; }
    public string Target { get; }
    public Element Element { get; }
    public string Path { get; }
    public string Identity { get; }
    public JsonObject Info { get; }

    public TargetTool(Registry registry, string target)
    {
        Registry = registry; Target = target;
        if (!registry.Project.Targets.TryGetValue(target, out var reference)) throw new BuildError("MISSING_TARGET", $"No build-target mapping for {target}", registry.Project.Loc);
        Element = registry.Effective(registry.Get(reference.Id, "buildtarget", registry.Project.Namespace + "::<project>", reference.Loc).Id);
        new Planner(registry, target).Structural(Element.Id);
        string root = System.IO.Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(Element.ToolOrigin ?? Element.Id)])!;
        if (string.IsNullOrEmpty(Element.Tool)) throw new BuildError("MISSING_TOOL", "Build-target pack must declare its tool", Element.Loc);
        Path = PackPaths.Owned(root, Element.Tool, Element.Loc);
        if (!File.Exists(Path)) throw new BuildError("MISSING_TOOL", $"Build-target tool not found: {Path}; build its project first", Element.Loc);
        // Include adjacent host configuration as well as the tool assembly. DLL
        // tools must publish self-contained code or fingerprint their dependencies.
        var files = new Dictionary<string, string> { [System.IO.Path.GetFileName(Path)] = JsonData.HashBytes(File.ReadAllBytes(Path)) };
        if (System.IO.Path.GetExtension(Path) == ".dll")
        {
            foreach (string suffix in new[] { ".deps.json", ".runtimeconfig.json" })
            {
                string config = System.IO.Path.ChangeExtension(Path, null) + suffix;
                if (File.Exists(config)) files[System.IO.Path.GetFileName(config)] = JsonData.HashBytes(File.ReadAllBytes(config));
            }
        }
        Info = Invoke("fingerprint");
        if (Info["fingerprint"] is not JsonValue fingerprint || !fingerprint.TryGetValue<string>(out var value) || string.IsNullOrEmpty(value)) throw new BuildError("TOOL_PROTOCOL", "Tool did not return a configuration fingerprint", Element.Loc);
        Identity = JsonData.Digest(new object[] { Protocol, files, Element.Options, target, value });
    }
    public JsonObject Invoke(string operation, object? payload = null)
    {
        Registry.Statistics.TargetInvocations.TryGetValue(operation, out int count);
        Registry.Statistics.TargetInvocations[operation] = count + 1;
        var request = JsonData.Object(new { protocol = Protocol, operation, target = Target, options = Element.Options });
        if (payload is not null) foreach (var (key, value) in JsonData.Object(payload)) request[key] = value?.DeepClone();
        string[] command = System.IO.Path.GetExtension(Path) == ".dll" ? [Processes.DotNet(), Path] : [Path];
        ProcessResult response;
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        try { response = Processes.Run(command, request.ToJsonString(JsonData.Options), System.IO.Path.GetDirectoryName(Path)); }
        catch (Exception ex) when (ex is IOException or Win32Exception or TimeoutException or UnauthorizedAccessException)
        { throw new BuildError("TOOL_EXECUTION", $"Target tool failed: {ex.Message}", Element.Loc); }
        finally { Registry.Statistics.TargetElapsedMilliseconds.TryGetValue(operation,out double elapsed);Registry.Statistics.TargetElapsedMilliseconds[operation]=elapsed+System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds; }
        JsonObject result;
        try { result = JsonNode.Parse(response.Stdout) as JsonObject ?? throw new JsonException("Response must be an object"); }
        catch (JsonException) { throw new BuildError("TOOL_PROTOCOL", $"Target tool returned invalid JSON: {response.Stderr}{response.Stdout}", Element.Loc); }
        if (result["protocol"] is not JsonValue protocol || !protocol.TryGetValue<int>(out int version) || version != Protocol) throw new BuildError("TOOL_PROTOCOL", "Target tool protocol mismatch", Element.Loc);
        if (response.ExitCode != 0 || result["ok"] is not JsonValue ok || !ok.TryGetValue<bool>(out bool success) || !success)
            throw new BuildError("TARGET_FAILURE", result["error"]?.ToString() ?? (string.IsNullOrEmpty(response.Stderr) ? "Tool failed" : response.Stderr), Element.Loc);
        if (operation.StartsWith("compile-", StringComparison.Ordinal) && result["artifacts"] is not JsonObject) throw new BuildError("TOOL_PROTOCOL", "Compile tool must return artifact paths", Element.Loc);
        return result;
    }
}

public sealed class Artifacts(string root)
{
    public Dictionary<string, string>? Get(string key)
    {
        string folder = Path.Combine(root, key);
        try
        {
            var record = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, "artifact.json")))!.AsObject();
            if (record["key"]?.GetValue<string>() != key || record["files"] is not JsonObject files || files.Count == 0) return null;
            var artifacts = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (name, item) in files)
            {
                string path = PackPaths.Owned(folder, item!["path"]!.GetValue<string>());
                if (JsonData.HashBytes(File.ReadAllBytes(path)) != item["hash"]!.GetValue<string>()) return null;
                artifacts[name] = path;
            }
            return artifacts;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or KeyNotFoundException or BuildError or FormatException or NullReferenceException) { return null; }
    }
    private FileStream PublicationLock(string key)
    {
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        while (true)
        {
            try { return new FileStream(Path.Combine(root, key + ".publish.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
            catch (IOException) when (elapsed.Elapsed < TimeSpan.FromSeconds(30)) { System.Threading.Thread.Sleep(10); }
        }
    }
    public Dictionary<string, string> Produce(string key, Func<string, JsonObject> callback)
    {
        string work = Path.Combine(root, $"{key}.{Guid.NewGuid():N}.pending"); Directory.CreateDirectory(work);
        try
        {
            var artifacts = callback(work);
            if (artifacts.Count == 0) throw new BuildError("TOOL_PROTOCOL", "Compiler did not return artifacts");
            var files = new JsonObject();
            foreach (var (name, value) in artifacts)
            {
                if (value is not JsonValue v || !v.TryGetValue<string>(out string? pathValue)) throw new BuildError("TOOL_PROTOCOL", "Compiler artifact path must be a string");
                string path = PackPaths.Owned(work, pathValue);
                if (!File.Exists(path)) throw new BuildError("TOOL_PROTOCOL", $"Compiler artifact is missing: {path}");
                files[name] = JsonData.Object(new { path = Path.GetRelativePath(work, path), hash = JsonData.HashBytes(File.ReadAllBytes(path)) });
            }
            JsonData.AtomicWrite(Path.Combine(work, "artifact.json"), new { key, files });
            // Compilation can overlap; publication and corrupt-entry repair share one per-key lease.
            // Keep the lock file: unlinking it would let another process lock a different inode.
            using var publication = PublicationLock(key);
            string dest = Path.Combine(root, key);
            var existing = Get(key);
            if (existing is not null) return existing;
            if (Directory.Exists(dest)) Directory.Delete(dest, true);
            Directory.Move(work, dest);
            return Get(key) ?? throw new BuildError("TOOL_PROTOCOL", "Produced artifacts could not be verified");
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }
}

public sealed partial class Builder
{
    public string Project { get; }
    public string Target { get; }
    public string State { get; }
    public BuildStatistics Statistics { get; } = new();
    public Documents Documents { get; }
    public Registry Registry { get; }
    public TargetTool Tool { get; }
    private readonly Artifacts cache;
    private readonly Artifacts contractCache;
    private readonly Artifacts implementationCache;
    // Explicit development layout only. Final pack distribution retains
    // the original default ABI/layout. The host can provide a verified
    // immutable physical body location; it is not a path normalization.
    public sealed record DevelopmentFunctions(Func<Element,Body,string,string>? BodyLocation = null);
    private readonly DevelopmentFunctions? development;
    public const string DevelopmentArtifactLayout = "development-function-assemblies-v1";
    private string FinalLayout => development is null ? ArtifactLayout : DevelopmentArtifactLayout;
    public Dictionary<string, JsonObject> Contracts { get; } = new(StringComparer.Ordinal);

    public Builder(string project, string target) : this(project,target,null) { }
    // A verified candidate owner may share content-addressed contracts and
    // imported implementation artifacts. Root sources, Blueprint node
    // proofs and declaration snapshots remain local. A separately verified
    // final-link copy may be retained only after the source commit.
    public Builder(string project, string target, string? contractCacheRoot, string? implementationCacheRoot = null)
        :this(project,target,contractCacheRoot,implementationCacheRoot,null) { }
    public Builder(string project, string target, string? contractCacheRoot, string? implementationCacheRoot, DevelopmentFunctions? development)
    {
        Project = PackPaths.Resolve(project); Target = target; State = Path.Combine(Path.GetDirectoryName(Project)!, ".confectory");
        Documents = new(Path.Combine(State, "cache", "declarations"), Statistics);
        Registry = new(Project, Documents, Statistics); Tool = new(Registry, target);
        cache = new(Path.Combine(State, "cache", "artifacts"));
        contractCache = contractCacheRoot is null?cache:new(contractCacheRoot);
        implementationCache = implementationCacheRoot is null?cache:new(implementationCacheRoot);
        this.development = development;
        if(development is not null&&Tool.Info["linkReuse"]?.ToString()!="dotnet-relocatable-v1")
            throw new BuildError("DEVELOPMENT_LAYOUT","Explicit function DLL layout requires the existing relocatable .NET target",Tool.Element.Loc);
    }
    private static string WriteSource(string path, string text)
    { File.WriteAllText(path, text, new UTF8Encoding(false)); return path; }
    // Physical artifacts are pack-owned. Element IDs remain logical catalog entries.
    public const string ArtifactLayout = "pack-assemblies-v2";
    private BlueprintCompilation? blueprint;
    private readonly Dictionary<string, string[]> contractGroups = new(StringComparer.Ordinal);
    private void PrepareContracts(IEnumerable<string> ids)
    {
        var selected = ids.Distinct(StringComparer.Ordinal).ToArray();
        // Check may be followed by Build on the same Builder (candidate validation).
        // Re-select logical aliases so a larger checked DLL cannot leak into a pruned link.
        Contracts.Clear(); contractGroups.Clear();
        while (true) {
            PrepareInformation(selected);
            var expanded = selected.Concat(informationTypes.Values.SelectMany(d => d.PublicContracts ?? [])).Distinct(StringComparer.Ordinal).ToArray();
            if (expanded.Length == selected.Length) break;
            if (expanded.Length > 4096) throw new BuildError("CONTRACT_SELECTION", "Selected module public contract budget");
            selected = expanded;
        }
        foreach (var group in selected.GroupBy(PackPaths.Namespace))
            contractGroups[group.Key] = group.Order(StringComparer.Ordinal).ToArray();
    }
    public JsonObject Contract(string id)
    {
        if (Contracts.TryGetValue(id, out var cached)) return cached;
        string ns = PackPaths.Namespace(id);
        if (!contractGroups.TryGetValue(ns, out var ids))
        {
            if (HasModuleFlow && Contracts.Count > 0)
                throw new BuildError("CONTRACT_SELECTION", "Select the complete module public contract scope through Check or Build before expanding compiled pack assemblies");
            var types = InformationStructs.SignatureTypes(Registry.Get(id, "function").Signature!).ToArray();
            if (Contracts.Count > 0 && types.Any(type => !informationTypes.ContainsKey(type)))
                throw new BuildError("CONTRACT_SELECTION", "Select the complete information contract scope through Check or Build before expanding a compiled contract set");
            contractGroups[ns] = ids = [id];
            if (Contracts.Count == 0) { PrepareContracts(contractGroups.Values.SelectMany(group => group).ToArray()); ids = contractGroups[ns]; }
        }
        if (!ids.Contains(id, StringComparer.Ordinal))
            throw new BuildError("CONTRACT_SELECTION", $"Contract {id} was not in the prepared pack selection");
        if (HasModuleFlow)
        {
            CompileModuleFlowContracts();
            if (Contracts.TryGetValue(id, out var flowContract)) return flowContract;
        }
        var sources = ids.Select(fn => (Id: fn, Code: Generation.ContractSource(Registry.Get(fn, "function")))).ToArray();
        var information = InformationReferences(ids);
        string name = "Contracts_" + Generation.Symbol(ns);
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, Tool.Identity, "contracts", ns, sources.Select(x => new[] { x.Id, x.Code }).ToArray() });
        if (information.Count > 0) key = JsonData.Digest(new object[] { key, InformationStructs.Profile, information.Select(p => new[] { p.Key, p.Value!["key"]!.GetValue<string>() }).ToArray() });
        var artifact = contractCache.Get(key);
        if (artifact is not null) { Statistics.ReusedContracts.AddRange(ids); Statistics.ReusedContractPacks.Add(ns); }
        else
        {
            JsonObject Compile(string work) => Tool.Invoke("compile-contract", new { output = work, name,
                sources = sources.Select(x => WriteSource(Path.Combine(work, Generation.Symbol(x.Id) + ".cs"), x.Code)).ToArray(), references = information.Select(p => p.Value!["reference"]!.GetValue<string>()).ToArray() })["artifacts"]!.AsObject();
            try { artifact = contractCache.Produce(key, Compile); }
            catch (Exception error) when (!ReferenceEquals(contractCache,cache) && error is IOException or UnauthorizedAccessException)
            {
                // The optional profile cache is not a Confirm prerequisite.
                // Compiler/contract failures are not caught or converted to hits.
                artifact = cache.Get(key) ?? cache.Produce(key, Compile);
            }
            Statistics.CompiledContracts.AddRange(ids); Statistics.CompiledContractPacks.Add(ns);
        }
        if (!artifact.ContainsKey("assembly") || !artifact.ContainsKey("reference")) throw new BuildError("TOOL_PROTOCOL", "Contract compilation must return assembly and reference");
        foreach (string fn in ids) { var item = JsonData.Object(artifact); item["key"] = key; item["pack"] = ns; if (information.Count > 0) item["informationContracts"] = information.DeepClone(); Contracts[fn] = item; }
        return Contracts[id];
    }
    public JsonObject CompilePack(string ns, IEnumerable<Element> implementations)
    {
        var selected = implementations.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (selected.Length == 0) throw new BuildError("LOCAL_INPUT", $"No implementation declarations in {ns}");
        if (contractGroups.Count == 0) PrepareContracts(selected.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))));
        if(development is null||ns!=Registry.Project.Namespace)return CompileImplementationGroup(ns,selected,false);
        // Keep original generated types and contracts. Only the physical
        // implementation grouping differs in this opt-in development build.
        var units=new JsonObject();var assemblies=new JsonArray();var keys=new List<string>();
        int compiledBefore=Statistics.CompiledImplementations.Count;
        foreach(var implementation in selected)
        {
            var result=CompileImplementationGroup(ns,[implementation],true);
            units[implementation.Id]=result["implementationArtifacts"]![implementation.Id]!.DeepClone();
            assemblies.Add(result["assembly"]!.DeepClone());keys.Add(result["key"]!.GetValue<string>());
        }
        if(Statistics.CompiledImplementations.Count==compiledBefore)Statistics.ReusedPacks.Add(ns);
        else Statistics.CompiledPacks.Add(ns);
        return JsonData.Object(new{key=JsonData.Digest(new{layout=DevelopmentArtifactLayout,ns,keys}),implementations=selected.Select(e=>e.Id).ToArray(),assemblies,implementationArtifacts=units});
    }

    private JsonObject CompileImplementationGroup(string ns,Element[] selected,bool singleton)
    {
        var sources = new List<(string Id, string Code)>();
        var refs = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        // Only immutable inputs outside the candidate may cross validation
        // directories. Blueprint results still require a fresh source observation.
        bool reusableImport = ns != Registry.Project.Namespace, hasBlueprint = false;
        var unitInputs=new List<object>();
        int nodeStart=blueprint?.Nodes.Count??0;
        foreach (var e in selected)
        {
            if (PackPaths.Namespace(e.Id) != ns) throw new BuildError("LOCAL_INPUT", "Cannot compile elements owned by different packs together");
            Registry.Implementation(e.Function!, e.Id, e.Id, e.Loc);
            if (!e.Bodies.TryGetValue(Target, out var body) && !e.Bodies.TryGetValue("common", out body)) throw new BuildError("MISSING_TARGET_IMPLEMENTATION", $"No {Target}/common body for {e.Id}", e.Loc);
            string path = PackPaths.Owned(Path.GetDirectoryName(Registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
            var executionFeature = Registry.Get(e.Function!, "function");
            if (BlueprintAsync.Has(executionFeature) && (body.SourceKind != "blueprint" || e.Bodies.Values.Any(b => b.SourceKind != "blueprint"))) throw new BuildError("ASYNC_PROVIDER", "Explicit async execution requires Blueprint targets; retain original C# bodies and convert explicitly", e.Loc);
            if (BlueprintExecutionBranches.Has(executionFeature) && (body.SourceKind != "blueprint" || e.Bodies.Values.Any(b => b.SourceKind != "blueprint"))) throw new BuildError("BLUEPRINT_EXECUTION_PROVIDER", "Public execution branches require Blueprint targets without opaque effective bodies", e.Loc);
            string candidateRelative = Path.GetRelativePath(Path.GetDirectoryName(Project)!, path);
            hasBlueprint |= body.SourceKind == "blueprint";
            reusableImport &= PackPaths.Namespace(body.Origin) != Registry.Project.Namespace &&
                (Path.IsPathRooted(candidateRelative) || candidateRelative == ".." || candidateRelative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            string source = body.SourceKind == "blueprint" ? (blueprint ??= new BlueprintCompilation(Registry, Target, Tool)).Assemble(e, body, path) : Documents.Body(path);
            string sourceLocation=path;
            if(singleton)
            {
                // Physical source identity is part of the key, not merely
                // generated source text. Keep the logical declared body path
                // and selected variant as well (including graph paths).
                if(body.SourceKind=="csharp"&&development!.BodyLocation is { } location)
                {
                    sourceLocation=location(e,body,path);
                    if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(File.ReadAllBytes(sourceLocation))||Documents.Body(sourceLocation)!=source)
                        throw new BuildError("DEVELOPMENT_SOURCE","Prepared body differs from selected source",body.Loc);
                }
                unitInputs.Add(new{e.Id,e.Function,body.Origin,body.Path,selectedTarget=e.Bodies.ContainsKey(Target)?Target:"common",body.SourceKind,
                    bytes=JsonData.HashBytes(File.ReadAllBytes(path))});
            }
            sources.Add((e.Id, Generation.ImplementationSource(e, source, body.SourceKind == "blueprint" ? "graph:" + e.Function : sourceLocation, blueprint?.Members.GetValueOrDefault(e.Id) ?? "", blueprint?.EntrySignatures.GetValueOrDefault(e.Id), executionFeature, e.Imports.Values.Where(i => BlueprintAsync.Has(Registry.Get(i.Id, "function"))).Select(i => i.Id).ToHashSet(StringComparer.Ordinal))));
            foreach (string fn in new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))) refs[fn] = Contract(fn);
        }
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, Tool.Identity, "implementations", ns,
            sources.Select(x => new[] { x.Id, x.Code }).ToArray(),
            refs.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new[] { x.Key, x.Value["key"]!.GetValue<string>() }).ToArray() });
        if(singleton)key=JsonData.Digest(new{layout=DevelopmentArtifactLayout,unit=selected[0].Id,inputs=unitInputs,key});
        // The development host may preserve exact source locations and
        // artifact evidence between approved jobs. Legacy candidate cache
        // admission is unchanged for the default layout.
        var packCache = singleton||reusableImport?implementationCache:cache;
        // The build-wide Blueprint observer retains earlier source receipts
        // for CAS, but a physical pack compiler sees only this selection's
        // node payload. Bind those exact inputs for both local and imported
        // artifacts; earlier packs (or an earlier Check) cannot invalidate it.
        JsonArray? packNodes=hasBlueprint?new JsonArray(blueprint!.Nodes.Skip(nodeStart).Select(n=>n!.DeepClone()).ToArray()):null;
        if(packNodes is not null)
            key=JsonData.Digest(new object[] { key, "blueprint-compiler-input-v2", packNodes });
        var artifact = packCache.Get(key);
        if (artifact is not null) { if(!singleton)Statistics.ReusedPacks.Add(ns); Statistics.ReusedImplementations.AddRange(selected.Select(x => x.Id)); }
        else
        {
            JsonObject Compile(string work) => Tool.Invoke("compile-pack", new { output = work, name = singleton?"Implementation_"+Generation.Symbol(selected[0].Id):"Pack_" + Generation.Symbol(ns),
                sources = sources.Select(x => WriteSource(Path.Combine(work, Generation.Symbol(x.Id) + ".cs"), x.Code)).ToArray(),
                // Preserve the exact original compiler payload on a miss.
                blueprintNodes = packNodes,
                references = refs.Values.Select(x => x["reference"]!.GetValue<string>()).Concat(InformationFiles(refs.Values, "reference")).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
            })["artifacts"]!.AsObject();
            try { artifact = packCache.Produce(key, Compile); }
            catch (Exception error) when (!ReferenceEquals(packCache,cache) && error is IOException or UnauthorizedAccessException)
            { artifact = cache.Get(key) ?? cache.Produce(key, Compile); }
            if(!singleton)Statistics.CompiledPacks.Add(ns); Statistics.CompiledImplementations.AddRange(selected.Select(x => x.Id));
        }
        blueprint?.EnsureUnchanged(verifyCompiler: true);
        if (!artifact.ContainsKey("assembly")) throw new BuildError("TOOL_PROTOCOL", "Pack compilation must return an assembly");
        var item = JsonData.Object(artifact); item["key"] = key;
        if (blueprint is not null) foreach (var implementation in selected) if (blueprint.Receipts[implementation.Id] is JsonObject receipt) {
            receipt["compilerValidated"] = true; receipt["implementationArtifactKey"] = key;
            foreach (var node in receipt["nodes"]!.AsArray().Concat(receipt["nestedNodes"]?.AsArray() ?? new JsonArray())) node!["compilerValidated"] = node["includedInSource"]!.GetValue<bool>();
        }
        var result = item.DeepClone().AsObject();
        result["implementations"] = JsonSerializer.SerializeToNode(selected.Select(x => x.Id).ToArray());
        result["assemblies"] = new JsonArray(artifact["assembly"]);
        result["implementationArtifacts"] = JsonSerializer.SerializeToNode(selected.ToDictionary(x => x.Id, _ => item), JsonData.Options);
        return result;
    }
    // A node can be prepared before wiring, or belong to a non-selected body target.
    // Compile its exact static declaration; never invoke it or publish a Run artifact.
    public JsonObject CheckBlueprintNode(string implementationId, string bodyTarget, string nodeId)
    {
        var implementation = Registry.Effective(Registry.Get(implementationId, "implementation").Id);
        new Planner(Registry, Target).Structural(implementationId);
        Registry.Implementation(implementation.Function!, implementation.Id, implementation.Id, implementation.Loc);
        if (!implementation.Bodies.TryGetValue(bodyTarget, out var body) || body.SourceKind != "blueprint")
            throw new BuildError("BLUEPRINT_NODE_TARGET", "Explicit Blueprint body target required", implementation.Loc);
        string path = PackPaths.Owned(Path.GetDirectoryName(Registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
        var context = new BlueprintCompilation(Registry, Target, Tool);
        string declaration = context.Assemble(implementation, body, path, nodeId);
        string source = "using System;\ninternal static class __fg_probe_class { internal static void __fg_probe_check() {\n" + declaration + "\n} }\n";
        if (context.Members.TryGetValue(implementationId, out string? contextMembers)) source = Generation.ImplementationSource(implementation, declaration, "node-probe:"+nodeId, contextMembers, context.EntrySignatures.GetValueOrDefault(implementationId));
        PrepareContracts(new[] { implementation.Function! }.Concat(implementation.Imports.Values.Select(i => i.Id)));
        foreach (string id in new[] { implementation.Function! }.Concat(implementation.Imports.Values.Select(i => i.Id)).Distinct(StringComparer.Ordinal)) Contract(id);
        var probeReceipt=context.Receipts[implementationId]??throw new BuildError("BLUEPRINT_PROOF","Independent node source receipt required",implementation.Loc);
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, probeReceipt["generator"]!.GetValue<string>(), probeReceipt["profile"]!.GetValue<string>(), Tool.Identity, "independent-node-v1", implementationId, bodyTarget, nodeId, source, Contracts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new[] { p.Key, p.Value["key"]!.ToString() }).ToArray() });
        var artifact = cache.Get(key) ?? cache.Produce(key, work => Tool.Invoke("compile-pack", new
        {
            output = work, name = "Node_" + Generation.Symbol(implementationId + "/" + bodyTarget + "/" + nodeId),
            sources = new[] { WriteSource(Path.Combine(work, "node-probe.cs"), source) }, blueprintNodes = context.Nodes,
            references = Contracts.Values.Select(p => p["reference"]!.ToString()).Concat(InformationFiles(Contracts.Values, "reference")).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
        })["artifacts"]!.AsObject());
        if (artifact["assembly"] is null || artifact["reference"] is null) throw new BuildError("TOOL_PROTOCOL", "Independent node compiler artifacts required");
        context.EnsureUnchanged(verifyCompiler: true);
        var result = (JsonObject)context.Receipts[implementationId]!.DeepClone();
        result["state"] = "node-compiled"; result["compiled"] = true; result["executed"] = false;
        result["implementation"] = implementationId; result["bodyTarget"] = bodyTarget; result["artifactKey"] = key;
        result["assemblySha256"] = JsonData.HashBytes(File.ReadAllBytes(artifact["assembly"]!.ToString()));
        result["referenceSha256"] = JsonData.HashBytes(File.ReadAllBytes(artifact["reference"]!.ToString()));
        result["nodes"]![0]!["compilerValidated"] = true;
        return result;
    }

    public JsonObject Check(string ns)
    {
        if(development is not null)throw new BuildError("DEVELOPMENT_LAYOUT","Use explicit development Build; ordinary pack Check retains original layout");
        if (!Registry.Packs.TryGetValue(ns, out var pack)) throw new BuildError("MISSING_NAMESPACE", $"Pack {ns} is not selected") { NamespaceDiagnostic = new(ns, "pack-check") };
        List<Element> implementations = []; var planner = new Planner(Registry, Target);
        foreach (var (local, locator) in pack.Elements)
        {
            if (locator.Kind != "implementation") continue;
            string id = ns + "::" + local; var e = Registry.Effective(id); planner.Structural(id);
            implementations.Add(Registry.Implementation(e.Function!, id, id, e.Loc));
        }
        if (implementations.Count == 0) throw new BuildError("LOCAL_INPUT", $"No implementation declarations in {ns}", pack.Loc);
        PrepareContracts(implementations.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))));
        var checkedArtifact = CompilePack(ns, implementations);
        blueprint?.EnsureUnchanged(verifyCompiler: true);
        return JsonData.Object(new { blueprints = blueprint?.Receipts, blueprintWarnings = blueprint?.Warnings, mode = "contract-only", artifactLayout = ArtifactLayout, pack = ns, target = Target, artifact = checkedArtifact, warnings = Registry.Warnings, statistics = Statistics });
    }
    public JsonObject Build() => Build(null);
    public JsonObject Build(string? editorPresentationTool)
    {
        var plan = new Planner(Registry, Target).Plan(); var packs = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        PrepareContracts(plan.Implementations.Values.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))).Concat(plan.Bindings.Values.Select(x => x.Function)));
        foreach (var group in plan.Implementations.Values.GroupBy(x => PackPaths.Namespace(x.Id)).OrderBy(x => x.Key, StringComparer.Ordinal)) packs[group.Key] = CompilePack(group.Key, group);
        foreach (var node in plan.Bindings.Values) Contract(node.Function);
        string code = Generation.FinalSource(plan);
        var catalogData = Generation.PublicCatalog(plan, packs, Contracts, Target);
        if (informationTypes.Count > 0) catalogData["informationTypes"] = InformationCatalog();
        var connectionPresentation = ConnectionPresentationResource.Prepare(Project, Target, catalogData, editorPresentationTool ?? Environment.GetEnvironmentVariable("CONFECTORY_ELEMENT_AUTHORING_HOST"));
        var linkIdentity = new object[] { FinalLayout, Generation.Abi, Tool.Identity, "link", code, JsonData.Digest(catalogData), packs.ToDictionary(x => x.Key, x => x.Value["key"]!.GetValue<string>()), Contracts.ToDictionary(x => x.Key, x => x.Value["key"]!.GetValue<string>()) };
        string key = JsonData.Digest(connectionPresentation is null ? linkIdentity : new object[] { linkIdentity, JsonData.Digest(connectionPresentation) });
        string outputRoot = Path.Combine(State, "outputs", Target), work = Path.Combine(outputRoot, $"{key}.{Guid.NewGuid():N}.pending"); Directory.CreateDirectory(work);
        try
        {
            string source = WriteSource(Path.Combine(work, "Bindings.cs"), code), catalog = Path.Combine(work, "sources", "public-linkage.json");
            JsonData.AtomicWrite(catalog, catalogData);
            var resources = new List<object> { new { path = catalog, name = "public-linkage.json" } };
            if (connectionPresentation is not null)
            {
                string previewResource = Path.Combine(work, "sources", ConnectionPresentationResource.Name);
                JsonData.AtomicWrite(previewResource, connectionPresentation);
                resources.Add(new { path = previewResource, name = ConnectionPresentationResource.Name });
            }
            string[] references=Contracts.Values.Select(x => x["assembly"]!.GetValue<string>()).Concat(InformationFiles(Contracts.Values, "assembly")).Concat(packs.Values.SelectMany(x => x["assemblies"]!.AsArray().Select(a => a!.GetValue<string>()))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if(Tool.Info["linkReuse"]?.ToString()=="dotnet-relocatable-v1"&&references.Select(Path.GetFileName).Distinct(StringComparer.Ordinal).Count()==references.Length)
                references=references.OrderBy(Path.GetFileName,StringComparer.Ordinal).ToArray();
            var reuse=FinalLinkReuse.Prepare(Tool,Project,key,work,references,connectionPresentation is not null);
            JsonObject result;
            string restored=work+".restore";
            bool confirmedLink=false;
            bool restoredLink=reuse is not null&&reuse.TryRestore(outputRoot,restored,out confirmedLink);
            if(restoredLink)
            {
                Directory.Delete(work,true);work=restored;catalog=Path.Combine(work,"sources","public-linkage.json");
                result=reuse!.Result(work);Statistics.ReusedFinalLinks++;if(confirmedLink)Statistics.ReusedConfirmedLinks++;
            }
            else result=Tool.Invoke("link", new { output = work, name = "Confectory.App", sources = new[] { source }, references, resources });
            if (result["run"] is not JsonArray runArray || runArray.Count == 0 || runArray.Any(x => x is not JsonValue v || !v.TryGetValue<string>(out _))) throw new BuildError("TOOL_PROTOCOL", "Link tool must return an executable command");
            if (result["artifacts"] is not JsonObject artifacts || !artifacts.ContainsKey("application")) throw new BuildError("TOOL_PROTOCOL", "Link tool must return an application artifact");
            foreach (var (_, value) in artifacts)
            {
                if (value is not JsonValue v || !v.TryGetValue<string>(out var path)) throw new BuildError("TOOL_PROTOCOL", "Final artifact path must be a string");
                if (!File.Exists(PackPaths.Owned(work, path))) throw new BuildError("TOOL_PROTOCOL", $"Missing final artifact {path}");
            }
            if (artifacts["publicCatalog"] is null || JsonData.HashBytes(File.ReadAllBytes(PackPaths.Owned(work, artifacts["publicCatalog"]!.GetValue<string>()))) != JsonData.HashBytes(File.ReadAllBytes(catalog))) throw new BuildError("TOOL_PROTOCOL", "Target must preserve the public linkage catalog");
            blueprint?.EnsureUnchanged(verifyCompiler: true);
            if(restoredLink&&blueprint is null&&new TargetTool(Registry,Target).Identity!=Tool.Identity)
                throw new BuildError("TARGET_FAILURE","Target compiler changed during final artifact reuse; build again",Tool.Element.Loc);
            reuse?.TryWriteProof(work,result);
            string dest = Path.Combine(outputRoot, key + "-" + Guid.NewGuid().ToString("N")[..12]); Directory.Move(work, dest);
            var reached = plan.Reached.Select(PackPaths.Namespace).ToHashSet(StringComparer.Ordinal);
            var report = JsonData.Object(new
            {
                mode = development is null?"final":"development", artifactLayout = FinalLayout, project = Registry.Project.Namespace, target = Target, entry = Registry.Project.Entry, key, output = dest,
                run = runArray.Select(x => x!.GetValue<string>().Replace(work, dest, StringComparison.Ordinal)).ToArray(), publicCatalog = artifacts["publicCatalog"]!.GetValue<string>().Replace(work, dest, StringComparison.Ordinal),
                registeredPacks = Registry.Packs.Keys.Order(StringComparer.Ordinal).ToArray(), includedPacks = reached.Order(StringComparer.Ordinal).ToArray(), excludedPacks = Registry.Packs.Keys.Except(reached).Order(StringComparer.Ordinal).ToArray(),
                blueprints = blueprint?.Receipts, blueprintWarnings = blueprint?.Warnings, implementationArtifacts = packs, contractArtifacts = Contracts, bindings = plan.Bindings.Values.ToArray(), warnings = Registry.Warnings, statistics = Statistics, tool = Tool.Info
            });
            JsonData.AtomicWrite(Path.Combine(dest, "build-report.json"), report);
            JsonData.AtomicWrite(Path.Combine(outputRoot, "latest.json"), report); return report;
        }
        finally { if (Directory.Exists(work)) Directory.Delete(work, true); }
    }
    public static bool RetainConfirmedLink(string original,string candidate,string target)=>FinalLinkReuse.RetainConfirmed(original,candidate,target);
    public JsonObject Validate()
    {
        RegistryValidation.Validate(Registry, Target);
        return JsonData.Object(new { mode = "validate", warnings = Registry.Warnings, statistics = Statistics });
    }
}
