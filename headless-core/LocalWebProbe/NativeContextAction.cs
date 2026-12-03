using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Existing declaration metadata is discovery, not execution approval.
// This slice has no implicit receiver injection or action-specific mapping.
internal sealed record NativeContextAction(string Owner,string Label,string Function,string Provider,
    string Signature,Parameter[] Inputs,string ReturnType,bool Supported,string? Reason)
{
    static bool Primitive(string type)=>type is "int" or "long" or "float" or "double" or "bool" or "string";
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
                    signature.Matches(implementation.Signature)&&signature.Args.Count<=16&&signature.Args.All(arg=>arg.Mode is null&&Primitive(arg.Type))&&
                    (signature.Return=="void"||Primitive(signature.Return))&&implementation.Bodies.Count>0&&implementation.Bodies.Values.All(body=>body.SourceKind=="csharp");
                return new NativeContextAction(owner.Id,LabelOf(owner),function.Id,implementation.Id,signature.Format(),signature.Args.ToArray(),signature.Return,supported,
                    supported?null:"Requires a direct C# self-provider and by-value primitive signature; other registered contracts are not executable in this slice");
            })).OfType<NativeContextAction>().Take(64).ToArray();
    }
    public ContextInvocation Normalize(ContextInvocation request)
    {
        if(request.Args.ValueKind!=JsonValueKind.Array||request.Args.GetArrayLength()!=Inputs.Length)
            throw new InvalidDataException("Typed context input count differs");
        var arguments=new List<JsonElement>();
        for(int i=0;i<Inputs.Length;i++)
        {
            var value=request.Args[i];
            if(Inputs[i].Type=="long"&&value.ValueKind==JsonValueKind.String&&long.TryParse(value.GetString(),System.Globalization.NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,out long wide))
                arguments.Add(JsonSerializer.SerializeToElement(wide));
            else arguments.Add(value.Clone());
        }
        var normalized=request with{Args=JsonSerializer.SerializeToElement(arguments)};
        Validate(normalized);return normalized;
    }
    public void Validate(ContextInvocation invocation)
    {
        if(!Supported||invocation.Owner!=Owner||invocation.Function!=Function||invocation.Provider!=Provider||invocation.Signature!=Signature||
            invocation.Args.ValueKind!=JsonValueKind.Array||invocation.Args.GetArrayLength()!=Inputs.Length||JsonSerializer.SerializeToUtf8Bytes(invocation).Length>16384)
            throw new InvalidDataException("Exact supported context menu contract and argument count required");
        for(int i=0;i<Inputs.Length;i++)
        {
            var value=invocation.Args[i];
            bool valid=Inputs[i].Type switch
            {
                "int"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _),
                "long"=>value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out _),
                "float"=>value.ValueKind==JsonValueKind.Number&&value.TryGetSingle(out float f)&&float.IsFinite(f),
                "double"=>value.ValueKind==JsonValueKind.Number&&value.TryGetDouble(out double d)&&double.IsFinite(d),
                "bool"=>value.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "string"=>value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:<=4096},
                _=>false
            };
            if(!valid)throw new InvalidDataException("Invalid typed context input: "+Inputs[i].Name);
        }
    }
    public static NativeContextAction Confirm(Registry registry,ContextInvocation request,string target)
    {
        string origin=registry.Project.Namespace+"::<project>";
        var owner=registry.Get(request.Owner,"object",origin);var function=registry.Get(request.Function,"function",origin);
        var provider=registry.Get(request.Provider,"implementation",origin);
        _=registry.Get(request.Selected,"object",origin);
        var action=Discover(registry.Project,new Dictionary<string,Element>{{owner.Id,owner},{function.Id,function},{provider.Id,provider}}).SingleOrDefault(action=>
            action.Owner==request.Owner&&action.Function==request.Function&&action.Provider==request.Provider)
            ??throw new InvalidDataException("Current native context action registration required");
        action.Validate(request);
        var planner=new Planner(registry,target);planner.Bind(owner.Id,function.Id);planner.Bind(function.Id,function.Id);
        if(planner.Bindings[new(owner.Id,function.Id)].Implementation!=provider.Id||planner.Bindings[new(function.Id,function.Id)].Implementation!=provider.Id)
            throw new InvalidDataException("Context and self provider selection differ");
        return action;
    }
}
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record ContextInvocation([property:JsonRequired]string Selected,[property:JsonRequired]string Owner,
    [property:JsonRequired]string Function,[property:JsonRequired]string Provider,[property:JsonRequired]string Signature,[property:JsonRequired]JsonElement Args);
