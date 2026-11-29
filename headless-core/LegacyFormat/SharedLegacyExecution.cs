using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using NewCore = global::Confectory.Headless.Core;

namespace Confectory.Headless.Legacy;

public sealed record SharedLegacyBinary(string Id, string Name, string Role, string Owner, string Hash);
public sealed record SharedLegacyClosure(string Id, string Function, string Target, string Entry,
    string[] Parameters, string ReturnType, SharedLegacyBinary[] Binaries,
    string? Module = null, string? Owner = null, SharedModuleSlot[]? Slots = null);
public sealed record SharedModuleSlot(string Function, string Implementation, string[] Parameters, string ReturnType);
public sealed record SharedLegacyCompilation(bool Success, string Diagnostics, SharedLegacyClosure? Closure,
    int CompilerInvocations, string[] BuiltOwners, int TargetCompileRequests = 0);

public sealed partial class LegacyWorkspace
{
    // The selected closure is explicit; the legacy planner supplies the binding
    // semantics, not a new provider fallback. The older typed ABI is unchanged.
    public SharedLegacyCompilation CompileShared(string function, string target) =>
        CompileSharedCore(function, target, null);

    // The consumer is an existing declared object, not an invented runtime
    // scope. The selected Module must actually be attached to its effective object.
    public SharedLegacyCompilation CompileModule(string owner, string module, string target) =>
        CompileSharedCore(owner, target, module);

