using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed partial class LocalCollaborationLedger
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Rule(string Subject,string Key,bool? Read,bool? Write);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Share(string Subject,string Helper,bool? Observe,bool? InspectTasks,bool? Chat,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]bool? AssignTasks=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Content(Rule[] Rules,Share[] Helpers);
    internal Content Policy{get;private set;}=new([],[]);
    static readonly RevisionTarget ContentTarget=new("content-policy","policy");
    internal long ContentVersion=>journal.Contains(ContentTarget)?journal.Get(ContentTarget).Version:0;
    internal static readonly string[] Domains=["concept","info","feature","module","visual","io","resource"];
    bool ValidContent(Content? policy)
    {
        bool Person(string s)=>s=="everyone"||s!=null&&s.StartsWith("member:",StringComparison.Ordinal)&&members.ContainsKey(s[7..]);
        if(policy?.Rules is not {Length:<=2048} rules||policy.Helpers is not {Length:<=512} helpers)return false;
        var used=new HashSet<(string,string)>();
        foreach(var r in rules)
        {
            if(r==null||r.Key is not {Length:>0 and <=519}||r.Key.Any(char.IsControl)||r.Read==null&&r.Write==null||
               !used.Add((r.Subject,r.Key))||!Person(r.Subject)&&r.Subject!=Unassigned&&!Directory.Groups.Any(g=>r.Subject=="group:"+g.Id)||
               r.Key!="project"&&!Domains.Any(d=>r.Key=="domain:"+d)&&!(r.Key.StartsWith("object:",StringComparison.Ordinal)&&r.Key.Length>7)&&!(r.Key.StartsWith("resource:",StringComparison.Ordinal)&&ManagedResourceLedger.Id(r.Key[9..])))return false;
        }
        used.Clear();
        foreach(var h in helpers)
            if(h==null||!Person(h.Subject)||h.Helper is not {Length:>0 and <=128}||h.Helper.Any(char.IsControl)||
               h.Observe==null&&h.InspectTasks==null&&h.Chat==null&&h.AssignTasks==null||!used.Add((h.Subject,h.Helper)))return false;
        return true;
    }
    internal void SaveContent(long version,Content policy)
    {
        if(version!=ContentVersion||!ValidContent(policy))throw new InvalidOperationException("Invalid or stale access rules");
        var data=JsonSerializer.SerializeToElement(policy,Web);
        if(!JsonElement.DeepEquals(data,JsonSerializer.SerializeToElement(Policy,Web)))
            journal.Commit(Guid.NewGuid(),"owner",[new(ContentTarget,version,data)]);
    }
}
internal sealed partial class TargetCollaborationProbe
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ContentEdit(string Id,long Version,long AudienceVersion,long Revision,LocalCollaborationLedger.Content Policy,long? ResourceVersion=null);
    sealed record ScopeNode(string Id,string Name,string Domain,string[] Parents);
    long scopeRevision=-1;
    Dictionary<string,ScopeNode> scopeNodes=new(StringComparer.Ordinal);
    Dictionary<string,ScopeNode> ScopeNodes()
    {
        if(scopeRevision==journal.Revision)return scopeNodes;
        var nodes=new Dictionary<string,ScopeNode>(StringComparer.Ordinal);
        foreach(var id in roles[Tokens["writerA"]].Read.Where(CatalogContains))
        {
            var entry=catalog.Describe(id,objectFields.GetValueOrDefault(id,[]),false,false,false,false);
            var parents=new[]{catalog.VisibleRelation(id,"editor-folder",_=>true),catalog.VisibleRelation(id,"extends",_=>true)}
                .OfType<string>().Distinct().ToArray();
            var domain=rigAssets?.Pair(id)!=null?"visual":entry.BrowserGroup??"concept";
            nodes[id]=new(id,entry.DisplayName??id,domain,parents);
        }
        scopeRevision=journal.Revision;return scopeNodes=nodes;
    }
    internal object ContentTree()
    {
        lock(gate)
        {
            var ledger=homeApproval==null||workspaceKey==null?null:Resources(false);
            return new{resourceVersion=ledger?.CurrentRevision??0,resources=ledger?.ShareCatalog()??[],revision=journal.Revision,domains=LocalCollaborationLedger.Domains,objects=ScopeNodes().Values.ToArray()};
        }
    }
    internal object SetContent(ContentEdit request)
    {
        lock(gate)
        {
            if(!enrolled||homeApproval==null||collaboration is not {Available:true}||journal.IsUncertain||
               request.Revision!=journal.Revision||request.AudienceVersion!=collaboration.AudienceVersion||
               request.Policy?.Rules==null||request.Policy.Helpers==null||
               request.Policy.Rules.Any(r=>r?.Key==null||r.Key.StartsWith("object:",StringComparison.Ordinal)&&!ScopeNodes().ContainsKey(r.Key[7..])&&!collaboration.Policy.Rules.Contains(r))||
               !ValidMediaEdit(request)||request.Policy.Helpers.Any(h=>h==null||!AvailableHelpers().Any(a=>a.Id==h.Helper)&&!collaboration.Policy.Helpers.Contains(h)))
                throw new InvalidOperationException("Open current project and helper contracts");
            collaboration.SaveContent(request.Version,request.Policy);
            RefreshContentRoles(true);
            return Participants();
        }
    }
    Role ParticipantRole(string name,string mode,string? single,LocalCollaborationLedger.Audience? proposed=null)
    {
        bool full=mode!="scoped-viewer",editor=mode=="editor";
        var read=full?roles[Tokens["writerA"]].Read.ToHashSet(StringComparer.Ordinal):new HashSet<string>([single!],StringComparer.Ordinal);
        if(collaboration is not {Policy.Rules.Length:>0})return new(name,read,editor,full,true,!full);
        var paths=PolicyPaths(name,proposed);
        var rules=collaboration.Policy.Rules.ToDictionary(r=>(r.Subject,r.Key));

        var nodes=ScopeNodes();
        var flows=new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> Resolve(bool write)
        {
            var result=new HashSet<string>(StringComparer.Ordinal);
            // A single membership must cover every parent and domain on the path.
            foreach(var subjects in paths)
            {
                bool Permit(string key)=>subjects.All(subject=>!rules.TryGetValue((subject,key),out var r)||r.Read!=false&&(!write||r.Write!=false));
                if(!Permit("project"))continue;
                var cache=new Dictionary<string,bool>();
                bool Allowed(string id)
                {
                    if(cache.TryGetValue(id,out var ok))return ok;
                    cache[id]=false;
                    return cache[id]=nodes.TryGetValue(id,out var n)&&Permit("domain:"+n.Domain)&&Permit("object:"+id)&&n.Parents.All(Allowed);
                }
                result.UnionWith(read.Where(Allowed));
                if(write&&functions!=null)
                    foreach(var r in collaboration.Policy.Rules.Where(r=>r.Write==true&&r.Key.StartsWith("object:",StringComparison.Ordinal)&&subjects.Contains(r.Subject)))
                    {
                        string body=r.Key[7..];
                        if(functions.FlowFor(body) is {} fn&&functions.BodyOf(fn).ObjectId==body&&read.Contains(body)&&read.Contains(fn)&&Allowed(body)&&Allowed(fn))
                            flows.Add(body);
                    }
            }
            return result;
        }
        var allowed=Resolve(false);
        var writes=editor?Resolve(true):new HashSet<string>();
        if(!full)return new(name,allowed,false,false,true,true);
        if(allowed.SetEquals(read.Where(CatalogContains))&&(!editor||writes.SetEquals(allowed)))
            return new(name,read,editor,full,true,!full,null,flows);
        // Reuse the bounded transfer format. Subgraphs and source texts may
        // contain references to excluded objects. Never copy them as strings.
        return new(name,allowed,writes.Count>0,false,true,true,writes,flows);
    }
    long checkedRevision=-1;
    void RefreshContentRoles(bool changed=false)
    {
        if(collaboration==null||!changed&&(checkedRevision==journal.Revision||collaboration.Policy.Rules.Length==0))return;
        foreach(var member in collaboration.MembersList.Where(m=>!m.Revoked))
        {
            if(!roles.TryGetValue(member.CredentialHash,out var old))continue;
            var next=ParticipantRole(member.Id,member.Mode,member.Object);
            if((old.Flows??[]).SetEquals(next.Flows??[])&&old.Full==next.Full&&old.Write==next.Write&&old.Read.SetEquals(next.Read)&&
               (old.AllowedWrites==null?next.AllowedWrites==null:next.AllowedWrites!=null&&old.AllowedWrites.SetEquals(next.AllowedWrites)))continue;
            foreach(var session in sessions.Values.Where(s=>s.Role==old).ToArray())ReleaseSession(session);
            roles[member.CredentialHash]=next;
        }
        checkedRevision=journal.Revision;
    }
    static string? ScopeIdentity(Role role)=>role.AllowedWrites==null?null:
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{
            flows=role.Flows?.Order(StringComparer.Ordinal),ids=role.Read.Order(StringComparer.Ordinal),writes=role.AllowedWrites.Order(StringComparer.Ordinal)})));
    bool ScalarRead(Role role,RevisionTarget t)=>role.Read.Contains(t.ObjectId)&&
        (t.FieldId==SemanticDeclarationCreation.Description||ReadableBody(role,t)||PrimitiveRead(role,t)||ProjectedValue(role,t));
    bool PrimitiveRead(Role role,RevisionTarget t)=>role.Read.Contains(t.ObjectId)&&!t.FieldId.Contains(':')&&
        ScopedField(t)&&ReadableOrigin(role,t)&&catalog.Describe(t.ObjectId,objectFields.GetValueOrDefault(t.ObjectId,[]),false,false,false,false).Kind=="object"&&
        Widgets?.IsResource(t)!=true&&Widgets?.OwnerOnlyReference(t)!=true;
    bool ScalarPermission(Role role,RevisionTarget t)=>role.AllowedWrites?.Contains(t.ObjectId)==true&&(PrimitiveRead(role,t)||ProjectedValue(role,t))&&
        descriptors[t].Writable&&journal.Contains(t)&&Basis(t).Length==0&&Affected(t).Length==0;
}
