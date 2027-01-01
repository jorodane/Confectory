using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// A frozen typed projection of one explicitly initialized field. A project
// declaration is not a runtime object. Only an approved public supplier may
// create the receiver. Do not hydrate the instance from journal/draft data.
internal sealed partial class TypedDataCatalog
{
    internal FunctionCreation.ReadPort? ReadablePort(string supplier,FunctionCreation.ReferenceLink link,FunctionCreation.RunSlot? list=null)
    {
        if(!HasObjectFactory||link.Operation!="supply"||link.Direct!=link.Schema||
           DirectSchema(link.Owner)!=link.Direct||(link.Slots==null?!PairLocked(link.Direct):!RunOwner(link.Owner,link.Direct))||!PairInstance(link.Direct,link.Owner))return null;
        try
        {
            var read=registry.Get(FeatureBlueprint.PropertyReader,"function");
            var body=registry.Get(read.Id+"Body","implementation");
            if(read.Signature?.Format(false)!="(object, string, string, string) -> object"||
                read.Provides.GetValueOrDefault(read.Id)?.Id!=body.Id||body.Function!=read.Id||
                !read.Signature.Matches(body.Signature)||body.Bodies.Count!=1||
                !body.Bodies.TryGetValue("common",out var common)||common.SourceKind!="csharp")return null;
            var meta=RuntimeObjectContracts.Describe(registry,link.Owner);
            var f=meta["fields"]!.AsArray().SingleOrDefault(x=>x!["name"]!.ToString()==link.Field);
            if(f==null||!ObservedBlueprint.SupportedPropertyField(f)||
               RuntimeObjectContracts.ResolveSupplyPort(registry,meta,link.Owner,link.Direct,link.Field,f["hash"]!.ToString()) is not {} port)return null;
            if(list!=null)
            {
                if(!list.Dynamic||!list.Many||port.Id!=list.Id||port.Hash!=list.Hash||
                   f["cardinality"]!.ToString()!="multiple"||f["type"]!.ToString()!=list.Type||
                   f["kind"]!.ToString()!=(list.Sources.Length==0?"general":"reference"))return null;
            }
            else if(f["kind"]!.ToString()!="general"||f["cardinality"]!.ToString()!="single"||
                f["clrType"]!.ToString() is not ("bool" or "int" or "string"))return null;
            return new(link.Owner,link.Schema,link.Field,supplier,f["id"]!.ToString(),f["hash"]!.ToString(),
                f["clrType"]!.ToString(),registry.Packs["Confectory.ObjectModel"].Version.ToString());
        }
        catch(BuildError){return null;}
    }
}

internal sealed partial class FunctionCreation
{
    public sealed record ReadPort(string Owner,string Schema,string Field,string Supplier,string FieldId,string FieldHash,string Type,string Version,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        MethodBinding? Method=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        string? Route=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        ListBinding? List=null);
    bool VisibleReferenceFunction(string id,Func<RevisionTarget,bool> visible)
    {
        var name=id.Split("::").Last();
        return Qualified(name)==id&&visible(ContractTarget(name))&&visible(BodyTarget(name));
    }
    internal bool CanReadPort(ReadPort port,Func<RevisionTarget,bool> visible)=>
        visible(new(port.Owner,port.Field))&&
        (port.List?.Member is not {} member||visible(new(member.Owner,member.Field)))&&VisibleReferenceFunction(port.Supplier,visible)&&
        Reference(port.Supplier)?.Reference is {} source&&VisibleSupply(source,visible)&&
        (port.Method==null||MethodAllowed(port,port.Method,visible));

