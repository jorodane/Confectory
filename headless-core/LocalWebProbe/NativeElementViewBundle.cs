using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Explicit precompile of the repository-owned original ElementView pack
// with a browser-local read projection adapter. No project source or
// browser-provided executable can enter this boundary.
internal static class NativeElementViewBundle
{
    const string Prefix="NativeElementView.",Receipt="element-view-bundle.json",Format="confectory-element-view-browser-v3";
    const int MaxFiles=1024,MaxFile=32*1024*1024,MaxTotal=128*1024*1024;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    sealed record FileRow(string Path,int Size,string Sha256);
    sealed record Bundle(string Format,string Fingerprint,FileRow[] Files);
    sealed record Resource(byte[] Bytes,string Mime);
    sealed record ApprovedBundle(string Digest,Dictionary<string,Resource> Files);
    static Assembly Assembly=>typeof(NativeElementViewBundle).Assembly;
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static bool Hex(string? value)=>value is {Length:64}&&value.All(c=>c is >= 'a' and <= 'f' or >= '0' and <= '9');
    static bool Relative(string? path)=>path is {Length:>0 and <=512}&&!path.Contains('\\')&&
        path.Split('/').All(part=>part is not ("" or "." or "..")&&DeclarationInventory.WindowsComponent(part));
    static Dictionary<string,byte[]> Inputs()
    {
        var result=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        foreach(string name in Assembly.GetManifestResourceNames())
        {
            string? pack=new[]{"edit-workspace","schema-editing","file-stream","change-set","save"}.FirstOrDefault(item=>name.StartsWith("Supervision."+item+".",StringComparison.Ordinal));
            if(!name.StartsWith(Prefix,StringComparison.Ordinal)&&pack is null)continue;
            string path=(pack is null?name[Prefix.Length..]:"packs/"+pack+"/"+name[("Supervision."+pack+".").Length..]).Replace('\\','/');
            if(!Relative(path))throw new InvalidDataException("Fixed View input path differs");
            using var stream=Assembly.GetManifestResourceStream(name)!;using var memory=new MemoryStream();stream.CopyTo(memory);
            // These are all fixed repository-owned text inputs. Compile
            // canonical strict UTF-8/LF bytes so a CRLF checkout does not
            // create a different browser artifact contract. This is not
            // normalization of user source or of a compiled binary.
            string text=new UTF8Encoding(false,true).GetString(memory.ToArray()).Replace("\r\n","\n",StringComparison.Ordinal);
            if(text.StartsWith('\uFEFF')||text.Contains('\r')||text.Contains('\0'))throw new InvalidDataException("Fixed View source encoding differs");
            result.Add(path,Encoding.UTF8.GetBytes(text));
        }
        if(!result.ContainsKey("client/project.cpack")||!result.ContainsKey("packs/element-view/Create.csbody")||
            !result.ContainsKey("packs/base-ui/Grid.csbody")||!result.ContainsKey("packs/base-ui/Stack.csbody")||!result.ContainsKey("packs/instant-table/SnapshotVersioned.csbody"))throw new InvalidDataException("Fixed ElementView inputs missing");
        return result;
    }
    static string Fingerprint()=>Hash(Encoding.UTF8.GetBytes(string.Join("\n",Inputs().OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>pair.Key+":"+Hash(pair.Value)))));
    static byte[] Read(string root,string relative,int limit)
    {
        if(!Relative(relative)||!Directory.Exists(root))throw new InvalidDataException("View resource path differs");
        string path=root;
        if(new DirectoryInfo(path).LinkTarget is not null||File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("View root link refused");
        foreach(string part in relative.Split('/'))
        {
            path=Path.Combine(path,part);
            if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))throw new IOException("View resource link refused");
        }
        var info=new FileInfo(path);if(info.LinkTarget is not null||info.Length<1||info.Length>limit)throw new IOException("View resource size or identity differs");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length!=info.Length)throw new IOException("View resource size changed");
        var bytes=new byte[checked((int)file.Length)];file.ReadExactly(bytes);
        if(file.ReadByte()!=-1)throw new IOException("View resource changed");
        return bytes;
    }
    static string Mime(string path)=>Path.GetExtension(path) switch{".js"=>"text/javascript",".json"=>"application/json",".wasm"=>"application/wasm",".html"=>"text/html",".css"=>"text/css",_=>"application/octet-stream"};
    static Dictionary<string,Resource> Verify(string root,string digest)
    {
        if(!Path.IsPathFullyQualified(root)||!Hex(digest))throw new InvalidDataException("Exact approved renderer digest required");
        byte[] receipt=Read(root,Receipt,512*1024);
        if(Hash(receipt)!=digest)throw new InvalidDataException("ElementView approval digest differs");
        var manifest=JsonSerializer.Deserialize<Bundle>(receipt,Web)??throw new InvalidDataException("ElementView receipt required");
        if(manifest.Format!=Format||manifest.Fingerprint!=Fingerprint()||manifest.Files is not {Length:>0 and <=MaxFiles})
            throw new InvalidDataException("ElementView contract or version differs");
        var files=new Dictionary<string,Resource>(StringComparer.Ordinal);long total=0;
        foreach(var row in manifest.Files)
        {
            if(row is null||!Relative(row.Path)||row.Path==Receipt||row.Size is <1 or >MaxFile||!Hex(row.Sha256)||(total+=row.Size)>MaxTotal)
                throw new InvalidDataException("ElementView resource manifest differs");
            byte[] bytes=Read(root,row.Path,MaxFile);
            if(bytes.Length!=row.Size||Hash(bytes)!=row.Sha256)throw new InvalidDataException("ElementView resource bytes differ");
            files.Add(row.Path,new(bytes,Mime(row.Path)));
        }
        if(!files.ContainsKey("app.js")||!files.ContainsKey("_framework/dotnet.js")||!files.Keys.Any(path=>path.EndsWith(".wasm",StringComparison.Ordinal)))
            throw new InvalidDataException("Actual browser runtime bundle required");
        return files;
    }
    static readonly Lazy<ApprovedBundle?> admitted=new(()=>
    {
        try
        {
            string? root=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE"),digest=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST");
            return root is null||digest is null?null:new(digest,Verify(root,digest));
        }
        catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException){return null;}
    });
    internal static bool Available=>admitted.Value is not null;
    internal static string? Identity=>admitted.Value?.Digest;
    internal static void Map(WebApplication app)
    {
        app.MapGet("/renderer/elementview/{digest}/{**name}",(HttpContext context,string digest,string? name)=>
        {
            if(!System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress!))return Results.StatusCode(403);
            if(name is null||admitted.Value is not { } bundle||bundle.Digest!=digest||!bundle.Files.TryGetValue(name,out var resource))return Results.NotFound();
            context.Response.Headers["X-Content-Type-Options"]="nosniff";
            context.Response.Headers["Cache-Control"]="no-store";
            return Results.Bytes(resource!.Bytes,resource.Mime);
        });
    }
    internal static object Inspect(string root,string digest)
    {
        var files=Verify(Path.GetFullPath(root),digest);
        return new{valid=true,resources=files.Count,bytes=files.Values.Sum(file=>(long)file.Bytes.Length),fingerprint=Fingerprint()};
    }
    static string Repository()
    {
        string? current=AppContext.BaseDirectory;
        while(current is not null)
        {
            if(File.Exists(Path.Combine(current,"targets/browser-wasm/Confectory.Build.BrowserWasm.csproj"))&&
                File.Exists(Path.Combine(current,"headless-core/LocalWebProbe/LocalWebProbe.csproj")))return current;
            current=Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(current));
        }
        throw new IOException("Repository-owned BrowserWasm tool required for explicit preparation");
    }
    static void Write(string root,string name,byte[] bytes)
    {
        if(!Relative(name))throw new InvalidDataException("Fixed View preparation path differs");
        string path=Path.Combine(root,name);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);file.Write(bytes);
    }
    static void Write(string root,string name,string text)=>Write(root,name,Encoding.UTF8.GetBytes(text));
    internal static object Prepare(string destination)
    {
        string repo=Repository(),output=Path.GetFullPath(destination);
        LocalEditorPackage.RequireFresh(output,repo);
        string dotnet=Processes.DotNet();
        if(!Directory.Exists(Path.Combine(Path.GetDirectoryName(dotnet)!,"packs/Microsoft.NET.Runtime.WebAssembly.Sdk")))
            throw new InvalidOperationException("Explicit preparation requires the installed approved .NET 10 wasm-tools workload; no compile on View open");
        // The one-time developer tool compilation is explicit and uses only
        // the repository-owned existing BrowserWasm target.
        string project=Path.Combine(repo,"targets/browser-wasm/Confectory.Build.BrowserWasm.csproj");
        var built=Processes.Run([dotnet,"build",project,"-c","Release","--nologo","--disable-build-servers"],timeoutSeconds:120);
        if(built.ExitCode!=0)throw new IOException("BrowserWasm target build failed: "+built.Stderr+built.Stdout);
        string tool=Path.Combine(repo,"targets/browser-wasm/bin/Release/net10.0");
        string root=Path.Combine(Path.GetTempPath(),"confectory-elementview-build-"+Guid.NewGuid().ToString("N"));
        bool created=false;
        try
        {
            using var owned=TargetJournalDirectory.Open(root,true);created=true;
            foreach(var pair in Inputs())
            {
                string path=pair.Key.StartsWith("client/assets/",StringComparison.Ordinal)?"target/bin/Release/net10.0/assets/element-view/"+pair.Key["client/assets/".Length..]:
                    pair.Key.StartsWith("client/",StringComparison.Ordinal)?pair.Key["client/".Length..]:pair.Key;
                Write(root,path,pair.Value);
            }
            const string target="target/bin/Release/net10.0/";
            foreach(string name in new[]{"Confectory.Build.BrowserWasm.dll","Confectory.Build.BrowserWasm.deps.json","Confectory.Build.BrowserWasm.runtimeconfig.json","Confectory.Core.dll",
                "compiler/Confectory.Build.DotNet.dll","compiler/Confectory.Build.DotNet.deps.json","compiler/Confectory.Build.DotNet.runtimeconfig.json","compiler/Microsoft.CodeAnalysis.dll","compiler/Microsoft.CodeAnalysis.CSharp.dll",
                "templates/Bridge.cs","templates/MetadataAuthoring.cs"})
                Write(root,target+name,Read(tool,name,MaxFile));
            Write(root,"target/pack.cpack","pack Confectory.Build.BrowserWasm version \"0.1.0\" { standalone false; element ElementView buildtarget \"element-view.celem\"; }");
            Write(root,"target/element-view.celem","""
                buildtarget Confectory.Build.BrowserWasm::ElementView {
                tool "bin/Release/net10.0/Confectory.Build.BrowserWasm.dll";
                option mode "portable"; option compiler "compiler/Confectory.Build.DotNet.dll"; option assetRoot "assets/element-view";
                }
                """);
            var builder=new Builder(Path.Combine(root,"project.cpack"),"browser");
            var plan=new Planner(builder.Registry,"browser").Plan();
            const string entry="Local.ElementViewClient::Main";
            foreach(string name in new[]{"Create","Bind","Poll","Layout","Labels","Input","Info","Close"})
                if(!plan.Bindings.TryGetValue(new(entry,"Confectory.ElementView::"+name),out var binding)||binding.Implementation!="Confectory.ElementView::"+name+"Body")
                    throw new InvalidDataException("Original native View provider binding differs");
            foreach(string name in new[]{"Read","List","Poll","Subscribe","Unsubscribe"})
                if(!plan.Bindings.TryGetValue(new(entry,"Confectory.EditWorkspace::"+name),out var binding)||binding.Implementation!="Local.ElementViewClient::"+name+"Body")
                    throw new InvalidDataException("Local borrowed workspace binding differs");
            var layouts=new[]{"Grid","Stack"};
            foreach(string name in layouts)
                if(!plan.Bindings.TryGetValue(new(entry,"Confectory.BaseUI::"+name),out var layout)||layout.Implementation!="Confectory.BaseUI::"+name+"Body")
                    throw new InvalidDataException("Original native BaseUI layout binding differs");
            var table=new[]{"Create","Definition","SnapshotVersioned","Poll","Close"};
            foreach(string name in table)
                if(!plan.Bindings.TryGetValue(new(entry,"Confectory.InstantTable::"+name),out var binding)||binding.Implementation!="Confectory.InstantTable::"+name+"Body")
                    throw new InvalidDataException("Original native table projection binding differs");
            foreach(var pair in new[]{(Function:"Confectory.SchemaEditing::Inspect",Body:"InspectBody"),(Function:"Confectory.EditWorkspace::DescribeSchema",Body:"DescribeBody")})
                if(!plan.Bindings.TryGetValue(new(entry,pair.Function),out var binding)||binding.Implementation!="Local.ElementViewClient::"+pair.Body)
                    throw new InvalidDataException("Borrowed local table projection binding differs");
            if(plan.Implementations.Values.Any(implementation=>PackPaths.Namespace(implementation.Id) is not ("Confectory.ElementView" or "Local.ElementViewClient")&&
                !layouts.Any(name=>implementation.Id=="Confectory.BaseUI::"+name+"Body")&&
                !table.Any(name=>implementation.Id=="Confectory.InstantTable::"+name+"Body")))
                throw new InvalidDataException("Unexpected source-writing or non-projection implementation reached");
            var report=builder.Build("");
            string site=Path.Combine(report["output"]!.GetValue<string>(),"site");
            var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);long total=0;
            foreach(string full in Directory.GetFiles(site,"*",SearchOption.AllDirectories))
            {
                string name=Path.GetRelativePath(site,full).Replace('\\','/');
                // SDK precompressed variants are not used by this exact-byte
                // server. Keep only uncompressed runtime files.
                if(name.EndsWith(".br",StringComparison.Ordinal)||name.EndsWith(".gz",StringComparison.Ordinal))continue;
                if(files.Count>=MaxFiles)throw new InvalidDataException("View bundle count exceeded");
                byte[] bytes=Read(site,name,MaxFile);
                if((total+=bytes.Length)>MaxTotal)throw new InvalidDataException("View bundle size exceeded");
                files.Add(name,bytes);
            }
            var receipt=JsonSerializer.SerializeToUtf8Bytes(new Bundle(Format,Fingerprint(),files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new FileRow(pair.Key,pair.Value.Length,Hash(pair.Value))).ToArray()),Web);
            string digest=Hash(receipt);files.Add(Receipt,receipt);
            LocalEditorPackage.Publish(output,files);
            var verified=Verify(output,digest);
            return new{prepared=true,bundle=output,digest,fingerprint=Fingerprint(),resources=verified.Count,bytes=total,target="browser",compiled=true,executed=false};
        }
        finally{if(created&&Directory.Exists(root))Directory.Delete(root,true);}
    }
}
