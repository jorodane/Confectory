using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A finite set of independently admitted root serial edges. The immutable
// edge identity reserves one slot; a confirmed marker and new code target
// are one journal frame. No project parsing, lowering or source read on Save.
internal sealed class BlueprintInsertion
{
    public const string Type="insert-code";
    public const string PresenceType="cell-presence";
    public sealed record Slot(RevisionTarget Target,RevisionTarget Source,string From,string To,string Name,string Path,string Hash)
    {
        public string File=>System.IO.Path.GetFileName(Path);
        public byte[] Record(string text)=>JsonSerializer.SerializeToUtf8Bytes(new
            {schema=1,node=Name,definitionHash=Hash,source=text});
    }
    public sealed record Cell(RevisionTarget Presence,RevisionTarget Source,string Name,Slot? Inserted,string? From=null,string? To=null);
    public const string SerialGroupField="$serial-group";
    readonly OverlayCompound? compound;
    readonly ObservedBlueprint? serial;
    readonly RevisionTarget? serialGroup;
    readonly Slot[] ordered;
    readonly Dictionary<RevisionTarget,Slot> slots;
    readonly Dictionary<RevisionTarget,Cell> cells;
    readonly Dictionary<RevisionTarget,Cell> cellsBySource;
    readonly Dictionary<RevisionTarget,RevisionTarget[]> links=new();
    BlueprintInsertion(OverlayCompound? compound,IEnumerable<Slot> slots,IEnumerable<Cell> existing,ObservedBlueprint? serial=null)
    {
        this.compound=compound;this.serial=serial;
        serialGroup=serial is null?null:new(serial.Implementation,SerialGroupField);
        ordered=slots.ToArray();
        this.slots=ordered.ToDictionary(slot=>slot.Target);
        cells=this.slots.Values.Select(slot=>new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Name),slot.Source,slot.Name,slot))
            .Concat(existing).ToDictionary(cell=>cell.Presence);
        cellsBySource=cells.Values.ToDictionary(cell=>cell.Source);
        foreach(var cell in cells.Values)
        {
            links[cell.Source]=[cell.Presence];
            var adjacent=this.slots.Values.Where(slot=>Touches(cell,slot)).Select(slot=>slot.Target).OrderBy(target=>target.FieldId,StringComparer.Ordinal).ToArray();
            links[cell.Presence]=[cell.Source,..adjacent];
            foreach(var target in adjacent)links[target]=[cell.Presence,..links.GetValueOrDefault(target,[])];
        }
    }
    public static BlueprintInsertion? Admit(OverlayCompound? compound,ReconstructionInputs? inputs,string? graphPath=null)
    {
        // Only authored + child editing approval of a registered owned
        // serial graph (explicit or derived from the integrated admission).
        if(compound?.Imported is not { } observed||inputs?.Selection is not
            {Authored:true,CompoundChildren:true,GraphPath:not null} selection)return null;
        var original=compound.View(true);var removed=compound.View(false);
        var nodeIds=BlueprintTree.Nodes(original).Select(row=>row.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths=inputs.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string graphDir=DeclarationInventory.DirectoryPart(graphPath??selection.GraphPath).Replace('\\','/');
        var candidates=new List<Slot>();
        foreach(var edge in original["edges"]!.AsArray().OfType<JsonObject>())
        {
            // Both compound states must retain exactly this edge. Insertion
            // cannot touch the group's incident edges or change data bindings.
            if(edge.Count!=3||edge["port"]?.ToString()!="next"||
                edge["from"]?.GetValue<string>() is not { } from||edge["to"]?.GetValue<string>() is not { } to||
                !removed["edges"]!.AsArray().Any(other=>JsonNode.DeepEquals(edge,other))||
                original["edges"]!.AsArray().Count(other=>other?["from"]?.ToString()==from)!=1||
                !original["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==from&&node?["control"]?.ToString()=="next"))continue;
            string field="insert:"+from+":"+to;
            string name="overlay_"+JsonData.Digest(new{compound.ObjectId,from,to})[..20].ToLowerInvariant();
            string file="overlay-cell-"+name+".node.json";
            string path=string.IsNullOrEmpty(graphDir)?file:graphDir+"/"+file;
            if(paths.Any(existing=>existing.StartsWith(path+"/",StringComparison.OrdinalIgnoreCase))||!nodeIds.Add(name)||!paths.Add(path))continue;
            candidates.Add(new(new(compound.ObjectId,field),new(compound.ObjectId,"node:"+name),from,to,name,path,""));
            if(candidates.Count>=Math.Min(16,256-BlueprintTree.Nodes(original).Count()))break;
        }
        if(BlueprintTree.Nodes(original).Count()+candidates.Count>256)return null;
        try
        {
            // The existing native definition/assembly machinery proves the
            // fixed no-argument void cell and retention of prior node hashes.
            // Independent edges commute; each adds only a fresh serial node.
            var full=compound.View(true);
            foreach(var slot in candidates)Insert(full,slot);
            var implementation=new Parser(observed.ImplementationSource,"<insert-admission>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,
                ["graph"]=full.DeepClone(),["featureContracts"]=new JsonObject(),
                ["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]="common"
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var nodes=definitions["nodes"]!.AsArray();
            var admitted=candidates.Select(slot=>slot with {Hash=nodes.Single(node=>node?["id"]?.ToString()==slot.Name)!["definitionHash"]!.GetValue<string>()}).ToArray();
            var records=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
            foreach(var slot in admitted)records.Add(slot.Name,slot.Record("return;"));
            var verifier=observed with {Sources=records};
            _=verifier.Lower(full);
            var without=compound.View(false);
            foreach(var slot in admitted)Insert(without,slot);
            _=verifier.Lower(without);
            // Ordinary existing cells have only invariant, exclusive serial
            // edges. Reserve nonadjacent cells; overlapping insertion slots
            // remain usable but mutually exclude that deletion.
            var existing=ExistingCells(compound,original,removed).ToArray();
            try
            {
                foreach(bool present in new[]{true,false})
                {
                    var candidate=compound.View(present);
                    foreach(var cell in existing)RemoveOrdinary(candidate,cell);
                    foreach(var slot in admitted.Where(slot=>!existing.Any(cell=>Touches(cell,slot))))Insert(candidate,slot);
                    _=verifier.Lower(candidate);
                }
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
            { existing=[]; }
            return admitted.Length==0&&existing.Length==0?null:new(compound,admitted,existing);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        { return null; }
    }
    // The generated function admits a bounded serial tail. All subsets
    // of the independently retained cells are proved by the native lowerer
    // up front. Result/input bindings are never rewritten.
    public static BlueprintInsertion? AdmitCreated(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved)
    {
        const int Limit=4;
        string dir=DeclarationInventory.DirectoryPart(graphPath).Replace('\\','/');
        string from=CreatedBlueprint.Node,to="exit:return";
        var candidates=new List<Slot>();
        for(int index=0;index<Limit;index++)
        {
            string name="overlay_"+JsonData.Digest(new{ObjectId=observed.Implementation,from,to})[..20].ToLowerInvariant();
            string file="overlay-cell-"+name+".node.json",path=dir.Length==0?file:dir+"/"+file;
            if(reserved(path)||candidates.Any(slot=>slot.Path.Equals(path,StringComparison.OrdinalIgnoreCase)))break;
            candidates.Add(new(new(observed.Implementation,"insert:"+from+":"+to),new(observed.Implementation,"node:"+name),from,to,name,path,""));
            from=name;
        }
        if(candidates.Count==0)return null;
        try
        {
            var full=ObservedBlueprint.ParseObject(observed.GraphBytes);
            foreach(var slot in candidates)Insert(full,slot);
            var implementation=new Parser(observed.ImplementationSource,"<serial-admission>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=full.DeepClone(),
                ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
                ["bodyTarget"]="common"
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var nodes=definitions["nodes"]!.AsArray();
            var admitted=candidates.Select(slot=>slot with {Hash=nodes.Single(node=>node?["id"]?.ToString()==slot.Name)!["definitionHash"]!.GetValue<string>()}).ToArray();
            var records=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
            foreach(var slot in admitted)records.Add(slot.Name,slot.Record("return;"));
            var verifier=observed with {Sources=records};
            for(int mask=0;mask<(1<<admitted.Length);mask++)
            {
                var view=ObservedBlueprint.ParseObject(observed.GraphBytes);string tail=CreatedBlueprint.Node;
                for(int index=0;index<admitted.Length;index++)
                    if((mask&(1<<index))!=0){Insert(view,admitted[index] with {From=tail});tail=admitted[index].Name;}
                _=verifier.Lower(view);
            }
            return new(null,admitted,[],observed);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        {return null;}
    }
    public RevisionTarget? SerialGroup=>serialGroup;
    bool GroupPresent(Func<RevisionTarget,RevisionValue?> get)=>serialGroup is null||get(serialGroup)?.Value.GetBoolean()!=false;
    int Index(Slot slot)=>Array.IndexOf(ordered,slot);
    bool Revealed(Slot slot,Func<RevisionTarget,bool> contains)=>Index(slot)==0||contains(ordered[Index(slot)-1].Target);
    bool HasPresentCell(Func<RevisionTarget,RevisionValue?> get)=>ordered.Any(slot=>get(slot.Target) is not null&&Present(cellsBySource[slot.Source],get));
    public RevisionValue GroupValue(RevisionJournal journal)=>serialGroup is not null&&journal.Contains(serialGroup)?journal.Get(serialGroup):new(0,JsonSerializer.SerializeToElement(true));
    static bool Touches(Cell cell,Slot slot)=>cell.Inserted is null&&
        (slot.From==cell.From&&slot.To==cell.Name||slot.From==cell.Name&&slot.To==cell.To);
    static IEnumerable<Cell> ExistingCells(OverlayCompound compound,JsonObject graph,JsonObject removed)
    {
        var nodes=graph["nodes"]!.AsArray();
        var edges=graph["edges"]!.AsArray();
        var occupied=new HashSet<string>(StringComparer.Ordinal);
        var referenced=new HashSet<string>(StringComparer.Ordinal);
        void References(JsonNode? value)
        {
            if(value is JsonObject obj)
            {
                if(obj["node"] is JsonValue link&&link.TryGetValue<string>(out var id))referenced.Add(id);
                foreach(var pair in obj)References(pair.Value);
            }
            else if(value is JsonArray children)foreach(var child in children)References(child);
        }
        foreach(var node in nodes)References(node!["arguments"]);
        References(graph["exits"]);
        foreach(var node in nodes.OfType<JsonObject>())
        {
            string name=node["id"]!.GetValue<string>();
            if(node["kind"]?.ToString()!="code"||node["control"]?.ToString()!="next"||
                node.Any(pair=>pair.Key is not ("id" or "kind" or "control" or "implementation" or "intent" or "signature" or "arguments"))||
                node["signature"] is not JsonObject signature||signature["return"]?.ToString()!="void"||
                signature["args"] is not JsonArray {Count:0}||
                node["arguments"] is not JsonObject {Count:0}||referenced.Contains(name)||graph["entry"]?.ToString()==name)continue;
            var incoming=edges.Where(edge=>edge?["to"]?.ToString()==name).ToArray();
            var outgoing=edges.Where(edge=>edge?["from"]?.ToString()==name).ToArray();
            bool Invariant(JsonNode? edge)=>edge is JsonObject {Count:3}&&edge["port"]?.ToString()=="next"&&
                removed["edges"]!.AsArray().Any(other=>JsonNode.DeepEquals(edge,other));
            if(incoming is not [var before]||outgoing is not [var after]||!Invariant(before)||!Invariant(after))continue;
            string from=before!["from"]!.GetValue<string>(),to=after!["to"]!.GetValue<string>();
            // No adjacent existing deletion candidates, so all admitted
            // removals commute without inventing a new topology model.
            if(occupied.Contains(from)||occupied.Contains(to))continue;
            occupied.Add(name);
            yield return new(new(compound.ObjectId,"cell:presence:"+name),new(compound.ObjectId,"node:"+name),name,null,from,to);
        }
    }
    static void RemoveOrdinary(JsonObject graph,Cell cell)
    {
        var edges=graph["edges"]!.AsArray();var nodes=graph["nodes"]!.AsArray();
        var before=edges.Single(edge=>edge?["from"]?.ToString()==cell.From&&edge?["to"]?.ToString()==cell.Name)!;
        var after=edges.Single(edge=>edge?["from"]?.ToString()==cell.Name&&edge?["to"]?.ToString()==cell.To)!;
        before["to"]=cell.To;edges.Remove(after);
        nodes.Remove(nodes.Single(node=>node?["id"]?.ToString()==cell.Name));
    }
    static void Insert(JsonObject graph,Slot slot)
    {
        var edges=graph["edges"]!.AsArray();var nodes=graph["nodes"]!.AsArray();
        var edge=edges.Single(row=>row?["from"]?.ToString()==slot.From&&row?["to"]?.ToString()==slot.To&&row?["port"]?.ToString()=="next")!;
        var source=nodes.Single(row=>row?["id"]?.ToString()==slot.From)!;
        int at=edges.IndexOf(edge);
        edges.RemoveAt(at);
        edges.Insert(at,new JsonObject{["from"]=slot.From,["to"]=slot.Name,["port"]="next"});
        edges.Insert(at+1,new JsonObject{["from"]=slot.Name,["to"]=slot.To,["port"]="next"});
        nodes.Insert(nodes.IndexOf(source)+1,new JsonObject
        {
            ["id"]=slot.Name,["kind"]="code",["control"]="next",["intent"]="Inserted code cell",
            ["implementation"]=slot.File,["signature"]=new JsonObject{["args"]=new JsonArray(),["return"]="void"},
            ["arguments"]=new JsonObject()
        });
    }
    public long StructuralRevision(RevisionJournal journal)=>slots.Keys.Concat(cells.Keys).Concat(serialGroup is null?[]:new[]{serialGroup})
        .Where(journal.Contains).Sum(target=>journal.Get(target).Version);
    public IEnumerable<Slot> Slots(string objectId)=>ordered.Where(slot=>slot.Target.ObjectId==objectId);
    public IEnumerable<Slot> VisibleSlots(string objectId,RevisionJournal journal)=>Slots(objectId)
        .Where(slot=>serial is null||Revealed(slot,journal.Contains));
    public IEnumerable<Slot> Active(RevisionJournal journal)=>slots.Values.Where(slot=>journal.Contains(slot.Target));
    public Slot? Find(RevisionTarget target)=>slots.GetValueOrDefault(target);
    public Cell? FindCell(RevisionTarget target)=>cells.GetValueOrDefault(target);
    public IEnumerable<Cell> VisibleCells(string id,RevisionJournal journal)=>cells.Values.Where(cell=>cell.Presence.ObjectId==id&&Exists(cell,journal.Contains));
    static bool Exists(Cell cell,Func<RevisionTarget,bool> exists)=>cell.Inserted is null||exists(cell.Inserted.Target);
    bool Present(Cell cell,Func<RevisionTarget,RevisionValue?> get)=>get(cell.Presence)?.Value.GetBoolean()??true;
    public RevisionValue Presence(Cell cell,RevisionJournal journal)=>journal.Contains(cell.Presence)?journal.Get(cell.Presence):new(0,JsonSerializer.SerializeToElement(true));
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(serialGroup is null)return links.GetValueOrDefault(target,[]);
        if(target==serialGroup)
            return ordered.Where(slot=>Revealed(slot,contains)).SelectMany(slot=>contains(slot.Target)?
                new[]{slot.Target,slot.Source,cellsBySource[slot.Source].Presence}:new[]{slot.Target}).ToArray();
        if(slots.TryGetValue(target,out var slot))
            return Index(slot)==0?[serialGroup]:[serialGroup,ordered[Index(slot)-1].Target];
        if(cells.TryGetValue(target,out var cell))return [serialGroup,cell.Source];
        if(cellsBySource.TryGetValue(target,out cell))return [serialGroup,cell.Presence];
        return [];
    }
    bool Available(RevisionTarget target,Func<RevisionTarget,RevisionValue?> get)
    {
        bool Has(RevisionTarget key)=>get(key) is not null;
        if(serialGroup is not null)
        {
            if(target==serialGroup)return HasPresentCell(get);
            if(slots.TryGetValue(target,out var slot))return GroupPresent(get)&&!Has(target)&&Revealed(slot,Has);
            if(cells.TryGetValue(target,out var serialCell))return GroupPresent(get)&&Exists(serialCell,Has)&&Has(serialCell.Source);
            if(cellsBySource.TryGetValue(target,out serialCell))return GroupPresent(get)&&Exists(serialCell,Has)&&Present(serialCell,get);
            return true;
        }
        if(slots.ContainsKey(target))
            return !Has(target)&&Related(target,Has).All(key=>Present(cells[key],get));
        if(cells.TryGetValue(target,out var cell))
            return Exists(cell,Has)&&Has(cell.Source)&&Related(target,Has).Where(slots.ContainsKey).All(key=>!Has(key));
        if(cellsBySource.TryGetValue(target,out cell))
            return Exists(cell,Has)&&Present(cell,get);
        return true;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Available(target,key=>journal.Contains(key)?journal.Get(key):null);
    public bool Valid(RevisionTarget target,JsonElement value)=>
        (target==serialGroup||cells.ContainsKey(target))?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        (slots.ContainsKey(target)||cellsBySource.ContainsKey(target))&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)
    {
        if(!Valid(target,value)||!Available(target,journal))return null;
        if(target==serialGroup)
        {
            var prior=GroupValue(journal);
            return value.GetBoolean()!=prior.Value.GetBoolean()?[new(target,prior.Version,value)]:null;
        }
        if(slots.TryGetValue(target,out var slot))
            return !journal.Contains(slot.Source)?[new(target,0,value),new(slot.Source,0,value)]:null;
        if(cells.TryGetValue(target,out var cell))
        {
            var prior=Presence(cell,journal);
            return value.GetBoolean()!=prior.Value.GetBoolean()?[new(target,prior.Version,value)]:null;
        }
        return null;
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        RevisionValue? Get(RevisionTarget target)=>state.TryGetValue(target,out var value)?value:null;
        if(serialGroup is not null&&commit.Changes.Any(change=>change.Target==serialGroup))
            return commit.Changes is [var grouped]&&grouped.Target==serialGroup&&Available(grouped.Target,Get)&&Valid(grouped.Target,grouped.Value)&&
                grouped.Value.GetBoolean()!=GroupPresent(Get);
        var markers=commit.Changes.Where(change=>slots.ContainsKey(change.Target)).ToArray();
        if(markers.Length!=0)
            return markers is [var marker]&&slots.TryGetValue(marker.Target,out var slot)&&Available(marker.Target,Get)&&
                commit.Changes.Length==2&&commit.Changes[0]==marker&&marker.BaseVersion==0&&!state.ContainsKey(marker.Target)&&
                commit.Changes[1].Target==slot.Source&&commit.Changes[1].BaseVersion==0&&!state.ContainsKey(slot.Source)&&
                Valid(marker.Target,marker.Value)&&JsonElement.DeepEquals(marker.Value,commit.Changes[1].Value);
        var lifecycle=commit.Changes.Where(change=>cells.ContainsKey(change.Target)).ToArray();
        if(lifecycle.Length!=0)
            return lifecycle is [var change]&&commit.Changes.Length==1&&Available(change.Target,Get)&&Valid(change.Target,change.Value)&&
                change.Value.GetBoolean()!=Present(cells[change.Target],Get);
        return commit.Changes.All(change=>!cellsBySource.ContainsKey(change.Target)||
            state.ContainsKey(change.Target)&&Available(change.Target,Get)&&Valid(change.Target,change.Value));
    }
    public JsonObject View(bool present,RevisionJournal journal)
    {
        if(serial is not null)
        {
            var view=ObservedBlueprint.ParseObject(serial.GraphBytes);
            if(!GroupValue(journal).Value.GetBoolean())return view;
            string tail=CreatedBlueprint.Node;
            foreach(var slot in ordered.Where(slot=>journal.Contains(slot.Target)&&Presence(cellsBySource[slot.Source],journal).Value.GetBoolean()))
            {
                Insert(view,slot with {From=tail});tail=slot.Name;
            }
            return view;
        }
        var graph=compound!.View(present);
        foreach(var cell in cells.Values.Where(cell=>cell.Inserted is null&&!Presence(cell,journal).Value.GetBoolean()))
            RemoveOrdinary(graph,cell);
        foreach(var slot in Active(journal))
            if(Presence(cellsBySource[slot.Source],journal).Value.GetBoolean())Insert(graph,slot);
        return graph;
    }
}
