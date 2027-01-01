using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class NativePresentation
{
    // Like the display and binding editors, use approved typed inputs only.
    // A clip may be reused by unrelated screens, so do not capture the identity
    // of the example object picked while editing a caption.
    internal static readonly Source[] SpokenSources=[
        new("Text","text","호출 버튼 · 글자"),new("DocumentTitle","text","화면 · 제목"),
        new("Width","number","호출 버튼 · 너비"),new("Height","number","호출 버튼 · 높이"),
        new("input","number","호출 · 첫 정수 입력 (없으면 빈 값)"),
        new("state","number","화면 · 현재 정수 상태"),new("empty","empty","빈 값")
    ];
    internal string CaptionProgram(string id,RevisionJournal journal)=>CompileSentence(id,
        t=>journal.Contains(t)?journal.Get(t).Value.GetString():specs.GetValueOrDefault(t)?.Initial);

    string? SpokenBlocker(IReadOnlyList<RevisionChange> changes,Func<RevisionTarget,RevisionValue?> get)
    {
        if(language?.Spoken!=true||!changes.Any(c=>language.IOTrack(c.Target)||PartsKey(c.Target)))return null;
        string? Read(RevisionTarget t)=>changes.FirstOrDefault(c=>c.Target==t)?.Value.GetString()??
            get(t)?.Value.GetString()??specs.GetValueOrDefault(t)?.Initial;
        try{
            foreach(var id in language.SoundSlots){
                var types=new Dictionary<string,string>(StringComparer.Ordinal);
                foreach(var track in new[]{"StandardCaptions","ClosedCaptions"}){
                    if(Read(new(id,track)) is not {Length:>0} raw)continue;
                    using var doc=JsonDocument.Parse(raw);
                    var root=doc.RootElement;
                    var mode=root.GetProperty("mode").GetString();
                    foreach(var cue in root.GetProperty("cues").EnumerateArray().Append(root.GetProperty("single"))){
                        var speaker=cue.GetProperty("speaker");
                        if(speaker.GetProperty("mode").GetString()=="variable"&&
                           mode==(cue.TryGetProperty("id",out _)?"segments":"single")){
                            string name=speaker.GetProperty("variableName").GetString()!,type=speaker.GetProperty("typeId").GetString()!;
                            if(!types.TryAdd(name,type)&&types[name]!=type)return "같은 화자 변수에는 같은 자료형을 지정해 주세요.";
                        }
                        if(!cue.TryGetProperty("sources",out var sources))continue;
                        var slots=SlotContract(cue.GetProperty("sentenceId").GetString()!,Read).ToDictionary(p=>p.Id);
                        foreach(var arg in sources.EnumerateObject()){
                            var choice=SpokenSources.Single(s=>s.Id==arg.Value.GetString());
                            if(!slots.Remove(arg.Name,out var slot)||choice.Type!="empty"&&choice.Type!=slot.Type)
                                return "자막 문장의 입력 형식과 연결이 일치하지 않습니다.";
                        }
                        if(slots.Count!=0)return "자막 문장에 연결하지 않은 입력이 있습니다.";
                    }
                }
            }
        }catch(Exception e)when(e is JsonException or KeyNotFoundException or InvalidOperationException or ArgumentException or InvalidDataException){
            return "자막의 화자와 문장 연결을 확인하세요.";
        }
        return null;
    }
}

