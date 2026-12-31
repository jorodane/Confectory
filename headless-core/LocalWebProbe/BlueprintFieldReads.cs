using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

// Choices carry only declaration identities and port keys. Generate code from
// trusted metadata after resolving the same choice on submit and journal replay.
internal sealed partial class BlueprintInsertion
{
    public sealed record FieldRead(string Schema,string Shape,string Input,string InputType,
        string Path,string Type,string[] Owners,string Op="field",string? ObjectId=null,string? Member=null,string? Replace=null)
    {
        [System.Text.Json.Serialization.JsonIgnore]
        internal NominalTypeCatalog.LiveLink? Link {get;init;}
        [System.Text.Json.Serialization.JsonIgnore]
        internal RepeatCall? Repeat {get;init;}
        public string Label=>Repeat?.Label(Input)??Schema+" · "+Input+"."+Path+(Op switch{
            "item"=>" · 배열 원소 [index]", "length"=>" · 배열 길이", "valid"=>" · 배열 범위 확인",
            "copy"=>" · 배열 복사 후 원소 교체", "update"=>" · 필드 변경 복사본",
            "write"=>" · 실행 중에만 변경 "+ObjectId+" · enabled 기본 false",
            "follow"=>" · 참조 따라가기 "+ObjectId,
            "live"=>" · 실제 객체 "+ObjectId,"matches"=>" · 대상 확인 "+ObjectId,_=>""
        })+(Indexed?" · index 기본 0":"")+(Replace==null?"":" · replacement 기본 "+JsonSerializer.Serialize(Initial(Replace)))+" → "+Type;
        public object Command=>Op=="field"&&!Output?new{kind="schema-field",schema=Schema,shape=Shape,input=Input,path=Path}:
            new{kind="schema-field",schema=Schema,shape=Shape,input=Input,path=Path,operation=Op,owner=ObjectId??""};
        bool Output=>Input.StartsWith("node:",StringComparison.Ordinal);
        bool Indexed=>Op is "item" or "valid" or "copy";
        internal static object Initial(string type)=>type switch{"int"=>0,"bool"=>false,"string"=>"",_=>throw new InvalidDataException()};
        internal IEnumerable<(Parameter Parameter,JsonObject Binding)> Ports()
        {
            string[] parts=Input.Split(':');
            var data=Output?new JsonObject{["node"]=parts[1]}:new JsonObject{["input"]=Input};
            if(Output&&parts.Length==3)data["output"]=parts[2];
            yield return (new(InputType,"data"),data);
            if(Op=="write")yield return (new("bool","enabled"),new(){["constant"]=false});
            if(Indexed)yield return (new("int","index"),new(){["constant"]=0});
            if(Replace!=null)yield return (new(Replace,"replacement"),new(){["constant"]=JsonSerializer.SerializeToNode(Initial(Replace))});
        }
        internal string Body()
        {
            string access="data.@"+Path.Replace(".",".@");
            string bound="data.IsBound && data.Owner == "+JsonSerializer.Serialize(ObjectId);
            const string check="if(data is null || (uint)index >= (uint)data.Length) throw new System.IndexOutOfRangeException(\"Array index outside the connected array\"); ";
            string guard="if (!("+bound+")) throw new System.InvalidOperationException(\"Unbound or different selected object\"); ";
            string parameters="data.Target, data.Owner, "+JsonSerializer.Serialize(Member)+", "+JsonSerializer.Serialize(Shape);
            if(Link is {} link){
                string read=FeatureBlueprint.ImportAlias(FeatureBlueprint.PropertyReader)+".Invoke("+parameters+")";
                string contract=JsonSerializer.Serialize(link.Contract);
                string verify="if (next.Owner != "+JsonSerializer.Serialize(link.Destination)+") throw new System.InvalidOperationException(\"Reference destination differs from selected owner\"); ";
                if(!Type.EndsWith("[]",StringComparison.Ordinal))
                    return guard+"var next = "+Type+".Bind("+read+", "+contract+"); "+verify+"return next;";
                string element=InformationStructs.BaseType(Type);
                return guard+"var raw = (object[])"+read+"; if (raw.Length > 128) throw new System.ArgumentException(\"Reference array limit 128\"); "+
                    "var result = new "+element+"[raw.Length]; for (int i=0; i<raw.Length; i++) { var next = "+element+".Bind(raw[i], "+contract+"); "+
                    verify+"result[i] = next; } return result;";
            }
            return Op switch{
                "repeat"=>"",
                "write"=>guard+"if (enabled) "+FeatureBlueprint.ImportAlias(FeatureBlueprint.PropertySetter)+".Invoke("+parameters+", replacement); return data;",
                "field"=>"return "+access+";",
                "update"=>access+" = replacement; return data;",
                "length"=>"return data.Length;",
                "valid"=>"return data is not null && (uint)index < (uint)data.Length;",
                "item"=>check+"return data[index];",
                "copy"=>check+"var copy = ("+InputType+")data.Clone(); copy[index] = replacement; return copy;",
                "matches"=>"return "+bound+";",
                "live"=>guard+"return ("+Type+")"+FeatureBlueprint.ImportAlias(FeatureBlueprint.PropertyReader)+".Invoke("+parameters+");",
                _=>throw new InvalidDataException()
            };
        }
    }

