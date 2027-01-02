using Confectory.Core;
using Confectory.Headless.Legacy;
using System.Security.Cryptography;
using System.Text.Json;

// Optional exact-build memo for enrolled local owners. One authenticated
// image per desktop target and compatible owner generation. Neither a grant nor a command survives restart.
internal sealed class OwnerBuildImage
{
    sealed record Bundle(SceneExperiment.Cache Receipt);
    readonly string root;
    readonly byte[] key;
    const int Limit=4*1024*1024; // LinuxSourceFiles.CaptureImportSource
    internal OwnerBuildImage(string secret,string project,string store,string? templateApproval)
    {
        root=Path.Combine(store,"build-images-v2");
        byte[] bytes=Convert.FromHexString(secret);
        try
        {
            key=HMACSHA256.HashData(bytes,JsonSerializer.SerializeToUtf8Bytes(
                new{purpose="confectory-owner-build-v2",project,store,core=typeof(Builder).Module.ModuleVersionId,
                    dotnet=typeof(DotNetToolEnvironment).Module.ModuleVersionId}));
            // A compiler-only update may leave both runtime module IDs intact.
            // A local template approval binds the embedded tool closure even
            // before the owner picks any optional packs. Never admit units,
            // action memos or images authenticated for a previous compiler.
            if(templateApproval!=null)
                key=HMACSHA256.HashData(key,Convert.FromHexString(templateApproval));
        }
        finally{CryptographicOperations.ZeroMemory(bytes);}
    }
    // One active job per project. Bound replacement to 64 slots with four probes;
    // a collision is a miss, never authority to use the other tool's units.
    // The slot and tag are opaque. Nothing can be located by an MCP argument.
    (string Path,byte[] Tag,byte[] Auth) ActionLocation(string identity,bool shared=false)
    {
        byte[] tag=HMACSHA256.HashData(key,JsonSerializer.SerializeToUtf8Bytes(new{
            purpose=shared?"project-closure-v1":"action-identity-v1",identity,legacy=typeof(ActionUnits).Module.ModuleVersionId,
            host=typeof(OwnerBuildImage).Module.ModuleVersionId}));
        (string Path,byte[] Tag,byte[] Auth) LocationFor(int slot)=>
            (Path.Combine(root,(shared?"closure-":"action-")+slot.ToString("x2")+".memo"),tag,
                HMACSHA256.HashData(key,new byte[]{0x41,0x43,0x54,shared?(byte)2:(byte)1,(byte)slot}));
        int home=tag[0]&63;
        for(int i=0;i<4;i++){
            var candidate=LocationFor((home+i)&63);
            if(new FileInfo(candidate.Path).LinkTarget!=null||!File.Exists(candidate.Path))return candidate;
            var previous=ActionData(candidate.Path,candidate.Auth);
            if(CryptographicOperations.FixedTimeEquals(previous.AsSpan(32,32),tag))return candidate;
        }
        return LocationFor(home);
    }

    static byte[] ActionData(string file,byte[] auth)
    {
        byte[] data=Read(file);
        if(data.Length is <=64 or >ActionUnits.WireLimit||
           !CryptographicOperations.FixedTimeEquals(data.AsSpan(0,32),HMACSHA256.HashData(auth,data.AsSpan(32))))
            throw new InvalidDataException("Private compiler inventory differs");
        return data;
    }

    internal ActionUnits.Unit[]? ActionLookup(string identity,out string source)
    {
        source="miss";
        try
        {
            if(!Directory.Exists(root))return null;
            using var dir=TargetJournalDirectory.Open(root,false);
            var (file,tag,auth)=ActionLocation(identity);
            if(!File.Exists(file))return null;
            var data=ActionData(file,auth);
            if(!CryptographicOperations.FixedTimeEquals(tag,data.AsSpan(32,32)))return null;
            var items=JsonSerializer.Deserialize<ActionUnits.Unit[]>(data.AsSpan(64))??throw new InvalidDataException();
            ActionUnits.Check(items);
            dir.VerifyDirectory();
            source="disk";
            // Supply only candidate DLLs. A restart always reconstructs the
            // current call, compiler fingerprint and complete dependency keys.
            return items;
        }
        catch(Exception e) when(Miss(e)){source="rejected";return null;}
    }

