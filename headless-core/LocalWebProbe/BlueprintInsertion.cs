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
    public sealed record Slot(RevisionTarget Target,RevisionTarget Source,string From,string To,string Name,string Path,string Hash)
    {
        public string File=>System.IO.Path.GetFileName(Path);
        public byte[] Record(string text)=>JsonSerializer.SerializeToUtf8Bytes(new
            {schema=1,node=Name,definitionHash=Hash,source=text});
    }
    readonly OverlayCompound compound;
    readonly Dictionary<RevisionTarget,Slot> slots;
    readonly Dictionary<RevisionTarget,Slot> sources;
    BlueprintInsertion(OverlayCompound compound,IEnumerable<Slot> slots)
    {
        this.compound=compound;
        this.slots=slots.ToDictionary(slot=>slot.Target);
        sources=this.slots.Values.ToDictionary(slot=>slot.Source);
    }
    public static BlueprintInsertion? Admit(OverlayCompound? compound,ReconstructionInputs? inputs)
    {
        // Only explicit authored + child editing approval of a registered
        // owned serial graph. Other graph and synthetic modes are unchanged.
        if(compound?.Imported is not { } observed||inputs?.Selection is not
            {Authored:true,CompoundChildren:true,GraphPath:not null} selection)return null;
        var original=compound.View(true);var removed=compound.View(false);
        var nodeIds=BlueprintTree.Nodes(original).Select(row=>row.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paths=inputs.Files.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        string graphDir=DeclarationInventory.DirectoryPart(selection.GraphPath).Replace('\\','/');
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
        if(candidates.Count==0||BlueprintTree.Nodes(original).Count()+candidates.Count>256)return null;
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
            return new(compound,admitted);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        { return null; }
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
    public IEnumerable<Slot> Slots(string objectId)=>slots.Values.Where(slot=>slot.Target.ObjectId==objectId);
    public IEnumerable<Slot> Active(RevisionJournal journal)=>slots.Values.Where(slot=>journal.Contains(slot.Target));
    public Slot? Find(RevisionTarget target)=>slots.GetValueOrDefault(target);
    public bool Available(RevisionTarget target,RevisionJournal journal)=>!slots.ContainsKey(target)||!journal.Contains(target);
    public bool Valid(RevisionTarget target,JsonElement value)=>
        (slots.ContainsKey(target)||sources.ContainsKey(target))&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal)=>
        slots.TryGetValue(target,out var slot)&&Valid(target,value)&&!journal.Contains(target)&&!journal.Contains(slot.Source)
            ? [new(target,0,value),new(slot.Source,0,value)]:null;
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        var markers=commit.Changes.Where(change=>slots.ContainsKey(change.Target)).ToArray();
        if(markers.Length!=0)
            return markers is [var marker]&&slots.TryGetValue(marker.Target,out var slot)&&
                commit.Changes.Length==2&&commit.Changes[0]==marker&&marker.BaseVersion==0&&!state.ContainsKey(marker.Target)&&
                commit.Changes[1].Target==slot.Source&&commit.Changes[1].BaseVersion==0&&!state.ContainsKey(slot.Source)&&
                Valid(marker.Target,marker.Value)&&JsonElement.DeepEquals(marker.Value,commit.Changes[1].Value);
        return commit.Changes.All(change=>!sources.TryGetValue(change.Target,out var slot)||
            state.ContainsKey(slot.Target)&&state.ContainsKey(slot.Source)&&Valid(change.Target,change.Value));
    }
    public JsonObject View(bool present,RevisionJournal journal)
    {
        var graph=compound.View(present);
        foreach(var slot in Active(journal))Insert(graph,slot);
        return graph;
    }
}
