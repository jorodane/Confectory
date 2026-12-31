using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// The approved comparison child owns a fresh OS process for each case.
// CompileTyped runs once in the approved snapshot; no case recompiles.
// The browser supplies neither these receipt files nor any paths.
internal static class ContextExperimentCase
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    sealed record Request([property:JsonRequired]string Manifest,[property:JsonRequired]string Workspace,
        [property:JsonRequired]TypedLegacyArtifact Artifact,[property:JsonRequired]JsonElement Arguments);
    internal sealed record Result(string Artifact,JsonElement Value,string Stdout,int ProcessId,string CaseDigest);
    // Parent-owned capability for one exact confirmed snapshot, never supplied by HTTP.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Cache([property:JsonRequired]string Store,[property:JsonRequired]string SnapshotDigest,
        [property:JsonRequired]string Manifest,[property:JsonRequired]string Workspace,[property:JsonRequired]TypedLegacyArtifact Artifact);
    internal static Cache Capture(string store,string snapshotDigest,string manifest,string workspace,TypedLegacyArtifact artifact)
    {
        string root=Root(store);
        var cache=new Cache(root,snapshotDigest,Path.GetRelativePath(root,manifest),Path.GetRelativePath(root,workspace),artifact);
        _=Paths(cache);return cache;
    }
    internal static (string Manifest,string Workspace) Paths(Cache cache)
    {
        string root=Root(cache.Store);
        return(Scoped(root,cache.Manifest,"confectory-reconstruction-"),Scoped(root,cache.Workspace,"context-work-"));
    }
    static bool Token(string value,string prefix)=>value.StartsWith(prefix,StringComparison.Ordinal)&&
        value.Length==prefix.Length+32&&value[prefix.Length..].All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static string Root(string store)
    {
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(store));
        if(!Token(Path.GetFileName(root),"confectory-home-snapshot-")||PackPaths.Resolve(root)!=root||!Directory.Exists(root))
            throw new InvalidDataException("Owned exact Home snapshot required");
        return root;
    }
    static string Record(string root,string label)
    {
        if(!Token(label,"a-")&&!Token(label,"b-"))throw new InvalidDataException("Exact comparison label required");
        return Path.Combine(root,"context-case-"+label+".json");
    }
    static string Scoped(string root,string relative,string prefix)
    {
        if(Path.IsPathRooted(relative))throw new InvalidDataException("Relative owned comparison path required");
        var parts=relative.Split(Path.DirectorySeparatorChar);
        if(parts.Length==0||!Token(parts[0],prefix)||parts.Any(p=>p is "" or "." or ".."))
            throw new InvalidDataException("Owned comparison path differs");
        string path=Path.GetFullPath(Path.Combine(root,relative));
        if(Path.GetRelativePath(root,path)!=relative||PackPaths.Resolve(path)!=path)
            throw new InvalidDataException("Comparison path escaped or linked");
        return path;
    }
    internal static Result Execute(string store,string label,string manifest,string workspace,TypedLegacyArtifact artifact,JsonElement arguments)
    {
        if(label is not ("a" or "b"))throw new InvalidDataException("Exact comparison case required");
        label+="-"+Guid.NewGuid().ToString("N");
        string root=Root(store),record=Record(root,label);
        var request=new Request(Path.GetRelativePath(root,manifest),Path.GetRelativePath(root,workspace),artifact,arguments);
        _=Scoped(root,request.Manifest,"confectory-reconstruction-");_=Scoped(root,request.Workspace,"context-work-");
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(request,Web);
        if(bytes.Length>65536)throw new InvalidDataException("Bounded comparison case required");
        using(var file=new FileStream(record,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes);file.Flush(true);}
        string digest=JsonData.HashBytes(bytes);
        var result=Processes.Run([Processes.DotNet(),typeof(ContextExperimentCase).Assembly.Location,"--execute-home-comparison-case",root,label,digest],timeoutSeconds:60);
        if(result.ExitCode!=0)throw new InvalidOperationException("Approved comparison case "+label+" failed: "+result.Stderr);
        var receipt=JsonSerializer.Deserialize<Result>(result.Stdout,Web)??throw new InvalidDataException("Missing comparison case receipt");
        if(receipt.Artifact!=artifact.Id||receipt.CaseDigest!=digest||receipt.ProcessId<=0||receipt.ProcessId==Environment.ProcessId)
            throw new InvalidDataException("Exact independent case receipt required");
        // Successful owned child has exited; its exact bounded receipt is now in the parent result.
        File.Delete(record);
        return receipt;
    }
    internal static void Run(string store,string label,string digest)
    {
        string root=Root(store),record=Record(root,label);
        if(PackPaths.Resolve(record)!=record||new FileInfo(record).Length>65536)
            throw new InvalidDataException("Exact bounded comparison case record required");
        byte[] bytes=File.ReadAllBytes(record);
        if(JsonData.HashBytes(bytes)!=digest)throw new InvalidDataException("Exact comparison case receipt differs");
        var request=JsonSerializer.Deserialize<Request>(bytes,Web)??throw new InvalidDataException("Comparison case required");
        string manifest=Scoped(root,request.Manifest,"confectory-reconstruction-"),workspace=Scoped(root,request.Workspace,"context-work-");
        if(!File.Exists(manifest)||!File.Exists(Path.Combine(workspace,"legacy-overlay.json")))
            throw new InvalidDataException("Approved reconstruction and successful compilation required");
        using var legacy=new LegacyWorkspace(manifest,workspace);
        var original=Console.Out;using var captured=new StringWriter();
        TypedLegacyResult result;
        try{Console.SetOut(captured);result=legacy.RunTyped(request.Artifact.Id,request.Arguments,request.Artifact);}
        finally{Console.SetOut(original);}
        string output=captured.ToString();if(output.Length>32768)output=output[..32768]+"\n[output truncated]";
        Console.WriteLine(JsonSerializer.Serialize(new Result(result.ArtifactId,result.Value,output,Environment.ProcessId,digest),Web));
    }
}
