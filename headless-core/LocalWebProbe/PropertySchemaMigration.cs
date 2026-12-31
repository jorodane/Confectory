using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Positive, deliberately narrow property-contract evolution. Admission
// uses captured bytes only. It proves direct schema ownership, bounded primitive field lifecycle,
// all native property consumers and a closed local authored-code profile.
// No inferred C# references, source rewriting or build during Save.
internal sealed class PropertySchemaMigration
{
    readonly Dictionary<string,string[]> graphs;
    readonly Dictionary<string,(Element Schema,Element[] Consumers)> declarations;
    readonly HashSet<RevisionTarget> knownData;
    internal bool Enabled {get;private set;}=true;
    PropertySchemaMigration(Dictionary<string,string[]> graphs,Dictionary<string,(Element Schema,Element[] Consumers)> declarations,HashSet<RevisionTarget> knownData)
    {this.graphs=graphs;this.declarations=declarations;this.knownData=knownData;}
    internal string[] Graphs(string schema)=>Enabled?graphs.GetValueOrDefault(schema,[]):[];
    internal bool Eligible(string schema)=>Enabled&&graphs.ContainsKey(schema);
    internal bool PrimitiveField(string schema,string field)=>declarations.TryGetValue(schema,out var entry)&&
        entry.Schema.Fields.TryGetValue(field,out var definition)&&ObjectCreationSpec.PropertyPrimitive(definition);
    internal void Invalidate()=>Enabled=false;
    // The ordinary typed/scalar validators independently prove value
    // shape and authorization. Only exact published data targets cannot
    // change the descriptor's dependency identities.
    internal bool SafeData(RevisionChange change)=>knownData.Contains(change.Target);
    internal sealed record Edit(Element Schema,Element[] Consumers,string[] Added,string[] Removed,bool Rename);
    internal Edit? Prepare(ObjectCreationSpec creation,RevisionCommit commit,string schema)
    {
        if(!Eligible(schema)||!declarations.TryGetValue(schema,out var prior)||
            creation.ClosedPrimitiveLifecycle(commit,prior.Schema,prior.Consumers,preserveMixed:prior.Schema.Fields.Values.Any(field=>!ObjectCreationSpec.PropertyPrimitive(field))) is not { } edit)return null;
        return new(edit.Schema,edit.Consumers.Select(row=>row.Object).ToArray(),edit.Added,edit.Removed,creation.IsRename(creation.MarkerName(commit.Changes[0].Target)!));
    }
    internal void Apply(Edit edit)
    {
        declarations[edit.Schema.Id]=(edit.Schema,edit.Consumers);
        foreach(var owner in edit.Consumers)
        {
            foreach(string field in edit.Removed)knownData.Remove(new(owner.Id,field));
            foreach(string field in edit.Added)knownData.Add(new(owner.Id,field));
        }
    }

    static bool ExactNativeDependency(ReconstructionInputs inputs,(Manifest Manifest,string Path)[] manifests)
    {
        // The existing approved native ObjectModel pack has known runtime
        // descriptor semantics. Other authored dependency code is not
        // silently assumed incapable of using a changed project ABI.
        if(manifests.Any(row=>row.Manifest.Namespace!=manifests[0].Manifest.Namespace&&row.Manifest.Namespace is not ("Confectory.ObjectModel" or "Confectory.Build.DotNet")))return false;
        var model=manifests.SingleOrDefault(row=>row.Manifest.Namespace=="Confectory.ObjectModel");
        if(model.Manifest is null)return false;
        string dir=DeclarationInventory.DirectoryPart(model.Path).Replace('\\','/');
        if(dir.Length==0)return false;
        string prefix=dir+"/";
        var assembly=typeof(PropertySchemaMigration).Assembly;
        var resources=assembly.GetManifestResourceNames().Where(name=>name.StartsWith("PropertyFixture.",StringComparison.Ordinal)).ToArray();
        var expected=resources.Select(name=>prefix+name["PropertyFixture.".Length..]).ToHashSet(StringComparer.Ordinal);
        if(!expected.SetEquals(inputs.Files.Keys.Where(path=>path.StartsWith(prefix,StringComparison.Ordinal))))return false;
        foreach(string name in resources)
        {
            using var stream=assembly.GetManifestResourceStream(name)!;using var bytes=new MemoryStream();stream.CopyTo(bytes);
            if(!inputs.Files[prefix+name["PropertyFixture.".Length..]].AsSpan().SequenceEqual(bytes.ToArray()))return false;
        }
        return true;
    }

