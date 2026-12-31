using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed partial class LegacyWorkspace
{
    // Host-only and invocation-local. The public JSON RunTyped and RunShared
    // APIs still do not accept, resolve or return live handles.
    internal sealed record ReferenceInput(string Owner,string Function,string Provider,string Schema);

    internal TypedLegacyResult InvokeReferences(LegacyRead read,string function,string provider,string target,
        JsonElement arguments,ReferenceInput[]?[] inputs)
    {
        lock(gate)
        {
            var registry=read.Registry!;
            string project=registry.Project.Namespace+"::<project>";
            if(!registry.Project.Targets.TryGetValue(target,out var targetReference))
                throw new InvalidDataException("Declared target required");
            _=registry.Get(targetReference.Id,"buildtarget",project,targetReference.Loc);
            var entry=registry.Get(function,"function",project);
            var signature=entry.Signature!;
            if(signature.Args.Count>16||signature.Args.Any(arg=>arg.Mode is not null))
                throw new InvalidDataException("Direct synchronous Function required");
            if(signature.Args.Count!=inputs.Length||arguments.GetArrayLength()!=inputs.Length||
               !inputs.Any(i=>i is not null)||InformationReferences.IsType(signature.Return))
                throw new InvalidDataException("Exact typed context reference inputs required");
            var planner=new Planner(registry,target);
            planner.Bind(function,function);
            var expected=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                [function]=provider,
                ["Confectory.ObjectModel::Create"]="Confectory.ObjectModel::CreateBody",
                ["Confectory.ObjectModel::Access"]="Confectory.ObjectModel::AccessBody"
            };
            var sources=new Dictionary<string,string>(StringComparer.Ordinal);
            var suppliers=new Dictionary<string,ReferenceInput>(StringComparer.Ordinal);
            for(int i=0;i<inputs.Length;i++)
            {
                var arg=signature.Args[i];
                if(inputs[i] is not { } items)
                {
                    if(InformationReferences.IsType(arg.Type))throw new InvalidDataException("Missing reference input");
                    continue;
                }
                if(!InformationReferences.IsType(arg.Type)||items.Length>ValueArrayContract.Limit||
                   !arg.Type.EndsWith("[]",StringComparison.Ordinal)&&items.Length!=1)
                    throw new InvalidDataException("Reference shape differs");
                var element=InformationStructs.BaseType(arg.Type);
                foreach(var input in items)
                {
                    var owner=registry.Get(input.Owner,"object",project);
                    var supplier=registry.Get(input.Function,"function",project);
                    if(element!=InformationReferences.Type(input.Schema)||supplier.Signature!.Args.Count!=0||
                       supplier.Signature.Return!=element||owner.Provides.GetValueOrDefault(input.Function)?.Id!=input.Provider||
                       !suppliers.TryAdd(input.Owner,input)&&suppliers[input.Owner]!=input)
                        throw new InvalidDataException("Selected reference source differs");
                    if(!RuntimeObjectContracts.Describe(registry,input.Owner,project)["schemas"]!.AsArray().Any(id=>id!.ToString()==input.Schema))
                        throw new InvalidDataException("Selected object no longer uses the requested information");
                    planner.Bind(input.Owner,input.Function);
                    if(!expected.TryAdd(input.Function,input.Provider)&&expected[input.Function]!=input.Provider)
                        throw new InvalidDataException("Ambiguous reference source");
                }
            }
            // Compile only the approved call, its explicit suppliers and the
            // original native Create/Access dependency. No project Main.
            var nodes=planner.Bindings.ToArray();
            if(nodes.Length>64||nodes.Any(n=>expected.GetValueOrDefault(n.Value.Function)!=n.Value.Implementation))
                throw new InvalidDataException("Unexpected provider in reference closure");
            var definitions=new Dictionary<string,InformationStructs.Definition>(StringComparer.Ordinal);
            foreach(var (id,implId) in expected)
            {
                var fn=registry.Get(id,"function");
                var impl=registry.Get(implId,"implementation");
                string variant=impl.Bodies.ContainsKey(target)?target:"common";
                if(!impl.Bodies.TryGetValue(variant,out var body)||body.SourceKind!="csharp"||
                    !Direct(fn)||!DirectImplementation(impl)||!fn.Signature!.Matches(impl.Signature))
                    throw new InvalidDataException("Exact direct native Function required");
                string path=PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!,body.Path,body.Loc);
                sources.Add(Generation.Symbol(id)+".cs",Generation.ContractSource(fn));
                sources.Add(Generation.Symbol(implId)+".cs",Generation.ImplementationSource(impl,LegacyRead.Decode(read.Read(path)),ActionLocation(body.Origin,body.Path,path)));
                foreach(var type in InformationStructs.SignatureTypes(fn.Signature))
                foreach(var origin in new[]{id,implId})
                foreach(var definition in InformationStructs.ResolveAll(registry,type,origin))
                {
                    if(definition.Kind is not ("reference" or "schema" or "enum")||definition.PublicContracts?.Count>0||
                        definition.Kind=="reference"&&definition.ClrType!=type)
                        throw new InvalidDataException("Only direct references and closed value contracts are supported");
                    if(!definitions.TryAdd(definition.ClrType,definition)&&definitions[definition.ClrType].Source!=definition.Source)
                        throw new InvalidDataException("Conflicting nominal contracts");
                    if(definitions.Count>256)throw new InvalidDataException("Too many nominal contracts");
                }
            }
            foreach(var definition in definitions.Values)
                sources.Add(Generation.Symbol(InformationStructs.SourceKey(definition))+".cs",definition.Source);
            sources.Add("Link.cs",SharedLink(nodes,entry,null,function,null,registry));
            read.VerifySources();
            var compiler=new global::Confectory.Headless.Core.RoslynCompiler();
            string stamp=compiler.Fingerprint();
            string unit=JsonData.Digest(new{format="private-reference-v1",function,provider,target,stamp,
                sources=sources.OrderBy(x=>x.Key,StringComparer.Ordinal).ToArray()});
            var output=PrivateUnits?.Lookup(unit) is {} prior
                ?new global::Confectory.Headless.Core.RoslynCompiler.Output(true,"",stamp,prior)
                :compiler.CompileLibrary(sources,"ContextReferences",[],TypedDirectory(),stamp);
            if(!output.Success)throw new InvalidOperationException(output.Diagnostics);
            read.VerifySources();
            PrivateUnits?.Record(unit,output.Assembly!);
            var descriptor=new ReferenceEntry(unit,JsonData.HashBytes(output.Assembly!),signature.Args.Select(p=>p.Type).ToArray(),signature.Return,inputs,
                suppliers.Keys.ToDictionary(x=>x,x=>(JsonNode)RuntimeObjectContracts.Describe(registry,x,project)),
                suppliers.Values.Select(x=>x.Schema).Distinct().ToDictionary(x=>x,
                    x=>(JsonNode)RuntimeObjectContracts.DescribeReference(registry,x,project)));
            if(PrivateUnits?.Basis is {} basis)PrivateUnits.Prepared=new(basis,stamp,References:descriptor);
            PrivateUnits?.Seal();
            return RunReferences(descriptor,output.Assembly!,arguments);
        }
    }

    internal sealed record ReferenceEntry(string Key,string Hash,string[] Parameters,string ReturnType,ReferenceInput[]?[] Inputs,
        Dictionary<string,JsonNode> Shapes,Dictionary<string,JsonNode> Contracts);

    static TypedLegacyResult RunReferences(ReferenceEntry entry,byte[] image,JsonElement arguments)
    {
        var inputs=entry.Inputs;
        if(arguments.ValueKind!=JsonValueKind.Array||arguments.GetArrayLength()!=inputs.Length)
            throw new InvalidDataException("Reference argument count changed");
        var context=new AssemblyLoadContext("SelectedReference",isCollectible:true);
        try
        {
            using var stream=new MemoryStream(image,writable:false);
            var assembly=context.LoadFromStream(stream);
            var method=assembly.GetType("SharedLegacyEntry",true)!.GetMethod("Invoke")!;
            var types=method.GetParameters().Select(p=>p.ParameterType).ToArray();
            if(!types.Select(t=>ValueArrayContract.Name(t)??TypeName(t)).SequenceEqual(entry.Parameters)||TypeName(method.ReturnType)!=entry.ReturnType)
                throw new InvalidDataException("Compiled context signature differs");
            // Complete admission of every parameter and binding before any provider runs.
            var values=new object?[types.Length];
            var factories=new Dictionary<string,(Type Type,MethodInfo Factory,MethodInfo Invoke)>(StringComparer.Ordinal);
            for(int i=0;i<types.Length;i++)
            {
                if(inputs[i] is not {} rows){
                    values[i]=ValueArrayContract.Name(types[i]) is {} name
                        ?ValueArrayContract.Decode(name,arguments[i]):DecodeArgument(types[i],arguments[i]);
                    continue;
                }
                var element=types[i].IsSZArray?types[i].GetElementType()!:types[i];
                foreach(var row in rows)Prepare(row,element);
            }
            void Prepare(ReferenceInput input,Type type)
            {
                string symbol=Generation.BindingSymbol(new(input.Owner,input.Function));
                var factory=assembly.GetType(symbol,true)!.GetMethod("Create")!;
                var invoke=factory.ReturnType.GetMethod("Invoke")!;
                if(invoke.ReturnType!=type)throw new InvalidDataException("Nominal reference return differs");
                factories[input.Owner]=(type,factory,invoke);
            }
            var handles=new Dictionary<string,object>(StringComparer.Ordinal);
            object Resolve(ReferenceInput input)
            {
                if(handles.TryGetValue(input.Owner,out var prior))return prior;
                var (type,factory,invoke)=factories[input.Owner];
                var carrier=invoke.Invoke(factory.Invoke(null,null),null)!;
                if(type.GetField("Owner")!.GetValue(carrier) as string!=input.Owner||
                    type.GetField("Target")!.GetValue(carrier) is not object[] {Length:3} handle||
                    handle[1] is not JsonObject actual||!JsonNode.DeepEquals(actual,entry.Shapes[input.Owner]))
                    throw new InvalidDataException("Provider did not supply the selected live object at the confirmed contract");
                // Revalidate the current nominal contract against the very same
                // handle. Never synthesize an instance from an ID or data.
                var contract=entry.Contracts[input.Schema];
                _=type.GetMethod("Bind")!.Invoke(null,[handle,contract.ToJsonString()]);
                handles.Add(input.Owner,carrier);
                return carrier;
            }
            for(int i=0;i<types.Length;i++)
            {
                if(inputs[i] is not {} rows)continue;
                if(!types[i].IsSZArray){values[i]=Resolve(rows[0]);continue;}
                var list=Array.CreateInstance(types[i].GetElementType()!,rows.Length);
                for(int j=0;j<rows.Length;j++)list.SetValue(Resolve(rows[j]),j);
                values[i]=list;
            }
            var result=method.Invoke(null,values);
            return new(JsonData.HashBytes(image),EncodeResult(method.ReturnType,result));
        }
        finally{context.Unload();}
    }
}
