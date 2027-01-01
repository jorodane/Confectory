using Confectory.Core;
using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // I03 documents are the authority, never the immutable creation receipt.
    // The frame transport knows no page: a shared physical input must have
    // the same phase, aliases and primary route on every page that uses it.
    sealed record PlayerMap(string[] Actions,Dictionary<string,string> Logical,WidgetLayouts.InputMap Physical);
    // The direct key is retained as the fallback for a disconnected declaration.
    // Discovery, restore checks and Play must resolve the same active source.
    RevisionTarget InputSource(string id,Func<RevisionTarget,JsonElement> read)
    {
        string? source=IOSurface?read(new(id,"InputAction")).GetString():null;
        return new(string.IsNullOrEmpty(source)?id:source,"KeyCode");
    }
    PlayerMap? MapInputs(Func<RevisionTarget,JsonElement> read,
        IEnumerable<(string Screen,string Id,string Key)>? append=null)
    {
        var docs=new Dictionary<string,string>(StringComparer.Ordinal);
        var logical=new Dictionary<string,string>(StringComparer.Ordinal);
        var used=new HashSet<(string,string)>();
        var rows=AllPages().SelectMany(page=>PageButtons(page).Select(button=>{
            string id=Control(page,button);
            return (Screen:Root(page),Id:id,Key:read(InputSource(id,read)).GetString()!);
        }));
        foreach(var row in rows.Concat(append??[])){
            var layouts=new Dictionary<string,string>();
            if(!WidgetLayouts.TryRoutes(row.Key,out var routes,layouts))return null;
            string identity=string.Join("|",routes.Select(r=>r+"="+layouts.GetValueOrDefault(r)));
            if(!used.Add((row.Screen,routes.Length==0?row.Id:identity)))return null;
            docs.TryAdd(identity,row.Key);
            if(!logical.TryAdd(row.Id,routes.FirstOrDefault()??"tap:"+JsonData.Digest(row.Id)[..32]))return null;
        }
        if(logical.Values.Distinct().Count()>32)return null;
        try{return new(docs.Values.ToArray(),logical,WidgetLayouts.InputRoutes(docs.Values.ToArray()));}
        catch(InvalidDataException){return null;}
    }
    internal bool ValidInputs(IEnumerable<RevisionChange> changes,Func<RevisionTarget,JsonElement> get)
    {
        var edits=changes.Where(c=>GameWidgets?.IOLink(c.Target)==true||
            c.Target.FieldId=="KeyCode"&&(WidgetSchemas.GetValueOrDefault(c.Target.ObjectId)==WidgetLayouts.Button||
                GameWidgets?.IOType(c.Target.ObjectId)==WidgetLayouts.InputAction)).ToArray();
        if(edits.Any(c=>GameWidgets?.IOLink(c.Target)==true&&!GameWidgets.AcceptsLink(c.Target.FieldId,c.Value)))return false;
        return edits.Length==0||edits.Select(c=>c.Target).Distinct().Count()==edits.Length&&
            edits.All(c=>c.Value.ValueKind==JsonValueKind.String)&&MapInputs(t=>edits.FirstOrDefault(c=>c.Target==t)?.Value??get(t))!=null;
    }
    bool AddKeys(Func<RevisionTarget,RevisionValue> get,Panel page,params Button[] buttons)=>
        MapInputs(t=>get(t).Value,buttons.Select(b=>(Root(page),Control(page,b),b.Key)))!=null;
    // One scan of this approved input profile per screen, not a speculative
    // parse of every document for every candidate in the device picker.
    string[] FreeKeys(Panel page,RevisionJournal journal)
    {
        var map=MapInputs(t=>journal.Get(t).Value);
        if(map==null)return [];
        var occupied=new HashSet<string>(StringComparer.Ordinal);
        foreach(var b in PageButtons(page))occupied.Add(map.Logical[Control(page,b)]);
        var shared=new HashSet<string>(StringComparer.Ordinal);
        var used=new HashSet<string>(StringComparer.Ordinal);
        foreach(var doc in map.Actions){
            var layouts=new Dictionary<string,string>();
            if(!WidgetLayouts.TryRoutes(doc,out var routes,layouts))return [];
            if(routes.Length==1&&layouts.Count==0)shared.Add(routes[0]);
            foreach(var route in routes)used.Add(route[(route.IndexOf(':')+1)..]);
        }
        bool room=used.Count<32&&map.Logical.Values.Distinct().Count()<32&&map.Actions.Length<32;
        return Keys.Where(k=>!occupied.Contains(k)&&(shared.Contains(k)||room&&!used.Contains(k))).ToArray();
    }
    static object InputContract(bool write)=>new{
        field="KeyCode",tool=write?"workspace_stage":null,phases=new[]{"pressed","released","held"},
        rule="key is the resolved input. While inputAction is linked, directKey and inputVersion belong to the stored fallback. Clear InputAction to use it. Use revision and 1..4 changes {id:control.id,field:KeyCode,version:inputVersion,value:string}. Use a physical chord for press or JSON string {v:1,trigger,bindings:[{id,code,layout?}]}. Preserve existing binding ids. New ids: lowercase GUID N. Empty bindings: tap only. 1024 chars. 32 unique physical routes total. Same screen: unique chords. Across screens share identical ordered routes only.",
        keyboard="KeyboardEvent.code, e.g. KeyZ, Digit9, ArrowLeft, Enter, Space, F1..F12. Optional layout us/ko/de/fr/jp. Prefix Ctrl+Alt+Shift+Meta+ in order, each optional, including mouse.",
        mouse="Mouse0..Mouse4",gamepad="one standard pad: GamepadButton0..16 or GamepadAxis0..3Positive/Negative, e.g. GamepadAxis0Negative; no modifiers",
        held="Focused graphical Play samples while held, one available input slot at a time. No accumulated repeats."
    };
}

internal sealed partial class TargetCollaborationProbe
{
    bool GameInput(RevisionTarget target)=>Widgets?.IOLink(target)==true||target.FieldId=="KeyCode"&&functions?.WidgetSchemas.GetValueOrDefault(target.ObjectId)==WidgetLayouts.Button;
    bool WidgetEdit(RevisionTarget target)=>GameButton(target)||GameInput(target);
}
