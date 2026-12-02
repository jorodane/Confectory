using System.Text.Json;
using Confectory.Headless.Core;

// Dynamic fields use their actual object/field identity. Creation at version
// zero journals the definition and value together; subsequent versions retain
// that definition and change only the scalar value.
internal sealed class DynamicSchemaTargets
{
    readonly Dictionary<string, SchemaAddTarget> owners;
    readonly IReadOnlyDictionary<RevisionTarget, TargetProjectField> fixedFields;

    public DynamicSchemaTargets(TargetProjectBaseline baseline, IReadOnlyDictionary<RevisionTarget, TargetProjectField> fixedFields)
    {
        this.fixedFields = fixedFields;
        owners = baseline.Reconstruction?.Selection is { DynamicFields: true }
            ? baseline.Reconstruction.SchemaAddTargets().ToDictionary(target => target.Owner, StringComparer.Ordinal)
            : new(StringComparer.Ordinal);
    }

    public bool IsDynamic(RevisionTarget target) => !fixedFields.ContainsKey(target) && owners.ContainsKey(target.ObjectId);
    public bool MayCreate(RevisionTarget target) => IsDynamic(target) && owners[target.ObjectId].CanName(target.FieldId);
    public bool Valid(RevisionTarget target, JsonElement value) => IsDynamic(target) &&
        owners[target.ObjectId].Valid(value) && SchemaAddTarget.Read(value).Name == target.FieldId;

    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        foreach (var change in commit.Changes.Where(change => IsDynamic(change.Target)))
            if (state.TryGetValue(change.Target, out var prior) &&
                SchemaAddTarget.Read(prior.Value).Type != SchemaAddTarget.Read(change.Value).Type)
                return false;
        return true;
    }

    public static JsonElement Update(JsonElement confirmed, JsonElement value)
    {
        var addition = SchemaAddTarget.Read(confirmed);
        return JsonSerializer.SerializeToElement(new { name = addition.Name, type = addition.Type, value });
    }

    public IEnumerable<(SchemaAddTarget Target, JsonElement Value)> Additions(RevisionJournal journal)
    {
        foreach (var owner in owners.Values)
            foreach (var target in journal.Targets(owner.Owner).Where(IsDynamic).OrderBy(target => target.FieldId, StringComparer.Ordinal))
                yield return (owner, journal.Get(target).Value.Clone());
    }
}
