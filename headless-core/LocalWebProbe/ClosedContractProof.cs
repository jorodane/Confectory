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
    readonly HashSet<string> originalNominalTypes=new(StringComparer.Ordinal);
    static readonly Regex NominalTypes=new(@"\bConfectory\.(?:Information|Reference)\.[A-Za-z_][A-Za-z_0-9]*\.[A-Za-z_][A-Za-z_0-9]*\b",RegexOptions.CultureInvariant);
    void Remember(string text)
    {
        foreach(Match match in Ids.Matches(text))originalNames[match.Value]=checked(originalNames.GetValueOrDefault(match.Value)+1);
        foreach(Match match in NominalTypes.Matches(text))originalNominalTypes.Add(match.Value);
    }
    // Captured declaration plus the exact native use statements are the
    // only allowed qualified occurrences. A graph or metadata mention of
    // either qualified ID or generated CLR nominal identity vetoes growth.
    public bool AllowsKnownSchemaUses(string id,int consumers)=>Enabled&&originalNames.GetValueOrDefault(id)==consumers+1&&
        !originalNames.ContainsKey(id+"_Body")&&!originalNominalTypes.Contains(InformationStructs.Type(id))&&
        !originalNominalTypes.Contains(InformationReferences.Type(id));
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
    internal bool ExactRoot(string feature,string implementation,int featureCount)=>Enabled&&originalNames.GetValueOrDefault(feature)==featureCount&&originalNames.GetValueOrDefault(implementation)==2;
    public bool AllowsOwned(string id)=>Enabled&&originalNames.GetValueOrDefault(id)==1&&!originalNames.ContainsKey(id+"_Body");
    // Native graph-owned source cannot be inferred from node source records.
    // Check captured structured properties before admitting a closed inventory.
    internal static bool HasOpaqueGraphSource(JsonElement value)
    {
        if(value.ValueKind==JsonValueKind.Object)
            foreach(var row in value.EnumerateObject())
            {
                if((row.Name is "postCall" or "completionAdapter")&&row.Value.ValueKind!=JsonValueKind.Null)return true;
                if(HasOpaqueGraphSource(row.Value))return true;
            }
        if(value.ValueKind==JsonValueKind.Array)
            foreach(var item in value.EnumerateArray())if(HasOpaqueGraphSource(item))return true;
        return false;
    }
    public ClosedContractProof(ReconstructionInputs? inputs,Func<string,string,bool>? exactSource=null)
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
                    if(exactSource?.Invoke(row.Key,text)==true)continue;
                    if(!Safe(text,true,null))
                    {
                        if(text.Length>1024||!ParameterExpression.IsMatch(text))return;
                        pending.Add((row.Key,text));
                    }
                }
                if(row.Key.EndsWith(".node.json",StringComparison.OrdinalIgnoreCase))
                {
                    using var doc=JsonDocument.Parse(row.Value);
                    if(doc.RootElement.TryGetProperty("helpers",out var helpers)&&helpers.GetString()!="" || !doc.RootElement.TryGetProperty("source",out var value)||value.ValueKind!=JsonValueKind.String||!Safe(value.GetString()!,false,null))return;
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
                {using var graph=JsonDocument.Parse(row.Value);if(HasOpaqueGraphSource(graph.RootElement))return;RememberJson(graph.RootElement);}
            }
            Enabled=true;Failure="";
        }
        catch(Exception error) when(error is JsonException or InvalidDataException or ArgumentException or BuildError){Enabled=false;}
    }
    internal static bool LiteralBody(string text)=>text.Length<=1024&&Literal.IsMatch(text.Trim());
    // Exact definite assignments to the declared out parameters; no
    // general C# rewriting, ref writes, calls, aliases, or inferred output
    // mapping. The remaining return expression has the same closed proof.
    static readonly Regex OutAssignment=new(@"\A([a-z][A-Za-z0-9_]*)\s*=\s*(-?[0-9]{1,9}|true|false)\z",RegexOptions.CultureInvariant);
    static bool AssignedOutputs(string text,FunctionSignature signature,out string returned)
    {
        returned="";
        var outputs=signature.Args.Where(arg=>arg.IsOut).ToDictionary(arg=>arg.Name,StringComparer.Ordinal);
        if(outputs.Count==0){returned=text;return true;}
        if(!text.EndsWith(';'))return false;
        var statements=text.Split(';',StringSplitOptions.TrimEntries);
        if(statements.Length!=outputs.Count+2||statements[^1]!="")return false;
        foreach(var statement in statements.Take(outputs.Count))
        {
            var match=OutAssignment.Match(statement);
            if(!match.Success||!outputs.Remove(match.Groups[1].Value,out var parameter))return false;
            string value=match.Groups[2].Value;
            if(!(parameter.Type=="bool"?value is "true" or "false":parameter.Type is "int" or "long"&&int.TryParse(value,System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out _)))return false;
        }
        returned=statements[^2]+";";return outputs.Count==0;
    }
    static bool Safe(string text,bool body,FunctionSignature? parameters)
    {
        text=text.Trim();
        if(text.Length>1024)return false;
        if(parameters is not null&&parameters.Args.Any(arg=>arg.IsOut))
        {
            if(!body||!AssignedOutputs(text,parameters,out text))return false;
            // Any output assignment has already been validated. No import
            // calls are admitted through this new closed-body proof.
            body=false;
        }
        if(Literal.IsMatch(text)||body&&ImportedCall.IsMatch(text))return true;
        if(parameters is null||!ParameterExpression.IsMatch(text))return false;
        // Identity return for value parameters is exact-type only, including
        // bool/string. Arithmetic remains restricted to int parameters.
        if(parameters.Args.Any(arg=>arg.Mode is null or "ref"&&arg.Type==parameters.Return&&
            (arg.Type is "int" or "bool" or "string")&&text=="return "+arg.Name+";"))return true;
        if(parameters.Return!="int")return false;
        var names=parameters.Args.Where(arg=>arg.Type=="int"&&arg.Mode is null or "ref").Select(arg=>arg.Name).ToHashSet(StringComparer.Ordinal);
        return Identifiers.Matches(text[7..]).All(token=>names.Contains(token.Value));
    }
    // Only a positively recognized expression (or literal) is rewritten.
    // No C# syntax guessing, text replacement inside literals, or rename
    // of arbitrary authored scopes. Validate the result under the new contract.
    public static string? RenameParameter(string body,FunctionSignature prior,FunctionSignature next,string oldName,string newName)
    {
        var expression=body.Trim();
        if(!Safe(body,true,prior)||!(Literal.IsMatch(expression)||ParameterExpression.IsMatch(expression)))return null;
        var rewritten=Identifiers.Replace(body,token=>token.Value==oldName?newName:token.Value);
        return Safe(rewritten,true,next)?rewritten:null;
    }
    // Explicit replacement text, not an inferred transformation. This
    // first proof admits exact typed literal returns or a same-type input
    // identity, with complete definite native out assignments.
    internal static bool ExplicitReturnBody(string body,FunctionSignature signature)
    {
        if(body.Length>1024||!AssignedOutputs(body.Trim(),signature,out var returned)||!Safe(body,true,signature))return false;
        return signature.Args.Any(arg=>arg.Mode is null&&arg.Type==signature.Return&&returned=="return "+arg.Name+";")||
            signature.Return=="bool"&&(returned is "return true;" or "return false;")||
            signature.Return=="int"&&Regex.IsMatch(returned,@"\Areturn -?[0-9]{1,9};\z",RegexOptions.CultureInvariant);
    }
    // Exact native After-local computation, not arbitrary wrapper ABI
    // rewriting. A single bounded pure helper can be explicitly supplied.
    // Other source/helper regions remain outside the closed migration proof.
    internal static bool ExplicitAfterBody(Element feature,string source,string helpers)
    {
        if(source.Length>1024||helpers.Length>1024||feature.Signature is not { } signature)return false;
        var canonical=BlueprintCallAfter.Prepare(feature)["source"]!.GetValue<string>();
        if(helpers.Length==0&&source.Trim()==canonical)return true;
        if(signature.Return!="int"||!Regex.IsMatch(canonical,@"\Areturn @[A-Za-z_][A-Za-z0-9_]*;\z",RegexOptions.CultureInvariant))return false;
        string result=canonical[7..^1];
        if(helpers.Length==0)return Regex.IsMatch(source.Trim(),@"\Areturn "+Regex.Escape(result)+@"\s*[+*-]\s*[0-9]{1,9};\z",RegexOptions.CultureInvariant);
        var match=Regex.Match(helpers.Trim(),@"\Aprivate\s+static\s+int\s+([A-Z][A-Za-z0-9_]{0,30})\s*\(\s*int\s+value\s*\)\s*\{\s*return\s+value\s*[+*-]\s*[0-9]{1,9};\s*\}\z",RegexOptions.CultureInvariant);
        return match.Success&&match.Groups[1].Value is not ("Execute" or "After" or "SourceContext" or "IOriginal")&&
            source.Trim()=="return "+match.Groups[1].Value+"("+result+");";
    }
    public static bool PreserveParameterBody(string body,FunctionSignature prior,FunctionSignature next)
    {
        var expression=body.Trim();
        // A mode transition is not a deletion: exact name/type identity,
        // read-only use of the affected parameter, and complete unchanged
        // out assignments are proven before changing any caller storage.
        if(FunctionCreation.ModeMigration(prior,next))
            return AssignedOutputs(expression,prior,out var tail)&&
                (Literal.IsMatch(tail)||ParameterExpression.IsMatch(tail))&&Safe(body,true,prior)&&Safe(body,true,next);
        // A removed/retyped parameter must not be referenced by the proven
        // body. Preserve the exact bytes; no inferred conversion.
        var removed=prior.Args.Except(next.Args).Select(arg=>arg.Name).ToHashSet(StringComparer.Ordinal);
        return (Literal.IsMatch(expression)||ParameterExpression.IsMatch(expression))&&Safe(body,true,prior)&&Safe(body,true,next)&&
            !Identifiers.Matches(expression).Any(token=>removed.Contains(token.Value));
    }
    public void Observe(RevisionCommit commit,Func<string,FunctionSignature?> ownSignature)
    {
        if(!Enabled)return;
        foreach(var change in commit.Changes)
        {
            if(change.Target.FieldId.StartsWith("node-helper:",StringComparison.Ordinal))
            {
                if(change.Value.ValueKind!=JsonValueKind.String||change.Value.GetString()!="")
                {Enabled=false;Failure="A confirmed authored helper is outside the supported closed-source proof";return;}
                continue;
            }
            bool body=change.Target.FieldId.StartsWith("body:",StringComparison.Ordinal);
            if(!body&&!change.Target.FieldId.StartsWith("node:",StringComparison.Ordinal))continue;
            if(change.Value.ValueKind!=JsonValueKind.String||
                !Safe(change.Value.GetString()!,body,body?ownSignature(change.Target.ObjectId)??capturedSignatures.GetValueOrDefault(change.Target):null))
            {Enabled=false;Failure="A confirmed authored body is outside the supported closed-source proof";return;}
        }
    }
}