    private SharedLegacyCompilation CompileSharedCore(string function, string target, string? module)
    {
        lock (gate)
        {
            var read = Read();
            var registry = read.Registry!;
            string project = registry.Project.Namespace + "::<project>";
            if (!registry.Project.Targets.TryGetValue(target, out var targetRef))
                throw new InvalidOperationException("Target is not declared");
            _ = registry.Get(targetRef.Id, "buildtarget", project, targetRef.Loc);
            var planner = new Planner(registry, target);
            Element? entry = null;
            SharedModuleSlot[]? slots = null;
            string? moduleOrigin = null;
            if (module is null)
            {
                entry = registry.Get(function, "function", project);
                planner.Bind(function, function);
            }
            else
            {
                var owner = registry.Effective(registry.Get(function, "object", project).Id);
                // Effective() preserves origins through the original inheritance
                // rules; a child need not redeclare the parent's attachment.
                var attachment = owner.Modules.FirstOrDefault(m => m.Id == module);
                if (attachment is null || owner.Uses.Any(u => u.Kind != "schema") ||
                    owner.Contains.Count != 0 || owner.Includes.Count != 0)
                    throw new InvalidOperationException("Effective module attachment required; non-schema structural object uses remain unsupported");
                moduleOrigin = attachment.Origin ?? owner.Id;
                _ = registry.Get(module, "module", moduleOrigin, attachment.Loc);
                var required = planner.Module(module).Required.Keys.Order(StringComparer.Ordinal).ToArray();
                if (required.Length == 0 || required.Length > 32)
                    throw new InvalidOperationException("Module requires one to 32 function slots");
                foreach (string slot in required) planner.Bind(owner.Id, slot);
                slots = required.Select(slot =>
                {
                    var fn = registry.Get(slot, "function");
                    return new SharedModuleSlot(slot, planner.Bindings[new(owner.Id, slot)].Implementation,
                        fn.Signature!.Args.Select(p => p.Type).ToArray(), fn.Signature.Return);
                }).ToArray();
            }
            if (planner.Bindings.Count > 32) throw new InvalidOperationException("Selected binding count exceeds shared execution scope");
            var nodes = planner.Bindings.OrderBy(p => p.Key.Owner, StringComparer.Ordinal).ThenBy(p => p.Key.Function, StringComparer.Ordinal).ToArray();
            // Live ObjectModel handles are ordinary CLR references only inside
            // an explicit selected function session, never JSON values.
            bool objectSession = module is null && nodes.Any(n => n.Value.Function == "Confectory.ObjectModel::Create");
            if (entry is not null && entry.Signature!.Args.Select(p => p.Type).Append(entry.Signature.Return).Any(LiveObjectType))
                throw new InvalidOperationException("Live object values cannot cross the JSON entry boundary");
            var functions = new Dictionary<string, Element>(StringComparer.Ordinal);
            var implementations = new Dictionary<string, Element>(StringComparer.Ordinal);
            foreach (var (_, binding) in nodes)
            {
                var fn = registry.Get(binding.Function, "function");
                var impl = registry.Get(binding.Implementation, "implementation");
                if (!Direct(fn) || !DirectImplementation(impl) || fn.Provides.Keys.Any(id => id != fn.Id) ||
                    (module is null && (!fn.Provides.TryGetValue(fn.Id, out var declared) || declared.Id != impl.Id)) ||
                    impl.Provides.Count != 0 || impl.Imports.Values.Any(i => i.Scope is not null))
                    throw new InvalidOperationException("Unsupported shared function or implementation shape; inheritance, scoped imports and structural function bindings remain outside this slice");
                CheckSignature(fn.Signature!, objectSession, fn.Id == "Confectory.ObjectModel::Create");
                functions[fn.Id] = fn;
                implementations[impl.Id] = impl;
            }
            // Reject recursive import graphs in this bounded slice.
            var visiting = new HashSet<BindingKey>();
            var done = new HashSet<BindingKey>();
            void Visit(BindingKey key)
            {
                if (done.Contains(key)) return;
                if (!visiting.Add(key)) throw new InvalidOperationException("Recursive import closure is unsupported");
                foreach (var imported in planner.Bindings[key].Imports.Values)
                    Visit(new(imported[0], imported[1]));
                visiting.Remove(key); done.Add(key);
            }
            if (slots is null) Visit(new(function, function));
            else foreach (var slot in slots) Visit(new(function, slot.Function));
            // Planner may visit other attached module requirements. Validate
            // all selected bindings, including those not exposed as slots.
            foreach (var node in nodes) Visit(node.Key);

            var definitions = new Dictionary<string, InformationStructs.Definition>(StringComparer.Ordinal);
            void ObserveSignature(FunctionSignature sig, string origin)
            {
                foreach (string type in sig.Args.Select(p => p.Type).Append(sig.Return).Where(t => !Primitive(t) && t != "void" && !LiveObjectType(t)))
                    foreach (var def in InformationStructs.ResolveAll(registry, type, origin))
                    {
                        if (def.Kind is not ("schema" or "enum" or "module") || def.Fields.Any(f => !Primitive(f.Type)) ||
                            def.PublicContracts?.Count > 0)
                            throw new InvalidOperationException("Unsupported shared nominal layout");
                        definitions[def.ClrType] = def;
                    }
            }
            if (module is not null)
            {
                foreach (var definition in InformationStructs.Closure(registry, module, moduleOrigin))
                {
                    if (definition.Kind is not ("schema" or "enum" or "module") ||
                        definition.Fields.Any(f => !Primitive(f.Type)) || definition.PublicContracts?.Count > 0)
                        throw new InvalidOperationException("Unsupported module nominal layout");
                    definitions[definition.ClrType] = definition;
                }
            }
            foreach (var fn in functions.Values) ObserveSignature(fn.Signature!, fn.Id);
            foreach (var impl in implementations.Values)
            {
                ObserveSignature(impl.Signature!, impl.Id);
                foreach (var imported in impl.Imports.Values) ObserveSignature(imported.Signature, imported.Origin);
            }
            // Module interface contracts may be generated, but live module
            // instance transport is deliberately not an entry JSON contract.
            var outerTypes = entry is not null
                ? entry.Signature!.Args.Select(p => p.Type).Append(entry.Signature.Return)
                : slots!.SelectMany(s => s.Parameters.Append(s.ReturnType));
            if (outerTypes.Any(LiveObjectType))
                throw new InvalidOperationException("Live object values cannot cross the JSON entry boundary");
            if (outerTypes.Any(t => definitions.TryGetValue(t, out var d) && d.Kind == "module"))
                throw new InvalidOperationException("Module interface values cannot cross the JSON entry boundary");

            var groups = new Dictionary<string, Dictionary<string,string>>(StringComparer.Ordinal);
            var dependencies = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            void Add(string owner, string name, string text)
            {
                if (!groups.TryGetValue(owner, out var group)) { groups[owner] = group = new(StringComparer.Ordinal); dependencies[owner] = new(StringComparer.Ordinal); }
                group.Add(name, text);
            }
            void Depend(string owner, string other) { if (owner != other) dependencies[owner].Add(other); }
            foreach (var def in definitions.Values)
                Add(PackPaths.Namespace(def.Id), Generation.Symbol(def.Id) + ".cs", def.Source);
            foreach (var fn in functions.Values)
                Add(PackPaths.Namespace(fn.Id), Generation.Symbol(fn.Id) + ".cs", Generation.ContractSource(fn));
            foreach (var def in definitions.Values)
                foreach (var dep in def.Dependencies ?? [])
                    Depend(PackPaths.Namespace(def.Id), PackPaths.Namespace(dep.Id));
            foreach (var fn in functions.Values)
                foreach (string type in InformationStructs.SignatureTypes(fn.Signature!))
                    Depend(PackPaths.Namespace(fn.Id), PackPaths.Namespace(definitions[type].Id));

            string directory = Path.Combine(root, "shared-execution");
            RequireUnlinked(directory); Directory.CreateDirectory(directory);
            var compiler = new NewCore.RoslynCompiler();
            string fingerprint = compiler.Fingerprint();
            var binaries = new Dictionary<string, SharedLegacyBinary>(StringComparer.Ordinal);
            var built = new List<string>();
            string PathFor(SharedLegacyBinary item) => Path.Combine(directory, item.Name + ".dll");
            int targetRequests = 0, targetSuccesses = 0;
            SharedLegacyBinary Build(string role, string owner, Dictionary<string,string> sources, IEnumerable<SharedLegacyBinary> refs, string? evidence = null, JsonArray? nodeSources = null, TargetTool? nodeTool = null)
            {
                var references = refs.DistinctBy(r => r.Id).OrderBy(r => r.Id, StringComparer.Ordinal).ToArray();
                string id = JsonData.Digest(new { profile = "legacy-shared-v1", role, owner, fingerprint,
                    sources = sources.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray(), refs = references.Select(r => new { r.Id, r.Hash }) });
                if (evidence is not null) id = JsonData.Digest(new { id, evidence });
                if (binaries.TryGetValue(id, out var present)) return present;
                string name = "HC_" + id;
                string path = Path.Combine(directory, name + ".dll");
                RequireUnlinked(path);
                if (state.SharedBinaries.TryGetValue(id, out var prior) && File.Exists(path) &&
                    prior.Name == name && JsonData.HashBytes(File.ReadAllBytes(path)) == prior.Hash)
                    return binaries[id] = prior;
                foreach (var reference in references)
                {
                    RequireUnlinked(PathFor(reference));
                    if (JsonData.HashBytes(File.ReadAllBytes(PathFor(reference))) != reference.Hash)
                        throw new IOException("Shared reference changed before compilation");
                }
                byte[] bytes;
                if (nodeSources is null)
                {
                    var result = compiler.CompileLibrary(sources, name, references.Select(PathFor).ToArray(), directory, fingerprint);
                    if (!result.Success) throw new SharedBuildFailure(result.Diagnostics);
                    bytes = result.Assembly!;
                }
                else
                {
                    // Preserve the original target's node syntax, reserved
                    // identifiers and mapping checks, using the unique name
                    // before emission rather than patching a pack DLL.
                    string scratch = Path.Combine(directory, Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(scratch);
                    try
                    {
                        var files = sources.Select(pair =>
                        {
                            string file = Path.Combine(scratch, pair.Key);
                            File.WriteAllText(file, pair.Value); return file;
                        }).ToArray();
                        targetRequests++;
                        var result = nodeTool!.Invoke("compile-pack", new { output = scratch, name, sources = files,
                            references = references.Select(PathFor).ToArray(), blueprintNodes = nodeSources });
                        targetSuccesses++;
                        string emitted = PackPaths.Owned(scratch, result["artifacts"]!["assembly"]!.ToString());
                        if (emitted != Path.Combine(scratch, name + ".dll") ||
                            AssemblyName.GetAssemblyName(emitted).Name != name)
                            throw new IOException("Unexpected authored-node implementation identity");
                        bytes = File.ReadAllBytes(emitted);
                    }
                    catch (BuildError error) when (error.Diagnostic.Code == "TARGET_FAILURE")
                    { throw new SharedBuildFailure(error.Message); }
                    finally { Directory.Delete(scratch, true); }
                }
                string hash = JsonData.HashBytes(bytes);
                if (state.SharedBinaries.TryGetValue(id, out var old) && old.Hash != hash)
                    throw new IOException("Existing immutable binary could not be reproduced");
                string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    { output.Write(bytes); output.Flush(true); }
                    File.Move(temp, path, overwrite: true);
                }
                finally { if (File.Exists(temp)) File.Delete(temp); }
                built.Add(role + ":" + owner);
                return binaries[id] = new(id, name, role, owner, hash);
            }
            try
            {
                var packBinaries = new Dictionary<string, SharedLegacyBinary>(StringComparer.Ordinal);
                var active = new HashSet<string>(StringComparer.Ordinal);
                SharedLegacyBinary Pack(string owner)
                {
                    if (packBinaries.TryGetValue(owner, out var current)) return current;
                    if (!active.Add(owner)) throw new InvalidOperationException("Cyclic selected pack-contract assembly references are unsupported");
                    foreach (var dep in dependencies[owner].Order(StringComparer.Ordinal)) _ = Pack(dep);
                    var refs = new HashSet<string>(StringComparer.Ordinal);
                    void Reach(string pack) { foreach (var dep in dependencies[pack]) if (refs.Add(dep)) Reach(dep); }
                    Reach(owner);
                    var result = Build("contract", owner, groups[owner], refs.Select(dep => packBinaries[dep]));
                    active.Remove(owner); return packBinaries[owner] = result;
                }
                foreach (var owner in groups.Keys.Order(StringComparer.Ordinal)) _ = Pack(owner);
                var implBinaries = new List<SharedLegacyBinary>();
                TargetTool? blueprintTool = null;
                foreach (var impl in implementations.Values.OrderBy(e => e.Id, StringComparer.Ordinal))
                {
                    string selected = impl.Bodies.ContainsKey(target) ? target : "common";
                    if (!impl.Bodies.TryGetValue(selected, out var body) || body.SourceKind is not ("csharp" or "blueprint"))
                        throw new InvalidOperationException("Selected C# or bounded Blueprint body required");
                    string path = PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
                    string code;
                    string? evidence = null;
                    JsonArray? nodeSources = null;
                    if (body.SourceKind == "blueprint")
                    {
                        if (module is not null || !OperatingSystem.IsLinux())
                            throw new InvalidOperationException("Independent Blueprint compilation is verified only for Linux function closures");
                        var lowered = SharedBlueprint.Lower(read, impl, body, path, target,
                            blueprintTool ??= new TargetTool(registry, target));
                        code = lowered.Code; evidence = lowered.Evidence; nodeSources = lowered.NodeSources;
                    }
                    else code = Generation.ImplementationSource(impl, LegacyRead.Decode(read.Read(path)), path);
                    var refs = new HashSet<string>(StringComparer.Ordinal);
                    void Reach(string owner)
                    {
                        if (!packBinaries.ContainsKey(owner) || !refs.Add(owner)) return;
                        foreach (string dep in dependencies[owner]) Reach(dep);
                    }
                    Reach(PackPaths.Namespace(impl.Id));
                    Reach(PackPaths.Namespace(impl.Function!));
                    foreach (var imported in impl.Imports.Values) Reach(PackPaths.Namespace(imported.Id));
                    implBinaries.Add(Build("implementation", impl.Id, new() { ["Body.cs"] = code }, refs.Select(owner => packBinaries[owner]), evidence, nodeSources, blueprintTool));
                }
                var link = Build("link", function, new() { ["Link.cs"] = SharedLink(nodes, entry, module, function, slots, registry) }, packBinaries.Values.Concat(implBinaries));
                if (blueprintTool is not null && new TargetTool(registry, target).Identity != blueprintTool.Identity)
                    throw new IOException("Blueprint target identity changed before publication");
                read.VerifySources();
                var closureBinaries = binaries.Values.OrderBy(b => b.Id, StringComparer.Ordinal).ToArray();
                foreach (var binary in closureBinaries)
                {
                    RequireUnlinked(PathFor(binary));
                    if (JsonData.HashBytes(File.ReadAllBytes(PathFor(binary))) != binary.Hash)
                        throw new IOException("Shared binary changed before publication");
                }
                string closureId = module is null
                    ? JsonData.Digest(new { function, target, entry = link.Id, binaries = closureBinaries })
                    : JsonData.Digest(new { owner = function, module, target, entry = link.Id, slots, binaries = closureBinaries });
                var closure = new SharedLegacyClosure(closureId, function, target, link.Name,
                    entry?.Signature!.Args.Select(p => p.Type).ToArray() ?? [], entry?.Signature!.Return ?? "void",
                    closureBinaries, module, module is null ? null : function, slots);
                var next = Clone();
                foreach (var binary in closureBinaries) next.SharedBinaries[binary.Id] = binary;
                next.SharedClosures[closure.Id] = closure;
                Persist(next);
                // A receipt exposed to caller code must not alias the in-memory
                // persisted arrays used for future explicit execution.
                var detached = JsonSerializer.Deserialize<SharedLegacyClosure>(JsonSerializer.SerializeToUtf8Bytes(closure))!;
                return new(true, "", detached, compiler.Invocations + targetSuccesses, built.ToArray(), targetRequests);
            }
            catch (SharedBuildFailure error) { return new(false, error.Message, null, compiler.Invocations + targetSuccesses, built.ToArray(), targetRequests); }
        }
    }

