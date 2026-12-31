using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

// Language definitions are ordinary project objects in the native catalog.
// Only same-group, writable category paths can represent their editorFolder.
internal sealed partial class SemanticDeclarationCreation
{
    internal string[]? InlinePath(string folder)
    {
        var path=new List<string>();
        while(folder.Length!=0)
        {
            if(path.Count>=63||folder.Length>256||path.Contains(folder)||
                !nodes.TryGetValue(folder,out var node)||node is not {Kind:"category",Group:"concept"}||
                !RootOwned(folder)||!Present(folder)||transferredIds.Contains(folder)||node.Folder is null||
                !currentFolders.TryGetValue(folder,out var parent))return null;
            path.Add(folder);folder=parent;
        }
        return path.ToArray();
    }

    internal void RegisterInlineFolder(string id)=>generatedDataFolders.Add(id);
    internal void RetireInlineFolder(string id)
    {
        if(!generatedDataFolders.Remove(id))return;
        var folder=FolderOf(id);
        classified.GetValueOrDefault(folder)?.Remove(id);
        ChangeCount(folderChildren,folder,-1);
        currentFolders.Remove(id);
    }
}

// Reuse a native fixed-schema creation. The presentation edit is immediately
// before the evolution receipt, keeping both ends of the object plan intact.
internal sealed partial class ObjectCreationSpec
{
    internal bool InlineMarker(RevisionTarget target)=>NominalAuthoring&&LanguageCreation(target)&&
        MarkerName(target) is {} key&&Id(key).StartsWith(projectNamespace+"::",StringComparison.Ordinal);
    internal bool InlineCreate(RevisionChange[] changes)=>changes.Length>=4&&InlineMarker(changes[0].Target)&&
        changes[^2].Target.FieldId==NativePresentation.ConceptLabels;
    internal static bool InlineInverse(RevisionChange[] changes)=>changes is [var label,var count]&&
        label.Target.FieldId==NativePresentation.ConceptLabels&&count.Target.FieldId==Evolution&&WidgetLayouts.DefinitionSchema(count.Target.ObjectId);
    internal sealed record LinkedDefinition(string Author,long Revision,RevisionTarget Label,string Key);
    internal LinkedDefinition? LastLink {get;private set;}
    internal string? UnlinkedDefinition {get;private set;}

    internal RevisionChange? InverseCount(string key,Func<RevisionTarget,RevisionValue?> get)
    {
        var target=EvolutionTarget(key);
        var current=get(target);
        if(current?.Value.Deserialize<EvolutionState>() is not {Consumers:>0} state)return null;
        return new(target,current.Version,JsonSerializer.SerializeToElement(state with{Consumers=state.Consumers-1}));
    }
    bool ObserveInline(RevisionCommit frame)
    {
        UnlinkedDefinition=null;
        if(InlineInverse(frame.Changes))
        {
            string key=LastLink!.Key,id=Id(key);
            consumersBySchema[SchemaFor(key)].Remove(id);
            retiredCopies.Add(id);
            typed!.RetireCopy(id);
            CopySemantics?.RetireInlineFolder(id);
            UnlinkedDefinition=id;
            LastLink=null;
            return true;
        }
        LastLink=InlineCreate(frame.Changes)?new(frame.Author,frame.Revision,frame.Changes[^2].Target,
            MarkerName(frame.Changes[0].Target)!):null;
        if(LastLink!=null&&frame.Changes[^3].Target.FieldId==SemanticDeclarationCreation.Folder)
            CopySemantics!.RegisterInlineFolder(Id(LastLink.Key));
        return false;
    }
}

internal sealed partial class NativePresentation
{
    // Per-target journal checks precede validation of the whole frame.
    // Only that second check can resolve a yet-to-be-registered new ID.
    internal bool JournalLabel(RevisionTarget t,JsonElement v)=>t.FieldId==ConceptLabels&&CanEdit(t)&&
        v.ValueKind==JsonValueKind.String&&TryReferences(v.GetString()!,out _,allowNew:true);
    internal bool InlineFrame(RevisionCommit commit)=>schemaObjects?.InlineCreate(commit.Changes)==true||
        ObjectCreationSpec.InlineInverse(commit.Changes);
    readonly HashSet<string> groupedLabels=new(StringComparer.Ordinal);

