using Confectory.Core;
using Confectory.Headless.Legacy;

// The native Save declarations remain the contract authority. The old
// file-backed EditWorkspace handle cannot be transported to the server
// from a browser draft. The browser implements a distinct local adapter.
internal static class BrowserSaveContract
{
    internal sealed record Operation(string Id,string Signature);
    internal sealed record Contract(string Pack,string Adapter,int Schema,Operation[] Operations);
    static readonly Lazy<Contract> Descriptor=new(Load);
    internal static Contract Current=>Descriptor.Value;
    static Contract Load()
    {
        var expected=new[]{("Location","(string) -> string"),("Write","(string) -> string"),("WriteChecked","(string, string) -> string"),
            ("Read","(string) -> string"),("Restore","(string) -> void"),("Acknowledge","(string, string[]) -> void")};
        var operations=new List<Operation>();
        foreach(var (name,signature) in expected)
        {
            using var stream=typeof(BrowserSaveContract).Assembly.GetManifestResourceStream("Supervision.save."+name+".celem")??throw new IOException("Missing Save declaration");
            using var output=new MemoryStream();stream.CopyTo(output);
            var element=new Parser(LegacyRead.Decode(output.ToArray()),"<browser-save-contract>").ParseElement();
            if(element.Kind!="function"||element.Id!="Confectory.Save::"+name||element.Signature?.Format(false)!=signature)
                throw new InvalidDataException("Native Save contract changed; browser adapter review required");
            operations.Add(new(element.Id,signature));
        }
        return new("Confectory.Save","browser-semantic-v1",1,operations.ToArray());
    }
}
