using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Missing target-specific C# bodies are independent semantic source
// targets, not new contracts or providers. Admission pins declaration
// ownership, common body and target mappings. Save only appends text.
internal sealed class TargetBodySpec
{
    public const string DraftType="target-body";
    public sealed record Slot(RevisionTarget Target,string Variant,string ImplementationPath,string BodyPath,string BodyFile);
    public sealed record Addition(Slot Slot,string Text);
    readonly string projectNamespace,projectDirectory;
    readonly HashSet<string> targets,occupied;
    readonly Dictionary<RevisionTarget,Slot> existing;
    readonly FunctionCreation? functions;
    TargetBodySpec(string projectNamespace,string projectDirectory,IEnumerable<string> targets,IEnumerable<string> occupied,
        IEnumerable<Slot> existing,FunctionCreation? functions)
    {
        this.projectNamespace=projectNamespace;this.projectDirectory=projectDirectory;
        this.targets=targets.ToHashSet(StringComparer.Ordinal);
        this.occupied=occupied.ToHashSet(StringComparer.OrdinalIgnoreCase);
        this.existing=existing.ToDictionary(slot=>slot.Target);this.functions=functions;
    }
    static string Relative(string directory,string file)=>string.IsNullOrEmpty(directory)?file:directory+"/"+file;
    static string FileName(string local,string variant)=>"overlay-target-"+local+"-"+variant+".csbody";
    static Slot Make(string id,string local,string variant,string directory,string implementation)
    {
        string file=FileName(local,variant);
        return new(new(id,"body:"+variant),variant,implementation,Relative(directory,file),file);
    }
    public static TargetBodySpec? Admit(ReconstructionInputs? inputs,FunctionCreation? functions)
    {
        if(inputs?.Selection is not {Authored:true} selection)return null;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        var targets=project.Targets.Keys.Where(target=>target is "windows" or "linux").Order(StringComparer.Ordinal).ToArray();
        if(targets.Length==0)return null;
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        var occupied=inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string PathOf(Locator locator)=>DeclarationInventory.OwnedRelative(directory,locator.Path,".celem").Replace('\\','/');
        var declarations=project.Elements.ToDictionary(pair=>project.Namespace+"::"+pair.Key,
            pair=>new Parser(LegacyRead.Decode(inputs.Files[PathOf(pair.Value)]),"<target-body-admission>").ParseElement(),StringComparer.Ordinal);
        var unique=project.Elements.Keys.GroupBy(name=>name,StringComparer.OrdinalIgnoreCase).Where(group=>group.Count()==1)
            .Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var authored=inputs.AuthoredTargets().Select(target=>target.Target).ToHashSet();
        var admitted=new List<Slot>();
        foreach(var (name,locator) in project.Elements.Where(pair=>pair.Value.Kind=="implementation"&&pair.Key.Length<=128&&unique.Contains(pair.Key)))
        {
            string id=project.Namespace+"::"+name;
            var implementation=declarations[id];
            if(implementation.Parent is not null||implementation.Function is null||
                !declarations.TryGetValue(implementation.Function,out var feature)||feature.Kind!="function"||feature.Parent is not null||
                feature.Provides.Count!=1||!feature.Provides.TryGetValue(feature.Id,out var provider)||provider.Id!=id||
                !feature.Signature!.Matches(implementation.Signature)||
                !implementation.Bodies.TryGetValue("common",out var common)||common.SourceKind!="csharp"||
                implementation.Bodies.Values.Any(body=>body.SourceKind!="csharp")||!authored.Contains(new(id,"body:common")))continue;
            foreach(string variant in targets)
            {
                if(implementation.Bodies.ContainsKey(variant))continue;
                var slot=Make(id,name,variant,directory,PathOf(locator));
                if(occupied.Contains(slot.BodyFile))continue;
                admitted.Add(slot);
            }
        }
        return new(project.Namespace,directory,targets,occupied,admitted,functions);
    }
    public Slot? Find(RevisionTarget target)
    {
        if(existing.TryGetValue(target,out var slot))return slot;
        if(target.FieldId is not ("body:windows" or "body:linux")||functions?.NameForImplementation(target.ObjectId) is not { } name)return null;
        string variant=target.FieldId[5..];
        if(!targets.Contains(variant))return null;
        string local=target.ObjectId[(projectNamespace.Length+2)..];
        slot=Make(target.ObjectId,local,variant,projectDirectory,functions.ImplementationPath(name));
        return occupied.Contains(slot.BodyFile)?null:slot;
    }
    bool IsAdmitted(Slot slot,Func<RevisionTarget,bool> contains)=>
        contains(new(slot.Target.ObjectId,"body:common"))&&
        (existing.ContainsKey(slot.Target)||functions?.NameForImplementation(slot.Target.ObjectId) is { } name&&functions.Exists(name,contains));
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Find(target) is { } slot&&IsAdmitted(slot,journal.Contains);
    public bool Valid(RevisionTarget target,JsonElement value)=>Find(target) is not null&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var changes=commit.Changes.Where(change=>Find(change.Target) is not null).ToArray();
        return changes.Length==0||changes is [var change]&&commit.Changes.Length==1&&
            Find(change.Target) is { } slot&&IsAdmitted(slot,state.ContainsKey)&&Valid(change.Target,change.Value);
    }
    public IEnumerable<Slot> Slots(string id,RevisionJournal journal)=>targets.Order(StringComparer.Ordinal)
        .Select(variant=>Find(new(id,"body:"+variant))).OfType<Slot>().Where(slot=>IsAdmitted(slot,journal.Contains));
    public IEnumerable<Addition> Created(RevisionJournal journal)=>journal.Targets().Select(Find).OfType<Slot>()
        .OrderBy(slot=>slot.Target.ObjectId,StringComparer.Ordinal).ThenBy(slot=>slot.Variant,StringComparer.Ordinal)
        .Select(slot=>new Addition(slot,journal.Get(slot.Target).Value.GetString()!));

    public void Materialize(string root,Addition[] additions,Dictionary<string,byte[]> files)
    {
        string Dest(string relative)=>Path.GetFullPath(Path.Combine(root,relative));
        foreach(var addition in additions)
        {
            var slot=addition.Slot;
            string path=Dest(slot.ImplementationPath),bodyPath=Dest(slot.BodyPath);
            byte[] prior=files[path];string text=LegacyRead.Decode(prior);
            var before=new Parser(text,path).ParseElement();
            if(before.Id!=slot.Target.ObjectId||before.Kind!="implementation"||before.Bodies.ContainsKey(slot.Variant)||
                !before.Bodies.TryGetValue("common",out var common)||common.SourceKind!="csharp")
                throw new InvalidDataException("Specialized body declaration identity differs");
            string edited=LegacyDirectDataEdit.InsertStatement(text,$"body {slot.Variant} {JsonSerializer.Serialize(slot.BodyFile)};");
            var after=new Parser(edited,path).ParseElement();
            if(after.Id!=before.Id||after.Function!=before.Function||after.Signature?.Format()!=before.Signature?.Format()||
                after.Bodies.Count!=before.Bodies.Count+1||before.Bodies.Any(pair=>!after.Bodies.TryGetValue(pair.Key,out var retained)||
                    retained.Path!=pair.Value.Path||retained.SourceKind!=pair.Value.SourceKind)||
                after.Bodies[slot.Variant].Path!=slot.BodyFile||after.Bodies[slot.Variant].SourceKind!="csharp")
                throw new InvalidDataException("Specialized body reconstruction mismatch");
            byte[] bytes=LegacyRead.Encode(addition.Text,false);
            if(files.ContainsKey(bodyPath))throw new InvalidDataException("Specialized body path collision");
            using(var stream=new FileStream(bodyPath,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(bodyPath,bytes);
            byte[] declaration=LegacyRead.Encode(edited,LegacyRead.HasBom(prior));
            File.WriteAllBytes(path,declaration);files[path]=declaration;
        }
    }
}
