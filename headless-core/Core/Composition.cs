using System.Text;
using System.Text.Json;

namespace Confectory.Headless.Core;

public sealed partial class Project
{
    public void RegisterPack(PackDefinition pack, long expectedRevision) => Change(expectedRevision, next =>
    {
        QualifiedId.CheckNamespace(pack.Namespace);
        if (string.IsNullOrWhiteSpace(pack.Version)) throw new ArgumentException("Pack version required");
        foreach (var (dependency, version) in pack.Dependencies)
        {
            QualifiedId.CheckNamespace(dependency);
            if (dependency == pack.Namespace || string.IsNullOrWhiteSpace(version)) throw new ArgumentException("Invalid dependency");
        }
        if (!next.Packs.TryAdd(pack.Namespace, pack with { Dependencies = new(pack.Dependencies, StringComparer.Ordinal) }))
            throw new InvalidOperationException("Duplicate pack namespace");
    });

    public void DeclareFunction(string id, long expectedRevision) => Change(expectedRevision, next =>
    {
        RequireNewElement(next, id);
        next.Declarations.Add(id, new(id));
    });

    public void DeclareImplementation(string id, string function, string[] contractUses, long expectedRevision) =>
        Change(expectedRevision, next =>
        {
            RequireNewElement(next, id);
            QualifiedId.Check(function);
            foreach (string use in contractUses) QualifiedId.Check(use);
            if (contractUses.Distinct(StringComparer.Ordinal).Count() != contractUses.Length)
                throw new ArgumentException("Duplicate contract use");
            next.Implementations.Add(id, new(id, function, (string[])contractUses.Clone(), new(StringComparer.Ordinal)));
        });

    public void SaveBody(string implementation, string target, string source, long expectedRevision) =>
        Change(expectedRevision, next =>
        {
            TargetName(target);
            if (string.IsNullOrWhiteSpace(source) || Encoding.UTF8.GetByteCount(source) > 128 * 1024)
                throw new ArgumentException("Nonempty source at most 128 KiB required");
            next.Implementations[implementation].Bodies[target] = source;
        });

    public void SaveNominal(NominalDeclaration declaration, long expectedRevision) => Change(expectedRevision, next =>
    {
        NominalSource.Validate(declaration);
        if (next.Nominals.TryGetValue(declaration.Id, out var old))
        {
            if (old.Kind != declaration.Kind) throw new InvalidOperationException("Nominal kind cannot change");
        }
        else RequireNewElement(next, declaration.Id);
        // Copy public arrays before persisting; caller data cannot mutate a snapshot.
        next.Nominals[declaration.Id] = declaration with
        {
            Fields = (InformationField[])declaration.Fields.Clone(),
            Members = (EnumMember[])declaration.Members.Clone(),
            Methods = declaration.Methods.Select(method => method with
                { Parameters = (InformationField[])method.Parameters.Clone() }).ToArray()
        };
    });

    public void SelectProject(ProjectSelection selection, long expectedRevision) => Change(expectedRevision, next =>
    {
        QualifiedId.CheckNamespace(selection.Namespace);
        _ = next.Packs[selection.Namespace];
        if (next.Selection is not null && next.Selection.Namespace != selection.Namespace)
            throw new InvalidOperationException("Project namespace is immutable");
        if (selection.Targets.Length == 0 || selection.Targets.Distinct(StringComparer.Ordinal).Count() != selection.Targets.Length)
            throw new ArgumentException("Explicit unique targets required");
        foreach (string target in selection.Targets) { TargetName(target); if (target == "common") throw new ArgumentException("Common is body fallback only"); }
        QualifiedId.Check(selection.Entry);
        if (!selection.Providers.ContainsKey(selection.Entry)) throw new ArgumentException("Entry provider required");
        foreach (var (function, provider) in selection.Providers)
        {
            QualifiedId.Check(function);
            QualifiedId.Check(provider);
        }
        next.Selection = selection with { Targets = (string[])selection.Targets.Clone(),
            Providers = new(selection.Providers, StringComparer.Ordinal) };
    });

