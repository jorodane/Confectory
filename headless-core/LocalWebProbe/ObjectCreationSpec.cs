using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// One explicitly approved, unchanged local schema. Its existing consumer
// hosts the creation form and target-only negotiation; actual new fields
// are journal targets under the new object ID.
internal sealed class ObjectCreationSpec
{
    public const string Type = "object-create";
    public const string Form = "object:new";
    const string Prefix = "object:create:";
    readonly HashSet<string> reserved;
    readonly HashSet<string> occupiedPaths;
    readonly string projectNamespace;
    public string Anchor { get; }
    public string Schema { get; }
    public IReadOnlyDictionary<string,string> Fields { get; }

    ObjectCreationSpec(string projectNamespace, string anchor, string schema,
        Dictionary<string,string> fields, IEnumerable<string> names, IEnumerable<string> paths)
    {
        this.projectNamespace = projectNamespace;
        Anchor = anchor;
        Schema = schema;
        Fields = fields;
        reserved = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        occupiedPaths = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static ObjectCreationSpec Admit(Manifest project, string path, string schemaId,
        Element[] declarations, IEnumerable<string> paths)
    {
        var eligible = SchemaAddTarget.Eligible(project.Namespace, declarations).SingleOrDefault(row => row.Schema == schemaId)
            ?? throw new InvalidDataException("Object creation requires an independently owned local schema and sole local leaf anchor");
        var schema = declarations.Single(row => row.Id == schemaId);
        if (schema.Fields.Count is < 1 or > 32 || schema.Fields.Values.Any(field => field.Type is not ("int" or "string" or "bool")))
            throw new InvalidDataException("Object creation requires 1–32 existing single primitive fields");
        // Captured paths use slash separators on both host OSes.
        string parent = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
        string prefix = string.IsNullOrEmpty(parent) ? "" : parent + "/";
        var occupied = paths.Where(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(file => file[prefix.Length..].Split('/')[0]);
        return new(project.Namespace, eligible.Owner, schemaId, schema.Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Type, StringComparer.Ordinal),
            project.Elements.Keys, occupied);
    }

    public TargetProjectField Descriptor() => new(Form, Type, true,
        JsonSerializer.SerializeToElement(new { schema = Schema, fields = Fields }));
    public string Id(string name) => projectNamespace + "::" + name;
    public static string FileName(string name) => "overlay-object-" + name + ".celem";
    bool CanName(string? name) => name is { Length: > 0 and <= 32 } && Regex.IsMatch(name, "^[A-Z][a-z0-9]{0,31}$", RegexOptions.CultureInvariant)
        && !reserved.Contains(name) && !occupiedPaths.Contains(FileName(name));
    public string? MarkerName(RevisionTarget target) => target.ObjectId == Anchor &&
        target.FieldId?.StartsWith(Prefix, StringComparison.Ordinal) == true &&
        CanName(target.FieldId[Prefix.Length..]) ? target.FieldId[Prefix.Length..] : null;
    string? ObjectName(string id) => id?.StartsWith(projectNamespace + "::", StringComparison.Ordinal) == true &&
        CanName(id[(projectNamespace.Length + 2)..]) ? id[(projectNamespace.Length + 2)..] : null;
    RevisionTarget Marker(string name) => new(Anchor, Prefix + name);

    public bool ValidMarker(RevisionTarget target, JsonElement value)
    {
        if (MarkerName(target) is null || value.ValueKind != JsonValueKind.Object) return false;
        var properties = value.EnumerateObject().ToArray();
        return properties.Length == Fields.Count &&
            properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal).SetEquals(Fields.Keys) &&
            properties.All(property => Fields.TryGetValue(property.Name, out var type) && TargetProjectBaseline.AdmissibleEdit(type, property.Value));
    }
    public bool ValidField(RevisionTarget target, JsonElement value) => ObjectName(target.ObjectId) is not null &&
        target.FieldId is not null && Fields.TryGetValue(target.FieldId, out var type) && TargetProjectBaseline.AdmissibleEdit(type, value);
    public bool CanInitialize(RevisionTarget target, JsonElement value) => ValidMarker(target,value) || ValidField(target,value);

    public RevisionChange[] Changes(RevisionTarget target, JsonElement value)
    {
        string name = MarkerName(target) ?? throw new InvalidOperationException("Creation target required");
        return [new(target, 0, value), .. Fields.Keys.Order(StringComparer.Ordinal)
            .Select(field => new RevisionChange(new(Id(name),field),0,value.GetProperty(field)))];
    }

    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        var markers = commit.Changes.Where(change => MarkerName(change.Target) is not null).ToArray();
        if (markers.Length != 0)
        {
            if (markers is not [var marker] || state.ContainsKey(marker.Target) || !ValidMarker(marker.Target,marker.Value))
                return false;
            var expected = Changes(marker.Target,marker.Value);
            // Atomic, exact ordered changes: no other field/object can enter a creation.
            return commit.Changes.Length == expected.Length && commit.Changes.Zip(expected).All(pair =>
                pair.First.Target == pair.Second.Target && pair.First.BaseVersion == 0 && !state.ContainsKey(pair.First.Target)
                && JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        // Initial fields may never appear independently; subsequent edits require
        // the exact creation marker and an already confirmed field.
        return commit.Changes.All(change => ObjectName(change.Target.ObjectId) is not { } name ||
            state.ContainsKey(Marker(name)) && state.ContainsKey(change.Target));
    }

    public IEnumerable<string> Created(RevisionJournal journal) => journal.Targets(Anchor)
        .Select(MarkerName).OfType<string>().Order(StringComparer.Ordinal);
    public TargetProjectField[] ObjectFields(RevisionJournal journal,string name) => Fields.Select(pair =>
        new TargetProjectField(pair.Key,pair.Value,true,journal.Get(new(Id(name),pair.Key)).Value)).ToArray();

    public void Materialize(string manifest, string name, IReadOnlyDictionary<string,JsonElement> values, Dictionary<string,byte[]> files)
    {
        string id = Id(name), file = FileName(name);
        string path = Path.Combine(Path.GetDirectoryName(manifest)!,file);
        string source = $"object {id} {{ use schema {Schema}; " + string.Join(" ", Fields.Keys.Order(StringComparer.Ordinal)
            .Select(field => $"data {field} = {SchemaContracts.FormatDatum(SchemaContracts.FromTransport(values[field],id))};")) + " }\n";
        var parsed = new Parser(source,"<new-overlay-object>").ParseElement();
        if (parsed.Id != id || parsed.Kind != "object" || parsed.Uses is not [var use] || use.Id != Schema ||
            parsed.Data.Count != Fields.Count || Fields.Keys.Any(field => !JsonElement.DeepEquals(parsed.Data[field].Scalar!.Value, values[field])))
            throw new InvalidDataException("Object creation reconstruction mismatch");
        byte[] prior = files[manifest];
        string text = LegacyDirectDataEdit.InsertStatement(LegacyRead.Decode(prior), $"element {name} object {JsonSerializer.Serialize(file)};");
        text = LegacyDirectDataEdit.InsertStatement(text, $"always {id};");
        var manifestBytes = LegacyRead.Encode(text, LegacyRead.HasBom(prior));
        byte[] bytes = LegacyRead.Encode(source,false);
        if (files.ContainsKey(path)) throw new InvalidDataException("Creation path collision");
        using (var stream = new FileStream(path,FileMode.CreateNew,FileAccess.Write)) stream.Write(bytes);
        files.Add(path,bytes);
        File.WriteAllBytes(manifest,manifestBytes);
        files[manifest] = manifestBytes;
    }
}
