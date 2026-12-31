using Confectory.Headless.Legacy;
using System.Text.Json;
using Confectory.Core;

// CLR shapes are derived from the original nominal contract generator.
// No live reference is fabricated from an object ID or value snapshot.
internal sealed record ContextValueContract(string Type,string? Information,ContextValueContract.ContextValueMember[] Members,string[]? EnumIds)
{
    internal sealed record ContextValueMember(string Name,ContextValueContract Contract);
    public static bool Primitive(string type)=>type is "int" or "long" or "float" or "double" or "bool" or "string";
    internal static ContextValueContract ProjectInput(string type)=>ValueArrayContract.Supports(type)
        ? new(type,null,[],null):Shape(type,[]);
    public static ContextValueContract Shape(string type,IReadOnlyList<InformationStructs.Definition> definitions,int depth=0,bool allowReference=false)
    {
        if(depth>8)throw new InvalidDataException("Nested input depth exceeds limit");
        if(Primitive(type)||type=="void")return new(type,null,[],null);
        if(allowReference&&depth==0&&ValueArrayContract.Supports(type))return ProjectInput(type);
        var element=allowReference&&depth==0&&InformationReferences.IsType(type)?InformationStructs.BaseType(type):type;
        var definition=definitions.SingleOrDefault(item=>item.ClrType==element);
        if(allowReference&&depth==0&&definition is {Kind:"reference"})return new(type,definition.Id,[],null);
        if(definition is null||definition.Kind is not ("schema" or "enum")||definition.PublicContracts?.Count>0)
            throw new InvalidDataException("Live reference, module, function and array inputs require a native runtime session");
        return new(type,definition.Id,definition.Fields.Select(field=>new ContextValueMember(field.Name,Shape(field.Type,definitions,depth+1))).ToArray(),
            definition.Kind=="enum"?new[]{""}.Concat(definition.Members!.Select(member=>member!["id"]!.GetValue<string>())).Distinct(StringComparer.Ordinal).ToArray():null);
    }
    public bool IsReference=>InformationReferences.IsType(Type);
    public bool IsReferenceArray=>IsReference&&Type.EndsWith("[]",StringComparison.Ordinal);
    public string? ReferenceType=>IsReference?InformationStructs.BaseType(Type):null;
    public ContextReferenceSource[] ReferenceItems(JsonElement value)
    {
        if(!IsReference)throw new InvalidDataException("Selected reference contract required");
        if(!IsReferenceArray)return [ContextReferenceSource.Read(value)];
        if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>ValueArrayContract.Limit)
            throw new InvalidDataException("Bounded explicit reference array required");
        return value.EnumerateArray().Select(ContextReferenceSource.Read).ToArray();
    }
    public bool IsValueObject=>Information is not null&&EnumIds is null&&!IsReference;
    public JsonElement Normalize(JsonElement value,IReadOnlyCollection<string> selected,bool binding=true)
    {
        if(ValueArrayContract.Supports(Type)){
            _=ValueArrayContract.Decode(Type,value);
            return value.Clone();
        }
        if(IsReference)
        {
            if(!binding||ReferenceItems(value).Any(source=>source.ReturnType!=ReferenceType||!selected.Contains(source.Owner,StringComparer.Ordinal)))
                throw new InvalidDataException("Select a matching reference provider from the confirmed objects");
            return value.Clone();
        }
        if(binding&&IsValueObject&&ObjectBinding(value) is { } id)
        {
            if(!selected.Contains(id,StringComparer.Ordinal))throw new InvalidDataException("Bound object must be in the selected confirmed objects");
            return value.Clone();
        }
        if(Type=="long"&&value.ValueKind==JsonValueKind.String&&long.TryParse(value.GetString(),System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out long wide))
            value=JsonSerializer.SerializeToElement(wide);
        if(IsValueObject)
        {
            if(value.ValueKind!=JsonValueKind.Object)throw new InvalidDataException("Exact information member object required");
            var values=value.EnumerateObject().ToDictionary(pair=>pair.Name,pair=>pair.Value,StringComparer.Ordinal);
            if(values.Count!=Members.Length||Members.Any(member=>!values.ContainsKey(member.Name)))throw new InvalidDataException("Exact information field names required");
            return JsonSerializer.SerializeToElement(Members.ToDictionary(member=>member.Name,member=>member.Contract.Normalize(values[member.Name],selected,binding),StringComparer.Ordinal));
        }
        bool valid=EnumIds is not null?value.ValueKind==JsonValueKind.String&&EnumIds.Contains(value.GetString(),StringComparer.Ordinal):Type switch
        {
            "int"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _),
            "long"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out _),
            "float"=>value.ValueKind==JsonValueKind.Number&&value.TryGetSingle(out float f)&&float.IsFinite(f),
            "double"=>value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out double d)&&double.IsFinite(d),
            "bool"=>value.ValueKind is JsonValueKind.True or JsonValueKind.False,
            "string"=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:<=4096},
            _=>false
        };
        return valid?value.Clone():throw new InvalidDataException("Invalid typed context input: "+Type);
    }
    public static string? ObjectBinding(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==1&&
        value.TryGetProperty("$object",out var id)&&id.ValueKind==JsonValueKind.String?id.GetString():null;
    // Walk the same normalized typed tree at request validation and at
    // execution. A selected object always substitutes one whole nominal value.
    public JsonElement Resolve(JsonElement value,Func<ContextValueContract,string,JsonElement> lookup)
    {
        if(!IsValueObject)return value;
        if(ObjectBinding(value) is { } id)return lookup(this,id);
        return JsonSerializer.SerializeToElement(Members.ToDictionary(member=>member.Name,
            member=>member.Contract.Resolve(value.GetProperty(member.Name),lookup),StringComparer.Ordinal));
    }
    public JsonElement Bind(Registry registry,string id)
    {
        if(!IsValueObject)throw new InvalidDataException("Expected an information value contract");
        var owner=registry.Effective(registry.Get(id,"object").Id);
        bool Matches(string schema)
        {
            for(string? current=schema;current is not null;current=registry.Get(current,"schema").Parent)
                if(current==Information)return true;
            return false;
        }
        if(!owner.Uses.Any(use=>use.Kind=="schema"&&Matches(use.Id)))throw new InvalidDataException("Selected object does not apply the required nominal information definition");
        var fields=SchemaContracts.Fields(registry,id);var definition=registry.Effective(Information!);
        foreach(var pair in definition.Fields)
            if(!fields.TryGetValue(pair.Key,out var actual)||actual.Origin!=pair.Value.Origin||actual.Kind!=pair.Value.Kind||actual.Type!=pair.Value.Type||actual.Cardinality!=pair.Value.Cardinality)
                throw new InvalidDataException("Selected information field contract differs");
        _=SchemaContracts.Validate(registry,id);
        JsonElement Read(ContextValueContract contract,SchemaDatum datum)
        {
            if(contract.IsValueObject)
            {
                if(datum.Kind!="compound"||datum.Members is null)throw new InvalidDataException("Explicit compound data required");
                return ReadMembers(contract,datum.Members);
            }
            return datum.Scalar is { } scalar?contract.Normalize(scalar,[],false):throw new InvalidDataException("Explicit value required; a live reference is not a value snapshot");
        }
        JsonElement ReadMembers(ContextValueContract contract,Dictionary<string,SchemaDatum> data)=>
            JsonSerializer.SerializeToElement(contract.Members.ToDictionary(member=>member.Name,member=>data.TryGetValue(member.Name,out var datum)?
                Read(member.Contract,datum):throw new InvalidDataException("Missing confirmed information value: "+member.Name),StringComparer.Ordinal));
        return ReadMembers(this,owner.Data);
    }
}
