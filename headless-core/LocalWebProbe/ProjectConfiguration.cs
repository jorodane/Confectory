using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Host-only configuration of already captured local candidates. Registry
// bytes remain immutable in the store. No arbitrary path, dependency
// expansion, source download, compiler, or runtime invocation on commit.
// This bounded candidate is an isolated native entry function pack, not
// a general package manager or a mutable cross-pack editing capability.
internal sealed class ProjectConfiguration
{
    internal const string Field="$project-configuration",Author="host-configuration";
    internal sealed record Choice(string? Pack,string Mode,string[] Targets);
    internal sealed record Candidate(string Namespace,string Version,string Entry,PackRegistration Locator,string[] Ids);
    readonly Manifest root;
    readonly Dictionary<string,Candidate> candidates=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    readonly HashSet<string> allowed;
    public RevisionTarget Target=>new(root.Namespace+"::<project>",Field);
    public bool IsTarget(RevisionTarget target)=>target==Target;
    public string[] AvailableTargets=>allowed.Order(StringComparer.Ordinal).ToArray();
    public Candidate? Find(string id)=>candidates.GetValueOrDefault(id);
    ProjectConfiguration(Manifest root,string[] targets){this.root=root;allowed=targets.ToHashSet(StringComparer.Ordinal);}

    public static ProjectConfiguration? Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope})return null;
        var manifests=inputs.CatalogManifests().ToArray();
        var project=manifests[0].Manifest;
        var result=new ProjectConfiguration(project,inputs.ApprovedTargets());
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
        if(fields.Length!=3||!fields.Select(f=>f.Name).ToHashSet(StringComparer.Ordinal).SetEquals(["pack","mode","targets"]))return null;
        try
        {
            var choice=value.Deserialize<Choice>(Web);
            if(choice?.Targets is not {Length:>0 and <=3} targets||targets.Any(t=>t is null||!allowed.Contains(t))||
                !targets.SequenceEqual(targets.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))||
                choice.Mode is not ("registered" or "disabled" or "installed" or "entry")||
                (choice.Pack is null?choice.Mode!="registered":!candidates.ContainsKey(choice.Pack)))return null;
            return choice;
        }catch(JsonException){return null;}
    }
    public bool Valid(RevisionTarget target,JsonElement value)=>IsTarget(target)&&Decode(value) is not null;
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(!commit.Changes.Any(change=>change.Target.FieldId==Field))return true;
        if(commit.Author!=Author||commit.Changes is not [var change]||!Valid(change.Target,change.Value))return false;
        // One explicitly selected candidate per project. Never silently
        // restore/replace a prior candidate when operator config changes.
        return !state.TryGetValue(Target,out var prior)||Decode(prior.Value)?.Pack is not { } pack||Decode(change.Value)?.Pack==pack;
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
        if(choice.Pack is { } ns)
        {
            var candidate=candidates[ns];
            if(!project.Registry.TryGetValue(ns,out var locator)||locator.Path!=candidate.Locator.Path||project.Dependencies.ContainsKey(ns))
                throw new InvalidDataException("Captured pack registration differs");
            if(choice.Mode=="disabled")project.Registry.Remove(ns);
            else if(choice.Mode is "installed" or "entry")project.Dependencies.Add(ns,new(candidate.Version,locator.Loc));
        }
        project.Entry=Entry(choice);
        OverlayBuild.WriteNativeManifest(path,files,project);
    }
}
