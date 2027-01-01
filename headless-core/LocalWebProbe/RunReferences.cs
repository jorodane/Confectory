using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class TypedDataCatalog
{
    // Only direct local pairs. On confirmation the supplier itself becomes
    // a nominal consumer, just like a reference from another declaration.
    internal bool RunOwner(string owner,string schema)=>HasObjectFactory&&DirectSchema(owner)==schema&&
        PairInstance(schema,owner)&&!standaloneSchemas.Contains(schema);

    internal FunctionCreation.Definition? RunDefinition(string owner,string schema,JsonElement values,
        Func<string,string,bool> accepts)
    {
        if(!RunOwner(owner,schema)||values.ValueKind!=JsonValueKind.Object)return null;
        var fields=values.EnumerateObject().ToArray();
        var metadata=RuntimeObjectContracts.Describe(registry,owner);
        var declared=metadata["fields"]!.AsArray();
        if(fields.Length==0||fields.Length>declared.Count||fields.DistinctBy(x=>x.Name).Count()!=fields.Length)return null;
        var slots=new List<FunctionCreation.RunSlot>();
        var literals=new List<string>();
        var aliases=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var (name,value) in fields.Select(x=>(x.Name,x.Value)).OrderBy(x=>x.Name,StringComparer.Ordinal))
        {
            var field=declared.SingleOrDefault(x=>x!["name"]!.ToString()==name);
            if(field==null||RuntimeObjectContracts.ResolveSupplyPort(registry,metadata,owner,schema,name,field["hash"]!.ToString()) is not {} port)return null;
            string kind=field["kind"]!.ToString(),type=field["type"]!.ToString();
            bool many=field["cardinality"]!.ToString()=="multiple";
            var sources=new List<string>();
            bool dynamicList=false;
            int? initialSources=null;
            if(kind=="reference")
            {
                // A positional path must never silently change its target. Existing
                // arrays stay fixed. Mutable lists carry a closed set of live sources.
                var initial=value;
                JsonElement extra=default;
                if(many&&value.ValueKind==JsonValueKind.Object)
                {
                    if(value.EnumerateObject().Count()!=2||!value.TryGetProperty("items",out initial)||
                        !value.TryGetProperty("sources",out extra)||extra.ValueKind!=JsonValueKind.Array||
                        extra.GetArrayLength()>ValueArrayContract.Limit)return null;
                    dynamicList=true;
                }
                if(many&&(initial.ValueKind!=JsonValueKind.Array||initial.GetArrayLength()>ValueArrayContract.Limit))return null;
                var items=new List<string>();
                var entries=many?initial.EnumerateArray().ToArray():new[]{initial};
                foreach(var input in dynamicList?entries.Concat(extra.EnumerateArray()):entries)
                {
                    if(input.ValueKind!=JsonValueKind.Object||input.EnumerateObject().Count()!=1||
                       !input.TryGetProperty("supplier",out var id)||id.ValueKind!=JsonValueKind.String||
                       !accepts(id.GetString()!,type))return null;
                    string supplier=id.GetString()!;
                    sources.Add(supplier);
                    if(items.Count==entries.Length)continue;
                    aliases.TryAdd(supplier,aliases.Count);
                    items.Add($"calls.Source{aliases[supplier]}.Invoke().Target");
                }
                if(dynamicList)
                {
                    initialSources=entries.Select(x=>x.GetProperty("supplier").GetString()).Distinct().Count();
                    sources=sources.Distinct(StringComparer.Ordinal).ToList();
                    if(sources.Count is 0 or >ValueArrayContract.Limit)return null;
                }
                literals.Add(many?"new object[]{"+string.Join(",",items)+"}":items.Single());
            }
            else if(kind=="general"&&!many&&Literal(type,value,out var literal))literals.Add(literal);
            else if(kind=="general"&&many&&ValueArrayContract.Supports(type+"[]")&&
                value.ValueKind==JsonValueKind.Array&&value.GetArrayLength()<=ValueArrayContract.Limit)
            {
                var entries=new List<string>();
                foreach(var item in value.EnumerateArray())
                {
                    if(!Literal(type,item,out var text))return null;
                    entries.Add(text);
                }
                literals.Add("new "+type+"[]{"+string.Join(",",entries)+"}");
                dynamicList=true;
            }
            else return null;
            slots.Add(new(name,port.Id,port.Hash,type,many,sources.ToArray(),dynamicList,initialSources));
        }
        string carrier=InformationReferences.Type(schema);
        string Q(string s)=>JsonSerializer.Serialize(s);
        var contract=RuntimeObjectContracts.DescribeReference(registry,schema);
        string code=$"var handle=calls.Create.Invoke({Q(metadata.ToJsonString())},new[]{{{string.Join(",",slots.Select(s=>Q(s.Id)))}}},new object[]{{{string.Join(",",literals)}}});\n"+
            $"return {carrier}.Bind(handle,{Q(contract.ToJsonString())});";
        return AuthoredSourceTarget.Valid(code)?new(new([],carrier),code,
            Reference:new(owner,schema,schema,slots[0].Field,"supply",Slots:slots.ToArray())):null;
    }
}

