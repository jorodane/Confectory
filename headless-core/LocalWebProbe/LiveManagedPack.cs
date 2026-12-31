using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

// A host approved, empty *new* native pack. No external path, source,
// schema or executable arrives in the registration. The journal record
// is the grant; private reconstruction creates the registered manifest.
internal sealed record LiveManagedPack(string Namespace)
{
    public const string Version="0.1.0";
    public string DirectoryName=>"reusable-"+JsonData.Digest(Namespace)[..16];
    public string RelativeManifest=>DirectoryName+"/pack.cpack";
    public Manifest Manifest()=>new Parser($"pack {Namespace} version \"{Version}\" {{ }}\n",RelativeManifest).ParseManifest();
    public JsonElement Encode()=>JsonSerializer.SerializeToElement(new{owner=Namespace,version=Version});
    public static LiveManagedPack? Decode(JsonElement value)
    {
        try
        {
            if(value.ValueKind!=JsonValueKind.Object||!value.TryGetProperty("owner",out var owner)||owner.GetString() is not { } name)return null;
            EmptyManagedPack.RequireName(name);
            var pack=new LiveManagedPack(name);
            return JsonElement.DeepEquals(pack.Encode(),value)?pack:null;
        }
        catch(Exception e)when(e is ArgumentException or InvalidOperationException){return null;}
    }
    public void Materialize(string projectPath,Dictionary<string,byte[]> files)
    {
        var project=new Parser(LegacyRead.Decode(files[projectPath]),projectPath).ParseManifest();
        string path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(projectPath)!,RelativeManifest));
        var directory=Path.GetDirectoryName(path)!;
        if(project.Registry.Keys.Append(project.Namespace).Concat(project.Dependencies.Keys).Any(id=>id.Equals(Namespace,StringComparison.OrdinalIgnoreCase))||
            files.Keys.Any(file=>file.Equals(directory,StringComparison.OrdinalIgnoreCase)||file.StartsWith(directory+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("New managed pack identity or locator collision");
        project.Registry.Add(Namespace,new(RelativeManifest,new SourceLocation()));
        project.Dependencies.Add(Namespace,new(Version,new SourceLocation()));
        byte[] bytes=Encoding.UTF8.GetBytes($"pack {Namespace} version \"{Version}\" {{ }}\n");
        Directory.CreateDirectory(directory);
        using(var file=new FileStream(path,FileMode.CreateNew))file.Write(bytes);
        files.Add(path,bytes);
        OverlayBuild.WriteNativeManifest(projectPath,files,project);
    }
}

// Same replay attach in live editor and explicit reconstruction. This
// adds an empty owner to the existing reservation/registry model only.
internal sealed class LiveManagedOwners(ObjectCreationSpec? objects,TypedDataCatalog? typed,
    SemanticDeclarationCreation? semantic,KindAuthoring? kinds,ContractAuthoring? contracts,FunctionCreation? functions)
{
    public bool Enabled=>objects is {Pair:true,RemovalProof:false,NominalAuthoring:true}&&typed is not null&&objects.UsesTypedCatalog(typed)&&
        semantic is not null&&kinds is not null&&contracts is not null;
    public bool CanGrant(LiveManagedPack pack)=>Enabled&&typed!.CanGrantEmptyManaged(pack)&&
        new[]{objects!.ManagedOwners(),semantic!.ManagedDestinations(),kinds!.ManagedOwners(),contracts!.ManagedOwners(),functions?.ManagedOwners()??[]}
            .All(owners=>!owners.Contains(pack.Namespace,StringComparer.OrdinalIgnoreCase));
    public void Apply(LiveManagedPack pack)
    {
        if(!CanGrant(pack))throw new InvalidDataException("Live managed pack authoring requires the integrated native declaration scope");
        objects!.GrantEmptyManaged(pack);
        typed!.GrantEmptyManaged(pack);
        semantic!.GrantEmptyManaged(pack);
        kinds!.GrantEmptyManaged(pack);
        contracts!.GrantEmptyManaged(pack);
        functions?.GrantEmptyManaged(pack);
    }
}

// A durable append might have completed before an unexpected projection
// failure. Do not describe that outcome as a rejected no-op.
internal sealed class LiveManagedPackUncertainException(Exception cause):
    IOException("Managed pack registration outcome uncertain; restart and inspect confirmed history",cause);