    internal bool ValidateInline(RevisionCommit frame,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(frame.WorkerOrigin!=null||language?.Named!=true||schemaObjects is not {} objects)return false;
        var changes=frame.Changes;
        RevisionValue? Get(RevisionTarget t)=>state.GetValueOrDefault(t);
        if(ObjectCreationSpec.InlineInverse(changes))
        {
            var label=changes[0];
            return objects.LastLink is {} last&&last.Revision==frame.Revision-1&&last.Author==frame.Author&&
                last.Label==label.Target&&label.Value.GetString()==priorLabels.GetValueOrDefault(label.Target.ObjectId)&&
                DisplayBlocker(label,Get)==null&&objects.InverseCount(last.Key,Get) is {} count&&
                count.Target==changes[1].Target&&count.BaseVersion==changes[1].BaseVersion&&JsonElement.DeepEquals(count.Value,changes[1].Value);
        }
        if(!objects.InlineCreate(changes))return false;
        var create=changes[0];var edit=changes[^2];
        string key=objects.MarkerName(create.Target)!,id=objects.Id(key),kind=objects.SchemaFor(key).Split("::")[1];
        // Existing root receipts have no classification. A classified receipt
        // permits exactly one fresh edge, on the new ID, just before its label.
        int tail=changes.Length-2;
        if(changes[tail-1].Target.FieldId==SemanticDeclarationCreation.Folder)
        {
            var edge=changes[--tail];
            if(edge.Target.ObjectId!=id||edge.BaseVersion!=0||state.ContainsKey(edge.Target)||
                edge.Value.ValueKind!=JsonValueKind.String||edge.Value.GetString() is not {Length:>0} folder||
                objects.CopySemantics?.InlinePath(folder)==null)return false;
        }
        var native=frame with{Changes=[..changes[..tail],changes[^1]]};
        if(!objects.ValidateCommit(native,state)||!JournalLabel(edit.Target,edit.Value)||edit.Value.GetString()==""||
            DisplayBlocker(edit,Get,(id,kind))!=null||language.SettingsId is not {} settings||
            Get(new(settings,"DefaultContentLanguage"))?.Value.GetString() is not {} locale)return false;
        var data=create.Value;
        string name=data.GetProperty("Name").GetString()!;
        if(name is "." or ".."||name.Contains('\\')||data.GetProperty("DefaultLocale").GetString()!=locale)return false;
        foreach(string column in WidgetLayouts.Translations.Skip(1))
        {
            string text=data.GetProperty(column).GetString()!;
            if(column.Equals(locale,StringComparison.OrdinalIgnoreCase)?string.IsNullOrWhiteSpace(text):text.Length!=0)return false;
        }
        // The only permissible edit is one new reference. Never accept a
        // second metadata change, a substituted existing ID or lost variants.
        string before=ConceptValue(edit.Target.ObjectId)??"";
        var prior=JsonNode.Parse(before==""?"""{"displayName":"","displayDescription":null,"displayNameRefs":[],"displayDescriptionRef":null}""":before)!.AsObject();
        var next=JsonNode.Parse(edit.Value.GetString()!);
        var reference=new JsonObject{["id"]=id,["kind"]=kind};
        var names=prior["displayNameRefs"]!.AsArray();
        names.Add(reference);
        if(JsonNode.DeepEquals(prior,next))return true;
        if(kind!="Sentence")return false;
        names.RemoveAt(names.Count-1);
        prior["displayDescriptionRef"]=reference;
        return JsonNode.DeepEquals(prior,next);
    }

    internal string? BeforeInline(string id)=>groupedLabels.Contains(id)?priorLabels.GetValueOrDefault(id):null;
}