internal sealed partial class FunctionCreation
{
    // Only the verified first input of the actual call may cross this port.
    // A navigation, another type or an absent input supplies no number.
    (string? Source,int? Literal) SpokenInput(JsonElement action){
        if(!action.TryGetProperty("arguments",out var args)||args.GetArrayLength()==0||
           ResolveCall(action)==null)return default;
        var first=args[0];
        if(StringAt(first,"source") is {} source&&StateName(source,"int")!=null)return (source,null);
        return first.TryGetProperty("literal",out var value)&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int n)
            ?(null,n):default;
    }

    internal IEnumerable<object> CaptionExamples(RevisionJournal journal,Func<string,bool> selected,Func<RevisionTarget,bool> visible)
    {
        if(!SpokenSurface||installed==null)yield break;
        foreach(var page in AllPages()){
            string panel=Root(page);
            if(!visible(new(panel,"DocumentTitle"))||!visible(new(panel,"Initial")))continue;
            foreach(var b in PageButtons(page)){
                string id=Control(page,b);
                if(!new[]{"SoundCue","Text","Width","Height","Panel"}.All(k=>visible(new(id,k)))||
                    !selected(journal.Get(new(id,"SoundCue")).Value.GetString()!))continue;
                JsonElement Read(string owner,string field)=>journal.Get(new(owner,field)).Value;
                var input=visible(new(id,"Action"))?SpokenInput(Read(id,"Action")):default;
                int? number=input.Source is {} source&&visible(new(source,"Initial"))?Read(source,"Initial").GetInt32():input.Literal;
                yield return new{id,panel,input=number,sound=Read(id,"SoundCue"),text=Read(id,"Text"),documentTitle=Read(panel,"DocumentTitle"),
                    width=Read(id,"Width"),height=Read(id,"Height"),state=page.Type=="int"?Read(panel,"Initial"):(JsonElement?)null};
            }
        }
    }

    // Only state access is code. Everything selected in the sound editor
    // (including the receiver type, bindings and localized programs) is data.
    string SpokenContext(string[] buttons,Func<string,string,JsonElement> read,out object[] receivers)
    {
        var states=new List<string>();
        var inputs=new List<string>();
        var rows=new List<object>();
        foreach(string button in buttons){
            var page=AllPages().Single(p=>PageButtons(p).Any(b=>Control(p,b)==button));
            var owner=Root(page);
            if(read(button,"Panel").GetProperty("$ref").GetString()!=owner)throw new InvalidDataException("Wrong sound receiver");
            var input=SpokenInput(read(button,"Action"));
            if(input.Source is {} source)inputs.Add($"{rows.Count} => state_{StateName(source,"int")},");
            rows.Add(new{input=input.Literal,Text=read(button,"Text"),DocumentTitle=read(owner,"DocumentTitle"),
                Width=read(button,"Width"),Height=read(button,"Height")});
            states.Add(page.Type=="int"?$"{states.Count} => state_{DefaultSymbol(page)}":"");
        }
        receivers=rows.ToArray();
        var cases=string.Concat(states.Where(s=>s!="").Select(s=>s+","));
        return $$"""
        int? CaptionState(int index)=>index switch{ {{cases}}_=>null };
        string SpokenLines(int index,System.Text.Json.JsonElement clip,int samples,double rate){
            var receiver=ioData.GetProperty("receivers")[index];
            int? snapshot=CaptionState(index);
            int? argument=index switch{ {{string.Concat(inputs)}}_=>receiver.GetProperty("input").ValueKind==System.Text.Json.JsonValueKind.Number?receiver.GetProperty("input").GetInt32():(int?)null };
            string Bind(string track){
                string raw=clip.GetProperty(track).GetString()!;
                if(raw.Length==0)return "";
                var value=System.Text.Json.Nodes.JsonNode.Parse(raw)!;
                void Apply(System.Text.Json.Nodes.JsonNode line){
                    var speaker=line["speaker"]!;
                    if(speaker["mode"]!.GetValue<string>()=="variable"){
                        string field=speaker["typeId"]!.GetValue<string>() switch{
                            "{{WidgetLayouts.Button}}"=>"Text","{{WidgetLayouts.Panel}}"=>"DocumentTitle",
                            _=>throw new InvalidOperationException("Invalid speaker type")};
                        speaker["text"]=receiver.GetProperty(field).GetString();
                        speaker["mode"]="text";
                    }
                    if(line["sources"] is {} pins){
                        var values=new System.Text.Json.Nodes.JsonObject();
                        foreach(var pin in pins.AsObject()){
                            var key=pin.Value!.GetValue<string>();
                            values[pin.Key]=key switch{
                                "empty"=>null,"input"=>System.Text.Json.Nodes.JsonValue.Create(argument),"state"=>System.Text.Json.Nodes.JsonValue.Create(snapshot),
                                "Text" or "DocumentTitle" or "Width" or "Height"=>System.Text.Json.Nodes.JsonValue.Create(receiver.GetProperty(key)),
                                _=>throw new InvalidOperationException("Invalid caption input")};
                        }
                        line["text"]=calls.FormatCaption.Invoke(line["program"]!.GetValue<string>(),line["locale"]!.GetValue<string>(),values.ToJsonString());
                        line.AsObject().Remove("program");
                    }
                }
                switch(value["mode"]!.GetValue<string>()){
                    case "single":Apply(value["single"]!);break;
                    case "segments":foreach(var item in value["cues"]!.AsArray())Apply(item!);break;
                }
                return value.ToJsonString();
            }
            var lines=calls.CaptionLines.Invoke(Bind("standard"),Bind("closed"),clip.GetProperty("start").GetInt32(),samples);
            return calls.RetimeLines.Invoke(lines,samples,rate);
        }
        """;
    }
}