    internal static PropertySchemaMigration? Admit(ReconstructionInputs? inputs,ObjectCreationSpec? creation,IEnumerable<BlueprintScopeIndex.Scope> scopes,IEnumerable<TargetProjectObject> projection)
    {
        if(inputs?.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope}||creation is not {Pair:true})return null;
        try
        {
            var manifests=inputs.CatalogManifests().ToArray();
            if(manifests.Length==0||!ExactNativeDependency(inputs,manifests))return null;
            var (project,path)=manifests[0];
            var local=project.Elements.Values.Select(locator=>inputs.CatalogDeclaration(path,locator)).ToArray();
            if(local.Any(row=>row.Options.Count!=0||row.Values.Count!=0&&!NativePresentation.OnlyFieldIconMetadata(row)&&
                (row.Kind!="enum"||row.Values.Keys.Any(key=>key is not ("editorEnumProfile" or "editorEnumValues" or "editorEnumNumbers")))))return null;
            foreach(var kind in local.Where(row=>row.Kind=="enum"))_ = InformationEnums.Generate(kind);
            var graphScopes=scopes.ToDictionary(scope=>scope.Id,StringComparer.Ordinal);
            var published=projection.ToDictionary(row=>row.Id,StringComparer.Ordinal);
            if(graphScopes.Count==0||graphScopes.Values.Any(scope=>scope.Observed is not {IsPropertyGraph:true}||scope.Routes is null||scope.Insertion is {Relocation.SequencesOnly:false}||scope.Compound is not null||scope.ReadOnlyTopology))return null;
            // Every project-owned authored implementation has a direct,
            // captured body. Only positively recognized pure expressions
            // may observe values; they cannot access generated type shape,
            // runtime ObjectModel metadata or untracked field names.
            foreach(var implementation in local.Where(row=>row.Kind=="implementation"))
            {
                if(implementation.Parent is not null||implementation.Signature is not { } signature)return null;
                foreach(var (variant,body) in implementation.Bodies)
                {
                    if(body.SourceKind=="csharp")
                    {
                        string relative=DeclarationInventory.OwnedRelative(DeclarationInventory.DirectoryPart(implementation.Loc.File),body.Path,".csbody").Replace('\\','/');
                        if(!inputs.Files.TryGetValue(relative,out var bytes)||!ClosedContractProof.PreserveParameterBody(LegacyRead.Decode(bytes),signature,signature))return null;
                    }
                    else if(body.SourceKind=="blueprint")
                    {
                        if(variant!="common"||!graphScopes.TryGetValue(implementation.Id,out var scope)||scope.Observed is not { } observed)return null;
                        var graph=ObservedBlueprint.ParseObject(observed.GraphBytes);
                        if(BlueprintTree.Nodes(graph).Any(entry=>entry.Node["kind"]?.ToString() is not ("code" or "graph")&&!FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())))return null;
                        foreach(var entry in BlueprintTree.Nodes(graph).Where(entry=>entry.Node["kind"]?.ToString()=="code"))
                        {
                            var nodeSignature=entry.Node["signature"]!.Deserialize<FunctionSignature>(JsonData.Options);
                            if(nodeSignature is null||!observed.Sources.TryGetValue(entry.Key,out var bytes)||
                                !ClosedContractProof.PreserveParameterBody(DirectNodeSave.SourceLiteral(bytes).Text,nodeSignature,nodeSignature))return null;
                        }
                    }
                    else return null;
                }
            }
            var graphs=new Dictionary<string,string[]>(StringComparer.Ordinal);
            var declarations=new Dictionary<string,(Element Schema,Element[] Consumers)>(StringComparer.Ordinal);
            var knownData=new HashSet<RevisionTarget>();
            foreach(var schema in local.Where(row=>row.Kind=="schema"&&row.Parent is null&&row.Fields.Count is >=1 and <32&&
                        NativePresentation.OnlyFieldIconMetadata(row)&&row.Options.Count==0&&row.Fields.Values.Any(ObjectCreationSpec.PropertyPrimitive)&&
                        row.Fields.Values.All(field=>field.Kind is "general" or "compound" or "enum")))
            {
                if(local.Any(row=>row.Id!=schema.Id&&ObjectCreationSpec.References(row,schema.Id,ignoreDirectSchemaUse:true)))continue;
                var users=local.Where(row=>row.Uses.Any(use=>use.Id==schema.Id)).ToArray();
                if(users.Length<2||users.Length>16||users.Any(row=>row.Parent is not null||row.Kind!="object"||
                    row.Uses is not [var use]||use.Kind!="schema"||use.Id!=schema.Id||
                    row.Modules.Count!=0||row.Includes.Count!=0||row.Contains.Count!=0||row.Fields.Count!=0||
                    !row.Data.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(schema.Fields.Keys)||
                    schema.Fields.Where(field=>ObjectCreationSpec.PropertyPrimitive(field.Value)).Any(field=>
                        !row.Data.TryGetValue(field.Key,out var datum)||datum.Origin!=row.Id||datum.Scalar is not { } value||
                        !TargetProjectBaseline.AdmissibleEdit(field.Value.Type,value)))||
                    local.Any(row=>users.Any(user=>row.Parent==user.Id))||
                    users.Any(owner=>!published.TryGetValue(owner.Id,out var projected)||schema.Fields.Where(field=>ObjectCreationSpec.PropertyPrimitive(field.Value))
                        .Any(field=>!projected.Fields.Any(value=>value.Name==field.Key&&value.Type==field.Value.Type&&value.Writable))))continue;
                var affected=new List<string>();bool valid=true;
                foreach(var scope in graphScopes.Values)
                foreach(var (owner,contract) in scope.Observed!.NativePropertyContracts!)
                {
                    if(!contract!["dependencies"]!.AsArray().Any(node=>node?.ToString()==schema.Id))continue;
                    var fields=contract["fields"]!.AsArray();
                    if(contract["schemas"] is not JsonArray direct||direct.Count!=1||direct[0]?.ToString()!=schema.Id||
                        contract["lineage"] is not JsonArray lineage||lineage.Count!=1||lineage[0]?.ToString()!=owner||
                        !users.Any(row=>row.Id==owner)||fields.Count!=schema.Fields.Count||
                        fields.Any(row=>row is null||row["origin"]?.ToString()!=schema.Id||!schema.Fields.TryGetValue(row["name"]!.ToString(),out var native)||
                            row["type"]?.ToString()!=native.Type||row["kind"]?.ToString()!=native.Kind||row["cardinality"]?.ToString()!=native.Cardinality||
                            row["supported"]?.GetValue<bool>()!=true))
                    {valid=false;break;}
                    affected.Add(scope.Id);
                }
                if(!valid||affected.Count==0||affected.Distinct(StringComparer.Ordinal).Count()>8||
                    !ManagedCapturedContract.FieldRemovalEligible(schema,LegacyRead.Decode(inputs.Files[schema.Loc.File]),users,
                        row=>LegacyRead.Decode(inputs.Files[row.Loc.File]),schema.Fields.Where(field=>ObjectCreationSpec.PropertyPrimitive(field.Value)).Select(field=>field.Key)))continue;
                graphs.Add(schema.Id,affected.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray());
                declarations.Add(schema.Id,(schema,users));
                foreach(var user in users)
                foreach(var field in published[user.Id].Fields)
                    if(schema.Fields.Keys.Any(name=>field.Name==name||field.Name==TypedDataCatalog.Prefix+name||
                        field.Name.StartsWith(TypedDataCatalog.PathPrefix+name+"/",StringComparison.Ordinal)))
                        knownData.Add(new(user.Id,field.Name));
            }
            foreach(string schema in declarations.Keys.ToArray())
            {
                var item=declarations[schema];
                if(creation.AdmitMixedPropertySchema(item.Schema,item.Consumers))continue;
                graphs.Remove(schema);declarations.Remove(schema);
                foreach(var owner in item.Consumers)knownData.RemoveWhere(target=>target.ObjectId==owner.Id);
            }
            if(graphs.Count==0)return null;
            var result=new PropertySchemaMigration(graphs,declarations,knownData);
            creation.AttachPropertyLifecycle(graphs.Keys,result.Eligible);return result;
        }
        catch(Exception error)when(error is BuildError or IOException or ArgumentException or InvalidOperationException or JsonException or KeyNotFoundException){return null;}
    }

    internal static (JsonObject Contracts,JsonObject Graph)? Project(ObservedBlueprint observed,JsonObject graph,Edit edit)
    {
        string schema=edit.Schema.Id;
        var contracts=observed.NativePropertyContracts!.DeepClone().AsObject();
        var candidate=graph.DeepClone().AsObject();bool modified=false;
        foreach(var (owner,contract) in contracts)
        {
            if(!contract!["dependencies"]!.AsArray().Any(node=>node?.ToString()==schema))continue;
            if(contract["schemas"] is not JsonArray direct||direct.Count!=1||direct[0]?.ToString()!=schema)return null;
            var fields=contract["fields"]!.AsArray().OfType<JsonObject>().ToDictionary(row=>row["name"]!.ToString(),StringComparer.Ordinal);
            var removed=new Dictionary<string,JsonObject>(StringComparer.Ordinal);
            foreach(string field in edit.Removed)if(!fields.Remove(field,out var row))return null;else removed.Add(field,row);
            foreach(string field in edit.Added)
            {
                if(fields.Keys.Contains(field,StringComparer.OrdinalIgnoreCase)||!edit.Schema.Fields.TryGetValue(field,out var definition))return null;
                // Same canonical row and hash as RuntimeObjectContracts.
                var row=new JsonObject{["id"]=schema+"/field:"+field,["name"]=field,["origin"]=schema,
                    ["kind"]="general",["cardinality"]="single",["type"]=definition.Type,["clrType"]=definition.Type,["supported"]=true};
                row["hash"]=JsonData.Digest(row);fields.Add(field,row);
            }
            if(!fields.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(edit.Schema.Fields.Keys))return null;
            // Every live property reference is already a native graph
            // node with a canonical field hash. Rename only that exact
            // semantic binding, never authored source or text labels.
            foreach(var entry in BlueprintTree.Nodes(candidate).Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())&&entry.Node["propertyOwner"]?.ToString()==owner))
            {
                string field=entry.Node["field"]!.GetValue<string>();
                if(!removed.TryGetValue(field,out var prior))continue;
                if(!edit.Rename||edit.Added is not [var next]||entry.Node["fieldContractHash"]?.ToString()!=prior["hash"]?.ToString()||
                    fields[next]["type"]?.ToString()!=prior["type"]?.ToString())return null;
                entry.Node["field"]=next;entry.Node["fieldContractHash"]=fields[next]["hash"]!.DeepClone();
            }
            contract["fields"]=new JsonArray(fields.Values.OrderBy(field=>field["name"]!.ToString(),StringComparer.Ordinal).Select(field=>field.DeepClone()).ToArray());
            var descriptor=contract.AsObject();descriptor.Remove("hash");descriptor["hash"]=JsonData.Digest(descriptor);
            modified=true;
        }
        return modified?(contracts,candidate):null;
    }
}
