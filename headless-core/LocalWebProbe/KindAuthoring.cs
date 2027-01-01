using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Only project-authored declarations can retire unused choices. Numeric
// reservations survive retirement, including across export and replay.
internal sealed class KindAuthoring
{
    public const string Form="kind:new",Type="kind-create",Members="$kind-members",MembersType="kind-members";
    const string Prefix="kind:create:",Claim="$declaration";
    readonly string ns;
    ManagedDeclarationNames? managed;
    internal void GrantEmptyManaged(LiveManagedPack pack)=>(managed??=new ManagedDeclarationNames(ns)).GrantEmptyManaged(pack);
    public string[] ManagedOwners()=>managed?.Owners()??[];
    readonly HashSet<string> names,paths;
    readonly TypedDataCatalog typed;
    readonly ObjectCreationSpec objects;
    readonly bool additive;
    readonly Dictionary<string,Element> definitions=new(StringComparer.Ordinal);
    readonly HashSet<string> captured=new(StringComparer.Ordinal);
    public string Anchor{get;}
    KindAuthoring(string ns,ObjectCreationSpec objects,IEnumerable<string> names,IEnumerable<string> paths,TypedDataCatalog typed,bool additive)
    {this.ns=ns;this.objects=objects;Anchor=objects.Anchor;this.names=names.ToHashSet(StringComparer.OrdinalIgnoreCase);this.paths=paths.ToHashSet(StringComparer.OrdinalIgnoreCase);this.typed=typed;this.additive=additive;}
    public static KindAuthoring? Admit(TargetProjectBaseline baseline,ObjectCreationSpec? creation,TypedDataCatalog? typed)
    {
        if(!baseline.KindAuthoring||creation is not {NominalAuthoring:true}||typed is null||baseline.Reconstruction?.Selection is not { } selection)return null;
        var inputs=baseline.Reconstruction;
        var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
        string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=directory.Length==0?"":directory+"/";
        var result=new KindAuthoring(project.Namespace,creation,project.Elements.Keys,inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
            .Select(path=>path[prefix.Length..].Split('/')[0]),typed,baseline.KindAdditive)
            {managed=selection.ManagedAuthoring?ManagedDeclarationNames.Admit(inputs):null};
        if(result.managed is not null)
            foreach(var (pack,path) in inputs.CatalogManifests().Where(row=>result.ManagedOwners().Contains(row.Manifest.Namespace,StringComparer.Ordinal)))
            foreach(var locator in pack.Elements.Values.Where(locator=>locator.Kind=="enum"))
            {
                var element=inputs.CatalogDeclaration(path,locator);
                if(!ManagedCapturedContract.KindEligible(element,LegacyRead.Decode(inputs.Files[element.Loc.File])))continue;
                result.definitions.Add(element.Id,element);result.captured.Add(element.Id);
            }
        return result;
    }
    public string Id(string name)=>managed?.Id(name)??ns+"::"+name;
    static string FileName(string name)=>"overlay-kind-"+name+".celem";
    bool CanName(string name)=>managed?.Available(name,FileName)==true||Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&!names.Contains(name)&&!paths.Contains(FileName(name));
    public string? Marker(RevisionTarget target)=>target.ObjectId==Anchor&&target.FieldId.StartsWith(Prefix,StringComparison.Ordinal)&&
        CanName(target.FieldId[Prefix.Length..])?target.FieldId[Prefix.Length..]:null;
    public bool CanExtend(string id)=>Known(id)&&additive&&!captured.Contains(id);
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
            if(rows.Count is <1 or >64)return null;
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
        if(captured.Contains(target.ObjectId)&&IsMemberTarget(target))return ValidEdit(target,value)&&
            !JsonElement.DeepEquals(definitions[target.ObjectId].Values[EnumDefinition.MembersKey].Value,value);
        if(Marker(target) is { } name)return New(Id(name),value) is not null;
        string? key=managed?.Key(target.ObjectId)??(target.ObjectId.StartsWith(ns+"::",StringComparison.Ordinal)?target.ObjectId[(ns.Length+2)..]:null);
        if(key is null||!CanName(key))return false;
        return target.FieldId==Claim&&value.ValueKind==JsonValueKind.String&&value.GetString()=="kind:enum"||
            target.FieldId==Members&&New(target.ObjectId,value) is not null;
    }
    // Native numeric reservations and CLR member symbols are independently
    // checked, not inferred from display order or the changed shape hash.
    internal static bool PreservesMembers(Element current,Element candidate,bool additive)
    {
        var before=InformationEnums.Generate(current);var after=InformationEnums.Generate(candidate);
        var original=EnumDefinition.Members(current);var next=EnumDefinition.Members(candidate);
        var oldIds=original.Select(row=>row!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
        var nextIds=next.Select(row=>row!["id"]!.ToString()).ToHashSet(StringComparer.Ordinal);
        if(current.Id!=candidate.Id||before.ClrType!=after.ClrType||
            nextIds.Select(InformationEnums.Member).Distinct(StringComparer.Ordinal).Count()!=nextIds.Count)return false;
        var oldMap=EnumNumbers.Read(current,original);var nextMap=EnumNumbers.Read(candidate,next);
        if(oldMap.Any(row=>!nextMap.TryGetValue(row.Key,out int number)||number!=row.Value))return false;
        if(oldIds.SetEquals(nextIds))return before.ShapeHash==after.ShapeHash&&before.Source==after.Source;
        if(!additive)return false;
        if(nextIds.IsProperSubsetOf(oldIds))return nextMap.Count==oldMap.Count;
        var fresh=nextIds.Except(oldMap.Keys).ToArray();
        return oldIds.IsSubsetOf(nextIds)&&nextMap.Count==oldMap.Count+fresh.Length&&
            fresh.All(id=>nextMap[id]>oldMap.Values.DefaultIfEmpty(0).Max());
    }
    readonly Dictionary<string,JsonElement> previous=new(StringComparer.Ordinal);
    public JsonElement? Previous(string id)=>previous.TryGetValue(id,out var prior)?prior:null;
    static HashSet<string> IdsOf(Element e)=>EnumDefinition.Members(e).Select(row=>row!["id"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);

    // A dynamic Kind did not exist in the imported source. Check the live
    // journal projection, including named compound leaves, not old receipts.
    // Unknown encoded references fail closed. Never disclose another owner's
    // field or value to the requester.
    public bool InUse(RevisionTarget target,JsonElement value,Func<IEnumerable<RevisionTarget>> keys,Func<RevisionTarget,JsonElement> read)
    {
        if(!IsMemberTarget(target)||!CanExtend(target.ObjectId))return false;
        var current=definitions[target.ObjectId];
        if(Edit(current,value) is not {} next)return false;
        var removed=IdsOf(current);removed.ExceptWith(IdsOf(next));
        if(removed.Count==0)return false;
        var symbols=removed.Select(InformationEnums.Member).ToArray();
        bool Mentions(JsonElement node,int depth)
        {
            if(depth>72)return true;
            if(node.ValueKind==JsonValueKind.Array)return node.EnumerateArray().Any(item=>Mentions(item,depth+1));
            if(node.ValueKind==JsonValueKind.Object)return node.EnumerateObject().Any(item=>Mentions(item.Value,depth+1));
            if(node.ValueKind!=JsonValueKind.String)return false;
            var text=node.GetString()!;
            if(removed.Contains(text)||symbols.Any(symbol=>text.Contains(symbol,StringComparison.Ordinal)))return true;
            var raw=text.AsSpan().TrimStart();
            if(raw.Length>0&&raw[0] is '[' or '{' or '"')
            {
                try{using var doc=JsonDocument.Parse(text);return Mentions(doc.RootElement,depth+1);}
                catch(JsonException){ /* body text can also start with a brace */ }
            }
            return removed.Any(id=>text.Contains(JsonSerializer.Serialize(id),StringComparison.Ordinal));
        }
        foreach(var key in keys())
        {
            if(key.FieldId==Members||key.FieldId.StartsWith(Prefix,StringComparison.Ordinal)||typed.IsPath(key))continue;
            // Pair and reuse markers duplicate the initial data; the ordinary
            // field targets now carry the selected values, even after relinking.
            if(objects.MarkerName(key) is {} marker&&(!objects.IsEvolution(marker)||objects.IsReuse(marker)))continue;
            var transport=typed.IsGroup(key)?typed.ProjectTransport(key,read):read(key);
            if(typed.UsesKindMember(key,transport,target.ObjectId,removed)??Mentions(transport,0))return true;
        }
        return false;
    }
    Element? Edit(Element current,JsonElement value)
    {
        if(Text(value) is not { } text)return null;
        try
        {
            var members=EnumDefinition.Validate(text);
            if(members.Count is <1 or >64)return null;
            var candidate=JsonData.Clone(current);EnumDefinition.SetMembers(candidate,text);
            if(!PreservesMembers(current,candidate,CanExtend(current.Id)))return null;
            var reserved=EnumNumbers.Read(current,EnumDefinition.Members(current));
            if(IdsOf(candidate).Except(IdsOf(current)).Any(reserved.ContainsKey)&&
                (!previous.TryGetValue(current.Id,out var prior)||!JsonElement.DeepEquals(prior,value)))return null;
            return candidate;
        }
        catch(Exception error) when(error is BuildError or JsonException or ArgumentException or InvalidOperationException){return null;}
    }
    public bool ValidEdit(RevisionTarget target,JsonElement value)=>IsMemberTarget(target)&&Edit(definitions[target.ObjectId],value) is not null;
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
            var element=Edit(definitions[commit.Changes[0].Target.ObjectId],commit.Changes[0].Value)??throw new InvalidDataException("Confirmed Kind identity changed");
            previous[element.Id]=definitions[element.Id].Values[EnumDefinition.MembersKey].Value.Clone();
            definitions[element.Id]=element;typed.UpdateKind(element,CanExtend(element.Id));
        }
    }
    public string[] Ids()=>definitions.Keys.Order(StringComparer.Ordinal).ToArray();
    public object Contract(string id)
    {
        var generated=InformationEnums.Generate(definitions[id]);
        return new {id,clrType=generated.ClrType,shapeHash=generated.ShapeHash,members=generated.Members};
    }
    public RevisionValue Value(string id,RevisionJournal journal)=>journal.Contains(new(id,Members))?journal.Get(new(id,Members)):
        captured.Contains(id)?new(0,definitions[id].Values[EnumDefinition.MembersKey].Value):throw new InvalidDataException("Missing Kind receipt");
    public TargetProjectField Descriptor(string id,RevisionJournal journal)=>new(Members,MembersType,true,Value(id,journal).Value);
    internal Element TransferDeclaration(string id)=>definitions[id];
    internal static string TransferSource(Element element)=>$"enum {element.Id} {{ "+string.Join(" ",element.Values.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>$"value {row.Key} = {row.Value.Value.GetRawText()};"))+" }\n";
    public Element[] Created()=>definitions.Values.OrderBy(row=>row.Id,StringComparer.Ordinal).ToArray();
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Element[] definitions)
    {
        foreach(var group in definitions.GroupBy(element=>PackPaths.Namespace(element.Id),StringComparer.Ordinal))
            MaterializeOwner(ManagedDeclarationNames.ManifestFor(manifest,files,group.Key),files,group.ToArray());
    }
    static void MaterializeOwner(string manifest,Dictionary<string,byte[]> files,Element[] definitions)
    {
        byte[] prior=files[manifest];string text=LegacyRead.Decode(prior);
        foreach(var element in definitions)
        {
            string name=element.Id.Split("::")[1],path=Path.Combine(Path.GetDirectoryName(manifest)!,FileName(name));
            var registered=new Parser(text,manifest).ParseManifest();
            if(registered.Elements.TryGetValue(name,out var original))
            {
                if(original.Kind!="enum")throw new InvalidDataException("Captured Kind locator differs");
                ManagedCapturedContract.MaterializeKind(Path.GetFullPath(Path.Combine(Path.GetDirectoryName(manifest)!,original.Path)),files,element);
                continue;
            }
            string source=TransferSource(element);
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

internal sealed partial class TypedDataCatalog
{
    // The same member ID is valid in different enums. Only discard a text
    // match after resolving its complete, confirmed native field contract.
    internal bool? UsesKindMember(RevisionTarget key,JsonElement transport,string kind,HashSet<string> removed)
    {
        try
        {
            var entry=Find(key);
            var field=entry?.Contract;
            if(field is null&&createdObjects.TryGetValue(key.ObjectId,out var schema))
                field=registry.Effective(schema).Fields.GetValueOrDefault(key.FieldId);
            if(field is null)return null;
            if(field.Kind=="general"&&field.Cardinality=="single")return false;
            var native=entry is {RawRoot:false}?EffectiveNative(transport):NativeText(transport);
            return native is {} value&&Visit(field,value,0);
        }
        catch(Exception error) when(error is BuildError or JsonException or InvalidOperationException or InvalidDataException or KeyNotFoundException)
        {return null;}

        bool Visit(SchemaField f,JsonElement node,int depth)
        {
            if(depth>64)return true;
            if(f.Cardinality=="multiple")
                return node.ValueKind!=JsonValueKind.Array||node.EnumerateArray().Any(x=>Visit(f with{Cardinality="single"},x,depth+1));
            if(f.Kind=="enum")return node.ValueKind!=JsonValueKind.String||f.Type==kind&&removed.Contains(node.GetString()!);
            if(f.Kind!="compound")return f.Kind is not ("reference" or "function" or "general");
            var members=registry.Effective(f.Type).Fields;
            return node.ValueKind!=JsonValueKind.Object||node.EnumerateObject().Any(x=>
                !members.TryGetValue(x.Name,out var member)||Visit(member,x.Value,depth+1));
        }
    }
}
