using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

internal sealed partial class FunctionCreation
{
    // The list lives on an ordinary ObjectModel instance. Indices are call
    // arguments, never field IDs, revision targets or object identities.
    public sealed record ListBinding(string Action,string Holder,string ItemType,ReadPort? Member=null)
    {
        internal bool Writes=>Action is "append" or "replace" or "remove";
        internal bool SelectsSource=>ItemType=="object"&&Action is "append" or "replace";
        internal FunctionSignature Signature()=>Action switch{
            "count"=>new([],"int"),
            "get"=>new([new("int","index"),new(ItemType,"fallback"),new("bool","valid","out")],ItemType),
            "remove"=>new([new("int","index")],"int"),
            _=>new([..Action=="replace"?new[]{new Parameter("int","index")}:Array.Empty<Parameter>(),
                ItemType=="object"?new("int","source"):new(ItemType,"value")],"int")
        };
    }

    IEnumerable<Projection> ListProjections(string root,string holder,ReferenceLink link,RunSlot slot,
        string label,string target,string rootField)
    {
        if(referenceTypes?.ReadablePort(root,link with{Field=slot.Field},slot) is not {} port)yield break;
        string item=slot.Sources.Length==0?slot.Type:"object";
        Projection Offer(string action,ReadPort? member=null)=>new(port with{
            Route=label,List=new(action,holder,member?.Type??item,member)},target,rootField);
        yield return Offer("count");
        if(referenceTypes.HasPropertySetter)
        {
            yield return Offer("append");
            yield return Offer("replace");
            yield return Offer("remove");
        }
        if(item!="object"){yield return Offer("get");yield break;}
        // Every possible target must have the same nominal owner and an
        // explicitly initialized scalar with the very same origin and hash.
        var sources=slot.Sources.Select(s=>Reference(s)!.Reference!).ToArray();
        var first=sources[0];
        foreach(var field in first.Slots!.Where(s=>!s.Many&&s.Sources.Length==0))
            if(sources.All(s=>s.Owner==first.Owner&&s.Slots!.Any(x=>x.Id==field.Id&&x.Hash==field.Hash))&&
                referenceTypes.ReadablePort(root,first with{Field=field.Field}) is {} member)
            {
                yield return Offer("get",member);
                if(referenceTypes.HasPropertySetter)yield return Offer("replace",member);
            }
    }
    string[] Pool(ReadPort p)=>Reference(p.List!.Holder)!.Reference!.Slots!.Single(s=>s.Id==p.FieldId).Sources;

    // A writable container never grants write access to a referenced object.
    // Picker and approval use the same nominal bounds, including the leaf.
    internal static bool ListWritable(ReadPort p,Func<RevisionTarget,bool> writable)=>
        p.List is not {Writes:true} list||writable(new(p.Owner,p.Field))&&
            (list.Member is not {} member||writable(new(member.Owner,member.Field)));

    internal IEnumerable<object> ListOffers(string owner,Func<RevisionTarget,bool> visible,Func<RevisionTarget,bool> writable)
    {
        foreach(var (id,d) in references)
        {
            if(d.Reference is not {Operation:"supply",Slots:not null} link||link.Owner!=owner||
                !VisibleReferenceFunction(id,visible)||!VisibleSupply(link,visible))continue;
            foreach(var (p,_,_) in Projections(id,link,true))
            {
                var list=p.List!;
                if(!ListWritable(p,writable))continue;
                yield return new{reference=new{operation="list",owner,schema=link.Schema,supplier=id,p.Field,p.FieldHash,p.Version,p.Route,
                    action=list.Action,member=list.Member?.FieldId??""},signature=list.Signature().Format(),
                    member=list.Member?.Field,sources=list.SelectsSource?Pool(p):Array.Empty<string>()};
            }
        }
    }

