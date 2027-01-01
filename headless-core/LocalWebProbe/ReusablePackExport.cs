using System.Security.Cryptography;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Native source-only pack publication from the exact reconstructed revision.
// No project manifest, journal, tools, binaries, unrelated packs or asset
// ledger are included. The original pack-relative paths remain native.
internal static partial class ReusablePackExport
{
    const string Format="confectory-reusable-native-pack-v1";
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    sealed record FileEntry(string Path,int Size,string Hash);
    sealed record Part(string Namespace,string Version,string Manifest,FileEntry[] Files,string[] Dependencies);
    sealed record Asset(string Id,string Hash,int Size,string Path,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Name=null);
    sealed record Receipt(string Format,string Selected,long Revision,string Approval,string? SourceApproval,Part[] Packs,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] NativePackRequirements.Requirement[]? RequiredNative=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] long? ResourceRevision=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] Asset[]? Assets=null,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] CompiledProvider? Binary=null);
    sealed record Projection(Dictionary<string,byte[]> Files,Part[] Parts,NativePackRequirements.Requirement[] Native,RigAssetCatalog.PictureRef[] Pictures);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static Projection Collect(Registry registry,IReadOnlyDictionary<string,byte[]> captured,string selected)
    {
        if(selected.StartsWith("Confectory.",StringComparison.Ordinal))throw new InvalidDataException("Native engine packs cannot be exported");
        var native=new Dictionary<string,NativePackRequirements.Requirement>(StringComparer.Ordinal);
        var closure=new HashSet<string>(StringComparer.Ordinal);
        var visiting=new HashSet<string>(StringComparer.Ordinal);
        void Visit(string owner)
        {
            if(closure.Contains(owner)||native.ContainsKey(owner))return;
            if(NativePackRequirements.Supported(owner)&&registry.Packs.TryGetValue(owner,out var model))
            {
                if(!visiting.Add(owner)||visiting.Count>8)throw new InvalidDataException("Native dependency cycle or budget");
                string path=registry.Paths[owner],root=Path.GetDirectoryName(path)!;
                // Verify the original native source profile before following
                // its manifest, and bind every declared dependency version.
                var requirement=NativePackRequirements.Admit(model,Path.GetFileName(path),name=>
                    captured.TryGetValue(Path.GetFullPath(Path.Combine(root,name)),out var bytes)?bytes:throw new InvalidDataException("Missing captured native dependency"));
                foreach(var (dependency,expectation) in model.Dependencies)
                {
                    if(!NativePackRequirements.Supported(dependency)||!registry.Packs.TryGetValue(dependency,out var actual)||actual.Version!=expectation.Version)
                        throw new InvalidDataException("Exact native dependency closure required");
                    Visit(dependency);
                }
                visiting.Remove(owner);native.Add(owner,requirement);
                if(native.Count>8)throw new InvalidDataException("Native dependency closure exceeds budget");
                return;
            }
            if(!visiting.Add(owner)||visiting.Count>8||owner==registry.Project.Namespace||owner.StartsWith("Confectory.",StringComparison.Ordinal)||
                !registry.Packs.TryGetValue(owner,out var pack)||pack.Kind!="pack"||pack.Standalone==true||pack.Entry is not null||
                pack.Registry.Count!=0||pack.Targets.Count!=0||!DeclarationInventory.WindowsComponent(owner))
                throw new InvalidDataException("Unproved reusable native pack dependency");
            foreach(var (dependency,expectation) in pack.Dependencies)
            {
                if(!registry.Packs.TryGetValue(dependency,out var actual)||actual.Version!=expectation.Version)
                    throw new InvalidDataException("Exact reusable pack dependency version required");
                Visit(dependency);
            }
            visiting.Remove(owner);closure.Add(owner);
            if(closure.Count>8)throw new InvalidDataException("Reusable pack closure exceeds budget");
        }
        Visit(selected);
        var result=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        var usedSources=new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        var parts=new List<Part>();var declarations=new List<Element>();long total=0;
        foreach(string owner in closure.Order(StringComparer.Ordinal))
        {
            var pack=registry.Packs[owner];string path=registry.Paths[owner],root=Path.GetDirectoryName(path)!;
            var entries=new List<FileEntry>();
            byte[] Take(string relative,string extension)
            {
                string name=DeclarationInventory.OwnedRelative("",relative,extension).Replace(Path.DirectorySeparatorChar,'/');
                if(name.Split('/').Any(part=>!DeclarationInventory.WindowsComponent(part)||part.Equals(".confectory",StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException("Invalid reusable pack path");
                string file=Path.GetFullPath(Path.Combine(root,name));
                if(!captured.TryGetValue(file,out var bytes)||bytes.Length>4*1024*1024||!usedSources.Add(file)||
                    (total+=bytes.Length)>32*1024*1024||result.Count>=512)
                    throw new InvalidDataException("Exact reusable pack input or budget differs");
                string output="packs/"+owner+"/"+name;
                if(!result.TryAdd(output,bytes))throw new InvalidDataException("Reusable pack file collision");
                entries.Add(new(output,bytes.Length,Hash(bytes)));return bytes;
            }
            string manifestName=Path.GetFileName(path);
            _=Take(manifestName,".cpack");
            foreach(var (name,locator) in pack.Elements.OrderBy(row=>row.Key,StringComparer.Ordinal))
            {
                string elementPath=locator.Path;
                var element=new Parser(LegacyRead.Decode(Take(elementPath,".celem")),elementPath).ParseElement();
                if(element.Id!=owner+"::"+name||element.Kind!=locator.Kind||element.Tool is not null||element.Kind=="buildtarget"||
                    element.Kind is not ("view" or "category" or "concept" or "schema" or "object" or "enum" or "module" or "function" or "implementation"))
                    throw new InvalidDataException("Unsupported reusable declaration kind or identity");
                if(element.Kind=="view"){
                    if(owner!=selected||pack.Elements.Count!=1||pack.Dependencies.Count>1||pack.Always.Count!=0)
                        throw new InvalidDataException("Expected a single inert template");
                    _=PortableEditorPack.Read(element,pack.Version);
                }
                declarations.Add(element);
                foreach(var (variant,body) in element.Bodies)
                {
                    if(variant is not ("common" or "portable" or "windows" or "linux"))throw new InvalidDataException("Unsupported reusable target body");
                    if(body.SourceKind=="csharp")_=Take(body.Path,".csbody");
                    else if(body.SourceKind=="blueprint")
                    {
                        var graph=ObservedBlueprint.ParseObject(Take(body.Path,".json"));
                        foreach(var node in BlueprintTree.Nodes(graph).Where(node=>node.Node["kind"]?.ToString()=="code"))
                        {
                            string implementation=node.Node["implementation"]?.GetValue<string>()??throw new InvalidDataException("Missing reusable node source");
                            if(!implementation.EndsWith(".node.json",StringComparison.Ordinal))throw new InvalidDataException("Expected native node source");
                            string graphParent=DeclarationInventory.DirectoryPart(body.Path);
                            _=Take(graphParent.Length==0?implementation:graphParent+"/"+implementation,".json");
                        }
                    }
                    else throw new InvalidDataException("Unsupported reusable body kind");
                }
            }
            parts.Add(new(owner,pack.Version,"packs/"+owner+"/"+manifestName,entries.OrderBy(e=>e.Path,StringComparer.Ordinal).ToArray(),pack.Dependencies.Keys.Order(StringComparer.Ordinal).ToArray()));
        }
        return new(result,parts.ToArray(),native.Values.OrderBy(part=>part.Namespace,StringComparer.Ordinal).ToArray(),ReusablePictureClosure.Collect(registry,declarations,owner=>native.TryGetValue(owner,out var requirement)?requirement:throw new InvalidDataException("Exact native document dependency required")));
    }
    // Raw immutable copies, not the producer's project ledger or folder layout.
    static Asset[] IncludePictures(Projection projection,ManagedResourceLedger.ExportCopy? resources)
    {
        if(projection.Pictures.Length==0)return [];
        if(resources is null||!ManagedResourceLedger.VerifyExportPictures(resources,projection.Pictures))
            throw new InvalidDataException("Exact current reusable PNG resource revision and hashes required");
        return projection.Pictures.Select(reference=>
        {
            var file=resources.Files.Single(row=>row.Item.Id==reference.Id);var item=file.Item;
            byte[] bytes=ManagedResourceLedger.Bytes(item)??throw new InvalidDataException("Invalid captured resource");
            string path="resources/"+reference.Id+".png";
            projection.Files.Add(path,bytes);
            return new Asset(reference.Id,reference.Hash,bytes.Length,path,file.Name);
        }).ToArray();
    }
    public static void Write(string destination,Registry registry,IReadOnlyDictionary<string,byte[]> captured,string selected,long revision,string approval,string? sourceApproval,ManagedResourceLedger.ExportCopy? resources=null)
    {
        var projection=Collect(registry,captured,selected);
        var assets=IncludePictures(projection,resources);
        var receipt=JsonSerializer.SerializeToUtf8Bytes(new Receipt(Format,selected,revision,approval,sourceApproval,projection.Parts,
            projection.Native.Length==0?null:projection.Native,assets.Length==0?null:resources!.Revision,assets.Length==0?null:assets),Web);
        projection.Files.Add("reusable-pack.json",receipt);
        LocalEditorPackage.Publish(destination,projection.Files);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Path.GetFullPath(destination),digest=Hash(receipt),revision,selected,
            packs=projection.Parts.Select(part=>new{part.Namespace,part.Version,part.Manifest,files=part.Files.Length}),requiredNative=projection.Native,
            resources=assets.Length,resourceRevision=assets.Length==0?(long?)null:resources!.Revision,compiled=false,executed=false},Web));
    }
    internal sealed record RegisteredClosure(string Selected,ManagedResourceLedger.Item[] Items);
    static (Registry Registry,Dictionary<string,byte[]> Files) RegistrationRegistry(ReconstructionInputs inputs)
    {
        if(inputs.Selection is not { } selection)throw new InvalidDataException("Exact admitted registration required");
        string root=Path.Combine(Path.GetTempPath(),"confectory-reusable-registration-"+Guid.NewGuid().ToString("N"));
        var files=inputs.Files.ToDictionary(row=>Path.GetFullPath(Path.Combine(root,row.Key)),row=>row.Value,StringComparer.Ordinal);
        var stats=new BuildStatistics();
        return(new Registry(Path.Combine(root,selection.Project),new Documents("",stats,path=>files.TryGetValue(path,out var bytes)?bytes:
            throw new InvalidDataException("Unadmitted consumer input")),stats),files);
    }
    // Initial, immutable dependency projection for the Home resource
    // guard. Only reachable registered custom declarations are considered.
    internal static RigAssetCatalog.PictureRef[] RegisteredPictures(ReconstructionInputs? inputs)
    {
        if(inputs?.Selection is not { } selection||
            !inputs.Files.TryGetValue(selection.Project,out var manifest)||
            manifest.AsSpan().IndexOf("Confectory.RenderAuthoring"u8)<0)return [];
        var rows=inputs.CatalogManifests().ToArray();
        // Avoid loading a second registry for ordinary root-only Rig projects.
        var external=rows.Skip(1).Where(row=>!row.Manifest.Namespace.StartsWith("Confectory.",StringComparison.Ordinal))
            .SelectMany(row=>row.Manifest.Elements.Values.Select(locator=>inputs.CatalogDeclaration(row.Path,locator))).ToArray();
        if(!external.Any(element=>element.Parent is "Confectory.RenderAuthoring::RenderDefinitionDocument" or "Confectory.RigMotion::RigDocument"))return [];
        var (registry,files)=RegistrationRegistry(inputs);
        var owners=ReusablePictureClosure.Reachable(registry,registry.Project.Dependencies.Keys);
        return ReusablePictureClosure.Collect(registry,external.Where(element=>owners.Contains(PackPaths.Namespace(element.Id))),owner=>
        {
            string path=registry.Paths[owner],root=Path.GetDirectoryName(path)!;
            return NativePackRequirements.Admit(registry.Packs[owner],Path.GetFileName(path),name=>
                files.TryGetValue(Path.GetFullPath(Path.Combine(root,name)),out var bytes)?bytes:throw new InvalidDataException("Missing captured native document dependency"));
        });
    }
    internal static RegisteredClosure CaptureRegistration(ReconstructionInputs inputs,string store,string packageRoot,string digest)
    {
        if(digest.Length!=64||!digest.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new InvalidDataException("Exact registration receipt required");
        var (registry,files)=RegistrationRegistry(inputs);
        // Every source and resource locator is DERIVED from the registered
        // semantic dependency closure, never selected by receipt paths.
        var (closure,_)=LocalPackSnapshot.Observe(packageRoot,Path.Combine(packageRoot,"reusable-pack.json"),store,(_,read)=>
        {
            byte[] bytes=read("reusable-pack.json");
            if(bytes.Length>512*1024||Hash(bytes)!=digest)throw new InvalidDataException("Exact reusable receipt digest differs");
            var parsed=JsonSerializer.Deserialize<Receipt>(bytes,Web)??throw new InvalidDataException("Reusable receipt required");
            if(!JsonSerializer.SerializeToUtf8Bytes(parsed,Web).AsSpan().SequenceEqual(bytes)||parsed.Format!=Format||
                parsed.Revision<0||parsed.Selected is not {Length:>0 and <=128}||parsed.Packs is not {Length:>0 and <=8})
                throw new InvalidDataException("Exact bounded reusable receipt required");
            if(!registry.Project.Dependencies.TryGetValue(parsed.Selected,out var dependency)||!registry.Packs.TryGetValue(parsed.Selected,out var pack)||dependency.Version!=pack.Version)
                throw new InvalidDataException("Selected reusable pack must be explicitly registered and used");
            var projection=Collect(registry,files,parsed.Selected);
            if(!JsonSerializer.SerializeToUtf8Bytes(projection.Parts,Web).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(parsed.Packs,Web))||
                !JsonSerializer.SerializeToUtf8Bytes(projection.Native,Web).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(parsed.RequiredNative??[],Web)))
                throw new InvalidDataException("Consumer registration differs from exact reusable pack receipt");
            foreach(var (path,confirmed) in projection.Files)
                if(!read(path).AsSpan().SequenceEqual(confirmed))throw new InvalidDataException("Reusable package source differs from registered bytes");
            if(projection.Pictures.Length==0)
            {
                if(parsed.Assets is not null||parsed.ResourceRevision is not null)throw new InvalidDataException("Unexpected reusable assets");
                return new RegisteredClosure(parsed.Selected,[]);
            }
            if(parsed.ResourceRevision is null or <0||parsed.Assets is null||parsed.Assets.Length!=projection.Pictures.Length||
                parsed.Assets.Length>ManagedResourceLedger.CountLimit)
                throw new InvalidDataException("Exact reusable resource closure required");
            var items=new List<ManagedResourceLedger.Item>();long total=0;
            for(int i=0;i<projection.Pictures.Length;i++)
            {
                var reference=projection.Pictures[i];var asset=parsed.Assets[i];
                string path="resources/"+reference.Id+".png";
                if(asset is null||asset.Id!=reference.Id||asset.Hash!=reference.Hash||asset.Path!=path||
                    asset.Size is <=0 or >ManagedResourceLedger.FileLimit||(total+=asset.Size)>ManagedResourceLedger.TotalLimit||
                    asset.Name is not null&&!ManagedResourceLedger.SafeName(asset.Name))
                    throw new InvalidDataException("Reusable resource receipt differs from declared reference");
                byte[] image=read(path);
                if(image.Length!=asset.Size||Hash(image)!=asset.Hash||ManagedPicture.Inspect(image) is null)
                    throw new InvalidDataException("Exact native PNG resource bytes required");
                items.Add(new(asset.Id,asset.Name??asset.Id+".png","image/png",asset.Size,asset.Hash,0,
                    Convert.ToBase64String(image).Replace('+','-').Replace('/','_')));
            }
            return new RegisteredClosure(parsed.Selected,items.ToArray());
        },".json");
        return closure;
    }
    internal static void VerifyRegistration(ReconstructionInputs inputs,string store,string packageRoot,string digest,ManagedResourceLedger.ExportCopy? resources=null)
    {
        var closure=CaptureRegistration(inputs,store,packageRoot,digest);
        if(closure.Items.Length!=0&&(resources is null||closure.Items.Any(item=>resources.Files.SingleOrDefault(copy=>copy.Item.Id==item.Id) is not { } copy||
            copy.Item.Hash!=item.Hash||copy.Item.Size!=item.Size||copy.Item.Data!=item.Data)))
            throw new InvalidDataException("Consumer resource closure differs from reusable receipt");
        Console.WriteLine(JsonSerializer.Serialize(new{verified=true,closure.Selected,digest,revision=0,compiled=false,executed=false},Web));
    }
    // A live local registration uses the existing authoritative project
    // journal. Source, native receipt and immutable resource copies are
    // one bounded frame, so no separate resource-ledger transaction can
    // leave a half-installed dependency.
    internal sealed record Registration(string Digest,byte[] Receipt,Dictionary<string,byte[]> Files)
    {
        internal string DirectoryName=>"overlay-reusable-"+Digest[..24];
        internal JsonElement Encode()=>JsonSerializer.SerializeToElement(this,Web);
        internal static Registration? Decode(JsonElement value)
        {
            if(value.ValueKind!=JsonValueKind.Object||value.GetRawText().Length>900*1024)return null;
            try
            {
                var row=value.Deserialize<Registration>(Web);
                return row is not null&&JsonElement.DeepEquals(row.Encode(),value)?row:null;
            }
            catch(JsonException){return null;}
        }
    }
    internal sealed record RegisteredPart(string Namespace,string Version,string Digest);
    internal sealed record Admission(Registration Snapshot,ReconstructionInputs Inputs,string Selected,RegisteredPart[] Parts,
        ManagedResourceLedger.Item[] Assets,string[] Ids,CompiledProvider? Binary=null);
    static Receipt ExactReceipt(byte[] bytes,string digest)
    {
        if(digest is not {Length:64}||digest.Any(c=>c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))||
            bytes is not {Length:>0 and <=512*1024}||Hash(bytes)!=digest)
            throw new InvalidDataException("Exact reusable package receipt required");
        Receipt parsed;
        try{parsed=JsonSerializer.Deserialize<Receipt>(bytes,Web)??throw new InvalidDataException("Reusable receipt required");}
        catch(JsonException error){throw new InvalidDataException("Malformed reusable package receipt",error);}
        if(!JsonSerializer.SerializeToUtf8Bytes(parsed,Web).AsSpan().SequenceEqual(bytes)||parsed.Format!=Format||
            parsed.Revision<0||parsed.Selected is not {Length:>0 and <=128}||parsed.Packs is not {Length:>0 and <=8})
            throw new InvalidDataException("Exact bounded reusable receipt required");
        return parsed;
    }
    static bool ValidPackagePath(string? path,string prefix)=>path is not null&&path.StartsWith(prefix,StringComparison.Ordinal)&&path.Length<=512&&
        path.Split('/').All(part=>DeclarationInventory.WindowsComponent(part)&&!part.Equals(".confectory",StringComparison.OrdinalIgnoreCase))&&
        !path.Contains('\\');
    static Dictionary<string,byte[]> ReadRegistrationFiles(Receipt receipt,Func<string,byte[]> read)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.Ordinal);var collision=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var namespaces=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        void Add(string path,int size,string hash)
        {
            if(size<0||size>512*1024||files.Count>=256||(total+=size)>560*1024||!collision.Add(path))
                throw new InvalidDataException("Reusable registration exceeds one bounded journal frame or has colliding paths");
            byte[] bytes=read(path);
            if(bytes.Length!=size||Hash(bytes)!=hash)throw new InvalidDataException("Exact reusable registration file differs");
            files.Add(path,bytes);
        }
        foreach(var part in receipt.Packs)
        {
            if(part is null||part.Namespace is not {Length:>0 and <=128}||!DeclarationInventory.WindowsComponent(part.Namespace)||
                part.Namespace.StartsWith("Confectory.",StringComparison.OrdinalIgnoreCase)||!namespaces.Add(part.Namespace)||
                part.Version is not {Length:>0 and <=80}||part.Files is not {Length:>0 and <=256})
                throw new InvalidDataException("Exact custom reusable pack identity required");
            string prefix="packs/"+part.Namespace+"/";
            if(!ValidPackagePath(part.Manifest,prefix)||!part.Manifest.EndsWith(".cpack",StringComparison.Ordinal))
                throw new InvalidDataException("Exact reusable manifest path required");
            foreach(var row in part.Files)
            {
                if(row is null||!ValidPackagePath(row.Path,prefix)||Path.GetExtension(row.Path) is not (".cpack" or ".celem" or ".csbody" or ".json"))
                    throw new InvalidDataException("Invalid reusable source path");
                Add(row.Path,row.Size,row.Hash);
            }
            if(!files.ContainsKey(part.Manifest))throw new InvalidDataException("Missing reusable manifest");
        }
        if(!namespaces.Contains(receipt.Selected))throw new InvalidDataException("Selected reusable pack missing");
        if(receipt.Assets is { } assets)
        {
            if(assets.Length is <1 or >ManagedResourceLedger.CountLimit||receipt.ResourceRevision is null or <0)
                throw new InvalidDataException("Exact reusable asset closure required");
            foreach(var row in assets)
            {
                if(row is null||!ManagedResourceLedger.Id(row.Id)||row.Path!="resources/"+row.Id+".png"||
                    row.Size is <=0 or >ManagedResourceLedger.FileLimit||row.Name is not null&&!ManagedResourceLedger.SafeName(row.Name))
                    throw new InvalidDataException("Invalid reusable asset identity");
                Add(row.Path,row.Size,row.Hash);
            }
        }
        else if(receipt.ResourceRevision is not null)throw new InvalidDataException("Unexpected resource revision");
        if(receipt.Binary is {} binary){
            binary.Check();
            if(!namespaces.Contains(binary.Namespace)||receipt.Packs.Single(p=>p.Namespace==binary.Namespace).Version!=binary.Version)
                throw new InvalidDataException("Provider identity differs");
            foreach(var b in binary.Closure.Binaries){
                string path=binary.PathFor(b);
                if(!ValidPackagePath(path,"artifacts/"+binary.Namespace+"/"))throw new InvalidDataException("Invalid binary path");
                var bytes=read(path);
                Add(path,bytes.Length,b.Hash);
            }
            _=binary.Units(files);
        }
        return files;
    }
    internal static (Registration Snapshot,string Authority) CaptureNew(ReconstructionInputs baseline,string store,string root,string digest)
    {
        var (snapshot,authority)=LocalPackSnapshot.Observe(root,Path.Combine(root,"reusable-pack.json"),store,(_,read)=>
        {
            byte[] receipt=read("reusable-pack.json");
            var exact=ExactReceipt(receipt,digest);
            if(exact.Binary!=null)throw new InvalidDataException("Executable packages require owner Home admission");
            return new Registration(digest,receipt,ReadRegistrationFiles(exact,read));
        },".json");
        _=AdmitNew(baseline,snapshot);
        return(snapshot,authority);
    }
    static void AddRegistration(Manifest project,Registration snapshot,Receipt receipt)
    {
        if(receipt.Packs.Any(part=>project.Registry.Keys.Append(project.Namespace).Any(owner=>owner.Equals(part.Namespace,StringComparison.OrdinalIgnoreCase))||
            project.Dependencies.Keys.Any(owner=>owner.Equals(part.Namespace,StringComparison.OrdinalIgnoreCase))))
            throw new InvalidDataException("Reusable pack namespace is already registered");
        foreach(var part in receipt.Packs)
            project.Registry.Add(part.Namespace,new(snapshot.DirectoryName+"/"+part.Manifest,new SourceLocation()));
        var selected=receipt.Packs.Single(part=>part.Namespace==receipt.Selected);
        project.Dependencies.Add(receipt.Selected,new(selected.Version,new SourceLocation()));
    }
    static ManagedResourceLedger.Item[] RegistrationAssets(Receipt receipt,Dictionary<string,byte[]> files)
        =>(receipt.Assets??[]).Select(row=>
        {
            byte[] image=files[row.Path];
            if(ManagedPicture.Inspect(image) is null)throw new InvalidDataException("Exact native PNG resource required");
            return new ManagedResourceLedger.Item(row.Id,row.Name??row.Id+".png","image/png",row.Size,row.Hash,0,
                Convert.ToBase64String(image).Replace('+','-').Replace('/','_'));
        }).ToArray();
    internal sealed record GraphVariant(string Id,string Owner,string Target,System.Text.Json.Nodes.JsonObject Graph);
    internal static GraphVariant[] GraphVariants(ReconstructionInputs inputs,IEnumerable<RegisteredPart> parts)
    {
        var graphs=new List<GraphVariant>();
        foreach(var (manifest,path) in inputs.CatalogManifests().Where(row=>parts.Any(part=>part.Namespace==row.Manifest.Namespace)))
        foreach(var locator in manifest.Elements.Values.Where(locator=>locator.Kind=="implementation"))
        {
            var element=inputs.CatalogDeclaration(path,locator);
            foreach(var (target,body) in element.Bodies.Where(row=>row.Value.SourceKind=="blueprint"))
            {
                string declarationPath=DeclarationInventory.OwnedRelative(DeclarationInventory.DirectoryPart(path),locator.Path,".celem");
                string graphPath=DeclarationInventory.OwnedRelative(DeclarationInventory.DirectoryPart(declarationPath),body.Path,".json").Replace('\\','/');
                string id=target=="common"?element.Id:element.Id+"#blueprint-"+target;
                graphs.Add(new(id,element.Id,target,ObservedBlueprint.ParseObject(inputs.Files[graphPath])));
            }
        }
        return graphs.ToArray();
    }
    internal static Admission AdmitNew(ReconstructionInputs baseline,Registration snapshot)
    {
        if(baseline.Selection is not {Authored:true,ObjectSchema:ObjectCreationSpec.MultiScope} selection||
            snapshot.Encode().GetRawText().Length>900*1024)
            throw new InvalidDataException("Integrated native reusable registration frame required");
        var receipt=ExactReceipt(snapshot.Receipt,snapshot.Digest);
        var captured=ReadRegistrationFiles(receipt,path=>snapshot.Files.TryGetValue(path,out var bytes)?bytes:
            throw new InvalidDataException("Missing exact reusable input"));
        if(captured.Count!=snapshot.Files.Count)throw new InvalidDataException("Unexpected reusable input");
        var files=new Dictionary<string,byte[]>(baseline.Files,StringComparer.Ordinal);
        string root=DeclarationInventory.DirectoryPart(selection.Project).Replace('\\','/');
        string prefix=(root.Length==0?"":root+"/")+snapshot.DirectoryName;
        if(files.Keys.Any(path=>path.Equals(prefix,StringComparison.OrdinalIgnoreCase)||path.StartsWith(prefix+"/",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Reusable private source locator collision");
        foreach(var (path,bytes) in captured.Where(row=>row.Key.StartsWith("packs/",StringComparison.Ordinal)))
            files.Add(prefix+"/"+path,bytes);
        var project=new Parser(LegacyRead.Decode(files[selection.Project]),selection.Project).ParseManifest();
        AddRegistration(project,snapshot,receipt);
        files[selection.Project]=OverlayBuild.NativeManifestBytes(selection.Project,files[selection.Project],project);
        // Reuse actual admitted graph/contract verification in memory.
        // No build tool or package-provided function is executed here.
        var (_,merged)=ReconstructionInputs.AdmitApproved(selection.Project,selection.Implementation,selection.Cell,
            path=>files.TryGetValue(path.Replace('\\','/'),out var bytes)?bytes:throw new InvalidDataException("Missing reusable native dependency"),null,
            selection.Authored,selection.CompoundChildren,selection.SchemaFields,selection.DynamicFields,selection.ObjectSchema,selection.ManagedPacks,selection.ManagedAuthoring);
        var (registry,virtualFiles)=RegistrationRegistry(merged);
        foreach(string target in merged.ApprovedTargets())RegistryValidation.Validate(registry,target);
        var projection=Collect(registry,virtualFiles,receipt.Selected);
        if(!JsonSerializer.SerializeToUtf8Bytes(projection.Parts,Web).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(receipt.Packs,Web))||
            !JsonSerializer.SerializeToUtf8Bytes(projection.Native,Web).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(receipt.RequiredNative??[],Web))||
            !projection.Files.All(pair=>captured.TryGetValue(pair.Key,out var bytes)&&pair.Value.AsSpan().SequenceEqual(bytes)))
            throw new InvalidDataException("Reusable native declaration/dependency closure differs");
        var assets=RegistrationAssets(receipt,captured);
        if(!projection.Pictures.Select(row=>(row.Id,row.Hash)).SequenceEqual(assets.Select(row=>(row.Id,row.Hash))))
            throw new InvalidDataException("Exact reusable resource reference closure differs");
        var parts=receipt.Packs.Select(part=>new RegisteredPart(part.Namespace,part.Version,JsonData.Digest(part))).ToArray();
        string[] ids=merged.CatalogManifests().Where(row=>parts.Any(part=>part.Namespace==row.Manifest.Namespace))
            .SelectMany(row=>new[]{"pack:"+row.Manifest.Namespace}.Concat(row.Manifest.Elements.Keys.Select(name=>row.Manifest.Namespace+"::"+name)))
            .Concat(GraphVariants(merged,parts).Where(graph=>graph.Id!=graph.Owner).Select(graph=>graph.Id)).ToArray();
        if(receipt.Binary is {} binary){
            var fn=registry.Get(binary.Function,"function");
            if(fn.Signature?.Format()!=binary.Signature.Format()||fn.Provides.Count!=0||
                !registry.Packs[receipt.Selected].Dependencies.TryGetValue(binary.Namespace,out var dependency)||
                dependency.Version!=binary.Version)
                throw new InvalidDataException("Compiled contract differs from native dependency");
        }
        return new(snapshot,merged,receipt.Selected,parts,assets,ids,receipt.Binary);
    }
    internal static void MaterializeNew(string path,Dictionary<string,byte[]> files,Registration snapshot)
    {
        var receipt=ExactReceipt(snapshot.Receipt,snapshot.Digest);
        var project=new Parser(LegacyRead.Decode(files[path]),path).ParseManifest();
        AddRegistration(project,snapshot,receipt);
        string directory=Path.Combine(Path.GetDirectoryName(path)!,snapshot.DirectoryName);
        if(Directory.Exists(directory)||File.Exists(directory))throw new InvalidDataException("Reusable private destination collision");
        foreach(var (relative,bytes) in snapshot.Files.Where(row=>row.Key.StartsWith("packs/",StringComparison.Ordinal)))
        {
            string target=Path.Combine(directory,relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using(var stream=new FileStream(target,FileMode.CreateNew,FileAccess.Write))stream.Write(bytes);
            files.Add(target,bytes);
        }
        OverlayBuild.WriteNativeManifest(path,files,project);
    }

}
