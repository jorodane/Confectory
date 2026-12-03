using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Reference choices are a projection of the already approved declarations.
// They are not runtime CLR handles, file paths or client-provided contracts.
// Integrated mode cannot delete admitted objects or remove imported fields:
// that closed-reference proof is unavailable with authored input. Thus the
// existing target set stays stable for this bounded editing slice.
internal sealed class ReferenceFieldCatalog
{
    public const string Type="reference";
    sealed record Entry(TargetProjectField Field,HashSet<string> Choices);
    readonly Dictionary<RevisionTarget,Entry> entries=[];
    readonly Dictionary<string,List<RevisionTarget>> choiceTargets=new(StringComparer.Ordinal);
    static JsonElement Transport(string id)=>JsonSerializer.SerializeToElement(new Dictionary<string,string>{{"$ref",id}});

    public static ReferenceFieldCatalog Admit(ReconstructionInputs inputs,bool includeFunction=false)
    {
        var result=new ReferenceFieldCatalog();
        if(!ObjectCreationSpec.Integrated(inputs.Selection?.ObjectSchema))return result;
        // Do not construct another Registry for projects with no reference
        // fields. All candidate validation is admission/replay work only.
        if(!inputs.CatalogManifests().Any(row=>row.Manifest.Elements.Values.Any(locator=>locator.Kind=="schema"&&
            inputs.CatalogDeclaration(row.Path,locator).Fields.Values.Any(field=>(field.Kind=="reference"||includeFunction&&field.Kind=="function")))))return result;
        string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-reference-catalog-"+Guid.NewGuid().ToString("N"));
        string project=Path.Combine(root,inputs.Selection!.Project);
        byte[] ReadCaptured(string path)
        {
            string relative=Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/');
            return inputs.Files.TryGetValue(relative,out var bytes)?bytes:throw new InvalidDataException("Unapproved reference catalog input");
        }
        // The core Documents reader accepts exact captured bytes without
        // needing a physical materialized project or a persistent cache.
        var statistics=new BuildStatistics();
        var registry=new Registry(project,new Documents("",statistics,ReadCaptured),statistics);
        var objects=registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="object")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"object"))).ToArray();
        var implementations=includeFunction?registry.Packs.Values.SelectMany(pack=>pack.Elements.Where(row=>row.Value.Kind=="implementation")
            .Select(row=>registry.Get(pack.Namespace+"::"+row.Key,"implementation"))).ToArray():[];
        var targets=registry.Project.Targets.Keys.ToArray();
        bool DirectCallable(Element candidate)=>candidate.Parent is null&&candidate.Imports.Count==0&&
            targets.All(target=>candidate.Bodies.ContainsKey(target)||candidate.Bodies.ContainsKey("common"));
        var parents=objects.Select(e=>e.Parent).OfType<string>().ToHashSet(StringComparer.Ordinal);
        // Candidate matching for a particular schema field depends on the
        // declaring namespace, field contract and target, not on object data.
        var choiceCache=new Dictionary<(string Namespace,string Schema,string Field),HashSet<string>>();
        foreach(var owner in objects)
        {
            var effective=registry.Effective(owner.Id);
            var fields=SchemaContracts.Fields(registry,owner.Id);
            foreach(var (name,field) in fields.Where(row=>(row.Value.Kind=="reference"||includeFunction&&row.Value.Kind=="function")&&row.Value.Cardinality=="single"))
            {
                if(!effective.Data.TryGetValue(name,out var datum)||datum.Kind!="reference"||datum.Reference is not { } current)continue;
                // Same native validation used by the saved-source reader.
                if(field.Kind=="reference")_=LegacyReferenceReader.Resolve(registry,owner.Id,name);
                else _=SchemaContracts.Validate(registry,owner.Id);
                bool writable=PackPaths.Namespace(owner.Id)==registry.Project.Namespace&&owner.Parent is null&&!parents.Contains(owner.Id)&&
                    datum.Origin==owner.Id&&owner.Data.ContainsKey(name)&&
                    (field.Kind=="reference"||DirectCallable(registry.Get(current,"implementation")));
                HashSet<string> choices;
                if(writable)
                {
                    var key=(PackPaths.Namespace(owner.Id),field.Origin,name);
                    if(!choiceCache.TryGetValue(key,out choices!))
                    {
                        choices=new(StringComparer.Ordinal);
                        foreach(var candidate in field.Kind=="reference"?objects:implementations)
                        {
                            // A function reference is an implementation ID of
                            // the declared contract, not a function name or a
                            // runtime handle. Keep import-context-dependent
                            // implementations out of the writable selector.
                            if(field.Kind=="function"&&(!DirectCallable(candidate)||candidate.Function!=field.Type))continue;
                            try
                            {
                                // The existing schema default validation calls
                                // ValidateSingle with the original contract and
                                // candidate datum origin, including dependency
                                // and inherited/derived schema checks.
                                var check=new Dictionary<string,SchemaDatum>(StringComparer.Ordinal)
                                {{name,new("reference",null,candidate.Id,null,null,owner.Id,datum.Loc)}};
                                _=SchemaContracts.Validate(registry,field.Origin,check);
                                choices.Add(candidate.Id);
                            }
                            catch(BuildError){ /* not an admissible choice */ }
                        }
                        choiceCache.Add(key,choices);
                    }
                    if(!choices.Contains(current))throw new InvalidDataException("Current reference missing from validated choices");
                }
                else choices=new(StringComparer.Ordinal){current};
                var target=new RevisionTarget(owner.Id,name);
                result.entries.Add(target,new(new(name,Type,writable,Transport(current),ReferenceSchema:field.Type,ReferenceKind:field.Kind=="function"?"function":null),choices));
                if(writable&&inputs.Selection?.ObjectSchema==ObjectCreationSpec.DataScope)
                    foreach(string choice in choices)
                    {
                        if(!result.choiceTargets.TryGetValue(choice,out var list))result.choiceTargets.Add(choice,list=[]);
                        list.Add(target);
                    }
            }
        }
        return result;
    }

    public bool HasFields=>entries.Count!=0;
    public bool HasFunctionFields=>entries.Values.Any(entry=>entry.Field.ReferenceKind=="function");
    public TargetProjectField[] Fields(string id)=>entries.Where(row=>row.Key.ObjectId==id).Select(row=>row.Value.Field).ToArray();
    public string[] Choices(RevisionTarget target)=>entries.TryGetValue(target,out var entry)?entry.Choices.Order(StringComparer.Ordinal).ToArray():[];
    public RevisionTarget[] TargetsForChoice(string id)=>choiceTargets.TryGetValue(id,out var list)?list.ToArray():[];
    public bool Valid(RevisionTarget target,JsonElement value)=>entries.TryGetValue(target,out var entry)&&entry.Field.Writable&&
        value.ValueKind==JsonValueKind.Object&&value.EnumerateObject().Count()==1&&value.TryGetProperty("$ref",out var reference)&&
        reference.ValueKind==JsonValueKind.String&&entry.Choices.Contains(reference.GetString()!);
    public void VerifyProjection(IEnumerable<TargetProjectObject> objects)
    {
        var present=objects.SelectMany(item=>item.Fields.Where(f=>f.Type==Type||f.ReferenceSchema is not null||f.ReferenceKind is not null)
            .Select(f=>(Target:new RevisionTarget(item.Id,f.Name),Field:f))).ToDictionary(row=>row.Target,row=>row.Field);
        if(present.Count!=entries.Count||entries.Any(row=>!present.TryGetValue(row.Key,out var field)||
            field.Type!=Type||field.ReferenceSchema!=row.Value.Field.ReferenceSchema||field.ReferenceKind!=row.Value.Field.ReferenceKind||field.Writable!=row.Value.Field.Writable||
            field.EnumId is not null||!JsonElement.DeepEquals(field.Value,row.Value.Field.Value)))
            throw new InvalidDataException("Captured reference projection differs");
    }
}
