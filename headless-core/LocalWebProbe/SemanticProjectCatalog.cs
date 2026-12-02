using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Catalog definitions are admitted immutable metadata or a confirmed
// schema-state projection. They are never additional writable journal
// targets, and opening them never rereads the original project.
internal sealed class SemanticProjectCatalog
{
    public sealed record Entry(string Id,string Kind,string[] Operations,bool CanWrite,string? Owner,string Ownership,bool Inherited);
    public sealed record Definition(long Version,JsonElement Value);
    readonly Dictionary<string,string> kinds=new(StringComparer.Ordinal);
    readonly Dictionary<string,(string Owner,string Ownership,bool Inherited)> provenance=new(StringComparer.Ordinal);
    string? projectNamespace;
    readonly Dictionary<string,Definition> definitions=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Indented=new(JsonSerializerDefaults.Web){WriteIndented=true};
    readonly bool approved;
    SemanticProjectCatalog(bool approved)=>this.approved=approved;
    public static SemanticProjectCatalog Admit(ReconstructionInputs? inputs,OverlayCompound? compound)
    {
        var catalog=new SemanticProjectCatalog(inputs?.Selection is not null);
        if(inputs?.Selection is { } selection)
        {
            bool integrated=ObjectCreationSpec.Integrated(selection.ObjectSchema);
            foreach(var (manifest,path) in inputs.CatalogManifests())
            {
                bool local=manifest.Kind=="project";
                if(local)catalog.projectNamespace=manifest.Namespace;
                if(!local&&!integrated)continue;
                string ownership=local?"local":"registered-pack";
                if(integrated&&!local)
                {
                    string packId="pack:"+manifest.Namespace;
                    catalog.kinds.Add(packId,"pack");
                    catalog.provenance.Add(packId,(manifest.Namespace,ownership,false));
                    catalog.definitions.Add(packId,new(1,Text(new {id=packId,kind="pack",manifest.Namespace,manifest.Version,
                        elements=manifest.Elements.Keys.Order(StringComparer.Ordinal).Select(name=>manifest.Namespace+"::"+name).ToArray()})));
                }
                foreach(var (name,locator) in manifest.Elements)
                {
                    string id=manifest.Namespace+"::"+name;
                    var declaration=inputs.CatalogDeclaration(path,locator);
                    string kind=locator.Kind=="implementation"&&declaration.Bodies.Values.Any(body=>body.SourceKind=="blueprint")?"blueprint":locator.Kind;
                    catalog.kinds.Add(id,kind);
                    catalog.provenance.Add(id,(manifest.Namespace,ownership,declaration.Parent is not null));
                    object? view=locator.Kind switch
                    {
                        "schema"=>new {id,kind,parent=declaration.Parent,nominal=NominalTypeCatalog.Information(id),fields=declaration.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal)
                            .Select(row=>new{name=row.Key,row.Value.Type,row.Value.Kind,row.Value.Cardinality}).ToArray()},
                        "enum"=>new {id,kind,representation="enum",contract=inputs.NominalTypes().Find(id)},
                        "module"=>new {id,kind,parent=declaration.Parent,nominal=inputs.NominalTypes().Module(declaration),
                            requirements=declaration.Requires.Select(row=>new{function=row.Key,signature=row.Value.Signature.Format(false)}).ToArray(),
                            defaults=declaration.Defaults.Select(row=>new{function=row.Key,implementation=row.Value.Id}).ToArray()},
                        "function"=>new {id,kind,parent=declaration.Parent,signature=declaration.Signature!.Format(),
                            providers=declaration.Provides.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{function=row.Key,implementation=row.Value.Id}).ToArray()},
                        "implementation" when integrated=>new {id,kind,parent=declaration.Parent,function=declaration.Function,signature=declaration.Signature?.Format(),
                            variants=declaration.Bodies.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{target=row.Key,row.Value.SourceKind}).ToArray()},
                        "buildtarget" when integrated=>new {id,kind},
                        _=>null
                    };
                    if(view is not null)catalog.definitions.Add(id,new(1,Text(view)));
                }
            }
        }
        if(compound is not null)catalog.kinds[compound.ObjectId]="blueprint";
        return catalog;
    }
    static JsonElement Text(object value)=>JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value,Indented));
    public IEnumerable<string> DefinitionIds=>definitions.Keys;
    public Definition? ReadDefinition(string id)=>definitions.GetValueOrDefault(id);
    public void Register(string id,string kind)
    {
        kinds[id]=kind;
        if(projectNamespace is not null)provenance.TryAdd(id,(projectNamespace,"local",false));
    }
    public bool IsSchema(string id)=>kinds.GetValueOrDefault(id)=="schema";
    public object[] SchemaDescriptors(IEnumerable<string> authorized)=>authorized
        .Where(id=>kinds.GetValueOrDefault(id)=="schema"&&definitions.ContainsKey(id)).Order(StringComparer.Ordinal)
        .Select(id=>(object)new {id,version=definitions[id].Version,definition=JsonSerializer.Deserialize<JsonElement>(definitions[id].Value.GetString()!)}).ToArray();
    public bool SetSchema(ObjectCreationSpec.SchemaView schema)
    {
        if(!approved)return false;
        Register(schema.Id,"schema");
        bool added=!definitions.ContainsKey(schema.Id);
        definitions[schema.Id]=new(schema.Version+1,Text(new{
            id=schema.Id,kind="schema",parent=(string?)null,consumers=schema.Consumers,nominal=NominalTypeCatalog.Information(schema.Id),
            fields=schema.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{name=row.Key,type=row.Value,kind="general",cardinality="single"}).ToArray()
        }));
        return added;
    }
    public Entry Describe(string id,IReadOnlyList<TargetProjectField> fields,bool writer,
        bool createFunction,bool specialize,bool structure)
    {
        string kind=kinds.GetValueOrDefault(id)??(fields.Any(field=>field.Type==AuthoredSourceTarget.Type)?"implementation":"object");
        var operations=new List<string>{"inspect"};
        if(writer)
        {
            if(fields.Any(field=>field.Writable&&field.Type is "int" or "string" or "bool" or "enum"))operations.Add("save-value");
            if(fields.Any(field=>field.Writable&&field.Type==AuthoredSourceTarget.Type))operations.Add("save-source");
            if(fields.Any(field=>field.Type==ObjectCreationSpec.Type))operations.Add("create-schema-object");
            if(fields.Any(field=>field.Type is SchemaAddTarget.Type or SchemaAddTarget.CreateType))operations.Add("add-schema-field");
            if(createFunction)operations.Add("create-function");
            if(specialize)operations.Add("specialize-target");
            if(structure)operations.Add("blueprint-structure");
        }
        var origin=provenance.GetValueOrDefault(id);
        return new(id,kind,operations.ToArray(),operations.Count>1,origin.Owner,origin.Ownership??"unknown",origin.Inherited);
    }
}
