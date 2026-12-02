using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Admitted root serial edges are indexed by their semantic endpoints.
// Split edges become new targets only after a confirmed marker/source
// receipt. Native graph validation is local to the affected graph.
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
    readonly List<Slot> ordered;
    readonly ObservedBlueprint observed;
    JsonObject expanded;
    readonly HashSet<(string From,string To)> edges=new();
    readonly List<Slot> active=new();
    readonly string graphDir;
    int nodeCount;
    (Guid Commit,Slot Slot,JsonObject Graph,Slot[] Next)? prepared;
    readonly Dictionary<RevisionTarget,Slot> slots;
    readonly Dictionary<RevisionTarget,Cell> cells;
    readonly Dictionary<RevisionTarget,Cell> cellsBySource;
    readonly Dictionary<string,List<Slot>> incident=new(StringComparer.Ordinal);
    BlueprintInsertion(OverlayCompound? compound,IEnumerable<Slot> slots,IEnumerable<Cell> existing,ObservedBlueprint? serial=null,string graphDir="")
    {
        this.compound=compound;this.serial=serial;
        serialGroup=serial is null?null:new(serial.Implementation,SerialGroupField);
        observed=serial??compound!.Imported!;
        this.graphDir=graphDir;expanded=serial is null?compound!.View(true):ObservedBlueprint.ParseObject(serial.GraphBytes);
        nodeCount=BlueprintTree.Nodes(expanded).Count();
        foreach(var edge in expanded["edges"]!.AsArray().OfType<JsonObject>())
            edges.Add((edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>()));
        ordered=slots.ToList();
        this.slots=ordered.ToDictionary(slot=>slot.Target);
        cells=this.slots.Values.Select(slot=>new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Name),slot.Source,slot.Name,slot))
            .Concat(existing).ToDictionary(cell=>cell.Presence);
        cellsBySource=cells.Values.ToDictionary(cell=>cell.Source);
        foreach(var slot in ordered)IndexEdge(slot);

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
        int originalCount=BlueprintTree.Nodes(original).Count();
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
        }
        // Near the native graph size limit, admitting every alternative
        // edge is still valid even when they cannot all be used at once.
        // The actual committed node count, not reservation count, is the
        // admission bound. Prove those alternatives independently.
        if(originalCount+candidates.Count>256)
        {
            var existing=ExistingCells(compound,original,removed).ToArray();
            try
            {
                foreach(bool present in new[]{true,false})
                {
                    var view=compound.View(present);
                    foreach(var cell in existing)RemoveOrdinary(view,cell);
                    _=observed.Lower(view);
                }
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
            {existing=[];}
            var result=new BlueprintInsertion(compound,[],existing,graphDir:graphDir);
            foreach(var slot in candidates)
                if(result.ProveSlot(original,slot,[],_=>false) is { } admitted)result.AddSlot(admitted);
            return result.ordered.Count==0&&existing.Length==0?null:result;
        }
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
            return admitted.Length==0&&existing.Length==0?null:new(compound,admitted,existing,graphDir:graphDir);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        { return null; }
    }
    public static BlueprintInsertion? AdmitCreated(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved)
    {
        string dir=DeclarationInventory.DirectoryPart(graphPath).Replace('\\','/');
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var candidate=MakeSlot(observed.Implementation,dir,CreatedBlueprint.Node,"exit:return");
        if(reserved(candidate.Path))return null;
        var result=new BlueprintInsertion(null,[],[],observed,dir);
        var admitted=result.ProveSlot(graph,candidate,[],reserved);
        if(admitted is null)return null;
        result.AddSlot(admitted);
        return result;
    }
    static Slot MakeSlot(string id,string dir,string from,string to)
    {
        string name="overlay_"+JsonData.Digest(new{ObjectId=id,from,to})[..20].ToLowerInvariant();
        string file="overlay-cell-"+name+".node.json",path=dir.Length==0?file:dir+"/"+file;
        return new(new(id,"insert:"+from+":"+to),new(id,"node:"+name),from,to,name,path,"");
    }
    void AddSlot(Slot slot)
    {
        ordered.Add(slot);slots.Add(slot.Target,slot);
        var cell=new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Name),slot.Source,slot.Name,slot);
        cells.Add(cell.Presence,cell);cellsBySource.Add(cell.Source,cell);
        IndexEdge(slot);
    }
    void IndexEdge(Slot slot)
    {
        foreach(string endpoint in new[]{slot.From,slot.To})
        {
            if(!incident.TryGetValue(endpoint,out var list))incident.Add(endpoint,list=[]);
            list.Add(slot);
        }
    }
    // Only generated parameterless void cells on a proven invariant root
    // edge. Check native definitions and retained hashes in the full graph
    // and in the compound-removed graph before publishing any new target.
    Slot? ProveSlot(JsonObject original,Slot slot,IEnumerable<Slot> additional,Func<string,bool> reserved)
    {
        if(reserved(slot.Path)||slots.ContainsKey(slot.Target)||cellsBySource.ContainsKey(slot.Source)||
           BlueprintTree.Nodes(original).Any(node=>node.Key.Equals(slot.Name,StringComparison.OrdinalIgnoreCase))||
           BlueprintTree.Nodes(original).Count()>=256)return null;
        try
        {
            var candidate=original.DeepClone().AsObject();Insert(candidate,slot);
            var implementation=new Parser(observed.ImplementationSource,"<edge-admission>").ParseElement();
            var definitions=FeatureBlueprint.Execute(new JsonObject
            {
                ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=candidate.DeepClone(),
                ["featureContracts"]=new JsonObject(),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
                ["bodyTarget"]="common"
            });
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            string hash=definitions["nodes"]!.AsArray().Single(node=>node?["id"]?.ToString()==slot.Name)!["definitionHash"]!.GetValue<string>();
            var admitted=slot with {Hash=hash};
            VerifyGraph(candidate,active.Concat(additional).Append(admitted));
            return admitted;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        {return null;}
    }
    ObservedBlueprint Verifier(IEnumerable<Slot> inserted)
    {
        var records=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
        foreach(var slot in inserted)records.Add(slot.Name,slot.Record("return;"));
        return observed with {Sources=records};
    }
    void VerifyGraph(JsonObject graph,IEnumerable<Slot> inserted)
    {
        var verifier=Verifier(inserted);
        _=verifier.Lower(graph);
        if(compound is not null)_=verifier.Lower(BlueprintCellRemoval.Remove(graph,compound.TargetCell));
    }
    bool CompoundPresent(Func<RevisionTarget,RevisionValue?> get)=>
        compound is null||get(new(compound.ObjectId,compound.TargetCell))?.Value.GetBoolean()!=false;
    bool VerifyPresenceChange(RevisionChange change,Func<RevisionTarget,RevisionValue?> get)
    {
        RevisionValue? Changed(RevisionTarget target)=>target==change.Target?new(change.BaseVersion+1,change.Value):get(target);
        try{_=Verifier(active).Lower(ProjectView(expanded,CompoundPresent(Changed),Changed));return true;}
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return false;}
    }
    public RevisionTarget? SerialGroup=>serialGroup;
    bool GroupPresent(Func<RevisionTarget,RevisionValue?> get)=>serialGroup is null||get(serialGroup)?.Value.GetBoolean()!=false;
    bool HasPresentCell(Func<RevisionTarget,RevisionValue?> get)=>active.Any(slot=>Present(cellsBySource[slot.Source],get));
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
    public IEnumerable<Slot> VisibleSlots(string objectId,RevisionJournal journal)=>Slots(objectId);
    public IEnumerable<Slot> Active(RevisionJournal journal)=>active;
    public Slot? Find(RevisionTarget target)=>slots.GetValueOrDefault(target);
    public Cell? FindCell(RevisionTarget target)=>cells.GetValueOrDefault(target);
    public IEnumerable<Cell> VisibleCells(string id,RevisionJournal journal)=>cells.Values.Where(cell=>cell.Presence.ObjectId==id&&Exists(cell,journal.Contains));
    static bool Exists(Cell cell,Func<RevisionTarget,bool> exists)=>cell.Inserted is null||exists(cell.Inserted.Target);
    bool Present(Cell cell,Func<RevisionTarget,RevisionValue?> get)=>get(cell.Presence)?.Value.GetBoolean()??true;
    public RevisionValue Presence(Cell cell,RevisionJournal journal)=>journal.Contains(cell.Presence)?journal.Get(cell.Presence):new(0,JsonSerializer.SerializeToElement(true));
    IEnumerable<Cell> Endpoints(Slot slot)
    {
        if(cellsBySource.TryGetValue(new(slot.Target.ObjectId,"node:"+slot.From),out var from))yield return from;
        if(cellsBySource.TryGetValue(new(slot.Target.ObjectId,"node:"+slot.To),out var to))yield return to;
    }
    IEnumerable<RevisionTarget> Incident(Cell cell,Func<RevisionTarget,bool> contains)=>
        incident.GetValueOrDefault(cell.Name,[]).Where(slot=>cell.Inserted is null||!contains(slot.Target)).Select(slot=>slot.Target);
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(target==serialGroup)
            return ordered.SelectMany(slot=>contains(slot.Target)?
                new[]{slot.Target,slot.Source,cellsBySource[slot.Source].Presence}:new[]{slot.Target}).ToArray();
        var group=serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup};
        if(slots.TryGetValue(target,out var slot))
            return group.Concat(Endpoints(slot).Select(cell=>cell.Presence)).Distinct().ToArray();
        if(cells.TryGetValue(target,out var cell))
            return group.Concat(new[]{cell.Source}).Concat(Incident(cell,contains)).Distinct().ToArray();
        if(cellsBySource.TryGetValue(target,out cell))return [..group,cell.Presence];
        return [];
    }
    bool Available(RevisionTarget target,Func<RevisionTarget,RevisionValue?> get,bool replay=false)
    {
        bool Has(RevisionTarget key)=>get(key) is not null;
        if(target==serialGroup)return HasPresentCell(get);
        if(slots.TryGetValue(target,out var slot))
        {
            if(!GroupPresent(get)||Has(target)||nodeCount>=256||!edges.Contains((slot.From,slot.To)))return false;
            // Old serial-tail receipts could append after a hidden logical
            // predecessor. They remain replayable; new live requests must
            // use an actual visible invariant edge.
            bool legacyTail=replay&&serial is not null&&slot.To=="exit:return";
            return legacyTail||Endpoints(slot).All(cell=>Present(cell,get));
        }
        if(cells.TryGetValue(target,out var cell))
            return GroupPresent(get)&&Exists(cell,Has)&&Has(cell.Source)&&
                (cell.Inserted is not null||Incident(cell,Has).All(key=>!Has(key)));
        if(cellsBySource.TryGetValue(target,out cell))
            return GroupPresent(get)&&Exists(cell,Has)&&Present(cell,get);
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
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<string,bool> reserved)
    {
        prepared=null;
        RevisionValue? Get(RevisionTarget target)=>state.TryGetValue(target,out var value)?value:null;
        if(serialGroup is not null&&commit.Changes.Any(change=>change.Target==serialGroup))
            return commit.Changes is [var grouped]&&grouped.Target==serialGroup&&Available(grouped.Target,Get)&&Valid(grouped.Target,grouped.Value)&&
                grouped.Value.GetBoolean()!=GroupPresent(Get)&&VerifyPresenceChange(grouped,Get);
        var markers=commit.Changes.Where(change=>slots.ContainsKey(change.Target)).ToArray();
        if(markers.Length!=0)
        {
            if(!(markers is [var marker]&&slots.TryGetValue(marker.Target,out var slot)&&Available(marker.Target,Get,replay:true)&&
                commit.Changes.Length==2&&commit.Changes[0]==marker&&marker.BaseVersion==0&&!state.ContainsKey(marker.Target)&&
                commit.Changes[1].Target==slot.Source&&commit.Changes[1].BaseVersion==0&&!state.ContainsKey(slot.Source)&&
                Valid(marker.Target,marker.Value)&&JsonElement.DeepEquals(marker.Value,commit.Changes[1].Value)))return false;
            try
            {
                var candidate=expanded.DeepClone().AsObject();Insert(candidate,slot);
                VerifyGraph(candidate,active.Append(slot));
                _=Verifier(active.Append(slot)).Lower(ProjectView(candidate,CompoundPresent(Get),Get));
                var next=new List<Slot>();
                foreach(var edge in new[]{(slot.From,slot.Name),(slot.Name,slot.To)})
                {
                    var proposed=MakeSlot(slot.Target.ObjectId,graphDir,edge.Item1,edge.Item2);
                    var admitted=ProveSlot(candidate,proposed,[slot],path=>reserved(path)||next.Any(item=>item.Path.Equals(path,StringComparison.OrdinalIgnoreCase)));
                    if(admitted is not null)next.Add(admitted);
                }
                prepared=(commit.Id,slot,candidate,next.ToArray());
                return true;
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
            {return false;}
        }
        var lifecycle=commit.Changes.Where(change=>cells.ContainsKey(change.Target)).ToArray();
        if(lifecycle.Length!=0)
            return lifecycle is [var change]&&commit.Changes.Length==1&&Available(change.Target,Get)&&Valid(change.Target,change.Value)&&
                change.Value.GetBoolean()!=Present(cells[change.Target],Get)&&VerifyPresenceChange(change,Get);
        if(compound is not null&&commit.Changes.FirstOrDefault(change=>change.Target==new RevisionTarget(compound.ObjectId,compound.TargetCell)) is { } group)
            if(!VerifyPresenceChange(group,Get))return false;
        return commit.Changes.All(change=>!cellsBySource.ContainsKey(change.Target)||
            state.ContainsKey(change.Target)&&Available(change.Target,Get)&&Valid(change.Target,change.Value));
    }
    public Slot[] ObserveApplied(RevisionCommit commit)
    {
        if(prepared is not { } accepted||accepted.Commit!=commit.Id)return [];
        prepared=null;expanded=accepted.Graph;active.Add(accepted.Slot);nodeCount++;
        edges.Remove((accepted.Slot.From,accepted.Slot.To));
        edges.Add((accepted.Slot.From,accepted.Slot.Name));edges.Add((accepted.Slot.Name,accepted.Slot.To));
        foreach(var slot in accepted.Next)AddSlot(slot);
        return accepted.Next;
    }
    public JsonObject View(bool present,RevisionJournal journal)=>
        ProjectView(expanded,present,target=>journal.Contains(target)?journal.Get(target):null);
    JsonObject ProjectView(JsonObject source,bool present,Func<RevisionTarget,RevisionValue?> get)
    {
        if(serial is not null&&!GroupPresent(get))return ObservedBlueprint.ParseObject(serial.GraphBytes);
        var graph=source.DeepClone().AsObject();
        if(compound is not null&&!present)graph=BlueprintCellRemoval.Remove(graph,compound.TargetCell);
        foreach(var cell in cells.Values.Where(cell=>cell.Inserted is null&&!Present(cell,get)))
            RemoveOrdinary(graph,cell);
        foreach(var slot in active.Where(slot=>!Present(cellsBySource[slot.Source],get)))
        {
            var edges=graph["edges"]!.AsArray();
            string from=edges.Single(edge=>edge?["to"]?.ToString()==slot.Name)!["from"]!.GetValue<string>();
            string to=edges.Single(edge=>edge?["from"]?.ToString()==slot.Name)!["to"]!.GetValue<string>();
            RemoveOrdinary(graph,new(new(slot.Target.ObjectId,"cell:presence:"+slot.Name),slot.Source,slot.Name,slot,from,to));
        }
        return graph;
    }
}
