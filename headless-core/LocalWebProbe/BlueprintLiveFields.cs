using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A source project must already depend on this exact pack. This neither
// installs a provider nor makes its untyped object ABI generally callable.
internal sealed partial record ReconstructionInputs
{
    internal (Registry Registry,string Reader,string Setter)? LiveReader()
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
            return (new Registry(Path.Combine(root,selected.Project),Documents.ForCapturedTree(stats,root,Files),stats),LegacyRead.Decode(Read("Read.celem")),LegacyRead.Decode(Read("Set.celem")));
        }
        catch(Exception e) when(e is InvalidDataException or KeyNotFoundException or BuildError){return null;}
    }
}

internal sealed partial class NominalTypeCatalog
{
    (Registry Registry,string Reader,string Setter)? live;
    internal string? LiveReader(string graph)=>live is {} l&&PackPaths.Namespace(graph)==l.Registry.Project.Namespace?l.Reader:null;
    internal string? LiveSetter(string graph)=>live is {} l&&PackPaths.Namespace(graph)==l.Registry.Project.Namespace?l.Setter:null;
    internal sealed record LiveLink(string Destination,string Contract);
    internal sealed record LiveField(string ObjectId,string Name,string Id,string Hash,string Type,string[] Dependencies,LiveLink? Link=null);
    readonly Dictionary<string,LiveField[]> liveFields=new(StringComparer.Ordinal);
    readonly Dictionary<string,JsonObject[]> destinations=new(StringComparer.Ordinal);
    JsonObject[] Destinations(Registry registry,string schema)
    {
        if(destinations.TryGetValue(schema,out var cached))return cached;
        var found=new List<JsonObject>();
        foreach(var obj in declarations.Values.Where(e=>e.Kind=="object"&&PackPaths.Namespace(e.Id)==registry.Project.Namespace)
            .OrderBy(e=>e.Id,StringComparer.Ordinal)){
            try{
                var owner=RuntimeObjectContracts.Describe(registry,obj.Id);
                if(owner["schemas"]!.AsArray().Any(id=>id!.ToString()==schema))found.Add(owner);
            }catch(BuildError){continue;}
            if(found.Count==256)break;
        }
        return destinations[schema]=found.ToArray();
    }

    internal LiveField[] LiveFields(string schema)
    {
        if(live is not {} source)return [];
        if(liveFields.TryGetValue(schema,out var cached))return cached;
        var registry=source.Registry;
        var result=new List<LiveField>();var links=new List<LiveField>();
        foreach(var obj in declarations.Values.Where(e=>e.Kind=="object"&&PackPaths.Namespace(e.Id)==registry.Project.Namespace)
            .OrderBy(e=>e.Id,StringComparer.Ordinal)){
            if(result.Count>=256&&links.Count>=256)break;
            JsonObject owner,contract;
            try{
                owner=RuntimeObjectContracts.Describe(registry,obj.Id);
                if(!owner["schemas"]!.AsArray().Any(id=>id!.ToString()==schema))continue;
                contract=RuntimeObjectContracts.DescribeReference(registry,schema);
            }catch(BuildError){continue;}
            var dependencies=owner["dependencies"]!.AsArray().Select(x=>x!.ToString()).ToArray();
            foreach(var row in contract["fields"]!.AsArray().OfType<JsonObject>()){
                if(row["supported"]?.GetValue<bool>()!=true||
                    !owner["fields"]!.AsArray().Any(field=>JsonNode.DeepEquals(field,row)))continue;
                if(row["kind"]!.ToString()=="reference"&&links.Count<256){
                    string target=row["type"]!.ToString();
                    JsonObject expected;
                    try{expected=RuntimeObjectContracts.DescribeReference(registry,target);}
                    catch(BuildError){continue;}
                    string type=InformationReferences.Type(target)+(row["cardinality"]!.ToString()=="multiple"?"[]":"");
                    string exact=expected.ToJsonString();
                    foreach(var endpoint in Destinations(registry,target)){
                        var owners=dependencies.Append(obj.Id).Concat(expected["dependencies"]!.AsArray().Select(n=>n!.ToString()))
                            .Concat(endpoint["dependencies"]!.AsArray().Select(n=>n!.ToString())).Append(endpoint["id"]!.ToString())
                            .Distinct(StringComparer.Ordinal).ToArray();
                        links.Add(new(obj.Id,row["name"]!.ToString(),row["id"]!.ToString(),row["hash"]!.ToString(),
                            type,owners,new(endpoint["id"]!.ToString(),exact)));
                        if(links.Count==256)break;
                    }
                }
                if(result.Count>=256||row["kind"]!.ToString() is not ("general" or "enum" or "compound"))continue;
                result.Add(new(obj.Id,row["name"]!.ToString(),row["id"]!.ToString(),row["hash"]!.ToString(),row["clrType"]!.ToString(),dependencies));
            }
        }
        return liveFields[schema]=[..result,..links];
    }
}
