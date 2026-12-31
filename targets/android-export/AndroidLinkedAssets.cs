using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;

// Shared by the host export and the offline bundler. Only native document
// edges published by this project's target can name a managed file.
internal static class AndroidLinkedAssets
{
    internal const string Manifest = "ProjectData/project-resources.json";
    internal const string Prefix = "ProjectData/assets/";
    internal sealed record Reference(string Id,string Hash,string Kind);

    internal static bool PathAllowed(string path) => path == Manifest ||
        path.StartsWith(Prefix,StringComparison.Ordinal) && Regex.IsMatch(path[Prefix.Length..],@"\A[0-9a-f]{32}\z");

    internal static Reference[] References(JsonNode catalog)
    {
        var selected=new SortedDictionary<string,Reference>(StringComparer.Ordinal);
        void Include(JsonNode value,string kind)
        {
            var reference=new Reference(value["id"]!.GetValue<string>(),value["hash"]!.GetValue<string>(),kind);
            if(!PathAllowed(Prefix+reference.Id)||!Regex.IsMatch(reference.Hash,@"\A[0-9a-f]{64}\z")||
                !selected.TryAdd(reference.Id,reference)&&selected[reference.Id]!=reference||selected.Count>64)
                throw new InvalidDataException("Conflicting or invalid linked Android resource");
        }
        foreach(var element in catalog["elements"]!.AsArray())
        {
            string? parent=element!["parent"]?.ToString();
            if(parent is not ("Confectory.RenderAuthoring::RenderDefinitionDocument" or "Confectory.MeshAuthoring::PartDocument"))continue;
            var field=element["metadataValues"]?["document"];
            if(element["kind"]?.ToString()!="object"||field?["origin"]?.ToString()!=element["id"]!.ToString())
                throw new InvalidDataException("Expected an owned native asset document");
            var doc=JsonNode.Parse(field!["value"]!.GetValue<string>())!;
            if(parent=="Confectory.MeshAuthoring::PartDocument")
            {
                foreach(var part in doc["parts"]!.AsArray())
                    foreach(var layer in part!["layers"]!.AsArray())Include(layer!["mesh"]!,"mesh");
            }
            else
            {
                var obj=doc["object"]!;
                if(obj["picture"] is {} picture)Include(picture,"image");
                if(obj["pictureTracks"] is JsonArray tracks)
                    foreach(var track in tracks)
                        foreach(var frame in track!["frames"]!.AsArray())Include(frame!["picture"]!,"image");
            }
        }
        return selected.Values.ToArray();
    }

    // Produce MSBuild input only from canonical names. Never import the
    // supplied project file, wildcard paths, display names or an extra file.
    internal static string Items(JsonNode catalog,long revision,IReadOnlyDictionary<string,byte[]> files)
    {
        var expected=References(catalog);
        int actual=files.Keys.Count(PathAllowed);
        if(revision<0)throw new InvalidDataException("Missing resource revision");
        if(actual==0&&expected.Length==0&&revision==0)return ""; // previous empty export
        if(actual!=expected.Length+1||!files.TryGetValue(Manifest,out var manifest)||manifest.Length>262144)
            throw new InvalidDataException("Android resource closure differs");
        var index=JsonNode.Parse(manifest)!;
        var rows=index["resources"]!.AsArray();
        if(index["schemaVersion"]!.GetValue<int>()!=1||index["revision"]!.GetValue<long>()!=revision||rows.Count!=expected.Length)
            throw new InvalidDataException("Android resource manifest differs");
        var paths=new List<string>{Manifest};
        int total=0;
        for(int i=0;i<expected.Length;i++)
        {
            var row=rows[i]!;var asset=expected[i];string path=Prefix+asset.Id;
            if(row["id"]?.ToString()!=asset.Id||row["hash"]?.ToString()!=asset.Hash||row["kind"]?.ToString()!=asset.Kind||
                !files.TryGetValue(path,out var bytes)||bytes.Length is <1 or >524288||(total+=bytes.Length)>4194304||
                row["size"]!.GetValue<int>()!=bytes.Length||JsonData.HashBytes(bytes)!=asset.Hash)
                throw new InvalidDataException("Android resource identity, kind or digest differs");
            paths.Add(path);
        }
        return string.Join("\n",paths.Select(path=>$"<EmbeddedResource Include=\"{path}\" LogicalName=\"{path["ProjectData/".Length..]}\" />"));
    }
}
