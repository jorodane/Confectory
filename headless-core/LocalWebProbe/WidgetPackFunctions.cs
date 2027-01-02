using Confectory.Core;
using Confectory.Headless.Core;


// Read only the immutable inputs of this approved project. A registry locator
// alone is never a grant to use a function. No source paths come from a call.
internal sealed partial class FunctionCreation
{
    internal sealed record FrameProvider(string Completion,string Mode,string Contract,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string[]? IntervalInputs=null);
    internal sealed record PackCall(string Id,string Version,string Alias,FunctionSignature Signature,
        string Implementation,SortedDictionary<string,string> Targets,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] FrameProvider? Frame=null,bool FrameSafe=false,string? EditorName=null);
    readonly Dictionary<string,PackCall> packCalls=new(StringComparer.Ordinal);

    readonly Dictionary<string,string[]> linkedPackSites=new(StringComparer.Ordinal);

    // Inspect only captured, approved bytes. Aliases by themselves do not
    // prove that a function uses a dispatch table or that its rows are safe
    // to publish. Rebuild the exact route and verify all target bodies.
    readonly Dictionary<string,object> virtualTables=new(StringComparer.Ordinal);
    internal bool HasDispatch(string function)=>virtualTables.ContainsKey(function);
    object? VirtualTable(string id,Func<RevisionTarget,bool> visible)=>
        virtualTables.TryGetValue(id,out var table)&&linkedPackSites.TryGetValue(id,out var deps)&&
        deps.All(x=>visible(new(x,SemanticDeclarationCreation.Description)))?table:null;
    bool CaptureFrameRoute(Registry registry,Element function,Element impl,ReconstructionInputs capture,
        string root,HashSet<string> sites)
    {
        try{
            VirtualCall.FrameSite? route=null;
            foreach(var body in impl.Bodies.Values){
                var path=PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!,body.Path,body.Loc);
                if(!capture.Files.TryGetValue(Path.GetRelativePath(root,path).Replace('\\','/'),out var bytes))return false;
                var graph=System.Text.Json.Nodes.JsonNode.Parse(bytes)?.AsObject();
                if(graph?["profile"]?.ToString()!=VirtualCall.FrameProfile)return false;
                // Include inherited declaration sites even if they don't own a body.
                route=VirtualCall.VerifyFrame(registry,impl,graph,id=>{
                    if(PackPaths.Namespace(id)==registry.Project.Namespace)return false;
                    sites.Add(id);
                    return true;
                });
            }
            if(route==null)return false;
            var rows=route.Site.Alternatives;
            virtualTables[function.Id]=new{parent=route.Graph["parent"]!.ToString(),feature=route.Graph["method"]!.ToString(),
                selector="selector",rows=rows.Select((a,i)=>new{a.Receiver,a.Implementation,a.Origin,
                    targets=registry.Project.Targets.Keys.ToDictionary(t=>t,t=>registry.Get(a.Implementation).Bodies.ContainsKey(t)?t:"common"),
                    key=i==rows.Length-1?null:function.Signature!.Args[i+1].Name}).ToArray()};
            return true;
        }catch(Exception e)when(e is BuildError or UnauthorizedAccessException or ArgumentException or
            System.Text.Json.JsonException or InvalidOperationException){return false;}
    }
    void CaptureRoute(Registry registry,Element function,Element impl,ReconstructionInputs capture,string root,
        HashSet<string> sites)
    {
        if(!impl.Imports.TryGetValue("VirtualIndex",out var index)||index.Scope is not {} parent||
           index.Id!="Confectory.ObjectModel::DispatchIndex"||!impl.Imports.ContainsKey("VirtualCreate")||
           impl.Imports.Count<4||function.Signature is not {} signature||
           impl.Signature?.Format()!=signature.Format()||BlueprintAsync.Has(function))return;
        var rows=new List<string>();
        string? feature=null;
        for(int i=0;i<impl.Imports.Count-2;i++){
            if(!impl.Imports.TryGetValue("VirtualCase"+i,out var link)||link.Scope is not {} receiver||
               link.Id!=(feature??=link.Id))return;
            rows.Add(receiver);
        }
        if(rows.Count>signature.Args.Count)return;
        var keys=signature.Args.Skip(1).Take(rows.Count-1).Select(a=>a.Name).ToArray();
        try{
            var site=VirtualCall.Route(registry,parent,feature!,keys.Select((k,i)=>(rows[i],k)).ToArray(),rows[^1],
                sites.Contains);
            if(signature.Format()!=site.Signature||site.AsyncMetadata!=null)return;
            foreach(var body in impl.Bodies.Values){
                var path=PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!,body.Path,body.Loc);
                if(!capture.Files.TryGetValue(Path.GetRelativePath(root,path).Replace('\\','/'),out var bytes)||
                   Confectory.Headless.Legacy.LegacyRead.Decode(bytes)!=site.Body)return;
            }
            virtualTables[function.Id]=new{parent,feature,selector="selector",
                rows=site.Alternatives.Select((a,i)=>new{a.Receiver,a.Implementation,a.Origin,key=keys.ElementAtOrDefault(i)}).ToArray()};
        }catch(Exception e)when(e is BuildError or UnauthorizedAccessException or ArgumentException){
            // Other native bodies keep their original ordinary call surface.
        }
    }
    static string PackAlias(string id)=>"WidgetPack_"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                        System.Text.Encoding.UTF8.GetBytes(id)))[..24];
    // Device imports are available only to the generated View loop, never
    // to the function picker. Link the whole capability even when the
    // current data has no scroll areas, so changing Layout stays data-only.
    const string PresentLayout="Confectory.RunSurface::PresentLayout";
    bool LayoutBounds=>LayoutSurface&&deviceCalls.Any(c=>c.Id==PresentLayout);
    const string MeasureText="Confectory.UIOrder::MeasureLabel",PathHit="Confectory.UIOrder::HitPath",ScrollArrange="Confectory.UIOrder::ArrangeScrolled",ScrollInput="Confectory.UIOrder::Scroll",
        ScrollEnable="Confectory.FrameControl::EnableScroll",InputActive="Confectory.FrameControl::SetInputActive";
    static readonly Dictionary<string,string> DeviceContracts=new(){
        [PresentLayout]="(string, int, int, int[], string, long, int[]) -> long",
        [MeasureText]="(string, int[]) -> int[]",
        [PathHit]="(string, int, int) -> int[]",
        [ScrollArrange]="(string, int[], string[], string[], int[]) -> string",
        [ScrollInput]="(string, int, int, int, int, bool) -> int[]",
        [ScrollEnable]="(string) -> void",
        [InputActive]="(string, bool) -> void"
    };
    readonly List<PackCall> deviceCalls=[];
    bool ScrollSurface=>GameWidgets?.NestedOnly==true&&deviceCalls.Count(c=>c.Id is ScrollArrange or ScrollInput or ScrollEnable)==3;
    internal bool TextSurface=>ScrollSurface&&deviceCalls.Any(c=>c.Id==MeasureText);
    internal bool ReferenceSurface=>ScrollSurface&&deviceCalls.Any(c=>c.Id==PathHit);
    bool seatPolicy,duplexPolicy;
    void AdmitPackCalls(ReconstructionInputs inputs,string? preview=null)
    {
        if(!ProjectWidgetScope||inputs.Approval==null||!ValidPanelImports())return;
        var root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"widget-contract-"+Guid.NewGuid().ToString("N"));
        var stats=new BuildStatistics();
        Registry registry;
        try{
            registry=new Registry(Path.Combine(root,inputs.Selection!.Project),new Documents("",stats,path=>
                inputs.Files.TryGetValue(Path.GetRelativePath(root,path).Replace('\\','/'),out var raw)?raw:
                    throw new InvalidDataException("Outside captured declarations")),stats);
        }catch(BuildError){return;}
        var project=registry.Project;
        // This Registry was constructed solely for signature planning from captured bytes.
        // Adding a candidate here never modifies the baseline or the active callable table.
        if(preview!=null){
            if(project.Dependencies.ContainsKey(preview)||!project.Registry.TryGetValue(preview,out var registered)||
                !registry.Packs.TryGetValue(preview,out var candidate)||candidate.Elements.Count>128||
                !PortableClosure(registry,preview))return;
            project.Dependencies.Add(preview,new(candidate.Version,registered.Loc));
        }
        foreach(var (ns,dependency) in project.Dependencies.OrderBy(x=>x.Key,StringComparer.Ordinal)){
            if(preview!=null&&preview!=ns)continue;
            if(!registry.Packs.TryGetValue(ns,out var pack)||pack.Version!=dependency.Version||
                string.IsNullOrWhiteSpace(pack.Version)||pack.Version.Length>80||pack.Version.Any(char.IsControl))continue;
            // The surface borrows the public language formatter for captions.
            // That import does not reserve the language pack as a device driver.
            bool device=entryImports.Any(i=>PackPaths.Namespace(i.Value.Id)==ns&&
                    !(i.Key=="FormatCaption"&&ns=="Confectory.Language"&&SpokenImports(entryImports)));
            if(device&&(preview!=null||pack.Version!="0.1.0"||
                (ns=="Confectory.RunSurface"?!LayoutSurface:!IOSurface||ns is not ("Confectory.UIOrder" or "Confectory.FrameControl"))))continue;
            foreach(var (name,_) in pack.Elements.Where(x=>x.Value.Kind=="function").OrderBy(x=>x.Key,StringComparer.Ordinal)){
                var id=ns+"::"+name;
                if(device&&!DeviceContracts.ContainsKey(id))continue;
                try{
                    var f=registry.Get(id,"function",Anchor);
                    if(device&&(f.Signature?.Format(false)!=DeviceContracts[id]||f.Parent!=null||
                       BlueprintAsync.Has(f)||f.Provides.Count!=1||f.Provides.GetValueOrDefault(id)?.Id!=id+"Body"))continue;
                    var resource=device?null:ReferenceProfile(registry,f);
                    FrameProvider? frame=null;
                    if(BlueprintAsync.Has(f)){
                        // No implicit promotion of existing Task providers. A
                        // frame call is admitted only on an already used pack.
                        if(preview!=null||resource!=null||BlueprintAsync.Frame(f) is not {} mode||
                           BlueprintExecutionBranches.Has(f)||f.Provides.Count!=1||f.Parent!=null||
                           f.Signature!.Args.Count>4)continue;
                        frame=new(BlueprintAsync.Read(f)!["completion"]!.ToString(),mode,FeatureBlueprint.ContractHash(f),
                            BlueprintAsync.Read(f)!["intervalInputs"]?.AsArray().Select(n=>n!.ToString()).ToArray());
                    }
                    if(f.Signature is not {} sig||!device&&(!Primitive(sig.Return)||resource==null&&
                       (frame==null&&!BlueprintInsertion.EligibleCall(f)||
                       sig.Args.Any(a=>a.Mode!=null&&!a.IsOut||!Primitive(a.Type)&&
                           (frame!=null||a.Mode!=null||!Confectory.Headless.Legacy.ValueArrayContract.Supports(a.Type)))))||
                       sig.Args.Select(a=>a.Name).Distinct(StringComparer.Ordinal).Count()!=sig.Args.Count||
                       !f.Provides.TryGetValue(id,out var provider)||PackPaths.Namespace(provider.Id)!=ns)continue;
                    var impl=registry.Get(provider.Id,"implementation",id);
                    if(impl.Parent!=null||impl.Function!=id||!sig.Matches(impl.Signature))continue;
                    if(frame!=null&&(impl.Bodies.Values.Any(b=>b.SourceKind!="blueprint")))continue;
                    var targets=new SortedDictionary<string,string>(StringComparer.Ordinal);
                    bool server=preview==null,duplex=server;
                    var sites=new HashSet<string>(StringComparer.Ordinal);
                    foreach(string target in project.Targets.Keys){
                        var plan=new Planner(registry,target);
                        plan.Bind(project.Entry!,id);
                        server&=Generation.SupportsSeatCalls(plan);
                        duplex&=Generation.SupportsSeatCalls(plan,true);
                        if(plan.Bindings[new(project.Entry!,id)].Implementation!=impl.Id||
                           plan.Implementations.Values.Any(e=>PackPaths.Namespace(e.Id)==project.Namespace||
                               (e.Bodies.GetValueOrDefault(target)??e.Bodies.GetValueOrDefault("common"))?.SourceKind!=(frame!=null?"blueprint":"csharp"))||
                           plan.Reached.Select(PackPaths.Namespace).Distinct().Where(x=>x!=project.Namespace)
                               .Any(x=>registry.Packs[x].Dependencies.Any(d=>
                                   !VersionExpectation.Matches(d.Value.Version,registry.Packs[d.Key].Version))))break;
                        sites.UnionWith(plan.Reached.Where(s=>PackPaths.Namespace(s)!=project.Namespace));
                        sites.UnionWith(plan.Implementations.Keys);
                        sites.UnionWith(plan.Bindings.Keys.Select(b=>b.Function));
                        targets.Add(target,impl.Bodies.ContainsKey(target)?target:"common");
                    }
                    // Shared buttons have no target-specific fallback or disabled variant.
                    if(targets.Count!=project.Targets.Count||managed!=null&&
                       sites.Append(id).Any(s=>managed.Owners().Contains(PackPaths.Namespace(s))))continue;
                    string alias=PackAlias(id);
                    if(aliases.Contains(alias)||packCalls.Values.Any(p=>p.Alias==alias))continue;
                    var path=PackPaths.Owned(Path.GetDirectoryName(registry.Paths[ns])!,pack.Elements[name].Path);
                    var source=Confectory.Headless.Legacy.LegacyRead.Decode(inputs.Files[Path.GetRelativePath(root,path).Replace('\\','/')]);
                    if(FeatureBlueprint.ContractHash(new Parser(source,path).ParseElement())!=FeatureBlueprint.ContractHash(f))continue;
                    if(device){
                        deviceCalls.Add(new(id,pack.Version,alias,sig,impl.Id,targets));
                        continue;
                    }
                    if(preview!=null){
                        optionalCalls.Add(id,(new(id,pack.Version,alias,sig,impl.Id,targets,FrameSafe:BlueprintAsync.FrameSafeCalculation(f)),resource,source));
                        continue;
                    }
                    if(frame!=null&&impl.Imports.Count>0&&!CaptureFrameRoute(registry,f,impl,inputs,root,sites))continue;
                    if(resource is {} profile)referenceCalls.Add(id,profile);
                    if(server)seatPolicy=true;
                    if(duplex)duplexPolicy=true;
                    packDeclarations.Add(id,source);
                    CaptureRoute(registry,f,impl,inputs,root,sites);
                    linkedPackSites[id]=sites.ToArray();
                    packCalls.Add(id,new(id,pack.Version,alias,sig,impl.Id,targets,frame,BlueprintAsync.FrameSafeCalculation(f),
                        f.Values.TryGetValue("editorName",out var label)&&label.Value.ValueKind==System.Text.Json.JsonValueKind.String&&
                        label.Value.GetString() is {Length:>0 and <=80} text&&!text.Any(char.IsControl)?text:null));
                }catch(BuildError){ /* Unbound or non-portable declarations aren't options. */ }
            }
        }
        if(preview==null)AdmitScopes(registry);
    }

    // Generated imports exist only in the detached build, from the same
    // journal revision used to generate the frame loop. Undo removes dead edges.
    internal IEnumerable<PackCall> ApprovalPackCalls(RevisionJournal journal)=>
        UsedPackCalls(journal).Concat(references.Values.Select(d=>d.Reference?.Port?.Method)
            .OfType<MethodBinding>().Where(m=>m.PackVersion!=null&&DispatchSignature(m,null)!=null).Select(m=>packCalls[m.Function]))
            .Concat(composed.Values.SelectMany(RecipeSteps)
            .Select(s=>packCalls.GetValueOrDefault(s.GetProperty("id").GetString()!)).OfType<PackCall>())
            .DistinctBy(p=>p.Id).OrderBy(p=>p.Id,StringComparer.Ordinal);
    internal PackCall[] UsedPackCalls(RevisionJournal journal)
    {
        if(installed==null)return [];
        return AllPages().SelectMany(page=>PageButtons(page).Select(b=>Control(page,b)))
            .Select(id=>journal.Get(new(id,"Action")).Value)
            .Select(v=>packCalls.GetValueOrDefault(v.GetProperty("$ref").GetString()!))
            .OfType<PackCall>().Concat(deviceCalls.Where(c=>c.Id==PresentLayout||ScrollSurface)).DistinctBy(p=>p.Id).OrderBy(p=>p.Id,StringComparer.Ordinal).ToArray();
    }
}
