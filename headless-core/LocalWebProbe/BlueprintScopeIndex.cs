using Confectory.Core;
using System.Collections;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Registered implementation identity is the namespace of every graph
// target. Newly created scopes are admitted by their exact creation
// receipt, then installed only by the journal's post-apply callback.
internal sealed partial class BlueprintScopeIndex
{
    internal sealed record Scope(RevisionTarget ViewTarget,OverlayCompound? Compound,ObservedBlueprint? Observed,
        string? Path,CompoundTargets Relations,BlueprintInsertion? Insertion,bool Created=false,BlueprintRouteEditor? Routes=null,bool ReadOnlyTopology=false,long PropertyContractVersion=0)
    {
        public string Id=>ViewTarget.ObjectId;
        public JsonObject View(RevisionJournal journal)
        {
            bool present=Compound is null||journal.Get(ViewTarget).Value.GetBoolean();
            return Insertion?.Relocation.Active==true?Insertion.View(present,journal):Routes?.View()??Insertion?.View(present,journal)??(Compound is null?ObservedBlueprint.ParseObject(Observed!.GraphBytes):Compound.View(present));
        }
        public long Revision(RevisionJournal journal)=>checked(journal.Get(ViewTarget).Version+(Insertion?.StructuralRevision(journal)??0)+(Routes?.Revision(journal)??0)+PropertyContractVersion);
        public bool Structural=>Insertion?.PrivateStructure==true||!ReadOnlyTopology&&(Compound is not null||Insertion is not null||Routes is not null);
    }
    internal readonly NodeReviewContracts NodeReviews;
    readonly Dictionary<string,Scope> scopes;
    public TargetGraphSpec TargetGraphs{get;}
    public CapturedInformationReturns CapturedReturns{get;}
    readonly CapturedRootAsync[] rootAsyncBindings;
    public IEnumerable<CapturedRootAsync> RootAsync=>rootAsyncBindings;
    public string? RootDefinition(string id)=>RootAsync.SingleOrDefault(root=>root.Feature==id)?.Current;
    public CapturedInformationReturns.Header[] RootHeaders()=>RootAsync.Select(root=>root.Header()).OfType<CapturedInformationReturns.Header>().ToArray();
    public RevisionTarget[] RootAffected(RevisionTarget target)=>RootAsync.SingleOrDefault(root=>root.Target==target) is { } root?root.Affected:[];
    (Guid Commit,TargetGraphSpec.Entry Entry)? pendingTargetGraph;
    readonly FunctionCreation? functions;
    readonly Dictionary<string,string> callContracts;
    readonly NativeCallScopes callScopes;
    readonly NominalTypeCatalog? nominal;
    readonly ClosedContractProof closure;
    // Native property descriptors are admitted at exact declaration revision.
    // Until graph+descriptor migration is implemented, reject changes to
    // their contract dependency identities; plain declaration values and
    // presentation metadata do not participate in RuntimeObjectContracts.
    readonly HashSet<string> propertyDependencies=new(StringComparer.Ordinal);
    readonly HashSet<RevisionTarget> propertyData=[];
    readonly ObjectCreationSpec? creation;
    readonly PropertySchemaMigration? propertyMigration;
    (Guid Commit,PropertySchemaMigration.Edit Edit,Dictionary<string,Scope> Scopes)? preparedProperty;
    public string[] LastPropertyScopes{get;private set;}=[];
    string? PropertySchema(RevisionTarget target)=>creation?.MarkerName(target) is { } key&&creation.IsEvolution(key)&&propertyDependencies.Contains(creation.SchemaFor(key))?creation.SchemaFor(key):null;
    public bool IsPropertyMigration(RevisionTarget target)
    {
        if(PropertySchema(target) is not { } schema||creation!.MarkerName(target) is not { } key||!creation.IsField(key)||
            propertyMigration?.Graphs(schema) is not {Length:>0} graphs||graphs.Any(id=>scopes[id].Insertion?.Relocation.Active==true))return false;
        if(!creation.IsRemove(key)&&!creation.IsRename(key))return true;
        string field=creation.IsRename(key)?key.Split(':')[2]:key.Split(':')[^1];
        if(!propertyMigration.PrimitiveField(schema,field)||graphs.Any(id=>scopes[id].Routes!.RetainsPropertyField(schema,field)))return false;
        if(creation.IsRename(key))return true;
        return graphs.All(id=>!BlueprintTree.Nodes(scopes[id].Routes!.View()).Any(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())&&
            entry.Node["field"]?.ToString()==field&&scopes[id].Observed!.NativePropertyContracts?[entry.Node["propertyOwner"]!.ToString()]?["fields"] is JsonArray rows&&
            rows.Any(row=>row?["name"]?.ToString()==field&&row?["origin"]?.ToString()==schema)));
    }
    Func<RevisionTarget,bool>? presentationTarget;
    public void AttachPresentation(Func<RevisionTarget,bool> predicate)=>presentationTarget=predicate;
    // Restorable cells retain their nominal selection. Preserve the original
    // identity during schema edits, but leave actual object data writable.
    readonly HashSet<string> retainedLiveContracts=new(StringComparer.Ordinal);
    public bool PropertyChangeAllowed(RevisionTarget target)
    {
        if(retainedLiveContracts.Contains(target.ObjectId)&&
           (target.FieldId is SemanticDeclarationCreation.Presence or SemanticDeclarationCreation.Parent or
            ContractAuthoring.Fields or SchemaParentCatalog.Field||
            SemanticDeclarationCreation.IsRelation(target)&&SemanticDeclarationCreation.RelationKind(target)=="use"&&
            retainedLiveContracts.Contains(SemanticDeclarationCreation.RelationDestination(target))))return false;
        if(presentationTarget?.Invoke(target)==true)return true;
        if(PropertySchema(target) is not null)return IsPropertyMigration(target);
        // A new local pair uses the leaf as a negotiation address only.
        // Its two new IDs and field deltas still undergo normal validation.
        // Never exempt reuse, evolution or changes to the imported leaf.
        if(creation is {Pair:true}&&creation.MarkerName(target) is {} pair&&
            !creation.IsEvolution(pair)&&!pair.Contains('/'))return true;
        return propertyDependencies.Count==0||
            (target.FieldId is not (ProjectConfiguration.Field or ProjectConfiguration.ImportField)&&
            (!propertyDependencies.Contains(target.ObjectId)||propertyData.Contains(target)||
                target.FieldId is SemanticDeclarationCreation.Description or SemanticDeclarationCreation.Group or SemanticDeclarationCreation.Folder));
    }
    public RevisionTarget[] PropertyAffected(RevisionTarget target)=>IsPropertyMigration(target)&&PropertySchema(target) is { } schema?
        propertyMigration!.Graphs(schema).SelectMany(id=>new[]{scopes[id].ViewTarget}.Concat(scopes[id].Routes!.PropertyRevisionTargets()))
            .Distinct().ToArray():[];
    public bool CanPrepareProperty(RevisionCommit commit)
    {
        bool valid=PrepareProperty(commit);preparedProperty=null;return valid;
    }
    bool PrepareProperty(RevisionCommit commit)
    {
        if(commit.WorkerOrigin is not null||PropertySchema(commit.Changes[0].Target) is not { } schema||!IsPropertyMigration(commit.Changes[0].Target)||
            propertyMigration!.Prepare(creation!,commit,schema) is not { } edit)return false;
        try
        {
            var updated=new Dictionary<string,Scope>(StringComparer.Ordinal);
            foreach(string id in propertyMigration.Graphs(schema))
            {
                var scope=scopes[id];var observed=scope.Observed!;
                if(scope.Insertion?.Relocation.Active==true||PropertySchemaMigration.Project(observed,scope.Routes!.View(),edit) is not { } projection)return false;
                var next=observed with{NativePropertyContracts=projection.Contracts};
                // Existing graph field hashes and code-node definition
                // stamps must still lower with the exact new descriptor.
                _=next.Lower(projection.Graph);
                if(scope.Routes!.RebindPropertyContracts(next,projection.Graph) is not { } routes)return false;
                // The previous sequence planner captured the old field stamps.
                // Recreate it only from the newly verified projection. There
                // is no active history here and the journal retains versions.
                var insertion=scope.Insertion;
                if(insertion?.Relocation.SequencesOnly==true){
                    var refreshed=BlueprintInsertion.AdmitSequences(
                        next with{GraphBytes=JsonSerializer.SerializeToUtf8Bytes(projection.Graph)},scope.Path!);
                    refreshed?.Relocation.InheritPresentation(insertion.Relocation);
                    insertion=refreshed;
                }
                updated.Add(id,scope with{Observed=next,Routes=routes,Insertion=insertion,PropertyContractVersion=checked(scope.PropertyContractVersion+1)});
            }
            preparedProperty=(commit.Id,edit,updated);
            return updated.Count!=0;
        }
        catch(Exception error)when(error is BuildError or IOException or InvalidOperationException or ArgumentException or JsonException){return false;}
    }
    readonly Dictionary<string,HashSet<RevisionTarget>> callSites=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> callsByScope=new(StringComparer.Ordinal);
    public string[] LinkedInScopes(IEnumerable<string> ids)=>ids.SelectMany(id=>callsByScope.TryGetValue(id,out var calls)?calls:Enumerable.Empty<string>())
        .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    sealed record ReturnDelta(RevisionTarget Target,long Version,JsonElement Before,JsonElement After);
    sealed record ReturnInverse(ReturnDelta Body,ReturnDelta[] Bindings,RevisionTarget[] Sites,long[] SiteVersions);
    (Guid Commit,string Function,JsonElement Previous,Dictionary<string,BlueprintInsertion.CallMigration> Plans,ReturnInverse? Return)? preparedMigration;
    readonly Dictionary<string,ReturnInverse> previousReturns=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,Dictionary<string,JsonElement>> returnInverseBindings=new();
    readonly Dictionary<string,JsonElement> previousReorders=new(StringComparer.Ordinal);
    readonly Dictionary<string,Dictionary<RevisionTarget,BlueprintInsertion.Binding>> previousRemoved=new(StringComparer.Ordinal);
    public object MigrationSites(string id)=>callSites.TryGetValue(id,out var sites)?sites.OrderBy(site=>site.ObjectId,StringComparer.Ordinal).ThenBy(site=>site.FieldId,StringComparer.Ordinal).Select(site=>new{objectId=site.ObjectId,fieldId=site.FieldId}).ToArray():Array.Empty<object>();
    public JsonElement? PreviousReorder(string id)=>previousReorders.TryGetValue(id,out var prior)?prior:null;
    public object WrapperSites(string id)=>callSites.TryGetValue(id,out var sites)?
        sites.OrderBy(site=>site.ObjectId,StringComparer.Ordinal).ThenBy(site=>site.FieldId,StringComparer.Ordinal)
            .Where(site=>Find(site)?.Call?["postCall"] is JsonObject)
            .Select(site=>new{objectId=site.ObjectId,fieldId=site.FieldId,source=Find(site)!.Call!["postCall"]!["source"]!.ToString(),
                helpers=Find(site)!.Call!["postCall"]!["helpers"]?.ToString()??""}).ToArray():Array.Empty<object>();

    // Read-only metadata to let a user explicitly choose the old return's
    // continuation. No proposed values or inferred correspondences.
    public object ReturnConsumers(string id,RevisionJournal journal)
    {
        if(!callSites.TryGetValue(id,out var sites)||Signature(id) is not { } signature)return Array.Empty<object>();
        var choices=signature.Args.Where(arg=>arg.IsOut&&arg.Type==signature.Return).Select(arg=>arg.Name).ToArray();
        if(choices.Length==0)return Array.Empty<object>();
        return sites.OrderBy(site=>site.ObjectId,StringComparer.Ordinal).ThenBy(site=>site.FieldId,StringComparer.Ordinal)
            .SelectMany(site=>Insertion(site)!.ReturnConsumers(site,key=>journal.Contains(key)?journal.Get(key):null)
                .Select(binding=>new{objectId=binding.Target.ObjectId,fieldId=binding.Target.FieldId,name=binding.Name,type=binding.ValueType,outputs=choices})).ToArray();
    }
    // Per-field journal shape exception solely for an exact recorded
    // inverse. Live single-field editing still uses the normal typed
    // binding validator; the enclosing native migration must additionally
    // reproduce the complete receipt and lower the candidate graph.
    public bool JournalReturnInverseBinding(RevisionTarget target,JsonElement value)=>
        Insertion(target)?.FindBinding(target) is not null&&returnInverseBindings.TryGetValue(target,out var inverses)&&
        inverses.Values.Any(before=>JsonElement.DeepEquals(before,value));

    public bool ClosedMigration=>closure.Enabled;
    public string[] LinkedFunctions()=>callSites.Keys.Order(StringComparer.Ordinal).ToArray();
    readonly HashSet<string> files=new(StringComparer.OrdinalIgnoreCase),directories=new(StringComparer.OrdinalIgnoreCase);
    (Guid Commit,Scope Scope)? pending;
    (Guid Commit,Scope[] Scopes,NativeProviderGraphCopy.Snapshot[] Snapshots)? pendingCopy;
    public BlueprintScopeIndex(TargetProjectBaseline baseline,IEnumerable<RevisionTarget> targets,FunctionCreation? functions=null,ObjectCreationSpec? creation=null)
    {
        this.functions=functions;this.creation=creation;closure=new(baseline.Reconstruction);
        functions?.AttachPrivateTopology(this);
        TargetGraphs=new(baseline.Reconstruction,functions);
        nominal=baseline.Reconstruction?.Selection is not null?baseline.Reconstruction.NominalTypes():null;
        CapturedReturns=CapturedInformationReturns.Admit(baseline.Reconstruction,nominal);
        callContracts=baseline.Reconstruction?.CallContracts(projectInheritance:true)??new(StringComparer.Ordinal);
        callScopes=new(baseline.Reconstruction);
        foreach(string path in baseline.Reconstruction?.Files.Keys.AsEnumerable()??[])Reserve(path);
        var byObject=targets.ToLookup(target=>target.ObjectId,StringComparer.Ordinal);
        var managed=ManagedPackScope.Admit(baseline.Reconstruction);
        NodeReviews=new(this);
        scopes=baseline.Graphs().Select(row=>
        {
            var compound=row.Compound.Imported is { } observation?row.Compound with {Imported=observation with {CallContracts=callScopes.View(observation.Implementation,callContracts,nominal),LiveReader=nominal?.LiveReader(observation.Implementation),LiveSetter=nominal?.LiveSetter(observation.Implementation)}}:row.Compound;
            bool readOnly=compound.Imported?.ScopedNativeProof==true||managed?.Owns(compound.ObjectId)==true&&baseline.Reconstruction?.Selection?.ManagedTopology!=true||compound.Imported?.IsPropertyGraph==true&&
                baseline.Reconstruction?.CatalogManifests().First().Manifest.Namespace!=PackPaths.Namespace(compound.ObjectId);
            return new Scope(new(compound.ObjectId,compound.TargetCell),compound.Plain?null:compound,compound.Imported,row.Path,
                new CompoundTargets(compound.Plain||readOnly?null:compound,byObject[compound.ObjectId]),
                readOnly?null:compound.Plain?(compound.Imported!.SerialEditable()?BlueprintInsertion.AdmitPlain(compound.Imported,row.Path!,Reserved,nominal):BlueprintInsertion.AdmitSequences(compound.Imported,row.Path!)):
                    BlueprintInsertion.Admit(compound,baseline.Reconstruction,row.Path),Routes:!readOnly&&compound.Plain?BlueprintRouteEditor.Admit(compound.Imported!,graphPath:row.Path,reserved:Reserved,rootAsync:(CapturedRootAsync.Admit(baseline.Reconstruction,compound.Imported!,closure)??CapturedRootAsync.AdmitPublic(baseline.Reconstruction,compound.Imported!))):null,ReadOnlyTopology:readOnly);
        })
            .ToDictionary(row=>row.Id,StringComparer.Ordinal);
        foreach(var admitted in scopes.Values)AdmitDocument(admitted,byObject);
        rootAsyncBindings=scopes.Values.Select(scope=>scope.Routes?.RootAsync).OfType<CapturedRootAsync>().ToArray();
        foreach(var scope in scopes.Values)
        {
            if(scope.Observed?.NativePropertyContracts is not { } property)continue;
            foreach(var imported in scope.Observed.NativePropertyImports!.Keys)propertyDependencies.Add(imported);
            foreach(var (_,contract) in property)
            {
                foreach(var dependency in contract!["dependencies"]!.AsArray())propertyDependencies.Add(dependency!.GetValue<string>());
                foreach(var owner in contract["lineage"]!.AsArray())
                {
                    string id=owner!.GetValue<string>();propertyDependencies.Add(id);
                    foreach(var field in contract["fields"]!.AsArray().Where(row=>row is not null&&ObservedBlueprint.SupportedPropertyField(row)))
                    {
                        string name=field!["name"]!.GetValue<string>();
                        propertyData.Add(new(id,name));
                        // Exact admitted declaration-data targets only.
                        // Native typed root/member validators still own
                        // individual values and grouped path consistency.
                        foreach(var key in byObject[id].Where(key=>key.FieldId==TypedDataCatalog.Prefix+name||
                            key.FieldId.StartsWith(TypedDataCatalog.PathPrefix+name+"/",StringComparison.Ordinal)))
                            propertyData.Add(key);
                    }
                }
            }
        }
        propertyMigration=PropertySchemaMigration.Admit(baseline.Reconstruction,creation,scopes.Values,baseline.Objects);
        foreach(var scope in scopes.Values)
            foreach(var slot in scope.Insertion?.Slots(scope.Id)??[])
            {
                if(Reserved(slot.Path))throw new InvalidDataException("Blueprint insertion paths collide");
                Reserve(slot.Path);
            }
    }
    void Reserve(string path)
    {
        files.Add(path);
        for(int index=path.LastIndexOf('/');index>=0;index=path.LastIndexOf('/',index-1))
        {
            directories.Add(path[..index]);if(index==0)break;
        }
    }
    bool Reserved(string path)
    {
        if(files.Contains(path)||directories.Contains(path))return true;
        for(int index=path.LastIndexOf('/');index>=0;index=path.LastIndexOf('/',index-1))
        {
            if(files.Contains(path[..index]))return true;
            if(index==0)break;
        }
        return false;
    }
    public IEnumerable<Scope> Scopes=>scopes.Values;
    public Scope? FindScope(string id)=>scopes.GetValueOrDefault(id);
    public BlueprintInsertion? Insertion(RevisionTarget target)=>FindScope(target.ObjectId)?.Insertion;
    public bool CompoundAvailable(RevisionTarget target,Func<RevisionTarget,RevisionValue> get)=>
        FindScope(target.ObjectId)?.Relations.Available(target,get)??true;
    bool SequenceCompatible(RevisionTarget target)
    {
        if(FindScope(target.ObjectId) is not {Insertion.Relocation.SequencesOnly:true,Routes:{} routes} s)return true;
        if(target==s.Insertion.Relocation.Target)return s.Insertion.MatchesBase(routes.View());
        return !s.Insertion.Relocation.Active||target.FieldId.StartsWith("node:",StringComparison.Ordinal)||presentationTarget?.Invoke(target)==true;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>SequenceCompatible(target)&&!DocumentBlocked(target)&&(Document(target) is null||Insertion(target)?.Relocation.Active==false)&&(!CapturedReturns.IsMarker(target)||CapturedReturns.Available(target))&&TargetGraphs.MayWrite(target)&&
        (!TargetGraphs.Marker(target)||TargetGraphs.Eligible(target,key=>journal.Contains(key)?journal.Get(key):null))&&(Insertion(target)?.Available(target,journal)??true)&&(FindScope(target.ObjectId)?.Routes?.Available(target)??true);
    public bool MixedTopologyBlocked(RevisionTarget target)=>
        Insertion(target) is {Relocation.Active:true} insertion&&insertion.RelocationStructural(target)||
        FindScope(target.ObjectId)?.Routes is {TransferActive:true} editor&&!editor.Available(target);
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,RevisionJournal journal)
    {
        var scope=FindScope(target.ObjectId);
        if(Document(target) is { } group)return group.Sites.Select(site=>site.Source).ToArray();
        if(scope?.Insertion is { } insertion&&target==insertion.Relocation.Target)return insertion.RelocationDependencies(journal);
        return scope is null?[]:scope.Relations.Related(target).Concat(scope.Insertion?.Related(target,journal.Contains)??[]).Concat(scope.Routes?.Related(target)??[]).ToArray();
    }
    public string? ReorderBlocker(RevisionTarget target)
    {
        if(closure.Blocker(target.ObjectId) is { } proof)return proof;
        if(functions?.IsReorder(target)!=true||!callSites.TryGetValue(target.ObjectId,out var sites)||sites.Count==0)
            return "No eligible tracked native call sites; edit the unconnected contract instead";
        if(sites.Any(site=>functions?.PrivateSlots?.IsActive(site.ObjectId)==false))
            return "Restore the copied private slot before migrating its tracked call";
        if(Signature(target.ObjectId) is null)return "No confirmed function signature";
        return null;
    }
    public bool CanReorder(RevisionTarget target)=>ReorderBlocker(target) is null;
    public RevisionTarget[] ReorderAffected(RevisionTarget target)
    {
        if(!CanReorder(target))return [];
        return [new(target.ObjectId,"$contract"),functions!.BodyOf(target.ObjectId),new(target.ObjectId,FunctionCreation.ContractEdit),
            ..callSites[target.ObjectId].OrderBy(key=>key.ObjectId,StringComparer.Ordinal).ThenBy(key=>key.FieldId,StringComparer.Ordinal)
                .SelectMany(key=>Insertion(key)!.MigrationDependencies(key)).Concat(previousRemoved.GetValueOrDefault(target.ObjectId)?.Values.SelectMany(binding=>Insertion(binding.Owner!.Target)!.MigrationBindingDependencies(binding))??Enumerable.Empty<RevisionTarget>())
                .Concat(previousReturns.TryGetValue(target.ObjectId,out var returned)?returned.Bindings.Select(binding=>binding.Target):[]).Distinct()];
    }
    FunctionSignature? Signature(string id)=>callContracts.TryGetValue(id,out var source)?new Parser(source,"<confirmed-call-contract>").ParseElement().Signature:null;
    RevisionChange[]? PlanReturnMigration(RevisionTarget target,JsonElement value,RevisionValue prior,
        FunctionSignature old,FunctionSignature next,JsonElement form,Func<RevisionTarget,RevisionValue?> get)
    {
        string id=target.ObjectId;
        var sites=callSites[id].OrderBy(site=>site.ObjectId,StringComparer.Ordinal).ThenBy(site=>site.FieldId,StringComparer.Ordinal).ToArray();
        // First finite slice: one ordinary direct tracked call per affected
        // graph. No captured opaque post-call wrapper, relocation or private
        // method context. The complete native graph lowerer checks even
        // archived cells after the explicit mapping.
        if(sites.Length==0||sites.Select(site=>site.ObjectId).Distinct(StringComparer.Ordinal).Count()!=sites.Length||
            sites.Any(site=>FindScope(site.ObjectId)?.Insertion is not {PrivateStructure:false,Relocation.Active:false}||
                Find(site)?.Call is not { } call||call["postCall"] is not null))return null;
        var body=functions!.BodyOf(id);var beforeBody=get(body);
        if(beforeBody?.Value.ValueKind!=JsonValueKind.String||!ClosedContractProof.ExplicitReturnBody(beforeBody.Value.GetString()!,old))return null;
        var consumers=new Dictionary<RevisionTarget,(RevisionTarget Site,BlueprintInsertion.Binding Binding)>();
        foreach(var site in sites)
            foreach(var binding in Insertion(site)!.ReturnConsumers(site,get))
                if(binding.ValueType!=old.Return||!consumers.TryAdd(binding.Target,(site,binding)))return null;
        var mapped=new Dictionary<RevisionTarget,RevisionChange>();
        JsonElement nextBody;
        bool restore=form.TryGetProperty("restore",out _);
        if(restore)
        {
            if(!previousReorders.TryGetValue(id,out var inverse)||!JsonElement.DeepEquals(value,inverse)||
                !previousReturns.TryGetValue(id,out var archive)||!archive.Sites.SequenceEqual(sites)||
                !sites.Select(site=>get(site)?.Version??-1).SequenceEqual(archive.SiteVersions)||
                beforeBody.Version!=archive.Body.Version||!JsonElement.DeepEquals(beforeBody.Value,archive.Body.After)||
                consumers.Keys.Any(key=>!archive.Bindings.Any(binding=>binding.Target==key)))return null;
            foreach(var binding in archive.Bindings)
            {
                if(get(binding.Target) is not { } current||current.Version!=binding.Version||!JsonElement.DeepEquals(current.Value,binding.After)||
                    Insertion(binding.Target)?.FindBinding(binding.Target) is null)return null;
                mapped.Add(binding.Target,new(binding.Target,current.Version,binding.Before));
            }
            nextBody=archive.Body.Before;
        }
        else
        {
            if(!form.TryGetProperty("body",out nextBody)||nextBody.ValueKind!=JsonValueKind.String||
                !form.TryGetProperty("outputs",out var outputs)||outputs.ValueKind!=JsonValueKind.Array||
                consumers.Count==0||outputs.GetArrayLength()!=consumers.Count)return null;
            foreach(var row in outputs.EnumerateArray())
            {
                if(row.ValueKind!=JsonValueKind.Object||row.EnumerateObject().Count()!=3||
                    !row.TryGetProperty("objectId",out var owner)||owner.ValueKind!=JsonValueKind.String||
                    !row.TryGetProperty("fieldId",out var field)||field.ValueKind!=JsonValueKind.String||
                    !row.TryGetProperty("output",out var output)||output.ValueKind!=JsonValueKind.String)return null;
                var key=new RevisionTarget(owner.GetString()!,field.GetString()!);
                if(!consumers.TryGetValue(key,out var consumer)||
                    !old.Args.Any(arg=>arg.IsOut&&arg.Name==output.GetString()&&arg.Type==old.Return)||
                    Insertion(consumer.Site)!.ReturnCorrespondence(consumer.Site,consumer.Binding,output.GetString()!) is not { } binding||
                    !mapped.TryAdd(key,new(key,get(key)?.Version??0,binding)))return null;
            }
        }
        if(nextBody.ValueKind!=JsonValueKind.String||JsonElement.DeepEquals(nextBody,beforeBody.Value)||
            !ClosedContractProof.ExplicitReturnBody(nextBody.GetString()!,next))return null;
        var changes=new List<RevisionChange>{new(target,get(target)?.Version??0,value),
            new(new(id,"$contract"),prior.Version,JsonSerializer.SerializeToElement(next.Format()))};
        foreach(var site in sites)
        {
            if(get(site) is not { } current||!BlueprintInsertion.IsCallValue(current.Value)||
                current.Value.GetProperty("feature").GetString()!=id||current.Value.GetProperty("signature").GetString()!=old.Format())return null;
            var edited=JsonNode.Parse(current.Value.GetRawText())!.AsObject();edited["signature"]=next.Format();
            changes.Add(new(site,current.Version,JsonSerializer.SerializeToElement(edited)));
        }
        changes.Add(new(body,beforeBody.Version,nextBody.Clone()));
        changes.AddRange(mapped.Values.OrderBy(change=>change.Target.ObjectId,StringComparer.Ordinal).ThenBy(change=>change.Target.FieldId,StringComparer.Ordinal));
        return changes.Count<=64?changes.ToArray():null;
    }
    Dictionary<RevisionTarget,JsonObject?>? WrapperCorrespondences(string id,JsonElement form,bool restore,Func<RevisionTarget,RevisionValue?> get)
    {
        var sites=callSites[id];
        var required=sites.Where(site=>get(site) is { } saved&&BlueprintInsertion.AuthoredAfter(saved.Value)).ToHashSet();
        var plan=new Dictionary<RevisionTarget,JsonObject?>();
        if(!form.TryGetProperty("wrappers",out var supplied))return required.Count==0?plan:null;
        if(supplied.ValueKind!=JsonValueKind.Array||supplied.GetArrayLength() is <1 or >64)return null;
        foreach(var row in supplied.EnumerateArray())
        {
            if(row.ValueKind!=JsonValueKind.Object||
                !row.TryGetProperty("objectId",out var owner)||owner.ValueKind!=JsonValueKind.String||
                !row.TryGetProperty("fieldId",out var field)||field.ValueKind!=JsonValueKind.String)return null;
            var site=new RevisionTarget(owner.GetString()!,field.GetString()!);
            if(!sites.Contains(site)||Find(site)?.Call?["postCall"] is not JsonObject||
                get(site) is not { } saved||!saved.Value.TryGetProperty("forward",out var forward)||forward.ValueKind!=JsonValueKind.True)return null;
            JsonObject? after;
            if(restore&&row.EnumerateObject().Count()==3&&row.TryGetProperty("default",out var standard)&&standard.ValueKind==JsonValueKind.True)
                after=null;
            else
            {
                if(row.EnumerateObject().Count()!=4||!row.TryGetProperty("source",out var source)||source.ValueKind!=JsonValueKind.String||
                    !row.TryGetProperty("helpers",out var helpers)||helpers.ValueKind!=JsonValueKind.String)return null;
                after=new JsonObject{["source"]=source.GetString(),["helpers"]=helpers.GetString()};
            }
            if(!plan.TryAdd(site,after))return null;
        }
        return required.All(plan.ContainsKey)?plan:null;
    }
    public RevisionChange[]? PlanReorder(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!CanReorder(target)||get(new(target.ObjectId,"$contract")) is not { } prior||
            functions!.Reordered(target,value,prior.Value.GetString()!) is not { } next||
            FunctionCreation.ParseSignature(target.ObjectId,prior.Value.GetString()!) is not { } previous||
            !FunctionCreation.MigrationShape(previous,next,out var rename))return null;
        bool structural=FunctionCreation.StructuralMigration(previous,next);
        using var request=JsonDocument.Parse(value.GetString()!);
        var form=request.RootElement;
        if(FunctionCreation.ReturnMigration(previous,next))return PlanReturnMigration(target,value,prior,previous,next,form,get);
        if(form.TryGetProperty("body",out _)||form.TryGetProperty("outputs",out _))return null;
        bool restore=form.TryGetProperty("restore",out _);
        bool explicitBindings=form.TryGetProperty("bindings",out var supplied);
        bool explicitWrappers=form.TryGetProperty("wrappers",out _);
        if(!structural&&(explicitBindings||restore&&!explicitWrappers))return null;
        if(restore&&(!previousReorders.TryGetValue(target.ObjectId,out var inverse)||!JsonElement.DeepEquals(value,inverse)))return null;
        if(WrapperCorrespondences(target.ObjectId,form,restore,get) is not { } wrappers)return null;
        var added=next.Args.Except(previous.Args).ToArray();
        var siteValues=new Dictionary<RevisionTarget,JsonElement>();
        if(structural)
        {
            if(get(functions.BodyOf(target.ObjectId)) is not { } body||body.Value.ValueKind!=JsonValueKind.String||
                !ClosedContractProof.PreserveParameterBody(body.Value.GetString()!,previous,next))return null;
            if(!restore&&added.Length==1)
            {
                if(!explicitBindings||supplied.GetArrayLength()!=callSites[target.ObjectId].Count)return null;
                foreach(var row in supplied.EnumerateArray())
                {
                    if(row.ValueKind!=JsonValueKind.Object||row.EnumerateObject().Count()!=3||
                        !row.TryGetProperty("objectId",out var owner)||owner.ValueKind!=JsonValueKind.String||
                        !row.TryGetProperty("fieldId",out var field)||field.ValueKind!=JsonValueKind.String||
                        !row.TryGetProperty("value",out var binding)||binding.ValueKind!=JsonValueKind.Object)return null;
                    var site=new RevisionTarget(owner.GetString()!,field.GetString()!);
                    if(!callSites[target.ObjectId].Contains(site)||!siteValues.TryAdd(site,binding))return null;
                }
            }
            else if(explicitBindings)return null;
        }
        var changes=new List<RevisionChange>{new(target,get(target)?.Version??0,value),
            new(new(target.ObjectId,"$contract"),prior.Version,JsonSerializer.SerializeToElement(next.Format()))};
        foreach(var site in callSites[target.ObjectId].OrderBy(key=>key.ObjectId,StringComparer.Ordinal).ThenBy(key=>key.FieldId,StringComparer.Ordinal))
        {
            if(get(site) is not { } old||Find(site)?.IsCall!=true||
                !BlueprintInsertion.IsCallValue(old.Value)||old.Value.GetProperty("feature").GetString()!=target.ObjectId||
                old.Value.GetProperty("signature").GetString()!=prior.Value.GetString())return null;
            var edited=JsonNode.Parse(old.Value.GetRawText())!.AsObject();edited["signature"]=next.Format();
            if(wrappers.TryGetValue(site,out var wrapper))
            {if(wrapper is null)edited.Remove("after");else edited["after"]=wrapper;}
            if(rename is { } names)
            {
                var args=edited["arguments"]!.AsObject();
                if(!args.TryGetPropertyValue(names.Old,out var arg)||args.ContainsKey(names.New))return null;
                args.Remove(names.Old);args[names.New]=arg;
            }
            if(structural)
            {
                var args=new JsonObject();
                var live=Insertion(site)!.CallBindings(site);
                foreach(var parameter in next.Args.Where(arg=>!arg.IsOut))
                {
                    JsonElement binding;
                    if(previous.Args.Contains(parameter))
                    {
                        var existing=live.SingleOrDefault(item=>item.Name==parameter.Name&&item.ValueType==parameter.Type&&item.Mode==parameter.Mode);
                        if(existing is null)return null;
                        binding=get(existing.Target)?.Value??existing.Initial;
                    }
                    else if(restore)
                    {
                        var archived=previousRemoved.GetValueOrDefault(target.ObjectId)?.Values.SingleOrDefault(item=>item.Owner?.Target==site&&item.Name==parameter.Name&&item.ValueType==parameter.Type&&item.Mode==parameter.Mode);
                        if(archived is null)return null;
                        binding=get(archived.Target)?.Value??archived.Initial;
                    }
                    else if(!siteValues.TryGetValue(site,out binding))return null;
                    args[parameter.Name]=JsonNode.Parse(binding.GetRawText());
                }
                edited["arguments"]=args;
            }
            changes.Add(new(site,old.Version,JsonSerializer.SerializeToElement(edited)));
        }
        if(rename is { } renamedParameter)
        {
            var body=functions.BodyOf(target.ObjectId);
            if(get(body) is not { } saved||saved.Value.ValueKind!=JsonValueKind.String||
                ClosedContractProof.RenameParameter(saved.Value.GetString()!,previous,next,renamedParameter.Old,renamedParameter.New) is not { } rewritten)return null;
            if(rewritten!=saved.Value.GetString())changes.Add(new(body,saved.Version,JsonSerializer.SerializeToElement(rewritten)));
        }
        return changes.ToArray();
    }
    public bool ValidReorderReceipt(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var first=commit.Changes[0];
        var exact=PlanReorder(first.Target,first.Value,key=>state.GetValueOrDefault(key));
        return exact is not null&&exact.Length==commit.Changes.Length&&exact.Zip(commit.Changes).All(pair=>
            pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    }
    public bool IsReorderValue(RevisionTarget target)=>functions?.IsReorder(target)==true||
        target.FieldId=="$contract"&&CanReorder(new(target.ObjectId,FunctionCreation.ContractReorder))||
        Find(target) is {IsCall:true} slot&&CanReorder(new(slot.Call!["feature"]!.ToString(),FunctionCreation.ContractReorder));
    public bool ValidReorderValue(RevisionTarget target,JsonElement value)
    {
        string id=target.ObjectId;
        if(functions?.IsReorder(target)==true)
            return CanReorder(target)&&Signature(id) is { } prior&&functions.Reordered(target,value,prior.Format()) is not null;
        if(Find(target) is {IsCall:true} slot)
        {
            id=slot.Call!["feature"]!.ToString();
            if(!BlueprintInsertion.IsCallValue(value)||!value.TryGetProperty("feature",out var feature)||feature.GetString()!=id||
                !value.TryGetProperty("signature",out var sig)||sig.ValueKind!=JsonValueKind.String)return false;
            value=sig;
        }
        if(!CanReorder(new(id,FunctionCreation.ContractReorder))||value.ValueKind!=JsonValueKind.String||Signature(id) is not { } old||
            FunctionCreation.ParseSignature(id,value.GetString()!) is not { } next)return false;
        return FunctionCreation.MigrationShape(old,next,out _);
    }
    public bool ValidateReorderDraft(RevisionChange[] changes,Func<RevisionTarget,RevisionValue?> get)
    {
        try{return PrepareReorder(new(Guid.Empty,"",0,changes),get);}
        finally{preparedMigration=null;}
    }
    bool PrepareReorder(RevisionCommit commit,Func<RevisionTarget,RevisionValue?> get)
    {
        string id=commit.Changes[0].Target.ObjectId;
        if(!CanReorder(commit.Changes[0].Target)||functions!.ConfirmedCallContract(commit) is not { } source)return false;
        var prior=callContracts[id];
        try
        {
            var old=new Parser(prior,"<previous-contract>").ParseElement().Signature!;
            var next=new Parser(source.Source,"<next-contract>").ParseElement().Signature!;
            if(!FunctionCreation.MigrationShape(old,next,out var rename))return false;
            bool structural=FunctionCreation.StructuralMigration(old,next),returns=FunctionCreation.ReturnMigration(old,next);
            using var request=JsonDocument.Parse(commit.Changes[0].Value.GetString()!);
            var restore=request.RootElement.TryGetProperty("restore",out _)?previousRemoved.GetValueOrDefault(id):null;
            var bodyTarget=functions.BodyOf(id);
            var returnBindings=returns?commit.Changes.Skip(2).Where(change=>change.Target!=bodyTarget&&Find(change.Target)?.IsCall!=true).ToDictionary(change=>change.Target):null;
            ReturnInverse? returned=null;
            if(returns)
            {
                var bodyChange=commit.Changes.Single(change=>change.Target==bodyTarget);
                ReturnDelta Delta(RevisionChange change,JsonElement before)=>new(change.Target,checked(change.BaseVersion+1),before,change.Value);
                var sites=commit.Changes.Skip(2).Where(change=>Find(change.Target)?.IsCall==true).ToArray();
                returned=new(Delta(bodyChange,get(bodyTarget)!.Value),returnBindings!.Values.Select(change=>
                    Delta(change,get(change.Target)?.Value??Insertion(change.Target)!.FindBinding(change.Target)!.Initial)).ToArray(),
                    sites.Select(change=>change.Target).ToArray(),sites.Select(change=>checked(change.BaseVersion+1)).ToArray());
            }
            callContracts[id]=source.Source;var plans=new Dictionary<string,BlueprintInsertion.CallMigration>(StringComparer.Ordinal);
            foreach(var group in commit.Changes.Skip(2).Where(change=>Find(change.Target)?.IsCall==true).GroupBy(change=>change.Target.ObjectId))
            {
                if(FindScope(group.Key)?.Insertion is not {Relocation.Active:false} insertion||insertion.PrepareCallMigration(group,get,rename,restore,returnBindings) is not { } plan)return false;
                plans.Add(group.Key,plan);
            }
            // Record exact prior authored/default wrapper selection. An
            // explicit re-application never silently regenerates an
            // already-authored wrapper when its input contract changes.
            var wrapperPrior=commit.Changes.Skip(2).Where(change=>Find(change.Target)?.IsCall==true&&get(change.Target) is { } original&&
                (BlueprintInsertion.AuthoredAfter(original.Value)||BlueprintInsertion.AuthoredAfter(change.Value))).Select(change=>
            {
                var original=get(change.Target)!.Value;
                return original.TryGetProperty("after",out var after)?
                    (object)new{objectId=change.Target.ObjectId,fieldId=change.Target.FieldId,source=after.GetProperty("source").GetString(),helpers=after.GetProperty("helpers").GetString()}:
                    new{objectId=change.Target.ObjectId,fieldId=change.Target.FieldId,@default=true};
            }).ToArray();
            var previous=JsonSerializer.SerializeToElement(wrapperPrior.Length!=0?
                JsonSerializer.Serialize(new{parameters=FunctionCreation.ParameterDocument(old),returns=old.Return,restore=true,wrappers=wrapperPrior}):
                structural||returns?JsonSerializer.Serialize(new{parameters=FunctionCreation.ParameterDocument(old),returns=old.Return,restore=true}):
                JsonSerializer.Serialize(new{parameters=FunctionCreation.ParameterDocument(old),returns=old.Return}));
            preparedMigration=(commit.Id,id,previous,plans,returned);return plans.Count!=0;
        }
        finally{callContracts[id]=prior;}
    }
    // Called after the existing exact declaration receipt validator and
    // before durable append. Only the prepared scope is installed on Apply.
    // Captured native imports remain exact snapshots. Only a currently
    // admitted newly authored ordinary callee may be added via the
    // caller's own direct pack dependency scope, with a live contract
    // so the established tracked-call migration works on replay as well.
    sealed class PrivateCallContracts(IReadOnlyDictionary<string,string> captured,
        IReadOnlyDictionary<string,string> live,Func<string,bool> admitted):IReadOnlyDictionary<string,string>
    {
        public bool TryGetValue(string key,out string value)
        {
            if(captured.TryGetValue(key,out value!))return true;
            if(admitted(key)&&live.TryGetValue(key,out value!))return true;
            value=null!;return false;
        }
        public bool ContainsKey(string key)=>TryGetValue(key,out _);
        public string this[string key]=>TryGetValue(key,out var value)?value:throw new KeyNotFoundException();
        public IEnumerable<string> Keys=>this.Select(row=>row.Key);
        public IEnumerable<string> Values=>this.Select(row=>row.Value);
        public int Count=>this.Count(_=>true);
        public IEnumerator<KeyValuePair<string,string>> GetEnumerator()=>captured.Concat(live.Where(row=>admitted(row.Key)&&!captured.ContainsKey(row.Key))).GetEnumerator();
        IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
    }
    // Native target creation has its own exact receipt proof, including
    // source identity reservation. FunctionCreation can accept its new
    // graph/node targets without relaxing the private copy guard.
    internal TargetGraphSpec.Entry? ExactTargetGraphReceipt(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var first=commit.Changes[0];
        return TargetGraphs.Prepare(first.Target,key=>state.GetValueOrDefault(key),Reserved) is { } entry&&
            TargetGraphs.Plan(entry,first.Value) is { } exact&&exact.Length==commit.Changes.Length&&
            exact.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))?entry:null;
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        pending=null;pendingCopy=null;pendingTargetGraph=null;preparedMigration=null;preparedProperty=null;
        if(commit.Changes.Any(c=>!SequenceCompatible(c.Target))||!ValidateDocument(commit,state)||!CapturedReturns.Validate(commit,state)||RootAsync.Any(root=>!root.Validate(commit)))return false;
        var first=commit.Changes[0];
        if(functions!=null&&FunctionCreation.PublishedGraphs(commit.Changes))
            return functions.Adoption(commit,state)&&functions.FlowPairs(commit.Changes[4..]).All(pair=>
                FindScope(pair.Graph.Target.ObjectId) is {Created:true,Observed.ImportedCalls:true,Insertion:null,Routes:null});
        if(functions?.IsRewire(first.Target)==true)
        {
            if(!functions.ExactRewire(commit,state)||functions.FlowPairs(commit.Changes).Any(pair=>FindScope(pair.Graph.Target.ObjectId) is not {Created:true,Observed.ImportedCalls:true,Insertion:null,Routes:null}))return false;
            return true;
        }
        if(CapturedReturns.IsMarker(first.Target))return true;
        if(TargetGraphs.Marker(first.Target))
        {
            if(ExactTargetGraphReceipt(commit,state) is not { } entry)return false;
            var observation=entry.Observation with{CallContracts=callScopes.View(entry.Observation.Implementation,callContracts,nominal)};
            var insertion=BlueprintInsertion.AdmitCreated(observation,entry.GraphPath,Reserved,nominal);
            pending=(commit.Id,new(entry.View,null,observation,entry.GraphPath,new CompoundTargets(null,[]),insertion,true));
            pendingTargetGraph=(commit.Id,entry);
            return true;
        }
        if(TargetGraphs.Lifecycle(first.Target))return TargetGraphs.ValidateLifecycle(commit,state);
        if(functions?.IsReorder(first.Target)==true)return PrepareReorder(commit,key=>state.GetValueOrDefault(key));
        if(commit.Changes.Any(change=>!TargetGraphs.MayWrite(change.Target)||
            TargetGraphs.Marker(change.Target)||change.Target.FieldId==TargetGraphSpec.Presence||TargetGraphs.ForScope(change.Target.ObjectId)?.View==change.Target||
            TargetGraphs.Shape(change.Target,change.Value)&&FindScope(change.Target.ObjectId) is null&&functions?.PrivateSlots?.Handles(commit)!=true))return false;
        if(PropertySchema(first.Target) is not null)return PrepareProperty(commit);
        if(commit.Changes.Any(change=>!PropertyChangeAllowed(change.Target)))return false;
        if(commit.Changes.Any(change=>Find(change.Target) is not null&&!CallSignatureAllowed(change.Target,change.Value)))return false;
        var affected=commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal)
            .Select(FindScope).OfType<Scope>().ToArray();
        bool exactPrivate=functions?.PrivateSlots?.Handles(commit)==true&&affected.All(scope=>scope.ReadOnlyTopology&&scope.Observed?.ScopedProviderProof==true);
        if(!exactPrivate&&(affected.Length>1||!affected.All(scope=>scope.Relations.ValidateCommit(commit,state)&&
            (scope.Insertion?.ValidateCommit(commit,state,Reserved)??true)&&(scope.Routes?.ValidateCommit(commit,state,Reserved)??true))))return false;
        if(functions?.CopiedProviderScopes(commit) is {Length:>0} copied)
        {
            var paths=copied.SelectMany(snapshot=>snapshot.Records.Select(row=>row.Path).Append(snapshot.Path)).ToArray();
            if(copied.Any(snapshot=>scopes.ContainsKey(snapshot.View.ObjectId))||affected.Length!=0||
                copied.Select(snapshot=>snapshot.View.ObjectId).Distinct(StringComparer.Ordinal).Count()!=copied.Length||
                paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length||paths.Any(Reserved))return false;
            var claimed=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);
            var entries=new List<Scope>();
            var nativeOwned=functions!.PrivateSlots?.Handles(commit)==true?copied.GroupBy(row=>row.Observation.Implementation)
                .Where(group=>FunctionCreation.NativePrivateImportSet(group.ToArray())).Select(group=>group.Key).ToHashSet(StringComparer.Ordinal):new HashSet<string>(StringComparer.Ordinal);
            foreach(var snapshot in copied)
            {
                var observation=snapshot.Observation;bool copyOwned=nativeOwned.Contains(observation.Implementation);
                if(copyOwned)
                    observation=observation with{CallContracts=new PrivateCallContracts(observation.CallContracts??new Dictionary<string,string>(),
                        callScopes.View(observation.Implementation,callContracts,nominal),functions.EvolvableCall)};
                var insertion=BlueprintInsertion.AdmitPrivateStructure(observation,snapshot.Path,path=>Reserved(path)||claimed.Contains(path),nominal);
                if(copyOwned)insertion?.AdmitNewPrivateCalls(functions.EvolvableCall);
                foreach(var slot in insertion?.Slots(snapshot.View.ObjectId)??[])claimed.Add(slot.Path);
                entries.Add(new Scope(snapshot.View,null,observation,snapshot.Path,new CompoundTargets(null,[]),insertion,true,ReadOnlyTopology:true));
            }
            pendingCopy=(commit.Id,entries.ToArray(),copied);
        }
        else if(functions?.BlueprintScope(commit) is { } admitted)
        {
            if(scopes.ContainsKey(admitted.ViewTarget.ObjectId)||affected.Length!=0)return false;
            var observation=admitted.Observation.ImportedCalls?admitted.Observation:admitted.Observation with {CallContracts=callScopes.View(admitted.Observation.Implementation,callContracts,nominal)};
            var insertion=observation.ImportedCalls?null:BlueprintInsertion.AdmitCreated(observation,admitted.Path,Reserved,nominal);
            pending=(commit.Id,new(admitted.ViewTarget,null,observation,admitted.Path,
                new CompoundTargets(null,[]),insertion,true));
        }
        return true;
    }
    readonly HashSet<string> reusableCalls=new(StringComparer.Ordinal);
    public void SyncReusable(IEnumerable<ReusablePackExport.Admission> registrations)
    {
        foreach(string id in reusableCalls)callContracts.Remove(id);
        reusableCalls.Clear();
        var active=registrations.ToArray();
        callScopes.SyncReusable(active);
        foreach(var registration in active)
        foreach(var (id,source) in registration.Inputs.CallContracts())
            if(!callContracts.ContainsKey(id)){callContracts.Add(id,source);reusableCalls.Add(id);}
    }
    public void ObserveApplied(RevisionCommit commit,bool presentationOnly=false)
    {
        var flows=FunctionCreation.PublishedGraphs(commit.Changes)?commit.Changes[4..]:commit.Changes;
        if(functions?.IsRewire(flows[0].Target)==true)
        {
            foreach(var pair in functions.FlowPairs(flows)){
                var id=pair.Graph.Target.ObjectId;
                var updated=functions.RewiredGraph(pair.Command);
                scopes[id]=scopes[id] with{Observed=updated};
                callContracts[pair.Command.Target.ObjectId]=updated.FeatureSource;
            }
        }
        ApplyDocument(commit);
        NodeReviews.Applied(commit);
        LastPropertyScopes=[];
        CapturedReturns.ObserveApplied(commit);
        foreach(var root in RootAsync)root.Observe(commit);
        if(commit.Changes is [var managed]&&ProjectConfiguration.IsManagedField(managed.Target.FieldId))
            callScopes.Grant(LiveManagedPack.Decode(managed.Value)??throw new InvalidDataException("Invalid managed call scope"));
        if(preparedProperty is { } property&&property.Commit==commit.Id)
        {
            foreach(var (id,scope) in property.Scopes)scopes[id]=scope;
            foreach(var owner in property.Edit.Consumers)
            {
                foreach(string field in property.Edit.Removed)propertyData.Remove(new(owner.Id,field));
                foreach(string field in property.Edit.Added)propertyData.Add(new(owner.Id,field));
            }
            propertyMigration!.Apply(property.Edit);LastPropertyScopes=property.Scopes.Keys.Order(StringComparer.Ordinal).ToArray();
            preparedProperty=null;
        }
        else if(!presentationOnly&&propertyMigration?.Enabled==true&&
            !commit.Changes.All(change=>propertyMigration.SafeData(change)||propertyData.Contains(change.Target))&&
            !(commit.Changes is [var routeChange]&&FindScope(routeChange.Target.ObjectId)?.Routes is { } routeEditor&&
              (routeEditor.PropertyProjection(routeChange.Target)||
               FindScope(routeChange.Target.ObjectId)?.Insertion?.Relocation is {SequencesOnly:true} sequence&&
               routeChange.Target==sequence.Target)))propertyMigration.Invalidate();
        if(functions?.ConfirmedCallContract(commit) is { } contract)callContracts[contract.Id]=contract.Source;
        if(preparedMigration is { } migration&&migration.Commit==commit.Id)
        {
            foreach(var (id,plan) in migration.Plans)FindScope(id)!.Insertion!.ApplyCallMigration(plan);
            previousReorders[migration.Function]=migration.Previous;
            previousRemoved[migration.Function]=migration.Plans.Values.SelectMany(plan=>plan.Removed).ToDictionary(pair=>pair.Key,pair=>pair.Value);
            if(previousReturns.Remove(migration.Function,out var former))
                foreach(var binding in former.Bindings)
                    if(returnInverseBindings.TryGetValue(binding.Target,out var inverses))
                    {inverses.Remove(migration.Function);if(inverses.Count==0)returnInverseBindings.Remove(binding.Target);}
            if(migration.Return is { } returned)
            {
                previousReturns[migration.Function]=returned;
                foreach(var binding in returned.Bindings)
                {
                    if(!returnInverseBindings.TryGetValue(binding.Target,out var inverses))returnInverseBindings.Add(binding.Target,inverses=new(StringComparer.Ordinal));
                    inverses[migration.Function]=binding.Before;
                }
            }
            preparedMigration=null;
        }
        if(pendingTargetGraph is { } targetGraph&&targetGraph.Commit==commit.Id)
        {
            TargetGraphs.Apply(targetGraph.Entry);Reserve(targetGraph.Entry.GraphPath);Reserve(targetGraph.Entry.NodePath);
        }
        pendingTargetGraph=null;TargetGraphs.Observe(commit);
        if(pendingCopy is { } copy&&copy.Commit==commit.Id)
        {
            foreach(var scope in copy.Scopes)
            {
                scopes.Add(scope.Id,scope);
                foreach(var slot in scope.Insertion?.Slots(scope.Id)??[])Reserve(slot.Path);
            }
            foreach(string path in copy.Snapshots.SelectMany(snapshot=>snapshot.Records.Select(row=>row.Path).Append(snapshot.Path)))Reserve(path);
        }
        pendingCopy=null;
        if(pending is { } candidate&&candidate.Commit==commit.Id)
        {
            scopes.Add(candidate.Scope.Id,candidate.Scope);
            foreach(var slot in candidate.Scope.Insertion?.Slots(candidate.Scope.Id)??[])Reserve(slot.Path);
        }
        pending=null;
        foreach(string id in commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal))
        {
            var scope=FindScope(id);
            scope?.Routes?.ObserveApplied(commit);
            if(scope?.Routes is { } inner)
                foreach(string path in inner.InnerReservedPaths())if(!Reserved(path))Reserve(path);
            if(scope?.Insertion is { } insertion)
                foreach(string path in insertion.ObserveApplied(commit))Reserve(path);
        }
        foreach(var change in commit.Changes)
            if(BlueprintInsertion.IsFieldRead(change.Value)&&Find(change.Target)?.KindConstant?.Read is {ObjectId:not null} read)
                retainedLiveContracts.UnionWith(read.Owners);
            else if(BlueprintInsertion.IsFieldRead(change.Value)&&Find(change.Target)?.Call is {} body&&body["iteration"]!=null)
                functions?.MarkCalled(body["feature"]!.ToString());
            else if(BlueprintInsertion.IsCallValue(change.Value)&&Find(change.Target)?.IsCall==true)
            {
                string id=change.Value.GetProperty("feature").GetString()!;
                functions?.MarkCalled(id);
                if(functions?.IsUnbound(id)==true)
                {
                    if(!callSites.TryGetValue(id,out var sites))callSites.Add(id,sites=[]);
                    sites.Add(change.Target);
                    if(!callsByScope.TryGetValue(change.Target.ObjectId,out var scopeCalls))callsByScope.Add(change.Target.ObjectId,scopeCalls=new(StringComparer.Ordinal));
                    scopeCalls.Add(id);
                }
            }
        closure.Observe(commit,owner=>functions?.KnownProviderSignature(owner)??(owner.EndsWith("_Body",StringComparison.Ordinal)&&functions?.IsUnbound(owner[..^5])==true?Signature(owner[..^5]):null));
    }
    public bool CallSignatureAllowed(RevisionTarget target,JsonElement value)
    {
        if(!BlueprintInsertion.IsCallValue(value))return true;
        if(!value.TryGetProperty("feature",out var id)||id.ValueKind!=JsonValueKind.String||
            FindScope(target.ObjectId)?.Observed?.CallContracts?.ContainsKey(id.GetString()!)!=true)return false;
        if(CapturedReturns.IsChangedFeature(id.GetString()!))return false;
        if(functions?.IsUnbound(id.GetString()!)!=true)return true;
        if(!value.TryGetProperty("signature",out var signature)||signature.ValueKind!=JsonValueKind.String||
            !callContracts.TryGetValue(id.GetString()!,out var source))return false;
        return new Parser(source,"<unbound-call>").ParseElement().Signature!.Format()==signature.GetString();
    }
    public BlueprintInsertion.CallChoice? CallChoice(BlueprintInsertion? insertion,string id,Func<string,bool> permit)=>
        !CapturedReturns.IsChangedFeature(id)&&insertion?.CallChoiceFor(id,permit) is { } choice?functions?.IsUnbound(id)==true?
            choice with{Signature=new Parser(callContracts[id],"<unbound-call>").ParseElement().Signature!.Format()}:choice:null;
    public BlueprintInsertion.CallChoice[] CallChoices(BlueprintInsertion? insertion,Func<string,bool> permit)=>
        insertion?.CallChoices(permit).Where(choice=>!CapturedReturns.IsChangedFeature(choice.Id)).Select(choice=>functions?.IsUnbound(choice.Id)==true?
            choice with{Signature=new Parser(callContracts[choice.Id],"<unbound-call>").ParseElement().Signature!.Format()}:choice).ToArray()??[];
    public bool Valid(RevisionTarget target,JsonElement value)=>Document(target) is { } local?ReadDefinitions(local,value) is not null:CapturedReturns.Shape(target,value)||TargetGraphs.Shape(target,value)|| (IsReorderValue(target)?ValidReorderValue(target,value):Insertion(target)?.Valid(target,value)==true||FindScope(target.ObjectId)?.Routes?.Valid(target,value)==true);
    public BlueprintInsertion.Slot? Find(RevisionTarget target)=>Insertion(target)?.Find(target);
    public BlueprintInsertion.Cell? FindCell(RevisionTarget target)=>Insertion(target)?.FindCell(target);
    public BlueprintInsertion.Binding? FindBinding(RevisionTarget target)=>Insertion(target)?.FindBinding(target);
    public bool HasEnumEdits=>Scopes.Any(scope=>scope.Routes?.HasEnumEdits==true);
    public bool IsEnumEdit(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.FindEnum(target) is not null;
    public bool AllowsEnumTouch(RevisionCommit commit,RevisionTarget target)=>DocumentTouch(commit,target)||CapturedReturns.AllowsTouch(commit,target)||FindScope(target.ObjectId)?.Routes?.AllowsEnumTouch(commit,target)==true;
    public bool IsRelocation(RevisionTarget target)=>FindScope(target.ObjectId) is {Insertion:{SupportsRelocation:true} insertion} scope&&(!scope.ReadOnlyTopology||insertion.PrivateStructure)&&insertion.Relocation.Target==target;
    public bool RelocationConflict(RevisionTarget target,RevisionTarget other)=>target.ObjectId==other.ObjectId&&(IsRelocation(target)||IsRelocation(other));
    public IEnumerable<BlueprintInsertion.SourceRecord> CopyRecords(bool includeInactive=false)=>Scopes.Where(scope=>includeInactive||TargetGraphs.ActiveScope(scope.Id)&&functions?.PrivateSlots?.IsActive(scope.Id)!=false).SelectMany(scope=>scope.Insertion?.Relocation.Copies??[]);
    public bool InnerSourceAvailable(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.InnerSourceAvailable(target)!=false;
    public bool InnerSourceActive(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.InnerSourceActive(target)==true;
    public RevisionTarget[] InnerAffected(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.InnerAffected(target)??[];
    public IEnumerable<BlueprintInsertion.SourceRecord> InnerRecords()=>Scopes.SelectMany(scope=>scope.Routes?.InnerRecords()??[]);
    public bool IsRoute(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.Find(target) is not null;
    public bool IsLocalCreation(RevisionTarget target)=>Insertion(target)?.IsLocalCreation(target)==true;
    public bool IsLocalMetadata(RevisionTarget target)=>Insertion(target)?.IsLocalMetadata(target)==true;
    public bool IsSerialGroup(RevisionTarget target)=>Insertion(target)?.SerialGroup==target;
    public IEnumerable<BlueprintInsertion.Slot> Slots(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleSlots(id,journal)??[];
    public RevisionTarget? SerialGroup(string id)=>FindScope(id)?.Insertion?.SerialGroup;
    public RevisionValue GroupValue(RevisionTarget target,RevisionJournal journal)=>Insertion(target)!.GroupValue(journal);
    public IEnumerable<BlueprintInsertion.Cell> VisibleCells(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleCells(id,journal)??[];
    public IEnumerable<BlueprintInsertion.Slot> Active(RevisionJournal journal,bool includeInactive=false)=>Scopes.Where(scope=>includeInactive||TargetGraphs.ActiveScope(scope.Id)&&functions?.PrivateSlots?.IsActive(scope.Id)!=false).SelectMany(scope=>scope.Insertion?.Active(journal)??[]);
    public RevisionValue Presence(BlueprintInsertion.Cell cell,RevisionJournal journal)=>Insertion(cell.Presence)!.Presence(cell,journal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>CapturedReturns.IsMarker(target)?CapturedReturns.Plan(target,value,journal):TargetGraphs.Marker(target)?
        TargetGraphs.Prepare(target,key=>journal.Contains(key)?journal.Get(key):null,Reserved) is { } entry?TargetGraphs.Plan(entry,value):null:
        TargetGraphs.Lifecycle(target)?TargetGraphs.Shape(target,value)?[new(target,journal.Get(target).Version,value)]:null:Insertion(target)?.Plan(target,value,journal,Reserved)??FindScope(target.ObjectId)?.Routes?.Plan(target,value,journal,Reserved);
    public JsonObject? Graph(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.View(journal):null;
    public long? GraphRevision(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.Revision(journal):null;
}
