using System.Text.Json;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record LoadedSchemaField(string Name, string Kind, string Cardinality, string Type);
public sealed record LoadedSchema(string Id, string Version, LoadedSchemaField[] Fields);
public sealed record LoadedField(string Name, string Kind, string Cardinality, string Type,
    string DeclarationOrigin, bool HasValue, string? DatumOrigin, JsonElement? Scalar, string? Reference);
public sealed record LoadedDataSaveResult(DirectScalarSaveResult Receipt, LegacyLoadedProject View, int RegistryLoads, int ObservedSourceReads, int ParsedDocuments, double ObservationMs, double SourceReadMs, double ValidationMs, int EquivalentCheckpoints);
public sealed record LoadedObject(string Revision, string Id, string? Parent, string? Description, LoadedField[] Fields);

// Explicit saved-declaration snapshot. No mutable Registry/Element escapes.
// Re-open/refresh is a separate operation; the old snapshot remains readable
// even if on-disk sources change. Never use it as a persistence authorization.
public sealed class LegacyLoadedProject
{
    private readonly Registry registry;
    private readonly object gate = new();
    private readonly BuildStatistics statistics;
    private readonly LegacyRead read;
    public string Source { get; }
    public string Revision { get; }
    public string Namespace { get; }
    public int DeclarationCount { get; }
    public int SourceReads => read.SourceReads;
    public int ParsedDocuments => statistics.ParsedDocuments.Count;

    internal LegacyLoadedProject(LegacyRead loaded)
    {
        registry = loaded.Registry ?? throw new InvalidOperationException("ProjectPack required");
        loaded.SealSavedSnapshot();
        read = loaded;
        statistics = registry.Statistics;
        Source = loaded.Source;
        Revision = loaded.Snapshot.Revision;
        Namespace = loaded.Snapshot.Namespace;
        DeclarationCount = loaded.Snapshot.Elements.Length;
    }

    public static LegacyLoadedProject Open(string source) => new(new LegacyRead(source));
    internal static LegacyLoadedProject OpenObserved(string source, Func<string, byte[]> reader) =>
        new(new LegacyRead(source, rawReader: reader));

    // Returns a new complete snapshot; no partial update if refresh throws.
    public LegacyLoadedProject Refresh() => Open(Source);

    // The old view supplies only the expected revision, never source or
    // permission evidence. The existing Save transaction owns every fresh
    // check. Publish precisely its final verified saved-source registry.
    public LoadedDataSaveResult SaveData(string owner, string field, JsonElement value)
    {
        var committed = DirectScalarSave.SaveCoreVerified(Source, owner, field, value, Revision, extended: true);
        return new(committed.Receipt, new LegacyLoadedProject(committed.Verified), committed.RegistryLoads,
            committed.ObservedSourceReads, committed.ParsedDocuments, committed.ObservationMs, committed.SourceReadMs, committed.ValidationMs, committed.EquivalentCheckpoints);
    }

    internal void ValidateForBuild()
    {
        foreach (string target in registry.Project.Targets.Keys)
            RegistryValidation.Validate(registry, target);
    }

    public LoadedSchema ReadSchema(string id)
    {
        lock (gate)
        {
            var schema = registry.Effective(registry.Get(id, "schema", registry.Project.Namespace + "::<project>").Id);
            _ = SchemaContracts.Validate(registry, id);
            var fields = schema.Fields.OrderBy(row => row.Key, StringComparer.Ordinal)
                .Select(row => new LoadedSchemaField(row.Key, row.Value.Kind, row.Value.Cardinality, row.Value.Type)).ToArray();
            // Version of this detached definition projection, never object data.
            return new(id, JsonData.Digest(new { id, fields }), fields);
        }
    }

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
