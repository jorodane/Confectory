using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Shared native declaration reservation domain. Root names keep their old
// journal syntax; explicitly managed pack names use namespace/local-name.
internal sealed class ManagedDeclarationNames
{
    readonly string root;
    sealed record Destination(string Directory,HashSet<string> Names,HashSet<string> Paths);
    readonly Dictionary<string,Destination> managed=new(StringComparer.Ordinal);
    internal ManagedDeclarationNames(string root)=>this.root=root;
    public static ManagedDeclarationNames Admit(ReconstructionInputs inputs)
    {
        var rows=inputs.CatalogManifests().ToArray();
        var result=new ManagedDeclarationNames(rows[0].Manifest.Namespace);
        if(inputs.Selection?.ManagedAuthoring!=true||ManagedPackScope.Admit(inputs) is not { } scope)return result;
        string Directory(string path)=>DeclarationInventory.DirectoryPart(path).Replace('\\','/');
        foreach(var (pack,path) in rows.Where(row=>scope.Owns(row.Manifest.Namespace+"::Pack")))
        {
            string directory=Directory(path);
            if(rows.Count(row=>string.Equals(Directory(row.Path),directory,StringComparison.OrdinalIgnoreCase))!=1)continue;
            string prefix=directory.Length==0?"":directory+"/";
            result.managed.Add(pack.Namespace,new(directory,pack.Elements.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase),
                inputs.Files.Keys.Where(file=>file.StartsWith(prefix,StringComparison.OrdinalIgnoreCase))
                    .Select(file=>file[prefix.Length..].Split('/')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase)));
        }
        return result;
    }
    internal void GrantEmptyManaged(LiveManagedPack pack,string projectDirectory="")=>managed.Add(pack.Namespace,
        new((projectDirectory.Length==0?"":projectDirectory+"/")+pack.DirectoryName,new(StringComparer.OrdinalIgnoreCase),new(StringComparer.OrdinalIgnoreCase){"pack.cpack"}));
    internal string? DirectoryFor(string owner)=>managed.GetValueOrDefault(owner)?.Directory;
    internal bool AvailableFunction(string key,Func<string,string,string> filename)=>
        key.Split('/') is [var owner,var name]&&managed.TryGetValue(owner,out var pack)&&
        Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&
        !pack.Names.Contains(name)&&!pack.Names.Contains(name+"_Body")&&
        new[]{".celem","-body.celem",".csbody",".graph.json",".node.json"}.All(suffix=>!pack.Paths.Contains(filename(name,suffix)));
    public string[] Owners()=>managed.Keys.Order(StringComparer.Ordinal).ToArray();
    public string Owner(string key)=>key.Contains('/')?key.Split('/')[0]:root;
    public static string Local(string key)=>key.Split('/')[^1];
    public string Id(string key)=>Owner(key)+"::"+Local(key);
    public string? Key(string id)
    {
        var parts=id.Split("::",StringSplitOptions.None);
        return parts is [var owner,var name]?(owner==root?name:managed.ContainsKey(owner)?owner+"/"+name:null):null;
    }
    public bool Available(string key,Func<string,string> filename)=>
        key.Split('/') is [var owner,var name]&&managed.TryGetValue(owner,out var pack)&&
        Regex.IsMatch(name,@"\A[A-Z][a-z0-9]{0,31}\z",RegexOptions.CultureInvariant)&&
        !pack.Names.Contains(name)&&!pack.Paths.Contains(filename(name));
    // Explicit Build only, against the materialized approved manifest map.
    public static string ManifestFor(string project,Dictionary<string,byte[]> files,string owner)
    {
        var root=new Parser(LegacyRead.Decode(files[project]),project).ParseManifest();
        if(root.Namespace==owner)return project;
        if(!root.Dependencies.ContainsKey(owner)||!root.Registry.TryGetValue(owner,out var locator))
            throw new InvalidDataException("Declaration owner is not a registered direct dependency");
        string path=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!,locator.Path));
        if(!files.TryGetValue(path,out var bytes)||new Parser(LegacyRead.Decode(bytes),path).ParseManifest().Namespace!=owner)
            throw new InvalidDataException("Exact native declaration owner differs");
        return path;
    }
}
