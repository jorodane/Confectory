using System.Text;

namespace Confectory.Core;

public static partial class Generation
{
    // Only the selected provider can acquire a transport. No endpoint,
    // participant, implementation name or receiver comes from a value pin.
    public static bool SupportsSeatCalls(Planner plan)
    {
        // Both sides of an opt-in must be active in this very entry scope.
        // A handler selected for some other owner cannot enable a route.
        foreach(var node in plan.Bindings.Values){
            if(node.Owner!=plan.Registry.Project.Entry)continue;
            var policy=plan.Implementations[node.Implementation].Values;
            if(policy.TryGetValue("executionPolicy",out var version)&&version.Value.ToString()=="owned-seat-v1"&&
               policy.TryGetValue("seatContract",out var contract)&&policy.TryGetValue("seatProvider",out var provider)&&
               plan.Bindings.TryGetValue(new(node.Owner,contract.Value.ToString()),out var actual)&&
               actual.Implementation==provider.Value.ToString()&&
               PackPaths.Namespace(node.Implementation)==PackPaths.Namespace(actual.Implementation))return true;
        }
        return false;
    }

    // Pin the actual selected graph and its transitive provider bodies, never
    // file system paths, UI labels, project data or process-local capabilities.
    static string ServerKey(Planner plan,Binding root)
    {
        var seen=new HashSet<BindingKey>();
        var records=new List<object>();
        void Visit(Binding node)
        {
            if(!seen.Add(new(node.Owner,node.Function)))return;
            var impl=plan.Implementations[node.Implementation];
            var body=impl.Bodies.GetValueOrDefault(plan.Target)??impl.Bodies["common"];
            var pack=PackPaths.Namespace(body.Origin);
            string path=PackPaths.Owned(Path.GetDirectoryName(plan.Registry.Paths[pack])!,body.Path,body.Loc);
            var feature=plan.Registry.Get(node.Function,"function");
            if(impl.Function!=node.Function||node.Owner!=root.Owner||
               (node==root?body.SourceKind!="blueprint":pack==plan.Registry.Project.Namespace||BlueprintAsync.Has(feature))||
               impl.Imports.Values.Any(i=>i.Scope!=null)||
               node==root&&impl.Imports.Values.Any(i=>!BlueprintAsync.FrameSafeCalculation(plan.Registry.Get(i.Id,"function"))))
                throw new BuildError("EXECUTION_PROVIDER","Server calls require an independent value calculation",impl.Loc);
            records.Add(new{node.Function,node.Implementation,plan.Registry.Packs[pack].Version,
                contract=FeatureBlueprint.ContractHash(feature),body=JsonData.Digest(plan.Registry.Documents.Body(path)),
                imports=node.Imports.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new{p.Key,id=p.Value[1]}).ToArray()});
            foreach(var pair in node.Imports.OrderBy(p=>p.Key,StringComparer.Ordinal))
                Visit(plan.Bindings[new(pair.Value[0],pair.Value[1])]);
        }
        Visit(root);
        return JsonData.Digest(new{plan.Target,records});
    }

    static void ServerBinding(Planner plan,StringBuilder lines,StringBuilder routes,Element fn,Element original,
        Binding node,string name,string impl,bool scoped)
    {
        if(fn.Id!=original.Id||node.Owner!=plan.Registry.Project.Entry||PackPaths.Namespace(fn.Id)!=plan.Registry.Project.Namespace||
           !SupportsSeatCalls(plan)||BlueprintExecutionBranches.Has(fn))
            throw new BuildError("EXECUTION_OWNER","Server calls require a direct project function and an owned seat policy",fn.Loc);
        string key=ServerKey(plan,node);
        var sig=fn.Signature!;
        string result=BlueprintAsync.Result(fn),contract=BlueprintAsync.CancelInterface(fn.Id);
        string args=BlueprintAsync.InputArguments(sig),parameters=BlueprintAsync.InputParameters(sig);
        var fields=sig.Args.Where(a=>a.IsOut).Select(a=>a.Name).Append(BlueprintAsync.ReturnName(sig)).ToArray();
        int count=sig.Args.Count(a=>!a.IsOut);
        string inputs=string.Join(",",Enumerable.Range(0,count).Select(i=>"pins["+i+"]"));
        string values=string.Join(",",fields.Select(f=>"answer."+f));
        string assignments=string.Join(",",fields.Select((f,i)=>f+"=__reply["+i+"]"));
        lines.AppendLine($"internal sealed class {name} : {contract} {{");
        if(scoped)RunConstructor(lines,name);
        lines.AppendLine(RejectSynchronousEntry(fn));
        lines.AppendLine($$"""
            public global::System.Threading.Tasks.Task<{{result}}> InvokeAsync({{parameters}}) =>
                InvokeAsync(global::System.Threading.CancellationToken.None,{{args}});
            public async global::System.Threading.Tasks.Task<{{result}}> InvokeAsync({{BlueprintAsync.WithToken(parameters)}})
            {
                if(global::System.AppDomain.CurrentDomain.GetData("Confectory.Execution.Owner")
                    is not global::System.Func<string,int[],global::System.Threading.CancellationToken,global::System.Threading.Tasks.Task<int[]>> __send)
                    throw new global::System.InvalidOperationException("An authenticated owning client is required.");
                var __reply=await __send("{{key}}",new int[]{ {{args}} },{{BlueprintAsync.Token}}).ConfigureAwait(false);
                {{BlueprintAsync.Token}}.ThrowIfCancellationRequested();
                if(__reply.Length!={{fields.Length}})throw new global::System.IO.InvalidDataException();
                return new {{result}} { {{assignments}} };
            }
            }
            """);
        // Only the authenticated host's dispatch table reaches the body.
        // A value-only Blueprint must finish inline on the connection worker.
        routes.AppendLine($$"""
            __routes.Add("{{key}}",pins=>{
                if(pins.Length!={{count}})throw new global::System.ArgumentException();
                var task=(({{contract}})new {{impl}}(new {{name}}Imports())).InvokeAsync(global::System.Threading.CancellationToken.None,{{inputs}});
                if(!task.IsCompletedSuccessfully)throw new global::System.InvalidOperationException();
                var answer=task.Result;
                return new int[]{ {{values}} };
            });
            """);
    }
}
