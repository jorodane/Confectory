using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Headless.Core;

internal sealed partial class NativePresentation
{
    // Named Language declarations keep their pack's scalar string contract.
    // Locale-local presentation metadata uses the same receipt and source overlay as labels.
    const string StylePrefix="$text-style:";
    readonly List<Spec> capturedStyles=[];
    public static RevisionTarget StyleTarget(string id,string locale)=>new(id,StylePrefix+locale);
    public bool IsStyle(RevisionTarget target)=>target.FieldId.StartsWith(StylePrefix,StringComparison.Ordinal)&&Target(target);
    public JsonElement InitialStyle(RevisionTarget target)=>JsonSerializer.SerializeToElement(specs[target].Initial);
    static IEnumerable<Spec> StyleSlots(string id,string path,bool dynamicOwner)
    {
        foreach(string key in WidgetLayouts.Translations.Skip(1))
            yield return new(StyleTarget(id,key),path,"object","editorTextStyle"+key,"","번역 서식",true,Dynamic:dynamicOwner);
    }
    static bool Attributes(JsonElement style)
    {
        if(style.ValueKind!=JsonValueKind.Object)return false;
        HashSet<string> seen=new(StringComparer.Ordinal);
        foreach(var prop in style.EnumerateObject()){
            var v=prop.Value;
            string? s=v.ValueKind==JsonValueKind.String?v.GetString():null;
            bool Between(double min,double max)=>v.ValueKind==JsonValueKind.Number&&v.TryGetDouble(out double n)&&n>=min&&n<=max;
            if(!seen.Add(prop.Name)||!(prop.Name switch {
                "color" or "outlineColor" or "shadowColor"=>s!=null&&Regex.IsMatch(s,@"\A#(?:[a-fA-F0-9]{3,4}|[a-fA-F0-9]{6}|[a-fA-F0-9]{8})\z"),
                "bold" or "italic" or "underline" or "outline" or "shadow"=>v.ValueKind is JsonValueKind.True or JsonValueKind.False,
                "fontFamily"=>s is "system" or "sans-serif" or "serif" or "monospace" or "Arial" or "Georgia" or "Times New Roman" or "Courier New" or "Noto Sans KR" or "Malgun Gothic" or "Apple SD Gothic Neo",
                "fontScale"=>Between(.1,10),"fontSizeOffset"=>Between(-96,96),
                "outlineWidth"=>Between(.25,8),"outlineStyle"=>s is "outside" or "center",
                "shadowStyle"=>s is "drop" or "soft" or "glow",
                "shadowX" or "shadowY"=>Between(-24,24),"shadowSize"=>Between(0,24),"shadowSpread"=>Between(0,16),
                _=>false
            }))return false;
        }
        return seen.Count>0;
    }
    // Partial spans bind to the exact UTF-16 translation. A concurrent edit
    // must never silently move emphasis to different words or split a surrogate.
    static bool StyleValue(string raw,out string? text)
    {
        text=null;
        if(raw=="")return true;
        if(raw.Length>16384)return false;
        try{
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=5});
            var obj=doc.RootElement;
            int count=obj.EnumerateObject().Count();
            if(count==1&&obj.TryGetProperty("style",out var all))return Attributes(all);
            if(count!=2||!obj.TryGetProperty("text",out var literal)||literal.GetString() is not {Length:>0 and <=128} source||
                !obj.TryGetProperty("runs",out var runs)||runs.GetArrayLength() is <1 or >128)return false;
            bool Boundary(int n)=>n>=0&&n<=source.Length&&(n==source.Length||!char.IsLowSurrogate(source[n]));
            int last=0;
            foreach(var run in runs.EnumerateArray()){
                if(run.EnumerateObject().Count()!=3||!run.TryGetProperty("start",out var a)||!a.TryGetInt32(out int start)||
                    !run.TryGetProperty("end",out var b)||!b.TryGetInt32(out int end)||start<last||start>=end||
                    !Boundary(start)||!Boundary(end)||!run.TryGetProperty("style",out var style)||!Attributes(style))return false;
                last=end;
            }
            text=source;
            return true;
        }catch(Exception e)when(e is JsonException or InvalidOperationException){return false;}
    }

    public bool LanguageTarget(RevisionTarget t)=>language?.IOTrack(t)==true||CaptionTarget(t)||BoundSurface(t)||language?.LanguageKind(t.ObjectId) is {} kind&&
        (WidgetLayouts.LanguageFields(kind,true).Contains(t.FieldId)||LanguageMetadata(t));
    string? StyleBlocker(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get,bool styled)
    {
        if(styled&&changes.Any(c=>!LanguageTarget(c.Target)))return "번역 서식은 언어 정의와 함께만 저장할 수 있습니다.";
        var edits=changes.ToDictionary(c=>c.Target);
        RevisionValue? Candidate(RevisionTarget t)=>edits.TryGetValue(t,out var c)?new(c.BaseVersion+1,c.Value):get(t);
        foreach(var edit in changes){
            var target=edit.Target;
            if(IsNounLink(target)||CaptionTarget(target)||BoundSurface(target)||PartsKey(target)){
                if(DisplayBlocker(edit,t=>t==target?get(t):Candidate(t)) is {} reason)return reason;
                continue;
            }
            bool isStyle=IsStyle(target);
            var slot=isStyle?target:StyleTarget(target.ObjectId,target.FieldId);
            if(!IsStyle(slot))continue;
            if(isStyle&&DisplayBlocker(edit,t=>t==target?get(t):Candidate(t)) is {} error)return error;
            string raw=Candidate(slot)?.Value.GetString()??specs[slot].Initial;
            if(!StyleValue(raw,out var literal)||literal!=null&&
                Candidate(new(slot.ObjectId,slot.FieldId[StylePrefix.Length..]))?.Value.GetString()!=literal)
                return "부분 강조에 사용한 번역이 바뀌었습니다. 서식을 초기화하거나 다시 지정하세요.";
        }
        return PartsBlocker(changes,Candidate)??DisplayLinks(changes,Candidate);
    }
}