internal sealed partial class TargetCollaborationProbe
{
    bool LinkGroup(RevisionTarget label,RevisionTarget marker)=>label.FieldId==NativePresentation.ConceptLabels&&
        (creation?.InlineMarker(marker)==true||marker.FieldId=="$schema-state"&&WidgetLayouts.DefinitionSchema(marker.ObjectId));
    bool LinkGroup(TargetBasis[] group)=>group is [var label,var marker]&&LinkGroup(new(label.Id,label.Field),new(marker.Id,marker.Field));
    bool LinkAccess(Role role)=>integrated&&WidgetOwner(role)&&Widgets!.Named&&creation is {NominalAuthoring:true}&&
        role.Read.Contains(creation.Anchor)&&!role.Scoped;
    object? LinkReceipt(Role role)=>LinkAccess(role)&&creation!.LastLink is {} last&&last.Revision==journal.Revision&&
        last.Author==role.Name&&CanReceive(role,last.Label)?new{revision=last.Revision,owner=last.Label.ObjectId,id=creation.Id(last.Key)}:null;

    bool LinkFolderAccess(Session author,RevisionTarget folder)=>
        CanReceive(author.Role,folder)&&MayWrite(author,folder)&&semantic?.CanEditFolder(folder.ObjectId)==true;

    GroupUndoPlan? LinkUndo(Session author,long revision)
    {
        if(LinkReceipt(author.Role)==null||creation!.LastLink is not {} last||last.Revision!=revision||
            !MayWrite(author,last.Label)||presentation.BeforeInline(last.Label.ObjectId) is not {} old||
            creation.InverseCount(last.Key,t=>journal.Contains(t)?journal.Get(t):null) is not {} count)return null;
        string id=creation.Id(last.Key);
        if(semantic?.FolderOf(id) is {Length:>0} folder&&
            (semantic.InlinePath(folder) is not {} path||path.Any(f=>!LinkFolderAccess(author,new(f,SemanticDeclarationCreation.Folder)))))return null;
        if(!author.Role.Read.Contains(id)||!author.Role.Read.Contains(count.Target.ObjectId)||
            presentation.LinksTo(id)||presentation.LinkOf(id).Length>0||presentation.WordUses(id).Any()||presentation.DisplaysOf(id).Any()||!presentation.ConsumersOf(id).SequenceEqual([last.Label.ObjectId])||Widgets!.Referenced(id,journal))return null;
        RevisionChange label=new(last.Label,Version(last.Label),JsonSerializer.SerializeToElement(old));
        return new([new(last.Label.ObjectId,last.Label.FieldId,label.BaseVersion),new(count.Target.ObjectId,count.Target.FieldId,count.BaseVersion)],
            [new(id,SemanticDeclarationCreation.Presence,0)],[label,count]);
    }

    bool CurrentLink(Session author,TargetBasis[] group,TargetBasis[] basis)
    {
        if(!LinkAccess(author.Role)||journal.IsUncertain||semantic?.TypedTransfer?.Active!=null)return false;
        var label=new RevisionTarget(group[0].Id,group[0].Field);
        var marker=new RevisionTarget(group[1].Id,group[1].Field);
        if(!MayWrite(author,label)||!CanReceive(author.Role,label)||Version(label)!=group[0].Version)return false;
        if(!creation!.InlineMarker(marker))return LinkUndo(author,journal.Revision) is {} inverse&&
            inverse.Targets.SequenceEqual(group)&&inverse.Basis.SequenceEqual(basis);
        if(Widgets!.SettingsId is not {} settings||!CanReceive(author.Role,marker)||!MayWrite(author,marker)||
            Version(marker)!=group[1].Version||creation.BlockReason(marker,journal)!=null||
            !creation.Available(marker,journal)||!reservations.Available(marker,journal.Contains))return false;
        var setting=new RevisionTarget(settings,"DefaultContentLanguage");
        if(basis.Length==0||basis[0]!=new TargetBasis(settings,setting.FieldId,Version(setting))||!CanReceive(author.Role,setting))return false;
        if(basis.Length==1)return true;
        // Bind the whole selected route, leaf first, as read dependencies.
        if(basis[1]?.Id is not {Length:>0} folder||semantic?.InlinePath(folder) is not {} path||path.Length+1!=basis.Length)return false;
        for(int i=0;i<path.Length;i++)
        {
            var location=new RevisionTarget(path[i],SemanticDeclarationCreation.Folder);
            if(!LinkFolderAccess(author,location)||basis[i+1]!=new TargetBasis(path[i],location.FieldId,Version(location)))return false;
        }
        return true;
    }

