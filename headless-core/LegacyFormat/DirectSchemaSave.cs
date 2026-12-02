using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Explicit named-schema definition edit, with no inferred schema, field
// default, consumer rewrite, runtime build or other source destination.
public static class DirectSchemaSave
{
    public static DirectScalarSaveResult AddField(string source, string schema, string field, string primitiveType, string expectedRevision) =>
        DirectScalarSave.SaveTransaction(source, schema, field, expectedRevision, "schema",
            read => Prepare(read, schema, field, primitiveType),
            (read, candidate, path, bytes) => Verify(read, candidate, schema, field, primitiveType, path, bytes));

    public static void RemoveField(string source, string schema, string field, string expectedRevision) =>
        throw new NotSupportedException("Field removal requires complete consumer and value impact evidence; declaration metadata alone cannot prove absence of C# or external consumers");

    internal static void ValidateField(string schema, string field, string type)
    {
        if (type is not ("bool" or "int" or "long" or "float" or "double" or "string"))
            throw new InvalidOperationException("Single primitive field type required");
        // Existing grammar/field authoring validator checks the identifier;
        // the probe has no authority over the real registry declaration.
        var probe = new Element { Id = schema, Kind = "schema" };
        SchemaContracts.SetField(probe, field, JsonSerializer.SerializeToElement(new { cardinality = "single", kind = "general", type }));
        // Match the existing InformationStructs generated member boundary,
        // including the enclosing generated CLR type name collision.
        if (!Regex.IsMatch(field, "^[A-Za-z_][A-Za-z_0-9]*$", RegexOptions.CultureInvariant) ||
            field == Generation.Symbol(schema))
            throw new InvalidOperationException("Field must be a supported information CLR member identifier");
    }

    internal static (string Path, byte[] Bytes) Prepare(LegacyRead read, string schema, string field, string type)
    {
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required for schema Save");
        if (PackPaths.Namespace(schema) != registry.Project.Namespace)
            throw new InvalidOperationException("Registered pack is read-only");
        _ = registry.Get(schema, "schema");
        ValidateField(schema, field, type);
        if (registry.Effective(schema).Fields.ContainsKey(field))
            throw new InvalidOperationException("Field already exists in the effective schema");

        // Avoid changing the inheritance meaning of an already-declared
        // same-name field in any registered descendant, even if same type.
        foreach (var row in read.Snapshot.Elements.Where(e => e.Declaration.Kind == "schema"))
        {
            var declaration = row.Declaration;
            if (declaration.Id == schema) continue;
            _ = registry.Effective(declaration.Id); // original cycle/parent checks
            for (string? parent = declaration.Parent; parent is not null; parent = registry.Get(parent, "schema").Parent)
                if (parent == schema && (declaration.Fields.ContainsKey(field) || field == Generation.Symbol(declaration.Id)))
                    throw new InvalidOperationException("A descendant already declares or reserves this field; explicit migration required");
        }
        string path = read.ElementPath(schema);
        byte[] bytes = read.Read(path);
        string text = LegacyRead.Decode(bytes);
        string edited = LegacyDirectDataEdit.InsertStatement(text, $"field {field} single general {type};");
        return (path, LegacyRead.Encode(edited, LegacyRead.HasBom(bytes)));
    }

    internal static void Verify(LegacyRead baseline, LegacyRead candidate, string schema, string field,
        string type, string path, byte[] bytes)
    {
        var exact = Prepare(baseline, schema, field, type);
        if (exact.Path != path || !exact.Bytes.AsSpan().SequenceEqual(bytes) ||
            !candidate.Read(path).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Candidate is not the exact requested schema insertion");
        var before = baseline.Registry!.Get(schema, "schema");
        var after = candidate.Registry!.Get(schema, "schema");
        if (!after.Fields.TryGetValue(field, out var added) || added.Origin != schema ||
            added.Kind != "general" || added.Cardinality != "single" || added.Type != type ||
            after.Fields.Count != before.Fields.Count + 1 ||
            before.Fields.Any(p => !after.Fields.TryGetValue(p.Key, out var retained) || retained != p.Value))
            throw new InvalidDataException("Candidate does not contain exactly the requested field");
        // No implicit repair of previously invalid declarations. Metadata-only
        // validation also detects inherited consumer field ambiguities.
        RegistryValidation.Validate(baseline.Registry, baseline.Registry.Project.Targets.Keys.FirstOrDefault() ?? "common");
        RegistryValidation.Validate(candidate.Registry, candidate.Registry.Project.Targets.Keys.FirstOrDefault() ?? "common");
        candidate.VerifySources();
    }
}
