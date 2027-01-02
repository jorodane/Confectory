using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class WidgetLayouts
{
    // The journal retains the fields and declaration claim. Suppress only live
    // membership, so the inverse restores the identical objects and bindings.
    readonly Dictionary<string,(string Schema,bool Caption,bool Responsive,bool Fitted)> removedWidgets=new(StringComparer.Ordinal);
    internal bool Removed(string id)=>removedWidgets.ContainsKey(id);
    internal IEnumerable<string> RemovedIds=>removedWidgets.Keys;
    internal string? WidgetParent(string id,Func<RevisionTarget,RevisionValue?> get)=>
        io.ContainsKey(id)?null:Children(get).Single(group=>group.Contains(id)).Key;
    internal void SetMembership(string id,bool restore)
    {
        if(io.Remove(id,out var type)){removedWidgets.Add(id,(type,false,false,false));return;}
        if(restore&&removedWidgets.TryGetValue(id,out var old)&&IsIO(old.Schema)){
            io.Add(id,old.Schema);removedWidgets.Remove(id);return;
        }
        if(restore){
            var widget=removedWidgets[id];
            TrackCopy(id,widget.Schema,true,widget.Caption,widget.Responsive,widget.Fitted);
            removedWidgets.Remove(id);
        }else{
            removedWidgets.Add(id,(ids[id],CaptionedButtons.Contains(id),Responsive.Contains(id),Fitted.Contains(id)));
            TrackCopy(id,ids[id],false,false);
        }
    }

    internal bool CanRemove(string[] members,Func<RevisionTarget,RevisionValue?> get)
    {
        // Validate the surviving UIOrder graph, in particular incoming
        // SourceUI and PressedBinding links. Never traverse those as ownership.
        var removed=members.ToHashSet(StringComparer.Ordinal);
        if(removed.Any(io.ContainsKey)){
            foreach(string button in ids.Where(p=>p.Value==Button).Select(p=>p.Key)
                .Concat(removedWidgets.Where(p=>p.Value.Schema==Button).Select(p=>p.Key)))
                foreach(string key in new[]{"InputAction","SoundCue"})
                    if(get(new(button,key))?.Value.GetString() is {} link&&removed.Contains(link))return false;
            return true;
        }
        if(NestedOnly)
            foreach(var (button,prior) in removedWidgets)
                if(prior.Schema==Button&&removed.Contains(get(new(button,"Panel"))!.Value.GetProperty("$ref").GetString()!))return false;
        foreach(var (id,kind) in ids){
            if(removed.Contains(id))continue;
            var field=kind switch{Embed=>"SourceUI",Press=>"Button",Button=>"Panel",_=>null};
            if(field!=null&&removed.Contains(ReferenceValue(get(new(id,field))!.Value).GetProperty("$ref").GetString()!))return false;
        }
        return true;
    }
}

internal sealed partial class SemanticDeclarationCreation
{
    internal bool WidgetLinked(string id)=>nativeViews?.ActiveBindingsFor(id).Length>0||
        incident.TryGetValue(id,out var links)&&links.Count!=0||BlocksNativeEdit(new(id,Presence));
}

internal sealed partial class TypedDataCatalog
{
    readonly HashSet<string> externalWidgetTypes=new(StringComparer.Ordinal);
    internal bool ManagedWidget(string id,string schema)=>createdObjects.GetValueOrDefault(id)==schema&&!externalWidgetTypes.Contains(schema);
}

