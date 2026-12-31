using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Bounded native same-scope structural relocation. The prior insertion
// engine owns the base projection; while a relocation stack is active,
// its topology is frozen. Source drafts remain independent. Every action
// is one journal receipt, copied leaves have new native definition hashes.
internal sealed partial class BlueprintRelocation
{
    public const string Field="$cell-relocate";
    readonly ObservedBlueprint observed;
    readonly string directory;
    readonly Func<Func<RevisionTarget,RevisionValue?>,JsonObject> baseGraph;
    readonly Func<Func<RevisionTarget,RevisionValue?>,Dictionary<string,byte[]>> baseRecords;
    readonly Func<JsonObject,JsonObject> definitions;
    readonly List<JsonObject> prior=[];
    readonly Dictionary<RevisionTarget,BlueprintInsertion.SourceRecord> copied=[];
    JsonObject? current;
    Func<JsonObject,Func<RevisionTarget,RevisionValue?>,JsonObject>? presentation;
    public void AttachPresentation(Func<JsonObject,Func<RevisionTarget,RevisionValue?>,JsonObject> project)=>presentation=project;
    public void InheritPresentation(BlueprintRelocation priorEditor)=>presentation=priorEditor.presentation;
    public JsonObject? CurrentPresentation()=>current;
    sealed record Command(string Op,string Source,string From,string To,long Version,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Scope=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Input=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string[]? Inputs=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string[]? Outputs=null);
    sealed record Prepared(Guid Id,JsonObject Graph,bool Undo,BlueprintInsertion.SourceRecord[] Records,Library Next);
    Prepared? prepared;
    public RevisionTarget Target=>new(observed.ScopeId,Field);
    public bool Active=>current is not null;
    public IEnumerable<BlueprintInsertion.SourceRecord> Copies=>copied.Values;
    public BlueprintRelocation(ObservedBlueprint observed,string directory,
        Func<Func<RevisionTarget,RevisionValue?>,JsonObject> baseGraph,
        Func<Func<RevisionTarget,RevisionValue?>,Dictionary<string,byte[]>> baseRecords,
        Func<JsonObject,JsonObject> definitions)
    {this.observed=observed;this.directory=directory;this.baseGraph=baseGraph;this.baseRecords=baseRecords;this.definitions=definitions;}
    JsonObject Graph(Func<RevisionTarget,RevisionValue?> get)=>current??baseGraph(get);
    public JsonObject View(Func<RevisionTarget,RevisionValue?> get)=>Graph(get).DeepClone().AsObject();
    public bool IsCopy(RevisionTarget target)=>copied.ContainsKey(target);
    public bool CopyVisible(RevisionTarget target)=>copied.TryGetValue(target,out var record)&&current is not null&&BlueprintTree.Nodes(current).Any(row=>row.Key==record.Key);
    public bool Valid(RevisionTarget target,JsonElement value)=>target==Target?Read(value) is not null:
        (copied.ContainsKey(target)||CopyCandidate(target))&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public bool CopyCandidate(RevisionTarget target)=>target.ObjectId==observed.ScopeId&&
        target.FieldId.StartsWith("node:",StringComparison.Ordinal)&&System.Text.RegularExpressions.Regex.IsMatch(target.FieldId[5..].Split('/').Last(),@"\Ar_[a-f0-9]{16}\z");
    static Command? Read(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:>0 and <=4096} text)return null;
        try
        {
            using var document=JsonDocument.Parse(text);var element=document.RootElement;
            if(element.ValueKind!=JsonValueKind.Object)return null;
            var names=element.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).ToArray();
            bool cross=names.SequenceEqual(new[]{"from","op","scope","source","to","version"});
            bool pin=names.SequenceEqual(new[]{"from","input","op","source","to","version"});
            bool replace=names.SequenceEqual(new[]{"from","inputs","op","outputs","source","to","version"});
            if(!replace&&!pin&&!cross&&!names.SequenceEqual(new[]{"from","op","source","to","version"}))return null;
            if(replace){
                if(element.GetProperty("op").GetString()!="replace")return null;
                foreach(string name in new[]{"inputs","outputs"}){
                    var pins=element.GetProperty(name);
                    if(pins.ValueKind!=JsonValueKind.Array||pins.GetArrayLength()>16||pins.EnumerateArray().Any(p=>p.ValueKind!=JsonValueKind.String))return null;
                }
            }
            var command=new Command(element.GetProperty("op").GetString()!,element.GetProperty("source").GetString()!,element.GetProperty("from").GetString()!,
                element.GetProperty("to").GetString()!,element.GetProperty("version").GetInt64(),cross?element.GetProperty("scope").GetString():null,pin?element.GetProperty("input").GetString():null,
                replace?element.GetProperty("inputs").Deserialize<string[]>():null,replace?element.GetProperty("outputs").Deserialize<string[]>():null);
            return (replace||command.Op is "move" or "copy" or "undo" or "extract" or "invoke")&&(!pin||command.Op=="invoke"&&command.Input!=null)&&command.Version>=0&&command.Source is not null&&command.From is not null&&command.To is not null&&(!cross||command.Scope is not null&&command.Op=="copy")?command:null;
        }
        catch(Exception error) when(error is JsonException or InvalidOperationException or FormatException){return null;}
    }
    static string Text(Command command)=>JsonSerializer.Serialize(command,new JsonSerializerOptions(JsonSerializerDefaults.Web));
    static string Scope(string key)=>key.Contains('/')?key[..key.LastIndexOf('/')]:string.Empty;
    static string Local(string key)=>key[(key.LastIndexOf('/')+1)..];
    static string Qualified(string parent,string id)=>parent.Length==0?id:parent+"/"+id;
    static JsonObject? Edge(JsonObject graph,string from,string to)=>graph["edges"]!.AsArray().OfType<JsonObject>().SingleOrDefault(e=>e["from"]?.ToString()==from&&e["to"]?.ToString()==to&&e["port"]?.ToString()=="next");
    static bool Eligible(JsonObject node)=>node["kind"]?.ToString() is "code" or "graph"&&node["control"]?.ToString()=="next"&&
        new[]{"branchOwner","executionEnum","implementationContext","contextBoundary","retainedCode","sourceIdentity","postCall","executionSource"}.All(field=>node[field] is null)&&
        node["async"]?.GetValue<bool>()!=true&&node["forwardCallerStorage"]?.GetValue<bool>()!=true;
    static bool Copyable(JsonObject node)
    {
        if(!Eligible(node))return false;
        if(node["kind"]?.ToString()=="code")return true;
        var graph=node["graph"]!.AsObject();
        return graph["locals"] is null&&graph["executionExitMode"] is null&&graph["copySource"] is null&&graph["edges"]!.AsArray().All(e=>e?["port"]?.ToString()=="next")&&
            graph["nodes"]!.AsArray().OfType<JsonObject>().All(Copyable);
    }
    static (JsonObject Incoming,JsonObject Outgoing)? Incident(JsonObject graph,string id)
    {
        if(graph["entry"]?.ToString()==id)return null;
        var incoming=graph["edges"]!.AsArray().OfType<JsonObject>().Where(e=>e["to"]?.ToString()==id).ToArray();
        var outgoing=graph["edges"]!.AsArray().OfType<JsonObject>().Where(e=>e["from"]?.ToString()==id).ToArray();
        return incoming is [var a]&&outgoing is [var b]&&a["port"]?.ToString()=="next"&&b["port"]?.ToString()=="next"?(a,b):null;
    }
    // A cross-private copy creates new identities, not a relocation of an
    // existing qualified source target. Only an independent void wrapper
    // may cross the native boundary; private descendants keep their own
    // typed graph bindings. Never infer input/return remapping.
    static bool CrossCopyable(JsonObject node)=>Copyable(node)&&node["signature"]?["return"]?.ToString()=="void"&&
        node["signature"]?["args"] is JsonArray{Count:0}&&node["arguments"] is null or JsonObject{Count:0};
    static bool DestinationScope(JsonObject root,string scope)=>scope.Length==0||BlueprintTree.Nodes(root).Any(row=>row.Key==scope&&
        row.Node["kind"]?.ToString()=="graph"&&Copyable(row.Node));
    public string[] Choices(Func<RevisionTarget,RevisionValue?> get)
    {
        var graph=Graph(get);long version=get(Target)?.Version??0;
        return LegacyChoices(get,graph,version)
            .Concat(SequenceChoices(graph,version,get).Select(Text))
            .Concat(Replacements(graph).Select(p=>Text(DefaultReplacement(p,version))).Where(c=>c.Length<=4096)).Distinct(StringComparer.Ordinal).ToArray();
    }
    string[] LegacyChoices(Func<RevisionTarget,RevisionValue?> get,JsonObject graph,long version)
    {
        var values=new List<string>{get(Target)?.Value.GetString()??"$unconnected"};
        if(prior.Count>0)values.Add(Text(new("undo","","","",version)));
        if(SequencesOnly||HasRegions)return values.Distinct(StringComparer.Ordinal).ToArray();
        if(prior.Count>=8||BlueprintTree.Nodes(graph).Count()>48)return values.ToArray();
        foreach(var entry in BlueprintTree.Nodes(graph).Where(row=>Eligible(row.Node)))
        {
            string scope=Scope(entry.Key),id=Local(entry.Key);var local=BlueprintTree.Select(graph,scope);
            var incident=Incident(local,id);
            foreach(var edge in local["edges"]!.AsArray().OfType<JsonObject>().Where(e=>e["port"]?.ToString()=="next"))
            {
                string from=edge["from"]!.GetValue<string>(),to=edge["to"]!.GetValue<string>();
                if(from==id||to==id)continue;
                if(incident is not null)values.Add(Text(new("move",entry.Key,from,to,version)));
                if(Copyable(entry.Node))values.Add(Text(new("copy",entry.Key,from,to,version)));
                if(values.Count>=256)return values.ToArray();
            }
        }
        // Keep the existing same-scope commands and seeds unchanged for
        // old journal replay. Cross-scope copies use an explicit new scope.
        var scopes=BlueprintTree.Nodes(graph).Where(row=>row.Node["kind"]?.ToString()=="graph"&&Copyable(row.Node))
            .Select(row=>row.Key).Prepend("").ToArray();
        foreach(var entry in BlueprintTree.Nodes(graph).Where(row=>CrossCopyable(row.Node)))
            foreach(string destination in scopes.Where(path=>path!=Scope(entry.Key)&&path!=entry.Key&&!path.StartsWith(entry.Key+"/",StringComparison.Ordinal)))
            {
                var local=BlueprintTree.Select(graph,destination);
                foreach(var edge in local["edges"]!.AsArray().OfType<JsonObject>().Where(e=>e["port"]?.ToString()=="next"))
                {
                    values.Add(Text(new("copy",entry.Key,edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>(),version,destination)));
                    if(values.Count>=256)return values.Distinct(StringComparer.Ordinal).ToArray();
                }
            }
        return values.Distinct(StringComparer.Ordinal).ToArray();
    }
    Dictionary<string,byte[]> Records(Func<RevisionTarget,RevisionValue?> get)
    {
        var result=baseRecords(get);
        foreach(var record in copied.Values.Concat(Linked))result.Add(record.Key,record.Record(get(record.Target)!.Value.GetString()!));
        return result;
    }
    static string NewId(string seed)=>"r_"+JsonData.HashBytes(Encoding.UTF8.GetBytes(seed)).ToLowerInvariant()[..16];
    // Remap every child local ID as well as every qualified identity. The
    // private signature and external wrapper argument bindings remain exact.
    static void RemapBindings(JsonNode? node,IReadOnlyDictionary<string,string> map)
    {
        if(node is JsonObject obj)
        {
            if(obj["node"] is JsonValue reference&&reference.TryGetValue<string>(out var id)&&obj.All(pair=>pair.Key is "node" or "output")&&map.TryGetValue(id,out var replacement))
            {obj["node"]=replacement;return;}
            foreach(var pair in obj.ToArray())if(pair.Key is not ("graph" or "constant"))RemapBindings(pair.Value,map);
        }
        else if(node is JsonArray array)foreach(var item in array)RemapBindings(item,map);
    }
    (JsonObject Node,Dictionary<string,(string Prior,string Local,string Path)> Records) Copy(JsonObject original,string source,string scope,string seed)
    {
        var result=original.DeepClone().AsObject();var records=new Dictionary<string,(string,string,string)>(StringComparer.Ordinal);
        void Walk(JsonObject node,string priorKey,string newKey,string newLocal)
        {
            node["id"]=newLocal;
            if(node["kind"]?.ToString()=="code")
            {
                string file=NewId(seed+"/"+newKey)+".node.json";node["implementation"]=file;
                records.Add(newKey,(priorKey,newLocal,directory.Length==0?file:directory+"/"+file));return;
            }
            var graph=node["graph"]!.AsObject();
            var children=graph["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
            var map=children.ToDictionary(child=>child["id"]!.GetValue<string>(),child=>NewId(seed+"/"+newKey+"/"+child["id"]!.GetValue<string>()),StringComparer.Ordinal);
            string M(string id)=>map.GetValueOrDefault(id,id);
            graph["entry"]=M(graph["entry"]!.GetValue<string>());
            foreach(var edge in graph["edges"]!.AsArray().OfType<JsonObject>())
            {edge["from"]=M(edge["from"]!.GetValue<string>());edge["to"]=M(edge["to"]!.GetValue<string>());}
            RemapBindings(graph["exits"],map);
            foreach(var child in children)
            {
                string old=child["id"]!.GetValue<string>(),next=map[old];
                RemapBindings(child["arguments"],map);Walk(child,Qualified(priorKey,old),Qualified(newKey,next),next);
            }
        }
        string top=NewId(seed);Walk(result,source,Qualified(scope,top),top);return(result,records);
    }
    (JsonObject Graph,BlueprintInsertion.SourceRecord[] Records,RevisionChange[] Changes,Library Next)? Prepare(JsonElement value,Func<RevisionTarget,RevisionValue?> get,Func<string,bool> reserved)
    {
        if(Read(value) is not { } cmd||cmd.Version!=(get(Target)?.Version??0))return null;
        try
        {
            var root=Graph(get).DeepClone().AsObject();var sources=Records(get);
            // Native clone/remap sees the exact committed icons, never a
            // browser draft. Existing stable IDs and output hashes stay
            // governed by the original relocation planner.
            if(presentation is not null)root=presentation(root,get);
            var records=new List<BlueprintInsertion.SourceRecord>();var changes=new List<RevisionChange>();
            var nextLibrary=library;
            if(cmd.Op=="undo")
            {
                if(prior.Count==0||cmd.Source!=""||cmd.From!=""||cmd.To!="")return null;
                root=prior[^1].DeepClone().AsObject();nextLibrary=history.Peek();
            }
            else if(Sequence(cmd)){
                if(!ApplySequence(cmd,root,sources,get,reserved,out nextLibrary))return null;
            }
            else
            {
                if(SequencesOnly||HasRegions||prior.Count>=8||BlueprintTree.Nodes(root).Count()>48)return null;
                string scope=Scope(cmd.Source),id=Local(cmd.Source);var graph=BlueprintTree.Select(root,scope);
                string destinationScope=cmd.Scope??scope;bool cross=destinationScope!=scope;
                if(cmd.Scope is not null&&(!cross||cmd.Op!="copy"||destinationScope==cmd.Source||destinationScope.StartsWith(cmd.Source+"/",StringComparison.Ordinal)||!DestinationScope(root,destinationScope)))return null;
                var sourceNodes=graph["nodes"]!.AsArray();var sourceEdges=graph["edges"]!.AsArray();
                var source=sourceNodes.OfType<JsonObject>().SingleOrDefault(n=>n["id"]?.ToString()==id);
                var destinationGraph=BlueprintTree.Select(root,destinationScope);
                var nodes=destinationGraph["nodes"]!.AsArray();var edges=destinationGraph["edges"]!.AsArray();
                if(source is null||!Eligible(source)||cross&&!CrossCopyable(source)||!cross&&(cmd.From==id||cmd.To==id)||Edge(destinationGraph,cmd.From,cmd.To) is null)return null;
                JsonObject node;
                Dictionary<string,(string Prior,string Local,string Path)> newRecords=new(StringComparer.Ordinal);
                if(cmd.Op=="move")
                {
                    if(Incident(graph,id) is not { } incident)return null;
                    node=source.DeepClone().AsObject();incident.Incoming["to"]=incident.Outgoing["to"]!.DeepClone();
                    sourceEdges.Remove(incident.Outgoing);sourceNodes.Remove(source);
                }
                else
                {
                    if(!Copyable(source))return null;
                    (node,newRecords)=Copy(source,cmd.Source,destinationScope,observed.ScopeId+"/"+cmd.Source+"/"+cmd.Version+"/"+cmd.From+"/"+cmd.To+(cross?"/scope/"+destinationScope:""));
                    if(newRecords.Count==0||newRecords.Values.Any(record=>reserved(record.Path))||
                        newRecords.Values.Select(record=>record.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=newRecords.Count)return null;
                }
                var destination=Edge(destinationGraph,cmd.From,cmd.To);if(destination is null)return null;
                string next=node["id"]!.GetValue<string>();
                if(nodes.Any(n=>n?["id"]?.ToString()==next))return null;
                destination["to"]=next;edges.Insert(edges.IndexOf(destination)+1,new JsonObject{["from"]=next,["to"]=cmd.To,["port"]="next"});
                nodes.Insert(nodes.IndexOf(nodes.Single(n=>n?["id"]?.ToString()==cmd.From))+1,node);
                if(BlueprintTree.Nodes(root).Count()>64)return null;
                if(newRecords.Count>0)
                {
                    var defs=definitions(root);
                    if(defs["state"]?.ToString()!="node-definitions")return null;
                    var byId=defs["nodes"]!.AsArray().Concat(defs["nestedNodes"]?.AsArray()??new JsonArray())
                        .ToDictionary(n=>n!["id"]!.GetValue<string>(),StringComparer.Ordinal);
                    foreach(var (key,record) in newRecords.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
                    {
                        if(!sources.TryGetValue(record.Prior,out var bytes)||!byId.TryGetValue(key,out var definition))return null;
                        // Do not reduce helpers or other implementation metadata to
                        // source-only records. Copy is supported only when the
                        // existing native record is representable losslessly
                        // as body text with regenerated identity/hash.
                        var originalRecord=ObservedBlueprint.ParseObject(bytes);
                        if(originalRecord.Any(pair=>pair.Key is not ("schema" or "node" or "definitionHash" or "source" or "helpers"))||
                            originalRecord["helpers"] is { } helper&&helper.GetValue<string>()!="")return null;
                        string text=DirectNodeSave.SourceLiteral(bytes).Text;
                        var target=new RevisionTarget(observed.ScopeId,"node:"+key);
                        if(get(target) is not null||copied.ContainsKey(target))return null;
                        var added=new BlueprintInsertion.SourceRecord(target,record.Local,key,record.Path,definition!["definitionHash"]!.ToString());
                        sources.Add(key,added.Record(text));records.Add(added);changes.Add(new(target,0,JsonSerializer.SerializeToElement(text)));
                    }
                }
            }
            if(presentation is not null&&Encoding.UTF8.GetByteCount(root.ToJsonString())>1048576)return null;
            _=(observed with{Sources=sources}).Lower(root);
            return (root,records.ToArray(),changes.Prepend(new RevisionChange(Target,cmd.Version,value)).ToArray(),nextLibrary);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError or JsonException or KeyNotFoundException){return null;}
    }
    public RevisionChange[]? Plan(JsonElement value,Func<RevisionTarget,RevisionValue?> get,Func<string,bool> reserved)=>Prepare(value,get,reserved)?.Changes;
    public bool ValidateCommit(RevisionCommit commit,Func<RevisionTarget,RevisionValue?> get,Func<string,bool> reserved)
    {
        prepared=null;
        if(commit.Changes[0].Target!=Target||Prepare(commit.Changes[0].Value,get,reserved) is not { } plan||
            plan.Changes.Length!=commit.Changes.Length||!plan.Changes.Zip(commit.Changes).All(pair=>pair.First.Target==pair.Second.Target&&pair.First.BaseVersion==pair.Second.BaseVersion&&JsonElement.DeepEquals(pair.First.Value,pair.Second.Value)))return false;
        bool undo=Read(commit.Changes[0].Value)!.Op=="undo";
        // Keep the exact prior graph in the prepared receipt, not a
        // reference to mutable journal state.
        if(!undo&&current is null)preparedBase=baseGraph(get).DeepClone().AsObject();
        prepared=new(commit.Id,plan.Graph,undo,plan.Records,plan.Next);return true;
    }
    JsonObject? preparedBase;
    public string[] ObserveApplied(RevisionCommit commit)
    {
        if(prepared is not { } accepted||accepted.Id!=commit.Id)return [];
        foreach(var record in accepted.Records)copied.Add(record.Target,record);
        if(accepted.Undo){prior.RemoveAt(prior.Count-1);current=prior.Count==0?null:accepted.Graph;}
        else {prior.Add((current??preparedBase??throw new InvalidDataException("Relocation base missing")).DeepClone().AsObject());current=accepted.Graph;}
        var added=accepted.Next.Links.Skip(library.Links.Length).Select(r=>r.Path).ToArray();
        if(accepted.Undo)history.Pop();else history.Push(library);
        library=accepted.Next;
        prepared=null;preparedBase=null;return accepted.Records.Select(record=>record.Path).Concat(added).ToArray();
    }
}
