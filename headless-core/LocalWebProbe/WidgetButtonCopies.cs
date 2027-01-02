using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    // The declaration address reserves an ordinary screen-local button.
    // No action, input or private draft is attached to the reservation.
    internal RevisionTarget? CopyButtonMarker(string id)
    {
        if(GameWidgets?.NestedOnly!=true||!WidgetSlot(new(id,"Id")))return null;
        var parts=id[(projectNamespace.Length+2)..].Split("__");
        if(parts.Length!=3||!ScreenName(parts[2])||parts[2]=="Viewport"||parts[1].Length+parts[2].Length>=60||
            RootFor(id) is null||names.Contains(id)||names.Contains(id[(projectNamespace.Length+2)..]))return null;
        return new(Anchor,ButtonPrefix+id);
    }
    string? RootFor(string id)=>AllPages().Select(Root).SingleOrDefault(root=>id.StartsWith(root+"__",StringComparison.Ordinal));

    // Run inside the existing, locked subtree planner, after its container
    // edges have been admitted. Temporarily expose the proposed controls so
    // the same call, screen, IO and clipping validators see the whole group.
    internal bool AppendButtons(List<(string Id,string Parent,JsonElement Data)> copies,
        Func<RevisionTarget,RevisionValue?> get,List<RevisionChange> changes)
    {
        if(installed==null||GameWidgets?.NestedOnly!=true||get(EntryBody)?.Value.GetString()!=WidgetEntry(installed))return false;
        var overlay=new Dictionary<RevisionTarget,JsonElement>();
        JsonElement Read(RevisionTarget t)=>overlay.TryGetValue(t,out var v)?v:get(t)!.Value;
        // A live hit resolves by numeric ID within its screen, even across
        // two different parents. Never alias an existing control or picture.
        var numbers=GameWidgets.GameIds.Where(p=>p.Value is WidgetLayouts.Panel or WidgetLayouts.Button or WidgetLayouts.Image)
            .Select(p=>Read(new(p.Key,"Id")).GetInt32()).ToHashSet();
        var staged=new List<string>();
        try{
            foreach(var (id,parent,data) in copies){
                if(CopyButtonMarker(id) is not {} marker||get(marker)!=null||get(new(id,"Id"))!=null||directButtons.ContainsKey(id)||
                    GameWidgets.Removed(id)||GameWidgets.Includes(id)||RootFor(id) is not {} root||
                    GameWidgets.ScreenRoot(parent,Read)!=root||data.ValueKind!=JsonValueKind.Object)return false;
                var page=AllPages().Single(p=>Root(p)==root);
                var d=new ButtonDefinition(root,id[(root.Length+2)..],data.GetProperty("Text").GetString()!,
                    data.GetProperty("KeyCode").GetString()!,data.GetProperty("Y").GetInt32(),data.GetProperty("Action"));
                var rows=DirectRows(page,d,Additions(page).Count()).ToArray();
                if(data.EnumerateObject().Count()!=rows.Length||!data.GetProperty("Id").TryGetInt32(out int number)||
                    number<GameWidgets.FirstDecorationId||!numbers.Add(number)||
                    !WidgetLayouts.ValidDocumentTitle(data.GetProperty("Name").GetString())||!BoundAction(d.Action))return false;
                var panel=data.GetProperty("Panel");
                if(panel.ValueKind!=JsonValueKind.Object||StringAt(panel,"$ref")!=parent)return false;
                InstallButton(id,d);
                staged.Add(id);
                changes.Add(new(marker,0,JsonSerializer.SerializeToElement(d)));
                foreach(var row in rows){
                    var t=row.Target;
                    var value=data.GetProperty(t.FieldId);
                    if(get(t)!=null||t.FieldId is not ("Id" or "Name")&&!WidgetValue(t,value))return false;
                    overlay.Add(t,value);
                    changes.Add(new(t,0,value));
                }
            }
            return MapInputs(Read)!=null&&GameWidgets.Valid([],Read,initial:true);
        }finally{
            foreach(string id in staged){
                directButtons.Remove(id);
                GameWidgets.TrackCopy(id,"",false,false);
            }
        }
    }
    readonly HashSet<string> copiedButtons=new(StringComparer.Ordinal);
    internal bool CopiedButton(string id)=>copiedButtons.Contains(id);
    internal void ObserveButtonCopy(string id,JsonElement receipt){
        InstallButton(id,receipt.Deserialize<ButtonDefinition>()!);
        copiedButtons.Add(id);
    }
    internal void SetButtonActive(string id,bool active){
        if(active)archived.Remove(id);else archived.Add(id);
    }
}

internal sealed partial class ObjectCreationSpec
{
    internal bool LiveButton(RevisionTarget target)=>typed?.Widgets?.Game!=null&&
        NewWidget(target)&&target.FieldId.EndsWith(":new-ButtonLayout",StringComparison.Ordinal);
    internal RevisionTarget? ButtonReservation(string name)=>typed?.Widgets?.Game?.CopyButtonMarker(Id(name));
}

internal sealed partial class TargetCollaborationProbe
{
    // Newly planned controls are not yet in the live catalog. Verify
    // external resources and dependencies before the registration event.
    bool CopyButtonAccess(Role role,RevisionChange[] changes)
    {
        if(!WidgetOwner(role)||functions==null)return false;
        foreach(var change in changes.Where(c=>creation!.LiveButton(c.Target))){
            var data=change.Value;
            var action=data.GetProperty("Action");
            bool media=FunctionCreation.IsManagedCall(action);
            if(!functions.CanRoute(action,t=>McpTargetVisible(role,t),media)||
                media&&(Resources(false) is not {} ledger||!FunctionCreation.ReferencesOf(action).All(ledger.VerifyReference)))return false;
            if(WidgetLayouts.Picture(data.GetProperty("Image")) is {} image&&Resources(false)?.VerifyPictures([image])!=true)return false;
            foreach(string field in new[]{"InputAction","SoundCue"})
                if(data.GetProperty(field).GetString() is {Length:>0} id&&(!ActiveEntry(role,id)||!CanReadField(role,new(id,"Name"))))return false;
        }
        return true;
    }
}
