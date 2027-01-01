using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    internal sealed record OutputAdapter(string Id,NewFunction Function,JsonElement? Binding);

    // Each offer comes from the supplier's initialized, effective fields.
    // Compare the compiler-generated target expression, not just owner or
    // field hashes: two siblings can have the very same nominal contract.
    IEnumerable<(JsonElement Binding,Projection Destination)> OutputStores(Definition method,
        Func<RevisionTarget,bool>? visible,Func<RevisionTarget,bool>? writable)
    {
        if(method.Reference?.Port is not {Route:not null,Method.Write:"$none"} input||
           referenceTypes?.HasPropertySetter!=true||
           Reference(input.Supplier)?.Reference is not {Slots:not null} root)yield break;
        var ports=Projections(input.Supplier,root).ToArray();
        var current=ports.Single(p=>p.Port==(input with{Method=null}));
        foreach(var destination in ports){
            var p=destination.Port;
            var field=new RevisionTarget(p.Owner,p.Field);
            if(destination.Target!=current.Target||p.Owner!=input.Owner||p.Schema!=input.Schema||
               p.Version!=input.Version||visible?.Invoke(field)==false||writable?.Invoke(field)==false)continue;
            JsonElement Binding(string pin)=>JsonSerializer.SerializeToElement(new{
                pin,supplier=p.Supplier,route=p.Route,owner=p.Owner,schema=p.Schema,
                field=p.Field,fieldId=p.FieldId,fieldHash=p.FieldHash,type=p.Type,version=p.Version});
            if(method.Signature.Return==p.Type)yield return (Binding("$return"),destination);
            foreach(var arg in method.Signature.Args.Where(a=>a.IsOut&&a.Type==p.Type))
                yield return (Binding(arg.Name),destination);
        }
    }

    // A call-site specialization is derived, never imported from an edit.
    // The graph still executes one synchronous call in its original position.
    OutputAdapter? BindOutput(string id,Definition method,JsonElement requested,
        Func<RevisionTarget,bool>? visible,Func<RevisionTarget,bool>? writable)
    {
        if(requested.ValueKind!=JsonValueKind.Object)return null;
        foreach(var (binding,destination) in OutputStores(method,visible,writable)){
            if(!JsonElement.DeepEquals(requested,binding))continue;
            var source=method.Reference!;
            var port=source.Port!;
            var dispatch=port.Method! with{Write=StringAt(binding,"pin")!};
            var body=MethodBody(source,port,destination.Target,dispatch,destination.Port);
            if(body==null||body.Signature.Format()!=method.Signature.Format())return null;
            string name="Output_"+WorkerSourceRecipe.Hash(id+"\n"+binding.GetRawText())[..32];
            return new(Qualified(name),new(name,body,body.Text,Unbound:true),binding);
        }
        return null;
    }
}
