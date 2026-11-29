using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using NewCore = global::Confectory.Headless.Core;

namespace Confectory.Headless.Legacy;

public sealed record LegacyArtifact(string Function, string Provider, string Target, string BodyTarget,
    string BodyHash, NewCore.Artifact Artifact);
public sealed record LegacyCompilation(bool Success, string Diagnostics, LegacyArtifact? Artifact, int CompilerInvocations);

internal sealed class OverlayState
{
    public int Format { get; set; } = 1;
    public string Source { get; set; } = "";
    public string BaseDigest { get; set; } = "";
    public Dictionary<string, byte[]> Edits { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, LegacyArtifact> Artifacts { get; set; } = new(StringComparer.Ordinal);
}

// This adapter NEVER writes original .cproj/.cpack/.celem or C# source files.
// The explicit independent workspace stores byte-exact edited declaration
// candidates. Source drift invalidates an existing workspace instead of rebasing.
public sealed partial class LegacyWorkspace : IDisposable
{
    private readonly string root;
    private readonly FileStream lease;
    private readonly object gate = new();
    private OverlayState state;
    private string? persistedHash;
    private bool disposed;
    private readonly string statePath;

    public static LegacySnapshot InspectSource(string source) => LegacyRead.Inspect(source);

    public LegacyWorkspace(string source, string workspace)
    {
        var observed = new LegacyRead(source);
        if (observed.Registry is null) throw new InvalidOperationException("Standalone pack inspection only; select a ProjectPack for edits");
        root = PackPaths.Resolve(workspace);
        foreach (var pack in observed.Snapshot.Packs)
        {
            string packRoot = Path.GetDirectoryName(pack.Path)!;
            if (Within(packRoot, root) || Within(root, packRoot))
                throw new InvalidOperationException("Workspace must be disjoint from every source pack directory");
        }
        Directory.CreateDirectory(root);
        statePath = Path.Combine(root, "legacy-overlay.json");
        if (!File.Exists(statePath) && Directory.EnumerateFileSystemEntries(root).Any(path => Path.GetFileName(path) != ".legacy.lock"))
            throw new InvalidOperationException("Use a new or recognized legacy workspace");
        RequireUnlinked(statePath);
        string leasePath = Path.Combine(root, ".legacy.lock");
        RequireUnlinked(leasePath);
        lease = new FileStream(leasePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (File.Exists(statePath))
            {
                byte[] bytes = File.ReadAllBytes(statePath);
                state = JsonSerializer.Deserialize<OverlayState>(bytes) ?? throw new InvalidDataException("Missing legacy workspace");
                persistedHash = JsonData.HashBytes(bytes);
                if (state.Format != 1 || state.Source != observed.Source) throw new InvalidDataException("Workspace source identity mismatch");
                if (state.BaseDigest != observed.Snapshot.SourceDigest) throw new IOException("Source changed since workspace creation; input retained");
                _ = Read();
            }
            else
            {
                state = new OverlayState { Source = observed.Source, BaseDigest = observed.Snapshot.SourceDigest };
                Persist(state);
            }
        }
        catch { lease.Dispose(); throw; }
    }

    private static void RequireUnlinked(string path)
    {
        if (!StringComparer.Ordinal.Equals(PackPaths.Resolve(path), path))
            throw new IOException("Linked workspace path is outside the supported save boundary");
    }

    private static bool Within(string parent, string child)
    {
        string relative = Path.GetRelativePath(parent, child);
        return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private LegacyRead Read()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        RequireUnlinked(statePath);
        if (persistedHash is not null && JsonData.HashBytes(File.ReadAllBytes(statePath)) != persistedHash)
            throw new IOException("Workspace changed outside this session; input retained");
        var read = new LegacyRead(state.Source, state.Edits);
        if (read.Snapshot.SourceDigest != state.BaseDigest)
            throw new IOException("Source changed since workspace creation; input retained");
        VerifyEdits(read, state.Edits);
        return read;
    }

    public LegacySnapshot Inspect()
    {
        lock (gate) return Read().Snapshot;
    }

    public JsonElement ReadScalar(string id, string field)
    {
        lock (gate)
        {
            var registry = Read().Registry!;
            var value = registry.Effective(id).Data[field];
            if (value.Kind != "general" || value.Scalar is null) throw new InvalidOperationException("Only scalar data reads are supported by this method");
            return value.Scalar.Value.Clone();
        }
    }

