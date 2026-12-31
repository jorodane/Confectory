using System.Text.Json;
using System.Text.Json.Nodes;

namespace Confectory.Core;

// A closed call site for approved native pack authors. Keep the compiler's
// normal import machinery responsible for each typed implementation. Never
// resolve a name supplied by the live receiver into an import.
public static class VirtualCall
{
    public sealed record Alternative(string Receiver,string Implementation,string Origin,string Descriptor);
    public sealed record Site(string Signature,Alternative[] Alternatives,string Imports,string Body)
    {
        public string? AsyncMetadata {get;init;}
    }

    // Emit a wrapper with an additional first parameter
    // 'object liveReceiver'. The rest of its ABI is the declared method ABI.
    public static Site Plan(Registry registry,string parent,string feature,IReadOnlyList<string> receivers,
        Func<string,bool> permitted) => PlanCore(registry,parent,feature,receivers,permitted,false);
    static Site PlanCore(Registry registry,string parent,string feature,IReadOnlyList<string> receivers,
        Func<string,bool> permitted,bool frame)
    {
        void Require(string id){
            if(!permitted(id))throw new UnauthorizedAccessException("Virtual call exceeds approved scope");
        }
        Require(parent);Require(feature);
        const string selector="Confectory.ObjectModel::DispatchIndex";
        if(!frame){Require(selector);Require(selector+"Body");}
        var fn=registry.Get(feature,"function");
        var sig=fn.Signature!;
        var asyncContract=BlueprintAsync.Read(fn);
        BuildError Invalid()=>new("VIRTUAL_CONTRACT","Expected distinct concrete receivers of one explicit supported contract",fn.Loc);
        if(frame&&BlueprintAsync.Frame(fn)==null||BlueprintExecutionBranches.Has(fn)||receivers.Count==0||receivers.Distinct(StringComparer.Ordinal).Count()!=receivers.Count||
           !registry.Project.Targets.Any()||sig.Return is not ("int" or "bool" or "string" or "long" or "float" or "double" or "void")||
           sig.Args.Any(p=>p.Name is "liveReceiver" or "calls"||p.Mode!=null&&!p.IsOut||
                p.Type is not ("int" or "bool" or "string" or "long" or "float" or "double")))throw Invalid();
        var options=new List<Alternative>();
        var imports=frame?new List<string>():new List<string>{$"import {selector} as VirtualIndex (object,string,string[]) -> int in {parent};"};
        var branches=new List<string>();
        foreach(var id in receivers){
            Require(id);
            var descriptor=RuntimeObjectContracts.Describe(registry,id);
            if(descriptor["kind"]!.ToString()!="object"||
                !descriptor["lineage"]!.AsArray().Any(x=>x!.ToString()==parent))throw Invalid();
            foreach(var dep in descriptor["dependencies"]!.AsArray())Require(dep!.ToString());
            if(!registry.Effective(id).Provides.TryGetValue(feature,out var actual))throw Invalid();
            var origin=actual.Origin??id;
            Require(origin);Require(actual.Id);
            foreach(var target in registry.Project.Targets.Keys){
                var planner=new Planner(registry,target);
                planner.Bind(id,feature);
                if(!frame)planner.Bind(parent,selector);
                if(!frame&&planner.Bindings[new(parent,selector)].Implementation!=selector+"Body")throw Invalid();
                if(planner.Bindings[new(id,feature)].Implementation!=actual.Id)throw Invalid();
                foreach(var dep in planner.Reached)Require(dep);
                foreach(var dep in planner.Implementations.Keys)Require(dep);
                var impl=planner.Implementations[actual.Id];
                if(impl.Signature?.Format()!=sig.Format()||frame&&(impl.Parent!=null||impl.Imports.Count!=0)||
                    (impl.Bodies.GetValueOrDefault(target)??impl.Bodies.GetValueOrDefault("common"))?.SourceKind!=(frame?"blueprint":"csharp"))throw Invalid();
            }
            var n=options.Count;
            options.Add(new(id,actual.Id,origin,descriptor.ToJsonString()));
            imports.Add($"import {feature} as VirtualCase{n} {sig.Format(false)} in {id};");
            var args=string.Join(",",sig.Args.Select(a=>(a.IsOut?"out ":"")+"@"+a.Name));
            var call=$"calls.VirtualCase{n}.Invoke({args});";
            if(asyncContract!=null){
                var inputs=string.Join(",",sig.Args.Where(a=>!a.IsOut).Select(a=>"@"+a.Name));
                string endpoint=$"calls.VirtualCase{n}";
                if(BlueprintAsync.Cooperative(fn)){
                    endpoint=$"(({BlueprintAsync.CancelInterface(feature)}){endpoint})";
                    inputs=BlueprintAsync.WithArgument(BlueprintAsync.Token,inputs);
                }
                // Each feature owns its nominal result class. Map fields by
                // declared name, preserving cancellation and failure as tasks.
                var result="__selected";
                while(sig.Args.Any(a=>a.Name==result))result+="_";
                var fields=sig.Args.Where(a=>a.IsOut).Select(a=>a.Name).ToList();
                if(sig.Return!="void")fields.Add(BlueprintAsync.ReturnName(sig));
                var assignments=string.Join(",",fields.Select(name=>$"@{name}={result}.@{name}"));
                var check=frame&&BlueprintAsync.Cooperative(fn)?BlueprintAsync.Token+".ThrowIfCancellationRequested();":"";
                branches.Add($"case {n}:{{{check}var {result}=await {endpoint}.InvokeAsync({inputs}); {check}return new(){{{assignments}}};}}");
                continue;
            }
            branches.Add($"case {n}: "+(sig.Return=="void"?call+"return;":"return "+call));
        }
        string table=string.Join(",",options.Select(x=>JsonSerializer.Serialize(x.Descriptor)));
        string body=$"switch(calls.VirtualIndex.Invoke(liveReceiver,{JsonSerializer.Serialize(parent)},new string[]{{{table}}})){{"+
            string.Join("\n",branches)+"default:throw new System.InvalidOperationException();}";
        if(frame)body=string.Join("\n",branches);
        var wrapper=new FunctionSignature([new("object","liveReceiver"),..sig.Args],sig.Return);
        return new(wrapper.Format(),options.ToArray(),string.Join("\n",imports),body){AsyncMetadata=asyncContract?.ToJsonString()};
    }

