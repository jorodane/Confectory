using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Headless.Core;

internal sealed partial class NativePresentation
{
    // Independent clips have no implicit button receiver. Resolve only confirmed
    // definitions, with the same fallback, noun forms and parts as the preview.
    internal string CaptionText(string id,string locale,RevisionJournal journal)
    {
        string? Read(RevisionTarget t)=>journal.Contains(t)?journal.Get(t).Value.GetString():specs.GetValueOrDefault(t)?.Initial;
        return PreviewLanguage(id,char.ToUpperInvariant(locale[0])+locale[1..],Read).Text;
    }
}

internal sealed partial class WidgetLayouts
{
    internal Func<string,string,RevisionJournal,string>? ResolveCaption {get;set;}
    internal Func<string,RevisionJournal,string>? CaptionProgram {get;set;}
    internal bool IOTrack(RevisionTarget target)=>CaptionView&&IOType(target.ObjectId)==SoundType&&
        target.FieldId is "StandardCaptions" or "ClosedCaptions";
    internal string PublishTrack(RevisionTarget t,RevisionJournal journal)
    {
        var saved=journal.Get(t).Value;
        if(!IOTrack(t)||!ValidTrack(saved)||SettingsId==null||ResolveCaption==null)
            throw new InvalidDataException("Missing approved caption contract");
        string raw=saved.GetString()!;
        if(raw=="")return "";
        string locale=journal.Get(new(SettingsId,"DefaultContentLanguage")).Value.GetString()!;
        var track=JsonNode.Parse(raw)!;
        void Resolve(JsonNode cue){
            if(cue["source"]!.GetValue<string>()=="sentence"){
                string sentence=cue["sentenceId"]!.GetValue<string>();
                if(Spoken&&cue["sources"]!=null){
                    cue["program"]=CaptionProgram!(sentence,journal);
                    cue["locale"]=locale;
                }else cue["text"]=ResolveCaption(sentence,locale,journal);
                cue["source"]="text";
            }
            var who=cue["speaker"]!;
            if(Spoken&&who["mode"]!.GetValue<string>()=="variable"&&
               who["typeId"]!.GetValue<string>() is {} type&&type is not (Button or Panel))
                who["text"]=SpeakerName!(type,locale,journal);
            if(who["mode"]!.GetValue<string>()=="word"){
                who["text"]=ResolveCaption(who["wordId"]!.GetValue<string>(),locale,journal);
                who["mode"]="text";
            }
        }
        if(track["mode"]!.GetValue<string>()=="single")Resolve(track["single"]!);
        else if(track["mode"]!.GetValue<string>()=="segments")foreach(var cue in track["cues"]!.AsArray())Resolve(cue!);
        return track.ToJsonString();
    }
}

