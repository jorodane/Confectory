using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Core;

// Explicit loopback operator catalog. A browser never supplies a path,
// source text, execution approval, or a project role.
internal sealed class LocalProjectHome : IAsyncDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Catalog([property:JsonRequired] Project[] Projects,LocalLanTransport.Settings? Lan=null,AgentConnectionRegistry.Settings? AgentConnections=null,string? GlobalHelpers=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Project([property:JsonRequired]string Id,[property:JsonRequired]string Label,
        [property:JsonRequired]string Root,[property:JsonRequired]string Store,string? ProjectFile=null,string? Approval=null,string? TemplateName=null,string? ConfigurationPack=null,LocalPack[]? LocalPacks=null,bool InteractiveStage=false,string? CollaborationOwnerHash=null,bool LanEnabled=false,bool LocalSupervision=false,bool ProjectionMaintenance=false,string? RuntimeExportRoot=null,bool FrameRuntime=false,bool DevelopmentFunctionBuild=false,bool ClosedDataOnly=false);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LocalPack([property:JsonRequired]string Id,[property:JsonRequired]string Root,[property:JsonRequired]string PackFile,
        string? Entry=null,LocalDependency[]? Dependencies=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LocalDependency([property:JsonRequired]string Root,[property:JsonRequired]string PackFile);
    sealed record PackPending(string Candidate,long Revision,string Approval);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record OpenRequest([property:JsonRequired]string Id);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LaunchRequest([property:JsonRequired]string Ticket);
    internal sealed record ParticipantChangeRequest([property:JsonRequired]string Id,[property:JsonRequired]string Participant,
        [property:JsonRequired]string Action,[property:JsonRequired]long ExpectedVersion);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record RunRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,
        [property:JsonRequired]string Target,[property:JsonRequired]bool Execute,ContextInvocation? Context=null,bool InteractiveStage=false,long? ResourceRevision=null,bool FunctionBuild=false);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StageRequest([property:JsonRequired]string Job,[property:JsonRequired]string Action,
        [property:JsonRequired]string Slot,[property:JsonRequired]int ExpectedSequence,string? Epoch=null,string? Value=null,string? OtherEpoch=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StopRequest([property:JsonRequired]string Job);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record FrameRequest([property:JsonRequired]string Job,[property:JsonRequired]string Operation,
        string? Epoch,[property:JsonRequired]int Sequence,[property:JsonRequired]int Ack);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ResizeRequest([property:JsonRequired]string Job,[property:JsonRequired]string Epoch,
        [property:JsonRequired]string Publisher,[property:JsonRequired]string Command,[property:JsonRequired]int Sequence,
        [property:JsonRequired]int Width,[property:JsonRequired]int Height);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static string RandomId()=>Convert.ToHexString(RandomNumberGenerator.GetBytes(24)).ToLowerInvariant();
    static bool Hex(string? value)=>value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static bool Exists(string path)=>Directory.Exists(path)||File.Exists(path)||new DirectoryInfo(path).LinkTarget is not null;
    static bool Within(string parent,string child)
    {
        string relative=Path.GetRelativePath(parent,child);
        return relative=="."||(!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal));
    }
    sealed class Slot(Project project,string approval)
    {
        readonly object gate=new();
        volatile TargetCollaborationProbe? state;
        public Project Project=>project;
        public TargetCollaborationProbe? State=>state;
        public PackPending? PendingPack{get;set;}
        public ApprovedPackBuildCache.Request? BuildCache{get;set;}
        public int BuildCacheGenerations{get;set;}
        public bool ColdBuildAfterCacheFailure{get;set;}
        bool unlocked=project.CollaborationOwnerHash is null;
        public bool Unlocked{get{lock(gate)return unlocked;}}
        public void Unlock(string secret)
        {
            lock(gate)
            {
                if(project.CollaborationOwnerHash is not { } expected||!Hex(secret)||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.ASCII.GetBytes(secret)),Convert.FromHexString(expected)))
                    throw new InvalidOperationException("Creator proof refused");
                // The private persistent enrollment is checked by OpenHome.
                // Do not expose a slot until both the proof and store agree.
                OpenCore();unlocked=true;
            }
        }
        public TargetCollaborationProbe Open()
        {
            lock(gate)
            {
                if(!unlocked)throw new InvalidOperationException("Creator proof required");
                return OpenCore();
            }
        }
        TargetCollaborationProbe OpenCore()
        {
                if(state is not null)return state;
                bool create=!Exists(project.Store);
                byte[]? baseline=null;
                if(create)
                {
                    if(project.TemplateName is { } name)LocalProjectInitialization.Create(project.Root,name);
                    string file=project.ProjectFile??Path.Combine(project.Root,ReconstructionInputs.ProjectFile);
                    baseline=TargetProjectBaseline.Import(project.Root,file,project.Store,approved:true,approval:approval,authored:!project.ClosedDataOnly,
                        objectSchema:project.ClosedDataOnly?ObjectCreationSpec.DataScope:ObjectCreationSpec.MultiScope);
                    if(project.CollaborationOwnerHash is { } creator)baseline=TargetProjectBaseline.EnrollCreator(baseline,creator);
                }
                state=TargetCollaborationProbe.OpenHome(project.Store,create,baseline,approval,project.CollaborationOwnerHash,closedDataOnly:project.ClosedDataOnly);
                if(project.ProjectionMaintenance)state.EnableLocalProjectionMaintenance();
                return state;
        }
        public void Dispose(){lock(gate){state?.Dispose();state=null;}}
    }
    sealed class Job(string id,Slot slot,long revision,string target,bool execute,long sequence,ContextInvocation? context,bool stage,long? resourceRevision,bool frame,bool functionBuild)
    {
        public readonly object Gate=new();
        public string Id=>id;
        public Slot Slot=>slot;
        public long Revision=>revision;
        public string Target=>target;
        public bool Execute=>execute;
        public ContextInvocation? Context=>context;
        public bool Stage=>stage;
        public bool Frame=>frame;
        public bool FunctionBuild=>functionBuild;
        public OwnedFrameControl? FrameOwner;
        public long LogVersion;
        public long? ResourceRevision=>resourceRevision;
        public bool Export=>resourceRevision is not null;
        public string? ExportPath=>Export?Path.Combine(slot.Project.RuntimeExportRoot!,slot.Project.Id+"-"+Id):null;
        public StreamWriter? StageInput;
        public JsonElement? RuntimeState;
        public int RuntimeSequence;
        public int? RuntimePending;
        public bool RuntimeFinishing;
        public long Sequence=>sequence;
        public string State="preparing",Message="Preparing exact confirmed snapshot",Output="";
        public string? Approval,SourceApproval;
        public TargetCollaborationProbe.HomeSnapshot? Snapshot;
        public readonly CancellationTokenSource Cancel=new();
        public Task Task=Task.CompletedTask;
        public bool Terminal{get{lock(Gate)return State is "completed" or "failed" or "cancelled";}}
        public object Info(bool includeOutput=false){lock(Gate)return new {id,project=slot.Project.Id,revision,target,execute,functionBuild,kind=Export?"export":stage?"stage":frame?"frame":context is null?"build":"context",resourceRevision,function=context?.Function,state=State,message=Message,output=includeOutput?Output:null,logVersion=LogVersion,runtime=RuntimeState,runtimePending=RuntimePending is not null,frame=FrameOwner?.Status()};}
    }
    readonly Dictionary<string,Slot> slots;
    readonly LocalLanTransport.Settings? lanSettings;
    readonly AgentConnectionRegistry? agentConnections;
    readonly string? globalHelperRoot;
    GlobalHelperStore? globalStore;
    LocalSupervisionHost? globalHelper;
    (string Id,long Version)? globalProfile;
    readonly Dictionary<string,LocalSupervisionHost> supervisors=new(StringComparer.Ordinal);
    readonly object supervisionGate=new();
    readonly ConcurrentDictionary<string,Job> jobs=new(StringComparer.Ordinal);
    readonly object jobGate=new();
    long nextSequence;
    readonly string token=RandomId(),catalogKey;
    readonly CancellationTokenSource shutdown=new();
    readonly object launchGate=new();
    string? launchTicket,launchProject;
    DateTimeOffset launchExpiry;
    IResult RedeemLaunch(HttpContext context,LaunchRequest request)
    {
        // One-use short-lived local bootstrap. The fragment is removed by
        // the page before the POST; no bearer or ticket in HTTP URLs.
        if(context.Request.Headers.Origin.ToString()!="http://"+context.Request.Host)
            return Results.StatusCode(403);
        lock(launchGate)
        {
            if(launchTicket is null||launchProject is null||DateTimeOffset.UtcNow>=launchExpiry||
                request.Ticket is not {Length:48}||!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(request.Ticket),Encoding.UTF8.GetBytes(launchTicket)))
                return Results.StatusCode(403);
            string project=launchProject;launchTicket=null;
            return Results.Json(new{token,project});
        }
    }

    LocalProjectHome(string config)
    {
        if(new FileInfo(config).Length>65536)throw new InvalidDataException("Home catalog exceeds byte limit");
        var catalog=JsonSerializer.Deserialize<Catalog>(File.ReadAllBytes(config),Web)??throw new InvalidDataException("Home catalog required");
        if(catalog.Projects is not {Length:<=8}||catalog.Projects.Length==0&&catalog.AgentConnections is null)throw new InvalidDataException("Select host projects or explicit independent agent settings");
        lanSettings=catalog.Lan;
        slots=new(StringComparer.Ordinal);
        var locations=new List<string>();
        foreach(var entry in catalog.Projects)
        {
            if(entry.Id is null||!Regex.IsMatch(entry.Id,@"\A[a-z][a-z0-9-]{0,31}\z",RegexOptions.CultureInvariant)||
                entry.Label is not {Length:>0 and <=128}||entry.Root is null||entry.Store is null||
                !Path.IsPathFullyQualified(entry.Root)||!Path.IsPathFullyQualified(entry.Store))
                throw new InvalidDataException("Bounded catalog ID, label and absolute host paths required");
            string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.Root)),store=Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.Store));
            if(new[]{root,store}.Any(path=>locations.Any(other=>Within(path,other)||Within(other,path)))||Within(root,store)||Within(store,root))
                throw new InvalidDataException("Home source and store roots must be disjoint");
            locations.Add(root);locations.Add(store);
            string? exportRoot=null;
            if(entry.RuntimeExportRoot is { } output)
            {
                if(entry.CollaborationOwnerHash is not null||!Path.IsPathFullyQualified(output))throw new InvalidDataException("Explicit independent local-owner runtime export root required");
                exportRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(output));
                if(!Directory.Exists(exportRoot)||new DirectoryInfo(exportRoot).LinkTarget is not null||
                    locations.Any(other=>Within(exportRoot,other)||Within(other,exportRoot)))throw new InvalidDataException("Runtime export root must be existing and disjoint");
                locations.Add(exportRoot);
            }
            if(entry.ClosedDataOnly&&(entry.TemplateName is not null||entry.ConfigurationPack is not null||entry.LocalPacks is {Length:>0}||
                entry.InteractiveStage||entry.FrameRuntime||entry.DevelopmentFunctionBuild||entry.ProjectionMaintenance||entry.LocalSupervision))
                throw new InvalidDataException("Closed data-only Home requires an explicitly approved existing literal-only project without source or pack mutation capabilities");
            string approval;string? projectFile=null;
            if(entry.TemplateName is { } name)
            {
                if(entry.ProjectFile is not null||entry.Approval is not null||!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z",RegexOptions.CultureInvariant))
                    throw new InvalidDataException("New project slot requires only a fixed native template name");
                var files=ReconstructionInputs.InitialProjectFiles("Project."+name);
                approval=ReconstructionInputs.AdmitApproved(ReconstructionInputs.ProjectFile,null,null,
                    path=>files[path.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,objectSchema:ObjectCreationSpec.MultiScope).Inputs.Approval!;
            }
            else
            {
                if(!Hex(entry.Approval)||entry.ProjectFile is null||!Path.IsPathFullyQualified(entry.ProjectFile))
                    throw new InvalidDataException("Existing project requires exact host approval and manifest path");
                projectFile=Path.GetFullPath(entry.ProjectFile);
                if(!Within(root,projectFile))throw new InvalidDataException("Manifest must be within selected source root");
                approval=entry.Approval!;
            }
            if(entry.ProjectionMaintenance&&!entry.LocalSupervision)throw new InvalidDataException("Automatic local projection requires explicit local supervision opt-in");
            if(entry.LocalSupervision&&entry.CollaborationOwnerHash is null)throw new InvalidDataException("Local supervision requires creator-enrolled project");
            if(entry.LanEnabled&&(catalog.Lan is null||entry.CollaborationOwnerHash is null))throw new InvalidDataException("LAN requires explicitly selected creator-enrolled project");
            if(entry.CollaborationOwnerHash is not null&&!Hex(entry.CollaborationOwnerHash))throw new InvalidDataException("Creator enrollment requires exact SHA256");
            if(entry.ConfigurationPack is { } configPack&&!Regex.IsMatch(configPack,@"\A[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*\z",RegexOptions.CultureInvariant))throw new InvalidDataException("Qualified local configuration pack required");
            var localPacks=new List<LocalPack>();
            if(entry.LocalPacks is { } selected)
            {
                if(selected.Length>8||entry.ConfigurationPack is null)throw new InvalidDataException("Bounded host-selected pack list and namespace required");
                var ids=new HashSet<string>(StringComparer.Ordinal);
                foreach(var pack in selected)
                {
                    if(pack.Id is null||!Regex.IsMatch(pack.Id,@"\A[a-z][a-z0-9-]{0,31}\z",RegexOptions.CultureInvariant)||!ids.Add(pack.Id)||
                        pack.Root is null||pack.PackFile is null||!Path.IsPathFullyQualified(pack.Root)||!Path.IsPathFullyQualified(pack.PackFile))
                        throw new InvalidDataException("Exact host local pack ID, root and manifest required");
                    string packRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(pack.Root)),packFile=Path.GetFullPath(pack.PackFile);
                    if(!Within(packRoot,packFile)||locations.Any(other=>Within(packRoot,other)||Within(other,packRoot)))
                        throw new InvalidDataException("Local pack root must be disjoint from project/store and other candidates");
                    locations.Add(packRoot);
                    var dependencies=new List<LocalDependency>();
                    if(pack.Dependencies is { } graph)
                    {
                        if(graph.Length>7||pack.Entry is null)throw new InvalidDataException("Explicit graph entry and bounded dependency roots required");
                        foreach(var dep in graph)
                        {
                            if(dep.Root is null||dep.PackFile is null||!Path.IsPathFullyQualified(dep.Root)||!Path.IsPathFullyQualified(dep.PackFile))
                                throw new InvalidDataException("Exact local dependency root and manifest required");
                            string depRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(dep.Root)),depFile=Path.GetFullPath(dep.PackFile);
                            if(!Within(depRoot,depFile)||locations.Any(other=>Within(depRoot,other)||Within(other,depRoot)))
                                throw new InvalidDataException("Dependency roots must be disjoint");
                            locations.Add(depRoot);dependencies.Add(dep with{Root=depRoot,PackFile=depFile});
                        }
                    }
                    localPacks.Add(pack with{Root=packRoot,PackFile=packFile,Dependencies=dependencies.ToArray()});
                }
            }
            slots.Add(entry.Id,new(entry with {Root=root,Store=store,ProjectFile=projectFile,LocalPacks=localPacks.ToArray(),RuntimeExportRoot=exportRoot},approval));
        }
        if(catalog.AgentConnections is { } agents)
        {
            if(agents.Store is null||!Path.IsPathFullyQualified(agents.Store))throw new InvalidDataException("Absolute private agent store required");
            string agentRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(agents.Store));
            if(locations.Any(other=>Within(agentRoot,other)||Within(other,agentRoot)))throw new InvalidDataException("Agent settings store must be independent of project/source/pack roots");
            foreach(var installation in agents.Installations??[])
                if(installation is not null&&installation.Executable is { } executable&&Path.IsPathFullyQualified(executable)&&
                    (locations.Any(other=>Within(other,Path.GetFullPath(executable)))||Within(agentRoot,Path.GetFullPath(executable))))
                    throw new InvalidDataException("Provider installation cannot be project content or agent store data");
            agentConnections=new AgentConnectionRegistry(agents with{Store=agentRoot});
        }
        if(catalog.GlobalHelpers is { } global)
        {
            if(agentConnections is null||!Path.IsPathFullyQualified(global))throw new InvalidDataException("Global Helper requires explicitly configured independent Agent profiles");
            globalHelperRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(global));
            if(locations.Any(other=>Within(globalHelperRoot,other)||Within(other,globalHelperRoot))||
               Within(catalog.AgentConnections!.Store,globalHelperRoot)||Within(globalHelperRoot,catalog.AgentConnections.Store)||
               (catalog.AgentConnections.Installations??[]).Any(i=>Within(globalHelperRoot,Path.GetFullPath(i.Executable))))
                throw new InvalidDataException("Global Helper store must be disjoint from projects, profiles and installations");
        }
        catalogKey=JsonData.Digest(slots.Values.OrderBy(slot=>slot.Project.Id,StringComparer.Ordinal).Select(slot=>new{slot.Project.Id,slot.Project.Store}).ToArray());
    }

    bool Authorized(HttpContext context)=>CryptographicOperations.FixedTimeEquals(
        Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()),Encoding.UTF8.GetBytes("Bearer "+token));
    IResult Access(HttpContext context,Func<IResult> action)
    {
        if(!Authorized(context))return Results.Unauthorized();
        try{return action();}
        catch(Exception error) when(error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or UnauthorizedAccessException or BuildError or PlatformNotSupportedException)
        {
            Console.WriteLine("HOME_ERROR "+JsonSerializer.Serialize(new{reason=error.Message}));
            return Results.Conflict(new{error="Host project or revision unavailable; see host console"});
        }
    }
    IResult AgentAccess(HttpContext context,Func<AgentConnectionRegistry,IResult> action)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(agentConnections is null)return Results.NotFound();
        try{return action(agentConnections);}
        catch(InvalidOperationException error){return Results.Conflict(new{error=error.Message});}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {return Results.Conflict(new{error="Private agent profile store or approved installation unavailable"});}
    }
    bool ProfileActive(string id)=>agentConnections is not null&&
        (globalHelper is {Terminal:false}&&globalProfile?.Id==id||supervisors.Any(pair=>!pair.Value.Terminal&&agentConnections.BoundProfile(pair.Key)==id));
    IResult SaveAgent(AgentConnectionRegistry registry,AgentConnectionRegistry.SaveRequest request)
    {
        lock(supervisionGate)
        {
            if(request.Profile is not null&&ProfileActive(request.Profile.Id))return Results.Conflict(new{error="Close the bound local supervision session before changing its profile"});
            return Results.Json(registry.Save(request));
        }
    }
    IResult CheckAgent(AgentConnectionRegistry registry,AgentConnectionRegistry.CheckRequest request)
    {
        lock(supervisionGate)
        {
            if(ProfileActive(request.Id))return Results.Conflict(new{error="Close the bound local supervision session before checking"});
            return Results.Json(registry.Check(request));
        }
    }
    IResult StopAgent(AgentConnectionRegistry registry,AgentConnectionRegistry.StateRequest request,bool disconnect)
    {
        lock(supervisionGate)
        {
            if(ProfileActive(request.Id))return Results.Conflict(new{error="Close the bound local supervision session before disconnecting"});
            return Results.Json(registry.Stop(request,disconnect));
        }
    }
    IResult BindAgent(AgentConnectionRegistry registry,AgentConnectionRegistry.BindRequest request)
    {
        lock(supervisionGate)
        {
            if(request.Project is null||!slots.TryGetValue(request.Project,out var slot)||!slot.Unlocked||slot.State is null||!slot.Project.LocalSupervision)return Results.StatusCode(403);
            if(supervisors.TryGetValue(request.Project,out var running)&&!running.Terminal)return Results.Conflict(new{error="Close local supervision before changing the project connection"});
            return Results.Json(registry.Bind(request));
        }
    }
    async Task<IResult> CompleteAgentAuth(HttpContext context,AgentConnectionRegistry.AuthCompleteRequest request)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(agentConnections is null)return Results.NotFound();
        try{return Results.Json(await agentConnections.CompleteAuth(request,context.RequestAborted));}
        catch(InvalidOperationException error){return Results.Conflict(new{error=error.Message});}
        catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException){return Results.Conflict(new{error="Owned fixture authentication unavailable"});}
    }
    IResult GrantAgentScope(AgentConnectionRegistry registry,AgentConnectionRegistry.ScopeRequest request)
    {
        lock(supervisionGate)
        {
            if(request.Project is null||!slots.TryGetValue(request.Project,out var slot)||!slot.Unlocked||slot.State is not { } state||!slot.Project.LocalSupervision)
                return Results.StatusCode(403);
            return Results.Json(registry.GrantScope(request,()=>state.CaptureWorkerTarget(request.Object,request.Field)));
        }
    }
    IResult UseAgentScope(AgentConnectionRegistry registry,AgentConnectionRegistry.ScopeUse request)
    {
        lock(supervisionGate)
        {
            if(request.Project is null||!slots.TryGetValue(request.Project,out var slot)||!slot.Unlocked||slot.State is not { } state||!slot.Project.LocalSupervision)
                return Results.StatusCode(403);
            return Results.Json(registry.UseScope(request,()=>state.CaptureWorkerTarget(request.Object,request.Field)));
        }
    }
    async Task<IResult> RunAgentTurn(HttpContext context,AgentConnectionRegistry.ScopeUse request)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(agentConnections is null)return Results.NotFound();
        if(request.Project is null||!slots.TryGetValue(request.Project,out var slot)||!slot.Unlocked||slot.State is not { } state||!slot.Project.LocalSupervision)
            return Results.StatusCode(403);
        try{return Results.Json(await agentConnections.RunTurn(request,()=>state.CaptureWorkerTarget(request.Object,request.Field),context.RequestAborted));}
        catch(InvalidOperationException error){return Results.Conflict(new{error=error.Message});}
        catch(Exception error) when(error is IOException or ArgumentException or UnauthorizedAccessException){return Results.Conflict(new{error="Owned fixture turn unavailable"});}
    }
    IResult StartGlobalHelper(AgentConnectionRegistry registry,AgentConnectionRegistry.StateRequest request)
    {
        lock(supervisionGate)
        {
            if(globalHelperRoot is null)return Results.NotFound();
            if(request.Id is null||!registry.PermitGlobalMock(request.Id,request.Version))return Results.Conflict(new{error="Explicit current checked local Agent profile required"});
            if(globalHelper is {Terminal:false})
                return globalProfile==(request.Id,request.Version)?Results.Json(globalHelper.Info()):Results.Conflict(new{error="Close the global session before changing Agent"});
            globalHelper?.DisposeAsync().AsTask().GetAwaiter().GetResult();globalHelper=null;
            globalStore??=new GlobalHelperStore(globalHelperRoot);globalStore.Verify();
            LocalSupervisionSidecar.PrepareGlobalData(globalHelperRoot);
            globalHelper=new LocalSupervisionHost(globalHelperRoot,null);globalProfile=(request.Id,request.Version);
            return Results.Json(globalHelper.Info());
        }
    }
    IResult GlobalHelperStatus()
    {
        lock(supervisionGate)
        {
            if(globalHelperRoot is null)return Results.NotFound();
            return Results.Json(globalHelper?.Info()??new{state="closed"});
        }
    }
    IResult GlobalHelperCommand(AgentConnectionRegistry registry,LocalSupervisionHost.GlobalCommand request)
    {
        lock(supervisionGate)
        {
            if(globalHelper is null||globalStore is null||globalProfile is not { } profile)return Results.NotFound();
            globalStore.Verify();
            if((request.Action is "prepare" or "approve")&&!registry.PermitGlobalMock(profile.Id,profile.Version))
                return Results.Conflict(new{error="Global local Agent readiness expired; close and check the profile"});
            return globalHelper.SendGlobal(request);
        }
    }
    IResult ResourceAccess(string id,Func<TargetCollaborationProbe,object> operation)
    {
        if(id is null||!slots.TryGetValue(id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(!slot.Unlocked)return Results.StatusCode(403);
        return Results.Json(operation(state));
    }
    IResult ChangeParticipant(ParticipantChangeRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(!slot.Unlocked||!state.LanAvailable)return Results.StatusCode(403);
        if(string.IsNullOrEmpty(request.Participant)||request.Participant.Length>61||request.ExpectedVersion<=0)return Results.BadRequest();
        return Results.Json(state.ChangeParticipant(request.Participant,request.Action,request.ExpectedVersion));
    }
    IResult Open(OpenRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot))return Results.NotFound();
        if(!slot.Unlocked)return Results.StatusCode(403);
        var state=slot.Open();
        return Results.Json(new{id=slot.Project.Id,token=state.Tokens["writerA"],info=state.HomeInfo(),interactiveStage=slot.Project.InteractiveStage,participantsAvailable=state.LanAvailable,localSupervision=slot.Project.LocalSupervision,runtimeExportAvailable=slot.Project.RuntimeExportRoot is not null,developmentFunctionBuild=slot.Project.DevelopmentFunctionBuild&&!slot.Project.FrameRuntime,frameRuntime=slot.Project.FrameRuntime,frameTarget=OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":null});
    }
    IResult StartSupervision(OpenRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state||!slot.Project.LocalSupervision)
            return Results.NotFound();
        lock(supervisionGate)
        {
            if(supervisors.TryGetValue(request.Id,out var previous))
            {
                if(!previous.Terminal)return Results.Json(previous.Info());
                previous.DisposeAsync().AsTask().GetAwaiter().GetResult();supervisors.Remove(request.Id);
            }
            if(agentConnections is not null&&!agentConnections.PermitMock(request.Id))return Results.Conflict(new{error="Explicit current checked local fixture profile binding required; live providers remain disabled"});
            if(supervisors.Values.Count(host=>!host.Terminal)>=4)return Results.Conflict(new{error="Local supervision capacity"});
            var basis=state.PrepareSupervision(slot.Project.Store);
            var host=new LocalSupervisionHost(basis.Store,basis.Project);
            supervisors.Add(request.Id,host);return Results.Json(host.Info());
        }
    }
    IResult SupervisionStatus(string id)
    {
        lock(supervisionGate)return supervisors.TryGetValue(id,out var host)?Results.Json(host.Info()):Results.NotFound();
    }
    IResult SupervisionCommand(LocalSupervisionHost.Command request)
    {
        lock(supervisionGate)
        {
            if(request.Id is null||!supervisors.TryGetValue(request.Id,out var host)||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
            WorkerScalarTarget? basis=request.Action switch{
                "assign-proposal" or "augment-open"=>state.CaptureWorkerTarget(request.Target,request.Field),
                "assign-source"=>state.CaptureWorkerSource(request.Target,request.Field),
                "assign-compound"=>state.CaptureWorkerCompound(request.Target,request.Field),_=>null};
            if(request.Action is "augment-reroll" or "augment-select")
            {
                var prior=host.AugmentBasis()??throw new InvalidOperationException("Open Augment projection first");
                basis=state.CaptureWorkerTarget(prior.Id,prior.Field);
            }
            if(request.Action=="augment-open"&&basis?.Field is "description" or "signature")throw new InvalidOperationException("Ordinary scalar projection required");
            long? verified=request.Action=="verify-proposal"?state.VerifiedWorkerRevision(host.Proposal(request.Task)??throw new InvalidOperationException("Worker proposal required")):null;
            // Owner withdrawal and journal submission serialize on the project gate. A
            // later native refusal cannot revive an old authorization; review again.
            string? rejectWorker=request.Action=="reject"?host.Proposal(request.Task)?.Worker:null;
            Action? withdraw=request.Action switch{
                "reject"=>()=>state.WithdrawWorkerReviews(request.Task,rejectWorker),
                "cancel"=>()=>state.WithdrawWorkerReviews(request.Task),
                "close"=>()=>state.WithdrawWorkerReviews(null),_=>null};
            var group=request.Action=="assign-group"?state.CaptureWorkerGroup(request.Targets):null;
            return host.Send(request,basis,verified,withdraw,group);
        }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record WorkerReviewRequest([property:JsonRequired]string Id,[property:JsonRequired]string Task,[property:JsonRequired]bool Approve,int[]? Selected=null);
    IResult WorkerReview(WorkerReviewRequest request)
    {
        lock(supervisionGate)
        {
            if(request.Id is null||request.Task is null||!supervisors.TryGetValue(request.Id,out var host)||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)
                return Results.NotFound();
            if(host.Proposal(request.Task) is not { } proposal)return Results.Conflict(new{error="Actual Worker result required"});
            return Results.Json(state.ReviewWorker(proposal,request.Approve,request.Selected));
        }
    }
    internal sealed record ProjectionMaintenanceRequest([property:JsonRequired]string Id,ConfirmedPublicProjection.Key? Selected=null);
    IResult MaintainProjection(ProjectionMaintenanceRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state||!slot.Project.LocalSupervision)
            return Results.NotFound();
        return Results.Json(state.MaintainPublicProjection(request.Selected));
    }
    IResult RequestRun(RunRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(request.Revision<0||request.Target is not ("portable" or "windows" or "linux"))return Results.BadRequest(new{error="Explicit confirmed revision and registered target required"});
        if(request.InteractiveStage&&(!slot.Project.InteractiveStage||!request.Execute||request.Context is not null))
            return Results.BadRequest(new{error="Host-enabled explicit native Stage execution required"});
        if(request.ResourceRevision is not null&&(request.ResourceRevision<0||request.Execute||request.Context is not null||request.InteractiveStage||slot.Project.RuntimeExportRoot is null))
            return Results.BadRequest(new{error="Explicit host-configured confirmed runtime export required"});
        if(request.FunctionBuild&&(!slot.Project.DevelopmentFunctionBuild||slot.Project.FrameRuntime||request.InteractiveStage||request.Context is not null||request.ResourceRevision is not null))
            return Results.BadRequest(new{error="Host-enabled ordinary development function DLL Build required"});
        ContextInvocation? context=null;
        if(request.Context is not null)
        {
            if(!request.Execute)return Results.BadRequest(new{error="Explicit context execution required"});
            context=state.ValidateHomeContext(request.Context,request.Revision);
        }
        lock(jobGate)
        {
            foreach(var prior in jobs.Values.Where(job=>job.Terminal&&job.Task.IsCompleted).OrderBy(job=>job.Sequence))
            {
                if(jobs.Count<24)break;
                if(jobs.TryRemove(prior.Id,out _))prior.Cancel.Dispose();
            }
            if(jobs.Count>=24)return Results.Conflict(new{error="Wait for owned job finalization"});
            if(jobs.Values.Any(job=>job.Slot==slot&&!job.Terminal))return Results.Conflict(new{error="A project job is already active"});
            if(jobs.Values.Count(job=>!job.Terminal)>=4)return Results.Conflict(new{error="Too many active jobs"});
            bool frame=slot.Project.FrameRuntime&&request.Execute&&!request.InteractiveStage&&context is null;
            if(frame&&request.Target!=(OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":""))
                return Results.BadRequest(new{error="Cooperative desktop Run requires the native host target"});
            var job=new Job(RandomId(),slot,request.Revision,request.Target,request.Execute,++nextSequence,context,request.InteractiveStage,request.ResourceRevision,frame,request.FunctionBuild);
            jobs.TryAdd(job.Id,job);
            lock(job.Gate)job.Task=Task.Run(()=>Prepare(job,state));
            return Results.Json(new{id=job.Id});
        }
    }
    async Task Prepare(Job job,TargetCollaborationProbe state)
    {
        try
        {
            job.Cancel.Token.ThrowIfCancellationRequested();
            var snapshot=state.CaptureHomeSnapshot(job.Revision,job.Target,job.ResourceRevision,capturePictures:job.Context is null&&!job.Stage);
            if(job.FunctionBuild&&snapshot.Resources is not null)throw new InvalidOperationException("Development function DLL Build does not support resource-bound runtime; select final pack Build");
            job.Cancel.Token.ThrowIfCancellationRequested();
            var inspection=await Child(job,[job.Slot.Project.ClosedDataOnly?"--inspect-home-data-snapshot":"--inspect-home-run-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,snapshot.Digest]);
            if(inspection.Code!=0||inspection.Truncated)throw new InvalidOperationException("Confirmed source inspection failed: "+inspection.Err);
            var reviewed=JsonNode.Parse(inspection.Out)??throw new InvalidDataException("Missing source inspection");
            if(reviewed["revision"]?.GetValue<long>()!=job.Revision)throw new InvalidDataException("Source inspection revision differs");
            string? source=reviewed["sourceApproval"]?.GetValue<string>();
            if(source is not null&&!Hex(source))throw new InvalidDataException("Invalid source approval receipt");
            string? resourceDigest=snapshot.Resources is null?null:JsonData.Digest(snapshot.Resources);
            if(job.ExportPath is { } destination)LocalEditorPackage.RequireFresh(destination,job.Slot.Project.Store);
            string digest=JsonData.Digest(new{job.Id,project=job.Slot.Project.Id,job.Revision,job.Target,job.Execute,job.FunctionBuild,snapshot.Approval,snapshot.Digest,source,context=job.Context,interactiveStage=job.Stage,frameRuntime=job.Frame,resourceRevision=snapshot.Resources?.Revision??job.ResourceRevision,resourceDigest,exportPath=job.ExportPath});
            lock(job.Gate)
            {
                job.Cancel.Token.ThrowIfCancellationRequested();
                job.Snapshot=snapshot;job.SourceApproval=source;job.Approval=digest;
                job.State="awaiting-approval";job.Message="Waiting for exact host console approval";
                Console.WriteLine("HOME_REVIEW "+JsonSerializer.Serialize(new{job=job.Id,project=job.Slot.Project.Id,job.Revision,job.Target,job.Execute,functionBuild=job.FunctionBuild,approval=digest,baseline=snapshot.Approval,snapshot=snapshot.Digest,authored=reviewed,context=job.Context,interactiveStage=job.Stage,frameRuntime=job.Frame,resourceRevision=snapshot.Resources?.Revision??job.ResourceRevision,resourceDigest,exportPath=job.ExportPath},Web));
                Console.WriteLine("HOME_APPROVE_COMMAND approve "+job.Id+" "+digest);
            }
        }
        catch(OperationCanceledException){Finish(job,"cancelled","Cancelled");}
        catch(Exception error){Failure(job,error);}
    }
    void Approve(string id,string digest)
    {
        if(!jobs.TryGetValue(id,out var job)){Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
        lock(job.Gate)
        {
            if(job.State!="awaiting-approval"||job.Approval!=digest||job.Snapshot is null||job.Cancel.IsCancellationRequested)
            {Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
            job.State="executing";job.Message=job.FunctionBuild?"Building approved development function DLLs":job.Export?"Building approved runtime export":job.Execute?"Building and running approved revision":"Building approved revision";
            job.Task=Task.Run(()=>Execute(job));
            Console.WriteLine("HOME_APPROVED "+id);
        }
    }
    async Task Execute(Job job)
    {
        try
        {
            var snapshot=job.Snapshot!;
            if(job.Frame){lock(job.Gate){job.Cancel.Token.ThrowIfCancellationRequested();job.FrameOwner=new OwnedFrameControl();}}
            bool cacheEligible=!job.Export&&job.Context is null&&!job.Stage&&!job.Frame&&snapshot.Resources is null;
            bool allowCache=cacheEligible&&!job.Slot.ColdBuildAfterCacheFailure;
            if(cacheEligible)job.Slot.ColdBuildAfterCacheFailure=false;
            var packCache=allowCache?job.Slot.BuildCache:null;
            if(allowCache&&packCache is null&&job.Slot.BuildCacheGenerations<8)
            {
                packCache=new(Path.Combine(Path.GetTempPath(),"confectory-approved-pack-cache-"+Guid.NewGuid().ToString("N")),null);
                job.Slot.BuildCacheGenerations++;
            }
            // Preserve uncertain old generations, but bound accumulation.
            // Beyond the session limit use the existing isolated cold path.

            // Only publish a reuse receipt from successful exact approved Build/Run.
            // A failed or cancelled job leaves the prior evidence untouched and
            // the next job builds with a fresh private cache.
            if(cacheEligible)job.Slot.BuildCache=null;
            if(packCache is not null)job.Slot.ColdBuildAfterCacheFailure=true;
            var result=job.Export
                ?await Child(job,["--execute-home-runtime-export",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,snapshot.Digest,job.SourceApproval??"-",job.ResourceRevision!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),JsonData.Digest(snapshot.Resources),job.ExportPath!],
                    JsonSerializer.Serialize(snapshot.Resources,Web))
                :job.Context is { } context
                ?await Child(job,["--execute-home-context-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    snapshot.Approval,job.Target,snapshot.Digest,job.SourceApproval??"-",JsonData.Digest(context)],JsonSerializer.Serialize(context,Web))
                :snapshot.Resources is { } pictures
                ?await Child(job,["--execute-home-run-snapshot-resources",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Frame?"frame":job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",pictures.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),JsonData.Digest(pictures)],
                    JsonSerializer.Serialize(pictures,Web))
                :job.FunctionBuild
                ?await Child(job,["--execute-home-function-build-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",packCache?.Root??"-",packCache?.PriorDigest??"-"])
                :packCache is not null
                ?await Child(job,["--execute-home-build-cache",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",packCache.Root,packCache.PriorDigest??"-"])
                :await Child(job,["--execute-home-run-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Stage?"stage":job.Frame?"frame":job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-"]);
            job.Cancel.Token.ThrowIfCancellationRequested();
            if(result.Code!=0||result.Truncated)throw new InvalidOperationException("Approved build/run failed: "+result.Err);
            var receipt=JsonNode.Parse(result.Out)??throw new InvalidDataException("Missing native build receipt");
            if(receipt["revision"]?.GetValue<long>()!=job.Revision||receipt["approval"]?.GetValue<string>()!=snapshot.Approval||
                receipt["sourceApproval"]?.GetValue<string>()!=job.SourceApproval||receipt["target"]?.GetValue<string>()!=job.Target||
                receipt["executed"]?.GetValue<bool>()!=job.Execute)
                throw new InvalidDataException("Native receipt differs from approved job");
            if(job.FunctionBuild&&receipt["report"]?["artifactLayout"]?.GetValue<string>()!=Builder.DevelopmentArtifactLayout)
                throw new InvalidDataException("Development layout receipt differs from approved job");
            if(job.Export&&(receipt["resourceRevision"]?.GetValue<long>()!=job.ResourceRevision||
                receipt["package"]?.GetValue<string>()!=job.ExportPath||receipt["compiled"]?.GetValue<bool>()!=true||!Hex(receipt["digest"]?.GetValue<string>())))
                throw new InvalidDataException("Runtime export receipt differs from approved job");
            if(!job.Export&&snapshot.Resources is { } bound&&(receipt["resourceRevision"]?.GetValue<long>()!=bound.Revision||
                receipt["resourceDigest"]?.GetValue<string>()!=JsonData.Digest(bound)))
                throw new InvalidDataException("Native resource receipt differs from approved job");
            string output=job.Export?"Runtime package exported. See host console for path and exact receipt.":receipt["stdout"]?.GetValue<string>()??"";
            if(job.Context is not null)
            {
                if(receipt["context"]?.GetValue<string>()!=JsonData.Digest(job.Context))throw new InvalidDataException("Context receipt differs");
                output+="\nResult: "+(receipt["contextResult"]?.ToJsonString()??"null");
            }
            if(packCache is not null)
            {
                string? digest=receipt["buildCacheDigest"]?.GetValue<string>();
                if(!Hex(digest))throw new InvalidDataException("Native pack cache receipt missing");
                job.Slot.BuildCache=packCache with {PriorDigest=digest};
                job.Slot.ColdBuildAfterCacheFailure=false;
            }
            if(output.Length>65536)output=output[..65536]+"\n[output truncated]";
            Finish(job,"completed",job.Export?"Approved runtime export completed":job.Context is not null?"Approved context invocation completed":job.Execute?"Approved Build/Run completed":"Approved Build completed",output);
            // The exact private artifact path is host-only.
            Console.WriteLine("HOME_RESULT "+JsonSerializer.Serialize(new{job=job.Id,revision=job.Revision,artifact=job.Export?receipt["package"]?.GetValue<string>():receipt["output"]?.GetValue<string>(),digest=job.Export?receipt["digest"]?.GetValue<string>():null,packCache=packCache?.Root}));
        }
        catch(OperationCanceledException){Finish(job,"cancelled","Cancelled");}
        catch(Exception error){Failure(job,error);}
        finally{try{job.FrameOwner?.Dispose();}catch(Exception error) when(error is IOException or UnauthorizedAccessException){Console.WriteLine("HOME_FRAME_CLEANUP_PENDING "+job.Id);}}
    }
    static void Finish(Job job,string state,string message,string output="")
    {
        lock(job.Gate)
        {
            job.State=job.Cancel.IsCancellationRequested?"cancelled":state;
            job.Message=job.State=="cancelled"?"Cancelled":message;job.Output=job.State=="cancelled"?(job.Frame?job.Output:""):output;job.LogVersion++;
            if(job.Snapshot is { Resources:not null } snapshot)job.Snapshot=snapshot with{Resources=null};
        }
    }
    static void Failure(Job job,Exception error)
    {
        Console.WriteLine("HOME_JOB_FAILURE "+JsonSerializer.Serialize(new{job=job.Id,reason=error.Message}));
        string diagnostics=string.Join(", ",Regex.Matches(error.Message,@"\bCS\d{4}\b").Select(match=>match.Value).Distinct().Take(10));
        string reason=job.Stage&&(error.Message.Contains("Interactive Stage requires exact trusted adapter source and native imports",StringComparison.Ordinal)||
            error.Message.Contains("Interactive Stage native provider binding differs",StringComparison.Ordinal))
            ?"Interactive Stage exact trusted adapter or provider contract differs; see host console":
            "Build/Run or snapshot failed; see host console"+(diagnostics.Length>0?" ("+diagnostics+")":"");
        // Publish the terminal failure only with the actual failure
        // observation made under the same job lock. No source content,
        // raw exception, path or token goes into the incident archive.
        lock(job.Gate)
        {
            Finish(job,"failed",reason);
            if(job.State=="failed"&&job.Slot.State is { } state)
                state.RecordJobFailure(job.Id,job.Revision,job.Target,job.Export?"export":job.Stage?"stage":job.Context is not null?"context":job.Execute?"run":"build",
                    diagnostics.Length==0?[]:diagnostics.Split(", ",StringSplitOptions.None));
        }
    }
    static void Stop(Job job)
    {
        lock(job.Gate)
        {
            if(job.Terminal)return;
            job.Cancel.Cancel();
            if(job.State=="awaiting-approval"){job.State="cancelled";job.Message="Cancelled";if(job.Snapshot is { Resources:not null } snapshot)job.Snapshot=snapshot with{Resources=null};}
            else{job.State="stopping";job.Message="Stopping owned job";}
        }
    }
    IResult FrameControl(FrameRequest request)
    {
        if(request.Job is null||!jobs.TryGetValue(request.Job,out var job))return Results.NotFound();
        OwnedFrameControl owner;CancellationToken cancellation;
        lock(job.Gate)
        {
            if(!job.Frame||job.State!="running"||job.FrameOwner is null||job.Cancel.IsCancellationRequested)
                return Results.Conflict(new{error="Current owned frame runtime unavailable"});
            owner=job.FrameOwner;cancellation=job.Cancel.Token;
        }
        try{return Results.Json(owner.Control(request.Operation,request.Epoch,request.Sequence,request.Ack,cancellation));}
        catch(ArgumentException){return Results.BadRequest(new{error="Unknown frame operation"});}
        catch(InvalidOperationException error){return Results.Conflict(new{error=error.Message});}
    }
    IResult ResizeSurface(ResizeRequest request)
    {
        if(request.Job is null||request.Epoch is null||request.Publisher is null||request.Command is null||
            !jobs.TryGetValue(request.Job,out var job))return Results.NotFound();
        OwnedFrameControl owner;CancellationToken cancellation;
        lock(job.Gate)
        {
            if(!job.Frame||job.State!="running"||job.FrameOwner is null||job.Cancel.IsCancellationRequested)
                return Results.Conflict(new{error="Current owned runtime unavailable"});
            owner=job.FrameOwner;cancellation=job.Cancel.Token;
        }
        try{return Results.Json(owner.ResizeOutput(request.Epoch,request.Publisher,request.Command,request.Sequence,request.Width,request.Height,cancellation));}
        catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
        catch(InvalidOperationException error){return Results.Conflict(new{error=error.Message});}
    }
    IResult RunOutput(string id,string epoch,string cursor,string operation)
    {
        if(!jobs.TryGetValue(id,out var job))return Results.NotFound();
        OwnedFrameControl owner;CancellationToken cancellation;
        lock(job.Gate)
        {
            if(!job.Frame||job.State!="running"||job.FrameOwner is null||job.Cancel.IsCancellationRequested)
                return Results.Conflict(new{error="Current owned runtime unavailable"});
            owner=job.FrameOwner;cancellation=job.Cancel.Token;
        }
        var result=owner.Output(operation,epoch,cursor,cancellation);
        return cancellation.IsCancellationRequested?Results.Conflict(new{error="Owned runtime ended"}):Results.Json(result);
    }
    IResult ProjectStatus(string id)
    {
        if(!slots.TryGetValue(id,out var slot)||slot.State is not { } state)return Results.NotFound();
        var active=jobs.Values.Where(job=>job.Slot==slot).OrderBy(job=>job.Sequence).ToArray();
        foreach(var job in active)
        {
            OwnedFrameControl? owner;CancellationToken cancellation=default;
            lock(job.Gate){owner=job.Frame&&job.State=="running"?job.FrameOwner:null;if(owner is not null)cancellation=job.Cancel.Token;}
            owner?.Observe(cancellation);
        }
        return Results.Json(new{info=state.HomeInfo(),jobs=active.Select(job=>job.Info()).ToArray()});
    }
    static async Task<(string Text,bool Truncated)> ReadFrameOutput(Job job,StreamReader reader,CancellationTokenSource timeout)
    {
        var result=new StringBuilder();bool truncated=false,started=false;
        await foreach(string line in BoundedLines(reader))
        {
            const string start="HOME_FRAME_STARTED ";
            if(line.StartsWith(start,StringComparison.Ordinal))
            {
                if(started||!int.TryParse(line[start.Length..],out int pid)||pid<=0)throw new InvalidDataException("Invalid runtime start receipt");
                started=true;timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                lock(job.Gate){if(!job.Cancel.IsCancellationRequested){job.State="running";job.Message="Approved native desktop runtime";}}
                Console.WriteLine("HOME_FRAME_PROCESS "+JsonSerializer.Serialize(new{job=job.Id,pid}));
                continue;
            }
            const string prefix="HOME_FRAME_LOG ";
            if(line.StartsWith(prefix,StringComparison.Ordinal))
            {
                if(!started||line.Length>65536)throw new InvalidDataException("Native runtime log envelope");
                string chunk=JsonSerializer.Deserialize<string>(line[prefix.Length..])??throw new InvalidDataException("Native runtime log text required");
                lock(job.Gate){job.Output+=chunk;if(job.Output.Length>65536)job.Output=job.Output[^65536..];job.LogVersion++;}
                continue;
            }
            int keep=Math.Min(line.Length,8*1024*1024-result.Length);
            if(keep>0)result.Append(line.AsSpan(0,keep));if(keep<line.Length)truncated=true;
        }
        return(result.ToString(),truncated);
    }
    static async Task<(string Text,bool Truncated)> ReadBounded(StreamReader reader,int limit)
    {
        var buffer=new char[4096];var result=new StringBuilder();bool truncated=false;
        for(int count;(count=await reader.ReadAsync(buffer))!=0;)
        {
            int keep=Math.Min(count,limit-result.Length);if(keep>0)result.Append(buffer,0,keep);
            if(keep<count)truncated=true;
        }
        return(result.ToString(),truncated);
    }
    static bool ExactLong(string? text,bool nonnegative=false)=>text is not null&&
        long.TryParse(text,System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out long value)&&
        (!nonnegative||value>=0)&&value.ToString(System.Globalization.CultureInfo.InvariantCulture)==text;
    IResult StageControl(StageRequest request)
    {
        if(request.Job is null||!jobs.TryGetValue(request.Job,out var job))return Results.NotFound();
        bool create=request.Action=="create",write=request.Action=="write",finish=request.Action=="finish",advance=request.Action=="advance",
            transition=request.Action is "transition-keep" or "transition-stop";
        if(request.ExpectedSequence<0||request.Action is not ("create" or "enter" or "write" or "stop" or "close" or "finish" or "advance" or "subscribe" or "poll" or "unsubscribe" or "transition-keep" or "transition-stop")||
            (transition?!ExactLong(request.OtherEpoch,true):request.OtherEpoch is not null)||
            (finish?request.Slot!=""||request.Epoch is not null||request.Value is not null:request.Slot is not ("A" or "B")||
            (create?request.Epoch is not null:!ExactLong(request.Epoch,true))||
            (advance?(!ExactLong(request.Value,true)||long.Parse(request.Value!,System.Globalization.CultureInfo.InvariantCulture)>1000):
                create||write?!ExactLong(request.Value):request.Value is not null)))
            return Results.BadRequest(new{error="Bounded native Stage command required"});
        lock(job.Gate)
        {
            if(!job.Stage||job.State!="interactive"||job.StageInput is null||job.Cancel.IsCancellationRequested||job.RuntimePending is not null||
                request.ExpectedSequence!=job.RuntimeSequence||job.RuntimeSequence>=4096)return Results.Conflict(new{error="Current interactive Stage session unavailable"});
            int sequence=checked(job.RuntimeSequence+1);
            job.RuntimePending=sequence;job.RuntimeFinishing=finish;
            try
            {
                job.StageInput.WriteLine(JsonSerializer.Serialize(new{sequence,request.Action,request.Slot,request.Epoch,request.Value,request.OtherEpoch},Web));
                job.StageInput.Flush();
                return Results.Json(new{sequence});
            }
            catch(Exception error) when(error is IOException or ObjectDisposedException or InvalidOperationException)
            {job.Cancel.Cancel();return Results.Conflict(new{error="Stage command delivery uncertain; stopping owned session"});}
        }
    }
    static async IAsyncEnumerable<string> BoundedLines(StreamReader reader)
    {
        var buffer=new char[4096];var line=new StringBuilder();
        for(int count;(count=await reader.ReadAsync(buffer))!=0;)
        {
            int start=0;
            for(int i=0;i<count;i++)if(buffer[i]=='\n')
            {
                if(line.Length+i-start>8*1024*1024)throw new InvalidDataException("Runtime output line exceeds limit");
                line.Append(buffer,start,i-start);yield return line.ToString().TrimEnd('\r');line.Clear();start=i+1;
            }
            if(line.Length+count-start>8*1024*1024)throw new InvalidDataException("Runtime output line exceeds limit");
            line.Append(buffer,start,count-start);
        }
        if(line.Length>0)yield return line.ToString();
    }
    static async Task<(string Text,bool Truncated)> ReadStageOutput(Job job,StreamReader reader)
    {
        var result=new StringBuilder();bool truncated=false;
        await foreach(string line in BoundedLines(reader))
        {
            const string prefix="STAGE_STATE ";
            if(line.StartsWith(prefix,StringComparison.Ordinal))
            {
                if(line.Length>4096)throw new InvalidDataException("Oversized Stage state");
                using var doc=JsonDocument.Parse(line[prefix.Length..]);var root=doc.RootElement;
                if(root.ValueKind!=JsonValueKind.Object||root.EnumerateObject().Count()!=4||
                    !root.TryGetProperty("sequence",out var seq)||!seq.TryGetInt32(out int sequence)||
                    !root.TryGetProperty("accepted",out var accepted)||accepted.ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                    !root.TryGetProperty("reason",out var reason)||reason.ValueKind!=JsonValueKind.String||reason.GetString()!.Length>64||
                    !root.TryGetProperty("states",out var states)||states.ValueKind!=JsonValueKind.Array||states.GetArrayLength()!=2)
                    throw new InvalidDataException("Invalid native Stage state");
                var slots=new List<string>();
                foreach(var row in states.EnumerateArray())
                {
                    if(row.ValueKind!=JsonValueKind.Object||row.EnumerateObject().Count()!=8||
                        row.GetProperty("slot").ValueKind!=JsonValueKind.String||row.GetProperty("status").GetString() is not ("created" or "active" or "stopped" or "closing" or "closed")||
                        !ExactLong(row.GetProperty("epoch").GetString(),true)||
                        (row.GetProperty("value").ValueKind!=JsonValueKind.Null&&!ExactLong(row.GetProperty("value").GetString()))||
                        row.GetProperty("subscribed").ValueKind is not (JsonValueKind.True or JsonValueKind.False)||
                        (row.GetProperty("observedValue").ValueKind!=JsonValueKind.Null&&!ExactLong(row.GetProperty("observedValue").GetString()))||
                        (row.GetProperty("observedRevision").ValueKind!=JsonValueKind.Null&&!ExactLong(row.GetProperty("observedRevision").GetString(),true))||
                        (row.GetProperty("observedValue").ValueKind==JsonValueKind.Null)!=(row.GetProperty("observedRevision").ValueKind==JsonValueKind.Null)||
                        (!row.GetProperty("subscribed").GetBoolean()&&row.GetProperty("observedValue").ValueKind!=JsonValueKind.Null)||
                        (row.GetProperty("fixedSteps").ValueKind!=JsonValueKind.Null&&(!row.GetProperty("fixedSteps").TryGetInt32(out int count)||count is <0 or >8)))
                        throw new InvalidDataException("Invalid native Stage slot");
                    slots.Add(row.GetProperty("slot").GetString()!);
                }
                if(!slots.SequenceEqual(new[]{"A","B"}))throw new InvalidDataException("Stage slot identity differs");
                lock(job.Gate)
                {
                    if(job.Cancel.IsCancellationRequested)continue;
                    if(sequence==0?job.RuntimeState is not null||job.RuntimePending is not null||!accepted.GetBoolean():job.RuntimePending!=sequence)
                        throw new InvalidDataException("Unexpected native Stage receipt sequence");
                    job.RuntimeSequence=sequence;job.RuntimePending=null;job.RuntimeState=root.Clone();
                    if(job.RuntimeFinishing&&accepted.GetBoolean())
                    {job.State="finishing";job.Message="Closing approved native Stage session";}
                    else{job.RuntimeFinishing=false;job.State="interactive";job.Message="Approved native Stage session";}
                }
                continue;
            }
            int keep=Math.Min(line.Length+1,8*1024*1024-result.Length);
            if(keep>0)result.Append(line.AsSpan(0,Math.Min(keep,line.Length)));
            if(keep>line.Length)result.Append('\n');
            if(keep<line.Length+1)truncated=true;
        }
        return(result.ToString(),truncated);
    }
    static async Task<(int Code,string Out,string Err,bool Truncated)> Child(Job job,string[] args,string? input=null)
    {
        job.Cancel.Token.ThrowIfCancellationRequested();
        var info=new ProcessStartInfo(Processes.DotNet()){UseShellExecute=false,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        info.ArgumentList.Add(typeof(LocalProjectHome).Assembly.Location);
        foreach(var arg in args)info.ArgumentList.Add(arg);
        // No home/project bearer token is placed in process arguments or env.
        foreach(string key in new[]{"TMPDIR","TEMP","TMP"})info.Environment[key]=args[1];
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"]="0";info.Environment["MSBUILDDISABLENODEREUSE"]="1";
        OwnedFrameControl.RemoveAmbient(info);
        bool frame=job.Frame&&args[0] is "--execute-home-run-snapshot" or "--execute-home-run-snapshot-resources";
        if(frame)(job.FrameOwner??throw new InvalidOperationException("Frame owner missing")).Apply(info);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(job.Cancel.Token);timeout.CancelAfter(TimeSpan.FromMinutes(4));
        using var process=Process.Start(info)??throw new IOException("Unable to start owned native build");
        bool stage=job.Stage&&args[0]=="--execute-home-run-snapshot";
        var stdout=stage?ReadStageOutput(job,process.StandardOutput):frame?ReadFrameOutput(job,process.StandardOutput,timeout):ReadBounded(process.StandardOutput,8*1024*1024);
        var stderr=ReadBounded(process.StandardError,256*1024);
        try
        {
            if(input is not null)await process.StandardInput.WriteAsync(input.AsMemory(),timeout.Token);
            if(stage){lock(job.Gate)job.StageInput=process.StandardInput;}
            else process.StandardInput.Close();
            var exit=process.WaitForExitAsync(timeout.Token);
            if((stage||frame)&&await Task.WhenAny(exit,stdout)==stdout&&stdout.IsFaulted)await stdout;
            await exit;
            var output=await stdout.WaitAsync(timeout.Token);var error=await stderr.WaitAsync(timeout.Token);
            return(process.ExitCode,output.Text,error.Text,output.Truncated||error.Truncated);
        }
        catch(OperationCanceledException)
        {
            if(!process.HasExited)process.Kill(entireProcessTree:true);
            await process.WaitForExitAsync();
            try{await Task.WhenAll(stdout,stderr).WaitAsync(TimeSpan.FromSeconds(5));}catch(TimeoutException){}
            if(job.Cancel.IsCancellationRequested)throw;
            throw new TimeoutException("Owned build/run time limit");
        }
        catch
        {
            if(!process.HasExited)process.Kill(entireProcessTree:true);
            await process.WaitForExitAsync();
            try{await stderr.WaitAsync(TimeSpan.FromSeconds(5));}catch(TimeoutException){}
            throw;
        }
        finally{if(stage){lock(job.Gate){job.StageInput=null;job.RuntimePending=null;}}}
    }
    void InspectOrApprovePack(string id,string candidate,string revision,string? requestedApproval)
    {
        if(!slots.TryGetValue(id,out var slot)||slot.State is not { } state||slot.Project.ConfigurationPack is not { } selected||
            !long.TryParse(revision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected)||
            slot.Project.LocalPacks?.SingleOrDefault(pack=>pack.Id==candidate) is not { } local)
            throw new InvalidOperationException("Opened project and explicitly selected local pack candidate required");
        var pending=slot.PendingPack;slot.PendingPack=null;
        if(requestedApproval is not null&&(pending is null||pending.Candidate!=candidate||pending.Revision!=expected||pending.Approval!=requestedApproval))
            throw new InvalidOperationException("Exact pending local pack inspection approval required");
        var observed=LocalPackSnapshot.Capture(local.Root,local.PackFile,slot.Project.Store,local.Entry,local.Dependencies?.Select(dep=>(dep.Root,dep.PackFile)).ToArray());
        state.RequireHomePack(expected,selected,observed.Snapshot);
        string approval=JsonData.Digest(new{format="local-pack-approval-v1",id,candidate,expected,observed.Snapshot.Digest,observed.Authority});
        if(requestedApproval is null)
        {
            slot.PendingPack=new(candidate,expected,approval);
            Console.WriteLine("HOME_PACK_INSPECT "+JsonSerializer.Serialize(new{project=id,candidate,revision=expected,approval,
                pack=observed.Snapshot.Summary(),files=observed.Snapshot.Parts().SelectMany(part=>part.Files.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{pack=part.Namespace,path=row.Key,hash=JsonData.HashBytes(row.Value)})).ToArray()},Web));
            Console.WriteLine("HOME_PACK_APPROVE_COMMAND approve-pack "+id+" "+candidate+" "+revision+" "+approval);
        }
        else
        {
            if(approval!=requestedApproval)throw new InvalidOperationException("Observed local pack changed since inspection");
            var result=state.ImportHomePack(expected,selected,observed.Snapshot);
            Console.WriteLine("HOME_PACK_COMMITTED "+JsonSerializer.Serialize(result,Web));
        }
    }
    async Task OperatorLoop(Action stopApplication,bool exitOnEof)
    {
        try
        {
            while(await Console.In.ReadLineAsync(shutdown.Token) is { } line)
            {
                string[] args=line.Split(' ',StringSplitOptions.RemoveEmptyEntries);
                if(args is ["quit"])
                {
                    // Confirmed journal already durable; local drafts are
                    // never implicitly submitted by a host shutdown.
                    Console.WriteLine("HOME_STOPPING");stopApplication();return;
                }
                if(args is ["approve",var id,var digest])Approve(id,digest);
                else if(args is ["stop",var job]&&jobs.TryGetValue(job,out var active))Stop(active);
                else if(args.Length>=1&&args[0] is "owner" or "invite" or "participant" or "participants")
                {
                    try
                    {
                        if(args.Length<2||!slots.TryGetValue(args[1],out var selected))
                            throw new InvalidOperationException("Selected creator project required");
                        object result;
                        if(args is ["owner",_,var secret])
                        {
                            selected.Unlock(secret);result=new{project=selected.Project.Id,owner=true};
                        }
                        else
                        {
                            if(!selected.Unlocked||selected.State is not { } projectState)
                                throw new InvalidOperationException("Creator proof required");
                            if(args is ["participants",_])result=projectState.Participants();
                            else if(args[0]=="invite"&&args.Length is 4 or 5)
                                result=projectState.Invite(args[2],args[3],args.Length==5?args[4]:null);
                            else if(args[0]=="participant"&&args.Length==4)
                                result=projectState.ChangeParticipant(args[2],args[3]);
                            else throw new InvalidOperationException("Bounded participant command required");
                        }
                        Console.WriteLine("HOME_PARTICIPANT "+JsonSerializer.Serialize(result,Web));
                    }
                    catch(Exception error) when(error is InvalidOperationException or IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or BuildError or PlatformNotSupportedException)
                    {Console.WriteLine("HOME_PARTICIPANT_REFUSED "+JsonSerializer.Serialize(new{reason="Creator or participant command refused"},Web));}
                }
                else if(args.Length is 4 or 5&&args[0] is "inspect-pack" or "approve-pack")
                {
                    try
                    {
                        if(args[0]=="inspect-pack"&&args.Length==4)InspectOrApprovePack(args[1],args[2],args[3],null);
                        else if(args[0]=="approve-pack"&&args.Length==5&&Hex(args[4]))InspectOrApprovePack(args[1],args[2],args[3],args[4]);
                        else throw new InvalidOperationException("Exact pack inspection or approval command required");
                    }
                    catch(Exception error) when(error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or BuildError or PlatformNotSupportedException)
                    {Console.WriteLine("HOME_PACK_REFUSED "+JsonSerializer.Serialize(new{reason=error.Message},Web));}
                }
                else if(args is ["checkpoint",var checkpointSlot,var checkpointRevision])
                {
                    try
                    {
                        if(!slots.TryGetValue(checkpointSlot,out var slot)||!slot.Unlocked||slot.State is not { } state||
                            !long.TryParse(checkpointRevision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected))
                            throw new InvalidOperationException("Opened project and expected confirmed revision required");
                        Console.WriteLine("HOME_CHECKPOINT "+JsonSerializer.Serialize(state.CheckpointHome(expected),Web));
                    }
                    catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.Security.SecurityException or PlatformNotSupportedException)
                    {Console.WriteLine("HOME_CHECKPOINT_REFUSED "+JsonSerializer.Serialize(new{reason="Confirmed checkpoint refused; original journal retained"},Web));}
                }
                else if(args is ["configure",var slotId,var revision,var mode,var targets])
                {
                    try
                    {
                        if(!slots.TryGetValue(slotId,out var slot)||slot.State is not { } state||
                            !long.TryParse(revision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected))
                            throw new InvalidOperationException("Opened project and expected revision required");
                        var selected=targets.Split(',').Order(StringComparer.Ordinal).ToArray();
                        var result=state.ConfigureHome(expected,slot.Project.ConfigurationPack,mode,selected);
                        Console.WriteLine("HOME_CONFIGURATION "+JsonSerializer.Serialize(result,Web));
                    }
                    catch(Exception error) when(error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
                    {Console.WriteLine("HOME_CONFIGURATION_REFUSED "+JsonSerializer.Serialize(new{reason=error.Message},Web));}
                }
                else Console.WriteLine("HOME_COMMAND_REFUSED");
            }
            if(exitOnEof&&!shutdown.IsCancellationRequested)stopApplication();
        }
        catch(OperationCanceledException){ }
    }
    public static async Task Run(string config,int port,string? launchProject=null,bool openBrowser=true)
    {
        await using var home=new LocalProjectHome(config);
        if(launchProject is not null)
        {
            if(home.lanSettings is not null||!home.slots.TryGetValue(launchProject,out var selected)||!selected.Unlocked)
                throw new InvalidOperationException("Launch requires an explicitly selected unlocked local-only project");
            home.launchProject=launchProject;home.launchTicket=RandomId();home.launchExpiry=DateTimeOffset.UtcNow.AddMinutes(2);
        }
        using var lan=home.lanSettings is { } settings?new LocalLanTransport(settings,port):null;
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
        builder.Logging.ClearProviders();builder.WebHost.ConfigureKestrel(options=>{options.Listen(IPAddress.Loopback,port);lan?.Configure(options);});
        var app=builder.Build();
        app.Use(async(context,next)=>
        {
            if(context.Connection.LocalPort==port)
            {
                if(!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!)||context.Request.Host.Host is not ("localhost" or "127.0.0.1"))
                {context.Response.StatusCode=403;return;}
            }
            else
            {
                // The TLS listener is a participant endpoint, never a host
                // home/approval/control endpoint. No wildcard interfaces.
                var route=Regex.Match(context.Request.Path.Value??"",@"\A/project/([a-z][a-z0-9-]{0,31})/(?:api/.*|private-draft-save\.js|yogi-capture\.js)?\z",RegexOptions.CultureInvariant);
                if(lan is null||!lan.Accept(context)||!route.Success||!home.slots.TryGetValue(route.Groups[1].Value,out var slot)||
                    !slot.Project.LanEnabled||slot.State?.LanAvailable!=true)
                {context.Response.StatusCode=403;return;}
            }
            if(context.Request.Path.Value is { } yogiPath&&(yogiPath.EndsWith("/api/yogi/send",StringComparison.Ordinal)||yogiPath.EndsWith("/api/yogi/prepare",StringComparison.Ordinal)))
            {
                long limit=yogiPath.EndsWith("/send",StringComparison.Ordinal)?512*1024:16*1024;
                if(!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!)){context.Response.StatusCode=403;return;}
                if(context.Request.ContentLength>limit){context.Response.StatusCode=413;return;}
                var feature=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(feature is {IsReadOnly:false})feature.MaxRequestBodySize=limit;
            }
            if(context.Request.Path.StartsWithSegments("/home/resources"))
            {
                // The host bearer is required before accepting even a
                // resource request body. Bound the actual transport body
                // before JSON binding (512 KiB raw copy + encoded metadata).
                if(!home.Authorized(context)){context.Response.StatusCode=401;return;}
                long limit=context.Request.Path=="/home/resources/import"?800*1024:4096;
                if(context.Request.ContentLength>limit){context.Response.StatusCode=413;return;}
                var feature=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(feature is {IsReadOnly:false})feature.MaxRequestBodySize=limit;
            }
            context.Response.Headers.CacheControl="no-store";context.Response.Headers["Referrer-Policy"]="no-referrer";
            if(context.Request.Path=="/home/launch")
            {
                if(context.Request.ContentLength>1024){context.Response.StatusCode=413;return;}
                var feature=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(feature is {IsReadOnly:false})feature.MaxRequestBodySize=1024;
            }
            await next();
        });
        NativeWorkspaceBundle.Map(app);
        NativeElementViewBundle.Map(app);
        app.MapPost("/home/launch",(HttpContext c,LaunchRequest request)=>home.RedeemLaunch(c,request));
        app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","project-home.html"),"text/html"));
        app.MapGet("/run-output.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","run-output.js"),"text/javascript"));
        app.MapGet("/home/catalog",(HttpContext c)=>home.Access(c,()=>Results.Json(new{key=home.catalogKey,agentConnectionsAvailable=home.agentConnections is not null,globalHelpersAvailable=home.globalHelperRoot is not null,projects=home.slots.Values.Select(slot=>new{id=slot.Project.Id,label=slot.Project.Label,
            template=slot.Project.TemplateName is not null,available=Exists(slot.Project.Store),opened=slot.State is not null,creatorLocked=!slot.Unlocked,localSupervision=slot.Project.LocalSupervision})})));
        app.MapGet("/home/global-helper/status",(HttpContext c)=>home.AgentAccess(c,_=>home.GlobalHelperStatus()));
        app.MapPost("/home/global-helper/open",(HttpContext c,AgentConnectionRegistry.StateRequest request)=>home.AgentAccess(c,registry=>home.StartGlobalHelper(registry,request)));
        app.MapPost("/home/global-helper/command",(HttpContext c,LocalSupervisionHost.GlobalCommand request)=>home.AgentAccess(c,registry=>home.GlobalHelperCommand(registry,request)));
        app.MapGet("/home/agents/catalog",(HttpContext c)=>home.AgentAccess(c,registry=>Results.Json(registry.Snapshot())));
        app.MapPost("/home/agents/save",(HttpContext c,AgentConnectionRegistry.SaveRequest request)=>home.AgentAccess(c,registry=>home.SaveAgent(registry,request)));
        app.MapPost("/home/agents/check",(HttpContext c,AgentConnectionRegistry.CheckRequest request)=>home.AgentAccess(c,registry=>home.CheckAgent(registry,request)));
        app.MapPost("/home/agents/cancel",(HttpContext c,AgentConnectionRegistry.StateRequest request)=>home.AgentAccess(c,registry=>home.StopAgent(registry,request,false)));
        app.MapPost("/home/agents/disconnect",(HttpContext c,AgentConnectionRegistry.StateRequest request)=>home.AgentAccess(c,registry=>home.StopAgent(registry,request,true)));
        app.MapPost("/home/agents/bind",(HttpContext c,AgentConnectionRegistry.BindRequest request)=>home.AgentAccess(c,registry=>home.BindAgent(registry,request)));
        app.MapPost("/home/agents/auth/begin",(HttpContext c,AgentConnectionRegistry.AuthRequest request)=>home.AgentAccess(c,registry=>Results.Json(registry.BeginAuth(request))));
        app.MapPost("/home/agents/auth/complete",(HttpContext c,AgentConnectionRegistry.AuthCompleteRequest request)=>home.CompleteAgentAuth(c,request));
        app.MapPost("/home/agents/auth/revoke",(HttpContext c,AgentConnectionRegistry.StateRequest request)=>home.AgentAccess(c,registry=>Results.Json(registry.RevokeAuth(request))));
        app.MapPost("/home/agents/scope/grant",(HttpContext c,AgentConnectionRegistry.ScopeRequest request)=>home.AgentAccess(c,registry=>home.GrantAgentScope(registry,request)));
        app.MapPost("/home/agents/scope/use",(HttpContext c,AgentConnectionRegistry.ScopeUse request)=>home.AgentAccess(c,registry=>home.UseAgentScope(registry,request)));
        app.MapPost("/home/agents/scope/revoke",(HttpContext c,AgentConnectionRegistry.ScopeRevoke request)=>home.AgentAccess(c,registry=>Results.Json(registry.RevokeScope(request))));
        app.MapPost("/home/agents/turn/run",(HttpContext c,AgentConnectionRegistry.ScopeUse request)=>home.RunAgentTurn(c,request));
        app.MapPost("/home/agents/turn/cancel",(HttpContext c,AgentConnectionRegistry.TurnCancel request)=>home.AgentAccess(c,registry=>Results.Json(registry.CancelTurn(request))));
        app.MapPost("/home/open",(HttpContext c,OpenRequest request)=>home.Access(c,()=>home.Open(request)));
        app.MapGet("/home/status",(HttpContext c,string id)=>home.Access(c,()=>home.ProjectStatus(id)));
        app.MapPost("/home/supervision/open",(HttpContext c,OpenRequest request)=>home.Access(c,()=>home.StartSupervision(request)));
        app.MapGet("/home/supervision/status",(HttpContext c,string id)=>home.Access(c,()=>home.SupervisionStatus(id)));
        app.MapPost("/home/projection/maintain",(HttpContext c,ProjectionMaintenanceRequest request)=>home.Access(c,()=>home.MaintainProjection(request)));
        app.MapPost("/home/supervision/review",(HttpContext c,WorkerReviewRequest request)=>home.Access(c,()=>home.WorkerReview(request)));
        app.MapPost("/home/supervision/command",(HttpContext c,LocalSupervisionHost.Command request)=>home.Access(c,()=>home.SupervisionCommand(request)));
        app.MapGet("/home/resources",(HttpContext c,string id)=>home.Access(c,()=>home.ResourceAccess(id,state=>state.LoadResources())));
        app.MapPost("/home/resources/import",(HttpContext c,ManagedResourceLedger.ImportRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ImportResource(request))));
        app.MapPost("/home/resources/layout",(HttpContext c,ManagedResourceLedger.LayoutRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ChangeResourceLayout(request))));
        app.MapPost("/home/resources/read",(HttpContext c,ManagedResourceLedger.ReadRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ReadResource(request))));
        app.MapPost("/home/participants/change",(HttpContext c,ParticipantChangeRequest request)=>home.Access(c,()=>home.ChangeParticipant(request)));
        app.MapGet("/home/participants",(HttpContext c,string id)=>home.Access(c,()=>home.slots.TryGetValue(id,out var slot)&&slot.State is { } state?Results.Json(state.Participants()):Results.NotFound()));
        app.MapGet("/home/settings",(HttpContext c,string id)=>home.Access(c,()=>home.slots.TryGetValue(id,out var slot)&&slot.State?.HomeSettings(slot.Project.ConfigurationPack) is { } settings?Results.Json(settings):Results.NotFound()));
        app.MapPost("/home/run",(HttpContext c,RunRequest request)=>home.Access(c,()=>home.RequestRun(request)));
        app.MapGet("/home/log",(HttpContext c,string job)=>home.Access(c,()=>home.jobs.TryGetValue(job,out var found)?Results.Json(found.Info(true)):Results.NotFound()));
        app.MapPost("/home/stage",(HttpContext c,StageRequest request)=>home.Access(c,()=>home.StageControl(request)));
        app.MapPost("/home/surface/resize",(HttpContext c,ResizeRequest request)=>home.Access(c,()=>home.ResizeSurface(request)));
        app.MapGet("/home/surface",(HttpContext c,string job,string epoch,string? cursor)=>home.Access(c,()=>home.RunOutput(job,epoch,cursor??"","surface")));
        app.MapGet("/home/audio",(HttpContext c,string job,string epoch,string? cursor)=>home.Access(c,()=>home.RunOutput(job,epoch,cursor??"","audio")));
        app.MapPost("/home/frame",(HttpContext c,FrameRequest request)=>home.Access(c,()=>home.FrameControl(request)));
        app.MapPost("/home/stop",(HttpContext c,StopRequest request)=>home.Access(c,()=>{if(request.Job is null||!home.jobs.TryGetValue(request.Job,out var job))return Results.NotFound();Stop(job);return Results.Ok();}));
        TargetCollaborationProbe.MapHomeRoutes(app,id=>home.slots.GetValueOrDefault(id)?.State);
        await using(app)
        {
            // Do not publish/open a URL until the loopback bind succeeds.
            await app.StartAsync();
            Console.WriteLine("HOME_READY "+JsonSerializer.Serialize(new{port,token=home.token}));
            if(launchProject is not null)
            {
                string url="http://127.0.0.1:"+port+"/#launch="+home.launchTicket;
                Console.WriteLine("HOME_LAUNCH "+JsonSerializer.Serialize(new{url,project=launchProject,expiresInSeconds=120}));
                if(openBrowser)
                {
                    try{using var opened=Process.Start(new ProcessStartInfo(url){UseShellExecute=true});}
                    catch(Exception error) when(error is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
                    {Console.WriteLine("HOME_BROWSER_OPEN_FAILED; use the local URL or manual token");}
                }
                Console.WriteLine("Close/checkpoint editor drafts before typing quit. No implicit Save.");
            }
            _=Task.Run(()=>home.OperatorLoop(app.Lifetime.StopApplication,launchProject is not null));
            await app.WaitForShutdownAsync();
        }
    }
    public async ValueTask DisposeAsync()
    {
        shutdown.Cancel();foreach(var job in jobs.Values)Stop(job);
        await Task.WhenAll(jobs.Values.Select(job=>job.Task));
        await Task.WhenAll(supervisors.Values.Select(host=>host.DisposeAsync().AsTask()));
        if(globalHelper is not null)await globalHelper.DisposeAsync();
        globalStore?.Dispose();
        if(agentConnections is not null)await agentConnections.DisposeAsync();
        foreach(var slot in slots.Values)slot.Dispose();
        foreach(var job in jobs.Values)job.Cancel.Dispose();
        shutdown.Dispose();
    }
}
