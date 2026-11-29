using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Headless.Contracts;

namespace Confectory.Headless.Core;

public enum FieldType { Int64, String, Boolean }
public sealed record Field(string Name, FieldType Type, JsonElement Default);
public sealed record FunctionSource(string Id, long Revision, string Text);
public sealed record Artifact(string Id, string FunctionId, long SourceRevision, string SourceHash,
    string CompilerFingerprint, string ContractHash, string AssemblyHash);
public sealed record CompileResult(bool Success, string Diagnostics, Artifact? Artifact);
public sealed record ExecutionResult(long Value, string ArtifactId);
public sealed record Metrics(int CompilerInvocations, int DynamicAssemblyLoads);

internal sealed partial class ProjectState
{
    public int Format { get; set; } = 1;
    public long Revision { get; set; }
    public Dictionary<string, Field> Fields { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, Field>> OwnedFields { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, Dictionary<string, JsonElement>> Instances { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, FunctionSource> Functions { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, Artifact> Artifacts { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Latest { get; set; } = new(StringComparer.Ordinal);
}

public sealed partial class Project : IDisposable
{
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };
    private readonly object gate = new();
    private readonly string root;
    private readonly FileStream lease;
    private readonly RoslynCompiler compiler = new();
    private readonly List<WeakReference> retiredContexts = [];
    private int loads;
    private bool disposed;
    private ProjectState state;

    private Project(string directory)
    {
        root = Path.GetFullPath(directory);
        Directory.CreateDirectory(root);
        // Hold this lock for the entire session; independent instances within
        // one project are data records, not independent file writers.
        lease = new FileStream(Path.Combine(root, ".project.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            string path = Path.Combine(root, "project.json");
            if (File.Exists(path))
            {
                state = JsonSerializer.Deserialize<ProjectState>(File.ReadAllBytes(path), Json)
                    ?? throw new InvalidDataException("Project state missing");
                Validate(state);
            }
            else
            {
                state = new ProjectState();
                Persist(state);
            }
        }
        catch { lease.Dispose(); throw; }
    }

    public static Project Open(string directory) => new(directory);
    public long Revision { get { lock (gate) { EnsureOpen(); return state.Revision; } } }
    public Metrics Counters { get { lock (gate) { EnsureOpen(); return new(compiler.Invocations, loads); } } }

    // Mutations are compare-and-swap against the caller's observed project revision.
    // No compiler or assembly loader is referenced in these paths.
    public void AddField(string name, FieldType type, JsonElement defaultValue, long expectedRevision) =>
        Change(expectedRevision, next =>
        {
            Identifier(name);
            CheckValue(type, defaultValue);
            if (next.OwnedFields.Values.Any(fields => fields.ContainsKey(name)))
                throw new InvalidOperationException("Field conflicts with an owned field");
            if (!next.Fields.TryAdd(name, new Field(name, type, defaultValue.Clone())))
                throw new InvalidOperationException("Field already exists");
        });

    public void CreateInstance(string id, long expectedRevision) => Change(expectedRevision, next =>
    {
        Identifier(id);
        if (!next.Instances.TryAdd(id, new Dictionary<string, JsonElement>(StringComparer.Ordinal)))
            throw new InvalidOperationException("Instance already exists");
    });

    // A local definition and initial value belong to exactly one data instance.
    // Adding it cannot accidentally register or write another object's field.
    public void AddOwnedField(string instance, string name, FieldType type, JsonElement initialValue, long expectedRevision) =>
        Change(expectedRevision, next =>
        {
            Identifier(name);
            CheckValue(type, initialValue);
            var values = next.Instances[instance];
            if (next.Fields.ContainsKey(name)) throw new InvalidOperationException("Owned field conflicts with a shared field");
            if (!next.OwnedFields.TryGetValue(instance, out var fields))
                next.OwnedFields.Add(instance, fields = new(StringComparer.Ordinal));
            if (!fields.TryAdd(name, new Field(name, type, initialValue.Clone())))
                throw new InvalidOperationException("Owned field already exists");
            values.Add(name, initialValue.Clone());
        });

    private static IEnumerable<KeyValuePair<string, Field>> FieldsFor(ProjectState model, string instance) =>
        model.Fields.Concat(model.OwnedFields.TryGetValue(instance, out var fields) ? fields : []);

    public void SaveValue(string instance, string field, JsonElement value, long expectedRevision) =>
        Change(expectedRevision, next =>
        {
            CheckValue(FieldsFor(next, instance).Single(row => row.Key == field).Value.Type, value);
            next.Instances[instance][field] = value.Clone();
        });

    public IReadOnlyData ReadData(string id)
    {
        lock (gate)
        {
            EnsureOpen();
            var values = state.Instances[id];
            return new DataSnapshot(FieldsFor(state, id).ToDictionary(row => row.Key,
                row => (values.TryGetValue(row.Key, out var value) ? value : row.Value.Default).Clone(),
                StringComparer.Ordinal));
        }
    }

    public void SaveFunction(string id, string source, long expectedRevision) => Change(expectedRevision, next =>
    {
        QualifiedId.Check(id);
        if (string.IsNullOrWhiteSpace(source) || Encoding.UTF8.GetByteCount(source) > 128 * 1024)
            throw new ArgumentException("Nonempty function source, at most 128 KiB, required");
        long prior = next.Functions.TryGetValue(id, out var old) ? old.Revision : 0;
        next.Functions[id] = new FunctionSource(id, checked(prior + 1), source);
    });

    public FunctionSource GetFunction(string id)
    {
        lock (gate) { EnsureOpen(); return state.Functions[id]; }
    }

    public Artifact? GetLatestArtifact(string id)
    {
        lock (gate)
        {
            EnsureOpen();
            return state.Latest.TryGetValue(id, out var selected) ? state.Artifacts[selected] : null;
        }
    }

    public CompileResult Compile(string id, long expectedRevision)
    {
        lock (gate)
        {
            RequireRevision(expectedRevision);
            var source = state.Functions[id];
            // Explicit compilation of one saved source and one ABI adapter only.
            var result = compiler.Compile(source.Text, Path.Combine(root, ".compile"));
            if (!result.Success) return new(false, result.Diagnostics, null);
            byte[] assembly = result.Assembly!;
            string assemblyHash = RoslynCompiler.Hash(assembly);
            string sourceHash = RoslynCompiler.Hash(Encoding.UTF8.GetBytes(source.Text));
            string contractHash = RoslynCompiler.ContractHash;
            string artifactId = RoslynCompiler.Hash(JsonSerializer.SerializeToUtf8Bytes(new
            {
                id, source.Revision, sourceHash, result.Fingerprint, contractHash, assemblyHash
            }));
            var artifact = new Artifact(artifactId, id, source.Revision, sourceHash,
                result.Fingerprint, contractHash, assemblyHash);
            string path = ArtifactPath(artifactId);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            // Persist immutable bytes first. A failed state commit can leave an
            // unreferenced artifact; it cannot select a partial replacement.
            if (!File.Exists(path)) WriteNew(path, assembly, overwrite: false);
            if (RoslynCompiler.HashFile(path) != assemblyHash)
                throw new InvalidDataException("Artifact bytes do not match compilation");
            Commit(next =>
            {
                next.Artifacts[artifactId] = artifact;
                next.Latest[id] = artifactId;
            });
            return new(true, result.Diagnostics, artifact);
        }
    }

    // Execution selects an explicit immutable artifact, never the editable source.
    // Each invocation obtains the current instance as detached read-only data.
    public ExecutionResult Execute(string id, string artifactId, string instance, long argument)
    {
        lock (gate)
        {
            EnsureOpen();
            if (!state.Artifacts.TryGetValue(artifactId, out var artifact) || artifact.FunctionId != id)
                throw new InvalidOperationException("Artifact does not belong to function");
            if (artifact.ContractHash != RoslynCompiler.ContractHash)
                throw new InvalidDataException("Compiled contract differs from this host");
            byte[] bytes = File.ReadAllBytes(ArtifactPath(artifactId));
            if (RoslynCompiler.Hash(bytes) != artifact.AssemblyHash)
                throw new InvalidDataException("Artifact integrity check failed");
            var data = ReadData(instance);
            var result = InvokeArtifact(bytes, data, argument);
            return new ExecutionResult(result, artifactId);
        }
    }

    public long ExecutePrecompiled(IFunction implementation, string instance, long argument)
    {
        lock (gate) { EnsureOpen(); return implementation.Invoke(ReadData(instance), argument); }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private long InvokeArtifact(byte[] bytes, IReadOnlyData data, long argument, IReadOnlyDictionary<string, byte[]>? references = null)
    {
        var context = new ImplementationContext(references, () => loads++);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            Assembly assembly = context.LoadFromStream(stream);
            loads++;
            Type type = assembly.GetType("Entry", throwOnError: true)!;
            if (!typeof(IFunction).IsAssignableFrom(type))
                throw new InvalidDataException("Artifact entry ABI mismatch");
            if (Activator.CreateInstance(type) is not IFunction implementation)
                throw new InvalidDataException("Artifact entry unavailable");
            return implementation.Invoke(data, argument);
        }
        finally
        {
            retiredContexts.Add(new WeakReference(context));
            context.Unload();
            retiredContexts.RemoveAll(reference => !reference.IsAlive);
        }
    }

    // Diagnostic only. Collection is controlled by the runtime; a retained
    // reference or background thread may prevent unloading trusted code.
    public int PendingUnloads
    {
        get { lock (gate) { EnsureOpen(); return retiredContexts.Count(reference => reference.IsAlive); } }
    }

    private sealed class ImplementationContext(IReadOnlyDictionary<string, byte[]>? references, Action onLoad) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            var contract = typeof(IFunction).Assembly;
            if (AssemblyName.ReferenceMatchesDefinition(name, contract.GetName())) return contract;
            if (name.Name is null || references is null || !references.TryGetValue(name.Name, out var bytes)) return null;
            using var stream = new MemoryStream(bytes, writable: false);
            var loaded = LoadFromStream(stream);
            if (!AssemblyName.ReferenceMatchesDefinition(name, loaded.GetName()))
                throw new InvalidDataException("Contract assembly identity mismatch");
            onLoad();
            return loaded;
        }
    }

    private sealed class DataSnapshot(Dictionary<string, JsonElement> values) : IReadOnlyData
    {
        public long GetInt64(string field) => values[field].GetInt64();
        public string GetString(string field) => values[field].GetString()!;
        public bool GetBoolean(string field) => values[field].GetBoolean();
    }

    private void Change(long expectedRevision, Action<ProjectState> action)
    {
        lock (gate) { RequireRevision(expectedRevision); Commit(action); }
    }

    private void Commit(Action<ProjectState> action)
    {
        // Clone before mutation. Errors leave both current memory and file intact.
        var next = JsonSerializer.Deserialize<ProjectState>(JsonSerializer.SerializeToUtf8Bytes(state, Json), Json)!;
        action(next);
        next.Revision = checked(state.Revision + 1);
        Validate(next);
        Persist(next);
        state = next;
    }

    private void RequireRevision(long expected)
    {
        EnsureOpen();
        if (state.Revision != expected) throw new InvalidOperationException("Stale project revision; reload before saving");
    }

    private void Persist(ProjectState next) => WriteNew(Path.Combine(root, "project.json"),
        JsonSerializer.SerializeToUtf8Bytes(next, Json), overwrite: true);

    private static void WriteNew(string path, byte[] bytes, bool overwrite)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private string ArtifactPath(string id)
    {
        if (!Regex.IsMatch(id, "^[0-9a-f]{64}$")) throw new ArgumentException("Invalid artifact ID");
        return Path.Combine(root, "artifacts", id + ".dll");
    }

    private static void Identifier(string id)
    {
        if (!Regex.IsMatch(id, "^[A-Za-z_][A-Za-z0-9_.:-]{0,127}$")) throw new ArgumentException("Invalid identifier");
    }

    private static void CheckValue(FieldType type, JsonElement value)
    {
        bool valid = type switch
        {
            FieldType.Int64 => value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out _),
            FieldType.String => value.ValueKind == JsonValueKind.String,
            FieldType.Boolean => value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            _ => false
        };
        if (!valid) throw new ArgumentException("Value does not match field type");
    }

    private static void Validate(ProjectState candidate)
    {
        if (candidate.Format != 1 || candidate.Revision < 0) throw new InvalidDataException("Unsupported project state");
        foreach (var (name, field) in candidate.Fields)
        {
            Identifier(name);
            if (field.Name != name) throw new InvalidDataException("Field identity mismatch");
            CheckValue(field.Type, field.Default);
        }
        foreach (var (id, fields) in candidate.OwnedFields)
        {
            if (!candidate.Instances.ContainsKey(id)) throw new InvalidDataException("Owned field has no instance");
            foreach (var (name, field) in fields)
            {
                Identifier(name);
                if (field.Name != name || candidate.Fields.ContainsKey(name))
                    throw new InvalidDataException("Owned field identity conflict");
                CheckValue(field.Type, field.Default);
            }
        }
        foreach (var (id, values) in candidate.Instances)
        {
            Identifier(id);
            foreach (var (field, value) in values) CheckValue(FieldsFor(candidate, id).Single(row => row.Key == field).Value.Type, value);
        }
        foreach (var (id, source) in candidate.Functions)
        {
            QualifiedId.Check(id);
            if (source.Id != id || source.Revision <= 0) throw new InvalidDataException("Function identity mismatch");
        }
        foreach (var (id, artifact) in candidate.Artifacts)
        {
            if (artifact.Id != id || !Regex.IsMatch(id, "^[0-9a-f]{64}$") ||
                !candidate.Functions.ContainsKey(artifact.FunctionId))
                throw new InvalidDataException("Artifact identity mismatch");
        }
        ValidateComposition(candidate);
        foreach (var (id, artifactId) in candidate.Latest)
            if (candidate.Artifacts[artifactId].FunctionId != id)
                throw new InvalidDataException("Artifact association mismatch");
    }

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);
    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; lease.Dispose(); }
    }
}
