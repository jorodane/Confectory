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

    public TargetTool(Registry registry, string target) : this(registry,target,null) { }

    // The target may opt into *recomputing* a fingerprint in its scoped
    // protocol worker. Never carry a fingerprint or a worker across builds.
    public string CurrentIdentity()=>new TargetTool(Registry,Target,this).Identity;
    private TargetTool(Registry registry,string target,TargetTool? previous)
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
        // The path, live file/config hashes, options and protocol remain
        // independent inputs to Identity even when no new process is needed.
        bool inSession=previous?.session!=null && previous.Path==Path &&
            previous.Info["fingerprintSession"]?.ToString()=="fresh-v1";
        Info=inSession?previous!.Request("fingerprint",null,true):Invoke("fingerprint");
        if (Info["fingerprint"] is not JsonValue fingerprint || !fingerprint.TryGetValue<string>(out var value) || string.IsNullOrEmpty(value)) throw new BuildError("TOOL_PROTOCOL", "Tool did not return a configuration fingerprint", Element.Loc);
        Identity = JsonData.Digest(new object[] { Protocol, files, Element.Options, target, value });
    }
    // Scoped to one synchronous Link. Standard one-request tools are untouched.
    sealed class CompilerSession(TargetTool owner) : IDisposable
    {
        System.Diagnostics.Process? worker;
        Task<string>? errors;
        public ProcessResult Compile(string[] command,JsonObject request)
        {
            if(worker is null)
            {
                var start=new System.Diagnostics.ProcessStartInfo(command[0])
                {
                    WorkingDirectory=System.IO.Path.GetDirectoryName(owner.Path)!,
                    RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,
                    StandardInputEncoding=new UTF8Encoding(false),StandardOutputEncoding=Encoding.UTF8,
                    UseShellExecute=false,CreateNoWindow=true
                };
                foreach(var arg in command.Skip(1))start.ArgumentList.Add(arg);
                start.ArgumentList.Add("--compile-session");
                worker=System.Diagnostics.Process.Start(start)??throw new IOException("Target compiler unavailable");
                errors=worker.StandardError.ReadToEndAsync();
            }
            using var limit=new CancellationTokenSource(TimeSpan.FromSeconds(120));
            try
            {
                worker.StandardInput.WriteLineAsync(request.ToJsonString().AsMemory(),limit.Token).GetAwaiter().GetResult();
                string? line=worker.StandardOutput.ReadLineAsync(limit.Token).AsTask().GetAwaiter().GetResult();
                if(line is null)throw new IOException("Target compiler ended early: "+(errors?.IsCompletedSuccessfully==true?errors.Result:""));
                return new(0,line,"");
            }
            catch(OperationCanceledException){throw new TimeoutException("Target compiler timed out");}
        }
        public void Dispose()
        {
            owner.session=null;
            if(worker is null)return;
            using(worker)
            {
                try{worker.StandardInput.Close();}catch(IOException){}
                if(!worker.WaitForExit(1500)){worker.Kill(true);worker.WaitForExit();}
            }
        }
    }
    CompilerSession? session;
    public IDisposable? BeginCompilation()
    {
        if(Info["compileSession"]?.ToString()!="json-lines-v1")return null;
        if(session is not null)throw new InvalidOperationException("Nested build on same target instance");
        return session=new(this);
    }
    public JsonObject Invoke(string operation, object? payload = null) => Request(operation,payload,false);
    private JsonObject Request(string operation,object? payload,bool repeatProof)
    {
        string counter=repeatProof?"fingerprint-session":operation;
        Registry.Statistics.TargetInvocations.TryGetValue(counter, out int count);
        Registry.Statistics.TargetInvocations[counter] = count + 1;
        var request = JsonData.Object(new { protocol = Protocol, operation, target = Target, options = Element.Options });
        if (payload is not null) foreach (var (key, value) in JsonData.Object(payload)) request[key] = value?.DeepClone();
        string[] command = System.IO.Path.GetExtension(Path) == ".dll" ? [Processes.DotNet(), Path] : [Path];
        ProcessResult response;
        var started=System.Diagnostics.Stopwatch.GetTimestamp();
        try { response = session is not null && (repeatProof||operation is ("compile-pack" or "compile-contract"))
                ? session.Compile(command,request) : Processes.Run(command, request.ToJsonString(JsonData.Options), System.IO.Path.GetDirectoryName(Path)); }
        catch (Exception ex) when (ex is IOException or Win32Exception or TimeoutException or UnauthorizedAccessException)
        { throw new BuildError("TOOL_EXECUTION", $"Target tool failed: {ex.Message}", Element.Loc); }
        finally { Registry.Statistics.TargetElapsedMilliseconds.TryGetValue(counter,out double elapsed);Registry.Statistics.TargetElapsedMilliseconds[counter]=elapsed+System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds; }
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
    private readonly Func<Element,Body,string,string>? approvedBody;
    private readonly Func<string,byte[]>? capturedBytes;
    private readonly Action<string>? selectUnit;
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
        :this(project,target,contractCacheRoot,implementationCacheRoot,development,null) { }
    public Builder(string project,string target,string? contractCacheRoot,string? implementationCacheRoot,
        DevelopmentFunctions? development, Func<Element,Body,string,string>? approvedBody)
        :this(project,target,contractCacheRoot,implementationCacheRoot,development,approvedBody,null,null) { }

    // Within a single Build only. The verifier and compiler must consume
    // the very same manifest, Registry and byte view (never an editor draft).
    public Builder(string project,string target,string? contractCacheRoot,string? implementationCacheRoot,
        DevelopmentFunctions? development, Func<Element,Body,string,string>? approvedBody,
        Registry? verified, Func<string,byte[]>? capturedBytes, Action<string>? selectUnit=null)
    {
        this.capturedBytes=capturedBytes;
        this.selectUnit=selectUnit;
        this.approvedBody = approvedBody ?? development?.BodyLocation;
        Project = PackPaths.Resolve(project); Target = target; State = Path.Combine(Path.GetDirectoryName(Project)!, ".confectory");
        if((verified==null)!=(capturedBytes==null)||verified!=null&&(verified.ProjectPath!=Project||approvedBody==null))
            throw new InvalidDataException("Verified build view differs");
        if(verified!=null)Statistics=verified.Statistics;
        Documents = verified?.Documents??new(Path.Combine(State, "cache", "declarations"), Statistics);
        Registry = verified??new(Project, Documents, Statistics); Tool = new(Registry, target);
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
        // A module carrier can refer back to the nominal pack assembly.
        // Keep that cyclic ABI together. Ordinary development contracts are
        // named by public ID, so a sibling's ABI never enters a caller's key.
        bool independent = development is not null && !HasModuleFlow;
        if (independent) ids = [id];
        var sources = ids.Select(fn => (Id: fn, Code: Generation.ContractSource(Registry.Get(fn, "function")))).ToArray();
        var information = InformationReferences(ids);
        string name = independent ? "Contract_" + Generation.Symbol(id) : "Contracts_" + Generation.Symbol(ns);
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, Tool.Identity, "contracts", ns, sources.Select(x => new[] { x.Id, x.Code }).ToArray() });
        if (independent) key = JsonData.Digest(new { layout = DevelopmentArtifactLayout, name, key });
        if (information.Count > 0) key = JsonData.Digest(new object[] { key, InformationStructs.Profile, information.Select(p => new[] { p.Key, p.Value!["key"]!.GetValue<string>() }).ToArray() });
        if(contractCache!=cache)selectUnit?.Invoke(key);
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
    public JsonObject CompilePack(string ns, IEnumerable<Element> implementations) => CompilePack(ns, implementations, null);
    private JsonObject CompilePack(string ns, IEnumerable<Element> implementations, List<string>? linkSources)
    {
        var selected = implementations.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (selected.Length == 0) throw new BuildError("LOCAL_INPUT", $"No implementation declarations in {ns}");
        if (contractGroups.Count == 0) { PreparePropertyInformation(selected); PrepareContracts(selected.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id)))); }
        if(development is null)return CompileImplementationGroup(ns,selected,false,linkSources);
        // Keep original generated types and public IDs. The physical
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

    private JsonObject CompileImplementationGroup(string ns,Element[] selected,bool singleton,List<string>? linkSources=null)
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
            if (BlueprintAsync.Frame(executionFeature) is string lifetime && e.Imports.Values.Any(i=>
                !BlueprintAsync.AcceptsFrameImport(lifetime,Registry.Get(i.Id,"function"))||
                i.Scope!=null&&!BlueprintAsync.Has(Registry.Get(i.Id,"function"))))
                throw new BuildError("FRAME_PROVIDER_IMPORT","Frame providers require matching completion and cancellation contracts or an explicitly frame-safe direct calculation",e.Loc);
            if (BlueprintAsync.Has(executionFeature) && (body.SourceKind != "blueprint" || e.Bodies.Values.Any(b => b.SourceKind != "blueprint"))) throw new BuildError("ASYNC_PROVIDER", "Explicit async execution requires Blueprint targets; retain original C# bodies and convert explicitly", e.Loc);
            if (BlueprintExecutionBranches.Has(executionFeature) && (body.SourceKind != "blueprint" || e.Bodies.Values.Any(b => b.SourceKind != "blueprint"))) throw new BuildError("BLUEPRINT_EXECUTION_PROVIDER", "Public execution branches require Blueprint targets without opaque effective bodies", e.Loc);
            string candidateRelative = Path.GetRelativePath(Path.GetDirectoryName(Project)!, path);
            hasBlueprint |= body.SourceKind == "blueprint";
            reusableImport &= PackPaths.Namespace(body.Origin) != Registry.Project.Namespace &&
                (Path.IsPathRooted(candidateRelative) || candidateRelative == ".." || candidateRelative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
            string source = body.SourceKind == "blueprint" ? (blueprint ??= new BlueprintCompilation(Registry,Target,Tool,capturedBytes)).Assemble(e, body, path) : Documents.Body(path);
            string sourceLocation=path;
            byte[]? selectedSource=null;
            byte[] Bytes()=>selectedSource??=capturedBytes?.Invoke(path)??File.ReadAllBytes(path);
            if(singleton || approvedBody is not null)
            {
                // Physical source identity is part of the key, not merely
                // generated source text. Keep the logical declared body path
                // and selected variant as well (including graph paths).
                if(body.SourceKind=="csharp"&&approvedBody is { } location)
                {
                    sourceLocation=location(e,body,path);
                    if(!Bytes().AsSpan().SequenceEqual(File.ReadAllBytes(sourceLocation))||
                       (capturedBytes==null?Documents.Body(sourceLocation):Documents.Body(path))!=source)
                        throw new BuildError("DEVELOPMENT_SOURCE","Prepared body differs from selected source",body.Loc);
                }
                unitInputs.Add(new{e.Id,e.Function,body.Origin,body.Path,selectedTarget=e.Bodies.ContainsKey(Target)?Target:"common",body.SourceKind,
                    bytes=JsonData.HashBytes(Bytes())});
            }
            sources.Add((e.Id, Generation.ImplementationSource(e, source, body.SourceKind == "blueprint" ? "graph:" + e.Function : sourceLocation, blueprint?.Members.GetValueOrDefault(e.Id) ?? "", blueprint?.EntrySignatures.GetValueOrDefault(e.Id), executionFeature, e.Imports.Values.Where(i => BlueprintAsync.Has(Registry.Get(i.Id, "function"))).Select(i => i.Id).ToHashSet(StringComparer.Ordinal))));
            foreach (string fn in new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))) refs[fn] = Contract(fn);
        }
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, Tool.Identity, "implementations", ns,
            sources.Select(x => new[] { x.Id, x.Code }).ToArray(),
            refs.OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => new[] { x.Key, x.Value["key"]!.GetValue<string>() }).ToArray() });
        var provider=ProviderFor(ns,selected);
        if(provider!=null)key=JsonData.Digest(new{key,provider.Target,provider.TargetId,provider.Receipt,
            provider.Version,provider.Signature,entry=Path.GetFileName(provider.Entry),
            units=provider.Files.Select(f=>new{name=Path.GetFileName(f.Path),f.Hash})});
        var propertyRefs=PropertyInformationReferences(selected);
        if(propertyRefs.Count>0)key=JsonData.Digest(new object[]{key,"native-property-information-v1",propertyRefs.Select(pair=>new[]{pair.Key,pair.Value!["key"]!.ToString()}).ToArray()});
        if(singleton)key=JsonData.Digest(new{layout=DevelopmentArtifactLayout,unit=selected[0].Id,inputs=unitInputs,key});
        else if(approvedBody is not null)key=JsonData.Digest(new{layout=ArtifactLayout,inputs=unitInputs,key});
        // The development host may preserve exact source locations and
        // artifact evidence between approved jobs. Legacy candidate cache
        // admission is unchanged for the default layout.
        var packCache = singleton||approvedBody is not null||reusableImport?implementationCache:cache;
        // The build-wide Blueprint observer retains earlier source receipts
        // for CAS, but a physical pack compiler sees only this selection's
        // node payload. Bind those exact inputs for both local and imported
        // artifacts; earlier packs (or an earlier Check) cannot invalidate it.
        JsonArray? packNodes=hasBlueprint?new JsonArray(blueprint!.Nodes.Skip(nodeStart).Select(n=>n!.DeepClone()).ToArray()):null;
        if(packNodes is not null)
            key=JsonData.Digest(new object[] { key, "blueprint-compiler-input-v2", packNodes });
        if(packCache!=cache)selectUnit?.Invoke(key);
        var artifact = packCache.Get(key);
        if (artifact is not null) { if(!singleton)Statistics.ReusedPacks.Add(ns); Statistics.ReusedImplementations.AddRange(selected.Select(x => x.Id)); }
        else
        {
            JsonObject Compile(string work) => Tool.Invoke("compile-pack", new { output = work, name = singleton?"Implementation_"+Generation.Symbol(selected[0].Id):"Pack_" + Generation.Symbol(ns),
                sources = sources.Select(x => WriteSource(Path.Combine(work, Generation.Symbol(x.Id) + ".cs"), x.Code)).ToArray(),
                // Preserve the exact original compiler payload on a miss.
                blueprintNodes = packNodes,
                references = refs.Values.Select(x => x["reference"]!.GetValue<string>()).Concat(provider==null?Array.Empty<string>():[provider.Entry]).Concat(InformationFiles(refs.Values, "reference")).Concat(propertyRefs.Select(pair=>pair.Value!["reference"]!.ToString())).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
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
        // Keep the exact selected and lowered bodies even on a validation cache hit.
        linkSources?.AddRange(sources.Select(s => s.Code));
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
        var context = new BlueprintCompilation(Registry,Target,Tool,capturedBytes);
        string declaration = context.Assemble(implementation, body, path, nodeId);
        string source = "using System;\ninternal static class __fg_probe_class { internal static void __fg_probe_check() {\n" + declaration + "\n} }\n";
        if (context.Members.TryGetValue(implementationId, out string? contextMembers)) source = Generation.ImplementationSource(implementation, declaration, "node-probe:"+nodeId, contextMembers, context.EntrySignatures.GetValueOrDefault(implementationId));
        propertyInformation.Clear();propertyInformation[implementation.Id]=context.PropertySignatureTypes(path);
        PrepareContracts(new[] { implementation.Function! }.Concat(implementation.Imports.Values.Select(i => i.Id)));
        foreach (string id in new[] { implementation.Function! }.Concat(implementation.Imports.Values.Select(i => i.Id)).Distinct(StringComparer.Ordinal)) Contract(id);
        var propertyRefs=PropertyInformationReferences([implementation]);
        var probeReceipt=context.Receipts[implementationId]??throw new BuildError("BLUEPRINT_PROOF","Independent node source receipt required",implementation.Loc);
        string key = JsonData.Digest(new object[] { ArtifactLayout, Generation.Abi, probeReceipt["generator"]!.GetValue<string>(), probeReceipt["profile"]!.GetValue<string>(), Tool.Identity, "independent-node-v1", implementationId, bodyTarget, nodeId, source, Contracts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => new[] { p.Key, p.Value["key"]!.ToString() }).ToArray() });
        if(propertyRefs.Count>0)key=JsonData.Digest(new object[]{key,"native-property-information-v1",propertyRefs.Select(pair=>new[]{pair.Key,pair.Value!["key"]!.ToString()}).ToArray()});
        var artifact = cache.Get(key) ?? cache.Produce(key, work => Tool.Invoke("compile-pack", new
        {
            output = work, name = "Node_" + Generation.Symbol(implementationId + "/" + bodyTarget + "/" + nodeId),
            sources = new[] { WriteSource(Path.Combine(work, "node-probe.cs"), source) }, blueprintNodes = context.Nodes,
            references = Contracts.Values.Select(p => p["reference"]!.ToString()).Concat(InformationFiles(Contracts.Values, "reference")).Concat(propertyRefs.Select(pair=>pair.Value!["reference"]!.ToString())).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()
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
        PreparePropertyInformation(implementations);
        PrepareContracts(implementations.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))));
        var checkedArtifact = CompilePack(ns, implementations);
        blueprint?.EnsureUnchanged(verifyCompiler: true);
        return JsonData.Object(new { blueprints = blueprint?.Receipts, blueprintWarnings = blueprint?.Warnings, mode = "contract-only", artifactLayout = ArtifactLayout, pack = ns, target = Target, artifact = checkedArtifact, warnings = Registry.Warnings, statistics = Statistics });
    }
    public JsonObject Build() => Build(null);
    public JsonObject Build(string? editorPresentationTool)=>Build(editorPresentationTool,null);
    public JsonObject Build(string? editorPresentationTool,IReadOnlySet<string>? omittedAlways)
        => Build(false, editorPresentationTool, omittedAlways);

    // This input belongs to the final linked catalog. It never broadens the
    // planner closure, changes target selection or authorizes loading code.
    public JsonObject Build(bool modsEnabled, string? editorPresentationTool = null, IReadOnlySet<string>? omittedAlways = null)
        => Link(modsEnabled, editorPresentationTool, omittedAlways, false);

    public const string FixedArtifactLayout = "dotnet-fixed-application-v1";
    public JsonObject BuildFixed(string? editorPresentationTool = null) => Link(false, editorPresentationTool, null, true);

    private JsonObject Link(bool modsEnabled, string? editorPresentationTool, IReadOnlySet<string>? omittedAlways, bool fixedApplication)
    {
        if (fixedApplication && (development is not null || Target is not ("portable" or "windows" or "linux") ||
            Tool.Info["fixedLayout"]?.ToString() != FixedArtifactLayout))
            throw new BuildError("FIXED_LAYOUT", "Fixed export requires the final desktop .NET target", Tool.Element.Loc);
        using var compiler = Tool.BeginCompilation();
        bool separate=PublicationRevision is >=0 && Target is ("windows" or "portable" or "linux") &&
            Tool.Info["linkReuse"]?.ToString()=="dotnet-relocatable-v1" && Tool.Info["mode"]?.ToString() is ("portable" or "linux");
        string layout = fixedApplication ? (separate?FixedDataLayout:FixedArtifactLayout) : FinalLayout;
        List<string>? fixedSources = fixedApplication ? new() : null;
        var plan = new Planner(Registry, Target).Plan(omittedAlways); var packs = new Dictionary<string, JsonObject>(StringComparer.Ordinal);
        PreparePropertyInformation(plan.Implementations.Values);
        PrepareContracts(plan.Implementations.Values.SelectMany(e => new[] { e.Function! }.Concat(e.Imports.Values.Select(x => x.Id))).Concat(plan.Bindings.Values.Select(x => x.Function)));
        if(propertyInformation.Values.Any(types=>types.Length!=0))foreach(var definition in informationTypes.Values)plan.Visit(definition.Id,definition.Kind=="reference"?"schema":definition.Kind,active:false);
        foreach (var group in plan.Implementations.Values.GroupBy(x => PackPaths.Namespace(x.Id)).OrderBy(x => x.Key, StringComparer.Ordinal)) packs[group.Key] = CompilePack(group.Key, group, fixedSources);
        if(Providers!=null)foreach(var (ns,provider) in Providers){
            if(!packs.TryGetValue(ns,out var pack))continue; // never ship unreachable units
            if(fixedApplication||!separate||!plan.Implementations.ContainsKey(provider.Implementation))
                throw new BuildError("PROVIDER_LAYOUT","External providers require a matching desktop assembly build");
            var assemblies=pack["assemblies"]!.AsArray();
            foreach(var file in provider.Files)assemblies.Add(file.Path);
        }
        foreach (var node in plan.Bindings.Values) Contract(node.Function);
        string code = Generation.FinalSource(plan);
        var catalogData = Generation.PublicCatalog(plan, packs, Contracts, Target, modsEnabled);
        if(PublicationValues!=null)
        {
            if(!separate)throw new BuildError("PUBLICATION_VALUES","The selected target cannot verify external instance values",Registry.Project.Loc);
            catalogData["instanceValues"]=PublicationValues.DeepClone();
        }
        if (informationTypes.Count > 0) catalogData["informationTypes"] = InformationCatalog();
        if (fixedSources is not null)
        {
            // Pack validation above still enforces the original reference boundaries.
            // The final application links the same definitions, without project DLL references.
            fixedSources.AddRange(Contracts.Keys.Order(StringComparer.Ordinal).Select(id => Generation.ContractSource(Registry.Get(id, "function"))));
            fixedSources.AddRange(informationTypes.Values.OrderBy(d => d.Id, StringComparer.Ordinal).Select(d => d.Source));
            foreach (string section in new[] { "functions", "implementations", "informationTypes" })
                if (catalogData[section] is JsonArray rows)
                    foreach (var row in rows) row!["assembly"] = "Confectory.App.dll";
        }
        var connectionPresentation = ConnectionPresentationResource.Prepare(Project, Target, catalogData, editorPresentationTool ?? Environment.GetEnvironmentVariable("CONFECTORY_ELEMENT_AUTHORING_HOST"));
        var linkIdentity = new object[] { layout, Generation.Abi, Tool.Identity, "link", code, JsonData.Digest(catalogData), packs.ToDictionary(x => x.Key, x => x.Value["key"]!.GetValue<string>()), Contracts.ToDictionary(x => x.Key, x => x.Value["key"]!.GetValue<string>()) };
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
            string[] references=fixedApplication?[]:Contracts.Values.Select(x => x["assembly"]!.GetValue<string>()).Concat(InformationFiles(Contracts.Values, "assembly")).Concat(InformationContracts.Values.Select(contract=>contract["assembly"]!.ToString())).Concat(packs.Values.SelectMany(x => x["assemblies"]!.AsArray().Select(a => a!.GetValue<string>()))).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            if(Tool.Info["linkReuse"]?.ToString()=="dotnet-relocatable-v1"&&references.Select(Path.GetFileName).Distinct(StringComparer.Ordinal).Count()==references.Length)
                references=references.OrderBy(Path.GetFileName,StringComparer.Ordinal).ToArray();
            string? codeKey=null;
            if(separate)
            {
                string verify=VerificationSource(PublicationValues!=null);
                codeKey=ApplicationKey(layout,modsEnabled,code+verify,fixedSources,references,connectionPresentation);
                WriteSource(source,Generation.FinalSource(plan,verify.Replace("@KEY@",codeKey,StringComparison.Ordinal)));
                key=JsonData.Digest(new {codeKey,key,PublicationRevision});
            }
            var reuse=fixedApplication||separate?null:FinalLinkReuse.Prepare(Tool,Project,key,work,references,connectionPresentation is not null);
            JsonObject result;
            string restored=work+".restore";
            bool confirmedLink=false;
            bool restoredLink=reuse is not null&&reuse.TryRestore(outputRoot,restored,out confirmedLink);
            if(restoredLink)
            {
                Directory.Delete(work,true);work=restored;catalog=Path.Combine(work,"sources","public-linkage.json");
                result=reuse!.Result(work);Statistics.ReusedFinalLinks++;if(confirmedLink)Statistics.ReusedConfirmedLinks++;
            }
            else
            {
                var sources = new List<string> { source };
                if (fixedSources is not null)
                    foreach (var text in fixedSources)
                        sources.Add(WriteSource(Path.Combine(work, $"Fixed{sources.Count}.cs"), text));
                JsonObject LinkCode()=>fixedApplication&&!separate
                    ? Tool.Invoke("link", new { output = work, name = "Confectory.App", sources, references, resources, fixedLayout = layout })
                    : Tool.Invoke("link", new { output = work, name = "Confectory.App", sources, references, resources });
                result=codeKey==null?LinkCode():LinkApplication(codeKey,work,references,catalog,fixedApplication,connectionPresentation!=null,LinkCode);
                foreach (var temporary in sources.Skip(1)) File.Delete(temporary);
            }
            if(Providers!=null)foreach(var (ns,provider) in Providers)
                if(packs.ContainsKey(ns))CheckFiles(provider,work);
            if (result["run"] is not JsonArray runArray || runArray.Count == 0 || runArray.Any(x => x is not JsonValue v || !v.TryGetValue<string>(out _))) throw new BuildError("TOOL_PROTOCOL", "Link tool must return an executable command");
            if (result["artifacts"] is not JsonObject artifacts || !artifacts.ContainsKey("application")) throw new BuildError("TOOL_PROTOCOL", "Link tool must return an application artifact");
            foreach (var (_, value) in artifacts)
            {
                if (value is not JsonValue v || !v.TryGetValue<string>(out var path)) throw new BuildError("TOOL_PROTOCOL", "Final artifact path must be a string");
                if (!File.Exists(PackPaths.Owned(work, path))) throw new BuildError("TOOL_PROTOCOL", $"Missing final artifact {path}");
            }
            if (fixedApplication && (result["fixedLayout"]?.ToString() != layout || result["compilerTransport"]?["projectReferences"]?.GetValue<int>() != 0 ||
                !Directory.EnumerateFiles(work).Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                    .SequenceEqual(new[] { Path.Combine(work, "Confectory.App.dll") })))
                throw new BuildError("FIXED_LAYOUT", "Expected one linked application and no project assembly references");
            if (artifacts["publicCatalog"] is null || JsonData.HashBytes(File.ReadAllBytes(PackPaths.Owned(work, artifacts["publicCatalog"]!.GetValue<string>()))) != JsonData.HashBytes(File.ReadAllBytes(catalog))) throw new BuildError("TOOL_PROTOCOL", "Target must preserve the public linkage catalog");
            blueprint?.EnsureUnchanged(verifyCompiler: true);
            if((restoredLink||codeKey!=null&&Statistics.ReusedFinalLinks>0)&&blueprint is null&&Tool.CurrentIdentity()!=Tool.Identity)
                throw new BuildError("TARGET_FAILURE","Target compiler changed during final artifact reuse; build again",Tool.Element.Loc);
            reuse?.TryWriteProof(work,result);
            string dest = Path.Combine(outputRoot, key + "-" + Guid.NewGuid().ToString("N")[..12]); Directory.Move(work, dest);
            var reached = plan.Reached.Select(PackPaths.Namespace).ToHashSet(StringComparer.Ordinal);
            var report = JsonData.Object(new
            {
                mode = development is null?"final":"development", artifactLayout = layout, codeKey, publicationRevision=separate?PublicationRevision:null, modsEnabled, project = Registry.Project.Namespace, target = Target, entry = Registry.Project.Entry, key, output = dest,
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
