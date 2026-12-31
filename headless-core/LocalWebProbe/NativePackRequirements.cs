using System.Security.Cryptography;
using Confectory.Core;

// Source-only, explicit dependency requirements. A native pack is not
// copied into a reusable package and never installed by this helper.
// Only the explicitly supported original embedded native source profiles are
// admitted until another complete native contract is independently proved.
internal static class NativePackRequirements
{
    internal sealed record FileEntry(string Path,int Size,string Hash);
    internal sealed record Requirement(string Namespace,string Version,FileEntry[] Files,
        [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string[]? Dependencies=null);
    static string? Prefix(string owner)=>owner switch
    {
        "Confectory.ObjectModel"=>"PropertyFixture.",
        "Confectory.RuntimeBase"=>"NativeElementView.packs/runtime-base/",
        "Confectory.BaseUI"=>"NativeElementView.packs/base-ui/",
        "Confectory.RenderAuthoring"=>"NativeRig.render-authoring.",
        "Confectory.RigMotion"=>"NativeRig.rig-motion.",
        _=>null
    };
    // Exact pre-duration RigMotion Command from d8d3885a, LF and CRLF.
    internal static bool LegacyRigCommand(string hash)=>hash is
        "a88102493bccdcf25b6f3d58c416d8a9233180f62d11204a3d2ecbb1afe39c10" or
        "4325cbc115acda028b9917224f3d900e5fe25adab9e2ce9de1f4eff9d32290e8";
    // The next profile supported duration but still rejected joint labels.
    internal static bool BeforeJointNames(string hash)=>LegacyRigCommand(hash)||hash is
        "2ae8e18c68e79a8010d25c90310cbdbd2a5928e4d011dc4d69e43821d93c52e1" or
        "5229774541c754323c13a0fa8210f5580cae7aeaed396e18cf4e16d54d734919";
    internal static bool BeforeTracks(string hash)=>BeforeJointNames(hash)||hash is
        "47d14cb0b8be969afc5898db13d07a360af24350bdbbfdfdde3bb971ec6bfc02" or
        "e9e2b7b64601e879402c71bf92b3bd0de8b539b6a49470c74549236d19701b66";
    internal static bool BeforePlayback(string hash)=>BeforeTracks(hash)||hash is
        "f35bd7af8fa6ddda187631eadc0049694e0a069980c6ef2beb58e6fd4193d1f8" or
        "8c0e741099adedc012807b9f665ff8ef621a9f070e7d394eb8bdca7341c1b148";
    internal static bool Supported(string owner)=>Prefix(owner) is not null;
    internal static Requirement ObjectModel(Manifest manifest,string manifestName,Func<string,byte[]> read)=>
        manifest.Namespace=="Confectory.ObjectModel"?Admit(manifest,manifestName,read):throw new InvalidDataException("Native ObjectModel required");
    internal static Requirement Admit(Manifest manifest,string manifestName,Func<string,byte[]> read)
    {
        if(Prefix(manifest.Namespace) is not { } prefix||manifestName!="pack.cpack"||manifest.Kind!="pack"||
            manifest.Dependencies.Keys.Any(owner=>!Supported(owner))||manifest.Registry.Count!=0||manifest.Targets.Count!=0)
            throw new InvalidDataException("Exact native dependency requirement unavailable");
        var assembly=typeof(NativePackRequirements).Assembly;
        var entries=assembly.GetManifestResourceNames().Where(name=>name.StartsWith(prefix,StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(name=>
        {
            string path=name[prefix.Length..];
            using var stream=assembly.GetManifestResourceStream(name)!;using var memory=new MemoryStream();stream.CopyTo(memory);
            byte[] expected=memory.ToArray(),actual=read(path);
            string hash=Convert.ToHexString(SHA256.HashData(actual)).ToLowerInvariant();
            if(!actual.AsSpan().SequenceEqual(expected)&&
                !(manifest.Namespace=="Confectory.RigMotion"&&path=="Command.csbody"&&BeforePlayback(hash)))
                throw new InvalidDataException("Native dependency bytes differ");
            return new FileEntry(path,actual.Length,hash);
        }).ToArray();
        if(entries.Length==0)throw new InvalidDataException("Native source profile unavailable");
        return new(manifest.Namespace,manifest.Version,entries,manifest.Dependencies.Count==0?null:manifest.Dependencies.Keys.Order(StringComparer.Ordinal).ToArray());
    }
}
