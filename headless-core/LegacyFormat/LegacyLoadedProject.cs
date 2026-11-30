using System.Text.Json;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record LoadedField(string Name, string Kind, string Cardinality, string Type,
    string DeclarationOrigin, bool HasValue, string? DatumOrigin, JsonElement? Scalar, string? Reference);
public sealed record LoadedObject(string Revision, string Id, string? Parent, string? Description, LoadedField[] Fields);

// Explicit saved-declaration snapshot. No mutable Registry/Element escapes.
// Re-open/refresh is a separate operation; the old snapshot remains readable
// even if on-disk sources change. Never use it as a persistence authorization.
public sealed class LegacyLoadedProject
{
    private readonly Registry registry;
    private readonly object gate = new();
    private readonly BuildStatistics statistics;
    private readonly Func<int> reads;
    public string Source { get; }
    public string Revision { get; }
    public string Namespace { get; }
    public int DeclarationCount { get; }
    public int SourceReads => reads();
    public int ParsedDocuments => statistics.ParsedDocuments.Count;

    private LegacyLoadedProject(string source)
    {
        int count = 0;
        bool sealedRead = false;
        var loaded = new LegacyRead(source, rawReader: path =>
        {
            if (sealedRead) throw new InvalidOperationException("Loaded snapshot cannot observe new disk inputs; explicitly refresh");
            count++;
            return File.ReadAllBytes(path);
        });
        registry = loaded.Registry ?? throw new InvalidOperationException("ProjectPack required");
        statistics = registry.Statistics;
        Source = loaded.Source;
        Revision = loaded.Snapshot.Revision;
        Namespace = loaded.Snapshot.Namespace;
        DeclarationCount = loaded.Snapshot.Elements.Length;
        reads = () => count;
        sealedRead = true;
    }

    public static LegacyLoadedProject Open(string source) => new(source);
    // Returns a new complete snapshot; no partial update if refresh throws.
    public LegacyLoadedProject Refresh() => Open(Source);

    public LoadedObject ReadObject(string id)
    {
        lock (gate)
        {
            var effective = registry.Effective(registry.Get(id, "object", registry.Project.Namespace + "::<project>").Id);
            var fields = SchemaContracts.Fields(registry, id);
            _ = SchemaContracts.Validate(registry, id);
            return new(Revision, id, effective.Parent, effective.Description, fields.OrderBy(p => p.Key, StringComparer.Ordinal).Select(pair =>
            {
                var (name, field) = pair;
                effective.Data.TryGetValue(name, out var datum);
                return new LoadedField(name, field.Kind, field.Cardinality, field.Type, field.Origin,
                    datum is not null, datum?.Origin, datum?.Scalar?.Clone(), datum?.Reference);
            }).ToArray());
        }
    }

    public JsonElement ReadScalar(string id, string field)
    {
        lock (gate)
        {
            var value = registry.Effective(registry.Get(id, "object", registry.Project.Namespace + "::<project>").Id).Data[field];
            if (value.Kind != "general" || value.Scalar is null)
                throw new InvalidOperationException("Only scalar data reads are supported by this method");
            return value.Scalar.Value.Clone();
        }
    }

    public LegacyObjectReference ReadReference(string owner, string field)
    {
        lock (gate) return LegacyReferenceReader.Resolve(registry, owner, field);
    }
}
