using Confectory.Headless.Core;
using Confectory.Core;
using System.Text.Json;

internal sealed partial class TypedDataCatalog
{
    // Reverse edges are confirmed direct fields, not supplier registrations.
    // Update one root on commit/replay; duplicate slots keep distinct positions.
    internal record ListEdge(int[] Positions,long Revision);
    internal readonly Dictionary<string,Dictionary<RevisionTarget,ListEdge>> IncomingLists=new(StringComparer.Ordinal);
    internal readonly Dictionary<string,Dictionary<RevisionTarget,ListEdge>> PriorLists=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,string[]> listTargets=[], priorTargets=[];
    void IndexList(Entry entry,JsonElement value,long revision)
    {
        if(entry is not {IsDefault:false,RawRoot:false,Contract:{Kind:"reference",Cardinality:"multiple"}}||
            !LocalMember(entry.Target.ObjectId)||!entry.Target.FieldId.StartsWith(Prefix,StringComparison.Ordinal))return;
        var t=entry.Target;
        IndexListValue(t,Local(value)?EffectiveNative(value):null,revision);
    }
    void IndexListValue(RevisionTarget t,JsonElement? value,long revision)
    {
        if(priorTargets.Remove(t,out var prior))
            foreach(var id in prior)
                if(PriorLists[id].Remove(t)&&PriorLists[id].Count==0)PriorLists.Remove(id);
        if(listTargets.Remove(t,out var old))
        {
            priorTargets[t]=old;
            foreach(var id in old)
            {
                var rows=IncomingLists[id];
                if(!PriorLists.TryGetValue(id,out var past))PriorLists.Add(id,past=[]);
                past[t]=rows[t] with{Revision=revision};
                rows.Remove(t);
                if(rows.Count==0)IncomingLists.Remove(id);
            }
        }
        if(value is not {} array||
            TargetCollaborationProbe.ReferenceIds(array) is not {} ids)return;
        listTargets[t]=ids.Distinct(StringComparer.Ordinal).ToArray();
        foreach(var group in ids.Select((id,i)=>(id,i)).GroupBy(x=>x.id,StringComparer.Ordinal))
        {
            if(!IncomingLists.TryGetValue(group.Key,out var rows))IncomingLists.Add(group.Key,rows=[]);
            rows[t]=new(group.Select(x=>x.i).ToArray(),revision);
        }
    }
}

internal sealed partial class TargetCollaborationProbe
{
    bool AvailableMember(Role role,string id,string schema)=>typedData!.PairTarget(schema)?
        PairReadable(role,schema,id):
        typedData!.CapturedObject(id)&&typedData.LocalMember(id)&&ActiveEntry(role,id)&&
        Describe(role,id) is {Kind:"object",Ownership:not "approved-candidate"}&&Applies(role,id,schema);

    bool PendingPresence(string id)=>proposals.Values.Any(p=>
        p.Target.ObjectId==id&&(p.Target.FieldId==SemanticDeclarationCreation.Presence||TypedPackTransfer.IsTarget(p.Target))||
        creation?.MarkerName(p.Target) is {} key&&creation.IsPresence(key)&&creation.Id(key)==id);

