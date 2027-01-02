using System.Text.Json;
using System.Text.Json.Serialization;

// Private presentation preferences, outside project stores and execution
// snapshots. Only the authenticated Home or its isolated Play host opens
// this file. Neither the browser nor the game chooses a filesystem path.
internal static class RunPresets
{
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Request(string Action,string? Project=null,string? Id=null,string? Name=null,int Width=0,int Height=0);
    sealed record Size(string Id,string Name,int Width,int Height);
    static bool Valid(string? name,int width,int height)=>name is {Length:>0 and <=40}&&name==name.Trim()&&
        !name.Any(char.IsControl)&&width is >=240 and <=8192&&height is >=240 and <=8192&&width*height<=8847360;

    internal static IResult Access(string? scope,Request request)
    {
        if(scope is not {Length:64}||!scope.All(Uri.IsHexDigit))return Results.StatusCode(403);
        var root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if(!Path.IsPathFullyQualified(root))return Unavailable();
        try
        {
            var dir=Path.Combine(root,"Confectory","RunPresets");
            if(OperatingSystem.IsWindows())Directory.CreateDirectory(dir);
            else Directory.CreateDirectory(dir,UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute);
            if(File.GetAttributes(dir).HasFlag(FileAttributes.ReparsePoint))return Unavailable();
            var path=Path.Combine(dir,scope+".json");
            // Independent preview and Play processes may edit the same list.
            // Re-read under an exclusive lock and apply just the requested edit.
            using var lease=new FileStream(path+".lock",FileMode.OpenOrCreate,FileAccess.Write,FileShare.None);
            List<Size> items=[];
            if(File.Exists(path))
            {
                if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return Unavailable();
                using var input=File.OpenRead(path);
                if(input.Length>131072||JsonSerializer.Deserialize<List<Size>>(input) is not {} saved||
                    saved.Count>256||saved.Any(s=>s==null||!Guid.TryParseExact(s.Id,"N",out _)||!Valid(s.Name,s.Width,s.Height))||
                    saved.DistinctBy(s=>s.Id).Count()!=saved.Count||
                    saved.DistinctBy(s=>s.Name,StringComparer.OrdinalIgnoreCase).Count()!=saved.Count)return Unavailable();
                items=saved;
            }
            string? selected=null;
            if(request.Action=="list")return Results.Json(new{items});
            if(request.Action=="add")
            {
                var name=request.Name?.Trim();
                if(!Valid(name,request.Width,request.Height))return Results.BadRequest(new{error="이름과 해상도 범위를 확인하세요."});
                var present=items.Find(s=>string.Equals(s.Name,name,StringComparison.OrdinalIgnoreCase));
                if(present!=null)
                {
                    if(request.Width!=present.Width||request.Height!=present.Height)
                        return Results.Conflict(new{error="같은 이름의 해상도가 있습니다. 다른 이름을 입력해 주십시오."});
                    return Results.Json(new{items,selected=present.Id});
                }
                if(items.Count>=256)return Results.Conflict(new{error="등록한 해상도가 256개입니다. 사용하지 않는 항목을 먼저 삭제하세요."});
                selected=Guid.NewGuid().ToString("N");
                items.Add(new(selected,name!,request.Width,request.Height));
            }
            else if(request.Action=="delete")
            {
                if(items.RemoveAll(s=>s.Id==request.Id)==0)return Results.Json(new{items});
            }
            else return Results.BadRequest();
            var temp=path+"."+Guid.NewGuid().ToString("N");
            try
            {
                using(var file=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    JsonSerializer.Serialize(file,items);
                    file.Flush(true);
                }
                File.Move(temp,path,true);
            }
            finally{File.Delete(temp);}
            return Results.Json(new{items,selected});
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException){return Unavailable();}
    }
    static IResult Unavailable()=>Results.Conflict(new{error="개인 해상도 목록을 열 수 없습니다."});
}
