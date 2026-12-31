using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Missing target-specific C# bodies are independent semantic source
// targets, not new contracts or providers. Admission pins declaration
// ownership, common body and target mappings. Save only appends text.
internal sealed class TargetBodySpec
{
    public const string DraftType="target-body",PresencePrefix="$body-presence:";
    public sealed record Slot(RevisionTarget Target,string Variant,string ImplementationPath,string BodyPath,string BodyFile,bool Captured=false);
    public sealed record Addition(Slot Slot,string Text);

    readonly HashSet<string> targets,occupied;
    readonly Dictionary<RevisionTarget,Slot> existing;
    readonly FunctionCreation? functions;
    TargetBodySpec(IEnumerable<string> targets,IEnumerable<string> occupied,
        IEnumerable<Slot> existing,FunctionCreation? functions)
    {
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
        // Full relative path reservations are owner-specific and include
        // directory/file collisions; identical local names in different packs
        // do not share a generated target body locator.
        var occupied=inputs.Files.Keys.SelectMany(path=>Enumerable.Range(1,path.Split('/').Length)
            .Select(count=>string.Join('/',path.Split('/').Take(count)))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var authored=inputs.AuthoredTargets().Select(target=>target.Target).ToHashSet();
        var managed=selection.ManagedTopology?ManagedPackScope.Admit(inputs):null;
        var admitted=new List<Slot>();
        foreach(var (manifest,manifestPath) in inputs.CatalogManifests().Where(row=>row.Manifest.Namespace==project.Namespace||managed?.Owns(row.Manifest.Namespace+"::") == true))
        {
            string ownerDirectory=DeclarationInventory.DirectoryPart(manifestPath).Replace('\\','/');
            string PathOf(Locator locator)=>DeclarationInventory.OwnedRelative(ownerDirectory,locator.Path,".celem").Replace('\\','/');
            var declarations=manifest.Elements.ToDictionary(pair=>manifest.Namespace+"::"+pair.Key,
                pair=>new Parser(LegacyRead.Decode(inputs.Files[PathOf(pair.Value)]),"<target-body-admission>").ParseElement(),StringComparer.Ordinal);
            var unique=manifest.Elements.Keys.GroupBy(name=>name,StringComparer.OrdinalIgnoreCase).Where(group=>group.Count()==1)
                .Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            bool HasCommon(Element body)=>body.Bodies.TryGetValue("common",out var common)&&
                (common.SourceKind=="csharp"?authored.Contains(new(body.Id,"body:common")):
                 common.SourceKind=="blueprint"&&authored.Any(target=>target.ObjectId==body.Id&&target.FieldId.StartsWith("node:",StringComparison.Ordinal)));
            foreach(var (name,locator) in manifest.Elements.Where(pair=>pair.Value.Kind=="implementation"&&pair.Key.Length<=128&&unique.Contains(pair.Key)))
            {
                string id=manifest.Namespace+"::"+name;
                var implementation=declarations[id];
                bool direct=implementation.Parent is null&&implementation.Function is { } function&&
                    declarations.TryGetValue(function,out var feature)&&feature.Kind=="function"&&feature.Parent is null&&
                    feature.Provides.Count==1&&feature.Provides.TryGetValue(feature.Id,out var provider)&&provider.Id==id&&
                    feature.Signature!.Matches(implementation.Signature)&&!BlueprintAsync.Has(feature)&&!BlueprintExecutionBranches.Has(feature)&&
                    HasCommon(implementation)&&implementation.Bodies.Values.All(body=>body.SourceKind=="csharp"||selection.ManagedTopology&&body.SourceKind=="blueprint");
                var chain=ObjectCreationSpec.Integrated(selection.ObjectSchema)?InheritedImplementationProof.Chain(id,declarations,manifest.Namespace):null;
                if(!direct)
                {
                    if(chain is null)continue;
                    var fallback=chain.First(body=>body.Bodies.ContainsKey("common"));
                    if(!declarations.TryGetValue(implementation.Function!,out var contract)||BlueprintAsync.Has(contract)||BlueprintExecutionBranches.Has(contract)||!HasCommon(fallback))continue;
                }
                foreach(string variant in targets)
                {
                    if(implementation.Bodies.TryGetValue(variant,out var prior))
                    {
                        // Captured graph variants retain native graph scopes;
                        // do not replace or reinterpret their declarations as C#.
                        if(prior.SourceKind!="csharp"||!authored.Contains(new(id,"body:"+variant))||
                            BodyStatement(implementation,variant,LegacyRead.Decode(inputs.Files[PathOf(locator)])) is null)continue;
                        string bodyPath=DeclarationInventory.OwnedRelative(ownerDirectory,prior.Path,".csbody").Replace('\\','/');
                        admitted.Add(new(new(id,"body:"+variant),variant,PathOf(locator),bodyPath,prior.Path,true));
                        continue;
                    }
                    var slot=Make(id,name,variant,ownerDirectory,PathOf(locator));
                    if(occupied.Contains(slot.BodyPath))continue;
                    admitted.Add(slot);
                }
            }
        }
        return new(targets,occupied,admitted,functions);
    }
    public Slot? Find(RevisionTarget target)
    {
        if(functions?.IsBoundBody(target.ObjectId)==true)return null;
        if(existing.TryGetValue(target,out var slot))return slot;
        if(target.FieldId is not ("body:windows" or "body:linux")||functions?.NameForImplementation(target.ObjectId) is not { } name)return null;
        string variant=target.FieldId[5..];
        if(!targets.Contains(variant))return null;
        string local=ManagedDeclarationNames.Local(name)+"_Body",implementation=functions.ImplementationPath(name);
        slot=Make(target.ObjectId,local,variant,DeclarationInventory.DirectoryPart(implementation).Replace('\\','/'),implementation);
        return occupied.Contains(slot.BodyPath)?null:slot;
    }
    bool IsAdmitted(Slot slot,Func<RevisionTarget,bool> contains)=>
        existing.ContainsKey(slot.Target)||functions?.NameForImplementation(slot.Target.ObjectId) is { } name&&functions.HasConfirmedCommon(name,contains);
    public static RevisionTarget Presence(Slot slot)=>new(slot.Target.ObjectId,PresencePrefix+slot.Variant);
    public Slot? FindPresence(RevisionTarget target)=>target.FieldId.StartsWith(PresencePrefix,StringComparison.Ordinal)?
        Find(new(target.ObjectId,"body:"+target.FieldId[PresencePrefix.Length..])):null;
    public bool IsPresent(Slot slot,Func<RevisionTarget,RevisionValue?> get)=>get(Presence(slot))?.Value.GetBoolean()!=false;
    public RevisionValue PresenceValue(Slot slot,RevisionJournal journal)=>journal.Contains(Presence(slot))?journal.Get(Presence(slot)):new(0,JsonSerializer.SerializeToElement(true));
    public bool Available(RevisionTarget target,RevisionJournal journal)=>FindPresence(target) is { } presence?
        IsAdmitted(presence,journal.Contains)&&journal.Contains(presence.Target):
        Find(target) is { } slot&&IsAdmitted(slot,journal.Contains)&&IsPresent(slot,key=>journal.Contains(key)?journal.Get(key):null);
    public bool CanWrite(RevisionTarget target,RevisionJournal journal)=>Find(target) is null&&FindPresence(target) is null||Available(target,journal);
    public RevisionTarget[] Affected(RevisionTarget target,RevisionJournal journal)=>
        FindPresence(target) is { } presence&&journal.Contains(presence.Target)?[presence.Target]:
        Find(target) is { } slot&&journal.Contains(slot.Target)?[Presence(slot)]:[];
    public bool Valid(RevisionTarget target,JsonElement value)=>FindPresence(target) is not null?
        value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        Find(target) is not null&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var changes=commit.Changes.Where(change=>Find(change.Target) is not null||FindPresence(change.Target) is not null).ToArray();
        if(changes.Length==0)return true;
        if(changes is not [var change]||commit.Changes.Length!=1||!Valid(change.Target,change.Value))return false;
        if(FindPresence(change.Target) is { } presence)
            return IsAdmitted(presence,state.ContainsKey)&&state.ContainsKey(presence.Target)&&
                change.Value.GetBoolean()!=IsPresent(presence,key=>state.GetValueOrDefault(key));
        return Find(change.Target) is { } slot&&IsAdmitted(slot,state.ContainsKey)&&IsPresent(slot,key=>state.GetValueOrDefault(key));
    }
    public IEnumerable<Slot> Slots(string id,RevisionJournal journal)=>targets.Order(StringComparer.Ordinal)
        .Select(variant=>Find(new(id,"body:"+variant))).OfType<Slot>().Where(slot=>IsAdmitted(slot,journal.Contains));
    public IEnumerable<Addition> Created(RevisionJournal journal,bool includeInactive=false)=>journal.Targets().Select(Find).OfType<Slot>()
        .Where(slot=>!slot.Captured&&(includeInactive||IsPresent(slot,key=>journal.Contains(key)?journal.Get(key):null)))
        .OrderBy(slot=>slot.Target.ObjectId,StringComparer.Ordinal).ThenBy(slot=>slot.Variant,StringComparer.Ordinal)
        .Select(slot=>new Addition(slot,journal.Get(slot.Target).Value.GetString()!));
    public Slot[] Removed(RevisionJournal journal)=>existing.Values.Where(slot=>slot.Captured&&!IsPresent(slot,key=>journal.Contains(key)?journal.Get(key):null)).ToArray();
    public IEnumerable<(Slot Slot,RevisionValue Presence)> Lifecycle(RevisionJournal journal)=>journal.Targets().Select(FindPresence).OfType<Slot>()
        .Select(slot=>(slot,journal.Get(Presence(slot))));

