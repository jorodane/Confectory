using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

// Relocatable, framework-dependent output of the existing .NET target.
// Resource rows use the existing WebUI file descriptor grammar. They are
// inert bytes unless an explicitly authored consumer selects them.
internal static class LocalRuntimePackage
{
    internal sealed record PlayerRequest(string[] Actions,string? LinuxName);
    internal sealed record Player(WidgetLayouts.InputMap Map,string? LinuxName);
    const string LinuxHost="Desktop.linux-x64.apphost";
    internal static bool LinuxHostAvailable=>OperatingSystem.IsLinux()&&
        typeof(LocalRuntimePackage).Assembly.GetManifestResourceInfo(LinuxHost)!=null;
    internal static bool ValidLauncherName(string name)=>name.Length is >0 and <=80&&name==name.Trim()&&
        name[0] is not ('.' or '-')&&DeclarationInventory.WindowsComponent(name)&&
        !name.Any(c=>c is '/' or '\\'||char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)&&
        System.Text.Encoding.UTF8.GetByteCount(name)<=200&&
        !System.Text.RegularExpressions.Regex.IsMatch(name,@"^(run|player|assets|dotnet)$|\.(dll|exe|appimage|apk|aab|pdb|json|so|sh)$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
    // Same inert, path-bounded descriptor for native Build/Run and export.
    internal static Dictionary<string,byte[]> ResourceFiles(ManagedResourceLedger.ExportCopy resources)
    {
        if(resources.Revision<0||resources.Files is not {Length:<=ManagedResourceLedger.CountLimit})throw new InvalidDataException("Bounded confirmed resource snapshot required");
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var rows=new JsonObject();var typed=new JsonArray();int resourceBytes=0;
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
            // The legacy storage provider defines resource kinds as metadata,
            // not a decoder guarantee. Keep WebUI inert MIME unchanged.
            typed.Add(new JsonObject{["id"]=id,["name"]=asset.Name,["originalName"]=asset.Item.Name,["type"]=asset.Item.Type,["kind"]=LegacyResourceSnapshot.Kind(asset.Item.Name,asset.Item.Type),
                ["size"]=bytes.Length,["hash"]=asset.Item.Hash});
        }
        files.Add("web-resources.json",JsonSerializer.SerializeToUtf8Bytes(rows,Web));
        byte[] descriptor=JsonSerializer.SerializeToUtf8Bytes(new{schemaVersion=1,revision=resources.Revision,resources=typed},Web);
        if(descriptor.Length>262144)throw new InvalidDataException("Native typed resource descriptor budget exceeded");
        files.Add("project-resources.json",descriptor);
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
        if(Directory.Exists(assets)||File.Exists(assets)||File.Exists(Path.Combine(root,"web-resources.json"))||File.Exists(Path.Combine(root,"project-resources.json")))
            throw new IOException("Native resource destination is not fresh");
        if(resources.Files.Length>0)Directory.CreateDirectory(assets);
        foreach(var pair in files)
        {
            using var stream=new FileStream(LocalEditorPackage.NativePath(root,pair.Key),FileMode.CreateNew,FileAccess.Write,FileShare.None);
            stream.Write(pair.Value);stream.Flush(true);
        }
        foreach(var pair in files)
        {
            string path=LocalEditorPackage.NativePath(root,pair.Key);
            if(new FileInfo(path).LinkTarget is not null||!File.ReadAllBytes(path).AsSpan().SequenceEqual(pair.Value))
                throw new IOException("Attached native resource bytes differ");
        }
    }
    internal static bool NativeFileName(string name,bool launcher)=>name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase)||
        name is "Confectory.App.runtimeconfig.json" or "public-linkage.json" or "connection-preview-v1.json"||launcher&&name=="run";
    internal static Dictionary<string,byte[]> NativeFiles(string reconstruction,JsonObject report,string target,bool development=false)
    {
        string output=Path.GetFullPath(report["output"]!.GetValue<string>());
        string relative=Path.GetRelativePath(reconstruction,output);
        if(Path.IsPathRooted(relative)||relative==".."||relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal)||
            new DirectoryInfo(output).LinkTarget is not null||report["mode"]?.GetValue<string>()!=(development?"development":"final")||report["target"]?.GetValue<string>()!=target)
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
            if(!NativeFileName(name,launcher))continue;
            var info=new FileInfo(file);
            if(!DeclarationInventory.WindowsComponent(name)||info.LinkTarget is not null||info.Length>32*1024*1024||
                (total+=info.Length)>128*1024*1024||files.Count>=128)throw new InvalidDataException("Native runtime output budget or path differs");
            files.Add(name,File.ReadAllBytes(file));
        }
        if(!files.ContainsKey("Confectory.App.dll")||!files.ContainsKey("Confectory.App.runtimeconfig.json")||!files.ContainsKey("public-linkage.json")||
            launcher&&!files.ContainsKey("run"))throw new InvalidDataException("Native runtime output incomplete");
        if(report["artifactLayout"]?.ToString() is (Builder.FixedArtifactLayout or Builder.FixedDataLayout)&&
            (report["modsEnabled"]?.GetValue<bool>()!=false||files.Keys.Count(n=>n.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))!=1))
            throw new InvalidDataException("Expected one fixed application assembly without mods");
        return files;
    }
    internal static void Write(string destination,string reconstruction,JsonObject report,long revision,string target,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval,SceneExperiment.Plan? scenePlan=null,string? buildCacheDigest=null,Player? inputs=null)
    {
        LocalEditorPackage.RequireFresh(destination,reconstruction);
        var files=NativeFiles(reconstruction,report,target);
        Publish(destination,report,revision,target,resources,approval,sourceApproval,scenePlan,files,null,buildCacheDigest,inputs);
    }

    // For a linked desktop image, verify its inventory ONCE and publish
    // those bytes directly, never export the prior launch directory.
    internal static void ExportImage(string destination,string reconstruction,long revision,string target,
        ManagedResourceLedger.ExportCopy resources,string approval,string? sourceApproval,
        SceneExperiment.Cache cache,string basis,System.Diagnostics.Stopwatch clock,long readMs,long checkedMs,Player? inputs)
    {
        LocalEditorPackage.RequireFresh(destination,reconstruction);
        var files=SceneExperiment.Read(cache,basis,target);
        if(!files.ContainsKey("Confectory.App.dll")||!files.ContainsKey("Confectory.App.runtimeconfig.json")||
           !files.ContainsKey("public-linkage.json")||target=="linux"&&!files.ContainsKey("run"))
            throw new InvalidDataException("Incomplete native export");
        var report=new JsonObject {["artifactLayout"]=Builder.ArtifactLayout,["modsEnabled"]=false};
        Publish(destination,report,revision,target,resources,approval,sourceApproval,null,files,
            ()=>OverlayBuild.BuildCost.Measure(null,readMs,readMs,checkedMs,checkedMs,clock.ElapsedMilliseconds,true)
                with {Assets=resources.Files.Length,ExportFiles=files.Count},inputs:inputs);
    }

    static void Publish(string destination,JsonObject report,long revision,string target,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval,SceneExperiment.Plan? scenePlan,
        Dictionary<string,byte[]> files,Func<OverlayBuild.BuildCost>? cost,string? buildCacheDigest=null,Player? inputs=null)
    {
        bool launcher=target=="linux";
        foreach(var pair in ResourceFiles(resources))files.Add(pair.Key,pair.Value);
        if(scenePlan is not null)files.Add("experiment-plan.json",SceneExperiment.Bytes(scenePlan));
        var stats=report["statistics"];
        int Operations(string name)=>stats?["targetInvocations"]?[name]?.GetValue<int>()??0;
        var compilation=stats==null?null:new {contracts=Operations("compile-contract"),packs=Operations("compile-pack"),links=Operations("link"),reusedLinks=stats["reusedFinalLinks"]?.GetValue<int>()??0};
        string artifactLayout=report["artifactLayout"]?.GetValue<string>()??throw new InvalidDataException("Missing export layout");
        bool modsEnabled=report["modsEnabled"]?.GetValue<bool>()??throw new InvalidDataException("Missing export mod policy");
        if(inputs!=null)
        {
            if(target is not ("linux" or "windows")||modsEnabled||scenePlan!=null)
                throw new InvalidDataException("Desktop game export required");
            using var stream=typeof(LocalRuntimePackage).Assembly.GetManifestResourceStream("Desktop.Confectory.Player.dll")
                ??throw new InvalidDataException("Desktop player unavailable");
            using var player=new MemoryStream();stream.CopyTo(player);
            files.Add("player/Confectory.Player.dll",player.ToArray());
            files.Add("player/Confectory.Player.runtimeconfig.json",JsonSerializer.SerializeToUtf8Bytes(new{
                runtimeOptions=new{tfm="net10.0",framework=new{name="Microsoft.NETCore.App",version="10.0.0"}}}));
            if(inputs.LinuxName is {} name)
            {
                if(!launcher||!LinuxHostAvailable||!ValidLauncherName(name))
                    throw new InvalidDataException("Expected a supported Linux x64 launcher name");
                using var host=typeof(LocalRuntimePackage).Assembly.GetManifestResourceStream(LinuxHost)!;
                using var bytes=new MemoryStream();
                host.CopyTo(bytes);
                files.Add(name,bytes.ToArray());
            }
            if(launcher)files["run"]=System.Text.Encoding.UTF8.GetBytes("""
                #!/bin/sh
                exec "${CONFECTORY_DOTNET:-dotnet}" "$(dirname "$0")/player/Confectory.Player.dll" "$@"
                """+"\n");
        }
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new{format="confectory-native-runtime-package-v1",
            player=inputs==null?null:new{routes=inputs.Map.Routes,requires="SDL2",apphost=inputs.LinuxName==null?null:"linux-x64"},compilation,artifactLayout,modsEnabled,revision,resourceRevision=resources.Revision,
            target,approval,sourceApproval,entry=launcher?new[]{"./"+(inputs?.LinuxName??"run")}:new[]{"dotnet",inputs==null?"Confectory.App.dll":"player/Confectory.Player.dll"},runtime=".NET 10",compiled=true,executed=false,sceneDigest=scenePlan is null?null:JsonData.Digest(scenePlan),
            files=files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{path=pair.Key,size=pair.Value.Length,sha256=Hash(pair.Value)}).ToArray()},Web);
        files.Add("runtime-package.json",receipt);
        LocalEditorPackage.Publish(destination,files,launcher,inputs?.LinuxName);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Path.GetFullPath(destination),buildCacheDigest,codeKey=report["codeKey"],buildCost=cost?.Invoke(),digest=Hash(receipt),artifactLayout,modsEnabled,revision,resourceRevision=resources.Revision,target,approval,sourceApproval,compiled=true,executed=false,sceneDigest=scenePlan is null?null:JsonData.Digest(scenePlan)},Web));
    }
}
