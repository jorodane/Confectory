using System.Text;
using System.Text.RegularExpressions;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Explicit host-owned fresh native source only. A confirmed workspace or
// receipt is never rewritten. The new dependency is initially empty and
// separately admitted as a managed authoring scope.
internal static class EmptyManagedPack
{
    internal static void RequireName(string name)
    {
        if(name.Length>96||!Regex.IsMatch(name,@"\A[A-Za-z_][A-Za-z0-9_]*(?:\.[A-Za-z_][A-Za-z0-9_]*)+\z",RegexOptions.CultureInvariant)||
            name.StartsWith("Confectory.",StringComparison.OrdinalIgnoreCase)||!DeclarationInventory.WindowsComponent(name))
            throw new ArgumentException("Explicit non-engine qualified reusable pack namespace required");
    }
    internal static bool IsEmpty(Manifest pack)=>pack.Kind=="pack"&&pack.Elements.Count==0&&pack.Dependencies.Count==0&&pack.Registry.Count==0&&
        pack.Targets.Count==0&&pack.Always.Count==0&&pack.Entry is null&&pack.Standalone!=true;
    internal static void Add(Dictionary<string,byte[]> files,string projectPath,string name)
    {
        RequireName(name);
        var project=new Parser(LegacyRead.Decode(files[projectPath]),projectPath).ParseManifest();
        if(project.Registry.Keys.Append(project.Namespace).Concat(project.Dependencies.Keys).Any(id=>id.Equals(name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Reusable pack namespace already registered");
        string local="reusable-"+JsonData.Digest(name)[..16],manifest=local+"/pack.cpack";
        string dir=DeclarationInventory.DirectoryPart(projectPath).Replace('\\','/');
        string prefix=(dir.Length==0?"":dir+"/")+local;
        if(files.Keys.Any(path=>path.Equals(prefix,StringComparison.OrdinalIgnoreCase)||path.StartsWith(prefix+"/",StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Reusable pack source locator already occupied");
        project.Registry.Add(name,new(manifest,new SourceLocation()));
        project.Dependencies.Add(name,new("0.1.0",new SourceLocation()));
        files.Add(prefix+"/pack.cpack",Encoding.UTF8.GetBytes($"pack {name} version \"0.1.0\" {{ }}\n"));
        files[projectPath]=OverlayBuild.NativeManifestBytes(projectPath,files[projectPath],project);
    }
}
