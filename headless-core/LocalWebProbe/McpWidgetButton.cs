using System.Text.Json;
using Confectory.Headless.Core;

// A button owns its layout and one typed call, never a function or a state.
// The journal marker is a creation receipt. Subsequent edits live on the control.
internal sealed partial class FunctionCreation
{
    const string ButtonPrefix="$widget-button-v1:";
    internal sealed record ButtonDefinition(string Screen,string Id,string Label,string Key,int Y,JsonElement Action);
    readonly Dictionary<string,ButtonDefinition> directButtons=new(StringComparer.Ordinal);
    internal bool IsButtonMarker(RevisionTarget t)=>t.ObjectId==Anchor&&t.FieldId.StartsWith(ButtonPrefix,StringComparison.Ordinal);
    internal RevisionTarget ButtonMarker(ButtonDefinition d)=>new(Anchor,ButtonPrefix+d.Screen+"__"+d.Id);
    internal bool DirectButton(string id)=>directButtons.ContainsKey(id);
    static Button ControlLayout(ButtonDefinition d)=>new(d.Id,d.Label,d.Key,"","","");
    IEnumerable<ButtonDefinition> Additions(Panel page)=>directButtons.Values.Where(d=>d.Screen==Root(page));


    bool ValidTop(int y)=>LayoutSurface?y is >=-1040384 and <=1040384:y is >=64 and <=264;
    int[] SuggestedRows(Panel page,RevisionJournal journal,int[] tops,Display[] labels)=>
        LayoutSurface?Enumerable.Range(0,(journal.Get(new(Root(page),"Height")).Value.GetInt32()+35)/36).Select(n=>n*36).ToArray():
            Enumerable.Range(64,201).Where(y=>Separate(page,[..tops,y])&&Fits(labels,y,36)).ToArray();
    object? ButtonOptions(Panel page,RevisionJournal journal)
    {
        var current=PageButtons(page).ToArray();
        var keys=FreeKeys(page,journal);
        if(keys.Length==0)return null;
        var tops=current.Select(b=>journal.Get(new(Control(page,b),"Y")).Value.GetInt32()).ToArray();
        var displays=Displays(journal.Get(new(Root(page),DisplayField)).Value)!;
        var freeY=SuggestedRows(page,journal,tops,displays);
        return freeY.Length==0?null:new{tool="workspace_stage_button",screen=Root(page),keys,freeY,height=36,
            rule=LayoutSurface?"Choose a listed key and a new local id. freeY lists suggestions. Edit geometry and Order on the confirmed object. Use a typed Action or {$ref:destinationScreenId,navigate:true}.":
                "Choose one listed key and freeY, a fresh screen-local id and a typed Action or {$ref:destinationScreenId,navigate:true}."};
    }
    IEnumerable<RevisionChange> DirectRows(Panel page,ButtonDefinition d,int index)
    {
        var button=ControlLayout(d);
        string id=Control(page,button);
        RevisionChange Item(string field,object value)=>new(new(id,field),0,JsonSerializer.SerializeToElement(value));
        // Leave slots 3/4 available for the original v1 binding recipe.
        foreach(var row in WidgetRows(page with{Buttons=[page.Buttons[0],button]},d.Action).Where(r=>r.Target.ObjectId==id))
            yield return row.Target.FieldId switch{
                "Name"=>Item("Name",page.Screen+"."+d.Id),"Id"=>Item("Id",index+(LayoutSurface?page.Buttons.Length+4:5)),"Order"=>Item("Order",index+(LayoutSurface?page.Buttons.Length+4:5)),
                "Y"=>Item("Y",d.Y),"Height"=>Item("Height",36),_=>row};
    }

    internal RevisionChange[]? ButtonPlan(ButtonDefinition d,Func<RevisionTarget,bool> contains,Func<RevisionTarget,RevisionValue> get)
    {
        if(installed==null||get(EntryBody).Value.GetString()!=WidgetEntry(installed)||
           AllPages().SingleOrDefault(p=>Root(p)==d.Screen) is not {} page||
           !ScreenName(d.Id)||d.Id=="Viewport"||page.Screen.Length+d.Id.Length>=60||
           !SafeLabel(d.Label)||string.IsNullOrWhiteSpace(d.Label)||!Keys.Contains(d.Key)||!ValidTop(d.Y)||
           !BoundAction(d.Action)||Navigation(d.Action)==d.Screen||StringAt(d.Action,"next")==d.Screen||StringAt(d.Action,"nextElse")==d.Screen||
           StringAt(d.Action,"onFault")==d.Screen||StringAt(d.Action,"onCanceled")==d.Screen||
           contains(ButtonMarker(d)))return null;
        var current=PageButtons(page).ToArray();
        if(current.Any(b=>b.Id==d.Id)||!AddKeys(get,page,ControlLayout(d))||
           !Separate(page,[..current.Select(b=>get(new(Control(page,b),"Y")).Value.GetInt32()),d.Y]))return null;
        if(!DisplaySpace(page,get(new(d.Screen,DisplayField)).Value,[..current.Select(b=>get(new(Control(page,b),"Y")).Value.GetInt32()),d.Y]))return null;
        var rows=DirectRows(page,d,Additions(page).Count()).ToArray();
        if(rows.Length==0||rows.Any(c=>!WidgetSlot(c.Target)||contains(c.Target)||names.Contains(c.Target.ObjectId)||
            names.Contains(c.Target.ObjectId[(projectNamespace.Length+2)..])))return null;
        return [new(ButtonMarker(d),0,JsonSerializer.SerializeToElement(d)),..rows];
    }
    bool ValidButton(RevisionCommit c,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(c.WorkerOrigin is not {Helper:"local-mcp",Projection:null,HumanSupport:null,Dependencies:null})return false;
        try{
            return c.Changes[0].Value.Deserialize<ButtonDefinition>() is {} d&&ButtonPlan(d,state.ContainsKey,t=>state[t]) is {} plan&&
                plan.Length==c.Changes.Length&&plan.Zip(c.Changes).All(x=>x.First.Target==x.Second.Target&&x.Second.BaseVersion==0&&
                    JsonElement.DeepEquals(x.First.Value,x.Second.Value));
        }catch(JsonException){return false;}
    }
    void InstallButton(RevisionCommit commit)
    {
        var d=commit.Changes[0].Value.Deserialize<ButtonDefinition>()!;
        InstallButton(commit.Changes[1].Target.ObjectId,d);
    }
    void InstallButton(string id,ButtonDefinition d)
    {
        directButtons.Add(id,d);
        WidgetSchemas.Add(id,WidgetLayouts.Button);
        GameWidgets!.CaptionedButtons.Add(id);
    }
}

internal sealed partial class TargetCollaborationProbe
{
    internal WorkerScalarProposal McpButton(FunctionCreation.ButtonDefinition d,long revision)
    {
        lock(gate){
            if(functions==null||!McpName(d.Id))throw new InvalidOperationException("Expected a fresh button ID");
            return CaptureNativeMcp("widget-button",functions.ButtonMarker(d),JsonSerializer.SerializeToElement(d),revision);
        }
    }
}
