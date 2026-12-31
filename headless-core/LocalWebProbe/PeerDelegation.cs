using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed partial class TargetCollaborationProbe
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PeerTask(string Helper,string Target,string Field,long Version,long Revision,string Text,string? Cancel=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Delegation(string Id,string Ticket,bool Approve);
    sealed record Ticket(Session Session,LocalSupervisionHost Host,PeerTask Input,long Policy,long Groups);
    readonly Dictionary<string,Ticket> tickets=[];
    void ReleasePeer(Session s)
    {
        peerMedia.Remove(s.Id);
        foreach(var id in tickets.Where(p=>p.Value.Session==s).Select(p=>p.Key).ToArray())tickets.Remove(id);
    }
    bool Eligible(Role role,RevisionTarget t)=>role.Write&&role.Read.Contains(t.ObjectId)&&ReadableBody(role,t)&&WorkerSourceAllowed(t)&&
        (role.AllowedWrites==null||role.AllowedWrites.Contains(t.ObjectId)&&role.AllowedWrites.Contains(publicProjection!.WorkerProof(t)!.Function));
    IResult PeerFunctions(Session s)
    {
        if(!Observations(s.Role).Any(h=>h.AssignTasks))return Results.StatusCode(403);
        var rows=s.Role.Read.SelectMany(id=>journal.Targets(id)).Where(t=>Eligible(s.Role,t)).Select(t=>
            new{target=t.ObjectId,field=t.FieldId,version=journal.Get(t).Version,function=publicProjection!.WorkerProof(t)!.Function}).ToArray();
        return Results.Json(new{revision=journal.Revision,rows});
    }
    bool Live(Ticket t)
    {
        var r=t.Input;var target=new RevisionTarget(r.Target,r.Field);
        return sessions.GetValueOrDefault(t.Session.Id)==t.Session&&SharedHost==t.Host&&collaboration?.ContentVersion==t.Policy&&
            collaboration.AudienceVersion==t.Groups&&journal.Revision==r.Revision&&
            Observations(t.Session.Role).Any(h=>h.Id==r.Helper&&h.AssignTasks)&&Eligible(t.Session.Role,target)&&journal.Get(target).Version==r.Version;
    }
    object[] PendingRequests()
    {
        foreach(var key in tickets.Where(p=>!Live(p.Value)).Select(p=>p.Key).ToArray())tickets.Remove(key);
        return tickets.Select(p=>(object)new{ticket=p.Key,requester=p.Value.Session.Role.Name,input=p.Value.Input}).ToArray();
    }
    IResult QueueTask(Session s,PeerTask request)
    {
        if(request.Cancel is {} key)
        {
            if(tickets.GetValueOrDefault(key)?.Session!=s)return Results.StatusCode(403);
            tickets.Remove(key);return Results.Json(new{cancelled=true});
        }
        if(string.IsNullOrWhiteSpace(request.Text)||request.Text.Length>1000||string.IsNullOrEmpty(request.Target)||
           string.IsNullOrEmpty(request.Field)||SharedHost is not {} host||collaboration==null||
           !Observations(s.Role).Any(h=>h.Id==request.Helper&&h.AssignTasks)||!Eligible(s.Role,new(request.Target,request.Field)))return Results.StatusCode(403);
        PendingRequests();
        var ticket=new Ticket(s,host,request,collaboration.ContentVersion,collaboration.AudienceVersion);
        if(!Live(ticket)||tickets.Values.Any(t=>t.Session.Role.Name==s.Role.Name&&t.Input.Target==request.Target&&t.Input.Field==request.Field))
            return Results.StatusCode(409);
        string id=NewId();tickets.Add(id,ticket);return Results.Json(new{ticket=id,status="queued"});
    }
    // The requester receives neither the host's sequence nor a Worker capability.
    // Dispatch creates an ordinary owner task. Start and review remain separate.
    internal IResult ResolveDelegate(LocalSupervisionHost host,Delegation request)=>host.WithSequence(sequence=>
    {
        lock(gate)
        {
            Expire();RefreshContentRoles();
            if(request.Ticket==null||!tickets.Remove(request.Ticket,out var t)||host!=t.Host||!Live(t))return Results.StatusCode(409);
            if(!request.Approve)return Results.Json(new{declined=true});
            var r=t.Input;
            return host.Send(new(request.Id,"assign-source",sequence,Actor:"chief",Team:r.Helper,Task:"peer-"+request.Ticket,
                Text:r.Text,Target:r.Target,Field:r.Field),basis:CaptureWorkerSource(r.Target,r.Field),project:this);
        }
    });
}
