using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class BlueprintRelocation
{
    // A lexical function references its original cells. Each call is lowered
    // inline with fresh native identities. It owns no writable copy of a body.
    sealed record Region(string Name,string[] Members,string[] Latest);
    sealed record Site(string Name,string[] Cells,string[] Definition);
    sealed record Library(Region[] Items,BlueprintInsertion.SourceRecord[] Links,Site[] Sites);
    Library library=new([],[],[]);
    public object SequenceSites()=>library.Sites.Select(s=>new{s.Name,s.Cells,s.Definition,target=observed.BodyTarget}).ToArray();
    readonly Stack<Library> history=new();
    public IEnumerable<BlueprintInsertion.SourceRecord> Linked=>library.Links;
    public bool SequencesOnly {get;init;}
    public bool HasRegions=>library.Items.Length>0;
    static bool SimpleSource(byte[] bytes)=>ObservedBlueprint.ParseObject(bytes).All(p=>p.Key is "schema" or "node" or "definitionHash" or "source");
    static bool Member(JsonObject node)=>node["kind"]?.ToString() is "code" or "call" or "set" or "property" or "property-ref" or "property-set"&&
        node["control"]?.ToString()=="next"&&node["signature"] is JsonObject&&
        new[]{"iteration","repeatBlock","executionEnum","postCall","retainedCode","sourceIdentity","contextBoundary"}.All(k=>node[k]==null);
    static string Id(JsonNode n)=>n["id"]!.GetValue<string>();
    // Follow execution edges, not file order. A completion lane belongs to its
    // await site and cannot be extracted or entered independently.
    static IEnumerable<List<JsonObject>> Lanes(JsonObject graph,bool single=false)
    {
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().Where(n=>n["branchOwner"]==null).ToDictionary(Id);
        var edges=graph["edges"]!.AsArray().OfType<JsonObject>().ToArray();
        // Stop at splits and joins. Never combine cells in sibling arms.
        var starts=nodes.Keys.Where(id=>!edges.Any(e=>e["port"]!.ToString()=="next"&&e["to"]!.ToString()==id)).ToArray();
        foreach(var start in starts){
            var chain=new List<JsonObject>();var id=start;
            while(nodes.Remove(id,out var node)){
                if(!Member(node)||edges.Count(e=>e["to"]!.ToString()==id)>1)break;
                var outgoing=edges.Where(e=>e["from"]!.ToString()==id&&e["port"]!.ToString()=="next").ToArray();
                if(outgoing.Length!=1)break;
                chain.Add(node);id=outgoing[0]["to"]!.ToString();
            }
            if(chain.Count>=(single?1:2))yield return chain;
        }
    }
    static bool Sequence(Command c)=>c.Op is "extract" or "invoke" or "replace";
    internal static string SequenceTitle(JsonElement value,Replacement? plan=null)
    {
        var c=Read(value)!;
        if(c.Op=="replace"){
            static string Pairs(Port[]? pins,string[] keys)=>string.Join(", ",pins==null?keys:
                pins.Zip(keys,(pin,key)=>pin.Key+" ← "+key));
            return "교체 · "+c.From+" → "+c.Source+" · 입력 "+Pairs(plan?.Inputs,c.Inputs!)+" · 출력 "+Pairs(plan?.Outputs,c.Outputs!);
        }
        return c.Op=="extract"?"추출 · "+c.Source+" → "+c.From+" · "+c.To:
            "호출 · "+c.Source+" · "+c.From+" → "+c.To+" · "+(c.Input==null?"같은 입력":"직전 반환 → "+c.Input);
    }
    // Discovery discloses the confirmed contract only. Never return
    // implementation text, arguments, constants or editor drafts.
    internal string? SequenceContract(JsonElement value,long version,JsonObject graph)
    {
        if(Read(value) is not {} cmd||cmd.Version!=version||!Sequence(cmd))return null;
        if(cmd.Op=="replace")return observed.BodyTarget+" · "+cmd.From+" → "+cmd.Source;
        var chain=Lanes(graph).SingleOrDefault(l=>l.Any(n=>Id(n)==cmd.From));
        if(chain==null)return null;
        var keys=cmd.Op=="extract"?Members(chain,cmd):library.Items.Single(r=>r.Name==cmd.Source).Members;
        string Describe(JsonObject n){
            var sig=n["signature"]!;
            var args=sig["args"]!.AsArray().Select(p=>string.Join(" ",p!["mode"],p["type"],p["name"]).Trim());
            return (n["async"]?.GetValue<bool>()==true?"async ":"")+Id(n)+"("+string.Join(", ",args)+") → "+sig["return"];
        }
        return observed.BodyTarget+" · "+string.Join(" · ",chain.Where(n=>keys.Contains(Id(n))).Select(Describe));
    }
    static string[] Members(List<JsonObject> chain,Command cmd)=>
        chain.SkipWhile(n=>Id(n)!=cmd.Source).TakeWhile(n=>Id(n)!=cmd.From).Select(Id).Append(cmd.From).ToArray();
    static bool NameAllowed(string name)=>name.Length is >0 and <=48&&name.Trim()==name&&
        name.All(c=>char.IsLetterOrDigit(c)||c is ' ' or '_' or '-');
    internal static bool SequenceValue(JsonElement value)=>Read(value) is {} c&&Sequence(c);
    static IEnumerable<string> PipePins(JsonObject[] body)
    {
        var type=body[^1]["signature"]!["return"]!.ToString();
        if(type=="void")yield break;
        var inside=body.Select(Id).ToHashSet();
        foreach(var n in body)
        foreach(var p in n["signature"]!["args"]!.AsArray().OfType<JsonObject>()){
            var name=p["name"]!.ToString();
            if((name!="target"||!FeatureBlueprint.IsPropertyNode(n["kind"]?.ToString()))&&p["mode"]==null&&p["type"]!.ToString()==type&&n["arguments"]?[name] is JsonObject v&&
                (v.Count==1&&(v["input"]!=null||v["local"]!=null||v.ContainsKey("constant"))||
                    v["node"] is {} key&&!inside.Contains(key.ToString())))yield return Id(n)+"."+name;
        }
    }
    IEnumerable<Command> SequenceChoices(JsonObject root,long version,Func<RevisionTarget,RevisionValue?> get)
    {
        if(prior.Count>=8||observed.ScopedProviderProof||observed.ScopedNativeProof||
            root["nodes"]!.AsArray().Count>48)return [];
        // Generated constants and wrappers do not own a writable source.
        // Refuse the entire selection if any owned completion is ineligible.
        var nodes=root["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(Id);
        var blocked=new HashSet<string>();
        foreach(var n in nodes.Values){
            if(Member(n)&&(n["kind"]!.ToString()!="code"||
                get(new(observed.ScopeId,"node:"+Id(n)))?.Value.ValueKind==JsonValueKind.String&&
                (!observed.Sources.TryGetValue(Id(n),out var bytes)||SimpleSource(bytes))))continue;
            var owner=n;
            while(owner["branchOwner"] is {} parent)owner=nodes[parent.ToString()];
            blocked.Add(Id(owner));
        }
        return Lanes(root).SelectMany(lane=>LaneChoices(root,lane,version,blocked)).Where(c=>Text(c).Length<=4096).Take(512);
    }
    IEnumerable<Command> LaneChoices(JsonObject root,List<JsonObject> chain,long version,HashSet<string> blocked)
    {
        var used=library.Sites.SelectMany(s=>s.Cells).ToHashSet();
        var result=new List<Command>();
        foreach(var item in library.Items){
            int at=chain.FindIndex(n=>Id(n)==item.Latest[^1]);
            if(at<0)continue;
            var body=item.Members.Select(k=>chain.Single(n=>Id(n)==k)).ToArray();
            // Reapply after the last use, or later on its continuation.
            for(int i=at;i<chain.Count;i++){
                if(i>at&&used.Contains(Id(chain[i])))break;
                string after=Id(chain[i]);
                string to=root["edges"]!.AsArray().Single(e=>e!["from"]!.ToString()==after&&e["port"]!.ToString()=="next")!["to"]!.ToString();
                var cmd=new Command("invoke",item.Name,after,to,version);
                result.Add(cmd);
                foreach(var pin in PipePins(body))result.Add(cmd with{Input=pin});
            }
        }
        // Reserve one history slot for the first use of a new definition.
        if(prior.Count>=7)return result;
        long suffix=version+1;
        while(library.Items.Any(r=>r.Name.Equals("Local_"+suffix,StringComparison.OrdinalIgnoreCase)))suffix++;
        used.UnionWith(blocked);
        for(int i=0;i<chain.Count;i++){
            if(!Member(chain[i])||used.Contains(Id(chain[i])))continue;
            for(int j=i+1;j<chain.Count&&j<i+8&&Member(chain[j])&&!used.Contains(Id(chain[j]));j++)
                result.Add(new("extract",Id(chain[i]),Id(chain[j]),"Local_"+suffix,version));
        }
        return result.Take(512);
    }
    bool ApplySequence(Command cmd,JsonObject root,Dictionary<string,byte[]> sources,
        Func<RevisionTarget,RevisionValue?> get,Func<string,bool> reserved,out Library next)
    {
        next=library;
        var replacement=cmd.Op=="replace"?Replacements(root).SingleOrDefault(p=>Fits(p,cmd)):null;
        if(cmd.Op=="replace"?replacement==null:!SequenceChoices(root,cmd.Version,get).Any(option=>option==cmd||
            cmd.Op=="extract"&&option with{To=cmd.To}==cmd&&NameAllowed(cmd.To)))return false;
        var chain=Lanes(root,true).Single(lane=>lane.Any(n=>Id(n)==cmd.From));
        if(cmd.Op=="extract"){
            if(library.Items.Any(r=>r.Name.Equals(cmd.To,StringComparison.OrdinalIgnoreCase)))return false;
            var members=Members(chain,cmd);
            next=library with{Items=[..library.Items,new(cmd.To,members,members)],Sites=[..library.Sites,new(cmd.To,members,members)]};
            return true;
        }
        var region=library.Items.Single(r=>r.Name==cmd.Source);
        var nodes=root["nodes"]!.AsArray();var edges=root["edges"]!.AsArray();
        var all=nodes.OfType<JsonObject>().ToArray();
        var selected=region.Members.ToHashSet();
        foreach(var member in all.Where(n=>n["branchOwner"]!=null)){
            var owner=member["branchOwner"]!.ToString();
            while(all.FirstOrDefault(n=>Id(n)==owner)?["branchOwner"] is {} parent)owner=parent.ToString();
            if(selected.Contains(owner))selected.Add(Id(member));
        }
        if(nodes.Count+selected.Count>64||all.Any(n=>selected.Contains(Id(n))&&!Member(n)))return false;
        string seed=observed.ScopeId+"/local/"+cmd.Version+"/"+region.Name+"/";
        var map=selected.ToDictionary(k=>k,k=>NewId(seed+k),StringComparer.Ordinal);
        if(map.Values.Distinct().Count()!=map.Count||map.Values.Intersect(all.Select(Id)).Any())return false;
        var pending=new List<(RevisionTarget Source,string Key,string Path)>();
        var fresh=new List<JsonObject>();
        foreach(var original in all.Where(n=>selected.Contains(Id(n)))){
            var clone=original.DeepClone().AsObject();string key=Id(original),local=map[key];
            clone["id"]=local;
            if(clone["branchOwner"] is {} owner)clone["branchOwner"]=map[owner.ToString()];
            RemapBindings(clone["arguments"],map);
            if(cmd.Input!=null&&cmd.Input.StartsWith(key+".",StringComparison.Ordinal))
                clone["arguments"]![cmd.Input[(key.Length+1)..]]=new JsonObject{["node"]=region.Latest[^1]};
            if(clone["kind"]!.ToString()=="code"){
                var source=new RevisionTarget(observed.ScopeId,"node:"+key);
                if(get(source)?.Value.ValueKind!=JsonValueKind.String||!sources.TryGetValue(key,out var bytes)||
                    !SimpleSource(bytes))return false;
                string file=local+".node.json",path=directory.Length==0?file:directory+"/"+file;
                if(reserved(path))return false;
                clone["implementation"]=file;pending.Add((source,local,path));
            }
            fresh.Add(clone);
        }
        var destination=Edge(root,cmd.From,cmd.To);
        if(destination==null)return false;
        // Snapshot outgoing edges before splicing, including all completion
        // continuations. Never redirect an input on the earlier invocation.
        foreach(var edge in edges.OfType<JsonObject>().Where(e=>selected.Contains(e["from"]!.ToString())).ToArray()){
            var copy=edge.DeepClone().AsObject();
            string from=edge["from"]!.ToString(),to=edge["to"]!.ToString();
            copy["from"]=map[from];
            if(from==region.Members[^1]&&edge["port"]!.ToString()=="next")copy["to"]=cmd.To;
            else if(map.TryGetValue(to,out var target))copy["to"]=target;
            else if(to.StartsWith("return:",StringComparison.Ordinal)&&map.TryGetValue(to[7..],out var owner))copy["to"]="return:"+owner;
            else return false;
            edges.Add(copy);
        }
        int index=nodes.IndexOf(all.Single(n=>Id(n)==cmd.From));
        if(replacement!=null){
            ReplaceSite(root,replacement,cmd,map,fresh,map[region.Members[0]]);
        }else{
            destination["to"]=map[region.Members[0]];
            var outputs=region.Latest.Zip(region.Members).ToDictionary(x=>x.First,x=>map[x.Second]);
            // Include both arms of later splits and nested completion lanes,
            // without touching consumers between the old site and the new one.
            var downstream=new HashSet<string>{cmd.To};
            var queue=new Queue<string>(downstream);
            var nextEdges=edges.OfType<JsonObject>().ToLookup(e=>e["from"]!.ToString(),e=>e["to"]!.ToString());
            while(queue.TryDequeue(out var id))
                foreach(var to in nextEdges[id])if(downstream.Add(to))queue.Enqueue(to);
            foreach(var consumer in all.Where(n=>downstream.Contains(Id(n))))RemapBindings(consumer["arguments"],outputs);
            RemapBindings(root["exits"],outputs);
            index++;
        }
        foreach(var n in fresh)nodes.Insert(index++,n);
        var defs=definitions(root);
        if(defs["state"]?.ToString()!="node-definitions")return false;
        var hashes=defs["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(Id,n=>n["definitionHash"]!.ToString());
        var links=new List<BlueprintInsertion.SourceRecord>();
        foreach(var p in pending){
            var record=new BlueprintInsertion.SourceRecord(p.Source,p.Key,p.Key,p.Path,hashes[p.Key]);
            sources.Add(p.Key,record.Record(get(p.Source)!.Value.GetString()!));links.Add(record);
        }
        var updated=region with{Latest=region.Members.Select(k=>map[k]).ToArray()};
        next=new(library.Items.Select(r=>replacement==null&&r==region?updated:r).ToArray(),[..library.Links,..links],[..library.Sites,new(region.Name,updated.Latest,region.Members)]);
        return true;
    }
}
