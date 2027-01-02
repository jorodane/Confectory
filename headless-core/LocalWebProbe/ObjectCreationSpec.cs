using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Explicitly approved local object creation from an unchanged schema, or
// a new schema/object pair. A local anchor hosts target-only negotiation;
// actual fields and pair declaration claims are stable journal targets.
internal sealed partial class ObjectCreationSpec
{
    public const string Type = "object-create";
    public const string Form = "object:new";
    const string Prefix = "object:create:";
    const string PairPrefix = "pair:create:";
    const string Claim = "$declaration";
    internal IReadOnlyDictionary<string,string>? ActiveInstanceFields(RevisionJournal journal,string id)
    {
        var claim=new RevisionTarget(id,Claim);
        if(!Pair||!journal.Contains(claim)||journal.Get(claim).Value.GetString() is not {} key||
            Id(key)!=id||!Present(journal,key))return null;
        return ConfirmedDefinition(journal,key);
    }
    const string Evolution = "$schema-state";
    const string UsePrefix = "reuse:create:";
    const string FieldPrefix = "schema:field:";
    const string RemovePrefix = "schema:remove:";
    const string RestorePrefix = "schema:restore:";
    const string RenamePrefix = "schema:rename:";
    const string ArchivePrefix = "$removed:";
    const string PresencePrefix = "object:presence:";
    const string ObjectArchive = "$object-archive";
    public bool RemovalProof { get; }
    public sealed record SchemaView(string Name,string Id,string Owner,int Consumers,long Version,IReadOnlyDictionary<string,string> Fields,IReadOnlyDictionary<string,string>? Removed=null,string[]? Deleted=null,bool AddOnly=false,string[]? Deletable=null,bool Fixed=false,IReadOnlyDictionary<string,string>? Defaults=null,bool Nominal=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool RetirementOnly=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ActiveAdd=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool FieldLifecycle=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] long? OwnershipRevision=null,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ReferenceLocked=false,[property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? ReferenceType=null);
    sealed record EvolutionState(int Consumers,Dictionary<string,string> Fields,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] Dictionary<string,string>? Removed=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string[]? Deleted=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] FieldRename? LastRename=null);
    sealed record FieldRename(string From,string To);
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
    ManagedDeclarationNames? managed;
    readonly HashSet<string> managedImported=new(StringComparer.Ordinal);
    readonly HashSet<string> capturedFieldLifecycle=new(StringComparer.Ordinal);
    bool managedMigrationProof;
    readonly HashSet<string> managedManifestUses=new(StringComparer.Ordinal);
    public bool IsManagedImported(string id)=>managedImported.Contains(id);
    public bool UsesCapturedFieldLifecycle(string id)=>capturedFieldLifecycle.Contains(id);
    public void EnableManagedOwners(ReconstructionInputs inputs)
    {
        if(!Pair||RemovalProof||inputs.Selection?.ManagedAuthoring!=true)return;
        managed=ManagedDeclarationNames.Admit(inputs);
        if(managed.Owners().Length==0)return;
        var closed=new ClosedContractProof(inputs);if(!closed.Enabled)return;
        var rows=inputs.CatalogManifests().ToArray();
        var declarations=rows.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToArray();
        // Unknown native metadata or an opaque body may denote unindexed
        // contracts; no assumption that arbitrary C# can be migrated.
        if(declarations.Any(element=>element.Values.Count!=0))return;
        foreach(var (manifest,_) in rows)
        {
            if(manifest.Entry is { } entry)managedManifestUses.Add(entry);
            managedManifestUses.UnionWith(manifest.Always.Select(edge=>edge.Id));
            managedManifestUses.UnionWith(manifest.Targets.Values.Select(edge=>edge.Id));
        }
        managedMigrationProof=true;
        foreach(string owner in managed.Owners())AdmitImportedSchemas(rows[0].Manifest,declarations,false,owner,closed);
        var inventory=declarations.ToDictionary(element=>element.Id,StringComparer.Ordinal);
        foreach(string id in managedImported)
        {
            var schema=inventory[id];var members=importedSchemas[id].Members.Select(member=>inventory[member]).ToArray();
            if(ManagedCapturedContract.FieldRemovalEligible(schema,LegacyRead.Decode(inputs.Files[schema.Loc.File]),members,
                member=>LegacyRead.Decode(inputs.Files[member.Loc.File])))capturedFieldLifecycle.Add(id);
        }
    }
    internal bool UsesTypedCatalog(TypedDataCatalog catalog)=>ReferenceEquals(typed,catalog);
    internal void GrantEmptyManaged(LiveManagedPack pack)
    {
        if(!Pair||RemovalProof||!NominalAuthoring)throw new InvalidDataException("Managed authoring not admitted");
        (managed??=new ManagedDeclarationNames(projectNamespace)).GrantEmptyManaged(pack);
    }
    public string[] ManagedOwners()=>managed?.Owners()??[];
    public string? KeyForId(string id)=>fixedSchemaKeys.FirstOrDefault(row=>row.Value==id).Key??managed?.Key(id)??(id.StartsWith(projectNamespace+"::",StringComparison.Ordinal)?id[(projectNamespace.Length+2)..]:null);
    string Owner(string key)=>managed?.Owner(key)??projectNamespace;
    // Replayed exclusively from already validated, applied declaration commits.
    // No source, project inventory or unrelated schema scan during Save.
    readonly Dictionary<string,List<string>> consumersBySchema = new(StringComparer.Ordinal);
    readonly Dictionary<string,TypedDataCatalog.FixedSchema> fixedSchemas=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> fixedSchemaKeys=new(StringComparer.Ordinal);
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
    public TypedDataCatalog.TypeChoice[] TypeChoices(Func<string,bool> readable)=>NominalAuthoring?typed!.TypeChoices(readable):[];
    public void EnableNominal(TypedDataCatalog catalog)
    {
        if(!Pair||RemovalProof)return;
        catalog.EnableAuthoring();
        EnableFixed(catalog);
        typed=catalog;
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
            if(importedSchemas.ContainsKey(schema.Id)||schema.Id==WidgetLayouts.Panel&&!catalog.AuthoringEnabled)continue;
            if(schema.Id is TypedDataCatalog.LayoutPanel or TypedDataCatalog.LayoutControl or WidgetLayouts.Button or WidgetLayouts.Panel or WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed or WidgetLayouts.Sprite||WidgetLayouts.DefinitionSchema(schema.Id)||WidgetLayouts.IsIO(schema.Id))
                fixedSchemaKeys.Add(schema.Id.Replace("::","/",StringComparison.Ordinal),schema.Id);
            else
            {
                string name=schema.Id[(projectNamespace.Length+2)..];
                if(!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z",RegexOptions.CultureInvariant))continue;
            }
            fixedSchemas.Add(schema.Id,schema);
        }
    }
    bool ValidValue(string type,string owner,JsonElement value,string? schema=null,string? field=null)=>
        type=="string"&&schema==WidgetLayouts.SoundType&&field is "StandardCaptions" or "ClosedCaptions"&&typed?.Widgets?.CaptionView==true?
        typed.Widgets.CaptionBudget(value):TypedDataCatalog.IsFixedType(type)?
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
    // Language values are native direct strings, including empty translations.
    string FixedTransport(string schema,string field)=>schema==WidgetLayouts.Button&&field is "Panel" or "Action"||schema==WidgetLayouts.Embed&&field=="SourceUI"?TypedDataCatalog.FixedType(schema,field):
        schema is WidgetLayouts.Button or WidgetLayouts.Panel or WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed or WidgetLayouts.Sprite||WidgetLayouts.IsIO(schema)?fixedSchemas[schema].Fields[field].Type:WidgetLayouts.DefinitionSchema(schema)?"string":TypedDataCatalog.FixedType(schema,field);
    internal bool ButtonCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Button;
    internal bool DocumentCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Panel;
    internal bool EmbedCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Embed;
    internal bool ImageCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Image;
    internal bool TextCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Text;
    internal bool SpriteCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&SchemaFor(key)==WidgetLayouts.Sprite;
    internal bool IOCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&WidgetLayouts.IsIO(SchemaFor(key));
    internal bool LanguageCreation(RevisionTarget target)=>MarkerName(target) is { } key&&IsReuse(key)&&WidgetLayouts.DefinitionSchema(SchemaFor(key));
    public bool MatchesDefinition(Element schema,IReadOnlyDictionary<string,string> definition)
    {
        if(fixedSchemas.TryGetValue(schema.Id,out var fixedSchema))
            return definition.Keys.All(fixedSchema.Fields.ContainsKey)&&schema.Fields.Count==fixedSchema.Fields.Count&&
                fixedSchema.Fields.All(row=>(definition.TryGetValue(row.Key,out var transport)?transport==FixedTransport(schema.Id,row.Key):
                    WidgetLayouts.Sizable(schema.Id)&&WidgetLayouts.OptionalLayoutField(row.Key)||
                    (schema.Id,row.Key) is (WidgetLayouts.Panel,"DocumentTitle") or (WidgetLayouts.Button,"Text"))&&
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
        if(declarations.Any(row=>row.Options.Count!=0||row.Values.Count!=0&&!NativeProjectView.ClosedPresentation(row)))throw new InvalidDataException("Opaque metadata prevents retirement");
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
    void AdmitImportedSchemas(Manifest project,Element[] declarations,bool lifetimeProof,string? managedOwner=null,ClosedContractProof? managedProof=null)
    {
        bool Local(Element element)=>PackPaths.Namespace(element.Id)==(managedOwner??project.Namespace);
        bool Mentions(FunctionSignature? signature,string schema)=>signature is not null &&
            InformationStructs.SignatureTypes(signature).Any(type=>InformationStructs.MatchesType(schema,type));
        foreach(var schema in declarations.Where(row=>row.Kind=="schema"&&Local(row)&&row.Parent is null&&
            row.Values.Count==0&&row.Fields.Count is >=1 and <32&&
            row.Fields.Values.All(field=>field.Kind=="general"&&field.Cardinality=="single"&&field.Type is "int" or "string" or "bool")))
        {
            string localName=schema.Id[((managedOwner??project.Namespace).Length+2)..];
            string name=managedOwner is null?localName:managedOwner+"/"+localName;
            if(!Regex.IsMatch(localName,@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z",RegexOptions.CultureInvariant))continue;
            var users=declarations.Where(row=>row.Uses.Any(use=>use.Id==schema.Id)).ToArray();
            if(managedOwner is null&&users.Length<2||users.Any(row=>row.Kind!="object"||!Local(row)||row.Parent is not null||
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
            if(managedOwner is not null&&(managedProof?.AllowsKnownSchemaUses(schema.Id,users.Length)!=true||managedManifestUses.Contains(schema.Id)||declarations.Any(row=>row.Id!=schema.Id&&References(row,schema.Id,ignoreDirectSchemaUse:true))))continue;
            var imported=new ImportedSchema(schema.Id,name,users.Select(row=>row.Id).Order(StringComparer.Ordinal).ToArray(),
                schema.Fields.ToDictionary(row=>row.Key,row=>row.Value.Type,StringComparer.Ordinal));
            importedSchemas.Add(schema.Id,imported);
            if(managedOwner is not null)managedImported.Add(schema.Id);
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
        importedSchemas.Values.Where(schema=>!propertyMixedSchemas.Contains(schema.Id)).Select(schema=>(schema.Id,schema.Members.ToArray()));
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
    public sealed record ImportedRemoval(string Schema,string Name,string Type,string[] Consumers);
    public IEnumerable<ImportedRemoval> ImportedRemovals(RevisionJournal journal)
    {
        foreach(var schema in importedSchemas.Values.Where(row=>capturedFieldLifecycle.Contains(row.Id)).OrderBy(row=>row.Id,StringComparer.Ordinal))
        {
            var current=SchemaViewFor("field:"+schema.Name+":_",journal)!;
            foreach(var field in schema.Fields.Where(row=>!current.Fields.ContainsKey(row.Key)).OrderBy(row=>row.Key,StringComparer.Ordinal))
                yield return new(schema.Id,field.Key,field.Value,schema.Members.Where(id=>!(current.Deleted?.Contains(id,StringComparer.Ordinal)??false)).ToArray());
        }
    }
    public bool FieldRetired(RevisionTarget target,RevisionJournal journal)=>importedConsumers.TryGetValue(target.ObjectId,out var schema)&&
        capturedFieldLifecycle.Contains(schema.Id)&&schema.Fields.ContainsKey(target.FieldId)&&
        !(SchemaViewFor("field:"+schema.Name+":_",journal)?.Fields.ContainsKey(target.FieldId)??false);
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
    internal sealed record SchemaPresentationChange(string Id,IReadOnlyDictionary<string,string> Fields,string? From=null,string? To=null,string? Restore=null);
    internal SchemaPresentationChange? PresentationSchema(IReadOnlyList<RevisionChange> changes)
    {
        if(!Pair||changes.Count==0||MarkerName(changes[0].Target) is not { } key||IsPresence(key)||IsReuse(key))return null;
        if(!IsField(key))return new(SchemaFor(key),Definition(changes[0].Value));
        var state=changes.LastOrDefault(change=>change.Target==EvolutionTarget(key))?.Value.Deserialize<EvolutionState>();
        if(state is null)return null;
        var parts=Parts(key);
        return new(SchemaFor(key),state.Fields,IsRename(key)?parts[2]:null,IsRename(key)?parts[^1]:null,IsRestore(key)?parts[^1]:null);
    }
    public void ObserveApplied(RevisionCommit commit,bool presentationOnly=false)
    {
        Lifetime?.ObserveApplied(commit,this);
        if(!presentationOnly&&managedMigrationProof&&!(MarkerName(commit.Changes[0].Target) is { } confirmed&&IsField(confirmed)&&managedImported.Contains(SchemaFor(confirmed)))&&
            commit.Changes.Any(change=>change.Target.FieldId.Length==0||!char.IsAsciiLetter(change.Target.FieldId[0])||
                !change.Target.FieldId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')||change.Value.ValueKind is not (JsonValueKind.Number or JsonValueKind.String or JsonValueKind.True or JsonValueKind.False)))
            managedMigrationProof=false;
        if(RemovalTarget(commit.Changes[0].Target)){ObserveRemoval(commit);return;}
        if(ObserveInline(commit))return;
        if(CopyTarget(commit.Changes[0].Target)){ObserveCopies(commit);return;}
        if(!Pair||MarkerName(commit.Changes[0].Target) is not { } key)return;
        string schema=SchemaFor(key);
        if(IsReuse(key))typed?.Widgets?.RegisterDefinition(Id(key),schema,commit.Changes[0].Value);
        if(NominalAuthoring)
        {
            if(IsPresence(key))throw new InvalidDataException("Nominal authoring cannot remove reference targets");
            if(IsField(key))
            {
                var definition=commit.Changes[^1].Value.Deserialize<EvolutionState>()!;
                if(managedImported.Contains(schema))typed!.UpdateProvenManagedSchema(schema,definition.Fields,commit.Changes.Where(change=>importedConsumers.TryGetValue(change.Target.ObjectId,out var owner)&&owner.Id==schema));
                else if(propertyLifecycle?.Invoke(schema)==true)typed!.UpdateProvenLocalPropertySchema(schema,definition.Fields,commit.Changes.Where(change=>importedConsumers.TryGetValue(change.Target.ObjectId,out var owner)&&owner.Id==schema));
                else typed!.UpdateCreatedSchema(schema,definition.Fields);
            }
            else
            {
                if(!IsReuse(key))typed!.RegisterCreatedSchema(schema,Definition(commit.Changes[0].Value));
                typed!.RegisterCreatedObject(Id(key),schema,direct:true);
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
            &&(standalone.Contains(schema.Id)||schema.AddOnly&&schema.Consumers==0||(schema.Deleted?.Contains(schema.Owner,StringComparer.Ordinal)??false)||members.Contains(schema.Owner,StringComparer.Ordinal))
            ? members.Order(StringComparer.Ordinal).ToArray():null;
    // Read the same closed consumer index used by Plan. An inherited or
    // otherwise unproved graph cannot be projected as a partial list.
    internal string[]? ManagedFieldConsumers(string id,long version,RevisionJournal journal,bool lifecycle)
    {
        if(!Pair||managed?.Key(id) is not { } name||!name.Contains('/')||
            managedImported.Contains(id)&&!managedMigrationProof)return null;
        string key="field:"+name+":_"; // schema lookup only, as in Schemas()
        if(!CanKey(key)||SchemaViewFor(key,journal) is not { } view||view.Id!=id||view.Version!=version||
            view.Fixed||view.RetirementOnly||view.Nominal&&!view.ActiveAdd||view.Deleted is {Length:>0}||
            view.AddOnly&&!managedImported.Contains(id))return null;
        if(lifecycle ? !view.FieldLifecycle||view.Nominal||!view.Fields.Values.Any(type=>type is "int" or "bool" or "string")
                  : view.Fields.Count+(view.Removed?.Count??0)>=32)return null;
        return Consumers(key,view);
    }
    // Read only the selected primitive. To preview removal, run the actual
    // restore planner over a private overlay of its proposed changes. Neither
    // plan writes the journal or mutates the consumer index.
    internal (RevisionTarget Target,string Type,JsonElement[] Values)? ManagedFieldRecovery(
        string id,string mode,string field,string[] members,RevisionJournal journal)
    {
        if(mode is not ("remove" or "restore")||managed?.Key(id) is not { } name)return null;
        string key=$"{mode}:{name}:{field}";
        if(!CanKey(key)||SchemaViewFor(key,journal) is not { } schema||schema.Id!=id||
            (mode=="remove"?schema.Fields:schema.Removed)?.GetValueOrDefault(field) is not { } type||
            type is not ("int" or "bool" or "string"))return null;
        var target=Marker(key);
        var yes=JsonSerializer.SerializeToElement(true);
        if(!Available(target,journal)||Plan(target,yes,t=>Read(journal,t)) is not { } plan)return null;
        if(mode=="remove")
        {
            var overlay=plan.ToDictionary(c=>c.Target,c=>new RevisionValue(checked(c.BaseVersion+1),c.Value));
            if(Plan(Marker($"restore:{name}:{field}"),yes,t=>overlay.GetValueOrDefault(t)??Read(journal,t)) is not { } inverse)return null;
            plan=inverse;
        }
        var restored=plan.Where(c=>c.Target.FieldId==field).ToDictionary(c=>c.Target.ObjectId,c=>c.Value,StringComparer.Ordinal);
        if(restored.Count!=members.Length||members.Any(member=>!restored.ContainsKey(member)))return null;
        if(mode=="remove"&&members.Any(member=>!JsonElement.DeepEquals(journal.Get(new(member,field)).Value,restored[member])))return null;
        return (target,type,members.Select(member=>restored[member]).ToArray());
    }
    // Reversing the latest rename is a new migration of today's values.
    // Only suggest the pair if the normal planner still accepts it.
    internal object? ManagedRenameBack(string id,RevisionJournal journal)
    {
        if(managed?.Key(id) is not { } name||
            Read(journal,new(id,Evolution))?.Value.Deserialize<EvolutionState>()?.LastRename is not { } last)return null;
        var target=Marker($"rename:{name}:{last.To}:{last.From}");
        if(!Available(target,journal)||Plan(target,JsonSerializer.SerializeToElement(true),t=>Read(journal,t)) is null)return null;
        return new{from=last.To,to=last.From};
    }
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
        if(IsRename(key))
        {
            string from=Parts(key)[2];
            return [new(schema.Id,from),..members.Select(id=>new RevisionTarget(id,from)),new(schema.Id,field),..members.Select(id=>new RevisionTarget(id,field))];
        }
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
        Element[] declarations, IEnumerable<string> paths, bool removalProof=false, bool allowEntryAnchor=false,bool lifetimeProof=false,IReadOnlyDictionary<string,byte[]>? capture=null)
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
            // Literal-only, single-pack data contracts (no mutable
            // reference lifetime index). Require every native consumer
            // and exact primitive source statement before admitting edits.
            if(removalProof&&!lifetimeProof&&capture is not null&&declarations.All(row=>row.Values.Count==0&&row.Options.Count==0))
            {
                var inventory=declarations.ToDictionary(row=>row.Id,StringComparer.Ordinal);
                foreach(var entry in result.importedSchemas.Values)
                {
                    if(project.Entry==entry.Id||project.Always.Any(edge=>edge.Id==entry.Id)||project.Targets.Values.Any(edge=>edge.Id==entry.Id)||
                        declarations.Any(row=>row.Id!=entry.Id&&References(row,entry.Id,ignoreDirectSchemaUse:true)))continue;
                    var localSchema=inventory[entry.Id];
                    if(ManagedCapturedContract.FieldRemovalEligible(localSchema,LegacyRead.Decode(capture[localSchema.Loc.File]),
                        entry.Members.Select(id=>inventory[id]).ToArray(),row=>LegacyRead.Decode(capture[row.Loc.File])))
                        result.capturedFieldLifecycle.Add(entry.Id);
                }
            }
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
        if(feature is null||feature.Parent is not null||
            !feature.Provides.TryGetValue(feature.Id,out var provider))return null;
        var body=declarations.SingleOrDefault(row=>row.Id==provider.Id&&Local(row)&&row.Kind=="implementation");
        // The renderer is a dependency of the entry, never another local anchor.
        if(feature.Provides.Count!=1&&(body==null||!FunctionCreation.PictureEntry(feature,body)))return null;
        return body is not null&&body.Parent is null&&body.Function==feature.Id&&
            feature.Signature!.Matches(body.Signature)&&body.Bodies.Count==1&&
            body.Bodies.TryGetValue("common",out var source)&&source.SourceKind=="csharp"&&
            !declarations.Any(row=>row.Parent==body.Id) ? body.Id : null;
    }

    public TargetProjectField Descriptor() => new(Form, Type, true,
        Pair ? JsonSerializer.SerializeToElement(new { pair = true, projectNamespace }) :
        JsonSerializer.SerializeToElement(new { schema = Schema, fields = Fields }));
    string Qualified(string name) => fixedSchemaKeys.GetValueOrDefault(name)??managed?.Id(name)??projectNamespace + "::" + name;
    public bool IsReuse(string key)=>key.StartsWith("use:",StringComparison.Ordinal);
    public bool IsAddField(string key)=>key.StartsWith("field:",StringComparison.Ordinal);
    public bool IsRemove(string key)=>key.StartsWith("remove:",StringComparison.Ordinal);
    public bool IsRestore(string key)=>key.StartsWith("restore:",StringComparison.Ordinal);
    public bool IsRename(string key)=>key.StartsWith("rename:",StringComparison.Ordinal);
    public bool IsField(string key)=>IsAddField(key)||IsRemove(key)||IsRestore(key)||IsRename(key);
    bool Repeatable(string key)=>IsPresence(key)||IsRemove(key)||IsRestore(key)||IsRename(key);
    Func<string,bool>? transferLifecycle,transferLifecycleMember,propertyLifecycle;
    readonly HashSet<string> propertyMixedSchemas=new(StringComparer.Ordinal);
    internal static bool PropertyPrimitive(SchemaField field)=>field.Kind=="general"&&field.Cardinality=="single"&&field.Type is "int" or "bool" or "string";
    internal static string PropertyFieldType(SchemaField field)=>field.Kind=="general"?
        field.Type+(field.Cardinality=="multiple"?"[]":""):CreatedValue.NominalType(field.Cardinality,field.Kind,field.Type);
    internal bool AdmitMixedPropertySchema(Element schema,Element[] consumers)
    {
        if(importedSchemas.ContainsKey(schema.Id))return true;
        // The caller has independently proved the complete direct consumer
        // closure and exact property descriptors. Keep the native typed
        // data editor for nonprimitive fields; only primitive lifecycle
        // commands are exposed for these consumers.
        if(!Pair||typed?.AuthoringEnabled!=true||schema.Parent is not null||
            KeyForId(schema.Id) is not { } name||!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z")||
            consumers.Any(row=>importedConsumers.ContainsKey(row.Id)))return false;
        var fields=schema.Fields.ToDictionary(row=>row.Key,row=>PropertyFieldType(row.Value),StringComparer.Ordinal);
        if(fields.Values.Any(type=>!CreatedValue.Types.Contains(type)&&!CreatedValue.IsNominal(type)))return false;
        var imported=new ImportedSchema(schema.Id,name,consumers.Select(row=>row.Id).Order(StringComparer.Ordinal).ToArray(),fields);
        fixedSchemas.Remove(schema.Id);
        importedSchemas.Add(schema.Id,imported);propertyMixedSchemas.Add(schema.Id);
        consumersBySchema.Add(schema.Id,imported.Members.ToList());
        foreach(string id in imported.Members)importedConsumers.Add(id,imported);
        return true;
    }
    internal void AttachPropertyLifecycle(IEnumerable<string> schemas,Func<string,bool> eligible)
    {
        foreach(string schema in schemas)
        {
            if(!importedSchemas.ContainsKey(schema))throw new InvalidDataException("Property migration requires a captured imported schema");
            capturedFieldLifecycle.Add(schema);
        }
        propertyLifecycle=eligible;
    }
    internal void AttachTransferLifecycle(Func<string,bool> schema,Func<string,bool> member){transferLifecycle=schema;transferLifecycleMember=member;}
    bool FieldLifecycle(string schema)=>propertyLifecycle?.Invoke(schema)==true||transferLifecycle?.Invoke(schema)==true||RemovalProof&&(!importedSchemas.ContainsKey(schema)||capturedFieldLifecycle.Contains(schema))||managedMigrationProof&&capturedFieldLifecycle.Contains(schema);
    public bool IsPresence(string key)=>key.StartsWith("presence:",StringComparison.Ordinal);
    public bool IsEvolution(string key)=>IsReuse(key)||IsField(key)||IsPresence(key);
    string[] Parts(string key)=>key.Split(':');
    string LocalSchema(string key)=>Parts(key)[IsEvolution(key)?1:0];
    public string Id(string name) => Qualified(Pair ? Parts(name)[^1] : name);
    public string SchemaFor(string name) => Pair ? Qualified(LocalSchema(name)) : Schema;
    public static string FileName(string name) => "overlay-object-" + name + ".celem";
    bool CanName(string? name) => name is not null&&managed?.Available(name,FileName)==true||name is { Length: > 0 and <= 32 } && Regex.IsMatch(name, @"\A[A-Z][a-z0-9]{0,31}\z", RegexOptions.CultureInvariant)
        && !reserved.Contains(name) && !occupiedPaths.Contains(FileName(name));
    internal bool CanDeclareVariant(string id)=>CanDeclareNative(id);
    internal bool CanDeclareNative(string id)=>Pair&&KeyForId(id) is {} key&&!key.Contains('/')&&CanName(key)&&Qualified(key)==id;
    bool CanKey(string? key)
    {
        if (!Pair) return CanName(key);
        if(key is not {Length:>0}||key.Length>(managed is null&&!IsRename(key)?104:256))return false;
        var parts=Parts(key);
        if(parts is [var schema,var obj])return schema!=obj&&Owner(schema)==Owner(obj)&&CanName(schema)&&CanName(obj);
        if(parts is ["use",var external,var local]&&fixedSchemaKeys.ContainsKey(external))return !local.Contains('/')&&CanName(local);
        if(parts is [("use" or "presence"),var used,var added])return used!=added&&Owner(used)==Owner(added)&&(CanName(used)||IsReuse(key)&&fixedSchemas.ContainsKey(Qualified(used)))&&CanName(added)||ImportedPresence(key);
        bool FieldName(string name)=>name.Length<=64&&Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z_0-9]*\z",RegexOptions.CultureInvariant);
        bool SchemaName(string owner)=>CanName(owner)||importedSchemas.ContainsKey(Qualified(owner));
        return parts is [("field" or "remove" or "restore"),var owner,var field]&&SchemaName(owner)&&FieldName(field)||
            parts is ["rename",var renameOwner,var from,var to]&&SchemaName(renameOwner)&&FieldName(from)&&FieldName(to)&&!from.Equals(to,StringComparison.OrdinalIgnoreCase);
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
            Pair&&field.StartsWith(RenamePrefix,StringComparison.Ordinal)?"rename:"+field[RenamePrefix.Length..]:
            Pair&&field.StartsWith(PresencePrefix,StringComparison.Ordinal)?"presence:"+field[PresencePrefix.Length..]:null;
        // Prefix and key shape must agree.
        return CanKey(key)&&Marker(key!).FieldId==field?key:null;
    }
    string? ObjectName(string id) => KeyForId(id) is { } key&&CanName(key)?key:null;
    RevisionTarget Marker(string key) => new(Anchor,IsReuse(key)?UsePrefix+key[4..]:IsPresence(key)?PresencePrefix+key[9..]:IsRemove(key)?RemovePrefix+key[7..]:IsRestore(key)?RestorePrefix+key[8..]:IsRename(key)?RenamePrefix+key[7..]:IsAddField(key)?FieldPrefix+key[6..]:MarkerPrefix+key);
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
            var fields=fixedSchema.Fields.ToDictionary(row=>row.Key,row=>FixedTransport(schema,row.Key),StringComparer.Ordinal);
            var defaults=fields.Keys.Select(name=>(name,text:typed!.DefaultText(schema,name,get))).Where(row=>row.text is not null)
                .ToDictionary(row=>row.name,row=>row.text!,StringComparer.Ordinal);
            return new(LocalSchema(key),schema,Anchor,current?.Consumers??fixedSchema.Consumers,entry?.Version??0,
                fields,Fixed:true,Defaults:defaults);
        }
        if(importedSchemas.TryGetValue(schema,out var imported))
        {
            var entry=get(EvolutionTarget(key));
            var current=entry?.Value.Deserialize<EvolutionState>();
            return new(imported.Name,schema,imported.Members.FirstOrDefault()??Anchor,current?.Consumers??imported.Members.Length,entry?.Version??0,
                current?.Fields??imported.Fields,Removed:current?.Removed,Deleted:current?.Deleted,AddOnly:true,FieldLifecycle:FieldLifecycle(schema),
                Deletable:imported.Members.Where(importedDeletable.Contains).Select(id=>id[(projectNamespace.Length+2)..]).ToArray(),RetirementOnly:retirementOnlySchemas.Contains(schema));
        }
        var claim=get(new(schema,Claim));
        if(claim?.Value.GetString() is not { } origin||!CanKey(origin)||IsEvolution(origin)||SchemaFor(origin)!=schema ||
            get(Marker(origin)) is not { } marker)return null;
        var evolution=get(EvolutionTarget(key));
        if(evolution is null)
        {
            var definition=Definition(marker.Value);
            return new(LocalSchema(key),schema,Id(origin),1,0,definition,Nominal:definition.Values.Any(CreatedValue.IsNominal),FieldLifecycle:FieldLifecycle(schema),ReferenceLocked:typed?.PairLocked(schema)==true,ReferenceType:ReferenceType(schema));
        }
        var state=evolution.Value.Deserialize<EvolutionState>()!;
        return new(LocalSchema(key),schema,Id(origin),state.Consumers,evolution.Version,state.Fields,state.Removed,state.Deleted,Nominal:state.Fields.Values.Any(CreatedValue.IsNominal),FieldLifecycle:FieldLifecycle(schema),ReferenceLocked:typed?.PairLocked(schema)==true,ReferenceType:ReferenceType(schema));
    }
    public SchemaView? SchemaViewFor(string key,RevisionJournal journal)=>View(key,target=>Read(journal,target));
    // MCP reuse is a bounded subset of the existing native reuse
    // contract. Only direct ProjectPack fields and confirmed local pair references.
    internal bool PairReference(string type)=>NominalAuthoring&&typed!.PairReference(type);
    internal string? ReferenceType(string schema)=>typed?.PairTarget(schema)==true?
        CreatedValue.NominalType("single","reference",schema):null;
    internal bool DirectPair(string id)=>typed?.DirectPair(id)==true;
    internal IEnumerable<string> DirectPairs()=>typed?.DirectPairs()??[];
    internal bool ReferenceInstance(string schema,string id)=>typed?.PairInstance(schema,id)==true;
    internal bool McpReference(string type)=>PairReference(type)||NominalAuthoring&&typed!.ListReference(type);
    bool McpType(string type)=>type is "int" or "bool" or "string"||ValueArrayContract.Supports(type)||McpReference(type);
    SchemaView? McpReusable(string id,Func<RevisionTarget,RevisionValue?> get)
    {
        if(Pair&&WidgetLayouts.IsIO(id)&&fixedSchemas.ContainsKey(id))return View("use:"+KeyForId(id)+":_",get);
        if(!Pair||standalone.Contains(id)||!id.StartsWith(projectNamespace+"::",StringComparison.Ordinal)||
            KeyForId(id) is not { } local||local.Contains('/')||!CanName(local)||
            View("use:"+local+":_",get) is not {AddOnly:false,Fixed:false,RetirementOnly:false} schema||
            schema.Fields.Count is <1 or >5||!schema.Fields.Values.All(McpType)||
            schema.Removed is {Count:>0}||schema.Deleted is {Length:>0})return null;
        return schema;
    }
    internal SchemaView? McpReusable(string id,RevisionJournal journal)=>McpReusable(id,target=>Read(journal,target));
    internal RevisionTarget? McpReuseTarget(string id,string name,RevisionJournal journal)
    {
        if(McpReusable(id,journal) is not { } schema||name.Contains('/')||!CanName(name)||schema.Name==name)return null;
        var target=Marker("use:"+schema.Name+":"+name);
        return MarkerName(target) is { } key&&IsReuse(key)&&Available(target,journal)?target:null;
    }
    internal object McpSchemaSpec()=>new{projectNamespace,operation="workspace_stage_object",
        localNames="[A-Z][a-z0-9]{0,31}",fieldTypes=new[]{"int","bool","string","int[]","bool[]","string[]"},maxFields=5,
        reference=NominalAuthoring?"Inspect a confirmed local target. Use referenceTarget.type for a single or referenceTarget.listType for an ordered list of referenceTarget.value. Supply [] explicitly for empty. This locks the target schema structure, not scalar values.":null,
        requires="owner review of schema and first object together",reuse="workspace_inspect.objectCreation"};
    internal bool McpPair(string key,JsonElement value)=>Pair&&!key.Contains('/')&&
        Parts(key) is [var schema,var instance]&&TargetCollaborationProbe.McpName(schema)&&
        TargetCollaborationProbe.McpName(instance)&&CanKey(key)&&ValidPair(key,value)&&value.GetArrayLength()<=5&&
        value.EnumerateArray().All(x=>McpType(SchemaAddTarget.Read(x).Type));
    internal RevisionTarget? McpPairTarget(string schema,string name,JsonElement value)
    {
        string key=schema+":"+name;
        return McpPair(key,value)?Marker(key):null;
    }
    // Local, non-nominal pairs only. Preserve MCP reuse (<=5 fields)
    // and the journal's eight-delta bound (marker + six objects + evolution).
    bool McpAddition(string key,JsonElement field,Func<RevisionTarget,RevisionValue?> get)=>
        IsAddField(key)&&!key.Contains('/')&&SchemaAddTarget.Shape(field)&&
        SchemaAddTarget.Read(field).Type is "int" or "bool" or "string"&&
        McpReusable(SchemaFor(key),get) is {Nominal:false,ReferenceLocked:false,Fields.Count:<5,Consumers:>=1 and <=6} schema&&
        Consumers(key,schema)!=null;
    internal RevisionTarget? McpFieldTarget(string schema,JsonElement field,RevisionJournal journal)
    {
        if(!SchemaAddTarget.Shape(field)||KeyForId(schema) is not {} local)return null;
        var key="field:"+local+":"+SchemaAddTarget.Read(field).Name;
        return CanKey(key)&&SchemaFor(key)==schema&&McpAddition(key,field,t=>Read(journal,t))?Marker(key):null;
    }
    bool McpObjectReceipt(RevisionCommit commit,string key,Func<RevisionTarget,RevisionValue?> get)=>
        commit.WorkerOrigin is { } origin&&origin.Helper=="local-mcp"&&origin.Task=="mcp-"+origin.Worker&&
        origin.Projection is null&&origin.Dependencies is null&&(!key.Contains('/')||IsReuse(key)&&WidgetLayouts.IsIO(SchemaFor(key)))&&
        (IsAddField(key)?origin.HumanSupport is null&&McpAddition(key,commit.Changes[0].Value,get):
        IsReuse(key)?McpReusable(SchemaFor(key),get) is not null:McpPair(key,commit.Changes[0].Value));
    public SchemaView? FixedView(string id,RevisionJournal journal)=>fixedSchemas.ContainsKey(id)?
        SchemaViewFor("use:"+KeyForId(id)+":_",journal):null;
    public IEnumerable<SchemaView> Schemas(RevisionJournal journal)=>Created(journal).Where(key=>!IsReuse(key))
        .Select(key=>SchemaViewFor(key,journal)!).Concat(importedSchemas.Values.Select(schema=>SchemaViewFor("field:"+schema.Name+":_",journal)!))
        .Concat(standalone.Order(StringComparer.Ordinal).Select(id=>SchemaViewFor("use:"+KeyForId(id)+":_",journal)!))
        .Concat(fixedSchemas.Keys.Where(id=>id!=WidgetLayouts.Button||typed?.Widgets?.ButtonActions.Count>0).Order(StringComparer.Ordinal).Select(id=>SchemaViewFor("use:"+KeyForId(id)+":_",journal)!));
    public long? BasisVersion(RevisionTarget target,RevisionJournal journal)=>
        MarkerName(target) is { } key&&IsEvolution(key)?SchemaViewFor(key,journal)?.Version:null;
    public string? BlockReason(RevisionTarget target,RevisionJournal journal)
    {
        if(MarkerName(target) is not { } key||!Pair)return null;
        if((!Repeatable(key)&&journal.Contains(Marker(key)))||Claims(key).Any(claim=>journal.Contains(claim)))return "stale_revision";
        if(!IsEvolution(key))return null;
        var schema=SchemaViewFor(key,journal);
        if(schema is null)return "unknown_schema";
        if(schema.ReferenceLocked&&!IsReuse(key))return "reference_unverified";
        if(managedImported.Contains(schema.Id)&&(!managedMigrationProof||!IsAddField(key)&&!(schema.FieldLifecycle&&IsField(key))))return "reference_unverified";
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
        if(IsRemove(key)||IsRestore(key)||IsRename(key))
        {
            if(!schema.FieldLifecycle)return "reference_unverified";
            if(IsRename(key)&&(!schema.Fields.ContainsKey(Parts(key)[2])||schema.Fields.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)||(schema.Removed?.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)??false)))return "field_unavailable";
            if(IsRemove(key)&&(!schema.Fields.ContainsKey(field)||schema.Fields.Count<=1))return "field_unavailable";
            if(IsRestore(key)&&!(schema.Removed?.ContainsKey(field)??false))return "field_unavailable";
        }
        if(IsAddField(key)&&(schema.Fields.Count+(schema.Removed?.Count??0)>=32||schema.Fields.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)||
            (schema.Removed?.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)??false)))return "stale_revision";
        return null;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>BlockReason(target,journal) is null;
    public bool Overlaps(RevisionTarget left,RevisionTarget right) =>
        left.ObjectId==right.ObjectId&&(RemovalTarget(left)||RemovalTarget(right))||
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
            if(!names.Add(field.Name)||CreatedValue.IsNominal(field.Type)&&!NominalAuthoring||
                Owner(LocalSchema(key))!=projectNamespace&&field.Type is not ("int" or "string" or "bool"))return false;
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
            if(IsRemove(key)||IsRestore(key)||IsRename(key))return value.ValueKind==JsonValueKind.True;
            if(IsPresence(key))return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
            if(IsAddField(key))return SchemaAddTarget.Shape(value)&&SchemaAddTarget.Read(value).Name==Parts(key)[^1]&&
                (Owner(LocalSchema(key))==projectNamespace||SchemaAddTarget.Read(value).Type is "int" or "string" or "bool");
            return ValidPair(key,value);
        }
        if(value.ValueKind != JsonValueKind.Object)return false;
        var properties = value.EnumerateObject().ToArray();
        return properties.Length == Fields.Count &&
            properties.Select(property => property.Name).ToHashSet(StringComparer.Ordinal).SetEquals(Fields.Keys) &&
            properties.All(property => Fields.TryGetValue(property.Name, out var type) && TargetProjectBaseline.AdmissibleEdit(type, property.Value));
    }
    public bool ValidField(RevisionTarget target, JsonElement value) =>
        typed?.Widgets?.IOTrack(target)==true&&typed.Widgets.CaptionBudget(value)||
        ((CopyTarget(target)||RemovalTarget(target))&&value.ValueKind is JsonValueKind.True or JsonValueKind.False)||
        (CopyTarget(target)&&value.ValueKind==JsonValueKind.Object&&typed?.Widgets?.CopyType(target.ObjectId)!=null)||
        (DynamicPaths&&ObjectName(target.ObjectId) is not null&&target.FieldId.StartsWith(TypedDataCatalog.PathPrefix,StringComparison.Ordinal)&&TypedDataCatalog.Shape(value))||
        ((importedSchemas.ContainsKey(target.ObjectId)||fixedSchemas.ContainsKey(target.ObjectId))&&target.FieldId==Evolution&&value.ValueKind==JsonValueKind.Object)||
        (importedConsumers.ContainsKey(target.ObjectId)&&CreatedValue.Types.Any(type=>TargetProjectBaseline.AdmissibleEdit(type,value)))||
        ObjectName(target.ObjectId) is not null &&
        target.FieldId is not null && (Pair ? target.FieldId!=Claim && (target.FieldId==Evolution ? value.ValueKind==JsonValueKind.Object : (CreatedValue.Types.Any(type=>TargetProjectBaseline.AdmissibleEdit(type,value))||(HasFixed||NominalAuthoring)&&TypedDataCatalog.FixedShape(value))) :
            Fields.TryGetValue(target.FieldId, out var type) && TargetProjectBaseline.AdmissibleEdit(type, value));
    public bool JournalSpecialValue(RevisionTarget target,JsonElement value)=>Pair&&
        ((transferLifecycle?.Invoke(target.ObjectId)==true&&target.FieldId.StartsWith(ArchivePrefix,StringComparison.Ordinal)&&value.ValueKind==JsonValueKind.Object)||
         (transferLifecycleMember?.Invoke(target.ObjectId)==true&&target.FieldId is not (Claim or Evolution)&&value.ValueKind==JsonValueKind.Null)||
         (capturedFieldLifecycle.Contains(target.ObjectId)&&target.FieldId.StartsWith(ArchivePrefix,StringComparison.Ordinal)&&value.ValueKind==JsonValueKind.Object)||
         (importedConsumers.TryGetValue(target.ObjectId,out var managedField)&&capturedFieldLifecycle.Contains(managedField.Id)&&value.ValueKind==JsonValueKind.Null)||
         RemovalProof&&
        (MarkerName(target) is { } key&&IsPresence(key)&&value.ValueKind is JsonValueKind.True or JsonValueKind.False ||
         (ObjectName(target.ObjectId) is not null||importedDeletable.Contains(target.ObjectId))&&((target.FieldId.StartsWith(ArchivePrefix,StringComparison.Ordinal)||target.FieldId==ObjectArchive)&&value.ValueKind==JsonValueKind.Object ||
         target.FieldId is not (Claim or Evolution)&&value.ValueKind==JsonValueKind.Null)));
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
        if(MarkerName(target) is not { } key||!ValidMarker(target,value)||(!Repeatable(key)&&get(target)!=null))return null;
        if(!IsEvolution(key))return Changes(target,value);
        var schema=View(key,get);
        if(schema is not null&&managedImported.Contains(schema.Id)&&(!managedMigrationProof||!IsAddField(key)&&!(schema.FieldLifecycle&&IsField(key))))return null;
        if(schema is null||schema.ReferenceLocked&&!IsReuse(key)||(schema.Fixed||schema.Nominal&&!(schema.ActiveAdd&&IsAddField(key)))&&!IsReuse(key)||schema.RetirementOnly&&!IsPresence(key))return null;
        var fields=schema.Fields.ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal);
        var changes=new List<RevisionChange>{new(target,Repeatable(key)?get(target)?.Version??0:0,value)};
        int consumers=schema.Consumers;
        var removed=schema.Removed?.ToDictionary(row=>row.Key,row=>row.Value,StringComparer.Ordinal)??new(StringComparer.Ordinal);
        var deleted=(schema.Deleted??[]).ToHashSet(StringComparer.Ordinal);
        var lastRename=get(EvolutionTarget(key))?.Value.Deserialize<EvolutionState>()?.LastRename;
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
            // Keep the schema and its evolution state intact. Only the child
            // instance omits DocumentTitle. WidgetLayouts verifies its parent.
            var required=fields.Keys.ToHashSet(StringComparer.Ordinal);
            if(WidgetLayouts.Sizable(schema.Id)&&!value.TryGetProperty("Sizing",out _))required.ExceptWith(WidgetLayouts.SizingFields);
            if(WidgetLayouts.Sizable(schema.Id)&&!value.TryGetProperty("CanvasFitWidth",out _))required.ExceptWith(WidgetLayouts.FitFields);
            if(schema.Id==WidgetLayouts.Panel&&!value.TryGetProperty("DocumentTitle",out _))required.Remove("DocumentTitle");
            if(properties.Length!=required.Count||properties.Any(row=>!required.Remove(row.Name)||
                !ValidValue(fields[row.Name],Id(key),row.Value,schema.Id,row.Name)))return null;
            if(schema.Id is WidgetLayouts.Button or WidgetLayouts.Panel or WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed&&typed?.Widgets?.Valid([],t=>get(t)?.Value??default,newLeaf:Id(key),leafType:schema.Id,newValues:value)!=true)return null;
            if(WidgetLayouts.IsIO(schema.Id)&&typed?.Widgets?.NewIO(schema.Id,value)!=true)return null;
            if(schema.Id==WidgetLayouts.Sprite&&typed?.Widgets?.ValidSpriteCreation(value)!=true)return null;
            if(WidgetLayouts.DefinitionSchema(schema.Id)&&typed?.Widgets?.ValidCreation(value)!=true)return null;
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
                if(!schema.FieldLifecycle||fields.Count<=1||!fields.Remove(name,out string? type)||removed.ContainsKey(name))return null;
                var archived=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
                foreach(string member in members)
                {
                    var fieldTarget=new RevisionTarget(member,name);
                    if(get(fieldTarget) is not { } prior||!TargetProjectBaseline.AdmissibleEdit(type,prior.Value))return null;
                    archived.Add(member,prior.Value);
                    changes.Add(new(fieldTarget,prior.Version,JsonSerializer.SerializeToElement<object?>(null)));
                }
                changes.Add(new(archiveTarget,get(archiveTarget)?.Version??0,JsonSerializer.SerializeToElement(new RemovedField(type,archived))));
                removed.Add(name,type);
            }
            else if(IsRestore(key))
            {
                if(!schema.FieldLifecycle||!removed.Remove(name,out string? type)||fields.ContainsKey(name)||fields.Count>=32||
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
            else if(IsRename(key))
            {
                string from=Parts(key)[2];
                if(!schema.FieldLifecycle||!fields.TryGetValue(from,out var type)||type is not ("int" or "string" or "bool")||
                    fields.Keys.Contains(name,StringComparer.OrdinalIgnoreCase)||removed.Keys.Contains(name,StringComparer.OrdinalIgnoreCase))return null;
                try{DirectSchemaSave.ValidateField(schema.Id,name,type);}
                catch(Exception error) when(error is BuildError or InvalidOperationException or ArgumentException){return null;}
                foreach(string member in members)
                {
                    var oldTarget=new RevisionTarget(member,from);var newTarget=new RevisionTarget(member,name);
                    if(get(oldTarget) is not { } prior||!TargetProjectBaseline.AdmissibleEdit(type,prior.Value))return null;
                    var destination=get(newTarget);
                    if(destination is not null&&(destination.Value.ValueKind!=JsonValueKind.Null||lastRename!=new FieldRename(name,from)))return null;
                    changes.Add(new(oldTarget,prior.Version,JsonSerializer.SerializeToElement<object?>(null)));
                    changes.Add(new(newTarget,destination?.Version??0,prior.Value));
                }
                fields.Remove(from);fields.Add(name,type);lastRename=new(from,name);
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
        changes.Add(new(EvolutionTarget(key),schema.Version,JsonSerializer.SerializeToElement(new EvolutionState(consumers,fields,removed.Count==0?null:removed,deleted.Count==0?null:deleted.Order(StringComparer.Ordinal).ToArray(),lastRename))));
        return changes.ToArray();
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Plan(target,value,key=>Read(journal,key));

    public bool AllowsGroupedTouch(RevisionCommit commit,RevisionTarget target)=>
        MarkerName(commit.Changes[0].Target) is { } key&&(IsRemove(key)||IsRestore(key)||IsRename(key))&&
        (target==commit.Changes[0].Target||IsRemove(key)&&target==new RevisionTarget(SchemaFor(key),ArchivePrefix+Parts(key)[^1]));
    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        // RigAssetCatalog validates the exact claim/document pair, its owner and bind.
        if(RigAssetCatalog.RootReceipt(commit)||RigAssetCatalog.PartReceipt(commit))return commit.Changes.All(c=>CanDeclareNative(c.Target.ObjectId));
        if(commit.Changes.All(c=>c.Target.FieldId==RigAssetCatalog.Field&&state.ContainsKey(c.Target)&&
            state.TryGetValue(new(c.Target.ObjectId,Claim),out var stored)&&RigAssetCatalog.IsRootClaim(stored.Value)))
            return commit.Changes.All(c=>CanDeclareNative(c.Target.ObjectId));
        if(RigAssetCatalog.VariantReceipt(commit))return CanDeclareVariant(commit.Changes[0].Target.ObjectId);
        if(commit.Changes is [var variant]&&variant.Target.FieldId==RigAssetCatalog.Field&&state.ContainsKey(variant.Target)&&
            state.TryGetValue(new(variant.Target.ObjectId,Claim),out var claim)&&RigAssetCatalog.VariantClaim(claim.Value))
            return CanDeclareVariant(variant.Target.ObjectId);
        if(commit.Changes.Any(c=>CopyTarget(c.Target)))return ValidateCopies(commit,state);
        var markers = commit.Changes.Where(change => MarkerName(change.Target) is not null).ToArray();
        if (markers.Length != 0)
        {
            if (markers is not [var marker] || MarkerName(marker.Target) is not { } markerKey || (!Repeatable(markerKey)&&state.ContainsKey(marker.Target)) || !ValidMarker(marker.Target,marker.Value))
                return false;
            if(commit.WorkerOrigin is not null&&!McpObjectReceipt(commit,markerKey,key=>state.TryGetValue(key,out var found)?found:null))return false;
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
                    !(current.Deleted?.Contains(change.Target.ObjectId,StringComparer.Ordinal)??false)&&
                    (current.Fields.TryGetValue(change.Target.FieldId,out var importedType)&&TargetProjectBaseline.AdmissibleEdit(importedType,change.Value)||
                     propertyMixedSchemas.Contains(imported.Id)&&
                     (typed?.Find(change.Target) is not null||typed?.IsGrouped(change.Target)==true||
                      current.Fields.TryGetValue(change.Target.FieldId,out var nativeType)&&CreatedValue.TryNominal(nativeType,out var nominal)&&nominal.Kind=="enum"));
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
        .Select(MarkerName).OfType<string>().Where(key=>!IsField(key)&&!IsPresence(key)&&!retiredCopies.Contains(Id(key))).Order(StringComparer.Ordinal);
    public bool Present(RevisionJournal journal,string key)=>!Pair||!(SchemaViewFor(key,journal)?.Deleted?.Contains(Id(key),StringComparer.Ordinal)??false);
    public IReadOnlyDictionary<string,string> ConfirmedDefinition(RevisionJournal journal,string name) {
        if(!Pair)return Definition(journal.Get(Marker(name)).Value);
        var schema=SchemaViewFor(name,journal)!;
        // A panel is not a UI document. Keep omitted optional fields absent.
        return WidgetLayouts.Sizable(schema.Id)?
            schema.Fields.Where(p=>!WidgetLayouts.OptionalLayoutField(p.Key)&&(schema.Id,p.Key) is not ((WidgetLayouts.Button,"Text") or (WidgetLayouts.Panel,"DocumentTitle"))||journal.Contains(new(Id(name),p.Key))).ToDictionary():
            schema.Fields;
    }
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

    static string SchemaSource(string id,IReadOnlyDictionary<string,string> definition)=>
        $"schema {id} {{ "+string.Join(" ",definition.OrderBy(row=>row.Key,StringComparer.Ordinal)
            .Select(row=>$"field {row.Key} {CreatedValue.Cardinality(row.Value)} {CreatedValue.Kind(row.Value)} {CreatedValue.NativeType(row.Value)};"))+" }\n";
    string ObjectSource(string id,string schema,IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values)=>
        $"object {id} {{ use schema {schema}; "+string.Join(" ",definition.Keys.Order(StringComparer.Ordinal)
            .Select(field=>$"data {field} = {SchemaContracts.FormatDatum(SchemaContracts.FromTransport(NativeValue(definition[field],values[field]),id))};"))+" }\n";

    internal (Element Schema,string SchemaText,Element Object,string ObjectText)? ClosedTypedPair(RevisionCommit commit)
    {
        if(!Pair||commit.WorkerOrigin is not null||MarkerName(commit.Changes[0].Target) is not { } key||IsEvolution(key)||key.Contains('/'))return null;
        var definition=Definition(commit.Changes[0].Value);
        var values=Initial(commit.Changes[0].Value);
        if(definition.Count==0)return null;
        string schemaId=SchemaFor(key),id=Id(key);
        var targets=Claims(key).Concat(definition.Keys.Select(field=>new RevisionTarget(id,field))).Append(commit.Changes[0].Target).Concat(DynamicPaths?typed!.InitialCreatedPaths(schemaId,id,definition,values).Select(change=>change.Target):[]).ToHashSet();
        if(commit.Changes.Length!=targets.Count||!targets.SetEquals(commit.Changes.Select(change=>change.Target)))return null;
        string schemaText=SchemaSource(schemaId,definition),objectText=ObjectSource(id,schemaId,definition,values);
        return (new Parser(schemaText,"<confirmed-schema>").ParseElement(),schemaText,new Parser(objectText,"<confirmed-object>").ParseElement(),objectText);
    }

    internal (Element Object,string Text)? ClosedTypedConsumer(RevisionCommit commit,Element schema)
    {
        if(!Pair||commit.WorkerOrigin is not null||MarkerName(commit.Changes[0].Target) is not { } key||!IsReuse(key)||
            SchemaFor(key)!=schema.Id||schema.Parent is not null)return null;
        string id=Id(key);
        var values=commit.Changes[0].Value.EnumerateObject().ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal);
        if(!values.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(schema.Fields.Keys))return null;
        var definition=schema.Fields.ToDictionary(row=>row.Key,row=>row.Value.Kind=="general"?(row.Value.Cardinality=="multiple"?row.Value.Type+"[]":row.Value.Type):CreatedValue.NominalType(row.Value.Cardinality,row.Value.Kind,row.Value.Type),StringComparer.Ordinal);
        if(definition.Values.Any(type=>!CreatedValue.Types.Contains(type)&&!CreatedValue.IsNominal(type)))return null;
        var targets=Claims(key).Concat(values.Keys.Select(field=>new RevisionTarget(id,field))).Append(commit.Changes[0].Target).Append(EvolutionTarget(key))
            .Concat(DynamicPaths?typed!.InitialCreatedPaths(schema.Id,id,definition,values).Select(change=>change.Target):[]).ToHashSet();
        if(commit.Changes.Length!=targets.Count||!targets.SetEquals(commit.Changes.Select(change=>change.Target)))return null;
        string text=ObjectSource(id,schema.Id,definition,values);
        return (new Parser(text,"<confirmed-object>").ParseElement(),text);
    }

    internal (Element Schema,string SchemaText,(Element Object,string Text)[] Consumers,string[] Added,string[] Removed)? ClosedPrimitiveLifecycle(
        RevisionCommit commit,Element schema,IReadOnlyList<Element> consumers,bool preserveMixed=false)
    {
        if(!Pair||commit.WorkerOrigin is not null||MarkerName(commit.Changes[0].Target) is not { } key||!IsField(key)||
            SchemaFor(key)!=schema.Id||schema.Parent is not null||consumers.Count==0||
            !preserveMixed&&schema.Fields.Values.Any(field=>!PropertyPrimitive(field)))return null;
        try
        {
            var state=commit.Changes[^1];
            if(state.Target!=EvolutionTarget(key)||state.Value.Deserialize<EvolutionState>() is not { } next||next.Consumers!=consumers.Count||next.Fields is null||
                next.Deleted is {Length:>0}||next.Fields.Count is <1 or >32||!preserveMixed&&next.Fields.Values.Any(type=>type is not ("int" or "bool" or "string")))return null;
            var before=schema.Fields.ToDictionary(row=>row.Key,row=>preserveMixed?PropertyFieldType(row.Value):row.Value.Type,StringComparer.Ordinal);
            var added=next.Fields.Keys.Except(before.Keys).ToArray();var removed=before.Keys.Except(next.Fields.Keys).ToArray();
            if(before.Any(row=>next.Fields.TryGetValue(row.Key,out var type)&&type!=row.Value))return null;
            string field=Parts(key)[^1];
            if(IsAddField(key))
            {
                if(added is not [var newField]||newField!=field||removed.Length!=0||!SchemaAddTarget.Shape(commit.Changes[0].Value))return null;
                var spec=SchemaAddTarget.Read(commit.Changes[0].Value);
                if(spec.Name!=field||spec.Type!=next.Fields[field])return null;
            }
            else if(IsRemove(key)){if(removed is not [var oldField]||oldField!=field||added.Length!=0)return null;}
            else if(IsRestore(key)){if(added is not [var restored]||restored!=field||removed.Length!=0)return null;}
            else if(IsRename(key))
            {
                if(removed is not [var from]||from!=Parts(key)[2]||added is not [var to]||to!=field||before[from]!=next.Fields[to])return null;
            }
            else return null;
            if(removed.Any(name=>!PropertyPrimitive(schema.Fields[name]))||added.Any(name=>next.Fields[name] is not ("int" or "bool" or "string")))return null;
            var expected=consumers.SelectMany(row=>added.Concat(removed).Select(name=>new RevisionTarget(row.Id,name)))
                .Append(commit.Changes[0].Target).Append(state.Target).ToHashSet();
            if(IsRemove(key))expected.Add(new(schema.Id,ArchivePrefix+field));
            if(commit.Changes.Length!=expected.Count||!expected.SetEquals(commit.Changes.Select(change=>change.Target)))return null;
            var changes=commit.Changes.ToDictionary(change=>change.Target);
            if(removed.Any(name=>consumers.Any(row=>changes[new(row.Id,name)].Value.ValueKind!=JsonValueKind.Null))||
                added.Any(name=>consumers.Any(row=>!TargetProjectBaseline.AdmissibleEdit(next.Fields[name],changes[new(row.Id,name)].Value))))return null;
            if(IsAddField(key)&&consumers.Any(row=>!JsonElement.DeepEquals(changes[new(row.Id,field)].Value,SchemaAddTarget.Read(commit.Changes[0].Value).Value)))return null;
            if(preserveMixed)
            {
                var updatedSchema=JsonData.Clone(schema);
                foreach(string name in removed)updatedSchema.Fields.Remove(name);
                foreach(string name in added)SchemaContracts.SetField(updatedSchema,name,JsonSerializer.SerializeToElement(new{cardinality="single",kind="general",type=next.Fields[name]}));
                var owners=new List<(Element Object,string Text)>();
                foreach(var consumer in consumers)
                {
                    if(consumer.Kind!="object"||consumer.Parent is not null||consumer.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema.Id||
                        consumer.Modules.Count!=0||!consumer.Data.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(before.Keys))return null;
                    var owner=JsonData.Clone(consumer);
                    foreach(string name in removed)owner.Data.Remove(name);
                    foreach(string name in added)owner.Data.Add(name,SchemaContracts.FromTransport(changes[new(consumer.Id,name)].Value,owner.Id));
                    owners.Add((owner,""));
                }
                return (updatedSchema,"",owners.ToArray(),added,removed);
            }
            string schemaText=SchemaSource(schema.Id,next.Fields);
            var updated=new List<(Element Object,string Text)>();
            foreach(var consumer in consumers)
            {
                if(consumer.Kind!="object"||consumer.Parent is not null||consumer.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema.Id||
                    consumer.Modules.Count!=0||!consumer.Data.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(before.Keys)||consumer.Data.Values.Any(datum=>datum.Kind!="general"||datum.Scalar is null))return null;
                var values=next.Fields.Keys.ToDictionary(name=>name,name=>changes.TryGetValue(new(consumer.Id,name),out var change)?change.Value:consumer.Data[name].Scalar!.Value,StringComparer.Ordinal);
                string text=ObjectSource(consumer.Id,schema.Id,next.Fields,values);
                updated.Add((new Parser(text,"<confirmed-object>").ParseElement(),text));
            }
            return (new Parser(schemaText,"<confirmed-schema>").ParseElement(),schemaText,updated.ToArray(),added,removed);
        }
        catch(Exception error)when(error is BuildError or JsonException or ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException){return null;}
    }

    public void Materialize(string manifest, string name, IReadOnlyDictionary<string,string> definition, IReadOnlyDictionary<string,JsonElement> values, Dictionary<string,byte[]> files,bool present=true)
    {
        MaterializeObject(manifest,Id(name),ManagedDeclarationNames.Local(Pair ? Parts(name)[^1] : name),
            SchemaFor(name),Pair&&!IsReuse(name)?ManagedDeclarationNames.Local(LocalSchema(name)):null,definition,values,files,present);
    }
    // Compact game canvases live in the View journal. Materialize only the
    // confirmed spatial declaration needed by a typed SourceUI reference.
    internal void MaterializeCanvas(string manifest,string id,Dictionary<string,JsonElement> values,Dictionary<string,byte[]> files){
        var schema=fixedSchemas[WidgetLayouts.Panel];
        var fields=values.Keys.ToDictionary(k=>k,k=>schema.Fields[k].Type);
        foreach(var (key,type) in fields)
            if(WideNumeric.Type(type))values[key]=WideNumeric.Transport(type,values[key])??throw new InvalidDataException("Invalid canvas coordinate");
        MaterializeObject(manifest,id,id[(projectNamespace.Length+2)..],schema.Id,null,fields,values,files,true);
    }
    void MaterializeObject(string manifest,string id,string objectName,string schemaId,string? schemaName,
        IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values,Dictionary<string,byte[]> files,bool present)
    {
        string file=FileName(objectName);
        manifest=ManagedDeclarationNames.ManifestFor(manifest,files,PackPaths.Namespace(id));
        byte[] prior = files[manifest];
        string text = LegacyRead.Decode(prior);
        if(schemaName!=null)
        {
            string schemaFile=FileName(schemaName);
            string schemaSource=SchemaSource(schemaId,definition);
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
            if(schemaName!=null)
            {
                byte[] schemaManifest=LegacyRead.Encode(text,LegacyRead.HasBom(prior));
                File.WriteAllBytes(manifest,schemaManifest);files[manifest]=schemaManifest;
            }
            return;
        }
        string path = Path.Combine(Path.GetDirectoryName(manifest)!,file);
        string source=ObjectSource(id,schemaId,definition,values);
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
