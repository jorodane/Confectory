namespace Confectory.Core;

public sealed class Registry
{
    public Documents Documents { get; }
    public BuildStatistics Statistics { get; }
    public string ProjectPath { get; }
    public Manifest Project { get; }
    public Dictionary<string, Manifest> Packs { get; } = new(StringComparer.Ordinal);
    internal Dictionary<string, string> ManifestDigests { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Paths { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, Element> Elements { get; } = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Element> effectiveCache = new(StringComparer.Ordinal);
    public List<Diagnostic> Warnings { get; } = [];

    public Registry(string projectPath, Documents documents, BuildStatistics statistics)
    {
        Documents = documents; Statistics = statistics; ProjectPath = PackPaths.Resolve(projectPath,documents.CapturedComponents);
        Project = documents.Manifest(ProjectPath);
        if (Project.Kind != "project") throw new BuildError("PROJECT_INPUT", "Build input must be a ProjectPack", Project.Loc);
        Register(ProjectPath, Project, Project.Namespace);
        foreach (var (ns, locator) in Project.Registry)
        {
            if (Packs.ContainsKey(ns)) throw new BuildError("DUPLICATE_NAMESPACE", $"Namespace {ns} is registered more than once", locator.Loc);
            string path = PackPaths.Resolve(Path.Combine(Path.GetDirectoryName(ProjectPath)!, locator.Path),documents.CapturedComponents);
            Register(path, documents.Manifest(path), ns);
        }
        ValidateDependencies();
    }
    private void ValidateDependencies()
    {
        foreach (var (ns, pack) in Packs)
        foreach (var (dep, expectation) in pack.Dependencies)
        {
            if (dep == ns) throw new BuildError("DEPENDENCY", "A pack must not depend on itself", expectation.Loc);
            if (!Packs.TryGetValue(dep, out var selected)) throw new BuildError("MISSING_NAMESPACE", $"Dependency {dep} is not registered", expectation.Loc) { NamespaceDiagnostic = new(dep, "dependency", ns) };
            if (!VersionExpectation.Matches(expectation.Version, selected.Version))
                Warnings.Add(new("warning", "VERSION_MISMATCH", $"{ns} expects {dep} {expectation.Version}; selected {selected.Version}", expectation.Loc));
        }
    }
    // A read projection may replace the installation root with a proposed
    // project while retaining exactly the already validated registered packs.
    // The root's locators and every dependency are checked again; no new or
    // relocated registry entry is accepted, and the effective cache is fresh.
    public Registry ProjectOverlay(string projectPath, Manifest project) => new(this, projectPath, project);
    private Registry(Registry installed, string projectPath, Manifest project)
    {
        Documents = installed.Documents; Statistics = installed.Statistics;
        ProjectPath = PackPaths.Resolve(projectPath); Project = project;
        if (project.Kind != "project" || installed.Packs.ContainsKey(project.Namespace) || project.Registry.Count != installed.Project.Registry.Count)
            throw new BuildError("PROJECT_INPUT", "Project overlay requires the unchanged installed registry", project.Loc);
        Register(ProjectPath, project, project.Namespace);
        foreach (var (ns, locator) in project.Registry)
        {
            if (!installed.Project.Registry.ContainsKey(ns) || !installed.Paths.TryGetValue(ns, out string? path) ||
                !string.Equals(PackPaths.Resolve(Path.Combine(Path.GetDirectoryName(ProjectPath)!, locator.Path)), path, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new BuildError("REGISTRY_ID", "Project overlay registry differs from the installed snapshot", locator.Loc);
            Packs.Add(ns, installed.Packs[ns]); Paths.Add(ns, path); ManifestDigests.Add(path, installed.ManifestDigests[path]);
        }
        foreach (var (id, element) in installed.Elements)
            if (Packs.ContainsKey(PackPaths.Namespace(id)) && PackPaths.Namespace(id) != project.Namespace)
                Elements.Add(id, element);
        ValidateDependencies();
    }
    // Only the caller's exact one-request source observation transaction can
    // reuse this registration. An independent effective cache is mandatory;
    // every locator is still re-resolved by ValidateExactRegistration.
    public Registry? ExactReadCandidate(string candidatePath,Documents documents,BuildStatistics statistics)
    {
        if(!Documents.ExactMemo||!documents.ExactMemo||exactRegistrations is null||
           exactRegistrations.Count!=Packs.Values.Sum(pack=>pack.Elements.Count))return null;
        return new Registry(this,candidatePath,documents,statistics);
    }
    private Registry(Registry original,string candidatePath,Documents documents,BuildStatistics statistics)
    {
        Documents=documents;Statistics=statistics;ProjectPath=PackPaths.Resolve(candidatePath);Project=original.Project;
        foreach(var pair in original.Packs)Packs.Add(pair.Key,pair.Value);
        foreach(var pair in original.Paths)Paths.Add(pair.Key,pair.Value);
        foreach(var pair in original.ManifestDigests)ManifestDigests.Add(pair.Key==original.ProjectPath?ProjectPath:pair.Key,pair.Value);
        Warnings.AddRange(original.Warnings);
        string oldRoot=Path.GetDirectoryName(original.ProjectPath)!,newRoot=Path.GetDirectoryName(ProjectPath)!;
        exactRegistrations=[];
        foreach(var row in original.exactRegistrations!){
            // The temporary root manifest has a new private path. All actual
            // registered pack roots remain exactly the original roots.
            if(row.Root==oldRoot)
                exactRegistrations.Add((newRoot,row.Path,row.Loc,Path.GetFullPath(Path.Combine(newRoot,Path.GetRelativePath(oldRoot,row.Resolved)))));
            else exactRegistrations.Add(row);
        }
    }
    private Dictionary<string,string>? exactRegistrationComponents;
    private List<(string Root,string Path,SourceLocation Loc,string Resolved)>? exactRegistrations;
    // An opt-in read transaction may share common path components within one
    // registration pass. Independently re-resolve every locator before its
    // projection is returned; no path evidence survives the Registry itself.
    public void ValidateExactRegistration()
    {
        if(exactRegistrations is null)return;
        var fresh=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var row in exactRegistrations)
            if(!StringComparer.Ordinal.Equals(row.Resolved,PackPaths.Owned(row.Root,row.Path,row.Loc,fresh)))
                throw new IOException("Owned registration changed during metadata projection");
    }
    private void Register(string path, Manifest manifest, string expected)
    {
        string ns = manifest.Namespace;
        if (Packs.ContainsKey(ns)) throw new BuildError("DUPLICATE_NAMESPACE", $"Duplicate namespace {ns}", manifest.Loc);
        if (ns != expected) throw new BuildError("REGISTRY_ID", $"Registry {expected} points to namespace {ns}", manifest.Loc);
        if (manifest.Kind == "project" && Packs.Count > 0) throw new BuildError("PROJECT_INPUT", "Nested ProjectPacks are not pack registry entries", manifest.Loc);
        Packs.Add(ns, manifest); Paths.Add(ns, path); ManifestDigests.Add(path, JsonData.Digest(manifest));
        foreach (var locator in manifest.Elements.Values){
            string root=Path.GetDirectoryName(path)!;
            if(Documents.ExactMemo&&(exactRegistrations?.Count??0)<2048){
                exactRegistrationComponents??=new(StringComparer.Ordinal);exactRegistrations??=[];
                string resolved=PackPaths.Owned(root,locator.Path,locator.Loc,exactRegistrationComponents);
                exactRegistrations.Add((root,locator.Path,locator.Loc,resolved));
            }else PackPaths.Owned(root,locator.Path,locator.Loc,Documents.CapturedComponents);
        }
    }
    private Action<string>? validationRead;
    // Record dependencies for one validation root without invalidating the
    // effective cache. Cached inherited values still observe their ancestry.
    private Dictionary<string,string>? exactValidationComponents;
    public void TrackValidationReads(Action<string>? observe)
    {
        validationRead=observe;
        if(observe is not null&&Documents.ExactMemo){exactValidationComponents??=new(StringComparer.Ordinal);Documents.EnableExactSourceComponents();}
    }
    private Action<string>? projectionRead;
    // Keep parsed declarations, but traverse each projection’s effective dependencies.
    public void BeginReadProjection(Action<string> observe) { effectiveCache.Clear(); projectionRead = observe; }
    public Element Get(string id, string? expected = null, string? source = null, SourceLocation? loc = null)
    {
        string[] parts = id.Split("::", StringSplitOptions.None);
        if (parts.Length != 2) throw new BuildError("IDENTIFIER", "Expected a namespace-qualified element ID", loc);
        string ns = parts[0], local = parts[1];
        if (source is not null)
        {
            string owner = PackPaths.Namespace(source);
            if (ns != owner && !Packs[owner].Dependencies.ContainsKey(ns)) throw new BuildError("UNDECLARED_DEPENDENCY", $"{source} refers to {ns} without a direct dependency", loc);
        }
        if (!Packs.TryGetValue(ns, out var pack)) throw new BuildError("MISSING_NAMESPACE", $"Namespace {ns} is not registered", loc) { NamespaceDiagnostic = new(ns, "element", source is null ? null : PackPaths.Namespace(source), id) };
        if (!pack.Elements.TryGetValue(local, out var locator)) throw new BuildError("MISSING_ELEMENT", $"No declaration for {id}", loc);
        if (expected is not null && locator.Kind != expected) throw new BuildError("ELEMENT_KIND", $"{id} is {locator.Kind}, expected {expected}", loc ?? locator.Loc);
        projectionRead?.Invoke(id);
        validationRead?.Invoke(id);
        if (!Elements.TryGetValue(id, out var element))
        {
            string path = PackPaths.Owned(Path.GetDirectoryName(Paths[ns])!, locator.Path, locator.Loc,validationRead is not null?exactValidationComponents:Documents.CapturedComponents);
            element = Documents.Element(path);
            if (element.Id != id || element.Kind != locator.Kind) throw new BuildError("LOCATOR_MISMATCH", $"Locator {id} {locator.Kind} points to {element.Id} {element.Kind}", element.Loc);
            // Validate even declarations read from an earlier document cache.
            if (element.Values.TryGetValue(Element.ModInheritanceKey, out var flag) &&
                (element.Kind != "object" || flag.Value.ValueKind is not (System.Text.Json.JsonValueKind.True or System.Text.Json.JsonValueKind.False)))
                throw new BuildError("MOD_INHERITANCE_POLICY", "externalModInheritanceAllowed requires a Boolean value on an object", flag.Loc);
            if (element.Kind == "function") {
                try { _ = BlueprintExecutionBranches.Read(element); }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.Text.Json.JsonException or FormatException or OverflowException) { throw new BuildError("EXECUTION_BRANCH_CONTRACT", error.Message, element.Loc); }
                try { _ = BlueprintAsync.Read(element); }
                catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.Text.Json.JsonException or FormatException or OverflowException) { throw new BuildError("ASYNC_CONTRACT", error.Message, element.Loc); }
            }
            Elements.Add(id, element);
        }
        return element;
    }
    private static Dictionary<string, T> Merge<T>(Dictionary<string, T> parent, Dictionary<string, T> child)
    {
        var result = new Dictionary<string, T>(parent, StringComparer.Ordinal);
        foreach (var (key, value) in child) result[key] = value;
        return result;
    }
    public Element Effective(string id, IReadOnlyList<string>? stack = null)
    {
        stack ??= [];
        if (stack.Contains(id)) throw new BuildError("INHERITANCE_CYCLE", "Inheritance cycle: " + string.Join(" -> ", stack.Append(id)), Get(id).Loc);
        if (effectiveCache.TryGetValue(id, out var cached))
        {
            if(validationRead is not null){
                string? current=id;
                while(current is not null){validationRead(current);current=Elements[current].Parent;}
            }
            return cached;
        }
        var e = Documents.ExactMemo?ExactDocumentReadMemo.Copy(Get(id)):JsonData.Clone(Get(id));
        if (e.Parent is not null)
        {
            var parent = Get(e.Parent, e.Kind, id, e.Loc);
            var p = Effective(parent.Id, [..stack, id]);
            if (e.Signature is not null && !e.Signature.Matches(p.Signature)) throw new BuildError("CONTRACT_MISMATCH", "Inherited function/implementation signature changed", e.Loc);
            if (e.Kind == "implementation" && e.Function != p.Function) throw new BuildError("IMPLEMENTATION_ID", "Implementation inheritance cannot change function identity", e.Loc);
            foreach (var (name, field) in e.Fields)
                if (p.Fields.TryGetValue(name, out var inherited) && (field.Cardinality != inherited.Cardinality || field.Kind != inherited.Kind || field.Type != inherited.Type))
                    throw new BuildError("SCHEMA_INHERITANCE", $"Inherited field {name} contract changed", field.Loc);
            e.Fields = Merge(p.Fields, e.Fields); e.Data = Merge(p.Data, e.Data);
            e.Values = Merge(p.Values, e.Values);
            // An inherited generic value must never look like a local grant.
            if (e.Values.TryGetValue(Element.ModInheritanceKey, out var flag) && flag.Origin != id)
                e.Values.Remove(Element.ModInheritanceKey);
            e.Provides = Merge(p.Provides, e.Provides); e.Requires = Merge(p.Requires, e.Requires);
            e.Defaults = Merge(p.Defaults, e.Defaults); e.Imports = Merge(p.Imports, e.Imports); e.Bodies = Merge(p.Bodies, e.Bodies); e.Options = Merge(p.Options, e.Options);
            e.Modules = [..p.Modules, ..e.Modules]; e.Includes = [..p.Includes, ..e.Includes]; e.Uses = [..p.Uses, ..e.Uses]; e.Contains = [..p.Contains, ..e.Contains];
            if (!e.DescriptionPresent) e.Description = p.Description;
            if (e.Tool is null && p.Tool is not null) { e.Tool = p.Tool; e.ToolOrigin = p.ToolOrigin ?? p.Id; }
        }
        effectiveCache[id] = e;
        return e;
    }
    public Element Signature(string id, FunctionSignature expected, string source, SourceLocation loc)
    {
        var fn = Get(id, "function", source, loc);
        if (!expected.Matches(fn.Signature)) throw new BuildError("CONTRACT_MISMATCH", $"Incompatible signature for {id}", loc);
        if (!Statistics.CheckedContracts.Contains(id)) Statistics.CheckedContracts.Add(id);
        if(!Statistics.CheckedContractConsumers.TryGetValue(id,out var consumers))Statistics.CheckedContractConsumers[id]=consumers=[];
        if(!consumers.Contains(source,StringComparer.Ordinal))consumers.Add(source);
        return fn;
    }
    public Element Implementation(string function, string implementation, string source, SourceLocation loc)
    {
        Get(function, "function", source, loc);
        var i = Effective(Get(implementation, "implementation", source, loc).Id);
        if (i.Function != function) throw new BuildError("IMPLEMENTATION_ID", $"{implementation} implements {i.Function}, not {function}", loc);
        Signature(function, i.Signature!, i.Id, i.Loc);
        foreach (var imported in i.Imports.Values)
        {
            Signature(imported.Id, imported.Signature, imported.Origin, imported.Loc);
            if (imported.Scope is not null)
            {
                var scope = Get(imported.Scope, source: imported.Origin, loc: imported.Loc);
                if (scope.Kind is "implementation" or "module" or "buildtarget") throw new BuildError("SCOPE_KIND", "Function import scope must be a consumer element", imported.Loc);
            }
        }
        return i;
    }
}

public sealed record BindingKey(string Owner, string Function);
public sealed class Binding(string owner, string function, string implementation)
{
    public string Owner { get; } = owner;
    public string Function { get; } = function;
    public string Implementation { get; } = implementation;
    public Dictionary<string, string[]> Imports { get; } = new(StringComparer.Ordinal);
}
public sealed record ModuleContract(Dictionary<string, RequiredFunction> Required, Dictionary<string, Dictionary<string, ElementReference>> Defaults);

public sealed class Planner(Registry registry, string target)
{
    public Registry Registry { get; } = registry;
    public string Target { get; } = target;
    public HashSet<string> Reached { get; } = new(StringComparer.Ordinal);
    public Dictionary<BindingKey, Binding> Bindings { get; } = [];
    public Dictionary<string, Element> Implementations { get; } = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ModuleContract> moduleCache = new(StringComparer.Ordinal);
    private readonly HashSet<string> structuralDone = new(StringComparer.Ordinal);
    private readonly HashSet<(string Id, bool Active, string? Consumer)> visited = [];

