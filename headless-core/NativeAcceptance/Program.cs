using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

string repo=AppContext.BaseDirectory;
while(!File.Exists(Path.Combine(repo,"headless-core","LocalWebProbe","LocalWebProbe.csproj"))){repo=Path.GetDirectoryName(repo.TrimEnd(Path.DirectorySeparatorChar))??throw new IOException("Repository not found");}
string evidence=Path.Combine(Path.GetTempPath(),"confectory-native-approved-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(evidence);
string work=Path.Combine(evidence,"work");Directory.CreateDirectory(work);
string dotnet=Environment.GetEnvironmentVariable("CONFECTORY_DOTNET")??Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")??"dotnet";
var tools=new HostTools(repo,work,evidence,dotnet);Directory.CreateDirectory(tools.BuildTemp);
Console.WriteLine("Evidence directory: "+evidence);
string? section=args.Length==1&&args[0].StartsWith("--section=",StringComparison.Ordinal)?args[0][10..]:null;
string? group=args.Length==1&&args[0].StartsWith("--group=",StringComparison.Ordinal)?args[0][8..]:null;
var clock=Stopwatch.StartNew();var optionalSkipped=new List<string>();int passes=0;bool success=false;string phase="build";string? error=null;int reaped=0;
using var log=new StreamWriter(Path.Combine(evidence,"acceptance.log")){AutoFlush=true};
void Record(string line){Console.WriteLine(line);log.WriteLine(line);}
void Pass(string message){passes++;Record("PASS "+message);}
try
{
    if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Native Windows/Linux required");
    OwnedProcesses.Enable();
    var build=await tools.Command(dotnet,["build","headless-core/LocalWebProbe","-c","Release","--nologo","--disable-build-servers"]);
    File.WriteAllText(Path.Combine(evidence,"build.log"),build.Out+build.Err);
    Check.That(build.Code==0,"Release build failed; see build.log");
    phase="browser";Record("Browser: "+Browser.Executable());
    await using(var browser=await Browser.Launch(tools))
    {
        var tests=new Scenarios(tools,browser,Pass);
        var sections=new (string Name,Func<Task> Run)[]{
            ("new-project",tests.NewProject),("local-authoring-journey",tests.LocalAuthoringJourney),("integrated",tests.Integrated),("local-workspace",tests.LocalWorkspace),("negotiation",tests.Negotiation),("group-negotiation-archive",tests.GroupNegotiationArchive),("nominal",tests.Nominal),
            ("approved-base",tests.ApprovedBase),("legacy-authored",tests.LegacyAuthored),("schema-scopes",tests.SchemaScopes),("object-scopes",tests.ObjectScopes),("closed-lifecycle",tests.ClosedLifecycle),("imported-lifecycle",tests.ImportedLifecycle),("reference-lifetime",tests.ReferenceLifetime),("pair-reuse",tests.PairReuse),("target-dependencies",tests.TargetDependencies),("function-variants",tests.FunctionVariants),("nested-compound",tests.NestedCompound),("serial-lifecycle",tests.SerialLifecycle),("native-relocation",tests.NativeRelocation),("branch-transfer",tests.BranchTransfer),("cross-private-copy",tests.CrossPrivateCopy),("created-blueprints",tests.CreatedBlueprints),("typed-calls",tests.TypedCalls),
            ("semantic-navigation",tests.SemanticNavigation),("semantic-creation",tests.SemanticCreation),("semantic-metadata",tests.SemanticMetadata),("semantic-relationships",tests.SemanticRelationships),("semantic-lifecycle",tests.SemanticLifecycle),("semantic-group",tests.SemanticGroup),("native-declaration-groups",tests.NativeDeclarationGroups),("semantic-inheritance",tests.SemanticInheritance),("wide-data",tests.WideData),("typed-relationships",tests.TypedRelationships),("structured-data",tests.StructuredData),("compound-paths",tests.CompoundPaths),("fixed-typed-creation",tests.FixedTypedCreation),("nominal-authoring",tests.NominalAuthoring),("contract-authoring",tests.ContractAuthoring),("function-evolution",tests.FunctionEvolution),("connected-contract-migration",tests.ConnectedContractMigration),("native-branch",tests.NativeBranch),("native-io",tests.NativeIo),("imported-storage",tests.ImportedStorage),("imported-control-flow",tests.ImportedControlFlow),("native-property-cells",tests.NativePropertyCells),("native-property-lifecycle",tests.NativePropertyLifecycle),("native-property-scope",tests.NativePropertyScope),("native-property-values",tests.NativePropertyValues),("native-property-references",tests.NativePropertyReferences),("local-lifecycle",tests.LocalLifecycle),("flow-routes",tests.FlowRoutes),("execution-enum-lifecycle",tests.ExecutionEnumLifecycle),("set-cells",tests.SetCells),("schema-inheritance",tests.SchemaInheritance),("active-schema-inheritance",tests.ActiveSchemaInheritance),("history-workspace",tests.HistoryWorkspace),("functional-workspace",tests.FunctionalWorkspace),("instant-table",tests.InstantTable),("floating-blueprint",tests.FloatingBlueprint),("project-home",tests.ProjectHome),("confirmed-checkpoint",tests.ConfirmedCheckpoint),("incremental-pack-build",tests.IncrementalPackBuild),("development-function-build",tests.DevelopmentFunctionBuild),("development-function-invalidation",tests.DevelopmentFunctionInvalidation),("editor-example",tests.EditorExample),("resource-layout",tests.ResourceLayout),("resource-preview",tests.ResourcePreview),("runtime-package",tests.RuntimePackage),("home-runtime-export",tests.HomeRuntimeExport),("local-launch",tests.LocalLaunch),("workspace-3d",tests.Workspace3D),("local-participants",tests.LocalParticipants),("local-chat-transport",tests.LocalChatTransport),("yogi-box",tests.YogiBox),("local-supervision",tests.LocalSupervision),("helper-workspace",tests.HelperWorkspace),("agent-connections",tests.AgentConnections),("agent-authorization",tests.AgentAuthorization),("agent-turns",tests.AgentTurns),("global-helper",tests.GlobalHelper),("private-draft-recovery",tests.PrivateDraftRecovery),("worker-scalar-proposal",tests.WorkerScalarProposal),("public-projection",tests.PublicProjection),("worker-source-graph",tests.WorkerSourceGraph),("pack-configuration",tests.PackConfiguration),("local-pack-import",tests.LocalPackImport),("local-pack-graph",tests.LocalPackGraph),("stage-lifecycle",tests.StageLifecycle),("stage-interactive",tests.StageInteractive),("frame-runtime",tests.FrameRuntime),("run-output",tests.RunOutput),("surface-profiles",tests.SurfaceProfiles),("surface-profiles-large",tests.SurfaceProfilesLarge),("rig-workbench",tests.RigWorkbench),("rig-picture-timeline",tests.RigPictureTimeline),("rig-picture-runtime",tests.RigPictureRuntime),("finder-context",tests.FinderContext),("project-views",tests.ProjectViews),("compiled-element-view",tests.CompiledElementView),("view-lifecycle",tests.ViewLifecycle),("performance",()=>tests.Performance(Record))};
        AcceptanceGroups.Validate(sections.Select(x=>x.Name));
        if(args.Length>0)Check.That(section is not null&&sections.Any(x=>x.Name==section)||group is not null&&AcceptanceGroups.All.ContainsKey(group),"Unknown focused section or group");
        if(group is not null)Record("Focused group "+group+": "+string.Join(", ",AcceptanceGroups.All[group]));
        foreach(var item in sections.Where(x=>(section is null||x.Name==section)&&(group is null||AcceptanceGroups.All[group].Contains(x.Name,StringComparer.Ordinal))))
        {
            if(section is null&&item.Name=="compiled-element-view"&&
                (Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is null||
                 Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST") is null))
            {optionalSkipped.Add(item.Name);Record("SKIP compiled-element-view: optional precompiled browser bundle not configured");continue;}
            phase=item.Name;await item.Run();
        }
    }
    phase="cleanup";reaped=await OwnedProcesses.Reap();
    success=true;phase="complete";
}
catch(Exception e){error=e.ToString();Record("FAIL "+phase+": "+error);try{reaped+=await OwnedProcesses.Reap();}catch(Exception cleanup){Record("Cleanup: "+cleanup.Message);}}
finally
{
    if(success)
    {
        try{Directory.Delete(work,true);}
        catch(Exception cleanup) when(cleanup is IOException or UnauthorizedAccessException)
        {success=false;phase="cleanup";error=cleanup.Message;Record("FAIL cleanup: "+error);}
    }
    var status=new{success,phase,passes,elapsed_seconds=clock.Elapsed.TotalSeconds,host=Environment.OSVersion.Platform.ToString(),linux_reaped=OperatingSystem.IsLinux()?reaped:(int?)null,linux_remaining=OperatingSystem.IsLinux()&&success?0:(int?)null,error,optional_skipped=optionalSkipped.ToArray(),
        coverage=group is not null?"focused native group: "+group:section is null?"native C# acceptance; see scenario coverage matrix":"focused native section: "+section};
    File.WriteAllText(Path.Combine(evidence,"status.json"),JsonSerializer.Serialize(status,new JsonSerializerOptions{WriteIndented=true}));
    Record((success?"COMPLETE":"FAILED")+$": {passes} PASS lines; {clock.Elapsed.TotalSeconds:F1} seconds; evidence {evidence}");
    if(success&&File.Exists(Path.Combine(evidence,"integrated-performance.json")))Record("Performance report: "+Path.Combine(evidence,"integrated-performance.json"));
}
return success?0:1;
