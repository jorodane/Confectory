using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Host-only configuration of already captured local candidates. Registry
// bytes remain immutable in the store. No arbitrary path, dependency
// expansion, source download, compiler, or runtime invocation on commit.
// This bounded candidate is an isolated native entry function pack, not
// a general package manager or a mutable cross-pack editing capability.
internal sealed partial class ProjectConfiguration
{
    internal const string Field="$project-configuration",Author="host-configuration",ImportField="$project-pack-import",ImportAuthor="host-pack-import",ReusableField="$project-reusable-pack",ReusableAuthor="host-reusable-pack",ManagedField="$project-managed-pack",ManagedAuthor="host-managed-pack";
    internal sealed record Choice(string? Pack,string Mode,string[] Targets,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string[]? Members=null)
    {
        public string[] WidgetOwners()=>Mode switch{
            "widget-set"=>Members!,
            "widget-use"=>[Pack!],
            _=>[]
        };
    }
    internal sealed record Candidate(string Namespace,string Version,string Entry,PackRegistration Locator,string[] Ids);
    readonly Manifest root;
    readonly ReconstructionInputs baseline;
    readonly Dictionary<string,Candidate> candidates=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    readonly HashSet<string> allowed;
    readonly HashSet<string> baselineNamespaces;
    readonly HashSet<string> occupiedPaths;
    readonly Dictionary<string,string> acceptedVersions=new(StringComparer.Ordinal);
    public LocalPackSnapshot? Imported{get;private set;}
    // A distinct target per exact receipt avoids rewriting prior package bytes.
    // Keep the original single-registration field readable for existing stores.
    readonly Dictionary<RevisionTarget,ReusablePackExport.Admission> knownReusable=new();
    readonly HashSet<RevisionTarget> activeReusable=new();
    readonly Dictionary<string,LiveManagedPack> liveManaged=new(StringComparer.OrdinalIgnoreCase);
    LiveManagedOwners? liveOwners;
    public void AttachManagedOwners(LiveManagedOwners owners,bool local)=>liveOwners=local&&owners.Enabled&&(baseline.Selection?.ManagedPacks is null||baseline.Selection.ManagedAuthoring)?owners:null;
    public bool CanCreateManaged=>liveOwners is not null;
    public IEnumerable<LiveManagedPack> LiveManaged=>liveManaged.Values.OrderBy(pack=>pack.Namespace,StringComparer.Ordinal);
    public static bool IsManagedField(string field)=>field.StartsWith(ManagedField+":",StringComparison.Ordinal);
    public bool IsManaged(RevisionTarget target)=>target.ObjectId==Target.ObjectId&&IsManagedField(target.FieldId);
    public RevisionTarget ManagedTarget(string owner)=>new(Target.ObjectId,ManagedField+":"+owner);
    public string[] ManagedOwners()=>((baseline.Selection?.ManagedAuthoring==true?baseline.Selection.ManagedPacks?.Split(','):null)??[]).Concat(LiveManaged.Select(pack=>pack.Namespace)).Order(StringComparer.Ordinal).ToArray();
    internal bool OwnsManaged(string owner)=>ManagedOwners().Contains(owner,StringComparer.Ordinal);
    bool ManagedCollision(string owner,string directory)=>liveManaged.Values.Any(pack=>owner.Equals(pack.Namespace,StringComparison.OrdinalIgnoreCase)||directory.Equals(pack.DirectoryName,StringComparison.OrdinalIgnoreCase));
    public LiveManagedPack InspectManaged(string owner)
    {
        EmptyManagedPack.RequireName(owner);
        var pack=new LiveManagedPack(owner);
        if(liveOwners?.CanGrant(pack)!=true||ManagedOwners().Length>=8||baselineNamespaces.Contains(owner)||occupiedPaths.Contains(pack.DirectoryName)||
            ManagedCollision(owner,pack.DirectoryName)||
            Imported is { } imported&&(imported.Namespaces.Any(ns=>owner.Equals(ns,StringComparison.OrdinalIgnoreCase))||imported.DirectoryName.Equals(pack.DirectoryName,StringComparison.OrdinalIgnoreCase))||
            knownReusable.Values.Any(prior=>prior.Parts.Any(part=>owner.Equals(part.Namespace,StringComparison.OrdinalIgnoreCase))||
                prior.Snapshot.DirectoryName.Equals(pack.DirectoryName,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("Explicit new, unreserved managed pack namespace and locator required");
        return pack;
    }
    bool ValidManaged(RevisionTarget target,JsonElement value)
    {
        if(LiveManagedPack.Decode(value) is not { } pack||target!=ManagedTarget(pack.Namespace))return false;
        try{_=InspectManaged(pack.Namespace);return true;}
        catch(Exception error)when(error is InvalidOperationException or ArgumentException or InvalidDataException){return false;}
    }
    bool opaqueAuthoredHistory;
    HashSet<RevisionTarget>? initialTargets;
    public void BindInitial(IEnumerable<RevisionTarget> targets)=>initialTargets=targets.ToHashSet();
    public IEnumerable<KeyValuePair<RevisionTarget,ReusablePackExport.Admission>> Reusable=>knownReusable.Where(row=>activeReusable.Contains(row.Key));
    public IEnumerable<ReusablePackExport.Admission> KnownReusable=>knownReusable.Values;
    public static bool IsReusableField(string field)=>field==ReusableField||field.StartsWith(ReusableField+":",StringComparison.Ordinal);
    public bool IsReusable(RevisionTarget target)=>target.ObjectId==Target.ObjectId&&IsReusableField(target.FieldId);
    public RevisionTarget ReusableTarget(string digest)=>knownReusable.FirstOrDefault(row=>row.Value.Snapshot.Digest==digest).Key??new(Target.ObjectId,knownReusable.Count==0?ReusableField:ReusableField+":"+digest);
    public long ReusableVersion(RevisionJournal journal)=>knownReusable.Keys.Sum(target=>journal.Get(target).Version);
    // Inspection, journal validation and apply observe the same immutable
    // baseline. Reuse one admission only after comparing every captured byte.
    // Live namespace, registration and resource constraints still run each time.
    ReusablePackExport.Admission? inspectedTemplate;
    public ReusablePackExport.Admission InspectReusable(ReusablePackExport.Registration snapshot)
    {
        var target=ReusableTarget(snapshot.Digest);
        if(Imported is not null||activeReusable.Contains(target)||knownReusable.Count>=8&&!knownReusable.ContainsKey(target))
            throw new InvalidDataException("Separate reusable closure already active or registration budget exceeded");
        if(occupiedPaths.Contains(snapshot.DirectoryName)||liveManaged.Values.Any(pack=>pack.DirectoryName.Equals(snapshot.DirectoryName,StringComparison.OrdinalIgnoreCase)))throw new InvalidDataException("Reusable registration locator already exists");
        bool same=inspectedTemplate?.Snapshot is {} priorTemplate&&priorTemplate.Digest==snapshot.Digest&&
            snapshot.Receipt.AsSpan().SequenceEqual(priorTemplate.Receipt)&&snapshot.Files.Count==priorTemplate.Files.Count&&
            priorTemplate.Files.All(file=>snapshot.Files.TryGetValue(file.Key,out var bytes)&&file.Value.AsSpan().SequenceEqual(bytes));
        var admission=same?inspectedTemplate!:ReusablePackExport.AdmitNew(baseline,snapshot);
        if(admission.Parts.Any(part=>liveManaged.ContainsKey(part.Namespace)))throw new InvalidDataException("Managed pack namespace already reserved");
        foreach(var prior in knownReusable.Where(row=>row.Key!=target))
            if(prior.Value.Snapshot.DirectoryName==snapshot.DirectoryName||
               prior.Value.Parts.Any(part=>admission.Parts.Any(next=>next.Namespace.Equals(part.Namespace,StringComparison.OrdinalIgnoreCase)))||
               prior.Value.Assets.Any(item=>admission.Assets.Any(next=>next.Id==item.Id)))
                throw new InvalidDataException("Reusable namespace or resource identity already reserved");
        if(!same){
            var preview=SemanticProjectCatalog.Admit(baseline,null,true);
            preview.PublishReusablePack(admission,1);
            if((admission.Binary!=null||admission.Parts.Length==1&&admission.Ids.Length==2)&&admission.Ids.Contains(admission.Selected+"::Editor")&&
               admission.Inputs.CatalogManifests().Single(row=>row.Manifest.Namespace==admission.Selected).Manifest.Elements["Editor"].Kind=="view")
                inspectedTemplate=admission;
        }
        return admission;
    }
    public (ReusablePackExport.Registration Snapshot,string Authority) CaptureReusable(string store,string root,string digest)=>
        ReusablePackExport.CaptureNew(baseline,store,root,digest);
    public static JsonElement Removal(string digest)=>JsonSerializer.SerializeToElement(new{digest,removed=true},Web);
    static string? RemovalDigest(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Object||!value.TryGetProperty("digest",out var d)||d.ValueKind!=JsonValueKind.String)return null;
        string? digest=d.GetString();return digest is {Length:64}&&JsonElement.DeepEquals(value,Removal(digest))?digest:null;
    }
    public ReusablePackExport.Admission? FindReusable(string digest)=>Reusable.Where(row=>row.Value.Snapshot.Digest==digest).Select(row=>row.Value).SingleOrDefault();
    // This is an explicit structural operation, not the ordinary Save path.
    // The existing positive closed-source proof rules out unknown C# ABI
    // dependencies. Compare captured and confirmed semantic identities
    // conservatively; opaque/dynamic structure is not guessed. Retained
    // call records (even inactive ones needed by Undo) block removal.
    public string? RemovalBlocker(string digest,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(FindReusable(digest) is not { } admission)return "Active exact reusable receipt required";
        if(initialTargets is null)return "Exact initial semantic targets required";
        if(opaqueAuthoredHistory)return "A prior confirmed authored source is outside the closed removal proof";
        string[] namespaces=admission.Parts.Select(part=>part.Namespace).ToArray();
        string[] resources=admission.Assets.Select(item=>item.Id).ToArray();
        bool mentions(string text)=>namespaces.Any(owner=>text.Contains(owner,StringComparison.OrdinalIgnoreCase))||resources.Any(id=>text.Contains(id,StringComparison.OrdinalIgnoreCase));
        bool JsonMentions(JsonElement value)=>value.ValueKind switch
        {
            JsonValueKind.String=>mentions(value.GetString()!),
            JsonValueKind.Object=>value.EnumerateObject().Any(row=>mentions(row.Name)||JsonMentions(row.Value)),
            JsonValueKind.Array=>value.EnumerateArray().Any(JsonMentions),_=>false
        };
        foreach(var input in Reusable.Where(row=>row.Value.Snapshot.Digest!=digest).Select(row=>row.Value.Inputs).Prepend(baseline))
        {
            var proof=new ClosedContractProof(input);
            if(!proof.Enabled)return proof.Failure;
            if(input.Files.Where(row=>row.Key.EndsWith(".celem")||row.Key.EndsWith(".cpack")||row.Key.EndsWith(".cproj")||row.Key.EndsWith(".json")||row.Key.EndsWith(".csbody"))
                .Any(row=>{string text=LegacyRead.Decode(row.Value);return mentions(text)||
                    text.Contains("\\u",StringComparison.OrdinalIgnoreCase)||text.Contains("\\x",StringComparison.OrdinalIgnoreCase);}))
                return "A captured dependency or escaped resource reference is not proved independent";
        }
        foreach(var (target,saved) in state)
        {
            if(target==ResolutionTarget||IsReusable(target)||IsManaged(target)||saved.Version==1&&initialTargets.Contains(target))continue;
            if(mentions(target.ObjectId)||mentions(target.FieldId)||JsonMentions(saved.Value)||mentions(saved.Value.GetRawText()))
                return "A confirmed or retained semantic dependency still uses this closure";
            // Supported narrow state: direct primitive fields and positively
            // proved existing source text. All other structural operations
            // need a more complete dependency index before unregister.
            if(target.FieldId.StartsWith("body:",StringComparison.Ordinal)||target.FieldId.StartsWith("node:",StringComparison.Ordinal))
            {
                if(saved.Value.ValueKind!=JsonValueKind.String||!ClosedContractProof.LiteralBody(saved.Value.GetString()!))
                    return "A confirmed authored source is outside the closed removal proof";
                continue;
            }
            // A validated native call marker has exact structured feature
            // and typed binding identities. Independent call markers do
            // not require an entire project re-admission or guessed code.
            if(target.FieldId.StartsWith("insert:",StringComparison.Ordinal)&&BlueprintInsertion.IsCallValue(saved.Value))continue;
            if(target.FieldId.Length==0||!char.IsAsciiLetter(target.FieldId[0])||
                !target.FieldId.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_')||
                saved.Value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
                return "A confirmed structural dependency is outside the closed removal proof";
        }
        return null;
    }
    bool ValidReusable(RevisionTarget target,JsonElement value)
    {
        if(RemovalDigest(value) is { } digest)return activeReusable.Contains(target)&&knownReusable[target].Snapshot.Digest==digest;
        if(ReusablePackExport.Registration.Decode(value) is not { } snapshot||
            target!=ReusableTarget(snapshot.Digest)&&!(target.FieldId==ReusableField+":"+snapshot.Digest&&!knownReusable.ContainsKey(target)&&knownReusable.Count==0))return false;
        try{_=InspectReusable(snapshot);return true;}
        catch(Exception e)when(e is IOException or InvalidOperationException or InvalidDataException or ArgumentException or JsonException or BuildError or KeyNotFoundException or NullReferenceException){return false;}
    }
    public HomeProjectSettings.Pack[] ImportedPackMetadata{get;private set;}=[];
    public RevisionTarget ImportTarget=>new(root.Namespace+"::<project>",ImportField);
    public bool IsImport(RevisionTarget target)=>target==ImportTarget;
    public RevisionTarget Target=>new(root.Namespace+"::<project>",Field);
    public bool IsTarget(RevisionTarget target)=>target==Target;
    public string[] AvailableTargets=>allowed.Order(StringComparer.Ordinal).ToArray();
    public Candidate? Find(string id)=>candidates.GetValueOrDefault(id);
    ProjectConfiguration(Manifest root,string[] targets,IEnumerable<string> files,ReconstructionInputs baseline)
    {
        this.root=root;this.baseline=baseline;allowed=targets.ToHashSet(StringComparer.Ordinal);
        baselineNamespaces=root.Registry.Keys.Append(root.Namespace).ToHashSet(StringComparer.OrdinalIgnoreCase);
        occupiedPaths=files.SelectMany(path=>path.Split('/')).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public static ProjectConfiguration? Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope})return null;
        var manifests=inputs.CatalogManifests().ToArray();
        var project=manifests[0].Manifest;
        var result=new ProjectConfiguration(project,inputs.ApprovedTargets(),inputs.Files.Keys,inputs);
        // Most projects have no dormant registry entries. Avoid parsing
        // unrelated declarations when there is no possible candidate.
        var possible=manifests.Skip(1).Where(row=>row.Manifest.Namespace!="Confectory.Build.DotNet"&&
            !project.Dependencies.ContainsKey(row.Manifest.Namespace)&&row.Manifest.Dependencies.Count==0&&
            row.Manifest.Always.Count==0&&row.Manifest.Targets.Count==0&&row.Manifest.Entry is null&&
            row.Manifest.Elements.Count==2&&row.Manifest.Elements.Values.Count(x=>x.Kind=="function")==1&&
            row.Manifest.Elements.Values.Count(x=>x.Kind=="implementation")==1&&
            !manifests.Any(other=>other.Manifest.Dependencies.ContainsKey(row.Manifest.Namespace))).ToArray();
        if(possible.Length==0)return result;
        var declarations=manifests.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToArray();
        foreach(var row in possible)
        {
            var pack=row.Manifest;string ns=pack.Namespace;
            var owned=declarations.Where(e=>PackPaths.Namespace(e.Id)==ns).ToArray();
            var feature=owned.Single(e=>e.Kind=="function");var body=owned.Single(e=>e.Kind=="implementation");
            if(feature.Signature is not {Args.Count:0,Return:"int" or "void"}||
                body.Signature is null||!feature.Signature.Matches(body.Signature)||body.Function!=feature.Id||
                feature.Provides.Count!=1||!feature.Provides.TryGetValue(feature.Id,out var provider)||provider.Id!=body.Id||
                body.Bodies.Count!=1||!body.Bodies.TryGetValue("common",out var source)||source.SourceKind!="csharp"||
                owned.Any(e=>e.Parent is not null||e.Values.Count!=0||e.Options.Count!=0||e.Tool is not null||
                    e.Modules.Count!=0||e.Includes.Count!=0||e.Uses.Count!=0||e.Contains.Count!=0||e.Requires.Count!=0||
                    e.Defaults.Count!=0||e.Imports.Count!=0||e.Data.Count!=0||e.Fields.Count!=0)||
                manifests.Any(m=>m.Manifest.Entry==feature.Id||m.Manifest.Entry==body.Id||
                    m.Manifest.Always.Any(edge=>PackPaths.Namespace(edge.Id)==ns)||m.Manifest.Targets.Values.Any(edge=>PackPaths.Namespace(edge.Id)==ns))||
                declarations.Where(e=>PackPaths.Namespace(e.Id)!=ns).Any(e=>owned.Any(candidate=>ObjectCreationSpec.References(e,candidate.Id))||
                    e.Values.Values.Any(value=>value.Value.GetRawText().Contains(ns+"::",StringComparison.Ordinal))))continue;
            result.candidates.Add(ns,new(ns,pack.Version,feature.Id,project.Registry[ns],["pack:"+ns,feature.Id,body.Id]));
        }
        return result;
    }

    public JsonElement Encode(Choice choice)=>JsonSerializer.SerializeToElement(choice,Web);
    public Choice? Decode(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>2048)return null;
        var fields=value.EnumerateObject().ToArray();
        bool group=fields.Length==4;
        if(!fields.Select(f=>f.Name).ToHashSet(StringComparer.Ordinal).SetEquals(group?
            new[]{"pack","mode","targets","members"}:new[]{"pack","mode","targets"})||fields.Length is not (3 or 4))return null;
        try
        {
            var choice=value.Deserialize<Choice>(Web);
            if(group||choice?.Mode=="widget-set")
                return group&&choice is {Pack:null,Mode:"widget-set",Members:{Length:<=8} owners,Targets:{} all}&&
                    all.SequenceEqual(AvailableTargets)&&owners.SequenceEqual(owners.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))&&
                    owners.All(x=>x is {Length:>0 and <=160}&&OptionalAvailable(x))?choice:null;
            if(choice?.Mode is "widget-use" or "widget-off")
                return choice.Pack!=null&&choice.Targets!=null&&choice.Targets.SequenceEqual(AvailableTargets)&&
                    OptionalAvailable(choice.Pack)?choice:null;
            if(choice?.Targets is not {Length:>0 and <=3} targets||targets.Any(t=>t is null||!allowed.Contains(t))||
                !targets.SequenceEqual(targets.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))||
                choice.Mode is not ("registered" or "disabled" or "installed" or "entry")||
                (choice.Pack is null?choice.Mode!="registered":!candidates.ContainsKey(choice.Pack)))return null;
            return choice;
        }catch(JsonException){return null;}
    }
    public bool ValidImport(LocalPackSnapshot snapshot,Choice? selection)
    {
        if(knownReusable.Count>0||snapshot.Namespaces.Any(name=>baselineNamespaces.Contains(name)||liveManaged.ContainsKey(name))||occupiedPaths.Contains(snapshot.DirectoryName)||liveManaged.Values.Any(pack=>pack.DirectoryName.Equals(snapshot.DirectoryName,StringComparison.OrdinalIgnoreCase))||
            selection?.Mode=="widget-set"||selection?.Pack is { } selected&&selected!=snapshot.Namespace)return false;
        if(Imported is { } prior&&(snapshot.Namespace!=prior.Namespace||snapshot.Entry!=prior.Entry||
            snapshot.Provider!=prior.Provider||snapshot.Signature!=prior.Signature||snapshot.Graph?.Contract!=prior.Graph?.Contract||snapshot.Digest==prior.Digest))return false;
        return snapshot.Versions().All(version=>!acceptedVersions.TryGetValue(version.Namespace+"@"+version.Version,out var digest)||digest==version.Digest);
    }
    public bool Valid(RevisionTarget target,JsonElement value)=>target==ResolutionTarget?ValidResolutions(value):IsTarget(target)?Decode(value) is not null:IsManaged(target)?ValidManaged(target,value):IsReusable(target)?ValidReusable(target,value):
        IsImport(target)&&LocalPackSnapshot.Decode(value) is { } snapshot&&ValidImport(snapshot,null);
    public long ImportVersion(RevisionJournal journal)=>journal.Contains(ImportTarget)?journal.Get(ImportTarget).Version:0;
    public long SettingsVersion(RevisionJournal journal)=>checked(Version(journal)+ImportVersion(journal)+ReusableVersion(journal)+liveManaged.Count);
    void Adopt(LocalPackSnapshot snapshot)
    {
        Imported=snapshot;
        // At validated import/replay only, never during settings reads.
        ImportedPackMetadata=snapshot.Parts().Select(part=>HomeProjectSettings.CapturePack(
            new Parser(LegacyRead.Decode(part.Files[part.ManifestFile]),part.ManifestFile).ParseManifest(),false,false,part.Digest)).ToArray();
        foreach(var version in snapshot.Versions())acceptedVersions[version.Namespace+"@"+version.Version]=version.Digest;
        candidates[snapshot.Namespace]=new(snapshot.Namespace,snapshot.Version,snapshot.Entry,
            new(snapshot.RelativeManifest,new SourceLocation()),snapshot.Ids());
    }
    public void ObserveApplied(RevisionCommit commit)
    {
        if(commit.Changes is [var settingsChange]&&settingsChange.Target==Target&&
            Decode(settingsChange.Value) is {Mode:"widget-use" or "widget-off" or "widget-set"} use)
        {
            var owners=use.WidgetOwners();
            foreach(var old in activeOptional.Except(owners))widgetFunctions!.SetOptional(old,false);
            foreach(var added in owners.Except(activeOptional))widgetFunctions!.SetOptional(added,true);
            activeOptional=owners;
        }
        else ObserveOptional(commit);
        if(commit.Changes is [var display]&&display.Target==ResolutionTarget)
        {
            PreviousResolutions=Resolutions;
            Resolutions=display.Value.Clone();
            return;
        }
        // Ordinary saves inspect only their own authored source delta.
        // Undo/history must not revive an opaque earlier body after removal.
        if(!opaqueAuthoredHistory&&commit.Changes.Any(change=>
             (change.Target.FieldId.StartsWith("body:",StringComparison.Ordinal)||change.Target.FieldId.StartsWith("node:",StringComparison.Ordinal)||change.Target.FieldId.StartsWith("node-helper:",StringComparison.Ordinal))&&
             (change.Value.ValueKind!=JsonValueKind.String||!ClosedContractProof.LiteralBody(change.Value.GetString()!))))
            opaqueAuthoredHistory=true;
        if(commit.Changes is [var grant]&&IsManaged(grant.Target))
        {
            var pack=LiveManagedPack.Decode(grant.Value)??throw new InvalidDataException("Invalid managed pack grant");
            _=InspectManaged(pack.Namespace);
            liveOwners!.Apply(pack);
            liveManaged.Add(pack.Namespace,pack);
        }
        if(commit.Changes is [var reusable]&&IsReusable(reusable.Target))
        {
            if(RemovalDigest(reusable.Value) is not null){
                widgetFunctions?.SetProvider(knownReusable[reusable.Target],false);
                activeReusable.Remove(reusable.Target);
            }
            else
            {
                var admission=InspectReusable(ReusablePackExport.Registration.Decode(reusable.Value)??throw new InvalidDataException("Invalid reusable registration"));
                widgetFunctions?.SetProvider(admission,true);
                knownReusable[reusable.Target]=admission;activeReusable.Add(reusable.Target);inspectedTemplate=null;
            }
        }
        if(commit.Changes is [var change]&&IsImport(change.Target))
            Adopt(LocalPackSnapshot.Decode(change.Value)??throw new InvalidDataException("Invalid accepted pack"));
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,WidgetLayouts? widgets)
    {
        if(widgets!=null&&commit.Changes.Any(c=>c.Target.FieldId is "Width" or "Height"&&widgets.Screens.Contains(c.Target.ObjectId))&&
           !FitsScreens(Resolutions,widgets,t=>commit.Changes.FirstOrDefault(c=>c.Target==t)?.Value??state[t].Value))return false;
        if(commit.Changes.Any(change=>change.Target.FieldId==ResolutionField))
            return commit.Author==ResolutionAuthor&&commit.WorkerOrigin is null&&commit.Changes is [var display]&&
                display.Target==ResolutionTarget&&ValidResolutions(display.Value)&&FitsScreens(display.Value,widgets,t=>state[t].Value)&&!JsonElement.DeepEquals(display.Value,Resolutions);
        if(commit.Changes.Any(change=>IsManagedField(change.Target.FieldId)))
            return commit.Author==ManagedAuthor&&commit.Changes is [var grant]&&IsManaged(grant.Target)&&grant.BaseVersion==0&&ValidManaged(grant.Target,grant.Value);
        if(commit.Changes.Any(change=>IsReusableField(change.Target.FieldId)))
            return commit.Author==ReusableAuthor&&commit.Changes is [var registration]&&IsReusable(registration.Target)&&
                ValidReusable(registration.Target,registration.Value)&&
                (RemovalDigest(registration.Value) is not { } digest||RemovalBlocker(digest,state) is null);
        if(commit.Changes.Any(change=>change.Target.FieldId==ImportField))
        {
            if(commit.Author!=ImportAuthor||commit.Changes is not [var import]||!IsImport(import.Target)||
                LocalPackSnapshot.Decode(import.Value) is not { } snapshot)return false;
            return ValidImport(snapshot,state.TryGetValue(Target,out var choice)?Decode(choice.Value):null);
        }
        if(!commit.Changes.Any(change=>change.Target.FieldId==Field))return true;
        if(commit.Author!=Author||commit.Changes is not [var change]||!Valid(change.Target,change.Value))return false;
        // Explicit changes only. Never silently
        // restore/replace a prior candidate when operator config changes.
        var next=Decode(change.Value)!;
        if(next.Mode=="widget-set"){
            if(commit.WorkerOrigin!=null||Imported!=null)return false;
            string[] before=[];
            if(state.TryGetValue(Target,out var priorSet)){
                if(Decode(priorSet.Value) is not {Mode:"widget-set" or "widget-use" or "widget-off"} previousSet)return false;
                before=previousSet.WidgetOwners();
            }
            var after=next.WidgetOwners();
            var removed=before.Except(after).ToArray();
            // One operation only: add a set, or remove one proven independent direct edge.
            return removed.Length==0?after.Length>before.Length:
                removed.Length==1&&before.Length==after.Length+1&&!OptionalInUse(removed[0],state);
        }
        if(next.Mode is "widget-use" or "widget-off")
            return commit.WorkerOrigin==null&&Imported==null&&
                (state.TryGetValue(Target,out var prev)?
                    Decode(prev.Value) is {Mode:"widget-use" or "widget-off"} old&&old.Pack==next.Pack&&old.Mode!=next.Mode:
                    next.Mode=="widget-use")&&
                (next.Mode=="widget-use"||!OptionalInUse(next.Pack!,state));
        if(state.TryGetValue(Target,out var previous)&&Decode(previous.Value)?.Mode is "widget-use" or "widget-off" or "widget-set")return false;
        return (Imported is null||next.Pack==Imported.Namespace)&&
            (!state.TryGetValue(Target,out var prior)||Decode(prior.Value)?.Pack is not { } pack||next.Pack==pack);
    }
    public Choice? Current(RevisionJournal journal)=>journal.Contains(Target)?Decode(journal.Get(Target).Value):null;
    public long Version(RevisionJournal journal)=>journal.Contains(Target)?journal.Get(Target).Version:0;
    public string[] Targets(RevisionJournal journal)=>Current(journal)?.Targets??AvailableTargets;
    public string? Entry(Choice? choice)=>choice?.Mode=="entry"&&choice.Pack is { } pack?candidates[pack].Entry:root.Entry;
    public void Materialize(string path,Dictionary<string,byte[]> files,Choice choice)
    {
        var project=new Parser(LegacyRead.Decode(files[path]),path).ParseManifest();
        if(project.Namespace!=root.Namespace||project.Entry!=root.Entry||
            !project.Targets.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(allowed))throw new InvalidDataException("Project configuration basis differs");
        foreach(var name in project.Targets.Keys.Where(name=>!choice.Targets.Contains(name,StringComparer.Ordinal)).ToArray())project.Targets.Remove(name);
        if(choice.Mode is "widget-use" or "widget-off" or "widget-set"){
            foreach(string owner in choice.WidgetOwners()){
                if(!OptionalAvailable(owner)||!project.Registry.TryGetValue(owner,out var reg)||reg.Path!=root.Registry[owner].Path||
                    project.Dependencies.ContainsKey(owner))throw new InvalidDataException("Optional Widget registration changed");
                project.Dependencies.Add(owner,new(widgetFunctions!.OptionalVersion(owner),reg.Loc));
            }
        }
        else if(choice.Pack is { } ns)
        {
            var candidate=candidates[ns];
            if(Imported is { } imported&&imported.Namespace==ns)
            {
                if(imported.Namespaces.Any(name=>project.Registry.ContainsKey(name)||project.Dependencies.ContainsKey(name)))
                    throw new InvalidDataException("New local pack namespace collision");
                if(choice.Mode!="disabled")
                {
                    imported.Materialize(path,files);foreach(var registration in imported.Registrations())project.Registry.Add(registration.Namespace,new(registration.Relative,new SourceLocation()));
                    if(choice.Mode is "installed" or "entry")project.Dependencies.Add(ns,new(candidate.Version,candidate.Locator.Loc));
                }
            }
            else
            {
                if(!project.Registry.TryGetValue(ns,out var locator)||locator.Path!=candidate.Locator.Path||project.Dependencies.ContainsKey(ns))
                    throw new InvalidDataException("Captured pack registration differs");
                if(choice.Mode=="disabled")project.Registry.Remove(ns);
                else if(choice.Mode is "installed" or "entry")project.Dependencies.Add(ns,new(candidate.Version,locator.Loc));
            }
        }
        project.Entry=Entry(choice);
        OverlayBuild.WriteNativeManifest(path,files,project);
    }
}
