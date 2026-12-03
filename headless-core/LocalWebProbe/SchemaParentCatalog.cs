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
    public const string Field="$schema-extends";
    readonly Dictionary<string,Element> schemas;
    readonly Dictionary<string,string> initialParents=new(StringComparer.Ordinal),parents=new(StringComparer.Ordinal),previous=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> children=new(StringComparer.Ordinal);
    readonly HashSet<string> targets=new(StringComparer.Ordinal);
    SchemaParentCatalog(Dictionary<string,Element> schemas)
    {
        this.schemas=schemas;
        foreach(var (id,schema) in schemas)
        {
            string parent=schema.Parent??"";
            initialParents.Add(id,parent);parents.Add(id,parent);Count(parent,1);
        }
        foreach(string id in schemas.Keys)
            if(Effective(id,null) is not null)targets.Add(id);
    }
    void Count(string id,int delta){if(id.Length!=0)children[id]=checked(children.GetValueOrDefault(id)+delta);}
    public static SchemaParentCatalog? Admit(Manifest project,IEnumerable<Element> admitted,bool integrated)
    {
        if(!integrated)return null;
        var elements=admitted.ToArray();
        var candidates=elements.Where(element=>element.Kind=="schema"&&PackPaths.Namespace(element.Id)==project.Namespace&&
            element.Values.Count==0&&element.Uses.Count==0&&element.Contains.Count==0&&element.Modules.Count==0&&element.Provides.Count==0&&
            element.Fields.Values.All(field=>field.Kind=="general"&&field.Type is "int" or "long" or "float" or "double" or "bool" or "string")&&
            project.Entry!=element.Id&&!project.Always.Any(edge=>edge.Id==element.Id)&&!project.Targets.Values.Any(edge=>edge.Id==element.Id)&&
            !elements.Any(row=>ObjectCreationSpec.References(row,element.Id,includeParent:false))).ToDictionary(element=>element.Id,StringComparer.Ordinal);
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
        var result=new SchemaParentCatalog(candidates);
        return result.targets.Count==0?null:result;
    }
    public static SchemaParentCatalog? Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not { } selection||!ObjectCreationSpec.Integrated(selection.ObjectSchema))return null;
        var manifests=inputs.CatalogManifests().ToArray();
        // Native catalog admission on the build path. No per-save scan.
        var declarations=manifests.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator)));
        return Admit(manifests[0].Manifest,declarations,true);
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
    public string[] Choices(string id,Func<string,bool> visible)=>targets.Where(parent=>parent!=id&&visible(parent))
        .Order(StringComparer.Ordinal).Prepend("").ToArray();
    public bool Valid(RevisionTarget target,JsonElement value)=>IsTarget(target)&&CanEdit(target.ObjectId)&&
        value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:<=256} parent&&
        (parent.Length==0||targets.Contains(parent))&&Effective(target.ObjectId,parent) is not null;
    public bool ValidateCommit(RevisionCommit commit)=>!commit.Changes.Any(change=>change.Target.FieldId==Field)||
        commit.Changes is [var change]&&Valid(change.Target,change.Value);
    public IEnumerable<(string Id,TargetProjectField Field)> InitialFields()=>targets.Order(StringComparer.Ordinal)
        .Select(id=>(id,new TargetProjectField(Field,"string",true,JsonSerializer.SerializeToElement(initialParents[id]))));
    public void ObserveApplied(RevisionCommit commit)
    {
        foreach(var change in commit.Changes)
            if(IsTarget(change.Target))
            {
                string id=change.Target.ObjectId,old=parents[id],next=change.Value.GetString()!;
                previous[id]=old;Count(old,-1);parents[id]=next;Count(next,1);
            }
    }
    public Dictionary<string,SchemaField> Fields(string id)=>Effective(id,null)??throw new InvalidDataException("Invalid confirmed schema inheritance");
}
