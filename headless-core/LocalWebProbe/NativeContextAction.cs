using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Existing declaration metadata is discovery, not execution approval.
// Selection binds a confirmed value or an explicit reference Function, never a synthesized receiver.
internal sealed record NativeContextAction(string Owner,string Label,string Function,string Provider,
    string Signature,Parameter[] Inputs,string ReturnType,bool Supported,string? Reason,ContextValueContract[]? Contracts=null,ContextReferenceSource[]? Sources=null)
{
    [JsonIgnore] internal string? FrameMode { get; init; }
    [JsonIgnore] internal Parameter[] Outputs { get; init; } = [];
    // Presentation choices for editable Action inputs. Receivers, references
    // and already linked pins are resolved separately by the invocation binder.
    static readonly Dictionary<string,string[]> Controls=new(StringComparer.Ordinal){
        ["int"]=["integer"],["bool"]=["toggle","choice"],
        ["int[]"]=["int[]"],["bool[]"]=["bool[]"],["string[]"]=["string[]"]
    };
    internal static IEnumerable<string> ControlNames=>Controls.Values.SelectMany(k=>k);
    internal static string[] InputKinds(string type)=>Controls.GetValueOrDefault(type)??[];
    internal string DefaultControl(string name)=>InputKinds(Inputs.Single(i=>i.Name==name).Type).FirstOrDefault()
        ??throw new InvalidDataException("Unsupported manual input");
    internal string ResultType(string? source)
    {
        if (source == "$return" || source == null && Outputs.Length == 0) return ReturnType;
        return Outputs.SingleOrDefault(p => p.Name == source)?.Type
            ?? throw new InvalidDataException("Select an exact named output or $return");
    }
    static bool Metadata(Element owner)=>owner.Kind=="object"&&owner.Values.TryGetValue("editorContextMenu",out var value)&&value.Value.ValueKind==JsonValueKind.True;
    static string LabelOf(Element owner)=>owner.Values.TryGetValue("editorName",out var value)&&value.Value.ValueKind==JsonValueKind.String&&value.Value.GetString() is {Length:>0 and <=160} label?label:owner.Id.Split("::").Last();
    internal static bool Direct(Element element,bool allowImports=false)=>element.Parent is null&&element.Modules.Count==0&&element.Includes.Count==0&&element.Uses.Count==0&&element.Contains.Count==0&&
        element.Values.Count==0&&(allowImports||element.Imports.Count==0)&&element.Requires.Count==0&&element.Defaults.Count==0;
    // Existing standalone registrations remain reusable. When the selection
    // belongs to a registered object family, use only its effective providers.
    // Even an empty menu shadows the ancestor (explicit opt-out/override).
    internal sealed record Menu(NativeContextAction[] General,Dictionary<string,NativeContextAction[]> Scoped)
    {
        internal Dictionary<string,ContextReferenceSource[]> Suppliers{get;}=new(StringComparer.Ordinal);
        internal Dictionary<string,string[]> BodyTargets {get;init;}=new(StringComparer.Ordinal);
        internal NativeContextAction[] For(string selected)=>Scoped.GetValueOrDefault(selected)??General;
    }
    internal static Menu Discover(Manifest project,IReadOnlyDictionary<string,Element> declarations,Func<string,Element> effective)
    {
        bool Visible(string id)=>PackPaths.Namespace(id)==project.Namespace||project.Dependencies.ContainsKey(PackPaths.Namespace(id));
        var registered=declarations.Values.Where(owner=>Visible(owner.Id)&&Metadata(owner)).OrderBy(owner=>owner.Id,StringComparer.Ordinal).ToArray();
        var contractsByProvider=new Dictionary<(string Function,string Provider),NativeContextAction>();
        var bodyTargets=new Dictionary<string,string[]>(StringComparer.Ordinal);
        var menu=new Menu(Rows(registered.Where(owner=>owner.Parent is null)),new(StringComparer.Ordinal)){BodyTargets=bodyTargets};
        if(registered.Length==0)return menu;
        foreach(var owner in registered)
        {
            var sources=new List<ContextReferenceSource>();
            foreach(var (id,binding) in owner.Provides)
                if(declarations.TryGetValue(id,out var fn)&&declarations.TryGetValue(binding.Id,out var impl)&&
                    ContextReferenceSource.Eligible(project,owner,fn,impl))
                    sources.Add(new(owner.Id,fn.Id,impl.Id,fn.Signature!.Format(),fn.Signature.Return));
            if(sources.Count>0)menu.Suppliers.Add(owner.Id,sources.ToArray());
        }
        var children=declarations.Values.Where(e=>e.Kind=="object"&&e.Parent is not null&&Visible(e.Id)).ToLookup(e=>e.Parent,StringComparer.Ordinal);
        var pending=new Queue<Element>(registered);
        while(pending.TryDequeue(out var item))
        {
            if(!menu.Scoped.TryAdd(item.Id,[]))continue;
            foreach(var child in children[item.Id])pending.Enqueue(child);
            var owner=item.Parent is null?item:effective(item.Id);
            if(!Metadata(owner))continue;
            // Don't expose inherited contracts through transitive-only packs.
            var seen=new HashSet<string>(StringComparer.Ordinal);
            var ancestor=item;
            while(ancestor.Parent is { } parent&&Visible(parent)&&seen.Add(parent)&&declarations.TryGetValue(parent,out var next))
                ancestor=next;
            if(ancestor.Parent is null)menu.Scoped[item.Id]=Rows([owner]);
        }
        return menu;

        NativeContextAction[] Rows(IEnumerable<Element> owners)=>owners
            .SelectMany(owner=>owner.Provides.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>
            {
                if(!Visible(pair.Key)||!Visible(pair.Value.Id)||!declarations.TryGetValue(pair.Key,out var function)||
                    function.Kind!="function"||function.Signature is not { } signature||!declarations.TryGetValue(pair.Value.Id,out var implementation)||implementation.Kind!="implementation")return null;
                bodyTargets.TryAdd(implementation.Id,implementation.Bodies.Keys.ToArray());
                var key=(function.Id,implementation.Id);
                if(contractsByProvider.TryGetValue(key,out var shared))return shared with{Owner=owner.Id,Label=LabelOf(owner)};
                bool supported=implementation.Function==function.Id&&Direct(function)&&Direct(implementation)&&function.Provides.Count==1&&
                    function.Provides.TryGetValue(function.Id,out var self)&&self.Id==implementation.Id&&implementation.Provides.Count==0&&
                    signature.Matches(implementation.Signature)&&signature.Args.Count<=16&&signature.Args.All(arg=>arg.Mode is null)&&implementation.Bodies.Count>0&&implementation.Bodies.Values.All(body=>body.SourceKind=="csharp");
                ContextValueContract[]? contracts=null;
                if(supported)try
                {
                    var definitions=InformationStructs.ForDeclarations([function],declarations);
                    contracts=signature.Args.Select(arg=>ContextValueContract.Shape(arg.Type,definitions,allowReference:true)).ToArray();
                    if(!contracts.Any(c=>c.IsReference)&&contracts.Any(c=>Confectory.Headless.Legacy.ValueArrayContract.Supports(c.Type)))
                        throw new InvalidDataException("Selected reference execution required for this input");
                    _=ContextValueContract.Shape(signature.Return,definitions);
                }
                catch(Exception error) when(error is BuildError or InvalidDataException or InvalidOperationException){supported=false;contracts=null;}
                return contractsByProvider[key]=new NativeContextAction(owner.Id,LabelOf(owner),function.Id,implementation.Id,signature.Format(),signature.Args.ToArray(),signature.Return,supported,
                    supported?null:"직접 제공하는 C# 함수와 지원되는 값 또는 명시적 참조 입력이 필요합니다.",contracts);
            })).OfType<NativeContextAction>().Take(64).ToArray();
    }
    public ContextInvocation Normalize(ContextInvocation request)
    {
        if(request.Args.ValueKind!=JsonValueKind.Array||request.Args.GetArrayLength()!=Inputs.Length)
            throw new InvalidDataException("Typed context input count differs");
        var chosen=request.Selection;
        if(chosen.Length is <1 or >32||chosen.Distinct(StringComparer.Ordinal).Count()!=chosen.Length||!chosen.Contains(request.Selected,StringComparer.Ordinal))
            throw new InvalidDataException("Exact distinct selected objects required");
        if(!Supported||request.Owner!=Owner||request.Function!=Function||request.Provider!=Provider||request.Signature!=Signature||Contracts is null||
            JsonSerializer.SerializeToUtf8Bytes(request).Length>16384)
            throw new InvalidDataException("Exact supported context contract required");
        var arguments=Contracts.Select((contract,index)=>contract.Normalize(request.Args[index],chosen)).ToArray();
        var selectedSources=new Dictionary<string,ContextReferenceSource>(StringComparer.Ordinal);
        for(int i=0;i<Contracts.Length;i++)if(Contracts[i].IsReference)
        {
            foreach(var source in Contracts[i].ReferenceItems(arguments[i]))
            if(Sources?.Contains(source)!=true||(!selectedSources.TryAdd(source.Owner,source)&&selectedSources[source.Owner]!=source))
                throw new InvalidDataException("One exact registered reference provider per selected owner required");
        }
        return request with{Args=JsonSerializer.SerializeToElement(arguments)};
    }
    public bool HasReferences=>Contracts?.Any(c=>c.IsReference)==true;
    internal NativeContextAction WithSources(IEnumerable<ContextReferenceSource> available)
    {
        if(!Supported||!HasReferences)return this;
        var sources=available.Where(s=>Contracts!.Any(c=>c.IsReference&&c.ReferenceType==s.ReturnType)).Distinct().ToArray();
        return Contracts!.Where(c=>c.IsReference).All(c=>c.IsReferenceArray||sources.Any(s=>s.ReturnType==c.ReferenceType))
            ?this with{Sources=sources}
            :this with{Supported=false,Reason="선택한 객체에 해당 정보 참조를 반환하는 등록 함수가 없습니다."};
    }
    public JsonElement ResolveArguments(Registry registry,ContextInvocation request)
    {
        var normalized=Normalize(request);
        return JsonSerializer.SerializeToElement(Contracts!.Select((contract,index)=>
            contract.Resolve(normalized.Args[index],(type,id)=>type.Bind(registry,id))).ToArray());
    }
    public static NativeContextAction Confirm(Registry registry,ContextInvocation request,string target)
    {
        string origin=registry.Project.Namespace+"::<project>";
        var owner=registry.Get(request.Owner,"object",origin);var function=registry.Get(request.Function,"function",origin);
        var provider=registry.Get(request.Provider,"implementation",origin);
        foreach(var selected in request.Selection)_=registry.Get(selected,"object",origin);
        var menu=Discover(registry.Project,registry.Packs.SelectMany(pack=>pack.Value.Elements.Keys.Select(name=>registry.Get(pack.Key+"::"+name))).ToDictionary(item=>item.Id,StringComparer.Ordinal),
            id=>registry.Effective(id));
        var action=menu.For(request.Selected).SingleOrDefault(action=>
            action.Owner==request.Owner&&action.Function==request.Function&&action.Provider==request.Provider)
            ??throw new InvalidDataException("Current native context action registration required");
        action=action.WithSources(request.Selection.SelectMany(id=>menu.Suppliers.GetValueOrDefault(id)??[]));
        _=action.Normalize(request);
        var planner=new Planner(registry,target);planner.Bind(owner.Id,function.Id);planner.Bind(function.Id,function.Id);
        if(planner.Bindings[new(owner.Id,function.Id)].Implementation!=provider.Id||planner.Bindings[new(function.Id,function.Id)].Implementation!=provider.Id)
            throw new InvalidDataException("Context and self provider selection differ");
        return action;
    }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContextInvocation([property:JsonRequired]string Selected,[property:JsonRequired]string Owner,
    [property:JsonRequired]string Function,[property:JsonRequired]string Provider,[property:JsonRequired]string Signature,[property:JsonRequired]JsonElement Args,string[]? SelectedObjects=null)
{
    [JsonIgnore]public bool UsesReferences=>Signature?.Contains("Confectory.Reference.",StringComparison.Ordinal)==true||Args.ValueKind==JsonValueKind.Array&&Args.EnumerateArray().Any(a=>a.ValueKind==JsonValueKind.Object&&a.TryGetProperty("$reference",out _));
    [JsonIgnore]public string[] Selection=>SelectedObjects??[Selected];
}


// Same native function/selection basis, two independently typed inputs.
// A comparison is an explicit execution request, never a confirmed edit.
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContextComparison([property:JsonRequired]ContextInvocation A,[property:JsonRequired]ContextInvocation B)
{
    internal static bool Same(ContextInvocation a,ContextInvocation b)=>a.Selected==b.Selected&&a.Owner==b.Owner&&a.Function==b.Function&&
        a.Provider==b.Provider&&a.Signature==b.Signature&&a.Selection.SequenceEqual(b.Selection,StringComparer.Ordinal);
}

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContextComparisonRequest([property:JsonRequired]ContextComparison Comparison,ContextExperimentCase.Cache? Reuse=null);
