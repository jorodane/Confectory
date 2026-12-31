using System.Text.Json;
using Confectory.Headless.Core;

// Compose only already admitted semantic commands and exact C# source
// targets. No raw declaration text, new file target, ABI mutation, or
// operation that rewrites an existing authored implementation contract.
internal sealed class MixedAuthoredSave
{
    public const string GraphKind="graph",DataKind="data",PrivateKind="private",PrivateGraphKind="private-graph",OwnedKind="owned-tree",SharedBodiesKind="information-bodies";
    readonly HashSet<RevisionTarget> bodies, capturedBodies;
    readonly Dictionary<RevisionTarget,(string Owner,string Feature)> sharedBodyOwners;
    readonly BlueprintScopeIndex graphs;
    readonly TypedDataCatalog? typed;
    readonly FunctionCreation? functions;
    readonly SemanticDeclarationCreation? semantic;
    readonly TargetBodySpec? targetBodies;
    public MixedAuthoredSave(TargetProjectBaseline baseline,BlueprintScopeIndex graphs,TypedDataCatalog? typed,FunctionCreation? functions,SemanticDeclarationCreation? semantic=null,TargetBodySpec? targetBodies=null)
    {
        this.graphs=graphs;this.typed=typed;this.functions=functions;this.semantic=semantic;this.targetBodies=targetBodies;
        capturedBodies=(baseline.Reconstruction?.AuthoredTargets()??[]).Where(source=>source.Node is null&&source.Target.FieldId.StartsWith("body:",StringComparison.Ordinal))
            .Select(source=>source.Target).ToHashSet();
        bodies=capturedBodies.Where(target=>target.FieldId=="body:common").ToHashSet();
        sharedBodyOwners=typed?.CaptureSharedBodyOwners(bodies)??[];
    }
    public bool Body(RevisionTarget target)=>bodies.Contains(target)&&graphs.FindScope(target.ObjectId) is null;
    public string? BodyOwner(RevisionTarget target)=>Body(target)&&sharedBodyOwners.TryGetValue(target,out var owned)&&
        semantic is not null&&!semantic.Retired(owned.Owner)&&!semantic.Retired(owned.Feature)&&!semantic.BlocksNativeEdit(target)&&
        semantic.TypedTransfer?.Destination(owned.Owner) is null&&semantic.TypedTransfer?.Destination(owned.Feature) is null&&
        graphs.TargetGraphs.MayWrite(target)?owned.Owner:null;
    public bool OwnedSpecializedBody(RevisionTarget target)=>capturedBodies.Contains(target)&&
        targetBodies?.Find(target) is {Captured:true}&&graphs.FindScope(target.ObjectId) is null;
    public bool OwnedBody(RevisionTarget target)=>Body(target)||OwnedSpecializedBody(target);
    public bool OwnedMarker(RevisionTarget target)=>typed?.OwnedTrees?.Marker(target) is not null;
    // Existing semantic relation between actual category/concept nodes.
    // No relation to an object/owned schema, new declaration, or guessed
    // code dependency can enter this structural group.
    public bool OwnedRelation(RevisionTarget target)=>SemanticDeclarationCreation.IsRelation(target)&&
        semantic?.IsKnown(target.ObjectId)==true&&semantic.IsKnown(SemanticDeclarationCreation.RelationDestination(target));
    bool OwnedGroup(RevisionTarget[] keys)=>keys.Length is >=2 and <=5&&OwnedMarker(keys[0])&&
        keys.Distinct().Count()==keys.Length&&keys.Skip(1).All(key=>key.ObjectId!=keys[0].ObjectId)&&
        keys.Skip(1).Any(OwnedBody)&&keys.Skip(1).All(key=>OwnedBody(key)||OwnedRelation(key))&&keys.Count(OwnedRelation)<=1&&
        keys.Where(OwnedRelation).All(edge=>keys.Where(OwnedBody).All(body=>edge.ObjectId!=body.ObjectId));
    // Every specialized body retains its own admitted presence guard.
    // The group never creates a specialized body or toggles target
    // lifecycle. Validate the exact ordinary receipt for each captured
    // body against the same pre-state, not an aggregate bypass.
    public bool ValidateTargetBodies(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(targetBodies is null)return true;
        if(commit.Changes.Length<2||!OwnedMarker(commit.Changes[0].Target)||Kind(Primary(commit))!=OwnedKind)return targetBodies.ValidateCommit(commit,state);
        return commit.Changes.Where(change=>targetBodies.Find(change.Target) is not null||targetBodies.FindPresence(change.Target) is not null).All(change=>
            OwnedSpecializedBody(change.Target)&&state.ContainsKey(change.Target)&&targetBodies.ValidateCommit(commit with{Changes=[change]},state));
    }
    // Called only after the owned-tree validator has identified its exact
    // native prefix receipt. A literal source change is a positive proof
    // that no reference to newly shaped private Information was inserted.
    public bool OwnedTailProof(RevisionCommit full,RevisionCommit tail,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var primary=Primary(full);
        return full.WorkerOrigin is null&&OwnedGroup(primary)&&tail.Changes.Select(change=>change.Target).SequenceEqual(primary.Skip(1))&&
            tail.Changes.All(change=>state.TryGetValue(change.Target,out var current)&&!JsonElement.DeepEquals(current.Value,change.Value)&&
                (OwnedBody(change.Target)?LiteralBody(change.Value)&&LiteralBody(current.Value)&&graphs.PropertyChangeAllowed(change.Target)&&graphs.TargetGraphs.MayWrite(change.Target):
                    OwnedRelation(change.Target)&&semantic!.ValidMetadata(change.Target,change.Value)));
    }
    internal static bool LiteralBody(JsonElement value)=>value.ValueKind==JsonValueKind.String&&ClosedContractProof.LiteralBody(value.GetString()!);
    public bool Graph(RevisionTarget target)=>graphs.FindScope(target.ObjectId) is {Structural:true} scope&&
        (scope.Compound is not null&&target==scope.ViewTarget||scope.Insertion?.FindCell(target)?.IsCompound==true);
    public bool PrivateInsertion(RevisionTarget target)=>functions?.PrivateSlots?.ActiveOwner(target.ObjectId) is not null&&
        graphs.FindScope(target.ObjectId) is {Structural:true}&&graphs.Find(target)?.AllowsCompound==true;
    public bool PrivateGraph(RevisionTarget target)=>functions?.PrivateSlots?.ActiveOwner(target.ObjectId) is not null&&(Graph(target)||PrivateInsertion(target));
    bool PrivateGraphGroup(RevisionTarget[] keys)=>keys is [var graph,var data]&&PrivateGraph(graph)&&
        functions?.PrivateSlots?.ActiveOwner(graph.ObjectId)==data.ObjectId&&functions.PrivateSlots.OwnerValue(data);
    public bool Data(RevisionTarget target)=>typed?.IsGroup(target)==true&&typed.Find(target) is {IsDefault:false,RawRoot:false};
    // Body-only groups are exact directly owned Information siblings.
    // Other existing mixed groups require their native structural root.
    // Neither shape introduces a new ABI or target.
    public string? Kind(IEnumerable<RevisionTarget> targets)
    {
        var keys=targets.ToArray();
        if(functions?.PrivateSlots?.MixedPrimary(keys)==true)return PrivateKind;
        if(PrivateGraphGroup(keys))return PrivateGraphKind;
        if(OwnedGroup(keys))return OwnedKind;
        if(keys.Length is <2 or >8||keys.Select(key=>key.ObjectId).Distinct(StringComparer.Ordinal).Count()!=keys.Length)return null;
        var roots=keys.Where(key=>!Body(key)).ToArray();
        if(roots.Length==0)return BodyOwner(keys[0]) is { } owner&&keys.All(key=>BodyOwner(key)==owner)?SharedBodiesKind:null;
        if(roots is not [var root])return null;
        return Graph(root)?GraphKind:Data(root)?DataKind:null;
    }
    public RevisionTarget[] Primary(IEnumerable<RevisionTarget> targets)
    {
        var keys=targets.ToArray();
        if(typed is null)return keys;
        if(keys.Length>1&&OwnedMarker(keys[0]))
            return [keys[0],..keys.Skip(1).Where(key=>key.ObjectId!=keys[0].ObjectId)];
        var members=keys.Where(Data).SelectMany(typed.Related).ToHashSet();
        if(keys.Length>2&&PrivateInsertion(keys[0]))
            return keys.Where(key=>!members.Contains(key)&&(key==keys[0]||key.ObjectId!=keys[0].ObjectId)).ToArray();
        return keys.Where(key=>!members.Contains(key)).ToArray();
    }
    RevisionTarget[] Primary(RevisionCommit commit)=>Primary(commit.Changes.Select(change=>change.Target));
    bool PrivateGraphProof(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var primary=Primary(commit);if(!PrivateGraphGroup(primary)||commit.WorkerOrigin is not null||!state.ContainsKey(primary[1]))return false;
        var first=commit.Changes[0];
        // Exactly one graph native receipt first, followed by one existing
        // owner scalar or entire typed root receipt. Only compound insertion
        // (not arbitrary call, branch, or authored graph replacement).
        if(PrivateInsertion(first.Target)&&!CompoundValue(first.Value))return false;
        var owner=commit.Changes.Where(change=>change.Target.ObjectId==primary[1].ObjectId).ToArray();
        return owner.Length>0&&commit.Changes.Skip(commit.Changes.Length-owner.Length).SequenceEqual(owner)&&
            (typed!.IsGroup(primary[1])||owner.Length==1)&&typed.OwnedTrees?.Handles(commit with{Changes=owner})!=true&&
            typed.ValidateCommit(commit with{Changes=owner},state);
    }
    static bool CompoundValue(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("kind",out var kind)&&
        kind.ValueKind==JsonValueKind.String&&kind.GetString()=="compound";
    bool Proof(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        commit.WorkerOrigin is null&&commit.Changes.Where(change=>Body(change.Target)).All(change=>
            state.ContainsKey(change.Target)&&change.Value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(change.Value.GetString()!)&&
            graphs.PropertyChangeAllowed(change.Target)&&graphs.TargetGraphs.MayWrite(change.Target));
    public bool ValidateGraphs(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Changes.Length>2&&functions?.IsRewire(commit.Changes[0].Target)==true)
            return commit.Changes.Skip(2*functions.FlowPairs(commit.Changes).Count()).All(c=>typed?.Find(c.Target) is {IsDefault:false,RawRoot:false} e&&
                !typed.IsGrouped(c.Target)&&e.Contract.Kind=="general"&&e.Contract.Type is "int" or "bool" or "string" or "long" or "float" or "double")&&
                graphs.ValidateCommit(commit,state);
        if(Kind(Primary(commit))==PrivateGraphKind)
            return PrivateGraphProof(commit,state)&&graphs.ValidateCommit(commit with{Changes=commit.Changes.Where(change=>change.Target.ObjectId==commit.Changes[0].Target.ObjectId).ToArray()},state);
        // Keep the existing one-target and ordinary nonmixed paths hot.
        if(commit.Changes.Length<2||!commit.Changes.Any(change=>Body(change.Target)))return graphs.ValidateCommit(commit,state);
        var kind=Kind(Primary(commit));
        if(kind is null)
            return !(commit.WorkerOrigin is null&&commit.Changes.All(change=>Body(change.Target)))&&graphs.ValidateCommit(commit,state);
        if(!Proof(commit,state))return false;
        // Existing graph validator expects an exact graph-only receipt.
        // Its native lowering still checks the complete candidate topology
        // and all current bindings. Every other target is a distinct,
        // already-existing approved common-body target, validated above
        // and by the ordinary composed declaration/source validators.
        return graphs.ValidateCommit(kind==GraphKind?commit with{Changes=commit.Changes.Where(change=>!Body(change.Target)).ToArray()}:commit,state);
    }
    public bool ValidateTyped(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(typed is null||functions?.PrivateSlots?.MixedVerified(commit)==true)return true;
        if(Kind(Primary(commit))==PrivateGraphKind)return PrivateGraphProof(commit,state);
        if(commit.Changes.Length<2||!commit.Changes.Any(change=>Body(change.Target)))return typed.ValidateCommit(commit,state);
        var kind=Kind(Primary(commit));
        if(kind!=DataKind)return typed.ValidateCommit(commit,state);
        // Typed root planner must still match every derived leaf in order.
        // Exclude only exact, separately proven captured source receipts.
        return Proof(commit,state)&&typed.ValidateCommit(commit with{Changes=commit.Changes.Where(change=>!Body(change.Target)).ToArray()},state);
    }
    public RevisionChange[]? PlanGraph(RevisionTarget target,JsonElement value,RevisionJournal journal)
    {
        if(PrivateInsertion(target))return CompoundValue(value)?graphs.Plan(target,value,journal):null;
        if(!Graph(target)||value.ValueKind is not(JsonValueKind.True or JsonValueKind.False))return null;
        if(graphs.FindCell(target) is not null)return graphs.Plan(target,value,journal);
        // An imported compound's original presence already lives in the
        // journal; its existing relation and native graph validator own
        // the candidate proof.
        if(!journal.Contains(target)||JsonElement.DeepEquals(journal.Get(target).Value,value))return null;
        return [new(target,journal.Get(target).Version,value)];
    }
    public JsonElement? Previous(RevisionHistoryChange change)=>
        change.Before?.Value??(Graph(change.Target)&&graphs.FindCell(change.Target) is not null&&change.After.Version==1&&
            change.After.Value.ValueKind==JsonValueKind.False?JsonSerializer.SerializeToElement(true):null);
}