    private sealed class SharedBuildFailure(string message) : Exception(message);
    private static bool DirectImplementation(Element e) => e.Signature is not null && e.Parent is null &&
        e.Modules.Count == 0 && e.Includes.Count == 0 && e.Uses.Count == 0 && e.Contains.Count == 0 &&
        e.Values.Count == 0 && e.Requires.Count == 0 && e.Defaults.Count == 0;
    private static bool LiveObjectType(string type) => type is "object" or "object[]" or "string[]";
    private static void CheckSignature(FunctionSignature signature, bool internalObjects, bool create)
    {
        if (signature.Args.Count > 32 || signature.Args.Any(p => p.Mode is not null))
            throw new InvalidOperationException("Unsupported shared parameter mode or count");
        foreach (string type in signature.Args.Select(p => p.Type).Append(signature.Return))
            if (!Primitive(type) && type != "void" && !(internalObjects && (type == "object" || create && LiveObjectType(type))) && (!InformationStructs.IsType(type) ||
                InformationReferences.IsType(type) || type.EndsWith("[]", StringComparison.Ordinal)))
                throw new InvalidOperationException("Unsupported shared signature type: " + type);
    }

    private static string SharedLink(KeyValuePair<BindingKey, Binding>[] nodes, Element? entry,
        string? module, string owner, SharedModuleSlot[]? slots, Registry registry)
    {
        var text = new StringBuilder();
        foreach (var (key, node) in nodes)
        {
            string name = Generation.BindingSymbol(key);
            string impl = Generation.Implementation(node.Implementation);
            text.AppendLine($"internal sealed class {name}Imports : {impl}.IImports {{");
            foreach (var (alias, imported) in node.Imports.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                string importedName = Generation.BindingSymbol(new(imported[0], imported[1]));
                text.AppendLine($"public {Generation.Interface(imported[1])} {alias} => {importedName}.Create();");
            }
            text.AppendLine("}");
            text.AppendLine($"internal static class {name} {{ public static {Generation.Interface(node.Function)} Create() => new {impl}(new {name}Imports()); }}");
        }
        if (module is not null)
        {
            string type = InformationStructs.Type(module);
            text.AppendLine($"internal sealed class BoundModule : {type} {{");
            foreach (var slot in slots!)
            {
                var signature = registry.Get(slot.Function, "function").Signature!;
                string args = string.Join(", ", signature.Args.Select(p => p.Name));
                string pars = string.Join(", ", signature.Args.Select(p => p.Declaration()));
                string binding = Generation.BindingSymbol(new(owner, slot.Function));
                text.AppendLine($"public {signature.Return} {ModuleInterfaces.Member(slot.Function)}({pars}) => {binding}.Create().Invoke({args});");
            }
            text.AppendLine("}");
            text.AppendLine("public static class SharedLegacyEntry {");
            foreach (var slot in slots!)
            {
                var signature = registry.Get(slot.Function, "function").Signature!;
                string args = string.Join(", ", signature.Args.Select(p => p.Name));
                string pars = string.Join(", ", signature.Args.Select(p => p.Declaration()));
                string method = ModuleInterfaces.Member(slot.Function);
                // Dispatch through the generated interface, not an unrelated
                // reflection shortcut to the chosen implementation.
                text.AppendLine($"public static {signature.Return} {method}({pars}) => (({type})new BoundModule()).{method}({args});");
            }
            text.AppendLine("}");
            return text.ToString();
        }
        string parameters = string.Join(", ", entry!.Signature!.Args.Select(p => p.Declaration()));
        string arguments = string.Join(", ", entry.Signature.Args.Select(p => p.Name));
        string root = Generation.BindingSymbol(new(entry.Id, entry.Id));
        text.AppendLine($"public static class SharedLegacyEntry {{ public static {entry.Signature.Return} Invoke({parameters}) => {root}.Create().Invoke({arguments}); }}");
        return text.ToString();
    }