    // A bounded, authenticated dependency proof alongside the existing DLL
    // inventory. No dispatch entry, inputs, caller grants, handles or history.
    internal sealed record ValueProof(long Revision,long JournalLength,string Snapshot,string Compiler,string LinkDigest);
    static string ValueKey(string shelf)=>JsonData.Digest(new{scope="action-values-v1",shelf});
    internal ValueProof? ReadValueProof(string shelf)
    {
        try
        {
            if(!Directory.Exists(root))return null;
            using var dir=TargetJournalDirectory.Open(root,false);
            var (file,tag,auth)=ActionLocation(ValueKey(shelf),true);
            if(!File.Exists(file))return null;
            var data=ActionData(file,auth);
            if(!CryptographicOperations.FixedTimeEquals(tag,data.AsSpan(32,32)))return null;
            var proof=JsonSerializer.Deserialize<ValueProof>(data.AsSpan(64));
            dir.VerifyDirectory();
            return proof is {Revision:>0,JournalLength:>0,Snapshot.Length:64,Compiler.Length:64,LinkDigest.Length:64}?proof:null;
        }
        catch(Exception e) when(Miss(e)){return null;}
    }
    internal string RememberValueProof(string shelf,ValueProof proof)=>
        StoreInventory(ValueKey(shelf),JsonSerializer.SerializeToUtf8Bytes(proof),true);

    // This is the linker inventory of a public function. It contains no
    // registration, tool ID, invocation, arguments, receiver or user data.
    // An exact snapshot is still required to replay its public ABI. Other
    // revisions must regenerate the closure and match each unit independently.
    sealed record PublicImage(long Revision,string Basis,string Compiler,string? Tool,
        Confectory.Headless.Legacy.SharedLegacyClosure Abi,ActionUnits.Unit[] Units);

    internal ActionUnits.Packet? PublicLookup(string identity,HelperAction tool,out string state)
    {
        state="miss";
        try
        {
            if(!Directory.Exists(root))return null;
            using var dir=TargetJournalDirectory.Open(root,false);
            var (file,tag,auth)=ActionLocation(identity,true);
            if(!File.Exists(file))return null;
            var bytes=ActionData(file,auth);
            if(!CryptographicOperations.FixedTimeEquals(tag,bytes.AsSpan(32,32)))return null;
            var image=JsonSerializer.Deserialize<PublicImage>(bytes.AsSpan(64))??throw new InvalidDataException();
            ActionUnits.Check(image.Units);
            var abi=image.Abi;
            if(abi.Module!=null||abi.Function!=tool.Function||abi.Target!=tool.Target||
               abi.Binaries.Length!=image.Units.Length||image.Units.Length==0||
               abi.Binaries.Any(b=>!image.Units.Any(u=>u.Key==b.Id&&u.Hash==b.Hash&&b.Name=="HC_"+u.Key))||
               !abi.Binaries.Any(b=>b.Role=="link"&&b.Name==abi.Entry))
                throw new InvalidDataException("Public implementation inventory mismatch");
            dir.VerifyDirectory();
            state=image.Revision==tool.Revision?"public-abi":"public-units";
            return new(image.Units,image.Revision==tool.Revision?
                new ActionUnits.Entry(image.Basis,image.Compiler,Shared:abi,Tool:image.Tool):null);
        }
        catch(Exception e) when(Miss(e)){state="rejected";return null;}
    }

    internal string RememberPublic(string identity,HelperAction tool,ActionUnits.Report report)
    {
        if(report.Prepared is not {Typed:null,References:null,Shared:{Module:null} abi} descriptor||
           abi.Function!=tool.Function||abi.Target!=tool.Target||
           abi.Binaries.Length!=report.Units.Length||abi.Binaries.Length==0||
           abi.Binaries.Any(b=>!report.Units.Any(u=>u.Key==b.Id&&u.Hash==b.Hash)))return "none";
        var image=new PublicImage(tool.Revision,descriptor.Basis,descriptor.Compiler,descriptor.Tool,abi,report.Units);
        return StoreInventory(identity,JsonSerializer.SerializeToUtf8Bytes(image),true);
    }

