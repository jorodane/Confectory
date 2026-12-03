using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A new Kind is its native enum declaration. The initial member set and
// numeric reservations are permanent in this slice; only display/order
// metadata can change without invalidating already typed consumers.
internal sealed class KindAuthoring
{
    public const string Form="kind:new",Type="kind-create",Members="$kind-members",MembersType="kind-members";
    const string Prefix="kind:create:",Claim="$declaration";
    readonly string ns;
    readonly HashSet<string> names,paths;
    readonly TypedDataCatalog typed;
    readonly Dictionary<string,Element> definitions=new(StringComparer.Ordinal);
    public string Anchor{get;}
    KindAuthoring(string ns,string anchor,IEnumerable<string> names,IEnumerable<string> paths,TypedDataCatalog typed)
    {this.ns=ns;Anchor=anchor;this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);this.paths=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);this.typed=typed;}
    public static KindAuthoring? Admit(TargetProjectBaseline baseline,ObjectCreationSpec? creation,TypedDataCatalog? typed)
    {
        if(!baseline.KindAuthoring||creation is not {NominalAuthoring:true}||typed is null||baseline.Reconstruction?.Selection is not { } selection)return null;
        var inputs=baseline.Reconstruction;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        return new(project.Namespace,creation.Anchor,project.Elements.Keys,inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]),typed);
    }
    public string Id(string name)=>ns+"::"+name;
    static string FileName(string name)=>"overlay-kind-"+name+".celem";
    bool CanName(string name)=>Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&!names.Contains(name)&&!paths.Contains(FileName(name));
    public string? Marker(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)&&
        CanName(target.FieldId[Prefix.Length..])?target.FieldId[Prefix.Length..]:null;
    public bool Known(string id)=>definitions.ContainsKey(id);
    public bool IsMemberTarget(RevisionTarget target)=>target.FieldId==Members&&Known(target.ObjectId);
    public RevisionTarget[] Claims(RevisionTarget target)=>Marker(target) is { } name?[new(Id(name),Claim)]:[];
    static string? Text(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:>0 and <=16384} text?text:null;
    static Element? New(string id,JsonElement value)
    {
        if(Text(value) is not { } text)return null;
        try
        {
            var rows=EnumDefinition.Validate(text);
            if(rows.Count is <1 or >64||rows.Any(row=>row!.AsObject().Count!=2))return null;
            var element=new Element{Id=id,Kind="enum"};
            EnumDefinition.SetMembers(element,text);_=InformationEnums.Generate(element);
            return element;
        }
        catch(Exception error) when(error is BuildError or JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,Func<RevisionTarget,bool> contains)
    {
        if(Marker(target) is not { } name||New(Id(name),value) is null||contains(target)||contains(new(Id(name),Claim))||contains(new(Id(name),"$contract")))return null;
        return [new(target,0,value),new(new(Id(name),Claim),0,JsonSerializer.SerializeToElement("kind:enum")),new(new(Id(name),Members),0,value)];
    }
    public bool CanInitialize(RevisionTarget target,JsonElement value)
    {
        if(Marker(target) is { } name)return New(Id(name),value) is not null;
        if(!target.ObjectId.StartsWith(ns+"::",StringComparison.Ordinal)||!CanName(target.ObjectId[(ns.Length+2)..]))return false;
        return target.FieldId==Claim&&value.ValueKind==JsonValueKind.String&&value.GetString()=="kind:enum"||
            target.FieldId==Members&&New(target.ObjectId,value) is not null;
    }
    static Element? Rename(Element current,JsonElement value)
    {
        if(Text(value) is not { } text)return null;
        try
        {
            var members=EnumDefinition.Validate(text);
            if(members.Count is <1 or >64||members.Any(row=>row!.AsObject().Count!=2))return null;
            var ids=EnumDefinition.Members(current).Select(row=>row!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
            if(!ids.SetEquals(members.Select(row=>row!["id"]!.ToString())))return null;
            var before=InformationEnums.Generate(current);
            var candidate=JsonData.Clone(current);EnumDefinition.SetMembers(candidate,text);
            var after=InformationEnums.Generate(candidate);
            return before.ShapeHash==after.ShapeHash&&before.Source==after.Source?candidate:null;
        }
        catch(Exception error) when(error is BuildError or JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    public bool ValidEdit(RevisionTarget target,JsonElement value)=>IsMemberTarget(target)&&Rename(definitions[target.ObjectId],value) is not null;
    public bool ValidateCreation(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        Plan(commit.Changes[0].Target,commit.Changes[0].Value,state.ContainsKey) is { } expected&&expected.Length==commit.Changes.Length&&
        expected.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value));
    public void ObserveApplied(RevisionCommit commit)
    {
        if(Marker(commit.Changes[0].Target) is { } name)
        {
            var element=New(Id(name),commit.Changes[0].Value)??throw new InvalidDataException("Invalid confirmed Kind");
            definitions.Add(element.Id,element);typed.RegisterKind(element);return;
        }
        if(IsMemberTarget(commit.Changes[0].Target))
        {
            var element=Rename(definitions[commit.Changes[0].Target.ObjectId],commit.Changes[0].Value)??throw new InvalidDataException("Confirmed Kind identity changed");
            definitions[element.Id]=element;typed.UpdateKind(element);
        }
    }
    public string[] Ids()=>definitions.Keys.Order(StringComparer.Ordinal).ToArray();
    public object Contract(string id)
    {
        var generated=InformationEnums.Generate(definitions[id]);
        return new {id,clrType=generated.ClrType,shapeHash=generated.ShapeHash,members=generated.Members};
    }
    public TargetProjectField Descriptor(string id,RevisionJournal journal)=>new(Members,MembersType,true,journal.Get(new(id,Members)).Value);
    public Element[] Created()=>definitions.Values.OrderBy(row=>row.Id,StringComparer.Ordinal).ToArray();
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Element[] definitions)
    {
        if(definitions.Length==0)return;
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var element in definitions)
        {
            string name=element.Id.Split("::")[1],path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(name));
            string source=$"enum {element.Id} {{ "+string.Join(" ",element.Values.OrderBy(row=>row.Key,StringComparer.Ordinal)
                .Select(row=>$"value {row.Key} = {row.Value.Value.GetRawText()};"))+" }\n";
            var parsed=new Parser(source,path).ParseElement();
            if(InformationEnums.Generate(parsed).Source!=InformationEnums.Generate(element).Source||
                !JsonElement.DeepEquals(JsonSerializer.SerializeToElement(EnumDefinition.Members(parsed)),JsonSerializer.SerializeToElement(EnumDefinition.Members(element))))
                throw new InvalidDataException("Reconstructed native Kind differs");
            byte[] bytes=LegacyRead.Encode(source,false);
            if(files.ContainsKey(path))throw new InvalidDataException("Kind source path collision");
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
            text=LegacyDirectDataEdit.InsertStatement(text,$"element {name} enum {JsonSerializer.Serialize(FileName(name))};");
        }
        byte[] edited=LegacyRead.Encode(text,LegacyRead.HasBom(prior));File.WriteAllBytes(manifest,edited);files[manifest]=edited;
    }
}
