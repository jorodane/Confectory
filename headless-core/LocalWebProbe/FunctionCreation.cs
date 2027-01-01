using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// An explicit local function + common implementation + entry import command.
// Exact baseline admission supplies namespace, reservations and caller identity.
// Save validates a small declaration and the exact four-target C# or
// five-target initial native Blueprint receipt; no compilation or source IO.
internal sealed partial class FunctionCreation
{
    public const string Type="function-create";
    public const string Form="function:new";
    public const string ProviderForm="provider:new",ProviderFormType="provider-create",ProviderPrefix="provider:create:";
    const string Prefix="function:create:";
    const string BlueprintPrefix="function:create-blueprint:";
    const string UnboundPrefix="function:create-unbound:";
    const string ScopedPrefix="function:create-module-provider:";
    public const string ContractEdit="$contract-edit",ContractEditType="function-contract-edit",ContractReorder="$contract-reorder",ContractReorderType="function-contract-reorder";
    readonly Dictionary<string,FunctionSignature> scopedSignatures=new(StringComparer.Ordinal);
    readonly Dictionary<string,AdditionalProvider> additionalProviders=new(StringComparer.Ordinal);
    readonly HashSet<string> evolvable=new(StringComparer.Ordinal),specialized=new(StringComparer.Ordinal);
    readonly HashSet<string> scopedProviders=new(StringComparer.Ordinal),unbound=new(StringComparer.Ordinal),linked=new(StringComparer.Ordinal),lockTransitions=new(StringComparer.Ordinal);
    const string GraphField="$graph";
    const string ImportPrefix="import:";
    internal const string Contract="$contract";
    public sealed record Definition(FunctionSignature Signature,string Text,bool Blueprint=false,Composition? Chain=null,ReferenceLink? Reference=null,ModuleCall? Bound=null);
    public sealed record NewFunction(string Name,Definition Definition,string Text,bool Unbound=false,bool ScopedProvider=false);
    public sealed record AdditionalProvider(string Name,string Feature,FunctionSignature Signature,RevisionTarget Marker,string? Donor=null,long DonorVersion=0);
    public sealed record ProviderCopyChoice(string Id,long Version,string BodyOrigin,string Target,string[]? Origins=null);
    public sealed record CapturedDonor(string Feature,FunctionSignature Signature,string Donor,string Origin,RevisionTarget Target,string Path,NativeScopedMethodImports.Proof? MethodContext=null);
    readonly Dictionary<string,CapturedDonor> capturedDonors=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeProviderGraphCopy.Donor> graphDonors=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeProviderCopySet> copySets=new(StringComparer.Ordinal);
    readonly Dictionary<string,NativeProviderGraphCopy.Snapshot[]> copiedGraphs=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<RevisionTarget>> copiedBindings=new(StringComparer.Ordinal);
    HashSet<string> originalPaths=new(StringComparer.OrdinalIgnoreCase);
    public void AttachCapturedDonors(ReconstructionInputs? inputs,TypedDataCatalog typed,ContractAuthoring contracts)
    {
        if(inputs is null)return;
        originalPaths=inputs.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var donor in typed.GraphCopyDonors())
        {
            if(contracts.ModuleChoice(donor.Feature) is null)continue;
            graphDonors.Add(donor.Id,donor);
            scopedProviders.Add(donor.Feature);scopedSignatures.TryAdd(donor.Feature,donor.Signature);
        }
        foreach(var set in typed.CaptureCopySets(inputs))
        {
            if(contracts.ModuleChoice(set.Feature) is null)continue;
            copySets.Add(set.Id,set);
            scopedProviders.Add(set.Feature);scopedSignatures.TryAdd(set.Feature,set.Signature);
        }
        foreach(var donor in typed.CaptureCopyDonors(inputs))
        {
            if(contracts.ModuleChoice(donor.Feature) is null)continue;
            capturedDonors.Add(donor.Donor,donor);
            scopedProviders.Add(donor.Feature);scopedSignatures.TryAdd(donor.Feature,donor.Signature);
        }
    }
    public string Anchor { get; }
    public bool SupportsBlueprint { get; }
    public bool SupportsScopedProvider=>SupportsBlueprint&&nominalAllowed is not null;
    readonly string projectNamespace,projectDirectory,anchorPath;
    readonly HashSet<string> names,aliases,paths;
    ManagedDeclarationNames? managed;
    public string[] ManagedOwners()=>managed?.Owners()??[];
    internal void GrantEmptyManaged(LiveManagedPack pack)=>
        (managed??=new ManagedDeclarationNames(projectNamespace)).GrantEmptyManaged(pack,projectDirectory);
    bool ManagedName(string? name)=>name?.Contains('/')==true;
    string? KeyForId(string id)=>managed?.Key(id)??(id.StartsWith(projectNamespace+"::",StringComparison.Ordinal)?id[(projectNamespace.Length+2)..]:null);
    bool RootFunction(string id)=>id.StartsWith(projectNamespace+"::",StringComparison.Ordinal);
    FunctionCreation(string projectNamespace,string projectDirectory,string anchor,string anchorPath,
        IEnumerable<string> names,IEnumerable<string> aliases,IEnumerable<string> paths,bool supportsBlueprint)
    {
        this.projectNamespace=projectNamespace;this.projectDirectory=projectDirectory;
        Anchor=anchor;this.anchorPath=anchorPath;SupportsBlueprint=supportsBlueprint;
        this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);
        this.aliases=aliases.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string prefix=string.IsNullOrEmpty(projectDirectory)?"":projectDirectory+"/";
        this.paths=paths.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }
    public static FunctionCreation? Admit(ReconstructionInputs? inputs)
    {
        // Pair mode has explicit declaration claims, which the shared
        // reservation validator composes with this function receipt.
        // The older sole-schema creation scope is not yet composable.
        if(inputs?.Selection is not {Authored:true,SchemaFields:false} selection||
            selection.ObjectSchema is { } scope&&!ObjectCreationSpec.Integrated(scope)&&!scope.StartsWith(ObjectCreationSpec.PairScope,StringComparison.Ordinal))return null;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string prefix=project.Namespace+"::";
        string dir=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string? Local(string? id)=>id is not null&&id.StartsWith(prefix,StringComparison.Ordinal)?id[prefix.Length..]:null;
        string ElementPath(Locator locator)=>DeclarationInventory.OwnedRelative(dir,locator.Path,".celem").Replace('\\','/');
        if(Local(project.Entry) is not { } entry||!project.Elements.TryGetValue(entry,out var featureLocator)||featureLocator.Kind!="function")return null;
        var feature=new Parser(LegacyRead.Decode(inputs.Files[ElementPath(featureLocator)]),"<entry>").ParseElement();
        // A game entry may also provide imported runtime pack bindings.
        // Never treat another local contract or provider as the entry.
        if(feature.Parent is not null||feature.Provides.Any(pair=>pair.Key!=feature.Id&&
                (Local(pair.Key)!=null||Local(pair.Value.Id)!=null))||
            !feature.Provides.TryGetValue(feature.Id,out var provided)||
            Local(provided.Id) is not { } impl||!project.Elements.TryGetValue(impl,out var implLocator)||implLocator.Kind!="implementation")return null;
        string anchorPath=ElementPath(implLocator);
        var caller=new Parser(LegacyRead.Decode(inputs.Files[anchorPath]),"<entry-implementation>").ParseElement();
        if(caller.Parent is not null||caller.Function!=feature.Id||caller.Bodies.Count!=1||
            !caller.Bodies.TryGetValue("common",out var body)||body.SourceKind!="csharp"||
            !inputs.AuthoredTargets().Any(target=>target.Target==new RevisionTarget(caller.Id,"body:common")))return null;
        var result=new FunctionCreation(project.Namespace,dir,caller.Id,anchorPath,project.Elements.Keys,caller.Imports.Keys,inputs.Files.Keys,selection.ObjectSchema==ObjectCreationSpec.MultiScope);
        result.PictureSurface=PictureEntry(feature,caller);
        result.entryImports=caller.Imports.ToDictionary(x=>x.Key,x=>x.Value,StringComparer.Ordinal);
        if(result.SupportsBlueprint&&selection.ManagedAuthoring)result.managed=ManagedDeclarationNames.Admit(inputs);
        result.AdmitPackCalls(inputs);
        return result;
    }
    string Qualified(string name)=>managed?.Id(name)??projectNamespace+"::"+name;
    string FileName(string name,string suffix)=>"overlay-function-"+ManagedDeclarationNames.Local(name)+suffix;
    string Relative(string name,string suffix)
    {
        string directory=ManagedName(name)?managed?.DirectoryFor(managed.Owner(name))??throw new InvalidDataException("Managed function owner not granted"):projectDirectory;
        return directory.Length==0?FileName(name,suffix):directory+"/"+FileName(name,suffix);
    }
    public RevisionTarget Marker(string name,bool blueprint=false)=>new(Anchor,(blueprint?BlueprintPrefix:Prefix)+name);
    internal RevisionTarget UnboundMarker(string name)=>new(Anchor,UnboundPrefix+name);
    RevisionTarget ScopedMarker(string name)=>new(Anchor,ScopedPrefix+name);
    bool IsScopedMarker(RevisionTarget target)=>SupportsScopedProvider&&target.FieldId.StartsWith(ScopedPrefix,StringComparison.Ordinal);
    bool IsUnboundMarker(RevisionTarget target)=>SupportsBlueprint&&target.FieldId.StartsWith(UnboundPrefix,StringComparison.Ordinal);
    bool BlueprintMarker(RevisionTarget target)=>target.FieldId?.StartsWith(BlueprintPrefix,StringComparison.Ordinal)==true;
    bool Isolated(RevisionTarget target)=>IsUnboundMarker(target)||IsScopedMarker(target)||BlueprintMarker(target)&&ManagedName(target.FieldId[BlueprintPrefix.Length..]);
    public RevisionTarget GraphTarget(string name)=>new(Qualified(name+"_Body"),GraphField);
    public RevisionTarget NodeTarget(string name)=>new(Qualified(name+"_Body"),"node:"+CreatedBlueprint.Node);
    public RevisionTarget SourceTarget(string name,bool blueprint)=>blueprint?NodeTarget(name):BodyTarget(name);
    public string NodePath(string name)=>Relative(name,".node.json");
    public string GraphPath(string name)=>Relative(name,".graph.json");
    bool CanBlueprintName(string? name)=>(SupportsBlueprint||installed!=null)&&CanName(name)&&(ManagedName(name)||
        !paths.Contains(FileName(name!,".graph.json"))&&!paths.Contains(FileName(name!,".node.json")));
    public RevisionTarget ContractTarget(string name)=>new(Qualified(name),Contract);
    public RevisionTarget BodyTarget(string name)=>new(Qualified(name+"_Body"),"body:common");
    public RevisionTarget ImportTarget(string name)=>new(Anchor,ImportPrefix+name);
    public string BodyPath(string name)=>Relative(name,".csbody");
    public string ImplementationPath(string name)=>Relative(name,"-body.celem");
    public string? NameForImplementation(string id)=>NewBody(new(id,"body:common"));
    public bool Exists(string name,Func<RevisionTarget,bool> contains)=>contains(Marker(name))&&contains(ContractTarget(name))&&
        contains(BodyTarget(name))&&contains(ImportTarget(name));
    public FunctionSignature? KnownProviderSignature(string implementation)
    {
        if(NameForImplementation(implementation) is not { } name)return null;
        return additionalProviders.TryGetValue(name,out var provider)?provider.Signature:scopedSignatures.GetValueOrDefault(Qualified(name));
    }
    public RevisionTarget? ManagedContractForImplementation(string id)
    {
        if(NameForImplementation(id) is not { } name||!ManagedName(name))return null;
        return new(additionalProviders.TryGetValue(name,out var provider)?provider.Feature:Qualified(name),Contract);
    }
    public bool IsAdditionalProvider(string name)=>additionalProviders.ContainsKey(name);
    public bool HasConfirmedCommon(string name,Func<RevisionTarget,bool> contains)=>additionalProviders.TryGetValue(name,out var provider)?contains(provider.Marker)&&contains(BodyTarget(name)):contains(ContractTarget(name))&&
        (contains(BodyTarget(name))&&(contains(Marker(name))&&contains(ImportTarget(name))||
            ManagedName(name)&&(contains(UnboundMarker(name))||contains(ScopedMarker(name))))||
         ManagedName(name)&&contains(Marker(name,true))&&contains(GraphTarget(name))&&contains(NodeTarget(name)));
    internal (ObservedBlueprint Observation,CreatedBlueprint Graph,string ImplementationPath,string GraphPath,string NodePath)? TargetGraph(string id,string variant,Func<RevisionTarget,RevisionValue?> get)
    {
        if(variant is not ("windows" or "linux")||NameForImplementation(id) is not { } name||!ManagedName(name)||
            !HasConfirmedCommon(name,key=>get(key) is not null)||IsScopedProvider(Qualified(name))||
            get(ContractTarget(name))?.Value.GetString() is not { } contract||ParseSignature(Qualified(name),contract) is not { } signature||
            !PrimitiveSignature(signature))return null;
        bool commonBlueprint=get(GraphTarget(name)) is not null;
        var definition=new Definition(signature,"",commonBlueprint);
        string feature=FeatureSource(name,signature),implementation=ImplementationSource(name,definition);
        string directory=DeclarationInventory.DirectoryPart(ImplementationPath(name));
        string file="overlay-target-"+ManagedDeclarationNames.Local(name)+"_Body-"+variant;
        string Relative(string leaf)=>directory.Length==0?leaf:directory+"/"+leaf;
        implementation=LegacyDirectDataEdit.InsertStatement(implementation,$"blueprint {variant} {JsonSerializer.Serialize(file+".graph.json")};");
        var graph=CreatedBlueprint.Create(feature,implementation,file+".node.json",variant);
        var observed=new ObservedBlueprint(id,"",feature,implementation,LegacyRead.Encode(graph.Graph.ToJsonString(),false),
            new(StringComparer.Ordinal){[CreatedBlueprint.Node]=graph.Record(CreatedBlueprint.InitialSource(signature))})
            {VariantProof=true,SharedVariant=true,BodyTarget=variant};
        return (observed,graph,ImplementationPath(name),Relative(file+".graph.json"),Relative(file+".node.json"));
    }
    BlueprintScopeIndex? privateTopology;
    public void AttachPrivateTopology(BlueprintScopeIndex index)=>privateTopology=index;
    public PrivateSlotCopy? PrivateSlots{get;private set;}
    public void AttachPrivateSlots(ContractAuthoring contracts,TypedDataCatalog typed,ObjectCreationSpec? creation,ReconstructionInputs? inputs){referenceTypes=typed;PrivateSlots=new(this,contracts,typed,creation,inputs);}
    public string? ProviderMarker(RevisionTarget target)
    {
        if(!IsScopedProvider(target.ObjectId))return null;
        string? local=PrivateSlotCopy.Target(target)?PrivateSlotCopy.Read(target)?.Local:
            target.FieldId.StartsWith(ProviderPrefix,StringComparison.Ordinal)?target.FieldId[ProviderPrefix.Length..]:null;
        if(local is null)return null;
        string name=PackPaths.Namespace(target.ObjectId)+"/"+local;
        return CanName(name)?name:null;
    }
    public RevisionTarget[] ProviderClaims(RevisionTarget target)=>ProviderMarker(target) is { } name&&PrivateSlots?.Existing(target)!=true?
        [new(ContractTarget(name).ObjectId,"$declaration"),new(BodyTarget(name).ObjectId,"$declaration")]:[];
    public bool NewProviderAvailable(RevisionTarget target,Func<RevisionTarget,bool> contains)=>ProviderMarker(target) is { } name&&
        !contains(target)&&Unclaimed(name,contains)&&!additionalProviders.ContainsKey(name);
    public bool ProviderAvailable(RevisionTarget target,Func<RevisionTarget,bool> contains)=>PrivateSlotCopy.Target(target)?
        PrivateSlots?.CanWrite(target,contains)==true:NewProviderAvailable(target,contains);
    string? ProviderText(RevisionTarget target,JsonElement value)=>!PrivateSlotCopy.Target(target)&&ProviderMarker(target) is not null&&Shape(value,"name","source")&&
        value.GetProperty("name").ValueKind==JsonValueKind.String&&value.GetProperty("name").GetString()==target.FieldId[ProviderPrefix.Length..]&&
        value.GetProperty("source").ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetProperty("source").GetString()!)?value.GetProperty("source").GetString():null;
    (string Donor,long Version)? ProviderCopy(RevisionTarget target,JsonElement value)
    {
        if(ProviderMarker(target) is not { } name||!CanBlueprintName(name)||
            !(PrivateSlotCopy.Target(target)?Shape(value,"name","donor","donorVersion","owner")&&
                value.GetProperty("owner").ValueKind==JsonValueKind.String&&value.GetProperty("owner").GetString()==PrivateSlotCopy.Read(target)?.Owner:
                Shape(value,"name","donor","donorVersion"))||
            value.GetProperty("name").ValueKind!=JsonValueKind.String||value.GetProperty("name").GetString()!=ManagedDeclarationNames.Local(name)||
            value.GetProperty("donor").ValueKind!=JsonValueKind.String||value.GetProperty("donor").GetString() is not {Length:>0 and <=256} donor||
            value.GetProperty("donorVersion").ValueKind!=JsonValueKind.Number||!value.GetProperty("donorVersion").TryGetInt64(out long version)||version<1)return null;
        return (donor,version);
    }
    CapturedDonor? CopyDonor(string feature,string donor)
    {
        if(!scopedSignatures.TryGetValue(feature,out var signature)||!CopySignature(signature))return null;
        if(capturedDonors.TryGetValue(donor,out var captured))
            return captured.Feature==feature&&captured.Signature.Format()==signature.Format()?captured:null;
        if(NameForImplementation(donor) is not { } name)return null;
        if(additionalProviders.TryGetValue(name,out var other))
        {
            if(other.Feature!=feature||other.Donor is not null||!signature.Matches(other.Signature))return null;
        }
        else if(donor!=feature+"_Body"||!scopedProviders.Contains(feature)||!signature.Matches(KnownProviderSignature(donor)))return null;
        return new(feature,signature,donor,donor,BodyTarget(name),BodyPath(name));
    }
    NativeProviderGraphCopy.Donor? GraphDonor(string feature,string donor)=>graphDonors.TryGetValue(donor,out var found)&&found.Feature==feature&&
        scopedSignatures.TryGetValue(feature,out var signature)&&found.Signature.Format()==signature.Format()?found:null;
    NativeProviderCopySet? CopySet(string feature,string donor)=>copySets.TryGetValue(donor,out var set)&&set.Feature==feature&&
        scopedSignatures.TryGetValue(feature,out var signature)&&set.Signature.Format()==signature.Format()?set:null;
    public ProviderCopyChoice[] CopyChoices(string feature,RevisionJournal journal)=>scopedSignatures.TryGetValue(feature,out var contract)&&CopySignature(contract)?
        additionalProviders.Values.Where(provider=>provider.Feature==feature&&provider.Donor is null).Select(provider=>BodyTarget(provider.Name).ObjectId)
        .Concat(capturedDonors.Values.Where(donor=>donor.Feature==feature).Select(donor=>donor.Donor)).Prepend(feature+"_Body").Distinct(StringComparer.Ordinal)
        .Select(id=>CopyDonor(feature,id)).OfType<CapturedDonor>().Where(donor=>journal.Contains(donor.Target))
        .Select(donor=>new ProviderCopyChoice(donor.Donor,journal.Get(donor.Target).Version,donor.Origin,donor.Target.FieldId["body:".Length..]))
        .Concat(graphDonors.Values.Where(donor=>donor.Feature==feature).Select(donor=>new ProviderCopyChoice(donor.Id,
            donor.Version(key=>journal.Contains(key)?journal.Get(key):null),donor.Observed.Implementation,donor.Target)).Where(choice=>choice.Version>0))
        .Concat(copySets.Values.Where(set=>set.Feature==feature).Select(set=>new ProviderCopyChoice(set.Id,
            set.Version(key=>journal.Contains(key)?journal.Get(key):null),set.Parts[0].Origin,string.Join(" + ",set.Parts.Select(part=>part.Target)),
            set.Parts.Select(part=>part.Origin).Distinct(StringComparer.Ordinal).ToArray())).Where(choice=>choice.Version>0))
        .ToArray():[];
    public RevisionChange[]? PlanProvider(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)=>
        PrivateSlotCopy.Target(target)?PrivateSlots?.Plan(target,value,get):PlanNewProvider(target,value,get);
    internal RevisionChange[]? PlanNewProvider(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!NewProviderAvailable(target,key=>get(key) is not null)||ProviderMarker(target) is not { } name||!scopedSignatures.TryGetValue(target.ObjectId,out var signature))return null;
        if(ProviderText(target,value) is { } text)return [new(target,0,value),new(BodyTarget(name),0,JsonSerializer.SerializeToElement(text))];
        if(ProviderCopy(target,value) is not { } copy)return null;
        try
        {
            var provider=new AdditionalProvider(name,target.ObjectId,signature,target,copy.Donor,copy.Version);
            var changes=new List<RevisionChange>{new(target,0,value)};
            if(CopySet(target.ObjectId,copy.Donor) is { } set)
            {
                if(!PrivateSlotCopy.Target(target)||set.Version(get)!=copy.Version)return null;
                var snapshots=BuildProviderGraphs(provider);
                foreach(var part in set.Parts)
                {
                    var snapshot=snapshots.Single(graph=>graph.Observation.BodyTarget==part.Target);
                    changes.Add(new(snapshot.View,0,JsonSerializer.SerializeToElement(LegacyRead.Decode(snapshot.Observation.GraphBytes))));
                    foreach(var row in snapshot.Records)
                    {
                        var reads=part.Graph is { } graph?new RevisionTarget(graph.Observed.ScopeId,"node:"+row.Key):part.Code!.Target;
                        if(get(reads) is not { } source||source.Value.ValueKind!=JsonValueKind.String||!AuthoredSourceTarget.Valid(source.Value.GetString()!))return null;
                        changes.Add(new(row.Target,0,source.Value.Clone()));
                    }
                }
            }
            else if(GraphDonor(target.ObjectId,copy.Donor) is { } native)
            {
                if(!PrivateSlotCopy.Target(target)||native.Version(get)!=copy.Version)return null;
                foreach(var snapshot in BuildProviderGraphs(provider))
                {
                    changes.Add(new(snapshot.View,0,JsonSerializer.SerializeToElement(LegacyRead.Decode(snapshot.Observation.GraphBytes))));
                    foreach(var row in snapshot.Records)
                    {
                        var source=get(new(native.Observed.ScopeId,"node:"+row.Key));
                        if(source is null||source.Value.ValueKind!=JsonValueKind.String||!AuthoredSourceTarget.Valid(source.Value.GetString()!))return null;
                        changes.Add(new(row.Target,0,source.Value.Clone()));
                    }
                }
            }
            else
            {
                if(CopyDonor(target.ObjectId,copy.Donor) is not { } basis||
                    ((basis.Target.FieldId!="body:common"||basis.MethodContext is not null)&&!PrivateSlotCopy.Target(target))||
                    get(basis.Target) is not { } donor||donor.Version!=copy.Version||
                    donor.Value.ValueKind!=JsonValueKind.String||!AuthoredSourceTarget.Valid(donor.Value.GetString()!))return null;
                var snapshot=BuildProviderGraphs(provider).Single();
                changes.Add(new(snapshot.View,0,JsonSerializer.SerializeToElement(LegacyRead.Decode(snapshot.Observation.GraphBytes))));
                changes.Add(new(snapshot.Records.Single().Target,0,donor.Value.Clone()));
            }
            return changes.Skip(1).All(change=>get(change.Target) is null)?changes.ToArray():null;
        }
        catch(Exception error)when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException or KeyNotFoundException or OverflowException){return null;}
    }
    public AdditionalProvider[] AdditionalProviders()=>additionalProviders.Values.Where(p=>PrivateSlots?.IsActive(BodyTarget(p.Name).ObjectId)!=false).OrderBy(p=>p.Name,StringComparer.Ordinal).ToArray();
    internal AdditionalProvider? GetProvider(string name)=>additionalProviders.GetValueOrDefault(name);
    internal string? RequiredPrivateModule(RevisionTarget marker,JsonElement value)=>ProviderCopy(marker,value) is { } copy?
        CopyDonor(marker.ObjectId,copy.Donor)?.MethodContext?.Module:null;
    internal Element? ProviderCopyDeclaration(RevisionTarget marker,JsonElement value)=>ProviderMarker(marker) is { } name&&ProviderCopy(marker,value) is { } copy?
        new Parser(ProviderSource(new(name,marker.ObjectId,scopedSignatures[marker.ObjectId],marker,copy.Donor,copy.Version)),"<private-copy-candidate>").ParseElement():null;
    public TargetProjectObject[] ProviderBodyViews(AdditionalProvider provider,RevisionJournal journal)=>provider.Donor is null?
        [new(BodyTarget(provider.Name).ObjectId,[new("body:common",AuthoredSourceTarget.Type,true,journal.Get(BodyTarget(provider.Name)).Value)])]:
        ProviderGraphSnapshots(provider).Select(snapshot=>new TargetProjectObject(snapshot.View.ObjectId,
            [new(GraphField,AuthoredSourceTarget.Type,false,journal.Get(snapshot.View).Value),
                ..snapshot.Records.Select(row=>new TargetProjectField(row.Target.FieldId,AuthoredSourceTarget.Type,true,journal.Get(row.Target).Value))])).ToArray();
    public string[] ProviderScopeIds(string name)=>additionalProviders.TryGetValue(name,out var provider)?
        ProviderGraphSnapshots(provider).Select(snapshot=>snapshot.View.ObjectId).Prepend(BodyTarget(name).ObjectId).Distinct(StringComparer.Ordinal).ToArray():[];
    public string[] ProviderBodyTargets(AdditionalProvider provider)=>provider.Donor is null?["common"]:
        ProviderGraphSnapshots(provider).Select(snapshot=>snapshot.Observation.BodyTarget).ToArray();
    string VariantFile(string name,string target,string suffix)=>FileName(name,target=="common"?suffix:"-"+target+suffix);
    string VariantPath(string name,string target,string suffix)=>Relative(name,target=="common"?suffix:"-"+target+suffix);
    string CopyBodyTarget(AdditionalProvider provider)=>provider.Donor is null?"common":
        GraphDonor(provider.Feature,provider.Donor)?.Target??
        (CopyDonor(provider.Feature,provider.Donor)??throw new InvalidDataException("Exact copied target unavailable")).Target.FieldId["body:".Length..];
    string ProviderSource(AdditionalProvider provider)
    {
        var set=provider.Donor is { } selected?CopySet(provider.Feature,selected):null;
        string text=$"implementation {BodyTarget(provider.Name).ObjectId} for {provider.Feature} {provider.Signature.Format()} {{ "+
            (provider.Donor is null?$"body common {JsonSerializer.Serialize(FileName(provider.Name,".csbody"))};":
                set is not null?string.Join(" ",set.Parts.Select(part=>$"blueprint {part.Target} {JsonSerializer.Serialize(VariantFile(provider.Name,part.Target,".graph.json"))};")):
                $"blueprint {CopyBodyTarget(provider)} {JsonSerializer.Serialize(FileName(provider.Name,".graph.json"))};")+" }\n";
        // Preserve the exact same native import set from the proven original
        // graph declaration. C# body sets without graph context have no imports.
        var originalGraph=set?.Parts.Select(part=>part.Graph).OfType<NativeProviderGraphCopy.Donor>().FirstOrDefault()??
            (provider.Donor is { } donor?GraphDonor(provider.Feature,donor):null);
        if(provider.Donor is { } methodDonor&&CopyDonor(provider.Feature,methodDonor)?.MethodContext is { } method)
        {
            foreach(var (alias,import) in method.Imports.OrderBy(row=>row.Key,StringComparer.Ordinal))
                text=LegacyDirectDataEdit.InsertStatement(text,$"import {import.Id} as {alias} {import.Signature.Format(false)};");
        }
        if(originalGraph is not null)
        {
            var original=new Parser(originalGraph.Observed.ImplementationSource,"<native-copy-imports>").ParseElement();
            foreach(var (alias,import) in original.Imports.OrderBy(row=>row.Key,StringComparer.Ordinal))
            {
                if(import.Scope is not null||alias!=FeatureBlueprint.ImportAlias(import.Id))throw new InvalidDataException("Unproved copied import");
                text=LegacyDirectDataEdit.InsertStatement(text,$"import {import.Id} as {alias} {import.Signature.Format(false)};");
            }
        }
        return text;
    }
    string ScopedFeatureSource(AdditionalProvider provider)=>FeatureSource(KeyForId(provider.Feature)!,provider.Signature,true);
    NativeProviderGraphCopy.Snapshot[] BuildProviderGraphs(AdditionalProvider provider)
    {
        if(provider.Donor is null)return [];
        var source=ProviderSource(provider);
        if(CopySet(provider.Feature,provider.Donor) is { } set)
        {
            var snapshots=set.Parts.Select(part=>part.Graph is { } graph?
                NativeProviderGraphCopy.Create(graph,source,VariantPath(provider.Name,part.Target,".graph.json"),key=>
                    VariantFile(provider.Name,part.Target,"-copy-"+JsonData.Digest(key)[..20]+".node.json"),true):
                MethodSnapshot(provider,part.Code!,part.Target,source,true)).ToArray();
            CheckPaths(provider,snapshots);return snapshots;
        }
        if(GraphDonor(provider.Feature,provider.Donor) is { } native)
        {
            var result=NativeProviderGraphCopy.Create(native,source,GraphPath(provider.Name),key=>
                FileName(provider.Name,"-copy-"+JsonData.Digest(key)[..20]+".node.json"));
            CheckPaths(provider,[result]);return [result];
        }
        var basis=CopyDonor(provider.Feature,provider.Donor)??throw new InvalidDataException("Exact copied source identity unavailable");
        return [MethodSnapshot(provider,basis,CopyBodyTarget(provider),source,false)];
    }
    void CheckPaths(AdditionalProvider provider,NativeProviderGraphCopy.Snapshot[] snapshots)
    {
        var paths=snapshots.SelectMany(graph=>graph.Records.Select(row=>row.Path).Append(graph.Path)).Append(ImplementationPath(provider.Name)).ToArray();
        if(paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length||paths.Any(originalPaths.Contains))
            throw new InvalidDataException("Independent copy paths collide with admitted source");
    }
    NativeProviderGraphCopy.Snapshot MethodSnapshot(AdditionalProvider provider,CapturedDonor basis,string target,string source,bool batch)
    {
        string graphPath=batch?VariantPath(provider.Name,target,".graph.json"):GraphPath(provider.Name);
        string recordPath=batch?VariantPath(provider.Name,target,".node.json"):NodePath(provider.Name);
        var graph=NativeWholeImplementationCopy.Create(ScopedFeatureSource(provider),source,
            Path.GetFileName(recordPath),basis.Donor,basis.Path,basis.Origin,batch?target:null,basis.MethodContext?.Contracts);
        var observed=new ObservedBlueprint(NodeTarget(provider.Name).ObjectId,"",ScopedFeatureSource(provider),source,
            LegacyRead.Encode(graph.Graph.ToJsonString(),false),new(StringComparer.Ordinal){[CreatedBlueprint.Node]=graph.Record(CreatedBlueprint.InitialSource(provider.Signature))})
            {ScopedProviderProof=true,ScopedBatchProof=batch,ScopedCopyDonor=provider.Donor,ScopedCopyOrigin=basis.Origin,BodyTarget=target,ScopedContextContracts=basis.MethodContext?.Contracts};
        observed.Verify();
        return NativeProviderGraphCopy.SingleMethod(observed,graphPath,recordPath);
    }
    internal NativeProviderGraphCopy.Snapshot[] ProviderGraphSnapshots(AdditionalProvider provider)=>copiedGraphs.GetValueOrDefault(provider.Name)??BuildProviderGraphs(provider);
    // A private body set can share canonical imports only when every
    // registered variant is a captured native Blueprint, not a converted
    // method body or a guessed target. Scope IDs and paths are disjoint
    // even though the exact registered implementation source is shared.
    internal static bool NativePrivateImportSet(NativeProviderGraphCopy.Snapshot[] snapshots)=>
        snapshots.Length is >=1 and <=4&&snapshots.All(row=>row.Observation is {ScopedProviderProof:true,ScopedCopySourceKind:"blueprint",ScopedContextContracts:null}&&
            row.Observation.Implementation==snapshots[0].Observation.Implementation&&row.Observation.ImplementationSource==snapshots[0].Observation.ImplementationSource)&&
        (snapshots.Length==1||snapshots.All(row=>row.Observation.ScopedBatchProof)&&snapshots.Any(row=>row.Observation.BodyTarget=="common"))&&
        snapshots.Select(row=>row.Observation.BodyTarget).Distinct(StringComparer.Ordinal).Count()==snapshots.Length&&
        snapshots.Select(row=>row.View.ObjectId).Distinct(StringComparer.Ordinal).Count()==snapshots.Length&&
        snapshots.Select(row=>row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()==snapshots.Length;
    RevisionChange[] ProviderChanges(RevisionCommit commit)=>PrivateSlotCopy.Target(commit.Changes[0].Target)?
        commit.Changes.Where(change=>PrivateSlotCopy.Target(change.Target)).ToArray():[commit.Changes[0]];
    internal NativeProviderGraphCopy.Snapshot[] CopiedProviderScopes(RevisionCommit commit)
    {
        return ProviderChanges(commit).SelectMany(change=>
        {
            if(ProviderMarker(change.Target) is not { } name||ProviderCopy(change.Target,change.Value) is not { } copy)return [];
            var provider=new AdditionalProvider(name,change.Target.ObjectId,scopedSignatures[change.Target.ObjectId],change.Target,copy.Donor,copy.Version);
            return BuildProviderGraphs(provider);
        }).ToArray();
    }
    public RevisionTarget[] ProviderGraphTargets(string name)=>additionalProviders.TryGetValue(name,out var provider)?
        ProviderGraphSnapshots(provider).SelectMany(snapshot=>snapshot.Targets).Concat((copiedBindings.GetValueOrDefault(name)??[]).OrderBy(target=>target.ObjectId,StringComparer.Ordinal).ThenBy(target=>target.FieldId,StringComparer.Ordinal))
            .Concat(ProviderScopeIds(name).SelectMany(id=>privateTopology?.FindScope(id)?.Insertion?.PrivateLifecycleTargets()??[])
                .OrderBy(target=>target.ObjectId,StringComparer.Ordinal).ThenBy(target=>target.FieldId,StringComparer.Ordinal)).Distinct().ToArray():[];
    internal bool ProviderStructureTarget(string name,RevisionTarget target)=>ProviderScopeIds(name).Contains(target.ObjectId)&&
        privateTopology?.Insertion(target)?.PrivateOwns(target)==true;
    internal bool VirtualProviderStructure(string name,RevisionTarget target)=>ProviderScopeIds(name).Contains(target.ObjectId)&&
        privateTopology?.Insertion(target)?.PrivateVirtual(target)==true;
    internal bool ValidProviderStructure(string name,RevisionTarget target,JsonElement value)=>ProviderStructureTarget(name,target)&&
        (privateTopology!.Valid(target,value)||privateTopology.Insertion(target)?.Valid(target,value)==true);
    public bool ProviderBinding(string name,RevisionTarget target)=>copiedBindings.TryGetValue(name,out var bindings)&&bindings.Contains(target);
    public bool ProviderNode(string name,RevisionTarget target)=>additionalProviders.TryGetValue(name,out var provider)&&
        ProviderGraphSnapshots(provider).Any(snapshot=>snapshot.Records.Any(record=>record.Target==target));
    string? CopyScopeName(string id)
    {
        var parts=id.Split("#blueprint-",StringSplitOptions.None);
        return parts is [var owner]?NameForImplementation(owner):
            parts is [var source,var target]&&target is "portable" or "windows" or "linux"?NameForImplementation(source):null;
    }
    internal bool PossibleCopyField(RevisionTarget target,JsonElement value)
    {
        if(CopyScopeName(target.ObjectId) is not { } name||!ManagedName(name)||!CanBlueprintName(name)||value.ValueKind!=JsonValueKind.String)return false;
        return target.FieldId==GraphField?value.GetString()!.Length<=65536:
            target.FieldId.StartsWith("node:",StringComparison.Ordinal)&&target.FieldId.Length<=256&&AuthoredSourceTarget.Valid(value.GetString()!);
    }
    public Element[] AdditionalProviderDeclarations(RevisionCommit commit)=>ProviderChanges(commit)
        .Where(change=>!PrivateSlotCopy.Target(change.Target)||change.Value.TryGetProperty("donor",out _))
        .Select(change=>ProviderMarker(change.Target) is { } name&&additionalProviders.TryGetValue(name,out var provider)?
            new Parser(ProviderSource(provider),"<confirmed-additional-provider>").ParseElement():null).OfType<Element>().ToArray();
    public IEnumerable<AuthoredSourceTarget> ProviderAuthored(AdditionalProvider provider)
    {
        if(provider.Donor is null){yield return new(BodyTarget(provider.Name),BodyPath(provider.Name),null,"");yield break;}
        foreach(var snapshot in ProviderGraphSnapshots(provider))
            foreach(var record in snapshot.Records)yield return new(record.Target,record.Path,record.Key,"");
    }
    public void MaterializeAdditionalProviders(string root,string manifest,AdditionalProvider[] providers,IReadOnlyDictionary<RevisionTarget,string> texts,Dictionary<string,byte[]> files)
    {
        foreach(var provider in providers)
        {
            string id=BodyTarget(provider.Name).ObjectId;
            string text=ProviderSource(provider);
            var parsed=new Parser(text,"<additional-provider>").ParseElement();
            if(parsed.Id!=id||parsed.Function!=provider.Feature||!provider.Signature.Matches(parsed.Signature)||
                (provider.Donor is null?parsed.Bodies.Count!=1||parsed.Bodies.GetValueOrDefault("common")?.Path!=FileName(provider.Name,".csbody"):
                    parsed.Bodies.Count!=ProviderGraphSnapshots(provider).Length||ProviderGraphSnapshots(provider).Any(snapshot=>
                        parsed.Bodies.GetValueOrDefault(snapshot.Observation.BodyTarget) is not {SourceKind:"blueprint"} body||body.Path!=Path.GetFileName(snapshot.Path))))
                throw new InvalidDataException("Additional provider reconstruction differs");
            Write(ImplementationPath(provider.Name),LegacyRead.Encode(text,false));
            if(provider.Donor is null)Write(BodyPath(provider.Name),LegacyRead.Encode(texts[BodyTarget(provider.Name)],false));
            else
            {
                foreach(var snapshot in ProviderGraphSnapshots(provider))
                {
                    Write(snapshot.Path,snapshot.Observation.GraphBytes);
                    foreach(var row in snapshot.Records)Write(row.Path,row.Write(texts[row.Target]));
                }
            }
            string ownerManifest=ManagedDeclarationNames.ManifestFor(manifest,files,PackPaths.Namespace(id));
            byte[] prior=files[ownerManifest];string updated=LegacyDirectDataEdit.InsertStatement(LegacyRead.Decode(prior),$"element {ManagedDeclarationNames.Local(provider.Name)}_Body implementation {JsonSerializer.Serialize(FileName(provider.Name,"-body.celem"))};");
            byte[] bytes=LegacyRead.Encode(updated,LegacyRead.HasBom(prior));File.WriteAllBytes(ownerManifest,bytes);files[ownerManifest]=bytes;
        }
        void Write(string relative,byte[] bytes)
        {
            string path=Path.GetFullPath(Path.Combine(root,relative));
            if(files.ContainsKey(path))throw new InvalidDataException("Additional provider source collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
        }
    }
    public bool CanName(string? name)
    {
        if(ManagedName(name))return SupportsBlueprint&&managed?.AvailableFunction(name!,FileName)==true;
        if(name is null||!Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)||
            names.Contains(name)||names.Contains(name+"_Body")||aliases.Contains(name))return false;
        // The three file suffixes and restricted names cannot collide
        // with another creation's paths. Original paths stay reserved.
        foreach(string suffix in new[]{".celem","-body.celem",".csbody"})
        {
            if(paths.Contains(FileName(name,suffix)))return false;
        }
        return true;
    }
    public string? MarkerName(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field)return null;
        if(field.StartsWith(Prefix,StringComparison.Ordinal)&&!ManagedName(field[Prefix.Length..])&&CanName(field[Prefix.Length..]))
            return field[Prefix.Length..];
        if(IsScopedMarker(target)&&CanName(field[ScopedPrefix.Length..]))return field[ScopedPrefix.Length..];
        if(IsUnboundMarker(target)&&CanName(field[UnboundPrefix.Length..]))return field[UnboundPrefix.Length..];
        if(BlueprintMarker(target)&&CanBlueprintName(field[BlueprintPrefix.Length..]))
            return field[BlueprintPrefix.Length..];
        return null;
    }
    public string? ImportName(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId?.StartsWith(ImportPrefix,StringComparison.Ordinal)==true&&
        !ManagedName(target.FieldId[ImportPrefix.Length..])&&CanName(target.FieldId[ImportPrefix.Length..])?target.FieldId[ImportPrefix.Length..]:null;
    string? NewContract(RevisionTarget target)=>target.FieldId==Contract&&KeyForId(target.ObjectId) is { } name&&CanName(name)?name:null;
    string? NewImplementation(RevisionTarget target,string field,bool blueprint)=>
        target.FieldId==field&&target.ObjectId.EndsWith("_Body",StringComparison.Ordinal)&&
        KeyForId(target.ObjectId[..^5]) is { } name&&(blueprint?CanBlueprintName(name):CanName(name))?name:null;
    string? NewBody(RevisionTarget target)=>NewImplementation(target,"body:common",false);
    string? NewNode(RevisionTarget target)=>NewImplementation(target,"node:"+CreatedBlueprint.Node,true);
    string? NewGraph(RevisionTarget target)=>NewImplementation(target,GraphField,true);
    static bool Shape(JsonElement value,params string[] keys)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(item=>item.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal));
    static bool Primitive(string? type)=>type is "int" or "bool" or "string";
    Func<string,bool>? nominalAllowed;
    ContractAuthoring? moduleContracts;
    public void AttachNominalTypes(ContractAuthoring contracts)
    {
        moduleContracts=contracts;
        nominalAllowed=contracts.FunctionType;
        foreach(var pack in packCalls.Values)
            if(!referenceCalls.ContainsKey(pack.Id)&&!virtualTables.ContainsKey(pack.Id)&&linkedPackSites.ContainsKey(pack.Id))
                contracts.AdmitProvider(pack);
    }
    // A receiver transform consumes one flat snapshot and produces the same
    // type. No out/ref parameters, object handles or implicit conversions.
    static bool ArrayReturn(FunctionSignature signature)=>ValueArrayContract.Supports(signature.Return)&&
        signature.Args.Count(p=>p.Type==signature.Return)==1&&
        signature.Args.All(p=>p.Mode==null&&(Primitive(p.Type)||p.Type==signature.Return));
    bool Allowed(string? type,bool blueprint)=>Primitive(type)||(!blueprint&&type is not null&&nominalAllowed?.Invoke(type)==true);
    Definition? Read(string id,JsonElement value,bool blueprint=false,bool sequence=false)
    {
        if(!blueprint&&Shape(value,"moduleCall"))return ReadModuleCall(value);
        if(!blueprint&&Shape(value,"reference"))return ReadReference(value.GetProperty("reference"));
        if(blueprint&&Shape(value,"calls","type"))return Compose(value);
        if(blueprint&&!SupportsBlueprint)return null;
        if(!Shape(value,"parameters","returns","source")||value.GetProperty("source").ValueKind!=JsonValueKind.String||
            value.GetProperty("returns").ValueKind!=JsonValueKind.String||value.GetProperty("parameters").ValueKind!=JsonValueKind.Array||
            value.GetProperty("parameters").GetArrayLength()>4)return null;
        string source=value.GetProperty("source").GetString()!,returns=value.GetProperty("returns").GetString()!;
        if(!AuthoredSourceTarget.Valid(source)||!(returns=="void"||Allowed(returns,blueprint)||!blueprint&&ValueArrayContract.Supports(returns)))return null;
        var args=new List<Parameter>();
        foreach(var arg in value.GetProperty("parameters").EnumerateArray())
        {
            if(!(Shape(arg,"name","type")||Shape(arg,"name","type","mode"))||arg.GetProperty("name").ValueKind!=JsonValueKind.String||
                arg.GetProperty("type").ValueKind!=JsonValueKind.String)return null;
            string name=arg.GetProperty("name").GetString()!,type=arg.GetProperty("type").GetString()!;
            if(!(Allowed(type,blueprint)||!blueprint&&ValueArrayContract.Supports(type)||sequence&&InformationReferences.IsType(type))||!Regex.IsMatch(name,@"\A[a-z][A-Za-z0-9_]{0,31}\z",RegexOptions.CultureInvariant)||
                args.Any(item=>item.Name==name))return null;
            string? mode=null;
            if(arg.TryGetProperty("mode",out var role))
            {
                if(!Primitive(type)||role.ValueKind!=JsonValueKind.String||role.GetString() is not ("ref" or "out"))return null;
                mode=role.GetString();
            }
            args.Add(new(type,name,mode));
        }
        // The native parser is authoritative for parameter identifiers,
        // reserved names and the contract grammar. No C# body is compiled.
        var signature=new FunctionSignature(args,returns);
        if(ValueArrayContract.Supports(returns)){
            if(!ArrayReturn(signature)||!sequence&&!ExpressionBody(signature,source))return null;
        }else if(!sequence&&args.Any(a=>ValueArrayContract.Supports(a.Type))&&
           (!args.Any(a=>a.IsOut)||!ExpressionBody(signature,source)))return null;
        try
        {
            var parsed=new Parser($"function {id} {signature.Format()} {{ }}","<function-creation>").ParseElement();
            if(parsed.Signature?.Format()!=signature.Format())return null;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException){return null;}
        return new(signature,blueprint&&source.Length==0?CreatedBlueprint.InitialSource(signature):source,blueprint);
    }
    string ImportText(string name,FunctionSignature signature)=>$"import {Qualified(name)} as {name} {signature.Format(false)};";
    public RevisionTarget[] Affected(RevisionTarget target)
    {
        if(IsContractEdit(target))return [new(target.ObjectId,Contract),BodyTarget(target.ObjectId[(projectNamespace.Length+2)..])];
        if(NewBody(target) is { } body&&!ManagedName(body)&&unbound.Contains(Qualified(body)))return [new(Qualified(body),ContractEdit)];
        if(MarkerName(target) is not { } name)return [];
        return BlueprintMarker(target)?(Isolated(target)?[ContractTarget(name),GraphTarget(name),NodeTarget(name)]:[ContractTarget(name),GraphTarget(name),NodeTarget(name),ImportTarget(name)]):
            (IsUnboundMarker(target)||IsScopedMarker(target))?[ContractTarget(name),BodyTarget(name)]:[ContractTarget(name),BodyTarget(name),ImportTarget(name)];
    }
    public bool Overlaps(RevisionTarget left,RevisionTarget right)=>MarkerName(left) is { } name&&MarkerName(right)==name;
    bool Unclaimed(string name,Func<RevisionTarget,bool> contains)=>!contains(Marker(name))&&!contains(Marker(name,true))&&!contains(UnboundMarker(name))&&!contains(ScopedMarker(name))&&
        !contains(ContractTarget(name))&&!contains(BodyTarget(name))&&!contains(GraphTarget(name))&&
        !contains(NodeTarget(name))&&!contains(ImportTarget(name));
    public bool Available(RevisionTarget target,RevisionJournal journal)=>MarkerName(target) is not { } name||Unclaimed(name,journal.Contains);
    string FeatureSource(string name,FunctionSignature signature,bool scoped=false,Composition? chain=null)=>scoped?
        $"function {Qualified(name)} {signature.Format()} {{ }}\n":
        $"function {Qualified(name)} {signature.Format()} {{ {FrameClause(chain)}provide {Qualified(name)} with {Qualified(name+"_Body")}; }}\n";
    string ImplementationSource(string name,Definition definition)=>
        $"implementation {Qualified(name+"_Body")} for {Qualified(name)} {definition.Signature.Format()} {{ "+
        (definition.Bound is {} call?ModuleImports(call,definition.Signature):"")+
        (definition.Reference?.Slots is {} slots?RunImports(slots):"")+
        (definition.Reference?.Operation=="supply"?"import Confectory.ObjectModel::Create as Create (string, string[], object[]) -> object; ":"")+
        (definition.Reference?.Port is {} port?ReadImports(port,definition.Signature.Args.Any(a=>a.Name==CallTarget&&InformationReferences.IsType(a.Type))):"")+
        (definition.Chain?.Imports??"")+(definition.Blueprint?$"blueprint common {JsonSerializer.Serialize(FileName(name,".graph.json"))}; }}\n":
            $"body common {JsonSerializer.Serialize(FileName(name,".csbody"))}; }}\n");
    CreatedBlueprint Blueprint(string name,Definition definition)=>CreatedBlueprint.Create(FeatureSource(name,definition.Signature,chain:definition.Chain),
        ImplementationSource(name,definition),FileName(name,".node.json"),chain:definition.Chain);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(MarkerName(target) is not { } name||!Unclaimed(name,contains)||
            Read(Qualified(name),value,BlueprintMarker(target)) is not { } definition)return null;
        var contract=new RevisionChange(ContractTarget(name),0,JsonSerializer.SerializeToElement(definition.Signature.Format()));
        var source=new RevisionChange(SourceTarget(name,definition.Blueprint),0,JsonSerializer.SerializeToElement(definition.Text));
        var import=new RevisionChange(ImportTarget(name),0,JsonSerializer.SerializeToElement(ImportText(name,definition.Signature)));
        if(definition.Bound!=null&&(target!=Marker(name)||ManagedName(name)))return null;
        if(definition.Reference!=null)return IsUnboundMarker(target)?[new(target,0,value),contract,source]:null;
        if(IsUnboundMarker(target)||IsScopedMarker(target))return (IsUnboundMarker(target)?CopySignature(definition.Signature):PrimitiveSignature(definition.Signature))?[new(target,0,value),contract,source]:null;
        if(!definition.Blueprint)return [new(target,0,value),contract,source,import];
        try
        {
            if(Isolated(target)&&!PrimitiveSignature(definition.Signature))return null;
            var graph=Blueprint(name,definition);
            var graphChange=new RevisionChange(GraphTarget(name),0,JsonSerializer.SerializeToElement(graph.Graph.ToJsonString()));
            return Isolated(target)?[new(target,0,value),contract,graphChange,source]:[new(target,0,value),contract,graphChange,source,import];
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException or InvalidDataException){return null;}
    }
    public static bool CopySignature(FunctionSignature signature)=>signature.Args.All(arg=>(arg.Mode is null or "ref" or "out")&&Primitive(arg.Type))&&(Primitive(signature.Return)||signature.Return=="void");
    static bool PrimitiveSignature(FunctionSignature signature)=>signature.Args.All(arg=>arg.Mode is null&&Primitive(arg.Type))&&(Primitive(signature.Return)||signature.Return=="void");
    public bool IsUnbound(string id)=>unbound.Contains(id);
    // A newly declared detached ordinary implementation has no captured
    // proprietary import or external ABI to rewrite. The normal closed
    // contract proof remains authoritative when its call sites evolve.
    public bool EvolvableCall(string id)=>evolvable.Contains(id);
    public bool IsScopedProvider(string id)=>scopedProviders.Contains(id);
    // Additional implementations and private copies still require a writable managed pack.
    public bool CanAddProvider(string id)=>IsScopedProvider(id)&&ManagedOwners().Contains(PackPaths.Namespace(id));
    public bool IsReorder(RevisionTarget target)=>target.FieldId==ContractReorder&&evolvable.Contains(target.ObjectId)&&linked.Contains(target.ObjectId)&&!specialized.Contains(target.ObjectId)&&moduleContracts?.UsesStandalone(target.ObjectId)!=true;
    public bool IsContractEdit(RevisionTarget target)=>target.FieldId==ContractEdit&&RootFunction(target.ObjectId)&&unbound.Contains(target.ObjectId)&&!references.ContainsKey(target.ObjectId);
    public bool CanEvolve(RevisionTarget target)=>IsContractEdit(target)&&!linked.Contains(target.ObjectId)&&moduleContracts?.UsesStandalone(target.ObjectId)!=true;
    public void ObserveApplied(RevisionCommit commit)
    {
        if(IsRewire(commit.Changes[0].Target)){
            foreach(var pair in FlowPairs(commit.Changes))ObserveRewire(pair.Command,commit.Changes.Length>2?commit.Revision:0);
            return;
        }
        ObservePanel(commit);
        if(PublishedGraphs(commit.Changes))
            foreach(var pair in FlowPairs(commit.Changes[4..]))ObserveRewire(pair.Command,commit.Changes.Length>6?commit.Revision:0);
        RememberConsumer(commit.Changes[0]);
        if(MarkerName(commit.Changes[0].Target) is {} linked&&Shape(commit.Changes[0].Value,"moduleCall"))
            boundSlots.Add(Qualified(linked),ReadModuleCall(commit.Changes[0].Value)!.Bound!);
        var first=commit.Changes[0];
        if(MarkerName(first.Target) is { } name&&Isolated(first.Target))
        {
            string id=Qualified(name);
            unbound.Add(id);
            if(IsUnboundMarker(first.Target))
            {
                if(Shape(first.Value,"reference"))
                {
                    var confirmed=Read(id,first.Value)!;
                    references.Add(id,confirmed);
                    if(confirmed.Reference is {Operation:"supply",Slots:not null} link)
                        referenceTypes!.MarkNominalConsumer(link.Schema);
                }
                else evolvable.Add(id);
            }
            if(IsScopedMarker(first.Target))
            {
                scopedProviders.Add(id);
                scopedSignatures.Add(id,Read(id,first.Value)!.Signature);
            }
        }
        foreach(var change in commit.Changes)
            if((change.Target.FieldId is "body:windows" or "body:linux" or "blueprint:windows" or "blueprint:linux")&&
                change.Target.ObjectId.EndsWith("_Body",StringComparison.Ordinal)&&evolvable.Contains(change.Target.ObjectId[..^5]))
                specialized.Add(change.Target.ObjectId[..^5]);
        foreach(var change in ProviderChanges(commit))
        {
            if(ProviderMarker(change.Target) is not { } provider||additionalProviders.ContainsKey(provider))continue;
            var marker=change.Target;
            var copy=ProviderCopy(marker,change.Value);
            var row=new AdditionalProvider(provider,marker.ObjectId,scopedSignatures[marker.ObjectId],marker,copy?.Donor,copy?.Version??0);
            additionalProviders.Add(provider,row);
            if(row.Donor is not null)
            {
                var graphs=BuildProviderGraphs(row);copiedGraphs.Add(provider,graphs);
                copiedBindings.Add(provider,graphs.SelectMany(graph=>BlueprintInsertion.PrivateBindings(graph.Observation).Select(binding=>binding.Target)).ToHashSet());
            }
        }
    }
    public void MarkCalled(string id){if(unbound.Contains(id)&&linked.Add(id)&&evolvable.Contains(id))lockTransitions.Add(id);}
    public string[] DrainLocks(){var result=lockTransitions.ToArray();lockTransitions.Clear();return result;}
    FunctionSignature? EditSignature(RevisionTarget target,JsonElement value,bool reorder=false)
    {
        if(!(reorder?IsReorder(target):CanEvolve(target))||value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=16384} text)return null;
        try
        {
            using var doc=JsonDocument.Parse(text);var root=doc.RootElement;
            if(!Shape(root,"parameters","returns")&&!(reorder&&
                (Shape(root,"parameters","returns","bindings")&&root.GetProperty("bindings").ValueKind==JsonValueKind.Array||
                 Shape(root,"parameters","returns","body","outputs")&&root.GetProperty("body").ValueKind==JsonValueKind.String&&root.GetProperty("outputs").ValueKind==JsonValueKind.Array||
                 (Shape(root,"parameters","returns","wrappers")||Shape(root,"parameters","returns","bindings","wrappers")&&root.GetProperty("bindings").ValueKind==JsonValueKind.Array||
                  Shape(root,"parameters","returns","restore","wrappers")&&root.GetProperty("restore").ValueKind==JsonValueKind.True)&&root.GetProperty("wrappers").ValueKind==JsonValueKind.Array||
                 Shape(root,"parameters","returns","restore")&&root.GetProperty("restore").ValueKind==JsonValueKind.True)))return null;
            var definition=Read(target.ObjectId,JsonSerializer.SerializeToElement(new{parameters=root.GetProperty("parameters"),returns=root.GetProperty("returns"),source="return;"}));
            return definition is not null&&CopySignature(definition.Signature)?definition.Signature:null;
        }
        catch(JsonException){return null;}
    }
    public bool ValidEdit(RevisionTarget target,JsonElement value)=>IsContractEdit(target)?EditSignature(target,value) is not null:
        target.FieldId==Contract&&RootFunction(target.ObjectId)&&unbound.Contains(target.ObjectId)&&!linked.Contains(target.ObjectId)&&value.ValueKind==JsonValueKind.String&&
        ParseSignature(target.ObjectId,value.GetString()!) is { } signature&&CopySignature(signature);
    public bool IsEditValue(RevisionTarget target)=>IsContractEdit(target)||target.FieldId==Contract&&unbound.Contains(target.ObjectId);
    public static FunctionSignature? ParseSignature(string id,string text)
    {
        try
        {
            var parsed=new Parser($"function {id} {text} {{ }}","<confirmed-signature>").ParseElement();
            return parsed.Signature is { } signature&&signature.Format()==text?signature:null;
        }
        catch(Exception error) when(error is BuildError or ArgumentException or InvalidOperationException){return null;}
    }
    public RevisionChange[]? PlanEdit(RevisionTarget target,JsonElement value,Func<RevisionTarget,RevisionValue?> get)
    {
        if(EditSignature(target,value) is not { } signature||get(new(target.ObjectId,Contract)) is not { } old||old.Value.GetString()==signature.Format())return null;
        return [new(target,get(target)?.Version??0,value),new(new(target.ObjectId,Contract),old.Version,JsonSerializer.SerializeToElement(signature.Format()))];
    }
    // Reorder or exactly one positional rename. A rename preserves the
    // parameter's identity, type and mode; it cannot be combined with a permutation.
    internal static bool MigrationShape(FunctionSignature old,FunctionSignature next,out (string Old,string New)? rename)
    {
        rename=null;
        if(ReturnMigration(old,next))return true;
        if(next.Return!=old.Return||next.Format()==old.Format())return false;
        if(ModeMigration(old,next))return true;
        // Out bindings and ref storage are not ordinary positional values.
        // The only mode-bearing contract evolution admitted here is one
        // exact value/ref transition with all other contracts unchanged.
        if(old.Args.Any(arg=>arg.Mode is not null)||next.Args.Any(arg=>arg.Mode is not null))return false;
        if(StructuralMigration(old,next))return true;
        if(next.Args.Count!=old.Args.Count)return false;
        if(next.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal).SequenceEqual(old.Args.OrderBy(arg=>arg.Name,StringComparer.Ordinal)))return true;
        if(!old.Args.Zip(next.Args).All(pair=>pair.First.Type==pair.Second.Type&&pair.First.Mode==pair.Second.Mode))return false;
        var names=old.Args.Zip(next.Args).Where(pair=>pair.First.Name!=pair.Second.Name).ToArray();
        if(names.Length!=1||old.Args.Any(arg=>arg.Name==names[0].Second.Name))return false;
        rename=(names[0].First.Name,names[0].Second.Name);
        return true;
    }
    // A return replacement keeps every existing parameter identity,
    // type, order and role; an unchanged explicitly chosen out is the only
    // admissible continuation of consumers of the previous return.
    internal static bool ReturnMigration(FunctionSignature old,FunctionSignature next)=>
        old.Return!=next.Return&&Primitive(old.Return)&&Primitive(next.Return)&&
        old.Args.SequenceEqual(next.Args)&&old.Args.All(arg=>arg.Mode is null or "out")&&
        old.Args.Any(arg=>arg.IsOut&&(arg.Type==old.Return||arg.Type==next.Return))&&CopySignature(old)&&CopySignature(next);
    // Exactly one addition, removal or type replacement; unchanged
    // parameters keep their order, identity and exact types.
    internal static bool ModeMigration(FunctionSignature old,FunctionSignature next)
    {
        if(next.Return!=old.Return||old.Args.Count!=next.Args.Count||!CopySignature(old)||!CopySignature(next))return false;
        var changed=old.Args.Zip(next.Args).Where(pair=>pair.First!=pair.Second).ToArray();
        return changed is [var pair]&&pair.First.Name==pair.Second.Name&&pair.First.Type==pair.Second.Type&&
            (pair.First.Mode is null&&pair.Second.Mode=="ref"||pair.First.Mode=="ref"&&pair.Second.Mode is null);
    }
    internal static bool StructuralMigration(FunctionSignature old,FunctionSignature next)
    {
        if(ModeMigration(old,next))return true;
        if(next.Return!=old.Return||old.Args.Any(arg=>arg.Mode is not null)||next.Args.Any(arg=>arg.Mode is not null))return false;
        var removed=old.Args.Except(next.Args).ToArray();var added=next.Args.Except(old.Args).ToArray();
        return (removed.Length==0&&added.Length==1||removed.Length==1&&added.Length==0||
                removed.Length==1&&added.Length==1&&removed[0].Name==added[0].Name&&removed[0].Type!=added[0].Type)&&
            old.Args.Except(removed).SequenceEqual(next.Args.Except(added));
    }
    public FunctionSignature? Reordered(RevisionTarget target,JsonElement value,string oldText)
    {
        if(EditSignature(target,value,reorder:true) is not { } next||ParseSignature(target.ObjectId,oldText) is not { } old||
            !MigrationShape(old,next,out _))return null;
        return next;
    }
    public string ReorderSource(string id,FunctionSignature signature)=>FeatureSource(KeyForId(id)??throw new InvalidDataException("Unknown function owner"),signature);
    public RevisionTarget BodyOf(string id)=>BodyTarget(KeyForId(id)??throw new InvalidDataException("Unknown function owner"));
    internal static object[] ParameterDocument(FunctionSignature signature)=>signature.Args.Select(arg=>arg.Mode is null?
        (object)new{name=arg.Name,type=arg.Type}:new{name=arg.Name,type=arg.Type,mode=arg.Mode}).ToArray();
    public RevisionValue ReorderValue(RevisionTarget target,RevisionJournal journal)
    {
        if(journal.Contains(target))return journal.Get(target);
        var signature=ParseSignature(target.ObjectId,journal.Get(new(target.ObjectId,Contract)).Value.GetString()!)!;
        return new(0,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{parameters=ParameterDocument(signature),returns=signature.Return})));
    }
    public RevisionValue EditValue(RevisionTarget target,RevisionJournal journal)
    {
        if(journal.Contains(target)&&!linked.Contains(target.ObjectId))return journal.Get(target);
        var signature=ParseSignature(target.ObjectId,journal.Get(new(target.ObjectId,Contract)).Value.GetString()!)!;
        return new(journal.Contains(target)?journal.Get(target).Version:0,JsonSerializer.SerializeToElement(JsonSerializer.Serialize(new{parameters=ParameterDocument(signature),returns=signature.Return})));
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        IsRewire(target)&&ChainField(target,value)||IsMembership(target)||IsButtonMarker(target)||IsScreenMarker(target)||IsStateMarker(target)||WidgetSlot(target)||PossibleCopyField(target,value)||(ProviderMarker(target) is not null?(ProviderText(target,value) is not null||ProviderCopy(target,value) is not null):IsContractEdit(target)?ValidEdit(target,value):MarkerName(target) is { } name?Read(Qualified(name),value,BlueprintMarker(target)) is not null:
        NewBody(target) is not null||NewNode(target) is not null?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!):
        (NewContract(target) is not null||ImportName(target) is not null||NewGraph(target) is not null)&&value.ValueKind==JsonValueKind.String);
    public bool ValidBody(RevisionTarget target,JsonElement value)=>WidgetValue(target,value)||(NewBody(target) is not null||NewNode(target) is not null)&&
        value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(PublishedGraphs(commit.Changes))return Adoption(commit,state);
        if(commit.Changes.Any(c=>c.Target.FieldId==Rewire))return ExactRewire(commit,state);
        if(commit.Changes.Any(change=>ProviderMarker(change.Target) is not null))
        {
            var first=commit.Changes[0];
            return PlanProvider(first.Target,first.Value,key=>state.GetValueOrDefault(key)) is { } exact&&exact.Length==commit.Changes.Length&&
                exact.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        if(IsContractEdit(commit.Changes[0].Target))
        {
            var first=commit.Changes[0];
            return PlanEdit(first.Target,first.Value,key=>state.GetValueOrDefault(key)) is { } exact&&exact.Length==commit.Changes.Length&&
                exact.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        var markers=commit.Changes.Where(change=>MarkerName(change.Target) is not null).ToArray();
        if(markers.Length!=0)
        {
            if(commit.WorkerOrigin is not null||InitialTemplate(commit))return ReviewedSlot(commit,state)||ValidGameCreation(commit,state);
            // Only the owner can create a straight-line composition directly.
            // Replay derives the same five changes as an approved proposal.
            if(markers.Any(m=>Shape(m.Value,"calls","type")))
                return commit.Author=="owner"&&markers is [var command]&&BlueprintMarker(command.Target)&&
                    command.Value.TryGetProperty("calls",out var calls)&&LinearCalls(calls)&&
                    WidgetFunctionPlan(command.Target,command.Value,state.ContainsKey) is {Length:5} linear&&
                    commit.Changes.Length==linear.Length&&linear.Zip(commit.Changes).All(pair=>
                        pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&
                        JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
            if(markers is not [var marker]||Plan(marker.Target,marker.Value,state.ContainsKey) is not { } expected)return false;
            return expected.Length==commit.Changes.Length&&expected.Zip(commit.Changes).All(pair=>
                pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
        }
        if(privateTopology?.TargetGraphs.Marker(commit.Changes[0].Target)==true)
            return privateTopology.ExactTargetGraphReceipt(commit,state) is not null;
        return commit.Changes.All(change=>
            NewContract(change.Target) is null&&ImportName(change.Target) is null&&NewGraph(change.Target) is null&&change.Target.FieldId!=ContractEdit&&
            ValidSourceChange(change,state));
    }
    bool ValidSourceChange(RevisionChange change,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        string? body=NewBody(change.Target),node=NewNode(change.Target);
        if(CopyScopeName(change.Target.ObjectId) is { } candidate&&additionalProviders.TryGetValue(candidate,out var privateProvider)&&privateProvider.Donor is not null)
            return state.ContainsKey(privateProvider.Marker)&&(ValidProviderStructure(candidate,change.Target,change.Value)||ProviderBinding(candidate,change.Target)&&change.Value.ValueKind==JsonValueKind.Object||
                ProviderNode(candidate,change.Target)&&state.ContainsKey(change.Target)&&change.Value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(change.Value.GetString()!));
        if(body is null&&node is null)
        {
            // Newly claimed graph leaves can only arrive through an exact
            // copy receipt or an established ordinary graph's own validator.
            if(PossibleCopyField(change.Target,change.Value)&&!state.ContainsKey(change.Target)&&!state.ContainsKey(new(change.Target.ObjectId,GraphField)))return false;
            return true;
        }
        string name=body??node!;
        if(references.ContainsKey(Qualified(name))||boundSlots.ContainsKey(Qualified(name)))return false;
        if(additionalProviders.TryGetValue(name,out var provider))return (provider.Donor is null?body is not null:node is not null&&state.ContainsKey(GraphTarget(name)))&&ValidBody(change.Target,change.Value)&&state.ContainsKey(change.Target)&&state.ContainsKey(provider.Marker);
        return ValidBody(change.Target,change.Value)&&state.ContainsKey(change.Target)&&
            (state.ContainsKey(Marker(name,node is not null))&&(node is not null&&ManagedName(name)||state.ContainsKey(ImportTarget(name)))||node is null&&(state.ContainsKey(UnboundMarker(name))||state.ContainsKey(ScopedMarker(name))))&&state.ContainsKey(ContractTarget(name))&&
            (node is null||state.ContainsKey(GraphTarget(name)));
    }
    public IEnumerable<NewFunction> Created(RevisionJournal journal)=>journal.Targets(Anchor).Where(target=>MarkerName(target) is not null)
        .OrderBy(target=>MarkerName(target),StringComparer.Ordinal).Select(target=>
        {
            string name=MarkerName(target)!;bool blueprint=BlueprintMarker(target);
            var definition=Read(Qualified(name),journal.Get(target).Value,blueprint)!;
            if(definition.Chain!=null)definition=Replacement(Qualified(name),composed[Qualified(name)])??throw new InvalidDataException("Composition contract changed");
            bool isolated=Isolated(target);
            if(isolated)definition=definition with{Signature=ParseSignature(Qualified(name),journal.Get(ContractTarget(name)).Value.GetString()!)!};
            return new NewFunction(name,definition,journal.Get(SourceTarget(name,blueprint)).Value.GetString()!,isolated,IsScopedMarker(target));
        });
    public bool IsBlueprint(string name,RevisionJournal journal)=>journal.Contains(Marker(name,true));
    public TargetProjectObject ContractView(string name,RevisionJournal journal)=>new(Qualified(name),
        [new(Contract,"string",false,journal.Get(ContractTarget(name)).Value),..evolvable.Contains(Qualified(name))?
            ManagedName(name)?new[]{new TargetProjectField(ContractReorder,ContractReorderType,true,ReorderValue(new(Qualified(name),ContractReorder),journal).Value)}:
            new[]{new TargetProjectField(ContractEdit,ContractEditType,true,EditValue(new(Qualified(name),ContractEdit),journal).Value),new TargetProjectField(ContractReorder,ContractReorderType,true,ReorderValue(new(Qualified(name),ContractReorder),journal).Value)}:[]]);
    public TargetProjectObject BodyView(string name,RevisionJournal journal)=>new(Qualified(name+"_Body"),
        IsBlueprint(name,journal)?[new(GraphField,AuthoredSourceTarget.Type,false,journal.Get(GraphTarget(name)).Value),
            new(NodeTarget(name).FieldId,AuthoredSourceTarget.Type,true,journal.Get(NodeTarget(name)).Value)]:
        [new("body:common",AuthoredSourceTarget.Type,!references.ContainsKey(Qualified(name))&&!boundSlots.ContainsKey(Qualified(name)),journal.Get(BodyTarget(name)).Value)]);
    public TargetProjectField ImportView(string name,RevisionJournal journal)=>new(ImportTarget(name).FieldId,"string",false,journal.Get(ImportTarget(name)).Value);

    internal (string Id,string Source)? ConfirmedCallContract(RevisionCommit commit)
    {
        if(IsContractEdit(commit.Changes[0].Target)||IsReorder(commit.Changes[0].Target))
        {
            var first=commit.Changes[0];var updated=commit.Changes.Single(change=>change.Target==new RevisionTarget(first.Target.ObjectId,Contract));
            string changedName=KeyForId(first.Target.ObjectId)??throw new InvalidDataException("Unknown migrated function owner");
            return (first.Target.ObjectId,FeatureSource(changedName,ParseSignature(first.Target.ObjectId,updated.Value.GetString()!)!));
        }
        var marker=commit.Changes.FirstOrDefault(change=>MarkerName(change.Target) is not null);
        if(marker is null||IsScopedMarker(marker.Target))return null;
        string name=MarkerName(marker.Target)!;
        var definition=Read(Qualified(name),marker.Value,BlueprintMarker(marker.Target))!;
        return (Qualified(name),FeatureSource(name,definition.Signature,chain:definition.Chain));
    }

    internal Element? StandaloneImplementation(RevisionCommit commit,Element feature)
    {
        var t=commit.Changes[0].Target;
        // Reconstruct declaration metadata, not a copy of a node graph or body.
        // Receiver-bound calls and reference tools never become ambient donors.
        if(widgetFunctions.TryGetValue(feature.Id,out var call)&&!boundSlots.ContainsKey(feature.Id)&&
           !references.ContainsKey(feature.Id)&&commit.Changes.FirstOrDefault(c=>MarkerName(c.Target)==call.Name) is {} marker&&
           Read(feature.Id,marker.Value,BlueprintMarker(marker.Target)) is {Bound:null,Reference:null} def)
            return new Parser(ImplementationSource(call.Name,def),"<public-provider>").ParseElement();
        if(KeyForId(feature.Id) is not {} name||
           !(IsUnboundMarker(t)&&!Shape(commit.Changes[0].Value,"reference")||IsContractEdit(t)||IsReorder(t)))return null;
        return new Parser(ImplementationSource(name,new(feature.Signature!,"")),"<public-provider>").ParseElement();
    }

    internal (Element Feature,Element Implementation)? ConfirmedScopedProvider(RevisionCommit commit)
    {
        var marker=commit.Changes.FirstOrDefault(change=>IsScopedMarker(change.Target)&&MarkerName(change.Target) is not null);
        if(marker is null)return null;
        string name=MarkerName(marker.Target)!;
        var definition=Read(Qualified(name),marker.Value)??throw new InvalidDataException("Invalid native scoped function");
        return (new Parser(FeatureSource(name,definition.Signature,true),"<confirmed-function>").ParseElement(),
            new Parser(ImplementationSource(name,definition),"<confirmed-provider>").ParseElement());
    }

    internal (ObservedBlueprint Observation,string Path,RevisionTarget ViewTarget)? BlueprintScope(RevisionCommit commit)
    {
        var marker=commit.Changes.FirstOrDefault(change=>BlueprintMarker(change.Target)&&MarkerName(change.Target) is not null);
        if(marker is null)return null;
        string name=MarkerName(marker.Target)!;
        var definition=Read(Qualified(name),marker.Value,true)??throw new InvalidDataException("Invalid Blueprint creation");
        var graph=Blueprint(name,definition);
        // Proof uses a valid neutral source, not the user's authored text;
        // even invalid C# can be saved. Only Build compiles the actual text.
        var observed=new ObservedBlueprint(NodeTarget(name).ObjectId,"",FeatureSource(name,definition.Signature,chain:definition.Chain),
            ImplementationSource(name,definition),LegacyRead.Encode(graph.Graph.ToJsonString(),false),
            new(StringComparer.Ordinal){[CreatedBlueprint.Node]=graph.Record(definition.Chain==null?CreatedBlueprint.InitialSource(definition.Signature):definition.Text)})
            {ImportedCalls=definition.Chain!=null,CallContracts=definition.Chain?.Contracts,ReceiverBindings=definition.Chain?.ReceiverBindings};
        return (observed,GraphPath(name),GraphTarget(name));
    }

    public void Materialize(string root,string manifest,NewFunction[] functions,PackCall[] calls,Dictionary<string,byte[]> files,string[] suppliers)
    {
        if(functions.Length==0&&calls.Length==0)return;
        string dest(string relative)=>Path.GetFullPath(Path.Combine(root,relative));
        string callerPath=dest(anchorPath);
        byte[] callerPrior=files[callerPath];
        string caller=LegacyRead.Decode(callerPrior);
        // Compiler-only specializations have no entry import, declaration
        // target or context action. Emit only those in the confirmed graphs.
        var adapters=functions.SelectMany(f=>f.Definition.Chain?.Steps??[])
            .Select(s=>s.Store).OfType<OutputAdapter>().DistinctBy(a=>a.Id,StringComparer.Ordinal)
            .OrderBy(a=>a.Id,StringComparer.Ordinal).Select(a=>a.Function);
        foreach(var item in functions)MaterializeFunction(item,false);
        foreach(var item in adapters)MaterializeFunction(item,true);
        void MaterializeFunction(NewFunction item,bool adapter)
        {
            string name=item.Name,id=Qualified(name),impl=Qualified(name+"_Body");
            var signature=item.Definition.Signature;
            if(item.Definition.Bound!=null&&item.Text!=item.Definition.Text)
                throw new InvalidDataException("Changed module receiver link");
            if(!adapter&&item.Definition.Reference is {} link)
            {
                if(!item.Unbound||item.Text!=Reference(id)?.Text||signature.Format()!=Reference(id)?.Signature.Format())
                    throw new InvalidDataException("Changed reference implementation");
                AttachReference(manifest,files,link,id,impl);
            }
            string feature=FeatureSource(name,signature,item.ScopedProvider,item.Definition.Chain);
            string body=ImplementationSource(name,item.Definition);
            var parsedFeature=new Parser(feature,"<new-function>").ParseElement();
            var parsedBody=new Parser(body,"<new-implementation>").ParseElement();
            if(parsedFeature.Id!=id||parsedFeature.Signature?.Format()!=signature.Format()||(item.ScopedProvider?parsedFeature.Provides.Count!=0:parsedFeature.Provides.Count!=1||parsedFeature.Provides.GetValueOrDefault(id)?.Id!=impl)||
                parsedBody.Id!=impl||parsedBody.Function!=id||parsedBody.Signature?.Format()!=signature.Format()||
                parsedBody.Bodies["common"].Path!=FileName(name,item.Definition.Blueprint?".graph.json":".csbody")||
                parsedBody.Bodies["common"].SourceKind!=(item.Definition.Blueprint?"blueprint":"csharp"))
                throw new InvalidDataException("Function creation reconstruction mismatch");
            WriteNew(dest(Relative(name,".celem")),LegacyRead.Encode(feature,false));
            WriteNew(dest(Relative(name,"-body.celem")),LegacyRead.Encode(body,false));
            if(item.Definition.Blueprint)
            {
                var graph=Blueprint(name,item.Definition);
                WriteNew(dest(GraphPath(name)),LegacyRead.Encode(graph.Graph.ToJsonString(),false));
                WriteNew(dest(NodePath(name)),graph.Record(item.Text));
            }
            else WriteNew(dest(BodyPath(name)),LegacyRead.Encode(item.Text,false));
            string ownerManifest=ManagedDeclarationNames.ManifestFor(manifest,files,PackPaths.Namespace(id));
            byte[] manifestPrior=files[ownerManifest];string text=LegacyRead.Decode(manifestPrior),local=ManagedDeclarationNames.Local(name);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {local} function {JsonSerializer.Serialize(FileName(name,".celem"))};");
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {local}_Body implementation {JsonSerializer.Serialize(FileName(name,"-body.celem"))};");
            byte[] editedManifest=LegacyRead.Encode(text,LegacyRead.HasBom(manifestPrior));
            File.WriteAllBytes(ownerManifest,editedManifest);files[ownerManifest]=editedManifest;
            if(!item.Unbound)caller=LegacyDirectDataEdit.InsertStatement(caller,ImportText(name,signature));
        }
        foreach(var call in calls)
            caller=LegacyDirectDataEdit.InsertStatement(caller,$"import {call.Id} as {call.Alias} {call.Signature.Format(false)};");
        foreach(string id in suppliers){
            var supplier=LiveSource(id,null)??throw new InvalidDataException("Missing widget receiver");
            caller=LegacyDirectDataEdit.InsertStatement(caller,$"import {id} as {PackAlias(id)} {supplier.Signature.Format(false)};");
        }
        var parsedCaller=new Parser(caller,callerPath).ParseElement();
        if(calls.Any(c=>!parsedCaller.Imports.TryGetValue(c.Alias,out var imported)||imported.Id!=c.Id||
            imported.Scope!=null||!imported.Signature.Matches(c.Signature)))
            throw new InvalidDataException("Widget pack import differs");
        if(parsedCaller.Id!=Anchor||functions.Any(item=>item.Unbound?parsedCaller.Imports.ContainsKey(item.Name):!parsedCaller.Imports.TryGetValue(item.Name,out var import)||
            import.Id!=Qualified(item.Name)||!import.Signature.Matches(item.Definition.Signature)))
            throw new InvalidDataException("Function import reconstruction mismatch");
        byte[] editedCaller=LegacyRead.Encode(caller,LegacyRead.HasBom(callerPrior));
        File.WriteAllBytes(callerPath,editedCaller);files[callerPath]=editedCaller;
        void WriteNew(string path,byte[] bytes)
        {
            if(files.ContainsKey(path))throw new InvalidDataException("Function creation path collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
        }
    }
}
