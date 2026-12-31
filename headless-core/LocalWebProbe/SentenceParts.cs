using System.Text;
using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class NativePresentation
{
    // The original translation stays editable plain text. A reference sits
    // between UTF-16 code points, never inside user text as a magic token.
    // One semantic relationship per noun, independent of all locale columns.
    // The empty native metadata value is an explicit unlink. Never resolve by name.
    internal const string NounLink="$noun-target", NounKey="editorNounTarget";
    internal bool IsNounLink(RevisionTarget t)=>t.FieldId==NounLink&&Target(t);
    readonly Dictionary<string,string> nounLinks=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<string>> linkedNouns=new(StringComparer.Ordinal);
    readonly Dictionary<string,int> nounOrder=new(StringComparer.Ordinal);
    readonly Dictionary<string,HashSet<RevisionTarget>> objectUses=new(StringComparer.Ordinal);
    internal string LinkOf(string id)=>nounLinks.GetValueOrDefault(id)??"";
    internal int NounOrder(string id)=>nounOrder.GetValueOrDefault(id,int.MaxValue);
    internal bool LinkableElement(string id,bool asObject=false)=>specs.TryGetValue(new(id,Icon),out var spec)&&
        (!asObject||spec.Kind is "object" or "concept"&&language?.LanguageKind(id)==null);
    void IndexLink(string id,string next)
    {
        nounOrder.TryAdd(id,nounOrder.Count);
        if(nounLinks.Remove(id,out var old))linkedNouns[old].Remove(id);
        if(next.Length==0)return;
        nounLinks[id]=next;
        if(!linkedNouns.TryGetValue(next,out var set))linkedNouns.Add(next,set=new(StringComparer.Ordinal));
        set.Add(id);
    }
    // v923 objectReferenceWord: explicit name variants first. Multiple
    // inverse links retain declaration order, not edit/undo chronology.
    string? ObjectWord(string id,Func<RevisionTarget,string?> read,IEnumerable<string>? staged=null)
    {
        string? labels=read(new(id,ConceptLabels))??ConceptValue(id);
        if(!string.IsNullOrEmpty(labels)){
            using var parsed=JsonDocument.Parse(labels);
            foreach(var entry in parsed.RootElement.GetProperty("displayNameRefs").EnumerateArray()){
                string noun=entry.GetProperty("id").GetString()!;
                if(entry.GetProperty("kind").GetString()=="Noun"&&language!.LanguageKind(noun)=="Noun")return noun;
            }
        }
        IEnumerable<string> options=linkedNouns.TryGetValue(id,out var set)?set:[];
        if(staged!=null)options=options.Concat(staged);
        return options.Where(n=>language!.LanguageKind(n)=="Noun"&&(read(new(n,NounLink))??LinkOf(n))==id).MinBy(NounOrder);
    }
    IEnumerable<RevisionTarget> ObjectUses(string id)=>objectUses.TryGetValue(id,out var sites)?sites:[];
    IEnumerable<RevisionTarget> IndirectUses(string noun)
    {
        foreach(string id in ConsumersOf(noun).Append(LinkOf(noun)))
            if(objectUses.ContainsKey(id)&&ObjectWord(id,_=>null)==noun)
                foreach(var site in ObjectUses(id))yield return site;
    }
    internal IEnumerable<string> SentenceObjects(RevisionTarget target,string raw)=>
        PartsKey(target)&&ReadParts(target,raw,out var parts)&&parts!=null
            ?parts.Items.Where(p=>p.Object).Select(p=>p.Id):[];
    internal bool LinksTo(string id)=>linkedNouns.TryGetValue(id,out var links)&&links.Count!=0;


    const string PartsPrefix="$language-parts:";
    internal static RevisionTarget PartsTarget(string id,string key)=>new(id,PartsPrefix+key);
    static bool PartsKey(RevisionTarget t)=>t.FieldId.StartsWith(PartsPrefix,StringComparison.Ordinal);
    public bool LanguageMetadata(RevisionTarget t)=>IsNounLink(t)||CaptionTarget(t)||BoundSurface(t)||IsStyle(t)||PartsKey(t)&&Target(t);
    sealed record Piece(int At,string Id,bool Plural=false,string? SlotName=null,bool Numeric=false,string? Gender=null,bool Object=false);
    sealed record Parts(string Text,Piece[] Items,Dictionary<string,string>? Forms=null);
    static bool SpecificGender(string? value)=>value is "masculine" or "feminine" or "neuter";
    static bool FormKey(string key)=>key is "plural" or "masculineSingular" or "masculinePlural"
        or "feminineSingular" or "femininePlural" or "neuterSingular" or "neuterPlural";
    readonly Dictionary<RevisionTarget,Parts> sentences=[];
    readonly Dictionary<string,HashSet<RevisionTarget>> wordUses=new(StringComparer.Ordinal);
    public IEnumerable<RevisionTarget> WordUses(string id)=>
        (wordUses.TryGetValue(id,out var entries)?entries:Enumerable.Empty<RevisionTarget>()).Concat(IndirectUses(id)).Distinct();
    static bool Shape(JsonElement obj,params string[] keys)=>obj.ValueKind==JsonValueKind.Object&&
        obj.EnumerateObject().Count()==keys.Length&&keys.All(k=>obj.TryGetProperty(k,out _));

    // Occurrence-local presentation belongs to the translation, not its
    // declaration or the game's scalar translation. Reuse the style allowlist.
    static bool PieceShape(JsonElement part,params string[] fields)
    {
        if(part.TryGetProperty("style",out var style)){
            if(!Attributes(style))return false;
            fields=[..fields,"style"];
        }
        if(part.TryGetProperty("showIcon",out var show)){
            if(fields.Contains("slotId")||show.ValueKind is not (JsonValueKind.True or JsonValueKind.False))return false;
            fields=[..fields,"showIcon"];
        }
        return Shape(part,fields);
    }
    bool ReadParts(RevisionTarget target,string raw,out Parts? result)
    {
        result=null;
        if(raw.Length==0)return true;
        if(raw.Length>8192)return false;
        try{
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=4});
            var root=doc.RootElement;
            if(language?.LanguageKind(target.ObjectId)=="Noun")
            {
                if(root.ValueKind!=JsonValueKind.Object)return false;
                var forms=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var prop in root.EnumerateObject()){
                    if(prop.Value.GetString() is not {Length:>0 and <=128} value||string.IsNullOrWhiteSpace(value)||
                       !forms.TryAdd(prop.Name,value))return false;
                    if(prop.Name=="gender"){
                        if(!SpecificGender(value)&&value!="common")return false;
                    }else if(!FormKey(prop.Name))return false;
                }
                if(forms.Count==0)return false;
                result=new("",[],forms);
                return true;
            }
            if(language?.LanguageKind(target.ObjectId)!="Sentence"||!Shape(root,"text","parts")||
               root.GetProperty("text").GetString() is not {Length:<=128} text||
               root.GetProperty("parts") is not {ValueKind:JsonValueKind.Array} parts||parts.GetArrayLength() is <1 or >32)return false;
            int position=0;
            var words=new List<Piece>();
            foreach(var part in parts.EnumerateArray()){
                if(part.ValueKind!=JsonValueKind.Object||!part.TryGetProperty("at",out var offset)||
                   !offset.TryGetInt32(out int at)||at<position||at>text.Length||
                   at<text.Length&&char.IsLowSurrogate(text[at]))return false;
                if(part.TryGetProperty("kind",out var kind)&&kind.GetString()=="slot"){
                    bool numeric=part.TryGetProperty("type",out var type);
                    if(numeric?(!PieceShape(part,"at","kind","slotId","name","type")||type.GetString()!="number"):
                        !PieceShape(part,"at","kind","slotId","name"))return false;
                    if(part.GetProperty("slotId").GetString() is not {} slot||!Guid.TryParseExact(slot,"N",out _)||
                       part.GetProperty("name").GetString() is not {Length:>0 and <=60} name||
                       name.Trim()!=name||name.Any(char.IsControl))return false;
                    words.Add(new(at,slot,SlotName:name,Numeric:numeric));
                }else if(kind.ValueKind==JsonValueKind.String&&kind.GetString()=="object"){
                    if(!PieceShape(part,"at","kind","objectId")||part.GetProperty("objectId").GetString() is not {} reference||
                       !LinkableElement(reference,true))return false;
                    words.Add(new(at,reference,Object:true));
                }else{
                    bool explicitGender=part.TryGetProperty("gender",out var gender);
                    if(explicitGender?(!PieceShape(part,"at","kind","nounId","number","gender")||!SpecificGender(gender.GetString())):
                        !PieceShape(part,"at","kind","nounId","number"))return false;
                    if(part.GetProperty("kind").GetString()!="noun"||
                       part.GetProperty("number").GetString() is not ("singular" or "plural")||
                       part.GetProperty("nounId").GetString() is not {} id||language.LanguageKind(id)!="Noun")return false;
                    words.Add(new(at,id,part.GetProperty("number").GetString()=="plural",Gender:explicitGender?gender.GetString():null));
                }
                position=at;
            }
            // Unbound slots contribute no runtime text. Keep at least one
            // real atom so the pack and the preview choose the same locale.
            if(string.IsNullOrWhiteSpace(text)&&words.All(w=>w.SlotName!=null))return false;
            result=new(text,words.ToArray());
            return true;
        }catch(Exception e)when(e is JsonException or InvalidOperationException){return false;}
    }
    void IndexParts(RevisionTarget target,string raw)
    {
        if(!ReadParts(target,raw,out var next))throw new InvalidDataException("Invalid language reference metadata");
        if(sentences.Remove(target,out var old))
            foreach(var word in old.Items.Where(w=>w.SlotName==null))(word.Object?objectUses:wordUses)[word.Id].Remove(target);
        if(next is not {Items.Length:>0})return;
        sentences[target]=next;
        foreach(var word in next.Items.Where(w=>w.SlotName==null)){
            var index=word.Object?objectUses:wordUses;
            if(!index.TryGetValue(word.Id,out var uses))index[word.Id]=uses=[];
            uses.Add(target);
        }
    }
    string WordText(Piece word,string key,Func<RevisionTarget,string?> read,IEnumerable<string>? staged=null,string? missing=null)
    {
        if(word.Object){
            var noun=ObjectWord(word.Id,read,staged);
            string name=word.Id.Split("::").Last();
            return noun==null?name:WordText(new Piece(0,noun),key,read,missing:name);
        }
        // Match Confectory.Language Resolve and the preview. Pick a language
        // before selecting its explicit form. Never synthesize inflections.
        static string Column(string locale)=>char.ToUpperInvariant(locale[0])+locale[1..];
        string preferred=read(new(word.Id,"DefaultLocale"))??throw new InvalidDataException("Missing noun");
        foreach(string column in new[]{key,Column(preferred)}.Concat(WidgetLayouts.Translations.Skip(1)).Distinct()){
            string? basic=read(new(word.Id,column));
            if(string.IsNullOrWhiteSpace(basic))continue;
            var target=PartsTarget(word.Id,column);
            if(ReadParts(target,read(target)??"",out var form)&&form?.Forms is {} forms){
                string? gender=word.Gender??forms.GetValueOrDefault("gender");
                if(SpecificGender(gender)&&forms.TryGetValue(gender+(word.Plural?"Plural":"Singular"),out var exact))return exact;
                if(word.Plural&&forms.TryGetValue("plural",out var plural))return plural;
            }
            return basic;
        }
        return missing??"⟦단어 표기 없음⟧";
    }
    string Expand(Parts parts,string column,Func<RevisionTarget,string?> read,IEnumerable<string>? staged=null)
    {
        int offset=0;
        var result=new StringBuilder();
        foreach(var word in parts.Items){
            result.Append(parts.Text,offset,word.At-offset);
            if(word.SlotName==null)result.Append(WordText(word,column,read,staged));
            offset=word.At;
        }
        return result.Append(parts.Text.AsSpan(offset)).ToString();
    }
    string? PartsBlocker(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> candidate)
    {
        string? Read(RevisionTarget t)=>candidate(t)?.Value.GetString()??specs.GetValueOrDefault(t)?.Initial;
        var staged=changes.Where(c=>IsNounLink(c.Target)).Select(c=>c.Target.ObjectId).ToArray();
        HashSet<RevisionTarget> touched=[];
        foreach(var c in changes){
            var t=c.Target;
            if(t.FieldId==ConceptLabels)touched.UnionWith(ObjectUses(t.ObjectId));
            if(!LanguageTarget(t)||IsStyle(t))continue;
            if(IsNounLink(t)){
                touched.UnionWith(ObjectUses(LinkOf(t.ObjectId)));
                touched.UnionWith(ObjectUses(c.Value.GetString()!));
            }
            if(PartsKey(t))touched.Add(t);
            else if(WidgetLayouts.Translations.Skip(1).Contains(t.FieldId))touched.Add(PartsTarget(t.ObjectId,t.FieldId));
            if(language!.LanguageKind(t.ObjectId)=="Noun")touched.UnionWith(WordUses(t.ObjectId));
        }
        // A slot ID has one name and type across all translations of this sentence.
        foreach(var id in touched.Select(t=>t.ObjectId).Distinct().Where(id=>language!.LanguageKind(id)=="Sentence")){
            var names=new Dictionary<string,string>(StringComparer.Ordinal);
            var ids=new Dictionary<string,(string Name,bool Numeric)>(StringComparer.Ordinal);
            foreach(var key in WidgetLayouts.Translations.Skip(1)){
                var t=PartsTarget(id,key);
                if(!ReadParts(t,Read(t)??"",out var translation))return "문장 구성 또는 단어 참조가 올바르지 않습니다.";
                if(translation==null)continue;
                foreach(var item in translation.Items){
                    if(item.SlotName is not {} name)continue;
                    if(names.TryGetValue(name,out var prior)&&prior!=item.Id||ids.TryGetValue(item.Id,out var label)&&label!=(name,item.Numeric))
                        return "다른 번역의 슬롯과 이름, 형식 또는 ID가 충돌합니다.";
                    ids[item.Id]=(name,item.Numeric);names[name]=item.Id;
                }
            }
        }
        foreach(var t in touched){
            if(!ReadParts(t,Read(t)??"",out var parts))return "단어 참조나 활용형이 올바르지 않습니다.";
            if(parts==null)continue;
            string key=t.FieldId[PartsPrefix.Length..];
            string? text=Read(new(t.ObjectId,key));
            if(parts.Items.Length==0){
                if(string.IsNullOrWhiteSpace(text))return "활용형과 같은 언어의 기본형을 입력하세요.";
            }else{
                if(text!=parts.Text)return "번역이 바뀌었습니다. 단어 위치를 다시 지정하세요.";
                if(Expand(parts,key,Read,staged).Length>128)return "단어를 포함한 번역은 128자까지입니다.";
            }
        }
        return null;
    }

    // Only a detached executable receives resolved strings. Project export
    // retains the literal and its native metadata to reopen without baking.
    internal JsonElement ForRuntime(RevisionTarget target,JsonElement value,RevisionJournal journal)
    {
        if(!sentences.TryGetValue(PartsTarget(target.ObjectId,target.FieldId),out var parts))return value.Clone();
        if(value.GetString()!=parts.Text)throw new InvalidDataException("Stale sentence literal");
        string? Read(RevisionTarget t)=>journal.Contains(t)?journal.Get(t).Value.GetString():specs.GetValueOrDefault(t)?.Initial;
        string expanded=Expand(parts,target.FieldId,Read);
        if(expanded.Length>128)throw new InvalidDataException("Sentence exceeds runtime language contract");
        return JsonSerializer.SerializeToElement(expanded);
    }
}
