using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// v923 project metadata. Dimensions, not labels, identify preview choices.
// ScreenLayout objects have their own stable IDs and are never edited here.
internal sealed partial class ProjectConfiguration
{
    internal const string ResolutionField="$target-screen-resolutions",ResolutionAuthor="host-screen-resolutions";
    internal RevisionTarget ResolutionTarget=>new(Target.ObjectId,ResolutionField);
    internal static readonly JsonElement DefaultResolutions=JsonSerializer.SerializeToElement(
        new[]{new{width=1920,height=1080,name=""}});
    internal long ResolutionVersion(RevisionJournal journal)=>journal.Contains(ResolutionTarget)?journal.Get(ResolutionTarget).Version:0;
    internal JsonElement Resolutions{get;private set;}=DefaultResolutions;
    internal JsonElement? PreviousResolutions{get;private set;}

    // The declaration keeps its authoring dimensions. Only a confirmed runtime
    // projection for this exact platform can substitute the two scalar values.
    internal static Dictionary<RevisionTarget,JsonElement> ScreenValues(JsonElement list,string target)
    {
        Dictionary<RevisionTarget,JsonElement> result=[];
        foreach(var row in list.EnumerateArray())
            if(row.TryGetProperty("screens",out var links)&&links.TryGetProperty(target,out var id)){
                result.Add(new(id.GetString()!,"Width"),row.GetProperty("width"));
                result.Add(new(id.GetString()!,"Height"),row.GetProperty("height"));
            }
        return result;
    }
    internal bool FitsScreens(JsonElement list,WidgetLayouts? widgets,Func<RevisionTarget,JsonElement> read)
    {
        foreach(string target in list.EnumerateArray().Where(r=>r.TryGetProperty("screens",out _))
            .SelectMany(r=>r.GetProperty("screens").EnumerateObject().Select(p=>p.Name)).Distinct()){
            if(!allowed.Contains(target)||widgets==null)return false;
            var values=ScreenValues(list,target);
            var ids=widgets.Screens.ToHashSet(StringComparer.Ordinal);
            if(values.Keys.Any(t=>!ids.Contains(t.ObjectId)))return false;
            HashSet<(int,int)> seen=[];
            int Get(RevisionTarget t)=>values.TryGetValue(t,out var size)?size.GetInt32():read(t).GetInt32();
            foreach(string id in ids)
                if(!seen.Add((Get(new(id,"Width")),Get(new(id,"Height")))))return false;
        }
        return true;
    }
    internal static bool ValidResolutions(JsonElement list)
    {
        if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()>128)return false;
        HashSet<(int,int)> sizes=[];
        HashSet<(string Target,string Screen)> used=[];
        static int Size(JsonElement item,string key)=>item.TryGetProperty(key,out var n)&&
            n.ValueKind==JsonValueKind.Number&&n.TryGetInt32(out int value)&&value is >=1 and <=8192?value:0;
        foreach(var item in list.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object||item.EnumerateObject().Count()!=(item.TryGetProperty("screens",out var links)?4:3)||
                Size(item,"width") is not (>0 and var w)||Size(item,"height") is not (>0 and var h)||!sizes.Add((w,h))||
                !item.TryGetProperty("name",out var label)||label.ValueKind!=JsonValueKind.String||
                label.GetString() is not {Length:<=60} name||name.Trim()!=name||name.Any(char.IsControl))return false;
            if(links.ValueKind==JsonValueKind.Undefined)continue;
            if(links.ValueKind!=JsonValueKind.Object||(long)w*h>8847360)return false;
            HashSet<string> targets=[];
            foreach(var link in links.EnumerateObject())
                if(link.Name is not ("windows" or "linux" or "portable")||!targets.Add(link.Name)||
                    link.Value.ValueKind!=JsonValueKind.String||link.Value.GetString() is not {Length:>0 and <=512} screen||
                    !used.Add((link.Name,screen)))return false;
            if(targets.Count==0)return false;
        }
        return true;
    }
}

