using System.Runtime.Versioning;
using System.Security.Principal;
using System.Text.Json;
using System.Text.RegularExpressions;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;

// Host-only creation, using the existing ProjectManager's fresh destination
// convention. The directory is published as a unit; existing contents are
// never replaced. Ordinary Save still belongs to the confirmed overlay.
internal static class LocalProjectInitialization
{
    public static void Create(string directory,string name,bool example=false,bool emit=true,string? emptyPack=null,bool viewPacks=false,bool includeFunctions=false)
    {
        if(!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z",RegexOptions.CultureInvariant))
            throw new ArgumentException("Project name must be a bounded identifier");
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string parent=Path.GetDirectoryName(root)??throw new IOException("Select a new project directory under an existing parent");
        if(Directory.Exists(root)||File.Exists(root)||new DirectoryInfo(root).LinkTarget is not null)
            throw new IOException("New project directory must not exist");
        if(!DeclarationInventory.WindowsComponent(Path.GetFileName(root)))
            throw new IOException("Project directory name must be portable");
        string ns="Project."+name;
        var files=example?ReconstructionInputs.EditorExampleFiles(ns):ReconstructionInputs.InitialProjectFiles(ns);
        if(viewPacks)ProjectViewPacks.Register(files,includeFunctions);
        if(emptyPack is not null)EmptyManagedPack.Add(files,ReconstructionInputs.ProjectFile,emptyPack);
        // Validate the fixed native declarations through the same approved
        // admission before creating anything. Never compile to initialize.
        _=ReconstructionInputs.AdmitApproved(ReconstructionInputs.ProjectFile,null,null,
            path=>files[path.Replace(Path.DirectorySeparatorChar,'/')],null,authored:true,objectSchema:ObjectCreationSpec.MultiScope,managedPacks:emptyPack,managedAuthoring:emptyPack is not null);
        string stage=Path.Combine(parent,".confectory-creating-"+Guid.NewGuid().ToString("N"));
        if(emptyPack is not null||viewPacks)LocalEditorPackage.Publish(root,files);
        else if(OperatingSystem.IsLinux())CreateLinux(parent,root,stage,files);
        else if(OperatingSystem.IsWindows())CreateWindows(root,stage,files);
        else throw new PlatformNotSupportedException("Project initialization requires Linux or Windows");
        if(emit)Console.WriteLine(JsonSerializer.Serialize(new {project=Path.Combine(root,ReconstructionInputs.ProjectFile),
            projectNamespace=ns,targets=new[]{"portable","windows","linux"}}));
    }

    internal static string CreateWorkspace(string directory)
    {
        string root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        string parent=Path.GetDirectoryName(root)??throw new IOException("Select a new example directory under an existing parent");
        if(Directory.Exists(root)||File.Exists(root)||new DirectoryInfo(root).LinkTarget is not null||!DeclarationInventory.WindowsComponent(Path.GetFileName(root)))
            throw new IOException("Workspace directory must be new and portable");
        if(OperatingSystem.IsLinux())
        {LinuxSourceFiles.RequireDirectories(parent);LinuxSourceFiles.CreatePrivateDirectory(root);}
        else if(OperatingSystem.IsWindows())
        {
            var pins=new List<SafeFileHandle>();
            try
            {
                WindowsFixtureFiles.PinNtfsParent(root,pins,pinDirectory:true);
                using var identity=WindowsIdentity.GetCurrent();
                WindowsFixtureFiles.CreatePrivateDirectory(root,identity.User??throw new IOException("Windows account has no SID"));
            }
            finally{foreach(var pin in pins)pin.Dispose();}
        }
        else throw new PlatformNotSupportedException("Editor workspace requires Linux or Windows");
        return root;
    }
    internal static void PrepareEditorProject(string sourceRoot,string manifestPath,string directory,string approval)
    {
        string source=Path.TrimEndingDirectorySeparator(Path.GetFullPath(sourceRoot)),manifest=Path.GetFullPath(manifestPath),
            root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)),store=Path.Combine(root,"managed");
        LocalEditorPackage.RequireFresh(root,source);
        // Explicit exact preflight before creating a workspace. Home repeats
        // admission before first use, so a changed source cannot be adopted.
        var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(TargetProjectBaseline.Import(source,manifest,root,
            approved:true,approval:approval,authored:true,objectSchema:ObjectCreationSpec.MultiScope))!;
        if(baseline.Reconstruction?.Approval!=approval)throw new InvalidDataException("Exact admission approval required");
        CreateWorkspace(root);
        WriteLaunchCatalog(root,source,store,manifest,approval,baseline.Name);
    }

    internal static void PrepareEditorNew(string directory,string name,string? emptyPack=null)
    {
        if(!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z0-9_]{0,63}\z",RegexOptions.CultureInvariant))throw new ArgumentException("Project name must be a bounded identifier");
        if(emptyPack is not null){EmptyManagedPack.RequireName(emptyPack);if(emptyPack.Equals("Project."+name,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("Reusable pack namespace must differ from ProjectPack");}
        string root=CreateWorkspace(directory),source=Path.Combine(root,"project"),store=Path.Combine(root,"managed"),manifest=Path.Combine(source,ReconstructionInputs.ProjectFile);
        Create(source,name,emit:false,emptyPack:emptyPack);
        var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(TargetProjectBaseline.Import(source,manifest,store,approved:true,authored:true,objectSchema:ObjectCreationSpec.MultiScope,managedPacks:emptyPack,managedAuthoring:emptyPack is not null))!;
        WriteLaunchCatalog(root,source,store,manifest,baseline.Reconstruction!.Approval!,name,emptyPack);
    }

    static void WriteLaunchCatalog(string root,string source,string store,string manifest,string approval,string label,string? emptyPack=null)
    {
        string output=CreateWorkspace(Path.Combine(root,"exports")),sourceOutput=CreateWorkspace(Path.Combine(root,"source-packages")),catalogPath=Path.Combine(root,"catalog.json");
        var catalog=new LocalProjectHome.Catalog([new("project",label,source,store,manifest,approval,RuntimeExportRoot:output,SourceExportRoot:sourceOutput,ManagedPacks:emptyPack,ManagedAuthoring:emptyPack is not null)]);
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(catalog,new JsonSerializerOptions(JsonSerializerDefaults.Web){WriteIndented=true});
        using(var file=OperatingSystem.IsWindows()?WindowsOwnedFile.CreateNew(catalogPath):new FileStream(catalogPath,new FileStreamOptions{
            Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite}))
        {file.Write(bytes);file.Flush(true);}
        if(OperatingSystem.IsLinux()){LinuxSourceFiles.FlushDirectory(root);LinuxSourceFiles.FlushDirectory(Path.GetDirectoryName(root)!);}
        Console.WriteLine(JsonSerializer.Serialize(new{catalog=catalogPath,project=manifest,store,approval,exportRoot=output}));
    }

    internal static void PrepareEditorExample(string directory)
    {
        string root=CreateWorkspace(directory),parent=Path.GetDirectoryName(root)!;
        string source=Path.Combine(root,"project"),store=Path.Combine(root,"managed"),manifest=Path.Combine(source,ReconstructionInputs.ProjectFile);
        Create(source,"CounterStudio",example:true,emit:false);
        var baseline=TargetProjectBaseline.Import(source,manifest,store,approved:true,authored:true,objectSchema:ObjectCreationSpec.MultiScope);
        string approval=JsonSerializer.Deserialize<TargetProjectBaseline>(baseline)!.Reconstruction!.Approval??throw new InvalidDataException("Example approval missing");
        string path=Path.Combine(root,"catalog.json");
        var catalog=new LocalProjectHome.Catalog([new("counter","Counter Studio",source,store,manifest,approval)]);
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(catalog,new JsonSerializerOptions(JsonSerializerDefaults.Web){WriteIndented=true});
        using(var file=OperatingSystem.IsWindows()?WindowsOwnedFile.CreateNew(path):new FileStream(path,new FileStreamOptions{
            Mode=FileMode.CreateNew,Access=FileAccess.Write,UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite}))
        {file.Write(bytes);file.Flush(true);}
        if(OperatingSystem.IsLinux()){LinuxSourceFiles.FlushDirectory(root);LinuxSourceFiles.FlushDirectory(parent);}
        Console.WriteLine(JsonSerializer.Serialize(new{catalog=path,project=manifest,store,approval,example="Counter Studio",initialCount=3,optionalAi=false}));
    }

    static void WriteFiles(string stage,Dictionary<string,byte[]> files)
    {
        foreach(var (relative,bytes) in files)
        {
            var path=Path.Combine(stage,relative.Replace('/',Path.DirectorySeparatorChar));
            using var file=OperatingSystem.IsWindows()?WindowsOwnedFile.CreateNew(path):new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
            file.Write(bytes);
            file.Flush(true);
        }
    }

    [SupportedOSPlatform("linux")]
    static void CreateLinux(string parent,string root,string stage,Dictionary<string,byte[]> files)
    {
        LinuxSourceFiles.RequireDirectories(parent);
        LinuxSourceFiles.CreatePrivateDirectory(stage);
        // Preserve a failed stage for inspection, never delete an uncertain
        // occupant or publish a partially written project.
        LinuxSourceFiles.CreatePrivateDirectory(Path.Combine(stage,"build"));
        WriteFiles(stage,files);
        LinuxSourceFiles.FlushDirectory(Path.Combine(stage,"build"));
        LinuxSourceFiles.FlushDirectory(stage);
        LinuxSourceFiles.PublishDirectory(stage,root);
        LinuxSourceFiles.FlushDirectory(parent);
    }

    [SupportedOSPlatform("windows")]
    static void CreateWindows(string root,string stage,Dictionary<string,byte[]> files)
    {
        var pins=new List<SafeFileHandle>();
        try
        {
            WindowsFixtureFiles.PinNtfsParent(root,pins,pinDirectory:true);
            using var identity=WindowsIdentity.GetCurrent();
            WindowsFixtureFiles.CreatePrivateDirectory(stage,identity.User??throw new IOException("Windows account has no SID"));
            using(var stagePin=WindowsFixtureFiles.Open(stage,true,pinDirectory:true))
            {
                string build=Path.Combine(stage,"build");
                WindowsFixtureFiles.CreateFreshDirectory(build);
                using var buildPin=WindowsFixtureFiles.Open(build,true,pinDirectory:true);
                WriteFiles(stage,files);
            }
            // Same parent/volume; Directory.Move refuses an existing
            // destination. Keep the existing parent pins until publication.
            Directory.Move(stage,root);
        }
        finally { foreach(var pin in pins)pin.Dispose(); }
    }
}
