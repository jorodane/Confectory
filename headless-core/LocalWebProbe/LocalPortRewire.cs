using System.Text.Json;
using System.Text.Json.Nodes;

// A revision-scoped bijection of the existing formal ports. Their identity
// within that revision is (definition, direction, old name, exact type).
// Never infer a source from caption, position or a project-wide name search.
internal sealed partial class FunctionCreation
{
    // The server records expanded calls for recovery. Owner retries send the
    // original compact request, never reconstruct it against a newer revision.
    internal static bool PortReceipt(JsonElement sent,JsonElement saved)=>
        Shape(sent,"revision","signature","localEdit")&&Shape(saved,"revision","signature","localEdit","calls")&&
        sent.EnumerateObject().All(p=>JsonElement.DeepEquals(p.Value,saved.GetProperty(p.Name)));

    // A normal body edit can reconnect values, but must not implicitly
    // reinterpret a surviving local ABI, even when both inputs are integers.
    static bool SamePortContracts(JsonElement before,JsonElement after)
    {
        if(!before[0].TryGetProperty("localFunctions",out var prior)||
           !after[0].TryGetProperty("localFunctions",out var current))return true;
        static IEnumerable<string> Pins(JsonElement def){
            yield return StringAt(def,"type")??"";
            yield return StringAt(def,"frameMode")??"";
            foreach(string side in new[]{"parameters","exports"}){
                yield return side;
                if(def.TryGetProperty(side,out var ports))
                    foreach(var p in ports.EnumerateArray())yield return StringAt(p,"type")+" "+StringAt(p,"name");
            }
        }
        var existing=prior.EnumerateArray().ToDictionary(d=>StringAt(d,"id")!,StringComparer.Ordinal);
        return current.EnumerateArray().All(d=>!existing.TryGetValue(StringAt(d,"id")!,out var old)||
            Pins(d).SequenceEqual(Pins(old)));
    }

    sealed record PortMove(string From,string Name,string Type);
    static IEnumerable<(string Owner,JsonObject Row)> LocalRows(JsonArray root)
    {
        foreach(var node in root)yield return ("$root",node!.AsObject());
        foreach(var d in root[0]!["localFunctions"]!.AsArray())
            if(d!["calls"] is JsonArray body)
                foreach(var node in body)yield return (d["id"]!.ToString(),node!.AsObject());
    }

    static object[] LocalPortIndex(JsonElement calls)
    {
        if(!calls[0].TryGetProperty("localFunctions",out _))return [];
        var root=JsonNode.Parse(calls.GetRawText())!.AsArray();
        var rows=LocalRows(root).Where(r=>r.Row["localFunctionId"]!=null)
            .ToLookup(r=>r.Row["localFunctionId"]!.ToString(),StringComparer.Ordinal);
        return root[0]!["localFunctions"]!.AsArray().OfType<JsonObject>().Where(d=>d["parameters"]!=null)
            .Select(d=>{
                string id=d["id"]!.ToString();
                var uses=rows[id].Select(x=>new{owner=x.Owner,cell=x.Row["cell"]!.ToString()}).ToArray();
                return (object)new{id,signature=rows[id].First().Row["signature"]!.ToString(),uses};
            }).ToArray();
    }

    // Only visit a typed operand or an export's node in this lexical body.
    // Arguments may themselves be named "input" or "node". Never interpret a
    // literal, declaration, execution edge or another definition as an operand.
    static void MapSources(JsonNode? n,string key,IReadOnlyDictionary<string,string> names)
    {
        if(n is JsonArray list){foreach(var v in list)MapSources(v,key,names);return;}
        if(n is not JsonObject obj)return;
        if(obj[key] is JsonValue raw&&raw.TryGetValue<string>(out var s)&&names.TryGetValue(s,out var mapped)){
            obj[key]=mapped;
        }
        foreach(var pair in obj)
            if(pair.Key!="localFunctions"||pair.Value is not JsonArray)MapSources(pair.Value,key,names);
    }

