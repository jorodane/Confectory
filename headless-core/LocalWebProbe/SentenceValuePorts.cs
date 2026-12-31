using Confectory.Core;
using Confectory.Headless.Core;
using System.Text.Json;

internal sealed partial class WidgetLayouts
{
    internal sealed record Pin(string Name,string Type);
    internal sealed record ValueCall(string Alias,string Function,string Provider,string Version,string Signature,string Proof,Pin[] Inputs,Pin[] Outputs);
    internal Dictionary<string,ValueCall> ValueCalls {get;}=new(StringComparer.Ordinal);
    internal void IndexValueCalls(Registry registry)
    {
        if(!LiveLanguage||registry.Project.Entry is not {} entry)return;
        var app=registry.Get(registry.Get(entry).Provides[entry].Id);
        if(app.Parent!=null||app.Bodies.Count!=1||app.Bodies.GetValueOrDefault("common")?.SourceKind!="csharp")return;
        CueValues=app.Values.TryGetValue("liveCaptionContext",out var profile)&&profile.Origin==app.Id&&
            profile.Value.ValueKind==JsonValueKind.String&&profile.Value.GetString()=="button-v1"&&
            app.Imports.Values.Any(i=>i.Id=="Confectory.RunAudio::CaptionLines"&&i.Scope==null)&&
            app.Imports.Values.Any(i=>i.Id=="Confectory.RunAudio::RetimeLines"&&i.Scope==null);
        foreach(var (alias,import) in Generation.ValuePorts(app)){
            string ns=PackPaths.Namespace(import.Id);
            var pack=ns==registry.Project.Namespace?registry.Project:registry.Packs.GetValueOrDefault(ns);
            if(pack==null||ns!=registry.Project.Namespace&&registry.Project.Dependencies.GetValueOrDefault(ns)?.Version!=pack.Version)continue;
            var fn=registry.Get(import.Id);
            if(!BlueprintInsertion.EligibleCall(fn)||fn.Signature is not {} sig||!sig.Matches(import.Signature)||
                !fn.Provides.TryGetValue(fn.Id,out var self)||PackPaths.Namespace(self.Id)!=ns||fn.Id==entry)continue;
            var impl=registry.Get(self.Id);
            if(impl.Parent!=null||impl.Function!=fn.Id||!sig.Matches(impl.Signature)||impl.Bodies.Count!=1||
                impl.Bodies.GetValueOrDefault("common")?.SourceKind is not ("csharp" or "blueprint"))continue;
            var pins=sig.Args.Where(p=>!p.IsOut).Select(p=>new Pin(p.Name,p.Type)).ToArray();
            Pin[] results=[new("$return",sig.Return),..sig.Args.Where(p=>p.IsOut).Select(p=>new Pin(p.Name,p.Type))];
            string proof=JsonData.Digest(new{app=app.Id,alias,feature=fn.Id,provider=self.Id,pack.Version,signature=sig.Format(),target="common"});
            ValueCalls.Add(alias,new(alias,fn.Id,self.Id,pack.Version,sig.Format(),proof,pins,results));
        }
    }
}

internal sealed partial class NativePresentation
{
    readonly Dictionary<string,string> portUse=new(StringComparer.Ordinal);
    internal IEnumerable<string> ValueConsumers(string feature){
        var providers=language?.ValueCalls.Values.Where(c=>c.Provider==feature).Select(c=>c.Function).ToHashSet();
        return portUse.Where(p=>(p.Value==feature||providers?.Contains(p.Value)==true)&&language!.LanguageSwitch(p.Key)).Select(p=>p.Key);
    }
    internal static readonly Source[] CallContext=[new("program","text","선택한 문장의 현재 선언"),new("locale","text","전환 후 화면 언어")];
    internal static Source OutputSource(WidgetLayouts.Pin pin)=>new("out/"+pin.Name,pin.Type=="int"?"number":"text","호출 결과 · "+pin.Name);
    internal WidgetLayouts.ValueCall? DisplayCall(string owner,JsonElement root)
    {
        if(!root.TryGetProperty("call",out var plan))return null;
        static bool Keys(JsonElement obj,params string[] fields)=>obj.ValueKind==JsonValueKind.Object&&
            obj.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(fields.Order(StringComparer.Ordinal));
        if(language?.LanguageSwitch(owner)!=true||!Keys(plan,"alias","function","proof","inputs")||
            plan.GetProperty("alias").GetString() is not {} key||!language.ValueCalls.TryGetValue(key,out var call)||
            plan.GetProperty("function").GetString()!=call.Function||plan.GetProperty("proof").GetString()!=call.Proof||
            !Keys(plan.GetProperty("inputs"),call.Inputs.Select(p=>p.Name).ToArray()))throw new InvalidDataException("Unapproved display invocation");
        var available=DisplaySources(owner).Concat(CallContext).ToDictionary(s=>s.Id);
        foreach(var pin in call.Inputs){
            var binding=plan.GetProperty("inputs").GetProperty(pin.Name);
            if(Keys(binding,"source")&&binding.GetProperty("source").GetString() is {} id&&
                available.TryGetValue(id,out var option)&&option.Type==(pin.Type=="int"?"number":"text"))continue;
            if(Keys(binding,"constant")){
                var value=binding.GetProperty("constant");
                if(pin.Type=="int"&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out _)||
                    pin.Type=="string"&&value.ValueKind==JsonValueKind.String&&value.GetString() is {Length:<=4096} text&&!text.Any(char.IsControl))continue;
            }
            throw new InvalidDataException("Invalid display input");
        }
        return call;
    }
    object? RuntimeCall(string owner,JsonElement root)
    {
        if(DisplayCall(owner,root) is not {} call)return null;
        var inputs=root.GetProperty("call").GetProperty("inputs");
        return new{alias=call.Alias,function=call.Function,call.Proof,inputs=call.Inputs.Select(p=>inputs.GetProperty(p.Name)).ToArray(),
            outputs=call.Outputs.Select(p=>"out/"+p.Name).ToArray()};
    }
}
