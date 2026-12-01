using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

// Disposable, fixed-schema, single-server collaboration proof.
internal sealed class TargetCollaborationProbe : IDisposable
{
    const string SessionHeader = "X-Target-Session";
    const int Count = 6;
    const int ProposalSeconds = 25;
    const int SessionSeconds = 40;
    static string Id(int index) => $"Probe.App::Item{index}";
    static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    static long Now() => Stopwatch.GetTimestamp();
    static long Deadline(int seconds) => Now() + seconds * Stopwatch.Frequency;
    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    readonly TargetFieldStore store;
    readonly object gate = new();
    readonly Dictionary<string, Role> roles = new(StringComparer.Ordinal);
    readonly Dictionary<string, Session> sessions = new(StringComparer.Ordinal);
    readonly Dictionary<Target, Field> fields = [];
    readonly Dictionary<string, Proposal> proposals = new(StringComparer.Ordinal);
    readonly Dictionary<Target, string> pending = [];
    readonly Dictionary<Target, (string Code, int? NativeCode)> uncertain = [];
    public Dictionary<string,string> Tokens { get; } = new();

    sealed record Role(string Name, HashSet<string> Read, bool Write);
    sealed record Target(string Id, string Field);
    sealed record Saved(long Version, JsonElement Value);
    sealed record Field(TargetFieldFile File, Saved Saved);
    sealed record Notice(long Cursor, string Id, object Payload);
    sealed class Session(string id, Role role)
    {
        public string Id { get; } = id;
        public Role Role { get; } = role;
        public HashSet<string> Open { get; } = new(StringComparer.Ordinal);
        public Queue<Notice> Events { get; } = new();
        public long Cursor, ReplayFloor, LastSeen = Now();
    }
    sealed class Proposal(string id, Target target, long version, Session author, IEnumerable<Session> voters)
    {
        public string Id { get; } = id;
        public Target Target { get; } = target;
        public long Version { get; } = version;
        public Session Author { get; } = author;
        public HashSet<string> Awaiting { get; } = voters.Select(v=>v.Id).ToHashSet(StringComparer.Ordinal);
        public long Expires { get; } = Deadline(ProposalSeconds);
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record OpenRequest([property: JsonRequired] string Id);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ProposeRequest([property: JsonRequired] string Id, [property: JsonRequired] string Field, [property: JsonRequired] long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record VoteRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SubmitRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] JsonElement Value);

    TargetCollaborationProbe(string directory)
    {
        store = TargetFieldStore.Create(directory);
        try
        {
            var ids = Enumerable.Range(0,Count).Select(Id).ToArray();
            AddRole("writerA",ids,true);
            AddRole("writerB",ids,true);
            AddRole("reader",ids,false);
            AddRole("limited",[Id(1)],false);
            for (int i=0;i<Count;i++)
            {
                AddField(i,"Count",JsonSerializer.SerializeToElement(i));
                AddField(i,"Name",JsonSerializer.SerializeToElement($"Object {i}"));
            }
            store.CompleteInitialization();
        }
        catch { store.Dispose(); throw; }
    }

    void AddRole(string name,string[] ids,bool write)
    {
        string token=NewId();
        roles.Add(token,new(name,ids.ToHashSet(StringComparer.Ordinal),write));
        Tokens.Add(name,token);
    }
    void AddField(int index,string name,JsonElement value)
    {
        var saved=new Saved(1,value);
        var file=store.CreateField($"item{index}-{name}.json",JsonSerializer.SerializeToUtf8Bytes(saved,Json));
        fields.Add(new(Id(index),name),new(file,saved));
    }

