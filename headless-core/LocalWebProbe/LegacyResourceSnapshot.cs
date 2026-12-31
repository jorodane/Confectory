using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Selected immutable native v1 copies only. No sidecar or identity
// migration; never call a legacy writer or infer a resource's path.
internal static class LegacyResourceSnapshot
{
    const string Catalog=".confectory/resources.v1.json",Identity=".confectory/project-identity.json";
    internal sealed record Request(string Manifest,string Digest);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    static bool Hex(string? text)=>text is {Length:64}&&text.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static JsonObject Object(JsonNode? value,params string[] fields)
    {
        var row=value?.AsObject()??throw new InvalidDataException("Legacy resource record required");
        if(row.Count!=fields.Length||fields.Any(field=>!row.ContainsKey(field)))throw new InvalidDataException("Legacy resource fields differ");
        return row;
    }
    static string Text(JsonNode? node)=>node?.GetValue<string>()??throw new InvalidDataException("Legacy resource text required");
    internal static string Kind(string name,string type)
    {
        string ext=name[(name.LastIndexOf('.')+1)..].ToLowerInvariant();
        return type.StartsWith("image/",StringComparison.OrdinalIgnoreCase)||new[]{"png","jpg","jpeg","webp","gif","svg","bmp","avif"}.Contains(ext)?"image":
            new[]{"glb","gltf","obj","fbx","stl","ply","blend","dae","3ds","usd","usdz"}.Contains(ext)?"mesh":
            type.StartsWith("text/",StringComparison.OrdinalIgnoreCase)||new[]{"pdf","txt","md","json","csv","doc","docx","ppt","pptx","xls","xlsx","odt","rtf","yaml","yml"}.Contains(ext)?"document":"file";
    }
    internal static ManagedResourceLedger.ExportCopy Read(Request request,ReconstructionInputs inputs,string destination)
    {
        if(!Hex(request.Digest)||inputs.Selection is null)throw new InvalidDataException("Exact legacy resource digest and admitted project required");
        string manifest=Path.GetFullPath(request.Manifest),root=Path.GetDirectoryName(manifest)!;
        LocalEditorPackage.RequireFresh(destination,root);
        string manifestName=Path.GetFileName(manifest),metadata=Path.Combine(root,".confectory");
        if(manifestName!=Path.GetFileName(inputs.Selection.Project))throw new InvalidDataException("Legacy manifest identity differs");
        void Sidecars()
        {
            if(new DirectoryInfo(metadata).LinkTarget is not null)throw new IOException("Legacy metadata link refused");
            // The original Layout store may override name, parent or bytes.
            // Reject its entire family rather than silently flattening it.
            if(Directory.EnumerateFileSystemEntries(metadata).Any(path=>
                Path.GetFileName(path).StartsWith("resource-",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Legacy resource sidecars require a separate migration");
        }
        ManagedResourceLedger.ExportCopy Capture(Func<string,byte[]> observe)
        {
            Sidecars();
            var source=observe(manifestName);
            if(!source.AsSpan().SequenceEqual(inputs.Files[inputs.Selection.Project]))throw new InvalidDataException("Legacy manifest differs from admission");
            var native=new Parser(LegacyRead.Decode(source),"<legacy-resource-manifest>").ParseManifest();
            var identity=Object(JsonNode.Parse(observe(Identity)),"version","projectId","manifest","namespace");
            string project=Text(identity["projectId"]);
            if(identity["version"]!.GetValue<int>()!=1||!ManagedResourceLedger.Id(project)||Text(identity["manifest"])!=manifest||Text(identity["namespace"])!=native.Namespace)
                throw new InvalidDataException("Legacy project identity differs");
            var bytes=observe(Catalog);
            if(Hash(bytes)!=request.Digest)throw new InvalidDataException("Legacy resource receipt digest differs");
            var saved=Object(JsonNode.Parse(bytes),"version","project","manifest","items","receipt");
            if(saved["version"]!.GetValue<int>()!=1||Text(saved["project"])!=project||Text(saved["manifest"])!=manifest||
                saved["items"] is not JsonArray items||items.Count>ManagedResourceLedger.CountLimit)
                throw new InvalidDataException("Unsupported legacy resource envelope");
            var result=new List<ManagedResourceLedger.FileCopy>();var ids=new HashSet<string>();var commands=new HashSet<string>();
            var proofs=new Dictionary<string,JsonObject>();int total=0;
            foreach(var entry in items)
            {
                var row=Object(entry,"id","name","type","size","hash","modifiedAt","data","kind","createdAt","import");
                var item=new ManagedResourceLedger.Item(Text(row["id"]),Text(row["name"]),Text(row["type"]),row["size"]!.GetValue<int>(),Text(row["hash"]),row["modifiedAt"]!.GetValue<long>(),Text(row["data"]));
                var proof=Object(row["import"],"command","digest","base");string command=Text(proof["command"]),basis=Text(proof["base"]),digest=Text(proof["digest"]);
                if(!ids.Add(item.Id)||!commands.Add(command)||!ManagedResourceLedger.ValidRequest(new("",0,command,item))||
                    (total+=item.Size)>ManagedResourceLedger.TotalLimit||basis!="missing"&&!Hex(basis)||!Hex(digest)||
                    Text(row["kind"])!=Kind(item.Name,item.Type)||!DateTimeOffset.TryParseExact(Text(row["createdAt"]),"O",System.Globalization.CultureInfo.InvariantCulture,System.Globalization.DateTimeStyles.None,out _))
                    throw new InvalidDataException("Legacy resource identity, byte budget, or metadata differs");
                var original=new JsonObject();
                foreach(string field in new[]{"id","name","type","size","hash","modifiedAt","data"})original[field]=row[field]!.DeepClone();
                var intent=new JsonObject{["revision"]=basis,["command"]=command,["item"]=original};
                if(Hash(Encoding.UTF8.GetBytes(intent.ToJsonString()))!=digest)throw new InvalidDataException("Legacy import proof differs");
                proofs.Add(item.Id,proof);result.Add(new(item,item.Name,null));
            }
            if(saved["receipt"] is { } last)
            {
                var receipt=Object(last,"command","digest","base","id");
                if(!proofs.TryGetValue(Text(receipt["id"]),out var proof)||new[]{"command","digest","base"}.Any(field=>Text(receipt[field])!=Text(proof[field])))
                    throw new InvalidDataException("Legacy final receipt differs");
            }
            return new(0,[],result.ToArray());
        }
        if(OperatingSystem.IsWindows())
        {
            using var reader=new WindowsProjectSource(root,Path.GetFullPath(destination));
            var result=Capture(reader.Observe);reader.VerifyCurrent();Sidecars();return result;
        }
        if(OperatingSystem.IsLinux())
        {
            var facts=new Dictionary<string,LinuxSourceFiles.Fact>(StringComparer.Ordinal);
            var result=Capture(relative=>{if(!OperatingSystem.IsLinux())throw new PlatformNotSupportedException();string path=Path.Combine(root,relative);var fact=LinuxSourceFiles.CaptureImportSource(path);facts.Add(path,fact);return fact.Bytes;});
            foreach(var pair in facts)if(!LinuxSourceFiles.Same(pair.Value,LinuxSourceFiles.CaptureImportSource(pair.Key)))throw new IOException("Legacy resource observation changed");
            Sidecars();return result;
        }
        throw new PlatformNotSupportedException();
    }
}
