using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

// Private confirmed-revision reconstruction only. The public direct saved
// source API remains restricted to its verified scalar/object-reference path.
internal static class LegacyTypedDataEdit
{
    // Native parser validates the whole declaration before/after. This walk
    // only proves the byte range of the selected direct field token; quoted
    // strings and comments cannot create a fake delimiter or data statement.
    static readonly Regex Tokens=new(@"//[^\n]*|""(?:[^""\\]|\\.)*""|[A-Za-z_][A-Za-z_0-9]*(?:\.[A-Za-z_][A-Za-z_0-9]*)*(?:::[A-Za-z_][A-Za-z_0-9]*)?|[{}\[\];=,]|[^\s]",RegexOptions.CultureInvariant);

    internal static (string Path,byte[] Bytes) Prepare(LegacyRead read,string owner,string field,JsonElement? value)
    {
        var registry=read.Registry??throw new InvalidOperationException("ProjectPack required");
        if(PackPaths.Namespace(owner)!=registry.Project.Namespace)throw new InvalidOperationException("Registered pack is read-only");
        var local=registry.Get(owner,"object");
        if(!SchemaContracts.Fields(registry,owner).ContainsKey(field))throw new InvalidOperationException("Existing native field required");
        string path=read.ElementPath(owner);byte[] original=read.Read(path);string text=LegacyRead.Decode(original);
        var wanted=value is { } json?SchemaContracts.FromTransport(json,owner):null;
        if(local.Data.TryGetValue(field,out var existing))
        {
            int valueStart=LegacyScalarEdit.Offset(text,existing.Loc);
            var tokens=Tokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
            int pos=Array.FindIndex(tokens,token=>token.Index==valueStart);
            if(pos<3||tokens[pos-3].Value!="data"||tokens[pos-2].Value!=field||tokens[pos-1].Value!="=")
                throw new InvalidDataException("Exact typed data source location not proven");
            int depth=0,end=pos;
            while(end<tokens.Length)
            {
                string token=tokens[end].Value;
                if(token==";"&&depth==0)break;
                if(token is "{" or "[")depth++;
                else if(token is "}" or "]"){if(--depth<0)throw new InvalidDataException("Typed data delimiters unbalanced");}
                end++;
            }
            if(end==tokens.Length||depth!=0||end==pos)throw new InvalidDataException("Typed field terminator not proven");
            // The isolated probe must parse to exactly the observed native
            // datum; this avoids trusting a plain text match as authority.
            string observed=text[valueStart..tokens[end].Index];
            var parsed=new Parser($"object {owner} {{ data {field} = {observed}; }}","<typed-value-proof>").ParseElement();
            if(parsed.Data.Count!=1||!Same(parsed.Data[field],existing))
                throw new InvalidDataException("Typed field token differs from admitted datum");
            if(wanted is null)
            {
                // Explicit override release removes the direct statement,
                // not the parent value or surrounding untouched trivia.
                int start=tokens[pos-3].Index;int finish=tokens[end].Index+tokens[end].Length;
                text=text.Remove(start,finish-start);
            }
            else text=text[..valueStart]+SchemaContracts.FormatDatum(wanted)+text[tokens[end].Index..];
        }
        else if(wanted is not null)
            text=LegacyDirectDataEdit.InsertStatement(text,$"data {field} = {SchemaContracts.FormatDatum(wanted)};");
        else throw new InvalidOperationException("No explicit local value to release");
        var after=new Parser(text,path).ParseElement();
        if(after.Id!=owner||after.Kind!="object"||after.Parent!=local.Parent||
            after.Data.Count!=local.Data.Count+(wanted is null?-1:local.Data.ContainsKey(field)?0:1)||
            (wanted is null?after.Data.ContainsKey(field):!after.Data.TryGetValue(field,out var actual)||!Same(actual,wanted))||
            local.Data.Where(pair=>pair.Key!=field).Any(pair=>!after.Data.TryGetValue(pair.Key,out var retained)||!Same(pair.Value,retained)))
            throw new InvalidDataException("Typed edit changed unrelated declaration data");
        return(path,LegacyRead.Encode(text,LegacyRead.HasBom(original)));
    }
    internal static bool Same(SchemaDatum left,SchemaDatum right)=>left.Kind==right.Kind&&(left.Kind switch
    {
        "general"=>left.Scalar is { } a&&right.Scalar is { } b&&JsonElement.DeepEquals(a,b),
        "reference"=>left.Reference==right.Reference,
        "multiple"=>left.Items!.Count==right.Items!.Count&&left.Items.Zip(right.Items).All(pair=>Same(pair.First,pair.Second)),
        "compound"=>left.Members!.Count==right.Members!.Count&&left.Members.All(pair=>right.Members.TryGetValue(pair.Key,out var member)&&Same(pair.Value,member)),
        _=>false
    });
    internal static void Verify(LegacyRead baseline,LegacyRead candidate,string owner,string field,JsonElement? value,string path,byte[] bytes)
    {
        var exact=Prepare(baseline,owner,field,value);
        if(exact.Path!=path||!exact.Bytes.AsSpan().SequenceEqual(bytes)||!candidate.Read(path).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Candidate not the exact typed field edit");
        var actual=candidate.Registry!.Get(owner,"object");
        var wanted=value is { } json?SchemaContracts.FromTransport(json,owner):null;
        if(wanted is null?actual.Data.ContainsKey(field):!actual.Data.TryGetValue(field,out var datum)||datum.Origin!=owner||!Same(datum,wanted))
            throw new InvalidDataException("Candidate direct typed data mismatch");
        RegistryValidation.Validate(candidate.Registry,candidate.Registry.Project.Targets.Keys.FirstOrDefault()??"common");
        candidate.VerifySources();
    }
}
