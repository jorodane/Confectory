using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// One explicit structural addition slot for an independently owned schema
// and its sole local consumer. The journal value describes both declarations.
internal sealed record SchemaAddTarget(string Schema, string Owner, string[] Reserved)
{
    public const string Type = "schema-add";
    public const string CreateType = "schema-create";
    readonly HashSet<string> reserved = Reserved.ToHashSet(StringComparer.Ordinal);
    public RevisionTarget Target => new(Owner, "schema:add:" + Schema);
    public TargetProjectField Descriptor(bool dynamic = false) => new(Target.FieldId, dynamic ? CreateType : Type, true, JsonSerializer.SerializeToElement<object?>(null));

    public sealed record Addition(string Name, string Type, JsonElement Value);

    public static SchemaAddTarget[] Eligible(string projectNamespace, Element[] declarations)
    {
        bool Local(Element element) => PackPaths.Namespace(element.Id) == projectNamespace;
        bool Mentions(FunctionSignature? signature, string schema) => signature is not null &&
            InformationStructs.SignatureTypes(signature).Any(type => InformationStructs.MatchesType(schema, type));
        var result = new List<SchemaAddTarget>();
        foreach (var schema in declarations.Where(element => element.Kind == "schema" && Local(element) &&
            element.Parent is null && element.Values.Count == 0 &&
            element.Fields.Values.All(field => field.Kind == "general" && field.Cardinality == "single")))
        {
            var users = declarations.Where(element => element.Uses.Any(use => use.Id == schema.Id)).ToArray();
            if (users is not [var owner] || owner.Kind != "object" || !Local(owner) ||
                owner.Parent is not null || owner.Uses.Count(use => use.Kind == "schema") != 1 ||
                !owner.Uses.Any(use => use.Kind == "schema" && use.Id == schema.Id) ||
                declarations.Any(element => element.Parent == schema.Id || element.Parent == owner.Id ||
                    element.Contains.Any(reference => reference.Id == schema.Id) ||
                    element.Fields.Values.Any(field => field.Type == schema.Id) ||
                    Mentions(element.Signature, schema.Id) ||
                    element.Imports.Values.Any(import => Mentions(import.Signature, schema.Id))))
                continue;
            result.Add(new(schema.Id, owner.Id, schema.Fields.Keys.Order(StringComparer.Ordinal).ToArray()));
        }
        return result.OrderBy(target => target.Schema, StringComparer.Ordinal).ToArray();
    }

    public static bool Shape(JsonElement value,bool newPair=false)
    {
        if (value.ValueKind != JsonValueKind.Object) return false;
        var keys = value.EnumerateObject().Select(property => property.Name).ToArray();
        return keys.Length == 3 && keys.ToHashSet(StringComparer.Ordinal).SetEquals(["name", "type", "value"]) &&
            value.GetProperty("name").ValueKind == JsonValueKind.String &&
            value.GetProperty("type").ValueKind == JsonValueKind.String &&
            value.GetProperty("name").GetString()!.Length is > 0 and <= 64 &&
            ((newPair?CreatedValue.Types:CreatedValue.Scalars).Contains(value.GetProperty("type").GetString()!) &&
                TargetProjectBaseline.AdmissibleEdit(value.GetProperty("type").GetString()!,value.GetProperty("value"))||
             newPair&&CreatedValue.IsNominal(value.GetProperty("type").GetString()!)&&TypedDataCatalog.FixedShape(value.GetProperty("value")));
    }

    public bool CanName(string name)
    {
        if (name is null || name.Length is < 1 or > 64 || reserved.Contains(name)) return false;
        try { DirectSchemaSave.ValidateField(Schema, name, "int"); return true; }
        catch (Exception error) when (error is BuildError or InvalidOperationException or ArgumentException) { return false; }
    }

    public bool Valid(JsonElement value)
    {
        if (!Shape(value)) return false;
        var addition = Read(value);
        if (reserved.Contains(addition.Name)) return false;
        try { DirectSchemaSave.ValidateField(Schema, addition.Name, addition.Type); return true; }
        catch (Exception error) when (error is BuildError or InvalidOperationException or ArgumentException) { return false; }
    }

    public static Addition Read(JsonElement value) => new(value.GetProperty("name").GetString()!,
        value.GetProperty("type").GetString()!, value.GetProperty("value").Clone());

    public static bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state,
        IReadOnlyDictionary<RevisionTarget, SchemaAddTarget> targets) =>
        commit.Changes.All(change => !targets.ContainsKey(change.Target) || state[change.Target].Value.ValueKind == JsonValueKind.Null);
}
