using Confectory.Headless.Core;

// Existing native declaration receipts remain unchanged. A virtual shared
// claim identity composes their distinct exact journal layouts in the
// combined scope; replay rejects name reuse in either direction.
internal sealed class DeclarationReservations(ObjectCreationSpec? objects,FunctionCreation? functions,SemanticDeclarationCreation? semantic=null,KindAuthoring? kinds=null,ContractAuthoring? contracts=null,BlueprintScopeIndex? blueprints=null,NativeViewSettings? views=null)
{
    public bool Combined=>objects is {Pair:true}&&functions is not null||semantic is not null||kinds is not null||contracts is not null||views?.Anchor is not null;
    public string[] Anchors=>Combined?new[]{objects?.Anchor,functions?.Anchor,semantic?.Anchor,kinds?.Anchor,contracts?.Anchor,views?.Anchor}.OfType<string>().Distinct(StringComparer.Ordinal).ToArray():[];
    public RevisionTarget[] Claims(RevisionTarget target)
    {
        if(!Combined)return [];
        if(views?.Marker(target) is not null)return views.Claims(target);
        if(contracts?.Marker(target) is not null)return contracts.Claims(target);
        if(kinds?.Marker(target) is not null)return kinds.Claims(target);
        if(semantic?.Marker(target) is not null)return semantic.Claims(target);
        if(functions?.MarkerName(target) is { } name)return [new(functions.ContractTarget(name).ObjectId,"$declaration")];
        return objects?.DeclarationClaims(target)??[];
    }
    public bool Available(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(!Combined)return true;
        return Claims(target).All(claim=>!contains(new(claim.ObjectId,"$declaration"))&&!contains(new(claim.ObjectId,"$contract")));
    }
    public bool Overlaps(RevisionTarget left,RevisionTarget right)=>Claims(left).Intersect(Claims(right)).Any();
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(semantic?.HasNativeGroups==true&&
            !(commit.Changes[0].Target.FieldId==SemanticDeclarationCreation.Presence&&SemanticDeclarationCreation.GroupShape(commit.Changes.Select(change=>change.Target)))&&
            commit.Changes.Any(change=>semantic.BlocksNativeEdit(change.Target)))return false;
        if(views?.IsCreation(commit)==true||views is not null&&commit.Changes.Any(change=>views.Target(change.Target)))return views.ValidateCommit(commit,state,objects);
        if(contracts?.Handles(commit)==true)return contracts.ValidateCommit(commit,state);
        if(functions?.IsReorder(commit.Changes[0].Target)==true)return blueprints?.ValidReorderReceipt(commit,state)==true;
        if(functions?.IsContractEdit(commit.Changes[0].Target)==true)return functions.ValidateCommit(commit,state);
        if(kinds is not null)
        {
            if(commit.Changes.Any(change=>kinds.Marker(change.Target) is not null))
                return kinds.ValidateCreation(commit,state);
            if(commit.Changes.Any(change=>kinds.IsMemberTarget(change.Target)))
                return commit.Changes is [var edit]&&kinds.ValidEdit(edit.Target,edit.Value);
            if(commit.Changes.Any(change=>change.Target.FieldId.StartsWith("kind:create:",StringComparison.Ordinal)||
                change.Target.FieldId==KindAuthoring.Members||change.Target.FieldId=="$declaration"&&change.Value.ValueKind==System.Text.Json.JsonValueKind.String&&change.Value.GetString()=="kind:enum"))return false;
        }
        if(semantic is not null)
        {
            if(commit.Changes.Any(change=>semantic.Marker(change.Target) is not null))
                return semantic.ValidateCreation(commit,state);
            if(commit.Changes.Any(change=>SemanticDeclarationCreation.IsMetadata(change.Target)))
                return SemanticDeclarationCreation.GroupShape(commit.Changes.Select(change=>change.Target))?semantic.ValidateGroup(commit,state):commit.Changes is [var edit]&&semantic.ValidMetadata(edit.Target,edit.Value)&&
                    (state.ContainsKey(edit.Target)||semantic.CanCreateFolder(edit.Target,edit.Value)||semantic.CanCreateRelation(edit.Target,edit.Value)||semantic.CanCreatePresence(edit.Target,edit.Value)||semantic.CanCreateParent(edit.Target,edit.Value));
            if(commit.Changes.Any(change=>change.Target.FieldId.StartsWith("semantic:create:",StringComparison.Ordinal)||
                change.Target.FieldId is SemanticDeclarationCreation.Description or SemanticDeclarationCreation.Group||
                change.Target.FieldId=="$declaration"&&change.Value.ValueKind==System.Text.Json.JsonValueKind.String&&change.Value.GetString()!.StartsWith("semantic:",StringComparison.Ordinal)))return false;
        }
        if(!Combined)return (objects?.ValidateCommit(commit,state)??true)&&(functions?.ValidateCommit(commit,state)??true);
        var functionMarkers=commit.Changes.Where(change=>functions?.MarkerName(change.Target) is not null).ToArray();
        var objectMarkers=commit.Changes.Where(change=>objects?.MarkerName(change.Target) is not null).ToArray();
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
            (objects?.ValidateCommit(commit,state)??true)&&(functions?.ValidateCommit(commit,state)??true);
    }
}
