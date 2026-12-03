using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Native declarations without an executable body or instances. The
// command participates in the same namespace reservations and journal
// as object/schema/function creation. No new data store or source write.
internal sealed class SemanticDeclarationCreation
{
    public const string Type="semantic-create",Form="semantic:new",Description="$description",Group="$browser-group";
    const string Prefix="semantic:create:",Claim="$declaration";
    public sealed record Declaration(string Name,string Kind,string Description,string? Group);
    readonly string projectNamespace;
    readonly HashSet<string> names,paths;
    public string Anchor{get;}
    SemanticDeclarationCreation(string ns,string anchor,IEnumerable<string> names,IEnumerable<string> paths)
    {projectNamespace=ns;Anchor=anchor;this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);this.paths=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);}
    public static SemanticDeclarationCreation? Admit(ReconstructionInputs? inputs,ObjectCreationSpec? objects,FunctionCreation? functions)
    {
        if(!ObjectCreationSpec.Integrated(inputs?.Selection?.ObjectSchema)||inputs?.Selection is not { } selection||
            (objects?.Anchor??functions?.Anchor) is not { } anchor)return null;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        return new(project.Namespace,anchor,project.Elements.Keys,inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]));
    }
    string Id(string name)=>projectNamespace+"::"+name;
    static string FileName(string name)=>"overlay-declaration-"+name+".celem";
    bool CanName(string? name)=>name is not null&&Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&
        !names.Contains(name)&&!paths.Contains(FileName(name));
    static bool Kind(string? kind)=>kind is "category" or "concept";
    static bool BrowserGroup(string? group)=>group is "concept" or "info" or "feature" or "module";
    static bool DescriptionValue(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString()!.Length<=1024;
    public (string Kind,string Name)? Marker(RevisionTarget target)
    {
        if(target.ObjectId!=Anchor||target.FieldId is not { } field||!field.StartsWith(Prefix,StringComparison.Ordinal))return null;
        var parts=field[Prefix.Length..].Split(':');
        return parts is [var kind,var name]&&Kind(kind)&&CanName(name)?(kind,name):null;
    }
    RevisionTarget Marker(string kind,string name)=>new(Anchor,Prefix+kind+":"+name);
    RevisionTarget ClaimTarget(string name)=>new(Id(name),Claim);
    RevisionTarget DescriptionTarget(string name)=>new(Id(name),Description);
    RevisionTarget GroupTarget(string name)=>new(Id(name),Group);
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } marker?[ClaimTarget(marker.Name)]:[];
    string? Local(RevisionTarget target)=>target.ObjectId.StartsWith(projectNamespace+"::",StringComparison.Ordinal)&&
        CanName(target.ObjectId[(projectNamespace.Length+2)..])?target.ObjectId[(projectNamespace.Length+2)..]:null;
    static bool Shape(JsonElement value,params string[] names)=>value.ValueKind==JsonValueKind.Object&&
        value.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(names.Order(StringComparer.Ordinal));
    static string Source(Declaration value,string id)=>$"{value.Kind} {id} {{ description {JsonSerializer.Serialize(value.Description)}; "+
        (value.Group is null?"":$"value editorBrowserGroup = {JsonSerializer.Serialize(value.Group)}; ")+"}\n";
    Declaration? Read(string kind,string name,JsonElement value)
    {
        if(!Shape(value,"description","group")||!DescriptionValue(value.GetProperty("description")))return null;
        var group=value.GetProperty("group");
        if(kind=="category"?(group.ValueKind!=JsonValueKind.String||!BrowserGroup(group.GetString())):group.ValueKind!=JsonValueKind.Null)return null;
        var definition=new Declaration(name,kind,value.GetProperty("description").GetString()!,kind=="category"?group.GetString():null);
        try
        {
            var parsed=new Parser(Source(definition,Id(name)),"<semantic-creation>").ParseElement();
            if(parsed.Id!=Id(name)||parsed.Kind!=kind||parsed.Description!=definition.Description)return null;
        }
        catch(BuildError){return null;}
        return definition;
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(Marker(target) is not { } marker||contains(target)||contains(ClaimTarget(marker.Name))||
            contains(new(Id(marker.Name),"$contract"))||Read(marker.Kind,marker.Name,value) is not { } definition)return null;
        var result=new List<RevisionChange>{
            new(target,0,value),new(ClaimTarget(marker.Name),0,JsonSerializer.SerializeToElement("semantic:"+marker.Kind)),
            new(DescriptionTarget(marker.Name),0,JsonSerializer.SerializeToElement(definition.Description))};
        if(definition.Group is { } group)result.Add(new(GroupTarget(marker.Name),0,JsonSerializer.SerializeToElement(group)));
        return result.ToArray();
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)=>
        Marker(target) is { } marker?Read(marker.Kind,marker.Name,value) is not null:
        Local(target) is not null&&(target.FieldId==Claim&&value.ValueKind==JsonValueKind.String&&value.GetString() is "semantic:category" or "semantic:concept"||
            target.FieldId==Description&&DescriptionValue(value)||target.FieldId==Group&&value.ValueKind==JsonValueKind.String&&BrowserGroup(value.GetString()));
    public bool ValidField(RevisionTarget target,JsonElement value)=>Local(target) is not null&&target.FieldId==Description&&DescriptionValue(value);
    public bool OwnDescription(RevisionTarget target,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        Local(target) is { } name&&target.FieldId==Description&&state.TryGetValue(ClaimTarget(name),out var claim)&&
        claim.Value.ValueKind==JsonValueKind.String&&claim.Value.GetString() is "semantic:category" or "semantic:concept"&&
        state.ContainsKey(Marker(claim.Value.GetString()!["semantic:".Length..],name));
    public bool ValidateCreation(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var markers=commit.Changes.Where(change=>Marker(change.Target) is not null).ToArray();
        return markers is [var marker]&&Plan(marker.Target,marker.Value,state.ContainsKey) is { } expected&&expected.Length==commit.Changes.Length&&
            expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    }
    public IEnumerable<Declaration> Created(RevisionJournal journal)=>journal.Targets(Anchor).Where(target=>Marker(target) is not null)
        .OrderBy(target=>target.FieldId,StringComparer.Ordinal).Select(target=>
        {
            var marker=Marker(target)!.Value;return ReadCreated(marker.Kind,marker.Name,journal);
        });
    public Declaration ReadCreated(string kind,string name,RevisionJournal journal)
    {
        var initial=Read(kind,name,journal.Get(Marker(kind,name)).Value)!;
        return initial with{Description=journal.Get(DescriptionTarget(name)).Value.GetString()!};
    }
    public string DeclarationId(Declaration item)=>Id(item.Name);
    public TargetProjectField[] Fields(Declaration item,RevisionJournal journal)
    {
        var result=new List<TargetProjectField>{new(Description,"string",true,journal.Get(DescriptionTarget(item.Name)).Value)};
        if(item.Group is not null)result.Add(new(Group,"string",false,journal.Get(GroupTarget(item.Name)).Value));
        return result.ToArray();
    }
    public void Materialize(string manifest,Dictionary<string,byte[]> files,Declaration[] declarations)
    {
        if(declarations.Length==0)return;
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var item in declarations)
        {
            string path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(item.Name));
            if(files.ContainsKey(path))throw new InvalidDataException("Semantic declaration path collision");
            string source=Source(item,Id(item.Name));var parsed=new Parser(source,path).ParseElement();
            if(parsed.Kind!=item.Kind||parsed.Id!=Id(item.Name)||parsed.Description!=item.Description||
                (item.Group is null?parsed.Values.Count!=0:parsed.Values.Count!=1||parsed.Values["editorBrowserGroup"].Value.GetString()!=item.Group))
                throw new InvalidDataException("Semantic declaration reconstruction mismatch");
            byte[] bytes=LegacyRead.Encode(source,false);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {item.Name} {item.Kind} {JsonSerializer.Serialize(FileName(item.Name))};");
        }
        var next=new Parser(text,manifest).ParseManifest();
        if(declarations.Any(item=>!next.Elements.TryGetValue(item.Name,out var locator)||locator.Kind!=item.Kind||locator.Path!=FileName(item.Name)))
            throw new InvalidDataException("Semantic declaration registration mismatch");
        byte[] edited=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,edited);files[manifest]=edited;
    }
}
