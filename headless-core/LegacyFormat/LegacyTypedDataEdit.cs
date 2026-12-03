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
    // Editor defaults are versioned native schema metadata, not object data.
    // Modify just the selected metadata statement and, if needed, its profile
    // marker. The caller owns a private explicit-build reconstruction only.
    internal static (string Path,byte[] Bytes) PrepareDefault(LegacyRead read,string owner,string field,JsonElement? value)
    {
        var registry=read.Registry??throw new InvalidOperationException("ProjectPack required");
        if(PackPaths.Namespace(owner)!=registry.Project.Namespace)throw new InvalidOperationException("Registered pack is read-only");
        var local=registry.Get(owner,"schema");
        if(local.Parent is not null||!local.Fields.ContainsKey(field))throw new InvalidOperationException("Direct fixed schema field required");
        _=SchemaContracts.EditorDefaults(registry,owner);
        const string marker=SchemaContracts.InformationDefaultsMarker,profile=SchemaContracts.InformationDefaultsProfile;
        string key=SchemaContracts.InformationDefaultsPrefix+field;
        string path=read.ElementPath(owner);byte[] original=read.Read(path);string text=LegacyRead.Decode(original);
        string? wanted=value?.GetRawText();
        if(local.Values.TryGetValue(key,out var existing))
        {
            int start=LegacyScalarEdit.Offset(text,existing.Loc);
            var tokens=Tokens.Matches(text).Where(token=>!token.Value.StartsWith("//",StringComparison.Ordinal)).ToArray();
            int index=Array.FindIndex(tokens,token=>token.Index==start);
            if(index<0||index+4>=tokens.Length||tokens[index].Value!="value"||tokens[index+1].Value!=key||
                tokens[index+2].Value!="="||tokens[index+4].Value!=";"||
                JsonSerializer.Deserialize<string>(tokens[index+3].Value)!=existing.Value.GetString())
                throw new InvalidDataException("Exact native schema default statement not proven");
            if(wanted is null)text=text.Remove(start,tokens[index+4].Index+tokens[index+4].Length-start);
            else text=text.Remove(tokens[index+3].Index,tokens[index+3].Length).Insert(tokens[index+3].Index,JsonSerializer.Serialize(wanted));
        }
        else if(wanted is not null)
        {
            if(!local.Values.ContainsKey(marker))text=LegacyDirectDataEdit.InsertStatement(text,$"value {marker} = {JsonSerializer.Serialize(profile)};");
            text=LegacyDirectDataEdit.InsertStatement(text,$"value {key} = {JsonSerializer.Serialize(wanted)};");
        }
        else throw new InvalidOperationException("No direct default to release");
        var after=new Parser(text,path).ParseElement();
        if(after.Id!=owner||after.Kind!="schema"||after.Parent!=local.Parent||
            after.Fields.Count!=local.Fields.Count||local.Fields.Any(pair=>!after.Fields.TryGetValue(pair.Key,out var retained)||
                retained.Kind!=pair.Value.Kind||retained.Cardinality!=pair.Value.Cardinality||retained.Type!=pair.Value.Type)||
            local.Values.Where(pair=>pair.Key!=key).Any(pair=>!after.Values.TryGetValue(pair.Key,out var retained)||!JsonElement.DeepEquals(retained.Value,pair.Value.Value))||
            (wanted is null?after.Values.ContainsKey(key):!after.Values.TryGetValue(key,out var actual)||actual.Value.GetString()!=wanted))
            throw new InvalidDataException("Native default edit changed unrelated metadata");
        return(path,LegacyRead.Encode(text,LegacyRead.HasBom(original)));
    }
    internal static void VerifyDefault(LegacyRead baseline,LegacyRead candidate,string owner,string field,JsonElement? value,string path,byte[] bytes)
    {
        var exact=PrepareDefault(baseline,owner,field,value);
        if(exact.Path!=path||!exact.Bytes.AsSpan().SequenceEqual(bytes)||!candidate.Read(path).AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Candidate not the exact native default edit");
        var prior=SchemaContracts.EditorDefaults(baseline.Registry!,owner);
        var after=SchemaContracts.EditorDefaults(candidate.Registry!,owner);
        var wanted=value is { } json?SchemaContracts.FromTransport(json,owner):null;
        if((wanted is null?after.ContainsKey(field):!after.TryGetValue(field,out var actual)||!Same(actual,wanted))||
            prior.Where(pair=>pair.Key!=field).Any(pair=>!after.TryGetValue(pair.Key,out var retained)||!Same(retained,pair.Value))||
            after.Count!=prior.Count+(wanted is null?-1:prior.ContainsKey(field)?0:1))
            throw new InvalidDataException("Native default projection differs");
        RegistryValidation.Validate(candidate.Registry!,candidate.Registry!.Project.Targets.Keys.FirstOrDefault()??"common");
        candidate.VerifySources();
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
