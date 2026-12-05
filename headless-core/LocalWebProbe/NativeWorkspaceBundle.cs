using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Confectory.Core;

// Optional built-in display pack. Only repository-owned exact resources are
// admitted. The native Builder runs once at an explicit host preparation
// boundary, never on opening/closing a view, ordinary Save or a data read.
// The browser receives byte-verified immutable renderer resources, not
// project source, a callable native function endpoint or a filesystem path.
internal static class NativeWorkspaceBundle
{
    const string Prefix="Workspace3D.";
    const int MaxBundle=6*1024*1024;
    const int MaxResource=2*1024*1024;
    const int MaxTotal=4*1024*1024;
    sealed record Resource(byte[] Bytes,string Mime);
    sealed record Spec(string Name,int Size,string Hash,string Mime);
    static Assembly Assembly=>typeof(NativeWorkspaceBundle).Assembly;
    static Dictionary<string,string> Resources()=>Assembly.GetManifestResourceNames()
        .Where(name=>name.StartsWith(Prefix,StringComparison.Ordinal))
        .ToDictionary(name=>name[Prefix.Length..].Replace('\\','/'),name=>name,StringComparer.Ordinal);
    static byte[] Read(string name)
    {
        using var stream=Assembly.GetManifestResourceStream(Resources()[name])??throw new InvalidDataException("Fixed renderer resource missing");
        if(stream.Length>MaxResource)throw new InvalidDataException("Fixed renderer resource exceeds limit");
        using var memory=new MemoryStream();stream.CopyTo(memory);return memory.ToArray();
    }
    static byte[] Target(string name)
    {
        using var stream=Assembly.GetManifestResourceStream("ProbeTarget."+name)??throw new InvalidDataException("Fixed target missing");
        using var memory=new MemoryStream();stream.CopyTo(memory);return memory.ToArray();
    }
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static string Fingerprint()=>Hash(Encoding.UTF8.GetBytes(string.Join("|",new[]{"pack.cpack","Bundle.celem","BundleBody.celem","Bundle.csbody","ui/manifest.json"}.Select(name=>Hash(Read(name))))));
    static string Pathname()=>Path.Combine(AppContext.BaseDirectory,"workspace3d-"+Fingerprint()[..24]+".bundle.json");
    static Spec[] Manifest()
    {
        using var doc=JsonDocument.Parse(Read("ui/manifest.json"));
        var names=new HashSet<string>(StringComparer.Ordinal);long total=0;
        var list=new List<Spec>();
        foreach(var item in doc.RootElement.EnumerateObject())
        {
            var name=item.Name;int size=item.Value.GetProperty("size").GetInt32();
            string hash=item.Value.GetProperty("sha256").GetString()!,mime=item.Value.GetProperty("mime").GetString()!;
            if(!names.Add(name)||name.Length>160||name.Split('/').Any(part=>part.Length==0||part is "." or ".."||part.Any(c=>!(char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.')))||
                size<1||size>MaxResource||(total+=size)>MaxTotal||hash.Length!=64||hash.Any(c=>!char.IsAsciiHexDigit(c))||
                mime is not ("text/javascript" or "text/css" or "text/plain" or "application/json"))
                throw new InvalidDataException("Fixed renderer manifest invalid");
            list.Add(new(name,size,hash,mime));
        }
        if(list.Count==0||list.Count>64||!names.Contains("office.js")||!names.Contains("office.css"))throw new InvalidDataException("Incomplete renderer manifest");
        return list.ToArray();
    }
    static Dictionary<string,Resource> Verify(byte[] bytes)
    {
        if(bytes.Length>MaxBundle)throw new InvalidDataException("Renderer bundle exceeds limit");
        var expected=Manifest().ToDictionary(spec=>"workspace-3d/"+spec.Name,StringComparer.Ordinal);
        var result=new Dictionary<string,Resource>(StringComparer.Ordinal);
        using var doc=JsonDocument.Parse(bytes);
        foreach(var item in doc.RootElement.EnumerateObject())
        {
            if(!expected.TryGetValue(item.Name,out var spec)||result.ContainsKey(spec.Name))throw new InvalidDataException("Unexpected renderer resource");
            var fields=item.Value.EnumerateObject().ToArray();
            if(fields.Length!=2||fields.Select(field=>field.Name).Distinct().Count()!=2||item.Value.GetProperty("mime").GetString()!=spec.Mime)
                throw new InvalidDataException("Renderer resource contract differs");
            byte[] value=item.Value.GetProperty("base64").GetBytesFromBase64();
            if(value.Length!=spec.Size||Hash(value)!=spec.Hash)throw new InvalidDataException("Renderer resource bytes differ");
            result.Add(spec.Name,new(value,spec.Mime));
        }
        if(result.Count!=expected.Count)throw new InvalidDataException("Incomplete renderer bundle");
        return result;
    }
    static byte[] ReadBundle(string path)
    {
        var info=new FileInfo(path);
        if(info.LinkTarget is not null||info.Length>MaxBundle)throw new InvalidDataException("Renderer output boundary");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length>MaxBundle)throw new InvalidDataException("Renderer output boundary");
        var bytes=new byte[checked((int)file.Length)];file.ReadExactly(bytes);
        if(file.ReadByte()!=-1)throw new InvalidDataException("Renderer output changed");
        return bytes;
    }
    static readonly Lazy<Dictionary<string,Resource>?> admitted=new(()=>{
        try{return Verify(ReadBundle(Pathname()));}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or FormatException or InvalidOperationException or KeyNotFoundException){return null;}
    });
    public static bool Available=>admitted.Value is not null;
    public static void Map(WebApplication app)
    {
        app.MapGet("/renderer/workspace3d-host.js",(HttpContext context)=>
            Available&&System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress!)?
                Results.File(Path.Combine(AppContext.BaseDirectory,"wwwroot","workspace3d-host.js"),"text/javascript"):Results.NotFound());
        app.MapGet("/renderer/workspace3d/{**name}",(HttpContext context,string? name)=>
        {
            // The bundle itself is public native display code, but only the
            // local host listener serves it. No browser-chosen physical path.
            if(!System.Net.IPAddress.IsLoopback(context.Connection.RemoteIpAddress!))return Results.StatusCode(403);
            if(name is null||admitted.Value?.TryGetValue(name,out var resource)!=true)return Results.NotFound();
            context.Response.Headers["X-Content-Type-Options"]="nosniff";
            return Results.Bytes(resource!.Bytes,resource.Mime);
        });
    }
    public static object Inspect(string path)
    {
        var data=Verify(ReadBundle(path));return new{valid=true,resources=data.Count,bytes=data.Values.Sum(value=>value.Bytes.Length),fingerprint=Fingerprint()};
    }
    static void Write(string root,string relative,byte[] bytes)
    {
        var path=Path.Combine(root,relative);Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write);file.Write(bytes);
    }
    static void Write(string root,string relative,string text)=>Write(root,relative,Encoding.UTF8.GetBytes(text));
    public static async Task<object> Prepare()
    {
        string output=Pathname();
        if(File.Exists(output))
        {
            var existing=Verify(ReadBundle(output));return new{prepared=true,reused=true,resources=existing.Count,output,fingerprint=Fingerprint()};
        }
        string root=Path.Combine(Path.GetTempPath(),"confectory-workspace3d-build-"+Guid.NewGuid().ToString("N"));
        bool created=false;
        try
        {
            using var owned=TargetJournalDirectory.Open(root,true);created=true;
            foreach(string name in new[]{"pack.cpack","Bundle.celem","BundleBody.celem","Bundle.csbody","ui/manifest.json"})
                Write(root,"packs/workspace-3d/"+name,Read(name));
            foreach(var spec in Manifest())Write(root,"packs/workspace-3d/ui/"+spec.Name,Read("ui/"+spec.Name));
            foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})Write(root,"target/"+name,Target(name));
            foreach(string name in new[]{"Confectory.Build.DotNet.dll","Confectory.Build.DotNet.deps.json","Confectory.Build.DotNet.runtimeconfig.json","Microsoft.CodeAnalysis.dll","Microsoft.CodeAnalysis.CSharp.dll"})
                Write(root,"target/bin/Release/net10.0/"+name,Target(name));
            Write(root,"project.cpack","""
                project Local.RendererPreparation version "0.1.0" {
                standalone true;
                entry Local.RendererPreparation::Main;
                registry Confectory.Workspace3D "packs/workspace-3d/pack.cpack"; dependency Confectory.Workspace3D version "0.1.0";
                registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                target portable Confectory.Build.DotNet::Portable;
                element Main function "Main.celem"; element MainBody implementation "MainBody.celem";
                }
                """);
            Write(root,"Main.celem","""
                function Local.RendererPreparation::Main () -> int {
                provide Local.RendererPreparation::Main with Local.RendererPreparation::MainBody;
                provide Confectory.Workspace3D::Bundle with Confectory.Workspace3D::BundleBody;
                }
                """);
            Write(root,"MainBody.celem","""
                implementation Local.RendererPreparation::MainBody for Local.RendererPreparation::Main () -> int {
                import Confectory.Workspace3D::Bundle as Bundle () -> string;
                body common "MainBody.csbody";
                }
                """);
            Write(root,"MainBody.csbody","Console.Write(calls.Bundle.Invoke()); return 0;");
            var builder=new Builder(Path.Combine(root,"project.cpack"),"portable");
            var plan=new Planner(builder.Registry,"portable").Plan();
            if(!plan.Bindings.TryGetValue(new("Local.RendererPreparation::Main","Confectory.Workspace3D::Bundle"),out var binding)||
                binding.Implementation!="Confectory.Workspace3D::BundleBody")
                throw new InvalidDataException("Native renderer function binding differs");
            var report=builder.Build("");
            var command=report["run"]!.AsArray().Select(item=>item!.GetValue<string>()).ToArray();
            var info=new ProcessStartInfo(command[0]){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
            foreach(string arg in command.Skip(1))info.ArgumentList.Add(arg);
            string dotnet=Processes.DotNet(),temp=Path.GetTempPath();
            string? systemRoot=OperatingSystem.IsWindows()?Environment.GetEnvironmentVariable("SystemRoot"):null;
            info.Environment.Clear();info.Environment["CONFECTORY_EDITOR_REPO"]=root;
            info.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(dotnet)!;info.Environment["PATH"]=Path.GetDirectoryName(dotnet)!;
            info.Environment["TEMP"]=temp;info.Environment["TMP"]=temp;info.Environment["TMPDIR"]=temp;
            if(systemRoot is not null)info.Environment["SystemRoot"]=systemRoot;
            using var process=Process.Start(info)??throw new IOException("Fixed renderer execution failed");
            var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
            try{await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(45));}
            catch{if(!process.HasExited)process.Kill(true);await process.WaitForExitAsync();throw;}
            string text=await stdout;await stderr;
            if(process.ExitCode!=0||text.Length>MaxBundle)throw new InvalidDataException("Fixed native renderer function failed");
            var bytes=Encoding.UTF8.GetBytes(text);var data=Verify(bytes);
            // A new content-addressed output only; never overwrite another
            // occupant. Later server startup independently verifies it.
            using(var file=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){file.Write(bytes);file.Flush(true);}
            return new{prepared=true,reused=false,resources=data.Count,output,fingerprint=Fingerprint()};
        }
        finally
        {
            if(created&&Directory.Exists(root))Directory.Delete(root,true);
        }
    }
}
