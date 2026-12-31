using System.Text.Json.Nodes;

namespace Confectory.Core;

public sealed partial class Builder
{
    // Only the approved desktop publisher opts into this contract. In particular
    // a legacy BuildFixed still means an embedded catalogue, even without Home.
    public const string FixedDataLayout = "dotnet-fixed-external-data-v2";
    public long? PublicationRevision { get; init; }
    // Non-executable, confirmed instance data. Only the desktop publisher
    // supplies this section. An absent section keeps the old linker input.
    public JsonObject? PublicationValues { get; init; }

    private string ApplicationKey(string layout, bool mods, string source, List<string>? integrated,
        string[] references, JsonObject? preview)
    {
        return JsonData.Digest(new {
            format="desktop-code-v1", layout, Target, mods, Tool.Identity, Generation.Abi,
            source, integrated, preview,
            references=references.Select(path=>new {name=Path.GetFileName(path),hash=JsonData.HashBytes(File.ReadAllBytes(path))}).ToArray()
        });
    }

    // A compiler capsule contains only target-produced executable files. No
    // user values, dependency copies, relocation commands or previous launch trees.
    private JsonObject LinkApplication(string key, string work, string[] references, string catalog,
        bool integrated, bool preview, Func<JsonObject> link)
    {
        bool linux=Tool.Info["mode"]!.ToString()=="linux";
        var names=new Dictionary<string,string> {
            ["application"]="Confectory.App.dll", ["runtimeconfig"]="Confectory.App.runtimeconfig.json"
        };
        if(linux)names.Add("launcher","run");
        bool cached=selectUnit!=null && implementationCache!=cache;
        if(cached)selectUnit!(key);
        var unit=cached?implementationCache.Get(key):null;
        JsonObject result;
        if(unit is null)
        {
            result=link();
            if(cached)
            {
                implementationCache.Produce(key,folder=>{
                    var files=new JsonObject();
                    foreach(var (kind,name) in names)
                    {
                        string from=Path.Combine(work,name);
                        if(result["artifacts"]?[kind]?.ToString()!=from||new FileInfo(from).LinkTarget!=null)
                            throw new BuildError("TOOL_PROTOCOL","Unexpected desktop link output");
                        string dest=Path.Combine(folder,name);
                        File.Copy(from,dest);
                        files[kind]=dest;
                    }
                    return files;
                });
            }
        }
        else
        {
            var artifacts=new JsonObject();
            foreach(var (kind,name) in names)
            {
                if(!unit.TryGetValue(kind,out string? from)||Path.GetFileName(from)!=name)
                    throw new BuildError("TOOL_PROTOCOL","Incomplete desktop link unit");
                string dest=Path.Combine(work,name);
                File.Copy(from,dest);
                artifacts[kind]=dest;
            }
            foreach(string from in references)
                File.Copy(from,Path.Combine(work,Path.GetFileName(from)));
            if(preview) File.Copy(Path.Combine(work,"sources",ConnectionPresentationResource.Name),
                Path.Combine(work,ConnectionPresentationResource.Name));
            string path=Path.Combine(work,"public-linkage.json");
            File.Copy(catalog,path);
            artifacts["publicCatalog"]=path;
            result=new JsonObject { ["artifacts"]=artifacts,
                ["run"]=linux?new JsonArray(Path.Combine(work,"run")):
                    new JsonArray(Tool.Info["dotnet"]!.ToString(),Path.Combine(work,"Confectory.App.dll")) };
            Statistics.ReusedFinalLinks++;
        }
        if(integrated)
        {
            if(references.Length!=0||unit==null&&result["compilerTransport"]?["projectReferences"]?.GetValue<int>()!=0)
                throw new BuildError("FIXED_LAYOUT","Integrated code must be self-contained");
            result["fixedLayout"]=FixedDataLayout;
            result["compilerTransport"]??=new JsonObject{["projectReferences"]=0};
        }
        // Bind this launch to the exact data bytes, not just a matching schema.
        // The approved image/receipt protects both files; the independent entry
        // detects damaged or mixed publications, not a replaced trusted publisher.
        string config=Path.Combine(work,names["runtimeconfig"]);
        var options=JsonNode.Parse(File.ReadAllBytes(config))!.AsObject();
        string revision=PublicationRevision!.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        string stamp=key+":"+revision+":"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(catalog)));
        options.Add("confectoryPublication",stamp);
        JsonData.AtomicWrite(config,options);
        return result;
    }

    private static string VerificationSource(bool values)=> !values ? VerifyData : VerificationPrefix+"""
        var data=global::System.IO.File.ReadAllBytes(DataFile("public-linkage.json"));
        """+"\n"+VerificationCheck+"""
        using var catalog=global::System.Text.Json.JsonDocument.Parse(data);
        global::System.AppContext.SetData("Confectory.Publication.Values.v1",catalog.RootElement.GetProperty("instanceValues").Clone());
        }
        """;
    private const string VerificationPrefix="""
        {
            string DataFile(string name)
            {
                string file=global::System.IO.Path.Combine(global::System.AppContext.BaseDirectory,name);
                if(new global::System.IO.FileInfo(file).LinkTarget!=null)throw new global::System.IO.InvalidDataException("Linked runtime data");
                return file;
            }
            using var config=global::System.Text.Json.JsonDocument.Parse(global::System.IO.File.ReadAllBytes(DataFile("Confectory.App.runtimeconfig.json")));
            var stamp=config.RootElement.GetProperty("confectoryPublication").GetString()!.Split(':');
        """+"\n";
    private const string VerifyData=VerificationPrefix+"""
            using var data=global::System.IO.File.OpenRead(DataFile("public-linkage.json"));
        """+"\n"+VerificationCheck+"    }";
    private const string VerificationCheck="""
            if(stamp.Length!=3||stamp[0]!="@KEY@"||!long.TryParse(stamp[1],global::System.Globalization.NumberStyles.None,global::System.Globalization.CultureInfo.InvariantCulture,out _)||
               stamp[2]!=global::System.Convert.ToHexString(global::System.Security.Cryptography.SHA256.HashData(data)))
                throw new global::System.IO.InvalidDataException("Runtime data does not match this publication");
        """+"\n";
}
