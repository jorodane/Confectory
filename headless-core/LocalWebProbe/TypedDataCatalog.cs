using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// One admitted native top-level field is one journal target. JSON is only
// an exact text transport; a compound/array is replaced atomically at that
// field, not flattened into independent, index-unstable writes.
internal sealed class TypedDataCatalog
{
    public const string Type="typed-data",Prefix="$data:",DefaultPrefix="$default:";
    const int MaxText=16384;
    public sealed record Entry(RevisionTarget Target,string Field,SchemaField Contract,TargetProjectField Descriptor,
        bool CanInherit,string? Fallback,string? FallbackOrigin,bool IsDefault=false);
    readonly Registry registry;
    readonly Dictionary<RevisionTarget,Entry> entries=[];
    readonly Dictionary<string,List<Entry>> byOwner=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,JsonElement> latest=[],previous=[];
    readonly string[] targets;
    TypedDataCatalog(Registry registry)
    {this.registry=registry;targets=registry.Project.Targets.Keys.ToArray();}
    static RevisionTarget Key(string owner,string field)=>new(owner,Prefix+field);
    public Entry? Find(RevisionTarget target)=>entries.GetValueOrDefault(target);
    // Schema-derived visual metadata has a finite recursion/size budget.
    // The transport and server validator remain authoritative, even for
    // recursive or exceptionally large contracts that use raw text instead.
    public sealed record VisualContract(string Kind,string Type,string Cardinality,Dictionary<string,VisualContract>? Members);
    public VisualContract? Visual(Entry entry)
    {
        int budget=256;
        VisualContract? Read(SchemaField field,int depth,HashSet<string> path)
        {
            if(--budget<0||depth>16)return null;
            Dictionary<string,VisualContract>? members=null;
            if(field.Kind=="compound")
            {
                if(!path.Add(field.Type))return null;
                members=new(StringComparer.Ordinal);
                foreach(var (name,member) in registry.Effective(field.Type).Fields)
                {
                    var child=Read(member,depth+1,path);
                    if(child is null)return null;
                    members.Add(name,child);
                }
                path.Remove(field.Type);
            }
            return new(field.Kind,field.Type,field.Cardinality,members);
        }
        return Read(entry.Contract,0,new(StringComparer.Ordinal));
    }
    public bool HasFields=>entries.Count!=0;
    public bool HasDefaults=>entries.Values.Any(entry=>entry.IsDefault);
    public IEnumerable<TargetProjectObject> DefaultObjects()=>byOwner.Where(pair=>pair.Value.Any(entry=>entry.IsDefault))
        .Select(pair=>new TargetProjectObject(pair.Key,pair.Value.Select(entry=>entry.Descriptor).ToArray()));
    // Editor defaults are *snapshots for new authored values*, not effective
    // object values. Admit only fixed local schema contracts that the other
    // structural editors cannot mutate. Do not add new reference dependencies
    // to a removable object/implementation without a shared reverse index.
    public void EnableDefaults()
    {
        if(HasDefaults)return;
        var schemas=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="schema")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"schema"))).ToArray();
        var parents=schemas.Select(schema=>schema.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        bool Pure(SchemaField field,HashSet<string> path,int depth)
        {
            if(depth>16)return false;
            if(field.Kind is "general" or "enum")return true;
            if(field.Kind!="compound"||!path.Add(field.Type))return false;
            var nested=registry.Effective(field.Type).Fields.Values.All(member=>Pure(member,path,depth+1));
            path.Remove(field.Type);return nested;
        }
        foreach(var schema in schemas.Where(schema=>PackPaths.Namespace(schema.Id)==registry.Project.Namespace&&
            schema.Parent is null&&!parents.Contains(schema.Id)&&
            (schema.Values.ContainsKey(SchemaContracts.InformationDefaultsMarker)||
                schema.Fields.Values.Any(field=>field.Cardinality=="multiple"||field.Kind!="general"))))
        {
            // Unmarked legacy records intentionally remain outside the
            // explicit native profile. Preserve them without migration.
            if(!schema.Values.ContainsKey(SchemaContracts.InformationDefaultsMarker)&&
                schema.Values.Keys.Any(key=>key.StartsWith(SchemaContracts.InformationDefaultsPrefix,StringComparison.Ordinal)))continue;
            var defaults=SchemaContracts.EditorDefaults(registry,schema.Id);
            foreach(var (name,contract) in schema.Fields)
            {
                if(!Pure(contract,new(StringComparer.Ordinal),0))continue;
                string? text=Encode(defaults.GetValueOrDefault(name));
                if(text?.Length>MaxText)continue;
                var target=new RevisionTarget(schema.Id,DefaultPrefix+name);
                var descriptor=new TargetProjectField(target.FieldId,Type,true,Envelope(text is not null,text));
                var entry=new Entry(target,name,contract,descriptor,true,null,null,true);
                entries.Add(target,entry);
                if(!byOwner.TryGetValue(schema.Id,out var list))byOwner.Add(schema.Id,list=[]);
                list.Add(entry);
            }
        }
    }
    public TargetProjectField[] Fields(string id)=>byOwner.TryGetValue(id,out var rows)?rows.Select(row=>row.Descriptor).ToArray():[];
    public static JsonElement Envelope(bool local,string? text)=>JsonSerializer.SerializeToElement(new {local,text});
    public static bool Shape(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==2&&
        value.TryGetProperty("local",out var local)&&local.ValueKind is JsonValueKind.True or JsonValueKind.False&&
        value.TryGetProperty("text",out var text)&&(text.ValueKind==JsonValueKind.Null||text.ValueKind==JsonValueKind.String&&text.GetString()!.Length<=MaxText);
    public static bool Local(JsonElement value)=>value.GetProperty("local").GetBoolean();
    public static string? Text(JsonElement value)=>value.GetProperty("text").GetString();
    public static string? Encode(SchemaDatum? datum)
    {
        if(datum is null)return null;
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))Write(writer,datum);
        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }
    static void Write(Utf8JsonWriter writer,SchemaDatum datum)
    {
        switch(datum.Kind)
        {
            case "general":datum.Scalar!.Value.WriteTo(writer);break;
            case "reference":writer.WriteStartObject();writer.WriteString("$ref",datum.Reference);writer.WriteEndObject();break;
            case "multiple":
                writer.WriteStartArray();foreach(var item in datum.Items!)Write(writer,item);writer.WriteEndArray();break;
            case "compound":
                writer.WriteStartObject();foreach(var pair in datum.Members!){writer.WritePropertyName(pair.Key);Write(writer,pair.Value);}writer.WriteEndObject();break;
            default:throw new InvalidDataException("Unsupported native datum");
        }
    }
    static JsonElement DecodeText(string text)
    {
        using var parsed=JsonDocument.Parse(text,new JsonDocumentOptions{MaxDepth=64});
        return parsed.RootElement.Clone();
    }
    public static JsonElement? EffectiveNative(JsonElement envelope)=>Text(envelope) is { } text?DecodeText(text):null;
    public JsonElement? Previous(RevisionTarget target)=>previous.TryGetValue(target,out var value)?value:null;
    public void ObserveApplied(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
            if(entries.TryGetValue(change.Target,out var entry))
            {
                previous[change.Target]=latest.TryGetValue(change.Target,out var value)?value:entry.Descriptor.Value;
                latest[change.Target]=change.Value.Clone();
            }
    }
    public static JsonElement? Native(JsonElement envelope)
    {
        if(!Shape(envelope))throw new InvalidDataException("Invalid confirmed typed field envelope");
        return Local(envelope)?DecodeText(Text(envelope)??throw new InvalidDataException("Explicit local value required")):null;
    }
    public static TypedDataCatalog? Admit(ReconstructionInputs inputs)
    {
        if(!ObjectCreationSpec.Integrated(inputs.Selection?.ObjectSchema))return null;
        // Only admission/replay constructs this captured-byte Registry.
        // The caller skips it when the admitted projection has no eligible
        // complex, unset or inherited fields.
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-typed-catalog-"+Guid.NewGuid().ToString("N"));
        byte[] ReadCaptured(string path)
        {
            string relative=Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/');
            return inputs.Files.TryGetValue(relative,out var bytes)?bytes:throw new InvalidDataException("Unapproved typed data input");
        }
        var statistics=new BuildStatistics();
        var registry=new Registry(Path.Combine(root,inputs.Selection!.Project),new Documents("",statistics,ReadCaptured),statistics);
        var result=new TypedDataCatalog(registry);
        var objects=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="object")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"object"))).ToArray();
        var parents=objects.Select(element=>element.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        foreach(var owner in objects)
        {
            // Parent/ancestor values and effective contracts are immutable in
            // this slice: only a local leaf can acquire a direct override.
            bool ownedLeaf=PackPaths.Namespace(owner.Id)==registry.Project.Namespace&&!parents.Contains(owner.Id);
            if(owner.Parent is null)
            {
                // For a direct object, the exact applied schema contracts
                // can prove it has no new typed targets without cloning an
                // unrelated effective object. The approved native load has
                // already checked all original declarations and data.
                bool potential=owner.Uses.Where(edge=>edge.Kind=="schema")
                    .SelectMany(edge=>registry.Effective(registry.Get(edge.Id,"schema",edge.Origin??owner.Id,edge.Loc).Id).Fields)
                    .Any(pair=>pair.Value.Cardinality=="multiple"||pair.Value.Kind=="compound"||
                        ownedLeaf&&!owner.Data.ContainsKey(pair.Key));
                if(!potential)continue;
            }
            var effective=registry.Effective(owner.Id);
            var fields=SchemaContracts.Fields(registry,owner.Id);
            var prior=owner.Parent is null?null:registry.Effective(owner.Parent);
            foreach(var (name,contract) in fields)
            {
                effective.Data.TryGetValue(name,out var datum);
                bool complex=contract.Cardinality=="multiple"||contract.Kind=="compound";
                bool overlay=complex||ownedLeaf&&(owner.Parent is not null||datum is null);
                if(!overlay)continue;
                bool local=owner.Data.ContainsKey(name);
                var fallback=prior is null?null:prior.Data.GetValueOrDefault(name);
                string? text=Encode(datum),fallbackText=Encode(fallback);
                if(text?.Length>MaxText||fallbackText?.Length>MaxText)continue;
                bool canInherit=(owner.Parent is not null&&fallback is not null)||!local;
                var target=Key(owner.Id,name);
                var descriptor=new TargetProjectField(target.FieldId,Type,ownedLeaf,Envelope(local,text));
                var entry=new Entry(target,name,contract,descriptor,canInherit,fallbackText,fallback?.Origin);
                result.entries.Add(target,entry);
                if(!result.byOwner.TryGetValue(owner.Id,out var list))result.byOwner.Add(owner.Id,list=[]);
                list.Add(entry);
            }
        }
        return result;
    }
    // Check only the selected immutable field contract and proposed values.
    // SchemaContracts owns type/cardinality/dependency/reference semantics;
    // explicit function reference edits keep the existing context-free guard.
    public bool Valid(RevisionTarget target,JsonElement value)
    {
        if(!entries.TryGetValue(target,out var entry)||!entry.Descriptor.Writable||!Shape(value))return false;
        if(!Local(value))return entry.CanInherit&&Text(value)==entry.Fallback;
        if(Text(value) is not { } text)return false;
        try
        {
            var datum=SchemaContracts.FromTransport(DecodeText(text),target.ObjectId);
            if(!FunctionChoices(entry.Contract,datum,0))return false;
            _=SchemaContracts.Validate(registry,entry.Contract.Origin,new Dictionary<string,SchemaDatum>(StringComparer.Ordinal){{entry.Field,datum}});
            return true;
        }
        catch(Exception error) when(error is JsonException or BuildError or InvalidOperationException or ArgumentException or KeyNotFoundException){return false;}
    }
    bool FunctionChoices(SchemaField contract,SchemaDatum datum,int depth)
    {
        if(depth>64)return false;
        if(contract.Cardinality=="multiple")
            return datum.Kind=="multiple"&&datum.Items!.All(item=>FunctionChoices(contract with{Cardinality="single"},item,depth+1));
        if(contract.Kind=="function")
        {
            if(datum.Kind!="reference")return false;
            var provider=registry.Get(datum.Reference!,"implementation",datum.Origin,datum.Loc);
            return provider.Parent is null&&provider.Imports.Count==0&&provider.Function==contract.Type&&
                targets.All(target=>provider.Bodies.ContainsKey(target)||provider.Bodies.ContainsKey("common"));
        }
        if(contract.Kind=="compound")
        {
            if(datum.Kind!="compound")return false;
            var members=registry.Effective(contract.Type).Fields;
            return datum.Members!.All(pair=>members.TryGetValue(pair.Key,out var field)&&FunctionChoices(field,pair.Value,depth+1));
        }
        return true;
    }
    public void VerifyProjection(IEnumerable<TargetProjectObject> objects)
    {
        var projected=objects.SelectMany(item=>item.Fields.Where(field=>field.Type==Type||field.Name.StartsWith(Prefix,StringComparison.Ordinal)||field.Name.StartsWith(DefaultPrefix,StringComparison.Ordinal))
            .Select(field=>(Target:new RevisionTarget(item.Id,field.Name),Field:field))).ToDictionary(row=>row.Target,row=>row.Field);
        if(projected.Count!=entries.Count||entries.Any(row=>!projected.TryGetValue(row.Key,out var field)||
            field.Type!=Type||field.Writable!=row.Value.Descriptor.Writable||!JsonElement.DeepEquals(field.Value,row.Value.Descriptor.Value)||
            field.ReferenceKind is not null||field.ReferenceSchema is not null||field.EnumId is not null))
            throw new InvalidDataException("Captured typed data projection differs");
    }
    public RevisionValue EffectiveProjection(RevisionTarget target,TargetProjectField field,RevisionJournal journal,RevisionValue prior)
    {
        if(!entries.TryGetValue(Key(target.ObjectId,target.FieldId),out var entry)||!entry.Descriptor.Writable||
            !journal.Contains(entry.Target)||field.Writable||field.Type==Type)return prior;
        return EffectiveProjection(entry,field,journal.Get(entry.Target),prior);
    }
    public static RevisionValue EffectiveProjection(Entry entry,TargetProjectField field,RevisionValue value,RevisionValue prior)
    {
        if(Text(value.Value) is not { } text)return prior;
        var native=DecodeText(text);
        return new(value.Version,WideNumeric.Type(field.Type)?WideNumeric.Transport(field.Type,native)??prior.Value:native);
    }
}
