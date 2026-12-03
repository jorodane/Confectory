using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Existing declaration metadata is discovery, not execution approval.
// Selection may bind only exact confirmed information values; no live receiver fabrication.
internal sealed record NativeContextAction(string Owner,string Label,string Function,string Provider,
    string Signature,Parameter[] Inputs,string ReturnType,bool Supported,string? Reason,ContextValueContract[]? Contracts=null)
{
    static bool Metadata(Element owner)=>owner.Kind=="object"&&owner.Values.TryGetValue("editorContextMenu",out var value)&&value.Value.ValueKind==JsonValueKind.True;
    static string LabelOf(Element owner)=>owner.Values.TryGetValue("editorName",out var value)&&value.Value.ValueKind==JsonValueKind.String&&value.Value.GetString() is {Length:>0 and <=160} label?label:owner.Id.Split("::").Last();
    static bool Direct(Element element)=>element.Parent is null&&element.Modules.Count==0&&element.Includes.Count==0&&element.Uses.Count==0&&element.Contains.Count==0&&
        element.Values.Count==0&&element.Imports.Count==0&&element.Requires.Count==0&&element.Defaults.Count==0;
    internal static NativeContextAction[] Discover(Manifest project,IReadOnlyDictionary<string,Element> declarations)
    {
        bool Visible(string id)=>PackPaths.Namespace(id)==project.Namespace||project.Dependencies.ContainsKey(PackPaths.Namespace(id));
        return declarations.Values.Where(owner=>Visible(owner.Id)&&Metadata(owner)).OrderBy(owner=>owner.Id,StringComparer.Ordinal)
            .SelectMany(owner=>owner.Provides.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>
            {
                if(!Visible(pair.Key)||!Visible(pair.Value.Id)||!declarations.TryGetValue(pair.Key,out var function)||
                    function.Kind!="function"||function.Signature is not { } signature||!declarations.TryGetValue(pair.Value.Id,out var implementation)||implementation.Kind!="implementation")return null;
                bool supported=owner.Parent is null&&Direct(function)&&Direct(implementation)&&function.Provides.Count==1&&
                    function.Provides.TryGetValue(function.Id,out var self)&&self.Id==implementation.Id&&implementation.Provides.Count==0&&
                    signature.Matches(implementation.Signature)&&signature.Args.Count<=16&&signature.Args.All(arg=>arg.Mode is null)&&implementation.Bodies.Count>0&&implementation.Bodies.Values.All(body=>body.SourceKind=="csharp");
                ContextValueContract[]? contracts=null;
                if(supported)try
                {
                    var definitions=InformationStructs.ForDeclarations([function],declarations);
                    contracts=signature.Args.Select(arg=>ContextValueContract.Shape(arg.Type,definitions)).ToArray();
                    _=ContextValueContract.Shape(signature.Return,definitions);
                }
                catch(Exception error) when(error is BuildError or InvalidDataException or InvalidOperationException){supported=false;}
                return new NativeContextAction(owner.Id,LabelOf(owner),function.Id,implementation.Id,signature.Format(),signature.Args.ToArray(),signature.Return,supported,
                    supported?null:"Requires a direct C# self-provider with supported by-value contracts; live reference and other unsupported contracts are not executable in this slice",contracts);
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
        return request with{Args=JsonSerializer.SerializeToElement(arguments)};
    }
    public JsonElement ResolveArguments(Registry registry,ContextInvocation request)
    {
        var normalized=Normalize(request);
        return JsonSerializer.SerializeToElement(Contracts!.Select((contract,index)=>ContextValueContract.ObjectBinding(normalized.Args[index]) is { } id?
            contract.Bind(registry,id):normalized.Args[index]).ToArray());
    }
    public static NativeContextAction Confirm(Registry registry,ContextInvocation request,string target)
    {
        string origin=registry.Project.Namespace+"::<project>";
        var owner=registry.Get(request.Owner,"object",origin);var function=registry.Get(request.Function,"function",origin);
        var provider=registry.Get(request.Provider,"implementation",origin);
        foreach(var selected in request.Selection)_=registry.Get(selected,"object",origin);
        var action=Discover(registry.Project,registry.Packs.SelectMany(pack=>pack.Value.Elements.Keys.Select(name=>registry.Get(pack.Key+"::"+name))).ToDictionary(item=>item.Id,StringComparer.Ordinal)).SingleOrDefault(action=>
            action.Owner==request.Owner&&action.Function==request.Function&&action.Provider==request.Provider)
            ??throw new InvalidDataException("Current native context action registration required");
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
    [JsonIgnore]public string[] Selection=>SelectedObjects??[Selected];
}
