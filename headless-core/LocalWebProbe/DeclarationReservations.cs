using Confectory.Headless.Core;

// Existing native declaration receipts remain unchanged. A virtual shared
// claim identity composes their distinct exact journal layouts in the
// combined scope; replay rejects name reuse in either direction.
internal sealed class DeclarationReservations(ObjectCreationSpec? objects,FunctionCreation? functions)
{
    public bool Combined=>objects is {Pair:true}&&functions is not null;
    public string[] Anchors=>Combined?[objects!.Anchor,functions!.Anchor]:[];
    public RevisionTarget[] Claims(RevisionTarget target)
    {
        if(!Combined)return [];
        if(functions!.MarkerName(target) is { } name)return [new(functions.ContractTarget(name).ObjectId,"$declaration")];
        return objects!.DeclarationClaims(target);
    }
    public bool Available(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(!Combined)return true;
        bool function=functions!.MarkerName(target) is not null;
        return Claims(target).All(claim=>!contains(new(claim.ObjectId,function?"$declaration":"$contract")));
    }
    public bool Overlaps(RevisionTarget left,RevisionTarget right)=>Claims(left).Intersect(Claims(right)).Any();
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(!Combined)return (objects?.ValidateCommit(commit,state)??true)&&(functions?.ValidateCommit(commit,state)??true);
        var functionMarkers=commit.Changes.Where(change=>functions!.MarkerName(change.Target) is not null).ToArray();
        var objectMarkers=commit.Changes.Where(change=>objects!.MarkerName(change.Target) is not null).ToArray();
        if(functionMarkers.Length!=0)
        {
            // An exact function creation has no object edits; the pair
            // validator's generic "new object name" rule is not applicable
            // to its immutable function contract. Never bypass either
            // validator on a mixed or ordinary commit.
            return functionMarkers is [var marker]&&objectMarkers.Length==0&&
                Available(marker.Target,state.ContainsKey)&&functions!.ValidateCommit(commit,state);
        }
        return objectMarkers.All(marker=>Available(marker.Target,state.ContainsKey))&&
            objects!.ValidateCommit(commit,state)&&functions!.ValidateCommit(commit,state);
    }
}