    string ListImports(ReadPort p)
    {
        if(p.List is not {Writes:true} list)return "";
        string setter=$"import {FeatureBlueprint.PropertySetter} as CommitValue (object, string, string, string, object) -> void; ";
        return !list.SelectsSource?setter:setter+string.Concat(Pool(p).Select((id,i)=>
            $"import {id} as Source{i} {Reference(id)!.Signature.Format(false)}; "));
    }

    Definition? ProjectList(JsonElement request)
    {
        if(!Shape(request,"operation","owner","schema","supplier","field","fieldHash","version","route","action","member")||
            StringAt(request,"supplier") is not {} id||Reference(id)?.Reference is not {Operation:"supply",Slots:not null} link||
            StringAt(request,"owner")!=link.Owner||StringAt(request,"schema")!=link.Schema)return null;
        var selected=Projections(id,link,true).SingleOrDefault(x=>x.Port.Route==StringAt(request,"route")&&
            x.Port.List!.Action==StringAt(request,"action")&&(x.Port.List.Member?.FieldId??"")==StringAt(request,"member"));
        if(selected is not {Port:var p}||StringAt(request,"field")!=p.Field||
           StringAt(request,"fieldHash")!=p.FieldHash||StringAt(request,"version")!=p.Version)return null;
        var list=p.List!;
        string Q(string s)=>JsonSerializer.Serialize(s);
        string Contract(ReadPort field)=>$"{Q(field.Owner)},{Q(field.FieldId)},{Q(field.FieldHash)}";
        string args="target,"+Contract(p);
        string body=$"var target={selected.Target};\nvar items=({p.Type})calls.Read.Invoke({args});\n";
        if(list.Action=="count")body+="return items.Length;";
        else if(list.Action=="get")
        {
            body+="valid=index>=0&&index<items.Length;\nif(!valid)return fallback;\n";
            body+=list.Member is {} field?
                $"return ({field.Type})calls.Read.Invoke(items[index],{Contract(field)});":"return items[index];";
        }
        else if(list.Member is {} member)
        {
            // Only the current element of a closed supplier pool. No new
            // source, no rebinding the slot, no stale positional alias.
            body+="if(index<0||index>=items.Length)return -1;\n";
            if(member.Type=="string")body+=$"if(value==null||value.Length>{ValueArrayContract.StringLimit})return -1;\n";
            body+=$"calls.CommitValue.Invoke(items[index],{Contract(member)},value);\nreturn items.Length;";
        }
        else
        {
            // Validate before invoking any supplier. Build a fresh array so
            // an unsuccessful Set cannot partially mutate the original.
            body+=list.Action=="append"?$"if(items.Length>={ValueArrayContract.Limit})return -1;\n":
                "if(index<0||index>=items.Length)return -1;\n";
            if(list.Action=="remove")
                body+=$"var next=new {list.ItemType}[items.Length-1];\n"+
                    "System.Array.Copy(items,next,index);\nSystem.Array.Copy(items,index+1,next,index,items.Length-index-1);\n";
            else
            {
                if(list.ItemType=="object")
                {
                    var sources=Pool(p);
                    body+="object value;\nswitch(source){\n"+string.Concat(sources.Select((_,i)=>
                        $"case {i}:value=calls.Source{i}.Invoke().Target;break;\n"))+"default:return -1;\n}\n";
                }
                if(list.ItemType=="string")body+=$"if(value==null||value.Length>{ValueArrayContract.StringLimit})return -1;\n";
                body+=list.Action=="append"?$"var next=new {list.ItemType}[items.Length+1];\nSystem.Array.Copy(items,next,items.Length);\nnext[items.Length]=value;\n":
                    $"var next=({p.Type})items.Clone();\nnext[index]=value;\n";
            }
            body+=$"calls.CommitValue.Invoke({args},next);\nreturn next.Length;";
        }
        return AuthoredSourceTarget.Valid(body)?new(list.Signature(),body,Reference:link with{
            Operation="list",Slots=null,Field=selected.RootField,Port=p}):null;
    }
}
