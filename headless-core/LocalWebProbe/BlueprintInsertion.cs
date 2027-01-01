using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Admitted serial edges are indexed by their owning graph path and semantic endpoints.
// Split edges become new targets only after a confirmed marker/source
// receipt. Native graph validation is local to the affected graph.
internal sealed partial class BlueprintInsertion
{
    public const string Type="insert-code";
    public const string PresenceType="cell-presence";
    public const string BindingType="call-binding";
    public const string LocalForm="$local-new",LocalCreateType="local-create",LocalPresenceType="local-presence";
    const string LocalPrefix="$local-create:",LocalPresencePrefix="$local-presence:";
    (Guid Commit,JsonObject Declaration)? preparedLocal;
    readonly bool copiedBindingsOnly;
    // An exact native copied graph may gain independent serial edges without
    // replacing its immutable copy receipt or changing its public contract.
    // Its existing compound frames remain mandatory anchors.
    public bool PrivateStructure {get;private set;}
    Func<string,bool>? privateNewCall;
    internal void AdmitNewPrivateCalls(Func<string,bool> permit){if(PrivateStructure)privateNewCall=permit;}
    bool PrivateCall(string id)=>!PrivateStructure||privateCalls.Contains(id)||privateNewCall?.Invoke(id)==true;
    readonly HashSet<string> fixedPrivateCompounds=new(StringComparer.Ordinal);
    readonly HashSet<string> privateCalls=new(StringComparer.Ordinal);
    public bool SupportsLocalCreation=>!copiedBindingsOnly&&(serial is not null||compound is not null)&&expanded["profile"]?.ToString() is FeatureBlueprint.LocalsProfile or FeatureBlueprint.RefNodesProfile
        or FeatureBlueprint.ExternalRefsProfile or FeatureBlueprint.AliasLocalsProfile or FeatureBlueprint.NestedProfile;
    // Only the native, single-return root frame can name its result storage.
    // A nested arm owns a different frame, even when node IDs are identical.
    public SlotOutput[] LocalOutputs(RevisionJournal journal)
    {
        if(!SupportsLocalCreation||Relocation.Active||expanded["profile"]?.ToString() is not
            (FeatureBlueprint.AliasLocalsProfile or FeatureBlueprint.NestedProfile))return [];
        RevisionValue? Get(RevisionTarget key)=>journal.Contains(key)?journal.Get(key):null;
        return SerialPrefix(ProjectView(expanded,CompoundPresent(Get),Get),"exit:return",false)
            .SelectMany(n=>NativeOutputs(n).Where(p=>Primitive(p.Type)).Select(p=>
                new SlotOutput(OutputKey(n["id"]!.ToString(),p.Name),p.Type,p.Name))).ToArray();
    }
    const string TitlePrefix="$local-title:";
    RevisionTarget LocalTitle(string id)=>new(observed.ScopeId,TitlePrefix+id);
    string? TitleId(RevisionTarget target)=>SupportsLocalCreation&&target.ObjectId==observed.ScopeId&&
        target.FieldId.StartsWith(TitlePrefix,StringComparison.Ordinal)&&
        bindings.GetValueOrDefault(new(target.ObjectId,"$local-binding:"+target.FieldId[TitlePrefix.Length..])) is {LocalId:{} id}?id:null;
    public bool IsLocalMetadata(RevisionTarget target)=>IsLocalPresence(target)||TitleId(target)!=null;
    public IEnumerable<RevisionTarget> LocalMetadata()=>LocalPresenceTargets().SelectMany(key=>
        new[]{key,LocalTitle(key.FieldId[LocalPresencePrefix.Length..])});
    public RevisionValue MetadataValue(RevisionTarget target,RevisionJournal journal)=>TitleId(target) is {} id?
        journal.Contains(target)?journal.Get(target):new(0,JsonSerializer.SerializeToElement(LocalLabel(id))):LocalPresenceValue(target,journal);
    bool UniqueTitle(string id,string name,Func<RevisionTarget,RevisionValue?> get)=>!bindings.Values.Any(other=>
        other.LocalId is {} key&&key!=id&&LocalPresent(other,get)&&StringComparer.OrdinalIgnoreCase.Equals(LocalLabel(key).Trim(),name.Trim()));
    bool RenameAllowed(string id,string name,Func<RevisionTarget,RevisionValue?> get)=>
        name.Length is >0 and <=256&&name.Trim()==name&&name!=LocalLabel(id)&&UniqueTitle(id,name,get);
    RevisionTarget LocalCreation(string id)=>new(observed.ScopeId,LocalPrefix+id);
    RevisionTarget LocalPresence(string id)=>new(observed.ScopeId,LocalPresencePrefix+id);
    string? LocalName(RevisionTarget target)=>SupportsLocalCreation&&target.ObjectId==observed.ScopeId&&target.FieldId.StartsWith(LocalPrefix,StringComparison.Ordinal)&&
        System.Text.RegularExpressions.Regex.IsMatch(target.FieldId[LocalPrefix.Length..],@"\A[A-Za-z_][A-Za-z_0-9.-]{0,63}\z")?target.FieldId[LocalPrefix.Length..]:null;
    public bool IsLocalCreation(RevisionTarget target)=>LocalName(target) is not null;
    Binding? LocalForPresence(RevisionTarget target)=>target.ObjectId==observed.ScopeId&&target.FieldId.StartsWith(LocalPresencePrefix,StringComparison.Ordinal)&&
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
        var target=new RevisionTarget(observed.ScopeId,"$local-binding:"+id);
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
        string Parent="",SourceRecord[]? CompoundRecords=null,JsonObject? Call=null,KindValue? KindConstant=null,bool Branch=false,JsonObject? Set=null,DocumentCall? Local=null)
    {
        public string Key=>Parent.Length==0?Name:Parent+"/"+Name;
        public bool IsCompound=>CompoundRecords is not null;
        public bool IsCall=>Call is not null;
        public bool IsSet=>Set is not null;
        public bool IsKindValue=>KindConstant is not null;
        public bool Generated=>IsKindValue||Local is not null;
        public string RecordText(SourceRecord record,Func<RevisionTarget,RevisionValue> get)=>
            Local?.Body(get(Local.Group).Value)??KindConstant?.Body??get(record.Target).Value.GetString()!;
        // Match BlueprintTree.Select/Nodes native private graph depth budget.
        public bool AllowsCompound=>Parent.Length==0||Parent.Count(character=>character=='/')<7;
        public string File=>System.IO.Path.GetFileName(Path);
        public SourceRecord[] Records=>IsCall||IsSet?[]:CompoundRecords??[new(Source,Name,Key,Path,Hash)];
        public byte[] Record(string text)=>Records.Single().Record(text);
    }
    public sealed record KindValue(string Id,string Member,string ClrType,string Body,FieldRead? Read=null);
    public sealed record Cell(RevisionTarget Presence,RevisionTarget Source,string Name,Slot? Inserted,string? From=null,string? To=null,
        string Parent="",bool OriginalCompound=false)
    {
        public bool IsCompound=>Inserted?.IsCompound==true||OriginalCompound;
        public string LocalName=>Parent.Length==0?Name:Name[(Parent.Length+1)..];
    }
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
    public sealed record Binding(RevisionTarget Target,Slot? Owner,string Name,string ValueType,JsonElement Initial,string? Mode=null,string? ValueNode=null,string? LocalId=null,bool Alias=false,string? ArgumentPort=null);
    public sealed record BindingOption(string Key,string Label,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? SourceCell=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? SourcePort=null);
    readonly Dictionary<RevisionTarget,Binding> bindings=new();
    // Retired input identities still contribute their durable versions;
    // a projection revision must not regress when a heavily edited port disappears.
    readonly HashSet<RevisionTarget> retiredBindingTargets=[];
    // These are pure topology indices for the current committed expanded
    // graph. Visibility and literal values are always read from the journal.
    readonly Dictionary<RevisionTarget,string[]> priorOutputIndex=new();
    readonly Dictionary<RevisionTarget,RevisionTarget[]> dependentIndex=new();
    BlueprintInsertion(OverlayCompound? compound,IEnumerable<Slot> slots,IEnumerable<Cell> existing,ObservedBlueprint? serial=null,string graphDir="",NominalTypeCatalog? nominal=null,bool copiedBindingsOnly=false,bool sequencesOnly=false)
    {
        this.compound=compound;this.serial=serial;this.nominal=nominal;this.copiedBindingsOnly=copiedBindingsOnly;
        serialGroup=serial is null||copiedBindingsOnly?null:new(serial.ScopeId,SerialGroupField);
        observed=serial??compound!.Imported!;
        this.graphDir=graphDir;expanded=serial is null?compound!.View(true):ObservedBlueprint.ParseObject(serial.GraphBytes);
        Relocation=new(observed,graphDir,get=>ProjectView(expanded,CompoundPresent(get),get),RelocationRecords,NativeDefinitions){SequencesOnly=sequencesOnly};
        nodeCount=BlueprintTree.Nodes(expanded).Count();
        foreach(var edge in expanded["edges"]!.AsArray().OfType<JsonObject>())
            edges.Add(("",edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>()));
        ordered=slots.ToList();
        this.slots=ordered.ToDictionary(slot=>slot.Target);
        cells=this.slots.Values.Select(slot=>new Cell(new(slot.Target.ObjectId,"cell:presence:"+slot.Key),slot.Source,slot.Key,slot))
            .Concat(existing).ToDictionary(cell=>cell.Presence);
        cellsBySource=cells.Values.ToDictionary(cell=>cell.Source);
        foreach(var slot in ordered){IndexEdge(slot);IndexChildren(slot);}
        if(sequencesOnly)return;
        if(copiedBindingsOnly)
        {
            foreach(var binding in PrivateBindings(observed))bindings.Add(binding.Target,binding);
            return;
        }
        // The generated root contract has exactly one native return exit.
        // Leave arbitrary imported exit forms and other typed pins unchanged.
        if(expanded["exits"] is JsonObject {Count:1} exits&&
            exits["return"] is JsonObject initial&&
            new Parser(observed.FeatureSource,"<return-contract>").ParseElement().Signature is { } signature&&SupportsType(signature.Return)&&(serial is not null||!Primitive(signature.Return))&&
            (initial.ContainsKey("node")||initial.ContainsKey("input")||serial is not null&&initial.ContainsKey("constant")||serial is not null&&(initial.ContainsKey("local")||initial.ContainsKey("binary"))))
        {
            var target=new RevisionTarget(observed.ScopeId,"$return-binding");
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
                var target=new RevisionTarget(observed.ScopeId,"$output-binding:"+output.Name);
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
                if(bindings.GetValueOrDefault(new(observed.ScopeId,"$local-binding:"+local)) is not { } owner||
                    node["arguments"]?["value"] is not JsonObject value)continue;
                var target=new RevisionTarget(observed.ScopeId,"$set-binding:"+id);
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
                ["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),["bodyTarget"]=observed.BodyTarget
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
        var candidate=MakeSlot(observed.ScopeId,dir,CreatedBlueprint.Node,successor);
        if(reserved(candidate.Path))return null;
        var result=new BlueprintInsertion(null,[],[],observed,dir,nominal);
        var admitted=result.ProveSlot(graph,candidate,[],reserved);
        if(admitted is null)return null;
        result.AddSlot(admitted);
        return result;
    }
    // Retain existing typed ordinary value pins on an independent copied
    // native graph. Reuse the exact binding type/ordering/Lower validator;
    // this does not confer insertion, relocation or local lifecycle rights.
    internal static Binding[] PrivateBindings(ObservedBlueprint observed)
    {
        if(!observed.ScopedProviderProof||observed.ScopedCopySourceKind!="blueprint"||!observed.ImportedCalls)return [];
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
        if(nodes.Length is <1 or >32||nodes.Any(node=>node["kind"]?.ToString() is not ("call" or "code")||
            node["control"]?.ToString()!="next"||node["implementationContext"] is not null)||
            graph["locals"] is JsonArray {Count:>0}||graph["edges"]!.AsArray().Count!=nodes.Length||
            graph["edges"]!.AsArray().Any(edge=>edge?["port"]?.ToString()!="next")||
            graph["edges"]!.AsArray().Select(edge=>edge?["from"]?.ToString()).Distinct().Count()!=nodes.Length)return [];
        var result=new List<Binding>();
        foreach(var node in nodes)
        {
            string id=node["id"]!.GetValue<string>();
            foreach(var arg in node["signature"]!["args"]!.AsArray().OfType<JsonObject>())
            {
                string name=arg["name"]!.GetValue<string>(),type=arg["type"]!.GetValue<string>();
                if(arg["mode"] is not null||!Primitive(type)||node["arguments"]?[name] is not JsonObject binding)continue;
                var target=new RevisionTarget(observed.ScopeId,"arg:"+id+":"+name);
                result.Add(new(target,null,name,type,JsonSerializer.SerializeToElement(binding),ValueNode:id,ArgumentPort:name));
            }
        }
        return result.ToArray();
    }
    internal static BlueprintInsertion? AdmitPrivateBindings(ObservedBlueprint observed,string graphPath,NominalTypeCatalog? nominal=null)
    {
        if(PrivateBindings(observed).Length==0)return null;
        return new BlueprintInsertion(null,[],[],observed,DeclarationInventory.DirectoryPart(graphPath),nominal,true);
    }
    internal static BlueprintInsertion? AdmitPrivateStructure(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved,NominalTypeCatalog? nominal=null)
    {
        if(!observed.ScopedProviderProof||observed.ScopedCopySourceKind!="blueprint")
            return AdmitPrivateBindings(observed,graphPath,nominal);
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var nodes=BlueprintTree.Nodes(graph).ToArray();
        // Only known serial frames with the original signature and exact
        // call import set. No private method-context/branch/async/alias
        // rewriting, guessed dependencies, or arbitrary graph replacement.
        bool Serial(JsonObject frame)
        {
            if(frame["locals"] is JsonArray {Count:>0}||
                frame["exits"] is not JsonObject {Count:1} exits||!exits.ContainsKey("return"))return false;
            var rows=frame["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
            var links=frame["edges"]!.AsArray().OfType<JsonObject>().ToArray();
            if(rows.Length==0||links.Length!=rows.Length||
                rows.Any(node=>node["control"]?.ToString()!="next"||node["kind"]?.ToString() is not ("code" or "call" or "graph")||node["implementationContext"] is not null)||
                links.Any(edge=>edge["port"]?.ToString()!="next")||links.Select(edge=>edge["from"]?.ToString()).Distinct().Count()!=rows.Length)return false;
            var next=links.ToDictionary(edge=>edge["from"]!.ToString(),edge=>edge["to"]!.ToString(),StringComparer.Ordinal);
            string at=frame["entry"]!.ToString();var visited=new HashSet<string>(StringComparer.Ordinal);
            while(next.TryGetValue(at,out var to)&&visited.Add(at))at=to;
            return at=="exit:return"&&visited.Count==rows.Length&&rows.Where(row=>row["kind"]?.ToString()=="graph").All(row=>Serial(row["graph"]!.AsObject()));
        }
        if(nodes.Length is <1 or >32||!Serial(graph))return AdmitPrivateBindings(observed,graphPath,nominal);
        var dir=DeclarationInventory.DirectoryPart(graphPath);
        var result=new BlueprintInsertion(null,[],[],observed,dir,nominal,true);
        result.PrivateStructure=true;
        foreach(var node in nodes.Where(entry=>entry.Node["kind"]?.ToString()=="graph"))result.fixedPrivateCompounds.Add(node.Key);
        foreach(var node in nodes.Where(entry=>entry.Node["kind"]?.ToString()=="call"))result.privateCalls.Add(node.Node["feature"]!.ToString());
        // Existing independently copied void cells/compounds are eligible
        // only after a native proof of their original exact reconnection.
        // Their owned code records remain in the receipt on removal.
        foreach(var cell in PrivateOriginalCells(observed,graph,result.fixedPrivateCompounds))
        {
            try
            {
                var candidate=graph.DeepClone().AsObject();RemoveOrdinary(GraphAt(candidate,cell.Parent),cell);
                _=observed.Lower(candidate);
                result.cells.Add(cell.Presence,cell);result.cellsBySource.Add(cell.Source,cell);
            }
            catch(Exception error)when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){}
        }
        foreach(string parent in result.fixedPrivateCompounds.Order(StringComparer.Ordinal).Prepend(""))
        {
            var frame=GraphAt(graph,parent);
            foreach(var edge in frame["edges"]!.AsArray().OfType<JsonObject>())
            {
                string from=edge["from"]!.ToString(),to=edge["to"]!.ToString();
                result.edges.Add((parent,from,to));
                var candidate=MakeSlot(observed.ScopeId,dir,from,to,parent);
                if(result.ProveSlot(graph,candidate,[],path=>reserved(path)||result.ordered.Any(slot=>slot.Path.Equals(path,StringComparison.OrdinalIgnoreCase))) is { } admitted)
                    result.AddSlot(admitted);
            }
        }
        if(result.ordered.Count==0&&result.cells.Count==0)return AdmitPrivateBindings(observed,graphPath,nominal);
        return result;
    }
    internal bool PrivateOwns(RevisionTarget target)=>PrivateStructure&&target.ObjectId==observed.ScopeId&&
        (slots.ContainsKey(target)||cells.ContainsKey(target)||cellsBySource.ContainsKey(target)||initialChildren.ContainsKey(target)||bindings.ContainsKey(target)||target==Relocation.Target||Relocation.CopyCandidate(target));
    internal IEnumerable<RevisionTarget> PrivateLifecycleTargets()=>!PrivateStructure?[]:
        slots.Keys.Concat(cells.Values.Where(cell=>cell.Inserted is null).Select(cell=>cell.Presence))
            .Concat(active.SelectMany(slot=>(slot.IsKindValue?Array.Empty<SourceRecord>():slot.Records).Select(record=>record.Target).Append(PresenceTarget(slot))))
            .Concat(bindings.Keys).Append(Relocation.Target).Concat(Relocation.Copies.Select(record=>record.Target)).Distinct();
    // Missing records are never treated as virtual: only unconfirmed
    // edge commands, presence defaults, and native binding defaults are.
    internal bool PrivateVirtual(RevisionTarget target)=>PrivateStructure&&
        (bindings.ContainsKey(target)||cells.ContainsKey(target)||target==Relocation.Target||slots.ContainsKey(target)&&!active.Any(slot=>slot.Target==target));
    static IEnumerable<Cell> PrivateOriginalCells(ObservedBlueprint observed,JsonObject root,IEnumerable<string> compounds)
    {
        foreach(string parent in compounds.Order(StringComparer.Ordinal).Prepend(""))
        {
            var frame=GraphAt(root,parent);
            var nodes=frame["nodes"]!.AsArray().OfType<JsonObject>().ToArray();
            var edges=frame["edges"]!.AsArray();
            var referenced=new HashSet<string>(StringComparer.Ordinal);var occupied=new HashSet<string>(StringComparer.Ordinal);
            void References(JsonNode? value)
            {
                if(value is JsonObject obj)
                {
                    if(obj["node"] is JsonValue link&&link.TryGetValue<string>(out var id))referenced.Add(id);
                    foreach(var pair in obj)References(pair.Value);
                }
                else if(value is JsonArray list)foreach(var child in list)References(child);
            }
            foreach(var node in nodes)References(node["arguments"]);
            References(frame["exits"]);
            foreach(var node in nodes)
            {
                string name=node["id"]!.ToString(),key=Qualified(parent,name);bool compound=node["kind"]?.ToString()=="graph";
                if(!compound&&node["kind"]?.ToString()!="code"||node["control"]?.ToString()!="next"||
                    node["signature"] is not JsonObject signature||signature["return"]?.ToString()!="void"||
                    signature["args"] is not JsonArray {Count:0}||node["arguments"] is not JsonObject {Count:0}||
                    node["implementationContext"] is not null||frame["entry"]?.ToString()==name||referenced.Contains(name)||
                    !compound&&!observed.Sources.ContainsKey(key)||
                    compound&&!observed.Sources.Keys.Any(source=>source.StartsWith(key+"/",StringComparison.Ordinal)))continue;
                var incoming=edges.Where(edge=>edge?["to"]?.ToString()==name).ToArray();
                var outgoing=edges.Where(edge=>edge?["from"]?.ToString()==name).ToArray();
                if(incoming is not [var before]||outgoing is not [var after]||
                    before?["port"]?.ToString()!="next"||after?["port"]?.ToString()!="next")continue;
                string from=before!["from"]!.ToString(),to=after!["to"]!.ToString();
                if(occupied.Contains(from)||occupied.Contains(to))continue;
                occupied.Add(name);
                yield return new(new(observed.ScopeId,"cell:presence:"+key),new(observed.ScopeId,"node:"+key),key,null,from,to,parent,compound);
            }
        }
    }
    // Route graphs keep their original editor. Only add the lexical
    // operation to a captured body with a straight main execution lane.
    public static BlueprintInsertion? AdmitSequences(ObservedBlueprint observed,string path)
    {
        if(observed.ScopedNativeProof||observed.ScopedProviderProof||observed.Cell.Length!=0)return null;
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        if(graph["profile"]?.ToString() is not (BlueprintAsync.Profile or FeatureBlueprint.MethodsProfile or FeatureBlueprint.SwitchProfile)&&
            !observed.IsPropertyGraph&&observed.ReceiverBindings is null&&!observed.ImportedCalls)return null;
        if(graph["nodes"]!.AsArray().Count is <2 or >48||graph["nodes"]!.AsArray().Count(n=>n?["branchOwner"]==null)<2||
           graph["edges"]!.AsArray().Any(e=>e?["port"]?.ToString() is not ("next" or "completion" or "true" or "false")))return null;
        return new(null,[],[],observed,DeclarationInventory.DirectoryPart(path).Replace('\\','/'),copiedBindingsOnly:true,sequencesOnly:true);
    }
    public static BlueprintInsertion AdmitPlain(ObservedBlueprint observed,string graphPath,Func<string,bool> reserved,NominalTypeCatalog? nominal=null)
    {
        string dir=DeclarationInventory.DirectoryPart(graphPath).Replace('\\','/');
        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
        var result=new BlueprintInsertion(null,[],[],observed,dir,nominal);
        foreach(var edge in graph["edges"]!.AsArray().OfType<JsonObject>())
        {
            var candidate=MakeSlot(observed.ScopeId,dir,edge["from"]!.GetValue<string>(),edge["to"]!.GetValue<string>());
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
            ["propertyContracts"]=observed.NativePropertyContracts?.DeepClone(),["featureContracts"]=observed.Contracts(graph),["implementationContext"]=FeatureBlueprint.ImplementationContext(implementation),
            ["bodyTarget"]=observed.BodyTarget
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
            if(get(new(observed.ScopeId,"node:"+row.Key)) is { } value)
                result[row.Key]=DirectNodeSave.ReplaceSource(row.Value,value.Value.GetString()!);
        foreach(var slot in active)foreach(var record in slot.Records)
            result.Add(record.Key,record.Record(slot.RecordText(record,key=>get(key)!)));
        return result;
    }
    public bool RelocationStructural(RevisionTarget target)=>target==serialGroup||slots.ContainsKey(target)||cells.ContainsKey(target)||
        bindings.ContainsKey(target)||IsLocalCreation(target)||IsLocalMetadata(target)||
        compound is not null&&target==new RevisionTarget(compound.ObjectId,compound.TargetCell);
    public RevisionTarget[] RelocationDependencies(RevisionJournal journal)=>
        observed.Sources.Keys.Select(key=>new RevisionTarget(observed.ScopeId,"node:"+key))
            .Concat(active.SelectMany(slot=>slot.Records).Select(record=>record.Target))
            .Concat(Relocation.Copies.Select(record=>record.Target))
            .Where(journal.Contains)
            .Concat(ordered.Where(slot=>!journal.Contains(slot.Target)).Select(slot=>slot.Target))
            .Concat(VisibleCells(observed.ScopeId,journal).Select(cell=>cell.Presence))
            .Concat(bindings.Keys).Concat(LocalMetadata())
            .Concat(serialGroup is null?[]:[serialGroup])
            .Concat(compound is null?[]:[new RevisionTarget(compound.ObjectId,compound.TargetCell)]).Distinct().ToArray();
    public bool SupportsRelocation=>!copiedBindingsOnly||PrivateStructure||Relocation.SequencesOnly;
    public bool RelocationAllowed(RevisionJournal journal)=>SupportsRelocation&&!HasDocumentCalls&&RelocationDependencies(journal).Length<=64;
    public RevisionValue RelocationValue(RevisionJournal journal)=>journal.Contains(Relocation.Target)?journal.Get(Relocation.Target):new(0,JsonSerializer.SerializeToElement("$unconnected"));
    public string[] RelocationChoices(RevisionJournal journal)=>RelocationAllowed(journal)?Relocation.Choices(key=>journal.Contains(key)?journal.Get(key):null):[RelocationValue(journal).Value.GetString()!];
    ObservedBlueprint Verifier(IEnumerable<Slot> inserted)
    {
        var records=new Dictionary<string,byte[]>(observed.Sources,StringComparer.Ordinal);
        foreach(var slot in inserted)foreach(var record in slot.Records)records.Add(record.Key,record.Record(slot.Local?.ProofBody??slot.KindConstant?.Body??(slot.Branch&&record.Node=="condition"?"return false;":"return;")));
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
        var before=edges.Single(edge=>edge?["from"]?.ToString()==cell.From&&edge?["to"]?.ToString()==cell.LocalName)!;
        var after=edges.Single(edge=>edge?["from"]?.ToString()==cell.LocalName&&edge?["to"]?.ToString()==cell.To)!;
        before["to"]=cell.To;edges.Remove(after);
        nodes.Remove(nodes.Single(node=>node?["id"]?.ToString()==cell.LocalName));
    }
    static JsonObject CodeNode(string name,string file)=>new()
    {
        ["id"]=name,["kind"]="code",["control"]="next",["intent"]="Inserted code cell",
        ["implementation"]=file,["signature"]=new JsonObject{["args"]=new JsonArray(),["return"]="void"},["arguments"]=new JsonObject()
    };
    // Admission and replay must publish exactly the same qualified edges.
    // The boolean dispatch ports themselves stay owned by the condition.
    static IEnumerable<(string Parent,string From,string To)> InsertedEdges(Slot slot)
    {
        yield return (slot.Parent,slot.From,slot.Name);
        yield return (slot.Parent,slot.Name,slot.To);
        if(!slot.IsCompound)yield break;
        if(slot.Branch)
        {
            yield return (slot.Key,"yes","exit:return");
            yield return (slot.Key,"no","exit:return");
        }
        else
        {
            yield return (slot.Key,"first","second");
            yield return (slot.Key,"second","exit:return");
        }
    }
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
        JsonObject node=slot.Local?.Node.DeepClone().AsObject()??slot.Call?.DeepClone().AsObject()??slot.Set?.DeepClone().AsObject()??CodeNode(slot.Name,slot.File);
        if(slot.KindConstant is { } kind)
        {
            if(kind.Read is {} read){
                node["intent"]=read.Label;
                var ports=read.Ports().ToArray();
                node["signature"]=FeatureBlueprint.SignatureDocument(new(ports.Select(p=>p.Parameter).ToList(),kind.ClrType));
                var arguments=new JsonObject();
                foreach(var port in ports)arguments.Add(port.Parameter.Name,port.Binding);
                node["arguments"]=arguments;
                if(read.Op=="write")node["imports"]=new JsonArray(FeatureBlueprint.PropertySetter);
                if(read.Op is "live" or "follow")node["imports"]=new JsonArray(FeatureBlueprint.PropertyReader);
            }else{
                node["intent"]="Kind member "+kind.Id;
                node["signature"]=FeatureBlueprint.SignatureDocument(new([],kind.ClrType));
            }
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
    public long StructuralRevision(RevisionJournal journal)=>new[]{Relocation.Target}.Concat(slots.Keys).Concat(cells.Keys).Concat(bindings.Keys).Concat(retiredBindingTargets).Concat(LocalMetadata()).Concat(bindings.Values.Where(binding=>binding.LocalId is not null).Select(binding=>LocalCreation(binding.LocalId!))).Concat(serialGroup is null?[]:new[]{serialGroup})
        .Distinct().Where(journal.Contains).Sum(target=>journal.Get(target).Version);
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
    static string ParentOf(string key){int split=key.LastIndexOf('/');return split<0?"":key[..split];}
    Cell? OriginalCompound(string key)=>cellsBySource.GetValueOrDefault(new(observed.ScopeId,"node:"+key)) is {OriginalCompound:true} cell?cell:null;
    IEnumerable<RevisionTarget> OriginalSources(Cell cell)=>observed.Sources.Keys.Where(key=>key.StartsWith(cell.Name+"/",StringComparison.Ordinal))
        .Order(StringComparer.Ordinal).Select(key=>new RevisionTarget(observed.ScopeId,"node:"+key));
    bool ScopePresent(string scope,Func<RevisionTarget,RevisionValue?> get)=>
        Ancestors(scope).All(path=>fixedPrivateCompounds.Contains(path)?
            OriginalCompound(path) is not { } original||Present(original,get):
            compounds.TryGetValue(path,out var parent)&&get(PresenceTarget(parent))?.Value.GetBoolean()!=false);
    bool ParentPresent(Slot slot,Func<RevisionTarget,RevisionValue?> get)=>ScopePresent(slot.Parent,get);
    IEnumerable<RevisionTarget> ParentBasis(string scope)=>Ancestors(scope).Where(path=>!fixedPrivateCompounds.Contains(path)||OriginalCompound(path) is not null)
        .Select(path=>new RevisionTarget(observed.ScopeId,"cell:presence:"+path));
    IEnumerable<RevisionTarget> ParentBasis(Slot slot)=>ParentBasis(slot.Parent);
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
    // A branch has two successors and a shared exit. Walk *backwards*
    // from the consumer and stop at its arm's entry. Never infer dominance
    // from node order, or offer values across arms / through a join.
    static IEnumerable<JsonObject> SerialPrefix(JsonObject graph,string end,bool inclusive)
    {
        var nodes=graph["nodes"]!.AsArray().OfType<JsonObject>().ToDictionary(n=>n["id"]!.GetValue<string>(),StringComparer.Ordinal);
        var incoming=graph["edges"]!.AsArray().OfType<JsonObject>().ToLookup(e=>e["to"]!.GetValue<string>(),StringComparer.Ordinal);
        var path=new Stack<JsonObject>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        string entry=graph["entry"]!.GetValue<string>(),current=end;
        if(inclusive)path.Push(nodes[current]);
        while(current!=entry)
        {
            if(!seen.Add(current)||incoming[current].ToArray() is not [var edge])return [];
            current=edge["from"]!.GetValue<string>();
            if(!nodes.TryGetValue(current,out var producer))return [];
            if(edge["port"]?.ToString()!="next")
                return current==entry&&producer["control"]?.ToString()=="branch"&&edge["port"]?.ToString() is "true" or "false"?path:[];
            path.Push(producer);
        }
        return path;
    }
    string[] ComputePriorOutputs(Binding binding)
    {
        if(binding.LocalId is not null&&!binding.Alias)return [];
        var graph=GraphAt(expanded,binding.Owner?.Parent??"");
        return SerialPrefix(graph,binding.Owner?.Name??binding.ValueNode??"exit:return",false)
            .SelectMany(node=>NativeOutputs(node).Where(output=>output.Type==binding.ValueType)
                .Select(output=>OutputKey(node["id"]!.GetValue<string>(),output.Name))).ToArray();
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
        .Select(binding=>new LocalChoice(binding.LocalId!,binding.ValueType,binding.Alias&&(journal is null||!BindingValue(binding,journal).Value.TryGetProperty("constant",out _)))).ToArray();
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
    bool InScope(LocalChoice local,Binding consumer,RevisionJournal journal)
    {
        if(!local.Alias)return true;
        var source=BindingValue(bindings[new(observed.ScopeId,"$local-binding:"+local.Id)],journal).Value;
        return ReadOutputKey(source) is not {} key||PriorOutputs(consumer).Contains(key,StringComparer.Ordinal);
    }
    public BindingOption[] BindingOptions(Binding binding,RevisionJournal journal)
    {
        RevisionValue? Get(RevisionTarget target)=>journal.Contains(target)?journal.Get(target):null;
        if(binding.LocalId is not null&&!binding.Alias)return [new("constant","호출별 초기값")];
        return (Primitive(binding.ValueType)&&binding.Mode!="ref"&&(!binding.Alias||OutputLocal(binding))?new[]{new BindingOption("constant",binding.Alias?"저장 안 함 · 호출별 초기값":"상수")}:Array.Empty<BindingOption>())
            .Concat(binding.LocalId is null&&RootStorage(binding)?LocalChoices(journal).Where(local=>local.Type==binding.ValueType&&InScope(local,binding,journal))
                .Select(local=>new BindingOption("local:"+local.Id,"지역변수 · "+LocalLabel(local.Id))):[])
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
        if(node["signature"] is not JsonObject signature||node["iteration"] is JsonObject spec&&spec["carry"]==null)yield break;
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
        foreach(var node in SerialPrefix(graph,slot.From,true))
        {
            string current=node["id"]!.GetValue<string>();
            // Preserve the established insertion dependency boundary for
            // ordinary primitive returns: editing an already-created call
            // can bind these using PriorOutputs, but adding an unrelated
            // primitive call must not retroactively stale another slot's
            // proposal. Named out slots and nominal values are explicit
            // insertion inputs; mandatory original result storage is stable.
            foreach(var output in NativeOutputs(node).Where(output=>SupportsType(output.Type)&&
                (output.IsOut||!Primitive(output.Type)||SlotProducer(slot,current)?.Inserted?.KindConstant?.Read!=null||SlotProducer(slot,current) is null)))
                yield return new(OutputKey(current,output.Name),output.Type,Qualified(slot.Parent,current)+(output.Name=="return"?"":" · "+output.Name));
        }
    }
    Cell? SlotProducer(Slot slot,string name)=>cellsBySource.GetValueOrDefault(new(slot.Target.ObjectId,"node:"+Qualified(slot.Parent,OutputNode(name))));
    public SlotOutput[] SlotOutputs(Slot slot,RevisionJournal journal)=>PotentialOutputs(slot).Where(output=>
        SlotProducer(slot,output.Name) is not { } producer||Present(producer,key=>journal.Contains(key)?journal.Get(key):null)).ToArray();
    public RevisionTarget[] SlotGuards(Slot slot)=>(serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup})
        .Concat(ParentBasis(slot)).Concat(Endpoints(slot).Select(cell=>cell.Presence)).Distinct().ToArray();
    IEnumerable<RevisionTarget> SlotProducerGuards(Slot slot)=>PotentialOutputs(slot).Select(output=>SlotProducer(slot,output.Name))
        .OfType<Cell>().Select(cell=>cell.Presence);
    IEnumerable<RevisionTarget> PotentialInsertionDependents(Cell cell,Func<RevisionTarget,bool> contains)=>
        cell.Inserted is { } inserted&&(inserted.KindConstant is not null||inserted.Call is { } call&&NativeOutputs(call).Any(output=>(output.IsOut||!Primitive(output.Type))&&SupportsType(output.Type)))?
        ordered.Where(slot=>!contains(slot.Target)&&slot.Parent==inserted.Parent&&SlotProducerGuards(slot).Contains(cell.Presence))
            .Select(slot=>slot.Target):[];

    // Expressions change one existing binding. Its producer, presence and local
    // guards and the verifier for both expanded and visible graphs still apply.
    internal static bool SupportsExpression(Binding binding)=>binding.LocalId is null&&!binding.Alias&&
        binding.Mode is null&&Primitive(binding.ValueType);
    bool BindingValid(Binding binding,JsonElement value)=>
        ExactKeys(value,"binary")?SupportsExpression(binding)&&
            FunctionCreation.CallLayout.EvaluateShape(value,binding.ValueType,p=>BindingLeaf(binding,p),0,out _)
            :BindingLeaf(binding,value);
    static bool OutputLocal(Binding binding)=>binding.Alias&&binding.LocalId!=null&&ReadOutputKey(binding.Initial)!=null;
    bool BindingLeaf(Binding binding,JsonElement value)
    {
        if(binding.LocalId is not null&&!binding.Alias)return ConstantValid(binding.ValueType,value);
        if(OutputLocal(binding)&&ConstantValid(binding.ValueType,value))return true;
        if(ConstantValid(binding.ValueType,value))return binding.Mode!="ref"&&!binding.Alias&&
            (binding.Mode!="iteration"||value.GetProperty("constant").GetInt32() is >=0 and <=255)&&
            (binding.Name!="index"||binding.Owner?.KindConstant?.Read?.Op is not ("item" or "copy")||value.GetProperty("constant").GetInt32()>=0);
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
                if(LocalPresent(binding,get)){
                    if(get(LocalTitle(local)) is {} title)row!["name"]=title.Value.GetString();
                    // Keep the declaration, ID, readers and journal target.
                    // Native locals have exactly one of source or initial.
                    bool alias=binding.Alias&&value?["constant"]==null;
                    row!.AsObject().Remove(alias?"initial":"source");
                    row[alias?"source":"initial"]=value;
                }
                else graph["locals"]!.AsArray().Remove(row);
            }
            else if(binding.ValueNode is { } export)nodes[export]["arguments"]![binding.ArgumentPort??"value"]=value;
            else if(binding.Owner is null)graph["exits"]!["return"]=value;
            else if(nodes.TryGetValue(binding.Owner.Key,out var owner)){
                if(binding.Mode=="iteration")owner["iteration"]![binding.Name[1..]]=value;
                else owner["arguments"]![binding.Name]=value;
            }
        }
        return graph;
    }
    // Validate and lower the entire candidate in one frame, also on replay.
    internal bool VerifyBindingSet(RevisionChange[] edits,Func<RevisionTarget,RevisionValue?> get)
    {
        if(edits.Length is <1 or >8||edits.Length>1&&(PrivateStructure||observed.ScopedProviderProof||Relocation.Active))return false;
        var next=new Dictionary<RevisionTarget,RevisionValue>();
        foreach(var edit in edits){
            var key=edit.Target;
            if(!bindings.TryGetValue(key,out var binding)||!Available(key,get)||!Valid(key,edit.Value))return false;
            var before=get(key)??new RevisionValue(0,binding.Initial);
            if(edit.BaseVersion!=before.Version||JsonElement.DeepEquals(edit.Value,before.Value)||
                !next.TryAdd(key,new(edit.BaseVersion+1,edit.Value)))return false;
        }
        RevisionValue? Changed(RevisionTarget target)=>next.TryGetValue(target,out var value)?value:get(target);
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
        contains(slot.Target)?new[]{slot.Target,PresenceTarget(slot)}.Concat((slot.Generated?Array.Empty<RevisionTarget>():slot.Records.Select(record=>record.Target))).Concat(OwnBindings(slot).Select(binding=>binding.Target)):[slot.Target];
    public IReadOnlyList<RevisionTarget> Related(RevisionTarget target,Func<RevisionTarget,bool> contains)
    {
        if(target==serialGroup)return ordered.SelectMany(slot=>SlotFields(slot,contains))
            .Concat(bindings.Values.Where(binding=>binding.Owner is null&&ProducerGuards(binding).Any()).Select(binding=>binding.Target)).Distinct().ToArray();
        if(TitleId(target) is {} title)return [LocalPresence(title)];
        if(IsLocalPresence(target)&&LocalForPresence(target) is { } local)
            return new[]{local.Target,LocalTitle(local.LocalId!)}.Concat(bindings.Values.Where(other=>other.LocalId is null&&RootStorage(other)&&other.ValueType==local.ValueType).Select(other=>other.Target))
                .Concat(ProducerGuards(local)).Distinct().ToArray();
        if(bindings.TryGetValue(target,out var binding))
            return BindingGuards(binding).Concat(binding.Owner is {IsCall:true} or {KindConstant.Read:not null}?new[]{binding.Owner.Target}:[]).Concat(binding.Owner is null&&serialGroup is not null&&ProducerGuards(binding).Any()?new[]{serialGroup}:[])
                .Concat(ProducerGuards(binding)).Concat(LocalGuards(binding)).Concat(LocalUsers(binding)).Distinct().ToArray();
        var group=serialGroup is null?Array.Empty<RevisionTarget>():new[]{serialGroup};
        if(slots.TryGetValue(target,out var slot))
            return SlotGuards(slot).Concat(slot.IsCall||slot.Local!=null?OwnBindings(slot).Select(b=>b.Target).Append(PresenceTarget(slot)):[]).Concat(SlotProducerGuards(slot)).Concat(slot.Parent.Length==0?bindings.Values.Where(local=>local.LocalId is not null).SelectMany(local=>new[]{local.Target,LocalPresence(local.LocalId!)}):[]).Distinct().ToArray();
        if(cells.TryGetValue(target,out var cell))
        {
            var own=cell.Inserted;
            if(cell.OriginalCompound)
                return ParentBasis(cell.Parent).Concat(OriginalSources(cell)).Concat(Incident(cell,contains))
                    .Concat(cells.Values.Where(child=>child.Inserted is null&&child.Name.StartsWith(cell.Name+"/",StringComparison.Ordinal)).Select(child=>child.Presence))
                    .Concat(ordered.Where(slot=>slot.Parent==cell.Name||slot.Parent.StartsWith(cell.Name+"/",StringComparison.Ordinal)).SelectMany(slot=>SlotFields(slot,contains))).Distinct().ToArray();
            if(own?.IsCompound==true)
                return group.Concat(ParentBasis(own)).Concat(own.Records.Select(record=>record.Target)).Concat(Incident(cell,contains))
                    .Concat(ordered.Where(child=>Descendant(child,own)).SelectMany(child=>SlotFields(child,contains))).Distinct().ToArray();
            return group.Concat(own is null?ParentBasis(cell.Parent):ParentBasis(own)).Concat((own?.IsCall==true||own?.IsSet==true||own?.Local!=null||own?.KindConstant?.Read!=null)?OwnBindings(own).Select(binding=>binding.Target):own?.IsKindValue==true?[]:new[]{cell.Source})
                .Concat(PotentialDependents(cell)).Concat(PotentialInsertionDependents(cell,contains)).Concat(Incident(cell,contains)).Distinct().ToArray();
        }
        if(cellsBySource.TryGetValue(target,out cell))
            return group.Concat(cell.Inserted is null?ParentBasis(cell.Parent):ParentBasis(cell.Inserted)).Append(cell.Presence).Distinct().ToArray();
        if(initialChildren.TryGetValue(target,out var root)&&compounds.ContainsKey(root.Key))
            return group.Concat(ParentBasis(root)).Append(PresenceTarget(root)).Distinct().ToArray();
        if(PrivateStructure&&target.FieldId.StartsWith("node:",StringComparison.Ordinal)&&observed.Sources.ContainsKey(target.FieldId[5..]))
            return ParentBasis(ParentOf(target.FieldId[5..])).ToArray();
        return [];
    }
    bool Available(RevisionTarget target,Func<RevisionTarget,RevisionValue?> get,bool replay=false)
    {
        bool Has(RevisionTarget key)=>get(key) is not null;
        if(target==Relocation.Target)return SupportsRelocation;
        if(Relocation.IsCopy(target))return Relocation.CopyVisible(target);
        if(Relocation.Active&&RelocationStructural(target))return false;
        if(target==serialGroup)return HasPresentCell(get);
        if(IsLocalCreation(target))return LocalName(target) is { } name&&expanded["locals"]?.AsArray().Any(row=>row?["id"]?.ToString()==name)!=true&&!Has(target);
        if(TitleId(target) is {} title)return get(LocalPresence(title))?.Value.GetBoolean()!=false;
        if(IsLocalPresence(target))return true;
        if(bindings.TryGetValue(target,out var binding))return LocalPresent(binding,get)&&(binding.Owner is null||
            GroupPresent(get)&&ParentPresent(binding.Owner,get)&&get(PresenceTarget(binding.Owner))?.Value.GetBoolean()!=false);
        if(slots.TryGetValue(target,out var slot))
        {
            if(slot.IsCall||slot.Local!=null)return get(target) is { } saved&&CanRelink(slot,saved.Value)&&GroupPresent(get)&&
                ParentPresent(slot,get)&&get(PresenceTarget(slot))?.Value.GetBoolean()!=false;
            if(!GroupPresent(get)||!ParentPresent(slot,get)||Has(target)||nodeCount>=256||!edges.Contains((slot.Parent,slot.From,slot.To)))return false;
            bool legacyTail=replay&&serial is not null&&slot.Parent.Length==0&&slot.To=="exit:return";
            return legacyTail||Endpoints(slot).All(cell=>Present(cell,get));
        }
        if(cells.TryGetValue(target,out var cell))
            return cell.Inserted?.Local?.Retired!=true&&GroupPresent(get)&&ScopePresent(cell.Inserted?.Parent??cell.Parent,get)&&Exists(cell,Has)&&
                (cell.OriginalCompound?OriginalSources(cell).All(Has):cell.Inserted?.IsSet==true||cell.Inserted?.IsCall==true||cell.Inserted?.Generated==true?true:cell.Inserted?.IsCompound==true?cell.Inserted.Records.All(record=>Has(record.Target)):Has(cell.Source))&&
                (cell.Inserted is not null||Incident(cell,Has).All(key=>!Has(key)));
        if(cellsBySource.TryGetValue(target,out cell))
            return GroupPresent(get)&&ScopePresent(cell.Inserted?.Parent??cell.Parent,get)&&Exists(cell,Has)&&Present(cell,get)&&
                !cell.IsCompound&&cell.Inserted?.IsCall!=true&&cell.Inserted?.IsSet!=true&&cell.Inserted?.Generated!=true;
        if(initialChildren.TryGetValue(target,out var parent))
            return GroupPresent(get)&&compounds.ContainsKey(parent.Key)&&ParentPresent(parent,get)&&Has(target)&&get(PresenceTarget(parent))?.Value.GetBoolean()!=false;
        if(PrivateStructure&&target.FieldId.StartsWith("node:",StringComparison.Ordinal)&&observed.Sources.ContainsKey(target.FieldId[5..]))
            return ScopePresent(ParentOf(target.FieldId[5..]),get);
        return true;
    }
    public bool Available(RevisionTarget target,RevisionJournal journal)=>Available(target,key=>journal.Contains(key)?journal.Get(key):null);
    static bool Primitive(string type)=>type is "int" or "bool" or "string";
    bool Nominal(string type)=>nominal?.SupportsBinding(type)==true;
    // Additional CLR shapes are connections, never arbitrary literal text.
    static bool BuiltinWire(string type)=>Primitive(type)||type is "long" or "float" or "double" or
        "int[]" or "bool[]" or "string[]" or "long[]" or "float[]" or "double[]";
    internal bool SupportsType(string type)=>BuiltinWire(type)||Nominal(type);
    internal string? TypeOwner(string type)=>nominal?.TypeOwner(type);
    public static bool EligibleCall(Element feature,NominalTypeCatalog? catalog=null)=>
        feature.Kind=="function"&&feature.Parent is null&&feature.Signature is { } signature&&
        signature.Args.Count<=4&&signature.Args.All(arg=>Primitive(arg.Type)||arg.Mode is null&&(BuiltinWire(arg.Type)||catalog?.SupportsBinding(arg.Type)==true&&catalog.Accessible(arg.Type,feature.Id)))&&
        (BuiltinWire(signature.Return)||signature.Return=="void"||catalog?.SupportsBinding(signature.Return)==true&&catalog.Accessible(signature.Return,feature.Id))&&!BlueprintAsync.Has(feature)&&!BlueprintExecutionBranches.Has(feature)&&
        feature.Provides.Count==1&&feature.Provides.ContainsKey(feature.Id);
    public sealed record CallParameter(string Name,string Type,string? Owner=null,string? Mode=null);
    public sealed record CallChoice(string Id,CallParameter[] Inputs,string Returns,string? ReturnOwner=null,string? Signature=null,CallParameter[]? Outputs=null,bool Forward=false);
    bool SupportsForward=>FeatureBlueprint.SupportsMethods(expanded["profile"]?.ToString())&&expanded["profile"]?.ToString()!=BlueprintAsync.Profile;
    public CallChoice? CallChoiceFor(string id,Func<string,bool> permit)
    {
        if(observed.VariantProof&&!observed.SharedVariant||!PrivateCall(id)||!permit(id)||observed.CallContracts?.TryGetValue(id,out var source)!=true||
            id==new Parser(observed.FeatureSource,"<caller>").ParseElement().Id||
            new Parser(source!,"<callee>").ParseElement().Signature is not { } signature||
            !signature.Args.All(arg=>arg.Mode is null||SupportsModes(arg.Mode))||
            !signature.Args.Select(arg=>arg.Type).Append(signature.Return).All(type=>nominal?.TypeOwner(type) is not { } owner||permit(owner)))return null;
        return new CallChoice(id,signature.Args.Where(arg=>!arg.IsOut).Select(arg=>new CallParameter(arg.Name,arg.Type,nominal?.TypeOwner(arg.Type),arg.Mode)).ToArray(),signature.Return,nominal?.TypeOwner(signature.Return),
            Outputs:FeatureBlueprint.FeatureOutputs(signature).Select(arg=>new CallParameter(arg.Name,arg.Type,nominal?.TypeOwner(arg.Type),arg.Mode)).ToArray(),Forward:SupportsForward);
    }
    public CallChoice[] CallChoices(Func<string,bool> permit)=>observed.VariantProof&&!observed.SharedVariant?[]:
        observed.CallContracts?.Keys.Order(StringComparer.Ordinal).Select(id=>CallChoiceFor(id,permit)).OfType<CallChoice>().ToArray()??[];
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
    internal static bool AuthoredAfter(JsonElement value)=>IsCallValue(value)&&value.TryGetProperty("after",out _);
    JsonObject? CallNode(Slot slot,JsonElement value)
    {
        if(observed.VariantProof&&!observed.SharedVariant||!IsCallValue(value)||!(ExactKeys(value,"kind","feature","arguments")||ExactKeys(value,"kind","feature","arguments","signature")||
            ExactKeys(value,"kind","feature","arguments","forward")||ExactKeys(value,"kind","feature","arguments","signature","forward")||
            ExactKeys(value,"kind","feature","arguments","signature","forward","after"))||value.GetProperty("feature").ValueKind!=JsonValueKind.String||
            observed.CallContracts is null||!PrivateCall(value.GetProperty("feature").GetString()!)||!observed.CallContracts.TryGetValue(value.GetProperty("feature").GetString()!,out var source))return null;
        var feature=new Parser(source!,"<callee>").ParseElement();
        if(feature.Id==new Parser(observed.FeatureSource,"<caller>").ParseElement().Id||!EligibleCall(feature,nominal))return null;
        var signature=feature.Signature!;
        bool forward=value.TryGetProperty("forward",out var wrapper);
        if(forward&&(!SupportsForward||wrapper.ValueKind!=JsonValueKind.True))return null;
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
        var node=new JsonObject
        {
            ["id"]=slot.Name,["kind"]="call",["control"]="next",["intent"]="Call "+feature.Id,["feature"]=feature.Id,
            ["signature"]=FeatureBlueprint.SignatureDocument(signature),["arguments"]=bindings
        };
        if(forward)
        {
            // Ordinary insertion retains the native default. Only an
            // exact confirmed contract-migration receipt can supply an
            // explicitly re-applied bounded After body/helper region.
            JsonObject prepared;
            if(value.TryGetProperty("after",out var authored))
            {
                if(!ExactKeys(authored,"source","helpers")||authored.GetProperty("source").ValueKind!=JsonValueKind.String||
                    authored.GetProperty("helpers").ValueKind!=JsonValueKind.String||
                    !ClosedContractProof.ExplicitAfterBody(feature,authored.GetProperty("source").GetString()!,authored.GetProperty("helpers").GetString()!))return null;
                prepared=BlueprintCallAfter.Prepare(feature,source:authored.GetProperty("source").GetString(),helpers:authored.GetProperty("helpers").GetString()!);
            }
            else prepared=BlueprintCallAfter.Prepare(feature);
            node["postCall"]=new JsonObject{["contractHash"]=prepared["contractHash"]!.DeepClone(),
                ["source"]=prepared["source"]!.DeepClone(),["helpers"]=prepared["helpers"]!.DeepClone()};
        }
        return node;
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
    KindValue? ReadKind(Slot slot,JsonElement value)
    {
        if(IsFieldRead(value))return ReadField(slot,value);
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
            if(kind.Read?.Repeat is {} repeat)
                return slot with {Call=repeat.Node(slot.Name,kind.Read)};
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
    bool PrivateOriginalLeaf(RevisionTarget target)=>PrivateStructure&&target.ObjectId==observed.ScopeId&&target.FieldId.StartsWith("node:",StringComparison.Ordinal)&&observed.Sources.ContainsKey(target.FieldId[5..]);
    public bool Valid(RevisionTarget target,JsonElement value)=>target==Relocation.Target||Relocation.CopyCandidate(target)?Relocation.Valid(target,value):
        IsLocalCreation(target)?LocalDeclaration(target,value) is not null:
        TitleId(target)!=null?value.ValueKind==JsonValueKind.String:
        IsLocalPresence(target)?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        bindings.TryGetValue(target,out var binding)?BindingValid(binding,value):
        (target==serialGroup||cells.ContainsKey(target))?value.ValueKind is JsonValueKind.True or JsonValueKind.False:
        slots.TryGetValue(target,out var slot)?value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!)||
            LocalShape(value)||slot.AllowsCompound&&CompoundText(value) is not null||CallNode(slot,value) is not null||SetNode(slot,value) is not null||ReadKind(slot,value) is not null:
        (cellsBySource.ContainsKey(target)||initialChildren.ContainsKey(target)||PrivateOriginalLeaf(target))&&value.ValueKind==JsonValueKind.String&&AuthoredSourceTarget.Valid(value.GetString()!);
    public RevisionChange[]? Plan(RevisionTarget target,JsonElement value,RevisionJournal journal,Func<string,bool> reserved)
    {
        if(!Valid(target,value)||!Available(target,journal)||AuthoredAfter(value))return null;
        if(target==Relocation.Target)return RelocationAllowed(journal)?Relocation.Plan(value,key=>journal.Contains(key)?journal.Get(key):null,reserved):null;
        RevisionValue? Get(RevisionTarget key)=>journal.Contains(key)?journal.Get(key):null;
        if(IsLocalCreation(target))return LocalDeclaration(target,value) is { } declaration&&
            UniqueTitle(LocalName(target)!,value.GetProperty("name").GetString()!,Get)&&VerifyLocalCreation(declaration,Get)?[new(target,0,value)]:null;
        if(TitleId(target) is {} title)return RenameAllowed(title,value.GetString()!,Get)?
            [new(target,MetadataValue(target,journal).Version,value)]:null;
        if(IsLocalPresence(target))
        {
            if(value.GetBoolean()&&LocalForPresence(target)?.LocalId is {} id&&!UniqueTitle(id,LocalLabel(id),Get))return null;
            var prior=LocalPresenceValue(target,journal);var change=new RevisionChange(target,prior.Version,value);
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyLocalPresence(change,Get)?[change]:null;
        }
        if(bindings.TryGetValue(target,out var binding))
        {
            var prior=BindingValue(binding,journal);var change=new RevisionChange(target,prior.Version,value);
            return !JsonElement.DeepEquals(prior.Value,value)&&VerifyBindingSet([change],Get)?[change]:null;
        }
        if(target==serialGroup)
        {
            var prior=GroupValue(journal);
            var change=new RevisionChange(target,prior.Version,value);
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyPresenceChange(change,Get)?[change]:null;
        }
        if(slots.TryGetValue(target,out var slot))
        {
            if(LocalValue(value)||slot.Local!=null)
                return ResolveLocal(slot,value,Get)!=null?[new(target,Get(target)?.Version??0,value)]:null;
            if(slot.IsCall)
            {
                var change=new RevisionChange(target,journal.Get(target).Version,value);
                return PrepareRelink(slot,change,Get) is not null?[change]:null;
            }
            Slot? callVariant=null;
            if(ReadKind(slot,value) is { } kind){
                callVariant=ProveKind(slot,kind);
                if(callVariant==null)return null;
                if(!callVariant.IsCall)return [new(target,0,value)];
            }
            else if((CallNode(slot,value)??SetNode(slot,value)) is { } call)
                callVariant=call["kind"]?.ToString()=="set"?slot with {Set=call}:slot with {Call=call};
            if(callVariant!=null)
            {
                try
                {
                    var candidate=expanded.DeepClone().AsObject();Insert(candidate,callVariant);
                    VerifyGraph(candidate,active.Append(callVariant));
                    _=Verifier(active.Append(callVariant)).Lower(ProjectView(candidate,CompoundPresent(Get),Get,active.Append(callVariant)));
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
            if(RemoveLocalResult(cell,change,Get) is { } inverse)return inverse;
            return value.GetBoolean()!=prior.Value.GetBoolean()&&VerifyPresenceChange(change,Get)?[change]:null;
        }
        return null;
    }
    // An installed call keeps its node, edge, argument targets and consumers.
    // Relinking changes just the reference. Dynamic contract migrations and
    // forwarding bodies keep their own dedicated proof and journal paths.
    readonly Dictionary<RevisionTarget,string> priorFeature=new();
    (Guid Commit,CallMigration Migration,string Previous)? pendingRelink;
    internal string? PreviousFeature(RevisionTarget target)=>priorFeature.GetValueOrDefault(target);
    internal bool CanRelink(Slot slot,JsonElement value)=>slot.Local!=null&&LocalValue(value)||slot.IsCall&&!PrivateStructure&&!observed.ScopedProviderProof&&
        !observed.VariantProof&&slot.Call!["postCall"] is null&&IsCallValue(value)&&ExactKeys(value,"kind","feature","arguments");
    CallMigration? PrepareRelink(Slot slot,RevisionChange change,Func<RevisionTarget,RevisionValue?> get)
    {
        if(get(slot.Target) is not { } old||old.Version!=change.BaseVersion||!Available(slot.Target,get)||
            !CanRelink(slot,change.Value)||CallNode(slot,change.Value) is not { } call||
            old.Value.GetProperty("feature").GetString()==change.Value.GetProperty("feature").GetString()||
            !JsonElement.DeepEquals(old.Value.GetProperty("arguments"),change.Value.GetProperty("arguments"))||
            !JsonNode.DeepEquals(slot.Call!["signature"],call["signature"]))return null;
        var migration=PrepareCallMigration([change],get,null,relink:true);
        return migration is {Removed.Count:0}&&migration.Bindings.Count==OwnBindings(slot).Count()?migration:null;
    }
    internal sealed record CallMigration(JsonObject Graph,IReadOnlyDictionary<RevisionTarget,Slot> Slots,IReadOnlyDictionary<RevisionTarget,Binding> Bindings,IReadOnlyDictionary<RevisionTarget,Binding> Removed);
    internal Binding[] CallBindings(RevisionTarget marker)=>slots.TryGetValue(marker,out var slot)?OwnBindings(slot).ToArray():[];
    // Read only the exact installed binding index of the affected graph;
    // archived calls remain in the index and are verified on migration.
    internal Binding[] ReturnConsumers(RevisionTarget marker,Func<RevisionTarget,RevisionValue?> get)
    {
        if(!slots.TryGetValue(marker,out var slot)||!slot.IsCall)return [];
        return bindings.Values.Where(binding=>ReadOutputKey(get(binding.Target)?.Value??binding.Initial)==slot.Name&&
            Producer(binding,slot.Name)?.Presence==PresenceTarget(slot)).OrderBy(binding=>binding.Target.FieldId,StringComparer.Ordinal).ToArray();
    }
    internal JsonElement? ReturnCorrespondence(RevisionTarget marker,Binding binding,string output)
    {
        if(!slots.TryGetValue(marker,out var slot)||!slot.IsCall||slot.Call?["postCall"] is not null||
            binding.Mode is not null||binding.LocalId is not null||binding.ValueNode is not null||
            !NativeOutputs(slot.Call!).Any(pin=>pin.IsOut&&pin.Name==output&&pin.Type==binding.ValueType))return null;
        return JsonSerializer.SerializeToElement(new{node=slot.Name,output});
    }

    internal CallMigration? PrepareCallMigration(IEnumerable<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get,(string Old,string New)? rename,IReadOnlyDictionary<RevisionTarget,Binding>? restore=null,
        IReadOnlyDictionary<RevisionTarget,RevisionChange>? returnBindings=null,bool relink=false)
    {
        var before=new Dictionary<RevisionTarget,Binding>();
        var created=new List<RevisionTarget>();
        try
        {
            var candidate=expanded.DeepClone().AsObject();var replacement=new Dictionary<RevisionTarget,Slot>();
            var replacements=new Dictionary<RevisionTarget,Binding>();var removed=new Dictionary<RevisionTarget,Binding>();
            foreach(var change in changes)
            {
                if(!slots.TryGetValue(change.Target,out var slot)||!slot.IsCall||CallNode(slot,change.Value) is not { } call)return null;
                var updated=slot with{Call=call};
                replacement.Add(slot.Target,updated);
                var node=BlueprintTree.Nodes(candidate).Single(row=>row.Key==slot.Key).Node;
                if(relink)
                {
                    if(!JsonNode.DeepEquals(node["feature"],slot.Call!["feature"])||
                        !JsonNode.DeepEquals(node["signature"],call["signature"]))return null;
                    node["feature"]=call["feature"]!.DeepClone();
                    node["intent"]=call["intent"]!.DeepClone();
                }
                node["signature"]=call["signature"]!.DeepClone();
                node["arguments"]=call["arguments"]!.DeepClone();
                if((node["postCall"] is not null)!=(call["postCall"] is not null)||!JsonNode.DeepEquals(node["postCall"],slot.Call!["postCall"]))return null;
                if(call["postCall"] is { } forwarding)node["postCall"]=forwarding.DeepClone();
                foreach(var binding in OwnBindings(slot))
                {
                    string name=rename is { } names&&binding.Name==names.Old?names.New:binding.Name;
                    // The stable journal target is unchanged, even if the
                    // native parameter's display name has changed.
                    if(call["signature"]!["args"]!.AsArray().Any(arg=>arg!["name"]!.ToString()==name&&arg["type"]!.ToString()==binding.ValueType&&arg["mode"]?.ToString()==binding.Mode))
                        replacements.Add(binding.Target,binding with{Owner=updated,Name=name});
                    else removed.Add(binding.Target,binding);
                }
                foreach(var arg in call["signature"]!["args"]!.AsArray().Where(arg=>arg?["mode"]?.ToString()!="out"))
                {
                    string name=arg!["name"]!.ToString(),type=arg["type"]!.ToString();string? mode=arg["mode"]?.ToString();
                    if(replacements.Values.Any(binding=>binding.Owner?.Key==slot.Key&&binding.Name==name))continue;
                    var archived=restore?.Values.SingleOrDefault(binding=>binding.Owner?.Target==slot.Target&&binding.Name==name&&binding.ValueType==type&&binding.Mode==mode);
                    var key=archived?.Target??new RevisionTarget(slot.Target.ObjectId,"arg:"+slot.Key+":"+name+":migration:"+checked(change.BaseVersion+1));
                    if(bindings.ContainsKey(key))return null;
                    replacements.Add(key,archived is null?new Binding(key,updated,name,type,JsonSerializer.SerializeToElement(call["arguments"]![name]),mode):archived with{Owner=updated});
                }
            }
            // All variants use the prospective binding mapping while lowering.
            // Restore the live mapping on every path, before durable append.
            foreach(var (key,binding) in removed){before.Add(key,binding);bindings.Remove(key);}
            foreach(var (key,binding) in replacements)
            {
                if(bindings.TryGetValue(key,out var prior))before.Add(key,prior);else created.Add(key);
                bindings[key]=binding;
            }
            var variants=active.Select(slot=>replacement.GetValueOrDefault(slot.Target,slot)).ToArray();
            var verifier=Verifier(variants);
            RevisionValue? Changed(RevisionTarget target)=>returnBindings?.TryGetValue(target,out var change)==true?new(change.BaseVersion+1,change.Value):get(target);
            _=verifier.Lower(ApplyBindings(candidate.DeepClone().AsObject(),Changed));
            if(compound is not null)_=verifier.Lower(ApplyBindings(WithoutOriginalCompound(variants),Changed));
            _=verifier.Lower(ProjectView(candidate,CompoundPresent(Changed),Changed,variants));
            return new(candidate,replacement,replacements,removed);
        }
        catch(Exception error) when(error is InvalidDataException or ArgumentException or InvalidOperationException or BuildError){return null;}
        finally{foreach(var target in created)bindings.Remove(target);foreach(var (target,binding) in before)bindings[target]=binding;}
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
        }
        foreach(var target in migration.Removed.Keys){bindings.Remove(target);retiredBindingTargets.Add(target);}
        foreach(var (target,binding) in migration.Bindings){bindings[target]=binding;retiredBindingTargets.Remove(target);}
        priorOutputIndex.Clear();dependentIndex.Clear();
    }
    internal IEnumerable<RevisionTarget> MigrationBindingDependencies(Binding binding)=>
        new[]{binding.Target}.Concat(BindingGuards(binding)).Concat(ProducerGuards(binding)).Concat(LocalGuards(binding));
    public RevisionTarget[] MigrationDependencies(RevisionTarget marker)
    {
        if(!slots.TryGetValue(marker,out var slot)||!slot.IsCall)return [];
        return [marker,PresenceTarget(slot),..ParentBasis(slot),..OwnBindings(slot).SelectMany(MigrationBindingDependencies),
            ..SlotProducerGuards(slot),..(slot.Parent.Length==0?bindings.Values.Where(local=>local.LocalId is not null).SelectMany(local=>new[]{local.Target,LocalPresence(local.LocalId!)}):[]),
            ..PotentialDependents(cells[PresenceTarget(slot)]).SelectMany(key=>MigrationBindingDependencies(bindings[key]))];
    }
    public bool ValidateCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state,Func<string,bool> reserved)
    {
        prepared=null;preparedLocal=null;pendingRelink=null;pendingDocumentLink=null;
        RevisionValue? Get(RevisionTarget target)=>state.TryGetValue(target,out var value)?value:null;
        if(commit.Changes.Any(change=>change.Target==Relocation.Target))return SupportsRelocation&&Relocation.ValidateCommit(commit,Get,reserved);
        if(commit.Changes.Any(change=>Relocation.CopyCandidate(change.Target)&&!observed.Sources.ContainsKey(change.Target.FieldId[5..])&&!active.SelectMany(slot=>slot.Records).Any(record=>record.Target==change.Target)&&(!Relocation.IsCopy(change.Target)||!Relocation.CopyVisible(change.Target))))return false;
        if(Relocation.Active&&commit.Changes.Any(change=>RelocationStructural(change.Target)))return false;
        if(commit.Changes.Any(change=>IsLocalCreation(change.Target)||IsLocalMetadata(change.Target)))
        {
            if(commit.Changes is not [var change]||!Valid(change.Target,change.Value)||!Available(change.Target,Get))return false;
            if(TitleId(change.Target) is {} id)return RenameAllowed(id,change.Value.GetString()!,Get);
            if(IsLocalCreation(change.Target))
            {
                if(change.BaseVersion!=0||LocalDeclaration(change.Target,change.Value) is not { } declaration||!VerifyLocalCreation(declaration,Get))return false;
                preparedLocal=(commit.Id,declaration);return true;
            }
            return change.Value.GetBoolean()!=(Get(change.Target)?.Value.GetBoolean()??true)&&VerifyLocalPresence(change,Get);
        }
        // BlueprintScopeIndex has already proved the exact append or
        // inverse. Validate the graph against that same candidate catalog.
        var paired=commit.Changes is [_,var second]&&documentSignatures.Any(g=>g.Target==second.Target);
        if(paired&&cells.ContainsKey(commit.Changes[0].Target))return true;
        if(commit.Changes is [var presence,var output]&&cells.TryGetValue(presence.Target,out var localCell)&&localCell.Inserted?.Local!=null)
            return commit.WorkerOrigin is null&&RemoveLocalResult(localCell,presence,Get) is [_,var inverse]&&inverse.Target==output.Target&&
                inverse.BaseVersion==output.BaseVersion&&JsonElement.DeepEquals(inverse.Value,output.Value);
        var bound=commit.Changes.Where(change=>bindings.ContainsKey(change.Target)).ToArray();
        if(bound.Length!=0)
        {
            return bound.Length==commit.Changes.Length&&VerifyBindingSet(bound,Get);
        }
        if(serialGroup is not null&&commit.Changes.Any(change=>change.Target==serialGroup))
            return commit.Changes is [var grouped]&&grouped.Target==serialGroup&&Available(grouped.Target,Get)&&Valid(grouped.Target,grouped.Value)&&
                grouped.Value.GetBoolean()!=GroupPresent(Get)&&VerifyPresenceChange(grouped,Get);
        var markers=commit.Changes.Where(change=>slots.ContainsKey(change.Target)).ToArray();
        if(markers.Length!=0)
        {
            if(markers is [var localLink]&&slots[localLink.Target].Local is { } current)
            {
                var previous=slots[localLink.Target];
                if(commit.WorkerOrigin!=null||commit.Changes.Length!=1||!Available(localLink.Target,Get)||
                    ResolveLocal(previous,localLink.Value,Get) is not { } updated)return false;
                pendingDocumentLink=(commit.Id,updated,"$local:"+current.Id);return true;
            }
            if(markers is [var link]&&slots[link.Target] is {IsCall:true} installed)
            {
                if(commit.Changes.Length!=1||PrepareRelink(installed,link,Get) is not { } migration)return false;
                pendingRelink=(commit.Id,migration,installed.Call!["feature"]!.ToString());
                return true;
            }
            if(!(markers is [var marker]&&slots.TryGetValue(marker.Target,out var slot)&&Available(marker.Target,Get,replay:true)&&
                commit.Changes[0]==marker&&marker.BaseVersion==0&&!state.ContainsKey(marker.Target)&&Valid(marker.Target,marker.Value)&&!AuthoredAfter(marker.Value)))return false;
            try
            {
                if(LocalValue(marker.Value))
                {
                    RevisionValue? Candidate(RevisionTarget key)=>paired&&key==commit.Changes[1].Target?
                        new(commit.Changes[1].BaseVersion+1,commit.Changes[1].Value):Get(key);
                    if(commit.WorkerOrigin!=null||!paired&&commit.Changes.Length!=1||ResolveLocal(slot,marker.Value,Candidate) is not { } invocation)return false;
                    slot=invocation;
                }
                else if(ReadKind(slot,marker.Value) is { } kind)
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
                foreach(var edge in InsertedEdges(slot))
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
        return commit.Changes.All(change=>!cellsBySource.ContainsKey(change.Target)&&!initialChildren.ContainsKey(change.Target)&&!PrivateOriginalLeaf(change.Target)||
            state.ContainsKey(change.Target)&&Available(change.Target,Get)&&Valid(change.Target,change.Value));
    }
    public string[] ObserveApplied(RevisionCommit commit)
    {
        ObserveDocumentCall(commit);
        if(commit.Changes[0].Target==Relocation.Target)return Relocation.ObserveApplied(commit);
        if(commit.Changes is [var title]&&TitleId(title.Target) is {} id){
            expanded["locals"]!.AsArray().Single(row=>row!["id"]!.ToString()==id)!["name"]=title.Value.GetString();
            return [];
        }
        if(preparedLocal is { } local&&local.Commit==commit.Id)
        {preparedLocal=null;AddLocal(expanded,local.Declaration);InstallLocal(local.Declaration);priorOutputIndex.Clear();dependentIndex.Clear();return [];}
        if(pendingRelink is { } link&&link.Commit==commit.Id)
        {
            pendingRelink=null;
            ApplyCallMigration(link.Migration);
            priorFeature[commit.Changes[0].Target]=link.Previous;
            return [];
        }
        if(prepared is not { } accepted||accepted.Commit!=commit.Id)return [];
        prepared=null;expanded=accepted.Graph;priorOutputIndex.Clear();dependentIndex.Clear();active.Add(accepted.Slot);nodeCount+=accepted.Slot.IsCompound?accepted.Slot.Records.Length+1:1;
        var slot=accepted.Slot;
        edges.Remove((slot.Parent,slot.From,slot.To));
        edges.UnionWith(InsertedEdges(slot));
        if(slot.IsCompound||slot.IsCall||slot.Generated||slot.IsSet)
        {
            if(slot.IsCompound)compounds.Add(slot.Key,slot);
            slots[slot.Target]=slot;
            ordered[ordered.FindIndex(row=>row.Target==slot.Target)]=slot;
            var cell=cells[PresenceTarget(slot)] with {Inserted=slot};
            cells[cell.Presence]=cell;cellsBySource[cell.Source]=cell;
            if(slot.KindConstant?.Read is {} read){
                foreach(var (parameter,initial) in read.Ports()){
                    var source=new RevisionTarget(slot.Target.ObjectId,"arg:"+slot.Key+":"+parameter.Name);
                    bindings.Add(source,new(source,slot,parameter.Name,parameter.Type,JsonSerializer.SerializeToElement(initial)));
                }
            }
            if(slot.Call?["iteration"] is JsonObject spec)InstallIteration(slot,spec);
            if((slot.Call??slot.Set??slot.Local?.Node) is { } call)
                foreach(var arg in call["signature"]!["args"]!.AsArray())
                {
                    if(arg?["mode"]?.ToString()=="out")continue;
                    string name=arg!["name"]!.GetValue<string>(),type=arg["type"]!.GetValue<string>();
                    if(call["iteration"]!=null&&call["arguments"]![name] is JsonObject pin&&(pin.ContainsKey("index")||pin.ContainsKey("item")))continue;
                    var target=new RevisionTarget(slot.Target.ObjectId,"arg:"+slot.Key+":"+name);
                    bindings.Add(target,new(target,slot,name,type,JsonSerializer.SerializeToElement(call["arguments"]![name]),arg["mode"]?.ToString()));
                }
        }
        foreach(var next in accepted.Next)AddSlot(next);
        return accepted.Next.Select(next=>next.Path).Concat(slot.IsCompound?slot.Records.Select(record=>record.Path):[]).ToArray();
    }
    // Exact installed graph (including archived inserted nodes) used
    // only to admit new presentation targets after an accepted receipt.
    internal bool MatchesBase(JsonObject graph)=>JsonNode.DeepEquals(expanded,graph);
    internal JsonObject PresentationGraph()=>Relocation.CurrentPresentation()??expanded;
    internal JsonObject PresentationGraph(Func<RevisionTarget,RevisionValue?> get)=>
        Relocation.Active?Relocation.View(get):ProjectView(expanded,CompoundPresent(get),get);
    internal bool ContainsPresentationNode(string key,Func<RevisionTarget,RevisionValue?> get)=>
        BlueprintTree.Nodes(PresentationGraph(get)).Any(entry=>entry.Key==key);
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
        if(!PrivateStructure)
            foreach(var cell in cells.Values.Where(cell=>cell.Inserted is null&&!Present(cell,get)))RemoveOrdinary(graph,cell);
        foreach(var slot in active.Where(slot=>!Present(cellsBySource[slot.Source],get)).OrderByDescending(slot=>slot.Parent.Length))
        {
            var local=GraphAt(graph,slot.Parent);
            var edges=local["edges"]!.AsArray();
            string from=edges.Single(edge=>edge?["to"]?.ToString()==slot.Name)!["from"]!.GetValue<string>();
            string to=edges.Single(edge=>edge?["from"]?.ToString()==slot.Name)!["to"]!.GetValue<string>();
            RemoveOrdinary(local,new(new(slot.Target.ObjectId,"cell:presence:"+slot.Key),slot.Source,slot.Name,slot,from,to));
        }
        if(PrivateStructure)
            foreach(var cell in cells.Values.Where(cell=>cell.Inserted is null&&!Present(cell,get)).OrderByDescending(cell=>cell.Parent.Length))
                RemoveOrdinary(GraphAt(graph,cell.Parent),cell);
        return ApplyBindings(graph,get);
    }
}
