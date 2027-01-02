using Confectory.Core;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text.Json;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;

// Explicit offline native-source snapshot. Not a managed history backup,
// deployment artifact, provider connection export, or legacy asset migration.
internal static class LocalEditorPackage
{
    const string Format="confectory-native-editor-package-v1",Receipt="package.json";
    const int MaxFiles=500,MaxTotal=12*1024*1024;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    sealed record FileEntry(string Path,int Size,string Hash);
    sealed record Asset(string Id,string ImportName,string Name,string Type,int Size,string Hash,long ModifiedAt,string? Parent);
    sealed record Package(string Format,string Project,long SourceRevision,long ResourceRevision,string? Approval,string? SourceApproval,
        FileEntry[] Files,ManagedResourceLedger.FolderCopy[] Folders,Asset[] Assets,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? LegacyResourceDigest=null);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static bool Hex(string? text)=>text is {Length:64}&&text.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static bool Within(string parent,string child)
    {
        string relative=Path.GetRelativePath(parent,child);
        return relative=="."||!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal);
    }
    static string Full(string path)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    internal static void RequireFresh(string destination,string source)
    {
        var root=Full(destination);var prior=Full(source);
        if(Within(root,prior)||Within(prior,root)||Directory.Exists(root)||File.Exists(root)||new DirectoryInfo(root).LinkTarget is not null||
            !DeclarationInventory.WindowsComponent(Path.GetFileName(root))||!Directory.Exists(Path.GetDirectoryName(root)))
            throw new IOException("Select a disjoint new package directory under an existing parent");
    }
    static bool Relative(string? path)=>path is {Length:>0 and <=512}&&!path.Contains('\\')&&
        path.Split('/').All(component=>component is not ("" or "." or "..")&&DeclarationInventory.WindowsComponent(component));
    // After key validation only. Keep portable '/' keys in manifests, never in extended Windows paths.
    internal static string NativePath(string root,string path)=>Path.Combine(root,path.Replace('/',Path.DirectorySeparatorChar));
    static string AssetPath(string id)=>"assets/"+id+".bin";
    static string Encode(byte[] bytes)=>Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_');
    static byte[] Decode(string text)=>Convert.FromBase64String(text.Replace('-','+').Replace('_','/'));

    internal static void Write(string destination,string root,string manifest,IReadOnlyDictionary<string,byte[]> source,long revision,
        ManagedResourceLedger.ExportCopy resources,string? approval,string? sourceApproval,string? legacyResourceDigest=null)
    {
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in source)
        {
            string relative="project/"+Path.GetRelativePath(root,pair.Key).Replace(Path.DirectorySeparatorChar,'/');
            if(!Relative(relative)||!files.TryAdd(relative,pair.Value))throw new InvalidDataException("Package source path differs");
        }
        var assets=resources.Files.Select(copy=>new Asset(copy.Item.Id,copy.Item.Name,copy.Name,copy.Item.Type,copy.Item.Size,copy.Item.Hash,copy.Item.ModifiedAt,copy.Parent)).ToArray();
        foreach(var copy in resources.Files)files.Add(AssetPath(copy.Item.Id),Decode(copy.Item.Data));
        string project="project/"+Path.GetRelativePath(root,manifest).Replace(Path.DirectorySeparatorChar,'/');
        var package=new Package(Format,project,revision,resources.Revision,approval,sourceApproval,
            files.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new FileEntry(pair.Key,pair.Value.Length,Hash(pair.Value))).ToArray(),
            resources.Folders,assets,legacyResourceDigest);
        Validate(package,files);
        var receipt=JsonSerializer.SerializeToUtf8Bytes(package,Web);
        files.Add(Receipt,receipt);
        Publish(destination,files);
        Console.WriteLine(JsonSerializer.Serialize(new{package=Full(destination),digest=Hash(receipt),revision,resourceRevision=resources.Revision,approval,sourceApproval,target="portable",resourceDigest=JsonData.Digest(resources),legacyResourceDigest,executed=false,compiled=false},Web));
    }
    static void Validate(Package package,IReadOnlyDictionary<string,byte[]> files)
    {
        if(package.Format!=Format||package.SourceRevision<0||package.ResourceRevision<0||!Hex(package.Approval)||
            package.SourceApproval is not null&&!Hex(package.SourceApproval)||
            package.LegacyResourceDigest is not null&&(!Hex(package.LegacyResourceDigest)||package.ResourceRevision!=0)||
            !Relative(package.Project)||!package.Project.StartsWith("project/",StringComparison.Ordinal)||
            package.Files is not {Length:>0 and <=MaxFiles}||package.Folders is not {Length:<=ManagedResourceLedger.FolderLimit}||
            package.Assets is not {Length:<=ManagedResourceLedger.CountLimit}||files.Count!=package.Files.Length||
            !files.ContainsKey(package.Project))throw new InvalidDataException("Package envelope differs");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);long total=0;
        foreach(var entry in package.Files)
        {
            if(entry is null||!Relative(entry.Path)||!seen.Add(entry.Path)||!Hex(entry.Hash)||!files.TryGetValue(entry.Path,out var bytes)||
                entry.Size!=bytes.Length||entry.Size is <0 or >4*1024*1024||entry.Hash!=Hash(bytes)||(total+=entry.Size)>MaxTotal)
                throw new InvalidDataException("Exact package file receipt differs");
        }
        var folders=new Dictionary<string,ManagedResourceLedger.FolderCopy>(StringComparer.Ordinal);
        foreach(var folder in package.Folders)
            if(folder is null||!ManagedResourceLedger.Id(folder.Id)||!ManagedResourceLedger.SafeName(folder.Name)||!folders.TryAdd(folder.Id,folder))
                throw new InvalidDataException("Package folder identity differs");
        bool Parent(string? parent)=>parent is null||folders.ContainsKey(parent);
        foreach(var folder in folders.Values)
        {
            var chain=new HashSet<string>(StringComparer.Ordinal){folder.Id};var parent=folder.Parent;
            while(parent is not null)
            {
                if(!chain.Add(parent)||!folders.TryGetValue(parent,out var next))throw new InvalidDataException("Package folder cycle or missing parent");
                parent=next.Parent;
            }
        }
        var assetIds=new HashSet<string>(StringComparer.Ordinal);int resourceBytes=0;
        foreach(var asset in package.Assets)
        {
            if(asset is null||!ManagedResourceLedger.Id(asset.Id)||folders.ContainsKey(asset.Id)||!assetIds.Add(asset.Id)||
                !ManagedResourceLedger.SafeName(asset.Name)||!Parent(asset.Parent)||!files.TryGetValue(AssetPath(asset.Id),out var bytes)||
                !ManagedResourceLedger.ValidRequest(new("",0,Guid.NewGuid().ToString("N"),new(asset.Id,asset.ImportName,asset.Type,asset.Size,asset.Hash,asset.ModifiedAt,Encode(bytes)),asset.Parent))||
                (resourceBytes+=asset.Size)>ManagedResourceLedger.TotalLimit)
                throw new InvalidDataException("Package asset integrity differs");
        }
        if(files.Keys.Any(path=>!path.StartsWith("project/",StringComparison.Ordinal)&&
            !assetIds.Any(id=>path==AssetPath(id))))throw new InvalidDataException("Unknown package file role");
    }
    static (Package Package,Dictionary<string,byte[]> Files) Read(string directory,string digest,string destination)
    {
        if(!Hex(digest))throw new ArgumentException("Explicit exact package digest required");
        var root=Full(directory);
        RequireFresh(destination,root);
        (Package,Dictionary<string,byte[]>) Capture(Func<string,byte[]> observe)
        {
            var bytes=observe(Receipt);
            if(bytes.Length>512*1024||Hash(bytes)!=digest)throw new InvalidDataException("Exact package receipt digest differs");
            var package=JsonSerializer.Deserialize<Package>(bytes,Web)??throw new InvalidDataException("Package receipt required");
            if(!JsonSerializer.SerializeToUtf8Bytes(package,Web).AsSpan().SequenceEqual(bytes)||package.Files is not {Length:>0 and <=MaxFiles})
                throw new InvalidDataException("Exact bounded package receipt required");
            var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);long total=0;
            foreach(var entry in package.Files)
            {
                if(entry is null||!Relative(entry.Path)||files.ContainsKey(entry.Path)||entry.Size is <0 or >4*1024*1024||(total+=entry.Size)>MaxTotal)
                    throw new InvalidDataException("Package path or byte budget differs");
                files.Add(entry.Path,observe(entry.Path));
            }
            Validate(package,files);return(package,files);
        }
        if(OperatingSystem.IsWindows())
        {
            using var reader=new WindowsProjectSource(root,Full(destination));var result=Capture(reader.Observe);reader.VerifyCurrent();return result;
        }
        if(OperatingSystem.IsLinux())
        {
            var facts=new Dictionary<string,LinuxSourceFiles.Fact>(StringComparer.Ordinal);
            var result=Capture(relative=>{string path=NativePath(root,relative);var fact=LinuxSourceFiles.CaptureImportSource(path);facts.Add(path,fact);return fact.Bytes;});
            foreach(var pair in facts)if(!LinuxSourceFiles.Same(pair.Value,LinuxSourceFiles.CaptureImportSource(pair.Key)))throw new IOException("Observed package changed");
            return result;
        }
        throw new PlatformNotSupportedException();
    }
    internal static void Restore(string packageRoot,string digest,string destination,string? emptyPack=null)
    {
        var (package,files)=Read(packageRoot,digest,destination);
        var sourceFiles=files.Where(pair=>pair.Key.StartsWith("project/",StringComparison.Ordinal)).ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        // Prove the actual native source graph before publishing anything.
        _=ReconstructionInputs.AdmitApproved(package.Project["project/".Length..],null,null,
            relative=>sourceFiles["project/"+relative.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,objectSchema:ObjectCreationSpec.MultiScope);
        if(emptyPack is not null)
        {
            EmptyManagedPack.Add(sourceFiles,package.Project,emptyPack);
            _=ReconstructionInputs.AdmitApproved(package.Project["project/".Length..],null,null,
                relative=>sourceFiles["project/"+relative.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,
                objectSchema:ObjectCreationSpec.MultiScope,managedPacks:emptyPack,managedAuthoring:true);
        }
        Publish(destination,sourceFiles);
        string root=Full(destination),source=Path.Combine(root,"project"),project=NativePath(root,package.Project),store=Path.Combine(root,"managed");
        var baseline=TargetProjectBaseline.Import(source,project,store,approved:true,authored:true,objectSchema:ObjectCreationSpec.MultiScope,managedPacks:emptyPack,managedAuthoring:emptyPack is not null);
        string approval=JsonSerializer.Deserialize<TargetProjectBaseline>(baseline)!.Reconstruction!.Approval??throw new InvalidDataException("Restored native approval missing");
        // The managed resource key is bound to the final private store
        // path. Publish the catalog last, only after complete restoration.
        using(var state=TargetCollaborationProbe.OpenHome(store,true,baseline,approval,restoringResources:true,expectedManagedPacks:emptyPack,expectedManagedAuthoring:emptyPack is not null))
        {
            long revision=0;var remaining=package.Folders.ToList();var published=new HashSet<string>(StringComparer.Ordinal);
            while(remaining.Count!=0)
            {
                var ready=remaining.Where(folder=>folder.Parent is null||published.Contains(folder.Parent)).ToArray();
                if(ready.Length==0)throw new InvalidDataException("Folder restoration cycle");
                foreach(var folder in ready)
                {
                    _=state.ChangeResourceLayout(new("restored",revision++,Guid.NewGuid().ToString("N"),"folder",folder.Id,folder.Parent,folder.Name));
                    published.Add(folder.Id);remaining.Remove(folder);
                }
            }
            foreach(var asset in package.Assets)
            {
                var item=new ManagedResourceLedger.Item(asset.Id,asset.ImportName,asset.Type,asset.Size,asset.Hash,asset.ModifiedAt,Encode(files[AssetPath(asset.Id)]));
                _=state.ImportResource(new("restored",revision++,Guid.NewGuid().ToString("N"),item,asset.Parent));
                if(asset.Name!=asset.ImportName)_=state.ChangeResourceLayout(new("restored",revision++,Guid.NewGuid().ToString("N"),"rename",asset.Id,Name:asset.Name));
            }
            _=state.LoadResources();state.VerifyPictureReferences();
        }
        string catalog=Path.Combine(root,"catalog.json");
        string exports=LocalProjectInitialization.CreateWorkspace(Path.Combine(root,"exports")),
            sourceExports=LocalProjectInitialization.CreateWorkspace(Path.Combine(root,"source-packages"));
        WriteFile(catalog,JsonSerializer.SerializeToUtf8Bytes(new LocalProjectHome.Catalog([new("restored","Restored native project",source,store,project,approval,RuntimeExportRoot:exports,SourceExportRoot:sourceExports,ManagedPacks:emptyPack,ManagedAuthoring:emptyPack is not null)]),Web));
        if(OperatingSystem.IsLinux())LinuxSourceFiles.FlushDirectory(root);
        Console.WriteLine(JsonSerializer.Serialize(new{catalog,project,store,approval,sourceRevision=package.SourceRevision,resourceRevision=package.ResourceRevision,compiled=false,executed=false},Web));
    }
    static void WriteFile(string path,byte[] bytes)
    {
        using var file=OperatingSystem.IsWindows()?WindowsOwnedFile.CreateNew(path):new FileStream(path,new FileStreamOptions{
            Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite});
        file.Write(bytes);file.Flush(true);
    }
    internal static void Publish(string destination,IReadOnlyDictionary<string,byte[]> files,bool executableLauncher=false,string? nativeLauncher=null)
    {
        string root=Full(destination),parent=Path.GetDirectoryName(root)??throw new IOException("New package directory required");
        if(Directory.Exists(root)||File.Exists(root)||new DirectoryInfo(root).LinkTarget is not null||!DeclarationInventory.WindowsComponent(Path.GetFileName(root)))
            throw new IOException("New package directory required");
        string stage=Path.Combine(parent,".confectory-package-"+Guid.NewGuid().ToString("N"));
        if(OperatingSystem.IsLinux())
        {
            LinuxSourceFiles.RequireDirectories(parent);LinuxSourceFiles.CreatePrivateDirectory(stage);WriteTree(stage,files);
            const UnixFileMode executable=UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute;
            if(executableLauncher)File.SetUnixFileMode(Path.Combine(stage,"run"),executable);
            if(nativeLauncher!=null){
                if(!executableLauncher||!files.ContainsKey(nativeLauncher)||!LocalRuntimePackage.ValidLauncherName(nativeLauncher))
                    throw new InvalidDataException("Invalid Linux launcher");
                File.SetUnixFileMode(Path.Combine(stage,nativeLauncher),executable);
            }
            foreach(var directory in Directory.EnumerateDirectories(stage,"*",SearchOption.AllDirectories).OrderByDescending(x=>x.Length))LinuxSourceFiles.FlushDirectory(directory);
            LinuxSourceFiles.FlushDirectory(stage);LinuxSourceFiles.PublishDirectory(stage,root);LinuxSourceFiles.FlushDirectory(parent);
        }
        else if(OperatingSystem.IsWindows())
        {
            var pins=new List<SafeFileHandle>();
            try
            {
                WindowsFixtureFiles.PinNtfsParent(root,pins,pinDirectory:true);
                using var identity=WindowsIdentity.GetCurrent();WindowsFixtureFiles.CreatePrivateDirectory(stage,identity.User??throw new IOException("Windows account has no SID"));
                using(var stagePin=WindowsFixtureFiles.Open(stage,true,pinDirectory:true))WriteTree(stage,files);
                Directory.Move(stage,root);
            }
            finally{foreach(var pin in pins)pin.Dispose();}
        }
        else throw new PlatformNotSupportedException();
    }
    static void WriteTree(string root,IReadOnlyDictionary<string,byte[]> files)
    {
        foreach(var pair in files)
        {
            if(!Relative(pair.Key))throw new InvalidDataException("Package output path differs");
            string path=NativePath(root,pair.Key),parent=Path.GetDirectoryName(path)!;
            var parts=Path.GetRelativePath(root,parent).Split(Path.DirectorySeparatorChar);
            string current=root;
            foreach(string part in parts.Where(part=>part!="."))
            {
                current=Path.Combine(current,part);if(Directory.Exists(current))continue;
                if(OperatingSystem.IsWindows())WindowsFixtureFiles.CreateFreshDirectory(current);
                else if(OperatingSystem.IsLinux())LinuxSourceFiles.CreatePrivateDirectory(current);
                else throw new PlatformNotSupportedException();
            }
            WriteFile(path,pair.Value);
        }
    }
}
