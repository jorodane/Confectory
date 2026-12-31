using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

// Host-selected, immutable approval scope. Initially only directly
// declared primitive data on non-inherited objects and same-pack schemas.
// The journal and qualified native IDs remain the single authoring model.
internal sealed class ManagedPackScope
{
    readonly HashSet<string> owners;
    readonly Dictionary<RevisionTarget,TargetProjectField> fields;
    ManagedPackScope(HashSet<string> owners,Dictionary<RevisionTarget,TargetProjectField> fields)
    {this.owners=owners;this.fields=fields;}

    public static ManagedPackScope? Admit(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection?.ManagedPacks is not { } selected)return null;
        var rows=inputs.CatalogManifests().ToArray();
        return Prove(selected,rows[0].Manifest,rows.Skip(1).Select(row=>row.Manifest),
            rows.SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))),inputs.Selection.ManagedAuthoring);
    }

    internal static ManagedPackScope Prove(string selected,Manifest root,IEnumerable<Manifest> packs,IEnumerable<Element> elements,bool allowEmpty=false)
    {
        var ids=selected.Split(',');
        if(ids.Length is <1 or >8||ids.Any(id=>id.Length==0||id==root.Namespace||id.StartsWith("Confectory.",StringComparison.Ordinal))||
            !ids.SequenceEqual(ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)))
            throw new InvalidDataException("Explicit sorted distinct non-engine managed pack namespaces required");
        var owners=ids.ToHashSet(StringComparer.Ordinal);
        var available=packs.ToDictionary(pack=>pack.Namespace,StringComparer.Ordinal);
        foreach(string id in ids)
            if(!available.TryGetValue(id,out var manifest)||!root.Dependencies.TryGetValue(id,out var dependency)||dependency.Version!=manifest.Version)
                throw new InvalidDataException("Managed pack requires an exact direct registered dependency");
        var declarations=elements.ToDictionary(element=>element.Id,StringComparer.Ordinal);
        var parents=declarations.Values.Select(element=>element.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var fields=new Dictionary<RevisionTarget,TargetProjectField>();
        foreach(var owner in declarations.Values.Where(element=>element.Kind=="object"&&owners.Contains(PackPaths.Namespace(element.Id))&&
                     element.Parent is null&&!parents.Contains(element.Id)))
        {
            var schemas=owner.Uses.Where(edge=>edge.Kind=="schema").ToArray();
            if(schemas is not [var use]||!declarations.TryGetValue(use.Id,out var schema)||schema.Kind!="schema"||
                schema.Parent is not null||PackPaths.Namespace(schema.Id)!=PackPaths.Namespace(owner.Id))continue;
            foreach(var (name,datum) in owner.Data)
                if(schema.Fields.TryGetValue(name,out var shape)&&shape is {Kind:"general",Cardinality:"single",Type:"int" or "bool" or "string"}&&
                    shape.Origin==schema.Id&&datum.Kind=="general"&&datum.Origin==owner.Id&&datum.Scalar is { } value&&
                    TargetProjectBaseline.AdmissibleEdit(shape.Type,value))
                    fields.Add(new(owner.Id,name),new(name,shape.Type,true,value));
        }
        if(ids.Any(id=>!fields.Keys.Any(target=>PackPaths.Namespace(target.ObjectId)==id)&&!(allowEmpty&&EmptyManagedPack.IsEmpty(available[id]))))
            throw new InvalidDataException("Each managed pack needs an eligible directly owned primitive object field or an exact empty authoring manifest");
        return new(owners,fields);
    }
    public bool Owns(string id)=>owners.Contains(PackPaths.Namespace(id));
    public bool Writable(RevisionTarget target)=>fields.ContainsKey(target);
    public void VerifyProjection(IEnumerable<TargetProjectObject> objects)
    {
        var actual=objects.Where(item=>Owns(item.Id)).SelectMany(item=>item.Fields.Where(field=>field.Writable&&field.Type is not (AuthoredSourceTarget.Type or OverlayCompound.Type))
            .Select(field=>new KeyValuePair<RevisionTarget,TargetProjectField>(new(item.Id,field.Name),field))).ToDictionary();
        if(actual.Count!=fields.Count||fields.Any(pair=>!actual.TryGetValue(pair.Key,out var field)||field.Type!=pair.Value.Type||
            field.EnumId is not null||field.ReferenceSchema is not null||!JsonElement.DeepEquals(field.Value,pair.Value.Value)))
            throw new InvalidDataException("Managed pack projection differs from exact approved primitive fields");
    }
}
