using System.Diagnostics;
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
    internal sealed record Settings([property:JsonRequired]string Store,AgentOfflineProbe.Installation[]? Installations=null);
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
    internal object Snapshot()
    {
        lock(gate)return new{providers,installations=installations.Values.OrderBy(item=>item.Id,StringComparer.Ordinal).Select(item=>new{item.Id,item.Label,kind=item.FixtureMode is null?"installed-cli":"owned-protocol-fixture"}).ToArray(),
            profiles=profiles.Values.OrderBy(item=>item.Profile.Id,StringComparer.Ordinal).Select(Info).ToArray(),
            bindings=bindings.Select(pair=>new{project=pair.Key,id=pair.Value.Id,version=pair.Value.Version,
                current=profiles.TryGetValue(pair.Value.Id,out var saved)&&saved.Version==pair.Value.Version,localRunAllowed=PermitMock(pair.Key)}).ToArray(),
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
            StopCheck(p.Id);receipts.Remove(p.Id);return Info(profiles[p.Id]);
        }
    }
    internal object Check(CheckRequest request)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);var p=saved.Profile;
            if(!request.ApproveOffline)throw new InvalidOperationException("Explicit offline check approval required");
            if(checks.TryGetValue(p.Id,out var old))
            {
                if(old.CleanupUncertain)throw new InvalidOperationException("Previous owned check exit not proven");
                if(!old.Task.IsCompleted)throw new InvalidOperationException("Previous owned check is still stopping");
                old.Cancel.Dispose();checks.Remove(p.Id);
            }
            if(p.Provider==AgentConnectionDeclarations.Mock){SetReceipt(p.Id,saved.Version,new("local-ready","Fixed local deterministic provider available"));return Info(saved);}
            if(p.Provider!=AgentConnectionDeclarations.Codex||p.Method!="local-cli")
            {SetReceipt(p.Id,saved.Version,new("configured-only","Selected transport requires a separate unresolved live/credential policy gate"));return Info(saved);}
            if(!installations.TryGetValue(p.Installation,out var installation))
            {SetReceipt(p.Id,saved.Version,new("installation-required","Host-approved installed CLI selection required"));return Info(saved);}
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
            StopCheck(request.Id);
            SetReceipt(request.Id,saved.Version,new(disconnect?"disconnected":"cancelled",disconnect?"Session evidence withdrawn; profile retained":"Owned offline check cancelled; profile retained"));
            return Info(saved);
        }
    }
    internal object Bind(BindRequest request)
    {
        lock(gate)
        {
            var saved=Current(request.Id,request.Version);
            bindings[request.Project]=new(request.Id,saved.Version);
            return new{project=request.Project,id=request.Id,version=saved.Version,localRunAllowed=PermitMock(request.Project),liveAllowed=false};
        }
    }
    internal bool PermitMock(string project)
    {
        lock(gate)return !disposed&&!journal.IsUncertain&&bindings.TryGetValue(project,out var binding)&&profiles.TryGetValue(binding.Id,out var profile)&&
            binding.Version==profile.Version&&profile.Profile.Provider==AgentConnectionDeclarations.Mock&&Ready(profile);
    }
    internal string? BoundProfile(string project){lock(gate)return bindings.GetValueOrDefault(project)?.Id;}
    public async ValueTask DisposeAsync()
    {
        CheckJob[] jobs;
        lock(gate){disposed=true;jobs=checks.Values.ToArray();foreach(var job in jobs)job.Cancel.Cancel();}
        try{await Task.WhenAll(jobs.Select(job=>job.Task));}
        finally{foreach(var job in jobs)job.Cancel.Dispose();file.Dispose();directory.Dispose();}
    }
}
