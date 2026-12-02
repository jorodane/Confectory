using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Catalog definitions are admitted immutable metadata or a confirmed
// schema-state projection. They are never additional writable journal
// targets, and opening them never rereads the original project.
internal sealed class SemanticProjectCatalog
{
    public sealed record Entry(string Id,string Kind,string[] Operations,bool CanWrite);
    public sealed record Definition(long Version,JsonElement Value);
    readonly Dictionary<string,string> kinds=new(StringComparer.Ordinal);
    readonly Dictionary<string,Definition> definitions=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Indented=new(JsonSerializerDefaults.Web){WriteIndented=true};
    readonly bool approved;
    SemanticProjectCatalog(bool approved)=>this.approved=approved;
    public static SemanticProjectCatalog Admit(ReconstructionInputs? inputs,OverlayCompound? compound)
    {
        var catalog=new SemanticProjectCatalog(inputs?.Selection is not null);
        if(inputs?.Selection is { } selection)
        {
            var project=new Parser(LegacyRead.Decode(inputs.Files[selection.Project]),selection.Project).ParseManifest();
            string directory=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
            foreach(var (name,locator) in project.Elements)
            {
                string id=project.Namespace+"::"+name;
                catalog.kinds.Add(id,locator.Kind);
                if(locator.Kind is not ("schema" or "function"))continue;
                string path=DeclarationInventory.OwnedRelative(directory,locator.Path,".celem").Replace('\\','/');
                var declaration=new Parser(LegacyRead.Decode(inputs.Files[path]),"<catalog>").ParseElement();
                object view=locator.Kind=="schema"?
                    new {id,kind="schema",parent=declaration.Parent,fields=declaration.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal)
                        .Select(row=>new{name=row.Key,row.Value.Type,row.Value.Kind,row.Value.Cardinality}).ToArray()}:
                    new {id,kind="function",parent=declaration.Parent,signature=declaration.Signature!.Format(),
                        providers=declaration.Provides.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{function=row.Key,implementation=row.Value.Id}).ToArray()};
                catalog.definitions.Add(id,new(1,Text(view)));
            }
        }
        if(compound is not null)catalog.kinds[compound.ObjectId]="blueprint";
        return catalog;
    }
    static JsonElement Text(object value)=>JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value,Indented));
    public IEnumerable<string> DefinitionIds=>definitions.Keys;
    public Definition? ReadDefinition(string id)=>definitions.GetValueOrDefault(id);
    public void Register(string id,string kind)=>kinds[id]=kind;
    public bool SetSchema(ObjectCreationSpec.SchemaView schema)
    {
        if(!approved)return false;
        Register(schema.Id,"schema");
        bool added=!definitions.ContainsKey(schema.Id);
        definitions[schema.Id]=new(schema.Version+1,Text(new{
            id=schema.Id,kind="schema",parent=(string?)null,consumers=schema.Consumers,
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
            if(fields.Any(field=>field.Writable&&field.Type is "int" or "string" or "bool"))operations.Add("save-value");
            if(fields.Any(field=>field.Writable&&field.Type==AuthoredSourceTarget.Type))operations.Add("save-source");
            if(fields.Any(field=>field.Type==ObjectCreationSpec.Type))operations.Add("create-schema-object");
            if(fields.Any(field=>field.Type is SchemaAddTarget.Type or SchemaAddTarget.CreateType))operations.Add("add-schema-field");
            if(createFunction)operations.Add("create-function");
            if(specialize)operations.Add("specialize-target");
            if(structure)operations.Add("blueprint-structure");
        }
        return new(id,kind,operations.ToArray(),operations.Count>1);
    }
}
