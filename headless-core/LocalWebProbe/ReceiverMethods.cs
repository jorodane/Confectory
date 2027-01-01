using Confectory.Core;
using Confectory.Headless.Legacy;
using Confectory.Headless.Core;
using System.Text.Json;

internal sealed partial class TypedDataCatalog
{
    // The setter is a separate capability. A readable port never proves that
    // the selected pack also implements the mutation ABI on this target.
    internal bool HasPropertySetter
    {
        get
        {
            try
            {
                if(!HasObjectFactory)return false;
                var f=registry.Get(FeatureBlueprint.PropertySetter,"function");
                var b=registry.Get(f.Id+"Body","implementation");
                return f.Signature?.Format(false)=="(object, string, string, string, object) -> void"&&
                    f.Provides.GetValueOrDefault(f.Id)?.Id==b.Id&&b.Function==f.Id&&f.Signature.Matches(b.Signature)&&
                    b.Bodies.Count==1&&b.Bodies.TryGetValue("common",out var body)&&body.SourceKind=="csharp";
            }
            catch(BuildError){return false;}
        }
    }
}

internal sealed partial class FunctionCreation
{
    // A statically bound provider on the selected owner, not a virtual
    // lookup. Do not convert a data ID into an instance or import a raw body.
    public sealed record MethodBinding(string Function,string Signature,string Input,string Write,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]string? PackVersion=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]string? Binding=null);

    // Replay must match the selected provider and every planned target.
    // Frame calls have a different completion contract. A managed resource
    // requires an independent grant and cannot become an ordinary pin here.
    static string BindingKey(PackCall pack)=>WorkerSourceRecipe.Hash(JsonSerializer.Serialize(new{
        pack.Id,pack.Version,pack.Implementation,pack.Targets,signature=pack.Signature.Format()}));
    FunctionSignature? DispatchSignature(MethodBinding method,Func<RevisionTarget,bool>? visible)
    {
        if(packCalls.TryGetValue(method.Function,out var pack))
            return pack.Frame==null&&!referenceCalls.ContainsKey(method.Function)&&pack.Version==method.PackVersion&&
                pack.Targets.Count>0&&BindingKey(pack)==method.Binding&&visible?.Invoke(EntryBody)!=false?pack.Signature:null;
        return method.PackVersion==null&&method.Binding==null&&widgetFunctions.TryGetValue(method.Function,out var local)&&
            Dependencies(method.Function,visible,provider:true)!=null?local.Signature:null;
    }

    // Replacing a helper of an already bound body must not introduce
    // another receiver, asynchronous completion or a dispatch cycle.
    bool ValidMethodBodies(IReadOnlyDictionary<string,JsonElement> overlay)=>
        references.Values.Select(d=>d.Reference?.Port?.Method?.Function).OfType<string>()
            .Where(composed.ContainsKey).Distinct(StringComparer.Ordinal)
            .All(id=>Dependencies(id,null,overlay:overlay,provider:true)!=null);

    bool MethodAllowed(ReadPort port,MethodBinding method,Func<RevisionTarget,bool>? visible)
    {
        if(DispatchSignature(method,visible) is not {} signature||signature.Format()!=method.Signature)return false;
        var args=signature.Args;
        // Only the selected input may be a flat snapshot. A scalar fold
        // cannot write it back. No unverified pack may supply an array.
        bool array=ValueArrayContract.Supports(port.Type);
        bool transform=array&&ArrayReturn(signature)&&widgetFunctions.ContainsKey(method.Function);
        if(array&&!transform&&!composed.ContainsKey(method.Function))return false;
        if(!transform&&!Primitive(signature.Return)||args.Any(a=>a.IsRef||a.Name.StartsWith("__cf",StringComparison.Ordinal)||
           !Primitive(a.Type)&&!(array&&!a.IsOut&&a.Name==method.Input&&a.Type==port.Type))||
           !args.Any(a=>!a.IsOut&&a.Type==port.Type&&a.Name==method.Input))return false;
        return method.Write=="$none"||referenceTypes?.HasPropertySetter==true&&
            (method.Write=="$return"?signature.Return==port.Type:
                args.Any(a=>a.IsOut&&a.Name==method.Write&&a.Type==port.Type));
    }

    internal IEnumerable<object> MethodChoices(ReadPort[] ports,Func<RevisionTarget,bool> visible,Func<RevisionTarget,bool> writable)
    {
        foreach(var p in ports)
        foreach(var (id,signature) in widgetFunctions.Select(k=>(k.Key,k.Value.Signature))
            .Concat(packCalls.Values.Select(k=>(k.Id,k.Signature))).OrderBy(k=>k.Item1,StringComparer.Ordinal))
        foreach(var input in signature.Args.Where(a=>!a.IsOut&&a.Type==p.Type))
        {
            var pack=packCalls.GetValueOrDefault(id);
            var read=new MethodBinding(id,signature.Format(),input.Name,"$none",pack?.Version,pack==null?null:BindingKey(pack));
            if(!MethodAllowed(p,read,visible))continue;
            IEnumerable<string> writes=signature.Args.Where(a=>a.IsOut).Select(a=>a.Name).Prepend("$return");
            yield return new{p.Supplier,p.Route,method=read,implementation=pack?.Implementation,targets=pack?.Targets,writes=writable(new(p.Owner,p.Field))?
                writes.Where(w=>MethodAllowed(p,read with{Write=w},visible)).ToArray():Array.Empty<string>()};
        }
    }

    Definition? ProjectMethod(JsonElement data,ReferenceLink source,ReadPort port,string receiver)
    {
        bool external=Shape(data,"function","signature","input","write","packVersion","binding");
        if(!external&&!Shape(data,"function","signature","input","write")||
           StringAt(data,"function") is not {} id||StringAt(data,"signature") is not {} signature||
           StringAt(data,"input") is not {} input||StringAt(data,"write") is not {} write)return null;
        if(external!=packCalls.ContainsKey(id))return null;
        var m=new MethodBinding(id,signature,input,write,external?StringAt(data,"packVersion"):null,external?StringAt(data,"binding"):null);
        if(!MethodAllowed(port,m,null))return null;
        return MethodBody(source,port,receiver,m,m.Write=="$none"?null:port);
    }

    // Both declared writes and a call site's output binding use this one
    // invocation. Capture the live target once, even for a nested receiver.
    Definition? MethodBody(ReferenceLink source,ReadPort port,string receiver,MethodBinding m,ReadPort? destination)
    {
        string input=m.Input,write=m.Write;
        var fn=DispatchSignature(m,null)!;
        var api=new FunctionSignature(fn.Args.Where(a=>a.Name!=input).ToList(),fn.Return);
        string Q(string value)=>JsonSerializer.Serialize(value);
        string Target(ReadPort p)=>$"__cfTarget,{Q(p.Owner)},{Q(p.FieldId)},{Q(p.FieldHash)}";
        string ReadField(ReadPort p){
            string expr=$"({p.Type})calls.Read.Invoke({Target(p)})";
            return ValueArrayContract.Supports(p.Type)?$"({p.Type})({expr}).Clone()":expr;
        }
        string read=ReadField(port);
        string args=string.Join(",",fn.Args.Select(a=>a.Name==input?read:a.IsOut?"out @"+a.Name:"@"+a.Name));
        string body=$"var __cfTarget={receiver};\nvar __cfResult=calls.Dispatch.Invoke({args});\n";
        if(ValueArrayContract.Supports(fn.Return)){
            body+=$"if (__cfResult == null || __cfResult.Length > {ValueArrayContract.Limit}) throw new System.InvalidOperationException();\n";
            if(fn.Return=="string[]")
                body+=$"foreach (var __cfItem in __cfResult) if (__cfItem == null || __cfItem.Length > {ValueArrayContract.StringLimit}) throw new System.InvalidOperationException();\n";
            // A provider can return a previously retained array. Never give
            // the live instance or a downstream caller that same reference.
            body+=$"__cfResult=({fn.Return})__cfResult.Clone();\n";
        }
        if(destination is {} output)
        {
            string value=write=="$return"?"__cfResult":"@"+write;
            body+=$"calls.CommitValue.Invoke({Target(output)},{value});\n{value}={ReadField(output)};\n";
        }
        body+="return __cfResult;";
        return AuthoredSourceTarget.Valid(body)?new(api,body,Reference:source with{Operation="method",Port=port with{Method=m}}):null;
    }

    string MethodImports(ReadPort port)=>port.Method is not {} m?"":
        $"import {m.Function} as Dispatch {DispatchSignature(m,null)!.Format(false)}; "+
        (m.Write=="$none"?"":$"import {FeatureBlueprint.PropertySetter} as CommitValue (object, string, string, string, object) -> void; ");
}

