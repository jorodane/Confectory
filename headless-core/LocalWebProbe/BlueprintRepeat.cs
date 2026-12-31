using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class NominalTypeCatalog
{
    // A created or migrating call needs its own migration receipts. Only
    // immutable captured signatures can be used by this insertion format.
    internal Element? CapturedCall(string id)=>declarations.GetValueOrDefault(id);
}

internal sealed partial class BlueprintInsertion
{
    // The body is an ordinary declared function. No C# or back edge comes
    // from a client. The native compiler owns item lifetime and empty paths.
    internal sealed record RepeatCall(string Feature,FunctionSignature Signature,string Current,string? Carry,bool Array)
    {
        public string Label(string input)=>Feature+" · "+input+"."+Current+" · 반복 호출 · "+
            (Array?"배열 ≤128 · 현재 항목":"횟수 0–255 · 순번 i")+" → "+Current+
            (Carry==null?" · 결과 없음":" · 시작값 "+Carry+" → 누적 "+Signature.Return)+" · 완료 후 다음 셀";
        public JsonObject Node(string name,FieldRead read)
        {
            var arguments=new JsonObject();
            foreach(var p in Signature.Args)
                arguments[p.Name]=p.Name==Current?new JsonObject{[Array?"item":"index"]=name}:
                    new JsonObject{["constant"]=JsonSerializer.SerializeToNode(FieldRead.Initial(p.Type))};
            var spec=new JsonObject();
            if(read.Input=="$count")spec["count"]=new JsonObject{["constant"]=1};
            else spec[Array?"items":"count"]=read.Ports().First().Binding;
            if(Array)spec["itemType"]=Signature.Args.Single(p=>p.Name==Current).Type;
            if(Carry!=null)spec["carry"]=Carry;
            return new JsonObject{
                ["id"]=name,["kind"]="call",["feature"]=Feature,["control"]="next",["intent"]=read.Label,
                ["signature"]=FeatureBlueprint.SignatureDocument(Signature),["arguments"]=arguments,["iteration"]=spec
            };
        }
    }

    IEnumerable<FieldRead> RepeatChoices(string input,string type)
    {
        bool array=type.EndsWith("[]",StringComparison.Ordinal);
        string element=array?InformationStructs.BaseType(type):type;
        var profile=expanded["profile"]?.ToString();
        if((array?!Primitive(element):type!="int")||nominal==null||observed.IsPropertyGraph||observed.ScopedContextContracts!=null||
            profile==BlueprintAsync.Profile||!(FeatureBlueprint.SupportsExternalRefs(profile)||
                profile is FeatureBlueprint.LocalsProfile or FeatureBlueprint.RefNodesProfile))yield break;
        int count=0;
        foreach(var choice in CallChoices(_=>true)){
            if(!Primitive(choice.Returns)||nominal.CapturedCall(choice.Id) is not {} feature||!EligibleCall(feature,nominal)||
                feature.Signature is not {} signature||signature.Args.Any(a=>a.Mode!=null||!Primitive(a.Type))||
                !signature.Matches(new Parser(observed.CallContracts![choice.Id],"<repeat>").ParseElement().Signature))continue;
            foreach(var current in signature.Args.Where(p=>p.Type==element)){
                var seeds=signature.Args.Where(p=>p.Type==signature.Return&&p.Name!=current.Name).Select(p=>(string?)p.Name).Append(null);
                foreach(var seed in seeds){
                    var plan=new RepeatCall(choice.Id,signature,current.Name,seed,array);
                    yield return new FieldRead(choice.Id,FeatureBlueprint.ContractHash(feature),input,type,
                        current.Name+(seed==null?"":"/"+seed),seed==null?"void":signature.Return,[choice.Id],"repeat"){Repeat=plan};
                    if(++count==128)yield break;
                }
            }
        }
    }

    void InstallIteration(Slot slot,JsonObject spec)
    {
        string key=spec.ContainsKey("items")?"items":"count";
        string type=key=="items"?spec["itemType"]!.ToString()+"[]":"int";
        var target=new RevisionTarget(slot.Target.ObjectId,"arg:"+slot.Key+":$"+key);
        bindings.Add(target,new(target,slot,"$"+key,type,JsonSerializer.SerializeToElement(spec[key]),"iteration"));
    }
}
