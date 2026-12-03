using System.Text.Json;
using System.Text.RegularExpressions;

// The browser must not turn a signed 64-bit value into an IEEE-754
// JavaScript Number. Preserve the native JSON number token as bounded text
// throughout the editor/journal; decode only in explicit native Build.
internal static class WideNumeric
{
    static readonly Regex Number=new(@"\A-?(?:0|[1-9][0-9]*)(?:\.[0-9]+)?(?:[eE][+-]?[0-9]+)?\z",RegexOptions.CultureInvariant);
    public static bool Type(string type)=>type is "long" or "float" or "double";
    static bool Native(string type,JsonElement value)=>value.ValueKind==JsonValueKind.Number&&(type switch
    {
        "long"=>value.TryGetInt64(out _),
        "float"=>value.TryGetSingle(out var single)&&float.IsFinite(single),
        "double"=>value.TryGetDouble(out var number)&&double.IsFinite(number),
        _=>false
    });
    public static bool TryDecode(string type,JsonElement value,out JsonElement number)
    {
        number=default;
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=64} text||!Number.IsMatch(text))return false;
        try
        {
            using var parsed=JsonDocument.Parse(text);
            if(!Native(type,parsed.RootElement))return false;
            number=parsed.RootElement.Clone();return true;
        }
        catch(JsonException){return false;}
    }
    public static bool Valid(string type,JsonElement value)=>TryDecode(type,value,out _);
    public static JsonElement? Transport(string type,JsonElement native)
    {
        if(!Native(type,native))return null;
        var text=JsonSerializer.SerializeToElement(native.GetRawText());
        return Valid(type,text)?text:null;
    }
    public static JsonElement ForBuild(string type,JsonElement value)=>!Type(type)?value.Clone():
        TryDecode(type,value,out var native)?native:throw new InvalidDataException("Confirmed wide numeric token is invalid");
}
