using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Core;

internal sealed partial class TypedDataCatalog
{
    bool IOSchema(Element schema)=>Widgets?.IOEnabled==true&&WidgetLayouts.IsIO(schema.Id)&&
        schema.Parent==null&&schema.Fields.Keys.ToHashSet().SetEquals(schema.Id==WidgetLayouts.InputAction?
            ["Name","KeyCode"]:Widgets.SoundFields)&&
        schema.Fields.All(f=>f.Value.Origin==schema.Id&&f.Value.Kind=="general"&&f.Value.Cardinality=="single"&&
            f.Value.Type==(f.Key switch{"Volume" or "TrimStartSample" or "TrimEndSample"=>"int","Loop"=>"bool",_=>"string"}));
}

internal sealed partial class WidgetLayouts
{
    internal string[] SoundFields=>["Name","Sound","Volume","TrimStartSample","TrimEndSample","Loop",
        ..captions?new[]{"StandardCaptions","ClosedCaptions"}:Array.Empty<string>()];
    internal bool CaptionView=>IOEnabled&&captions;
    internal const string InputAction="Confectory.InputOutput::InputAction",SoundType="Confectory.InputOutput::Sound";
    internal static bool IsIO(string id)=>id is InputAction or SoundType;
    internal bool IOEnabled {get;init;}
    internal Dictionary<string,string> GameIds=>IOEnabled?ids:throw new InvalidOperationException("No project IO contract");
    // These are independent documents. Neither a parent nor an input surface is required.
    readonly Dictionary<string,string> io=new(StringComparer.Ordinal);
    internal string? IOType(string id)=>io.GetValueOrDefault(id);
    internal IEnumerable<string> SoundSlots=>Bindings.Concat(io.Keys.Where(id=>io[id]==SoundType));
    internal bool IOLink(RevisionTarget t)=>IOEnabled&&ids.GetValueOrDefault(t.ObjectId)==Button&&t.FieldId is "InputAction" or "SoundCue";
    internal bool AcceptsLink(string field,JsonElement value)=>value.ValueKind==JsonValueKind.String&&
        (value.GetString()==""||IOType(value.GetString()!)==(field=="InputAction"?InputAction:SoundType));
    internal object[] IOChoices(RevisionJournal journal,Func<RevisionTarget,bool> visible,bool inputs=false)=>io
        .Where(p=>visible(new(p.Key,"Name"))).OrderBy(p=>p.Key,StringComparer.Ordinal)
        .Select(p=>(object)new{id=p.Key,schema=p.Value,name=journal.Get(new(p.Key,"Name")).Value.GetString(),
            key=inputs&&p.Value==InputAction&&visible(new(p.Key,"KeyCode"))?journal.Get(new(p.Key,"KeyCode")).Value.GetString():null}).ToArray();
    internal bool NewIO(string type,JsonElement values)=>IOEnabled&&io.Count<64&&NameValid(values.GetProperty("Name").GetString())&&
        (type==InputAction?TryRoutes(values.GetProperty("KeyCode").GetString(),out _):
          type==SoundType&&(!captions||values.GetProperty("StandardCaptions").GetString()==""&&values.GetProperty("ClosedCaptions").GetString()=="")&&values.GetProperty("Sound").GetString()==""&&
          values.GetProperty("Volume").GetInt32() is >=0 and <=100&&values.GetProperty("TrimStartSample").GetInt32()==0&&
          values.GetProperty("TrimEndSample").GetInt32()==0);
    bool ValidIO(RevisionChange[] edits,Func<RevisionTarget,JsonElement> read,bool initial,Func<WaveRef,int>? count)
    {
        try{
            foreach(var (id,type) in io){
                if(!initial&&!edits.Any(e=>e.Target.ObjectId==id))continue;
                JsonElement Get(string key)=>edits.FirstOrDefault(c=>c.Target==new RevisionTarget(id,key))?.Value??read(new(id,key));
                if(!NameValid(Get("Name").GetString()))return false;
                if(type==InputAction){
                    if(!TryRoutes(Get("KeyCode").GetString(),out _))return false;
                    continue;
                }
                if(captions&&(!ValidTrack(Get("StandardCaptions"))||!ValidTrack(Get("ClosedCaptions"))))return false;
                var wave=Sound(Get("Sound"),out var speed);
                int start=Get("TrimStartSample").GetInt32(),end=Get("TrimEndSample").GetInt32();
                if(Get("Volume").GetInt32() is <0 or >100||start is <0 or >=262122||end is <0 or >262122||
                   end!=0&&end-start<160||wave==null&&(start!=0||end!=0)||
                   wave!=null&&count!=null&&!FitsClip(count(wave),start,end,speed??1))return false;
            }
            return true;
        }catch(Exception e)when(e is InvalidOperationException or ArgumentException or KeyNotFoundException or FormatException or JsonException or InvalidDataException){return false;}
    }
}
