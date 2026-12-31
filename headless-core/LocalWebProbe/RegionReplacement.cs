using System.Text.Json.Nodes;
using Confectory.Core;

internal sealed partial class BlueprintRelocation
{
    // The client chooses from the current document's ports. Neither a source
    // expression nor a caller-supplied value or type is part of the receipt.
    internal sealed record Port(string Key,string Type,bool Awaited=false);
    internal sealed record Replacement(string Name,string Cell,string To,Port[] Inputs,Port[] Sources,Port[] Outputs,Port[] Results);
    static IEnumerable<Port> Results(JsonObject node)
    {
        var signature=node["signature"]!;
        bool awaited=node["async"]?.GetValue<bool>()==true;
        if(signature["return"]!.ToString() is not "void")yield return new(Id(node),signature["return"]!.ToString(),awaited);
        foreach(var pin in signature["args"]!.AsArray().OfType<JsonObject>().Where(p=>p["mode"]?.ToString()=="out"))
            yield return new(Id(node)+"."+pin["name"],pin["type"]!.ToString(),awaited);
    }
    // Nominal references keep their exact CLR contract, including cardinality.
    // Never treat an untyped ObjectModel handle as an interchangeable value.
    static bool WireType(string type)=>ContextValueContract.Primitive(InformationStructs.BaseType(type))||
        InformationStructs.IsType(type);
    static bool Mappable(JsonObject n)=>Member(n)&&n["kind"]!.ToString() is "call" or "code"&&
        n["asyncRepeat"]==null&&n["forwardCallerStorage"]?.GetValue<bool>()!=true&&
        n["implementationContext"]==null&&n["executionSource"]==null&&
        (n["signature"]!["return"]!.ToString()=="void"||WireType(n["signature"]!["return"]!.ToString()))&&
        n["signature"]!["args"]!.AsArray().All(p=>p!["mode"]?.ToString() is null or "out"&&
            WireType(p["type"]!.ToString()));
    static HashSet<string> Owned(IReadOnlyDictionary<string,JsonObject> nodes,string[] members)
    {
        var selected=members.ToHashSet(StringComparer.Ordinal);
        // Include nested completion blocks. Their inputs can be external, but
        // their local results are never visible beyond their completion lane.
        var children=nodes.Values.Where(n=>n["branchOwner"]!=null).ToLookup(n=>n["branchOwner"]!.ToString());
        var pending=new Queue<string>(members);
        while(pending.TryDequeue(out var key))
            foreach(var child in children[key])if(selected.Add(Id(child)))pending.Enqueue(Id(child));
        return selected;
    }
    static IEnumerable<Port> Arguments(JsonObject n){
        foreach(var p in n["signature"]!["args"]!.AsArray().OfType<JsonObject>().Where(p=>p["mode"]==null))
            yield return new(Id(n)+"."+p["name"],p["type"]!.ToString());
    }
    static JsonObject ResultBinding(string key,IReadOnlyDictionary<string,string>? map=null)
    {
        var parts=key.Split('.',2);
        var obj=new JsonObject{["node"]=map?.GetValueOrDefault(parts[0])??parts[0]};
        if(parts.Length==2)obj["output"]=parts[1];
        return obj;
    }
    internal IEnumerable<Replacement> Replacements(JsonObject root)
    {
        if(!HasRegions||prior.Count>=8||observed.ScopedProviderProof||observed.ScopedNativeProof)return [];
        var nodes=root["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(Id);
        if(nodes.Count>48)return [];
        var unavailable=library.Sites.SelectMany(s=>s.Cells).ToHashSet();
        foreach(var node in nodes.Values)
            if(node["branchOwner"] is {} owner)unavailable.Add(owner.ToString());
        var plans=new List<Replacement>();
        foreach(var def in library.Items){
            var body=def.Members.Select(k=>nodes[k]).ToArray();
            var owned=Owned(nodes,def.Members);
            var content=body.Concat(nodes.Values.Where(n=>owned.Contains(Id(n))&&n["branchOwner"]!=null)).ToArray();
            if(content.Any(n=>!Mappable(n))||nodes.Count+content.Length>64)continue;
            var inputs=content.SelectMany(Arguments).Where(p=>{
                var key=p.Key.Split('.',2);
                var value=nodes[key[0]]["arguments"]?[key[1]];
                return value?["node"] is not {} source||!owned.Contains(source.ToString());
            }).ToArray();
            var results=body.SelectMany(Results).ToArray();
            if(inputs.Length>16||results.Length>32)continue;
            foreach(var lane in Lanes(root,true)){
                var earlier=new List<Port>();
                foreach(var node in lane){
                    var id=Id(node);
                    if(!unavailable.Contains(id)&&node["async"]?.GetValue<bool>()!=true&&Mappable(node)&&
                        (node["kind"]!.ToString()=="call"||observed.Sources.TryGetValue(id,out var bytes)&&SimpleSource(bytes))){
                        var sources=Arguments(node).Concat(earlier).Take(64).ToArray();
                        var outputs=Results(node).ToArray();
                        if(outputs.Length<=16&&inputs.All(i=>sources.Any(p=>p.Type==i.Type))&&
                           outputs.GroupBy(p=>p.Type).All(g=>results.Count(p=>p.Type==g.Key)>=g.Count())){
                            var to=root["edges"]!.AsArray().Single(e=>e!["from"]!.ToString()==id&&e["port"]!.ToString()=="next")!["to"]!.ToString();
                            plans.Add(new(def.Name,id,to,inputs,sources,outputs,results));
                        }
                    }
                    if(Mappable(node))earlier.AddRange(Results(node));
                }
            }
        }
        return plans;
    }
    internal string ReviewTitle(System.Text.Json.JsonElement value,JsonObject graph)
    {
        var c=Read(value)!;
        return SequenceTitle(value,c.Op=="replace"?Replacements(graph).Single(p=>Fits(p,c)):null);
    }
    static Command DefaultReplacement(Replacement plan,long version)
    {
        var used=new HashSet<string>();
        string Pick(Port p,Port[] options,bool output){
            var choices=options.Where(o=>p.Type==o.Type&&(!output||!used.Contains(o.Key)));
            var first=choices.FirstOrDefault(o=>!used.Contains(o.Key))??choices.First();
            used.Add(first.Key);
            return first.Key;
        }
        var inputs=plan.Inputs.Select(p=>Pick(p,plan.Sources,false)).ToArray();
        used.Clear();
        return new("replace",plan.Name,plan.Cell,plan.To,version,Inputs:inputs,
            Outputs:plan.Outputs.Select(p=>Pick(p,plan.Results,true)).ToArray());
    }

    static bool Bound(Port[] pins,Port[] options,string[]? chosen)=>chosen!=null&&pins.Length==chosen.Length&&
        pins.Select((p,i)=>options.Any(o=>o.Key==chosen[i]&&o.Type==p.Type)).All(ok=>ok);
    static bool Fits(Replacement p,Command c)=>p.Name==c.Source&&p.Cell==c.From&&p.To==c.To&&
        Bound(p.Inputs,p.Sources,c.Inputs)&&Bound(p.Outputs,p.Results,c.Outputs)&&
        c.Outputs!.Distinct().Count()==p.Outputs.Length;
    // Splice at the original execution position. Rewrite exact return/out
    // references only, leaving unrelated branches and lexical scopes intact.
    static void ReplaceSite(JsonObject root,Replacement plan,Command cmd,Dictionary<string,string> map,List<JsonObject> fresh,string entry)
    {
        var nodes=root["nodes"]!.AsArray();var edges=root["edges"]!.AsArray();
        var old=nodes.OfType<JsonObject>().Single(n=>Id(n)==cmd.From);
        for(int i=0;i<plan.Inputs.Length;i++){
            var pin=plan.Inputs[i].Key.Split('.',2);
            var choice=cmd.Inputs![i].Split('.',2);
            var target=fresh.Single(n=>Id(n)==map[pin[0]]);
            target["arguments"]![pin[1]]=choice[0]==cmd.From?
                old["arguments"]![choice[1]]!.DeepClone():ResultBinding(cmd.Inputs[i]);
        }
        if(root["entry"]?.ToString()==cmd.From)root["entry"]=entry;
        foreach(var edge in edges.OfType<JsonObject>().Where(e=>e["to"]!.ToString()==cmd.From))edge["to"]=entry;
        edges.Remove(Edge(root,cmd.From,cmd.To)!);
        nodes.Remove(old);
        void Redirect(JsonNode? value){
            if(value is JsonObject o){
                if(o["node"]?.ToString()==cmd.From&&o.All(p=>p.Key is "node" or "output")){
                    string key=cmd.From+(o["output"] is {} name?"."+name:"");
                    int index=Array.FindIndex(plan.Outputs,p=>p.Key==key);
                    if(index<0)throw new InvalidDataException("Unknown result pin");
                    var replacement=ResultBinding(cmd.Outputs![index],map);
                    o.Clear();foreach(var (k,v) in replacement)o[k]=v!.DeepClone();
                    return;
                }
                foreach(var (k,v) in o)if(k is not ("constant" or "graph"))Redirect(v);
            }else if(value is JsonArray a)foreach(var item in a)Redirect(item);
        }
        foreach(var n in nodes)Redirect(n!["arguments"]);
        Redirect(root["exits"]);
    }
}
