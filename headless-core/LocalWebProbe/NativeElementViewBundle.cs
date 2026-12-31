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
    sealed record Bundle(string Format,string Fingerprint,FileRow[] Files,ModuleReceipt? Module=null);
    sealed record ModuleReceipt(string Id,string Namespace,string InputDigest,FileRow[] Inputs);
    sealed record ModuleInput(ModuleReceipt Receipt,Dictionary<string,byte[]> Files,Dictionary<string,string> Providers);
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
    // This is only a declared role match, not permission to execute project
    // providers. Browser rendering still uses the explicitly approved bundle.
    internal static bool MatchesControlModule(byte[] captured)
    {
        using var stream=Assembly.GetManifestResourceStream(Prefix+"packs/base-ui/Controls.celem");
        if(stream is null)return false;
        using var memory=new MemoryStream();stream.CopyTo(memory);
        return LegacyRead.Decode(captured).Replace("\r\n","\n",StringComparison.Ordinal)==
            LegacyRead.Decode(memory.ToArray()).Replace("\r\n","\n",StringComparison.Ordinal);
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
    static Dictionary<string,Resource> Verify(string root,string digest,bool custom=false)
    {
        if(!Path.IsPathFullyQualified(root)||!Hex(digest))throw new InvalidDataException("Exact approved renderer digest required");
        byte[] receipt=Read(root,Receipt,512*1024);
        if(Hash(receipt)!=digest)throw new InvalidDataException("ElementView approval digest differs");
        var manifest=JsonSerializer.Deserialize<Bundle>(receipt,Web)??throw new InvalidDataException("ElementView receipt required");
        if(manifest.Format!=(custom?Format+"-module":Format)||manifest.Fingerprint!=Fingerprint()||custom!=(manifest.Module is not null)||manifest.Files is not {Length:>0 and <=MaxFiles})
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
        // Both the project Home and standalone hosts must offer the same
        // approved, loopback-only opaque Module frame for composed Views.
        MapModule(app);
        app.MapGet("/renderer/elementview/{digest}/{**name}",(HttpContext context,string digest,string? name)=>
        {
            if(context.Connection.RemoteIpAddress is not { } remote||!System.Net.IPAddress.IsLoopback(remote)||context.Request.Host.Host is not ("localhost" or "127.0.0.1" or "[::1]"))return Results.StatusCode(403);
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
    const string ModuleFrameScript="""
        import {connect} from './app.js';
        let runtime;
        addEventListener('message',async event=>{
          if(event.source!==parent||event.origin!==location.origin)return;
          const m=event.data;
          if(!m||m.kind!=='layout'||typeof m.nonce!=='string'||m.nonce.length>80||
             !Number.isInteger(m.serial)||!['grid','stack'].includes(m.mode)||
             !Number.isInteger(m.width)||m.width<1||m.width>4096||!Number.isInteger(m.count)||m.count<1||m.count>8)return;
          try{
            runtime??=connect(); const renderer=await runtime;
            const result=renderer.call('form-layout',{mode:m.mode,width:m.width,count:m.count});
            parent.postMessage({kind:'layout-result',nonce:m.nonce,serial:m.serial,result},event.origin);
          }catch{parent.postMessage({kind:'layout-result',nonce:m.nonce,serial:m.serial,error:true},event.origin)}
        });
        """;

    // One explicit host-selected native pack, with exactly the two
    // established BaseUI geometry contracts. No arbitrary project import,
    // browser-provided source, custom JS, tool or external dependency.
    static ModuleInput CaptureModule(string manifestPath,string moduleId)
    {
        string path=Path.GetFullPath(manifestPath),root=Path.GetDirectoryName(path)!;
        if(Path.GetFileName(path)!="pack.cpack")throw new InvalidDataException("Select the local renderer pack.cpack");
        return CaptureModule(name=>Read(root,name,512*1024),moduleId);
    }
    static ModuleInput CaptureModule(Func<string,byte[]> read,string moduleId)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        byte[] Capture(string name)
        {
            if(!Relative(name)||files.ContainsKey(name))throw new InvalidDataException("Duplicate or invalid renderer source identity");
            byte[] bytes=read(name);if(bytes.Length is <1 or >512*1024)throw new InvalidDataException("Renderer input budget");files.Add(name,bytes);return bytes;
        }
        var pack=new Parser(LegacyRead.Decode(Capture("pack.cpack")),"<renderer-pack>").ParseManifest();
        if(pack.Kind!="pack"||pack.Namespace.StartsWith("Confectory.",StringComparison.Ordinal)||pack.Namespace.StartsWith("Local.",StringComparison.Ordinal)||
            PackPaths.Namespace(moduleId)!=pack.Namespace||pack.Registry.Count!=0||pack.Targets.Count!=0||pack.Always.Count!=0||pack.Entry is not null||
            pack.Dependencies.Count!=1||!pack.Dependencies.TryGetValue("Confectory.BaseUI",out var dependency)||dependency.Version!="0.1.0"||pack.Elements.Count!=3)
            throw new InvalidDataException("Exact standalone renderer role pack with fixed BaseUI dependency required");
        var declarations=pack.Elements.ToDictionary(pair=>pack.Namespace+"::"+pair.Key,pair=>new Parser(LegacyRead.Decode(Capture(pair.Value.Path)),"<renderer-declaration>").ParseElement(),StringComparer.Ordinal);
        if(declarations.Any(pair=>pair.Key!=pair.Value.Id)||!declarations.TryGetValue(moduleId,out var module)||module.Kind!="module"||
            module.Parent is not null||module.Modules.Count!=0||module.Includes.Count!=0||module.Contains.Count!=0||module.Uses.Count!=0||
            module.Provides.Count!=0||module.Imports.Count!=0||module.Values.Count!=0||module.Options.Count!=0||module.Fields.Count!=0||module.Data.Count!=0||module.Bodies.Count!=0||module.Tool is not null||
            module.Requires.Count!=2||module.Defaults.Count!=2)throw new InvalidDataException("Exact two-contract renderer Module required");
        var providers=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(string name in new[]{"Grid","Stack"})
        {
            string id="Confectory.BaseUI::"+name;
            var contract=new Parser(LegacyRead.Decode(Inputs()["packs/base-ui/"+name+".celem"]),"<fixed-layout-contract>").ParseElement();
            if(!module.Requires.TryGetValue(id,out var required)||!contract.Signature!.Matches(required.Signature)||
                !module.Defaults.TryGetValue(id,out var selected)||!declarations.TryGetValue(selected.Id,out var provider)||
                provider.Kind!="implementation"||provider.Function!=id||!contract.Signature.Matches(provider.Signature)||
                provider.Parent is not null||provider.Modules.Count!=0||provider.Includes.Count!=0||provider.Contains.Count!=0||provider.Uses.Count!=0||
                provider.Provides.Count!=0||provider.Requires.Count!=0||provider.Defaults.Count!=0||provider.Imports.Count!=0||provider.Values.Count!=0||provider.Options.Count!=0||
                provider.Fields.Count!=0||provider.Data.Count!=0||provider.Tool is not null||provider.Bodies.Count!=1||
                !provider.Bodies.TryGetValue("common",out var body)||body.SourceKind!="csharp"||!body.Path.EndsWith(".csbody",StringComparison.Ordinal))
                throw new InvalidDataException("Exact native layout provider contract differs");
            Capture(body.Path);providers.Add(name,provider.Id);
        }
        var rows=files.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new FileRow(p.Key,p.Value.Length,Hash(p.Value))).ToArray();
        string digest=Hash(JsonSerializer.SerializeToUtf8Bytes(rows,Web));
        return new(new(moduleId,pack.Namespace,digest,rows),files,providers);
    }
    internal static object InspectModule(string manifest,string module)
    {
        var input=CaptureModule(manifest,module);
        return new{module=input.Receipt.Id,inputDigest=input.Receipt.InputDigest,inputs=input.Receipt.Inputs.Length,providers=input.Providers};
    }
    internal static object PrepareModule(string manifest,string module,string approval,string destination)
    {
        var input=CaptureModule(manifest,module);
        if(input.Receipt.InputDigest!=approval)throw new InvalidDataException("Exact renderer source approval differs");
        LocalEditorPackage.RequireFresh(destination,Path.GetDirectoryName(Path.GetFullPath(manifest))!);
        return Prepare(destination,input);
    }
    sealed record ApprovedModule(string Digest,ModuleReceipt Receipt,Dictionary<string,Resource> Files);
    static readonly Lazy<ApprovedModule?> approvedModule=new(()=>
    {
        try
        {
            string? root=Environment.GetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_BUNDLE"),digest=Environment.GetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_DIGEST");
            if(root is null||digest is null)return null;
            var files=Verify(root,digest,true);
            var receipt=JsonSerializer.Deserialize<Bundle>(Read(root,Receipt,512*1024),Web)!.Module!;
            if(!files.ContainsKey("frame.html")||!files.ContainsKey("frame.js")||receipt.Inputs is not {Length:6}||
                !Hex(receipt.InputDigest)||receipt.Inputs.Any(row=>!Relative(row.Path)||!Hex(row.Sha256))||
                Hash(JsonSerializer.SerializeToUtf8Bytes(receipt.Inputs,Web))!=receipt.InputDigest)return null;
            return new(digest,receipt,files);
        }catch(Exception error)when(error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException){return null;}
    });
    static ModuleInput? CapturedModule(ReconstructionInputs inputs,string module)
    {
        try
        {
            var registration=inputs.CatalogManifests().FirstOrDefault(row=>row.Manifest.Namespace==PackPaths.Namespace(module));
            if(registration.Manifest is null)return null;
            string directory=DeclarationInventory.DirectoryPart(registration.Path).Replace('\\','/');
            string Prefix(string name)=>directory.Length==0?name:directory+"/"+name;
            if(registration.Path!=Prefix("pack.cpack"))return null;
            var basePack=inputs.CatalogManifests().FirstOrDefault(row=>row.Manifest.Namespace=="Confectory.BaseUI");
            if(basePack.Manifest is null)return null;
            foreach(string name in new[]{"Grid","Stack"})
            {
                if(!basePack.Manifest.Elements.TryGetValue(name,out var locator))return null;
                var captured=inputs.CatalogDeclaration(basePack.Path,locator);
                var fixedContract=new Parser(LegacyRead.Decode(Inputs()["packs/base-ui/"+name+".celem"]),"<fixed-contract>").ParseElement();
                if(captured.Id!=fixedContract.Id||!fixedContract.Signature!.Matches(captured.Signature))return null;
            }
            return CaptureModule(name=>inputs.Files[Prefix(name)],module);
        }catch(Exception error)when(error is BuildError or IOException or InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException){return null;}
    }
    internal static bool ModuleContract(ReconstructionInputs inputs,string module,out string? bundleIdentity)
    {
        bundleIdentity=null;
        // The renderer must remain an immutable registered dependency. An
        // editable/managed provider cannot silently keep executing an older
        // approved bundle after a confirmed source change.
        var managed=inputs.Selection?.ManagedPacks?.Split(',')??[];
        if(managed.Contains(PackPaths.Namespace(module),StringComparer.Ordinal)||
            managed.Contains("Confectory.BaseUI",StringComparer.Ordinal))return false;
        if(CapturedModule(inputs,module) is not { } input)return false;
        if(approvedModule.Value is { } bundle&&bundle.Receipt.Id==module&&bundle.Receipt.InputDigest==input.Receipt.InputDigest)
            bundleIdentity=bundle.Digest;
        return true;
    }
    static void MapModule(WebApplication app)
    {
        app.MapGet("/renderer/module/{digest}/{**name}",(HttpContext context,string digest,string? name)=>
        {
            if(context.Connection.RemoteIpAddress is not { } remote||!System.Net.IPAddress.IsLoopback(remote)||context.Request.Host.Host is not ("localhost" or "127.0.0.1" or "[::1]"))return Results.StatusCode(403);
            if(name is null||approvedModule.Value is not { } bundle||bundle.Digest!=digest||!bundle.Files.TryGetValue(name,out var resource))return Results.NotFound();
            context.Response.Headers["X-Content-Type-Options"]="nosniff";
            context.Response.Headers["Cache-Control"]="no-store";
            context.Response.Headers["Access-Control-Allow-Origin"]="*";
            // Opaque-origin sandbox additionally denies outbound requests,
            // navigation capabilities, user data and same-origin access.
            if(name=="frame.html")
            {
                string assets=$"{context.Request.Scheme}://{context.Request.Host}/renderer/module/{digest}/";
                context.Response.Headers["Content-Security-Policy"]=$"default-src 'none'; script-src {assets} 'wasm-unsafe-eval'; connect-src {assets}; frame-src 'none'; object-src 'none'; base-uri 'none'; form-action 'none'; frame-ancestors 'self'";
                context.Response.Headers["Referrer-Policy"]="no-referrer";
            }
            return Results.Bytes(resource.Bytes,resource.Mime);
        });
    }
    internal static object Prepare(string destination)=>Prepare(destination,null);
    static object Prepare(string destination,ModuleInput? module)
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
            if(module is not null)
            {
                foreach(var pair in module.Files)Write(root,"packs/approved-module/"+pair.Key,pair.Value);
                string projectFile=Path.Combine(root,"project.cpack");
                string projectText=LegacyRead.Decode(File.ReadAllBytes(projectFile));
                var pack=new Parser(LegacyRead.Decode(module.Files["pack.cpack"]),"<approved-renderer-pack>").ParseManifest();
                string statement=$"registry {pack.Namespace} \"packs/approved-module/pack.cpack\"; dependency {pack.Namespace} version {JsonSerializer.Serialize(pack.Version)}; element RendererScope view \"RendererScope.celem\";";
                File.WriteAllText(projectFile,LegacyDirectDataEdit.InsertStatement(projectText,statement));
                Write(root,"RendererScope.celem",$"view Local.ElementViewClient::RendererScope {{ module {module.Receipt.Id}; provide Confectory.BaseUI::Grid with {module.Providers["Grid"]}; provide Confectory.BaseUI::Stack with {module.Providers["Stack"]}; }}");
                string main=Path.Combine(root,"MainBody.celem"),text=File.ReadAllText(main);
                foreach(string name in new[]{"Grid","Stack"})
                {
                    string signature=name=="Grid"?"(int[],int,int,int,int,int) -> int[]":"(int[],int,int,int[]) -> int[]";
                    string before=$"import Confectory.BaseUI::{name} as {name} {signature};";
                    if(!text.Contains(before,StringComparison.Ordinal))throw new InvalidDataException("Fixed renderer scope import differs");
                    text=text.Replace(before,before[..^1]+" in Local.ElementViewClient::RendererScope;",StringComparison.Ordinal);
                }
                File.WriteAllText(main,text);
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
                if(!plan.Bindings.TryGetValue(new(module is null?entry:"Local.ElementViewClient::RendererScope","Confectory.BaseUI::"+name),out var layout)||layout.Implementation!=(module?.Providers.GetValueOrDefault(name)??"Confectory.BaseUI::"+name+"Body"))
                    throw new InvalidDataException("Original native BaseUI layout binding differs");
            var table=new[]{"Create","Definition","SnapshotVersioned","Poll","Close"};
            foreach(string name in table)
                if(!plan.Bindings.TryGetValue(new(entry,"Confectory.InstantTable::"+name),out var binding)||binding.Implementation!="Confectory.InstantTable::"+name+"Body")
                    throw new InvalidDataException("Original native table projection binding differs");
            foreach(var pair in new[]{(Function:"Confectory.SchemaEditing::Inspect",Body:"InspectBody"),(Function:"Confectory.EditWorkspace::DescribeSchema",Body:"DescribeBody")})
                if(!plan.Bindings.TryGetValue(new(entry,pair.Function),out var binding)||binding.Implementation!="Local.ElementViewClient::"+pair.Body)
                    throw new InvalidDataException("Borrowed local table projection binding differs");
            if(plan.Implementations.Values.Any(implementation=>PackPaths.Namespace(implementation.Id) is not ("Confectory.ElementView" or "Local.ElementViewClient")&&
                !layouts.Any(name=>implementation.Id==(module?.Providers.GetValueOrDefault(name)??"Confectory.BaseUI::"+name+"Body"))&&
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
            if(module is not null)
            {
                files.Add("frame.html",Encoding.UTF8.GetBytes("<!doctype html><meta charset=\"utf-8\"><script type=\"module\" src=\"frame.js\"></script>"));
                files.Add("frame.js",Encoding.UTF8.GetBytes(ModuleFrameScript));
            }
            var receipt=JsonSerializer.SerializeToUtf8Bytes(new Bundle(module is null?Format:Format+"-module",Fingerprint(),files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new FileRow(pair.Key,pair.Value.Length,Hash(pair.Value))).ToArray(),module?.Receipt),Web);
            string digest=Hash(receipt);files.Add(Receipt,receipt);
            LocalEditorPackage.Publish(output,files);
            var verified=Verify(output,digest,module is not null);
            return new{prepared=true,bundle=output,digest,fingerprint=Fingerprint(),resources=verified.Count,bytes=total,target="browser",compiled=true,executed=false};
        }
        finally{if(created&&Directory.Exists(root))Directory.Delete(root,true);}
    }
}
