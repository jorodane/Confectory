using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text;
using Confectory.Core;

// Public projection of the *accepted* native graph, not a second graph
// model, generated source, interpreter, or behavioral proof.
internal static class BlueprintPublicProjection
{
    internal sealed record Port(string Name,string Type,string? Mode);
    internal sealed record TypedBinding(string Port,string SourceKind,string? Source);
    internal sealed record Node(string NodeID,string Kind,string Label,string? Description,string? Control,
        Port[] Inputs,string Return,string? Callee,TypedBinding[] Bindings,Node[] Children);
    internal sealed record Edge(string Scope,string From,string To,string Port);
    static string Atom(JsonNode? node,int limit=256)
    {
        if(node is not JsonValue value||!value.TryGetValue<string>(out var text)||text.Length>limit||
            text.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c is not ('_' or '-' or '.' or ':' or '/' or '+' or '[' or ']' or '<' or '>' or ',' or ' ' or '*')))return "";
        return text;
    }
    static string? Description(JsonNode? node)
    {
        if(node is not JsonValue value||!value.TryGetValue<string>(out var text)||text.Length>160||
            text.Any(c=>char.IsControl(c)||c is '<' or '>' or '{' or '}' or ';'))return null;
        return text;
    }
    internal static object Create(string implementation,JsonObject graph,Func<string,bool> visible)
    {
        // Native traversal independently establishes scoped stable identity.
        var declared=BlueprintTree.Nodes(graph).Take(2049).ToDictionary(item=>item.Key,StringComparer.Ordinal);
        if(declared.Count>2048)throw new InvalidOperationException("Selected graph exceeds public projection bound");
        int budget=192;bool truncated=false;
        var edges=new List<Edge>();
        var locals=new List<object>();
        var scopes=new List<object>();var outputs=new List<object>();
        string ID(string key)=>BlueprintTree.SourceId(implementation,key);
        string ScopeID(string path)=>path.Length==0?implementation+"/graph":ID(path)+"/graph";
        string Key(string path,string id)=>path.Length==0?id:path+"/"+id;
        string? Ref(string path,string name)=>
            declared.ContainsKey(Key(path,name))?ID(Key(path,name)):null;
        string Endpoint(string path,string name)=>Ref(path,name)??ScopeID(path)+"/boundary:"+name;
        TypedBinding Binding(string path,string name,JsonNode? raw)
        {
            if(raw is not JsonObject source)return new(name,"none",null);
            if(source.ContainsKey("constant"))return new(name,"constant",null);
            if(Atom(source["input"]) is {Length:>0} input)return new(name,"input",ScopeID(path)+"/input:"+input);
            if(Atom(source["local"]) is {Length:>0} local)return new(name,"local",ScopeID(path)+"/local:"+local);
            if(Atom(source["node"]) is {Length:>0} producer)return new(name,"node",Ref(path,producer));
            return new(name,"unverified-binding",null);
        }
        Node[] Walk(JsonObject current,string path,int depth)
        {
            if(depth>8){truncated=true;return [];}
            var nodes=new List<Node>();
            if(scopes.Count<128)
                scopes.Add(new{id=ScopeID(path),entry=Atom(current["entry"],128) is {Length:>0} entry?Endpoint(path,entry):null});
            if(current["exits"] is JsonObject exits)
                foreach(var (name,binding) in exits.Take(64))
                {
                    if(outputs.Count>=128){truncated=true;break;}
                    if(Atom(JsonValue.Create(name)).Length>0)outputs.Add(new{scope=ScopeID(path),binding=Binding(path,name,binding)});
                }
            if(current["locals"] is JsonArray localArray)
                foreach(var local in localArray.Take(64))
                {
                    string id=Atom(local?["id"]),type=Atom(local?["type"]);
                    if(id.Length>0&&type.Length>0&&locals.Count<128)locals.Add(new{id=ScopeID(path)+"/local:"+id,type});
                }
            foreach(var raw in current["nodes"]!.AsArray())
            {
                if(budget--<=0){truncated=true;break;}
                var node=raw!.AsObject();
                string key=Key(path,node["id"]!.GetValue<string>());
                string kind=Atom(node["kind"]),control=Atom(node["control"]);
                if(!declared.ContainsKey(key))throw new InvalidOperationException("Native node identity unavailable");
                string? callee=kind=="call"?Atom(node["feature"]):null;
                if(callee is not null&&(!callee.Contains("::",StringComparison.Ordinal)||!visible(callee)))callee=null;
                var signature=node["signature"] as JsonObject;
                var ports=signature?["args"] is JsonArray args?args.Take(64).Select(arg=>
                    new Port(Atom(arg?["name"]),Atom(arg?["type"]),Atom(arg?["mode"]) is {Length:>0} mode?mode:null)).ToArray():[];
                string result=Atom(signature?["return"]);
                var bindings=new List<TypedBinding>();
                if(node["arguments"] is JsonObject arguments)
                    foreach(var (name,binding) in arguments.Take(64))
                    {
                        if(Atom(JsonValue.Create(name)).Length==0)continue;
                        bindings.Add(Binding(path,name,binding)); // constants never expose actual values
                    }
                var label=kind switch{"graph"=>"compound sequence","code"=>"authored code (behavior unverified)","call"=>callee is null?"function call (unavailable identity)":"public call "+callee,
                    "set"=>"typed assignment","export"=>"typed output",_=>"native "+(kind.Length>0?kind:"operation")};
                string types="("+string.Join(", ",ports.Select(port=>port.Type))+") → "+result;
                var children=kind=="graph"&&node["graph"] is JsonObject nested?Walk(nested,key,depth+1):[];
                nodes.Add(new(ID(key),kind,label+" · "+types,Description(node["intent"]),control,ports,result,callee,bindings.ToArray(),children));
            }
            foreach(var item in current["edges"]!.AsArray())
            {
                if(edges.Count>=384){truncated=true;break;}
                string from=Atom(item?["from"],128),to=Atom(item?["to"],128),port=Atom(item?["port"],128);
                if(from.Length>0&&to.Length>0&&port.Length>0)edges.Add(new(ScopeID(path),Endpoint(path,from),Endpoint(path,to),port));
            }
            return nodes.ToArray();
        }
        var tree=new Node(ScopeID(""),"blueprint","native Blueprint · typed structure only",null,null,[],"",null,[],Walk(graph,"",0));
        var artifact=new{kind="blueprint",status="structure-projected",tree,edges=edges.ToArray(),locals=locals.ToArray(),scopes=scopes.ToArray(),outputs=outputs.ToArray(),truncated,
            claims=new{level="native-typed-structure",semanticReview="not-performed",behaviorValidated=false},
            unknowns=new[]{"authored cell effects","runtime values and dynamic dispatch","behavior and termination"}};
        var result=JsonSerializer.SerializeToElement(artifact,new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if(Encoding.UTF8.GetByteCount(result.GetRawText())>240000)throw new InvalidOperationException("Public graph output exceeds bound");
        return result;
    }
}