    public void Structural(string id, IReadOnlyList<string>? stack = null)
    {
        stack ??= [];
        if (stack.Contains(id)) throw new BuildError("STRUCTURAL_CYCLE", "Structural cycle: " + string.Join(" -> ", stack.Append(id)), Registry.Get(id).Loc);
        if (structuralDone.Contains(id)) return;
        var e = Registry.Get(id);
        List<ElementReference> edges = [..e.Contains, ..e.Includes.Select(x => x with { Kind = "module" }), ..e.Modules.Select(x => x with { Kind = "module" })];
        edges.AddRange(e.Fields.Values.Where(f => f.Kind == "compound").Select(f => new ElementReference(f.Type, f.Loc, f.Origin, "schema")));
        if (e.Parent is not null) edges.Insert(0, new(e.Parent, e.Loc, id, e.Kind));
        foreach (var edge in edges) { Registry.Get(edge.Id, edge.Kind, id, edge.Loc); Structural(edge.Id, [..stack, id]); }
        structuralDone.Add(id);
    }
    private static void CombineDefaults(Dictionary<string, Dictionary<string, ElementReference>> destination, Dictionary<string, Dictionary<string, ElementReference>> source)
    {
        foreach (var (fn, choices) in source)
        {
            if (!destination.TryGetValue(fn, out var values)) destination[fn] = values = new(StringComparer.Ordinal);
            foreach (var (id, provider) in choices) values[id] = provider;
        }
    }
    public ModuleContract Module(string id, IReadOnlyList<string>? stack = null)
    {
        stack ??= [];
        if (stack.Contains(id)) throw new BuildError("MODULE_CYCLE", "Module inclusion cycle: " + string.Join(" -> ", stack.Append(id)), Registry.Get(id).Loc);
        if (moduleCache.TryGetValue(id, out var cached)) return cached;
        var e = Registry.Effective(Registry.Get(id, "module").Id); Structural(id);
        var result = new ModuleContract(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        foreach (var child in e.Includes)
        {
            Registry.Get(child.Id, "module", child.Origin ?? id, child.Loc);
            var contract = Module(child.Id, [..stack, id]);
            foreach (var (fn, req) in contract.Required) result.Required[fn] = req;
            CombineDefaults(result.Defaults, contract.Defaults);
        }
        foreach (var (fn, contract) in e.Requires)
        {
            Registry.Signature(fn, contract.Signature, contract.Origin, contract.Loc); result.Required[fn] = contract;
        }
        foreach (var (fn, provider) in e.Defaults)
        {
            if (!result.Required.ContainsKey(fn)) throw new BuildError("MODULE_CONTRACT", $"Default {fn} is not required by module {id}", provider.Loc);
            Registry.Implementation(fn, provider.Id, provider.Origin ?? id, provider.Loc);
            if (!result.Defaults.TryGetValue(fn, out var choices)) result.Defaults[fn] = choices = new(StringComparer.Ordinal);
            choices[provider.Id] = provider;
        }
        moduleCache[id] = result; return result;
    }
    public ModuleContract ModulesFor(string owner)
    {
        var result = new ModuleContract(new(StringComparer.Ordinal), new(StringComparer.Ordinal));
        foreach (var reference in Registry.Effective(owner).Modules)
        {
            Registry.Get(reference.Id, "module", reference.Origin ?? owner, reference.Loc);
            var contract = Module(reference.Id);
            foreach (var (fn, req) in contract.Required) result.Required[fn] = req;
            CombineDefaults(result.Defaults, contract.Defaults);
        }
        return result;
    }
    public void Visit(string id, string? expected = null, string? source = null, SourceLocation? loc = null, bool active = true, string? consumer = null)
    {
        var e = Registry.Get(id, expected, source, loc);
        if (!visited.Add((id, active, e.Kind is "implementation" or "module" ? consumer : null))) return;
        Reached.Add(id); Structural(id); var effective = Registry.Effective(id);
        if (effective.Signature is not null) foreach (string type in InformationStructs.SignatureTypes(effective.Signature))
        {
            var information = InformationStructs.Resolve(Registry, type, id);
            Visit(information.Id, information.Kind == "reference" ? "schema" : information.Kind, id, effective.Loc, false);
        }
        foreach (var reference in SchemaContracts.Validate(Registry, id))
            Visit(reference.Id, reference.Kind, reference.Origin ?? id, reference.Loc, false);
        string? scope = e.Kind is "implementation" or "module" or "buildtarget" ? consumer : id;
        if (active && e.Kind == "implementation")
        {
            effective = Registry.Implementation(effective.Function!, id, id, effective.Loc);
            if (!effective.Bodies.ContainsKey(Target) && !effective.Bodies.ContainsKey("common"))
                throw new BuildError("MISSING_TARGET_IMPLEMENTATION", $"{id} has neither {Target} nor common body", effective.Loc);
            Implementations[id] = effective;
            Visit(effective.Function!, "function", id, effective.Loc, false);
            foreach (var imported in effective.Imports.Values)
            {
                string importScope = imported.Scope ?? scope ?? throw new BuildError("IMPLEMENTATION_SCOPE",
                    $"Directly included implementation {id} has no consumer scope for {imported.Id}; declare 'in Namespace::Consumer' on the import", imported.Loc);
                Visit(imported.Id, "function", imported.Origin, imported.Loc, false);
                if (imported.Scope is not null) Visit(importScope, source: imported.Origin, loc: imported.Loc);
                Bind(importScope, imported.Id);
            }
        }
        if (e.Parent is not null) Visit(e.Parent, e.Kind, id, e.Loc, false);
        foreach (var reference in effective.Uses.Concat(effective.Contains))
        {
            // Direct implementation edges select executable code even when the
            // containing declaration was reached as module/contract metadata.
            Visit(reference.Id, reference.Kind, reference.Origin ?? id, reference.Loc,
                reference.Kind == "implementation" || (active && reference.Kind != "function"), scope);
            if (active && reference.Kind == "function")
                Bind(scope ?? throw new BuildError("IMPLEMENTATION_SCOPE", $"No consumer scope for function use in {id}", reference.Loc), reference.Id);
        }
        foreach (var reference in effective.Modules.Concat(effective.Includes)) Visit(reference.Id, "module", reference.Origin ?? id, reference.Loc, false, scope);
        foreach (var (fn, provider) in effective.Provides) ResolveProvider(fn, provider.Id, provider.Origin ?? id, provider.Loc);
        if (e.Kind == "module") Module(id);
        else if (active && e.Kind is not ("implementation" or "buildtarget")) foreach (string fn in ModulesFor(id).Required.Keys) Bind(id, fn);
    }
    // Only an explicit object override of a required slot can name a public
    // function. A raw implementation still has to implement its own nominal ABI.
    internal Element ResolveProvider(string slot, string provider, string source, SourceLocation loc)
    {
        // Preserve the normal fast path, including the original diagnostics for missing locators.
        int separator = provider.IndexOf("::", StringComparison.Ordinal);
        if (separator < 0 || !Registry.Packs.TryGetValue(provider[..separator], out var pack) ||
            !pack.Elements.TryGetValue(provider[(separator + 2)..], out var locator) || locator.Kind != "function")
            return Registry.Implementation(slot, provider, source, loc);
        var candidate = Registry.Get(provider, "function", source, loc);
        var contract = Registry.Get(slot, "function", source, loc);
        var owner = Registry.Get(source, "object");
        var frame = BlueprintAsync.Frame(contract);
        // A self-supplying frame contract may also be required by a module.
        // Its global binding remains the default outside that receiver.
        if (slot == provider || contract.Parent != null ||
            contract.Provides.Count != 0 && (frame == null || contract.Provides.Count != 1 || !contract.Provides.ContainsKey(slot)) ||
            !owner.Provides.TryGetValue(slot, out var selection) || selection.Id != provider ||
            !ModulesFor(source).Required.ContainsKey(slot) || candidate.Parent != null ||
            candidate.Modules.Count != 0 || candidate.Includes.Count != 0 || candidate.Uses.Count != 0 ||
            candidate.Contains.Count != 0 || candidate.Imports.Count != 0 ||
            candidate.Provides.Count != 1 || !candidate.Provides.TryGetValue(provider, out var link) ||
            !contract.Signature!.Matches(candidate.Signature) ||
            BlueprintAsync.Has(contract) && frame == null ||
            !System.Text.Json.Nodes.JsonNode.DeepEquals(BlueprintAsync.Read(contract), BlueprintAsync.Read(candidate)) ||
            frame != null && candidate.Signature!.Format() != contract.Signature.Format() ||
            contract.Signature.Args.Zip(candidate.Signature!.Args).Any(p=>p.First.IsOut && p.First.Name!=p.Second.Name) ||
            BlueprintExecutionBranches.Has(contract) || BlueprintExecutionBranches.Has(candidate))
            throw new BuildError("MODULE_CONTRACT", $"Incompatible public provider {provider} for {slot}", loc);
        // Follow only self-contained, nominal public imports. In particular,
        // no inherited receiver or ambient slot may satisfy a donor dependency.
        var path = new HashSet<string>(StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var work = new Stack<(Element Feature, bool Exit)>();
        work.Push((candidate, false));
        while(work.TryPop(out var item))
        {
            var f = item.Feature;
            if(item.Exit){path.Remove(f.Id);done.Add(f.Id);continue;}
            if(done.Contains(f.Id))continue;
            if(!path.Add(f.Id) || f.Parent!=null || f.Modules.Count!=0 || f.Includes.Count!=0 ||
               f.Uses.Count!=0 || f.Contains.Count!=0 || f.Requires.Count!=0 || f.Defaults.Count!=0 ||
               f.Imports.Count!=0 || f.Provides.Count!=1 || !f.Provides.TryGetValue(f.Id,out var chosen) ||
               f.Values.Keys.Any(k=>k!=BlueprintAsync.Metadata&&
                   !(k=="frameSafe"&&BlueprintAsync.FrameSafeCalculation(f))&&
                   !(k=="editorName"&&f.Values[k].Value.ValueKind==System.Text.Json.JsonValueKind.String)) || BlueprintExecutionBranches.Has(f) ||
               BlueprintAsync.Has(f)!=(frame!=null) || BlueprintAsync.Frame(f)!=frame)
                throw new BuildError("MODULE_CONTRACT", $"Invalid dependency for {provider}", loc);
            var impl = Registry.Implementation(f.Id,chosen.Id,f.Id,chosen.Loc);
            if(impl.Parent!=null || impl.Uses.Count!=0 || impl.Contains.Count!=0 ||
               impl.Modules.Count!=0 || impl.Provides.Count!=0 || PackPaths.Namespace(impl.Id)!=PackPaths.Namespace(f.Id) ||
               impl.Bodies.Values.Any(v=>v.SourceKind!="blueprint" && (frame!=null || v.SourceKind!="csharp")))
                throw new BuildError("MODULE_CONTRACT", $"Unsupported public implementation for {provider}",loc);
            work.Push((f,true));
            foreach(var import in impl.Imports.Values){
                if(import.Scope!=null)throw new BuildError("MODULE_CONTRACT","A scoped receiver cannot be rebound implicitly",import.Loc);
                work.Push((Registry.Get(import.Id,"function",impl.Id,import.Loc),false));
            }
        }
        return Registry.Implementation(provider,link.Id,provider,link.Loc);
    }
    public void Bind(string owner, string function)
    {
        var key = new BindingKey(owner, function);
        if (Bindings.ContainsKey(key)) return;
        var ownerElement = Registry.Effective(owner); var fn = Registry.Get(function, "function"); var functionElement = Registry.Effective(function);
        ElementReference provider; string source;
        if (ownerElement.Provides.TryGetValue(function, out var declared) || functionElement.Provides.TryGetValue(function, out declared))
        {
            provider = declared; source = declared.Origin ?? (ownerElement.Provides.ContainsKey(function) ? owner : function);
        }
        else
        {
            var choices = new Dictionary<string, ElementReference>(StringComparer.Ordinal);
            if (ModulesFor(owner).Defaults.TryGetValue(function, out var defaults)) foreach (var item in defaults) choices[item.Key] = item.Value;
            if (owner != function && ModulesFor(function).Defaults.TryGetValue(function, out defaults)) foreach (var item in defaults) choices[item.Key] = item.Value;
            if (choices.Count == 0) throw new BuildError("MISSING_IMPLEMENTATION", $"No implementation for {function} in scope {owner}", fn.Loc);
            if (choices.Count > 1) throw new BuildError("DEFAULT_CONFLICT", $"Conflicting defaults for {function} in {owner}: {string.Join(", ", choices.Keys.Order(StringComparer.Ordinal))}", ownerElement.Loc);
            provider = choices.Values.Single(); source = provider.Id;
        }
        var impl = ResolveProvider(function, provider.Id, source, provider.Loc);
        if (!impl.Bodies.ContainsKey(Target) && !impl.Bodies.ContainsKey("common")) throw new BuildError("MISSING_TARGET_IMPLEMENTATION", $"{impl.Id} has neither {Target} nor common body", impl.Loc);
        var node = new Binding(owner, function, impl.Id);
        Bindings[key] = node;
        Visit(owner); Visit(function, "function", active: false); // Imports of a referenced function stay in its original public scope.
        string consumer = impl.Function == function ? owner : impl.Function!;
        Visit(impl.Id, "implementation", consumer: consumer);
        foreach (var (alias, imported) in impl.Imports)
        {
            string scope = imported.Scope ?? consumer;
            Visit(imported.Id, "function", imported.Origin, imported.Loc, false);
            if (imported.Scope is not null) Visit(scope, source: imported.Origin, loc: imported.Loc);
            Bind(scope, imported.Id); node.Imports[alias] = [scope, imported.Id];
        }
    }
    public Planner Plan()=>Plan(null);
    public Planner Plan(IReadOnlySet<string>? omittedAlways)
    {
        var p = Registry.Project;
        if (p.Entry is null) throw new BuildError("MISSING_ENTRY", "ProjectPack must declare an entry function", p.Loc);
        var entry = Registry.Get(p.Entry, "function", p.Namespace + "::<project>", p.Loc);
        if (entry.Signature!.Args.Count != 0 || entry.Signature.Return is not ("int" or "void")) throw new BuildError("ENTRY_CONTRACT", "Entry contract must be () -> int or () -> void", entry.Loc);
        // Explicit scene-only root selection: remove only declared local
        // object Always roots. All normal entry/import/schema/module edges
        // remain authoritative, and visits can still reach an omitted root.
        if (omittedAlways is not null)
            foreach (var id in omittedAlways)
                if (!p.Always.Any(r=>r.Id==id) || PackPaths.Namespace(id)!=p.Namespace || Registry.Get(id).Kind!="object")
                    throw new BuildError("SCENE_ROOT", "Only explicit local object Always roots can be omitted", p.Loc);
        Bind(p.Entry, p.Entry);
        foreach (var reference in p.Always)
        {
            if (omittedAlways?.Contains(reference.Id)==true) continue;
            Visit(reference.Id, source: p.Namespace + "::<project>", loc: reference.Loc);
            if (Registry.Get(reference.Id).Kind == "function") Bind(reference.Id, reference.Id);
        }
        return this;
    }
}
