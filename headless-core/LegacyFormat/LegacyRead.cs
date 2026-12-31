using System.Text;
using System.Diagnostics;
using System.Text.Json;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record LegacyPack(string Path, string SourceHash, string SourceText, Manifest Manifest);
public sealed record LegacyElement(string Path, string SourceHash, string SourceText, Element Declaration);
public sealed record LegacySnapshot(string SourceDigest, string Revision, string Kind, string Namespace,
    LegacyPack[] Packs, LegacyElement[] Elements, Diagnostic[] Warnings, bool SupportsOverlayEdits);

internal enum LegacyReadPhase { RegistryConstruction, ElementLoad, PathResolve, SourceVerification, DocumentPathResolve, DocumentParse, DocumentMemo }

internal sealed class LegacyRead
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private readonly Dictionary<string, byte[]> original = new(PathComparer);
    private readonly Dictionary<string, byte[]> overlay;
    private long observedBytes;
    private bool sealedRead;
    private bool physicalAction;
    // Pin the registry to this invocation. Physical inputs are reopened.
    // A captured projection must supply its own verified source reader.
    private Func<string,byte[]>? actionReader;
    internal void RequireActionSource(Func<string,byte[]>? verify)
    {
        if (memoryInputs != (verify!=null) || sealedRead || overlay.Count != 0 || !exactRegistration)
            throw new InvalidOperationException("Verified action source required");
        actionReader=verify;
        physicalAction=!memoryInputs;
        VerifySources();
    }
    private readonly bool memoryInputs;
    private readonly bool exactRegistration;
    private Documents.CapturedPaths? capturedPaths;
    private Action<long>? hashTiming;
    private Action<LegacyReadPhase, long>? readTiming;
    internal int SourceReads { get; private set; }
    internal double SourceReadMilliseconds { get; private set; }
    internal void SealSavedSnapshot()
    {
        if (overlay.Count != 0) throw new InvalidOperationException("Saved-source snapshot cannot publish overlays");
        sealedRead = true;
    }
    private byte[] ReadSource(string path)
    {
        if (sealedRead) throw new InvalidOperationException("Loaded snapshot cannot observe new disk inputs; explicitly refresh");
        SourceReads++;
        long start = Stopwatch.GetTimestamp();
        try
        {
            var bytes = (actionReader??rawReader)(path);
            if (physicalAction && (new FileInfo(path).Length != bytes.LongLength ||
                !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)))
                throw new IOException("Private action source changed");
            return bytes;
        }
        finally { SourceReadMilliseconds += Stopwatch.GetElapsedTime(start).TotalMilliseconds; }
    }
    private readonly Func<string, byte[]> rawReader;
    private readonly Dictionary<string, string> locations = new(StringComparer.Ordinal);
    internal Registry? Registry { get; }
    internal Manifest Manifest { get; }
    internal string Source { get; }
    internal LegacySnapshot Snapshot { get; }
    internal Documents Documents { get; }

    internal LegacyRead(string source, IReadOnlyDictionary<string, byte[]>? edits = null, Func<string, byte[]>? rawReader = null, string candidateKind = "object", ExactDocumentReadMemo? memo = null, Action<long>? hashTiming = null, Action<LegacyReadPhase, long>? readTiming = null,string? approvedOverlayObject=null)
        :this(false,source,edits,rawReader,candidateKind,memo,hashTiming,readTiming,approvedOverlayObject) { }

    internal LegacyRead(bool capturedProjection,string source, IReadOnlyDictionary<string, byte[]>? edits = null, Func<string, byte[]>? rawReader = null, string candidateKind = "object", ExactDocumentReadMemo? memo = null, Action<long>? hashTiming = null, Action<LegacyReadPhase, long>? readTiming = null,string? approvedOverlayObject=null,bool memoryInputs=false)
    {
        this.hashTiming = hashTiming;
        this.readTiming = readTiming;
        if(memoryInputs&&(!capturedProjection||rawReader is null))throw new ArgumentException("Captured reader required");
        this.memoryInputs=memoryInputs;
        this.rawReader = rawReader ?? File.ReadAllBytes;
        exactRegistration = memo is not null;
        Source = ResolvePath(source);
        overlay = new(PathComparer);
        if (edits is not null)
            foreach (var edit in edits) overlay.Add(edit.Key, edit.Value);
        var statistics = new BuildStatistics();
        // The supplied reader disables Documents' persistent parsing cache.
        Documents = new Documents("", statistics, Read, memo, readTiming is null ? null : (phase,ticks) =>
            this.readTiming?.Invoke(phase switch
            {
                DocumentReadPhase.PathResolve => LegacyReadPhase.DocumentPathResolve,
                DocumentReadPhase.Parse => LegacyReadPhase.DocumentParse,
                DocumentReadPhase.Memo => LegacyReadPhase.DocumentMemo,
                _ => throw new ArgumentOutOfRangeException(nameof(phase))
            }, ticks));
        using var projected=capturedProjection&&rawReader!=null?Documents.BeginCapturedRead():null;
        capturedPaths=projected;
        Manifest = Documents.Manifest(Source);
        var packs = new List<LegacyPack>();
        var elements = new List<LegacyElement>();
        if (Manifest.Kind == "project")
        {
            long start = readTiming is null ? 0 : Stopwatch.GetTimestamp();
            try { Registry = new Registry(Source, Documents, statistics); }
            finally { if (readTiming is not null) readTiming(LegacyReadPhase.RegistryConstruction, Stopwatch.GetTimestamp() - start); }
            foreach (var (ns, manifest) in Registry.Packs.OrderBy(row => row.Key, StringComparer.Ordinal))
            {
                string path = Registry.Paths[ns];
                var manifestBytes = Read(path);
                packs.Add(new(path, HashBytes(manifestBytes), Decode(manifestBytes), manifest));
                foreach (var (local, locator) in manifest.Elements.OrderBy(row => row.Key, StringComparer.Ordinal))
                {
                    string id = ns + "::" + local;
                    var element = LoadElement(Registry, id);
                    AddElement(id, path, locator, element);
                }
            }
        }
        else if (Manifest.Kind == "pack")
        {
            // A library alone has no selected project registry. Parse owned
            // declarations faithfully without inventing dependency resolution.
            var manifestBytes = Read(Source);
            packs.Add(new(Source, HashBytes(manifestBytes), Decode(manifestBytes), Manifest));
            foreach (var (local, locator) in Manifest.Elements.OrderBy(row => row.Key, StringComparer.Ordinal))
            {
                string id = Manifest.Namespace + "::" + local;
                var path = OwnedPath(Path.GetDirectoryName(Source)!, locator.Path, locator.Loc);
                AddElement(id, Source, locator, Documents.Element(path));
            }
        }
        else throw new InvalidDataException("Expected project or pack declaration");

        void AddElement(string id, string manifestPath, Locator locator, Element element)
        {
            string path = OwnedPath(Path.GetDirectoryName(manifestPath)!, locator.Path, locator.Loc);
            if (element.Id != id || element.Kind != locator.Kind)
                throw new BuildError("LOCATOR_MISMATCH", $"Expected {id} ({locator.Kind})", element.Loc);
            if (!locations.TryAdd(id, path) || locations.Count > 16384)
                throw new InvalidDataException("Declaration inventory limit");
            var bytes = Read(path);
            elements.Add(new(path, HashBytes(bytes), Decode(bytes), element));
        }

        // Schema candidates are ephemeral and only admitted by the internal
        // explicit single-schema transaction. Persisted overlays retain the
        // object-only default, and their existing scalar proof is unchanged.
        if (candidateKind is not ("object" or "schema") || candidateKind == "schema" && overlay.Count != 1)
            throw new InvalidDataException("Invalid candidate declaration scope");
        // A confirmed managed-pack edit is materialized only in an
        // isolated Build workspace with a captured-byte reader and one
        // explicitly admitted object ID. Physical Save callers never
        // pass this proof.
        if(approvedOverlayObject is not null&&(rawReader is null||candidateKind!="object"||overlay.Count!=1||Manifest.Kind!="project"))
            throw new InvalidDataException("Invalid isolated managed object candidate");
        if (overlay.Keys.Any(path => !locations.Values.Contains(path, StringComparer.Ordinal)))
            throw new InvalidDataException("Overlay addresses an unregistered declaration");
        foreach (var path in overlay.Keys)
            if (!elements.Any(row => PathComparer.Equals(row.Path, path) && row.Declaration.Kind == candidateKind &&
                                    (approvedOverlayObject is null?PackPaths.Namespace(row.Declaration.Id)==Manifest.Namespace:row.Declaration.Id==approvedOverlayObject)))
                throw new InvalidDataException("Candidate addresses a non-owned or wrong-kind declaration");
        capturedPaths=null;
        projected?.Dispose();
        long verifyStart = readTiming is null ? 0 : Stopwatch.GetTimestamp();
        try
        {
            Registry?.ValidateExactRegistration();
            VerifySources();
        }
        finally
        {
            if (readTiming is not null) readTiming(LegacyReadPhase.SourceVerification, Stopwatch.GetTimestamp() - verifyStart);
        }
        string digest = Digest(original);
        string revision = HashCanonical(new { source = digest, overlays = Digest(overlay) });
        Snapshot = new(digest, revision, Manifest.Kind, Manifest.Namespace, packs.ToArray(), elements.ToArray(),
            Registry?.Warnings.ToArray() ?? [], Manifest.Kind == "project");
        // Timing belongs to this construction, never to the published snapshot.
        this.hashTiming = null;
        this.readTiming = null;
    }

    internal static LegacySnapshot Inspect(string source) => new LegacyRead(source).Snapshot;

    internal string ElementPath(string id) => locations.TryGetValue(id, out var path)
        ? path : throw new KeyNotFoundException($"Unknown declaration {id}");

    internal byte[] Original(string path) => original[path];

    internal byte[] Read(string path)
    {
        if (sealedRead) throw new InvalidOperationException("Loaded snapshot cannot observe new disk inputs; explicitly refresh");
        path = ResolvePath(path);
        if (!original.TryGetValue(path, out var bytes))
        {
            if (original.Count >= 32768) throw new InvalidDataException("Source observation limit");
            // A sealed byte view has no backing file. Enforce the same
            // per-entry and aggregate budgets on its exact bytes below.
            if (!memoryInputs && new FileInfo(path).Length > 4 * 1024 * 1024) throw new InvalidDataException($"Source exceeds read budget: {path}");
            bytes = ReadSource(path);
            if (bytes.Length > 4 * 1024 * 1024) throw new InvalidDataException($"Source exceeds read budget: {path}");
            observedBytes += bytes.Length;
            if (observedBytes > 128L * 1024 * 1024) throw new InvalidDataException("Source observation byte limit");
            original.Add(path, bytes);
        }
        return overlay.TryGetValue(path, out var candidate) ? candidate : bytes;
    }

    internal string ObservedDigestExcept(string path) => Digest(original.Where(p => p.Key != path).ToDictionary(p => p.Key, p => p.Value, PathComparer));

    internal void VerifySources()
    {
        if (sealedRead) throw new InvalidOperationException("Loaded snapshot cannot verify disk; explicitly refresh");
        // Fresh per proof. Only the private in-memory reconstruction has
        // no disk reads here. The independent physical proofs still re-open
        // every materialized file, including changed overlays.
        using var scope=memoryInputs?Documents.BeginCapturedRead():null;
        foreach (var (path, bytes) in original)
            if (!PathComparer.Equals(scope?.Resolve(path)??ResolvePath(path), path) || !ReadSource(path).AsSpan().SequenceEqual(bytes))
                throw new IOException($"Source changed during observation: {path}");
    }

    // A pre-replacement equivalence proof, not a new semantic model. The
    // already parsed manifests define all registered inputs; their exact
    // observed bytes must still match before following their locators.
    // Two complete physical byte observations are retained.
    internal bool ProveIntermediateEquivalent()
    {
        if (sealedRead || !exactRegistration || overlay.Count != 0 || Registry is not { } registry ||
            locations.Count > 2048 ||
            original.Count != Snapshot.Packs.Length + Snapshot.Elements.Length ||
            locations.Count != Snapshot.Elements.Length)
            return false;
        var seen = new HashSet<string>(PathComparer);
        void Observe(string path)
        {
            if (!original.TryGetValue(path, out var expected) || !seen.Add(path) ||
                !PathComparer.Equals(PackPaths.Resolve(path), path) ||
                new FileInfo(path).Length > 4 * 1024 * 1024 ||
                !ReadSource(path).AsSpan().SequenceEqual(expected))
                throw new IOException("Source changed before direct Save; input retained");
        }
        void CheckManifestPath(string ns, string path)
        {
            if (!registry.Paths.TryGetValue(ns, out var expected) || !PathComparer.Equals(path, expected))
                throw new IOException("Registered manifest path changed before direct Save");
            Observe(path);
        }
        if (!PathComparer.Equals(PackPaths.Resolve(Source), Source))
            throw new IOException("Project path changed before direct Save");
        CheckManifestPath(registry.Project.Namespace, Source);
        foreach (var (ns, locator) in registry.Project.Registry)
            CheckManifestPath(ns, PackPaths.Resolve(Path.Combine(Path.GetDirectoryName(Source)!, locator.Path)));
        foreach (var (ns, pack) in registry.Packs)
        {
            string root = Path.GetDirectoryName(registry.Paths[ns])!;
            foreach (var (local, locator) in pack.Elements)
            {
                string path = PackPaths.Owned(root, locator.Path, locator.Loc);
                if (!locations.TryGetValue(ns + "::" + local, out var expected) || !PathComparer.Equals(path, expected))
                    throw new IOException("Registered declaration path changed before direct Save");
                Observe(path);
            }
        }
        if (seen.Count != original.Count)
            throw new IOException("Incomplete source equivalence proof");
        // A fresh independent topology check and original complete reread.
        // No filesystem path observation is cached across either pass.
        foreach (var (ns, locator) in registry.Project.Registry)
            if (!PathComparer.Equals(PackPaths.Resolve(Path.Combine(Path.GetDirectoryName(Source)!, locator.Path)), registry.Paths[ns]))
                throw new IOException("Registered manifest path changed during equivalence proof");
        // Existing Registry proof re-resolves every recorded locator using
        // a new component map for this pass. The 2,048-locator cap above
        // guarantees the original registration recorded the complete set.
        registry.ValidateExactRegistration();
        VerifySources();
        return true;
    }

    private string ResolvePath(string path)
    {
        if(capturedPaths!=null)return capturedPaths.Resolve(path);
        if (readTiming is null) return PackPaths.Resolve(path);
        long start = Stopwatch.GetTimestamp();
        try { return PackPaths.Resolve(path); }
        finally { readTiming(LegacyReadPhase.PathResolve, Stopwatch.GetTimestamp() - start); }
    }

    private string OwnedPath(string root, string path, SourceLocation loc)
    {
        if(capturedPaths!=null)return capturedPaths.Owned(root,path,loc);
        if (readTiming is null) return PackPaths.Owned(root, path, loc);
        long start = Stopwatch.GetTimestamp();
        try { return PackPaths.Owned(root, path, loc); }
        finally { readTiming(LegacyReadPhase.PathResolve, Stopwatch.GetTimestamp() - start); }
    }

    private Element LoadElement(Registry registry, string id)
    {
        if (readTiming is null) return registry.Get(id);
        long start = Stopwatch.GetTimestamp();
        try { return registry.Get(id); }
        finally { readTiming(LegacyReadPhase.ElementLoad, Stopwatch.GetTimestamp() - start); }
    }

    private string HashBytes(byte[] bytes)
    {
        if (hashTiming is null) return JsonData.HashBytes(bytes);
        long start = Stopwatch.GetTimestamp();
        try { return JsonData.HashBytes(bytes); }
        finally { hashTiming(Stopwatch.GetTimestamp() - start); }
    }

    private string HashCanonical(object value)
    {
        if (hashTiming is null) return JsonData.Digest(value);
        long start = Stopwatch.GetTimestamp();
        try { return JsonData.Digest(value); }
        finally { hashTiming(Stopwatch.GetTimestamp() - start); }
    }

    private string Digest(Dictionary<string, byte[]> sources) => HashCanonical(sources
        .OrderBy(row => row.Key, StringComparer.Ordinal).Select(row => new { row.Key, Hash = HashBytes(row.Value) }).ToArray());

    internal static bool HasBom(byte[] bytes) => bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf });
    internal static string Decode(byte[] bytes) => new UTF8Encoding(false, true).GetString(bytes, HasBom(bytes) ? 3 : 0, bytes.Length - (HasBom(bytes) ? 3 : 0));
    internal static byte[] Encode(string text, bool bom)
    {
        byte[] bytes = new UTF8Encoding(false, true).GetBytes(text);
        return bom ? new byte[] { 0xef, 0xbb, 0xbf }.Concat(bytes).ToArray() : bytes;
    }
}
