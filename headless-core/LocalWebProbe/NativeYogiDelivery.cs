using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

// The native YogiBox package validator is compiled from the original
// ValidatePackage.csbody at host build time. This is only the narrowed
// headless delivery adapter: native exact reference receipts and one
// explicitly selected RGB client-region capture; no source/draft transfer.
internal static class NativeYogiDelivery
{
    internal const int MaxPackage=768*1024, MaxDimension=256;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Prepare(string[] Targets);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Capture(string Id,int Width,int Height,byte[] Pixels,string Hash);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Request(string Id,string Recipient,string Text,string[] Targets,long Revision,Capture? Image=null);
    internal sealed record Record(string Id,string Author,string Recipient,long UtcTicks,string Namespace,string Project,string RequestHash,JsonElement Package,string? CaptureTarget);
    internal static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    internal static string Hash(string value)=>Hash(Encoding.UTF8.GetBytes(value));
    internal static string Source(string project,string id)=>Hash(project+"\n"+id);
    internal static bool Hex(string? value)=>value?.Length==64&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    internal static byte[] CaptureLibrary()
    {
        using var stream=typeof(NativeYogiDelivery).Assembly.GetManifestResourceStream("NativeYogi.html2canvas.min.js")??throw new InvalidDataException("Native capture library missing");
        using var output=new MemoryStream();stream.CopyTo(output);
        if(output.Length is <1 or >512*1024)throw new InvalidDataException("Native capture library bound");
        return output.ToArray();
    }
    internal static string[] Targets(Record record)
    {
        return record.Package.GetProperty("items").EnumerateArray().Where(item=>item.GetProperty("kind").GetString()=="semantic")
            .Select(item=>item.GetProperty("id").GetString()!).ToArray();
    }
    internal static bool Valid(Record? record,string project)=>Failure(record,project) is null;
    internal static string? Failure(Record? record,string project)
    {
        if(record is null||!Guid.TryParseExact(record.Id,"N",out _)||record.Author==record.Recipient||
            record.Project!=project||!Hex(record.RequestHash)||record.Namespace is not {Length:>0 and <=256}||
            record.UtcTicks is <=0 or >3155378975999999999L)return "receipt_shape";
        if(record.Package.ValueKind!=JsonValueKind.Object||Encoding.UTF8.GetByteCount(record.Package.GetRawText())>MaxPackage)return "package_bound";
        try
        {
            // Existing native validator owns shape, duplicated keys, exact
            // semantic namespace, GUIDs, image bounds/hash and sealed state.
            string checkedPackage=NativeYogiValidator.Validate(record.Package.GetRawText(),"","","",record.Namespace,false);
            using var parsed=JsonDocument.Parse(checkedPackage);var root=parsed.RootElement;
            if(!JsonElement.DeepEquals(root,record.Package))return "package_canonical";
            if(!root.GetProperty("sealed").GetBoolean())return "not_sealed";
            var items=root.GetProperty("items").EnumerateArray().ToArray();
            var semantic=items.Where(item=>item.GetProperty("kind").GetString()=="semantic").ToArray();
            if(semantic.Length is <1 or >16||semantic.Any(item=>item.GetProperty("state").GetString()!="clean"||
                item.GetProperty("metadata").EnumerateObject().Any()))return "semantic_shape";
            var ids=semantic.Select(item=>item.GetProperty("id").GetString()!).ToArray();
            if(ids.Distinct(StringComparer.Ordinal).Count()!=ids.Length)return "duplicate_target";
            var images=items.Where(item=>item.GetProperty("kind").GetString()=="image").ToArray();
            if(record.CaptureTarget is null)return images.Length==0?null:"unexpected_image";
            if(images.Length!=1||!ids.Contains(record.CaptureTarget,StringComparer.Ordinal))return "capture_target";
            var capture=images[0].GetProperty("capture");
            return capture.GetProperty("source").GetString()==Source(project,record.CaptureTarget)&&
                capture.GetProperty("view").GetInt32()==0&&capture.GetProperty("x").GetInt32()==0&&capture.GetProperty("y").GetInt32()==0&&
                capture.GetProperty("width").GetInt32()<=MaxDimension&&capture.GetProperty("height").GetInt32()<=MaxDimension?null:"capture_scope";
        }
        catch(Exception error) when(error is ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException or KeyNotFoundException){return "native_package";}
    }
    internal static JsonElement Create(string project,string semanticNamespace,string text,object[] exact,Capture? image)
    {
        var items=exact.ToList();
        if(image is not null)
        {
            if(image.Width is <1 or >MaxDimension||image.Height is <1 or >MaxDimension||
                image.Pixels is null||image.Pixels.Length!=image.Width*image.Height*3||image.Hash!=Hash(image.Pixels))
                throw new InvalidOperationException("Exact bounded RGB capture required");
            items.Add(new{item=Guid.NewGuid().ToString("N"),kind="image",capture=new{source=Source(project,image.Id),view=0,x=0,y=0,
                width=image.Width,height=image.Height,encoding="rgb24-base64",scope="selected-owned-client-region",pixels=Convert.ToBase64String(image.Pixels),hash=image.Hash}});
        }
        var raw=JsonSerializer.Serialize(new{schema=1,@sealed=true,text,items=items.ToArray(),pending=Array.Empty<object>(),interrupted=Array.Empty<object>()});
        using var package=JsonDocument.Parse(NativeYogiValidator.Validate(raw,"","","",semanticNamespace,false));return package.RootElement.Clone();
    }
    internal static object Receipt(Record record)=>new{id=record.Id,author=record.Author,recipient=record.Recipient,utc=new DateTime(record.UtcTicks,DateTimeKind.Utc)};
}
