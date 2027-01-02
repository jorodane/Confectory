using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class TypedDataCatalog
{
    // Only data with a direct schema can round-trip through native reuse.
    internal string? CopySchema(string id)
    {
        if(!authoringEnabled||!capturedIds.Contains(id)&&!createdObjects.ContainsKey(id)||
           PackPaths.Namespace(id)!=registry.Project.Namespace||registry.Get(id) is not {Kind:"object",Parent:null} e||
           e.Uses is not [{Kind:"schema"} use]||e.Modules.Count+e.Includes.Count+e.Contains.Count+e.Provides.Count!=0||
           e.Values.Keys.Any(k=>k!="editorFolder")||e.Options.Count+e.Bodies.Count+e.Imports.Count+e.Fields.Count!=0||e.DescriptionPresent||
           PackPaths.Namespace(use.Id)!=registry.Project.Namespace)return null;
        return use.Id;
    }

    // Reserve identities before validating edges (including forward references).
    // The registry is scoped to this locked validation pass, even on failure.
    internal T WithCopyTargets<T>(IEnumerable<(string Id,string Schema)> rows,Func<T> plan)
    {
        var staged=new List<Element>();
        try
        {
            foreach(var (id,schema) in rows)
            {
                var obj=new Element{Id=id,Kind="object"};
                obj.Uses.Add(new(schema,obj.Loc,id,"schema"));
                AddSynthetic(obj);staged.Add(obj);
            }
            return plan();
        }
        finally{foreach(var obj in staged)RemoveSynthetic(obj);}
    }
    internal void RetireCopy(string id)
    {
        if(byOwner.Remove(id,out var rows))
            foreach(var row in rows){entries.Remove(row.Target);paths.Remove(row.Target);groups.Remove(row.Target);}
        createdObjects.Remove(id);
        RemoveSynthetic(registry.Get(id,"object"));
    }
}

internal sealed partial class ObjectCreationSpec
{
    internal bool CopyNameAvailable(string name)=>CanName(name)&&!name.Contains('/');
    internal RevisionTarget CopyMarker(string key)=>Marker(key);
    internal const string CopyPrefix="$duplicate:";
    internal static bool CopyTarget(RevisionTarget target)=>target.FieldId?.StartsWith(CopyPrefix,StringComparison.Ordinal)==true;
    internal sealed record CopyReceipt(string Author,long Revision,RevisionTarget[] Targets);
    internal CopyReceipt? LastCopy {get;private set;}
    readonly HashSet<string> retiredCopies=new(StringComparer.Ordinal);

    internal SemanticDeclarationCreation? CopySemantics {get;set;}
    internal static bool CopyAddress(RevisionTarget target,long revision,out string name)
    {
        name="";
        string[] parts=target.FieldId.Split(':');
        if((!NewWidget(target)&&parts is not (["$duplicate",_,_] or ["$duplicate",_,_,"child" or "widget"]))||
           parts[1]!=revision.ToString(System.Globalization.CultureInfo.InvariantCulture)||parts[2].Contains('/'))return false;
        name=parts[2];return true;
    }
    internal string? CopyKey(string source,string name)
    {
        if(!NominalAuthoring||!CopyNameAvailable(name)||WidgetRemoved(source)||retiredCopies.Contains(source)||
            (typed!.Widgets?.CopyType(source)??typed.CopySchema(source)) is not {} schema||KeyForId(schema) is not {} local||local.Contains('/')&&typed.Widgets?.CopyType(source)==null)return null;
        string key="use:"+local+":"+name;
        return CanKey(key)&&SchemaFor(key)==schema&&MarkerName(Marker(key))==key?key:null;
    }

