using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed partial class LocalCollaborationLedger
{
    // Legacy roleIds were migrated by members.js. Titles are display data.
    // Group leadership and membership management are scoped assignments.
    internal sealed record Position(string Person,string Title,string[] Lead,string[] Manage);
    sealed record Image(DisclosureGroup[] Groups,Position[] Positions);
    internal bool Active(string id)=>members.TryGetValue(id,out var m)&&!m.Revoked&&!RetiredKey(m.CredentialHash);
    internal IEnumerable<Position> CurrentPositions=>Directory.Positions.Where(p=>Active(p.Person));

    Audience? ReadDirectory(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Array)
            return Exact<DisclosureGroup[]>(value) is {} old&&ValidPolicy(old)?new Audience(old):null;
        if(Exact<Image>(value) is not {} image||!ValidPolicy(image.Groups)||image.Positions is not {Length:<=MaxMembers})return null;
        var next=new Audience(image.Groups,image.Positions);
        HashSet<string> leads=[],people=[];
        foreach(var p in next.Positions)
        {
            if(p?.Person==null||!people.Add(p.Person)||!Active(p.Person)||p.Title is not {Length:<=60}||
               p.Title.Any(char.IsControl)||p.Title.Trim()!=p.Title||p.Lead==null||p.Manage==null||
               p.Lead.Concat(p.Manage).Any(g=>g==null||!next.Includes(p.Person,g))||
               p.Lead.Concat(p.Manage).Distinct().Count()!=p.Lead.Length+p.Manage.Length||
               p.Lead.Any(g=>!leads.Add(g))||
               (p.Lead.Length+p.Manage.Length>0&&members[p.Person].Mode=="scoped-viewer"))return null;
        }
        return next;
    }
    bool ValidDirectory(JsonElement value)=>ReadDirectory(value)!=null;

    internal Audience WithAssignment(string id,string title,string[] groups,string[] lead,string[] manage)
    {
        if(!Active(id)||title==null||groups==null||manage==null||lead==null||
           groups.Distinct().Count()!=groups.Length||groups.Any(g=>!Directory.Groups.Any(x=>x.Id==g)))
            throw new InvalidOperationException("Unknown member or group");
        var rows=Directory.Groups.Select(g=>g.Members.Contains(id)==groups.Contains(g.Id)?g:
            g with{Members=groups.Contains(g.Id)?g.Members.Append(id).ToArray():g.Members.Where(m=>m!=id).ToArray()}).ToArray();
        var next=new Position(id,title,lead.Order(StringComparer.Ordinal).ToArray(),manage.Order(StringComparer.Ordinal).ToArray());
        var positions=CurrentPositions.Where(p=>p.Person!=id);
        if(title!=""||lead.Length+manage.Length!=0)positions=positions.Append(next);
        var image=new Image(rows,positions.OrderBy(p=>p.Person,StringComparer.Ordinal).ToArray());
        return ReadDirectory(JsonSerializer.SerializeToElement(image,Web))??throw new InvalidOperationException("Invalid assignment");
    }

    // A peer edit is restricted to one membership edge or one manager flag.
    // Verify the structural delta during replay as well as at publication.
    internal bool PermittedEdge(string author,Audience next)
    {
        if(!Active(author)||!Directory.Groups.Select(g=>g.Id).SequenceEqual(next.Groups.Select(g=>g.Id)))return false;
        int count=0;
        foreach(var (a,b) in Directory.Groups.Zip(next.Groups))
        {
            if(!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a),JsonSerializer.SerializeToElement(b with{Members=a.Members})))return false;
            foreach(var id in a.Members.Except(b.Members).Concat(b.Members.Except(a.Members)))
                if(++count!=1||!Active(id)||!Directory.Responsible(author,a.Id)||!Directory.Sees(author,id))return false;
        }
        foreach(var person in members.Keys.Where(Active))
        {
            var a=Directory.PositionFor(person);var b=next.PositionFor(person);
            if(a.Title!=b.Title||!a.Lead.SequenceEqual(b.Lead))return false;
            foreach(var g in a.Manage.Except(b.Manage).Concat(b.Manage.Except(a.Manage)))
                if(++count!=1||!Directory.Responsible(author,g,true)||!Directory.Sees(author,person))return false;
        }
        return count==1;
    }
    internal void SaveImage(long version,Audience next,string author="owner")
    {
        if(version!=AudienceVersion)throw new InvalidOperationException("Stale directory");
        var data=JsonSerializer.SerializeToElement(new Image(next.Groups,next.Positions),Web);
        if(!ValidDirectory(data))throw new InvalidOperationException("Invalid directory");
        if(JsonElement.DeepEquals(data,JsonSerializer.SerializeToElement(new Image(Directory.Groups,Directory.Positions),Web)))return;
        journal.Commit(Guid.NewGuid(),author,[new(AudienceTarget,version,data)]);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Assignment(string Id,string Person,string Title,string[] Groups,string[] Lead,string[] Manage,
        [property:JsonRequired]long Version,[property:JsonRequired]long MemberVersion,[property:JsonRequired]long PolicyVersion,
        [property:JsonRequired]long Revision,[property:JsonRequired]bool Preview);

    object Explain(LocalCollaborationLedger.Member member,LocalCollaborationLedger.Audience directory)
    {
        var result=ParticipantRole(member.Id,member.Mode,member.Object,directory);
        var paths=PolicyPaths(member.Id,directory).ToArray();
        var policy=collaboration!.Policy.Rules;
        var blocked=paths.Select(path=>policy.Where(r=>path.Contains(r.Subject)&&(r.Read==false||r.Write==false))
            .Select(r=>new{r.Key,r.Subject,read=r.Read==false,write=r.Read==false||r.Write==false}).ToArray());
        return new{result.Full,readable=result.Read.Count,writable=result.AllowedWrites?.Count??(result.Write?result.Read.Count:0),
            member.Mode,blocked,visible=directory.Groups.Where(g=>directory.GroupVisible(member.Id,g.Id)).Select(g=>g.Id).ToArray()};
    }

    internal object Assign(Assignment edit)
    {
        lock(gate)
        {
            Expire();
            if(!enrolled||homeApproval==null||journal.IsUncertain||collaboration is not {Available:true} ledger||
               edit.Person==null||!ledger.Active(edit.Person)||ledger.FindMember(edit.Person) is not {} member||
               edit.MemberVersion!=ledger.MemberVersion(edit.Person)||edit.Version!=ledger.AudienceVersion||
               edit.PolicyVersion!=ledger.ContentVersion||edit.Revision!=journal.Revision)
                throw new InvalidOperationException("Reopen the current assignment");
            var before=ledger.Directory;
            var next=ledger.WithAssignment(edit.Person,edit.Title,edit.Groups,edit.Lead,edit.Manage);
            if(edit.Preview)return new{before=Explain(member,before),after=Explain(member,next)};
            ledger.SaveImage(edit.Version,next);
            return DirectoryChanged(before);
        }
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    sealed record TeamChange(string Stamp,string Person,string Group,string Edge,[property:JsonRequired]bool Enabled);
    object Projection(string id)
    {
        var ledger=collaboration!;
        var dir=ledger.Directory;
        var groups=dir.Groups.Where(g=>dir.GroupVisible(id,g.Id)).ToArray();
        var people=ledger.MembersList.Where(m=>ledger.Active(m.Id)&&dir.Sees(id,m.Id)).Select(m=>{
            var p=dir.PositionFor(m.Id);
            return new{m.Id,p.Title,groups=groups.Where(g=>g.Members.Contains(m.Id)).Select(g=>g.Id),
                lead=p.Lead.Where(g=>dir.GroupVisible(id,g)),manage=p.Manage.Where(g=>dir.GroupVisible(id,g)),
                eligible=groups.Where(g=>dir.Responsible(id,g.Id,true)&&dir.Includes(m.Id,g.Id)&&m.Mode!="scoped-viewer").Select(g=>g.Id)};
        });
        return new{groups=groups.Select(g=>new{g.Id,g.Name,manage=dir.Responsible(id,g.Id),lead=dir.Responsible(id,g.Id,true)}),people};
    }
    static string TeamKey(object projection)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(projection)));
    static void TrackTeam(Session s,object view)
    {
        var key=TeamKey(view);
        if(s.TeamDigest==key)return;
        s.TeamDigest=key;
        s.TeamStamp=Guid.NewGuid().ToString("N");
    }
    void RefreshTeams()
    {
        foreach(var s in sessions.Values.Where(s=>s.TeamStamp!=null))
            TrackTeam(s,Projection(s.Role.Name));
    }

    bool Bounded(Session actor,LocalCollaborationLedger.Member target,LocalCollaborationLedger.Audience directory)
    {
        var prior=ParticipantRole(target.Id,target.Mode,target.Object);
        var next=ParticipantRole(target.Id,target.Mode,target.Object,directory);
        var grant=actor.Role;
        static IEnumerable<string> Writes(Role r)=>r.AllowedWrites??(r.Write?r.Read:[]);
        if(next.Full&&!prior.Full&&!grant.Full||next.Write&&!prior.Write&&!grant.Write||
           next.Read.Except(prior.Read).Except(grant.Read).Any()||Writes(next).Except(Writes(prior)).Except(Writes(grant)).Any()||
           (next.Flows??[]).Except(prior.Flows??[]).Except(grant.Flows??[]).Any())return false;
        if(collaboration!.Policy.Rules.Any(r=>r.Key.StartsWith("resource:",StringComparison.Ordinal))){
            if((managedResources??Resources(false)) is not {} ledger)return false;
            var existing=MediaFor(target,ledger,null);
            var available=MediaFor(collaboration.FindMember(grant.Name)!,ledger,null);
            foreach(var f in MediaFor(target,ledger,directory))
                if(!existing.Concat(available).Any(old=>old.Id==f.Id&&(!f.Write||old.Write)))return false;
        }
        return true;
    }

    IResult Team(Session s,TeamChange? change)
    {
        if(!s.Role.Participant||collaboration is not {Available:true} ledger||!ledger.Active(s.Role.Name)||
           ledger.FindMember(s.Role.Name)?.Mode=="scoped-viewer")return Results.StatusCode(403);
        var dir=ledger.Directory;
        if(change!=null){
            if(change.Stamp==null||change.Stamp!=s.TeamStamp||s.TeamDigest!=TeamKey(Projection(s.Role.Name)))return Results.Conflict();
            if(journal.IsUncertain||change.Person==null||ledger.FindMember(change.Person) is not {} target||!ledger.Active(target.Id)||
               change.Group==null||!dir.Sees(s.Role.Name,target.Id)||!dir.Responsible(s.Role.Name,change.Group,change.Edge=="manager"))
                return Results.StatusCode(403);
            var p=dir.PositionFor(target.Id);
            string[] Toggle(string[] ids)=>change.Enabled?ids.Append(change.Group).ToArray():ids.Where(g=>g!=change.Group).ToArray();
            var groups=dir.Groups.Where(g=>g.Members.Contains(target.Id)).Select(g=>g.Id).ToArray();
            try{
                var next=ledger.WithAssignment(target.Id,p.Title,change.Edge=="member"?Toggle(groups):groups,p.Lead,
                    change.Edge=="manager"?Toggle(p.Manage):p.Manage);
                if(!ledger.PermittedEdge(s.Role.Name,next)||!Bounded(s,target,next))return Results.StatusCode(403);
                ledger.SaveImage(ledger.AudienceVersion,next,s.Role.Name);
                DirectoryChanged(dir);
                if(!sessions.ContainsKey(s.Id))return Results.StatusCode(403);
            }catch(InvalidOperationException){return Results.Conflict();}
        }
        var view=Projection(s.Role.Name);
        TrackTeam(s,view);
        return Results.Json(new{s.TeamStamp,view});
    }
}
