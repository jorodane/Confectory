using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class WidgetLayouts
{
    internal bool CueValues {get;private set;}
}

internal sealed partial class NativePresentation
{
    internal const string CueField="$caption-values";
    readonly List<Spec> captionOwners=[];
    internal bool CaptionTarget(RevisionTarget t)=>t.FieldId==CueField&&Target(t);

    internal sealed record Cue(string Track,string Key,string Sentence,SlotSpec[] Slots,bool CanSupplySpeaker,string Text);
    internal sealed record CueContext(string Button,string Name,string SpeakerWord,string TypeId,string Proof,Cue[] Cues,Source[] Sources);
    internal CueContext CueOptions(string owner,Func<RevisionTarget,RevisionValue?> get)
    {
        string? Read(RevisionTarget t)=>get(t)?.Value.GetString()??specs.GetValueOrDefault(t)?.Initial;
        if(get(new(owner,"Button"))?.Value is not {ValueKind:JsonValueKind.Object} obj||
            obj.GetProperty("$ref").GetString() is not {} button)throw new InvalidDataException("Missing caption receiver");
        if(language?.LanguageSwitch(button)!=true)throw new InvalidDataException("Invalid caption receiver");
        var choices=new List<Cue>();
        foreach(var track in new[]{"StandardCaptions","ClosedCaptions"}){
            if(Read(new(owner,track)) is not {Length:>0} text)continue;
            using var doc=JsonDocument.Parse(text);
            var body=doc.RootElement;
            void AddCue(string id,JsonElement cue){
                string sentence=cue.GetProperty("source").GetString()=="sentence"?cue.GetProperty("sentenceId").GetString()!:"";
                choices.Add(new(track,id,sentence,sentence==""?[]:SlotContract(sentence,Read),
                    cue.GetProperty("speaker").GetProperty("mode").GetString()=="none",cue.GetProperty("text").GetString()!));
            }
            switch(body.GetProperty("mode").GetString()){
                case "single":AddCue("single",body.GetProperty("single"));break;
                case "segments":foreach(var row in body.GetProperty("cues").EnumerateArray())AddCue(row.GetProperty("id").GetString()!,row);break;
            }
        }
        var options=DisplaySources(button).Where(s=>!s.Id.Contains('/')||s.Id.StartsWith(button+"/",StringComparison.Ordinal)).ToList();
        string proof="";
        if(Read(new(button,Display)) is {Length:>0} raw){
            using var doc=JsonDocument.Parse(raw);
            if(DisplayCall(button,doc.RootElement) is {} call){
                proof=call.Proof;
                options.AddRange(call.Outputs.Select(OutputSource));
            }
        }
        // The name is the first linked noun, falling back to the receiver's own Name.
        string word="";
        var label=new RevisionTarget(button,ConceptLabels);
        if(specs.ContainsKey(label)&&Read(label) is {Length:>0} rawLabels&&TryReferences(rawLabels,out _)){
            using var names=JsonDocument.Parse(rawLabels);
            foreach(var link in names.RootElement.GetProperty("displayNameRefs").EnumerateArray())
                if(link.GetProperty("kind").GetString()=="Noun"){word=link.GetProperty("id").GetString()!;break;}
        }
        return new(button,Read(new(button,"Name"))??button,word,WidgetLayouts.Button,proof,choices.ToArray(),options.ToArray());
    }
    static bool Exact(JsonElement obj,params string[] names)=>obj.ValueKind==JsonValueKind.Object&&
        obj.EnumerateObject().Count()==names.Length&&names.All(n=>obj.TryGetProperty(n,out _));
    internal static bool CueShape(string raw){
        if(raw.Length==0)return true;
        if(raw.Length>8192)return false;
        try{
            using var doc=JsonDocument.Parse(raw,new(){MaxDepth=5});
            var v=doc.RootElement;
            return Exact(v,"button","typeId","proof","rows")&&v.GetProperty("rows") is {ValueKind:JsonValueKind.Array} rows&&
                rows.GetArrayLength() is >=1 and <=8&&rows.EnumerateArray().All(r=>
                    Exact(r,"track","key","sentence","speaker","locale","sources")&&r.GetProperty("sources").ValueKind==JsonValueKind.Object&&
                    r.EnumerateObject().All(p=>p.Name=="sources"||p.Value.ValueKind==JsonValueKind.String));
        }catch(JsonException){return false;}
    }
    string ResolveCuePlan(string id,string raw,Func<RevisionTarget,RevisionValue?> get,bool build)
    {
        if(raw=="")return "";
        if(!CueShape(raw))throw new InvalidDataException();
        using var doc=JsonDocument.Parse(raw);
        var plan=doc.RootElement;
        var current=CueOptions(id,get);
        if(plan.GetProperty("button").GetString()!=current.Button||plan.GetProperty("typeId").GetString()!=current.TypeId)
            throw new InvalidDataException("Wrong speaker type or target");
        bool usesOutput=false;
        var seen=new HashSet<(string,string)>();
        var runtime=new List<object>();
        var variables=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var r in plan.GetProperty("rows").EnumerateArray()){
            string S(string k)=>r.GetProperty(k).GetString()!;
            string track=S("track"),key=S("key"),speaker=S("speaker"),locale=S("locale");
            var cue=current.Cues.Single(c=>c.Track==track&&c.Key==key);
            if(!seen.Add((track,key))||cue.Sentence!=S("sentence")||
                speaker!=""&&(!cue.CanSupplySpeaker||speaker.Length>60||speaker.Trim()!=speaker||speaker.Any(char.IsControl))||
                locale!="display"&&!WidgetLayouts.Translations.Skip(1).Any(l=>l.ToLowerInvariant()==locale))throw new InvalidDataException();
            var slots=cue.Slots.ToDictionary(s=>s.Id);
            var sources=r.GetProperty("sources");
            foreach(var arg in sources.EnumerateObject()){
                var choice=current.Sources.Single(s=>s.Id==arg.Value.GetString());
                if(!slots.Remove(arg.Name,out var slot)||choice.Type!="empty"&&slot.Type!=choice.Type)throw new InvalidDataException();
                usesOutput|=choice.Id.StartsWith("out/",StringComparison.Ordinal);
            }
            if(slots.Count!=0||speaker==""&&cue.Sentence=="")throw new InvalidDataException();
            if(build){
                var program=cue.Sentence==""?"":CompileSentence(cue.Sentence,t=>get(t)?.Value.GetString()??specs.GetValueOrDefault(t)?.Initial);
                if(speaker!="")variables.TryAdd(speaker,current.Button);
                runtime.Add(new{track,key,speaker,locale,sources,program});
            }
        }
        if(usesOutput&&current.Proof==""||plan.GetProperty("proof").GetString()!=(usesOutput?current.Proof:""))throw new InvalidDataException();
        return build?JsonSerializer.Serialize(new{current.Button,current.TypeId,current.SpeakerWord,variables,rows=runtime}):"";
    }
    readonly HashSet<string> activeCaptionOwners=new(StringComparer.Ordinal);
    internal string? CueBlocker(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get)
    {
        if(SpokenBlocker(changes,get) is {} issue)return issue;
        if(language?.CueValues!=true||!changes.Any(c=>LanguageTarget(c.Target)||c.Target.FieldId is "Button" or "StandardCaptions" or "ClosedCaptions"))return null;
        RevisionValue? Read(RevisionTarget t)=>changes.FirstOrDefault(c=>c.Target==t) is {} c?new(c.BaseVersion+1,c.Value):get(t);
        foreach(var id in activeCaptionOwners.Concat(changes.Where(c=>CaptionTarget(c.Target)).Select(c=>c.Target.ObjectId)).Distinct()){
            var t=new RevisionTarget(id,CueField);
            try{ResolveCuePlan(id,Read(t)?.Value.GetString()??specs[t].Initial,Read,false);}
            catch(Exception e) when(e is InvalidOperationException or InvalidDataException or JsonException or KeyNotFoundException or ArgumentException){
                return "자막 구간, 화자 객체, 문장 슬롯 또는 반환 포트가 달라졌습니다. 연결을 확인하거나 먼저 해제하세요.";
            }
        }
        return null;
    }
}
internal sealed partial class TargetCollaborationProbe
{
    object? CaptionChoices(Role role,string id,bool readOnly){
        var t=new RevisionTarget(id,NativePresentation.CueField);
        if(!presentation.CaptionTarget(t)||!DisplayAccess(role,t))return null;
        var current=presentation.Value(t,journal);
        var context=presentation.CueOptions(id,k=>journal.Contains(k)?journal.Get(k):null);
        if(!VisibleReference(role,context.Button)||!DisplayAccess(role,new(context.Button,NativePresentation.Display))||
            context.SpeakerWord!=""&&!LanguageVisible(role,context.SpeakerWord)||context.Cues.Any(c=>c.Sentence!=""&&!LanguageVisible(role,c.Sentence)))return null;
        return new{id,field=t.FieldId,current.Version,current.Value,writable=!readOnly&&CurrentTableTarget(new Session("",role),t,false),
            context,locales=new[]{"display"}.Concat(WidgetLayouts.Translations.Skip(1).Select(s=>s.ToLowerInvariant())),
            edit="workspace_stage language=true. Value {button,typeId,proof,rows:[{track,key,sentence,speaker,locale,sources:{slotId:sourceId}}]}. Copy exact IDs. Proof is empty unless using out/ ports. Speaker is a variable name bound to the pressed Button only where canSupplySpeaker, otherwise empty. Active cues only. Empty string clears. Per-play snapshot. No audio file or playback rights."};
    }
}