    static PortMove[]? MapPins(JsonElement list,JsonArray origin,HashSet<string> names)
    {
        if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()!=origin.Count)return null;
        var available=origin.OfType<JsonObject>().ToDictionary(p=>p["name"]!.ToString(),p=>p["type"]!.ToString(),StringComparer.Ordinal);
        var pins=new List<PortMove>();
        foreach(var v in list.EnumerateArray()){
            if(!Shape(v,"from","name","type")||StringAt(v,"from") is not {} from||
               !available.Remove(from,out var type)||type!=StringAt(v,"type")||
               StringAt(v,"name") is not {Length:>0 and <=32} name||!names.Add(name))return null;
            pins.Add(new(from,name,type));
        }
        return pins.ToArray();
    }

    JsonElement? MoveLocalPorts(JsonElement confirmed,JsonElement move)
    {
        bool split=move.ValueKind==JsonValueKind.Object&&move.TryGetProperty("split",out _);
        string[] fields=["id","signature","inputs","outputs","uses"];
        if(!Shape(move,split?[..fields,"split"]:fields)||StringAt(move,"id") is not {} id||
           !confirmed[0].TryGetProperty("localFunctions",out _))return null;
        var root=JsonNode.Parse(confirmed.GetRawText())!.AsArray();
        var definitions=root[0]!["localFunctions"]!.AsArray().OfType<JsonObject>().ToDictionary(d=>d["id"]!.ToString(),StringComparer.Ordinal);
        if(!definitions.TryGetValue(id,out var source)||source["parameters"] is not JsonArray old)return null;
        var names=new HashSet<string>(StringComparer.Ordinal);
        var oldOut=source["exports"]?.AsArray()??new JsonArray();
        if(MapPins(move.GetProperty("inputs"),old,names) is not {} ins||
           MapPins(move.GetProperty("outputs"),oldOut,names) is not {} outs||
           move.GetProperty("uses") is not {ValueKind:JsonValueKind.Array} uses)return null;
        var sites=LocalRows(root).Where(p=>p.Row["localFunctionId"]?.ToString()==id)
            .ToDictionary(p=>(p.Owner,p.Row["cell"]!.ToString()),p=>p.Row);
        if(uses.GetArrayLength()==0||split!=(uses.GetArrayLength()<sites.Count))return null;
        var selected=new List<(string Owner,string Cell,JsonObject Call)>();
        foreach(var use in uses.EnumerateArray()){
            if(!Shape(use,"owner","cell")||StringAt(use,"owner") is not {} owner||StringAt(use,"cell") is not {} cell||
               !sites.Remove((owner,cell),out var row)||row["signature"]!.ToString()!=StringAt(move,"signature"))return null;
            selected.Add((owner,cell,row));
        }
        var def=source;
        if(split){
            var fork=move.GetProperty("split");
            if(!Shape(fork,"id","name")||StringAt(fork,"id") is not {} fresh||definitions.ContainsKey(fresh)||
               StringAt(fork,"name") is not {} label)return null;
            def=source.DeepClone().AsObject();
            def["id"]=fresh;def["name"]=label;
            root[0]!["localFunctions"]!.AsArray().Add(def);
        }
        def["parameters"]=JsonSerializer.SerializeToNode(ins.Select(p=>new{name=p.Name,type=p.Type}));
        MapSources(def["calls"],"input",ins.ToDictionary(p=>p.From,p=>p.Name,StringComparer.Ordinal));
        if(outs.Length>0){
            var sources=oldOut.OfType<JsonObject>().ToDictionary(p=>p["name"]!.ToString(),p=>p["node"]!.ToString(),StringComparer.Ordinal);
            def["exports"]=JsonSerializer.SerializeToNode(outs.Select(p=>new{name=p.Name,type=p.Type,node=sources[p.From]}));
        }
        if(SequenceSignature(JsonSerializer.SerializeToElement(def),def["type"]!.ToString(),false) is not {} parsed)return null;
        var signature=parsed.Signature.Format();
        if(signature==StringAt(move,"signature")&&!split)return null;
        foreach(var group in selected.GroupBy(p=>p.Owner)){
            var aliases=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var (_,cell,call) in group){
                var args=new JsonObject();
                foreach(var p in ins)args[p.Name]=call["arguments"]![p.From]!.DeepClone();
                call["arguments"]=args;call["signature"]=signature;
                call["localFunctionId"]=def["id"]!.ToString();call["id"]="$local:"+def["id"]!.ToString();
                foreach(var p in outs)aliases.Add(cell+"."+p.From,cell+"."+p.Name);
            }
            if(group.Key=="$root")MapSources(root,"node",aliases);
            else{
                var owner=definitions[group.Key];
                MapSources(owner["calls"],"node",aliases);
                MapSources(owner["exports"],"node",aliases);
            }
        }
        return JsonSerializer.SerializeToElement(root);
    }
}
