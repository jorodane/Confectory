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
internal sealed partial class TargetCollaborationProbe : IDisposable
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
    readonly MixedAuthoredSave mixedSave;
    readonly Dictionary<RevisionTarget, SchemaAddTarget> schemaAdds;
    readonly DynamicSchemaTargets dynamicSchemas;
    readonly ObjectCreationSpec? creation;
    readonly FunctionCreation? functions;
    readonly TargetBodySpec? targetBodies;
    readonly DeclarationReservations reservations;
    readonly SemanticDeclarationCreation? semantic;
    readonly SemanticProjectCatalog catalog;
    readonly NativePresentation presentation;
    readonly RigAssetCatalog? rigAssets;
    readonly RigAssetCatalog.PictureRef[] registeredPictures;
    readonly NominalTypeCatalog? nominal;
    readonly ReferenceFieldCatalog? references;
    readonly TypedDataCatalog? typedData;
    WidgetLayouts? Widgets=>typedData?.Widgets??functions?.GameWidgets;
    bool WidgetOwner(Role role)=>Widgets is not null&&homeApproval is not null&&!role.Participant&&
        role.Write&&role==roles[Tokens["writerA"]]&&FullRole(role);
    bool CanName(Role role,string id,bool asObject=false)=>WidgetOwner(role)&&ActiveEntry(role,id)&&
        presentation.LinkableElement(id,asObject)&&Describe(role,id).Ownership!="approved-candidate";
    bool ValidWidgetSave(Role role,IEnumerable<RevisionChange> changes,bool human,string? replacePicture=null,bool inverse=false)
    {
        if(Widgets is not {} widgets)return true;
        var staged=changes.ToArray();
        foreach(var c in staged.Where(c=>presentation.LanguageMetadata(c.Target))){
            if(presentation.IsNounLink(c.Target)&&(!human||!WidgetOwner(role)||
                c.Value.GetString() is {Length:>0} target&&!CanName(role,target)))return false;
            if(presentation.SentenceObjects(c.Target,c.Value.GetString()!).Any(id=>!CanName(role,id,true)))return false;
        }
        if(staged.Any(c=>presentation.CaptionTarget(c.Target)&&CaptionChoices(role,c.Target.ObjectId,false)==null)||
            staged.Any(c=>widgets.ScopedTrack(c.Target)||c.Target.FieldId=="Button")&&
                presentation.CueBlocker(staged,k=>journal.Contains(k)?journal.Get(k):null)!=null)return false;
        foreach(var edit in changes.Where(c=>presentation.BoundSurface(c.Target))){
            if(!DisplayAccess(role,edit.Target)||edit.Value.ValueKind!=JsonValueKind.String)return false;
            if(edit.Value.GetString() is not {Length:>0} raw)continue;
            try{
                using var d=JsonDocument.Parse(raw);
                if(!LanguageVisible(role,d.RootElement.GetProperty("sentence").GetString()!))return false;
                if(presentation.DisplayCall(edit.Target.ObjectId,d.RootElement) is {} call&&
                    (!VisibleReference(role,call.Function)||!VisibleReference(role,call.Provider)))return false;
            }catch(Exception e) when(e is InvalidDataException or InvalidOperationException or KeyNotFoundException or JsonException){return false;}
        }
        if(staged.Any(c=>widgets.IOLink(c.Target)||widgets.IOType(c.Target.ObjectId)!=null||creation?.IOCreation(c.Target)==true)&&!WidgetOwner(role))return false;
        foreach(var link in staged.Where(c=>widgets.IOLink(c.Target))){
            if(!widgets.AcceptsLink(link.Target.FieldId,link.Value))return false;
            if(link.Value.GetString() is {Length:>0} id&&(!ActiveEntry(role,id)||!CanReadField(role,new(id,"Name"))))return false;
        }
        if(functions?.ValidInputs(changes,t=>journal.Get(t).Value)==false)return false;
        foreach(var c in changes.Where(c=>GameButton(c.Target)&&FunctionCreation.IsManagedCall(c.Value)))
            if(!WidgetOwner(role)||Resources(false) is not {} ledger||
                !FunctionCreation.ReferencesOf(c.Value).All(ledger.VerifyReference))return false;
        foreach(var change in changes)
            if((widgets.OwnerOnlyReference(change.Target)||creation?.TextCreation(change.Target)==true||creation?.DocumentCreation(change.Target)==true||creation?.EmbedCreation(change.Target)==true)&&(!human||!WidgetOwner(role)))return false;
            else if(creation?.MarkerName(change.Target) is {} key&&creation.IsReuse(key)&&creation.SchemaFor(key)==WidgetLayouts.Button){
                if(!human||!WidgetOwner(role))return false;
                var image=change.Value.GetProperty("Image");
                if(widgets.SpriteLink(image)){
                    if(WidgetLayouts.Picture(journal.Get(new(image.GetString()![7..],"SourceImage")).Value)==null)return false;
                }else if(WidgetLayouts.Picture(image) is {} png&&Resources(false)?.VerifyPictures([png])!=true)return false;
            }
            else if(creation?.ImageCreation(change.Target)==true){
                if(!human||!WidgetOwner(role))return false;
                var picture=WidgetLayouts.Picture(change.Value.GetProperty("Image"));
                var png=picture==null?null:Resources(false)?.SpriteSource(picture);
                if(picture!=null&&png==null)return false;
                if(widgets.SizeToContent&&change.Value.GetProperty("SizeToContent").GetBoolean()&&
                    !WidgetLayouts.MatchesImageSize(change.Value.GetProperty,picture,_=>png))return false;
            }
            else if(creation?.SpriteCreation(change.Target)==true&&(!human||!WidgetOwner(role)||
                !widgets.ValidSpriteCreation(change.Value,reference=>Resources(false)?.SpriteSource(reference))))return false;
        if(!widgets.Valid(changes,t=>journal.Get(t).Value,sampleCount:w=>Resources(false)?.WaveSamples(w)??0,
            source:reference=>Resources(false)?.SpriteSource(reference)))return false;
        if(!SpriteSourcePlan(widgets,changes.ToArray(),replacePicture,inverse))return false;
        foreach(var change in changes.Where(c=>widgets.IsResource(c.Target)))
        {
            if(widgets.IOTrack(change.Target)){
                if(!WidgetOwner(role)||!widgets.ReadableTrack(change.Value,id=>LanguageVisible(role,id))||!inverse&&!ValidSpokenLinks(role,change.Target,change.Value))return false;
                continue;
            }
            if(!human||!WidgetOwner(role))return false;
            if(widgets.IsRegion(change.Target)||widgets.IsSprite(change.Target.ObjectId)||
                widgets.IsImage(change.Target)&&widgets.SpriteLink(change.Value))continue;
            if(widgets.IsSound(change.Target))
            {
                if(WidgetLayouts.Sound(change.Value) is {} sound&&Resources(false)?.VerifyWave(sound)!=true)return false;
            }
            else if(WidgetLayouts.Picture(change.Value) is {} image&&Resources(false)?.VerifyPictures([image])!=true)return false;
        }
        return true;
    }
    IResult WidgetWave(Session session,WidgetLayouts.WaveRef request)
    {
        if(!WidgetOwner(session.Role)||!Widgets!.SoundSlots.Any())return Results.StatusCode(403);
        try{return Results.Json((Resources(false)??throw new InvalidOperationException()).ReadWave(request));}
        catch(Exception error)when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current verified managed WAV unavailable"});}
    }
    IResult WidgetPicture(Session session,RigAssetCatalog.PictureRef request)
    {
        if(!WidgetOwner(session.Role))return Results.StatusCode(403);
        try{return Results.Json((Resources(false)??throw new InvalidOperationException()).ReadPicture(request));}
        catch(Exception error)when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current verified managed picture unavailable"});}
    }
    readonly KindAuthoring? kinds;
    readonly ContractAuthoring? contracts;
    readonly SchemaParentCatalog? schemaParents;
    readonly string projectName;
    readonly string? workspaceKey;
    readonly TargetProjectBaseline? homeProjection;
    readonly AuthoredSourceTarget[]? homeAuthored;
    readonly string? homeIdentity;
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

    sealed record Role(string Name, HashSet<string> Read, bool Write,bool Full=true,bool Participant=false,bool Scoped=false,HashSet<string>? AllowedWrites=null,HashSet<string>? Flows=null);
    // Roles and durable member hashes stay in the collaboration adapter.
    readonly Func<string,string,string,string> membership=LocalSessionAuthority.Create(128,300,countReservations:false);
    sealed record Invitation(string Participant,string Label,string Mode,string? Object,long Expires,string? Channel);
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
        public VariantPlan? VariantRequest;
        public RootPlan? RootRequest;
        public PartPlan? PartRequest;
        public Queue<Notice> Events { get; } = new();
        public Queue<RebuttalReceipt> Rebuttals { get; } = new();
        public Queue<string> ChatPending { get; } = new();
        public HashSet<string> ChatSeen { get; } = new(StringComparer.Ordinal);
        public Queue<string> YogiPending { get; } = new();
        public HashSet<string> YogiSeen { get; } = new(StringComparer.Ordinal);
        public long RecipientEpoch;
        public string? TeamStamp,TeamDigest;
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
    // The proposal carries only coordinates in an already readable rig.
    // A track creation/removal/rate change claims that joint's whole lane.
    internal sealed record JointSlot(string Action,string Joint,int Frame);
    static bool JointScope(string original,JointSlot[] scope,string? candidate)
    {
        try
        {
            if(scope.Length==0||scope.Distinct().Count()!=scope.Length)return false;
            var doc=JsonNode.Parse(original)!;
            var actions=doc["actions"]!.AsArray().ToDictionary(x=>x!["id"]!.ToString(),x=>x!,StringComparer.Ordinal);
            var joints=doc["joints"]!.AsArray().Select(x=>x!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
            if(scope.Any(k=>k==null||k.Frame is <-1 or >36000||!joints.Contains(k.Joint)||!actions.ContainsKey(k.Action)))return false;
            if(candidate==null)return true;
            var proposed=JsonNode.Parse(candidate)!;
            var updated=proposed["actions"]!.AsArray().ToDictionary(x=>x!["id"]!.ToString(),x=>x!,StringComparer.Ordinal);
            var actual=new HashSet<JointSlot>();
            foreach(var (id,action) in actions)
            {
                var after=updated[id];
                var tracks=action["jointTracksV1"]?.AsObject()??new JsonObject();
                var next=after["jointTracksV1"]?.AsObject()??new JsonObject();
                action.AsObject().Remove("jointTracksV1");after.AsObject().Remove("jointTracksV1");
                foreach(string joint in tracks.Select(p=>p.Key).Union(next.Select(p=>p.Key)))
                {
                    var a=tracks[joint];var b=next[joint];
                    if(JsonNode.DeepEquals(a,b))continue;
                    if(a==null||b==null||!JsonNode.DeepEquals(a["frameRate"],b["frameRate"]))
                    {actual.Add(new(id,joint,-1));continue;}
                    var left=a["keys"]!.AsArray().ToDictionary(k=>k!["frame"]!.GetValue<int>());
                    var right=b["keys"]!.AsArray().ToDictionary(k=>k!["frame"]!.GetValue<int>());
                    foreach(int frame in left.Keys.Union(right.Keys))
                        if(!JsonNode.DeepEquals(left.GetValueOrDefault(frame),right.GetValueOrDefault(frame)))
                            actual.Add(new(id,joint,frame));
                }
            }
            return actual.SetEquals(scope)&&JsonNode.DeepEquals(doc,proposed);
        }
        catch(Exception e) when(e is JsonException or ArgumentException or InvalidOperationException or KeyNotFoundException or NullReferenceException or FormatException or OverflowException){return false;}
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
        public JointSlot[]? JointKeys{get;init;}
        public long? WidgetRevision{get;init;}
        public string? NegotiationId{get;}=negotiationId;
        public HashSet<string> Awaiting { get; } = voters.Select(v=>v.Id).ToHashSet(StringComparer.Ordinal);
        public long Expires { get; } = Deadline(ProposalSeconds);
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReadRequest([property: JsonRequired] string Id,long? SchemaVersion=null,string? MethodSearch=null,int MethodOffset=0,long? MethodRevision=null,string? MethodField=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record TargetBasis([property: JsonRequired] string Id, [property: JsonRequired] string Field, [property: JsonRequired] long Version);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ProposeRequest([property: JsonRequired] string Id, [property: JsonRequired] string Field,
        [property: JsonRequired] long Version, TargetBasis[]? Basis = null,string? WorkerReview=null,TargetBasis[]? SaveGroup=null,long? UndoRevision=null,string? Negotiation=null,long? OwnershipRevision=null,TargetBasis[]? ArchiveBasis=null,long? WidgetRevision=null,JointSlot[]? JointKeys=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record VoteRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] bool Approve);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record NegotiationRequest([property:JsonRequired]string Case,[property:JsonRequired]string Action,
        [property:JsonRequired]string Id,[property:JsonRequired]string Field,[property:JsonRequired]long Version,string? Candidate=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record BindVersions(long Rig,long Variant,Dictionary<string,long>? Versions=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SubmitRequest([property: JsonRequired] string Proposal, [property: JsonRequired] string Id,
        [property: JsonRequired] string Field, [property: JsonRequired] long Version, [property: JsonRequired] JsonElement Value,WorkerSubmission[]? Group=null,WorkerSubmission[]? SaveGroup=null,WorkerSubmission? Document=null,string? ReplacePicture=null,BindVersions? Binding=null,long? VariantRigVersion=null,string? PoseJoint=null,RigAssetCatalog.NewMotion? CreateMotion=null,long? LinearRevision=null);
    internal sealed record WorkerSubmission(string Id,string Field,long Version,JsonElement Value);

    TargetCollaborationProbe(string path, int count, bool create, bool overlay, byte[]? imported,string? expectedHomeApproval=null,string? ownerEnrollment=null,bool restoringResources=false,bool allowCheckpoint=true,string checkpointStatus="absent",bool closedDataOnly=false,string? expectedManagedPacks=null,bool expectedManagedAuthoring=false,ProjectViewPacks.Template? packTemplate=null)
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
                using var admission=expectedHomeApproval is null?null:new ReconstructionInputs.ReadPass();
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
                        (baseline.Reconstruction.Approval!=expectedHomeApproval&&packTemplate==null)||
                        (!restoringResources&&(selection.ManagedPacks!=expectedManagedPacks||selection.ManagedAuthoring!=expectedManagedAuthoring)))
                        throw new InvalidDataException("Home requires exact approved integrated baseline");
                    homeBaseline=baselineBytes;homeVerify=verifyBaseline;homeApproval=baseline.Reconstruction.Approval;
                    homeProjection=baseline;homeIdentity=scope;
                    if(homeApproval!=expectedHomeApproval)
                    {
                        var admitted=ProjectViewPacks.Verify(packTemplate!,baseline.Reconstruction);
                        ViewPacksSelected=admitted.Surface;
                        // Preserve the original durable scope, journal and checkpoint.
                        // Reviews and build jobs bind the independently admitted tools.
                        homeApproval=admitted.Inputs.Approval;
                        homeProjection=baseline with {Reconstruction=admitted.Inputs};
                    }
                    if(admission?.Inputs!=null&&ReferenceEquals(admission.Inputs,baseline.Reconstruction))
                        homeAuthored=admission.Authored;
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
            registeredPictures=ReusablePackExport.RegisteredPictures(baseline.Reconstruction);
            platformInputs=baseline.Reconstruction;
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
            blueprints = new BlueprintScopeIndex(baseline,descriptors.Keys,functions,creation);
            presentation=new(baseline.Reconstruction,blueprints);
            targetBodies=TargetBodySpec.Admit(baseline.Reconstruction,functions);
            semantic=SemanticDeclarationCreation.Admit(baseline.Reconstruction,creation,functions);
            catalog=SemanticProjectCatalog.Admit(baseline.Reconstruction,baseline.Compound,semantic is not null,baseline.ActiveSchemaParents,baseline.OptionalSchemaInheritance,baseline.WritableOptionalInheritance);
            schemaParents=catalog.SchemaParents;
            nominal=baseline.Reconstruction?.Selection is not null?baseline.Reconstruction.NominalTypes():null;
            references=baseline.ReferenceFields();
            typedData=baseline.TypedData();
            mixedSave=new(baseline,blueprints,typedData,functions,semantic,targetBodies);
            schemaParents?.AttachValidator(typedData);
            kinds=KindAuthoring.Admit(baseline,creation,typedData);
            contracts=ContractAuthoring.Admit(baseline,creation,typedData,semantic);
            presentation.Attach(contracts,creation,typedData?.Widgets);blueprints.AttachPresentation(presentation.Target);
            projectConfig?.AttachWidgetFunctions(functions);
            projectConfig?.AttachManagedOwners(new(creation,typedData,semantic,kinds,contracts,functions),baseline.CreatorHash is null&&!baseline.DurableCollaboration);
            semantic?.TypedTransfer?.AttachNominal(kinds,contracts);
            if(contracts is not null){functions?.AttachNominalTypes(contracts);if(typedData is not null){functions?.AttachPrivateSlots(contracts,typedData,creation,baseline.Reconstruction);functions?.AttachCapturedDonors(baseline.Reconstruction,typedData,contracts);}}
            semantic?.AttachViews(catalog.ViewSettings);
            reservations=new(creation,functions,semantic,kinds,contracts,blueprints,catalog.ViewSettings,presentation,typedData?.OwnedTrees,mixedSave);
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
            if(Widgets?.Valid([],t=>initial[t].Value,true)==false)
                throw new InvalidDataException("Invalid UIOrder screen or widget declaration");
            projectConfig?.BindInitial(initial.Keys);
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
                    if(semantic?.TypedTransfer is not null||commit.WorkerOrigin is not null||commit.Changes is not [var change]||
                        Widgets?.Includes(change.Target.ObjectId)==true||Widgets?.ContainsLanguage(change.Target.ObjectId)==true||!initial.ContainsKey(change.Target)||!state.ContainsKey(change.Target)||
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
                    (target,value)=>functions?.ChainField(target,value)==true||rigAssets?.ValidCreated(target,value)==true||functions?.PrivateSlots?.Shape(target,value)==true||typedData?.OwnedTrees?.Shape(target,value)==true||presentation.JournalLabel(target,value)||
                        functions?.PlacementReceipt(target)==true&&creation?.ValidField(target,value)==true||Valid(target,value)||blueprints.JournalReturnInverseBinding(target,value)||creation?.JournalSpecialValue(target,value)==true||semantic?.JournalGroupShape(target,value)==true, () =>
                    {
                        directory.VerifyJournal(journalFile);
                        verifyBaseline?.Invoke();
                    }, validateCommit: (frame, state) => blueprints.NodeReviews.Validate(frame,state,presentation,commit=>Widgets?.Valid(commit.Changes,t=>state[t].Value)!=false && (rigAssets?.ValidateCommit(commit,state,Widgets)??true) && (functions?.ReviewedSlot(commit,state)==true||functions?.ValidGameCreation(commit,state)==true||(publicProjection?.ValidateWorkerCommit(commit)??commit.WorkerOrigin?.Projection is null)) && (projectConfig?.ValidateCommit(commit,state,typedData?.Widgets)??!commit.Changes.Any(change=>(change.Target.FieldId is ProjectConfiguration.Field or ProjectConfiguration.ImportField or ProjectConfiguration.ResolutionField)||ProjectConfiguration.IsReusableField(change.Target.FieldId)||ProjectConfiguration.IsManagedField(change.Target.FieldId))) && presentation.ValidateCommit(commit,state) && catalog.ViewSettings.ValidateCommit(commit,state,creation) && SchemaAddTarget.ValidateCommit(commit, state, schemaAdds) && dynamicSchemas.ValidateCommit(commit, state) && reservations.ValidateCommit(commit,state) && (schemaParents?.ValidateCommit(commit)??!commit.Changes.Any(change=>change.Target.FieldId==SchemaParentCatalog.Field)) && mixedSave.ValidateTargetBodies(commit,state) && mixedSave.ValidateGraphs(commit,state) && (typedData?.OwnedTrees?.IsStructure(commit)==true||mixedSave.ValidateTyped(commit,state)) && (creation?.Lifetime?.Valid(commit.Changes,creation)??true)),
                    createTarget: (target,value) => rigAssets?.Initial(creation,target,value)==true||functions?.PrivateSlots?.Shape(target,value)==true||typedData?.OwnedTrees?.Shape(target,value)==true||presentation.JournalLabel(target,value)||presentation.Valid(target,value)||projectConfig?.Valid(target,value)==true||catalog.ViewSettings.CanInitialize(target,value)||blueprints.CanReorder(target)&&blueprints.ValidReorderValue(target,value)||contracts?.CanInitialize(target,value)==true || kinds?.CanInitialize(target,value)==true || schemaParents?.CanInitializeValue(target,value)==true || dynamicSchemas.Valid(target,value) || creation?.CanInitialize(target,value) == true || blueprints.Valid(target,value)==true || functions?.CanInitialize(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.CanInitialize(target,value)==true||semantic?.JournalGroupShape(target,value)==true, onApplied: commit=>{rigAssets?.Observe(commit);projectConfig?.ObserveApplied(commit);if(projectConfig is not null&&commit.Changes.Any(change=>projectConfig.IsReusable(change.Target))){blueprints.SyncReusable(projectConfig.Reusable.Select(row=>row.Value));catalog.ViewSettings.SyncReusable(projectConfig.Reusable.Select(row=>row.Value));}catalog.ViewSettings.ObserveApplied(commit,creation);kinds?.ObserveApplied(commit);contracts?.ObserveApplied(commit);creation?.ObserveApplied(commit,presentation.IsDisplayReceipt(commit));contracts?.ObserveSchemaGrowth(commit);functions?.ObserveApplied(commit);contracts?.ObserveFunction(commit,functions);functions?.PrivateSlots?.ObserveApplied(commit);blueprints.ObserveApplied(commit,presentation.IsDisplayReceipt(commit));semantic?.ObserveApplied(commit);if(typedData?.OwnedTrees?.ObserveApplied(commit,presentation.IsDisplayReceipt(commit))!=true)typedData?.ObserveApplied(commit);schemaParents?.ObserveApplied(commit);presentation.ObserveDeclarations(commit,creation,functions);presentation.ObserveContracts(commit);presentation.ObserveGraph(commit);if(publicProjection?.Observe(commit)==true)WakeProjection();}, retainHistory:integrated,allowGroupedTouch:(commit,target)=>functions?.PortGraphTouch(commit,target)==true||functions?.PrivateSlots?.AllowsTouch(commit,target)==true||typedData?.OwnedTrees?.AllowsTouch(commit,target)==true||typedData?.AllowGroupedTouch(commit,target)==true||blueprints.AllowsEnumTouch(commit,target)||creation?.AllowsGroupedTouch(commit,target)==true,
                    checkpoint:checkpoint?.Input,fastCheckpointReceipt:FastReceipt,fastCheckpointApplied:commit=>{blueprints.ObserveApplied(commit);typedData?.OwnedTrees?.ObserveApplied(commit,false);},checkpointStatus:checkpoint?.Status??checkpointStatus,validateUnmaterializedWorkerDependency:presentation.WorkerVirtualCompoundDependency,
                    projectedContract:(frame,state)=>functions?.Adoption(frame,state)==true,
                    expandedDeclaration:frame=>functions?.ExpandedDeclaration(frame)==true,
                    exactWorkerBundle:(frame,state)=>functions?.Adoption(frame,state)==true?true:functions?.IsRewire(frame.Changes[0].Target)==true?functions.ExactRewire(frame,state):functions?.ValidPanel(frame,state)==true||contracts?.ReviewedModule(frame,state)==true,
                    declarationDefault:frame=>functions?.DisplayDefault(frame));
                }
                finally{if(checkpoint?.Input is { } input)CryptographicOperations.ZeroMemory(input.Key);}
                journalOpenMilliseconds=journalWatch.Elapsed.TotalMilliseconds;
                catalog.ViewSettings.EnableLiveValidation();
                foreach(var pair in rigAssets?.Pairs??[])if(!pair.ValidSprites(journal.Get(pair.Render).Value.GetString()!,Widgets,t=>journal.Get(t).Value))
                    throw new InvalidDataException("Unresolved project Sprite frame");
                if(!restoringResources)VerifyPictureReferences(includeRegistered:false);
                foreach(var native in rigAssets?.NewDocuments()??[])PublishNative(native.Target,native.Type);
                foreach(var slot in rigAssets?.CreatedVariants??[])PublishNative(slot,RigAssetCatalog.VariantType);
                PublishImportedPack(false);PublishReusablePack(false);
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
                    foreach(var retired in creation.ImportedRemovals(journal))
                    foreach(string id in retired.Consumers)
                    {
                        descriptors.Remove(new(id,retired.Name));
                        objectFields[id]=objectFields[id].Where(field=>field.Name!=retired.Name).ToArray();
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
                if(typedData?.OwnedTrees is { } owned)
                    foreach(string owner in owned.ChangedOwners())PublishOwned(owner,false);
                // Flat native compositions depend on their active leaf
                // declaration identities. Register/project all leaf Views
                // before composing their confirmed containment edges.
                foreach(var id in catalog.ViewSettings.Fields().Select(item=>item.Id).Distinct()
                    .OrderBy(id=>catalog.ViewSettings.CompositionChildren(id) is not null))PublishNativeView(id);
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
                PublishGameWidgets();
                if(functions is not null)foreach(var provider in functions.AdditionalProviders())PublishAdditionalProvider(provider);
                if(functions?.PrivateSlots?.Structure is { } structures)foreach(string owner in structures.RecordedOwners)PublishPrivateStructure(owner,false);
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
                foreach(var graph in blueprints.TargetGraphs.Entries)PublishTargetGraph(graph);
                foreach(var slot in blueprints.Active(journal,includeInactive:true).Where(slot=>objectFields.ContainsKey(slot.Target.ObjectId)))PublishInsertedSource(slot);
                foreach(var record in blueprints.CopyRecords(includeInactive:true).Where(record=>objectFields.ContainsKey(record.Target.ObjectId)))PublishCopiedSource(record);
                if(targetBodies is not null)
                {
                    foreach(var addition in targetBodies.Created(journal,includeInactive:true))PublishTargetBody(addition.Slot);
                    foreach(var lifecycle in targetBodies.Lifecycle(journal))
                        catalog.SetFunctionVariantPresence(lifecycle.Slot.Target.ObjectId,lifecycle.Slot.Variant,lifecycle.Presence.Value.GetBoolean());
                }
                if(semantic?.TypedTransfer is { } replayedTransfer)
                    foreach(var role in roles.Values.Where(FullRole))role.Read.UnionWith(replayedTransfer.Aliases());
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
            catch { projectReferences?.Dispose();managedResources?.Dispose();collaboration?.Dispose();publicProjection?.Dispose();journalFile.Dispose(); throw; }
        }
        catch { directory.Dispose(); throw; }
    }

    static bool FullRole(Role role)=>role.Full;
    void AddProviderForm(Session session,string id,Dictionary<string,object> fields)
    {
        if(FullRole(session.Role)&&functions?.CanAddProvider(id)==true&&session.Role.Write)
            fields[FunctionCreation.ProviderForm]=new {version=0,value="",type=FunctionCreation.ProviderFormType,canWrite=true,graph=(object?)null,copyChoices=functions.CopyChoices(id,journal).Where(choice=>session.Role.Read.Contains(choice.Id)&&session.Role.Read.Contains(choice.BodyOrigin)&&(choice.Origins?.All(session.Role.Read.Contains)??true)).ToArray(),
                privateOwners=(functions.PrivateSlots?.Owners(id)??[]).Where(session.Role.Read.Contains).ToArray(),
                structuralOwners=(functions.PrivateSlots?.StructureOwners(id)??[]).Where(session.Role.Read.Contains).ToArray(),
                privateCopies=(functions.PrivateSlots?.Views(id)??[]).Where(choice=>session.Role.Read.Contains(choice.Owner)).ToArray()};
    }
    bool CatalogContains(string id)=>functions?.Archived(id)!=true&&Widgets?.Removed(id)!=true&&(semantic?.TypedTransfer?.Source(id) is not null||objectFields.ContainsKey(id)||catalog.ReadDefinition(id) is not null);
    SemanticProjectCatalog.Entry Describe(Role role,string id)
    {
        if(FullRole(role)&&semantic?.TypedTransfer is { } typed&&typed.Source(id) is { } original)
        {
            var declaration=typed.Declaration(original);
            string? aliasSchema=declaration.Uses.SingleOrDefault(edge=>edge.Kind=="schema")?.Id??catalog.DirectSchema(original,role.Read.Contains);
            bool writable=role.Write&&objectFields.GetValueOrDefault(original,[]).Any(field=>typed.Safe(new(original,field.Name))&&field.Writable);
            return new(id,declaration.Kind,role.Write&&typed.Active?.Plan.Root==original?["inspect","inspect-native-group"]:["inspect"],writable,PackPaths.Namespace(id),"managed-pack",declaration.Parent is not null,
                Parent:declaration.Parent is { } parent?typed.Destination(parent)??parent:null,Schema:aliasSchema is null?null:typed.Destination(aliasSchema)??aliasSchema,DisplayName:id.Split("::")[^1],Icon:presentation.IconOf(original,journal));
        }
        if(role.Scoped)
        {
            bool writable=role.AllowedWrites?.Contains(id)==true&&objectFields.GetValueOrDefault(id,[]).Any(f=>MayWrite(new Session("",role),new(id,f.Name)));
            var kind=role.AllowedWrites!=null&&CatalogContains(id)?catalog.Describe(id,objectFields.GetValueOrDefault(id,[]),false,false,false,false).Kind:"object";
            return new(id,kind,["inspect"],writable,null,role.AllowedWrites==null?"read-only":"limited",false,DisplayName:id.Split("::")[^1]);
        }
        var entry=catalog.Describe(id,objectFields.GetValueOrDefault(id,[]),role.Write,
            FullRole(role)&&functions?.Anchor==id,targetBodies?.Slots(id,journal).Any()==true,blueprints.FindScope(id)?.Structural==true,FullRole(role)&&semantic?.Anchor==id);
        if(blueprints.FindScope(id)?.Observed is { } variant&&(variant.VariantProof||variant.ScopedBatchProof)&&variant.ScopeId!=variant.Implementation)
            entry=entry with{Kind="implementation",Owner=PackPaths.Namespace(variant.Implementation),Ownership="local",DisplayName=variant.Implementation.Split("::")[^1]+" · "+variant.BodyTarget};
        string? schema=functions?.WidgetSchemas.GetValueOrDefault(id)??creation?.SchemaForObject(journal,id)??catalog.DirectSchema(id,role.Read.Contains);
        var document=catalog.Document(id,role.Read.Contains)??(blueprints.FindScope(id)?.Observed is {ScopedBatchProof:true} batch?catalog.Document(batch.Implementation,role.Read.Contains):null);
        if(document is not null&&blueprints.CapturedReturns.CurrentSignature(document.Function) is { } capturedSignature)
            document=document with{Signature=capturedSignature.Format(),Inputs=capturedSignature.Args.ToArray(),ReturnType=capturedSignature.Return};
        if(document is not null&&blueprints.RootDefinition(document.Function) is { } rootSource)
        {
            var root=new Parser(rootSource,"<entry-contract>").ParseElement();
            document=document with{AsyncCompletion=BlueprintAsync.Read(root)?["completion"]?.GetValue<string>(),
                PublicBranches=BlueprintExecutionBranches.Has(root)?BlueprintExecutionBranches.Read(root):null};
        }
        if(document is not null&&journal.Contains(new(document.Function,"$contract"))&&
            FunctionCreation.ParseSignature(document.Function,journal.Get(new(document.Function,"$contract")).Value.GetString()!) is { } current)
            document=document with {Signature=current.Format(),Inputs=current.Args.ToArray(),ReturnType=current.Return};
        string[] extra=FullRole(role)&&role.Write?(new[]{contracts?.Anchor==id?"create-contract":null,kinds?.Anchor==id?"create-kind":null,catalog.ViewSettings.Anchor==id?"create-view":null,
            semantic?.NativeCandidate(id)==true||semantic?.TransferUndoAvailable(id)==true||semantic?.TypedTransfer?.IsRoot(id)==true?"inspect-native-group":null}).OfType<string>().ToArray():[];
        if(WidgetOwner(role)&&functions?.IsGameRoot(id)==true&&role.Read.Contains(id))
            extra=[..extra,"edit-game-controls"];
        if(FullRole(role)&&journal.LatestWorker(id) is { } last)entry=entry with{ResponsibleHelper=last.Origin.Helper,WorkerRevision=last.Revision};
        entry=entry with {ConceptLabels=WidgetOwner(role)?presentation.ConceptValue(id):null,Icon=FullRole(role)?presentation.IconOf(id,journal):null,PinPresentation=FullRole(role)?presentation.LabelsOf(id,journal):null,FieldIcons=FullRole(role)?presentation.SchemaIconsOf(id,journal,role.Write&&semantic?.Retired(id)!=true):null,OwnedDefinition=FullRole(role)?typedData?.OwnedDefinition(id,role.Read.Contains):null,Operations=[..entry.Operations,..extra],CanWrite=entry.CanWrite||extra.Any(operation=>operation!="inspect-native-group")||role.Write&&semantic?.NativeRoot(id)==true,Document=document,DisplayName=Widgets?.IOType(id)!=null&&CanReadField(role,new(id,"Name"))?journal.Get(new(id,"Name")).Value.GetString():functions?.InstanceLabel(id)??Widgets?.Title(id)??catalog.ViewSettings.Title(id)??entry.DisplayName,ViewTarget=catalog.ViewSettings.Eligible(id),TransferPacks=FullRole(role)&&role.Write?semantic?.TypedTransfer?.Choices(id):null};
        entry=entry with {Folder=catalog.VisibleRelation(id,"editor-folder",role.Read.Contains),
            Parent=catalog.VisibleRelation(id,"extends",role.Read.Contains),
            Schema=schema is not null&&(role.Read.Contains(schema)||functions?.WidgetSchemas.ContainsKey(id)==true)?schema:null,PresentationSchema=entry.Kind=="object"&&schema is null&&FullRole(role)?catalog.EffectivePresentationSchema(id,role.Read.Contains):null};
        if(entry.Owner is { } owner&&projectConfig is not null&&
            (projectConfig.Find(owner) is not null&&projectConfig.Current(journal) is {Mode:"disabled"} config&&config.Pack==owner||
            projectConfig.Imported is { } imported&&imported.Namespaces.Contains(owner,StringComparer.Ordinal)&&
                (projectConfig.Current(journal)?.Pack!=imported.Namespace||projectConfig.Current(journal)?.Mode=="disabled")))
            return entry with{Ownership="approved-candidate",CanWrite=false,Operations=["inspect"]};
        if(!catalog.ViewSettings.Present(id))return entry with {Kind="retired-view",Operations=role.Write?["inspect","restore"]:["inspect"],CanWrite=role.Write};
        if(semantic?.TypedTransfer?.Destination(id) is { } destination)
            return entry with {Kind="retired-"+entry.Kind,Operations=role.Write&&semantic.TypedTransfer.IsRoot(id)?["inspect","inspect-native-group"]:["inspect"],CanWrite=false,TransferredTo=destination};
        if(functions?.PrivateSlots?.IsActive(id)==false)return entry with{Kind="retired-"+entry.Kind,Operations=["inspect"],CanWrite=false};
        if(semantic?.Retired(id)==true)return entry with {Kind="retired-"+entry.Kind,Operations=role.Write?["inspect","restore"]:["inspect"],CanWrite=role.Write};
        return entry;
    }
    void Advertise(Session session,string id,bool present=true)
    {
        Emit(session,new(id,""),new ObjectCreatedNotice(present?"object-created":"object-removed",id));
        if(present)Emit(session,new(id,""),new CatalogEntryNotice("catalog-entry",id,Describe(session.Role,id)));
    }
    ObjectCreationSpec.SchemaView? EditorSchema(ObjectCreationSpec.SchemaView? schema)
    {
        if(schema is null||semantic?.TypedTransfer is not { } typed||typed.Active is not { } active||
            !typed.EditableSchema(schema.Id)||typed.Destination(schema.Id) is not { } alias)return schema;
        return schema with{Id=alias,Owner=typed.Destination(schema.Owner)??schema.Owner,OwnershipRevision=active.Revision};
    }
    void PublishMovedSchemas(IEnumerable<string> ids)
    {
        if(creation is null||semantic?.TypedTransfer is not { } typed)return;
        foreach(string id in ids.Where(typed.EditableSchema))
            if(creation.KeyForId(id) is { } key&&creation.SchemaViewFor("field:"+key+":_",journal) is { } schema)
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(creation.Anchor)))
                    Emit(recipient,new(creation.Anchor,""),new SchemaEditNotice("schema-updated",creation.Anchor,EditorSchema(schema)!));
    }

    void PublishSchema(ObjectCreationSpec.SchemaView schema,bool notify)
    {
        if(creation?.ManagedOwners().Contains(PackPaths.Namespace(schema.Id),StringComparer.Ordinal)==true)
            catalog.Register(schema.Id,"schema",managedOwner:PackPaths.Namespace(schema.Id));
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

    void PublishOwned(string owner,bool notify)
    {
        var owned=typedData!.OwnedTrees!;
        foreach(var old in objectFields[owner].Where(field=>(TypedDataCatalog.OwnedTreeAuthoring.Special(new(owner,field.Name))||owned.IsKnown(new(owner,field.Name)))).ToArray())
            descriptors.Remove(new(owner,old.Name));
        var active=owned.Fields(owner);
        objectFields[owner]=[..objectFields[owner].Where(field=>!(TypedDataCatalog.OwnedTreeAuthoring.Special(new(owner,field.Name))||owned.IsKnown(new(owner,field.Name)))),..active];
        foreach(var field in active)descriptors.Add(new(owner,field.Name),field);
        foreach(var schema in owned.Schemas(owner))
        {
            bool added=catalog.SetContract(schema.Id,"schema",new{
                id=schema.Id,kind="schema",parent=(string?)null,nominal=NominalTypeCatalog.Information(schema.Id),
                fields=schema.Fields.Select(row=>new{name=row.Key,row.Value.Type,row.Value.Kind,row.Value.Cardinality,origin=row.Value.Origin,direct=true}).ToArray()
            },journal.Revision+1);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(schema.Id);
            if(!notify)continue;
            var definition=catalog.ReadDefinition(schema.Id)!;
            foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(schema.Id)))
            {
                if(added)Advertise(recipient,schema.Id);
                else Emit(recipient,new(schema.Id,"$definition"),new CatalogEntryNotice("catalog-entry",schema.Id,Describe(recipient.Role,schema.Id)));
                Emit(recipient,new(schema.Id,"$definition"),new CatalogDefinitionNotice("catalog-definition",schema.Id,"$definition",definition.Version,definition.Value));
            }
        }
        foreach(var attachment in owned.Attachments(owner))catalog.SetRelationship(owner,"use",attachment.Id,attachment.Active);
        if(notify)
            foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(owner)))
                Emit(recipient,new(owner,"$definition"),new{kind="navigation-updated",id=owner,entry=Describe(recipient.Role,owner),navigation=catalog.Navigation(owner,recipient.Role.Read.Contains)});
    }

    void PublishTargetBody(TargetBodySpec.Slot slot)
    {
        var field=new TargetProjectField(slot.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(slot.Target).Value);
        descriptors.Add(slot.Target,field);
        objectFields[slot.Target.ObjectId]=[..objectFields.GetValueOrDefault(slot.Target.ObjectId)??[],field];
        catalog.AddFunctionVariant(slot.Target.ObjectId,slot.Variant);
    }

    object TargetBodyPresence(TargetBodySpec.Slot slot,Role role)
    {
        var saved=targetBodies!.PresenceValue(slot,journal);
        return new{saved.Version,saved.Value,type="bool",canWrite=role.Write&&FullRole(role),graph=(object?)null};
    }
    void AddTargetBodyProjections(string id,Role role,Dictionary<string,object> fields)
    {
        if(!FullRole(role))return;
        foreach(var marker in blueprints.TargetGraphs.Choices(id,key=>journal.Contains(key)?journal.Get(key):null))
            fields[marker.FieldId]=new {version=0,value=(object?)null,type=TargetGraphSpec.DraftType,canWrite=role.Write,graph=(object?)null};
        if(targetBodies is null)return;
        foreach(var slot in targetBodies.Slots(id,journal).Where(slot=>!blueprints.TargetGraphs.ConflictingBody(slot.Target)))
        {
            if(!descriptors.ContainsKey(slot.Target))
                fields[slot.Target.FieldId]=new {version=0,value=(object?)null,type=TargetBodySpec.DraftType,canWrite=role.Write,graph=(object?)null};
            if(journal.Contains(slot.Target))fields[TargetBodySpec.Presence(slot).FieldId]=TargetBodyPresence(slot,role);
        }
    }
    void PublishTargetGraph(TargetGraphSpec.Entry entry)
    {
        var fields=new[]{new TargetProjectField(entry.View.FieldId,AuthoredSourceTarget.Type,false,journal.Get(entry.View).Value),
            new TargetProjectField(entry.Node.FieldId,AuthoredSourceTarget.Type,true,journal.Get(entry.Node).Value),
            new TargetProjectField(entry.Lifecycle.FieldId,"bool",true,journal.Get(entry.Lifecycle).Value)};
        catalog.Register(entry.Scope,"blueprint",managedOwner:PackPaths.Namespace(entry.Implementation));
        objectFields.Add(entry.Scope,fields);
        foreach(var field in fields)descriptors.Add(new(entry.Scope,field.Name),field);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(entry.Scope);
        catalog.SetFunctionVariantPresence(entry.Implementation,entry.Variant,blueprints.TargetGraphs.ActiveScope(entry.Scope),"blueprint",entry.Scope);
    }
    void PublishTargetGraphLifecycle(TargetGraphSpec.Entry entry,bool created)
    {
        var changed=catalog.SetFunctionVariantPresence(entry.Implementation,entry.Variant,blueprints.TargetGraphs.ActiveScope(entry.Scope),"blueprint",entry.Scope);
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(entry.Scope)))
        {
            if(created)Advertise(recipient,entry.Scope);
            foreach(string id in changed.Where(recipient.Role.Read.Contains))
                Emit(recipient,new(id,"$contract"),new CatalogEntryNotice("catalog-entry",id,Describe(recipient.Role,id)));
            Emit(recipient,entry.View,new{kind="scope-refresh",id=entry.Scope});
            Emit(recipient,entry.Marker,new{kind="scope-refresh",id=entry.Implementation});
        }
    }
    void PublishBodyLifecycle(TargetBodySpec.Slot slot)
    {
        bool present=targetBodies!.PresenceValue(slot,journal).Value.GetBoolean();
        var changed=catalog.SetFunctionVariantPresence(slot.Target.ObjectId,slot.Variant,present);
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(slot.Target.ObjectId)))
            Emit(recipient,slot.Target,new {kind="target-body-lifecycle",id=slot.Target.ObjectId,body=slot.Target.FieldId,
                presence=TargetBodySpec.Presence(slot).FieldId,saved=TargetBodyPresence(slot,recipient.Role),canWrite=recipient.Role.Write&&present});
        foreach(string docId in changed)
            foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(docId)))
                Emit(recipient,new(docId,"$contract"),new CatalogEntryNotice("catalog-entry",docId,Describe(recipient.Role,docId)));
    }

    void PublishReorderState(string id)
    {
        var target=new RevisionTarget(id,FunctionCreation.ContractReorder);
        var value=functions!.ReorderValue(target,journal);
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(id)))
            Emit(recipient,target,new {kind="contract-reorder-state",id,field=target.FieldId,value.Version,value.Value,canWrite=recipient.Role.Write&&blueprints.CanReorder(target),previousValue=blueprints.PreviousReorder(id),migrationBlocker=blueprints.ReorderBlocker(target),migrationSites=blueprints.MigrationSites(id),returnConsumers=blueprints.ReturnConsumers(id,journal),wrapperSites=blueprints.WrapperSites(id)});
    }
    void PublishUnboundCall(RevisionCommit commit)
    {
        if(functions?.ConfirmedCallContract(commit) is not { } contract)return;
        // The catalog notification uses the exact same scoped choice as
        // read/submit/replay. No global push of another pack's contracts.
        var eligible=blueprints.Scopes.Select(scope=>(scope.Id,Choice:blueprints.CallChoice(scope.Insertion,contract.Id,id=>CallVisible(scope.Id,id))))
            .Where(row=>row.Choice is not null).ToArray();
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(contract.Id)))
        {
            var choices=eligible.Where(row=>recipient.Role.Read.Contains(row.Id)).Select(row=>new{scope=row.Id,choice=row.Choice}).ToArray();
            if(choices.Length!=0)Emit(recipient,new(contract.Id,"$contract"),new {kind="call-contract-updated",id=contract.Id,choices});
        }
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
        if(catalog.ViewSettings.CompositionChildren(id) is { } children)
        {
            string? module=catalog.ViewSettings.Present(id)?catalog.ViewSettings.CompositionModule(id):null;
            foreach(var edge in catalog.Navigation(id,_=>true).Where(edge=>edge.RelationKind=="module").ToArray())
                if(edge.Id!=module)catalog.SetRelationship(id,"module",edge.Id,false);
            if(module is not null)catalog.SetRelationship(id,"module",module,true);
            foreach(var edge in catalog.Navigation(id,_=>true).Where(edge=>edge.RelationKind=="contain"&&edge.Kind=="view").ToArray())
                if(!children.Contains(edge.Id,StringComparer.Ordinal))catalog.SetRelationship(id,"contain",edge.Id,false);
            foreach(string child in children)catalog.SetRelationship(id,"contain",child,true);
        }
    }
    void PublishAdditionalProvider(FunctionCreation.AdditionalProvider provider)
    {
        foreach(var item in functions!.ProviderBodyViews(provider,journal))
        {
            catalog.Register(item.Id,provider.Donor is null?"implementation":"blueprint",managedOwner:PackPaths.Namespace(item.Id));
            objectFields.Add(item.Id,item.Fields);
            foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(item.Id);
        }
        catalog.SetAdditionalProviderDocument(provider.Feature,functions.BodyTarget(provider.Name).ObjectId,provider.Signature,provider.Donor is not null,
            functions.ProviderBodyTargets(provider));
    }
    string[] ProviderChoices(RevisionTarget target,Role role)=>contracts!.ProviderChoices(target)
        .Concat(FullRole(role)?contracts.PublicChoices(target).Where(id=>ActiveEntry(role,id)&&
            contracts.Standalone(id) is {} body&&ActiveEntry(role,body.Id)):[])
        .Concat(functions?.PrivateSlots?.ActiveProvider(target) is { } active?[active]:Array.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray();
    void PublishPrivateStructure(string owner,bool notify)
    {
        var structure=functions!.PrivateSlots!.Structure;
        var record=structure.Record(owner)??throw new InvalidDataException("Missing mixed owner receipt");
        string parent=record.Active?record.Address.Parent:"",module=record.Active?record.Address.Module:"";
        catalog.SetParent(owner,parent);catalog.SetModuleAttachment(owner,module);
        var obsolete=objectFields[owner].Where(field=>field.Name.StartsWith(PrivateOwnerStructure.ValuePrefix,StringComparison.Ordinal)||
            field.Name.StartsWith(ContractAuthoring.OverridePrefix,StringComparison.Ordinal)).ToArray();
        foreach(var field in obsolete)descriptors.Remove(new(owner,field.Name));
        objectFields[owner]=objectFields[owner].Except(obsolete).ToArray();
        if(structure.Field(owner,journal) is { } property)
        {objectFields[owner]=[..objectFields[owner],property];descriptors.Add(new(owner,property.Name),property);}
        AddContractFields(owner,contracts!.OwnerDescriptors(owner,journal));
        if(notify)foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(owner)))
        {
            Emit(recipient,new(owner,""),new CatalogEntryNotice("catalog-entry",owner,Describe(recipient.Role,owner)));
            Emit(recipient,new(owner,""),new{kind="scope-refresh",id=owner});
        }
    }
    void PublishPrivateCopy(PrivateSlotCopy.Receipt record)
    {
        var provider=functions!.GetProvider(record.Name)??throw new InvalidDataException("Private provider receipt missing");
        if(record.Active&&!objectFields.ContainsKey(record.Implementation))
        {
            PublishAdditionalProvider(provider);
            foreach(var slot in blueprints.Active(journal).Where(slot=>functions.ProviderScopeIds(record.Name).Contains(slot.Target.ObjectId)))PublishInsertedSource(slot);
            foreach(var source in blueprints.CopyRecords().Where(source=>functions.ProviderScopeIds(record.Name).Contains(source.Target.ObjectId)))PublishCopiedSource(source);
        }
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))
        {
            foreach(string scope in functions.ProviderScopeIds(record.Name).Where(recipient.Role.Read.Contains))
            {
                if(record.Active)Advertise(recipient,scope);
                else Emit(recipient,new(scope,""),new CatalogEntryNotice("catalog-entry",scope,Describe(recipient.Role,scope)));
                Emit(recipient,new(scope,""),new{kind="semantic-presence",id=scope,present=record.Active});
                Emit(recipient,new(scope,""),new{kind="private-copy-refresh",id=scope});
            }
            if(recipient.Role.Read.Contains(record.Owner))
                Emit(recipient,new(record.Owner,ContractAuthoring.OverridePrefix+record.Feature),new{kind="private-copy-refresh",id=record.Owner});
        }
        // Slot visibility changes only the contracts called inside this
        // exact native body set. Invalidate their migration controls
        // without scanning unrelated functions or sending draft values.
        foreach(string id in blueprints.LinkedInScopes(functions.ProviderScopeIds(record.Name)))PublishReorderState(id);
    }
    void PublishModuleChoice(string feature)
    {
        if(contracts?.ModuleChoice(feature) is not { } choice)return;
        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(feature)))
            Emit(recipient,new(feature,"$contract"),new{kind="module-choices-updated",choice});
    }
    void PublishFunction(string name)
    {
        foreach(var item in new[]{functions!.ContractView(name,journal),functions.BodyView(name,journal)})
        {
            catalog.Register(item.Id,item.Id==functions.ContractTarget(name).ObjectId?"function":functions.IsBlueprint(name,journal)?"blueprint":"implementation",managedOwner:name.Contains('/')?PackPaths.Namespace(item.Id):null);
            objectFields.Add(item.Id,item.Fields);
            foreach(var field in item.Fields)descriptors.Add(new(item.Id,field.Name),field);
            foreach(var role in roles.Values.Where(FullRole))role.Read.Add(item.Id);
        }
        functions!.PublishReference(name,catalog.ContextMenu);
        var contractId=functions!.ContractTarget(name).ObjectId;var implementationId=functions.BodyTarget(name).ObjectId;
        if(FunctionCreation.ParseSignature(contractId,journal.Get(functions.ContractTarget(name)).Value.GetString()!) is { } signature)
            catalog.SetFunctionDocument(contractId,implementationId,signature,functions.IsBlueprint(name,journal),functions.IsScopedProvider(contractId));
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
        if(creation?.ManagedOwners().Contains(PackPaths.Namespace(id),StringComparer.Ordinal)==true)
            catalog.Register(id,contracts.IsInfo(id)?"schema":"module",managedOwner:PackPaths.Namespace(id));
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
                return new {field=field.Name,saved.Version,saved.Value,field.Type,canWrite=recipient.Role.Write&&contracts.CanEdit(target)&&functions?.PrivateSlots?.BlocksContract(target)!=true,choices=ProviderChoices(target,recipient.Role)};
            }).ToArray()});
    }
    void PublishKind(string id)
    {
        var field=kinds!.Descriptor(id,journal);
        objectFields.Add(id,[field]);descriptors.Add(new(id,field.Name),field);
        if(kinds.ManagedOwners().Contains(PackPaths.Namespace(id),StringComparer.Ordinal))catalog.Register(id,"enum",managedOwner:PackPaths.Namespace(id));
        catalog.SetKind(id,kinds.Contract(id),kinds.Value(id,journal).Version);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
    }
    void PublishSemantic(SemanticDeclarationCreation.Declaration declaration)
    {
        string id=semantic!.DeclarationId(declaration);
        catalog.Register(id,declaration.Kind,declaration.Group, declaration.Name.Contains('/')?PackPaths.Namespace(id):null);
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
        if(slot.Generated)return;
        foreach(var record in slot.Records)
        {
            var field=new TargetProjectField(record.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(record.Target).Value);
            descriptors.Add(record.Target,field);
            objectFields[record.Target.ObjectId]=[..objectFields[record.Target.ObjectId],field];
        }
    }

    void PublishLanguageNames(RevisionCommit commit)
    {
        if(Widgets is null)return;
        foreach(var edit in commit.Changes.Where(c=>c.Target.FieldId=="Name"&&c.BaseVersion>0&&Widgets.Title(c.Target.ObjectId)!=null))
            foreach(var recipient in Viewers(edit.Target).Where(s=>FullRole(s.Role)))
                Emit(recipient,edit.Target,new CatalogEntryNotice("catalog-entry",edit.Target.ObjectId,Describe(recipient.Role,edit.Target.ObjectId)));
    }

    void PublishObject(string name)
    {
        string id = creation!.Id(name);
        catalog.Register(id,"object",managedOwner:creation.ManagedOwners().Contains(PackPaths.Namespace(id),StringComparer.Ordinal)?PackPaths.Namespace(id):null);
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
    string RoomVersion=>membership("room-status","","");
    bool RoomOpen=>membership("room-live","","")!="";
    internal object Room(string operation,string? expected)
    {
        lock(gate)
        {
            if(!enrolled||collaboration?.Available==false||operation is not ("open" or "close")||
               expected!=null&&RoomVersion!=expected||RoomOpen==(operation=="open"))
                throw new InvalidOperationException("Room state changed");
            if(operation=="close")collaboration?.RetireRoom();
            if(membership("room-"+operation,"",RoomVersion)=="")throw new InvalidOperationException("Room transition failed");
            if(operation=="close")
            {
                invitations.Clear();
                if(collaboration==null)
                    foreach(var key in roles.Where(p=>p.Value.Participant).Select(p=>p.Key).ToArray()){roles.Remove(key);revoked.Add(key);}
                foreach(var peer in sessions.Values.Where(x=>x.Role.Participant).ToArray())ReleaseSession(peer);
                foreach(var local in sessions.Values)local.RecipientEpoch++;
            }
            return new{roomOpen=RoomOpen,roomVersion=RoomVersion};
        }
    }
    internal object Invite(string label,string mode,string? id,string? expected=null,string? channel=null)
    {
        lock(gate)
        {
            Expire();
            foreach(var expired in invitations.Where(pair=>pair.Value.Expires<=Now()).Select(pair=>pair.Key).ToArray())invitations.Remove(expired);
            if(!enrolled||!RoomOpen||expected!=null&&expected!=RoomVersion||collaboration?.Available==false||invitations.Count+roles.Count+revoked.Count>=128||
                label.Length is <1 or >48||label.Any(c=>!char.IsLetterOrDigit(c)&&c is not ('-' or '_'))||
                mode is not ("editor" or "viewer" or "scoped-viewer")||
                (mode=="scoped-viewer" ? id is null||!objectFields.ContainsKey(id)||catalog.Describe(id,objectFields[id],false,false,false,false).Kind!="object"||
                    !objectFields[id].Any(field=>ScopedField(new(id,field.Name))) : id is not null))
                throw new InvalidOperationException("Eligible bounded project participant and role required");
            string participant=label+"-"+NewId()[..12],code=membership("issue",participant,"");
            if(code=="")throw new InvalidOperationException("Invitation not issued");
            invitations.Add(code,new(participant,label,mode,id,Deadline(300),channel));
            return new{participant,label,mode,invitation=code,expiresSeconds=300,scope=LocalCollaborationLedger.Hash(RoomVersion)};
        }
    }
    internal bool WithdrawViewer(string participant)
    {
        lock(gate)
        {
            if(!enrolled||collaboration is not {Available:true})return false;
            var key=invitations.FirstOrDefault(p=>p.Value.Mode=="viewer"&&p.Value.Participant==participant).Key;
            return key!=null&&invitations.Remove(key,out var pending)&&membership("withdraw",participant,key)==participant&&pending.Expires>Now();
        }
    }
    IResult InvitationInfo(HttpContext c)
    {
        lock(gate)return enrolled&&RoomOpen&&collaboration is {Available:true}
            ? Results.Json(new{channel=LocalLanTransport.Channel(c),scope=LocalCollaborationLedger.Hash(RoomVersion)})
            : Results.StatusCode(403);
    }
    IResult Join(HttpContext c,JoinRequest request)
    {
        lock(gate)
        {
            if(!enrolled||request.Invitation is null||!invitations.TryGetValue(request.Invitation,out var invite)||
                invite.Channel!=null&&invite.Channel!=LocalLanTransport.Channel(c)||
                membership("consume",invite.Participant,request.Invitation)!=invite.Participant||
                !invitations.Remove(request.Invitation)||invite.Expires<=Now())
                return Results.Unauthorized();
            var full=invite.Mode!="scoped-viewer";
            if(!full&&!objectFields.ContainsKey(invite.Object!))return Results.Unauthorized();
            var credential=NewId();
            string key=collaboration is null?credential:LocalCollaborationLedger.Hash(
                invite.Channel==null?credential:invite.Channel+"|"+credential);
            try
            {
                collaboration?.SetMember(new(invite.Participant,key,invite.Mode,invite.Object));
                InstallMember(key,invite.Participant,invite.Mode,invite.Object);RefreshTeams();
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException)
            {return Results.Conflict(new{error="Participant enrollment not confirmed"});}
            return Results.Json(new{participant=invite.Participant,token=credential,role=invite.Mode});
        }
    }
    void InstallMember(string key,string participant,string mode,string? id)
    {
        roles.Add(key,ParticipantRole(participant,mode,id));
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
    internal object? ContactSummaries()
    {
        lock(gate)
        {
            if(collaboration is not {Available:true})return null;
            var connected=sessions.Values.Select(session=>session.Role.Name).ToHashSet(StringComparer.Ordinal);
            return collaboration.MembersList.Select(member=>new{member.Id,member.Mode,member.Revoked,
                roomEnded=collaboration.RetiredKey(member.CredentialHash),connected=connected.Contains(member.Id)}).ToArray();
        }
    }
    internal object Participants()
    {
        lock(gate)
        {
            Expire();
            if(collaboration is not {Available:true})throw new InvalidOperationException("Durable participant records required");
            var audience=collaboration.Directory;
            var now=Now();
            return new{roomOpen=RoomOpen,roomVersion=RoomVersion,pendingViewers=invitations.Values.Where(v=>v.Mode=="viewer"&&v.Expires>now)
                    .Select(v=>new{v.Participant,v.Label,seconds=(int)Math.Ceiling((v.Expires-now)/(double)Stopwatch.Frequency)}).ToArray(),
                requests=PendingRequests(),policyVersion=collaboration.ContentVersion,policy=collaboration.Policy,revision=journal.Revision,
                helpers=AvailableHelpers().Select(h=>new{h.Id,h.Name}).ToArray(),audienceVersion=collaboration.AudienceVersion,groups=audience.Groups,positions=collaboration.CurrentPositions.ToArray(),members=collaboration.MembersList.Select(member=>new{member.Id,member.Mode,member.Object,member.Revoked,roomEnded=collaboration.RetiredKey(member.CredentialHash),version=collaboration.MemberVersion(member.Id),
                visibleGroups=audience.Groups.Where(g=>!member.Revoked&&audience.GroupVisible(member.Id,g.Id)).Select(g=>g.Id).ToArray(),
                visibleMembers=collaboration.MembersList.Where(m=>!m.Revoked&&!member.Revoked&&audience.Sees(member.Id,m.Id)).Select(m=>m.Id).ToArray(),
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
                if(action=="revoke"&&pending.Value is not null){membership("withdraw",participant,pending.Key);invitations.Remove(pending.Key);return new{participant,role="revoked"};}
                throw new InvalidOperationException("Current admitted participant required");
            }
            var old=pair.Value;
            if(action is not ("revoke" or "editor" or "viewer")||old.Scoped&&action!="revoke"&&(old.AllowedWrites==null||collaboration?.FindMember(participant)?.Mode=="scoped-viewer"))
                throw new InvalidOperationException("Scoped permissions require a new invitation");
            // Durable authorization precedes publication and is serialized
            // with project negotiation. A no-op role does not append a record.
            if(collaboration is not null)
            {
                var member=collaboration.FindMember(participant)??throw new InvalidOperationException("Member record absent");
                var next=action=="revoke"?member with{Revoked=true}:member with{Mode=action};
                if(next!=member)collaboration.SetMember(next);else if(expectedVersion is not null)return new{participant,role=member.Mode};
            }
            if(collaboration!=null&&sessions.Values.Any(s=>s.Role==old&&YogiAllowed(s)))
                foreach(var s in sessions.Values.Where(YogiAllowed))
                    if(collaboration.Directory.Sees(s.Role.Name,participant))s.RecipientEpoch++;
            // Invalidate all current sessions and votes before updating authority.
            foreach(var session in sessions.Values.Where(session=>session.Role==old).ToArray())ReleaseSession(session);
            if(action=="revoke"){roles.Remove(pair.Key);revoked.Add(pair.Key);}
            else roles[pair.Key]=ParticipantRole(participant,action,null);
            RefreshTeams();
            return new{participant,role=action=="revoke"?"revoked":action};
        }
    }
    string MemberKey(HttpContext context,string credential)
    {
        var bound=LocalCollaborationLedger.Hash(LocalLanTransport.Channel(context)+"|"+credential);
        // Existing operator-issued memberships predate route-bound GUI invitations.
        return roles.ContainsKey(bound)||revoked.Contains(bound)||collaboration?.RetiredKey(bound)==true
            ? bound:LocalCollaborationLedger.Hash(credential);
    }
    bool IsRevoked(HttpContext c)
    {
        string auth=c.Request.Headers.Authorization.ToString();
        return auth.StartsWith("Bearer ",StringComparison.Ordinal)&&(revoked.Contains(auth[7..])||collaboration is not null&&auth.Length==55&&revoked.Contains(MemberKey(c,auth[7..])));
    }
    IResult UnauthorizedRole(HttpContext c)
    {
        if(IsRevoked(c))return Results.Json(new{error="Participant revoked",code="participant_revoked"},statusCode:403);
        string auth=c.Request.Headers.Authorization.ToString();
        if(auth.StartsWith("Bearer ",StringComparison.Ordinal)&&auth.Length==55){
            var key=collaboration==null?auth[7..]:MemberKey(c,auth[7..]);
            if(roles.TryGetValue(key,out var member)&&member.Participant&&(!RoomOpen||collaboration?.RetiredKey(key)==true))
                return Results.Json(new{error="참가 방이 닫혔습니다. 새 초대가 필요합니다.",code="room_closed"},statusCode:403);
        }
        return Results.Unauthorized();
    }
    Role? Authenticate(HttpContext c)
    {
        string auth=c.Request.Headers.Authorization.ToString();
        if(collaboration?.Available==false||!auth.StartsWith("Bearer ",StringComparison.Ordinal))return null;
        RefreshContentRoles();
        if(roles.TryGetValue(auth[7..],out var role)&&(!role.Participant||collaboration is null))return LocalLanTransport.IsPeer(c)||role.Participant&&!RoomOpen?null:role;
        if(collaboration==null||!RoomOpen||auth.Length!=55)return null;
        string key=MemberKey(c,auth[7..]);
        return !collaboration.RetiredKey(key)&&roles.TryGetValue(key,out role)&&role.Participant?role:null;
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
            string generation="";
            if(collaboration is not null&&sessions.TryGetValue(c.Request.Headers[SessionHeader].ToString(),out var prior)&&prior.Role==role)
            {
                membership("detach",role.Name,prior.Id);
                generation=membership("resume",role.Name,prior.Id);
                ReleaseSession(prior);
                if(generation=="")return Results.Unauthorized();
            }
            bool recovered=generation!="";
            if(sessions.Count>=64)return Results.StatusCode(429);
            if(!recovered)generation=membership("attach",role.Name,"");
            if(generation=="")return Results.StatusCode(429);
            var session=new Session(generation,role,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!));
            // Joining writers can carry local drafts. Invalidate the
            // old peer-consent set before admitting a new participant.
            if(role.Write)foreach(var proposal in proposals.Values.Where(p=>NegotiationOverlap(role,p)).ToArray())Cancel(proposal);
            sessions.Add(session.Id,session);
            var primaryRig=rigAssets?.Primary;
            return Results.Json(new { session=session.Id, participant=role.Name, canWrite=role.Write,contentScope=ScopeIdentity(role),
                participantMode=collaboration is null?null:!role.Participant?"owner":collaboration.FindMember(role.Name)?.Mode=="scoped-viewer"?"scoped-viewer":
                    role.AllowedWrites!=null?role.Write?"bounded-editor":"bounded-viewer":role.Write?"editor":"viewer",
                recovered,durableSession=collaboration is not null, chatAvailable=collaboration is not null&&FullRole(role), chatArchive=collaboration is not null&&!role.Participant,yogiAvailable=YogiAllowed(session),
                objects=role.Read.Where(CatalogContains).Order(StringComparer.Ordinal).ToArray(),
                catalog=role.Read.Where(CatalogContains).Order(StringComparer.Ordinal).Select(id=>Describe(role,id)).ToArray(), projectOverlay, projectName, integrated, workspaceKey, saveContract=integrated?BrowserSaveContract.Current:null, historyAvailable=integrated&&FullRole(role),elementViewAvailable=integrated&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)&&NativeElementViewBundle.Available,elementViewIdentity=integrated&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?NativeElementViewBundle.Identity:null,workspace3dAvailable=integrated&&FullRole(role)&&IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)&&NativeWorkspaceBundle.Available,
                schemas=integrated&&!role.Scoped?catalog.SchemaDescriptors(role.Read):[],
                languageBrowser=WidgetOwner(role)&&Widgets!.Named,
                // Navigation only. No document bodies, resource handles or extra grants.
                visualDocuments=homeApproval is not null&&FullRole(role)&&(CanReadRig(role)||MayStartRig(session))?new {
                    startRig=MayStartRig(session),jointLimit=rigAssets!.JointLimit,pairs=rigAssets.Pairs.Where(pair=>CanReadRig(role,pair)).Select(pair=>new{
                        rig=pair.Rig?.ObjectId,description=pair.Description,render=PictureOwner(role,pair)?pair.Render.ObjectId:null,
                        parts=pair.Parts is {} part&&CanReceive(role,part)?part.ObjectId:null,addPart=MayAddPart(session,pair),attach=MeshOwner(role,pair),
                        variantOwner=CanDeclareVariant(session,pair)?pair.Owner:null,
                        joints=pair.Rig!=null&&CanReceive(role,pair.Rig)?pair.JointIndex(journal):[]}).ToArray(),
                    rig=primaryRig?.Rig?.ObjectId,variantOwner=!rigAssets.Multiple&&CanDeclareVariant(session,primaryRig)?primaryRig?.Owner:null,
                    variant=primaryRig?.OnlyVariant is {} slot&&CanReceive(role,slot)?slot.ObjectId:null,
                    variants=rigAssets.Pairs.Where(p=>CanReadRig(role,p)).SelectMany(p=>p.Variants.Where(t=>CanReceive(role,t)).Select(t=>p.VariantChoice(journal,t))).ToArray(),
                    joints=primaryRig?.Rig is {} boneSource&&CanReceive(role,boneSource)?primaryRig.JointIndex(journal):[],
                    render=PictureOwner(role)?primaryRig?.Render.ObjectId:null,
                    parts=primaryRig?.Parts is {} target&&CanReceive(role,target)?target.ObjectId:null,
                    attach=MeshOwner(role,primaryRig),
                    editable=rigAssets.Pairs.Where(p=>CanReadRig(role,p)).SelectMany(p=>new[]{p.Rig,p.Render,p.Parts}).OfType<RevisionTarget>().Concat(rigAssets.Pairs.SelectMany(p=>p.Variants))
                        .Where(t=>CanReceive(role,t)&&MayWrite(session,t)).Select(t=>t.ObjectId).ToArray()
                }:null,
                spriteBrowser=WidgetOwner(role)&&(Widgets!.Sprites.Any()||creation?.FixedView(WidgetLayouts.Sprite,journal)!=null),
                schemaEdits=integrated&&FullRole(role)&&creation is {Pair:true}?creation.Schemas(journal).Select(EditorSchema).ToArray():[],
                nominalChoices=integrated&&FullRole(role)?creation?.TypeChoices(role.Read.Contains)??[]:[],
                contextActions=ContextFunctions(role,null),
                contextOwners=MenuOwner(role)?catalog.ContextMenu.Scoped.Keys.Where(id=>ActiveEntry(role,id)).ToArray():[],
                widgetAuthoring=WidgetOwner(role),widgetRemoveUndo=RemovalUndo(role),widgetCopyUndo=WidgetOwner(role)&&creation?.LastCopy is {} last&&(ObjectCreationSpec.WidgetHead(last.Targets[0])||ObjectCreationSpec.NewWidget(last.Targets[0]))?CopyUndo(role):null,copyEnabled=CopyAccess(role),copyUndo=CopyUndo(role),linkUndo=LinkReceipt(role),
                projectViews=integrated&&!role.Scoped?catalog.ProjectViews(id=>role.Read.Contains(id)&&CatalogContains(id)):[],
                functionTypes=FullRole(role)?contracts?.FunctionTypes()??[]:[],moduleProject=FullRole(role)?contracts?.ProjectOwner:null,moduleChoices=FullRole(role)?contracts?.ModuleChoices()??[]:[],moduleIds=FullRole(role)?contracts?.Modules()??[]:[] });
        }
    }
    IResult WithSession(HttpContext c,Func<Session,IResult> operation)
    {
        lock(gate)
        {
            Expire();
            var role=Authenticate(c);
            if(role is null||!sessions.TryGetValue(c.Request.Headers[SessionHeader].ToString(),out var session)||session.Role!=role||membership("live",role.Name,session.Id)!=role.Name)
                return role?.Participant==true?Results.Json(new{code="content_scope_changed"},statusCode:403):UnauthorizedRole(c);
            if(role.AllowedWrites!=null&&c.Request.Path.Value?.Split("/api/",StringSplitOptions.None).Last().ToLowerInvariant() is not
                ("composition" or "events" or "read" or "finder/search" or "propose" or "vote" or "submit" or "cancel" or "disconnect" or "shared-talk" or "peer-media" or "peer-task" or "peer-functions" or "table-undo" or "team"))
                return Results.StatusCode(403);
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
        ReleasePeer(session);sessions.Remove(session.Id);membership("drop",session.Role.Name,session.Id);
        foreach(var c in negotiations.Values.Where(c=>!c.Terminal&&(c.Invited.ContainsKey(session.Id)||c.Members.Values.Contains(session))).ToArray())
        {c.State="stale";NotifyNegotiation(c);}
    }
    IResult Disconnect(Session session)
    {
        ReleaseSession(session);
        return Results.Ok();
    }
    bool CanReadRig(Role role)=>CanReadRig(role,rigAssets?.Primary);
    bool CanReadRig(Role role,RigAssetCatalog? pair)=>pair!=null&&role.Read.Contains(pair.Render.ObjectId)&&CanReadField(role,pair.Render)&&
        (pair.Rig is not { } rig||role.Read.Contains(rig.ObjectId)&&CanReadField(role,rig));
    bool PictureOwner(Role role)=>PictureOwner(role,rigAssets?.Primary);
    bool LocalPictureOwner(Role role)=>homeApproval is not null&&role==roles[Tokens["writerA"]]&&!role.Participant&&role.Write;
    bool PictureOwner(Role role,RigAssetCatalog? pair)=>pair?.PicturesEnabled==true&&LocalPictureOwner(role)&&CanReadRig(role,pair);
    bool MeshOwner(Role role,RigAssetCatalog? pair)=>PictureOwner(role,pair)&&pair?.MeshEnabled==true;
    bool CanPreviewLayers(Role role,RigAssetCatalog? pair)=>MeshOwner(role,pair)&&pair!.Parts is {} parts&&CanReceive(role,parts);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record MeshSource(string Id,string Hash);
    IResult MeshInfo(Session session,MeshSource request)
    {
        if(rigAssets?.Pairs.Any(p=>CanPreviewLayers(session.Role,p))!=true)return Results.StatusCode(403);
        try
        {
            var ledger=Resources(false)??throw new InvalidOperationException();
            var geometry=ledger.ReadMesh(request.Id,request.Hash).TrimStart('\uFEFF');
            var (vertices,triangles)=NativeRigAssetPolicy.ReadObj(geometry,[1,0,0,0, 0,1,0,0, 0,0,1,0, 0,0,0,1]);
            return Results.Json(new{vertices,triangles});
        }
        catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or FormatException or OverflowException)
        {return Results.Conflict(new{error="확정 OBJ를 확인하세요. 정점 v와 삼각형 f만 지원합니다."});}
    }
    sealed record VariantPlan(Guid Token,string Owner,string Source,long Version,long Revision,string Id);
    sealed record VariantSave(VariantPlan Plan,string Document);
    bool CanDeclareVariant(Session session,RigAssetCatalog? pair)=>integrated&&session.Local&&PictureOwner(session.Role,pair)&&FullRole(session.Role)&&
        pair is {Owner:not null,Rig:{} source}&&creation is {Pair:true}&&session.Role.Read.Contains(creation.Anchor)&&
        CatalogContains(creation.Anchor)&&MayWrite(session,source)&&!journal.IsUncertain;
    void PublishNative(RevisionTarget target,string type)
    {
        string id=target.ObjectId;
        var field=new TargetProjectField(target.FieldId,type,true,JsonSerializer.SerializeToElement(""));
        catalog.Register(id,"object");
        objectFields.Add(id,[field]);descriptors.Add(target,field);
        foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
    }
    IResult PrepareVariant(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(source!=null&&pair?.Rig?.ObjectId!=source)return Results.StatusCode(403);
        if(!CanDeclareVariant(session,pair))return Results.StatusCode(403);
        var rig=pair!.Rig!;
        var token=Guid.NewGuid();
        var plan=new VariantPlan(token,pair.Owner!,rig.ObjectId,journal.Get(rig).Version,journal.Revision,pair.NewId(token));
        if(!creation!.CanDeclareVariant(plan.Id)||CatalogContains(plan.Id))
            return Results.Conflict(new{error="새 변형 ID 또는 파일을 사용할 수 없습니다."});
        session.VariantRequest=plan;
        return Results.Json(plan);
    }
    IResult SaveVariant(Session session,VariantSave request)
    {
        var pair=rigAssets?.Pair(request.Plan?.Source);
        if(!CanDeclareVariant(session,pair))return Results.StatusCode(403);
        if(request.Plan is not {} plan||session.VariantRequest!=plan||plan.Source!=RigAssetCatalog.VariantSource(request.Document)||plan.Source!=pair!.Rig!.ObjectId||plan.Revision!=journal.Revision||
           plan.Version!=journal.Get(pair!.Rig!).Version||plan.Id!=pair.NewId(plan.Token)||
           !creation!.CanDeclareVariant(plan.Id)||CatalogContains(plan.Id)||pending.ContainsKey(pair.Rig!)||
           pending.Keys.Any(t=>t.ObjectId==plan.Id||reservations.Claims(t).Any(c=>c.ObjectId==plan.Id)))
            return Results.Conflict(new{error="생성 위치·원본 또는 프로젝트가 변경되었습니다. 다시 선택하세요."});
        var changes=pair.Declaration(plan.Token,request.Document);
        if(!pair.Initial(creation,changes[1].Target,changes[1].Value))
            return Results.BadRequest(new{error="변형 이름과 관절 값을 확인하세요."});
        RevisionCommit commit;
        try{commit=journal.Commit(plan.Token,session.Role.Name,changes);}
        catch(InvalidOperationException){return Results.Conflict(new{error="원본 ID·관절·변형 이름 또는 선언 상태를 확인하세요."});}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            return Results.Conflict(new{error="저장 확인이 중단되었습니다. 재시작 후 확정 목록을 확인하세요."});
        }
        session.VariantRequest=null;
        var target=changes[1].Target;
        PublishNative(target,RigAssetCatalog.VariantType);
        object Entry(Session viewer)=>new{kind="catalog-entry",id=target.ObjectId,entry=Describe(viewer.Role,target.ObjectId),
            variant=pair.VariantChoice(journal,target),editable=MayWrite(viewer,target),revision=commit.Revision};
        foreach(var viewer in sessions.Values.Where(s=>CanReceive(s.Role,target)))Emit(viewer,target,Entry(viewer));
        return Results.Json(Entry(session));
    }
    IResult VariantSlots(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(source!=null&&pair?.Rig?.ObjectId!=source)return Results.StatusCode(403);
        var role=session.Role;
        if(!integrated||homeApproval is null||!FullRole(role)||pair?.Rig is not {} rig||!CanReceive(role,rig)||!CanReadRig(role,pair))
            return Results.StatusCode(403);
        return Results.Json(new{id=rig.ObjectId,journal.Get(rig).Version,owner=CanDeclareVariant(session,pair)?pair.Owner:null,
            slots=pair.Variants.Where(t=>CanReceive(role,t)&&MayWrite(session,t)).Select(t=>pair.VariantChoice(journal,t)).ToArray()});
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SkinRequest(string Part,string Rig,long PartVersion,long RigVersion,string Id,string Hash,JsonElement? Transform=null,string? Joint=null);
    IResult SkinCheck(Session session,SkinRequest request)
    {
        var pair=rigAssets?.Pair(request.Part);
        if(!CanPreviewLayers(session.Role,pair)||!pair!.SkinEnabled||pair.Parts is not {} part||
            part.ObjectId!=request.Part||!MayWrite(session,part)||!CanReceive(session.Role,pair.Rig!))
            return Results.StatusCode(403);
        try{
            var rig=journal.Get(pair.Rig!);var current=journal.Get(part);
            if(request.Rig!=pair.Rig!.ObjectId||current.Version!=request.PartVersion||rig.Version!=request.RigVersion||
                !RigAssetCatalog.CanLinkSkin(current.Value.GetString()!,request.Id,request.Hash)||
                !pair.SkinPlacement&&(request.Transform!=null||request.Joint!=null))
                return Results.Conflict(new{error="Part와 확정 원본 또는 메시 팩을 다시 확인하세요."});
            var text=rig.Value.GetString()!;
            string file=(Resources(false)??throw new InvalidOperationException()).ReadSkin(request.Id,request.Hash,pair.ModelSkins);
            var result=CheckSkin(text,file,request.Hash,null,pair.BasicSkinOnly);
            var skin=JsonSerializer.SerializeToNode(new{id=request.Id,hash=request.Hash,node=result["node"],joints=result["joints"]})!;
            if(request.Joint!=null)skin["joint"]=request.Joint;
            if(request.Transform!=null)skin["transform"]=JsonSerializer.SerializeToNode(request.Transform);
            string document=JsonSerializer.Serialize(new{schemaVersion=2,rig=JsonNode.Parse(text)!["id"],parts=Array.Empty<object>(),skin});
            _=NativeRigAssetPolicy.Plan(document,text);
            if(request.Joint!=null||request.Transform!=null)
                result=CheckSkin(text,file,request.Hash,JsonSerializer.SerializeToElement(skin),pair.BasicSkinOnly);
            return Results.Json(new{document,request.RigVersion,request.PartVersion,result});
        }catch(ArgumentException e)when(e.Message.Any(c=>c>='가'&&c<='힣'))
        {return Results.Conflict(new{error=e.Message});}
        catch(Exception e)when(e is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or
            JsonException or FormatException or OverflowException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException)
        {return Results.Conflict(new{error="확정 모델의 해시, 스킨·관절·역바인드와 정점 자료를 확인하세요."});}
    }
    static JsonNode CheckSkin(string rig,string file,string hash,JsonElement? saved,bool basicOnly){
        var action=JsonNode.Parse(rig)!["actions"]![0]!["id"]!.ToString();
        string pose=NativeRigAssetPolicy.Rig("evaluate",rig,JsonSerializer.Serialize(new{action,time=0,loop=false}));
        var result=JsonNode.Parse(NativeRigAssetPolicy.SkinModel(file,hash,pose,saved,rig))!;
        if(basicOnly&&result["normals"]!=null)throw new ArgumentException("현재 프로젝트의 이전 메시 팩은 이 GLB 형상을 지원하지 않습니다.");
        return result;
    }
    IResult MeshChoices(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(source!=null&&pair?.Rig?.ObjectId!=source&&pair?.Parts?.ObjectId!=source)return Results.StatusCode(403);
        if(!MeshOwner(session.Role,pair))return Results.StatusCode(403);
        try{return Results.Json(new{meshes=Resources(false)?.Meshes()??[],joints=pair!.Joints(journal),jointLabels=pair.JointIndex(journal),rigId=pair.Rig!.ObjectId,
            boneChoice=CanPreviewLayers(session.Role,pair)&&pair.BindTargets&&pair.OnlyVariant is {} slot&&CanReceive(session.Role,slot)?pair.VariantChoice(journal,slot):null,
            boneChoices=CanPreviewLayers(session.Role,pair)&&pair.BindTargets?pair.Variants.Where(t=>CanReceive(session.Role,t)).Select(t=>pair.VariantChoice(journal,t)).ToArray():[],
            skins=CanPreviewLayers(session.Role,pair)&&pair.SkinEnabled?Resources(false)?.Skins(pair.ModelSkins)??[]:null,
            layerTransforms=CanPreviewLayers(session.Role,pair)&&pair.LayerTransforms,
            motion=CanPreviewLayers(session.Role,pair)?pair.MotionChoices(journal):null,
            native=pair.Parts is null?null:pair.Choices(journal),rigVersion=journal.Get(pair.Rig!).Version});}
        catch(Exception e)when(e is IOException or InvalidOperationException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current managed assets unavailable"});}
    }
    string MeshSources(RigAssetCatalog.PictureRef[] refs)=>refs.Length==0?"{}":
        (Resources(false)??throw new InvalidOperationException()).ReadMeshes(refs);
    IResult MotionTarget(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(homeApproval is null||!CanReadRig(session.Role,pair)||pair!.Rig is not {} rig||
            !CanReceive(session.Role,rig)||!CanReceive(session.Role,pair.Render))return Results.StatusCode(403);
        return Results.Json(pair.MotionTarget(journal,MayWrite(session,rig)));
    }
    IResult JointUses(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(!integrated||!FullRole(session.Role)||!CanReadRig(session.Role,pair)||
            pair!.Rig is not {} rig||!MayWrite(session,rig)||
            pair.Variants.Any(v=>!CanReceive(session.Role,v))||
            pair.Parts is {} parts&&!CanReceive(session.Role,parts))return Results.StatusCode(403);
        return Results.Json(pair.JointUses(journal));
    }
    // Only a retained, isolated edit of this exact current Rig can supply
    // the undo draft. The client must still negotiate and Save normally.
    IResult PreviousRig(Session session)=>PreviousRig(session,false);
    IResult PreviousRig(Session session,bool pictures,string? source=null)
    {
        var pair=rigAssets?.Pair(source);
        if(!integrated||!FullRole(session.Role)||!CanReadRig(session.Role,pair)||pictures&&!PictureOwner(session.Role,pair)||
            (pictures?pair!.Render:pair!.Rig) is not {} rig||!MayWrite(session,rig))
            return Results.StatusCode(403);
        return PreviousStandalone(rig,prior=>RigAssetCatalog.Valid(pictures?RigAssetCatalog.RenderType:RigAssetCatalog.RigType,prior));
    }
    IResult PreviousVariant(Session session,string? id)
    {
        var pair=rigAssets?.Pair(id);
        if((id==null?pair?.OnlyVariant:pair?.FindVariant(id)) is not {} slot||!CanReceive(session.Role,slot)||!MayWrite(session,slot))return Results.StatusCode(403);
        if(pair!.Generated(slot)&&journal.Get(slot).Version==1&&!journal.IsUncertain)
            return Results.Json(new{id=slot.ObjectId,version=1,revision=pair.CreationRevision(slot),document="",sourceVersion=journal.Get(pair.Rig!).Version});
        return PreviousStandalone(slot,v=>RigAssetCatalog.Valid(RigAssetCatalog.VariantType,v));
    }
    IResult PreviousParts(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        if(source!=null&&pair?.Parts?.ObjectId!=source)return Results.StatusCode(403);
        if(!integrated||!FullRole(session.Role)||!CanPreviewLayers(session.Role,pair)||
            pair!.Parts is not {} parts||!MayWrite(session,parts))return Results.StatusCode(403);
        return PreviousStandalone(parts,prior=>
        {
            if(!RigAssetCatalog.Valid(RigAssetCatalog.PartType,prior))return false;
            // An inverse is a new draft. The OBJ or its joint may no longer exist.
            try
            {
                string doc=prior.GetString()!;
                pair.VerifyAssembly(journal,doc,MeshSources(RigAssetCatalog.PartRefs(doc)));
                return true;
            }
            catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or
                ArgumentException or FormatException or OverflowException or KeyNotFoundException or IndexOutOfRangeException)
            {return false;}
        });
    }
    IResult PreviousOutput(Session session,string implementation,string output)
    {
        var target=new RevisionTarget(implementation,"$output-binding:"+output);
        if(!integrated||!FullRole(session.Role)||!session.Role.Write||!CanReceive(session.Role,target)||
            !journal.Contains(target)||!MayWrite(session,target)||blueprints.Insertion(target) is not {} insertion||
            insertion.FindBinding(target) is not {Owner:null,ValueNode:not null} binding||binding.Name!=output)
            return Results.StatusCode(403);
        // First edits of an implicit output have no journal Before. Only
        // restore the exact original edge if it still passes normal planning.
        return PreviousStandalone(target,prior=>insertion.Plan(target,prior,journal,static _=>true)
            is [{Target:var key}]&&key==target,binding.Initial);
    }
    // Describe the effective body for this specific implementation, not which
    // provider a module or a caller will dispatch to. Do not expose source here.
    IResult FunctionTarget(Session session,string declaration,string target)
    {
        var role=session.Role;
        bool Visible(string id)=>ActiveEntry(role,id)&&Describe(role,id).Ownership!="approved-candidate";
        if(homeSettings is null||!FullRole(role)||role.Scoped||!Visible(declaration)||
            Describe(role,declaration).Document is not { } doc||!Visible(doc.Function)||
            (doc.Implementation??doc.Provider) is not { } provider||!Visible(provider)||
            declaration!=doc.Function&&declaration!=provider)return Results.StatusCode(403);
        if(journal.IsUncertain||!CurrentHomeTargets().Contains(target,StringComparer.Ordinal)||
            homeSettings.Targets.SingleOrDefault(item=>item.Name==target) is not { } mapping)
            return Results.Conflict(new{error="현재 프로젝트에 활성화된 빌드 대상이 아닙니다."});
        // Never mistake a filtered-out override for a common fallback.
        var all=catalog.Document(provider,_=>true);
        if(all is null||all.Function!=doc.Function||!all.Variants.SequenceEqual(doc.Variants)||
            all.Variants.Any(v=>!Visible(v.Owner??provider)))return Results.StatusCode(403);
        var common=all.Variants.SingleOrDefault(v=>v.Target=="common");
        var selected=all.Variants.SingleOrDefault(v=>v.Target==target)??common;
        object? Link(SemanticProjectCatalog.FunctionVariant? variant)
        {
            if(variant is null)return null;
            string owner=variant.Owner??provider;
            var field=new RevisionTarget(owner,"body:"+variant.Target);
            bool source=variant.SourceKind=="csharp"&&CanReceive(role,field)&&journal.Contains(field)&&
                descriptors.TryGetValue(field,out var spec)&&spec.Type==AuthoredSourceTarget.Type;
            return new{owner,variant.Target,variant.SourceKind,source,version=source?journal.Get(field).Version:0,
                editable=source&&MayWrite(session,field)};
        }
        var candidate=new RevisionTarget(provider,"body:"+target);
        bool create=targetBodies?.Available(candidate,journal)==true&&!descriptors.ContainsKey(candidate)&&
            !blueprints.TargetGraphs.ConflictingBody(candidate)&&MayWrite(session,candidate);
        var targets=CurrentHomeTargets().Where(name=>homeSettings.Targets.Any(t=>t.Name==name))
            .Select(name=>new{name,body=Link(all.Variants.SingleOrDefault(v=>v.Target==name)??common)}).ToArray();
        return Results.Json(new{target,targets,revision=journal.Revision,builder=mapping.Id,doc.Function,doc.Signature,provider,
            selected=Link(selected),common=Link(common),create});
    }
    IResult PreviousBody(Session session,string implementation,string? region)
    {
        var target=new RevisionTarget(implementation,region??"body:common");
        if(region is "body:windows" or "body:linux")
        {
            // A creation or group change has no standalone prior text.
            if(!FullRole(session.Role)||!ActiveEntry(session.Role,implementation)||!CanReceive(session.Role,target)||
                targetBodies?.Available(target,journal)!=true||homeSettings is null||
                !CurrentHomeTargets().Contains(region[5..],StringComparer.Ordinal))return Results.StatusCode(403);
        }
        else if(region is not null)
        {
            // Only an originally admitted, still present top-level helper pair.
            // Do not expose history of arbitrary source fields by name.
            string? key=region.StartsWith("node:",StringComparison.Ordinal)?region[5..]:
                region.StartsWith("node-helper:",StringComparison.Ordinal)?region[12..]:null;
            bool Editable(RevisionTarget part)=>CanReceive(session.Role,part)&&journal.Contains(part)&&
                descriptors.TryGetValue(part,out var member)&&member.Type==AuthoredSourceTarget.Type&&MayWrite(session,part);
            if(!integrated||!FullRole(session.Role)||string.IsNullOrEmpty(key)||key.Contains('/')||
                !Editable(new(implementation,"node:"+key))||!Editable(new(implementation,"node-helper:"+key))||
                blueprints.FindScope(implementation) is not {Observed:{} observed} scope||
                !observed.Sources.TryGetValue(key,out var bytes)||!ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers")||
                !scope.View(journal)["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==key&&
                    node["kind"]?.ToString()=="code"&&node["control"]?.ToString()=="next"))
                return Results.StatusCode(403);
        }
        if(!integrated||!FullRole(session.Role)||!descriptors.TryGetValue(target,out var field)||
            field.Type!=AuthoredSourceTarget.Type||!journal.Contains(target)||!MayWrite(session,target))
            return Results.StatusCode(403);
        return PreviousStandalone(target,prior=>prior.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(prior.GetString()!));
    }
    IResult PreviousDensity(Session session,string sprite)
    {
        var target=new RevisionTarget(sprite,"PixelsPerUnit");
        if(!integrated||!WidgetOwner(session.Role)||Widgets?.Measured.Contains(sprite)!=true||
            !CatalogContains(sprite)||!CanReceive(session.Role,target)||!MayWrite(session,target)||!journal.Contains(target))
            return Results.StatusCode(403);
        return PreviousStandalone(target,prior=>WideNumeric.TryDecode("double",prior,out var n)&&n.GetDouble() is >=0.001 and <=100000);
    }
    IResult PreviousWidgetName(Session session,string widget)
    {
        var target=new RevisionTarget(widget,"Name");
        if(!integrated||!FullRole(session.Role)||Widgets?.CopyType(widget)==null||Widgets.DocumentRoots.Contains(widget)||
            !CatalogContains(widget)||!CanReceive(session.Role,target)||!MayWrite(session,target)||!journal.Contains(target))
            return Results.StatusCode(403);
        // Never split a tree move or a multi-property save into a name-only undo.
        return PreviousStandalone(target,prior=>prior.ValueKind==JsonValueKind.String&&WidgetLayouts.ValidDocumentTitle(prior.GetString()));
    }
    IResult PreviousSound(Session session,string binding)
    {
        var target=new RevisionTarget(binding,"Sound");
        if(!integrated||!WidgetOwner(session.Role)||Widgets?.SoundSlots.Contains(binding)!=true||
            !CatalogContains(binding)||!CanReceive(session.Role,target)||!MayWrite(session,target)||!journal.Contains(target))
            return Results.StatusCode(403);
        // Validate against today's trim and managed files. Never extract just
        // the Sound member of a multi-field save or persist anything here.
        return PreviousStandalone(target,prior=>prior.ValueKind==JsonValueKind.String&&
            ValidWidgetSave(session.Role,[new RevisionChange(target,journal.Get(target).Version,prior)],true));
    }
    IResult PreviousKey(Session session,string binding)
    {
        var target=new RevisionTarget(binding,"KeyCode");
        if(!integrated||!FullRole(session.Role)||(Widgets?.Bindings.Contains(binding)!=true&&!GameInput(target)&&Widgets?.IOType(binding)!=WidgetLayouts.InputAction)||
            !session.Role.Read.Contains(binding)||!CatalogContains(binding)||!CanReadField(session.Role,target)||!MayWrite(session,target))
            return Results.StatusCode(403);
        return PreviousStandalone(target,prior=>prior.ValueKind==JsonValueKind.String&&WidgetLayouts.TryRoutes(prior.GetString(),out _));
    }
    IResult PreviousStyle(Session session,string definition,string locale)
    {
        var target=locale=="target"?new RevisionTarget(definition,NativePresentation.NounLink):locale.StartsWith("parts:",StringComparison.Ordinal)?
            NativePresentation.PartsTarget(definition,locale[6..]):NativePresentation.StyleTarget(definition,locale);
        if(!integrated||!WidgetOwner(session.Role)||!CanReceive(session.Role,target)||!presentation.LanguageMetadata(target)||
            !CatalogContains(definition)||!MayWrite(session,target)||!journal.Contains(target))return Results.StatusCode(403);
        return PreviousStandalone(target,value=>presentation.Valid(target,value)&&
            (!presentation.IsNounLink(target)||value.GetString() is not {Length:>0} link||CanName(session.Role,link)),presentation.InitialStyle(target));
    }
    IResult PreviousStandalone(RevisionTarget target,Func<JsonElement,bool> valid,JsonElement? initial=null)
    {
        if(journal.IsUncertain)return Results.Conflict(new{error="확정 이력을 검증할 수 없습니다."});
        var current=journal.Get(target);
        long? cursor=null;
        for(int page=0;page<13;page++)
        {
            var entries=journal.RecentHistory(cursor,20);
            foreach(var entry in entries)
            {
                if(!entry.Changes.Any(change=>change.Target==target))continue;
                if(entry.Changes is [var change]&&(change.Before?.Value??initial) is {} prior&&change.After.Version==current.Version&&
                    JsonElement.DeepEquals(change.After.Value,current.Value)&&valid(prior))
                    return Results.Json(new{id=target.ObjectId,current.Version,entry.Revision,document=prior,sourceVersion=rigAssets?.Pair(target.ObjectId) is {} ownerPair&&ownerPair.IsVariant(target)?(long?)journal.Get(ownerPair.Rig!).Version:null});
                return Results.Conflict(new{error="이 변경을 독립적으로 되돌릴 수 없습니다."});
            }
            if(entries.Length<20)break;
            cursor=entries[^1].Revision;
        }
        return Results.Conflict(new{error="보관된 이력에서 직전 변경을 찾지 못했습니다."});
    }
    bool CanResolveSprite(Role role,string id)=>WidgetOwner(role)&&PictureOwner(role)&&rigAssets!.SpriteFrames&&
        Widgets!.IsSprite(id)&&role.Read.Contains(id)&&CatalogContains(id)&&Widgets.SpriteKeys(id).All(f=>CanReadField(role,new(id,f)))&&
        WidgetLayouts.Picture(journal.Get(new(id,"SourceImage")).Value)!=null;
    IResult RigPreview(Session session,RigAssetCatalog.PreviewRequest request,bool local=false)
    {
        bool Resolve(string id)=>local&&CanResolveSprite(session.Role,id);
        var pair=rigAssets?.Pair(request.Id);
        if(!CanReadRig(session.Role,pair))return Results.NotFound();
        if((request.MotionMesh is not null||request.Mesh?.Transform is not null||request.Mesh?.PartVersion is not null)&&(!local||!CanPreviewLayers(session.Role,pair)))return Results.StatusCode(403);
        if(request.MotionMesh?.TargetBone is {} target&&pair!.FindVariant(target) is {} variant&&!CanReceive(session.Role,variant))
            return Results.StatusCode(403);
        if(request.Mesh is {TargetBone:not null} binding)
        {
            if(!local||!CanPreviewLayers(session.Role,pair)||!pair!.BindTargets||pair.Variants.Any(v=>!CanReceive(session.Role,v)))
                return Results.StatusCode(403);
            if(request.Id!=pair.Rig!.ObjectId||request.Parts||request.MotionMesh!=null||request.Action!=""||request.Time!=0||request.Loop)
                return Results.Conflict(new{error="확정 기준 자세에서만 원본과 변형을 비교할 수 있습니다."});
            try{
                var geometry=(Resources(false)??throw new InvalidOperationException()).ReadMesh(binding);
                return Results.Json(pair.CompareBind(journal,binding,geometry));
            }
            catch(ArgumentException error)when(error.Message.StartsWith("뼈대",StringComparison.Ordinal)||
                error.Message.StartsWith("현재 프로젝트",StringComparison.Ordinal)||error.Message.StartsWith("원본에",StringComparison.Ordinal))
            {return Results.Conflict(new{error=error.Message});}
            catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or FormatException or OverflowException)
            {return Results.Conflict(new{error="확정 OBJ의 해시·삼각형과 관절 및 레이어 변환 범위를 확인하세요."});}
        }
        if(request.Parts)
        {
            if(!local||!MeshOwner(session.Role,pair)||pair!.Parts is not {} parts||!session.Role.Read.Contains(parts.ObjectId))return Results.StatusCode(403);
            try{return Results.Json(pair.Preview(journal,request,MeshSources(pair.PartRefs(journal)),Resolve));}
            catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or FormatException or OverflowException)
            {return Results.Conflict(new{error="확정 Part와 Rig 동작, OBJ 자산을 확인하세요."});}
        }
        if(request.Mesh is not null||request.MotionMesh is not null)
        {
            if(!local||!MeshOwner(session.Role,pair))return Results.StatusCode(403);
            try
            {
                var resources=Resources(false)??throw new InvalidOperationException();
                var geometry=request.Mesh is {} mesh?resources.ReadMesh(mesh):null;
                return Results.Json(pair!.Preview(journal,request,geometry,Resolve,resources.ReadMesh,MeshSources));
            }
            catch(Exception error)when(error is ArgumentException or InvalidOperationException or IOException or UnauthorizedAccessException or JsonException or FormatException or OverflowException)
            {return Results.Conflict(new{error=request.MotionMesh!=null?"확정 뼈대·변형·Part 또는 OBJ가 변경되었거나 호환되지 않습니다. 메시 목록을 다시 여세요.":"확정 Rig와 OBJ를 다시 확인하세요. 정점 v와 삼각형 f만 지원합니다."});}
        }
        try{return Results.Json(pair!.Preview(journal,request,canResolve:Resolve));}
        catch(Exception error)when(error is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException)
        {return Results.BadRequest(new{error="Confirmed native motion/picture cannot be evaluated at this time"});}
    }
    bool PicturePair(RevisionTarget a,RevisionTarget b)=>rigAssets?.Pair(a.ObjectId) is {} pair&&pair.Rig==a&&pair.Render==b;
    bool PicturePair(TargetBasis[] group)=>group.Length==2&&PicturePair(
        new RevisionTarget(group[0].Id,group[0].Field),new RevisionTarget(group[1].Id,group[1].Field));
    bool PicturePairAccess(Session author,string id)=>integrated&&FullRole(author.Role)&&rigAssets?.Pair(id) is {Rig:{} rig} pair&&
        rig.ObjectId==id&&PictureOwner(author.Role,pair)&&new[]{rig,pair.Render}.All(t=>CanReceive(author.Role,t)&&MayWrite(author,t)&&
            creation?.Available(t,journal)!=false&&creation?.BlockReason(t,journal)==null&&Basis(t).Length==0&&Affected(t).Length==0);
    IResult MotionOwners(Session author)
    {
        if(!author.Local||rigAssets is null||!PictureOwner(author.Role)||journal.IsUncertain)return Results.StatusCode(403);
        var owners=rigAssets.Pairs.Where(p=>p.Rig!=null&&PicturePairAccess(author,p.Rig.ObjectId))
            .Select(p=>new{id=p.Rig!.ObjectId,p.Description,nativeId=p.NativeId??JsonNode.Parse(journal.Get(p.Rig).Value.GetString()!)!["id"]!.GetValue<string>(),render=p.Render.ObjectId,
                version=journal.Get(p.Rig).Version,renderVersion=journal.Get(p.Render).Version});
        return Results.Json(new{owners});
    }
    IResult PictureKeyPair(Session author,bool undo,string? source)
    {
        if(rigAssets?.Pair(source) is not {Rig:{} rig} pair||source!=null&&source!=rig.ObjectId||
            !PicturePairAccess(author,rig.ObjectId))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="저장 이력을 확인하세요."});
        var render=pair.Render;
        if(undo){
            long? cursor=null;
            for(int i=0;i<13;i++){
                var entries=journal.RecentHistory(cursor,20);
                foreach(var entry in entries){
                    if(!entry.Changes.Any(c=>c.Target==rig||c.Target==render))continue;
                    if(entry.Changes.Length==2&&PicturePair(entry.Changes[0].Target,entry.Changes[1].Target)&&
                        UndoPlan(author,entry.Revision) is {} plan&&PicturePair(plan.Targets))
                        return Results.Json(new{plan.Targets,undoRevision=entry.Revision,values=plan.Inverse.Select(c=>c.Value).ToArray()});
                    return Results.Conflict(new{error="이후 편집이 있어 키와 그림을 함께 복원할 수 없습니다."});
                }
                if(entries.Length<20)break;
                cursor=entries[^1].Revision;
            }
            return Results.Conflict(new{error="함께 저장한 키와 그림 이력이 없습니다."});
        }
        var targets=new[]{rig,render}.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,journal.Get(t).Version));
        return Results.Json(new{targets,render=journal.Get(render).Value,choices=pair.Choices(journal)});
    }
    bool ValidPicturePair(RevisionChange[] changes,bool undo,string? poseJoint,RigAssetCatalog.NewMotion? creationPlan)
    {
        try{
            var assets=rigAssets!.Pair(changes[0].Target.ObjectId)!;
            string rig=changes[0].Value.GetString()!,render=changes[1].Value.GetString()!;
            if(creationPlan is not null){
                if(undo||poseJoint is not null||!assets.MotionCreation(journal,rig,render,creationPlan))return false;
            }else if(undo?poseJoint is not null:!assets.PictureKeyInsertion(journal,rig,render,poseJoint))return false;
            if(!assets.ValidSprites(render,Widgets,t=>journal.Get(t).Value)||!VerifyCombinedPictures(RigAssetCatalog.References(render)))return false;
            if(assets is {BindTargets:true,Parts:{} bound}&&journal.Get(bound).Value.GetString() is {} parts&&RigAssetCatalog.HasTarget(parts))
                assets.VerifyAssembly(journal,parts,MeshSources(RigAssetCatalog.PartRefs(parts)),rig,assets.Rig!,null);
            return true;
        }
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or
            JsonException or FormatException or OverflowException or NullReferenceException or KeyNotFoundException or IndexOutOfRangeException){return false;}
    }
    IResult RigPictureChoices(Session session,string? source)
    {
        var pair=rigAssets?.Pair(source);
        // An empty approved project only needs managed PNG choices. It has
        // no document for native action/track or Sprite lookup yet.
        bool first=source==null&&FirstPicturePlan(session);
        if(!first&&!PictureOwner(session.Role,pair))return Results.StatusCode(403);
        try{return Results.Json(new{native=pair?.Choices(journal),
            sprites=Widgets?.Sprites.Where(id=>CanResolveSprite(session.Role,id)).Select(id=>new{id,name=Widgets.Title(id)}).ToArray()??[],
            resources=(Resources(false)?.Pictures()??[]).Concat(ReusableAssets().Select(ManagedResourceLedger.ImportedPicture)).ToArray()});}
        catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current managed picture library unavailable"});}
    }
    IResult RigPictureRead(Session session,RigAssetCatalog.PictureRef request)
    {
        if(!PictureOwner(session.Role)&&!FirstPicturePlan(session))return Results.StatusCode(403);
        try{
            if(ReusableAssets().SingleOrDefault(item=>item.Id==request.Id&&item.Hash==request.Hash) is { } imported)
                return Results.Json(new{picture=ManagedResourceLedger.ImportedPicture(imported),data=imported.Data,encoding="base64url"});
            return Results.Json((Resources(false)??throw new InvalidOperationException()).ReadPicture(request));
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {return Results.Conflict(new{error="Current verified managed picture unavailable"});}
    }
    object[] PresentationProjection(Session session,string id)
    {
        if(!FullRole(session.Role)||!session.Role.Read.Contains(id))return [];
        return presentation.Fields(id).Where(spec=>presentation.Added(spec.Target)&&CanReadField(session.Role,spec.Target)).Select(spec=>{
            var value=presentation.Value(spec.Target,journal);
            return (object)new {field=spec.Target.FieldId,value.Version,value.Value,type=spec.WireType,previousValue=spec.Target.FieldId==NativePresentation.ConceptLabels?presentation.PreviousConceptValue(id):null,iconLabel=spec.FunctionLabel||spec.ModPolicy||spec.Target.FieldId==NativePresentation.ConceptLabels||presentation.LanguageMetadata(spec.Target)?null:spec.Label,presentationLabel=spec.FunctionLabel||spec.SchemaField is not null?spec.Label:null,labelDefault=spec.DefaultLabel,
                canWrite=MayWrite(session,spec.Target),graph=(object?)null};
        }).ToArray();
    }
    void PublishPresentation(Proposal proposal,string id)
    {
        foreach(var recipient in Viewers(proposal).Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(id)))
            EmitProposal(recipient,proposal,new {kind="presentation-projected",id,fields=PresentationProjection(recipient,id),
                availability=presentation.AllFields(id).Where(spec=>CanReadField(recipient.Role,spec.Target)).Select(spec=>new{field=spec.Target.FieldId,canWrite=MayWrite(recipient,spec.Target),presentationLabel=spec.FunctionLabel||spec.SchemaField is not null?spec.Label:null,labelDefault=spec.DefaultLabel}).ToArray()});
    }
    void AddPresentationFields(Session session,string id,Dictionary<string,object> fields)
    {
        if(!FullRole(session.Role))return;
        foreach(var spec in presentation.Fields(id))
        {
            if(!CanReadField(session.Role,spec.Target))continue;
            var value=presentation.Value(spec.Target,journal);
            fields.Add(spec.Target.FieldId,new{captions=spec.Target.FieldId==NativePresentation.CueField?CaptionChoices(session.Role,id,false):null,display=spec.Target.FieldId==NativePresentation.Display?SentenceChoices(session.Role,id,false):null,value.Version,value.Value,type=spec.WireType,previousValue=spec.Target.FieldId==NativePresentation.ConceptLabels?presentation.PreviousConceptValue(id):null,iconLabel=spec.FunctionLabel||spec.ModPolicy||spec.Target.FieldId==NativePresentation.ConceptLabels||presentation.LanguageMetadata(spec.Target)?null:spec.Label,presentationLabel=spec.FunctionLabel||spec.SchemaField is not null?spec.Label:null,labelDefault=spec.DefaultLabel,
                canWrite=MayWrite(session,spec.Target),graph=(object?)null});
        }
    }
    bool CanReadField(Role role,RevisionTarget target)
    {
        if(Widgets?.IOLink(target)==true||Widgets?.IOType(target.ObjectId)!=null)
            return functions?.Archived(target.ObjectId)!=true&&role.AllowedWrites==null&&FullRole(role)&&role.Read.Contains(target.ObjectId);
        if(role.AllowedWrites!=null)return ScalarRead(role,target)||PeerEdit(role,target);
        if(GameDisplay(target))return WidgetOwner(role);
        if(ObjectCreationSpec.RemovalTarget(target))return FullRole(role);
        if(functions?.Archived(target.ObjectId)==true)return false;
        if(Widgets?.Removed(target.ObjectId)==true&&target.FieldId!=SemanticDeclarationCreation.Presence)return false;
        if(blueprints.Document(target) is { } local)return FullRole(role)&&local.Sites.All(site=>CanReceive(role,site.Source));
        if(target.FieldId==NativePresentation.ConceptLabels||presentation.LanguageMetadata(target)||Widgets?.Decoration(target.ObjectId)==WidgetLayouts.Embed)return WidgetOwner(role);
        if((Widgets?.ScopedTrack(target)==true||Widgets?.IsImage(target)==true||Widgets?.IsSprite(target.ObjectId)==true)&&!FullRole(role))return false;
        if(rigAssets?.Pair(target.ObjectId) is {} assetPair){
            if(assetPair.IsVariant(target)&&(homeApproval is null||!FullRole(role)||!CanReadRig(role,assetPair)||!CanReceive(role,assetPair.Rig!)))return false;
            if(assetPair.Parts==target&&!MeshOwner(role,assetPair))return false;
        }
        if(PrivateOwnerStructure.IsMarker(target))return FullRole(role)&&PrivateOwnerStructure.Read(target) is { } address&&role.Read.Contains(address.Parent)&&role.Read.Contains(address.Module);
        if(PrivateOwnerStructure.IsValue(target))return FullRole(role);
        if(blueprints.RootAffected(target) is {Length:>0} rootTargets)return FullRole(role)&&rootTargets.All(t=>CanReceive(role,t));
        if(blueprints.CapturedReturns.IsMarker(target))return FullRole(role)&&blueprints.CapturedReturns.Affected(target).All(t=>CanReceive(role,t));
        if(ObjectCreationSpec.CopyTarget(target)||presentation.Target(target)||TypedPackTransfer.IsTarget(target)||TypedDataCatalog.OwnedTreeAuthoring.Special(target))return FullRole(role);
        if(role.Scoped)return ScopedField(target);
        if(contracts?.IsSpecial(target)==true||catalog.ViewSettings.Target(target)||target.FieldId.StartsWith("view:create:",StringComparison.Ordinal))return FullRole(role);
        if(typedData?.Find(target) is not null||SchemaParentCatalog.IsValue(target)||targetBodies?.FindPresence(target) is not null||blueprints.TargetGraphs.Marker(target)||blueprints.TargetGraphs.Lifecycle(target)||functions?.ProviderMarker(target) is not null)return FullRole(role);
        if(SemanticDeclarationCreation.IsRelation(target))
            return FullRole(role)&&role.Read.Contains(SemanticDeclarationCreation.RelationDestination(target));
        var field=descriptors.GetValueOrDefault(target);
        // This prototype has three full roles and one restricted observer.
        // Never expose reference values/choice IDs to that restricted role.
        if(field?.ReferenceSchema is { } schema)return FullRole(role)&&role.Read.Contains(schema);
        return field?.EnumId is not { } enumId||role.Read.Contains(enumId);
    }
    bool CanReceive(Role role,RevisionTarget target)=>(semantic?.TypedTransfer?.Destination(target.ObjectId) is null||FullRole(role))&&role.Read.Contains(target.ObjectId)&&CanReadField(role,target)&&
        ((creation?.MarkerName(target) is null&&functions?.MarkerName(target) is null&&semantic?.Marker(target) is null&&kinds?.Marker(target) is null&&contracts?.Marker(target) is null)||FullRole(role));
    IEnumerable<Session> Viewers(RevisionTarget target)=>sessions.Values.Where(s=>CanReceive(s.Role,target));
    TargetBasis[] Affected(RevisionTarget target)
    {
        var ordinary=(functions?.PrivateSlots?.Affected(target)??[]).Concat(functions?.PrivateSlots?.Structure.Affected(target)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item))).Concat((typedData?.OwnedTrees?.Affected(target)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item)))).Concat((functions?.Affected(target)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0))
            .Concat((creation?.AffectedFields(target,journal)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,creation!.AffectedVersion(target,item,journal)))));
        if(creation?.MarkerName(target) is { } ownerKey&&creation.IsPresence(ownerKey))
            ordinary=ordinary.Concat(presentation.Fields(creation.Id(ownerKey)).Where(spec=>spec.Writable)
                .Select(spec=>new TargetBasis(spec.Target.ObjectId,spec.Target.FieldId,Version(spec.Target))));
        if(target.FieldId==SemanticDeclarationCreation.Presence&&semantic?.HasPresence(target.ObjectId)==true)
            ordinary=ordinary.Concat(journal.Targets(target.ObjectId).Where(SemanticDeclarationCreation.IsMetadata).Where(item=>item!=target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(TypedPackTransfer.IsTarget(target)||target.FieldId==SemanticDeclarationCreation.Presence&&semantic?.NativeMember(target.ObjectId)==true)
            ordinary=ordinary.Concat(journal.Targets(target.ObjectId).Where(item=>item!=target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(typedData?.IsGrouped(target)==true)
            ordinary=ordinary.Concat(typedData.Related(target).Append(target)
                .Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Get(item).Version)));
        if(schemaParents?.IsTarget(target)==true&&schemaParents.ValueTargets(target.ObjectId) is {Length:>0} optionalTargets)
            ordinary=ordinary.Concat(optionalTargets.Append(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        ordinary=ordinary.Concat(blueprints.CapturedReturns.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item))));
        ordinary=ordinary.Concat(blueprints.RootAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item))));
        ordinary=ordinary.Concat(blueprints.InnerAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item))));
        ordinary=ordinary.Concat(blueprints.TargetGraphs.Affected(target,journal).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        ordinary=ordinary.Concat((targetBodies?.Affected(target,journal)??[]).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        ordinary=ordinary.Concat(blueprints.ReorderAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)))
            .Concat(blueprints.PropertyAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        if(semantic is not null)ordinary=ordinary.Concat(semantic.TransferAffected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item))));
        if(contracts is not null)ordinary=ordinary.Concat(contracts.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,journal.Contains(item)?journal.Get(item).Version:0)));
        return ordinary.Concat(presentation.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item)))).Concat(catalog.ViewSettings.Affected(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,Version(item)))).Concat(reservations.Claims(target).Select(item=>new TargetBasis(item.ObjectId,item.FieldId,
            journal.Contains(item)?journal.Get(item).Version:0))).Distinct().ToArray();
    }
    // Only authorized session membership is relevant. No server-side
    // panel subscriptions or locally dirty targets exist.
    bool MayReceive(Role role,RevisionTarget target,TargetBasis[] affected)=>CanReceive(role,target)&&(affected.Length==0||FullRole(role));
    IEnumerable<Session> Viewers(RevisionTarget target,TargetBasis[] affected)=>sessions.Values.Where(s=>MayReceive(s.Role,target,affected));
    bool NegotiationOverlap(Role role,Proposal p)=>p.SaveGroup is { } group
        ? group.Concat(p.Basis).Any(item=>CanReceive(role,new(item.Id,item.Field))) : MayReceive(role,p.Target,p.Affected);
    IEnumerable<Session> Viewers(Proposal p)=>p.SaveGroup is { } group
        ? sessions.Values.Where(s=>FullRole(s.Role)?group.Concat(p.Basis).All(item=>GroupCanReceive(s.Role,group,new(item.Id,item.Field))):LimitedGroup(s.Role,group,p.Basis))
        : Viewers(p.Target,p.Affected);
    void EmitProposal(Session session,Proposal p,object payload)
    {
        if(session.Role.Scoped)
        {
            if(p.SaveGroup==null&&PeerEdit(session.Role,p.Target)){Enqueue(session,p.Target,payload);return;}
            if(p.SaveGroup is {} bundle)
            {
                if(!LimitedGroup(session.Role,bundle,p.Basis))return;
                string? kind=JsonSerializer.SerializeToElement(payload).GetProperty("kind").GetString();
                if(kind is "proposal" or "ready" or "cancelled")
                    Enqueue(session,p.Target,Metadata(p,kind,p.Awaiting.Contains(session.Id)));
                return;
            }
            if(!CanReadField(session.Role,p.Target)||p.Basis.Length!=0||p.Affected.Length!=0||
                !ScopedField(p.Target)&&!ProjectedValue(session.Role,p.Target))return;
            var item=JsonSerializer.SerializeToElement(payload);
            if(item.GetProperty("kind").GetString()=="committed")
            {
                var saved=journal.Get(p.Target);
                Enqueue(session,p.Target,new{kind="committed",proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,
                    version=saved.Version,value=saved.Value,canWrite=MayWrite(session,p.Target),participant=p.Author.Role.Name,revision=journal.Revision});
            }
            else Enqueue(session,p.Target,Metadata(p,item.GetProperty("kind").GetString()!,p.Awaiting.Contains(session.Id)));
            return;
        }
        Emit(session,p.Target,payload);
    }
    void Emit(Session session,RevisionTarget target,object payload)
    {
        if(session.Role.Scoped)
        {
            if(session.Role.Read.Contains(target.ObjectId)&&(session.Role.AllowedWrites==null||ScalarRead(session.Role,target)))Enqueue(session,target,new{kind="scope-refresh",id=target.ObjectId});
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

    // Before approval only the participating cell identities and versions travel.
    // Submit independently derives every touched body and checks this exact list.
    TargetBasis[] SubmissionBasis(RevisionTarget target,TargetBasis[]? requested)
    {
        var available=Basis(target);
        // Reserve the selected signature by target and version only.
        if(requested is [.., { } last]&&last.Id==target.ObjectId&&
            blueprints.Document(new(last.Id,last.Field)) is { } owner&&
            (blueprints.Find(target)!=null&&!journal.Contains(target)||owner.FirstCallPresence==target))
            return [..available,new(last.Id,last.Field,Version(owner.Target))];
        if(blueprints.Document(target) is null)return available;
        var keys=(requested??[]).Select(item=>item?.Field).ToHashSet(StringComparer.Ordinal);
        return available.Where(item=>keys.Contains(item.Field)).ToArray();
    }

    object Metadata(Proposal p,string kind,bool vote=false)
    {
        if(vote&&kind=="proposal"&&p.JointKeys!=null)
            return new{kind,proposal=p.Id,id=p.Target.ObjectId,field=p.Target.FieldId,version=p.Version,participant=p.Author.Role.Name,vote,jointKeys=p.JointKeys};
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
        ObservedBlueprint observed;JsonObject graph;long revision,graphRevision;
        try
        {
            lock(gate)
            {
                Expire();
                var role=Authenticate(context);
                if(role is null||!sessions.TryGetValue(context.Request.Headers[SessionHeader].ToString(),out var session)||session.Role!=role||membership("live",role.Name,session.Id)!=role.Name)
                    return Results.Unauthorized();
                session.LastSeen=Now();
                if(!FullRole(role)||!role.Read.Contains(input.Id))return Results.StatusCode(403);
                if(journal.IsUncertain||blueprints.FindScope(input.Id) is not {Observed:{ } source} scope)
                    return Results.Conflict(new{error="Current native Blueprint preview unavailable"});
                revision=journal.Revision;graphRevision=scope.Revision(journal);graph=scope.View(journal);
                var sources=new Dictionary<string,byte[]>(source.Sources,StringComparer.Ordinal);
                foreach(var item in sources.ToArray())
                {
                    var target=new RevisionTarget(scope.Id,"node:"+item.Key);
                    if(journal.Contains(target)&&journal.Get(target).Value.ValueKind==JsonValueKind.String)
                        sources[item.Key]=DirectNodeSave.ReplaceSource(item.Value,journal.Get(target).Value.GetString()!);
                }
                foreach(var record in scope.Insertion is {} sequence?sequence.Relocation.Copies.Concat(sequence.Relocation.Linked):[])
                    sources[record.Key]=record.Record(journal.Get(record.Target).Value.GetString()!);
                foreach(var slot in scope.Insertion?.Active(journal)??[])
                    foreach(var record in slot.Records)sources[record.Key]=record.Record(slot.RecordText(record,journal.Get));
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
            if(context.Request.Query["outputs"]=="1")
            {
                // Keep the ordinary preview access checks and the same confirmed
                // snapshot. Project only native diagnostics, never child bodies.
                var scopes=new List<object>();
                void Collect(JsonObject report,string path)
                {
                    var issues=new List<object>();
                    if(report["warnings"] is JsonArray warnings)
                        foreach(var warning in warnings.OfType<JsonObject>())
                        {
                            if(warning["code"]?.ToString()!="GRAPH_RETURN_UNASSIGNED")continue;
                            var end=warning["termination"]!;
                            foreach(var item in warning["missingOutputs"]!.AsArray())
                            {
                                var name=item!["name"]!.GetValue<string>();
                                // Older single-return profiles have only one witness.
                                var steps=warning["outputPaths"] is JsonObject paths?paths[name]:
                                    name=="return"?warning["exampleUnassignedPath"]:null;
                                issues.Add(new{name,type=item["type"],some=item["assignedOnSomePaths"],
                                    from=end["from"],port=end["port"],target=end["target"],steps});
                            }
                        }
                    var supported=report["terminations"] is JsonArray {Count:>0}&&report["outputs"] is JsonArray;
                    // Reachability belongs to this lowering, not the editor's pending routes.
                    var disconnected=path.Length==0&&context.Request.Query["sites"]=="1"?report["disconnected"]:null;
                    scopes.Add(new{path,supported,outputs=report["outputs"],issues,disconnected});
                    if(report["children"] is JsonObject children)
                        foreach(var child in children)Collect(child.Value!.AsObject(),path.Length==0?child.Key:path+"/"+child.Key);
                }
                Collect(lowered,"");
                var data=JsonSerializer.SerializeToUtf8Bytes(new{id=input.Id,revision,graphRevision,scopes});
                if(data.Length>1024*1024)return Results.Conflict(new{error="Output diagnostics too large"});
                return Results.Bytes(data,"application/json");
            }
            return Results.Json(new{revision,body,members,bodyHash=lowered["bodyHash"]!.GetValue<string>()});
        }
        catch(Exception error) when(error is InvalidOperationException or InvalidDataException or ArgumentException or BuildError or KeyNotFoundException)
        {return Results.Conflict(new{error="Native lowering cannot preview this confirmed graph: "+error.Message});}
    }
    // Explicit Finder search over the existing confirmed journal/object index.
    // No source IO, parser, compiler, window subscription or draft upload.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record FinderSearchRequest([property:JsonRequired]string Query,long? Revision=null,string? After=null,bool DescriptionsOnly=false);
    IResult FinderSearch(Session session,FinderSearchRequest request)
    {
        if(!integrated||request.Query is not {Length:>0 and <=128}||string.IsNullOrWhiteSpace(request.Query)||request.Query.Any(char.IsControl)||
            request.After is {Length:>512}||request.After is not null&&request.Revision is null)
            return Results.BadRequest(new{error="Bounded explicit confirmed Finder query required"});
        if(journal.IsUncertain||request.Revision is { } basis&&basis!=journal.Revision)
            return Results.Conflict(new{error="Confirmed search revision changed; search again",code="stale_revision"});
        string query=request.Query.Trim();
        var rows=new List<object>();string? continuation=null,last=null;
        foreach(string id in session.Role.Read.Order(StringComparer.Ordinal))
        {
            if(request.After is not null&&StringComparer.Ordinal.Compare(id,request.After)<=0||!CatalogContains(id)||semantic?.Retired(id)==true)continue;
            var matches=new List<object>();
            // Explicit project-document search. Keep code, values and the
            // unrestricted declaration JSON out of this projection.
            if(request.DescriptionsOnly)
            {
                var key=new RevisionTarget(id,SemanticDeclarationCreation.Description);
                if(session.Role.Scoped&&session.Role.AllowedWrites==null||!journal.Contains(key)||!CanReadField(session.Role,key))continue;
                var saved=journal.Get(key);
                if(saved.Value.ValueKind!=JsonValueKind.String||!saved.Value.GetString()!.Contains(query,StringComparison.OrdinalIgnoreCase))continue;
                if(rows.Count==96){continuation=last;break;}
                rows.Add(new{id});last=id;continue;
            }
            foreach(var target in journal.Targets(id).OrderBy(t=>t.FieldId,StringComparer.Ordinal))
            {
                if(!CanReadField(session.Role,target)||creation?.Available(target,journal)==false||
                    !descriptors.TryGetValue(target,out var field)||!journal.Contains(target))continue;
                // Only actual displayed declaration/body and scalar/data values;
                // no private capability, structural receipt or hidden index keys.
                if(field.Type is not ("int" or "long" or "float" or "double" or "string" or "bool" or "enum" or "reference" or AuthoredSourceTarget.Type or TypedDataCatalog.Type)||
                   target.FieldId.StartsWith('$')&& !target.FieldId.StartsWith("$data:",StringComparison.Ordinal)&&target.FieldId!="$definition")continue;
                var projected=journal.Get(target);
                if(session.Role.AllowedWrites!=null&&typedData!=null)projected=typedData.EffectiveProjection(target,field,journal,projected);
                var value=projected.Value;
                string text=value.ValueKind==JsonValueKind.String?value.GetString()??"":value.GetRawText();
                int at=text.IndexOf(query,StringComparison.OrdinalIgnoreCase);
                if(at<0)continue;
                int start=Math.Max(0,at-40),end=Math.Min(text.Length,at+query.Length+80);
                matches.Add(new{field=target.FieldId,version=projected.Version,snippet=(start>0?"…":"")+text[start..end]+(end<text.Length?"…":"")});
                if(matches.Count>=3)break;
            }
            // Confirmed schema/definition metadata already held by the
            // catalogue is searchable only where the ordinary role can read it.
            if(matches.Count==0&&!session.Role.Scoped&&catalog.ReadDefinition(id) is { } definition&&!objectFields.ContainsKey(id))
            {
                string text=definition.Value.ValueKind==JsonValueKind.String?definition.Value.GetString()??"":definition.Value.GetRawText();
                int at=text.IndexOf(query,StringComparison.OrdinalIgnoreCase);
                if(at>=0){int start=Math.Max(0,at-40),end=Math.Min(text.Length,at+query.Length+80);matches.Add(new{field="$definition",version=definition.Version,snippet=(start>0?"…":"")+text[start..end]+(end<text.Length?"…":"")});}
            }
            if(matches.Count==0)continue;
            if(rows.Count==96){continuation=last;break;}
            rows.Add(new{id,matches=matches.ToArray()});last=id;
        }
        return Results.Json(new{revision=journal.Revision,rows=rows.ToArray(),next=continuation});
    }
    IResult Read(Session session,ReadRequest input)
    {
        if(input.Id is null||!session.Role.Read.Contains(input.Id))return Results.StatusCode(403);
        if(input.MethodSearch!=null)
            return MethodSearch(session.Role,input.Id,input.MethodSearch,input.MethodOffset,input.MethodRevision,false,input.MethodField) is {} matches?
                Results.Json(matches):Results.StatusCode(403);
        if(session.Role.Scoped)
        {
            if(semantic?.TypedTransfer?.Destination(input.Id) is not null)return Results.StatusCode(403);
            if(session.Role.AllowedWrites!=null)return ReadComposite(session,input.Id);
            if(!objectFields.TryGetValue(input.Id,out var scoped))return Results.NotFound();
            var authorized=scoped.Where(field=>CanReadField(session.Role,new(input.Id,field.Name))&&journal.Contains(new(input.Id,field.Name)))
                .ToDictionary(field=>field.Name,field=>{var saved=journal.Get(new(input.Id,field.Name));return new{saved.Version,saved.Value,field.Type,canWrite=MayWrite(session,new(input.Id,field.Name))};});
            return Results.Json(new{id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation=Array.Empty<object>(),fields=authorized});
        }
        if(journal.IsUncertain)return Results.Conflict(new {error="Stored state uncertain"});
        if(semantic?.TypedTransfer is { } typed&&typed.Source(input.Id) is { } sourceId)
        {
            // This bounded transfer preserves original stable journal
            // handles internally. The actual destination ID is inspectable,
            // never an independent mutable copy of its confirmed values.
            // A positively verified direct scalar may edit that same handle.
            var projected=new Dictionary<string,object>
            {
                ["$definition"]=new {version=typed.Active!.Revision,value="// Captured native declaration (confirmed scalar fields are separately projected)\n"+typed.Definition(sourceId),type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null}
            };
            foreach(var field in objectFields.GetValueOrDefault(sourceId,[]))
                if(typed.Safe(new(sourceId,field.Name))&&journal.Contains(new(sourceId,field.Name)))
                {
                    var target=new RevisionTarget(sourceId,field.Name);
                    var value=journal.Get(target);
                    bool writable=MayWrite(session,target);
                    long ownershipRevision=typed.Active!.Revision;
                    if(field.EnumId is { } enumId)
                        projected[field.Name]=new {value.Version,value.Value,field.Type,ownershipRevision,canWrite=writable,enumId=typed.Destination(enumId)??enumId,members=nominal!.Find(enumId)!.Members,graph=(object?)null};
                    else if(typed.InternalReference(target)&&field.ReferenceSchema is { } referenceContract&&value.Value.TryGetProperty("$ref",out var reference)&&typed.Destination(reference.GetString()!) is { } destination)
                        projected[field.Name]=new {value.Version,value=JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",destination}}),field.Type,ownershipRevision,canWrite=writable,
                            referenceSchema=typed.Destination(referenceContract)??referenceContract,referenceKind=field.ReferenceKind,
                            choices=references!.Choices(target).Select(typed.Destination).OfType<string>().Where(session.Role.Read.Contains).ToArray(),graph=(object?)null};
                    else if(field.ReferenceSchema is null)
                        projected[field.Name]=new {value.Version,value.Value,field.Type,ownershipRevision,canWrite=writable,graph=(object?)null};
                }
            var declaration=typed.Declaration(sourceId);
            string? parent=declaration.Parent is { } nativeParent?typed.Destination(nativeParent)??nativeParent:null;
            var aliasNavigation=typed.References(sourceId).Where(session.Role.Read.Contains)
                .Select(id=>new SemanticProjectCatalog.Relation(id==parent?"extends":"use",id,Describe(session.Role,id).Kind)).ToArray();
            return Results.Json(new{id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation=aliasNavigation,fields=projected});
        }
        if(!CatalogContains(input.Id)||session.Role.Scoped&&semantic?.NativeMember(input.Id)==true&&semantic.Retired(input.Id))
            return Results.Conflict(new {error="Object removed",code="object_removed"});
        var navigation=catalog.Navigation(input.Id,session.Role.Read.Contains);
        if(catalog.ReadDefinition(input.Id) is { } definition&&!objectFields.ContainsKey(input.Id))
        {
            if(integrated && input.SchemaVersion==definition.Version && catalog.IsSchema(input.Id)&&semantic?.NativeMember(input.Id)!=true)
            {
                // Cached schema contract remains reusable. Independent
                // current presentation fields are not part of its version.
                var display=new Dictionary<string,object>();
                AddPresentationFields(session,input.Id,display);
                AddCapturedReturnFields(session,input.Id,display);
                return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,schemaVersion=definition.Version,fields=display});
            }
            var projected=new Dictionary<string,object>{
                ["$definition"]=new {definition.Version,definition.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null}};
            if(FullRole(session.Role)&&semantic?.NativeMember(input.Id)==true)
                projected.Add(SemanticDeclarationCreation.Presence,NativeGroupPresence(session,input.Id));
            AddProviderForm(session,input.Id,projected);
            AddTargetBodyProjections(input.Id,session.Role,projected);
            AddPresentationFields(session,input.Id,projected);
            AddCapturedReturnFields(session,input.Id,projected);
            if((blueprints.CapturedReturns.CurrentDefinition(input.Id)??blueprints.RootDefinition(input.Id)) is { } earlyHeader)
                projected["$definition"]=new {version=journal.Revision,value=JsonSerializer.SerializeToElement(earlyHeader),type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null};
            if(catalog.ReusableGraph(input.Id) is { } graph)
                projected["$graph"]=new {definition.Version,value=JsonSerializer.SerializeToElement("native"),type="string",canWrite=false,graph,graphRevision=definition.Version};
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields=projected});
        }
        var fields=objectFields[input.Id].Where(field=>CanReadField(session.Role,new(input.Id,field.Name))&&
            (functions?.ImportName(new(input.Id,field.Name)) is null||FullRole(session.Role))).ToDictionary(field=>field.Name, field=>
        {
            var target = new RevisionTarget(input.Id, field.Name);
            if(contracts?.IsAttachment(target)==true)
            {
                var savedAttachment=journal.Contains(target)?journal.Get(target):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                return (object)new {savedAttachment.Version,savedAttachment.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&contracts.CanAttach(target),
                    choices=contracts.Modules().Where(session.Role.Read.Contains).ToArray(),graph=(object?)null};
            }
            if(target.FieldId==FunctionCreation.ContractReorder&&functions?.IsUnbound(target.ObjectId)==true)
            {
                var reorder=functions.ReorderValue(target,journal);
                return (object)new{reorder.Version,reorder.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&blueprints.CanReorder(target),previousValue=blueprints.PreviousReorder(target.ObjectId),migrationBlocker=blueprints.ReorderBlocker(target),migrationSites=blueprints.MigrationSites(target.ObjectId),returnConsumers=blueprints.ReturnConsumers(target.ObjectId,journal),wrapperSites=blueprints.WrapperSites(target.ObjectId),graph=(object?)null};
            }
            if(functions?.IsContractEdit(target)==true)
            {
                var edit=functions.EditValue(target,journal);
                return (object)new{edit.Version,edit.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&functions.CanEvolve(target),graph=(object?)null};
            }
            if(catalog.ViewSettings.Target(target))
            {
                var value=catalog.ViewSettings.Value(target,journal);
                return (object)new {value.Version,value.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&catalog.ViewSettings.CanEdit(target),
                    viewTargets=target.FieldId==NativeViewSettings.TargetField,compositionModules=target.FieldId==NativeViewComposition.ModuleField?catalog.ViewSettings.CompositionModules(session.Role.Read.Contains):null,previousValue=target.FieldId==NativeViewComposition.Field?catalog.ViewSettings.PreviousComposition(target.ObjectId):null,graph=(object?)null};
            }
            if(field.Type==ObjectCreationSpec.Type&&creation is not null)
                return (object)new {journal.Get(target).Version,journal.Get(target).Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable,graph=(object?)null,managedPacks=creation.ManagedOwners(),
                    stateOwner=WidgetOwner(session.Role)&&functions?.CanDeclareState==true&&functions.GameWidgets==Widgets&&
                        functions.HasWidgetScope(journal,t=>McpTargetVisible(session.Role,t))?functions.NewStateSpec():null,
                    revision=journal.Revision};
            var saved=kinds?.IsMemberTarget(target)==true?kinds.Value(target.ObjectId,journal):contracts?.IsVirtual(target)==true?contracts.VirtualValue(target,journal):target.FieldId==ContractAuthoring.Fields&&contracts?.IsInfo(target.ObjectId)==true?contracts.InfoProjection(target.ObjectId,journal):journal.Get(target);
            if(RigAssetCatalog.IsType(field.Type)){
                var pair=rigAssets?.Pair(target.ObjectId)??rigAssets?.Primary;
                return (object)new{saved.Version,saved.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable,
                    multipleRigs=rigAssets?.Multiple==true,explicitPartId=pair?.ExplicitPartId==true,pictureAssets=PictureOwner(session.Role,pair),meshAssets=MeshOwner(session.Role,pair),rigPaired=pair?.Rig is not null,
                    variantSource=pair?.IsVariant(target)==true?pair.Rig!.ObjectId:null,
                    variantCreated=pair?.Generated(target)==true,
                    variantNamed=pair?.IsVariant(target)==true&&pair.NamedVariants,
                    variantRigVersion=pair?.IsVariant(target)==true?(long?)journal.Get(pair.Rig!).Version:null,
                    jointTracks=target==pair?.Rig&&pair!.TracksEnabled,
                    actionPlayback=target==pair?.Rig&&pair!.ActionPlayback,
                    jointNames=target==pair?.Rig&&pair!.JointNamesEnabled,
                    motionDuration=target==pair?.Rig&&pair!.PlaybackEndEnabled,
                    motionParts=target==pair?.Rig&&CanPreviewLayers(session.Role,pair)?pair!.Parts!.ObjectId:null,
                    motionDocument=target==pair?.Render&&CanReadRig(session.Role,pair)?pair?.Rig?.ObjectId:null,
                    skinPlacement=target==pair?.Parts&&pair!.SkinEnabled&&pair.SkinPlacement&&CanPreviewLayers(session.Role,pair),
                    skinEnabled=target==pair?.Parts&&pair!.SkinEnabled&&CanPreviewLayers(session.Role,pair),
                    partSource=target==pair?.Parts&&CanReadRig(session.Role,pair)?pair?.Rig?.ObjectId:null,
                    partDocument=target==pair?.Render&&pair?.Parts is {} partTarget&&CanReceive(session.Role,partTarget)?partTarget.ObjectId:null,
                    graph=(object?)null};
            }
            if(contracts?.IsEdit(target)==true)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&contracts.CanEdit(target)&&functions?.PrivateSlots?.BlocksContract(target)!=true,
                    choices=ProviderChoices(target,session.Role),graph=(object?)null};
            if(schemaParents?.IsTarget(target)==true)
                return (object)new {saved.Version,saved.Value,type="string",canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&schemaParents.CanEdit(input.Id),
                    folderChoices=schemaParents.Choices(input.Id,session.Role.Read.Contains),previousParent=schemaParents.Previous(input.Id),graph=(object?)null};
            if(typedData?.Find(target) is { } typed)
            {
                saved=typedData.Project(target,journal);
                var readableOrigin=typed.FallbackOrigin is {} origin&&session.Role.Read.Contains(origin)?origin:null;
                if(typed.RawRoot)return (object)new {saved.Version,saved.Value,revision=journal.Revision,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable,
                    isGroup=true,related=Related(target).Select(item=>item.FieldId).ToArray(),previousValue=typedData.Previous(target),graph=(object?)null};
                return (object)new {saved.Version,saved.Value,revision=journal.Revision,type=TypedDataCatalog.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable&&typedData.Available(target,journal.Get),
                    dataPath=typedData.DataPath(typed),dataSchemaOrigin=session.Role.Read.Contains(typed.Contract.Origin)?typed.Contract.Origin:null,dataField=typedData.PathCaption(target)??typed.Field,dataKind=typed.Contract.Kind,dataCardinality=typed.Contract.Cardinality,dataType=typed.Contract.Type,isDefault=typed.IsDefault,dataContract=typedData.Visual(typed),
                    isPath=typedData.IsPath(target),isGroup=typedData.IsGroup(target),referenceList=ListField(target),related=Related(target).Select(item=>item.FieldId).ToArray(),
                    datumOrigin=TypedDataCatalog.Local(saved.Value)?target.ObjectId:readableOrigin,fallbackOrigin=readableOrigin,
                    canInherit=typed.CanInherit,fallback=typed.Fallback,previousValue=typedData.Previous(target),graph=(object?)null};
            }
            if(typedData is not null)saved=typedData.EffectiveProjection(target,field,journal,saved);
            var related = Related(target);
            if(field.Type=="reference"&&functions?.WidgetSchemas.ContainsKey(input.Id)==true)
            {
                var destination=saved.Value.GetProperty("$ref").GetString()!;
                var edit=target.FieldId=="Action"&&WidgetOwner(session.Role);
                if(target.FieldId=="Panel"&&Widgets?.NestedOnly==true&&WidgetOwner(session.Role)&&MayWrite(session,target))
                    return (object)new {saved.Version,saved.Value,field.Type,canWrite=true,
                        choices=GameParents(input.Id,session.Role),referenceSchema=WidgetLayouts.Panel,graph=(object?)null};
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=edit,
                    choices=edit?functions.WidgetActions(input.Id).Where(session.Role.Read.Contains).ToArray():new[]{destination},
                    referenceSchema=target.FieldId=="Panel"?WidgetLayouts.Panel:functions.Navigation(saved.Value)!=null?"화면 이동":functions.RequiresBinding(input.Id)?saved.Value.GetProperty("signature").GetString():"("+functions.ValueType(input.Id)+") -> "+functions.ValueType(input.Id),graph=(object?)null};
            }
            if(field.ReferenceSchema is { } referenceSchema)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable,
                    referenceSchema,referenceKind=field.ReferenceKind,choices=references!.Choices(target)
                        .Concat(referenceSchema==WidgetLayouts.Panel&&field.Writable&&Widgets!=null?Widgets.ParentChoices(target):[])
                        .Concat(saved.Value.TryGetProperty("$ref",out var confirmed)?[confirmed.GetString()!]:[])
                        .Where(id=>session.Role.Read.Contains(id)&&creation?.Lifetime?.Active(id)!=false).Distinct(StringComparer.Ordinal).ToArray(),graph=(object?)null};
            if(field.EnumId is { } enumId)
                return (object)new {saved.Version,saved.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable,
                    enumId,members=nominal!.Find(enumId)!.Members,graph=(object?)null};
            if(blueprints.TargetGraphs.Lifecycle(target))return (object)new{saved.Version,saved.Value,field.Type,canWrite=session.Role.Write,graph=(object?)null};
            if (related.Length == 0)
            {
                bool canWrite=(functions?.GameWidgets==null||target!=functions.EntryBody)&&(functions?.GameObject(target.ObjectId)!=true||MenuOwner(session.Role))&&(Widgets?.OwnerOnlyReference(target)!=true||WidgetOwner(session.Role))&&Widgets?.CanEdit(target,FullRole(session.Role))!=false&&(Widgets?.IsResource(target)!=true||WidgetOwner(session.Role))&&(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable&&functions?.PrivateSlots?.IsActive(target.ObjectId)!=false&&targetBodies?.CanWrite(target,journal)!=false&&(blueprints.Insertion(target)?.Relocation.IsCopy(target)!=true||blueprints.Available(target,journal));
                if(kinds?.IsMemberTarget(target)==true)
                    return (object)new {saved.Version,saved.Value,field.Type,canWrite,allowKindAdd=kinds.CanExtend(input.Id),previousValue=canWrite?kinds.Previous(input.Id):null,graph=(object?)null};
                if(canWrite&&AuthoredList(target)!=null)
                    return (object)new {saved.Version,saved.Value,field.Type,canWrite,previousValue=PriorAuthoredList(session.Role,target),graph=(object?)null};
                if(FullRole(session.Role)&&mixedSave.BodyOwner(target) is { } owned&&session.Role.Read.Contains(owned))
                    return (object)new {saved.Version,saved.Value,field.Type,canWrite,bodyGroupOwner=owned,valueProvider=target.FieldId=="$graph"&&WidgetOwner(session.Role)&&Widgets!.ValueCalls.Values.Any(c=>c.Provider==input.Id&&VisibleReference(session.Role,c.Function)),propertyReceivers=ReceiverOrigins(session.Role,input.Id,target),graph=Graph(target,saved.Value),graphRevision=GraphRevision(target)};
                return (object)new {saved.Version,saved.Value,field.Type,canWrite,valueProvider=target.FieldId=="$graph"&&WidgetOwner(session.Role)&&Widgets!.ValueCalls.Values.Any(c=>c.Provider==input.Id&&VisibleReference(session.Role,c.Function)),propertyReceivers=ReceiverOrigins(session.Role,input.Id,target),graph=Graph(target,saved.Value),graphRevision=GraphRevision(target)};
            }
            return new {saved.Version,saved.Value,field.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic?.TypedTransfer?.Destination(input.Id) is null&&field.Writable&&functions?.PrivateSlots?.IsActive(input.Id)!=false,
                valueProvider=target.FieldId=="$graph"&&WidgetOwner(session.Role)&&Widgets!.ValueCalls.Values.Any(c=>c.Provider==input.Id&&VisibleReference(session.Role,c.Function)),propertyReceivers=ReceiverOrigins(session.Role,input.Id,target),graph=Graph(target,saved.Value),graphRevision=GraphRevision(target), related=related.Select(item => item.FieldId).ToArray()};
        },StringComparer.Ordinal);
        AddPresentationFields(session,input.Id,fields);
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
            foreach(var route in routeEditor.Routes)fields.Add(route.Target.FieldId,RouteField(routeEditor,route,(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))));
            foreach(var edit in routeEditor.Enums.Where(edit=>!(edit.RootAsync||edit.RootPublic)||CanReadField(session.Role,edit.Target)))fields.Add(edit.Target.FieldId,EnumField(routeEditor,edit,(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))));
            foreach(var target in routeEditor.InnerSourceFields().Where(target=>CanReadField(session.Role,target)))
                fields[target.FieldId]=InnerSourceField(routeEditor,target,session.Role.Write);
        }
        if(catalog.ViewSettings.Target(new(input.Id,NativeViewSettings.Field))&&catalog.ReadDefinition(input.Id) is { } nativeView)
            fields.Add("$definition",new {nativeView.Version,value=nativeView.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
        if(semantic?.HasRelationPanel(input.Id)==true&&FullRole(session.Role))
            foreach(var target in journal.Targets(input.Id).Where(target=>SemanticDeclarationCreation.IsRelation(target)&&!fields.ContainsKey(target.FieldId)&&CanReadField(session.Role,target)))
            {
                var saved=journal.Get(target);
                fields.Add(target.FieldId,new {saved.Version,saved.Value,type="bool",canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic.CanEditRelation(target),graph=(object?)null});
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
                fields.Add(presenceTarget.FieldId,new {saved.Version,saved.Value,type="bool",canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&semantic.CanRetirePotential(input.Id),graph=(object?)null});
            }
            var parentTarget=new RevisionTarget(input.Id,SemanticDeclarationCreation.Parent);
            if(fields.ContainsKey(parentTarget.FieldId)||semantic.CanEditParent(input.Id)||semantic.Retired(input.Id)||journal.Contains(parentTarget))
            {
                var parent=journal.Contains(parentTarget)?journal.Get(parentTarget):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                fields[parentTarget.FieldId]=new {parent.Version,parent.Value,type="string",canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))&&(semantic.CanEditParent(input.Id)||semantic.Retired(input.Id)),
                    folderChoices=semantic.ParentChoices(input.Id,session.Role.Read.Contains),previousParent=semantic.PreviousParent(input.Id),graph=(object?)null};
            }
            var folderTarget=new RevisionTarget(input.Id,SemanticDeclarationCreation.Folder);
            if(fields.ContainsKey(SemanticDeclarationCreation.Folder)||(semantic.CanEditFolder(input.Id)||semantic.Retired(input.Id))&&!descriptors.ContainsKey(folderTarget))
            {
                var folder=journal.Contains(folderTarget)?journal.Get(folderTarget):new RevisionValue(0,JsonSerializer.SerializeToElement(""));
                fields[SemanticDeclarationCreation.Folder]=new {folder.Version,folder.Value,type="string",canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),
                    folderChoices=semantic.FolderChoices(input.Id,session.Role.Read.Contains),graph=(object?)null};
            }
        }
        AddTargetBodyProjections(input.Id,session.Role,fields);
        if(contracts?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(ContractAuthoring.Form,new {version=0,value=(object?)null,type=ContractAuthoring.FormType,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null,managedPacks=contracts.ManagedOwners()});
        if(kinds?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(KindAuthoring.Form,new {version=0,value=(object?)null,type=KindAuthoring.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null,managedPacks=kinds.ManagedOwners()});
        if(kinds?.Known(input.Id)==true&&catalog.ReadDefinition(input.Id) is { } kindDefinition)
            fields.Add("$definition",new {kindDefinition.Version,kindDefinition.Value,type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null});
        if(catalog.ViewSettings.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(NativeViewSettings.Form,new {version=0,value=(object?)null,type=NativeViewSettings.CreateType,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null,
                firstView=BlankPanel(session.Role)??(WidgetOwner(session.Role)&&Widgets==functions?.GameWidgets?
                    functions?.NextScreen(journal,t=>McpTargetVisible(session.Role,t)):null),entryVersion=functions==null?0:Version(functions.EntryBody),revision=journal.Revision,viewTargets=true,templateChoices=catalog.ViewSettings.Templates(session.Role.Read.Contains),
                templateDetails=catalog.ViewSettings.Templates(session.Role.Read.Contains).Select(catalog.ViewSettings.Menu).OfType<NativeViewSettings.MenuTemplate>().ToArray(),
                compositionModules=catalog.ViewSettings.CompositionModules(session.Role.Read.Contains)});
        if(semantic?.Anchor==input.Id&&FullRole(session.Role))
            fields.Add(SemanticDeclarationCreation.Form,new {version=0,value=(object?)null,type=SemanticDeclarationCreation.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null,
                parentChoices=semantic.VariationChoices(session.Role.Read.Contains),managedPacks=semantic.ManagedDestinations(),transferChoices=semantic.TransferChoices(session.Role.Read.Contains)});
        if(functions is not null&&input.Id==functions.Anchor&&FullRole(session.Role))
            fields.Add(FunctionCreation.Form,new {version=0,value=(object?)null,type=FunctionCreation.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null,allowBlueprint=functions.SupportsBlueprint,allowModuleProvider=functions.SupportsScopedProvider,managedPacks=functions.ManagedOwners()});
        if(FullRole(session.Role)&&typedData?.OwnedTrees is { } ownedTrees&&ownedTrees.HasOwner(input.Id))
            fields[TypedDataCatalog.OwnedTreeAuthoring.Form]=new{version=0,value="",type=TypedDataCatalog.OwnedTreeAuthoring.FormType,canWrite=session.Role.Write&&ownedTrees.CanStructure(input.Id),roots=ownedTrees.Views(input.Id,journal),graph=(object?)null};
        if(FullRole(session.Role)&&functions?.PrivateSlots?.Structure is { } structure&&structure.IsFormOwner(input.Id))
        {
            var record=structure.Record(input.Id);
            fields[PrivateOwnerStructure.Form]=new{version=0,value="",type=PrivateOwnerStructure.Type,canWrite=session.Role.Write,
                parents=structure.Parents(input.Id).Where(session.Role.Read.Contains).ToArray(),
                modules=structure.Modules(input.Id).Where(session.Role.Read.Contains).ToArray(),
                history=record is not null&&session.Role.Read.Contains(record.Address.Parent)&&session.Role.Read.Contains(record.Address.Module)?
                    new{marker=record.Marker.FieldId,version=record.Version,active=record.Active}:null};
        }
        AddProviderForm(session,input.Id,fields);
        foreach(var group in blueprints.DocumentGroups(input.Id).Where(g=>CanReadField(session.Role,g.Target)))
        {
            var saved=blueprints.DocumentValue(group,journal);
            fields.Add(group.Target.FieldId,new {saved.Version,saved.Value,type=BlueprintScopeIndex.DocumentType,
                canWrite=MayWrite(session,group.Target),previousValue=PreviousDocument(group),firstCallPresence=group.FirstCallPresence?.FieldId,signature=group.Signature,
                sites=group.Sites.Select(site=>new{site.Node,site.Label}).ToArray(),related=Related(group.Target).Select(item=>item.FieldId).ToArray()});
        }
        foreach(var slot in blueprints.Slots(input.Id,journal))
            {
                var saved=journal.Contains(slot.Target)?journal.Get(slot.Target):new RevisionValue(0,JsonSerializer.SerializeToElement<object?>(null));
                fields.Add(slot.Target.FieldId,new {saved.Version,saved.Value,type=BlueprintInsertion.Type,callKey=slot.Key,
                    canRelink=blueprints.Insertion(slot.Target)!.CanRelink(slot,saved.Value),
                    previousValue=blueprints.Insertion(slot.Target)!.PreviousFeature(slot.Target) is { } priorFeature && (slot.Local!=null||session.Role.Read.Contains(priorFeature))?priorFeature:null,
                    canWrite=MayWrite(session,slot.Target),graph=(object?)null,allowCompound=slot.AllowsCompound,callInput=slot.Parent.Length==0,
                    slotOutputs=ScriptOutputs(slot),
                    guards=blueprints.Insertion(slot.Target)!.SlotGuards(slot).Select(item=>item.FieldId).ToArray(),
                    related=Related(slot.Target).Select(item=>item.FieldId).ToArray()});
            }
        if(blueprints.SerialGroup(input.Id) is { } serialGroup)
        {
            var saved=blueprints.GroupValue(serialGroup,journal);
            fields.Add(serialGroup.FieldId,new {saved.Version,saved.Value,type=OverlayCompound.Type,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),
                graph=(object?)null,related=Related(serialGroup).Select(item=>item.FieldId).ToArray()});
        }
        foreach(var cell in blueprints.VisibleCells(input.Id,journal))
            {
                var saved=blueprints.Presence(cell,journal);
                fields.Add(cell.Presence.FieldId,new {saved.Version,saved.Value,type=cell.IsCompound?OverlayCompound.Type:BlueprintInsertion.PresenceType,
                    canWrite=MayWrite(session,cell.Presence),graph=(object?)null,related=Related(cell.Presence).Select(item=>item.FieldId).ToArray()});
            }
        foreach (var target in journal.Targets(input.Id).Where(dynamicSchemas.IsDynamic))
        {
            var saved = journal.Get(target);
            var addition = SchemaAddTarget.Read(saved.Value);
            fields.Add(target.FieldId, new { saved.Version, addition.Value, addition.Type, canWrite = (session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)), graph = (object?)null });
        }
        AddCapturedReturnFields(session,input.Id,fields);
        if((blueprints.CapturedReturns.CurrentDefinition(input.Id)??blueprints.RootDefinition(input.Id)) is { } currentHeader)
            fields["$definition"]=new {version=journal.Revision,value=JsonSerializer.SerializeToElement(currentHeader),type=AuthoredSourceTarget.Type,canWrite=false,graph=(object?)null};
        if(semantic?.IsKnown(input.Id)==true)
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,optionalSchemaVersion,optionalSchema=optionalSchemaId,
                relationChoices=semantic.RelationChoices(input.Id,session.Role.Read.Contains),
                relationUses=FullRole(session.Role)?semantic.DataUses(input.Id,id=>ReferenceVisible(session.Role,id)):[]});
        if(!integrated && creation is {Pair:true} && input.Id==creation.Anchor && FullRole(session.Role))
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schemas=creation.Schemas(journal).ToArray()});
        string? schema=creation?.SchemaForObject(journal,input.Id);
        var insertion=blueprints.FindScope(input.Id)?.Insertion;
        if(insertion is not null)
        {
            foreach(var binding in insertion.Bindings())
                fields.Add(binding.Target.FieldId,BindingField(insertion,binding,(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)&&functions?.PrivateSlots?.IsActive(input.Id)!=false)));
            if(insertion.SupportsRelocation&&blueprints.IsRelocation(insertion.Relocation.Target))fields.Add(BlueprintRelocation.Field,RelocationField(insertion,(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)&&functions?.PrivateSlots?.IsActive(input.Id)!=false)));
            if(insertion.SupportsLocalCreation)
            {
                fields.Add(BlueprintInsertion.LocalForm,new {version=0,value="",type=BlueprintInsertion.LocalCreateType,canWrite=(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id)),graph=(object?)null});
                foreach(var presence in insertion.LocalMetadata())
                    fields.Add(presence.FieldId,LocalMetadataField(insertion,presence,(session.Role.Write&&blueprints.TargetGraphs.ActiveScope(input.Id))));
            }
        }
        // Fetch the actual contracts lazily when the owner opens the picker.
        var methodScope=MethodScope(session.Role,input.Id,false,true);
        bool receiverEditor=MenuOwner(session.Role)&&typedData?.DirectSchema(input.Id)!=null&&
            ActiveEntry(session.Role,input.Id)&&functions!=null&&CanDeclareReference(session.Role);
        if(semantic?.HasRelationPanel(input.Id)==true&&FullRole(session.Role))
        {
            var relationChoices=semantic.RelationChoices(input.Id,session.Role.Read.Contains);
            return Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schema,receiverEditor,methodScope,relationChoices,optionalSchemaVersion,optionalSchema=optionalSchemaId});
        }
        return schema is null ? Results.Json(new {id=input.Id,sharedFlow=SharedFlow(session.Role,input.Id),receiverEditor,methodScope,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,optionalSchemaVersion,optionalSchema=optionalSchemaId,
            callCatalog=blueprints.CallChoices(insertion,id=>CallVisible(input.Id,id)),
            fieldCatalog=insertion?.FieldChoices(id=>FieldVisible(input.Id,id))??[],
            kindCatalog=insertion?.KindChoices(id=>CallVisible(input.Id,id))??[],
            callInputs=insertion?.CallerInputs()??[],localOutputs=insertion?.LocalOutputs(journal),localChoices=insertion?.LocalChoices(journal)??[]}) : Results.Json(new {id=input.Id,eventCursor=session.Cursor,entry=Describe(session.Role,input.Id),navigation,fields,schema,receiverEditor,methodScope,optionalSchemaVersion,optionalSchema=optionalSchemaId});
    }
    // Explicit read-only map projection from the admitted catalog and
    // confirmed journal. No file observation, source evaluation or editor
    // panel registration. Reverse links are computed from the same edges.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ManagedFieldRequest([property: JsonRequired] string Id,long? SchemaVersion=null,bool Rename=false,
        string? ArchiveMode=null,string? Field=null);
    IResult ManagedFieldScope(Session session,ManagedFieldRequest request)
    {
        var role=session.Role;
        if(!integrated||!FullRole(role)||!role.Write||journal.IsUncertain||creation is not {Pair:true}||
            request.Id is not {Length:>0} id||request.SchemaVersion is not long version||
            !role.Read.Contains(creation.Anchor)||!blueprints.TargetGraphs.ActiveScope(creation.Anchor)||
            !role.Read.Contains(id)||Describe(role,id) is not {Kind:"schema",Ownership:"managed-pack"} schema)
            return Results.StatusCode(403);
        if(request.ArchiveMode is not (null or "remove" or "restore")||
            request.ArchiveMode is not null&&request.Rename||request.ArchiveMode is null&&request.Field is not null)
            return Results.BadRequest();
        if(creation.ManagedFieldConsumers(id,version,journal,request.Rename||request.ArchiveMode!=null) is not { } members||
            members.Any(member=>!role.Read.Contains(member)||creation.SchemaForObject(journal,member)!=id||
                Describe(role,member) is not {Kind:"object",Ownership:"managed-pack",Inherited:false} entry||
                entry.Owner!=schema.Owner||entry.Schema!=id))
            return Results.Conflict(new{error="Cannot verify the complete schema scope",code="schema_scope_unavailable"});
        if(request.ArchiveMode is { } mode&&request.Field is { } field)
        {
            if(creation.ManagedFieldRecovery(id,mode,field,members,journal) is not { } preview)
                return Results.Conflict(new{error="Cannot prove field recovery",code="schema_scope_unavailable"});
            if(!MayWrite(session,preview.Target)||members.Any(member=>!CanReceive(role,new(member,field))))
                return Results.StatusCode(403);
            return Results.Json(new{id,version,creation.Anchor,members,mode,field,preview.Type,preview.Values,
                archiveBasis=Affected(preview.Target)});
        }
        return Results.Json(new{id,version,creation.Anchor,members,
            reverse=request.Rename?creation.ManagedRenameBack(id,journal):null});
    }
    internal sealed record LayoutHierarchyRequest(string[] Panels,bool DefinitionsOnly=false,string? CheckDefinition=null,bool SpritesOnly=false,string? Sound=null);
    string DefinitionProtection(string id)=>presentation.WordUses(id).Any()?
                "문장의 단어로 사용 중입니다. 문장 연결을 먼저 변경하세요.":presentation.DisplaysOf(id).Any()?"화면 문장으로 사용 중입니다.":presentation.ConsumersOf(id).Any(owner=>semantic?.Retired(owner)!=true)?
                "개념의 표시 이름 또는 설명에 사용 중인 정의입니다. 연결을 먼저 변경하세요.":Widgets!.Referenced(id,journal)?
                "자막 또는 화자에서 사용 중인 정의입니다. 연결을 먼저 변경하세요.":
                "고정 언어 계약의 외부 참조를 확인할 수 없어 삭제할 수 없습니다.";
    IResult LayoutHierarchy(Session session,LayoutHierarchyRequest request)
    {
        if(!integrated||!FullRole(session.Role))return Results.StatusCode(403);
        if(journal.IsUncertain||request.Panels is not {Length:<=64}||
            request.Panels.Distinct(StringComparer.Ordinal).Count()!=request.Panels.Length)
            return Results.BadRequest(new{error="Bounded current layout selection required"});
        string? Schema(string id)=>functions?.WidgetSchemas.GetValueOrDefault(id)??creation?.SchemaForObject(journal,id)??catalog.DirectSchema(id,session.Role.Read.Contains);
        bool Visible(string id)=>session.Role.Read.Contains(id)&&CatalogContains(id)&&semantic?.Retired(id)!=true&&creation?.Lifetime?.Active(id)!=false;
        object[] LanguageChoices()=>Widgets!.LanguageEntries.Where(item=>Visible(item.Id)&&WidgetLayouts.LanguageFields(item.Kind,Widgets.Named)
            .All(name=>CanReadField(session.Role,new(item.Id,name)))).Select(item=>new{id=item.Id,kind=item.Kind,name=Widgets.Title(item.Id),
                nounOrder=presentation.NounOrder(item.Id),
                targetId=WidgetOwner(session.Role)&&item.Kind=="Noun"&&presentation.LinkOf(item.Id) is {Length:>0} link&&CanName(session.Role,link)?link:null})
            .OrderBy(item=>item.id,StringComparer.Ordinal).ToArray();
        string[] SpriteChoices()=>Widgets!.Sprites.Where(id=>Visible(id)&&Widgets.SpriteKeys(id).All(name=>CanReadField(session.Role,new(id,name))))
            .Order(StringComparer.Ordinal).ToArray();
        if(request.SpritesOnly){
            if(!WidgetOwner(session.Role)||request.DefinitionsOnly||request.CheckDefinition!=null||request.Panels.Length!=0||
                (!Widgets!.Sprites.Any()&&creation?.FixedView(WidgetLayouts.Sprite,journal)==null))return Results.StatusCode(403);
            return Results.Json(new{revision=journal.Revision,sprites=SpriteChoices(),pictureOwner=true,pictures=Resources(false)?.Pictures()??[]});
        }
        if(request.DefinitionsOnly){
            if(!WidgetOwner(session.Role)||!Widgets!.Named||request.Panels.Length!=0)return Results.StatusCode(403);
            if(request.CheckDefinition is { } id){
                if(!Visible(id)||!Widgets.ContainsLanguage(id)||Widgets.Title(id)==null)return Results.StatusCode(403);
                return Results.Json(new{reason=DefinitionProtection(id)});
            }
            return Results.Json(new{revision=journal.Revision,language=LanguageChoices()});
        }
        if(request.Panels.Any(id=>id is null||!Visible(id)||!(Schema(id)==TypedDataCatalog.LayoutPanel||Schema(id)==WidgetLayouts.Panel&&Widgets?.Includes(id)==true)))
            return Results.StatusCode(403);
        var selected=request.Panels.ToHashSet(StringComparer.Ordinal);
        var links=new List<object>();
        var newParents=new Dictionary<string,string[]>(StringComparer.Ordinal);
        foreach(var id in session.Role.Read.Where(id=>Visible(id)&&(Schema(id)==TypedDataCatalog.LayoutControl||Schema(id)==WidgetLayouts.Button&&Widgets?.Includes(id)==true)))
        {
            var target=new RevisionTarget(id,"Panel");
            if(!journal.Contains(target)||!descriptors.TryGetValue(target,out var field)||!CanReadField(session.Role,target))continue;
            var saved=journal.Get(target);
            var value=TypedDataCatalog.IsFixedType(field.Type)?TypedDataCatalog.NativeText(saved.Value):
                typedData?.EffectiveProjection(target,field,journal,saved).Value??saved.Value;
            if(value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("$ref",out var reference)&&reference.GetString() is { } parent&&selected.Contains(parent))
                links.Add(new{panel=parent,control=id});
            if(Widgets?.NestedOnly==true&&WidgetOwner(session.Role)&&MayWrite(session,target))
                newParents[id]=GameParents(id,session.Role);
            else if(Widgets!=null&&field is {Writable:true,ReferenceSchema:WidgetLayouts.Panel})
                newParents[id]=Widgets.ParentChoices(target).Where(Visible).Order(StringComparer.Ordinal).ToArray();
            if(links.Count>64)return Results.Json(new{error="Selected layout hierarchy exceeds local view budget"},statusCode:413);
        }
        bool profile=selected.Any(id=>Widgets?.Includes(id)==true)||selected.Count==0&&Widgets?.IOEnabled==true;
        if(profile&&selected.Any(id=>!Widgets!.Includes(id)))return Results.BadRequest(new{error="Select a single layout profile"});
        if(profile){
            // TextLayout uses the same immutable panel keys as nested CanvasLayout.
            var lookup=selected.Where(id=>CanReadField(session.Role,new(id,"Id")))
                .ToDictionary(id=>journal.Get(new(id,"Id")).Value.GetInt32());
            foreach(string id in session.Role.Read.Where(id=>Widgets!.Decoration(id)!=null&&Visible(id))){
                if(Widgets!.Decoration(id)==WidgetLayouts.Embed&&!WidgetOwner(session.Role))continue;
                if(!WidgetLayouts.DecorationFields(Widgets!.Decoration(id)!,Widgets.SizeToContent,Widgets.Responsive.Contains(id),Widgets.Fitted.Contains(id)).All(name=>CanReadField(session.Role,new(id,name))))continue;
                if(lookup.TryGetValue(journal.Get(new(id,"ParentId")).Value.GetInt32(),out var parent))
                    links.Add(new{panel=parent,control=id});
            }
        }
        bool choose=profile&&WidgetOwner(session.Role)&&selected.All(Visible);
        // Canonical SourceUI remains the qualified CanvasLayout reference.
        // Authorize confirmed roots only. A draft reparent cannot grant access.
        string[] uiDocuments=choose?selected.Where(id=>Schema(id)==WidgetLayouts.Panel&&
            new[]{"Name","Width","Height","Id","ParentId"}.All(key=>journal.Contains(new(id,key))&&CanReadField(session.Role,new(id,key)))&&
            journal.Get(new(id,"ParentId")).Value.GetInt32()==0&&
            (!Widgets!.DocumentRoots.Contains(id)||CanReadField(session.Role,new(id,"DocumentTitle"))))
            .Order(StringComparer.Ordinal).ToArray():[];
        return Results.Json(new{revision=journal.Revision,links,uiDocuments,newParents,
            gameCalls=choose&&functions!=null&&selected.Any(functions.IsGameRoot)?
                functions.BindingSpec(journal,t=>McpTargetVisible(session.Role,t),true,owner:true,siteVisible:t=>FlowVisible(session.Role,t),writable:t=>MayWrite(session,t)):null,
            buttonActions=choose&&creation?.FixedView(WidgetLayouts.Button,journal)!=null?
                Widgets!.ButtonActions.Where(Visible).Order(StringComparer.Ordinal).ToArray():[],
            buttonParents=choose?Widgets!.ButtonParents.Where(Visible).Order(StringComparer.Ordinal).ToArray():[],
            documentAuthoring=choose&&Widgets!.NestedOnly==false&&creation?.FixedView(WidgetLayouts.Panel,journal)!=null,
            containerAuthoring=choose&&creation?.FixedView(WidgetLayouts.Panel,journal)!=null,
            embedAuthoring=choose&&(!Widgets!.NestedOnly||functions?.ReferenceSurface==true)&&creation?.FixedView(WidgetLayouts.Embed,journal)!=null,
            firstDecorationId=Widgets?.FirstDecorationId??1,
            imageAuthoring=choose&&creation?.FixedView(WidgetLayouts.Image,journal)!=null,
            textAuthoring=choose&&(!Widgets!.NestedOnly||functions?.TextSurface==true)&&creation?.FixedView(WidgetLayouts.Text,journal)!=null,
            sprites=choose?SpriteChoices():[],
            language=choose?LanguageChoices():[],
            spoken=choose&&Widgets!.Spoken?CaptionContract(session.Role,request.Sound,true):null,
            screens=profile?Widgets!.Screens.Where(Visible).Order(StringComparer.Ordinal).ToArray():[],
            bindings=profile?Widgets!.Bindings.Where(Visible).Order(StringComparer.Ordinal).ToArray():[],
            io=profile?Widgets!.IOChoices(journal,k=>Visible(k.ObjectId)&&CanReadField(session.Role,k),inputs:choose):[],
            clipEffects=choose&&Widgets!.ClipEffects,waves=choose&&Widgets!.SoundSlots.Any()?Resources(false)?.Waves()??[]:[],
            pictureOwner=choose,pictures=choose?Resources(false)?.Pictures()??[]:[],panels=typedData?.LayoutChoices("Panel",Visible)??[],actions=typedData?.LayoutChoices("Action",Visible)??[]});
    }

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
        var visible=rows.Where(row=>row.Changes.All(change=>change.Target==projectConfig?.ResolutionTarget?!session.Role.Participant&&session.Role==roles[Tokens["writerA"]]:(projectConfig?.IsTarget(change.Target)==true||projectConfig?.IsImport(change.Target)==true||projectConfig?.IsReusable(change.Target)==true||projectConfig?.IsManaged(change.Target)==true)||session.Role.Read.Contains(change.Target.ObjectId)&&CanReadField(session.Role,change.Target)));
        var entries=visible.Select(row=>new {
            row.Revision,row.Author,
            ownPins=row.Author==session.Role.Name&&MenuOwner(session.Role)&&row.WorkerOrigin is null or {Helper:"local-mcp"}&&
                PinGroup(row.Changes.Select(c=>new TargetBasis(c.Target.ObjectId,c.Target.FieldId,c.After.Version)).ToArray()),
            ownLanguage=row.WorkerOrigin==null&&row.Author==session.Role.Name&&WidgetOwner(session.Role)&&
                row.Changes.All(c=>presentation.LanguageWrite(c.Target)),
            ownCalls=row.WorkerOrigin==null&&row.Author==session.Role.Name&&WidgetOwner(session.Role)&&
                row.Changes.All(c=>c.Target.FieldId=="Action"&&c.Before!=null&&WidgetEdit(c.Target)),
            workerOrigin=row.WorkerOrigin is { } origin?new{origin.Task,origin.Worker,origin.Helper,origin.HumanSupport,languageGroup=origin.Helper=="local-mcp"&&row.Changes.All(c=>presentation.LanguageWrite(c.Target)),mediaGroup=MediaHistory(row),fieldGroup=AssignedGroup(row),adoption=AdoptionHistory(row),widgetCalls=origin.Helper=="local-mcp"&&(AdoptionHistory(row)||row.Changes.All(c=>WidgetEdit(c.Target)))}:null,timestamp=(string?)null,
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
        else if(field==NativePresentation.ReturnLabel)label="함수 반환 표시명";
        else if(field==NodeReviewContracts.Binding)label="함수 반환 연결";
        else if(field.StartsWith("node:",StringComparison.Ordinal))label="셀 본문 · "+field[5..].Replace("/"," / ");
        else if(field.StartsWith("body:",StringComparison.Ordinal))label=field=="body:common"?"공통 C# 본문":"타깃 C# 본문 · "+field[5..];
        else if(field.StartsWith("cell:presence:",StringComparison.Ordinal)){label="셀 · "+field["cell:presence:".Length..];presence=true;}
        else if(field=="$serial-group"){label="부수 효과 셀 그룹";presence=true;}
        else if(field.StartsWith("insert:",StringComparison.Ordinal))label="셀 삽입 · "+field[7..];
        else if(field.StartsWith("pair:create:",StringComparison.Ordinal))label="스키마 및 객체 생성 · "+field["pair:create:".Length..].Replace(":"," / ");
        else if(field.StartsWith("kind:create:",StringComparison.Ordinal))label="Kind 생성 · "+field.Split(':').Last();
        else if(field==KindAuthoring.Members)label="Kind 멤버 정의";
        else if(semantic?.Transfer(change.Target) is { } transfer)label="팩 이전 · "+transfer.Source+" → "+transfer.Destination;
        else if(field.StartsWith("semantic:create:",StringComparison.Ordinal))label="선언 생성 · "+field.Split(':').Last();
        else if(field.StartsWith("view:create:",StringComparison.Ordinal))label="View 생성 · "+field["view:create:".Length..];
        else if(field==ProjectConfiguration.ResolutionField){subject="프로젝트";label="목표 해상도";}
        else if(field==ProjectConfiguration.Field){subject="프로젝트";label="호스트 팩 / 타깃 설정";}
        else if(ProjectConfiguration.IsReusableField(field)){subject="프로젝트";label="재사용 팩 및 리소스 등록";}
        else if(ProjectConfiguration.IsManagedField(field)){subject="프로젝트";label="새 관리 팩 등록";}
        else if(field==ProjectConfiguration.ImportField){subject="프로젝트";label="호스트 로컬 팩 승인";}
        else if(field==NativeViewSettings.Field)label="View 설정";
        else if(field==NativeViewComposition.Field)label="합성 View · 제목/배치/자식 순서";
        else if(field==NativeViewComposition.ModuleField)label="합성 View · 승인 Module";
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
        if(ProjectConfiguration.IsReusableField(field))return JsonSerializer.Serialize(new{digest=value.GetProperty("digest"),removed=value.TryGetProperty("removed",out var removed)&&removed.GetBoolean()});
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
        YogiAllowed(recipient)&&collaboration is {Available:true} ledger&&ledger.Directory.Sees(author.Role.Name,recipient.Role.Name)&&ids.All(id=>YogiTarget(recipient.Role,id))).ToArray();
    IResult YogiPrepare(Session author,NativeYogiDelivery.Prepare request)
    {
        if(!YogiTargets(author,request.Targets))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Confirmed state unavailable"});
        var recipients=YogiRecipients(author,request.Targets).Select(s=>s.Role.Name).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var labels=recipients.ToDictionary(name=>name,name=>collaboration!.Directory.Labels(author.Role.Name,name),StringComparer.Ordinal);
        return Results.Json(new{revision=journal.Revision,recipients,labels,author.RecipientEpoch});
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
                var fields=batch.Fields.Where(field=>CanReceive(session.Role,new(field.Id,field.Field))).ToArray();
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
            return Results.Json(new {cursor=session.Cursor,events,eventCursors,session.TeamStamp,sharedMedia=MediaSnapshot(session),sharedHelpers=Observations(session.Role),chat,yogi,session.RecipientEpoch,incidentEpoch=OwnerIncidentRole(session.Role)?(long?)incidentEpoch:null});
        }
        return Results.Json(new {cursor=session.Cursor,events,eventCursors,session.TeamStamp,sharedMedia=MediaSnapshot(session),sharedHelpers=Observations(session.Role),incidentEpoch=OwnerIncidentRole(session.Role)?(long?)incidentEpoch:null});
    }
    // A call's confirmed graph and marker include its contract identity.
    // Do not admit a call that would disclose an unauthorized declaration
    // to any of the configured roles permitted to view that graph.
    object BindingField(BlueprintInsertion insertion,BlueprintInsertion.Binding binding,bool canWrite)
    {
        var saved=insertion.BindingValue(binding,journal);
        return new {field=binding.Target.FieldId,saved.Version,saved.Value,type=BlueprintInsertion.BindingType,canWrite,
            bindingExport=binding.Target.FieldId.StartsWith("$output-binding:",StringComparison.Ordinal)?binding.ValueNode:null,
            bindingExpression=BlueprintInsertion.SupportsExpression(binding),bindingType=binding.ValueType,bindingName=binding.Name,bindingOwner=binding.Owner?.Key??(binding.ArgumentPort is null?null:binding.ValueNode),caption=binding.Mode=="iteration"?binding.Owner!.Key+(binding.Name=="$items"?" · 반복 배열 (최대 128개)":" · 반복 횟수 (0–255)"):
                binding.Owner?.Call?["iteration"]?["carry"]?.ToString()==binding.Name?binding.Owner.Key+" · 누적 시작값 "+binding.Name:
                binding.Owner?.KindConstant?.Read?.Op=="write"?binding.Owner.Key+" · 실행 객체 "+(binding.Name switch{"enabled"=>"변경 허용","replacement"=>"새 값",_=>"참조"}):
                binding.ArgumentPort is not null?binding.ValueNode+" · "+binding.Name:binding.LocalId is not null?(binding.Alias?"연결 원본 · ":"로컬 초기값 · ")+insertion.LocalLabel(binding.LocalId):
                binding.Target.FieldId.StartsWith("$set-binding:",StringComparison.Ordinal)?"로컬 설정 · "+binding.Name:binding.Owner is null?"함수 출력 · "+binding.Name:(binding.Owner.Local!=null?"호출 입력":binding.Owner.Key)+" · "+binding.Name,
            options=insertion.BindingOptions(binding,journal),guards=insertion.BindingGuards(binding).Select(item=>item.FieldId).ToArray(),
            related=Related(binding.Target).Select(item=>item.FieldId).ToArray()};
    }

    object LocalMetadataField(BlueprintInsertion insertion,RevisionTarget target,bool canWrite)
    {
        var value=insertion.MetadataValue(target,journal);
        return new {field=target.FieldId,value.Version,value.Value,type=insertion.IsLocalPresence(target)?BlueprintInsertion.LocalPresenceType:"local-title",canWrite,related=Related(target).Select(item=>item.FieldId).ToArray()};
    }

    object RelocationField(BlueprintInsertion insertion,bool canWrite)
    {
        var value=insertion.RelocationValue(journal);
        return new {field=BlueprintRelocation.Field,value.Version,value.Value,type=BlueprintRouteEditor.Type,
            canWrite=canWrite&&insertion.RelocationAllowed(journal)&&blueprints.Available(insertion.Relocation.Target,journal),
            active=insertion.Relocation.Active,regions=insertion.Relocation.SequenceSites(),
            replacements=canWrite&&insertion.RelocationAllowed(journal)&&insertion.Relocation.HasRegions?
                insertion.Relocation.Replacements(insertion.Relocation.View(t=>journal.Contains(t)?journal.Get(t):null)).ToArray():[],
            choices=insertion.RelocationChoices(journal),
            related=Related(insertion.Relocation.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    object RouteField(BlueprintRouteEditor editor,BlueprintRouteEditor.Route route,bool canWrite)
    {
        var value=editor.Value(route,journal);
        return new {field=route.Target.FieldId,value.Version,value.Value,type=BlueprintRouteEditor.Type,canWrite=canWrite&&editor.Available(route.Target),blockedByTransfer=editor.TransferActive&&!editor.Available(route.Target),
            choices=route.Choices,choiceLabels=editor.PublicReturnLabels(route.Target),lifecycleNode=route.PropertyNode,previousValue=editor.Previous(route.Target),related=Related(route.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    object EnumField(BlueprintRouteEditor editor,BlueprintRouteEditor.EnumEdit edit,bool canWrite)
    {
        var value=editor.EnumValue(edit,journal);
        return new {field=edit.Target.FieldId,value.Version,value.Value,type=edit.RootPublic?BlueprintRouteEditor.PublicRootType:edit.RootAsync?BlueprintRouteEditor.RootAsyncType:edit.Wrapper?BlueprintRouteEditor.WrapperType:edit.Async?BlueprintRouteEditor.AsyncType:edit.Code?BlueprintRouteEditor.CodeType:BlueprintRouteEditor.EnumType,canWrite=canWrite&&editor.Available(edit.Target),blockedByTransfer=editor.TransferActive&&!editor.Available(edit.Target),
            previousValue=editor.EnumPrevious(edit,journal),related=Related(edit.Target).Select(item=>item.FieldId).ToArray(),graph=(object?)null};
    }
    object CapturedReturnField(CapturedInformationReturns.Group group,Role role)
    {
        var value=blueprints.CapturedReturns.View(group,journal);
        return new {field=group.Target.FieldId,value.Version,value.Value,type=CapturedInformationReturns.Type,
            canWrite=role.Write&&blueprints.CapturedReturns.Available(group.Target),previousValue=blueprints.CapturedReturns.Previous(group,journal),
            returnTypes=group.Types,features=group.Features,related=Array.Empty<string>()};
    }
    void AddCapturedReturnFields(Session session,string id,Dictionary<string,object> fields)
    {
        if(!FullRole(session.Role))return;
        foreach(var group in blueprints.CapturedReturns.Groups(id).Where(group=>CanReadField(session.Role,group.Target)))
            fields[group.Target.FieldId]=CapturedReturnField(group,session.Role);
    }
    void PublishCapturedReturns()
    {
        foreach(var group in blueprints.CapturedReturns.DrainUpdates())
        foreach(var recipient in sessions.Values.Where(s=>CanReceive(s.Role,group.Target)))
        {
            Emit(recipient,group.Target,new{kind="information-return-projected",id=group.Target.ObjectId,field=group.Target.FieldId,
                saved=CapturedReturnField(group,recipient.Role)});
            foreach(var id in group.Features.Concat(group.Bodies.Select(t=>t.ObjectId)).Distinct(StringComparer.Ordinal).Where(recipient.Role.Read.Contains))
                Emit(recipient,new(id,"$contract"),new CatalogEntryNotice("catalog-entry",id,Describe(recipient.Role,id)));
        }
    }
    object InnerSourceField(BlueprintRouteEditor editor,RevisionTarget target,bool writable)
    {
        var source=journal.Get(target);
        return new {field=target.FieldId,source.Version,source.Value,type=AuthoredSourceTarget.Type,
            canWrite=writable&&editor.InnerSourceAvailable(target),related=Related(target).Select(item=>item.FieldId).ToArray()};
    }
    void PublishFlow(Proposal p,BlueprintRouteEditor editor)
    {
        foreach(var recipient in Viewers(p))
            EmitProposal(recipient,p,new {kind="flow-contract-projected",id=p.Target.ObjectId,
                fields=editor.Routes.Select(route=>RouteField(editor,route,recipient.Role.Write))
                    .Concat(editor.Enums.Select(edit=>EnumField(editor,edit,recipient.Role.Write)))
                    .Concat(editor.InnerSourceFields().Where(target=>CanReadField(recipient.Role,target)).Select(target=>InnerSourceField(editor,target,recipient.Role.Write))).ToArray(),
                activeRoutes=editor.Routes.Select(route=>route.Target.FieldId).ToArray()});
    }

    bool CallVisible(string graph,string feature)=>roles.Values.Where(role=>role.Read.Contains(graph))
        .All(role=>role.Read.Contains(feature));

    static JsonElement? PreviousDocument(BlueprintScopeIndex.DocumentGroup group)=>group.Previous.ValueKind==JsonValueKind.Array?group.Previous:null;
    bool MayWrite(Session s,RevisionTarget t)=>functions?.IsBoundBody(t.ObjectId)==true?false:s.Role.Participant&&t.FieldId==FunctionCreation.Rewire?PeerEdit(s.Role,t):(s.Role.AllowedWrites==null||ScalarPermission(s.Role,t))&&(functions?.GameWidgets==null||t!=functions.EntryBody)&&(functions?.GameObject(t.ObjectId)!=true||MenuOwner(s.Role))&&Widgets?.Removed(t.ObjectId)!=true&&!ObjectCreationSpec.RemovalTarget(t)&&!blueprints.BoundDocumentSource(t)&&(t.FieldId!=NativePresentation.ConceptLabels&&!presentation.LanguageMetadata(t)||WidgetOwner(s.Role))&&(t.FieldId!=SemanticDeclarationCreation.Presence||Widgets?.ContainsLanguage(t.ObjectId)!=true)&&(Widgets?.IOLink(t)!=true&&Widgets?.IOType(t.ObjectId)==null&&creation?.IOCreation(t)!=true&&creation?.LanguageCreation(t)!=true&&creation?.TextCreation(t)!=true&&creation?.ButtonCreation(t)!=true&&creation?.DocumentCreation(t)!=true&&creation?.EmbedCreation(t)!=true&&Widgets?.OwnerOnlyReference(t)!=true&&creation?.ImageCreation(t)!=true&&creation?.SpriteCreation(t)!=true||WidgetOwner(s.Role))&&Widgets?.CanEdit(t,FullRole(s.Role))!=false&&(Widgets?.IsResource(t)!=true||WidgetOwner(s.Role))&&(rigAssets?.Pair(t.ObjectId) is not {} assetPair||(!assetPair.IsVariant(t)||CanReceive(s.Role,t))&&(assetPair.Parts!=t||MeshOwner(s.Role,assetPair)))&&blueprints.InnerSourceAvailable(t)&&functions?.PrivateSlots?.IsActive(t.ObjectId)!=false&&functions?.PrivateSlots?.BlocksContract(t)!=true&&blueprints.TargetGraphs.MayWrite(t)&&(semantic?.BlocksNativeEdit(t)!=true||t.FieldId==SemanticDeclarationCreation.Presence)&&
        (t.FieldId!=SemanticDeclarationCreation.Presence||semantic?.NativeMember(t.ObjectId)!=true||semantic.NativeRoot(t.ObjectId))&&blueprints.PropertyChangeAllowed(t)&&(!catalog.ViewSettings.Target(t)||catalog.ViewSettings.CanEdit(t))&&s.Role.Write&&s.Role.Read.Contains(t.ObjectId)&&CanReadField(s.Role,t)&&
        (contracts?.IsAttachment(t)!=true||contracts.CanAttach(t))&&
        (contracts?.CanEdit(t)!=false)&&
        (functions?.IsContractEdit(t)!=true||functions.CanEvolve(t))&&
        (!TypedDataCatalog.OwnedTreeAuthoring.Special(t)&&typedData?.OwnedTrees?.IsKnown(t)!=true||typedData?.OwnedTrees?.CanWrite(t)==true)&&(!presentation.Target(t)||typedData?.OwnedTrees?.BlocksPrivateDisplay(t)!=true)&&(t.FieldId!=FunctionCreation.ContractReorder||blueprints.CanReorder(t))&&targetBodies?.CanWrite(t,journal)!=false&&
        (semantic?.Retired(t.ObjectId)!=true||t.FieldId==SemanticDeclarationCreation.Presence)&&
        (t.FieldId!=SchemaParentCatalog.Field||schemaParents?.CanEdit(t.ObjectId)==true)&&
        (typedData?.Available(t,journal.Get)!=false)&&
        (t.FieldId!=SemanticDeclarationCreation.Parent||semantic?.CanEditParent(t.ObjectId)==true)&&
        (!SemanticDeclarationCreation.IsRelation(t)||s.Role.Read.Contains(SemanticDeclarationCreation.RelationDestination(t)))&&
        (functions?.IsRewire(t)==true||functions?.IsMembership(t)==true||functions?.IsButtonMarker(t)==true||functions?.IsScreenMarker(t)==true?WidgetOwner(s.Role):functions?.IsStateMarker(t)==true?MenuOwner(s.Role):descriptors.TryGetValue(t,out var field) ? field.Writable && field.Type is not (SchemaAddTarget.CreateType or ObjectCreationSpec.Type) :
            typedData?.OwnedTrees?.CanWrite(t)==true||presentation.CanEdit(t,journal)&&CatalogContains(t.ObjectId)&&creation?.Lifetime?.Active(t.ObjectId)!=false||catalog.ViewSettings.Marker(t) is not null||schemaParents?.CanEditValue(t)==true||kinds?.Marker(t) is not null||contracts?.Marker(t) is not null||
            (t.FieldId==SemanticDeclarationCreation.Folder&&semantic?.CanEditFolder(t.ObjectId)==true)||
            semantic?.CanEditRelation(t)==true||(t.FieldId==SemanticDeclarationCreation.Parent&&semantic?.CanEditParent(t.ObjectId)==true)||(t.FieldId==SemanticDeclarationCreation.Presence&&semantic?.CanRetirePotential(t.ObjectId)==true)||blueprints.Find(t) is not null || blueprints.FindCell(t) is not null || blueprints.FindBinding(t) is not null || blueprints.Document(t) is { } localGroup&&localGroup.Sites.All(site=>descriptors.TryGetValue(site.Source,out var def)&&def.Writable&&def.Type==AuthoredSourceTarget.Type)||blueprints.IsLocalCreation(t)||blueprints.IsLocalMetadata(t)||blueprints.IsRoute(t)||blueprints.CapturedReturns.Available(t)||blueprints.InnerSourceActive(t)||blueprints.IsRelocation(t)||blueprints.IsEnumEdit(t)||blueprints.IsSerialGroup(t) || functions?.MarkerName(t) is not null || semantic?.Marker(t) is not null || functions?.ProviderMarker(t) is not null&&functions.ProviderAvailable(t,journal.Contains) || blueprints.TargetGraphs.Marker(t)&&blueprints.TargetGraphs.Eligible(t,key=>journal.Contains(key)?journal.Get(key):null) || targetBodies?.Available(t,journal)==true || creation?.MarkerName(t) is not null || dynamicSchemas.IsDynamic(t) && (journal.Contains(t) || dynamicSchemas.MayCreate(t)));
    long Version(RevisionTarget target) => creation?.BasisVersion(target,journal) ?? (journal.Contains(target) ? journal.Get(target).Version : 0);
    bool WorkerTargetAllowed(RevisionTarget target)
    {
        if(GameInput(target)||GameDisplay(target)||Widgets?.IsResource(target)==true)return false;
        var role=roles[Tokens["writerA"]];
        return enrolled&&homeApproval is not null&&!journal.IsUncertain&&semantic?.TypedTransfer?.Destination(target.ObjectId) is null&&role.Read.Contains(target.ObjectId)&&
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
        WorkerCompoundDependencies(target) is {Length:>0 and <=32} dependencies&&dependencies.All(dep=>dep.Target.ObjectId==target.ObjectId&&(journal.Contains(dep.Target)?journal.Get(dep.Target).Version==dep.Version:
            presentation.WorkerVirtualCompoundDependency(target,dep)));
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
    bool CurrentDelta(WorkerScalarDelta delta,bool externalMcp=false)
    {
        var basis=delta.Target;var target=new RevisionTarget(basis.Id,basis.Field);
        if(externalMcp&&basis.Type==AuthoredSourceTarget.Type&&McpExpression(target) is {} rule)
            return basis.Source==rule.Proof&&basis.NodePlan is null&&basis.Dependencies is null&&
                Version(target)==basis.Version&&JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)&&
                delta.After.ValueKind==JsonValueKind.String&&delta.After.GetString() is {} body&&
                !JsonElement.DeepEquals(basis.Before,delta.After)&&Valid(target,delta.After)&&rule.Accepts(body)&&
                delta.Projection is {} view&&JsonElement.DeepEquals(view,WorkerSourceRecipe.Projection(rule.Proof,body,basis.Version+1));
        if(externalMcp&&AuthoredList(target)!=null)
            return basis.Type==descriptors[target].Type&&Version(target)==basis.Version&&basis.Source==null&&
                basis.Dependencies==null&&delta.Projection==null&&JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)&&
                TypedDataCatalog.FixedShape(delta.After)&&MemberChange(target,TypedDataCatalog.NativeText(delta.After),out var list)&&
                JsonElement.DeepEquals(list,delta.After);
        if(externalMcp&&StateCollection(target))
            return CanReplaceCollection(target)&&basis.Type==descriptors[target].Type&&Version(target)==basis.Version&&
                basis.Source==null&&basis.Dependencies==null&&delta.Projection==null&&
                JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)&&!JsonElement.DeepEquals(basis.Before,delta.After)&&Valid(target,delta.After);
        if(externalMcp&&basis.Type==TypedDataCatalog.Type&&(CollectionType(target)!=null||ListField(target)))
        {
            if(Version(target)!=basis.Version||basis.Source!=null||basis.Dependencies!=null||
                delta.Projection!=null||!JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)||
                !Valid(target,delta.After)||!TypedDataCatalog.Local(delta.After))return false;
            return TypedDataCatalog.EffectiveNative(delta.After) is {ValueKind:JsonValueKind.Array} a&&a.GetArrayLength()<=CollectionLimit&&
                (CanReplaceCollection(target)||MemberChange(target,a,out var checkedList)&&JsonElement.DeepEquals(checkedList,delta.After))&&!JsonElement.DeepEquals(TypedDataCatalog.EffectiveNative(basis.Before)!.Value,a);
        }
        if(externalMcp&&creation?.PairReference(basis.Type)==true)
        {
            if(!McpLinkWritable(target)||descriptors[target].Type!=basis.Type||Version(target)!=basis.Version||
                !JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)||basis.Source!=null||basis.Dependencies!=null||
                delta.Projection!=null||!Valid(target,delta.After))return false;
            var next=TypedDataCatalog.NativeText(delta.After);
            return !JsonElement.DeepEquals(TypedDataCatalog.NativeText(basis.Before),next)&&
                PairReadable(McpRole(),CreatedValue.NativeType(basis.Type),next.GetProperty("$ref").GetString()!);
        }
        bool admitted=basis.Type switch{
            AuthoredSourceTarget.Type when basis.NodePlan is not null=>!externalMcp&&CurrentWorkerNode(basis),
            AuthoredSourceTarget.Type=>WorkerSourceAllowed(target)&&basis.Source==publicProjection?.WorkerProof(target)&&basis.Dependencies is null,
            OverlayCompound.Type=>WorkerCompoundAllowed(target)&&basis.Source is null&&basis.Dependencies is not null&&basis.Dependencies.SequenceEqual(WorkerCompoundDependencies(target)),
            _=>(WorkerTargetAllowed(target)||externalMcp&&McpMetadataAllowed(target))&&basis.Source is null&&basis.Dependencies is null};
        return admitted&&descriptors[target].Type==basis.Type&&Version(target)==basis.Version&&
            JsonElement.DeepEquals(journal.Get(target).Value,basis.Before)&&Valid(target,delta.After)&&
            (externalMcp&&basis.Type is "int" or "bool" or "string"
                ?delta.Projection is null&&!JsonElement.DeepEquals(basis.Before,delta.After)
                :WorkerScalar.ValidDelta(delta));
    }
    bool CurrentWorker(WorkerScalarProposal proposal,WorkerScalarDelta[]? selection=null)=>
        journal.FindWorker(proposal.Worker) is null&&ResultBlocker(proposal.Results)==null&&
        (proposal.Dependencies is not {} deps||!InterfaceChanges(roles[Tokens["writerA"]],deps).Any(n=>n.Kind=="contract-changed"))&&
        (proposal.Native is not null?CurrentNativeMcp(proposal):
         proposal.Media is {} media?CurrentMedia(media,selection??proposal.Deltas):
            (selection??proposal.Deltas).All(delta=>CurrentDelta(delta,proposal.ExternalMcp)));
    RevisionCommit? WorkerReceipt(WorkerScalarProposal proposal)
    {
        var prior=journal.FindWorker(proposal.Worker);
        return prior?.WorkerOrigin is { } origin&&origin.Task==proposal.Task&&origin.Helper==proposal.Helper&&
            (proposal.Delta.Projection is null?origin.Projection is null:origin.Projection is { } projection&&JsonElement.DeepEquals(proposal.Delta.Projection.Value,projection))&&
            (proposal.Delta.Target.Dependencies??[]).SequenceEqual(origin.Dependencies??[])&&
            (proposal.Native is { } native?SameChanges(native.Changes,prior.Changes)||
                (proposal.Media?.Selectable==true||native.Adoption!=null||native.Kind is "language" or "composition-batch")&&prior.Changes.Length>0&&
                SameChanges(native.Changes.Where(c=>prior.Changes.Any(saved=>saved.Target==c.Target)).ToArray(),prior.Changes):
                prior.Changes.Length>0&&(origin.HumanSupport is null||proposal.Delta.Target.NodePlan is not null)&&
                prior.Changes.Take(origin.HumanSupport is null?prior.Changes.Length:1).All(change=>proposal.Deltas.Any(delta=>
                    change.Target==new RevisionTarget(delta.Target.Id,delta.Target.Field)&&change.BaseVersion==delta.Target.Version&&JsonElement.DeepEquals(change.Value,delta.After))))?prior:null;
    }
    // An execution receipt and a project edit have separate lifetimes.
    // Only return adoption metadata for the same chief team task and worker.
    internal object? ChiefAdoption(string task,string worker)
    {
        lock(gate)
        {
            if(journal.IsUncertain||journal.FindWorker(worker) is not {} frame||
                frame.WorkerOrigin is not {Helper:"chief"} source||source.Task!=task||source.Worker!=worker)return null;
            return new{revision=frame.Revision,fields=frame.Changes.Length};
        }
    }
    internal long? McpConfirmed(WorkerScalarProposal proposal)
    {
        lock(gate)return proposal.ExternalMcp&&!journal.IsUncertain&&WorkerReceipt(proposal) is {} receipt&&
            receipt.Changes.Length==(proposal.Native?.Changes.Length??proposal.Deltas.Length)?receipt.Revision:null;
    }
    internal long VerifiedWorkerRevision(WorkerScalarProposal proposal)
    {
        lock(gate)
        {
            if(journal.IsUncertain||WorkerReceipt(proposal) is not { } receipt||receipt.Changes.Length!=proposal.Deltas.Length)
                throw new InvalidOperationException("Complete confirmed Worker delta receipt required; partial adoption is not completion");
            if(proposal.Delta.Target.NodePlan is not null)
                throw new InvalidOperationException("Use the assigned cell compiler check");
            if(proposal.Augment)
            {
                var delta=proposal.Delta;
                var field=new RevisionTarget(delta.Target.Id,delta.Target.Field);
                if(!WorkerTargetAllowed(field)||descriptors[field].Type!=delta.Target.Type||
                    Version(field)!=checked(delta.Target.Version+1)||!JsonElement.DeepEquals(journal.Get(field).Value,delta.After))
                    throw new InvalidOperationException("Augment implementation no longer matches the current confirmed field");
            }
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
    string ReviewFieldLabel(string field,string type)
    {
        if(field==SemanticDeclarationCreation.Description)return "설명";
        if(field.StartsWith("$use:",StringComparison.Ordinal)||field.StartsWith("$contain:",StringComparison.Ordinal))
        {
            var destination=field[(field.IndexOf(':')+1)..];var role=roles[Tokens["writerA"]];
            string label=role.Read.Contains(destination)&&CatalogContains(destination)?Describe(role,destination).DisplayName??destination.Split("::").Last():destination.Split("::").Last();
            return (field.StartsWith("$use:",StringComparison.Ordinal)?"사용":"포함")+" → "+label;
        }
        return type==AuthoredSourceTarget.Type?field.StartsWith("body:",StringComparison.Ordinal)?"함수 구현 ("+field[5..]+")":field.StartsWith("node:",StringComparison.Ordinal)?"셀 본문 "+field[5..]:field:
            type==OverlayCompound.Type?"복합 셀 및 자식":field;
    }

    // Local MCP admission uses exactly the existing enrolled owner's
    // catalog and confirmed targets. No browser/agent draft store or file
    // path is introduced. Stage captures a bounded proposal only.
    internal bool McpAvailable=>enrolled&&homeApproval is not null&&integrated;
    Role McpRole()
    {
        if(!McpAvailable||journal.IsUncertain)throw new InvalidOperationException("Confirmed enrolled project scope required");
        return roles[Tokens["writerA"]];
    }
    bool PairReadable(Role role,string schema,string id)=>FullRole(role)&&role.Read.Contains(schema)&&role.Read.Contains(id)&&
        CatalogContains(schema)&&CatalogContains(id)&&semantic?.Retired(id)!=true&&semantic?.Retired(schema)!=true&&
        semantic?.TypedTransfer?.Destination(id)==null&&semantic?.TypedTransfer?.Destination(schema)==null&&
        creation?.ReferenceInstance(schema,id)==true&&creation.SchemaForObject(journal,id)==schema&&
        creation.McpReusable(schema,journal)!=null;

    // The public wire value is an exact $ref object. Only the native journal
    // uses the typed JSON text representation; never parse a scalar as an ID.
    JsonElement McpInitial(Role role,string type,JsonElement value)
    {
        if(ValueArrayContract.Supports(type)){
            _=ValueArrayContract.Decode(type,value);
            return JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value));
        }
        if(creation?.McpReference(type)!=true)return value;
        if(CreatedValue.Cardinality(type)=="multiple"){
            var schema=CreatedValue.NativeType(type);
            if(!ActiveEntry(role,schema)||PendingPresence(schema)||ReferenceIds(value) is not {} ids||
                ids.Distinct(StringComparer.Ordinal).Any(id=>!AvailableMember(role,id,schema)||PendingPresence(id)))
                throw new InvalidOperationException("Explicit compatible local reference list required");
            return JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value));
        }
        if(value.ValueKind!=JsonValueKind.Object||value.EnumerateObject().Count()!=1||
            !value.TryGetProperty("$ref",out var link)||link.ValueKind!=JsonValueKind.String||
            !PairReadable(role,CreatedValue.NativeType(type),link.GetString()!))
            throw new InvalidOperationException("Confirmed compatible project reference required");
        return JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value));
    }
    bool McpReferenceField(Role role,RevisionTarget t)
    {
        if(!FullRole(role)||!role.Read.Contains(t.ObjectId)||!CatalogContains(t.ObjectId)||semantic?.Retired(t.ObjectId)==true||
            !journal.Contains(t)||!descriptors.TryGetValue(t,out var field)||creation?.PairReference(field.Type)!=true||
            creation.SchemaForObject(journal,t.ObjectId) is not {} schema||!role.Read.Contains(schema)||
            creation.McpReusable(schema,journal)?.Fields.GetValueOrDefault(t.FieldId)!=field.Type)return false;
        var v=TypedDataCatalog.NativeText(journal.Get(t).Value);
        return v.TryGetProperty("$ref",out var id)&&PairReadable(role,CreatedValue.NativeType(field.Type),id.GetString()!);
    }
    bool McpLinkWritable(RevisionTarget t)
    {
        var role=roles[Tokens["writerA"]];
        return McpReferenceField(role,t)&&IndependentTableTarget(new Session("",role),t);
    }
    object? McpReferenceTarget(Role role,string id,bool readOnly)
    {
        if(creation is not {NominalAuthoring:true}||typedData==null||!ActiveEntry(role,id))return null;
        var entry=Describe(role,id);
        var schema=creation.SchemaForObject(journal,id)??entry.Schema;
        if(schema==null||!ActiveEntry(role,schema)||!typedData.ListTarget(schema)||!AvailableMember(role,id,schema))return null;
        return new{schema,type=creation.ReferenceType(schema),listType=CreatedValue.NominalType("multiple","reference",schema),
            collection=new{ordered=true,duplicates=true,limit=CollectionLimit,explicitEmpty=true,implicitDefault=false,
                execution="Only via separate approved public suppliers; inspect after Build"},
            value=new Dictionary<string,string>{{"$ref",id}},
            canPropose=!readOnly,locksSchemaStructure=true};
    }
    bool McpTargetVisible(Role role,RevisionTarget target,bool allowManaged=false)=>!DirectMedia(target)&&
        !(!allowManaged&&target.FieldId=="Action"&&journal.Contains(target)&&FunctionCreation.IsManagedCall(journal.Get(target).Value))&&!(target.FieldId=="SourceImage"&&Widgets?.IsSprite(target.ObjectId)==true)&&role.Read.Contains(target.ObjectId)&&CatalogContains(target.ObjectId)&&semantic?.Retired(target.ObjectId)!=true&&
        journal.Contains(target)&&CanReadField(role,target)&&creation?.Available(target,journal)!=false&&
        descriptors.TryGetValue(target,out var field)&&(field.Type is "int" or "long" or "float" or "double" or "string" or "bool" or "enum" or "reference" or AuthoredSourceTarget.Type or TypedDataCatalog.Type or OverlayCompound.Type||StateCollection(target)||DirectCollection(target)||field.Type==ContractAuthoring.AttachmentType&&MenuOwner(role)||McpReferenceField(role,target)||VisibleList(role,target));
    bool McpMetadataAllowed(RevisionTarget target)
    {
        var role=roles[Tokens["writerA"]];
        return enrolled&&homeApproval is not null&&!journal.IsUncertain&&McpTargetVisible(role,target)&&
            (target.FieldId==SemanticDeclarationCreation.Description&&descriptors[target].Type=="string"||
             SemanticDeclarationCreation.IsRelation(target)&&semantic?.CanEditRelation(target)==true&&descriptors[target].Type=="bool")&&
            MayWrite(new Session("",role),target)&&Basis(target).Length==0&&Affected(target).Length==0;
    }
    string? McpProposalKind(RevisionTarget target)=>CanReplaceCollection(target)?"collection":ReferenceOrder(target)?"reference-order":CanEditMembers(target)?"reference-list":WorkerTargetAllowed(target)?"scalar":McpLinkWritable(target)?"reference":
        McpMetadataAllowed(target)?(SemanticDeclarationCreation.IsRelation(target)?"existing-relation":"metadata"):
        McpExpression(target) is not null?McpFunctionExpression.Kind:WorkerSourceAllowed(target)?"literal-source":WorkerCompoundAllowed(target)?"compound-remove":null;
    internal object McpList(string? after,bool readOnly)
    {
        lock(gate)
        {
            var role=McpRole();var ids=role.Read.Where(id=>(after is null||StringComparer.Ordinal.Compare(id,after)>0)&&McpDocumentVisible(role,id))
                .Order(StringComparer.Ordinal).Take(65).ToArray();
            return new{revision=journal.Revision,
                io=!readOnly&&Widgets?.IOEnabled==true?new{input=WidgetLayouts.InputAction,sound=WidgetLayouts.SoundType,
                    operation="workspace_stage_object",
                    captions=Widgets.CaptionView?new{fields=new[]{"StandardCaptions","ClosedCaptions"},spoken=Widgets.Spoken?CaptionContract(role):null,
                    edit="workspace_stage language=true, exact field versions from workspace_read. Empty string clears. Object {mode:single|segments|none,single:cue,cues:[cue + id,start,end]}. cue={source:text|sentence,text,sentenceId? (only sentence),speaker:{mode:none|text|word,text,wordId? (only word)}}. Use confirmed Sentence/Noun identities. Source seconds, end exclusive, minimum .01 s.",maxChars=Widgets.Spoken?8192:1024}:null,
                    definitions=Widgets.IOChoices(journal,t=>McpTargetVisible(role,t)),
                    rule="Use schema and a new local name. InputAction values {Name,KeyCode}, Sound values {Name,Sound:'',Volume:100,TrimStartSample:0,TrimEndSample:0,Loop:false}. Set Sound via approved workspace_stage_media. Connect widget control fields InputAction / SoundCue by exact definition id or clear with empty string via workspace_stage."}:null,
                methodAuthoring=readOnly?null:SlotSites(role),declareFunction=readOnly?null:DeclarationSpec(role),schemaCreation=!readOnly&&McpSchemaAllowed(role)?creation!.McpSchemaSpec():null,widget=functions?.BindingSpec(journal,t=>McpTargetVisible(role,t),!readOnly&&WidgetOwner(role),siteVisible:t=>FlowVisible(role,t),writable:t=>MayWrite(new Session("",role),t)),blankPanel=readOnly?null:BlankPanel(role),gameFunction=readOnly?null:GameSpec(role),rows=ids.Take(64).Select(id=>{
                var e=Describe(role,id);return new{id,kind=e.Kind,name=e.DisplayName??id.Split("::").Last(),sourcePack=e.Owner,
                    canPropose=!readOnly&&(journal.Targets(id).Any(target=>McpTargetVisible(role,target)&&McpProposalKind(target) is not null)||
                        e.Kind=="schema"&&creation?.McpReusable(id,journal) is not null)};
            }).ToArray(),next=ids.Length>64?ids[63]:null};
        }
    }
    internal object McpInspect(string id,bool readOnly,IEnumerable<MediaEdge> edges)
    {
        lock(gate)
        {
            var role=McpRole();if(!McpDocumentVisible(role,id))throw new InvalidOperationException("Target unavailable");
            var e=Describe(role,id);var schema=creation?.McpReusable(id,journal);
            return new{id,kind=e.Kind,name=e.DisplayName??id.Split("::").Last(),revision=journal.Revision,
                sourcePack=e.Owner,schemaId=e.Schema,function=e.Document,
                projectExpression=functions?.ExpressionInfo(id,journal,t=>McpTargetVisible(role,t),t=>!readOnly&&EditableExpression(role,t)!=null),
                referenceAuthoring=ReferenceAuthoring(role,id,readOnly),referenceDeclaration=VisibleDeclaration(role,id),
                propertyReceivers=ReceiverOrigins(role,id),methodScope=MethodScope(role,id,readOnly),
                viewTemplate=e.Kind=="view"&&!role.Scoped?catalog.ViewSettings.Menu(id):null,
                viewAuthoring=!readOnly&&e.Kind=="object"&&ViewDestination(role,id)&&
                    (e.Schema==null||VisibleReference(role,e.Schema))?"workspace_stage_view":null,
                referenceTarget=McpReferenceTarget(role,id,readOnly),
                mediaProperties=MediaProperties(role,id,readOnly,edges),
                projectView=integrated&&e.Kind=="view"&&!role.Scoped?InspectMenuView(role,id,readOnly):null,
                resultState=!readOnly&&functions?.InstanceLabel(id)!=null&&OutputDestination(role,new(id,"Initial"),null)
                    ?new{field="Initial",type=descriptors[new(id,"Initial")].Type,operation="stageOutputs",omitSchema=true}:null,
                objectCreation=schema is null?null:new{schema.Id,schema.Version,fieldTypes=schema.Fields,schema.ReferenceLocked,canPropose=!readOnly},
                fields=journal.Targets(id).Where(target=>McpTargetVisible(role,target)).OrderBy(target=>target.FieldId,StringComparer.Ordinal).Take(128).Select(target=>{
                    var saved=journal.Get(target);var field=descriptors[target];return new{field=target.FieldId,label=ReviewFieldLabel(target.FieldId,field.Type),type=field.Type,version=saved.Version,
                        collection=CollectionInfo(target,readOnly),proposalKind=readOnly?null:McpProposalKind(target),returnExpression=readOnly?null:McpExpression(target)?.Spec()};
                }).ToArray()};
        }
    }
    internal object McpRead(string id,string field,bool readOnly)
    {
        lock(gate)
        {
            var role=McpRole();var target=new RevisionTarget(id,field);if(!McpTargetVisible(role,target))throw new InvalidOperationException("Target unavailable");
            var value=journal.Get(target);if(value.Value.GetRawText().Length>65536)throw new InvalidOperationException("Field read exceeds bounded scope");
            return new{id,field,version=value.Version,revision=journal.Revision,type=descriptors[target].Type,value=DirectCollection(target)||McpReferenceField(role,target)||VisibleList(role,target)?TypedDataCatalog.NativeText(value.Value):value.Value.Clone(),collection=CollectionInfo(target,readOnly,true),proposalKind=readOnly?null:McpProposalKind(target)};
        }
    }
    internal sealed record McpChange(string Id,string Field,long Version,JsonElement Value);
    internal WorkerScalarProposal CaptureMcpProposal(McpChange[] changes,long? expectedRevision=null)
    {
        lock(gate)
        {
            var role=McpRole();
            if(changes is not {Length:>=1 and <=8}||changes.Any(c=>c is null||c.Id is not {Length:>0 and <=512}||c.Field is not {Length:>0 and <=128}||c.Version<0||c.Value.ValueKind==JsonValueKind.Undefined)||
                changes.Select(c=>(c.Id,c.Field)).Distinct().Count()!=changes.Length)throw new InvalidOperationException("Distinct bounded confirmed changes required");
            // A revision is a precondition. Route by the actual target, never
            // reserve names like Action or KeyCode across arbitrary schemas.
            if(expectedRevision is long at)
            {
                if(journal.Revision!=at)throw new InvalidOperationException("Current project revision required");
                foreach(var item in changes)
                {
                    var field=new RevisionTarget(item.Id,item.Field);
                    if(GameButton(field)||GameInput(field))return McpWidgetCalls(changes,at);
                    if(blueprints.IsRelocation(field)){
                        if(changes.Length!=1||Version(field)!=item.Version||!BlueprintRelocation.SequenceValue(item.Value))
                            throw new LocalMcpBridge.McpRefusal("pin_contract");
                        return CaptureNativeMcp("script-region",field,item.Value,at);
                    }
                    if(blueprints.Find(field)!=null&&BlueprintInsertion.IsFieldRead(item.Value)){
                        if(changes.Length!=1||item.Version!=0)throw new LocalMcpBridge.McpRefusal("pin_shape");
                        return CaptureNativeMcp("script-field",field,item.Value,at);
                    }
                    if(blueprints.FindBinding(field)!=null){
                        if(changes.Any(change=>change.Id!=item.Id||blueprints.FindBinding(new(change.Id,change.Field))==null))
                            throw new LocalMcpBridge.McpRefusal("pin_shape");
                        foreach(var edit in changes){
                            var key=new RevisionTarget(edit.Id,edit.Field);
                            if(CurrentPin(McpRole(),key) is not {} pin||pin.Version!=edit.Version)
                                throw new LocalMcpBridge.McpRefusal("pin_stale");
                            RequirePinChange(pin,edit.Value,blueprints.Insertion(key)!,blueprints.FindBinding(key)!);
                        }
                        if(changes.Length==1)return CaptureNativeMcp("script-pin",field,item.Value,at);
                        return CaptureNativeMcp("script-batch",field,JsonSerializer.SerializeToElement(changes),at);
                    }
                }
            }
            var deltas=new List<WorkerScalarDelta>();
            bool referenceGroup=false;
            foreach(var item in changes)
            {
                var target=new RevisionTarget(item.Id,item.Field);
                if(expectedRevision.HasValue&&(!McpTargetVisible(role,target)||McpProposalKind(target)!="scalar"))
                    throw new InvalidOperationException("Confirmed writable scalar required");
                bool link=McpLinkWritable(target);
                referenceGroup|=link;
                var change=link?item with{Value=McpInitial(role,descriptors[target].Type,item.Value)}:item;
                if(!McpTargetVisible(role,target)||Version(target)!=change.Version||JsonElement.DeepEquals(journal.Get(target).Value,change.Value))
                    throw new InvalidOperationException("Exact changed confirmed target required");
                var saved=journal.Get(target);
                WorkerScalarDelta delta;
                if(CollectionType(target)!=null||ListField(target))
                {
                    if(changes.Length!=1)throw new InvalidOperationException("One complete array per review");
                    delta=new(new(item.Id,item.Field,descriptors[target].Type,saved.Version,journal.Revision,saved.Value.Clone()),
                        CollectionType(target)!=null?CollectionValue(target,item.Value):ProposedList(target,item.Value));
                }
                else if(link||WorkerTargetAllowed(target)||changes.Length==1&&McpMetadataAllowed(target))
                {
                    if(!Valid(target,change.Value))throw new InvalidOperationException("Typed scalar value differs from contract");
                    delta=new(new(change.Id,change.Field,descriptors[target].Type,saved.Version,journal.Revision,saved.Value.Clone()),change.Value.Clone());
                }
                else if(changes.Length==1&&McpExpression(target) is {} rule)
                {
                    var body=rule.Body(change.Value);
                    delta=new(new(change.Id,change.Field,AuthoredSourceTarget.Type,saved.Version,journal.Revision,
                        saved.Value.Clone(),rule.Proof),JsonSerializer.SerializeToElement(body),
                        WorkerSourceRecipe.Projection(rule.Proof,body,checked(saved.Version+1)));
                }
                else if(changes.Length==1&&WorkerSourceAllowed(target))
                {
                    var proof=CaptureWorkerSource(change.Id,change.Field);
                    if(!JsonElement.DeepEquals(WorkerScalar.Candidate(proof),change.Value))throw new InvalidOperationException("Only the existing verified literal-return recipe is supported");
                    delta=new(proof,change.Value.Clone(),WorkerSourceRecipe.Projection(proof.Source!,change.Value.GetString()!,checked(proof.Version+1)));
                }
                else if(changes.Length==1&&WorkerCompoundAllowed(target))
                {
                    var proof=CaptureWorkerCompound(change.Id,change.Field);
                    if(!JsonElement.DeepEquals(WorkerScalar.Candidate(proof),change.Value))throw new InvalidOperationException("Only the complete native compound removal is supported");
                    delta=new(proof,change.Value.Clone());
                }
                else throw new InvalidOperationException("Unsupported or dependency-coupled proposal");
                if(!CurrentDelta(delta,true))throw new InvalidOperationException("Current proposal basis differs");
                deltas.Add(delta);
            }
            if(referenceGroup&&changes.Any(c=>!McpLinkWritable(new(c.Id,c.Field))))
                throw new InvalidOperationException("Propose independent scalar edits separately");
            string worker=Guid.NewGuid().ToString("N");
            // Preserve typed JSON across Home Review. The single scalar path edits a text box.
            var first=deltas[0].Target;
            bool collection=StateCollection(new(first.Id,first.Field))||first.Type==TypedDataCatalog.Type||typedData?.ListReference(first.Type)==true;
            return new("mcp-"+worker,worker,"local-mcp",deltas[0],"awaiting-verification",
                collection||deltas.Count>1?deltas.ToArray():null,ExternalMcp:true){Atomic=referenceGroup||collection};
        }
    }

    // MCP only receives the status of a managed patch. Its previous Action
    // and unchanged pins may contain resources this client was never granted.
    internal object MediaStatus(WorkerScalarProposal proposal)
    {
        lock(gate){
            var receipt=WorkerReceipt(proposal);
            return new{current=receipt==null&&CurrentWorker(proposal),confirmedRevision=receipt?.Revision,
                complete=receipt!=null&&receipt.Changes.Length==proposal.Native!.Changes.Length,
                applied=receipt?.Changes.Select(c=>c.Target.ObjectId).Distinct().ToArray(),
                appliedFields=receipt?.Changes.Select(c=>new{id=c.Target.ObjectId,field=c.Target.FieldId}).ToArray()};
        }
    }
    internal object ReviewWorker(WorkerScalarProposal proposal,bool approve,int[]? selected=null,TargetBasis[]? supporting=null)
    {
        lock(gate)
        {
            if(approve&&proposal.Native?.Kind=="language"){
                if(supporting!=null)throw new InvalidOperationException();
                proposal=SelectLanguage(proposal,selected);selected=null;
            }
            if(approve&&proposal.Native?.Adoption!=null){
                if(supporting!=null)throw new InvalidOperationException("Only confirmed callers can be selected");
                proposal=SelectedEdges(proposal,selected);selected=null;
            }
            if(approve&&proposal.Native?.Kind=="composition-batch"){
                if(supporting!=null)throw new InvalidOperationException("Only confirmed bodies can be selected");
                proposal=SelectedFlows(proposal,selected);selected=null;
            }
            if(approve&&proposal.Media is {Selectable:true} plan){
                // Selection can only narrow the verified proposal, never supply new data.
                if(selected is not {Length:>=1 and <=8}||supporting!=null||!CurrentWorker(proposal))
                    throw new InvalidOperationException("Current calls and explicit selection required");
                var projected=StageMedia(plan.SelectRows(selected));
                if(!SameChanges(projected.Native!.Changes,selected.Order().Select(i=>proposal.Native!.Changes[i]).ToArray()))
                    throw new InvalidOperationException("Selection changed");
                WithdrawWorkerReviews(proposal.Task);
                proposal=projected with{Worker=proposal.Worker,Task=proposal.Task,Confirmed=proposal.Confirmed};
                selected=null;
            }
            if((proposal.Atomic||proposal.Native is not null)&&selected is not null)throw new InvalidOperationException("Native dependent plan cannot be partially selected");
            if(selected is not null&&(selected.Length==0||selected.Length>proposal.Deltas.Length||selected.Distinct().Count()!=selected.Length||
                selected.Any(i=>i<0||i>=proposal.Deltas.Length)))throw new InvalidOperationException("Explicit valid independent selection required");
            var selection=(selected??Enumerable.Range(0,proposal.Deltas.Length).ToArray()).Order().Select(i=>proposal.Deltas[i]).ToArray();
            var receipt=WorkerReceipt(proposal);
            bool current=receipt is null&&CurrentWorker(proposal,selection);
            string? review=null;
            var reviewTarget=proposal.Delta.Target;
            var options=current&&reviewTarget.NodePlan is { } recorded&&recorded.TryGetProperty("related",out _)&&proposal.Group is null&&!proposal.ExternalMcp?
                NodeSupport(new(reviewTarget.Id,reviewTarget.Field)):[];
            TargetBasis[]? joint=null;
            if(supporting is not null)
            {
                if(!approve||selected is not null||supporting.Length is <1 or >2||
                    !options.Take(supporting.Length).Select(SupportBasis).SequenceEqual(supporting))
                    throw new InvalidOperationException("배정 셀과 직접 연결되는 선언의 현재 변경만 함께 검토할 수 있습니다");
                joint=[new(reviewTarget.Id,reviewTarget.Field,reviewTarget.Version),..supporting];
            }
            if(approve)
            {
                if(!current||proposal.Status!="awaiting-verification")throw new InvalidOperationException("Worker proposal is stale or already confirmed");
                foreach(var expired in workerReviews.Where(pair=>pair.Value.Expires<=Now()).Select(pair=>pair.Key).ToArray())workerReviews.Remove(expired);
                if(workerReviews.Count>=64)throw new InvalidOperationException("Worker review capacity");
                review=Guid.NewGuid().ToString("N");
                workerReviews.Add(review,new(review,proposal,Deadline(300),selection,supporting));
            }
            if(proposal.Native is not null)return DescribeNativeMcp(proposal,receipt,current,review);
            object DescribeDelta(WorkerScalarDelta delta)
            {
                var basis=delta.Target;string subject=basis.Id.Split("::").Last();
                if(CatalogContains(basis.Id))subject=Describe(roles[Tokens["writerA"]],basis.Id).DisplayName??subject;
                bool applied=receipt?.Changes.Any(c=>c.Target==new RevisionTarget(basis.Id,basis.Field))==true;
                bool valid=receipt is null&&(proposal.Media!=null?current:CurrentDelta(delta,proposal.ExternalMcp));
                return new{documentId=ReviewDocument(basis.Id,proposal.ExternalMcp&&(valid||applied)),
                    media=proposal.Media?.Links.Single(m=>m.Slot.Id==basis.Id&&m.Slot.Field==basis.Field),resultPin=proposal.Results?.Pins.Single(p=>p.Id==basis.Id&&p.Field==basis.Field),outputSource=proposal.OutputSources?.GetValueOrDefault(basis.Field),target=basis.Id,subject,field=basis.Field,fieldLabel=ReviewFieldLabel(basis.Field,basis.Type),type=basis.Type,version=basis.Version,basisRevision=basis.Revision,before=basis.Before,after=delta.After,
                    current=valid,applied};
            }
            if(proposal.Group is not null)return new{proposal.Task,proposal.Worker,proposal.Helper,mcp=proposal.ExternalMcp,current,review,confirmedRevision=receipt?.Revision,
                complete=receipt?.Changes.Length==proposal.Deltas.Length,proposal.Atomic,proposal.PublicFunction,resultBlocker=current||receipt!=null?null:ResultBlocker(proposal.Results),group=true,deltas=(approve?selection:proposal.Deltas).Select(DescribeDelta).ToArray()};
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
            return new{proposal.Task,proposal.Worker,proposal.Helper,mcp=proposal.ExternalMcp,target=basis.Id,subject,field=basis.Field,
                documentId=ReviewDocument(basis.Id,proposal.ExternalMcp&&(current||receipt!=null)),
                fieldLabel=basis.NodePlan is { } nodePlan?nodePlan.GetProperty("definition").GetProperty("intent").GetString()+" · "+ReviewFieldLabel(basis.Field,basis.Type):ReviewFieldLabel(basis.Field,basis.Type),type=basis.Type,
                version=basis.Version,basisRevision=basis.Revision,before=basis.Before,after=proposal.Delta.After,current,confirmedRevision=receipt?.Revision,review,
                nodeSupport=options.Select(row=>new{target=row.Target.ObjectId,field=row.Target.FieldId,version=row.Before.Version,
                    before=row.Before.Value,subject=Describe(roles[Tokens["writerA"]],row.Target.ObjectId).DisplayName??row.Target.ObjectId.Split("::").Last(),
                    fieldLabel=row.Label,type=row.Type,required=row.Required}).ToArray(),jointBasis=joint is null?null:MixedBasis(joint),
                projection=proposal.Delta.Projection,dependencies=basis.Dependencies?.Select(dep=>new{id=dep.Target.ObjectId,field=dep.Target.FieldId,version=dep.Version,
                    label=labels.GetValueOrDefault(dep.Target.FieldId)??(dep.Target.FieldId.StartsWith("node:",StringComparison.Ordinal)?dep.Target.FieldId["node:".Length..]:dep.Target.FieldId)}).ToArray(),coupled=basis.Dependencies is not null,effect};
        }
    }
    // Human groups use the original independent scalar / complete typed
    // root plans or an exact closed semantic subtree plan. A structural
    // group is never mixed with arbitrary direct writes.
    bool IndependentTableTarget(Session author,RevisionTarget target)=>
        integrated&&(FullRole(author.Role)||ScalarPermission(author.Role,target))&&journal.Contains(target)&&semantic?.TypedTransfer?.Destination(target.ObjectId) is null&&
        descriptors.TryGetValue(target,out var field)&&(field.Type is "int" or "long" or "float" or "double" or "string" or "bool" or "enum" or "reference"||TypedDataCatalog.IsLayoutFixedType(field.Type)||McpReferenceField(author.Role,target)||VisibleList(author.Role,target))&&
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
    string? MixedKind(IEnumerable<TargetBasis> group)=>mixedSave.Kind(group.Select(item=>new RevisionTarget(item.Id,item.Field)));
    bool CurrentMixedTarget(Session author,RevisionTarget target,string kind)
    {
        if(kind==MixedAuthoredSave.PrivateKind&&functions?.PrivateSlots is { } slots&&
            (PrivateOwnerStructure.IsMarker(target)||slots.CanGroupCopy(target,journal.Contains)&&slots.Structure.CanGroupCopy(target)))
        {
            if(!integrated||!FullRole(author.Role)||!author.Role.Write||!CanReceive(author.Role,target)||!blueprints.Available(target,journal)||
                !blueprints.PropertyChangeAllowed(target)||semantic?.BlocksNativeEdit(target)==true||creation?.Lifetime?.Active(target.ObjectId)==false)return false;
            return PrivateOwnerStructure.IsMarker(target)?slots.Structure.Available(target):
                PrivateSlotCopy.Read(target) is { } address&&author.Role.Read.Contains(address.Owner)&&creation?.Lifetime?.Active(address.Owner)!=false&&reservations.Available(target,journal.Contains);
        }
        if(!integrated||!FullRole(author.Role)||!MayWrite(author,target)||!blueprints.Available(target,journal)||
            !blueprints.CompoundAvailable(target,journal.Get)||blueprints.MixedTopologyBlocked(target)||
            creation?.BlockReason(target,journal) is not null||creation?.Available(target,journal)==false)return false;
        if(kind==MixedAuthoredSave.PrivateKind)
            return PrivateSlotCopy.Read(target) is { } address?
                author.Role.Read.Contains(address.Owner)&&functions?.ProviderAvailable(target,journal.Contains)==true&&reservations.Available(target,journal.Contains):
                functions?.PrivateSlots?.OwnerValue(target)==true&&(IndependentTableTarget(author,target)||TableRootTarget(author,target));
        if(kind==MixedAuthoredSave.PrivateGraphKind)
            return mixedSave.PrivateGraph(target)||functions?.PrivateSlots?.OwnerValue(target)==true&&(IndependentTableTarget(author,target)||TableRootTarget(author,target));
        if(kind==MixedAuthoredSave.OwnedKind)
        {
            if(mixedSave.OwnedMarker(target))return typedData!.OwnedTrees!.CanStructure(target.ObjectId);
            if(mixedSave.OwnedSpecializedBody(target))
                return journal.Contains(target)&&descriptors.TryGetValue(target,out var specialized)&&specialized.Type==AuthoredSourceTarget.Type&&specialized.Writable&&
                    targetBodies!.Available(target,journal)&&Basis(target).Length==0&&
                    Affected(target).Select(item=>new RevisionTarget(item.Id,item.Field)).SequenceEqual(targetBodies.Affected(target,journal));
            if(mixedSave.OwnedRelation(target))return journal.Contains(target)&&descriptors.TryGetValue(target,out var relation)&&relation.Type=="bool"&&relation.Writable&&semantic!.CanEditRelation(target);
        }
        if(mixedSave.Body(target))return (kind!=MixedAuthoredSave.SharedBodiesKind||mixedSave.BodyOwner(target) is { } owner&&author.Role.Read.Contains(owner))&&
            journal.Contains(target)&&descriptors.TryGetValue(target,out var field)&&
            field.Type==AuthoredSourceTarget.Type&&field.Writable&&Basis(target).Length==0&&Affected(target).Length==0;
        return kind==MixedAuthoredSave.GraphKind?mixedSave.Graph(target):mixedSave.Data(target)&&TableRootTarget(author,target);
    }
    TargetBasis[] MixedBasis(TargetBasis[] group)
    {
        var keys=group.Select(item=>new RevisionTarget(item.Id,item.Field)).ToHashSet();
        return group.Select(item=>new RevisionTarget(item.Id,item.Field)).SelectMany(target=>Basis(target).Concat(Affected(target)))
            .Where(item=>!keys.Contains(new(item.Id,item.Field))).Distinct()
            .OrderBy(item=>item.Id,StringComparer.Ordinal).ThenBy(item=>item.Field,StringComparer.Ordinal).ToArray();
    }
    // The two virtual declaration-name reservations do not exist in the
    // catalog yet. Only an exact admitted private marker's virtual claims
    // may be announced to a full reader of both feature and owner.
    bool GroupCanReceive(Role role,TargetBasis[] group,RevisionTarget target)
    {
        if(CanReceive(role,target))return true;
        if(CopyGroup(group)&&FullRole(role)&&target.FieldId=="$declaration"&&!journal.Contains(target))
            return group.Any(t=>role.Read.Contains(t.Id)&&ObjectCreationSpec.CopyAddress(new(t.Id,t.Field),journal.Revision,out string name)&&
                (semantic?.CopyMarkerFor(t.Id,name)!=null||creation!.DeclarationKey(new(t.Id,t.Field),name)!=null||
                 creation.LiveButton(new(t.Id,t.Field))&&creation.ButtonReservation(name) is {} ticket&&role.Read.Contains(ticket.ObjectId))&&creation!.Id(name)==target.ObjectId);
        if(MixedKind(group)!=MixedAuthoredSave.PrivateKind||!FullRole(role))return false;
        foreach(var marker in group.Select(item=>new RevisionTarget(item.Id,item.Field)).Where(PrivateSlotCopy.Target))
        {
            if(PrivateSlotCopy.Read(marker) is not { } address||!role.Read.Contains(marker.ObjectId)||!role.Read.Contains(address.Owner))continue;
            // Each never-created reservation/retired archive requires the
            // precise currently authorized marker/owner/module identity.
            if(!journal.Contains(target)&&reservations.Claims(marker).Contains(target)||
                functions?.PrivateSlots?.Record(marker) is {Active:false} archive&&role.Read.Contains(archive.Module)&&functions.ProviderGraphTargets(archive.Name).Contains(target))return true;
        }
        return false;
    }
    bool CurrentMixedGroup(Session author,TargetBasis[] group,TargetBasis[] basis,string kind)=>
        !journal.IsUncertain&&group.Length+basis.Length<=64&&
        group.All(item=>CurrentMixedTarget(author,new(item.Id,item.Field),kind)&&Version(new(item.Id,item.Field))==item.Version)&&
        MixedBasis(group).SequenceEqual(basis)&&basis.All(item=>GroupCanReceive(author.Role,group,new(item.Id,item.Field)));
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    // Read-only, under the same session lock as Save. No candidate from a
    // different project or private editor is accepted as the source.
    internal sealed record TableFillRequest([property:JsonRequired] TargetBasis[] Targets,
        [property:JsonRequired] TargetBasis[] Basis,[property:JsonRequired] string Member,string? Candidate=null);
    IResult TableFillPreview(Session author,TableFillRequest request)
    {
        if(!integrated||!FullRole(author.Role)||!author.Role.Write||typedData is null)return Results.StatusCode(403);
        IResult Refuse()=>Results.Conflict(new{error="같은 선언과 구조, 직접 값, 권한 및 최신 버전을 확인하세요."});
        var roots=request.Targets;
        if(roots is not {Length:>=2 and <=64}||request.Basis is not {Length:>0 and <=64}||
            roots.Length+request.Basis.Length>64||string.IsNullOrEmpty(request.Member)||
            roots.Any(r=>r is null||string.IsNullOrEmpty(r.Id)||r.Field?.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)!=true||
                !CanReceive(author.Role,new(r.Id,r.Field))||!TableRootTarget(author,new(r.Id,r.Field)))||
            !CurrentTableGroup(author,roots,request.Basis))return Refuse();

        var rows=new List<object>();
        string? origin=null,type=null,scalarType=null,memberOrigin=null;
        JsonElement? source=null;
        HashSet<string>? shape=null;
        foreach(var item in roots)
        {
            var root=new RevisionTarget(item.Id,item.Field);
            var entry=typedData.Find(root)!;
            if(item.Field!=roots[0].Field||entry.Contract is not {Kind:"compound",Cardinality:"single"} contract||
                !author.Role.Read.Contains(contract.Origin)||!author.Role.Read.Contains(contract.Type)||
                (origin??=contract.Origin)!=contract.Origin||(type??=contract.Type)!=contract.Type||
                typedData.Visual(entry)?.Members is not {} members||
                members.Values.Any(m=>m.Cardinality!="single"||m.Kind is not ("general" or "reference"))||
                members.GetValueOrDefault(request.Member) is not {} scalar||
                (request.Candidate is null
                    ?scalar is not {Kind:"general",Type:"string" or "bool" or "int" or "long" or "float" or "double"}
                    :scalar.Kind!="reference"||entry.CanInherit||entry.Fallback!=null||!VisibleReference(author.Role,item.Id))||
                (scalarType??=scalar.Type)!=scalar.Type)return Refuse();
            var path=new RevisionTarget(item.Id,TypedDataCatalog.PathPrefix+entry.Field+"/"+request.Member);
            if(typedData.RootTarget(path)!=root||typedData.Find(path) is not {} member||
                !typedData.DataPath(member).SequenceEqual(new[]{entry.Field,request.Member})||
                !author.Role.Read.Contains(member.Contract.Origin)||!MayWrite(author,path))return Refuse();
            var envelope=typedData.Project(root,journal).Value;
            if(!TypedDataCatalog.Local(envelope)||TypedDataCatalog.EffectiveNative(envelope) is not {ValueKind:JsonValueKind.Object} value||
                !value.TryGetProperty(request.Member,out var leaf)||
                !typedData.Valid(path,TypedDataCatalog.Envelope(true,leaf.GetRawText())))return Refuse();
            var props=value.EnumerateObject().ToArray();
            shape??=props.Select(p=>p.Name).ToHashSet(StringComparer.Ordinal);
            if(shape.Count!=props.Length||!shape.SetEquals(props.Select(p=>p.Name))||!shape.IsSubsetOf(members.Keys))return Refuse();
            // Missing paths were rejected above. Keep false, zero and empty
            // strings distinct. Never round a 64-bit value in the browser.
            string before;
            if(request.Candidate is {} candidate)
            {
                if(member.Contract is not {Kind:"reference",Cardinality:"single"}||member.Contract.Type!=scalar.Type||
                    (memberOrigin??=member.Contract.Origin)!=member.Contract.Origin||
                    !author.Role.Read.Contains(scalar.Type)||!ReadableReference(author.Role,path)||
                    leaf.ValueKind!=JsonValueKind.Object||!leaf.TryGetProperty("$ref",out var link)||
                    link.ValueKind!=JsonValueKind.String||link.GetString() is not {} current||
                    !AllowedMemberReference(author.Role,path,current)||!AllowedMemberReference(author.Role,path,candidate))return Refuse();
                before=current;
                source??=JsonSerializer.SerializeToElement(ReferenceValue(candidate));
            }
            else
            {
                before=scalar.Type=="string"?leaf.GetString()!:leaf.GetRawText();
                source??=leaf;
            }
            string? text=null;
            if(!JsonElement.DeepEquals(leaf,source.Value))
            {
                // Preserve the exact scalar tokens (including long integers)
                // and each destination's own references. Require proof that
                // only the chosen leaf would change alongside its owner.
                text="{"+string.Join(",",props.Select(p=>JsonSerializer.Serialize(p.Name)+":"+
                    (p.Name==request.Member?source.Value.GetRawText():p.Value.GetRawText())))+"}";
                var plan=typedData.Plan(root,TypedDataCatalog.Envelope(true,text),journal.Get);
                if(plan is not {Length:2}||plan[1].Target!=path)return Refuse();
            }
            rows.Add(new{item.Id,before,text,scalarType});
        }
        return Results.Json(new{rows});
    }
    // A picker is not a write or a new reference authority. Resolve the
    // exact direct child against the admitted registry and the full current
    // root basis, then ask the existing planner to prove a single-leaf edit.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record MemberReferenceRequest([property:JsonRequired] TargetBasis Target,
        [property:JsonRequired] TargetBasis[] Basis,[property:JsonRequired] string Member,string? Candidate=null,string? Query=null,string? Within=null);
    static Dictionary<string,string> ReferenceValue(string id)=>new(){{"$ref",id}};
    bool AllowedMemberReference(Role role,RevisionTarget path,string id)=>
        typedData!.Find(path)?.Contract is {Kind:"reference"} contract&&Applies(role,id,contract.Type)&&typedData.CapturedObject(id)&&
        typedData.Valid(path,TypedDataCatalog.Envelope(true,JsonSerializer.Serialize(ReferenceValue(id))));
    IResult MemberReferences(Session author,MemberReferenceRequest request)
    {
        var role=author.Role;
        if(!integrated||!FullRole(role)||!role.Write||typedData is null)return Results.StatusCode(403);
        IResult Refuse()=>Results.Conflict(new{error="참조 위치나 대상이 변경되었거나 사용할 수 없습니다."});
        if(request.Within is {} scope&&(scope.Length>512||!ReferenceVisible(role,scope)))return Refuse();
        if(request.Member==""&&request.Target is {Id:{Length:>0},Field:{Length:>0}} list)
            return ListReferences(author,request,new(list.Id,list.Field));
        if(request.Target is not {} item||string.IsNullOrEmpty(item.Id)||
            item.Field?.StartsWith(TypedDataCatalog.Prefix,StringComparison.Ordinal)!=true||
            request.Basis is not {Length:>0 and <64}||string.IsNullOrEmpty(request.Member))return Refuse();
        var root=new RevisionTarget(item.Id,item.Field);
        if(!VisibleReference(role,item.Id)||!CanReceive(role,root)||!TableRootTarget(author,root)||
            !CurrentTableGroup(author,[item],request.Basis)||typedData.Find(root) is not {} entry||
            entry.Contract is not {Kind:"compound",Cardinality:"single"} contract||
            !role.Read.Contains(contract.Origin)||!role.Read.Contains(contract.Type))return Refuse();
        var path=new RevisionTarget(item.Id,TypedDataCatalog.PathPrefix+entry.Field+"/"+request.Member);
        if(!typedData.Related(root).Contains(path)||typedData.Find(path) is not {} leaf||
            !typedData.DataPath(leaf).SequenceEqual(new[]{entry.Field,request.Member})||
            leaf.Contract is not {Kind:"reference",Cardinality:"single"}||!role.Read.Contains(leaf.Contract.Type)||
            !ReadableReference(role,path)||!MayWrite(author,path))return Refuse();
        var envelope=typedData.Project(root,journal).Value;
        if(!TypedDataCatalog.Local(envelope)||TypedDataCatalog.EffectiveNative(envelope) is not {ValueKind:JsonValueKind.Object} value||
            !value.TryGetProperty(request.Member,out var member)||member.ValueKind!=JsonValueKind.Object||
            !member.TryGetProperty("$ref",out var link)||link.ValueKind!=JsonValueKind.String)return Refuse();

        bool Allowed(string id)=>AllowedMemberReference(role,path,id);
        string current=link.GetString()!;
        bool InScope(string id)=>request.Within==null||ReferenceAncestors(role,id).Contains(request.Within);
        if(!Allowed(current))return Refuse();
        if(request.Candidate is {} id)
        {
            if(!Allowed(id)||!InScope(id))return Refuse();
            string? text=null;
            if(current!=id)
            {
                text="{"+string.Join(",",value.EnumerateObject().Select(p=>JsonSerializer.Serialize(p.Name)+":"+
                    (p.Name==request.Member?JsonSerializer.Serialize(ReferenceValue(id)):p.Value.GetRawText())))+"}";
                if(typedData.Plan(root,TypedDataCatalog.Envelope(true,text),journal.Get) is not {Length:2} plan||
                    plan[1].Target!=path)return Refuse();
            }
            return Results.Json(new{id,current,text});
        }
        var options=new List<object>();
        var identities=new List<string>();
        foreach(string candidate in role.Read.Order(StringComparer.Ordinal))
        {
            if(!Allowed(candidate))continue;
            if(options.Count>=512)return Results.Json(new{error="후보가 너무 많습니다. 기존 속성 입력을 사용하세요."},statusCode:413);
            identities.Add(candidate);
            options.Add(new{id=candidate,name=Describe(role,candidate).DisplayName,within=InScope(candidate)});
        }
        return Results.Json(new{current,options,scopes=ReferenceScopes(role,identities)});
    }

    internal sealed record MixedBasisRequest([property:JsonRequired] TargetBasis[] Targets);
    IResult MixedSaveBasis(Session author,MixedBasisRequest request)
    {
        if(!integrated||!FullRole(author.Role)||!author.Role.Write)return Results.StatusCode(403);
        var group=request.Targets;
        if(group is not {Length:>=2}||group.Length>PrivateSlotCopy.MaxMixedCopies+1||group.Any(item=>item is null)||
            MixedKind(group) is not { } kind||group.Length>8&&kind!=MixedAuthoredSave.PrivateKind)
            return Results.Conflict(new{error="Exact supported native group required; all drafts retained",code="mixed_save_scope"});
        // Distinguish an exact target's availability from a stale supplied
        // version. The full target/permission guard runs first. Never reveal
        // another target, its value, identity, or current version in errors.
        for(int i=0;i<group.Length;i++)
        {
            var item=group[i];var target=new RevisionTarget(item.Id,item.Field);
            if(!CurrentMixedTarget(author,target,kind))
                return Results.Conflict(new{error="Selected native target unavailable; all drafts retained",code="mixed_save_target",nativeCode=i});
            if(Version(target)!=item.Version)
                return Results.Conflict(new{error="Confirmed target version changed; all drafts retained",code="stale_revision",nativeCode=i});
        }
        var basis=MixedBasis(group);
        if(!CurrentMixedGroup(author,group,basis,kind))return Results.Conflict(new{error="Mixed dependency basis unavailable",code="stale_revision"});
        return Results.Json(new{targets=group,basis,kind});
    }
    bool TableGroupRoot(TargetBasis[] group)=>group.Any(item=>typedData?.IsGroup(new(item.Id,item.Field))==true);
    TargetBasis[] TableGroupBasis(TargetBasis[] group)=>MixedKind(group) is not null?MixedBasis(group):group.Where(item=>typedData?.IsGroup(new(item.Id,item.Field))==true)
        .SelectMany(item=>Basis(new(item.Id,item.Field))).ToArray();
    bool CurrentTableTarget(Session author,RevisionTarget target,bool containsRoot)=>
        !containsRoot&&integrated&&ProjectedValue(author.Role,target)?
            CanReceive(author.Role,target)&&MayWrite(author,target)&&Basis(target).Length==0&&Affected(target).Length==0:
        presentation.LanguageMetadata(target)?
        !containsRoot&&integrated&&WidgetOwner(author.Role)&&MayWrite(author,target)&&CanReceive(author.Role,target):
        typedData?.IsGroup(target)==true?
        TableRootTarget(author,target):IndependentTableTarget(author,target)&&(!containsRoot||typedData?.MixedScalar(target)==true);
    object NativeGroupPresence(Session session,string id)
    {
        var target=new RevisionTarget(id,SemanticDeclarationCreation.Presence);
        var saved=journal.Contains(target)?journal.Get(target):new RevisionValue(0,JsonSerializer.SerializeToElement(true));
        return new{saved.Version,saved.Value,type="bool",canWrite=session.Role.Write&&semantic!.NativeRoot(id),graph=(object?)null};
    }
    bool StructuralTargets(TargetBasis[] group)=>SemanticDeclarationCreation.GroupShape(group.Select(item=>new RevisionTarget(item.Id,item.Field)));
    GroupUndoPlan? StructuralPlan(Session author,string root,string? additional=null)
    {
        if(journal.IsUncertain||!integrated||!FullRole(author.Role)||!author.Role.Write||semantic is null)return null;
        string? typedPack=additional?.StartsWith("pack:",StringComparison.Ordinal)==true?additional[5..]:null;
        if(semantic.TypedTransfer?.Current(root,typedPack) is { } typed&&(typed.Move?typedPack is not null:additional is null||typedPack is not null))
        {
            if(!typed.Move&&typed.Author!=author.Role.Name)return null;
            var keys=TypedPackTransfer.Targets(typed.Plan);
            var typedTargets=keys.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,Version(t))).ToArray();
            var typedBasis=keys.SelectMany(Affected).Where(item=>!keys.Contains(new(item.Id,item.Field))).Distinct()
                .OrderBy(item=>item.Id,StringComparer.Ordinal).ThenBy(item=>item.Field,StringComparer.Ordinal).ToArray();
            if(typedTargets.Length+typedBasis.Length>64||typedTargets.Concat(typedBasis).Any(t=>!CanReceive(author.Role,new(t.Id,t.Field))))return null;
            return new(typedTargets,typedBasis,keys.Select(t=>new RevisionChange(t,Version(t),JsonSerializer.SerializeToElement(typed.Move))).ToArray());
        }
        if(typedPack is not null||semantic.TypedTransfer?.Active is not null)return null;
        var transfer=additional is null?semantic.TransferInverse(root,key=>journal.Contains(key)?journal.Get(key):null):null;
        if(transfer is { } moved&&moved.Author==author.Role.Name)
        {
            var group=moved.Targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,Version(t))).ToArray();
            var extra=moved.Targets.SelectMany(Affected).Where(item=>!moved.Targets.Contains(new(item.Id,item.Field))).Distinct().OrderBy(item=>item.Id,StringComparer.Ordinal).ThenBy(item=>item.Field,StringComparer.Ordinal).ToArray();
            if(group.Length+extra.Length>64||group.Concat(extra).Any(t=>!CanReceive(author.Role,new(t.Id,t.Field))))return null;
            return new(group,extra,moved.Targets.Zip(moved.Values).Select(pair=>new RevisionChange(pair.First,Version(pair.First),JsonSerializer.SerializeToElement(pair.Second))).ToArray());
        }
        if((additional is null?semantic.BundlePlan(root):semantic.CombinedBundle(root,additional)) is not { } plan||plan.Restore&&plan.Author!=author.Role.Name)return null;
        var scope=plan.Targets.ToHashSet();
        var targets=plan.Targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,Version(t))).ToArray();
        var basis=plan.Targets.Where(t=>t.FieldId==SemanticDeclarationCreation.Presence)
            .SelectMany(t=>Affected(t)).Where(item=>!scope.Contains(new(item.Id,item.Field))).Distinct()
            .OrderBy(item=>item.Id,StringComparer.Ordinal).ThenBy(item=>item.Field,StringComparer.Ordinal).ToArray();
        if(targets.Length+basis.Length>64||targets.Concat(basis).Any(t=>!CanReceive(author.Role,new(t.Id,t.Field))))return null;
        return new(targets,basis,plan.Targets.Select(t=>new RevisionChange(t,Version(t),JsonSerializer.SerializeToElement(plan.Restore))).ToArray());
    }
    GroupUndoPlan? StructuralPlanForTargets(Session author,TargetBasis[] group)
    {
        if(group.Length<2)return null;
        if(TypedPackTransfer.IsTarget(new(group[0].Id,group[0].Field)))
            return StructuralPlan(author,group[0].Id,"pack:"+TypedPackTransfer.Pack(new(group[0].Id,group[0].Field))) is { } typed&&typed.Targets.SequenceEqual(group)?typed:null;
        if(StructuralPlan(author,group[0].Id) is not { } first)return null;
        if(first.Targets.SequenceEqual(group))return first;
        if(semantic?.AdditionalRoots(group.Select(item=>new RevisionTarget(item.Id,item.Field)).ToArray()) is not { } roots)return null;
        var combined=StructuralPlan(author,group[0].Id,roots);
        return combined is not null&&combined.Targets.SequenceEqual(group)?combined:null;
    }
    IResult SemanticGroupPlan(Session author,string id,string? also=null)
    {
        if(!FullRole(author.Role)||!author.Role.Write||!author.Role.Read.Contains(id)||also is not null&&!also.StartsWith("pack:",StringComparison.Ordinal)&&also.Split(',').Any(id=>!author.Role.Read.Contains(id)))return Results.StatusCode(403);
        // Undo is discoverable on the destination schema and the archived
        // original. The actual group is always keyed by its original
        // admitted root, never by a separately writable alias.
        if(semantic?.TypedTransfer is { } typed&&typed.Source(id) is { } original)
        {
            if(typed.Active?.Plan.Root!=original||!author.Role.Read.Contains(original)||also is not null)return Results.Conflict(new{error="Exact typed transfer root required"});
            id=original;
        }
        if(StructuralPlan(author,id,also) is not { } plan)
        {
            if(also is not null)return Results.Conflict(new{error="No exact disjoint eligible native declaration groups",code="semantic_dependency"});
            if(semantic?.TransferUndoAvailable(id)==true)
                return Results.Conflict(new{error="Pack transfer Undo requires the original author, unchanged destination and closed dependency proof",code="pack_transfer_undo_dependency"});
            if(semantic?.NativeBlocker(id) is { } blocked)
            {
                var visible=blocked.Ids.Where(author.Role.Read.Contains).ToArray();
                string names=string.Join(", ",visible.Take(16).Select(subject=>Describe(author.Role,subject).DisplayName??subject.Split("::")[^1]));
                string reason=blocked.Code switch
                {
                    "native_active_view"=>"Confirmed View still uses a member",
                    "native_view_binding"=>"A captured View was independently rebound or retired; exact group membership differs",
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
        return Results.Json(new{targets=plan.Targets,basis=plan.Basis,undoRevision=StructuralUndoRevision(id),typedPack=plan.Targets.FirstOrDefault()?.Field.StartsWith(TypedPackTransfer.Prefix,StringComparison.Ordinal)==true?TypedPackTransfer.Pack(new(plan.Targets[0].Id,plan.Targets[0].Field)):null,
            values=plan.Inverse.Select(c=>c.Value).ToArray()});
    }
    long? StructuralUndoRevision(string id)=>semantic?.TypedTransfer?.Active is { } typed&&typed.Plan.Root==id?typed.Revision:
        semantic?.TransferInverse(id,key=>journal.Contains(key)?journal.Get(key):null)?.Revision??semantic?.BundlePlan(id)?.UndoRevision;
    bool CurrentTableGroup(Session author,TargetBasis[] group,TargetBasis[] basis)=>
        group is [{Field:FunctionCreation.Rewire},..]?CurrentFlowBundle(author,group,basis):
        PicturePair(group)?!journal.IsUncertain&&basis.Length==0&&PicturePairAccess(author,group[0].Id)&&
            group.All(t=>journal.Get(new(t.Id,t.Field)).Version==t.Version):
        LinkGroup(group)?CurrentLink(author,group,basis):
        CopyGroup(group)?CopyPlan(author,group) is {} copies&&copies.Basis.SequenceEqual(basis):
        PinGroup(group)?CurrentPinGroup(author,group,basis):
        NodeGroup(group)?CurrentNodeGroup(author,group,basis):
        MixedKind(group) is { } mixed?CurrentMixedGroup(author,group,basis,mixed):
        StructuralTargets(group)?StructuralPlanForTargets(author,group) is { } structural&&structural.Targets.SequenceEqual(group)&&structural.Basis.SequenceEqual(basis):
        !journal.IsUncertain&&group.Length+basis.Length<=64&&
        (!group.Any(i=>presentation.LanguageMetadata(new(i.Id,i.Field)))||group.All(i=>presentation.LanguageTarget(new(i.Id,i.Field))))&&
        (!TableGroupRoot(group)||group.Select(item=>item.Id).Distinct(StringComparer.Ordinal).Count()==group.Length)&&
        group.All(item=>CurrentTableTarget(author,new(item.Id,item.Field),TableGroupRoot(group))&&Version(new(item.Id,item.Field))==item.Version)&&
        TableGroupBasis(group).SequenceEqual(basis)&&
        group.Concat(basis).Select(item=>new RevisionTarget(item.Id,item.Field)).Distinct().Count()==group.Length+basis.Length;
    // Exact journal plans contain root and its derived member changes.
    // Exclude only those known derived members, retaining direct fields.
    RevisionChange[] TablePrimaryChanges(RevisionChange[] changes)
    {
        if(changes.Length>2&&functions?.IsRewire(changes[0].Target)==true)return [..functions.FlowPairs(changes).Select(p=>p.Command),..changes.Skip(functions.FlowPairs(changes).Count()*2)];
        if(creation?.InlineCreate(changes)==true)
            return [changes[^2],changes[0] with{BaseVersion=changes[^1].BaseVersion}];
        if(ObjectCreationSpec.InlineInverse(changes))return changes;
        if(ObjectCreationSpec.CopyTarget(changes[0].Target))return changes.TakeWhile(c=>ObjectCreationSpec.CopyTarget(c.Target)).ToArray();
        if(functions?.PrivateSlots is { } privateSlots&&PrivateSlotCopy.Target(changes[0].Target))
        {
            var primary=privateSlots.Primary(changes.Select(change=>change.Target));
            if(privateSlots.MixedPrimary(primary))return primary.Select(key=>changes.Single(change=>change.Target==key)).ToArray();
        }
        var primaryKeys=mixedSave.Primary(changes.Select(change=>change.Target));
        if(mixedSave.Kind(primaryKeys) is MixedAuthoredSave.PrivateGraphKind or MixedAuthoredSave.OwnedKind)
            return primaryKeys.Select(key=>changes.Single(change=>change.Target==key)).ToArray();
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
        if(FlowInverse(author,revision) is {} flow)return flow;
        if(author.Role.AllowedWrites!=null)return LimitedInverse(author,revision);
        if(!integrated||!FullRole(author.Role)||!author.Role.Write||journal.IsUncertain||revision<1)return null;
        if(LinkUndo(author,revision) is {} linked)return linked;
        if(RemovalUndo(author.Role)==revision)return CopyPlan(author,creation!.LastRemoval!.Targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,1)).ToArray());
        if(CopyUndo(author.Role)==revision)return CopyPlan(author,creation!.LastCopy!.Targets.Select(t=>new TargetBasis(t.ObjectId,t.FieldId,1)).ToArray());
        // Unlike a table inverse, a retired structural subtree has an
        // exact live archive index reconstructed from its accepted frame.
        // Its members cannot be independently restored or edited.
        if(semantic?.UndoRoot(revision) is { } root)
            return StructuralPlan(author,root);
        var history=journal.RetainedHistorySince(revision);
        if(history is null||history.Length==0||history[0].Revision!=revision||history[^1].Revision!=journal.Revision)return null;
        var entry=history[0];
        if(entry?.WorkerOrigin?.HumanSupport is not null&&entry.Author==author.Role.Name)
            return NodeInverse(author,revision,entry.Changes[0].Target);
        if(entry is null||entry.Author!=author.Role.Name)return null;
        // Immutable declarations remain available to subsequent consumers.
        // Undo restores precisely the adopted edges, never deletes the symbol.
        if(AdoptionHistory(entry))entry=entry with{Changes=entry.Changes.Skip(4).ToArray()};
        bool calls=(entry.WorkerOrigin is null||entry.WorkerOrigin.Helper=="local-mcp")&&entry.Changes.All(c=>WidgetEdit(c.Target))&&WidgetOwner(author.Role);
        calls|=(entry.WorkerOrigin is null or {Helper:"local-mcp"})&&entry.Changes.All(c=>presentation.LanguageWrite(c.Target))&&WidgetOwner(author.Role);
        calls|=MediaHistory(entry)&&WidgetOwner(author.Role);
        if(entry.WorkerOrigin is null or {Helper:"local-mcp"}&&
            PinGroup(entry.Changes.Select(c=>new TargetBasis(c.Target.ObjectId,c.Target.FieldId,c.After.Version)).ToArray()))
            return PinInverse(author,entry.Changes,history);
        if(!calls&&!AssignedGroup(entry)&&(entry.WorkerOrigin is not null||entry.Changes.Length is <2 or >64))return null;
        var old=entry.Changes.ToDictionary(change=>change.Target);
        if(functions?.PrivateSlots is { } privateSlots&&PrivateSlotCopy.Read(entry.Changes[0].Target) is { } address)
        {
            var primary=privateSlots.Primary(entry.Changes.Select(change=>change.Target));
            if(!privateSlots.MixedPrimary(primary))return null;
            if(PrivateOwnerStructure.IsMarker(primary[^1]))
            {
                var current=privateSlots.Structure.Record(primary[^1].ObjectId);
                if(current is null||current.Marker!=primary[^1]||current.Version!=old[primary[^1]].After.Version)return null;
                var wideInverse=new List<RevisionChange>();
                foreach(var marker in primary[..^1])
                {
                    if(PrivateSlotCopy.Read(marker) is not { } slotAddress||privateSlots.Record(marker) is not { } record||
                        record.Version!=old[marker].After.Version||journal.Get(marker).Version!=record.Version)return null;
                    wideInverse.Add(new(marker,record.Version,JsonSerializer.SerializeToElement(new{name=slotAddress.Local,owner=slotAddress.Owner,undo=record.Version})));
                }
                wideInverse.Add(new(current.Marker,current.Version,JsonSerializer.SerializeToElement(new{op="undo",revision=current.Version})));
                var wideTargets=primary.Select(key=>new TargetBasis(key.ObjectId,key.FieldId,Version(key))).ToArray();
                var wideBasis=MixedBasis(wideTargets);
                if(!CurrentMixedGroup(author,wideTargets,wideBasis,MixedAuthoredSave.PrivateKind)||
                    privateSlots.PlanStructure(wideInverse.ToArray(),key=>journal.Contains(key)?journal.Get(key):null) is null)return null;
                return new(wideTargets,wideBasis,wideInverse.ToArray());
            }
            var owner=old[primary[^1]];var ownerMembers=typedData!.IsGroup(owner.Target)?typedData.Related(owner.Target).Append(owner.Target).ToHashSet():new HashSet<RevisionTarget>{owner.Target};
            if(owner.Before is null||entry.Changes.Where(change=>ownerMembers.Contains(change.Target)).Any(change=>change.Before is null||
                journal.Get(change.Target).Version!=change.After.Version||!JsonElement.DeepEquals(journal.Get(change.Target).Value,change.After.Value))||
                history.Skip(1).Any(item=>item.Changes.Any(change=>ownerMembers.Contains(change.Target))))return null;
            var inverse=new List<RevisionChange>();
            foreach(var marker in primary[..^1])
            {
                if(PrivateSlotCopy.Read(marker) is not { } slotAddress||privateSlots.Record(marker) is not { } record||
                    record.Version!=old[marker].After.Version||journal.Get(marker).Version!=record.Version)return null;
                var command=JsonSerializer.SerializeToElement(new{name=slotAddress.Local,owner=slotAddress.Owner,undo=record.Version});
                if(privateSlots.Plan(marker,command,key=>journal.Contains(key)?journal.Get(key):null) is null)return null;
                inverse.Add(new(marker,record.Version,command));
            }
            var privateTargets=primary.Select(key=>new TargetBasis(key.ObjectId,key.FieldId,Version(key))).ToArray();
            var privateBasis=MixedBasis(privateTargets);
            if(!CurrentMixedGroup(author,privateTargets,privateBasis,MixedAuthoredSave.PrivateKind))return null;
            var value=typedData.IsGroup(owner.Target)?typedData.ProjectTransport(owner.Target,key=>old.TryGetValue(key,out var prior)?prior.Before!.Value:journal.Get(key).Value):owner.Before.Value;
            return new(privateTargets,privateBasis,[..inverse,new(owner.Target,owner.After.Version,value)]);
        }
        var privateGraphKeys=mixedSave.Primary(entry.Changes.Select(change=>change.Target));
        if(mixedSave.Kind(privateGraphKeys)==MixedAuthoredSave.OwnedKind)
        {
            var marker=old[privateGraphKeys[0]];
            if(Version(marker.Target)!=marker.After.Version||!journal.Contains(marker.Target)||
                !JsonElement.DeepEquals(journal.Get(marker.Target).Value,marker.After.Value))return null;
            var tail=privateGraphKeys.Skip(1).Select(key=>old[key]).ToArray();
            if(tail.Any(change=>change.Before is null||journal.Get(change.Target).Version!=change.After.Version||
                !JsonElement.DeepEquals(journal.Get(change.Target).Value,change.After.Value)))return null;
            var command=JsonSerializer.SerializeToElement(new{op="undo",revision=marker.After.Version});
            // The existing native archive validates every active derived
            // root/member version. A later independent member edit cannot
            // be overwritten by a group inverse.
            if(typedData!.OwnedTrees!.Plan(marker.Target,command,key=>journal.Contains(key)?journal.Get(key):null) is null)return null;
            var ownedTargets=privateGraphKeys.Select(key=>new TargetBasis(key.ObjectId,key.FieldId,Version(key))).ToArray();
            var ownedBasis=MixedBasis(ownedTargets);
            if(!CurrentMixedGroup(author,ownedTargets,ownedBasis,MixedAuthoredSave.OwnedKind)||
                tail.Any(change=>mixedSave.OwnedRelation(change.Target)&&!semantic!.ValidMetadata(change.Target,change.Before!.Value)||
                    mixedSave.OwnedBody(change.Target)&&!MixedAuthoredSave.LiteralBody(change.Before!.Value)))return null;
            return new(ownedTargets,ownedBasis,[new(marker.Target,marker.After.Version,command),..tail.Select(change=>new RevisionChange(change.Target,change.After.Version,change.Before!.Value))]);
        }
        if(mixedSave.Kind(privateGraphKeys)==MixedAuthoredSave.PrivateGraphKind&&mixedSave.PrivateInsertion(privateGraphKeys[0]))
        {
            var marker=old[privateGraphKeys[0]];var owner=old[privateGraphKeys[1]];
            if(blueprints.Find(marker.Target) is not {IsCompound:true} inserted||Version(marker.Target)!=marker.After.Version||
                !JsonElement.DeepEquals(journal.Get(marker.Target).Value,marker.After.Value)||owner.Before is null)return null;
            var presence=new RevisionTarget(marker.Target.ObjectId,"cell:presence:"+inserted.Key);
            // The first inverse can hide only the still-present, untouched
            // inserted compound. Its latest child source remains archived.
            if(Version(presence)!=0||blueprints.FindCell(presence) is not {IsCompound:true})return null;
            var ownerKeys=typedData!.IsGroup(owner.Target)?typedData.Related(owner.Target).Append(owner.Target).ToHashSet():new HashSet<RevisionTarget>{owner.Target};
            if(entry.Changes.Where(change=>ownerKeys.Contains(change.Target)).Any(change=>change.Before is null||journal.Get(change.Target).Version!=change.After.Version||
                !JsonElement.DeepEquals(journal.Get(change.Target).Value,change.After.Value))||history.Skip(1).Any(item=>item.Changes.Any(change=>ownerKeys.Contains(change.Target))))return null;
            var graphTargets=new[]{new TargetBasis(presence.ObjectId,presence.FieldId,0),new TargetBasis(owner.Target.ObjectId,owner.Target.FieldId,owner.After.Version)};
            var graphBasis=MixedBasis(graphTargets);
            var remove=JsonSerializer.SerializeToElement(false);
            if(!CurrentMixedGroup(author,graphTargets,graphBasis,MixedAuthoredSave.PrivateGraphKind)||mixedSave.PlanGraph(presence,remove,journal) is null)return null;
            var priorData=typedData.IsGroup(owner.Target)?typedData.ProjectTransport(owner.Target,key=>old.TryGetValue(key,out var prior)?prior.Before!.Value:journal.Get(key).Value):owner.Before.Value;
            return new(graphTargets,graphBasis,[new(presence,0,remove),new(owner.Target,owner.After.Version,priorData)]);
        }
        bool roots=entry.Changes.Any(change=>typedData?.IsGroup(change.Target)==true);
        var members=entry.Changes.Where(change=>typedData?.IsGroup(change.Target)==true)
            .SelectMany(change=>typedData!.Related(change.Target)).ToHashSet();
        var selected=entry.Changes.Where(change=>!members.Contains(change.Target)).ToArray();
        if(selected.Length<2&&!calls)return null;
        string? mixedKind=mixedSave.Kind(selected.Select(change=>change.Target));
        if(entry.Changes.Any(change=>change.Before is null&&!presentation.LanguageMetadata(change.Target)&&(mixedKind!=MixedAuthoredSave.GraphKind&&mixedKind!=MixedAuthoredSave.PrivateGraphKind||mixedSave.Previous(change) is null)))return null;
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
        return new(targets,basis,selected.Select(change=>new RevisionChange(change.Target,change.After.Version,change.Before?.Value??(presentation.LanguageMetadata(change.Target)?presentation.InitialStyle(change.Target):mixedSave.Previous(change)!.Value))).ToArray());
    }
    IResult ReceiverEditor(Session session,string id)
    {
        if(!MenuOwner(session.Role)||journal.IsUncertain||!ActiveEntry(session.Role,id))
            return Results.StatusCode(403);
        return ReferenceAuthoring(session.Role,id,false) is {} contract
            ? Results.Json(contract) : Results.Conflict(new{error="현재 객체에는 승인된 직접 속성과 수신자 생성 계약이 필요합니다."});
    }
    IResult TableUndo(Session author,long revision)
    {
        if((!FullRole(author.Role)&&author.Role.AllowedWrites==null)||!author.Role.Write)return Results.StatusCode(403);
        if(UndoPlan(author,revision) is not { } plan)return Results.Conflict(new{error="Confirmed group or exact inverse basis unavailable",code="undo_stale"});
        return Results.Json(new{revision,targets=plan.Targets,basis=plan.Basis,
            values=plan.Inverse.Select(change=>change.Value).ToArray()});
    }
    IResult ProposeTableGroup(Session author,ProposeRequest input)
    {
        var group=input.SaveGroup!;
        if(group.Length is <1 or >64||input.Basis?.Length>64||
            group.Any(item=>item is null)||group[0]!=new TargetBasis(input.Id,input.Field,input.Version)||
            group.Select(item=>new RevisionTarget(item.Id,item.Field)).Distinct().Count()!=group.Length)
            return Results.BadRequest(new{error="Exact independent group required"});
        if(PicturePair(group)&&(!PicturePairAccess(author,group[0].Id)||input.WorkerReview!=null||input.Negotiation!=null))return Results.StatusCode(403);
        if(LinkGroup(group)&&(!LinkAccess(author.Role)||input.WorkerReview!=null||input.Negotiation!=null||
            (group[1].Field=="$schema-state")!=(input.UndoRevision!=null)))return Results.StatusCode(403);
        if(input.WorkerReview==null&&input.UndoRevision==null&&input.WidgetRevision==null&&group.Any(t=>GameDisplay(Key(t))))return Results.BadRequest();
        if(input.WidgetRevision is {} revision&&(revision!=journal.Revision||!WidgetOwner(author.Role)||!group.Any(t=>WidgetEdit(Key(t)))))
            return Results.Conflict(new{error="화면 명세가 변경되었습니다. 입력과 결과를 다시 확인하세요.",code="stale_revision"});
        if(group.Length==1&&!((input.WorkerReview!=null||input.UndoRevision!=null)&&presentation.LanguageWrite(Key(group[0])))&&!CopyGroup(group)&&!((input.UndoRevision!=null||input.WorkerReview!=null)&&DirectMedia(Key(group[0])))&&!(WidgetEdit(Key(group[0]))&&(input.WorkerReview!=null||input.UndoRevision!=null||input.WidgetRevision!=null))||CopyGroup(group)&&(input.WorkerReview!=null||input.Negotiation!=null||(group[0].Version==1)!=(input.UndoRevision!=null)))
            return Results.BadRequest(new{error="Exact copy operation required"});
        var basis=input.Basis??[];
        WorkerScalarReview? review=null;
        if(NodeGroup(group))
        {
            if(input.Negotiation is not null||(input.UndoRevision is null?
                input.WorkerReview is null||!workerReviews.TryGetValue(input.WorkerReview,out review)||!ReviewedNodeGroup(review,group):
                input.WorkerReview is not null))
                return Results.Conflict(new{error="Exact assigned cell and reviewed support required"});
        }
        else if(input.WorkerReview is not null&&
            (author.Role.Name!="owner"||author.Role.Participant||input.UndoRevision is not null||input.Negotiation is not null||
             !workerReviews.TryGetValue(input.WorkerReview,out review)||review.Proposal.Native is not {Kind:"script-batch" or "remove-group" or "widget-call" or "composition-batch" or "language"} native||
             !NativeReviewActive(review)||!native.Targets.SequenceEqual(group)||!native.Basis.SequenceEqual(basis)))
            return Results.Conflict(new{error="Exact reviewed native group required"});
        if(input.UndoRevision is { } undo&&(UndoPlan(author,undo) is not { } inverse||
            !inverse.Targets.SequenceEqual(group)||!inverse.Basis.SequenceEqual(basis)))
            return Results.Conflict(new{error="Confirmed group or exact inverse basis unavailable",code="undo_stale"});
        if(!CurrentTableGroup(author,group,basis))return Results.Conflict(new{error="Unavailable/stale group dependency; all drafts retained",code="stale_revision"});
        if(StructuralTargets(group)&&StructuralUndoRevision(group[0].Id)!=input.UndoRevision)
            return Results.Conflict(new{error="Exact structural inverse required",code="undo_stale"});
        var keys=group.Concat(basis).Select(item=>new RevisionTarget(item.Id,item.Field)).ToArray();
        if(keys.Any(key=>pending.ContainsKey(key)||pending.Keys.Any(other=>Related(other).Contains(key)||
                creation?.Overlaps(key,other)==true||reservations.Overlaps(key,other)||functions?.Overlaps(key,other)==true||semantic?.Overlaps(key,other)==true)||
                proposals.Values.Any(other=>other.Affected.Any(item=>item.Id==key.ObjectId&&item.Field==key.FieldId))))
            return Results.Conflict(new{error="Active target conflict",code="active_target_conflict"});
        // Authorized partial readers receive only their post-commit changes;
        // a partial writer cannot negotiate a group without disclosing IDs.
        if(sessions.Values.Any(s=>s.Role.Write&&keys.Any(key=>CanReceive(s.Role,key)&&MayWrite(s,key))&&
                !GroupVoter(s,group,basis)))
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
            sessions.Values.Where(s=>s!=author&&GroupVoter(s,group,basis)),
            basis,group.Skip(1).ToArray(),workerReview:review,saveGroup:group,undoRevision:input.UndoRevision,negotiationId:handoff?.Id){WidgetRevision=input.WidgetRevision};
        proposals.Add(p.Id,p);foreach(var key in keys)pending.Add(key,p.Id);
        if(handoff is not null){ArchiveNegotiation(handoff,p.Id);handoff.State="proposed";NotifyNegotiation(handoff);}
        foreach(var recipient in Viewers(p).Where(s=>s!=author))
            EmitProposal(recipient,p,Metadata(p,"proposal",p.Awaiting.Contains(recipient.Id)));
        if(p.Awaiting.Count==0)Ready(p);
        return Results.Json(new{proposal=p.Id,ready=p.Awaiting.Count==0});
    }
    // The journal identity stays canonical across move/Undo. Only the
    // currently advertised destination is a public writable scalar handle.
    bool AliasWrite(Session author,string alias,string field,out string source)
    {
        source="";
        if(semantic?.TypedTransfer is not { } typed||typed.Source(alias) is not { } original||
            !FullRole(author.Role)||!author.Role.Read.Contains(alias)||!typed.Safe(new(original,field)))return false;
        source=original;return MayWrite(author,new(source,field));
    }
    IResult Propose(Session author,ProposeRequest input)
    {
        if(author.Role.Participant&&input.Field==FunctionCreation.Rewire&&(input.WorkerReview!=null||input.Basis is {Length:>0}||input.SaveGroup is {} flow&&!FlowBundle(author.Role,flow,input.Basis)||input.Negotiation!=null))return Results.StatusCode(403);
        if(author.Role.AllowedWrites!=null&&(input.Basis is {Length:>0}||input.SaveGroup is {} bundle&&!LimitedGroup(author.Role,bundle,input.Basis)||
            input.WidgetRevision!=null||input.WorkerReview!=null||
            input.OwnershipRevision!=null||input.Negotiation!=null||input.ArchiveBasis!=null||!ScalarPermission(author.Role,new(input.Id,input.Field))&&!PeerEdit(author.Role,new(input.Id,input.Field))))
            return Results.StatusCode(403);
        if(input.ArchiveBasis is not null&&(input.SaveGroup is not null||input.WorkerReview is not null||
            input.OwnershipRevision is not null||input.Negotiation is not null))return Results.BadRequest();
        if(input.SaveGroup==null&&(input.WidgetRevision!=null||GameDisplay(new(input.Id,input.Field))))return Results.BadRequest();
        if(input.SaveGroup is not null)return input.OwnershipRevision is null?ProposeTableGroup(author,input):Results.BadRequest(new{error="Unexpected ownership revision"});
        if(input.UndoRevision is not null)return Results.BadRequest(new{error="Undo requires a native group"});
        if(semantic?.TypedTransfer?.Source(input.Id) is not null)
        {
            if(input.WorkerReview is not null||input.Basis is {Length:>0}||!AliasWrite(author,input.Id,input.Field,out var source))return Results.StatusCode(403);
            if(input.OwnershipRevision!=semantic.TypedTransfer!.Active!.Revision)
                return Results.Conflict(new{error="Stale ownership revision",code="stale_revision"});
            input=input with{Id=source,OwnershipRevision=null};
        }
        else if(semantic?.TypedTransfer?.MovedSchema(new(input.Id,input.Field)) is { } movedSchema)
        {
            if(!FullRole(author.Role)||!author.Role.Write||!author.Role.Read.Contains(movedSchema)||input.WorkerReview is not null)
                return Results.StatusCode(403);
            if(input.OwnershipRevision!=semantic.TypedTransfer.Active!.Revision)
                return Results.Conflict(new{error="Stale ownership revision",code="stale_revision"});
            input=input with{OwnershipRevision=null};
        }
        else if(input.OwnershipRevision is not null)return Results.BadRequest(new{error="Unexpected ownership revision"});
        else if(semantic?.TypedTransfer?.Destination(input.Id) is not null)return author.Role.Write&&CanReceive(author.Role,new(input.Id,input.Field))?Results.Conflict(new{error="Use current destination",code="transferred_target"}):Results.StatusCode(403);
        var target=new RevisionTarget(input.Id,input.Field);
        if(target.FieldId==SemanticDeclarationCreation.Presence&&WidgetOwner(author.Role)&&CanReceive(author.Role,target)&&Widgets!.ContainsLanguage(target.ObjectId))
            return Results.Conflict(new{error=DefinitionProtection(target.ObjectId),code="protected_definition"});
        if(author.Role.Write&&CanReceive(author.Role,target)&&target.FieldId==SemanticDeclarationCreation.Presence&&(semantic?.GroupedRetired(target.ObjectId)==true||semantic?.NativeMember(target.ObjectId)==true))
            return Results.Conflict(new{error="Use the exact native declaration group command from its root",code="semantic_group_restore"});
        if(author.Role.Write&&CanReceive(author.Role,target)&&semantic?.BlocksNativeEdit(target)==true)
            return Results.Conflict(new{error="Restore the complete native declaration group before editing",code="semantic_group_restore"});
        if(author.Role.Write&&CanReceive(author.Role,target)&&!blueprints.PropertyChangeAllowed(target))
            return Results.Conflict(new{error="Native property contract requires explicit dependency migration; current inputs retained",code="property_contract_migration_required"});
        if(!MayWrite(author,target))return Results.StatusCode(403);
        if(journal.IsUncertain)
            return Results.Conflict(new {error="Journal blocked; restart required",code="journal_uncertain"});
        if(schemaParents?.IsTarget(target)==true&&!schemaParents.CanProposePopulated(target.ObjectId))
            return Results.Conflict(new {error="Clear confirmed inherited optional values before changing ancestry",code="schema_value_present"});
        if(creation?.BlockReason(target,journal) is { } blocked)
            return Results.Conflict(new {error=blocked=="unverified_consumers"?"Schema consumer set cannot be verified":blocked=="reference_in_use"?"Confirmed references must be removed or retargeted first":blocked=="reference_unverified"?"Cannot prove field has no authored or external references":blocked=="pending_field_undo"?"Restore removed fields before changing consumers":blocked=="pending_object_undo"?"Restore deleted objects before changing schema fields":"Unavailable declaration",code=blocked});
        if(semantic?.Transfer(target) is not null&&semantic.CanTransfer(target)==false)return Results.Conflict(new{error="Transfer requires a new isolated declaration and complete closed dependency proof",code="pack_transfer_dependency"});
        if(!reservations.Available(target,journal.Contains))return Results.Conflict(new {error="Declaration name already claimed",code="stale_revision"});
        if(functions?.Available(target,journal)==false)return Results.Conflict(new {error="Function declaration or import already exists",code="stale_revision"});
        if(blueprints.MixedTopologyBlocked(target))
            return Results.Conflict(new {error="Active relocation requires grouped Undo before this mixed structural edit; draft retained",code="mixed_topology_active"});
        if(blueprints.FindScope(target.ObjectId)?.Routes?.RootAsync is {PublicBranches:true,Enabled:false} rootBranch&&
            target==rootBranch.Target&&CanReceive(author.Role,target))
            return Results.Conflict(new {error="호출자와 공개 분기 계약의 호환성을 더 이상 확인할 수 없습니다. 초안은 유지됩니다.",code="public_branch_unverified"});
        if(blueprints.Available(target,journal)==false)
            return Results.Conflict(new {error="Cell or adjacent execution position unavailable",
                code=blueprints.Find(target) is not null&&journal.Contains(target)?"stale_revision":"cell_unavailable"});
        if(Version(target)!=input.Version || creation?.MarkerName(target) is { } key && !creation.IsEvolution(key) && input.Version!=0)
            return Results.Conflict(new {error="Stale target revision",code="stale_revision"});
        if(schemaAdds.ContainsKey(target) && journal.Get(target).Value.ValueKind != JsonValueKind.Null)
            return Results.Conflict(new {error="Schema addition slot is already confirmed",code="schema_slot_used"});
        if(!blueprints.CompoundAvailable(target, journal.Get))
            return Results.Conflict(new {error="Compound is removed; source is retained",code="compound_removed"});
        if(input.Basis is [..,{ } last]&&blueprints.Document(new(last.Id,last.Field)) is { } doc&&
            (!FullRole(author.Role)||input.WorkerReview!=null||!MayWrite(author,doc.Target)))return Results.StatusCode(403);
        var basis = SubmissionBasis(target,input.Basis);
        if(!basis.SequenceEqual(input.Basis ?? []))
            return Results.Conflict(new {error="Stale structural dependency revision",code="stale_revision"});
        WorkerScalarReview? review=null;
        if(input.WorkerReview is not null)
        {
            if(author.Role.Name!="owner"||author.Role.Participant||!workerReviews.TryGetValue(input.WorkerReview,out review)||
                review.Supporting is not null||review.Expires<=Now()||review.First.Target.Id!=input.Id||review.First.Target.Field!=input.Field||
                review.First.Target.Version!=input.Version||review.Proposal.Native is {Kind:"script-batch" or "remove-group" or "widget-call" or "composition-batch" or "language"}||
                !CurrentWorker(review.Proposal,review.Deltas))
                return Results.Conflict(new{error="Worker review unavailable"});
        }
        if(functions?.IsButtonMarker(target)==true&&review?.Proposal.Native?.Kind!="widget-button")return Results.StatusCode(403);
        if(functions?.IsScreenMarker(target)==true&&review?.Proposal.Native?.Kind!="widget-screen"&&
            (review!=null||!functions.CanAddScreen||!WidgetOwner(author.Role)))return Results.StatusCode(403);
        if(functions?.IsStateMarker(target)==true&&review?.Proposal.Native?.Kind!="widget-state"&&
            (review!=null||!functions.CanDeclareState||!WidgetOwner(author.Role)))return Results.StatusCode(403);
        if(semantic?.BundleChild(target) is not null&&review?.Proposal.Native?.Kind!="declaration-group")
            return Results.Conflict(new{error="Complete reviewed native declaration bundle required"});
        var affected=review?.Proposal.Native?.Affected??(review?.Proposal.Group is not null?
            review.Deltas.Skip(1).Select(d=>new TargetBasis(d.Target.Id,d.Target.Field,d.Target.Version)).ToArray():Affected(target));
        // Home preview precedes proposal creation. Pin that earlier snapshot
        // too. Match() already guards the affected versions from grant to submit.
        if(input.ArchiveBasis is { } preview)
        {
            if(!FullRole(author.Role)||creation?.MarkerName(target) is not { } operation||
                !(creation.IsRemove(operation)||creation.IsRestore(operation))||
                affected.Any(item=>!CanReceive(author.Role,new(item.Id,item.Field))))return Results.StatusCode(403);
            if(!affected.SequenceEqual(preview))
                return Results.Conflict(new{error="Field values changed after preview",code="stale_revision"});
        }
        if(blueprints.IsPropertyMigration(target)&&(!FullRole(author.Role)||affected.Length>64||affected.Any(item=>!CanReceive(author.Role,new(item.Id,item.Field)))))
            return Results.StatusCode(403);
        if(pending.ContainsKey(target) || basis.Any(item=>pending.ContainsKey(new(item.Id,item.Field))) ||
            proposals.Values.Any(other=>other.Basis.Any(i=>
                blueprints.Document(other.Target)!=null&&i.Id==target.ObjectId&&i.Field==target.FieldId||
                blueprints.Document(new(i.Id,i.Field))!=null&&(new RevisionTarget(i.Id,i.Field)==target||basis.Contains(i)))) || pending.Keys.Any(other=>blueprints.RelocationConflict(target,other)) ||
            creation is {Pair:true} && pending.Keys.Any(other=>creation.Overlaps(target,other)) ||
            pending.Keys.Any(other=>reservations.Overlaps(target,other)||functions?.Overlaps(target,other)==true||semantic?.Overlaps(target,other)==true) ||
            affected.Any(item=>pending.ContainsKey(new(item.Id,item.Field))) ||
            proposals.Values.Any(other=>other.Affected.Any(item=>item.Id==target.ObjectId&&item.Field==target.FieldId)||
                (review?.Proposal.Group is not null||other.WorkerReview?.Proposal.Group is not null||
                 review?.Proposal.Native is not null||other.WorkerReview?.Proposal.Native is not null)&&
                affected.Any(item=>other.Affected.Any(o=>item.Id==o.Id&&item.Field==o.Field))))
            return Results.Conflict(new {error="Choose approval or rebuttal on the open proposal",code="active_target_conflict"});
        HumanNegotiation? handoff=null;
        if(input.Negotiation is not null)
        {
            if(input.WorkerReview is not null||!negotiations.TryGetValue(input.Negotiation,out handoff)||
                handoff.Group||handoff.Target!=target||handoff.Version!=input.Version||!HandoffAvailable(handoff,author))
                return Results.Conflict(new{error="Exact current negotiated handoff unavailable",code="negotiation_stale"});
        }
        if(input.JointKeys is {} keysForRig&&
            (basis.Length!=0||affected.Length!=0||review!=null||handoff!=null||
             rigAssets?.Pair(target.ObjectId) is not {TracksEnabled:true} motion||motion.Rig!=target||
             !JointScope(journal.Get(target).Value.GetString()!,keysForRig,null)))return Results.BadRequest();
        var p=new Proposal(Guid.NewGuid().ToString("N"),target,input.Version,author,
            Viewers(target,affected).Where(s=>s!=author&&s.Role.Write),basis,affected,review,negotiationId:handoff?.Id){JointKeys=input.JointKeys};
        proposals.Add(p.Id,p);pending.Add(target,p.Id);
        if(handoff is not null){ArchiveNegotiation(handoff,p.Id);handoff.State="proposed";NotifyNegotiation(handoff);}
        foreach(var recipient in Viewers(p).Where(s=>s!=author))
            EmitProposal(recipient,p,Metadata(p,"proposal",p.Awaiting.Contains(recipient.Id)));
        if(p.Awaiting.Count==0)Ready(p);
        return Results.Json(new {proposal=p.Id,ready=p.Awaiting.Count==0});
    }
    bool Match(Proposal p,string id,string field,long version)=>
        (p.WidgetRevision is null||p.WidgetRevision==journal.Revision)&&
        p.Target==new RevisionTarget(id,field)&&p.Version==version&&NativeReviewActive(p.WorkerReview)&&(p.SaveGroup is { } group?CurrentTableGroup(p.Author,group,p.Basis)&&(p.UndoRevision is not { } undo||UndoPlan(p.Author,undo) is { } inverse&&inverse.Targets.SequenceEqual(group)&&inverse.Basis.SequenceEqual(p.Basis)):Version(p.Target)==version && semantic?.BlocksNativeEdit(p.Target)!=true && reservations.Available(p.Target,journal.Contains) && functions?.Available(p.Target,journal)!=false && blueprints.Available(p.Target,journal)!=false && creation?.Available(p.Target,journal)!=false &&
        blueprints.CompoundAvailable(p.Target, journal.Get) && SubmissionBasis(p.Target,p.Basis).SequenceEqual(p.Basis) &&
        (p.WorkerReview?.Proposal.Native is { } native?native.Affected.SequenceEqual(p.Affected):
            p.WorkerReview?.Proposal.Group is not null?workerReviews.ContainsKey(p.WorkerReview.Id)&&CurrentWorker(p.WorkerReview.Proposal,p.WorkerReview.Deltas):Affected(p.Target).SequenceEqual(p.Affected)) &&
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
    object? Graph(RevisionTarget target, JsonElement value) =>blueprints.Graph(target,journal) is { } graph?presentation.ProjectGraph(target.ObjectId,functions?.DocumentGraph(graph)??graph,journal):null;
    long? GraphRevision(RevisionTarget target)=>blueprints.GraphRevision(target,journal);

    string[] GameParents(string id,Role role){
        if(Widgets?.NestedOnly!=true||functions?.ButtonPage(id) is not {} screen)return [];
        return Widgets.ButtonParents.Where(parent=>role.Read.Contains(parent)&&CatalogContains(parent)&&
            Widgets.ScreenRoot(parent,t=>journal.Get(t).Value)==screen).Order(StringComparer.Ordinal).ToArray();
    }
    bool Valid(RevisionTarget target,JsonElement value) =>
        functions?.GameObject(target.ObjectId)==true?functions.WidgetValue(target,value):
        PrivateOwnerStructure.IsValue(target)?functions?.PrivateSlots?.Structure.ValidValue(target,value)==true:
        presentation.Target(target)?presentation.Valid(target,value):projectConfig is not null&&(projectConfig.IsTarget(target)||projectConfig.IsImport(target)||projectConfig.IsReusable(target)||projectConfig.IsManaged(target)||target==projectConfig.ResolutionTarget)?projectConfig.Valid(target,value):catalog.ViewSettings.Target(target)?catalog.ViewSettings.Valid(target,value):
        blueprints.IsReorderValue(target)?blueprints.ValidReorderValue(target,value):functions?.IsEditValue(target)==true?functions.ValidEdit(target,value):contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?contracts.ValidEdit(target,value):
        kinds?.IsMemberTarget(target)==true?kinds.ValidEdit(target,value):
        target.FieldId==SchemaParentCatalog.Field?schemaParents?.Valid(target,value)==true:
        SchemaParentCatalog.IsValue(target)?schemaParents?.ValidValue(target,value)==true:
        typedData?.Find(target) is not null?typedData.Valid(target,value):
        semantic is not null&&SemanticDeclarationCreation.IsMetadata(target)?semantic.ValidMetadata(target,value):
        descriptors.TryGetValue(target,out var field)
            ? field.Writable&&((TypedDataCatalog.IsFixedType(field.Type)||CreatedValue.IsNominal(field.Type))?creation?.ValidCreatedField(field.Type,target,value,journal)==true:
                TargetProjectBaseline.AdmissibleEdit(field,value,nominal,target,references,Widgets)) &&
                (!schemaAdds.TryGetValue(target, out var schema) || schema.Valid(value))
            : dynamicSchemas.Valid(target,value) || creation?.ValidField(target,value) == true || blueprints.Valid(target,value)==true || functions?.ValidBody(target,value)==true || targetBodies?.Valid(target,value)==true || semantic?.ValidField(target,value)==true;

    object SavedResponse(RevisionTarget target, RevisionValue saved, long revision,long? projectionCursor=null)
    {
        if(blueprints.CapturedReturns.IsMarker(target)&&blueprints.CapturedReturns.Groups(target.ObjectId).SingleOrDefault(g=>g.Target==target) is { } group)
        {
            var current=blueprints.CapturedReturns.View(group,journal);
            return new {current.Version,current.Value,revision,previousValue=blueprints.CapturedReturns.Previous(group,journal)};
        }
        if(blueprints.FindScope(target.ObjectId)?.Routes is { } editor&&editor.FindEnum(target) is { } enumEdit&&journal.Get(target).Version==saved.Version)
        {
            var current=editor.EnumValue(enumEdit,journal);
            return new {current.Version,current.Value,revision,previousValue=editor.EnumPrevious(enumEdit,journal),projectionCursor};
        }
        if(blueprints.Document(target) is { } localGroup)return new {saved.Version,saved.Value,revision,projectionCursor,
            previousValue=journal.Get(target).Version==saved.Version?PreviousDocument(localGroup):null,firstCallPresence=localGroup.FirstCallPresence?.FieldId};
        if(blueprints.Find(target) is {IsCall:true} or {Local:not null})return new {saved.Version,saved.Value,revision,projectionCursor,
            previousValue=journal.Get(target).Version==saved.Version?blueprints.Insertion(target)!.PreviousFeature(target):null};
        if(blueprints.IsRoute(target))return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?blueprints.FindScope(target.ObjectId)!.Routes!.Previous(target):null,projectionCursor};
        if(functions?.IsReorder(target)==true)return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?blueprints.PreviousReorder(target.ObjectId):null};
        if(target.FieldId==NativeViewComposition.Field)return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?catalog.ViewSettings.PreviousComposition(target.ObjectId):null};
        if(target.FieldId.StartsWith("view:create:",StringComparison.Ordinal))return new {createdId=catalog.ViewSettings.Id(target.FieldId["view:create:".Length..]),revision,saved.Version};
        if(contracts?.Marker(target) is { } contract)return new {createdId=contracts.Id(contract.Name),revision,saved.Version};
        if(contracts?.IsAttachment(target)==true)return new {saved.Version,saved.Value,revision,canWrite=true};
        if(contracts?.IsEdit(target)==true)return new {saved.Version,saved.Value,revision};
        if(kinds?.Marker(target) is { } kindName)return new {createdId=kinds.Id(kindName),revision,saved.Version};
        if(semantic?.Marker(target) is { } marker)return new {createdId=semantic!.DeclarationId(new(marker.Name,marker.Kind,"",null)),revision,saved.Version};
        if(functions?.MarkerName(target) is { } function)return new {createdId=functions.ContractTarget(function).ObjectId,
            implementationId=functions.BodyTarget(function).ObjectId,revision,saved.Version};
        if (creation?.MarkerName(target) is { } name) return new {saved.Version,
            createdId=creation.IsField(name)||!creation.Present(journal,name)?null:creation.Id(name),revision,schema=creation.Pair?EditorSchema(creation.SchemaViewFor(name,journal)):null};
        if(schemaParents?.IsTarget(target)==true)
            return new {saved.Version,saved.Value,revision,previousParent=journal.Get(target).Version==saved.Version?schemaParents.Previous(target.ObjectId):null};
        if(SchemaParentCatalog.IsValue(target))
            return new {saved.Version,saved.Value,revision,previousValue=journal.Get(target).Version==saved.Version?schemaParents?.PreviousValue(target):null};
        if(typedData?.Find(target) is not null)
            return new {saved.Version,saved.Value,revision,projectionCursor,previousValue=journal.Get(target).Version==saved.Version&&(!typedData.IsGrouped(target)||journal.Revision==revision)?typedData.Previous(target):null};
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
            if(changes.Any(c=>presentation.LanguageTarget(c.Target))&&presentation.Blocker(changes,key=>journal.Contains(key)?journal.Get(key):null) is {} styleError)
            {Cancel(p);return Results.Conflict(new{error=styleError});}
            if(!ValidWidgetSave(author.Role,changes,review.Proposal.Media is {} media&&CurrentMedia(media,review.Deltas)))
            {Cancel(p);return Results.Conflict(new{error=WidgetSaveError(changes)});}
            var commit=journal.Commit(id,author.Role.Name,changes,review.Origin);
            workerReviews.Remove(review.Id);
            review.Proposal.Confirmed?.TrySetResult();
            foreach(var change in changes)
            {
                var saved=journal.Get(change.Target);
                foreach(var recipient in sessions.Values.Where(s=>CanReceive(s.Role,change.Target)))
                {
                    if(FullRole(recipient.Role))
                        Emit(recipient,change.Target,new{kind="committed",proposal=p.Id,id=change.Target.ObjectId,field=change.Target.FieldId,saved.Version,saved.Value,
                            previousValue=AuthoredList(change.Target)!=null?PriorAuthoredList(recipient.Role,change.Target):(!StateCollection(change.Target)&&CollectionType(change.Target)!=null||ListField(change.Target))?typedData!.Previous(change.Target):null,canWrite=MayWrite(recipient,change.Target),participant=author.Role.Name,revision=commit.Revision});
                    else Emit(recipient,change.Target,new{kind="scope-refresh",id=change.Target.ObjectId});
                }
            }
            foreach(string objectId in changes.Select(c=>c.Target.ObjectId).Distinct(StringComparer.Ordinal))
                foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(objectId)))
                    Emit(recipient,new(objectId,""),new CatalogEntryNotice("catalog-entry",objectId,Describe(recipient.Role,objectId)));
            PublishCapturedReturns();
            Finish(p);return Results.Json(new{revision=commit.Revision,changes});
        }
        catch(InvalidOperationException){Cancel(p);return Results.Conflict(new{error=journal.IsUncertain?"Group result uncertain; reopen confirmed state":"Group confirmation rejected"});}
    }
    IResult SubmitTableGroup(Session author,SubmitRequest input,Guid id)
    {
        var items=input.SaveGroup!;
        if(input.Group is not null||items.Length is <1 or >64||items.Any(item=>item is null)||
            items[0].Id!=input.Id||items[0].Field!=input.Field||items[0].Version!=input.Version||
            !JsonElement.DeepEquals(items[0].Value,input.Value))return Results.BadRequest(new{error="Exact group required"});
        var requested=items.Select(item=>new RevisionChange(new(item.Id,item.Field),item.Version,item.Value)).ToArray();
        bool flow=requested[0].Target.FieldId==FunctionCreation.Rewire;
        if(flow&&!CurrentFlowBundle(author,items.Select(e=>new TargetBasis(e.Id,e.Field,e.Version)).ToArray(),[]))
            return Results.StatusCode(403);
        bool picturePair=requested.Length==2&&PicturePair(requested[0].Target,requested[1].Target);
        if((input.PoseJoint is not null||input.CreateMotion is not null)&&!picturePair)return Results.BadRequest();
        bool inlineLink=requested.Length==2&&LinkGroup(requested[0].Target,requested[1].Target);
        bool copies=requested.All(c=>ObjectCreationSpec.CopyTarget(c.Target)||ObjectCreationSpec.RemovalTarget(c.Target));
        if(!copies&&items.Length==1&&!WidgetEdit(requested[0].Target)&&!DirectMedia(requested[0].Target)&&
            !(WidgetOwner(author.Role)&&presentation.LanguageWrite(requested[0].Target)))return Results.BadRequest();
        bool pins=PinGroup(requested.Select(BasisOf).ToArray());
        bool joint=NodeReviewContracts.Shape(requested.Select(change=>change.Target).ToArray());
        bool structural=SemanticDeclarationCreation.GroupShape(requested.Select(change=>change.Target));
        bool roots=requested.Any(change=>typedData?.IsGroup(change.Target)==true);
        bool projected=requested.Any(change=>ProjectedValue(author.Role,change.Target));
        string? mixedKind=mixedSave.Kind(requested.Select(change=>change.Target));bool mixed=mixedKind is not null;
        // An already-confirmed compound insertion is no longer an available
        // edge. Permit only the exact prior submission replay with the same
        // author and currently authorized primary targets; no new write.
        bool insertionReplay=mixedKind==MixedAuthoredSave.PrivateGraphKind&&mixedSave.PrivateInsertion(requested[0].Target)&&
            journal.Find(id) is not null&&FullRole(author.Role)&&author.Role.Write&&requested.All(change=>CanReceive(author.Role,change.Target));
        if(requested.Select(change=>change.Target).Distinct().Count()!=requested.Length||
            (joint?(author.Role.Name!="owner"||author.Role.Participant||requested.Any(c=>!MayWrite(author,c.Target))):
            pins?!MenuOwner(author.Role)||requested.Any(c=>CurrentPin(author.Role,c.Target)==null):
            picturePair?!PicturePairAccess(author,requested[0].Target.ObjectId):
            inlineLink?(!LinkAccess(author.Role)||requested.Any(c=>!CanReceive(author.Role,c.Target))):
            copies?(!CopyAccess(author.Role)||requested.Any(c=>!CanReceive(author.Role,c.Target))):
            structural?(!FullRole(author.Role)||!author.Role.Write||requested.Any(change=>!CanReceive(author.Role,change.Target))):
            !flow&&!insertionReplay&&requested.Any(change=>mixed?!CurrentMixedTarget(author,change.Target,mixedKind!):!CurrentTableTarget(author,change.Target,roots))))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Journal blocked; restart required",code="journal_uncertain"});
        if(journal.Find(id) is { } prior)
        {
            var replay=TablePrimaryChanges(prior.Changes);
            return (prior.WorkerOrigin is null||joint&&prior.WorkerOrigin.HumanSupport is not null||(pins||flow||structural||WidgetOwner(author.Role)&&requested.All(c=>presentation.LanguageWrite(c.Target))||requested.All(c=>WidgetEdit(c.Target)||DirectMedia(c.Target)))&&prior.WorkerOrigin.Helper=="local-mcp")&&prior.Author==author.Role.Name&&replay.Length==requested.Length&&
                replay.Zip(requested).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))?
                Results.Json(new{revision=prior.Revision,changes=replay,confirmations=(flow||mixed||projected)&&journal.Revision==prior.Revision?
                    replay.Select(change=>{
                        var target=change.Target;var saved=typedData?.IsGroup(target)==true?typedData.Project(target,journal):journal.Get(target);
                        return new{saved.Version,saved.Value,previousValue=typedData?.IsGroup(target)==true?typedData.Previous(target):null,
                            projectionCursor=author.Cursor,graph=mixedSave.Graph(target)?Graph(target,saved.Value):null,graphRevision=mixedSave.Graph(target)?GraphRevision(target):null};
                    }).ToArray():null}):Results.Conflict(new{error="Group replay differs"});
        }
        if(!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||p.Awaiting.Count!=0||
            p.SaveGroup is not { } group||!Match(p,input.Id,input.Field,input.Version)||
            !group.SequenceEqual(items.Select(item=>new TargetBasis(item.Id,item.Field,item.Version))))
            return Results.Conflict(new{error="Group submission unavailable; inputs retained"});
        if(joint&&p.UndoRevision is null&&(p.WorkerReview is not { } nodeReview||!ReviewedNodeValues(nodeReview,group,requested)))
        {Cancel(p);return Results.Conflict(new{error="Cell or related declaration no longer matches the review"});}
        if(!joint&&p.WorkerReview is { } reviewed&&(reviewed.Proposal.Native is not {Kind:"script-batch" or "remove-group" or "widget-call" or "composition-batch" or "language"} nativeReviewPlan||
            !NativeReviewActive(reviewed)||!SameChanges(nativeReviewPlan.Kind=="composition-batch"?TablePrimaryChanges(nativeReviewPlan.Changes):nativeReviewPlan.Changes,requested)))
        {Cancel(p);return Results.Conflict(new{error="Reviewed native group differs; entire draft retained"});}
        if(p.UndoRevision is { } undo&&(UndoPlan(author,undo) is not { } inverse||
            inverse.Inverse.Length!=requested.Length||!inverse.Inverse.Zip(requested).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))))
        {Cancel(p);return Results.Conflict(new{error="Exact confirmed inverse required",code="undo_stale"});}
        if(inlineLink)return SubmitLink(author,p,requested,id);
        if(copies&&ObjectCreationSpec.RemovalTarget(requested[0].Target))return SubmitWidgetRemoval(author,p,requested,id);
        if(copies)return SubmitCopies(author,p,requested,id);
        // All native plans are generated against the identical confirmed
        // pre-state. A failed plan/typed value prevents the entire frame.
        RevisionChange[]? PlanOne(RevisionChange change)
        {
            if(flow&&change.Target.FieldId==FunctionCreation.Rewire)
                return PlanChain(author,change.Target,change.Value) is [var cmd,var graph]&&JsonElement.DeepEquals(cmd.Value,change.Value)?
                    [cmd,graph]:null;
            if(mixedKind==MixedAuthoredSave.OwnedKind&&mixedSave.OwnedMarker(change.Target))
                return typedData!.OwnedTrees!.Plan(change.Target,change.Value,key=>journal.Contains(key)?journal.Get(key):null);
            if(mixedKind==MixedAuthoredSave.OwnedKind&&mixedSave.OwnedBody(change.Target)&&!MixedAuthoredSave.LiteralBody(change.Value))return null;
            if(mixedKind==MixedAuthoredSave.PrivateKind&&PrivateSlotCopy.Target(change.Target))
                return functions!.PlanProvider(change.Target,change.Value,key=>journal.Contains(key)?journal.Get(key):null);
            if(mixed&&(mixedSave.Graph(change.Target)||mixedKind==MixedAuthoredSave.PrivateGraphKind&&mixedSave.PrivateInsertion(change.Target)))return mixedSave.PlanGraph(change.Target,change.Value,journal);
            if(typedData?.IsGroup(change.Target)==true)
            {
                var edits=typedData.Plan(change.Target,change.Value,journal.Get);
                if(!mixed&&edits!=null)
                    foreach(var edit in edits.Skip(1))
                        if(typedData.Find(edit.Target)?.Contract is {Kind:"reference",Cardinality:"single"}&&
                            TypedDataCatalog.EffectiveNative(edit.Value) is {ValueKind:JsonValueKind.Object} next&&
                            (!ReadableReference(author.Role,edit.Target)||!MayWrite(author,edit.Target)||
                             !next.TryGetProperty("$ref",out var referenceId)||referenceId.ValueKind!=JsonValueKind.String||
                             !VisibleReference(author.Role,referenceId.GetString()!)))return null;
                return edits;
            }
            if(presentation.LanguageMetadata(change.Target))
                return Valid(change.Target,change.Value)&&!JsonElement.DeepEquals(presentation.Value(change.Target,journal).Value,change.Value)?[change]:null;
            if(!Valid(change.Target,change.Value)||JsonElement.DeepEquals(journal.Get(change.Target).Value,change.Value)||
                descriptors[change.Target].ReferenceSchema is not null&&(!change.Value.TryGetProperty("$ref",out var reference)||
                    reference.ValueKind!=JsonValueKind.String||!author.Role.Read.Contains(reference.GetString()!)))return null;
            return [change];
        }
        if(structural&&(StructuralPlanForTargets(author,group) is not { } structuralPlan||
            structuralPlan.Inverse.Length!=requested.Length||!structuralPlan.Inverse.Zip(requested).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value))))
        {Cancel(p);return Results.Conflict(new{error="Exact structural plan changed; entire group retained",code="stale_revision"});}
        bool privateStructure=mixedKind==MixedAuthoredSave.PrivateKind&&PrivateOwnerStructure.IsMarker(requested[^1].Target);
        RevisionChange[]? grouped=privateStructure?functions!.PrivateSlots!.PlanStructure(requested,key=>journal.Contains(key)?journal.Get(key):null):null;
        if(pins&&!PinPlan(requested))
        {Cancel(p);return Results.Conflict(new{error="호환되지 않거나 변경되지 않은 연결이 있습니다. 전체 초안을 유지합니다."});}
        var plans=privateStructure?new[]{grouped}:pins||structural||joint?requested.Select(change=>new[]{change}).ToArray():requested.Select(PlanOne).ToArray();
        if(plans.Any(plan=>plan is null))
        {Cancel(p);return Results.Conflict(new{error="Invalid or unchanged native value; entire group retained"});}
        var changes=plans.SelectMany(plan=>plan!).ToArray();
        var authorized=group.Concat(p.Basis).ToDictionary(item=>new RevisionTarget(item.Id,item.Field),item=>item.Version);
        if(flow){
            var pairs=functions!.FlowPairs(changes).ToArray();
            if(p.WorkerReview?.Proposal.Native is {} exactFlows&&!SameChanges(exactFlows.Changes,changes)||!functions.SharedContracts(pairs.Select(c=>c.Command).ToArray()))
            {Cancel(p);return Results.Conflict(new{error="호출 순환 또는 공유 계약 불일치"});}
            foreach(var pair in pairs)authorized.Add(pair.Graph.Target,pair.Graph.BaseVersion);
        }
        if(changes.Select(change=>change.Target).Distinct().Count()!=changes.Length||
            changes.Any(change=>authorized.TryGetValue(change.Target,out long version)?version!=change.BaseVersion:
                !(change.BaseVersion==0&&!journal.Contains(change.Target)&&
                    (mixedKind==MixedAuthoredSave.PrivateKind?plans.Take(requested.Length-1).Any(plan=>plan!.Contains(change)):
                        (mixedKind==MixedAuthoredSave.OwnedKind||mixedKind==MixedAuthoredSave.PrivateGraphKind&&mixedSave.PrivateInsertion(requested[0].Target))&&plans[0]!.Contains(change)))))
        {Cancel(p);return Results.Conflict(new{error="Native plan differs from consented dependency set"});}
        if(creation?.Lifetime?.Valid(changes,creation)==false)
        {Cancel(p);return Results.Conflict(new{error="Reference lifetime conflict; entire group retained"});}
        try
        {
            if(picturePair&&!ValidPicturePair(changes,p.UndoRevision!=null,input.PoseJoint,input.CreateMotion))
            {Cancel(p);return Results.Conflict(new{error=input.CreateMotion is null?"중간 자세와 곡선, 연결된 모든 트랙의 키 순서 및 확정 그림을 다시 확인하세요.":"원본 뼈대와 자세, 동작 ID·시간 및 확정 그림을 다시 확인하세요."});}
            var priorTypedAliases=semantic?.TypedTransfer?.Aliases()??[];
            if(changes.Any(c=>presentation.LanguageTarget(c.Target))&&presentation.Blocker(changes,key=>journal.Contains(key)?journal.Get(key):null) is {} styleError)
            {Cancel(p);return Results.Conflict(new{error=styleError});}
            // Only server-built, still-current managed bindings have permission
            // to assign a direct property in a reviewed native transaction.
            bool mediaAssignment=p.WorkerReview is {Proposal.Media.Calls:not null} exact&&
                NativeReviewActive(exact)&&SameChanges(exact.Proposal.Native!.Changes,changes)&&input.ReplacePicture==null;
            if(!ValidWidgetSave(author.Role,changes,p.WorkerReview is null||mediaAssignment,input.ReplacePicture,p.UndoRevision!=null))
            {Cancel(p);return Results.Conflict(new{error=WidgetSaveError(changes)});}
            var commit=journal.Commit(id,author.Role.Name,changes,p.WorkerReview?.Origin);
            PublishLanguageNames(commit);
            if(privateStructure)PublishPrivateStructure(requested[^1].Target.ObjectId,true);
            if(requested.All(change=>TypedPackTransfer.IsTarget(change.Target)))
            {
                var aliases=semantic!.TypedTransfer!.Aliases();
                foreach(var role in roles.Values.Where(FullRole))role.Read.UnionWith(aliases);
                foreach(var moved in requested)
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(moved.Target.ObjectId)))
                {
                    string who=moved.Target.ObjectId;
                    Emit(recipient,moved.Target,new CatalogEntryNotice("catalog-entry",who,Describe(recipient.Role,who)));
                    Emit(recipient,moved.Target,new{kind="semantic-presence",id=who,present=!moved.Value.GetBoolean()});
                }
                foreach(string alias in aliases)
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)))Advertise(recipient,alias);
                foreach(string alias in priorTypedAliases.Except(aliases))
                {
                    // The event cursor is filtered by current read scope. Route
                    // a removed alias's tombstone through a still-authorized
                    // original member, never through a revoked alias ID.
                    foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(alias)))
                        Emit(recipient,requested[0].Target,new ObjectCreatedNotice("object-removed",alias));
                    foreach(var role in roles.Values.Where(FullRole))role.Read.Remove(alias);
                }
                PublishMovedSchemas(requested.Select(change=>change.Target.ObjectId));
            }
            if(p.WorkerReview is { } reviewedCommit)
            {
                workerReviews.Remove(reviewedCommit.Id);
                reviewedCommit.Proposal.Confirmed?.TrySetResult();
                if(joint)
                    foreach(var participant in Viewers(p.Target).Where(s=>FullRole(s.Role)))
                        Emit(participant,p.Target,new CatalogEntryNotice("catalog-entry",p.Target.ObjectId,Describe(participant.Role,p.Target.ObjectId)));
            }
            if(joint&&requested.Any(c=>c.Target.FieldId==NodeReviewContracts.Binding))
                foreach(string linked in blueprints.LinkedInScopes([p.Target.ObjectId]))PublishReorderState(linked);
            if(structural)
            {
                foreach(var change in requested.Where(c=>SemanticDeclarationCreation.IsRelation(c.Target)))
                    catalog.SetRelationship(change.Target.ObjectId,SemanticDeclarationCreation.RelationKind(change.Target),
                        SemanticDeclarationCreation.RelationDestination(change.Target),change.Value.GetBoolean());
                foreach(string owner in requested.Where(c=>SemanticDeclarationCreation.IsRelation(c.Target)).Select(c=>c.Target.ObjectId).Distinct(StringComparer.Ordinal))
                    foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(owner)))
                        Emit(recipient,new(owner,"$definition"),new{kind="navigation-updated",id=owner,entry=Describe(recipient.Role,owner),navigation=catalog.Navigation(owner,recipient.Role.Read.Contains)});
                foreach(var member in requested.Where(c=>c.Target.FieldId==SemanticDeclarationCreation.Presence))
                    foreach(var recipient in sessions.Values.Where(s=>CanReceive(s.Role,member.Target)))
                    {
                        string who=member.Target.ObjectId;
                        Emit(recipient,member.Target,new CatalogEntryNotice("catalog-entry",who,Describe(recipient.Role,who)));
                        Emit(recipient,member.Target,new{kind="semantic-presence",id=who,present=member.Value.GetBoolean()});
                        Emit(recipient,member.Target,new{kind="navigation-updated",id=who,entry=Describe(recipient.Role,who),navigation=catalog.Navigation(who,recipient.Role.Read.Contains)});
                    }
                foreach(var member in requested.Where(c=>c.Target.FieldId==SemanticDeclarationCreation.Presence&&
                    catalog.ViewSettings.BoundTarget(c.Target.ObjectId) is not null))
                {
                    string viewId=member.Target.ObjectId;PublishNativeView(viewId);
                    foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(viewId)))
                    {
                        Emit(recipient,new(viewId,NativeViewSettings.Field),new{kind="project-views-updated",id=viewId,views=catalog.ProjectViews(id=>recipient.Role.Read.Contains(id)&&CatalogContains(id))});
                        Emit(recipient,member.Target,new{kind="view-lifecycle",id=viewId,present=catalog.ViewSettings.Present(viewId),
                            fields=catalog.ViewSettings.Fields().Where(item=>item.Id==viewId).Select(item=>new{name=item.Field.Name,canWrite=recipient.Role.Write&&catalog.ViewSettings.CanEdit(new(viewId,item.Field.Name))}).ToArray()});
                    }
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
                if(mixedKind==MixedAuthoredSave.OwnedKind&&mixedSave.OwnedMarker(target))
                {
                    PublishOwned(target.ObjectId,true);
                    foreach(var recipient in Viewers(target))
                        Emit(recipient,target,new{kind="owned-tree-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,revision=commit.Revision,participant=author.Role.Name});
                    confirmations.Add(new{saved.Version,saved.Value,projectionCursor=author.Cursor});
                    continue;
                }
                if(mixedKind==MixedAuthoredSave.OwnedKind&&mixedSave.OwnedRelation(target))
                {
                    string destination=SemanticDeclarationCreation.RelationDestination(target);
                    catalog.SetRelationship(target.ObjectId,SemanticDeclarationCreation.RelationKind(target),destination,saved.Value.GetBoolean());
                    foreach(string affectedId in new[]{target.ObjectId,destination}.Distinct(StringComparer.Ordinal))
                        foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(affectedId)))
                            Emit(recipient,new(affectedId,target.FieldId),new {kind="navigation-updated",id=affectedId,entry=Describe(recipient.Role,affectedId),navigation=catalog.Navigation(affectedId,recipient.Role.Read.Contains)});
                }
                if(privateStructure&&PrivateOwnerStructure.IsMarker(target))
                {confirmations.Add(new{saved.Version,saved.Value,projectionCursor=author.Cursor});continue;}
                if(mixedKind==MixedAuthoredSave.PrivateKind&&functions!.PrivateSlots?.Record(target) is { } privateCopy)
                {
                    PublishPrivateCopy(privateCopy);
                    foreach(var recipient in Viewers(target))
                        if(FullRole(recipient.Role)&&recipient.Role.Read.Contains(privateCopy.Owner))
                            Emit(recipient,target,new{kind="private-copy-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                                version=saved.Version,createdId=privateCopy.Implementation,active=privateCopy.Active,owner=privateCopy.Owner,revision=commit.Revision,participant=author.Role.Name});
                    confirmations.Add(new{saved.Version,saved.Value,projectionCursor=author.Cursor});
                    continue;
                }
                if(mixedKind==MixedAuthoredSave.PrivateGraphKind&&mixedSave.PrivateInsertion(target))
                {
                    var inserted=blueprints.Find(target)!;
                    PublishInsertedSource(inserted);
                    // The existing selected-document projection installs
                    // native children, slots, bindings and exact presence.
                    // No unrelated object or source is read.
                    foreach(var recipient in Viewers(target))
                        Emit(recipient,target,new{kind="scope-refresh",id=target.ObjectId});
                    confirmations.Add(new{saved.Version,saved.Value,projectionCursor=author.Cursor});
                    continue;
                }
                if(joint&&presentation.Target(target))
                    foreach(var recipient in Viewers(target))
                        Emit(recipient,target,new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
                if(flow&&target.FieldId==FunctionCreation.Rewire){
                    var view=functions!.FlowPairs(changes).Single(pair=>pair.Command.Target==target).Graph.Target;
                    var graph=journal.Get(view);
                    foreach(var recipient in Viewers(view))
                        Emit(recipient,view,new{kind="committed",id=view.ObjectId,field=view.FieldId,graph.Version,graph.Value,
                            revision=commit.Revision,graph=Graph(view,graph.Value),graphRevision=GraphRevision(view)});
                    foreach(var recipient in Viewers(target))
                        Emit(recipient,target,new{kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                            saved.Version,revision=commit.Revision,participant=author.Role.Name});
                    confirmations.Add(new{saved.Version,saved.Value,projectionCursor=author.Cursor});
                    continue;
                }
                bool graphChange=pins||mixed&&mixedSave.Graph(target)||joint&&target.FieldId==NodeReviewContracts.Binding;
                foreach(var recipient in Viewers(target))
                    Emit(recipient,target,new{kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,saved.Version,saved.Value,
                        canWrite=MayWrite(recipient,target),participant=author.Role.Name,revision=commit.Revision,previousValue=nativeRoot?typedData!.Previous(target):null,
                        graph=graphChange?Graph(target,saved.Value):null,graphRevision=graphChange?GraphRevision(target):null});
                if(graphChange&&(!pins||target==requested[^1].Target)&&blueprints.FindScope(target.ObjectId) is { } graphScope)
                {
                    var view=graphScope.ViewTarget;var viewValue=journal.Get(view);var insertion=graphScope.Insertion;
                    var options=insertion?.Bindings().ToDictionary(binding=>binding.Target.FieldId,binding=>insertion.BindingOptions(binding,journal),StringComparer.Ordinal);
                    var slotOptions=insertion?.Slots(target.ObjectId).Where(slot=>!journal.Contains(slot.Target))
                        .ToDictionary(slot=>slot.Target.FieldId,slot=>ScriptOutputs(slot),StringComparer.Ordinal);
                    foreach(var recipient in Viewers(view))
                        Emit(recipient,view,new{kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,
                            graph=Graph(view,viewValue.Value),graphRevision=GraphRevision(view),bindingOptions=options,slotOptions,localOutputs=insertion?.LocalOutputs(journal),localChoices=insertion?.LocalChoices(journal)});
                    if(presentation.Fields(target.ObjectId).Length!=0)PublishPresentation(p,target.ObjectId);
                }
                confirmations.Add(new{saved.Version,saved.Value,previousValue=nativeRoot?typedData!.Previous(target):null,projectionCursor=author.Cursor,
                    graph=graphChange?Graph(target,saved.Value):null,graphRevision=graphChange?GraphRevision(target):null});
            }
            FinishNegotiation(p,commit.Revision);
            PublishCapturedReturns();
            Finish(p);return Results.Json(new{revision=commit.Revision,changes=requested,confirmations=flow||roots||mixed||projected?confirmations.ToArray():null});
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
        if(author.Role.Participant&&input.Field==FunctionCreation.Rewire&&(input.Document!=null||input.Group!=null||input.LinearRevision!=null))return Results.StatusCode(403);
        if(input.Document!=null&&(input.SaveGroup!=null||input.Group!=null))return Results.BadRequest(new{error="Unexpected document group"});
        if((input.PoseJoint is not null||input.CreateMotion is not null)&&input.SaveGroup is null)return Results.BadRequest();
        if(author.Role.AllowedWrites!=null&&(input.Document!=null||input.Group!=null||input.ReplacePicture!=null||input.Binding!=null||
           input.CreateMotion!=null||input.PoseJoint!=null||input.LinearRevision!=null||input.VariantRigVersion!=null||
           input.SaveGroup is {} edits&&!(edits.All(e=>e!=null)&&FlowBundle(author.Role,edits.Select(e=>new TargetBasis(e.Id,e.Field,e.Version)).ToArray(),[]))&&(edits.Length is <2 or >64||edits.Any(e=>e==null||string.IsNullOrEmpty(e.Id)||
               string.IsNullOrEmpty(e.Field)||!ScalarPermission(author.Role,new(e.Id,e.Field))))))return Results.StatusCode(403);
        if(input.SaveGroup is not null)return SubmitTableGroup(author,input,id);
        if(semantic?.TypedTransfer?.Source(input.Id) is not null)
        {
            if(input.Group is not null||!AliasWrite(author,input.Id,input.Field,out var source))return Results.StatusCode(403);
            if(semantic!.TypedTransfer!.InternalReference(new(source,input.Field)))
            {
                if(input.Value.ValueKind!=JsonValueKind.Object||input.Value.EnumerateObject().Count()!=1||
                    !input.Value.TryGetProperty("$ref",out var reference)||reference.ValueKind!=JsonValueKind.String||
                    semantic.TypedTransfer.Source(reference.GetString()!) is not { } originalReference)
                    return Results.Conflict(new{error="Reference must remain inside the verified moved component",code="typed_transfer_reference"});
                input=input with{Value=JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",originalReference}})};
            }
            input=input with{Id=source};
        }
        else if(semantic?.TypedTransfer?.Destination(input.Id) is not null)return author.Role.Write&&CanReceive(author.Role,new(input.Id,input.Field))?Results.Conflict(new{error="Use current destination",code="transferred_target"}):Results.StatusCode(403);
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
            var paired=prior.Changes is [_,var second]&&blueprints.Document(second.Target)!=null?second:null;
            if(input.Document is { } sent?paired==null||paired.Target!=new RevisionTarget(sent.Id,sent.Field)||
                paired.BaseVersion!=sent.Version||!JsonElement.DeepEquals(paired.Value,sent.Value):paired!=null)
                return Results.Conflict(new {error="Commit replay differs",code="commit_id_conflict"});
            long expectedVersion=createdName is not null&&creation!.IsEvolution(createdName)?prior.Changes[^1].BaseVersion:first.BaseVersion;
            if(first.Target==target&&prior.Author==author.Role.Name&&prior.WorkerOrigin is null&&
                functions?.IsRewire(target)==true&&FunctionCreation.PortReceipt(stored,first.Value))
                stored=first.Value;
            if((functions?.IsScreenMarker(target)==true||functions?.IsStateMarker(target)==true)&&prior.WorkerOrigin==null&&input.LinearRevision!=prior.Revision-1)
                return Results.Conflict(new {error="Commit replay differs",code="commit_id_conflict"});
            if(functions?.UsesExistingAction(prior)==true&&prior.WorkerOrigin==null){
                if(input.LinearRevision!=prior.Revision-1||
                   !JsonElement.DeepEquals(stored,JsonSerializer.SerializeToElement(new{screenView=prior.Changes[1].Value})))
                    return Results.Conflict(new {error="Commit replay differs",code="commit_id_conflict"});
                stored=first.Value;
            }
            if(prior.Changes.Length>1&&(prior.WorkerOrigin is not null&&!(prior.WorkerOrigin.Helper=="local-mcp"&&(functions?.IsRewire(target)==true||functions?.IsButtonMarker(target)==true||functions?.IsScreenMarker(target)==true||functions?.IsStateMarker(target)==true||functions?.MarkerName(target) is not null||semantic?.Marker(target) is not null&&semantic.Transfer(target) is null||
                    createdName is not null&&(creation!.IsReuse(createdName)||creation.IsAddField(createdName)||creation.McpPair(createdName,first.Value))))||presentation.LanguageMetadata(target)||IndependentTableTarget(author,target)||typedData?.IsGroup(target)==true&&prior.Changes.Count(change=>typedData.IsGroup(change.Target))>1)||prior.Author!=author.Role.Name||first.Target!=target||expectedVersion!=input.Version||
                !JsonElement.DeepEquals(first.Value,stored))
                return Results.Conflict(new {error="Commit replay differs",code="commit_id_conflict"});
            long receiptVersion=prior.WorkerOrigin?.Helper=="local-mcp"&&createdName is not null&&creation!.IsReuse(createdName)?first.BaseVersion+1:input.Version+1;
            return Results.Json(SavedResponse(target,new(receiptVersion,stored),prior.Revision));
        }
        if(!proposals.TryGetValue(input.Proposal,out var p)||p.Author!=author||
            p.SaveGroup is not null||!Match(p,input.Id,input.Field,input.Version)||p.Awaiting.Count!=0)
            return Results.Conflict(new {error="Submission unavailable"});
        if(p.WorkerReview is { } approved&&
            (approved.Proposal.Group is not null||approved.Expires<=Now()||!workerReviews.ContainsKey(approved.Id)||!CurrentWorker(approved.Proposal)||!JsonElement.DeepEquals(stored,approved.Proposal.Delta.After)))
        {Cancel(p);return Results.Conflict(new{error="Reviewed Worker proposal differs; input retained"});}
        var extra=p.Basis.LastOrDefault();
        var pairedGroup=extra is null?null:blueprints.Document(new(extra.Id,extra.Field));
        if(input.Document is { } docInput ?
            pairedGroup is null||p.WorkerReview!=null||!FullRole(author.Role)||!MayWrite(author,pairedGroup.Target)||
            extra!=new TargetBasis(docInput.Id,docInput.Field,docInput.Version):pairedGroup!=null)
        {Cancel(p);return Results.Conflict(new{error="정의와 호출의 승인 범위를 다시 확인하세요.",code="document_scope"});}
        if(pairedGroup==null&&blueprints.Find(target)!=null&&BlueprintInsertion.LocalValue(stored)&&
            (!FullRole(author.Role)||!blueprints.Insertion(target)!.CanSelectLocal(stored,journal,group=>MayWrite(author,group))))
        {Cancel(p);return Results.StatusCode(403);}
        if(blueprints.Find(target) is not null&&BlueprintInsertion.IsCallValue(stored)&&
            (!stored.TryGetProperty("feature",out var callee)||callee.ValueKind!=JsonValueKind.String||
                !author.Role.Read.Contains(callee.GetString()!)||blueprints.CallChoice(blueprints.Insertion(target),callee.GetString()!,id=>CallVisible(target.ObjectId,id)) is null))
        {Cancel(p);return Results.StatusCode(403);}
        if(blueprints.Find(target) is not null&&!blueprints.CallSignatureAllowed(target,stored))
        {Cancel(p);return Results.Conflict(new {error="Call contract changed; preserve draft and select current contract",code="stale_call_contract"});}
        if(BlueprintInsertion.IsFieldRead(stored)&&blueprints.Find(target) is {} fieldEdge&&
            blueprints.Insertion(target)!.ReadField(fieldEdge,stored,id=>ActiveEntry(author.Role,id)&&FieldVisible(target.ObjectId,id),journal)==null)
        {Cancel(p);return Results.BadRequest(new{error="입력·스키마·필드 경로 또는 구조 버전이 일치하지 않습니다."});}
        if(blueprints.Find(target) is not null&&BlueprintInsertion.IsKindValue(stored)&&
            (!stored.TryGetProperty("definition",out var kind)||kind.ValueKind!=JsonValueKind.String||
                !author.Role.Read.Contains(kind.GetString()!)||!blueprints.Insertion(target)!.KindChoices(id=>CallVisible(target.ObjectId,id)).Any(choice=>choice.Id==kind.GetString())))
        {Cancel(p);return Results.StatusCode(403);}
        if(descriptors.GetValueOrDefault(target)?.ReferenceSchema is not null&&
            references?.Valid(target,stored,Widgets)==true&&!author.Role.Read.Contains(stored.GetProperty("$ref").GetString()!))
        {Cancel(p);return Results.StatusCode(403);}
        if(p.JointKeys is {} keyScope&&(stored.ValueKind!=JsonValueKind.String||stored.GetString()!.Length>RigAssetCatalog.MaxRigDocument||
            !JointScope(journal.Get(target).Value.GetString()!,keyScope,stored.GetString())))
        {Cancel(p);return Results.Conflict(new{error="관절 키 변경 범위 불일치",code="joint_scope"});}
        var nativePair=rigAssets?.Pair(target.ObjectId);
        // A new editor can read legacy providers. Refuse an unsupported
        // extension before planning the commit and release its reservation.
        if(nativePair!=null&&nativePair.Rig==target&&
            !nativePair.AcceptsMotion(stored))
        {
            Cancel(p);
            return Results.Conflict(new{error="현재 뼈대 팩이 이 키 또는 동작 재생 설정을 지원하지 않습니다.",code="rig_track_provider"});
        }
        if(nativePair?.Parts==target)
        {
            if(!MeshOwner(author.Role,nativePair)){Cancel(p);return Results.StatusCode(403);}
            try
            {
                string doc=stored.GetString()??"";
                if(RigAssetCatalog.HasTarget(doc)&&(!nativePair.BindTargets||input.Binding is not {} stamp||
                    stamp.Rig!=journal.Get(nativePair.Rig!).Version||!nativePair.CurrentTargets(journal,doc,stamp.Variant,stamp.Versions)||nativePair.Variants.Any(v=>!CanReceive(author.Role,v))))
                {
                    Cancel(p);return Results.Conflict(new{error="확정 뼈대 또는 변형이 변경되었습니다. 연결을 다시 확인하세요.",code="stale_bind"});
                }
                var before=journal.Get(target).Value.GetString()!;
                if(RigAssetCatalog.HasSkin(doc)){
                    var rig=journal.Get(nativePair.Rig!);
                    if(!nativePair.AcceptsSkin(doc)||input.Binding?.Rig!=rig.Version||!CanReceive(author.Role,nativePair.Rig!))
                    {Cancel(p);return Results.Conflict(new{error="빈 Part 또는 원본 뼈대가 변경되었습니다. 다시 확인하세요.",code="stale_bind"});}
                    using var parsed=JsonDocument.Parse(doc);
                    var skin=parsed.RootElement.GetProperty("skin");
                    string hash=skin.GetProperty("hash").GetString()!;
                    string fileId=skin.GetProperty("id").GetString()!;
                    if(!RigAssetCatalog.CanLinkSkin(before,fileId,hash))
                    {Cancel(p);return Results.Conflict(new{error="스킨 원본 변경 전 기존 연결을 먼저 해제하세요.",code="stale_bind"});}
                    string file=(Resources(false)??throw new ArgumentException()).ReadSkin(fileId,hash,nativePair.ModelSkins);
                    _=CheckSkin(rig.Value.GetString()!,file,hash,skin,nativePair.BasicSkinOnly);
                }else if(RigAssetCatalog.HasSkin(before)&&NativeRigAssetPolicy.Plan(doc,"")!="[]")
                {Cancel(p);return Results.Conflict(new{error="스킨 연결을 먼저 해제하세요."});}
                nativePair.VerifyAssembly(journal,doc,MeshSources(RigAssetCatalog.PartRefs(doc)));
            }
            catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or
                ArgumentException or FormatException or OverflowException or KeyNotFoundException or IndexOutOfRangeException)
            {Cancel(p);return Results.Conflict(new{error="Part 계층, 관절 또는 OBJ가 유효하지 않습니다. 초안을 유지합니다.",code="part_reference"});}
        }
        if(nativePair?.IsVariant(target)==true&&nativePair.NamedVariants&&input.VariantRigVersion!=journal.Get(nativePair.Rig!).Version)
        {
            Cancel(p);return Results.Conflict(new{error="원본 뼈대가 변경되었습니다. 변형을 다시 열어 확인하세요.",code="stale_variant_source"});
        }
        if(nativePair is {BindTargets:true,Parts:{} bound} assets&&(target==assets.Rig||assets.IsVariant(target))&&
            stored.ValueKind==JsonValueKind.String&&journal.Get(bound).Value.GetString() is {} parts&&RigAssetCatalog.HasTarget(parts))
        {
            try
            {
                assets.VerifyAssembly(journal,parts,MeshSources(RigAssetCatalog.PartRefs(parts)),
                    target==assets.Rig?stored.GetString():null,target,assets.IsVariant(target)?stored.GetString():null);
            }
            catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException or JsonException or
                ArgumentException or FormatException or OverflowException or KeyNotFoundException or IndexOutOfRangeException or NullReferenceException)
            {Cancel(p);return Results.Conflict(new{error="확정 Mesh가 사용하는 뼈대·변형 또는 관절이 사라지거나 좌표 한계를 벗어납니다. 부착 대상을 먼저 확인하세요.",code="bound_mesh"});}
        }
        if(rigAssets?.Pair(target.ObjectId) is {} renderPair&&renderPair.Render==target&&stored.ValueKind==JsonValueKind.String&&RigAssetCatalog.Valid(RigAssetCatalog.RenderType,stored))
        {
            string candidate=stored.GetString()!,priorText=journal.Get(target).Value.GetString()!;
            if(!RigAssetCatalog.SamePictures(candidate,priorText)&&!PictureOwner(author.Role,renderPair))
            {Cancel(p);return Results.StatusCode(403);}
            if(!renderPair.ValidSprites(candidate,Widgets,t=>journal.Get(t).Value))
            {Cancel(p);return Results.Conflict(new{error="이 프로젝트에서 원본을 확정한 스프라이트를 선택하세요.",code="sprite_reference"});}
            var refs=RigAssetCatalog.References(candidate);
            if(refs.Length!=0)
            {
                try
                {
                    if(!VerifyCombinedPictures(refs))
                    {Cancel(p);return Results.Conflict(new{error="Exact active managed pictures required; draft retained",code="picture_reference"});}
                }
                catch(Exception error)when(error is IOException or InvalidOperationException or UnauthorizedAccessException)
                {Cancel(p);return Results.Conflict(new{error="Managed picture evidence unavailable; draft retained",code="picture_reference"});}
            }
        }
        var insertedSlot=blueprints.Find(target);
        var lifecycleCell=blueprints.FindCell(target);
        var binding=blueprints.FindBinding(target);
        bool grouped=blueprints.IsSerialGroup(target),localCreation=blueprints.IsLocalCreation(target),localMetadata=blueprints.IsLocalMetadata(target),routeEdit=blueprints.IsRoute(target),enumEdit=blueprints.IsEnumEdit(target),relocation=blueprints.IsRelocation(target);
        var functionName=functions?.MarkerName(target);
        if(functionName!=null&&stored.ValueKind==JsonValueKind.Object&&stored.TryGetProperty("moduleCall",out _)&&
            (p.WorkerReview==null?input.LinearRevision!=journal.Revision||!McpName(functionName)||
                NativeEditPlan("method-bind",target,stored,author.Role)==null:p.WorkerReview.Proposal.Native?.Kind!="method-bind"))
        {Cancel(p);return Results.StatusCode(403);}
        if(functionName!=null&&stored.ValueKind==JsonValueKind.Object&&stored.TryGetProperty("reference",out _)&&
            (p.WorkerReview==null?!DirectReference(author,target,stored,input.LinearRevision):
                p.WorkerReview.Proposal.Native?.Kind!="reference-function"))
        {Cancel(p);return Results.StatusCode(403);}
        // First owner Save uses the existing five-change Blueprint creation plan.
        // Validate at submit as well as on the editor's initial discovery.
        if(functionName!=null&&stored.ValueKind==JsonValueKind.Object&&stored.TryGetProperty("calls",out var sequence)&&
           (p.WorkerReview==null||FunctionCreation.LinearCalls(sequence))&&
           ((p.WorkerReview==null&&(!FunctionCreation.LinearCalls(sequence)||input.LinearRevision!=journal.Revision))||!WidgetOwner(author.Role)||
            functions!.GameWidgets!=Widgets||functions.BindingSpec(journal,t=>McpTargetVisible(author.Role,t),true)==null||
            functions.WidgetFunctionPlan(target,stored,journal.Contains,t=>McpTargetVisible(author.Role,t),t=>MayWrite(author,t))==null))
        {Cancel(p);return Results.Conflict(new{error="순차 함수의 입력·호출 또는 권한이 바뀌었습니다. 다시 확인하세요."});}
        var providerName=functions?.ProviderMarker(target);
        var semanticMarker=semantic?.Marker(target);
        var viewMarker=catalog.ViewSettings.Marker(target);
        if(!CompatiblePlacement(author.Role,target,stored)){
            Cancel(p);return Results.Conflict(new{error="등록한 View의 스키마·기능·타깃과 연결할 객체를 확인하세요."});
        }
        var kindMarker=kinds?.Marker(target);
        var contractMarker=contracts?.Marker(target);
        var addedSpecialization=targetBodies?.Find(target);
        bool firstTargetBody=addedSpecialization is not null&&!journal.Contains(target);
        if(targetBodies?.FindPresence(target) is { } presenceSlot&&
            JsonElement.DeepEquals(targetBodies.PresenceValue(presenceSlot,journal).Value,stored))
        {Cancel(p);return Results.Conflict(new{error="No net change",code="no_change"});}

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
        {Cancel(p);return Results.Conflict(new {error=catalog.ViewSettings.DependencyBlocker(target,stored)??
            (target.FieldId==NativeViewComposition.Field?"Invalid View composition: require distinct active child Views, supported layout and at most one project opening View":"Invalid View settings or another confirmed project opening View; clear that assignment first"),code="view_settings_invalid"});}
        if(target.FieldId==SchemaParentCatalog.Field&&(schemaParents is null?"Schema is not admitted for local contract migration":schemaParents.MigrationBlocker(target,stored)) is { } schemaBlocker)
        {Cancel(p);return Results.Conflict(new {error=schemaBlocker,code="schema_inheritance_invalid"});}
        if(SchemaParentCatalog.IsValue(target)&&input.Version==0&&(!TypedDataCatalog.Shape(stored)||!TypedDataCatalog.Local(stored)))
        {Cancel(p);return Results.Conflict(new {error="No net change",code="no_change"});}
        var ownedMarker=typedData?.OwnedTrees?.Marker(target);
        var documentGroup=blueprints.Document(target);
        RevisionChange[]? initialView=null;
        if(functions!=null&&target==functions.EntryBody&&p.WorkerReview==null&&stored.ValueKind==JsonValueKind.Object&&
           stored.TryGetProperty("screenView",out var screenDefinition)){
            FunctionCreation.Panel? requested;
            try{requested=screenDefinition.Deserialize<FunctionCreation.Panel>();}
            catch(JsonException){requested=null;}
            if(input.LinearRevision!=journal.Revision||!MenuOwner(author.Role)||requested?.Linked!=true||
                !JsonElement.DeepEquals(stored,JsonSerializer.SerializeToElement(new{screenView=requested}))||
                NativeEditPlan("game-panel",target,screenDefinition,author.Role) is not {} plan)
            {Cancel(p);return Results.Conflict(new{error="확정 리비전이나 함수 계약이 달라졌습니다. 화면 초안을 유지했습니다."});}
            initialView=plan.Changes;stored=initialView[0].Value;
        }
        if(functions!=null&&p.WorkerReview==null&&(functions.IsScreenMarker(target)||functions.IsStateMarker(target))){
            // The owner and an approved worker must produce exactly the same
            // declaration and value rows. A proposal contains no draft values.
            bool state=functions.IsStateMarker(target);
            McpNativePlan? declaration=null;
            if((state?functions.CanDeclareState:functions.CanAddScreen)&&WidgetOwner(author.Role)&&input.LinearRevision==journal.Revision){
                try{
                    bool exact=state?
                        stored.Deserialize<FunctionCreation.StateDefinition>() is {Root:not null,Id:not null,Label:not null,Type:not null} slot&&
                        slot.Initial.ValueKind!=JsonValueKind.Undefined&&JsonElement.DeepEquals(stored,JsonSerializer.SerializeToElement(slot)):
                        stored.Deserialize<FunctionCreation.ScreenDefinition>() is {Root:not null,Id:not null,Title:not null,Buttons:not null} page&&
                        JsonElement.DeepEquals(stored,JsonSerializer.SerializeToElement(page));
                    if(exact)declaration=NativeEditPlan(state?"widget-state":"widget-screen",target,stored,author.Role);
                }catch(JsonException){}
            }
            if(declaration==null){Cancel(p);return Results.Conflict(new{error="이름, 값 타입, 연결 또는 확정 리비전을 확인하세요. 초안을 유지했습니다."});}
            initialView=declaration.Changes;
        }
        var planned=initialView??(p.WorkerReview?.Proposal.Native is {Adoption:not null} migration?
            (JsonElement.DeepEquals(stored,migration.Changes[0].Value)&&NativeReviewActive(p.WorkerReview)?migration.Changes:null):
            functions?.IsRewire(target)==true?PlanChain(author,target,stored):functions?.IsMembership(target)==true?
            (functions.GameWidgets==Widgets&&WidgetOwner(author.Role)&&functions.BindingSpec(journal,t=>McpTargetVisible(author.Role,t),true)!=null?
                functions.MembershipPlan(target,stored,journal.Revision,journal.Get):null):
            p.WorkerReview?.Proposal.Native?.Kind=="widget-button"?
            functions!.ButtonPlan(stored.Deserialize<FunctionCreation.ButtonDefinition>()!,journal.Contains,journal.Get):
            p.WorkerReview?.Proposal.Native?.Kind=="widget-screen"?
            functions!.ScreenPlan(stored.Deserialize<FunctionCreation.ScreenDefinition>()!,journal.Contains,journal.Get):
            p.WorkerReview?.Proposal.Native?.Kind=="widget-state"?
            functions!.StatePlan(stored.Deserialize<FunctionCreation.StateDefinition>()!,journal.Contains,journal.Get):
            p.WorkerReview?.Proposal.Native?.Binding is {} linkSpec?
            (JsonElement.DeepEquals(stored,p.WorkerReview.Proposal.Native.Changes[0].Value)?
                functions!.BindingPlan(linkSpec,journal.Contains,journal.Get):null):
            p.WorkerReview?.Proposal.Native?.Panel is {} panel?
            (JsonElement.DeepEquals(stored,p.WorkerReview.Proposal.Native.Changes[0].Value)?
                functions!.PanelPlan(panel,journal.Contains,journal.Get(functions.EntryBody)):null):
            input.Document is { } submitted?
            blueprints.FirstCallPlan(new(target,input.Version,stored),new(pairedGroup!.Target,submitted.Version,submitted.Value),
                key=>journal.Contains(key)?journal.Get(key):null):
            documentGroup is not null?blueprints.DocumentPlan(documentGroup,stored,key=>journal.Contains(key)?journal.Get(key):null):
            blueprints.CapturedReturns.IsMarker(target)?blueprints.CapturedReturns.Plan(target,stored,journal):ownedMarker is not null?typedData!.OwnedTrees!.Plan(target,stored,key=>journal.Contains(key)?journal.Get(key):null):viewMarker is not null?catalog.ViewSettings.Plan(target,stored,journal.Contains):functions?.IsReorder(target)==true?blueprints.PlanReorder(target,stored,key=>journal.Contains(key)?journal.Get(key):null):functions?.IsContractEdit(target)==true?functions.PlanEdit(target,stored,key=>journal.Contains(key)?journal.Get(key):null):contractMarker is not null||contracts?.IsEdit(target)==true||contracts?.IsAttachment(target)==true?
            contracts!.Plan(target,stored,key=>journal.Contains(key)?journal.Get(key):null):kindMarker is not null?kinds!.Plan(target,stored,journal.Contains):semanticMarker is not null?semantic!.Plan(target,stored,key=>journal.Contains(key)?journal.Get(key):null):providerName is not null?functions!.PlanProvider(target,stored,key=>journal.Contains(key)?journal.Get(key):null):functionName is not null?(p.WorkerReview?.Proposal.Native?.Site is {} callSite?functions!.GamePlan(target,stored,journal.Contains,journal.Get(functions.EntryBody),callSite):functions!.Plan(target,stored,journal.Contains)):blueprints.TargetGraphs.Marker(target)||blueprints.TargetGraphs.Lifecycle(target)?blueprints.Plan(target,stored,journal):insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localMetadata||routeEdit||enumEdit||relocation?blueprints.Plan(target,stored,journal):createdName is null?(typedData?.IsGrouped(target)==true?typedData.Plan(target,stored,journal.Get):
                Valid(target,stored)?new RevisionChange[]{new(target,input.Version,stored)}:null):
            creation!.Plan(target,stored,journal));
        if(documentGroup is not null&&planned is not null&&!planned.Skip(1)
            .Select(change=>new TargetBasis(change.Target.ObjectId,change.Target.FieldId,change.BaseVersion)).SequenceEqual(p.Basis))planned=null;
        if(lifecycleCell?.Inserted?.Local!=null&&planned is [_,var restoredPin]&&
            (!MayWrite(author,restoredPin.Target)||!p.Basis.Contains(new TargetBasis(restoredPin.Target.ObjectId,restoredPin.Target.FieldId,restoredPin.BaseVersion))))
        {Cancel(p);return Results.Conflict(new{error="반환 위치를 함께 승인한 경우에만 복원할 수 있습니다.",code="return_scope"});}
        if(planned is not null&&functions?.IsReorder(target)==true&&!blueprints.ValidateReorderDraft(planned,key=>journal.Contains(key)?journal.Get(key):null))planned=null;
        if(kinds?.InUse(target,stored,journal.Targets,t=>journal.Get(t).Value)==true)
        {
            Cancel(p);
            return Results.Conflict(new{error="사용 중인 종류 항목입니다. 연결된 값 또는 호출을 먼저 변경하세요. 초안을 유지했습니다.",code="kind_in_use"});
        }
        if(planned is null)
        {
            Cancel(p);
            if(functions?.IsRewire(target)==true)return Results.Conflict(new{error="확정 리비전 또는 호출 계약이 다릅니다. 조합을 다시 여세요.",code="composition_stale"});
            if(pairedGroup!=null)return Results.Conflict(new{error="로컬 이름·반환식·입력 연결과 기존 소비 위치를 확인하세요. 초안을 유지했습니다.",code="first_call_invalid"});
            if(documentGroup is not null)return Results.Conflict(new{error="공유 정의의 이름·형식·호출 위치 또는 원본이 맞지 않습니다. 외부 호출 없는 단순 반환식만 지원합니다. 초안을 유지했습니다.",code="document_function"});
            if(lifecycleCell?.Inserted?.Local!=null)return Results.Conflict(new{error="연결된 소비자가 남아 있거나 이전 반환을 복구할 수 없습니다. 먼저 출력 연결을 확인하세요.",code="local_call_used"});
            if(insertedSlot!=null&&BlueprintInsertion.LocalValue(stored))return Results.Conflict(new {error="문서의 확정 정의와 앞선 출력, 입력 형식을 확인한 후 다시 선택하세요. 초안을 유지했습니다.",code="local_call_contract"});
            if(insertedSlot?.IsCall==true)return Results.Conflict(new{error="입력 이름·순서·형식과 반환 계약이 같은 기능만 교체할 수 있습니다. 기존 인수와 초안을 유지했습니다.",code="call_contract"});
            if(creation?.DocumentCreation(target)==true)return Results.Conflict(new{error="UI 문서 이름, 기준 크기, 최상위 배치 또는 패널 수를 확인하세요.",code="ui_document_invalid"});
            if(creation?.EmbedCreation(target)==true)return Results.Conflict(new{error="참조 UI의 권한, 최상위 배치, 순환 및 크기 제한을 확인하세요.",code="embed_invalid"});
            if(creation?.ImageCreation(target)==true)return Results.Conflict(new{error="이미지 이름, 그림 원본, 표시 크기, 배율과 부모 패널을 확인하세요.",code="image_invalid"});
            if(creation?.TextCreation(target)==true)return Results.Conflict(new{error="텍스트 이름, 표시 글자, 부모 패널 또는 배치 개수 제한을 확인하세요.",code="text_invalid"});
            if(creation?.SpriteCreation(target)==true)return Results.Conflict(new{error="그림 이름 중복, 원본 PNG 또는 영역과 배치 개수 제한을 확인하세요. 초안을 유지했습니다.",code="sprite_invalid"});
            if(creation?.LanguageCreation(target)==true)return Results.Conflict(new{error="정의 이름이 중복되거나 언어 값이 유효하지 않습니다. 초안을 유지했습니다.",code="definition_invalid"});
            if(ownedMarker is not null)return Results.Conflict(new{error="Owned tree structure, exact sibling values or Undo basis differs; input retained",code="owned_tree_invalid"});
            if(PrivateSlotCopy.Target(target))return Results.Conflict(new{error="Private copy donor, owner slot or exact Undo dependency basis changed; input retained",code="private_copy_dependency"});
            if(semantic?.Transfer(target) is not null)return Results.Conflict(new{error="The exact confirmed declaration or its dependencies changed; transfer draft retained",code="pack_transfer_dependency"});
            if((lifecycleCell is not null||grouped||localMetadata)&&stored.ValueKind is JsonValueKind.True or JsonValueKind.False)
                return Results.Conflict(new {error="Native graph or dependent value prevents cell removal/restore",code="graph_dependency"});
            if(relocation)return Results.Conflict(new {error="Native movement/copy dependency or exact source/destination is incompatible; draft retained",code="graph_dependency"});
            if(routeEdit&&blueprints.FindScope(target.ObjectId)?.Routes?.IsTransfer(target)==true)
                return Results.Conflict(new {error="Native scope transfer is incompatible; draft retained",code="graph_dependency"});
            if(routeEdit&&blueprints.FindScope(target.ObjectId)?.Routes is { } propertyEditor&&propertyEditor.PropertyProjection(target))
                return Results.Conflict(new {error=propertyEditor.PropertyLifecycle(target)?"Native property cell is connected or its exact execution edge/identity changed; draft retained":"Native property input/output contract or execution order is incompatible; draft retained",code="graph_dependency"});
            if(target.FieldId==FunctionCreation.ContractReorder)
                return Results.BadRequest(new {error=stored.ValueKind==JsonValueKind.String&&(stored.GetString()!.Contains("\"outputs\"",StringComparison.Ordinal)||stored.GetString()!.Contains("\"body\"",StringComparison.Ordinal))?
                    "Invalid native return migration: provide an exact typed replacement body and one explicit compatible existing out for each current return consumer":
                    "Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call"});
            return Results.BadRequest(new {error="Invalid field value"});
        }
        if(functions?.PrivateSlots?.AllowsIndependent(new RevisionCommit(id,author.Role.Name,journal.Revision+1,planned,p.WorkerReview?.Origin),presentation)==false)
        {Cancel(p);return Results.Conflict(new{error="Active private copy or its owner slot must remain intact; input retained",code="private_copy_dependency"});}
        if(presentation.Blocker(planned,key=>journal.Contains(key)?journal.Get(key):null) is { } presentationBlocker)
        {Cancel(p);return Results.Conflict(new{error=presentationBlocker,code="presentation_dependency"});}
        if(semantic?.TypedTransfer is { } movedTransfer&&movedTransfer.MovedFieldCommand(target)&&
            !movedTransfer.MovedFieldCommit(new RevisionCommit(id,author.Role.Name,journal.Revision+1,planned,p.WorkerReview?.Origin)))
        {Cancel(p);return Results.Conflict(new{error="Moved schema change or retained Undo target budget is not verified",code="typed_transfer_schema"});}
        if(blueprints.IsPropertyMigration(target)&&!blueprints.CanPrepareProperty(new RevisionCommit(id,author.Role.Name,journal.Revision+1,planned,p.WorkerReview?.Origin)))
        {Cancel(p);return Results.Conflict(new{error="Native property schema migration cannot preserve the exact graph and authored contracts",code="property_contract_migration_required"});}
        if(creation?.Lifetime?.Valid(planned,creation)==false)
        {Cancel(p);return Results.Conflict(new {error="Confirmed reference or retired target prevents this change",code="reference_lifetime"});}
        if(journal.Contains(target) && JsonElement.DeepEquals((typedData?.IsGrouped(target)==true?typedData.Project(target,journal):journal.Get(target)).Value,stored)&&
            !(createdName is not null&&(creation!.IsRemove(createdName)||creation.IsRestore(createdName)||creation.IsRename(createdName))))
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
            if(p.WorkerReview is { } reviewedPlan&&(reviewedPlan.Proposal.Native is { } native?
                    !NativeReviewActive(reviewedPlan)||!SameChanges(native.Changes,planned):
                    planned is not [var workerChange]||workerChange.Target!=target))
                {Cancel(p);return Results.Conflict(new{error="Worker proposal scope changed"});}
            if(!ValidWidgetSave(author.Role,planned,p.WorkerReview is null,input.ReplacePicture))
            {Cancel(p);return Results.Conflict(new{error=WidgetSaveError(planned)});}
            var commit=journal.Commit(id,author.Role.Name,planned,p.WorkerReview?.Origin);
            if(functions?.UsesExistingAction(commit)==true)PublishGameWidgets();
            PublishLanguageNames(commit);
            if(ownedMarker is not null)PublishOwned(target.ObjectId,true);

            foreach(string graph in blueprints.LastPropertyScopes)
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(graph)))
                    Emit(recipient,new(graph,"$graph"),new{kind="scope-refresh",id=graph});
            if(p.WorkerReview is { } completed)
            {
                workerReviews.Remove(completed.Id);
                completed.Proposal.Confirmed?.TrySetResult();
                foreach(var recipient in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(target.ObjectId)))
                    Emit(recipient,new(target.ObjectId,""),new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
            }
            foreach(string locked in functions?.DrainLocks()??[])
            {
                foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(locked)))
                    Emit(recipient,new(locked,FunctionCreation.ContractEdit),new {kind="contract-lock",id=locked,field=FunctionCreation.ContractEdit});
                PublishReorderState(locked);
            }
            foreach(string called in commit.Changes.Where(change=>BlueprintInsertion.IsCallValue(change.Value)&&blueprints.Find(change.Target)?.IsCall==true).Select(change=>change.Value.GetProperty("feature").GetString()!).Distinct().Where(id=>functions?.IsUnbound(id)==true))
                PublishReorderState(called);
            if(priorProof&&!blueprints.ClosedMigration)foreach(string linked in blueprints.LinkedFunctions())PublishReorderState(linked);
            if(binding is not null)foreach(string linked in blueprints.LinkedInScopes([target.ObjectId]))PublishReorderState(linked);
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
                    foreach(var change in commit.Changes.Skip(2).Where(change=>change.Target==functions.BodyOf(target.ObjectId)))
                    {
                        var body=journal.Get(change.Target);
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(change.Target.ObjectId)))
                            Emit(recipient,change.Target,new {kind="committed",id=change.Target.ObjectId,field=change.Target.FieldId,body.Version,body.Value,revision=commit.Revision});
                    }
                    foreach(var group in commit.Changes.Skip(2).Where(change=>blueprints.Find(change.Target)?.IsCall==true).GroupBy(change=>change.Target.ObjectId))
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
                            var insertion=scope.Insertion!;
                            var owners=group.Select(change=>insertion.Find(change.Target)!.Key).ToArray();
                            var migratedBindings=commit.Changes.Skip(2).Where(change=>change.Target.ObjectId==group.Key&&insertion.FindBinding(change.Target) is not null).ToArray();
                            foreach(var change in migratedBindings)
                            {
                                var confirmed=journal.Get(change.Target);
                                Emit(recipient,change.Target,new {kind="committed",id=change.Target.ObjectId,field=change.Target.FieldId,
                                    confirmed.Version,confirmed.Value,canWrite=recipient.Role.Write,revision=commit.Revision});
                            }
                            var bindings=insertion.Bindings().Where(binding=>binding.Owner is { } owner&&owners.Contains(owner.Key)||migratedBindings.Length>0).ToArray();
                            var relations=insertion.Bindings().Select(binding=>binding.Target)
                                .Concat(blueprints.VisibleCells(group.Key,journal).Select(cell=>cell.Presence))
                                .Concat(blueprints.Slots(group.Key,journal).Where(slot=>!journal.Contains(slot.Target)).Select(slot=>slot.Target))
                                .Concat(insertion.LocalMetadata()).Distinct().ToDictionary(key=>key.FieldId,key=>Related(key).Select(item=>item.FieldId).ToArray(),StringComparer.Ordinal);
                            if(blueprints.SerialGroup(group.Key) is { } serial)relations[serial.FieldId]=Related(serial).Select(item=>item.FieldId).ToArray();
                            Emit(recipient,view,new{kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=currentView.Version,graph=projection,graphRevision=projectionRevision,
                                bindingOwners=owners,bindingFields=bindings.Select(binding=>BindingField(insertion,binding,recipient.Role.Write)).ToArray(),relations});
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
                    if(creation!.SchemaViewFor("use:"+creation.KeyForId(used)+":_",journal) is { } schema)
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
            long? typedCursor=null;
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
                // The submit response can beat the leaf deltas. A following
                // Undo needs the basis of the entire acknowledged group.
                typedCursor=author.Cursor;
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
            if((target.FieldId==NativePresentation.ConceptLabels||target.FieldId==NativePresentation.Icon||target.FieldId.StartsWith(NativePresentation.ArgumentPrefix,StringComparison.Ordinal)||target.FieldId==NativePresentation.ReturnLabel||target.FieldId.StartsWith(NativePresentation.SchemaFieldPrefix,StringComparison.Ordinal))&&presentation.Target(target))
                foreach(var recipient in Viewers(target))
                    Emit(recipient,target,new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
            if(viewMarker is not null||catalog.ViewSettings.Target(target))
            {
                string viewId=viewMarker is null?target.ObjectId:catalog.ViewSettings.Id(viewMarker);
                var priorChildren=catalog.Navigation(viewId,_=>true).Where(edge=>edge.RelationKind=="contain"&&edge.Kind=="view").Select(edge=>edge.Id).ToArray();
                PublishNativeView(viewId);
                if(catalog.ViewSettings.CompositionChildren(viewId) is { } children)
                    foreach(string child in priorChildren.Concat(children).Distinct(StringComparer.Ordinal))
                        foreach(var reader in sessions.Values.Where(s=>s.Role.Read.Contains(child)&&s.Role.Read.Contains(viewId)))
                        {
                            Emit(reader,new(child,"$definition"),new{kind="navigation-updated",id=child,entry=Describe(reader.Role,child),navigation=catalog.Navigation(child,reader.Role.Read.Contains)});
                            Emit(reader,new(child,NativeViewSettings.Presence),new{kind="view-lifecycle",id=child,present=catalog.ViewSettings.Present(child),
                                fields=catalog.ViewSettings.Fields().Where(item=>item.Id==child).Select(item=>new{name=item.Field.Name,canWrite=reader.Role.Write&&catalog.ViewSettings.CanEdit(new(child,item.Field.Name))}).ToArray()});
                        }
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
                    var schema=creation!.SchemaViewFor("use:"+creation.KeyForId(target.ObjectId)+":_",journal)!;PublishSchema(schema,true);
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
                    if(contracts.IsRequirements(target)||contracts.IsIncludes(target)||target.FieldId.StartsWith(ContractAuthoring.MemberPrefix,StringComparison.Ordinal))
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
                {
                    Emit(recipient,new(target.ObjectId,"$definition"),new CatalogDefinitionNotice("catalog-definition",target.ObjectId,"$definition",definition.Version,definition.Value));
                    if(FullRole(recipient.Role))
                        Emit(recipient,target,new NominalTypesNotice("nominal-types-updated",creation?.TypeChoices(recipient.Role.Read.Contains)??[]));
                }
            }
            var targetGraphEntry=blueprints.TargetGraphs.Marker(target)?blueprints.TargetGraphs.Entries.SingleOrDefault(entry=>entry.Marker==target):blueprints.TargetGraphs.ForScope(target.ObjectId);
            bool graphCreated=targetGraphEntry is not null&&blueprints.TargetGraphs.Marker(target);
            if(graphCreated)PublishTargetGraph(targetGraphEntry!);
            if(firstTargetBody)
            {
                PublishTargetBody(addedSpecialization!);
                PublishBodyLifecycle(addedSpecialization!);
            }
            if(targetBodies?.FindPresence(target) is { } lifecycleSlot)PublishBodyLifecycle(lifecycleSlot);
            object notice;
            if(functions?.IsRewire(target)==true){
                var view=planned[1].Target;
                var graph=journal.Get(view);
                foreach(var recipient in Viewers(view))
                    Emit(recipient,view,new{kind="committed",id=view.ObjectId,field=view.FieldId,graph.Version,graph.Value,
                        revision=commit.Revision,graph=Graph(view,graph.Value),graphRevision=GraphRevision(view)});
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(functions?.IsMembership(target)==true){
                var member=stored.Deserialize<FunctionCreation.WidgetPresence>()!;
                if(member.Active)PublishGameWidgets();
                foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(member.Id)&&FullRole(s.Role))){
                    if(member.Active)Advertise(recipient,member.Id);
                    else Emit(recipient,target,new ObjectCreatedNotice("object-removed",member.Id));
                }
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(functions?.IsScreenMarker(target)==true||functions?.IsStateMarker(target)==true||p.WorkerReview?.Proposal.Native is {Kind:"widget-button"}){
                PublishGameWidgets();
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId=p.WorkerReview?.Proposal.Native?.Subject??planned[1].Target.ObjectId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(target.FieldId==NativePresentation.ConceptLabels)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=presentation.PreviousConceptValue(target.ObjectId)};
            else if(target.FieldId==NativeViewComposition.Field)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=catalog.ViewSettings.PreviousComposition(target.ObjectId)};
            else if(viewMarker is not null)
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
                    Emit(recipient,new(contractId,"$definition"),new NominalTypesNotice("nominal-types-updated",creation?.TypeChoices(recipient.Role.Read.Contains)??[]));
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
                    Emit(recipient,new(target.ObjectId,target.FieldId),new NominalTypesNotice("nominal-types-updated",creation?.TypeChoices(recipient.Role.Read.Contains)??[]));
                }
                notice=new {kind="kind-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,createdId=kindId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(semanticMarker is { } newSemantic)
            {
                var declarations=commit.Changes.Where(change=>semantic!.Marker(change.Target) is not null).Select(change=>
                {
                    var marker=semantic!.Marker(change.Target)!.Value;
                    return semantic.ReadCreated(marker.Kind,marker.Name,journal,change.Target);
                }).ToArray();
                foreach(var declaration in declarations)PublishSemantic(declaration);
                string createdId=semantic!.DeclarationId(declarations[0]);
                foreach(var declaration in declarations)
                    if(declaration.Parent is { } parent)
                    {
                        catalog.SetParent(semantic.DeclarationId(declaration),parent);
                        foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(parent)))
                            Emit(recipient,new(parent,SemanticDeclarationCreation.Parent),new {kind="navigation-updated",id=parent,navigation=catalog.Navigation(parent,recipient.Role.Read.Contains)});
                    }
                foreach(var declaration in declarations)
                {
                    string declarationId=semantic.DeclarationId(declaration);
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(declarationId)))Advertise(recipient,declarationId);
                }
                if(semantic.Transfer(target) is not null||semantic.BundleChild(target) is not null)
                {
                    foreach(var edge in commit.Changes.Where(change=>SemanticDeclarationCreation.IsRelation(change.Target)))
                    {
                        string owner=edge.Target.ObjectId,destination=SemanticDeclarationCreation.RelationDestination(edge.Target);
                        catalog.SetRelationship(owner,SemanticDeclarationCreation.RelationKind(edge.Target),destination,edge.Value.GetBoolean());
                        var relation=journal.Get(edge.Target);
                        foreach(var recipient in Viewers(edge.Target))
                        {
                            Emit(recipient,edge.Target,new{kind="committed",proposal=p.Id,id=owner,field=edge.Target.FieldId,relation.Version,relation.Value,
                                canWrite=MayWrite(recipient,edge.Target),participant=author.Role.Name,revision=commit.Revision});
                            Emit(recipient,edge.Target,new{kind="navigation-updated",id=owner,entry=Describe(recipient.Role,owner),navigation=catalog.Navigation(owner,recipient.Role.Read.Contains)});
                        }
                    }
                }
                if(semantic.Transfer(target) is not null)
                {
                    foreach(var retirement in commit.Changes.Where(change=>change.Target.FieldId==SemanticDeclarationCreation.Presence&&change.Value.ValueKind==JsonValueKind.False))
                    foreach(var recipient in sessions.Values.Where(session=>CanReceive(session.Role,retirement.Target)))
                    {
                        string moved=retirement.Target.ObjectId;
                        Emit(recipient,retirement.Target,new CatalogEntryNotice("catalog-entry",moved,Describe(recipient.Role,moved)));
                        Emit(recipient,retirement.Target,new{kind="semantic-presence",id=moved,present=false});
                    }
                }
                notice=new {kind="semantic-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(ownedMarker is not null)
                notice=new {kind="owned-tree-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,revision=commit.Revision,participant=author.Role.Name};
            else if(providerName is not null)
            {
                if(PrivateSlotCopy.Target(target)&&functions!.PrivateSlots?.Record(target) is { } privateCopy)
                {
                    PublishPrivateCopy(privateCopy);
                    notice=new {kind="private-copy-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                        version=saved.Version,createdId=privateCopy.Implementation,active=privateCopy.Active,owner=privateCopy.Owner,revision=commit.Revision,participant=author.Role.Name};
                }
                else
                {
                    var provider=functions!.AdditionalProviders().Single(item=>item.Name==providerName);
                    PublishAdditionalProvider(provider);
                    string implementation=functions.BodyTarget(providerName).ObjectId;
                    foreach(var recipient in sessions.Values.Where(session=>session.Role.Read.Contains(implementation)))Advertise(recipient,implementation);
                    PublishModuleChoice(provider.Feature);
                    notice=new {kind="provider-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                        version=saved.Version,createdId=implementation,revision=commit.Revision,participant=author.Role.Name};
                }
            }
            else if(functionName is not null)
            {
                PublishFunction(functionName);
                if(FunctionCreation.PublishedGraphs(commit.Changes)){
                    foreach(var pair in functions!.FlowPairs(commit.Changes[4..])){
                        var view=pair.Graph.Target;
                        var graph=journal.Get(view);
                        foreach(var recipient in Viewers(view))
                            Emit(recipient,view,new{kind="committed",id=view.ObjectId,field=view.FieldId,graph.Version,graph.Value,
                                revision=commit.Revision,graph=Graph(view,graph.Value),graphRevision=GraphRevision(view)});
                    }
                }else if(p.WorkerReview?.Proposal.Native?.Adoption!=null)
                    foreach(var edge in commit.Changes.Skip(4)){
                        var current=journal.Get(edge.Target);
                        foreach(var recipient in Viewers(edge.Target))
                            Emit(recipient,edge.Target,new{kind="committed",id=edge.Target.ObjectId,field=edge.Target.FieldId,
                                current.Version,current.Value,revision=commit.Revision,participant=author.Role.Name});
                    }
                if(p.WorkerReview?.Proposal.Native?.Binding!=null)PublishGameWidgets();
                if(p.WorkerReview?.Proposal.Native?.Panel is {Buttons.Length:1})PublishGameWidgets();
                else if(p.WorkerReview?.Proposal.Native?.Panel is {} screen)
                {
                    string second=screen.Buttons[1].Function;
                    PublishFunction(second);
                    PublishGameWidgets();
                    string id2=functions!.ContractTarget(second).ObjectId;
                    foreach(var recipient in sessions.Values.Where(s=>s.Role.Read.Contains(id2))){
                        Advertise(recipient,id2);Advertise(recipient,functions.BodyTarget(second).ObjectId);
                    }
                    var added=functions.ImportView(second,journal);
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="field-created",id=target.ObjectId,field=added.Name,
                            version=journal.Get(functions.ImportTarget(second)).Version,value=added.Value,type=added.Type,canWrite=false});
                }
                if(p.WorkerReview?.Proposal.Native is {Site:not null} or {Panel:not null})
                {
                    var entry=functions!.EntryBody;var updated=journal.Get(entry);
                    foreach(var recipient in Viewers(entry))
                        Emit(recipient,entry,new{kind="committed",id=entry.ObjectId,field=entry.FieldId,updated.Version,updated.Value,revision=commit.Revision});
                    if(functions.GameWidgets!=null)
                        foreach(var recipient in Viewers(entry))
                            Emit(recipient,entry,new{kind="contract-lock",id=entry.ObjectId,field=entry.FieldId});
                }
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
                PublishUnboundCall(commit);
                if(functions.IsScopedProvider(feature))PublishModuleChoice(feature);
                notice=new {kind="function-committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,createdId=feature,implementationId=implementation,revision=commit.Revision,participant=author.Role.Name};
            }
            else if(blueprints.CapturedReturns.IsMarker(target))
            {
                var group=blueprints.CapturedReturns.Groups(target.ObjectId).Single(g=>g.Target==target);
                foreach(var recipient in Viewers(p))
                foreach(var body in group.Bodies.Where(t=>CanReceive(recipient.Role,t)))
                {
                    var confirmed=journal.Get(body);
                    EmitProposal(recipient,p,new{kind="committed",proposal=p.Id,id=body.ObjectId,field=body.FieldId,
                        version=confirmed.Version,value=confirmed.Value,participant=author.Role.Name,revision=commit.Revision});
                }
                var current=blueprints.CapturedReturns.View(group,journal);
                notice=new{kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=current.Version,value=current.Value,participant=author.Role.Name,revision=commit.Revision,
                    previousValue=blueprints.CapturedReturns.Previous(group,journal)};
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
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=presentation.ProjectGraph(scope.Id,scope.View(journal),journal),graphRevision=scope.Revision(journal)});
                }
                PublishFlow(p,editor);
                if((edit.RootAsync||edit.RootPublic)&&editor.RootAsync is { } root)
                    foreach(var recipient in Viewers(p).Where(s=>s.Role.Read.Contains(root.Feature)))
                        Emit(recipient,new(root.Feature,"$contract"),new CatalogEntryNotice("catalog-entry",root.Feature,Describe(recipient.Role,root.Feature)));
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
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=presentation.ProjectGraph(scope.Id,scope.View(journal),journal),graphRevision=scope.Revision(journal)});
                }
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision};
            }
            else if(routeEdit)
            {
                var scope=blueprints.FindScope(target.ObjectId)!;
                var view=scope.ViewTarget;var viewValue=journal.Get(view);
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph=presentation.ProjectGraph(scope.Id,scope.View(journal),journal),graphRevision=scope.Revision(journal)});
                if(scope.Routes!.PropertyProjection(target)||scope.Routes.IsTransfer(target)||scope.Routes.IsInner(target)||scope.Routes.TracksTransfer)PublishFlow(p,scope.Routes);
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=scope.Routes!.Previous(target)};
            }
            else if(insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localMetadata)
            {
                if(pairedGroup!=null)
                {
                    var definitions=journal.Get(pairedGroup.Target);
                    foreach(var recipient in Viewers(pairedGroup.Target))
                        Emit(recipient,pairedGroup.Target,new{kind="committed",id=target.ObjectId,field=pairedGroup.Target.FieldId,
                            definitions.Version,definitions.Value,previousValue=PreviousDocument(pairedGroup),
                            firstCallPresence=pairedGroup.FirstCallPresence?.FieldId,revision=commit.Revision});
                }
                else if(lifecycleCell?.Inserted?.Local!=null&&commit.Changes is [_,var restored])
                {
                    var result=journal.Get(restored.Target);
                    foreach(var recipient in Viewers(restored.Target))
                        Emit(recipient,restored.Target,new{kind="committed",id=target.ObjectId,field=restored.Target.FieldId,result.Version,result.Value,revision=commit.Revision,participant=author.Role.Name});
                }
                if(insertedSlot is not null&&input.Version==0)
                {
                    // Apply installed the exact code or compound variant.
                    insertedSlot=blueprints.Find(target)!;
                    PublishInsertedSource(insertedSlot);
                    var cell=blueprints.FindCell(new(insertedSlot.Target.ObjectId,"cell:presence:"+insertedSlot.Key))!;
                    var presence=blueprints.Presence(cell,journal);
                    var addedFields=new List<object>();
                    foreach(var record in insertedSlot.Generated?Array.Empty<BlueprintInsertion.SourceRecord>():insertedSlot.Records)
                    {
                        var source=journal.Get(record.Target);
                        addedFields.Add(new {field=record.Target.FieldId,source.Version,source.Value,type=AuthoredSourceTarget.Type,
                            related=Related(record.Target).Select(item=>item.FieldId).ToArray()});
                    }
                    addedFields.Add(new {field=cell.Presence.FieldId,presence.Version,presence.Value,
                        type=insertedSlot.IsCompound?OverlayCompound.Type:BlueprintInsertion.PresenceType,
                        related=Related(cell.Presence).Select(item=>item.FieldId).ToArray()});
                    foreach(var slot in blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)))
                        addedFields.Add(new {field=slot.Target.FieldId,version=0,value=(object?)null,type=BlueprintInsertion.Type,callKey=slot.Key,
                            allowCompound=slot.AllowsCompound,callInput=slot.Parent.Length==0,
                            slotOutputs=ScriptOutputs(slot),
                            guards=blueprints.Insertion(slot.Target)!.SlotGuards(slot).Select(item=>item.FieldId).ToArray(),related=Related(slot.Target).Select(item=>item.FieldId).ToArray()});
                    var insertion=blueprints.Insertion(target)!;
                    var relations=blueprints.VisibleCells(target.ObjectId,journal).ToDictionary(item=>item.Presence.FieldId,
                        item=>Related(item.Presence).Select(key=>key.FieldId).ToArray(),StringComparer.Ordinal);
                    if(blueprints.SerialGroup(target.ObjectId) is { } serial)
                        relations.Add(serial.FieldId,Related(serial).Select(item=>item.FieldId).ToArray());
                    foreach(var slot in blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)))
                        relations[slot.Target.FieldId]=Related(slot.Target).Select(key=>key.FieldId).ToArray();
                    if(insertedSlot.IsCall||insertedSlot.Local!=null)relations[target.FieldId]=Related(target).Select(key=>key.FieldId).ToArray();
                    foreach(var entry in insertion.Bindings())
                        relations[entry.Target.FieldId]=Related(entry.Target).Select(key=>key.FieldId).ToArray();
                    foreach(var presenceTarget in insertion.LocalMetadata())relations[presenceTarget.FieldId]=Related(presenceTarget).Select(key=>key.FieldId).ToArray();
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="cell-inserted",id=target.ObjectId,
                            callField=target.FieldId,canRelink=insertion.CanRelink(insertedSlot,saved.Value),
                            fields=addedFields.Concat(insertion.Bindings().Select(entry=>BindingField(insertion,entry,recipient.Role.Write))).ToArray(),relations});

                }
                if(localCreation||localMetadata)
                {
                    var insertion=blueprints.Insertion(target)!;
                    var relations=insertion.Bindings().Select(entry=>entry.Target).Concat(insertion.LocalMetadata())
                        .Concat(blueprints.Slots(target.ObjectId,journal).Where(slot=>!journal.Contains(slot.Target)).Select(slot=>slot.Target))
                        .Concat(blueprints.VisibleCells(target.ObjectId,journal).Select(cell=>cell.Presence))
                        .Distinct().ToDictionary(key=>key.FieldId,key=>Related(key).Select(item=>item.FieldId).ToArray(),StringComparer.Ordinal);
                    if(blueprints.SerialGroup(target.ObjectId) is { } serial)
                        relations[serial.FieldId]=Related(serial).Select(key=>key.FieldId).ToArray();
                    foreach(var recipient in Viewers(p))
                        EmitProposal(recipient,p,new {kind="cell-inserted",id=target.ObjectId,
                            fields=insertion.Bindings().Select(entry=>BindingField(insertion,entry,recipient.Role.Write))
                                .Concat(insertion.LocalMetadata().Select(key=>LocalMetadataField(insertion,key,recipient.Role.Write))).ToArray(),relations});
                }
                var view=blueprints.FindScope(target.ObjectId)!.ViewTarget;
                var viewValue=journal.Get(view);
                var graph=Graph(view,viewValue.Value);
                var scopeInsertion=blueprints.Insertion(target)!;
                var slotOptions=binding is not null?null:scopeInsertion.Slots(target.ObjectId).Where(slot=>!journal.Contains(slot.Target))
                    .ToDictionary(slot=>slot.Target.FieldId,slot=>ScriptOutputs(slot),StringComparer.Ordinal);
                var options=binding is not null&&!binding.Alias?null:scopeInsertion.Bindings().ToDictionary(entry=>entry.Target.FieldId,
                    entry=>scopeInsertion.BindingOptions(entry,journal),StringComparer.Ordinal);
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="graph-updated",id=view.ObjectId,field=view.FieldId,version=viewValue.Version,graph,graphRevision=GraphRevision(view),bindingOptions=options,slotOptions,localOutputs=scopeInsertion.LocalOutputs(journal),localChoices=scopeInsertion.LocalChoices(journal)});
                notice=new {kind=localCreation?"local-committed":"committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,graph=(object?)null,
                    previousValue=scopeInsertion.PreviousFeature(target)};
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
                else if(creation.IsRename(createdName))
                {
                    var schema=creation.SchemaViewFor(createdName,journal)!;
                    var removedFields=new List<CreatedField>();var addedFields=new List<CreatedField>();
                    foreach(var change in commit.Changes.Skip(1).Where(change=>change.Target.ObjectId!=schema.Id))
                    {
                        var member=change.Target;var savedField=journal.Get(member);
                        if(change.Value.ValueKind==JsonValueKind.Null)
                        {
                            string type=descriptors[member].Type;
                            descriptors.Remove(member);objectFields[member.ObjectId]=objectFields[member.ObjectId].Where(field=>field.Name!=member.FieldId).ToArray();
                            removedFields.Add(new(member.ObjectId,member.FieldId,savedField.Version,type,savedField.Value));
                        }
                        else
                        {
                            string type=schema.Fields[member.FieldId];var field=new TargetProjectField(member.FieldId,type,true,savedField.Value);
                            descriptors.Add(member,field);objectFields[member.ObjectId]=[..objectFields[member.ObjectId],field];
                            addedFields.Add(new(member.ObjectId,member.FieldId,savedField.Version,type,savedField.Value));
                        }
                    }
                    foreach(var recipient in sessions.Values)
                    foreach(var batch in new[]{(Kind:"fields-removed",Fields:removedFields),(Kind:"fields-created",Fields:addedFields)})
                    {
                        var visible=batch.Fields.Where(field=>recipient.Role.Read.Contains(field.Id)&&CanReadField(recipient.Role,new(field.Id,field.Field))).ToArray();
                        if(visible.Length!=0)Emit(recipient,new(visible[0].Id,visible[0].Field),new FieldsCreatedNotice(batch.Kind,visible));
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
                    foreach(var added in commit.Changes.Skip(1).Where(change=>change.Target.ObjectId!=schema.Id&&change.Target.FieldId==fieldName))
                    {
                        var addedTarget=added.Target;
                        var savedField=journal.Get(addedTarget);
                        string type;
                        if(removed)
                        {
                            type=descriptors[addedTarget].Type;
                            descriptors.Remove(addedTarget);
                            objectFields[addedTarget.ObjectId]=objectFields[addedTarget.ObjectId].Where(field=>field.Name!=fieldName).ToArray();
                        }
                        else
                        {
                            type=schema.Fields[fieldName];
                            var field=new TargetProjectField(fieldName,type,true,savedField.Value);
                            objectFields[addedTarget.ObjectId]=[..objectFields[addedTarget.ObjectId],field];
                            descriptors.Add(addedTarget,field);
                        }
                        addedFields.Add(new(addedTarget.ObjectId,fieldName,savedField.Version,type,savedField.Value));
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
                    if(integrated&&!creation.IsEvolution(createdName))
                    {
                        foreach(var dependency in schema.Fields.Values.Where(creation.McpReference).Distinct())
                        {
                            var required=creation.McpReusable(CreatedValue.NativeType(dependency),journal);
                            if(required==null)continue;
                            foreach(var viewer in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(required.Id)&&s.Role.Read.Contains(target.ObjectId)))
                                Emit(viewer,target,new SchemaEditNotice("schema-updated",target.ObjectId,required));
                        }
                    }
                    if(integrated)
                    {
                        foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(target.ObjectId)))
                        {
                            Emit(recipient,target,new SchemaEditNotice("schema-updated",target.ObjectId,EditorSchema(schema)!));
                            if(schema.Nominal&&!creation.IsEvolution(createdName)&&createdId!=null)
                                Emit(recipient,target,new NominalTypesNotice("nominal-types-updated",creation.TypeChoices(recipient.Role.Read.Contains)));
                        }
                        if(semantic?.TypedTransfer?.MovedSchema(target) is { } alias)
                            foreach(var recipient in sessions.Values.Where(session=>FullRole(session.Role)&&session.Role.Read.Contains(alias)))
                                Emit(recipient,new(alias,"$definition"),new{kind="scope-refresh",id=alias});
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
            else if(documentGroup is not null)
            {
                foreach(var change in commit.Changes.Skip(1))
                {
                    var body=journal.Get(change.Target);
                    foreach(var recipient in Viewers(change.Target))
                        Emit(recipient,change.Target,new {kind="committed",id=target.ObjectId,field=change.Target.FieldId,body.Version,body.Value,revision=commit.Revision});
                }
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousValue=PreviousDocument(documentGroup),firstCallPresence=documentGroup.FirstCallPresence?.FieldId};
            }
            else if(target.FieldId==SemanticDeclarationCreation.Parent)
                notice=new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                    version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,previousParent=semantic!.PreviousParent(target.ObjectId)};
            else notice = new {kind="committed",proposal=p.Id,id=target.ObjectId,field=target.FieldId,
                version=saved.Version,value=saved.Value,participant=author.Role.Name,revision=commit.Revision,graph=Graph(target,saved.Value),graphRevision=GraphRevision(target)};
            foreach(var recipient in Viewers(p)) EmitProposal(recipient,p,notice);
            if(targetGraphEntry is not null&&(graphCreated||blueprints.TargetGraphs.Lifecycle(target)))PublishTargetGraphLifecycle(targetGraphEntry,graphCreated);
            if(!enumEdit&&blueprints.FindScope(target.ObjectId)?.Routes is { } sourceEditor&&sourceEditor.EnumForSource(target) is not null)PublishFlow(p,sourceEditor);
            if(!relocation&&blueprints.FindScope(target.ObjectId) is {Insertion:{SupportsRelocation:true} relocationInsertion}&&blueprints.IsRelocation(relocationInsertion.Relocation.Target)&&
                (insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localMetadata||routeEdit||relocationInsertion.RelocationStructural(target)))
                foreach(var recipient in Viewers(p))
                    EmitProposal(recipient,p,new {kind="relocation-projected",id=target.ObjectId,fields=Array.Empty<object>(),
                        relocation=RelocationField(relocationInsertion,recipient.Role.Write),active=relocationInsertion.Relocation.Active});
            if((insertedSlot is not null||lifecycleCell is not null||grouped||relocation||routeEdit||blueprints.FindScope(target.ObjectId)?.Compound is not null&&blueprints.FindScope(target.ObjectId)?.ViewTarget==target||blueprints.TargetGraphs.Lifecycle(target))&&presentation.Fields(target.ObjectId).Length!=0)
                PublishPresentation(p,target.ObjectId);
            if(contracts?.IsModule(target.ObjectId)==true&&(contracts.IsRequirements(target)||target.FieldId.StartsWith(ContractAuthoring.MemberPrefix,StringComparison.Ordinal)||contracts.IsParent(target)||contracts.IsIncludes(target)))
                PublishPresentation(p,target.ObjectId);
            if(target.FieldId is FunctionCreation.ContractEdit or FunctionCreation.ContractReorder)
            {
                PublishPresentation(p,target.ObjectId);
                foreach(var recipient in Viewers(p).Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(target.ObjectId)))
                    EmitProposal(recipient,p,new CatalogEntryNotice("catalog-entry",target.ObjectId,Describe(recipient.Role,target.ObjectId)));
            }
            foreach(string schemaId in presentation.ChangedSchemaIcons)
            {
                PublishPresentation(p,schemaId);
                foreach(var recipient in Viewers(p).Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(schemaId)))
                    EmitProposal(recipient,p,new CatalogEntryNotice("catalog-entry",schemaId,Describe(recipient.Role,schemaId)));
            }
            PublishCapturedReturns();
            FinishNegotiation(p,journal.Revision);
            Finish(p);
            return Results.Json(SavedResponse(target,saved,commit.Revision,documentGroup is not null||insertedSlot is not null||lifecycleCell is not null||binding is not null||grouped||localCreation||localMetadata||routeEdit||enumEdit||relocation?author.Cursor:typedCursor));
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

    ManagedResourceLedger? managedResources,projectReferences;
    ManagedResourceLedger? Resources(bool create,bool references=false)
    {
        if(homeApproval is null||workspaceKey is null||journal.IsUncertain)throw new InvalidOperationException("Approved Home project required");
        directory.VerifyDirectory();
        ref var ledger=ref (references?ref projectReferences:ref managedResources);
        if(ledger is null)
        {
            bool exists=directory.JournalExists(references?ManagedResourceLedger.ReferenceName:ManagedResourceLedger.Name);
            if(!exists&&!create)return null;
            ledger=new ManagedResourceLedger(directory,!exists,workspaceKey,references);
        }
        return ledger;
    }
    internal object ListProjectReferences()
    {
        lock(gate)return Resources(false,true)?.Load()??ManagedResourceLedger.Empty();
    }
    internal object RegisterProjectReference(ManagedResourceLedger.ImportRequest request)
    {
        lock(gate)
        {
            if(request.Parent!=null||!ManagedResourceLedger.ValidRequest(request)||!ManagedResourceLedger.ReferencePng(request.Item))
                throw new InvalidOperationException("A validated PNG copy is required");
            var ledger=Resources(request.Revision==0,true)??throw new InvalidOperationException("Stale reference collection");
            return ledger.Import(request);
        }
    }
    internal object ReadProjectReference(ManagedResourceLedger.ReadRequest request)
    {
        lock(gate)return Resources(false,true)?.Read(request)??throw new InvalidOperationException("Reference unavailable");
    }
    internal object ChangeProjectReference(ManagedResourceLedger.LayoutRequest request)
    {
        lock(gate)
        {
            if(request.Operation is not ("remove" or "undo")||request.Sources!=null||request.Parent!=null||request.Name!=null)
                throw new InvalidOperationException("Only single reference retirement and restoration are supported");
            return Resources(false,true)?.ChangeLayout(request)??throw new InvalidOperationException("Reference unavailable");
        }
    }
    ManagedResourceLedger.Item[] ReusableAssets()=>projectConfig?.Reusable.SelectMany(row=>row.Value.Assets).ToArray()??[];
    bool ReservedReusableAsset(string id)=>projectConfig?.KnownReusable.Any(row=>row.Assets.Any(item=>item.Id==id))==true;
    ManagedResourceLedger.ExportCopy CombinedResources(long? revision=null)
    {
        var ledger=Resources(false);
        var copy=ledger is null?(revision is null or 0?new ManagedResourceLedger.ExportCopy(0,[],[]):throw new InvalidOperationException("Exact resource revision required")):
            revision is { } expected?ledger.Export(expected):ledger.CurrentExport();
        return ManagedResourceLedger.MergeImported(copy,ReusableAssets());
    }
    bool VerifyCombinedPictures(IEnumerable<RigAssetCatalog.PictureRef> refs)=>ManagedResourceLedger.VerifyExportPictures(CombinedResources(),refs);
    internal object LoadResources()
    {
        lock(gate)
        {
            var data=Resources(false)?.Load()??ManagedResourceLedger.Empty();
            if(ReusableAssets().Length==0)return data;
            var json=JsonSerializer.SerializeToNode(data,new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
            foreach(var item in ReusableAssets())json["items"]!.AsArray().Add(JsonSerializer.SerializeToNode(ManagedResourceLedger.ImportedMetadata(item),new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            return json;
        }
    }
    internal object ImportResource(ManagedResourceLedger.ImportRequest request)
    {
        lock(gate)
        {
            if(!ManagedResourceLedger.ValidRequest(request)||ReservedReusableAsset(request.Item.Id)||registeredPictures.Any(reference=>reference.Id==request.Item.Id&&reference.Hash!=request.Item.Hash))
                throw new InvalidOperationException("Exact bounded resource copy and registered picture hash required");
            var resources=Resources(false);
            if(resources is null&&request.Revision!=0)throw new InvalidOperationException("Stale resource revision");
            return (resources??Resources(true)!).Import(request);
        }
    }
    HashSet<string> ReferencedResources()=>ConfirmedPictureReferences().Concat(rigAssets?.AllPartRefs(journal)??[])
        .Select(reference=>reference.Id).Concat(ConfirmedSounds().Select(sound=>sound.Id)).ToHashSet(StringComparer.Ordinal);
    internal object ChangeResourceLayout(ManagedResourceLedger.LayoutRequest request)
    {
        lock(gate)
        {
            if(ReservedReusableAsset(request.Resource))throw new InvalidOperationException("Imported pack resource identity is reserved");
            var resources=Resources(false);
            if(resources is null&&!ManagedResourceLedger.ValidInitialLayout(request))throw new InvalidOperationException("No managed resource layout");
            return (resources??Resources(true)!).ChangeLayout(request,
                ReferencedResources(),ReservedReusableAsset);
        }
    }
    internal object ChangeResourceContent(ManagedResourceLedger.ContentRequest request)
    {
        lock(gate)return (Resources(false)??throw new InvalidOperationException("No managed resource copy")).ChangeContent(request,
            ReferencedResources());
    }
    internal object ReadResource(ManagedResourceLedger.ReadRequest request)
    {lock(gate)
        {
            if(ReusableAssets().SingleOrDefault(item=>item.Id==request.Resource&&item.Hash==request.Hash) is { } imported)
                return ManagedResourceLedger.ImportedRead(imported);
            return (Resources(false)??throw new InvalidOperationException("No managed resource copy")).Read(request);
        }}
    WidgetLayouts.WaveRef[] ConfirmedSounds()=>(Widgets?.Sounds(journal)??[]).Concat(functions?.CallSounds(journal)??[]).Distinct().ToArray();
    RigAssetCatalog.PictureRef[] ConfirmedPictureReferences()=>(rigAssets?.References(journal)??[]).Concat(Widgets?.Pictures(journal)??[]).Concat(functions?.CallPictures(journal)??[]).Concat(registeredPictures).Concat(ReusableAssets().Select(item=>new RigAssetCatalog.PictureRef(item.Id,item.Hash))).Distinct().ToArray();
    internal void VerifyPictureReferences(bool includeRegistered=true)
    {
        foreach(var pair in rigAssets?.Pairs??[])
            if(pair.Parts is {} parts&&pair.PartRefs(journal) is {Length:>0} meshes)
                pair.VerifyAssembly(journal,journal.Get(parts).Value.GetString()!,MeshSources(meshes));
        if(ConfirmedSounds() is {Length:>0} sounds&&!ManagedResourceLedger.VerifyExportWaves(CombinedResources(),sounds))
            throw new InvalidDataException("Confirmed sound references require exact active WAV copies");
        var refs=includeRegistered?ConfirmedPictureReferences():(rigAssets?.References(journal)??[]).Concat(Widgets?.Pictures(journal)??[]).Concat(functions?.CallPictures(journal)??[]).Distinct().ToArray();
        if(refs.Length!=0&&!VerifyCombinedPictures(refs))
            throw new InvalidDataException("Confirmed picture references require their exact active managed resource copies");
    }
    internal sealed record HomeSnapshot(string Path,long Revision,string Approval,string Digest,ManagedResourceLedger.ExportCopy? Resources=null,string[]? InputActions=null)
    {
        [System.Text.Json.Serialization.JsonIgnore] internal long JournalLength{get;init;}
        [System.Text.Json.Serialization.JsonIgnore] internal NativeContextAction? ValueDeclaration{get;init;}
        [System.Text.Json.Serialization.JsonIgnore] internal int ValueDeltas{get;init;}
        internal bool CanPlay{get;init;}
        internal WidgetLayouts.InputMap? Inputs{get;}=InputActions is null?null:WidgetLayouts.InputRoutes(InputActions);
        internal IReadOnlyDictionary<string,string>? InputRoutes=>Inputs?.Routes;
        internal string[]? InputKeys=>InputRoutes?.Keys.Order(StringComparer.Ordinal).ToArray();
    }
    internal bool ViewPacksSelected {get;}
    internal static TargetCollaborationProbe OpenHome(string store,bool create,byte[]? imported,string approval,string? ownerEnrollment=null,bool restoringResources=false,bool closedDataOnly=false,string? expectedManagedPacks=null,bool expectedManagedAuthoring=false,ProjectViewPacks.Template? packTemplate=null)
    {
        try{return new(store,0,create,true,imported,approval,ownerEnrollment,restoringResources,closedDataOnly:closedDataOnly,expectedManagedPacks:expectedManagedPacks,expectedManagedAuthoring:expectedManagedAuthoring,packTemplate:packTemplate);}
        catch(RevisionCheckpointRestoreException) when(!create)
        {
            // A partially applied semantic index is never reused. Fresh
            // admission acquires the original writer lease and validates
            // every authoritative frame with the original replay path.
            return new(store,0,false,true,imported,approval,ownerEnrollment,restoringResources,allowCheckpoint:false,checkpointStatus:"fallback",closedDataOnly:closedDataOnly,expectedManagedPacks:expectedManagedPacks,expectedManagedAuthoring:expectedManagedAuthoring,packTemplate:packTemplate);
        }
    }
    string[] CurrentHomeTargets()=>projectConfig?.Targets(journal)??homeTargets;
    string[]? ConfirmedInputs()=>Widgets?.Bindings.Any()==true?Widgets.InputActions(journal):
        functions!=null&&targetBodies?.Slots(functions.Anchor,journal).Any(s=>journal.Contains(s.Target))!=true?
            functions.PanelKeys(journal):null;
    internal bool PlayerAvailable{get{lock(gate)return Widgets?.Bindings.Any()==true||ConfirmedInputs() is {} inputs&&(inputs.Length>0||functions?.WidgetRoot!=null);}}
    internal long OpenResourceRevision { get { lock(gate)return managedResources?.CurrentRevision??0; } }
    internal object HomeInfo()
    {
        lock(gate)
        {
            var targets=CurrentHomeTargets();
            return new {name=projectName,revision=journal.Revision,targets,playerAvailable=PlayerAvailable,runnableTargets=targets.Where(target=>target!="linux"||OperatingSystem.IsLinux()).ToArray(),
                resolutionVersion=projectConfig?.ResolutionVersion(journal),configurationVersion=projectConfig?.SettingsVersion(journal)??0,uncertain=journal.IsUncertain,checkpointReplay=journal.Replay,journalOpenMilliseconds};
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
    // Baseline manifests stay empty after a journal creation. Consult the live
    // owner catalog too, without loading source files or creating new grants.
    internal (HashSet<string> Allowed,HashSet<string> Empty) HomeCreationOwners()
    {
        lock(gate)
        {
            var owner=roles[Tokens["writerA"]];
            if(!FullRole(owner)||!owner.Write||journal.IsUncertain||creation is not {Pair:true}||
                !owner.Read.Contains(creation.Anchor))return ([],[]);
            var allowed=creation.ManagedOwners().ToHashSet(StringComparer.Ordinal);
            var empty=new HashSet<string>(allowed,StringComparer.Ordinal);
            foreach(var id in owner.Read)
            {
                if(empty.Count==0)break;
                int split=id.IndexOf("::",StringComparison.Ordinal);
                if(split>0)empty.Remove(id[..split]);
            }
            return (allowed,empty);
        }
    }
    internal HomeProjectSettings? HomeSettings(string? selectedPack)
    {
        lock(gate)
        {
            if(homeSettings is null)return null;
            var approvedPack=selectedPack is not null&&projectConfig?.Find(selectedPack) is not null?selectedPack:null;
            var choice=projectConfig?.Current(journal);
            var packs=homeSettings.Packs.Select(pack=>choice?.Mode=="widget-set"?pack with{Direct=pack.Direct||choice.WidgetOwners().Contains(pack.Namespace)}:
                choice is null||pack.Namespace!=choice.Pack?pack:pack with{Registered=choice.Mode!="disabled",Direct=choice.Mode is "installed" or "entry" or "widget-use"}).ToList();
            if(projectConfig?.Imported is { } imported)
                foreach(var pack in projectConfig.ImportedPackMetadata)
                    packs.Add(pack with {Direct=pack.Namespace==imported.Namespace&&choice?.Pack==imported.Namespace&&choice.Mode is "installed" or "entry",
                        Registered=choice?.Pack==imported.Namespace&&choice.Mode!="disabled"});
            if(projectConfig is not null)foreach(var reusable in projectConfig.Reusable.Select(row=>row.Value))
                foreach(var part in reusable.Parts)
                {
                    var manifest=reusable.Inputs.CatalogManifests().Single(row=>row.Manifest.Namespace==part.Namespace).Manifest;
                    packs.Add(HomeProjectSettings.CapturePack(manifest,part.Namespace==reusable.Selected,true,part.Digest));
                }
            if(projectConfig is not null)foreach(var managed in projectConfig.LiveManaged)
                packs.Add(HomeProjectSettings.CapturePack(managed.Manifest(),true,true,JsonData.Digest(managed.Encode())));
            var targets=homeSettings.Targets.Select(target=>target with{Enabled=choice is null||choice.Targets.Contains(target.Name,StringComparer.Ordinal)}).ToArray();
            return homeSettings with{Entry=projectConfig?.Entry(choice)??homeSettings.Entry,ConfigurationVersion=projectConfig?.SettingsVersion(journal)??0,
                Mode=choice?.Mode,ConfigurationPack=approvedPack,Targets=targets,
                ManagedPacks=projectConfig?.LiveManaged.Any()==true?string.Join(",",projectConfig.ManagedOwners()):homeSettings.ManagedPacks,
                ManagedAuthoring=homeSettings.ManagedAuthoring||projectConfig?.LiveManaged.Any()==true,CanCreateManaged=projectConfig?.CanCreateManaged==true&&!enrolled,
                Packs=HomeProjectSettings.ProjectPacks(homeSettings.Namespace,packs.ToArray(),targets)};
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
            if(mode is "widget-use" or "widget-off" or "widget-set"||projectConfig.Current(journal)?.Mode is "widget-use" or "widget-off" or "widget-set")
                throw new InvalidOperationException("Home Widget pack approval required");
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
    readonly Dictionary<RevisionTarget,ReusablePackExport.Admission> publishedReusable=new();
    void PublishReusablePack(bool notify)
    {
        if(projectConfig is null)return;
        if(projectConfig.KnownReusable.SelectMany(row=>row.Assets).Any(item=>Resources(false)?.HasIdentity(item.Id)==true))
            throw new InvalidDataException("Imported resource identity collides with managed ledger");
        var active=projectConfig.Reusable.ToDictionary();
        foreach(var (target,registration) in publishedReusable.Where(row=>!active.ContainsKey(row.Key)).ToArray())
        {
            foreach(string id in registration.Ids)
            {
                // Events are filtered by the *current* read scope. As with
                // transferred native aliases, send the tombstone through a
                // still-authorized original subject, then revoke the old ID.
                if(notify)foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(id)))
                    if(session.Role.Read.Where(objectFields.ContainsKey).Order(StringComparer.Ordinal).FirstOrDefault() is { } route)
                        Emit(session,new(route,""),new ObjectCreatedNotice("object-removed",id));
                foreach(var role in roles.Values.Where(FullRole))role.Read.Remove(id);
            }
            catalog.RemoveReusablePack(registration);
            publishedReusable.Remove(target);
        }
        foreach(var (target,registration) in active.Where(row=>!publishedReusable.ContainsKey(row.Key)))
        {
            catalog.PublishReusablePack(registration,journal.Get(target).Version);
            publishedReusable.Add(target,registration);
            foreach(string id in registration.Ids)
            {
                foreach(var role in roles.Values.Where(FullRole))role.Read.Add(id);
                if(!notify)continue;
                foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(id)))
                {
                    Advertise(session,id);
                    if(catalog.ReadDefinition(id) is { } definition)
                        Emit(session,new(id,"$definition"),new{kind="pack-definition",id,definition.Version,definition.Value});
                }
            }
        }
        if(notify)foreach(var scope in blueprints.Scopes)
        foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Read.Contains(scope.Id)))
            Emit(session,new(scope.Id,scope.ViewTarget.FieldId),new{kind="scope-refresh",id=scope.Id});
    }
    internal LiveManagedPack InspectHomeManaged(long expected,string owner)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision||enrolled)
                throw new InvalidOperationException("Exact current local owner project required");
            return projectConfig.InspectManaged(owner);
        }
    }
    internal object CreateHomeManaged(long expected,string owner)
    {
        lock(gate)
        {
            var pack=InspectHomeManaged(expected,owner);
            var target=projectConfig!.ManagedTarget(owner);
            RevisionCommit commit;
            try{commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.ManagedAuthor,[new(target,0,pack.Encode())]);}
            catch(Exception error) when(journal.IsUncertain){throw new LiveManagedPackUncertainException(error);}
            // Definitions have no new fields yet. Notify authorized editors
            // only of the confirmed available owner list; no drafts/views.
            var anchor=creation!.Anchor;
            foreach(var session in sessions.Values.Where(s=>FullRole(s.Role)&&s.Role.Write&&s.Role.Read.Contains(anchor)))
                Emit(session,new(anchor,ObjectCreationSpec.Form),new{kind="managed-owners",id=anchor,owners=creation.ManagedOwners(),revision=commit.Revision});
            return new{revision=commit.Revision,configurationVersion=projectConfig.SettingsVersion(journal),owner=pack.Namespace,version=LiveManagedPack.Version,compiled=false,executed=false};
        }
    }
    internal (ReusablePackExport.Registration Snapshot,string Authority,ReusablePackExport.Admission Admission) InspectHomeReusable(long expected,string store,string root,string digest)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision||enrolled)
                throw new InvalidOperationException("Exact current local owner project required");
            var observed=projectConfig.CaptureReusable(store,root,digest);
            var admission=projectConfig.InspectReusable(observed.Snapshot);
            RequireReusableAssets(admission);
            return(observed.Snapshot,observed.Authority,admission);
        }
    }
    void RequireReusableAssets(ReusablePackExport.Admission admission)
    {
        if(admission.Ids.Any(CatalogContains)||admission.Assets.Any(item=>Resources(false)?.HasIdentity(item.Id)==true))
            throw new InvalidOperationException("Existing declaration or resource identity collision");
    }
    internal object ImportHomeReusable(long expected,ReusablePackExport.Registration snapshot)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision||enrolled)
                throw new InvalidOperationException("Exact current local owner project required");
            var admission=projectConfig.InspectReusable(snapshot);
            RequireReusableAssets(admission);
            return CommitReusable(snapshot,admission);
        }
    }
    object CommitReusable(ReusablePackExport.Registration snapshot,ReusablePackExport.Admission admission)
    {
        lock(gate){
            var target=projectConfig!.ReusableTarget(snapshot.Digest);
            var commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.ReusableAuthor,[new(target,journal.Contains(target)?journal.Get(target).Version:0,snapshot.Encode())]);
            PublishReusablePack(true);
            return new{revision=commit.Revision,configurationVersion=projectConfig.SettingsVersion(journal),admission.Selected,snapshot.Digest,ids=admission.Ids,
                assets=admission.Assets.Select(item=>new{item.Id,item.Hash,item.Size}).ToArray(),compiled=false,executed=false};
        }
    }
    internal ReusablePackExport.Admission InspectHomeReusableRemoval(long expected,string digest)
    {
        lock(gate)
        {
            if(homeApproval is null||projectConfig is null||journal.IsUncertain||expected!=journal.Revision||enrolled||proposals.Count!=0)
                throw new InvalidOperationException("Exact current local owner project without pending negotiations required");
            var state=journal.Targets().ToDictionary(target=>target,journal.Get);
            if(projectConfig.RemovalBlocker(digest,state) is { } blocker)throw new InvalidOperationException(blocker);
            var admission=projectConfig.FindReusable(digest)!;
            if((rigAssets?.References(journal)??[]).Any(reference=>admission.Assets.Any(item=>item.Id==reference.Id)))
                throw new InvalidOperationException("A confirmed local resource reference still uses this closure");
            return admission;
        }
    }
    internal object RemoveHomeReusable(long expected,string digest)
    {
        lock(gate)
        {
            var admission=InspectHomeReusableRemoval(expected,digest);
            var target=projectConfig!.ReusableTarget(digest);
            var commit=journal.Commit(Guid.NewGuid(),ProjectConfiguration.ReusableAuthor,[new(target,journal.Get(target).Version,ProjectConfiguration.Removal(digest))]);
            PublishReusablePack(true);
            return new{revision=commit.Revision,configurationVersion=projectConfig.SettingsVersion(journal),admission.Selected,digest,removed=true,compiled=false,executed=false};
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
    internal SceneExperiment.Catalog HomeSceneCatalog(SceneExperiment.Settings settings)
    {
        lock(gate)
        {
            if(homeApproval is null||workspaceKey is null||journal.IsUncertain)
                throw new InvalidOperationException("Approved Home scene catalog required");
            var role=roles[Tokens["writerA"]];
            SceneExperiment.ValidateSettings(settings);
            var objects=settings.Objects.Select(id=>
            {
                if(!role.Read.Contains(id)||!CatalogContains(id)||Describe(role,id).Kind!="object")
                    throw new InvalidDataException("Exact admitted scene object required");
                var fields=settings.Fields.Select(name=>
                {
                    var target=new RevisionTarget(id,name);
                    if(!CanReadField(role,target)||!descriptors.TryGetValue(target,out var field)||!field.Writable||
                        !SceneExperiment.Supported(field.Type)||!journal.Contains(target))
                        throw new InvalidDataException("Exact local primitive scene field required");
                    return new SceneExperiment.Field(name,field.Type,journal.Get(target).Value.Clone());
                }).ToArray();
                return new SceneExperiment.Object(id,fields);
            }).ToArray();
            return SceneExperiment.Describe(homeApproval,journal.Revision,settings,objects);
        }
    }
    internal SceneExperiment.Plan ValidateHomeScene(SceneExperiment.Settings settings,SceneExperiment.Plan plan,long revision)
    {
        lock(gate)
        {
            if(revision!=journal.Revision)throw new InvalidOperationException("Exact current scene revision required");
            return SceneExperiment.Normalize(HomeSceneCatalog(settings),plan);
        }
    }
    internal ContextInvocation ValidateHomeContext(ContextInvocation request,long revision,HelperAction? helper=null)
    {
        lock(gate)
        {
            if(homeApproval is null||journal.IsUncertain||revision!=journal.Revision||!CatalogContains(request.Selected))
                throw new InvalidOperationException("Current selected confirmed project object required");
            var role=roles[Tokens["writerA"]];
            if(helper is {ExistingContext:true}&&request.Selection is [var selectedFunction]&&selectedFunction==helper.Function&&
               helper.Revision==revision&&InstalledProvider(helper.Function,helper.Target)?.Binary is {} binary&&
               helper.Provider==binary.Provider&&helper.Owner==binary.Function)
                return binary.Action().Normalize(request);
            if(helper?.PackVersion!=null)
            {
                if(request.Selection is [var button]&&button==helper.Owner&&journal.LatestWorker(button) is {} confirmed&&
                    CurrentPackAction(button,confirmed.Origin.Worker,helper.Target) is {} bound&&
                    bound.PackVersion==helper.PackVersion&&bound.PackBody==helper.PackBody&&
                    bound.Function==helper.Function&&bound.Provider==helper.Provider&&bound.Signature==helper.Signature)
                    return bound.Declaration.Normalize(request);
                throw new InvalidOperationException("Reviewed pack Action changed");
            }
            if(helper!=null&&helper.Owner==helper.Function&&helper.Function==request.Function&&helper.Provider==request.Provider&&
                request.Selection is [var self]&&self==helper.Owner&&journal.LatestWorker(helper.Provider) is {} receipt&&
                CurrentGameAction(self,receipt.Origin.Worker) is {} game)return game.Normalize(request);
            if(request.Selection.Length>32||request.Selection.Any(id=>id is null||!ActiveEntry(role,id)||Describe(role,id) is not {Kind:"object",Ownership:not "approved-candidate"}))
                throw new InvalidOperationException("Context selection is unavailable");
            var action=ContextFunctions(role,request.Selected,request.Selection).SingleOrDefault(item=>item.Owner==request.Owner&&item.Function==request.Function&&item.Provider==request.Provider)
                ??throw new InvalidDataException("Registered context action required");
            var normalized=action.Normalize(request);
            for(int i=0;i<action.Inputs.Length;i++)
                _=action.Contracts![i].Resolve(normalized.Args[i],(contract,bound)=>
                    Applies(role,bound,contract.Information!)?JsonSerializer.SerializeToElement(bound):
                    throw new InvalidDataException("Selected object is not compatible with the nominal value contract"));
            return normalized;
        }
    }
    internal bool CurrentOwnerBuild(long revision,string target)
    {
        lock(gate)return homeBaseline!=null&&homeVerify!=null&&homeApproval!=null&&!journal.IsUncertain&&
            journal.Revision==revision&&CurrentHomeTargets().Contains(target,StringComparer.Ordinal);
    }
    internal System.Text.Json.Nodes.JsonNode ReviewOwnerSnapshot(HomeSnapshot snapshot)
    {
        lock(gate)
        {
            if(homeProjection==null||homeIdentity==null||snapshot.Approval!=homeApproval||
                journal.IsUncertain||journal.Revision!=snapshot.Revision)
                throw new InvalidOperationException("Confirmed revision changed during inspection");
            return OverlayBuild.AuthoredReview(homeProjection,homeIdentity,journal,blueprints,functions,
                projectConfig,snapshot.Revision,snapshot.Approval,homeAuthored);
        }
    }

    // The accepted journal, its active schemas and names already belong to
    // this project. Never replay an old dispatch across a changed revision.
    // The authenticated byte prefix must also match (see CaptureHomeSnapshot).
    NativeContextAction? CurrentValueDeclaration(HelperAction tool,long start,string target,out int changed)
    {
        changed=0;
        if(!OverlayBuild.ValueCandidate(tool)||tool.Revision!=journal.Revision||tool.Target!=target||
           start<1||start>journal.Revision||functions==null||
           journal.LatestWorker(tool.Provider) is not {} receipt||
           CurrentGameAction(tool.Function,receipt.Origin.Worker) is not {} current||
           current.Provider!=tool.Provider||current.Signature!=tool.Signature)return null;
        if(start==journal.Revision)return current;
        if(creation==null||journal.RetainedHistorySince(start+1) is not {} frames||
           frames.LongLength!=journal.Revision-start)return null;
        var schemas=new Dictionary<string,IReadOnlyDictionary<string,string>>(StringComparer.Ordinal);
        foreach(var frame in frames)
        {
            if(frame.Revision!=++start||frame.Changes.Length==0)return null;
            foreach(var c in frame.Changes)
            {
                // Prove an existing ordinary instance field. Structural changes,
                // package bindings, references, motion graphs etc. all fall back.
                var t=c.Target;
                if(!schemas.TryGetValue(t.ObjectId,out var fields))
                {
                    if(creation.ActiveInstanceFields(journal,t.ObjectId) is not {} active)return null;
                    fields=active;
                    schemas.Add(t.ObjectId,fields);
                }
                if(!fields.TryGetValue(t.FieldId,out string? type)||type is not ("int" or "bool" or "string")||
                   c.Before==null||!TargetProjectBaseline.AdmissibleEdit(type,c.After.Value)||!journal.Contains(t))return null;
                changed++;
            }
        }
        return current;
    }
    internal HomeSnapshot CaptureHomeSnapshot(long revision,string target,long? resourceRevision=null,bool capturePictures=false,
        HelperAction? candidate=null,OwnerBuildImage.ValueProof? prior=null,bool linkedExport=false)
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
            if(linkedExport&&(!capturePictures||platformHost is not {Desk:true,Export:true}||resourceRevision==null||
               target is not ("linux" or "windows")||candidate!=null))throw new InvalidOperationException("Paired runtime deployment required");
            if(resourceRevision is not null&&!linkedExport)
            {
                var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(homeBaseline)!;
                if(baseline.CreatorHash is not null||baseline.DurableCollaboration)throw new InvalidOperationException("Creator-enrolled export requires separate authority");
                resources=CombinedResources(resourceRevision.Value);
            }
            else if(capturePictures)
            {
                var pictures=ConfirmedPictureReferences();
                var sounds=ConfirmedSounds();
                var ids=pictures.Select(row=>row.Id).Concat(sounds.Select(row=>row.Id)).ToHashSet(StringComparer.Ordinal);
                if(ids.Count>0||linkedExport)
                {
                    var selected=Resources(false)?.SelectBindings(ids)??new ManagedResourceLedger.ExportCopy(0,[],[]);
                    if(linkedExport&&selected.Revision!=resourceRevision)throw new InvalidOperationException("Media revision changed");
                    resources=ManagedResourceLedger.MergeImported(selected,ReusableAssets().Where(asset=>ids.Contains(asset.Id)));
                    if(!ManagedResourceLedger.VerifyExportPictures(resources,pictures)||
                       !ManagedResourceLedger.VerifyExportWaves(resources,sounds))
                        throw new InvalidDataException("Confirmed managed media unavailable");
                }
            }
            string path=Path.Combine(Path.GetTempPath(),"confectory-home-snapshot-"+Guid.NewGuid().ToString("N"));
            using var snapshot=TargetJournalDirectory.Open(path,true);
            var (bytes,verify)=snapshot.OpenBaseline(homeBaseline);
            if(!bytes.AsSpan().SequenceEqual(homeBaseline))throw new IOException("Snapshot baseline bytes differ");
            using var copy=snapshot.OpenJournal(true);
            journal.CopyConfirmedTo(copy);
            snapshot.VerifyJournal(copy);verify();snapshot.CompleteInitialization();
            VerifyLive();
            string digest=OverlayBuild.SnapshotDigest(bytes,copy,prior,out bool ancestor);
            int changes=0;
            var declaration=ancestor&&candidate!=null&&prior!=null?
                CurrentValueDeclaration(candidate,prior.Revision,target,out changes):null;
            return new(path,revision,homeApproval,digest,resources,ConfirmedInputs()){
                CanPlay=PlayerAvailable,JournalLength=copy.Length,ValueDeclaration=declaration,ValueDeltas=changes};
        }
    }
    IResult ReadPublicProjection(Session session,ConfirmedPublicProjection.Request request)
    {
        if(publicProjection is null||!FullRole(session.Role)||!session.Role.Read.Contains(request.Id)||!CatalogContains(request.Id))return Results.StatusCode(403);
        if(journal.IsUncertain)return Results.Conflict(new{error="Confirmed revision requires recovery"});
        try
        {
            if(request.Implementation is { } implementation&&request.Variant is "common" or "portable" or "windows" or "linux"&&
                session.Role.Read.Contains(implementation)&&CatalogContains(implementation)&&
                (request.Variant=="common"?implementation:implementation+"#blueprint-"+request.Variant) is { } scopeId&&
                session.Role.Read.Contains(scopeId)&&blueprints.FindScope(scopeId) is { } scope)
            {
                var document=Describe(session.Role,implementation).Document;
                var graph=scope.View(journal);
                if(document?.Function!=request.Id||!document.Variants.Any(variant=>variant.Target==request.Variant&&variant.SourceKind=="blueprint"&&(variant.Owner is null||variant.Owner==scope.Observed?.Implementation||request.Variant=="common"))||
                    graph["feature"]?.ToString()!=request.Id)return Results.Conflict(new{error="Exact admitted native Blueprint variant required"});
                return Results.Json(new{metadata=publicProjection.Metadata(request.Id)??new{id=request.Id,description="",help=Array.Empty<object>()},
                    sourceVersion=scope.Revision(journal),sourceRevision=journal.Revision,status="current",
                    artifact=BlueprintPublicProjection.Create(scope.Id,graph,session.Role.Read.Contains)});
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
        group.MapGet("/rig-attachment.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","rig-attachment.js"),"text/javascript")));
        group.MapGet("/rig-glb.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","rig-glb.js"),"text/javascript")));
        group.MapGet("/workspace-memos.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","workspace-memos.js"),"text/javascript")));
        group.MapGet("/native-notes.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","native-notes.js"),"text/javascript")));
        group.MapGet("/private-draft-save.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","private-draft-save.js"),"text/javascript")));
        group.MapGet("/press-input.js",(string id)=>Route(id,_=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","press-input.js"),"text/javascript")));
        group.MapPost("/api/chat/send",(string id,HttpContext c,ChatRequest request)=>Route(id,state=>state.WithSession(c,s=>state.ChatSend(s,request))));
        group.MapGet("/api/chat/history",(string id,HttpContext c,int? before)=>Route(id,state=>state.WithSession(c,s=>state.ChatHistory(s,before))));
        group.MapGet("/yogi-capture.js",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,_=>Results.Bytes(NativeYogiDelivery.CaptureLibrary(),"text/javascript")):Results.StatusCode(403));
        group.MapPost("/api/yogi/prepare",(string id,HttpContext c,NativeYogiDelivery.Prepare request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiPrepare(s,request))):Results.StatusCode(403));
        group.MapPost("/api/yogi/send",(string id,HttpContext c,NativeYogiDelivery.Request request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiSend(s,request))):Results.StatusCode(403));
        group.MapGet("/api/yogi/read",(string id,HttpContext c,string message)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.YogiRead(s,message))):Results.StatusCode(403));
        group.MapGet("/api/yogi/history",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.YogiHistory)):Results.StatusCode(403));
        group.MapGet("/api/chat/file",(string id,HttpContext c,string message)=>Route(id,state=>state.WithSession(c,s=>state.ChatFile(s,message))));
        group.MapGet("/api/invitation-info",(HttpContext c,string id)=>Route(id,state=>state.InvitationInfo(c)));
        group.MapPost("/api/join",(HttpContext c,string id,JoinRequest request)=>Route(id,state=>state.Join(c,request)));
        group.MapPost("/api/connect",(string id,HttpContext c)=>Route(id,state=>state.Connect(c)));
        group.MapPost("/api/disconnect",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.Disconnect)));
        group.MapPost("/api/node-location",(string id,HttpContext c,NodeLocationRequest request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.NodeLocation(s,request))):Results.StatusCode(403));
        group.MapPost("/api/script-basis",(string id,HttpContext c,TargetBasis[] targets)=>Route(id,state=>state.WithSession(c,s=>state.PreparePins(s,targets))));
        group.MapPost("/api/script-pins",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,s=>state.HomeScriptPins(s))));
        group.MapPost("/api/context-functions",(string id,HttpContext c,ContextDiscoveryRequest request)=>Route(id,state=>state.WithSession(c,s=>state.ReadContextFunctions(s,request))));
        group.MapPost("/api/preview",(string id,HttpContext c,ReadRequest request)=>Route(id,state=>state.Preview(c,request)));
        group.MapPost("/api/public-projection",(string id,HttpContext c,ConfirmedPublicProjection.Request request)=>Route(id,state=>state.WithSession(c,session=>state.ReadPublicProjection(session,request))));
        group.MapGet("/api/rig/motion-owners",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.MotionOwners)):Results.StatusCode(403));
        group.MapGet("/api/rig/key-pair",(string id,HttpContext c,string? source,bool undo)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PictureKeyPair(s,undo,source))):Results.StatusCode(403));
        group.MapGet("/api/rig/picture-choices",(string id,HttpContext c,string? source)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.RigPictureChoices(s,source))):Results.StatusCode(403));
        group.MapPost("/api/rig/picture-read",(string id,HttpContext c,RigAssetCatalog.PictureRef request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.RigPictureRead(s,request))):Results.StatusCode(403));
        group.MapPost("/api/widget-wave",(string id,HttpContext c,WidgetLayouts.WaveRef request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.WidgetWave(s,request))):Results.StatusCode(403));
        group.MapPost("/api/widget-picture",(string id,HttpContext c,RigAssetCatalog.PictureRef request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.WidgetPicture(s,request))):Results.StatusCode(403));
        group.MapPost("/api/rig/mesh-info",(string id,HttpContext c,MeshSource request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.MeshInfo(s,request))):Results.StatusCode(403));
        group.MapPost("/api/rig/skin-check",(string id,HttpContext c,SkinRequest request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.SkinCheck(s,request))):Results.StatusCode(403));
        group.MapGet("/api/rig/mesh-choices",(string id,HttpContext c,string? source)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.MeshChoices(s,source))):Results.StatusCode(403));
        group.MapPost("/api/rig/part-plan",(string id,string source,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PlanPart(s,source))):Results.StatusCode(403));
        group.MapPost("/api/rig/part-register",(string id,HttpContext c,PartPlan plan)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.RegisterPart(s,plan,false))):Results.StatusCode(403));
        group.MapPost("/api/rig/part-cancel",(string id,HttpContext c,PartPlan plan)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.RegisterPart(s,plan,true))):Results.StatusCode(403));
        group.MapPost("/api/rig/root-plan",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.PlanRig)):Results.StatusCode(403));
        group.MapPost("/api/rig/model-bones",(string id,HttpContext c,Guid token)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.LocalModel(c,s,token))):Results.StatusCode(403));
        group.MapGet("/api/rig/model-bones",(string id,HttpContext c,Guid token,string? resource,string? hash)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.ModelBones(s,token,resource,hash))):Results.StatusCode(403));
        group.MapPost("/api/rig/root-save",(string id,HttpContext c,RootSave request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.SaveRig(s,request))):Results.StatusCode(403));
        group.MapPost("/api/rig/variant-plan",(string id,HttpContext c,string? source)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PrepareVariant(s,source))):Results.StatusCode(403));
        group.MapPost("/api/rig/variant-save",(string id,HttpContext c,VariantSave request)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.SaveVariant(s,request))):Results.StatusCode(403));
        group.MapGet("/api/rig/variant-slots",(string id,HttpContext c,string? source)=>Route(id,state=>state.WithSession(c,s=>state.VariantSlots(s,source))));
        group.MapGet("/api/rig/previous-variant",(string id,HttpContext c,string? variant)=>Route(id,state=>state.WithSession(c,s=>state.PreviousVariant(s,variant))));
        group.MapGet("/api/rig/previous-parts",(string id,HttpContext c,string? source)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PreviousParts(s,source))):Results.StatusCode(403));
        group.MapGet("/api/rig/previous-pictures",(string id,HttpContext c,string? source)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PreviousRig(s,true,source))):Results.StatusCode(403));
        group.MapGet("/api/rig/previous",(string id,HttpContext c,string? source)=>Route(id,state=>state.WithSession(c,s=>state.PreviousRig(s,false,source))));
        group.MapGet("/api/rig/motion-target",(string id,HttpContext c,string? source)=>Route(id,state=>state.WithSession(c,s=>state.MotionTarget(s,source))));
        group.MapGet("/api/rig/joint-uses",(string id,HttpContext c,string? source)=>Route(id,state=>state.WithSession(c,s=>state.JointUses(s,source))));
        group.MapPost("/api/rig/preview",(string id,HttpContext c,RigAssetCatalog.PreviewRequest request)=>Route(id,state=>state.WithSession(c,s=>state.RigPreview(s,request,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)))));
        group.MapPost("/api/read",(string id,HttpContext c,ReadRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Read(s,request))));
        group.MapPost("/api/finder/search",(string id,HttpContext c,FinderSearchRequest request)=>Route(id,state=>state.WithSession(c,s=>state.FinderSearch(s,request))));
        group.MapPost("/api/finder/copy-plan",(string id,HttpContext c,FinderCopyRequest request)=>Route(id,state=>state.WithSession(c,s=>state.FinderCopy(s,request))));
        group.MapPost("/api/layout-remove-plan",(string id,HttpContext c,FinderCopyRequest request)=>Route(id,state=>state.WithSession(c,s=>state.WidgetRemovalPreview(s,request))));
        group.MapGet("/api/function-previous-output",(string id,HttpContext c,string implementation,string output)=>Route(id,state=>state.WithSession(c,s=>state.PreviousOutput(s,implementation,output))));
        group.MapGet("/api/function-target",(string id,HttpContext c,string declaration,string target)=>Route(id,state=>state.WithSession(c,s=>state.FunctionTarget(s,declaration,target))));
        group.MapGet("/api/method-previous",(string id,HttpContext c,string owner,string field)=>Route(id,state=>state.WithSession(c,s=>state.PreviousSlot(s,owner,field))));
        group.MapGet("/api/function-previous-body",(string id,HttpContext c,string implementation,string? region)=>Route(id,state=>state.WithSession(c,s=>state.PreviousBody(s,implementation,region))));
        group.MapGet("/api/layout-previous-sound",(string id,HttpContext c,string binding)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,s=>state.PreviousSound(s,binding))):Results.StatusCode(403));
        group.MapGet("/api/layout-previous-key",(string id,HttpContext c,string binding)=>Route(id,state=>state.WithSession(c,s=>state.PreviousKey(s,binding))));
        group.MapGet("/api/layout-previous-name",(string id,HttpContext c,string widget)=>Route(id,state=>state.WithSession(c,s=>state.PreviousWidgetName(s,widget))));
        group.MapGet("/api/sprite-previous-density",(string id,HttpContext c,string sprite)=>Route(id,state=>state.WithSession(c,s=>state.PreviousDensity(s,sprite))));
        group.MapGet("/api/language-previous-style",(string id,HttpContext c,string definition,string locale)=>Route(id,state=>state.WithSession(c,s=>state.PreviousStyle(s,definition,locale))));
        group.MapPost("/api/managed-field-scope",(string id,HttpContext c,ManagedFieldRequest request)=>Route(id,state=>state.WithSession(c,s=>state.ManagedFieldScope(s,request))));
        group.MapPost("/api/composition",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,s=>state.CompositionView(s,c.Request.Query))));
        group.MapPost("/api/layout-hierarchy",(string id,HttpContext c,LayoutHierarchyRequest request)=>Route(id,state=>state.WithSession(c,s=>state.LayoutHierarchy(s,request))));
        group.MapGet("/api/linked-pictures",(string id,HttpContext c)=>IPAddress.IsLoopback(c.Connection.RemoteIpAddress!)?Route(id,state=>state.WithSession(c,state.LinkedPictures)):Results.StatusCode(403));
        group.MapGet("/api/reference-uses",(string id,string kind,string source,HttpContext c)=>Route(id,state=>state.WithSession(c,s=>state.ReferenceUses(s,kind,source))));
        group.MapGet("/api/relations-map",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.RelationsMap)));
        group.MapPost("/api/member-references",(string id,HttpContext c,MemberReferenceRequest request)=>Route(id,state=>state.WithSession(c,s=>state.MemberReferences(s,request))));
        group.MapPost("/api/reference-choices",(string id,HttpContext c,ReferenceQuery request)=>Route(id,state=>state.WithSession(c,s=>state.ReferenceChoices(s,request))));
        group.MapPost("/api/table-fill-preview",(string id,HttpContext c,TableFillRequest request)=>Route(id,state=>state.WithSession(c,s=>state.TableFillPreview(s,request))));
        group.MapPost("/api/mixed-save-basis",(string id,HttpContext c,MixedBasisRequest request)=>Route(id,state=>state.WithSession(c,s=>state.MixedSaveBasis(s,request))));
        group.MapGet("/api/object-functions",(string id,HttpContext c,string owner)=>Route(id,state=>state.WithSession(c,s=>state.ReceiverEditor(s,owner))));
        group.MapGet("/api/table-undo",(string id,HttpContext c,long revision)=>Route(id,state=>state.WithSession(c,s=>state.TableUndo(s,revision))));
        group.MapGet("/api/semantic-group",(string id,HttpContext c,string subject,string? also)=>Route(id,state=>state.WithSession(c,s=>state.SemanticGroupPlan(s,subject,also))));
        group.MapGet("/api/conflicts",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.NegotiationList)));
        group.MapPost("/api/conflicts/action",(string id,HttpContext c,NegotiationRequest request)=>Route(id,state=>state.WithSession(c,s=>state.Negotiate(s,request))));
        group.MapPost("/api/issues/disposition",(string id,HttpContext c,IncidentDispositionRequest request)=>Route(id,state=>state.WithSession(c,s=>state.DispositionIncident(s,request))));
        group.MapGet("/api/issues",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.Issues)));
        group.MapGet("/api/history",(string id,HttpContext c,long? before,int? limit)=>Route(id,state=>state.WithSession(c,s=>state.History(s,before,limit))));
        group.MapPost("/api/peer-media",(string id,HttpContext c,PeerMedia request)=>Route(id,state=>state.WithSession(c,s=>state.OpenMedia(s,request))));
        group.MapPost("/api/peer-functions",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,state.PeerFunctions)));
        group.MapPost("/api/peer-task",(string id,HttpContext c,PeerTask request)=>Route(id,state=>state.WithSession(c,s=>state.QueueTask(s,request))));
        group.MapPost("/api/shared-talk",(string id,HttpContext c,PeerTalk request)=>Route(id,state=>state.WithSession(c,s=>state.SharedTalk(c,s,request))));
        group.MapGet("/api/team",(string id,HttpContext c)=>Route(id,state=>state.WithSession(c,s=>state.Team(s,null))));
        group.MapPost("/api/team",(string id,HttpContext c,TeamChange change)=>Route(id,state=>state.WithSession(c,s=>state.Team(s,change))));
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
        app.MapGet("/editor-language.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-language.js"),"text/javascript"));
        app.MapGet("/editor-shortcuts.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-shortcuts.js"),"text/javascript"));
        app.MapGet("/helper-companion.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","helper-companion.js"),"text/javascript"));
        app.MapGet("/editor-guide.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-guide.js"),"text/javascript"));
        app.MapGet("/function-inputs.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","function-inputs.js"),"text/javascript"));
        app.MapGet("/rig-view.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","rig-view.js"),"text/javascript"));
        app.MapGet("/editor-vocabulary.json",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","editor-vocabulary.json"),"application/json"));
        app.MapGet("/",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","target-collaboration.html"),"text/html"));
        app.MapGet("/workspace-memos.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","workspace-memos.js"),"text/javascript"));
        app.MapGet("/native-notes.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","native-notes.js"),"text/javascript"));
        app.MapGet("/private-draft-save.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","private-draft-save.js"),"text/javascript"));
        app.MapGet("/press-input.js",()=>Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","press-input.js"),"text/javascript"));
        app.MapPost("/api/connect",(HttpContext c)=>state.Connect(c));
        app.MapPost("/api/disconnect",(HttpContext c)=>state.WithSession(c,state.Disconnect));
        app.MapPost("/api/preview",(HttpContext c,ReadRequest request)=>state.Preview(c,request));
        app.MapPost("/api/public-projection",(HttpContext c,ConfirmedPublicProjection.Request request)=>state.WithSession(c,s=>state.ReadPublicProjection(s,request)));
        app.MapGet("/api/rig/previous",(HttpContext c,string? source)=>state.WithSession(c,s=>state.PreviousRig(s,false,source)));
        app.MapGet("/api/rig/joint-uses",(HttpContext c,string? source)=>state.WithSession(c,s=>state.JointUses(s,source)));
        app.MapPost("/api/rig/preview",(HttpContext c,RigAssetCatalog.PreviewRequest request)=>state.WithSession(c,s=>state.RigPreview(s,request)));
        app.MapPost("/api/read",(HttpContext c,ReadRequest request)=>state.WithSession(c,s=>state.Read(s,request)));
        app.MapPost("/api/finder/search",(HttpContext c,FinderSearchRequest request)=>state.WithSession(c,s=>state.FinderSearch(s,request)));
        app.MapPost("/api/finder/copy-plan",(HttpContext c,FinderCopyRequest request)=>state.WithSession(c,s=>state.FinderCopy(s,request)));
        app.MapPost("/api/layout-remove-plan",(HttpContext c,FinderCopyRequest request)=>state.WithSession(c,s=>state.WidgetRemovalPreview(s,request)));
        app.MapGet("/api/function-previous-output",(HttpContext c,string implementation,string output)=>state.WithSession(c,s=>state.PreviousOutput(s,implementation,output)));
        app.MapGet("/api/method-previous",(HttpContext c,string owner,string field)=>state.WithSession(c,s=>state.PreviousSlot(s,owner,field)));
        app.MapGet("/api/function-previous-body",(HttpContext c,string implementation,string? region)=>state.WithSession(c,s=>state.PreviousBody(s,implementation,region)));
        app.MapGet("/api/layout-previous-key",(HttpContext c,string binding)=>state.WithSession(c,s=>state.PreviousKey(s,binding)));
        app.MapGet("/api/layout-previous-name",(HttpContext c,string widget)=>state.WithSession(c,s=>state.PreviousWidgetName(s,widget)));
        app.MapGet("/api/sprite-previous-density",(HttpContext c,string sprite)=>state.WithSession(c,s=>state.PreviousDensity(s,sprite)));
        app.MapGet("/api/language-previous-style",(HttpContext c,string definition,string locale)=>state.WithSession(c,s=>state.PreviousStyle(s,definition,locale)));
        app.MapPost("/api/managed-field-scope",(HttpContext c,ManagedFieldRequest request)=>state.WithSession(c,s=>state.ManagedFieldScope(s,request)));
        app.MapPost("/api/composition",(HttpContext c)=>state.WithSession(c,s=>state.CompositionView(s,c.Request.Query)));
        app.MapPost("/api/layout-hierarchy",(HttpContext c,LayoutHierarchyRequest request)=>state.WithSession(c,s=>state.LayoutHierarchy(s,request)));
        app.MapGet("/api/reference-uses",(string kind,string source,HttpContext c)=>state.WithSession(c,s=>state.ReferenceUses(s,kind,source)));
        app.MapGet("/api/relations-map",(HttpContext c)=>state.WithSession(c,state.RelationsMap));
        app.MapPost("/api/member-references",(HttpContext c,MemberReferenceRequest request)=>state.WithSession(c,s=>state.MemberReferences(s,request)));
        app.MapPost("/api/reference-choices",(HttpContext c,ReferenceQuery request)=>state.WithSession(c,s=>state.ReferenceChoices(s,request)));
        app.MapPost("/api/table-fill-preview",(HttpContext c,TableFillRequest request)=>state.WithSession(c,s=>state.TableFillPreview(s,request)));
        app.MapPost("/api/mixed-save-basis",(HttpContext c,MixedBasisRequest request)=>state.WithSession(c,s=>state.MixedSaveBasis(s,request)));
        app.MapGet("/api/object-functions",(HttpContext c,string owner)=>state.WithSession(c,s=>state.ReceiverEditor(s,owner)));
        app.MapGet("/api/table-undo",(HttpContext c,long revision)=>state.WithSession(c,s=>state.TableUndo(s,revision)));
        app.MapGet("/api/semantic-group",(HttpContext c,string subject,string? also)=>state.WithSession(c,s=>state.SemanticGroupPlan(s,subject,also)));
        app.MapGet("/api/conflicts",(HttpContext c)=>state.WithSession(c,state.NegotiationList));
        app.MapPost("/api/conflicts/action",(HttpContext c,NegotiationRequest request)=>state.WithSession(c,s=>state.Negotiate(s,request)));
        app.MapPost("/api/issues/disposition",(HttpContext c,IncidentDispositionRequest request)=>state.WithSession(c,s=>state.DispositionIncident(s,request)));
        app.MapGet("/api/issues",(HttpContext c)=>state.WithSession(c,state.Issues));
        app.MapGet("/api/history",(HttpContext c,long? before,int? limit)=>state.WithSession(c,s=>state.History(s,before,limit)));
        app.MapGet("/api/events",(HttpContext c,long after)=>state.WithSession(c,s=>state.Events(s,after,IPAddress.IsLoopback(c.Connection.RemoteIpAddress!))));
        app.MapPost("/api/propose",(HttpContext c,ProposeRequest request)=>state.WithSession(c,s=>state.Propose(s,request)));
        app.MapPost("/api/vote",(HttpContext c,VoteRequest request)=>state.WithSession(c,s=>state.Vote(s,request)));
        app.MapPost("/api/submit",(HttpContext c,SubmitRequest request)=>state.WithSession(c,s=>state.Submit(s,request)));
        double saveDispatchPrepareMs=PrepareSaveDispatch();
        Console.WriteLine("READY "+JsonSerializer.Serialize(new {port,tokens=state.Tokens,saveDispatchPrepareMs}));
        await app.RunAsync();
    }
    public void Dispose()
    {
        projectionStop?.Cancel();projectionLoop?.GetAwaiter().GetResult();projectionStop?.Dispose();projectionWake.Dispose();
        membership("end","","");
        collaboration?.Dispose();
        incidents?.Dispose();
        projectReferences?.Dispose();managedResources?.Dispose();
        publicProjection?.Dispose();
        journalFile.Dispose();
        directory.Dispose();
    }
}
