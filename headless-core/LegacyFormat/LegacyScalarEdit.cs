using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

internal static class LegacyScalarEdit
{
    internal static (string Path, byte[] Bytes) Prepare(LegacyRead read, string id, string field, JsonElement value, string? enumId = null,string? approvedOverlayObject=null)
    {
        var (path,bytes,text,start,length,replacement)=PrepareSpan(read,id,field,value,enumId,approvedOverlayObject);
        string edited=text[..start]+replacement+text[(start+length)..];
        return (path, LegacyRead.Encode(edited, LegacyRead.HasBom(bytes)));
    }

    // Prepare independent primitive tokens against one immutable observation.
    // Keep references, managed owners and enum-sensitive proofs separate.
    internal static Dictionary<string,byte[]> PrepareScalars(LegacyRead read,
        IEnumerable<(string Id,string Field,JsonElement Value)> values)
    {
        var changes=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var spans=values.Select(row=>PrepareSpan(read,row.Id,row.Field,row.Value,null,null));
        foreach(var group in spans.GroupBy(span=>span.Path,StringComparer.Ordinal))
        {
            var source=group.First();
            int end=source.Text.Length;
            var edited=new System.Text.StringBuilder(source.Text);
            foreach(var span in group.OrderByDescending(span=>span.Start))
            {
                if(span.Start+span.Length>end)throw new InvalidDataException("Overlapping scalar edits");
                edited.Remove(span.Start,span.Length).Insert(span.Start,span.Token);
                end=span.Start;
            }
            changes.Add(group.Key,LegacyRead.Encode(edited.ToString(),LegacyRead.HasBom(source.Bytes)));
        }
        return changes;
    }

    static (string Path,byte[] Bytes,string Text,int Start,int Length,string Token) PrepareSpan(
        LegacyRead read,string id,string field,JsonElement value,string? enumId,string? approvedOverlayObject)
    {
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required for scalar Save");
        if (PackPaths.Namespace(id) != registry.Project.Namespace && id!=approvedOverlayObject)
            throw new InvalidOperationException("Registered pack is read-only");
        var element = registry.Get(id, "object");
        if (!element.Data.TryGetValue(field, out var datum) || datum.Kind != "general" || datum.Scalar is null)
            throw new InvalidOperationException("Only a directly declared existing scalar may be edited");
        var fields = SchemaContracts.Fields(registry, id);
        if (!fields.TryGetValue(field, out var contract) || !EditableShape(contract,enumId))
            throw new InvalidOperationException("Field shape is outside lossless scalar edit scope");
        if(enumId is not null)
        {
            var kind=registry.Get(enumId,"enum",contract.Origin,contract.Loc);
            var generated=InformationEnums.Generate(kind);
            if(value.ValueKind!=JsonValueKind.String||value.GetString()!=""&&
                !generated.Members!.Any(member=>member?["id"]?.ToString()==value.GetString()))
                throw new InvalidOperationException("Exact current enum member ID required");
        }
        if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False))
            throw new ArgumentException("Primitive JSON value required");

        string path = read.ElementPath(id);
        byte[] bytes = read.Read(path);
        string text = LegacyRead.Decode(bytes);
        int start = Offset(text, datum.Loc);
        var token = ScalarToken.Match(text, start);
        if (!token.Success || token.Index != start)
            throw new InvalidDataException("Scalar token location cannot be proved");
        using (var parsed = JsonDocument.Parse(token.Value))
            if (!JsonElement.DeepEquals(parsed.RootElement, datum.Scalar.Value))
                throw new InvalidDataException("Scalar token does not match parsed declaration");
        return (path,bytes,text,start,token.Length,value.GetRawText());
    }

    // Enum opt-in is used only by explicit confirmed overlay reconstruction.
    // Existing direct scalar Save callers keep the original primitive scope.
    static bool EditableShape(SchemaField contract,string? enumId)=>
        contract.Cardinality=="single"&&(contract.Kind=="general"&&enumId is null&&
        contract.Type is "bool" or "int" or "long" or "float" or "double" or "string"||
        enumId is not null&&contract.Kind=="enum"&&contract.Type==enumId);

    internal static void VerifyEdits(LegacyRead read, Dictionary<string, byte[]> edits,string? enumId=null)
    {
        if (edits.Count == 0) return;
        var registry = read.Registry!;
        foreach (var row in read.Snapshot.Elements.Where(row => edits.ContainsKey(row.Path)))
        {
            byte[] original = read.Original(row.Path);
            byte[] edited = edits[row.Path];
            if (LegacyRead.HasBom(original) != LegacyRead.HasBom(edited)) throw new InvalidDataException("Overlay changed source encoding");
            string before = LegacyRead.Decode(original), after = LegacyRead.Decode(edited);
            var baseline = new Parser(before, row.Path).ParseElement();
            var fields = SchemaContracts.Fields(registry, baseline.Id);
            var spans = new List<(int Start, int Length, string Token)>();
            foreach (var (field, datum) in baseline.Data)
            {
                if (datum.Kind != "general" || datum.Scalar is null ||
                    !row.Declaration.Data.TryGetValue(field, out var next) || next.Kind != "general" || next.Scalar is null ||
                    !fields.TryGetValue(field, out var shape) || !EditableShape(shape,enumId)) continue;
                var first = ScalarToken.Match(before, Offset(before, datum.Loc));
                var second = ScalarToken.Match(after, Offset(after, next.Loc));
                if (!first.Success || !second.Success) throw new InvalidDataException("Overlay scalar location cannot be proved");
                if (first.Value != second.Value) spans.Add((first.Index, first.Length, second.Value));
            }
            foreach (var span in spans.OrderByDescending(span => span.Start))
                before = before[..span.Start] + span.Token + before[(span.Start + span.Length)..];
            if (!StringComparer.Ordinal.Equals(before, after)) throw new InvalidDataException("Overlay contains changes outside supported scalar tokens");
        }
        RegistryValidation.Validate(registry, registry.Project.Targets.Keys.FirstOrDefault() ?? "common");
        read.VerifySources();
    }

    internal static readonly Regex ScalarToken = new(@"\G(?:""(?:[^""\\]|\\.)*""|-?\d+(?:\.\d+)?(?:[eE][+-]?\d+)?|true|false)", RegexOptions.CultureInvariant);

    internal static int Offset(string text, SourceLocation location)
    {
        int offset = 0;
        for (int line = 1; line < location.Line; line++)
        {
            offset = text.IndexOf('\n', offset);
            if (offset < 0) throw new InvalidDataException("Source line out of range");
            offset++;
        }
        int position = checked(offset + location.Column - 1);
        if (location.Column < 1 || position < 0 || position >= text.Length) throw new InvalidDataException("Source column out of range");
        return position;
    }

}
