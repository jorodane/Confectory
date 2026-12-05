using Confectory.Headless.Legacy;
using Confectory.Core;
using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// Disposable, fixed-schema, single-server collaboration proof.
internal sealed class TargetCollaborationProbe : IDisposable
{
    const string SessionHeader = "X-Target-Session";
    const int ProposalSeconds = 25;
    const int SessionSeconds = 40;
    static string Id(int index) => $"Probe.App::Item{index}";
    static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
    static long Now() => Stopwatch.GetTimestamp();
    static long Deadline(int seconds) => Now() + seconds * Stopwatch.Frequency;

    readonly TargetJournalDirectory directory;
    readonly FileStream journalFile;
    readonly RevisionJournal journal;
    readonly bool projectOverlay;
    readonly bool integrated;
    readonly BlueprintScopeIndex blueprints;
    readonly Dictionary<RevisionTarget, SchemaAddTarget> schemaAdds;
    readonly DynamicSchemaTargets dynamicSchemas;
    readonly ObjectCreationSpec? creation;
    readonly FunctionCreation? functions;
    readonly TargetBodySpec? targetBodies;
    readonly DeclarationReservations reservations;
    readonly SemanticDeclarationCreation? semantic;
    readonly SemanticProjectCatalog catalog;
    readonly RigAssetCatalog? rigAssets;
    readonly NominalTypeCatalog? nominal;
    readonly ReferenceFieldCatalog? references;
    readonly TypedDataCatalog? typedData;
    readonly KindAuthoring? kinds;
    readonly ContractAuthoring? contracts;
    readonly SchemaParentCatalog? schemaParents;
    readonly string projectName;
    readonly string? workspaceKey;
    readonly byte[]? homeBaseline;
    readonly Action? homeVerify;
    readonly string? homeApproval;
    readonly ConfirmedJournalCheckpoint? checkpointStore;
    readonly double journalOpenMilliseconds;
    readonly string[] homeTargets=[];
    readonly HomeProjectSettings? homeSettings;
    readonly ProjectConfiguration? projectConfig;
    readonly Dictionary<string, TargetProjectField[]> objectFields;
    readonly Dictionary<RevisionTarget, TargetProjectField> descriptors;
    readonly object gate = new();
    readonly Dictionary<string, Role> roles = new(StringComparer.Ordinal);
    readonly Dictionary<string, Session> sessions = new(StringComparer.Ordinal);
    readonly Dictionary<string, Proposal> proposals = new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget, string> pending = [];
    readonly Dictionary<string,HumanNegotiation> negotiations=new(StringComparer.Ordinal);
    LocalIncidentLedger? incidents;
    bool incidentUncertain,incidentIncomplete;
    long incidentEpoch;
    readonly Dictionary<string,WorkerScalarReview> workerReviews=new(StringComparer.Ordinal);
    readonly ConfirmedPublicProjection? publicProjection;
    readonly object projectionMaintenanceGate=new();
    readonly SemaphoreSlim projectionWake=new(0,1);
    CancellationTokenSource? projectionStop;
    Task? projectionLoop;
    public Dictionary<string,string> Tokens { get; } = new();

    sealed record Role(string Name, HashSet<string> Read, bool Write,bool Full=true,bool Participant=false,bool Scoped=false);
    sealed record Invitation(string Participant,string Label,string Mode,string? Object,long Expires);
    readonly Dictionary<string,Invitation> invitations=new(StringComparer.Ordinal);
    readonly HashSet<string> revoked=new(StringComparer.Ordinal);
    readonly bool enrolled;
    readonly LocalCollaborationLedger? collaboration;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ChatRequest([property:JsonRequired]string Id,[property:JsonRequired]string Text,LocalCollaborationLedger.Attachment? Attachment=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record JoinRequest([property:JsonRequired]string Invitation);

    sealed record CatalogDefinitionNotice(string Kind,string Id,string Field,long Version,JsonElement Value);
    sealed record NominalTypesNotice(string Kind,TypedDataCatalog.TypeChoice[] Choices);
    sealed record SchemaEditNotice(string Kind,string Id,ObjectCreationSpec.SchemaView Schema);
    sealed record ObjectCreatedNotice(string Kind,string Id);
    sealed record CatalogEntryNotice(string Kind,string Id,SemanticProjectCatalog.Entry Entry);
    sealed record CreatedField(string Id,string Field,long Version,string Type,JsonElement Value);
    sealed record FieldsCreatedNotice(string Kind,CreatedField[] Fields);
    sealed record Notice(long Cursor, string Id, object Payload);
    // Session-local incident receipts, not another revision authority.
    sealed record RebuttalReceipt(string Proposal,string Id,string Field,long Version,string Author,string Responder,long ObservedAt);
    sealed class Session(string id, Role role,bool local=false)
    {
        public string Id { get; } = id;
        public Role Role { get; } = role;
        public bool Local {get;}=local;
        public Queue<Notice> Events { get; } = new();
        public Queue<RebuttalReceipt> Rebuttals { get; } = new();
        public Queue<string> ChatPending { get; } = new();
        public HashSet<string> ChatSeen { get; } = new(StringComparer.Ordinal);
        public Queue<string> YogiPending { get; } = new();
        public HashSet<string> YogiSeen { get; } = new(StringComparer.Ordinal);
        public long Cursor, ReplayFloor, LastSeen = Now();
    }
    // Human conflict after a real veto. Only target identity, revision,
    // participant identities and explicit choices; never a proposed value.
    // The previous proposal has already been cancelled. This is not a lock
    // and cannot supply a journal commit or grant new project permissions.
    sealed class HumanNegotiation(Proposal p,Session responder,long observedAt)
    {
        public string Id{get;}=p.Id;
        public RevisionTarget Target{get;}=p.Target;
        public long Version{get;}=p.Version;
        public string OriginAuthor{get;}=p.Author.Role.Name;
        public string OriginResponder{get;}=responder.Role.Name;
        public TargetBasis[] Targets{get;}=p.SaveGroup?.ToArray()??[new(p.Target.ObjectId,p.Target.FieldId,p.Version)];
        public TargetBasis[] Basis{get;}=p.Basis.ToArray();
        public bool Group=>Targets.Length>1;
        public IEnumerable<TargetBasis> AllTargets=>Targets.Concat(Basis);
        public long ObservedAt{get;}=observedAt;
        public Dictionary<string,Session> Members{get;}=new(StringComparer.Ordinal){{p.Author.Role.Name,p.Author},{responder.Role.Name,responder}};
        public Dictionary<string,Session> Invited{get;}=new(StringComparer.Ordinal);
        public Dictionary<string,string> Choices{get;}=new(StringComparer.Ordinal);
        public string State{get;set;}="open";
        public string? Winner{get;set;}
        public long? ConfirmedRevision{get;set;}
        public bool Terminal=>State is "withdrawn" or "stale" or "cancelled" or "committed";
    }
    sealed class Proposal(string id, RevisionTarget target, long version, Session author, IEnumerable<Session> voters, TargetBasis[] basis, TargetBasis[] affected,WorkerScalarReview? workerReview=null,TargetBasis[]? saveGroup=null,long? undoRevision=null,string? negotiationId=null)
    {
        public string Id { get; } = id;
        public RevisionTarget Target { get; } = target;
        public long Version { get; } = version;
        public Session Author { get; } = author;
        public TargetBasis[] Basis { get; } = basis;
        public TargetBasis[] Affected { get; } = affected;
        public WorkerScalarReview? WorkerReview{get;}=workerReview;
        public TargetBasis[]? SaveGroup{get;}=saveGroup;
        public long? UndoRevision{get;}=undoRevision;
        public string? NegotiationId{get;}=negotiationId;
        public HashSet<string> Awaiting { get; } = voters.Select(v=>v.Id).ToHashSet(StringComparer.Ordinal);
        public long Expires { get; } = Deadline(ProposalSeconds);
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReadRequest([property: JsonRequired] string Id,long? SchemaVersion=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TargetBasis([property: JsonRequired] string Id, [property: JsonRequired] string Field, [property: JsonRequired] long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ProposeRequest([property: JsonRequired] string Id, [property: JsonRequired] string Field,
        [property: JsonRequired] long Version, TargetBasis[]? Basis = null,string? WorkerReview=null,TargetBasis[]? SaveGroup=null,long? UndoRevision=null,string? Negotiation=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record VoteRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record NegotiationRequest([property:JsonRequired]string Case,[property:JsonRequired]string Action,
        [property:JsonRequired]string Id,[property:JsonRequired]string Field,[property:JsonRequired]long Version,string? Candidate=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SubmitRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] JsonElement Value,WorkerSubmission[]? Group=null,WorkerSubmission[]? SaveGroup=null);
    internal sealed record WorkerSubmission(string Id,string Field,long Version,JsonElement Value);

    TargetCollaborationProbe(string path, int count, bool create, bool overlay, byte[]? imported,string? expectedHomeApproval=null,string? ownerEnrollment=null,bool restoringResources=false,bool allowCheckpoint=true,string checkpointStatus="absent",bool closedDataOnly=false)
    {
        directory = TargetJournalDirectory.Open(path, create);
        try
        {
            enrolled=ownerEnrollment is not null;
            projectOverlay = overlay;
            TargetProjectBaseline baseline;
            string scope;
            Action? verifyBaseline = null;
            if (overlay)
            {
                (baseline,scope,verifyBaseline) = TargetProjectBaseline.Open(directory,imported,out var baselineBytes);
                if(baseline.CreatorHash!=ownerEnrollment)
                    throw new InvalidDataException("Immutable creator enrollment differs; no retroactive claim");
                if(expectedHomeApproval is not null)
                {
                    // Preserve the old authored-integrated gate by default.
                    // A host may explicitly select the existing stricter
                    // closed data-only admission, never infer it from a
                    // store or relax its literal/opaque-usage proof.
                    if(baseline.Reconstruction?.Selection is not { } selection||
                        (closedDataOnly?selection.Authored||selection.ObjectSchema!=ObjectCreationSpec.DataScope:
                            !selection.Authored||!ObjectCreationSpec.Integrated(selection.ObjectSchema))||
                        baseline.Reconstruction.Approval!=expectedHomeApproval)
                        throw new InvalidDataException("Home requires exact approved integrated baseline");
                    homeBaseline=baselineBytes;homeVerify=verifyBaseline;homeApproval=expectedHomeApproval;
                    checkpointStore=new ConfirmedJournalCheckpoint(path,directory,scope);
                    homeSettings=HomeProjectSettings.Capture(baseline.Reconstruction);
                    homeTargets=homeSettings.Targets.Select(target=>target.Name).ToArray();
                }
            }
            else
            {
                baseline = new("Synthetic project", "", Enumerable.Range(0,count).Select(i =>
                    new TargetProjectObject(Id(i),[
                        new("Count","int",true,JsonSerializer.SerializeToElement(i)),
                        new("Name","string",true,JsonSerializer.SerializeToElement($"Object {i}"))
                    ])).ToArray());
                scope = $"target-synthetic-v1/{count}";
            }
            rigAssets=baseline.Reconstruction?.RigAssets();
            projectConfig=ProjectConfiguration.Admit(baseline.Reconstruction);
            integrated=ObjectCreationSpec.Integrated(baseline.Reconstruction?.Selection?.ObjectSchema);
            projectName = baseline.Name;
            // An opaque namespace for local panel layout only. Distinct
            // private stores of the same baseline must not share a layout.
            workspaceKey=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(path))+"\n"+scope)));
            objectFields = baseline.Objects.ToDictionary(item=>item.Id,item=>item.Fields,StringComparer.Ordinal);
            descriptors = baseline.Objects.SelectMany(item=>item.Fields.Select(field=>(new RevisionTarget(item.Id,field.Name),field)))
                .ToDictionary(pair=>pair.Item1,pair=>pair.field);
            schemaAdds = (baseline.Reconstruction?.SchemaAddTargets() ?? []).ToDictionary(target => target.Target);
            dynamicSchemas = new DynamicSchemaTargets(baseline, descriptors);
            creation = baseline.ObjectCreation();
            functions = FunctionCreation.Admit(baseline.Reconstruction);
            blueprints = new BlueprintScopeIndex(baseline,descriptors.Keys,functions);
            targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            semantic=SemanticDeclarationCreation.Admit(baseline.Reconstruction,creation,functions);
            catalog=SemanticProjectCatalog.Admit(baseline.Reconstruction,baseline.Compound,semantic is not null,baseline.ActiveSchemaParents,baseline.OptionalSchemaInheritance,baseline.WritableOptionalInheritance);
            schemaParents=catalog.SchemaParents;
            nominal=baseline.Reconstruction?.Selection is not null?baseline.Reconstruction.NominalTypes():null;
            references=baseline.ReferenceFields();
            typedData=baseline.TypedData();
            schemaParents?.AttachValidator(typedData);
            kinds=KindAuthoring.Admit(baseline,creation,typedData);
            contracts=ContractAuthoring.Admit(baseline,creation,typedData,semantic);
            if(contracts is not null)functions?.AttachNominalTypes(contracts.FunctionType);
            semantic?.AttachViews(catalog.ViewSettings);
            reservations=new(creation,functions,semantic,kinds,contracts,blueprints,catalog.ViewSettings);
            var ids = objectFields.Keys.ToArray();
            if(semantic is not null)
                foreach(var item in semantic.InitialFields())
                {
                    objectFields[item.Id]=[..objectFields.GetValueOrDefault(item.Id,[]),..item.Fields];
                    foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
                }
            if(schemaParents is not null)
                foreach(var item in schemaParents.InitialFields())
                {
                    objectFields[item.Id]=[..objectFields.GetValueOrDefault(item.Id,[]),item.Field];
                    descriptors.Add(new(item.Id,item.Field.Name),item.Field);
                }
            var initial = descriptors.ToDictionary(pair=>pair.Key,pair=>new RevisionValue(1,pair.Value.Value));
            AddRole("writerA",ids,true,enrolled?"owner":null);
            if(!enrolled)
            {
                AddRole("writerB",ids,true);
                AddRole("reader",ids,false);
                AddRole("limited",overlay ? ids.Skip(1).Take(1).ToArray() : [Id(1)],false);
            }
            foreach(var role in roles.Values.Where(FullRole))
                role.Read.UnionWith(catalog.DefinitionIds);

            publicProjection=ConfirmedPublicProjection.Admit(baseline.Reconstruction,descriptors,directory,scope);
            journalFile = directory.OpenJournal(create);
            try
            {
                var journalWatch=Stopwatch.StartNew();
                var checkpoint=!create&&allowCheckpoint?checkpointStore?.TryLoad():null;
                // Only a previously accepted direct primitive scalar on a
                // real captured object is eligible. Keep full validation
                // for groups, dynamic declarations, Worker provenance,
                // graph/contract edits and all other targets.
                bool FastReceipt(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
                {
                    if(commit.WorkerOrigin is not null||commit.Changes is not [var change]||
                        !initial.ContainsKey(change.Target)||!state.ContainsKey(change.Target)||
                        typedData?.MixedScalar(change.Target)!=true||typedData.Find(change.Target) is not null||typedData.IsPath(change.Target)||typedData.IsGroup(change.Target)||
                        creation?.Lifetime?.Tracks(change.Target)==true||publicProjection?.Tracks(change.Target)==true||
                        dynamicSchemas.IsDynamic(change.Target)||change.Target.FieldId.Length==0||!char.IsAsciiLetter(change.Target.FieldId[0])||
                        !change.Target.FieldId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')||
                        !descriptors.TryGetValue(change.Target,out var field)||!field.Writable||
                        field.Type is not ("int" or "long" or "float" or "double" or "string" or "bool")||
                        field.EnumId is not null||field.ReferenceSchema is not null||schemaAdds.ContainsKey(change.Target)||
                        blueprints.FindScope(change.Target.ObjectId) is not null)
                        return false;
                    // This narrow captured native object/direct identifier
                    // proof excludes all declaration/contract/pack/graph/
                    // view/schema marker fields, typed path and reference
                    // indexes, and public source input observers. Those
                    // observers are no-ops for this scalar. Preserve native
                    // Blueprint preparation/observer order regardless.
                    // Review this proof when adding any stateful observer.
                    return blueprints.ValidateCommit(commit,state);
                }
                try
                {
                journal = new RevisionJournal(journalFile, create, scope, initial,
                    (target,value)=>Valid(target,value)||creation?.JournalSpecialValue(target,value)==true||semantic?.JournalGroupShape(target,value)==true, () =>
                    {
                        directory.VerifyJournal(journalFile);
                        verifyBaseline?.Invoke();
                    }, validateCommit: (commit, state) => (rigAssets?.ValidateCommit(commit,state)??true) && (publicProjection?.ValidateWorkerCommit(commit)??commit.WorkerOrigin?.Projection is null) && (projectConfig?.ValidateCommit(commit,state)??!commit.Changes.Any(change=>change.Target.FieldId is ProjectConfiguration.Field or ProjectConfiguration.ImportField)) && catalog.ViewSettings.ValidateCommit(commit,state,creation) && SchemaAddTarget.ValidateCommit(commit, state, schemaAdds) && dynamicSchemas.ValidateCommit(commit, state) && reservations.ValidateCommit(commit,state) && (schemaParents?.ValidateCommit(commit)??!commit.Changes.Any(change=>change.Target.FieldId==SchemaParentCatalog.Field)) && (targetBodies?.ValidateCommit(commit,state) ?? true) && blueprints.ValidateCommit(commit,state) && (typedData?.ValidateCommit(commit,state)??true) && (creation?.Lifetime?.Valid(commit.Changes,creation)??true),
                    createTarget: (target,value) => projectConfig?.Valid(target,value)==true||catalog.ViewSettings.CanInitialize(target,value)||blueprints.CanReorder(target)&&blueprints.ValidReorderValue(target,value)||contracts?.CanInitialize(target,value)==true || kinds?.CanInitialize(target,value)==true || schemaParents?.CanInitializeValue(target,value)==true || dynamicSchemas.Valid(target,value) || creation?.CanInitialize(target,value) == true || blueprints.Valid(target,value)==true || functions?.CanInitialize(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.CanInitialize(target,value)==true||semantic?.JournalGroupShape(target,value)==true, onApplied: commit=>{projectConfig?.ObserveApplied(commit);catalog.ViewSettings.ObserveApplied(commit,creation);kinds?.ObserveApplied(commit);contracts?.ObserveApplied(commit);creation?.ObserveApplied(commit);contracts?.ObserveSchemaGrowth(commit);functions?.ObserveApplied(commit);contracts?.ObserveFunction(commit,functions);blueprints.ObserveApplied(commit);semantic?.ObserveApplied(commit);typedData?.ObserveApplied(commit);schemaParents?.ObserveApplied(commit);if(publicProjection?.Observe(commit)==true)WakeProjection();}, retainHistory:integrated,allowGroupedTouch:(commit,target)=>typedData?.AllowGroupedTouch(commit,target)==true||blueprints.AllowsEnumTouch(commit,target),
                    checkpoint:checkpoint?.Input,fastCheckpointReceipt:FastReceipt,fastCheckpointApplied:blueprints.ObserveApplied,checkpointStatus:checkpoint?.Status??checkpointStatus);
                }
                finally{if(checkpoint?.Input is { } input)CryptographicOperations.ZeroMemory(input.Key);}
                journalOpenMilliseconds=journalWatch.Elapsed.TotalMilliseconds;
                if(!restoringResources)VerifyPictureReferences();
                PublishImportedPack(false);
                if(contracts is not null){foreach(string id in contracts.Ids())PublishContract(id);
                    foreach(string id in contracts.Ids())
                    {
                        if(contracts.ParentOf(id) is { } parent)catalog.SetParent(id,parent);
                        if(contracts.IncludedBy(id) is {Length:>0} includes)catalog.SetModuleInclusions(id,includes);
                    }
                    _=contracts.DrainLocks();}
                if(kinds is not null)foreach(string id in kinds.Ids())PublishKind(id);
                if (creation is not null)
                {
                    foreach(string id in creation.ImportedDeleted(journal))
                    {
                        foreach(var field in objectFields[id])descriptors.Remove(new(id,field.Name));
                        objectFields.Remove(id);
                    }
                    foreach(var addition in creation.ImportedAdditions(journal))
                    foreach(var (id,value) in addition.Values)
                    {
                        var field=new TargetProjectField(addition.Name,addition.Type,true,value);
                        descriptors.Add(new(id,addition.Name),field);
                        objectFields[id]=[..objectFields[id],field];
                    }
                    foreach (string name in creation.Created(journal).Where(name=>creation.Present(journal,name))) PublishObject(name);
                    if(creation.Pair)
                        foreach(var schema in creation.Schemas(journal))PublishSchema(schema,false);
                }
                foreach(var id in catalog.ViewSettings.Fields().Select(item=>item.Id).Distinct())PublishNativeView(id);
                if(contracts is not null)
                {
                    // Keep these targets virtual at zero until a command is
                    // confirmed; old journal initial-state digests stay valid.
                    foreach(string owner in contracts.CapturedOwners())
                        if(objectFields.ContainsKey(owner))AddContractFields(owner,[new(ContractAuthoring.Attachment,ContractAuthoring.AttachmentType,true,JsonSerializer.SerializeToElement("")),..contracts.OwnerDescriptors(owner,journal)]);
                    foreach(var item in contracts.Attachments)catalog.SetModuleAttachment(item.Key,item.Value);
                }
                if(functions is not null)
                    foreach(var function in functions.Created(journal))PublishFunction(function.Name);
                if(semantic is not null)
                    foreach(var declaration in semantic.Created(journal))PublishSemantic(declaration);
                if(semantic is not null)
                    foreach(var declaration in semantic.Created(journal))
                        if(declaration.Parent is not null)catalog.SetParent(semantic.DeclarationId(declaration),declaration.Parent);
                if(semantic is not null)
                    foreach(var item in semantic.Edits(journal))
                    {
                        var target=new RevisionTarget(item.Id,item.Field);
                        if(item.Field==SemanticDeclarationCreation.Folder)catalog.MoveClassification(item.Id,item.Value);
                        else if(item.Field==SemanticDeclarationCreation.Parent)catalog.SetParent(item.Id,item.Value);
                        else if(SemanticDeclarationCreation.IsRelation(target))
                            catalog.SetRelationship(item.Id,SemanticDeclarationCreation.RelationKind(target),SemanticDeclarationCreation.RelationDestination(target),item.Value=="true");
                    }
                if(schemaParents is not null)
                    foreach(var item in schemaParents.InitialFields())
                        catalog.SetSchemaInheritance(item.Id,schemaParents.Parent(item.Id),schemaParents.Fields(item.Id),journal.Get(new(item.Id,SchemaParentCatalog.Field)).Version);
                foreach(var slot in blueprints.Active(journal))PublishInsertedSource(slot);
                foreach(var record in blueprints.CopyRecords())PublishCopiedSource(record);
                if(targetBodies is not null)
                    foreach(var addition in targetBodies.Created(journal))PublishTargetBody(addition.Slot);
                if(baseline.DurableCollaboration)
                {
                    collaboration=new LocalCollaborationLedger(directory,create,scope);
                    foreach(var member in collaboration.MembersList)
                    {
                        if(member.Revoked){revoked.Add(member.CredentialHash);continue;}
                        InstallMember(member.CredentialHash,member.Id,member.Mode,member.Object);
                    }
                }
                if (create) directory.CompleteInitialization();
            }
            catch { managedResources?.Dispose();collaboration?.Dispose();publicProjection?.Dispose();journalFile.Dispose(); throw; }
        }
        catch { directory.Dispose(); throw; }
    }

    static bool FullRole(Role role)=>role.Full;
    bool CatalogContains(string id)=>objectFields.ContainsKey(id)||catalog.ReadDefinition(id) is not null;
    SemanticProjectCatalog.Entry Describe(Role role,string id)
    {
        if(role.Scoped)return new(id,"object",["inspect"],false,null,"read-only",false,DisplayName:id.Split("::")[^1]);
        var entry=catalog.Describe(id,objectFields.GetValueOrDefault(id,[]),role.Write,
            FullRole(role)&&functions?.Anchor==id,targetBodies?.Slots(id,journal).Any()==true,blueprints.FindScope(id)?.Structural==true,FullRole(role)&&semantic?.Anchor==id);
        string? schema=creation?.SchemaForObject(journal,id)??catalog.DirectSchema(id,role.Read.Contains);
        var document=catalog.Document(id,role.Read.Contains);
        if(document is not null&&journal.Contains(new(document.Function,"$contract"))&&
            FunctionCreation.ParseSignature(document.Function,journal.Get(new(document.Function,"$contract")).Value.GetString()!) is { } current)
            document=document with {Signature=current.Format(),Inputs=current.Args.ToArray(),ReturnType=current.Return};
        string[] extra=FullRole(role)&&role.Write?(new[]{contracts?.Anchor==id?"create-contract":null,kinds?.Anchor==id?"create-kind":null,catalog.ViewSettings.Anchor==id?"create-view":null,
            semantic?.NativeCandidate(id)==true?"inspect-native-group":null}).OfType<string>().ToArray():[];
        if(FullRole(role)&&journal.LatestWorker(id) is { } last)entry=entry with{ResponsibleHelper=last.Origin.Helper,WorkerRevision=last.Revision};
        entry=entry with {Operations=[..entry.Operations,..extra],CanWrite=entry.CanWrite||extra.Any(operation=>operation!="inspect-native-group")||role.Write&&semantic?.NativeRoot(id)==true,Document=document,DisplayName=catalog.ViewSettings.Title(id),ViewTarget=catalog.ViewSettings.Eligible(id)};
        entry=entry with {Folder=catalog.VisibleRelation(id,"editor-folder",role.Read.Contains),
            Parent=catalog.VisibleRelation(id,"extends",role.Read.Contains),
            Schema=schema is not null&&role.Read.Contains(schema)?schema:null};
        if(entry.Owner is { } owner&&projectConfig is not null&&
            (projectConfig.Find(owner) is not null&&projectConfig.Current(journal) is {Mode:"disabled"} config&&config.Pack==owner||
            projectConfig.Imported is { } imported&&imported.Namespaces.Contains(owner,StringComparer.Ordinal)&&
                (projectConfig.Current(journal)?.Pack!=imported.Namespace||projectConfig.Current(journal)?.Mode=="disabled")))
            return entry with{Ownership="approved-candidate",CanWrite=false,Operations=["inspect"]};
        if(!catalog.ViewSettings.Present(id))return entry with {Kind="retired-view",Operations=role.Write?["inspect","restore"]:["inspect"],CanWrite=role.Write};
        if(semantic?.Retired(id)==true)return entry with {Kind="retired-"+entry.Kind,Operations=role.Write?["inspect","restore"]:["inspect"],CanWrite=role.Write};
        return entry;
    }
    void Advertise(Session session,string id,bool present=true)
    {
        Emit(session,new(id,""),new ObjectCreatedNotice(present?"object-created":"object-removed",id));
        if(present)Emit(session,new(id,""),new CatalogEntryNotice("catalog-entry",id,Describe(session.Role,id)));
    }
    void PublishSchema(ObjectCreationSpec.SchemaView schema,bool notify)
    {
        // Fixed types retain the native captured schema definition. Only
        // their separate creation view (defaults/consumer count) changes.
        if(schema.Fixed)return;
        bool added=contracts?.IsInfo(schema.Id)==true?catalog.SetContract(schema.Id,"schema",contracts.Definition(schema.Id),schema.Version+1):catalog.SetSchema(schema);
        if(catalog.ReadDefinition(schema.Id) is not { } definition)return;
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(schema.Id);
        if(!notify)return;
        foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(schema.Id)))
        {
            if(added)Advertise(recipient,schema.Id);
            Emit(recipient,new(schema.Id,"$definition"),new CatalogDefinitionNotice("catalog-definition",schema.Id,"$definition",definition.Version,definition.Value));
        }
    }

    void PublishTargetBody(TargetBodySpec.Slot slot)
    {
        var field=new TargetProjectField(slot.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(slot.Target).Value);
        descriptors.Add(slot.Target,field);
        objectFields[slot.Target.ObjectId]=[..objectFields[slot.Target.ObjectId],field];
        catalog.AddFunctionVariant(slot.Target.ObjectId,slot.Variant);
    }

