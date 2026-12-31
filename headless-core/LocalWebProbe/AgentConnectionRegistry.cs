using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Headless.Core;

// Independent owner-private connection profile journal. A profile or
// project binding is configuration, never permission to access a
// credential, external provider, project content or model usage.
internal sealed class AgentConnectionRegistry : IAsyncDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Settings([property:JsonRequired]string Store,AgentOfflineProbe.Installation[]? Installations=null,int FixtureScopeSeconds=600);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Profile([property:JsonRequired]string Id,[property:JsonRequired]string Label,[property:JsonRequired]string Provider,[property:JsonRequired]string Method,
        string Model="",string CredentialReference="",string Installation="",string WorkspaceTriggerId="",string WorkspaceCredentialReference="",int MaxRounds=4);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SaveRequest([property:JsonRequired]Profile Profile,[property:JsonRequired]long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record CheckRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,[property:JsonRequired]bool ApproveOffline);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StateRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record BindRequest([property:JsonRequired]string Project,[property:JsonRequired]string Id,[property:JsonRequired]long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record AuthRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,[property:JsonRequired]bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record AuthCompleteRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,[property:JsonRequired]string Challenge,[property:JsonRequired]bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ScopeRequest([property:JsonRequired]string Project,[property:JsonRequired]string Id,[property:JsonRequired]long Version,
        [property:JsonRequired]string Object,[property:JsonRequired]string Field,[property:JsonRequired]bool Read,[property:JsonRequired]bool Draft,[property:JsonRequired]bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ScopeUse([property:JsonRequired]string Project,[property:JsonRequired]string Scope,[property:JsonRequired]string Object,[property:JsonRequired]string Field,[property:JsonRequired]bool Draft);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ScopeRevoke([property:JsonRequired]string Project,[property:JsonRequired]string Scope);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TurnCancel([property:JsonRequired]string Project,[property:JsonRequired]string Scope,[property:JsonRequired]string Turn);
    sealed class TurnJob(Scope scope)
    {
        // A project grant is reusable. A stop request belongs to just one execution.
        internal readonly string Id=NewKey();
        internal readonly Scope Scope=scope;
        internal readonly CancellationTokenSource Cancel=new();
        internal readonly TaskCompletionSource Completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Read,Published;
    }
    readonly Dictionary<string,TurnJob> turns=new(StringComparer.Ordinal);
    void StopTurn(string project){if(turns.TryGetValue(project,out var job))job.Cancel.Cancel();}
    void StopProfileTurns(string id){foreach(var pair in turns.Where(pair=>pair.Value.Scope.Profile==id))pair.Value.Cancel.Cancel();}
    sealed record Auth(string Challenge,long Version,Receipt Receipt,long Deadline,bool Complete=false,bool Busy=false);
    sealed record Scope(string Key,string Profile,long Version,Auth Auth,string Object,string Field,bool Read,bool Draft,long Deadline);
    readonly Dictionary<string,Auth> authentications=new(StringComparer.Ordinal);
    readonly Dictionary<string,Scope> scopes=new(StringComparer.Ordinal);
    readonly Dictionary<string,TaskCompletionSource> authJobs=new(StringComparer.Ordinal);
    readonly CancellationTokenSource authShutdown=new();
    readonly HashSet<string> authUncertain=new(StringComparer.Ordinal);
    readonly int scopeSeconds;
    static string NewKey()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    sealed record Saved(Profile Profile,long Version);
    sealed record Receipt(long Version,AgentOfflineProbe.Result Result,long Deadline);
    sealed record Binding(string Id,long Version);
    sealed class CheckJob(long version)
    {
        public long Version{get;}=version;
        public CancellationTokenSource Cancel{get;}=new();
        public Task Task=Task.CompletedTask;
        public bool CleanupUncertain;
    }
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static readonly byte[] Baseline=Encoding.UTF8.GetBytes("{\"schema\":1,\"purpose\":\"owner-private-agent-profiles\"}");
    readonly object gate=new();
    readonly TargetJournalDirectory directory;
    readonly FileStream file;
    readonly RevisionJournal journal;
    readonly Dictionary<string,Saved> profiles=new(StringComparer.Ordinal);
    readonly Dictionary<string,Receipt> receipts=new(StringComparer.Ordinal);
    readonly Dictionary<string,CheckJob> checks=new(StringComparer.Ordinal);
    readonly Dictionary<string,Binding> bindings=new(StringComparer.Ordinal);
    readonly Dictionary<string,AgentOfflineProbe.Installation> installations;
    readonly AgentConnectionDeclarations.Provider[] providers;
    bool disposed;
    const int LifetimeSeconds=600;

    internal AgentConnectionRegistry(Settings settings)
    {
        if(settings.Installations is {Length:>16})throw new InvalidDataException("Bounded approved installation list required");
        installations=new(StringComparer.Ordinal);
        foreach(var installation in settings.Installations??[])
        {
            if(installation is null)throw new InvalidDataException("Installation entry required");
            AgentOfflineProbe.Validate(installation);
            if(!installations.TryAdd(installation.Id,installation with{Executable=Path.GetFullPath(installation.Executable)}))
                throw new InvalidDataException("Duplicate installation identity");
        }
        if(settings.FixtureScopeSeconds is <5 or >600||settings.FixtureScopeSeconds!=600&&!installations.Values.Any(i=>i.FixtureMode is not null))
            throw new InvalidDataException("Bounded owned fixture scope lifetime required");
        scopeSeconds=settings.FixtureScopeSeconds;
        providers=AgentConnectionDeclarations.Load();
        bool create=!Directory.Exists(settings.Store)&&!File.Exists(settings.Store)&&new DirectoryInfo(settings.Store).LinkTarget is null;
        directory=TargetJournalDirectory.Open(settings.Store,create);
        try
        {
            var (bytes,verify)=directory.OpenBaseline(create?Baseline:null);
            if(!bytes.AsSpan().SequenceEqual(Baseline))throw new InvalidDataException("Agent profile store format differs");
            file=directory.OpenJournal(create);
            try
            {
                journal=new RevisionJournal(file,create,"confectory-agent-profiles-v1",new Dictionary<RevisionTarget,RevisionValue>(),
                    ValidateStored,()=>{directory.VerifyJournal(file);verify();},createTarget:ValidateStored,
                    validateCommit:(commit,_)=>commit.Author=="owner"&&commit.WorkerOrigin is null&&commit.Changes.Length==1,
                    onApplied:commit=>
                    {
                        var change=commit.Changes[0];var profile=change.Value.Deserialize<Profile>(Web)!;
                        profiles[profile.Id]=new(profile,change.BaseVersion+1);
                    });
                if(create)directory.CompleteInitialization();
            }
            catch{file.Dispose();throw;}
        }
        catch{directory.Dispose();throw;}
    }
    bool Valid(Profile? p)
    {
        if(p is null||!AgentConnectionDeclarations.Identity(p.Id)||p.Label is not {Length:>0 and <=80}||p.Label.Any(char.IsControl)||
            !AgentConnectionDeclarations.Model(p.Model)||!AgentConnectionDeclarations.Reference(p.CredentialReference)||
            !AgentConnectionDeclarations.Reference(p.WorkspaceCredentialReference)||p.Installation is null||p.WorkspaceTriggerId is null||
            (p.Installation!=""&&!AgentConnectionDeclarations.Identity(p.Installation))||
            (p.WorkspaceTriggerId!=""&&(p.WorkspaceTriggerId.Length>128||!Regex.IsMatch(p.WorkspaceTriggerId,@"\Aagtch_[A-Za-z0-9_-]+\z",RegexOptions.CultureInvariant))))return false;
        var provider=providers.SingleOrDefault(item=>item.Id==p.Provider);
        if(provider is null||!provider.Methods.Any(method=>method.Id==p.Method))return false;
        if(p.Provider==AgentConnectionDeclarations.Mock)return p.Model==""&&p.CredentialReference==""&&p.Installation==""&&p.WorkspaceTriggerId==""&&p.WorkspaceCredentialReference==""&&p.MaxRounds==4;
        if(p.Provider==AgentConnectionDeclarations.Responses)return p.Installation==""&&p.WorkspaceTriggerId==""&&p.WorkspaceCredentialReference==""&&p.MaxRounds is >=1 and <=16;
        return p.MaxRounds==4;
    }
    bool ValidateStored(RevisionTarget target,JsonElement value)
    {
        try
        {
            var p=value.Deserialize<Profile>(Web);
            return Valid(p)&&target==new RevisionTarget("agent:"+p!.Id,"profile");
        }
        catch(JsonException){return false;}
    }
    Saved Current(string id,long version)
    {
        if(disposed||journal.IsUncertain||id is null||!profiles.TryGetValue(id,out var saved)||saved.Version!=version)
            throw new InvalidOperationException("Current profile revision required");
        return saved;
    }
    void StopCheck(string id)
    {if(checks.TryGetValue(id,out var check)&&!check.Task.IsCompleted)check.Cancel.Cancel();}
    static long Deadline()=>Stopwatch.GetTimestamp()+LifetimeSeconds*Stopwatch.Frequency;
    void SetReceipt(string id,long version,AgentOfflineProbe.Result result)=>receipts[id]=new(version,result,Deadline());
    Receipt? CurrentReceipt(Saved saved)=>receipts.TryGetValue(saved.Profile.Id,out var receipt)&&receipt.Version==saved.Version?receipt:null;
    bool Ready(Saved saved)=>CurrentReceipt(saved) is { } receipt&&receipt.Deadline>Stopwatch.GetTimestamp()&&receipt.Result.State=="local-ready";
    object Info(Saved saved)
    {
        if(checks.TryGetValue(saved.Profile.Id,out var job))
        {
            if(job.CleanupUncertain)return new{profile=saved.Profile,version=saved.Version,state="cleanup-uncertain",detail="Owned process exit not proven; further checks refused",accountStatus="not-checked",modelStatus="not-checked",liveAllowed=false,localRunAllowed=false};
            if(!job.Task.IsCompleted&&job.Cancel.IsCancellationRequested)return new{profile=saved.Profile,version=saved.Version,state="stopping",detail="Waiting for owned offline process exit",accountStatus="not-checked",modelStatus="not-checked",liveAllowed=false,localRunAllowed=false};
        }
        var receipt=CurrentReceipt(saved);
        if(receipt is null)return new{profile=saved.Profile,version=saved.Version,state="configured",detail="Configuration only; explicit check required",accountStatus="not-checked",modelStatus="not-checked",liveAllowed=false,localRunAllowed=false};
        var result=receipt.Result;bool expired=receipt.Deadline<=Stopwatch.GetTimestamp()&&result.State is not ("checking" or "disconnected" or "cancelled");
        return new{profile=saved.Profile,version=saved.Version,state=expired?"expired":result.State,
            detail=expired?"Session evidence expired; check again":result.Detail,installedVersion=result.Version,fixtureProtocol=result.FixtureProtocol,
            accountStatus="not-checked",modelStatus="not-checked",liveAllowed=false,localRunAllowed=!expired&&Ready(saved)};
    }
    Auth? CurrentAuth(Saved saved)=>authentications.TryGetValue(saved.Profile.Id,out var auth)&&auth.Version==saved.Version&&
        ReferenceEquals(auth.Receipt,CurrentReceipt(saved))&&auth.Deadline>Stopwatch.GetTimestamp()&&auth.Receipt.Deadline>Stopwatch.GetTimestamp()?auth:null;
    Scope? CurrentScope(string project)=>scopes.TryGetValue(project,out var scope)&&scope.Deadline>Stopwatch.GetTimestamp()&&
        bindings.TryGetValue(project,out var binding)&&binding.Id==scope.Profile&&binding.Version==scope.Version&&
        profiles.TryGetValue(scope.Profile,out var saved)&&ReferenceEquals(CurrentAuth(saved),scope.Auth)&&scope.Auth.Complete?scope:null;
    internal object BeginAuth(AuthRequest request)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            if(authUncertain.Contains(request.Id))throw new InvalidOperationException("Fixture process exit not proven");
            if(CurrentAuth(saved) is { } prior)return new{state=prior.Complete?"authenticated-fixture":prior.Busy?"completing":"pending-fixture",challenge=prior.Challenge};
            if(authJobs.ContainsKey(request.Id)||turns.Values.Any(t=>t.Scope.Profile==request.Id))throw new InvalidOperationException("Previous owned fixture process is still stopping");
            var receipt=CurrentReceipt(saved);
            if(!request.Approve||receipt is null||receipt.Deadline<=Stopwatch.GetTimestamp()||receipt.Result.State!="fixture-protocol-verified"||
                !installations.TryGetValue(saved.Profile.Installation,out var installation)||!AgentOfflineProbe.AuthFixture(installation))
                throw new InvalidOperationException("Explicit current owned fixture approval required; real login remains unavailable");
            var next=new Auth(NewKey(),saved.Version,receipt,Deadline());
            authentications[request.Id]=next;
            return new{state="pending-fixture",challenge=next.Challenge};
        }
    }
    internal async Task<object> CompleteAuth(AuthCompleteRequest request,CancellationToken token)
    {
        Auth pending;AgentOfflineProbe.Installation installation;TaskCompletionSource completion=new(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            if(CurrentAuth(saved) is not { } auth||auth.Challenge!=request.Challenge||auth.Busy||authUncertain.Contains(request.Id))
                throw new InvalidOperationException("Current fixture challenge required");
            if(auth.Complete)return new{state="authenticated-fixture"};
            if(!request.Approve)throw new InvalidOperationException("Explicit fixture device consent required");
            if(!authJobs.TryAdd(request.Id,completion))throw new InvalidOperationException("Owned authentication already in progress");
            pending=auth with{Busy=true};authentications[request.Id]=pending;
            installation=installations[saved.Profile.Installation];
        }
        bool accepted=false;
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,authShutdown.Token);
        try{accepted=await AgentOfflineProbe.AuthenticateFixture(installation,linked.Token);}
        catch(AgentOfflineProbe.CleanupUncertainException){lock(gate)authUncertain.Add(request.Id);}
        finally{lock(gate){authJobs.Remove(request.Id);completion.TrySetResult();}}
        lock(gate)
        {
            if(disposed||!profiles.TryGetValue(request.Id,out var current)||!ReferenceEquals(CurrentAuth(current),pending))
                throw new InvalidOperationException("Fixture authorization was withdrawn or expired");
            if(!accepted||token.IsCancellationRequested){authentications.Remove(request.Id);throw new InvalidOperationException("Owned fixture authentication refused");}
            authentications[request.Id]=pending with{Complete=true,Busy=false};
            return new{state="authenticated-fixture"};
        }
    }
    internal object RevokeAuth(StateRequest request)
    {
        lock(gate){Current(request.Id,request.Version);StopProfileTurns(request.Id);authentications.Remove(request.Id);return new{state="revoked"};}
    }
    internal object GrantScope(ScopeRequest request,Action validateTarget)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            if(!bindings.TryGetValue(request.Project,out var binding)||binding.Id!=request.Id||binding.Version!=request.Version||
                installations.GetValueOrDefault(saved.Profile.Installation)?.FixtureMode=="helper-chat"||
                CurrentAuth(saved) is not {Complete:true} auth||!(request.Read||request.Draft)||request.Draft&&!request.Read)
                throw new InvalidOperationException("Current authenticated fixture binding and read scope required");
            if(CurrentScope(request.Project) is { } prior&&prior.Object==request.Object&&prior.Field==request.Field&&prior.Read==request.Read&&prior.Draft==request.Draft)
                return new{scope=prior.Key,state="granted-fixture"};
            if(!request.Approve)throw new InvalidOperationException("Explicit new project scope approval required");
            validateTarget();
            var next=new Scope(NewKey(),request.Id,request.Version,auth,request.Object,request.Field,request.Read,request.Draft,
                Math.Min(auth.Deadline,Stopwatch.GetTimestamp()+scopeSeconds*Stopwatch.Frequency));
            StopTurn(request.Project);scopes[request.Project]=next;
            return new{scope=next.Key,state="granted-fixture"};
        }
    }
    internal object UseScope(ScopeUse request,Func<WorkerScalarTarget> read)
    {
        lock(gate)
        {
            AuthorizeScope(request);
            var basis=read();
            // Read only the current confirmed value. Candidate is not a
            // Worker receipt, not persisted and has no commit capability.
            return new{basis,candidate=request.Draft?WorkerScalar.Candidate(basis):(JsonElement?)null,confirmed=false};
        }
    }
    internal object RevokeScope(ScopeRevoke request)
    {
        lock(gate)
        {
            if(!scopes.TryGetValue(request.Project,out var scope)||scope.Key!=request.Scope)throw new InvalidOperationException("Exact project scope required");
            StopTurn(request.Project);scopes.Remove(request.Project);return new{state="revoked"};
        }
    }
    Scope AuthorizeScope(ScopeUse request)
    {
        if(disposed||journal.IsUncertain||CurrentScope(request.Project) is not { } scope||scope.Key!=request.Scope||
            scope.Object!=request.Object||scope.Field!=request.Field||!scope.Read||(request.Draft&&!scope.Draft)||authUncertain.Contains(scope.Profile))
            throw new InvalidOperationException("Current exact project fixture scope required");
        return scope;
    }
    internal async Task<object> RunTurn(ScopeUse request,Func<WorkerScalarTarget> read,CancellationToken token)
    {
        TurnJob job;AgentOfflineProbe.Installation installation;
        lock(gate)
        {
            var scope=AuthorizeScope(request);
            if(turns.ContainsKey(request.Project))throw new InvalidOperationException("Previous owned fixture turn still active");
            var saved=Current(scope.Profile,scope.Version);
            if(!installations.TryGetValue(saved.Profile.Installation,out installation!)||!AgentOfflineProbe.AuthFixture(installation))
                throw new InvalidOperationException("Owned fixture installation required");
            job=new TurnJob(scope);turns.Add(request.Project,job);
            long remaining=Math.Min(scope.Deadline,scope.Auth.Receipt.Deadline)-Stopwatch.GetTimestamp();
            job.Cancel.CancelAfter(TimeSpan.FromSeconds(Math.Max(0,remaining/(double)Stopwatch.Frequency)));
        }
        try
        {
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,job.Cancel.Token,authShutdown.Token);
            var result=await AgentOfflineProbe.Turn(installation,request.Object,request.Field,request.Draft,()=>
            {
                lock(gate)
                {
                    linked.Token.ThrowIfCancellationRequested();
                    if(!ReferenceEquals(AuthorizeScope(request),job.Scope))throw new InvalidOperationException("Fixture scope changed");
                    var basis=read();job.Read=true;return basis;
                }
            },linked.Token);
            lock(gate)
            {
                if(linked.IsCancellationRequested||!ReferenceEquals(AuthorizeScope(request),job.Scope))
                    throw new InvalidOperationException("Fixture scope withdrawn");
                var current=read();
                if(current.Version!=result.Basis.Version||current.Type!=result.Basis.Type||!JsonElement.DeepEquals(current.Before,result.Basis.Before))
                    throw new InvalidOperationException("Confirmed scalar changed during fixture turn");
                // No Worker task/receipt and no journal operation.
                return new{basis=result.Basis,candidate=result.Candidate,calls=result.Calls,confirmed=false,state="completed-fixture"};
            }
        }
        catch(AgentOfflineProbe.CleanupUncertainException){lock(gate){authUncertain.Add(job.Scope.Profile);authentications.Remove(job.Scope.Profile);StopProfileTurns(job.Scope.Profile);}throw new InvalidOperationException("Owned fixture process cleanup not proven");}
        finally{lock(gate){turns.Remove(request.Project);job.Cancel.Dispose();job.Completion.TrySetResult();}}
    }
    // A dedicated chat fixture cannot inherit a project read or draft grant.
    Auth? ChatAuth(string project)
    {
        if(disposed||journal.IsUncertain||!bindings.TryGetValue(project,out var binding)||authUncertain.Contains(binding.Id)||
            !profiles.TryGetValue(binding.Id,out var saved)||binding.Version!=saved.Version||
            saved.Profile is not {Provider:AgentConnectionDeclarations.Codex,Method:"local-cli",Model:OfflineCodexChat.Model,CredentialReference:"codex:managed"}||
            installations.GetValueOrDefault(saved.Profile.Installation)?.FixtureMode!="helper-chat")return null;
        return CurrentAuth(saved) is {Complete:true} auth?auth:null;
    }
    internal bool PermitChatFixture(string project){lock(gate)return ChatAuth(project) is not null;}
    internal object? ChatStatus(string project)
    {
        lock(gate)return turns.TryGetValue(project,out var job)&&!job.Scope.Read?
            new{turn=job.Id,scope=job.Scope.Key,actor=job.Scope.Object,state=job.Cancel.IsCancellationRequested?"stopping":job.Read?"responding":"starting"}:null;
    }
    internal async Task<IResult> Chat(LocalSupervisionHost host,LocalSupervisionHost.Command command,CancellationToken token)
    {
        string project=command.Id;
        TurnJob job;AgentOfflineProbe.Installation item;
        lock(gate)
        {
            if(ChatAuth(project) is not { } auth||turns.ContainsKey(project)||!host.CanTalk(command))
                return Results.Conflict(new{error="현재 연결, Helper와 대화 순서를 확인하세요."});
            var b=bindings[project];
            item=installations[profiles[b.Id].Profile.Installation];
            long expires=Math.Min(auth.Deadline,auth.Receipt.Deadline);
            job=new(new Scope(NewKey(),b.Id,b.Version,auth,command.Actor,"",false,false,expires));
            job.Cancel.CancelAfter(TimeSpan.FromSeconds(Math.Clamp((expires-Stopwatch.GetTimestamp())/(double)Stopwatch.Frequency,0,20)));
            turns.Add(project,job);
        }
        try
        {
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,authShutdown.Token,job.Cancel.Token);
            var reply=await OfflineCodexChat.Run(item,project,command.Actor,command.Text,()=>{lock(gate)job.Read=true;},linked.Token);
            lock(gate)
            {
                linked.Token.ThrowIfCancellationRequested();
                if(!ReferenceEquals(ChatAuth(project),job.Scope.Auth))return Results.Conflict(new{error="대화 권한이 만료되었습니다."});
                // The host checks the original sequence again at publication.
                job.Published=true;
                return host.Send(command,fixtureReply:reply);
            }
        }
        catch(OperationCanceledException){return Results.Conflict(new{error="모의 대화가 중단되었습니다. 입력을 보존했습니다."});}
        catch(AgentOfflineProbe.CleanupUncertainException)
        {
            lock(gate){authUncertain.Add(job.Scope.Profile);authentications.Remove(job.Scope.Profile);StopProfileTurns(job.Scope.Profile);}
            return Results.Conflict(new{error="모의 프로세스 종료를 확인하지 못했습니다."});
        }
        catch(Exception){return Results.Conflict(new{error="로컬 Codex 프로토콜 시험 실패. 입력을 보존했습니다."});}
        finally{lock(gate){turns.Remove(project);job.Cancel.Dispose();job.Completion.TrySetResult();}}
    }
    internal object CancelTurn(TurnCancel request)
    {
        lock(gate)
        {
            if(!turns.TryGetValue(request.Project,out var job)||job.Published||job.Scope.Key!=request.Scope||job.Id!=request.Turn)
                throw new InvalidOperationException("Exact owned fixture turn required");
            job.Cancel.Cancel();return new{state="stopping"};
        }
    }
    internal object Snapshot()
    {
        lock(gate)return new{providers,installations=installations.Values.OrderBy(item=>item.Id,StringComparer.Ordinal).Select(item=>new{item.Id,item.Label,kind=item.FixtureMode is null?"installed-cli":item.FixtureMode=="helper-chat"?"codex-chat-fixture":"owned-protocol-fixture"}).ToArray(),
            profiles=profiles.Values.OrderBy(item=>item.Profile.Id,StringComparer.Ordinal).Select(Info).ToArray(),
            bindings=bindings.Select(pair=>new{project=pair.Key,id=pair.Value.Id,version=pair.Value.Version,
                current=profiles.TryGetValue(pair.Value.Id,out var saved)&&saved.Version==pair.Value.Version,chatFixture=PermitChatFixture(pair.Key),localRunAllowed=PermitMock(pair.Key)}).ToArray(),
            authentication=profiles.Values.Select(saved=>new{id=saved.Profile.Id,state=authUncertain.Contains(saved.Profile.Id)?"cleanup-uncertain":CurrentAuth(saved) is { } a?(a.Complete?"authenticated-fixture":a.Busy?"completing":"pending-fixture"):"not-authenticated",
                challenge=CurrentAuth(saved) is {Complete:false} challenge?challenge.Challenge:null}).ToArray(),
            scopes=scopes.Keys.Select(project=>(project,scope:CurrentScope(project))).Where(pair=>pair.scope is not null)
                .Select(pair=>new{project=pair.project,scope=pair.scope!.Key,profile=pair.scope.Profile,@object=pair.scope.Object,field=pair.scope.Field,read=pair.scope.Read,draft=pair.scope.Draft}).ToArray(),
            turns=turns.Where(pair=>pair.Value.Scope.Read).Select(pair=>new{project=pair.Key,scope=pair.Value.Scope.Key,turn=pair.Value.Id,state=pair.Value.Cancel.IsCancellationRequested?"stopping":pair.Value.Read?"received-confirmed":"starting"}).ToArray(),
            liveAllowed=false,accountStatus="not-checked",methodBoundary="No login, credential lookup, external requests, model/tool/MCP dispatch or project transmission"};
    }
    internal object Save(SaveRequest request)
    {
        lock(gate)
        {
            if(disposed||journal.IsUncertain||!Valid(request.Profile))throw new InvalidOperationException("Invalid public profile settings or credential reference");
            var p=request.Profile;var previous=profiles.GetValueOrDefault(p.Id);
            if(request.Version!=(previous?.Version??0))throw new InvalidOperationException("Stale profile settings");
            if(previous is null&&profiles.Count>=32)throw new InvalidOperationException("Profile limit");
            if(p.Installation!=""&&!installations.ContainsKey(p.Installation)&&previous?.Profile.Installation!=p.Installation)
                throw new InvalidOperationException("Select a host-approved installation");
            if(previous is not null&&previous.Profile==p)return Info(previous);
            var value=JsonSerializer.SerializeToElement(p,Web);
            journal.Commit(Guid.NewGuid(),"owner",[new(new("agent:"+p.Id,"profile"),request.Version,value)]);
            StopCheck(p.Id);StopProfileTurns(p.Id);receipts.Remove(p.Id);authentications.Remove(p.Id);return Info(profiles[p.Id]);
        }
    }
    internal object Check(CheckRequest request)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);var p=saved.Profile;
            if(!request.ApproveOffline)throw new InvalidOperationException("Explicit offline check approval required");
            if(authUncertain.Contains(p.Id)||authJobs.ContainsKey(p.Id)||turns.Values.Any(t=>t.Scope.Profile==p.Id))throw new InvalidOperationException("Previous owned fixture cleanup must be proven before checking");
            if(checks.TryGetValue(p.Id,out var old))
            {
                if(old.CleanupUncertain)throw new InvalidOperationException("Previous owned check exit not proven");
                if(!old.Task.IsCompleted)throw new InvalidOperationException("Previous owned check is still stopping");
                old.Cancel.Dispose();checks.Remove(p.Id);
            }
            StopProfileTurns(p.Id);authentications.Remove(p.Id);
            if(p.Provider==AgentConnectionDeclarations.Mock){SetReceipt(p.Id,saved.Version,new("local-ready","Fixed local deterministic provider available"));return Info(saved);}
            if(p.Provider!=AgentConnectionDeclarations.Codex||p.Method!="local-cli")
            {SetReceipt(p.Id,saved.Version,new("configured-only","Selected transport requires a separate unresolved live/credential policy gate"));return Info(saved);}
            if(!installations.TryGetValue(p.Installation,out var installation))
            {SetReceipt(p.Id,saved.Version,new("installation-required","Host-approved installed CLI selection required"));return Info(saved);}
            if(installation.FixtureMode=="helper-chat"&&(p.Model!=OfflineCodexChat.Model||p.CredentialReference!="codex:managed"))
            {SetReceipt(p.Id,saved.Version,new("configured-only","Helper 모의 시험에는 owned-protocol-fixture 및 참조 이름 codex:managed가 필요합니다."));return Info(saved);}
            var job=new CheckJob(saved.Version);checks.Add(p.Id,job);
            SetReceipt(p.Id,saved.Version,new("checking","Checking selected local installation with empty private home"));
            job.Task=Task.Run(async()=>
            {
                var result=await AgentOfflineProbe.Check(installation,job.Cancel.Token);
                lock(gate)
                {
                    if(result.State=="cleanup-uncertain")job.CleanupUncertain=true;
                    if(!disposed&&checks.GetValueOrDefault(p.Id)==job&&!job.Cancel.IsCancellationRequested&&profiles.TryGetValue(p.Id,out var current)&&current.Version==job.Version)
                        SetReceipt(p.Id,job.Version,result);
                }
            });
            return Info(saved);
        }
    }
    internal object Stop(StateRequest request,bool disconnect)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            if(checks.TryGetValue(request.Id,out var job)&&job.CleanupUncertain)throw new InvalidOperationException("Owned process exit not proven");
            StopCheck(request.Id);StopProfileTurns(request.Id);authentications.Remove(request.Id);
            SetReceipt(request.Id,saved.Version,new(disconnect?"disconnected":"cancelled",disconnect?"Session evidence withdrawn; profile retained":"Owned offline check cancelled; profile retained"));
            return Info(saved);
        }
    }
    internal object Bind(BindRequest request)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            var next=new Binding(request.Id,saved.Version);
            if(bindings.GetValueOrDefault(request.Project)!=next){StopTurn(request.Project);scopes.Remove(request.Project);}
            bindings[request.Project]=next;
            return new{project=request.Project,id=request.Id,version=saved.Version,localRunAllowed=PermitMock(request.Project),liveAllowed=false};
        }
    }
    internal string? ToolProfile(string project)
    {
        lock(gate)return (PermitMock(project)||PermitChatFixture(project))&&bindings.TryGetValue(project,out var binding)
            ?Confectory.Core.JsonData.Digest(new{binding.Id,binding.Version}):null;
    }
    internal bool PermitMock(string project)
    {
        lock(gate)return !disposed&&!journal.IsUncertain&&bindings.TryGetValue(project,out var binding)&&profiles.TryGetValue(binding.Id,out var profile)&&
            binding.Version==profile.Version&&profile.Profile.Provider==AgentConnectionDeclarations.Mock&&Ready(profile);
    }
    internal bool PermitGlobalMock(string id,long version){lock(gate){return !disposed&&!journal.IsUncertain&&profiles.TryGetValue(id,out var profile)&&profile.Version==version&&profile.Profile.Provider==AgentConnectionDeclarations.Mock&&Ready(profile);}}
    internal string? BoundProfile(string project){lock(gate)return bindings.GetValueOrDefault(project)?.Id;}
    public async ValueTask DisposeAsync()
    {
        CheckJob[] jobs;Task[] authTasks;
        lock(gate){disposed=true;jobs=checks.Values.ToArray();authTasks=authJobs.Values.Select(job=>job.Task).Concat(turns.Values.Select(job=>job.Completion.Task)).ToArray();authShutdown.Cancel();foreach(var job in jobs)job.Cancel.Cancel();}
        try{await Task.WhenAll(jobs.Select(job=>job.Task).Concat(authTasks));}
        finally{authShutdown.Dispose();foreach(var job in jobs)job.Cancel.Dispose();file.Dispose();directory.Dispose();}
    }
}
