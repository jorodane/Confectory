using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using Confectory.Core;
using Confectory.Headless.Core;
using Confectory.Headless.Legacy;

// Optional owner-local validated replay receipt, not another source of truth.
// Existing complete frames remain authoritative; no truncation/GC on any
// checkpoint path. Only the exclusive host writer creates these generations.
internal sealed class ConfirmedJournalCheckpoint(string store,TargetJournalDirectory directory,string scope)
{
    const string Authority="checkpoint-authority-v1";
    const string Prefix="checkpoint-generation-";
    const int Chunk=1024*1024;
    readonly string root=Path.GetFullPath(store);
    readonly string validationIdentity=Identity(store,scope);
    internal sealed record Load(RevisionCheckpointInput? Input,string Status);
    static string Name(long revision)=>Prefix+revision.ToString("D20",CultureInfo.InvariantCulture);

    // Bind the actual loaded application/validator and parser modules.
    // Normal software updates, runtime changes, baseline or store changes
    // invalidate the optional acceleration; never a project DLL read.
    static string Identity(string store,string scope)
    {
        var modules=new[]{typeof(ConfirmedJournalCheckpoint).Assembly,typeof(RevisionJournal).Assembly,typeof(RevisionValue).Assembly,
            typeof(Registry).Assembly,typeof(LegacyRead).Assembly,typeof(Confectory.Headless.Contracts.IReadOnlyData).Assembly,
            typeof(Microsoft.CodeAnalysis.SyntaxNode).Assembly,typeof(Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree).Assembly,
            typeof(System.Text.Json.JsonSerializer).Assembly,typeof(object).Assembly};
        return JsonData.Digest(new{version="confirmed-checkpoint-scalar-replay-v2",store=Path.GetFullPath(store),scope,
            framework=RuntimeInformation.FrameworkDescription,host=OperatingSystem.IsWindows()?"windows":"linux",architecture=RuntimeInformation.ProcessArchitecture.ToString(),
            modules=modules.Distinct().OrderBy(a=>a.FullName,StringComparer.Ordinal).Select(a=>new{a.FullName,module=a.ManifestModule.ModuleVersionId}).ToArray()});
    }

