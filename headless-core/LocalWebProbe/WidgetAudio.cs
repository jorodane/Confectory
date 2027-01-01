using System.Text.Json;

internal sealed partial class FunctionCreation
{
    // Publish logical inputs and the reachable sound graph as data. The shape of
    // the program is independent of binding names, aliases and media choices.
    string EmitIO(string[] buttons,PlayerMap map,Func<string,string,JsonElement> read,
        Func<string,string,JsonElement,string>? publish,ref string spec)
    {
        var sources=buttons.Select(id=>read(id,"SoundCue").GetString()!).ToArray();
        var clips=sources.Where(id=>id.Length>0).Distinct(StringComparer.Ordinal).ToDictionary(id=>id,id=>{
            if(GameWidgets?.IOType(id)!=WidgetLayouts.SoundType)throw new InvalidDataException("Unknown sound declaration");
            return new{source=read(id,"Sound"),volume=read(id,"Volume"),start=read(id,"TrimStartSample"),
                end=read(id,"TrimEndSample"),loop=read(id,"Loop")};
        });
        string data=JsonSerializer.Serialize(new{keys=buttons.Select(id=>map.Logical[id]),aliases=map.Physical.Routes,sources,clips});
        spec+=WorkerSourceRecipe.Hash(data);
        string expression=publish?.Invoke("#input-output","layout",JsonSerializer.SerializeToElement(data))??JsonSerializer.Serialize(data);
        return $$"""
        using var ioDocument=System.Text.Json.JsonDocument.Parse({{expression}});
        var ioData=ioDocument.RootElement;
        string[] keys=System.Text.Json.JsonSerializer.Deserialize<string[]>(ioData.GetProperty("keys"))!;
        var enabled=System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Distinct(keys));
        string LogicalKey(string physical)=>ioData.GetProperty("aliases").TryGetProperty(physical,out var mapped)?mapped.GetString()!:physical;
        string audioHandle="";
        var sounds=new System.Collections.Generic.Dictionary<string,(string Pcm,bool Loop)>(StringComparer.Ordinal);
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
                    using var transformed=System.Text.Json.JsonDocument.Parse(calls.TransformClip.Invoke(pcm,"[]",raw));
                    sounds.Add(pair.Name,(transformed.RootElement.GetProperty("pcm").GetString()!,clip.GetProperty("loop").GetBoolean()));
                }
            }finally{files?.Dispose();}
        }
        long audioDue=0;
        void SoundFor(int button){
            if(!sounds.TryGetValue(ioData.GetProperty("sources")[button].GetString()!,out var clip))return;
            calls.PlayClip.Invoke(audioHandle,clip.Pcm,clip.Loop);
            calls.PrimeClip.Invoke(audioHandle,1200,clip.Loop?6:3);
            audioDue=Environment.TickCount64+75;
        }
        """;
    }
}