    // The pack fixes the admissible receiver identities and an explicit
    // fallback. A cell authors the selector and keys as ordinary typed
    // bindings. Only default-constructible objects can use this adapter.
    public static Site Route(Registry registry,string parent,string feature,
        IReadOnlyList<(string Receiver,string Key)> cases,string fallback,Func<string,bool> permitted)
    {
        const string create="Confectory.ObjectModel::Create";
        var site=Plan(registry,parent,feature,[..cases.Select(x=>x.Receiver),fallback],permitted);
        if(!permitted(create)||!permitted(create+"Body"))throw new UnauthorizedAccessException("Virtual construction outside approved scope");
        var fn=registry.Get(feature,"function");
        var sig=fn.Signature!;
        var names=sig.Args.Select(a=>a.Name).Append("liveReceiver").Append("selector").Append("calls")
            .Append(BlueprintAsync.Token).ToHashSet(StringComparer.Ordinal);
        if(cases.Count==0||sig.Args.Any(a=>a.Name=="selector")||
           cases.Any(c=>!System.Text.RegularExpressions.Regex.IsMatch(c.Key,@"\Akey_[a-zA-Z_0-9]+\z")||!names.Add(c.Key)))
            throw new BuildError("VIRTUAL_KEYS","Distinct key_ input names required",fn.Loc);
        foreach(var target in registry.Project.Targets.Keys){
            var planner=new Planner(registry,target);
            planner.Bind(parent,create);
            if(planner.Bindings[new(parent,create)].Implementation!=create+"Body"||
               !planner.Reached.All(permitted)||!planner.Implementations.Keys.All(permitted))
                throw new UnauthorizedAccessException("Unapproved receiver construction");
        }
        var signature=new FunctionSignature([new("int","selector"),..cases.Select(c=>new Parameter("int",c.Key)),..sig.Args],sig.Return);
        var select=string.Concat(cases.Select((c,n)=>$"selector=={c.Key}?{JsonSerializer.Serialize(site.Alternatives[n].Descriptor)}:"))+
            JsonSerializer.Serialize(site.Alternatives[^1].Descriptor);
        var keys=string.Join(",",cases.Select(c=>c.Key));
        var guard=$"if(new global::System.Collections.Generic.HashSet<int>{{{keys}}}.Count!={cases.Count})throw new global::System.ArgumentException(\"Duplicate virtual key\");";
        var init=$"var liveReceiver=calls.VirtualCreate.Invoke({select},new string[0],new object[0]);";
        return site with{Signature=signature.Format(),Imports=site.Imports+$"\nimport {create} as VirtualCreate (string,string[],object[]) -> object in {parent};",
            Body=guard+init+site.Body};
    }
    // Frame methods are scoped imports, never synchronous receiver construction.
    // This closed graph selects an existing approved scope, with no runtime ID
    // lookup, injected context or application code in the routing document.
    public const string FrameProfile="frame-dispatch-v1";
    public sealed record FrameSite(Site Site,JsonObject Graph);

