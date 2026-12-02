using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

// Each registered implementation owns its own graph, version vector and
// admitted insertion/lifecycle slots. A local node/edge ID is never a key
// without the namespace-qualified implementation identity.
internal sealed class BlueprintScopeIndex
{
    internal sealed record Scope(OverlayCompound Compound,string? Path,CompoundTargets Relations,BlueprintInsertion? Insertion)
    {
        public RevisionTarget Group=>new(Compound.ObjectId,Compound.TargetCell);
        public JsonObject View(bool present,RevisionJournal journal)=>Insertion?.View(present,journal)??Compound.View(present);
        // Only structural target versions contribute; normal source edits
        // and changes in other implementations do not alter this counter.
        public long Revision(RevisionJournal journal)=>checked(journal.Get(Group).Version+(Insertion?.StructuralRevision(journal)??0));
    }
    readonly Dictionary<string,Scope> scopes;
    public BlueprintScopeIndex(TargetProjectBaseline baseline,IEnumerable<RevisionTarget> targets)
    {
        var byObject=targets.ToLookup(target=>target.ObjectId,StringComparer.Ordinal);
        scopes=baseline.Graphs().Select(row=>new Scope(row.Compound,row.Path,
            new CompoundTargets(row.Compound,byObject[row.Compound.ObjectId]),
            BlueprintInsertion.Admit(row.Compound,baseline.Reconstruction,row.Path)))
            .ToDictionary(row=>row.Compound.ObjectId,StringComparer.Ordinal);
        // Generated destinations must not alias across scopes, even if
        // their original graphs share a parent directory.
        var paths=scopes.Values.SelectMany(row=>row.Insertion?.Slots(row.Compound.ObjectId)??[]).Select(slot=>slot.Path).ToArray();
        if(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)
            throw new InvalidDataException("Blueprint insertion paths collide");
    }
    public IEnumerable<Scope> Scopes=>scopes.Values;
    public Scope? FindScope(string id)=>scopes.GetValueOrDefault(id);
    public BlueprintInsertion? Insertion(RevisionTarget target)=>FindScope(target.ObjectId)?.Insertion;
    public bool CompoundAvailable(RevisionTarget target,Func<RevisionTarget,RevisionValue> get)=>
        FindScope(target.ObjectId)?.Relations.Available(target,get)??true;
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Insertion(target)?.Available(target,journal)??true;
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target)
    {
        var scope=FindScope(target.ObjectId);
        return scope is null?[]:scope.Relations.Related(target).Concat(scope.Insertion?.Related(target)??[]).ToArray();
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var affected=commit.Changes.Select(change=>change.Target.ObjectId).Distinct(StringComparer.Ordinal)
            .Select(FindScope).OfType<Scope>().ToArray();
        return affected.Length<=1&&affected.All(scope=>scope.Relations.ValidateCommit(commit,state)&&
            (scope.Insertion?.ValidateCommit(commit,state)??true));
    }
    public bool Valid(RevisionTarget target,JsonElement value)=>Insertion(target)?.Valid(target,value)??false;
    public BlueprintInsertion.Slot? Find(RevisionTarget target)=>Insertion(target)?.Find(target);
    public BlueprintInsertion.Cell? FindCell(RevisionTarget target)=>Insertion(target)?.FindCell(target);
    public IEnumerable<BlueprintInsertion.Slot> Slots(string id)=>FindScope(id)?.Insertion?.Slots(id)??[];
    public IEnumerable<BlueprintInsertion.Cell> VisibleCells(string id,RevisionJournal journal)=>FindScope(id)?.Insertion?.VisibleCells(id,journal)??[];
    public IEnumerable<BlueprintInsertion.Slot> Active(RevisionJournal journal)=>Scopes.SelectMany(scope=>scope.Insertion?.Active(journal)??[]);
    public RevisionValue Presence(BlueprintInsertion.Cell cell,RevisionJournal journal)=>Insertion(cell.Presence)!.Presence(cell,journal);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>Insertion(target)?.Plan(target,value,journal);
    public JsonObject? Graph(RevisionTarget target,JsonElement value,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.Group?scope.View(value.GetBoolean(),journal):null;
    public long? GraphRevision(RevisionTarget target,RevisionJournal journal)=>
        FindScope(target.ObjectId) is { } scope&&target==scope.Group?scope.Revision(journal):null;
}
