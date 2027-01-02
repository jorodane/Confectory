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

    internal static Source? SpokenSource(string? id){
        if(id?.Split('/') is ["input",var type,var name]&&type is "int" or "string"&&
           name.Length is >0 and <=128&&name.All(c=>char.IsAsciiLetterOrDigit(c)||c=='_'))
            return new(id,type=="int"?"number":"text","호출 · "+name);
        return SpokenSources.SingleOrDefault(s=>s.Id==id);
    }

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
                            var choice=SpokenSource(arg.Value.GetString());
                            if(choice==null||!slots.Remove(arg.Name,out var slot)||choice.Type!="empty"&&choice.Type!=slot.Type)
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
    string? Witness(string function,string name)=>
        composed.TryGetValue(function,out var recipe)&&LinearCalls(recipe)?
            recipe[0].GetProperty("parameters").EnumerateArray().Where(p=>StringAt(p,"name")==name)
                .Select(p=>StringAt(p,"supplier")).SingleOrDefault():null;

    static IEnumerable<string> Suppliers(JsonElement action){
        if(action.TryGetProperty("arguments",out var args))
            foreach(var a in args.EnumerateArray())if(StringAt(a,"supplier") is {} id)yield return id;
    }
    bool VisibleArguments(JsonElement action,Func<RevisionTarget,bool> visible)=>
        Suppliers(action).All(id=>LiveSource(id,visible)!=null);

    internal string[] UsedSuppliers(RevisionJournal journal)=>installed==null?[]:
        AllPages().SelectMany(page=>PageButtons(page).SelectMany(b=>
            Suppliers(journal.Get(new(Control(page,b),"Action")).Value))).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal).ToArray();

    // The formal witness and the actual supplier must agree on owner, schema
    // and all required initialized slots. Labels never participate in dispatch.
    internal bool SpeakerKnown(string owner,string? name)=>composed.Keys.Any(id=>
        name!=null&&Witness(id,name) is {} required&&LiveSource(required,null)?.Reference?.Owner==owner);

    internal sealed record SpokenPin(string Name,string Type,string? Source,JsonElement? Literal,string? Owner,int Position){
        internal string Key=>"input/"+Type+"/"+Name;
    }
    IEnumerable<SpokenPin> Pins(JsonElement action,Func<RevisionTarget,bool>? visible=null){
        if(!action.TryGetProperty("arguments",out var args)||ResolveCall(action)==null)yield break;
        string id=StringAt(action,"$ref")!;
        if(visible!=null&&(!VisibleArguments(action,visible)||!CanUseFunction(id,visible)))yield break;
        var sig=widgetFunctions.TryGetValue(id,out var f)?f.Signature:packCalls[id].Signature;
        int i=0,pos=-1;
        foreach(var a in sig.Args){
            pos++;
            if(a.IsOut)continue;
            var row=args[i++];
            if(StringAt(row,"supplier") is {} source){
                if(LiveSource(source,visible)?.Reference is {} link)
                    yield return new(a.Name,"object",null,null,link.Owner,pos);
            }else if(a.Type is "int" or "string"){
                var state=StringAt(row,"source");
                if(state!=null&&visible!=null&&!visible(new(state,"Initial")))continue;
                yield return new(a.Name,a.Type,state,row.TryGetProperty("literal",out var literal)?literal:null,null,pos);
            }
        }
    }

    internal IEnumerable<SpokenPin> LinkedPins(RevisionJournal journal,Func<RevisionTarget,bool> visible,string? sound=null){
        if(!SpokenSurface||installed==null)yield break;
        foreach(var page in AllPages())foreach(var b in PageButtons(page)){
            string id=Control(page,b);
            RevisionTarget link=new(id,"SoundCue"),call=new(id,"Action");
            if(!visible(link)||!visible(call)||journal.Get(link).Value.GetString() is not {Length:>0} clip||
               !visible(new(clip,"Name"))||sound!=null&&clip!=sound)continue;
            foreach(var pin in Pins(journal.Get(call).Value,visible))yield return pin;
        }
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
                var pins=visible(new(id,"Action"))?Pins(Read(id,"Action"),visible).ToArray():[];
                var named=pins.Where(p=>p.Owner==null).ToDictionary(p=>p.Key,p=>p.Source is {} src?Read(src,"Initial"):p.Literal);
                var actors=pins.Where(p=>p.Owner!=null).ToDictionary(p=>p.Name,p=>new{owner=p.Owner,
                    label=GameWidgets!.SpeakerName!(p.Owner!,journal.Get(new(GameWidgets.SettingsId!,"DefaultContentLanguage")).Value.GetString()!,journal)});
                var first=pins.FirstOrDefault(p=>p.Position==0&&p.Type=="int");
                yield return new{id,panel,named,actors,input=first==null?null:named[first.Key],sound=Read(id,"SoundCue"),text=Read(id,"Text"),documentTitle=Read(panel,"DocumentTitle"),
                    width=Read(id,"Width"),height=Read(id,"Height"),state=page.Type=="int"?Read(panel,"Initial"):(JsonElement?)null};
            }
        }
    }

    // Only state access is code. Everything selected in the sound editor
    // (including the receiver type, bindings and localized programs) is data.
    string SpokenContext(string[] buttons,Call?[] routes,Func<string,string,JsonElement> read,out object[] receivers)
    {
        var states=new List<string>();
        var inputs=new List<string>();
        var rows=new List<object>();
        foreach(string button in buttons){
            var page=AllPages().Single(p=>PageButtons(p).Any(b=>Control(p,b)==button));
            var owner=Root(page);
            // Placement may be nested. Speech belongs to the declaring screen,
            // never the immediate container or an unrelated page.
            string parent=read(button,"Panel").GetProperty("$ref").GetString()!;
            if(GameWidgets!.ScreenRoot(parent,t=>read(t.ObjectId,t.FieldId))!=owner)
                throw new InvalidDataException("Wrong sound receiver");
            // Use the same expressions that ResolveCall validated for the actual
            // call. A live reference supplier is retained by Core per run.
            foreach(var pin in Pins(read(button,"Action"))){
                string expr=routes[rows.Count]!.Arguments[pin.Position];
                string key=pin.Owner==null?pin.Key:"actor/"+pin.Name;
                string value=pin.Owner==null?expr:expr+".Owner";
                inputs.Add($"({rows.Count},{JsonSerializer.Serialize(key)}) => System.Text.Json.Nodes.JsonValue.Create({value}),");
                if(pin.Position==0&&pin.Type=="int")inputs.Add($"({rows.Count},\"input\") => System.Text.Json.Nodes.JsonValue.Create({value}),");
            }
            rows.Add(new{Text=read(button,"Text"),DocumentTitle=read(owner,"DocumentTitle"),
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
            System.Text.Json.Nodes.JsonNode? Input(string key)=>(index,key) switch{ {{string.Concat(inputs)}}_=>null };
            string Bind(string track){
                string raw=clip.GetProperty(track).GetString()!;
                if(raw.Length==0)return "";
                var value=System.Text.Json.Nodes.JsonNode.Parse(raw)!;
                void Apply(System.Text.Json.Nodes.JsonNode line){
                    var speaker=line["speaker"]!;
                    if(speaker["mode"]!.GetValue<string>()=="variable"){
                        string variable=speaker["variableName"]!.GetValue<string>();
                        string type=speaker["typeId"]!.GetValue<string>();
                        speaker["text"]=type switch{
                            "{{WidgetLayouts.Button}}"=>receiver.GetProperty("Text").GetString(),
                            "{{WidgetLayouts.Panel}}"=>receiver.GetProperty("DocumentTitle").GetString(),
                            _=>Input("actor/"+variable)?.GetValue<string>()==type?speaker["text"]!.GetValue<string>():"{"+variable+"}"};
                        speaker["mode"]="text";
                    }
                    if(line["sources"] is {} pins){
                        var values=new System.Text.Json.Nodes.JsonObject();
                        foreach(var pin in pins.AsObject()){
                            var key=pin.Value!.GetValue<string>();
                            values[pin.Key]=key switch{
                                "empty"=>null,"state"=>System.Text.Json.Nodes.JsonValue.Create(snapshot),
                                "Text" or "DocumentTitle" or "Width" or "Height"=>System.Text.Json.Nodes.JsonValue.Create(receiver.GetProperty(key)),
                                _=>Input(key)};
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

internal sealed partial class WidgetLayouts
{
    internal FunctionCreation? CaptionPins {get;set;}
    internal Func<string,string,RevisionJournal,string>? SpeakerName {get;set;}
}

internal sealed partial class TargetCollaborationProbe
{
    // Recheck the approved call sites on both proposal and confirmation.
    // A valid-looking name, a hidden supplier or another sound is not evidence.
    bool ValidSpokenLinks(Role role,RevisionTarget target,JsonElement value){
        if(Widgets?.Spoken!=true||value.GetString() is not {Length:>0} raw)return true;
        using var doc=JsonDocument.Parse(raw);
        var track=doc.RootElement;
        var pins=functions?.LinkedPins(journal,t=>McpTargetVisible(role,t),target.ObjectId).ToArray()??[];
        foreach(var row in track.GetProperty("cues").EnumerateArray().Append(track.GetProperty("single"))){
            var speaker=row.GetProperty("speaker");
            if(speaker.GetProperty("mode").GetString()=="variable"&&speaker.GetProperty("typeId").GetString() is {} owner&&
               owner is not (WidgetLayouts.Button or WidgetLayouts.Panel)&&
               !pins.Any(p=>p.Owner==owner&&p.Name==speaker.GetProperty("variableName").GetString()))return false;
            if(row.TryGetProperty("sources",out var sources))
                foreach(var pin in sources.EnumerateObject())
                    if(pin.Value.GetString() is {} key&&key.StartsWith("input/",StringComparison.Ordinal)&&
                       !pins.Any(p=>p.Owner==null&&p.Key==key))return false;
        }
        return true;
    }

    object CaptionContract(Role role,string? sound=null,bool preview=false){
        bool Read(RevisionTarget t)=>McpTargetVisible(role,t);
        var pins=functions?.LinkedPins(journal,Read,sound).ToArray()??[];
        return new{button=WidgetLayouts.Button,panel=WidgetLayouts.Panel,
            speakers=pins.Where(p=>p.Owner!=null).DistinctBy(p=>(p.Name,p.Owner)).Select(p=>new{
                variableName=p.Name,typeId=p.Owner,within=ReferenceAncestors(role,p.Owner!).Skip(1).ToArray()}).ToArray(),
            sources=NativePresentation.SpokenSources.Where(s=>s.Id!="input").Concat(pins.Where(p=>p.Owner==null)
                .DistinctBy(p=>p.Key).Select(p=>NativePresentation.SpokenSource(p.Key)!)).ToArray(),
            examples=preview?functions?.CaptionExamples(journal,id=>id==sound&&Read(new(id,"Name")),Read).ToArray():null,
            rule="Bind variableName and typeId from speakers or use the current button or panel type. Map sentence slot IDs to compatible sources. Named inputs are read at invocation. Unavailable values are empty."};
    }
}
