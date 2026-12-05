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
    public RevisionTarget Rig { get; }
    public RevisionTarget Render { get; }
    readonly string rigValue, renderValue;
    RigAssetCatalog(string rig, string render, string r, string d)
    { Rig = new(rig, Field); Render = new(render, Field); rigValue = r; renderValue = d; }
    public static bool IsType(string type) => type is RigType or RenderType;
    static bool ExpectedError(Exception e) => e is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException or NullReferenceException or KeyNotFoundException or IndexOutOfRangeException;
    public static bool Valid(string type, JsonElement value)
    {
        if (!IsType(type) || value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 and <= MaxDocument } text) return false;
        try { _ = type == RigType ? NativeRigAssetPolicy.Rig("validate", text, "{}") : NativeRigAssetPolicy.Render("validate", text, "{}"); return true; }
        catch (Exception e) when (ExpectedError(e)) { return false; }
    }
    static bool Compatible(string rig, string render)
    {
        try { _ = NativeRigAssetPolicy.Compose(rig, render); return true; }
        catch (Exception e) when (ExpectedError(e)) { return false; }
    }
    static bool ExactPack(ReconstructionInputs input, string path, string folder)
    {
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
            if (!bytes.AsSpan().SequenceEqual(output.ToArray())) return false;
        }
        return true;
    }
    public static RigAssetCatalog? Admit(ReconstructionInputs? input)
    {
        if (input?.Selection is not { Authored: true } selection || !ObjectCreationSpec.Integrated(selection.ObjectSchema)) return null;
        if (!input.Files.TryGetValue(selection.Project, out var projectBytes) ||
            projectBytes.AsSpan().IndexOf("Confectory.RigMotion"u8) < 0 || projectBytes.AsSpan().IndexOf("Confectory.RenderAuthoring"u8) < 0) return null;
        var manifests = input.CatalogManifests().ToArray();
        var local = manifests.Single(row => row.Manifest.Kind == "project");
        var rp = manifests.SingleOrDefault(row => row.Manifest.Namespace == RigPack);
        var dp = manifests.SingleOrDefault(row => row.Manifest.Namespace == RenderPack);
        if (rp.Manifest is null || dp.Manifest is null || !local.Manifest.Dependencies.ContainsKey(RigPack) || !local.Manifest.Dependencies.ContainsKey(RenderPack) ||
            !ExactPack(input, rp.Path, "rig-motion") || !ExactPack(input, dp.Path, "render-authoring")) return null;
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
        if (Pick(RigPack + "::RigDocument") is not [var rig] || Pick(RenderPack + "::RenderDefinitionDocument") is not [var render]) return null;
        var r = rig.Values[Field].Value; var d = render.Values[Field].Value;
        if (!Valid(RigType, r) || !Valid(RenderType, d) || !Compatible(r.GetString()!, d.GetString()!)) return null;
        return new(rig.Id, render.Id, r.GetString()!, d.GetString()!);
    }
    public (RevisionTarget Target, TargetProjectField Field)[] Fields() =>
    [(Rig, new(Field, RigType, true, JsonSerializer.SerializeToElement(rigValue))), (Render, new(Field, RenderType, true, JsonSerializer.SerializeToElement(renderValue)))];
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
        if (commit.Changes.Any(change => change.Target.ObjectId is var id && (id == Rig.ObjectId || id == Render.ObjectId) && change.Target.FieldId != Field)) return false;
        if (!commit.Changes.Any(change => change.Target == Rig || change.Target == Render)) return true;
        string Text(RevisionTarget target) => (commit.Changes.SingleOrDefault(c => c.Target == target)?.Value ?? state[target].Value).GetString()!;
        return Compatible(Text(Rig), Text(Render));
    }
    internal sealed record PreviewRequest(string Id, string Action, double Time, string Plane, bool Loop);
    public object Preview(RevisionJournal journal, PreviewRequest request)
    {
        if (request.Id != Rig.ObjectId || request.Action is not { Length: <= 64 } || request.Plane is not ("front" or "side" or "top") ||
            !double.IsFinite(request.Time) || request.Time < 0 || request.Time > 3600) throw new ArgumentException("Bounded confirmed motion preview required");
        var rig = journal.Get(Rig); var render = journal.Get(Render);
        string composed = NativeRigAssetPolicy.Compose(rig.Value.GetString()!, render.Value.GetString()!);
        var model = JsonNode.Parse(composed)!.AsObject();
        var resolved = model["resolved"]!.AsObject();
        // Native Action selection uses resolved Action meaning and motion ID,
        // not an inferred positional index.
        var chosen = (request.Action.Length == 0 ? resolved["actions"]!.AsArray().FirstOrDefault(a => a!["motion"] is not null) : resolved["actions"]!.AsArray().SingleOrDefault(a => a!["id"]!.ToString() == request.Action))
            ?? throw new ArgumentException("Unknown resolved Action");
        string motion = chosen["motion"]?.GetValue<string>() ?? throw new ArgumentException("Action has no authored motion");
        string pose = NativeRigAssetPolicy.Rig("evaluate", rig.Value.GetString()!, JsonSerializer.Serialize(new { action = motion, time = request.Time, loop = request.Loop }));
        string projection = NativeRigAssetPolicy.Rig("project", pose, JsonSerializer.Serialize(new { plane = request.Plane }));
        return new
        {
            revision = journal.Revision,
            rigVersion = rig.Version,
            renderVersion = render.Version,
            action = chosen["id"]!.ToString(),
            projected = JsonNode.Parse(projection),
            pose = JsonNode.Parse(pose),
            layers = resolved["layers"]!.DeepClone(),
            actions = resolved["actions"]!.AsArray().Where(a => a!["motion"] is not null).Select(a => new { id = a!["id"]!.ToString(), meaning = a["meaning"]!.ToString() }).ToArray()
        };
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
