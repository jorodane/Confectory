using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;


// Contract-aware native schema inheritance for currently unbound primitive
// definitions. A source must have no static data/ABI/semantic consumer and
// no derived schema at commit. Therefore selecting a new parent cannot
// invalidate another object's existing typed field contract or projection.
// The approved declaration graph is indexed once; Save only follows the
// selected ancestry and compares the exact native field contracts.
internal sealed class SchemaParentCatalog
{
    public const string Field="$schema-extends",UnsetPrefix="$inherited-unset:",ValuePrefix="$inherited-value:";
    public sealed record UnsetField(string Name,string Type,string Origin);
    readonly Dictionary<string,string[]> optionalConsumers;
    readonly Dictionary<string,string> optionalOwner;
    readonly HashSet<string> writableOwners;
    readonly Dictionary<string,long> epochs=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<RevisionTarget>> populated=new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget,JsonElement> currentValues=[],previousValues=[];
    TypedDataCatalog? validator;
    public void AttachValidator(TypedDataCatalog? value)=>validator=value;
    public static bool IsValue(RevisionTarget target)=>target.FieldId.StartsWith(ValuePrefix,StringComparison.Ordinal);
    public string? ValueName(RevisionTarget target)
    {
        if(!IsValue(target)||!optionalOwner.TryGetValue(target.ObjectId,out var schema))return null;
        string prefix=ValuePrefix+epochs[schema].ToString(System.Globalization.CultureInfo.InvariantCulture)+":";
        return target.FieldId.StartsWith(prefix,StringComparison.Ordinal)?target.FieldId[prefix.Length..]:null;
    }
    RevisionTarget ValueTarget(string owner,string name)=>new(owner,ValuePrefix+epochs[optionalOwner[owner]].ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+name);
    public bool CanEditValue(RevisionTarget target)
    {
        if(!writableOwners.Contains(target.ObjectId)||ValueName(target) is not { } name||
            !optionalOwner.TryGetValue(target.ObjectId,out var schema)||schemas[schema].Fields.ContainsKey(name))return false;
        var fields=Fields(schema);
        return fields.Count-schemas[schema].Fields.Count<=32&&fields.ContainsKey(name);
    }
    public bool ValidValue(RevisionTarget target,JsonElement value)
    {
        if(!CanEditValue(target)||!TypedDataCatalog.Shape(value))return false;
        if(!TypedDataCatalog.Local(value))return TypedDataCatalog.Text(value) is null;
        var field=Fields(optionalOwner[target.ObjectId])[ValueName(target)!];
        return validator?.ValidOptional(field,ValueName(target)!,target.ObjectId,value)==true;
    }
    public bool CanInitializeValue(RevisionTarget target,JsonElement value)=>ValidValue(target,value)&&TypedDataCatalog.Local(value);
    public RevisionValue Value(RevisionTarget target,RevisionJournal journal)=>journal.Contains(target)?journal.Get(target):new(0,TypedDataCatalog.Envelope(false,null));
    public JsonElement? PreviousValue(RevisionTarget target)=>previousValues.TryGetValue(target,out var prior)?prior:null;
    public RevisionTarget[] ValueTargets(string schema)=>OptionalConsumers(schema).Where(writableOwners.Contains)
        .SelectMany(owner=>UnsetFields(owner).Select(field=>ValueTarget(owner,field.Name))).Where(CanEditValue).ToArray();
    public bool HasPopulated(string schema)=>populated.TryGetValue(schema,out var values)&&values.Count!=0;
    public (string Owner,string Field,JsonElement Value)[] ConfirmedValues()=>populated.Values.SelectMany(list=>list)
        .Select(target=>(target.ObjectId,ValueName(target)!,TypedDataCatalog.Native(currentValues[target])!.Value)).ToArray();
    public string DisplayTarget(string owner,UnsetField field)
    {
        var target=ValueTarget(owner,field.Name);
        return CanEditValue(target)?target.FieldId:UnsetPrefix+field.Name;
    }
    readonly Dictionary<string,Element> schemas;
    readonly Dictionary<string,string> initialParents=new(StringComparer.Ordinal),parents=new(StringComparer.Ordinal),previous=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> children=new(StringComparer.Ordinal);
    readonly HashSet<string> targets=new(StringComparer.Ordinal),active;
    SchemaParentCatalog(Dictionary<string,Element> schemas,HashSet<string> active,Dictionary<string,string[]> optionalConsumers,HashSet<string> writableOwners)
    {
        this.schemas=schemas;this.active=active;this.optionalConsumers=optionalConsumers;this.writableOwners=writableOwners;
        optionalOwner=optionalConsumers.SelectMany(pair=>pair.Value.Select(owner=>(owner,pair.Key)))
            .ToDictionary(row=>row.owner,row=>row.Key,StringComparer.Ordinal);
        foreach(var (id,schema) in schemas)
        {
            string parent=schema.Parent??"";
            initialParents.Add(id,parent);parents.Add(id,parent);epochs.Add(id,1);Count(parent,1);
        }
        foreach(string id in schemas.Keys)
            if(Effective(id,null) is not null)targets.Add(id);
    }
    void Count(string id,int delta){if(id.Length!=0)children[id]=checked(children.GetValueOrDefault(id)+delta);}
    public static SchemaParentCatalog? Admit(Manifest project,IEnumerable<Element> admitted,bool integrated,bool activeProof=false,bool optionalProof=false,bool writableProof=false)
    {
        if(!integrated)return null;
        var elements=admitted.ToArray();
        var shape=elements.Where(element=>element.Kind=="schema"&&PackPaths.Namespace(element.Id)==project.Namespace&&
            element.Values.Count==0&&element.Uses.Count==0&&element.Contains.Count==0&&element.Modules.Count==0&&element.Provides.Count==0&&
            (!activeProof||element.Includes.Count==0&&element.Requires.Count==0&&element.Defaults.Count==0&&element.Imports.Count==0&&element.Bodies.Count==0)&&
            element.Fields.Values.All(field=>field.Kind=="general"&&field.Type is "int" or "long" or "float" or "double" or "bool" or "string")&&
            project.Entry!=element.Id&&!project.Always.Any(edge=>edge.Id==element.Id)&&!project.Targets.Values.Any(edge=>edge.Id==element.Id)).ToArray();
        var candidates=shape.Where(element=>!elements.Any(row=>ObjectCreationSpec.References(row,element.Id,includeParent:false)))
            .ToDictionary(element=>element.Id,StringComparer.Ordinal);
        var active=new HashSet<string>(StringComparer.Ordinal);
        var optionalConsumers=new Dictionary<string,string[]>(StringComparer.Ordinal);var writableOwners=new HashSet<string>(StringComparer.Ordinal);
        if(activeProof)
        {
            var derivedObjects=elements.Where(row=>row.Kind=="object"&&row.Parent is not null).Select(row=>row.Parent!).ToHashSet(StringComparer.Ordinal);
            foreach(var schema in shape.Where(schema=>schema.Parent is null&&schema.Fields.Count!=0&&
                schema.Fields.Values.All(field=>field.Cardinality=="single")&&!candidates.ContainsKey(schema.Id)))
            {
                // Restrict to direct local consumers with at least one
                // inherited child. This excludes both sole leaf schema adds
                // and the shared all-leaf structural mutation index.
                var users=elements.Where(row=>row.Uses.Any(use=>use.Id==schema.Id)).ToArray();
                if(users.Length<2||users.Any(row=>row.Kind!="object"||PackPaths.Namespace(row.Id)!=project.Namespace)||
                    !users.Any(row=>derivedObjects.Contains(row.Id))||
                    elements.Any(row=>row.Parent==schema.Id||ObjectCreationSpec.References(row,schema.Id,includeParent:false,ignoreDirectSchemaUse:true)))continue;
                candidates.Add(schema.Id,schema);active.Add(schema.Id);
                if(optionalProof)
                {
                    // The original native validator has already proved that
                    // all declared data belongs to the applied schemas. For
                    // optional expansion, every transitively affected object
                    // must apply only this schema, so a new name cannot collide
                    // with another contract or existing datum. It remains
                    // unset/read-only until a versioned value slot is designed.
                    var consumers=users.ToDictionary(row=>row.Id,StringComparer.Ordinal);
                    var queue=new Queue<Element>(users);
                    var childIndex=elements.Where(row=>row.Kind=="object"&&row.Parent is not null)
                        .ToLookup(row=>row.Parent!,StringComparer.Ordinal);
                    while(queue.TryDequeue(out var owner))
                        foreach(var child in childIndex[owner.Id])if(consumers.TryAdd(child.Id,child))queue.Enqueue(child);
                    if(consumers.Values.All(row=>PackPaths.Namespace(row.Id)==project.Namespace&&
                        row.Uses.Where(use=>use.Kind=="schema").All(use=>use.Id==schema.Id)))
                    {
                        optionalConsumers.Add(schema.Id,consumers.Keys.Order(StringComparer.Ordinal).ToArray());
                        if(writableProof&&consumers.Count<=32)
                            foreach(var owner in consumers.Keys.Where(id=>!derivedObjects.Contains(id)))writableOwners.Add(owner);
                    }
                }
            }
        }
        if(candidates.Count==0)return null;
        // An excluded descendant can consume a schema's ABI even if the
        // direct parent itself has no data consumers. Remove its entire
        // ancestor path from the candidate set, not merely its writer.
        var referencedParents=elements.Where(element=>element.Parent is not null&&!candidates.ContainsKey(element.Id))
            .Select(element=>element.Parent!).ToArray();
        foreach(string parent in referencedParents)
        {
            var current=parent;
            while(candidates.Remove(current,out var removed)&&removed.Parent is { } next)current=next;
        }
        if(candidates.Count==0)return null;
        var result=new SchemaParentCatalog(candidates,active,optionalConsumers.Where(pair=>candidates.ContainsKey(pair.Key)).ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal),writableOwners);
        return result.targets.Count==0?null:result;
    }
    public static SchemaParentCatalog? Admit(ReconstructionInputs? inputs,bool activeProof=false,bool optionalProof=false,bool writableProof=false)
    {
        if(inputs?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return null;
        var manifests=inputs.CatalogManifests().ToArray();
        // Native catalog admission on the build path. No per-save scan.
        var declarations=manifests.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator)));
        return Admit(manifests[0].Manifest,declarations,true,activeProof,optionalProof,writableProof);
    }
    // The native Registry.Effective rule is exact equality of
    // cardinality/kind/type for an overlapping inherited field. Only the
    // admitted primitive contract shape is accepted, never a new coercion.
    Dictionary<string,SchemaField>? Effective(string id,string? proposed)
    {
        var stack=new Stack<Element>();var seen=new HashSet<string>(StringComparer.Ordinal);
        string cursor=id;
        while(cursor.Length!=0)
        {
            if(!seen.Add(cursor)||!schemas.TryGetValue(cursor,out var schema))return null;
            stack.Push(schema);cursor=cursor==id&&proposed is not null?proposed:parents[cursor];
        }
        var fields=new Dictionary<string,SchemaField>(StringComparer.Ordinal);
        while(stack.TryPop(out var schema))
            foreach(var (name,field) in schema.Fields)
            {
                if(fields.TryGetValue(name,out var prior)&&
                    (prior.Cardinality!=field.Cardinality||prior.Kind!=field.Kind||prior.Type!=field.Type))return null;
                fields[name]=field;
            }
        return fields;
    }
    public bool IsTarget(RevisionTarget target)=>target.FieldId==Field&&targets.Contains(target.ObjectId);
    public bool Has(string id)=>targets.Contains(id);
    public bool CanEdit(string id)=>Has(id)&&children.GetValueOrDefault(id)==0;
    public string Parent(string id)=>parents[id];
    public string? Previous(string id)=>previous.GetValueOrDefault(id);
    public string[] Choices(string id,Func<string,bool> visible)=>targets.Where(parent=>parent!=id&&!active.Contains(parent)&&visible(parent))
        .Order(StringComparer.Ordinal).Prepend("").ToArray();
    static bool SameEffective(IReadOnlyDictionary<string,SchemaField> left,IReadOnlyDictionary<string,SchemaField> right)=>
        left.Count==right.Count&&left.All(row=>right.TryGetValue(row.Key,out var field)&&field.Cardinality==row.Value.Cardinality&&
            field.Kind==row.Value.Kind&&field.Type==row.Value.Type&&field.Origin==row.Value.Origin);
    // Target-only negotiation cannot inspect a draft parent. Permit a
    // populated ancestry proposal only when the admitted in-memory graph
    // has at least one exact equivalent alternative. Actual selection is
    // revalidated after grant.
    public bool CanProposePopulated(string id)=>!HasPopulated(id)||targets.Any(parent=>
        parent!=id&&parent!=parents[id]&&!active.Contains(parent)&&Effective(id,parent) is { } candidate&&SameEffective(Fields(id),candidate));
    public string? MigrationBlocker(RevisionTarget target,JsonElement value)
    {
        if(!IsTarget(target))return "Schema is not admitted for local contract migration";
        if(!CanEdit(target.ObjectId))return "Schema has dependent child declarations; their contracts are not covered by this migration";
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:<=256} parent)
            return "Choose a valid local schema parent";
        if(parent.Length!=0&&(!targets.Contains(parent)||active.Contains(parent)))
            return "The selected parent is not an admitted reusable schema contract";
        if(Effective(target.ObjectId,parent) is not { } next)
            return "The selected parent creates a cycle or incompatible field cardinality, kind or exact type";
        // Only a proven equivalent ancestry may retain populated values.
        // Keeping the exact declaring origin is required, not merely a
        // similarly named/typed field from another contract.
        if(HasPopulated(target.ObjectId)&&!SameEffective(Fields(target.ObjectId),next))
            return "Clear confirmed optional inherited values before changing their declaring contract";
        if(!active.Contains(target.ObjectId))return null;
        // Every existing effective field, including its declaring origin,
        // must be identical. Optional expansion is permitted only for the
        // complete, exclusively-bound consumer set admitted above.
        bool optional=optionalConsumers.ContainsKey(target.ObjectId);
        var before=optional?schemas[target.ObjectId].Fields:Fields(target.ObjectId);
        if(optional?next.Where(row=>!before.ContainsKey(row.Key)).Any(row=>row.Value.Kind!="general"||row.Value.Cardinality!="single"):before.Count!=next.Count)
            return "The parent changes the field set outside the proven optional primitive consumer scope";
        if(before.Any(row=>!next.TryGetValue(row.Key,out var field)||field.Cardinality!=row.Value.Cardinality||
            field.Kind!=row.Value.Kind||field.Type!=row.Value.Type||field.Origin!=row.Value.Origin))
            return "An active field would change its exact type, cardinality, kind or declaring identity";
        return null;
    }
    public bool Valid(RevisionTarget target,JsonElement value)=>MigrationBlocker(target,value) is null;
    public bool ValidateCommit(RevisionCommit commit)
    {
        if(commit.Changes.Any(change=>IsValue(change.Target)))
            return commit.Changes is [var value]&&ValidValue(value.Target,value.Value);
        return !commit.Changes.Any(change=>change.Target.FieldId==Field)||commit.Changes is [var change]&&Valid(change.Target,change.Value);
    }
    public IEnumerable<(string Id,TargetProjectField Field)> InitialFields()=>targets.Order(StringComparer.Ordinal)
        .Select(id=>(id,new TargetProjectField(Field,"string",true,JsonSerializer.SerializeToElement(initialParents[id]))));
    public void ObserveApplied(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
            if(IsTarget(change.Target))
            {
                string id=change.Target.ObjectId,old=parents[id],next=change.Value.GetString()!;
                bool keepEpoch=HasPopulated(id)&&Effective(id,next) is { } candidate&&SameEffective(Fields(id),candidate);
                previous[id]=old;Count(old,-1);parents[id]=next;Count(next,1);
                if(!keepEpoch)epochs[id]=checked(change.BaseVersion+1);
            }
            else if(IsValue(change.Target))
            {
                previousValues[change.Target]=currentValues.GetValueOrDefault(change.Target,TypedDataCatalog.Envelope(false,null));
                currentValues[change.Target]=change.Value.Clone();
                string schema=optionalOwner[change.Target.ObjectId];
                if(!populated.TryGetValue(schema,out var list))populated.Add(schema,list=[]);
                if(TypedDataCatalog.Local(change.Value))list.Add(change.Target);else list.Remove(change.Target);
            }
    }
    public string[] OptionalConsumers(string schema)=>optionalConsumers.GetValueOrDefault(schema,[]);
    public string? OptionalSchema(string owner)=>optionalOwner.GetValueOrDefault(owner);
    public UnsetField[] UnsetFields(string owner)
    {
        if(!optionalOwner.TryGetValue(owner,out var schema))return [];
        return Fields(schema).Where(row=>!schemas[schema].Fields.ContainsKey(row.Key)).OrderBy(row=>row.Key,StringComparer.Ordinal)
            .Select(row=>new UnsetField(row.Key,row.Value.Type,row.Value.Origin)).ToArray();
    }
    public Dictionary<string,SchemaField> Fields(string id)=>Effective(id,null)??throw new InvalidDataException("Invalid confirmed schema inheritance");
}
