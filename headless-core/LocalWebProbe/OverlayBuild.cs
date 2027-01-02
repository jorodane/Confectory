using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
using Confectory.Core;
using Confectory.Headless.Legacy;
using Confectory.Headless.Core;

// Explicit host CLI proof. No source path or executable text is accepted.
internal static class OverlayBuild
{
    const string FunctionId = "Probe.Overlay::Evaluate";
    const string Source = """
        using Confectory.Headless.Contracts;
        public static class FunctionBody
        {
            public static long Invoke(IReadOnlyData data, long argument) =>
                checked(data.GetInt64("Value") * 2);
        }
        """;

    static T ReadExact<T>(string store, long revision,
        Func<TargetProjectBaseline, string, RevisionJournal, IReadOnlyDictionary<RevisionTarget, TargetProjectField>, BlueprintScopeIndex, SchemaParentCatalog?, KindAuthoring?, ContractAuthoring?, FunctionCreation?, ObjectCreationSpec?, TypedPackTransfer.Plan?, ProjectConfiguration?, NativeViewSettings, NativePresentation, T> read,string? snapshotApproval=null,Action<TargetJournalDirectory,TargetProjectBaseline,string>? readResources=null,string? buildApproval=null)
    {
        // Hold the same exclusive writer boundary as the server while verifying
        // and replaying. Reject incomplete tails rather than repairing in a build.
        using (var directory = TargetJournalDirectory.Open(store, create: false))
        {
            var (baseline, scope, verify) = TargetProjectBaseline.Open(directory, null,out var baselineBytes);
            var descriptors = baseline.Objects.SelectMany(item => item.Fields.Select(field =>
                (Target: new RevisionTarget(item.Id, field.Name), Field: field)))
                .ToDictionary(pair => pair.Target, pair => pair.Field);
            var schemaAdds = (baseline.Reconstruction?.SchemaAddTargets() ?? []).ToDictionary(target => target.Target);
            var dynamicSchemas = new DynamicSchemaTargets(baseline, descriptors);
            var creation = baseline.ObjectCreation();
            var functions=FunctionCreation.Admit(baseline.Reconstruction);
            var blueprints=new BlueprintScopeIndex(baseline,descriptors.Keys,functions,creation);
            var presentation=new NativePresentation(baseline.Reconstruction,blueprints);
            var targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            var semantic=SemanticDeclarationCreation.Admit(baseline.Reconstruction,creation,functions);
            var viewSettings=NativeViewSettings.Admit(baseline.Reconstruction);
            semantic?.AttachViews(viewSettings);
            var projectConfig=ProjectConfiguration.Admit(baseline.Reconstruction);
            projectConfig?.BindInitial(descriptors.Keys);
            var typedData=baseline.TypedData();
            var mixedSave=new MixedAuthoredSave(baseline,blueprints,typedData,functions,semantic,targetBodies);
            var kinds=KindAuthoring.Admit(baseline,creation,typedData);
            var contracts=ContractAuthoring.Admit(baseline,creation,typedData,semantic);
            presentation.Attach(contracts,creation,typedData?.Widgets);blueprints.AttachPresentation(presentation.Target);
            projectConfig?.AttachWidgetFunctions(functions);
            projectConfig?.AttachManagedOwners(new(creation,typedData,semantic,kinds,contracts,functions),baseline.CreatorHash is null&&!baseline.DurableCollaboration);
            semantic?.TypedTransfer?.AttachNominal(kinds,contracts);
            if(contracts is not null){functions?.AttachNominalTypes(contracts);if(typedData is not null){functions?.AttachPrivateSlots(contracts,typedData,creation,baseline.Reconstruction);functions?.AttachCapturedDonors(baseline.Reconstruction,typedData,contracts);}}
            var reservations=new DeclarationReservations(creation,functions,semantic,kinds,contracts,blueprints,viewSettings,presentation,typedData?.OwnedTrees,mixedSave);
            var schemaParents=SchemaParentCatalog.Admit(baseline.Reconstruction,baseline.ActiveSchemaParents,baseline.OptionalSchemaInheritance,baseline.WritableOptionalInheritance);
            schemaParents?.AttachValidator(typedData);
            if(schemaParents is not null)
                foreach(var item in schemaParents.InitialFields())descriptors.Add(new(item.Id,item.Field.Name),item.Field);
            if(semantic is not null)
                foreach(var item in semantic.InitialFields())
                    foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
            using var file = directory.OpenJournal(create: false);
            void VerifySnapshot()
            {
                if(snapshotApproval is null)return;
                directory.VerifyJournal(file);verify();
                if(SnapshotDigest(baselineBytes,file)!=snapshotApproval)throw new InvalidDataException("Exact approved snapshot bytes required");
                directory.VerifyJournal(file);verify();
            }
            VerifySnapshot();
            var replayRig=baseline.Reconstruction?.RigAssets();
            var journal = new RevisionJournal(file, false, scope,
                descriptors.ToDictionary(pair => pair.Key, pair => new RevisionValue(1, pair.Value.Value)),
                (target, data) => functions?.ChainField(target,data)==true||replayRig?.ValidCreated(target,data)==true||functions?.PrivateSlots?.Shape(target,data)==true||typedData?.OwnedTrees?.Shape(target,data)==true||blueprints.JournalReturnInverseBinding(target,data)|| (presentation.Target(target)?presentation.JournalLabel(target,data)||presentation.Valid(target,data):TypedPackTransfer.IsTarget(target)?semantic?.TypedTransfer?.Shape(target,data)==true:projectConfig is not null&&(projectConfig.IsTarget(target)||projectConfig.IsImport(target)||projectConfig.IsReusable(target)||projectConfig.IsManaged(target)||target==projectConfig.ResolutionTarget)?projectConfig.Valid(target,data):viewSettings.Target(target)?viewSettings.Valid(target,data):blueprints.IsReorderValue(target)?blueprints.ValidReorderValue(target,data):functions?.IsEditValue(target)==true?functions.ValidEdit(target,data):contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?contracts.ValidEdit(target,data):
                    kinds?.IsMemberTarget(target)==true?kinds.ValidEdit(target,data):
                    target.FieldId==SchemaParentCatalog.Field?schemaParents?.Valid(target,data)==true:
                    SchemaParentCatalog.IsValue(target)?schemaParents?.ValidValue(target,data)==true:
                    typedData?.Find(target) is not null?typedData.Valid(target,data):
                    semantic is not null&&SemanticDeclarationCreation.IsMetadata(target)?(semantic.ValidMetadata(target,data)||semantic.JournalGroupShape(target,data)):
                    creation?.JournalSpecialValue(target,data)==true || (descriptors.TryGetValue(target, out var field) ? field.Writable &&
                    TargetProjectBaseline.AdmissibleEdit(field,data,baseline.Reconstruction?.NominalTypes(),target,baseline.ReferenceFields(),typedData?.Widgets) &&
                    (!schemaAdds.TryGetValue(target, out var schema) || schema.Valid(data)) : dynamicSchemas.Valid(target, data) || creation?.ValidField(target,data) == true || blueprints.Valid(target,data)==true || functions?.ValidBody(target,data)==true || targetBodies?.Valid(target,data)==true || semantic?.ValidField(target,data)==true)),
                () => { directory.VerifyJournal(file); verify(); }, recoverIncompleteTail: false, validateCommit: (frame, state) => blueprints.NodeReviews.Validate(frame,state,presentation,commit=>(typedData?.Widgets??functions?.GameWidgets)?.Valid(commit.Changes,t=>state[t].Value)!=false&&(baseline.Reconstruction?.RigAssets()?.ValidateCommit(commit,state,typedData?.Widgets)??true) && (projectConfig?.ValidateCommit(commit,state,typedData?.Widgets)??!commit.Changes.Any(change=>(change.Target.FieldId is ProjectConfiguration.Field or ProjectConfiguration.ImportField or ProjectConfiguration.ResolutionField)||ProjectConfiguration.IsReusableField(change.Target.FieldId)||ProjectConfiguration.IsManagedField(change.Target.FieldId))) && presentation.ValidateCommit(commit,state) && viewSettings.ValidateCommit(commit,state,creation) && SchemaAddTarget.ValidateCommit(commit, state, schemaAdds) && dynamicSchemas.ValidateCommit(commit, state) && reservations.ValidateCommit(commit,state) && (schemaParents?.ValidateCommit(commit)??!commit.Changes.Any(change=>change.Target.FieldId==SchemaParentCatalog.Field)) && mixedSave.ValidateTargetBodies(commit,state) && mixedSave.ValidateGraphs(commit,state) && (typedData?.OwnedTrees?.IsStructure(commit)==true||mixedSave.ValidateTyped(commit,state)) && (creation?.Lifetime?.Valid(commit.Changes,creation)??true)), createTarget: (target,value) => replayRig?.Initial(creation,target,value)==true||functions?.PrivateSlots?.Shape(target,value)==true||typedData?.OwnedTrees?.Shape(target,value)==true||presentation.JournalLabel(target,value)||presentation.Valid(target,value)||projectConfig?.Valid(target,value)==true||viewSettings.CanInitialize(target,value)||blueprints.CanReorder(target)&&blueprints.ValidReorderValue(target,value)||contracts?.CanInitialize(target,value)==true || kinds?.CanInitialize(target,value)==true || schemaParents?.CanInitializeValue(target,value)==true || dynamicSchemas.Valid(target,value) || creation?.CanInitialize(target,value) == true || blueprints.Valid(target,value)==true || functions?.CanInitialize(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.CanInitialize(target,value)==true||semantic?.JournalGroupShape(target,value)==true, onApplied: commit=>{replayRig?.Observe(commit);projectConfig?.ObserveApplied(commit);if(projectConfig is not null&&commit.Changes.Any(change=>projectConfig.IsReusable(change.Target))){blueprints.SyncReusable(projectConfig.Reusable.Select(row=>row.Value));viewSettings.SyncReusable(projectConfig.Reusable.Select(row=>row.Value));}viewSettings.ObserveApplied(commit,creation);kinds?.ObserveApplied(commit);contracts?.ObserveApplied(commit);creation?.ObserveApplied(commit,presentation.IsDisplayReceipt(commit));contracts?.ObserveSchemaGrowth(commit);functions?.ObserveApplied(commit);contracts?.ObserveFunction(commit,functions);functions?.PrivateSlots?.ObserveApplied(commit);blueprints.ObserveApplied(commit,presentation.IsDisplayReceipt(commit));semantic?.ObserveApplied(commit);if(typedData?.OwnedTrees?.ObserveApplied(commit,presentation.IsDisplayReceipt(commit))!=true)typedData?.ObserveApplied(commit);schemaParents?.ObserveApplied(commit);presentation.ObserveDeclarations(commit,creation,functions);presentation.ObserveContracts(commit);presentation.ObserveGraph(commit);},allowGroupedTouch:(commit,target)=>functions?.PortGraphTouch(commit,target)==true||functions?.PrivateSlots?.AllowsTouch(commit,target)==true||typedData?.OwnedTrees?.AllowsTouch(commit,target)==true||typedData?.AllowGroupedTouch(commit,target)==true||blueprints.AllowsEnumTouch(commit,target)||creation?.AllowsGroupedTouch(commit,target)==true,validateUnmaterializedWorkerDependency:presentation.WorkerVirtualCompoundDependency,
                    projectedContract:(frame,state)=>functions?.Adoption(frame,state)==true,
                    expandedDeclaration:frame=>functions?.ExpandedDeclaration(frame)==true,
                    exactWorkerBundle:(frame,state)=>functions?.Adoption(frame,state)==true?true:functions?.IsRewire(frame.Changes[0].Target)==true?functions.ExactRewire(frame,state):functions?.ValidPanel(frame,state)==true||contracts?.ReviewedModule(frame,state)==true,
                    declarationDefault:frame=>functions?.DisplayDefault(frame));
            foreach(var row in replayRig?.NewDocuments()??[])
                descriptors.Add(row.Target,new(RigAssetCatalog.Field,row.Type,true,JsonSerializer.SerializeToElement("")));
            foreach(var slot in replayRig?.CreatedVariants??[])
                descriptors.Add(slot,new(RigAssetCatalog.Field,RigAssetCatalog.VariantType,true,JsonSerializer.SerializeToElement("")));
            foreach(var rig in replayRig?.Pairs??[])if(!rig.ValidSprites(journal.Get(rig.Render).Value.GetString()!,typedData?.Widgets,t=>journal.Get(t).Value))
                throw new InvalidDataException("Unresolved Sprite frame in approved project");
            if((typedData?.Widgets??functions?.GameWidgets)?.Valid([],t=>journal.Get(t).Value,true)==false)throw new InvalidDataException("Invalid confirmed UIOrder widget layout");
            if (journal.Revision != revision)
                throw new InvalidOperationException("Exact current confirmed overlay revision required");
            VerifySnapshot();
            // Replay always uses the exact archived identity. For a Home
            // snapshot independently prove the host's replacement approval
            // before consuming it, including the full template and tool set.
            if(snapshotApproval!=null&&buildApproval!=null&&baseline.Reconstruction is {} stored&&stored.Approval!=buildApproval)
            {
                var ns=stored.CatalogManifests().First().Manifest.Namespace;
                if(!ns.StartsWith("Project.",StringComparison.Ordinal))throw new InvalidDataException("Expected Home template");
                var current=ProjectViewPacks.Verify(new(ns["Project.".Length..],AllowPacks:true),stored).Inputs;
                if(current.Approval!=buildApproval)throw new InvalidDataException("Current template approval differs");
                baseline=baseline with {Reconstruction=current};
            }
            readResources?.Invoke(directory,baseline,scope);
            return read(baseline, scope, journal, descriptors,blueprints,schemaParents,kinds,contracts,functions,creation,semantic?.TypedTransfer?.Active?.Plan,projectConfig,viewSettings,presentation);
        }
    }

    internal static void VerifyReusableRegistration(string store,string approval,string packageRoot,string digest,long? resourceRevision=null)
    {
        ManagedResourceLedger.ExportCopy? resources=null;
        ReadExact(store,0,(baseline,scope,journal,descriptors,blueprints,parents,kinds,contracts,functions,creation,transfer,configuration,_,_)=>
        {
            var inputs=baseline.Reconstruction??throw new InvalidDataException("Admitted consumer project required");
            if(inputs.Approval!=approval||baseline.CreatorHash is not null||baseline.DurableCollaboration)
                throw new InvalidDataException("Exact fresh local consumer approval required");
            ReusablePackExport.VerifyRegistration(inputs,store,packageRoot,digest,resources);return true;
        },readResources:resourceRevision is null?null:(directory,baseline,scope)=>
        {
            if(baseline.Reconstruction?.Approval!=approval||baseline.CreatorHash is not null||baseline.DurableCollaboration)
                throw new InvalidDataException("Exact fresh local consumer approval required");
            resources=ReadResourceCopy(directory,store,scope,resourceRevision.Value);
        });
    }

    internal static void ImportReusableRegistration(string store,string approval,string packageRoot,string digest,long resourceRevision)
    {
        object? result=null;string? selected=null;
        ReadExact(store,0,(baseline,scope,journal,descriptors,blueprints,parents,kinds,contracts,functions,creation,transfer,configuration,_,_)=>true,
            readResources:(directory,baseline,scope)=>
            {
                var inputs=baseline.Reconstruction??throw new InvalidDataException("Admitted consumer project required");
                if(inputs.Approval!=approval||baseline.CreatorHash is not null||baseline.DurableCollaboration)
                    throw new InvalidDataException("Exact fresh local consumer approval required");
                var closure=ReusablePackExport.CaptureRegistration(inputs,store,packageRoot,digest);
                selected=closure.Selected;
                ManagedResourceLedger.ValidateClosureInput(closure.Items);
                bool exists=directory.JournalExists(ManagedResourceLedger.Name);
                if(!exists)
                {
                    if(resourceRevision!=0)throw new InvalidOperationException("Exact current resource revision required");
                    ManagedResourceLedger.ValidateFreshClosure(closure.Items);
                }
                string key=ResourceKey(store,scope);
                using var resources=new ManagedResourceLedger(directory,!exists,key);
                result=resources.ImportClosure(resourceRevision,closure.Items);
            });
        Console.WriteLine(JsonSerializer.Serialize(new{imported=true,selected,digest,projectRevision=0,resources=result,compiled=false,executed=false},new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    static string ResourceKey(string store,string scope)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(store))+"\n"+scope)));
    static ManagedResourceLedger.ExportCopy ReadResourceCopy(TargetJournalDirectory directory,string store,string scope,long revision)
    {
        if(!directory.JournalExists(ManagedResourceLedger.Name))
        {
            if(revision!=0)throw new InvalidOperationException("Exact current resource revision required");
            return new(0,[],[]);
        }
        string key=ResourceKey(store,scope);
        using var resources=new ManagedResourceLedger(directory,false,key);
        return resources.Export(revision);
    }

