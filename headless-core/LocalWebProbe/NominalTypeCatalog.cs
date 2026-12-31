using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Baseline-only type metadata. Derived once from exact registered captured
// declarations, never from browser strings or arbitrary CLR reflection.
internal sealed partial class NominalTypeCatalog
{
    public sealed record Member(string Id,string Name,int? Value,string? ClrMember);
    public sealed record Kind(string Id,string ClrType,string? ShapeHash,Member[] Members)
    {
        public bool Mapped=>ShapeHash is not null;
        public bool Contains(JsonElement value)=>value.ValueKind==JsonValueKind.String&&
            Members.Any(member=>member.Id==value.GetString());
    }
    public sealed record OwnedField(string EnumId,JsonElement Initial);
    readonly Dictionary<string,Kind> kinds=new(StringComparer.Ordinal);
    readonly Dictionary<string,Element> declarations=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,OwnedField> owned=new();
    readonly Dictionary<string,string> typeOwners=new(StringComparer.Ordinal);
    readonly Dictionary<string,bool> supported=new(StringComparer.Ordinal);
    readonly HashSet<string> directPacks=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> accessible=new(StringComparer.Ordinal);

    public static NominalTypeCatalog Admit(ReconstructionInputs inputs)
    {
        var result=new NominalTypeCatalog();
        var manifests=inputs.CatalogManifests().ToArray();
        if(manifests.Length==0)return result;
        result.live=inputs.LiveReader();
        string project=manifests[0].Manifest.Namespace;
        result.directPacks.Add(project);
        foreach(var (manifest,path) in manifests.Skip(1))
            if(manifests[0].Manifest.Dependencies.TryGetValue(manifest.Namespace,out var dependency)&&dependency.Version==manifest.Version)
                result.directPacks.Add(manifest.Namespace);
        foreach(var (manifest,path) in manifests)
        {
            result.accessible.Add(manifest.Namespace,manifests.Where(row=>row.Manifest.Namespace==manifest.Namespace||
                manifest.Dependencies.TryGetValue(row.Manifest.Namespace,out var dep)&&dep.Version==row.Manifest.Version)
                .Select(row=>row.Manifest.Namespace).ToHashSet(StringComparer.Ordinal));
            foreach(var locator in manifest.Elements.Values)
            {
                var element=inputs.CatalogDeclaration(path,locator);
                result.declarations.Add(element.Id,element);
                if(element.Kind is "schema" or "enum" or "module")
                {
                    result.typeOwners.Add(InformationStructs.Type(element.Id),element.Id);
                    if(element.Kind=="schema")result.typeOwners.Add(InformationReferences.Type(element.Id),element.Id);
                }
                if(element.Kind!="enum")continue;
                var members=EnumDefinition.Members(element);
                InformationStructs.Definition? generated=null;
                if(element.Values.TryGetValue(EnumDefinition.ProfileKey,out var profile)&&
                    profile.Value.GetString()==EnumNumbers.Profile)
                    generated=InformationEnums.Generate(element);
                var choices=new List<Member>{new("","선택 없음",generated is null?null:0,generated is null?null:"Unselected")};
                foreach(var member in members)
                {
                    string id=member!["id"]!.GetValue<string>();
                    var actual=generated?.Members?.Single(row=>row?["id"]?.ToString()==id);
                    choices.Add(new(id,member["name"]!.GetValue<string>(),actual?["value"]?.GetValue<int>(),actual?["clrMember"]?.GetValue<string>()));
                }
                result.kinds.Add(element.Id,new(element.Id,InformationStructs.Type(element.Id),generated?.ShapeHash,choices.ToArray()));
            }
        }
        // The writable slice is an existing explicit local leaf value in a
        // single direct schema, with the original native member reservations.
        // No schema/manifest edits, inheritance flattening or enum migration.
        var parents=result.declarations.Values.Select(row=>row.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach(var element in result.declarations.Values.Where(row=>row.Kind=="object"&&
            PackPaths.Namespace(row.Id)==project&&row.Parent is null&&!parents.Contains(row.Id)))
        {
            if(element.Uses is not [var use]||use.Kind!="schema"||
                !result.declarations.TryGetValue(use.Id,out var schema)||schema.Kind!="schema"||schema.Parent is not null)continue;
            foreach(var (name,field) in schema.Fields.Where(pair=>pair.Value.Kind=="enum"&&pair.Value.Cardinality=="single"))
                if(result.kinds.TryGetValue(field.Type,out var kind)&&kind.Mapped&&element.Data.TryGetValue(name,out var datum)&&
                    datum.Kind=="general"&&datum.Origin==element.Id&&datum.Scalar is { } value&&kind.Contains(value))
                    result.owned.Add(new(element.Id,name),new(field.Type,value.Clone()));
        }
        return result;
    }
    // Field paths are derived from the same effective declarations that
    // generate the actual value struct. Never reflect over a supplied type.
    public IEnumerable<InformationStructs.Definition> ValueLayout(string type)
    {
        if(!typeOwners.TryGetValue(type,out var id)||declarations[id].Kind!="schema"||
            InformationStructs.Type(id)!=type||!SupportsBinding(type))return [];
        return InformationStructs.ForDeclarations([new Element {Kind="function",Id=id,Signature=new([],type)}],declarations);
    }
    public string? TypeOwner(string type)=>typeOwners.GetValueOrDefault(InformationStructs.BaseType(type));
    public bool Accessible(string type,string source)=>TypeOwner(type) is { } id&&
        accessible.TryGetValue(PackPaths.Namespace(source),out var packs)&&packs.Contains(PackPaths.Namespace(id));
    public bool SupportsBinding(string type)
    {
        type=InformationStructs.BaseType(type);
        if(supported.TryGetValue(type,out bool proved))return proved;
        if(!typeOwners.TryGetValue(type,out var id)||!directPacks.Contains(PackPaths.Namespace(id)))return false;
        try
        {
            if(declarations[id].Kind=="enum")proved=kinds[id].Mapped&&kinds[id].ClrType==type;
            else
            {
                var request=new Element {Kind="function",Id=id,Signature=new([],type)};
                var shape=InformationStructs.ForDeclarations([request],declarations).Single(row=>row.ClrType==type);
                proved=shape.Id==id&&shape.Kind is "reference" or "schema" or "module";
            }
        }
        catch(BuildError){proved=false;}
        supported.Add(type,proved);return proved;
    }
    public Kind[] BindingKinds(Func<string,bool> permit)=>kinds.Values.Where(kind=>permit(kind.Id)&&SupportsBinding(kind.ClrType))
        .OrderBy(kind=>kind.Id,StringComparer.Ordinal).ToArray();

    public Kind? Find(string id)=>kinds.GetValueOrDefault(id);
    public bool Writable(RevisionTarget target,string enumId,JsonElement original)=>
        owned.TryGetValue(target,out var field)&&field.EnumId==enumId&&JsonElement.DeepEquals(field.Initial,original);
    public bool Valid(string enumId,JsonElement value)=>Find(enumId) is {Mapped:true} kind&&kind.Contains(value);
    public void VerifyProjection(IEnumerable<TargetProjectObject> objects)
    {
        var seen=new HashSet<RevisionTarget>();
        foreach(var item in objects)
            foreach(var field in item.Fields)
            {
                if(field.EnumId is null&&field.Type!="enum")continue;
                var target=new RevisionTarget(item.Id,field.Name);
                if(field.Type!="enum"||field.EnumId is not { } id||Find(id) is not { } kind||!kind.Contains(field.Value)||
                    field.Writable!=Writable(target,id,field.Value)||!seen.Add(target))
                    throw new InvalidDataException("Captured enum projection differs");
            }
        if(owned.Keys.Any(target=>!seen.Contains(target)))throw new InvalidDataException("Missing captured enum field");
    }

    // The two identities are different original Generator APIs. Layouts
    // remain dynamic schema contracts, not a frozen or invented CLR shape.
    public static object Information(string id)=>new
    {
        valueType=InformationStructs.Type(id),valueRepresentation="struct",
        referenceType=InformationReferences.Type(id),referenceRepresentation="readonly struct"
    };
    public object Module(Element module)
    {
        string type=InformationStructs.Type(module.Id);
        try
        {
            // Metadata-only use of the existing declaration-overlay generator,
            // selecting the exact module type without adding a real function.
            var request=new Element {Kind="function",Id=module.Id,Signature=new([],type)};
            var definition=InformationStructs.ForDeclarations([request],declarations).Single(row=>row.ClrType==type);
            return new {clrType=type,representation="interface",supported=true,definition.NativeProfile,definition.ShapeHash,
                methods=definition.Members,dependencies=definition.Dependencies};
        }
        catch(BuildError error)
        {return new {clrType=type,representation="interface",supported=false,diagnostic=error.Diagnostic.Code};}
    }
}