    // Existing direct primitive value only. No declaration/manifest creation,
    // schema change, inferred inherited override, enum/ref/compound/array edit.
    // The original bytes, including layout/comments/BOM, are never rewritten.
    public LegacySnapshot SaveScalar(string id, string field, JsonElement value, string expectedRevision)
    {
        lock (gate)
        {
            var read = Read();
            if (read.Snapshot.Revision != expectedRevision) throw new InvalidOperationException("Stale workspace revision; input retained");
            var registry = read.Registry!;
            if (PackPaths.Namespace(id) != registry.Project.Namespace)
                throw new InvalidOperationException("Registered pack is read-only");
            var element = registry.Get(id, "object");
            if (!element.Data.TryGetValue(field, out var datum) || datum.Kind != "general" || datum.Scalar is null)
                throw new InvalidOperationException("Only a directly declared existing scalar may be edited");
            var fields = SchemaContracts.Fields(registry, id);
            if (!fields.TryGetValue(field, out var contract) || contract.Kind != "general" || contract.Cardinality != "single" ||
                contract.Type is not ("bool" or "int" or "long" or "float" or "double" or "string"))
                throw new InvalidOperationException("Field shape is outside lossless scalar edit scope");
            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
                throw new ArgumentException("Primitive JSON value required");

            string path = read.ElementPath(id);
            byte[] bytes = read.Read(path);
            string text = LegacyRead.Decode(bytes);
            int start = Offset(text, datum.Loc);
            var token = ScalarToken.Match(text, start);
            if (!token.Success || token.Index != start)
                throw new InvalidDataException("Scalar token location cannot be proved");
            using (var parsed = JsonDocument.Parse(token.Value))
                if (!JsonElement.DeepEquals(parsed.RootElement, datum.Scalar.Value))
                    throw new InvalidDataException("Scalar token does not match parsed declaration");
            string edited = text[..start] + value.GetRawText() + text[(start + token.Length)..];
            var next = Clone();
            next.Edits[path] = LegacyRead.Encode(edited, LegacyRead.HasBom(bytes));
            var candidate = new LegacyRead(state.Source, next.Edits);
            if (candidate.Snapshot.SourceDigest != state.BaseDigest)
                throw new IOException("Source changed while preparing edit; input retained");
            var changed = candidate.Registry!.Get(id, "object").Data[field];
            if (changed.Scalar is null || !JsonElement.DeepEquals(changed.Scalar.Value, value))
                throw new InvalidDataException("Candidate value does not match requested value");
            // Metadata-only full structural/schema validation, without TargetTool.
            // Inherited affected objects and registered dependencies are checked.
            VerifyEdits(candidate, next.Edits);
            candidate.VerifySources();
            Persist(next);
            return candidate.Snapshot;
        }
    }

    private static void VerifyEdits(LegacyRead read, Dictionary<string, byte[]> edits)
    {
        if (edits.Count == 0) return;
        var registry = read.Registry!;
        foreach (var row in read.Snapshot.Elements.Where(row => edits.ContainsKey(row.Path)))
        {
            byte[] original = read.Original(row.Path);
            byte[] edited = edits[row.Path];
            if (LegacyRead.HasBom(original) != LegacyRead.HasBom(edited)) throw new InvalidDataException("Overlay changed source encoding");
            string before = LegacyRead.Decode(original), after = LegacyRead.Decode(edited);
            var baseline = new Parser(before, row.Path).ParseElement();
            var fields = SchemaContracts.Fields(registry, baseline.Id);
            var spans = new List<(int Start, int Length, string Token)>();
            foreach (var (field, datum) in baseline.Data)
            {
                if (datum.Kind != "general" || datum.Scalar is null ||
                    !row.Declaration.Data.TryGetValue(field, out var next) || next.Kind != "general" || next.Scalar is null ||
                    !fields.TryGetValue(field, out var shape) || shape.Kind != "general" || shape.Cardinality != "single" ||
                    shape.Type is not ("bool" or "int" or "long" or "float" or "double" or "string")) continue;
                var first = ScalarToken.Match(before, Offset(before, datum.Loc));
                var second = ScalarToken.Match(after, Offset(after, next.Loc));
                if (!first.Success || !second.Success) throw new InvalidDataException("Overlay scalar location cannot be proved");
                if (first.Value != second.Value) spans.Add((first.Index, first.Length, second.Value));
            }
            foreach (var span in spans.OrderByDescending(span => span.Start))
                before = before[..span.Start] + span.Token + before[(span.Start + span.Length)..];
            if (!StringComparer.Ordinal.Equals(before, after)) throw new InvalidDataException("Overlay contains changes outside supported scalar tokens");
        }
        RegistryValidation.Validate(registry, registry.Project.Targets.Keys.FirstOrDefault() ?? "common");
        read.VerifySources();
    }

    private static readonly Regex ScalarToken = new(@"\G(?:""(?:[^""\\]|\\.)*""|-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?|true|false)", RegexOptions.CultureInvariant);

    private static int Offset(string text, SourceLocation location)
    {
        int offset = 0;
        for (int line = 1; line < location.Line; line++)
        {
            offset = text.IndexOf('\n', offset);
            if (offset < 0) throw new InvalidDataException("Source line out of range");
            offset++;
        }
        int position = checked(offset + location.Column - 1);
        if (location.Column < 1 || position < 0 || position >= text.Length) throw new InvalidDataException("Source column out of range");
        return position;
    }

    // Export the validated declaration candidate to a NEW file inside this
    // workspace. Applying it back to original files is deliberately separate.
    public string ExportCandidate(string id)
    {
        lock (gate)
        {
            var read = Read();
            var path = read.ElementPath(id);
            if (!state.Edits.TryGetValue(path, out var bytes)) throw new InvalidOperationException("No edited candidate");
            string name = "candidate-" + JsonData.HashBytes(bytes) + ".celem";
            string destination = Path.Combine(root, name);
            RequireUnlinked(destination);
            if (!File.Exists(destination))
            {
                using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(bytes);
                output.Flush(true);
            }
            else if (!File.ReadAllBytes(destination).AsSpan().SequenceEqual(bytes))
                throw new IOException("Candidate export collision");
            return destination;
        }
    }

    private OverlayState Clone() => JsonSerializer.Deserialize<OverlayState>(JsonSerializer.SerializeToUtf8Bytes(state))!;

    private void Persist(OverlayState next)
    {
        RequireUnlinked(statePath);
        if (persistedHash is not null && JsonData.HashBytes(File.ReadAllBytes(statePath)) != persistedHash)
            throw new IOException("Workspace changed outside this session; input retained");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(next, new JsonSerializerOptions { WriteIndented = true });
        string temp = statePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            File.Move(temp, statePath, overwrite: persistedHash is not null);
            persistedHash = JsonData.HashBytes(bytes);
            state = next;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public void Dispose()
    {
        lock (gate) { if (disposed) return; disposed = true; lease.Dispose(); }
    }
}