    JsonElement? CopyValues(string source,SchemaView schema,Dictionary<string,string> destinations,Func<RevisionTarget,RevisionValue?> get)
    {
        var result=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        bool authored=get(new(source,Claim))!=null;
        foreach(var (name,type) in schema.Fields)
        {
            var raw=new RevisionTarget(source,name);
            var entry=typed!.Find(new(source,TypedDataCatalog.Prefix+name));
            var target=entry?.Target??raw;
            if(get(target) is not {} confirmed)return null;
            var value=typed.IsGroup(target)?typed.ProjectTransport(target,t=>get(t)!.Value):confirmed.Value;
            if(entry!=null)
            {
                if(TypedDataCatalog.Native(value) is not {} data)return null;
                value=data;
            }
            bool encoded=TypedDataCatalog.IsFixedType(type)||CreatedValue.IsNominal(type);
            if(authored&&encoded)value=TypedDataCatalog.NativeText(value);
            // Native reference transport uses a tagged object. Strings that
            // look like IDs are never interpreted as links.
            var node=JsonNode.Parse(value.GetRawText());
            void Rebind(JsonNode? item)
            {
                if(item is JsonObject obj)
                {
                    if(obj.Count==1&&obj["$ref"] is JsonValue token&&token.TryGetValue<string>(out var id))
                    {if(destinations.TryGetValue(id,out var copy))obj["$ref"]=copy;}
                    else foreach(var member in obj)Rebind(member.Value);
                }
                else if(item is JsonArray array)foreach(var child in array)Rebind(child);
            }
            Rebind(node);
            result.Add(name,encoded?JsonSerializer.SerializeToElement(node?.ToJsonString()):JsonSerializer.SerializeToElement(node));
        }
        return JsonSerializer.SerializeToElement(result);
    }