internal sealed partial class TargetCollaborationProbe
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ResolutionEdit([property:JsonRequired]string Id,[property:JsonRequired]long Version,
        [property:JsonRequired]bool Undo,JsonElement? Items,string? Proof=null);

    internal sealed record DisplayScreen(string Id,string Name,int Width,int Height);
    internal sealed record DisplayPlan(long Version,DisplayScreen[] Screens,string[] Targets,JsonElement Items);
    DisplayPlan? DisplaySettings()
    {
        if(projectConfig is not {} config||typedData?.Widgets is not {} widget)return null;
        var role=roles[Tokens["writerA"]];
        var screens=widget.Screens.Order(StringComparer.Ordinal).ToArray();
        if(screens.Length==0||screens.Any(id=>new[]{"Width","Height","Name"}.Any(key=>
           !McpTargetVisible(role,new(id,key))||!descriptors[new(id,key)].Writable)))return null;
        return new(config.ResolutionVersion(journal),screens.Select(id=>new DisplayScreen(id,
            journal.Get(new(id,"Name")).Value.GetString()!,journal.Get(new(id,"Width")).Value.GetInt32(),
            journal.Get(new(id,"Height")).Value.GetInt32())).ToArray(),
            config.Targets(journal).Where(t=>t is "linux" or "windows" or "portable").ToArray(),config.Resolutions);
    }

    internal IResult HomeResolutions(ResolutionEdit? edit)
    {
        lock(gate)
        {
            if(projectConfig is not {} settings||homeApproval is null)return Results.StatusCode(403);
            if(journal.IsUncertain)return Results.Conflict(new{error="확정 이력을 확인하세요."});
            long version=settings.ResolutionVersion(journal);
            if(edit is not null)
            {
                if(edit.Version!=version||edit.Proof is not null&&(edit.Undo||edit.Proof!=Platforms().Proof))return Results.Conflict(new{error="다른 창에서 해상도 목록을 변경했습니다. 내 초안을 확인하세요."});
                var next=edit.Undo?settings.PreviousResolutions:edit.Items;
                if(edit.Undo&&edit.Items!=null||next is not {} items||!ProjectConfiguration.ValidResolutions(items))
                    return Results.BadRequest(new{error="해상도와 이름, 중복 여부를 확인하세요."});
                var display=DisplaySettings();
                if(!settings.FitsScreens(items,typedData?.Widgets,t=>journal.Get(t).Value)||
                    items.EnumerateArray().Any(item=>item.TryGetProperty("screens",out var links)&&
                        links.EnumerateObject().Any(p=>display==null||!display.Targets.Contains(p.Name)&&
                            !settings.Resolutions.EnumerateArray().Any(old=>old.GetProperty("width").GetInt32()==item.GetProperty("width").GetInt32()&&
                                old.GetProperty("height").GetInt32()==item.GetProperty("height").GetInt32()&&
                                old.TryGetProperty("screens",out var saved)&&saved.TryGetProperty(p.Name,out var existing)&&
                                existing.GetString()==p.Value.GetString()))))
                    return Results.BadRequest(new{error="승인된 화면·플랫폼과 중복되지 않는 크기를 확인하세요."});
                if(JsonElement.DeepEquals(items,settings.Resolutions))return Results.Conflict(new{error="변경된 해상도가 없습니다."});
                try
                {
                    journal.Commit(Guid.NewGuid(),ProjectConfiguration.ResolutionAuthor,[new(settings.ResolutionTarget,version,items)]);
                }
                catch(Exception e) when(e is IOException or UnauthorizedAccessException)
                {foreach(var pending in proposals.Values.ToArray())Cancel(pending);throw;}
            }
            return Results.Json(new{revision=journal.Revision,version=settings.ResolutionVersion(journal),
                items=settings.Resolutions,display=DisplaySettings(),canUndo=settings.PreviousResolutions!=null});
        }
    }
}
