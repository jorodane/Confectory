using Confectory.Headless.Legacy;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

// Relocatable, framework-dependent output of the existing .NET target.
// Resource rows use the existing WebUI file descriptor grammar. They are
// inert bytes unless an explicitly authored consumer selects them.
internal static class LocalRuntimePackage
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    // Same inert, path-bounded descriptor for native Build/Run and export.
    internal static Dictionary<string,byte[]> ResourceFiles(ManagedResourceLedger.ExportCopy resources)
    {
        if(resources.Revision<0||resources.Files is not {Length:<=ManagedResourceLedger.CountLimit})throw new InvalidDataException("Bounded confirmed resource snapshot required");
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var rows=new JsonObject();int resourceBytes=0;
        foreach(var asset in resources.Files)
        {
            if(asset is null||!ManagedResourceLedger.ValidRequest(new("",0,Guid.NewGuid().ToString("N"),asset.Item,asset.Parent))||
                (resourceBytes+=asset.Item.Size)>ManagedResourceLedger.TotalLimit)throw new InvalidDataException("Confirmed resource identity or byte budget differs");
            string id=asset.Item.Id,path="assets/"+id;
            var bytes=Convert.FromBase64String(asset.Item.Data.Replace('-','+').Replace('_','/'));
            if(bytes.Length!=asset.Item.Size||Hash(bytes)!=asset.Item.Hash)throw new InvalidDataException("Confirmed resource bytes differ");
            files.Add(path,bytes);
            // MIME is deliberately data-only: a copied file does not gain
            // authority to become an HTML entry, script or renderer.
            rows.Add(path,new JsonObject{["file"]=path,["mime"]="application/octet-stream",["size"]=bytes.Length,["sha256"]=asset.Item.Hash});
        }
        files.Add("web-resources.json",JsonSerializer.SerializeToUtf8Bytes(rows,Web));
        return files;
    }
    internal static void Attach(string reconstruction,JsonObject report,ManagedResourceLedger.ExportCopy resources)
    {
        string root=Path.GetFullPath(report["output"]!.GetValue<string>());
        string relative=Path.GetRelativePath(reconstruction,root);
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||
            new DirectoryInfo(root).LinkTarget is not null||report["mode"]?.GetValue<string>()!="final")
            throw new InvalidDataException("Native build output differs");
        // Fresh private reconstruction; never overwrite a target artifact.
        var files=ResourceFiles(resources);
        string assets=Path.Combine(root,"assets");
        if(Directory.Exists(assets)||File.Exists(assets)||File.Exists(Path.Combine(root,"web-resources.json")))
            throw new IOException("Native resource destination is not fresh");
        if(files.Count>1)Directory.CreateDirectory(assets);
        foreach(var pair in files)
        {
            using var stream=new FileStream(Path.Combine(root,pair.Key),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            stream.Write(pair.Value);stream.Flush(true);
        }
        foreach(var pair in files)
        {
            string path=Path.Combine(root,pair.Key);
            if(new FileInfo(path).LinkTarget is not null||!File.ReadAllBytes(path).AsSpan().SequenceEqual(pair.Value))
                throw new IOException("Attached native resource bytes differ");
        }
    }
    internal static void Write(string destination,string reconstruction,JsonObject report,long revision,string target,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval)
    {
        LocalEditorPackage.RequireFresh(destination,reconstruction);
        string output=Path.GetFullPath(report["output"]!.GetValue<string>());
        string relative=Path.GetRelativePath(reconstruction,output);
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||
            new DirectoryInfo(output).LinkTarget is not null||report["mode"]?.GetValue<string>()!="final"||report["target"]?.GetValue<string>()!=target)
            throw new InvalidDataException("Native build output differs");
        bool launcher=target=="linux";
        string application=Path.Combine(output,"Confectory.App.dll"),catalog=Path.Combine(output,"public-linkage.json");
        var run=report["run"]!.AsArray().Select(node=>node!.GetValue<string>()).ToArray();
        if(report["publicCatalog"]!.GetValue<string>()!=catalog||
            (launcher?!run.SequenceEqual(new[]{Path.Combine(output,"run")}):run.Length!=2||run[1]!=application))
            throw new InvalidDataException("Native runtime entry differs");
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        long total=0;
        foreach(string file in Directory.EnumerateFiles(output))
        {
            string name=Path.GetFileName(file);
            if(!(name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||name is "Confectory.App.runtimeconfig.json" or "public-linkage.json" or "connection-preview-v1.json"||launcher&&name=="run"))continue;
            var info=new FileInfo(file);
            if(!DeclarationInventory.WindowsComponent(name)||info.LinkTarget is not null||info.Length>32*1024*1024||
                (total+=info.Length)>128*1024*1024||files.Count>=128)throw new InvalidDataException("Native runtime output budget or path differs");
            files.Add(name,File.ReadAllBytes(file));
        }
        if(!files.ContainsKey("Confectory.App.dll")||!files.ContainsKey("Confectory.App.runtimeconfig.json")||!files.ContainsKey("public-linkage.json")||
            launcher&&!files.ContainsKey("run"))throw new InvalidDataException("Native runtime output incomplete");
        foreach(var pair in ResourceFiles(resources))files.Add(pair.Key,pair.Value);
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new{format="confectory-native-runtime-package-v1",revision,resourceRevision=resources.Revision,
            target,approval,sourceApproval,entry=launcher?new[]{"./run"}:new[]{"dotnet","Confectory.App.dll"},runtime=".NET 10",compiled=true,executed=false,
            files=files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{path=pair.Key,size=pair.Value.Length,sha256=Hash(pair.Value)}).ToArray()},Web);
        files.Add("runtime-package.json",receipt);
        LocalEditorPackage.Publish(destination,files,launcher);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Path.GetFullPath(destination),digest=Hash(receipt),revision,resourceRevision=resources.Revision,target,approval,sourceApproval,compiled=true,executed=false},Web));
    }
}
