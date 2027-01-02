using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// One admitted native top-level field is one journal target. JSON is only
// an exact text transport; a compound/array is replaced atomically at that
// field, not flattened into independent, index-unstable writes.
internal sealed partial class TypedDataCatalog
{
    public const string Type="typed-data",Prefix="$data:",DefaultPrefix="$default:",PathPrefix="$path:";
    const int MaxText=16384;
    public sealed record Entry(RevisionTarget Target,string Field,SchemaField Contract,TargetProjectField Descriptor,
        bool CanInherit,string? Fallback,string? FallbackOrigin,bool IsDefault=false,bool RawRoot=false);
    readonly Registry registry;
    readonly OwnedInformationCatalog ownedDefinitions;
    internal OwnedInformationCatalog.Info? OwnedDefinition(string id,Func<string,bool> permit)=>ownedDefinitions.Visible(id,permit);
    readonly HashSet<string> capturedIds;
    readonly HashSet<string> immutableSchemas=new(StringComparer.Ordinal),nominalSchemas=new(StringComparer.Ordinal),kindIds=new(StringComparer.Ordinal);
    readonly HashSet<string> standaloneSchemas=new(StringComparer.Ordinal),structuredUses=new(StringComparer.Ordinal),capturedModuleOwners=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> createdObjects=new(StringComparer.Ordinal);
    readonly HashSet<string> useTransitions=new(StringComparer.Ordinal),nominalConsumers=new(StringComparer.Ordinal);
    void MarkUsed(string id){if(structuredUses.Add(id))useTransitions.Add(id);}
    public string[] DrainUses(){var result=useTransitions.ToArray();useTransitions.Clear();return result;}
    bool authoringEnabled;
    public bool Used(string id)=>structuredUses.Contains(id);
    public void MarkNominalConsumer(string id){MarkUsed(id);if(nominalConsumers.Add(id))useTransitions.Add(id);}
    public bool CanEvolveStandalone(string id)=>standaloneSchemas.Contains(id)&&!nominalConsumers.Contains(id);
    public Element StandaloneDefinition(string id)=>JsonData.Clone(registry.Get(id,"schema"));
    public bool IsStandaloneObject(string id)=>createdObjects.TryGetValue(id,out var schema)&&standaloneSchemas.Contains(schema);
    public void AdmitModuleOwners(IEnumerable<string> writableObjects)
    {
        // Capture only direct, already registered local leaf owners, with
        // no native module/implementation or inheritance to replace.
        var derived=capturedIds.Select(id=>registry.Get(id)).Select(e=>e.Parent).Where(id=>id is not null).ToHashSet(StringComparer.Ordinal);
        foreach(string id in writableObjects)
            if(capturedIds.Contains(id)&&PackPaths.Namespace(id)==registry.Project.Namespace&&!derived.Contains(id)&&
                registry.Get(id) is {Kind:"object",Parent:null} e&&e.Modules.Count==0&&e.Provides.Count==0&&
                e.Includes.Count==0&&e.Contains.Count==0&&e.Uses is [{Kind:"schema"}])
                capturedModuleOwners.Add(id);
    }
    public bool IsModuleOwner(string id)=>IsStandaloneObject(id)||capturedModuleOwners.Contains(id)||
        // Same registered direct project object when schema + first object
        // were confirmed together. Never adopt imported instances or aliases.
        directInstances.Contains(id)&&createdObjects.TryGetValue(id,out var schema)&&
        PackPaths.Namespace(id)==registry.Project.Namespace&&PackPaths.Namespace(schema)==registry.Project.Namespace;
    public bool CapturedModuleOwner(string id)=>capturedModuleOwners.Contains(id);
    public string[] CapturedModuleOwners()=>capturedModuleOwners.Order(StringComparer.Ordinal).ToArray();

    void TrackTypes(IReadOnlyDictionary<string,string> fields)
    {
        foreach(string type in fields.Values)if(CreatedValue.TryNominal(type,out var nominal))MarkNominalConsumer(nominal.Id);
    }

