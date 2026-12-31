using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class WidgetLayouts
{
    internal bool LiveLanguage {get;init;}
    internal bool SentenceSurface(string id)=>LiveLanguage&&ids.GetValueOrDefault(id) is Button or Text&&!Removed(id);
    internal bool LanguageSwitch(string id)=>SentenceSurface(id)&&ids[id]==Button;
    internal IEnumerable<string> SentenceScreens=>ids.Where(p=>p.Value==Screen).Select(p=>p.Key);
}

internal sealed partial class NativePresentation
{
    public const string Display="$sentence-display";
    const string DisplayKey="editorSentenceDisplay";
    readonly List<Spec> surfaces=[];
    readonly Dictionary<string,string> displayUses=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> bySentence=new(StringComparer.Ordinal);
    internal IEnumerable<string> DisplaysOf(string sentence)=>bySentence.TryGetValue(sentence,out var set)?
        set.Where(x=>language!.SentenceSurface(x)):[];
    internal bool BoundSurface(RevisionTarget t)=>t.FieldId==Display&&Target(t)&&language?.SentenceSurface(t.ObjectId)==true;
    void IndexDisplay(string id,string text)
    {
        portUse.Remove(id);
        if(displayUses.Remove(id,out var old))bySentence[old].Remove(id);
        if(text.Length==0)return;
        using var doc=JsonDocument.Parse(text);
        string sentence=doc.RootElement.GetProperty("sentence").GetString()!;
        if(DisplayCall(id,doc.RootElement) is {} call)portUse[id]=call.Function;
        displayUses[id]=sentence;
        if(!bySentence.TryGetValue(sentence,out var set))bySentence.Add(sentence,set=new(StringComparer.Ordinal));
        set.Add(id);
    }
    internal sealed record Source(string Id,string Type,string Label);
    // The receiver is always the consumer itself. Screen dimensions are
    // immutable linked identities, never arbitrary fields or property paths.
    internal IEnumerable<Source> DisplaySources(string owner)
    {
        yield return new("state","number","현재 상태");
        yield return new("input","number","Activate · 직전 호출 입력");
        yield return new("result","number","Activate · 직전 반환값");
        yield return new("empty","empty","빈 값");
        foreach(string field in new[]{"Id","Width","Height","Name","Text"})
            yield return new(owner+"/"+field,field is "Name" or "Text"?"text":"number","이 객체 · "+field);
        foreach(string id in language!.SentenceScreens)
            foreach(string field in new[]{"Width","Height"})
                yield return new(id+"/"+field,"number",id+" · "+field);
    }
    internal sealed record SlotSpec(string Id,string Name,string Type);
    internal SlotSpec[] SlotContract(string id,Func<RevisionTarget,string?> read)
    {
        var slots=new Dictionary<string,SlotSpec>(StringComparer.Ordinal);
        foreach(string field in WidgetLayouts.Translations.Skip(1)){
            var t=PartsTarget(id,field);
            if(!ReadParts(t,read(t)??"",out var record))throw new InvalidDataException("Invalid sentence");
            if(record!=null)foreach(var p in record.Items.Where(p=>p.SlotName!=null))
                slots[p.Id]=new(p.Id,p.SlotName!,p.Numeric?"number":"text");
        }
        return slots.Values.ToArray();
    }
    internal static string? DisplaySwitch(JsonElement item)=>item.TryGetProperty("onPressLocale",out var pressed)?pressed.GetString():null;
    bool ValidDisplay(RevisionTarget t,string raw,Func<RevisionTarget,RevisionValue?>? effective=null,IEnumerable<string>? staged=null)
    {
        if(!BoundSurface(t)||raw.Length>8192)return false;
        if(raw=="")return true;
        try{
            using var doc=JsonDocument.Parse(raw,new(){MaxDepth=6});
            var v=doc.RootElement;
            if(v.ValueKind!=JsonValueKind.Object||v.EnumerateObject().Count()!=2+(v.TryGetProperty("onPressLocale",out _)?1:0)+(v.TryGetProperty("call",out _)?1:0)||
                v.TryGetProperty("onPressLocale",out var change)&&(!language!.LanguageSwitch(t.ObjectId)||
                    !WidgetLayouts.Translations.Skip(1).Any(code=>code.ToLowerInvariant()==change.GetString()))||
                !v.TryGetProperty("sentence",out var s)||s.GetString() is not {} id||language!.LanguageKind(id)!="Sentence"||
                !v.TryGetProperty("sources",out var sources)||sources.ValueKind!=JsonValueKind.Object)return false;
            var call=DisplayCall(t.ObjectId,v);
            if(call!=null&&!sources.EnumerateObject().Any(x=>x.Value.GetString()?.StartsWith("out/",StringComparison.Ordinal)==true))return false;
            // Validation during replay can precede updating the reverse index.
            if(effective==null)return sources.EnumerateObject().All(x=>x.Value.ValueKind==JsonValueKind.String);
            string? Read(RevisionTarget key)=>effective(key)?.Value.GetString()??specs.GetValueOrDefault(key)?.Initial;
            var slots=SlotContract(id,Read).ToDictionary(x=>x.Id);
            var options=DisplaySources(t.ObjectId).ToDictionary(x=>x.Id);
            if(call!=null)foreach(var pin in call.Outputs){var source=OutputSource(pin);options.Add(source.Id,source);}
            foreach(var pair in sources.EnumerateObject())
                if(!slots.Remove(pair.Name,out var slot)||pair.Value.GetString() is not {} source||
                    !options.TryGetValue(source,out var option)||option.Type!="empty"&&option.Type!=slot.Type)return false;
            if(slots.Count!=0)return false;
            var program=CompileSentence(id,Read,staged);
            if(program.Length>131072)return false;
            using var projection=JsonDocument.Parse(program);
            foreach(var row in projection.RootElement.GetProperty("rows").EnumerateObject()){
                int length=0;
                foreach(var part in row.Value.EnumerateArray()){
                    string text;
                    if(part.ValueKind==JsonValueKind.String)text=part.GetString()!;
                    else{
                        var source=sources.GetProperty(part.GetProperty("id").GetString()!).GetString()!;
                        if(source=="empty")continue;
                        // Int32 including sign and grouping separators in the supported locales.
                        if(options[source].Type=="number"){length+=14;continue;}
                        if(source.StartsWith("out/",StringComparison.Ordinal))continue; // verified against the actual result at run time
                        text=Read(new(t.ObjectId,source[(source.LastIndexOf('/')+1)..]))??throw new InvalidDataException();
                    }
                    if(text.Any(char.IsControl)||text.Contains('\u2028')||text.Contains('\u2029'))return false;
                    length+=text.Length;
                }
                if(length>160)return false;
            }
            return true;
        }catch(Exception e) when(e is InvalidOperationException or JsonException or InvalidDataException){return false;}
    }
    string? DisplayLinks(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get)
    {
        var staged=changes.Where(c=>IsNounLink(c.Target)).Select(c=>c.Target.ObjectId).ToArray();
        var affected=changes.SelectMany(c=>c.Target.FieldId==ConceptLabels?ObjectUses(c.Target.ObjectId):
            IsNounLink(c.Target)?ObjectUses(LinkOf(c.Target.ObjectId)).Concat(ObjectUses(c.Value.GetString()!)):[]);
        var targets=changes.Where(c=>BoundSurface(c.Target)||c.Target.FieldId is "Text" or "Name"&&displayUses.ContainsKey(c.Target.ObjectId)).Select(c=>c.Target.ObjectId)
            .Concat(changes.SelectMany(c=>DisplaysOf(c.Target.ObjectId)))
            .Concat(changes.SelectMany(c=>WordUses(c.Target.ObjectId)).Concat(affected).SelectMany(word=>DisplaysOf(word.ObjectId))).Distinct();
        foreach(var owner in targets){
            var key=new RevisionTarget(owner,Display);
            if(!ValidDisplay(key,get(key)?.Value.GetString()??specs[key].Initial,get,staged))
                return "문장 슬롯과 화면의 값 연결이 다릅니다. 연결을 해제하거나 일치하는 슬롯을 지정하세요.";
        }
        return null;
    }