    public static FrameSite FrameRoute(Registry registry,string wrapper,string parent,string feature,
        IReadOnlyList<(string Receiver,string Key)> cases,string fallback,Func<string,bool> permitted)
    {
        if(!permitted(wrapper))throw new UnauthorizedAccessException();
        var entry=registry.Get(wrapper,"function");
        var method=registry.Get(feature,"function");
        var site=PlanCore(registry,parent,feature,[..cases.Select(c=>c.Receiver),fallback],permitted,true);
        var signature=new FunctionSignature([new("int","selector"),..cases.Select(c=>new Parameter("int",c.Key)),
            ..method.Signature!.Args],method.Signature.Return);
        if(cases.Count==0||entry.Signature?.Format()!=signature.Format()||
           !JsonNode.DeepEquals(BlueprintAsync.Read(entry),BlueprintAsync.Read(method))||
           BlueprintExecutionBranches.Has(entry)||signature.Args.Any(p=>p.Name is "calls" or BlueprintAsync.Token)||
           signature.Args.Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=signature.Args.Count||
           cases.Any(c=>!System.Text.RegularExpressions.Regex.IsMatch(c.Key,@"\Akey_[a-zA-Z_0-9]+\z")))
            throw new BuildError("FRAME_DISPATCH_SIGNATURE","Selector, distinct keys and exact method lifetime and ABI required",entry.Loc);
        var keys=string.Join(",",cases.Select(c=>c.Key));
        var guard=cases.Count==1?"":$"if(new global::System.Collections.Generic.HashSet<int>{{{keys}}}.Count!={cases.Count})throw new global::System.ArgumentException(\"Duplicate virtual key\");";
        var select=string.Concat(cases.Select((c,i)=>$"selector=={c.Key}?{i}:"))+cases.Count;
        var code=guard+"switch("+select+"){"+site.Body+"default:throw new global::System.InvalidOperationException();}";
        var graph=JsonSerializer.SerializeToNode(new{schema=1,profile=FrameProfile,feature=wrapper,
            contractHash=FeatureBlueprint.ContractHash(entry),parent,method=feature,
            methodHash=FeatureBlueprint.ContractHash(method),
            nodes=site.Alternatives.Select((a,i)=>new{id="VirtualCase"+i,kind="call",receiver=a.Receiver,
                implementation=a.Implementation,origin=a.Origin,key=i==cases.Count?null:cases[i].Key})})!.AsObject();
        return new(site with{Body=code,Signature=signature.Format()},graph);
    }

    public static FrameSite VerifyFrame(Registry registry,Element impl,JsonObject graph,Func<string,bool> permitted)
    {
        BuildError Invalid()=>new("FRAME_DISPATCH_CONTRACT","Stale frame route or unapproved scope, alias, provider or signature",impl.Loc);
        if(impl.Parent!=null||impl.Imports.Count<2||graph["parent"] is not JsonValue parent||
           graph["method"] is not JsonValue method||impl.Signature is not {} sig||
           sig.Args.Count<impl.Imports.Count||impl.Bodies.Values.Any(b=>b.SourceKind!="blueprint"))throw Invalid();
        var receivers=new List<string>();
        for(int i=0;i<impl.Imports.Count;i++){
            if(!impl.Imports.TryGetValue("VirtualCase"+i,out var link)||link.Scope is not {} receiver||
                link.Id!=method.ToString())throw Invalid();
            receivers.Add(receiver);
        }
        var route=FrameRoute(registry,impl.Function!,parent.ToString(),method.ToString(),
            receivers.SkipLast(1).Select((id,i)=>(id,sig.Args[i+1].Name)).ToArray(),receivers[^1],permitted);
        if(route.Site.Signature!=sig.Format()||!JsonNode.DeepEquals(route.Graph,graph))throw Invalid();
        return route;
    }
}
