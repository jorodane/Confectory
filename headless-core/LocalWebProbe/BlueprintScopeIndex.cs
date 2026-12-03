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
        string? Path,CompoundTargets Relations,BlueprintInsertion? Insertion,bool Created=false)
    {
        public string Id=>ViewTarget.ObjectId;
        public JsonObject View(RevisionJournal journal)
        {
            bool present=Created||journal.Get(ViewTarget).Value.GetBoolean();
            return Insertion?.View(present,journal)??(Created?ObservedBlueprint.ParseObject(Observed!.GraphBytes):Compound!.View(present));
        }
        public long Revision(RevisionJournal journal)=>checked(journal.Get(ViewTarget).Version+(Insertion?.StructuralRevision(journal)??0));
        public bool Structural=>Compound is not null||Insertion is not null;
    }
    readonly Dictionary<string,Scope> scopes;
    readonly FunctionCreation? functions;
    readonly Dictionary<string,string> callContracts;
    readonly NominalTypeCatalog? nominal;
    readonly HashSet<string> files=new(StringComparer.OrdinalIgnoreCase),directories=new(StringComparer.OrdinalIgnoreCase);
    (Guid Commit,Scope Scope)? pending;
    public BlueprintScopeIndex(TargetProjectBaseline baseline,IEnumerable<RevisionTarget> targets,FunctionCreation? functions=null)
    {
        this.functions=functions;
        nominal=baseline.Reconstruction?.Selection is not null?baseline.Reconstruction.NominalTypes():null;
        callContracts=baseline.Reconstruction?.CallContracts()??new(StringComparer.Ordinal);
        var byObject=targets.ToLookup(target=>target.ObjectId,StringComparer.Ordinal);
        scopes=baseline.Graphs().Select(row=>
        {
            var compound=row.Compound.Imported is { } observation?row.Compound with {Imported=observation with {CallContracts=callContracts}}:row.Compound;
            return new Scope(new(compound.ObjectId,compound.TargetCell),compound,compound.Imported,row.Path,
                new CompoundTargets(compound,byObject[compound.ObjectId]),
                BlueprintInsertion.Admit(compound,baseline.Reconstruction,row.Path));
        })
            .ToDictionary(row=>row.Id,StringComparer.Ordinal);
        foreach(string path in baseline.Reconstruction?.Files.Keys.AsEnumerable()??[])Reserve(path);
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
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Insertion(target)?.Available(target,journal)??true;
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,RevisionJournal journal)
    {
        var scope=FindScope(target.ObjectId);
        return scope is null?[]:scope.Relations.Related(target).Concat(scope.Insertion?.Related(target,journal.Contains)??[]).ToArray();
    }
    // Called after the existing exact declaration receipt validator and
    // before durable append. Only the prepared scope is installed on Apply.
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        pending=null;
        if(commit.Changes.Any(change=>Find(change.Target) is not null&&!CallSignatureAllowed(change.Value)))return false;
        var affected=commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal)
            .Select(FindScope).OfType<Scope>().ToArray();
        if(affected.Length>1||!affected.All(scope=>scope.Relations.ValidateCommit(commit,state)&&
            (scope.Insertion?.ValidateCommit(commit,state,Reserved)??true)))return false;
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
        if(pending is { } candidate&&candidate.Commit==commit.Id)
        {
            scopes.Add(candidate.Scope.Id,candidate.Scope);
            foreach(var slot in candidate.Scope.Insertion?.Slots(candidate.Scope.Id)??[])Reserve(slot.Path);
        }
        pending=null;
        foreach(string id in commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal))
            if(FindScope(id)?.Insertion is { } insertion)
                foreach(string path in insertion.ObserveApplied(commit))Reserve(path);
        foreach(var change in commit.Changes)
            if(BlueprintInsertion.IsCallValue(change.Value)&&Find(change.Target)?.IsCall==true)
                functions?.MarkCalled(change.Value.GetProperty("feature").GetString()!);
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
    public bool Valid(RevisionTarget target,JsonElement value)=>Insertion(target)?.Valid(target,value)??false;
    public BlueprintInsertion.Slot? Find(RevisionTarget target)=>Insertion(target)?.Find(target);
    public BlueprintInsertion.Cell? FindCell(RevisionTarget target)=>Insertion(target)?.FindCell(target);
    public BlueprintInsertion.Binding? FindBinding(RevisionTarget target)=>Insertion(target)?.FindBinding(target);
    public bool IsSerialGroup(RevisionTarget target)=>Insertion(target)?.SerialGroup==target;
    public IEnumerable<BlueprintInsertion.Slot> Slots(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleSlots(id,journal)??[];
    public RevisionTarget? SerialGroup(string id)=>FindScope(id)?.Insertion?.SerialGroup;
    public RevisionValue GroupValue(RevisionTarget target,RevisionJournal journal)=>Insertion(target)!.GroupValue(journal);
    public IEnumerable<BlueprintInsertion.Cell> VisibleCells(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleCells(id,journal)??[];
    public IEnumerable<BlueprintInsertion.Slot> Active(RevisionJournal journal)=>Scopes.SelectMany(scope=>scope.Insertion?.Active(journal)??[]);
    public RevisionValue Presence(BlueprintInsertion.Cell cell,RevisionJournal journal)=>Insertion(cell.Presence)!.Presence(cell,journal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Insertion(target)?.Plan(target,value,journal,Reserved);
    public JsonObject? Graph(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.View(journal):null;
    public long? GraphRevision(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.ViewTarget?scope.Revision(journal):null;
}
