using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Legacy;

// Keep a one-shot Action worker out of the web server's large async startup path.
if(args is ["--execute-home-context-snapshot" or "--execute-home-frame-context-snapshot" or "--execute-home-await-context-snapshot",var contextStore,var contextRevision,var contextApproval,var contextTarget,var contextSnapshot,var contextSource,var contextDigest,.. var unitHeader]&&
    long.TryParse(contextRevision,out long contextRev)&&contextRev>=0)
{
    var started=System.Diagnostics.Stopwatch.StartNew();
    ActionUnits.Packet? packet=null;
    Task<(string Stamp,long Ms,ActionUnits.Attestation Evidence)>? compiler=null;
    if(unitHeader.Length!=0){
        if(unitHeader is not ["--private-units" or "--check-private-units",var size,var digest]||
           !int.TryParse(size,out var count)||count is <2 or >ActionUnits.WireLimit)
            throw new InvalidDataException("Invalid private compilation header");
        char[] text=new char[count];
        if(Console.In.ReadBlock(text,0,count)!=count||Confectory.Core.JsonData.Digest(new string(text))!=digest)
            throw new InvalidDataException("Private compiler units changed");
        // Hint only. Never load user code, read input values or cache a grant on this task.
        // The signed-off invocation still has to match the full descriptor below.
        if(unitHeader[0]=="--check-private-units")
            compiler=Task.Run(() => {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                var proof=new ActionUnits.Attestation();
                return (proof.CompilerStamp(),watch.ElapsedMilliseconds,proof);
            });
        packet=text.AsSpan().SequenceEqual(ActionUnits.EmptyPacket)
            ?new([],null):JsonSerializer.Deserialize<ActionUnits.Packet>(new string(text))??throw new InvalidDataException();
        ActionUnits.Check(packet.Units);
    }
    using var lifetime=new CancellationTokenSource();
    var buffer=new char[16385];int length=0;
    if(args[0]=="--execute-home-frame-context-snapshot"){
        while(length<buffer.Length){
            int ch=Console.In.Read();
            if(ch<0)throw new EndOfStreamException();
            if(ch=='\n')break;
            buffer[length++]=(char)ch;
        }
        _=Task.Run(()=>{
            if(Console.In.ReadLine() is null or "cancel")
                try{lifetime.Cancel();}catch(ObjectDisposedException){}
        });
    }else length=Console.In.ReadBlock(buffer,0,buffer.Length);
    if(length>16384)throw new InvalidDataException("Context request exceeds limit");
    var context=JsonSerializer.Deserialize<ContextInvocation>(new string(buffer,0,length),new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ??throw new InvalidDataException("Context invocation required");
    if(Confectory.Core.JsonData.Digest(context)!=contextDigest)throw new InvalidDataException("Context approval binding differs");
    var decodedMs=started.ElapsedMilliseconds;
    try{
        if(compiler!=null){
            if(packet?.Prepared==null)throw new InvalidDataException("Missing private descriptor");
            if(OverlayBuild.TryPrivateDispatch(contextStore,contextRev,contextApproval,contextTarget,contextSnapshot,
                contextSource=="-"?null:contextSource,context,packet,compiler,started,decodedMs,lifetime.Token))return;
        }
        OverlayBuild.Reconstruct(contextStore,contextRev,contextApproval,true,contextTarget,contextSource=="-"?null:contextSource,contextSnapshot,context,frameCancellation:lifetime.Token,actionUnits:packet?.Units,decodedMs:decodedMs);
    }catch(System.Reflection.TargetInvocationException error) when(args[0]!="--execute-home-context-snapshot"){
        Environment.ExitCode=error.InnerException is OperationCanceledException canceled
            ?lifetime.IsCancellationRequested&&canceled.CancellationToken==lifetime.Token?71:72
            :73;
    }
    return;
}

await RunHost(args);

static async Task RunHost(string[] args)
{
// Loopback-only synthetic collaboration and explicitly selected sample execution.
if(args is ["--prepare-element-view",var elementViewOutput])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeElementViewBundle.Prepare(elementViewOutput)));return;
}
if(args is ["--verify-element-view",var elementViewBundle,var elementViewDigest])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeElementViewBundle.Inspect(elementViewBundle,elementViewDigest)));return;
}
if(args is ["--inspect-module-renderer",var rendererPack,var rendererModule])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeElementViewBundle.InspectModule(rendererPack,rendererModule)));return;
}
if(args is ["--prepare-module-renderer",var renderPack,var renderModule,var renderApproval,var renderOutput])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeElementViewBundle.PrepareModule(renderPack,renderModule,renderApproval,renderOutput)));return;
}
if(args is ["--prepare-workspace3d"])
{
    Console.WriteLine(JsonSerializer.Serialize(await NativeWorkspaceBundle.Prepare()));return;
}
if(args is ["--verify-workspace3d-bundle",var fixedBundle])
{
    Console.WriteLine(JsonSerializer.Serialize(NativeWorkspaceBundle.Inspect(fixedBundle)));return;
}
if(args is ["--owned-codex-chat-peer",..var peerFlags])
{
    OfflineCodexChat.Peer(peerFlags);return;
}
if(args is ["--agent-offline-fixture",var offlineMode,var offlineAction])
{
    await AgentOfflineProbe.Fixture(offlineMode,offlineAction);return;
}
if(args is ["--local-global-helper-sidecar",var globalWork,var globalStore])
{LocalSupervisionSidecar.RunGlobal(globalWork,globalStore);return;}
if(args is ["--local-supervision-sidecar",var nativeWork,var nativeStore,var nativeProject])
{
    LocalSupervisionSidecar.Run(nativeWork,nativeStore,nativeProject);
    return;
}
if(args.FirstOrDefault()=="--launch-local-editor")
{
    if(args.Length is not (4 or 5)||!int.TryParse(args[2],out int launchPort)||launchPort is <1024 or >65535||
        args.Length==5&&args[4]!="--no-browser")
        throw new ArgumentException("Usage: --launch-local-editor CATALOG PORT PROJECT_ID [--no-browser]");
    await LocalProjectHome.Run(args[1],launchPort,args[3],openBrowser:args.Length==4);return;
}
if(args is ["--local-project-home",var homeConfig,var homePort]&&int.TryParse(homePort,out int localHomePort)&&localHomePort is >=1024 and <=65535)
{
    await LocalProjectHome.Run(homeConfig,localHomePort);
    return;
}
if(args is ["--inspect-home-data-snapshot",var dataStore,var dataRevision,var dataApproval,var dataSnapshot]&&long.TryParse(dataRevision,out long dataConfirmed)&&dataConfirmed>=0)
{
    OverlayBuild.InspectClosedHome(dataStore,dataConfirmed,dataApproval,dataSnapshot);return;
}
if(args is ["--inspect-home-run-snapshot",var inspectStore,var inspectRevision,var inspectApproval,var inspectSnapshot]&&long.TryParse(inspectRevision,out long inspected)&&inspected>=0)
{
    OverlayBuild.InspectAuthored(inspectStore,inspected,inspectApproval,inspectSnapshot);
    return;
}
if(args is ["--execute-home-function-build-snapshot",var fnStore,var fnRevision,var fnApproval,var fnTarget,var fnMode,var fnSnapshot,var fnSource,var fnRoot,var fnDigest]&&
    long.TryParse(fnRevision,out long fnRev)&&fnRev>=0&&fnMode is "build" or "run")
{
    if(fnRoot=="-"&&fnDigest!="-")throw new InvalidDataException("Function Build cache receipt without cache");
    OverlayBuild.Reconstruct(fnStore,fnRev,fnApproval,fnMode=="run",fnTarget,fnSource=="-"?null:fnSource,fnSnapshot,
        packCache:fnRoot=="-"?null:new(fnRoot,fnDigest=="-"?null:fnDigest),developmentFunctions:true);
    return;
}
if(args is ["--check-home-node-snapshot",var nodeStore,var nodeRevision,var nodeApproval,var nodeSnapshot,var nodeSource,var nodeDigest]&&
    long.TryParse(nodeRevision,out long nodeRev)&&nodeRev>=0)
{
    var input=new char[8193];int count=Console.In.ReadBlock(input,0,input.Length);
    if(count==input.Length||JsonSerializer.Deserialize<WorkerNodeCheck>(new string(input,0,count),new JsonSerializerOptions(JsonSerializerDefaults.Web)) is not { } check||
        check.BuildRevision!=nodeRev||!check.Field.StartsWith("node:",StringComparison.Ordinal)||Confectory.Core.JsonData.Digest(check)!=nodeDigest)
        throw new InvalidDataException("Exact confirmed node check required");
    OverlayBuild.Reconstruct(nodeStore,nodeRev,nodeApproval,false,"portable",nodeSource=="-"?null:nodeSource,nodeSnapshot,nodeCheck:check);
    return;
}
// This optional flag belongs exclusively to approved desktop snapshot builds.
bool homeModsEnabled=args is ["--execute-home-build-cache" or "--execute-home-run-snapshot" or
    "--execute-home-run-snapshot-resources" or "--execute-home-run-snapshot-all-resources", .., "--mods-enabled"];