    static void RequirePrivateDirectory(string path)
    {
        var info=new DirectoryInfo(path);
        if(!info.Exists||info.LinkTarget is not null||(info.Attributes&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Private unlinked checkpoint directory required");
        if(OperatingSystem.IsLinux())
        {
            LinuxSourceFiles.RequireDirectories(path);
            if(File.GetUnixFileMode(path)!=(UnixFileMode.UserRead|UnixFileMode.UserWrite|UnixFileMode.UserExecute))
                throw new IOException("Private checkpoint directory permissions required");
        }
        else if(OperatingSystem.IsWindows())RequireWindowsDirectory(path);
        else throw new PlatformNotSupportedException();
    }
    [SupportedOSPlatform("windows")]
    static void RequireWindowsDirectory(string path)
    {
        using var handle=WindowsFixtureFiles.Open(path,true,pinDirectory:true);
        RequireWindowsSecurity(new DirectoryInfo(WindowsLocalPath.Native(path)).GetAccessControl());
    }
    [SupportedOSPlatform("windows")]
    static void RequireWindowsSecurity(FileSystemSecurity acl)
    {
        using var owner=WindowsIdentity.GetCurrent();var rules=acl.GetAccessRules(true,true,typeof(SecurityIdentifier));
        if(!Equals(acl.GetOwner(typeof(SecurityIdentifier)),owner.User)||!acl.AreAccessRulesProtected||rules.Count!=1||
            rules[0] is not FileSystemAccessRule {AccessControlType:AccessControlType.Allow} rule||!Equals(rule.IdentityReference,owner.User))
            throw new IOException("Private checkpoint ACL required");
    }

    static byte[] ReadPrivate(string path,int maximum)
    {
        if(OperatingSystem.IsLinux())
        {
            var fact=LinuxSourceFiles.CaptureImportSource(path);
            if((fact.Stat.Mode&0x1ff)!=(int)(UnixFileMode.UserRead|UnixFileMode.UserWrite)||fact.Bytes.Length>maximum)
                throw new IOException("Private checkpoint file or byte budget differs");
            return fact.Bytes;
        }
        if(OperatingSystem.IsWindows())
        {
            using var stream=WindowsFixtureFiles.ReadHandle(path);
            RequireWindowsSecurity(stream.GetAccessControl());
            return WindowsFixtureFiles.Capture(stream,maxBytes:maximum).Bytes;
        }
        throw new PlatformNotSupportedException();
    }

    string[] Generations()
    {
        directory.VerifyDirectory();
        var entries=Directory.EnumerateFileSystemEntries(root,Prefix+"*").Order(StringComparer.Ordinal).ToArray();
        if(entries.Length>128)throw new IOException("Checkpoint generation budget");
        foreach(string path in entries)
        {
            string name=Path.GetFileName(path);
            if(name.Length!=Prefix.Length+20||
                !long.TryParse(name.AsSpan(Prefix.Length),NumberStyles.None,CultureInfo.InvariantCulture,out long revision)||revision<=0||name!=Name(revision))
                throw new IOException("Unexpected checkpoint generation identity");
        }
        return entries;
    }

    byte[] Key(bool create,string[] generationPaths)
    {
        string path=Path.Combine(root,Authority);
        if(create&&!Directory.Exists(path)&&!File.Exists(path)&&new DirectoryInfo(path).LinkTarget is null)
        {
            if(generationPaths.Length!=0)throw new IOException("Existing checkpoint evidence has no authority");
            byte[] key=RandomNumberGenerator.GetBytes(32);
            try{LocalEditorPackage.Publish(path,new Dictionary<string,byte[]>{{"key.bin",key}});}
            finally{CryptographicOperations.ZeroMemory(key);}
        }
        RequirePrivateDirectory(path);
        if(!Directory.EnumerateFileSystemEntries(path).Select(Path.GetFileName).SequenceEqual(new[]{"key.bin"}))
            throw new IOException("Checkpoint authority occupants differ");
        var result=ReadPrivate(Path.Combine(path,"key.bin"),32);
        if(result.Length!=32)throw new IOException("Checkpoint authority size differs");
        RequirePrivateDirectory(path);directory.VerifyDirectory();
        return result;
    }

    public Load TryLoad()
    {
        byte[]? key=null;
        try
        {
            var generations=Generations();
            if(generations.Length==0)return new(null,"absent");
            string path=generations[^1];RequirePrivateDirectory(path);
            key=Key(false,generations);
            var parts=Directory.EnumerateFileSystemEntries(path).Order(StringComparer.Ordinal).ToArray();
            if(parts.Length is <1 or >64)throw new IOException("Checkpoint part budget");
            using var bytes=new MemoryStream();
            for(int i=0;i<parts.Length;i++)
            {
                if(Path.GetFileName(parts[i])!=$"part-{i:D4}.bin")throw new IOException("Checkpoint part identity differs");
                byte[] part=ReadPrivate(parts[i],Chunk);
                if(part.Length==0||i+1<parts.Length&&part.Length!=Chunk)throw new IOException("Incomplete checkpoint part");
                bytes.Write(part);
            }
            if(bytes.Length>RevisionJournal.MaxCheckpointBytes)throw new IOException("Checkpoint byte budget");
            RequirePrivateDirectory(path);directory.VerifyDirectory();
            long revision=long.Parse(Path.GetFileName(path).AsSpan(Prefix.Length),CultureInfo.InvariantCulture);
            var input=new RevisionCheckpointInput(bytes.ToArray(),key,validationIdentity,revision);
            key=null; // transferred to the owning startup call
            return new(input,"candidate");
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException or ArgumentException or PlatformNotSupportedException or System.Security.SecurityException)
        {
            return new(null,"invalid");
        }
        finally{if(key is not null)CryptographicOperations.ZeroMemory(key);}
    }

    public object Publish(RevisionJournal journal)
    {
        directory.VerifyDirectory();
        if(journal.IsUncertain||journal.Revision<=0)throw new IOException("Certain confirmed revision required");
        var generations=Generations();
        if(generations.Length>=128)throw new IOException("Checkpoint generation budget");
        string destination=Path.Combine(root,Name(journal.Revision));
        if(Directory.Exists(destination)||File.Exists(destination)||new DirectoryInfo(destination).LinkTarget is not null)
            throw new IOException("Checkpoint generation already exists; evidence retained");
        byte[] key=Key(true,generations);
        try
        {
            byte[] envelope=journal.CaptureCheckpoint(key,validationIdentity);
            var files=new Dictionary<string,byte[]>();
            for(int offset=0,index=0;offset<envelope.Length;offset+=Chunk,index++)
                files.Add($"part-{index:D4}.bin",envelope.AsSpan(offset,Math.Min(Chunk,envelope.Length-offset)).ToArray());
            directory.VerifyDirectory();LocalEditorPackage.Publish(destination,files);
            // Independently read the actual published generation using its
            // normal startup reader. No cleanup or replacement on mismatch.
            var reopened=TryLoad();
            try
            {
                if(reopened.Input is not { } input||input.ExpectedRevision!=journal.Revision||
                    !input.Envelope.AsSpan().SequenceEqual(envelope)||!CryptographicOperations.FixedTimeEquals(input.Key,key))
                    throw new IOException("Published checkpoint evidence differs");
            }
            finally{if(reopened.Input is { } read)CryptographicOperations.ZeroMemory(read.Key);}
            return new{revision=journal.Revision,bytes=envelope.Length,parts=files.Count,historyRetained=true};
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }
}
