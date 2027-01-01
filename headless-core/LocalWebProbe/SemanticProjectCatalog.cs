using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Catalog definitions are admitted immutable metadata or a confirmed
// schema-state projection. They are never additional writable journal
// targets, and opening them never rereads the original project.
internal sealed class SemanticProjectCatalog
{
    public sealed record Entry(string Id,string Kind,string[] Operations,bool CanWrite,string? Owner,string Ownership,bool Inherited,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? BrowserGroup=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Folder=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Parent=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Schema=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] FunctionDocument? Document=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? DisplayName=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] bool ViewTarget=false,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? ResponsibleHelper=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] long? WorkerRevision=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string[]? TransferPacks=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? TransferredTo=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Icon=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] NativePresentation.PinProjection? PinPresentation=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] Dictionary<string,NativePresentation.SchemaIcon>? FieldIcons=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? PresentationSchema=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] OwnedInformationCatalog.Info? OwnedDefinition=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? ConceptLabels=null);
    public sealed record FunctionVariant(string Target,string SourceKind,string? Owner=null);
    public sealed record FunctionDocument(string Function,string Signature,Parameter[] Inputs,string ReturnType,
        string? Provider,string? Implementation,FunctionVariant[] Variants,string? AsyncCompletion=null,JsonArray? PublicBranches=null);
    readonly Dictionary<string,FunctionDocument> functionDocuments=new(StringComparer.Ordinal);
    readonly Dictionary<string,Dictionary<string,FunctionVariant>> declaredVariants=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> implementationParents=new(StringComparer.Ordinal);
    readonly Dictionary<string,List<string>> implementationChildren=new(StringComparer.Ordinal);
    internal NativeContextAction.Menu ContextMenu{get;private set;}=new([],new(StringComparer.Ordinal));
    public NativeViewSettings ViewSettings{get;private set;}=new([]);
    public NativeProjectView[] ProjectViews(Func<string,bool> visible)=>ViewSettings.Views(visible);
    public FunctionDocument? Document(string id,Func<string,bool> visible)
    {
        if(!functionDocuments.TryGetValue(id,out var document)||!visible(document.Function))return null;
        return document with {Provider=document.Provider is { } provider&&visible(provider)?provider:null,
            Implementation=document.Implementation is { } implementation&&visible(implementation)?implementation:null,
            Variants=(document.Implementation??document.Provider) is { } source&&visible(source)?document.Variants.Where(variant=>variant.Owner is null||visible(variant.Owner)).ToArray():[]};
    }
    public void SetFunctionDocument(string function,string implementation,FunctionSignature signature,bool blueprint,bool scoped=false)
    {
        var variants=new[]{new FunctionVariant("common",blueprint?"blueprint":"csharp",implementation)};
        declaredVariants[implementation]=variants.ToDictionary(variant=>variant.Target,StringComparer.Ordinal);
        var doc=new FunctionDocument(function,signature.Format(),signature.Args.ToArray(),signature.Return,scoped?null:implementation,scoped?implementation:null,variants);
        functionDocuments[function]=doc;functionDocuments[implementation]=doc with {Implementation=implementation};
    }
    public void SetAdditionalProviderDocument(string function,string implementation,FunctionSignature signature,bool blueprint=false,string[]? targets=null)
    {
        var variants=(targets??["common"]).Select(target=>new FunctionVariant(target,blueprint?"blueprint":"csharp",implementation)).ToArray();
        declaredVariants[implementation]=variants.ToDictionary(variant=>variant.Target,StringComparer.Ordinal);
        functionDocuments[implementation]=new(function,signature.Format(),signature.Args.ToArray(),signature.Return,null,implementation,variants);
    }
    FunctionVariant[] EffectiveVariants(string implementation)
    {
        var found=new Dictionary<string,FunctionVariant>(StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);
        for(string? id=implementation;id is not null&&seen.Add(id);id=implementationParents.GetValueOrDefault(id))
            if(declaredVariants.TryGetValue(id,out var local))
                foreach(var variant in local.Values)found.TryAdd(variant.Target,variant);
        return found.Values.OrderBy(variant=>variant.Target,StringComparer.Ordinal).ToArray();
    }
    public string[] SetFunctionVariantPresence(string implementation,string target,bool present,string sourceKind="csharp",string? owner=null)
    {
        if(!declaredVariants.TryGetValue(implementation,out var local))return [];
        if(present)local[target]=new(target,sourceKind,owner??implementation);else local.Remove(target);
        var changed=new HashSet<string>(StringComparer.Ordinal);var seen=new HashSet<string>(StringComparer.Ordinal);var pending=new Queue<string>();pending.Enqueue(implementation);
        while(pending.TryDequeue(out var id))
        {
            if(!seen.Add(id))continue;
            if(functionDocuments.TryGetValue(id,out var doc))
            {
                var variants=EffectiveVariants(id);functionDocuments[id]=doc with {Variants=variants};changed.Add(id);
                if(functionDocuments.TryGetValue(doc.Function,out var feature)&&(feature.Provider==id||feature.Implementation==id))
                {functionDocuments[doc.Function]=feature with {Variants=variants};changed.Add(doc.Function);}
            }
            foreach(string child in implementationChildren.GetValueOrDefault(id)??[])pending.Enqueue(child);
        }
        return changed.Order(StringComparer.Ordinal).ToArray();
    }
    public void AddFunctionVariant(string implementation,string target)=>SetFunctionVariantPresence(implementation,target,true);
    public sealed record Definition(long Version,JsonElement Value);
    public SchemaParentCatalog? SchemaParents{get;private set;}
    public sealed record Relation(string RelationKind,string Id,string Kind);
    readonly Dictionary<string,List<Relation>> relations=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> kinds=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> browserGroups=new(StringComparer.Ordinal);
    readonly Dictionary<string,(string Owner,string Ownership,bool Inherited)> provenance=new(StringComparer.Ordinal);
    string? projectNamespace;
    readonly Dictionary<string,Definition> definitions=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Indented=new(JsonSerializerDefaults.Web){WriteIndented=true};
    readonly bool approved;
    SemanticProjectCatalog(bool approved)=>this.approved=approved;
    public static SemanticProjectCatalog Admit(ReconstructionInputs? inputs,OverlayCompound? compound,bool semanticScope=false,bool activeSchemaParents=false,bool optionalSchemaInheritance=false,bool writableOptionalInheritance=false)
    {
        var catalog=new SemanticProjectCatalog(inputs?.Selection is not null);
        if(inputs?.Selection is { } selection)
        {
            bool integrated=ObjectCreationSpec.Integrated(selection.ObjectSchema);
            var managed=ManagedPackScope.Admit(inputs);
            var declarations=new Dictionary<string,Element>(StringComparer.Ordinal);
            Manifest? project=null;
            foreach(var (manifest,path) in inputs.CatalogManifests())
            {
                bool local=manifest.Kind=="project";
                if(local){catalog.projectNamespace=manifest.Namespace;project=manifest;}
                if(!local&&!integrated)continue;
                string ownership=local?"local":managed?.Owns(manifest.Namespace+"::<pack>")==true?"managed-pack":"registered-pack";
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
                    declarations.Add(id,declaration);
                    string kind=locator.Kind=="implementation"&&declaration.Bodies.Values.Any(body=>body.SourceKind=="blueprint")?"blueprint":locator.Kind;
                    catalog.kinds.Add(id,kind);
                    if(BrowserGroup(declaration) is { } group)catalog.browserGroups.Add(id,group);
                    catalog.provenance.Add(id,(manifest.Namespace,ownership,declaration.Parent is not null));
                    object? view=locator.Kind switch
                    {
                        "category" or "concept" when integrated||semanticScope=>new {id,kind,description=declaration.Description,
                            parent=declaration.Parent,browserGroup=BrowserGroup(declaration),
                            explicitFolder=StringMetadata(declaration,"editorFolder"),
                            uses=declaration.Uses.Select(edge=>new{edge.Id,edge.Kind}).ToArray(),
                            contains=declaration.Contains.Select(edge=>new{edge.Id,edge.Kind}).ToArray()},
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
                        "stage" when integrated=>new {id,kind,description=declaration.Description,parent=declaration.Parent,
                            uses=declaration.Uses.Select(edge=>new{edge.Id,edge.Kind}).ToArray(),contains=declaration.Contains.Select(edge=>new{edge.Id,edge.Kind}).ToArray()},
                        "view" when integrated=>new {id,kind,description=declaration.Description,
                            originalTitle=StringMetadata(declaration,"editorName"),originalRenderer=StringMetadata(declaration,"editorWindow"),
                            originalOpening=StringMetadata(declaration,"editorMain")},
                        _=>null
                    };
                    if(view is not null)catalog.definitions.Add(id,new(1,Text(view)));
                }
            }
            if(integrated||semanticScope)catalog.IndexRelations(declarations);
            if(project is not null)
            {
                Registry? native=null;
                catalog.ContextMenu=NativeContextAction.Discover(project,declarations,
                    id=>(native??=TypedDataCatalog.CapturedRegistry(inputs)).Effective(id));
                catalog.ViewSettings=new(NativeProjectView.Bindings(project,declarations),project,declarations,inputs);
                var implementations=declarations.Values.Where(element=>element.Kind=="implementation"&&element.Function is not null).ToLookup(element=>element.Function!,StringComparer.Ordinal);
                foreach(var impl in declarations.Values.Where(element=>element.Kind=="implementation"))
                {
                    catalog.declaredVariants[impl.Id]=impl.Bodies.ToDictionary(pair=>pair.Key,
                        pair=>new FunctionVariant(pair.Key,pair.Value.SourceKind,impl.Id),StringComparer.Ordinal);
                    if(impl.Parent is { } parent)
                    {
                        catalog.implementationParents[impl.Id]=parent;
                        if(!catalog.implementationChildren.TryGetValue(parent,out var children))catalog.implementationChildren[parent]=children=[];
                        children.Add(impl.Id);
                    }
                    if(impl.Bodies.Count==0&&catalog.EffectiveVariants(impl.Id).Any(v=>v.SourceKind=="blueprint"))catalog.kinds[impl.Id]="blueprint";
                }
                foreach(var impl in declarations.Values.Where(element=>element.Kind=="implementation"))
                    if(catalog.EffectiveVariants(impl.Id).Any(v=>v.SourceKind=="blueprint"))catalog.kinds[impl.Id]="blueprint";
                foreach(var function in declarations.Values.Where(element=>element.Kind=="function"&&element.Signature is not null))
                {
                    var signature=function.Signature!;
                    string? provider=function.Provides.GetValueOrDefault(function.Id)?.Id;
                    FunctionVariant[] Variants(string id)=>catalog.EffectiveVariants(id);
                    var doc=new FunctionDocument(function.Id,signature.Format(),signature.Args.ToArray(),signature.Return,provider,null,provider is null?[]:Variants(provider));
                    catalog.functionDocuments[function.Id]=doc;
                    foreach(var implementation in implementations[function.Id])
                        catalog.functionDocuments[implementation.Id]=doc with {Implementation=implementation.Id,Variants=Variants(implementation.Id)};
                }
                catalog.SchemaParents=SchemaParentCatalog.Admit(project,declarations.Values,integrated,activeSchemaParents,optionalSchemaInheritance,writableOptionalInheritance);
                if(catalog.SchemaParents is { } parentCatalog)
                    foreach(var item in parentCatalog.InitialFields())catalog.SetSchemaInheritance(item.Id,parentCatalog.Parent(item.Id),parentCatalog.Fields(item.Id),1);
            }
        }
        if(compound is not null)catalog.kinds[compound.ObjectId]="blueprint";
        return catalog;
    }
    static string? StringMetadata(Element e,string name)=>e.Values.TryGetValue(name,out var value)&&
        value.Value.ValueKind==JsonValueKind.String?value.Value.GetString():null;
    static string? BrowserGroup(Element e)=>e.Kind switch
    {
        "function" or "implementation"=>"feature",
        "schema" or "enum"=>"info",
        "module"=>"module",
        "category" when e.Values.ContainsKey("editorBrowserGroup")=>
            StringMetadata(e,"editorBrowserGroup") is string group && (group is "concept" or "info" or "feature" or "module")?group:null,
        _=>"concept"
    };
    void IndexRelations(Dictionary<string,Element> declarations)
    {
        void Edge(string from,string to,string relation,string reverse)
        {
            if(!kinds.TryGetValue(from,out var fromKind)||!kinds.TryGetValue(to,out var toKind))return;
            if(!relations.TryGetValue(from,out var forward))relations.Add(from,forward=[]);
            if(!relations.TryGetValue(to,out var back))relations.Add(to,back=[]);
            forward.Add(new(relation,to,toKind));back.Add(new(reverse,from,fromKind));
        }
        foreach(var (id,e) in declarations)
        {
            if(e.Parent is { } parent)Edge(id,parent,"extends","derived");
            foreach(var use in e.Uses)Edge(id,use.Id,"use","used-by");
            foreach(var contain in e.Contains)Edge(id,contain.Id,"contain","contained-by");
            foreach(var module in e.Modules)Edge(id,module.Id,"module","module-user");
            foreach(var include in e.Includes)Edge(id,include.Id,"include","included-by");
            if(e.Function is { } function)Edge(id,function,"implements","implementation");
            // editorFolder is explicit Browser classification metadata, not
            // structural containment, inheritance, or an execution edge.
            // Link only a valid local same-group category; no inferred tree.
            if(StringMetadata(e,"editorFolder") is {Length:>0} folder&&
                declarations.TryGetValue(folder,out var category)&&category.Kind=="category"&&
                PackPaths.Namespace(id)==PackPaths.Namespace(folder)&&BrowserGroup(e) is { } group&&BrowserGroup(category)==group)
                Edge(id,folder,"editor-folder","classified-member");
        }
    }
    // Direct classification projection only; leave inheritance and semantic
    // relation lists unchanged. Reverse adjacency is maintained locally.
    public void MoveClassification(string id,string folder)
    {
        if(relations.TryGetValue(id,out var outgoing))
        {
            foreach(var prior in outgoing.Where(edge=>edge.RelationKind=="editor-folder").ToArray())
                if(relations.TryGetValue(prior.Id,out var reverse))
                    reverse.RemoveAll(edge=>edge.RelationKind=="classified-member"&&edge.Id==id);
            outgoing.RemoveAll(edge=>edge.RelationKind=="editor-folder");
        }
        if(folder.Length==0)return;
        if(!relations.TryGetValue(id,out var forward))relations.Add(id,forward=[]);
        if(!relations.TryGetValue(folder,out var back))relations.Add(folder,back=[]);
        forward.Add(new("editor-folder",folder,kinds[folder]));
        back.Add(new("classified-member",id,kinds[id]));
    }
    public void SetRelationship(string id,string relation,string destination,bool present)
    {
        string reverseKind=relation switch{"contain"=>"contained-by","module"=>"module-user",_=>"used-by"};
        if(!relations.TryGetValue(id,out var forward))relations.Add(id,forward=[]);
        if(!relations.TryGetValue(destination,out var back))relations.Add(destination,back=[]);
        forward.RemoveAll(edge=>edge.RelationKind==relation&&edge.Id==destination);
        back.RemoveAll(edge=>edge.RelationKind==reverseKind&&edge.Id==id);
        if(present){forward.Add(new(relation,destination,kinds[destination]));back.Add(new(reverseKind,id,kinds[id]));}
    }
    public void SetParent(string id,string parent)
    {
        if(relations.TryGetValue(id,out var outgoing))
        {
            foreach(var prior in outgoing.Where(edge=>edge.RelationKind=="extends").ToArray())
                if(relations.TryGetValue(prior.Id,out var reverse))
                    reverse.RemoveAll(edge=>edge.RelationKind=="derived"&&edge.Id==id);
            outgoing.RemoveAll(edge=>edge.RelationKind=="extends");
        }
        if(provenance.TryGetValue(id,out var origin))
            provenance[id]=(origin.Owner,origin.Ownership,parent.Length!=0);
        if(parent.Length==0)return;
        if(!relations.TryGetValue(id,out var forward))relations.Add(id,forward=[]);
        if(!relations.TryGetValue(parent,out var back))relations.Add(parent,back=[]);
        forward.Add(new("extends",parent,kinds[parent]));back.Add(new("derived",id,kinds[id]));
    }
    public JsonElement SemanticDefinition(string id,bool editableDescription,bool editableFolder,bool editableParent=false)
    {
        var value=JsonSerializer.Deserialize<Dictionary<string,JsonElement>>(definitions[id].Value.GetString()!)!;
        if(editableDescription)value.Remove("description");
        if(editableFolder)value.Remove("explicitFolder");
        if(editableParent)value.Remove("parent");
        value.Remove("uses");value.Remove("contains"); // live navigation is authoritative
        return Text(value);
    }
    public Relation[] Navigation(string id,Func<string,bool> visible)=>
        relations.TryGetValue(id,out var edges)?edges.Where(edge=>visible(edge.Id)).Distinct()
            .OrderBy(edge=>edge.RelationKind,StringComparer.Ordinal).ThenBy(edge=>edge.Id,StringComparer.Ordinal).ToArray():[];
    static JsonElement Text(object value)=>JsonSerializer.SerializeToElement(JsonSerializer.Serialize(value,Indented));
    public IEnumerable<string> DefinitionIds=>definitions.Keys;
    public Definition? ReadDefinition(string id)=>definitions.GetValueOrDefault(id);
    public void Register(string id,string kind,string? group=null,string? managedOwner=null)
    {
        kinds[id]=kind;
        if(group is not null)browserGroups[id]=group;
        else browserGroups.TryAdd(id,kind switch {"function" or "implementation" or "blueprint"=>"feature","schema" or "enum"=>"info","module"=>"module",_=>"concept"});
        if(managedOwner is not null)provenance.TryAdd(id,(managedOwner,"managed-pack",false));
        else if(projectNamespace is not null)provenance.TryAdd(id,(projectNamespace,"local",false));
    }
    public bool IsObject(string id)=>kinds.GetValueOrDefault(id)=="object";
    public bool IsSchema(string id)=>kinds.GetValueOrDefault(id)=="schema";
    public object[] SchemaDescriptors(IEnumerable<string> authorized)=>authorized
        .Where(id=>kinds.GetValueOrDefault(id)=="schema"&&definitions.ContainsKey(id)).Order(StringComparer.Ordinal)
        .Select(id=>(object)new {id,version=definitions[id].Version,definition=JsonSerializer.Deserialize<JsonElement>(definitions[id].Value.GetString()!)}).ToArray();
    public void SetSchemaInheritance(string id,string parent,IReadOnlyDictionary<string,SchemaField> fields,long version)
    {
        SetParent(id,parent);
        definitions[id]=new(version,Text(new{
            id,kind="schema",parent=parent.Length==0?null:parent,nominal=NominalTypeCatalog.Information(id),
            fields=fields.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{
                name=row.Key,row.Value.Type,row.Value.Kind,row.Value.Cardinality,origin=row.Value.Origin,direct=row.Value.Origin==id}).ToArray()
        }));
    }
    public bool SetContract(string id,string kind,object definition,long version)
    {
        bool added=!definitions.ContainsKey(id);Register(id,kind);definitions[id]=new(version,Text(definition));return added;
    }
    readonly Dictionary<string,System.Text.Json.Nodes.JsonObject> reusableGraphs=new(StringComparer.Ordinal);
    internal System.Text.Json.Nodes.JsonObject? ReusableGraph(string id)=>reusableGraphs.GetValueOrDefault(id);
    internal void PublishReusablePack(ReusablePackExport.Admission admission,long version)
    {
        var imported=Admit(admission.Inputs,null,true);
        var ids=admission.Ids.ToHashSet(StringComparer.Ordinal);
        var variants=ReusablePackExport.GraphVariants(admission.Inputs,admission.Parts);
        foreach(var id in ids.Where(id=>!variants.Any(variant=>variant.Id==id&&variant.Owner!=id)))
        {
            kinds.Add(id,imported.kinds[id]);
            provenance.Add(id,imported.provenance[id]);
            if(imported.browserGroups.TryGetValue(id,out var group))browserGroups.Add(id,group);
            if(imported.definitions.TryGetValue(id,out var definition))definitions.Add(id,definition with{Version=version});
            if(imported.functionDocuments.TryGetValue(id,out var document))functionDocuments.Add(id,document);
            if(imported.declaredVariants.TryGetValue(id,out var declared))declaredVariants.Add(id,declared);
            if(imported.implementationParents.TryGetValue(id,out var parent))implementationParents.Add(id,parent);
            if(imported.implementationChildren.TryGetValue(id,out var children))implementationChildren.Add(id,children);
            if(imported.relations.TryGetValue(id,out var edges))relations[id]=edges.ToList();
        }
        foreach(var (id,edges) in imported.relations.Where(pair=>!ids.Contains(pair.Key)))
        {
            var added=edges.Where(edge=>ids.Contains(edge.Id)).ToArray();
            if(added.Length==0)continue;
            if(!relations.TryGetValue(id,out var current))relations[id]=current=[];
            current.AddRange(added);
        }
        foreach(var (manifest,path) in admission.Inputs.CatalogManifests().Where(row=>admission.Parts.Any(part=>part.Namespace==row.Manifest.Namespace)))
        foreach(var locator in manifest.Elements.Values)
        {
            var element=admission.Inputs.CatalogDeclaration(path,locator);
            if(element.Kind=="object")
                definitions[element.Id]=new(version,Text(new{id=element.Id,kind="object",element.Parent,
                    schemas=element.Uses.Where(use=>use.Kind=="schema").Select(use=>use.Id).ToArray(),
                    data=element.Data,metadata=element.Values.ToDictionary(row=>row.Key,row=>row.Value.Value)}));
        }
        foreach(var variant in variants)
        {
            reusableGraphs.Add(variant.Id,variant.Graph);
            if(variant.Id==variant.Owner)continue;
            Register(variant.Id,"blueprint","feature");
            provenance[variant.Id]=provenance[variant.Owner];
            definitions[variant.Id]=new(version,Text(new{id=variant.Id,kind="blueprint",implementation=variant.Owner,target=variant.Target}));
            if(functionDocuments.TryGetValue(variant.Owner,out var doc))functionDocuments.Add(variant.Id,doc);
            relations[variant.Id]=[new("implementation",variant.Owner,kinds[variant.Owner])];
        }
    }
    internal void RemoveReusablePack(ReusablePackExport.Admission admission)
    {
        var ids=admission.Ids.ToHashSet(StringComparer.Ordinal);
        foreach(string id in ids)
        {
            kinds.Remove(id);provenance.Remove(id);browserGroups.Remove(id);definitions.Remove(id);
            functionDocuments.Remove(id);declaredVariants.Remove(id);implementationParents.Remove(id);
            implementationChildren.Remove(id);relations.Remove(id);reusableGraphs.Remove(id);
        }
        foreach(var edges in relations.Values)edges.RemoveAll(edge=>ids.Contains(edge.Id));
        foreach(var children in implementationChildren.Values)children.RemoveAll(ids.Contains);
    }
    public void PublishImportedPack(LocalPackSnapshot pack,long version)
    {
        foreach(var part in pack.Parts())
        {
            string id="pack:"+part.Namespace;
            var manifest=new Parser(LegacyRead.Decode(part.Files[part.ManifestFile]),part.ManifestFile).ParseManifest();
            var declarations=manifest.Elements.Values.Select(locator=>new Parser(LegacyRead.Decode(part.Files[locator.Path]),locator.Path).ParseElement()).ToArray();
            SetContract(id,"pack",new{id,kind="pack",part.Namespace,part.Version,part.Digest,elements=declarations.Select(e=>e.Id).ToArray(),
                dependencies=manifest.Dependencies.Select(row=>new{ns=row.Key,row.Value.Version}).ToArray()},version);
            foreach(var feature in declarations.Where(e=>e.Kind=="function"))
            {
                var body=declarations.Single(e=>e.Id==feature.Provides[feature.Id].Id);
                SetContract(feature.Id,"function",new{id=feature.Id,kind="function",signature=feature.Signature!.Format(false),provider=body.Id,part.Version},version);
                SetContract(body.Id,"implementation",new{id=body.Id,kind="implementation",function=feature.Id,signature=body.Signature!.Format(false),part.Version,
                    variants=body.Bodies.Keys.ToArray()},version);
                var doc=new FunctionDocument(feature.Id,feature.Signature.Format(),feature.Signature.Args.ToArray(),feature.Signature.Return,body.Id,null,
                    body.Bodies.Select(row=>new FunctionVariant(row.Key,row.Value.SourceKind)).ToArray());
                functionDocuments[feature.Id]=doc;functionDocuments[body.Id]=doc with{Implementation=body.Id};
            }
            foreach(string item in declarations.Select(e=>e.Id).Prepend(id))provenance[item]=(part.Namespace,"registered-pack",false);
        }
    }
    public void SetModuleInclusions(string id,IEnumerable<string> modules)
    {
        if(!relations.TryGetValue(id,out var forward))relations.Add(id,forward=[]);
        foreach(string module in modules)
        {
            if(!relations.TryGetValue(module,out var back))relations.Add(module,back=[]);
            if(!forward.Any(edge=>edge.RelationKind=="include"&&edge.Id==module)){forward.Add(new("include",module,"module"));back.Add(new("included-by",id,"module"));}
        }
    }
    public void SetModuleAttachment(string id,string module)
    {
        if(relations.TryGetValue(id,out var old))
        {
            foreach(var prior in old.Where(edge=>edge.RelationKind=="module"&&edge.Id!=module).ToArray())
                if(relations.TryGetValue(prior.Id,out var reverse))reverse.RemoveAll(edge=>edge.RelationKind=="module-user"&&edge.Id==id);
            old.RemoveAll(edge=>edge.RelationKind=="module"&&edge.Id!=module);
        }
        if(module.Length==0)return;
        if(!relations.TryGetValue(id,out var forward))relations.Add(id,forward=[]);
        if(!relations.TryGetValue(module,out var back))relations.Add(module,back=[]);
        if(!forward.Any(edge=>edge.RelationKind=="module"&&edge.Id==module)){forward.Add(new("module",module,"module"));back.Add(new("module-user",id,"object"));}
    }
    public void SetKind(string id,object contract,long version)
    {
        Register(id,"enum");
        definitions[id]=new(version,Text(new{id,kind="enum",representation="enum",contract}));
    }
    public bool SetSchema(ObjectCreationSpec.SchemaView schema)
    {
        if(!approved)return false;
        Register(schema.Id,"schema");
        bool added=!definitions.ContainsKey(schema.Id);
        definitions[schema.Id]=new(schema.Version+1,Text(new{
            id=schema.Id,kind="schema",parent=(string?)null,consumers=schema.Consumers,nominal=NominalTypeCatalog.Information(schema.Id),
            fields=schema.Fields.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{name=row.Key,type=CreatedValue.NativeType(row.Value),kind=CreatedValue.Kind(row.Value),cardinality=CreatedValue.Cardinality(row.Value)}).ToArray()
        }));
        return added;
    }
    public string? DirectSchema(string id,Func<string,bool> permitted)
    {
        var schemas=relations.GetValueOrDefault(id)?.Where(edge=>edge.RelationKind=="use"&&edge.Kind=="schema").Select(edge=>edge.Id).Distinct().ToArray()??[];
        return schemas is [var schema]&&permitted(schema)?schema:null;
    }
    // A presentation-only effective schema fallback, with the complete
    // visible object inheritance/use chain. Never choose one of several
    // native applied schemas or infer an unknown hidden relation.
    public string? EffectivePresentationSchema(string id,Func<string,bool> permitted)
    {
        var schemas=new HashSet<string>(StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        string? current=id;
        while(current is not null)
        {
            if(!permitted(current)||!seen.Add(current)||kinds.GetValueOrDefault(current)!="object")return null;
            var edges=relations.GetValueOrDefault(current)??[];
            foreach(var schema in edges.Where(edge=>edge.RelationKind=="use"&&edge.Kind=="schema").Select(edge=>edge.Id))
                if(!permitted(schema)||schemas.Add(schema)&&schemas.Count>1)return null;
            var parents=edges.Where(edge=>edge.RelationKind=="extends").Select(edge=>edge.Id).Distinct(StringComparer.Ordinal).ToArray();
            if(parents.Length>1)return null;current=parents.SingleOrDefault();
        }
        return schemas.Count==1?schemas.Single():null;
    }
    public string? VisibleRelation(string id,string relation,Func<string,bool> permitted)=>
        relations.TryGetValue(id,out var edges)?edges.FirstOrDefault(edge=>edge.RelationKind==relation&&permitted(edge.Id))?.Id:null;
    public Entry Describe(string id,IReadOnlyList<TargetProjectField> fields,bool writer,
        bool createFunction,bool specialize,bool structure,bool createSemantic=false)
    {
        string kind=kinds.GetValueOrDefault(id)??(fields.Any(field=>field.Type==AuthoredSourceTarget.Type)?"implementation":"object");
        var operations=new List<string>{"inspect"};
        if(writer)
        {
            if(fields.Any(field=>field.Writable&&field.Name!=SchemaParentCatalog.Field&&field.Type is "int" or "long" or "float" or "double" or "string" or "bool" or "enum" or ReferenceFieldCatalog.Type or TypedDataCatalog.Type))operations.Add("save-value");
            if(fields.Any(field=>field.Writable&&field.Type==AuthoredSourceTarget.Type))operations.Add("save-source");
            if(fields.Any(field=>field.Type==ObjectCreationSpec.Type))operations.Add("create-schema-object");
            if(fields.Any(field=>field.Type==NativeViewSettings.Type))operations.Add("edit-view-settings");
            if(fields.Any(field=>field.Type==ContractAuthoring.FieldsType))operations.Add("edit-information-contract");
            if(fields.Any(field=>field.Type==ContractAuthoring.ProviderType))operations.Add("set-module-default");
            if(fields.Any(field=>field.Type==ContractAuthoring.AttachmentType))operations.Add("attach-module");
            if(fields.Any(field=>field.Type is SchemaAddTarget.Type or SchemaAddTarget.CreateType))operations.Add("add-schema-field");
            if(fields.Any(field=>field.Name==SchemaParentCatalog.Field)&&SchemaParents?.CanEdit(id)==true)operations.Add("schema-parent");
            if(createFunction)operations.Add("create-function");
            if(createSemantic)operations.Add("create-semantic-declaration");
            if(specialize)operations.Add("specialize-target");
            if(structure)operations.Add("blueprint-structure");
        }
        var origin=provenance.GetValueOrDefault(id);
        return new(id,kind,operations.ToArray(),operations.Count>1,origin.Owner,origin.Ownership??"unknown",origin.Inherited,browserGroups.GetValueOrDefault(id));
    }
}