    IResult SubmitLink(Session author,Proposal p,RevisionChange[] requested,Guid id)
    {
        bool undo=p.UndoRevision!=null;
        var label=requested[0];var marker=requested[1];
        IResult Invalid(string reason){Cancel(p);return Results.Conflict(new{error=reason,code="definition_invalid"});}
        if(!CurrentLink(author,p.SaveGroup!,p.Basis)||creation!.InlineMarker(marker.Target)==undo)
            return Invalid("확정 상태가 바뀌었습니다. 현재 연결을 확인하세요.");
        string key=undo?creation.LastLink!.Key:creation.MarkerName(marker.Target)!;
        string dest=creation.Id(key);
        string folder=undo?semantic?.FolderOf(dest)??"":p.Basis.Length>1?p.Basis[1].Id:"";
        RevisionChange[] changes=requested;
        if(!undo)
        {
            if(!creation.ValidMarker(marker.Target,marker.Value)||creation.Plan(marker.Target,marker.Value,journal) is not {} plan)
                return Invalid("같은 이름이 있거나 언어 값이 유효하지 않습니다. 이름과 내용을 확인하세요.");
            changes=folder.Length==0?[..plan[..^1],label,plan[^1]]:
                [..plan[..^1],new(new(dest,SemanticDeclarationCreation.Folder),0,JsonSerializer.SerializeToElement(folder)),label,plan[^1]];
        }
        if(!presentation.JournalLabel(label.Target,label.Value)||!ValidWidgetSave(author.Role,changes,true))
            return Invalid("개념 또는 정의의 값이 유효하지 않습니다.");
        RevisionCommit commit;
        try{commit=journal.Commit(id,author.Role.Name,changes);}
        catch(RevisionFrameLimitException){return Invalid("묶음 크기를 초과했습니다.");}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {foreach(var pendingProposal in proposals.Values.ToArray())Cancel(pendingProposal);return Results.Conflict(new{error="저장 상태 확인 필요 · 입력 보존",code="journal_uncertain"});}
        catch(InvalidOperationException){return Invalid("정의와 표시 연결을 함께 검증할 수 없습니다. 입력을 확인하세요.");}

        if(!undo)
        {
            PublishObject(key);
            if(folder.Length!=0)catalog.MoveClassification(dest,folder);
            foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(dest)))Advertise(recipient,dest);
        }
        else
        {
            if(folder.Length!=0)catalog.MoveClassification(dest,"");
            if(objectFields.Remove(dest,out var fields))foreach(var field in fields)descriptors.Remove(new(dest,field.Name));
            // Delivery checks current read rights, so route the tombstone
            // through the retained creation anchor, never the retired ID.
            foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(dest)&&s.Role.Read.Contains(creation.Anchor)))
                Emit(recipient,new(creation.Anchor,""),new ObjectCreatedNotice("object-removed",dest));
            foreach(var role in roles.Values.Where(FullRole))role.Read.Remove(dest);
        }
        if(folder.Length!=0)
            foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(folder)))
                Emit(recipient,new(folder,SemanticDeclarationCreation.Folder),new {kind="navigation-updated",id=folder,
                    entry=Describe(recipient.Role,folder),navigation=catalog.Navigation(folder,recipient.Role.Read.Contains)});
        var schema=creation.SchemaViewFor(key,journal)!;
        PublishSchema(schema,true);
        var saved=journal.Get(label.Target);
        foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(creation.Anchor)))
            Emit(recipient,new(creation.Anchor,""),new SchemaEditNotice("schema-updated",creation.Anchor,EditorSchema(schema)!));
        foreach(var recipient in Viewers(label.Target))
        {
            Emit(recipient,label.Target,new{kind="committed",proposal=p.Id,id=label.Target.ObjectId,field=label.Target.FieldId,
                version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,
                linkChanged=dest,linkUndo=LinkReceipt(recipient.Role)});
            Emit(recipient,label.Target,new CatalogEntryNotice("catalog-entry",label.Target.ObjectId,Describe(recipient.Role,label.Target.ObjectId)));
        }
        Finish(p);
        return Results.Json(new{revision=commit.Revision,changes=requested});
    }
}