    void PublishReorderState(string id)
    {
        var target=new RevisionTarget(id,FunctionCreation.ContractReorder);
        var value=functions!.ReorderValue(target,journal);
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(id)))
            Emit(recipient,target,new {kind="contract-reorder-state",id,field=target.FieldId,value.Version,value.Value,canWrite=recipient.Role.Write&&blueprints.CanReorder(target),previousValue=blueprints.PreviousReorder(id),migrationBlocker=blueprints.ReorderBlocker(target)});
    }
    void PublishUnboundCall(RevisionCommit commit)
    {
        if(functions?.ConfirmedCallContract(commit) is not { } contract||!functions.IsUnbound(contract.Id))return;
        var signature=new Confectory.Core.Parser(contract.Source,"<confirmed-call>").ParseElement().Signature!;
        var choice=new BlueprintInsertion.CallChoice(contract.Id,signature.Args.Select(arg=>new BlueprintInsertion.CallParameter(arg.Name,arg.Type)).ToArray(),signature.Return,Signature:signature.Format());
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(contract.Id)))
            Emit(recipient,new(contract.Id,"$contract"),new {kind="call-contract-updated",id=contract.Id,choice});
    }
    void PublishNativeView(string id)
    {
        if(catalog.ViewSettings.Created(id))
        {
            catalog.SetContract(id,"view",new{id,kind="view",created=true},1);
            if(catalog.ViewSettings.TemplateId(id) is { } template)catalog.SetParent(id,template);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
        }
        var added=catalog.ViewSettings.Fields().Where(item=>item.Id==id&&!descriptors.ContainsKey(new(id,item.Field.Name))).Select(item=>item.Field).ToArray();
        objectFields[id]=[..objectFields.GetValueOrDefault(id,[]),..added];
        foreach(var field in added)descriptors.Add(new(id,field.Name),field);
        var prior=catalog.Navigation(id,_=>true).Where(edge=>edge.RelationKind=="use"&&edge.Kind=="object").ToArray();
        foreach(var edge in prior)if(!catalog.ViewSettings.Present(id)||edge.Id!=catalog.ViewSettings.BoundTarget(id))catalog.SetRelationship(id,"use",edge.Id,false);
        if(catalog.ViewSettings.Present(id)&&catalog.ViewSettings.BoundTarget(id) is { } target)catalog.SetRelationship(id,"use",target,true);
    }
    void PublishFunction(string name)
    {
        foreach(var item in new[]{functions!.ContractView(name,journal),functions.BodyView(name,journal)})
        {
            catalog.Register(item.Id,item.Id==functions.ContractTarget(name).ObjectId?"function":functions.IsBlueprint(name,journal)?"blueprint":"implementation");
            objectFields.Add(item.Id,item.Fields);
            foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(item.Id);
        }
        var contractId=functions!.ContractTarget(name).ObjectId;var implementationId=functions.BodyTarget(name).ObjectId;
        if(FunctionCreation.ParseSignature(contractId,journal.Get(functions.ContractTarget(name)).Value.GetString()!) is { } signature)
            catalog.SetFunctionDocument(contractId,implementationId,signature,functions.IsBlueprint(name,journal));
        if(!functions.IsUnbound(functions.ContractTarget(name).ObjectId))
        {
            var import=functions.ImportView(name,journal);
            descriptors.Add(functions.ImportTarget(name),import);
            objectFields[functions.Anchor]=[..objectFields[functions.Anchor],import];
        }
    }

    void PublishContract(string id)
    {
        var fields=contracts!.Descriptors(id,journal);
        objectFields.Add(id,fields);foreach(var field in fields)descriptors.Add(new(id,field.Name),field);
        catalog.SetContract(id,contracts.IsInfo(id)?"schema":"module",contracts.Definition(id),contracts.IsInfo(id)?journal.Get(new(id,"$schema-state")).Version+1:journal.Revision+1);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
    }
    void AddContractFields(string id,IEnumerable<TargetProjectField> fields)
    {
        var added=fields.Where(field=>!descriptors.ContainsKey(new(id,field.Name))).ToArray();
        if(added.Length==0)return;
        objectFields[id]=[..objectFields[id],..added];
        foreach(var field in added)descriptors.Add(new(id,field.Name),field);
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(id)))
            Emit(recipient,new(id,"$definition"),new {kind="contract-fields-added",id,fields=added.Select(field=>{
                var target=new RevisionTarget(id,field.Name);var saved=contracts!.VirtualValue(target,journal);
                return new {field=field.Name,saved.Version,saved.Value,field.Type,canWrite=recipient.Role.Write&&contracts.CanEdit(target),choices=contracts.ProviderChoices(target)};
            }).ToArray()});
    }
    void PublishKind(string id)
    {
        var field=kinds!.Descriptor(id,journal);
        objectFields.Add(id,[field]);descriptors.Add(new(id,field.Name),field);
        catalog.SetKind(id,kinds.Contract(id),journal.Get(new(id,KindAuthoring.Members)).Version);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
    }
    void PublishSemantic(SemanticDeclarationCreation.Declaration declaration)
    {
        string id=semantic!.DeclarationId(declaration);
        catalog.Register(id,declaration.Kind,declaration.Group);
        var fields=semantic.Fields(declaration,journal);
        objectFields.Add(id,fields);
        foreach(var field in fields)descriptors.Add(new(id,field.Name),field);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
    }

    void PublishCopiedSource(BlueprintInsertion.SourceRecord record)
    {
        if(descriptors.ContainsKey(record.Target))return;
        var field=new TargetProjectField(record.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(record.Target).Value);
        descriptors.Add(record.Target,field);objectFields[record.Target.ObjectId]=[..objectFields[record.Target.ObjectId],field];
    }
    void PublishInsertedSource(BlueprintInsertion.Slot slot)
    {
        if(slot.IsKindValue)return;
        foreach(var record in slot.Records)
        {
            var field=new TargetProjectField(record.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(record.Target).Value);
            descriptors.Add(record.Target,field);
            objectFields[record.Target.ObjectId]=[..objectFields[record.Target.ObjectId],field];
        }
    }

    void PublishObject(string name)
    {
        string id = creation!.Id(name);
        catalog.Register(id,"object");
        var fields = creation.ObjectFields(journal,name).Concat(creation.PathFields(journal,name)).ToArray();
        if(contracts?.IsAttachment(new(id,ContractAuthoring.Attachment))==true)
            fields=[..fields,new(ContractAuthoring.Attachment,ContractAuthoring.AttachmentType,true,JsonSerializer.SerializeToElement("")),..contracts.OwnerDescriptors(id,journal)];
        objectFields.Add(id,fields);
        foreach(var field in fields) descriptors.Add(new(id,field.Name),field);
        // Only the existing full-project roles acquire the new declaration.
        if(!creation.ImportedObject(id))
            foreach(var role in roles.Values.Where(FullRole)) role.Read.Add(id);
    }

    void AddRole(string name,string[] ids,bool write,string? display=null)
    {
        string token=NewId();
        roles.Add(token,new(display??name,ids.ToHashSet(StringComparer.Ordinal),write,name!="limited"));
        Tokens.Add(name,token);
    }
    bool ScopedField(RevisionTarget target)=>descriptors.TryGetValue(target,out var field)&&
        field.Type is "int" or "string" or "bool"&&field.EnumId is null&&field.ReferenceSchema is null&&field.ReferenceKind is null&&
        !target.FieldId.StartsWith('$')&&typedData?.Find(target) is null&&
        !SemanticDeclarationCreation.IsMetadata(target)&&catalog.ViewSettings.Target(target)==false;
    internal object Invite(string label,string mode,string? id)
    {
        lock(gate)
        {
            Expire();
            foreach(var expired in invitations.Where(pair=>pair.Value.Expires<=Now()).Select(pair=>pair.Key).ToArray())invitations.Remove(expired);
            if(!enrolled||collaboration?.Available==false||invitations.Count+roles.Count+revoked.Count>=128||
                label.Length is <1 or >48||label.Any(c=>!char.IsLetterOrDigit(c)&&c is not ('-' or '_'))||
                mode is not ("editor" or "viewer" or "scoped-viewer")||
                (mode=="scoped-viewer" ? id is null||!objectFields.ContainsKey(id)||catalog.Describe(id,objectFields[id],false,false,false,false).Kind!="object"||
                    !objectFields[id].Any(field=>ScopedField(new(id,field.Name))) : id is not null))
                throw new InvalidOperationException("Eligible bounded project participant and role required");
            string participant=label+"-"+NewId()[..12],code=NewId();
            invitations.Add(code,new(participant,label,mode,id,Deadline(300)));
            return new{participant,label,mode,invitation=code,expiresSeconds=300};
        }
    }
    IResult Join(JoinRequest request)
    {
        lock(gate)
        {
            if(!enrolled||request.Invitation is null||!invitations.Remove(request.Invitation,out var invite)||invite.Expires<=Now())
                return Results.Unauthorized();
            var full=invite.Mode!="scoped-viewer";
            if(!full&&!objectFields.ContainsKey(invite.Object!))return Results.Unauthorized();
            var credential=NewId();
            string key=collaboration is null?credential:LocalCollaborationLedger.Hash(credential);
            try
            {
                collaboration?.SetMember(new(invite.Participant,key,invite.Mode,invite.Object));
                InstallMember(key,invite.Participant,invite.Mode,invite.Object);
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {return Results.Conflict(new{error="Participant enrollment not confirmed"});}
            return Results.Json(new{participant=invite.Participant,token=credential,role=invite.Mode});
        }
    }
    void InstallMember(string key,string participant,string mode,string? id)
    {
        bool full=mode!="scoped-viewer";
        var read=full?roles[Tokens["writerA"]].Read.ToHashSet(StringComparer.Ordinal):new HashSet<string>([id!],StringComparer.Ordinal);
        roles.Add(key,new(participant,read,mode=="editor",full,true,!full));
    }
    internal (string Store,string Project) PrepareSupervision(string projectStore)
    {
        lock(gate)
        {
            if(!enrolled||homeApproval is null||workspaceKey is null||collaboration?.Available==false)
                throw new InvalidOperationException("Creator-owned project required");
            directory.VerifyDirectory();homeVerify?.Invoke();
            return(LocalSupervisionSidecar.PrepareStore(projectStore),workspaceKey);
        }
    }
    internal bool LanAvailable=>collaboration is {Available:true};
    internal object Participants()
    {
        lock(gate)
        {
            Expire();
            if(collaboration is not {Available:true})throw new InvalidOperationException("Durable participant records required");
            return new{members=collaboration.MembersList.Select(member=>new{member.Id,member.Mode,member.Object,member.Revoked,version=collaboration.MemberVersion(member.Id),
                connected=sessions.Values.Any(session=>session.Role.Name==member.Id)}).ToArray(),audit=collaboration.MemberAudit()};
        }
    }
    internal object ChangeParticipant(string participant,string action,long? expectedVersion=null)
    {
        lock(gate)
        {
            if(!enrolled||collaboration?.Available==false)throw new InvalidOperationException("Creator-enrolled project required");
            if(expectedVersion is { } expected&&(expected<=0||collaboration is null||collaboration.MemberVersion(participant)!=expected))
                throw new InvalidOperationException("Current participant revision required");
            var pair=roles.SingleOrDefault(item=>item.Value.Participant&&item.Value.Name==participant);
            if(pair.Value is null)
            {
                var pending=invitations.SingleOrDefault(item=>item.Value.Participant==participant);
                if(action=="revoke"&&pending.Value is not null){invitations.Remove(pending.Key);return new{participant,role="revoked"};}
                throw new InvalidOperationException("Current admitted participant required");
            }
            var old=pair.Value;
            if(action is not ("revoke" or "editor" or "viewer")||old.Scoped&&action!="revoke")
                throw new InvalidOperationException("Scoped permissions require a new invitation");
            // Durable authorization precedes publication and is serialized
            // with project negotiation. A no-op role does not append a record.
            if(collaboration is not null)
            {
                var member=collaboration.FindMember(participant)??throw new InvalidOperationException("Member record absent");
                var next=action=="revoke"?member with{Revoked=true}:member with{Mode=action};
                if(next!=member)collaboration.SetMember(next);else if(expectedVersion is not null)return new{participant,role=member.Mode};
            }
            // Invalidate all current sessions and votes before updating authority.
            foreach(var session in sessions.Values.Where(session=>session.Role==old).ToArray())ReleaseSession(session);
            if(action=="revoke"){roles.Remove(pair.Key);revoked.Add(pair.Key);}
            else roles[pair.Key]=old with{Write=action=="editor"};
            return new{participant,role=action=="revoke"?"revoked":action};
        }
    }
    bool IsRevoked(HttpContext c)
    {
        string auth=c.Request.Headers.Authorization.ToString();
        return auth.StartsWith("Bearer ",StringComparison.Ordinal)&&(revoked.Contains(auth[7..])||collaboration is not null&&auth.Length==55&&revoked.Contains(LocalCollaborationLedger.Hash(auth[7..])));
    }
    IResult UnauthorizedRole(HttpContext c)=>IsRevoked(c)?Results.Json(new{error="Participant revoked",code="participant_revoked"},statusCode:403):Results.Unauthorized();
    Role? Authenticate(HttpContext c)
    {
        string auth=c.Request.Headers.Authorization.ToString();
        if(collaboration?.Available==false||!auth.StartsWith("Bearer ",StringComparison.Ordinal))return null;
        if(roles.TryGetValue(auth[7..],out var role)&&(!role.Participant||collaboration is null))return LocalLanTransport.IsPeer(c)?null:role;
        return collaboration is not null&&auth.Length==55&&roles.TryGetValue(LocalCollaborationLedger.Hash(auth[7..]),out role)&&role.Participant?role:null;
    }
    IResult Connect(HttpContext c)
    {
        lock(gate)
        {
            Expire();
            var role=Authenticate(c);
            if(role is null)return UnauthorizedRole(c);
            // Reconnect within the existing 40-second grace fences the
            // old session generation under this same credential. A fresh
            // snapshot replaces replay; no prior chat or pending consent.
            bool recovered=false;
            if(collaboration is not null&&sessions.TryGetValue(c.Request.Headers[SessionHeader].ToString(),out var prior)&&prior.Role==role)
            {ReleaseSession(prior);recovered=true;}
            if(sessions.Count>=64)return Results.StatusCode(429);
            var session=new Session(NewId(),role,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!));
            // Joining writers can carry local drafts. Invalidate the
            // old peer-consent set before admitting a new participant.
            if(role.Write)foreach(var proposal in proposals.Values.Where(p=>NegotiationOverlap(role,p)).ToArray())Cancel(proposal);
            sessions.Add(session.Id,session);
            return Results.Json(new { session=session.Id, participant=role.Name, canWrite=role.Write,
                participantMode=collaboration is null?null:!role.Participant?"owner":role.Scoped?"scoped-viewer":role.Write?"editor":"viewer",
                recovered,durableSession=collaboration is not null, chatAvailable=collaboration is not null&&FullRole(role), chatArchive=collaboration is not null&&!role.Participant,yogiAvailable=YogiAllowed(session),
                objects=role.Read.Where(CatalogContains).Order(StringComparer.Ordinal).ToArray(),
                catalog=role.Read.Where(CatalogContains).Order(StringComparer.Ordinal).Select(id=>Describe(role,id)).ToArray(), projectOverlay, projectName, integrated, workspaceKey, saveContract=integrated?BrowserSaveContract.Current:null, historyAvailable=integrated&&FullRole(role),elementViewAvailable=integrated&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)&&NativeElementViewBundle.Available,elementViewIdentity=integrated&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?NativeElementViewBundle.Identity:null,workspace3dAvailable=integrated&&FullRole(role)&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)&&NativeWorkspaceBundle.Available,
                schemas=integrated&&!role.Scoped?catalog.SchemaDescriptors(role.Read):[],
                schemaEdits=integrated&&FullRole(role)&&creation is {Pair:true}?creation.Schemas(journal).ToArray():[],
                nominalChoices=integrated&&FullRole(role)?creation?.TypeChoices()??[]:[],
                contextActions=homeApproval is not null&&FullRole(role)&&role.Write&&!role.Participant?catalog.ContextActions(id=>role.Read.Contains(id)&&semantic?.Retired(id)!=true):[],
                projectViews=integrated&&!role.Scoped?catalog.ProjectViews(id=>role.Read.Contains(id)&&CatalogContains(id)):[],
                functionTypes=FullRole(role)?contracts?.FunctionTypes()??[]:[],moduleChoices=FullRole(role)?contracts?.ModuleChoices()??[]:[],moduleIds=FullRole(role)?contracts?.Modules()??[]:[] });
        }
    }
    IResult WithSession(HttpContext c,Func<Session,IResult> operation)
    {
        lock(gate)
        {
            Expire();
            var role=Authenticate(c);
            if(role is null||!sessions.TryGetValue(c.Request.Headers[SessionHeader].ToString(),out var session)||session.Role!=role)
                return UnauthorizedRole(c);
            session.LastSeen=Now();
            return operation(session);
        }
    }
    void Expire()
    {
        long now=Now();
        foreach(var session in sessions.Values.Where(s=>now-s.LastSeen>=SessionSeconds*Stopwatch.Frequency).ToArray())
        {
            ReleaseSession(session);
        }
        foreach(var proposal in proposals.Values.Where(p=>p.Expires<=now).ToArray())Cancel(proposal);
    }
    void ReleaseSession(Session session)
    {
        if(session.Role.Write)
            foreach(var proposal in proposals.Values.Where(p=>p.Author==session||NegotiationOverlap(session.Role,p)).ToArray())Cancel(proposal);
        sessions.Remove(session.Id);
        foreach(var c in negotiations.Values.Where(c=>!c.Terminal&&(c.Invited.ContainsKey(session.Id)||c.Members.Values.Contains(session))).ToArray())
        {c.State="stale";NotifyNegotiation(c);}
    }
    IResult Disconnect(Session session)
    {
        ReleaseSession(session);
        return Results.Ok();
    }
    bool CanReadRig(Role role)=>rigAssets is not null&&role.Read.Contains(rigAssets.Render.ObjectId)&&CanReadField(role,rigAssets.Render)&&
        (rigAssets.Rig is not { } rig||role.Read.Contains(rig.ObjectId)&&CanReadField(role,rig));
    bool PictureOwner(Role role)=>homeApproval is not null&&rigAssets?.PicturesEnabled==true&&role==roles[Tokens["writerA"]]&&
        !role.Participant&&role.Write&&CanReadRig(role);
    IResult RigPreview(Session session,RigAssetCatalog.PreviewRequest request)
    {
        if(!CanReadRig(session.Role))return Results.NotFound();
        try{return Results.Json(rigAssets!.Preview(journal,request));}
        catch(Exception error)when(error is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException)
        {return Results.BadRequest(new{error="Confirmed native motion/picture cannot be evaluated at this time"});}
    }
    IResult RigPictureChoices(Session session)
    {
        if(!PictureOwner(session.Role))return Results.StatusCode(403);
        try{return Results.Json(new{native=rigAssets!.Choices(journal),resources=Resources(false)?.Pictures()??[]});}
        catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current managed picture library unavailable"});}
    }
    IResult RigPictureRead(Session session,RigAssetCatalog.PictureRef request)
    {
        if(!PictureOwner(session.Role))return Results.StatusCode(403);
        try{return Results.Json((Resources(false)??throw new InvalidOperationException()).ReadPicture(request));}
        catch(Exception error)when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current verified managed picture unavailable"});}
    }
    bool CanReadField(Role role,RevisionTarget target)
    {
        if(role.Scoped)return ScopedField(target);
        if(contracts?.IsSpecial(target)==true||catalog.ViewSettings.Target(target)||target.FieldId.StartsWith("view:create:",StringComparison.Ordinal))return FullRole(role);
        if(typedData?.Find(target) is not null||SchemaParentCatalog.IsValue(target))return FullRole(role);
        if(SemanticDeclarationCreation.IsRelation(target))
            return FullRole(role)&&role.Read.Contains(SemanticDeclarationCreation.RelationDestination(target));
        var field=descriptors.GetValueOrDefault(target);
        // This prototype has three full roles and one restricted observer.
        // Never expose reference values/choice IDs to that restricted role.
        if(field?.ReferenceSchema is { } schema)return FullRole(role)&&role.Read.Contains(schema);
        return field?.EnumId is not { } enumId||role.Read.Contains(enumId);
    }
    bool CanReceive(Role role,RevisionTarget target)=>role.Read.Contains(target.ObjectId)&&CanReadField(role,target)&&
        ((creation?.MarkerName(target) is null&&functions?.MarkerName(target) is null&&semantic?.Marker(target) is null&&kinds?.Marker(target) is null&&contracts?.Marker(target) is null)||FullRole(role));
    IEnumerable<Session> Viewers(RevisionTarget target)=>sessions.Values.Where(s=>CanReceive(s.Role,target));
    TargetBasis[] Affected(RevisionTarget target)
    {
        var ordinary=(functions?.Affected(target)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0))
            .Concat((creation?.AffectedFields(target,journal)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,creation!.AffectedVersion(target,item,journal))));
        if(target.FieldId==SemanticDeclarationCreation.Presence&&semantic?.HasPresence(target.ObjectId)==true)
            ordinary=ordinary.Concat(journal.Targets(target.ObjectId).Where(SemanticDeclarationCreation.IsMetadata).Where(item=>item!=target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(target.FieldId==SemanticDeclarationCreation.Presence&&semantic?.NativeMember(target.ObjectId)==true)
            ordinary=ordinary.Concat(journal.Targets(target.ObjectId).Where(item=>item!=target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(typedData?.IsGrouped(target)==true)
            ordinary=ordinary.Concat(typedData.Related(target).Append(target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(schemaParents?.IsTarget(target)==true&&schemaParents.ValueTargets(target.ObjectId) is {Length:>0} optionalTargets)
            ordinary=ordinary.Concat(optionalTargets.Append(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        ordinary=ordinary.Concat(blueprints.ReorderAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        if(contracts is not null)ordinary=ordinary.Concat(contracts.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        return ordinary.Concat(catalog.ViewSettings.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item)))).Concat(reservations.Claims(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,
            journal.Contains(item)?journal.Get(item).Version:0))).Distinct().ToArray();
    }
    // Only authorized session membership is relevant. No server-side
    // panel subscriptions or locally dirty targets exist.
    bool MayReceive(Role role,RevisionTarget target,TargetBasis[] affected)=>CanReceive(role,target)&&(affected.Length==0||FullRole(role));
    IEnumerable<Session> Viewers(RevisionTarget target,TargetBasis[] affected)=>sessions.Values.Where(s=>MayReceive(s.Role,target,affected));
    bool NegotiationOverlap(Role role,Proposal p)=>p.SaveGroup is { } group
        ? group.Concat(p.Basis).Any(item=>CanReceive(role,new(item.Id,item.Field))) : MayReceive(role,p.Target,p.Affected);
    IEnumerable<Session> Viewers(Proposal p)=>p.SaveGroup is { } group
        ? sessions.Values.Where(s=>FullRole(s.Role)&&group.Concat(p.Basis).All(item=>CanReceive(s.Role,new(item.Id,item.Field))))
        : Viewers(p.Target,p.Affected);
    void EmitProposal(Session session,Proposal p,object payload)
    {
        if(session.Role.Scoped)
        {
            if(p.Basis.Length!=0||p.Affected.Length!=0||!ScopedField(p.Target))return;
            var item=JsonSerializer.SerializeToElement(payload);
            if(item.GetProperty("kind").GetString()=="committed")
            {
                var saved=journal.Get(p.Target);
                Enqueue(session,p.Target,new{kind="committed",proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,
                    version=saved.Version,value=saved.Value,canWrite=false,participant=p.Author.Role.Name,revision=journal.Revision});
            }
            else Enqueue(session,p.Target,Metadata(p,item.GetProperty("kind").GetString()!));
            return;
        }
        Emit(session,p.Target,payload);
    }
    void Emit(Session session,RevisionTarget target,object payload)
    {
        if(session.Role.Scoped)
        {
            if(session.Role.Read.Contains(target.ObjectId))Enqueue(session,target,new{kind="scope-refresh",id=target.ObjectId});
            return;
        }
        Enqueue(session,target,payload);
    }
    void Enqueue(Session session,RevisionTarget target,object payload)
    {
        session.Events.Enqueue(new(++session.Cursor,target.ObjectId,payload));
        while(session.Events.Count>128)session.ReplayFloor=session.Events.Dequeue().Cursor;
    }
    RevisionTarget[] Related(RevisionTarget target)=>[..blueprints.Related(target,journal),..typedData?.Related(target)??[]];
    TargetBasis[] Basis(RevisionTarget target) => Related(target)
        .Select(item => new TargetBasis(item.ObjectId, item.FieldId, journal.Contains(item)?journal.Get(item).Version:0)).ToArray();

    object Metadata(Proposal p,string kind,bool vote=false)
    {
        if(p.NegotiationId is not null&&kind=="proposal")
        {
            if(p.SaveGroup is { } group)return new
            {kind,proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,participant=p.Author.Role.Name,vote,
                negotiation=p.NegotiationId,group=true,affected=group.Concat(p.Basis).ToArray()};
            return new{kind,proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,participant=p.Author.Role.Name,vote,negotiation=p.NegotiationId};
        }
        if (p.Basis.Length == 0 && p.Affected.Length==0) return new
        {
            kind, proposal=p.Id, id=p.Target.ObjectId, field=p.Target.FieldId, version=p.Version,
            participant=p.Author.Role.Name, vote
        };
        var affected=new[] { new TargetBasis(p.Target.ObjectId, p.Target.FieldId, p.Version) }.Concat(p.Basis).Concat(p.Affected).ToArray();
        if(p.WorkerReview?.Proposal.Group is not null||p.SaveGroup is not null)return new
        {
            kind,proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,
            participant=p.Author.Role.Name,vote,group=true,affected
        };
        return new
        {
            kind,proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,
            participant=p.Author.Role.Name,vote,affected
        };
    }
    void Finish(Proposal p)
    {
        proposals.Remove(p.Id);
        pending.Remove(p.Target);
        if(p.SaveGroup is { } group)foreach(var member in group.Concat(p.Basis))pending.Remove(new(member.Id,member.Field));
    }
    void Cancel(Proposal p)
    {
        foreach(var session in Viewers(p))EmitProposal(session,p,Metadata(p,"cancelled"));
        FinishNegotiation(p,null);
        Finish(p);
    }
    void Ready(Proposal p) => EmitProposal(p.Author,p,Metadata(p,"ready"));
    (string Field,object Saved)[] OptionalProjection(string owner,Role role)
    {
        if(schemaParents?.OptionalSchema(owner) is not { } schema||!FullRole(role))return [];
        long version=journal.Get(new(schema,SchemaParentCatalog.Field)).Version;
        return schemaParents.UnsetFields(owner).Select(unset=>
        {
            string field=schemaParents.DisplayTarget(owner,unset);var target=new RevisionTarget(owner,field);
            if(!SchemaParentCatalog.IsValue(target))
                return (field,(object)new {version,value="미설정 · "+unset.Type+" · "+unset.Origin,type="string",canWrite=false,graph=(object?)null});
            var saved=schemaParents.Value(target,journal);
            return (field,(object)new {saved.Version,saved.Value,type=TypedDataCatalog.Type,canWrite=role.Write,
                dataPath=new[]{unset.Name},dataSchemaOrigin=role.Read.Contains(unset.Origin)?unset.Origin:null,dataField=unset.Name+" · 상속 미설정/로컬 값",dataKind="general",dataCardinality="single",dataType=unset.Type,
                dataContract=new TypedDataCatalog.VisualContract("general",unset.Type,"single",null),canInherit=true,fallback=(string?)null,
                previousValue=schemaParents.PreviousValue(target),graph=(object?)null});
        }).ToArray();
    }
    IResult Preview(HttpContext context,ReadRequest input)
    {
        ObservedBlueprint observed;System.Text.Json.Nodes.JsonObject graph;long revision;
        try
        {
            lock(gate)
            {
                Expire();
                var role=Authenticate(context);
                if(role is null||!sessions.TryGetValue(context.Request.Headers[SessionHeader].ToString(),out var session)||session.Role!=role)
                    return Results.Unauthorized();
                session.LastSeen=Now();
                if(!FullRole(role)||!role.Read.Contains(input.Id))return Results.StatusCode(403);
                if(journal.IsUncertain||blueprints.FindScope(input.Id) is not {Observed:{ } source} scope)
                    return Results.Conflict(new{error="Current native Blueprint preview unavailable"});
                revision=journal.Revision;graph=scope.View(journal);
                var sources=new Dictionary<string,byte[]>(source.Sources,StringComparer.Ordinal);
                foreach(var item in sources.ToArray())
                {
                    var target=new RevisionTarget(scope.Id,"node:"+item.Key);
                    if(journal.Contains(target)&&journal.Get(target).Value.ValueKind==JsonValueKind.String)
                        sources[item.Key]=DirectNodeSave.ReplaceSource(item.Value,journal.Get(target).Value.GetString()!);
                }
                foreach(var record in scope.Insertion?.Relocation.Copies??[])
                    sources[record.Key]=record.Record(journal.Get(record.Target).Value.GetString()!);
                foreach(var slot in scope.Insertion?.Active(journal)??[])
                    foreach(var record in slot.Records)sources[record.Key]=record.Record(slot.KindConstant?.Body??journal.Get(record.Target).Value.GetString()!);
                foreach(var rebind in scope.Routes?.Rebindings(journal)??[])
                {
                    var record=ObservedBlueprint.ParseObject(sources[rebind.Node]);
                    if(record["definitionHash"]?.ToString()!=rebind.OriginalHash||record["source"]?.ToString()!=rebind.Source)
                        return Results.Conflict(new{error="Current node definition differs"});
                    record["definitionHash"]=rebind.Hash;sources[rebind.Node]=System.Text.Encoding.UTF8.GetBytes(record.ToJsonString());
                }
                observed=source with{Sources=sources,CallContracts=source.CallContracts?.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal)};
                // Do not reveal imported contracts outside the recipient's scope.
                if(observed.Contracts(graph).Any(pair=>!session.Role.Read.Contains(pair.Key))||
                    observed.NativePropertyContracts is { } property&&property.Any(pair=>!session.Role.Read.Contains(pair.Key)||
                        pair.Value!["dependencies"]!.AsArray().Any(id=>!session.Role.Read.Contains(id!.GetValue<string>()))))
                    return Results.StatusCode(403);
            }
            var lowered=observed.Assemble(graph);
            var body=lowered["body"]!.GetValue<string>();var members=lowered["members"]?.GetValue<string>()??"";
            if(body.Length+members.Length>1024*1024)return Results.Conflict(new{error="Generated source preview too large"});
            return Results.Json(new{revision,body,members,bodyHash=lowered["bodyHash"]!.GetValue<string>()});
        }
        catch(Exception error) when(error is InvalidOperationException or InvalidDataException or ArgumentException or BuildError or KeyNotFoundException)
        {return Results.Conflict(new{error="Native lowering cannot preview this confirmed graph: "+error.Message});}
    }
    IResult Read(Session session,ReadRequest input)
    {
        if(input.Id is null||!session.Role.Read.Contains(input.Id))return Results.StatusCode(403);
        if(session.Role.Scoped)
        {
            if(!objectFields.TryGetValue(input.Id,out var scoped))return Results.NotFound();
            var authorized=scoped.Where(field=>ScopedField(new(input.Id,field.Name))&&journal.Contains(new(input.Id,field.Name)))
                .ToDictionary(field=>field.Name,field=>{var saved=journal.Get(new(input.Id,field.Name));return new{saved.Version,saved.Value,field.Type,canWrite=false};});
            return Results.Json(new{id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation=Array.Empty<object>(),fields=authorized});
        }
        if(journal.IsUncertain)return Results.Conflict(new {error="Stored state uncertain"});
        if(!CatalogContains(input.Id)||session.Role.Scoped&&semantic?.NativeMember(input.Id)==true&&semantic.Retired(input.Id))
            return Results.Conflict(new {error="Object removed",code="object_removed"});
        var navigation=catalog.Navigation(input.Id,session.Role.Read.Contains);
        if(catalog.ReadDefinition(input.Id) is { } definition&&!objectFields.ContainsKey(input.Id))
        {
            if(integrated && input.SchemaVersion==definition.Version && catalog.IsSchema(input.Id)&&semantic?.NativeMember(input.Id)!=true)
                return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,schemaVersion=definition.Version});
            var projected=new Dictionary<string,object>{
                ["$definition"]=new {definition.Version,definition.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null}};
            if(FullRole(session.Role)&&semantic?.NativeMember(input.Id)==true)
                projected.Add(SemanticDeclarationCreation.Presence,NativeGroupPresence(session,input.Id));
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields=projected});
        }
        var fields=objectFields[input.Id].Where(field=>CanReadField(session.Role,new(input.Id,field.Name))&&
            (functions?.ImportName(new(input.Id,field.Name)) is null||FullRole(session.Role))).ToDictionary(field=>field.Name, field=>
        {
            var target = new RevisionTarget(input.Id, field.Name);
            if(contracts?.IsAttachment(target)==true)
            {
                var savedAttachment=journal.Contains(target)?journal.Get(target):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                return (object)new {savedAttachment.Version,savedAttachment.Value,field.Type,canWrite=session.Role.Write&&contracts.CanAttach(target),
                    choices=contracts.Modules().Where(session.Role.Read.Contains).ToArray(),graph=(object?)null};
            }
            if(target.FieldId==FunctionCreation.ContractReorder&&functions?.IsUnbound(target.ObjectId)==true)
            {
                var reorder=functions.ReorderValue(target,journal);
                return (object)new{reorder.Version,reorder.Value,field.Type,canWrite=session.Role.Write&&blueprints.CanReorder(target),previousValue=blueprints.PreviousReorder(target.ObjectId),migrationBlocker=blueprints.ReorderBlocker(target),graph=(object?)null};
            }
            if(functions?.IsContractEdit(target)==true)
            {
                var edit=functions.EditValue(target,journal);
                return (object)new{edit.Version,edit.Value,field.Type,canWrite=session.Role.Write&&functions.CanEvolve(target),graph=(object?)null};
            }
            if(catalog.ViewSettings.Target(target))
            {
                var value=catalog.ViewSettings.Value(target,journal);
                return (object)new {value.Version,value.Value,field.Type,canWrite=session.Role.Write&&catalog.ViewSettings.CanEdit(target),
                    viewTargets=target.FieldId==NativeViewSettings.TargetField,graph=(object?)null};
            }
            var saved=contracts?.IsVirtual(target)==true?contracts.VirtualValue(target,journal):target.FieldId==ContractAuthoring.Fields&&contracts?.IsInfo(target.ObjectId)==true?contracts.InfoProjection(target.ObjectId,journal):journal.Get(target);
            if(RigAssetCatalog.IsType(field.Type))
                return (object)new{saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&field.Writable,
                    pictureAssets=PictureOwner(session.Role),rigPaired=rigAssets?.Rig is not null,graph=(object?)null};
            if(contracts?.IsEdit(target)==true)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&contracts.CanEdit(target),
                    choices=contracts.ProviderChoices(target),graph=(object?)null};
            if(schemaParents?.IsTarget(target)==true)
                return (object)new {saved.Version,saved.Value,type="string",canWrite=session.Role.Write&&schemaParents.CanEdit(input.Id),
                    folderChoices=schemaParents.Choices(input.Id,session.Role.Read.Contains),previousParent=schemaParents.Previous(input.Id),graph=(object?)null};
            if(typedData?.Find(target) is { } typed)
            {
                saved=typedData.Project(target,journal);
                if(typed.RawRoot)return (object)new {saved.Version,saved.Value,revision=journal.Revision,field.Type,canWrite=session.Role.Write&&field.Writable,
                    isGroup=true,related=Related(target).Select(item=>item.FieldId).ToArray(),previousValue=typedData.Previous(target),graph=(object?)null};
                return (object)new {saved.Version,saved.Value,revision=journal.Revision,type=TypedDataCatalog.Type,canWrite=session.Role.Write&&field.Writable&&typedData.Available(target,journal.Get),
                    dataPath=typedData.DataPath(typed),dataSchemaOrigin=session.Role.Read.Contains(typed.Contract.Origin)?typed.Contract.Origin:null,dataField=typedData.PathCaption(target)??typed.Field,dataKind=typed.Contract.Kind,dataCardinality=typed.Contract.Cardinality,dataType=typed.Contract.Type,isDefault=typed.IsDefault,dataContract=typedData.Visual(typed),
                    isPath=typedData.IsPath(target),isGroup=typedData.IsGroup(target),related=Related(target).Select(item=>item.FieldId).ToArray(),
                    datumOrigin=TypedDataCatalog.Local(saved.Value)?target.ObjectId:typed.FallbackOrigin,canInherit=typed.CanInherit,fallback=typed.Fallback,previousValue=typedData.Previous(target),graph=(object?)null};
            }
            if(typedData is not null)saved=typedData.EffectiveProjection(target,field,journal,saved);
            var related = Related(target);
            if(field.ReferenceSchema is { } referenceSchema)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&field.Writable,
                    referenceSchema,referenceKind=field.ReferenceKind,choices=references!.Choices(target)
                        .Concat(saved.Value.TryGetProperty("$ref",out var confirmed)?[confirmed.GetString()!]:[])
                        .Where(id=>session.Role.Read.Contains(id)&&creation?.Lifetime?.Active(id)!=false).Distinct(StringComparer.Ordinal).ToArray(),graph=(object?)null};
            if(field.EnumId is { } enumId)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&field.Writable,
                    enumId,members=nominal!.Find(enumId)!.Members,graph=(object?)null};
            if (related.Length == 0)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&field.Writable&&(blueprints.Insertion(target)?.Relocation.IsCopy(target)!=true||blueprints.Available(target,journal)),
                    graph=Graph(target,saved.Value),graphRevision=GraphRevision(target)};
            return new {saved.Version,saved.Value,field.Type,canWrite=session.Role.Write&&field.Writable,
                graph=Graph(target,saved.Value),graphRevision=GraphRevision(target), related=related.Select(item => item.FieldId).ToArray()};
        },StringComparer.Ordinal);
        long? optionalSchemaVersion=null;string? optionalSchemaId=null;
        if(schemaParents?.OptionalSchema(input.Id) is { } optionalSchema&&FullRole(session.Role))
        {
            optionalSchemaId=optionalSchema;optionalSchemaVersion=journal.Get(new(optionalSchema,SchemaParentCatalog.Field)).Version;
            foreach(var item in OptionalProjection(input.Id,session.Role))fields.Add(item.Field,item.Saved);
        }
        if((schemaParents?.Has(input.Id)==true||contracts?.Known(input.Id)==true)&&catalog.ReadDefinition(input.Id) is { } schemaDefinition)
            fields.Add("$definition",new {schemaDefinition.Version,schemaDefinition.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
        if(blueprints.FindScope(input.Id)?.Routes is { } routeEditor)
        {
            foreach(var route in routeEditor.Routes)fields.Add(route.Target.FieldId,RouteField(routeEditor,route,session.Role.Write));
            foreach(var edit in routeEditor.Enums)fields.Add(edit.Target.FieldId,EnumField(routeEditor,edit,session.Role.Write));
        }
        if(catalog.ViewSettings.Target(new(input.Id,NativeViewSettings.Field))&&catalog.ReadDefinition(input.Id) is { } nativeView)
            fields.Add("$definition",new {nativeView.Version,value=nativeView.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
        if(semantic?.HasRelationPanel(input.Id)==true&&FullRole(session.Role))
            foreach(var target in journal.Targets(input.Id).Where(target=>SemanticDeclarationCreation.IsRelation(target)&&!fields.ContainsKey(target.FieldId)&&CanReadField(session.Role,target)))
            {
                var saved=journal.Get(target);
                fields.Add(target.FieldId,new {saved.Version,saved.Value,type="bool",canWrite=session.Role.Write&&semantic.CanEditRelation(target),graph=(object?)null});
            }
        if(FullRole(session.Role)&&semantic?.NativeMember(input.Id)==true)
            fields.Add(SemanticDeclarationCreation.Presence,NativeGroupPresence(session,input.Id));
        if(semantic?.IsKnown(input.Id)==true)
        {
            if(catalog.ReadDefinition(input.Id) is { } semanticDefinition)
                fields.Add("$definition",new {semanticDefinition.Version,value=catalog.SemanticDefinition(input.Id,fields.ContainsKey(SemanticDeclarationCreation.Description),fields.ContainsKey(SemanticDeclarationCreation.Folder),fields.ContainsKey(SemanticDeclarationCreation.Parent)),type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
            if(semantic.HasPresence(input.Id)&&!fields.ContainsKey(SemanticDeclarationCreation.Presence))
            {
                var presenceTarget=new RevisionTarget(input.Id,SemanticDeclarationCreation.Presence);
                var saved=journal.Contains(presenceTarget)?journal.Get(presenceTarget):new RevisionValue(0,JsonSerializer.SerializeToElement(true));
                fields.Add(presenceTarget.FieldId,new {saved.Version,saved.Value,type="bool",canWrite=session.Role.Write&&semantic.CanRetirePotential(input.Id),graph=(object?)null});
            }
            var parentTarget=new RevisionTarget(input.Id,SemanticDeclarationCreation.Parent);
            if(fields.ContainsKey(parentTarget.FieldId)||semantic.CanEditParent(input.Id)||semantic.Retired(input.Id)||journal.Contains(parentTarget))
            {
                var parent=journal.Contains(parentTarget)?journal.Get(parentTarget):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                fields[parentTarget.FieldId]=new {parent.Version,parent.Value,type="string",canWrite=session.Role.Write&&(semantic.CanEditParent(input.Id)||semantic.Retired(input.Id)),
                    folderChoices=semantic.ParentChoices(input.Id,session.Role.Read.Contains),previousParent=semantic.PreviousParent(input.Id),graph=(object?)null};
            }
            var folderTarget=new RevisionTarget(input.Id,SemanticDeclarationCreation.Folder);
            if(fields.ContainsKey(SemanticDeclarationCreation.Folder)||(semantic.CanEditFolder(input.Id)||semantic.Retired(input.Id))&&!descriptors.ContainsKey(folderTarget))
            {
                var folder=journal.Contains(folderTarget)?journal.Get(folderTarget):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                fields[SemanticDeclarationCreation.Folder]=new {folder.Version,folder.Value,type="string",canWrite=session.Role.Write,
                    folderChoices=semantic.FolderChoices(input.Id,session.Role.Read.Contains),graph=(object?)null};
            }
        }
        if(targetBodies is not null)
            foreach(var slot in targetBodies.Slots(input.Id,journal).Where(slot=>!descriptors.ContainsKey(slot.Target)))
                fields.Add(slot.Target.FieldId,new {version=0,value=(object?)null,type=TargetBodySpec.DraftType,canWrite=session.Role.Write,graph=(object?)null});
        if(contracts?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(ContractAuthoring.Form,new {version=0,value=(object?)null,type=ContractAuthoring.FormType,canWrite=session.Role.Write,graph=(object?)null});
        if(kinds?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(KindAuthoring.Form,new {version=0,value=(object?)null,type=KindAuthoring.Type,canWrite=session.Role.Write,graph=(object?)null});
        if(kinds?.Known(input.Id)==true&&catalog.ReadDefinition(input.Id) is { } kindDefinition)
            fields.Add("$definition",new {kindDefinition.Version,kindDefinition.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
        if(catalog.ViewSettings.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(NativeViewSettings.Form,new {version=0,value=(object?)null,type=NativeViewSettings.CreateType,canWrite=session.Role.Write,graph=(object?)null,
                viewTargets=true,templateChoices=catalog.ViewSettings.Templates(session.Role.Read.Contains)});
        if(semantic?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(SemanticDeclarationCreation.Form,new {version=0,value=(object?)null,type=SemanticDeclarationCreation.Type,canWrite=session.Role.Write,graph=(object?)null,
                parentChoices=semantic.VariationChoices(session.Role.Read.Contains)});
        if(functions is not null&&input.Id==functions.Anchor&&FullRole(session.Role))
            fields.Add(FunctionCreation.Form,new {version=0,value=(object?)null,type=FunctionCreation.Type,canWrite=session.Role.Write,graph=(object?)null,allowBlueprint=functions.SupportsBlueprint});
        foreach(var slot in blueprints.Slots(input.Id,journal))
            {
                var saved=journal.Contains(slot.Target)?journal.Get(slot.Target):new RevisionValue(0,JsonSerializer.SerializeToElement<object?>(null));
                fields.Add(slot.Target.FieldId,new {saved.Version,saved.Value,type=BlueprintInsertion.Type,
                    canWrite=session.Role.Write,graph=(object?)null,allowCompound=slot.AllowsCompound,callInput=slot.Parent.Length==0,
                    slotOutputs=blueprints.Insertion(slot.Target)!.SlotOutputs(slot,journal),
                    guards=blueprints.Insertion(slot.Target)!.SlotGuards(slot).Select(item=>item.FieldId).ToArray(),
                    related=Related(slot.Target).Select(item=>item.FieldId).ToArray()});
            }
        if(blueprints.SerialGroup(input.Id) is { } serialGroup)
        {
            var saved=blueprints.GroupValue(serialGroup,journal);
            fields.Add(serialGroup.FieldId,new {saved.Version,saved.Value,type=OverlayCompound.Type,canWrite=session.Role.Write,
                graph=(object?)null,related=Related(serialGroup).Select(item=>item.FieldId).ToArray()});
        }
        foreach(var cell in blueprints.VisibleCells(input.Id,journal))
            {
                var saved=blueprints.Presence(cell,journal);
                fields.Add(cell.Presence.FieldId,new {saved.Version,saved.Value,type=cell.Inserted?.IsCompound==true?OverlayCompound.Type:BlueprintInsertion.PresenceType,
                    canWrite=session.Role.Write,graph=(object?)null,related=Related(cell.Presence).Select(item=>item.FieldId).ToArray()});
            }
        foreach (var target in journal.Targets(input.Id).Where(dynamicSchemas.IsDynamic))
        {
            var saved = journal.Get(target);
            var addition = SchemaAddTarget.Read(saved.Value);
            fields.Add(target.FieldId, new { saved.Version, addition.Value, addition.Type, canWrite = session.Role.Write, graph = (object?)null });
        }
        if(semantic?.IsKnown(input.Id)==true)
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,optionalSchemaVersion,optionalSchema=optionalSchemaId,
                relationChoices=semantic.RelationChoices(input.Id,session.Role.Read.Contains)});
        if(!integrated && creation is {Pair:true} && input.Id==creation.Anchor && FullRole(session.Role))
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schemas=creation.Schemas(journal).ToArray()});
        string? schema=creation?.SchemaForObject(journal,input.Id);
        var insertion=blueprints.FindScope(input.Id)?.Insertion;
        if(insertion is not null)
        {
            foreach(var binding in insertion.Bindings())
                fields.Add(binding.Target.FieldId,BindingField(insertion,binding,session.Role.Write));
            fields.Add(BlueprintRelocation.Field,RelocationField(insertion,session.Role.Write));
            if(insertion.SupportsLocalCreation)
            {
                fields.Add(BlueprintInsertion.LocalForm,new {version=0,value="",type=BlueprintInsertion.LocalCreateType,canWrite=session.Role.Write,graph=(object?)null});
                foreach(var presence in insertion.LocalPresenceTargets())
                    fields.Add(presence.FieldId,LocalPresenceField(insertion,presence,session.Role.Write));
            }
        }
        if(semantic?.HasRelationPanel(input.Id)==true&&FullRole(session.Role))
        {
            var relationChoices=semantic.RelationChoices(input.Id,session.Role.Read.Contains);
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schema,relationChoices,optionalSchemaVersion,optionalSchema=optionalSchemaId});
        }
        return schema is null ? Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,optionalSchemaVersion,optionalSchema=optionalSchemaId,
            callCatalog=blueprints.CallChoices(insertion,id=>CallVisible(input.Id,id)),
            kindCatalog=insertion?.KindChoices(id=>CallVisible(input.Id,id))??[],
            callInputs=insertion?.CallerInputs()??[],localChoices=insertion?.LocalChoices(journal)??[]}) : Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schema,optionalSchemaVersion,optionalSchema=optionalSchemaId});
    }
    // Explicit read-only map projection from the admitted catalog and
    // confirmed journal. No file observation, source evaluation or editor
    // panel registration. Reverse links are computed from the same edges.
    IResult RelationsMap(Session session)
    {
        if(!integrated||!FullRole(session.Role))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Confirmed state requires restart"});
        var nodes=session.Role.Read.Where(CatalogContains).Order(StringComparer.Ordinal)
            .Select(id=>Describe(session.Role,id)).Where(entry=>!entry.Kind.StartsWith("retired-",StringComparison.Ordinal)).ToArray();
        if(nodes.Length>1500)return Results.Json(new{error="Map exceeds local projection limit"},statusCode:413);
        var visible=nodes.Select(node=>node.Id).ToHashSet(StringComparer.Ordinal);
        var edges=new HashSet<(string Source,string Target,string Role,string? Field)>();
        foreach(var node in nodes)
        {
            foreach(var edge in catalog.Navigation(node.Id,visible.Contains))
                if(edge.RelationKind is "editor-folder" or "extends" or "use" or "contain" or "module" or "include" or "implements")
                    edges.Add((node.Id,edge.Id,edge.RelationKind,null));
            if(node.Kind!="object")continue;
            foreach(var field in objectFields.GetValueOrDefault(node.Id,[]))
            {
                var target=new RevisionTarget(node.Id,field.Name);
                if(!journal.Contains(target)||!CanReadField(session.Role,target))continue;
                JsonElement? native=null;string caption=field.Name;
                if(typedData?.Find(target) is {IsDefault:false} entry)
                {
                    if(typedData.IsPath(target))continue;
                    var saved=typedData.Project(target,journal);
                    native=entry.RawRoot?TypedDataCatalog.NativeText(saved.Value):TypedDataCatalog.EffectiveNative(saved.Value);
                    caption=entry.Field;
                }
                else if(field.ReferenceSchema is not null)
                {
                    var saved=journal.Get(target);
                    native=typedData?.EffectiveProjection(target,field,journal,saved).Value??saved.Value;
                }
                if(native is not { } value)continue;
                void Visit(SchemaDatum datum)
                {
                    if(datum.Reference is { } id&&visible.Contains(id))edges.Add((node.Id,id,"data",caption));
                    if(datum.Items is { } items)foreach(var child in items)Visit(child);
                    if(datum.Members is { } members)foreach(var child in members.Values)Visit(child);
                }
                Visit(SchemaContracts.FromTransport(value,node.Id));
            }
            if(edges.Count>12000)return Results.Json(new{error="Map exceeds local edge limit"},statusCode:413);
        }
        if(edges.Count>12000)return Results.Json(new{error="Map exceeds local edge limit"},statusCode:413);
        return Results.Json(new{revision=journal.Revision,nodes=nodes.Select(node=>new{node.Id,node.Kind,node.DisplayName,node.Ownership}),
            edges=edges.OrderBy(edge=>edge.Source,StringComparer.Ordinal).ThenBy(edge=>edge.Target,StringComparer.Ordinal)
                .ThenBy(edge=>edge.Role,StringComparer.Ordinal).ThenBy(edge=>edge.Field,StringComparer.Ordinal)
                .Select(edge=>new{edge.Source,edge.Target,relation=edge.Role,field=edge.Field})});
    }
    IResult History(Session session,long? before,int? limit)
    {
        if(!integrated||!FullRole(session.Role))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new {error="Stored state uncertain"});
        if(before is <=0||limit is <1 or >20)return Results.BadRequest(new {error="History page out of range"});
        var rows=journal.RecentHistory(before,limit??10);
        // Never return a partial transaction or the values of a target
        // without current read authority (including archived targets).
        var visible=rows.Where(row=>row.Changes.All(change=>(projectConfig?.IsTarget(change.Target)==true||projectConfig?.IsImport(change.Target)==true)||session.Role.Read.Contains(change.Target.ObjectId)&&CanReadField(session.Role,change.Target)));
        var entries=visible.Select(row=>new {
            row.Revision,row.Author,workerOrigin=row.WorkerOrigin is { } origin?new{origin.Task,origin.Worker,origin.Helper}:null,timestamp=(string?)null,
            changes=row.Changes.Take(32).Select(change=>HistoryChange(change)).ToArray(),
            totalChanges=row.Changes.Length
        }).ToArray();
        long? next=rows.Length>0&&journal.OldestHistoryRevision is long oldest&&rows[^1].Revision>oldest?rows[^1].Revision:null;
        return Results.Json(new {entries,nextBefore=next,oldestRetained=journal.OldestHistoryRevision,
            historyTruncated=journal.OldestHistoryRevision is >1,omittedUnauthorized=rows.Length-entries.Length});
    }
    object HistoryChange(RevisionHistoryChange change)
    {
        string id=change.Target.ObjectId,field=change.Target.FieldId;
        string subject=id.Split("::").Last();
        string label=field;
        bool presence=false;
        if(blueprints.FindScope(id)?.ViewTarget.FieldId==field&&change.After.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {label="복합 셀 · "+field;presence=true;}
        else if(field.StartsWith("node:",StringComparison.Ordinal))label="셀 본문 · "+field[5..].Replace("/"," / ");
        else if(field.StartsWith("body:",StringComparison.Ordinal))label=field=="body:common"?"공통 C# 본문":"타깃 C# 본문 · "+field[5..];
        else if(field.StartsWith("cell:presence:",StringComparison.Ordinal)){label="셀 · "+field["cell:presence:".Length..];presence=true;}
        else if(field=="$serial-group"){label="부수 효과 셀 그룹";presence=true;}
        else if(field.StartsWith("insert:",StringComparison.Ordinal))label="셀 삽입 · "+field[7..];
        else if(field.StartsWith("pair:create:",StringComparison.Ordinal))label="스키마 및 객체 생성 · "+field["pair:create:".Length..].Replace(":"," / ");
        else if(field.StartsWith("kind:create:",StringComparison.Ordinal))label="Kind 생성 · "+field.Split(':').Last();
        else if(field==KindAuthoring.Members)label="Kind 멤버 정의";
        else if(field.StartsWith("semantic:create:",StringComparison.Ordinal))label="선언 생성 · "+field.Split(':').Last();
        else if(field.StartsWith("view:create:",StringComparison.Ordinal))label="View 생성 · "+field["view:create:".Length..];
        else if(field==ProjectConfiguration.Field){subject="프로젝트";label="호스트 팩 / 타깃 설정";}
        else if(field==ProjectConfiguration.ImportField){subject="프로젝트";label="호스트 로컬 팩 승인";}
        else if(field==NativeViewSettings.Field)label="View 설정";
        else if(field==NativeViewSettings.TargetField)label="View 연결 객체";
        else if(field==NativeViewSettings.Presence){label="View 삭제 / Undo";presence=true;}
        else if(field==SemanticDeclarationCreation.Description)label="설명";
        else if(field==SemanticDeclarationCreation.Folder)label="분류 위치";
        else if(field==SemanticDeclarationCreation.Parent)label="상속 부모";
        else if(field==SchemaParentCatalog.Field)label="스키마 상속 부모";
        else if(SchemaParentCatalog.IsValue(change.Target))label="상속 필드 값 · "+field.Split(':').Last();
        else if(typedData?.IsPath(change.Target)==true)label="독립 멤버 · "+typedData.PathCaption(change.Target);
        else if(typedData?.IsGroup(change.Target)==true)label="전체 구조 기준 / 하위 변경 별도 표시 · "+typedData.Find(change.Target)!.Field;
        else if(field.StartsWith(TypedDataCatalog.DefaultPrefix,StringComparison.Ordinal))label="스키마 기본값 · "+field[TypedDataCatalog.DefaultPrefix.Length..];
        else if(field.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal))label="구조 값 / 오버라이드 · "+field[TypedDataCatalog.Prefix.Length..];
        else if(field==SemanticDeclarationCreation.Presence){label="선언 전체 (삭제/Undo)";presence=true;}
        else if(SemanticDeclarationCreation.IsRelation(change.Target)){label=SemanticDeclarationCreation.RelationKind(change.Target)+" · "+SemanticDeclarationCreation.RelationDestination(change.Target);presence=true;}
        else if(field.StartsWith("function:create",StringComparison.Ordinal))label="함수 생성 · "+field.Split(':').Last();
        else if(field.StartsWith("schema:field:",StringComparison.Ordinal))label="스키마 필드 추가 · "+field[13..].Replace(":"," / ");
        else if(field.StartsWith("schema:remove:",StringComparison.Ordinal))label="스키마 필드 삭제 · "+field[14..].Replace(":"," / ");
        else if(field.StartsWith("schema:restore:",StringComparison.Ordinal))label="스키마 필드 복원 · "+field[15..].Replace(":"," / ");
        else if(field.StartsWith("object:presence:",StringComparison.Ordinal)){label="객체 · "+field.Split(':').Last();presence=true;}
        else if(field.StartsWith("reuse:create:",StringComparison.Ordinal))label="객체 생성 · "+field["reuse:create:".Length..].Replace(":"," / ");
        else if(field.StartsWith("import:",StringComparison.Ordinal))label="함수 연결 · "+field[7..];
        else if(field=="$contract")label="함수 계약";
        else if(field=="$declaration")label="선언 등록 (내부 기록)";
        else if(field=="$schema-state")label="스키마 상태 (내부 기록)";
        else if(field=="$graph")label="그래프 구조";
        else if(field.StartsWith("$removed:",StringComparison.Ordinal)||field=="$object-archive")label="복구 데이터 (내부 기록)";
        return new {subject,id,label,field,beforeRecorded=change.Before is not null,
            before=change.Before is { } prior?HistoryPreview(prior.Value,presence,field):null,
            after=HistoryPreview(change.After.Value,presence,field)};
    }
    static string HistoryPreview(JsonElement value,bool presence,string field)
    {
        if(field==ProjectConfiguration.ImportField)return JsonSerializer.Serialize(new{
            name=value.GetProperty("namespace"),version=value.GetProperty("version"),digest=value.GetProperty("digest")});
        string text=presence&&value.ValueKind is JsonValueKind.True or JsonValueKind.False?
            (value.GetBoolean()?"포함":"제거"):value.ValueKind==JsonValueKind.String&&(field.StartsWith("body:",StringComparison.Ordinal)||field.StartsWith("node:",StringComparison.Ordinal))?value.GetString()!:value.GetRawText();
        // Preview is deliberately bounded; exact full text remains in the
        // authorized editor/confirmed record, not a large history response.
        return text.Length<=512?text:text[..512]+"… (미리보기)";
    }

    bool ChatAllowed(Session session)=>collaboration is {Available:true}&&FullRole(session.Role);
    IResult ChatSend(Session session,ChatRequest request)
    {
        if(!ChatAllowed(session))return Results.StatusCode(403);
        if(request.Id is null||request.Text is null)return Results.BadRequest();
        try
        {
            // Idempotent retry only within the observing session. An
            // earlier session's ID is not a guest archive lookup.
            if(collaboration!.FindMessage(request.Id) is not null&&!session.ChatSeen.Contains(request.Id))
                return Results.Conflict(new{error="Chat request unavailable"});
            var message=collaboration.Append(session.Role.Name,request.Id,request.Text,request.Attachment,out bool fresh);
            session.ChatSeen.Add(message.Id);
            if(fresh)
                foreach(var recipient in sessions.Values.Where(other=>other!=session&&ChatAllowed(other)))
                {
                    recipient.ChatPending.Enqueue(message.Id);
                    while(recipient.ChatPending.Count>128)recipient.ChatPending.Dequeue();
                }
            return Results.Json(LocalCollaborationLedger.Projection(message));
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException)
        {return Results.Conflict(new{error="Chat record not confirmed; input retained"});}
    }
    IResult ChatHistory(Session session,int? before)
    {
        if(!ChatAllowed(session)||session.Role.Participant)return Results.StatusCode(403);
        try{return Results.Json(collaboration!.History(before));}
        catch(ArgumentException){return Results.BadRequest();}
    }
    IResult ChatFile(Session session,string id)
    {
        if(!ChatAllowed(session)||session.Role.Participant&&!session.ChatSeen.Contains(id))return Results.StatusCode(403);
        return collaboration!.FindMessage(id)?.File is { } attachment?
            Results.File(attachment.Bytes,"application/octet-stream",fileDownloadName:attachment.Name):Results.NotFound();
    }
    bool YogiAllowed(Session session)=>integrated&&session.Local&&ChatAllowed(session);
    bool YogiTarget(Role role,string id)
    {
        if(!FullRole(role)||!role.Read.Contains(id)||!CatalogContains(id))return false;
        var entry=Describe(role,id);
        return entry.Ownership=="local"&&!entry.Kind.StartsWith("retired-",StringComparison.Ordinal);
    }
    bool YogiTargets(Session session,string[]? ids)=>YogiAllowed(session)&&ids is {Length:>0 and <=16}&&
        ids.All(id=>id is {Length:>0 and <=512}&&YogiTarget(session.Role,id))&&
        ids.Distinct(StringComparer.Ordinal).Count()==ids.Length&&ids.Select(PackPaths.Namespace).Distinct(StringComparer.Ordinal).Count()==1;
    Session[] YogiRecipients(Session author,string[] ids)=>sessions.Values.Where(recipient=>recipient.Role.Name!=author.Role.Name&&
        YogiAllowed(recipient)&&ids.All(id=>YogiTarget(recipient.Role,id))).ToArray();
    IResult YogiPrepare(Session author,NativeYogiDelivery.Prepare request)
    {
        if(!YogiTargets(author,request.Targets))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Confirmed state unavailable"});
        return Results.Json(new{revision=journal.Revision,recipients=YogiRecipients(author,request.Targets).Select(s=>s.Role.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()});
    }
    bool YogiView(Session session,NativeYogiDelivery.Record record)=>YogiAllowed(session)&&
        (record.Author==session.Role.Name||record.Recipient==session.Role.Name)&&
        (!session.Role.Participant||session.YogiSeen.Contains(record.Id))&&
        NativeYogiDelivery.Targets(record).All(id=>YogiTarget(session.Role,id));
    IResult YogiSend(Session author,NativeYogiDelivery.Request request)
    {
        if(!YogiTargets(author,request.Targets))return Results.StatusCode(403);
        if(request.Id is null||!Guid.TryParseExact(request.Id,"N",out var id)||id==Guid.Empty||request.Text is not {Length:<=4096}||
            string.IsNullOrWhiteSpace(request.Recipient)||request.Recipient.Length>128||
            request.Image is { } image&&(!request.Targets.Contains(image.Id,StringComparer.Ordinal)||image.Width is <1 or >NativeYogiDelivery.MaxDimension||
                image.Height is <1 or >NativeYogiDelivery.MaxDimension||image.Pixels is null||image.Pixels.Length!=image.Width*image.Height*3||!NativeYogiDelivery.Hex(image.Hash)))
            return Results.BadRequest(new{error="Bounded exact Yogi request required"});
        string stage="prepare";
        try
        {
            var requestHash=NativeYogiDelivery.Hash(JsonSerializer.SerializeToUtf8Bytes(request));
            if(collaboration!.FindYogi(request.Id) is { } prior)
                return YogiView(author,prior)&&author.YogiSeen.Contains(prior.Id)&&prior.Author==author.Role.Name&&prior.RequestHash==requestHash?
                    Results.Json(NativeYogiDelivery.Receipt(prior)):Results.Conflict(new{error="Yogi request unavailable"});
            if(journal.IsUncertain||journal.Revision!=request.Revision)return Results.Conflict(new{error="Confirmed revision changed; seal again"});
            var recipients=YogiRecipients(author,request.Targets).Where(s=>s.Role.Name==request.Recipient).ToArray();
            if(recipients.Length==0)return Results.StatusCode(403);
            string project=collaboration.ProjectIdentity,semanticNamespace=PackPaths.Namespace(request.Targets[0]);
            var exact=request.Targets.Select(targetID=>
            {
                var entry=Describe(author.Role,targetID);
                // The reconstructed core's exact confirmed semantic-state
                // digest, not a claim of historic legacy source-file hash.
                var fields=objectFields.GetValueOrDefault(targetID,[]).Select(field=>new RevisionTarget(targetID,field.Name))
                    .Where(journal.Contains).OrderBy(target=>target.FieldId,StringComparer.Ordinal)
                    .Select(target=>new{field=target.FieldId,value=journal.Get(target)}).ToArray();
                var contentHash=NativeYogiDelivery.Hash(JsonSerializer.SerializeToUtf8Bytes(new{entry,fields,revision=journal.Revision}));
                return (object)new{item=Guid.NewGuid().ToString("N"),kind="semantic",id=targetID,elementKind=entry.Kind,
                    revision=journal.Revision,state="clean",metadata=new Dictionary<string,object>(),baseline=project,contentHash};
            }).ToArray();
            stage="native_package";var package=NativeYogiDelivery.Create(project,semanticNamespace,request.Text,exact,request.Image);
            var record=new NativeYogiDelivery.Record(request.Id,author.Role.Name,request.Recipient,DateTime.UtcNow.Ticks,
                semanticNamespace,project,requestHash,package,request.Image?.Id);
            if(NativeYogiDelivery.Failure(record,project) is { } reason)return Results.Conflict(new{error="Yogi package refused; local box retained",code=reason});
            stage="delivery_journal";collaboration.AppendYogi(record);author.YogiSeen.Add(record.Id);
            foreach(var recipient in recipients)
            {recipient.YogiPending.Enqueue(record.Id);while(recipient.YogiPending.Count>64)recipient.YogiPending.Dequeue();}
            return Results.Json(NativeYogiDelivery.Receipt(record));
        }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or FormatException)
        {return Results.Conflict(new{error="Yogi delivery not confirmed; local box retained",code=stage});}
    }
    IResult YogiRead(Session author,string id)
    {
        if(!YogiAllowed(author)||collaboration!.FindYogi(id) is not { } record||!YogiView(author,record))return Results.StatusCode(403);
        return Results.Json(new{receipt=NativeYogiDelivery.Receipt(record),package=record.Package,captureTarget=record.CaptureTarget});
    }
    IResult YogiHistory(Session author)
    {
        if(!YogiAllowed(author)||author.Role.Participant)return Results.StatusCode(403);
        return Results.Json(collaboration!.OwnerYogis().Where(record=>YogiView(author,record)).Select(NativeYogiDelivery.Receipt).ToArray());
    }
    IResult Events(Session session,long after,bool local=false)
    {
        if(after<0||after>session.Cursor||after<session.ReplayFloor)
        {
            ReleaseSession(session);
            return Results.Conflict(new {error="Reconnect required"});
        }
        var events=new List<object>();var eventCursors=new List<long>();
        foreach(var notice in session.Events.Where(e=>e.Cursor>after))
        {
            if(notice.Payload is FieldsCreatedNotice batch)
            {
                var fields=batch.Fields.Where(field=>session.Role.Read.Contains(field.Id)&&CanReadField(session.Role,new(field.Id,field.Field))).ToArray();
                if(fields.Length!=0){events.Add(new FieldsCreatedNotice(batch.Kind,fields));eventCursors.Add(notice.Cursor);}
            }
            else if(session.Role.Read.Contains(notice.Id)){events.Add(notice.Payload);eventCursors.Add(notice.Cursor);}
        }
        if(ChatAllowed(session))
        {
            var chat=new List<object>();
            while(session.ChatPending.TryDequeue(out var id))
                if(collaboration!.FindMessage(id) is { } message){session.ChatSeen.Add(id);chat.Add(LocalCollaborationLedger.Projection(message));}
            var yogi=new List<object>();
            if(local&&YogiAllowed(session))while(session.YogiPending.TryDequeue(out var id))
                if(collaboration!.FindYogi(id) is { } record&&record.Recipient==session.Role.Name&&NativeYogiDelivery.Targets(record).All(target=>YogiTarget(session.Role,target)))
                {session.YogiSeen.Add(id);yogi.Add(NativeYogiDelivery.Receipt(record));}
            return Results.Json(new {cursor=session.Cursor,events,eventCursors,chat,yogi,incidentEpoch=OwnerIncidentRole(session.Role)?(long?)incidentEpoch:null});
        }
        return Results.Json(new {cursor=session.Cursor,events,eventCursors,incidentEpoch=OwnerIncidentRole(session.Role)?(long?)incidentEpoch:null});
    }
    // A call's confirmed graph and marker include its contract identity.
    // Do not admit a call that would disclose an unauthorized declaration
    // to any of the configured roles permitted to view that graph.
    object BindingField(BlueprintInsertion insertion,BlueprintInsertion.Binding binding,bool canWrite)
    {
        var saved=insertion.BindingValue(binding,journal);
        return new {field=binding.Target.FieldId,saved.Version,saved.Value,type=BlueprintInsertion.BindingType,canWrite,
            bindingType=binding.ValueType,caption=binding.LocalId is not null?(binding.Alias?"별칭 원본 · ":"로컬 초기값 · ")+binding.Name:
                binding.Target.FieldId.StartsWith("$set-binding:",StringComparison.Ordinal)?"로컬 설정 · "+binding.Name:binding.Owner is null?"함수 출력 · "+binding.Name:binding.Owner.Key+" · "+binding.Name,
            options=insertion.BindingOptions(binding,journal),guards=insertion.BindingGuards(binding).Select(item=>item.FieldId).ToArray(),
            related=Related(binding.Target).Select(item=>item.FieldId).ToArray()};
    }

    object LocalPresenceField(BlueprintInsertion insertion,RevisionTarget target,bool canWrite)
    {
        var value=insertion.LocalPresenceValue(target,journal);
        return new {field=target.FieldId,value.Version,value.Value,type=BlueprintInsertion.LocalPresenceType,canWrite,related=Related(target).Select(item=>item.FieldId).ToArray()};
    }

    object RelocationField(BlueprintInsertion insertion,bool canWrite)
    {
        var value=insertion.RelocationValue(journal);
        return new {field=BlueprintRelocation.Field,value.Version,value.Value,type=BlueprintRouteEditor.Type,
            canWrite=canWrite&&insertion.RelocationAllowed(journal),active=insertion.Relocation.Active,choices=insertion.RelocationChoices(journal),
            related=Related(insertion.Relocation.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    object RouteField(BlueprintRouteEditor editor,BlueprintRouteEditor.Route route,bool canWrite)
    {
        var value=editor.Value(route,journal);
        return new {field=route.Target.FieldId,value.Version,value.Value,type=BlueprintRouteEditor.Type,canWrite=canWrite&&editor.Available(route.Target),blockedByTransfer=editor.TransferActive&&!editor.Available(route.Target),
            choices=route.Choices,lifecycleNode=route.PropertyNode,previousValue=editor.Previous(route.Target),related=Related(route.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    object EnumField(BlueprintRouteEditor editor,BlueprintRouteEditor.EnumEdit edit,bool canWrite)
    {
        var value=editor.EnumValue(edit,journal);
        return new {field=edit.Target.FieldId,value.Version,value.Value,type=BlueprintRouteEditor.EnumType,canWrite=canWrite&&editor.Available(edit.Target),blockedByTransfer=editor.TransferActive&&!editor.Available(edit.Target),
            previousValue=editor.EnumPrevious(edit,journal),related=Related(edit.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    void PublishFlow(Proposal p,BlueprintRouteEditor editor)
    {
        foreach(var recipient in Viewers(p))
            EmitProposal(recipient,p,new {kind="flow-contract-projected",id=p.Target.ObjectId,
                fields=editor.Routes.Select(route=>RouteField(editor,route,recipient.Role.Write))
                    .Concat(editor.Enums.Select(edit=>EnumField(editor,edit,recipient.Role.Write))).ToArray(),
                activeRoutes=editor.Routes.Select(route=>route.Target.FieldId).ToArray()});
    }

    bool CallVisible(string graph,string feature)=>roles.Values.Where(role=>role.Read.Contains(graph))
        .All(role=>role.Read.Contains(feature));

    bool MayWrite(Session s,RevisionTarget t)=>(semantic?.BlocksNativeEdit(t)!=true||t.FieldId==SemanticDeclarationCreation.Presence)&&
        (t.FieldId!=SemanticDeclarationCreation.Presence||semantic?.NativeMember(t.ObjectId)!=true||semantic.NativeRoot(t.ObjectId))&&blueprints.PropertyChangeAllowed(t)&&(!catalog.ViewSettings.Target(t)||catalog.ViewSettings.CanEdit(t))&&s.Role.Write&&s.Role.Read.Contains(t.ObjectId)&&CanReadField(s.Role,t)&&
        (contracts?.IsAttachment(t)!=true||contracts.CanAttach(t))&&
        (contracts?.CanEdit(t)!=false)&&
        (functions?.IsContractEdit(t)!=true||functions.CanEvolve(t))&&
        (t.FieldId!=FunctionCreation.ContractReorder||blueprints.CanReorder(t))&&
        (semantic?.Retired(t.ObjectId)!=true||t.FieldId==SemanticDeclarationCreation.Presence)&&
        (t.FieldId!=SchemaParentCatalog.Field||schemaParents?.CanEdit(t.ObjectId)==true)&&
        (typedData?.Available(t,journal.Get)!=false)&&
        (t.FieldId!=SemanticDeclarationCreation.Parent||semantic?.CanEditParent(t.ObjectId)==true)&&
        (!SemanticDeclarationCreation.IsRelation(t)||s.Role.Read.Contains(SemanticDeclarationCreation.RelationDestination(t)))&&
        (descriptors.TryGetValue(t,out var field) ? field.Writable && field.Type is not (SchemaAddTarget.CreateType or ObjectCreationSpec.Type) :
            catalog.ViewSettings.Marker(t) is not null||schemaParents?.CanEditValue(t)==true||kinds?.Marker(t) is not null||contracts?.Marker(t) is not null||
            (t.FieldId==SemanticDeclarationCreation.Folder&&semantic?.CanEditFolder(t.ObjectId)==true)||
            semantic?.CanEditRelation(t)==true||(t.FieldId==SemanticDeclarationCreation.Parent&&semantic?.CanEditParent(t.ObjectId)==true)||(t.FieldId==SemanticDeclarationCreation.Presence&&semantic?.CanRetirePotential(t.ObjectId)==true)||blueprints.Find(t) is not null || blueprints.FindCell(t) is not null || blueprints.FindBinding(t) is not null || blueprints.IsLocalCreation(t)||blueprints.IsLocalPresence(t)||blueprints.IsRoute(t)||blueprints.IsRelocation(t)||blueprints.IsEnumEdit(t)||blueprints.IsSerialGroup(t) || functions?.MarkerName(t) is not null || semantic?.Marker(t) is not null || targetBodies?.Available(t,journal)==true || creation?.MarkerName(t) is not null || dynamicSchemas.IsDynamic(t) && (journal.Contains(t) || dynamicSchemas.MayCreate(t)));
    long Version(RevisionTarget target) => creation?.BasisVersion(target,journal) ?? (journal.Contains(target) ? journal.Get(target).Version : 0);
    bool WorkerTargetAllowed(RevisionTarget target)
    {
        var role=roles[Tokens["writerA"]];
        return enrolled&&homeApproval is not null&&!journal.IsUncertain&&role.Read.Contains(target.ObjectId)&&
            ScopedField(target)&&descriptors.TryGetValue(target,out var field)&&field.Writable&&journal.Contains(target)&&
            catalog.Describe(target.ObjectId,objectFields.GetValueOrDefault(target.ObjectId,[]),false,false,false,false).Kind=="object"&&
            MayWrite(new Session("",role),target)&&Basis(target).Length==0&&Affected(target).Length==0;
    }
    internal WorkerScalarTarget CaptureWorkerTarget(string id,string field)
    {
        lock(gate)
        {
            var target=new RevisionTarget(id,field);
            if(!WorkerTargetAllowed(target))throw new InvalidOperationException("Existing local scalar required");
            var saved=journal.Get(target);
            var basis=new WorkerScalarTarget(id,field,descriptors[target].Type,saved.Version,journal.Revision,saved.Value.Clone());
            if(!Valid(target,WorkerScalar.Candidate(basis)))throw new InvalidOperationException("Unsupported scalar result");
            return basis;
        }
    }
    bool WorkerSourceAllowed(RevisionTarget target)=>enrolled&&homeApproval is not null&&!journal.IsUncertain&&
        descriptors.TryGetValue(target,out var field)&&field.Type==AuthoredSourceTarget.Type&&field.Writable&&journal.Contains(target)&&
        MayWrite(new Session("",roles[Tokens["writerA"]]),target)&&Basis(target).Length==0&&Affected(target).Length==0&&
        publicProjection?.WorkerProof(target) is not null;
    internal WorkerScalarTarget CaptureWorkerSource(string id,string field)
    {
        lock(gate)
        {
            var target=new RevisionTarget(id,field);
            if(!WorkerSourceAllowed(target)||publicProjection?.WorkerProof(target) is not { } proof)
                throw new InvalidOperationException("Exact admitted direct integer literal-return source required");
            var saved=journal.Get(target);
            return new(id,field,AuthoredSourceTarget.Type,saved.Version,journal.Revision,saved.Value.Clone(),proof);
        }
    }
    RevisionWorkerDependency[] WorkerCompoundDependencies(RevisionTarget target)=>Basis(target).Concat(Affected(target))
        .Where(item=>item.Id!=target.ObjectId||item.Field!=target.FieldId)
        .Select(item=>new RevisionWorkerDependency(new(item.Id,item.Field),item.Version)).Distinct()
        .OrderBy(item=>item.Target.ObjectId,StringComparer.Ordinal).ThenBy(item=>item.Target.FieldId,StringComparer.Ordinal).ToArray();
    bool WorkerCompoundAllowed(RevisionTarget target)=>enrolled&&homeApproval is not null&&!journal.IsUncertain&&
        blueprints.FindScope(target.ObjectId) is {Compound:{ } group} scope&&group.TargetCell==target.FieldId&&
        JsonNode.DeepEquals(scope.View(journal),group.View(true))&&
        descriptors.TryGetValue(target,out var field)&&field.Type==OverlayCompound.Type&&journal.Contains(target)&&
        journal.Get(target).Value.ValueKind==JsonValueKind.True&&MayWrite(new Session("",roles[Tokens["writerA"]]),target)&&
        WorkerCompoundDependencies(target) is {Length:>0 and <=32} dependencies&&dependencies.All(dep=>dep.Target.ObjectId==target.ObjectId&&journal.Contains(dep.Target)&&journal.Get(dep.Target).Version==dep.Version);
    internal WorkerScalarTarget CaptureWorkerCompound(string id,string field)
    {
        lock(gate)
        {
            var target=new RevisionTarget(id,field);
            if(!WorkerCompoundAllowed(target))throw new InvalidOperationException("Exact existing present native compound with complete child dependency basis required");
            var saved=journal.Get(target);
            return new(id,field,OverlayCompound.Type,saved.Version,journal.Revision,saved.Value.Clone(),Dependencies:WorkerCompoundDependencies(target));
        }
    }
    internal WorkerScalarTarget[] CaptureWorkerGroup(LocalSupervisionHost.WorkerTargetRequest[]? targets)
    {
        lock(gate)
        {
            if(targets is not {Length:>=2 and <=8}||targets.Any(t=>t is null||t.Id is not {Length:>0 and <=512}||t.Field is not {Length:>0 and <=128})||
                targets.Select(t=>(t.Id,t.Field)).Distinct().Count()!=targets.Length)
                throw new InvalidOperationException("Two to eight distinct independently writable scalars required");
            return targets.Select(t=>CaptureWorkerTarget(t.Id,t.Field)).ToArray();
        }
    }
    bool CurrentDelta(WorkerScalarDelta delta)
    {
        var basis=delta.Target;var target=new RevisionTarget(basis.Id,basis.Field);
        bool admitted=basis.Type switch{
            AuthoredSourceTarget.Type=>WorkerSourceAllowed(target)&&basis.Source==publicProjection?.WorkerProof(target)&&basis.Dependencies is null,
            OverlayCompound.Type=>WorkerCompoundAllowed(target)&&basis.Source is null&&basis.Dependencies is not null&&basis.Dependencies.SequenceEqual(WorkerCompoundDependencies(target)),
            _=>WorkerTargetAllowed(target)&&basis.Source is null&&basis.Dependencies is null};
        return admitted&&descriptors[target].Type==basis.Type&&Version(target)==basis.Version&&
            JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)&&Valid(target,delta.After)&&WorkerScalar.ValidDelta(delta);
    }
    bool CurrentWorker(WorkerScalarProposal proposal,WorkerScalarDelta[]? selection=null)=>
        (selection??proposal.Deltas).All(CurrentDelta)&&journal.FindWorker(proposal.Worker) is null;
    RevisionCommit? WorkerReceipt(WorkerScalarProposal proposal)
    {
        var prior=journal.FindWorker(proposal.Worker);
        return prior?.WorkerOrigin is { } origin&&origin.Task==proposal.Task&&origin.Helper==proposal.Helper&&
            (proposal.Delta.Projection is null?origin.Projection is null:origin.Projection is { } projection&&JsonElement.DeepEquals(proposal.Delta.Projection.Value,projection))&&
            (proposal.Delta.Target.Dependencies??[]).SequenceEqual(origin.Dependencies??[])&&
            prior.Changes.Length>0&&prior.Changes.All(change=>proposal.Deltas.Any(delta=>
                change.Target==new RevisionTarget(delta.Target.Id,delta.Target.Field)&&change.BaseVersion==delta.Target.Version&&JsonElement.DeepEquals(change.Value,delta.After)))?prior:null;
    }
    internal long VerifiedWorkerRevision(WorkerScalarProposal proposal)
    {
        lock(gate)
        {
            if(journal.IsUncertain||WorkerReceipt(proposal) is not { } receipt||receipt.Changes.Length!=proposal.Deltas.Length)
                throw new InvalidOperationException("Complete confirmed Worker delta receipt required; partial adoption is not completion");
            return receipt.Revision;
        }
    }
    internal void WithdrawWorkerReviews(string? task,string? refuseConfirmedWorker=null)
    {
        lock(gate)
        {
            if(refuseConfirmedWorker is not null&&journal.FindWorker(refuseConfirmedWorker) is not null)
                throw new InvalidOperationException("Worker delta already confirmed; review its receipt");
            foreach(var review in workerReviews.Values.Where(review=>task is null||review.Proposal.Task==task).ToArray())
            {
                workerReviews.Remove(review.Id);
                foreach(var proposal in proposals.Values.Where(proposal=>proposal.WorkerReview?.Id==review.Id).ToArray())Cancel(proposal);
            }
        }
    }
    internal object ReviewWorker(WorkerScalarProposal proposal,bool approve,int[]? selected=null)
    {
        lock(gate)
        {
            if(selected is not null&&(selected.Length==0||selected.Length>proposal.Deltas.Length||selected.Distinct().Count()!=selected.Length||
                selected.Any(i=>i<0||i>=proposal.Deltas.Length)))throw new InvalidOperationException("Explicit valid independent selection required");
            var selection=(selected??Enumerable.Range(0,proposal.Deltas.Length).ToArray()).Order().Select(i=>proposal.Deltas[i]).ToArray();
            var receipt=WorkerReceipt(proposal);
            bool current=receipt is null&&CurrentWorker(proposal,selection);
            string? review=null;
            if(approve)
            {
                if(!current||proposal.Status!="awaiting-verification")throw new InvalidOperationException("Worker proposal is stale or already confirmed");
                foreach(var expired in workerReviews.Where(pair=>pair.Value.Expires<=Now()).Select(pair=>pair.Key).ToArray())workerReviews.Remove(expired);
                if(workerReviews.Count>=64)throw new InvalidOperationException("Worker review capacity");
                review=Guid.NewGuid().ToString("N");
                workerReviews.Add(review,new(review,proposal,Deadline(300),selection));
            }
            object DescribeDelta(WorkerScalarDelta delta)
            {
                var basis=delta.Target;string subject=basis.Id.Split("::").Last();
                if(CatalogContains(basis.Id))subject=Describe(roles[Tokens["writerA"]],basis.Id).DisplayName??subject;
                return new{target=basis.Id,subject,field=basis.Field,type=basis.Type,version=basis.Version,basisRevision=basis.Revision,before=basis.Before,after=delta.After,
                    current=receipt is null&&CurrentDelta(delta),applied=receipt?.Changes.Any(c=>c.Target==new RevisionTarget(basis.Id,basis.Field))==true};
            }
            if(proposal.Group is not null)return new{proposal.Task,proposal.Worker,proposal.Helper,current,review,confirmedRevision=receipt?.Revision,
                complete=receipt?.Changes.Length==proposal.Deltas.Length,group=true,deltas=(approve?selection:proposal.Deltas).Select(DescribeDelta).ToArray()};
            var basis=proposal.Delta.Target;string subject=basis.Id.Split("::").Last();
            if(CatalogContains(basis.Id))subject=Describe(roles[Tokens["writerA"]],basis.Id).DisplayName??subject;
            object? effect=null;
            var labels=new Dictionary<string,string>(StringComparer.Ordinal);
            if(basis.Dependencies is not null&&blueprints.FindScope(basis.Id)?.Compound is { } compound)
            {
                var before=compound.View(true);var after=compound.View(false);
                var kept=BlueprintTree.Nodes(after).Select(node=>node.Key).ToHashSet(StringComparer.Ordinal);
                var removed=BlueprintTree.Nodes(before).Where(node=>!kept.Contains(node.Key)).ToArray();
                foreach(var node in removed)
                    if(node.Node["intent"]?.ToString() is {Length:>0 and <=160} intent&&!intent.Any(char.IsControl))labels["node:"+node.Key]=intent;
                effect=new{removed=removed.Select(node=>new{id=node.Key,label=labels.GetValueOrDefault("node:"+node.Key)??node.Key}).ToArray(),
                    edgesBefore=before["edges"]!.AsArray().Count,edgesAfter=after["edges"]!.AsArray().Count,retainsSources=true};
            }
            return new{proposal.Task,proposal.Worker,proposal.Helper,target=basis.Id,subject,field=basis.Field,type=basis.Type,
                version=basis.Version,basisRevision=basis.Revision,before=basis.Before,after=proposal.Delta.After,current,confirmedRevision=receipt?.Revision,review,
                projection=proposal.Delta.Projection,dependencies=basis.Dependencies?.Select(dep=>new{id=dep.Target.ObjectId,field=dep.Target.FieldId,version=dep.Version,
                    label=labels.GetValueOrDefault(dep.Target.FieldId)??(dep.Target.FieldId.StartsWith("node:",StringComparison.Ordinal)?dep.Target.FieldId["node:".Length..]:dep.Target.FieldId)}).ToArray(),coupled=basis.Dependencies is not null,effect};
        }
    }
    // Human groups use the original independent scalar / complete typed
    // root plans or an exact closed semantic subtree plan. A structural
    // group is never mixed with arbitrary direct writes.
    bool IndependentTableTarget(Session author,RevisionTarget target)=>
        integrated&&FullRole(author.Role)&&journal.Contains(target)&&
        descriptors.TryGetValue(target,out var field)&&field.Type is "int" or "long" or "float" or "double" or "string" or "bool" or "enum" or "reference"&&
        !target.FieldId.StartsWith('$')&&!dynamicSchemas.IsDynamic(target)&&typedData?.Find(target) is null&&
        !SemanticDeclarationCreation.IsMetadata(target)&&!catalog.ViewSettings.Target(target)&&
        catalog.Describe(target.ObjectId,objectFields.GetValueOrDefault(target.ObjectId,[]),false,false,false,false).Kind=="object"&&
        MayWrite(author,target)&&creation?.BlockReason(target,journal) is null&&creation?.Available(target,journal)!=false&&
        Basis(target).Length==0&&Affected(target).Length==0;
    bool TableRootTarget(Session author,RevisionTarget target)=>
        integrated&&FullRole(author.Role)&&journal.Contains(target)&&typedData?.IsGroup(target)==true&&
        typedData.Find(target) is {IsDefault:false,RawRoot:false}&&descriptors.TryGetValue(target,out var field)&&
        field.Type==TypedDataCatalog.Type&&MayWrite(author,target)&&creation?.Available(target,journal)!=false&&
        catalog.Describe(target.ObjectId,objectFields.GetValueOrDefault(target.ObjectId,[]),false,false,false,false).Kind=="object"&&
        Basis(target).All(item=>CanReadField(author.Role,new(item.Id,item.Field))&&journal.Contains(new(item.Id,item.Field)));
    bool TableGroupRoot(TargetBasis[] group)=>group.Any(item=>typedData?.IsGroup(new(item.Id,item.Field))==true);
    TargetBasis[] TableGroupBasis(TargetBasis[] group)=>group.Where(item=>typedData?.IsGroup(new(item.Id,item.Field))==true)
        .SelectMany(item=>Basis(new(item.Id,item.Field))).ToArray();
    bool CurrentTableTarget(Session author,RevisionTarget target,bool containsRoot)=>typedData?.IsGroup(target)==true?
        TableRootTarget(author,target):IndependentTableTarget(author,target)&&(!containsRoot||typedData?.MixedScalar(target)==true);
    object NativeGroupPresence(Session session,string id)
    {
        var target=new RevisionTarget(id,SemanticDeclarationCreation.Presence);
        var saved=journal.Contains(target)?journal.Get(target):new RevisionValue(0,JsonSerializer.SerializeToElement(true));
        return new{saved.Version,saved.Value,type="bool",canWrite=session.Role.Write&&semantic!.NativeRoot(id),graph=(object?)null};
    }
    bool StructuralTargets(TargetBasis[] group)=>SemanticDeclarationCreation.GroupShape(group.Select(item=>new RevisionTarget(item.Id,item.Field)));
    GroupUndoPlan? StructuralPlan(Session author,string root)
    {
        if(journal.IsUncertain||!integrated||!FullRole(author.Role)||!author.Role.Write||semantic?.BundlePlan(root) is not { } plan||
            plan.Restore&&plan.Author!=author.Role.Name)return null;
        var scope=plan.Targets.ToHashSet();
        var targets=plan.Targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,Version(t))).ToArray();
        var basis=plan.Targets.Where(t=>t.FieldId==SemanticDeclarationCreation.Presence)
            .SelectMany(t=>Affected(t)).Where(item=>!scope.Contains(new(item.Id,item.Field))).Distinct()
            .OrderBy(item=>item.Id,StringComparer.Ordinal).ThenBy(item=>item.Field,StringComparer.Ordinal).ToArray();
        if(targets.Length+basis.Length>64||targets.Concat(basis).Any(t=>!CanReceive(author.Role,new(t.Id,t.Field))))return null;
        return new(targets,basis,plan.Targets.Select(t=>new RevisionChange(t,Version(t),JsonSerializer.SerializeToElement(plan.Restore))).ToArray());
    }
    IResult SemanticGroupPlan(Session author,string id)
    {
        if(!FullRole(author.Role)||!author.Role.Write||!author.Role.Read.Contains(id))return Results.StatusCode(403);
        if(StructuralPlan(author,id) is not { } plan)
        {
            if(semantic?.NativeBlocker(id) is { } blocked)
            {
                var visible=blocked.Ids.Where(author.Role.Read.Contains).ToArray();
                string names=string.Join(", ",visible.Take(16).Select(subject=>Describe(author.Role,subject).DisplayName??subject.Split("::")[^1]));
                string reason=blocked.Code switch
                {
                    "native_active_view"=>"Confirmed View still uses a member",
                    "native_member_retired"=>"Restore independently retired consumers first",
                    "native_manifest_root"=>"Project entry, always, target or command anchor cannot be removed",
                    "native_reference_in_use"=>"Confirmed native reference still uses a member",
                    _=>"Native contract or declaration is referenced outside the group"
                };
                return Results.Conflict(new{error=reason+(names.Length>0?": "+names:"")+(visible.Length>16?" …":""),code=blocked.Code,
                    blockers=visible.Take(64).ToArray(),blockerCount=visible.Length});
            }
            return Results.Conflict(new{error="No exact eligible contained declaration group",code="semantic_dependency"});
        }
        return Results.Json(new{targets=plan.Targets,basis=plan.Basis,undoRevision=semantic!.BundlePlan(id)!.Value.UndoRevision,
            values=plan.Inverse.Select(c=>c.Value).ToArray()});
    }
    bool CurrentTableGroup(Session author,TargetBasis[] group,TargetBasis[] basis)=>
        StructuralTargets(group)?StructuralPlan(author,group[0].Id) is { } structural&&structural.Targets.SequenceEqual(group)&&structural.Basis.SequenceEqual(basis):
        !journal.IsUncertain&&group.Length+basis.Length<=64&&
        (!TableGroupRoot(group)||group.Select(item=>item.Id).Distinct(StringComparer.Ordinal).Count()==group.Length)&&
        group.All(item=>CurrentTableTarget(author,new(item.Id,item.Field),TableGroupRoot(group))&&Version(new(item.Id,item.Field))==item.Version)&&
        TableGroupBasis(group).SequenceEqual(basis)&&
        group.Concat(basis).Select(item=>new RevisionTarget(item.Id,item.Field)).Distinct().Count()==group.Length+basis.Length;
    // Exact journal plans contain root and its derived member changes.
    // Exclude only those known derived members, retaining direct fields.
    RevisionChange[] TablePrimaryChanges(RevisionChange[] changes)
    {
        var members=changes.Where(change=>typedData?.IsGroup(change.Target)==true)
            .SelectMany(change=>typedData!.Related(change.Target)).ToHashSet();
        return changes.Where(change=>!members.Contains(change.Target)).ToArray();
    }
    sealed record GroupUndoPlan(TargetBasis[] Targets,TargetBasis[] Basis,RevisionChange[] Inverse);
    // Reconstruct an inverse from the journal's actual bounded retained
    // history, not from client-supplied prior values. Any intervening
    // affected-target revision invalidates it; unrelated commits do not.
    // Table inverses support only proven scalar or complete native root
    // shapes. A closed semantic subtree uses its separate in-memory
    // accepted-frame index, not a new persisted authority or Worker review.
    GroupUndoPlan? UndoPlan(Session author,long revision)
    {
        if(!integrated||!FullRole(author.Role)||!author.Role.Write||journal.IsUncertain||revision<1)return null;
        // Unlike a table inverse, a retired structural subtree has an
        // exact live archive index reconstructed from its accepted frame.
        // Its members cannot be independently restored or edited.
        if(semantic?.UndoRoot(revision) is { } root)
            return StructuralPlan(author,root);
        var history=journal.RetainedHistorySince(revision);
        if(history is null||history.Length==0||history[0].Revision!=revision||history[^1].Revision!=journal.Revision)return null;
        var entry=history[0];
        if(entry is null||entry.Author!=author.Role.Name||entry.WorkerOrigin is not null||
            entry.Changes.Length is <2 or >64||entry.Changes.Any(change=>change.Before is null))return null;
        var old=entry.Changes.ToDictionary(change=>change.Target);
        bool roots=entry.Changes.Any(change=>typedData?.IsGroup(change.Target)==true);
        var members=entry.Changes.Where(change=>typedData?.IsGroup(change.Target)==true)
            .SelectMany(change=>typedData!.Related(change.Target)).ToHashSet();
        var selected=entry.Changes.Where(change=>!members.Contains(change.Target)).ToArray();
        if(selected.Length<2)return null;
        var targets=selected.Select(change=>new TargetBasis(change.Target.ObjectId,change.Target.FieldId,change.After.Version)).ToArray();
        var basis=TableGroupBasis(targets);
        if(!CurrentTableGroup(author,targets,basis))return null;
        var scope=targets.Concat(basis).Select(item=>new RevisionTarget(item.Id,item.Field)).ToHashSet();
        if(entry.Changes.Any(change=>!scope.Contains(change.Target)||!CanReceive(author.Role,change.Target)||
            journal.Get(change.Target).Version!=change.After.Version||
            !JsonElement.DeepEquals(journal.Get(change.Target).Value,change.After.Value)))return null;
        if(history.Where(item=>item.Revision>revision).Any(item=>item.Changes.Any(change=>scope.Contains(change.Target))))return null;
        if(roots)
        {
            // For a complete native root plan, original raw root bytes
            // alone are not the previous effective value: earlier member
            // deltas must be projected using the original pre-state.
            // Unchanged members are exactly unchanged by the history guard.
            var inverse=selected.Select(change=>new RevisionChange(change.Target,change.After.Version,
                typedData!.IsGroup(change.Target)?typedData.ProjectTransport(change.Target,key=>old.TryGetValue(key,out var prior)?prior.Before!.Value:journal.Get(key).Value):change.Before!.Value)).ToArray();
            return new(targets,basis,inverse);
        }
        return new(targets,basis,selected.Select(change=>new RevisionChange(change.Target,change.After.Version,change.Before!.Value)).ToArray());
    }
    IResult TableUndo(Session author,long revision)
    {
        if(!FullRole(author.Role)||!author.Role.Write)return Results.StatusCode(403);
        if(UndoPlan(author,revision) is not { } plan)return Results.Conflict(new{error="Confirmed group or exact inverse basis unavailable",code="undo_stale"});
        return Results.Json(new{revision,targets=plan.Targets,basis=plan.Basis,
            values=plan.Inverse.Select(change=>change.Value).ToArray()});
    }
    IResult ProposeTableGroup(Session author,ProposeRequest input)
    {
        var group=input.SaveGroup!;
        if(input.WorkerReview is not null||group.Length is <2 or >64||input.Basis?.Length>64||
            group.Any(item=>item is null)||group[0]!=new TargetBasis(input.Id,input.Field,input.Version)||
            group.Select(item=>new RevisionTarget(item.Id,item.Field)).Distinct().Count()!=group.Length)
            return Results.BadRequest(new{error="Exact independent group required"});
        var basis=input.Basis??[];
        if(input.UndoRevision is { } undo&&(UndoPlan(author,undo) is not { } inverse||
            !inverse.Targets.SequenceEqual(group)||!inverse.Basis.SequenceEqual(basis)))
            return Results.Conflict(new{error="Confirmed group or exact inverse basis unavailable",code="undo_stale"});
        if(!CurrentTableGroup(author,group,basis))return Results.Conflict(new{error="Unavailable/stale group dependency; all drafts retained",code="stale_revision"});
        if(StructuralTargets(group)&&semantic?.BundlePlan(group[0].Id)?.UndoRevision!=input.UndoRevision)
            return Results.Conflict(new{error="Exact structural inverse required",code="undo_stale"});
        var keys=group.Concat(basis).Select(item=>new RevisionTarget(item.Id,item.Field)).ToArray();
        if(keys.Any(key=>pending.ContainsKey(key)||pending.Keys.Any(other=>Related(other).Contains(key)||
                creation?.Overlaps(key,other)==true||reservations.Overlaps(key,other)||functions?.Overlaps(key,other)==true||semantic?.Overlaps(key,other)==true)||
                proposals.Values.Any(other=>other.Affected.Any(item=>item.Id==key.ObjectId&&item.Field==key.FieldId))))
            return Results.Conflict(new{error="Active target conflict",code="active_target_conflict"});
        // Authorized partial readers receive only their post-commit changes;
        // a partial writer cannot negotiate a group without disclosing IDs.
        if(sessions.Values.Any(s=>s.Role.Write&&keys.Any(key=>CanReceive(s.Role,key))&&
                (!FullRole(s.Role)||!keys.All(key=>CanReceive(s.Role,key)))))
            return Results.Conflict(new{error="Group spans different authorizations"});
        var target=keys[0];
        HumanNegotiation? handoff=null;
        if(input.Negotiation is not null)
        {
            if(input.UndoRevision is not null||!negotiations.TryGetValue(input.Negotiation,out handoff)||
                !handoff.Group||!handoff.Targets.SequenceEqual(group)||!handoff.Basis.SequenceEqual(basis)||
                !HandoffAvailable(handoff,author))
                return Results.Conflict(new{error="Exact current negotiated group unavailable",code="negotiation_stale"});
        }
        var p=new Proposal(Guid.NewGuid().ToString("N"),target,input.Version,author,
            sessions.Values.Where(s=>s!=author&&s.Role.Write&&FullRole(s.Role)&&keys.All(key=>CanReceive(s.Role,key))),
            basis,group.Skip(1).ToArray(),saveGroup:group,undoRevision:input.UndoRevision,negotiationId:handoff?.Id);
        proposals.Add(p.Id,p);foreach(var key in keys)pending.Add(key,p.Id);
        if(handoff is not null){ArchiveNegotiation(handoff,p.Id);handoff.State="proposed";NotifyNegotiation(handoff);}
        foreach(var recipient in Viewers(p).Where(s=>s!=author))
            EmitProposal(recipient,p,Metadata(p,"proposal",p.Awaiting.Contains(recipient.Id)));
        if(p.Awaiting.Count==0)Ready(p);
        return Results.Json(new{proposal=p.Id,ready=p.Awaiting.Count==0});
    }
    IResult Propose(Session author,ProposeRequest input)
    {
        if(input.SaveGroup is not null)return ProposeTableGroup(author,input);
        if(input.UndoRevision is not null)return Results.BadRequest(new{error="Undo requires a native group"});
        var target=new RevisionTarget(input.Id,input.Field);
        if(author.Role.Write&&CanReceive(author.Role,target)&&target.FieldId==SemanticDeclarationCreation.Presence&&(semantic?.GroupedRetired(target.ObjectId)==true||semantic?.NativeMember(target.ObjectId)==true))
            return Results.Conflict(new{error="Use the exact native declaration group command from its root",code="semantic_group_restore"});
        if(author.Role.Write&&CanReceive(author.Role,target)&&semantic?.BlocksNativeEdit(target)==true)
            return Results.Conflict(new{error="Restore the complete native declaration group before editing",code="semantic_group_restore"});
        if(author.Role.Write&&CanReceive(author.Role,target)&&!blueprints.PropertyChangeAllowed(target))
            return Results.Conflict(new{error="Native property contract requires explicit dependency migration; current inputs retained",code="property_contract_migration_required"});
        if(!MayWrite(author,target))return Results.StatusCode(403);
        if(journal.IsUncertain)
            return Results.Conflict(new {error="Journal blocked; restart required",code="journal_uncertain"});
        if(schemaParents?.IsTarget(target)==true&&schemaParents.HasPopulated(target.ObjectId))
            return Results.Conflict(new {error="Clear confirmed inherited optional values before changing ancestry",code="schema_value_present"});
        if(creation?.BlockReason(target,journal) is { } blocked)
            return Results.Conflict(new {error=blocked=="unverified_consumers"?"Schema consumer set cannot be verified":blocked=="reference_in_use"?"Confirmed references must be removed or retargeted first":blocked=="reference_unverified"?"Cannot prove field has no authored or external references":blocked=="pending_field_undo"?"Restore removed fields before changing consumers":blocked=="pending_object_undo"?"Restore deleted objects before changing schema fields":"Unavailable declaration",code=blocked});
        if(!reservations.Available(target,journal.Contains))return Results.Conflict(new {error="Declaration name already claimed",code="stale_revision"});
        if(functions?.Available(target,journal)==false)return Results.Conflict(new {error="Function declaration or import already exists",code="stale_revision"});
        if(blueprints.MixedTopologyBlocked(target))
            return Results.Conflict(new {error="Active relocation requires grouped Undo before this mixed structural edit; draft retained",code="mixed_topology_active"});
        if(blueprints.Available(target,journal)==false)
            return Results.Conflict(new {error="Cell or adjacent execution position unavailable",
                code=blueprints.Find(target) is not null&&journal.Contains(target)?"stale_revision":"cell_unavailable"});
        if(Version(target)!=input.Version || creation?.MarkerName(target) is { } key && !creation.IsEvolution(key) && input.Version!=0)
            return Results.Conflict(new {error="Stale target revision",code="stale_revision"});
        if(schemaAdds.ContainsKey(target) && journal.Get(target).Value.ValueKind != JsonValueKind.Null)
            return Results.Conflict(new {error="Schema addition slot is already confirmed",code="schema_slot_used"});
        if(!blueprints.CompoundAvailable(target, journal.Get))
            return Results.Conflict(new {error="Compound is removed; source is retained",code="compound_removed"});
        var basis = Basis(target);
        if(!basis.SequenceEqual(input.Basis ?? []))
            return Results.Conflict(new {error="Stale structural dependency revision",code="stale_revision"});
        WorkerScalarReview? review=null;
        if(input.WorkerReview is not null)
        {
            if(author.Role.Name!="owner"||author.Role.Participant||!workerReviews.TryGetValue(input.WorkerReview,out review)||
                review.Expires<=Now()||review.First.Target.Id!=input.Id||review.First.Target.Field!=input.Field||
                review.First.Target.Version!=input.Version||!CurrentWorker(review.Proposal,review.Deltas))
                return Results.Conflict(new{error="Worker review unavailable"});
        }
        var affected=review?.Proposal.Group is not null?review.Deltas.Skip(1).Select(d=>new TargetBasis(d.Target.Id,d.Target.Field,d.Target.Version)).ToArray():Affected(target);
        if(pending.ContainsKey(target) || Related(target).Any(pending.ContainsKey) || pending.Keys.Any(other=>blueprints.RelocationConflict(target,other)) ||
            creation is {Pair:true} && pending.Keys.Any(other=>creation.Overlaps(target,other)) ||
            pending.Keys.Any(other=>reservations.Overlaps(target,other)||functions?.Overlaps(target,other)==true||semantic?.Overlaps(target,other)==true) ||
            affected.Any(item=>pending.ContainsKey(new(item.Id,item.Field))) ||
            proposals.Values.Any(other=>other.Affected.Any(item=>item.Id==target.ObjectId&&item.Field==target.FieldId)||
                (review?.Proposal.Group is not null||other.WorkerReview?.Proposal.Group is not null)&&
                affected.Any(item=>other.Affected.Any(o=>item.Id==o.Id&&item.Field==o.Field))))
            return Results.Conflict(new {error="Choose approval or rebuttal on the open proposal",code="active_target_conflict"});
        HumanNegotiation? handoff=null;
        if(input.Negotiation is not null)
        {
            if(input.WorkerReview is not null||!negotiations.TryGetValue(input.Negotiation,out handoff)||
                handoff.Group||handoff.Target!=target||handoff.Version!=input.Version||!HandoffAvailable(handoff,author))
                return Results.Conflict(new{error="Exact current negotiated handoff unavailable",code="negotiation_stale"});
        }
        var p=new Proposal(Guid.NewGuid().ToString("N"),target,input.Version,author,
            Viewers(target,affected).Where(s=>s!=author&&s.Role.Write),basis,affected,review,negotiationId:handoff?.Id);
        proposals.Add(p.Id,p);pending.Add(target,p.Id);
        if(handoff is not null){ArchiveNegotiation(handoff,p.Id);handoff.State="proposed";NotifyNegotiation(handoff);}
        foreach(var recipient in Viewers(p).Where(s=>s!=author))
            EmitProposal(recipient,p,Metadata(p,"proposal",p.Awaiting.Contains(recipient.Id)));
        if(p.Awaiting.Count==0)Ready(p);
        return Results.Json(new {proposal=p.Id,ready=p.Awaiting.Count==0});
    }
    bool Match(Proposal p,string id,string field,long version)=>
        p.Target==new RevisionTarget(id,field)&&p.Version==version&&(p.SaveGroup is { } group?CurrentTableGroup(p.Author,group,p.Basis)&&(p.UndoRevision is not { } undo||UndoPlan(p.Author,undo) is { } inverse&&inverse.Targets.SequenceEqual(group)&&inverse.Basis.SequenceEqual(p.Basis)):Version(p.Target)==version && semantic?.BlocksNativeEdit(p.Target)!=true && reservations.Available(p.Target,journal.Contains) && functions?.Available(p.Target,journal)!=false && blueprints.Available(p.Target,journal)!=false && creation?.Available(p.Target,journal)!=false &&
        blueprints.CompoundAvailable(p.Target, journal.Get) && Basis(p.Target).SequenceEqual(p.Basis) &&
        (p.WorkerReview?.Proposal.Group is not null?workerReviews.ContainsKey(p.WorkerReview.Id)&&CurrentWorker(p.WorkerReview.Proposal,p.WorkerReview.Deltas):Affected(p.Target).SequenceEqual(p.Affected)) &&
        (!schemaAdds.ContainsKey(p.Target) || journal.Get(p.Target).Value.ValueKind == JsonValueKind.Null));
    // The first implemented transfer is an existing, independent primitive
    // scalar. Structural and Worker-review proposals retain their existing
    // atomic rejection and review boundary; no invented authority.
    bool NegotiableScalar(RevisionTarget target)=>integrated&&journal.Contains(target)&&
        descriptors.TryGetValue(target,out var field)&&field.Writable&&field.Type is "int" or "string" or "bool"&&
        field.EnumId is null&&field.ReferenceSchema is null&&field.ReferenceKind is null&&
        Basis(target).Length==0&&Affected(target).Length==0;
    bool NegotiationAuthorized(HumanNegotiation c,Session session)=>FullRole(session.Role)&&session.Role.Write&&
        c.AllTargets.All(item=>CanReceive(session.Role,new(item.Id,item.Field)));
    bool NegotiationVisible(HumanNegotiation c,Session session)=>NegotiationAuthorized(c,session)&&
        (c.Members.GetValueOrDefault(session.Role.Name)==session||c.Invited.GetValueOrDefault(session.Id)==session);
    bool NegotiationCurrent(HumanNegotiation c)
    {
        if(c.Terminal||c.State=="proposed"||journal.IsUncertain)return false;
        var parties=c.Members.Values.Concat(c.Invited.Values);
        return parties.All(s=>sessions.GetValueOrDefault(s.Id)==s&&NegotiationAuthorized(c,s)&&
            (c.Group?CurrentTableGroup(s,c.Targets,c.Basis):
                Version(c.Target)==c.Version&&NegotiableScalar(c.Target)&&MayWrite(s,c.Target)));
    }
    bool HandoffAvailable(HumanNegotiation c,Session author)=>c.State=="agreed"&&c.Winner==author.Role.Name&&
        c.Members.GetValueOrDefault(author.Role.Name)==author&&NegotiationCurrent(c);
    void ObserveNegotiation(HumanNegotiation c)
    {
        if(!c.Terminal&&c.State!="proposed"&&!NegotiationCurrent(c)){c.State="stale";NotifyNegotiation(c);}
    }
    void NotifyNegotiation(HumanNegotiation c)
    {
        foreach(var s in c.Members.Values.Concat(c.Invited.Values).Distinct())
            if(sessions.ContainsKey(s.Id)&&NegotiationVisible(c,s))
                Enqueue(s,c.Target,new{kind="negotiation",id=c.Target.ObjectId,field=c.Target.FieldId,version=c.Version,
                    @case=c.Id,invited=c.Invited.ContainsKey(s.Id),state=c.State});
    }
    void OpenNegotiation(Proposal p,Session voter,long observedAt)
    {
        if(p.WorkerReview is not null||p.UndoRevision is not null||
           (p.SaveGroup is { } group?!CurrentTableGroup(p.Author,group,p.Basis)||!CurrentTableGroup(voter,group,p.Basis):
            p.Basis.Length!=0||p.Affected.Length!=0||!NegotiableScalar(p.Target))||
           p.Author.Role.Name==voter.Role.Name||
           !FullRole(p.Author.Role)||!FullRole(voter.Role))return;
        if(negotiations.Count>=64)
        {
            foreach(var old in negotiations.Values)ObserveNegotiation(old);
            var oldCase=negotiations.Values.Where(c=>c.Terminal).OrderBy(c=>c.ObservedAt).FirstOrDefault();
            if(oldCase is null)return; // Existing safe veto still succeeds.
            negotiations.Remove(oldCase.Id);
        }
        var c=new HumanNegotiation(p,voter,observedAt);
        foreach(var s in sessions.Values.Where(s=>p.Awaiting.Contains(s.Id)&&NegotiationAuthorized(c,s)&&
                    !c.Members.ContainsKey(s.Role.Name)))
            c.Invited.Add(s.Id,s);
        negotiations.Add(c.Id,c);
        NotifyNegotiation(c);
    }
    bool JoinOrPass(HumanNegotiation c,Session member,bool join)
    {
        if(c.State!="open"||!NegotiationVisible(c,member)||!NegotiationCurrent(c)||!c.Invited.Remove(member.Id))return false;
        if(join&&!c.Members.ContainsKey(member.Role.Name))
        {
            c.Members.Add(member.Role.Name,member);
            // A second tab of an already participating person is not
            // another contestant. Neither identity gains new authority.
            foreach(var twin in c.Invited.Values.Where(s=>s.Role.Name==member.Role.Name).ToArray())c.Invited.Remove(twin.Id);
        }
        c.Choices.Clear(); // Membership first, then explicit common choice.
        if(join)ArchiveNegotiation(c,null);
        NotifyNegotiation(c);return true;
    }
    void FinishNegotiation(Proposal p,long? revision)
    {
        if(p.NegotiationId is not null&&negotiations.TryGetValue(p.NegotiationId,out var c)&&c.State=="proposed")
        {c.State=revision.HasValue?"committed":"cancelled";c.ConfirmedRevision=revision;NotifyNegotiation(c);}
    }
    bool OwnerIncidentRole(Role role)=>homeApproval is not null&&workspaceKey is not null&&
        !role.Participant&&roles.GetValueOrDefault(Tokens["writerA"])==role;
    LocalIncidentLedger? IncidentArchive(bool create)
    {
        if(homeApproval is null||workspaceKey is null||incidentUncertain)return null;
        directory.VerifyDirectory();
        if(incidents is null)
        {
            bool exists=directory.JournalExists(LocalIncidentLedger.Name);
            if(!exists&&!create)return null;
            incidents=new LocalIncidentLedger(directory,!exists,workspaceKey);
        }
        return incidents;
    }
    // A failure of this passive archive must not grant or reject a
    // project write, suppress a veto, or replace the confirmed journal.
    void ArchiveObservation(Action<LocalIncidentLedger> append)
    {
        if(homeApproval is null||incidentUncertain)return;
        try{if(IncidentArchive(true) is { } ledger){append(ledger);incidentEpoch++;}}
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {incidentUncertain=true;incidentEpoch++;}
        catch(Exception e) when(e is InvalidOperationException or ArgumentException or RevisionFrameLimitException)
        {incidentIncomplete=true;incidentEpoch++;}
    }
    internal void RecordJobFailure(string id,long revision,string target,string kind,string[] diagnostics)
    {
        lock(gate)ArchiveObservation(a=>a.RecordJob(new(id,revision,target,kind,diagnostics,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())));
    }
    void ArchiveVeto(Proposal p,Session voter,long observedAt)
    {
        if(p.Author.Role.Name==voter.Role.Name||(!OwnerIncidentRole(p.Author.Role)&&!OwnerIncidentRole(voter.Role)))return;
        var targets=p.SaveGroup??[new(p.Target.ObjectId,p.Target.FieldId,p.Version)];
        var basis=p.SaveGroup is not null?p.Basis:p.Basis.Concat(p.Affected)
            .Where(t=>!targets.Contains(t)).Distinct().ToArray();
        var row=new LocalIncidentLedger.Case(p.Id,p.Author.Role.Name,voter.Role.Name,targets,basis,[p.Author.Role.Name,voter.Role.Name],observedAt);
        ArchiveObservation(a=>a.RecordCase(row));
    }
    void ArchiveNegotiation(HumanNegotiation c,string? continuation)
    {
        if(!c.Members.Values.Any(s=>OwnerIncidentRole(s.Role)))return;
        ArchiveObservation(a=>{
            var row=new LocalIncidentLedger.Case(c.Id,c.OriginAuthor,c.OriginResponder,c.Targets,c.Basis,c.Members.Keys.ToArray(),c.ObservedAt);
            a.RecordCase(row);
            if(continuation is not null)a.RecordCase(row with{Continuation=continuation,Winner=c.Winner});
        });
    }
    (object[] Jobs,LocalIncidentLedger.Case[] Cases) ReadIncidents(Session viewer)
    {
        if(!OwnerIncidentRole(viewer.Role))return([],[]);
        try{
            if(IncidentArchive(false) is not { } archive)return([],[]);
            return(archive.Jobs(),archive.Cases().Where(c=>c.Targets.Concat(c.Basis).All(t=>CanReceive(viewer.Role,new(t.Id,t.Field)))).ToArray());
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException or ArgumentException)
        {incidentUncertain=true;incidentEpoch++;return([],[]);}
    }
    long? ArchivedRevision(LocalIncidentLedger.Case c)
    {
        if(journal.IsUncertain||!Guid.TryParseExact(c.Continuation,"N",out var id)||journal.Find(id) is not { } commit||
            commit.WorkerOrigin is not null||commit.Author!=c.Winner)return null;
        var exact=c.Targets.Concat(c.Basis).ToDictionary(t=>new RevisionTarget(t.Id,t.Field),t=>t.Version);
        return c.Targets.All(t=>commit.Changes.Any(ch=>ch.Target==new RevisionTarget(t.Id,t.Field)&&ch.BaseVersion==t.Version))&&
            commit.Changes.All(ch=>exact.TryGetValue(ch.Target,out var version)&&version==ch.BaseVersion)?commit.Revision:null;
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record IncidentDispositionRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,
        [property:JsonRequired]string Expected,[property:JsonRequired]string Disposition);
    IResult DispositionIncident(Session viewer,IncidentDispositionRequest request)
    {
        if(!OwnerIncidentRole(viewer.Role))return Results.StatusCode(403);
        try{
            if(IncidentArchive(false) is not { } archive)return Results.Conflict(new{error="Incident archive unavailable"});
            archive.Disposition(request.Id,request.Version,request.Expected,request.Disposition);incidentEpoch++;
            return Results.Ok();
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {incidentUncertain=true;incidentEpoch++;return Results.Conflict(new{error="Incident archive uncertain"});}
        catch(Exception e) when(e is InvalidOperationException or ArgumentException or RevisionFrameLimitException)
        {return Results.Conflict(new{error="Exact current incident required"});}
    }
    IResult NegotiationList(Session viewer)
    {
        var visible=negotiations.Values.Where(c=>NegotiationVisible(c,viewer)).OrderByDescending(c=>c.ObservedAt).ToArray();
        foreach(var c in visible)ObserveNegotiation(c);
        var archived=ReadIncidents(viewer).Cases.Where(c=>!visible.Any(live=>live.Id==c.Id))
            .Select(c=>{
                var first=c.Targets[0];var confirmed=ArchivedRevision(c);
                return (object)new{id=c.Id,target=first.Id,field=first.Field,version=first.Version,targets=c.Targets,basis=c.Basis,group=c.Targets.Length>1,
                    c.ObservedAt,state=confirmed.HasValue?"committed":"archived",invited=false,waiting=0,participants=c.Participants,
                    choices=new Dictionary<string,string>(),winner=c.Winner,confirmedRevision=confirmed};
            });
        var liveCases=visible.Select(c=>(object)new{
            id=c.Id,target=c.Target.ObjectId,field=c.Target.FieldId,version=c.Version,targets=c.Targets,basis=c.Basis,group=c.Group,c.ObservedAt,c.State,
            invited=c.Invited.ContainsKey(viewer.Id),waiting=c.Invited.Values.Select(s=>s.Role.Name).Distinct(StringComparer.Ordinal).Count(),
            participants=c.Members.Keys.ToArray(),choices=new Dictionary<string,string>(c.Choices,StringComparer.Ordinal),c.Winner,c.ConfirmedRevision});
        return Results.Json(new{participant=viewer.Role.Name,cases=liveCases.Concat(archived).ToArray(),
            archiveAvailable=OwnerIncidentRole(viewer.Role)&&!incidentUncertain,archiveIncomplete=OwnerIncidentRole(viewer.Role)&&incidentIncomplete});
    }
    IResult Negotiate(Session member,NegotiationRequest request)
    {
        if(request.Case is null||!negotiations.TryGetValue(request.Case,out var c)||!NegotiationVisible(c,member))
            return Results.NotFound();
        if(c.Target!=new RevisionTarget(request.Id,request.Field)||c.Version!=request.Version)
            return Results.Conflict(new{error="Exact negotiated target and version required"});
        ObserveNegotiation(c);
        if(c.State!="open"&&c.State!="agreed")return Results.Conflict(new{error="Negotiation no longer current"});
        if(request.Action is "join" or "pass")
            return request.Candidate is null&&JoinOrPass(c,member,request.Action=="join")?Results.Ok():Results.Conflict(new{error="Invitation unavailable"});
        if(c.Members.GetValueOrDefault(member.Role.Name)!=member)return Results.StatusCode(403);
        if(request.Action=="withdraw"&&request.Candidate is null){c.State="withdrawn";NotifyNegotiation(c);return Results.Ok();}
        if(request.Action!="choose"||c.State!="open"||c.Invited.Count!=0||request.Candidate is null||!c.Members.ContainsKey(request.Candidate))
            return Results.Conflict(new{error="Current participant choice required after invitation responses"});
        c.Choices[member.Role.Name]=request.Candidate;
        // A human handoff is a fully explicit common choice, including
        // the recipient's acceptance. No HP, majority, random tie break,
        // coercion, implicit value adoption, or project commit.
        if(c.Choices.Count==c.Members.Count&&c.Choices.Values.Distinct(StringComparer.Ordinal).Count()==1)
        {c.State="agreed";c.Winner=request.Candidate;}
        NotifyNegotiation(c);return Results.Ok();
    }
    IResult Issues(Session session)
    {
        // Only existing voting authority and actual negative vote receipts.
        // The server has no knowledge whether an awaiting vote is a human
        // overlap or a normal client automatic pass.
        var awaiting=proposals.Values.Where(p=>p.Awaiting.Contains(session.Id)&&Viewers(p).Contains(session))
            .Select(p=>new{proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,author=p.Author.Role.Name,
                remainingMs=Math.Max(0,(long)((p.Expires-Now())*1000d/Stopwatch.Frequency))}).ToArray();
        var archive=ReadIncidents(session);
        var recent=session.Rebuttals.Where(r=>CanReceive(session.Role,new(r.Id,r.Field))).Reverse().ToArray();
        var historical=archive.Cases.Select(c=>new RebuttalReceipt(c.Id,c.Targets[0].Id,c.Targets[0].Field,c.Targets[0].Version,c.Author,c.Responder,c.ObservedAt));
        var rebuttals=recent.Concat(historical).DistinctBy(r=>r.Proposal).OrderByDescending(r=>r.ObservedAt).ToArray();
        return Results.Json(new{awaiting,rebuttals,jobs=archive.Jobs,archiveAvailable=OwnerIncidentRole(session.Role)&&!incidentUncertain,
            archiveIncomplete=OwnerIncidentRole(session.Role)&&incidentIncomplete,incidentEpoch=OwnerIncidentRole(session.Role)?(long?)incidentEpoch:null});
    }
    IResult Vote(Session voter,VoteRequest input)
    {
        if(input.Proposal is not null&&!proposals.ContainsKey(input.Proposal)&&negotiations.TryGetValue(input.Proposal,out var c)&&
           c.Target==new RevisionTarget(input.Id,input.Field)&&c.Version==input.Version&&JoinOrPass(c,voter,!input.Approve))return Results.Ok();
        if(input.Proposal is null||!proposals.TryGetValue(input.Proposal,out var p)||
            !Match(p,input.Id,input.Field,input.Version)||!voter.Role.Write||!Viewers(p).Contains(voter)||!p.Awaiting.Remove(voter.Id))
            return Results.Conflict(new {error="Vote unavailable"});
        if(!input.Approve)
        {
            var receipt=new RebuttalReceipt(p.Id,p.Target.ObjectId,p.Target.FieldId,p.Version,p.Author.Role.Name,voter.Role.Name,DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            foreach(var participant in new[]{p.Author,voter}.Distinct())
            {
                participant.Rebuttals.Enqueue(receipt);
                while(participant.Rebuttals.Count>64)participant.Rebuttals.Dequeue();
            }
            ArchiveVeto(p,voter,receipt.ObservedAt);
            OpenNegotiation(p,voter,receipt.ObservedAt);
            Cancel(p);
        }
        else if(p.Awaiting.Count==0)Ready(p);
        return Results.Ok();
    }
    object? Graph(RevisionTarget target, JsonElement value) =>blueprints.Graph(target,journal);
    long? GraphRevision(RevisionTarget target)=>blueprints.GraphRevision(target,journal);

    bool Valid(RevisionTarget target,JsonElement value) =>
        projectConfig is not null&&(projectConfig.IsTarget(target)||projectConfig.IsImport(target))?projectConfig.Valid(target,value):catalog.ViewSettings.Target(target)?catalog.ViewSettings.Valid(target,value):
        blueprints.IsReorderValue(target)?blueprints.ValidReorderValue(target,value):functions?.IsEditValue(target)==true?functions.ValidEdit(target,value):contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?contracts.ValidEdit(target,value):
        kinds?.IsMemberTarget(target)==true?kinds.ValidEdit(target,value):
        target.FieldId==SchemaParentCatalog.Field?schemaParents?.Valid(target,value)==true:
        SchemaParentCatalog.IsValue(target)?schemaParents?.ValidValue(target,value)==true:
        typedData?.Find(target) is not null?typedData.Valid(target,value):
        semantic is not null&&SemanticDeclarationCreation.IsMetadata(target)?semantic.ValidMetadata(target,value):
        descriptors.TryGetValue(target,out var field)
            ? field.Writable&&((TypedDataCatalog.IsFixedType(field.Type)||CreatedValue.IsNominal(field.Type))?creation?.ValidCreatedField(field.Type,target,value,journal)==true:
                TargetProjectBaseline.AdmissibleEdit(field,value,nominal,target,references)) &&
                (!schemaAdds.TryGetValue(target, out var schema) || schema.Valid(value))
            : dynamicSchemas.Valid(target,value) || creation?.ValidField(target,value) == true || blueprints.Valid(target,value)==true || functions?.ValidBody(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.ValidField(target,value)==true;

    object SavedResponse(RevisionTarget target, RevisionValue saved, long revision,long? projectionCursor=null)
    {
        if(blueprints.FindScope(target.ObjectId)?.Routes is { } editor&&editor.FindEnum(target) is { } enumEdit&&journal.Get(target).Version==saved.Version)
        {
            var current=editor.EnumValue(enumEdit,journal);
            return new {current.Version,current.Value,revision,previousValue=editor.EnumPrevious(enumEdit,journal),projectionCursor};
        }
        if(blueprints.IsRoute(target))return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?blueprints.FindScope(target.ObjectId)!.Routes!.Previous(target):null,projectionCursor};
        if(functions?.IsReorder(target)==true)return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?blueprints.PreviousReorder(target.ObjectId):null};
        if(target.FieldId.StartsWith("view:create:",StringComparison.Ordinal))return new {createdId=catalog.ViewSettings.Id(target.FieldId["view:create:".Length..]),revision,saved.Version};
        if(contracts?.Marker(target) is { } contract)return new {createdId=contracts.Id(contract.Name),revision,saved.Version};
        if(contracts?.IsAttachment(target)==true)return new {saved.Version,saved.Value,revision,canWrite=true};
        if(contracts?.IsEdit(target)==true)return new {saved.Version,saved.Value,revision};
        if(kinds?.Marker(target) is { } kindName)return new {createdId=kinds.Id(kindName),revision,saved.Version};
        if(semantic?.Marker(target) is { } marker)return new {createdId=semantic!.DeclarationId(new(marker.Name,marker.Kind,"",null)),revision,saved.Version};
        if(functions?.MarkerName(target) is { } function)return new {createdId=functions.ContractTarget(function).ObjectId,
            implementationId=functions.BodyTarget(function).ObjectId,revision,saved.Version};
        if (creation?.MarkerName(target) is { } name) return new {saved.Version,
            createdId=creation.IsField(name)||!creation.Present(journal,name)?null:creation.Id(name),revision,schema=creation.Pair?creation.SchemaViewFor(name,journal):null};
        if(schemaParents?.IsTarget(target)==true)
            return new {saved.Version,saved.Value,revision,previousParent=journal.Get(target).Version==saved.Version?schemaParents.Previous(target.ObjectId):null};
        if(SchemaParentCatalog.IsValue(target))
            return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?schemaParents?.PreviousValue(target):null};
        if(typedData?.Find(target) is not null)
            return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version&&(!typedData.IsGrouped(target)||journal.Revision==revision)?typedData.Previous(target):null};
        if(target.FieldId==SemanticDeclarationCreation.Parent&&semantic is not null)
            return new {saved.Version,saved.Value,revision,previousParent=journal.Get(target).Version==saved.Version?semantic.PreviousParent(target.ObjectId):null};
        if (!dynamicSchemas.IsDynamic(target))
        {
            long? graphRevision=GraphRevision(target);
            // A repeated historical commit retains its exact receipt. Do
            // not attach the current graph revision to an older group value.
            bool currentGraph=graphRevision is not null&&journal.Get(target).Version==saved.Version;
            if(projectionCursor is not null)
                return new {saved.Version,saved.Value,revision,graph=currentGraph?Graph(target,saved.Value):null,
                    graphRevision=currentGraph?graphRevision:null,projectionCursor};
            return new {saved.Version,saved.Value,revision,graph=currentGraph?Graph(target,saved.Value):null,
                graphRevision=currentGraph?graphRevision:null};
        }
        var addition = SchemaAddTarget.Read(saved.Value);
        return new {saved.Version,addition.Value,addition.Type,revision};
    }

    IResult SubmitWorkerGroup(Session author,SubmitRequest input,Guid id)
    {
        if(author.Role.Name!="owner"||author.Role.Participant||input.Group is not {Length:>=1 and <=8}||input.Group.Any(item=>item is null)||
            input.Group[0].Id!=input.Id||input.Group[0].Field!=input.Field||input.Group[0].Version!=input.Version||
            !JsonElement.DeepEquals(input.Group[0].Value,input.Value))return Results.Conflict(new{error="Exact reviewed group required"});
        bool SameChanges(RevisionChange[] changes)=>changes.Length==input.Group.Length&&changes.Zip(input.Group).All(pair=>
            pair.First.Target==new RevisionTarget(pair.Second.Id,pair.Second.Field)&&pair.First.BaseVersion==pair.Second.Version&&
            JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        if(journal.Find(id) is { } prior)
            return prior.WorkerOrigin is not null&&prior.Author==author.Role.Name&&SameChanges(prior.Changes)?
                Results.Json(new{revision=prior.Revision,changes=prior.Changes}):Results.Conflict(new{error="Group replay differs"});
        if(!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||p.Awaiting.Count!=0||
            p.WorkerReview is not { } review||review.Proposal.Group is null||review.Expires<=Now()||
            !workerReviews.ContainsKey(review.Id)||!Match(p,input.Id,input.Field,input.Version))
            return Results.Conflict(new{error="Reviewed group unavailable"});
        var changes=review.Deltas.Select(d=>new RevisionChange(new(d.Target.Id,d.Target.Field),d.Target.Version,d.After)).ToArray();
        if(!SameChanges(changes)||creation?.Lifetime?.Valid(changes,creation)==false)
        {Cancel(p);return Results.Conflict(new{error="Reviewed group differs"});}
        try
        {
            var commit=journal.Commit(id,author.Role.Name,changes,review.Origin);
            workerReviews.Remove(review.Id);
            foreach(var change in changes)
            {
                var saved=journal.Get(change.Target);
                foreach(var recipient in sessions.Values.Where(s=>CanReceive(s.Role,change.Target)))
                {
                    if(FullRole(recipient.Role))
                        Emit(recipient,change.Target,new{kind="committed",proposal=p.Id,id=change.Target.ObjectId,field=change.Target.FieldId,saved.Version,saved.Value,canWrite=MayWrite(recipient,change.Target),participant=author.Role.Name,revision=commit.Revision});
                    else Emit(recipient,change.Target,new{kind="scope-refresh",id=change.Target.ObjectId});
                }
            }
            foreach(string objectId in changes.Select(c=>c.Target.ObjectId).Distinct(StringComparer.Ordinal))
                foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(objectId)))
                    Emit(recipient,new(objectId,""),new CatalogEntryNotice("catalog-entry",objectId,Describe(recipient.Role,objectId)));
            Finish(p);return Results.Json(new{revision=commit.Revision,changes});
        }
        catch(InvalidOperationException){Cancel(p);return Results.Conflict(new{error=journal.IsUncertain?"Group result uncertain; reopen confirmed state":"Group confirmation rejected"});}
    }
    IResult SubmitTableGroup(Session author,SubmitRequest input,Guid id)
    {
        var items=input.SaveGroup!;
        if(input.Group is not null||items.Length is <2 or >64||items.Any(item=>item is null)||
            items[0].Id!=input.Id||items[0].Field!=input.Field||items[0].Version!=input.Version||
            !JsonElement.DeepEquals(items[0].Value,input.Value))return Results.BadRequest(new{error="Exact group required"});
        var requested=items.Select(item=>new RevisionChange(new(item.Id,item.Field),item.Version,item.Value)).ToArray();
        bool structural=SemanticDeclarationCreation.GroupShape(requested.Select(change=>change.Target));
        bool roots=requested.Any(change=>typedData?.IsGroup(change.Target)==true);
        if(requested.Select(change=>change.Target).Distinct().Count()!=requested.Length||
            (structural?(!FullRole(author.Role)||!author.Role.Write||requested.Any(change=>!CanReceive(author.Role,change.Target))):
            requested.Any(change=>!CurrentTableTarget(author,change.Target,roots))))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Journal blocked; restart required",code="journal_uncertain"});
        if(journal.Find(id) is { } prior)
        {
            var replay=TablePrimaryChanges(prior.Changes);
            return prior.WorkerOrigin is null&&prior.Author==author.Role.Name&&replay.Length==requested.Length&&
                replay.Zip(requested).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))?
                Results.Json(new{revision=prior.Revision,changes=replay}):Results.Conflict(new{error="Group replay differs"});
        }
        if(!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||p.Awaiting.Count!=0||
            p.SaveGroup is not { } group||!Match(p,input.Id,input.Field,input.Version)||
            !group.SequenceEqual(items.Select(item=>new TargetBasis(item.Id,item.Field,item.Version))))
            return Results.Conflict(new{error="Group submission unavailable; inputs retained"});
        if(p.UndoRevision is { } undo&&(UndoPlan(author,undo) is not { } inverse||
            inverse.Inverse.Length!=requested.Length||!inverse.Inverse.Zip(requested).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))))
        {Cancel(p);return Results.Conflict(new{error="Exact confirmed inverse required",code="undo_stale"});}
        // All native plans are generated against the identical confirmed
        // pre-state. A failed plan/typed value prevents the entire frame.
        RevisionChange[]? PlanOne(RevisionChange change)
        {
            if(typedData?.IsGroup(change.Target)==true)return typedData.Plan(change.Target,change.Value,journal.Get);
            if(!Valid(change.Target,change.Value)||JsonElement.DeepEquals(journal.Get(change.Target).Value,change.Value)||
                descriptors[change.Target].ReferenceSchema is not null&&(!change.Value.TryGetProperty("$ref",out var reference)||
                    reference.ValueKind!=JsonValueKind.String||!author.Role.Read.Contains(reference.GetString()!)))return null;
            return [change];
        }
        if(structural&&(StructuralPlan(author,requested[0].Target.ObjectId) is not { } structuralPlan||
            structuralPlan.Inverse.Length!=requested.Length||!structuralPlan.Inverse.Zip(requested).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))))
        {Cancel(p);return Results.Conflict(new{error="Exact structural plan changed; entire group retained",code="stale_revision"});}
        var plans=structural?requested.Select(change=>new[]{change}).ToArray():requested.Select(PlanOne).ToArray();
        if(plans.Any(plan=>plan is null))
        {Cancel(p);return Results.Conflict(new{error="Invalid or unchanged native value; entire group retained"});}
        var changes=plans.SelectMany(plan=>plan!).ToArray();
        var authorized=group.Concat(p.Basis).ToDictionary(item=>new RevisionTarget(item.Id,item.Field),item=>item.Version);
        if(changes.Select(change=>change.Target).Distinct().Count()!=changes.Length||
            changes.Any(change=>!authorized.TryGetValue(change.Target,out long version)||version!=change.BaseVersion))
        {Cancel(p);return Results.Conflict(new{error="Native plan differs from consented dependency set"});}
        if(creation?.Lifetime?.Valid(changes,creation)==false)
        {Cancel(p);return Results.Conflict(new{error="Reference lifetime conflict; entire group retained"});}
        try
        {
            var commit=journal.Commit(id,author.Role.Name,changes);
            if(structural)
            {
                foreach(var change in requested.Where(c=>SemanticDeclarationCreation.IsRelation(c.Target)))
                    catalog.SetRelationship(change.Target.ObjectId,SemanticDeclarationCreation.RelationKind(change.Target),
                        SemanticDeclarationCreation.RelationDestination(change.Target),change.Value.GetBoolean());
                foreach(var member in requested.Where(c=>c.Target.FieldId==SemanticDeclarationCreation.Presence))
                    foreach(var recipient in sessions.Values.Where(s=>CanReceive(s.Role,member.Target)))
                    {
                        string who=member.Target.ObjectId;
                        Emit(recipient,member.Target,new CatalogEntryNotice("catalog-entry",who,Describe(recipient.Role,who)));
                        Emit(recipient,member.Target,new{kind="semantic-presence",id=who,present=member.Value.GetBoolean()});
                        Emit(recipient,member.Target,new{kind="navigation-updated",id=who,entry=Describe(recipient.Role,who),navigation=catalog.Navigation(who,recipient.Role.Read.Contains)});
                    }
                // A restricted observer that already knows a member
                // receives only its own scoped refresh, never the bundle.
                foreach(var member in requested.Where(c=>c.Target.FieldId==SemanticDeclarationCreation.Presence&&semantic?.NativeMember(c.Target.ObjectId)==true))
                    foreach(var recipient in sessions.Values.Where(s=>s.Role.Scoped&&s.Role.Read.Contains(member.Target.ObjectId)&&!CanReceive(s.Role,member.Target)))
                        Emit(recipient,member.Target,new{kind="scope-refresh",id=member.Target.ObjectId});
            }
            var confirmations=new List<object>();
            foreach(var change in requested)
            {
                var target=change.Target;bool nativeRoot=typedData?.IsGroup(target)==true;var saved=nativeRoot?typedData!.Project(target,journal):journal.Get(target);
                if(nativeRoot)
                {
                    foreach(var member in typedData!.ProjectionTargets(target))
                    {
                        var projection=typedData.Project(member,journal);
                        foreach(var recipient in Viewers(member))
                            Emit(recipient,member,new{kind="typed-projection",id=member.ObjectId,field=member.FieldId,
                                projection.Version,projection.Value,revision=commit.Revision,
                                canWrite=recipient.Role.Write&&typedData.Available(member,journal.Get),previousValue=typedData.Previous(member)});
                    }
                    var native=typedData.Find(target)!;
                    var effectiveTarget=new RevisionTarget(target.ObjectId,native.Field);
                    if(descriptors.TryGetValue(effectiveTarget,out var effectiveField)&&!effectiveField.Writable)
                    {
                        var effective=TypedDataCatalog.EffectiveProjection(native,effectiveField,saved,journal.Get(effectiveTarget));
                        foreach(var recipient in Viewers(effectiveTarget))
                            Emit(recipient,effectiveTarget,new{kind="typed-effective",id=target.ObjectId,field=native.Field,effective.Version,effective.Value});
                    }
                }
                foreach(var recipient in Viewers(target))
                    Emit(recipient,target,new{kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,saved.Version,saved.Value,
                        canWrite=MayWrite(recipient,target),participant=author.Role.Name,revision=commit.Revision,previousValue=nativeRoot?typedData!.Previous(target):null});
                confirmations.Add(new{saved.Version,saved.Value,previousValue=nativeRoot?typedData!.Previous(target):null,projectionCursor=author.Cursor});
            }
            FinishNegotiation(p,commit.Revision);
            Finish(p);return Results.Json(new{revision=commit.Revision,changes=requested,confirmations=roots?confirmations.ToArray():null});
        }
        catch(RevisionFrameLimitException){Cancel(p);return Results.Json(new{error="Atomic transaction exceeds journal frame limit",code="transaction_limit"},statusCode:413);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {foreach(var pendingProposal in proposals.Values.ToArray())Cancel(pendingProposal);return Results.Conflict(new{error="Storage uncertain; input retained",code="journal_uncertain"});}
        catch(InvalidOperationException){Cancel(p);return Results.Conflict(new{error=journal.IsUncertain?"Group result uncertain; reopen confirmed state":"Group confirmation rejected"});}
    }
    IResult Submit(Session author,SubmitRequest input)
    {
        if(!Guid.TryParseExact(input.Proposal,"N",out Guid id))
            return Results.Conflict(new {error="Submission unavailable"});
        if(input.SaveGroup is not null)return SubmitTableGroup(author,input,id);
        var target=new RevisionTarget(input.Id,input.Field);
        if(!MayWrite(author,target)&&!(target.FieldId.StartsWith("view:create:",StringComparison.Ordinal)&&author.Role.Write&&FullRole(author.Role)&&author.Role.Read.Contains(target.ObjectId)&&journal.Find(id) is not null)&&!(contracts?.IsSpecial(target)==true&&author.Role.Write&&CanReceive(author.Role,target)&&journal.Find(id) is not null))
            return Results.StatusCode(403);
        if(journal.IsUncertain)
            return Results.Conflict(new {error="Journal blocked; restart required",code="journal_uncertain"});
        if(input.Group is not null)return SubmitWorkerGroup(author,input,id);
        JsonElement stored = input.Value;
        if (dynamicSchemas.IsDynamic(target) && input.Version > 0)
        {
            if (!journal.Contains(target)) return Results.Conflict(new {error="Missing confirmed field"});
            stored = DynamicSchemaTargets.Update(journal.Get(target).Value, input.Value);
        }
        string? createdName = creation?.MarkerName(target);
        if(journal.Find(id) is { } prior)
        {
            // A validated prior structural transaction may refer to an older
            // schema definition. Exact retry binds the original marker and
            // schema-state base version, not the current definition.
            var first=prior.Changes[0];
            long expectedVersion=createdName is not null&&creation!.IsEvolution(createdName)?prior.Changes[^1].BaseVersion:first.BaseVersion;
            if(prior.Changes.Length>1&&(prior.WorkerOrigin is not null||IndependentTableTarget(author,target)||typedData?.IsGroup(target)==true&&prior.Changes.Count(change=>typedData.IsGroup(change.Target))>1)||prior.Author!=author.Role.Name||first.Target!=target||expectedVersion!=input.Version||
                !JsonElement.DeepEquals(first.Value,stored))
                return Results.Conflict(new {error="Commit replay differs",code="commit_id_conflict"});
            return Results.Json(SavedResponse(target,new(input.Version+1,stored),prior.Revision));
        }
        if(!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||
            p.SaveGroup is not null||!Match(p,input.Id,input.Field,input.Version)||p.Awaiting.Count!=0)
            return Results.Conflict(new {error="Submission unavailable"});
        if(p.WorkerReview is { } approved&&
            (approved.Proposal.Group is not null||approved.Expires<=Now()||!workerReviews.ContainsKey(approved.Id)||!CurrentWorker(approved.Proposal)||!JsonElement.DeepEquals(stored,approved.Proposal.Delta.After)))
        {Cancel(p);return Results.Conflict(new{error="Reviewed Worker proposal differs; input retained"});}
        if(blueprints.Find(target) is not null&&!blueprints.CallSignatureAllowed(stored))
        {Cancel(p);return Results.Conflict(new {error="Call contract changed; preserve draft and select current contract",code="stale_call_contract"});}
        if(blueprints.Find(target) is not null&&BlueprintInsertion.IsCallValue(stored)&&
            (!stored.TryGetProperty("feature",out var callee)||callee.ValueKind!=JsonValueKind.String||
                !author.Role.Read.Contains(callee.GetString()!)||!blueprints.Insertion(target)!.CallChoices(id=>CallVisible(target.ObjectId,id)).Any(choice=>choice.Id==callee.GetString())))
        {Cancel(p);return Results.StatusCode(403);}
        if(blueprints.Find(target) is not null&&BlueprintInsertion.IsKindValue(stored)&&
            (!stored.TryGetProperty("definition",out var kind)||kind.ValueKind!=JsonValueKind.String||
                !author.Role.Read.Contains(kind.GetString()!)||!blueprints.Insertion(target)!.KindChoices(id=>CallVisible(target.ObjectId,id)).Any(choice=>choice.Id==kind.GetString())))
        {Cancel(p);return Results.StatusCode(403);}
        if(descriptors.GetValueOrDefault(target)?.ReferenceSchema is not null&&
            references?.Valid(target,stored)==true&&!author.Role.Read.Contains(stored.GetProperty("$ref").GetString()!))
        {Cancel(p);return Results.StatusCode(403);}
        if(rigAssets?.Render==target&&stored.ValueKind==JsonValueKind.String&&RigAssetCatalog.Valid(RigAssetCatalog.RenderType,stored))
        {
            string candidate=stored.GetString()!,priorText=journal.Get(target).Value.GetString()!;
            if(!RigAssetCatalog.SamePictures(candidate,priorText)&&!PictureOwner(author.Role))
            {Cancel(p);return Results.StatusCode(403);}
            var refs=RigAssetCatalog.References(candidate);
            if(refs.Length!=0)
            {
                try
                {
                    if(Resources(false)?.VerifyPictures(refs)!=true)
                    {Cancel(p);return Results.Conflict(new{error="Exact active managed pictures required; draft retained",code="picture_reference"});}
                }
                catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException)
                {Cancel(p);return Results.Conflict(new{error="Managed picture evidence unavailable; draft retained",code="picture_reference"});}
            }
        }
        var insertedSlot=blueprints.Find(target);
        var lifecycleCell=blueprints.FindCell(target);
        var binding=blueprints.FindBinding(target);
        bool grouped=blueprints.IsSerialGroup(target),localCreation=blueprints.IsLocalCreation(target),localPresence=blueprints.IsLocalPresence(target),routeEdit=blueprints.IsRoute(target),enumEdit=blueprints.IsEnumEdit(target),relocation=blueprints.IsRelocation(target);
        var functionName=functions?.MarkerName(target);
        var semanticMarker=semantic?.Marker(target);
        var viewMarker=catalog.ViewSettings.Marker(target);
        var kindMarker=kinds?.Marker(target);
        var contractMarker=contracts?.Marker(target);
        var addedSpecialization=targetBodies?.Find(target);
        bool firstTargetBody=addedSpecialization is not null&&!journal.Contains(target);
        if(target.FieldId==SemanticDeclarationCreation.Folder&&semantic is not null&&
            (!semantic.ValidMetadata(target,stored)||(!journal.Contains(target)&&!semantic.CanCreateFolder(target,stored))))
        {Cancel(p);return Results.Conflict(new {error="Invalid local classification destination or cycle",code="classification_invalid"});}
        if(SemanticDeclarationCreation.IsRelation(target)&&semantic is not null&&
            (!semantic.ValidMetadata(target,stored)||(!journal.Contains(target)&&!semantic.CanCreateRelation(target,stored))))
        {Cancel(p);return Results.Conflict(new {error="Invalid local relationship or structural cycle",code="relationship_invalid"});}
        if(target.FieldId==SemanticDeclarationCreation.Presence&&semantic is not null&&
            (!semantic.ValidMetadata(target,stored)||(!journal.Contains(target)&&!semantic.CanCreatePresence(target,stored))))
        {Cancel(p);return Results.Conflict(new {error="Closed dependency proof does not permit declaration removal/restore",code="semantic_dependency"});}
        if(target.FieldId==SemanticDeclarationCreation.Parent&&semantic is not null&&
            (!semantic.ValidMetadata(target,stored)||(!journal.Contains(target)&&!semantic.CanCreateParent(target,stored))))
        {Cancel(p);return Results.Conflict(new {error="Invalid local metadata-only inheritance or structural cycle",code="inheritance_invalid"});}
        if(catalog.ViewSettings.Target(target)&&!catalog.ViewSettings.Valid(target,stored))
        {Cancel(p);return Results.Conflict(new {error="Invalid View settings or another confirmed project opening View; clear that assignment first",code="view_settings_invalid"});}
        if(target.FieldId==SchemaParentCatalog.Field&&(schemaParents is null?"Schema is not admitted for local contract migration":schemaParents.MigrationBlocker(target,stored)) is { } schemaBlocker)
        {Cancel(p);return Results.Conflict(new {error=schemaBlocker,code="schema_inheritance_invalid"});}
        if(SchemaParentCatalog.IsValue(target)&&input.Version==0&&(!TypedDataCatalog.Shape(stored)||!TypedDataCatalog.Local(stored)))
        {Cancel(p);return Results.Conflict(new {error="No net change",code="no_change"});}
        var planned=viewMarker is not null?catalog.ViewSettings.Plan(target,stored,journal.Contains):functions?.IsReorder(target)==true?blueprints.PlanReorder(target,stored,key=>journal.Contains(key)?journal.Get(key):null):functions?.IsContractEdit(target)==true?functions.PlanEdit(target,stored,key=>journal.Contains(key)?journal.Get(key):null):contractMarker is not null||contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?
            contracts!.Plan(target,stored,key=>journal.Contains(key)?journal.Get(key):null):kindMarker is not null?kinds!.Plan(target,stored,journal.Contains):semanticMarker is not null?semantic!.Plan(target,stored,journal.Contains):functionName is not null?functions!.Plan(target,stored,journal.Contains):insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localPresence||routeEdit||enumEdit||relocation?blueprints.Plan(target,stored,journal):createdName is null?(typedData?.IsGrouped(target)==true?typedData.Plan(target,stored,journal.Get):
                Valid(target,stored)?new RevisionChange[]{new(target,input.Version,stored)}:null):
            creation!.Plan(target,stored,journal);
        if(planned is null)
        {
            Cancel(p);
            if((lifecycleCell is not null||grouped||localPresence)&&stored.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return Results.Conflict(new {error="Native graph or dependent value prevents cell removal/restore",code="graph_dependency"});
            if(relocation)return Results.Conflict(new {error="Native movement/copy dependency or exact source/destination is incompatible; draft retained",code="graph_dependency"});
            if(routeEdit&&blueprints.FindScope(target.ObjectId)?.Routes?.IsTransfer(target)==true)
                return Results.Conflict(new {error="Native scope transfer is incompatible; draft retained",code="graph_dependency"});
            if(routeEdit&&blueprints.FindScope(target.ObjectId)?.Routes is { } propertyEditor&&propertyEditor.PropertyProjection(target))
                return Results.Conflict(new {error=propertyEditor.PropertyLifecycle(target)?"Native property cell is connected or its exact execution edge/identity changed; draft retained":"Native property input/output contract or execution order is incompatible; draft retained",code="graph_dependency"});
            if(target.FieldId==FunctionCreation.ContractReorder)
                return Results.BadRequest(new {error="Invalid field value: migration must preserve every parameter name, exact type and return contract, and all tracked native call sites must remain valid"});
            return Results.BadRequest(new {error="Invalid field value"});
        }
        if(creation?.Lifetime?.Valid(planned,creation)==false)
        {Cancel(p);return Results.Conflict(new {error="Confirmed reference or retired target prevents this change",code="reference_lifetime"});}
        if(journal.Contains(target) && JsonElement.DeepEquals((typedData?.IsGrouped(target)==true?typedData.Project(target,journal):journal.Get(target)).Value,stored))
        {
            Cancel(p);
            return Results.Conflict(new {error="No net change",code="no_change"});
        }
        try
        {
            string? previousFolder=target.FieldId==SemanticDeclarationCreation.Folder?semantic!.FolderOf(target.ObjectId):null;
            string? previousSchemaParent=target.FieldId==SchemaParentCatalog.Field?schemaParents!.Parent(target.ObjectId):null;
            string? previousParent=target.FieldId==SemanticDeclarationCreation.Parent?semantic!.ParentOf(target.ObjectId):null;
            string? previousAttachment=contracts?.IsAttachment(target)==true?contracts.AttachedModule(target.ObjectId):null;
            bool priorProof=blueprints.ClosedMigration;
            if(p.WorkerReview is not null&&(planned is not [var workerChange]||workerChange.Target!=target))
                {Cancel(p);return Results.Conflict(new{error="Worker proposal scope changed"});}
            var commit=journal.Commit(id,author.Role.Name,planned,p.WorkerReview?.Origin);
            if(p.WorkerReview is { } completed)
            {
                workerReviews.Remove(completed.Id);
                foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,new(target.ObjectId,""),new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
            }
            foreach(string locked in functions?.DrainLocks()??[])
            {
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(locked)))
                    Emit(recipient,new(locked,FunctionCreation.ContractEdit),new {kind="contract-lock",id=locked,field=FunctionCreation.ContractEdit});
                PublishReorderState(locked);
            }
            if(priorProof&&!blueprints.ClosedMigration)foreach(string linked in blueprints.LinkedFunctions())PublishReorderState(linked);
            if(functions?.IsContractEdit(target)==true||functions?.IsReorder(target)==true)
            {
                var contractTarget=new RevisionTarget(target.ObjectId,"$contract");var current=journal.Get(contractTarget);
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,contractTarget,new {kind="committed",id=target.ObjectId,field=contractTarget.FieldId,current.Version,current.Value,canWrite=false,revision=commit.Revision});
                PublishUnboundCall(commit);
                PublishReorderState(target.ObjectId);
                foreach(string docId in new[]{target.ObjectId,target.ObjectId+"_Body"})
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(docId)))
                        Emit(recipient,new(docId,"$contract"),new CatalogEntryNotice("catalog-entry",docId,Describe(recipient.Role,docId)));
                if(functions.IsReorder(target))
                {
                    var edit=functions.EditValue(new(target.ObjectId,FunctionCreation.ContractEdit),journal);
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                        Emit(recipient,target,new {kind="contract-fields-projected",id=target.ObjectId,field=FunctionCreation.ContractEdit,edit.Version,edit.Value,canWrite=false});
                    foreach(var group in commit.Changes.Skip(2).GroupBy(change=>change.Target.ObjectId))
                    {
                        var scope=blueprints.FindScope(group.Key)!;
                        var view=scope.ViewTarget;var currentView=journal.Get(view);var projection=scope.View(journal);long projectionRevision=scope.Revision(journal);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(group.Key)))
                        {
                            foreach(var change in group)
                            {
                                var marker=journal.Get(change.Target);
                                Emit(recipient,change.Target,new {kind="committed",id=change.Target.ObjectId,field=change.Target.FieldId,marker.Version,marker.Value,canWrite=false,revision=commit.Revision});
                            }
                            Emit(recipient,view,new{kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=currentView.Version,graph=projection,graphRevision=projectionRevision});
                        }
                    }
                }
            }
            var contractLocks=contracts?.DrainLocks()??[];
            foreach(string used in contractLocks)
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(used)))
                    foreach(string field in contracts!.IsInfo(used)?new[]{ContractAuthoring.Fields}:new[]{ContractAuthoring.Requirements,ContractAuthoring.Parent,ContractAuthoring.Includes}.Concat(contracts.MemberTargets(used).Select(target=>target.FieldId)).ToArray())
                        Emit(recipient,new(used,field),new {kind="contract-lock",id=used,field});
            if(contracts is not null)
                foreach(string used in contractLocks.Where(contracts.IsInfo))
                    if(creation!.SchemaViewFor("use:"+used.Split("::")[1]+":_",journal) is { } schema)
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                            Emit(recipient,new(used,"$definition"),new SchemaEditNotice("schema-updated",used,schema));
            if(contracts is not null)
                foreach(string used in commit.Changes.Select(change=>change.Target.ObjectId).Where(contracts.IsInfo).Distinct(StringComparer.Ordinal))
                    if(contracts.HasActiveGrowth(used))
                    {
                        var projected=contracts.InfoProjection(used,journal);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(used)))
                            Emit(recipient,new(used,ContractAuthoring.Fields),new {kind="contract-fields-projected",id=used,field=ContractAuthoring.Fields,projected.Version,projected.Value,canWrite=false});
                    }
            if(previousParent is not null)
            {
                string nextParent=semantic!.ParentOf(target.ObjectId);
                catalog.SetParent(target.ObjectId,nextParent);
                foreach(string affectedId in new[]{target.ObjectId,previousParent,nextParent}.Where(value=>value.Length>0).Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                        Emit(recipient,new(affectedId,SemanticDeclarationCreation.Parent),new {kind="navigation-updated",id=affectedId,
                            entry=Describe(recipient.Role,affectedId),navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
            }
            if(previousFolder is not null)
            {
                string nextFolder=semantic!.FolderOf(target.ObjectId);
                catalog.MoveClassification(target.ObjectId,nextFolder);
                foreach(string affectedId in new[]{target.ObjectId,previousFolder,nextFolder}.Where(value=>value.Length>0).Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                        Emit(recipient,new(affectedId,SemanticDeclarationCreation.Folder),new {kind="navigation-updated",id=affectedId,entry=Describe(recipient.Role,affectedId),navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
            }
            var saved=typedData?.IsGrouped(target)==true?typedData.Project(target,journal):journal.Get(target);
            if(previousSchemaParent is not null)
            {
                string nextParent=schemaParents!.Parent(target.ObjectId);
                catalog.SetSchemaInheritance(target.ObjectId,nextParent,schemaParents.Fields(target.ObjectId),saved.Version);
                var definition=catalog.ReadDefinition(target.ObjectId)!;
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,new(target.ObjectId,"$definition"),new CatalogDefinitionNotice("catalog-definition",target.ObjectId,"$definition",definition.Version,definition.Value));
                foreach(string owner in schemaParents.OptionalConsumers(target.ObjectId))
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(owner)))
                        Emit(recipient,new(owner,SchemaParentCatalog.Field),new {kind="schema-unset-fields",id=owner,version=saved.Version,fields=OptionalProjection(owner,recipient.Role).Select(item=>new {field=item.Field,saved=item.Saved}).ToArray()});
                foreach(string affectedId in new[]{target.ObjectId,previousSchemaParent,nextParent}.Where(value=>value.Length>0).Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                        Emit(recipient,new(affectedId,SchemaParentCatalog.Field),new {kind="navigation-updated",id=affectedId,
                            entry=Describe(recipient.Role,affectedId),schemaParentWritable=recipient.Role.Write&&schemaParents.CanEdit(affectedId),
                            navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
            }
            if(typedData?.Find(target)?.IsDefault==true&&creation?.FixedView(target.ObjectId,journal) is { } fixedView)
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,target,new SchemaEditNotice("schema-updated",fixedView.Id,fixedView));
            if(typedData?.IsGrouped(target)==true)
            {
                foreach(var member in typedData.ProjectionTargets(target))
                {
                    var projection=typedData.Project(member,journal);
                    foreach(var recipient in Viewers(member))
                        Emit(recipient,member,new {kind="typed-projection",id=member.ObjectId,field=member.FieldId,
                            projection.Version,projection.Value,revision=commit.Revision,canWrite=recipient.Role.Write&&typedData.Available(member,journal.Get),
                            previousValue=typedData.Previous(member)});
                }
            }
            if(typedData?.Find(target) is {IsDefault:false,RawRoot:false} typed&&!typedData.IsPath(target))
            {
                var effectiveTarget=new RevisionTarget(target.ObjectId,typed.Field);
                if(descriptors.TryGetValue(effectiveTarget,out var effectiveField)&&!effectiveField.Writable)
                {
                    var effective=TypedDataCatalog.EffectiveProjection(typed,effectiveField,saved,journal.Get(effectiveTarget));
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(target.ObjectId)&&CanReadField(session.Role,effectiveTarget)))
                        Emit(recipient,effectiveTarget,new {kind="typed-effective",id=target.ObjectId,field=typed.Field,
                            effective.Version,effective.Value});
                }
            }
            if(viewMarker is not null||catalog.ViewSettings.Target(target))
            {
                string viewId=viewMarker is null?target.ObjectId:catalog.ViewSettings.Id(viewMarker);
                PublishNativeView(viewId);
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(viewId)))
                {
                    if(viewMarker is not null)Advertise(recipient,viewId);
                    Emit(recipient,new(viewId,NativeViewSettings.Field),new{kind="project-views-updated",id=viewId,views=catalog.ProjectViews(id=>recipient.Role.Read.Contains(id)&&CatalogContains(id))});
                    Emit(recipient,new(viewId,NativeViewSettings.Presence),new{kind="view-lifecycle",id=viewId,present=catalog.ViewSettings.Present(viewId),
                        fields=catalog.ViewSettings.Fields().Where(item=>item.Id==viewId).Select(item=>new{name=item.Field.Name,canWrite=recipient.Role.Write&&catalog.ViewSettings.CanEdit(new(viewId,item.Field.Name))}).ToArray()});
                    Emit(recipient,new(viewId,NativeViewSettings.Field),new CatalogEntryNotice("catalog-entry",viewId,Describe(recipient.Role,viewId)));
                    Emit(recipient,new(viewId,NativeViewSettings.Field),new {kind="navigation-updated",id=viewId,entry=Describe(recipient.Role,viewId),navigation=catalog.Navigation(viewId,recipient.Role.Read.Contains)});
                }
            }
            if(SemanticDeclarationCreation.IsRelation(target))
            {
                string destination=SemanticDeclarationCreation.RelationDestination(target);
                catalog.SetRelationship(target.ObjectId,SemanticDeclarationCreation.RelationKind(target),destination,stored.GetBoolean());
                foreach(string affectedId in new[]{target.ObjectId,destination}.Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                        Emit(recipient,new(affectedId,target.FieldId),new {kind="navigation-updated",id=affectedId,entry=Describe(recipient.Role,affectedId),navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
            }
            if(target.FieldId==SemanticDeclarationCreation.Presence)
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(target.ObjectId)))
                {
                    Emit(recipient,new(target.ObjectId,target.FieldId),new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
                    Emit(recipient,new(target.ObjectId,target.FieldId),new {kind="semantic-presence",id=target.ObjectId,present=stored.GetBoolean()});
                }
            if(contracts?.IsEdit(target)==true&&!contracts.IsOverride(target))
            {
                if(contracts.IsInfo(target.ObjectId))
                {
                    var schema=creation!.SchemaViewFor("use:"+target.ObjectId.Split("::")[1]+":_",journal)!;PublishSchema(schema,true);
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                        Emit(recipient,new(target.ObjectId,"$definition"),new SchemaEditNotice("schema-updated",schema.Id,schema));
                }
                else
                {
                    catalog.SetContract(target.ObjectId,"module",contracts.Definition(target.ObjectId),commit.Revision+1);
                    if(contracts.IsParent(target))
                    {
                        string parent=contracts.ParentOf(target.ObjectId)!;catalog.SetParent(target.ObjectId,parent);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                        {
                            Emit(recipient,target,new{kind="contract-lock",id=target.ObjectId,field=ContractAuthoring.Parent});
                            foreach(string relatedId in new[]{target.ObjectId,parent})
                                Emit(recipient,new(relatedId,"$definition"),new{kind="navigation-updated",id=relatedId,entry=Describe(recipient.Role,relatedId),navigation=catalog.Navigation(relatedId,recipient.Role.Read.Contains)});
                        }
                    }
                    if(contracts.IsIncludes(target))
                    {
                        var sources=contracts.IncludedBy(target.ObjectId);
                        catalog.SetModuleInclusions(target.ObjectId,sources);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                            foreach(string relatedId in sources.Prepend(target.ObjectId))
                                Emit(recipient,new(relatedId,"$definition"),new{kind="navigation-updated",id=relatedId,entry=Describe(recipient.Role,relatedId),navigation=catalog.Navigation(relatedId,recipient.Role.Read.Contains)});
                    }
                    foreach(string child in contracts.Descendants(target.ObjectId))
                    {
                        catalog.SetContract(child,"module",contracts.Definition(child),commit.Revision+1);
                        var childDefinition=catalog.ReadDefinition(child)!;
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(child)))
                            Emit(recipient,new(child,"$definition"),new CatalogDefinitionNotice("catalog-definition",child,"$definition",childDefinition.Version,childDefinition.Value));
                    }
                    if(contracts.IsRequirements(target)||contracts.IsIncludes(target)||contracts.IsMember(target))
                    {
                        var current=contracts.Descriptors(target.ObjectId,journal);
                        // A removed provider slot keeps its journal receipt,
                        // but no editable current descriptor survives.
                        var removed=objectFields[target.ObjectId].Where(field=>field.Type==ContractAuthoring.ProviderType&&
                            !current.Any(item=>item.Name==field.Name)).ToArray();
                        if(removed.Length!=0)
                        {
                            objectFields[target.ObjectId]=objectFields[target.ObjectId].Except(removed).ToArray();
                            foreach(var field in removed)descriptors.Remove(new(target.ObjectId,field.Name));
                            foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                                Emit(recipient,target,new{kind="contract-fields-removed",id=target.ObjectId,fields=removed.Select(field=>field.Name).ToArray()});
                        }
                        AddContractFields(target.ObjectId,current);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                            Emit(recipient,target,new {kind="contract-member-availability",id=target.ObjectId,fields=contracts.MemberTargets(target.ObjectId)
                                .Select(item=>new{field=item.FieldId,canWrite=recipient.Role.Write&&contracts.CanMember(item)}).ToArray()});
                        foreach(string owner in contracts.AttachedOwners(target.ObjectId))
                            AddContractFields(owner,contracts.OwnerDescriptors(owner,journal));
                    }
                }
                var definition=catalog.ReadDefinition(target.ObjectId)!;
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,new(target.ObjectId,"$definition"),new CatalogDefinitionNotice("catalog-definition",target.ObjectId,"$definition",definition.Version,definition.Value));
            }
            if(contracts?.IsAttachment(target)==true)
            {
                string module=stored.GetString()!;catalog.SetModuleAttachment(target.ObjectId,module);AddContractFields(target.ObjectId,contracts.OwnerDescriptors(target.ObjectId,journal));
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(module)))
                    foreach(string field in new[]{ContractAuthoring.Parent}.Concat(contracts.MemberTargets(module).Select(item=>item.FieldId)))
                        Emit(recipient,new(module,field),new{kind="contract-lock",id=module,field});
                foreach(string affectedId in new[]{target.ObjectId,module,previousAttachment}.OfType<string>().Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                        Emit(recipient,new(affectedId,target.FieldId),new {kind="navigation-updated",id=affectedId,entry=Describe(recipient.Role,affectedId),navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
            }
            if(kinds?.IsMemberTarget(target)==true)
            {
                catalog.SetKind(target.ObjectId,kinds.Contract(target.ObjectId),saved.Version);
                var definition=catalog.ReadDefinition(target.ObjectId)!;
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,new(target.ObjectId,"$definition"),new CatalogDefinitionNotice("catalog-definition",target.ObjectId,"$definition",definition.Version,definition.Value));
            }
            if(firstTargetBody)
            {
                PublishTargetBody(addedSpecialization!);
                var doc=catalog.Document(target.ObjectId,_=>true);
                foreach(string docId in new[]{target.ObjectId,doc?.Function}.OfType<string>().Distinct())
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(docId)))
                        Emit(recipient,new(docId,"$contract"),new CatalogEntryNotice("catalog-entry",docId,Describe(recipient.Role,docId)));
            }
            object notice;
            if(viewMarker is not null)
                notice=new {kind="view-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,createdId=catalog.ViewSettings.Id(viewMarker),revision=commit.Revision,participant=author.Role.Name};
            else if(contractMarker is { } contract)
            {
                string contractId=contracts!.Id(contract.Name);PublishContract(contractId);
                if(contracts.IsInfo(contractId))
                {
                    var schema=creation!.SchemaViewFor("use:"+contract.Name+":_",journal)!;
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                        Emit(recipient,new(contractId,"$definition"),new SchemaEditNotice("schema-updated",contractId,schema));
                }
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                {
                    Advertise(recipient,contractId);
                    Emit(recipient,new(contractId,"$definition"),new NominalTypesNotice("nominal-types-updated",creation?.TypeChoices()??[]));
                    Emit(recipient,new(contractId,"$definition"),new {kind="contract-types-updated",functionTypes=contracts.FunctionTypes(),moduleIds=contracts.Modules()});
                }
                notice=new {kind="contract-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,createdId=contractId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(contracts?.IsAttachment(target)==true)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,canWrite=true,participant=author.Role.Name,revision=commit.Revision};
            else if(kindMarker is not null)
            {
                string kindId=kinds!.Id(kindMarker);PublishKind(kindId);
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
                {
                    Advertise(recipient,kindId);
                    Emit(recipient,new(target.ObjectId,target.FieldId),new NominalTypesNotice("nominal-types-updated",creation?.TypeChoices()??[]));
                }
                notice=new {kind="kind-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,createdId=kindId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(semanticMarker is { } newSemantic)
            {
                var declaration=semantic!.ReadCreated(newSemantic.Kind,newSemantic.Name,journal);
                PublishSemantic(declaration);
                string createdId=semantic.DeclarationId(declaration);
                if(declaration.Parent is { } parent)
                {
                    catalog.SetParent(createdId,parent);
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(parent)))
                        Emit(recipient,new(parent,SemanticDeclarationCreation.Parent),new {kind="navigation-updated",id=parent,navigation=catalog.Navigation(parent,recipient.Role.Read.Contains)});
                }
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(createdId)))Advertise(recipient,createdId);
                notice=new {kind="semantic-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(functionName is not null)
            {
                PublishFunction(functionName);
                string feature=functions!.ContractTarget(functionName).ObjectId,implementation=functions.BodyTarget(functionName).ObjectId;
                foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(feature)))
                {
                    Advertise(recipient,feature);Advertise(recipient,implementation);
                }
                if(!functions.IsUnbound(feature))
                {
                    var import=functions.ImportView(functionName,journal);
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="field-created",id=target.ObjectId,field=import.Name,
                            version=journal.Get(functions.ImportTarget(functionName)).Version,value=import.Value,type=import.Type,canWrite=false});
                }
                else PublishUnboundCall(commit);
                notice=new {kind="function-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId=feature,implementationId=implementation,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(enumEdit)
            {
                var scope=blueprints.FindScope(target.ObjectId)!;
                var editor=scope.Routes!;var edit=editor.FindEnum(target)!;
                var source=journal.Get(edit.Source);var view=scope.ViewTarget;var viewValue=journal.Get(view);
                foreach(var recipient in Viewers(p))
                {
                    EmitProposal(recipient,p,new {kind="committed",proposal=p.Id,id=edit.Source.ObjectId,field=edit.Source.FieldId,
                        version=source.Version,value=source.Value,participant=author.Role.Name,revision=commit.Revision});
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=scope.View(journal),graphRevision=scope.Revision(journal)});
                }
                PublishFlow(p,editor);
                var current=editor.EnumValue(edit,journal);
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=current.Version,value=current.Value,
                    participant=author.Role.Name,revision=commit.Revision,previousValue=editor.EnumPrevious(edit,journal)};
            }
            else if(relocation)
            {
                var scope=blueprints.FindScope(target.ObjectId)!;var insertion=scope.Insertion!;
                foreach(var record in insertion.Relocation.Copies)PublishCopiedSource(record);
                var view=scope.ViewTarget;var viewValue=journal.Get(view);
                foreach(var recipient in Viewers(p))
                {
                    var copyFields=insertion.Relocation.Copies.Select(record=>{
                        var body=journal.Get(record.Target);
                        return new {field=record.Target.FieldId,body.Version,body.Value,type=AuthoredSourceTarget.Type,
                            canWrite=recipient.Role.Write&&insertion.Relocation.CopyVisible(record.Target),related=Array.Empty<string>()};}).ToArray();
                    EmitProposal(recipient,p,new {kind="relocation-projected",id=target.ObjectId,fields=copyFields,
                        relocation=RelocationField(insertion,recipient.Role.Write),active=insertion.Relocation.Active});
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=scope.View(journal),graphRevision=scope.Revision(journal)});
                }
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision};
            }
            else if(routeEdit)
            {
                var scope=blueprints.FindScope(target.ObjectId)!;
                var view=scope.ViewTarget;var viewValue=journal.Get(view);
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=scope.View(journal),graphRevision=scope.Revision(journal)});
                if(scope.Routes!.PropertyProjection(target)||scope.Routes.IsTransfer(target)||scope.Routes.TracksTransfer)PublishFlow(p,scope.Routes);
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=scope.Routes!.Previous(target)};
            }
            else if(insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localPresence)
            {
                if(insertedSlot is not null)
                {
                    // Apply installed the exact code or compound variant.
                    insertedSlot=blueprints.Find(target)!;
                    PublishInsertedSource(insertedSlot);
                    var cell=blueprints.FindCell(new(insertedSlot.Target.ObjectId,"cell:presence:"+insertedSlot.Key))!;
                    var presence=blueprints.Presence(cell,journal);
                    var addedFields=new List<object>();
                    foreach(var record in insertedSlot.IsKindValue?Array.Empty<BlueprintInsertion.SourceRecord>():insertedSlot.Records)
                    {
                        var source=journal.Get(record.Target);
                        addedFields.Add(new {field=record.Target.FieldId,source.Version,source.Value,type=AuthoredSourceTarget.Type,
                            related=Related(record.Target).Select(item=>item.FieldId).ToArray()});
                    }
                    addedFields.Add(new {field=cell.Presence.FieldId,presence.Version,presence.Value,
                        type=insertedSlot.IsCompound?OverlayCompound.Type:BlueprintInsertion.PresenceType,
                        related=Related(cell.Presence).Select(item=>item.FieldId).ToArray()});
                    foreach(var slot in blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)))
                        addedFields.Add(new {field=slot.Target.FieldId,version=0,value=(object?)null,type=BlueprintInsertion.Type,
                            allowCompound=slot.AllowsCompound,callInput=slot.Parent.Length==0,
                            slotOutputs=blueprints.Insertion(slot.Target)!.SlotOutputs(slot,journal),
                            guards=blueprints.Insertion(slot.Target)!.SlotGuards(slot).Select(item=>item.FieldId).ToArray(),related=Related(slot.Target).Select(item=>item.FieldId).ToArray()});
                    var insertion=blueprints.Insertion(target)!;
                    var relations=blueprints.VisibleCells(target.ObjectId,journal).ToDictionary(item=>item.Presence.FieldId,
                        item=>Related(item.Presence).Select(key=>key.FieldId).ToArray(),StringComparer.Ordinal);
                    if(blueprints.SerialGroup(target.ObjectId) is { } serial)
                        relations.Add(serial.FieldId,Related(serial).Select(item=>item.FieldId).ToArray());
                    foreach(var slot in blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)))
                        relations[slot.Target.FieldId]=Related(slot.Target).Select(key=>key.FieldId).ToArray();
                    foreach(var entry in insertion.Bindings())
                        relations[entry.Target.FieldId]=Related(entry.Target).Select(key=>key.FieldId).ToArray();
                    foreach(var presenceTarget in insertion.LocalPresenceTargets())relations[presenceTarget.FieldId]=Related(presenceTarget).Select(key=>key.FieldId).ToArray();
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="cell-inserted",id=target.ObjectId,
                            fields=addedFields.Concat(insertion.Bindings().Select(entry=>BindingField(insertion,entry,recipient.Role.Write))).ToArray(),relations});

                }
                if(localCreation||localPresence)
                {
                    var insertion=blueprints.Insertion(target)!;
                    var relations=insertion.Bindings().Select(entry=>entry.Target).Concat(insertion.LocalPresenceTargets())
                        .Concat(blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)).Select(slot=>slot.Target))
                        .Concat(blueprints.VisibleCells(target.ObjectId,journal).Select(cell=>cell.Presence))
                        .Distinct().ToDictionary(key=>key.FieldId,key=>Related(key).Select(item=>item.FieldId).ToArray(),StringComparer.Ordinal);
                    if(blueprints.SerialGroup(target.ObjectId) is { } serial)
                        relations[serial.FieldId]=Related(serial).Select(key=>key.FieldId).ToArray();
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="cell-inserted",id=target.ObjectId,
                            fields=insertion.Bindings().Select(entry=>BindingField(insertion,entry,recipient.Role.Write))
                                .Concat(insertion.LocalPresenceTargets().Select(key=>LocalPresenceField(insertion,key,recipient.Role.Write))).ToArray(),relations});
                }
                var view=blueprints.FindScope(target.ObjectId)!.ViewTarget;
                var viewValue=journal.Get(view);
                var graph=Graph(view,viewValue.Value);
                var scopeInsertion=blueprints.Insertion(target)!;
                var slotOptions=binding is not null?null:scopeInsertion.Slots(target.ObjectId).Where(slot=>!journal.Contains(slot.Target))
                    .ToDictionary(slot=>slot.Target.FieldId,slot=>scopeInsertion.SlotOutputs(slot,journal),StringComparer.Ordinal);
                var options=binding is not null?null:scopeInsertion.Bindings().ToDictionary(entry=>entry.Target.FieldId,
                    entry=>scopeInsertion.BindingOptions(entry,journal),StringComparer.Ordinal);
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph,graphRevision=GraphRevision(view),bindingOptions=options,slotOptions,localChoices=scopeInsertion.LocalChoices(journal)});
                notice=new {kind=localCreation?"local-committed":"committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,graph=(object?)null};
            }
            else if (createdName is not null)
            {
                string? createdId=null;
                if(creation!.IsPresence(createdName))
                {
                    string objectId=creation.Id(createdName);
                    bool present=stored.GetBoolean();
                    var changedFields=new List<CreatedField>();
                    if(present)
                    {
                        PublishObject(createdName);
                        createdId=objectId;
                        foreach(var field in objectFields[objectId])
                        {
                            var current=journal.Get(new(objectId,field.Name));
                            changedFields.Add(new(objectId,field.Name,current.Version,field.Type,current.Value));
                        }
                    }
                    else
                    {
                        foreach(var field in objectFields[objectId])
                        {
                            var key=new RevisionTarget(objectId,field.Name);
                            var current=journal.Get(key);
                            changedFields.Add(new(objectId,field.Name,current.Version,field.Type,current.Value));
                            descriptors.Remove(key);
                        }
                        objectFields.Remove(objectId);
                    }
                    // Only indexed compatible selector targets receive this
                    // presence delta; no unrelated declaration scan.
                    foreach(var choiceTarget in references?.TargetsForChoice(objectId)??[])
                        foreach(var recipient in Viewers(choiceTarget).Where(session=>session.Role.Read.Contains(objectId)))
                            Emit(recipient,choiceTarget,new {kind="reference-choice",id=choiceTarget.ObjectId,field=choiceTarget.FieldId,choice=objectId,present});
                    // Keep the read authority for parked windows; a deleted
                    // object cannot be opened or written, and is not listed.
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(objectId)))
                    {
                        Advertise(recipient,objectId,present);
                        Emit(recipient,new(objectId,""),new FieldsCreatedNotice(present?"fields-created":"fields-removed",changedFields.ToArray()));
                    }
                }
                else if(creation.IsField(createdName))
                {
                    bool removed=creation.IsRemove(createdName);
                    string fieldName=p.Affected[0].Field;
                    var schema=creation.SchemaViewFor(createdName,journal)!;
                    // Every object field in the validated transaction becomes
                    // visible/unavailable only after the durable grouped append.
                    var addedFields=new List<CreatedField>();
                    foreach(var added in p.Affected.Skip(1))
                    {
                        var addedTarget=new RevisionTarget(added.Id,added.Field);
                        var savedField=journal.Get(addedTarget);
                        string type;
                        if(removed)
                        {
                            type=descriptors[addedTarget].Type;
                            descriptors.Remove(addedTarget);
                            objectFields[added.Id]=objectFields[added.Id].Where(field=>field.Name!=fieldName).ToArray();
                        }
                        else
                        {
                            type=schema.Fields[fieldName];
                            var field=new TargetProjectField(fieldName,type,true,savedField.Value);
                            objectFields[added.Id]=[..objectFields[added.Id],field];
                            descriptors.Add(addedTarget,field);
                        }
                        addedFields.Add(new(added.Id,fieldName,savedField.Version,type,savedField.Value));
                    }
                    foreach(var recipient in sessions.Values)
                    {
                        var visible=addedFields.Where(field=>recipient.Role.Read.Contains(field.Id)&&CanReadField(recipient.Role,new(field.Id,field.Field))).ToArray();
                        if(visible.Length!=0)Emit(recipient,new(visible[0].Id,fieldName),new FieldsCreatedNotice(removed?"fields-removed":"fields-created",visible));
                    }
                }
                else
                {
                    PublishObject(createdName);
                    createdId=creation.Id(createdName);
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(createdId)))
                        Advertise(recipient,createdId);
                }
                if(creation.Pair)
                {
                    var schema=creation.SchemaViewFor(createdName,journal)!;
                    PublishSchema(schema,true);
                    if(integrated)
                    {
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                            Emit(recipient,target,new SchemaEditNotice("schema-updated",target.ObjectId,schema));
                    }
                    else foreach(var recipient in Viewers(target))
                        Emit(recipient,target,new {kind="schema-updated",id=target.ObjectId,schema});
                }
                notice = new {kind="creation-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId,participant=author.Role.Name,revision=commit.Revision};
            }
            else if (dynamicSchemas.IsDynamic(target))
            {
                var addition = SchemaAddTarget.Read(saved.Value);
                notice = new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=addition.Value,type=addition.Type,participant=author.Role.Name,revision=commit.Revision};
            }
            else if(schemaParents?.IsTarget(target)==true)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousParent=schemaParents.Previous(target.ObjectId)};
            else if(SchemaParentCatalog.IsValue(target))
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=schemaParents?.PreviousValue(target)};
            else if(functions?.IsReorder(target)==true)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=blueprints.PreviousReorder(target.ObjectId)};
            else if(typedData?.Find(target) is not null)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=typedData.Previous(target)};
            else if(target.FieldId==SemanticDeclarationCreation.Parent)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousParent=semantic!.PreviousParent(target.ObjectId)};
            else notice = new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,graph=Graph(target,saved.Value),graphRevision=GraphRevision(target)};
            foreach(var recipient in Viewers(p)) EmitProposal(recipient,p,notice);
            if(!enumEdit&&blueprints.FindScope(target.ObjectId)?.Routes is { } sourceEditor&&sourceEditor.EnumForSource(target) is not null)PublishFlow(p,sourceEditor);
            if(!relocation&&blueprints.FindScope(target.ObjectId)?.Insertion is { } relocationInsertion&&
                (insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localPresence||relocationInsertion.RelocationStructural(target)))
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="relocation-projected",id=target.ObjectId,fields=Array.Empty<object>(),
                        relocation=RelocationField(relocationInsertion,recipient.Role.Write),active=relocationInsertion.Relocation.Active});
            FinishNegotiation(p,journal.Revision);
            Finish(p);
            return Results.Json(SavedResponse(target,saved,commit.Revision,insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localPresence||routeEdit||enumEdit||relocation?author.Cursor:null));
        }
        catch(RevisionFrameLimitException)
        {
            Cancel(p);
            return Results.Json(new {error="Atomic transaction exceeds journal frame limit",code="transaction_limit"},statusCode:413);
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException)
        {
            foreach(var pendingProposal in proposals.Values.ToArray())Cancel(pendingProposal);
            return Results.Conflict(new {error="Storage uncertain; input retained",code="journal_uncertain"});
        }
    }

    ManagedResourceLedger? managedResources;
    ManagedResourceLedger? Resources(bool create)
    {
        if(homeApproval is null||workspaceKey is null||journal.IsUncertain)throw new InvalidOperationException("Approved Home project required");
        directory.VerifyDirectory();
        if(managedResources is null)
        {
            bool exists=directory.JournalExists(ManagedResourceLedger.Name);
            if(!exists&&!create)return null;
            managedResources=new ManagedResourceLedger(directory,!exists,workspaceKey);
        }
        return managedResources;
    }
    internal object LoadResources(){lock(gate)return Resources(false)?.Load()??ManagedResourceLedger.Empty();}
    internal object ImportResource(ManagedResourceLedger.ImportRequest request)
    {
        lock(gate)
        {
            if(!ManagedResourceLedger.ValidRequest(request))throw new InvalidOperationException("Exact bounded resource copy required");
            var resources=Resources(false);
            if(resources is null&&request.Revision!=0)throw new InvalidOperationException("Stale resource revision");
            return (resources??Resources(true)!).Import(request);
        }
    }
    internal object ChangeResourceLayout(ManagedResourceLedger.LayoutRequest request)
    {
        lock(gate)
        {
            var resources=Resources(false);
            if(resources is null&&!ManagedResourceLedger.ValidInitialLayout(request))throw new InvalidOperationException("No managed resource layout");
            return (resources??Resources(true)!).ChangeLayout(request,
                rigAssets?.References(journal).Select(reference=>reference.Id).ToHashSet(StringComparer.Ordinal));
        }
    }
    internal object ReadResource(ManagedResourceLedger.ReadRequest request)
    {lock(gate)return (Resources(false)??throw new InvalidOperationException("No managed resource copy")).Read(request);}
    internal void VerifyPictureReferences()
    {
        var refs=rigAssets?.References(journal)??[];
        if(refs.Length!=0&&Resources(false)?.VerifyPictures(refs)!=true)
            throw new InvalidDataException("Confirmed picture references require their exact active managed resource copies");
    }
    internal sealed record HomeSnapshot(string Path,long Revision,string Approval,string Digest,ManagedResourceLedger.ExportCopy? Resources=null);
    internal static TargetCollaborationProbe OpenHome(string store,bool create,byte[]? imported,string approval,string? ownerEnrollment=null,bool restoringResources=false,bool closedDataOnly=false)
    {
        try{return new(store,0,create,true,imported,approval,ownerEnrollment,restoringResources,closedDataOnly:closedDataOnly);}
        catch(RevisionCheckpointRestoreException) when(!create)
        {
            // A partially applied semantic index is never reused. Fresh
            // admission acquires the original writer lease and validates
            // every authoritative frame with the original replay path.
            return new(store,0,false,true,imported,approval,ownerEnrollment,restoringResources,allowCheckpoint:false,checkpointStatus:"fallback",closedDataOnly:closedDataOnly);
        }
    }
    string[] CurrentHomeTargets()=>projectConfig?.Targets(journal)??homeTargets;
    internal object HomeInfo()
    {
        lock(gate)
        {
            var targets=CurrentHomeTargets();
            return new {name=projectName,revision=journal.Revision,targets,runnableTargets=targets.Where(target=>target!="linux"||OperatingSystem.IsLinux()).ToArray(),
                configurationVersion=projectConfig?.SettingsVersion(journal)??0,uncertain=journal.IsUncertain,checkpointReplay=journal.Replay,journalOpenMilliseconds};
        }
    }
    internal object CheckpointHome(long expected)
    {
        lock(gate)
        {
            if(checkpointStore is null||homeBaseline is null||homeVerify is null||homeApproval is null||
                journal.IsUncertain||journal.Revision!=expected||expected<=0)
                throw new InvalidOperationException("Exact current confirmed Home revision required");
            void VerifyLive()
            {
                try{homeVerify();directory.VerifyBaselineContents(homeBaseline);directory.VerifyJournal(journalFile);}
                catch(Exception error) when(error is IOException or UnauthorizedAccessException){journal.BlockForExternalChange();throw;}
            }
            VerifyLive();
            var result=checkpointStore.Publish(journal);
            VerifyLive();
            return result;
        }
    }
    internal HomeProjectSettings? HomeSettings(string? selectedPack)
    {
        lock(gate)
        {
            if(homeSettings is null)return null;
            var approvedPack=selectedPack is not null&&projectConfig?.Find(selectedPack) is not null?selectedPack:null;
            var choice=projectConfig?.Current(journal);
            var packs=homeSettings.Packs.Select(pack=>choice is null||pack.Namespace!=choice.Pack?pack:pack with{Registered=choice.Mode!="disabled",Direct=choice.Mode is "installed" or "entry"}).ToList();
            if(projectConfig?.Imported is { } imported)
                foreach(var part in imported.Parts())
                {
                    var manifest=new Confectory.Core.Parser(Confectory.Headless.Legacy.LegacyRead.Decode(part.Files[part.ManifestFile]),part.ManifestFile).ParseManifest();
                    packs.Add(new(part.Namespace,part.Version,"Locally approved exact source",part.Namespace==imported.Namespace&&
                        choice?.Pack==imported.Namespace&&choice.Mode is "installed" or "entry",
                        manifest.Dependencies.Select(row=>new HomeProjectSettings.Dependency(row.Key,row.Value.Version)).ToArray(),
                        choice?.Pack==imported.Namespace&&choice.Mode!="disabled",part.Digest));
                }
            return homeSettings with{Entry=projectConfig?.Entry(choice)??homeSettings.Entry,ConfigurationVersion=projectConfig?.SettingsVersion(journal)??0,
                Mode=choice?.Mode,ConfigurationPack=approvedPack,
                Targets=homeSettings.Targets.Select(target=>target with{Enabled=choice is null||choice.Targets.Contains(target.Name,StringComparer.Ordinal)}).ToArray(),
                Packs=packs.ToArray()};
        }
    }
    // Only the operator console invokes this. The pseudo-project target is
    // not an editable catalog object and browser proposal/submit cannot
    // authorize it. The expected global revision binds the precise intent.
    internal object ConfigureHome(long expected,string? pack,string mode,string[] targets)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision)
                throw new InvalidOperationException("Exact current confirmed project revision required");
            var value=projectConfig.Encode(new(pack,mode,targets));
            if(!projectConfig.Valid(projectConfig.Target,value))
                throw new InvalidOperationException("Only approved isolated local candidate and native target mappings are eligible");
            if(projectConfig.Current(journal) is { } prior&&prior.Pack is not null&&prior.Pack!=pack)
                throw new InvalidOperationException("Cannot replace the selected candidate identity");
            if(journal.Contains(projectConfig.Target)&&JsonElement.DeepEquals(journal.Get(projectConfig.Target).Value,value))
                throw new InvalidOperationException("No net configuration change");
            try
            {
                var commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.Author,[new(projectConfig.Target,projectConfig.Version(journal),value)]);
                if(pack is not null&&projectConfig.Find(pack) is { } candidate)
                    foreach(string id in candidate.Ids)
                    foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(id)))
                        Emit(session,new(id,""),new CatalogEntryNotice("catalog-entry",id,Describe(session.Role,id)));
                return new{revision=commit.Revision,configurationVersion=projectConfig.SettingsVersion(journal),mode,pack,targets};
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {foreach(var pending in proposals.Values.ToArray())Cancel(pending);throw;}
        }
    }
    void PublishImportedPack(bool notify)
    {
        if(projectConfig?.Imported is not { } pack)return;
        catalog.PublishImportedPack(pack,projectConfig.ImportVersion(journal));
        foreach(string id in projectConfig.Find(pack.Namespace)!.Ids)
        {
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
            if(!notify)continue;
            foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(id)))
            {
                Advertise(session,id);
                var definition=catalog.ReadDefinition(id)!;
                Emit(session,new(id,"$definition"),new{kind="pack-definition",id,definition.Version,definition.Value});
            }
        }
    }
    internal void RequireHomePack(long expected,string selected,LocalPackSnapshot snapshot)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision||
                snapshot.Namespace!=selected||!projectConfig.ValidImport(snapshot,projectConfig.Current(journal)))
                throw new InvalidOperationException("Exact current project revision, isolated pack identity and compatible new version required");
        }
    }
    internal object ImportHomePack(long expected,string selected,LocalPackSnapshot snapshot)
    {
        lock(gate)
        {
            RequireHomePack(expected,selected,snapshot);
            try
            {
                var commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.ImportAuthor,
                    [new(projectConfig!.ImportTarget,projectConfig.ImportVersion(journal),snapshot.Encode())]);
                PublishImportedPack(true);
                return new{revision=commit.Revision,configurationVersion=projectConfig.SettingsVersion(journal),pack=snapshot.Summary()};
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException)
            {foreach(var pending in proposals.Values.ToArray())Cancel(pending);throw;}
        }
    }
    internal ContextInvocation ValidateHomeContext(ContextInvocation request,long revision)
    {
        lock(gate)
        {
            if(homeApproval is null||journal.IsUncertain||revision!=journal.Revision||!CatalogContains(request.Selected))
                throw new InvalidOperationException("Current selected confirmed project object required");
            var role=roles[Tokens["writerA"]];
            if(request.Selection.Length>32||request.Selection.Any(id=>id is null||!role.Read.Contains(id)||!CatalogContains(id)||Describe(role,id).Kind!="object"))
                throw new InvalidOperationException("Context selection is unavailable");
            var action=catalog.ContextActions(id=>role.Read.Contains(id)&&semantic?.Retired(id)!=true).SingleOrDefault(item=>item.Owner==request.Owner&&item.Function==request.Function&&item.Provider==request.Provider)
                ??throw new InvalidDataException("Registered context action required");
            var normalized=action.Normalize(request);
            for(int i=0;i<action.Inputs.Length;i++)
                if(ContextValueContract.ObjectBinding(normalized.Args[i]) is { } bound)
                {
                    string? schema=Describe(role,bound).Schema;var seen=new HashSet<string>(StringComparer.Ordinal);
                    while(schema is not null&&schema!=action.Contracts![i].Information&&seen.Add(schema))
                        schema=catalog.VisibleRelation(schema,"extends",role.Read.Contains);
                    if(schema!=action.Contracts![i].Information)
                        throw new InvalidDataException("Selected object is not compatible with the nominal value contract");
                }
            return normalized;
        }
    }
    internal HomeSnapshot CaptureHomeSnapshot(long revision,string target,long? resourceRevision=null,bool capturePictures=false)
    {
        lock(gate)
        {
            if(homeBaseline is null||homeVerify is null||homeApproval is null||journal.IsUncertain||
                revision!=journal.Revision||!CurrentHomeTargets().Contains(target,StringComparer.Ordinal))
                throw new InvalidOperationException("Exact current approved confirmed revision and target required");
            if(target=="linux"&&!OperatingSystem.IsLinux())throw new PlatformNotSupportedException("Linux target requires Linux host");
            void VerifyLive()
            {
                try{homeVerify();directory.VerifyBaselineContents(homeBaseline);directory.VerifyJournal(journalFile);}
                catch(Exception error) when(error is IOException or UnauthorizedAccessException){journal.BlockForExternalChange();throw;}
            }
            VerifyLive();VerifyPictureReferences();
            ManagedResourceLedger.ExportCopy? resources=null;
            if(resourceRevision is not null)
            {
                var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(homeBaseline)!;
                if(baseline.CreatorHash is not null||baseline.DurableCollaboration)throw new InvalidOperationException("Creator-enrolled export requires separate authority");
                resources=Resources(false)?.Export(resourceRevision.Value)??(resourceRevision==0?new(0,[],[]):throw new InvalidOperationException("Exact resource revision required"));
            }
            else if(capturePictures&&rigAssets?.References(journal) is {Length:>0} pictures)
                resources=(Resources(false)??throw new InvalidDataException("Confirmed managed pictures unavailable")).CapturePictures(pictures);
            string path=Path.Combine(Path.GetTempPath(),"confectory-home-snapshot-"+Guid.NewGuid().ToString("N"));
            using var snapshot=TargetJournalDirectory.Open(path,true);
            var (bytes,verify)=snapshot.OpenBaseline(homeBaseline);
            if(!bytes.AsSpan().SequenceEqual(homeBaseline))throw new IOException("Snapshot baseline bytes differ");
            using var copy=snapshot.OpenJournal(true);
            journal.CopyConfirmedTo(copy);
            snapshot.VerifyJournal(copy);verify();snapshot.CompleteInitialization();
            VerifyLive();
            return new(path,revision,homeApproval,OverlayBuild.SnapshotDigest(bytes,copy),resources);
        }
    }
    IResult ReadPublicProjection(Session session,ConfirmedPublicProjection.Request request)
    {
        if(publicProjection is null||!FullRole(session.Role)||!session.Role.Read.Contains(request.Id)||!CatalogContains(request.Id))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Confirmed revision requires recovery"});
        try
        {
            if(request.Implementation is { } implementation&&request.Variant=="common"&&session.Role.Read.Contains(implementation)&&
                CatalogContains(implementation)&&blueprints.FindScope(implementation) is { } scope)
            {
                var document=Describe(session.Role,implementation).Document;
                var graph=scope.View(journal);
                if(document?.Function!=request.Id||!document.Variants.Any(variant=>variant.Target=="common"&&variant.SourceKind=="blueprint")||
                    graph["feature"]?.ToString()!=request.Id)return Results.Conflict(new{error="Exact admitted native Blueprint variant required"});
                return Results.Json(new{metadata=publicProjection.Metadata(request.Id)??new{id=request.Id,description="",help=Array.Empty<object>()},
                    sourceVersion=scope.Revision(journal),sourceRevision=journal.Revision,status="current",
                    artifact=BlueprintPublicProjection.Create(implementation,graph,session.Role.Read.Contains)});
            }
            return Results.Json(publicProjection.Read(request,session.Role.Read.Contains));
        }
        catch(Exception error) when(error is InvalidOperationException or ArgumentException){return Results.Conflict(new{error="Exact admitted public declaration or variant unavailable"});}
    }
    void WakeProjection()
    {
        if(projectionStop is not null&&projectionWake.CurrentCount==0)
            projectionWake.Release();
    }
    internal void EnableLocalProjectionMaintenance()
    {
        lock(gate)
        {
            if(homeApproval is null||publicProjection is null||projectionStop is not null)
                throw new InvalidOperationException("Explicit admitted local projection callback required");
            projectionStop=new CancellationTokenSource();
            var stop=projectionStop.Token;
            projectionLoop=Task.Run(async()=>
            {
                try
                {
                    while(true)
                    {
                        await projectionWake.WaitAsync(stop);
                        // Coalesce accepted changes before analysis; no timer
                        // work for ordinary typing or non-function saves.
                        await Task.Delay(250,stop);
                        try
                        {
                            while(!stop.IsCancellationRequested)
                            {
                                lock(gate)if(publicProjection.Pending().Length==0||journal.IsUncertain)break;
                                if(!MaintainBatch(null,out bool more)||!more)break;
                            }
                        }
                        catch(Exception error) when(error is IOException or InvalidOperationException or ArgumentException or JsonException or BuildError)
                        {
                            // Keep the pending revision and refuse stale output.
                            // Operator can inspect/retry via the explicit route.
                        }
                    }
                }
                catch(OperationCanceledException) when(stop.IsCancellationRequested){}
            });
            WakeProjection();
        }
    }
    internal object MaintainPublicProjection(ConfirmedPublicProjection.Key? key)
    {
        lock(projectionMaintenanceGate)return MaintainCore(key,out _,out _);
    }
    bool MaintainBatch(ConfirmedPublicProjection.Key? key,out bool more)
    {
        lock(projectionMaintenanceGate){_=MaintainCore(key,out bool accepted,out more);return accepted;}
    }
    object MaintainCore(ConfirmedPublicProjection.Key? key,out bool accepted,out bool more)
    {
        ConfirmedPublicProjection.Input[] batch;
        lock(gate)
        {
            if(homeApproval is null||publicProjection is null||journal.IsUncertain)throw new InvalidOperationException("Approved current project required");
            batch=publicProjection.Capture(key);
        }
        var result=new List<object>();accepted=batch.Length>0;
        foreach(var input in batch)
        {
            // No project lock held while parsing. Only the captured current
            // accepted body, never browser drafts or original source.
            var artifact=ConfirmedPublicProjection.Analyze(input);
            lock(gate)
            {
                bool published=!journal.IsUncertain&&publicProjection.Publish(input,artifact);
                accepted&=published;
                if(published)
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(input.Function)&&session.Role.Read.Contains(input.Implementation)))
                        Emit(recipient,new(input.Function,""),new{kind="projection-current",id=input.Function,implementation=input.Implementation,variant=input.Variant,sourceVersion=input.Version,sourceRevision=input.Revision});
                result.Add(new{input.Function,input.Implementation,input.Variant,input.Version,input.Revision,accepted=published});
            }
        }
        lock(gate){var pending=publicProjection.Pending();more=pending.Length>0;return new{results=result.ToArray(),pending};}
    }
    internal static void MapHomeRoutes(WebApplication app,Func<string,TargetCollaborationProbe?> project)
    {
        var group=app.MapGroup("/project/{id}");
        IResult Route(string id,Func<TargetCollaborationProbe,IResult> action)=>project(id) is { } state?action(state):Results.NotFound();
        group.MapGet("/",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","target-collaboration.html"),"text/html")));
        group.MapGet("/private-draft-save.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","private-draft-save.js"),"text/javascript")));
        group.MapPost("/api/chat/send",(string id,HttpContext c,ChatRequest request)=>Route(id,state=>state.WithSession(c,s=>state.ChatSend(s,request))));
        group.MapGet("/api/chat/history",(string id,HttpContext c,int? before)=>Route(id,state=>state.WithSession(c,s=>state.ChatHistory(s,before))));
        group.MapGet("/yogi-capture.js",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,_=>Results.Bytes(NativeYogiDelivery.CaptureLibrary(),"text/javascript")):Results.StatusCode(403));
        group.MapPost("/api/yogi/prepare",(string id,HttpContext c,NativeYogiDelivery.Prepare request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiPrepare(s,request))):Results.StatusCode(403));
        group.MapPost("/api/yogi/send",(string id,HttpContext c,NativeYogiDelivery.Request request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiSend(s,request))):Results.StatusCode(403));
        group.MapGet("/api/yogi/read",(string id,HttpContext c,string message)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiRead(s,message))):Results.StatusCode(403));
        group.MapGet("/api/yogi/history",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.YogiHistory)):Results.StatusCode(403));
        group.MapGet("/api/chat/file",(string id,HttpContext c,string message)=>Route(id,state=>state.WithSession(c,s=>state.ChatFile(s,message))));
        group.MapPost("/api/join",(string id,JoinRequest request)=>Route(id,state=>state.Join(request)));
        group.MapPost("/api/connect",(string id,HttpContext c)=>Route(id,state=>state.Connect(c)));
        group.MapPost("/api/disconnect",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.Disconnect)));
        group.MapPost("/api/preview",(string id,HttpContext c,ReadRequest request)=>Route(id,state=>state.Preview(c,request)));
        group.MapPost("/api/public-projection",(string id,HttpContext c,ConfirmedPublicProjection.Request request)=>Route(id,state=>state.WithSession(c,session=>state.ReadPublicProjection(session,request))));
        group.MapGet("/api/rig/picture-choices",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.RigPictureChoices)):Results.StatusCode(403));
        group.MapPost("/api/rig/picture-read",(string id,HttpContext c,RigAssetCatalog.PictureRef request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.RigPictureRead(s,request))):Results.StatusCode(403));
        group.MapPost("/api/rig/preview",(string id,HttpContext c,RigAssetCatalog.PreviewRequest request)=>Route(id,state=>state.WithSession(c,s=>state.RigPreview(s,request))));
        group.MapPost("/api/read",(string id,HttpContext c,ReadRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Read(s,request))));
        group.MapGet("/api/relations-map",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.RelationsMap)));
        group.MapGet("/api/table-undo",(string id,HttpContext c,long revision)=>Route(id,state=>state.WithSession(c,s=>state.TableUndo(s,revision))));
        group.MapGet("/api/semantic-group",(string id,HttpContext c,string subject)=>Route(id,state=>state.WithSession(c,s=>state.SemanticGroupPlan(s,subject))));
        group.MapGet("/api/conflicts",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.NegotiationList)));
        group.MapPost("/api/conflicts/action",(string id,HttpContext c,NegotiationRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Negotiate(s,request))));
        group.MapPost("/api/issues/disposition",(string id,HttpContext c,IncidentDispositionRequest request)=>Route(id,state=>state.WithSession(c,s=>state.DispositionIncident(s,request))));
        group.MapGet("/api/issues",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.Issues)));
        group.MapGet("/api/history",(string id,HttpContext c,long? before,int? limit)=>Route(id,state=>state.WithSession(c,s=>state.History(s,before,limit))));
        group.MapGet("/api/events",(string id,HttpContext c,long after)=>Route(id,state=>state.WithSession(c,s=>state.Events(s,after,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)))));
        group.MapPost("/api/propose",(string id,HttpContext c,ProposeRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Propose(s,request))));
        group.MapPost("/api/vote",(string id,HttpContext c,VoteRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Vote(s,request))));
        group.MapPost("/api/submit",(string id,HttpContext c,SubmitRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Submit(s,request))));
    }

    public static async Task Run(string directory,int port,int count,bool create,bool overlay=false,byte[]? imported=null)
    {
        using var state=new TargetCollaborationProbe(directory,count,create,overlay,imported);
        var builder=WebApplication.CreateBuilder(new WebApplicationOptions{Args=[],ContentRootPath=AppContext.BaseDirectory});
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(o=>o.Listen(IPAddress.Loopback,port));
        var app=builder.Build();
        NativeWorkspaceBundle.Map(app);
        NativeElementViewBundle.Map(app);
        app.Use(async (c,next)=>
        {
            if(!IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)||c.Request.Host.Host is not ("localhost" or "127.0.0.1"))
            {c.Response.StatusCode=403;return;}
            c.Response.Headers.CacheControl="no-store";
            await next();
        });
        app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","target-collaboration.html"),"text/html"));
        app.MapGet("/private-draft-save.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","private-draft-save.js"),"text/javascript"));
        app.MapPost("/api/connect",(HttpContext c)=>state.Connect(c));
        app.MapPost("/api/disconnect",(HttpContext c)=>state.WithSession(c,state.Disconnect));
        app.MapPost("/api/preview",(HttpContext c,ReadRequest request)=>state.Preview(c,request));
        app.MapPost("/api/public-projection",(HttpContext c,ConfirmedPublicProjection.Request request)=>state.WithSession(c,s=>state.ReadPublicProjection(s,request)));
        app.MapPost("/api/rig/preview",(HttpContext c,RigAssetCatalog.PreviewRequest request)=>state.WithSession(c,s=>state.RigPreview(s,request)));
        app.MapPost("/api/read",(HttpContext c,ReadRequest request)=>state.WithSession(c,s=>state.Read(s,request)));
        app.MapGet("/api/relations-map",(HttpContext c)=>state.WithSession(c,state.RelationsMap));
        app.MapGet("/api/table-undo",(HttpContext c,long revision)=>state.WithSession(c,s=>state.TableUndo(s,revision)));
        app.MapGet("/api/semantic-group",(HttpContext c,string subject)=>state.WithSession(c,s=>state.SemanticGroupPlan(s,subject)));
        app.MapGet("/api/conflicts",(HttpContext c)=>state.WithSession(c,state.NegotiationList));
        app.MapPost("/api/conflicts/action",(HttpContext c,NegotiationRequest request)=>state.WithSession(c,s=>state.Negotiate(s,request)));
        app.MapPost("/api/issues/disposition",(HttpContext c,IncidentDispositionRequest request)=>state.WithSession(c,s=>state.DispositionIncident(s,request)));
        app.MapGet("/api/issues",(HttpContext c)=>state.WithSession(c,state.Issues));
        app.MapGet("/api/history",(HttpContext c,long? before,int? limit)=>state.WithSession(c,s=>state.History(s,before,limit)));
        app.MapGet("/api/events",(HttpContext c,long after)=>state.WithSession(c,s=>state.Events(s,after,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!))));
        app.MapPost("/api/propose",(HttpContext c,ProposeRequest request)=>state.WithSession(c,s=>state.Propose(s,request)));
        app.MapPost("/api/vote",(HttpContext c,VoteRequest request)=>state.WithSession(c,s=>state.Vote(s,request)));
        app.MapPost("/api/submit",(HttpContext c,SubmitRequest request)=>state.WithSession(c,s=>state.Submit(s,request)));
        Console.WriteLine("READY "+JsonSerializer.Serialize(new {port,tokens=state.Tokens}));
        await app.RunAsync();
    }
    public void Dispose()
    {
        projectionStop?.Cancel();projectionLoop?.GetAwaiter().GetResult();projectionStop?.Dispose();projectionWake.Dispose();
        collaboration?.Dispose();
        incidents?.Dispose();
        managedResources?.Dispose();
        publicProjection?.Dispose();
        journalFile.Dispose();
        directory.Dispose();
    }
}
