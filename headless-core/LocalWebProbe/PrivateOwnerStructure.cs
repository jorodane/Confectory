using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// The native wide owner operation is deliberately bounded to the captured
// direct primitive owner, one compatible local parent and one direct
// module. The new field is a separate OWNER-PRIVATE native schema, never a
// mutation of the shared schema. A single receipt is the only authority.
internal sealed class PrivateOwnerStructure
{
    public const string Form="$private-owner-form",Type="private-owner-structure",Prefix="$private-owner-structure:",ValuePrefix="$private-owner-value:";
    internal sealed record Address(string Owner,string Parent,string Module,string Key);
    internal sealed record Owner(string Id,string Schema,string[] Fields,string[] Parents);
    internal sealed record Receipt(RevisionTarget Marker,Address Address,string Type,JsonElement Value,long Version,long ValueVersion,bool Active,RevisionTarget[] Copies);
    internal sealed record Plan(Receipt Next,RevisionChange[] Changes,Element Candidate,Element? Schema);
    readonly TypedDataCatalog typed;
    readonly ContractAuthoring contracts;
    readonly ObjectCreationSpec? creation;
    readonly Dictionary<string,Owner> owners;
    readonly Dictionary<string,Receipt> records=new(StringComparer.Ordinal);
    readonly HashSet<string> originalPaths;
    readonly Dictionary<string,Owner[]> watches;
    readonly HashSet<string> invalidOwners=new(StringComparer.Ordinal);
    readonly HashSet<string> protectedSchemas=new(StringComparer.Ordinal);
    readonly HashSet<string> protectedParents=new(StringComparer.Ordinal),protectedModules=new(StringComparer.Ordinal);
    static readonly Regex IdPattern=new(@"\A[A-Za-z_][A-Za-z_0-9.]*::[A-Za-z_][A-Za-z_0-9]*\z",RegexOptions.CultureInvariant);
    static readonly Regex KeyPattern=new(@"\A[A-Za-z_][A-Za-z_0-9]{0,31}\z",RegexOptions.CultureInvariant);
    public PrivateOwnerStructure(TypedDataCatalog typed,ContractAuthoring contracts,ObjectCreationSpec? creation,ReconstructionInputs? inputs)
    {
        this.typed=typed;this.contracts=contracts;this.creation=creation;
        owners=inputs?.Selection is {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope}?typed.PrivateStructureOwners():[];
        originalPaths=(inputs?.Files.Keys.AsEnumerable()??Enumerable.Empty<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string directory=inputs?.Selection is { } selection?DeclarationInventory.DirectoryPart(selection.Project):"";
        if(directory.Length!=0)originalPaths=originalPaths.Where(path=>path.StartsWith(directory+"/",StringComparison.OrdinalIgnoreCase)).Select(path=>path[(directory.Length+1)..]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        watches=owners.Values.SelectMany(owner=>owner.Parents.Append(owner.Id).Append(owner.Schema).Select(id=>(Id:id,Owner:owner)))
            .GroupBy(row=>row.Id,StringComparer.Ordinal).ToDictionary(group=>group.Key,group=>group.Select(row=>row.Owner).Distinct().ToArray(),StringComparer.Ordinal);
    }
    public static bool IsMarker(RevisionTarget target)=>target.FieldId.StartsWith(Prefix,StringComparison.Ordinal);
    public static bool IsValue(RevisionTarget target)=>target.FieldId.StartsWith(ValuePrefix,StringComparison.Ordinal);
    public static Address? Read(RevisionTarget target)
    {
        if(!IsMarker(target)||target.FieldId.Length>256||target.FieldId[Prefix.Length..].Split('|') is not [var parent,var module,var key]||
            parent==target.ObjectId||parent.Length>100||module.Length>100||!IdPattern.IsMatch(parent)||!IdPattern.IsMatch(module)||!KeyPattern.IsMatch(key))return null;
        return new(target.ObjectId,parent,module,key);
    }
    static JsonElement J<T>(T value)=>JsonSerializer.SerializeToElement(value);
    static string SchemaId(Address a)=>OwnedInformationIdentity.ChildId(a.Owner,["$properties",a.Key]);
    static RevisionTarget ValueTarget(Address a)=>new(a.Owner,ValuePrefix+a.Key);
    static RevisionTarget ParentTarget(Address a)=>new(a.Owner,SemanticDeclarationCreation.Parent);
    static RevisionTarget ModuleTarget(Address a)=>new(a.Owner,ContractAuthoring.Attachment);
    static bool Primitive(string type)=>type is "int" or "long" or "double" or "float" or "bool" or "string";
    static string SchemaFile(Address a)=>"elements/"+SchemaId(a)[(PackPaths.Namespace(a.Owner).Length+2)..]+".celem";
    public Receipt? Record(string owner)=>records.GetValueOrDefault(owner);
    public bool HasOwner(string owner)=>owners.ContainsKey(owner);
    public bool LockedOwner(string owner)=>records.ContainsKey(owner);
    public string[] Parents(string owner)=>owners.GetValueOrDefault(owner)?.Parents??[];
    public string[] Modules(string owner)=>HasOwner(owner)?contracts.DirectPrivateModules():[];
    public bool EligibleOwner(string owner)=>owners.ContainsKey(owner)&&!invalidOwners.Contains(owner)&&!protectedParents.Contains(owner)&&
        (!records.ContainsKey(owner)?!contracts.Attachments.ContainsKey(owner)&&typed.PrivateStructureStillDirect(owners[owner]):true);
    public bool Available(RevisionTarget target)=>Read(target) is { } a&&EligibleOwner(a.Owner)&&owners[a.Owner].Parents.Contains(a.Parent,StringComparer.Ordinal)&&!LockedOwner(a.Parent)&&
        contracts.DirectPrivateModules().Contains(a.Module,StringComparer.Ordinal)&&!owners[a.Owner].Fields.Contains(a.Key,StringComparer.Ordinal)&&
        (!records.TryGetValue(a.Owner,out var old)?!originalPaths.Contains(SchemaFile(a))&&typed.PrivateStructureSchemaFree(SchemaId(a)):old.Marker==target);
    public bool CanGroupCopy(RevisionTarget target)=>PrivateSlotCopy.Read(target) is { } a&&EligibleOwner(a.Owner)&&
        (records.TryGetValue(a.Owner,out var receipt)?receipt.Copies.Contains(target):contracts.DirectPrivateModules().Any(m=>contracts.DirectPrivateSlot(a.Owner,m,target.ObjectId)!=null));
    public RevisionTarget[] Affected(RevisionTarget target)
    {
        if(Read(target) is not { } a||!owners.TryGetValue(a.Owner,out var owner))return [];
        return [ParentTarget(a),ModuleTarget(a),ValueTarget(a),new(a.Parent,"$extends"),new(a.Parent,ContractAuthoring.Attachment),
            new(owner.Schema,"$schema-state"),new(owner.Schema,ContractAuthoring.Fields),
            ..owner.Fields.Select(field=>new RevisionTarget(a.Owner,field)),
            ..contracts.DirectPrivateBasis(a.Owner,a.Module)];
    }
    public bool Shape(RevisionTarget target,JsonElement value)
    {
        if(IsMarker(target))return Read(target) is { } a&&HasOwner(a.Owner)&&value.ValueKind==JsonValueKind.Object&&value.GetRawText().Length<=4096;
        if(!HasOwner(target.ObjectId))return false;
        if(IsValue(target))return KeyPattern.IsMatch(target.FieldId[ValuePrefix.Length..])&&
            (value.ValueKind==JsonValueKind.Null||new[]{"int","long","double","float","bool","string"}.Any(type=>Scalar(type,value)));
        return target.FieldId is SemanticDeclarationCreation.Parent or ContractAuthoring.Attachment&&value.ValueKind==JsonValueKind.String&&
            (value.GetString()==""||value.GetString() is {Length:<=100} id&&IdPattern.IsMatch(id));
    }
    public bool CanValue(RevisionTarget target)=>records.TryGetValue(target.ObjectId,out var row)&&row.Active&&target==ValueTarget(row.Address);
    static bool Scalar(string type,JsonElement value)
    {
        if(type=="long")return value.ValueKind==JsonValueKind.String&&long.TryParse(value.GetString(),System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out long n)&&n.ToString(System.Globalization.CultureInfo.InvariantCulture)==value.GetString()||
            value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out _);
        return Primitive(type)&&TargetProjectBaseline.AdmissibleEdit(type,value);
    }
    static JsonElement Native(string type,JsonElement value)=>type=="long"&&value.ValueKind==JsonValueKind.String?
        JsonSerializer.SerializeToElement(long.Parse(value.GetString()!,System.Globalization.CultureInfo.InvariantCulture)):value.Clone();
    public bool ValidValue(RevisionTarget target,JsonElement value)=>CanValue(target)&&Scalar(records[target.ObjectId].Type,value)&&typed.ValidatePrivateStructureValue(records[target.ObjectId].Address,Native(records[target.ObjectId].Type,value));
    public TargetProjectField? Field(string owner,RevisionJournal journal)=>Record(owner) is {Active:true} row?
        new(ValueTarget(row.Address).FieldId,row.Type,true,journal.Get(ValueTarget(row.Address)).Value.Clone()):null;
    public string? CurrentParent(string owner)=>Record(owner) is {Active:true} row?row.Address.Parent:Record(owner) is null?null:"";
    public IEnumerable<string> RecordedOwners=>records.Keys;
    public bool IsFormOwner(string owner)=>EligibleOwner(owner)&&Parents(owner).Length>0&&Modules(owner).Length>0;
    public Plan? Prepare(RevisionTarget marker,JsonElement command,RevisionTarget[] copies,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!Available(marker)||Read(marker) is not { } a||copies.Length is <1 or >8||copies.Any(t=>PrivateSlotCopy.Read(t)?.Owner!=a.Owner)||
            copies.Any(t=>contracts.DirectPrivateSlot(a.Owner,a.Module,t.ObjectId) is null)||command.ValueKind!=JsonValueKind.Object)return null;
        var old=Record(a.Owner);string type;JsonElement value;bool active;
        long version=get(marker)?.Version??0,valueVersion=get(ValueTarget(a))?.Version??0;
        if(old is null)
        {
            if(version!=0||valueVersion!=0||get(ParentTarget(a))?.Value.GetString() is {Length:>0}||get(ModuleTarget(a))?.Value.GetString() is {Length:>0}||
                !command.EnumerateObject().Select(row=>row.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"op","type","value"})||
                command.GetProperty("op").GetString()!="apply"||command.GetProperty("type").GetString() is not { } selected||
                !Primitive(selected)||!Scalar(selected,command.GetProperty("value")))return null;
            type=selected;value=command.GetProperty("value").Clone();active=true;
        }
        else
        {
            if(old.Marker!=marker||version!=old.Version||valueVersion!=old.ValueVersion||!copies.SequenceEqual(old.Copies)||
                !command.EnumerateObject().Select(row=>row.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"op","revision"})||
                command.GetProperty("op").GetString()!="undo"||!command.GetProperty("revision").TryGetInt64(out long requested)||requested!=version||
                get(ParentTarget(a))?.Value.GetString()!=(old.Active?a.Parent:"")||
                get(ModuleTarget(a))?.Value.GetString()!=(old.Active?a.Module:""))return null;
            type=old.Type;value=old.Value.Clone();active=!old.Active;
        }
        if(!typed.PrivateStructureCompatible(owners[a.Owner],a.Parent,old))return null;
        var schema=PrivateSchema(a,type);
        var candidate=typed.PrivateStructureCandidate(owners[a.Owner],a,active,schema,Native(type,value),get);
        if(candidate is null)return null;
        var changes=new[]{new RevisionChange(marker,version,command.Clone()),
            new RevisionChange(ParentTarget(a),get(ParentTarget(a))?.Version??0,J(active?a.Parent:"")),
            new RevisionChange(ModuleTarget(a),get(ModuleTarget(a))?.Version??0,J(active?a.Module:"")),
            new RevisionChange(ValueTarget(a),valueVersion,active?value:J<object?>(null))};
        return new(new(marker,a,type,value,version+1,valueVersion+1,active,copies),changes,candidate,active?schema:null);
    }
    static Element PrivateSchema(Address a,string type)
    {
        var e=new Element{Id=SchemaId(a),Kind="schema"};
        e.Values.Add(OwnedInformationIdentity.Marker,new(J(OwnedInformationIdentity.Tag(a.Owner,["$properties",a.Key])),e.Id,new()));
        e.Fields.Add(a.Key,new("single","general",type,e.Id,new()));return e;
    }
    public void Apply(Plan plan)
    {
        var row=plan.Next;
        typed.RegisterPrivateStructure(plan.Candidate,plan.Schema,SchemaId(row.Address));
        contracts.RegisterStructuralAttachment(row.Address.Owner,row.Active?row.Address.Module:"");
        records[row.Address.Owner]=row;
        protectedSchemas.Add(owners[row.Address.Owner].Schema);protectedParents.Add(row.Address.Parent);protectedModules.Add(row.Address.Module);
    }
    public bool AllowsIndependent(RevisionCommit commit)
    {
        if(commit.Changes.Any(c=>IsMarker(c.Target)))return commit.Changes.Any(c=>PrivateSlotCopy.Target(c.Target));
        foreach(var c in commit.Changes)
        {
            var t=c.Target;
            if(IsMarker(t)||IsValue(t)&&!ValidValue(t,c.Value))return false;
            if(records.ContainsKey(t.ObjectId)&&t.FieldId is SemanticDeclarationCreation.Parent or ContractAuthoring.Attachment)return false;
            if((protectedParents.Contains(t.ObjectId)||protectedModules.Contains(t.ObjectId))&&t.FieldId.StartsWith('$'))return false;
            if(protectedSchemas.Contains(t.ObjectId)||creation?.MarkerName(t) is { } key&&protectedSchemas.Contains(creation.SchemaFor(key)))return false;
            if(SemanticDeclarationCreation.IsRelation(t)&&records.ContainsKey(SemanticDeclarationCreation.RelationDestination(t)))return false;
        }
        return true;
    }
    public void Observe(RevisionCommit commit)
    {
        // Before a wide group, arbitrary changes to the admitted native
        // owner/parent/schema invalidate its frozen eligibility. No scan
        // during ordinary Save: only the changed target IDs are examined.
        if(commit.Changes.Any(c=>IsMarker(c.Target)))return;
        foreach(var c in commit.Changes)
        {
            if(IsValue(c.Target)&&CanValue(c.Target)){typed.RegisterPrivateStructureValue(records[c.Target.ObjectId].Address,Native(records[c.Target.ObjectId].Type,c.Value));continue;}
            if(c.Target.FieldId.StartsWith('$')||c.Target.FieldId.Contains(':'))
                foreach(var owner in (watches.GetValueOrDefault(c.Target.ObjectId)??[]).Concat(
                    creation?.MarkerName(c.Target) is { } k?watches.GetValueOrDefault(creation.SchemaFor(k))??[]:[]).Distinct())
                    if(!records.ContainsKey(owner.Id))invalidOwners.Add(owner.Id);
        }
    }
    internal sealed record Materialization(Address Address,TypedDataCatalog.OwnedTreeAuthoring.NativeMaterialization Tree,string[] Providers);
    public Materialization[] Materializations(RevisionJournal journal,Func<RevisionTarget,string?> provider)=>records.Values.Where(row=>row.Active).Select(row=>
        new Materialization(row.Address,new(row.Address.Owner,row.Address.Key,SchemaId(row.Address),[PrivateSchema(row.Address,row.Type)],
            Native(row.Type,journal.Get(ValueTarget(row.Address)).Value),[],false),row.Copies.Select(copy=>provider(copy)??throw new InvalidDataException("Missing structural private slot")).ToArray())).ToArray();
    static readonly Regex HeaderTokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*|[{};=]|[^\s]",RegexOptions.CultureInvariant);
    public static void Materialize(string manifest,Dictionary<string,byte[]> files,Materialization[] rows)
    {
        if(rows.Length==0)return;
        // This exact new owned schema is materialized while the captured
        // owner is still direct. The parent and module clauses are then
        // applied to that same detached build candidate, never the source.
        OwnedTreeMaterializer.Materialize(manifest,files,rows.Select(row=>row.Tree).ToArray());
        var registration=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        string directory=Path.GetDirectoryName(manifest)!;
        foreach(var row in rows)
        {
            string local=row.Address.Owner[(registration.Namespace.Length+2)..];
            if(!registration.Elements.TryGetValue(local,out var locator)||locator.Kind!="object")throw new InvalidDataException("Mixed owner registration missing");
            string path=Path.GetFullPath(Path.Combine(directory,locator.Path));byte[] bytes=files[path];string text=LegacyRead.Decode(bytes);
            var before=new Parser(text,path).ParseElement();
            if(before.Id!=row.Address.Owner||before.Parent is not null||before.Modules.Count!=0||before.Provides.Count!=0)throw new InvalidDataException("Mixed owner baseline differs");
            var tokens=HeaderTokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
            int brace=Array.FindIndex(tokens,token=>token.Value=="{");
            if(brace<1||string.Concat(tokens[..brace].Select(token=>token.Value))!="object"+before.Id)throw new InvalidDataException("Exact mixed owner header required");
            string edited=text.Insert(tokens[brace].Index," extends "+row.Address.Parent+" ");
            var after=new Parser(edited,path).ParseElement();
            if(after.Id!=before.Id||after.Parent!=row.Address.Parent)throw new InvalidDataException("Mixed parent reconstruction differs");
            byte[] output=LegacyRead.Encode(edited,LegacyRead.HasBom(bytes));File.WriteAllBytes(path,output);files[path]=output;
        }
    }
    public static void Verify(Registry registry,Materialization[] rows)
    {
        OwnedTreeMaterializer.Verify(registry,rows.Select(row=>row.Tree).ToArray());
        foreach(var row in rows)
        {
            var owner=registry.Get(row.Address.Owner,"object");
            if(owner.Parent!=row.Address.Parent||owner.Modules is not [var module]||module.Id!=row.Address.Module||
                owner.Provides.Count!=row.Providers.Length)throw new InvalidDataException("Mixed owner relation reconstruction differs");
            var expected=row.Providers.Select(id=>registry.Get(id,"implementation")).ToDictionary(e=>e.Function!,e=>e.Id,StringComparer.Ordinal);
            if(expected.Any(pair=>owner.Provides.GetValueOrDefault(pair.Key)?.Id!=pair.Value))throw new InvalidDataException("Mixed owner slot reconstruction differs");
            foreach(string target in registry.Project.Targets.Keys)
            {
                var planner=new Planner(registry,target);
                foreach(string feature in planner.ModulesFor(owner.Id).Required.Keys)planner.Bind(owner.Id,feature);
                if(expected.Any(pair=>!planner.Bindings.TryGetValue(new BindingKey(owner.Id,pair.Key),out var binding)||binding.Implementation!=pair.Value))
                    throw new InvalidDataException("Mixed final provider resolution differs");
            }
        }
    }
}
