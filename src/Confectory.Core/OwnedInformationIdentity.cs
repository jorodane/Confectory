using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Confectory.Core;

// The existing native private Information schema marker. A private type
// is identified by its actual owner declaration and native property-key
// route, never by its display name or a datum array index.
public static class OwnedInformationIdentity
{
    public const string Marker="editorOwnedDefinition";
    public sealed record Address(string Owner,string[] Path);
    public static string ChildId(string owner,IEnumerable<string> path)=>
        owner+"_Properties_"+JsonData.HashBytes(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(path.ToArray())))[..24];
    public static string Tag(string owner,IEnumerable<string> path)=>
        JsonSerializer.Serialize(new object[]{"owned-nested-v1",owner,path.ToArray()});
    public static bool Matches(Element schema,string owner,string[] path)=>
        schema.Kind=="schema"&&schema.Parent is null&&schema.Id==ChildId(owner,path)&&
        schema.Values.TryGetValue(Marker,out var tag)&&tag.Value.ValueKind==JsonValueKind.String&&
        tag.Value.GetString()==Tag(owner,path);
    public static Address? Read(Element schema)
    {
        if(!schema.Values.TryGetValue(Marker,out var marker)||marker.Value.ValueKind!=JsonValueKind.String)return null;
        try
        {
            var tag=JsonNode.Parse(marker.Value.GetString()!) as JsonArray;
            if(tag?.Count!=3||tag[0]?.ToString()!="owned-nested-v1"||
                tag[1] is not JsonValue ownerValue||!ownerValue.TryGetValue<string>(out var owner)||owner is null||
                tag[2] is not JsonArray steps||steps.Count is <1 or >9||
                steps.Any(v=>v is not JsonValue item||!item.TryGetValue<string>(out var key)||string.IsNullOrEmpty(key)||key.Length>128))return null;
            var path=steps.Select(v=>v!.GetValue<string>()).ToArray();
            return Matches(schema,owner,path)?new(owner,path):null;
        }
        catch(JsonException){return null;}
    }
}
