using Confectory.Core;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

// Offline host operation. A new catalog is published, never replacing an
// existing catalog, creating an overlay, or authorizing execution.
internal static class LocalHomeRegistration
{
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web){WriteIndented=true};
    static string Full(string path)
    {
        if(!Path.IsPathFullyQualified(path))throw new ArgumentException("Select absolute host paths");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }
    static bool Within(string root,string path)
    {
        string relative=Path.GetRelativePath(root,path);
        return relative=="."||!Path.IsPathRooted(relative)&&relative!=".."&&!relative.StartsWith(".."+Path.DirectorySeparatorChar,StringComparison.Ordinal);
    }
    static bool Overlap(string a,string b)=>Within(a,b)||Within(b,a);
    internal static void Register(string catalogPath,string folder,string storePath,string id,string label,string destination,string? confirmed,bool frameRuntime)
    {
        string catalog=Full(catalogPath),source=Full(folder),store=Full(storePath),output=Full(destination);
        if(!Regex.IsMatch(id,@"\A[a-z][a-z0-9-]{0,31}\z",RegexOptions.CultureInvariant)||label.Length is <1 or >128||label.Any(char.IsControl))
            throw new ArgumentException("Bounded project ID and display name required");
        if(new FileInfo(catalog).Length>65536)throw new InvalidDataException("Home catalog exceeds byte limit");
        var prior=File.ReadAllBytes(catalog);
        var config=JsonSerializer.Deserialize<LocalProjectHome.Catalog>(prior,Web)??throw new InvalidDataException("Existing Home catalog required");
        if(config.Projects is not {Length:<8}||config.Projects.Any(p=>p.Id==id))throw new InvalidDataException("Duplicate or excess Home project");
        // Provider and LAN enrollment are separate administrative operations.
        // Preserve existing catalog unchanged; don't implicitly migrate a card ledger
        // keyed by the old project membership.
        if(config.Lan is not null||config.AgentConnections is not null||config.GlobalHelpers is not null)
            throw new InvalidDataException("Registration requires a local-only Home catalog; provider/LAN catalog migration is separate");
        var occupied=new List<string>{catalog};
        if(config.HomeCards is not null)occupied.Add(Full(config.HomeCards));
        foreach(var p in config.Projects)
        {
            occupied.Add(Full(p.Root));occupied.Add(Full(p.Store));
            if(p.RuntimeExportRoot is not null)occupied.Add(Full(p.RuntimeExportRoot));
            if(p.SourceExportRoot is not null)occupied.Add(Full(p.SourceExportRoot));
            if(p.RuntimeCheckpointRoot is not null)occupied.Add(Full(p.RuntimeCheckpointRoot));
            foreach(var pack in p.ReusablePacks??[])occupied.Add(Full(pack.Root));
            foreach(var pack in p.LocalPacks??[])
            {
                occupied.Add(Full(pack.Root));
                foreach(var dep in pack.Dependencies??[])occupied.Add(Full(dep.Root));
            }
        }
        var proposed=new[]{source,store,output};
        for(int i=0;i<proposed.Length;i++)
            if(occupied.Any(path=>Overlap(path,proposed[i]))||proposed.Take(i).Any(path=>Overlap(path,proposed[i])))
                throw new IOException("Selected source, store and catalog output must be independent of existing catalog paths");
        LocalEditorPackage.RequireFresh(store,source);
        LocalEditorPackage.RequireFresh(output,source);
        if(OperatingSystem.IsLinux())
        {
            LinuxSourceFiles.RequireDirectories(Path.GetDirectoryName(store)!);
            LinuxSourceFiles.RequireDirectories(Path.GetDirectoryName(output)!);
        }
        else if(OperatingSystem.IsWindows())
        {
            var pins=new List<SafeFileHandle>();
            try{WindowsFixtureFiles.PinNtfsParent(store,pins,pinDirectory:true);WindowsFixtureFiles.PinNtfsParent(output,pins,pinDirectory:true);}
            finally{foreach(var pin in pins)pin.Dispose();}
        }
        else throw new PlatformNotSupportedException();
        string project=Path.Combine(source,ReconstructionInputs.ProjectFile);
        var baseline=JsonSerializer.Deserialize<TargetProjectBaseline>(TargetProjectBaseline.Import(source,project,store,
            approved:true,authored:true,objectSchema:ObjectCreationSpec.MultiScope))!;
        string approval=baseline.Reconstruction?.Approval??throw new InvalidDataException("Exact source approval unavailable");
        string? cards=config.HomeCards is null?null:Path.Combine(output,"cards");
        var updated=config with{Projects=[..config.Projects,new(id,label,source,store,project,approval,FrameRuntime:frameRuntime)],HomeCards=cards};
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(updated,Web);
        if(bytes.Length>65536)throw new InvalidDataException("Updated Home catalog exceeds byte limit");
        string review=JsonData.Digest(new{prior=Convert.ToHexString(SHA256.HashData(prior)),source,store,output,id,label,approval});
        // Preserve existing registration digests. A host opting in to the
        // cooperative frame protocol must review this specific mode too.
        if(frameRuntime)review=JsonData.Digest(new{registration=review,frameRuntime});
        if(confirmed is not null)
        {
            if(confirmed!=review)throw new InvalidDataException("Exact registration review differs");
            if(!File.ReadAllBytes(catalog).AsSpan().SequenceEqual(prior))throw new IOException("Original Home catalog changed during registration");
            LocalEditorPackage.Publish(output,new Dictionary<string,byte[]>{{"catalog.json",bytes}});
        }
        Console.WriteLine(JsonSerializer.Serialize(new{approval=review,sourceApproval=approval,project=baseline.Name,
            catalog=Path.Combine(output,"catalog.json"),source,store,frameRuntime,registered=confirmed is not null,cardScopeChanged=cards is not null,compiled=false,executed=false},Web));
    }
}