    public bool AuthoringEnabled=>authoringEnabled;
    public bool IsNominalSchema(string id)=>nominalSchemas.Contains(id);
    public sealed record KindOption(string Id,string Name,string? Icon);
    public sealed record TypeChoice(string Type,string Caption,KindOption[]? Options=null,VisualContract? Contract=null);
    // Share one ordered list between scalar and array controls. The list is
    // a projection of a readable, confirmed declaration, never a draft.
    KindOption[] KindOptions(string id)=>EnumDefinition.Members(registry.Get(id,"enum"))
        .Select(row=>new KindOption(row!["id"]!.GetValue<string>(),row["name"]!.GetValue<string>(),row["icon"]?.GetValue<string>())).ToArray();
    public TypeChoice[] TypeChoices(Func<string,bool> readable)=>immutableSchemas.Concat(nominalSchemas).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
        .SelectMany(id=>new[]{"compound","reference"}.SelectMany(kind=>new[]{"single","multiple"}
            .Select(cardinality=>new TypeChoice(CreatedValue.NominalType(cardinality,kind,id),kind+" "+id+(cardinality=="multiple"?" []":""),
                Contract:kind=="compound"&&cardinality=="single"&&readable(id)?Visual(new SchemaField("single",kind,id,id,new()),readable):null))))
        .Concat(kindIds.Order(StringComparer.Ordinal).SelectMany(id=>new[]{"single","multiple"}
            .Select(cardinality=>new TypeChoice(CreatedValue.NominalType(cardinality,"enum",id),"Kind "+id+(cardinality=="multiple"?" []":""),
                cardinality=="single"&&readable(id)?KindOptions(id):null)))).ToArray();
    public void EnableAuthoring()
    {
        if(authoringEnabled)return;
        authoringEnabled=true;
        // A captured local schema already used by a native field is outside
        // every current structural/schema-parent mutation proof. A fixed
        // schema or foreign pack is likewise immutable in this slice.
        var declarations=capturedIds.Select(id=>registry.Get(id)).ToArray();
        // UIOrder checks its own edges against live instances. Refuse widget
        // removal for other captured reference contracts we cannot rebind.
        foreach(var declaration in declarations)
            foreach(var field in declaration.Fields.Values)
                if(field.Kind=="reference"&&declaration.Id is not (WidgetLayouts.Button or WidgetLayouts.Press or WidgetLayouts.Embed))
                    externalWidgetTypes.Add(field.Type);
        var usedTypes=declarations.SelectMany(row=>row.Fields.Values).Where(field=>field.Kind is "compound" or "reference")
            .Select(field=>field.Type).ToHashSet(StringComparer.Ordinal);
        var fixedIds=FixedSchemas().Select(schema=>schema.Id).ToHashSet(StringComparer.Ordinal);
        bool Supported(string id,HashSet<string> path,int depth)
        {
            if(depth>16||!path.Add(id))return false;
            bool result=registry.Effective(id).Fields.Values.All(field=>field.Kind!="function"&&
                (field.Kind!="compound"||Supported(field.Type,path,depth+1)));
            path.Remove(id);return result;
        }
        foreach(var element in declarations)
        {
            // Actual dependency check is still performed by the native
            // validator for each submitted field and value.
            bool visible=PackPaths.Namespace(element.Id)==registry.Project.Namespace||registry.Project.Dependencies.ContainsKey(PackPaths.Namespace(element.Id));
            if(!visible)continue;
            if(element.Kind=="schema"&&!ownedDefinitions.PrivateType(element.Id)&&(PackPaths.Namespace(element.Id)!=registry.Project.Namespace||
                usedTypes.Contains(element.Id)||fixedIds.Contains(element.Id))&&Supported(element.Id,new(StringComparer.Ordinal),0))
                immutableSchemas.Add(element.Id);
            if(element.Kind=="enum"&&element.Values.TryGetValue(EnumDefinition.ProfileKey,out var profile)&&profile.Value.GetString()==EnumNumbers.Profile)
            {
                _=InformationEnums.Generate(element);kindIds.Add(element.Id);
            }
        }
    }
    // A local pair has one direct schema, no inheritance or module, and
    // cannot be removed in this authoring scope. A reference to it does not
    // authorize inline compounds or imported types. Multiple references use the same nominal guard.
    readonly HashSet<string> referencePairs=new(StringComparer.Ordinal), directInstances=new(StringComparer.Ordinal);
    internal bool PairTarget(string schema)=>referencePairs.Contains(schema);
    internal bool PairLocked(string schema)=>PairTarget(schema)&&nominalConsumers.Contains(schema);
    internal bool PairReference(string type)=>CreatedValue.TryNominal(type,out var spec)&&
        spec is {Cardinality:"single",Kind:"reference"}&&PairTarget(spec.Id);
    internal bool PairInstance(string schema,string id)=>PairTarget(schema)&&
        directInstances.Contains(id)&&createdObjects.GetValueOrDefault(id)==schema&&PackPaths.Namespace(id)==registry.Project.Namespace;
    // A use edge can point to a confirmed local pair without making it
    // a structural child or giving it an editable inheritance contract.
    internal bool DirectPair(string id)=>createdObjects.TryGetValue(id,out var schema)&&PairInstance(schema,id);
    internal IEnumerable<string> DirectPairs()=>directInstances.Where(DirectPair);
    internal bool ListTarget(string schema)=>PairTarget(schema)||immutableSchemas.Contains(schema)&&LocalMember(schema);
    internal bool ListReference(string type)=>CreatedValue.TryNominal(type,out var spec)&&
        spec is {Cardinality:"multiple",Kind:"reference"}&&ListTarget(spec.Id);
    bool PairValue(string type,string owner,JsonElement value)
    {
        // Only the new pair target case narrows direct native editing.
        // Existing captured schemas still use their original validation.
        if(ListReference(type)&&PairTarget(CreatedValue.NativeType(type)))
            return LocalMember(owner)&&FixedShape(value)&&TargetCollaborationProbe.ReferenceIds(NativeText(value)) is {} ids&&
                ids.All(id=>PairInstance(CreatedValue.NativeType(type),id));
        if(!PairReference(type))return true;
        if(PackPaths.Namespace(owner)!=registry.Project.Namespace||!FixedShape(value))return false;
        var native=NativeText(value);
        return native.ValueKind==JsonValueKind.Object&&native.EnumerateObject().Count()==1&&
            native.TryGetProperty("$ref",out var r)&&r.ValueKind==JsonValueKind.String&&
            PairInstance(CreatedValue.NativeType(type),r.GetString()!);
    }
    bool AllowedNominal(string type)=>CreatedValue.TryNominal(type,out var spec)&&
        (spec.Kind=="enum"?kindIds.Contains(spec.Id):immutableSchemas.Contains(spec.Id)||nominalSchemas.Contains(spec.Id));
    // All dynamic registry entries are reconstructed from exact confirmed
    // journal transactions, never from proposals or untrusted file paths.
    Element NewSchema(string id,IReadOnlyDictionary<string,string> definition)
    {
        var schema=new Element{Id=id,Kind="schema"};
        foreach(var (name,type) in definition)
            SchemaContracts.SetField(schema,name,JsonSerializer.SerializeToElement(new{cardinality=CreatedValue.Cardinality(type),
                kind=CreatedValue.Kind(type),type=CreatedValue.NativeType(type)}));
        return schema;
    }
    HashSet<string> managedSyntheticOwners=[];
    internal bool CanGrantEmptyManaged(LiveManagedPack pack)=>!registry.Packs.ContainsKey(pack.Namespace)&&
        !registry.Paths.ContainsKey(pack.Namespace)&&!registry.Project.Registry.ContainsKey(pack.Namespace)&&
        !registry.Project.Dependencies.ContainsKey(pack.Namespace)&&!managedSyntheticOwners.Contains(pack.Namespace);
    internal void GrantEmptyManaged(LiveManagedPack pack)
    {
        // The manifest and direct reference are deterministic from the
        // confirmed owner record. Existing approvals remain unchanged.
        var manifest=pack.Manifest();
        registry.Project.Registry.Add(pack.Namespace,new(pack.RelativeManifest,new SourceLocation()));
        registry.Project.Dependencies.Add(pack.Namespace,new(LiveManagedPack.Version,new SourceLocation()));
        registry.Packs.Add(pack.Namespace,manifest);
        registry.Paths.Add(pack.Namespace,Path.GetFullPath(Path.Combine(Path.GetDirectoryName(registry.ProjectPath)!,pack.RelativeManifest)));
        managedSyntheticOwners.Add(pack.Namespace);
        registry.BeginReadProjection(_=>{});
    }
    Manifest SyntheticOwner(string id)
    {
        string owner=PackPaths.Namespace(id);
        return owner==registry.Project.Namespace?registry.Project:managedSyntheticOwners.Contains(owner)&&registry.Packs.TryGetValue(owner,out var pack)?pack:
            throw new InvalidDataException("Synthetic registry owner not approved");
    }
    void AddSynthetic(Element element)
    {
        var pack=SyntheticOwner(element.Id);
        if(registry.Elements.ContainsKey(element.Id))
            throw new InvalidDataException("Synthetic registry identity conflict");
        string name=element.Id[(pack.Namespace.Length+2)..];
        if(!pack.Elements.TryAdd(name,new(element.Kind,"<confirmed-registry>",element.Loc)))
            throw new InvalidDataException("Synthetic locator identity conflict");
        registry.Elements.Add(element.Id,element);
    }
    void RemoveSynthetic(Element element)
    {
        var pack=SyntheticOwner(element.Id);pack.Elements.Remove(element.Id[(pack.Namespace.Length+2)..]);
        registry.Elements.Remove(element.Id);
        // Native effective values are memoized. A temporary candidate cannot
        // survive a rejected proposal; invalidate only the in-memory cache.
        registry.BeginReadProjection(_=>{});
    }
    public bool ValidNewSchema(string schemaId,string owner,IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values)
    {
        if(!authoringEnabled||definition.Values.Any(type=>CreatedValue.IsNominal(type)&&!AllowedNominal(type)&&!PairReference(type)&&!ListReference(type)))return false;
        Element? candidate=null;bool added=false;
        try
        {
            if(registry.Project.Elements.ContainsKey(schemaId[(registry.Project.Namespace.Length+2)..]))return false;
            if(definition.Any(p=>!PairValue(p.Value,owner,values[p.Key])))return false;
            candidate=NewSchema(schemaId,definition);
            AddSynthetic(candidate);added=true;
            var members=definition.ToDictionary(row=>row.Key,row=>SchemaContracts.FromTransport(CreatedValue.ForBuild(row.Value,values[row.Key]),owner),StringComparer.Ordinal);
            _=SchemaContracts.Validate(registry,schemaId,members);
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException or InvalidDataException){return false;}
        finally{if(added)RemoveSynthetic(candidate!);}
    }
    public void RegisterKind(Element element)
    {
        if(!authoringEnabled||element.Kind!="enum")throw new InvalidDataException("Unadmitted Kind");
        _=InformationEnums.Generate(element);AddSynthetic(element);kindIds.Add(element.Id);
    }
    public void UpdateKind(Element element,bool additive)
    {
        if(!authoringEnabled||!kindIds.Contains(element.Id)||capturedIds.Contains(element.Id)&&
            (!managedSyntheticOwners.Contains(PackPaths.Namespace(element.Id))||additive)||
            !KindAuthoring.PreservesMembers(registry.Get(element.Id,"enum"),element,additive))
            throw new InvalidDataException("Kind contract changed");
        registry.Elements[element.Id]=element;registry.BeginReadProjection(_=>{});
    }
    public void RegisterCreatedSchema(string id,IReadOnlyDictionary<string,string> fields)
    {
        if(!authoringEnabled)return;
        AddSynthetic(NewSchema(id,fields));TrackTypes(fields);
        if(PackPaths.Namespace(id)==registry.Project.Namespace)Links.Register(id,fields);
        if(fields.Values.Any(CreatedValue.IsNominal))nominalSchemas.Add(id);
        // A direct local pair can also hold references to previously admitted
        // pairs. No imported, embedded, mutable or cyclic schema is inferred.
        if(PackPaths.Namespace(id)==registry.Project.Namespace&&fields.Count is >=1 and <=5&&fields.Values.All(t=>
            t is "bool" or "int" or "string"||ValueArrayContract.Supports(t)||CreatedValue.TryNominal(t,out var slot)&&slot.Kind=="reference"&&PairLocked(slot.Id)))
            referencePairs.Add(id);
    }
    public void RegisterCreatedObject(string id,string schema,bool direct=false)
    {
        if(!authoringEnabled)return;
        _=registry.Get(schema,"schema",id);
        var element=new Element{Id=id,Kind="object"};
        element.Uses.Add(new(schema,element.Loc,id,"schema"));
        AddSynthetic(element);createdObjects.Add(id,schema);MarkUsed(schema);
        if(direct)directInstances.Add(id);
    }
    public void UpdateProvenManagedSchema(string id,IReadOnlyDictionary<string,string> fields,IEnumerable<RevisionChange> changes)=>
        UpdateProvenCapturedSchema(id,fields,changes,false);
    public void UpdateProvenLocalPropertySchema(string id,IReadOnlyDictionary<string,string> fields,IEnumerable<RevisionChange> changes)=>
        UpdateProvenCapturedSchema(id,fields,changes,true);
    void UpdateProvenCapturedSchema(string id,IReadOnlyDictionary<string,string> fields,IEnumerable<RevisionChange> changes,bool localProperty)
    {
        if(!authoringEnabled||!capturedIds.Contains(id)||(localProperty?PackPaths.Namespace(id)!=registry.Project.Namespace:!managedSyntheticOwners.Contains(PackPaths.Namespace(id))))
            throw new InvalidDataException("Unadmitted captured schema");
        var current=registry.Get(id,"schema");
        if(!localProperty&&(fields.Values.Any(type=>type is not ("int" or "string" or "bool"))||
            current.Fields.Any(row=>!ObjectCreationSpec.PropertyPrimitive(row.Value)))||
            current.Fields.Any(row=>fields.TryGetValue(row.Key,out var type)&&type!=ObjectCreationSpec.PropertyFieldType(row.Value)))
            throw new InvalidDataException("Captured schema migration changes existing type");
        var removed=current.Fields.Keys.Except(fields.Keys).ToArray();var added=fields.Keys.Except(current.Fields.Keys).ToArray();
        if(removed.Length>1||added.Length>1||removed.Length+added.Length==0||
            removed.Any(name=>!ObjectCreationSpec.PropertyPrimitive(current.Fields[name]))||added.Any(name=>fields[name] is not ("int" or "string" or "bool"))||
            removed.Length==1&&added.Length==1&&current.Fields[removed[0]].Type!=fields[added[0]])
            throw new InvalidDataException("Invalid captured field lifecycle");
        var next=JsonData.Clone(current);
        foreach(string name in removed)next.Fields.Remove(name);
        foreach(string name in added)SchemaContracts.SetField(next,name,JsonSerializer.SerializeToElement(new{cardinality="single",kind="general",type=fields[name]}));
        registry.Elements[id]=next;
        foreach(var group in changes.GroupBy(change=>change.Target.ObjectId))
        {
            var owner=JsonData.Clone(registry.Get(group.Key,"object"));
            foreach(var change in group)
                if(change.Value.ValueKind==JsonValueKind.Null)owner.Data.Remove(change.Target.FieldId);
                else owner.Data[change.Target.FieldId]=SchemaContracts.FromTransport(change.Value,owner.Id);
            registry.Elements[owner.Id]=owner;
        }
        registry.BeginReadProjection(_=>{});
    }
    public void UpdateCreatedSchema(string id,IReadOnlyDictionary<string,string> fields)
    {
        if(!authoringEnabled||capturedIds.Contains(id))return;
        if(PairLocked(id)||nominalSchemas.Contains(id)&&!CanEvolveStandalone(id))throw new InvalidDataException("Immutable nominal contract changed");
        referencePairs.Remove(id); // Do not freeze an existing structural Undo chain.
        var schema=registry.Get(id,"schema");
        schema.Fields=NewSchema(id,fields).Fields;
        registry.BeginReadProjection(_=>{});
    }
    public bool ValidateStandaloneGrowth(string id,IReadOnlyDictionary<string,string> fields,string owner,string added,JsonElement value)
    {
        if(!CanEvolveStandalone(id))return false;
        var candidate=NewSchema(id,fields);
        var prior=registry.Get(id,"schema");
        if(candidate.Fields.Count!=prior.Fields.Count+1||prior.Fields.Any(row=>!candidate.Fields.TryGetValue(row.Key,out var field)||
            row.Value.Type!=field.Type||row.Value.Kind!=field.Kind||row.Value.Cardinality!=field.Cardinality)||
            !candidate.Fields.TryGetValue(added,out var fresh)||fresh.Kind!="general"||fresh.Cardinality!="single")return false;
        return CheckCandidate(candidate,true,()=>{
            _=SchemaContracts.Validate(registry,id,new Dictionary<string,SchemaDatum>{{added,SchemaContracts.FromTransport(CreatedValue.ForBuild(fields[added],value),owner)}});
            return InformationStructs.Describe(registry,id);
        }) is not null;
    }
    public Element? StandaloneCandidate(string id,IReadOnlyDictionary<string,string> fields,bool edit)
    {
        if(!authoringEnabled||fields.Values.Any(type=>CreatedValue.IsNominal(type)&&!AllowedNominal(type))||
            edit&&(!standaloneSchemas.Contains(id)||Used(id)))return null;
        try
        {
            var candidate=NewSchema(id,fields);
            return CheckCandidate(candidate,edit,()=>{_=SchemaContracts.Validate(registry,id);return InformationStructs.Describe(registry,id);}) is null?null:candidate;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException){return null;}
    }
    public void RegisterStandalone(Element element,IReadOnlyDictionary<string,string> fields,bool edit)
    {
        if(edit){registry.Elements[element.Id]=element;registry.BeginReadProjection(_=>{});}
        else {AddSynthetic(element);standaloneSchemas.Add(element.Id);nominalSchemas.Add(element.Id);}
        TrackTypes(fields);
        if(PackPaths.Namespace(element.Id)==registry.Project.Namespace)Links.Register(element.Id,fields);
    }
    // Candidate only changes the in-memory exact captured registry. No
    // compiler, project source or project DLL access.
    InformationStructs.Definition? CheckCandidate(Element candidate,bool edit,Func<InformationStructs.Definition> validate)
    {
        Element? old=null;bool staged=false;
        try
        {
            if(edit){old=registry.Get(candidate.Id,candidate.Kind);registry.Elements[candidate.Id]=candidate;registry.BeginReadProjection(_=>{});staged=true;}
            else {AddSynthetic(candidate);staged=true;}
            return validate();
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException){return null;}
        finally
        {
            if(staged)
            {
                if(edit){registry.Elements[candidate.Id]=old!;registry.BeginReadProjection(_=>{});}
                else RemoveSynthetic(candidate);
            }
        }
    }
    // The original Information authoring rule is an explicit direct
    // contain-function unit plus its owner's native generated name. A
    // merely included or inherited function does not acquire ownership.
    // Capture the exact direct single-common C# implementation once from
    // the admitted registry; no source/registry traversal during Save.
    internal Dictionary<RevisionTarget,(string Owner,string Feature)> CaptureSharedBodyOwners(IReadOnlySet<RevisionTarget> targets)
    {
        var result=new Dictionary<RevisionTarget,(string Owner,string Feature)>();
        if(targets.Count<2)return result;
        var local=capturedIds.Where(id=>PackPaths.Namespace(id)==registry.Project.Namespace)
            .Select(id=>registry.Get(id)).ToDictionary(row=>row.Id,StringComparer.Ordinal);
        var implementations=local.Values.Where(row=>row.Kind=="implementation"&&row.Function is not null)
            .GroupBy(row=>row.Function!,StringComparer.Ordinal).ToDictionary(group=>group.Key,group=>group.ToArray(),StringComparer.Ordinal);
        foreach(var owner in local.Values.Where(row=>row.Kind=="schema"))
        foreach(var relation in owner.Contains.Where(edge=>edge.Kind=="function"&&edge.Origin==owner.Id))
        {
            if(!relation.Id.StartsWith(owner.Id+"_Function_",StringComparison.Ordinal)||
                !local.TryGetValue(relation.Id,out var feature)||feature.Kind!="function"||feature.Parent is not null||feature.Signature is null||
                implementations.GetValueOrDefault(feature.Id) is not [var implementation]||implementation.Parent is not null||
                implementation.Signature?.Matches(feature.Signature)!=true||implementation.Bodies.Count!=1||
                implementation.Bodies.GetValueOrDefault("common") is not {SourceKind:"csharp"} direct||direct.Origin!=implementation.Id)
                continue;
            var target=new RevisionTarget(implementation.Id,"body:common");
            if(targets.Contains(target))result.TryAdd(target,(owner.Id,feature.Id));
        }
        return result;
    }
    internal FunctionCreation.CapturedDonor[] CaptureCopyDonors(ReconstructionInputs inputs)
    {
        if(inputs.Selection is not {ManagedAuthoring:true,Authored:true})return [];
        var authored=inputs.AuthoredTargets().Where(source=>source.Target.FieldId.StartsWith("body:",StringComparison.Ordinal))
            .ToDictionary(source=>source.Target);
        var result=new List<FunctionCreation.CapturedDonor>();
        foreach(string id in capturedIds.Where(id=>managedSyntheticOwners.Contains(PackPaths.Namespace(id))))
        {
            var selected=registry.Get(id);
            if(selected.Kind!="implementation"||selected.Parent is not null&&inputs.Selection.ManagedInheritance!=true)continue;
            try
            {
                var effective=registry.Effective(id);
                if(effective.Function is not { } featureId||PackPaths.Namespace(featureId)!=PackPaths.Namespace(id)||
                    !capturedIds.Contains(featureId))continue;
                var feature=registry.Get(featureId,"function");
                if(feature.Parent is not null||feature.Provides.Count!=0||feature.Modules.Count!=0||feature.Uses.Count!=0||
                    feature.Contains.Count!=0||feature.Includes.Count!=0||feature.Values.Count!=0||feature.Signature is not { } signature||
                    !FunctionCreation.CopySignature(signature))continue;
                var provider=registry.Implementation(feature.Id,id,feature.Id,new());
                // Only a one-target approved project can select a specialized
                // body without inventing another platform's fallback. In a
                // multi-target project keep requiring a common-only donor.
                string target=targets is [var only]&&provider.Bodies.ContainsKey(only)?only:"common";
                if(target!="common"&&target is not ("portable" or "windows" or "linux")||
                    target=="common"&&provider.Bodies.Keys.Any(key=>key!="common"))continue;
                var methodContext=capturedMethodImports.GetValueOrDefault(id);
                if(provider.Signature?.Format()!=signature.Format()||provider.Imports.Count!=0&&methodContext is null||provider.Modules.Count!=0||
                    provider.Uses.Count!=0||provider.Includes.Count!=0||provider.Contains.Count!=0||provider.Provides.Count!=0||
                    provider.Bodies.GetValueOrDefault(target) is not {SourceKind:"csharp"} body)continue;
                // A direct selected body and an inherited body are distinct
                // source identities. Only exact same-owner named method
                // context and an actual admitted declaring source qualify.
                if(PackPaths.Namespace(body.Origin)!=PackPaths.Namespace(id)||!capturedIds.Contains(body.Origin)||
                    registry.Get(body.Origin,"implementation") is not { } origin||origin.Imports.Count!=0&&(methodContext is null||origin.Id!=id)||
                    origin.Signature?.Format()!=signature.Format()||
                    origin.Bodies.GetValueOrDefault(target) is not {SourceKind:"csharp"} direct||direct.Origin!=origin.Id||direct.Path!=body.Path||
                    !authored.TryGetValue(new(body.Origin,"body:"+target),out var source))continue;
                result.Add(new(feature.Id,signature,id,body.Origin,source.Target,source.Path,methodContext));
            }
            catch(Exception error)when(error is BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException){continue;}
        }
        return result.ToArray();
    }
    readonly Dictionary<string,NativeScopedMethodImports.Proof> capturedMethodImports=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeProviderGraphCopy.Donor> capturedGraphDonors=new(StringComparer.Ordinal);
    internal NativeProviderGraphCopy.Donor[] GraphCopyDonors()=>capturedGraphDonors.Values.Where(donor=>!donor.Observed.ScopedBatchProof).ToArray();
    internal NativeProviderCopySet[] CaptureCopySets(ReconstructionInputs inputs)
    {
        if(inputs.Selection is not {ManagedAuthoring:true,Authored:true})return [];
        var authored=inputs.AuthoredTargets().Where(row=>row.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)).ToDictionary(row=>row.Target);
        var result=new List<NativeProviderCopySet>();
        foreach(string id in capturedIds.Where(id=>managedSyntheticOwners.Contains(PackPaths.Namespace(id))))
        {
            try
            {
                var selected=registry.Get(id);
                if(selected.Kind!="implementation"||selected.Parent is not null&&!inputs.Selection.ManagedInheritance)continue;
                var effective=registry.Effective(id);
                if(effective.Function is not { } featureId||PackPaths.Namespace(featureId)!=PackPaths.Namespace(id)||!capturedIds.Contains(featureId))continue;
                var feature=registry.Get(featureId,"function");
                if(feature.Parent is not null||feature.Provides.Count!=0||feature.Modules.Count!=0||feature.Uses.Count!=0||
                    feature.Contains.Count!=0||feature.Includes.Count!=0||feature.Values.Count!=0||feature.Signature is not { } signature||!FunctionCreation.CopySignature(signature))continue;
                var provider=registry.Implementation(feature.Id,id,feature.Id,new());
                if(provider.Signature?.Format()!=signature.Format()||provider.Bodies.Count is <2 or >4||!provider.Bodies.ContainsKey("common")||
                    provider.Bodies.Keys.Any(target=>target is not ("common" or "portable" or "windows" or "linux"))||
                    !targets.All(target=>provider.Bodies.ContainsKey(target)||provider.Bodies.ContainsKey("common"))||
                    provider.Modules.Count!=0||provider.Uses.Count!=0||provider.Includes.Count!=0||provider.Contains.Count!=0||provider.Provides.Count!=0)continue;
                // Prior single-target specialized C# marker must continue
                // to replay with exactly its old one-body identity.
                if(targets.Length==1&&provider.Bodies.Values.All(body=>body.SourceKind=="csharp"))continue;
                var parts=new List<NativeProviderCopySet.Part>();
                foreach(var (target,body) in provider.Bodies.OrderBy(row=>row.Key=="common"?0:1).ThenBy(row=>row.Key,StringComparer.Ordinal))
                {
                    if(PackPaths.Namespace(body.Origin)!=PackPaths.Namespace(id)||!capturedIds.Contains(body.Origin))break;
                    var origin=registry.Get(body.Origin,"implementation");
                    if(origin.Signature?.Format()!=signature.Format()||origin.Bodies.GetValueOrDefault(target) is not { } direct||
                        direct.Origin!=origin.Id||direct.Path!=body.Path||direct.SourceKind!=body.SourceKind)break;
                    if(body.SourceKind=="csharp"&&provider.Imports.Count==0&&origin.Imports.Count==0&&authored.TryGetValue(new(origin.Id,"body:"+target),out var source))
                        parts.Add(new(target,origin.Id,new(featureId,signature,id,origin.Id,source.Target,source.Path),null));
                    else if(body.SourceKind=="blueprint"&&id==origin.Id&&capturedGraphDonors.TryGetValue(origin.Id+"|"+target,out var graph)&&graph.Observed.ScopedBatchProof)
                        parts.Add(new(target,origin.Id,null,graph));
                    else break;
                }
                if(parts.Count==provider.Bodies.Count)result.Add(new(feature.Id,signature,id,parts.ToArray()));
            }
            catch(Exception error)when(error is BuildError or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException){continue;}
        }
        return result.ToArray();
    }
    internal Dictionary<string,string> SlotVariants(string implementation)
    {
        // The original pack inventory already required coverage for every
        // configured target. Authored target additions/removals overlay it.
        var captured=capturedIds.Contains(implementation)?registry.Get(implementation,"implementation"):null;
        return targets.Order(StringComparer.Ordinal).ToDictionary(t=>t,t=>
            captured?.Bodies.ContainsKey(t)==true?t:"common",StringComparer.Ordinal);
    }
    public sealed record ModuleChoice(string Function,string Signature,string[] Providers);
    public ModuleChoice[] ModuleChoices()
    {
        // Admission-only inventory from already captured native declarations.
        // A scoped default cannot be overridden by a public function-level
        // provider in this slice; every candidate covers the captured targets.
        var declarations=capturedIds.Select(id=>registry.Get(id)).ToArray();
        var implementations=declarations.Where(e=>e.Kind=="implementation"&&e.Parent is null&&e.Modules.Count==0&&e.Includes.Count==0&&e.Uses.Count==0&&e.Contains.Count==0&&e.Provides.Count==0&&
            targets.All(target=>e.Bodies.ContainsKey(target)||e.Bodies.ContainsKey("common"))&&
            (e.Imports.Count==0&&e.Bodies.Values.All(body=>body.SourceKind=="csharp")||capturedMethodImports.ContainsKey(e.Id)||e.Bodies.Values.All(body=>body.SourceKind=="blueprint"||body.SourceKind=="csharp"&&e.Imports.Count==0)&&e.Bodies.Where(row=>row.Value.SourceKind=="blueprint").All(row=>capturedGraphDonors.ContainsKey(e.Id+"|"+row.Key))&&e.Bodies.Values.Any(body=>body.SourceKind=="blueprint")))
            .ToLookup(e=>e.Function,StringComparer.Ordinal);
        var result=new List<ModuleChoice>();
        foreach(var function in declarations.Where(e=>e.Kind=="function"&&e.Parent is null&&e.Provides.Count==0&&e.Modules.Count==0&&
            e.Uses.Count==0&&e.Contains.Count==0&&e.Values.Count==0&&e.Signature is not null&&
            (PackPaths.Namespace(e.Id)==registry.Project.Namespace||registry.Project.Dependencies.ContainsKey(PackPaths.Namespace(e.Id)))))
        {
            var providers=implementations[function.Id].Where(impl=>function.Signature!.Matches(impl.Signature)&&
                (PackPaths.Namespace(impl.Id)==registry.Project.Namespace||registry.Project.Dependencies.ContainsKey(PackPaths.Namespace(impl.Id))))
                .Select(impl=>impl.Id).Order(StringComparer.Ordinal).ToArray();
            if(providers.Length!=0)result.Add(new(function.Id,function.Signature!.Format(false),providers));
        }
        return result.OrderBy(row=>row.Function,StringComparer.Ordinal).ToArray();
    }
    // Only declaration metadata is projected. Body files and target resolution
    // continue to belong to the original implementation at Build time.
    readonly Dictionary<string,Element> standalone=new(StringComparer.Ordinal);
    internal bool AdmitCaptured(FunctionCreation.PackCall pack)
    {
        var ns=PackPaths.Namespace(pack.Id);
        if(!authoringEnabled||!capturedIds.Contains(pack.Id)||!capturedIds.Contains(pack.Implementation)||
           !registry.Project.Dependencies.TryGetValue(ns,out var dep)||dep.Version!=pack.Version||
           managedSyntheticOwners.Contains(ns)||!targets.All(pack.Targets.ContainsKey))return false;
        var feature=registry.Get(pack.Id,"function");
        if(feature.Provides.Count!=1||!feature.Provides.TryGetValue(pack.Id,out var link)||link.Id!=pack.Implementation||
           feature.Signature!.Format()!=pack.Signature.Format()||BlueprintAsync.Frame(feature)!=pack.Frame?.Mode)return false;
        var impl=registry.Implementation(pack.Id,link.Id,pack.Id,link.Loc);
        if(impl.Parent!=null||impl.Imports.Values.Any(i=>i.Scope!=null)||
            !targets.All(t=>pack.Targets[t]==(impl.Bodies.ContainsKey(t)?t:"common")))return false;
        standalone[pack.Id]=impl;
        return true;
    }
    internal void ObserveStandalone(Element feature,Element body)
    {
        if(!authoringEnabled)return;
        if(standalone.ContainsKey(feature.Id))
        {
            registry.Elements[feature.Id]=feature;
            registry.Elements[body.Id]=body;
        }
        else {AddSynthetic(feature);AddSynthetic(body);}
        standalone[feature.Id]=body;
        registry.BeginReadProjection(_=>{});
    }
    internal Element? Standalone(string id)=>standalone.GetValueOrDefault(id);
    internal IEnumerable<string> CompatibleStandalone(string function)
    {
        var slot=registry.Get(function,"function");
        return standalone.Where(p=>slot.Signature!.Matches(p.Value.Signature)).Select(p=>p.Key).Order(StringComparer.Ordinal);
    }
    public ModuleChoice RegisterScopedProvider(Element feature,Element implementation)
    {
        // The caller supplies only a validated, applied FunctionCreation
        // receipt. A scoped function has no function-level default, and
        // the exact common provider covers every admitted target.
        if(!authoringEnabled||feature.Kind!="function"||feature.Provides.Count!=0||feature.Parent is not null||
            implementation.Kind!="implementation"||implementation.Parent is not null||
            PackPaths.Namespace(feature.Id)!=PackPaths.Namespace(implementation.Id)||
            (PackPaths.Namespace(feature.Id)!=registry.Project.Namespace&&!managedSyntheticOwners.Contains(PackPaths.Namespace(feature.Id)))||
            implementation.Function!=feature.Id||
            feature.Signature?.Matches(implementation.Signature)!=true||implementation.Bodies.Count!=1||
            implementation.Bodies.GetValueOrDefault("common")?.SourceKind!="csharp")
            throw new InvalidDataException("Invalid confirmed scoped provider");
        AddSynthetic(feature);AddSynthetic(implementation);
        _=registry.Implementation(feature.Id,implementation.Id,feature.Id,new());
        return new(feature.Id,feature.Signature!.Format(false),[implementation.Id]);
    }
    readonly HashSet<string> privateSlotProviders=new(StringComparer.Ordinal);
    bool ExactPrivateBody(Element implementation)=>implementation.Bodies.Count is >=1 and <=4&&
        implementation.Bodies.All(row=>row.Key is "common" or "portable" or "windows" or "linux"&&row.Value.SourceKind=="blueprint"&&row.Value.Origin==implementation.Id)&&
        targets.All(target=>implementation.Bodies.ContainsKey(target)||implementation.Bodies.ContainsKey("common"))&&
        (implementation.Bodies.ContainsKey("common")||implementation.Bodies.Count==1&&targets is [var only]&&implementation.Bodies.ContainsKey(only));
    public bool ValidatePrivateProvider(string owner,string function,Element implementation)
    {
        bool staged=false;
        try
        {
            if(implementation.Function!=function||implementation.Parent is not null||!ExactPrivateBody(implementation))return false;
            AddSynthetic(implementation);staged=true;registry.BeginReadProjection(_=>{});
            return ValidOverride(owner,function,implementation.Id);
        }
        catch(Exception error)when(error is BuildError or InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException){return false;}
        finally{if(staged)RemoveSynthetic(implementation);}
    }
    public void RegisterAdditionalProvider(Element implementation,bool privateSlot=false)
    {
        if(implementation.Function is not { } function||!authoringEnabled||implementation.Kind!="implementation"||implementation.Parent is not null||
            PackPaths.Namespace(function)!=PackPaths.Namespace(implementation.Id)||!managedSyntheticOwners.Contains(PackPaths.Namespace(function)))
            throw new InvalidDataException("Additional provider owner differs");
        var feature=registry.Get(function,"function");
        if(feature.Provides.Count!=0||!feature.Signature!.Matches(implementation.Signature)||!privateSlot&&implementation.Imports.Count!=0||
            !(privateSlot?ExactPrivateBody(implementation):implementation.Bodies.Count==1&&implementation.Bodies.GetValueOrDefault("common")?.SourceKind is ("csharp" or "blueprint")))
            throw new InvalidDataException("Additional provider contract differs");
        AddSynthetic(implementation);_=registry.Implementation(function,implementation.Id,function,new());if(privateSlot)privateSlotProviders.Add(implementation.Id);
    }
    public Element ModuleCandidate(string id,IReadOnlyDictionary<string,string> slots)
    {
        var module=new Element{Id=id,Kind="module"};
        foreach(var (function,provider) in slots)
        {
            var contract=registry.Get(function,"function");
            module.Requires.Add(function,new(contract.Signature!,new(),id));
            module.Defaults.Add(function,new(provider,new(),id,"implementation"));
        }
        return module;
    }
    // The native generated interface's source and shape depend on required
    // method contracts, not defaults. The admission choice index proves the
    // same direct function contract and target coverage; recheck the exact
    // selected implementation using native resolution without regenerating
    // the entire nominal closure on an ordinary provider edit.
    public bool ValidModuleDefault(string module,string function,string provider)
    {
        try
        {
            var declaration=registry.Get(module,"module");var requirement=declaration.Requires[function];
            registry.Signature(function,requirement.Signature,module,requirement.Loc);
            var impl=registry.Implementation(function,provider,module,new());
            return targets.All(target=>impl.Bodies.ContainsKey(target)||impl.Bodies.ContainsKey("common"));
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or KeyNotFoundException){return false;}
    }
    public InformationStructs.Definition? ValidateModule(Element module,bool edit,IEnumerable<string>? owners=null)=>CheckCandidate(module,edit,()=>
    {
        foreach(string target in targets)_=new Planner(registry,target).Module(module.Id);
        foreach(string owner in owners??[])ValidateOwnerBindings(owner);
        return InformationStructs.Describe(registry,module.Id);
    });
    void ValidateOwnerBindings(string owner)
    {
        foreach(string target in targets)
        {
            var planner=new Planner(registry,target);
            foreach(string function in planner.ModulesFor(owner).Required.Keys)planner.Bind(owner,function);
        }
    }
    public bool ValidOverride(string owner,string function,string provider)
    {
        if(!IsModuleOwner(owner))return false;
        var element=registry.Get(owner,"object");
        if(!element.Provides.TryGetValue(function,out var prior))prior=null;
        try
        {
            if(provider.Length==0)element.Provides.Remove(function);
            else element.Provides[function]=new(provider,new(),owner,"implementation");
            registry.BeginReadProjection(_=>{});ValidateOwnerBindings(owner);
            return true;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or KeyNotFoundException){return false;}
        finally
        {
            if(prior is null)element.Provides.Remove(function);else element.Provides[function]=prior;
            registry.BeginReadProjection(_=>{});
        }
    }
    public void RegisterOverride(string owner,string function,string provider)
    {
        var element=registry.Get(owner,"object");
        if(provider.Length==0)element.Provides.Remove(function);
        else element.Provides[function]=new(provider,new(),owner,"implementation");
        registry.BeginReadProjection(_=>{});
    }
    public void RegisterModule(Element element,bool edit)
    {
        if(edit){registry.Elements[element.Id]=element;registry.BeginReadProjection(_=>{});}
        else AddSynthetic(element);
    }
    public Element EffectiveModule(string id)=>registry.Effective(registry.Get(id,"module").Id);
    public ModuleContract ModuleBindings(string id)=>new Planner(registry,targets[0]).Module(id);
    public InformationStructs.Definition Generated(string id,bool reference=false)=>reference?InformationStructs.DescribeReference(registry,id):InformationStructs.Describe(registry,id);
    public bool ValidAttachment(string owner,string module)
    {
        if(!IsModuleOwner(owner))return false;
        var element=registry.Get(owner,"object");
        if(element.Modules.Count>1)return false;
        var prior=element.Modules.ToArray();
        try
        {
            element.Modules=[new(module,new(),owner,"module")];registry.BeginReadProjection(_=>{});
            ValidateOwnerBindings(owner);
            return true;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or KeyNotFoundException){return false;}
        finally{element.Modules=prior.ToList();registry.BeginReadProjection(_=>{});}
    }
    public void RegisterAttachment(string owner,string module)
    {
        var element=registry.Get(owner,"object");
        if(!IsModuleOwner(owner)||element.Modules.Count>1)throw new InvalidDataException("Unadmitted module owner");
        element.Modules=[new(module,new(),owner,"module")];MarkUsed(module);registry.BeginReadProjection(_=>{});
    }
    public bool ValidAuthored(string schemaId,string field,string type,string owner,JsonElement value)
    {
        if(!authoringEnabled||(!AllowedNominal(type)&&!PairReference(type)&&!ListReference(type))||!FixedShape(value))return false;
        try
        {
            var schema=registry.Get(schemaId,"schema");
            if(!PairValue(type,owner,value)||!schema.Fields.TryGetValue(field,out var contract)||contract.Kind!=CreatedValue.Kind(type)||
                contract.Cardinality!=CreatedValue.Cardinality(type)||contract.Type!=CreatedValue.NativeType(type))return false;
            _=SchemaContracts.Validate(registry,schemaId,new Dictionary<string,SchemaDatum>{{field,SchemaContracts.FromTransport(NativeText(value),owner)}});
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
    }
    readonly Dictionary<RevisionTarget,Entry> entries=[];
    readonly Dictionary<string,List<Entry>> byOwner=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,JsonElement> latest=[],previous=[];
    readonly string[] targets;
    // A group is one native compound root with named, stationary leaf
    // members. Arrays are atomic leaves; indices are never journal IDs.
    sealed record PathMember(RevisionTarget Root,string[] Segments);
    readonly Dictionary<RevisionTarget,PathMember> paths=[];
    readonly Dictionary<RevisionTarget,List<RevisionTarget>> groups=[];
    bool pathsEnabled,admittedPaths;
    public bool HasPaths=>paths.Count!=0;
    // Baseline capability is immutable; a confirmed removal may retire
    // every current path without invalidating its original admission.
    public bool HasAdmittedPaths=>admittedPaths;
    public bool IsPath(RevisionTarget target)=>paths.ContainsKey(target);
    public bool IsGroup(RevisionTarget target)=>groups.ContainsKey(target);
    public bool IsGrouped(RevisionTarget target)=>IsGroup(target)||IsPath(target);
    public string[] DataPath(Entry entry)=>paths.TryGetValue(entry.Target,out var path)?[entries[path.Root].Field,..path.Segments]:[entry.Field];
    public string? PathCaption(RevisionTarget target)=>paths.TryGetValue(target,out var path)?
        entries[path.Root].Field+" / "+string.Join(" / ",path.Segments):null;
    // Derive the same path identities for admitted roots and new objects.
    // Initial dynamic leaf values are part of the creation transaction, so
    // replay can verify them before publishing any new field descriptor.
    sealed record DerivedPath(Entry Entry,PathMember Member);
    IEnumerable<DerivedPath> DerivePaths(Entry root)
    {
        if(Visual(root) is null)yield break;
        var members=new List<(string[] Segments,SchemaField Contract)>();
        void Walk(SchemaField field,string[] prefix)
        {
            if(field is {Kind:"compound",Cardinality:"single"})
                foreach(var (name,child) in registry.Effective(field.Type).Fields)Walk(child,[..prefix,name]);
            else members.Add((prefix,field));
        }
        Walk(root.Contract,[]);
        if(members.Count is <1 or >64)yield break;
        foreach(var (segments,contract) in members)
        {
            var target=new RevisionTarget(root.Target.ObjectId,PathPrefix+root.Field+"/"+string.Join("/",segments));
            if(target.FieldId.Length>256)continue;
            var member=new PathMember(root.Target,segments);
            var value=Extract(RootEnvelope(root,root.Descriptor.Value),member);
            var descriptor=new TargetProjectField(target.FieldId,Type,true,value);
            yield return new(new(target,segments[^1],contract,descriptor,false,null,null),member);
        }
    }
    void AddPaths(Entry root,DerivedPath[] derived)
    {
        if(derived.Length==0)return;
        if(root.RawRoot)AddEntry(root);
        foreach(var path in derived)
        {
            paths.Add(path.Entry.Target,path.Member);AddEntry(path.Entry);
            if(!groups.TryGetValue(root.Target,out var list))groups.Add(root.Target,list=[]);
            list.Add(path.Entry.Target);
        }
    }
    void AddEntry(Entry entry)
    {
        entries.Add(entry.Target,entry);
        if(!byOwner.TryGetValue(entry.Target.ObjectId,out var list))byOwner.Add(entry.Target.ObjectId,list=[]);
        list.Add(entry);
    }
    // Keep distinct leaf addresses. The lifetime guard intentionally counts
    // only one incoming edge per root and isn't available in every project.
    // Only captured local roots with admitted path projections participate.
    readonly Dictionary<string,HashSet<RevisionTarget>> memberUses=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,string> memberSources=[];
    void IndexMember(RevisionTarget leaf,JsonElement value)
    {
        if(!paths.TryGetValue(leaf,out var path)||path.Segments.Length!=1||
            !path.Root.FieldId.StartsWith(Prefix,StringComparison.Ordinal)||
            entries[leaf].Contract is not {Kind:"reference",Cardinality:"single"}||
            !CapturedObject(leaf.ObjectId))return;
        if(memberSources.Remove(leaf,out string? prior))
        {
            var old=memberUses[prior];old.Remove(leaf);
            if(old.Count==0)memberUses.Remove(prior);
        }
        if(Native(value) is not {ValueKind:JsonValueKind.Object} reference||
            !reference.TryGetProperty("$ref",out var link)||link.ValueKind!=JsonValueKind.String)return;
        string source=link.GetString()!;
        if(!memberUses.TryGetValue(source,out var targets))memberUses.Add(source,targets=[]);
        targets.Add(leaf);memberSources.Add(leaf,source);
    }
    public IEnumerable<RevisionTarget> MemberUses(string source)=>
        memberUses.TryGetValue(source,out var targets)?targets:Array.Empty<RevisionTarget>();

    public void EnablePaths()
    {
        if(pathsEnabled)return;
        pathsEnabled=true;
        foreach(var root in entries.Values.Where(entry=>!entry.IsDefault&&!entry.CanInherit&&entry.Descriptor.Writable&&
            entry.Contract is {Kind:"compound",Cardinality:"single"}&&Local(entry.Descriptor.Value)).ToArray())
            AddPaths(root,DerivePaths(root).ToArray());
        foreach(var leaf in paths.Keys)IndexMember(leaf,entries[leaf].Descriptor.Value);
        admittedPaths=paths.Count!=0;
    }
    IEnumerable<Entry> CreatedRoots(string schema,string owner,IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values)
    {
        foreach(var (field,type) in definition.OrderBy(row=>row.Key,StringComparer.Ordinal))
        {
            SchemaField? contract=null;
            if(CreatedValue.TryNominal(type,out var nominal))
                contract=new(nominal.Cardinality,nominal.Kind,nominal.Id,schema,new());
            else if(IsFixedType(type))
                contract=registry.Get(schema,"schema").Fields.GetValueOrDefault(field);
            if(contract is not {Kind:"compound",Cardinality:"single"}||!values.TryGetValue(field,out var value)||!FixedShape(value))continue;
            var target=new RevisionTarget(owner,field);
            yield return new(target,field,contract,new(field,type,true,value),false,null,null,RawRoot:true);
        }
    }
    public RevisionChange[] InitialCreatedPaths(string schema,string owner,IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values)=>
        CreatedRoots(schema,owner,definition,values).SelectMany(DerivePaths).Select(path=>new RevisionChange(path.Entry.Target,0,path.Entry.Descriptor.Value)).ToArray();
    public void RegisterCreatedPaths(string schema,string owner,IReadOnlyDictionary<string,string> definition,IReadOnlyDictionary<string,JsonElement> values)
    {
        foreach(var root in CreatedRoots(schema,owner,definition,values))AddPaths(root,DerivePaths(root).ToArray());
    }
    static JsonElement RootEnvelope(Entry root,JsonElement value)=>root.RawRoot?Envelope(true,value.GetString()):value;
    JsonElement RootEnvelope(RevisionTarget root,JsonElement value)=>RootEnvelope(entries[root],value);
    // Extraction/merge copies only the selected field; not an unrelated
    // declaration. Raw JSON numbers remain JsonNode-backed exact tokens.
    static JsonElement Extract(JsonElement root,PathMember member)
    {
        if(!Local(root)||Text(root) is not { } text)return Envelope(false,null);
        var node=DecodeText(text);
        foreach(string key in member.Segments)
            if(node.ValueKind!=JsonValueKind.Object||!node.TryGetProperty(key,out node))return Envelope(false,null);
        return Envelope(true,node.GetRawText());
    }
    JsonElement Project(RevisionTarget root,Func<RevisionTarget,JsonElement> get)
    {
        var raw=get(root);
        if(!groups.TryGetValue(root,out var members))return raw;
        var value=RootEnvelope(root,raw);
        if(Text(value) is not { } text)return raw;
        JsonNode? tree=null;
        foreach(var target in members)
        {
            var member=paths[target];var leaf=get(target);
            if(JsonElement.DeepEquals(Extract(value,member),leaf))continue;
            // Membership is controlled by the root operation. A leaf cannot
            // create/delete a named path on its own.
            tree??=JsonNode.Parse(text)??throw new InvalidDataException("Missing native compound");
            var node=tree;
            foreach(string key in member.Segments[..^1])
                node=node[key]??throw new InvalidDataException("Missing stable compound ancestor");
            if(!Local(leaf))throw new InvalidDataException("Absent path differs from root structure");
            ((JsonObject)node)[member.Segments[^1]]=JsonNode.Parse(Text(leaf)!);
        }
        return tree is null?raw:entries[root].RawRoot?JsonSerializer.SerializeToElement(tree.ToJsonString()):Envelope(true,tree.ToJsonString());
    }
    internal RevisionTarget RootTarget(RevisionTarget target)=>paths.TryGetValue(target,out var path)?path.Root:target;
    internal JsonElement ProjectTransport(RevisionTarget target,Func<RevisionTarget,JsonElement> get)=>Project(target,get);
    public RevisionValue Project(RevisionTarget target,RevisionJournal journal)
    {
        var saved=journal.Get(target);
        return IsGroup(target)?new(saved.Version,Project(target,key=>journal.Get(key).Value)):saved;
    }
    public bool Available(RevisionTarget target,Func<RevisionTarget,RevisionValue> get)=>!IsPath(target)||Local(get(target).Value);
    public RevisionTarget[] Related(RevisionTarget target)=>paths.TryGetValue(target,out var member)?[member.Root]:
        groups.TryGetValue(target,out var list)?list.ToArray():[];
    public RevisionTarget[] ProjectionTargets(RevisionTarget target)=>Related(target);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue> get)
    {
        if(!Valid(target,value)||!Available(target,get))return null;
        var prior=get(target);
        if(IsPath(target))
        {
            if(!Local(value)||JsonElement.DeepEquals(prior.Value,value))return null;
            var root=paths[target].Root;
            if(!Valid(root,Project(root,key=>key==target?value:get(key).Value)))return null;
            return [new(target,prior.Version,value)];
        }
        if(!groups.TryGetValue(target,out var members))return null;
        var effective=Project(target,key=>get(key).Value);
        if(JsonElement.DeepEquals(effective,value))return null;
        var changes=new List<RevisionChange>{new(target,prior.Version,value)};
        foreach(var member in members)
        {
            var next=Extract(RootEnvelope(target,value),paths[member]);var current=get(member);
            if(!JsonElement.DeepEquals(current.Value,next))changes.Add(new(member,current.Version,next));
        }
        return changes.ToArray();
    }
    // Fixed admitted native direct scalar targets may accompany complete
    // compound-root plans. Capture this proof once from the same native
    // registry and baseline used by both server and explicit Build replay.
    readonly HashSet<RevisionTarget> mixedScalars=[];
    public bool MixedScalar(RevisionTarget target)=>mixedScalars.Contains(target);
    public void AdmitMixedScalars(IEnumerable<TargetProjectObject> objects)
    {
        foreach(var row in objects)
        {
            if(!capturedIds.Contains(row.Id)||PackPaths.Namespace(row.Id)!=registry.Project.Namespace||
                registry.Get(row.Id) is not {Kind:"object"} owner)continue;
            foreach(var field in row.Fields)
                if(field.Writable&&!field.Name.StartsWith('$')&&field.Type is "int" or "long" or "float" or "double" or "string" or "bool" or "enum" or "reference"&&
                    owner.Data.ContainsKey(field.Name)&&Find(new(row.Id,field.Name)) is null)
                    mixedScalars.Add(new(row.Id,field.Name));
        }
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(!commit.Changes.Any(change=>IsGrouped(change.Target)))return true;
        // A single root or leaf retains the existing exact plan contract.
        // Several complete native root plans may share one frame only when
        // they address different objects and are independently valid on the
        // same pre-state. Fixed native direct fields on other owners may
        // participate; arbitrary structural/positional changes cannot.
        int offset=0;var owners=new HashSet<string>(StringComparer.Ordinal);
        while(offset<commit.Changes.Length)
        {
            var first=commit.Changes[offset];
            if(!owners.Add(first.Target.ObjectId))return false;
            if(!IsGrouped(first.Target))
            {
                if(commit.WorkerOrigin is not null||!MixedScalar(first.Target)||!state.ContainsKey(first.Target))return false;
                offset++;continue;
            }
            var plan=Plan(first.Target,first.Value,key=>state[key]);
            if(plan is null||offset+plan.Length>commit.Changes.Length)return false;
            if((offset!=0||plan.Length!=commit.Changes.Length)&&
                (!IsGroup(first.Target)||Find(first.Target) is not {IsDefault:false,RawRoot:false}))return false;
            if(!plan.Zip(commit.Changes.Skip(offset).Take(plan.Length)).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
                JsonElement.DeepEquals(pair.First.Value,pair.Second.Value)))return false;
            offset+=plan.Length;
        }
        return true;
    }
    // Same root bytes may be reasserted to undo member deltas; only a
    // validated grouped root transaction may touch that root revision.
    public bool AllowGroupedTouch(RevisionCommit commit,RevisionTarget target)=>IsGroup(target)&&commit.Changes.Any(change=>change.Target==target);

    TypedDataCatalog(Registry registry)
    {this.registry=registry;ownedDefinitions=OwnedInformationCatalog.Admit(registry);targets=registry.Project.Targets.Keys.ToArray();
        capturedIds=registry.Packs.Values.SelectMany(pack=>pack.Elements.Keys.Select(name=>pack.Namespace+"::"+name)).ToHashSet(StringComparer.Ordinal);}
    static RevisionTarget Key(string owner,string field)=>new(owner,Prefix+field);
    public Entry? Find(RevisionTarget target)=>entries.GetValueOrDefault(target);
    // Schema-derived visual metadata has a finite recursion/size budget.
    // The transport and server validator remain authoritative, even for
    // recursive or exceptionally large contracts that use raw text instead.
    public sealed record VisualContract(string Kind,string Type,string Cardinality,Dictionary<string,VisualContract>? Members);
    public VisualContract? Visual(Entry entry)=>Visual(entry.Contract,null);
    VisualContract? Visual(SchemaField root,Func<string,bool>? readable)
    {
        int budget=256;
        VisualContract? Read(SchemaField field,int depth,HashSet<string> path)
        {
            if(--budget<0||depth>16||field.Kind!="general"&&readable?.Invoke(field.Type)==false)return null;
            Dictionary<string,VisualContract>? members=null;
            if(field.Kind=="compound")
            {
                if(!path.Add(field.Type))return null;
                members=new(StringComparer.Ordinal);
                foreach(var (name,member) in registry.Effective(field.Type).Fields)
                {
                    var child=Read(member,depth+1,path);
                    if(child is null)return null;
                    members.Add(name,child);
                }
                path.Remove(field.Type);
            }
            return new(field.Kind,field.Type,field.Cardinality,members);
        }
        return Read(root,0,new(StringComparer.Ordinal));
    }
    internal bool CapturedObject(string id)=>capturedIds.Contains(id)&&registry.Get(id).Kind=="object";
    public bool HasFields=>entries.Count!=0;
    public bool HasDefaults=>entries.Values.Any(entry=>entry.IsDefault);
    public IEnumerable<TargetProjectObject> DefaultObjects()=>byOwner.Where(pair=>pair.Value.Any(entry=>entry.IsDefault))
        .Select(pair=>new TargetProjectObject(pair.Key,pair.Value.Select(entry=>entry.Descriptor).ToArray()));
    // Editor defaults are *snapshots for new authored values*, not effective
    // object values. Admit only fixed local schema contracts that the other
    // structural editors cannot mutate. Do not add new reference dependencies
    // to a removable object/implementation without a shared reverse index.
    public void EnableDefaults()
    {
        if(HasDefaults)return;
        var schemas=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="schema")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"schema"))).ToArray();
        var parents=schemas.Select(schema=>schema.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        bool Pure(SchemaField field,HashSet<string> path,int depth)
        {
            if(depth>16)return false;
            if(field.Kind is "general" or "enum")return true;
            if(field.Kind!="compound"||!path.Add(field.Type))return false;
            var nested=registry.Effective(field.Type).Fields.Values.All(member=>Pure(member,path,depth+1));
            path.Remove(field.Type);return nested;
        }
        foreach(var schema in schemas.Where(schema=>PackPaths.Namespace(schema.Id)==registry.Project.Namespace&&
            schema.Parent is null&&!parents.Contains(schema.Id)&&
            (schema.Values.ContainsKey(SchemaContracts.InformationDefaultsMarker)||
                schema.Fields.Values.Any(field=>field.Cardinality=="multiple"||field.Kind!="general"))))
        {
            // Unmarked legacy records intentionally remain outside the
            // explicit native profile. Preserve them without migration.
            if(!schema.Values.ContainsKey(SchemaContracts.InformationDefaultsMarker)&&
                schema.Values.Keys.Any(key=>key.StartsWith(SchemaContracts.InformationDefaultsPrefix,StringComparison.Ordinal)))continue;
            var defaults=SchemaContracts.EditorDefaults(registry,schema.Id);
            foreach(var (name,contract) in schema.Fields)
            {
                if(!Pure(contract,new(StringComparer.Ordinal),0))continue;
                string? text=Encode(defaults.GetValueOrDefault(name));
                if(text?.Length>MaxText)continue;
                var target=new RevisionTarget(schema.Id,DefaultPrefix+name);
                var descriptor=new TargetProjectField(target.FieldId,Type,true,Envelope(text is not null,text));
                var entry=new Entry(target,name,contract,descriptor,true,null,null,true);
                entries.Add(target,entry);
                if(!byOwner.TryGetValue(schema.Id,out var list))byOwner.Add(schema.Id,list=[]);
                list.Add(entry);
            }
        }
    }
    public const string FixedTypePrefix="fixed:";
    internal static bool IsLayoutFixedType(string type)=>type=="fixed:Confectory.UIOrder::EmbeddedLayout/SourceUI"||type.StartsWith("fixed:Confectory.UIOrder::PanelLayout/",StringComparison.Ordinal)||type.StartsWith("fixed:Confectory.UIOrder::ControlLayout/",StringComparison.Ordinal);
    internal const string LayoutPanel="Confectory.UIOrder::PanelLayout",LayoutControl="Confectory.UIOrder::ControlLayout";
    // An exact registered native layout contract may be consumed by new
    // locally owned objects without granting external schema ownership.
    // Do not generalize unknown external contracts or infer a renderer ABI.
    bool LayoutSchema(Element schema)
    {
        if(!registry.Project.Dependencies.TryGetValue("Confectory.UIOrder",out var dep)||dep.Version!="0.1.0"||
            schema.Parent is not null||schema.Values.Count!=0||schema.Id is not (LayoutPanel or LayoutControl))return false;
        var expected=(schema.Id==LayoutPanel?new[]{"Id","X","Y","Width","Height","Order"}:new[]{"Id","X","Y","Width","Height","Panel","Action"})
            .ToHashSet(StringComparer.Ordinal);
        return schema.Fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(expected)&&
            schema.Fields.All(row=>row.Value.Origin==schema.Id&&row.Value.Cardinality=="single"&&
                (row.Key=="Panel"?row.Value.Kind=="reference"&&row.Value.Type==LayoutPanel:
                 row.Key=="Action"?row.Value.Kind=="function"&&row.Value.Type=="Confectory.UIOrder::Activate":
                 row.Value.Kind=="general"&&row.Value.Type=="int"));
    }
    internal string[] LayoutChoices(string field,Func<string,bool> permit)
    {
        if(field is not ("Panel" or "Action")||!registry.Elements.TryGetValue(LayoutControl,out var schema)||!LayoutSchema(schema))return [];
        var contract=schema.Fields[field];var result=new List<string>();
        foreach(var candidate in registry.Elements.Values.Where(e=>e.Kind==(field=="Panel"?"object":"implementation")&&permit(e.Id)).OrderBy(e=>e.Id,StringComparer.Ordinal))
        {
            var datum=new SchemaDatum("reference",null,candidate.Id,null,null,registry.Project.Namespace+"::__LayoutOwner",schema.Loc);
            try
            {
                if(!FunctionChoices(contract,datum,0))continue;
                _=SchemaContracts.Validate(registry,schema.Id,new Dictionary<string,SchemaDatum>{{field,datum}});
                result.Add(candidate.Id);
            }
            catch(BuildError){ }
            if(result.Count>256)throw new InvalidOperationException("Layout choice projection exceeds budget");
        }
        return result.ToArray();
    }
    public sealed record FixedSchema(string Id,Dictionary<string,SchemaField> Fields,int Consumers);
    bool WidgetButtonSchema(Element schema)=>schema.Id==WidgetLayouts.Button&&Widgets!=null&&(Widgets.HasButtons||Widgets.ButtonActions.Count>0);
    public IEnumerable<FixedSchema> FixedSchemas()
    {
        var schemas=capturedIds.Select(id=>registry.Get(id)).Where(row=>row.Kind=="schema").ToArray();
        var parents=schemas.Select(schema=>schema.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var objects=capturedIds.Select(id=>registry.Get(id)).Where(row=>row.Kind=="object").ToArray();
        bool Supported(SchemaField field, HashSet<string> path,int depth)
        {
            if(depth>16||field.Kind=="function")return false;
            if(field.Kind!="compound")return true;
            if(!path.Add(field.Type))return false;
            bool result=registry.Effective(field.Type).Fields.Values.All(child=>Supported(child,path,depth+1));
            path.Remove(field.Type);
            return result;
        }
        foreach(var schema in schemas.Where(schema=>!ownedDefinitions.PrivateType(schema.Id)&&(WidgetButtonSchema(schema)||IOSchema(schema)||LanguageSchema(schema)||DocumentSchema(schema)||DecorationSchema(schema)||SpriteSchema(schema)||LayoutSchema(schema)||PackPaths.Namespace(schema.Id)==registry.Project.Namespace&&
            schema.Parent is null&&!parents.Contains(schema.Id)&&schema.Fields.Count is >=1 and <=32&&
            // A project-local primitive target already frozen by a native
            // typed consumer can participate in the same reuse transaction.
            (immutableSchemas.Contains(schema.Id)&&schema.Values.Count==0&&schema.Fields.Values.All(ObjectCreationSpec.PropertyPrimitive)||
                schema.Values.ContainsKey(SchemaContracts.InformationDefaultsMarker)||
                schema.Fields.Values.Any(field=>field.Cardinality=="multiple"||field.Kind!="general")))))
        {
            if(!LayoutSchema(schema)&&!WidgetButtonSchema(schema)&&!schema.Fields.Values.All(field=>Supported(field,new(StringComparer.Ordinal),0)))continue;
            yield return new(schema.Id,schema.Fields,objects.Count(row=>row.Uses.Any(use=>use.Kind=="schema"&&use.Id==schema.Id)));
        }
    }
    public static string FixedType(string schema,string field)=>FixedTypePrefix+schema+"/"+field;
    public static bool IsFixedType(string type)=>type.StartsWith(FixedTypePrefix,StringComparison.Ordinal);
    public static bool FixedShape(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=MaxText};
    public bool ValidFixed(string type,string owner,JsonElement value)
    {
        if(!IsFixedType(type)||!FixedShape(value))return false;
        var parts=type[FixedTypePrefix.Length..].Split('/');
        if(parts.Length!=2)return false;
        try
        {
            var schema=registry.Get(parts[0],"schema");
            if(ownedDefinitions.PrivateType(schema.Id)||PackPaths.Namespace(schema.Id)!=registry.Project.Namespace&&!LayoutSchema(schema)&&!WidgetButtonSchema(schema)&&
                !(schema.Id==WidgetLayouts.Embed&&parts[1]=="SourceUI"&&DecorationSchema(schema))||!schema.Fields.TryGetValue(parts[1],out var contract))return false;
            var datum=SchemaContracts.FromTransport(DecodeText(value.GetString()!),owner);
            if(!FunctionChoices(contract,datum,0))return false;
            // A confirmed canvas created in this journal has no imported registry entry.
            if(schema.Id==WidgetLayouts.Button&&parts[1]=="Panel"&&datum.Kind=="reference"&&
                datum.Reference is {} panel&&Widgets!.CreatedParent(owner,panel))return true;
            if(schema.Id==WidgetLayouts.Embed&&datum.Kind=="reference"&&datum.Reference is {} source&&
                Widgets?.GameDocument(owner,source)==true)return true;
            _=SchemaContracts.Validate(registry,schema.Id,new Dictionary<string,SchemaDatum>{{parts[1],datum}});
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
    }
    public string? DefaultText(string schema,string field,Func<RevisionTarget,RevisionValue?> get)
    {
        var target=new RevisionTarget(schema,DefaultPrefix+field);
        if(!entries.ContainsKey(target))return null;
        var value=get(target)?.Value??entries[target].Descriptor.Value;
        return Local(value)?Text(value):null;
    }
    public static JsonElement NativeText(JsonElement value)=>FixedShape(value)?
        DecodeText(value.GetString()!):throw new InvalidDataException("Invalid native typed data transport");
    public static JsonElement FixedNative(string type,JsonElement value)=>IsFixedType(type)?
        NativeText(value):throw new InvalidDataException("Invalid fixed typed data transport");
    public TargetProjectField[] Fields(string id)=>byOwner.TryGetValue(id,out var rows)?rows.Select(row=>row.Descriptor).ToArray():[];
    public static JsonElement Envelope(bool local,string? text)=>JsonSerializer.SerializeToElement(new {local,text});
    public static bool Shape(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==2&&
        value.TryGetProperty("local",out var local)&&local.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        value.TryGetProperty("text",out var text)&&(text.ValueKind==JsonValueKind.Null||text.ValueKind==JsonValueKind.String&&text.GetString()!.Length<=MaxText);
    public static bool Local(JsonElement value)=>value.GetProperty("local").GetBoolean();
    public static string? Text(JsonElement value)=>value.GetProperty("text").GetString();
    public static string? Encode(SchemaDatum? datum)
    {
        if(datum is null)return null;
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))Write(writer,datum);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
    static void Write(Utf8JsonWriter writer,SchemaDatum datum)
    {
        switch(datum.Kind)
        {
            case "general":datum.Scalar!.Value.WriteTo(writer);break;
            case "reference":writer.WriteStartObject();writer.WriteString("$ref",datum.Reference);writer.WriteEndObject();break;
            case "multiple":
                writer.WriteStartArray();foreach(var item in datum.Items!)Write(writer,item);writer.WriteEndArray();break;
            case "compound":
                writer.WriteStartObject();foreach(var pair in datum.Members!){writer.WritePropertyName(pair.Key);Write(writer,pair.Value);}writer.WriteEndObject();break;
            default:throw new InvalidDataException("Unsupported native datum");
        }
    }
    static JsonElement DecodeText(string text)
    {
        using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=64});
        return parsed.RootElement.Clone();
    }
    public static JsonElement? EffectiveNative(JsonElement envelope)=>Text(envelope) is { } text?DecodeText(text):null;
    public JsonElement? Previous(RevisionTarget target)=>previous.TryGetValue(target,out var value)?value:null;
    public void ObserveApplied(RevisionCommit commit)
    {
        Links.Apply(commit,this);
        Widgets?.ObserveNames(commit);
        JsonElement Current(RevisionTarget key)=>latest.TryGetValue(key,out var value)?value:entries[key].Descriptor.Value;
        var changedRoots=commit.Changes.Where(change=>change.BaseVersion>0).Select(change=>paths.TryGetValue(change.Target,out var path)?path.Root:change.Target)
            .Where(IsGroup).Distinct().ToArray();
        foreach(var root in changedRoots)previous[root]=Project(root,Current);
        foreach(var change in commit.Changes)
            if(entries.TryGetValue(change.Target,out var entry))
            {
                if(change.BaseVersion>0&&!IsGroup(change.Target))previous[change.Target]=Current(change.Target);
                latest[change.Target]=change.Value.Clone();
                IndexMember(change.Target,change.Value);
                IndexList(entry,change.Value,commit.Revision);
            }
    }
    public static JsonElement? Native(JsonElement envelope)
    {
        if(!Shape(envelope))throw new InvalidDataException("Invalid confirmed typed field envelope");
        return Local(envelope)?DecodeText(Text(envelope)??throw new InvalidDataException("Explicit local value required")):null;
    }
    public static TypedDataCatalog? Admit(ReconstructionInputs inputs)
    {
        if(!ObjectCreationSpec.Integrated(inputs.Selection?.ObjectSchema))return null;
        var registry=CapturedRegistry(inputs);
        return Admit(inputs,registry);
    }
    internal static Registry CapturedRegistry(ReconstructionInputs inputs)
    {
        // Admission/replay only. The typed data and inherited menu projections
        // each get a private effective cache over exactly the captured bytes.
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-typed-catalog-"+Guid.NewGuid().ToString("N"));
        var statistics=new BuildStatistics();
        return new Registry(Path.Combine(root,inputs.Selection!.Project),Documents.ForCapturedTree(statistics,root,inputs.Files),statistics);
    }
    static TypedDataCatalog Admit(ReconstructionInputs inputs,Registry registry)
    {
        var result=new TypedDataCatalog(registry);
        result.IndexWidgets();
        if(inputs.Selection?.ManagedAuthoring==true)result.managedSyntheticOwners=ManagedDeclarationNames.Admit(inputs).Owners().ToHashSet(StringComparer.Ordinal);
        if(inputs.Selection?.ManagedAuthoring==true)
        {
            var declarations=result.capturedIds.Select(id=>registry.Get(id)).ToDictionary(row=>row.Id,StringComparer.Ordinal);
            var eligible=declarations.Values.Where(row=>result.managedSyntheticOwners.Contains(PackPaths.Namespace(row.Id)))
                .Select(candidate=>(candidate,module:NativeScopedMethodImports.Module(candidate,declarations))).Where(row=>row.module is not null).ToArray();
            if(eligible.Length!=0)
            {
                var admitted=inputs.CatalogManifests().SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator)))
                    .ToDictionary(row=>row.Id,StringComparer.Ordinal);
                foreach(var (candidate,module) in eligible)
                {
                    var contracts=candidate.Imports.Values.Select(import=>import.Id).Distinct(StringComparer.Ordinal).ToDictionary(id=>id,
                        id=>LegacyRead.Decode(inputs.Files[admitted[id].Loc.File]),StringComparer.Ordinal);
                    result.capturedMethodImports.Add(candidate.Id,new(module!.Id,new(candidate.Imports,StringComparer.Ordinal),contracts));
                }
            }
        }
        if(inputs.Selection?.ManagedAuthoring==true)
            foreach(var item in inputs.EditableBlueprints().Where(row=>row.Blueprint.ScopedNativeProof))
            {
                var graph=item.Blueprint;var feature=new Parser(graph.FeatureSource,"<scoped-donor>").ParseElement();
                if(result.managedSyntheticOwners.Contains(PackPaths.Namespace(graph.Implementation))&&feature.Signature is { } signature)
                    result.capturedGraphDonors.Add(graph.Implementation+"|"+graph.BodyTarget,new(feature.Id,signature,graph.Implementation,graph,item.Path));
            }
        var objects=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="object")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"object"))).ToArray();
        var parents=objects.Select(element=>element.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach(var owner in objects)
        {
            // Parent/ancestor values and effective contracts are immutable in
            // this slice: only a local leaf can acquire a direct override.
            bool ownedLeaf=PackPaths.Namespace(owner.Id)==registry.Project.Namespace&&!parents.Contains(owner.Id);
            if(owner.Parent is null)
            {
                // For a direct object, the exact applied schema contracts
                // can prove it has no new typed targets without cloning an
                // unrelated effective object. The approved native load has
                // already checked all original declarations and data.
                bool potential=owner.Uses.Where(edge=>edge.Kind=="schema")
                    .SelectMany(edge=>registry.Effective(registry.Get(edge.Id,"schema",edge.Origin??owner.Id,edge.Loc).Id).Fields)
                    .Any(pair=>pair.Value.Cardinality=="multiple"||pair.Value.Kind=="compound"||
                        ownedLeaf&&!owner.Data.ContainsKey(pair.Key));
                if(!potential)continue;
            }
            var effective=registry.Effective(owner.Id);
            var fields=SchemaContracts.Fields(registry,owner.Id);
            var prior=owner.Parent is null?null:registry.Effective(owner.Parent);
            foreach(var (name,contract) in fields)
            {
                effective.Data.TryGetValue(name,out var datum);
                bool complex=contract.Cardinality=="multiple"||contract.Kind=="compound";
                bool overlay=complex||ownedLeaf&&(owner.Parent is not null||datum is null);
                if(!overlay)continue;
                bool local=owner.Data.ContainsKey(name);
                var fallback=prior is null?null:prior.Data.GetValueOrDefault(name);
                string? text=Encode(datum),fallbackText=Encode(fallback);
                if(text?.Length>MaxText||fallbackText?.Length>MaxText)continue;
                bool canInherit=(owner.Parent is not null&&fallback is not null)||!local;
                var target=Key(owner.Id,name);
                var descriptor=new TargetProjectField(target.FieldId,Type,ownedLeaf,Envelope(local,text));
                var entry=new Entry(target,name,contract,descriptor,canInherit,fallbackText,fallback?.Origin);
                result.entries.Add(target,entry);
                result.IndexList(entry,descriptor.Value,0);
                if(!result.byOwner.TryGetValue(owner.Id,out var list))result.byOwner.Add(owner.Id,list=[]);
                list.Add(entry);
            }
        }
        return result;
    }
    // Check only the selected immutable field contract and proposed values.
    // SchemaContracts owns type/cardinality/dependency/reference semantics;
    // explicit function reference edits keep the existing context-free guard.
    public bool ValidOptional(SchemaField contract,string field,string owner,JsonElement envelope)
    {
        if(!Shape(envelope)||!Local(envelope)||Text(envelope) is not { } text||contract.Kind!="general"||contract.Cardinality!="single")return false;
        try
        {
            var datum=SchemaContracts.FromTransport(DecodeText(text),owner);
            _=SchemaContracts.Validate(registry,contract.Origin,new Dictionary<string,SchemaDatum>{{field,datum}});
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
    }
    public bool Valid(RevisionTarget target,JsonElement value)
    {
        if(!entries.TryGetValue(target,out var entry)||!entry.Descriptor.Writable)return false;
        if(entry.RawRoot)
            return IsFixedType(entry.Descriptor.Type)?ValidFixed(entry.Descriptor.Type,target.ObjectId,value):
                ValidAuthored(entry.Contract.Origin,entry.Field,entry.Descriptor.Type,target.ObjectId,value);
        if(!Shape(value))return false;
        if(!Local(value))return (entry.CanInherit||IsPath(target))&&Text(value)==entry.Fallback;
        if(Text(value) is not { } text)return false;
        try
        {
            var datum=SchemaContracts.FromTransport(DecodeText(text),target.ObjectId);
            if(!FunctionChoices(entry.Contract,datum,0))return false;
            _=SchemaContracts.Validate(registry,entry.Contract.Origin,new Dictionary<string,SchemaDatum>(StringComparer.Ordinal){{entry.Field,datum}});
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
    }
    bool FunctionChoices(SchemaField contract,SchemaDatum datum,int depth)
    {
        if(datum.Reference is {} reference&&Widgets?.Removed(reference)==true)return false;
        if(depth>64)return false;
        if(contract.Cardinality=="multiple")
            return datum.Kind=="multiple"&&datum.Items!.All(item=>FunctionChoices(contract with{Cardinality="single"},item,depth+1));
        if(contract.Kind=="function")
        {
            if(datum.Kind!="reference"||privateSlotProviders.Contains(datum.Reference!))return false;
            var provider=registry.Get(datum.Reference!,"implementation",datum.Origin,datum.Loc);
            return provider.Parent is null&&provider.Imports.Count==0&&provider.Function==contract.Type&&
                targets.All(target=>provider.Bodies.ContainsKey(target)||provider.Bodies.ContainsKey("common"));
        }
        if(contract.Kind=="compound")
        {
            if(datum.Kind!="compound")return false;
            var members=registry.Effective(contract.Type).Fields;
            return datum.Members!.All(pair=>members.TryGetValue(pair.Key,out var field)&&FunctionChoices(field,pair.Value,depth+1));
        }
        return true;
    }
    public void VerifyProjection(IEnumerable<TargetProjectObject> objects)
    {
        var projected=objects.SelectMany(item=>item.Fields.Where(field=>field.Type==Type||field.Name.StartsWith(Prefix,StringComparison.Ordinal)||field.Name.StartsWith(DefaultPrefix,StringComparison.Ordinal)||field.Name.StartsWith(PathPrefix,StringComparison.Ordinal))
            .Select(field=>(Target:new RevisionTarget(item.Id,field.Name),Field:field))).ToDictionary(row=>row.Target,row=>row.Field);
        if(projected.Count!=entries.Count||entries.Any(row=>!projected.TryGetValue(row.Key,out var field)||
            field.Type!=Type||field.Writable!=row.Value.Descriptor.Writable||!JsonElement.DeepEquals(field.Value,row.Value.Descriptor.Value)||
            field.ReferenceKind is not null||field.ReferenceSchema is not null||field.EnumId is not null))
            throw new InvalidDataException("Captured typed data projection differs");
    }
    public RevisionValue EffectiveProjection(RevisionTarget target,TargetProjectField field,RevisionJournal journal,RevisionValue prior)
    {
        if(!entries.TryGetValue(Key(target.ObjectId,target.FieldId),out var entry)||!entry.Descriptor.Writable||
            !journal.Contains(entry.Target)||field.Writable||field.Type==Type)return prior;
        return EffectiveProjection(entry,field,journal.Get(entry.Target),prior);
    }
    public static RevisionValue EffectiveProjection(Entry entry,TargetProjectField field,RevisionValue value,RevisionValue prior)
    {
        if(Text(value.Value) is not { } text)return prior;
        var native=DecodeText(text);
        return new(value.Version,WideNumeric.Type(field.Type)?WideNumeric.Transport(field.Type,native)??prior.Value:native);
    }
}
