using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed partial class TargetCollaborationProbe
{
    IEnumerable<List<string>> PolicyPaths(string name,LocalCollaborationLedger.Audience? proposed=null)
    {
        var directory=proposed??collaboration!.Directory;
        foreach(var source in directory.Groups.Where(g=>g.Members.Contains(name)).Select(g=>g.Id).DefaultIfEmpty(LocalCollaborationLedger.Unassigned))
        {
            var path=directory.Groups.Where(g=>directory.Within(source,g.Id)).Select(g=>"group:"+g.Id)
                .Append("everyone").Append("member:"+name).ToList();
            if(source==LocalCollaborationLedger.Unassigned)path.Add(source);
            yield return path;
        }
    }
    bool ValidMediaEdit(ContentEdit edit)
    {
        static bool Media(LocalCollaborationLedger.Rule r)=>r.Key.StartsWith("resource:",StringComparison.Ordinal);
        var old=collaboration!.Policy.Rules.Where(Media).ToHashSet();
        var next=edit.Policy.Rules.Where(Media).ToHashSet();
        if(old.SetEquals(next))return true;
        if(Resources(false) is not {} ledger||edit.ResourceVersion!=ledger.CurrentRevision)return false;
        var ids=ledger.ShareCatalog().Select(n=>n.Id).ToHashSet();
        return next.Except(old).All(r=>ids.Contains(r.Key[9..]));
    }
    // Cache only the authorized projection. A private edit must not notify
    // other viewers or disclose the managed journal's global revision.
    sealed record MediaRow(string Id,string Name,string Type,string Hash,bool Write);
    sealed record MediaView(string Stamp,MediaRow[] Files);
    sealed record MediaCache(long Revision,long Policy,long Groups,MediaView View);
    readonly Dictionary<string,MediaCache> peerMedia=[];
    MediaView? MediaSnapshot(Session s)
    {
        if(!s.Role.Participant||collaboration?.FindMember(s.Role.Name) is not {Revoked:false,Mode:"editor" or "viewer"} member||
           !collaboration.Policy.Rules.Any(r=>r.Key.StartsWith("resource:",StringComparison.Ordinal)))return null;
        try
        {
            var ledger=managedResources??Resources(false);
            if(ledger==null)return null;
            var old=peerMedia.GetValueOrDefault(s.Id);
            if(old!=null&&old.Revision==ledger.CurrentRevision&&old.Policy==collaboration.ContentVersion&&old.Groups==collaboration.AudienceVersion)return old.View;
            var files=MediaFor(member,ledger,null);
            // Renew authority even on a revoke followed by an identical re-grant.
            var view=old!=null&&old.Policy==collaboration.ContentVersion&&old.Groups==collaboration.AudienceVersion&&old.View.Files.SequenceEqual(files)?
                old.View:new MediaView(NewId(),files.ToArray());
            peerMedia[s.Id]=new(ledger.CurrentRevision,collaboration.ContentVersion,collaboration.AudienceVersion,view);
            return view;
        }
        catch(Exception ex) when(ex is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException)
        {peerMedia.Remove(s.Id);return null;}
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PeerMedia(string Id,string Hash,string Stamp,string? Text=null);
    IResult OpenMedia(Session s,PeerMedia input)
    {
        if(MediaSnapshot(s) is not {} view||view.Files.FirstOrDefault(f=>f.Id==input.Id) is not {} row||
           input.Text!=null&&!row.Write)return Results.StatusCode(403);
        if(input.Stamp!=view.Stamp||row.Hash!=input.Hash)return Results.StatusCode(409);
        try
        {
            var ledger=Resources(false)!;
            if(input.Text!=null)
            {
                ChangeResourceContent(new("",ledger.CurrentRevision,Guid.NewGuid().ToString("N"),row.Id,row.Hash,input.Text));
                return Results.Json(new{saved=true});
            }
            var data=JsonSerializer.SerializeToElement(ledger.Read(new("",row.Id,row.Hash)));
            return Results.Json(new{data=data.GetProperty("data"),preview=data.GetProperty("preview"),editorText=data.GetProperty("editorText")});
        }
        catch(Exception ex) when(ex is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {return Results.StatusCode(409);}
    }
    bool ReadableBody(Role role,RevisionTarget t)=>t.FieldId.StartsWith("body:",StringComparison.Ordinal)&&
        publicProjection?.WorkerProof(t) is {} proof&&role.Read.Contains(proof.Function)&&role.Read.Contains(proof.Implementation)&&
        CatalogContains(proof.Function)&&CatalogContains(proof.Implementation);
    bool ReadableOrigin(Role role,RevisionTarget t)
    {
        var entry=typedData?.Find(new(t.ObjectId,TypedDataCatalog.Prefix+t.FieldId));
        if(entry==null)return true;
        return entry.Contract.Kind=="general"&&entry.Contract.Cardinality=="single"&&role.Read.Contains(entry.Contract.Origin)&&
            journal.Contains(entry.Target)&&(TypedDataCatalog.Local(journal.Get(entry.Target).Value)||
            entry.FallbackOrigin!=null&&role.Read.Contains(entry.FallbackOrigin));
    }
    // A typed value is a separate journal target from its effective display.
    // Never include raw reference values, callable defaults or hidden parents.
    bool ProjectedValue(Role role,RevisionTarget t) =>
        t.FieldId.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)&&
        role.Read.Contains(t.ObjectId)&&CatalogContains(t.ObjectId)&&journal.Contains(t)&&
        typedData?.Find(t) is {IsDefault:false,RawRoot:false} e&&!typedData.IsGrouped(t)&&
        e.Contract.Kind=="general"&&e.Contract.Type is "int" or "bool" or "string" or "float" or "double" or "long"&&
        role.Read.Contains(e.Contract.Origin)&&(e.FallbackOrigin==null||role.Read.Contains(e.FallbackOrigin))&&
        Widgets?.IsResource(new(t.ObjectId,e.Field))!=true&&Widgets?.OwnerOnlyReference(new(t.ObjectId,e.Field))!=true&&
        semantic?.TypedTransfer?.Destination(t.ObjectId)==null&&semantic?.Retired(t.ObjectId)!=true&&
        functions?.GameObject(t.ObjectId)!=true;

    bool LimitedGroup(Role role,TargetBasis[] group,TargetBasis[]? basis)=>
        FlowBundle(role,group,basis)||
        role.AllowedWrites!=null&&role.Write&&group.Length is >=2 and <=64&&basis is not {Length:>0}&&
        group.All(i=>i!=null&&!string.IsNullOrEmpty(i.Id)&&!string.IsNullOrEmpty(i.Field)&&ScalarPermission(role,Key(i)));
    bool GroupVoter(Session s,TargetBasis[] group,TargetBasis[] basis)=>s.Role.Write&&
        (FullRole(s.Role)?group.Concat(basis).All(i=>GroupCanReceive(s.Role,group,Key(i))):LimitedGroup(s.Role,group,basis));

    GroupUndoPlan? LimitedInverse(Session author,long revision)
    {
        if(!integrated||!author.Role.Write||journal.IsUncertain||revision<1||
           journal.RetainedHistorySince(revision) is not [var first,..]||first.Revision!=revision||
           first.Author!=author.Role.Name||first.WorkerOrigin!=null||first.Changes.Length is <2 or >64)return null;
        var group=first.Changes.Select(c=>new TargetBasis(c.Target.ObjectId,c.Target.FieldId,c.After.Version)).ToArray();
        if(!LimitedGroup(author.Role,group,[])||!CurrentTableGroup(author,group,[])||
           first.Changes.Any(c=>c.Before==null||!JsonElement.DeepEquals(journal.Get(c.Target).Value,c.After.Value)))return null;
        return new(group,[],first.Changes.Select(c=>new RevisionChange(c.Target,c.After.Version,c.Before!.Value)).ToArray());
    }
    IResult ReadComposite(Session s,string id)
    {
        if(!CatalogContains(id)||journal.IsUncertain)return Results.StatusCode(403);
        var fields=new Dictionary<string,object>();
        foreach(var t in journal.Targets(id))
        {
            if(!CanReadField(s.Role,t)||!journal.Contains(t))continue;
            var saved=journal.Get(t);
            if(t.FieldId==SemanticDeclarationCreation.Description&&saved.Value.ValueKind==JsonValueKind.String)
                fields[t.FieldId]=new{saved.Version,saved.Value,type="string",canWrite=false};
            else if(ProjectedValue(s.Role,t)&&typedData!.Find(t) is {} data)
                fields[t.FieldId]=new{saved.Version,saved.Value,type=TypedDataCatalog.Type,canWrite=MayWrite(s,t),
                    dataPath=typedData.DataPath(data),dataSchemaOrigin=data.Contract.Origin,dataField=data.Field,
                    dataKind=data.Contract.Kind,dataCardinality=data.Contract.Cardinality,dataType=data.Contract.Type,
                    dataContract=typedData.Visual(data),datumOrigin=TypedDataCatalog.Local(saved.Value)?id:data.FallbackOrigin,
                    data.FallbackOrigin,data.CanInherit,data.Fallback,independentValue=true,related=Array.Empty<string>(),isPath=false,isGroup=false,isDefault=false};
            else if(descriptors.TryGetValue(t,out var field))
            {
                if(typedData?.Find(new(id,TypedDataCatalog.Prefix+t.FieldId)) is {} entry)
                {
                    var datum=journal.Get(entry.Target);
                    if(TypedDataCatalog.Text(datum.Value)==null)continue;
                    saved=typedData.EffectiveProjection(t,field,journal,saved);
                    fields[t.FieldId]=new{saved.Version,saved.Value,field.Type,canWrite=false,
                        dataSchemaOrigin=entry.Contract.Origin,datumOrigin=TypedDataCatalog.Local(datum.Value)?id:entry.FallbackOrigin};
                }
                else fields[t.FieldId]=new{saved.Version,saved.Value,field.Type,canWrite=MayWrite(s,t)};
            }
        }
        return Results.Json(new{id,sharedFlow=SharedFlow(s.Role,id),eventCursor=s.Cursor,entry=Describe(s.Role,id),
            navigation=catalog.Navigation(id,other=>s.Role.Read.Contains(other)&&CatalogContains(other)),fields});
    }

    List<MediaRow> MediaFor(LocalCollaborationLedger.Member member,ManagedResourceLedger ledger,LocalCollaborationLedger.Audience? proposed)
    {
            var nodes=ledger.ShareCatalog().ToDictionary(n=>n.Id);
            var paths=PolicyPaths(member.Id,proposed).Select(subjects=>collaboration!.Policy.Rules.Where(r=>subjects.Contains(r.Subject)).ToArray()).ToArray();
            List<MediaRow> files=[];
            foreach(var file in nodes.Values.Where(n=>!n.Folder))
            {
                HashSet<string> keys=["project","domain:resource","resource:"+file.Id];
                for(var parent=file.Parent;parent!=null;parent=nodes[parent].Parent)
                    if(!keys.Add("resource:"+parent))throw new InvalidOperationException();
                bool Permit(bool write)=>paths.Any(path=>{
                    var limits=path.Where(r=>keys.Contains(r.Key)).ToArray();
                    return !limits.Any(r=>r.Read==false||write&&r.Write==false)&&
                        limits.Any(r=>r.Key.StartsWith("resource:",StringComparison.Ordinal)&&r.Read==true)&&
                        (!write||limits.Any(r=>r.Key.StartsWith("resource:",StringComparison.Ordinal)&&r.Write==true));
                });
                if(Permit(false))files.Add(new(file.Id,file.Name,file.Type!,file.Hash!,member.Mode=="editor"&&file.Text&&Permit(true)));
            }
            return files;
    }
}
