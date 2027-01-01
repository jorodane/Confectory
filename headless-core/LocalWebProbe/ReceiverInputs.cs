using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // This reserved argument is present only on an explicitly targeted call.
    // It is lowered to a nominal reference carrier, never a string or a data ID.
    const string CallTarget="__call_target__";
    static bool Targeted(JsonElement row)=>row.TryGetProperty("arguments",out var args)&&
        args.ValueKind==JsonValueKind.Object&&args.TryGetProperty(CallTarget,out _);

    Definition? LiveSource(string id,Func<RevisionTarget,bool>? visible)=>
        Reference(id) is {Reference:{Operation:"supply",Slots:not null} link} d&&
        (visible==null||VisibleReferenceFunction(id,visible)&&VisibleSupply(link,visible))?d:null;

    // An input contract names a supplier as a witness to its required
    // initialized slots. It neither invokes that supplier nor copies its values.
    bool AcceptsSource(string required,string actual)
    {
        if(LiveSource(required,null)?.Reference is not {} expected||
           LiveSource(actual,null)?.Reference is not {} source||
           expected.Owner!=source.Owner||expected.Schema!=source.Schema)return false;
        return expected.Slots!.Where(s=>s.Sources.Length==0).All(s=>
            source.Slots!.Any(x=>x.Sources.Length==0&&x.Id==s.Id&&x.Hash==s.Hash&&x.Many==s.Many&&x.Type==s.Type));
    }

    IEnumerable<object> LiveSources(Func<RevisionTarget,bool> visible)
    {
        var available=references.Keys.Where(id=>LiveSource(id,visible)!=null).Order(StringComparer.Ordinal).ToArray();
        foreach(var id in available){
            var d=Reference(id)!;
            var link=d.Reference!;
            yield return new{id,origin="object",link.Owner,link.Schema,signature=d.Signature.Format(),
                inputs=Array.Empty<object>(),outputs=Array.Empty<object>(),result=d.Signature.Return,
                fields=link.Slots!.Where(s=>s.Sources.Length==0).Select(s=>s.Id).ToArray(),
                accepts=available.Where(actual=>AcceptsSource(id,actual)).ToArray()};
        }
    }

    bool TargetField(string id,ReadPort field)=>LiveSource(id,null)?.Reference is {} link&&
        link.Owner==field.Owner&&link.Schema==field.Schema&&link.Slots!.Any(s=>s.Sources.Length==0&&
            s.Id==field.FieldId&&s.Hash==field.FieldHash&&s.Field==field.Field);
    string[] Targets(Definition d,Func<RevisionTarget,bool> visible,Func<RevisionTarget,bool>? writable)
    {
        if(d.Reference?.Port is not {Route:not null,List:null} p||
           p.Method is {Write:not "$none"}&&writable?.Invoke(new(p.Owner,p.Field))!=true)return [];
        return references.Keys.Where(id=>TargetField(id,p)&&LiveSource(id,visible)!=null).Order(StringComparer.Ordinal).ToArray();
    }

    // Only preceding supply cells or typed inputs can establish provenance.
    // CallLayout also checks dominance, branch scope and exact pin types.
    bool CheckTargets(JsonElement steps,List<(string Cell,Callee Function)> slots,Func<RevisionTarget,bool>? visible)
    {
        var sources=new Dictionary<string,string>();
        var parameters=new Dictionary<string,string>();
        var used=new HashSet<string>();
        foreach(var arg in steps[0].GetProperty("parameters").EnumerateArray()){
            if(StringAt(arg,"supplier") is not {} id)continue;
            if(LiveSource(id,visible) is not {} provider||provider.Signature.Return!=StringAt(arg,"type")||
               !parameters.TryAdd(StringAt(arg,"name")!,id))return false;
        }
        if((parameters.Count!=0||slots.Any(s=>s.Function.Live||s.Function.Targeted||
            s.Function.Signature.Args.Any(a=>InformationReferences.IsType(a.Type))))&&
            slots.Any(s=>s.Function.Mode!=null))return false;
        for(int i=0;i<slots.Count;i++){
            var (key,fn)=slots[i];
            var pins=steps[i].GetProperty("arguments");
            foreach(var a in fn.Signature.Args.Where(a=>InformationReferences.IsType(a.Type))){
                var pin=pins.GetProperty(a.Name);
                string? actual=null;
                if(Shape(pin,"input")&&StringAt(pin,"input") is {} name){
                    parameters.TryGetValue(name,out actual);
                    used.Add(name);
                }else if(Shape(pin,"node")&&StringAt(pin,"node") is {} prior)sources.TryGetValue(prior,out actual);
                if(actual==null)return false;
                if(fn.Targeted&&a.Name==CallTarget){
                    if(!TargetField(actual,fn.Receiver!)||
                       fn.Store!.Binding is {} store&&!LiveSource(actual,null)!.Reference!.Slots!.Any(s=>
                           s.Sources.Length==0&&s.Id==StringAt(store,"fieldId")&&s.Hash==StringAt(store,"fieldHash")))return false;
                }else if(!composed.TryGetValue(fn.Id,out var recipe)||
                    !recipe[0].GetProperty("parameters").EnumerateArray().Any(p=>StringAt(p,"name")==a.Name&&
                        StringAt(p,"supplier") is {} required&&AcceptsSource(required,actual)))return false;
            }
            if(fn.Live)sources.Add(key,fn.Id);
        }
        return parameters.Keys.All(used.Contains);
    }

    OutputAdapter? TargetAdapter(string id,Definition d,OutputAdapter? existing,Func<RevisionTarget,bool>? writable)
    {
        var source=(existing?.Function.Definition??d).Reference!;
        var port=source.Port!;
        if(port is not {Route:not null,List:null}||port.Method is {Write:not "$none"}&&existing==null&&
            writable?.Invoke(new(port.Owner,port.Field))==false)return null;
        var output=existing==null?port:Projections(port.Supplier,Reference(port.Supplier)!.Reference!)
            .Single(x=>x.Port.Route==StringAt(existing.Binding!.Value,"route")).Port;
        var body=port.Method is {} method?MethodBody(source,port,CallTarget+".Target",method,method.Write=="$none"?null:output)
            :ReadBody(source,port,CallTarget+".Target");
        if(body==null||body.Signature.Format()!=d.Signature.Format())return null;
        var signature=new FunctionSignature([new(InformationReferences.Type(port.Schema),CallTarget),..body.Signature.Args],body.Signature.Return);
        var text=$"if (!{CallTarget}.IsBound || {CallTarget}.Owner != {JsonSerializer.Serialize(port.Owner)}) throw new System.InvalidOperationException();\n"+body.Text;
        body=body with{Signature=signature,Text=text};
        var name="Target_"+WorkerSourceRecipe.Hash(existing?.Id??id)[..32];
        return new(Qualified(name),new(name,body,text,Unbound:true),existing?.Binding);
    }
}
