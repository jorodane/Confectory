using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Writes exactly one existing effective-schema field into the selected local
// object. No overlay, schema creation, implicit other-object edit or compiler.
public static class DirectDataSave
{
    // A reference uses the existing schema transport {"$ref":"Pack::Object"}.
    // The receipt has the same revision/hash semantics as DirectScalarSave.
    public static DirectScalarSaveResult Save(string source, string owner, string field, JsonElement value, string expectedRevision) =>
        DirectScalarSave.SaveCore(source, owner, field, value, expectedRevision, extended: true);
}

internal static class LegacyDirectDataEdit
{
    private static readonly Regex ReferenceToken = new(@"\G[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*::[A-Za-z_][A-Za-z_0-9]*", RegexOptions.CultureInvariant);

    internal static (string Path, byte[] Bytes) Prepare(LegacyRead read, string id, string field, JsonElement value,bool functionReference=false)
    {
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required for direct data Save");
        if (PackPaths.Namespace(id) != registry.Project.Namespace)
            throw new InvalidOperationException("Registered pack is read-only");
        var local = registry.Get(id, "object");
        var fields = SchemaContracts.Fields(registry, id);
        if (!fields.TryGetValue(field, out var contract) || contract.Cardinality != "single" ||
            (functionReference&&contract.Kind!="function")||
            !(contract.Kind == "reference" || functionReference&&contract.Kind=="function" || contract.Kind == "general" &&
                contract.Type is "bool" or "int" or "long" or "float" or "double" or "string"))
            throw new InvalidOperationException("Existing effective single primitive or object-reference schema field required");
        var requested = SchemaContracts.FromTransport(value, id);
        string expectedKind=functionReference?"reference":contract.Kind;
        if (requested.Kind != expectedKind)
            throw new InvalidOperationException("Requested value does not match the data field kind");

        string path = read.ElementPath(id);
        byte[] bytes = read.Read(path);
        string text = LegacyRead.Decode(bytes), literal = SchemaContracts.FormatDatum(requested);
        string edited;
        if (local.Data.TryGetValue(field, out var datum))
        {
            if (datum.Kind != expectedKind)
                throw new InvalidOperationException("Existing direct value has an unsupported shape");
            int start = LegacyScalarEdit.Offset(text, datum.Loc);
            var token = (datum.Kind == "reference" ? ReferenceToken : LegacyScalarEdit.ScalarToken).Match(text, start);
            if (!token.Success || token.Index != start)
                throw new InvalidDataException("Exact existing data token location cannot be proved");
            if (datum.Kind == "reference")
            {
                if (token.Value != datum.Reference) throw new InvalidDataException("Reference token does not match declaration");
            }
            else
            {
                using var parsed = JsonDocument.Parse(token.Value);
                if (datum.Scalar is null || !JsonElement.DeepEquals(parsed.RootElement, datum.Scalar.Value))
                    throw new InvalidDataException("Scalar token does not match declaration");
            }
            edited = text[..start] + literal + text[(start + token.Length)..];
        }
        else
        {
            // Only insert the expressly requested local declaration. Existing
            // inherited values and schema defaults are never copied implicitly.
            edited = InsertStatement(text, $"data {field} = {literal};");
        }
        return (path, LegacyRead.Encode(edited, LegacyRead.HasBom(bytes)));
    }

    internal static void Verify(LegacyRead baseline, LegacyRead candidate, string owner, string field,
        JsonElement value, string path, byte[] bytes,bool functionReference=false)
    {
        // Reconstruct the single allowed substitution/insertion from the exact
        // baseline. No general text diff can authorize unrelated changes.
        var exact = Prepare(baseline, owner, field, value,functionReference);
        if (exact.Path != path || !exact.Bytes.AsSpan().SequenceEqual(bytes) ||
            !candidate.Read(path).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Candidate is not the exact requested data edit");
        var before = baseline.Registry!.Get(owner, "object");
        var after = candidate.Registry!.Get(owner, "object");
        var requested = SchemaContracts.FromTransport(value, owner);
        if (!after.Data.TryGetValue(field, out var actual) || actual.Origin != owner || !SameValue(requested, actual) ||
            after.Data.Count != before.Data.Count + (before.Data.ContainsKey(field) ? 0 : 1) ||
            before.Data.Where(p => p.Key != field).Any(p => !after.Data.TryGetValue(p.Key, out var retained) ||
                SchemaContracts.FormatDatum(p.Value) != SchemaContracts.FormatDatum(retained)))
            throw new InvalidDataException("Candidate does not contain exactly the selected local data value");
        RegistryValidation.Validate(candidate.Registry, candidate.Registry.Project.Targets.Keys.FirstOrDefault() ?? "common");
        candidate.VerifySources();
    }

    private static bool SameValue(SchemaDatum expected, SchemaDatum actual) =>
        expected.Kind == actual.Kind && (expected.Kind == "reference" ? expected.Reference == actual.Reference :
        expected.Scalar is not null && actual.Scalar is not null && JsonElement.DeepEquals(expected.Scalar.Value, actual.Scalar.Value));

    internal static string InsertStatement(string text, string statement)
    {
        int closing = ClosingBrace(text);
        var (offset, insertion) = Insertion(text, closing, statement);
        return text[..offset] + insertion + text[offset..];
    }

    // The original declaration has already been parsed successfully by the
    // legacy reader. Locate the outer closing brace without treating strings
    // or line comments as syntax; nested compound braces remain balanced.
    private static int ClosingBrace(string text)
    {
        int depth = 0, closing = -1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                while (i + 1 < text.Length && text[i + 1] != '\n') i++;
            }
            else if (c == '"')
            {
                bool ended = false;
                while (++i < text.Length)
                {
                    if (text[i] == '\\') { i++; continue; }
                    if (text[i] == '"') { ended = true; break; }
                }
                if (!ended) throw new InvalidDataException("Quoted declaration token not terminated");
            }
            else if (c == '{') { if (closing >= 0) throw new InvalidDataException("Multiple declaration bodies"); depth++; }
            else if (c == '}')
            {
                if (--depth < 0) throw new InvalidDataException("Unbalanced declaration braces");
                if (depth == 0) closing = i;
            }
        }
        if (depth != 0 || closing < 0) throw new InvalidDataException("Exact object closing brace cannot be proved");
        return closing;
    }

    private static (int Offset, string Text) Insertion(string text, int closing, string statement)
    {
        int previousNewline = text.LastIndexOf('\n', closing);
        int lineStart = previousNewline + 1;
        string prefix = text[lineStart..closing];
        if (previousNewline >= 0 && prefix.All(c => c is ' ' or '\t'))
        {
            string newline = previousNewline > 0 && text[previousNewline - 1] == '\r' ? "\r\n" : "\n";
            return (lineStart, prefix + "  " + statement + newline);
        }
        return (closing, " " + statement + " ");
    }
}
