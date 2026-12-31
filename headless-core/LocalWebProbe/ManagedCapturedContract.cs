using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Exact source token replacement only at explicit private reconstruction.
// Admission verifies the native parser location and the exact literal form;
// source files and Build are never accessed during ordinary journal Save.
internal static class ManagedCapturedContract
{
    static readonly Regex MemberToken=new(@"\Avalue\s+editorEnumValues\s*=\s*(?<value>""(?:[^""\\]|\\.)*"")\s*;",RegexOptions.CultureInvariant);
    static (int Start,int Length)? KindToken(Element element,string text)
    {
        if(!element.Values.TryGetValue(EnumDefinition.MembersKey,out var members)||members.Value.ValueKind!=JsonValueKind.String)return null;
        int start=LegacyScalarEdit.Offset(text,members.Loc);
        var match=MemberToken.Match(text[start..]);
        if(!match.Success||JsonSerializer.Deserialize<string>(match.Groups["value"].Value)!=members.Value.GetString())return null;
        return (start+match.Groups["value"].Index,match.Groups["value"].Length);
    }
    static (int Start,int Length)? ProviderToken(Element element,string function,string text)
    {
        if(!element.Defaults.TryGetValue(function,out var provider))return null;
        int start=LegacyScalarEdit.Offset(text,provider.Loc);
        var match=Regex.Match(text[start..],@"\Adefault\s+"+Regex.Escape(function)+@"\s+with\s+(?<value>"+Regex.Escape(provider.Id)+@")\s*;",RegexOptions.CultureInvariant);
        return match.Success?(start+match.Groups["value"].Index,match.Groups["value"].Length):null;
    }
    public static bool KindEligible(Element element,string text)
    {
        try{return element.Values.TryGetValue(EnumDefinition.ProfileKey,out var profile)&&profile.Value.GetString()==EnumNumbers.Profile&&
            EnumDefinition.Members(element) is {Count:>=1 and <=64} members&&members.All(row=>row!.AsObject().Count==2)&&
            KindToken(element,text) is not null;}
        catch(Exception error)when(error is BuildError or InvalidOperationException or JsonException or InvalidDataException or ArgumentException){return false;}
    }
    public static bool ModuleEligible(Element element,string text)=>element.Defaults.Count>0&&element.Defaults.Keys.All(function=>ProviderToken(element,function,text) is not null);
    public static void MaterializeKind(string path,Dictionary<string,byte[]> files,Element value)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);var before=new Parser(text,path).ParseElement();
        if(!KindAuthoring.PreservesMembers(before,value,false)||KindToken(before,text) is not { } token)
            throw new InvalidDataException("Unproved captured Kind shape or token");
        string prior=before.Values[EnumDefinition.MembersKey].Value.GetString()!,next=value.Values[EnumDefinition.MembersKey].Value.GetString()!;
        if(prior==next)return;
        string edited=text.Remove(token.Start,token.Length).Insert(token.Start,JsonSerializer.Serialize(next));
        var after=new Parser(edited,path).ParseElement();
        if(!KindAuthoring.PreservesMembers(before,after,false)||after.Values[EnumDefinition.MembersKey].Value.GetString()!=next)
            throw new InvalidDataException("Captured Kind reconstruction differs");
        byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
    public static void MaterializeModule(string path,Dictionary<string,byte[]> files,Element value)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);var before=new Parser(text,path).ParseElement();
        if(before.Id!=value.Id||before.Kind!="module"||before.Requires.Count!=value.Requires.Count||
            before.Requires.Any(row=>!value.Requires.TryGetValue(row.Key,out var requirement)||!requirement.Signature.Matches(row.Value.Signature))||
            !before.Defaults.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(value.Defaults.Keys))
            throw new InvalidDataException("Captured module contract changed");
        var edits=new List<(int Start,int Length,string Value)>();
        foreach(var (function,provider) in value.Defaults)
            if(before.Defaults[function].Id!=provider.Id)
            {
                if(ProviderToken(before,function,text) is not { } token)throw new InvalidDataException("Captured module provider token differs");
                edits.Add((token.Start,token.Length,provider.Id));
            }
        if(edits.Count==0)return;
        foreach(var edit in edits.OrderByDescending(e=>e.Start))text=text.Remove(edit.Start,edit.Length).Insert(edit.Start,edit.Value);
        var after=new Parser(text,path).ParseElement();
        if(after.Id!=value.Id||after.Requires.Count!=before.Requires.Count||
            before.Requires.Any(row=>!after.Requires.TryGetValue(row.Key,out var requirement)||!requirement.Signature.Matches(row.Value.Signature))||
            after.Defaults.Any(row=>!value.Defaults.TryGetValue(row.Key,out var provider)||provider.Id!=row.Value.Id))
            throw new InvalidDataException("Captured module provider reconstruction differs");
        byte[] bytes=LegacyRead.Encode(text,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
    static (int Start,int Length)? FieldStatement(Element schema,string name,string text)
    {
        if(!schema.Fields.TryGetValue(name,out var field)||field.Cardinality!="single"||field.Kind!="general"||field.Type is not ("int" or "string" or "bool"))return null;
        int start=LegacyScalarEdit.Offset(text,field.Loc);
        var match=Regex.Match(text[start..],@"\Afield\s+"+Regex.Escape(name)+@"\s+single\s+general\s+"+Regex.Escape(field.Type)+@"\s*;",RegexOptions.CultureInvariant);
        return match.Success?(start,match.Length):null;
    }
    static (int Start,int Length)? DataStatement(Element owner,string name,string text)
    {
        if(!owner.Data.TryGetValue(name,out var datum)||datum.Scalar is not { } scalar)return null;
        int start=LegacyScalarEdit.Offset(text,datum.Loc);
        var prefix=Regex.Match(text[..start],@"(?<![A-Za-z0-9_])data\s+"+Regex.Escape(name)+@"\s*=\s*\z",RegexOptions.CultureInvariant);
        var literal=LegacyScalarEdit.ScalarToken.Match(text,start);
        if(!prefix.Success||!literal.Success||literal.Index!=start||!JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(literal.Value),scalar))return null;
        var suffix=Regex.Match(text[(start+literal.Length)..],@"\A\s*;",RegexOptions.CultureInvariant);
        return suffix.Success?(prefix.Index,start+literal.Length+suffix.Length-prefix.Index):null;
    }
    public static bool FieldRemovalEligible(Element schema,string text,Element[] owners,Func<Element,string> read,IEnumerable<string>? fields=null)
    {
        try{return (fields??schema.Fields.Keys).All(name=>FieldStatement(schema,name,text) is not null&&owners.All(owner=>DataStatement(owner,name,read(owner)) is not null));}
        catch(Exception error)when(error is InvalidDataException or ArgumentException or JsonException or BuildError){return false;}
    }
    public static void RemoveSchemaField(string path,Dictionary<string,byte[]> files,string id,string name,string type)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);
        var before=new Parser(text,path).ParseElement();
        if(before.Id!=id||before.Kind!="schema"||before.Parent is not null||!before.Fields.TryGetValue(name,out var field)||field.Type!=type||FieldStatement(before,name,text) is not { } token)
            throw new InvalidDataException("Exact captured field removal unavailable");
        var edited=text.Remove(token.Start,token.Length);var after=new Parser(edited,path).ParseElement();
        if(after.Id!=id||after.Fields.Count!=before.Fields.Count-1||after.Fields.ContainsKey(name)||
           after.Fields.Any(row=>!before.Fields.TryGetValue(row.Key,out var prior)||prior.Type!=row.Value.Type||prior.Kind!=row.Value.Kind||prior.Cardinality!=row.Value.Cardinality))
            throw new InvalidDataException("Captured field removal differs");
        byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
    public static void RemoveConsumerField(string path,Dictionary<string,byte[]> files,string owner,string schema,string name)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);var before=new Parser(text,path).ParseElement();
        if(before.Id!=owner||before.Kind!="object"||before.Parent is not null||before.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema||
            DataStatement(before,name,text) is not { } token)throw new InvalidDataException("Exact captured consumer removal unavailable");
        var edited=text.Remove(token.Start,token.Length);var after=new Parser(edited,path).ParseElement();
        if(after.Id!=owner||after.Data.ContainsKey(name)||after.Data.Count!=before.Data.Count-1||
            after.Data.Any(row=>!before.Data.TryGetValue(row.Key,out var prior)||!LegacyTypedDataEdit.Same(prior,row.Value)))
            throw new InvalidDataException("Captured consumer removal differs");
        byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
    public static void AppendSchemaField(string path,Dictionary<string,byte[]> files,string schema,string field,string type)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);
        var before=new Parser(text,path).ParseElement();
        if(before.Id!=schema||before.Kind!="schema"||before.Parent is not null||before.Fields.ContainsKey(field)||type is not ("int" or "string" or "bool"))
            throw new InvalidDataException("Captured schema insertion not admitted");
        DirectSchemaSave.ValidateField(schema,field,type);
        string edited=LegacyDirectDataEdit.InsertStatement(text,$"field {field} single general {type};");
        var after=new Parser(edited,path).ParseElement();
        if(after.Id!=schema||after.Fields.Count!=before.Fields.Count+1||
            before.Fields.Any(row=>!after.Fields.TryGetValue(row.Key,out var retained)||retained!=row.Value)||
            !after.Fields.TryGetValue(field,out var added)||added.Type!=type||added.Kind!="general"||added.Cardinality!="single")
            throw new InvalidDataException("Captured schema insertion differs");
        byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
    public static void AppendConsumerField(string path,Dictionary<string,byte[]> files,string owner,string schema,string field,string type,JsonElement value)
    {
        byte[] original=files[path];string text=LegacyRead.Decode(original);
        var before=new Parser(text,path).ParseElement();
        if(before.Id!=owner||before.Kind!="object"||before.Parent is not null||before.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema||
            before.Data.ContainsKey(field)||!TargetProjectBaseline.AdmissibleEdit(type,value))
            throw new InvalidDataException("Captured consumer insertion not admitted");
        string edited=LegacyDirectDataEdit.InsertStatement(text,$"data {field} = {SchemaContracts.FormatDatum(SchemaContracts.FromTransport(value,owner))};");
        var after=new Parser(edited,path).ParseElement();
        if(after.Id!=owner||after.Data.Count!=before.Data.Count+1||!CreatedValue.Same(after.Data[field],type,value,owner)||
            before.Data.Any(row=>!after.Data.TryGetValue(row.Key,out var retained)||!LegacyTypedDataEdit.Same(row.Value,retained)))
            throw new InvalidDataException("Captured consumer insertion differs");
        byte[] bytes=LegacyRead.Encode(edited,LegacyRead.HasBom(original));File.WriteAllBytes(path,bytes);files[path]=bytes;
    }
}