internal sealed partial class TargetCollaborationProbe
{
    object? VisibleDeclaration(Role role,string id)
    {
        if(functions?.Reference(id)?.Reference is not {} link||!role.Read.Contains(link.Owner)||
           !role.Read.Contains(link.Schema)||!CanReadField(role,new(link.Owner,link.Field)))return null;
        bool Visible(RevisionTarget t)=>McpTargetVisible(role,t);
        if(link.Operation=="supply"&&!functions.VisibleSupply(link,Visible))return null;
        return link.Port!=null&&!functions.CanReadPort(link.Port,Visible)?null:link;
    }

    // Project only visible live property sites. Never include a descriptor's
    // entire field array, object data, hidden dependencies or other drafts.
    object? ReceiverOrigins(Role role,string id,RevisionTarget? field=null)
    {
        if(blueprints.FindScope(id) is not {} scope||field!=null&&field!=scope.ViewTarget||
           scope.Observed?.NativePropertyContracts is not {} contracts||!role.Read.Contains(id)||
           !CanReadField(role,scope.ViewTarget))return null;
        var ports=new Dictionary<string,RuntimeObjectContracts.PropertyPort>(StringComparer.Ordinal);
        foreach(var entry in BlueprintTree.Nodes(scope.View(journal)))
        {
            var node=entry.Node;
            if(!FeatureBlueprint.IsPropertyNode(node["kind"]?.ToString())||
               node["propertyOwner"]?.ToString() is not {} owner||node["field"]?.ToString() is not {} name||
               node["fieldContractHash"]?.ToString() is not {} hash||
               contracts[owner] is not System.Text.Json.Nodes.JsonObject descriptor||
               descriptor["dependencies"]!.AsArray().Any(x=>!role.Read.Contains(x!.ToString()))||
               !CanReadField(role,new(owner,name))||
               RuntimeObjectContracts.ResolvePort(descriptor,owner,name,hash) is not {} port)continue;
            ports.Add(entry.Key,port);
        }
        return ports.Count==0?null:ports;
    }
}
