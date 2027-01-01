using Confectory.Headless.Core;

// Existing native declaration receipts remain unchanged. A virtual shared
// claim identity composes their distinct exact journal layouts in the
// combined scope; replay rejects name reuse in either direction.
internal sealed class DeclarationReservations(ObjectCreationSpec? objects,FunctionCreation? functions,SemanticDeclarationCreation? semantic=null,KindAuthoring? kinds=null,ContractAuthoring? contracts=null,BlueprintScopeIndex? blueprints=null,NativeViewSettings? views=null,NativePresentation? presentation=null,TypedDataCatalog.OwnedTreeAuthoring? owned=null,MixedAuthoredSave? mixed=null)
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
        if(functions?.ProviderMarker(target) is not null)return functions.ProviderClaims(target);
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
        if(functions?.WidgetCommit(commit,state)==false)return false;
        if(owned?.AllowsIndependent(commit,objects,presentation)==false||functions?.PrivateSlots?.AllowsIndependent(commit,presentation)==false)return false;
        if(commit.Changes is [var ownValue]&&PrivateOwnerStructure.IsValue(ownValue.Target))return commit.WorkerOrigin is null&&state.ContainsKey(ownValue.Target)&&functions?.PrivateSlots?.Structure.ValidValue(ownValue.Target,ownValue.Value)==true;
        if(functions?.PrivateSlots?.Handles(commit)==true)
            return commit.Changes.Where(change=>PrivateSlotCopy.Target(change.Target)).All(change=>Available(change.Target,state.ContainsKey))&&
                functions.PrivateSlots.ValidateCommit(commit,state,owner=>ValidateCommit(owner,state));
        if(commit.Changes.Any(change=>TypedPackTransfer.IsTarget(change.Target)))return semantic?.TypedTransfer?.Validate(commit,state)==true;
        if(semantic?.TypedTransfer?.Validate(commit,state)==false)return false;
        if(semantic?.HasNativeGroups==true&&
            !(commit.Changes[0].Target.FieldId==SemanticDeclarationCreation.Presence&&SemanticDeclarationCreation.GroupShape(commit.Changes.Select(change=>change.Target)))&&
            commit.Changes.Any(change=>semantic.BlocksNativeEdit(change.Target)))return false;
        if(commit.Changes.Any(change=>ObjectCreationSpec.RemovalTarget(change.Target)))
            return objects?.ValidateWidgetRemoval(commit,state)==true;
        if(commit.Changes.Any(change=>objects?.WidgetRemoved(change.Target.ObjectId)==true))return false;
        if(owned?.Handles(commit)==true||commit.Changes.Any(change=>TypedDataCatalog.OwnedTreeAuthoring.Special(change.Target)))
            return owned is not null&&commit.Changes.All(change=>objects?.Lifetime?.Active(change.Target.ObjectId)!=false&&semantic?.Retired(change.Target.ObjectId)!=true)&&owned.ValidateCommit(commit,state,tail=>
                mixed?.OwnedTailProof(commit,tail,state)==true&&tail.Changes.All(change=>ValidateCommit(tail with{Changes=[change]},state)));
        if(presentation?.InlineFrame(commit)==true)
            return objects!=null&&commit.Changes.All(c=>objects.Lifetime?.Active(c.Target.ObjectId)!=false&&Available(c.Target,state.ContainsKey))&&
                presentation.ValidateInline(commit,state);
        if(presentation!=null&&commit.Changes.Any(c=>presentation.LanguageMetadata(c.Target))){
            var data=commit.Changes.Where(c=>!presentation.LanguageMetadata(c.Target)).ToArray();
            return commit.Changes.All(c=>objects?.Lifetime?.Active(c.Target.ObjectId)!=false)&&presentation.ValidateCommit(commit,state)&&
                (data.Length==0||ValidateCommit(commit with{Changes=data},state));
        }
        // Exact native presentation receipts are not schema data edits.
        // Preserve the native owner/lifetime boundary, then validate only
        // the single admitted target; never let arbitrary fields bypass
        // the ordinary object/schema validator.
        if(presentation is not null&&commit.Changes.Any(change=>presentation.Target(change.Target)))
            return commit.Changes is [var display]&&objects?.Lifetime?.Active(display.Target.ObjectId)!=false&&presentation.ValidateCommit(commit,state);
        if(views?.IsCreation(commit)==true||views is not null&&commit.Changes.Any(change=>views.Target(change.Target)))return views.ValidateCommit(commit,state,objects);
        if(contracts?.Handles(commit)==true)return contracts.ValidateCommit(commit,state);
        if(functions?.IsReorder(commit.Changes[0].Target)==true)return blueprints?.ValidReorderReceipt(commit,state)==true;
        // An existing function ID is also a syntactically valid object name.
        // Accept only its exact two-field typed recipe + regenerated graph.
        if(functions?.IsRewire(commit.Changes[0].Target)==true)return functions.ExactRewire(commit,state);
        if(functions?.IsContractEdit(commit.Changes[0].Target)==true)return functions.ValidateCommit(commit,state);
        if(kinds is not null)
        {
            if(commit.Changes.Any(change=>kinds.Marker(change.Target) is not null))
                return kinds.ValidateCreation(commit,state);
            if(commit.Changes.Any(change=>kinds.IsMemberTarget(change.Target)))
                return commit.Changes is [var edit]&&kinds.ValidEdit(edit.Target,edit.Value)&&
                    !kinds.InUse(edit.Target,edit.Value,()=>state.Keys,t=>state[t].Value);
            if(commit.Changes.Any(change=>change.Target.FieldId.StartsWith("kind:create:",StringComparison.Ordinal)||
                change.Target.FieldId==KindAuthoring.Members||change.Target.FieldId=="$declaration"&&change.Value.ValueKind==System.Text.Json.JsonValueKind.String&&change.Value.GetString()=="kind:enum"))return false;
        }
        if(ObjectCreationSpec.CopyTarget(commit.Changes[0].Target))
            return objects!=null&&commit.Changes.All(c=>Available(c.Target,state.ContainsKey))&&objects.ValidateCommit(commit,state);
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
        if(commit.Changes.Any(change=>functions?.ProviderMarker(change.Target) is not null))
            return functions?.ProviderMarker(commit.Changes[0].Target) is not null&&Available(commit.Changes[0].Target,state.ContainsKey)&&functions.ValidateCommit(commit,state);
        var functionMarkers=commit.Changes.Where(change=>functions?.MarkerName(change.Target) is not null).ToArray();
        var objectMarkers=commit.Changes.Where(change=>objects?.MarkerName(change.Target) is not null).ToArray();
        if(functionMarkers.Length!=0)
        {
            // An exact function creation has no object edits; the pair
            // validator's generic "new object name" rule is not applicable
            // to its immutable function contract. Never bypass either
            // validator on a mixed or ordinary commit.
            if(functionMarkers.Length==2)return objectMarkers.Length==0&&functionMarkers.All(m=>Available(m.Target,state.ContainsKey))&&
                functions!.ValidPanel(commit,state);
            return functionMarkers is [var marker]&&objectMarkers.Length==0&&
                Available(marker.Target,state.ContainsKey)&&functions!.ValidateCommit(commit,state);
        }
        return objectMarkers.All(marker=>Available(marker.Target,state.ContainsKey))&&
            (objects?.ValidateCommit(commit,state)??true)&&(functions?.ValidateCommit(commit,state)??true);
    }
}
