using System.Text.Json;

namespace Confectory.Headless.Legacy;

// One-dimensional value snapshots. A selected live handle, schema reference,
// or provider is never decoded from an array item.
internal static class ValueArrayContract
{
    internal const int Limit=128, StringLimit=4096;
    internal static bool Supports(string? type)=>type is "int[]" or "bool[]" or "string[]";
    internal static bool Target(string target)=>target=="portable"||
        target=="linux"&&OperatingSystem.IsLinux()||target=="windows"&&OperatingSystem.IsWindows();
    internal static string? Name(Type t)=>t==typeof(int[])?"int[]":t==typeof(bool[])?"bool[]":t==typeof(string[])?"string[]":null;
    internal static Array Decode(string type,JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()>Limit)
            throw new InvalidDataException("An explicit flat value array with at most 128 items is required");
        return type switch{
            "int[]"=>value.EnumerateArray().Select(e=>e.ValueKind==JsonValueKind.Number&&e.TryGetInt32(out var i)
                ?i:throw new InvalidDataException("Signed Int32 item required")).ToArray(),
            "bool[]"=>value.EnumerateArray().Select(e=>e.ValueKind is JsonValueKind.True or JsonValueKind.False
                ?e.GetBoolean():throw new InvalidDataException("Boolean item required")).ToArray(),
            "string[]"=>value.EnumerateArray().Select(e=>e.ValueKind==JsonValueKind.String&&e.GetString() is {Length:<=StringLimit} s
                ?s:throw new InvalidDataException("Bounded string item required")).ToArray(),
            _=>throw new InvalidDataException("Unsupported array contract")};
    }
}
