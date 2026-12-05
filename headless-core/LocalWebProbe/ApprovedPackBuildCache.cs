using Confectory.Core;
using Confectory.Headless.Legacy;

// Host-process-only, optional explicit Build cache. The old Planner and
// Builder still select all inputs and compute their normal artifact keys.
// A source capsule gives an unchanged imported pack an actual stable #line
// path; never normalize that path out of generated C# or its compiler key.
internal sealed class ApprovedPackBuildCache : IDisposable
{
    internal sealed record Request(string Root,string? PriorDigest);
    readonly TargetJournalDirectory owner;
    readonly FileStream? windowsLease;
    readonly string root;
    readonly Dictionary<string,string> prior;
    readonly Dictionary<string,byte[]> captured=new(PathComparer);
    static StringComparer PathComparer=>OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
    static bool Within(string parent,string path)
    {
        string relative=Path.GetRelativePath(parent,path);
        return relative=="."||(!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal));
    }
    public string Artifacts=>Path.Combine(root,"artifacts");

    public ApprovedPackBuildCache(Request request)
    {
        root=Path.GetFullPath(request.Root);
        owner=TargetJournalDirectory.Open(root,create:request.PriorDigest is null);
        try
        {
            // Windows private directory handle pins the root; use the existing
            // exclusive journal handle solely as an empty cache-writer lease.
            if(OperatingSystem.IsWindows())windowsLease=owner.OpenJournal(request.PriorDigest is null);
            VerifyOwner();
            prior=Observe();
            if(request.PriorDigest is null&&prior.Count!=0)throw new IOException("Unexpected fresh pack cache entries");
            if(request.PriorDigest is not null&&Digest(prior)!=request.PriorDigest)
                throw new IOException("Approved pack cache evidence changed; retry with a fresh Build");
            Directory.CreateDirectory(Artifacts);
            Directory.CreateDirectory(Path.Combine(root,"sources"));
        }
        catch{windowsLease?.Dispose();owner.Dispose();throw;}
    }

    // Enumerate only the private cache, never original project sources.
    // Fail closed on unexpected links, nonregular leaves or budget excess.
    void VerifyOwner()
    {
        owner.VerifyDirectory();
        if(windowsLease is not null)
        {
            owner.VerifyJournal(windowsLease);
            if(windowsLease.Length!=0)throw new IOException("Unexpected cache lease contents");
        }
    }
    Dictionary<string,string> Observe()
    {
        VerifyOwner();
        var result=new Dictionary<string,string>(StringComparer.Ordinal);
        long total=0;
        void Walk(string directory,int depth)
        {
            if(depth>48)throw new IOException("Pack cache directory budget");
            foreach(string path in Directory.EnumerateFileSystemEntries(directory).Order(StringComparer.Ordinal))
            {
                string relative=Path.GetRelativePath(root,path).Replace('\\','/');
                if(OperatingSystem.IsLinux()&&relative==".writer"||windowsLease is not null&&relative=="confirmed.journal")continue; // verified lease
                if(result.Count>=12000)throw new IOException("Pack cache entry budget");
                var attrs=File.GetAttributes(path);
                if((attrs&FileAttributes.ReparsePoint)!=0||new FileInfo(path).LinkTarget is not null)
                    throw new IOException("Linked pack cache evidence");
                if((attrs&FileAttributes.Directory)!=0){result.Add(relative+"/","directory");Walk(path,depth+1);continue;}
                if(OperatingSystem.IsLinux())
                {
                    var fact=LinuxSourceFiles.CaptureImportSource(path);total+=fact.Bytes.Length;
                    result.Add(relative,JsonData.Digest(new{fact.Stat.DeviceMajor,fact.Stat.DeviceMinor,fact.Stat.Inode,fact.Stat.Mode,fact.Stat.Uid,fact.Stat.Gid,bytes=JsonData.HashBytes(fact.Bytes)}));
                }
                else if(OperatingSystem.IsWindows())
                {
                    var fact=WindowsFixtureFiles.CapturePath(path);total+=fact.Bytes.Length;
                    result.Add(relative,JsonData.Digest(new{fact.Id,fact.Attributes,security=JsonData.HashBytes(fact.Security),bytes=JsonData.HashBytes(fact.Bytes)}));
                }
                else throw new PlatformNotSupportedException();
                if(total>128*1024*1024)throw new IOException("Pack cache byte budget");
            }
        }
        Walk(root,0);
        VerifyOwner();
        return result;
    }
    static string Digest(Dictionary<string,string> files)=>JsonData.Digest(files.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new[]{p.Key,p.Value}).ToArray());

    public string Prepare(string manifest,Registry registry,Dictionary<string,byte[]> files)
    {
        var project=new Parser(LegacyRead.Decode(files[manifest]),manifest).ParseManifest();
        string projectRoot=Path.GetDirectoryName(manifest)!;
        // Only disjoint, captured, native registered pack roots. Keep the
        // tool pack and any root/shared directory in the original job tree.
        var roots=registry.Paths.ToDictionary(p=>p.Key,p=>Path.GetDirectoryName(p.Value)!,StringComparer.Ordinal);
        bool changed=false;
        foreach(string ns in project.Registry.Keys.ToArray())
        {
            if(!roots.TryGetValue(ns,out string? packRoot)||!Within(projectRoot,packRoot)||PathComparer.Equals(packRoot,projectRoot)||
                roots.Any(p=>p.Key!=ns&&p.Key!=project.Namespace&&!PathComparer.Equals(p.Value,packRoot)&&Within(p.Value,packRoot))||
                project.Elements.Values.Any(x=>Within(packRoot,Path.GetFullPath(Path.Combine(projectRoot,x.Path)))))
                continue;
            // Local pack graph materialization may put registered dependency
            // roots below a parent pack. Preserve that entire exact subtree
            // as one capsule; never sever a parent-owned relative path. Same
            // directory ambiguities and target-tool groups stay isolated.
            var group=roots.Where(p=>p.Key!=project.Namespace&&Within(packRoot,p.Value)).OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray();
            if(group.Select(p=>p.Value).Distinct(PathComparer).Count()!=group.Length||
                group.Any(p=>registry.Packs[p.Key].Elements.Values.Any(x=>x.Kind=="buildtarget")))
                continue;
            var tree=files.Where(p=>Within(packRoot,p.Key)).ToDictionary(p=>Path.GetRelativePath(packRoot,p.Key).Replace('\\','/'),p=>p.Value,StringComparer.Ordinal);
            var registrations=group.ToDictionary(p=>p.Key,p=>Path.GetRelativePath(packRoot,registry.Paths[p.Key]).Replace('\\','/'),StringComparer.Ordinal);
            if(registrations.Values.Any(path=>!tree.ContainsKey(path)))continue;
            // Pack grammar resolves owned sources relative to its manifest.
            // The tree is all exact captured files under that disjoint root.
            string hash=JsonData.Digest(new{registrations,files=tree.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new[]{p.Key,JsonData.HashBytes(p.Value)}).ToArray()});
            string capsule=Path.Combine(root,"sources",hash);
            if(!Directory.Exists(capsule))LocalEditorPackage.Publish(capsule,tree);
            foreach(var (relative,bytes) in tree)
            {
                string path=Path.GetFullPath(Path.Combine(capsule,relative));
                if(!captured.TryAdd(path,bytes))throw new InvalidDataException("Duplicate pack capsule path");
            }
            foreach(var (name,relativeManifest) in registrations)
                project.Registry[name]=project.Registry[name] with {Path=Path.Combine(capsule,relativeManifest)};
            changed=true;
        }
        VerifySources();
        if(!changed)return manifest;
        // Separate compile-only manifest; exact original reconstruction and
        // its independently validated semantic snapshot remain intact.
        string compile=Path.Combine(projectRoot,".approved-build-"+Guid.NewGuid().ToString("N")+".cproj");
        files.Add(compile,files[manifest]);
        OverlayBuild.WriteNativeManifest(compile,files,project);
        return compile;
    }

    // Development-only source capsules. A file's original namespace and
    // relative path participate alongside its exact bytes; moving a source
    // cannot accidentally keep the old CallerFilePath. Never borrow an
    // uncaptured file or normalize generated source paths.
    public string PrepareFunctionBody(string projectManifest,Element implementation,Body body,string path,Dictionary<string,byte[]> files)
    {
        if(captured.TryGetValue(path,out var alreadyCaptured))
        {
            if(!File.ReadAllBytes(path).AsSpan().SequenceEqual(alreadyCaptured))throw new IOException("Selected imported body changed");
            return path;
        }
        string projectRoot=Path.GetDirectoryName(projectManifest)!;
        if(!Within(projectRoot,path)||!files.TryGetValue(path,out var bytes))
            throw new IOException("Selected development body not captured");
        string relative=Path.GetRelativePath(projectRoot,path).Replace('\\','/');
        string hash=JsonData.Digest(new{project=PackPaths.Namespace(implementation.Id),body.Origin,relative,bytes=JsonData.HashBytes(bytes)});
        string capsule=Path.Combine(root,"sources","body-"+hash);
        if(!Directory.Exists(capsule))LocalEditorPackage.Publish(capsule,new Dictionary<string,byte[]>{{relative,bytes}});
        string actual=Path.GetFullPath(Path.Combine(capsule,relative));
        if(!captured.TryAdd(actual,bytes)&&!captured[actual].AsSpan().SequenceEqual(bytes))
            throw new IOException("Prepared body evidence differs");
        VerifySource(actual,bytes);
        return actual;
    }

    static void VerifySource(string path,byte[] bytes)
    {
        if(!PathComparer.Equals(PackPaths.Resolve(path),path))
            throw new IOException("Pack capsule path changed");
        byte[] actual=OperatingSystem.IsLinux()?LinuxSourceFiles.CaptureImportSource(path).Bytes:
            OperatingSystem.IsWindows()?WindowsFixtureFiles.CapturePath(path).Bytes:throw new PlatformNotSupportedException();
        if(!actual.AsSpan().SequenceEqual(bytes))throw new IOException("Pack capsule source changed");
    }

    void VerifySources()
    {
        foreach(var (path,bytes) in captured)VerifySource(path,bytes);
    }

    public string Verify()
    {
        VerifySources();
        var current=Observe();
        if(prior.Any(p=>!current.TryGetValue(p.Key,out string? value)||value!=p.Value))
            throw new IOException("Previously approved pack cache content changed");
        return Digest(current);
    }
    public void Dispose(){windowsLease?.Dispose();owner.Dispose();}
}
