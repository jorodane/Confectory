namespace Confectory.Core;

// A value contract, not a locator or read capability. Loading is a pack concern.
public sealed record ManagedReference(string Id,string Hash,string Kind,string Format)
{
    public const string Schema="Confectory.ResourceTypes::Reference";
    public static string ClrType=>InformationStructs.Type(Schema);
    static bool Hex(string value,int n)=>value.Length==n&&value.All(c=>char.IsAsciiDigit(c)||c is >= 'a' and <= 'f');
    static bool Tag(string value)=>value.Length is >=1 and <=32&&value.All(c=>char.IsAsciiLetterLower(c)||char.IsAsciiDigit(c));
    public bool Valid()=>Hex(Id,32)&&Hex(Hash,64)&&Tag(Kind)&&Tag(Format);
    public static bool Compatible(Element schema)=>schema.Id==Schema&&schema.Parent==null&&
        schema.Fields.Count==4&&new[]{"Id","Hash","Kind","Format"}.All(name=>
            schema.Fields.GetValueOrDefault(name) is {Kind:"general",Cardinality:"single",Type:"string"});
}
