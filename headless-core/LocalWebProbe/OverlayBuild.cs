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
        Func<TargetProjectBaseline, string, RevisionJournal, IReadOnlyDictionary<RevisionTarget, TargetProjectField>, BlueprintScopeIndex, SchemaParentCatalog?, KindAuthoring?, ContractAuthoring?, FunctionCreation?, ObjectCreationSpec?, T> read,string? snapshotApproval=null,Action<TargetJournalDirectory,TargetProjectBaseline,string>? readResources=null)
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
            var blueprints=new BlueprintScopeIndex(baseline,descriptors.Keys,functions);
            var targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            var semantic=SemanticDeclarationCreation.Admit(baseline.Reconstruction,creation,functions);
            var viewSettings=NativeViewSettings.Admit(baseline.Reconstruction);
            semantic?.AttachViews(viewSettings);
            var projectConfig=ProjectConfiguration.Admit(baseline.Reconstruction);
            var typedData=baseline.TypedData();
            var kinds=KindAuthoring.Admit(baseline,creation,typedData);
            var contracts=ContractAuthoring.Admit(baseline,creation,typedData,semantic);
            if(contracts is not null)functions?.AttachNominalTypes(contracts.FunctionType);
            var reservations=new DeclarationReservations(creation,functions,semantic,kinds,contracts,blueprints,viewSettings);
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
            var journal = new RevisionJournal(file, false, scope,
                descriptors.ToDictionary(pair => pair.Key, pair => new RevisionValue(1, pair.Value.Value)),
                (target, data) => projectConfig is not null&&(projectConfig.IsTarget(target)||projectConfig.IsImport(target))?projectConfig.Valid(target,data):viewSettings.Target(target)?viewSettings.Valid(target,data):blueprints.IsReorderValue(target)?blueprints.ValidReorderValue(target,data):functions?.IsEditValue(target)==true?functions.ValidEdit(target,data):contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?contracts.ValidEdit(target,data):
                    kinds?.IsMemberTarget(target)==true?kinds.ValidEdit(target,data):
                    target.FieldId==SchemaParentCatalog.Field?schemaParents?.Valid(target,data)==true:
                    SchemaParentCatalog.IsValue(target)?schemaParents?.ValidValue(target,data)==true:
                    typedData?.Find(target) is not null?typedData.Valid(target,data):
                    semantic is not null&&SemanticDeclarationCreation.IsMetadata(target)?(semantic.ValidMetadata(target,data)||semantic.JournalGroupShape(target,data)):
                    creation?.JournalSpecialValue(target,data)==true || (descriptors.TryGetValue(target, out var field) ? field.Writable &&
                    TargetProjectBaseline.AdmissibleEdit(field,data,baseline.Reconstruction?.NominalTypes(),target,baseline.ReferenceFields()) &&
                    (!schemaAdds.TryGetValue(target, out var schema) || schema.Valid(data)) : dynamicSchemas.Valid(target, data) || creation?.ValidField(target,data) == true || blueprints.Valid(target,data)==true || functions?.ValidBody(target,data)==true || targetBodies?.Valid(target,data)==true || semantic?.ValidField(target,data)==true),
                () => { directory.VerifyJournal(file); verify(); }, recoverIncompleteTail: false, validateCommit: (commit, state) => (baseline.Reconstruction?.RigAssets()?.ValidateCommit(commit,state)??true) && (projectConfig?.ValidateCommit(commit,state)??!commit.Changes.Any(change=>change.Target.FieldId is ProjectConfiguration.Field or ProjectConfiguration.ImportField)) && viewSettings.ValidateCommit(commit,state,creation) && SchemaAddTarget.ValidateCommit(commit, state, schemaAdds) && dynamicSchemas.ValidateCommit(commit, state) && reservations.ValidateCommit(commit,state) && (schemaParents?.ValidateCommit(commit)??!commit.Changes.Any(change=>change.Target.FieldId==SchemaParentCatalog.Field)) && (targetBodies?.ValidateCommit(commit,state) ?? true) && blueprints.ValidateCommit(commit,state) && (typedData?.ValidateCommit(commit,state)??true) && (creation?.Lifetime?.Valid(commit.Changes,creation)??true), createTarget: (target,value) => projectConfig?.Valid(target,value)==true||viewSettings.CanInitialize(target,value)||blueprints.CanReorder(target)&&blueprints.ValidReorderValue(target,value)||contracts?.CanInitialize(target,value)==true || kinds?.CanInitialize(target,value)==true || schemaParents?.CanInitializeValue(target,value)==true || dynamicSchemas.Valid(target,value) || creation?.CanInitialize(target,value) == true || blueprints.Valid(target,value)==true || functions?.CanInitialize(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.CanInitialize(target,value)==true||semantic?.JournalGroupShape(target,value)==true, onApplied: commit=>{projectConfig?.ObserveApplied(commit);viewSettings.ObserveApplied(commit,creation);kinds?.ObserveApplied(commit);contracts?.ObserveApplied(commit);creation?.ObserveApplied(commit);contracts?.ObserveSchemaGrowth(commit);functions?.ObserveApplied(commit);contracts?.ObserveFunction(commit,functions);blueprints.ObserveApplied(commit);semantic?.ObserveApplied(commit);typedData?.ObserveApplied(commit);schemaParents?.ObserveApplied(commit);},allowGroupedTouch:(commit,target)=>typedData?.AllowGroupedTouch(commit,target)==true||blueprints.AllowsEnumTouch(commit,target));
            if (journal.Revision != revision)
                throw new InvalidOperationException("Exact current confirmed overlay revision required");
            VerifySnapshot();readResources?.Invoke(directory,baseline,scope);return read(baseline, scope, journal, descriptors,blueprints,schemaParents,kinds,contracts,functions,creation);
        }
    }

    internal static string SnapshotDigest(byte[] baseline,FileStream journal)
    {
        long position=journal.Position;
        try
        {
            journal.Position=0;
            return JsonData.Digest(new {baseline=JsonData.HashBytes(baseline),journal=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(journal))});
        }
        finally{journal.Position=position;}
    }

    sealed record AuthoredChange(AuthoredSourceTarget Source, string Text,BlueprintInsertion.SourceRecord? Inserted=null,bool CreatedFunction=false,bool AddedTargetBody=false);

    static AuthoredChange[] AuthoredChanges(TargetProjectBaseline baseline, RevisionJournal journal,BlueprintScopeIndex blueprints,FunctionCreation? functions)
    {
        return (baseline.Reconstruction?.AuthoredTargets() ?? []).Select(source =>
            new AuthoredChange(source, journal.Get(source.Target).Value.GetString()!))
            .Where(change => change.Source.Text != change.Text)
            .Concat(InsertedChanges()).Concat(FunctionChanges()).Concat(TargetBodyChanges())
            .OrderBy(change => change.Source.Target.ObjectId, StringComparer.Ordinal)
            .ThenBy(change => change.Source.Target.FieldId, StringComparer.Ordinal).ToArray();
        IEnumerable<AuthoredChange> TargetBodyChanges()
        {
            var targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            if(targetBodies is null)yield break;
            foreach(var addition in targetBodies.Created(journal))
                yield return new(new(addition.Slot.Target,addition.Slot.BodyPath,null,""),addition.Text,AddedTargetBody:true);
        }
        IEnumerable<AuthoredChange> FunctionChanges()
        {
            if(functions is null)yield break;
            foreach(var function in functions.Created(journal))
                yield return new(new(functions.SourceTarget(function.Name,function.Definition.Blueprint),
                    function.Definition.Blueprint?functions.NodePath(function.Name):functions.BodyPath(function.Name),
                    function.Definition.Blueprint?CreatedBlueprint.Node:null,""),function.Text,CreatedFunction:true);
        }
        IEnumerable<AuthoredChange> InsertedChanges()
        {
            foreach(var slot in blueprints.Active(journal))
                foreach(var record in slot.Records)
                    yield return new(new(record.Target,record.Path,record.Key,""),slot.KindConstant?.Body??journal.Get(record.Target).Value.GetString()!,record);
            foreach(var record in blueprints.CopyRecords())
                yield return new(new(record.Target,record.Path,record.Key,""),journal.Get(record.Target).Value.GetString()!,record);
        }
    }

    static string ConfirmedStateDigest(RevisionJournal journal, IEnumerable<RevisionTarget> targets) =>
        JsonData.Digest(targets.OrderBy(target => target.ObjectId, StringComparer.Ordinal)
            .ThenBy(target => target.FieldId, StringComparer.Ordinal)
            .Select(target => new { target, saved = journal.Get(target) }).ToArray());

    static string? AuthoredDigest(string identity, long revision, string state, AuthoredChange[] changes,bool calls) =>
        changes.Length == 0&&!calls ? null : JsonData.Digest(new
        {
            format = "confirmed-authored-v1", identity, revision, state,
            changes = changes.Select(change => new { change.Source.Target, change.Text }).ToArray()
        });

    // Dedicated immutable Home snapshot gate for the explicit closed
    // data-only catalog profile. The old authored inspection command
    // retains its original contract and never silently falls back.
    public static void InspectClosedHome(string store,long revision,string approval,string snapshotApproval)
    {
        var receipt=ReadExact(store,revision,(baseline,scope,journal,descriptors,blueprints,schemaParents,kinds,contracts,functions,creation)=>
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
        var (identity, changes, digest, declarations, specializations, executionEnums,projectConfiguration) = ReadExact(store, revision, (baseline, scope, journal, descriptors,blueprints,schemaParents,kinds,contracts,functions,creation) =>
        {
            if (baseline.Reconstruction?.Selection is not { Authored: true } || baseline.Reconstruction.Approval != approval)
                throw new InvalidOperationException("Exact authored project approval required");
            var changed = AuthoredChanges(baseline, journal,blueprints,functions);
            var declarations=functions?.Created(journal).Select(function=>new {
                id=functions.ContractTarget(function.Name).ObjectId,implementation=functions.BodyTarget(function.Name).ObjectId,
                signature=function.Definition.Signature.Format(),caller=function.Unbound?null:functions.Anchor,
                sourceKind=function.Definition.Blueprint?"blueprint":"csharp",
                import=function.Unbound?null:journal.Get(functions.ImportTarget(function.Name)).Value.GetString()
            }).ToArray()??[];
            var specializations=TargetBodySpec.Admit(baseline.Reconstruction,functions)?.Created(journal).Select(addition=>new{
                implementation=addition.Slot.Target.ObjectId,target=addition.Slot.Variant,path=addition.Slot.BodyPath}).ToArray()??[];
            var configuration=ProjectConfiguration.Admit(baseline.Reconstruction);configuration?.RestoreImported(journal);
            var choice=configuration?.Current(journal);
            var selected=choice?.Pack is { } pack?configuration?.Find(pack):null;
            object? config=choice is null?null:new{choice.Pack,choice.Mode,choice.Targets,entry=configuration!.Entry(choice),packVersion=selected?.Version,source=configuration.Imported?.Summary()};
            return (scope, changed, AuthoredDigest(scope, revision, ConfirmedStateDigest(journal, journal.Targets()), changed,(blueprints.Active(journal).Any(slot=>slot.IsCall)||blueprints.HasEnumEdits)),declarations,specializations,blueprints.Scopes.SelectMany(scope=>scope.Routes?.ConfirmedEnums()??[]).ToArray(),config);
        },snapshotApproval);
        Console.WriteLine(JsonSerializer.Serialize(new { identity, revision,
            sourceApproval = digest,functionDeclarations=declarations,targetBodies=specializations,executionEnums,projectConfiguration,
            changes = changes.Select(change => new { change.Source.Target, change.Text }) },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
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
                !project.Elements.Remove(id[prefix.Length..],out var locator)||(nativeGroup?locator.Kind is not ("object" or "schema" or "function" or "implementation"):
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
        byte[] original=files[path];
        string Q(string value)=>JsonSerializer.Serialize(value);
        var text=new StringBuilder();
        text.AppendLine($"project {project.Namespace} version {Q(project.Version)} {{");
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
        File.WriteAllBytes(path,reconstructed);files[path]=reconstructed;
    }

    public static void Reconstruct(string store, long revision, string? approval = null, bool execute = true, string target = "portable", string? sourceApproval = null,string? snapshotApproval=null,ContextInvocation? context=null,bool interactiveStage=false,string? packageDirectory=null,long? resourceRevision=null,LegacyResourceSnapshot.Request? legacyResources=null,string? runtimeDirectory=null,ManagedResourceLedger.ExportCopy? approvedResources=null,bool interactiveFrame=false,ApprovedPackBuildCache.Request? packCache=null,bool developmentFunctions=false)
    {
        if((packCache is not null||developmentFunctions)&&(snapshotApproval is null||context is not null||interactiveStage||interactiveFrame||packageDirectory is not null||runtimeDirectory is not null||approvedResources is not null))
            throw new InvalidDataException("Explicit approved ordinary native Build cache required");
        if(interactiveFrame&&(snapshotApproval is null||!execute||interactiveStage||context is not null||
            target!=(OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":"")))
            throw new InvalidDataException("Explicit approved native desktop frame snapshot required");
        var frameEnvironment=interactiveFrame?OwnedFrameControl.TakeLaunchEnvironment():null;
        ManagedResourceLedger.ExportCopy? resourceCopy=null;
        string? exportDirectory=packageDirectory??runtimeDirectory;
        if(exportDirectory is not null){
            if(execute||resourceRevision is null||context is not null||interactiveStage||packageDirectory is not null&&runtimeDirectory is not null||
                legacyResources is not null&&(packageDirectory is null||resourceRevision!=0))throw new InvalidOperationException("Explicit non-executing export required");
            LocalEditorPackage.RequireFresh(exportDirectory,store);
        }
        bool attachedPictures=approvedResources is not null&&exportDirectory is null;
        if(attachedPictures&&(snapshotApproval is null||resourceRevision!=approvedResources!.Revision||context is not null||interactiveStage))
            throw new InvalidDataException("Exact approved native picture snapshot required");
        var (identity, inputs, values, graphs, count, authoredChanges, additions, creationSpec, createdObjects, importedAdditions, importedDeleted, functionSpec, createdFunctions, targetSpec, specializedBodies, semanticSpec, semanticDeclarations,semanticEdits,semanticDeleted,nativeDeleted,typedEdits,schemaParentEdits,optionalValues,kindDeclarations,contractDeclarations,contractAttachments,contractOverrides,viewEdits,projectConfiguration,configChoice,pictureRefs) = ReadExact(store, revision, (baseline, scope, journal, descriptors,blueprints,schemaParents,kinds,contracts,functions,creation) =>
        {
            var captured = baseline.Reconstruction ?? throw new InvalidOperationException("Approved reconstruction baseline required");
            if (captured.Selection is null ? approval is not null : approval is null || approval != captured.Approval)
                throw new InvalidOperationException("Exact host input approval required");
            var authored = AuthoredChanges(baseline, journal,blueprints,functions);
            if (AuthoredDigest(scope, revision, ConfirmedStateDigest(journal, journal.Targets()), authored,(blueprints.Active(journal).Any(slot=>slot.IsCall)||blueprints.HasEnumEdits)) != sourceApproval)
                throw new InvalidOperationException("Exact confirmed authored source approval required");
            var projectConfiguration=ProjectConfiguration.Admit(captured);projectConfiguration?.RestoreImported(journal);
            var configChoice=projectConfiguration?.Current(journal);
            if (!(configChoice?.Targets??captured.ApprovedTargets()).Contains(target, StringComparer.Ordinal))
                throw new InvalidOperationException("Target is not in the approved project mapping");
            if (target == "linux" && !OperatingSystem.IsLinux())
                throw new PlatformNotSupportedException("Existing Linux launcher target requires a Linux host");
            var confirmedGraphs=blueprints.Scopes.Select(scope=>
            {
                if(scope.Path is not { } path||scope.Observed is not { } observed)
                    throw new InvalidDataException("Missing reconstruction graph");
                byte[] bytes=scope.Created?LegacyRead.Encode(journal.Get(scope.ViewTarget).Value.GetString()!,false):
                    captured.Files.TryGetValue(path,out var original)?original:throw new InvalidDataException("Graph input missing");
                if(!observed.GraphBytes.AsSpan().SequenceEqual(bytes))
                    throw new InvalidDataException("Reconstruction graph is not bound to the approved source");
                var graph=scope.View(journal);
                string implementation=observed.ImplementationWithCalls(graph);
                return (Path:path,Graph:graph,Implementation:scope.Id,Before:observed.ImplementationSource,After:implementation,Rebinds:scope.Routes?.Rebindings(journal)??[],PropertyContracts:observed.NativePropertyContracts);
            }).ToArray();
            int importedCount=blueprints.Scopes.Count(scope=>!scope.Created);
            if(captured.Selection is null&&importedCount!=1||
               captured.Selection is { } selection&&((selection.Implementation is null)!=(importedCount==0)))
                throw new InvalidDataException("Unexpected reconstruction graph");
            var deleted = creation?.ImportedDeleted(journal) ?? [];
            var semantic=SemanticDeclarationCreation.Admit(captured,creation,functions);
            var nativeDeleted=semantic?.NativeDeleted(journal)??[];
            var deletedIds=deleted.Concat(nativeDeleted).ToHashSet(StringComparer.Ordinal);
            var edits = descriptors.Where(pair => !deletedIds.Contains(pair.Key.ObjectId) && pair.Value.Writable && !SemanticDeclarationCreation.IsMetadata(pair.Key) && pair.Key.FieldId!=SchemaParentCatalog.Field && pair.Value.Type is not (TypedDataCatalog.Type or OverlayCompound.Type or AuthoredSourceTarget.Type or SchemaAddTarget.Type or SchemaAddTarget.CreateType or ObjectCreationSpec.Type))
                .Select(pair => (pair.Key, Before: pair.Value.Value, After: journal.Get(pair.Key).Value.Clone(), pair.Value.EnumId,pair.Value.ReferenceSchema,pair.Value.ReferenceKind,pair.Value.Type))
                .Where(pair => !JsonElement.DeepEquals(pair.Before, pair.After))
                .Select(pair=>(pair.Key,Before:WideNumeric.ForBuild(pair.Type,pair.Before),After:WideNumeric.ForBuild(pair.Type,pair.After),
                    pair.EnumId,pair.ReferenceSchema,pair.ReferenceKind,pair.Type)).ToArray();
            var schemaParentEdits=descriptors.Where(pair=>pair.Key.FieldId==SchemaParentCatalog.Field)
                .Select(pair=>(pair.Key,Before:pair.Value.Value,After:journal.Get(pair.Key).Value.Clone()))
                .Where(pair=>!JsonElement.DeepEquals(pair.Before,pair.After))
                .Select(pair=>(pair.Key.ObjectId,Parent:pair.After.GetString()!,Fields:schemaParents!.Fields(pair.Key.ObjectId))).ToArray();
            var typed=baseline.TypedData();
            var typedEdits=descriptors.Where(pair=>!nativeDeleted.Contains(pair.Key.ObjectId,StringComparer.Ordinal)&&pair.Value.Type==TypedDataCatalog.Type&&pair.Value.Writable&&typed?.IsPath(pair.Key)!=true)
                .Select(pair=>(pair.Key,Before:pair.Value.Value,After:(typed?.Project(pair.Key,journal)??journal.Get(pair.Key)).Value.Clone()))
                .Where(pair=>!JsonElement.DeepEquals(pair.Before,pair.After)).ToArray();
            JsonElement? fixtureCount = captured.Selection is null ? journal.Get(new(ReconstructionInputs.ObjectId, "Count")).Value.Clone() : null;
            var schemas = captured.Selection is { DynamicFields: true } ? new DynamicSchemaTargets(baseline, descriptors).Additions(journal).ToArray() : captured.SchemaAddTargets().Select(target => (Target: target, Value: journal.Get(target.Target).Value.Clone()))
                .Where(item => item.Value.ValueKind != JsonValueKind.Null).ToArray();
            var objects = creation is null ? [] : creation.Created(journal).Select(name => (Name:name, Present:creation.Present(journal,name), Definition:creation.ConfirmedDefinition(journal,name),
                Values:creation.Present(journal,name)?creation.ObjectFields(journal,name).ToDictionary(field=>field.Name,field=>field.Value.Clone(),StringComparer.Ordinal):new Dictionary<string,JsonElement>(StringComparer.Ordinal))).ToArray();
            var targetBodies=TargetBodySpec.Admit(captured,functions);
            return (scope, captured, edits, confirmedGraphs, fixtureCount, authored, schemas, creation, objects,
                creation?.ImportedAdditions(journal).Where(row=>!deletedIds.Contains(row.Schema)).ToArray() ?? [], deleted, functions, functions?.Created(journal).ToArray()??[],
                targetBodies,targetBodies?.Created(journal).ToArray()??[],semantic,semantic?.Created(journal).Where(item=>!semantic.Absent(semantic.DeclarationId(item),journal)).ToArray()??[],semantic?.Edits(journal)??[],semantic?.DeletedExisting(journal)??[],nativeDeleted,typedEdits,schemaParentEdits,schemaParents?.ConfirmedValues()??[],kinds?.Created()??[],contracts?.Created()??[],contracts?.Attachments??new Dictionary<string,string>(),contracts?.Overrides??new Dictionary<RevisionTarget,string>(),NativeViewSettings.Admit(captured).Edits(journal),projectConfiguration,configChoice,captured.RigAssets()?.References(journal)??[]);
        },snapshotApproval,exportDirectory is null&&!attachedPictures?null:(directory,baseline,scope)=>{
            if(!attachedPictures&&(baseline.CreatorHash is not null||baseline.DurableCollaboration))throw new InvalidOperationException("Creator-enrolled export requires a separate explicit authority protocol");
            if(approvedResources is not null)
            {
                if(snapshotApproval is null||runtimeDirectory is null&&!attachedPictures||resourceRevision!=approvedResources.Revision||directory.JournalExists(ManagedResourceLedger.Name))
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
            string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.TrimEndingDirectorySeparator(Path.GetFullPath(store))+"\n"+scope)));
            using var resources=new ManagedResourceLedger(directory,false,key);resourceCopy=resources.Export(resourceRevision!.Value);
        });
        if(attachedPictures&&(pictureRefs.Length==0||resourceCopy is null||resourceCopy.Folders.Length!=0||
            !resourceCopy.Files.Select(file=>file.Item.Id).Order(StringComparer.Ordinal).SequenceEqual(pictureRefs.Select(reference=>reference.Id).Distinct().Order(StringComparer.Ordinal))))
            throw new InvalidDataException("Exact referenced picture copy required");
        if((exportDirectory is not null||attachedPictures)&&pictureRefs.Length!=0&&(resourceCopy is null||!ManagedResourceLedger.VerifyExportPictures(resourceCopy,pictureRefs)))
            throw new InvalidDataException("Export requires exact confirmed managed picture references");
        // Only this explicit command reconstructs files. The original source
        // is never opened. The target comes from exact embedded bytes admitted
        // at import, never from a project-specified DLL or path.
        var tool = inputs.MaterializeTool();
        string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "confectory-reconstruction-" + Guid.NewGuid().ToString("N")));
        string manifest = Path.GetFullPath(Path.Combine(root, inputs.Selection?.Project ?? ReconstructionInputs.ProjectFile));
        string Destination(string relative) => Path.GetFullPath(Path.Combine(root, relative));
        var files = inputs.Files.ToDictionary(pair => Destination(pair.Key), pair => pair.Value,
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var pair in tool) files.Add(Destination(pair.Key), pair.Value);
        using (var workspace = TargetJournalDirectory.Open(root, create: true))
        {
            foreach (var (path, bytes) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var stream = new FileStream(path, FileMode.CreateNew);
                stream.Write(bytes);
            }
            byte[] ReadCaptured(string path) => files.TryGetValue(path, out var bytes)
                ? bytes : throw new IOException("Unapproved reconstruction input");
            bool dataLifetime=inputs.Selection?.ObjectSchema==ObjectCreationSpec.DataScope;
            if(importedDeleted.Length!=0&&!dataLifetime)RemoveImportedObjects(manifest,files,importedDeleted);
            if(semanticDeleted.Length!=0)RemoveImportedObjects(manifest,files,semanticDeleted,semantic:true);
            if(nativeDeleted.Length!=0)RemoveImportedObjects(manifest,files,nativeDeleted,nativeGroup:true);
            foreach (var edit in values)
            {
                var read = new LegacyRead(manifest, rawReader: ReadCaptured);
                if(RigAssetCatalog.IsType(edit.Type)){RigAssetCatalog.Materialize(read,edit.Key,edit.Type,edit.After,files);continue;}
                var (objectPath, objectBytes) = edit.ReferenceSchema is null?
                    LegacyScalarEdit.Prepare(read, edit.Key.ObjectId, edit.Key.FieldId, edit.After,edit.EnumId):
                    LegacyDirectDataEdit.Prepare(read,edit.Key.ObjectId,edit.Key.FieldId,edit.After,edit.ReferenceKind=="function");
                var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [objectPath] = objectBytes };
                var candidate = new LegacyRead(manifest, changes, ReadCaptured);
                if(edit.ReferenceSchema is null)LegacyScalarEdit.VerifyEdits(candidate, changes,edit.EnumId);
                else LegacyDirectDataEdit.Verify(read,candidate,edit.Key.ObjectId,edit.Key.FieldId,edit.After,objectPath,objectBytes,edit.ReferenceKind=="function");
                File.WriteAllBytes(objectPath, objectBytes);
                files[objectPath] = objectBytes;
            }
            // Reuse the same exact schema/data validators, applying the
            // new definition once and each confirmed consumer value once.
            foreach (var item in additions)
            {
                var addition = SchemaAddTarget.Read(item.Value);
                AddField(item.Target.Schema,addition.Name,addition.Type,new Dictionary<string,JsonElement>{{item.Target.Owner,addition.Value}});
            }
            foreach(var item in importedAdditions)
                AddField(item.Schema,item.Name,item.Type,item.Values);
            void AddField(string schema,string name,string type,IReadOnlyDictionary<string,JsonElement> consumerValues)
            {
                var read = new LegacyRead(manifest, rawReader: ReadCaptured);
                var (schemaPath, schemaBytes) = DirectSchemaSave.Prepare(read, schema, name, type);
                var candidate = new LegacyRead(manifest, new Dictionary<string, byte[]> { [schemaPath] = schemaBytes }, ReadCaptured, candidateKind: "schema");
                DirectSchemaSave.Verify(read, candidate, schema, name, type, schemaPath, schemaBytes);
                File.WriteAllBytes(schemaPath, schemaBytes);
                files[schemaPath] = schemaBytes;
                foreach(var (owner,transport) in consumerValues)
                {
                    var value=WideNumeric.ForBuild(type,transport);
                    read = new LegacyRead(manifest, rawReader: ReadCaptured);
                    var (objectPath, objectBytes) = LegacyDirectDataEdit.Prepare(read, owner, name, value);
                    candidate = new LegacyRead(manifest, new Dictionary<string, byte[]> { [objectPath] = objectBytes }, ReadCaptured);
                    LegacyDirectDataEdit.Verify(read, candidate, owner, name, value, objectPath, objectBytes);
                    File.WriteAllBytes(objectPath, objectBytes);
                    files[objectPath] = objectBytes;
                }
            }
            KindAuthoring.Materialize(manifest,files,kindDeclarations);
            ContractAuthoring.Materialize(manifest,files,contractDeclarations);
            foreach (var item in createdObjects)
                creationSpec!.Materialize(manifest,item.Name,item.Definition,item.Values,files,item.Present);
            ContractAuthoring.MaterializeAttachments(manifest,files,contractAttachments,contractOverrides);
            // Typed values may reference a previously confirmed dynamic
            // object. Its exact registration and data must exist before
            // native candidate validation of the referring value.
            foreach(var edit in typedEdits)
            {
                bool isDefault=edit.Key.FieldId.StartsWith(TypedDataCatalog.DefaultPrefix,StringComparison.Ordinal);
                string field=edit.Key.FieldId[(isDefault?TypedDataCatalog.DefaultPrefix.Length:TypedDataCatalog.Prefix.Length)..];
                var read=new LegacyRead(manifest,rawReader:ReadCaptured);
                var native=TypedDataCatalog.Native(edit.After);
                var (objectPath,objectBytes)=isDefault?LegacyTypedDataEdit.PrepareDefault(read,edit.Key.ObjectId,field,native):
                    LegacyTypedDataEdit.Prepare(read,edit.Key.ObjectId,field,native);
                var candidate=new LegacyRead(manifest,new Dictionary<string,byte[]>{{objectPath,objectBytes}},ReadCaptured,candidateKind:isDefault?"schema":"object");
                if(isDefault)LegacyTypedDataEdit.VerifyDefault(read,candidate,edit.Key.ObjectId,field,native,objectPath,objectBytes);
                else LegacyTypedDataEdit.Verify(read,candidate,edit.Key.ObjectId,field,native,objectPath,objectBytes);
                File.WriteAllBytes(objectPath,objectBytes);files[objectPath]=objectBytes;
            }
            // In the closed reference lifetime scope, validate retargeting
            // against the captured old registry while the old target still
            // exists. Only retire it after all confirmed data is reconstructed.
            if(importedDeleted.Length!=0&&dataLifetime)RemoveImportedObjects(manifest,files,importedDeleted);
            functionSpec?.Materialize(root,manifest,createdFunctions,files);
            semanticSpec?.Materialize(manifest,files,semanticDeclarations);
            SemanticDeclarationCreation.ApplyMetadata(manifest,files,semanticEdits);
            NativeViewSettings.Materialize(manifest,files,viewEdits);
            SemanticDeclarationCreation.ApplyMetadata(manifest,files,schemaParentEdits.Select(edit=>
                new SemanticDeclarationCreation.MetadataEdit(edit.ObjectId,SemanticDeclarationCreation.Parent,edit.Parent)).ToArray());
            foreach(var value in optionalValues)
            {
                var read=new LegacyRead(manifest,rawReader:ReadCaptured);
                var (objectPath,objectBytes)=LegacyTypedDataEdit.Prepare(read,value.Owner,value.Field,value.Value);
                var candidate=new LegacyRead(manifest,new Dictionary<string,byte[]>{{objectPath,objectBytes}},ReadCaptured);
                LegacyTypedDataEdit.Verify(read,candidate,value.Owner,value.Field,value.Value,objectPath,objectBytes);
                File.WriteAllBytes(objectPath,objectBytes);files[objectPath]=objectBytes;
            }
            targetSpec?.Materialize(root,specializedBodies,files);
            foreach (var edit in authoredChanges)
            {
                if(edit.CreatedFunction||edit.AddedTargetBody)continue;
                string path = Destination(edit.Source.Path);
                byte[] bytes;
                if(edit.Inserted is { } inserted)
                {
                    bytes=inserted.Record(edit.Text);
                    if(files.ContainsKey(path))throw new InvalidDataException("Inserted source path collision");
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
                var authoredTarget=inputs.AuthoredTargets().Single(x=>x.Target==new RevisionTarget(confirmed.Implementation,"node:"+rebind.Node));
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
                var read=new LegacyRead(manifest,rawReader:ReadCaptured);
                var registry=read.Registry??throw new InvalidDataException("Call build registry missing");
                foreach(var confirmed in graphs.Where(graph=>graph.Before!=graph.After))
                {
                    var implementation=registry.Get(confirmed.Implementation,"implementation");
                    if(PackPaths.Namespace(implementation.Id)!=registry.Project.Namespace||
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

            if(configChoice is not null)projectConfiguration!.Materialize(manifest,files,configChoice);
            void VerifyFiles()
            {
                workspace.VerifyDirectory();
                foreach (var (path, bytes) in files)
                    if (!string.Equals(PackPaths.Resolve(path), path, OperatingSystem.IsWindows() ?
                        StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                        new FileInfo(path).LinkTarget is not null || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                        throw new IOException("Reconstructed source changed");
            }
            VerifyFiles();
            var snapshot = new LegacyRead(manifest, rawReader: ReadCaptured);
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
            foreach(var declaration in semanticDeclarations)
            {
                var actual=snapshot.Registry!.Get(semanticSpec!.DeclarationId(declaration),declaration.Kind);
                var folder=semanticEdits.SingleOrDefault(edit=>edit.Id==actual.Id&&edit.Field==SemanticDeclarationCreation.Folder);
                if(actual.Description!=declaration.Description||actual.Parent!=declaration.Parent||
                    actual.Values.Count!=(declaration.Group is null?0:1)+(folder is null?0:1)||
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
            RegistryValidation.Validate(snapshot.Registry!, target);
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
                var action=NativeContextAction.Confirm(snapshot.Registry!,context,target);
                var arguments=action.ResolveArguments(snapshot.Registry!,context);
                using var contextWorkspace=new LegacyWorkspace(manifest,Path.Combine(store,"context-work-"+Guid.NewGuid().ToString("N")));
                var compiled=contextWorkspace.CompileTyped(action.Function,action.Provider,target);
                if(!compiled.Success||compiled.Artifact is null)throw new InvalidOperationException(compiled.Diagnostics);
                var original=Console.Out;using var capturedOutput=new StringWriter();
                TypedLegacyResult result;
                try{Console.SetOut(capturedOutput);result=contextWorkspace.RunTyped(compiled.Artifact.Id,arguments);}
                finally{Console.SetOut(original);}
                VerifyFiles();
                Console.WriteLine(JsonSerializer.Serialize(new {identity,revision,approval=inputs.Approval,sourceApproval,target,
                    executed=true,context=JsonData.Digest(context),contextResult=result.Value,stdout=capturedOutput.ToString(),output=root},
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
            using var cache=packCache is null?null:new ApprovedPackBuildCache(packCache);
            string compileManifest=cache?.Prepare(manifest,snapshot.Registry!,files)??manifest;
            Builder.DevelopmentFunctions? profile=developmentFunctions
                ?new(cache is null?null:(implementation,body,path)=>cache.PrepareFunctionBody(manifest,implementation,body,path,files))
                :null;
            var report = new Builder(compileManifest,target,cache?.Artifacts,cache?.Artifacts,profile).Build("");
            string? buildCacheDigest=cache?.Verify();
            VerifyFiles();
            if(runtimeDirectory is not null)
            {
                LocalRuntimePackage.Write(runtimeDirectory,root,report,revision,target,resourceCopy??throw new InvalidDataException("Exact resource snapshot required"),inputs.Approval,sourceApproval);
                return;
            }
            if(attachedPictures)LocalRuntimePackage.Attach(root,report,resourceCopy!);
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
                else if(interactiveFrame)stdout=RunOwnedFrame(command,frameEnvironment!);
                else
                {
                    var run = Processes.Run(command);
                    if (run.ExitCode != 0) throw new InvalidOperationException("Reconstructed project execution failed");
                    stdout = run.Stdout;
                }
                VerifyFiles();
            }
            if(cache is not null&&cache.Verify()!=buildCacheDigest)throw new IOException("Approved pack cache changed after Build");
            var receipt = new { identity, revision, count, approval = inputs.Approval, sourceApproval, target, executed = execute, stdout, output = root,buildCacheDigest,
                report = report.DeepClone(), reconstructedSourceRevision = snapshot.Snapshot.Revision, resourceRevision=attachedPictures?resourceCopy!.Revision:(long?)null,resourceDigest=attachedPictures?JsonData.Digest(resourceCopy):null };
            string json = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            File.WriteAllText(Path.Combine(root, "reconstruction-receipt.json"), json);
            Console.WriteLine(json);
        }
    }

    static string RunOwnedFrame(string[] command,IReadOnlyDictionary<string,string> environment)
    {
        var start=new System.Diagnostics.ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        foreach(string arg in command.Skip(1))start.ArgumentList.Add(arg);
        OwnedFrameControl.RemoveAmbient(start);foreach(var pair in environment)start.Environment[pair.Key]=pair.Value;
        using var runtime=System.Diagnostics.Process.Start(start)??throw new IOException("Native desktop process unavailable");
        try
        {
            Console.WriteLine("HOME_FRAME_STARTED "+runtime.Id);Console.Out.Flush();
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
            var output=Drain(runtime.StandardOutput);var error=Drain(runtime.StandardError);
            runtime.WaitForExit();Task.WhenAll(output,error).GetAwaiter().GetResult();
            if(runtime.ExitCode!=0)throw new InvalidOperationException("Native desktop runtime exited unsuccessfully: "+error.Result);
            return output.Result;
        }
        finally{if(!runtime.HasExited){runtime.Kill(entireProcessTree:true);runtime.WaitForExit();}}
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
        var (identity, receipt) = ReadExact(store, revision, (baseline, scope, journal, _,blueprints,_,_,_,functions,_) =>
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
        var (identity, value) = ReadExact(store, revision, (_, scope, journal, descriptors,_,_,_,_,_,_) =>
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