    private static void TargetName(string target)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(target, "^[A-Za-z_][A-Za-z0-9_-]{0,63}$"))
            throw new ArgumentException("Invalid target name");
    }

    private static void RequireNewElement(ProjectState next, string id)
    {
        QualifiedId.Check(id);
        _ = next.Packs[QualifiedId.Pack(id)];
        if (next.Declarations.ContainsKey(id) || next.Implementations.ContainsKey(id) ||
            next.Nominals.ContainsKey(id) || next.Functions.ContainsKey(id))
            throw new InvalidOperationException("Duplicate qualified declaration ID");
    }

    private static void Demand(ProjectState model, string from, string to)
    {
        var consumer = model.Packs[from];
        var provider = model.Packs[to];
        if (from == to) return;
        if (!consumer.Dependencies.TryGetValue(to, out var version))
            throw new InvalidOperationException($"Missing direct dependency: {from} -> {to}");
        if (version != provider.Version && version != "*")
            throw new InvalidOperationException($"Selected dependency version mismatch: {from} -> {to}");
    }

    private (ProjectSelection Selection, ImplementationDeclaration Provider, string BodyTarget, string Source) Resolve(string function, string target)
    {
        var selection = state.Selection ?? throw new InvalidOperationException("Select a project first");
        if (!selection.Targets.Contains(target, StringComparer.Ordinal)) throw new InvalidOperationException("Target not declared");
        if (!state.Declarations.ContainsKey(function)) throw new InvalidOperationException("Missing function declaration: " + function);
        if (!selection.Providers.TryGetValue(function, out var providerId))
            throw new InvalidOperationException("Missing explicit provider: " + function);
        if (!state.Implementations.TryGetValue(providerId, out var provider) || provider.FunctionId != function)
            throw new InvalidOperationException("Provider contract mismatch: " + function);
        Demand(state, selection.Namespace, QualifiedId.Pack(function));
        Demand(state, selection.Namespace, QualifiedId.Pack(providerId));
        Demand(state, QualifiedId.Pack(providerId), QualifiedId.Pack(function));
        var bodyTarget = provider.Bodies.ContainsKey(target) ? target : "common";
        if (!provider.Bodies.TryGetValue(bodyTarget, out var source)) throw new InvalidOperationException("Missing target and common body");
        return (selection, provider, bodyTarget, source);
    }

    private NominalDeclaration[] ContractClosure(ImplementationDeclaration provider)
    {
        var selected = new Dictionary<string, NominalDeclaration>(StringComparer.Ordinal);
        void Visit(string id, string from)
        {
            Demand(state, from, QualifiedId.Pack(id));
            if (selected.ContainsKey(id)) return;
            if (!state.Nominals.TryGetValue(id, out var definition)) throw new InvalidOperationException("Missing nominal contract: " + id);
            selected.Add(id, definition);
            foreach (string reference in NominalSource.References(definition)) Visit(reference, QualifiedId.Pack(id));
        }
        foreach (string use in provider.ContractUses) Visit(use, QualifiedId.Pack(provider.Id));
        return selected.Values.OrderBy(value => value.Id, StringComparer.Ordinal).ToArray();
    }

    private static string Key<T>(T value) => RoslynCompiler.Hash(JsonSerializer.SerializeToUtf8Bytes(value, Json));

    private string BinaryPath(string hash) => ArtifactPath(hash);

    private bool HasExactBinary(string hash)
    {
        var path = BinaryPath(hash);
        return File.Exists(path) && RoslynCompiler.HashFile(path) == hash;
    }

    private string PersistBinary(byte[] bytes)
    {
        string hash = RoslynCompiler.Hash(bytes);
        string path = BinaryPath(hash);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (!HasExactBinary(hash)) WriteNew(path, bytes, overwrite: File.Exists(path));
        return hash;
    }

    // Explicit build of one selected implementation, against exact selected nominal
    // contract-pack DLLs. Save operations never enter this method.
    public LinkCompileResult CompileLink(string function, string target, long expectedRevision)
    {
        lock (gate)
        {
            RequireRevision(expectedRevision);
            var (selection, provider, bodyTarget, source) = Resolve(function, target);
            var closure = ContractClosure(provider);
            var groups = closure.GroupBy(value => QualifiedId.Pack(value.Id))
                .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);
            string functionPack = QualifiedId.Pack(function);
            groups.TryAdd(functionPack, []);
            var completed = new Dictionary<string, ContractArtifact>(StringComparer.Ordinal);
            var active = new HashSet<string>(StringComparer.Ordinal);
            string fingerprint = compiler.Fingerprint();
            int before = compiler.Invocations;
            string scratch = Path.Combine(root, ".compile");
            try
            {
                ContractArtifact BuildContract(string pack)
                {
                    if (completed.TryGetValue(pack, out var ready)) return ready;
                    if (!active.Add(pack)) throw new InvalidOperationException("Cross-pack nominal dependency cycle");
                    var declarations = groups[pack];
                    var direct = declarations.SelectMany(NominalSource.References).Select(QualifiedId.Pack)
                        .Where(dependency => dependency != pack).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
                    foreach (string dependency in direct) BuildContract(dependency);
                    // Include transitive compiler references for interface shapes.
                    var references = completed.Values.Where(value => IsDependency(value.Pack, direct, groups))
                        .OrderBy(value => value.Pack, StringComparer.Ordinal).ToArray();
                    var sources = declarations.ToDictionary(value => NominalSource.TypeName(value.Id).Split('.').Last() + ".cs",
                        NominalSource.Generate, StringComparer.Ordinal);
                    if (pack == functionPack)
                    {
                        var type = NominalSource.FunctionTypeName(function);
                        sources.Add("Function.cs", $"namespace Confectory.Headless.Functions {{ public interface {type.Split('.').Last()} : global::Confectory.Headless.Contracts.IFunction {{}} }}");
                    }
                    string key = Key(new { profile = "nominal-pack-v1", pack, fingerprint, sources,
                        dependencies = references.Select(value => new { value.Key, value.AssemblyHash }).ToArray() });
                    if (state.ContractArtifacts.TryGetValue(key, out var cached) && HasExactBinary(cached.AssemblyHash))
                        ready = cached;
                    else
                    {
                        string name = "Contracts_" + key[..32];
                        var result = compiler.CompileLibrary(sources, name,
                            references.Select(value => BinaryPath(value.AssemblyHash)).ToArray(), scratch, fingerprint);
                        if (!result.Success) throw new CompileFailure(result.Diagnostics);
                        ready = new ContractArtifact(pack, name, key, PersistBinary(result.Assembly!), declarations.Select(value => value.Id).Concat(pack == functionPack ? new[] { function } : []).ToArray());
                    }
                    active.Remove(pack);
                    completed.Add(pack, ready);
                    return ready;
                }
                foreach (string pack in groups.Keys.Order(StringComparer.Ordinal)) BuildContract(pack);
                var contracts = completed.Values.OrderBy(value => value.Pack, StringComparer.Ordinal).ToArray();
                string sourceHash = RoslynCompiler.Hash(Encoding.UTF8.GetBytes(source));
                string buildKey = Key(new { profile = "implementation-v1", project = selection.Namespace, function, provider.Id, target, bodyTarget, sourceHash,
                    fingerprint, contracts = contracts.Select(value => new { value.Key, value.AssemblyHash }).ToArray() });
                var existing = state.LinkArtifacts.Values.FirstOrDefault(value => value.BuildKey == buildKey && HasExactBinary(value.AssemblyHash));
                if (existing is not null)
                {
                    if (!state.LatestLinks.TryGetValue(LinkSlot(function, target), out var latest) || latest != existing.Id)
                        Commit(next => next.LatestLinks[LinkSlot(function, target)] = existing.Id);
                    return new(true, "", CloneLink(existing), compiler.Invocations - before);
                }
                var implementation = compiler.CompileLibrary(new Dictionary<string, string>
                    { ["FunctionBody.cs"] = source, ["Entry.cs"] = RoslynCompiler.Adapter.Replace("Entry : IFunction", "Entry : global::" + NominalSource.FunctionTypeName(function), StringComparison.Ordinal) }, "Implementation_" + buildKey[..32],
                    contracts.Select(value => BinaryPath(value.AssemblyHash)).ToArray(), scratch, fingerprint);
                if (!implementation.Success) return new(false, implementation.Diagnostics, null, compiler.Invocations - before);
                string assemblyHash = PersistBinary(implementation.Assembly!);
                string artifactId = Key(new { buildKey, assemblyHash });
                var artifact = new LinkArtifact(artifactId, buildKey, selection.Namespace, function, provider.Id, target, bodyTarget, sourceHash,
                    fingerprint, RoslynCompiler.ContractHash, assemblyHash, contracts);
                Commit(next =>
                {
                    foreach (var contract in contracts) next.ContractArtifacts[contract.Key] = contract;
                    next.LinkArtifacts[artifactId] = artifact;
                    next.LatestLinks[LinkSlot(function, target)] = artifactId;
                });
                return new(true, implementation.Diagnostics, CloneLink(artifact), compiler.Invocations - before);
            }
            catch (CompileFailure failure) { return new(false, failure.Message, null, compiler.Invocations - before); }
        }
    }

    private static bool IsDependency(string candidate, string[] direct, Dictionary<string, NominalDeclaration[]> groups)
    {
        var pending = new Stack<string>(direct);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (pending.TryPop(out string? pack))
        {
            if (!seen.Add(pack)) continue;
            if (pack == candidate) return true;
            foreach (var reference in groups[pack].SelectMany(NominalSource.References))
                pending.Push(QualifiedId.Pack(reference));
        }
        return false;
    }

    private sealed class CompileFailure(string message) : Exception(message);
    private static string LinkSlot(string function, string target) => function + "|" + target;

    public LinkArtifact? GetLatestLink(string function, string target)
    {
        lock (gate)
        {
            EnsureOpen();
            return state.LatestLinks.TryGetValue(LinkSlot(function, target), out var id)
                ? CloneLink(state.LinkArtifacts[id]) : null;
        }
    }

    private static LinkArtifact CloneLink(LinkArtifact artifact) => artifact with
    {
        Contracts = artifact.Contracts.Select(value => value with { Types = (string[])value.Types.Clone() }).ToArray()
    };

    public LinkCatalog GetLinkCatalog(string artifactId)
    {
        lock (gate)
        {
            EnsureOpen();
            var artifact = CloneLink(state.LinkArtifacts[artifactId]);
            return new(1, artifact.Project, artifact.Target, artifact.FunctionId, artifact.ImplementationId,
                artifact.BodyTarget, artifact.Id, artifact.Contracts,
                artifact.Contracts.SelectMany(value => value.Types).ToDictionary(id => id, id => id == artifact.FunctionId ? NominalSource.FunctionTypeName(id) : NominalSource.TypeName(id), StringComparer.Ordinal), false);
        }
    }

    public ExecutionResult RunEntry(string target, string artifactId, string instance, long argument)
    {
        lock (gate)
        {
            EnsureOpen();
            var selection = state.Selection ?? throw new InvalidOperationException("Select a project first");
            if (!selection.Targets.Contains(target, StringComparer.Ordinal)) throw new InvalidOperationException("Target not declared");
            return RunLink(selection.Entry, target, artifactId, instance, argument);
        }
    }

    public ExecutionResult RunLink(string function, string target, string artifactId, string instance, long argument)
    {
        lock (gate)
        {
            EnsureOpen();
            if (!state.LinkArtifacts.TryGetValue(artifactId, out var artifact) || artifact.FunctionId != function || artifact.Target != target)
                throw new InvalidOperationException("Link artifact identity/target mismatch");
            if (artifact.ContractHash != RoslynCompiler.ContractHash) throw new InvalidDataException("Host contract changed");
            byte[] Read(string hash)
            {
                byte[] bytes = File.ReadAllBytes(BinaryPath(hash));
                if (RoslynCompiler.Hash(bytes) != hash) throw new InvalidDataException("Linked artifact integrity failure");
                return bytes;
            }
            var contractBytes = artifact.Contracts.ToDictionary(value => value.AssemblyName,
                value => Read(value.AssemblyHash), StringComparer.Ordinal);
            return new(InvokeArtifact(Read(artifact.AssemblyHash), ReadData(instance), argument, contractBytes), artifact.Id);
        }
    }

    private static void ValidateComposition(ProjectState model)
    {
        var ids = new HashSet<string>(model.Functions.Keys, StringComparer.Ordinal);
        foreach (var (pack, definition) in model.Packs)
        {
            QualifiedId.CheckNamespace(pack);
            if (definition.Namespace != pack) throw new InvalidDataException("Pack identity mismatch");
        }
        foreach (var id in model.Declarations.Keys.Concat(model.Implementations.Keys).Concat(model.Nominals.Keys))
        {
            if (!ids.Add(id) || !model.Packs.ContainsKey(QualifiedId.Pack(id)))
                throw new InvalidDataException("Duplicate or unregistered declaration");
        }
        foreach (var (id, definition) in model.Declarations)
            if (id != definition.Id) throw new InvalidDataException("Function identity mismatch");
        foreach (var (id, definition) in model.Implementations)
        {
            if (id != definition.Id) throw new InvalidDataException("Provider identity mismatch");
            QualifiedId.Check(definition.FunctionId);
        }
        foreach (var (id, definition) in model.Nominals)
        {
            if (id != definition.Id) throw new InvalidDataException("Nominal identity mismatch");
            NominalSource.Validate(definition);
        }
        foreach (var (id, artifact) in model.LinkArtifacts)
            if (id != artifact.Id || !model.Declarations.ContainsKey(artifact.FunctionId) ||
                !model.Implementations.ContainsKey(artifact.ImplementationId))
                throw new InvalidDataException("Link identity mismatch");
        foreach (var (slot, id) in model.LatestLinks)
        {
            var artifact = model.LinkArtifacts[id];
            if (slot != LinkSlot(artifact.FunctionId, artifact.Target)) throw new InvalidDataException("Latest link identity mismatch");
        }
    }
}