    FieldRead[]? reads;
    internal FieldRead[] FieldChoices(Func<string,bool> permit)
    {
        if(PrivateStructure||observed.ScopedProviderProof)return [];
        // Preserve the original admitted read order and budget on replay.
        reads??=CallerInputs().SelectMany(i=>Discover(i.Name,i.Type)).Where(r=>r.Op=="field").Take(256)
            .Concat(CallerInputs().SelectMany(i=>Discover(i.Name,i.Type)).Where(r=>r.Op is not ("field" or "follow" or "write")).Take(256))
            .Concat(CallerInputs().SelectMany(i=>Discover(i.Name,i.Type)).Where(r=>r.Op is "follow" or "write").Take(256))
            .Concat(RepeatChoices("$count","int"))
            .Concat(CallerInputs().SelectMany(i=>RepeatChoices(i.Name,i.Type)).Take(256)).ToArray();
        return reads.Where(read=>read.Owners.All(permit)).ToArray();
    }

    IEnumerable<FieldRead> Discover(string input,string type)
    {
        string? owner=TypeOwner(type);
        if(type.EndsWith("[]",StringComparison.Ordinal)){
            string element=InformationStructs.BaseType(type);
            if(!SupportsType(element))yield break;
            var basis=new FieldRead(owner??type,type,input,type,"Item",element,owner==null?[]:[owner],"item");
            yield return basis;
            yield return basis with{Op="valid",Path="HasIndex",Type="bool"};
            yield return basis with{Op="length",Path="Length",Type="int"};
            if(Primitive(element))yield return basis with{Op="copy",Path="WithItem",Type=type,Replace=element};
            yield break;
        }
        if(nominal==null||owner==null)yield break;
        if(InformationReferences.IsType(type)){
            if(observed.LiveReader==null||observed.VariantProof||observed.IsPropertyGraph||observed.ScopedContextContracts!=null)yield break;
            var fields=nominal.LiveFields(owner);
            foreach(var group in fields.Where(f=>f.Link==null).GroupBy(field=>field.ObjectId)){
                var first=group.First();
                yield return new(owner,type,input,type,"IsOwner","bool",first.Dependencies,"matches",first.ObjectId);
                foreach(var field in group.Where(f=>SupportsType(f.Type)))
                    yield return new(owner,field.Hash,input,type,field.Name,field.Type,field.Dependencies,"live",field.ObjectId,field.Id);
            }
            foreach(var field in fields){
                if(field.Link is {} link&&SupportsType(field.Type))
                    yield return new FieldRead(owner,field.Hash,input,type,field.Name+" → "+link.Destination,field.Type,
                        field.Dependencies,"follow",field.ObjectId,field.Id){Link=link};
                if(observed.LiveSetter!=null&&Primitive(field.Type))
                    yield return new(owner,field.Hash,input,type,field.Name,type,field.Dependencies,"write",field.ObjectId,field.Id,field.Type);
            }
            yield break;
        }
        var layout=nominal.ValueLayout(type).ToDictionary(d=>d.ClrType,StringComparer.Ordinal);
        if(!layout.TryGetValue(type,out var root))yield break;
        foreach(var item in Walk(root,"",[root.Id],0).Take(256)){
            yield return item;
            if(Primitive(item.Type))yield return item with{Op="update",Replace=item.Type,Type=type};
        }

        IEnumerable<FieldRead> Walk(InformationStructs.Definition current,string prefix,string[] ancestors,int depth)
        {
            foreach(var field in current.Fields){
                if(!SupportsType(field.Type)||field.ClrMember!="@"+field.Name||
                    !System.Text.RegularExpressions.Regex.IsMatch(field.Name,@"\A[A-Za-z_][A-Za-z0-9_]*\z"))continue;
                string path=prefix+field.Name;
                var owners=ancestors.Append(field.Origin).Concat(TypeOwner(field.Type) is {} typeId?[typeId]:Array.Empty<string>())
                    .Distinct(StringComparer.Ordinal).ToArray();
                yield return new(root.Id,root.ShapeHash,input,type,path,field.Type,owners);
                if(depth<7&&layout.TryGetValue(field.Type,out var child)&&child.Kind=="schema")
                    foreach(var nested in Walk(child,path+".",owners,depth+1))yield return nested;
            }
        }
    }