if(homeModsEnabled)args=args[..^1];
if(args is ["--execute-home-build-cache",var cacheStore,var cacheRevision,var cacheApproval,var cacheTarget,var cacheMode,var cacheSnapshot,var cacheSource,var cacheRoot,var cacheDigest]&&
    long.TryParse(cacheRevision,out long cacheRev)&&cacheRev>=0&&cacheMode is "build" or "run" or "frame")
{
    OverlayBuild.Reconstruct(cacheStore,cacheRev,cacheApproval,cacheMode!="build",cacheTarget,cacheSource=="-"?null:cacheSource,cacheSnapshot,
        interactiveFrame:cacheMode=="frame",packCache:new(cacheRoot,cacheDigest=="-"?null:cacheDigest),modsEnabled:homeModsEnabled);
    return;
}
if(args is ["--execute-home-run-snapshot",var executeStore,var executeRevision,var executeApproval,var executeTarget,var executeMode,var executeSnapshot,var executeSource]&&
    long.TryParse(executeRevision,out long executing)&&executing>=0&&executeMode is "build" or "run" or "stage" or "frame")
{
    OverlayBuild.Reconstruct(executeStore,executing,executeApproval,executeMode!="build",executeTarget,executeSource=="-"?null:executeSource,executeSnapshot,interactiveStage:executeMode=="stage",interactiveFrame:executeMode=="frame",modsEnabled:homeModsEnabled);
    return;
}
if(args is [var resourceCommand,var pictureStore,var pictureRevision,var pictureApproval,var pictureTarget,var pictureMode,var pictureSnapshot,var pictureSource,var pictureResourceRevision,var pictureDigest,.. var unitArgs]&&(resourceCommand is "--execute-home-run-snapshot-resources" or "--execute-home-run-snapshot-all-resources")&&
    long.TryParse(pictureRevision,out long pictureRev)&&pictureRev>=0&&long.TryParse(pictureResourceRevision,out long pictureResources)&&pictureResources>=0&&pictureMode is "build" or "run" or "frame")
{
    ApprovedPackBuildCache.Request? units=unitArgs switch
    {
        [] or ["-","-"]=>null,
        [var pictureUnitRoot,var digest] when pictureUnitRoot!="-" => new(pictureUnitRoot,digest=="-"?null:digest),
        _=>throw new InvalidDataException("Invalid resource compiler cache")
    };
    // Play keeps stdin for lifetime control after the detached snapshot.
    var buffer=new char[6*1024*1024+1];
    int count=buffer.Length;
    if(pictureMode=="frame"&&Environment.GetEnvironmentVariable(DesktopPlayer.LengthVariable) is {} size&&
       (!int.TryParse(size,out count)||count<=0||count>=buffer.Length))throw new InvalidDataException("Invalid Play resource length");
    int length=Console.In.ReadBlock(buffer,0,count);
    if(count!=buffer.Length&&length!=count)throw new EndOfStreamException("Incomplete Play resource snapshot");
    if(length>=buffer.Length)throw new InvalidDataException("Resource snapshot exceeds limit");
    var resources=JsonSerializer.Deserialize<ManagedResourceLedger.ExportCopy>(new string(buffer,0,length),new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ??throw new InvalidDataException("Resource snapshot required");
    if(resources.Revision!=pictureResources||Confectory.Core.JsonData.Digest(resources)!=pictureDigest)
        throw new InvalidDataException("Exact approved resource snapshot required");
    OverlayBuild.Reconstruct(pictureStore,pictureRev,pictureApproval,pictureMode!="build",pictureTarget,pictureSource=="-"?null:pictureSource,pictureSnapshot,
        resourceRevision:pictureResources,approvedResources:resources,packCache:units,interactiveFrame:pictureMode=="frame",allApprovedResources:resourceCommand=="--execute-home-run-snapshot-all-resources",modsEnabled:homeModsEnabled);
    return;
}
ApprovedPackBuildCache.Request? publicationCache=null;
bool linkedExport=args is ["--execute-home-runtime-export" or "--execute-home-fixed-export", .., "--linked-media"];
if(linkedExport)args=args[..^1];
if(args is ["--execute-home-runtime-export" or "--execute-home-fixed-export", .., "--publication-cache",var publicationRoot,var publicationDigest]&&args.Length==13)
{
    publicationCache=new(publicationRoot,publicationDigest=="-"?null:publicationDigest);
    args=args[..^3];
}
if(args is [var exportCommand,var exportSnapshot,var exportRevision,var exportApproval,var exportTarget,var exportSnapshotDigest,var exportSource,var exportResourceRevision,var exportResourceDigest,var exportDestination]&&
    exportCommand is "--execute-home-runtime-export" or "--execute-home-fixed-export" or "--execute-home-source-export"&&long.TryParse(exportRevision,out long exportRev)&&exportRev>=0&&long.TryParse(exportResourceRevision,out long exportResources)&&exportResources>=0)
{
    // Local owned child stdin only. Never accepts resource bytes via an
    // HTTP request or browser-provided path.
    var buffer=new char[6*1024*1024+1];int length=Console.In.ReadBlock(buffer,0,buffer.Length);
    if(length>=buffer.Length)throw new InvalidDataException("Resource snapshot exceeds limit");
    var resources=JsonSerializer.Deserialize<ManagedResourceLedger.ExportCopy>(new string(buffer,0,length),new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ??throw new InvalidDataException("Resource snapshot required");
    if(resources.Revision!=exportResources||Confectory.Core.JsonData.Digest(resources)!=exportResourceDigest)
        throw new InvalidDataException("Exact approved resource snapshot required");
    OverlayBuild.Reconstruct(exportSnapshot,exportRev,exportApproval,false,exportTarget,exportSource=="-"?null:exportSource,exportSnapshotDigest,
        resourceRevision:exportResources,runtimeDirectory:exportCommand!="--execute-home-source-export"?exportDestination:null,
        packageDirectory:exportCommand=="--execute-home-source-export"?exportDestination:null,approvedResources:resources,
        packCache:publicationCache,linkedExport:linkedExport,fixedApplication:exportCommand=="--execute-home-fixed-export");
    return;
}
if(args is ["--execute-home-scene-experiment-snapshot",var sceneStore,var sceneRevision,var sceneApproval,var sceneTarget,var sceneSnapshot,var sceneSource,var sceneDigest,var sceneMode,var sceneOutput]&&
    long.TryParse(sceneRevision,out long sceneRev)&&sceneRev>=0&&sceneMode is "run" or "export")
{
    var buffer=new char[6*1024*1024+1];int length=Console.In.ReadBlock(buffer,0,buffer.Length);
    if(length>=buffer.Length)throw new InvalidDataException("Scene experiment snapshot exceeds limit");
    var request=JsonSerializer.Deserialize<SceneExperiment.Request>(new string(buffer,0,length),new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ??throw new InvalidDataException("Scene experiment request required");
    if(request.Plan is null||request.Plan.Revision!=sceneRev||Confectory.Core.JsonData.Digest(request)!=sceneDigest||
        (sceneMode=="export"?(sceneOutput=="-"||request.Resources is null):sceneOutput!="-"))
        throw new InvalidDataException("Exact owned scene experiment approval required");
    OverlayBuild.Reconstruct(sceneStore,sceneRev,sceneApproval,sceneMode=="run",sceneTarget,sceneSource=="-"?null:sceneSource,sceneSnapshot,
        resourceRevision:request.Resources?.Revision,approvedResources:request.Resources,runtimeDirectory:sceneMode=="export"?sceneOutput:null,
        interactiveFrame:sceneMode=="run",scenePlan:request.Plan,sceneCache:request.Reuse);
    return;
}
if(args is ["--execute-home-comparison-case",var comparisonRoot,var comparisonLabel,var comparisonCaseDigest])
{
    ContextExperimentCase.Run(comparisonRoot,comparisonLabel,comparisonCaseDigest);return;
}
if(args is ["--execute-home-comparison-snapshot",var compareStore,var compareRevision,var compareApproval,var compareTarget,var compareSnapshot,var compareSource,var compareDigest]&&
    long.TryParse(compareRevision,out long compareRev)&&compareRev>=0)
{
    var buffer=new char[65537];int length=Console.In.ReadBlock(buffer,0,buffer.Length);
    if(length>65536)throw new InvalidDataException("Comparison request exceeds limit");
    var request=JsonSerializer.Deserialize<ContextComparisonRequest>(new string(buffer,0,length),new JsonSerializerOptions(JsonSerializerDefaults.Web))
        ??throw new InvalidDataException("Comparison request required");
    var comparison=request.Comparison;
    if(comparison is null||comparison.A is null||comparison.B is null||!ContextComparison.Same(comparison.A,comparison.B)||Confectory.Core.JsonData.Digest(request)!=compareDigest)
        throw new InvalidDataException("Exact comparison approval binding differs");
    OverlayBuild.Reconstruct(compareStore,compareRev,compareApproval,true,compareTarget,compareSource=="-"?null:compareSource,compareSnapshot,comparison.A,compareWith:comparison.B,comparisonCache:request.Reuse);
    return;
}
if(args is ["--import-reusable-native-registration-resources",var importStore,var importApproval,var importPackage,var importReceipt,var importRevisionText])
{
    if(!long.TryParse(importRevisionText,out long importRevision)||importRevision<0)throw new ArgumentException("Exact consumer resource revision required");
    OverlayBuild.ImportReusableRegistration(importStore,importApproval,importPackage,importReceipt,importRevision);return;
}
if(args is ["--verify-reusable-native-registration-resources",var resourceConsumerStore,var resourceConsumerApproval,var resourcePackageRoot,var resourceReceiptDigest,var consumerResourceText])
{
    if(!long.TryParse(consumerResourceText,out long consumerResources)||consumerResources<0)throw new ArgumentException("Exact consumer resource revision required");
    OverlayBuild.VerifyReusableRegistration(resourceConsumerStore,resourceConsumerApproval,resourcePackageRoot,resourceReceiptDigest,consumerResources);return;
}
if(args is ["--export-reusable-native-pack-resources",var resourceStore,var resourceProjectText,var resourceRevText,var resourceApproval,var resourceSourceApproval,var resourceSelected,var resourceDestination])
{
    if(!long.TryParse(resourceProjectText,out long resourceProjectRevision)||resourceProjectRevision<0||
        !long.TryParse(resourceRevText,out long resourceRevision)||resourceRevision<0)throw new ArgumentException("Exact project and resource revisions required");
    OverlayBuild.Reconstruct(resourceStore,resourceProjectRevision,resourceApproval,execute:false,target:"portable",
        sourceApproval:resourceSourceApproval=="-"?null:resourceSourceApproval,packExportDirectory:resourceDestination,packNamespace:resourceSelected,resourceRevision:resourceRevision);
    return;
}
if(args is ["--verify-reusable-native-registration",var consumerStore,var consumerApproval,var packageRoot,var receiptDigest])
{
    OverlayBuild.VerifyReusableRegistration(consumerStore,consumerApproval,packageRoot,receiptDigest);return;
}
if(args.FirstOrDefault()=="--export-reusable-native-pack")
{
    if(args is not [_,var exportStore,var revisionText,var approval,var sourceApproval,var selected,var destination]||
        !long.TryParse(revisionText,out long revision)||revision<0)
        throw new ArgumentException("Usage: --export-reusable-native-pack STORE REVISION APPROVAL SOURCE_APPROVAL_OR_DASH MANAGED_NAMESPACE NEW_DIRECTORY");
    OverlayBuild.Reconstruct(exportStore,revision,approval,execute:false,target:"portable",sourceApproval:sourceApproval=="-"?null:sourceApproval,
        packExportDirectory:destination,packNamespace:selected);
    return;
}
if(args.FirstOrDefault()=="--export-local-editor-package")
{
    if(args is not [_,var exportStore,var revisionText,var resourceText,var approval,var sourceApproval,var destination]||
        !long.TryParse(revisionText,out long revision)||revision<0||!long.TryParse(resourceText,out long resourceRevision)||resourceRevision<0)
        throw new ArgumentException("Usage: --export-local-editor-package STORE REVISION RESOURCE_REVISION APPROVAL SOURCE_APPROVAL_OR_DASH NEW_DIRECTORY");
    OverlayBuild.Reconstruct(exportStore,revision,approval,execute:false,target:"portable",sourceApproval:sourceApproval=="-"?null:sourceApproval,packageDirectory:destination,resourceRevision:resourceRevision);
    return;
}
if(args.FirstOrDefault()=="--export-local-editor-package-legacy-resources")
{
    if(args is not [_,var store,var revisionText,var approval,var sourceApproval,var manifest,var digest,var destination]||
        !long.TryParse(revisionText,out long revision)||revision<0)throw new ArgumentException("Usage: --export-local-editor-package-legacy-resources STORE REVISION APPROVAL SOURCE_APPROVAL_OR_DASH LEGACY_MANIFEST RESOURCE_DIGEST NEW_DIRECTORY");
    OverlayBuild.Reconstruct(store,revision,approval,execute:false,sourceApproval:sourceApproval=="-"?null:sourceApproval,packageDirectory:destination,resourceRevision:0,legacyResources:new(manifest,digest));
    return;
}
if(args.FirstOrDefault() is "--export-local-runtime" or "--export-local-runtime-fixed")
{
    if(args is not [_,var store,var revisionText,var resourceText,var approval,var target,var sourceApproval,var destination]||
        !long.TryParse(revisionText,out long revision)||revision<0||!long.TryParse(resourceText,out long resourceRevision)||resourceRevision<0)
        throw new ArgumentException("Usage: --export-local-runtime[-fixed] STORE REVISION RESOURCE_REVISION APPROVAL TARGET SOURCE_APPROVAL_OR_DASH NEW_DIRECTORY");
    OverlayBuild.Reconstruct(store,revision,approval,execute:false,target:target,sourceApproval:sourceApproval=="-"?null:sourceApproval,runtimeDirectory:destination,resourceRevision:resourceRevision,fixedApplication:args[0]=="--export-local-runtime-fixed");
    return;
}
if(args.FirstOrDefault()=="--restore-local-editor-package")
{
    if(args.Length is not (4 or 5))throw new ArgumentException("Usage: --restore-local-editor-package PACKAGE EXACT_DIGEST NEW_DIRECTORY [EMPTY_MANAGED_PACK_NAMESPACE]");
    LocalEditorPackage.Restore(args[1],args[2],args[3],args.Length==5?args[4]:null);return;
}
if(args.FirstOrDefault() is "--inspect-home-registration" or "--register-home-project")
{
    bool inspect=args[0]=="--inspect-home-registration";
    int count=inspect?7:8;
    bool frame=args.Length==count+1&&args[^1]=="--frame-runtime";
    if(args.Length!=count&&!frame)throw new ArgumentException("Usage: --inspect-home-registration CATALOG SOURCE_FOLDER NEW_STORE ID LABEL NEW_CATALOG_DIRECTORY [--frame-runtime]; --register-home-project same paths EXACT_REVIEW [--frame-runtime]");
    LocalHomeRegistration.Register(args[1],args[2],args[3],args[4],args[5],args[6],inspect?null:args[7],frame);return;
}
if(args.FirstOrDefault()=="--prepare-local-editor-project")
{
    if(args is not [_,var source,var manifest,var workspace,var approval])
        throw new ArgumentException("Usage: --prepare-local-editor-project SOURCE_ROOT MANIFEST NEW_WORKSPACE EXACT_APPROVAL");
    LocalProjectInitialization.PrepareEditorProject(source,manifest,workspace,approval);return;
}
if(args.FirstOrDefault()=="--prepare-local-editor-new")
{
    if(args.Length is not (3 or 4))throw new ArgumentException("Usage: --prepare-local-editor-new NEW_WORKSPACE NAME [EMPTY_MANAGED_PACK_NAMESPACE]");
    LocalProjectInitialization.PrepareEditorNew(args[1],args[2],args.Length==4?args[3]:null);return;
}
if(args.FirstOrDefault()=="--prepare-local-editor-example")
{
    if(args is not [_,var exampleDirectory])throw new ArgumentException("Usage: --prepare-local-editor-example NEW_DIRECTORY");
    LocalProjectInitialization.PrepareEditorExample(exampleDirectory);
    return;
}
if(args.FirstOrDefault()=="--initialize-local-project")
{
    if(args is not [_,var directory,var name])
        throw new ArgumentException("Usage: --initialize-local-project NEW_DIRECTORY NAME");
    LocalProjectInitialization.Create(directory,name);
    return;
}
if (args.FirstOrDefault() is "--inspect-overlay-reconstruction" or "--project-overlay-approved-test")
{
    bool inspect = args[0] == "--inspect-overlay-reconstruction";
    bool managedAuthoring=args.LastOrDefault()=="--managed-authoring";
    if(managedAuthoring)args=args[..^1];
    string? managedPacks=args.LastOrDefault() is string managedOption&&managedOption.StartsWith("--managed-packs=",StringComparison.Ordinal)?managedOption["--managed-packs=".Length..]:null;
    if(managedPacks is not null)args=args[..^1];
    bool dataOnly=args.LastOrDefault()=="--integrated-data-only";
    bool integrated=dataOnly||args.LastOrDefault()=="--integrated";
    if(integrated)args=args[..^1];
    string? objectSchema = args.LastOrDefault() is string opt && opt.StartsWith("--object-create=", StringComparison.Ordinal) ? opt["--object-create=".Length..] : null;
    if (objectSchema is not null) args = args[..^1];
    if (args.LastOrDefault() is string pairOpt && pairOpt.StartsWith("--schema-object-create=",StringComparison.Ordinal))
    {
        if(objectSchema is not null)throw new ArgumentException("Select one creation capability");
        objectSchema=ObjectCreationSpec.PairScope+pairOpt["--schema-object-create=".Length..];
        args=args[..^1];
    }
    bool dynamicMode = args.LastOrDefault() == "--dynamic-fields";
    if (dynamicMode) args = args[..^1];
    bool schemaMode = args.LastOrDefault() == "--schema-fields";
    if (schemaMode) args = args[..^1];
    bool childMode = args.LastOrDefault() == "--compound-children";
    if (childMode) args = args[..^1];
    bool authoredMode = args.LastOrDefault() == "--authored";
    if (authoredMode) args = args[..^1];
    int required = inspect ? 4 : 6;
    if(integrated)
    {
        if(args.Length!=required||objectSchema is not null||authoredMode||childMode||schemaMode||dynamicMode)
            throw new ArgumentException("Integrated mode derives capabilities; do not specify individual scopes");
        objectSchema=dataOnly?ObjectCreationSpec.DataScope:ObjectCreationSpec.MultiScope;authoredMode=!dataOnly;
    }
    if (args.Length != required && args.Length != required + 2)
        throw new ArgumentException("Usage: --inspect-overlay-reconstruction ROOT PROJECT STORE [IMPLEMENTATION CELL] [--authored] [--compound-children] [--schema-fields] [--dynamic-fields] [--object-create=SCHEMA | --schema-object-create=ANCHOR | --integrated | --integrated-data-only] or --project-overlay-approved-test ROOT PROJECT STORE DIGEST PORT [IMPLEMENTATION CELL] [--authored] [--compound-children] [--schema-fields] [--dynamic-fields] [--object-create=SCHEMA | --schema-object-create=ANCHOR | --integrated | --integrated-data-only]");
    string? implementation = args.Length == required + 2 ? args[required] : null;
    string? cell = args.Length == required + 2 ? args[required + 1] : null;
    int approvedPort = 0;
    if (!inspect && (!int.TryParse(args[5], out approvedPort) || approvedPort is < 1024 or > 65535))
        throw new ArgumentException("Invalid loopback port");
    byte[] baseline = TargetProjectBaseline.Import(args[1], args[2], args[3], implementation: implementation,
        cell: cell, approved: true, approval: inspect ? null : args[4], authored: authoredMode, compoundChildren: childMode, schemaFields: schemaMode, dynamicFields: dynamicMode, objectSchema: objectSchema,managedPacks:managedPacks,managedAuthoring:managedAuthoring);
    if (inspect)
    {
        var captured = JsonSerializer.Deserialize<TargetProjectBaseline>(baseline)!.Reconstruction!;
        string[] targets = captured.ApprovedTargets();
        Console.WriteLine(JsonSerializer.Serialize(new { approval = captured.Approval,
            files = captured.Files.Keys.Order(StringComparer.Ordinal).ToArray(),
            target = targets.Contains("portable", StringComparer.Ordinal) ? "portable" : null, targets,
            authored=captured.Selection?.Authored??authoredMode,compoundChildren=captured.Selection?.CompoundChildren??childMode,
            schemaFields=schemaMode,dynamicFields=dynamicMode,objectSchema,managedPacks,managedAuthoring,
            integrated,derivedAnchor=integrated?captured.ObjectCreation()?.Anchor:null,
            implementation=captured.Selection?.Implementation,cell=captured.Selection?.Cell,
            blueprints=integrated?captured.EditableBlueprints().Select(row=>new {id=row.Blueprint.Implementation,cell=row.Blueprint.Cell}).ToArray():null }));
    }
    else await TargetCollaborationProbe.Run(args[3], approvedPort, 0, create: true, overlay: true, imported: baseline);
    return;
}
if (args.FirstOrDefault() == "--inspect-overlay-authored")
{
    if (args.Length != 4 || !long.TryParse(args[2], out long revision) || revision < 0)
        throw new ArgumentException("Usage: --inspect-overlay-authored STORE REVISION DIGEST");
    OverlayBuild.InspectAuthored(args[1], revision, args[3]);
    return;
}
if (args.FirstOrDefault() is "--build-overlay-approved-test" or "--run-overlay-approved-test")
{
    if (args.Length is < 4 or > 6 || !long.TryParse(args[2], out long revision) || revision < 0)
        throw new ArgumentException("Usage: --build-overlay-approved-test (or --run-overlay-approved-test) STORE REVISION DIGEST [TARGET] [SOURCE_DIGEST]");
    OverlayBuild.Reconstruct(args[1], revision, args[3], execute: args[0] == "--run-overlay-approved-test",
        target: args.Length >= 5 ? args[4] : "portable", sourceApproval: args.Length == 6 ? args[5] : null);
    return;
}
if(args is ["--emit-overlay-nominal-blueprint-fixture"])
{
    DeclaredBlueprintFixture.WriteNominal();
    return;
}
if(args is ["--emit-overlay-native-property-value-fixture"] or ["--emit-overlay-native-property-value-migration-fixture"]){ReconstructionInputs.EmitPropertyValueFixture(args[0].Contains("migration",StringComparison.Ordinal));return;}
if(args is ["--emit-region-values"]){ReconstructionInputs.EmitPropertyReferenceFixture(true);return;}
if(args is ["--emit-region-await"]){ReconstructionInputs.EmitIntegratedFixture(asyncFlow:true,mapped:true);return;}
if(args is ["--emit-overlay-native-property-reference-fixture"]){ReconstructionInputs.EmitPropertyReferenceFixture();return;}
if(args is ["--emit-context-reference-fixture"]){ReconstructionInputs.EmitPropertyFixture(references:true);return;}
if(args is ["--emit-overlay-native-property-fixture"] or ["--emit-overlay-native-property-nested-fixture"]){ReconstructionInputs.EmitPropertyFixture(args[0]=="--emit-overlay-native-property-nested-fixture");return;}
if(args is ["--emit-overlay-reusable-lifecycle-caller"]){DeclaredBlueprintFixture.WriteReusableLifecycleCaller();return;}
if(args is ["--emit-overlay-reusable-lifecycle-variants"]){DeclaredBlueprintFixture.WriteReusableLifecycleVariants();return;}
if(args is ["--emit-overlay-reusable-live-fixture"]){DeclaredBlueprintFixture.WriteReusableLive();return;}
if(args is ["--emit-overlay-managed-serial-variants"]){DeclaredBlueprintFixture.WriteLocalSerialVariants(true);return;}
if(args is ["--emit-overlay-local-serial-variants"]){DeclaredBlueprintFixture.WriteLocalSerialVariants();return;}
if(args is ["--emit-overlay-reusable-async-variants"]){DeclaredBlueprintFixture.WriteReusableAsyncVariants();return;}
if(args is ["--emit-overlay-local-actions-fixture"])
{
    ReconstructionInputs.EmitIntegratedFixture(plainIo:true,localActions:true);return;
}
if(args is ["--emit-overlay-integrated-fixture"] or ["--emit-overlay-plain-io-fixture"] or ["--emit-overlay-native-switch-fixture"] or ["--emit-overlay-native-nested-ref-fixture"] or ["--emit-overlay-native-entry-sync-fixture"] or ["--emit-overlay-native-public-return-fixture"] or ["--emit-overlay-native-public-closed-fixture"] or ["--emit-overlay-native-async-fixture"] or ["--emit-overlay-native-async-routes-fixture"] or ["--emit-overlay-imported-call-fixture"] or ["--emit-overlay-captured-wrapper-fixture"] or ["--emit-overlay-scoped-copy-fixture"] or ["--emit-overlay-scoped-variant-copy-fixture"] or ["--emit-overlay-scoped-nested-copy-fixture"] or ["--emit-overlay-scoped-closed-variants-fixture"] or ["--emit-overlay-scoped-closed-methods-fixture"])
{
    ReconstructionInputs.EmitIntegratedFixture(args[0]=="--emit-overlay-plain-io-fixture",args[0]=="--emit-overlay-native-switch-fixture",args[0]=="--emit-overlay-native-async-fixture",args[0]=="--emit-overlay-imported-call-fixture",args[0]=="--emit-overlay-scoped-copy-fixture",args[0]=="--emit-overlay-scoped-variant-copy-fixture",args[0]=="--emit-overlay-scoped-nested-copy-fixture",args[0]=="--emit-overlay-scoped-closed-variants-fixture",args[0]=="--emit-overlay-scoped-closed-methods-fixture",args[0] is "--emit-overlay-native-public-return-fixture" or "--emit-overlay-native-public-closed-fixture",args[0]=="--emit-overlay-captured-wrapper-fixture",args[0]=="--emit-overlay-native-nested-ref-fixture",args[0]=="--emit-overlay-native-entry-sync-fixture",args[0]=="--emit-overlay-native-public-closed-fixture",asyncRoutes:args[0]=="--emit-overlay-native-async-routes-fixture");
    return;
}
if(args is ["--emit-overlay-managed-blueprint-fixture"])
{
    Console.WriteLine(JsonSerializer.Serialize(DeclaredBlueprintFixture.Files(false,"Integrated.Lib","Managedgraph","ManagedgraphBody","graph")
        .ToDictionary(pair=>pair.Key,pair=>Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(pair.Value)))));
    return;
}
if(args is ["--emit-overlay-relocation-fixture"]){ReconstructionInputs.EmitRelocationFixture();return;}
if (args is ["--emit-overlay-reconstruction-fixture"] or ["--emit-overlay-blueprint-lifecycle-fixture"])
{
    ReconstructionInputs.EmitFixture(args[0]=="--emit-overlay-blueprint-lifecycle-fixture");
    return;
}
if (args.FirstOrDefault() == "--build-overlay-reconstruction-test")
{
    if (args is not [_, var store, var revisionText] ||
        !long.TryParse(revisionText, out long revision) || revision < 0)
        throw new ArgumentException("Usage: --build-overlay-reconstruction-test STORE REVISION");
    OverlayBuild.Reconstruct(store, revision);
    return;
}
if (args is ["--emit-overlay-blueprint-fixture"])
{
    DeclaredBlueprintFixture.Write();
    return;
}
if (args.FirstOrDefault() == "--lower-overlay-blueprint-test")
{
    if (args is not [_, var store, var revisionText, var implementation] ||
        !long.TryParse(revisionText, out long revision) || revision < 0)
        throw new ArgumentException("Usage: --lower-overlay-blueprint-test STORE REVISION IMPLEMENTATION");
    OverlayBuild.LowerBlueprint(store, revision, implementation);
    return;
}
if (args.FirstOrDefault() == "--build-overlay-scalar-test")
{
    if (args is not [_, var store, var revisionText, var objectId, var fieldId] ||
        !long.TryParse(revisionText, out long revision) || revision < 0)
        throw new ArgumentException("Usage: --build-overlay-scalar-test STORE REVISION OBJECT FIELD");
    OverlayBuild.Run(store, revision, objectId, fieldId);
    return;
}
if (args.FirstOrDefault() is "--target-collaboration-test" or "--resume-target-collaboration-test")
{
    if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("Target collaboration requires Linux or Windows");
    int objects = 6;
    if (args.Length is < 3 or > 4 ||
        !int.TryParse(args[2], out int collaborationPort) || collaborationPort is < 1024 or > 65535 ||
        args.Length == 4 && (!int.TryParse(args[3], out objects) || objects is < 6 or > 10000))
        throw new ArgumentException("Usage: --target-collaboration-test DIRECTORY PORT [OBJECTS] or --resume-target-collaboration-test DIRECTORY PORT [OBJECTS]");
    await TargetCollaborationProbe.Run(args[1], collaborationPort, objects, args[0] == "--target-collaboration-test");
    return;
}
if (args.FirstOrDefault() is "--project-overlay-test" or "--project-overlay-compound-test" or "--project-overlay-blueprint-test" or "--project-overlay-reconstruction-test" or "--resume-project-overlay-test")
{
    if (!OperatingSystem.IsLinux() && !OperatingSystem.IsWindows())
        throw new PlatformNotSupportedException("Project overlay requires Linux or Windows");
    if (args is ["--project-overlay-blueprint-test", var blueprintRoot, var blueprintProject,
            var blueprintStore, var implementation, var cell, var blueprintPort] &&
        int.TryParse(blueprintPort, out int selectedBlueprintPort) && selectedBlueprintPort is >= 1024 and <= 65535)
    {
        var baseline = TargetProjectBaseline.Import(blueprintRoot, blueprintProject, blueprintStore,
            implementation: implementation, cell: cell);
        await TargetCollaborationProbe.Run(blueprintStore, selectedBlueprintPort, 0, create: true, overlay: true, imported: baseline);
        return;
    }
    if (args is [("--project-overlay-test" or "--project-overlay-compound-test" or "--project-overlay-reconstruction-test"),var sourceRoot,var project,var overlayStore,var portText] &&
        int.TryParse(portText,out int createPort) && createPort is >= 1024 and <= 65535)
    {
        var baseline=TargetProjectBaseline.Import(sourceRoot,project,overlayStore,args[0] == "--project-overlay-compound-test", reconstruction: args[0] == "--project-overlay-reconstruction-test");
        await TargetCollaborationProbe.Run(overlayStore,createPort,0,create:true,overlay:true,imported:baseline);
        return;
    }
    if (args is ["--resume-project-overlay-test",var existingStore,var resumeText] &&
        int.TryParse(resumeText,out int resumePort) && resumePort is >= 1024 and <= 65535)
    {
        await TargetCollaborationProbe.Run(existingStore,resumePort,0,create:false,overlay:true);
        return;
    }
    throw new ArgumentException("Usage: --project-overlay-test (or --project-overlay-compound-test) SOURCE_ROOT PROJECT.cproj NEW_STORE PORT or --project-overlay-blueprint-test SOURCE_ROOT PROJECT.cproj NEW_STORE IMPLEMENTATION CELL PORT or --project-overlay-reconstruction-test SOURCE_ROOT PROJECT.cproj NEW_STORE PORT or --resume-project-overlay-test STORE PORT");
}
if (args is ["--import-readonly", var importRoot, var importProject, var importPort])
{
    if (!int.TryParse(importPort, out int selectedPort) || selectedPort is < 1024 or > 65535)
        throw new ArgumentException("Usage: --import-readonly SOURCE_ROOT PROJECT.cproj PORT");
    try
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Read-only import is Linux-only");
        await ReadOnlyImportHost.Run(importRoot, importProject, selectedPort);
    }
    catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
        InvalidOperationException or ArgumentException or NotSupportedException or Confectory.Core.BuildError)
    {
        Console.Error.WriteLine("Import refused: " + error.Message);
        Environment.ExitCode = 1;
    }
    return;
}
if (args.FirstOrDefault() == "--inspect-managed")
{
    if (args is not [_, var source, var project, var store, var owner, var fields] ||
        !OperatingSystem.IsLinux())
    {
        Console.WriteLine("""{"state":"blocked","reason":"linux-and-five-arguments-required"}""");
        Environment.ExitCode = 2;
        return;
    }

    var inspection = ManagedProjectImport.InspectStore(source, project, store, owner, fields);
    Console.WriteLine(JsonSerializer.Serialize(inspection, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    Environment.ExitCode = inspection.State == "blocked" ? 2 : 0;
    return;
}
if (args.Length == 2 && args[0] == "--prepare-blueprint")
{
    TrustedProject.PrepareBlueprint(Path.GetFullPath(args[1]));
    return;
}
if (args is ["--prepare-compound-store", var storage])
{
    CompoundStore.Prepare(Path.GetFullPath(storage));
    return;
}
// The unverified Windows implementation is isolated behind an explicit
// acceptance switch. The ordinary default entry point remains unchanged.
bool windowsSaveTest = args.FirstOrDefault() == "--windows-save-test";
if (windowsSaveTest)
{
    if (!OperatingSystem.IsWindows() || args.Length != 3)
        throw new PlatformNotSupportedException("Windows acceptance requires Windows and a fresh fixture directory");
    args = args[1..];
}
bool managedMode = args.Length == 7 && args[0] == "--import-edit";
bool compoundMode = args.Length == 4 && args[0] == "--compound-web";
bool blueprintMode = compoundMode || args.Length == 3 && args[0] == "--trusted-blueprint";
bool trustedMode = blueprintMode || args.Length == 3 && args[0] == "--trusted-sample";
if (args.Length != (managedMode ? 7 : compoundMode ? 4 : trustedMode ? 3 : 2) || !int.TryParse(args[^1], out int port) || port is < 1024 or > 65535)
    throw new ArgumentException("Usage: LocalWebProbe [--trusted-sample|--trusted-blueprint] DIRECTORY PORT, --compound-web STORE BLUEPRINT_DIRECTORY PORT, or --import-edit ROOT PROJECT STORE OBJECT FIELD[,FIELD...] PORT");
if (managedMode && !OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Managed import is Linux-only");
using var managed = managedMode && OperatingSystem.IsLinux() ? new ManagedProjectImport(args[1], args[2], args[3], args[4], args[5], stage =>
{
    if (Environment.GetEnvironmentVariable("CONFECTORY_MANAGED_TEST_STOP") != stage) return;
    Console.WriteLine("MANAGED CUT " + stage);
    Console.Out.Flush();
    Thread.Sleep(Timeout.Infinite);
}) : null;
string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(managedMode ? args[3] : args[^2]));
TrustedProject? sample = trustedMode ? new TrustedProject(root, blueprintMode) : null;
if (sample is null && managed is null && !windowsSaveTest)
{
    if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
        throw new IOException("Fresh synthetic fixture directory required");
    Directory.CreateDirectory(root);
}
string? compoundPath = compoundMode ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1])) : null;
if (compoundPath is not null &&
    (root == compoundPath || root.StartsWith(compoundPath + "/", StringComparison.Ordinal) ||
        compoundPath.StartsWith(root + "/", StringComparison.Ordinal)))
    throw new IOException("Compound storage and executable sample must be disjoint");