internal sealed partial class ObjectCreationSpec
{
    internal const string WidgetRemovalPrefix="$widget-remove:";
    internal static bool RemovalTarget(RevisionTarget target)=>target.FieldId?.StartsWith(WidgetRemovalPrefix,StringComparison.Ordinal)==true;
    internal CopyReceipt? LastRemoval {get;private set;}
    internal bool WidgetRemoved(string id)=>typed?.Widgets?.Removed(id)==true;
    internal RevisionTarget[]? RemovalTargets(string root,long revision,Func<RevisionTarget,RevisionValue?> get,bool batch=false)
    {
        if(!NominalAuthoring||typed?.Widgets is not {} widgets)return null;
        string[]? tree;
        if(batch){
            // A multi-root inverse must name every original destination and
            // only those destinations. A Redo renews that exact receipt.
            if(LastCopy is not {} receipt||receipt.Revision!=revision||!receipt.Targets.All(NewWidget))return null;
            tree=receipt.Targets.Select(t=>Id(t.FieldId.Split(':')[2])).ToArray();
            if(tree[0]!=root)return null;
        }else tree=widgets.IOType(root)!=null?[root]:widgets.CopyTree(root,get);
        if(tree==null)return null;
        foreach(string id in tree)
        {
            // Source-declared objects can have uninspectable code consumers.
            // Only declarations issued by this project's creation journal qualify.
            if(widgets.Game?.CopiedButton(id)==true&&widgets.CopyType(id)==WidgetLayouts.Button){
                if(Lifetime?.HasIncoming(id)==true||CopySemantics?.WidgetLinked(id)==true)return null;
                continue;
            }
            if(get(new(id,Claim))?.Value.GetString() is not {} key||!IsReuse(key)||Id(key)!=id||
                (widgets.IOType(id)??widgets.CopyType(id)) is not {} type||SchemaFor(key)!=type||!typed.ManagedWidget(id,type)||
                Lifetime?.HasIncoming(id)==true||CopySemantics?.WidgetLinked(id)==true)return null;
        }
        if(!widgets.CanRemove(tree,get))return null;
        string prefix=WidgetRemovalPrefix+revision.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return tree.Select((id,index)=>new RevisionTarget(id,prefix+(index==0?batch?":batch":":root":":child"))).ToArray();
    }
    internal bool ValidateWidgetRemoval(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.WorkerOrigin!=null)return false;
        bool restore=commit.Changes[0].Value.ValueKind==JsonValueKind.True;
        if(!restore&&commit.Changes[0].Target.FieldId.EndsWith(":batch",StringComparison.Ordinal)&&LastCopy?.Author!=commit.Author)return false;
        var expected=restore?
            LastRemoval is {} last&&last.Revision==commit.Revision-1&&last.Author==commit.Author?last.Targets:null:
            RemovalTargets(commit.Changes[0].Target.ObjectId,commit.Revision-1,t=>state.GetValueOrDefault(t),commit.Changes[0].Target.FieldId.EndsWith(":batch",StringComparison.Ordinal));
        return expected!=null&&expected.SequenceEqual(commit.Changes.Select(c=>c.Target))&&
            commit.Changes.All(c=>WidgetRemoved(c.Target.ObjectId)==restore&&c.BaseVersion==(restore?1:0)&&
                c.Value.ValueKind==(restore?JsonValueKind.True:JsonValueKind.False));
    }
    void ObserveRemoval(RevisionCommit commit)
    {
        bool restore=commit.Changes[0].Value.GetBoolean();
        foreach(var c in commit.Changes){
            var widgets=typed!.Widgets!;
            if(widgets.Game?.CopiedButton(c.Target.ObjectId)==true)widgets.Game.SetButtonActive(c.Target.ObjectId,restore);
            widgets.SetMembership(c.Target.ObjectId,restore);
        }
        if(restore&&commit.Changes[0].Target.FieldId.EndsWith(":batch",StringComparison.Ordinal))
            LastCopy=LastCopy! with{Revision=commit.Revision};
        LastRemoval=restore?null:new(commit.Author,commit.Revision,commit.Changes.Select(c=>c.Target).ToArray());
    }
}