    string? AuthoredList(RevisionTarget t)
    {
        if(!descriptors.TryGetValue(t,out var field)||typedData?.ListReference(field.Type)!=true||
           !journal.Contains(t)||typedData.DirectSchema(t.ObjectId) is not {} owner||
           creation?.McpReusable(owner,journal)?.Fields.GetValueOrDefault(t.FieldId)!=field.Type)return null;
        return CreatedValue.NativeType(field.Type);
    }
    bool VisibleList(Role role,RevisionTarget t)=>FullRole(role)&&AuthoredList(t) is {} schema&&
        ActiveEntry(role,t.ObjectId)&&ActiveEntry(role,schema)&&ReadableReference(role,t)&&
        ReferenceIds(TypedDataCatalog.NativeText(journal.Get(t).Value)) is {} ids&&
        ids.Distinct(StringComparer.Ordinal).All(id=>AvailableMember(role,id,schema));
    string ListSchema(RevisionTarget t)=>AuthoredList(t)??typedData!.Find(t)!.Contract.Type;
    JsonElement? ListValue(RevisionTarget t)
    {
        var saved=journal.Get(t).Value;
        return AuthoredList(t)!=null?TypedDataCatalog.NativeText(saved):
            TypedDataCatalog.Local(saved)?TypedDataCatalog.EffectiveNative(saved):null;
    }
    bool ListField(RevisionTarget t)=>AuthoredList(t)!=null||typedData?.Find(t) is
        {IsDefault:false,RawRoot:false,Contract:{Kind:"reference",Cardinality:"multiple"}}&&
        t.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)&&!typedData.IsGrouped(t);

    // Owner editing only. No prior member IDs in the MCP field projection.
    JsonElement? PriorAuthoredList(Role role,RevisionTarget t)
    {
        if(!MenuOwner(role)||!VisibleList(role,t)||!CanEditMembers(t)||typedData!.Previous(t) is not {} prior||
            ReferenceIds(TypedDataCatalog.NativeText(prior)) is not {} ids)return null;
        var schema=ListSchema(t);
        return ids.Distinct(StringComparer.Ordinal).All(id=>AvailableMember(role,id,schema)&&!PendingPresence(id))?prior:null;
    }

    bool CanEditMembers(RevisionTarget t)=>ListField(t)&&McpMetadataBase(t)&&LocalList(McpRole(),t);

    bool LocalList(Role role,RevisionTarget t)
    {
        if(journal.IsUncertain||typedData==null||(!typedData.CapturedObject(t.ObjectId)&&AuthoredList(t)==null)||
           !typedData.LocalMember(t.ObjectId)||!ActiveEntry(role,t.ObjectId)||PendingPresence(t.ObjectId))return false;
        var schema=ListSchema(t);
        return typedData.LocalMember(schema)&&ActiveEntry(role,schema)&&!PendingPresence(schema)&&
            ListValue(t) is {} array&&ReferenceIds(array) is {} ids&&
            ids.Distinct(StringComparer.Ordinal).All(id=>AvailableMember(role,id,schema));
    }

    bool SelectableMember(Role role,string schema,string id)=>
        role.Read.Contains(id)&&AvailableMember(role,id,schema)&&!PendingPresence(id);

    // Filter before returning any identity, including for a direct candidate check.
    // Repeated slots are intentional. No draft, lease or proposal is created here.
    bool ListCandidate(Role role,RevisionTarget t,string schema,string id)
    {
        if(!Applies(role,id,schema))return false;
        // A captured field may override an inherited list or refer to an
        // imported declaration. Use its actual value contract, not the
        // narrower local-only MCP proposal scope.
        if(typedData!.Find(t) is not null)
            return typedData.CapturedObject(id)&&Describe(role,id) is {Kind:"object",Ownership:not "approved-candidate"}&&
                typedData.Valid(t,TypedDataCatalog.Envelope(true,JsonSerializer.Serialize(new[]{ReferenceValue(id)})));
        return AvailableMember(role,id,schema);
    }

    sealed record MemberOption(string id,string name);
    IEnumerable<MemberOption> MemberChoices(Role role,RevisionTarget t,string query,bool localOnly=false)
    {
        var schema=ListSchema(t);
        foreach(var id in role.Read.Order(StringComparer.Ordinal))
        {
            if((localOnly&&!SelectableMember(role,schema,id))||!ListCandidate(role,t,schema,id))continue;
            var name=Describe(role,id).DisplayName??id.Split("::")[^1];
            if(id.Contains(query,StringComparison.OrdinalIgnoreCase)||name.Contains(query,StringComparison.OrdinalIgnoreCase))
                yield return new(id,name);
        }
    }

    IResult ListReferences(Session author,MemberReferenceRequest request,RevisionTarget t)
    {
        var role=author.Role;
        if(request.Basis is not {Length:0}||request.Query is {Length:>128}||!journal.Contains(t)||
           !descriptors.TryGetValue(t,out var field)||!field.Writable||!CanReceive(role,t)||!MayWrite(author,t)||
           !ReadableReference(role,t)||!ListField(t)||journal.IsUncertain||Version(t)!=request.Target.Version||
           PendingPresence(t.ObjectId)||!ActiveEntry(role,ListSchema(t))||PendingPresence(ListSchema(t))||
           Basis(t).Length!=0||Affected(t).Length!=0||creation?.BlockReason(t,journal)!=null||
           (AuthoredList(t)!=null?!LocalList(role,t):!typedData!.Available(t,journal.Get)))
            return Results.Conflict();
        bool InScope(string id)=>request.Within==null||ReferenceAncestors(role,id).Contains(request.Within);
        if(request.Candidate is {} id)
            return ListCandidate(role,t,ListSchema(t),id)&&InScope(id)?Results.Json(new{id}):Results.Conflict();
        var options=MemberChoices(role,t,request.Query?.Trim()??"").Where(o=>InScope(o.id)).Take(129).ToArray();
        return Results.Json(new{options=options.Take(128),more=options.Length>128,scopes=ReferenceScopes(role,options.Select(o=>o.id))});
    }

    bool MemberChange(RevisionTarget t,JsonElement items,out JsonElement envelope)
    {
        envelope=default;
        if(!CanEditMembers(t)||ReferenceIds(items) is not {} next)return false;
        var schema=ListSchema(t);
        var role=McpRole();
        var saved=ListValue(t)!.Value;
        if(JsonElement.DeepEquals(saved,items)||next.Distinct(StringComparer.Ordinal).Any(id=>
            !SelectableMember(role,schema,id)))return false;
        envelope=AuthoredList(t)!=null?JsonSerializer.SerializeToElement(JsonSerializer.Serialize(items)):
            TypedDataCatalog.Envelope(true,JsonSerializer.Serialize(items));
        return Valid(t,envelope)&&creation?.Lifetime?.Valid([new RevisionChange(t,Version(t),envelope)],creation)!=false;
    }

    JsonElement ProposedList(RevisionTarget t,JsonElement value)
    {
        if(AuthoredList(t)==null&&value.ValueKind==JsonValueKind.Array)return ReorderedReferences(t,value);
        if(value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==2&&
            value.TryGetProperty("kind",out var kind)&&kind.ValueKind==JsonValueKind.String&&kind.GetString()=="reference-list"&&
            value.TryGetProperty("items",out var items)&&MemberChange(t,items,out var result))return result;
        throw new InvalidOperationException("Check the confirmed list version, compatible project objects and proposal scope");
    }

    internal object McpListChange(string owner,string field,long version,JsonElement items)
    {
        lock(gate)
        {
            var t=new RevisionTarget(owner,field);
            if(!McpTargetVisible(McpRole(),t)||Version(t)!=version||!MemberChange(t,items,out _))
                throw new InvalidOperationException("Check the confirmed list version, compatible project objects and proposal scope");
            var before=ReferenceIds(ListValue(t)!.Value)!;
            var after=ReferenceIds(items)!;
            static int[] Slots(string[] ids,string id)=>Enumerable.Range(0,ids.Length).Where(i=>ids[i]==id).ToArray();
            var changes=before.Union(after,StringComparer.Ordinal).Select(id=>{
                var from=Slots(before,id);var to=Slots(after,id);
                return new{id,from,to,added=Math.Max(0,to.Length-from.Length),removed=Math.Max(0,from.Length-to.Length),
                    unlinked=to.Length==0};
            }).Where(x=>!x.from.SequenceEqual(x.to));
            return new{id=owner,field,version,schema=ListSchema(t),unit="whole-field",indexBase=0,
                changes=changes.ToArray(),operation="workspace_stage",value=new{kind="reference-list",items},
                requires="project proposal and owner approval; no delete, supplier, Build or execution grant"};
        }
    }

    // Exact pair search reads only source fields. A link is neither a
    // containment edge nor proof that a callable object provider exists.
    object[] ListPairs(Role role,string source,string destination,bool readOnly)
    {
        if(typedData==null||(!typedData.CapturedObject(source)&&typedData.DirectSchema(source)==null)||!typedData.LocalMember(source)||
           !ActiveEntry(role,source)||!ActiveEntry(role,destination))return [];
        var rows=new List<object>();
        foreach(var t in journal.Targets(source).Where(ListField).OrderBy(t=>t.FieldId,StringComparer.Ordinal))
        {
            var schema=ListSchema(t);
            if(!ReadableReference(role,t)||!ActiveEntry(role,schema)||!typedData.LocalMember(schema)||
               !AvailableMember(role,destination,schema))continue;
            if(ListValue(t) is not {} array||
                ReferenceIds(array) is not {} ids)continue;
            int[] positions=typedData.IncomingLists.GetValueOrDefault(destination)?.GetValueOrDefault(t)?.Positions??[];
            var change=!readOnly&&CanEditMembers(t);
            rows.Add(new{field=t.FieldId,schema,version=Version(t),positions,indexBase=0,length=ids.Length,
                canAdd=change&&ids.Length<CollectionLimit&&!PendingPresence(destination),canRemove=change&&positions.Length>0,
                next="workspace_read then workspace_inspect referenceList; removal unlinks only"});
        }
        return rows.ToArray();
    }

    object? ListImpact(Role role,string id)
    {
        if(typedData==null||!typedData.CapturedObject(id)||!typedData.LocalMember(id)||!ActiveEntry(role,id))return null;
        var entry=Describe(role,id);
        if((entry.Schema??entry.PresentationSchema) is not {} schema||!ActiveEntry(role,schema))return null;
        bool Visible(RevisionTarget key)=>ListField(key)&&ActiveEntry(role,key.ObjectId)&&ReadableReference(role,key)&&
            ActiveEntry(role,ListSchema(key));
        var current=typedData.IncomingLists.GetValueOrDefault(id);
        var prior=typedData.PriorLists.GetValueOrDefault(id);
        var live=(current??[]).Where(x=>Visible(x.Key)).Take(65).Select(x=>new{
            source=x.Key.ObjectId,field=x.Key.FieldId,version=Version(x.Key),positions=x.Value.Positions}).ToArray();
        var old=(prior??[]).Where(x=>Visible(x.Key)&&journal.OldestHistoryRevision is {} oldest&&x.Value.Revision>=oldest&&
            (current==null||!current.TryGetValue(x.Key,out var now)||!now.Positions.SequenceEqual(x.Value.Positions)))
            .Take(65).Select(x=>new{source=x.Key.ObjectId,field=x.Key.FieldId,revision=x.Value.Revision,
                positions=x.Value.Positions,stillLinked=current?.ContainsKey(x.Key)==true}).ToArray();
        return new{id,schema,revision=journal.Revision,current=live.Take(64),history=old.Take(64),indexBase=0,
            declarations=Array.Empty<object>(),signatures=Array.Empty<object>(),schemaGuard="reference-list",
            more=live.Length>64||old.Length>64,deletion="unverified",
            scope="direct confirmed project reference lists up to 128 items; last displaced positions per field only"};
    }
}
