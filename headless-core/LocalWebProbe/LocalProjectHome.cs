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
using ActionUnits=Confectory.Headless.Legacy.ActionUnits;

// Explicit loopback operator catalog. A browser never supplies a path,
// source text, execution approval, or a project role.
internal sealed partial class LocalProjectHome : IAsyncDisposable
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Catalog([property:JsonRequired] Project[] Projects,LocalLanTransport.Settings? Lan=null,AgentConnectionRegistry.Settings? AgentConnections=null,string? GlobalHelpers=null,string? HomeCards=null,string? McpInstances=null,LocalMcpBridge.SavedClient[]? CodexClients=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Project([property:JsonRequired]string Id,[property:JsonRequired]string Label,
        [property:JsonRequired]string Root,[property:JsonRequired]string Store,string? ProjectFile=null,string? Approval=null,string? TemplateName=null,string? ConfigurationPack=null,LocalPack[]? LocalPacks=null,bool InteractiveStage=false,string? CollaborationOwnerHash=null,bool LanEnabled=false,bool LocalSupervision=false,bool ProjectionMaintenance=false,string? RuntimeExportRoot=null,bool FrameRuntime=false,bool DevelopmentFunctionBuild=false,bool ClosedDataOnly=false,string? ManagedPacks=null,bool ManagedAuthoring=false,SceneExperiment.Settings? Experiment=null,string? RuntimeCheckpointRoot=null,ReusablePack[]? ReusablePacks=null,string? SourceExportRoot=null,bool AllowWidgetPackApproval=false,string[]? WidgetPackCandidates=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LocalPack([property:JsonRequired]string Id,[property:JsonRequired]string Root,[property:JsonRequired]string PackFile,
        string? Entry=null,LocalDependency[]? Dependencies=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LocalDependency([property:JsonRequired]string Root,[property:JsonRequired]string PackFile);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReusablePack([property:JsonRequired]string Id,[property:JsonRequired]string Root,[property:JsonRequired]string Digest);
    sealed record PackPending(string Candidate,long Revision,string Approval);
    sealed record ExperimentReuse(ContextInvocation Basis,long Revision,string Target,string? SourceApproval,string Approval,
        ContextExperimentCase.Cache Cache);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record OpenRequest([property:JsonRequired]string Id,string[]? Packs=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LaunchRequest([property:JsonRequired]string Ticket);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record DirectoryRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,
        [property:JsonRequired]LocalCollaborationLedger.DisclosureGroup[] Groups);
    internal sealed record ParticipantChangeRequest([property:JsonRequired]string Id,[property:JsonRequired]string Participant,
        [property:JsonRequired]string Action,[property:JsonRequired]long ExpectedVersion);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record RunRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,
        [property:JsonRequired]string Target,[property:JsonRequired]bool Execute,ContextInvocation? Context=null,bool InteractiveStage=false,long? ResourceRevision=null,bool FunctionBuild=false,bool IncludeResources=false,ContextInvocation? CompareWith=null,SceneExperiment.Plan? Scene=null,bool SourcePackage=false,string? NodeTask=null,bool ModsEnabled=false,bool FixedApplication=false,bool PlayerWindow=false,PlanSelection? Plan=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StageRequest([property:JsonRequired]string Job,[property:JsonRequired]string Action,
        [property:JsonRequired]string Slot,[property:JsonRequired]int ExpectedSequence,string? Epoch=null,string? Value=null,string? OtherEpoch=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StopRequest([property:JsonRequired]string Job);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record FrameRequest([property:JsonRequired]string Job,[property:JsonRequired]string Operation,
        string? Epoch,[property:JsonRequired]int Sequence,[property:JsonRequired]int Ack);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SceneInputRequest([property:JsonRequired]string Job,[property:JsonRequired]string Epoch,
        [property:JsonRequired]int Sequence,[property:JsonRequired]int Ack,string? Key=null,OwnedFrameControl.Tap? Tap=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ViewPackRequest(string Id,[property:JsonRequired]long Revision,string? View,byte[]? Bytes,string? Digest);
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
        public string? DesktopOutput{get;set;}
        internal LocalMcpBridge? Profile{get;set;}
        bool LocalTemplate=>project is {TemplateName:not null,LocalSupervision:false,LanEnabled:false,Experiment:null};
        public bool OffersViewPacks=>LocalTemplate&&project.FrameRuntime;
        public bool Frames=>project.FrameRuntime&&(!OffersViewPacks||state?.ViewPacksSelected==true);
        public TargetCollaborationProbe? State=>state;
        public PackPending? PendingPack{get;set;}
        public PackPending? PendingReusable{get;set;}
        public PackPending? PendingManaged{get;set;}
        public ApprovedPackBuildCache.Request? BuildCache{get;set;}
        // Never share a fallback compiler inventory with a delegated request.
        public ApprovedPackBuildCache.Request? OwnerSessionUnits{get;set;}
        // A bounded, volatile working set per open project. No project or tool
        // data, input values, results or credentials. The dispatch descriptor
        // contains ABI metadata and exact public provider bindings only.
        readonly Dictionary<string,ActionUnits.Packet> units=new();
        public string ReadUnits(Job job,LocalMcpBridge.Invocation invocation,out bool verify,out string source)
        {
            lock(units){
                if(job.Snapshot is {} snapshot&&State?.ProviderUnits(invocation.Tool,invocation.Context,snapshot,
                    job.SourceApproval,Profile) is {} imported){
                    verify=true;source="registered-pack";return JsonSerializer.Serialize(imported);
                }
                var packet=units.GetValueOrDefault(invocation.UnitScope);
                source=packet==null?"none":"memory";
                if(packet==null&&invocation.ShelfKey is {} identity&&OwnerImage!=null&&
                    OwnerImage.ActionLookup(identity,out source) is {} candidates)
                    packet=new(candidates,null);
                if(packet?.Prepared==null&&source!="rejected"&&invocation.PublicKey is {} key&&OwnerImage!=null){
                    var shared=OwnerImage.PublicLookup(key,invocation.Tool,out var status);
                    // Never override a different private inventory. A corrupted
                    // shelf takes its normal cold, fully revalidated path.
                    if(shared!=null&&(packet==null||packet.Units.Select(u=>(u.Key,u.Hash))
                        .SequenceEqual(shared.Units.Select(u=>(u.Key,u.Hash))))){
                        packet=shared;
                        source=status;
                    }else if(packet==null)source=status;
                }
                if(source=="disk"&&packet is {Prepared:null}&&job.ValueProof is {} proof&&
                    job.Snapshot is {ValueDeclaration:{} current} snap&&
                    OverlayBuild.BindValue(proof,packet.Units,current,invocation.Context,snap,
                        job.Target,job.SourceApproval) is {} fresh)
                    packet=new(packet.Units,fresh,true);
                verify=packet?.Prepared!=null;
                return packet==null?ActionUnits.EmptyPacket:JsonSerializer.Serialize(packet);
            }
        }
        public void Promote(string scope,string identity)
        {
            // Prepared exists only for complete successful inventories.
            lock(units){
                if(units.GetValueOrDefault(scope) is {Prepared:not null} packet)
                    OwnerImage?.RememberAction(identity,packet.Units);
            }
        }
        public void RememberUnits(string scope,ActionUnits.Packet next)
        {
            lock(units){
                units.Remove(scope);
                if(units.Count>=8)units.Remove(units.Keys.First());
                units.Add(scope,next);
            }
        }
        public ExperimentReuse? ExperimentCache{get;set;}
        public SceneExperiment.Cache? SceneCache{get;set;}
        public OwnerBuildImage? OwnerImage{get;private set;}
        public SceneExperiment.Cache? Published;
        public (string Key,JsonNode Review)? Inspection;
        public string? SceneResourceDigest{get;set;}
        public int BuildCacheGenerations{get;set;}
        public bool ColdBuildAfterCacheFailure{get;set;}
        public bool SuspendOwnerUnits{get;set;}
        bool unlocked=project.CollaborationOwnerHash is null;
        public bool Unlocked{get{lock(gate)return unlocked;}}
        public void Unlock(string secret,string? widget=null,bool initialize=false)
        {
            lock(gate)
            {
                if(project.CollaborationOwnerHash is not { } expected||!Hex(secret)||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.ASCII.GetBytes(secret)),Convert.FromHexString(expected)))
                    throw new InvalidOperationException("Creator proof refused");
                // The private persistent enrollment is checked by OpenHome.
                // Do not expose a slot until both the proof and store agree.
                if(widget!=null&&(state!=null||unlocked||project.LanEnabled||!project.FrameRuntime||
                    project.TemplateName!=null||project.LocalSupervision||project.AllowWidgetPackApproval||
                    project.ClosedDataOnly))
                    throw new InvalidOperationException("Isolated widget project required");
                // An unused template has no enrollment to reopen. Defer creation
                // until the owner confirms the pack set in the project browser.
                if(widget==null&&OffersViewPacks&&!Exists(project.Store)&&state==null){
                    OwnerImage??=new OwnerBuildImage(secret,project.Id,project.Store,LocalTemplate?approval:null);
                    unlocked=true;return;
                }
                var opened=OpenCore(widget==null?null:initialize);
                if(widget!=null)opened.OwnerWidget(widget,initialize);
                OwnerImage??=new OwnerBuildImage(secret,project.Id,project.Store,LocalTemplate?approval:null);
                unlocked=true;
            }
        }
        public TargetCollaborationProbe Open(bool requireNew=false,string[]? packs=null)
        {
            lock(gate)
            {
                if(!unlocked)throw new InvalidOperationException("Creator proof required");
                if(requireNew&&(project.TemplateName is null||state is not null||Exists(project.Store)))
                    throw new InvalidOperationException("New template required");
                if(packs!=null&&(!OffersViewPacks||!requireNew))
                    throw new InvalidOperationException("Only new project slots can select packs");
                return OpenCore(packs:packs);
            }
        }
        TargetCollaborationProbe OpenCore(bool? expectedNew=null,string[]? packs=null)
        {
                if(state is not null)return state;
                bool create=!Exists(project.Store);
                if(expectedNew.HasValue&&expectedNew.Value!=create)
                    throw new InvalidOperationException("Wrong template store mode");
                var template=LocalTemplate?new ProjectViewPacks.Template(project.TemplateName!,OffersViewPacks):null;
                var alternate=packs==null?null:ProjectViewPacks.Approval(template!.Name,packs);
                byte[]? baseline=null;
                if(create)
                {
                    if(project.TemplateName is { } name)LocalProjectInitialization.Create(project.Root,name,packs:packs);
                    string file=project.ProjectFile??Path.Combine(project.Root,ReconstructionInputs.ProjectFile);
                    baseline=TargetProjectBaseline.Import(project.Root,file,project.Store,approved:true,approval:alternate??approval,authored:!project.ClosedDataOnly,
                        objectSchema:project.ClosedDataOnly?ObjectCreationSpec.DataScope:ObjectCreationSpec.MultiScope,managedPacks:project.ManagedPacks,managedAuthoring:project.ManagedAuthoring);
                    if(project.CollaborationOwnerHash is { } creator)baseline=TargetProjectBaseline.EnrollCreator(baseline,creator,project.ClosedDataOnly);
                }
                state=TargetCollaborationProbe.OpenHome(project.Store,create,baseline,approval,project.CollaborationOwnerHash,closedDataOnly:project.ClosedDataOnly,expectedManagedPacks:project.ManagedPacks,expectedManagedAuthoring:project.ManagedAuthoring,packTemplate:template);
                state.SetPackPolicy(project.AllowWidgetPackApproval?(project.WidgetPackCandidates??[project.ConfigurationPack!]):[],project.LocalPacks?.Length>0?project.ConfigurationPack:null);
                if(project.ProjectionMaintenance)state.EnableLocalProjectionMaintenance();
                return state;
        }
        public void Dispose(){lock(gate){state?.Dispose();state=null;}}
    }
    sealed class Job(string id,Slot slot,long revision,string target,bool execute,long sequence,ContextInvocation? context,bool stage,long? resourceRevision,bool frame,bool functionBuild,bool includeResources,ContextInvocation? compareWith,SceneExperiment.Plan? scene,bool sourcePackage,bool modsEnabled)
    {
        public readonly object Gate=new();
        public string Id=>id;
        public Slot Slot=>slot;
        public long Revision=>revision;
        public string Target=>target;
        public bool Execute=>execute;
        public ContextInvocation? Context=>context;
        public object? FunctionResult;
        public PlanSelection? Plan{get;init;}
        public bool OwnerDesk{get;init;}
        // Returned once to the originating request. Only the separate operator
        // process receives the verifier. Neither is a job/status capability.
        public string? ReceiptHash{get;init;}
        public string? Preferences{get;init;}
        public string? PairedWindow{get;init;}
        public string UnitSource="none";
        public OwnerBuildImage.ValueProof? ValueProof;
        public LocalMcpBridge.Invocation? Invocation{get;init;}
        public JsonElement? ReturnValue;
        public ContextInvocation? CompareWith=>compareWith;
        public SceneExperiment.Plan? Scene=>scene;
        public bool Stage=>stage;
        public bool Frame=>frame;
        public bool FunctionBuild=>functionBuild;
        public bool ModsEnabled=>modsEnabled;
        public bool FixedApplication {get;init;}
        public WorkerNodeCheck? NodeCheck {get;init;}
        public object? NodeEvidence;
        public object? Proof(WorkerNodeCheck check)
        {
            lock(Gate)return State=="completed"&&NodeCheck==check?NodeEvidence:null;
        }
        public bool PlayerWindow {get;init;}
        public OwnedFrameControl? PlayerLease;
        public OverlayBuild.PlayEnd? PlayEnd;
        public long? EndMessageMs,RunnerExitMs,StopAtMs;
        public string? Launch;
        public readonly TaskCompletionSource<bool> LaunchReady=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public OwnedFrameControl? FrameOwner;
        public long LogVersion;
        public long? ResourceRevision=>resourceRevision;
        public bool IncludeResources=>includeResources;
        public bool Export=>resourceRevision is not null&&!includeResources;
        public bool SourcePackage=>sourcePackage;
        public string? PairedOutput{get;init;}
        public string? ExportPath=>Export?Path.Combine((SourcePackage?slot.Project.SourceExportRoot:PairedOutput??slot.Project.RuntimeExportRoot)!, (Plan?.OutputName??slot.Project.Id)+"-"+Id):null;
        public StreamWriter? StageInput;
        public JsonElement? RuntimeState;
        public int RuntimeSequence;
        public int? RuntimePending;
        public bool RuntimeFinishing;
        public long Sequence=>sequence;
        public string State="preparing",Message="Preparing exact confirmed snapshot",Output="";
        public string? Approval,SourceApproval;
        public ContextExperimentCase.Cache? ExperimentCache;
        public SceneExperiment.Cache? SceneCache;
        public SceneExperiment.Cache? Published;
        public string? BuildBasis;
        public readonly Stopwatch Elapsed=Stopwatch.StartNew();
        public long CaptureMs,InspectionMs,ApprovedMs;
        public string Timing="";
        public long PreparedMs;
        public long? ReadyAtMs,FirstVideoAckMs;
        public OverlayBuild.BuildCost? Cost;
        object? Diagnostics()=>BuildBasis==null||Export&&Cost==null?null:new {
            captureMs=CaptureMs,inspectionMs=InspectionMs,preparedMs=PreparedMs,approvedMs=ApprovedMs,
            readyAtMs=ReadyAtMs,firstVideoAckMs=FirstVideoAckMs,cost=Cost
        };
        public string? CheckpointIdentity,CheckpointBinding;
        public TargetCollaborationProbe.HomeSnapshot? Snapshot;
        public readonly CancellationTokenSource Cancel=new();
        public Task Task=Task.CompletedTask;
        public bool Terminal{get{lock(Gate)return State is "completed" or "failed" or "cancelled";}}
        public object Info(bool includeOutput=false){lock(Gate)return new {id,project=slot.Project.Id,revision,target,execute,helperAction=Invocation is not null,plan=Plan,packageName=Plan!=null&&Export&&State=="completed"?Path.GetFileName(ExportPath):null,functionBuild,modsEnabled,fixedApplication=FixedApplication,nodeTask=NodeCheck?.Task,kind=NodeCheck is not null?"node-check":SourcePackage?"source-export":Export?"export":stage?"stage":frame?"frame":compareWith is not null?"experiment":context is null?"build":"context",resourceRevision,includeResources=IncludeResources,playerWindow=PlayerWindow,gameKeys=frame&&!PlayerWindow&&Scene is null?Snapshot?.InputKeys:null,gameLayouts=frame&&!PlayerWindow&&Scene is null?Snapshot?.Inputs?.Layouts:null,sceneExperiment=Scene is not null,sceneKeys=Scene is null?null:slot.Project.Experiment?.Keys,function=context?.Function,state=State,diagnostics=Diagnostics(),message=Message+Timing,functionResult=includeOutput&&State=="completed"?FunctionResult:null,output=includeOutput?Output:null,logVersion=LogVersion,runtime=RuntimeState,runtimePending=RuntimePending is not null,frame=FrameOwner?.Status()};}
    }
    readonly Dictionary<string,Slot> slots;
    readonly LocalLanTransport.Settings? lanSettings;
    LocalLanTransport? participantTransport;
    object? ShareEndpoint(Slot slot)=>slot.Project.LanEnabled&&participantTransport is { } transport
        ? new{origin="https://"+transport.Address+":"+transport.Port,pin=transport.Pin,local=IPAddress.IsLoopback(transport.Address)} : null;
    readonly AgentConnectionRegistry? agentConnections;
    readonly LocalMcpBridge? mcp;
    readonly string? globalHelperRoot;
    readonly string? homeCardsRoot;
    readonly object homeCardsGate=new();
    HomeCardLedger? homeCards;
    GlobalHelperStore? globalStore;
    LocalSupervisionHost? globalHelper;
    (string Id,long Version)? globalProfile;
    readonly Dictionary<string,LocalSupervisionHost> supervisors=new(StringComparer.Ordinal);
    readonly object supervisionGate=new();
    readonly ConcurrentDictionary<string,Job> jobs=new(StringComparer.Ordinal);
    readonly object jobGate=new();
    long nextSequence;
    readonly string catalogKey;
    string token=RandomId();
    string? ownerWindow;
    // The local owner's launcher supplies a one-use ticket through the
    // private operator pipe only after creator enrollment has been verified.
    // Never mint one at a browser, participant or MCP endpoint.
    void PairOwner(string id,string? ticket,bool deploy=false)
    {
        if(slots.Count!=1 || !slots.TryGetValue(id,out var slot) ||
            lanSettings is not null && (!slot.Project.LanEnabled||participantTransport==null) ||
            !slot.Unlocked || slot.Project.CollaborationOwnerHash is null || slot.State is null && (!slot.OffersViewPacks||Exists(slot.Project.Store)) ||
            (ticket is not null&&!Regex.IsMatch(ticket,@"\A[a-f0-9]{48}\z")))
        { Console.WriteLine("HOME_PAIR_REFUSED");return; }
        lock(launchGate)
        {
            slot.DesktopOutput=null;
            if(deploy&&ticket!=null&&slot.OffersViewPacks&&slot.Project.RuntimeExportRoot==null&&
               Path.GetDirectoryName(slot.Project.Store) is {} parent&&Path.GetDirectoryName(slot.Project.Root)==parent){
                var output=Path.Combine(parent,"Build");
                if(Directory.Exists(output)&&new DirectoryInfo(output).LinkTarget==null&&
                   !Within(output,slot.Project.Root)&&!Within(output,slot.Project.Store))slot.DesktopOutput=output;
            }
            token=RandomId(); ownerWindow=RandomId();
            launchProject=id;launchTicket=ticket;launchExpiry=DateTimeOffset.UtcNow.AddMinutes(2);
        }
        foreach(var j in jobs.Values)
            lock(j.Gate)if(j.State is "preparing" or "awaiting-approval")Stop(j);
        if(ticket is not null)Console.WriteLine("HOME_PAIR_READY");
    }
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
            if(ownerWindow is not null)return Results.Json(new{token,project,ownerWindow});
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
            string? sourceExportRoot=null;
            if(entry.SourceExportRoot is { } sourceOutput)
            {
                if(entry.CollaborationOwnerHash is not null||entry.ClosedDataOnly||!Path.IsPathFullyQualified(sourceOutput))
                    throw new InvalidDataException("Explicit independent local-owner source package root required");
                sourceExportRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceOutput));
                if(!Directory.Exists(sourceExportRoot)||new DirectoryInfo(sourceExportRoot).LinkTarget is not null||
                    locations.Any(other=>Within(sourceExportRoot,other)||Within(other,sourceExportRoot)))
                    throw new InvalidDataException("Source package root must be existing and disjoint");
                locations.Add(sourceExportRoot);
            }
            string? checkpointRoot=null;
            if(entry.RuntimeCheckpointRoot is { } runtimeStorage)
            {
                if(entry.CollaborationOwnerHash is not null||entry.ClosedDataOnly||entry.TemplateName is not null)
                    throw new InvalidDataException("Explicit existing local-owner runtime checkpoint storage required");
                checkpointRoot=RuntimeCheckpointLaunch.RequireRoot(runtimeStorage);
                if(locations.Any(other=>Within(checkpointRoot,other)||Within(other,checkpointRoot)))
                    throw new InvalidDataException("Runtime checkpoint storage must be disjoint from project, editor and export");
                locations.Add(checkpointRoot);
            }
            if(entry.ClosedDataOnly&&(entry.TemplateName is not null||entry.ConfigurationPack is not null||entry.LocalPacks is {Length:>0}||entry.ReusablePacks is {Length:>0}||
                entry.InteractiveStage||entry.FrameRuntime||entry.DevelopmentFunctionBuild||entry.ProjectionMaintenance||entry.LocalSupervision))
                throw new InvalidDataException("Closed data-only Home requires an explicitly approved existing literal-only project without source or pack mutation capabilities");
            if(entry.Experiment is { } experiment)
            {
                if(!entry.FrameRuntime||entry.CollaborationOwnerHash is not null||entry.ClosedDataOnly)
                    throw new InvalidDataException("Scene experiments require explicit local-owner FrameRuntime");
                SceneExperiment.ValidateSettings(experiment);
            }
            if(entry.ManagedAuthoring&&entry.ManagedPacks is null||entry.ManagedPacks is not null&&(entry.TemplateName is not null||entry.ClosedDataOnly))
                throw new InvalidDataException("Managed packs require explicit existing authored project approval");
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
            if(entry.WidgetPackCandidates is {} offered&&(!entry.AllowWidgetPackApproval||entry.ConfigurationPack!=null||
                offered.Length is <1 or >8||offered.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=offered.Length||
                offered.Any(n=>n is not {Length:>0 and <=160}||!Regex.IsMatch(n,@"\A[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*\z",RegexOptions.CultureInvariant))))
                throw new InvalidDataException("Distinct captured Widget pack namespaces required");
            if(entry.AllowWidgetPackApproval&&(entry.ConfigurationPack==null&&entry.WidgetPackCandidates==null||entry.CollaborationOwnerHash==null||
                entry.ClosedDataOnly||entry.LocalPacks is {Length:>0}))throw new InvalidDataException("Owner and captured Widget candidates required");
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
            var reusablePacks=new List<ReusablePack>();
            if(entry.ReusablePacks is { } reusable)
            {
                if(reusable.Length>8||entry.CollaborationOwnerHash is not null||entry.ClosedDataOnly)
                    throw new InvalidDataException("Bounded local owner reusable package candidates required");
                var ids=new HashSet<string>(StringComparer.Ordinal);
                foreach(var pack in reusable)
                {
                    if(pack.Id is null||!Regex.IsMatch(pack.Id,@"\A[a-z][a-z0-9-]{0,31}\z",RegexOptions.CultureInvariant)||!ids.Add(pack.Id)||
                        pack.Root is null||!Path.IsPathFullyQualified(pack.Root)||!Hex(pack.Digest))
                        throw new InvalidDataException("Exact host-selected reusable package root and receipt digest required");
                    string packRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(pack.Root));
                    if(locations.Any(other=>Within(packRoot,other)||Within(other,packRoot)))
                        throw new InvalidDataException("Reusable package root must be disjoint");
                    locations.Add(packRoot);reusablePacks.Add(pack with{Root=packRoot});
                }
            }
            slots.Add(entry.Id,new(entry with {Root=root,Store=store,ProjectFile=projectFile,LocalPacks=localPacks.ToArray(),ReusablePacks=reusablePacks.ToArray(),RuntimeExportRoot=exportRoot,SourceExportRoot=sourceExportRoot,RuntimeCheckpointRoot=checkpointRoot},approval));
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
        if(catalog.HomeCards is { } cards)
        {
            if(!Path.IsPathFullyQualified(cards))throw new InvalidDataException("Absolute private Home card store required");
            homeCardsRoot=Path.TrimEndingDirectorySeparator(Path.GetFullPath(cards));
            var otherLocations=locations.Concat(catalog.AgentConnections is null?[]:[Path.GetFullPath(catalog.AgentConnections.Store)])
                .Concat(globalHelperRoot is null?[]:[globalHelperRoot]);
            if(otherLocations.Any(other=>Within(homeCardsRoot,other)||Within(other,homeCardsRoot))||
                Within(homeCardsRoot,Path.GetFullPath(config))||
                (catalog.AgentConnections?.Installations??[]).Any(i=>Within(homeCardsRoot,Path.GetFullPath(i.Executable))))
                throw new InvalidDataException("Home card store must be disjoint from project, provider and catalog paths");
        }
        if(catalog.CodexClients is {Length:>16}||catalog.CodexClients is not null&&catalog.McpInstances is null)
            throw new InvalidDataException("Dedicated Codex clients require private discovery");
        if(catalog.McpInstances is { } instances)
        {
            if(!Path.IsPathFullyQualified(instances))throw new InvalidDataException("Absolute private MCP discovery directory required");
            string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(instances));
            var other=locations.Concat(catalog.AgentConnections is null?[]:[Path.GetFullPath(catalog.AgentConnections.Store)])
                .Concat(globalHelperRoot is null?[]:[globalHelperRoot]).Concat(homeCardsRoot is null?[]:[homeCardsRoot]);
            if(other.Any(path=>Within(root,path)||Within(path,root))||Within(root,Path.GetFullPath(config))||
                (catalog.AgentConnections?.Installations??[]).Any(i=>Within(root,Path.GetFullPath(i.Executable))))
                throw new InvalidDataException("MCP discovery must be independent of project, profile and catalog data");
            var clients=catalog.CodexClients??[];
            foreach(var item in clients)
            {
                item.Validate();
                if(!slots.TryGetValue(item.Project,out var slot)||!slot.Project.LocalSupervision||
                    clients.Count(x=>x.Project==item.Project&&x.Helper==item.Helper)!=1||
                    other.Append(root).Append(Path.GetFullPath(config)).Any(p=>Within(p,item.Installation.Executable)||
                        Within(p,item.ManagedHome)||Within(item.ManagedHome,p)))
                    throw new InvalidDataException("Dedicated client requires unique Helper and independent private profile");
            }
            var exclusions=other.Append(root).Append(Path.GetFullPath(config)).ToArray();
            mcp=new LocalMcpBridge(root,clients,path=>!exclusions.Any(existing=>Within(existing,path)||Within(path,existing)));
            foreach(var slot in slots.Values.Where(s=>s.Project.LocalSupervision&&!s.Project.LanEnabled))slot.Profile=mcp;
        }
        catalogKey=JsonData.Digest(slots.Values.OrderBy(slot=>slot.Project.Id,StringComparer.Ordinal).Select(slot=>new{slot.Project.Id,slot.Project.Store}).ToArray());
    }

    bool Authorized(HttpContext context)
    {
        lock(launchGate)
        {
            if(ownerWindow is not null &&
                (context.Request.Headers["Sec-Fetch-Site"].ToString()!="same-origin" ||
                 !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(context.Request.Headers["X-Confectory-Window"].ToString()),Encoding.UTF8.GetBytes(ownerWindow))))return false;
            return CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(context.Request.Headers.Authorization.ToString()),Encoding.UTF8.GetBytes("Bearer "+token));
        }
    }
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
                return globalProfile==(request.Id,request.Version)?Results.Json(globalHelper.Info(profile:globalProfile)):Results.Conflict(new{error="Close the global session before changing Agent"});
            globalHelper?.DisposeAsync().AsTask().GetAwaiter().GetResult();globalHelper=null;
            globalStore??=new GlobalHelperStore(globalHelperRoot);globalStore.Verify();
            LocalSupervisionSidecar.PrepareGlobalData(globalHelperRoot);
            globalHelper=new LocalSupervisionHost(globalHelperRoot,null);globalProfile=(request.Id,request.Version);
            return Results.Json(globalHelper.Info(profile:globalProfile));
        }
    }
    IResult GlobalHelperStatus()
    {
        lock(supervisionGate)
        {
            if(globalHelperRoot is null)return Results.NotFound();
            return Results.Json(globalHelper?.Info(profile:globalProfile)??new{state="closed"});
        }
    }
    IResult GlobalHelperCommand(AgentConnectionRegistry registry,LocalSupervisionHost.GlobalCommand request)
    {
        lock(supervisionGate)
        {
            if(globalHelper is null||globalStore is null||globalProfile is not { } profile)return Results.NotFound();
            globalStore.Verify();
            if(request.Action=="send"&&(request.Profile!=profile.Id||request.Version!=profile.Version))
                return Results.Conflict(new{error="Global Agent selection changed; refresh the session"});
            if((request.Action is "send" or "prepare" or "approve")&&!registry.PermitGlobalMock(profile.Id,profile.Version))
                return Results.Conflict(new{error="Global local Agent readiness expired; close and check the profile"});
            return globalHelper.SendGlobal(request);
        }
    }
    HomeCardLedger? Cards(bool create)
    {
        if(homeCardsRoot is null)throw new InvalidOperationException("Host Home cards not configured");
        if(homeCards is null)
        {
            bool exists=Exists(homeCardsRoot);
            if(!exists&&!create)return null;
            homeCards=new HomeCardLedger(homeCardsRoot,!exists,catalogKey,slots.Keys);
        }
        return homeCards;
    }
    IResult ReadCards()
    {
        lock(homeCardsGate)
        {
            var visible=slots.Values.Where(slot=>slot.Unlocked).Select(slot=>slot.Project.Id).ToArray();
            return Results.Json(Cards(false)?.Load(visible)??HomeCardLedger.Empty(visible));
        }
    }
    IResult EditCard(HomeCardLedger.EditRequest request)
    {
        lock(homeCardsGate)
        {
            if(request.Id is null||!slots.TryGetValue(request.Id,out var slot))return Results.NotFound();
            if(!slot.Unlocked)return Results.StatusCode(403);
            if(!HomeCardLedger.ValidRequest(request)||request.Value.Omitted&&slot.Project.TemplateName is not null&&!Exists(slot.Project.Store))return Results.BadRequest();
            var cards=Cards(false);
            if(cards is null&&!HomeCardLedger.InitialRequest(request))throw new InvalidOperationException("No current Home card change");
            return Results.Json((cards??Cards(true)!).Edit(request));
        }
    }
    IResult MoveFavorite(HomeCardLedger.MoveRequest request)
    {
        lock(homeCardsGate)
        {
            if(!slots.TryGetValue(request.Source??"",out var source)||!slots.TryGetValue(request.Target??"",out var target))return Results.NotFound();
            if(!source.Unlocked||!target.Unlocked)return Results.StatusCode(403);
            if(Cards(false) is not { } cards)return Results.Conflict();
            return Results.Json(cards.Move(request,slots.Values.Where(slot=>slot.Unlocked).Select(slot=>slot.Project.Id)));
        }
    }
    IResult RevealFolder(OpenRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot))return Results.NotFound();
        if(!slot.Unlocked)return Results.StatusCode(403);
        // Only the owner-selected source root, never a path or command from
        // the browser. Refuse missing or linked components and network paths.
        string path=slot.Project.Root;
        if(OperatingSystem.IsWindows()&&(path.StartsWith(@"\",StringComparison.Ordinal)||Path.GetPathRoot(path) is not {Length:3}))return Results.Conflict();
        for(DirectoryInfo? directory=new(path);directory is not null;directory=directory.Parent)
            if(!directory.Exists||directory.LinkTarget is not null||directory.Attributes.HasFlag(FileAttributes.ReparsePoint))return Results.Conflict();
        string executable;
        if(OperatingSystem.IsWindows())executable=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        else if(OperatingSystem.IsLinux()&&(!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY"))||!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"))))
            executable="/usr/bin/xdg-open";
        else return Results.Conflict(new{error="Host desktop unavailable"});
        if(!File.Exists(executable))return Results.Conflict(new{error="Host folder viewer unavailable"});
        var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true};start.ArgumentList.Add(path);
        try{using var launched=Process.Start(start);if(launched is null)return Results.Conflict(new{error="Host folder viewer unavailable"});}
        catch(System.ComponentModel.Win32Exception){return Results.Conflict(new{error="Host folder viewer unavailable"});}
        return Results.Json(new{requested=true});
    }
    IResult ResourceAccess(string id,Func<TargetCollaborationProbe,object> operation)
    {
        if(id is null||!slots.TryGetValue(id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(!slot.Unlocked)return Results.StatusCode(403);
        return Results.Json(operation(state));
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ViewerInvite([property:JsonRequired]string Id,string? Label=null,string? Withdraw=null,string? Room=null,string? Version=null,bool Shared=false);
    IResult ViewerInvitation(HttpContext context,ViewerInvite request)
    {
        // Only an unlocked, paired, loopback owner. The browser cannot supply
        // a role, expiry, token, certificate or arbitrary network endpoint.
        lock(launchGate)
        {
            if(ownerWindow==null||LocalLanTransport.IsPeer(context)||!Authorized(context)||request.Id==null||
               request.Id!=launchProject||!slots.TryGetValue(request.Id,out var slot)||!slot.Unlocked||
               slot.State is not {LanAvailable:true} state||context.Request.Headers.Origin.ToString()!="http://"+context.Request.Host)
                return Results.StatusCode(403);
            if(request.Version is not {Length:48})return Results.BadRequest();
            if(request.Shared&&(request.Label==null||request.Room!=null||request.Withdraw!=null||
                !slot.Project.LanEnabled||participantTransport==null||
                DateTime.UtcNow>=participantTransport.Certificate.NotAfter.ToUniversalTime()))return Results.StatusCode(403);
            if(request.Room!=null&&request is not {Room:"open" or "close",Label:null,Withdraw:null})return Results.BadRequest();
            try{
                if(request.Room!=null)return Results.Json(state.Room(request.Room,request.Version));
                if(request is {Label:{ } label,Withdraw:null})return Results.Json(state.Invite(label,"viewer",null,request.Version,request.Shared?participantTransport!.Pin:"local"));
            }catch(InvalidOperationException){return Results.Conflict(new{error="현재 방 상태와 초대 조건을 확인하세요."});}
            if(request is {Label:null,Withdraw:{Length:<=61} pending})
                return state.WithdrawViewer(pending)?Results.NoContent():Results.Conflict(new{error="이미 수락되었거나 만료된 초대입니다. 참여자 목록을 확인하세요."});
            return Results.BadRequest();
        }
    }
    IResult ChangeParticipant(ParticipantChangeRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(!slot.Unlocked||!state.LanAvailable)return Results.StatusCode(403);
        if(string.IsNullOrEmpty(request.Participant)||request.Participant.Length>61||request.ExpectedVersion<=0)return Results.BadRequest();
        return Results.Json(state.ChangeParticipant(request.Participant,request.Action,request.ExpectedVersion));
    }
    IResult Open(OpenRequest request,bool requireNew=false)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot))return Results.NotFound();
        if(!slot.Unlocked)return Results.StatusCode(403);
        var state=slot.Open(requireNew,request.Packs);
        state.ConfigurePlatform(new(slot.Project.Id,slot.Project.RuntimeExportRoot!=null||slot.DesktopOutput!=null,slot.Frames,slot.Project.DevelopmentFunctionBuild,ownerWindow!=null));
        return Results.Json(new{id=slot.Project.Id,token=state.Tokens["writerA"],info=state.HomeInfo(),interactiveStage=slot.Project.InteractiveStage,participantsAvailable=state.LanAvailable,shareEndpoint=ownerWindow!=null?ShareEndpoint(slot):null,localSupervision=slot.Project.LocalSupervision,mcpAvailable=mcp is not null&&state.McpAvailable,includeResourcesAvailable=slot.Project.CollaborationOwnerHash is null,runtimeExportAvailable=slot.Project.RuntimeExportRoot is not null,sourceExportAvailable=slot.Project.SourceExportRoot is not null,sceneExperimentAvailable=slot.Project.Experiment is not null,developmentFunctionBuild=slot.Project.DevelopmentFunctionBuild&&!slot.Frames,playerAvailable=slot.Frames&&state.PlayerAvailable,frameRuntime=slot.Frames,frameTarget=OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":null});
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record McpGrantRequest([property:JsonRequired]string Id,[property:JsonRequired]bool ReadOnly,bool ShareStatus=false,bool AllowActions=false,int Minutes=15,TargetCollaborationProbe.ContextChoice? Context=null,TargetCollaborationProbe.ContextChoice[]? Additional=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ActionDecision([property:JsonRequired]string Id,[property:JsonRequired]string RequestId,[property:JsonRequired]bool Accept);
    IResult UseChannel(LocalMcpBridge.ChannelRequest request)
    {
        if(mcp is null||request.Id is null||request.Actor is not {Length:>0 and <=64}||
            !slots.TryGetValue(request.Id,out var slot)||!slot.Unlocked||!slot.Project.LocalSupervision||
            slot.State is not {McpAvailable:true} state)return Results.NotFound();
        LocalSupervisionHost? host;
        lock(supervisionGate)host=supervisors.GetValueOrDefault(request.Id);
        if(host is null)return Results.NotFound();
        string? Profile()=>agentConnections is null?"local":agentConnections.ToolProfile(request.Id);
        var profile=Profile();
        bool Permitted()=>slot.Unlocked&&state.McpAvailable&&ReferenceEquals(slot.State,state)&&
            host.HasChat(request.Actor)&&profile!=null&&profile==Profile();
        string owner=JsonData.Digest(new{request.Id,request.Actor,profile,slot.Project.Root,slot.Project.Store,slot.Project.CollaborationOwnerHash});
        return mcp.UseChannel(request,slot.Project.Label,state,host.ChatInstance,Permitted,owner,key=>host.WorkerNotices(state,request.Actor,key),host,
            ()=>Permitted()&&(agentConnections is null||agentConnections.PermitMock(request.Id)));
    }
    IResult UseChatEditor(LocalMcpBridge.ChatRequest request)
    {
        if(mcp is null||request.Id is null||request.Actor is not {Length:>0 and <=64}||
            !slots.TryGetValue(request.Id,out var slot)||!slot.Unlocked||!slot.Project.LocalSupervision||
            slot.State is not {McpAvailable:true})return Results.NotFound();
        LocalSupervisionHost? host;
        lock(supervisionGate)host=supervisors.GetValueOrDefault(request.Id);
        if(host is null)return Results.NotFound();
        string actor=request.Actor,project=request.Id;
        string? Profile()=>agentConnections is null?"local":agentConnections.ToolProfile(project);
        var profile=Profile();
        bool Permitted()=>slot.Unlocked&&host.HasChat(actor)&&profile!=null&&profile==Profile();
        var owner=JsonData.Digest(new{project,actor,profile,slot.Project.Store,slot.Project.CollaborationOwnerHash});
        return mcp.ChatEditor(request,host.ChatInstance,owner,Permitted,slot.Promote,invocation=>
            RequestRun(new(project,invocation.Tool.Revision,invocation.Tool.Target,true,invocation.Context),invocation));
    }
    IResult UseEditor(LocalMcpBridge.ViewRequest request)
    {
        if(mcp is null||request.Id is null||!slots.TryGetValue(request.Id,out var slot)||
            !slot.Unlocked||slot.State is not {McpAvailable:true})return Results.NotFound();
        return mcp.UseEditor(request,invocation=>
            RequestRun(new(request.Id,invocation.Tool.Revision,invocation.Tool.Target,true,invocation.Context),invocation));
    }
    IResult DecideAction(ActionDecision request)
    {
        if(mcp is null||request.Id is null||request.RequestId is null||!slots.TryGetValue(request.Id,out var slot)||
            !slot.Unlocked||slot.State is not {McpAvailable:true})return Results.NotFound();
        return mcp.Decide(request.Id,request.RequestId,request.Accept,invocation=>
            RequestRun(new(request.Id,invocation.Tool.Revision,invocation.Tool.Target,true,invocation.Context),invocation));
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record McpRejectRequest([property:JsonRequired]string Id,[property:JsonRequired]string Task);
    IResult McpAccess(HttpContext context,string id,Func<LocalMcpBridge,Slot,TargetCollaborationProbe,object> action)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(mcp is null||id is null||!slots.TryGetValue(id,out var slot)||!slot.Unlocked||slot.State is not {McpAvailable:true} state)return Results.NotFound();
        try{return Results.Json(action(mcp,slot,state));}
        catch(Exception error) when(error is InvalidOperationException or ArgumentException or IOException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current local MCP scope or confirmed proposal unavailable"});}
    }
    IResult StartSupervision(OpenRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state||!slot.Project.LocalSupervision)
            return Results.NotFound();
        lock(supervisionGate)
        {
            if(supervisors.TryGetValue(request.Id,out var previous))
            {
                if(!previous.Terminal)return SupervisionStatus(request.Id);
                previous.DisposeAsync().AsTask().GetAwaiter().GetResult();supervisors.Remove(request.Id);
            }
            bool chatFixture=agentConnections?.PermitChatFixture(request.Id)==true;
            if(agentConnections is not null&&!agentConnections.PermitMock(request.Id)&&!chatFixture)return Results.Conflict(new{error="Explicit current checked local fixture profile binding required; live providers remain disabled"});
            if(supervisors.Values.Count(host=>!host.Terminal)>=4)return Results.Conflict(new{error="Local supervision capacity"});
            var basis=state.PrepareSupervision(slot.Project.Store);
            var host=new LocalSupervisionHost(basis.Store,basis.Project,chatFixture);
            host.PermitSharedChat=()=>agentConnections==null||agentConnections.PermitMock(request.Id);
            state.SharedHost=host;
            supervisors.Add(request.Id,host);return SupervisionStatus(request.Id);
        }
    }
    IResult SupervisionStatus(string id)
    {
        lock(supervisionGate)return supervisors.TryGetValue(id,out var host)?Results.Json(host.Info(slots.GetValueOrDefault(id)?.State,
            chatReady:agentConnections?.PermitChatFixture(id)==true,chatTurn:agentConnections?.ChatStatus(id))):Results.NotFound();
    }
    Task<IResult> Dispatch(HttpContext context,LocalSupervisionHost.Command request)
    {
        if(!Authorized(context))return Task.FromResult(Results.Unauthorized());
        lock(supervisionGate)
        {
            if(request.Action=="talk"&&request.Id is not null&&agentConnections?.PermitChatFixture(request.Id)==true&&
                slots.TryGetValue(request.Id,out var slot)&&slot.Unlocked&&slot.State is not null&&slot.Project.LocalSupervision&&
                supervisors.TryGetValue(request.Id,out var host))
                return agentConnections.Chat(host,request,context.RequestAborted);
            return Task.FromResult(Access(context,()=>SupervisionCommand(request)));
        }
    }
    IResult SupervisionCommand(LocalSupervisionHost.Command request)
    {
        lock(supervisionGate)
        {
            if(request.Id is null||!supervisors.TryGetValue(request.Id,out var host)||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
            // The deterministic +1 source recipe is a native acceptance fixture.
            // A placed cell can still be assigned and its real result reviewed.
            if(request.Action=="node-work"&&Environment.GetEnvironmentVariable("CONFECTORY_TEST_LITERAL_WORKER")!="1")
                return Results.NotFound();
            // A running sidecar outlives its connection receipt. Recheck at
            // dispatch while still allowing inspection, cancellation and close.
            if(request.Action is "talk" or "start" or "node-work"&&agentConnections is not null&&!agentConnections.PermitMock(request.Id))
                return Results.Conflict(new{error="프로젝트 Agent 연결이 만료되었습니다. 세션을 닫고 연결을 다시 확인하세요."});
            if(request.Team=="chief"&&request.Action is "detach" or "handoff"&&mcp?.ActiveHelper(request.Id)==true)
                return Results.Conflict(new{error="Close the current Helper channel before changing control"});
            WorkerScalarTarget? basis=request.Action switch{
                "assign-proposal" or "augment-open"=>state.CaptureWorkerTarget(request.Target,request.Field),
                "node-work"=>state.CaptureNodeWork(request.Target,request.Field,host.NodeAssignment(request)),
                "node-inspect" or "node-assign"=>state.CaptureWorkerNode(request.Target,request.Field),
                "assign-source"=>state.CaptureWorkerSource(request.Target,request.Field),
                "assign-compound"=>state.CaptureWorkerCompound(request.Target,request.Field),_=>null};
            if(request.Action is "augment-reroll" or "augment-custom" or "augment-select" or "augment-decision" or "augment-exact")
            {
                var prior=host.AugmentBasis()??throw new InvalidOperationException("Open Augment projection first");
                basis=state.CaptureWorkerTarget(prior.Id,prior.Field);
            }
            if(request.Action=="augment-open"&&basis?.Field is "description" or "signature")throw new InvalidOperationException("Ordinary scalar projection required");
            long? verified=null;
            object? nodeEvidence=null;
            if(request.Action=="verify-proposal")
            {
                var proposal=host.Proposal(request.Task)??throw new InvalidOperationException("Worker proposal required");
                if(proposal.Delta.Target.NodePlan is not null)
                {
                    var check=state.NodeForVerification(proposal);
                    nodeEvidence=jobs.Values.Where(job=>job.Slot==slot).Select(job=>job.Proof(check)).FirstOrDefault(proof=>proof is not null)
                        ??throw new InvalidOperationException("현재 확정 리비전에서 이 셀의 독립 컴파일 검증이 필요합니다");
                    verified=check.ConfirmedRevision;
                }
                else verified=state.VerifiedWorkerRevision(proposal);
            }
            // Owner withdrawal and journal submission serialize on the project gate. A
            // later native refusal cannot revive an old authorization; review again.
            string? rejectWorker=request.Action=="reject"?host.Proposal(request.Task)?.Worker:null;
            Action? withdraw=request.Action switch{
                "reject"=>()=>state.WithdrawWorkerReviews(request.Task,rejectWorker),
                "cancel"=>()=>state.WithdrawWorkerReviews(request.Task),
                "detach" or "handoff" when request.Team=="chief"=>()=>host.WithdrawChief(state,request),
                "close"=>()=>state.WithdrawWorkerReviews(null),_=>null};
            var group=request.Action=="assign-group"?state.CaptureWorkerGroup(request.Targets):null;
            object? recommendations=null;
            if(request.Watch||request.EntryPoints is not null||request.EntryRevision is not null)
            {
                if(request.Action is not ("assign" or "assign-proposal" or "assign-source" or "assign-compound" or "assign-group")||
                    request.EntryPoints is null||request.EntryRevision is not { } revision)
                    return Results.BadRequest(new{error="Recommendations apply only to explicit assignments"});
                recommendations=state.CaptureEntryPoints(request.EntryPoints,revision,request.Watch);
            }
            return host.Send(request,basis,verified,withdraw,group,recommendations,nodeEvidence,project:state);
        }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record WorkerReviewRequest([property:JsonRequired]string Id,[property:JsonRequired]string Task,[property:JsonRequired]bool Approve,int[]? Selected=null,TargetCollaborationProbe.TargetBasis[]? Supporting=null);
    IResult WorkerReview(WorkerReviewRequest request)
    {
        lock(supervisionGate)
        {
            if(request.Id is null||request.Task is null||!supervisors.TryGetValue(request.Id,out var host)||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)
                return Results.NotFound();
            if(host.Proposal(request.Task) is not { } proposal)return Results.Conflict(new{error="Actual Worker result required"});
            return Results.Json(state.ReviewWorker(proposal,request.Approve,request.Selected,request.Supporting));
        }
    }
    internal sealed record ProjectionMaintenanceRequest([property:JsonRequired]string Id,ConfirmedPublicProjection.Key? Selected=null);
    IResult MaintainProjection(ProjectionMaintenanceRequest request)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state||!slot.Project.LocalSupervision)
            return Results.NotFound();
        return Results.Json(state.MaintainPublicProjection(request.Selected));
    }
    string? ViewScope(HttpContext context,string? id)
    {
        if(LocalLanTransport.IsPeer(context)||id==null||!slots.TryGetValue(id,out var slot)||!slot.Unlocked||slot.State==null)return null;
        // The desktop operator is paired to a unique local window. For
        // token-based Home sessions distinguish independent browser profiles.
        var viewer=ownerWindow!=null?"owner":context.Request.Headers["X-Confectory-View"].ToString();
        if(ownerWindow==null&&!Guid.TryParseExact(viewer,"D",out _))return null;
        return JsonData.Digest(new{slot.Project.Id,slot.Project.Store,slot.Project.CollaborationOwnerHash,viewer});
    }
    IResult RequestRun(RunRequest request,LocalMcpBridge.Invocation? invocation=null,string? preferences=null)
    {
        if(request.Id is null||!slots.TryGetValue(request.Id,out var slot)||slot.State is not { } state)return Results.NotFound();
        if(request.Revision<0||request.Target is not ("portable" or "windows" or "linux" or "browser" or "android"))return Results.BadRequest(new{error="Explicit confirmed revision and registered target required"});
        ValidatePlatform(state,request);
        bool pairedExport=request.ResourceRevision!=null&&!request.IncludeResources&&ownerWindow!=null;
        if(pairedExport&&(slot.DesktopOutput==null||invocation!=null||request.SourcePackage||
            request.Target is not ("linux" or "windows")||request.Plan?.Mode is not ("modular" or "fixed")))
            return Results.StatusCode(403);
        if(request.FixedApplication&&(request.Target is not ("portable" or "windows" or "linux")||
            request.ResourceRevision is null||request.IncludeResources||request.SourcePackage||request.Scene is not null||
            request.Execute||request.FunctionBuild||request.ModsEnabled||request.NodeTask is not null||
            request.Context is not null||request.CompareWith is not null||request.InteractiveStage))
            return Results.BadRequest(new{error="Fixed layout requires desktop runtime export with mods disabled"});
        if(request.ModsEnabled&&(request.Target is not ("portable" or "linux" or "windows")||
            request.FunctionBuild||request.SourcePackage||request.ResourceRevision is not null&&!request.IncludeResources||
            request.Context is not null||request.CompareWith is not null||request.Scene is not null||request.NodeTask is not null||request.InteractiveStage))
            return Results.BadRequest(new{error="Mod metadata is available only for final desktop Build/Run"});
        WorkerNodeCheck? check=null;
        if(request.NodeTask is { } task)
        {
            if(!slot.Project.LocalSupervision||request.Execute||request.Target!="portable"||request.Context is not null||
                request.InteractiveStage||request.ResourceRevision is not null||request.FunctionBuild||request.IncludeResources||
                request.CompareWith is not null||request.Scene is not null||request.SourcePackage)return Results.BadRequest();
            lock(supervisionGate)
            {
                if(!supervisors.TryGetValue(request.Id,out var host)||host.Proposal(task) is not { } proposal)return Results.Conflict();
                check=state.NodeForVerification(proposal);
                if(check.BuildRevision!=request.Revision)return Results.Conflict();
            }
        }
        if(request.SourcePackage&&(slot.Project.SourceExportRoot is null||slot.Project.CollaborationOwnerHash is not null||slot.Project.ClosedDataOnly||
            request.Target!="portable"||request.Execute||request.ResourceRevision is null or <0||request.IncludeResources||
            request.Context is not null||request.CompareWith is not null||request.Scene is not null||request.InteractiveStage||request.FunctionBuild))
            return Results.BadRequest(new{error="Explicit local-owner source package export with exact confirmed resource revision required"});
        if(request.Target=="browser"&&(request.Execute||request.ResourceRevision is null||request.IncludeResources||request.Scene is not null||request.Context is not null||request.InteractiveStage||request.FunctionBuild||slot.Project.RuntimeExportRoot is null))
            return Results.BadRequest(new{error="Explicit host-configured BrowserWasm static export required"});
        if(request.Target=="android"&&(request.Execute||request.ResourceRevision is null||request.IncludeResources||request.Scene is not null||request.Context is not null||request.InteractiveStage||request.FunctionBuild||slot.Project.RuntimeExportRoot is null))
            return Results.BadRequest(new{error="Explicit host-configured Android source export required; no APK or Run"});
        if(request.InteractiveStage&&(!slot.Project.InteractiveStage||!request.Execute||request.Context is not null))
            return Results.BadRequest(new{error="Host-enabled explicit native Stage execution required"});
        if(request.IncludeResources&&(request.ResourceRevision is null or <0||request.Context is not null||request.InteractiveStage||request.FunctionBuild||slot.Project.CollaborationOwnerHash is not null))
            return Results.BadRequest(new{error="Exact ordinary local-owner Build/Run resource revision required"});
        if(!request.SourcePackage&&!request.IncludeResources&&request.ResourceRevision is not null&&(request.ResourceRevision<0||request.Execute||request.Context is not null||request.InteractiveStage||slot.Project.RuntimeExportRoot is null&&!pairedExport))
            return Results.BadRequest(new{error="Explicit host-configured confirmed runtime export required"});
        if(request.FunctionBuild&&(!slot.Project.DevelopmentFunctionBuild||slot.Frames||request.InteractiveStage||request.Context is not null||request.ResourceRevision is not null))
            return Results.BadRequest(new{error="Host-enabled ordinary development function DLL Build required"});
        ContextInvocation? context=null;
        if(request.Context is not null)
        {
            if(!request.Execute)return Results.BadRequest(new{error="Explicit context execution required"});
            context=state.ValidateHomeContext(request.Context,request.Revision,invocation?.Tool);
        }
        ContextInvocation? compareWith=null;
        if(request.CompareWith is { } variant)
        {
            if(context is null||context.UsesReferences||variant.UsesReferences||!request.Execute||request.FunctionBuild||request.InteractiveStage||request.IncludeResources||request.ResourceRevision is not null||
                slot.Project.CollaborationOwnerHash is not null)
                return Results.BadRequest(new{error="Explicit local-owner same-function comparison required"});
            compareWith=state.ValidateHomeContext(variant,request.Revision);
            if(!ContextComparison.Same(context,compareWith))
                return Results.BadRequest(new{error="Comparison cases must use the same exact native function and selection"});
        }
        SceneExperiment.Plan? scene=null;
        if(request.Scene is { } scenePlan)
        {
            if(slot.Project.Experiment is not { } settings||context is not null||compareWith is not null||request.FunctionBuild||
                request.InteractiveStage||request.IncludeResources||!slot.Frames||
                (!request.Execute&&request.ResourceRevision is null)||request.Target!=(OperatingSystem.IsLinux()?"linux":"windows"))
                return Results.BadRequest(new{error="Explicit host-selected local native scene Run or export required"});
            scene=state.ValidateHomeScene(settings,scenePlan,request.Revision);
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
            bool frame=slot.Frames&&request.Execute&&!request.InteractiveStage&&context is null;
            if(request.PlayerWindow&&(!frame||scene is not null||!state.PlayerAvailable))
                return Results.BadRequest(new{error="An approved native widget Run is required"});
            if(frame&&request.Target!=(OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":""))
                return Results.BadRequest(new{error="Cooperative desktop Run requires the native host target"});
            var paired=ownerWindow;
            string? receipt=paired!=null&&invocation==null&&context==null&&scene==null&&compareWith==null&&
                check==null&&!request.InteractiveStage&&!request.FunctionBuild&&!request.SourcePackage&&
                !request.IncludeResources&&!request.ModsEnabled&&(pairedExport||
                !request.FixedApplication&&request.ResourceRevision==null&&request.Plan?.Mode is (null or "build" or "run"))?RandomId():null;
            if(pairedExport&&receipt==null)return Results.StatusCode(403);
            var job=new Job(RandomId(),slot,request.Revision,request.Target,request.Execute,++nextSequence,context,request.InteractiveStage,request.ResourceRevision,frame,request.FunctionBuild,request.IncludeResources,compareWith,scene,request.SourcePackage,request.ModsEnabled){Plan=request.Plan,PlayerWindow=request.PlayerWindow,NodeCheck=check,FixedApplication=request.FixedApplication,OwnerDesk=paired is not null,Invocation=invocation,
                PairedOutput=pairedExport?slot.DesktopOutput:null,PairedWindow=receipt!=null?paired:null,Preferences=request.PlayerWindow?preferences:null,
                ReceiptHash=receipt==null?null:Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(receipt)))};
            if(invocation is not null)invocation.Result=new("preparing");
            jobs.TryAdd(job.Id,job);
            lock(job.Gate)job.Task=Task.Run(()=>Prepare(job,state));
            return receipt==null?Results.Json(new{id=job.Id}):Results.Json(new{id=job.Id,receipt});
        }
    }
    static string? CheckpointScope(Job job)=>job.Execute&&!job.Frame&&!job.Stage&&job.Context is null&&!job.FunctionBuild&&
        job.Slot.Project.RuntimeCheckpointRoot is { } root?
            RuntimeCheckpointLaunch.Identity(job.Slot.Project.Id,job.Slot.Project.Root,job.Slot.Project.Store,RuntimeCheckpointLaunch.RequireRoot(root)):null;
    async Task Prepare(Job job,TargetCollaborationProbe state)
    {
        try
        {
            job.Cancel.Token.ThrowIfCancellationRequested();
            var action=job.Invocation;
            if(action?.ShelfKey is {} shelf&&OverlayBuild.ValueCandidate(action.Tool))
            {
                action.Check();
                job.ValueProof=job.Slot.OwnerImage?.ReadValueProof(shelf);
            }
            var snapshot=state.CaptureHomeSnapshot(job.Revision,job.Target,job.ResourceRevision,
                capturePictures:job.NodeCheck is null&&job.Context is null&&!job.Stage,
                candidate:action?.Tool,prior:job.ValueProof,linkedExport:job.PairedOutput!=null);
            if(job.FunctionBuild&&snapshot.Resources is not null)throw new InvalidOperationException("Development function DLL Build does not support resource-bound runtime; select final pack Build");
            job.Cancel.Token.ThrowIfCancellationRequested();
            job.CaptureMs=job.Elapsed.ElapsedMilliseconds;
            // Only the review projection is shared. Approval and grant checks
            // below still distinguish a paired owner from an external action.
            bool liveReview=(job.PairedWindow!=null&&job.Invocation==null||action!=null&&job.Context!=null)
                &&!job.Slot.Project.ClosedDataOnly;
            string inspectionKey=JsonData.Digest(new{snapshot.Digest,snapshot.Approval,job.Revision,job.Slot.Project.ClosedDataOnly,liveReview});
            // Cache only the immutable inspection, never a decision or a lease.
            JsonNode reviewed;
            if(job.Slot.Inspection is {} memo&&memo.Key==inspectionKey)reviewed=memo.Review;
            else
            {
                // Captured confirmed bytes and revision are checked under the
                // project lease. The snapshot stays private to the owner.
                if(liveReview)
                    reviewed=state.ReviewOwnerSnapshot(snapshot);
                else
                {
                    var inspection=await Child(job,[job.Slot.Project.ClosedDataOnly?"--inspect-home-data-snapshot":"--inspect-home-run-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,snapshot.Digest]);
                    if(inspection.Code!=0||inspection.Truncated)throw new InvalidOperationException("Confirmed source inspection failed: "+inspection.Err);
                    reviewed=JsonNode.Parse(inspection.Out)??throw new InvalidDataException("Missing source inspection");
                }
                if(reviewed["revision"]?.GetValue<long>()!=job.Revision)throw new InvalidDataException("Source inspection revision differs");
                job.Slot.Inspection=(inspectionKey,reviewed);
            }
            job.InspectionMs=job.Elapsed.ElapsedMilliseconds-job.CaptureMs;
            string? source=reviewed["sourceApproval"]?.GetValue<string>();
            if(source is not null&&!Hex(source))throw new InvalidDataException("Invalid source approval receipt");
            ContextExperimentCase.Cache? experimentCache=null;
            if(job.CompareWith is not null&&job.Slot.ExperimentCache is { } prior&&prior.Revision==job.Revision&&prior.Target==job.Target&&
                prior.Approval==snapshot.Approval&&prior.SourceApproval==source&&prior.Cache.SnapshotDigest==snapshot.Digest&&ContextComparison.Same(prior.Basis,job.Context!))
                experimentCache=prior.Cache;
            string? resourceDigest=snapshot.Resources is null?null:JsonData.Digest(snapshot.Resources);
            if(!job.FixedApplication&&!job.SourcePackage&&job.NodeCheck==null&&job.Context==null&&!job.Stage&&
                job.Scene==null&&job.Target is ("linux" or "windows" or "portable"))
            {
                job.BuildBasis=OverlayBuild.NativeKey(snapshot.Digest,job.Revision,snapshot.Approval,source,job.Target,job.ModsEnabled,
                    null,job.FunctionBuild);
                if(job.Slot.Published is {} link&&link.SnapshotDigest==job.BuildBasis&&link.Target==job.Target&&
                    JsonSerializer.Serialize(link).Length<=20000)job.Published=link;
                else if(job.OwnerDesk&&!job.Export&&job.Invocation==null&&
                    job.Slot.OwnerImage?.Lookup(job.BuildBasis,job.Target) is {} persisted)
                    job.Published=persisted;
            }
            var sceneCache=job.Scene is not null&&job.Execute&&job.Slot.SceneCache is { } cached&&cached.SnapshotDigest==snapshot.Digest&&cached.Target==job.Target&&cached.SelectionDigest==SceneExperiment.RootDigest(job.Scene)&&job.Slot.SceneResourceDigest==resourceDigest?cached:null;
            if(job.ExportPath is { } destination)LocalEditorPackage.RequireFresh(destination,job.Slot.Project.Store);
            var checkpointScope=CheckpointScope(job);
            string? checkpointBinding=checkpointScope is null?null:RuntimeCheckpointLaunch.Binding(job.Slot.Project.RuntimeCheckpointRoot!);
            string digest=JsonData.Digest(new{job.Id,project=job.Slot.Project.Id,reuse=job.Published?.ArtifactId,job.NodeCheck,job.Revision,job.Target,job.Execute,job.Plan,job.ModsEnabled,job.FixedApplication,job.FunctionBuild,job.PlayerWindow,snapshot.Approval,snapshot.Digest,source,context=job.Context,compareWith=job.CompareWith,experimentReuse=experimentCache is null?null:JsonData.Digest(experimentCache),scene=job.Scene,sceneReuse=sceneCache is null?null:JsonData.Digest(sceneCache),checkpointScope,checkpointBinding,interactiveStage=job.Stage,frameRuntime=job.Frame,resourceRevision=snapshot.Resources?.Revision??job.ResourceRevision,includeResources=job.IncludeResources,sourcePackage=job.SourcePackage,resourceDigest,exportPath=job.ExportPath});
            lock(job.Gate)
            {
                job.Cancel.Token.ThrowIfCancellationRequested();
                job.Snapshot=snapshot;job.SourceApproval=source;job.Approval=digest;job.ExperimentCache=experimentCache;job.SceneCache=sceneCache;job.CheckpointIdentity=checkpointScope;job.CheckpointBinding=checkpointBinding;
                job.Invocation?.Check();
                if(job.Invocation is {} pending)pending.Result=new("awaiting-approval");
                job.PreparedMs=job.Elapsed.ElapsedMilliseconds;
                job.State="awaiting-approval";job.Message=job.OwnerDesk?"소유자 실행 권한 확인 중":"Waiting for exact host console approval";
                Console.WriteLine("HOME_REVIEW "+JsonSerializer.Serialize(new{job=job.Id,project=job.Slot.Project.Id,job.ReceiptHash,helperAction=job.Invocation is not null,job.Revision,job.Target,job.Execute,job.Plan,job.ModsEnabled,job.FixedApplication,functionBuild=job.FunctionBuild,job.PlayerWindow,job.NodeCheck,approval=digest,baseline=snapshot.Approval,snapshot=snapshot.Digest,authored=reviewed,context=job.Context,compareWith=job.CompareWith,reuseArtifact=job.Published?.ArtifactId??experimentCache?.Artifact.Id,sceneReuseArtifact=sceneCache?.ArtifactId,scene=job.Scene,checkpointScope,checkpointBinding,interactiveStage=job.Stage,frameRuntime=job.Frame,resourceRevision=snapshot.Resources?.Revision??job.ResourceRevision,includeResources=job.IncludeResources,sourcePackage=job.SourcePackage,resourceDigest,exportPath=job.ExportPath},Web));
                Console.WriteLine("HOME_APPROVE_COMMAND approve "+job.Id+" "+digest);
            }
        }
        catch(OperationCanceledException){Finish(job,"cancelled","Cancelled");}
        catch(Exception error){Failure(job,error);}
    }
    void Approve(string id,string digest,bool direct=false)
    {
        if(!jobs.TryGetValue(id,out var job)){Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
        lock(job.Gate)
        {
            if(job.State!="awaiting-approval"||job.Approval!=digest||job.Snapshot is null||job.Cancel.IsCancellationRequested)
            {Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
            if(job.PairedOutput!=null&&(!direct||job.Slot.DesktopOutput!=job.PairedOutput))
            {Finish(job,"cancelled","배포 요청과 소유자 창이 다릅니다.");Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
            if(direct&&(job.ReceiptHash==null||job.PairedWindow!=Volatile.Read(ref ownerWindow)||
               job.Invocation!=null||!job.OwnerDesk||job.Slot.State?.CurrentOwnerBuild(job.Revision,job.Target)!=true))
            {Finish(job,"cancelled","소유자 연결 또는 실행 기준이 바뀌었습니다.");Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
            if(job.Plan is {} selected){
                try{
                    if(job.Slot.State?.Platforms().Proof!=selected.Proof)throw new InvalidOperationException();
                }catch(Exception error) when(error is InvalidOperationException or InvalidDataException or IOException or UnauthorizedAccessException){
                    Finish(job,"cancelled","빌드 요청 이후 확정 리비전 또는 타깃이 변경됐습니다.");Console.WriteLine("HOME_APPROVAL_REFUSED");return;
                }
            }
            if(job.Invocation is {} item)
            {
                if(!item.Current){Finish(job,"cancelled","Action expired");Console.WriteLine("HOME_APPROVAL_REFUSED");return;}
                item.Result=new("executing");
            }
            job.ApprovedMs=job.Elapsed.ElapsedMilliseconds;
            job.State="executing";job.Message=job.SourcePackage?"Preparing approved source package":job.FunctionBuild?"Building approved development function DLLs":job.Export?"Building approved runtime export":job.Execute?"Building and running approved revision":"Building approved revision";
            job.Task=Task.Run(()=>Execute(job));
            Console.WriteLine("HOME_APPROVED "+id);
        }
    }
    async Task Execute(Job job)
    {
        try
        {
            using var watch=job.Invocation?.Watch(job.Cancel);
            job.Invocation?.Check();
            var snapshot=job.Snapshot!;
            if(job.Published is {Root.Length:0} persisted)
            {
                job.Published=job.Slot.OwnerImage!.Materialize(persisted);
                Console.WriteLine("HOME_OWNER_IMAGE verified");
            }
            if(job.Frame)lock(job.Gate)
            {
                job.Cancel.Token.ThrowIfCancellationRequested();
                if(job.PlayerWindow)job.PlayerLease=new OwnedFrameControl();
                else job.FrameOwner=new OwnedFrameControl();
            }
            bool cacheEligible=job.NodeCheck is null&&(!job.Export||!job.SourcePackage&&job.Target is ("portable" or "linux" or "windows"))&&job.Context is null&&!job.Stage&&job.Scene is null&&job.Published is null&&(snapshot.Resources is null||job.Target is "linux" or "windows" or "portable");
            bool allowCache=cacheEligible&&!job.Slot.ColdBuildAfterCacheFailure;
            if(cacheEligible)
            {
                // A failed writer may have left non-admitted additions.
                // Preserve them; use disposable compiler inputs for this session.
                if(!allowCache)job.Slot.SuspendOwnerUnits=true;
                job.Slot.ColdBuildAfterCacheFailure=false;
            }
            // Owner compiler capsules never enter a delegated or guest job.
            var ownerUnits=job.OwnerDesk&&job.Invocation==null?job.Slot.OwnerImage:null;
            if(ownerUnits!=null&&job.Slot.SuspendOwnerUnits)allowCache=false;
            var persistent=allowCache?ownerUnits?.OpenUnits():null;
            // A missing or outdated owner stamp used to allocate a fresh cache
            // on every build. Retain only a successfully verified private digest.
            bool sessionUnits=ownerUnits!=null&&persistent==null;
            var packCache=!allowCache?null:sessionUnits?job.Slot.OwnerSessionUnits:persistent??job.Slot.BuildCache;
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
            if(cacheEligible&&ownerUnits==null)job.Slot.BuildCache=null;
            if(cacheEligible&&ownerUnits!=null)job.Slot.OwnerSessionUnits=null;
            if(job.CompareWith is not null)job.Slot.ExperimentCache=null;
            if(job.Scene is not null&&job.Execute){job.Slot.SceneCache=null;job.Slot.SceneResourceDigest=null;}
            if(packCache is not null)job.Slot.ColdBuildAfterCacheFailure=true;
            var result=job.NodeCheck is { } node
                ?await Child(job,["--check-home-node-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    snapshot.Approval,snapshot.Digest,job.SourceApproval??"-",JsonData.Digest(node)],JsonSerializer.Serialize(node,Web))
                :job.Scene is { } scene
                ?await Child(job,["--execute-home-scene-experiment-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    snapshot.Approval,job.Target,snapshot.Digest,job.SourceApproval??"-",JsonData.Digest(new SceneExperiment.Request(scene,snapshot.Resources,job.SceneCache)),
                    job.Export?"export":"run",job.ExportPath??"-"],JsonSerializer.Serialize(new SceneExperiment.Request(scene,snapshot.Resources,job.SceneCache),Web))
                :job.Export
                ?await Child(job,[job.SourcePackage?"--execute-home-source-export":job.FixedApplication?"--execute-home-fixed-export":"--execute-home-runtime-export",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,snapshot.Digest,job.SourceApproval??"-",job.ResourceRevision!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),JsonData.Digest(snapshot.Resources),job.ExportPath!,..(packCache==null?Array.Empty<string>():new[]{"--publication-cache",packCache.Root,packCache.PriorDigest??"-"})],
                    JsonSerializer.Serialize(snapshot.Resources,Web))
                :job.CompareWith is { } variant
                ?await Child(job,["--execute-home-comparison-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    snapshot.Approval,job.Target,snapshot.Digest,job.SourceApproval??"-",JsonData.Digest(new ContextComparisonRequest(new(job.Context!,variant),job.ExperimentCache))],
                    JsonSerializer.Serialize(new ContextComparisonRequest(new(job.Context!,variant),job.ExperimentCache),Web))
                :job.Context is { } context
                ?await Child(job,["--execute-home-context-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    snapshot.Approval,job.Target,snapshot.Digest,job.SourceApproval??"-",JsonData.Digest(context)],JsonSerializer.Serialize(context,Web))
                :snapshot.Resources is { } pictures
                ?await Child(job,[job.IncludeResources?"--execute-home-run-snapshot-all-resources":"--execute-home-run-snapshot-resources",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Frame?"frame":job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",pictures.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),JsonData.Digest(pictures),packCache?.Root??"-",packCache?.PriorDigest??"-"],
                    JsonSerializer.Serialize(pictures,Web))
                :job.FunctionBuild
                ?await Child(job,["--execute-home-function-build-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",packCache?.Root??"-",packCache?.PriorDigest??"-"])
                :packCache is not null
                ?await Child(job,["--execute-home-build-cache",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Frame?"frame":job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-",packCache.Root,packCache.PriorDigest??"-"])
                :await Child(job,["--execute-home-run-snapshot",snapshot.Path,snapshot.Revision.ToString(System.Globalization.CultureInfo.InvariantCulture),snapshot.Approval,
                    job.Target,job.Stage?"stage":job.Frame?"frame":job.Execute?"run":"build",snapshot.Digest,job.SourceApproval??"-"]);
            job.Cancel.Token.ThrowIfCancellationRequested();
            if(job.Invocation is {Tool.Declaration.FrameMode:not null} invocation){
                if(result.Code==72){invocation.Termination="provider-canceled";Finish(job,"cancelled","Provider canceled");return;}
                if(result.Code!=0)invocation.Termination=result.Code==73?"faulted":"runner-failed";
            }
            if(result.Code!=0||result.Truncated)throw new InvalidOperationException("Approved build/run failed: "+result.Err);
            ActionUnits.Report? privateCode=null;
            if(job.Invocation is {} approvedCall){
                approvedCall.Check();
                int end=result.Out.IndexOf('\n');
                if(end<1||end>ActionUnits.WireLimit)throw new InvalidDataException("Missing private compile record");
                privateCode=JsonSerializer.Deserialize<ActionUnits.Report>(result.Out[..end])??throw new InvalidDataException();
                ActionUnits.Check(privateCode.Units);
                result.Out=result.Out[(end+1)..];
            }
            var receipt=JsonNode.Parse(result.Out)??throw new InvalidDataException("Missing native build receipt");
            if(receipt["revision"]?.GetValue<long>()!=job.Revision||receipt["approval"]?.GetValue<string>()!=snapshot.Approval||
                receipt["sourceApproval"]?.GetValue<string>()!=job.SourceApproval||receipt["target"]?.GetValue<string>()!=job.Target||
                receipt["executed"]?.GetValue<bool>()!=job.Execute)
                throw new InvalidDataException("Native receipt differs from approved job");
            if(!job.Export&&job.NodeCheck is null&&job.Scene is null&&job.Context is null&&
                receipt["report"]?["modsEnabled"]?.GetValue<bool>()!=job.ModsEnabled)
                throw new InvalidDataException("Approved mod build setting differs from native receipt");
            if(job.FunctionBuild&&receipt["report"]?["artifactLayout"]?.GetValue<string>()!=Builder.DevelopmentArtifactLayout)
                throw new InvalidDataException("Development layout receipt differs from approved job");
            if(job.Export&&(receipt["resourceRevision"]?.GetValue<long>()!=job.ResourceRevision||
                receipt["package"]?.GetValue<string>()!=job.ExportPath||receipt["compiled"]?.GetValue<bool>()!=!job.SourcePackage||!Hex(receipt["digest"]?.GetValue<string>())))
                throw new InvalidDataException("Export receipt differs from approved job");
            if(job.Export&&!job.SourcePackage&&job.Target is ("portable" or "windows" or "linux")&&
                (receipt["artifactLayout"]?.ToString()!=(job.FixedApplication?Builder.FixedDataLayout:Builder.ArtifactLayout)||
                 receipt["modsEnabled"]?.GetValue<bool>()!=false))
                throw new InvalidDataException("Desktop export layout differs from approval");
            if(job.Export&&job.Published!=null&&receipt["buildCost"] is {} timingNode)
            {
                var cost=timingNode.Deserialize<OverlayBuild.BuildCost>(Web);
                if(cost is not {Reused:true,Contracts:0,Packs:0,Links:0,ExportFiles:>0})
                    throw new InvalidDataException("Export reuse counters differ");
                lock(job.Gate){job.Cost=cost;job.ReadyAtMs=job.Elapsed.ElapsedMilliseconds;}
            }
            if(job.SourcePackage&&receipt["resourceDigest"]?.GetValue<string>()!=JsonData.Digest(snapshot.Resources))
                throw new InvalidDataException("Source package resource receipt differs");
            if(!job.Export&&snapshot.Resources is { } bound&&(receipt["resourceRevision"]?.GetValue<long>()!=bound.Revision||
                receipt["resourceDigest"]?.GetValue<string>()!=JsonData.Digest(bound)))
                throw new InvalidDataException("Native resource receipt differs from approved job");
            if(job.Scene is not null&&receipt["sceneDigest"]?.GetValue<string>()!=JsonData.Digest(job.Scene))
                throw new InvalidDataException("Exact native scene experiment receipt differs");
            if(job.Scene is not null&&job.Execute)
            {
                var sceneCache=receipt["sceneCache"]?.Deserialize<SceneExperiment.Cache>(Web)??throw new InvalidDataException("Missing native scene artifact receipt");
                if(receipt["sceneArtifactReused"]?.GetValue<bool>()!=(job.SceneCache is not null)||sceneCache.SnapshotDigest!=snapshot.Digest||sceneCache.Target!=job.Target||sceneCache.SelectionDigest!=SceneExperiment.RootDigest(job.Scene)||
                    (job.SceneCache is not null?JsonData.Digest(sceneCache)!=JsonData.Digest(job.SceneCache):sceneCache.Root!=Path.Combine(receipt["output"]!.GetValue<string>(),"scene-artifact")))
                    throw new InvalidDataException("Approved native scene artifact receipt differs");
                _=SceneExperiment.Read(sceneCache,snapshot.Digest,job.Target);
                job.Slot.SceneCache=sceneCache;job.Slot.SceneResourceDigest=snapshot.Resources is null?null:JsonData.Digest(snapshot.Resources);
            }
            string output=job.SourcePackage?"Native source package exported without compilation. See host console for exact receipt.":job.Export?"Runtime package exported. See host console for path and exact receipt.":receipt["stdout"]?.GetValue<string>()??"";
            if(job.NodeCheck is { } assignment)
            {
                job.NodeEvidence=assignment.Evidence(receipt["report"]??throw new InvalidDataException("Node proof missing"));
                output=assignment.Id+" / "+assignment.Field+" · 독립 컴파일 성공 · 실행 안 함";
            }
            if(job.Context is not null)
            {
                if(receipt["context"]?.GetValue<string>()!=JsonData.Digest(job.Context))throw new InvalidDataException("Context receipt differs");
                // Only a completed typed call has a selected body. A helper's
                // receipt stays in its original grant, never in the Home cache.
                if(receipt["selectedBody"]?.GetValue<string>() is {} selectedBody){
                    if(selectedBody!="common"&&selectedBody!=job.Target)throw new InvalidDataException("Unexpected function body");
                    if(job.Invocation is {} invocationResult)invocationResult.SelectedBody=selectedBody;
                    else if(job.CompareWith==null&&!job.Context.UsesReferences){
                        var value=receipt["contextResult"]?.ToJsonString()??"null";
                        if(value.Length<=65536)job.FunctionResult=new{job.Context.Function,job.Context.Provider,job.Context.Signature,
                            job.Context.Owner,job.Context.Selection,args=job.Context.Args.GetRawText(),selectedBody,value,
                            inputKey=JsonData.Digest(job.Context)};
                    }
                }
                if(job.Invocation is {} action){
                    if(action.Tool.Declaration.FrameMode!=null){
                        action.Check();
                        action.Termination="completed";
                    }
                    job.ReturnValue=action.ReadResult(receipt["contextResult"]);
                }
                if(job.CompareWith is { } comparisonVariant)
                {
                    if(receipt["comparison"]?.GetValue<string>()!=JsonData.Digest(comparisonVariant)||receipt["compilerInvocations"]?.GetValue<int>()!=(job.ExperimentCache is null?1:0)||
                        !Hex(receipt["artifact"]?.GetValue<string>())||receipt["caseA"]?["artifact"]?.GetValue<string>()!=receipt["artifact"]?.GetValue<string>()||
                        receipt["caseB"]?["artifact"]?.GetValue<string>()!=receipt["artifact"]?.GetValue<string>())
                        throw new InvalidDataException("Exact independent comparison receipt differs");
                    var cache=receipt["cache"]?.Deserialize<ContextExperimentCase.Cache>(Web)??throw new InvalidDataException("Missing exact comparison cache receipt");
                    if(cache.SnapshotDigest!=snapshot.Digest||cache.Artifact.Id!=receipt["artifact"]?.GetValue<string>()||
                        cache.Artifact.Function!=job.Context.Function||cache.Artifact.Provider!=job.Context.Provider||cache.Artifact.Target!=job.Target||
                        (job.ExperimentCache is null?cache.Store!=snapshot.Path:JsonData.Digest(cache)!=JsonData.Digest(job.ExperimentCache)))
                        throw new InvalidDataException("Comparison cache receipt differs from exact approved basis");
                    _=ContextExperimentCase.Paths(cache);
                    job.Slot.ExperimentCache=new(job.Context,job.Revision,job.Target,job.SourceApproval,snapshot.Approval,cache);

                    output="A: "+(receipt["caseA"]?["value"]?.ToJsonString()??"null")+"\n"+(receipt["caseA"]?["stdout"]?.GetValue<string>()??"")+
                        "\nB: "+(receipt["caseB"]?["value"]?.ToJsonString()??"null")+"\n"+(receipt["caseB"]?["stdout"]?.GetValue<string>()??"");
                }
                // Keep the private Action receipt in its authorized channel. Do not echo
                // a whole output bundle or captured function text into the Home job log.
                else if(job.Invocation?.Tool.Declaration.Outputs.Length>0)
                    output="승인한 도구에서 연결된 결과를 확인하세요.";
                else output+="\nResult: "+(receipt["contextResult"]?.ToJsonString()??"null");
            }
            if(packCache is not null)
            {
                string? digest=receipt["buildCacheDigest"]?.GetValue<string>();
                if(!Hex(digest))throw new InvalidDataException("Native pack cache receipt missing");
                if(ownerUnits==null)job.Slot.BuildCache=packCache with {PriorDigest=digest};
                else if(sessionUnits)job.Slot.OwnerSessionUnits=packCache with {PriorDigest=digest};
                else ownerUnits.CommitUnits(packCache,digest!);
                job.Slot.ColdBuildAfterCacheFailure=false;
            }
            if(job.BuildBasis!=null&&!job.Export&&receipt["buildTiming"] is {} timing)
            {
                var link=receipt["nativeCache"]?.Deserialize<SceneExperiment.Cache>(Web);
                if(link!=null&&(link.Target!=job.Target||link.SnapshotDigest!=job.BuildBasis)||
                    job.Published?.ArtifactId!=null&&link?.ArtifactId!=job.Published.ArtifactId||
                    timing["reused"]?.GetValue<bool>()!=(job.Published!=null))throw new InvalidDataException("Build identity changed");
                var stat=receipt["report"]?["statistics"];
                int calls(string op)=>stat?["targetInvocations"]?[op]?.GetValue<int>()??0;
                int compiled=calls("compile-contract")+calls("compile-pack")+calls("link");
                lock(job.Gate)
                {
                    job.Cancel.Token.ThrowIfCancellationRequested();
                    job.Cost??=receipt["buildCost"]?.Deserialize<OverlayBuild.BuildCost>(Web);
                    job.ReadyAtMs??=job.Elapsed.ElapsedMilliseconds;
                    job.Slot.Published=link;
                    if(job.OwnerDesk&&!job.Execute&&job.Invocation==null&&job.Published==null&&link!=null)
                        job.Slot.OwnerImage?.Remember(link);
                    job.Timing=(job.Published==null&&stat!=null
                        ?$" · {(job.FunctionBuild?"함수 DLL":"팩 DLL")} · 구현 {stat["compiledImplementations"]?.AsArray().Count}개 컴파일 / {stat["reusedImplementations"]?.AsArray().Count}개 재사용 · 계약 {calls("compile-contract")}건":"")+
                        $" · 스냅샷 {job.CaptureMs}ms · 검사 {job.InspectionMs}ms · 복원 {timing["readMs"]}+{timing["materializeMs"]}ms · "+
                        (job.Published!=null?"산출물 재사용":$"컴파일/링크 {compiled}건")+$" {timing["linkAndCompileMs"]}ms · 검증/게시 {timing["verifyAndPublishMs"]}ms";
                }
                Console.WriteLine("HOME_BUILD_TIMING "+JsonSerializer.Serialize(new{job.Revision,job.Target,job.CaptureMs,job.InspectionMs,job.ApprovedMs,
                    elapsedMs=job.Elapsed.ElapsedMilliseconds,timing,compiled,calls=stat?["targetInvocations"],targetMs=stat?["targetElapsedMilliseconds"]}));
            }
            if(job.Invocation is {} running&&privateCode is {} units){
                job.Cancel.Token.ThrowIfCancellationRequested();
                running.Check();
                job.Slot.RememberUnits(running.UnitScope,new(units.Units,units.Prepared));
                var saved=running.ShelfKey is {} identity&&job.Slot.OwnerImage is {} image&&
                    (units.Compiled!=0||job.UnitSource=="miss")&&units.Units.Length==units.Compiled+units.Reused&&
                    units.Code==JsonData.Digest(units.Units.Select(u=>u.Hash).ToArray())
                    ?image.RememberAction(identity,units.Units):"none";
                string valueProof="none";
                if(saved is "saved" or "unchanged"&&running.ShelfKey is {} shelfId&&
                   OverlayBuild.ValueCandidate(running.Tool)&&units.Units.Length==3&&
                   units.Prepared is {Tool:null,Shared:{Module:null} closure} ready&&
                   job.Snapshot is {} snap&&job.Slot.OwnerImage is {} storage){
                    running.Check();
                    valueProof=storage.RememberValueProof(shelfId,new(snap.Revision,snap.JournalLength,
                        snap.Digest,ready.Compiler,OverlayBuild.LinkDigest(running.Context,snap.Approval,closure)));
                }
                string publication="none";
                if(running.PublicKey is {} key&&job.Slot.OwnerImage is {} store&&
                    units.Units.Length==units.Compiled+units.Reused&&
                    units.Code==JsonData.Digest(units.Units.Select(u=>u.Hash).ToArray())&&
                    (job.UnitSource is not ("memory" or "public-abi")||units.Compiled!=0)){
                    running.Check();
                    publication=store.RememberPublic(key,running.Tool,units);
                }
                var workMs=job.Elapsed.ElapsedMilliseconds-job.ApprovedMs;
                job.Timing=$" · 개인 함수 {units.Compiled}건 컴파일 / {units.Reused}건 재사용 · 승인 후 {workMs}ms";
                Console.WriteLine("HOME_ACTION_TIMING "+JsonSerializer.Serialize(new{job.Revision,job.Target,units.Compiled,
                    units.Reused,units.Code,units.PrepareMs,job.UnitSource,saved,publication,valueProof,valueDeltas=job.Snapshot?.ValueDeltas,workMs,job.CaptureMs,job.InspectionMs,
                    imageHashes=units.Units.Select(u=>new{u.Hash,role=units.Prepared?.Shared?.Binaries.SingleOrDefault(b=>b.Id==u.Key)?.Role??"single"}).ToArray(),
                    stages=receipt["actionTiming"]?.Deserialize<OverlayBuild.ActionCosts>()}));
            }
            if(output.Length>65536)output=output[..65536]+"\n[output truncated]";
            Finish(job,"completed",job.SourcePackage?"Approved source package export completed":job.Export?"Approved runtime export completed":job.CompareWith is not null?"Approved independent A/B experiment completed":job.Context is not null?"Approved context invocation completed":job.Execute?"Approved Build/Run completed":"Approved Build completed",output);
            // The exact private artifact path is host-only.
            Console.WriteLine("HOME_RESULT "+JsonSerializer.Serialize(new{job=job.Id,revision=job.Revision,artifact=job.Export?receipt["package"]?.GetValue<string>():receipt["output"]?.GetValue<string>(),digest=job.Export?receipt["digest"]?.GetValue<string>():null,packCache=packCache?.Root}));
        }
        catch(OperationCanceledException){Finish(job,"cancelled","Cancelled");}
        catch(Exception error){Failure(job,error);}
        finally{
            if(mcp is not null&&!job.Export&&!job.FunctionBuild&&!job.Stage&&!job.Frame&&job.NodeCheck is null&&
                job.Context is null&&job.Scene is null&&!job.SourcePackage&&!job.IncludeResources&&!job.ModsEnabled&&!job.FixedApplication)
                mcp.ObserveApproved(job.Slot.Project.Id,job.Revision,job.Target,job.Execute,job.State);
            if(mcp is not null&&job.Frame&&job.PlayerWindow&&!job.Export&&job.Scene is null&&job.Context is null&&
                !job.ModsEnabled&&!job.IncludeResources&&!job.FixedApplication)
                mcp.ObserveApproved(job.Slot.Project.Id,job.Revision,job.Target,true,job.State,player:true);
            long cleanup=job.Elapsed.ElapsedMilliseconds;
            try{(job.PlayerLease??job.FrameOwner)?.Dispose();}catch(Exception error) when(error is IOException or UnauthorizedAccessException){Console.WriteLine("HOME_FRAME_CLEANUP_PENDING "+job.Id);}
            if(job.PlayerWindow&&job.RunnerExitMs is long exited)
            {
                long now=job.Elapsed.ElapsedMilliseconds;
                Console.WriteLine("HOME_PLAY_END "+JsonSerializer.Serialize(new{job.Revision,job.State,job.PlayEnd,
                    runnerMs=exited-job.EndMessageMs,finishMs=cleanup-exited,leaseMs=now-cleanup,stopMs=now-job.StopAtMs}));
            }
        }
    }
    static void Finish(Job job,string state,string message,string output="")
    {
        lock(job.Gate)
        {
            job.Launch=null;job.LaunchReady.TrySetResult(false);
            job.State=job.Cancel.IsCancellationRequested?"cancelled":state;
            job.Invocation?.Complete(job.State,job.ReturnValue);
            job.Message=job.State=="cancelled"?"Cancelled":message;job.Output=job.State=="cancelled"?(job.Frame?job.Output:""):output;job.LogVersion++;
            if(job.Snapshot is { Resources:not null } snapshot)job.Snapshot=snapshot with{Resources=null};
        }
    }
    static void Failure(Job job,Exception error)
    {
        if(job.Published!=null)job.Slot.Published=null;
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
            if(job.PlayerWindow)job.StopAtMs??=job.Elapsed.ElapsedMilliseconds;
            job.Launch=null;job.LaunchReady.TrySetResult(false);
            job.Cancel.Cancel();
            if(job.State=="awaiting-approval")
            {
                job.State="cancelled";job.Invocation?.Complete(job.State,null);job.Message="Cancelled";
                if(job.Snapshot is { Resources:not null } snapshot)job.Snapshot=snapshot with{Resources=null};
                // An unapproved popup can be closed before the host answers.
                // Retire only its exact outstanding console prompt.
                if(job.PlayerWindow||job.OwnerDesk)Console.WriteLine("HOME_APPROVAL_WITHDRAWN "+job.Id);
            }
            else{job.State="stopping";job.Message="Stopping owned job";}
        }
    }
    async Task<IResult> PlayerWindow(HttpContext context,StopRequest request)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(request.Job is null||!jobs.TryGetValue(request.Job,out var job)||!job.PlayerWindow)return Results.NotFound();
        if(!await job.LaunchReady.Task.WaitAsync(context.RequestAborted))return Results.Conflict();
        lock(job.Gate)
        {
            if(job.State!="running"||job.Cancel.IsCancellationRequested||job.Launch is not {} url)return Results.Conflict();
            job.Launch=null;
            return Results.Json(new{url});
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
    async Task<IResult> SceneInput(HttpContext context,SceneInputRequest request)
    {
        if(!Authorized(context))return Results.Unauthorized();
        if(request.Job is null||!jobs.TryGetValue(request.Job,out var job))return Results.NotFound();
        OwnedFrameControl owner;CancellationToken cancellation;
        lock(job.Gate)
        {
            // Use this approved running revision, never current editor drafts or a different project's settings.
            var keys=job.Scene is not null?job.Slot.Project.Experiment?.Keys:job.Snapshot?.InputKeys;
            if(request.Tap is not null
                ?request.Key is not null||job.Scene is not null||job.Snapshot?.InputActions is not {Length:>0}
                :request.Key is null||keys?.Contains(request.Key,StringComparer.Ordinal)!=true)
                return Results.BadRequest(new{error="Approved logical key required"});
            if(!job.Frame||job.State!="running"||job.FrameOwner is null||job.Cancel.IsCancellationRequested)
                return Results.Conflict(new{error="Current owned scene runtime unavailable"});
            owner=job.FrameOwner;cancellation=job.Cancel.Token;
        }
        try
        {
            string? logicalKey=job.Scene is null&&request.Key is not null?job.Snapshot!.InputRoutes![request.Key]:request.Key;
            var receipt=owner.Input(request.Epoch,request.Sequence,request.Ack,logicalKey,cancellation,request.Tap);
            if(job.Scene is null)
                receipt=await owner.InputReceipt(request.Epoch,request.Sequence+1,cancellation,context.RequestAborted);
            return Results.Json(receipt);
        }
        catch(ArgumentException error){return Results.BadRequest(new{error=error.Message});}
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
        long? resourceRevision=slot.Unlocked?state.OpenResourceRevision:null;
        // The sidebar needs no policy, invitations, permission graph or audit.
        var contacts=slot.Unlocked&&state.LanAvailable?state.ContactSummaries():null;
        var visit=slot.Unlocked?mcp?.PendingVisit(id,state):null;
        return Results.Json(new{info=state.HomeInfo(),contacts,resourceRevision,visit,locations=slot.Unlocked?mcp?.PendingLocations(id,state):null,jobs=active.Select(job=>job.Info()).ToArray()});
    }
    static async Task<(string Text,bool Truncated)> ReadFrameOutput(Job job,StreamReader reader,CancellationTokenSource timeout)
    {
        var result=new StringBuilder();bool truncated=false,started=false;
        await foreach(string line in BoundedLines(reader))
        {
            const string cost="HOME_FRAME_COST ";
            if(line.StartsWith(cost,StringComparison.Ordinal))
            {
                if(started||job.Cost!=null||line.Length>1024)throw new InvalidDataException("Unexpected build counters");
                var value=JsonSerializer.Deserialize<OverlayBuild.BuildCost>(line[cost.Length..]);
                if(value==null||value.Reused!=(job.Published!=null))throw new InvalidDataException("Inconsistent build counters");
                lock(job.Gate)job.Cost=value;
                continue;
            }
            if(line=="HOME_PLAYER_FIRST_VIDEO_ACK")
            {
                if(!started||!job.PlayerWindow)throw new InvalidDataException("Unexpected video acknowledgment");
                lock(job.Gate)job.FirstVideoAckMs??=job.Elapsed.ElapsedMilliseconds;
                continue;
            }
            const string player="HOME_PLAYER_READY ";
            if(line.StartsWith(player,StringComparison.Ordinal))
            {
                string[] fields=line[player.Length..].Split(' ');
                if(!job.PlayerWindow||started||fields.Length!=2||!ushort.TryParse(fields[0],out var port)||port==0||!Hex(fields[1]))
                    throw new InvalidDataException("Invalid player start receipt");
                lock(job.Gate)
                {
                    if(job.Launch is not null)throw new InvalidDataException("Duplicate player start receipt");
                    if(!job.Cancel.IsCancellationRequested)job.Launch="http://127.0.0.1:"+port+"/#"+fields[1];
                }
                continue;
            }
            const string end="HOME_FRAME_END ";
            if(line.StartsWith(end,StringComparison.Ordinal))
            {
                if(!started||!job.PlayerWindow||job.PlayEnd!=null||line.Length>1024)
                    throw new InvalidDataException("Unexpected Play termination receipt");
                var report=JsonSerializer.Deserialize<OverlayBuild.PlayEnd>(line[end.Length..]);
                if(report is not {Cause:"window" or "stop" or "runtime",Scope:"tree" or "job" or "group"})
                    throw new InvalidDataException("Unknown Play termination");
                job.PlayEnd=report;job.EndMessageMs=job.Elapsed.ElapsedMilliseconds;
                continue;
            }
            const string start="HOME_FRAME_STARTED ";
            if(line.StartsWith(start,StringComparison.Ordinal))
            {
                if(started||!int.TryParse(line[start.Length..],out int pid)||pid<=0)throw new InvalidDataException("Invalid runtime start receipt");
                started=true;timeout.CancelAfter(Timeout.InfiniteTimeSpan);
                lock(job.Gate){if(!job.Cancel.IsCancellationRequested){if(job.PlayerWindow&&job.Launch is null)throw new InvalidDataException("Missing player launch receipt");
                    job.ReadyAtMs=job.Elapsed.ElapsedMilliseconds;
                    job.State="running";
                job.Timing=$" · 스냅샷 {job.CaptureMs}ms · 검사 {job.InspectionMs}ms · {(job.Published!=null?"기존 빌드 검증":"빌드")} 및 시작 {job.Elapsed.ElapsedMilliseconds-job.ApprovedMs}ms";
                job.Message=job.PlayerWindow?"별도 게임 창 실행 중":"Approved native desktop runtime";
                    job.LaunchReady.TrySetResult(job.PlayerWindow);}}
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
        bool cooperative=job.Invocation?.Tool.Declaration.FrameMode=="cooperative"&&args[0]=="--execute-home-context-snapshot";
        if(cooperative)args[0]="--execute-home-frame-context-snapshot";
        else if(job.Invocation?.Tool.Declaration.FrameMode!=null&&args[0]=="--execute-home-context-snapshot")
            args[0]="--execute-home-await-context-snapshot";
        if(job.Invocation is {} invocation&&args[0] is ("--execute-home-context-snapshot" or "--execute-home-frame-context-snapshot" or "--execute-home-await-context-snapshot")){
            invocation.Check();
            var units=job.Slot.ReadUnits(job,invocation,out bool verify,out job.UnitSource);
            invocation.Check();
            args=[..args,verify?"--check-private-units":"--private-units",units.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),JsonData.Digest(units)];
            input=units+input;
        }
        foreach(var arg in args)info.ArgumentList.Add(arg);
        if(job.PairedOutput!=null&&args[0] is ("--execute-home-runtime-export" or "--execute-home-fixed-export"))
            info.ArgumentList.Add("--linked-media");
        bool desktopBuild=args[0] is "--execute-home-run-snapshot" or "--execute-home-build-cache" or
            "--execute-home-run-snapshot-resources" or "--execute-home-run-snapshot-all-resources";
        info.Environment.Remove(GameProviders.Selected);
        if((desktopBuild||args[0]=="--execute-home-function-build-snapshot")&&
           job.Slot.State?.GamePublications(job.Revision,job.Target,job.Slot.Profile) is {} receipts)
            info.Environment[GameProviders.Selected]=receipts;
        if(desktopBuild&&job.ModsEnabled)info.ArgumentList.Add("--mods-enabled");
        // No home/project bearer token is placed in process arguments or env.
        foreach(string key in new[]{"TMPDIR","TEMP","TMP"})info.Environment[key]=args[1];
        info.Environment["DOTNET_CLI_USE_MSBUILD_SERVER"]="0";info.Environment["MSBUILDDISABLENODEREUSE"]="1";
        OwnedFrameControl.RemoveAmbient(info);RuntimeCheckpointLaunch.RemoveAmbient(info);
        if(desktopBuild&&CheckpointScope(job) is { } checkpoint)
        {
            if(checkpoint!=job.CheckpointIdentity||job.CheckpointBinding is null)throw new IOException("Exact approved runtime checkpoint scope required");
            RuntimeCheckpointLaunch.Apply(info,job.Slot.Project.RuntimeCheckpointRoot!,checkpoint,job.CheckpointBinding);
        }
        info.Environment.Remove(OverlayBuild.NativeReuse);
        if(job.BuildBasis!=null&&(desktopBuild||args[0]=="--execute-home-function-build-snapshot"||args[0]=="--execute-home-runtime-export"&&job.Published!=null))
            info.Environment[OverlayBuild.NativeReuse]=job.Published is {} link?JsonSerializer.Serialize(link):"capture";
        bool frame=job.Frame&&args[0] is "--execute-home-build-cache" or "--execute-home-run-snapshot" or "--execute-home-run-snapshot-resources" or "--execute-home-run-snapshot-all-resources" or "--execute-home-scene-experiment-snapshot";
        // Only confirmed, public game bindings cross the export boundary.
        // No player preferences, ownership token or editor session.
        if(job.Slot.Frames&&job.Scene==null&&job.Target is ("linux" or "windows")&&
           args[0] is ("--execute-home-runtime-export" or "--execute-home-fixed-export")&&
           job.Snapshot is {CanPlay:true,InputActions:{Length:<=32} bindings})
        {
            string? name=job.Plan?.Deployment?.Architecture=="x64"&&job.Target=="linux"?job.Plan.OutputName:null;
            info.Environment[DesktopPlayer.KeysVariable]=JsonSerializer.Serialize(new LocalRuntimePackage.PlayerRequest(bindings,name));
        }
        else if(job.Export&&job.Plan?.Deployment?.Architecture=="x64")
            throw new InvalidOperationException("Approved graphical player required");
        if(frame)
        {
            (job.PlayerLease??job.FrameOwner??throw new InvalidOperationException("Frame owner missing")).Apply(info);
            if(job.PlayerWindow)
            {
                if(job.Snapshot?.InputActions is not {Length:<=32} keys)throw new InvalidOperationException("No approved widget keys");
                info.Environment[DesktopPlayer.KeysVariable]=JsonSerializer.Serialize(new DesktopPlayer.Launch(keys,job.Preferences));
                if(input is not null)info.Environment[DesktopPlayer.LengthVariable]=input.Length.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(job.Cancel.Token);timeout.CancelAfter(TimeSpan.FromMinutes(4));
        using var process=Process.Start(info)??throw new IOException("Unable to start owned native build");
        bool stage=job.Stage&&args[0]=="--execute-home-run-snapshot";
        var stdout=stage?ReadStageOutput(job,process.StandardOutput):frame?ReadFrameOutput(job,process.StandardOutput,timeout):ReadBounded(process.StandardOutput,8*1024*1024);
        var stderr=ReadBounded(process.StandardError,256*1024);
        try
        {
            if(input is not null)await process.StandardInput.WriteAsync(input.AsMemory(),timeout.Token);
            if(cooperative){
                await process.StandardInput.WriteLineAsync();
                await process.StandardInput.FlushAsync(timeout.Token);
            }
            else if(stage){lock(job.Gate)job.StageInput=process.StandardInput;}
            else if(frame&&job.PlayerWindow)await process.StandardInput.FlushAsync(timeout.Token);
            else process.StandardInput.Close();
            var exit=process.WaitForExitAsync(timeout.Token);
            if((stage||frame)&&await Task.WhenAny(exit,stdout)==stdout&&stdout.IsFaulted)await stdout;
            await exit;
            var output=await stdout.WaitAsync(timeout.Token);var error=await stderr.WaitAsync(timeout.Token);
            return(process.ExitCode,output.Text,error.Text,output.Truncated||error.Truncated);
        }
        catch(OperationCanceledException)
        {
            if(cooperative&&!process.HasExited){
                try{
                    await process.StandardInput.WriteLineAsync("cancel");
                    process.StandardInput.Close();
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(6));
                }catch(Exception ex) when(ex is IOException or TimeoutException or InvalidOperationException){}
            }
            if(job.Invocation is {Tool.Declaration.FrameMode:not null} call){
                call.Termination=!process.HasExited?"runner-stop":process.ExitCode switch{
                    71=>"token-canceled",72=>"provider-canceled",73=>"faulted",0=>"completed-discarded",_=>"runner-failed"
                };
            }
            if(frame&&job.PlayerWindow&&!process.HasExited)
            {
                // Let Play close its socket and reap the native game before
                // falling back to a tree kill for a stuck runner.
                try
                {
                    process.StandardInput.Close();
                    if(job.LaunchReady.Task.IsCompletedSuccessfully)
                        await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(6));
                }
                catch(Exception ex) when(ex is IOException or TimeoutException){}
            }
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
        finally
        {
            if(frame&&job.PlayerWindow)job.RunnerExitMs=job.Elapsed.ElapsedMilliseconds;
            if(stage){lock(job.Gate){job.StageInput=null;job.RuntimePending=null;}}
        }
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
    void InspectOrApproveManaged(string id,string owner,string revision,string? requestedApproval)
    {
        if(!slots.TryGetValue(id,out var slot)||slot.State is not { } state||
            !long.TryParse(revision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected))
            throw new InvalidOperationException("Opened local project and exact current revision required");
        var pending=slot.PendingManaged;slot.PendingManaged=null;
        if(requestedApproval is not null&&(pending is null||pending.Candidate!=owner||pending.Revision!=expected||pending.Approval!=requestedApproval))
            throw new InvalidOperationException("Exact pending new managed pack approval required");
        var pack=state.InspectHomeManaged(expected,owner);
        string approval=JsonData.Digest(new{format="live-managed-pack-approval-v1",id,expected,owner,pack=pack.Encode(),slot.Project.Approval});
        if(requestedApproval is null)
        {
            slot.PendingManaged=new(owner,expected,approval);
            Console.WriteLine("HOME_PACK_INSPECT "+JsonSerializer.Serialize(new{project=id,owner,revision=expected,approval,kind="managed-empty",version=LiveManagedPack.Version},Web));
            Console.WriteLine("HOME_PACK_APPROVE_COMMAND approve-managed-pack "+id+" "+owner+" "+revision+" "+approval);
        }
        else
        {
            if(approval!=requestedApproval)throw new InvalidOperationException("Managed pack review differs");
            Console.WriteLine("HOME_PACK_COMMITTED "+JsonSerializer.Serialize(state.CreateHomeManaged(expected,owner),Web));
        }
    }
    void InspectOrApproveReusable(string id,string candidate,string revision,string? requestedApproval)
    {
        if(!slots.TryGetValue(id,out var slot)||slot.State is not { } state||
            !long.TryParse(revision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected)||
            slot.Project.ReusablePacks?.SingleOrDefault(pack=>pack.Id==candidate) is not { } package)
            throw new InvalidOperationException("Opened local project and explicitly host-selected reusable package required");
        var pending=slot.PendingReusable;slot.PendingReusable=null;
        if(requestedApproval is not null&&(pending is null||pending.Candidate!=candidate||pending.Revision!=expected||pending.Approval!=requestedApproval))
            throw new InvalidOperationException("Exact pending reusable registration approval required");
        var observed=state.InspectHomeReusable(expected,slot.Project.Store,package.Root,package.Digest);
        string approval=JsonData.Digest(new{format="reusable-pack-approval-v1",id,candidate,expected,package.Digest,observed.Authority,slot.Project.Approval});
        if(requestedApproval is null)
        {
            slot.PendingReusable=new(candidate,expected,approval);
            Console.WriteLine("HOME_PACK_INSPECT "+JsonSerializer.Serialize(new{project=id,candidate,revision=expected,approval,kind="reusable",
                selected=observed.Admission.Selected,parts=observed.Admission.Parts,ids=observed.Admission.Ids,
                assets=observed.Admission.Assets.Select(item=>new{item.Id,item.Name,item.Hash,item.Size}).ToArray()},Web));
            Console.WriteLine("HOME_PACK_APPROVE_COMMAND approve-reusable-pack "+id+" "+candidate+" "+revision+" "+approval);
        }
        else
        {
            if(approval!=requestedApproval)throw new InvalidOperationException("Observed reusable package changed since inspection");
            Console.WriteLine("HOME_PACK_COMMITTED "+JsonSerializer.Serialize(state.ImportHomeReusable(expected,observed.Snapshot),Web));
        }
    }
    void InspectOrApproveReusableRemoval(string id,string digest,string revision,string? requestedApproval)
    {
        if(!slots.TryGetValue(id,out var slot)||slot.State is not { } state||
            !Hex(digest)||!long.TryParse(revision,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long expected))
            throw new InvalidOperationException("Opened owner project and active receipt digest required");
        string key="remove:"+digest;
        var pending=slot.PendingReusable;slot.PendingReusable=null;
        if(requestedApproval is not null&&(pending is null||pending.Candidate!=key||pending.Revision!=expected||pending.Approval!=requestedApproval))
            throw new InvalidOperationException("Exact pending reusable removal approval required");
        var admission=state.InspectHomeReusableRemoval(expected,digest);
        string approval=JsonData.Digest(new{format="reusable-pack-removal-v1",id,expected,digest,slot.Project.Approval});
        if(requestedApproval is null)
        {
            slot.PendingReusable=new(key,expected,approval);
            Console.WriteLine("HOME_PACK_INSPECT "+JsonSerializer.Serialize(new{project=id,revision=expected,digest,approval,kind="reusable-removal",
                selected=admission.Selected,parts=admission.Parts,ids=admission.Ids,assets=admission.Assets.Select(item=>new{item.Id,item.Name,item.Hash,item.Size})},Web));
            Console.WriteLine("HOME_PACK_APPROVE_COMMAND approve-remove-reusable-pack "+id+" "+digest+" "+revision+" "+approval);
        }
        else
        {
            if(approval!=requestedApproval)throw new InvalidOperationException("Removal review differs");
            Console.WriteLine("HOME_PACK_COMMITTED "+JsonSerializer.Serialize(state.RemoveHomeReusable(expected,digest),Web));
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
                if(args is ["owner-pair",var selectedId,var ticket])PairOwner(selectedId,ticket);
                else if(args is ["owner-pair",var deskId,var deskTicket,"deploy"])PairOwner(deskId,deskTicket,true);
                else if(args is ["owner-lock",var lockId])PairOwner(lockId,null);
                else if(args is ["approve",var id,var digest])Approve(id,digest);
                else if(args is ["approve-direct",var directId,var directDigest])Approve(directId,directDigest,true);
                else if(args is ["stop",var job]&&jobs.TryGetValue(job,out var active))Stop(active);
                else if(args.Length>=1&&args[0] is "room" or "owner" or "invite" or "participant" or "participants")
                {
                    try
                    {
                        if(args.Length<2||!slots.TryGetValue(args[1],out var selected))
                            throw new InvalidOperationException("Selected creator project required");
                        object result;
                        if(args is ["owner",_,var key,"init-widget-v1" or "open-widget-v1",var declaration])
                        {
                            try{selected.Unlock(key,declaration,args[3]=="init-widget-v1");}
                            catch(Exception e) when(e is JsonException or FormatException or KeyNotFoundException){throw new InvalidDataException("Invalid widget template",e);}
                            result=new{project=selected.Project.Id,owner=true};
                        }
                        else if(args is ["owner",_,var secret])
                        {
                            selected.Unlock(secret);result=new{project=selected.Project.Id,owner=true};
                        }
                        else
                        {
                            if(!selected.Unlocked||selected.State is not { } projectState)
                                throw new InvalidOperationException("Creator proof required");
                            if(args is ["participants",_])result=projectState.Participants();
                            else if(args is ["room",_,"open" or "close"])result=projectState.Room(args[2],null);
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
                else if(args.Length is 4 or 5&&args[0] is "inspect-pack" or "approve-pack" or "inspect-reusable-pack" or "approve-reusable-pack" or "inspect-remove-reusable-pack" or "approve-remove-reusable-pack" or "inspect-managed-pack" or "approve-managed-pack")
                {
                    try
                    {
                        if(args[0]=="inspect-managed-pack"&&args.Length==4)InspectOrApproveManaged(args[1],args[2],args[3],null);
                        else if(args[0]=="approve-managed-pack"&&args.Length==5&&Hex(args[4]))InspectOrApproveManaged(args[1],args[2],args[3],args[4]);
                        else if(args[0]=="inspect-pack"&&args.Length==4)InspectOrApprovePack(args[1],args[2],args[3],null);
                        else if(args[0]=="approve-pack"&&args.Length==5&&Hex(args[4]))InspectOrApprovePack(args[1],args[2],args[3],args[4]);
                        else if(args[0]=="inspect-remove-reusable-pack"&&args.Length==4)InspectOrApproveReusableRemoval(args[1],args[2],args[3],null);
                        else if(args[0]=="approve-remove-reusable-pack"&&args.Length==5&&Hex(args[4]))InspectOrApproveReusableRemoval(args[1],args[2],args[3],args[4]);
                        else if(args[0]=="inspect-reusable-pack"&&args.Length==4)InspectOrApproveReusable(args[1],args[2],args[3],null);
                        else if(args[0]=="approve-reusable-pack"&&args.Length==5&&Hex(args[4]))InspectOrApproveReusable(args[1],args[2],args[3],args[4]);
                        else throw new InvalidOperationException("Exact pack inspection or approval command required");
                    }
                    catch(LiveManagedPackUncertainException error)
                    {Console.WriteLine("HOME_PACK_UNCERTAIN "+JsonSerializer.Serialize(new{reason=error.Message},Web));}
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
        home.participantTransport=lan;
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
                var route=Regex.Match(context.Request.Path.Value??"",@"\A/project/([a-z][a-z0-9-]{0,31})/(?:api/.*|private-draft-save\.js|press-input\.js|yogi-capture\.js)?\z",RegexOptions.CultureInvariant);
                if(lan is null||!lan.Accept(context)){context.Response.StatusCode=403;return;}
                // The invitation page imports these public UI assets from its origin.
                // Do not delegate /home, arbitrary static paths or any API to this list.
                bool script=HttpMethods.IsGet(context.Request.Method)&&
                    context.Request.Path.Value is "/editor-language.js" or "/editor-shortcuts.js" or "/editor-guide.js" or "/function-inputs.js" or "/editor-vocabulary.json" or "/helper-companion.js" or "/rig-view.js"&&
                    home.slots.Values.Any(s=>s.Project.LanEnabled&&s.State?.LanAvailable==true);
                if(!script&&(!route.Success||!home.slots.TryGetValue(route.Groups[1].Value,out var slot)||
                    !slot.Project.LanEnabled||slot.State?.LanAvailable!=true))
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
            if(context.Request.Path.StartsWithSegments("/home/cards")||context.Request.Path.StartsWithSegments("/home/view-packs"))
            {
                if(!home.Authorized(context)){context.Response.StatusCode=401;return;}
                long limit=context.Request.Path.StartsWithSegments("/home/view-packs")?768*1024:128*1024;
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
                long limit=context.Request.Path=="/home/resources/import"?6*1024*1024:context.Request.Path=="/home/resources/references/import"?800*1024:context.Request.Path=="/home/resources/content"?800*1024:
                    context.Request.Path=="/home/resources/layout"?6144:4096; // up to 64 files and 64 folder identities
                if(context.Request.ContentLength>limit){context.Response.StatusCode=413;return;}
                var feature=context.Features.Get<Microsoft.AspNetCore.Http.Features.IHttpMaxRequestBodySizeFeature>();
                if(feature is {IsReadOnly:false})feature.MaxRequestBodySize=limit;
            }
            context.Response.Headers.CacheControl="no-store";context.Response.Headers["Referrer-Policy"]="no-referrer";
            if(context.Request.Path=="/home/launch"||context.Request.Path=="/home/reveal-folder")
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
        app.MapGet("/editor-language.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-language.js"),"text/javascript"));
        app.MapGet("/editor-shortcuts.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-shortcuts.js"),"text/javascript"));
        app.MapGet("/helper-companion.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","helper-companion.js"),"text/javascript"));
        app.MapGet("/editor-guide.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-guide.js"),"text/javascript"));
        app.MapGet("/function-inputs.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","function-inputs.js"),"text/javascript"));
        app.MapGet("/rig-view.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","rig-view.js"),"text/javascript"));
        app.MapGet("/editor-vocabulary.json",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-vocabulary.json"),"application/json"));
        app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","project-home.html"),"text/html"));
        app.MapGet("/managed-documents/{**name}",(string? name)=>ManagedDocumentAssets.Get(name));
        app.MapGet("/run-output.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","run-output.js"),"text/javascript"));
        app.MapGet("/press-input.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","press-input.js"),"text/javascript"));
        app.MapGet("/home/catalog",(HttpContext c)=>home.Access(c,()=>Results.Json(new{key=home.catalogKey,agentConnectionsAvailable=home.agentConnections is not null,globalHelpersAvailable=home.globalHelperRoot is not null,homeCardsAvailable=home.homeCardsRoot is not null,projects=home.slots.Values.Select(slot=>new{id=slot.Project.Id,label=slot.Project.Label,
            creationPacks=slot.OffersViewPacks&&slot.Unlocked&&!Exists(slot.Project.Store)?ProjectViewPacks.Catalog(slot.Project.TemplateName!):null,template=slot.Project.TemplateName is not null,available=Exists(slot.Project.Store),opened=slot.State is not null,creatorLocked=!slot.Unlocked,localSupervision=slot.Project.LocalSupervision})})));
        app.MapGet("/home/cards",(HttpContext c)=>home.Access(c,home.ReadCards));
        app.MapPost("/home/cards/move",(HttpContext c,HomeCardLedger.MoveRequest request)=>home.Access(c,()=>home.MoveFavorite(request)));
        app.MapPost("/home/reveal-folder",(HttpContext c,OpenRequest request)=>home.Access(c,()=>home.RevealFolder(request)));
        app.MapPost("/home/cards/edit",(HttpContext c,HomeCardLedger.EditRequest request)=>home.Access(c,()=>home.EditCard(request)));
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
        app.MapPost("/home/mcp/document",(HttpContext c,LocalMcpBridge.VisitResponse reply)=>home.McpAccess(c,reply.Id,(bridge,slot,state)=>bridge.AnswerVisit(reply,state)));
        app.MapGet("/home/mcp/status",(HttpContext c,string id)=>home.McpAccess(c,id,(bridge,slot,state)=>bridge.HostStatus(id)));
        app.MapPost("/home/mcp/pack",(HttpContext c,LocalMcpBridge.PackDecision request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.OwnerPack(request)));
        app.MapPost("/home/mcp/media",(HttpContext c,LocalMcpBridge.MediaRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.OwnerMedia(request)));
        app.MapPost("/home/mcp/context-choices",(HttpContext c,OpenRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>state.ContextChoices()));
        app.MapPost("/home/mcp/grant",(HttpContext c,McpGrantRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.Grant(request.Id,slot.Project.Label,state,request.ReadOnly,request.ShareStatus,request.AllowActions,request.Minutes,request.Context,request.Additional)));
        app.MapPost("/home/mcp/helper",async (HttpContext c,LocalMcpBridge.ChannelRequest request)=>{
            if(request.Operation=="status"&&request.Since!=null&&home.mcp!=null&&home.Authorized(c))
                await home.mcp.WaitForDisplay(request,c.RequestAborted);
            return home.Access(c,()=>home.UseChannel(request));
        });
        app.MapPost("/home/mcp/chat",(HttpContext c,LocalMcpBridge.ChatRequest request)=>home.Access(c,()=>home.UseChatEditor(request)));
        app.MapPost("/home/mcp/view",(HttpContext c,LocalMcpBridge.ViewRequest request)=>home.Access(c,()=>home.UseEditor(request)));
        app.MapPost("/home/mcp/action",(HttpContext c,ActionDecision request)=>home.Access(c,()=>home.DecideAction(request)));
        app.MapPost("/home/mcp/revoke",(HttpContext c,OpenRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.Revoke(request.Id)));
        app.MapPost("/home/mcp/review",(HttpContext c,WorkerReviewRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.Review(request.Id,request.Task,request.Approve,request.Selected)));
        app.MapPost("/home/mcp/reject",(HttpContext c,McpRejectRequest request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.Reject(request.Id,request.Task)));
        app.MapPost("/home/supervision/open",(HttpContext c,OpenRequest request)=>home.Access(c,()=>home.StartSupervision(request)));
        app.MapGet("/home/supervision/status",(HttpContext c,string id)=>home.Access(c,()=>home.SupervisionStatus(id)));
        app.MapPost("/home/projection/maintain",(HttpContext c,ProjectionMaintenanceRequest request)=>home.Access(c,()=>home.MaintainProjection(request)));
        app.MapPost("/home/supervision/review",(HttpContext c,WorkerReviewRequest request)=>home.Access(c,()=>home.WorkerReview(request)));
        app.MapPost("/home/supervision/command",(HttpContext c,LocalSupervisionHost.Command request)=>home.Dispatch(c,request));
        app.MapPost("/home/open-new",(HttpContext c,OpenRequest request)=>home.Access(c,()=>home.Open(request,true)));
        app.MapGet("/home/resources/references",(HttpContext c,string id)=>home.Access(c,()=>home.ResourceAccess(id,state=>state.ListProjectReferences())));
        app.MapPost("/home/resources/references/import",(HttpContext c,ManagedResourceLedger.ImportRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.RegisterProjectReference(request))));
        app.MapPost("/home/resources/references/read",(HttpContext c,ManagedResourceLedger.ReadRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ReadProjectReference(request))));
        app.MapPost("/home/resources/references/layout",(HttpContext c,ManagedResourceLedger.LayoutRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ChangeProjectReference(request))));
        app.MapGet("/home/resources",(HttpContext c,string id)=>home.Access(c,()=>home.ResourceAccess(id,state=>state.LoadResources())));
        app.MapPost("/home/resources/import",(HttpContext c,ManagedResourceLedger.ImportRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ImportResource(request))));
        app.MapPost("/home/resources/layout",(HttpContext c,ManagedResourceLedger.LayoutRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ChangeResourceLayout(request))));
        app.MapPost("/home/resources/content",(HttpContext c,ManagedResourceLedger.ContentRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ChangeResourceContent(request))));
        app.MapPost("/home/resources/read",(HttpContext c,ManagedResourceLedger.ReadRequest request)=>home.Access(c,()=>home.ResourceAccess(request.Id,state=>state.ReadResource(request))));
        app.MapPost("/home/participants/invite",(HttpContext c,ViewerInvite request)=>home.Access(c,()=>home.ViewerInvitation(c,request)));
        app.MapPost("/home/participants/change",(HttpContext c,ParticipantChangeRequest request)=>home.Access(c,()=>home.ChangeParticipant(request)));
        app.MapGet("/home/participants",(HttpContext c,string id)=>home.Access(c,()=>home.ResourceAccess(id,state=>state.Participants())));
        app.MapGet("/home/participants/catalog",(HttpContext c,string id)=>home.Access(c,()=>home.ResourceAccess(id,state=>state.ContentTree())));
        app.MapPost("/home/participants/delegate",(HttpContext c,TargetCollaborationProbe.Delegation request)=>home.Access(c,()=>
        {
            lock(home.supervisionGate)
            {
                if(request.Id==null||!home.slots.TryGetValue(request.Id,out var slot)||!slot.Unlocked||slot.State is not {} state||
                   !home.supervisors.TryGetValue(request.Id,out var host))return Results.StatusCode(403);
                return state.ResolveDelegate(host,request);
            }
        }));
        app.MapPost("/home/participants/content",(HttpContext c,TargetCollaborationProbe.ContentEdit request)=>home.Access(c,()=>
            home.ResourceAccess(request.Id,state=>state.SetContent(request))));
        app.MapPost("/home/participants/assignment",(HttpContext c,TargetCollaborationProbe.Assignment request)=>home.Access(c,()=>
            home.ResourceAccess(request.Id,state=>state.Assign(request))));
        app.MapPost("/home/participants/groups",(HttpContext c,DirectoryRequest request)=>home.Access(c,()=>
            home.ResourceAccess(request.Id,state=>state.SetDirectory(request.Version,request.Groups))));
        IResult Resolutions(string id,TargetCollaborationProbe.ResolutionEdit? edit=null)
        {
            if(id is null||!home.slots.TryGetValue(id,out var slot)||!slot.Unlocked||slot.State is not {} state)
                return Results.StatusCode(403);
            return state.HomeResolutions(edit);
        }
        app.MapGet("/home/resolutions",(HttpContext c,string id)=>home.Access(c,()=>Resolutions(id)));
        app.MapPost("/home/resolutions",(HttpContext c,TargetCollaborationProbe.ResolutionEdit edit)=>home.Access(c,()=>Resolutions(edit.Id,edit)));
        // Only already-open owner slots. A catalog read must never initialize a store,
        // inspect an import root, or imply that a registered dependency is editable.
        app.MapPost("/home/view-packs",(HttpContext c,ViewPackRequest r)=>home.Access(c,()=>{
            if(r.Id==null||!home.slots.TryGetValue(r.Id,out var slot)||!slot.Unlocked||!slot.Project.LocalSupervision||
               slot.Project.LanEnabled||slot.State is not {McpAvailable:true} state)return Results.NotFound();
            try{
                if(r.View!=null&&r.Bytes==null&&r.Digest==null)return Results.Json(state.ExportEditorPack(r.Revision,r.View,slot.OwnerImage,slot.Profile));
                if(r.View==null&&r.Bytes!=null)return Results.Json(state.InstallEditorPack(r.Revision,r.Bytes,r.Digest,slot.Profile));
                return Results.BadRequest();
            }catch(Exception error)when(error is JsonException or FormatException or NotSupportedException or OverflowException){
                return Results.BadRequest(new{error="팩 형식을 확인하세요."});
            }
        }));
        app.MapGet("/home/pack-list",(HttpContext c,string id)=>home.Access(c,()=>{
            if(!home.slots.TryGetValue(id,out var slot)||!slot.Unlocked||
                slot.State is not { } state||state.HomeSettings(slot.Project.ConfigurationPack) is not { } settings)return Results.NotFound();
            var owners=state.HomeCreationOwners();
            var managed=(settings.ManagedPacks??"").Split(',',StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal);
            bool CanCreate(HomeProjectSettings.Pack pack)=>pack.Registered&&pack.Direct&&settings.ManagedAuthoring&&
                managed.Contains(pack.Namespace)&&owners.Allowed.Contains(pack.Namespace);
            return Results.Json(new{
                settings.ConfigurationVersion,
                editors=slot.Project.LocalSupervision&&!slot.Project.LanEnabled&&state.McpAvailable?state.EditorExports():null,
                packs=settings.Packs.Select(p=>new{p.Namespace,p.Version,p.Description,p.Registered,p.Required,p.Direct,
                    target=p.ActiveTargetMappings is {Length:>0},managed=p.Registered&&managed.Contains(p.Namespace),
                    canCreate=CanCreate(p),firstPair=CanCreate(p)&&p.Declarations.Length==0&&owners.Empty.Contains(p.Namespace)}),
                local=(slot.Project.LocalPacks??[]).Select(p=>p.Id),
                reusable=(slot.Project.ReusablePacks??[]).Select(p=>p.Id)
            });
        }));
        app.MapPost("/home/platforms/check",(HttpContext c,PlanCheck request)=>home.Access(c,()=>home.CheckPlan(request)));
        app.MapGet("/home/platforms",(HttpContext c,string id)=>home.Access(c,()=>home.slots.TryGetValue(id,out var slot)&&slot.Unlocked&&slot.State is {} state?Results.Json(state.Platforms()):Results.NotFound()));
        app.MapPost("/home/mcp/platform",(HttpContext c,LocalMcpBridge.PlatformReview request)=>home.McpAccess(c,request.Id,(bridge,slot,state)=>bridge.DecidePlatform(request)));
        app.MapGet("/home/settings",(HttpContext c,string id)=>home.Access(c,()=>home.slots.TryGetValue(id,out var slot)&&slot.State?.HomeSettings(slot.Project.ConfigurationPack) is { } settings?Results.Json(settings):Results.NotFound()));
        app.MapGet("/home/scene-experiment",(HttpContext c,string id)=>home.Access(c,()=>home.slots.TryGetValue(id,out var slot)&&
            slot.State is { } state&&slot.Project.Experiment is { } settings?Results.Json(state.HomeSceneCatalog(settings)):Results.NotFound()));
        app.MapPost("/home/run",(HttpContext c,RunRequest request)=>home.Access(c,()=>home.RequestRun(request,preferences:request.PlayerWindow?home.ViewScope(c,request.Id):null)));
        app.MapPost("/home/shortcuts",(HttpContext c,ShortcutRequest request)=>home.Access(c,()=>home.Shortcuts(c,request)));
        app.MapPost("/home/run-presets",(HttpContext c,RunPresets.Request request)=>home.Access(c,()=>RunPresets.Access(home.ViewScope(c,request.Project),request)));
        app.MapGet("/home/log",(HttpContext c,string job)=>home.Access(c,()=>home.jobs.TryGetValue(job,out var found)?Results.Json(found.Info(true)):Results.NotFound()));
        app.MapPost("/home/stage",(HttpContext c,StageRequest request)=>home.Access(c,()=>home.StageControl(request)));
        app.MapPost("/home/surface/resize",(HttpContext c,ResizeRequest request)=>home.Access(c,()=>home.ResizeSurface(request)));
        app.MapGet("/home/surface",(HttpContext c,string job,string epoch,string? cursor)=>home.Access(c,()=>home.RunOutput(job,epoch,cursor??"","surface")));
        app.MapGet("/home/audio",(HttpContext c,string job,string epoch,string? cursor)=>home.Access(c,()=>home.RunOutput(job,epoch,cursor??"","audio")));
        app.MapPost("/home/frame",(HttpContext c,FrameRequest request)=>home.Access(c,()=>home.FrameControl(request)));
        app.MapPost("/home/scene-input",(HttpContext c,SceneInputRequest request)=>home.SceneInput(c,request));
        app.MapPost("/home/player-window",(HttpContext c,StopRequest request)=>home.PlayerWindow(c,request));
        app.MapPost("/home/stop",(HttpContext c,StopRequest request)=>home.Access(c,()=>{if(request.Job is null||!home.jobs.TryGetValue(request.Job,out var job))return Results.NotFound();Stop(job);return Results.Ok();}));
        TargetCollaborationProbe.MapHomeRoutes(app,id=>home.slots.GetValueOrDefault(id)?.State);
        await using(app)
        {
            // Do not publish/open a URL until the loopback bind succeeds.
            double saveDispatchPrepareMs=TargetCollaborationProbe.PrepareSaveDispatch();
            // End display and client waits before Kestrel drains HTTP requests.
            using var shutdownLease=app.Lifetime.ApplicationStopping.Register(()=>home.mcp?.BeginShutdown());
            await app.StartAsync();
            Console.WriteLine("HOME_READY "+JsonSerializer.Serialize(new{port,token=home.token,saveDispatchPrepareMs}));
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
        globalStore?.Dispose();homeCards?.Dispose();
        if(agentConnections is not null)await agentConnections.DisposeAsync();
        if(mcp is not null)await mcp.DisposeAsync();
        foreach(var slot in slots.Values)slot.Dispose();
        foreach(var job in jobs.Values)job.Cancel.Dispose();
        shutdown.Dispose();
    }
}