internal sealed partial class FunctionCreation
{
    // Publish logical inputs and the reachable sound graph as data. The shape of
    // the program is independent of binding names, aliases and media choices.
    string EmitIO(string[] buttons,Call?[] routes,PlayerMap map,Func<string,string,JsonElement> read,
        Func<string,string,JsonElement,string>? publish,ref string spec)
    {
        var sources=buttons.Select(id=>read(id,"SoundCue").GetString()!).ToArray();
        var clips=sources.Where(id=>id.Length>0).Distinct(StringComparer.Ordinal).ToDictionary(id=>id,id=>{
            if(GameWidgets?.IOType(id)!=WidgetLayouts.SoundType)throw new InvalidDataException("Unknown sound declaration");
            if(CaptionSurface)return (object)new{source=read(id,"Sound"),volume=read(id,"Volume"),start=read(id,"TrimStartSample"),
                end=read(id,"TrimEndSample"),loop=read(id,"Loop"),standard=read(id,"StandardCaptions"),closed=read(id,"ClosedCaptions")};
            return new{source=read(id,"Sound"),volume=read(id,"Volume"),start=read(id,"TrimStartSample"),
                end=read(id,"TrimEndSample"),loop=read(id,"Loop")};
        });
        object[] receivers=[];
        string context=SpokenSurface?SpokenContext(buttons,routes,read,out receivers):"";
        var keys=buttons.Select(id=>map.Logical[id]);
        var aliases=map.Physical.Routes;
        string data=SpokenSurface?JsonSerializer.Serialize(new{keys,aliases,sources,clips,receivers}):
            JsonSerializer.Serialize(new{keys,aliases,sources,clips});
        spec+=WorkerSourceRecipe.Hash(data);
        string expression=publish?.Invoke("#input-output","layout",JsonSerializer.SerializeToElement(data))??JsonSerializer.Serialize(data);
        string lines=CaptionSurface&&!SpokenSurface?
            """calls.CaptionLines.Invoke(clip.GetProperty("standard").GetString()!,clip.GetProperty("closed").GetString()!,clip.GetProperty("start").GetInt32(),Convert.FromBase64String(pcm).Length/2)""":"\"[]\"";
        return $$"""
        using var ioDocument=System.Text.Json.JsonDocument.Parse({{expression}});
        var ioData=ioDocument.RootElement;
        string[] keys=System.Text.Json.JsonSerializer.Deserialize<string[]>(ioData.GetProperty("keys"))!;
        var enabled=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Distinct(keys));
        string LogicalKey(string physical)=>ioData.GetProperty("aliases").TryGetProperty(physical,out var mapped)?mapped.GetString()!:physical;
        {{context}}
        string audioHandle="";
        var sounds=new System.Collections.Generic.Dictionary<string,(string Pcm,bool Loop{{(SpokenSurface?",int Samples,double Rate":CaptionSurface?",string Lines":"")}})>(StringComparer.Ordinal);
        void LoadSounds(){
            System.Text.Json.JsonDocument? files=null;
            try{
                foreach(var pair in ioData.GetProperty("clips").EnumerateObject()){
                    var clip=pair.Value;
                    string raw=clip.GetProperty("source").GetString()!;
                    if(raw.Length==0)continue;
                    using var descriptor=System.Text.Json.JsonDocument.Parse(raw);
                    string id=descriptor.RootElement.GetProperty("id").GetString()!;
                    string hash=descriptor.RootElement.GetProperty("hash").GetString()!;
                    if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-f0-9]{32}\z"))throw new InvalidOperationException("Managed sound required");
                    files??=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"web-resources.json")));
                    var asset=files.RootElement.GetProperty("assets/"+id);
                    string path=System.IO.Path.Combine(AppContext.BaseDirectory,"assets",id);
                    if(asset.GetProperty("file").GetString()!="assets/"+id||asset.GetProperty("sha256").GetString()!=hash||
                        new System.IO.FileInfo(path).Length>524288)throw new InvalidOperationException("Sound attachment changed");
                    string wave=Convert.ToBase64String(System.IO.File.ReadAllBytes(path));
                    string pcm=calls.DecodeRegion.Invoke(wave,hash,clip.GetProperty("volume").GetInt32(),clip.GetProperty("start").GetInt32(),clip.GetProperty("end").GetInt32());
                    {{(SpokenSurface?"""int samples=Convert.FromBase64String(pcm).Length/2;double rate=descriptor.RootElement.TryGetProperty("playbackRate",out var speed)?speed.GetDouble():1;""":"")}}
                    using var transformed=System.Text.Json.JsonDocument.Parse(calls.TransformClip.Invoke(pcm,{{lines}},raw));
                    sounds.Add(pair.Name,(transformed.RootElement.GetProperty("pcm").GetString()!,clip.GetProperty("loop").GetBoolean(){{(SpokenSurface?",samples,rate":CaptionSurface?",transformed.RootElement.GetProperty(\"lines\").GetRawText()":"")}}));
                }
            }finally{files?.Dispose();}
        }
        {{(SpokenSurface?"int audioButton=-1;":"")}}
        long audioDue=0;
        void SoundFor(int button){
            {{(SpokenSurface?"audioButton=-1;":"")}}
            if(!sounds.TryGetValue(ioData.GetProperty("sources")[button].GetString()!,out var clip))return;
            {{(SpokenSurface?"""audioButton=button;var key=ioData.GetProperty("sources")[button].GetString()!;calls.PlayCaptioned.Invoke(audioHandle,clip.Pcm,clip.Loop,SpokenLines(button,ioData.GetProperty("clips").GetProperty(key),clip.Samples,clip.Rate));""":CaptionSurface?"calls.PlayCaptioned.Invoke(audioHandle,clip.Pcm,clip.Loop,clip.Lines);":"calls.PlayClip.Invoke(audioHandle,clip.Pcm,clip.Loop);")}}
            calls.PrimeClip.Invoke(audioHandle,1200,clip.Loop?6:3);
            audioDue=Environment.TickCount64+75;
        }
        """;
    }
}