internal sealed partial class TargetCollaborationProbe
{
    long? RemovalUndo(Role role)=>WidgetOwner(role)&&CopyAccess(role)&&creation!.LastRemoval is {} last&&
        last.Author==role.Name&&last.Revision==journal.Revision?last.Revision:null;
    RevisionValue? RemovalRead(RevisionTarget t)=>journal.Contains(t)?journal.Get(t):null;
    GroupUndoPlan? RemovalPlan(Session author,TargetBasis[] group)
    {
        if(!WidgetOwner(author.Role)||group.Any(item=>!author.Role.Read.Contains(item.Id)||!objectFields.ContainsKey(item.Id)))return null;
        bool restore=group[0].Version==1;
        if(!restore&&group[0].Field.EndsWith(":batch",StringComparison.Ordinal)&&CopyUndo(author.Role)==null)return null;
        var expected=restore?RemovalUndo(author.Role)!=null?creation!.LastRemoval!.Targets:null:
            creation!.RemovalTargets(group[0].Id,journal.Revision,RemovalRead,group[0].Field.EndsWith(":batch",StringComparison.Ordinal));
        if(expected==null||!group.SequenceEqual(expected.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,restore?1:0))))return null;
        return new(group,group.Select(t=>new TargetBasis(t.Id,SemanticDeclarationCreation.Presence,0)).ToArray(),
            expected.Select(t=>new RevisionChange(t,restore?1:0,JsonSerializer.SerializeToElement(restore))).ToArray());
    }
    IResult WidgetRemovalPreview(Session author,FinderCopyRequest request)
    {
        if(!WidgetOwner(author.Role)||!CopyAccess(author.Role))return Results.StatusCode(403);
        if(request.Ids is not [var root]||string.IsNullOrEmpty(root)||!author.Role.Read.Contains(root)||
            creation!.RemovalTargets(root,journal.Revision,RemovalRead,request.Batch) is not {} targets||
            CopyPlan(author,targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,0)).ToArray()) is not {} plan)
            return Results.Conflict(new{error="삭제할 수 없습니다. 프로젝트에서 만든 위젯과 자손만 선택하세요. 원본 문서·외부 참조와 연결된 항목은 보호됩니다. 한 번에 최대 32개까지 삭제할 수 있습니다."});
        return Results.Json(new{targets=plan.Targets,basis=plan.Basis,values=plan.Inverse.Select(c=>c.Value),
            parent=Widgets!.WidgetParent(root,RemovalRead),names=targets.Select(t=>journal.Get(new(t.ObjectId,"Name")).Value.GetString()),revision=journal.Revision});
    }
    IResult SubmitWidgetRemoval(Session author,Proposal p,RevisionChange[] requested,Guid id)
    {
        if(CopyPlan(author,requested.Select(c=>new TargetBasis(c.Target.ObjectId,c.Target.FieldId,c.BaseVersion)).ToArray()) is not {} plan||
            !SameChanges(requested,plan.Inverse))
        {Cancel(p);return Results.Conflict(new{error="위젯 또는 참조가 변경되었습니다. 초안을 유지합니다."});}
        // The independently managed resource ledger can advance even when
        // no project edit intervenes. Do not restore a dangling media reference.
        if(p.UndoRevision!=null)
            foreach(var c in requested){
                var audio=new RevisionTarget(c.Target.ObjectId,"Sound");
                if(journal.Contains(audio)&&WidgetLayouts.Sound(journal.Get(audio).Value) is {} wave&&Resources(false)?.VerifyWave(wave)!=true){
                    Cancel(p);return Results.Conflict(new{error="원래 소리 자료를 확인할 수 없어 복원하지 않았습니다."});
                }
                var target=new RevisionTarget(c.Target.ObjectId,"Image");
                if(!journal.Contains(target))continue;
                var image=journal.Get(target).Value;
                if(!Widgets!.SpriteLink(image)&&WidgetLayouts.Picture(image) is {} picture&&Resources(false)?.VerifyPictures([picture])!=true){
                    Cancel(p);return Results.Conflict(new{error="원래 그림 자료를 확인할 수 없어 복원하지 않았습니다."});
                }
            }
        var recipients=Viewers(p).ToArray();
        RevisionCommit commit;
        try{commit=journal.Commit(id,author.Role.Name,requested);}
        catch(RevisionFrameLimitException){Cancel(p);return Results.Json(new{error="묶음 저장 크기를 초과했습니다."},statusCode:413);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {foreach(var pending in proposals.Values.ToArray())Cancel(pending);return Results.Conflict(new{error="Storage uncertain; input retained",code="journal_uncertain"});}
        catch(InvalidOperationException){Cancel(p);return Results.Conflict(new{error="삭제 검증 실패 · 전체 초안 유지"});}
        foreach(var recipient in recipients)EmitProposal(recipient,p,Metadata(p,"copy-committed"));
        foreach(var change in requested)
        foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(change.Target.ObjectId)&&FullRole(s.Role)))
            if(change.Value.GetBoolean())Advertise(recipient,change.Target.ObjectId);
            else Emit(recipient,change.Target,new ObjectCreatedNotice("object-removed",change.Target.ObjectId));
        Finish(p);
        return Results.Json(new{revision=commit.Revision,changes=requested});
    }
}
