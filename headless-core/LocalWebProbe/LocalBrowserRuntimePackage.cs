using System.Text.Json;
using System.Text.Json.Nodes;

// Independent static bundle from the original BrowserWasm Builder, never
// execute the tool's HTTP launcher or publish to an external service.
internal static class LocalBrowserRuntimePackage
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static void Write(string destination,string reconstruction,JsonObject report,long revision,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval)
    {
        LocalEditorPackage.RequireFresh(destination,reconstruction);
        string output=Path.GetFullPath(report["output"]!.GetValue<string>());
        string relative=Path.GetRelativePath(reconstruction,output);
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||
            report["mode"]?.GetValue<string>()!="final"||report["target"]?.GetValue<string>()!="browser")
            throw new InvalidDataException("Browser build output differs");
        string site=Path.Combine(output,"site");
        if(report["publicCatalog"]?.GetValue<string>()!=Path.Combine(site,"public-linkage.json"))
            throw new InvalidDataException("Browser public catalog differs");
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        long total=0;int directories=0;
        void Read(string directory)
        {
            if(++directories>64||new DirectoryInfo(directory).LinkTarget is not null||
                (File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)throw new IOException("Browser output directory differs");
            foreach(string path in Directory.EnumerateFiles(directory))
            {
                var info=new FileInfo(path);
                if(info.LinkTarget is not null||(info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length>64*1024*1024||
                    (total+=info.Length)>256*1024*1024||files.Count>=2048)throw new IOException("Browser output budget or identity differs");
                string key=Path.GetRelativePath(site,path).Replace('\\','/');
                files.Add(key,File.ReadAllBytes(path));
            }
            foreach(string child in Directory.EnumerateDirectories(directory))Read(child);
        }
        Read(site);
        if(!files.ContainsKey("index.html")||!files.ContainsKey("app.js")||!files.ContainsKey("_framework/dotnet.js")||
            !files.ContainsKey("public-linkage.json")||!files.Keys.Any(key=>key.EndsWith(".wasm",StringComparison.Ordinal)))
            throw new InvalidDataException("Actual independent BrowserWasm output required");
        foreach(var pair in LocalRuntimePackage.ResourceFiles(resources))files.Add(pair.Key,pair.Value);
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new{format="confectory-browser-runtime-package-v1",revision,resourceRevision=resources.Revision,target="browser",
            approval,sourceApproval,entry="index.html",runtime="browser-wasm",compiled=true,executed=false,backendRequired=false,
            files=files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{path=pair.Key,size=pair.Value.Length,sha256=Confectory.Core.JsonData.HashBytes(pair.Value)}).ToArray()},Web);
        files.Add("runtime-package.json",receipt);
        LocalEditorPackage.Publish(destination,files);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Path.GetFullPath(destination),digest=Confectory.Core.JsonData.HashBytes(receipt),revision,
            resourceRevision=resources.Revision,target="browser",approval,sourceApproval,compiled=true,executed=false},Web));
    }
}
