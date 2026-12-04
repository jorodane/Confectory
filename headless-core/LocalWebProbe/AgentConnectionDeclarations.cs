using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Legacy;

// The existing native connection and inherited Settings declarations
// are the public metadata authority. This host enables only a narrower
// offline settings subset; declared transport support is not authorization.
internal static class AgentConnectionDeclarations
{
    internal const string Codex="Confectory.Agent.Codex::Connection",Responses="Confectory.Agent.Responses::Connection",Mock="Confectory.Local::DeterministicFixture";
    internal const string SupportedCodexVersion="0.159.0-alpha.3";
    internal sealed record Field(string Name,string Type,string Help,bool Editable);
    internal sealed record Method(string Id,string Title,string Summary,string Status,string[] Fields,string[] Steps,string? Documentation);
    internal sealed record Provider(string Id,string DisplayName,string Transport,Field[] Fields,Method[] Methods,bool LiveAllowed);
    static string Resource(string name)
    {
        using var stream=typeof(AgentConnectionDeclarations).Assembly.GetManifestResourceStream("AgentDeclarations."+name)??throw new IOException("Missing native connection declaration");
        using var output=new MemoryStream();stream.CopyTo(output);return LegacyRead.Decode(output.ToArray());
    }
    static Element Parse(string name)=>new Parser(Resource(name),"<native-connection-declaration>").ParseElement();
    static string Value(Element element,string key)=>element.Values.TryGetValue(key,out var value)&&value.Value.ValueKind==JsonValueKind.String?value.Value.GetString()!:"";
    internal static Provider[] Load()
    {
        var parent=Parse("ai-connection.Configuration.celem");var baseConnection=Parse("ai-connection.Connection.celem");
        var result=new List<Provider>();
        foreach(string pack in new[]{"agent-codex","agent-responses"})
        {
            var schema=Parse(pack+".Settings.celem");var connection=Parse(pack+".Connection.celem");
            if(schema.Parent!=parent.Id||connection.Parent!=baseConnection.Id||Value(connection,"configurationSchema")!=schema.Id)
                throw new InvalidDataException("Native connection inheritance changed");
            var fields=parent.Fields.Concat(schema.Fields).Select(pair=>new Field(pair.Key,pair.Value.Type,
                Value(schema,"editorHelp"+char.ToUpperInvariant(pair.Key[0])+pair.Key[1..]) is {Length:>0} help?help:Value(parent,"editorHelp"+char.ToUpperInvariant(pair.Key[0])+pair.Key[1..]),
                pair.Key is "model" or "credentialReference" or "executable" or "workspaceTriggerId" or "workspaceCredentialReference" or "maxRounds")).ToArray();
            Method[] methods;
            if(Value(connection,"connectionMethods") is {Length:>0} methodsText)
            {
                var array=JsonNode.Parse(methodsText)!.AsArray();
                methods=array.Select(node=>new Method(node!["id"]!.ToString(),node["title"]!.ToString(),node["summary"]!.ToString(),node["status"]!.ToString(),
                    node["fields"]!.AsArray().Select(item=>item!.ToString()).ToArray(),node["steps"]!.AsArray().Select(item=>item!.ToString()).ToArray(),node["documentation"]?.ToString())).ToArray();
            }
            else methods=[new("http","Responses HTTP","Native Responses declaration","Configuration only; no HTTP request",
                fields.Select(f=>f.Name).ToArray(),["External credential and usage authorization is a separate gate."],null)];
            if(methods.Any(method=>method.Fields.Any(field=>!fields.Any(f=>f.Name==field))))throw new InvalidDataException("Unknown native connection field");
            result.Add(new(connection.Id,Value(connection,"displayName"),Value(connection,"transport"),fields,methods,false));
        }
        result.Add(new(Mock,"Local deterministic fixture","owned-local-fixture",[],
            [new("local","Local fixture","Fixed native Helper/Worker provider","No live service or credentials",[],["Explicit local readiness check, then project binding."],null)],false));
        return result.ToArray();
    }
    // Same public binding-name syntax as native ValidateReference; no
    // environment lookup or secret resolution is performed here.
    internal static bool Reference(string? reference)=>reference is {Length:<=128}&&Regex.IsMatch(reference,
        @"\A(?:|env:(?:OPENAI_API_KEY|CONFECTORY_AI_[A-Z0-9_]+)|codex:managed|relay:[A-Za-z0-9_.-]{1,64})\z",RegexOptions.CultureInvariant);
    internal static bool Identity(string? id)=>id is {Length:>0 and <=32}&&Regex.IsMatch(id,@"\A[a-z][a-z0-9-]*\z",RegexOptions.CultureInvariant);
    internal static bool Model(string? value)=>value is {Length:<=128}&&Regex.IsMatch(value,@"\A[A-Za-z0-9._:/-]*\z",RegexOptions.CultureInvariant);
}
