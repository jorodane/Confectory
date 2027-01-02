using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Adapter for the actual native legacy RigDocument/RenderDefinitionDocument
// pair. The JSON strings remain native metadata, not an invented Sprite
// schema. Each document is one atomic semantic target; no array index
// is advertised as a stable subtarget.
internal sealed partial class RigAssetCatalog
{
    public const string RigType = "rig-document", RenderType = "render-document", Field = "document";
    const string RigPack = "Confectory.RigMotion", RenderPack = "Confectory.RenderAuthoring";
    const int MaxDocument=65536;
    internal const int MaxRigDocument=131072,MaxJoints=256;
    internal int JointLimit {get;private init;}=32;
    internal static bool FitsJoints(string document,int limit)=>
        JsonNode.Parse(document)!["joints"]!.AsArray().Count<=limit;
    // This catalog also indexes sibling pairs from the same approved project.
    // A multi-pair request never falls back to whichever declaration came first.
    readonly List<RigAssetCatalog> siblings=new();
    // The empty project has pack capabilities but no captured document.
    // Its journal-created pairs are the only identities in the index.
    public IEnumerable<RigAssetCatalog> Pairs=>registryOwner==null?siblings.Prepend(this):siblings;
    public RigAssetCatalog? Primary=>registryOwner==null?this:siblings.FirstOrDefault();
    public bool Multiple=>siblings.Count>(registryOwner==null?0:1);
    public string? Description {get;private init;}
    public string? NativeId {get;private init;}
    public RigAssetCatalog? Pair(string? document)=>document is null?Multiple?null:Primary:
        Pairs.SingleOrDefault(p=>p.Rig?.ObjectId==document||p.Render.ObjectId==document||p.Parts?.ObjectId==document||p.FindVariant(document)!=null);
    public RevisionTarget? Rig { get; }
    public const string PartType="part-document";
    public const string VariantType="variant-document";
    const string VariantPack="Confectory.BoneVariant";
    Dictionary<RevisionTarget,string> variants=new();
    public IEnumerable<RevisionTarget> Variants=>variants.Keys;
    public bool IsVariant(RevisionTarget target)=>variants.ContainsKey(target);
    // Additional direct declarations exist only after an owner Save. Replay
    // rebuilds this index. Never add these to the captured baseline fields.
    readonly Dictionary<RevisionTarget,long> additional=new();
    public IEnumerable<RevisionTarget> CreatedVariants=>Pairs.SelectMany(p=>p.additional.Keys);
    public bool Generated(RevisionTarget target)=>additional.ContainsKey(target);
    public long CreationRevision(RevisionTarget target)=>additional[target];
    public string? Owner=>NamedVariants&&Rig!=null?PackPaths.Namespace(Rig.ObjectId):null;
    const string Claim="native:BoneVariant";
    public static bool VariantClaim(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()==Claim;
    public static bool VariantReceipt(RevisionCommit commit)=>commit.Changes is [var marker,var document]&&
        marker.Target.FieldId=="$declaration"&&VariantClaim(marker.Value)&&marker.BaseVersion==0&&
        document.Target==new RevisionTarget(marker.Target.ObjectId,Field)&&document.BaseVersion==0;
    public string NewId(Guid token)=>Owner+"::V"+token.ToString("N")[..24];
    public RevisionChange[] Declaration(Guid token,string text)=>[
        new(new(NewId(token),"$declaration"),0,JsonSerializer.SerializeToElement(Claim)),
        new(new(NewId(token),Field),0,JsonSerializer.SerializeToElement(text))];
    public bool Initial(ObjectCreationSpec? scope,RevisionTarget target,JsonElement value)=>
        scope?.CanDeclareNative(target.ObjectId)==true&&
        (target.FieldId=="$declaration"?Primary?.Owner!=null&&VariantClaim(value)||CanStart&&IsRootClaim(value):
         target.FieldId==Field&&(CanStart||Owner!=null)&&Valid(VariantType,value)&&value.GetString()!.Length>0);
    public bool ValidCreated(RevisionTarget target,JsonElement value)=>CreatedVariants.Contains(target)&&Valid(VariantType,value)||
        NewDocuments().Any(row=>row.Target==target&&Valid(row.Type,value));
    public void Observe(RevisionCommit commit)
    {
        if(RootReceipt(commit)){ObserveRoot(commit);return;}
        if(PartReceipt(commit)){ObservePart(commit);return;}
        if(!VariantReceipt(commit))return;
        var target=commit.Changes[1].Target;
        var source=VariantSource(commit.Changes[1].Value.GetString()!);
        var pair=Pairs.Single(p=>p.Rig?.ObjectId==source);
        pair.additional.Add(target,commit.Revision);
        pair.variants.Add(target,"");
    }
    public bool NamedVariants {get;private init;}
    public RevisionTarget? OnlyVariant=>variants.Count==1?Variants.Single():null;
    public RevisionTarget? FindVariant(string? id)=>id!=null&&IsVariant(new(id,Field))?new(id,Field):null;
    static string? OwnerKey(string text,string key)
    {
        try{return JsonNode.Parse(text)?[key]?.GetValue<string>();}
        catch(Exception e)when(ExpectedError(e)){return null;}
    }
    public static string? VariantSource(string text)=>OwnerKey(text,"baseBoneId");
    public static string? VariantName(string text)=>text.Length>0?JsonNode.Parse(text)!["name"]?.GetValue<string>():null;
    bool SupportedOverlay(string source,string rig,string text)=>ValidOverlay(source,rig,text)&&(NamedVariants||VariantName(text)==null);
    bool bindingProvider;
    public bool BindTargets=>bindingProvider&&variants.Count>0;
    const string BindingPack="Confectory.MeshBinding";
    const string MeshPack="Confectory.MeshAuthoring";
    public RevisionTarget? Parts {get; private set;}
    string? partValue;
    public bool TracksEnabled {get;private init;}
    public bool ActionPlayback {get;private init;}
    internal static bool HasPlayback(string text)=>JsonNode.Parse(text)!["actions"]!.AsArray()
        .Any(a=>a!.AsObject().ContainsKey("loop")||a.AsObject().ContainsKey("frameRate"));
    internal bool AcceptsMotion(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:<=MaxRigDocument} text)return false;
        try{return FitsJoints(text,JointLimit)&&(TracksEnabled||!HasTracks(text))&&(ActionPlayback||!HasPlayback(text));}
        catch(Exception e)when(ExpectedError(e)){return false;}
    }
    internal static bool HasTracks(string rig)=>JsonNode.Parse(rig)!["actions"]!.AsArray().Any(a=>a!.AsObject().ContainsKey("jointTracksV1"));
    public bool JointNamesEnabled {get; private init;}
    internal static bool HasJointNames(string rig)=>JsonNode.Parse(rig)!["joints"]!.AsArray().Any(j=>j!.AsObject().ContainsKey("name"));
    public bool PlaybackEndEnabled {get; private init;}
    internal static bool HasPlaybackEnd(string rig)=>JsonNode.Parse(rig)!["actions"]!.AsArray().Any(a=>a!.AsObject().ContainsKey("duration"));
    public bool LayerTransforms {get; private init;}
    internal bool SkinPlacement {get;private init;}
    internal bool SkinEnabled {get;private init;}
    internal bool ModelSkins {get;private init;}
    static bool GlbOnly(string hash)=>hash is
        "6b7a54d2938abf76e51b4f844ac457415f8687b9c61fe2c680ac49d2f4f13778" or
        "db3e4f1e2e4f304cdfd57bd1f204a1c812e41e1339f5f57d90483c2aaa368ff1";
    internal bool BasicSkinOnly {get;private init;}
    static bool BasicSkin(string hash)=>hash is
        "700377646d9bce12459e6a54808325b0b6f30e610c75d221b19fdb2d8c4f7337" or
        "cc200ef3d9fefff18504f7eb4ed7c85da67613107492d0082bd4afee15382517";
    public bool MeshEnabled {get; private init;}
    public bool PicturesEnabled {get;}
    internal bool SpriteFrames {get; private init;}
    readonly RevisionTarget? renderTarget;
    public RevisionTarget Render=>renderTarget??throw new InvalidOperationException("No captured Render document");
    readonly string? registryOwner;
    RigAssetCatalog(string project){registryOwner=project;renderValue=string.Empty;PicturesEnabled=true;}
    readonly string? rigValue;
    readonly string renderValue;
    RigAssetCatalog(string? rig, string render, string? r, string d,bool pictures)
    { Rig = rig is null?null:new(rig, Field); renderTarget = new(render, Field); rigValue = r; renderValue = d;PicturesEnabled=pictures; }
    public static bool IsType(string type) => type is RigType or RenderType or PartType or VariantType;
    static bool ExpectedError(Exception e) => e is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException or NullReferenceException or KeyNotFoundException or IndexOutOfRangeException;
    public static bool Valid(string type, JsonElement value)
    {
        if(type==VariantType)return value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=MaxDocument;
        if (!IsType(type) || value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= MaxRigDocument } text||type!=RigType&&text.Length>MaxDocument) return false;
        try { _ = type == PartType ? NativeRigAssetPolicy.Plan(text,"") : type == RigType ? NativeRigAssetPolicy.Rig("validate", text, "{}") : NativeRigAssetPolicy.Render("validate", text, "{}"); return true; }
        catch (Exception e) when (ExpectedError(e)) { return false; }
    }
    internal static bool IndependentPictureDocument(string render)=>Compatible(null,render);
    internal static bool PairedPictureDocument(string rig,string render)=>Compatible(rig,render);
    internal static string? ResolvedRig(string render)=>JsonNode.Parse(NativeRigAssetPolicy.Render("resolve",render,"{}"))!["rig"]?.ToString();
    static bool Compatible(string? rig, string render)
    {
        try
        {
            if(rig is not null){_=NativeRigAssetPolicy.Compose(rig,render);return true;}
            var resolved=JsonNode.Parse(NativeRigAssetPolicy.Render("resolve",render,"{}"))!;
            return resolved["rig"] is null&&resolved["layers"]!.AsArray().Count==0&&
                resolved["actions"]!.AsArray().All(a=>a!["motion"] is null);
        }
        catch (Exception e) when (ExpectedError(e)) { return false; }
    }
    static bool ExactPack(ReconstructionInputs input,string path,string folder,out bool legacy)=>ExactPack(input,path,folder,out legacy,out _);
    static bool ExactPack(ReconstructionInputs input, string path, string folder,out bool legacy,out bool exact)=>
        ExactPack(input,path,folder,out legacy,out exact,out _);
    static bool ExactPack(ReconstructionInputs input,string path,string folder,out bool legacy,out bool exact,out bool latest)
    {
        exact=latest=true;
        legacy=false;
        string prefix = "NativeRig." + folder + ".";
        string dir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
        var assembly = typeof(RigAssetCatalog).Assembly;
        var names = assembly.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (names.Length == 0) return false;
        // Preserve the exact earlier attachment-only manifest with the same three files.
        if(folder=="mesh-authoring"&&input.Files.TryGetValue(path,out var manifest))
            legacy=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(manifest)).ToLowerInvariant() is
                "17e0ea26b32888dbf5d0c5b1a58c285148d1e2ccb45868c24ec39739b3c98bcb" or "27ddeb2bd7150e36ebed4414d7393d0ab671a5fbed8c2fc63b8e41f8614fec80";
        // The original Part manifest predates the optional software drawing
        // contract. Never add functions to an already captured project.
        bool beforeDraw=folder=="mesh-authoring"&&input.Files.TryGetValue(path,out var original)&&
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(original)) is
                "487464368567e14af0b114cf38c7d115c6693a4218acc82a55be0fedde19187e" or
                "0e0753bf3a801ba5e8ec23dc37a6a8d1f6daacb7a84b3d37f3e717a4d50b68f4";
        bool oldPlacementPlan=false,oldPlacementAssembly=false;
        int previousMeshBodies=0,smallMeshBodies=0;
        bool smallAttach=false;
        bool oldSchema=false,oldAssembly=false,oldPlan=false,basicSkin=false;
        foreach (string name in names)
        {
            if(beforeDraw&&name[prefix.Length..] is "pack.cpack" or "Draw.celem" or "DrawBody.celem" or "Draw.csbody")continue;
            if(folder=="mesh-authoring"&&legacy&&name[prefix.Length..] is not ("Attach.celem" or "AttachBody.celem" or "Attach.csbody"))continue;
            string file = dir.Length == 0 ? name[prefix.Length..] : dir + "/" + name[prefix.Length..];
            if (!input.Files.TryGetValue(file, out var bytes)) return false;
            using var stream = assembly.GetManifestResourceStream(name)!; using var output = new MemoryStream(); stream.CopyTo(output);
            if (!bytes.AsSpan().SequenceEqual(output.ToArray()))
            {
                // Exact previous 0.1 Command implementation (LF / CRLF),
                // retained for opening pre-picture captured project stores.
                string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
                // The preceding wide Plan works with the FBX and GLB-only samplers.
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Plan.csbody"&&hash is
                    "cac04812704a018fc24f2ae847657586e2d0817c412fed562e1fc8c41b4a0ac8" or "794e4fa142da236d81c6472ebc159024c8879c68ff02e4a693cb317069bdc41a"){oldPlacementPlan=true;continue;}
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Assemble.csbody"&&
                   (GlbOnly(hash)||hash is "06229a0975ee693923b79029365a27237d847b3617eec4b0450def77cb1772eb" or "0c7fd93ac336458384198906c8b90a0e41653584f5bd97a9d512a495459c6788")){oldPlacementAssembly=true;continue;}
                if(folder=="mesh-authoring"&&NativePackRequirements.SmallMesh(name[prefix.Length..],hash)){
                    if(name[prefix.Length..]=="Attach.csbody")smallAttach=true;
                    else smallMeshBodies++;
                    continue;
                }
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Assemble.csbody"&&BasicSkin(hash))
                {basicSkin=true;continue;}
                // Earlier single-document projects retain the exact four-field contract.
                if(folder=="bone-variant"&&name[prefix.Length..]=="ResolveBind.csbody"&&hash is
                    "3d34cb080c0ddc54a1c8620b777532b61a121c301a34d38e79fde51a71dc5e6c" or
                    "986f91e2b866816cc23210c0d5d2d570d27958200fdd2c68dd645c1d02404e02")
                {latest=false;continue;}
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="PartSchema.celem"&&hash is
                    "c9cf43484c22d80db1d5c12b1ef0ffe9bbefbdaa38c99e015909b8b0bfb89b9b" or "3f303ea9629f00ae0146114fee4ce4d36f5109d8eaaa7445427b7697b3d26caa")
                {oldSchema=true;continue;}
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Assemble.csbody"&&hash is
                    "fe5e782408e9401c9911572ec33c3bc888e6caa8613107cc48c70625b38033a8" or "b78fecd816a9a099c85d661ba940c8da60806492e28bba2055ccfd06f779405e")
                {oldAssembly=true;continue;}
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Plan.csbody"&&hash is
                    "9be54a3f1c16374757438e264afeefe81ff1e23a471f6155370512513d22884d" or "8b3e0d06f860604b0777634d896af5fa1c20465879a8f127ae3ea7f010739034")
                {oldPlan=true;continue;}
                // Exact pre-target Plan (LF and CRLF) still supports layer TRS.
                if(folder=="mesh-authoring"&&name[prefix.Length..]=="Plan.csbody"&&hash is
                    "cefd98f6aa47647e56e8c2cb73c43be4139997037840b0b620fba0b32b2c710e" or
                    "5ef60173daa525284ed29901d882dc092f33a447f6483f5d2bb257ed7e659f50")
                {latest=false;oldPlan=true;continue;}
                // Only admit the complete previous Plan/Assemble pair.
                if(folder=="mesh-authoring"&&((name[prefix.Length..]=="Plan.csbody"&&hash is
                    "dad7e06f6f80543fbc989a563b1fc4128e75510f0135c8355aea5e66ba38f358" or "c59ddcaae00ca8c24a3a4f4be19e0eca5c0c8633c7c658dd3e83391e0974c681")||
                    (name[prefix.Length..]=="Assemble.csbody"&&hash is
                    "b903fc22ac1b6c388a6652aa2c445858424f509f084efffe7b093b0e0a0882b7" or "1fa7dd1c10b10868d45d93529bdaff3324f6f1ad09b552a833087b0fa426fec2")))
                {previousMeshBodies++;exact=false;continue;}
                if(folder=="rig-motion"&&name[prefix.Length..]=="Command.csbody"&&NativePackRequirements.BeforeJointNames(hash))
                { latest=false;exact=!NativePackRequirements.LegacyRigCommand(hash);continue; }
                if(folder=="rig-motion"&&name[prefix.Length..]=="Command.csbody"&&NativePackRequirements.SmallRig(hash))continue;
                // Exact pre-density schema and raster (LF / CRLF) still support Sprite frame links.
                if(folder=="render-authoring"&&name[prefix.Length..]=="Sprite.celem"&&hash is
                    "e5d55ab7b18a8b461fc3423417f91cc9f38bc6b61e5131753efb629f408852a1" or
                    "1798a47e009b464aa77097dc719d77849362cda2afc864a75e2e8decbdea806a")continue;
                if(folder!="render-authoring"||name[prefix.Length..]!="Command.csbody")return false;
                if(hash is "8d09e0ea9ed26b23f7a46e17aefecc964b361be8a01364a7202c30d94d192b87" or
                    "4332434993ceb44dd37e59edb25049a62ec5b94ed07306dd6aa0d0e7a61dbf26")continue;
                exact=false;
                // Static Sprite raster, before optional Sprite frame links (LF / CRLF).
                if(hash is "570ebb1b9b89871305a40839a1ffccee680ec3574e90cf81e99ab293c99edb70" or
                    "709b8e09ec325d40d448b07525ab190783030e1dc0c83cc15dec5d99873143c9")continue;
                // Prior picture-capable Command (before standalone raster conversion).
                if(hash is "6486e310576c555189b29ed822243c0694721eb3f6e272b78c61c32da77cc09c" or
                    "08f87637cb1b3b89b47e42293388b83e94968840108f1ba25b7cd8e35da4fa24")continue;
                if(hash is not ("d0a5028ce8754d74d8fa2d913a1f4019b8a218bd78f717842ef03dcd49feac81" or "d3b3d376915a0224b0c6c728bd2d4c740e907ce882cdd95176efd9174cf6b6d9"))
                    return false;
                legacy=true;
            }
        }
        // Preserve complete prior pack generations. Never combine old and
        // wide pose consumers just because each file is individually known.
        if(folder=="mesh-authoring"&&!legacy){
            if(oldPlacementAssembly!=oldPlacementPlan)return false;
            if(smallAttach!=(smallMeshBodies>0||oldAssembly||oldPlan||previousMeshBodies>0||basicSkin))return false;
            if(smallMeshBodies>0&&smallMeshBodies!=(basicSkin?1:2))return false;
        }
        return oldSchema ? !basicSkin&&(oldAssembly&&oldPlan||previousMeshBodies==2) :
            !oldAssembly&&!oldPlan&&previousMeshBodies==0;
    }
    public static RigAssetCatalog? Admit(ReconstructionInputs? input)
    {
        if (input?.Selection is not { Authored: true } selection || !ObjectCreationSpec.Integrated(selection.ObjectSchema)) return null;
        if (!input.Files.TryGetValue(selection.Project, out var projectBytes) ||
            projectBytes.AsSpan().IndexOf("Confectory.RenderAuthoring"u8) < 0) return null;
        var manifests = input.CatalogManifests().ToArray();
        var local = manifests.Single(row => row.Manifest.Kind == "project");
        var rp = manifests.SingleOrDefault(row => row.Manifest.Namespace == RigPack);
        var dp = manifests.SingleOrDefault(row => row.Manifest.Namespace == RenderPack);
        if(dp.Manifest is null||!local.Manifest.Dependencies.ContainsKey(RenderPack)||!ExactPack(input,dp.Path,"render-authoring",out bool legacy,out bool exact))return null;
        bool hasRig=rp.Manifest is not null&&local.Manifest.Dependencies.ContainsKey(RigPack);
        bool currentRig=false,supportsNames=false;
        if(hasRig&&!ExactPack(input,rp.Path,"rig-motion",out _,out currentRig,out supportsNames))return null;
        bool playbackEnd=currentRig&&!(selection.ManagedPacks?.Split(',')??[]).Contains(RigPack,StringComparer.Ordinal);
        bool jointNames=playbackEnd&&supportsNames;
        string rigHash=!jointNames?"":Convert.ToHexStringLower(
            System.Security.Cryptography.SHA256.HashData(input.Files[(Path.GetDirectoryName(rp.Path)?.Replace('\\','/') is {Length:>0} directory?directory+"/":"")+"Command.csbody"]));
        int jointLimit=NativePackRequirements.SmallRig(rigHash)||!jointNames?32:MaxJoints;
        var meshManifest=manifests.SingleOrDefault(row=>row.Manifest.Namespace==MeshPack);
        if(meshManifest.Manifest!=null&&local.Manifest.Dependencies.ContainsKey(MeshPack)){
            var folder=Path.GetDirectoryName(meshManifest.Path)?.Replace('\\','/')??"";
            var path=(folder.Length==0?"":folder+"/")+"Attach.csbody";
            if(!input.Files.TryGetValue(path,out var body)||NativePackRequirements.SmallMesh("Attach.csbody",Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(body))))
                jointLimit=32;
        }
        bool tracks=jointNames&&!NativePackRequirements.BeforeTracks(rigHash);
        bool playback=tracks&&!NativePackRequirements.BeforePlayback(rigHash);
        var all = manifests.SelectMany(row => row.Manifest.Elements.Values.Select(locator => input.CatalogDeclaration(row.Path, locator))).ToArray();
        // A project selecting a different provider for these public functions
        // is not the exact native policy preview supported here.
        if (all.SelectMany(e => e.Provides)
            .Any(pair => PackPaths.Namespace(pair.Key) is RigPack or RenderPack && pair.Value.Id != pair.Key + "Body")) return null;
        var own = all.Where(e => PackPaths.Namespace(e.Id) == local.Manifest.Namespace && e.Kind == "object").ToArray();
        // One explicit local pair of the existing native direct declaration
        // shape. Multiple ambiguous Rig IDs or changed provider packs are
        // left unprojected, not guessed.
        Element[] Pick(string parent,bool several=false)
        {
            var matching = own.Where(e => e.Parent == parent).ToArray();
            if (!several&&matching.Length != 1) return [];
            return matching.Where(e => e.Values.Count == 1 && e.Values.ContainsKey(Field) &&
            e.Data.Count == 0 && e.Fields.Count == 0 && e.Uses.Count == 0 && e.Contains.Count == 0 && e.Modules.Count == 0 && e.Includes.Count == 0 && e.Provides.Count == 0 &&
            !all.Any(other => other.Parent == e.Id)).ToArray();
        }
        // Inspect optional providers using the same exact captured packages
        // for both new and pre-existing pairs.
        bool SupportsVariants(out bool named)
        {
            named=false;
            var vp=manifests.SingleOrDefault(row=>row.Manifest.Namespace==VariantPack);
            if(!jointNames||vp.Manifest is null||!local.Manifest.Dependencies.ContainsKey(VariantPack)||
                (selection.ManagedPacks?.Split(',')??[]).Contains(VariantPack,StringComparer.Ordinal)||
                !ExactPack(input,vp.Path,"bone-variant",out _,out _,out bool currentVariant)||
                all.SelectMany(e=>e.Provides).Any(pair=>PackPaths.Namespace(pair.Key)==VariantPack&&pair.Value.Id!=pair.Key+"Body"))return false;
            named=currentVariant;
            return true;
        }
        bool SupportsMesh(out bool parts,out bool transforms,out bool targets)
        {
            const string mesh=MeshPack;
            var mp=manifests.SingleOrDefault(row=>row.Manifest.Namespace==mesh);
            parts=transforms=targets=false;
            if(legacy||mp.Manifest is null||!local.Manifest.Dependencies.ContainsKey(mesh)||
                (selection.ManagedPacks?.Split(',')??[]).Contains(mesh,StringComparer.Ordinal)||
                !ExactPack(input,mp.Path,"mesh-authoring",out bool old,out transforms,out targets)||
                all.SelectMany(e=>e.Provides).Any(pair=>pair.Key==mesh+"::Attach"&&pair.Value.Id!=mesh+"::AttachBody"))return false;
            parts=!old&&!all.SelectMany(e=>e.Provides).Any(pair=>PackPaths.Namespace(pair.Key)==mesh&&pair.Value.Id!=pair.Key+"Body");
            return true;
        }
        bool PreviousSkin(){
            var pack=manifests.SingleOrDefault(row=>row.Manifest.Namespace==MeshPack);
            if(pack.Manifest==null)return false;
            string dir=Path.GetDirectoryName(pack.Path)?.Replace('\\','/')??"";
            return input.Files.TryGetValue((dir.Length==0?"":dir+"/")+"Assemble.csbody",out var body)&&
                BasicSkin(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(body)));
        }
        bool SupportsPlacement(){
            if(meshManifest.Manifest==null)return false;
            string folder=Path.GetDirectoryName(meshManifest.Path)?.Replace('\\','/')??"";
            return input.Files.TryGetValue((folder.Length==0?"":folder+"/")+"Assemble.csbody",out var body)&&
                body.AsSpan().IndexOf("static void PlaceSkin("u8)>=0;
        }
        bool ModelReader(){
            if(meshManifest.Manifest==null)return false;
            string folder=Path.GetDirectoryName(meshManifest.Path)?.Replace('\\','/')??"";
            return input.Files.TryGetValue((folder.Length==0?"":folder+"/")+"Assemble.csbody",out var body)&&
                body.AsSpan().IndexOf("static string ReadFbx("u8)>=0;
        }
        bool SupportsSkin(){
            var pack=manifests.Single(row=>row.Manifest.Namespace==MeshPack);
            string dir=Path.GetDirectoryName(pack.Path)?.Replace('\\','/')??"";
            return input.Files.TryGetValue((dir.Length==0?"":dir+"/")+"PartSchema.celem",out var schema)&&
                schema.AsSpan().IndexOf("mesh-parts-json-v1-v2"u8)>=0&&
                !all.SelectMany(e=>e.Defaults).Any(pair=>PackPaths.Namespace(pair.Key)==MeshPack&&pair.Value.Id!=pair.Key+"Body");
        }
        bool SupportsBinding(){
            var bp=manifests.SingleOrDefault(row=>row.Manifest.Namespace==BindingPack);
            return bp.Manifest is not null&&local.Manifest.Dependencies.ContainsKey(BindingPack)&&
                !(selection.ManagedPacks?.Split(',')??[]).Contains(BindingPack,StringComparer.Ordinal)&&
                ExactPack(input,bp.Path,"mesh-binding",out _)&&
                !all.SelectMany(e=>e.Provides).Any(pair=>PackPaths.Namespace(pair.Key)==BindingPack&&pair.Value.Id!=pair.Key+"Body");
        }
        int rigTotal=own.Count(e=>e.Parent==RigPack+"::RigDocument");
        if(rigTotal==0&&!own.Any(e=>e.Parent==RenderPack+"::RenderDefinitionDocument"))
        {
            // A module can supply the entry scope even if the entry itself
            // declares no visual providers. Do not preview a different default.
            if(all.SelectMany(e=>e.Defaults).Any(pair=>
                PackPaths.Namespace(pair.Key) is RigPack or RenderPack or MeshPack or BindingPack or VariantPack &&
                pair.Value.Id!=pair.Key+"Body"))return null;
            // No adoption of orphaned layers, inherited documents or variants.
            if(!jointNames||legacy||!exact||(selection.ManagedPacks?.Split(',')??[]).Contains(RenderPack,StringComparer.Ordinal)||
                own.Any(e=>e.Parent==MeshPack+"::PartDocument"||e.Parent==VariantPack+"::VariantDocument"))return null;
            bool named=SupportsVariants(out var latest)&&latest;
            bool mesh=SupportsMesh(out var parts,out var transforms,out var targets)&&parts;
            return new(local.Manifest.Namespace){JointLimit=jointLimit,rootEligible=true,TracksEnabled=tracks,ActionPlayback=playback,JointNamesEnabled=true,SpriteFrames=true,
                PlaybackEndEnabled=true,NamedVariants=named,MeshEnabled=mesh,partProvider=mesh,ModelSkins=ModelReader(),SkinPlacement=SupportsPlacement(),BasicSkinOnly=PreviousSkin(),SkinEnabled=mesh&&SupportsSkin(),LayerTransforms=mesh&&transforms,
                bindingProvider=mesh&&transforms&&targets&&named&&SupportsBinding()};
        }
        if(rigTotal>1)
        {
            // No implicit mesh/variant owner, no external declarations or
            // disconnected assets. Only independently rooted 1:1 native closures.
            if(!hasRig||legacy||!currentRig||!exact||
                (selection.ManagedPacks?.Split(',')??[]).Any(ns=>ns is RigPack or RenderPack))return null;
            var roots=local.Manifest.Always.Select(e=>e.Id).ToHashSet(StringComparer.Ordinal);
            var extensions=own.Where(e=>e.Parent==MeshPack+"::PartDocument"||e.Parent==VariantPack+"::VariantDocument").ToArray();
            if(extensions.Any(e=>!roots.Contains(e.Id)))return null;
            var bones=Pick(RigPack+"::RigDocument",true);
            var definitions=Pick(RenderPack+"::RenderDefinitionDocument",true);
            if(bones.Length!=rigTotal||definitions.Length!=rigTotal||
                own.Count(e=>e.Parent==RenderPack+"::RenderDefinitionDocument")!=rigTotal||
                bones.Concat(definitions).Any(e=>!roots.Contains(e.Id)))return null;
            var byId=new Dictionary<string,Element>(StringComparer.Ordinal);
            foreach(var bone in bones){
                var value=bone.Values[Field].Value;
                if(!Valid(RigType,value)||!playback&&HasPlayback(value.GetString()!)||!tracks&&HasTracks(value.GetString()!)||!jointNames&&HasJointNames(value.GetString()!)||
                    !byId.TryAdd(JsonNode.Parse(value.GetString()!)!["id"]!.ToString(),bone))return null;
            }
            RigAssetCatalog? primary=null;
            foreach(var definition in definitions.OrderBy(e=>e.Id,StringComparer.Ordinal)){
                var value=definition.Values[Field].Value;
                if(!Valid(RenderType,value)||ResolvedRig(value.GetString()!) is not {} id||
                    !byId.Remove(id,out var bone))return null;
                var pair=BuildPair(bone,definition,id);
                if(pair==null)return null;
                if(primary==null)primary=pair;else primary.siblings.Add(pair);
            }
            // Every direct Part and Variant must resolve once. Unclaimed empty
            // slots cannot establish ownership across multiple source rigs.
            if(primary==null||primary.Pairs.Sum(p=>p.variants.Count+(p.Parts==null?0:1))!=extensions.Length)return null;
            return primary;
        }
        if(Pick(RenderPack+"::RenderDefinitionDocument") is not [var singleRender])return null;
        var rigs=Pick(RigPack+"::RigDocument");
        int rigCount=own.Count(e=>e.Parent==RigPack+"::RigDocument");
        if(rigCount>0&&(!hasRig||rigs.Length!=1)||legacy&&rigs.Length!=1)return null;
        return BuildPair(rigs.SingleOrDefault(),singleRender,null);

        RigAssetCatalog? BuildPair(Element? rig,Element render,string? nativeId)
        {
            var eligible=rig!=null&&local.Manifest.Always.Any(a=>a.Id==rig.Id)&&local.Manifest.Always.Any(a=>a.Id==render.Id);
            var d=render.Values[Field].Value;
            string? r=null;
            if(rig is not null)
            {
                var value=rig.Values[Field].Value;
                if(!Valid(RigType,value)||!FitsJoints(value.GetString()!,jointLimit))return null;r=value.GetString()!;
                if(!playback&&HasPlayback(r)||!tracks&&HasTracks(r)||!playbackEnd&&HasPlaybackEnd(r)||!jointNames&&HasJointNames(r))return null;
            }
            if(!Valid(RenderType,d)||!Compatible(r,d.GetString()!))return null;
            if(legacy&&HasPictures(d.GetString()!))return null;
            var slots=new Dictionary<RevisionTarget,string>();
            bool named=false;
            if(rig is not null&&SupportsVariants(out named))
            {
                foreach(var slot in Pick(VariantPack+"::VariantDocument",named))
                {
                    var initial=slot.Values[Field].Value;
                    if(nativeId!=null&&VariantSource(initial.GetString()!)!=rig.Id)continue;
                    if(!Valid(VariantType,initial)||!ValidOverlay(rig.Id,r!,initial.GetString()!)||
                        !named&&VariantName(initial.GetString()!)!=null)
                        throw new InvalidDataException("Invalid variant source or bind");
                    slots.Add(new(slot.Id,Field),initial.GetString()!);
                }
            }
            bool frames=exact&&!(selection.ManagedPacks?.Split(',')??[]).Contains(RenderPack,StringComparer.Ordinal);
            // Geometry is optional tooling. A different or editable provider never
            // enables this compiled adapter or disables the existing picture path.
            bool transforms=false,targetPlan=false,partSupport=false;
            bool attach=rig is not null&&SupportsMesh(out partSupport,out transforms,out targetPlan);
            if(attach&&partSupport&&Pick(MeshPack+"::PartDocument",nativeId!=null)
                .Where(e=>nativeId==null||OwnerKey(e.Values[Field].Value.GetString()!,"rig")==nativeId).ToArray() is [var parts])
            {
                bool bind=transforms&&targetPlan&&(named||slots.Count>0)&&SupportsBinding();
                var doc=parts.Values[Field].Value;
                // Managed IDs only exist after capture. Bind geometry through confirmed changes.
                if(!Valid(PartType,doc)||NativeRigAssetPolicy.Plan(doc.GetString()!,r!)!="[]")
                    throw new InvalidDataException("Expected empty native parts for the selected Rig");
                return new(rig?.Id,render.Id,r,d.GetString()!,!legacy){JointLimit=jointLimit,rootEligible=eligible,NativeId=nativeId,Description=rig?.Description,variants=slots,NamedVariants=named,PlaybackEndEnabled=playbackEnd,TracksEnabled=tracks,ActionPlayback=playback,JointNamesEnabled=jointNames,SpriteFrames=frames,MeshEnabled=true,partProvider=true,ModelSkins=ModelReader(),SkinPlacement=SupportsPlacement(),BasicSkinOnly=PreviousSkin(),SkinEnabled=SupportsSkin(),LayerTransforms=transforms,bindingProvider=bind,Parts=new(parts.Id,Field),partValue=doc.GetString()};
            }
            // A filtered-out or ambiguous declaration is not a free slot.
            bool emptyParts=attach&&partSupport&&eligible&&
                !own.Any(e=>e.Parent==MeshPack+"::PartDocument"&&(nativeId==null||
                    !e.Values.TryGetValue(Field,out var f)||f.Value.ValueKind!=JsonValueKind.String||
                    OwnerKey(f.Value.GetString()!,"rig") is not {} owner||owner==nativeId))&&
                !all.SelectMany(e=>e.Defaults).Any(pair=>PackPaths.Namespace(pair.Key) is MeshPack or BindingPack&&pair.Value.Id!=pair.Key+"Body");
            return new(rig?.Id,render.Id,r,d.GetString()!,!legacy){JointLimit=jointLimit,rootEligible=eligible,NativeId=nativeId,
                Description=rig?.Description,variants=slots,NamedVariants=named,PlaybackEndEnabled=playbackEnd,
                TracksEnabled=tracks,ActionPlayback=playback,JointNamesEnabled=jointNames,SpriteFrames=frames,MeshEnabled=attach,partProvider=emptyParts,ModelSkins=ModelReader(),SkinPlacement=SupportsPlacement(),BasicSkinOnly=PreviousSkin(),SkinEnabled=emptyParts&&SupportsSkin(),
                LayerTransforms=emptyParts&&transforms,bindingProvider=emptyParts&&transforms&&targetPlan&&(named||slots.Count>0)&&SupportsBinding()};
        }
    }
    public (RevisionTarget Target, TargetProjectField Field)[] Fields()
    {
        if(registryOwner!=null)return [];
        (RevisionTarget Target,TargetProjectField Field)[] fields=Rig is { } rig?[(rig,new(Field,RigType,true,JsonSerializer.SerializeToElement(rigValue))),(Render,new(Field,RenderType,true,JsonSerializer.SerializeToElement(renderValue)))]:
        [(Render,new(Field,RenderType,true,JsonSerializer.SerializeToElement(renderValue)))];
        fields=[..fields,..variants.Where(pair=>!Generated(pair.Key)).Select(pair=>(pair.Key,new TargetProjectField(Field,VariantType,true,JsonSerializer.SerializeToElement(pair.Value))))];
        foreach(var sibling in siblings.Where(p=>!p.registered))fields=[..fields,..sibling.Fields()];
        return !latePart&&Parts is { } part?[..fields,(part,new(Field,PartType,true,JsonSerializer.SerializeToElement(partValue)))]:fields;
    }
    internal sealed record PictureRef(string Id,string Hash);
    public static PictureRef[] PartRefs(string document)=>JsonNode.Parse(NativeRigAssetPolicy.Plan(document,""))!.AsArray()
        .Select(row=>new PictureRef(row!["id"]!.ToString(),row["hash"]!.ToString())).Distinct().ToArray();
    public PictureRef[] AllPartRefs(RevisionJournal journal)=>Pairs.SelectMany(p=>p.PartRefs(journal)).Distinct().ToArray();
    public PictureRef[] PartRefs(RevisionJournal journal)=>Parts is {} part?PartRefs(journal.Get(part).Value.GetString()!):[];
    public static bool HasTarget(string doc)=>JsonNode.Parse(NativeRigAssetPolicy.Plan(doc,""))!.AsArray().Any(r=>r!["targetBone"]!=null);
    internal static bool HasSkin(string doc)=>JsonNode.Parse(doc)!["skin"]!=null;
    internal bool AcceptsSkin(string doc)=>SkinEnabled&&(SkinPlacement||
        JsonNode.Parse(doc)!["skin"] is {} skin&&skin["joint"]==null&&skin["transform"]==null);
    internal static bool CanLinkSkin(string before,string id,string hash){
        if(!HasSkin(before))return NativeRigAssetPolicy.Plan(before,"")=="[]";
        var old=JsonNode.Parse(before)!["skin"]!;
        return old["id"]!.ToString()==id&&old["hash"]!.ToString()==hash;
    }
    public void VerifyAssembly(RevisionJournal journal,string document,string sources,string? rigOverride=null,RevisionTarget? changed=null,string? variantOverride=null)
    {
        string rig=rigOverride??journal.Get(Rig!).Value.GetString()!;
        string action=JsonNode.Parse(rig)!["actions"]![0]!["id"]!.ToString();
        var sample=NativeRigAssetPolicy.Rig("evaluate",rig,JsonSerializer.Serialize(new{action,time=0,loop=false}));
        if(HasSkin(document)&&!AcceptsSkin(document))throw new ArgumentException("The captured pack cannot process skins");
        _=NativeRigAssetPolicy.Assemble(document,sample,sources);
        var plan=JsonNode.Parse(NativeRigAssetPolicy.Plan(document,rig))!.AsArray();
        if(!plan.Any(row=>row!["targetBone"]!=null))return;
        var files=JsonNode.Parse(sources)!;
        if(!BindTargets)throw new ArgumentException("This Part provider does not support bone targets");
        foreach(var row in plan.Where(row=>row!["targetBone"]!=null)){
            string id=row!["id"]!.ToString();
            var file=new JsonObject{[id]=files[id]!.DeepClone()};
            string target=row["targetBone"]!.GetValue<string>();
            var slot=target==Rig!.ObjectId?Variants.First():FindVariant(target)??throw new ArgumentException("Unknown variant");
            string variant=target==Rig.ObjectId?"":slot==changed?variantOverride!:journal.Get(slot).Value.GetString()!;
            _=NativeRigAssetPolicy.BindLayer(Rig.ObjectId,rig,slot.ObjectId,variant,document,row["layer"]!.ToString(),file.ToJsonString());
        }
    }
    public static bool HasPictures(string text)
    {
        var obj=JsonNode.Parse(text)!["object"]!.AsObject();
        return obj["picture"] is not null||obj["pictureTracks"] is not null;
    }
    internal static IEnumerable<string> FrameSprites(string render)
    {
        if(JsonNode.Parse(render)!["object"]!["pictureTracks"] is not JsonArray tracks)yield break;
        foreach(var track in tracks)
            foreach(var frame in track!["frames"]!.AsArray())
                if(frame!["picture"]?["sprite"] is {} id)yield return id.GetValue<string>();
    }
    internal bool ValidSprites(string render,WidgetLayouts? sprites,Func<RevisionTarget,JsonElement> value)
    {
        foreach(string id in FrameSprites(render).Distinct(StringComparer.Ordinal))
            if(!SpriteFrames||sprites?.IsSprite(id)!=true||WidgetLayouts.Picture(value(new(id,"SourceImage")))==null)return false;
        return true;
    }
    public static PictureRef[] References(string text)
    {
        var obj=JsonNode.Parse(text)!["object"]!.AsObject();
        var refs=new List<PictureRef>();
        void Add(JsonNode? value){if(value is not null&&value["sprite"]==null)refs.Add(new(value["id"]!.ToString(),value["hash"]!.ToString()));}
        Add(obj["picture"]);
        if(obj["pictureTracks"] is JsonArray tracks)foreach(var track in tracks)foreach(var frame in track!["frames"]!.AsArray())Add(frame!["picture"]);
        return refs.Distinct().ToArray();
    }
    public PictureRef[] References(RevisionJournal journal)=>Pairs.SelectMany(p=>References(journal.Get(p.Render).Value.GetString()!)).Distinct().ToArray();
    public static bool SamePictures(string a,string b)
    {
        var left=JsonNode.Parse(a)!["object"]!;var right=JsonNode.Parse(b)!["object"]!;
        return JsonNode.DeepEquals(left["picture"],right["picture"])&&JsonNode.DeepEquals(left["pictureTracks"],right["pictureTracks"]);
    }
    public static void VerifyProjection(RigAssetCatalog? assets, TargetProjectObject[] objects)
    {
        var found = objects.SelectMany(o => o.Fields.Where(f => IsType(f.Type)).Select(f => (Target: new RevisionTarget(o.Id, f.Name), Field: f))).ToDictionary(x => x.Target, x => x.Field);
        var expected = assets?.Fields() ?? [];
        if (found.Count != expected.Length || expected.Any(x => !found.TryGetValue(x.Target, out var field) || field.Type != x.Field.Type || !field.Writable ||
            field.EnumId is not null || field.ReferenceSchema is not null || field.ReferenceKind is not null || !JsonElement.DeepEquals(field.Value, x.Field.Value)))
            throw new InvalidDataException("Native Rig/Render projection differs from captured declaration");
    }
    // Check the stored layers as well as the resolved render. A category
    // hidden by an override may be used again after an unrelated edit.
    static IEnumerable<string> LayerJoints(string render)
    {
        var doc=JsonNode.Parse(render)!;
        foreach(var owner in (doc["categories"]?.AsArray()??[]).Append(doc["object"]))
            foreach(var layer in owner?["layers"]?.AsArray()??[])
                foreach(var joint in layer?["bones"]?.AsArray()??[])
                    yield return joint!.GetValue<string>();
    }
    static IEnumerable<string> PartJoints(string parts)
    {
        var data=JsonNode.Parse(parts)!;
        if(data["skin"] is {} skin)foreach(var row in skin["joints"]!.AsArray())yield return row!["id"]!.ToString();
        foreach(var part in data["parts"]!.AsArray())
            foreach(var layer in part!["layers"]!.AsArray())
                yield return layer!["joint"]!.GetValue<string>();
    }
    // RigMotion v1 Actions belong to the single admitted RigDocument.
    // Resolve aliases through the native render definition, not joint labels.
    public object MotionTarget(RevisionJournal journal,bool canWrite)
    {
        var current=journal.Get(Rig!);
        var resolved=Resolve(journal);
        var bound=(resolved["pictureTracks"]?.AsArray().AsEnumerable()??[])
            .Where(t=>t!["mode"]!.ToString()=="poses").Select(t=>t!["action"]!.ToString()).ToHashSet(StringComparer.Ordinal);
        var links=resolved["actions"]!.AsArray().Where(a=>a!["motion"]!=null)
            .Select(a=>new{action=a!["id"]!.ToString(),motion=a["motion"]!.ToString(),pictures=bound.Contains(a["id"]!.ToString())}).ToArray();
        return new{id=Rig!.ObjectId,current.Version,rig=resolved["rig"]!.ToString(),canWrite,links};
    }
    // Source selections are transient proof of origin, not new asset fields.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record PoseSource(string? Action,string? Key,string? Joint);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record NewMotion(string Owner,string Rig,PoseSource Start,PoseSource End);
    internal bool MotionCreation(RevisionJournal journal,string candidate,string pictures,NewMotion request)
    {
        var old=JsonNode.Parse(journal.Get(Rig!).Value.GetString()!)!;
        if(request.Owner!=Rig!.ObjectId||request.Rig!=old["id"]!.GetValue<string>())return false;
        var rig=JsonNode.Parse(candidate)!;
        var actions=rig["actions"]!.AsArray();
        if(actions.Count!=old["actions"]!.AsArray().Count+1)return false;
        var clip=actions.Last()!;
        actions.RemoveAt(actions.Count-1);
        if(!JsonNode.DeepEquals(rig,old))return false;
        string id=clip["id"]!.GetValue<string>(),meaning=clip["meaning"]!.GetValue<string>();
        if(old["actions"]!.AsArray().Any(a=>a!["id"]!.ToString()==id)||
           Resolve(journal)["actions"]!.AsArray().Any(a=>a!["id"]!.ToString()==id))return false;
        var keys=clip["keyPoses"]!.AsArray();
        if(keys.Count!=2||clip.AsObject().ContainsKey("jointTracksV1")||clip.AsObject().ContainsKey("duration"))return false;
        var delta=clip["deltas"]!.AsArray().Single()!;
        double duration=delta["duration"]!.GetValue<double>();
        if(!double.IsFinite(duration)||duration<.01||duration>600||
            !JsonNode.DeepEquals(delta["easing"],JsonNode.Parse("[0,0,1,1]")))return false;
        bool Matches(PoseSource source,JsonNode key){
            if(source is null||(source.Action is null)!=(source.Key is null))return false;
            var from=source.Action is null?null:old["actions"]!.AsArray().Single(a=>a!["id"]!.ToString()==source.Action)!
                ["keyPoses"]!.AsArray().Single(k=>k!["id"]!.ToString()==source.Key)!["transforms"]!;
            bool found=source.Joint is null;
            foreach(var joint in old["joints"]!.AsArray()){
                string name=joint!["id"]!.GetValue<string>();
                if(source.Joint==name){found=true;continue;}
                if(!JsonNode.DeepEquals(key["transforms"]![name],from is null?joint["bind"]:from[name]))return false;
            }
            return found;
        }
        if(!Matches(request.Start,keys[0]!)||!Matches(request.End,keys[1]!))return false;
        var render=JsonNode.Parse(pictures)!;
        var prior=JsonNode.Parse(journal.Get(Render).Value.GetString()!)!;
        var obj=render["object"]!.AsObject();
        JsonNode Pop(string field){
            var list=obj[field]!.AsArray();var last=list.Last()!;
            list.RemoveAt(list.Count-1);
            if(list.Count==0){
                if(!prior["object"]!.AsObject().ContainsKey(field))obj.Remove(field);
                else if(prior["object"]![field] is null)obj[field]=null;
            }
            return last;
        }
        var link=Pop("actions");var track=Pop("pictureTracks");
        if(!JsonNode.DeepEquals(prior,render)||link["id"]!.ToString()!=id||link["motion"]!.ToString()!=id||
           link["meaning"]!.GetValue<string>()!=meaning||track["action"]!.ToString()!=id||track["mode"]!.ToString()!="poses")return false;
        var frames=track["frames"]!.AsArray();
        if(frames.Count!=2||frames.Where((frame,i)=>frame!["keyPose"]!.ToString()!=keys[i]!["id"]!.ToString()||
            frame["picture"]!["id"] is null).Any())return false;
        foreach(double time in new[]{0d,duration/2,duration})
            _=NativeRigAssetPolicy.Rig("evaluate",candidate,JsonSerializer.Serialize(new{action=id,time,loop=false}));
        return true;
    }
    // Insert one complete in-between pose plus one frame
    // per mapped pose track. Removing those insertions must recover BOTH
    // confirmed documents, including all aliases, joints and old frame IDs.
    internal bool PictureKeyInsertion(RevisionJournal journal,string candidate,string pictures,string? editedJoint)
    {
        try
        {
            string source=journal.Get(Rig!).Value.GetString()!;
            var old=JsonNode.Parse(source)!;
            var edited=JsonNode.Parse(candidate)!;
            var (action,index)=edited["actions"]!.AsArray().Select((a,i)=>(a:a!,i))
                .Single(pair=>!JsonNode.DeepEquals(pair.a,old["actions"]![pair.i]));
            var previous=old["actions"]![index]!;
            var keys=action["keyPoses"]!.AsArray();
            var known=previous["keyPoses"]!.AsArray().Select(k=>k!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
            int at=Enumerable.Range(0,keys.Count).Single(i=>!known.Contains(keys[i]!["id"]!.ToString()));
            if(at==0||at==keys.Count-1)return false;
            string motion=previous["id"]!.ToString(),key=keys[at]!["id"]!.ToString();
            var deltas=action["deltas"]!.AsArray();
            var before=previous["deltas"]![at-1]!;
            double Duration(JsonNode? d)=>d!["duration"]!.GetValue<double>();
            double elapsed=deltas.Take(at).Sum(Duration);
            var pose=JsonNode.Parse(NativeRigAssetPolicy.Rig("evaluate",source,JsonSerializer.Serialize(new{action=motion,time=elapsed,loop=false})))!;
            if(pose["segment"]!.GetValue<int>()!=at-1||!SplitMatches(before,deltas[at-1]!,deltas[at]!))return false;
            // A local adjustment changes one transform of the new full pose.
            // Descendant world matrices follow it, but their authored locals
            // and every other key must still match the confirmed sample.
            bool found=false;
            foreach(var joint in pose["joints"]!.AsArray())
            {
                string id=joint!["id"]!.GetValue<string>();
                if(id==editedJoint){found=true;continue;}
                if(!JsonNode.DeepEquals(joint["local"],keys[at]!["transforms"]![id]))return false;
            }
            if(editedJoint is not null){
                if(!found)return false;
                // Also check composed transforms at the actual key time.
                _=NativeRigAssetPolicy.Rig("evaluate",candidate,JsonSerializer.Serialize(new{action=motion,time=elapsed,loop=false}));
            }
            keys.RemoveAt(at);deltas.RemoveAt(at);deltas[at-1]=before.DeepClone();
            if(!JsonNode.DeepEquals(old,edited))return false;
            var aliases=Resolve(journal)["actions"]!.AsArray().Where(a=>a!["motion"]?.ToString()==motion)
                .Select(a=>a!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
            var render=JsonNode.Parse(pictures)!;
            int inserted=0;
            foreach(var track in render["object"]!["pictureTracks"]!.AsArray())
            {
                if(track!["mode"]!.ToString()!="poses"||!aliases.Contains(track["action"]!.ToString()))continue;
                var frames=track["frames"]!.AsArray();
                if(frames[at]!["keyPose"]!.ToString()!=key||frames[at]!["picture"]!["id"] is null)return false;
                frames.RemoveAt(at);inserted++;
            }
            return inserted>0&&JsonNode.DeepEquals(render,JsonNode.Parse(journal.Get(Render).Value.GetString()!));
        }
        catch(Exception error)when(ExpectedError(error)||error is ArgumentOutOfRangeException){return false;}
    }
    // Check the subdivision against the same elapsed-time cubic used by
    // splitRigDelta. A different pair of valid curves could retime the clip.
    static bool SplitMatches(JsonNode original,JsonNode left,JsonNode right)
    {
        double duration=original["duration"]!.GetValue<double>(),first=left["duration"]!.GetValue<double>();
        if(first+right["duration"]!.GetValue<double>()!=duration)return false;
        static double Control(JsonNode d,int i)=>d["easing"]![i]!.GetValue<double>();
        double x=first/duration,lo=0,hi=1;
        for(int i=0;i<48;i++){
            double u=(lo+hi)/2,v=1-u;
            if(3*v*v*u*Control(original,0)+3*v*u*u*Control(original,2)+u*u*u<x)lo=u;else hi=u;
        }
        double t=(lo+hi)/2;
        double Mix(double a,double b)=>a+(b-a)*t;
        for(int i=0;i<2;i++){
            double p=Control(original,i),q=Control(original,i+2),a=Mix(0,p),b=Mix(p,q),c=Mix(q,1);
            double d=Mix(a,b),e=Mix(b,c),mid=Mix(d,e);
            if(mid<=0||mid>=1||Math.Abs(Control(left,i)-a/mid)>1e-9||Math.Abs(Control(left,i+2)-d/mid)>1e-9||
                Math.Abs(Control(right,i)-(e-mid)/(1-mid))>1e-9||Math.Abs(Control(right,i+2)-(c-mid)/(1-mid))>1e-9)return false;
        }
        return true;
    }
    public object JointUses(RevisionJournal journal)
    {
        var current=journal.Get(Rig!);
        return new {id=Rig!.ObjectId,version=current.Version,
            render=LayerJoints(journal.Get(Render).Value.GetString()!).Distinct().ToArray(),
            variant=Variants.Select(slot=>journal.Get(slot).Value.GetString()!).Where(text=>text.Length>0)
                .SelectMany(doc=>JsonNode.Parse(doc)!["boneOverrides"]!.AsObject().Select(pair=>pair.Key)).Distinct().ToArray(),
            parts=Parts is {} part?PartJoints(journal.Get(part).Value.GetString()!).Distinct().ToArray():[]};
    }
    // Read existing ambiguous labels by identity, but do not introduce a
    // new collision when adding or renaming a joint (v923 bone settings).
    static bool CompatibleNames(string previous,string candidate)
    {
        static Dictionary<string,string> Labels(string text)=>JsonNode.Parse(text)!["joints"]!.AsArray()
            .ToDictionary(j=>j!["id"]!.ToString(),j=>(j!["name"]??j["id"])!.ToString(),StringComparer.Ordinal);
        var before=Labels(previous);
        return Labels(candidate).GroupBy(pair=>pair.Value,StringComparer.Ordinal)
            .All(group=>group.Count()==1||group.All(pair=>before.GetValueOrDefault(pair.Key)==pair.Value));
    }
    public object[] JointIndex(RevisionJournal journal)=>Rig is {} rig?
        JsonNode.Parse(journal.Get(rig).Value.GetString()!)!["joints"]!.AsArray()
            .Select(j=>(object)new{id=j!["id"]!.ToString(),name=j["name"]?.ToString()}).ToArray():[];
    static bool PreservesJoints(string previous,string candidate,string render)
    {
        var before=JsonNode.Parse(previous)!["joints"]!.AsArray();
        var after=JsonNode.Parse(candidate)!["joints"]!.AsArray();
        var ids=after.Select(j=>j!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
        var removed=before.Where(j=>!ids.Contains(j!["id"]!.GetValue<string>())).ToArray();
        if(removed.Length==0)return true;
        if(removed.Any(j=>j!["parent"] is null))return false;
        var used=LayerJoints(render).ToHashSet(StringComparer.Ordinal);
        return !removed.Any(j=>used.Contains(j!["id"]!.GetValue<string>()));
    }
    static bool ValidOverlay(string source,string rig,string overlay)
    {
        try{_=NativeRigAssetPolicy.Variant(source,rig,overlay);return true;}
        catch(Exception e)when(ExpectedError(e)){return false;}
    }
    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state,WidgetLayouts? widgets)
    {
        if(RootReceipt(commit))return ValidRoot(commit,state);
        if(PartReceipt(commit))return ValidPart(commit,state);
        if(commit.Changes.Any(x=>x.Target.FieldId=="$declaration"&&IsRootClaim(x.Value)))return false;
        if(VariantReceipt(commit))
        {
            var change=commit.Changes[1];
            if(!Valid(VariantType,change.Value))return false;
            var sourceId=VariantSource(change.Value.GetString()!);
            if(sourceId==null)return false;
            if(sourceId!=Rig?.ObjectId)
                return siblings.SingleOrDefault(p=>p.Rig?.ObjectId==sourceId)?.ValidateCommit(commit,state,widgets)==true;
            return Owner!=null&&commit.Author is "writerA" or "owner"&&commit.WorkerOrigin is null&&
                change.Target.ObjectId==NewId(commit.Id)&&!IsVariant(change.Target)&&
                !state.Keys.Any(t=>string.Equals(change.Target.ObjectId,t.ObjectId,StringComparison.OrdinalIgnoreCase))&&
                Valid(VariantType,change.Value)&&change.Value.GetString() is {Length:>0} text&&
                SupportedOverlay(Rig!.ObjectId,state[Rig].Value.GetString()!,text)&&VariantName(text)!=null;
        }
        if(siblings.Any(pair=>!pair.ValidateCommit(commit,state,widgets)))return false;
        // A new native declaration can never be replayed as a detached
        // document or marker. Other normal schema/object fields still apply.
        if(commit.Changes.Any(c=>c.Target.FieldId=="$declaration"&&VariantClaim(c.Value)))return false;
        if(registryOwner!=null)return true; // all registered pairs checked above
        // Existing configuration cannot replace a captured pack namespace.
        // Protect the admitted pair’s declaration identity/ancestry here.
        if (commit.Changes.Any(change => change.Target.ObjectId is var id && (id == Rig?.ObjectId || id == Render.ObjectId || id == Parts?.ObjectId || FindVariant(id)!=null) && change.Target.FieldId != Field)) return false;
        if(commit.Changes.Any(c=>c.Target==Parts)&&commit.Changes.Count()!=1)return false;
        // Revalidate the final document for a new link and for a source
        // cleared under an existing link. No per-Save project traversal.
        if(commit.Changes.Any(c=>c.Target==Render||c.Target.FieldId=="SourceImage"&&widgets?.IsSprite(c.Target.ObjectId)==true)){
            JsonElement Value(RevisionTarget t)=>commit.Changes.SingleOrDefault(c=>c.Target==t)?.Value??state[t].Value;
            if(!ValidSprites(Value(Render).GetString()!,widgets,Value))return false;
        }
        // Check both directions against the journal, including replay and undo.
        foreach(var slot in Variants.Where(v=>commit.Changes.Any(c=>c.Target==v||c.Target==Rig)))
        {
            if(commit.Changes.Any(c=>c.Target==slot)&&commit.Changes.Count()!=1)return false;
            if(!SupportedOverlay(Rig!.ObjectId,Text(Rig),Text(slot)))return false;
        }
        if (!commit.Changes.Any(change => change.Target == Rig || change.Target == Render || change.Target==Parts || IsVariant(change.Target))) return true;
        string Text(RevisionTarget target) => (commit.Changes.SingleOrDefault(c => c.Target == target)?.Value ?? state[target].Value).GetString()!;
        if(Rig is {} source&&commit.Changes.Any(c=>c.Target==source))
        {
            try
            {
                string candidate=Text(source);
                if(!FitsJoints(candidate,JointLimit))return false;
                if((NativeId!=null||Multiple||latePart)&&OwnerKey(candidate,"id")!=(NativeId??OwnerKey(rigValue!,"id")))return false;
                if(!ActionPlayback&&HasPlayback(candidate)||!TracksEnabled&&HasTracks(candidate)||!PlaybackEndEnabled&&HasPlaybackEnd(candidate)||!JointNamesEnabled&&HasJointNames(candidate))return false;
                if(JointNamesEnabled&&!CompatibleNames(state[source].Value.GetString()!,candidate))return false;
                if(!PreservesJoints(state[source].Value.GetString()!,candidate,Text(Render)))return false;
            }
            catch(Exception e)when(ExpectedError(e)){return false;}
        }
        if(Parts is {} parts)
        {
            try{
                var plan=NativeRigAssetPolicy.Plan(Text(parts),Text(Rig!));
                if(HasSkin(Text(parts))&&!AcceptsSkin(Text(parts)))return false;
                foreach(var row in JsonNode.Parse(plan)!.AsArray()){
                    if(!LayerTransforms&&row!["transform"] is not null)return false;
                    if(row!["targetBone"] is {} target&&(!BindTargets||
                       target.ToString()!=Rig!.ObjectId&&(FindVariant(target.ToString()) is not {} selected||Text(selected).Length==0)))return false;
                }
            }
            catch(Exception e)when(ExpectedError(e)){return false;}
        }
        string render=Text(Render);
        return (PicturesEnabled||!HasPictures(render))&&Compatible(Rig is { } rig?Text(rig):null,render);
    }
    public string[] Joints(RevisionJournal journal)=>Rig is { } rig&&MeshEnabled?
        JsonNode.Parse(journal.Get(rig).Value.GetString()!)!["joints"]!.AsArray().Select(j=>j!["id"]!.GetValue<string>()).ToArray():[];
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Attachment(string Id,string Hash,string Joint,long RigVersion,JsonElement? Transform=null,long? PartVersion=null,string? TargetBone=null,long? VariantVersion=null);
    public object VariantChoice(RevisionJournal journal,RevisionTarget slot)
    {
        var source=journal.Get(slot);
        var text=source.Value.GetString()!;
        return new{id=slot.ObjectId,source=Rig!.ObjectId,source.Version,ready=text.Length!=0,name=VariantName(text)};
    }
    public bool CurrentTargets(RevisionJournal journal,string doc,long legacy,Dictionary<string,long>? versions)
    {
        if(OnlyVariant is {} single&&versions==null)return journal.Get(single).Version==legacy;
        foreach(var row in JsonNode.Parse(NativeRigAssetPolicy.Plan(doc,""))!.AsArray())
            if(row!["targetBone"]?.GetValue<string>() is {} id&&id!=Rig!.ObjectId&&
                (FindVariant(id) is not {} slot||versions?.GetValueOrDefault(id)!=journal.Get(slot).Version))return false;
        return true;
    }
    // Use the very same single-layer resolver as independent approved builds.
    public object CompareBind(RevisionJournal journal,Attachment mesh,string geometry)
    {
        var r=journal.Get(Rig!);
        bool original=mesh.TargetBone==Rig!.ObjectId;
        var slot=original?OnlyVariant:FindVariant(mesh.TargetBone);
        var v=slot==null?null:journal.Get(slot);
        if(mesh.PartVersion!=journal.Get(Parts!).Version||mesh.RigVersion!=r.Version||mesh.VariantVersion!=v?.Version)
            throw new ArgumentException("뼈대·변형·Part가 변경되었습니다. 확정 목록을 다시 불러오세요.");
        bool ready=v?.Value.GetString() is {Length:>0};
        if(!original&&!ready)
            throw new ArgumentException("현재 프로젝트의 확정 뼈대 또는 저장된 변형만 선택할 수 있습니다.");
        if(!Joints(journal).Contains(mesh.Joint,StringComparer.Ordinal))
            throw new ArgumentException("원본에 없는 관절입니다. 이름 대신 연결할 관절을 다시 선택하세요.");
        string rig=r.Value.GetString()!,sources=JsonSerializer.Serialize(new Dictionary<string,string>{{mesh.Id,geometry}});
        JsonNode Sample(string target){
            var layer=new JsonObject{["id"]="Preview",["joint"]=mesh.Joint,["targetBone"]=target,
                ["mesh"]=new JsonObject{["id"]=mesh.Id,["hash"]=mesh.Hash}};
            if(mesh.Transform is {} offset)layer["transform"]=JsonNode.Parse(offset.GetRawText());
            var doc=JsonSerializer.Serialize(new{schemaVersion=1,rig=JsonNode.Parse(rig)!["id"]!.ToString(),
                parts=new[]{new{id="Preview",name="Preview",parent=(string?)null,layers=new[]{layer}}}});
            return JsonNode.Parse(NativeRigAssetPolicy.BindLayer(Rig.ObjectId,rig,(slot??Variants.First()).ObjectId,v?.Value.GetString()??"",doc,"Preview",sources))!;
        }
        return new{original=Sample(Rig.ObjectId),variant=ready?Sample(slot!.ObjectId):null};
    }
    // A single transformed preview goes through the same native assembly as
    // the complete document, including OBJ byte verification and bounds.
    JsonNode PreviewLayer(string geometry,JsonNode pose,Attachment mesh)
    {
        string sampled=pose.ToJsonString();
        if(mesh.Transform is not {} transform)
            return JsonNode.Parse(NativeRigAssetPolicy.Attach(geometry.TrimStart('\uFEFF'),sampled,mesh.Joint))!;
        if(!LayerTransforms)throw new ArgumentException("This pack cannot transform a layer");
        var layer=new{id="Preview",joint=mesh.Joint,mesh=new{id=mesh.Id,hash=mesh.Hash},transform};
        var part=new{id="Preview",name="Preview",parent=(string?)null,layers=new[]{layer}};
        var doc=JsonSerializer.Serialize(new{schemaVersion=1,rig=pose["rig"]!.ToString(),parts=new[]{part}});
        string files=JsonSerializer.Serialize(new Dictionary<string,string>{{mesh.Id,geometry}});
        var result=JsonNode.Parse(NativeRigAssetPolicy.Assemble(doc,sampled,files))!.AsObject();
        result.Remove("groups");result["joint"]=mesh.Joint;
        return result;
    }
    // A Motion view may pick only an existing layer. Its joint and OBJ
    // identity always come from the committed Part plan, never the client.
    internal sealed record MotionLayer(string Layer,long PartVersion,
        string? TargetBone=null,long? RigVersion=null,long? VariantVersion=null,string? PartId=null,bool All=false);
    internal sealed record PreviewRequest(string Id, string Action, double Time, string Plane, bool Loop,
        Attachment? Mesh=null,bool Parts=false,MotionLayer? MotionMesh=null,bool LocalBasis=false);
    internal object MotionChoices(RevisionJournal journal)
    {
        var part=journal.Get(Parts!);
        string doc=part.Value.GetString()!;
        var names=JsonNode.Parse(doc)!["parts"]!.AsArray().ToDictionary(x=>x!["id"]!.ToString(),x=>x!["name"]!.ToString());
        var layers=JsonNode.Parse(NativeRigAssetPolicy.Plan(doc,journal.Get(Rig!).Value.GetString()!))!.AsArray();
        foreach(var row in layers)row!["name"]=row["skin"]!=null?"모델 스킨":names[row["part"]!.ToString()];
        return new{id=Parts!.ObjectId,part.Version,layers};
    }
    JsonNode Resolve(RevisionJournal journal)
    {
        string render=journal.Get(Render).Value.GetString()!;
        return Rig is { } rig?JsonNode.Parse(NativeRigAssetPolicy.Compose(journal.Get(rig).Value.GetString()!,render))!["resolved"]!:
            JsonNode.Parse(NativeRigAssetPolicy.Render("resolve",render,"{}"))!;
    }
    static object[] ActionChoices(JsonNode resolved,JsonNode? rig)
    {
        return resolved["actions"]!.AsArray().Select(action=>
        {
            string? motion=action!["motion"]?.GetValue<string>();
            var source=motion is null?null:rig?["actions"]?.AsArray().Single(a=>a!["id"]!.ToString()==motion);
            double time=0;var poses=new List<object>();
            if(source is not null)
            {
                var keys=source["keyPoses"]!.AsArray();var deltas=source["deltas"]!.AsArray();
                for(int i=0;i<keys.Count;i++){poses.Add(new{id=keys[i]!["id"]!.ToString(),time});if(i<deltas.Count)time+=deltas[i]!["duration"]!.GetValue<double>();}
            }
            return (object)new{id=action["id"]!.ToString(),meaning=action["meaning"]!.ToString(),motion,keyPoses=poses.ToArray(),duration=source?["duration"]?.GetValue<double>()??time};
        }).ToArray();
    }
    public object Choices(RevisionJournal journal)
    {
        var resolved=Resolve(journal);
        return new{revision=journal.Revision,actions=ActionChoices(resolved,Rig is { } rig?JsonNode.Parse(journal.Get(rig).Value.GetString()!):null)};
    }
    public object Preview(RevisionJournal journal,PreviewRequest request,string? geometry=null,Func<string,bool>? canResolve=null,
        Func<Attachment,string>? readMotionMesh=null,Func<PictureRef[],string>? readSkin=null)
    {
        if((request.Parts?Parts is null||request.Id!=Parts.ObjectId||request.Mesh is not null:request.Id!=Rig?.ObjectId&&request.Id!=Render.ObjectId)||request.Action is not {Length:<=64}||
            request.Plane is not ("front" or "side" or "top")||!double.IsFinite(request.Time)||request.Time<0||request.Time>3600)
            throw new ArgumentException("Bounded confirmed motion/picture preview required");
        var render=journal.Get(Render);
        RevisionValue? rig=Rig is { } rigTarget?journal.Get(rigTarget):null;
        string definition=render.Value.GetString()!;
        JsonNode? rigModel=rig is null?null:JsonNode.Parse(rig.Value.GetString()!);
        var resolved=Resolve(journal);
        var actions=resolved["actions"]!.AsArray();
        var chosen=request.Action.Length==0?
            (request.Parts||request.Id==Rig?.ObjectId?actions.FirstOrDefault(a=>a!["motion"] is not null):actions.FirstOrDefault()):
            actions.SingleOrDefault(a=>a!["id"]!.ToString()==request.Action);
        if(chosen is null&&request.Action.Length!=0)throw new ArgumentException("Unknown resolved Action");
        string action=chosen?["id"]?.ToString()??"",motion=chosen?["motion"]?.ToString()??"";
        JsonNode? pose=null,projection=null,picture=null;
        string? keyPose=null;double at=request.Time;
        if(motion.Length>0)
        {
            if(rig is null)throw new ArgumentException("Motion requires the admitted Rig");
            string sampled=NativeRigAssetPolicy.Rig("evaluate",rig.Value.GetString()!,JsonSerializer.Serialize(new{action=motion,time=request.Time,loop=request.Loop}));
            pose=JsonNode.Parse(sampled)!;projection=JsonNode.Parse(NativeRigAssetPolicy.Rig("project",sampled,JsonSerializer.Serialize(new{plane=request.Plane})));
            at=pose["time"]!.GetValue<double>();
            // Exact authored native timeline: held image of the starting
            // KeyPose until the next authored boundary; nonloop end uses last.
            var model=rigModel!["actions"]!.AsArray().Single(a=>a!["id"]!.ToString()==motion)!;
            var keys=model["keyPoses"]!.AsArray();
            int segment=pose["segment"]!.GetValue<int>();
            int index=at==pose["duration"]!.GetValue<double>()?keys.Count-1:segment;
            // At a segment boundary the native sampler may report the
            // previous segment with fraction 1; use that exact ending key.
            double boundary=0;var deltas=model["deltas"]!.AsArray();
            for(int i=0;i<=segment;i++)boundary+=deltas[i]!["duration"]!.GetValue<double>();
            if(index<keys.Count-1&&at>=boundary)index++;
            keyPose=keys[index]!["id"]!.ToString();
        }
        JsonArray? localPictures=null;
        if(PicturesEnabled)
        {
            var track=resolved["pictureTracks"]?.AsArray().SingleOrDefault(t=>t!["action"]!.ToString()==action);
            var args=new JsonObject{["action"]=action,["time"]=at,["loop"]=request.Loop};
            if(track?["mode"]?.ToString()=="poses")args["keyPose"]=keyPose??throw new ArgumentException("Exact native sampled KeyPose required");
            picture=JsonNode.Parse(NativeRigAssetPolicy.Render("picture",definition,args.ToJsonString()));
            // Only the already-readable Render Action, with the same sprite checks.
            // Never accept draft transforms, attachment IDs or file names here.
            if(request.LocalBasis&&request.Id==Rig?.ObjectId&&track?["mode"]?.ToString()=="poses"){
                localPictures=new JsonArray();
                foreach(var item in track["frames"]!.AsArray()){
                    var copy=item!.DeepClone();
                    ResolveSprite(copy);
                    localPictures.Add(copy);
                }
            }
            ResolveSprite(picture);
            void ResolveSprite(JsonNode? picture){
                if(picture?["picture"]?["sprite"] is not {} link)return;
                if(canResolve?.Invoke(link.ToString())!=true){picture["picture"]=null;return;}
                var id=link.ToString();
                JsonElement Get(string name)=>journal.Get(new(id,name)).Value;
                picture["sprite"]=id;
                picture["pixelsPerUnit"]=journal.Contains(new(id,"PixelsPerUnit"))?WidgetLayouts.Density(Get("PixelsPerUnit")):100d;
                picture["picture"]=JsonNode.Parse(Get("SourceImage").GetString()!);
                picture["region"]=new JsonArray(new[]{"X","Y","Width","Height","PivotX","PivotY"}.Select(k=>(JsonNode)JsonValue.Create(Get(k).GetInt32())!).ToArray());
            }
        }
        JsonNode? attachment=null;
        if(request.Mesh is { } mesh)
        {
            if(!MeshEnabled||geometry is null||rig is null||pose is null||request.Id!=Rig?.ObjectId||mesh.RigVersion!=rig.Version)
                throw new ArgumentException("Reload the confirmed Rig");
            if(mesh.PartVersion is {} expected&&(Parts is null||journal.Get(Parts).Version!=expected))
                throw new ArgumentException("Reload the Part list");
            attachment=PreviewLayer(geometry,pose,mesh);
        }
        JsonNode? motionAttachment=null;
        if(request.MotionMesh is {} selected)
        {
            if(readMotionMesh is null||request.Parts||Parts is null||pose is null||rig is null||
                request.Id!=Rig?.ObjectId||selected.Layer is not {Length:>0 and <=64})
                throw new ArgumentException("A confirmed Motion and Part layer are required");
            var part=journal.Get(Parts);
            if(((Multiple||NativeId!=null||latePart||selected.PartId!=null)&&selected.PartId!=Parts.ObjectId)||part.Version!=selected.PartVersion)throw new ArgumentException("Reload the Part list");
            string sampled=pose.ToJsonString();
            var plan=JsonNode.Parse(NativeRigAssetPolicy.Plan(part.Value.GetString()!,sampled))!.AsArray();
            var layer=plan.Single(x=>x!["layer"]!.ToString()==selected.Layer)!;
            // Bind targets constrain layer identity. Motion keys already supply the
            // full local pose, exactly as in MeshAuthoring.Assemble.
            var target=layer["targetBone"]?.GetValue<string>();
            if(target!=selected.TargetBone||target!=null&&(!BindTargets||selected.RigVersion!=rig.Version))
                throw new ArgumentException("Reload the Motion target");
            if(target!=null&&target!=Rig.ObjectId)
            {
                var slot=FindVariant(target)??throw new ArgumentException("Unknown Motion target");
                var snapshot=journal.Get(slot);
                if(selected.VariantVersion!=snapshot.Version||string.IsNullOrEmpty(snapshot.Value.GetString()))
                    throw new ArgumentException("Reload the confirmed variant");
            }
            else if(selected.VariantVersion!=null)throw new ArgumentException("Unexpected variant");
            // A composite must be the exact full document at a single target.
            // Assemble owns ordering, transforms, byte verification and geometry limits.
            if(selected.All){
                if(readSkin==null||selected.RigVersion!=rig.Version||selected.PartId!=Parts.ObjectId||
                   plan.Count<2||plan[0]!=layer||plan.Any(p=>p!["skin"]!=null||p["targetBone"]?.ToString()!=target))
                    throw new ArgumentException("Reload matching layers");
                string document=part.Value.GetString()!;
                motionAttachment=JsonNode.Parse(NativeRigAssetPolicy.Assemble(document,sampled,readSkin(PartRefs(document))));
            }else if(layer["skin"]!=null){
                if(!SkinEnabled||readSkin==null||selected.RigVersion!=rig.Version||selected.PartId!=Parts.ObjectId)
                    throw new ArgumentException("Reload the skin binding");
                var document=part.Value.GetString()!;
                var locals=request.LocalBasis?new List<object>():null;
                motionAttachment=JsonNode.Parse(NativeRigAssetPolicy.Assemble(document,sampled,readSkin(PartRefs(document)),
                    locals==null?null:(index,bone,w,x,y,z)=>locals.Add(new{index,bone,w,x,y,z})))!;
                if(locals!=null){
                    var skin=layer["skin"]!;
                    if(skin["joint"] is {} anchor)motionAttachment["attachmentJoint"]=anchor.ToString();
                    else{
                        motionAttachment["localInfluences"]=JsonSerializer.SerializeToNode(locals);
                        if(skin["transform"] is {} transform)
                            motionAttachment["modelMatrix"]=JsonSerializer.SerializeToNode(NativeRigAssetPolicy.ModelMatrix(
                                JsonSerializer.SerializeToElement(transform),new double[]{1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1}));
                    }
                }
            }else{
            var binding=new Attachment(layer["id"]!.ToString(),layer["hash"]!.ToString(),layer["joint"]!.ToString(),rig.Version);
            if(layer["transform"] is {} transform)binding=binding with{Transform=JsonSerializer.SerializeToElement(transform)};
            motionAttachment=PreviewLayer(readMotionMesh(binding),pose,binding);
            }
        }
        long? partVersion=null; PictureRef[]? partSources=null;
        Dictionary<string,JsonNode?>? projections=null;
        if(request.Parts)
        {
            if(geometry is null||pose is null)throw new ArgumentException("Confirmed Rig action required");
            var part=journal.Get(Parts!);
            string doc=part.Value.GetString()!,sample=pose.ToJsonString();
            partVersion=part.Version;partSources=PartRefs(doc);
            attachment=JsonNode.Parse(NativeRigAssetPolicy.Assemble(doc,sample,geometry));
            projections=new[]{"front","side","top"}.ToDictionary(plane=>plane,plane=>
                JsonNode.Parse(NativeRigAssetPolicy.Rig("project",sample,JsonSerializer.Serialize(new{plane}))));
        }
        // A render Action can share its Motion with another picture track.
        // The native Compose contract requires all mapped keys in exact order.
        bool poseTrackBound=motion.Length>0&&resolved["pictureTracks"]?.AsArray().Any(track=>
            track!["mode"]!.ToString()=="poses"&&actions.Any(a=>a!["motion"]?.ToString()==motion&&
                a["id"]!.ToString()==track["action"]!.ToString()))==true;
        return new{revision=journal.Revision,poseTrackBound,partVersion,partSources,projections,rigVersion=rig?.Version,renderVersion=render.Version,action,projected=projection,pose,attachment,
            motionAttachment,request.MotionMesh,keyPose,picture,localPictures,layers=resolved["layers"]!.DeepClone(),actions=ActionChoices(resolved,rigModel)};
    }
    static readonly Regex Tokens = new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]", RegexOptions.CultureInvariant);
    // The same native parser verifies the exact local metadata literal in
    // the private explicit Build reconstruction. Never writes source roots.
    public void MaterializeDeclarations(string manifest,Dictionary<string,byte[]> files)
    {
        if(!CreatedVariants.Any()&&!NewDocuments().Any())return;
        var before=files[manifest];
        string text=LegacyRead.Decode(before);
        var project=new Parser(text,manifest).ParseManifest();
        if(project.Namespace!=RootOwner||CreatedVariants.Any()&&!project.Dependencies.ContainsKey(VariantPack))
            throw new InvalidDataException("Project native asset owner changed");
        foreach(var (target,type) in NewDocuments().Concat(CreatedVariants.Select(t=>(t,VariantType))).OrderBy(t=>t.Item1.ObjectId,StringComparer.Ordinal))
        {
            string name=target.ObjectId.Split("::")[1],file=ObjectCreationSpec.FileName(name);
            string path=Path.Combine(Path.GetDirectoryName(manifest)!,file);
            if(project.Elements.ContainsKey(name)||files.ContainsKey(path))throw new InvalidDataException("Native asset collides with a captured declaration");
            string parent=type switch{RigType=>RigPack+"::RigDocument",RenderType=>RenderPack+"::RenderDefinitionDocument",
                PartType=>MeshPack+"::PartDocument",_=>VariantPack+"::VariantDocument"};
            if(!project.Dependencies.ContainsKey(PackPaths.Namespace(parent)))throw new InvalidDataException("Missing native pack");
            string source=$"object {target.ObjectId} extends {parent} {{ value document = \"\"; }}";
            byte[] bytes=LegacyRead.Encode(source,false);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name} object {JsonSerializer.Serialize(file)};");
            text=LegacyDirectDataEdit.InsertStatement(text,$"always {target.ObjectId};");
        }
        var result=LegacyRead.Encode(text,LegacyRead.HasBom(before));
        File.WriteAllBytes(manifest,result);files[manifest]=result;
    }
    public static void Materialize(LegacyRead read, RevisionTarget target, string type, JsonElement value, Dictionary<string, byte[]> files)
    {
        var registry = read.Registry ?? throw new InvalidDataException("Build registry required");
        var prior = registry.Get(target.ObjectId, "object");
        string expectedParent = type==VariantType?VariantPack+"::VariantDocument":type == RigType ? RigPack + "::RigDocument" : type==PartType?MeshPack+"::PartDocument":RenderPack + "::RenderDefinitionDocument";
        if (target.FieldId != Field || PackPaths.Namespace(prior.Id) != registry.Project.Namespace || prior.Parent != expectedParent ||
            !prior.Values.TryGetValue(Field, out var old) || old.Origin != prior.Id || !Valid(type, value) || !files.TryGetValue(prior.Loc.File, out var bytes))
            throw new InvalidDataException("Exact local native document required");
        string text = LegacyRead.Decode(bytes);
        var tokens = Tokens.Matches(text).Where(token => !token.Value.StartsWith("//", StringComparison.Ordinal)).ToArray();
        var matches = Enumerable.Range(1, Math.Max(0, tokens.Length - 5)).Where(i => (tokens[i - 1].Value is "{" or ";") &&
            tokens[i].Value == "value" && tokens[i + 1].Value == Field && tokens[i + 2].Value == "=" && tokens[i + 4].Value == ";").ToArray();
        if (matches is not [var index]) throw new InvalidDataException("Unique native document literal required");
        var literal = tokens[index + 3];
        if (JsonSerializer.Deserialize<string>(literal.Value) != old.Value.GetString()) throw new InvalidDataException("Native document literal changed");
        string edited = text[..literal.Index] + JsonSerializer.Serialize(value.GetString()) + text[(literal.Index + literal.Length)..];
        var parsed = new Parser(edited, prior.Loc.File).ParseElement();
        if (parsed.Id != prior.Id || parsed.Parent != prior.Parent || !JsonElement.DeepEquals(parsed.Values[Field].Value, value))
            throw new InvalidDataException("Reconstructed native document differs");
        byte[] result = LegacyRead.Encode(edited, LegacyRead.HasBom(bytes));
        File.WriteAllBytes(prior.Loc.File, result); files[prior.Loc.File] = result;
    }
}
