using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// A directory audience does not grant or deny content access. Member modes,
// project roles, saved files and runtime capabilities have separate owners.
internal sealed partial class LocalCollaborationLedger
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record DisclosureGroup(
        [property:JsonRequired]string Id,[property:JsonRequired]string Name,
        [property:JsonRequired]string? ParentId,[property:JsonRequired]string[] Members,
        [property:JsonRequired]bool VisibleToMembers,[property:JsonRequired]string[]? VisibleToGroupIds);

    const string DirectoryPolicy="directory-audience";
    internal const string Unassigned="@unassigned";
    static readonly RevisionTarget AudienceTarget=new(DirectoryPolicy,"groups");
    internal long AudienceVersion=>journal.Contains(AudienceTarget)?journal.Get(AudienceTarget).Version:0;

    // Index each ancestor chain and each membership once per policy change.
    // Null = public, empty audience = no outsiders. A member of a hidden
    // classification cannot use a second membership as an external viewer.
    internal sealed class Audience
    {
        internal readonly DisclosureGroup[] Groups;
        readonly Dictionary<string,HashSet<string>> memberships=new(StringComparer.Ordinal);
        readonly Dictionary<string,DisclosureGroup[]> paths=new(StringComparer.Ordinal);
        internal readonly Position[] Positions;
        internal Position PositionFor(string id)=>Positions.FirstOrDefault(p=>p.Person==id)??new(id,"",[],[]);
        internal bool Responsible(string id,string group,bool leadOnly=false)
        {
            var p=PositionFor(id);
            return p.Lead.Any(g=>Within(group,g))||!leadOnly&&p.Manage.Any(g=>Within(group,g));
        }
        internal bool Includes(string id,string group)=>memberships.GetValueOrDefault(id)?.Contains(group)==true;
        internal Audience(DisclosureGroup[] groups,Position[]? positions=null)
        {
            Groups=groups;Positions=positions??[];
            var byId=groups.ToDictionary(g=>g.Id,StringComparer.Ordinal);
            foreach(var g in groups)
            {
                var path=new List<DisclosureGroup>();
                var seen=new HashSet<string>(StringComparer.Ordinal);
                for(DisclosureGroup? p=g;p!=null;p=p.ParentId==null?null:byId[p.ParentId])
                {
                    if(!seen.Add(p.Id))throw new InvalidDataException("Cyclic group ancestry");
                    path.Add(p);
                }
                paths[g.Id]=path.ToArray();
                foreach(var id in g.Members)
                {
                    if(!memberships.TryGetValue(id,out var ids))memberships[id]=ids=new(StringComparer.Ordinal);
                    ids.UnionWith(seen);
                }
            }
        }
        internal bool Within(string id,string ancestor)=>paths.TryGetValue(id,out var p)&&p.Any(g=>g.Id==ancestor);
        internal bool GroupVisible(string viewer,string id)
        {
            if(!paths.TryGetValue(id,out var path))return false;
            if(viewer=="owner"||Responsible(viewer,id))return true;
            var ids=memberships.GetValueOrDefault(viewer);
            return path.All(g=>ids?.Contains(g.Id)==true?g.VisibleToMembers:
                g.VisibleToGroupIds==null||g.VisibleToGroupIds.Any(a=>a==Unassigned?ids==null:ids?.Contains(a)==true));
        }
        internal string[] Labels(string viewer,string subject)=>Groups
            .Where(g=>g.Members.Contains(subject)&&GroupVisible(viewer,g.Id)).Select(g=>g.Name).ToArray();
        internal bool Sees(string viewer,string subject)=>viewer=="owner"||subject=="owner"||viewer==subject||
            !memberships.ContainsKey(subject)||Groups.Any(g=>g.Members.Contains(subject)&&GroupVisible(viewer,g.Id));
    }
    internal Audience Directory{get;private set;}=new([]);

    bool ValidPolicy(DisclosureGroup[]? groups)
    {
        if(groups==null||groups.Length>MaxMembers)return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var g in groups)
        {
            if(g==null||!Guid.TryParseExact(g.Id,"N",out var id)||id==Guid.Empty||g.Id!=id.ToString("N")||!ids.Add(g.Id)||
               string.IsNullOrWhiteSpace(g.Name)||g.Name.Length>80||g.Name.Trim()!=g.Name||g.Name.Any(char.IsControl)||
               g.Members==null||g.Members.Length>MaxMembers||g.Members.Any(m=>m==null||!members.ContainsKey(m))||
               g.Members.Distinct(StringComparer.Ordinal).Count()!=g.Members.Length||
               g.VisibleToGroupIds is {} a&&(a.Length>MaxMembers+1||a.Distinct(StringComparer.Ordinal).Count()!=a.Length))return false;
        }
        if(Policy.Rules.Any(r=>r.Subject.StartsWith("group:",StringComparison.Ordinal)&&!ids.Contains(r.Subject[6..])))return false;
        if(groups.Any(g=>g.ParentId!=null&&!ids.Contains(g.ParentId)))return false;
        try
        {
            var policy=new Audience(groups);
            return groups.All(g=>g.VisibleToGroupIds==null||g.VisibleToGroupIds.All(a=>
                a==Unassigned||ids.Contains(a)&&!policy.Within(a,g.Id)));
        }
        catch(InvalidDataException){return false;}
    }
    internal void SaveDirectory(long version,DisclosureGroup[] groups)
    {
        if(version!=AudienceVersion||!ValidPolicy(groups))throw new InvalidOperationException("Invalid or stale group disclosure");
        var next=new Audience(groups);
        var positions=CurrentPositions.Select(p=>p with{
            Lead=p.Lead.Where(g=>next.Includes(p.Person,g)).ToArray(),
            Manage=p.Manage.Where(g=>next.Includes(p.Person,g)).ToArray()}).ToArray();
        SaveImage(version,new(groups,positions));
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal object SetDirectory(long version,LocalCollaborationLedger.DisclosureGroup[] groups)
    {
        lock(gate)
        {
            if(!enrolled||homeApproval==null||collaboration is not {Available:true})
                throw new InvalidOperationException("Owner home required");
            var before=collaboration.Directory;
            collaboration.SaveDirectory(version,groups);
            // Invalidate affected open pickers over the existing event stream.
            // A policy edit unrelated to a viewer must not become a global signal.
            return DirectoryChanged(before);
        }
    }
    object DirectoryChanged(LocalCollaborationLedger.Audience before)
    {
            var after=collaboration!.Directory;
            if(before!=after)RefreshContentRoles(true);
            if(before!=after)
                foreach(var viewer in sessions.Values.Where(YogiAllowed))
                {
                    var id=viewer.Role.Name;
                    if(sessions.Values.Any(s=>s.Role.Name!=id&&YogiAllowed(s)&&
                       (before.Sees(id,s.Role.Name)!=after.Sees(id,s.Role.Name)||
                        !before.Labels(id,s.Role.Name).SequenceEqual(after.Labels(id,s.Role.Name)))))
                        viewer.RecipientEpoch++;
                }
            RefreshTeams();
            return Participants();
    }
}