    internal string RememberAction(string identity,ActionUnits.Unit[] items)
    {
        try
        {
            ActionUnits.Check(items);
            if(items.Length==0)return "empty";
            // Never persist the dispatch entry, request, result, registration or receipt.
            return StoreInventory(identity,JsonSerializer.SerializeToUtf8Bytes(items),false);
        }
        catch(Exception e) when(Miss(e)){return "skipped";}
    }
    string StoreInventory(string identity,byte[] payload,bool shared)
    {
        try
        {
            if(payload.Length>ActionUnits.WireLimit-64)return "limit";
            using var dir=TargetJournalDirectory.Open(root,!Directory.Exists(root));
            var (file,tag,auth)=ActionLocation(identity,shared);
            if(new FileInfo(file).LinkTarget!=null||Directory.Exists(file))return "blocked";
            bool exists=File.Exists(file);
            if(exists){
                var old=ActionData(file,auth);
                if(CryptographicOperations.FixedTimeEquals(tag,old.AsSpan(32,32))&&
                    payload.AsSpan().SequenceEqual(old.AsSpan(64)))return "unchanged";
            }
            var data=new byte[payload.Length+64];
            tag.CopyTo(data,32);
            payload.CopyTo(data,64);
            HMACSHA256.HashData(auth,data.AsSpan(32),data.AsSpan(0,32));
            Store(file,data,exists,dir);
            if(OperatingSystem.IsLinux())LinuxSourceFiles.FlushDirectory(root);
            return "saved";
        }
        catch(Exception e) when(Miss(e)){return "skipped";}
    }