    // A later edge can see many producers with the same type. Resolve the
    // immutable layout once. Endpoint visibility is still checked per request.
    readonly Dictionary<string,FieldRead[]> outputLayouts=new(StringComparer.Ordinal);
    internal IEnumerable<FieldRead> OutputChoices(Slot slot,SlotOutput output,Func<string,bool> permit)
    {
        if(PrivateStructure||observed.ScopedProviderProof||Primitive(output.Type))return [];
        string? source=OutputSource(slot,output.Name);
        if(source!=null&&!permit(source))return [];
        if(!outputLayouts.TryGetValue(output.Type,out var candidates))
            outputLayouts.Add(output.Type,candidates=Discover("",output.Type).Take(512).Concat(RepeatChoices("",output.Type)).ToArray());
        return candidates.Where(read=>read.Owners.All(permit)).Select(read=>read with{Input="node:"+output.Name});
    }

    internal string? OutputSource(Slot slot,string key)
    {
        var producer=SlotProducer(slot,key)?.Inserted;
        return producer?.Call?["feature"]?.ToString()??producer?.KindConstant?.Read?.ObjectId;
    }

    internal IEnumerable<FieldRead> ChoicesAt(Slot slot,Func<string,bool> permit,RevisionJournal? journal=null)
    {
        foreach(var item in FieldChoices(permit))if(slot.Parent==""||item.Input=="$count")yield return item;
        foreach(var output in journal==null?PotentialOutputs(slot):SlotOutputs(slot,journal))
            foreach(var item in OutputChoices(slot,output,permit))yield return item;
    }

    internal static bool IsFieldRead(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&
        value.TryGetProperty("kind",out var kind)&&kind.ValueKind==JsonValueKind.String&&kind.GetString()=="schema-field";

    internal KindValue? ReadField(Slot slot,JsonElement value,Func<string,bool>? permit=null,RevisionJournal? journal=null)
    {
        if(!IsFieldRead(value)||!ExactKeys(value,"kind","schema","shape","input","path")&&
            !ExactKeys(value,"kind","schema","shape","input","path","operation","owner")||
            value.EnumerateObject().Any(item=>item.Value.ValueKind!=JsonValueKind.String))return null;
        var choice=ChoicesAt(slot,permit??(_=>true),journal).FirstOrDefault(f=>f.Input==value.GetProperty("input").GetString()&&
            f.Path==value.GetProperty("path").GetString()&&JsonElement.DeepEquals(JsonSerializer.SerializeToElement(f.Command),value));
        if(choice==null)return null;
        return new(choice.Schema,choice.Path,choice.Type,choice.Body(),choice);
    }
}
