using System.Text.Json;
using Confectory.Core;

// Project a field of a confirmed by-value argument at execution time. The
// client chooses a recipe, never a CLR member name or an implementation.
internal sealed partial class BlueprintInsertion
{
    public sealed record FieldRead(string Schema,string Shape,string Input,string InputType,
        string Path,string Type,string[] Owners)
    {
        public string Label=>Schema+" · "+Input+"."+Path+" → "+Type;
        public object Command=>new{kind="schema-field",schema=Schema,shape=Shape,input=Input,path=Path};
    }

    FieldRead[]? reads;
    internal FieldRead[] FieldChoices(Func<string,bool> permit)
    {
        if(nominal==null||PrivateStructure||observed.ScopedProviderProof)return [];
        reads??=Discover().Take(256).ToArray();
        return reads.Where(read=>read.Owners.All(permit)).ToArray();

        IEnumerable<FieldRead> Discover()
        {
            foreach(var input in CallerInputs().Where(input=>input.Mode==null&&input.Owner!=null)){
                var layout=nominal.ValueLayout(input.Type).ToDictionary(d=>d.ClrType,StringComparer.Ordinal);
                if(!layout.TryGetValue(input.Type,out var root))continue;
                foreach(var item in Walk(root,"",[root.Id],0))yield return item;

                IEnumerable<FieldRead> Walk(InformationStructs.Definition current,string prefix,string[] ancestors,int depth)
                {
                    foreach(var field in current.Fields){
                        if(!SupportsType(field.Type)||field.ClrMember!="@"+field.Name||
                            !System.Text.RegularExpressions.Regex.IsMatch(field.Name,@"\A[A-Za-z_][A-Za-z0-9_]*\z"))continue;
                        string path=prefix+field.Name;
                        var owners=ancestors.Append(field.Origin).Concat(TypeOwner(field.Type) is {} type?[type]:Array.Empty<string>())
                            .Distinct(StringComparer.Ordinal).ToArray();
                        yield return new(root.Id,root.ShapeHash,input.Name,input.Type,path,field.Type,owners);
                        if(depth<7&&layout.TryGetValue(field.Type,out var child)&&child.Kind=="schema")
                            foreach(var nested in Walk(child,path+".",owners,depth+1))yield return nested;
                    }
                }
            }
        }
    }

    internal static bool IsFieldRead(JsonElement value)=>value.ValueKind==JsonValueKind.Object&&
        value.TryGetProperty("kind",out var kind)&&kind.ValueKind==JsonValueKind.String&&kind.GetString()=="schema-field";

    internal KindValue? ReadField(JsonElement value,Func<string,bool>? permit=null)
    {
        if(!IsFieldRead(value)||!ExactKeys(value,"kind","schema","shape","input","path")||
            value.EnumerateObject().Any(item=>item.Value.ValueKind!=JsonValueKind.String))return null;
        var choice=FieldChoices(permit??(_=>true)).SingleOrDefault(f=>f.Input==value.GetProperty("input").GetString()&&
            f.Schema==value.GetProperty("schema").GetString()&&f.Path==value.GetProperty("path").GetString()&&
            f.Shape==value.GetProperty("shape").GetString());
        if(choice==null)return null;
        string body="return data.@"+choice.Path.Replace(".",".@")+";";
        return new(choice.Schema,choice.Path,choice.Type,body,choice);
    }
}