    static (int Start,int Length)? BodyStatement(Element declaration,string variant,string text)
    {
        if(!declaration.Bodies.TryGetValue(variant,out var body)||body.SourceKind!="csharp")return null;
        int start=LegacyScalarEdit.Offset(text,body.Loc);
        var match=Regex.Match(text[start..],@"\Abody\s+"+Regex.Escape(variant)+@"\s+(?<file>""(?:[^""\\]|\\.)*"")\s*;",RegexOptions.CultureInvariant);
        return match.Success&&JsonSerializer.Deserialize<string>(match.Groups["file"].Value)==body.Path?(start,match.Length):null;
    }
    public void Materialize(string root,Addition[] additions,Slot[] removals,Dictionary<string,byte[]> files)
    {
        string Dest(string relative)=>Path.GetFullPath(Path.Combine(root,relative));
        foreach(var slot in removals)
        {
            string path=Dest(slot.ImplementationPath);byte[] prior=files[path];string text=LegacyRead.Decode(prior);
            var before=new Parser(text,path).ParseElement();
            if(before.Id!=slot.Target.ObjectId||BodyStatement(before,slot.Variant,text) is not { } token)
                throw new InvalidDataException("Exact captured target body removal unavailable");
            string edited=text.Remove(token.Start,token.Length);var after=new Parser(edited,path).ParseElement();
            if(after.Id!=before.Id||after.Parent!=before.Parent||after.Signature?.Format()!=before.Signature?.Format()||after.Function!=before.Function||
                after.Bodies.Count!=before.Bodies.Count-1||after.Bodies.ContainsKey(slot.Variant)||
                after.Bodies.Any(row=>!before.Bodies.TryGetValue(row.Key,out var existing)||existing.Path!=row.Value.Path||existing.SourceKind!=row.Value.SourceKind))
                throw new InvalidDataException("Target body removal reconstruction mismatch");
            byte[] declaration=LegacyRead.Encode(edited,LegacyRead.HasBom(prior));File.WriteAllBytes(path,declaration);files[path]=declaration;
        }
        foreach(var addition in additions)
        {
            var slot=addition.Slot;
            string path=Dest(slot.ImplementationPath),bodyPath=Dest(slot.BodyPath);
            byte[] prior=files[path];string text=LegacyRead.Decode(prior);
            var before=new Parser(text,path).ParseElement();
            if(before.Id!=slot.Target.ObjectId||before.Kind!="implementation"||before.Bodies.ContainsKey(slot.Variant))
                throw new InvalidDataException("Specialized body declaration identity differs");
            string edited=LegacyDirectDataEdit.InsertStatement(text,$"body {slot.Variant} {JsonSerializer.Serialize(slot.BodyFile)};");
            var after=new Parser(edited,path).ParseElement();
            if(after.Id!=before.Id||after.Parent!=before.Parent||after.Function!=before.Function||after.Signature?.Format()!=before.Signature?.Format()||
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
