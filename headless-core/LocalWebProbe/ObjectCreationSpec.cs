using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Explicitly approved local object creation from an unchanged schema, or
// a new schema/object pair. A local anchor hosts target-only negotiation;
// actual fields and pair declaration claims are stable journal targets.
internal sealed class ObjectCreationSpec
{
    public const string Type = "object-create";
    public const string Form = "object:new";
    const string Prefix = "object:create:";
    const string PairPrefix = "pair:create:";
    const string Claim = "$declaration";
    public const string PairScope = "@pair:";
    public bool Pair { get; }
    readonly HashSet<string> reserved;
    readonly HashSet<string> occupiedPaths;
    readonly string projectNamespace;
    public string Anchor { get; }
    public string Schema { get; }
    public IReadOnlyDictionary<string,string> Fields { get; }

    ObjectCreationSpec(string projectNamespace, string anchor, string schema,
        Dictionary<string,string> fields, IEnumerable<string> names, IEnumerable<string> paths, bool pair = false)
    {
        Pair = pair;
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
        // Captured paths use slash separators on both host OSes.
        string parent = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
        string prefix = string.IsNullOrEmpty(parent) ? "" : parent + "/";
        var occupied = paths.Where(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(file => file[prefix.Length..].Split('/')[0]);
        if (schemaId.StartsWith(PairScope,StringComparison.Ordinal))
        {
            string anchor = schemaId[PairScope.Length..];
            if (!declarations.Any(row=>row.Id==anchor && row.Kind=="object" && row.Parent is null &&
                PackPaths.Namespace(row.Id)==project.Namespace) || declarations.Any(row=>row.Parent==anchor))
                throw new InvalidDataException("Pair creation requires an explicit local leaf object anchor");
            return new(project.Namespace,anchor,"",new(StringComparer.Ordinal),project.Elements.Keys,occupied,true);
        }
        var eligible = SchemaAddTarget.Eligible(project.Namespace, declarations).SingleOrDefault(row => row.Schema == schemaId)
            ?? throw new InvalidDataException("Object creation requires an independently owned local schema and sole local leaf anchor");
        var schema = declarations.Single(row => row.Id == schemaId);
        if (schema.Fields.Count is < 1 or > 32 || schema.Fields.Values.Any(field => field.Type is not ("int" or "string" or "bool")))
            throw new InvalidDataException("Object creation requires 1–32 existing single primitive fields");
        return new(project.Namespace, eligible.Owner, schemaId, schema.Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Type, StringComparer.Ordinal),
            project.Elements.Keys, occupied);
    }

    public TargetProjectField Descriptor() => new(Form, Type, true,
        Pair ? JsonSerializer.SerializeToElement(new { pair = true, projectNamespace }) :
        JsonSerializer.SerializeToElement(new { schema = Schema, fields = Fields }));
    string Qualified(string name) => projectNamespace + "::" + name;
    public string Id(string name) => Qualified(Pair ? name.Split(':')[1] : name);
    public string SchemaFor(string name) => Pair ? Qualified(name.Split(':')[0]) : Schema;
    public static string FileName(string name) => "overlay-object-" + name + ".celem";
    bool CanName(string? name) => name is { Length: > 0 and <= 32 } && Regex.IsMatch(name, @"\A[A-Z][a-z0-9]{0,31}\z", RegexOptions.CultureInvariant)
        && !reserved.Contains(name) && !occupiedPaths.Contains(FileName(name));
    bool CanKey(string? key)
    {
        if (!Pair) return CanName(key);
        return key is {Length: > 0 and <= 65} && key.Split(':') is [var schema,var obj] &&
            schema!=obj && CanName(schema) && CanName(obj);
    }
    string MarkerPrefix => Pair ? PairPrefix : Prefix;
    public string? MarkerName(RevisionTarget target) => target.ObjectId == Anchor &&
        target.FieldId?.StartsWith(MarkerPrefix, StringComparison.Ordinal) == true &&
        CanKey(target.FieldId[MarkerPrefix.Length..]) ? target.FieldId[MarkerPrefix.Length..] : null;
    string? ObjectName(string id) => id?.StartsWith(projectNamespace + "::", StringComparison.Ordinal) == true &&
        CanName(id[(projectNamespace.Length + 2)..]) ? id[(projectNamespace.Length + 2)..] : null;
    RevisionTarget Marker(string name) => new(Anchor, MarkerPrefix + name);
    RevisionTarget[] Claims(string key) => [new(SchemaFor(key),Claim),new(Id(key),Claim)];
    public bool Available(RevisionTarget target,RevisionJournal journal) =>
        !Pair || MarkerName(target) is not { } key || Claims(key).All(claim=>!journal.Contains(claim));
    public bool Overlaps(RevisionTarget left,RevisionTarget right) =>
        Pair && MarkerName(left) is { } a && MarkerName(right) is { } b && Claims(a).Intersect(Claims(b)).Any();