    public TypedLegacyResult RunShared(string closureId, JsonElement arguments) =>
        RunSharedCore(closureId, arguments, null);

    public TypedLegacyResult RunModule(string closureId, string function, JsonElement arguments) =>
        RunSharedCore(closureId, arguments, function);

    private TypedLegacyResult RunSharedCore(string closureId, JsonElement arguments, string? slot)
    {
        lock (gate)
        {
            _ = Read();
            if (!state.SharedClosures.TryGetValue(closureId, out var closure))
                throw new InvalidOperationException("Explicit successful shared closure required");
            if ((slot is null) != (closure.Module is null))
                throw new InvalidOperationException("Use the execution API matching the selected closure");
            var selected = slot is null ? null : (closure.Slots?.SingleOrDefault(s => s.Function == slot)
                ?? throw new InvalidOperationException("Function is not a slot in this module closure"));
            string[] parameters = selected?.Parameters ?? closure.Parameters;
            string returnType = selected?.ReturnType ?? closure.ReturnType;
            if (arguments.ValueKind != JsonValueKind.Array || arguments.GetArrayLength() != parameters.Length)
                throw new ArgumentException("Exact positional JSON argument array required");
            string directory = Path.Combine(root, "shared-execution");
            RequireUnlinked(directory);
            var assemblies = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var item in closure.Binaries)
            {
                if (item.Name != "HC_" + item.Id || item.Id.Length != 64 || item.Id.Any(c => !char.IsAsciiHexDigit(c)))
                    throw new InvalidDataException("Invalid shared binary identifier");
                string path = Path.Combine(directory, item.Name + ".dll");
                RequireUnlinked(path);
                byte[] bytes = File.ReadAllBytes(path);
                if (JsonData.HashBytes(bytes) != item.Hash) throw new InvalidDataException("Shared binary integrity failure");
                assemblies.Add(item.Name, bytes);
            }
            var context = new SharedContext(assemblies);
            try
            {
                var method = context.LoadFromAssemblyName(new AssemblyName(closure.Entry))
                    .GetType("SharedLegacyEntry", true)!.GetMethod(slot is null ? "Invoke" : ModuleInterfaces.Member(slot), BindingFlags.Public | BindingFlags.Static)!;
                var types = method.GetParameters().Select(p => p.ParameterType).ToArray();
                if (!types.Select(TypeName).SequenceEqual(parameters) || TypeName(method.ReturnType) != returnType)
                    throw new InvalidDataException("Shared entry signature mismatch");
                var values = types.Select((t, i) => DecodeArgument(t, arguments[i])).ToArray();
                return new(closure.Id, EncodeResult(method.ReturnType, method.Invoke(null, values)));
            }
            finally { context.Unload(); }
        }
    }

    private sealed class SharedContext(Dictionary<string, byte[]> binaries) : AssemblyLoadContext("LegacyShared", isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            if (name.Name is null) return null;
            if (!binaries.TryGetValue(name.Name, out var bytes))
            {
                if (name.Name.StartsWith("HC_", StringComparison.Ordinal))
                    throw new FileNotFoundException("Shared assembly is not part of the selected closure", name.Name);
                return null;
            }
            using var stream = new MemoryStream(bytes, writable: false);
            var assembly = LoadFromStream(stream);
            if (!AssemblyName.ReferenceMatchesDefinition(name, assembly.GetName()))
                throw new InvalidDataException("Shared assembly identity mismatch");
            return assembly;
        }
    }
}
