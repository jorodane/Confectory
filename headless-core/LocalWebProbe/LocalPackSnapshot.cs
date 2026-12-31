using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

// An explicitly host-captured, small isolated native pack. A committed
// receipt carries the complete exact bytes, not a mutable external locator.
internal sealed record LocalPackSnapshot(string Namespace,string Version,string Entry,string Provider,string Signature,
    string ManifestFile,Dictionary<string,byte[]> Files,string Digest,
    [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] LocalPackGraph.Closure? Graph=null)
{
    const int MaxBytes=64*1024;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    public sealed record Inspection(LocalPackSnapshot Snapshot,string Authority);
    internal static string Leaf(string path,string extension)
    {
        if(path.Length>96||!DeclarationInventory.WindowsComponent(path)||path.Contains('/')||path.Contains('\\')||
            !path.EndsWith(extension,StringComparison.Ordinal))throw new InvalidDataException("Pack input requires explicit local leaf locator");
        return path;
    }
    static LocalPackSnapshot Parse(string manifestFile,Func<string,byte[]> read)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        byte[] Capture(string name,string extension)
        {
            name=Leaf(name,extension);
            if(!paths.Add(name))throw new InvalidDataException("Shared or case-colliding pack input");
            byte[] bytes=read(name);
            if(bytes.Length>MaxBytes||files.Values.Sum(item=>item.Length)+bytes.Length>MaxBytes)
                throw new InvalidDataException("Local pack input exceeds 64 KiB");
            files.Add(name,bytes);return bytes;
        }
        var manifest=new Parser(LegacyRead.Decode(Capture(manifestFile,".cpack")),manifestFile).ParseManifest();
        if(manifest.Kind!="pack"||manifest.Namespace.Length>128||manifest.Version is not {Length:>0 and <=80}||
            manifest.Namespace=="Confectory.Build.DotNet"||manifest.Standalone==true||manifest.Entry is not null||
            manifest.Registry.Count!=0||manifest.Dependencies.Count!=0||manifest.Always.Count!=0||manifest.Targets.Count!=0||
            manifest.Elements.Count!=2||manifest.Elements.Values.Count(x=>x.Kind=="function")!=1||manifest.Elements.Values.Count(x=>x.Kind=="implementation")!=1)
            throw new InvalidDataException("Only an isolated two-declaration local entry pack is supported");
        var declarations=manifest.Elements.Select(row=>
        {
            var element=new Parser(LegacyRead.Decode(Capture(row.Value.Path,".celem")),row.Value.Path).ParseElement();
            if(element.Id!=manifest.Namespace+"::"+row.Key||element.Kind!=row.Value.Kind)throw new InvalidDataException("Pack registration identity differs");
            return element;
        }).ToArray();
        var feature=declarations.Single(e=>e.Kind=="function");var body=declarations.Single(e=>e.Kind=="implementation");
        if(feature.Signature is not {Args.Count:0,Return:"int" or "void"}||
            body.Signature is null||!feature.Signature.Matches(body.Signature)||body.Function!=feature.Id||
            feature.Provides.Count!=1||!feature.Provides.TryGetValue(feature.Id,out var provider)||provider.Id!=body.Id||
            body.Bodies.Count!=1||!body.Bodies.TryGetValue("common",out var source)||source.SourceKind!="csharp"||
            declarations.Any(e=>e.Parent is not null||e.Values.Count!=0||e.Options.Count!=0||e.Tool is not null||
                e.Modules.Count!=0||e.Includes.Count!=0||e.Uses.Count!=0||e.Contains.Count!=0||e.Requires.Count!=0||
                e.Defaults.Count!=0||e.Imports.Count!=0||e.Data.Count!=0||e.Fields.Count!=0))
            throw new InvalidDataException("Unsupported isolated pack contract");
        if(!AuthoredSourceTarget.Valid(LegacyRead.Decode(Capture(source.Path,".csbody"))))throw new InvalidDataException("Unsupported source text");
        string digest=PartDigest(manifestFile,files);
        return new(manifest.Namespace,manifest.Version,feature.Id,body.Id,feature.Signature.Format(false),manifestFile,files,digest);
    }
    internal static string PartDigest(string manifestFile,Dictionary<string,byte[]> files)=>JsonData.Digest(new{format="local-native-pack-v1",manifestFile,
        files=files.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{path=row.Key,hash=JsonData.HashBytes(row.Value)}).ToArray()});
    public static Inspection Capture(string root,string selected,string destination,string? entry=null,(string Root,string File)[]? dependencies=null)
    {
        if(entry is not null||dependencies is {Length:>0})
            return LocalPackGraph.Capture(root,selected,destination,entry??throw new InvalidDataException("Explicit graph entry required"),dependencies??[]);
        var (snapshot,authority)=Observe(root,selected,destination,Parse);
        return new(snapshot,authority);
    }
    internal static (T Value,string Authority) Observe<T>(string root,string selected,string destination,Func<string,Func<string,byte[]>,T> parse,string extension=".cpack")
    {
        root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        selected=Path.GetFullPath(selected);destination=Path.GetFullPath(destination);
        string leaf=Leaf(Path.GetRelativePath(root,selected),extension);
        static bool Contains(string parent,string child)
        {
            string relative=Path.GetRelativePath(parent,child);
            return !Path.IsPathRooted(relative)&&relative.Split(Path.DirectorySeparatorChar)[0]!="..";
        }
        if(Contains(root,destination)||Contains(destination,root)||Contains(root,Path.GetFullPath(Path.GetTempPath())))
            throw new IOException("Pack root, managed store and build workspace must be disjoint");
        if(OperatingSystem.IsLinux())return CaptureLinux(root,leaf,parse);
        if(OperatingSystem.IsWindows())return CaptureWindows(root,leaf,destination,parse);
        throw new PlatformNotSupportedException();
    }
    [SupportedOSPlatform("linux")]
    static (T Value,string Authority) CaptureLinux<T>(string root,string leaf,Func<string,Func<string,byte[]>,T> parse)
    {
        LinuxSourceFiles.RequireDirectories(root);
        var observed=new Dictionary<string,LinuxSourceFiles.Fact>(StringComparer.Ordinal);
        var snapshot=parse(leaf,path=>
        {
            var fact=LinuxSourceFiles.CaptureImportSource(Path.Combine(root,path));
            if(observed.Values.Any(prior=>LinuxSourceFiles.SameIdentity(prior.Stat,fact.Stat)))throw new IOException("Aliased pack input");
            observed.Add(path,fact);return fact.Bytes;
        });
        foreach(var (path,before) in observed)
            if(!LinuxSourceFiles.Same(before,LinuxSourceFiles.CaptureImportSource(Path.Combine(root,path))))
                throw new IOException("Observed pack input changed");
        string authority=JsonData.Digest(new{root,leaf,files=observed.OrderBy(row=>row.Key,StringComparer.Ordinal).Select(row=>new{
            path=row.Key,row.Value.Stat.Inode,row.Value.Stat.DeviceMajor,row.Value.Stat.DeviceMinor,row.Value.Stat.Mode,row.Value.Stat.Uid,row.Value.Stat.Gid,
            row.Value.Stat.ChangeSeconds,row.Value.Stat.ChangeNanos,hash=JsonData.HashBytes(row.Value.Bytes)}).ToArray()});
        return (snapshot,authority);
    }
    [SupportedOSPlatform("windows")]
    static (T Value,string Authority) CaptureWindows<T>(string root,string leaf,string destination,Func<string,Func<string,byte[]>,T> parse)
    {
        using var source=new WindowsProjectSource(root,destination);
        var snapshot=parse(leaf,source.Observe);source.VerifyCurrent();
        return (snapshot,source.Authority(leaf));
    }
    public JsonElement Encode()=>JsonSerializer.SerializeToElement(this,Web);
    public static LocalPackSnapshot? Decode(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>400000)return null;
        try
        {
            var fields=value.EnumerateObject().ToArray();
            if(value.TryGetProperty("graph",out _))return LocalPackGraph.Decode(value);
            if(fields.Length!=8||!fields.Select(row=>row.Name).ToHashSet(StringComparer.Ordinal)
                .SetEquals(["namespace","version","entry","provider","signature","manifestFile","files","digest"])||
                value.GetProperty("files").ValueKind!=JsonValueKind.Object||value.GetProperty("files").EnumerateObject().Count()!=4)return null;
            var supplied=value.Deserialize<LocalPackSnapshot>(Web);
            if(supplied is null||supplied.Files is not {Count:4}||supplied.ManifestFile is null)return null;
            var actual=Parse(supplied.ManifestFile,path=>supplied.Files.TryGetValue(path,out var bytes)&&bytes is not null?bytes:
                throw new InvalidDataException("Incomplete captured pack"));
            return JsonElement.DeepEquals(actual.Encode(),value)?actual:null;
        }
        catch(Exception error) when(error is JsonException or InvalidDataException or BuildError or ArgumentException or IOException){return null;}
    }
    internal string DirectoryName=>"overlay-pack-"+Digest[..24];
    internal string RelativeManifest=>DirectoryName+"/"+ManifestFile;
    internal string[] Namespaces=>[Namespace,..Graph?.Parts.Select(part=>part.Namespace)??[]];
    internal IEnumerable<(string Namespace,string Version,string Digest)> Versions()=>new[]{(Namespace,Version,PartDigest(ManifestFile,Files))}
        .Concat(Graph?.Parts.Select(part=>(part.Namespace,part.Version,part.Digest))??[]);
    internal IEnumerable<(string Namespace,string Relative)> Registrations()=>new[]{(Namespace,RelativeManifest)}
        .Concat(Graph?.Parts.Select((part,index)=>(part.Namespace,DirectoryName+"/dependency-"+index+"/"+part.ManifestFile))??[]);
    internal IEnumerable<LocalPackGraph.Part> Parts()=>new[]{new LocalPackGraph.Part(Namespace,Version,ManifestFile,Files,PartDigest(ManifestFile,Files))}
        .Concat(Graph?.Parts??[]);
    internal string[] Ids()=>Parts().SelectMany(part=>new[]{"pack:"+part.Namespace}.Concat(
        new Parser(LegacyRead.Decode(part.Files[part.ManifestFile]),part.ManifestFile).ParseManifest().Elements.Keys.Select(name=>part.Namespace+"::"+name))).ToArray();
    public object Summary()=>new{Namespace,Version,Entry,Provider,Signature,Digest,files=Parts().Sum(part=>part.Files.Count),
        bytes=Parts().Sum(part=>part.Files.Values.Sum(item=>item.Length)),dependencies=Graph?.Parts.Select(part=>new{part.Namespace,part.Version,part.Digest}).ToArray()};
    public void Materialize(string manifest,Dictionary<string,byte[]> files)
    {
        string directory=Path.Combine(Path.GetDirectoryName(manifest)!,DirectoryName);
        if(Directory.Exists(directory)||File.Exists(directory))throw new InvalidDataException("Imported pack private destination collision");
        Directory.CreateDirectory(directory);
        foreach(var (name,bytes) in Files)
        {
            string path=Path.Combine(directory,name);
            using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(path,bytes);
        }
        if(Graph is not null)
            for(int index=0;index<Graph.Parts.Length;index++)
            {
                string sub=Path.Combine(directory,"dependency-"+index);Directory.CreateDirectory(sub);
                foreach(var (name,bytes) in Graph.Parts[index].Files)
                {
                    string path=Path.Combine(sub,name);
                    using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
                    files.Add(path,bytes);
                }
            }
    }
}
