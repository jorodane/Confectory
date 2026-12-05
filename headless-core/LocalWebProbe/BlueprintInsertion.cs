using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Admitted serial edges are indexed by their owning graph path and semantic endpoints.
// Split edges become new targets only after a confirmed marker/source
// receipt. Native graph validation is local to the affected graph.
internal sealed class BlueprintInsertion
{
    public const string Type="insert-code";
    public const string PresenceType="cell-presence";
    public const string BindingType="call-binding";
    public const string LocalForm="$local-new",LocalCreateType="local-create",LocalPresenceType="local-presence";
    const string LocalPrefix="$local-create:",LocalPresencePrefix="$local-presence:";
    (Guid Commit,JsonObject Declaration)? preparedLocal;
    public bool SupportsLocalCreation=>serial is not null&&expanded["profile"]?.ToString() is FeatureBlueprint.LocalsProfile or FeatureBlueprint.RefNodesProfile
        or FeatureBlueprint.ExternalRefsProfile or FeatureBlueprint.AliasLocalsProfile or FeatureBlueprint.NestedProfile;
    RevisionTarget LocalCreation(string id)=>new(observed.Implementation,LocalPrefix+id);
    RevisionTarget LocalPresence(string id)=>new(observed.Implementation,LocalPresencePrefix+id);
    string? LocalName(RevisionTarget target)=>SupportsLocalCreation&&target.ObjectId==observed.Implementation&&target.FieldId.StartsWith(LocalPrefix,StringComparison.Ordinal)&&
        System.Text.RegularExpressions.Regex.IsMatch(target.FieldId[LocalPrefix.Length..],@"\A[A-Za-z_][A-Za-z_0-9.-]{0,63}\z")?target.FieldId[LocalPrefix.Length..]:null;
    public bool IsLocalCreation(RevisionTarget target)=>LocalName(target) is not null;
    Binding? LocalForPresence(RevisionTarget target)=>target.ObjectId==observed.Implementation&&target.FieldId.StartsWith(LocalPresencePrefix,StringComparison.Ordinal)&&
        bindings.GetValueOrDefault(new(target.ObjectId,"$local-binding:"+target.FieldId[LocalPresencePrefix.Length..])) is {LocalId:not null} local?local:null;
    public bool IsLocalPresence(RevisionTarget target)=>SupportsLocalCreation&&LocalForPresence(target) is not null;
    bool LocalPresent(Binding binding,Func<RevisionTarget,RevisionValue?> get)=>binding.LocalId is null||get(LocalPresence(binding.LocalId))?.Value.GetBoolean()!=false;
    public IEnumerable<RevisionTarget> LocalPresenceTargets()=>SupportsLocalCreation?bindings.Values.Where(binding=>binding.LocalId is not null).Select(binding=>LocalPresence(binding.LocalId!)):[];
    public RevisionValue LocalPresenceValue(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,JsonSerializer.SerializeToElement(true));
    JsonObject? LocalDeclaration(RevisionTarget target,JsonElement value)
    {
        if(LocalName(target) is not { } id||expanded["locals"]?.AsArray().Any(row=>row?["id"]?.ToString()==id)==true||
            (expanded["locals"]?.AsArray().Count??0)>=64||!(ExactKeys(value,"name","type","initial")||ExactKeys(value,"name","type","source"))||
            value.GetProperty("name").ValueKind!=JsonValueKind.String||value.GetProperty("name").GetString() is not {Length:>0 and <=256} name||string.IsNullOrWhiteSpace(name)||
            value.GetProperty("type").ValueKind!=JsonValueKind.String||value.GetProperty("type").GetString() is not { } type||!Primitive(type))return null;
        bool alias=value.TryGetProperty("source",out var binding);
        if(!alias)binding=value.GetProperty("initial");
        if(alias)
        {
            if(expanded["profile"]?.ToString() is not(FeatureBlueprint.AliasLocalsProfile or FeatureBlueprint.NestedProfile))return null;
            if(ExactKeys(binding,"input")&&binding.GetProperty("input").ValueKind==JsonValueKind.String)
            {if(!CallerInputs().Any(input=>input.Name==binding.GetProperty("input").GetString()&&input.Type==type))return null;}
            else if(ReadOutputKey(binding) is not { } output||!ComputePriorOutputs(new(target,null,id,type,binding,LocalId:id,Alias:true)).Contains(output,StringComparer.Ordinal))return null;
        }
        else if(!ConstantValid(type,binding))return null;
        return new JsonObject{["id"]=id,["name"]=name,["type"]=type,[alias?"source":"initial"]=JsonNode.Parse(binding.GetRawText())};
    }
    static void AddLocal(JsonObject graph,JsonObject row)
    {
        if(graph["locals"] is not JsonArray rows)graph["locals"]=rows=new JsonArray();
        rows.Add(row.DeepClone());
    }
    void InstallLocal(JsonObject local)
    {
        string id=local["id"]!.GetValue<string>(),type=local["type"]!.GetValue<string>();
        bool alias=local.ContainsKey("source");
        var target=new RevisionTarget(observed.Implementation,"$local-binding:"+id);
        bindings.Add(target,new(target,null,id,type,JsonSerializer.SerializeToElement(local[alias?"source":"initial"]),LocalId:id,Alias:alias));
    }
    bool VerifyLocalCreation(JsonObject declaration,Func<RevisionTarget,RevisionValue?> get)
    {
        try
        {
            var verifier=Verifier(active);var full=ApplyBindings(expanded.DeepClone().AsObject(),get);
            AddLocal(full,declaration);_=verifier.Lower(full);
            var visible=ProjectView(expanded,CompoundPresent(get),get);AddLocal(visible,declaration);
            if(!JsonNode.DeepEquals(full,visible))_=verifier.Lower(visible);
            return true;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return false;}
    }
    bool VerifyLocalPresence(RevisionChange change,Func<RevisionTarget,RevisionValue?> get)
    {
        RevisionValue? Changed(RevisionTarget target)=>target==change.Target?new(change.BaseVersion+1,change.Value):get(target);
        try
        {
            // Validate against all retained cells as well as the visible
            // projection; an archived live reference must not become
            // unrecoverable because a local was removed.
            var verifier=Verifier(active);var full=ApplyBindings(expanded.DeepClone().AsObject(),Changed);
            _=verifier.Lower(full);
            var visible=ProjectView(expanded,CompoundPresent(Changed),Changed);
            if(!JsonNode.DeepEquals(full,visible))_=verifier.Lower(visible);
            return true;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return false;}
    }
    public sealed record SourceRecord(RevisionTarget Target,string Node,string Key,string Path,string Hash)
    {
        public string File=>System.IO.Path.GetFileName(Path);
        public byte[] Record(string text)=>JsonSerializer.SerializeToUtf8Bytes(new
            {schema=1,node=Node,definitionHash=Hash,source=text});
    }
    public sealed record Slot(RevisionTarget Target,RevisionTarget Source,string From,string To,string Name,string Path,string Hash,
        string Parent="",SourceRecord[]? CompoundRecords=null,JsonObject? Call=null,KindValue? KindConstant=null,bool Branch=false,JsonObject? Set=null)
    {
        public string Key=>Parent.Length==0?Name:Parent+"/"+Name;
        public bool IsCompound=>CompoundRecords is not null;
        public bool IsCall=>Call is not null;
        public bool IsSet=>Set is not null;
        public bool IsKindValue=>KindConstant is not null;
        // Match BlueprintTree.Select/Nodes native private graph depth budget.
        public bool AllowsCompound=>Parent.Length==0||Parent.Count(character=>character=='/')<7;
        public string File=>System.IO.Path.GetFileName(Path);
        public SourceRecord[] Records=>IsCall||IsSet?[]:CompoundRecords??[new(Source,Name,Key,Path,Hash)];
        public byte[] Record(string text)=>Records.Single().Record(text);
    }
    public sealed record KindValue(string Id,string Member,string ClrType,string Body);
    public sealed record Cell(RevisionTarget Presence,RevisionTarget Source,string Name,Slot? Inserted,string? From=null,string? To=null);
    public const string SerialGroupField="$serial-group";
    readonly OverlayCompound? compound;
    readonly ObservedBlueprint? serial;
    readonly RevisionTarget? serialGroup;
    readonly List<Slot> ordered;
    readonly ObservedBlueprint observed;
    internal BlueprintRelocation Relocation{get;}
    readonly NominalTypeCatalog? nominal;
    JsonObject expanded;
    readonly HashSet<(string Parent,string From,string To)> edges=new();
    readonly List<Slot> active=new();
    readonly string graphDir;
    int nodeCount;
    (Guid Commit,Slot Slot,JsonObject Graph,Slot[] Next)? prepared;
    readonly Dictionary<RevisionTarget,Slot> slots;
    readonly Dictionary<RevisionTarget,Cell> cells;
    readonly Dictionary<RevisionTarget,Cell> cellsBySource;
    readonly Dictionary<string,List<Slot>> incident=new(StringComparer.Ordinal);
    // Initial compound child IDs are deterministic for the reserved qualified
    // edge. They become writable only after the compound receipt commits.
    readonly Dictionary<RevisionTarget,Slot> initialChildren=new();
    readonly Dictionary<string,Slot> compounds=new(StringComparer.Ordinal);
    public sealed record Binding(RevisionTarget Target,Slot? Owner,string Name,string ValueType,JsonElement Initial,string? Mode=null,string? ValueNode=null,string? LocalId=null,bool Alias=false);
    public sealed record BindingOption(string Key,string Label,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? SourceCell=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? SourcePort=null);
    readonly Dictionary<RevisionTarget,Binding> bindings=new();
    // These are pure topology indices for the current committed expanded
    // graph. Visibility and literal values are always read from the journal.
    readonly Dictionary<RevisionTarget,string[]> priorOutputIndex=new();
    readonly Dictionary<RevisionTarget,RevisionTarget[]> dependentIndex=new();
    BlueprintInsertion(OverlayCompound? compound,IEnumerable<Slot> slots,IEnumerable<Cell> existing,ObservedBlueprint? serial=null,string graphDir="",NominalTypeCatalog? nominal=null)
    {
        this.compound=compound;this.serial=serial;this.nominal=nominal;
        serialGroup=serial is null?null:new(serial.Implementation,SerialGroupField);
        observed=serial??compound!.Imported!;
        this.graphDir=graphDir;expanded=serial is null?compound!.View(true):ObservedBlueprint.ParseObject(serial.GraphBytes);
        Relocation=new(observed,graphDir,get=>ProjectView(expanded,CompoundPresent(get),get),RelocationRecords,NativeDefinitions);
        nodeCount=BlueprintTree.Nodes(expanded).Count();
        foreach(var edge in expanded["edges"]!.AsArray().OfType<JsonObject>())
            edges.Add(("",edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>()));
        ordered=slots.ToList();
        this.slots=ordered.ToDictionary(slot=>slot.Target);
        cells=this.slots.Values.Select(slot=>new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Key),slot.Source,slot.Key,slot))
            .Concat(existing).ToDictionary(cell=>cell.Presence);
        cellsBySource=cells.Values.ToDictionary(cell=>cell.Source);
        foreach(var slot in ordered){IndexEdge(slot);IndexChildren(slot);}
        // The generated root contract has exactly one native return exit.
        // Leave arbitrary imported exit forms and other typed pins unchanged.
        if(expanded["exits"] is JsonObject {Count:1} exits&&
            exits["return"] is JsonObject initial&&
            new Parser(observed.FeatureSource,"<return-contract>").ParseElement().Signature is { } signature&&SupportsType(signature.Return)&&(serial is not null||Nominal(signature.Return))&&
            (initial.ContainsKey("node")||initial.ContainsKey("input")||serial is not null&&initial.ContainsKey("constant")||serial is not null&&initial.ContainsKey("local")))
        {
            var target=new RevisionTarget(observed.Implementation,"$return-binding");
            bindings.Add(target,new(target,null,"return",signature.Return,JsonSerializer.SerializeToElement(initial)));
        }
        if(serial is not null)
        {
            var outputContract=new Parser(observed.FeatureSource,"<output-contract>").ParseElement().Signature!;
            foreach(var output in outputContract.Args.Where(arg=>arg.IsOut))
            {
                var exports=expanded["nodes"]!.AsArray().OfType<JsonObject>().Where(item=>item["kind"]?.ToString()=="export"&&item["output"]?.ToString()==output.Name).ToArray();
                if(exports is not [var node]||!SupportsType(output.Type)||node["arguments"]?["value"] is not JsonObject value)continue;
                string id=node["id"]!.GetValue<string>();
                var target=new RevisionTarget(observed.Implementation,"$output-binding:"+output.Name);
                bindings.Add(target,new(target,null,output.Name,output.Type,JsonSerializer.SerializeToElement(value),ValueNode:id));
            }
            foreach(var local in expanded["locals"]?.AsArray().OfType<JsonObject>()??[])
            {
                string id=local["id"]!.GetValue<string>(),type=local["type"]!.GetValue<string>();
                bool alias=local.ContainsKey("source");
                if(!Primitive(type)||local[alias?"source":"initial"] is not JsonObject value)continue;
                InstallLocal(local);
            }
            foreach(var node in expanded["nodes"]!.AsArray().OfType<JsonObject>().Where(item=>item["kind"]?.ToString()=="set"))
            {
                string id=node["id"]!.GetValue<string>();
                string local=node["local"]!.GetValue<string>();
                if(bindings.GetValueOrDefault(new(observed.Implementation,"$local-binding:"+local)) is not { } owner||
                    node["arguments"]?["value"] is not JsonObject value)continue;
                var target=new RevisionTarget(observed.Implementation,"$set-binding:"+id);
                bindings.Add(target,new(target,null,local,owner.ValueType,JsonSerializer.SerializeToElement(value),ValueNode:id));
            }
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
            var result=new BlueprintInsertion(compound,[],existing,graphDir:graphDir,nominal:inputs.NominalTypes());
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
            return admitted.Length==0&&existing.Length==0?null:new(compound,admitted,existing,graphDir:graphDir,nominal:inputs.NominalTypes());
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        { return null; }
    }
    public static BlueprintInsertion? AdmitCreated(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved,NominalTypeCatalog? nominal=null)
    {
        string dir=DeclarationInventory.DirectoryPart(graphPath).Replace('\\','/');
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        string successor=graph["edges"]!.AsArray().Single(edge=>edge?["from"]?.ToString()==CreatedBlueprint.Node)!["to"]!.GetValue<string>();
        var candidate=MakeSlot(observed.Implementation,dir,CreatedBlueprint.Node,successor);
        if(reserved(candidate.Path))return null;
        var result=new BlueprintInsertion(null,[],[],observed,dir,nominal);
        var admitted=result.ProveSlot(graph,candidate,[],reserved);
        if(admitted is null)return null;
        result.AddSlot(admitted);
        return result;
    }
    public static BlueprintInsertion AdmitPlain(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved,NominalTypeCatalog? nominal=null)
    {
        string dir=DeclarationInventory.DirectoryPart(graphPath).Replace('\\','/');
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var result=new BlueprintInsertion(null,[],[],observed,dir,nominal);
        foreach(var edge in graph["edges"]!.AsArray().OfType<JsonObject>())
        {
            var candidate=MakeSlot(observed.Implementation,dir,edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>());
            if(result.ProveSlot(graph,candidate,[],reserved) is { } admitted)result.AddSlot(admitted);
        }
        return result;
    }
    static string Qualified(string parent,string name)=>parent.Length==0?name:parent+"/"+name;
    static Slot MakeSlot(string id,string dir,string from,string to,string parent="")
    {
        string digest=parent.Length==0?JsonData.Digest(new{ObjectId=id,from,to}):JsonData.Digest(new{ObjectId=id,parent,from,to});
        string name="overlay_"+digest[..20].ToLowerInvariant();
        string file="overlay-cell-"+name+".node.json",path=dir.Length==0?file:dir+"/"+file;
        return new(new(id,"insert:"+Qualified(parent,from)+":"+Qualified(parent,to)),new(id,"node:"+Qualified(parent,name)),from,to,name,path,"",parent);
    }
    SourceRecord[] InitialRecords(Slot slot,bool branch=false)=>(branch?new[]{"condition","yes","no"}:new[]{"first","second"}).Select(name=>
    {
        string file="overlay-cell-"+slot.Name+"-"+name+".node.json",path=graphDir.Length==0?file:graphDir+"/"+file;
        string key=Qualified(slot.Key,name);
        return new SourceRecord(new(slot.Target.ObjectId,"node:"+key),name,key,path,"");
    }).ToArray();
    void IndexChildren(Slot slot)
    {
        if(slot.AllowsCompound)
            foreach(var child in InitialRecords(slot).Concat(InitialRecords(slot,true)))initialChildren.Add(child.Target,slot);
    }
    void AddSlot(Slot slot)
    {
        ordered.Add(slot);slots.Add(slot.Target,slot);
        var cell=new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Key),slot.Source,slot.Key,slot);
        cells.Add(cell.Presence,cell);cellsBySource.Add(cell.Source,cell);
        IndexEdge(slot);IndexChildren(slot);
    }
    void IndexEdge(Slot slot)
    {
        foreach(string endpoint in new[]{Qualified(slot.Parent,slot.From),Qualified(slot.Parent,slot.To)})
        {
            if(!incident.TryGetValue(endpoint,out var list))incident.Add(endpoint,list=[]);
            list.Add(slot);
        }
    }
    static JsonObject GraphAt(JsonObject graph,string parent)=>BlueprintTree.Select(graph,parent);
    static IEnumerable<JsonNode?> Definitions(JsonObject value)=>
        value["nodes"]!.AsArray().Concat(value["nestedNodes"]?.AsArray()??new JsonArray());
    JsonObject NativeDefinitions(JsonObject graph)
    {
        var implementation=new Parser(observed.ImplementationWithCalls(graph),"<edge-admission>").ParseElement();
        return FeatureBlueprint.Execute(new JsonObject
        {
            ["operation"]="featureBlueprintNodes",["featureSource"]=observed.FeatureSource,["graph"]=graph.DeepClone(),
            ["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"]="common"
        });
    }
    Slot? ProveCompound(Slot slot,Func<string,bool> reserved,bool branch=false)
    {
        if(!slot.AllowsCompound||nodeCount>(branch?252:253))return null;
        var children=InitialRecords(slot,branch);
        if(children.Any(record=>reserved(record.Path))||children.Select(record=>record.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=children.Length)return null;
        try
        {
            var candidate=expanded.DeepClone().AsObject();Insert(candidate,slot with {CompoundRecords=children,Branch=branch});
            var definitions=NativeDefinitions(candidate);
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            var result=slot with {Branch=branch,CompoundRecords=children.Select(record=>record with
            {Hash=Definitions(definitions).Single(node=>node?["id"]?.ToString()==record.Key)!["definitionHash"]!.GetValue<string>()}).ToArray()};
            VerifyGraph(candidate,active.Append(result));
            return result;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
    }
    // Only generated parameterless void cells on a proven invariant qualified
    // edge. Check native definitions and retained hashes in the full graph
    // and in the compound-removed graph before publishing any new target.
    Slot? ProveSlot(JsonObject original,Slot slot,IEnumerable<Slot> additional,Func<string,bool> reserved)
    {
        if(reserved(slot.Path)||slots.ContainsKey(slot.Target)||cellsBySource.ContainsKey(slot.Source)||
           BlueprintTree.Nodes(original).Any(node=>node.Key.Equals(slot.Key,StringComparison.OrdinalIgnoreCase))||
           BlueprintTree.Nodes(original).Count()>=256)return null;
        try
        {
            var candidate=original.DeepClone().AsObject();Insert(candidate,slot);
            var definitions=NativeDefinitions(candidate);
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            string hash=Definitions(definitions).Single(node=>node?["id"]?.ToString()==slot.Key)!["definitionHash"]!.GetValue<string>();
            var admitted=slot with {Hash=hash};
            VerifyGraph(candidate,active.Concat(additional).Append(admitted));
            return admitted;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError)
        {return null;}
    }
    Dictionary<string,byte[]> RelocationRecords(Func<RevisionTarget,RevisionValue?> get)
    {
        var result=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
        foreach(var row in observed.Sources)
            if(get(new(observed.Implementation,"node:"+row.Key)) is { } value)
                result[row.Key]=DirectNodeSave.ReplaceSource(row.Value,value.Value.GetString()!);
        foreach(var slot in active)foreach(var record in slot.Records)
            result.Add(record.Key,record.Record(slot.KindConstant?.Body??get(record.Target)!.Value.GetString()!));
        return result;
    }
    public bool RelocationStructural(RevisionTarget target)=>target==serialGroup||slots.ContainsKey(target)||cells.ContainsKey(target)||
        bindings.ContainsKey(target)||IsLocalCreation(target)||IsLocalPresence(target)||
        compound is not null&&target==new RevisionTarget(compound.ObjectId,compound.TargetCell);
    public RevisionTarget[] RelocationDependencies(RevisionJournal journal)=>
        observed.Sources.Keys.Select(key=>new RevisionTarget(observed.Implementation,"node:"+key))
            .Concat(active.SelectMany(slot=>slot.Records).Select(record=>record.Target))
            .Concat(Relocation.Copies.Select(record=>record.Target))
            .Where(journal.Contains)
            .Concat(ordered.Where(slot=>!journal.Contains(slot.Target)).Select(slot=>slot.Target))
            .Concat(VisibleCells(observed.Implementation,journal).Select(cell=>cell.Presence))
            .Concat(bindings.Keys).Concat(LocalPresenceTargets())
            .Concat(serialGroup is null?[]:[serialGroup])
            .Concat(compound is null?[]:[new RevisionTarget(compound.ObjectId,compound.TargetCell)]).Distinct().ToArray();
    public bool RelocationAllowed(RevisionJournal journal)=>RelocationDependencies(journal).Length<=64;
    public RevisionValue RelocationValue(RevisionJournal journal)=>journal.Contains(Relocation.Target)?journal.Get(Relocation.Target):new(0,JsonSerializer.SerializeToElement("$unconnected"));
    public string[] RelocationChoices(RevisionJournal journal)=>RelocationAllowed(journal)?Relocation.Choices(key=>journal.Contains(key)?journal.Get(key):null):[RelocationValue(journal).Value.GetString()!];
    ObservedBlueprint Verifier(IEnumerable<Slot> inserted)
    {
        var records=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
        foreach(var slot in inserted)foreach(var record in slot.Records)records.Add(record.Key,record.Record(slot.KindConstant?.Body??(slot.Branch&&record.Node=="condition"?"return false;":"return;")));
        return observed with {Sources=records};
    }
    void VerifyGraph(JsonObject graph,IEnumerable<Slot> inserted)
    {
        var records=inserted.ToArray();
        var verifier=Verifier(records);
        _=verifier.Lower(graph);
        if(compound is not null)_=verifier.Lower(WithoutOriginalCompound(records));
    }
    JsonObject WithoutOriginalCompound(IEnumerable<Slot> inserted)
    {
        var removed=compound!.View(false);
        foreach(var slot in inserted)Insert(removed,slot);
        return removed;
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
    static bool Touches(Cell cell,Slot slot)=>slot.Parent.Length==0&&cell.Inserted is null&&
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
    static JsonObject CodeNode(string name,string file)=>new()
    {
        ["id"]=name,["kind"]="code",["control"]="next",["intent"]="Inserted code cell",
        ["implementation"]=file,["signature"]=new JsonObject{["args"]=new JsonArray(),["return"]="void"},["arguments"]=new JsonObject()
    };
    static void Insert(JsonObject root,Slot slot)
    {
        var graph=GraphAt(root,slot.Parent);
        var edges=graph["edges"]!.AsArray();var nodes=graph["nodes"]!.AsArray();
        var edge=edges.Single(row=>row?["from"]?.ToString()==slot.From&&row?["to"]?.ToString()==slot.To&&row?["port"]?.ToString()=="next")!;
        var source=nodes.Single(row=>row?["id"]?.ToString()==slot.From)!;
        int at=edges.IndexOf(edge);
        edges.RemoveAt(at);
        edges.Insert(at,new JsonObject{["from"]=slot.From,["to"]=slot.Name,["port"]="next"});
        edges.Insert(at+1,new JsonObject{["from"]=slot.Name,["to"]=slot.To,["port"]="next"});
        JsonObject node=slot.Call?.DeepClone().AsObject()??slot.Set?.DeepClone().AsObject()??CodeNode(slot.Name,slot.File);
        if(slot.KindConstant is { } kind)
        {
            node["intent"]="Kind member "+kind.Id;
            node["signature"]=FeatureBlueprint.SignatureDocument(new([],kind.ClrType));
        }
        if(slot.CompoundRecords is { } children)
        {
            node.Remove("implementation");node["kind"]="graph";node["intent"]=slot.Branch?"Inserted native branch":"Inserted compound cell";
            if(slot.Branch)
            {
                var condition=CodeNode(children[0].Node,children[0].File);
                condition["control"]="branch";condition["signature"]=FeatureBlueprint.SignatureDocument(new([],"bool"));
                node["graph"]=new JsonObject
                {
                    ["schema"]=1,["profile"]=FeatureBlueprint.NestedProfile,["entry"]="condition",
                    ["nodes"]=new JsonArray(condition,CodeNode(children[1].Node,children[1].File),CodeNode(children[2].Node,children[2].File)),
                    ["edges"]=new JsonArray(new JsonObject{["from"]="condition",["to"]="yes",["port"]="true"},
                        new JsonObject{["from"]="condition",["to"]="no",["port"]="false"},
                        new JsonObject{["from"]="yes",["to"]="exit:return",["port"]="next"},
                        new JsonObject{["from"]="no",["to"]="exit:return",["port"]="next"}),
                    ["exits"]=new JsonObject{["return"]=null}
                };
            }
            else node["graph"]=new JsonObject
            {
                ["schema"]=1,["profile"]=FeatureBlueprint.NestedProfile,["entry"]="first",
                ["nodes"]=new JsonArray(children.Select(record=>(JsonNode)CodeNode(record.Node,record.File)).ToArray()),
                ["edges"]=new JsonArray(new JsonObject{["from"]="first",["to"]="second",["port"]="next"},
                    new JsonObject{["from"]="second",["to"]="exit:return",["port"]="next"}),
                ["exits"]=new JsonObject{["return"]=null}
            };
        }
        nodes.Insert(nodes.IndexOf(source)+1,node);
    }
    public long StructuralRevision(RevisionJournal journal)=>new[]{Relocation.Target}.Concat(slots.Keys).Concat(cells.Keys).Concat(bindings.Keys).Concat(LocalPresenceTargets()).Concat(bindings.Values.Where(binding=>binding.LocalId is not null).Select(binding=>LocalCreation(binding.LocalId!))).Concat(serialGroup is null?[]:new[]{serialGroup})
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
        if(cellsBySource.TryGetValue(new(slot.Target.ObjectId,"node:"+Qualified(slot.Parent,slot.From)),out var from))yield return from;
        if(cellsBySource.TryGetValue(new(slot.Target.ObjectId,"node:"+Qualified(slot.Parent,slot.To)),out var to))yield return to;
    }
    IEnumerable<RevisionTarget> Incident(Cell cell,Func<RevisionTarget,bool> contains)=>
        incident.GetValueOrDefault(cell.Name,[]).Where(slot=>cell.Inserted is null||!contains(slot.Target)).Select(slot=>slot.Target);
    RevisionTarget PresenceTarget(Slot slot)=>new(slot.Target.ObjectId,"cell:presence:"+slot.Key);
    // Walk the owned graph path, not local names: sibling compounds may
    // have the same child names. Every ancestor participates in the basis.
    static IEnumerable<string> Ancestors(string path)
    {
        while(path.Length!=0)
        {
            yield return path;
            int split=path.LastIndexOf('/');
            path=split<0?"":path[..split];
        }
    }
    bool ParentPresent(Slot slot,Func<RevisionTarget,RevisionValue?> get)=>
        Ancestors(slot.Parent).All(path=>compounds.TryGetValue(path,out var parent)&&get(PresenceTarget(parent))?.Value.GetBoolean()!=false);
    IEnumerable<RevisionTarget> ParentBasis(Slot slot)=>Ancestors(slot.Parent).Select(path=>
        new RevisionTarget(slot.Target.ObjectId,"cell:presence:"+path));
    static bool Descendant(Slot child,Slot ancestor)=>child.Parent==ancestor.Key||
        child.Parent.StartsWith(ancestor.Key+"/",StringComparison.Ordinal);
    IEnumerable<Binding> OwnBindings(Slot slot)=>bindings.Values.Where(binding=>binding.Owner?.Key==slot.Key);
    public Binding? FindBinding(RevisionTarget target)=>bindings.GetValueOrDefault(target);
    public IEnumerable<Binding> Bindings()=>bindings.Values;
    public RevisionValue BindingValue(Binding binding,RevisionJournal journal)=>journal.Contains(binding.Target)?
        journal.Get(binding.Target):new(0,binding.Initial);

    // Qualified ownership is fixed. Only a strictly earlier node in the
    // same native serial frame can supply a single exact-type return.
    string[] PriorOutputs(Binding binding)
    {
        if(!priorOutputIndex.TryGetValue(binding.Target,out var outputs))
            priorOutputIndex.Add(binding.Target,outputs=ComputePriorOutputs(binding));
        return outputs;
    }
    string[] ComputePriorOutputs(Binding binding)
    {
        if(binding.LocalId is not null&&!binding.Alias)return [];
        string parent=binding.Owner?.Parent??"";
        var graph=GraphAt(expanded,parent);
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(node=>node["id"]!.GetValue<string>(),StringComparer.Ordinal);
        var next=graph["edges"]!.AsArray().OfType<JsonObject>().ToDictionary(edge=>edge["from"]!.GetValue<string>(),edge=>edge["to"]!.GetValue<string>(),StringComparer.Ordinal);
        string current=graph["entry"]!.GetValue<string>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var candidates=new List<string>();
        for(;nodes.TryGetValue(current,out var node)&&seen.Add(current);)
        {
            if(current==(binding.Owner?.Name??binding.ValueNode))return candidates.ToArray();
            candidates.AddRange(NativeOutputs(node).Where(output=>output.Type==binding.ValueType).Select(output=>OutputKey(current,output.Name)));
            if(!next.TryGetValue(current,out var successor))return [];
            current=successor;
        }
        return binding.Owner is null&&current=="exit:return"?candidates.ToArray():[];
    }
    Cell? Producer(Binding binding,string name)=>cellsBySource.GetValueOrDefault(new(binding.Target.ObjectId,
        "node:"+Qualified(binding.Owner?.Parent??"",OutputNode(name))));
    IEnumerable<RevisionTarget> ProducerGuards(Binding binding)=>PriorOutputs(binding)
        .Select(name=>Producer(binding,name)).OfType<Cell>().Select(cell=>cell.Presence);
    IEnumerable<RevisionTarget> PotentialDependents(Cell cell)
    {
        if(!dependentIndex.TryGetValue(cell.Presence,out var targets))
            dependentIndex.Add(cell.Presence,targets=bindings.Values.Where(binding=>
                PriorOutputs(binding).Any(name=>Producer(binding,name)?.Presence==cell.Presence)).Select(binding=>binding.Target).ToArray());
        return targets;
    }
    public sealed record LocalChoice(string Id,string Type,bool Alias);
    public LocalChoice[] LocalChoices(RevisionJournal? journal=null)=>bindings.Values.Where(binding=>binding.LocalId is not null&&(journal is null||LocalPresent(binding,target=>journal.Contains(target)?journal.Get(target):null)))
        .Select(binding=>new LocalChoice(binding.LocalId!,binding.ValueType,binding.Alias)).ToArray();
    bool RootStorage(Binding binding)=>binding.Owner is null||binding.Owner.Parent.Length==0;
    IEnumerable<RevisionTarget> LocalGuards(Binding binding)=>binding.LocalId is null&&RootStorage(binding)?
        bindings.Values.Where(local=>local.LocalId is not null&&local.ValueType==binding.ValueType).SelectMany(local=>new[]{local.Target,LocalPresence(local.LocalId!)}):[];
    IEnumerable<RevisionTarget> LocalUsers(Binding binding)=>binding.LocalId is not null&&binding.Alias?
        bindings.Values.Where(other=>other.LocalId is null&&RootStorage(other)&&other.ValueType==binding.ValueType).Select(other=>other.Target):[];
    public RevisionTarget[] BindingGuards(Binding binding)=>binding.LocalId is { } local&&SupportsLocalCreation?[LocalPresence(local)]:binding.Owner is not { } owner?[]:
        (serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup})
        .Concat(ParentBasis(owner)).Append(PresenceTarget(owner)).ToArray();
    bool ProducerVisible(Binding binding,string name,Func<RevisionTarget,RevisionValue?> get)
    {
        if(Producer(binding,name) is not { } producer)return true; // mandatory original node
        return Present(producer,get)&&(producer.Inserted is null||GroupPresent(get)&&ParentPresent(producer.Inserted,get));
    }
    public BindingOption[] BindingOptions(Binding binding,RevisionJournal journal)
    {
        RevisionValue? Get(RevisionTarget target)=>journal.Contains(target)?journal.Get(target):null;
        if(binding.LocalId is not null&&!binding.Alias)return [new("constant","호출별 초기값")];
        return (Primitive(binding.ValueType)&&binding.Mode!="ref"&&!binding.Alias?new[]{new BindingOption("constant","상수")}:Array.Empty<BindingOption>())
            .Concat(binding.LocalId is null&&RootStorage(binding)?LocalChoices(journal).Where(local=>local.Type==binding.ValueType)
                .Select(local=>new BindingOption("local:"+local.Id,(local.Alias?"별칭 저장소: ":"로컬 저장소: ")+local.Id)):[])
            .Concat(binding.Owner is null||binding.Owner.Parent.Length==0?
                CallerInputs().Where(input=>input.Type==binding.ValueType).Select(input=>new BindingOption("input:"+input.Name,"함수 입력: "+input.Name)):[])
            .Concat(PriorOutputs(binding).Where(name=>ProducerVisible(binding,name,Get))
                .Select(name=>new BindingOption("node:"+name,"셀 출력: "+Qualified(binding.Owner?.Parent??"",name),
                    Qualified(binding.Owner?.Parent??"",OutputNode(name)),name.Contains(':')?name[(name.IndexOf(':')+1)..]:"return"))).ToArray();
    }
    public sealed record SlotOutput(string Name,string Type,string Label);
    // Native graph IDs and parameter identifiers cannot contain ':'.
    // The selector key is UI metadata only; persisted bindings retain the
    // native {node, output} shape and exact named output identity.
    static string OutputKey(string node,string output)=>output=="return"?node:node+":"+output;
    static string OutputNode(string key)=>key.Split(':')[0];
    static IEnumerable<Parameter> NativeOutputs(JsonObject node)
    {
        if(node["signature"] is not JsonObject signature)yield break;
        if(signature["return"]?.ToString() is { } type&&type!="void")yield return new(type,"return");
        foreach(var arg in signature["args"]!.AsArray().OfType<JsonObject>().Where(item=>item["mode"]?.ToString()=="out"))
            yield return new(arg["type"]!.GetValue<string>(),arg["name"]!.GetValue<string>(),"out");
    }
    static string? ReadOutputKey(JsonElement value)
    {
        if(!(ExactKeys(value,"node")||ExactKeys(value,"node","output"))||value.GetProperty("node").ValueKind!=JsonValueKind.String||
            value.GetProperty("node").GetString() is not {Length:>0} node||node.Contains(':'))return null;
        if(!value.TryGetProperty("output",out var output))return node;
        return output.ValueKind==JsonValueKind.String&&output.GetString() is {Length:>0} name&&!name.Contains(':')?OutputKey(node,name):null;
    }
    IEnumerable<SlotOutput> PotentialOutputs(Slot slot)
    {
        var graph=GraphAt(expanded,slot.Parent);
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(node=>node["id"]!.GetValue<string>(),StringComparer.Ordinal);
        var links=graph["edges"]!.AsArray().OfType<JsonObject>().ToDictionary(edge=>edge["from"]!.GetValue<string>(),edge=>edge["to"]!.GetValue<string>(),StringComparer.Ordinal);
        var result=new List<SlotOutput>();var seen=new HashSet<string>(StringComparer.Ordinal);
        string current=graph["entry"]!.GetValue<string>();
        while(nodes.TryGetValue(current,out var node)&&seen.Add(current))
        {
            // Preserve the established insertion dependency boundary for
            // ordinary primitive returns: editing an already-created call
            // can bind these using PriorOutputs, but adding an unrelated
            // primitive call must not retroactively stale another slot's
            // proposal. Named out slots and nominal values are explicit
            // insertion inputs; mandatory original result storage is stable.
            foreach(var output in NativeOutputs(node).Where(output=>SupportsType(output.Type)&&
                (output.IsOut||Nominal(output.Type)||SlotProducer(slot,current) is null)))
                result.Add(new(OutputKey(current,output.Name),output.Type,Qualified(slot.Parent,current)+(output.Name=="return"?"":" · "+output.Name)));
            if(current==slot.From)return result;
            if(!links.TryGetValue(current,out var next))break;
            current=next;
        }
        return [];
    }
    Cell? SlotProducer(Slot slot,string name)=>cellsBySource.GetValueOrDefault(new(slot.Target.ObjectId,"node:"+Qualified(slot.Parent,OutputNode(name))));
    public SlotOutput[] SlotOutputs(Slot slot,RevisionJournal journal)=>PotentialOutputs(slot).Where(output=>
        SlotProducer(slot,output.Name) is not { } producer||Present(producer,key=>journal.Contains(key)?journal.Get(key):null)).ToArray();
    public RevisionTarget[] SlotGuards(Slot slot)=>(serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup})
        .Concat(ParentBasis(slot)).Concat(Endpoints(slot).Select(cell=>cell.Presence)).Distinct().ToArray();
    IEnumerable<RevisionTarget> SlotProducerGuards(Slot slot)=>PotentialOutputs(slot).Select(output=>SlotProducer(slot,output.Name))
        .OfType<Cell>().Select(cell=>cell.Presence);
    IEnumerable<RevisionTarget> PotentialInsertionDependents(Cell cell,Func<RevisionTarget,bool> contains)=>
        cell.Inserted is { } inserted&&(inserted.KindConstant is not null||inserted.Call is { } call&&NativeOutputs(call).Any(output=>output.IsOut&&SupportsType(output.Type)||Nominal(output.Type)))?
        ordered.Where(slot=>!contains(slot.Target)&&slot.Parent==inserted.Parent&&SlotProducerGuards(slot).Contains(cell.Presence))
            .Select(slot=>slot.Target):[];

    bool BindingValid(Binding binding,JsonElement value)
    {
        if(binding.LocalId is not null&&!binding.Alias)return ConstantValid(binding.ValueType,value);
        if(ConstantValid(binding.ValueType,value))return binding.Mode!="ref"&&!binding.Alias;
        if(binding.LocalId is null&&RootStorage(binding)&&LocalValueValid(binding.ValueType,value))return true;
        if(ExactKeys(value,"input")&&value.GetProperty("input").ValueKind==JsonValueKind.String)
            return (binding.Owner is null||binding.Owner.Parent.Length==0)&&CallerInputs().Any(input=>
                input.Name==value.GetProperty("input").GetString()&&input.Type==binding.ValueType);
        return ReadOutputKey(value) is { } output&&PriorOutputs(binding).Contains(output,StringComparer.Ordinal);
    }
    bool LocalValueValid(string type,JsonElement value)=>ExactKeys(value,"local")&&value.GetProperty("local").ValueKind==JsonValueKind.String&&
        LocalChoices().Any(local=>local.Id==value.GetProperty("local").GetString()&&local.Type==type);
    JsonObject ApplyBindings(JsonObject graph,Func<RevisionTarget,RevisionValue?> get)
    {
        if(bindings.Count==0)return graph;
        var nodes=BlueprintTree.Nodes(graph).ToDictionary(entry=>entry.Key,entry=>entry.Node,StringComparer.Ordinal);
        foreach(var binding in bindings.Values)
        {
            var value=JsonNode.Parse((get(binding.Target)?.Value??binding.Initial).GetRawText());
            if(binding.LocalId is { } local)
            {
                var row=graph["locals"]?.AsArray().SingleOrDefault(item=>item?["id"]?.ToString()==local);
                if(row is null)
                {
                    AddLocal(graph,expanded["locals"]!.AsArray().Single(item=>item?["id"]?.ToString()==local)!.AsObject());
                    row=graph["locals"]!.AsArray().Last();
                }
                if(LocalPresent(binding,get))row![binding.Alias?"source":"initial"]=value;
                else graph["locals"]!.AsArray().Remove(row);
            }
            else if(binding.ValueNode is { } export)nodes[export]["arguments"]!["value"]=value;
            else if(binding.Owner is null)graph["exits"]!["return"]=value;
            else if(nodes.TryGetValue(binding.Owner.Key,out var owner))owner["arguments"]![binding.Name]=value;
        }
        return graph;
    }
    bool VerifyBindingChange(RevisionChange change,Func<RevisionTarget,RevisionValue?> get)
    {
        RevisionValue? Changed(RevisionTarget target)=>target==change.Target?new(change.BaseVersion+1,change.Value):get(target);
        try
        {
            var verifier=Verifier(active);
            var full=ApplyBindings(expanded.DeepClone().AsObject(),Changed);
            _=verifier.Lower(full);
            var removed=compound is null?null:ApplyBindings(WithoutOriginalCompound(active),Changed);
            if(removed is not null)_=verifier.Lower(removed);
            var visible=ProjectView(expanded,CompoundPresent(Changed),Changed);
            if(!JsonNode.DeepEquals(visible,full)&&(removed is null||!JsonNode.DeepEquals(visible,removed)))
                _=verifier.Lower(visible);
            return true;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return false;}
    }

    IEnumerable<RevisionTarget> SlotFields(Slot slot,Func<RevisionTarget,bool> contains)=>
        contains(slot.Target)?new[]{slot.Target,PresenceTarget(slot)}.Concat((slot.IsKindValue?Array.Empty<RevisionTarget>():slot.Records.Select(record=>record.Target))).Concat(OwnBindings(slot).Select(binding=>binding.Target)):[slot.Target];
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(target==serialGroup)return ordered.SelectMany(slot=>SlotFields(slot,contains))
            .Concat(bindings.Values.Where(binding=>binding.Owner is null&&ProducerGuards(binding).Any()).Select(binding=>binding.Target)).Distinct().ToArray();
        if(IsLocalPresence(target)&&LocalForPresence(target) is { } local)
            return new[]{local.Target}.Concat(bindings.Values.Where(other=>other.LocalId is null&&RootStorage(other)&&other.ValueType==local.ValueType).Select(other=>other.Target))
                .Concat(ProducerGuards(local)).Distinct().ToArray();
        if(bindings.TryGetValue(target,out var binding))
            return BindingGuards(binding).Concat(binding.Owner is null&&serialGroup is not null&&ProducerGuards(binding).Any()?new[]{serialGroup}:[])
                .Concat(ProducerGuards(binding)).Concat(LocalGuards(binding)).Concat(LocalUsers(binding)).Distinct().ToArray();
        var group=serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup};
        if(slots.TryGetValue(target,out var slot))
            return SlotGuards(slot).Concat(SlotProducerGuards(slot)).Concat(slot.Parent.Length==0?bindings.Values.Where(local=>local.LocalId is not null).SelectMany(local=>new[]{local.Target,LocalPresence(local.LocalId!)}):[]).Distinct().ToArray();
        if(cells.TryGetValue(target,out var cell))
        {
            var own=cell.Inserted;
            if(own?.IsCompound==true)
                return group.Concat(ParentBasis(own)).Concat(own.Records.Select(record=>record.Target)).Concat(Incident(cell,contains))
                    .Concat(ordered.Where(child=>Descendant(child,own)).SelectMany(child=>SlotFields(child,contains))).Distinct().ToArray();
            return group.Concat(own is null?[]:ParentBasis(own)).Concat((own?.IsCall==true||own?.IsSet==true)?OwnBindings(own).Select(binding=>binding.Target):own?.IsKindValue==true?[]:new[]{cell.Source})
                .Concat(PotentialDependents(cell)).Concat(PotentialInsertionDependents(cell,contains)).Concat(Incident(cell,contains)).Distinct().ToArray();
        }
        if(cellsBySource.TryGetValue(target,out cell))
            return group.Concat(cell.Inserted is null?[]:ParentBasis(cell.Inserted)).Append(cell.Presence).Distinct().ToArray();
        if(initialChildren.TryGetValue(target,out var root)&&compounds.ContainsKey(root.Key))
            return group.Concat(ParentBasis(root)).Append(PresenceTarget(root)).Distinct().ToArray();
        return [];
    }
    bool Available(RevisionTarget target,Func<RevisionTarget,RevisionValue?> get,bool replay=false)
    {
        bool Has(RevisionTarget key)=>get(key) is not null;
        if(target==Relocation.Target)return true;
        if(Relocation.IsCopy(target))return Relocation.CopyVisible(target);
        if(Relocation.Active&&RelocationStructural(target))return false;
        if(target==serialGroup)return HasPresentCell(get);
        if(IsLocalCreation(target))return LocalName(target) is { } name&&expanded["locals"]?.AsArray().Any(row=>row?["id"]?.ToString()==name)!=true&&!Has(target);
        if(IsLocalPresence(target))return true;
        if(bindings.TryGetValue(target,out var binding))return LocalPresent(binding,get)&&(binding.Owner is null||
            GroupPresent(get)&&ParentPresent(binding.Owner,get)&&get(PresenceTarget(binding.Owner))?.Value.GetBoolean()!=false);
        if(slots.TryGetValue(target,out var slot))
        {
            if(!GroupPresent(get)||!ParentPresent(slot,get)||Has(target)||nodeCount>=256||!edges.Contains((slot.Parent,slot.From,slot.To)))return false;
            bool legacyTail=replay&&serial is not null&&slot.Parent.Length==0&&slot.To=="exit:return";
            return legacyTail||Endpoints(slot).All(cell=>Present(cell,get));
        }
        if(cells.TryGetValue(target,out var cell))
            return GroupPresent(get)&&(cell.Inserted is null||ParentPresent(cell.Inserted,get))&&Exists(cell,Has)&&
                (cell.Inserted?.IsSet==true||cell.Inserted?.IsCall==true||cell.Inserted?.IsKindValue==true?true:cell.Inserted?.IsCompound==true?cell.Inserted.Records.All(record=>Has(record.Target)):Has(cell.Source))&&
                (cell.Inserted is not null||Incident(cell,Has).All(key=>!Has(key)));
        if(cellsBySource.TryGetValue(target,out cell))
            return GroupPresent(get)&&(cell.Inserted is null||ParentPresent(cell.Inserted,get))&&Exists(cell,Has)&&Present(cell,get)&&
                cell.Inserted?.IsCompound!=true&&cell.Inserted?.IsCall!=true&&cell.Inserted?.IsSet!=true&&cell.Inserted?.IsKindValue!=true;
        if(initialChildren.TryGetValue(target,out var parent))
            return GroupPresent(get)&&compounds.ContainsKey(parent.Key)&&ParentPresent(parent,get)&&Has(target)&&get(PresenceTarget(parent))?.Value.GetBoolean()!=false;
        return true;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Available(target,key=>journal.Contains(key)?journal.Get(key):null);
    static bool Primitive(string type)=>type is "int" or "bool" or "string";
    bool Nominal(string type)=>nominal?.SupportsBinding(type)==true;
    bool SupportsType(string type)=>Primitive(type)||Nominal(type);
    public static bool EligibleCall(Element feature,NominalTypeCatalog? catalog=null)=>
        feature.Kind=="function"&&feature.Parent is null&&feature.Signature is { } signature&&
        signature.Args.Count<=4&&signature.Args.All(arg=>Primitive(arg.Type)||arg.Mode is null&&catalog?.SupportsBinding(arg.Type)==true&&catalog.Accessible(arg.Type,feature.Id))&&
        (Primitive(signature.Return)||signature.Return=="void"||catalog?.SupportsBinding(signature.Return)==true&&catalog.Accessible(signature.Return,feature.Id))&&!BlueprintAsync.Has(feature)&&!BlueprintExecutionBranches.Has(feature)&&
        feature.Provides.Count==1&&feature.Provides.ContainsKey(feature.Id);
    public sealed record CallParameter(string Name,string Type,string? Owner=null,string? Mode=null);
    public sealed record CallChoice(string Id,CallParameter[] Inputs,string Returns,string? ReturnOwner=null,string? Signature=null,CallParameter[]? Outputs=null);
    public CallChoice[] CallChoices(Func<string,bool> permit)
    {
        string caller=new Parser(observed.FeatureSource,"<caller>").ParseElement().Id;
        return observed.CallContracts?.Where(pair=>permit(pair.Key)&&pair.Key!=caller&&
            new Parser(pair.Value,"<callee>").ParseElement().Signature is { } signature&&
            signature.Args.All(arg=>arg.Mode is null||SupportsModes(arg.Mode))&&
            signature.Args.Select(arg=>arg.Type).Append(signature.Return).All(type=>nominal?.TypeOwner(type) is not { } id||permit(id)))
        .OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>
        {
            var signature=new Parser(pair.Value,"<callee>").ParseElement().Signature!;
            return new CallChoice(pair.Key,signature.Args.Where(arg=>!arg.IsOut).Select(arg=>new CallParameter(arg.Name,arg.Type,nominal?.TypeOwner(arg.Type),arg.Mode)).ToArray(),signature.Return,nominal?.TypeOwner(signature.Return),Outputs:FeatureBlueprint.FeatureOutputs(signature).Select(arg=>new CallParameter(arg.Name,arg.Type,nominal?.TypeOwner(arg.Type),arg.Mode)).ToArray());
        }).ToArray()??[];
    }
    bool SupportsModes(string? mode)
    {
        var profile=expanded["profile"]?.ToString();
        return mode is null||FeatureBlueprint.SupportsExternalRefs(profile)||profile==FeatureBlueprint.RefNodesProfile||
            mode=="out"&&profile is FeatureBlueprint.MultiOutputProfile or FeatureBlueprint.LocalsProfile;
    }
    public CallParameter[] CallerInputs()=>new Parser(observed.FeatureSource,"<caller>").ParseElement().Signature!.Args
        .Where(arg=>!arg.IsOut&&SupportsType(arg.Type)).Select(arg=>new CallParameter(arg.Name,arg.Type,nominal?.TypeOwner(arg.Type))).ToArray();
    static bool ExactKeys(JsonElement v,params string[] keys)=>v.ValueKind==JsonValueKind.Object&&
        v.EnumerateObject().Select(item=>item.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal));
    static bool ConstantValid(string type,JsonElement binding)
    {
        if(!ExactKeys(binding,"constant"))return false;
        var constant=binding.GetProperty("constant");
        return type=="int"?constant.ValueKind==JsonValueKind.Number&&constant.TryGetInt32(out _):
            type=="bool"?constant.ValueKind is JsonValueKind.True or JsonValueKind.False:
            type=="string"&&constant.ValueKind==JsonValueKind.String&&constant.GetString()!.Length<=4096;
    }
    JsonObject? SetNode(Slot slot,JsonElement value)
    {
        if(!SupportsLocalCreation||slot.Parent.Length!=0||!ExactKeys(value,"kind","local","value")||
            value.GetProperty("kind").ValueKind!=JsonValueKind.String||value.GetProperty("kind").GetString()!="set"||
            value.GetProperty("local").ValueKind!=JsonValueKind.String||
            LocalChoices().SingleOrDefault(local=>local.Id==value.GetProperty("local").GetString()) is not { } local)return null;
        var binding=value.GetProperty("value");
        if(!(ConstantValid(local.Type,binding)||LocalValueValid(local.Type,binding)||
            ExactKeys(binding,"input")&&binding.GetProperty("input").ValueKind==JsonValueKind.String&&
                CallerInputs().Any(input=>input.Name==binding.GetProperty("input").GetString()&&input.Type==local.Type)||
            ReadOutputKey(binding) is { } key&&PotentialOutputs(slot).Any(output=>output.Name==key&&output.Type==local.Type)))return null;
        return new JsonObject
        {
            ["id"]=slot.Name,["kind"]="set",["control"]="next",["intent"]="Set "+local.Id,["local"]=local.Id,
            ["signature"]=FeatureBlueprint.SignatureDocument(new FunctionSignature([new(local.Type,"value")],"void")),
            ["arguments"]=new JsonObject{["value"]=JsonNode.Parse(binding.GetRawText())}
        };
    }
    public static bool IsCallValue(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("kind",out var kind)&&
        kind.ValueKind==JsonValueKind.String&&kind.GetString()=="call";
    JsonObject? CallNode(Slot slot,JsonElement value)
    {
        if(!IsCallValue(value)||!(ExactKeys(value,"kind","feature","arguments")||ExactKeys(value,"kind","feature","arguments","signature"))||value.GetProperty("feature").ValueKind!=JsonValueKind.String||
            observed.CallContracts is null||!observed.CallContracts.TryGetValue(value.GetProperty("feature").GetString()!,out var source))return null;
        var feature=new Parser(source,"<callee>").ParseElement();
        if(feature.Id==new Parser(observed.FeatureSource,"<caller>").ParseElement().Id||!EligibleCall(feature,nominal))return null;
        var signature=feature.Signature!;
        if(signature.Args.Any(arg=>!SupportsModes(arg.Mode)))return null;
        if(value.TryGetProperty("signature",out var expected)&&(expected.ValueKind!=JsonValueKind.String||expected.GetString()!=signature.Format()))return null;
        var args=value.GetProperty("arguments");
        if(!ExactKeys(args,signature.Args.Where(arg=>!arg.IsOut).Select(arg=>arg.Name).ToArray()))return null;
        var bindings=new JsonObject();
        foreach(var arg in signature.Args.Where(arg=>!arg.IsOut))
        {
            var binding=args.GetProperty(arg.Name);
            if(ExactKeys(binding,"constant"))
            {
                if(arg.IsRef||!ConstantValid(arg.Type,binding))return null;
            }
            else if(ReadOutputKey(binding) is { } selected)
            {
                if(!PotentialOutputs(slot).Any(output=>output.Type==arg.Type&&output.Name==selected))return null;
            }
            else if(slot.Parent.Length==0&&LocalValueValid(arg.Type,binding)){}
            else if(!ExactKeys(binding,"input")||slot.Parent.Length!=0||binding.GetProperty("input").ValueKind!=JsonValueKind.String||
                !CallerInputs().Any(input=>input.Name==binding.GetProperty("input").GetString()&&input.Type==arg.Type))return null;
            bindings[arg.Name]=JsonNode.Parse(binding.GetRawText());
        }
        return new JsonObject
        {
            ["id"]=slot.Name,["kind"]="call",["control"]="next",["intent"]="Call "+feature.Id,["feature"]=feature.Id,
            ["signature"]=FeatureBlueprint.SignatureDocument(signature),["arguments"]=bindings
        };
    }

    public static bool IsKindValue(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("kind",out var kind)&&
        kind.ValueKind==JsonValueKind.String&&kind.GetString()=="kind-value";
    bool CallerUses(string type)
    {
        var signature=new Parser(observed.FeatureSource,"<caller>").ParseElement().Signature!;
        return signature.Args.Any(arg=>arg.Type==type)||signature.Return==type;
    }
    // The original Builder emits nominal CLR contracts selected by function
    // signatures, not arbitrary code-node types. This value cell must use a
    // type already selected by its enclosing function, independent of later calls.
    public NominalTypeCatalog.Kind[] KindChoices(Func<string,bool> permit)=>nominal?.BindingKinds(permit)
        .Where(kind=>CallerUses(kind.ClrType)).ToArray()??[];
    KindValue? ReadKind(JsonElement value)
    {
        if(!IsKindValue(value)||!ExactKeys(value,"kind","definition","member")||
            value.GetProperty("definition").ValueKind!=JsonValueKind.String||value.GetProperty("member").ValueKind!=JsonValueKind.String||
            nominal?.Find(value.GetProperty("definition").GetString()!) is not {Mapped:true} kind||!Nominal(kind.ClrType)||!CallerUses(kind.ClrType))return null;
        var member=kind.Members.SingleOrDefault(item=>item.Id==value.GetProperty("member").GetString());
        return member?.ClrMember is { } name?new(kind.Id,member.Id,kind.ClrType,"return "+kind.ClrType+"."+name+";"):null;
    }
    Slot? ProveKind(Slot slot,KindValue kind)
    {
        try
        {
            var variant=slot with {KindConstant=kind};
            var candidate=expanded.DeepClone().AsObject();Insert(candidate,variant);
            var definitions=NativeDefinitions(candidate);
            if(definitions["state"]?.ToString()!="node-definitions")return null;
            string hash=Definitions(definitions).Single(node=>node?["id"]?.ToString()==slot.Key)!["definitionHash"]!.GetValue<string>();
            variant=variant with {Hash=hash};VerifyGraph(candidate,active.Append(variant));
            return variant;
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
    }

    static bool BranchValue(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.TryGetProperty("kind",out var kind)&&kind.ValueKind==JsonValueKind.String&&kind.GetString()=="branch";
    static string[]? CompoundText(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Object||!value.EnumerateObject().Select(item=>item.Name).Order(StringComparer.Ordinal).SequenceEqual(new[]{"children","kind"})||
            value.GetProperty("kind").ValueKind!=JsonValueKind.String||value.GetProperty("kind").GetString() is not ("compound" or "branch")||
            value.GetProperty("children").ValueKind!=JsonValueKind.Array||value.GetProperty("children").GetArrayLength()!=(BranchValue(value)?3:2))return null;
        var children=value.GetProperty("children").EnumerateArray().ToArray();
        if(children.Any(child=>child.ValueKind!=JsonValueKind.String||!AuthoredSourceTarget.Valid(child.GetString()!)))return null;
        return children.Select((child,index)=>child.GetString()!.Length==0?(BranchValue(value)&&index==0?"return false;":"return;"):child.GetString()!).ToArray();
    }
    public bool Valid(RevisionTarget target,JsonElement value)=>target==Relocation.Target||Relocation.CopyCandidate(target)?Relocation.Valid(target,value):
        IsLocalCreation(target)?LocalDeclaration(target,value) is not null:
        IsLocalPresence(target)?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        bindings.TryGetValue(target,out var binding)?BindingValid(binding,value):
        (target==serialGroup||cells.ContainsKey(target))?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        slots.TryGetValue(target,out var slot)?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!)||
            slot.AllowsCompound&&CompoundText(value) is not null||CallNode(slot,value) is not null||SetNode(slot,value) is not null||ReadKind(value) is not null:
        (cellsBySource.ContainsKey(target)||initialChildren.ContainsKey(target))&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal,Func<string,bool> reserved)
    {
        if(!Valid(target,value)||!Available(target,journal))return null;
        if(target==Relocation.Target)return RelocationAllowed(journal)?Relocation.Plan(value,key=>journal.Contains(key)?journal.Get(key):null,reserved):null;
        RevisionValue? Get(RevisionTarget key)=>journal.Contains(key)?journal.Get(key):null;
        if(IsLocalCreation(target))return LocalDeclaration(target,value) is { } declaration&&VerifyLocalCreation(declaration,Get)?[new(target,0,value)]:null;
        if(IsLocalPresence(target))
        {
            var prior=LocalPresenceValue(target,journal);var change=new RevisionChange(target,prior.Version,value);
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyLocalPresence(change,Get)?[change]:null;
        }
        if(bindings.TryGetValue(target,out var binding))
        {
            var prior=BindingValue(binding,journal);var change=new RevisionChange(target,prior.Version,value);
            return !JsonElement.DeepEquals(prior.Value,value)&&VerifyBindingChange(change,Get)?[change]:null;
        }
        if(target==serialGroup)
        {
            var prior=GroupValue(journal);
            var change=new RevisionChange(target,prior.Version,value);
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyPresenceChange(change,Get)?[change]:null;
        }
        if(slots.TryGetValue(target,out var slot))
        {
            if(ReadKind(value) is { } kind)
                return ProveKind(slot,kind) is not null?[new(target,0,value)]:null;
            if((CallNode(slot,value)??SetNode(slot,value)) is { } call)
            {
                try
                {
                    var candidate=expanded.DeepClone().AsObject();var variant=call["kind"]?.ToString()=="set"?slot with {Set=call}:slot with {Call=call};Insert(candidate,variant);
                    VerifyGraph(candidate,active.Append(variant));
                    _=Verifier(active.Append(variant)).Lower(ProjectView(candidate,CompoundPresent(Get),Get,active.Append(variant)));
                    return [new(target,0,value)];
                }
                catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
            }
            if(CompoundText(value) is { } children)
            {
                if(ProveCompound(slot,reserved,BranchValue(value)) is not { } variant||variant.Records.Any(record=>journal.Contains(record.Target)))return null;
                return [new(target,0,value),..variant.Records.Select((record,index)=>new RevisionChange(record.Target,0,JsonSerializer.SerializeToElement(children[index])))];
            }
            return !journal.Contains(slot.Source)?[new(target,0,value),new(slot.Source,0,value)]:null;
        }
        if(cells.TryGetValue(target,out var cell))
        {
            var prior=Presence(cell,journal);
            var change=new RevisionChange(target,prior.Version,value);
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyPresenceChange(change,Get)?[change]:null;
        }
        return null;
    }
    internal sealed record CallMigration(JsonObject Graph,IReadOnlyDictionary<RevisionTarget,Slot> Slots);
    internal CallMigration? PrepareCallMigration(IEnumerable<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get)
    {
        try
        {
            var candidate=expanded.DeepClone().AsObject();var replacement=new Dictionary<RevisionTarget,Slot>();
            foreach(var change in changes)
            {
                if(!slots.TryGetValue(change.Target,out var slot)||!slot.IsCall||CallNode(slot,change.Value) is not { } call)return null;
                replacement.Add(slot.Target,slot with{Call=call});
                var node=BlueprintTree.Nodes(candidate).Single(row=>row.Key==slot.Key).Node;
                // Only the native signature changes: identity, control,
                // edges, all named bindings and authored bodies stay fixed.
                node["signature"]=call["signature"]!.DeepClone();
            }
            var variants=active.Select(slot=>replacement.GetValueOrDefault(slot.Target,slot)).ToArray();
            var verifier=Verifier(variants);
            _=verifier.Lower(ApplyBindings(candidate.DeepClone().AsObject(),get));
            if(compound is not null)_=verifier.Lower(ApplyBindings(WithoutOriginalCompound(variants),get));
            _=verifier.Lower(ProjectView(candidate,CompoundPresent(get),get,variants));
            return new(candidate,replacement);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
    }
    internal void ApplyCallMigration(CallMigration migration)
    {
        expanded=migration.Graph;
        foreach(var (target,slot) in migration.Slots)
        {
            slots[target]=slot;
            int a=active.FindIndex(item=>item.Target==target),o=ordered.FindIndex(item=>item.Target==target);
            if(a<0||o<0)throw new InvalidDataException("Confirmed call identity disappeared");
            active[a]=slot;ordered[o]=slot;
            var presence=PresenceTarget(slot);
            var cell=cells[presence] with{Inserted=slot};
            cells[presence]=cell;cellsBySource[cell.Source]=cell;
            foreach(var binding in OwnBindings(slot).ToArray())bindings[binding.Target]=binding with{Owner=slot};
        }
        priorOutputIndex.Clear();dependentIndex.Clear();
    }
    public RevisionTarget[] MigrationDependencies(RevisionTarget marker)
    {
        if(!slots.TryGetValue(marker,out var slot)||!slot.IsCall)return [];
        return [marker,PresenceTarget(slot),..ParentBasis(slot),..OwnBindings(slot).Select(binding=>binding.Target)];
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<string,bool> reserved)
    {
        prepared=null;preparedLocal=null;
        RevisionValue? Get(RevisionTarget target)=>state.TryGetValue(target,out var value)?value:null;
        if(commit.Changes.Any(change=>change.Target==Relocation.Target))return Relocation.ValidateCommit(commit,Get,reserved);
        if(commit.Changes.Any(change=>Relocation.CopyCandidate(change.Target)&&!observed.Sources.ContainsKey(change.Target.FieldId[5..])&&!active.SelectMany(slot=>slot.Records).Any(record=>record.Target==change.Target)&&(!Relocation.IsCopy(change.Target)||!Relocation.CopyVisible(change.Target))))return false;
        if(Relocation.Active&&commit.Changes.Any(change=>RelocationStructural(change.Target)))return false;
        if(commit.Changes.Any(change=>IsLocalCreation(change.Target)||IsLocalPresence(change.Target)))
        {
            if(commit.Changes is not [var change]||!Valid(change.Target,change.Value)||!Available(change.Target,Get))return false;
            if(IsLocalCreation(change.Target))
            {
                if(change.BaseVersion!=0||LocalDeclaration(change.Target,change.Value) is not { } declaration||!VerifyLocalCreation(declaration,Get))return false;
                preparedLocal=(commit.Id,declaration);return true;
            }
            return change.Value.GetBoolean()!=(Get(change.Target)?.Value.GetBoolean()??true)&&VerifyLocalPresence(change,Get);
        }
        var bound=commit.Changes.Where(change=>bindings.ContainsKey(change.Target)).ToArray();
        if(bound.Length!=0)
        {
            if(bound is not [var change]||commit.Changes.Length!=1||!Available(change.Target,Get)||!Valid(change.Target,change.Value))return false;
            var prior=Get(change.Target)?.Value??bindings[change.Target].Initial;
            return !JsonElement.DeepEquals(prior,change.Value)&&VerifyBindingChange(change,Get);
        }
        if(serialGroup is not null&&commit.Changes.Any(change=>change.Target==serialGroup))
            return commit.Changes is [var grouped]&&grouped.Target==serialGroup&&Available(grouped.Target,Get)&&Valid(grouped.Target,grouped.Value)&&
                grouped.Value.GetBoolean()!=GroupPresent(Get)&&VerifyPresenceChange(grouped,Get);
        var markers=commit.Changes.Where(change=>slots.ContainsKey(change.Target)).ToArray();
        if(markers.Length!=0)
        {
            if(!(markers is [var marker]&&slots.TryGetValue(marker.Target,out var slot)&&Available(marker.Target,Get,replay:true)&&
                commit.Changes[0]==marker&&marker.BaseVersion==0&&!state.ContainsKey(marker.Target)&&Valid(marker.Target,marker.Value)))return false;
            try
            {
                if(ReadKind(marker.Value) is { } kind)
                {
                    if(commit.Changes.Length!=1||ProveKind(slot,kind) is not { } variant)return false;
                    slot=variant;
                }
                else if((CallNode(slot,marker.Value)??SetNode(slot,marker.Value)) is { } call)
                {
                    if(commit.Changes.Length!=1)return false;
                    slot=call["kind"]?.ToString()=="set"?slot with {Set=call}:slot with {Call=call};
                }
                else if(CompoundText(marker.Value) is { } children)
                {
                    if(ProveCompound(slot,reserved,BranchValue(marker.Value)) is not { } variant||commit.Changes.Length!=children.Length+1)return false;
                    slot=variant;
                    for(int index=0;index<children.Length;index++)
                    {
                        var record=slot.Records[index];var change=commit.Changes[index+1];
                        if(change.Target!=record.Target||change.BaseVersion!=0||state.ContainsKey(record.Target)||
                            change.Value.ValueKind!=JsonValueKind.String||change.Value.GetString()!=children[index])return false;
                    }
                }
                else if(commit.Changes.Length!=2||commit.Changes[1].Target!=slot.Source||commit.Changes[1].BaseVersion!=0||
                    state.ContainsKey(slot.Source)||!JsonElement.DeepEquals(marker.Value,commit.Changes[1].Value))return false;
                var candidate=expanded.DeepClone().AsObject();Insert(candidate,slot);
                VerifyGraph(candidate,active.Append(slot));
                _=Verifier(active.Append(slot)).Lower(ProjectView(candidate,CompoundPresent(Get),Get,active.Append(slot)));
                var next=new List<Slot>();
                var newEdges=new List<(string Parent,string From,string To)>{(slot.Parent,slot.From,slot.Name),(slot.Parent,slot.Name,slot.To)};
                if(slot.IsCompound&&!slot.Branch){newEdges.Add((slot.Key,"first","second"));newEdges.Add((slot.Key,"second","exit:return"));}
                foreach(var edge in newEdges)
                {
                    var proposed=MakeSlot(slot.Target.ObjectId,graphDir,edge.From,edge.To,edge.Parent);
                    var admitted=ProveSlot(candidate,proposed,[slot],path=>reserved(path)||next.Any(item=>item.Path.Equals(path,StringComparison.OrdinalIgnoreCase))||
                        slot.IsCompound&&slot.Records.Any(record=>record.Path.Equals(path,StringComparison.OrdinalIgnoreCase)));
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
        return commit.Changes.All(change=>!cellsBySource.ContainsKey(change.Target)&&!initialChildren.ContainsKey(change.Target)||
            state.ContainsKey(change.Target)&&Available(change.Target,Get)&&Valid(change.Target,change.Value));
    }
    public string[] ObserveApplied(RevisionCommit commit)
    {
        if(commit.Changes[0].Target==Relocation.Target)return Relocation.ObserveApplied(commit);
        if(preparedLocal is { } local&&local.Commit==commit.Id)
        {preparedLocal=null;AddLocal(expanded,local.Declaration);InstallLocal(local.Declaration);priorOutputIndex.Clear();dependentIndex.Clear();return [];}
        if(prepared is not { } accepted||accepted.Commit!=commit.Id)return [];
        prepared=null;expanded=accepted.Graph;priorOutputIndex.Clear();dependentIndex.Clear();active.Add(accepted.Slot);nodeCount+=accepted.Slot.IsCompound?accepted.Slot.Records.Length+1:1;
        var slot=accepted.Slot;
        edges.Remove((slot.Parent,slot.From,slot.To));
        edges.Add((slot.Parent,slot.From,slot.Name));edges.Add((slot.Parent,slot.Name,slot.To));
        if(slot.IsCompound||slot.IsCall||slot.IsKindValue||slot.IsSet)
        {
            if(slot.IsCompound)compounds.Add(slot.Key,slot);
            slots[slot.Target]=slot;
            ordered[ordered.FindIndex(row=>row.Target==slot.Target)]=slot;
            var cell=cells[PresenceTarget(slot)] with {Inserted=slot};
            cells[cell.Presence]=cell;cellsBySource[cell.Source]=cell;
            if(slot.IsCompound&&!slot.Branch){edges.Add((slot.Key,"first","second"));edges.Add((slot.Key,"second","exit:return"));}
            if((slot.Call??slot.Set) is { } call)
                foreach(var arg in call["signature"]!["args"]!.AsArray())
                {
                    if(arg?["mode"]?.ToString()=="out")continue;
                    string name=arg!["name"]!.GetValue<string>(),type=arg["type"]!.GetValue<string>();
                    var target=new RevisionTarget(slot.Target.ObjectId,"arg:"+slot.Key+":"+name);
                    bindings.Add(target,new(target,slot,name,type,JsonSerializer.SerializeToElement(call["arguments"]![name]),arg["mode"]?.ToString()));
                }
        }
        foreach(var next in accepted.Next)AddSlot(next);
        return accepted.Next.Select(next=>next.Path).Concat(slot.IsCompound?slot.Records.Select(record=>record.Path):[]).ToArray();
    }
    public JsonObject View(bool present,RevisionJournal journal)=>
        Relocation.Active?Relocation.View(target=>journal.Contains(target)?journal.Get(target):null):
            ProjectView(expanded,present,target=>journal.Contains(target)?journal.Get(target):null);
    JsonObject ProjectView(JsonObject source,bool present,Func<RevisionTarget,RevisionValue?> get,IEnumerable<Slot>? inserted=null)
    {
        if(serial is not null&&!GroupPresent(get))return ApplyBindings(ObservedBlueprint.ParseObject(serial.GraphBytes),get);
        // Native removal was admitted against the original graph. Every inserted edge is invariant in both states.
        // Replay those same native insertions instead of widening the legacy
        // deletion predicate to arbitrary graphs containing calls.
        var graph=compound is not null&&!present?WithoutOriginalCompound(inserted??active):source.DeepClone().AsObject();
        foreach(var cell in cells.Values.Where(cell=>cell.Inserted is null&&!Present(cell,get)))
            RemoveOrdinary(graph,cell);
        foreach(var slot in active.Where(slot=>!Present(cellsBySource[slot.Source],get)).OrderByDescending(slot=>slot.Parent.Length))
        {
            var local=GraphAt(graph,slot.Parent);
            var edges=local["edges"]!.AsArray();
            string from=edges.Single(edge=>edge?["to"]?.ToString()==slot.Name)!["from"]!.GetValue<string>();
            string to=edges.Single(edge=>edge?["from"]?.ToString()==slot.Name)!["to"]!.GetValue<string>();
            RemoveOrdinary(local,new(new(slot.Target.ObjectId,"cell:presence:"+slot.Key),slot.Source,slot.Name,slot,from,to));
        }
        return ApplyBindings(graph,get);
    }
}