    // Keep the original v2 paths as the first choice. An engine change
    // changes the authentication key. An unverifiable manifest can equally
    // be damage or another owner's, so never replace or migrate its bytes.
    // Probe bounded siblings, preferring an authenticated hit over any gap.
    static readonly string[] Generations=["",".1",".2",".3"];
    static bool Vacant(string path)=>!File.Exists(path)&&!Directory.Exists(path)&&new FileInfo(path).LinkTarget==null;
    (string File,Bundle? Existing) Locate(string target)
    {
        if(target is not ("linux" or "windows" or "portable"))throw new InvalidDataException();
        string? vacant=null;
        foreach(string suffix in Generations)
        {
            string file=Path.Combine(root,target+suffix+".image");
            if(Vacant(file)){vacant??=file;continue;}
            if(!File.Exists(file)||new FileInfo(file).LinkTarget!=null)continue;
            try
            {
                var candidate=Decode(Read(file));
                if(candidate.Receipt?.Target==target)return (file,candidate);
            }
            catch(InvalidDataException){ /* foreign or malformed slot */ }
        }
        return (vacant??throw new InvalidDataException("No available owner image slot"),null);
    }
    static byte[] Read(string path)=>OperatingSystem.IsLinux()?LinuxSourceFiles.CaptureImportSource(path).Bytes:
        OperatingSystem.IsWindows()?WindowsFixtureFiles.CapturePath(path).Bytes:throw new PlatformNotSupportedException();
    static bool Miss(Exception e)=>e is IOException or InvalidDataException or UnauthorizedAccessException or
        CryptographicException or JsonException or InvalidOperationException or NotSupportedException or ArgumentException;
    Bundle Decode(byte[] data)
    {
        if(data.Length is <=32 or >Limit||!CryptographicOperations.FixedTimeEquals(
            data.AsSpan(0,32),HMACSHA256.HashData(key,data.AsSpan(32))))
            throw new InvalidDataException("Owner build evidence differs");
        return JsonSerializer.Deserialize<Bundle>(data.AsSpan(32))??throw new InvalidDataException();
    }
    Bundle Load(string basis,string target)
    {
        using var dir=TargetJournalDirectory.Open(root,false);
        var bundle=Locate(target).Existing??throw new InvalidDataException("Owner image unavailable");
        var receipt=bundle.Receipt;
        if(receipt.Root!=""||receipt.Target!=target||receipt.SnapshotDigest!=basis||
            receipt.SelectionDigest!=DotNetToolEnvironment.Stamp(DotNetToolEnvironment.FindSdk()))
            throw new InvalidDataException("Build inputs changed");
        dir.VerifyDirectory();
        return bundle;
    }
    // No executable paths or base64 DLLs in the signed manifest. Objects are
    // immutable and shared by digest. Bound each read by the platform capture
    // limit, and authenticate the complete file before publishing for launch.
    static void Store(string path,ReadOnlySpan<byte> data,bool replace,TargetJournalDirectory dir)
    {
        string pending=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid().ToString("N")+".part");
        bool created=false;
        try
        {
            var options=new FileStreamOptions{Mode=FileMode.CreateNew,Access=FileAccess.Write,Share=FileShare.None};
            if(OperatingSystem.IsLinux())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
            using(var stream=new FileStream(pending,options))
            {
                created=true;
                stream.Write(data);
                stream.Flush(true);
            }
            dir.VerifyDirectory();
            File.Move(pending,path,replace);
            created=false;
        }
        finally{if(created)try{File.Delete(pending);}catch(IOException){}}
    }
    Dictionary<string,byte[]> Objects(SceneExperiment.Cache receipt,TargetJournalDirectory dir,
        Dictionary<string,byte[]>? publish=null)
    {
        Dictionary<string,byte[]> result=new(StringComparer.Ordinal);
        long total=0;
        if(receipt.Files.Length is <1 or >128)throw new InvalidDataException("Artifact count");
        foreach(var row in receipt.Files)
        {
            if(row.Size is <0 or >32*1024*1024||(total+=row.Size)>128*1024*1024||
                row.Sha256.Length!=64||!row.Sha256.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("Artifact identity");
            var bytes=publish==null?new byte[row.Size]:publish[row.Name];
            for(int offset=0;offset<row.Size;offset+=Limit)
            {
                var part=bytes.AsSpan(offset,Math.Min(Limit,row.Size-offset));
                string path=Path.Combine(root,row.Sha256+"-"+(offset/Limit).ToString(System.Globalization.CultureInfo.InvariantCulture)+".blob");
                if(publish!=null&&!File.Exists(path))Store(path,part,false,dir);
                byte[] saved=Read(path);
                if(saved.Length!=part.Length)throw new InvalidDataException("Artifact length");
                if(publish==null)saved.AsSpan().CopyTo(part);
                else if(!part.SequenceEqual(saved))throw new InvalidDataException("Existing artifact differs");
            }
            if(JsonData.HashBytes(bytes)!=row.Sha256)throw new InvalidDataException("Artifact bytes differ");
            result.Add(row.Name,bytes);
        }
        dir.VerifyDirectory();
        return result;
    }
    // The only persisted compiler admission is an authenticated content
    // inventory. No path or compiler command is accepted from its contents.
    // The child must still validate the entire private inventory under its
    // writer lease and compute the selected compiler keys anew.
    string Units(string suffix)=>Path.Combine(root,"confectory-approved-pack-cache-units"+suffix);
    string Stamp(string suffix)=>Path.Combine(root,"units"+suffix+".index");
    byte[] UnitProof(ReadOnlySpan<byte> digest)
        => HMACSHA256.HashData(HMACSHA256.HashData(key,"compiler-inventory-v1"u8),digest);
    string ReadUnits(string suffix)
    {
        byte[] data=Read(Stamp(suffix));
        if(data.Length!=96||!CryptographicOperations.FixedTimeEquals(data.AsSpan(0,32),UnitProof(data.AsSpan(32))))
            throw new InvalidDataException("Unit evidence differs");
        return System.Text.Encoding.ASCII.GetString(data,32,64);
    }
    internal ApprovedPackBuildCache.Request? OpenUnits()
    {
        try
        {
            using var dir=TargetJournalDirectory.Open(root,!Directory.Exists(root));
            ApprovedPackBuildCache.Request? fresh=null;
            foreach(string suffix in Generations)
            {
                string stamp=Stamp(suffix),units=Units(suffix);
                if(Vacant(stamp))
                {
                    if(Vacant(units))fresh??=new(units,null);
                    continue;
                }
                if(!File.Exists(stamp)||new FileInfo(stamp).LinkTarget!=null)continue;
                string prior;
                try { prior=ReadUnits(suffix); }
                catch(InvalidDataException){continue;}
                dir.VerifyDirectory();
                // The cache writer still verifies the directory, inventory,
                // and selected DLLs. Never retry a failed inventory as fresh.
                Console.WriteLine("HOME_OWNER_UNITS admitted");
                return new(units,prior);
            }
            dir.VerifyDirectory();
            Console.WriteLine(fresh==null?"HOME_OWNER_UNITS session-only":
                fresh.Root==Units("")?"HOME_OWNER_UNITS new":"HOME_OWNER_UNITS isolated-new");
            return fresh;
        }
        catch(Exception e) when(Miss(e)){return null;}
    }
    internal void CommitUnits(ApprovedPackBuildCache.Request request,string digest)
    {
        string? suffix=Array.Find(Generations,s=>request.Root==Units(s));
        if(suffix==null||digest.Length!=64||!digest.All(char.IsAsciiHexDigit))return;
        try
        {
            using var dir=TargetJournalDirectory.Open(root,false);
            string stamp=Stamp(suffix);
            if(request.PriorDigest==null?!Vacant(stamp):ReadUnits(suffix)!=request.PriorDigest)return;
            if(request.PriorDigest==digest)return;
            var bytes=System.Text.Encoding.ASCII.GetBytes(digest);
            Store(stamp,[..UnitProof(bytes),..bytes],request.PriorDigest!=null,dir);
            if(OperatingSystem.IsLinux())LinuxSourceFiles.FlushDirectory(root);
        }
        catch(Exception e) when(Miss(e)){Console.WriteLine("HOME_OWNER_UNITS skipped");}
    }
    // At most one active job per project. Keep suspect objects for
    // diagnosis, but do not make the next explicit Build depend on them.
    readonly HashSet<string> rejected=new(StringComparer.Ordinal);
    internal SceneExperiment.Cache? Lookup(string basis,string target)
    {
        try{return !rejected.Contains(target)&&Directory.Exists(root)?Load(basis,target).Receipt:null;}
        catch(Exception e) when(Miss(e)){return null;}
    }
    // Called only after the normal job approval. Never execute a cache path.
    internal SceneExperiment.Cache Materialize(SceneExperiment.Cache approved)
    {
        try{return Restore(approved);}
        catch(Exception e) when(Miss(e)){rejected.Add(approved.Target);throw;}
    }
    SceneExperiment.Cache Restore(SceneExperiment.Cache approved)
    {
        var bundle=Load(approved.SnapshotDigest,approved.Target);
        if(bundle.Receipt!=approved&&JsonData.Digest(bundle.Receipt)!=JsonData.Digest(approved))
            throw new InvalidDataException("Owner build changed after selection");
        string parent=Path.Combine(Path.GetTempPath(),"confectory-home-snapshot-"+Guid.NewGuid().ToString("N"));
        using var outer=TargetJournalDirectory.Open(parent,true);
        string work=Path.Combine(parent,"confectory-reconstruction-"+Guid.NewGuid().ToString("N"));
        using var inner=TargetJournalDirectory.Open(work,true);
        var cache=approved with{Root=Path.Combine(work,"scene-artifact")};
        using var dir=TargetJournalDirectory.Open(root,false);
        LocalEditorPackage.Publish(cache.Root,Objects(bundle.Receipt,dir),approved.Target=="linux");
        _=SceneExperiment.Read(cache,cache.SnapshotDigest,cache.Target);
        return cache;
    }
    // Never evict the previous working image or another launch's inputs.
    // Fall back to ephemeral builds when the per-project store fills up.
    bool Fits(SceneExperiment.Cache cache)
    {
        long remaining=256L*1024*1024;
        int count=4096;
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in new DirectoryInfo(root).EnumerateFiles("*.blob"))
        {
            if(--count<0||file.LinkTarget!=null||(remaining-=file.Length)<0)return false;
            names.Add(file.Name);
        }
        foreach(var row in cache.Files)
            for(int offset=0;offset<row.Size;offset+=Limit)
                if(names.Add(row.Sha256+"-"+(offset/Limit).ToString(System.Globalization.CultureInfo.InvariantCulture)+".blob")&&
                   (--count<0||(remaining-=Math.Min(Limit,row.Size-offset))<0))return false;
        return true;
    }
    internal void Remember(SceneExperiment.Cache cache)
    {
        try
        {
            var files=SceneExperiment.Read(cache,cache.SnapshotDigest,cache.Target);
            byte[] payload=JsonSerializer.SerializeToUtf8Bytes(new Bundle(cache with{Root=""}));
            if(payload.Length>Limit-32)return;
            using var dir=TargetJournalDirectory.Open(root,!Directory.Exists(root));
            var (file,existing)=Locate(cache.Target);
            bool exists=existing!=null;
            if(!Fits(cache)){Console.WriteLine("HOME_OWNER_IMAGE budget");return;}
            Objects(cache,dir,files);
            if(OperatingSystem.IsLinux())LinuxSourceFiles.FlushDirectory(root);
            var signed=new byte[32+payload.Length];
            HMACSHA256.HashData(key,payload).CopyTo(signed,0);
            payload.CopyTo(signed,32);
            Store(file,signed,exists,dir);
            if(OperatingSystem.IsLinux())LinuxSourceFiles.FlushDirectory(root);
            rejected.Remove(cache.Target);
            Console.WriteLine("HOME_OWNER_IMAGE saved");
        }
        catch(Exception e) when(Miss(e)){Console.WriteLine("HOME_OWNER_IMAGE skipped");}
    }
}
