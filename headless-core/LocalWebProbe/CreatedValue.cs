using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Journal descriptor for a new primitive collection. "long[]" is a
// transport type ID; the native declaration remains "multiple general long".
// Exact numeric text is preserved across the browser and durable history.
internal static class CreatedValue
{
    public static readonly string[] Scalars=["int","string","bool","long","float","double"];
    public static readonly string[] Types=[..Scalars,..Scalars.Select(type=>type+"[]")];
    public const string NominalPrefix="native:";
    public sealed record Nominal(string Cardinality,string Kind,string Id);
    public static bool TryNominal(string type,out Nominal nominal)
    {
        nominal=null!;
        if(!type.StartsWith(NominalPrefix,StringComparison.Ordinal)||type.Length>300)return false;
        var parts=type.Split(':',4);
        if(parts.Length!=4||parts[1] is not ("single" or "multiple")||parts[2] is not ("compound" or "reference" or "enum")||
            !System.Text.RegularExpressions.Regex.IsMatch(parts[3],@"\A[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*::[A-Za-z_][A-Za-z_0-9]*\z",
                System.Text.RegularExpressions.RegexOptions.CultureInvariant))return false;
        nominal=new(parts[1],parts[2],parts[3]);return true;
    }
    public static bool IsNominal(string type)=>TryNominal(type,out _);
    public static string NominalType(string cardinality,string kind,string id)=>NominalPrefix+cardinality+":"+kind+":"+id;
    public static bool Array(string type)=>type.EndsWith("[]",StringComparison.Ordinal)&&Scalars.Contains(type[..^2]);
    public static string NativeType(string type)=>TryNominal(type,out var nominal)?nominal.Id:Array(type)?type[..^2]:type;
    public static string Cardinality(string type)=>TryNominal(type,out var nominal)?nominal.Cardinality:Array(type)?"multiple":"single";
    public static string Kind(string type)=>TryNominal(type,out var nominal)?nominal.Kind:"general";
    public static bool TryArray(string type,JsonElement value,out JsonElement native)
    {
        native=default;
        if(!Array(type)||value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=16384} text)return false;
        try
        {
            using var document=JsonDocument.Parse(text,new(){MaxDepth=4});
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Array||root.GetArrayLength()>512)return false;
            string primitive=NativeType(type);
            foreach(var item in root.EnumerateArray())
                if(WideNumeric.Type(primitive)?WideNumeric.Transport(primitive,item) is null:!TargetProjectBaseline.AdmissibleEdit(primitive,item))
                    return false;
            native=root.Clone();return true;
        }
        catch(JsonException){return false;}
    }
    public static JsonElement ForBuild(string type,JsonElement value)=>IsNominal(type)?TypedDataCatalog.NativeText(value):Array(type)?
        TryArray(type,value,out var native)?native:throw new InvalidDataException("Invalid confirmed primitive array"):
        WideNumeric.ForBuild(type,value);
    public static void ValidateField(string schema,string field,string type)
    {
        DirectSchemaSave.ValidateField(schema,field,IsNominal(type)?"int":NativeType(type));
        if(Array(type)||IsNominal(type))
        {
            var probe=new Element{Id=schema,Kind="schema"};
            SchemaContracts.SetField(probe,field,JsonSerializer.SerializeToElement(new{cardinality=Cardinality(type),kind=Kind(type),type=NativeType(type)}));
        }
    }
    public static bool Same(SchemaDatum datum,string type,JsonElement value,string owner)=>
        LegacyTypedDataEdit.Same(datum,SchemaContracts.FromTransport(ForBuild(type,value),owner));
}