using var compoundStore = compoundPath is null ? null : new CompoundStore(compoundPath, stage =>
{
    if (Environment.GetEnvironmentVariable("CONFECTORY_COMPOUND_TEST_STOP") != stage) return;
    Console.WriteLine("COMPOUND CUT " + stage);
    Console.Out.Flush();
    Thread.Sleep(Timeout.Infinite);
});
using var windowsFixture = windowsSaveTest && OperatingSystem.IsWindows()
    ? new WindowsSyntheticSave(root, ProbeState.SyntheticSources()) : null;
var state = new ProbeState(root, sample, compoundStore, managed, windowsFixture);
var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
builder.Logging.ClearProviders();
builder.WebHost.ConfigureKestrel(options=>options.Listen(IPAddress.Loopback,port));
var app=builder.Build();
// Linux synthetic mode provides a transport-only comparison. Never enable
// diagnostics for imported or trusted executable projects.
bool saveTimingEnabled = !managedMode && !trustedMode &&
    (windowsSaveTest || OperatingSystem.IsLinux()) &&
    Environment.GetEnvironmentVariable("CONFECTORY_SAVE_TIMING") == "1";
app.Use(async (context,next)=>{
    if(!IPAddress.IsLoopback(context.Connection.RemoteIpAddress!) ||
        context.Request.Host.Host is not ("localhost" or "127.0.0.1")){context.Response.StatusCode=403;return;}
    context.Response.Headers.CacheControl="no-store";
    SaveTiming? timing = null;
    if (saveTimingEnabled && context.Request.Method == "POST" && context.Request.Path == "/api/save")
    {
        timing = new SaveTiming();
        context.Items[typeof(SaveTiming)] = timing;
    }
    var httpTiming = SaveTiming.Measure(timing, SaveTiming.Phase.HttpTotal);
    int? failureStatus = null;
    try { await next(); }
    catch (Exception error) when (!context.RequestAborted.IsCancellationRequested)
    {
        // No request bodies, paths, tokens or exception messages in this diagnostic.
        string operation = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText ?? "<unmatched>";
        failureStatus = 500;
        Console.Error.WriteLine($"LocalWebProbe request failed: {operation} ({error.GetType().Name})");
        throw;
    }
    finally
    {
        httpTiming.Dispose();
        if (timing is not null)
        {
            // A closed diagnostic output must not change the Save outcome.
            try { Console.WriteLine("SAVE_TIMING " + timing.Report(failureStatus ?? context.Response.StatusCode)); }
            catch (IOException) { }
        }
    }
});
app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot",managedMode ? "managed-import.html" : "index.html"),"text/html"));
app.MapGet("/api/bootstrap",(HttpContext c,string? mode,bool? sync)=>state.Call(c,p=>state.Bootstrap(p,mode=="baseline",sync==true,state.Session(p,c))));
app.MapGet("/api/object/{id}",(HttpContext c,string id,bool? baseline)=>state.Call(c,p=>state.Object(p,id,baseline==true,state.Session(p,c))));
app.MapPost("/api/claim",(HttpContext c,Claim input)=>state.Call(c,p=>state.Claim(p,input.Id,true,state.Session(p,c))));
app.MapPost("/api/release",(HttpContext c,Claim input)=>state.Call(c,p=>state.Claim(p,input.Id,false,state.Session(p,c))));
app.MapPost("/api/save",(HttpContext c,Save input) =>
{
    var timing = c.Items.TryGetValue(typeof(SaveTiming), out var item) ? item as SaveTiming : null;
    using var measured = SaveTiming.Measure(timing, SaveTiming.Phase.StateCall);
    return state.Call(c, p => state.Save(p, input, state.Session(p,c), timing), timing);
});
app.MapGet("/api/events",async (HttpContext c,long after)=>{
    var principal=state.Auth(c);if(principal is null)return Results.Unauthorized();
    var reply = await state.Events(principal,after,state.Session(principal,c),c.RequestAborted);
    return managedMode ? state.Call(c, _ => Results.Json(reply)) : Results.Json(reply);
});
if (!managedMode)
{
    app.MapGet("/api/compound-store", (HttpContext c) => state.Call(c, p => state.CompoundSaved(p, state.Session(p, c))));
    app.MapPost("/api/compound-store", (HttpContext c, CompoundCommit input) =>
        state.Call(c, p => state.CompoundSaved(p, state.Session(p, c), input)));
    app.MapGet("/api/compound-draft", (HttpContext c) => state.Call(c, p => state.Compound(p)));
    app.MapPost("/api/compound-draft", (HttpContext c, CompoundRequest input) => state.Call(c, p => state.Compound(p, input)));
    app.MapGet("/api/blueprint", (HttpContext c) => state.Call(c, p => state.Blueprint()));
    app.MapGet("/api/body", (HttpContext c) => state.Call(c, p => state.Body(p)));
    app.MapPost("/api/body", (HttpContext c, BodyRequest input) => state.Call(c, p => state.Body(p, input)));
    app.MapPost("/api/run", (HttpContext c, RunRequest input) => state.Run(c, input));
}
app.MapGet("/api/metrics",(HttpContext c)=>state.Call(c,p=>p.Name=="writerA"?Results.Json(state.Metrics()):Results.StatusCode(403)));
Console.WriteLine("READY "+JsonSerializer.Serialize(new{port,tokens=state.Tokens}));
// Only the process operator can change the synthetic fixture configuration.
_ = Task.Run(async () =>
{
    while (await Console.In.ReadLineAsync() is { } command)
        Console.WriteLine(state.Control(command));
});
using var expiry = new Timer(_ => state.Expire(), null, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250));
await app.RunAsync();
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record CompoundRequest(string Revision);
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
record CompoundCommit([property: JsonRequired] int Generation, [property: JsonRequired] string Command);
record RunRequest(string Version, string? BodyRevision, string? GraphRevision);
record BodyRequest(string Revision, string Text);
record Claim(string Id);
record Save(string Id,string Field,JsonElement Value,string Version);
record ValueView(string Id,string Version,long Sequence,Dictionary<string,JsonElement> Values);
record Event(long Cursor,string Kind,string Id,string? Version,long Sequence,Dictionary<string,JsonElement>? Values,bool? Occupied,bool? Mine,
    [property: JsonIgnore] string? OwnerSession = null);
