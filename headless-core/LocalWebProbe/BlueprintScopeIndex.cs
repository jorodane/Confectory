using Confectory.Core;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Registered implementation identity is the namespace of every graph
// target. Newly created scopes are admitted by their exact creation
// receipt, then installed only by the journal's post-apply callback.
internal sealed class BlueprintScopeIndex
{
    internal sealed record Scope(RevisionTarget ViewTarget,OverlayCompound? Compound,ObservedBlueprint? Observed,
        string? Path,CompoundTargets Relations,BlueprintInsertion? Insertion,bool Created=false,BlueprintRouteEditor? Routes=null)
    {
        public string Id=>ViewTarget.ObjectId;
        public JsonObject View(RevisionJournal journal)
        {
            bool present=Compound is null||journal.Get(ViewTarget).Value.GetBoolean();
            return Routes?.View()??Insertion?.View(present,journal)??(Compound is null?ObservedBlueprint.ParseObject(Observed!.GraphBytes):Compound.View(present));
        }
        public long Revision(RevisionJournal journal)=>checked(journal.Get(ViewTarget).Version+(Insertion?.StructuralRevision(journal)??0)+(Routes?.Revision(journal)??0));
        public bool Structural=>Compound is not null||Insertion is not null||Routes is not null;
    }
    readonly Dictionary<string,Scope> scopes;
    readonly FunctionCreation? functions;
    readonly Dictionary<string,string> callContracts;
    readonly NominalTypeCatalog? nominal;
    readonly ClosedContractProof closure;
    // Native property descriptors are admitted at exact declaration revision.
    // Until graph+descriptor migration is implemented, reject changes to
    // their contract dependency identities; plain declaration values and
    // presentation metadata do not participate in RuntimeObjectContracts.
    readonly HashSet<string> propertyDependencies=new(StringComparer.Ordinal);
    readonly HashSet<RevisionTarget> propertyData=[];
    public bool PropertyChangeAllowed(RevisionTarget target)=>propertyDependencies.Count==0||
        (target.FieldId is not (ProjectConfiguration.Field or ProjectConfiguration.ImportField)&&
        (!propertyDependencies.Contains(target.ObjectId)||propertyData.Contains(target)||
            target.FieldId is SemanticDeclarationCreation.Description or SemanticDeclarationCreation.Group or SemanticDeclarationCreation.Folder));
    readonly Dictionary<string,HashSet<RevisionTarget>> callSites=new(StringComparer.Ordinal);
    (Guid Commit,string Function,JsonElement Previous,Dictionary<string,BlueprintInsertion.CallMigration> Plans)? preparedMigration;
    readonly Dictionary<string,JsonElement> previousReorders=new(StringComparer.Ordinal);
    public JsonElement? PreviousReorder(string id)=>previousReorders.TryGetValue(id,out var prior)?prior:null;
    public bool ClosedMigration=>closure.Enabled;
    public string[] LinkedFunctions()=>callSites.Keys.Order(StringComparer.Ordinal).ToArray();
    readonly HashSet<string> files=new(StringComparer.OrdinalIgnoreCase),directories=new(StringComparer.OrdinalIgnoreCase);
    (Guid Commit,Scope Scope)? pending;
    public BlueprintScopeIndex(TargetProjectBaseline baseline,IEnumerable<RevisionTarget> targets,FunctionCreation? functions=null)
    {
        this.functions=functions;closure=new(baseline.Reconstruction);
        nominal=baseline.Reconstruction?.Selection is not null?baseline.Reconstruction.NominalTypes():null;
        callContracts=baseline.Reconstruction?.CallContracts()??new(StringComparer.Ordinal);
        foreach(string path in baseline.Reconstruction?.Files.Keys.AsEnumerable()??[])Reserve(path);
        var byObject=targets.ToLookup(target=>target.ObjectId,StringComparer.Ordinal);
        scopes=baseline.Graphs().Select(row=>
        {
            var compound=row.Compound.Imported is { } observation?row.Compound with {Imported=observation with {CallContracts=callContracts}}:row.Compound;
            return new Scope(new(compound.ObjectId,compound.TargetCell),compound.Plain?null:compound,compound.Imported,row.Path,
                new CompoundTargets(compound.Plain?null:compound,byObject[compound.ObjectId]),
                compound.Plain?(compound.Imported!.SerialEditable()?BlueprintInsertion.AdmitPlain(compound.Imported,row.Path!,Reserved,nominal):null):
                    BlueprintInsertion.Admit(compound,baseline.Reconstruction,row.Path),Routes:compound.Plain?BlueprintRouteEditor.Admit(compound.Imported!):null);
        })
            .ToDictionary(row=>row.Id,StringComparer.Ordinal);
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
    public bool Available(RevisionTarget target,RevisionJournal journal)=>(Insertion(target)?.Available(target,journal)??true)&&(FindScope(target.ObjectId)?.Routes?.Available(target)??true);
    public bool MixedTopologyBlocked(RevisionTarget target)=>
        Insertion(target) is {Relocation.Active:true} insertion&&insertion.RelocationStructural(target)||
        FindScope(target.ObjectId)?.Routes is {TransferActive:true} editor&&!editor.Available(target);
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,RevisionJournal journal)
    {
        var scope=FindScope(target.ObjectId);
        if(scope?.Insertion is { } insertion&&target==insertion.Relocation.Target)return insertion.RelocationDependencies(journal);
        return scope is null?[]:scope.Relations.Related(target).Concat(scope.Insertion?.Related(target,journal.Contains)??[]).Concat(scope.Routes?.Related(target)??[]).ToArray();
    }
    public string? ReorderBlocker(RevisionTarget target)
    {
        if(closure.Blocker(target.ObjectId) is { } proof)return proof;
        if(functions?.IsReorder(target)!=true||!callSites.TryGetValue(target.ObjectId,out var sites)||sites.Count==0)
            return "No eligible tracked native call sites; edit the unconnected contract instead";
        if(Signature(target.ObjectId) is not {Args.Count:>1})return "At least two declared parameters are required";
        return null;
    }
    public bool CanReorder(RevisionTarget target)=>ReorderBlocker(target) is null;
    public RevisionTarget[] ReorderAffected(RevisionTarget target)
    {
        if(!CanReorder(target))return [];
        return [new(target.ObjectId,"$contract"),functions!.BodyOf(target.ObjectId),new(target.ObjectId,FunctionCreation.ContractEdit),
            ..callSites[target.ObjectId].OrderBy(key=>key.ObjectId,StringComparer.Ordinal).ThenBy(key=>key.FieldId,StringComparer.Ordinal)
                .SelectMany(key=>Insertion(key)!.MigrationDependencies(key)).Distinct()];
    }
    FunctionSignature? Signature(string id)=>callContracts.TryGetValue(id,out var source)?new Parser(source,"<confirmed-call-contract>").ParseElement().Signature:null;
    public RevisionChange[]? PlanReorder(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!CanReorder(target)||get(new(target.ObjectId,"$contract")) is not { } prior||
            functions!.Reordered(target,value,prior.Value.GetString()!) is not { } next)return null;
        var changes=new List<RevisionChange>{new(target,get(target)?.Version??0,value),
            new(new(target.ObjectId,"$contract"),prior.Version,JsonSerializer.SerializeToElement(next.Format()))};
        foreach(var site in callSites[target.ObjectId].OrderBy(key=>key.ObjectId,StringComparer.Ordinal).ThenBy(key=>key.FieldId,StringComparer.Ordinal))
        {
            if(get(site) is not { } old||Find(site)?.IsCall!=true||
                !BlueprintInsertion.IsCallValue(old.Value)||old.Value.GetProperty("feature").GetString()!=target.ObjectId||
                old.Value.GetProperty("signature").GetString()!=prior.Value.GetString())return null;
            var edited=JsonNode.Parse(old.Value.GetRawText())!.AsObject();edited["signature"]=next.Format();
            changes.Add(new(site,old.Version,JsonSerializer.SerializeToElement(edited)));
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
        return next.Return==old.Return&&next.Format()!=old.Format()&&next.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal).SequenceEqual(old.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal));
    }
    bool PrepareReorder(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        string id=commit.Changes[0].Target.ObjectId;
        if(!CanReorder(commit.Changes[0].Target)||functions!.ConfirmedCallContract(commit) is not { } source)return false;
        var prior=callContracts[id];
        try
        {
            callContracts[id]=source.Source;var plans=new Dictionary<string,BlueprintInsertion.CallMigration>(StringComparer.Ordinal);
            foreach(var group in commit.Changes.Skip(2).GroupBy(change=>change.Target.ObjectId))
            {
                if(FindScope(group.Key)?.Insertion is not {Relocation.Active:false} insertion||insertion.PrepareCallMigration(group,key=>state.GetValueOrDefault(key)) is not { } plan)return false;
                plans.Add(group.Key,plan);
            }
            var old=new Parser(prior,"<previous-contract>").ParseElement().Signature!;
            var previous=JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{parameters=old.Args.Select(arg=>new{name=arg.Name,type=arg.Type}),returns=old.Return}));
            preparedMigration=(commit.Id,id,previous,plans);return plans.Count!=0;
        }
        finally{callContracts[id]=prior;}
    }
    // Called after the existing exact declaration receipt validator and
    // before durable append. Only the prepared scope is installed on Apply.
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        pending=null;preparedMigration=null;
        if(commit.Changes.Any(change=>!PropertyChangeAllowed(change.Target)))return false;
        if(functions?.IsReorder(commit.Changes[0].Target)==true)return PrepareReorder(commit,state);
        if(commit.Changes.Any(change=>Find(change.Target) is not null&&!CallSignatureAllowed(change.Value)))return false;
        var affected=commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal)
            .Select(FindScope).OfType<Scope>().ToArray();
        if(affected.Length>1||!affected.All(scope=>scope.Relations.ValidateCommit(commit,state)&&
            (scope.Insertion?.ValidateCommit(commit,state,Reserved)??true)&&(scope.Routes?.ValidateCommit(commit,state)??true)))return false;
        if(functions?.BlueprintScope(commit) is { } admitted)
        {
            if(scopes.ContainsKey(admitted.ViewTarget.ObjectId)||affected.Length!=0)return false;
            var observation=admitted.Observation with {CallContracts=callContracts};
            var insertion=BlueprintInsertion.AdmitCreated(observation,admitted.Path,Reserved,nominal);
            pending=(commit.Id,new(admitted.ViewTarget,null,observation,admitted.Path,
                new CompoundTargets(null,[]),insertion,true));
        }
        return true;
    }
    public void ObserveApplied(RevisionCommit commit)
    {
        if(functions?.ConfirmedCallContract(commit) is { } contract)callContracts[contract.Id]=contract.Source;
        if(preparedMigration is { } migration&&migration.Commit==commit.Id)
        {
            foreach(var (id,plan) in migration.Plans)FindScope(id)!.Insertion!.ApplyCallMigration(plan);
            previousReorders[migration.Function]=migration.Previous;preparedMigration=null;
        }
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
            if(scope?.Insertion is { } insertion)
                foreach(string path in insertion.ObserveApplied(commit))Reserve(path);
        }
        foreach(var change in commit.Changes)
            if(BlueprintInsertion.IsCallValue(change.Value)&&Find(change.Target)?.IsCall==true)
            {
                string id=change.Value.GetProperty("feature").GetString()!;
                functions?.MarkCalled(id);
                if(functions?.IsUnbound(id)==true)
                {
                    if(!callSites.TryGetValue(id,out var sites))callSites.Add(id,sites=[]);
                    sites.Add(change.Target);
                }
            }
        closure.Observe(commit,owner=>owner.EndsWith("_Body",StringComparison.Ordinal)&&functions?.IsUnbound(owner[..^5])==true?Signature(owner[..^5]):null);
    }
    public bool CallSignatureAllowed(JsonElement value)
    {
        if(!BlueprintInsertion.IsCallValue(value))return true;
        if(!value.TryGetProperty("feature",out var id)||id.ValueKind!=JsonValueKind.String)return true;
        if(functions?.IsUnbound(id.GetString()!)!=true)return true;
        if(!value.TryGetProperty("signature",out var signature)||signature.ValueKind!=JsonValueKind.String||
            !callContracts.TryGetValue(id.GetString()!,out var source))return false;
        return new Parser(source,"<unbound-call>").ParseElement().Signature!.Format()==signature.GetString();
    }
    public BlueprintInsertion.CallChoice[] CallChoices(BlueprintInsertion? insertion,Func<string,bool> permit)=>
        insertion?.CallChoices(permit).Select(choice=>functions?.IsUnbound(choice.Id)==true?
            choice with{Signature=new Parser(callContracts[choice.Id],"<unbound-call>").ParseElement().Signature!.Format()}:choice).ToArray()??[];
    public bool Valid(RevisionTarget target,JsonElement value)=>IsReorderValue(target)?ValidReorderValue(target,value):Insertion(target)?.Valid(target,value)==true||FindScope(target.ObjectId)?.Routes?.Valid(target,value)==true;
    public BlueprintInsertion.Slot? Find(RevisionTarget target)=>Insertion(target)?.Find(target);
    public BlueprintInsertion.Cell? FindCell(RevisionTarget target)=>Insertion(target)?.FindCell(target);
    public BlueprintInsertion.Binding? FindBinding(RevisionTarget target)=>Insertion(target)?.FindBinding(target);
    public bool HasEnumEdits=>Scopes.Any(scope=>scope.Routes?.HasEnumEdits==true);
    public bool IsEnumEdit(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.FindEnum(target) is not null;
    public bool AllowsEnumTouch(RevisionCommit commit,RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.AllowsEnumTouch(commit,target)==true;
    public bool IsRelocation(RevisionTarget target)=>Insertion(target)?.Relocation.Target==target;
    public bool RelocationConflict(RevisionTarget target,RevisionTarget other)=>target.ObjectId==other.ObjectId&&(IsRelocation(target)||IsRelocation(other));
    public IEnumerable<BlueprintInsertion.SourceRecord> CopyRecords()=>Scopes.SelectMany(scope=>scope.Insertion?.Relocation.Copies??[]);
    public bool IsRoute(RevisionTarget target)=>FindScope(target.ObjectId)?.Routes?.Find(target) is not null;
    public bool IsLocalCreation(RevisionTarget target)=>Insertion(target)?.IsLocalCreation(target)==true;
    public bool IsLocalPresence(RevisionTarget target)=>Insertion(target)?.IsLocalPresence(target)==true;
    public bool IsSerialGroup(RevisionTarget target)=>Insertion(target)?.SerialGroup==target;
    public IEnumerable<BlueprintInsertion.Slot> Slots(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleSlots(id,journal)??[];
    public RevisionTarget? SerialGroup(string id)=>FindScope(id)?.Insertion?.SerialGroup;
    public RevisionValue GroupValue(RevisionTarget target,RevisionJournal journal)=>Insertion(target)!.GroupValue(journal);
    public IEnumerable<BlueprintInsertion.Cell> VisibleCells(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleCells(id,journal)??[];
    public IEnumerable<BlueprintInsertion.Slot> Active(RevisionJournal journal)=>Scopes.SelectMany(scope=>scope.Insertion?.Active(journal)??[]);
    public RevisionValue Presence(BlueprintInsertion.Cell cell,RevisionJournal journal)=>Insertion(cell.Presence)!.Presence(cell,journal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Insertion(target)?.Plan(target,value,journal,Reserved)??FindScope(target.ObjectId)?.Routes?.Plan(target,value,journal);
    public JsonObject? Graph(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.View(journal):null;
    public long? GraphRevision(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.Revision(journal):null;
}