    internal IEnumerable<ReadPort> ReadPorts(string owner,Func<RevisionTarget,bool> visible)
    {
        foreach(var (id,d) in references)
            if(d.Reference is {Operation:"supply"} link&&link.Owner==owner&&VisibleReferenceFunction(id,visible)&&VisibleSupply(link,visible))
                foreach(var projection in Projections(id,link))yield return projection.Port;
    }
    Definition? ProjectRead(JsonElement request)
    {
        bool method=StringAt(request,"operation")=="method";
        if(StringAt(request,"supplier") is not {} id||Reference(id)?.Reference is not {Operation:"supply"} source)return null;
        var keys=new List<string>{"operation","owner","schema","field","supplier","fieldHash","version"};
        if(method)keys.Add("method");
        if(source.Slots!=null)keys.Add("route");
        if(!Shape(request,keys.ToArray())||StringAt(request,"owner")!=source.Owner||StringAt(request,"schema")!=source.Schema||
           Projections(id,source).SingleOrDefault(x=>x.Port.Route==StringAt(request,"route")) is not {Port:var p,Target:var target,RootField:var rootField}||
           StringAt(request,"field")!=p.Field||
           StringAt(request,"fieldHash")!=p.FieldHash||StringAt(request,"version")!=p.Version)return null;
        source=source with{Slots=null,Field=rootField};
        if(method)return ProjectMethod(request.GetProperty("method"),source,p,target);
        if(!Primitive(p.Type)&&!ValueArrayContract.Supports(p.Type))return null;
        // Same explicit owner, stable field ID and contract hash as a native
        // property node. Project the typed reference's actual live Target once.
        return ReadBody(source,p,target);
    }
    Definition ReadBody(ReferenceLink source,ReadPort p,string target)
    {
        string Q(string s)=>JsonSerializer.Serialize(s);
        string read=$"({p.Type})calls.Read.Invoke(target,{Q(p.Owner)},{Q(p.FieldId)},{Q(p.FieldHash)})";
        if(ValueArrayContract.Supports(p.Type))read=$"({p.Type})({read}).Clone()";
        string code=$"var target={target};\nreturn {read};";
        return new(new([],p.Type),code,Reference:source with{Operation="read",Port=p});
    }
    string ReadImports(ReadPort p,bool explicitTarget)=>
        (explicitTarget?"":$"import {p.Supplier} as Receiver {Reference(p.Supplier)!.Signature.Format(false)}; ")+
        $"import {FeatureBlueprint.PropertyReader} as Read (object, string, string, string) -> object; "+MethodImports(p)+ListImports(p);

    bool Readable(string id,Func<RevisionTarget,bool>? visible,out Definition def)
    {
        def=Reference(id)!;
        return def?.Reference is {Port:{} p}&&Reference(p.Supplier)?.Reference is {} source&&
            (visible==null||VisibleReferenceFunction(id,visible)&&CanReadPort(p,visible))&&
            Projections(p.Supplier,source,p.List!=null).Any(x=>x.Port==(p with{Method=null}))&&
            (p.Method==null||MethodAllowed(p,p.Method,visible));
    }
    // One callable projection for object editors, discovery and composition.
    // The confirmed receiver owns the method. An ordinary referenced object,
    // its container and the provider pack do not acquire one by association.
    internal object[] Readers(Func<RevisionTarget,bool> visible,string? owner=null,Func<RevisionTarget,bool>? writable=null)=>references.Keys
        .Where(id=>(owner==null||references[id].Reference?.Owner==owner)&&Readable(id,visible,out _))
        .Order(StringComparer.Ordinal).Select(id=>{
            var d=references[id];
            var method=d.Reference!.Port!.Method;
            string? provider=method==null?null:packCalls.GetValueOrDefault(method.Function)?.Implementation??
                CallableSource(method.Function.Split("::").Last()).ObjectId;
            var dependencies=method!=null&&composed.ContainsKey(method.Function)?
                Dependencies(method.Function,visible,provider:true)!.Append(method.Function).ToArray():null;
            var port=d.Reference.Port;
            return (object)new{id,provider,dependencies,targetSources=Targets(d,visible,writable),stores=writable==null?null:
                OutputStores(d,visible,writable).Select(s=>s.Binding).ToArray(),sources=port.List?.SelectsSource==true?Pool(port):null,declarationOwner=d.Reference.Owner,origin="property",signature=d.Signature.Format(),result=d.Signature.Return,
                inputs=d.Signature.Args.Where(a=>!a.IsOut).Select(a=>new{a.Name,a.Type}),
                outputs=d.Signature.Args.Where(a=>a.IsOut).Select(a=>new{a.Name,a.Type}),receiver=d.Reference!.Port};
        }).ToArray();
}
