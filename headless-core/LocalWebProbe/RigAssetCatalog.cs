using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Adapter for the actual native legacy RigDocument/RenderDefinitionDocument
// pair. The JSON strings remain native metadata, not an invented Sprite
// schema. Each document is one atomic semantic target; no array index
// is advertised as a stable subtarget.
internal sealed class RigAssetCatalog
{
    public const string RigType = "rig-document", RenderType = "render-document", Field = "document";
    const string RigPack = "Confectory.RigMotion", RenderPack = "Confectory.RenderAuthoring";
    const int MaxDocument = 65536; // bounded journal/UI transport subset of native 131072 chars
    public RevisionTarget? Rig { get; }
    public bool PicturesEnabled {get;}
    public RevisionTarget Render { get; }
    readonly string? rigValue;
    readonly string renderValue;
    RigAssetCatalog(string? rig, string render, string? r, string d,bool pictures)
    { Rig = rig is null?null:new(rig, Field); Render = new(render, Field); rigValue = r; renderValue = d;PicturesEnabled=pictures; }
    public static bool IsType(string type) => type is RigType or RenderType;
    static bool ExpectedError(Exception e) => e is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException or NullReferenceException or KeyNotFoundException or IndexOutOfRangeException;
    public static bool Valid(string type, JsonElement value)
    {
        if (!IsType(type) || value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= MaxDocument } text) return false;
        try { _ = type == RigType ? NativeRigAssetPolicy.Rig("validate", text, "{}") : NativeRigAssetPolicy.Render("validate", text, "{}"); return true; }
        catch (Exception e) when (ExpectedError(e)) { return false; }
    }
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
    static bool ExactPack(ReconstructionInputs input, string path, string folder,out bool legacy)
    {
        legacy=false;
        string prefix = "NativeRig." + folder + ".";
        string dir = Path.GetDirectoryName(path)?.Replace('\\', '/') ?? "";
        var assembly = typeof(RigAssetCatalog).Assembly;
        var names = assembly.GetManifestResourceNames().Where(name => name.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (names.Length == 0) return false;
        foreach (string name in names)
        {
            string file = dir.Length == 0 ? name[prefix.Length..] : dir + "/" + name[prefix.Length..];
            if (!input.Files.TryGetValue(file, out var bytes)) return false;
            using var stream = assembly.GetManifestResourceStream(name)!; using var output = new MemoryStream(); stream.CopyTo(output);
            if (!bytes.AsSpan().SequenceEqual(output.ToArray()))
            {
                // Exact previous 0.1 Command implementation (LF / CRLF),
                // retained for opening pre-picture captured project stores.
                string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).ToLowerInvariant();
                if(folder!="render-authoring"||name[prefix.Length..]!="Command.csbody")return false;
                // Prior picture-capable Command (before standalone raster conversion).
                if(hash is "6486e310576c555189b29ed822243c0694721eb3f6e272b78c61c32da77cc09c" or
                    "08f87637cb1b3b89b47e42293388b83e94968840108f1ba25b7cd8e35da4fa24")continue;
                if(hash is not ("d0a5028ce8754d74d8fa2d913a1f4019b8a218bd78f717842ef03dcd49feac81" or "d3b3d376915a0224b0c6c728bd2d4c740e907ce882cdd95176efd9174cf6b6d9"))
                    return false;
                legacy=true;
            }
        }
        return true;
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
        if(dp.Manifest is null||!local.Manifest.Dependencies.ContainsKey(RenderPack)||!ExactPack(input,dp.Path,"render-authoring",out bool legacy))return null;
        bool hasRig=rp.Manifest is not null&&local.Manifest.Dependencies.ContainsKey(RigPack);
        if(hasRig&&!ExactPack(input,rp.Path,"rig-motion",out _))return null;
        var all = manifests.SelectMany(row => row.Manifest.Elements.Values.Select(locator => input.CatalogDeclaration(row.Path, locator))).ToArray();
        // A project selecting a different provider for these public functions
        // is not the exact native policy preview supported here.
        if (all.SelectMany(e => e.Provides)
            .Any(pair => PackPaths.Namespace(pair.Key) is RigPack or RenderPack && pair.Value.Id != pair.Key + "Body")) return null;
        var own = all.Where(e => PackPaths.Namespace(e.Id) == local.Manifest.Namespace && e.Kind == "object").ToArray();
        // One explicit local pair of the existing native direct declaration
        // shape. Multiple ambiguous Rig IDs or changed provider packs are
        // left unprojected, not guessed.
        Element[] Pick(string parent)
        {
            var matching = own.Where(e => e.Parent == parent).ToArray();
            if (matching.Length != 1) return [];
            return matching.Where(e => e.Values.Count == 1 && e.Values.ContainsKey(Field) &&
            e.Data.Count == 0 && e.Fields.Count == 0 && e.Uses.Count == 0 && e.Contains.Count == 0 && e.Modules.Count == 0 && e.Includes.Count == 0 && e.Provides.Count == 0 &&
            !all.Any(other => other.Parent == e.Id)).ToArray();
        }
        if(Pick(RenderPack+"::RenderDefinitionDocument") is not [var render])return null;
        var rigs=Pick(RigPack+"::RigDocument");
        int rigCount=own.Count(e=>e.Parent==RigPack+"::RigDocument");
        if(rigCount>0&&(!hasRig||rigs.Length!=1)||legacy&&rigs.Length!=1)return null;
        var rig=rigs.SingleOrDefault();
        var d=render.Values[Field].Value;
        string? r=null;
        if(rig is not null)
        {
            var value=rig.Values[Field].Value;
            if(!Valid(RigType,value))return null;r=value.GetString()!;
        }
        if(!Valid(RenderType,d)||!Compatible(r,d.GetString()!))return null;
        if(legacy&&HasPictures(d.GetString()!))return null;
        return new(rig?.Id,render.Id,r,d.GetString()!,!legacy);
    }
    public (RevisionTarget Target, TargetProjectField Field)[] Fields()=>
        Rig is { } rig?[(rig,new(Field,RigType,true,JsonSerializer.SerializeToElement(rigValue))),(Render,new(Field,RenderType,true,JsonSerializer.SerializeToElement(renderValue)))]:
        [(Render,new(Field,RenderType,true,JsonSerializer.SerializeToElement(renderValue)))];
    internal sealed record PictureRef(string Id,string Hash);
    public static bool HasPictures(string text)
    {
        var obj=JsonNode.Parse(text)!["object"]!.AsObject();
        return obj["picture"] is not null||obj["pictureTracks"] is not null;
    }
    public static PictureRef[] References(string text)
    {
        var obj=JsonNode.Parse(text)!["object"]!.AsObject();
        var refs=new List<PictureRef>();
        void Add(JsonNode? value){if(value is not null)refs.Add(new(value["id"]!.ToString(),value["hash"]!.ToString()));}
        Add(obj["picture"]);
        if(obj["pictureTracks"] is JsonArray tracks)foreach(var track in tracks)foreach(var frame in track!["frames"]!.AsArray())Add(frame!["picture"]);
        return refs.Distinct().ToArray();
    }
    public PictureRef[] References(RevisionJournal journal)=>References(journal.Get(Render).Value.GetString()!);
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
    public bool ValidateCommit(RevisionCommit commit, IReadOnlyDictionary<RevisionTarget, RevisionValue> state)
    {
        // Existing configuration cannot replace a captured pack namespace.
        // Protect the admitted pair’s declaration identity/ancestry here.
        if (commit.Changes.Any(change => change.Target.ObjectId is var id && (id == Rig?.ObjectId || id == Render.ObjectId) && change.Target.FieldId != Field)) return false;
        if (!commit.Changes.Any(change => change.Target == Rig || change.Target == Render)) return true;
        string Text(RevisionTarget target) => (commit.Changes.SingleOrDefault(c => c.Target == target)?.Value ?? state[target].Value).GetString()!;
        string render=Text(Render);
        return (PicturesEnabled||!HasPictures(render))&&Compatible(Rig is { } rig?Text(rig):null,render);
    }
    internal sealed record PreviewRequest(string Id, string Action, double Time, string Plane, bool Loop);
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
            return (object)new{id=action["id"]!.ToString(),meaning=action["meaning"]!.ToString(),motion,keyPoses=poses.ToArray(),duration=time};
        }).ToArray();
    }
    public object Choices(RevisionJournal journal)
    {
        var resolved=Resolve(journal);
        return new{revision=journal.Revision,actions=ActionChoices(resolved,Rig is { } rig?JsonNode.Parse(journal.Get(rig).Value.GetString()!):null)};
    }
    public object Preview(RevisionJournal journal,PreviewRequest request)
    {
        if(request.Id!=Rig?.ObjectId&&request.Id!=Render.ObjectId||request.Action is not {Length:<=64}||
            request.Plane is not ("front" or "side" or "top")||!double.IsFinite(request.Time)||request.Time<0||request.Time>3600)
            throw new ArgumentException("Bounded confirmed motion/picture preview required");
        var render=journal.Get(Render);
        RevisionValue? rig=Rig is { } rigTarget?journal.Get(rigTarget):null;
        string definition=render.Value.GetString()!;
        JsonNode? rigModel=rig is null?null:JsonNode.Parse(rig.Value.GetString()!);
        var resolved=Resolve(journal);
        var actions=resolved["actions"]!.AsArray();
        var chosen=request.Action.Length==0?
            (request.Id==Rig?.ObjectId?actions.FirstOrDefault(a=>a!["motion"] is not null):actions.FirstOrDefault()):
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
        if(PicturesEnabled)
        {
            var track=resolved["pictureTracks"]?.AsArray().SingleOrDefault(t=>t!["action"]!.ToString()==action);
            var args=new JsonObject{["action"]=action,["time"]=at,["loop"]=request.Loop};
            if(track?["mode"]?.ToString()=="poses")args["keyPose"]=keyPose??throw new ArgumentException("Exact native sampled KeyPose required");
            picture=JsonNode.Parse(NativeRigAssetPolicy.Render("picture",definition,args.ToJsonString()));
        }
        return new{revision=journal.Revision,rigVersion=rig?.Version,renderVersion=render.Version,action,projected=projection,pose,
            keyPose,picture,layers=resolved["layers"]!.DeepClone(),actions=ActionChoices(resolved,rigModel)};
    }
    static readonly Regex Tokens = new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]", RegexOptions.CultureInvariant);
    // The same native parser verifies the exact local metadata literal in
    // the private explicit Build reconstruction. Never writes source roots.
    public static void Materialize(LegacyRead read, RevisionTarget target, string type, JsonElement value, Dictionary<string, byte[]> files)
    {
        var registry = read.Registry ?? throw new InvalidDataException("Build registry required");
        var prior = registry.Get(target.ObjectId, "object");
        string expectedParent = type == RigType ? RigPack + "::RigDocument" : RenderPack + "::RenderDefinitionDocument";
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
