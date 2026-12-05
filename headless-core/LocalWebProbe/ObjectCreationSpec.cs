using System.Text.Json;
using System.Text.Json.Serialization;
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
    const string Evolution = "$schema-state";
    const string UsePrefix = "reuse:create:";
    const string FieldPrefix = "schema:field:";
    const string RemovePrefix = "schema:remove:";
    const string RestorePrefix = "schema:restore:";
    const string ArchivePrefix = "$removed:";
    const string PresencePrefix = "object:presence:";
    const string ObjectArchive = "$object-archive";
    public bool RemovalProof { get; }
    public sealed record SchemaView(string Name,string Id,string Owner,int Consumers,long Version,IReadOnlyDictionary<string,string> Fields,IReadOnlyDictionary<string,string>? Removed=null,string[]? Deleted=null,bool AddOnly=false,string[]? Deletable=null,bool Fixed=false,IReadOnlyDictionary<string,string>? Defaults=null,bool Nominal=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool RetirementOnly=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ActiveAdd=false);
    sealed record EvolutionState(int Consumers,Dictionary<string,string> Fields,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] Dictionary<string,string>? Removed=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string[]? Deleted=null);
    sealed record RemovedObject(long Cycle,string Schema,Dictionary<string,string> Fields,Dictionary<string,JsonElement> Values);
    sealed record RemovedField(string Type,Dictionary<string,JsonElement> Values);
    public const string PairScope = "@pair:";
    public const string AutoScope="@integrated";
    public const string MultiScope="@integrated-multi";
    public const string DataScope="@integrated-data";
    public static bool Integrated(string? scope)=>scope is AutoScope or MultiScope or DataScope;
    public bool Pair { get; }
    readonly HashSet<string> reserved;
    readonly HashSet<string> occupiedPaths;
    readonly string projectNamespace;
    // Replayed exclusively from already validated, applied declaration commits.
    // No source, project inventory or unrelated schema scan during Save.
    readonly Dictionary<string,List<string>> consumersBySchema = new(StringComparer.Ordinal);
    readonly Dictionary<string,TypedDataCatalog.FixedSchema> fixedSchemas=new(StringComparer.Ordinal);
    TypedDataCatalog? typed;
    readonly HashSet<string> standalone=new(StringComparer.Ordinal);
    public void RegisterStandalone(string id)=>standalone.Add(id);
    public bool IsStandalone(string id)=>standalone.Contains(id);
    public static RevisionChange StandaloneEvolution(string id,long version,IReadOnlyDictionary<string,string> fields)=>
        new(new(id,Evolution),version,JsonSerializer.SerializeToElement(new EvolutionState(0,fields.ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal))));
    public static long StandaloneVersion(string id,Func<RevisionTarget,RevisionValue?> get)=>get(new(id,Evolution))?.Version??0;

    public bool HasFixed=>fixedSchemas.Count!=0;
    public bool NominalAuthoring=>typed?.AuthoringEnabled==true;
    public bool DynamicPaths {get;private set;}
    public void EnableDynamicPaths(){if(NominalAuthoring)DynamicPaths=true;}
    public TypedDataCatalog.TypeChoice[] TypeChoices()=>NominalAuthoring?typed!.TypeChoices():[];
    public void EnableNominal(TypedDataCatalog catalog)
    {
        if(!Pair||RemovalProof)return;
        EnableFixed(catalog);
        typed=catalog;typed.EnableAuthoring();
    }
    public void EnableFixed(TypedDataCatalog catalog)
    {
        // Without an indexed lifetime proof for new references, admit only
        // the existing closed-to-removal scope. No candidate schema parent,
        // field or object deletion changes can invalidate the captured types.
        if(!Pair||RemovalProof||typed is not null)return;
        typed=catalog;
        foreach(var schema in catalog.FixedSchemas())
        {
            if(importedSchemas.ContainsKey(schema.Id))continue;
            string name=schema.Id[(projectNamespace.Length+2)..];
            if(!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z",RegexOptions.CultureInvariant))continue;
            fixedSchemas.Add(schema.Id,schema);
        }
    }
    bool ValidValue(string type,string owner,JsonElement value,string? schema=null,string? field=null)=>TypedDataCatalog.IsFixedType(type)?
        typed?.ValidFixed(type,owner,value)==true:CreatedValue.IsNominal(type)?
        schema is not null&&field is not null&&typed?.ValidAuthored(schema,field,type,owner,value)==true:TargetProjectBaseline.AdmissibleEdit(type,value);
    public bool ValidCreatedField(string type,RevisionTarget target,JsonElement value,RevisionJournal journal)
    {
        if(TypedDataCatalog.IsFixedType(type))return ValidValue(type,target.ObjectId,value);
        return CreatedValue.IsNominal(type)&&SchemaForObject(journal,target.ObjectId) is { } schema&&
            ValidValue(type,target.ObjectId,value,schema,target.FieldId);
    }
    public bool ValidFixedField(string type,RevisionTarget target,JsonElement value)=>
        TypedDataCatalog.IsFixedType(type)&&ValidValue(type,target.ObjectId,value);
    static JsonElement NativeValue(string type,JsonElement value)=>TypedDataCatalog.IsFixedType(type)?
        TypedDataCatalog.FixedNative(type,value):CreatedValue.ForBuild(type,value);
    public static bool SameValue(SchemaDatum datum,string type,JsonElement value,string owner)=>
        LegacyTypedDataEdit.Same(datum,SchemaContracts.FromTransport(NativeValue(type,value),owner));
    public bool MatchesDefinition(Element schema,IReadOnlyDictionary<string,string> definition)
    {
        if(fixedSchemas.TryGetValue(schema.Id,out var fixedSchema))
            return definition.Count==fixedSchema.Fields.Count&&schema.Fields.Count==fixedSchema.Fields.Count&&
                fixedSchema.Fields.All(row=>definition.TryGetValue(row.Key,out var transport)&&transport==TypedDataCatalog.FixedType(schema.Id,row.Key)&&
                    schema.Fields.TryGetValue(row.Key,out var field)&&field.Type==row.Value.Type&&field.Kind==row.Value.Kind&&field.Cardinality==row.Value.Cardinality);
        return schema.Fields.Count==definition.Count&&definition.All(row=>schema.Fields.TryGetValue(row.Key,out var field)&&
            field.Type==CreatedValue.NativeType(row.Value)&&field.Kind==CreatedValue.Kind(row.Value)&&field.Cardinality==CreatedValue.Cardinality(row.Value));
    }
    readonly Dictionary<string,ImportedSchema> importedSchemas = new(StringComparer.Ordinal);
    readonly Dictionary<string,ImportedSchema> importedConsumers = new(StringComparer.Ordinal);
    public ReferenceLifetimeIndex? Lifetime {get;private set;}
    public void EnableReferenceLifetime(ReconstructionInputs inputs,TargetProjectObject[] projection,TypedDataCatalog? typedData)
    {
        if(!RemovalProof||inputs.Selection is not {Authored:false,ObjectSchema:DataScope})
            throw new InvalidDataException("Closed data-only lifetime proof missing");
        // Capture already proved the sole non-target project manifest.
        // Embedded, exact target tool options are not project metadata.
        var source=inputs.CatalogManifests().First();
        var project=source.Manifest;
        var declarations=project.Elements.Values.Select(locator=>inputs.CatalogDeclaration(source.Path,locator)).ToArray();
        if(declarations.Any(row=>row.Values.Count!=0||row.Options.Count!=0))throw new InvalidDataException("Opaque metadata prevents retirement");
        // Only primitive, direct, locally owned consumers already enrolled in
        // the exact deletion/archive protocol qualify. All non-datum edges
        // remain permanent blockers; datum edges are tracked by the index.
        foreach(var member in importedConsumers.Keys)
            if(member!=Anchor&&project.Entry!=member&&!project.Targets.Values.Any(target=>target.Id==member)&&
                !declarations.Any(row=>References(row,member,includeData:false)))
                importedDeletable.Add(member);
        Lifetime=new ReferenceLifetimeIndex(declarations,projection,typedData);
    }
    public bool IsRetirement(RevisionTarget target,JsonElement value,out string id,out bool present)
    {
        id="";present=false;
        if(MarkerName(target) is not { } key||!IsPresence(key)||value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))return false;
        id=Id(key);present=value.GetBoolean();return true;
    }
    readonly HashSet<string> retirementOnlySchemas=new(StringComparer.Ordinal);
    readonly HashSet<string> importedDeletable = new(StringComparer.Ordinal);
    sealed record ImportedSchema(string Id,string Name,string[] Members,Dictionary<string,string> Fields);
    public sealed record ImportedAddition(string Schema,string Name,string Type,Dictionary<string,JsonElement> Values);

    // Exact declaration inventory at admission, not a scan during a Save.
    // This slice intentionally excludes mixed/inherited/shared external graphs.
    void AdmitImportedSchemas(Manifest project,Element[] declarations,bool lifetimeProof)
    {
        bool Local(Element element)=>PackPaths.Namespace(element.Id)==project.Namespace;
        bool Mentions(FunctionSignature? signature,string schema)=>signature is not null &&
            InformationStructs.SignatureTypes(signature).Any(type=>InformationStructs.MatchesType(schema,type));
        foreach(var schema in declarations.Where(row=>row.Kind=="schema"&&Local(row)&&row.Parent is null&&
            row.Values.Count==0&&row.Fields.Count is >=1 and <32&&
            row.Fields.Values.All(field=>field.Kind=="general"&&field.Cardinality=="single"&&field.Type is "int" or "string" or "bool")))
        {
            string name=schema.Id[(project.Namespace.Length+2)..];
            if(!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z",RegexOptions.CultureInvariant))continue;
            var users=declarations.Where(row=>row.Uses.Any(use=>use.Id==schema.Id)).ToArray();
            if(users.Length<2||users.Any(row=>row.Kind!="object"||!Local(row)||row.Parent is not null||
                row.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema.Id||
                row.Modules.Count!=0||row.Includes.Count!=0||row.Contains.Count!=0||row.Fields.Count!=0||
                row.Data.Count!=schema.Fields.Count||schema.Fields.Any(field=>!row.Data.TryGetValue(field.Key,out var datum)||
                    datum.Origin!=row.Id||datum.Scalar is not { } value||!TargetProjectBaseline.AdmissibleEdit(field.Value.Type,value)))||
                declarations.Any(row=>row.Parent==schema.Id||users.Any(user=>row.Parent==user.Id)||
                    row.Contains.Any(reference=>reference.Id==schema.Id)||
                    row.Fields.Values.Any(field=>field.Type==schema.Id&&(!lifetimeProof||field.Kind!="reference"))||
                    Mentions(row.Signature,schema.Id)||row.Imports.Values.Any(import=>Mentions(import.Signature,schema.Id))||
                    lifetimeProof&&row.Requires.Values.Any(required=>Mentions(required.Signature,schema.Id))))
                continue;
            var imported=new ImportedSchema(schema.Id,name,users.Select(row=>row.Id).Order(StringComparer.Ordinal).ToArray(),
                schema.Fields.ToDictionary(row=>row.Key,row=>row.Value.Type,StringComparer.Ordinal));
            importedSchemas.Add(schema.Id,imported);
            if(lifetimeProof&&declarations.Any(row=>row.Fields.Values.Any(field=>field.Type==schema.Id)))
                retirementOnlySchemas.Add(schema.Id);
            consumersBySchema.Add(schema.Id,imported.Members.ToList());
            foreach(string member in imported.Members)
            {
                importedConsumers.Add(member,imported);
                // The same closed authored/pack proof used for overlay object
                // removal, plus every original semantic reference edge.
                if(RemovalProof&&member!=Anchor&&project.Entry!=member&&
                    !declarations.Any(row=>row.Values.Count!=0)&&
                    !project.Targets.Values.Any(target=>target.Id==member)&&
                    !declarations.Any(row=>References(row,member)))
                    importedDeletable.Add(member);
            }
        }
    }
    internal static bool References(Element row,string id,bool includeParent=true,bool ignoreDirectSchemaUse=false,bool includeData=true)
    {
        bool Datum(SchemaDatum datum)=>datum.Reference==id||
            (datum.Items?.Any(Datum)??false)||(datum.Members?.Values.Any(Datum)??false);
        bool Signature(FunctionSignature? signature)=>signature is not null&&
            InformationStructs.SignatureTypes(signature).Any(type=>InformationStructs.MatchesType(id,type));
        return includeParent&&row.Parent==id||row.Function==id||
            row.Modules.Concat(row.Includes).Concat(row.Uses.Where(use=>!ignoreDirectSchemaUse||row.Kind!="object"||use.Kind!="schema"||use.Id!=id)).Concat(row.Contains)
                .Concat(row.Defaults.Values).Concat(row.Provides.Values).Any(reference=>reference.Id==id)||
            row.Requires.ContainsKey(id)||row.Defaults.ContainsKey(id)||row.Provides.ContainsKey(id)||
            row.Fields.Values.Any(field=>field.Type==id)||
            row.Imports.Values.Any(import=>import.Id==id||import.Scope==id||Signature(import.Signature))||
            Signature(row.Signature)||row.Requires.Values.Any(required=>Signature(required.Signature))||
            includeData&&row.Data.Values.Any(Datum);
    }
    bool ImportedPresence(string key)=>IsPresence(key)&&importedDeletable.Contains(Id(key))&&
        importedConsumers[Id(key)].Id==SchemaFor(key);
    public bool ImportedObject(string id)=>importedConsumers.ContainsKey(id);
    // Only already captured, primitive, direct native consumers are
    // candidates. The separate closed declaration proof checks the
    // complete incoming declaration graph and manifest roots.
    public IEnumerable<(string Schema,string[] Members)> NativeGroupCandidates()=>
        importedSchemas.Values.Select(schema=>(schema.Id,schema.Members.ToArray()));
    public string[] ImportedDeleted(RevisionJournal journal)=>importedSchemas.Values.SelectMany(schema=>
        SchemaViewFor("field:"+schema.Name+":_",journal)!.Deleted??[]).Order(StringComparer.Ordinal).ToArray();
    // Bind the parsed proof to the actual published writable scalar projection.
    public void ValidateImportedProjection(IEnumerable<TargetProjectObject> projection)
    {
        var objects=projection.ToDictionary(row=>row.Id,StringComparer.Ordinal);
        foreach(var (id,schema) in importedConsumers)
            if(!objects.TryGetValue(id,out var row)||schema.Fields.Any(field=>!row.Fields.Any(value=>
                value.Name==field.Key&&value.Type==field.Value&&value.Writable)))
                throw new InvalidDataException("Imported schema consumer projection mismatch");
    }
    public IEnumerable<ImportedAddition> ImportedAdditions(RevisionJournal journal)
    {
        foreach(var schema in importedSchemas.Values.OrderBy(row=>row.Id,StringComparer.Ordinal))
        {
            var current=SchemaViewFor("field:"+schema.Name+":_",journal)!;
            foreach(var field in current.Fields.Where(row=>!schema.Fields.ContainsKey(row.Key)).OrderBy(row=>row.Key,StringComparer.Ordinal))
                yield return new(schema.Id,field.Key,field.Value,schema.Members.Where(id=>!(current.Deleted?.Contains(id,StringComparer.Ordinal)??false)).ToDictionary(id=>id,
                    id=>journal.Get(new(id,field.Key)).Value.Clone(),StringComparer.Ordinal));
        }
    }
    public (string Id,Dictionary<string,string> Fields)? StandaloneGrowth(RevisionCommit commit)
    {
        if(MarkerName(commit.Changes[0].Target) is not { } key||!IsAddField(key)||!standalone.Contains(SchemaFor(key)))return null;
        var evolution=commit.Changes[^1];
        return (SchemaFor(key),evolution.Value.Deserialize<EvolutionState>()!.Fields);
    }
    public void ObserveApplied(RevisionCommit commit)
    {
        Lifetime?.ObserveApplied(commit,this);
        if(!Pair||MarkerName(commit.Changes[0].Target) is not { } key)return;
        string schema=SchemaFor(key);
        if(NominalAuthoring)
        {
            if(IsPresence(key))throw new InvalidDataException("Nominal authoring cannot remove reference targets");
            if(IsField(key))
            {
                var definition=commit.Changes[^1].Value.Deserialize<EvolutionState>()!;
                typed!.UpdateCreatedSchema(schema,definition.Fields);
            }
            else
            {
                if(!IsReuse(key))typed!.RegisterCreatedSchema(schema,Definition(commit.Changes[0].Value));
                typed!.RegisterCreatedObject(Id(key),schema);
                if(DynamicPaths)
                {
                    var definition=IsReuse(key)?commit.Changes[^1].Value.Deserialize<EvolutionState>()!.Fields:Definition(commit.Changes[0].Value);
                    var values=commit.Changes.Where(change=>change.Target.ObjectId==Id(key)&&definition.ContainsKey(change.Target.FieldId))
                        .ToDictionary(change=>change.Target.FieldId,change=>change.Value,StringComparer.Ordinal);
                    typed.RegisterCreatedPaths(schema,Id(key),definition,values);
                }
            }
        }
        if(IsField(key))return;
        if(!consumersBySchema.TryGetValue(schema,out var members))
            consumersBySchema.Add(schema,members=[]);
        if(IsPresence(key)&&!commit.Changes[0].Value.GetBoolean())
        {
            if(!members.Remove(Id(key)))throw new InvalidDataException("Removed object missing from consumer index");
        }
        else
        {
            if(members.Contains(Id(key),StringComparer.Ordinal))throw new InvalidDataException("Duplicate consumer index entry");
            members.Add(Id(key));
        }
    }
    string[]? Consumers(string key,SchemaView schema) =>
        consumersBySchema.TryGetValue(schema.Id,out var members)&&members.Count==schema.Consumers&&!(schema.Deleted?.Any(id=>members.Contains(id,StringComparer.Ordinal))??false)
            &&(standalone.Contains(schema.Id)||(schema.Deleted?.Contains(schema.Owner,StringComparer.Ordinal)??false)||members.Contains(schema.Owner,StringComparer.Ordinal))
            ? members.Order(StringComparer.Ordinal).ToArray():null;
    public RevisionTarget[] AffectedFields(RevisionTarget target,RevisionJournal journal)
    {
        if(MarkerName(target) is { } reuse&&IsReuse(reuse)&&standalone.Contains(SchemaFor(reuse)))
            return [new(SchemaFor(reuse),ContractAuthoring.Fields),new(SchemaFor(reuse),Evolution)];
        if(MarkerName(target) is not { } key||!(IsField(key)||IsPresence(key))||SchemaViewFor(key,journal) is not { } schema||
            Consumers(key,schema) is not { } members)return [];
        if(IsPresence(key))
            return [new(schema.Id,"$consumer:"+Id(key)),new(Id(key),"$presence"),
                ..schema.Fields.Keys.Order(StringComparer.Ordinal).Select(field=>new RevisionTarget(Id(key),field))];
        if(!IsField(key))return [];
        string field=Parts(key)[^1];
        return [new(schema.Id,field),..members.Select(id=>new RevisionTarget(id,field))];
    }
    public long AffectedVersion(RevisionTarget proposal,RevisionTarget affected,RevisionJournal journal)
    {
        if(MarkerName(proposal) is { } key&&IsPresence(key))
        {
            if(affected.FieldId=="$presence")return journal.Contains(proposal)?journal.Get(proposal).Version:0;
            if(affected.FieldId.StartsWith("$consumer:",StringComparison.Ordinal))
                return SchemaViewFor(key,journal)!.Version;
        }
        return journal.Contains(affected)?journal.Get(affected).Version:0;
    }
    public string Anchor { get; }
    public string Schema { get; }
    public IReadOnlyDictionary<string,string> Fields { get; }

    ObjectCreationSpec(string projectNamespace, string anchor, string schema,
        Dictionary<string,string> fields, IEnumerable<string> names, IEnumerable<string> paths, bool pair = false, bool removalProof = false)
    {
        Pair = pair;
        RemovalProof=removalProof;
        this.projectNamespace = projectNamespace;
        Anchor = anchor;
        Schema = schema;
        Fields = fields;
        reserved = names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        occupiedPaths = paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static ObjectCreationSpec Admit(Manifest project, string path, string schemaId,
        Element[] declarations, IEnumerable<string> paths, bool removalProof=false, bool allowEntryAnchor=false,bool lifetimeProof=false)
    {
        // Captured paths use slash separators on both host OSes.
        string parent = path.Contains('/') ? path[..path.LastIndexOf('/')] : "";
        string prefix = string.IsNullOrEmpty(parent) ? "" : parent + "/";
        var occupied = paths.Where(file => file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            .Select(file => file[prefix.Length..].Split('/')[0]);
        if (schemaId.StartsWith(PairScope,StringComparison.Ordinal))
        {
            string anchor = schemaId[PairScope.Length..];
            bool leaf=declarations.Any(row=>row.Id==anchor && row.Kind=="object" && row.Parent is null &&
                PackPaths.Namespace(row.Id)==project.Namespace) && !declarations.Any(row=>row.Parent==anchor);
            // Empty integrated projects have no object to host the authoring
            // form. The existing local entry implementation is a stable,
            // registered target, not a fabricated object or schema.
            if (!leaf && !(allowEntryAnchor && anchor==InitialEntryAnchor(project,declarations)))
                throw new InvalidDataException("Pair creation requires a local leaf object or the admitted initial entry anchor");
            var result=new ObjectCreationSpec(project.Namespace,anchor,"",new(StringComparer.Ordinal),project.Elements.Keys,occupied,true,removalProof);
            result.AdmitImportedSchemas(project,declarations,lifetimeProof);
            return result;
        }
        var eligible = SchemaAddTarget.Eligible(project.Namespace, declarations).SingleOrDefault(row => row.Schema == schemaId)
            ?? throw new InvalidDataException("Object creation requires an independently owned local schema and sole local leaf anchor");
        var schema = declarations.Single(row => row.Id == schemaId);
        if (schema.Fields.Count is < 1 or > 32 || schema.Fields.Values.Any(field => field.Type is not ("int" or "string" or "bool")))
            throw new InvalidDataException("Object creation requires 1–32 existing single primitive fields");
        return new(project.Namespace, eligible.Owner, schemaId, schema.Fields.ToDictionary(pair => pair.Key, pair => pair.Value.Type, StringComparer.Ordinal),
            project.Elements.Keys, occupied);
    }

    internal static string? InitialEntryAnchor(Manifest project,Element[] declarations)
    {
        bool Local(Element row)=>PackPaths.Namespace(row.Id)==project.Namespace;
        if(declarations.Any(row=>Local(row)&&row.Kind=="object"))return null;
        var feature=declarations.SingleOrDefault(row=>row.Id==project.Entry&&Local(row)&&row.Kind=="function");
        if(feature is null||feature.Parent is not null||feature.Provides.Count!=1||
            !feature.Provides.TryGetValue(feature.Id,out var provider))return null;
        var body=declarations.SingleOrDefault(row=>row.Id==provider.Id&&Local(row)&&row.Kind=="implementation");
        return body is not null&&body.Parent is null&&body.Function==feature.Id&&
            feature.Signature!.Matches(body.Signature)&&body.Bodies.Count==1&&
            body.Bodies.TryGetValue("common",out var source)&&source.SourceKind=="csharp"&&
            !declarations.Any(row=>row.Parent==body.Id) ? body.Id : null;
    }

    public TargetProjectField Descriptor() => new(Form, Type, true,
        Pair ? JsonSerializer.SerializeToElement(new { pair = true, projectNamespace }) :
        JsonSerializer.SerializeToElement(new { schema = Schema, fields = Fields }));
    string Qualified(string name) => projectNamespace + "::" + name;
    public bool IsReuse(string key)=>key.StartsWith("use:",StringComparison.Ordinal);
    public bool IsAddField(string key)=>key.StartsWith("field:",StringComparison.Ordinal);
    public bool IsRemove(string key)=>key.StartsWith("remove:",StringComparison.Ordinal);
    public bool IsRestore(string key)=>key.StartsWith("restore:",StringComparison.Ordinal);
    public bool IsField(string key)=>IsAddField(key)||IsRemove(key)||IsRestore(key);
    public bool IsPresence(string key)=>key.StartsWith("presence:",StringComparison.Ordinal);
    public bool IsEvolution(string key)=>IsReuse(key)||IsField(key)||IsPresence(key);
    string[] Parts(string key)=>key.Split(':');
    string LocalSchema(string key)=>Parts(key)[IsEvolution(key)?1:0];
    public string Id(string name) => Qualified(Pair ? Parts(name)[^1] : name);
    public string SchemaFor(string name) => Pair ? Qualified(LocalSchema(name)) : Schema;
    public static string FileName(string name) => "overlay-object-" + name + ".celem";
    bool CanName(string? name) => name is { Length: > 0 and <= 32 } && Regex.IsMatch(name, @"\A[A-Z][a-z0-9]{0,31}\z", RegexOptions.CultureInvariant)
        && !reserved.Contains(name) && !occupiedPaths.Contains(FileName(name));
    bool CanKey(string? key)
    {
        if (!Pair) return CanName(key);
        if(key is not {Length:>0 and <=104})return false;
        var parts=Parts(key);
        if(parts is [var schema,var obj])return schema!=obj&&CanName(schema)&&CanName(obj);
        if(parts is [("use" or "presence"),var used,var added])return used!=added&&(CanName(used)||IsReuse(key)&&fixedSchemas.ContainsKey(Qualified(used)))&&CanName(added)||ImportedPresence(key);
        return parts is [("field" or "remove" or "restore"),var owner,var field]&&(CanName(owner)||parts[0]=="field"&&importedSchemas.ContainsKey(Qualified(owner)))&&field.Length<=64&&
            Regex.IsMatch(field,@"\A[A-Za-z_][A-Za-z_0-9]*\z",RegexOptions.CultureInvariant);
    }
    string MarkerPrefix => Pair ? PairPrefix : Prefix;
    public string? MarkerName(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field)return null;
        string? key=field.StartsWith(MarkerPrefix,StringComparison.Ordinal)?field[MarkerPrefix.Length..]:
            Pair&&field.StartsWith(UsePrefix,StringComparison.Ordinal)?"use:"+field[UsePrefix.Length..]:
            Pair&&field.StartsWith(FieldPrefix,StringComparison.Ordinal)?"field:"+field[FieldPrefix.Length..]:
            Pair&&field.StartsWith(RemovePrefix,StringComparison.Ordinal)?"remove:"+field[RemovePrefix.Length..]:
            Pair&&field.StartsWith(RestorePrefix,StringComparison.Ordinal)?"restore:"+field[RestorePrefix.Length..]:
            Pair&&field.StartsWith(PresencePrefix,StringComparison.Ordinal)?"presence:"+field[PresencePrefix.Length..]:null;
        // Prefix and key shape must agree.
        return CanKey(key)&&Marker(key!).FieldId==field?key:null;
    }
    string? ObjectName(string id) => id?.StartsWith(projectNamespace + "::", StringComparison.Ordinal) == true &&
        CanName(id[(projectNamespace.Length + 2)..]) ? id[(projectNamespace.Length + 2)..] : null;
    RevisionTarget Marker(string key) => new(Anchor,IsReuse(key)?UsePrefix+key[4..]:IsPresence(key)?PresencePrefix+key[9..]:IsRemove(key)?RemovePrefix+key[7..]:IsRestore(key)?RestorePrefix+key[8..]:IsAddField(key)?FieldPrefix+key[6..]:MarkerPrefix+key);
    public RevisionTarget[] DeclarationClaims(RevisionTarget target)=>Pair&&MarkerName(target) is { } key?Claims(key):[];
    RevisionTarget[] Claims(string key) => IsField(key)||IsPresence(key)?[]:IsReuse(key)?[new(Id(key),Claim)]:[new(SchemaFor(key),Claim),new(Id(key),Claim)];
    RevisionTarget EvolutionTarget(string key)=>new(SchemaFor(key),Evolution);
    static RevisionValue? Read(RevisionJournal journal,RevisionTarget target)=>journal.Contains(target)?journal.Get(target):null;
    SchemaView? View(string key,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!Pair)return null;
        string schema=SchemaFor(key);
        if(standalone.Contains(schema))
        {
            var entry=get(EvolutionTarget(key));
            var current=entry?.Value.Deserialize<EvolutionState>();
            return current is null?null:new(LocalSchema(key),schema,Anchor,current.Consumers,entry!.Version,current.Fields,Nominal:true,ActiveAdd:current.Consumers>0&&typed?.CanEvolveStandalone(schema)==true);
        }
        if(fixedSchemas.TryGetValue(schema,out var fixedSchema))
        {
            var entry=get(EvolutionTarget(key));var current=entry?.Value.Deserialize<EvolutionState>();
            var fields=fixedSchema.Fields.ToDictionary(row=>row.Key,row=>TypedDataCatalog.FixedType(schema,row.Key),StringComparer.Ordinal);
            var defaults=fields.Keys.Select(name=>(name,text:typed!.DefaultText(schema,name,get))).Where(row=>row.text is not null)
                .ToDictionary(row=>row.name,row=>row.text!,StringComparer.Ordinal);
            return new(LocalSchema(key),schema,Anchor,current?.Consumers??fixedSchema.Consumers,entry?.Version??0,
                fields,Fixed:true,Defaults:defaults);
        }
        if(importedSchemas.TryGetValue(schema,out var imported))
        {
            var entry=get(EvolutionTarget(key));
            var current=entry?.Value.Deserialize<EvolutionState>();
            return new(imported.Name,schema,imported.Members[0],current?.Consumers??imported.Members.Length,entry?.Version??0,
                current?.Fields??imported.Fields,Deleted:current?.Deleted,AddOnly:true,
                Deletable:imported.Members.Where(importedDeletable.Contains).Select(id=>id[(projectNamespace.Length+2)..]).ToArray(),RetirementOnly:retirementOnlySchemas.Contains(schema));
        }
        var claim=get(new(schema,Claim));
        if(claim?.Value.GetString() is not { } origin||!CanKey(origin)||IsEvolution(origin)||SchemaFor(origin)!=schema ||
            get(Marker(origin)) is not { } marker)return null;
        var evolution=get(EvolutionTarget(key));
        if(evolution is null)
        {
            var definition=Definition(marker.Value);
            return new(LocalSchema(key),schema,Id(origin),1,0,definition,Nominal:definition.Values.Any(CreatedValue.IsNominal));
        }
        var state=evolution.Value.Deserialize<EvolutionState>()!;
        return new(LocalSchema(key),schema,Id(origin),state.Consumers,evolution.Version,state.Fields,state.Removed,state.Deleted,Nominal:state.Fields.Values.Any(CreatedValue.IsNominal));
    }
    public SchemaView? SchemaViewFor(string key,RevisionJournal journal)=>View(key,target=>Read(journal,target));
    public SchemaView? FixedView(string id,RevisionJournal journal)=>fixedSchemas.ContainsKey(id)?
        SchemaViewFor("use:"+id[(projectNamespace.Length+2)..]+":_",journal):null;
    public IEnumerable<SchemaView> Schemas(RevisionJournal journal)=>Created(journal).Where(key=>!IsReuse(key))
        .Select(key=>SchemaViewFor(key,journal)!).Concat(importedSchemas.Values.Select(schema=>SchemaViewFor("field:"+schema.Name+":_",journal)!))
        .Concat(standalone.Order(StringComparer.Ordinal).Select(id=>SchemaViewFor("use:"+id[(projectNamespace.Length+2)..]+":_",journal)!))
        .Concat(fixedSchemas.Keys.Order(StringComparer.Ordinal).Select(id=>SchemaViewFor("use:"+id[(projectNamespace.Length+2)..]+":_",journal)!));
    public long? BasisVersion(RevisionTarget target,RevisionJournal journal)=>
        MarkerName(target) is { } key&&IsEvolution(key)?SchemaViewFor(key,journal)?.Version:null;
    public string? BlockReason(RevisionTarget target,RevisionJournal journal)
    {
        if(MarkerName(target) is not { } key||!Pair)return null;
        if((!IsPresence(key)&&journal.Contains(Marker(key)))||Claims(key).Any(claim=>journal.Contains(claim)))return "stale_revision";
        if(!IsEvolution(key))return null;
        var schema=SchemaViewFor(key,journal);
        if(schema is null)return "unknown_schema";
        if((schema.Fixed||schema.Nominal&&!(schema.ActiveAdd&&IsAddField(key)))&&!IsReuse(key)||schema.RetirementOnly&&!IsPresence(key))return "reference_unverified";
        if((IsReuse(key)||IsPresence(key))&&schema.Removed is {Count:>0})return "pending_field_undo";
        if(IsField(key)&&schema.Deleted is {Length:>0})return "pending_object_undo";
        if(IsPresence(key))
        {
            if(!RemovalProof)return "reference_unverified";
            if(!(schema.Deleted?.Contains(Id(key),StringComparer.Ordinal)??false)&&Lifetime?.HasIncoming(Id(key))==true)return "reference_in_use";
            if(Consumers(key,schema) is null || (!ImportedPresence(key)&&!journal.Contains(new(Id(key),Claim))) ||
                SchemaForObject(journal,Id(key))!=schema.Id)return "unverified_consumers";
        }
        if(IsField(key)&&Consumers(key,schema) is null)return "unverified_consumers";
        string field=Parts(key)[^1];
        if(IsRemove(key)||IsRestore(key))
        {
            if(!RemovalProof)return "reference_unverified";
            if(IsRemove(key)&&(!schema.Fields.ContainsKey(field)||schema.Fields.Count<=1))return "field_unavailable";
            if(IsRestore(key)&&!(schema.Removed?.ContainsKey(field)??false))return "field_unavailable";
        }
        if(IsAddField(key)&&(schema.Fields.Count+(schema.Removed?.Count??0)>=32||schema.Fields.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)||
            (schema.Removed?.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)??false)))return "stale_revision";
        return null;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>BlockReason(target,journal) is null;
    public bool Overlaps(RevisionTarget left,RevisionTarget right) =>
        Pair&&MarkerName(left) is { } a&&MarkerName(right) is { } b&&
        (Claims(a).Intersect(Claims(b)).Any()||SchemaFor(a)==SchemaFor(b)&&(IsEvolution(a)||IsEvolution(b)));

    // The target encodes only the two declaration IDs. Definitions and
    // initial values are admitted after the target-only grant.
    bool ValidPair(string key,JsonElement value)
    {
        if (value.ValueKind!=JsonValueKind.Array || value.GetArrayLength() is <1 or >32) return false;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entry in value.EnumerateArray())
        {
            if(!SchemaAddTarget.Shape(entry,newPair:true))return false;
            var field=SchemaAddTarget.Read(entry);
            if(!names.Add(field.Name)||CreatedValue.IsNominal(field.Type)&&!NominalAuthoring)return false;
            try { CreatedValue.ValidateField(SchemaFor(key),field.Name,field.Type); }
            catch(Exception error) when(error is BuildError or InvalidOperationException or ArgumentException){return false;}
        }
        var definition=Definition(value);
        return !definition.Values.Any(CreatedValue.IsNominal)||typed!.ValidNewSchema(SchemaFor(key),Id(key),definition,Initial(value));
    }
    IReadOnlyDictionary<string,string> Definition(JsonElement value) => Pair ?
        value.EnumerateArray().Select(SchemaAddTarget.Read).ToDictionary(row=>row.Name,row=>row.Type,StringComparer.Ordinal) : Fields;
    IReadOnlyDictionary<string,JsonElement> Initial(JsonElement value) => Pair ?
        value.EnumerateArray().Select(SchemaAddTarget.Read).ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal) :
        value.EnumerateObject().ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal);

    public bool ValidMarker(RevisionTarget target, JsonElement value)
    {
        if (MarkerName(target) is not { } key) return false;
        if(Pair)
        {
            if(IsReuse(key))return value.ValueKind==JsonValueKind.Object;
            if(IsRemove(key)||IsRestore(key))return value.ValueKind==JsonValueKind.True;
            if(IsPresence(key))return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
            if(IsAddField(key))return SchemaAddTarget.Shape(value)&&SchemaAddTarget.Read(value).Name==Parts(key)[^1];
            return ValidPair(key,value);
        }
        if(value.ValueKind != JsonValueKind.Object)return false;
        var properties = value.EnumerateObject().ToArray();
        return properties.Length == Fields.Count &&
            properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal).SetEquals(Fields.Keys) &&
            properties.All(property => Fields.TryGetValue(property.Name, out var type) && TargetProjectBaseline.AdmissibleEdit(type, property.Value));
    }
    public bool ValidField(RevisionTarget target, JsonElement value) =>
        (DynamicPaths&&ObjectName(target.ObjectId) is not null&&target.FieldId.StartsWith(TypedDataCatalog.PathPrefix,StringComparison.Ordinal)&&TypedDataCatalog.Shape(value))||
        ((importedSchemas.ContainsKey(target.ObjectId)||fixedSchemas.ContainsKey(target.ObjectId))&&target.FieldId==Evolution&&value.ValueKind==JsonValueKind.Object)||
        (importedConsumers.ContainsKey(target.ObjectId)&&CreatedValue.Types.Any(type=>TargetProjectBaseline.AdmissibleEdit(type,value)))||
        ObjectName(target.ObjectId) is not null &&
        target.FieldId is not null && (Pair ? target.FieldId!=Claim && (target.FieldId==Evolution ? value.ValueKind==JsonValueKind.Object : (CreatedValue.Types.Any(type=>TargetProjectBaseline.AdmissibleEdit(type,value))||(HasFixed||NominalAuthoring)&&TypedDataCatalog.FixedShape(value))) :
            Fields.TryGetValue(target.FieldId, out var type) && TargetProjectBaseline.AdmissibleEdit(type, value));
    public bool JournalSpecialValue(RevisionTarget target,JsonElement value)=>Pair&&RemovalProof&&
        (MarkerName(target) is { } key&&IsPresence(key)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False ||
         (ObjectName(target.ObjectId) is not null||importedDeletable.Contains(target.ObjectId))&&((target.FieldId.StartsWith(ArchivePrefix,StringComparison.Ordinal)||target.FieldId==ObjectArchive)&&value.ValueKind==JsonValueKind.Object ||
         target.FieldId is not (Claim or Evolution)&&value.ValueKind==JsonValueKind.Null));
    public bool CanInitialize(RevisionTarget target, JsonElement value) => ValidMarker(target,value) || ValidField(target,value) || JournalSpecialValue(target,value) ||
        Pair && ObjectName(target.ObjectId) is not null && target.FieldId==Claim && value.ValueKind==JsonValueKind.String && CanKey(value.GetString());

    public RevisionChange[] Changes(RevisionTarget target,JsonElement value)
    {
        string key=MarkerName(target)??throw new InvalidOperationException("Creation target required");
        var initial=Initial(value);
        return [new(target,0,value),..(Pair?Claims(key).Select(claim=>new RevisionChange(claim,0,JsonSerializer.SerializeToElement(key))):[]),
            ..initial.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new RevisionChange(new(Id(key),row.Key),0,row.Value)),
            ..DynamicPaths?typed!.InitialCreatedPaths(SchemaFor(key),Id(key),Definition(value),initial):[]];
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(MarkerName(target) is not { } key||!ValidMarker(target,value)||(!IsPresence(key)&&get(target)!=null))return null;
        if(!IsEvolution(key))return Changes(target,value);
        var schema=View(key,get);
        if(schema is null||(schema.Fixed||schema.Nominal&&!(schema.ActiveAdd&&IsAddField(key)))&&!IsReuse(key)||schema.RetirementOnly&&!IsPresence(key))return null;
        var fields=schema.Fields.ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal);
        var changes=new List<RevisionChange>{new(target,IsPresence(key)?get(target)?.Version??0:0,value)};
        int consumers=schema.Consumers;
        var removed=schema.Removed?.ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal)??new(StringComparer.Ordinal);
        var deleted=(schema.Deleted??[]).ToHashSet(StringComparer.Ordinal);
        if(IsPresence(key))
        {
            if(!RemovalProof||removed.Count!=0||Consumers(key,schema) is not { } members||
                (!ImportedPresence(key)&&(get(new(Id(key),Claim))?.Value.GetString() is not { } origin||!CanKey(origin)||IsField(origin)||IsPresence(origin)||
                Id(origin)!=Id(key)||SchemaFor(origin)!=schema.Id||get(Marker(origin)) is null)))return null;
            string objectId=Id(key);
            bool present=!deleted.Contains(objectId);
            if(present!=members.Contains(objectId,StringComparer.Ordinal)||value.GetBoolean()==present||present&&Lifetime?.HasIncoming(objectId)==true)return null;
            var archiveTarget=new RevisionTarget(objectId,ObjectArchive);
            var priorArchive=get(archiveTarget);
            if(present)
            {
                var values=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
                foreach(var field in fields.OrderBy(row=>row.Key,StringComparer.Ordinal))
                {
                    var fieldTarget=new RevisionTarget(objectId,field.Key);
                    if(get(fieldTarget) is not { } prior||!TargetProjectBaseline.AdmissibleEdit(field.Value,prior.Value))return null;
                    values.Add(field.Key,prior.Value);
                    changes.Add(new(fieldTarget,prior.Version,JsonSerializer.SerializeToElement<object?>(null)));
                }
                changes.Add(new(archiveTarget,priorArchive?.Version??0,JsonSerializer.SerializeToElement(new RemovedObject(
                    (get(target)?.Version??0)+1,schema.Id,fields,values))));
                deleted.Add(objectId);consumers--;
            }
            else
            {
                if(priorArchive is null||consumers==int.MaxValue)return null;
                var archive=priorArchive.Value.Deserialize<RemovedObject>()!;
                if(archive.Cycle!=get(target)?.Version||archive.Schema!=schema.Id||
                    archive.Fields.Count!=fields.Count||fields.Any(row=>!archive.Fields.TryGetValue(row.Key,out var type)||type!=row.Value)||
                    !archive.Values.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields.Keys))return null;
                foreach(var field in fields.OrderBy(row=>row.Key,StringComparer.Ordinal))
                {
                    var fieldTarget=new RevisionTarget(objectId,field.Key);
                    if(get(fieldTarget) is not { } prior||prior.Value.ValueKind!=JsonValueKind.Null||
                        !TargetProjectBaseline.AdmissibleEdit(field.Value,archive.Values[field.Key]))return null;
                    changes.Add(new(fieldTarget,prior.Version,archive.Values[field.Key]));
                }
                deleted.Remove(objectId);consumers++;
            }
        }
        else if(IsReuse(key))
        {
            if(get(new(Id(key),Claim))!=null||consumers==int.MaxValue||removed.Count!=0)return null;
            var properties=value.EnumerateObject().ToArray();
            if(properties.Length!=fields.Count||!properties.Select(row=>row.Name).ToHashSet(StringComparer.Ordinal).SetEquals(fields.Keys)||
                properties.Any(row=>!ValidValue(fields[row.Name],Id(key),row.Value,schema.Id,row.Name)))return null;
            changes.Add(new(new(Id(key),Claim),0,JsonSerializer.SerializeToElement(key)));
            changes.AddRange(properties.OrderBy(row=>row.Name,StringComparer.Ordinal).Select(row=>new RevisionChange(new(Id(key),row.Name),0,row.Value)));
            if(DynamicPaths)changes.AddRange(typed!.InitialCreatedPaths(schema.Id,Id(key),fields,
                properties.ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal)));
            consumers++;
        }
        else
        {
            if(deleted.Count!=0||Consumers(key,schema) is not { } members)return null;
            string name=Parts(key)[^1];
            var archiveTarget=new RevisionTarget(schema.Id,ArchivePrefix+name);
            foreach(string member in members)
                if(!schema.AddOnly && (get(new(member,Claim))?.Value.GetString() is not { } objectKey||!CanKey(objectKey)||IsField(objectKey)||
                    Id(objectKey)!=member||SchemaFor(objectKey)!=schema.Id||get(Marker(objectKey)) is null))return null;
            if(IsRemove(key))
            {
                if(!RemovalProof||fields.Count<=1||!fields.Remove(name,out string? type)||removed.ContainsKey(name)||get(archiveTarget)!=null)return null;
                var archived=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
                foreach(string member in members)
                {
                    var fieldTarget=new RevisionTarget(member,name);
                    if(get(fieldTarget) is not { } prior||!TargetProjectBaseline.AdmissibleEdit(type,prior.Value))return null;
                    archived.Add(member,prior.Value);
                    changes.Add(new(fieldTarget,prior.Version,JsonSerializer.SerializeToElement<object?>(null)));
                }
                changes.Add(new(archiveTarget,0,JsonSerializer.SerializeToElement(new RemovedField(type,archived))));
                removed.Add(name,type);
            }
            else if(IsRestore(key))
            {
                if(!RemovalProof||!removed.Remove(name,out string? type)||fields.ContainsKey(name)||fields.Count>=32||
                    get(archiveTarget) is not { } archive)return null;
                var archived=archive.Value.Deserialize<RemovedField>()!;
                if(archived.Type!=type||!archived.Values.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(members))return null;
                foreach(string member in members)
                {
                    var fieldTarget=new RevisionTarget(member,name);
                    if(get(fieldTarget) is not { } prior||prior.Value.ValueKind!=JsonValueKind.Null||
                        !TargetProjectBaseline.AdmissibleEdit(type,archived.Values[member]))return null;
                    changes.Add(new(fieldTarget,prior.Version,archived.Values[member]));
                }
                fields.Add(name,type);
            }
            else
            {
                var field=SchemaAddTarget.Read(value);
                if(fields.Count+removed.Count>=32||fields.Keys.Contains(field.Name,StringComparer.OrdinalIgnoreCase)||
                    removed.Keys.Contains(field.Name,StringComparer.OrdinalIgnoreCase))return null;
                try{DirectSchemaSave.ValidateField(schema.Id,field.Name,field.Type);}
                catch(Exception error) when(error is BuildError or InvalidOperationException or ArgumentException){return null;}
                fields.Add(field.Name,field.Type);
                if(standalone.Contains(schema.Id)&&(!schema.ActiveAdd||members.Length==0||
                    typed?.ValidateStandaloneGrowth(schema.Id,fields,members[0],field.Name,field.Value)!=true))return null;
                foreach(string member in members)
                {
                    if(get(new(member,field.Name)) is not null)return null;
                    changes.Add(new(new(member,field.Name),0,field.Value));
                }
            }
        }
        changes.Add(new(EvolutionTarget(key),schema.Version,JsonSerializer.SerializeToElement(new EvolutionState(consumers,fields,removed.Count==0?null:removed,deleted.Count==0?null:deleted.Order(StringComparer.Ordinal).ToArray()))));
        return changes.ToArray();
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Plan(target,value,key=>Read(journal,key));

    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        var markers = commit.Changes.Where(change => MarkerName(change.Target) is not null).ToArray();
        if (markers.Length != 0)
        {
            if (markers is not [var marker] || MarkerName(marker.Target) is not { } markerKey || (!IsPresence(markerKey)&&state.ContainsKey(marker.Target)) || !ValidMarker(marker.Target,marker.Value))
                return false;
            var expected = Plan(marker.Target,marker.Value,key=>state.TryGetValue(key,out var found)?found:null);
            if(expected is null)return false;
            // Atomic, exact ordered changes: no other field/object can enter a creation.
            return commit.Changes.Length == expected.Length && commit.Changes.Zip(expected).All(pair =>
                pair.First.Target == pair.Second.Target && pair.First.BaseVersion == pair.Second.BaseVersion &&
                (state.TryGetValue(pair.First.Target,out var prior)?prior.Version:0)==pair.First.BaseVersion
                && JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        // Initial fields may never appear independently; subsequent edits require
        // the exact creation marker and an already confirmed field.
        return commit.Changes.All(change =>
        {
            if(importedSchemas.ContainsKey(change.Target.ObjectId))return false;
            if(fixedSchemas.ContainsKey(change.Target.ObjectId))return typed?.Find(change.Target)?.IsDefault==true;
            if(importedConsumers.TryGetValue(change.Target.ObjectId,out var imported))
                return state.ContainsKey(change.Target)&&View("field:"+imported.Name+":_",item=>state.TryGetValue(item,out var found)?found:null) is { } current&&
                    !(current.Deleted?.Contains(change.Target.ObjectId,StringComparer.Ordinal)??false)&&current.Fields.TryGetValue(change.Target.FieldId,out var importedType)&&TargetProjectBaseline.AdmissibleEdit(importedType,change.Value);
            if(ObjectName(change.Target.ObjectId) is not { } name)return true;
            if(DynamicPaths&&typed?.IsPath(change.Target)==true)return state.ContainsKey(change.Target);
            if(!Pair)return state.ContainsKey(Marker(name)) && state.ContainsKey(change.Target);
            if(change.Target.FieldId is Claim or Evolution or ObjectArchive || change.Target.FieldId.StartsWith(ArchivePrefix,StringComparison.Ordinal) || !state.ContainsKey(change.Target) ||
                !state.TryGetValue(new(change.Target.ObjectId,Claim),out var claim) ||
                claim.Value.GetString() is not { } key || !CanKey(key) || Id(key)!=change.Target.ObjectId ||
                !state.TryGetValue(Marker(key),out var marker))return false;
            return View(key,item=>state.TryGetValue(item,out var found)?found:null) is { } schema && !(schema.Deleted?.Contains(change.Target.ObjectId,StringComparer.Ordinal)??false) && schema.Fields.TryGetValue(change.Target.FieldId,out var type) &&
                ValidValue(type,change.Target.ObjectId,change.Value,schema.Id,change.Target.FieldId);
        });
    }

    public IEnumerable<string> Created(RevisionJournal journal) => journal.Targets(Anchor)
        .Select(MarkerName).OfType<string>().Where(key=>!IsField(key)&&!IsPresence(key)).Order(StringComparer.Ordinal);
    public bool Present(RevisionJournal journal,string key)=>!Pair||!(SchemaViewFor(key,journal)?.Deleted?.Contains(Id(key),StringComparer.Ordinal)??false);
    public IReadOnlyDictionary<string,string> ConfirmedDefinition(RevisionJournal journal,string name) => Pair?SchemaViewFor(name,journal)!.Fields:Definition(journal.Get(Marker(name)).Value);
    public string? SchemaForObject(RevisionJournal journal,string id) =>
        importedConsumers.TryGetValue(id,out var imported)?imported.Id:
        Pair && journal.Contains(new(id,Claim)) &&
        journal.Get(new(id,Claim)).Value.GetString() is { } key && Id(key)==id ? SchemaFor(key) : null;
    public TargetProjectField[] ObjectFields(RevisionJournal journal,string name) => ConfirmedDefinition(journal,name).Select(pair =>
        new TargetProjectField(pair.Key,pair.Value,true,(typed?.IsGroup(new(Id(name),pair.Key))==true?
            typed.Project(new(Id(name),pair.Key),journal):journal.Get(new(Id(name),pair.Key))).Value)).ToArray();
    public TargetProjectField[] PathFields(RevisionJournal journal,string name)=>!DynamicPaths?[]:
        typed!.Fields(Id(name)).Where(field=>typed.IsPath(new(Id(name),field.Name)))
            .Select(field=>field with{Value=journal.Get(new(Id(name),field.Name)).Value}).ToArray();

    public void Materialize(string manifest, string name, IReadOnlyDictionary<string,string> definition, IReadOnlyDictionary<string,JsonElement> values, Dictionary<string,byte[]> files,bool present=true)
    {
        string id = Id(name), objectName=Pair ? Parts(name)[^1] : name, file = FileName(objectName);
        string schemaId=SchemaFor(name);
        byte[] prior = files[manifest];
        string text = LegacyRead.Decode(prior);
        if(Pair&&!IsReuse(name))
        {
            string schemaName=LocalSchema(name), schemaFile=FileName(schemaName);
            string schemaSource=$"schema {schemaId} {{ " + string.Join(" ",definition.OrderBy(row=>row.Key,StringComparer.Ordinal)
                .Select(row=>$"field {row.Key} {CreatedValue.Cardinality(row.Value)} {CreatedValue.Kind(row.Value)} {CreatedValue.NativeType(row.Value)};")) + " }\n";
            var parsedSchema=new Parser(schemaSource,"<new-overlay-schema>").ParseElement();
            if(parsedSchema.Id!=schemaId || parsedSchema.Kind!="schema" || parsedSchema.Fields.Count!=definition.Count ||
                definition.Any(row=>!parsedSchema.Fields.TryGetValue(row.Key,out var field) || field.Type!=CreatedValue.NativeType(row.Value) ||
                    field.Kind!=CreatedValue.Kind(row.Value) || field.Cardinality!=CreatedValue.Cardinality(row.Value)))
                throw new InvalidDataException("Schema creation reconstruction mismatch");
            WriteNew(Path.Combine(Path.GetDirectoryName(manifest)!,schemaFile),LegacyRead.Encode(schemaSource,false));
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {schemaName} schema {JsonSerializer.Serialize(schemaFile)};");
        }
        if(!present)
        {
            if(Pair&&!IsReuse(name))
            {
                byte[] schemaManifest=LegacyRead.Encode(text,LegacyRead.HasBom(prior));
                File.WriteAllBytes(manifest,schemaManifest);files[manifest]=schemaManifest;
            }
            return;
        }
        string path = Path.Combine(Path.GetDirectoryName(manifest)!,file);
        string source = $"object {id} {{ use schema {schemaId}; " + string.Join(" ", definition.Keys.Order(StringComparer.Ordinal)
            .Select(field => $"data {field} = {SchemaContracts.FormatDatum(SchemaContracts.FromTransport(NativeValue(definition[field],values[field]),id))};")) + " }\n";
        var parsed = new Parser(source,"<new-overlay-object>").ParseElement();
        if (parsed.Id != id || parsed.Kind != "object" || parsed.Uses is not [var use] || use.Id != schemaId ||
            parsed.Data.Count != definition.Count || definition.Keys.Any(field => !SameValue(parsed.Data[field],definition[field],values[field],id)))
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