    // Only fixed numeric diagnostics may cross from the worker to Home logs.
    // Run only inside the isolated one-invocation Action child, before loading
    // any provider. Keep the SDK's csc command-line path for all other jobs.
    // The response file is made by RoslynCompiler, never supplied by MCP.
    sealed class PrivateEmission(CancellationToken lifetime)
    {
        // Per closure only. Hold trusted contract metadata, never guest code,
        // arguments, providers, an AssemblyLoadContext or an invocation.
        string? activeCompiler;
        readonly Dictionary<(string,Microsoft.CodeAnalysis.MetadataReferenceProperties),Microsoft.CodeAnalysis.PortableExecutableReference> framework=new();
        public int Count {get;private set;}
        public long Milliseconds {get;private set;}
        public (string Diagnostics,byte[]? Assembly)? Compile(string compiler,string response,string output,IReadOnlyDictionary<string,byte[]> images)
        {
            var watch=System.Diagnostics.Stopwatch.StartNew();
            lifetime.ThrowIfCancellationRequested();
            if(activeCompiler!=null&&compiler!=activeCompiler)return null;
            var sdkDir=Path.GetDirectoryName(compiler)!;
            if(activeCompiler==null)foreach(var assembly in new[]{typeof(Microsoft.CodeAnalysis.Compilation).Assembly,
                typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly}){
                string path=assembly.Location;
                if(string.IsNullOrEmpty(path))return null;
                string expected=Path.Combine(sdkDir,Path.GetFileName(path));
                if(!File.Exists(expected)||ActionUnits.HashFile(expected)!=ActionUnits.HashFile(path))return null;
            }
            activeCompiler=compiler;
            var options=Microsoft.CodeAnalysis.CSharp.CSharpCommandLineParser.Default.Parse(
                new[]{"@"+response},Environment.CurrentDirectory,null,null);
            if(options.Errors.Length!=0||options.CompilationOptions.OutputKind!=Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary||
               !options.CompilationOptions.Deterministic||options.OutputFileName!=Path.GetFileName(output)||
               options.CompilationName!=Path.GetFileNameWithoutExtension(output)||options.AnalyzerReferences.Length!=0||
               options.SourceFiles.Any(f=>f.IsScript))return null;
            using var limit=CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            limit.CancelAfter(TimeSpan.FromSeconds(90));
            var token=limit.Token;
            var references=options.MetadataReferences.Select(r=>{
                if(!images.TryGetValue(r.Reference,out var image)){
                    if(Path.GetDirectoryName(r.Reference)!=Path.GetDirectoryName(Path.GetDirectoryName(output)))
                        throw new InvalidDataException("Unexpected external reference in hosted compilation");
                    return Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(r.Reference,r.Properties);
                }
                var key=(r.Reference,r.Properties);
                if(!framework.TryGetValue(key,out var bound))
                    framework.Add(key,bound=Microsoft.CodeAnalysis.MetadataReference.CreateFromImage(
                        image,r.Properties,filePath:r.Reference));
                return bound;
            });
            var trees=options.SourceFiles.Select(f=>Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
                File.ReadAllText(f.Path),options.ParseOptions,f.Path,Encoding.UTF8,token));
            var library=Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create(options.CompilationName,
                trees,references,options.CompilationOptions);
            using var bytes=new MemoryStream();
            var result=library.Emit(bytes,options:options.EmitOptions,cancellationToken:token);
            Count++;
            Milliseconds+=watch.ElapsedMilliseconds;
            string diagnostic=string.Join("\n",result.Diagnostics.Where(d=>d.Severity==Microsoft.CodeAnalysis.DiagnosticSeverity.Error));
            return (diagnostic,result.Success?bytes.ToArray():null);
        }
    }

    internal sealed record ActionCosts(long readMs,long stagedBytes,int stagedFiles,long callMs,
        long finalCheckMs,long totalMs,long decodedMs=0,long stampMs=0,int replay=0,long compilerCheckMs=0,long stageMs=0,
        long overlayMs=0,long scanMs=0,long bindAndCheckMs=0,long proofMs=0,long proofBytes=0,long paths=0,long invokeMs=0,long observedMs=0,long toolMs=0,long kindMs=0,int uniqueReads=0,int duplicateReads=0,int hostedCompiles=0,long hostedMs=0,bool rebound=false);

    // Keep the selection, all provider pins (including order and duplicates)
    // and ABI exact. Only scalar/value-array contents may vary. A sealed
    // public ABI can outlive a client. No caller chooses a cache locator,
    // and neither a digest nor an entry grants permission to run.
    internal static string ActionBasis(ContextInvocation call,long revision,string? approval,string? sourceApproval,string target,string snapshot)
    {
        static bool Value(JsonElement x)=>x.ValueKind is JsonValueKind.Number or JsonValueKind.String
            or JsonValueKind.True or JsonValueKind.False;
        static string Shape(JsonElement x)
        {
            if(Value(x))return x.ValueKind switch {
                JsonValueKind.Number=>"number",JsonValueKind.String=>"string",_=>"bool"};
            if(x.ValueKind==JsonValueKind.Array&&x.GetArrayLength()!=0&&x.EnumerateArray().All(Value))return "values";
            return JsonData.Digest(x);
        }
        var pins=call.Args.EnumerateArray().Select(Shape).ToArray();
        // Includes exact embedded target tool and configuration bytes.
        var modules=new[]{typeof(OverlayBuild),typeof(LegacyWorkspace),typeof(Registry),ActionUnits.CompilerType}
            .Select(t=>new{t.Module.ModuleVersionId,hash=JsonData.HashBytes(File.ReadAllBytes(t.Assembly.Location))}).ToArray();
        return JsonData.Digest(new{revision,approval,sourceApproval,target,snapshot,modules,call.Selected,
            call.SelectedObjects,call.Owner,call.Function,call.Provider,call.Signature,pins});
    }

    // Only project-declared, closed expressions with a single contract,
    // implementation and link. Reconstruct the interface from the newly
    // authorized declaration, never a cached invocation or arbitrary DLL.
    internal static bool ValueCandidate(HelperAction tool)=>tool is {
        Blueprint:false,ExistingContext:false,PackVersion:null,References:null,Linked:null,SentenceProgram:null,
        Declaration:{HasReferences:false,FrameMode:null,Outputs.Length:>0}} && tool.Owner==tool.Function;
    internal static string LinkDigest(ContextInvocation call,string approval,SharedLegacyClosure abi)=>
        JsonData.Digest(new{domain="closed-expression-v1",abi,
            shape=ActionBasis(call,0,approval,null,abi.Target,"confirmed-code")});
    internal static ActionUnits.Entry? BindValue(OwnerBuildImage.ValueProof proof,ActionUnits.Unit[] units,
        NativeContextAction current,ContextInvocation call,TargetCollaborationProbe.HomeSnapshot snapshot,
        string target,string? source)
    {
        if(units.Length!=3||current.Owner!=call.Function||call.Selected!=call.Function||call.Owner!=call.Function||
           current.Function!=call.Function||current.Provider!=call.Provider||current.Signature!=call.Signature||
           current.HasReferences||current.Outputs.Length==0||current.FrameMode!=null||
           current.Contracts==null||current.Contracts.Any(c=>c.IsValueObject)||call.UsesReferences||
           !JsonElement.DeepEquals(current.Normalize(call).Args,call.Args))return null;
        string function=current.Function;
        SharedLegacyBinary Unit(int i,string role,string owner)=>
            new(units[i].Key,"HC_"+units[i].Key,role,owner,units[i].Hash);
        var link=Unit(2,"link",function);
        var binaries=new[]{Unit(0,"contract",PackPaths.Namespace(function)),
            Unit(1,"implementation",current.Provider),link}.OrderBy(b=>b.Id,StringComparer.Ordinal).ToArray();
        var id=JsonData.Digest(new{function,target,entry=link.Id,binaries});
        var abi=new SharedLegacyClosure(id,function,target,link.Name,current.Inputs.Select(p=>p.Type).ToArray(),
            current.ReturnType,binaries,Outputs:current.Outputs);
        if(LinkDigest(call,snapshot.Approval,abi)!=proof.LinkDigest)return null;
        return new(ActionBasis(call,snapshot.Revision,snapshot.Approval,source,target,snapshot.Digest),proof.Compiler,Shared:abi);
    }

    // Only the existing private context command can call this path. Completed workers
    // never accept another invocation. A cache miss goes back to reconstruction
    // before emitting the compilation record or entering any provider.
    internal static bool TryPrivateDispatch(string store,long revision,string approval,string target,
        string digest,string? sourceApproval,ContextInvocation context,ActionUnits.Packet packet,
        Task<(string Stamp,long Ms,ActionUnits.Attestation Evidence)> compiler,System.Diagnostics.Stopwatch started,long decodedMs,
        CancellationToken cancellation)
    {
        if(RuntimeCheckpointLaunch.TakeLaunchEnvironment()!=null)
            throw new InvalidDataException("Runtime checkpoint cannot be attached to an Action");
        Environment.SetEnvironmentVariable(NativeReuse,null);
        var prepared=packet.Prepared!;
        var units=packet.Units;
        var clock=System.Diagnostics.Stopwatch.StartNew();
        bool matches=target is ("portable" or "windows" or "linux")&&(target!="linux"||OperatingSystem.IsLinux())&&
            prepared.Basis==ActionBasis(context,revision,approval,sourceApproval,target,digest);
        if(!matches){
            compiler.GetAwaiter().GetResult();
            return false;
        }
        void Verify()
        {
            using var root=TargetJournalDirectory.Open(store,false);
            var (baseline,verify)=root.OpenBaseline(null);
            using var journal=root.OpenJournal(false);
            root.VerifyJournal(journal);verify();
            if(SnapshotDigest(baseline,journal)!=digest)throw new InvalidDataException("Private action snapshot changed");
            root.VerifyJournal(journal);verify();
        }
        Verify();
        long readMs=clock.ElapsedMilliseconds;
        var verification=compiler.GetAwaiter().GetResult();
        long kindAt=clock.ElapsedMilliseconds;
        if(verification.Stamp!=prepared.Compiler||
            prepared.Tool!=null&&DotNetToolEnvironment.Stamp(DotNetToolEnvironment.FindSdk(),verification.Evidence.Hash)!=prepared.Tool)return false;
        long verifiedMs=clock.ElapsedMilliseconds;
        cancellation.ThrowIfCancellationRequested();
        var original=Console.Out;
        var proof=new ActionUnits(original,units){Prepared=prepared};
        foreach(var u in units)proof.Record(u.Key,proof.Lookup(u.Key)!);
        proof.Seal();
        long invokeAt=clock.ElapsedMilliseconds;
        TypedLegacyResult result;
        using var printed=new StringWriter();
        try{
            Console.SetOut(printed);
            result=LegacyWorkspace.InvokePrepared(prepared,units,context.Args,cancellation);
        }finally{Console.SetOut(original);}
        long returnedMs=clock.ElapsedMilliseconds;
        Verify();
        Console.WriteLine(JsonSerializer.Serialize(new{revision,approval,sourceApproval,target,executed=true,
            context=JsonData.Digest(context),contextResult=result.Value,selectedBody=prepared.Typed?.BodyTarget,stdout=printed.ToString(),
            actionTiming=new{replay=packet.Rebound?0:1,rebound=packet.Rebound,decodedMs,stampMs=verification.Ms,readMs,stagedFiles=0,stagedBytes=0,compilerCheckMs=verifiedMs-readMs,
                uniqueReads=verification.Evidence.Files,duplicateReads=verification.Evidence.Hits,
                kindMs=verifiedMs-kindAt,invokeMs=returnedMs-invokeAt,
                callMs=returnedMs-verifiedMs,finalCheckMs=clock.ElapsedMilliseconds-returnedMs,totalMs=started.ElapsedMilliseconds}}));
        return true;
    }

    internal static string SnapshotDigest(byte[] baseline,FileStream journal)=>
        SnapshotDigest(baseline,journal,null,out _);

    // Verify a signed ancestor while hashing the current immutable snapshot.
    // Neither an extra journal traversal nor a timestamp-based trust shortcut.
    internal static string SnapshotDigest(byte[] baseline,FileStream journal,OwnerBuildImage.ValueProof? prior,out bool ancestor)
    {
        long position=journal.Position;
        ancestor=false;
        try
        {
            journal.Position=0;
            var hash=JsonData.HashBytes(baseline);
            string Digest(byte[] bytes)=>JsonData.Digest(new {baseline=hash,journal=Convert.ToHexString(bytes)});
            if(prior==null||prior.JournalLength<=0||prior.JournalLength>journal.Length)
                return Digest(System.Security.Cryptography.SHA256.HashData(journal));
            using var input=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
            byte[] buffer=new byte[32768];
            void Consume(long bytes)
            {
                while(bytes>0){
                    int n=journal.Read(buffer,0,(int)Math.Min(buffer.Length,bytes));
                    if(n==0)throw new EndOfStreamException();
                    input.AppendData(buffer,0,n);
                    bytes-=n;
                }
            }
            Consume(prior.JournalLength);
            ancestor=Digest(input.GetCurrentHash())==prior.Snapshot;
            Consume(journal.Length-prior.JournalLength);
            return Digest(input.GetHashAndReset());
        }
        finally{journal.Position=position;}
    }

    sealed record AuthoredChange(AuthoredSourceTarget Source, string Text,BlueprintInsertion.SourceRecord? Inserted=null,bool CreatedFunction=false,bool AddedTargetBody=false);

    static AuthoredChange[] AuthoredChanges(TargetProjectBaseline baseline, RevisionJournal journal,BlueprintScopeIndex blueprints,FunctionCreation? functions,AuthoredSourceTarget[]? index=null)
    {
        return (index ?? baseline.Reconstruction?.AuthoredTargets() ?? []).Select(source =>
            new AuthoredChange(source, functions?.WidgetSource(source.Target,journal)??journal.Get(source.Target).Value.GetString()!))
            .Where(change => change.Source.Text != change.Text)
            .Concat(InsertedChanges()).Concat(FunctionChanges()).Concat(TargetBodyChanges()).Concat(TargetGraphChanges())
            .OrderBy(change => change.Source.Target.ObjectId, StringComparer.Ordinal)
            .ThenBy(change => change.Source.Target.FieldId, StringComparer.Ordinal).ToArray();
        IEnumerable<AuthoredChange> TargetBodyChanges()
        {
            var targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            if(targetBodies is null)yield break;
            foreach(var addition in targetBodies.Created(journal))
                yield return new(new(addition.Slot.Target,addition.Slot.BodyPath,null,""),addition.Text,AddedTargetBody:true);
            foreach(var lifecycle in targetBodies.Lifecycle(journal))
                yield return new(new(TargetBodySpec.Presence(lifecycle.Slot),lifecycle.Slot.BodyPath,null,""),
                    lifecycle.Presence.Value.GetRawText(),AddedTargetBody:true);
        }
        IEnumerable<AuthoredChange> TargetGraphChanges()
        {
            foreach(var entry in blueprints.TargetGraphs.Entries)
            {
                yield return new(new(entry.Lifecycle,entry.GraphPath,null,""),journal.Get(entry.Lifecycle).Value.GetRawText(),AddedTargetBody:true);
                if(blueprints.TargetGraphs.ActiveScope(entry.Scope))
                    yield return new(new(entry.Node,entry.NodePath,CreatedBlueprint.Node,""),journal.Get(entry.Node).Value.GetString()!,AddedTargetBody:true);
            }
        }
        IEnumerable<AuthoredChange> FunctionChanges()
        {
            if(functions is null)yield break;
            foreach(var provider in functions.AdditionalProviders())
                foreach(var source in functions.ProviderAuthored(provider))
                    yield return new(source,journal.Get(source.Target).Value.GetString()!,CreatedFunction:true);
            foreach(var function in functions.Created(journal))
                yield return new(new(functions.SourceTarget(function.Name,function.Definition.Blueprint),
                    function.Definition.Blueprint?functions.NodePath(function.Name):functions.BodyPath(function.Name),
                    function.Definition.Blueprint?CreatedBlueprint.Node:null,""),function.Text,CreatedFunction:true);
        }
        IEnumerable<AuthoredChange> InsertedChanges()
        {
            foreach(var slot in blueprints.Active(journal))
                foreach(var record in slot.Records)
                    yield return new(new(record.Target,record.Path,record.Key,""),slot.RecordText(record,journal.Get),record);
            foreach(var record in blueprints.InnerRecords())
                yield return new(new(record.Target,record.Path,record.Key,""),journal.Get(record.Target).Value.GetString()!,record);
            foreach(var record in blueprints.CopyRecords().Concat(blueprints.Scopes.Where(s=>blueprints.TargetGraphs.ActiveScope(s.Id)).SelectMany(s=>s.Insertion?.Relocation.Linked??[])))
                yield return new(new(record.Target,record.Path,record.Key,""),journal.Get(record.Target).Value.GetString()!,record);
        }
    }

    static string ConfirmedStateDigest(RevisionJournal journal, IEnumerable<RevisionTarget> targets) =>
        JsonData.Digest(targets.OrderBy(target => target.ObjectId, StringComparer.Ordinal)
            .ThenBy(target => target.FieldId, StringComparer.Ordinal)
            .Select(target => new { target, saved = journal.Get(target) }).ToArray());

    static string? AuthoredDigest(string identity, long revision, RevisionJournal journal, AuthoredChange[] changes,bool calls) =>
        changes.Length == 0&&!calls ? null : JsonData.Digest(new
        {
            format = "confirmed-authored-v1", identity, revision, state=ConfirmedStateDigest(journal,journal.Targets()),
            changes = changes.Select(change => new { change.Source.Target, change.Text }).ToArray()
        });

    // Dedicated immutable Home snapshot gate for the explicit closed
    // data-only catalog profile. The old authored inspection command
    // retains its original contract and never silently falls back.
    public static void InspectClosedHome(string store,long revision,string approval,string snapshotApproval)
    {
        var receipt=ReadExact(store,revision,(baseline,scope,journal,descriptors,blueprints,schemaParents,kinds,contracts,functions,creation,_,configuration,_,_)=>
        {
            if(baseline.Reconstruction?.Selection is not {Authored:false,ObjectSchema:ObjectCreationSpec.DataScope}||
                baseline.Reconstruction.Approval!=approval||creation?.RemovalProof!=true||
                AuthoredChanges(baseline,journal,blueprints,functions).Length!=0||blueprints.HasEnumEdits||blueprints.Active(journal).Any(slot=>slot.IsCall))
                throw new InvalidOperationException("Exact closed data-only project approval required");
            return new{identity=scope,revision,sourceApproval=(string?)null,changes=Array.Empty<object>()};
        },snapshotApproval);
        Console.WriteLine(JsonSerializer.Serialize(receipt,new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    public static void InspectAuthored(string store, long revision, string approval,string? snapshotApproval=null)
    {
        var review=ReadExact(store,revision,(baseline,scope,journal,_,blueprints,_,_,_,functions,_,_,configuration,_,_)=>
            AuthoredReview(baseline,scope,journal,blueprints,functions,configuration,revision,approval),snapshotApproval,buildApproval:approval);
        Console.WriteLine(review.ToJsonString());
    }

    // Shared by the independent inspector and the already admitted owner
    // projection. The build child verifies the exact source digest again.
    internal static JsonNode AuthoredReview(TargetProjectBaseline baseline,string scope,RevisionJournal journal,
        BlueprintScopeIndex blueprints,FunctionCreation? functions,ProjectConfiguration? configuration,
        long revision,string approval,AuthoredSourceTarget[]? index=null)
    {
        if (baseline.Reconstruction?.Selection is not { Authored: true } || baseline.Reconstruction.Approval != approval)
            throw new InvalidOperationException("Exact authored project approval required");
        var changed = AuthoredChanges(baseline, journal,blueprints,functions,index);
        var declarations=functions?.Created(journal).Select(function=>new {
            id=functions.ContractTarget(function.Name).ObjectId,implementation=functions.BodyTarget(function.Name).ObjectId,
            signature=function.Definition.Signature.Format(),caller=function.Unbound?null:functions.Anchor,
            sequence=function.Definition.Chain?.Review(),
            sourceKind=function.Definition.Blueprint?"blueprint":"csharp",
            import=function.Unbound?null:journal.Get(functions.ImportTarget(function.Name)).Value.GetString()
        }).ToArray()??[];
        var specializations=TargetBodySpec.Admit(baseline.Reconstruction,functions)?.Created(journal).Select(addition=>new{
            implementation=addition.Slot.Target.ObjectId,target=addition.Slot.Variant,path=addition.Slot.BodyPath}).ToArray()??[];

        var choice=configuration?.Current(journal);
        var selected=choice?.Pack is { } pack?configuration?.Find(pack):null;
        object? config=choice is null&&configuration?.Reusable.Any()!=true&&configuration?.LiveManaged.Any()!=true?null:new{managed=configuration!.LiveManaged.Select(p=>p.Namespace).ToArray(),pack=choice?.Pack,mode=choice?.Mode,targets=choice?.Targets,entry=configuration!.Entry(choice),packVersion=selected?.Version,source=configuration.Imported?.Summary(),reusable=configuration.Reusable.Select(row=>row.Value).Select(r=>new{r.Selected,r.Snapshot.Digest,r.Parts,assets=r.Assets.Select(item=>new{item.Id,item.Hash,item.Size}).ToArray()}).ToArray()};
        var (identity, changes, digest, declarationsResult, specializationsResult, executionEnums, projectConfiguration, packImports) = (scope, changed, AuthoredDigest(scope, revision, journal, changed,(blueprints.Active(journal).Any(slot=>slot.IsCall)||blueprints.HasEnumEdits||blueprints.CapturedReturns.HasEdits||configuration?.ReusableVersion(journal)>0||configuration?.LiveManaged.Any()==true)),declarations,specializations,blueprints.Scopes.SelectMany(scope=>scope.Routes?.ConfirmedEnums()??[]).ToArray(),config,functions?.ApprovalPackCalls(journal).Select(c=>new{c.Id,c.Version,c.Implementation,c.Alias,c.Targets,signature=c.Signature.Format()}).ToArray());
        return JsonSerializer.SerializeToNode(new { identity, revision,
            sourceApproval = digest,functionDeclarations=declarationsResult,packImports,targetBodies=specializationsResult,executionEnums,projectConfiguration,
            changes = changes.Select(change => new { change.Source.Target, change.Text }) },
            new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    internal static void RemoveImportedObjects(string path,Dictionary<string,byte[]> files,string[] deleted,bool semantic=false,bool view=false,bool nativeGroup=false)
    {
        // Private Build tree only. Reconstruct the entire known manifest
        // grammar from the admitted parser model, not a regex or text diff.
        byte[] original=files[path];
        var project=new Parser(LegacyRead.Decode(original),path).ParseManifest();
        foreach(string id in deleted)
        {
            string prefix=project.Namespace+"::";
            if(!id.StartsWith(prefix,StringComparison.Ordinal)||project.Entry==id||
                project.Targets.Values.Any(target=>target.Id==id)||
                !project.Elements.Remove(id[prefix.Length..],out var locator)||(nativeGroup?locator.Kind is not ("object" or "schema" or "function" or "implementation" or "view"):
                    view?locator.Kind!="view":semantic?locator.Kind is not ("category" or "concept"):locator.Kind!="object")||
                (semantic||view||nativeGroup)&&project.Always.Any(reference=>reference.Id==id))
                throw new InvalidDataException("Imported object removal registration mismatch");
            string objectPath=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!,locator.Path));
            if(!files.Remove(objectPath,out var bytes)||new Parser(LegacyRead.Decode(bytes),objectPath).ParseElement().Id!=id)
                throw new InvalidDataException("Imported object removal source mismatch");
            File.Delete(objectPath);
            project.Always.RemoveAll(reference=>reference.Id==id);
        }
        WriteNativeManifest(path,files,project);
    }

    internal static void WriteNativeManifest(string path,Dictionary<string,byte[]> files,Manifest project)
    {
        byte[] reconstructed=NativeManifestBytes(path,files[path],project);
        File.WriteAllBytes(path,reconstructed);files[path]=reconstructed;
    }
    internal static byte[] NativeManifestBytes(string path,byte[] original,Manifest project)
    {
        string Q(string value)=>JsonSerializer.Serialize(value);
        var text=new StringBuilder();
        text.AppendLine($"{project.Kind} {project.Namespace} version {Q(project.Version)} {{");
        if(project.Description.Length!=0)text.AppendLine($"description {Q(project.Description)};");
        if(project.Standalone is bool standalone)text.AppendLine($"standalone {(standalone?"true":"false")};");
        if(project.Entry is { } entry)text.AppendLine($"entry {entry};");
        foreach(var (name,value) in project.Dependencies)text.AppendLine($"dependency {name} version {Q(value.Version)};");
        foreach(var (name,value) in project.Registry)text.AppendLine($"registry {name} {Q(value.Path)};");
        foreach(var (name,value) in project.Targets)text.AppendLine($"target {name} {value.Id};");
        foreach(var (name,value) in project.Elements)text.AppendLine($"element {name} {value.Kind} {Q(value.Path)};");
        foreach(var reference in project.Always)text.AppendLine($"always {reference.Id};");
        text.AppendLine("}");
        byte[] reconstructed=LegacyRead.Encode(text.ToString(),LegacyRead.HasBom(original));
        var parsed=new Parser(LegacyRead.Decode(reconstructed),path).ParseManifest();
        string SemanticManifest(Manifest value)=>JsonSerializer.Serialize(new{
            value.Kind,value.Namespace,value.Version,value.Description,value.Standalone,value.Entry,
            Elements=value.Elements.Select(row=>new{row.Key,row.Value.Kind,row.Value.Path}),
            Dependencies=value.Dependencies.Select(row=>new{row.Key,row.Value.Version}),
            Registry=value.Registry.Select(row=>new{row.Key,row.Value.Path}),
            Targets=value.Targets.Select(row=>new{row.Key,row.Value.Id}),
            Always=value.Always.Select(row=>row.Id)});
        if(SemanticManifest(project)!=SemanticManifest(parsed))
            throw new InvalidDataException("Imported object removal changed unrelated manifest meaning");
        return reconstructed;
    }

    // Set only on the host's private child; removed before any tool or game runs.
    internal const string NativeReuse="CONFECTORY_HOME_NATIVE_REUSE_V1";
    internal static string NativeKey(string digest,long revision,string approval,string? source,string target,bool modsEnabled,string? resources,bool development=false)
        =>JsonData.Digest(new{digest,revision,approval,source,target,modsEnabled,resources,layout=development?Builder.DevelopmentArtifactLayout:Builder.ArtifactLayout,host=typeof(OverlayBuild).Module.ModuleVersionId});
    public static void Reconstruct(string store, long revision, string? approval = null, bool execute = true, string target = "portable", string? sourceApproval = null,string? snapshotApproval=null,ContextInvocation? context=null,bool interactiveStage=false,string? packageDirectory=null,long? resourceRevision=null,LegacyResourceSnapshot.Request? legacyResources=null,string? runtimeDirectory=null,ManagedResourceLedger.ExportCopy? approvedResources=null,bool interactiveFrame=false,ApprovedPackBuildCache.Request? packCache=null,bool developmentFunctions=false,string? packExportDirectory=null,string? packNamespace=null,bool allApprovedResources=false,ContextInvocation? compareWith=null,ContextExperimentCase.Cache? comparisonCache=null,SceneExperiment.Plan? scenePlan=null,SceneExperiment.Cache? sceneCache=null,WorkerNodeCheck? nodeCheck=null,bool modsEnabled=false,bool fixedApplication=false,CancellationToken frameCancellation=default,ActionUnits.Unit[]? actionUnits=null,long decodedMs=0,bool linkedExport=false)
    {
        if(fixedApplication&&(target is not ("portable" or "linux" or "windows")||runtimeDirectory is null||execute||
            modsEnabled||developmentFunctions||scenePlan is not null||context is not null||nodeCheck is not null||
            interactiveFrame||interactiveStage||packageDirectory is not null||packExportDirectory is not null))
            throw new InvalidDataException("Fixed application requires an explicit desktop runtime export");
        if(target=="browser"&&(runtimeDirectory is null||execute||scenePlan is not null||context is not null||packCache is not null||developmentFunctions||interactiveFrame||interactiveStage))
            throw new InvalidDataException("Explicit independent BrowserWasm static export required");
        if(target=="android"&&(runtimeDirectory is null||execute||scenePlan is not null||context is not null||packCache is not null||developmentFunctions||interactiveFrame||interactiveStage))
            throw new InvalidDataException("Explicit independent Android source export required");
        if(scenePlan is not null&&(snapshotApproval is null||scenePlan.Revision!=revision||context is not null||interactiveStage||
            (execute?!interactiveFrame:runtimeDirectory is null)||packCache is not null||developmentFunctions))
            throw new InvalidDataException("Exact approved native scene experiment required");
        if(sceneCache is not null&&(scenePlan is null||!execute||snapshotApproval!=sceneCache.SnapshotDigest||target!=sceneCache.Target||SceneExperiment.RootDigest(scenePlan)!=sceneCache.SelectionDigest))throw new InvalidDataException("Exact scene cache basis required");
        if(comparisonCache is not null&&compareWith is null)throw new InvalidDataException("Comparison reuse requires an exact comparison");
        if(compareWith is not null&&(context is null||!ContextComparison.Same(context,compareWith)||snapshotApproval is null||!execute))
            throw new InvalidDataException("Exact approved comparison basis required");
        if((packCache is not null||developmentFunctions)&&(snapshotApproval is null||context is not null||interactiveStage||interactiveFrame&&developmentFunctions||packageDirectory is not null||runtimeDirectory is not null&&(developmentFunctions||execute||approvedResources is null)||packExportDirectory is not null||approvedResources is not null&&developmentFunctions))
            throw new InvalidDataException("Explicit approved ordinary native Build cache required");
        if(interactiveFrame&&(snapshotApproval is null||!execute||interactiveStage||context is not null||
            target!=(OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":"")))
            throw new InvalidDataException("Explicit approved native desktop frame snapshot required");
        // Consume player configuration before the frame prefix is stripped.
        var playerKeys=interactiveFrame?Environment.GetEnvironmentVariable(DesktopPlayer.KeysVariable):null;
        LocalRuntimePackage.Player? exportedInputs=null;
        if(runtimeDirectory!=null&&scenePlan==null&&target is ("linux" or "windows")&&
           Environment.GetEnvironmentVariable(DesktopPlayer.KeysVariable) is {} exportedKeys)
        {
            Environment.SetEnvironmentVariable(DesktopPlayer.KeysVariable,null);
            var request=JsonSerializer.Deserialize<LocalRuntimePackage.PlayerRequest>(exportedKeys);
            if(request?.Actions is not {Length:<=32})throw new InvalidDataException("Confirmed game inputs required");
            exportedInputs=new(WidgetLayouts.InputRoutes(request.Actions),request.LinuxName);
        }
        var frameEnvironment=interactiveFrame?OwnedFrameControl.TakeLaunchEnvironment():null;
        var checkpointEnvironment=RuntimeCheckpointLaunch.TakeLaunchEnvironment();
        if(checkpointEnvironment is not null&&(snapshotApproval is null||!execute||interactiveFrame||interactiveStage||context is not null||
            scenePlan is not null||developmentFunctions||packageDirectory is not null||runtimeDirectory is not null||packExportDirectory is not null))
            throw new InvalidDataException("Explicit approved ordinary native Run checkpoint capability required");
        ManagedResourceLedger.ExportCopy? resourceCopy=null;
        RigAssetCatalog.PictureRef[] androidMeshes=[];
        bool packExport=packExportDirectory is not null;
        if(packExport!=(packNamespace is not null)||packExport&&(packageDirectory is not null||runtimeDirectory is not null||approvedResources is not null||interactiveFrame))
            throw new InvalidOperationException("Exact separate reusable native pack export required");
        string? exportDirectory=packageDirectory??runtimeDirectory??packExportDirectory;
        if(exportDirectory is not null){
            if(execute||(!packExport&&resourceRevision is null)||context is not null||interactiveStage||packageDirectory is not null&&runtimeDirectory is not null||
                legacyResources is not null&&(packageDirectory is null||resourceRevision!=0))throw new InvalidOperationException("Explicit non-executing export required");
            LocalEditorPackage.RequireFresh(exportDirectory,store);
        }
        // A paired desktop deployment gets exactly the same detached media as
        // Run, including the empty set. Never open a creator's resource journal.
        if(linkedExport&&(runtimeDirectory==null||approvedResources==null||target is not ("linux" or "windows")||
            allApprovedResources||scenePlan!=null||modsEnabled||developmentFunctions||interactiveFrame))
            throw new InvalidOperationException("Explicit linked desktop media required");
        bool attachedPictures=approvedResources is not null&&(exportDirectory is null||linkedExport);
        if(allApprovedResources&&!attachedPictures)throw new InvalidDataException("Exact approved detached resource snapshot required");
        if(attachedPictures&&(snapshotApproval is null||resourceRevision!=approvedResources!.Revision||context is not null||interactiveStage))
            throw new InvalidDataException("Exact approved native picture snapshot required");
        var clock=System.Diagnostics.Stopwatch.StartNew();
        string? selected=Environment.GetEnvironmentVariable(GameProviders.Selected);
        Environment.SetEnvironmentVariable(GameProviders.Selected,null);
        ReusablePackExport.Admission[] providers=[];
        string? requested=Environment.GetEnvironmentVariable(NativeReuse);
        Environment.SetEnvironmentVariable(NativeReuse,null);
        // Exact desktop replay has no dependency on the mutable editor tree.
        // An approved Home job supplies its private manifest out of
        // band. A different revision, mode, target, media selection or layout
        // cannot enter this path. Exports still run their own authority checks.
        if(requested is not null and not "capture"&&snapshotApproval!=null&&approval!=null&&
            context==null&&scenePlan==null&&nodeCheck==null&&!interactiveStage&&
            !fixedApplication&&exportDirectory==null&&packCache==null&&approvedResources==null&&
            target is ("linux" or "windows" or "portable"))
        {
            ReplayNative(store,revision,approval,sourceApproval,snapshotApproval,target,modsEnabled,execute,
                interactiveFrame,frameEnvironment,playerKeys,checkpointEnvironment,requested,clock,developmentFunctions);
            return;
        }
        // Private Actions only. The parent still normalizes every current input,
        // checks its grant and obtains an explicit decision per invocation.
        string? dispatch=null;
        if(actionUnits!=null&&context!=null&&snapshotApproval!=null&&execute&&compareWith==null&&
            target is ("portable" or "windows" or "linux")&&(target!="linux"||OperatingSystem.IsLinux()))
        {
            dispatch=ActionBasis(context,revision,approval,sourceApproval,target,snapshotApproval);
        }
        NativeContextAction? approvedSelf=null;
        FunctionCreation.PackCall? approvedPack=null;
        PlatformReadiness.Dimensions[] runtimeScreens=[];
        JsonObject? publicationValues=null;
        var linkedCanvases=new Dictionary<string,Dictionary<string,JsonElement>>(StringComparer.Ordinal);
        using var pathMeter=new PackPaths.PathCounters();
        using var projection=new ReconstructionInputs.ReadPass();
        var (identity, inputs, values, graphs, count, authoredChanges, additions, creationSpec, createdObjects, importedAdditions, importedRemovals, importedDeleted, functionSpec, createdFunctions, packCalls, createdProviders, providerTexts, targetSpec, specializedBodies, removedBodies, targetGraphEntries, semanticSpec, semanticDeclarations,semanticEdits,semanticDeleted,nativeDeleted,typedEdits,schemaParentEdits,optionalValues,kindDeclarations,contractDeclarations,contractAttachments,contractOverrides,viewEdits,projectConfiguration,configChoice,pictureRefs,waveRefs,typedTransfer,presentationEdits,ownedMaterializations,capturedReturnHeaders,privateStructures) = ReadExact(store, revision, (baseline, scope, journal, descriptors,blueprints,schemaParents,kinds,contracts,functions,creation,activeTransfer,projectConfiguration,viewSettings,presentation) =>
        {
            var captured = baseline.Reconstruction ?? throw new InvalidOperationException("Approved reconstruction baseline required");
            if(target=="android")androidMeshes=captured.RigAssets()?.AllPartRefs(journal)??[];
            if (captured.Selection is null ? approval is not null : approval is null || approval != captured.Approval)
                throw new InvalidOperationException("Exact host input approval required");
            if(context!=null&&context.Function==context.Owner&&context.Selection is [var self]&&self==context.Function&&
               journal.LatestWorker(context.Provider) is {} receipt&&functions?.GameAction(journal,self,receipt.Origin.Worker) is {} direct&&direct.Provider==context.Provider&&
               TargetBodySpec.Admit(captured,functions)?.Slots(direct.Provider,journal).Any(s=>journal.Contains(s.Target))!=true)
                approvedSelf=direct;
            else if(context!=null&&context.Selection is [var button]&&button==context.Owner&&
                journal.LatestWorker(button) is {} route&&functions?.BoundPackCall(journal,button,route.Origin.Worker,target) is {} external&&
                context.Function==external.Pack.Id)
            {
                approvedSelf=external.Action;
                approvedPack=external.Pack;
            }
            var authored = AuthoredChanges(baseline, journal,blueprints,functions);
            if (AuthoredDigest(scope, revision, journal, authored,(blueprints.Active(journal).Any(slot=>slot.IsCall)||blueprints.HasEnumEdits||blueprints.CapturedReturns.HasEdits||projectConfiguration?.ReusableVersion(journal)>0||projectConfiguration?.LiveManaged.Any()==true)) != sourceApproval)
                throw new InvalidOperationException("Exact confirmed authored source approval required");

            // Verify the original authored projection first. Lower only the
            // approved game entry against the SAME confirmed journal. Never
            // place private Action inputs or widget drafts in public linkage.
            if(snapshotApproval!=null&&scenePlan==null&&context==null&&!interactiveStage&&!packExport&&
               target is ("linux" or "portable" or "windows")&&functions?.WidgetRoot!=null)
            {
                for(int i=0;i<authored.Length;i++){
                    var change=authored[i];
                    if(change.Source.Target!=functions.EntryBody)continue;
                    publicationValues=new();
                    var body=functions.WidgetSource(change.Source.Target,journal,publicationValues)
                        ??throw new InvalidDataException("Confirmed widget entry missing");
                    authored[i]=change with{Text=body};
                }
            }
            if(packExport&&projectConfiguration?.OwnsManaged(packNamespace!)!=true)
                throw new InvalidOperationException("Explicit confirmed managed pack export required");
            var configChoice=projectConfiguration?.Current(journal);
            if (!(configChoice?.Targets??captured.ApprovedTargets()).Contains(target, StringComparer.Ordinal))
                throw new InvalidOperationException("Target is not in the approved project mapping");
            if (target == "linux" && !OperatingSystem.IsLinux())
                throw new PlatformNotSupportedException("Existing Linux launcher target requires a Linux host");
            var confirmedGraphs=blueprints.Scopes.Where(scope=>blueprints.TargetGraphs.ActiveScope(scope.Id)&&functions?.PrivateSlots?.IsActive(scope.Id)!=false).Select(scope=>
            {
                if(scope.Path is not { } path||scope.Observed is not { } observed)
                    throw new InvalidDataException("Missing reconstruction graph");
                byte[] bytes=scope.Created?LegacyRead.Encode(journal.Get(scope.ViewTarget).Value.GetString()!,false):
                    captured.Files.TryGetValue(path,out var original)?original:throw new InvalidDataException("Graph input missing");
                if(!observed.GraphBytes.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Reconstruction graph is not bound to the approved source");
                var graph=presentation.ProjectGraph(scope.Id,scope.View(journal),journal);
                string implementation=observed.ImplementationWithCalls(graph);
                return (Path:path,Graph:graph,Implementation:observed.Implementation,ScopeId:scope.Id,Before:observed.ImplementationSource,After:implementation,Rebinds:scope.Routes?.Rebindings(journal)??[],PropertyContracts:observed.NativePropertyContracts);
            }).ToArray();
            int importedCount=blueprints.Scopes.Count(scope=>!scope.Created);
            if(captured.Selection is null&&importedCount!=1||
               captured.Selection is { } selection&&((selection.Implementation is null)!=(importedCount==0)))
                throw new InvalidDataException("Unexpected reconstruction graph");
            var deleted = creation?.ImportedDeleted(journal) ?? [];
            // The admitted index already observed this exact journal (including
            // copied data folders and grouped Undo). Re-admission here would
            // restore the baseline and materialize retired declaration markers.
            var semantic=creation?.CopySemantics??SemanticDeclarationCreation.Admit(captured,creation,functions);
            var nativeDeleted=semantic?.NativeDeleted(journal)??[];
            var deletedIds=deleted.Concat(nativeDeleted).ToHashSet(StringComparer.Ordinal);
            var typed=baseline.TypedData();
            var screenValues=projectConfiguration!=null&&packageDirectory==null&&!packExport&&context==null&&scenePlan==null?
                ProjectConfiguration.ScreenValues(projectConfiguration.Resolutions,target):new Dictionary<RevisionTarget,JsonElement>();
            if(typed?.Widgets is {} widgets)
                runtimeScreens=widgets.Screens.Select(id=>{
                    int Size(string key){
                        var field=new RevisionTarget(id,key);
                        return (screenValues.TryGetValue(field,out var n)?n:journal.Get(field).Value).GetInt32();
                    }
                    return new PlatformReadiness.Dimensions(id,Size("Width"),Size("Height"));
                }).ToArray();
            foreach(var t in screenValues.Keys)
                if(!descriptors.TryGetValue(t,out var d)||!d.Writable||d.Type!="int"||deletedIds.Contains(t.ObjectId)||
                    typed?.Widgets?.Screens.Contains(t.ObjectId)!=true)throw new InvalidDataException("Direct local ScreenLayout size required");
            JsonElement OutputValue(RevisionTarget t,JsonElement value)=>screenValues.TryGetValue(t,out var size)?size:
                packageDirectory==null&&!packExport?
                (typed?.Widgets?.RuntimeInput(t,value)??presentation.ForRuntime(t,value,journal)):value.Clone();
            var edits = descriptors.Where(pair => !deletedIds.Contains(pair.Key.ObjectId) && creation?.FieldRetired(pair.Key,journal)!=true && pair.Value.Writable && !SemanticDeclarationCreation.IsMetadata(pair.Key) && pair.Key.FieldId!=SchemaParentCatalog.Field && pair.Value.Type is not (TypedDataCatalog.Type or OverlayCompound.Type or AuthoredSourceTarget.Type or SchemaAddTarget.Type or SchemaAddTarget.CreateType or ObjectCreationSpec.Type))
                .Select(pair => (pair.Key, Before: pair.Value.Value, After: OutputValue(pair.Key,journal.Get(pair.Key).Value), pair.Value.EnumId,pair.Value.ReferenceSchema,pair.Value.ReferenceKind,pair.Value.Type))
                .Where(pair => !JsonElement.DeepEquals(pair.Before, pair.After))
                .Select(pair=>(pair.Key,Before:WideNumeric.ForBuild(pair.Type,pair.Before),After:WideNumeric.ForBuild(pair.Type,pair.After),
                    pair.EnumId,pair.ReferenceSchema,pair.ReferenceKind,pair.Type)).ToArray();
            var schemaParentEdits=descriptors.Where(pair=>pair.Key.FieldId==SchemaParentCatalog.Field)
                .Select(pair=>(pair.Key,Before:pair.Value.Value,After:journal.Get(pair.Key).Value.Clone()))
                .Where(pair=>!JsonElement.DeepEquals(pair.Before,pair.After))
                .Select(pair=>(pair.Key.ObjectId,Parent:pair.After.GetString()!,Fields:schemaParents!.Fields(pair.Key.ObjectId))).ToArray();
            var typedEdits=descriptors.Where(pair=>!nativeDeleted.Contains(pair.Key.ObjectId,StringComparer.Ordinal)&&pair.Value.Type==TypedDataCatalog.Type&&pair.Value.Writable&&typed?.IsPath(pair.Key)!=true&&typed?.OwnedTrees?.Materialized(pair.Key)!=true)
                .Select(pair=>(pair.Key,Before:pair.Value.Value,After:(typed?.Project(pair.Key,journal)??journal.Get(pair.Key)).Value.Clone()))
                .Where(pair=>!JsonElement.DeepEquals(pair.Before,pair.After)).ToArray();
            JsonElement? fixtureCount = captured.Selection is null ? journal.Get(new(ReconstructionInputs.ObjectId, "Count")).Value.Clone() : null;
            var schemas = captured.Selection is { DynamicFields: true } ? new DynamicSchemaTargets(baseline, descriptors).Additions(journal).ToArray() : captured.SchemaAddTargets().Select(target => (Target: target, Value: journal.Get(target.Target).Value.Clone()))
                .Where(item => item.Value.ValueKind != JsonValueKind.Null).ToArray();
            if(functions?.GameWidgets is {NestedOnly:true} game){
                foreach(var (id,kind) in functions.WidgetSchemas){
                    if(kind!=WidgetLayouts.Embed)continue;
                    string source=game.SourceDocument(journal.Get(new(id,"SourceUI")).Value);
                    if(linkedCanvases.ContainsKey(source))continue;
                    string[] fields=["Name","DocumentTitle","Id","ParentId","Order","Width","Height","X","Y","AnchorX","AnchorY","PivotX","PivotY"];
                    linkedCanvases.Add(source,fields.ToDictionary(key=>key,key=>journal.Get(new(source,key)).Value.Clone()));
                }
            }
            var objects = creation is null ? [] : creation.Created(journal).Where(key=>!creation.WidgetRemoved(creation.Id(key))).Select(name => (Name:name, Present:creation.Present(journal,name), Definition:creation.ConfirmedDefinition(journal,name),
                Values:creation.Present(journal,name)?creation.ObjectFields(journal,name).ToDictionary(field=>field.Name,field=>OutputValue(new(creation.Id(name),field.Name),field.Value),StringComparer.Ordinal):new Dictionary<string,JsonElement>(StringComparer.Ordinal))).ToArray();
            var targetBodies=TargetBodySpec.Admit(captured,functions);
            if(context==null&&projectConfiguration!=null)
                providers=projectConfiguration.GameProviders(functions,journal,target);
            return (scope, captured, edits, confirmedGraphs, fixtureCount, authored, schemas, creation, objects,
                creation?.ImportedAdditions(journal).Where(row=>!deletedIds.Contains(row.Schema)).ToArray() ?? [],creation?.ImportedRemovals(journal).Where(row=>!deletedIds.Contains(row.Schema)).ToArray()??[], deleted, functions, functions?.Created(journal).ToArray()??[],(packs:functions?.UsedPackCalls(journal)??[],suppliers:functions?.UsedSuppliers(journal)??[]),functions?.AdditionalProviders()??[],functions?.AdditionalProviders().SelectMany(functions.ProviderAuthored).ToDictionary(source=>source.Target,source=>journal.Get(source.Target).Value.GetString()!)??new Dictionary<RevisionTarget,string>(),
                targetBodies,targetBodies?.Created(journal).ToArray()??[],targetBodies?.Removed(journal)??[],blueprints.TargetGraphs.MaterializedEntries(journal).ToArray(),semantic,semantic?.Created(journal).Where(item=>!semantic.Absent(semantic.DeclarationId(item),journal)).ToArray()??[],semantic?.Edits(journal).Where(edit=>edit.Field!=SemanticDeclarationCreation.Parent||functions?.PrivateSlots?.Structure.Record(edit.Id) is null).ToArray()??[],semantic?.DeletedExisting(journal)??[],nativeDeleted,typedEdits,schemaParentEdits,schemaParents?.ConfirmedValues()??[],kinds?.Created()??[],contracts?.Created()??[],contracts?.Attachments??new Dictionary<string,string>(),contracts?.Overrides??new Dictionary<RevisionTarget,string>(),viewSettings.Edits(journal).Where(edit=>!nativeDeleted.Contains(edit.Id,StringComparer.Ordinal)).ToArray(),projectConfiguration,configChoice,(captured.RigAssets()?.References(journal)??[]).Concat(typed?.Widgets?.Pictures(journal)??[]).Concat(functions?.CallPictures(journal)??[]).Concat(ReusablePackExport.RegisteredPictures(captured)).Concat(projectConfiguration?.Reusable.SelectMany(row=>row.Value.Assets).Select(item=>new RigAssetCatalog.PictureRef(item.Id,item.Hash))??[]).Distinct().ToArray(),(typed?.Widgets?.Sounds(journal)??[]).Concat(functions?.CallSounds(journal)??[]).Distinct().ToArray(),activeTransfer,presentation.Edits(journal,deletedIds.Concat(typed?.Widgets?.RemovedIds??[]).Concat(semantic?.DeletedExisting(journal)??[])
                    .Concat(semantic?.Created(journal).Where(item=>semantic.Absent(semantic.DeclarationId(item),journal)).Select(semantic.DeclarationId)??[])
                    .Concat(objects.Where(item=>!item.Present).Select(item=>creation!.Id(item.Name))).ToHashSet(StringComparer.Ordinal),packageDirectory==null&&!packExport),typed?.OwnedTrees?.Materializations(journal)??[],blueprints.CapturedReturns.Headers().Concat(blueprints.RootHeaders()).ToArray(),functions?.PrivateSlots?.Structure.Materializations(journal,copy=>functions.PrivateSlots.Record(copy)?.Implementation)??[]);
        },snapshotApproval,exportDirectory is null&&!attachedPictures?null:(directory,baseline,scope)=>{
            if((!attachedPictures||allApprovedResources)&&(baseline.CreatorHash is not null||baseline.DurableCollaboration))throw new InvalidOperationException("Creator-enrolled export requires a separate explicit authority protocol");
            if(packExport)
            {
                if(resourceRevision is not null)resourceCopy=ReadResourceCopy(directory,store,scope,resourceRevision.Value);
                return;
            }
            if(approvedResources is not null)
            {
                if(snapshotApproval is null||runtimeDirectory is null&&packageDirectory is null&&!attachedPictures||resourceRevision!=approvedResources.Revision||directory.JournalExists(ManagedResourceLedger.Name))
                    throw new InvalidOperationException("Exact detached resource snapshot required");
                resourceCopy=approvedResources;return;
            }
            if(legacyResources is not null)
            {
                if(directory.JournalExists(ManagedResourceLedger.Name))throw new InvalidOperationException("Legacy migration requires an unused resource ledger");
                resourceCopy=LegacyResourceSnapshot.Read(legacyResources,baseline.Reconstruction!,exportDirectory??throw new InvalidOperationException("Legacy export destination required"));return;
            }
            if(!directory.JournalExists(ManagedResourceLedger.Name))
            {if(resourceRevision!=0)throw new InvalidOperationException("Exact current resource revision required");resourceCopy=new(0,[],[]);return;}
            string key=ResourceKey(store,scope);
            using var resources=new ManagedResourceLedger(directory,false,key);resourceCopy=resources.Export(resourceRevision!.Value);
        },buildApproval:approval);
        if(resourceCopy is not null&&projectConfiguration is not null)
        {
            var assets=projectConfiguration.Reusable.SelectMany(row=>row.Value.Assets);
            if(attachedPictures&&!allApprovedResources)
            {
                var bound=pictureRefs.Select(p=>p.Id).Concat(waveRefs.Select(w=>w.Id)).ToHashSet(StringComparer.Ordinal);
                assets=assets.Where(asset=>bound.Contains(asset.Id));
            }
            resourceCopy=ManagedResourceLedger.MergeImported(resourceCopy,assets);
        }
        if(target=="android"&&waveRefs.Length!=0)throw new InvalidDataException("UIOrder sound bindings require the desktop runtime");
        var requiredMedia=pictureRefs.Select(reference=>reference.Id).Concat(waveRefs.Select(w=>w.Id)).Distinct().Order(StringComparer.Ordinal).ToArray();
        if(attachedPictures&&!allApprovedResources&&(!linkedExport&&requiredMedia.Length==0||resourceCopy is null||resourceCopy.Folders.Length!=0||
            !resourceCopy.Files.Select(file=>file.Item.Id).Order(StringComparer.Ordinal).SequenceEqual(requiredMedia)))
            throw new InvalidDataException("Exact referenced media copy required");
        if((!packExport&&exportDirectory is not null||attachedPictures)&&pictureRefs.Length!=0&&(resourceCopy is null||!ManagedResourceLedger.VerifyExportPictures(resourceCopy,pictureRefs)))
            throw new InvalidDataException("Export requires exact confirmed managed picture references");
        if(waveRefs.Length!=0&&!packExport&&context is null&&!interactiveStage&&
            (resourceCopy is null||!ManagedResourceLedger.VerifyExportWaves(resourceCopy,waveRefs)))
            throw new InvalidDataException("Build requires the confirmed WAV snapshot");
        // Media is attached AFTER link. The approval still binds the exact
        // selection and revision. Never reuse the old attachment directory.
        if(requested is not null and not "capture"&&snapshotApproval!=null&&approval!=null&&
            context==null&&scenePlan==null&&nodeCheck==null&&!interactiveStage&&!fixedApplication&&
            (attachedPictures||runtimeDirectory!=null)&&resourceCopy!=null&&packCache==null&&
            target is ("linux" or "windows" or "portable"))
        {
            ReplayNative(store,revision,approval,sourceApproval,snapshotApproval,target,modsEnabled,execute,
                interactiveFrame,frameEnvironment,playerKeys,checkpointEnvironment,requested,clock,developmentFunctions,
                resourceCopy,runtimeDirectory,exportedInputs);
            return;
        }
        // Only this explicit command reconstructs files. The original source
        // is never opened. The target comes from exact embedded bytes admitted
        // at import, never from a project-specified DLL or path.
        long observedMs=clock.ElapsedMilliseconds;
        var tool = inputs.MaterializeTool();
        long readMs=clock.ElapsedMilliseconds;
        long readPaths=pathMeter.Observations,readPathMs=pathMeter.Milliseconds;
        string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "confectory-reconstruction-" + Guid.NewGuid().ToString("N")));
        string manifest = Path.GetFullPath(Path.Combine(root, inputs.Selection?.Project ?? ReconstructionInputs.ProjectFile));
        string Destination(string relative) => Path.GetFullPath(Path.Combine(root, relative));
        var files = inputs.Files.ToDictionary(pair => Destination(pair.Key), pair => pair.Value,
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var pair in tool) files.Add(Destination(pair.Key), pair.Value);
        using (var workspace = TargetJournalDirectory.Open(root, create: true))
        {
            var directories=new HashSet<string>(files.Comparer);
            // Exact captured bytes only. Each read keeps its own path proof;
            // the memo clones parsed declarations on byte-for-byte matches.
            var memo=new ExactDocumentReadMemo();
            // Only the sealed .NET desktop path has a captured reader all
            // the way through compilation. Other targets retain physical files.
            // The same exact source reader now reaches the private .NET
            // compiler. Other workflows retain the physical reconstruction.
            bool privateCapture=dispatch!=null&&context!=null&&approvedPack==null&&
                context.Owner==context.Function&&approvedSelf is {HasReferences:false};
            bool sparse=(packCache!=null&&requested=="capture"||privateCapture)&&inputs.Selection!=null&&
                target is ("linux" or "portable" or "windows")&&typedTransfer==null&&
                importedDeleted.Length==0&&semanticDeleted.Length==0&&nativeDeleted.Length==0;
            var inMemory=new Dictionary<string,(byte[] Bytes,string Hash)>(files.Comparer);
            foreach (var (path, bytes) in files)
            {
                string parent=Path.GetDirectoryName(path)!;
                if(directories.Add(parent))Directory.CreateDirectory(parent);
                if(sparse&&Path.GetExtension(path) is (".celem" or ".cpack" or ".cproj" or ".csbody"))
                {
                    inMemory.Add(path,(bytes,JsonData.HashBytes(bytes)));
                    continue;
                }
                using var stream = new FileStream(path, FileMode.CreateNew);
                stream.Write(bytes);
            }
            long stagedMs=clock.ElapsedMilliseconds,stagedBytes=files.Values.Sum(b=>(long)b.Length)-inMemory.Values.Sum(v=>(long)v.Bytes.Length);
            int stagedFiles=files.Count-inMemory.Count,capturedReads=0,proofs=0;
            long proofMs=0,proofBytes=0;
            byte[] ReadCaptured(string path)
            {
                capturedReads++;
                return files.TryGetValue(path,out var bytes)?bytes:throw new IOException("Unapproved reconstruction input");
            }
            foreach(var header in capturedReturnHeaders)
            {
                string path=Destination(header.Path);
                if(!files.TryGetValue(path,out var original)||!original.AsSpan().SequenceEqual(header.Before))
                    throw new InvalidDataException("Exact captured return header no longer matches");
                File.WriteAllBytes(path,header.After);files[path]=header.After;
            }
            bool dataLifetime=inputs.Selection?.ObjectSchema==ObjectCreationSpec.DataScope;
            if(importedDeleted.Length!=0&&!dataLifetime)RemoveImportedObjects(manifest,files,importedDeleted);
            if(semanticDeleted.Length!=0)RemoveImportedObjects(manifest,files,semanticDeleted,semantic:true);
            if(nativeDeleted.Length!=0)RemoveImportedObjects(manifest,files,nativeDeleted,nativeGroup:true);
            inputs.RigAssets()?.MaterializeDeclarations(manifest,files);
            var managed=ManagedPackScope.Admit(inputs);
            // A captured button can target a panel created in this journal.
            // Resolve that link only once its declaration is in the build registry.
            var newObjects=createdObjects.Where(item=>item.Present).Select(item=>creationSpec!.Id(item.Name)).ToHashSet(StringComparer.Ordinal);
            // Scalar fields are independent. Validate their exact merged
            // declaration set once. Keep the existing single-object proof for
            // each managed owner and the existing deferred reference order.
            var primitives=values.Where(edit=>edit.ReferenceSchema==null&&edit.EnumId==null&&
                !RigAssetCatalog.IsType(edit.Type)&&managed?.Writable(edit.Key)!=true).ToArray();
            var grouped=primitives.Select(edit=>edit.Key).ToHashSet();
            if(grouped.Count!=primitives.Length)throw new InvalidDataException("Duplicate scalar delta");
            int scalarFiles=0;
            if(grouped.Count!=0)
            {
                var read=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo,memoryInputs:sparse);
                var changes=LegacyScalarEdit.PrepareScalars(read,primitives.Select(edit=>
                    (edit.Key.ObjectId,edit.Key.FieldId,edit.After)));
                var candidate=new LegacyRead(true,manifest,changes,ReadCaptured,memo:memo,memoryInputs:sparse);
                LegacyScalarEdit.VerifyEdits(candidate,changes);
                foreach(var (objectPath,objectBytes) in changes)
                {
                    File.WriteAllBytes(objectPath,objectBytes);
                    files[objectPath]=objectBytes;
                }
                scalarFiles=changes.Count;
            }
            void ApplyValues(bool deferred)
            {
                foreach (var edit in values)
                {
                    bool newPanel=edit.ReferenceSchema==WidgetLayouts.Panel&&edit.Key.FieldId=="Panel"&&
                        newObjects.Contains(edit.After.GetProperty("$ref").GetString()!);
                    if(newPanel!=deferred||grouped.Contains(edit.Key))continue;
                    var read = new LegacyRead(true,manifest, rawReader: ReadCaptured,memo:memo,memoryInputs:sparse);
                    if(RigAssetCatalog.IsType(edit.Type)){RigAssetCatalog.Materialize(read,edit.Key,edit.Type,edit.After,files);continue;}
                    var (objectPath, objectBytes) = edit.ReferenceSchema is null?
                        LegacyScalarEdit.Prepare(read, edit.Key.ObjectId, edit.Key.FieldId, edit.After,edit.EnumId,
                            managed?.Writable(edit.Key)==true?edit.Key.ObjectId:null):
                        LegacyDirectDataEdit.Prepare(read,edit.Key.ObjectId,edit.Key.FieldId,edit.After,edit.ReferenceKind=="function");
                    var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [objectPath] = objectBytes };
                    var candidate = new LegacyRead(true,manifest, changes, ReadCaptured,approvedOverlayObject:managed?.Writable(edit.Key)==true?edit.Key.ObjectId:null,memo:memo,memoryInputs:sparse);
                    if(edit.ReferenceSchema is null)LegacyScalarEdit.VerifyEdits(candidate, changes,edit.EnumId);
                    else LegacyDirectDataEdit.Verify(read,candidate,edit.Key.ObjectId,edit.Key.FieldId,edit.After,objectPath,objectBytes,edit.ReferenceKind=="function");
                    File.WriteAllBytes(objectPath, objectBytes);
                    files[objectPath] = objectBytes;
                }
            }
            ApplyValues(false);
            // Reuse the same exact schema/data validators, applying the
            // new definition once and each confirmed consumer value once.
            foreach (var item in additions)
            {
                var addition = SchemaAddTarget.Read(item.Value);
                AddField(item.Target.Schema,addition.Name,addition.Type,new Dictionary<string,JsonElement>{{item.Target.Owner,addition.Value}});
            }
            var capturedAdditions=importedAdditions.Where(item=>creationSpec?.IsManagedImported(item.Schema)==true||creationSpec?.UsesCapturedFieldLifecycle(item.Schema)==true).ToArray();
            if(importedRemovals.Length!=0||capturedAdditions.Length!=0)
            {
                // Exact captured paths are resolved before any private
                // schema/consumer statement is changed. No intermediate
                // half-migrated registry is read.
                var read=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo,memoryInputs:sparse);
                foreach(var item in importedRemovals)
                {
                    ManagedCapturedContract.RemoveSchemaField(read.ElementPath(item.Schema),files,item.Schema,item.Name,item.Type);
                    foreach(string member in item.Consumers)
                        ManagedCapturedContract.RemoveConsumerField(read.ElementPath(member),files,member,item.Schema,item.Name);
                }
                foreach(var item in capturedAdditions)
                {
                    ManagedCapturedContract.AppendSchemaField(read.ElementPath(item.Schema),files,item.Schema,item.Name,item.Type);
                    foreach(var (member,value) in item.Values)
                    {
                        if(PackPaths.Namespace(member)!=PackPaths.Namespace(item.Schema))throw new InvalidDataException("Captured consumer ownership differs");
                        ManagedCapturedContract.AppendConsumerField(read.ElementPath(member),files,member,item.Schema,item.Name,item.Type,value);
                    }
                }
            }
            foreach(var item in importedAdditions.Where(item=>creationSpec?.IsManagedImported(item.Schema)!=true&&creationSpec?.UsesCapturedFieldLifecycle(item.Schema)!=true))
                AddField(item.Schema,item.Name,item.Type,item.Values);
            void AddField(string schema,string name,string type,IReadOnlyDictionary<string,JsonElement> consumerValues)
            {
                var read = new LegacyRead(true,manifest, rawReader: ReadCaptured,memo:memo,memoryInputs:sparse);
                if(creationSpec?.IsManagedImported(schema)==true)
                {
                    ManagedCapturedContract.AppendSchemaField(read.ElementPath(schema),files,schema,name,type);
                    foreach(var (consumer,initial) in consumerValues)
                    {
                        if(PackPaths.Namespace(consumer)!=PackPaths.Namespace(schema))throw new InvalidDataException("Captured consumer ownership differs");
                        // Paths come only from the captured registration map;
                        // all concrete consumer values are exact journal facts.
                        ManagedCapturedContract.AppendConsumerField(read.ElementPath(consumer),files,consumer,schema,name,type,initial);
                    }
                    return;
                }
                var (schemaPath, schemaBytes) = DirectSchemaSave.Prepare(read, schema, name, type);
                var candidate = new LegacyRead(true,manifest, new Dictionary<string, byte[]> { [schemaPath] = schemaBytes }, ReadCaptured, candidateKind: "schema",memo:memo,memoryInputs:sparse);
                DirectSchemaSave.Verify(read, candidate, schema, name, type, schemaPath, schemaBytes);
                File.WriteAllBytes(schemaPath, schemaBytes);
                files[schemaPath] = schemaBytes;
                foreach(var (owner,transport) in consumerValues)
                {
                    var value=WideNumeric.ForBuild(type,transport);
                    read = new LegacyRead(true,manifest, rawReader: ReadCaptured,memo:memo,memoryInputs:sparse);
                    var (objectPath, objectBytes) = LegacyDirectDataEdit.Prepare(read, owner, name, value);
                    candidate = new LegacyRead(true,manifest, new Dictionary<string, byte[]> { [objectPath] = objectBytes }, ReadCaptured,memo:memo,memoryInputs:sparse);
                    LegacyDirectDataEdit.Verify(read, candidate, owner, name, value, objectPath, objectBytes);
                    File.WriteAllBytes(objectPath, objectBytes);
                    files[objectPath] = objectBytes;
                }
            }
            if(projectConfiguration is not null)foreach(var pack in projectConfiguration.LiveManaged)pack.Materialize(manifest,files);
            KindAuthoring.Materialize(manifest,files,kindDeclarations);
            ContractAuthoring.Materialize(manifest,files,contractDeclarations);
            foreach(var (id,canvas) in linkedCanvases)
                creationSpec!.MaterializeCanvas(manifest,id,canvas,files);
            foreach (var item in createdObjects)
                creationSpec!.Materialize(manifest,item.Name,item.Definition,item.Values,files,item.Present);
            if(newObjects.Count!=0)ApplyValues(true);
            // A confirmed owner may bind a copied provider in the same
            // frame as a typed data edit. Register the feature and complete
            // exact provider source in the detached build tree before the
            // attachment can refer to it and typed candidate validation
            // resolves that registry. Never validate a half-built graph.
            functionSpec?.Materialize(root,manifest,createdFunctions,packCalls.packs,files,packCalls.suppliers);
            functionSpec?.MaterializeAdditionalProviders(root,manifest,createdProviders,providerTexts,files);
            PrivateOwnerStructure.Materialize(manifest,files,privateStructures);
            ContractAuthoring.MaterializeAttachments(manifest,files,contractAttachments,contractOverrides);
            OwnedTreeMaterializer.Materialize(manifest,files,ownedMaterializations);
            // Typed values may reference a previously confirmed dynamic
            // object. Its exact registration and data must exist before
            // native candidate validation of the referring value.
            foreach(var edit in typedEdits)
            {
                bool isDefault=edit.Key.FieldId.StartsWith(TypedDataCatalog.DefaultPrefix,StringComparison.Ordinal);
                string field=edit.Key.FieldId[(isDefault?TypedDataCatalog.DefaultPrefix.Length:TypedDataCatalog.Prefix.Length)..];
                var read=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo,memoryInputs:sparse);
                var native=TypedDataCatalog.Native(edit.After);
                var (objectPath,objectBytes)=isDefault?LegacyTypedDataEdit.PrepareDefault(read,edit.Key.ObjectId,field,native):
                    LegacyTypedDataEdit.Prepare(read,edit.Key.ObjectId,field,native);
                var candidate=new LegacyRead(true,manifest,new Dictionary<string,byte[]>{{objectPath,objectBytes}},ReadCaptured,candidateKind:isDefault?"schema":"object",memo:memo,memoryInputs:sparse);
                if(isDefault)LegacyTypedDataEdit.VerifyDefault(read,candidate,edit.Key.ObjectId,field,native,objectPath,objectBytes);
                else LegacyTypedDataEdit.Verify(read,candidate,edit.Key.ObjectId,field,native,objectPath,objectBytes);
                File.WriteAllBytes(objectPath,objectBytes);files[objectPath]=objectBytes;
            }
            // In the closed reference lifetime scope, validate retargeting
            // against the captured old registry while the old target still
            // exists. Only retire it after all confirmed data is reconstructed.
            if(importedDeleted.Length!=0&&dataLifetime)RemoveImportedObjects(manifest,files,importedDeleted);
            TargetGraphSpec.MaterializeFiles(root,targetGraphEntries,files);
            semanticSpec?.Materialize(manifest,files,semanticDeclarations);
            semanticSpec?.ApplyManagedMetadata(manifest,files,semanticEdits);
            NativeViewSettings.Materialize(manifest,files,viewEdits);
            NativePresentation.Materialize(root,manifest,files,presentationEdits);
            SemanticDeclarationCreation.ApplyMetadata(manifest,files,schemaParentEdits.Select(edit=>
                new SemanticDeclarationCreation.MetadataEdit(edit.ObjectId,SemanticDeclarationCreation.Parent,edit.Parent)).ToArray());
            foreach(var value in optionalValues)
            {
                var read=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo,memoryInputs:sparse);
                var (objectPath,objectBytes)=LegacyTypedDataEdit.Prepare(read,value.Owner,value.Field,value.Value);
                var candidate=new LegacyRead(true,manifest,new Dictionary<string,byte[]>{{objectPath,objectBytes}},ReadCaptured,memo:memo,memoryInputs:sparse);
                LegacyTypedDataEdit.Verify(read,candidate,value.Owner,value.Field,value.Value,objectPath,objectBytes);
                File.WriteAllBytes(objectPath,objectBytes);files[objectPath]=objectBytes;
            }
            foreach (var edit in authoredChanges)
            {
                if(edit.CreatedFunction||edit.AddedTargetBody)continue;
                string path = Destination(edit.Source.Path);
                byte[] bytes;
                if(edit.Inserted is { } inserted)
                {
                    bytes=inserted.Record(edit.Text);
                    if(files.ContainsKey(path))throw new InvalidDataException("Inserted source path collision");
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
                    files.Add(path,bytes);
                }
                else
                {
                    bytes=edit.Source.Replace(files[path],edit.Text);
                    File.WriteAllBytes(path,bytes);files[path]=bytes;
                }
            }
            // Explicitly confirmed definition reapplication updates the
            // native node record only inside the private Build tree.
            foreach(var confirmed in graphs)
            foreach(var rebind in confirmed.Rebinds)
            {
                var authoredTarget=inputs.AuthoredTargets().Single(x=>x.Target==new RevisionTarget(confirmed.ScopeId,"node:"+rebind.Node));
                string path=Destination(authoredTarget.Path);
                var record=ObservedBlueprint.ParseObject(files[path]);
                if(record["definitionHash"]?.ToString()!=rebind.OriginalHash||record["source"]?.ToString()!=rebind.Source||
                    record["node"]?.ToString()!=rebind.Node||record.Count!=4)throw new InvalidDataException("Reapplication source or definition mismatch");
                record["definitionHash"]=rebind.Hash;
                var bytes=System.Text.Encoding.UTF8.GetBytes(record.ToJsonString());
                File.WriteAllBytes(path,bytes);files[path]=bytes;
            }
            // Canonical imports are reconstructed from the exact visible call
            // graph only in the private explicit Build tree. Verify the owning
            // declaration still matches its admitted/materialized prior text.
            if(graphs.Any(graph=>graph.Before!=graph.After))
            {
                var read=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo,memoryInputs:sparse);
                var registry=read.Registry??throw new InvalidDataException("Call build registry missing");
                var managedGraphPaths=inputs.Selection?.ManagedTopology==true?
                    inputs.EditableBlueprints().Where(row=>managed?.Owns(row.Blueprint.Implementation)==true&&!row.Blueprint.IsPropertyGraph)
                        .ToDictionary(row=>row.Blueprint.ScopeId,row=>row.Path,StringComparer.Ordinal):new Dictionary<string,string>(StringComparer.Ordinal);
                // A newly authored target graph and its common body share
                // one native implementation/import declaration. Union the
                // exact canonical typed imports from every active scope,
                // preserving the common body and adding variant declarations
                // only afterwards. Never apply this to captured arbitrary
                // multi-variant declarations.
                var sharedImplementations=targetGraphEntries.Select(item=>item.Entry.Implementation).ToHashSet(StringComparer.Ordinal);
                // A privately assigned all-native copied body set also
                // shares one declaration. Unlike the freshly authored
                // variant path it can retain exact captured native imports.
                // Prove the entire target/locator set before appending any
                // union; do not let one target replace another's imports.
                if(functionSpec is not null)
                foreach(var provider in createdProviders.Where(row=>PrivateSlotCopy.Target(row.Marker)&&row.Donor is not null))
                {
                    var snapshots=functionSpec.ProviderGraphSnapshots(provider);
                    if(snapshots.Length<2||!FunctionCreation.NativePrivateImportSet(snapshots))continue;
                    string id=functionSpec.BodyTarget(provider.Name).ObjectId;
                    var group=graphs.Where(row=>row.Implementation==id).ToArray();
                    if(!group.Any(graph=>graph.Before!=graph.After))continue;
                    var implementation=registry.Get(id,"implementation");
                    if(functionSpec.PrivateSlots?.Record(provider.Marker) is not {Active:true} privateSlot||privateSlot.Implementation!=id||
                        Destination(functionSpec.ImplementationPath(provider.Name))!=implementation.Loc.File||
                        !files.TryGetValue(implementation.Loc.File,out var prior)||implementation.Bodies.Count!=snapshots.Length||
                        group.Length!=snapshots.Length||group.Select(row=>row.ScopeId).Distinct(StringComparer.Ordinal).Count()!=group.Length||
                        !snapshots.All(snapshot=>group.Any(row=>row.ScopeId==snapshot.View.ObjectId&&row.Path==snapshot.Path)&&
                            implementation.Bodies.TryGetValue(snapshot.Observation.BodyTarget,out var body)&&body.SourceKind=="blueprint"&&
                            Path.GetFullPath(Path.Combine(Path.GetDirectoryName(implementation.Loc.File)!,body.Path))==Destination(snapshot.Path)))
                        throw new InvalidDataException("Exact copied shared target owner and locators required");
                    bool SameBodyContract(Element candidate)=>candidate.Id==implementation.Id&&candidate.Function==implementation.Function&&
                        candidate.Signature?.Format()==implementation.Signature?.Format()&&candidate.Bodies.Count==implementation.Bodies.Count&&
                        implementation.Bodies.All(row=>candidate.Bodies.TryGetValue(row.Key,out var body)&&body.Path==row.Value.Path&&body.SourceKind==row.Value.SourceKind);
                    bool SameImport(Import left,Import right)=>left.Id==right.Id&&left.Scope==right.Scope&&left.Signature.Matches(right.Signature);
                    var original=LegacyRead.Decode(prior);
                    var imports=new Dictionary<string,Import>(implementation.Imports,StringComparer.Ordinal);
                    foreach(var graph in group)
                    {
                        if(graph.Before!=original)throw new InvalidDataException("Copied shared import baseline differs");
                        var after=new Parser(graph.After,"<copied-shared-target>").ParseElement();
                        if(!SameBodyContract(after)||implementation.Imports.Any(row=>!after.Imports.TryGetValue(row.Key,out var candidate)||!SameImport(candidate,row.Value)))
                            throw new InvalidDataException("Copied shared import changed captured contract");
                        foreach(var (alias,import) in after.Imports)
                        {
                            if(import.Scope is not null||alias!=FeatureBlueprint.ImportAlias(import.Id)||
                                imports.TryGetValue(alias,out var existing)&&!SameImport(existing,import))
                                throw new InvalidDataException("Copied shared imports conflict");
                            imports[alias]=import;
                        }
                    }
                    string text=original;
                    foreach(var (alias,import) in imports.Where(row=>!implementation.Imports.ContainsKey(row.Key)).OrderBy(row=>row.Key,StringComparer.Ordinal))
                        text=LegacyDirectDataEdit.InsertStatement(text,$"import {import.Id} as {alias} {import.Signature.Format(false)};");
                    var rebuilt=new Parser(text,implementation.Loc.File).ParseElement();
                    if(!SameBodyContract(rebuilt)||rebuilt.Imports.Count!=imports.Count||imports.Any(row=>!rebuilt.Imports.TryGetValue(row.Key,out var actual)||!SameImport(actual,row.Value)))
                        throw new InvalidDataException("Exact copied shared import union differs");
                    byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(implementation.Loc.File,bytes);files[implementation.Loc.File]=bytes;
                    // The physical declaration was updated exactly once.
                    // Exclude it from the ordinary per-graph writer below.
                    sharedImplementations.Add(id);
                }
                foreach(var group in graphs.Where(g=>targetGraphEntries.Any(row=>row.Entry.Implementation==g.Implementation)).GroupBy(g=>g.Implementation))
                {
                    var implementation=registry.Get(group.Key,"implementation");
                    if(functionSpec is null||!createdFunctions.Any(item=>item.Name.Contains('/')&&
                        functionSpec.BodyTarget(item.Name).ObjectId==implementation.Id&&Destination(functionSpec.ImplementationPath(item.Name))==implementation.Loc.File)||
                        !files.TryGetValue(implementation.Loc.File,out var prior)||implementation.Imports.Count!=0)
                        throw new InvalidDataException("Shared target import owner differs");
                    var imports=new Dictionary<string,Import>(StringComparer.Ordinal);
                    foreach(var graph in group)
                    {
                        var before=new Parser(graph.Before,"<shared-target-before>").ParseElement();
                        var after=new Parser(graph.After,"<shared-target-after>").ParseElement();
                        if(before.Id!=implementation.Id||after.Id!=implementation.Id||before.Function!=implementation.Function||after.Function!=implementation.Function||
                            before.Signature?.Format()!=implementation.Signature?.Format()||after.Signature?.Format()!=implementation.Signature?.Format()||
                            before.Bodies.GetValueOrDefault("common")?.Path!=implementation.Bodies["common"].Path||before.Imports.Count!=0)
                            throw new InvalidDataException("Shared target contract differs");
                        foreach(var (alias,import) in after.Imports)
                        {
                            if(alias!=FeatureBlueprint.ImportAlias(import.Id)||import.Scope is not null||
                                imports.TryGetValue(alias,out var existing)&&(existing.Id!=import.Id||!existing.Signature.Matches(import.Signature)))
                                throw new InvalidDataException("Conflicting native shared import");
                            imports[alias]=import;
                        }
                    }
                    string text=LegacyRead.Decode(prior);
                    foreach(var (alias,import) in imports.OrderBy(row=>row.Key,StringComparer.Ordinal))
                        text=LegacyDirectDataEdit.InsertStatement(text,$"import {import.Id} as {alias} {import.Signature.Format(false)};");
                    var checkedDeclaration=new Parser(text,implementation.Loc.File).ParseElement();
                    if(checkedDeclaration.Id!=implementation.Id||checkedDeclaration.Signature?.Format()!=implementation.Signature?.Format()||
                        checkedDeclaration.Imports.Count!=imports.Count||checkedDeclaration.Bodies.Count!=implementation.Bodies.Count||
                        implementation.Bodies.Any(row=>!checkedDeclaration.Bodies.TryGetValue(row.Key,out var b)||b.Path!=row.Value.Path||b.SourceKind!=row.Value.SourceKind))
                        throw new InvalidDataException("Shared import reconstruction differs");
                    byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(implementation.Loc.File,bytes);files[implementation.Loc.File]=bytes;
                }
                foreach(var confirmed in graphs.Where(graph=>graph.Before!=graph.After&&!sharedImplementations.Contains(graph.Implementation)))
                {
                    var implementation=registry.Get(confirmed.Implementation,"implementation");
                    // Alternate-owner call imports are materialized only for a
                    // confirmed, locally created managed Blueprint. Verify both
                    // native locators, not an arbitrary registered pack owner.
                    bool owned=PackPaths.Namespace(implementation.Id)==registry.Project.Namespace||
                        managedGraphPaths.TryGetValue(confirmed.ScopeId,out var capturedPath)&&capturedPath==confirmed.Path&&
                            managed?.Owns(implementation.Id)==true||
                        (functionSpec is not null&&createdFunctions.Any(item=>item.Unbound&&item.Definition.Blueprint&&item.Name.Contains('/')&&
                            functionSpec.BodyTarget(item.Name).ObjectId==implementation.Id&&
                            functionSpec.GraphPath(item.Name)==confirmed.Path&&
                            Destination(functionSpec.ImplementationPath(item.Name))==implementation.Loc.File))||
                        (functionSpec is not null&&createdProviders.Any(provider=>PrivateSlotCopy.Target(provider.Marker)&&provider.Donor is not null&&
                            functionSpec.PrivateSlots?.Record(provider.Marker) is {Active:true} privateSlot&&privateSlot.Implementation==implementation.Id&&
                            functionSpec.BodyTarget(provider.Name).ObjectId==implementation.Id&&
                            functionSpec.ProviderGraphSnapshots(provider) is [var snapshot]&&snapshot.Observation.ScopedCopySourceKind=="blueprint"&&
                            snapshot.View.ObjectId==confirmed.ScopeId&&snapshot.Path==confirmed.Path&&
                            Destination(functionSpec.ImplementationPath(provider.Name))==implementation.Loc.File));
                    if(!owned||
                        !files.TryGetValue(implementation.Loc.File,out var prior)||LegacyRead.Decode(prior)!=confirmed.Before)
                        throw new InvalidDataException("Call implementation ownership or source changed");
                    var parsed=new Parser(confirmed.After,implementation.Loc.File).ParseElement();
                    if(parsed.Id!=implementation.Id||parsed.Function!=implementation.Function||
                        parsed.Signature?.Format()!=implementation.Signature?.Format())
                        throw new InvalidDataException("Reconstructed call import changed implementation contract");
                    byte[] bytes=LegacyRead.Encode(confirmed.After,LegacyRead.HasBom(prior));
                    File.WriteAllBytes(implementation.Loc.File,bytes);files[implementation.Loc.File]=bytes;
                }
            }
            foreach(var confirmed in graphs)
            {
                var graph=confirmed.Graph;
                string path = Destination(confirmed.Path);
                if (!System.Text.Json.Nodes.JsonNode.DeepEquals(graph, ObservedBlueprint.ParseObject(files[path])))
                {
                    byte[] graphBytes = Encoding.UTF8.GetBytes(graph.ToJsonString());
                    File.WriteAllBytes(path, graphBytes);
                    files[path] = graphBytes;
                }
            }

            TargetGraphSpec.MaterializeDeclarations(root,targetGraphEntries,files);
            targetSpec?.Materialize(root,specializedBodies,removedBodies,files);
            if(configChoice is not null)projectConfiguration!.Materialize(manifest,files,configChoice);
            if(projectConfiguration is not null)foreach(var reusableRegistration in projectConfiguration.Reusable)ReusablePackExport.MaterializeNew(manifest,files,reusableRegistration.Value.Snapshot);
            var linkedProviders=GameProviders.Materialize(manifest,files,providers,selected);
            long editedMs=clock.ElapsedMilliseconds;
            byte[] ReadApprovedAction(string path)
            {
                var bytes=ReadCaptured(path);
                if(inMemory.TryGetValue(path,out var source)&&ReferenceEquals(source.Bytes,bytes))
                {
                    if(source.Hash!=JsonData.HashBytes(bytes)||File.Exists(path)||Directory.Exists(path)||
                       new FileInfo(path).LinkTarget!=null)
                        throw new IOException("Captured Action input changed or shadowed");
                }
                else if(new FileInfo(path).LinkTarget!=null||new FileInfo(path).Length!=bytes.LongLength||
                        !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                    throw new IOException("Materialized Action input changed");
                return bytes;
            }
            void VerifyFiles()
            {
                long started=clock.ElapsedMilliseconds;
                proofs++;
                workspace.VerifyDirectory();
                foreach (var (path, bytes) in files)
                {
                    if(inMemory.TryGetValue(path,out var source)&&ReferenceEquals(source.Bytes,bytes))
                    {
                        if(privateCapture)_=ReadApprovedAction(path);
                        else if(source.Hash!=JsonData.HashBytes(bytes))throw new IOException("Captured input changed");
                        continue;
                    }
                    if (!string.Equals(PackPaths.Resolve(path), path, OperatingSystem.IsWindows() ?
                        StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                        new FileInfo(path).LinkTarget is not null || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                        throw new IOException("Reconstructed source changed");
                    proofBytes+=bytes.Length;
                }
                proofMs+=clock.ElapsedMilliseconds-started;
            }
            VerifyFiles();
            long scanStart=clock.ElapsedMilliseconds;
            var snapshot = new LegacyRead(true,manifest, rawReader: ReadCaptured,memo:memo,memoryInputs:sparse);
            long scanMs=clock.ElapsedMilliseconds-scanStart;
            foreach (var edit in values)
            {
                if(RigAssetCatalog.IsType(edit.Type))
                {
                    var native=snapshot.Registry!.Get(edit.Key.ObjectId,"object").Values[edit.Key.FieldId];
                    if(native.Origin!=edit.Key.ObjectId||!JsonElement.DeepEquals(native.Value,edit.After))
                        throw new InvalidDataException("Reconstructed native asset document differs");
                    continue;
                }
                var datum=snapshot.Registry!.Get(edit.Key.ObjectId,"object").Data[edit.Key.FieldId];
                if(edit.ReferenceSchema is null?!JsonElement.DeepEquals(datum.Scalar!.Value,edit.After):
                    datum.Kind!="reference"||datum.Reference!=edit.After.GetProperty("$ref").GetString())
                    throw new InvalidDataException("Reconstructed data does not match confirmed revision");
            }
            OwnedTreeMaterializer.Verify(snapshot.Registry!,ownedMaterializations);
            PrivateOwnerStructure.Verify(snapshot.Registry!,privateStructures);
            foreach(var edit in typedEdits)
            {
                bool isDefault=edit.Key.FieldId.StartsWith(TypedDataCatalog.DefaultPrefix,StringComparison.Ordinal);
                string field=edit.Key.FieldId[(isDefault?TypedDataCatalog.DefaultPrefix.Length:TypedDataCatalog.Prefix.Length)..];
                if(isDefault)
                {
                    var defaults=SchemaContracts.EditorDefaults(snapshot.Registry!,edit.Key.ObjectId);
                    var expected=TypedDataCatalog.Native(edit.After);
                    if(expected is null?defaults.ContainsKey(field):!defaults.TryGetValue(field,out var actualDefault)||
                        !LegacyTypedDataEdit.Same(actualDefault,SchemaContracts.FromTransport(expected.Value,edit.Key.ObjectId)))
                        throw new InvalidDataException("Reconstructed native schema default differs");
                    continue;
                }
                var local=snapshot.Registry!.Get(edit.Key.ObjectId,"object");
                var effective=snapshot.Registry.Effective(edit.Key.ObjectId);
                var native=TypedDataCatalog.EffectiveNative(edit.After);
                if(local.Data.ContainsKey(field)!=TypedDataCatalog.Local(edit.After)||
                    (native is null?effective.Data.ContainsKey(field):!effective.Data.TryGetValue(field,out var actual)||
                        !LegacyTypedDataEdit.Same(actual,SchemaContracts.FromTransport(native.Value,edit.Key.ObjectId))))
                    throw new InvalidDataException("Reconstructed typed value or local override differs");
            }
            foreach(string id in importedDeleted.Concat(nativeDeleted))
                if(snapshot.Snapshot.Elements.Any(row=>row.Declaration.Id==id))
                    throw new InvalidDataException("Removed imported object was reconstructed");
            foreach(var item in importedAdditions)
            {
                var schema=snapshot.Registry!.Get(item.Schema,"schema");
                if(!schema.Fields.TryGetValue(item.Name,out var field)||field.Type!=item.Type||
                    field.Kind!="general"||field.Cardinality!="single"||item.Values.Any(pair=>
                        !CreatedValue.Same(snapshot.Registry.Get(pair.Key,"object").Data[item.Name],item.Type,pair.Value,pair.Key)))
                    throw new InvalidDataException("Reconstructed imported field does not match confirmed revision");
            }
            foreach (var item in createdObjects)
            {
                var schema=snapshot.Registry!.Get(creationSpec!.SchemaFor(item.Name),"schema");
                if(!creationSpec.MatchesDefinition(schema,item.Definition))
                    throw new InvalidDataException("Reconstructed schema does not match confirmed revision");
                if(!item.Present)
                {
                    if(snapshot.Snapshot.Elements.Any(row=>row.Declaration.Id==creationSpec.Id(item.Name)))
                        throw new InvalidDataException("Removed object was reconstructed");
                    continue;
                }
                var declaration=snapshot.Registry.Get(creationSpec.Id(item.Name),"object");
                if (declaration.Uses is not [var use] || use.Id != creationSpec.SchemaFor(item.Name) ||
                    declaration.Data.Count != item.Values.Count || item.Values.Any(pair =>
                    !ObjectCreationSpec.SameValue(declaration.Data[pair.Key],item.Definition[pair.Key],pair.Value,declaration.Id)))
                    throw new InvalidDataException("Reconstructed object does not match confirmed revision");
            }
            NativePresentation.VerifyMaterialized(snapshot.Registry!,presentationEdits);
            foreach(var declaration in semanticDeclarations)
            {
                var actual=snapshot.Registry!.Get(semanticSpec!.DeclarationId(declaration),declaration.Kind);
                var folder=semanticEdits.SingleOrDefault(edit=>edit.Id==actual.Id&&edit.Field==SemanticDeclarationCreation.Folder);
                if(actual.Description!=declaration.Description||actual.Parent!=declaration.Parent||
                    actual.Values.Count!=(declaration.Group is null?0:1)+(folder is null?0:1)+
                    presentationEdits.Count(edit=>edit.Spec.Target.ObjectId==actual.Id&&(edit.Spec.Key is "editorIcon" or NativePresentation.ConceptKey)&&edit.Value.Length!=0)||
                    (declaration.Group is not null&&actual.Values["editorBrowserGroup"].Value.GetString()!=declaration.Group))
                    throw new InvalidDataException("Reconstructed semantic declaration differs");
            }
            foreach(var edit in semanticEdits)
            {
                var actual=snapshot.Registry!.Get(edit.Id);
                var relationTarget=new RevisionTarget(edit.Id,edit.Field);
                if(SemanticDeclarationCreation.IsRelation(relationTarget))
                {
                    var refs=SemanticDeclarationCreation.RelationKind(relationTarget)=="contain"?actual.Contains:actual.Uses;
                    if(refs.Count(edge=>edge.Id==SemanticDeclarationCreation.RelationDestination(relationTarget))!=(edit.Value=="true"?1:0))
                        throw new InvalidDataException("Confirmed native relation reconstruction differs");
                    continue;
                }
                if(edit.Field==SemanticDeclarationCreation.Parent)
                {
                    if(actual.Parent!=(edit.Value.Length==0?null:edit.Value))throw new InvalidDataException("Confirmed native inheritance differs");
                    continue;
                }
                if(edit.Field==SemanticDeclarationCreation.Description?actual.Description!=edit.Value:
                    !actual.Values.TryGetValue("editorFolder",out var folder)||folder.Value.GetString()!=edit.Value)
                    throw new InvalidDataException("Confirmed metadata reconstruction differs");
            }
            foreach(var kind in kindDeclarations)
            {
                var actual=snapshot.Registry!.Get(kind.Id,"enum");
                if(InformationEnums.Generate(actual).Source!=InformationEnums.Generate(kind).Source||
                    !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(EnumDefinition.Members(actual)),JsonSerializer.SerializeToElement(EnumDefinition.Members(kind))))
                    throw new InvalidDataException("Reconstructed Kind identity/display differs");
            }
            foreach(var value in optionalValues)
            {
                var owner=snapshot.Registry!.Get(value.Owner,"object");
                if(!owner.Data.TryGetValue(value.Field,out var actual)||
                    !LegacyTypedDataEdit.Same(actual,SchemaContracts.FromTransport(value.Value,value.Owner)))
                    throw new InvalidDataException("Reconstructed inherited optional value differs");
            }
            foreach(var edit in schemaParentEdits)
            {
                var direct=snapshot.Registry!.Get(edit.ObjectId,"schema");
                var effective=snapshot.Registry.Effective(edit.ObjectId);
                if(direct.Parent!=(edit.Parent.Length==0?null:edit.Parent)||effective.Fields.Count!=edit.Fields.Count||
                    edit.Fields.Any(pair=>!effective.Fields.TryGetValue(pair.Key,out var field)||
                        field.Type!=pair.Value.Type||field.Kind!=pair.Value.Kind||field.Cardinality!=pair.Value.Cardinality||field.Origin!=pair.Value.Origin))
                    throw new InvalidDataException("Confirmed effective schema inheritance differs");
            }
            // The independent final reconstruction must still describe
            // exactly the same live property contracts, not just compatible
            // CLR primitives or a saved declaration's default value.
            foreach(var confirmed in graphs.Where(graph=>graph.PropertyContracts is not null))
                if(RuntimeObjectContracts.ForGraph(snapshot.Registry!,confirmed.Implementation,confirmed.Graph).Any(pair=>
                    !System.Text.Json.Nodes.JsonNode.DeepEquals(confirmed.PropertyContracts![pair.Key],pair.Value)))
                    throw new InvalidDataException("Reconstructed native property contract differs");
            if(typedTransfer is not null)
            {
                // All existing overlay value/contract checks above use
                // stable original journal IDs. Relocate only the verified
                // final native bytes in the isolated Build workspace.
                TypedPackTransfer.Materialize(root,manifest,files,typedTransfer);
                VerifyFiles();
                snapshot=new LegacyRead(true,manifest,rawReader:ReadCaptured,memo:memo);
                foreach(var (oldId,newId) in typedTransfer.Map)
                {
                    if(snapshot.Snapshot.Elements.Any(row=>row.Declaration.Id==oldId))
                        throw new InvalidDataException("Original typed transfer registration still active");
                    _=snapshot.Registry!.Get(newId);
                }
            }
            long registryStart=clock.ElapsedMilliseconds;
            RegistryValidation.Validate(snapshot.Registry!, target);
            long registryMs=clock.ElapsedMilliseconds-registryStart;
            if(packExport)
            {
                VerifyFiles();
                ReusablePackExport.Write(packExportDirectory!,snapshot.Registry!,files,packNamespace!,revision,
                    inputs.Approval??throw new InvalidOperationException("Exact pack approval required"),sourceApproval,resourceCopy);
                return;
            }
            if(packageDirectory is not null)
            {
                VerifyFiles();
                var nativeFiles=files.Where(pair=>!tool.Keys.Any(relative=>files.Comparer.Equals(Destination(relative),pair.Key))).ToDictionary(pair=>pair.Key,pair=>pair.Value,files.Comparer);
                LocalEditorPackage.Write(packageDirectory,root,manifest,nativeFiles,revision,resourceCopy??throw new InvalidOperationException("Resource export snapshot required"),inputs.Approval,sourceApproval,legacyResources?.Digest);
                return; // no compiler, executable, or target launcher
            }
            if(context is not null)
            {
                if(snapshotApproval is null||!execute)throw new InvalidDataException("Approved context execution snapshot required");
                var action=approvedSelf??NativeContextAction.Confirm(snapshot.Registry!,context,target);
                if(approvedSelf!=null)
                {
                    var planner=new Planner(snapshot.Registry!,target);
                    var caller=approvedPack==null?action.Function:snapshot.Registry!.Project.Entry!;
                    planner.Bind(caller,action.Function);
                    if(planner.Bindings[new(caller,action.Function)].Implementation!=action.Provider)
                        throw new InvalidDataException("Reviewed self provider changed");
                }
                var arguments=action.ResolveArguments(snapshot.Registry!,context);
                if(action.HasReferences)
                {
                    if(compareWith is not null)throw new InvalidDataException("Object handles cannot cross comparison processes");
                    const string pack="Confectory.ObjectModel";
                    var model=snapshot.Registry!.Packs[pack];
                    string path=snapshot.Registry.Paths[pack];
                    _=NativePackRequirements.ObjectModel(model,Path.GetFileName(path),
                        name=>ReadCaptured(Path.Combine(Path.GetDirectoryName(path)!,name)));
                }
                if(compareWith is { } variant)
                {
                    var variantAction=NativeContextAction.Confirm(snapshot.Registry!,variant,target);
                    var variantArguments=variantAction.ResolveArguments(snapshot.Registry!,variant);
                    ContextExperimentCase.Cache experimentArtifactCache;
                    int compilerInvocations;
                    if(comparisonCache is null)
                    {
                        string comparisonWork=Path.Combine(store,"context-work-"+Guid.NewGuid().ToString("N"));
                        TypedLegacyCompilation comparisonCompilation;
                        using(var comparisonWorkspace=new LegacyWorkspace(manifest,comparisonWork))
                            comparisonCompilation=comparisonWorkspace.CompileTyped(action.Function,action.Provider,target);
                        if(!comparisonCompilation.Success||comparisonCompilation.Artifact is null||comparisonCompilation.CompilerInvocations!=1)
                            throw new InvalidOperationException(comparisonCompilation.Diagnostics);
                        experimentArtifactCache=ContextExperimentCase.Capture(store,snapshotApproval,manifest,comparisonWork,comparisonCompilation.Artifact);
                        compilerInvocations=comparisonCompilation.CompilerInvocations;
                    }
                    else
                    {
                        experimentArtifactCache=comparisonCache;
                        if(experimentArtifactCache.SnapshotDigest!=snapshotApproval||experimentArtifactCache.Artifact.Function!=action.Function||
                            experimentArtifactCache.Artifact.Provider!=action.Provider||experimentArtifactCache.Artifact.Target!=target)
                            throw new InvalidDataException("Exact approved comparison reuse basis required");
                        // The old captured journal/baseline must still equal the newly
                        // approved snapshot; the old workspace checks source content
                        // and complete artifact receipt before each detached RunTyped.
                        _=ReadExact(experimentArtifactCache.Store,revision,(b,s,j,d,g,p,k,c,f,o,_,_,_,_)=>
                            b.Reconstruction?.Approval==approval?true:throw new InvalidDataException("Comparison reuse baseline differs"),snapshotApproval,buildApproval:approval);
                        compilerInvocations=0;
                    }
                    var paths=ContextExperimentCase.Paths(experimentArtifactCache);
                    VerifyFiles();
                    var caseA=ContextExperimentCase.Execute(experimentArtifactCache.Store,"a",paths.Manifest,paths.Workspace,experimentArtifactCache.Artifact,arguments);
                    VerifyFiles();
                    var caseB=ContextExperimentCase.Execute(experimentArtifactCache.Store,"b",paths.Manifest,paths.Workspace,experimentArtifactCache.Artifact,variantArguments);
                    VerifyFiles();
                    string comparisonReceipt=JsonSerializer.Serialize(new {identity,revision,approval=inputs.Approval,sourceApproval,target,
                        executed=true,context=JsonData.Digest(context),comparison=JsonData.Digest(variant),caseA,caseB,
                        compilerInvocations,artifact=experimentArtifactCache.Artifact.Id,cache=experimentArtifactCache,output=root},
                        new JsonSerializerOptions(JsonSerializerDefaults.Web));
                    File.WriteAllText(Path.Combine(root,"comparison-receipt.json"),comparisonReceipt);
                    Console.WriteLine(comparisonReceipt);
                    return;
                }
                long boundMs=clock.ElapsedMilliseconds;
                var emission=new PrivateEmission(frameCancellation);
                var privateCode=actionUnits==null?null:new ActionUnits(Console.Out,actionUnits){
                    // Value-object lookups require the registry. A replay may only
                    // pass freshly normalized arguments through unchanged.
                    ReadApproved=sparse?ReadApprovedAction:null,
                    Local=OperatingSystem.IsLinux()&&!action.HasReferences&&approvedPack==null?emission.Compile:null,
                    Basis=JsonElement.DeepEquals(arguments,context.Args)&&
                        action.Contracts!.All(c=>!c.IsValueObject)?dispatch:null
                };
                var workPath=Path.Combine(store,"context-work-"+Guid.NewGuid().ToString("N"));
                using var contextWorkspace=privateCode==null?new LegacyWorkspace(manifest,workPath):
                    new LegacyWorkspace(snapshot,workPath,privateCode);

                string? selectedBody=null;
                long invokeAt=0;
                var original=Console.Out;using var capturedOutput=new StringWriter();
                TypedLegacyResult result;
                try
                {
                    Console.SetOut(capturedOutput);
                    if(action.HasReferences)
                    {
                        var bindings=action.Contracts!.Select((contract,i)=>
                        {
                            if(!contract.IsReference)return null;
                            return contract.ReferenceItems(arguments[i]).Select(supplied=>
                                new LegacyWorkspace.ReferenceInput(supplied.Owner,supplied.Function,supplied.Provider,contract.Information!)).ToArray();
                        }).ToArray();
                        result=contextWorkspace.InvokeReferences(snapshot,action.Function,action.Provider,target,arguments,bindings);
                    }
                    else if(approvedSelf?.Outputs.Length>0&&approvedPack==null&&snapshot.Registry!.Get(action.Provider,"implementation").Bodies.GetValueOrDefault("common")?.SourceKind=="csharp")
                    {
                        var linked=contextWorkspace.CompileProjectOutputs(action.Function,target,action.Provider,action.Signature);
                        if(!linked.Success||linked.Closure is null)throw new InvalidOperationException(linked.Diagnostics);
                        privateCode?.Seal();invokeAt=clock.ElapsedMilliseconds;
                        result=contextWorkspace.RunShared(linked.Closure.Id,arguments);
                    }
                    else if(approvedPack!=null || approvedSelf!=null && snapshot.Registry!.Get(action.Provider,"implementation").Bodies
                        .GetValueOrDefault("common")?.SourceKind=="blueprint")
                    {
                        // The exact reviewed graph has imports. Use the planner's selected
                        // closure, never the project entry point or a direct C# fallback.
                        var linked=approvedSelf?.FrameMode is {} mode?
                            contextWorkspace.CompileFrame(action.Function,target,action.Provider,action.Signature,mode):
                            approvedPack==null?contextWorkspace.CompileShared(action.Function,target):
                            contextWorkspace.CompileSharedOutputs(action.Function,target,action.Provider,action.Signature,
                                approvedPack.Version,approvedPack.Targets[target]);
                        if(!linked.Success||linked.Closure is null)throw new InvalidOperationException(linked.Diagnostics);
                        privateCode?.Seal();invokeAt=clock.ElapsedMilliseconds;
                        result=contextWorkspace.RunShared(linked.Closure.Id,arguments,frameCancellation);
                    }
                    else
                    {
                        var compiled=contextWorkspace.CompileTyped(action.Function,action.Provider,target);
                        if(!compiled.Success||compiled.Artifact is null)throw new InvalidOperationException(compiled.Diagnostics);
                        if(privateCode?.Basis is {} basisKey)
                            privateCode.Prepared=new(basisKey,compiled.Artifact.Fingerprint,Typed:compiled.Artifact);
                        privateCode?.Seal();invokeAt=clock.ElapsedMilliseconds;
                        selectedBody=compiled.Artifact.BodyTarget;
                        result=contextWorkspace.RunTyped(compiled.Artifact.Id,arguments);
                    }
                }
                finally{Console.SetOut(original);}
                long returnedMs=clock.ElapsedMilliseconds;
                VerifyFiles();
                Console.WriteLine(JsonSerializer.Serialize(new {identity,revision,approval=inputs.Approval,sourceApproval,target,
                    executed=true,context=JsonData.Digest(context),contextResult=result.Value,selectedBody,
                    actionTiming=privateCode==null?null:new{decodedMs,readMs,stageMs=stagedMs-readMs,stagedFiles,stagedBytes,
                        overlayMs=editedMs-stagedMs,scanMs,bindAndCheckMs=boundMs-editedMs-scanMs,
                        hostedCompiles=emission.Count,hostedMs=emission.Milliseconds,observedMs,toolMs=readMs-observedMs,invokeMs=returnedMs-invokeAt,callMs=returnedMs-boundMs,finalCheckMs=clock.ElapsedMilliseconds-returnedMs,
                        proofMs,proofBytes,paths=pathMeter.Observations,totalMs=clock.ElapsedMilliseconds},
                    stdout=capturedOutput.ToString(),output=root},
                    new JsonSerializerOptions(JsonSerializerDefaults.Web)));
                return;
            }
            // Actual old pack planner / compiler / linker. The isolated
            // temporary project is the sole source and build destination.
            if(interactiveStage)
            {
                if(snapshotApproval is null||!execute||context is not null)throw new InvalidDataException("Explicit approved Stage snapshot required");
                RequireStageInteractive(snapshot.Registry!,target,ReadCaptured);
            }
            if(target=="android")
            {
                if(inputs.Selection?.AndroidExport!=true||resourceCopy is null)
                    throw new InvalidDataException("Approved Android source export and exact asset revision required");
                string exporter=Path.Combine(root,inputs.Selection.TargetDirectory,"bin","Release","net10.0","android-export","Confectory.AndroidExport.dll");
                string stage=Path.Combine(root,".confectory","android-source-export");
                var result=Processes.Run([Processes.DotNet(),exporter,manifest,stage]);
                if(result.ExitCode!=0)throw new InvalidOperationException("Approved Android source export failed: "+result.Stderr);
                VerifyFiles();
                LocalAndroidRuntimePackage.Write(runtimeDirectory!,root,stage,result.Stdout,snapshot.Registry!,revision,resourceCopy,inputs.Approval,sourceApproval,pictureRefs,androidMeshes);
                return;
            }
            // Final check uses the exact materialized bindings including authored
            // functions and dynamic receivers. No compiler or target executable yet.
            if(nodeCheck==null&&scenePlan==null&&!interactiveStage&&target is ("linux" or "windows" or "portable")){
                var exact=new Planner(snapshot.Registry!,target).Plan();
                var readiness=PlatformReadiness.Inspect(exact,runtimeScreens,new HashSet<string>());
                if(readiness.Problem is {} problem)throw new InvalidDataException(problem);
            }
            long materializedMs=clock.ElapsedMilliseconds;
            long stagedPaths=pathMeter.Observations-readPaths,stagedPathMs=pathMeter.Milliseconds-readPathMs;
            string? basis=requested is not null&&snapshotApproval!=null&&approval!=null&&scenePlan==null&&context==null&&nodeCheck==null&&
                !interactiveStage&&!fixedApplication&&packageDirectory==null&&!packExport&&
                target is ("portable" or "linux" or "windows")
                ?NativeKey(snapshotApproval,revision,approval,sourceApproval,target,modsEnabled,
                    null,developmentFunctions):null;
            SceneExperiment.Cache? nativeCache=null;
            if(requested!=null&&requested!="capture")
            {
                nativeCache=JsonSerializer.Deserialize<SceneExperiment.Cache>(requested)??throw new InvalidDataException("Missing approved link");
                if(basis==null||nativeCache.SnapshotDigest!=basis||nativeCache.Target!=target||packCache!=null)
                    throw new InvalidDataException("Approved nativeCache build identity changed");
            }
            using var cache=packCache is null?null:new ApprovedPackBuildCache(packCache);
            string compileManifest=sparse?manifest:cache?.Prepare(manifest,snapshot.Registry!,files)??manifest;
            Builder.DevelopmentFunctions? profile=developmentFunctions
                ?new()
                :null;
            bool sceneArtifactReused=sceneCache is not null;
            string? priorOffline=Environment.GetEnvironmentVariable("CONFECTORY_BROWSER_OFFLINE");
            if(target=="browser")Environment.SetEnvironmentVariable("CONFECTORY_BROWSER_OFFLINE","1");
            JsonObject report;
            Builder? compiler=null;
            bool reused=false;
            long preparedMs=clock.ElapsedMilliseconds;
            try{
                if(nativeCache!=null)
                {
                    var currentTool=new TargetTool(snapshot.Registry!,target);
                    if(nativeCache.SelectionDigest!=currentTool.Info["toolchain"]?.GetValue<string>())throw new InvalidDataException("Target compiler changed. Build again.");
                    report=SceneExperiment.Restore(root,nativeCache,basis!,target);
                    report.Remove("sceneArtifactReused");
                    report["mode"]=developmentFunctions?"development":"final";
                    report["artifactLayout"]=developmentFunctions?Builder.DevelopmentArtifactLayout:Builder.ArtifactLayout;
                    report["modsEnabled"]=modsEnabled;
                    report["nativeArtifactReused"]=reused=true;
                }
                else if(nodeCheck is not null||sceneArtifactReused)
                    report = nodeCheck is not null?
                new Builder(compileManifest,target).CheckBlueprintNode(nodeCheck.Id,"common",nodeCheck.Field[5..]):
                SceneExperiment.Restore(root,sceneCache!,snapshotApproval!,target);
                else
                {
                compiler=new Builder(compileManifest,target,cache?.Artifacts,cache?.Artifacts,profile,
                    cache is null?null:(implementation,body,path)=>cache.PrepareFunctionBody(manifest,implementation,body,path,files),
                    sparse?snapshot.Registry:null,sparse?ReadCaptured:null,cache==null?null:cache.SelectUnit)
                    { Providers=linkedProviders,PublicationValues=publicationValues,PublicationRevision=snapshotApproval!=null&&scenePlan==null&&context==null&&!interactiveStage?revision:null };
                report=fixedApplication?compiler.BuildFixed(""):compiler.Build(modsEnabled,"",scenePlan?.OmittedRoots?.ToHashSet(StringComparer.Ordinal));
                }
            }
            finally{if(target=="browser")Environment.SetEnvironmentVariable("CONFECTORY_BROWSER_OFFLINE",priorOffline);}
            long linkedMs=clock.ElapsedMilliseconds;
            if(scenePlan is not null&&execute&&sceneCache is null)sceneCache=SceneExperiment.Capture(root,snapshotApproval!,target,scenePlan,report);
            string? buildCacheDigest=cache?.Verify();
            VerifyFiles();
            if(runtimeDirectory is not null)
            {
                if(target=="browser")LocalBrowserRuntimePackage.Write(runtimeDirectory,root,report,revision,resourceCopy??throw new InvalidDataException("Exact resource snapshot required"),inputs.Approval,sourceApproval);
                else LocalRuntimePackage.Write(runtimeDirectory,root,report,revision,target,resourceCopy??throw new InvalidDataException("Exact resource snapshot required"),inputs.Approval,sourceApproval,scenePlan,buildCacheDigest,exportedInputs);
                return;
            }
            // Capture the exact publishable subset before launching any game.
            // Cache budgets are optional and never limit otherwise valid builds.
            if(!reused&&basis!=null&&compiler!=null&&compiler.Tool.Info["linkReuse"]?.ToString()=="dotnet-relocatable-v1")
            {
                try { nativeCache=SceneExperiment.CaptureNative(root,basis,target,compiler.Tool.Info["toolchain"]!.GetValue<string>(),report,development:developmentFunctions); }
                catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException){nativeCache=null;}
            }
            if(attachedPictures)LocalRuntimePackage.Attach(root,report,resourceCopy!);
            long readyMs=clock.ElapsedMilliseconds;
            var detail=new ReconstructionCost(observedMs,readMs-observedMs,projection.Captures,projection.Hits,
                stagedMs-readMs,stagedFiles,stagedBytes,editedMs-stagedMs,scanMs,registryMs,capturedReads,proofs,
                proofMs,proofBytes,grouped.Count,scalarFiles,directories.Count,memo.Parsed,memo.Reused,
                readPaths,readPathMs,stagedPaths,stagedPathMs,inMemory.Count,files.Count(pair=>!inMemory.TryGetValue(pair.Key,out var source)||!ReferenceEquals(source.Bytes,pair.Value)));
            var buildTiming=new {readMs,detail,materializeMs=materializedMs-readMs,cacheMs=preparedMs-materializedMs,
                linkAndCompileMs=linkedMs-preparedMs,verifyAndPublishMs=readyMs-linkedMs,readyMs,reused};
            if(scenePlan is not null)SceneExperiment.Attach(root,report,scenePlan);
            var buildCost=BuildCost.Measure(report["statistics"],readMs,materializedMs,preparedMs,linkedMs,readyMs,reused) with {Reconstruction=detail,
                DeferredDlls=cache?.DeferredFiles??0,DllChecks=cache?.VerifiedFiles??0,DllBytes=cache?.VerifiedBytes??0,
                Assets=attachedPictures?resourceCopy!.Files.Length:0,
                CompiledUnits=report["statistics"]?["compiledImplementations"]?.AsArray().Count??0,
                ReusedUnits=report["statistics"]?["reusedImplementations"]?.AsArray().Count??0};
            if(interactiveFrame&&scenePlan==null)buildCost.SendBeforeStart();
            string? stdout = null;
            if (execute)
            {
                var command = report["run"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
                if(interactiveStage)
                {
                    // Inherit only the already approved child process
                    // standard streams. The fixed adapter validates the
                    // bounded typed command protocol on its owner thread.
                    var launch=new System.Diagnostics.ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true};
                    launch.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"]="1";launch.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"]="1";
                    foreach(string arg in command.Skip(1))launch.ArgumentList.Add(arg);
                    using var runtime=System.Diagnostics.Process.Start(launch)??throw new IOException("Native Stage process unavailable");
                    runtime.WaitForExit();
                    if(runtime.ExitCode!=0)throw new InvalidOperationException("Native Stage execution failed");
                    stdout="Native Stage session closed";
                }
                else if(interactiveFrame)stdout=RunOwnedFrame(command,frameEnvironment!,playerKeys);
                else
                {
                    var run = checkpointEnvironment is null?Processes.Run(command):Processes.RunWithEnvironment(command,checkpointEnvironment);
                    if (run.ExitCode != 0) throw new InvalidOperationException("Reconstructed project execution failed");
                    stdout = run.Stdout;
                }
                VerifyFiles();
            }
            if(sceneCache is not null)_=SceneExperiment.Read(sceneCache,snapshotApproval!,target);
            if(cache is not null&&cache.Verify()!=buildCacheDigest)throw new IOException("Approved pack cache changed after Build");
            var receipt = new { identity, revision, count, approval = inputs.Approval, sourceApproval, target, executed = execute, stdout, output = root,buildCacheDigest,buildTiming,buildCost,nativeCache,
                report = report.DeepClone(), reconstructedSourceRevision = snapshot.Snapshot.Revision,sceneDigest=scenePlan is null?null:JsonData.Digest(scenePlan),sceneArtifactReused,sceneCache, resourceRevision=attachedPictures?resourceCopy!.Revision:(long?)null,resourceDigest=attachedPictures?JsonData.Digest(resourceCopy):null };
            string json = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            File.WriteAllText(Path.Combine(root, "reconstruction-receipt.json"), json);
            Console.WriteLine(json);
        }
    }

    static void ReplayNative(string store,long revision,string approval,string? sourceApproval,string digest,string target,bool modsEnabled,
        bool execute,bool frame,Dictionary<string,string>? frameEnvironment,string? playerKeys,Dictionary<string,string>? checkpointEnvironment,
        string requested,System.Diagnostics.Stopwatch clock,bool developmentFunctions,
        ManagedResourceLedger.ExportCopy? resources=null,string? destination=null,LocalRuntimePackage.Player? exportedInputs=null)
    {
        string basis=NativeKey(digest,revision,approval,sourceApproval,target,modsEnabled,null,developmentFunctions);
        var nativeCache=JsonSerializer.Deserialize<SceneExperiment.Cache>(requested)??throw new InvalidDataException("Missing approved build");
        if(nativeCache.SnapshotDigest!=basis||nativeCache.Target!=target)throw new InvalidDataException("Approved build basis changed");
        using(var snapshot=TargetJournalDirectory.Open(store,false))
        {
            var (baseline,verify)=snapshot.OpenBaseline(null);
            using var journal=snapshot.OpenJournal(false);
            snapshot.VerifyJournal(journal);verify();
            if(SnapshotDigest(baseline,journal)!=digest)throw new InvalidDataException("Approved snapshot changed");
            snapshot.VerifyJournal(journal);verify();
        }
        long readMs=clock.ElapsedMilliseconds;
        if(DotNetToolEnvironment.Stamp(DotNetToolEnvironment.FindSdk())!=nativeCache.SelectionDigest)
            throw new InvalidDataException("The approved compiler or runtime changed. Build again.");
        long checkedMs=clock.ElapsedMilliseconds;
        string output=Path.GetFullPath(Path.Combine(Path.GetTempPath(),"confectory-reconstruction-"+Guid.NewGuid().ToString("N")));
        using var workspace=TargetJournalDirectory.Open(output,true);
        // Only the verified bytes enter a fresh private launch directory.
        // Neither the original path nor a command in an on-disk report runs.
        if(destination!=null)
        {
            if(developmentFunctions||modsEnabled||execute||frame)throw new InvalidDataException("Export mode mismatch");
            LocalRuntimePackage.ExportImage(destination,output,revision,target,resources!,approval,sourceApproval,
                nativeCache,basis,clock,readMs,checkedMs,exportedInputs);
            return;
        }
        var report=SceneExperiment.Restore(output,nativeCache,basis,target);
        report.Remove("sceneArtifactReused");
        report["nativeArtifactReused"]=true;
        report["mode"]=developmentFunctions?"development":"final";
        report["artifactLayout"]=developmentFunctions?Builder.DevelopmentArtifactLayout:Builder.ArtifactLayout;
        report["modsEnabled"]=modsEnabled;
        if(resources!=null)LocalRuntimePackage.Attach(output,report,resources);
        long readyMs=clock.ElapsedMilliseconds;
        var buildTiming=new{readMs,assets=resources?.Files.Length??0,materializeMs=0,cacheMs=checkedMs-readMs,linkAndCompileMs=0,
            verifyAndPublishMs=readyMs-checkedMs,readyMs,reused=true,compiled=0};
        var buildCost=BuildCost.Measure(null,readMs,readMs,checkedMs,checkedMs,readyMs,true) with {Assets=resources?.Files.Length??0};
        if(frame)buildCost.SendBeforeStart();
        string? stdout=null;
        if(execute)
        {
            var command=report["run"]!.AsArray().Select(node=>node!.GetValue<string>()).ToArray();
            if(frame)stdout=RunOwnedFrame(command,frameEnvironment!,playerKeys);
            else
            {
                var run=checkpointEnvironment is null?Processes.Run(command):Processes.RunWithEnvironment(command,checkpointEnvironment);
                if(run.ExitCode!=0)throw new InvalidOperationException("Approved game execution failed");
                stdout=run.Stdout;
            }
        }
        var receipt=new{revision,approval,sourceApproval,target,executed=execute,stdout,output,buildTiming,buildCost,nativeCache,report,
            resourceRevision=resources?.Revision,resourceDigest=resources is null?null:JsonData.Digest(resources)};
        string json=JsonSerializer.Serialize(receipt,new JsonSerializerOptions(JsonSerializerDefaults.Web));
        File.WriteAllText(Path.Combine(output,"reconstruction-receipt.json"),json);
        Console.WriteLine(json);
    }


    // Only counters from the approved build child. Never forward a compiler
    // command, file name, runtime text or capability into copyable diagnostics.
    internal sealed record ReconstructionCost(long ObservedMs,long ToolMs,int Captures,int ProjectionHits,
        long StageMs,int StagedFiles,long StagedBytes,long EditsMs,long ScanMs,long RegistryMs,
        int CapturedReads,int Proofs,long ProofMs,long ProofBytes,int ScalarFields,int ScalarFiles,
        int CreatedDirectories,int Parsed,int MemoHits,long ReadPaths,long ReadPathMs,long StagedPaths,long StagedPathMs,int VirtualInputs,int PhysicalInputs);
    internal sealed record BuildCost(long ReadMs,long MaterializeMs,long CacheMs,long LinkAndCompileMs,
        long VerifyAndPublishMs,long ReadyMs,bool Reused,int Contracts,int Packs,int Links,int PackHits)
    {
        public ReconstructionCost? Reconstruction {get;init;}
        public int Assets {get;init;}
        public int ExportFiles {get;init;}
        public int DeferredDlls {get;init;}
        public int DllChecks {get;init;}
        public long DllBytes {get;init;}
        public int CompiledUnits {get;init;}
        public int ReusedUnits {get;init;}
        internal static BuildCost Measure(JsonNode? stats,long read,long materialized,long prepared,long linked,long ready,bool reused)
        {
            int Count(string op)=>stats?["targetInvocations"]?[op]?.GetValue<int>()??0;
            return new(read,materialized-read,prepared-materialized,linked-prepared,ready-linked,ready,reused,
                Count("compile-contract"),Count("compile-pack"),Count("link"),stats?["reusedPacks"]?.AsArray().Count??0);
        }
        // Run's terminal receipt may not exist until Play exits.
        internal void SendBeforeStart()
        {
            Console.WriteLine("HOME_FRAME_COST "+JsonSerializer.Serialize(this));
            Console.Out.Flush();
        }
    }

    internal sealed record PlayEnd(string Cause,string Scope,bool Forced,int Reaped,long SocketMs,long GraceMs,long ReapMs,long DrainMs);
    static string RunOwnedFrame(string[] command,IReadOnlyDictionary<string,string> environment,string? playerKeys)
    {
        var start=new System.Diagnostics.ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in command.Skip(1))start.ArgumentList.Add(arg);
        OwnedFrameControl.RemoveAmbient(start);foreach(var pair in environment)start.Environment[pair.Key]=pair.Value;
        // Only editor-owned frame launches request numeric paint bounds.
        start.Environment["CONFECTORY_FRAME_BOUNDS"]="rgba8-pixels-v1";
        if(playerKeys is not null)start.Environment["CONFECTORY_FRAME_STREAM"]="rgba8-v1";
        if(playerKeys!=null)
        {
            start.RedirectStandardInput=true;
            start.Environment["CONFECTORY_FRAME_SHUTDOWN"]="stdin-eof-v1";
        }
        using var launch=new PlayProcess(start);
        var runtime=launch.Game;
        var closing=new System.Diagnostics.Stopwatch();
        string cause="runtime";
        void Closing(string reason)
        {
            cause=reason;closing.Start();
            if(reason!="runtime")
                try{runtime.StandardInput.Close();}catch(IOException){}
        }
        Task<string> output=Task.FromResult(""),error=Task.FromResult("");
        void Started()
        {
            Console.WriteLine("HOME_FRAME_STARTED "+runtime.Id);Console.Out.Flush();
            output=Drain(runtime.StandardOutput);error=Drain(runtime.StandardError);
        }
        async Task<string> Drain(StreamReader reader)
        {
            var buffer=new char[2048];var tail=new StringBuilder();
            for(int count;(count=await reader.ReadAsync(buffer))!=0;)
            {
                string chunk=new(buffer,0,count);tail.Append(chunk);
                if(tail.Length>65536)tail.Remove(0,tail.Length-65536);
                // Runtime text is always escaped, never interpreted as
                // a frame receipt or a process-control command.
                Console.WriteLine("HOME_FRAME_LOG "+JsonSerializer.Serialize(chunk));Console.Out.Flush();
            }
            return tail.ToString();
        }
        if(playerKeys is null)
        {
            Started();runtime.WaitForExit();Closing("runtime");
        }
        bool requested=playerKeys!=null&&DesktopPlayer.Run(runtime,environment,playerKeys,Started,Closing).GetAwaiter().GetResult();
        long socketMs=closing.ElapsedMilliseconds;
        if(requested)
        {
            // Share the grace interval with socket shutdown. Older loops
            // without the optional EOF protocol still have a hard bound.
            runtime.WaitForExit((int)Math.Max(0,750-closing.ElapsedMilliseconds));
        }
        long beforeEnd=closing.ElapsedMilliseconds;
        launch.End();
        long ended=closing.ElapsedMilliseconds;
        if(!Task.WhenAll(output,error).Wait(TimeSpan.FromSeconds(1)))
            throw new IOException("Play output did not close");
        if(playerKeys!=null)
        {
            Console.WriteLine("HOME_FRAME_END "+JsonSerializer.Serialize(new PlayEnd(cause,launch.Scope,
                launch.Forced,launch.Reaped,socketMs,beforeEnd-socketMs,ended-beforeEnd,closing.ElapsedMilliseconds-ended)));
            Console.Out.Flush();
        }
        if(!launch.Forced&&runtime.ExitCode!=0)throw new InvalidOperationException("Native desktop runtime exited unsuccessfully: "+error.Result);
        return output.Result;
    }

    static void RequireStageInteractive(Registry registry,string target,Func<string,byte[]> read)
    {
        var entry=registry.Project.Entry??throw new InvalidDataException("Native entry required");
        var planner=new Planner(registry,target).Plan();
        var selected=planner.Bindings[new(entry,entry)].Implementation;
        var implementation=registry.Get(selected,"implementation");
        if(implementation.Bodies.Count!=1||!implementation.Bodies.TryGetValue("common",out var body)||body.SourceKind!="csharp"||
            implementation.Imports.Count!=StageInteractiveAdapter.Imports.Length||
            LegacyRead.Decode(read(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(implementation.Loc.File)!,body.Path))))!=StageInteractiveAdapter.Source)
            throw new InvalidDataException("Interactive Stage requires exact trusted adapter source and native imports");
        foreach(var expected in StageInteractiveAdapter.Imports)
        {
            string function="Confectory.Stage::"+expected.Function;
            if(!implementation.Imports.TryGetValue(expected.Alias,out var import)||import.Id!=function||
                (import.Scope is not null&&import.Scope!=entry)||import.Signature.Format(false)!=expected.Signature||
                !planner.Bindings.TryGetValue(new(entry,function),out var binding)||binding.Implementation!=function+"Body")
                throw new InvalidDataException("Interactive Stage native provider binding differs");
        }
    }

    public static void LowerBlueprint(string store, long revision, string implementation)
    {
        var (identity, receipt) = ReadExact(store, revision, (baseline, scope, journal, _,blueprints,_,_,_,functions,_,_,_,_,_) =>
        {
            var selected=blueprints.FindScope(implementation);
            if(selected?.Observed is not { } imported)
                throw new InvalidOperationException("Selected declared Blueprint required");
            var sources = new Dictionary<string, byte[]>(imported.Sources, StringComparer.Ordinal);
            foreach (var edit in AuthoredChanges(baseline, journal,blueprints,functions).Where(edit => edit.Source.Target.ObjectId == implementation && edit.Source.Node is not null))
                sources[edit.Source.Node!] = edit.Inserted is { } inserted?inserted.Record(edit.Text):
                    edit.CreatedFunction?DirectNodeSave.ReplaceSource(sources[edit.Source.Node!],edit.Text):edit.Source.Replace(sources[edit.Source.Node!], edit.Text);
            foreach(var rebind in selected.Routes?.Rebindings(journal)??[])
            {
                var record=ObservedBlueprint.ParseObject(sources[rebind.Node]);
                if(record.Count!=4||record["node"]?.ToString()!=rebind.Node||record["definitionHash"]?.ToString()!=rebind.OriginalHash||
                    record["source"]?.ToString()!=rebind.Source)throw new InvalidDataException("Confirmed native rebind differs");
                record["definitionHash"]=rebind.Hash;sources[rebind.Node]=Encoding.UTF8.GetBytes(record.ToJsonString());
            }
            return (scope,(imported with { Sources = sources }).Lower(selected.View(journal)));
        });
        Console.WriteLine(JsonSerializer.Serialize(new { identity, revision, implementation, receipt.BodyHash, receipt.Nodes },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    public static void Run(string store, long revision, string objectId, string fieldId)
    {
        var (identity, value) = ReadExact(store, revision, (_, scope, journal, descriptors,_,_,_,_,_,_,_,_,_,_) =>
        {
            var target = new RevisionTarget(objectId, fieldId);
            if (!descriptors.TryGetValue(target, out var selected) || selected.Type != "int")
                throw new InvalidOperationException("Existing integer overlay field required");
            return (scope, journal.Get(target).Value.Clone());
        });

        // The snapshot is detached and immutable with respect to subsequent saves.
        // Keep artifacts in a new host-managed output directory, never in the overlay.
        var output = Directory.CreateTempSubdirectory("confectory-overlay-build-");
        using var project = Project.Open(output.FullName);
        project.AddField("Value", FieldType.Int64, value, project.Revision);
        project.CreateInstance("Selected", project.Revision);
        project.SaveFunction(FunctionId, Source, project.Revision);
        var compilation = project.Compile(FunctionId, project.Revision);
        if (!compilation.Success || compilation.Artifact is null)
            throw new InvalidOperationException("Explicit overlay fixture compile failed: " + compilation.Diagnostics);
        var execution = project.Execute(FunctionId, compilation.Artifact.Id, "Selected", 0);
        var receipt = new { identity, revision, objectId, fieldId, value, result = execution.Value,
            artifact = execution.ArtifactId, output = output.FullName, counters = project.Counters };
        string json = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        File.WriteAllText(Path.Combine(output.FullName, "overlay-build-receipt.json"), json);
        Console.WriteLine(json);
    }
}
