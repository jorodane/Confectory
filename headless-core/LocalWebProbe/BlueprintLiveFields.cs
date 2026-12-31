using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A source project must already depend on this exact pack. This neither
// installs a provider nor makes its untyped object ABI generally callable.
internal sealed partial record ReconstructionInputs
{
    internal (Registry Registry,string Reader)? LiveReader()
    {
        if(Selection is not {} selected)return null;
        var manifests=CatalogManifests().ToArray();
        var (pack,path)=manifests.Skip(1).SingleOrDefault(p=>p.Manifest.Namespace=="Confectory.ObjectModel");
        if(pack==null||!manifests[0].Manifest.Dependencies.TryGetValue(pack.Namespace,out var version)||version.Version!=pack.Version)return null;
        byte[] Read(string file)=>Files[ApprovedPath(DeclarationInventory.DirectoryPart(path),file,Path.GetExtension(file))];
        try{
            NativePackRequirements.ObjectModel(pack,Path.GetFileName(path),Read);
            var stats=new BuildStatistics();
            string root=Path.Combine(PackPaths.Resolve(Path.GetTempPath()),"confectory-live-fields-"+Guid.NewGuid().ToString("N"));
            return (new Registry(Path.Combine(root,selected.Project),Documents.ForCapturedTree(stats,root,Files),stats),LegacyRead.Decode(Read("Read.celem")));
        }
        catch(Exception e) when(e is InvalidDataException or KeyNotFoundException or BuildError){return null;}
    }
}

internal sealed partial class NominalTypeCatalog
{
    (Registry Registry,string Reader)? live;
    internal string? LiveReader(string graph)=>live is {} l&&PackPaths.Namespace(graph)==l.Registry.Project.Namespace?l.Reader:null;
    internal sealed record LiveField(string ObjectId,string Name,string Id,string Hash,string Type,string[] Dependencies);
    readonly Dictionary<string,LiveField[]> liveFields=new(StringComparer.Ordinal);
    internal LiveField[] LiveFields(string schema)
    {
        if(live is not {} source)return [];
        if(liveFields.TryGetValue(schema,out var cached))return cached;
        var registry=source.Registry;
        var result=new List<LiveField>();
        foreach(var obj in declarations.Values.Where(e=>e.Kind=="object"&&PackPaths.Namespace(e.Id)==registry.Project.Namespace)
            .OrderBy(e=>e.Id,StringComparer.Ordinal)){
            if(result.Count>=256)break;
            JsonObject owner,contract;
            try{
                owner=RuntimeObjectContracts.Describe(registry,obj.Id);
                if(!owner["schemas"]!.AsArray().Any(id=>id!.ToString()==schema))continue;
                contract=RuntimeObjectContracts.DescribeReference(registry,schema);
            }catch(BuildError){continue;}
            var dependencies=owner["dependencies"]!.AsArray().Select(x=>x!.ToString()).ToArray();
            foreach(var row in contract["fields"]!.AsArray().OfType<JsonObject>()){
                if(row["supported"]?.GetValue<bool>()!=true||row["kind"]!.ToString() is not ("general" or "enum" or "compound")||
                    !owner["fields"]!.AsArray().Any(field=>JsonNode.DeepEquals(field,row)))continue;
                result.Add(new(obj.Id,row["name"]!.ToString(),row["id"]!.ToString(),row["hash"]!.ToString(),row["clrType"]!.ToString(),dependencies));
                if(result.Count==256)break;
            }
        }
        return liveFields[schema]=result.ToArray();
    }
}
