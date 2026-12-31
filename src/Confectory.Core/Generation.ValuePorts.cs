using System.Text;
using System.Text.Json;

namespace Confectory.Core;

public static partial class Generation
{
    // An implementation may expose a subset of its existing typed imports to
    // its own data-driven code. No name lookup outside this static switch.
    public static IEnumerable<KeyValuePair<string,Import>> ValuePorts(Element implementation)
    {
        if(!implementation.Values.TryGetValue("linkedValuePorts",out var row))yield break;
        if(row.Value.ValueKind!=JsonValueKind.String||row.Origin!=implementation.Id)
            throw new BuildError("VALUE_PORT","Expected locally declared import aliases",row.Loc);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(string alias in row.Value.GetString()!.Split(',')){
            if(!seen.Add(alias)||!implementation.Imports.TryGetValue(alias,out var imported)||imported.Scope!=null||
                imported.Origin!=implementation.Id||imported.Signature.Return is not ("int" or "string")||
                imported.Signature.Args.Any(a=>a.IsRef||a.Type is not ("int" or "string")))
                throw new BuildError("VALUE_PORT","Expected distinct direct int/string value imports",row.Loc);
            yield return new(alias,imported);
        }
    }
    static string PortAdapter(Element implementation,IReadOnlySet<string>? asyncImports)
    {
        if(!implementation.Values.ContainsKey("linkedValuePorts"))return "";
        var code=new StringBuilder("private object[] InvokeLinkedValue(string port,object[] args){switch(port){");
        foreach(var (alias,import) in ValuePorts(implementation)){
            if(asyncImports?.Contains(import.Id)==true)throw new BuildError("VALUE_PORT","Async port requires a continuation",import.Loc);
            var args=new List<string>();var outputs=new List<string>{"result"};int index=0;
            foreach(var p in import.Signature.Args){
                if(p.IsOut){
                    string name="v"+outputs.Count;outputs.Add(name);args.Add("out "+p.Type+" "+name);
                }else args.Add("("+p.Type+")args["+(index++)+"]");
            }
            code.Append("case ").Append(JsonSerializer.Serialize(alias)).Append(" when args.Length==").Append(index)
                .Append(":{var result=calls.").Append(alias).Append(".Invoke(").Append(string.Join(",",args))
                .Append(");return new object[]{").Append(string.Join(",",outputs)).Append("};}");
        }
        return code.Append("default:throw new System.ArgumentException(\"Unlinked value port\");}}").ToString();
    }
}
