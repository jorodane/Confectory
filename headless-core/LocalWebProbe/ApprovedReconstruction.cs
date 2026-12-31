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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ObjectSchema = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ManagedPacks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ManagedAuthoring=false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? BrowserTargetDirectory=null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AndroidExport=false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ManagedTopology=false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ManagedInheritance=false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ProjectProviderBodies=false);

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
        "portable" or "windows" or "android" => "Confectory.Build.DotNet::Portable",
        "linux" => "Confectory.Build.DotNet::Linux",
        "browser" => "Confectory.Build.BrowserWasm::Platform",
        _ => throw new InvalidDataException("Unsupported approved build target")
    };

    static void ValidateTargets(Manifest project)
    {
        if (!project.SupportsStandalone || project.Entry is null || project.Targets.Count == 0 ||
            project.Targets.Any(pair => pair.Value.Id != TargetId(pair.Key)))
            throw new InvalidDataException("Standalone project with exact supported native target mappings required");
    }

    public string[] ApprovedTargets()
    {
        var project = new Parser(LegacyRead.Decode(Files[Selection?.Project ?? ProjectFile]), "<approved-project>").ParseManifest();
        ValidateTargets(project);
        return project.Targets.Keys.Order(StringComparer.Ordinal).ToArray();
    }

    public static (DeclarationInventory Inventory, ReconstructionInputs Inputs) AdmitApproved(
        string project, string? implementation, string? cell, Func<string, byte[]> observe, string? expected, bool authored = false, bool compoundChildren = false, bool schemaFields = false, bool dynamicFields = false, string? objectSchema = null,string? managedPacks=null,bool managedAuthoring=false)
    {
        var (inventory, selection, files, _, _, _, _) = Capture(project, implementation, cell, observe, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring,managedAuthoring,managedAuthoring,projectProviders:true);
        var tools = ApprovedToolBytes(selection).ToDictionary(pair=>pair.Key,pair=>JsonData.HashBytes(pair.Value),StringComparer.Ordinal);
        string digest = ApprovalDigest(selection, files, tools);
        // A previous host approval did not grant editable provider bodies.
        // Keep that exact projection when opening an older approved catalog.
        if(expected is not null && expected!=digest && selection.ProjectProviderBodies)
        {
            selection=selection with {ProjectProviderBodies=false};
            digest=ApprovalDigest(selection,files,tools);
        }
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

    // One synchronous, independently verified reconstruction only. Never
    // share a mutable creation context or cache a path across jobs.
    [ThreadStatic] static ReadPass? activePass;
    internal sealed class ReadPass : IDisposable
    {
        readonly ReadPass? outer=activePass;
        internal int Captures,Hits=0;
        internal ReconstructionInputs? Inputs=null;
        internal AuthoredSourceTarget[] Authored=[];
        internal SchemaAddTarget[] Schemas=[];
        internal EditableBlueprint[] Graphs=[];
        internal ObjectCreationSpec? Creation=null;
        internal ReadPass(){activePass=this;}
        public void Dispose(){activePass=outer;}
    }

    void VerifyApprovedSources()
    {
        var selection = Selection!;
        var (_, actual, files, authored, schemas, creation, graphs) = Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files.TryGetValue(Canonical(path), out var bytes) ? bytes :
                throw new InvalidDataException("Missing approved input"), selection.Authored, selection.CompoundChildren, selection.SchemaFields, selection.DynamicFields, selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring,selection.ManagedTopology,selection.ManagedInheritance,selection.ProjectProviderBodies);
        if (actual != selection || files.Count != Files.Count ||
            ToolHashes.Count != ApprovedToolNames(selection).Count() || ApprovedToolNames(selection).Any(name => !ToolHashes.TryGetValue(name, out var hash) || hash.Length != 64) ||
            Approval != ApprovalDigest(actual, files, ToolHashes))
            throw new InvalidDataException("Approved reconstruction input identity changed");
        if(activePass is {} pass)
        {
            pass.Inputs=this;pass.Authored=authored;pass.Schemas=schemas;
            pass.Graphs=graphs;pass.Creation=creation;
        }
    }

    internal sealed record EditableBlueprint(ObservedBlueprint Blueprint,string Path);

    static (DeclarationInventory Inventory, ApprovedProjectSelection Selection, Dictionary<string, byte[]> Files, AuthoredSourceTarget[] Authored, SchemaAddTarget[] Schemas, ObjectCreationSpec? Creation, EditableBlueprint[] Graphs)
        Capture(string projectFile, string? implementation, string? cell, Func<string, byte[]> observe, bool authored, bool compoundChildren, bool schemaFields, bool dynamicFields, string? objectSchema,string? managedPacks=null,bool managedAuthoring=false,bool managedTopology=false,bool managedInheritance=false,bool projectProviders=false)
    {
        if(activePass is {} pass)pass.Captures++;
        if(managedInheritance&&!managedTopology)throw new InvalidDataException("Inherited managed authority requires topology approval");
        if(managedTopology&&!managedAuthoring)throw new InvalidDataException("Managed topology requires explicit authored ownership");
        projectFile = ApprovedPath("", projectFile, ".cproj");
        bool auto=ObjectCreationSpec.Integrated(objectSchema);
        bool multiple=objectSchema==ObjectCreationSpec.MultiScope;
        bool dataOnly=objectSchema==ObjectCreationSpec.DataScope;
        if(managedAuthoring&&managedPacks is null)throw new InvalidDataException("Managed authoring requires explicit managed packs");
        if(managedPacks is not null&&!multiple)throw new InvalidDataException("Managed pack editing requires integrated authored approval");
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
        string? toolDirectory = null,browserDirectory=null;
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
            else if(name=="Confectory.Build.BrowserWasm")
            {
                if(!project.Targets.ContainsKey("browser")||!files[path].AsSpan().SequenceEqual(BrowserTargetResource("pack.cpack")))
                    throw new InvalidDataException("Exact registered BrowserWasm Platform target required");
                browserDirectory=Canonical(Parent(path));
                foreach(var (elementName,element) in pack.Elements)
                {
                    string elementPath=ApprovedPath(Parent(path),element.Path,".celem");
                    if(elementName is not ("Platform" or "Browser")||!Read(elementPath).AsSpan().SequenceEqual(BrowserTargetResource(element.Path)))
                        throw new InvalidDataException("Original embedded BrowserWasm target declaration required");
                }
            }
            else manifests.Add((path, pack));
        }
        if(project.Targets.ContainsKey("browser")!=!string.IsNullOrEmpty(browserDirectory))throw new InvalidDataException("Registered BrowserWasm target required");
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
            return propertyRegistry=new Registry(Path.Combine(root,projectFile),Documents.ForCapturedTree(statistics,root,files),statistics);
        }
        var managed=managedPacks is null?null:ManagedPackScope.Prove(managedPacks,project,manifests.Skip(1).Select(row=>row.Value),declarations.Values.Select(row=>row.Element),managedAuthoring);
        var nativeDeclarations=declarations.ToDictionary(pair=>pair.Key,pair=>pair.Value.Element,StringComparer.Ordinal);
        // An external contract may have a project-owned implementation. Prove
        // the explicit local consumer, module and scope before exposing its
        // isolated common body. Never project the dependency's own sources.
        bool hasProjectProvider=false;
        bool ProjectProvider(Element body)
        {
            if(!projectProviders||!multiple||body.Parent!=null||body.Imports.Count!=0||body.Bodies.Count!=1||
                body.Bodies.GetValueOrDefault("common")?.SourceKind!="csharp"||PackPaths.Namespace(body.Id)!=project.Namespace||
                body.Function is not {} function||PackPaths.Namespace(function)==project.Namespace||
                !project.Dependencies.TryGetValue(PackPaths.Namespace(function),out var dep)||
                !manifests.Any(m=>m.Value.Namespace==PackPaths.Namespace(function)&&m.Value.Version==dep.Version)||
                !nativeDeclarations.TryGetValue(function,out var feature)||feature.Kind!="function"||feature.Parent!=null||
                feature.Signature is not {} signature||signature.Format()!=body.Signature?.Format())return false;
            foreach(var caller in nativeDeclarations.Values.Where(c=>c.Kind=="implementation"&&PackPaths.Namespace(c.Id)==project.Namespace))
            foreach(var import in caller.Imports.Values)
            {
                if(import.Id!=function||import.Scope is not {} scope||!signature.Matches(import.Signature)||
                    PackPaths.Namespace(scope)!=project.Namespace||!nativeDeclarations.TryGetValue(scope,out var owner)||
                    owner.Kind!="object"||owner.Parent!=null||!owner.Provides.TryGetValue(function,out var provider)||
                    provider.Id!=body.Id||provider.Origin!=scope||owner.Modules is not [var module]||
                    PackPaths.Namespace(module.Id)!=project.Namespace||!nativeDeclarations.TryGetValue(module.Id,out var contract)||
                    contract.Kind!="module"||contract.Parent!=null||contract.Includes.Count!=0||
                    !contract.Requires.TryGetValue(function,out var req)||!signature.Matches(req.Signature))continue;
                try
                {
                    var registry=PropertyRegistry();
                    registry.Signature(function,import.Signature,caller.Id,import.Loc);
                    registry.Implementation(function,body.Id,scope,provider.Loc);
                    if(new Planner(registry,"common").ModulesFor(scope).Required.ContainsKey(function))return true;
                }
                catch(BuildError){return false;}
            }
            return false;
        }
        bool DirectManagedBody(Element element)=>managedAuthoring&&managed?.Owns(element.Id)==true&&element.Function is { } function&&
            PackPaths.Namespace(function)==PackPaths.Namespace(element.Id)&&declarations.TryGetValue(function,out var contract)&&
            contract.Element.Kind=="function"&&contract.Element.Parent is null&&contract.Element.Signature is { } signature&&
            signature.Matches(element.Signature)&&contract.Element.Provides.Count==1&&
            contract.Element.Provides.TryGetValue(function,out var provider)&&provider.Id==element.Id;
        bool ScopedManagedBody(Element element,Element feature)=>auto&&multiple&&managedAuthoring&&managed?.Owns(element.Id)==true&&
            element.Parent is null&&element.Function==feature.Id&&feature.Parent is null&&feature.Provides.Count==0&&
            feature.Signature is { } signature&&signature.Format()==element.Signature?.Format()&&FunctionCreation.CopySignature(signature)&&
            PackPaths.Namespace(feature.Id)==PackPaths.Namespace(element.Id)&&
            feature.Modules.Count==0&&feature.Uses.Count==0&&feature.Contains.Count==0&&feature.Includes.Count==0&&feature.Values.Count==0&&
            element.Modules.Count==0&&element.Uses.Count==0&&element.Contains.Count==0&&element.Includes.Count==0&&element.Provides.Count==0&&
            element.Bodies.Count is >=1 and <=4&&element.Bodies.ContainsKey("common")&&
            element.Bodies.Keys.All(key=>key is "common" or "portable" or "windows" or "linux")&&
            declarations.Values.Any(candidate=>candidate.Element.Kind=="module"&&PackPaths.Namespace(candidate.Element.Id)==PackPaths.Namespace(element.Id)&&
                candidate.Element.Parent is null&&candidate.Element.Includes.Count==0&&
                candidate.Element.Requires.TryGetValue(feature.Id,out var requirement)&&requirement.Origin==candidate.Element.Id&&signature.Matches(requirement.Signature)&&
                candidate.Element.Defaults.TryGetValue(feature.Id,out var defaultProvider)&&defaultProvider.Id==element.Id);
        bool ManagedBody(Element element)=>DirectManagedBody(element)||managedInheritance&&managed?.Owns(element.Id)==true&&
            InheritedImplementationProof.Chain(element.Id,nativeDeclarations,PackPaths.Namespace(element.Id)) is not null;
        // A scoped override is admissible only as an immutable dependency
        // of a verified dispatch route, regardless of declaration order.
        var dispatched=new HashSet<string>(StringComparer.Ordinal);
        var overrides=new HashSet<string>(StringComparer.Ordinal);
        foreach (var (id, row) in (auto?declarations.OrderBy(pair=>managedAuthoring&&managed is not null&&managed.Owns(pair.Key)?1:0).ThenBy(pair=>pair.Key,StringComparer.Ordinal):declarations.AsEnumerable()))
        {
            var element = row.Element;
            if (element.Kind != "implementation") continue;
            var inherited=auto&&multiple?InheritedImplementationProof.Chain(id,nativeDeclarations,PackPaths.Namespace(id)):null;
            if ((element.Parent is not null || element.Bodies.Count == 0)&&inherited is null)
                throw new InvalidDataException("Direct or exact local inherited implementation bodies required");
            bool variantGraphs=element.Bodies.Any(pair=>pair.Key!="common"&&pair.Value.SourceKind=="blueprint");
            bool localVariants=variantGraphs&&auto&&multiple&&
                (PackPaths.Namespace(id)==project.Namespace&&element.Function is { } localFunction&&PackPaths.Namespace(localFunction)==project.Namespace||
                 managedTopology&&DirectManagedBody(element));
            if(variantGraphs&&(!multiple||element.Parent is not null||!localVariants&&(
                !project.Dependencies.TryGetValue(PackPaths.Namespace(id),out var variantDependency)||
                manifests.Single(row=>row.Value.Namespace==PackPaths.Namespace(id)).Value.Version!=variantDependency.Version)))
                throw new InvalidDataException("Target Blueprint variants require a direct local declaration or exact external pack");
            foreach (var (variant, body) in element.Bodies)
            {
                bool inactiveExternal=auto&&PackPaths.Namespace(id)!=project.Namespace&&variant is "android" or "browser"&&body.SourceKind=="csharp";
                bool capturedBrowser=browserDirectory is not null&&variant=="browser"&&body.SourceKind=="csharp";
                bool capturedAndroid=project.Targets.ContainsKey("android")&&variant=="android"&&body.SourceKind=="csharp";
                if ((!inactiveExternal&&!capturedBrowser&&!capturedAndroid&&variant is not ("common" or "portable" or "windows" or "linux")) || body.Origin != id)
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
                    if(authored && ProjectProvider(element))
                    {
                        hasProjectProvider=true;
                        authoredTargets.Add(new(new(id,"body:"+variant),path,null,LegacyRead.Decode(bytes)));
                    }
                    else if (authored && (!variantGraphs||element.Function is { } scopedFunction&&declarations.TryGetValue(scopedFunction,out var scopedDecl)&&ScopedManagedBody(element,scopedDecl.Element)&&element.Imports.Count==0) && !inactiveExternal && !capturedBrowser && !capturedAndroid && (ManagedBody(element)||element.Function is { } ownScoped&&declarations.TryGetValue(ownScoped,out var ownDeclaration)&&ScopedManagedBody(element,ownDeclaration.Element)&&(element.Imports.Count==0||NativeScopedMethodImports.Module(element,nativeDeclarations) is not null)||id.StartsWith(project.Namespace + "::", StringComparison.Ordinal) &&
                        (!auto||element.Function is { } function&&function.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                            declarations.TryGetValue(function,out var contract)&&(contract.Element.Parent is null||inherited is not null))))
                        authoredTargets.Add(new(new(id, "body:" + variant), path, null, LegacyRead.Decode(bytes)));
                    continue;
                }
                if (body.SourceKind != "blueprint" || (!auto&&(id != implementation ||
                    !id.StartsWith(project.Namespace + "::", StringComparison.Ordinal) || blueprint is not null)) ||
                    variant != "common"&&!variantGraphs || element.Function is null ||
                    !declarations.TryGetValue(element.Function, out var feature))
                    throw new InvalidDataException("Only admitted direct common Blueprint bodies are supported");
                removalProof=false;
                string candidatePath=ApprovedPath(row.OwnerDirectory, body.Path, ".json");
                byte[] graphBytes = Read(candidatePath);
                var graph = ObservedBlueprint.ParseObject(graphBytes);
                if(graph["profile"]?.ToString()==VirtualCall.FrameProfile){
                    // Immutable external dispatch. Rebuild from captured declarations
                    // only. It is not a project-owned editable serial graph.
                    string ownerPack=PackPaths.Namespace(id);
                    if(!auto||!multiple||ownerPack==project.Namespace||
                       !project.Dependencies.TryGetValue(ownerPack,out var pinned)||
                       manifests.Single(m=>m.Value.Namespace==ownerPack).Value.Version!=pinned.Version||
                       PackPaths.Namespace(feature.Element.Id)!=ownerPack||
                       !feature.Element.Provides.TryGetValue(feature.Element.Id,out var direct)||direct.Id!=id)
                        throw new InvalidDataException("Frame dispatch requires an exact approved external provider");
                    var verified=VirtualCall.VerifyFrame(PropertyRegistry(),element,graph,site=>
                        PackPaths.Namespace(site)!=project.Namespace&&declarations.ContainsKey(site));
                    dispatched.UnionWith(verified.Site.Alternatives.Select(a=>a.Implementation));
                    continue;
                }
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
                if(auto&&multiple&&PackPaths.Namespace(id)!=project.Namespace&&
                   project.Dependencies.TryGetValue(PackPaths.Namespace(id),out var exactVersion)&&
                   manifests.Single(m=>m.Value.Namespace==PackPaths.Namespace(id)).Value.Version==exactVersion.Version&&
                   PackPaths.Namespace(feature.Element.Id)==PackPaths.Namespace(id)&&
                   feature.Element.Provides.TryGetValue(feature.Element.Id,out var standard)&&standard.Id!=id&&
                   BlueprintAsync.Frame(feature.Element)!=null&&element.Imports.Count==0&&element.Parent==null&&
                   element.Bodies.Values.All(b=>b.SourceKind=="blueprint")&&element.Tool==null&&
                   element.Signature?.Format()==feature.Element.Signature?.Format()){
                    var scoped=new ObservedBlueprint(id,"",feature.Text,row.Text,graphBytes,records){BodyTarget=variant};
                    scoped.Lower(graph);
                    overrides.Add(id);
                    continue;
                }
                bool property=ObservedBlueprint.PropertyProfile(graph["profile"]?.ToString());
                bool externalProperty=property&&PackPaths.Namespace(id)!=project.Namespace;
                if(property&&variantGraphs)throw new InvalidDataException("Property graph target variants require separate dependency migration proof");
                if(property&&!multiple)throw new InvalidDataException("Native property graph requires integrated scope");
                if(externalProperty&&(!project.Dependencies.TryGetValue(PackPaths.Namespace(id),out var dependency)||
                    manifests.Single(row=>row.Value.Namespace==PackPaths.Namespace(id)).Value.Version!=dependency.Version))
                    throw new InvalidDataException("External property graph requires exact registered dependency");
                bool scopedNative=!property&&ScopedManagedBody(element,feature.Element);
                string? candidateCell=property||variantGraphs||scopedNative?"":auto?BlueprintCellRemoval.Options(graph)
                    .Where(key=>graph["nodes"]!.AsArray().Any(node=>node?["id"]?.ToString()==key&&node?["kind"]?.ToString()=="graph"))
                    .Order(StringComparer.Ordinal).FirstOrDefault():cell;
                // Multi-scope admission may also capture a native serial root
                // with no removable compound. Empty cell is an immutable
                // view identity, not permission to remove the whole graph.
                if(candidateCell is null&&multiple)candidateCell="";
                if(candidateCell==""&&!multiple)throw new InvalidDataException("Explicit compound scope requires a removable cell");
                if(candidateCell is null)throw new InvalidDataException("Integrated admission supports proven serial compound Blueprints only");
                bool ownerProof=!variantGraphs&&inherited is not null&&
                    (element.Parent is not null||feature.Element.Parent is not null||feature.Element.Provides.GetValueOrDefault(feature.Element.Id)?.Id!=id||element.Bodies.Count!=1);
                var candidate=new ObservedBlueprint(id,candidateCell,feature.Text,row.Text,graphBytes,records){ProvenLocalInheritance=ownerProof,VariantProof=variantGraphs&&!scopedNative,BodyTarget=variant,ScopedNativeProof=scopedNative,ScopedBatchProof=scopedNative&&element.Bodies.Count>1};
                if(!property&&BlueprintTree.Nodes(graph).Any(entry=>entry.Node["kind"]?.ToString()=="call"))
                {
                    if(!multiple||variantGraphs&&!scopedNative||ownerProof||candidateCell!="")
                        throw new InvalidDataException("Captured ordinary call projection requires direct common integrated graph");
                    var registry=PropertyRegistry();
                    var ownerManifest=manifests.Single(item=>item.Value.Namespace==PackPaths.Namespace(id)).Value;
                    var native=new Dictionary<string,string>(StringComparer.Ordinal);
                    foreach(string called in BlueprintTree.Nodes(graph).Where(entry=>entry.Node["kind"]?.ToString()=="call")
                        .Select(entry=>entry.Node["feature"]!.GetValue<string>()).Distinct(StringComparer.Ordinal))
                    {
                        var contract=registry.Get(called,"function",id,element.Loc);
                        var pack=manifests.Single(item=>item.Value.Namespace==PackPaths.Namespace(called)).Value;
                        if(pack.Namespace!=ownerManifest.Namespace&&(!ownerManifest.Dependencies.TryGetValue(pack.Namespace,out var callDependency)||callDependency.Version!=pack.Version)||
                            !declarations.TryGetValue(called,out var declaration)||!BlueprintInsertion.EligibleCall(contract)||
                            !contract.Provides.TryGetValue(called,out var provider)||!declarations.TryGetValue(provider.Id,out var callProvider)||
                            callProvider.Element.Parent is not null||callProvider.Element.Function!=called||!contract.Signature!.Matches(callProvider.Element.Signature)||
                            !callProvider.Element.Bodies.ContainsKey("common")||PackPaths.Namespace(provider.Id)!=pack.Namespace)
                            throw new InvalidDataException("Exact captured ordinary call dependency required");
                        native.Add(called,declaration.Text);
                    }
                    candidate=candidate with{ImportedCalls=true,CallContracts=native};
                }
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
                    if(properties.Count==0||externalProperty&&properties.Any(pair=>PackPaths.Namespace(pair.Key)!=PackPaths.Namespace(id)))
                        throw new InvalidDataException("Native property graph has no owned property receiver contract");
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
                bool selected=scopedNative||localVariants||!variantGraphs&&(!auto||externalProperty||ManagedBody(element)&&!property||
                    (multiple||blueprint is null)&&id.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                    feature.Element.Id.StartsWith(project.Namespace+"::",StringComparison.Ordinal)&&
                    (!multiple||feature.Element.Parent is null||inherited is not null));
                if(selected)
                {
                    graphs.Add(new(candidate,candidatePath));
                    if(blueprint is null)
                    {
                        blueprint=candidate;graphPath=candidatePath;
                        if(auto){implementation=id;cell=candidateCell;compoundChildren=true;}
                    }
                    if(authored&&!externalProperty)
                        foreach(var (key,bytes) in records)
                            if(compoundChildren||!key.StartsWith(candidateCell+"/",StringComparison.Ordinal))
                            {
                                authoredTargets.Add(new(new(candidate.ScopeId,"node:"+key),nodePaths[key],key,DirectNodeSave.RegionLiteral(bytes,"source").Text));
                                if(ObservedBlueprint.ParseObject(bytes).ContainsKey("helpers"))
                                    authoredTargets.Add(new(new(candidate.ScopeId,"node-helper:"+key),nodePaths[key],key,
                                        DirectNodeSave.RegionLiteral(bytes,"helpers").Text,"helpers"));
                            }
                }
            }
        }
        if(!overrides.IsSubsetOf(dispatched))throw new InvalidDataException("Unbound frame override");
        if(graphs.Any(row=>row.Blueprint.IsPropertyGraph&&PackPaths.Namespace(row.Blueprint.Implementation)!=project.Namespace))
        {
            var model=manifests.SingleOrDefault(row=>row.Value.Namespace=="Confectory.ObjectModel");
            if(model.Value is null)throw new InvalidDataException("Exact native ObjectModel dependency required");
            _=NativePackRequirements.ObjectModel(model.Value,Path.GetFileName(model.Path),name=>
                files.TryGetValue(ApprovedPath(Parent(model.Path),name,Path.GetExtension(name)),out var bytes)?bytes:
                throw new InvalidDataException("Missing captured native ObjectModel input"));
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
        if(dataOnly&&(!removalProof||elements.Any(row=>row.Options.Count!=0||row.Values.Count!=0&&!NativeProjectView.ClosedPresentation(row))||creationScope is null))
            throw new InvalidDataException("Integrated data-only lifetime requires a local literal-only project without opaque metadata");
        var creation = creationScope is null ? null : ObjectCreationSpec.Admit(project, projectFile, creationScope, elements, files.Keys, removalProof, entryAnchor,dataOnly,files);
        return (inventory, new(projectFile, toolDirectory, implementation, cell, graphPath, authored, compoundChildren, schemaFields, dynamicFields, objectSchema,managedPacks,managedAuthoring,browserDirectory,project.Targets.ContainsKey("android"),managedTopology,managedInheritance,hasProjectProvider),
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
    // Exact registered contract inventory; the per-implementation NativeCallScopes
    // projection enforces direct dependencies and exact versions, including on replay.
    // The actual Builder still owns native provider selection.
    internal Dictionary<string,string> CallContracts(bool projectInheritance=false)
    {
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        var manifests=CatalogManifests().ToArray();
        if(manifests.Length==0)return result;
        foreach(var (manifest,path) in manifests)
        {
            if(manifest.Namespace=="Confectory.Build.DotNet")continue;
            Dictionary<string,Element>? local=null;
            foreach(var (name,locator) in manifest.Elements.Where(item=>item.Value.Kind=="function"))
            {
                string relative=ApprovedPath(DeclarationInventory.DirectoryPart(path),locator.Path,".celem");
                string source=LegacyRead.Decode(Files[relative]);
                var feature=new Parser(source,relative).ParseElement();
                if(!BlueprintInsertion.EligibleCall(feature,NominalTypes())||!feature.Provides.TryGetValue(feature.Id,out var provider)||
                    PackPaths.Namespace(provider.Id)!=manifest.Namespace||
                    !manifest.Elements.TryGetValue(provider.Id.Split("::")[1],out var registered)||registered.Kind!="implementation")continue;
                var body=CatalogDeclaration(path,registered);
                if(body.Function!=feature.Id||!feature.Signature!.Matches(body.Signature))continue;
                if(body.Parent is null)
                {
                    if(!body.Bodies.ContainsKey("common"))continue;
                }
                else
                {
                    // Only a local, single-provider root contract. Reuse the same chain
                    // proof as target editing. Never publish a parent as a new callee.
                    if(!projectInheritance||Selection is not {Authored:true} selection||selection.Project!=path||
                       !ObjectCreationSpec.Integrated(selection.ObjectSchema)||body.Id!=provider.Id||
                       feature.Id!=manifest.Namespace+"::"+name||feature.Signature.Args.Any(a=>a.Mode is not null))continue;
                    local??=manifest.Elements.Where(e=>e.Value.Kind is "function" or "implementation")
                        .ToDictionary(e=>manifest.Namespace+"::"+e.Key,e=>CatalogDeclaration(path,e.Value),StringComparer.Ordinal);
                    if(InheritedImplementationProof.Chain(body.Id,local,manifest.Namespace) is not {Length:>1} chain||
                       chain.Any(impl=>impl.Bodies.Any(pair=>pair.Value.SourceKind!="csharp"||
                           pair.Key is not ("common" or "windows" or "linux"))))continue;
                }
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
        if(activePass is {} pass&&ReferenceEquals(pass.Inputs,this))
        {
            pass.Hits++;
            return pass.Graphs.ToArray();
        }
        return Capture(selection.Project,selection.Implementation,selection.Cell,path=>Files[Canonical(path)],
            selection.Authored,selection.CompoundChildren,selection.SchemaFields,selection.DynamicFields,selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring,selection.ManagedTopology,selection.ManagedInheritance,selection.ProjectProviderBodies).Graphs;
    }
    public AuthoredSourceTarget[] AuthoredTargets()
    {
        if (Selection is not { Authored: true } selection) return [];
        if(activePass is {} pass&&ReferenceEquals(pass.Inputs,this))
        {
            pass.Hits++;
            return pass.Authored.ToArray();
        }
        return Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], true, selection.CompoundChildren, selection.SchemaFields, selection.DynamicFields, selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring,selection.ManagedTopology,selection.ManagedInheritance,selection.ProjectProviderBodies).Authored;
    }
    public SchemaAddTarget[] SchemaAddTargets()
    {
        if (Selection is not { SchemaFields: true } selection) return [];
        if(activePass is {} pass&&ReferenceEquals(pass.Inputs,this))
        {
            pass.Hits++;
            return pass.Schemas.ToArray();
        }
        return Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], selection.Authored, selection.CompoundChildren, true, selection.DynamicFields, selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring,selection.ManagedTopology,selection.ManagedInheritance,selection.ProjectProviderBodies).Schemas;
    }
    public ObjectCreationSpec? ObjectCreation()
    {
        if (Selection is not { ObjectSchema: not null } selection) return null;
        // ObjectCreationSpec acquires mutable state. Consume the verified
        // instance once and construct fresh instances for any later readers.
        if(activePass is {Creation:{} admitted} pass&&ReferenceEquals(pass.Inputs,this))
        {
            pass.Hits++;pass.Creation=null;
            admitted.EnableManagedOwners(this);
            return admitted;
        }
        var result=Capture(selection.Project, selection.Implementation, selection.Cell,
            path => Files[Canonical(path)], selection.Authored, selection.CompoundChildren, selection.SchemaFields,
            selection.DynamicFields, selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring,selection.ManagedTopology,selection.ManagedInheritance,selection.ProjectProviderBodies).Creation;
        result?.EnableManagedOwners(this);return result;
    }
}
