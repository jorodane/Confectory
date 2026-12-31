using Confectory.Core;
using System.Text.Json;
using System.Text.Json.Nodes;

// Existing Android exporter produces managed assemblies and native app
// source; no package signing, Android SDK execution or device access.
internal static class LocalAndroidRuntimePackage
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static void Write(string destination,string reconstruction,string stage,string stdout,Registry registry,long revision,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval,RigAssetCatalog.PictureRef[] pictures,RigAssetCatalog.PictureRef[] meshes)
    {
        LocalEditorPackage.RequireFresh(destination,reconstruction);
        var reply=JsonNode.Parse(stdout)??throw new InvalidDataException("Missing Android exporter receipt");
        if(reply["output"]?.GetValue<string>()!=stage||reply["managedCompiled"]?.GetValue<bool>()!=true||
            reply["androidAppCompiled"]?.GetValue<bool>()!=false||reply["apkProduced"]?.GetValue<bool>()!=false)
            throw new InvalidDataException("Exact Android source-only export receipt required");
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        long total=0;int directories=0;
        void Read(string directory)
        {
            if(++directories>64||new DirectoryInfo(directory).LinkTarget is not null||
                (File.GetAttributes(directory)&FileAttributes.ReparsePoint)!=0)throw new IOException("Android export directory differs");
            foreach(string path in Directory.EnumerateFiles(directory))
            {
                var info=new FileInfo(path);
                if(info.LinkTarget is not null||(info.Attributes&FileAttributes.ReparsePoint)!=0||info.Length>64*1024*1024||
                    (total+=info.Length)>256*1024*1024||files.Count>=2048)throw new IOException("Android export byte or identity budget differs");
                string key=Path.GetRelativePath(stage,path).Replace('\\','/');
                if(key.EndsWith(".apk",StringComparison.OrdinalIgnoreCase)||key.EndsWith(".aab",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Source export must not contain an Android package");
                files.Add(key,File.ReadAllBytes(path));
            }
            foreach(string child in Directory.EnumerateDirectories(directory))Read(child);
        }
        Read(stage);
        if(!files.TryGetValue("export-report.json",out var reportBytes)||!files.ContainsKey("Confectory.Android.csproj")||
            !files.ContainsKey("Generated/PackEntry.cs")||!files.ContainsKey("AndroidManifest.xml")||!files.ContainsKey("public-linkage.json")||
            !files.Keys.Any(key=>key.StartsWith("Managed/",StringComparison.Ordinal)&&key.EndsWith(".dll",StringComparison.Ordinal)))
            throw new InvalidDataException("Actual Android source and managed output required");
        var report=JsonNode.Parse(reportBytes)??throw new InvalidDataException("Missing Android source report");
        if(report["kind"]?.GetValue<string>()!="android-source-export"||report["project"]?.GetValue<string>()!=registry.Project.Namespace||
            report["entry"]?.GetValue<string>()!=registry.Project.Entry||report["managedCompiled"]?.GetValue<bool>()!=true||
            report["androidAppCompiled"]?.GetValue<bool>()!=false||report["apkProduced"]?.GetValue<bool>()!=false)
            throw new InvalidDataException("Android source report differs from confirmed entry");
        var catalog=JsonNode.Parse(files["public-linkage.json"])!;
        if(catalog["project"]?.ToString()!=registry.Project.Namespace||catalog["entry"]?.ToString()!=registry.Project.Entry||
            catalog["target"]?.ToString()!="android")throw new InvalidDataException("Android resource project differs");
        var selected=new List<ManagedResourceLedger.FileCopy>();
        foreach(var reference in AndroidLinkedAssets.References(catalog))
        {
            // Both the confirmed semantic index and this target's actual
            // linked catalog must independently name the same identity.
            var admitted=reference.Kind=="mesh"?meshes:pictures;
            if(!admitted.Contains(new(reference.Id,reference.Hash))||
                resources.Files.SingleOrDefault(file=>file.Item.Id==reference.Id) is not {} file||
                file.Item.Hash!=reference.Hash||reference.Kind=="mesh"&&
                (file.Item.Size is <1 or >131072||!file.Item.Name.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Exact approved Android asset reference required");
            selected.Add(file);
        }
        var projection=LocalRuntimePackage.ResourceFiles(new(resources.Revision,[],selected.ToArray()));
        files.Add(AndroidLinkedAssets.Manifest,projection["project-resources.json"]);
        foreach(var file in selected)files.Add(AndroidLinkedAssets.Prefix+file.Item.Id,projection["assets/"+file.Item.Id]);
        string items=AndroidLinkedAssets.Items(catalog,resources.Revision,files);
        const string project="Confectory.Android.csproj";
        string xml=System.Text.Encoding.UTF8.GetString(files[project]);
        files[project]=System.Text.Encoding.UTF8.GetBytes(xml.Replace("</Project>","<ItemGroup>"+items+"</ItemGroup></Project>",StringComparison.Ordinal));
        if(files.Count>2048||files.Values.Sum(data=>data.LongLength)>256L*1024*1024)throw new InvalidDataException("Android export budget exceeded");
        byte[] receipt=JsonSerializer.SerializeToUtf8Bytes(new{format="confectory-android-source-package-v1",revision,resourceRevision=resources.Revision,
            target="android",approval,sourceApproval,compiled=true,managedCompiled=true,androidAppCompiled=false,apkProduced=false,executed=false,
            files=files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{path=pair.Key,size=pair.Value.Length,sha256=JsonData.HashBytes(pair.Value)}).ToArray()},Web);
        files.Add("runtime-package.json",receipt);
        LocalEditorPackage.Publish(destination,files);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Path.GetFullPath(destination),digest=JsonData.HashBytes(receipt),revision,
            resourceRevision=resources.Revision,target="android",approval,sourceApproval,compiled=true,managedCompiled=true,androidAppCompiled=false,apkProduced=false,executed=false},Web));
    }
}
