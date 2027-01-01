using System.Text.Json;

// The same bounded FBX reader serves local and managed sources. In this
// mode it never opens the mesh arrays or follows external filenames.
internal static class FbxSkeleton
{
    internal const int LocalBytes=64*1024*1024;
    internal const int McpBytes=4*1024*1024;
    internal const int McpChars=((McpBytes+2)/3)*4;
    internal static object Extract(byte[] bytes,int jointLimit)
    {
        try{
            var result=JsonSerializer.Deserialize<JsonElement>(NativeRigAssetPolicy.ReadFbx(bytes,jointLimit,null,null,null,null));
            var joints=result.GetProperty("joints");
            var transforms=joints.EnumerateArray().ToDictionary(j=>j.GetProperty("id").GetString()!,j=>j.GetProperty("bind"));
            var poses=new[]{"Start","End"}.Select(id=>new{id,transforms});
            var action=new{id="Bind",meaning="Bind",keyPoses=poses,deltas=new[]{new{from="Start",to="End",duration=1,easing=new[]{0,0,1,1}}}};
            var rig=JsonSerializer.Serialize(new{schemaVersion=1,id="Rig",joints,actions=new[]{action}});
            if(rig.Length>RigAssetCatalog.MaxRigDocument)throw new InvalidDataException("두 자세를 포함한 뼈대 문서가 팩 크기 한도를 넘습니다.");
            NativeRigAssetPolicy.Rig("evaluate",rig,"""{"action":"Bind","time":0,"loop":false}""");
            return result;
        }catch(ArgumentException e){throw new InvalidDataException(e.Message,e);}
    }
}
