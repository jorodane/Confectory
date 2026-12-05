using Confectory.Headless.Core;
using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A deliberately small positive source proof, not an analysis of arbitrary
// C#. All approved implementation and node payloads are captured at
// admission. Only literal returns, pure known parameter arithmetic and a
// generated declared-import call with literal arguments have no access to
// an undeclared generated ABI. Once an opaque body is confirmed, this
// capability is permanently unavailable in that store (including replay).
internal sealed class ClosedContractProof
{
    static readonly Regex Literal=new(@"\Areturn(?: (?:-?[0-9]{1,9}|true|false))?;\z",RegexOptions.CultureInvariant);
    static readonly Regex ImportedCall=new(@"\A(?:return calls\.[A-Za-z_][A-Za-z0-9_]*\.Invoke\((?:-?[0-9]{1,9}|true|false)?(?:, ?(?:-?[0-9]{1,9}|true|false))*\);|global::System\.Console\.WriteLine\(calls\.[A-Za-z_][A-Za-z0-9_]*\.Invoke\((?:-?[0-9]{1,9}|true|false)?(?:, ?(?:-?[0-9]{1,9}|true|false))*\)\);\s*return 0;)\z",RegexOptions.CultureInvariant);
    static readonly Regex ParameterExpression=new(@"\Areturn ([a-z][A-Za-z0-9_]*|-?[0-9]{1,9})(?:\s*[+*-]\s*(?:[a-z][A-Za-z0-9_]*|-?[0-9]{1,9}))*;\z",RegexOptions.CultureInvariant);
    static readonly Regex Identifiers=new(@"[a-z][A-Za-z0-9_]*",RegexOptions.CultureInvariant);
    readonly Dictionary<RevisionTarget,FunctionSignature> capturedSignatures=new();
    readonly Dictionary<string,int> originalNames=new(StringComparer.Ordinal);
    static readonly Regex Ids=new(@"\b[A-Za-z_][A-Za-z0-9_.]*::[A-Za-z_][A-Za-z0-9_]*\b",RegexOptions.CultureInvariant);
    void Remember(string text){foreach(Match match in Ids.Matches(text))originalNames[match.Value]=checked(originalNames.GetValueOrDefault(match.Value)+1);}
    void RememberJson(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.String)Remember(value.GetString()!);
        else if(value.ValueKind==JsonValueKind.Object)foreach(var row in value.EnumerateObject()){Remember(row.Name);RememberJson(row.Value);}
        else if(value.ValueKind==JsonValueKind.Array)foreach(var item in value.EnumerateArray())RememberJson(item);
    }
    public bool Enabled{get;private set;}
    public string Failure {get;private set;}="Project does not have an admitted closed source inventory";
    public string? Blocker(string id)=>!Enabled?Failure:
        originalNames.ContainsKey(id)||originalNames.ContainsKey(id+"_Body")?"A captured qualified ID occurs outside the tracked call sites; complete dependency coverage is unproved":null;
    public bool Allows(string id)=>Enabled&&!originalNames.ContainsKey(id)&&!originalNames.ContainsKey(id+"_Body");
    // The imported declaration itself accounts for exactly one qualified occurrence.
    public bool AllowsOwned(string id)=>Enabled&&originalNames.GetValueOrDefault(id)==1&&!originalNames.ContainsKey(id+"_Body");
    public ClosedContractProof(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not {ObjectSchema:ObjectCreationSpec.MultiScope})return;
        try
        {
            // Fail quickly on opaque source before doing additional
            // native signature/graph admission work. All inputs here are
            // already captured bytes, never filesystem reads or Save work.
            Failure="An authored implementation or node is outside the supported closed-source proof";
            var pending=new List<(string Path,string Text)>();
            foreach(var row in inputs.Files)
            {
                if(row.Key.EndsWith(".csbody",StringComparison.OrdinalIgnoreCase))
                {
                    string text=LegacyRead.Decode(row.Value).Trim();
                    if(!Safe(text,true,null))
                    {
                        if(text.Length>1024||!ParameterExpression.IsMatch(text))return;
                        pending.Add((row.Key,text));
                    }
                }
                if(row.Key.EndsWith(".node.json",StringComparison.OrdinalIgnoreCase))
                {
                    using var doc=JsonDocument.Parse(row.Value);
                    if(!doc.RootElement.TryGetProperty("source",out var value)||value.ValueKind!=JsonValueKind.String||!Safe(value.GetString()!,false,null))return;
                }
            }
            // Use only signatures of uniquely captured, registered local authored
            // bodies. No source lookup or speculative inference from text. The
            // admission path already rejects shared editable body paths.
            var implementations=inputs.CatalogManifests().Take(1)
                .SelectMany(row=>row.Manifest.Elements.Values.Where(locator=>locator.Kind=="implementation")
                    .Select(locator=>inputs.CatalogDeclaration(row.Path,locator)))
                .ToDictionary(element=>element.Id,StringComparer.Ordinal);
            var approvedSignatures=new Dictionary<string,FunctionSignature>(StringComparer.Ordinal);
            foreach(var group in inputs.AuthoredTargets().Where(source=>source.Target.FieldId.StartsWith("body:",StringComparison.Ordinal))
                .GroupBy(source=>source.Path,StringComparer.Ordinal).Where(group=>group.Count()==1))
            {
                var source=group.Single();
                if(implementations.GetValueOrDefault(source.Target.ObjectId)?.Signature is not { } signature)continue;
                capturedSignatures.Add(source.Target,signature);
                approvedSignatures.Add(group.Key,signature);
            }
            if(pending.Any(row=>!Safe(row.Text,true,approvedSignatures.GetValueOrDefault(row.Path))))return;
            foreach(var row in inputs.Files)
            {
                if(row.Key.EndsWith(".celem",StringComparison.OrdinalIgnoreCase)||row.Key.EndsWith(".cproj",StringComparison.OrdinalIgnoreCase)||row.Key.EndsWith(".cpack",StringComparison.OrdinalIgnoreCase))
                    Remember(LegacyRead.Decode(row.Value));
                if(row.Key.EndsWith(".json",StringComparison.OrdinalIgnoreCase)&&!row.Key.EndsWith(".deps.json",StringComparison.OrdinalIgnoreCase)&&!row.Key.EndsWith(".runtimeconfig.json",StringComparison.OrdinalIgnoreCase))
                {using var graph=JsonDocument.Parse(row.Value);RememberJson(graph.RootElement);}
            }
            Enabled=true;Failure="";
        }
        catch(Exception error) when(error is JsonException or InvalidDataException or ArgumentException or BuildError){Enabled=false;}
    }
    static bool Safe(string text,bool body,FunctionSignature? parameters)
    {
        text=text.Trim();
        if(text.Length>1024)return false;
        if(Literal.IsMatch(text)||body&&ImportedCall.IsMatch(text))return true;
        if(parameters is null||!ParameterExpression.IsMatch(text))return false;
        // Identity return for value parameters is exact-type only, including
        // bool/string. Arithmetic remains restricted to int parameters.
        if(parameters.Args.Any(arg=>arg.Mode is null&&arg.Type==parameters.Return&&
            (arg.Type is "int" or "bool" or "string")&&text=="return "+arg.Name+";"))return true;
        if(parameters.Return!="int")return false;
        var names=parameters.Args.Where(arg=>arg.Type=="int"&&arg.Mode is null).Select(arg=>arg.Name).ToHashSet(StringComparer.Ordinal);
        return Identifiers.Matches(text[7..]).All(token=>names.Contains(token.Value));
    }
    public void Observe(RevisionCommit commit,Func<string,FunctionSignature?> ownSignature)
    {
        if(!Enabled)return;
        foreach(var change in commit.Changes)
        {
            bool body=change.Target.FieldId.StartsWith("body:",StringComparison.Ordinal);
            if(!body&&!change.Target.FieldId.StartsWith("node:",StringComparison.Ordinal))continue;
            if(change.Value.ValueKind!=JsonValueKind.String||
                !Safe(change.Value.GetString()!,body,body?ownSignature(change.Target.ObjectId)??capturedSignatures.GetValueOrDefault(change.Target):null))
            {Enabled=false;Failure="A confirmed authored body is outside the supported closed-source proof";return;}
        }
    }
}