    internal RevisionChange[]? CopyChanges(RevisionTarget[] targets,long revision,string author,bool undo,Func<RevisionTarget,RevisionValue?> get,JsonElement[]? submitted=null)
    {
        if(!NominalAuthoring||targets.Length is <1 or >WidgetLayouts.MaxWidgetGroup||undo&&(LastCopy is not {} receipt||receipt.Author!=author||
            receipt.Revision!=revision||!receipt.Targets.SequenceEqual(targets)))return null;
        try
        {
            var map=new Dictionary<string,string>(StringComparer.Ordinal);
            var keys=new List<(string Source,string Key,SchemaView Schema)>();
            var live=new HashSet<string>(StringComparer.Ordinal);
            var changes=new List<RevisionChange>();
            bool creating=targets.All(NewWidget);
            if(targets.Any(NewWidget)&&(!creating||undo||submitted?.Length!=targets.Length))return null;
            bool widget=targets.Any(t=>typed!.Widgets?.CopyType(t.ObjectId)!=null||WidgetHead(t));
            if(!widget&&targets.Length>16)return null;
            if(!creating&&(widget ? !WidgetSelection(targets) : CopySemantics?.ExactCopies(targets)==false))return null;
            foreach(var target in targets)
            {
                if(!CopyAddress(target,revision-(undo?1:0),out string name)||
                    (get(target)?.Version??0)!=(undo?1:0))return null;
                if(creating&&LiveButton(target)){
                    if(author!="owner"||ButtonReservation(name)==null||!map.TryAdd(name,Id(name)))return null;
                    live.Add(name);
                }
                else if(CopySemantics?.IsKnown(target.ObjectId)==true)
                {
                    if(CopySemantics.CopyMarkerFor(target.ObjectId,name)==null||!map.TryAdd(target.ObjectId,Id(name)))return null;
                }
                else
                {
                    if(DeclarationKey(target,name) is not {} key||!map.TryAdd(creating?name:target.ObjectId,Id(key))||
                       View(key,get) is not {AddOnly:false,RetirementOnly:false} schema||
                       schema.Deleted is {Length:>0}||schema.Removed is {Count:>0})return null;
                    keys.Add((target.ObjectId,key,schema));
                }
                var value=widget&&!undo&&submitted!=null?submitted[changes.Count]:JsonSerializer.SerializeToElement(!undo);
                changes.Add(new(target,undo?1:0,value));
            }
            if(map.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=map.Count)return null;
            if(!creating&&!undo&&CopySemantics!=null)
                foreach(var target in targets)
                    if(!CopySemantics.AppendCopy(target.ObjectId,target.FieldId.Split(':')[2],map,get,changes))return null;
            if(!undo&&keys.Count+live.Count>0&&!typed!.WithCopyTargets(keys.Select(row=>(Id(row.Key),row.Schema.Id)),()=>
            {
                if(creating)return AppendWidgetCreations(keys,get,changes,live);
                if(widget)return AppendWidgetCopies(keys,map,get,changes);
                foreach(var (source,key,schema) in keys)
                {
                    if(CopyValues(source,schema,map,get) is not {} values||
                        Plan(Marker(key),values,get) is not {} plan||plan[^1].Target!=EvolutionTarget(key))return false;
                    changes.AddRange(plan.SkipLast(1));
                }
                return true;
            }))return null;
            foreach(var grouped in keys.GroupBy(row=>row.Schema.Id))
            {
                var (_,key,schema)=grouped.First();
                var target=EvolutionTarget(key);
                var prior=get(target)?.Value.Deserialize<EvolutionState>()??new(schema.Consumers,new(schema.Fields));
                int count=checked(prior.Consumers+(undo?-1:1)*grouped.Count());
                if(count<0)return null;
                changes.Add(new(target,schema.Version,JsonSerializer.SerializeToElement(prior with{Consumers=count})));
            }
            return changes.ToArray();
        }
        catch(Exception ex) when(ex is BuildError or JsonException or InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or OverflowException){return null;}
    }
    bool ValidateCopies(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var heads=commit.Changes.TakeWhile(c=>CopyTarget(c.Target)).Select(c=>c.Target).ToArray();
        var expected=commit.WorkerOrigin==null?CopyChanges(heads,commit.Revision-1,commit.Author,
            commit.Changes[0].Value.ValueKind==JsonValueKind.False,t=>state.GetValueOrDefault(t),commit.Changes.Take(heads.Length).Select(c=>c.Value).ToArray()):null;
        return expected!=null&&expected.Length==commit.Changes.Length&&expected.Zip(commit.Changes).All(pair=>
            pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
            JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    }
    void ObserveCopies(RevisionCommit commit)
    {
        var heads=commit.Changes.TakeWhile(c=>CopyTarget(c.Target)).Select(c=>c.Target).ToArray();
        bool active=commit.Changes[0].Value.ValueKind!=JsonValueKind.False;
        LastCopy=active?new(commit.Author,commit.Revision,heads):null;
        if(active&&NewWidget(heads[0]))OriginalWidgetRevision=commit.Revision;
        var frame=commit.Changes.ToDictionary(change=>change.Target,change=>change.Value);
        foreach(var target in heads)
        {
            if(LiveButton(target)){
                string name=target.FieldId.Split(':')[2];
                typed!.Widgets!.Game!.ObserveButtonCopy(Id(name),frame[ButtonReservation(name)!]);
                continue;
            }
            if(CopySemantics?.IsKnown(target.ObjectId)==true)continue;
            string key=DeclarationKey(target,target.FieldId.Split(':')[2])!;
            string id=Id(key),schema=SchemaFor(key);
            if(!consumersBySchema.TryGetValue(schema,out var members))consumersBySchema.Add(schema,members=[]);
            if(NewWidget(target))typed!.Widgets!.RegisterDefinition(id,schema,frame[Marker(key)]);
            else if(typed!.Widgets?.CopyType(target.ObjectId)!=null)
                typed.Widgets.TrackCopy(id,schema,active,frame.ContainsKey(new(id,"Text")),frame.ContainsKey(new(id,"Sizing")),frame.ContainsKey(new(id,"CanvasFitWidth")));
            if(active){members.Add(id);typed!.RegisterCreatedObject(id,schema);}
            else{members.Remove(id);retiredCopies.Add(id);typed!.RetireCopy(id);}
        }
        if(active&&DynamicPaths)
            foreach(var key in frame.Keys.Select(MarkerName).OfType<string>())
                typed!.RegisterCreatedPaths(SchemaFor(key),Id(key),frame[EvolutionTarget(key)].Deserialize<EvolutionState>()!.Fields,
                    frame[Marker(key)].EnumerateObject().ToDictionary(row=>row.Name,row=>row.Value,StringComparer.Ordinal));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal sealed record FinderCopyRequest(string[] Ids,bool Widget=false,string[]? Selection=null,WidgetDeclaration[]? Declarations=null,bool Batch=false);
    internal sealed record WidgetDeclaration(string Parent,string Name,string Schema);
    static bool CopyGroup(TargetBasis[] group)=>group.Length>0&&(group.All(t=>ObjectCreationSpec.CopyTarget(new(t.Id,t.Field)))||group.All(t=>ObjectCreationSpec.RemovalTarget(new(t.Id,t.Field))));
    bool CopyAccess(Role role)=>integrated&&role.Write&&FullRole(role)&&!role.Scoped&&creation?.NominalAuthoring==true&&role.Read.Contains(creation.Anchor);
    long? CopyUndo(Role role)=>CopyAccess(role)&&creation!.LastCopy is {} receipt&&receipt.Author==role.Name&&receipt.Revision==journal.Revision?receipt.Revision:null;

    // Pin the confirmed baseline. Proposals never carry the local values.
    GroupUndoPlan? CopyPlan(Session author,TargetBasis[] group)
    {
        var role=author.Role;
        if(!CopyAccess(role)||journal.IsUncertain||group.Length is <1 or >WidgetLayouts.MaxWidgetGroup||!CopyGroup(group)||
            semantic?.TypedTransfer?.Active!=null||group.Any(t=>string.IsNullOrEmpty(t.Field)||string.IsNullOrEmpty(t.Id)))return null;
        if(ObjectCreationSpec.RemovalTarget(new(group[0].Id,group[0].Field)))return RemovalPlan(author,group);
        bool undo=group[0].Version==1;
        var heads=group.Select(t=>new RevisionTarget(t.Id,t.Field)).ToArray();
        bool widget=heads.Any(t=>Widgets?.CopyType(t.ObjectId)!=null||ObjectCreationSpec.WidgetHead(t));
        if(!widget&&group.Length>16)return null;
        bool creating=heads.All(ObjectCreationSpec.NewWidget);
        if(creating){
            if(!WidgetOwner(role)||!widget)return null;
        }else if(group.Select(t=>t.Id).Distinct().Count()!=group.Length||heads.Any(ObjectCreationSpec.NewWidget)||
            (widget ? !WidgetOwner(role)||!creation!.WidgetSelection(heads) : semantic?.ExactCopies(heads)==false))return null;
        if(undo&&(CopyUndo(role)==null||!creation!.LastCopy!.Targets.SequenceEqual(heads)))return null;
        var basis=new List<TargetBasis>();
        foreach(var item in group)
        {
            if(item.Version!=(undo?1:0)||!ObjectCreationSpec.CopyAddress(new(item.Id,item.Field),(creating&&undo?creation!.OriginalWidgetRevision:journal.Revision)-(undo?1:0),out string name)||
                !role.Read.Contains(item.Id)||!objectFields.ContainsKey(item.Id)||Describe(role,item.Id).Ownership!="local"||
                semantic?.BlocksNativeEdit(new(item.Id,item.Field))==true||
                semantic?.CopyDependencies(item.Id).Any(id=>!role.Read.Contains(id)||!CatalogContains(id))==true)return null;
            if(creating&&creation!.LiveButton(new(item.Id,item.Field))){
                if(Widgets?.CopyType(item.Id)!=WidgetLayouts.Panel||creation.ButtonReservation(name) is not {} ticket||
                    !role.Read.Contains(ticket.ObjectId)||!undo&&journal.Contains(ticket))return null;
                basis.Add(new(ticket.ObjectId,ticket.FieldId,0));
                basis.Add(new(creation.Id(name),undo?SemanticDeclarationCreation.Presence:"$declaration",0));
                continue;
            }
            if(semantic?.IsKnown(item.Id)==true)
            {
                if(semantic.CopyMarkerFor(item.Id,name) is not {} receipt||!role.Read.Contains(receipt.ObjectId)||
                   !undo&&(journal.Contains(receipt)||!reservations.Available(receipt,journal.Contains))||
                   !MayWrite(author,new(item.Id,SemanticDeclarationCreation.Description)))return null;
                basis.Add(new(receipt.ObjectId,receipt.FieldId,0));
                basis.Add(new(creation!.Id(name),undo?SemanticDeclarationCreation.Presence:"$declaration",0));
                continue;
            }
            if(Describe(role,item.Id).Kind!="object"||creation!.DeclarationKey(new(item.Id,item.Field),name) is not {} key)return null;
            var marker=creation.CopyMarker(key);
            if(!undo&&(!creation.Available(marker,journal)||!reservations.Available(marker,journal.Contains)))return null;
            var schema=creation.SchemaViewFor(key,journal);
            if(schema==null||!widget&&!role.Read.Contains(schema.Id)||!creating&&schema.Fields.Keys.Any(field=>
            {
                var t=new RevisionTarget(item.Id,field);
                if(widget)return journal.Contains(t)?!CanReadField(role,t):
                    !WidgetLayouts.OptionalLayoutField(field)&&
                    (schema.Id,field) is not ((WidgetLayouts.Panel,"DocumentTitle") or (WidgetLayouts.Button,"Text"));
                if(typedData?.Find(new(item.Id,TypedDataCatalog.Prefix+field)) is {} data)t=data.Target;
                return !CanReceive(role,t)||!MayWrite(author,t);
            }))return null;
            basis.Add(new(marker.ObjectId,marker.FieldId,schema.Version));
            basis.Add(new(creation.Id(key),undo?SemanticDeclarationCreation.Presence:"$declaration",0));
        }
        if(basis.Where((_,i)=>i%2==1).Select(t=>t.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=group.Length)return null;
        return new(group,basis.ToArray(),heads.Select(t=>new RevisionChange(t,undo?1:0,JsonSerializer.SerializeToElement(!undo))).ToArray());
    }
    IResult FinderCopy(Session author,FinderCopyRequest request)
    {
        if(!CopyAccess(author.Role)||request.Widget&&!WidgetOwner(author.Role))return Results.StatusCode(403);
        IResult Invalid()=>Results.Conflict(new{error=request.Widget?"위젯과 자손의 형식·권한을 확인하세요. 한 번에 32개까지 생성하거나 복제할 수 있습니다.":"복제할 수 없는 항목이 있습니다. 선택과 하위 항목의 소유 팩·권한·분류·상속 및 스키마를 확인하세요. 전체 한도는 16개입니다."});
        if(request.Ids is not {Length:>=1 and <=WidgetLayouts.MaxWidgetGroup} ids||!request.Widget&&ids.Length>16||ids.Any(string.IsNullOrEmpty)||ids.Distinct().Count()!=ids.Length)return Invalid();
        if(request.Declarations is {} declarations){
            if(!request.Widget||request.Selection!=null||declarations.Length is <1 or >WidgetLayouts.MaxWidgetGroup||
               declarations.Any(d=>d==null||string.IsNullOrEmpty(d.Parent)||string.IsNullOrEmpty(d.Name)||string.IsNullOrEmpty(d.Schema)||
                    d.Name.Contains(':')||d.Schema.Contains(':'))||
               !ids.SequenceEqual(declarations.Select(d=>d.Parent).Distinct()))return Invalid();
            string prefix=ObjectCreationSpec.CopyPrefix+journal.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)+":";
            var batch=declarations.Select(d=>new TargetBasis(d.Parent,prefix+d.Name+":new-"+d.Schema,0)).ToArray();
            if(!batch.All(t=>ObjectCreationSpec.NewWidget(new(t.Id,t.Field)))||CopyPlan(author,batch) is not {} creationPlan)return Invalid();
            return Results.Json(new{targets=batch,basis=creationPlan.Basis,revision=journal.Revision});
        }
        var expanded=request.Widget?(ids.Length==1?Widgets!.CopyTree(ids[0],t=>journal.Contains(t)?journal.Get(t):null):null):
            semantic==null?ids:semantic.ExpandCopies(ids);
        if(request.Selection is {} selected){
            if(!request.Widget||ids.Length!=1||selected.Length is <1 or >WidgetLayouts.MaxWidgetGroup||selected[0]!=ids[0]||
                selected.Any(string.IsNullOrEmpty)||selected.Distinct().Count()!=selected.Length)return Invalid();
            expanded=selected;
        }
        if(expanded==null)return Invalid();
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var targets=new List<TargetBasis>();
        foreach(var id in expanded)
        {
            if(!author.Role.Read.Contains(id)||!objectFields.ContainsKey(id))return Invalid();
            string stem=new(id.Split("::").Last().Where(char.IsAsciiLetterOrDigit).Take(22).ToArray());
            stem=stem.Length==0||!char.IsAsciiLetter(stem[0])?"Object":char.ToUpperInvariant(stem[0])+stem[1..].ToLowerInvariant();
            if(request.Widget&&id==ids[0])stem=Widgets!.CopyStem(id,stem,t=>journal.Contains(t)?journal.Get(t):null);
            for(int n=1;;n++)
            {
                string name=stem+"copy"+(n==1?"":n.ToString(System.Globalization.CultureInfo.InvariantCulture));
                if(n>10000)return Invalid();
                RevisionTarget marker;
                if(semantic?.IsKnown(id)==true)
                {
                    if(semantic.CopyMarkerFor(id,name) is not {} native)continue;
                    marker=native;
                }
                else
                {
                    if(!creation!.CopyNameAvailable(name))continue;
                    if(creation.CopyKey(id,name) is not {} key)return Invalid();
                    marker=creation.CopyMarker(key);
                    if(creation.BlockReason(marker,journal) is {} reason)
                    {
                        if(reason=="stale_revision")continue;
                        return Invalid();
                    }
                }
                if(!reservations.Available(marker,journal.Contains)||journal.Contains(marker)||!names.Add(name))continue;
                targets.Add(new(id,ObjectCreationSpec.CopyPrefix+journal.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+name+
                    (ids.Contains(id)?request.Widget?":widget":"":":child"),0));break;
            }
        }
        if(CopyPlan(author,targets.ToArray()) is not {} plan)return Invalid();
        if(request.Widget&&request.Selection==null&&creation!.CopyChanges(plan.Targets.Select(t=>new RevisionTarget(t.Id,t.Field)).ToArray(),
            journal.Revision,author.Role.Name,false,t=>journal.Contains(t)?journal.Get(t):null)==null)
            return Results.Conflict(new{error="위젯 이름, 형식, 배치 순서 또는 수량을 확인하세요. 원본과 초안을 유지합니다."});
        var versions=request.Selection==null?null:expanded.SelectMany(id=>objectFields[id].Select(field=>new RevisionTarget(id,field.Name))
            .Where(t=>journal.Contains(t)&&CanReadField(author.Role,t))
            .Select(t=>new TargetBasis(id,t.FieldId,journal.Get(t).Version))).ToArray();
        return Results.Json(new{targets=plan.Targets,basis=plan.Basis,values=plan.Inverse.Select(change=>change.Value),versions,revision=journal.Revision});
    }
    IResult SubmitCopies(Session author,Proposal p,RevisionChange[] requested,Guid id)
    {
        bool undo=p.UndoRevision!=null;
        var heads=requested.Select(c=>c.Target).ToArray();
        var values=requested.Select(c=>c.Value).ToArray();
        if(ObjectCreationSpec.WidgetHead(heads[0])&&!undo)
        {
            if(!WidgetOwner(author.Role)||creation!.WidgetEdits(heads,values,RemovalRead) is not {} edits||
               edits.Any(c=>!CanReceive(author.Role,c.Target)||!MayWrite(author,c.Target)||!Valid(c.Target,c.Value))||
               !ValidWidgetSave(author.Role,edits,true))
            {Cancel(p);return Results.Conflict(new{error="위젯의 입력값·자료·참조 또는 쓰기 권한을 확인하세요. 원본 초안을 유지했습니다."});}
        }
        var changes=creation!.CopyChanges(heads,journal.Revision,author.Role.Name,undo,RemovalRead,values);
        if(changes==null||!SameChanges(changes.Take(requested.Length).ToArray(),requested)||!ValidWidgetSave(author.Role,changes,true)||
            heads.Any(creation.LiveButton)&&!CopyButtonAccess(author.Role,changes))
        {Cancel(p);return Results.Conflict(new{error="객체 값, 참조 또는 확정 상태가 달라 전체 복제를 취소했습니다."});}
        var recipients=Viewers(p).ToArray();
        RevisionCommit commit;
        try{commit=journal.Commit(id,author.Role.Name,changes);}
        catch(RevisionFrameLimitException){Cancel(p);return Results.Json(new{error="묶음 저장 크기를 초과했습니다."},statusCode:413);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {foreach(var pendingProposal in proposals.Values.ToArray())Cancel(pendingProposal);return Results.Conflict(new{error="Storage uncertain; input retained",code="journal_uncertain"});}
        catch(InvalidOperationException){Cancel(p);return Results.Conflict(new{error="묶음 복제 검증 실패 · 다시 열어 확정 상태를 확인하세요."});}
        // Delivery must be addressed while the inverse still has permission
        // for every affected member, before retiring any destination.
        foreach(var recipient in recipients)EmitProposal(recipient,p,Metadata(p,"copy-committed"));
        var keys=p.Basis.Select(t=>creation.MarkerName(new(t.Id,t.Field))).OfType<string>().ToArray();
        var destinations=p.Basis.Where((_,i)=>i%2==1).Select(t=>t.Id).ToArray();
        if(!undo)
        {
            foreach(string key in keys)PublishObject(key);
            if(heads.Any(creation.LiveButton))PublishGameWidgets();
            foreach(var change in changes)
                if(semantic?.Marker(change.Target) is {} marker)
                    PublishSemantic(semantic.ReadCreated(marker.Kind,marker.Name,journal));
        }
        foreach(string dest in destinations)
        foreach(var target in journal.Targets(dest).Where(SemanticDeclarationCreation.IsMetadata))
        {
            var value=journal.Get(target).Value;
            if(target.FieldId==SemanticDeclarationCreation.Folder)catalog.MoveClassification(target.ObjectId,undo?"":value.GetString()!);
            if(target.FieldId==SemanticDeclarationCreation.Parent)catalog.SetParent(target.ObjectId,undo?"":value.GetString()!);
            if(SemanticDeclarationCreation.IsRelation(target))catalog.SetRelationship(target.ObjectId,SemanticDeclarationCreation.RelationKind(target),SemanticDeclarationCreation.RelationDestination(target),!undo);
        }
        foreach(string dest in destinations)
        {
            if(undo)
            {
                if(objectFields.Remove(dest,out var fields))foreach(var field in fields)descriptors.Remove(new(dest,field.Name));
                foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(dest)))
                    Emit(recipient,requested[0].Target,new ObjectCreatedNotice("object-removed",dest));
                foreach(var role in roles.Values.Where(FullRole))role.Read.Remove(dest);
            }
            else foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(dest)))Advertise(recipient,dest);
        }
        foreach(string key in keys.DistinctBy(creation.SchemaFor))
        {
            var schema=creation.SchemaViewFor(key,journal)!;
            if(schema.Id==WidgetLayouts.Button)continue; // Copy-only. Never advertise a generic constructor.
            PublishSchema(schema,true);
            foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(creation.Anchor)))
                Emit(recipient,requested[0].Target,new SchemaEditNotice("schema-updated",creation.Anchor,EditorSchema(schema)!));
        }
        Finish(p);
        return Results.Json(new{revision=commit.Revision,changes=requested});
    }
}
