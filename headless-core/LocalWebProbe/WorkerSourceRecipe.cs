using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

// Explicit mock authoring recipe: a direct zero-input integer function
// with one literal return. No arbitrary code generation or execution.
internal sealed record WorkerSourceProof(string Function,string Implementation,string Variant,string ContractHash,string ImplementationHash);
internal static class WorkerSourceRecipe
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    internal static bool TryNext(string source,out string next)
    {
        next="";
        if(source.Length>128)return false;
        var match=Regex.Match(source,@"\A\s*return\s+(0|-?[1-9][0-9]*)\s*;\s*\z",RegexOptions.CultureInvariant);
        if(!match.Success||!int.TryParse(match.Groups[1].Value,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int n)||n>=int.MaxValue)return false;
        next="return "+(n+1).ToString(CultureInfo.InvariantCulture)+";";return true;
    }
    // The fixed mock independently emits this exact public tree, not a
    // second maintenance task. Host validation recognizes the recipe.
    internal static JsonElement Projection(WorkerSourceProof proof,string body,long version)
    {
        string bodyHash=Hash(body);
        object Node(string kind,string label,string position,object[] children)=>new{kind,label,callee=(string?)null,nodeID=Hash(bodyHash+"|"+position)[..24],
            certainty="syntax only; behavior unverified",children};
        return JsonSerializer.SerializeToElement(new{proof.Function,proof.Implementation,proof.Variant,sourceVersion=version,sourceRevision=0L,
            bodyHash,proof.ContractHash,proof.ImplementationHash,status="syntax-projected",
            claims=new{level="syntactic-outline",semanticReview="not-performed",behaviorValidated=false},
            unknowns=new[]{"callee effects and dynamic dispatch","alias/data flow","termination and determinism","concurrency and cancellation correctness","pre/postcondition satisfaction"},
            diagnosticCodes=Array.Empty<string>(),tree=Node("block","sequence","root",[Node("return","return","root/0",[])]),truncated=false},Web);
    }
}