    // The standalone build carries a value-free recipe. No editor store,
    // mutable samples, code, file paths or reflection are needed at play time.
    internal string CompileSentence(string sentence,Func<RevisionTarget,string?> read,IEnumerable<string>? staged=null)
    {
        var rows=new Dictionary<string,List<object>>(StringComparer.Ordinal);
        foreach(string key in WidgetLayouts.Translations.Skip(1)){
            var t=PartsTarget(sentence,key);
            var text=read(new(sentence,key))??throw new InvalidDataException("Missing translation column");
            if(!ReadParts(t,read(t)??"",out var parts))throw new InvalidDataException();
            if(string.IsNullOrWhiteSpace(text)&&parts==null)continue;
            var list=new List<object>();int start=0;
            if(parts!=null){
                if(parts.Text!=text)throw new InvalidDataException("Stale sentence");
                foreach(var p in parts.Items){
                    list.Add(text[start..p.At]);start=p.At;
                    if(p.SlotName==null)list.Add(WordText(p,key,read,staged));
                    else list.Add(new{id=p.Id,number=p.Numeric});
                }
            }
            list.Add(text[start..]);rows[key.ToLowerInvariant()]=list;
        }
        return JsonSerializer.Serialize(new{version=1,sentence,preferred=read(new(sentence,"DefaultLocale")),rows});
    }
    string RenderDisplay(Spec spec,string text,Func<RevisionTarget,RevisionValue?> get)
    {
        if(text.Length==0)return "";
        if(!ValidDisplay(spec.Target,text,get))throw new InvalidDataException("Unbound sentence");
        using var doc=JsonDocument.Parse(text);
        var root=doc.RootElement;
        string id=root.GetProperty("sentence").GetString()!;
        return JsonSerializer.Serialize(new{sentence=id,call=RuntimeCall(spec.Target.ObjectId,root),sources=root.GetProperty("sources"),onPressLocale=DisplaySwitch(root),
            program=CompileSentence(id,t=>get(t)?.Value.GetString()??specs.GetValueOrDefault(t)?.Initial)});
    }
}