internal sealed partial class FunctionCreation
{
    public sealed record RunSlot(string Field,string Id,string Hash,string Type,bool Many,string[] Sources,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        bool Dynamic=false,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? InitialSources=null);

    static IEnumerable<string> Children(RunSlot[] slots)=>slots.SelectMany(s=>s.Sources).Distinct(StringComparer.Ordinal);
    string RunImports(RunSlot[] slots)=>"""value referenceLifetime = "run"; """+
        string.Concat(slots.SelectMany(s=>s.Sources.Take(s.InitialSources??s.Sources.Length)).Distinct(StringComparer.Ordinal).Select((id,i)=>$"import {id} as Source{i} {Reference(id)!.Signature.Format(false)}; "));

    Definition? RunSupplier(string owner,string schema,JsonElement values)
    {
        var definition=referenceTypes?.RunDefinition(owner,schema,values,(id,type)=>
            Reference(id)?.Reference is {Operation:"supply",Slots:not null} child&&child.Schema==type);
        if(definition?.Reference is not {} link)return null;
        // Repeated edges alias, but expanding the picker must remain bounded.
        int remaining=2048;
        bool WithinBudget(ReferenceLink item,int depth)=>depth<=32&&item.Slots!.All(slot=>
            --remaining>=0&&slot.Sources.All(id=>WithinBudget(Reference(id)!.Reference!,depth+1)));
        return WithinBudget(link,0)?definition:null;
    }

    internal bool VisibleSupply(ReferenceLink link,Func<RevisionTarget,bool> visible)
    {
        var seen=new HashSet<string>(StringComparer.Ordinal);
        bool Visit(ReferenceLink item)=>item.Slots==null?visible(new(item.Owner,item.Field)):
            item.Slots.All(slot=>visible(new(item.Owner,slot.Field)))&&
            Children(item.Slots).All(id=>!seen.Add(id)||VisibleReferenceFunction(id,visible)&&
                Reference(id)?.Reference is {Operation:"supply"} child&&Visit(child));
        return Visit(link);
    }

    internal IEnumerable<object> RunChoices(string schema,Func<RevisionTarget,bool> visible)
    {
        foreach(var (id,d) in references)
            if(d.Reference is {Operation:"supply",Slots:not null} link&&link.Schema==schema&&
               VisibleReferenceFunction(id,visible)&&VisibleSupply(link,visible))
                yield return new{id,link.Owner};
    }

    // Derive both the picker and the compiler expressions from confirmed
    // suppliers. Neither array offsets nor code are taken from the request.
    sealed record Projection(ReadPort Port,string Target,string RootField);
    IEnumerable<Projection> Projections(string id,ReferenceLink source,bool lists=false)
    {
        if(source.Slots==null)
        {
            if(!lists&&referenceTypes?.ReadablePort(id,source) is {} port)yield return new(port,"calls.Receiver.Invoke().Target",source.Field);
            yield break;
        }
        // Repeated edges need different routes, but the same leaf contract.
        var leaves=new Dictionary<(string,string),ReadPort?>();
        IEnumerable<Projection> Walk(string currentId,ReferenceLink current,string target,string path,string? rootField=null)
        {
            string Q(string s)=>JsonSerializer.Serialize(s);
            foreach(var slot in current.Slots!)
            {
                string label=path+"."+slot.Field;
                if(slot.Dynamic)
                {
                    if(lists)foreach(var offer in ListProjections(id,currentId,current,slot,label,target,rootField??slot.Field))yield return offer;
                    else if(slot.Sources.Length==0&&ValueArrayContract.Supports(slot.Type+"[]")&&
                        referenceTypes?.ReadablePort(id,current with{Field=slot.Field},slot) is {} array)
                        yield return new(array with{Route=label},target,rootField??slot.Field);
                    continue;
                }
                if(!slot.Many&&slot.Sources.Length==0)
                {
                    if(lists)continue;
                    var key=(current.Owner,slot.Id);
                    if(!leaves.TryGetValue(key,out var p))
                        leaves[key]=p=referenceTypes?.ReadablePort(id,current with{Field=slot.Field});
                    if(p!=null)yield return new(p with{Route=label},target,rootField??slot.Field);
                    continue;
                }
                string read=$"calls.Read.Invoke({target},{Q(current.Owner)},{Q(slot.Id)},{Q(slot.Hash)})";
                for(int i=0;i<slot.Sources.Length;i++)
                {
                    string child=slot.Sources[i];
                    string next=slot.Many?$"((object[]){read})[{i}]":read;
                    string part=slot.Many?$"{label}[{i+1}]":label;
                    foreach(var entry in Walk(child,Reference(child)!.Reference!,next,part+" → "+child,rootField??slot.Field))yield return entry;
                }
            }
        }
        foreach(var projection in Walk(id,source,"calls.Receiver.Invoke().Target",id))yield return projection;
    }
}
