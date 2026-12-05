using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

internal sealed record ApprovedProjectSelection(string Project, string TargetDirectory,
    string? Implementation, string? Cell, string? GraphPath,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Authored = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool CompoundChildren = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool SchemaFields = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool DynamicFields = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ObjectSchema = null);

internal sealed partial record ReconstructionInputs
{
    static string Canonical(string path) => path.Replace(Path.DirectorySeparatorChar, '/');

    static string ApprovedPath(string parent, string path, string extension)
    {
        string relative = Canonical(DeclarationInventory.OwnedRelative(parent, path, extension));
        if (relative.Split('/').Any(part => !DeclarationInventory.WindowsComponent(part) ||
            part.Equals(".confectory", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Build inputs must be outside editor metadata");
        return relative;
    }

    // Only registry locators may point to siblings within the host-selected
    // root. Leading parent segments are resolved lexically; no other traversal
    // or arbitrary filesystem discovery is allowed.
    static string RegistryPath(string parent, string path)
    {
        var segments = Canonical(parent).Split('/', StringSplitOptions.RemoveEmptyEntries).ToList();
        while (path.StartsWith("../", StringComparison.Ordinal))
        {
            if (segments.Count == 0) throw new InvalidDataException("Registry escapes the approved source root");
            segments.RemoveAt(segments.Count - 1);
            path = path[3..];
        }
        return ApprovedPath(string.Join("/", segments), path, ".cpack");
    }

    static string TargetId(string target) => target switch
    {
        "portable" or "windows" => "Confectory.Build.DotNet::Portable",
        "linux" => "Confectory.Build.DotNet::Linux",
        _ => throw new InvalidDataException("Unsupported approved build target")
    };

    static void ValidateTargets(Manifest project)
    {
        if (!project.SupportsStandalone || project.Entry is null || project.Targets.Count == 0 ||
            project.Targets.Any(pair => pair.Value.Id != TargetId(pair.Key)))
            throw new InvalidDataException("Standalone project with existing .NET target mappings required");
    }

    public string[] ApprovedTargets()
    {
        var project = new Parser(LegacyRead.Decode(Files[Selection?.Project ?? ProjectFile]), "<approved-project>").ParseManifest();
        ValidateTargets(project);
        return project.Targets.Keys.Order(StringComparer.Ordinal).ToArray();
    }

    public static (DeclarationInventory Inventory, ReconstructionInputs Inputs) AdmitApproved(
        string project, string? implementation, string? cell, Func<string, byte[]> observe, string? expected, bool authored = false, bool compoundChildren = false, bool schemaFields = false, bool dynamicFields = false, string? objectSchema = null)
    {
        var (inventory, selection, files, _, _, _, _) = Capture(project, implementation, cell, observe, authored, compoundChildren, schemaFields, dynamicFields, objectSchema);
        var tools = ToolNames.ToDictionary(name => name, name => JsonData.HashBytes(Resource(name)), StringComparer.Ordinal);
        string digest = ApprovalDigest(selection, files, tools);
        if (expected is not null && expected != digest)
            throw new InvalidDataException("Host input approval digest differs from observed project");
        return (inventory, new(files, tools, selection, digest));
    }

    static string ApprovalDigest(ApprovedProjectSelection selection, Dictionary<string, byte[]> files, Dictionary<string, string> tools) =>
        JsonData.Digest(new
        {
            format = "approved-overlay-project-v1", selection,
            files = files.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair =>
                new { path = pair.Key, hash = JsonData.HashBytes(pair.Value) }).ToArray(),
            tools = tools.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray()
        });

    void VerifyApprovedSources()
    {
        var selection = Selection!;
        var (_, actual, files, _, _, _, _) = Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files.TryGetValue(Canonical(path), out var bytes) ? bytes :
                throw new InvalidDataException("Missing approved input"), selection.Authored, selection.CompoundChildren, selection.SchemaFields, selection.DynamicFields, selection.ObjectSchema);
        if (actual != selection || files.Count != Files.Count ||
            ToolHashes.Count != ToolNames.Length || ToolNames.Any(name => !ToolHashes.TryGetValue(name, out var hash) || hash.Length != 64) ||
            Approval != ApprovalDigest(actual, files, ToolHashes))
            throw new InvalidDataException("Approved reconstruction input identity changed");
    }

    internal sealed record EditableBlueprint(ObservedBlueprint Blueprint,string Path);

    static (DeclarationInventory Inventory, ApprovedProjectSelection Selection, Dictionary<string, byte[]> Files, AuthoredSourceTarget[] Authored, SchemaAddTarget[] Schemas, ObjectCreationSpec? Creation, EditableBlueprint[] Graphs)
        Capture(string projectFile, string? implementation, string? cell, Func<string, byte[]> observe, bool authored, bool compoundChildren, bool schemaFields, bool dynamicFields, string? objectSchema)
    {
        projectFile = ApprovedPath("", projectFile, ".cproj");
        bool auto=ObjectCreationSpec.Integrated(objectSchema);
        bool multiple=objectSchema==ObjectCreationSpec.MultiScope;
        bool dataOnly=objectSchema==ObjectCreationSpec.DataScope;
        if(auto)
        {
            // Replay derives the same selected anchor and Blueprint from
            // exact captured bytes, rather than trusting caller-supplied IDs.
            authored=!dataOnly;compoundChildren=false;implementation=null;cell=null;
        }
        if (objectSchema is not null && schemaFields)
            throw new InvalidDataException("Object creation and sole-consumer schema edits require separate approval scopes");
        if (dynamicFields && !schemaFields)
            throw new InvalidDataException("Dynamic field targets require schema-field scope");
        if (compoundChildren && (!authored || implementation is null))
            throw new InvalidDataException("Compound child editing requires authored and selected Blueprint scope");
        if ((implementation is null) != (cell is null))
            throw new InvalidDataException("Both Blueprint implementation and compound cell are required");
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        byte[] Read(string path)
        {
            if (!paths.Add(path)) throw new InvalidDataException("Duplicate or shared build input path");
            byte[] bytes = observe(path.Replace('/', Path.DirectorySeparatorChar));
            files.Add(path, bytes);
            return bytes;
        }
        Manifest ReadManifest(string path, string kind)
        {
            var manifest = new Parser(LegacyRead.Decode(Read(path)), path).ParseManifest();
            if (manifest.Kind != kind) throw new InvalidDataException("Unexpected manifest kind");
            return manifest;
        }
        string Parent(string path) => DeclarationInventory.DirectoryPart(path);
        var project = ReadManifest(projectFile, "project");
        ValidateTargets(project);
        var manifests = new List<(string Path, Manifest Value)> { (projectFile, project) };
        string? toolDirectory = null;
        foreach (var (name, locator) in project.Registry)
        {
            string path = RegistryPath(Parent(projectFile), locator.Path);
            var pack = ReadManifest(path, "pack");
            if (pack.Namespace != name) throw new InvalidDataException("Registered pack identity mismatch");
            if (name == "Confectory.Build.DotNet")
            {
                if (!files[path].AsSpan().SequenceEqual(Resource("pack.cpack")))
                    throw new InvalidDataException("Original embedded target manifest required");
                toolDirectory = Canonical(Parent(path));
                foreach (var (elementName, element) in pack.Elements)
                {
                    string elementPath = ApprovedPath(Parent(path), element.Path, ".celem");
                    if (elementName is not ("Portable" or "Linux") ||
                        !Read(elementPath).AsSpan().SequenceEqual(Resource(element.Path)))
                        throw new InvalidDataException("Original embedded target declaration required");
                }
            }
            else manifests.Add((path, pack));
        }
        if (string.IsNullOrEmpty(toolDirectory))
            throw new InvalidDataException("A registered local target directory is required");
        var declarations = new Dictionary<string, (Element Element, string Text, string OwnerDirectory)>(StringComparer.Ordinal);
        foreach (var (manifestPath, manifest) in manifests)
        foreach (var (name, locator) in manifest.Elements)
        {
            if (locator.Kind is not ("schema" or "object" or "function" or "implementation" or "enum" or "module" or "category" or "concept") && !(locator.Kind is "view" or "stage"&&ObjectCreationSpec.Integrated(objectSchema)))
                throw new InvalidDataException("Unsupported approved project declaration kind");
            string path = ApprovedPath(Parent(manifestPath), locator.Path, ".celem");
            string text = LegacyRead.Decode(Read(path));
            var element = new Parser(text, path).ParseElement();
            if (element.Id != manifest.Namespace + "::" + name || element.Kind != locator.Kind || element.Tool is not null)
                throw new InvalidDataException("Registered declaration identity differs");
            declarations.Add(element.Id, (element, text, Parent(manifestPath)));
        }
        // Closed removal proof: no editable/opaque authored code, external
        // pack input or Blueprint. Literal-return-only bodies cannot
        // address a newly created schema or any of its fields.
        bool removalProof = !authored && manifests.Count==1;
        var authoredTargets = new List<AuthoredSourceTarget>();
        ObservedBlueprint? blueprint = null;
        var graphs=new List<EditableBlueprint>();
        string? graphPath = null;
        // Native dependency packs may include inert browser/Android
        // alternate bodies. Capture their exact bytes too, but never grant
        // editing or target execution. Only the same external implementation
        // may reuse an identical unsupported alternate locator (as in the
        // original ProjectExecution pack), never a local or common body.
        var inactiveBodyOwners=new Dictionary<string,string>(StringComparer.Ordinal);
        Registry? propertyRegistry=null;
        Registry PropertyRegistry()
        {
            if(propertyRegistry is not null)return propertyRegistry;
            // Exact captured declaration bytes only, no source IO or execution.
            string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-property-catalog-"+Guid.NewGuid().ToString("N"));
            var statistics=new BuildStatistics();
            return propertyRegistry=new Registry(Path.Combine(root,projectFile),new Documents("",statistics,path=>
                files.TryGetValue(Canonical(Path.GetRelativePath(root,path)),out var bytes)?bytes:
                    throw new InvalidDataException("Unapproved property contract input")),statistics);
        }
        foreach (var (id, row) in (auto?declarations.OrderBy(pair=>pair.Key,StringComparer.Ordinal):declarations.AsEnumerable()))
        {
            var element = row.Element;
            if (element.Kind != "implementation") continue;
            if (element.Parent is not null || element.Bodies.Count == 0)
                throw new InvalidDataException("Direct implementation bodies required");
            foreach (var (variant, body) in element.Bodies)
            {
                bool inactiveExternal=auto&&PackPaths.Namespace(id)!=project.Namespace&&variant is "android" or "browser"&&body.SourceKind=="csharp";
                if ((!inactiveExternal&&variant is not ("common" or "portable" or "windows" or "linux")) || body.Origin != id)
                    throw new InvalidDataException("Unsupported implementation target variant");
                if (body.SourceKind == "csharp")
                {
                    string path = ApprovedPath(row.OwnerDirectory, body.Path, ".csbody");
                    byte[] bytes;
                    if(inactiveExternal&&inactiveBodyOwners.TryGetValue(path,out var owner)&&owner==id)
                        bytes=files[path];
                    else
                    {
                        bytes=Read(path);
                        if(inactiveExternal)inactiveBodyOwners.Add(path,id);
                    }
                    if(!System.Text.RegularExpressions.Regex.IsMatch(LegacyRead.Decode(bytes).Trim(),
                        @"\Areturn(?: (?:-?[0-9]{1,9}|true|false))?;\z",
                        System.Text.RegularExpressions.RegexOptions.CultureInvariant))removalProof=false;
                    if (authored && id.StartsWith(project.Namespace + "::", StringComparison.Ordinal) &&
                        (!auto||element.Function is { } function&&function.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                            declarations.TryGetValue(function,out var contract)&&contract.Element.Parent is null))
                        authoredTargets.Add(new(new(id, "body:" + variant), path, null, LegacyRead.Decode(bytes)));
                    continue;
                }
                if (body.SourceKind != "blueprint" || (!auto&&(id != implementation ||
                    !id.StartsWith(project.Namespace + "::", StringComparison.Ordinal) || blueprint is not null)) ||
                    variant != "common" || element.Function is null ||
                    !declarations.TryGetValue(element.Function, out var feature))
                    throw new InvalidDataException("Only admitted direct common Blueprint bodies are supported");
                removalProof=false;
                string candidatePath=ApprovedPath(row.OwnerDirectory, body.Path, ".json");
                byte[] graphBytes = Read(candidatePath);
                var graph = ObservedBlueprint.ParseObject(graphBytes);
                var records = new Dictionary<string, byte[]>(StringComparer.Ordinal);
                var nodePaths=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach (var node in BlueprintTree.Nodes(graph).Where(node => node.Node["kind"]?.ToString() == "code"))
                {
                    string path = node.Node["implementation"]?.GetValue<string>() ?? throw new InvalidDataException("Missing node record");
                    if (!path.EndsWith(".node.json", StringComparison.Ordinal))
                        throw new InvalidDataException("Expected authored node record");
                    string recordPath = ApprovedPath(Parent(candidatePath), path, ".json");
                    byte[] bytes = Read(recordPath);
                    records.Add(node.Key, bytes);nodePaths.Add(node.Key,recordPath);
                }
                bool property=ObservedBlueprint.PropertyProfile(graph["profile"]?.ToString());
                if(property&&(!multiple||PackPaths.Namespace(id)!=project.Namespace))
                    throw new InvalidDataException("Native property graph requires locally owned integrated scope");
                string? candidateCell=property?"":auto?BlueprintCellRemoval.Options(graph)
                    .Where(key=>graph["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==key&&node?["kind"]?.ToString()=="graph"))
                    .Order(StringComparer.Ordinal).FirstOrDefault():cell;
                // Multi-scope admission may also capture a native serial root
                // with no removable compound. Empty cell is an immutable
                // view identity, not permission to remove the whole graph.
                if(candidateCell is null&&multiple)candidateCell="";
                if(candidateCell==""&&!multiple)throw new InvalidDataException("Explicit compound scope requires a removable cell");
                if(candidateCell is null)throw new InvalidDataException("Integrated admission supports proven serial compound Blueprints only");
                var candidate=new ObservedBlueprint(id,candidateCell,feature.Text,row.Text,graphBytes,records);
                if(property)
                {
                    var registry=PropertyRegistry();
                    var native=new Dictionary<string,string>(StringComparer.Ordinal);
                    foreach(var (alias,import) in element.Imports)
                    {
                        var contract=registry.Get(import.Id,"function",id,import.Loc);
                        if(alias!=FeatureBlueprint.ImportAlias(import.Id)||import.Scope is not null||
                            !import.Signature.Matches(contract.Signature)||!declarations.TryGetValue(import.Id,out var declaration)||
                            contract.Parent is not null||!native.TryAdd(import.Id,declaration.Text))
                            throw new InvalidDataException("Native property imports require exact canonical declared contracts");
                    }
                    var properties=RuntimeObjectContracts.ForGraph(registry,id,graph);
                    if(properties.Count==0)throw new InvalidDataException("Native property graph has no property receiver contract");
                    // Support the original primitive live storage profile first.
                    // Never manufacture a reference or treat declaration data as an instance.
                    foreach(var node in BlueprintTree.Nodes(graph).Where(entry=>FeatureBlueprint.IsPropertyNode(entry.Node["kind"]?.ToString())))
                    {
                        var owner=properties[node.Node["propertyOwner"]!.GetValue<string>()]!;
                        var field=owner["fields"]!.AsArray().SingleOrDefault(f=>f?["name"]?.ToString()==node.Node["field"]?.ToString());
                        if(field is null||!ObservedBlueprint.SupportedPropertyField(field))
                            throw new InvalidDataException("Native property graph uses unsupported live field");
                    }
                    candidate=candidate with{NativePropertyImports=native,NativePropertyContracts=properties};
                }
                candidate.Verify();
                // Capture every admissible graph for the real Builder.
                // The new scope admits each owned implementation; the old
                // scope must retain its exact first-graph approval and journal.
                bool selected=!auto||(multiple||blueprint is null)&&id.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                    feature.Element.Id.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                    (!multiple||feature.Element.Parent is null);
                if(selected)
                {
                    graphs.Add(new(candidate,candidatePath));
                    if(blueprint is null)
                    {
                        blueprint=candidate;graphPath=candidatePath;
                        if(auto){implementation=id;cell=candidateCell;compoundChildren=true;}
                    }
                    if(authored)
                        foreach(var (key,bytes) in records)
                            if(compoundChildren||!key.StartsWith(candidateCell+"/",StringComparison.Ordinal))
                                authoredTargets.Add(new(new(id,"node:"+key),nodePaths[key],key,DirectNodeSave.SourceLiteral(bytes).Text));
                }
            }
        }
        if (implementation is not null && blueprint is null)
            throw new InvalidDataException("Selected Blueprint was not found");
        var inventory = new DeclarationInventory(projectFile,
            string.IsNullOrWhiteSpace(project.Description) ? project.Namespace : project.Description,
            declarations.Values.Where(row => row.Element.Kind == "object").Select(row => row.Element.Id).Order(StringComparer.Ordinal).ToArray(),
            declarations.Values.Where(row => row.Element.Kind == "schema").Select(row => row.Element.Id).Order(StringComparer.Ordinal).ToArray(), blueprint);
        if (authoredTargets.Any(target => !AuthoredSourceTarget.Valid(target.Text)))
            throw new InvalidDataException("Authored source exceeds text editing limits");
        var schemaTargets = schemaFields ? SchemaAddTarget.Eligible(project.Namespace, declarations.Values.Select(row => row.Element).ToArray()) : [];
        string? creationScope=objectSchema;
        var elements=declarations.Values.Select(row=>row.Element).ToArray();
        bool entryAnchor=false;
        if(auto)
        {
            string? anchor=elements.Where(element=>element.Kind=="object"&&
                PackPaths.Namespace(element.Id)==project.Namespace&&element.Parent is null&&
                !declarations.Values.Any(row=>row.Element.Parent==element.Id))
                .Select(element=>element.Id).Order(StringComparer.Ordinal).FirstOrDefault();
            if(anchor is null&&multiple&&ObjectCreationSpec.InitialEntryAnchor(project,elements) is { } entry&&
                authoredTargets.Any(target=>target.Target.ObjectId==entry&&target.Target.FieldId=="body:common"))
            {
                anchor=entry;entryAnchor=true;
            }
            creationScope=anchor is null?null:ObjectCreationSpec.PairScope+anchor;
        }
        // The new data-only integrated scope admits no executable edits,
        // opaque metadata or unknown packs. The same exact scope is verified
        // again on replay, not inferred from the current filesystem.
        if(dataOnly&&(!removalProof||elements.Any(row=>row.Values.Count!=0||row.Options.Count!=0)||creationScope is null))
            throw new InvalidDataException("Integrated data-only lifetime requires a local literal-only project without opaque metadata");
        var creation = creationScope is null ? null : ObjectCreationSpec.Admit(project, projectFile, creationScope, elements, files.Keys, removalProof, entryAnchor,dataOnly);
        return (inventory, new(projectFile, toolDirectory, implementation, cell, graphPath, authored, compoundChildren, schemaFields, dynamicFields, objectSchema),
            files, authoredTargets.ToArray(), schemaTargets, creation, graphs.ToArray());
    }
    internal IEnumerable<(Manifest Manifest,string Path)> CatalogManifests()
    {
        if(Selection is not { } selection)yield break;
        var project=new Parser(LegacyRead.Decode(Files[selection.Project]),selection.Project).ParseManifest();
        yield return (project,selection.Project);
        foreach(var (name,locator) in project.Registry.OrderBy(row=>row.Key,StringComparer.Ordinal))
        {
            string path=RegistryPath(DeclarationInventory.DirectoryPart(selection.Project),locator.Path);
            var pack=new Parser(LegacyRead.Decode(Files[path]),path).ParseManifest();
            if(pack.Namespace!=name)throw new InvalidDataException("Catalog pack identity mismatch");
            yield return (pack,path);
        }
    }
    // Only local/direct registered dependencies with an exact declared version
    // and a direct default provider. The actual Builder still owns selection.
    internal Dictionary<string,string> CallContracts()
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        var manifests=CatalogManifests().ToArray();
        if(manifests.Length==0)return result;
        var project=manifests[0].Manifest;
        foreach(var (manifest,path) in manifests)
        {
            if(manifest.Namespace=="Confectory.Build.DotNet"||
                manifest!=project&&(!project.Dependencies.TryGetValue(manifest.Namespace,out var dependency)||dependency.Version!=manifest.Version))continue;
            foreach(var (name,locator) in manifest.Elements.Where(item=>item.Value.Kind=="function"))
            {
                string relative=ApprovedPath(DeclarationInventory.DirectoryPart(path),locator.Path,".celem");
                string source=LegacyRead.Decode(Files[relative]);
                var feature=new Parser(source,relative).ParseElement();
                if(!BlueprintInsertion.EligibleCall(feature,NominalTypes())||!feature.Provides.TryGetValue(feature.Id,out var provider)||
                    PackPaths.Namespace(provider.Id)!=manifest.Namespace||
                    !manifest.Elements.TryGetValue(provider.Id.Split("::")[1],out var registered)||registered.Kind!="implementation")continue;
                var body=CatalogDeclaration(path,registered);
                if(body.Parent is not null||body.Function!=feature.Id||!feature.Signature!.Matches(body.Signature)||!body.Bodies.ContainsKey("common"))continue;
                result.Add(feature.Id,source);
            }
        }
        return result;
    }

    ReferenceFieldCatalog? referenceFields,functionReferenceFields;
    internal ReferenceFieldCatalog ReferenceFields(bool includeFunction=false)=>includeFunction?
        functionReferenceFields??=ReferenceFieldCatalog.Admit(this,true):referenceFields??=ReferenceFieldCatalog.Admit(this);

    TypedDataCatalog? typedData;
    internal TypedDataCatalog? TypedData()=>typedData??=TypedDataCatalog.Admit(this);
    RigAssetCatalog? rigAssets;
    bool rigAssetsObserved;
    internal RigAssetCatalog? RigAssets()
    {
        if(!rigAssetsObserved){rigAssets=RigAssetCatalog.Admit(this);rigAssetsObserved=true;}
        return rigAssets;
    }
    NominalTypeCatalog? nominalTypes;
    internal NominalTypeCatalog NominalTypes()=>nominalTypes??=NominalTypeCatalog.Admit(this);

    internal Element CatalogDeclaration(string manifestPath,Locator locator)
    {
        string path=ApprovedPath(DeclarationInventory.DirectoryPart(manifestPath),locator.Path,".celem");
        return new Parser(LegacyRead.Decode(Files[path]),path).ParseElement();
    }
    internal EditableBlueprint[] EditableBlueprints()
    {
        if (Selection is not { } selection) return [];
        return Capture(selection.Project,selection.Implementation,selection.Cell,path=>Files[Canonical(path)],
            selection.Authored,selection.CompoundChildren,selection.SchemaFields,selection.DynamicFields,selection.ObjectSchema).Graphs;
    }
    public AuthoredSourceTarget[] AuthoredTargets()
    {
        if (Selection is not { Authored: true } selection) return [];
        return Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], true, selection.CompoundChildren, selection.SchemaFields, selection.DynamicFields, selection.ObjectSchema).Authored;
    }
    public SchemaAddTarget[] SchemaAddTargets()
    {
        if (Selection is not { SchemaFields: true } selection) return [];
        return Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], selection.Authored, selection.CompoundChildren, true, selection.DynamicFields, selection.ObjectSchema).Schemas;
    }
    public ObjectCreationSpec? ObjectCreation()
    {
        if (Selection is not { ObjectSchema: not null } selection) return null;
        return Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], selection.Authored, selection.CompoundChildren, selection.SchemaFields,
            selection.DynamicFields, selection.ObjectSchema).Creation;
    }
}
