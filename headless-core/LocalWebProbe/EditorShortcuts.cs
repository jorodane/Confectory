using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Confectory.Core;

// Desktop Home gets a fresh loopback port on every launch. Keep only the
// paired owner's command bindings across launches, outside the project.
internal sealed partial class LocalProjectHome
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ShortcutRequest(Dictionary<string,string?>? Bindings=null);

    IResult Shortcuts(HttpContext context,ShortcutRequest request)
    {
        if(ownerWindow==null||LocalLanTransport.IsPeer(context)||launchProject is not {} id||
            !slots.TryGetValue(id,out var slot)||!slot.Unlocked||slot.Project.CollaborationOwnerHash is not {} owner)
            return Results.StatusCode(403);
        static bool Shape(Dictionary<string,string?> bindings)=>bindings.Count<=10&&bindings.All(pair=>
            pair.Key=="chatSendMode"?pair.Value is "enter" or "mod-enter":
            pair.Key is ("settings.open" or "edit.find" or "edit.duplicate" or "edit.save" or "edit.undo" or
                "edit.redo" or "yogi.open" or "project.run" or "augment.open")&&
            (pair.Value==null||pair.Value.Length<=64&&Regex.IsMatch(pair.Value,
                @"\A(?:Mod\+)?(?:Alt\+)?(?:Shift\+)?(?:Key[A-Z]|Digit[0-9]|F(?:[1-9]|1[0-2])|Comma|Period|Slash|Semicolon|Quote|BracketLeft|BracketRight|Backslash|Minus|Equal|Backquote|Space|Enter)\z")));
        if(request.Bindings is {} data&&!Shape(data))return Results.BadRequest();
        var root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,Environment.SpecialFolderOption.Create);
        if(!Path.IsPathFullyQualified(root))return Results.Conflict();
        var dir=Path.Combine(root,"Confectory","Shortcuts");
        var path=Path.Combine(dir,JsonData.Digest(new{owner})+".json");
        if(request.Bindings==null&&!Directory.Exists(dir))return Results.Json(new{});
        if(OperatingSystem.IsWindows())Directory.CreateDirectory(dir);
        else Directory.CreateDirectory(dir,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
        if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))return Results.Conflict();
        if(request.Bindings is {} keys)
        {
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                    JsonSerializer.Serialize(file,keys);
                File.Move(temp,path,true);
            }
            finally{File.Delete(temp);}
            return Results.Json(new{});
        }
        if(!File.Exists(path))return Results.Json(new{});
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return Results.Conflict();
        using var input=File.OpenRead(path);
        try
        {
            if(input.Length<=4096&&JsonSerializer.Deserialize<Dictionary<string,string?>>(input) is {} saved&&Shape(saved))
                return Results.Json(new{bindings=saved});
        }
        catch(JsonException){}
        return Results.Conflict();
    }
}