    Role? Authenticate(HttpContext c)
    {
        string auth=c.Request.Headers.Authorization.ToString();
        return auth.StartsWith("Bearer ",StringComparison.Ordinal)&&roles.TryGetValue(auth[7..],out var role)?role:null;
    }
    IResult Connect(HttpContext c)
    {
        lock(gate)
        {
            Expire();
            var role=Authenticate(c);
            if(role is null)return Results.Unauthorized();
            if(sessions.Count>=64)return Results.StatusCode(429);
            var session=new Session(NewId(),role);
            sessions.Add(session.Id,session);
            return Results.Json(new { session=session.Id, participant=role.Name, canWrite=role.Write,
                objects=role.Read.Order(StringComparer.Ordinal).ToArray() });
        }
    }
    IResult WithSession(HttpContext c,Func<Session,IResult> operation)
    {
        lock(gate)
        {
            Expire();
            var role=Authenticate(c);
            if(role is null||!sessions.TryGetValue(c.Request.Headers[SessionHeader].ToString(),out var session)||session.Role!=role)
                return Results.Unauthorized();
            session.LastSeen=Now();
            return operation(session);
        }
    }
    void Expire()
    {
        long now=Now();
        foreach(var session in sessions.Values.Where(s=>now-s.LastSeen>=SessionSeconds*Stopwatch.Frequency).ToArray())
        {
            if(session.Role.Write)foreach(var id in session.Open.ToArray())ChangeMembership(id);
            sessions.Remove(session.Id);
        }
        foreach(var proposal in proposals.Values.Where(p=>p.Expires<=now).ToArray())Cancel(proposal);
    }
    IEnumerable<Session> Viewers(Target target) => sessions.Values.Where(s=>s.Open.Contains(target.Id)&&s.Role.Read.Contains(target.Id));
    void Emit(Session session,Target target,object payload)
    {
        session.Events.Enqueue(new(++session.Cursor,target.Id,payload));
        while(session.Events.Count>128)session.ReplayFloor=session.Events.Dequeue().Cursor;
    }
    object Metadata(Proposal p,string kind,bool vote=false) => new
    {
        kind, proposal=p.Id, id=p.Target.Id, field=p.Target.Field, version=p.Version,
        participant=p.Author.Role.Name, vote
    };
    void ChangeMembership(string id)
    {
        foreach(var p in proposals.Values.Where(p=>p.Target.Id==id).ToArray())Cancel(p);
    }
    void Finish(Proposal p)
    {
        proposals.Remove(p.Id);
        pending.Remove(p.Target);
    }
    void Cancel(Proposal p)
    {
        foreach(var session in Viewers(p.Target))Emit(session,p.Target,Metadata(p,"cancelled"));
        Finish(p);
    }
    void Ready(Proposal p) => Emit(p.Author,p.Target,Metadata(p,"ready"));
    IResult Open(Session session,OpenRequest input)
    {
        if(input.Id is null||!session.Role.Read.Contains(input.Id))return Results.StatusCode(403);
        if(uncertain.Keys.Any(target=>target.Id==input.Id))return Results.Conflict(new {error="Stored state uncertain"});
        if(!session.Open.Contains(input.Id))
        {
            if(session.Role.Write)ChangeMembership(input.Id);
            PurgeNotices(session,input.Id);
            session.Open.Add(input.Id);
        }
        return Results.Json(new { id=input.Id, fields=fields.Where(p=>p.Key.Id==input.Id)
            .ToDictionary(p=>p.Key.Field,p=>p.Value.Saved,StringComparer.Ordinal) });
    }
    IResult Close(Session session,OpenRequest input)
    {
        if(input.Id is null||!session.Role.Read.Contains(input.Id))return Results.StatusCode(403);
        if(session.Open.Remove(input.Id))
        {
            if(session.Role.Write)ChangeMembership(input.Id);
            PurgeNotices(session,input.Id);
        }
        return Results.Ok();
    }
    static void PurgeNotices(Session session,string id)
    {
        var retained=session.Events.Where(e=>e.Id!=id).ToArray();
        session.Events.Clear();
        foreach(var notice in retained)session.Events.Enqueue(notice);
    }
    IResult Events(Session session,long after)
    {
        if(after<0||after>session.Cursor||after<session.ReplayFloor)
        {
            if(session.Role.Write)foreach(var id in session.Open.ToArray())ChangeMembership(id);
            return Results.Conflict(new {error="Reconnect required"});
        }
        var events=session.Events.Where(e=>e.Cursor>after&&session.Open.Contains(e.Id)&&session.Role.Read.Contains(e.Id))
            .Select(e=>e.Payload).ToArray();
        return Results.Json(new {cursor=session.Cursor,events});
    }
    bool MayWrite(Session s,Target t)=>s.Role.Write&&s.Role.Read.Contains(t.Id)&&s.Open.Contains(t.Id);
    IResult Propose(Session author,ProposeRequest input)
    {
        var target=new Target(input.Id,input.Field);
        if(!MayWrite(author,target))return Results.StatusCode(403);
        if(!fields.TryGetValue(target,out var field))return Results.BadRequest();
        if(uncertain.TryGetValue(target,out var blocked))
            return Results.Conflict(new {error="Target blocked; input retained",code=blocked.Code,nativeCode=blocked.NativeCode});
        if(field.Saved.Version!=input.Version)
            return Results.Conflict(new {error="Stale target revision",code="stale_revision"});
        if(pending.TryGetValue(target,out var other))
        {
            Cancel(proposals[other]);
            return Results.Conflict(new {error="Concurrent proposal; retry"});
        }
        var p=new Proposal(NewId(),target,input.Version,author,Viewers(target).Where(s=>s!=author&&s.Role.Write));
        proposals.Add(p.Id,p);pending.Add(target,p.Id);
        foreach(var recipient in Viewers(target).Where(s=>s!=author))
            Emit(recipient,target,Metadata(p,"proposal",p.Awaiting.Contains(recipient.Id)));
        if(p.Awaiting.Count==0)Ready(p);
        return Results.Json(new {proposal=p.Id,ready=p.Awaiting.Count==0});
    }
    bool Match(Proposal p,string id,string field,long version)=>
        p.Target==new Target(id,field)&&p.Version==version&&fields[p.Target].Saved.Version==version;
    IResult Vote(Session voter,VoteRequest input)
    {
        if(input.Proposal is null||!proposals.TryGetValue(input.Proposal,out var p)||
            !Match(p,input.Id,input.Field,input.Version)||!MayWrite(voter,p.Target)||!p.Awaiting.Remove(voter.Id))
            return Results.Conflict(new {error="Vote unavailable"});
        if(!input.Approve)Cancel(p);
        else if(p.Awaiting.Count==0)Ready(p);
        return Results.Ok();
    }
    static bool Valid(Target target,JsonElement value) => target.Field switch
    {
        "Count"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _),
        "Name"=>value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=1024,
        _=>false
    };
    IResult Submit(Session author,SubmitRequest input)
    {
        if(input.Proposal is null||!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||
            !Match(p,input.Id,input.Field,input.Version)||p.Awaiting.Count!=0||!MayWrite(author,p.Target))
            return Results.Conflict(new {error="Submission unavailable"});
        if(!Valid(p.Target,input.Value)){Cancel(p);return Results.BadRequest(new {error="Invalid field value"});}
        try
        {
            var saved=Persist(p.Target,input.Value);
            foreach(var recipient in Viewers(p.Target))
                Emit(recipient,p.Target,new {kind="committed",proposal=p.Id,id=p.Target.Id,field=p.Target.Field,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name});
            Finish(p);
            return Results.Json(saved);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or JsonException)
        {
            var failure=error as TargetStorageException;
            string code=failure?.Code??"storage_verification_failed";
            int? nativeCode=failure?.NativeCode;
            uncertain.Add(p.Target,(code,nativeCode));
            Cancel(p);
            return Results.Conflict(new {error="Storage uncertain; input retained",code,nativeCode});
        }
    }
    Saved Persist(Target target,JsonElement value)
    {
        var field=fields[target];
        var saved=new Saved(checked(field.Saved.Version+1),value.Clone());
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(saved,Json);
        var reopened=JsonSerializer.Deserialize<Saved>(field.File.Replace(bytes),Json);
        if(reopened is null||reopened.Version!=saved.Version||!JsonElement.DeepEquals(reopened.Value,saved.Value))
            throw new TargetStorageException("persisted_record_mismatch");
        fields[target]=field with { Saved=reopened };
        return reopened;
    }

    public static async Task Run(string directory,int port)
    {
        using var state=new TargetCollaborationProbe(directory);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,port));
        var app=builder.Build();
        app.Use(async (c,next)=>
        {
            if(!IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)||c.Request.Host.Host is not ("localhost" or "127.0.0.1"))
            {c.Response.StatusCode=403;return;}
            c.Response.Headers.CacheControl="no-store";
            await next();
        });
        app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","target-collaboration.html"),"text/html"));
        app.MapPost("/api/connect",(HttpContext c)=>state.Connect(c));
        app.MapPost("/api/open",(HttpContext c,OpenRequest request)=>state.WithSession(c,s=>state.Open(s,request)));
        app.MapPost("/api/close",(HttpContext c,OpenRequest request)=>state.WithSession(c,s=>state.Close(s,request)));
        app.MapGet("/api/events",(HttpContext c,long after)=>state.WithSession(c,s=>state.Events(s,after)));
        app.MapPost("/api/propose",(HttpContext c,ProposeRequest request)=>state.WithSession(c,s=>state.Propose(s,request)));
        app.MapPost("/api/vote",(HttpContext c,VoteRequest request)=>state.WithSession(c,s=>state.Vote(s,request)));
        app.MapPost("/api/submit",(HttpContext c,SubmitRequest request)=>state.WithSession(c,s=>state.Submit(s,request)));
        Console.WriteLine("READY "+JsonSerializer.Serialize(new {port,tokens=state.Tokens}));
        await app.RunAsync();
    }
    public void Dispose()=>store.Dispose();
}