    // The target encodes only the two declaration IDs. Definitions and
    // initial values are admitted after the target-only grant.
    bool ValidPair(string key,JsonElement value)
    {
        if (value.ValueKind!=JsonValueKind.Array || value.GetArrayLength() is <1 or >32) return false;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in value.EnumerateArray())
        {
            if(!SchemaAddTarget.Shape(entry))return false;
            var field=SchemaAddTarget.Read(entry);
            if(!names.Add(field.Name))return false;
            try { DirectSchemaSave.ValidateField(SchemaFor(key),field.Name,field.Type); }
            catch(Exception error) when(error is BuildError or InvalidOperationException or ArgumentException){return false;}
        }
        return true;
    }
    IReadOnlyDictionary<string,string> Definition(JsonElement value) => Pair ?
        value.EnumerateArray().Select(SchemaAddTarget.Read).ToDictionary(row=>row.Name,row=>row.Type,StringComparer.Ordinal) : Fields;
    IReadOnlyDictionary<string,JsonElement> Initial(JsonElement value) => Pair ?
        value.EnumerateArray().Select(SchemaAddTarget.Read).ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal) :
        value.EnumerateObject().ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal);

    public bool ValidMarker(RevisionTarget target, JsonElement value)
    {
        if (MarkerName(target) is not { } key) return false;
        if(Pair)return ValidPair(key,value);
        if(value.ValueKind != JsonValueKind.Object)return false;
        var properties = value.EnumerateObject().ToArray();
        return properties.Length == Fields.Count &&
            properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal).SetEquals(Fields.Keys) &&
            properties.All(property => Fields.TryGetValue(property.Name, out var type) && TargetProjectBaseline.AdmissibleEdit(type, property.Value));
    }
    public bool ValidField(RevisionTarget target, JsonElement value) => ObjectName(target.ObjectId) is not null &&
        target.FieldId is not null && (Pair ? target.FieldId!=Claim && new[]{"int","bool","string"}.Any(type=>TargetProjectBaseline.AdmissibleEdit(type,value)) :
            Fields.TryGetValue(target.FieldId, out var type) && TargetProjectBaseline.AdmissibleEdit(type, value));
    public bool CanInitialize(RevisionTarget target, JsonElement value) => ValidMarker(target,value) || ValidField(target,value) ||
        Pair && ObjectName(target.ObjectId) is not null && target.FieldId==Claim && value.ValueKind==JsonValueKind.String && CanKey(value.GetString());

    public RevisionChange[] Changes(RevisionTarget target, JsonElement value)
    {
        string key = MarkerName(target) ?? throw new InvalidOperationException("Creation target required");
        var initial=Initial(value);
        return [new(target,0,value), .. (Pair ? Claims(key).Select(claim=>new RevisionChange(claim,0,JsonSerializer.SerializeToElement(key))) : []),
            .. initial.OrderBy(row=>row.Key,StringComparer.Ordinal)
            .Select(row=>new RevisionChange(new(Id(key),row.Key),0,row.Value))];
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
        return commit.Changes.All(change =>
        {
            if(ObjectName(change.Target.ObjectId) is not { } name)return true;
            if(!Pair)return state.ContainsKey(Marker(name)) && state.ContainsKey(change.Target);
            if(change.Target.FieldId==Claim || !state.ContainsKey(change.Target) ||
                !state.TryGetValue(new(change.Target.ObjectId,Claim),out var claim) ||
                claim.Value.GetString() is not { } key || !CanKey(key) || Id(key)!=change.Target.ObjectId ||
                !state.TryGetValue(Marker(key),out var marker))return false;
            return Definition(marker.Value).TryGetValue(change.Target.FieldId,out var type) &&
                TargetProjectBaseline.AdmissibleEdit(type,change.Value);
        });
    }

    public IEnumerable<string> Created(RevisionJournal journal) => journal.Targets(Anchor)
        .Select(MarkerName).OfType<string>().Order(StringComparer.Ordinal);
    public IReadOnlyDictionary<string,string> ConfirmedDefinition(RevisionJournal journal,string name) => Definition(journal.Get(Marker(name)).Value);
    public string? SchemaForObject(RevisionJournal journal,string id) => Pair && journal.Contains(new(id,Claim)) &&
        journal.Get(new(id,Claim)).Value.GetString() is { } key && Id(key)==id ? SchemaFor(key) : null;
    public TargetProjectField[] ObjectFields(RevisionJournal journal,string name) => ConfirmedDefinition(journal,name).Select(pair =>
        new TargetProjectField(pair.Key,pair.Value,true,journal.Get(new(Id(name),pair.Key)).Value)).ToArray();

    public void Materialize(string manifest, string name, IReadOnlyDictionary<string,string> definition, IReadOnlyDictionary<string,JsonElement> values, Dictionary<string,byte[]> files)
    {
        string id = Id(name), objectName=Pair ? name.Split(':')[1] : name, file = FileName(objectName);
        string schemaId=SchemaFor(name);
        byte[] prior = files[manifest];
        string text = LegacyRead.Decode(prior);
        if(Pair)
        {
            string schemaName=name.Split(':')[0], schemaFile=FileName(schemaName);
            string schemaSource=$"schema {schemaId} {{ " + string.Join(" ",definition.OrderBy(row=>row.Key,StringComparer.Ordinal)
                .Select(row=>$"field {row.Key} single general {row.Value};")) + " }\n";
            var parsedSchema=new Parser(schemaSource,"<new-overlay-schema>").ParseElement();
            if(parsedSchema.Id!=schemaId || parsedSchema.Kind!="schema" || parsedSchema.Fields.Count!=definition.Count ||
                definition.Any(row=>!parsedSchema.Fields.TryGetValue(row.Key,out var field) || field.Type!=row.Value ||
                    field.Kind!="general" || field.Cardinality!="single"))
                throw new InvalidDataException("Schema creation reconstruction mismatch");
            WriteNew(Path.Combine(Path.GetDirectoryName(manifest)!,schemaFile),LegacyRead.Encode(schemaSource,false));
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {schemaName} schema {JsonSerializer.Serialize(schemaFile)};");
        }
        string path = Path.Combine(Path.GetDirectoryName(manifest)!,file);
        string source = $"object {id} {{ use schema {schemaId}; " + string.Join(" ", definition.Keys.Order(StringComparer.Ordinal)
            .Select(field => $"data {field} = {SchemaContracts.FormatDatum(SchemaContracts.FromTransport(values[field],id))};")) + " }\n";
        var parsed = new Parser(source,"<new-overlay-object>").ParseElement();
        if (parsed.Id != id || parsed.Kind != "object" || parsed.Uses is not [var use] || use.Id != schemaId ||
            parsed.Data.Count != definition.Count || definition.Keys.Any(field => !JsonElement.DeepEquals(parsed.Data[field].Scalar!.Value, values[field])))
            throw new InvalidDataException("Object creation reconstruction mismatch");
        text = LegacyDirectDataEdit.InsertStatement(text, $"element {objectName} object {JsonSerializer.Serialize(file)};");
        text = LegacyDirectDataEdit.InsertStatement(text, $"always {id};");
        var manifestBytes = LegacyRead.Encode(text, LegacyRead.HasBom(prior));
        byte[] bytes = LegacyRead.Encode(source,false);
        WriteNew(path,bytes);
        File.WriteAllBytes(manifest,manifestBytes);
        files[manifest] = manifestBytes;
        void WriteNew(string destination,byte[] content)
        {
            if(files.ContainsKey(destination))throw new InvalidDataException("Creation path collision");
            using(var stream=new FileStream(destination,FileMode.CreateNew,FileAccess.Write))stream.Write(content);
            files.Add(destination,content);
        }
    }
}
