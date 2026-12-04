using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class LocalPackGraph
{
    internal sealed record Part(string Namespace,string Version,string ManifestFile,Dictionary<string,byte[]> Files,string Digest);
    internal sealed record Closure(Part[] Parts,string Contract);
    const int PartLimit=64*1024,TotalLimit=256*1024;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static Part CapturePart(string manifestFile,Func<string,byte[]> read)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var claimed=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        byte[] Take(string name,string extension)
        {
            name=LocalPackSnapshot.Leaf(name,extension);
            if(!claimed.Add(name)||claimed.Count>96)throw new InvalidDataException("Shared or excessive local pack input");
            byte[] bytes=read(name);
            if(bytes.Length>PartLimit||files.Values.Sum(value=>value.Length)+bytes.Length>PartLimit)
                throw new InvalidDataException("Local pack part exceeds byte budget");
            files.Add(name,bytes);return bytes;
        }
        var manifest=new Parser(LegacyRead.Decode(Take(manifestFile,".cpack")),manifestFile).ParseManifest();
        if(manifest.Kind!="pack"||manifest.Namespace.Length>128||manifest.Version is not {Length:>0 and <=80}||
            manifest.Namespace is "Confectory.Build.DotNet" or "Probe.LocalPackValidation"||manifest.Standalone==true||
            manifest.Entry is not null||manifest.Registry.Count!=0||manifest.Always.Count!=0||manifest.Targets.Count!=0||
            manifest.Elements.Count is <2 or >64||manifest.Elements.Values.Any(row=>row.Kind is not ("function" or "implementation")))
            throw new InvalidDataException("Local graph packs require direct native function/implementation declarations");
        var declarations=manifest.Elements.Select(row=>
        {
            var e=new Parser(LegacyRead.Decode(Take(row.Value.Path,".celem")),row.Value.Path).ParseElement();
            if(e.Id!=manifest.Namespace+"::"+row.Key||e.Kind!=row.Value.Kind||e.Parent is not null||e.Tool is not null||
                e.Options.Count!=0||e.Values.Count!=0||e.Modules.Count!=0||e.Includes.Count!=0||e.Uses.Count!=0||e.Contains.Count!=0||
                e.Requires.Count!=0||e.Defaults.Count!=0||e.Data.Count!=0||e.Fields.Count!=0)
                throw new InvalidDataException("Local graph declaration shape or identity unsupported");
            bool ValueType(string type)=>type is "bool" or "int" or "long" or "float" or "double" or "string" or
                "bool[]" or "int[]" or "long[]" or "float[]" or "double[]" or "string[]";
            bool Contract(FunctionSignature? signature)=>signature is not null&&
                (signature.Return=="void"||ValueType(signature.Return))&&signature.Args.All(arg=>ValueType(arg.Type));
            if(!Contract(e.Signature)||e.Imports.Values.Any(import=>!Contract(import.Signature)))
                throw new InvalidDataException("Only native primitive and primitive-array graph contracts admitted");
            if(e.Kind=="function")
            {
                if(e.Signature is null||e.Provides.Count!=1||!e.Provides.TryGetValue(e.Id,out var provider)||PackPaths.Namespace(provider.Id)!=manifest.Namespace)
                    throw new InvalidDataException("Direct same-pack native provider required");
            }
            else
            {
                if(e.Signature is null||e.Function is null||PackPaths.Namespace(e.Function)!=manifest.Namespace||e.Provides.Count!=0||
                    e.Bodies.Count==0||!e.Bodies.ContainsKey("common")||e.Imports.Values.Any(import=>import.Scope is not null))
                    throw new InvalidDataException("Direct common implementation and unscoped native imports required");
                foreach(var (variant,body) in e.Bodies)
                    if(variant is not ("common" or "portable" or "windows" or "linux")||body.SourceKind!="csharp"||
                        !AuthoredSourceTarget.Valid(LegacyRead.Decode(Take(body.Path,".csbody"))))
                        throw new InvalidDataException("Unsupported local graph body");
            }
            return e;
        }).ToArray();
        // Every declared implementation must actually be the one owned
        // provider of a declared function; no alternative provider policy.
        foreach(var body in declarations.Where(e=>e.Kind=="implementation"))
            if(!declarations.Any(e=>e.Kind=="function"&&e.Id==body.Function&&e.Provides[e.Id].Id==body.Id))
                throw new InvalidDataException("Unbound graph implementation");
        return new(manifest.Namespace,manifest.Version,manifestFile,files,LocalPackSnapshot.PartDigest(manifestFile,files));
    }
    internal static LocalPackSnapshot.Inspection Capture(string root,string selected,string destination,string entry,(string Root,string File)[] dependencies)
    {
        if(dependencies.Length>7)throw new InvalidDataException("Local pack graph limit exceeded");
        var (main,authority)=LocalPackSnapshot.Observe(root,selected,destination,CapturePart);
        var parts=new List<Part>();var authorities=new List<string>{authority};
        foreach(var dep in dependencies)
        {
            var (part,proof)=LocalPackSnapshot.Observe(dep.Root,dep.File,destination,CapturePart);
            parts.Add(part);authorities.Add(proof);
        }
        var result=Validate(main,parts.ToArray(),entry);
        // Reobserve the complete selected graph after native validation,
        // not merely each root before reading the next root.
        var sources=new[]{(Root:root,File:selected)}.Concat(dependencies).ToArray();
        var originals=new[]{main}.Concat(parts).ToArray();
        for(int i=0;i<sources.Length;i++)
        {
            var (part,proof)=LocalPackSnapshot.Observe(sources[i].Root,sources[i].File,destination,CapturePart);
            if(part.Digest!=originals[i].Digest||proof!=authorities[i])throw new IOException("Observed local pack graph changed");
        }
        return new(result,JsonData.Digest(authorities));
    }
    static LocalPackSnapshot Validate(Part root,Part[] dependencies,string entry)
    {
        var parts=new[]{root}.Concat(dependencies.OrderBy(part=>part.Namespace,StringComparer.Ordinal)).ToArray();
        if(parts.Length>8||parts.Sum(part=>part.Files.Values.Sum(bytes=>bytes.Length))>TotalLimit||
            parts.Select(part=>part.Namespace).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=parts.Length)
            throw new InvalidDataException("Local pack graph identity or byte budget differs");
        var manifests=parts.ToDictionary(part=>part.Namespace,part=>new Parser(LegacyRead.Decode(part.Files[part.ManifestFile]),part.ManifestFile).ParseManifest(),StringComparer.Ordinal);
        var visited=new HashSet<string>(StringComparer.Ordinal);var active=new HashSet<string>(StringComparer.Ordinal);
        void Walk(string ns)
        {
            if(!active.Add(ns))throw new InvalidDataException("Local pack dependency cycle");
            if(visited.Add(ns))
                foreach(var (dependency,expected) in manifests[ns].Dependencies)
                {
                    if(!manifests.TryGetValue(dependency,out var candidate)||candidate.Version!=expected.Version)
                        throw new InvalidDataException("Exact dependency version missing from local graph");
                    Walk(dependency);
                }
            active.Remove(ns);
        }
        Walk(root.Namespace);
        if(visited.Count!=parts.Length||PackPaths.Namespace(entry)!=root.Namespace)
            throw new InvalidDataException("Unreachable pack or non-root entry");
        // The real Registry and Planner check direct dependency visibility,
        // signatures, provider links and target selection on captured bytes.
        // This virtual manifest is never written and invokes no compiler.
        string work=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"native-graph-validation-"+Guid.NewGuid().ToString("N"));
        string project=Path.Combine(work,"project.cproj");
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);
        var lines=new List<string>{$"project Probe.LocalPackValidation version \"1\" {{ standalone true; entry {entry}; dependency {root.Namespace} version {JsonSerializer.Serialize(root.Version)};"};
        for(int i=0;i<parts.Length;i++)
        {
            var part=parts[i];string folder="pack"+i;
            lines.Add($"registry {part.Namespace} {JsonSerializer.Serialize(folder+"/"+part.ManifestFile)};");
            foreach(var (name,bytes) in part.Files)files.Add(Path.Combine(work,folder,name),bytes);
        }
        lines.Add("}");files.Add(project,System.Text.Encoding.UTF8.GetBytes(string.Join("\n",lines)));
        byte[] Read(string path)=>files.TryGetValue(path,out var bytes)?bytes:throw new InvalidDataException("Uncaptured native graph input");
        var statistics=new BuildStatistics();var registry=new Registry(project,new Documents("",statistics,Read),statistics);
        var entries=parts.SelectMany(part=>manifests[part.Namespace].Elements.Keys.Select(name=>registry.Get(part.Namespace+"::"+name))).ToArray();
        foreach(string target in new[]{"portable","windows","linux"})
        {
            RegistryValidation.Validate(registry,target);var planner=new Planner(registry,target).Plan();
            foreach(var feature in entries.Where(e=>e.Kind=="function"))planner.Bind(feature.Id,feature.Id);
        }
        var selected=registry.Get(entry,"function");string provider=selected.Provides[entry].Id;
        string contract=JsonData.Digest(new{packs=parts.Select(part=>new{part.Namespace,dependencies=manifests[part.Namespace].Dependencies.Keys.Order(StringComparer.Ordinal).ToArray()}),
            elements=entries.OrderBy(e=>e.Id,StringComparer.Ordinal).Select(e=>new{e.Id,e.Kind,e.Function,signature=e.Signature!.Format(false),
                providers=e.Provides.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{pair.Key,pair.Value.Id}),
                imports=e.Imports.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new{pair.Key,pair.Value.Id,signature=pair.Value.Signature.Format(false)}),
                bodies=e.Bodies.Keys.Order(StringComparer.Ordinal)})});
        string digest=JsonData.Digest(new{format="local-native-pack-graph-v1",entry,parts=parts.Select(part=>new{part.Namespace,part.Digest}).ToArray()});
        return new(root.Namespace,root.Version,entry,provider,selected.Signature!.Format(false),root.ManifestFile,root.Files,digest,
            new(parts.Skip(1).ToArray(),contract));
    }
    internal static LocalPackSnapshot? Decode(JsonElement value)
    {
        try
        {
            var supplied=value.Deserialize<LocalPackSnapshot>(Web);
            if(supplied?.Graph?.Parts is not {Length:<=7} dependencies||supplied.Files is null||supplied.ManifestFile is null||supplied.Entry is null||
                dependencies.Any(part=>part is null||part.Files is null||part.ManifestFile is null))return null;
            Part Reparse(string manifest,Dictionary<string,byte[]> files)=>CapturePart(manifest,path=>files.TryGetValue(path,out var bytes)&&bytes is not null?bytes:throw new InvalidDataException("Missing graph file"));
            var root=Reparse(supplied.ManifestFile,supplied.Files);
            var parts=dependencies.Select(part=>Reparse(part.ManifestFile,part.Files)).ToArray();
            var actual=Validate(root,parts,supplied.Entry);
            return JsonElement.DeepEquals(actual.Encode(),value)?actual:null;
        }
        catch(Exception error) when(error is JsonException or InvalidDataException or BuildError or ArgumentException or IOException or InvalidOperationException){return null;}
    }
}