record Lease(Principal Principal, string Session, long Deadline);
record EventsReply(long Cursor,bool Reset,Event[] Events);
sealed class Principal(string name,string[] read,string[] write,string[] schemas)
{
    public string Name {get;}=name;
    public HashSet<string> Read {get;}=new(read,StringComparer.Ordinal);
    public HashSet<string> Write {get;}=new(write,StringComparer.Ordinal);
    public HashSet<string> Schemas {get;}=new(schemas,StringComparer.Ordinal);
    public Queue<Event> Events {get;}=new();
    public long Cursor;
    public long ReplayFloor;
    public Dictionary<string, long> GrantVersions { get; } = new(StringComparer.Ordinal);
    public long ReadGeneration;
    public long GrantVersion(string id) => GrantVersions.GetValueOrDefault(id);
    public TaskCompletionSource Signal=new(TaskCreationOptions.RunContinuationsAsynchronously);
}

sealed class ProbeState
{
    const string N="Probe.App::", Schema=N+"Public", Secret=N+"Secret";
    static string Id(int i)=>N+"Item"+i;
    readonly object gate=new();
    readonly string manifest,epoch=Guid.NewGuid().ToString("N");
    readonly Dictionary<string,Principal> principals=new(StringComparer.Ordinal);
    readonly Dictionary<string,Lease> claims=new(StringComparer.Ordinal);
    readonly byte[] sessionKey = RandomNumberGenerator.GetBytes(32);
    static readonly TimeProvider Clock = TimeProvider.System;
    static long LeaseDeadline(long now) => now + 15 * Clock.TimestampFrequency;
    readonly Dictionary<string,ValueView> values=new(StringComparer.Ordinal);
    readonly TrustedProject? sample;
    readonly CompoundStore? compoundStore;
    readonly ManagedProjectImport? managed;
    readonly WindowsSyntheticSave? windowsFixture;
    int runActive;
    LegacyLoadedProject view;
    bool stale;
    int opens=1, schemaResponses, objectResponses, saves, commits, registryLoads;
    public Dictionary<string,string> Tokens {get;}=new();
    public ProbeState(string root, TrustedProject? sample, CompoundStore? compoundStore, ManagedProjectImport? managed, WindowsSyntheticSave? windowsFixture)
    {
        this.sample = sample;
        this.compoundStore = compoundStore;
        this.managed = managed;
        this.windowsFixture = windowsFixture;
        if (managed is not null && OperatingSystem.IsLinux())
        {
            view = managed.View;
            manifest = view.Source;
            string[] ids = managed.ObjectIds.ToArray();
            string[] schemas = managed.Schemas.Select(schema => schema.Id).ToArray();
            Add("writerA", ids, [managed.Owner], schemas);
            Add("reader", ids, [], schemas);
            foreach (string id in ids) values[id] = Make(view, id, 1);
            return;
        }
        manifest = sample?.Manifest ?? Path.Combine(root, "project.cproj");
        if (windowsFixture is not null && OperatingSystem.IsWindows()) view = windowsFixture.View;
        else
        {
            if (sample is null)
                foreach (var (name, source) in SyntheticSources()) File.WriteAllText(Path.Combine(root, name), source);
            view = LegacyLoadedProject.Open(manifest);
        }
        var common = Enumerable.Range(0, sample is null ? 6 : 1).Select(Id).ToArray();
        Add("writerA", common, common, [Schema]);
        Add("writerB", common, [Id(0)], [Schema]);
        Add("reader", common, [], [Schema]);
        if (sample is null) Add("limited", [Id(1)], [], []);
        else Add("host", common, [], [Schema]);
        foreach(string id in principals.Values.SelectMany(p=>p.Read).Distinct(StringComparer.Ordinal))values[id]=Make(view,id,1);
    }
    internal static Dictionary<string, string> SyntheticSources()
    {
        var registrations=string.Join(" ",Enumerable.Range(0,400).Select(i=>$"element Item{i} object \"item{i}.celem\";"));
        var sources = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["project.cproj"] = "project Probe.App version \"1\" { element Public schema \"public.celem\"; element Secret schema \"secret.celem\"; "+registrations+" }",
            ["public.celem"] = $"schema {Schema} {{ field Count single general int; field Name single general string; }}",
            ["secret.celem"] = $"schema {Secret} {{ field Hidden single general string; }}"
        };
        for(int i=0;i<400;i++)
            sources[$"item{i}.celem"] = i == 399
                ? $"object {Id(i)} {{ use schema {Secret}; data Hidden = \"PRIVATE_VALUE\"; }}"
                : $"object {Id(i)} {{ use schema {Schema}; data Count = {i}; data Name = \"Object {i}\"; }}";
        return sources;
    }

    void Add(string name,string[] read,string[] write,string[] schemas)
    {
        string token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        Tokens[name]=token;principals[token]=new(name,read,write,schemas);
    }
    public Principal? Auth(HttpContext c)
    {
        string header=c.Request.Headers.Authorization.ToString();
        return header.StartsWith("Bearer ",StringComparison.Ordinal)&&principals.TryGetValue(header[7..],out var p)?p:null;
    }
    public IResult Call(HttpContext c,Func<Principal,IResult> operation, SaveTiming? timing = null)
    {
        var p=Auth(c);if(p is null)return Results.Unauthorized();
        var waiting = SaveTiming.Measure(timing, SaveTiming.Phase.GateWait);
        lock (gate)
        {
            waiting.Dispose();
            ExpireUnderLock(Clock.GetTimestamp());
            if (managed is not null && OperatingSystem.IsLinux())
            {
                try { managed.VerifyCurrent(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or Confectory.Core.BuildError)
                { return Results.Conflict(new { error = "작업 복사본 또는 원본이 변경됐습니다. 운영자 확인이 필요합니다." }); }
            }
            return operation(p);
        }
    }
    ValueView Make(LegacyLoadedProject loaded,string id,long sequence)
    {
        var fields=loaded.ReadObject(id).Fields;
        var data=fields.Where(f=>f.Scalar is not null).ToDictionary(f=>f.Name,f=>f.Scalar!.Value.Clone(),StringComparer.Ordinal);
        return new(id,epoch+"-"+sequence,sequence,data);
    }
    string Sign(Principal principal, string nonce) =>
        Convert.ToHexString(HMACSHA256.HashData(sessionKey, Encoding.UTF8.GetBytes(principal.Name + ":" + nonce)));

    string IssueSession(Principal principal)
    {
        string nonce = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        return nonce + Sign(principal, nonce);
    }

    public string? Session(Principal principal, HttpContext context)
    {
        string session = context.Request.Headers["X-Probe-Session"].ToString();
        if (session.Length != 96) return null;
        return CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(session[32..]), Encoding.UTF8.GetBytes(Sign(principal, session[..32])))
            ? session : null;
    }

    public void Expire()
    {
        lock (gate) ExpireUnderLock(Clock.GetTimestamp());
    }

    void ExpireUnderLock(long now)
    {
        foreach (var pair in claims.ToArray())
        {
            if (pair.Value.Deadline > now) continue;
            claims.Remove(pair.Key);
            Publish(pair.Key, "occupancy");
        }
    }

    object LockView(string id, string? session) => new
    {
        occupied = claims.TryGetValue(id, out var lease),
        mine = lease is not null && lease.Session == session
    };
    object[] Schemas(Principal p,LegacyLoadedProject loaded)
    {
        schemaResponses++;
        return p.Schemas.Order(StringComparer.Ordinal).Select(id=>(object)loaded.ReadSchema(id)).ToArray();
    }
    bool CanWrite(Principal p, string id) =>
        managed is not null ? p.Write.Contains(id) : id == CompoundStore.LeaseId
            ? compoundStore is not null && p.Name == "writerA"
            : p.Read.Contains(id) && p.Write.Contains(id) && p.Schemas.Contains(Schema);

    ValueView ForPrincipal(Principal p, ValueView value)
    {
        long grant = p.GrantVersion(value.Id);
        return grant == 0 ? value : value with { Version = $"{value.Version}.{grant}" };
    }

    public IResult Bootstrap(Principal p, bool baseline, bool sync, string? session)
    {
        if (stale) return Results.Conflict(new { error = "Source uncertain; restart probe" });
        return Results.Json(new
        {
            objects = p.Read.Order(StringComparer.Ordinal).Select(id => new
            {
                id, canWrite = CanWrite(p, id), schema = p.Schemas.Contains(Schema) ? Schema : null
            }).ToArray(),
            schemas = baseline && !sync ? Array.Empty<object>() : Schemas(p, view),
            cursor = p.Cursor,
            readGeneration = p.ReadGeneration,
            session = session ?? IssueSession(p),
            canRun = sample is not null && p.Name == "host",
            hasBody = sample is { IsBlueprint: false },
            hasBlueprint = sample is { IsBlueprint: true },
            compoundStore = compoundStore is not null,
            managed = managed is not null && OperatingSystem.IsLinux()
                ? new { managed.Name, managed.Owner, managed.Fields, view.Namespace } : null,
            canSaveBody = sample is not null && p.Name == "writerA",
            versions = sync ? p.Read.ToDictionary(id => id, id => ForPrincipal(p, values[id]).Version) : null,
            occupancy = sync ? p.Read.ToDictionary(id => id, id => LockView(id, session)) : null
        });
    }
    public IResult Object(Principal p,string id,bool baseline,string? session)
    {
        if(!p.Read.Contains(id))return Results.StatusCode(403);
        if(stale)return Results.Conflict(new{error="Source uncertain; restart probe"});
        objectResponses++;
        if(!baseline || managed is not null)return Results.Json(new{value=ForPrincipal(p,values[id]),occupancy=LockView(id,session)});
        if (sample is not null)
        {
            try { sample.Verify(values[Id(0)].Values["Count"].GetInt32()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            { return Results.Conflict(new { error = "Saved sample verification failed" }); }
        }
        var fresh=LegacyLoadedProject.Open(manifest);opens++;
        // The comparison mode models independent window reload, not a
        // second authority. Refuse if external source changed.
        if(fresh.Revision!=view.Revision)return Results.Conflict(new{error="External source changed; restart probe"});
        return Results.Json(new{value=ForPrincipal(p,Make(fresh,id,values[id].Sequence)),schemas=Schemas(p,fresh),occupancy=LockView(id,session)});
    }
    void Publish(string id,string kind,ValueView? value=null,Dictionary<string,JsonElement>? delta=null)
    {
        foreach(var p in principals.Values.Where(p=>p.Read.Contains(id) || id == CompoundStore.LeaseId && compoundStore is not null))
        {
            long cursor=++p.Cursor;
            var e=kind=="data"?new Event(cursor,kind,id,ForPrincipal(p,value!).Version,value!.Sequence,delta,null,null):
                new Event(cursor,kind,id,null,0,null,claims.ContainsKey(id),null,claims.TryGetValue(id,out var holder)?holder.Session:null);
            p.Events.Enqueue(e);while(p.Events.Count>128)p.Events.Dequeue();
            Wake(p);
        }
    }
    public IResult Claim(Principal p,string id,bool acquire,string? session)
    {
        if(!CanWrite(p,id))return Results.StatusCode(403);
        if(session is null)return Results.Conflict(new{error="Tab session required"});
        if(claims.TryGetValue(id,out var holder)&&holder.Session!=session)return Results.Conflict(new{error="Occupied by another session"});
        if(acquire)claims[id]=new(p,session,LeaseDeadline(Clock.GetTimestamp()));else claims.Remove(id);
        Publish(id,"occupancy");
        return Results.Json(LockView(id,session));
    }
    public IResult Save(Principal p,Save input,string? session, SaveTiming? timing = null)
    {
        if(!CanWrite(p,input.Id))return Results.StatusCode(403);
        if(stale)return Results.Conflict(new{error="Source uncertain; restart probe"});
        if(!claims.TryGetValue(input.Id,out var holder)||holder.Session!=session)return Results.Conflict(new{error="Claim required"});
        var before=values[input.Id];
        if(ForPrincipal(p,before).Version!=input.Version)return Results.Conflict(new{error="Stale object version"});
        if (managed is not null && OperatingSystem.IsLinux()
            ? input.Field is null || !managed.Fields.ContainsKey(input.Field)
            : input.Field is not ("Count" or "Name") || sample is not null && input.Field != "Count")
            return Results.BadRequest(new { error = "Supported primitive field required" });
        if (!OperatingSystem.IsLinux() && !(OperatingSystem.IsWindows() && windowsFixture is not null))
            return Results.Json(new { error = "Save requires a Linux server (including WSL); input retained" }, statusCode: 501);
        bool persisted=false;
        try
        {
            sample?.Verify(before.Values["Count"].GetInt32());
            saves++;
            LoadedDataSaveResult result;
            using (SaveTiming.Measure(timing, SaveTiming.Phase.Storage))
                result = managed is not null && OperatingSystem.IsLinux()
                ? managed.Save(input.Field, input.Value)
                : windowsFixture is not null && OperatingSystem.IsWindows()
                    ? windowsFixture.Save(input.Id,input.Field,input.Value,timing)
                    : view.SaveData(input.Id,input.Field,input.Value);
            using var publication = SaveTiming.Measure(timing, SaveTiming.Phase.ViewPublication);
            registryLoads+=result.RegistryLoads;
            persisted=result.Receipt.Changed;
            var updates=new List<(string Id,ValueView View,Dictionary<string,JsonElement> Delta)>();
            if(result.Receipt.Changed)
            {
                foreach(string id in values.Keys)
                {
                    var old=values[id];var next=Make(result.View,id,old.Sequence+1);
                    var delta=next.Values.Where(pair=>!old.Values.TryGetValue(pair.Key,out var prior)||!JsonElement.DeepEquals(prior,pair.Value)).ToDictionary();
                    if(delta.Count==0)continue;
                    updates.Add((id,next,delta));
                }
            }
            view=result.View;
            if(persisted)commits++;
            foreach(var changed in updates){values[changed.Id]=changed.View;Publish(changed.Id,"data",changed.View,changed.Delta);}
            return Results.Json(new{value=ForPrincipal(p,values[input.Id]),changed=result.Receipt.Changed});
        }
        catch (UnauthorizedAccessException)
        {
            stale = true;
            return Results.Conflict(new { error = "Host filesystem denied Save; input retained; restart probe for verification" });
        }
        catch(Exception e) when(e is IOException or InvalidOperationException or ArgumentException or JsonException or Confectory.Core.BuildError)
        {
            if(persisted || e is IOException || e is InvalidOperationException && e.Message.Contains("Stale source revision",StringComparison.Ordinal))stale=true;
            // Do not issue a success or delta on uncertain/conflicting Save.
            // No raw path/diagnostic disclosure to clients.
            return Results.Conflict(new{error="Save rejected or uncertain; input retained; restart probe if source changed"});
        }
    }
    public IResult Body(Principal p, BodyRequest? input = null)
    {
        if (sample is null || input is not null && p.Name != "writerA") return Results.StatusCode(403);
        try
        {
            sample.Verify(values[Id(0)].Values["Count"].GetInt32());
            if (sample.IsBlueprint)
            {
                var node = input is null ? sample.InspectNode() : sample.SaveNode(input.Text, input.Revision);
                return Results.Json(new { body = new { node.Text, node.Revision, bodyHash = node.RecordHash }, projectRevision = view.Revision });
            }
            var body = input is null ? sample.InspectBody() : sample.SaveBody(input.Text, input.Revision);
            return Results.Json(new { body, projectRevision = view.Revision });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or Confectory.Core.BuildError)
        {
            return Results.Json(new { error = "Body operation rejected", detail = error.Message }, statusCode: 409);
        }
    }

    public IResult CompoundSaved(Principal principal, string? session, CompoundCommit? input = null)
    {
        if (compoundStore is null || input is not null && !CanWrite(principal, CompoundStore.LeaseId))
            return Results.StatusCode(403);
        if (input is not null && (session is null ||
            !claims.TryGetValue(CompoundStore.LeaseId, out var lease) || lease.Session != session))
            return Results.Conflict(new { error = "복합 구조 작업권이 필요합니다." });
        try
        {
            var saved = input is null ? compoundStore.Read() : compoundStore.Commit(input.Generation, input.Command);
            if (input is not null) Publish(CompoundStore.LeaseId, "compound");
            return Results.Json(new { saved.Generation, graph = JsonSerializer.Deserialize<JsonElement>(saved.Graph),
                canWrite = CanWrite(principal, CompoundStore.LeaseId), canUndo = saved.Undo is not null,
                occupancy = LockView(CompoundStore.LeaseId, session) });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return Results.Conflict(new { error = "복합 구조 확정 상태를 변경할 수 없습니다.", detail = error.Message });
        }
    }

    public IResult Compound(Principal principal, CompoundRequest? request = null)
    {
        if (sample is not { IsBlueprint: true } || request is not null && principal.Name != "writerA")
            return Results.StatusCode(403);
        try
        {
            if (stale) return Results.Conflict(new { error = "Saved sample requires reopening" });
            sample.Verify(values[Id(0)].Values["Count"].GetInt32());
            string revision = CompoundDraft.Revision(view.Revision, sample.InspectNode().Revision);
            if (request is null)
                return Results.Json(new { revision, graph = CompoundDraft.Read(), canRemove = principal.Name == "writerA" });
            if (request.Revision != revision)
                return Results.Conflict(new { error = "복합 초안 기준이 오래됐습니다. 다시 여세요." });
            return CompoundDraft.Remove(revision);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or JsonException or Confectory.Core.BuildError)
        {
            return Results.Conflict(new { error = "Compound preview rejected", detail = error.Message });
        }
    }

    public IResult Blueprint()
    {
        if (sample is not { IsBlueprint: true }) return Results.StatusCode(403);
        try
        {
            sample.Verify(values[Id(0)].Values["Count"].GetInt32());
            return sample.ReadBlueprint();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return Results.Conflict(new { error = "Saved sample verification failed", detail = error.Message });
        }
    }

    public async Task<IResult> Run(HttpContext context, RunRequest input)
    {
        var principal = Auth(context);
        if (principal is null) return Results.Unauthorized();
        if (sample is null || principal.Name != "host") return Results.StatusCode(403);
        string revision;
        int count;
        DirectBodySnapshot? body = null;
        DirectNodeSnapshot? node = null;
        lock (gate)
        {
            revision = view.Revision;
            if (stale || ForPrincipal(principal, values[Id(0)]).Version != input.Version)
                return Results.Json(new { revision, error = "Current saved version required" }, statusCode: 409);
            if (Volatile.Read(ref runActive) != 0)
                return Results.Json(new { revision, error = "Another Run is in progress" }, statusCode: 409);
            count = values[Id(0)].Values["Count"].GetInt32();
            try
            {
                sample.Verify(count);
                if (sample.IsBlueprint)
                {
                    if (sample.GraphRevision != input.GraphRevision)
                        return Results.Conflict(new { revision, error = "Open the approved graph revision first" });
                    node = sample.InspectNode();
                    if (node.Revision != input.BodyRevision || !sample.CanRunNode(revision, node))
                        return Results.Conflict(new { revision, bodyRevision = node.Revision, error = "Exact saved cell and operator approval required" });
                }
                else
                {
                    body = sample.InspectBody();
                    if (body.Revision != input.BodyRevision || !sample.CanRun(revision, body))
                        return Results.Json(new { revision, bodyRevision = body.Revision, error = "Exact saved body and operator approval required" }, statusCode: 409);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or Confectory.Core.BuildError)
            {
                return Results.Json(new { revision, error = "Saved sample verification failed", detail = error.Message }, statusCode: 409);
            }
            Volatile.Write(ref runActive, 1);
        }
        // Later saves may proceed, but the invocation uses only this captured
        // confirmed value and the immutable embedded sources.
        try { return await Task.Run(() => sample.Run(revision, count, body, node)); }
        finally { Volatile.Write(ref runActive, 0); }
    }

    EventsReply ReadEvents(Principal principal, long after, string? session)
    {
        if (after < principal.ReplayFloor || after > principal.Cursor ||
            principal.Events.Count > 0 && after < principal.Events.Peek().Cursor - 1)
            return new(principal.Cursor, true, []);
        var events = principal.Events.Where(item => item.Cursor > after)
            .Select(item => item.Kind == "occupancy"
                ? item with { Mine = session is not null && item.OwnerSession == session }
                : item).ToArray();
        return new(principal.Cursor, false, events);
    }

    public async Task<EventsReply> Events(Principal p, long after, string? session, CancellationToken cancellation)
    {
        Task signal;
        lock (gate)
        {
            long now = Clock.GetTimestamp();
            ExpireUnderLock(now);
            if (session is not null && !cancellation.IsCancellationRequested)
                foreach (var pair in claims.ToArray())
                    if (pair.Value.Session == session)
                        claims[pair.Key] = pair.Value with { Deadline = LeaseDeadline(now) };
            if (after != p.Cursor) return ReadEvents(p, after, session);
            signal = p.Signal.Task;
        }
        await Task.WhenAny(signal, Task.Delay(TimeSpan.FromSeconds(10), cancellation));
        lock (gate)
        {
            ExpireUnderLock(Clock.GetTimestamp());
            return ReadEvents(p, after, session);
        }
    }
    static void Wake(Principal principal)
    {
        var previous = principal.Signal;
        principal.Signal = new(TaskCreationOptions.RunContinuationsAsynchronously);
        previous.TrySetResult();
    }

    static void Reset(Principal principal)
    {
        principal.Events.Clear();
        principal.ReplayFloor = ++principal.Cursor;
        Wake(principal);
    }

    public string Control(string command)
    {
        lock (gate)
        {
            if (managed is not null) return "ERROR managed import only accepts object Save";
            if (windowsFixture is not null) return "ERROR Windows acceptance only accepts object Save";
            if (sample is not null)
            {
                var commandParts = command.Split(' ');
                if (commandParts.Length != 4 || commandParts[0] != "approve" || commandParts[1] != view.Revision)
                    return "ERROR expected approve PROJECT_REVISION BODY_REVISION BODY_HASH";
                try
                {
                    sample.Verify(values[Id(0)].Values["Count"].GetInt32());
                    return sample.Approve(commandParts[1], commandParts[2], commandParts[3]) ? "OK" : "ERROR body is not an approved fixture revision";
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or JsonException or Confectory.Core.BuildError)
                {
                    return "ERROR could not verify saved sample";
                }
            }
            if (stale) return "ERROR source uncertain";
            if (command == "schema add")
            {
                try
                {
                    var receipt = DirectSchemaSave.AddField(manifest, Schema, "Enabled", "bool", view.Revision);
                    var refreshed = view.Refresh();
                    opens++;
                    if (refreshed.Revision != receipt.Revision ||
                        !refreshed.ReadSchema(Schema).Fields.Any(field => field.Name == "Enabled" &&
                            field.Kind == "general" && field.Cardinality == "single" && field.Type == "bool"))
                        throw new InvalidOperationException("Refreshed schema does not match the commit");
                    var projected = values.ToDictionary(pair => pair.Key,
                        pair => Make(refreshed, pair.Key, pair.Value.Sequence + 1), StringComparer.Ordinal);
                    view = refreshed;
                    foreach (var pair in projected) values[pair.Key] = pair.Value;
                    foreach (var principal in principals.Values) Reset(principal);
                    return "OK";
                }
                catch (Exception error) when (error is IOException or InvalidOperationException or ArgumentException or Confectory.Core.BuildError)
                {
                    stale = true;
                    foreach (var principal in principals.Values) Reset(principal);
                    return "ERROR schema change not published";
                }
            }

            var parts = command.Split(' ');
            if (parts.Length != 2 || parts[1] is not ("on" or "off")) return "ERROR unknown command";
            bool grant = parts[1] == "on";
            var writer = principals[Tokens["writerB"]];
            string id = Id(0);
            var (group, key) = parts[0] switch
            {
                "read" => (writer.Read, id),
                "write" => (writer.Write, id),
                "schema" => (writer.Schemas, Schema),
                _ => (null, id)
            };
            if (group is null) return "ERROR unknown grant";
            if (!(grant ? group.Add(key) : group.Remove(key))) return "OK";
            writer.GrantVersions[id] = writer.GrantVersion(id) + 1;
            if (parts[0] == "read" && !grant) writer.ReadGeneration++;
            Reset(writer);
            if (!CanWrite(writer, id) && claims.TryGetValue(id, out var holder) && holder.Principal == writer)
            {
                claims.Remove(id);
                Publish(id, "occupancy");
            }
            return "OK";
        }
    }

    public object Metrics()=>new{opens,schemaResponses,objectResponses,saves,commits,registryLoads};
}
