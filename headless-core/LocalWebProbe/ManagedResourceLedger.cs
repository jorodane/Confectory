using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// A managed-store resource copy, not the old source-root resources.v1.json.
// Reuse the native Request item grammar and the existing confirmed frame
// engine. No path, executable capability, or project declaration is a resource.
internal sealed class ManagedResourceLedger : IDisposable
{
    internal const string Name="resources.journal";
    internal const int FileLimit=512*1024,TotalLimit=4*1024*1024,CountLimit=64,PreviewLimit=64*1024;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Item([property:JsonRequired]string Id,[property:JsonRequired]string Name,[property:JsonRequired]string Type,
        [property:JsonRequired]int Size,[property:JsonRequired]string Hash,[property:JsonRequired]long ModifiedAt,[property:JsonRequired]string Data);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ImportRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,[property:JsonRequired]string Command,[property:JsonRequired]Item Item);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReadRequest([property:JsonRequired]string Id,[property:JsonRequired]string Resource,[property:JsonRequired]string Hash);
    sealed record Stored(Item Item,long Basis,string Command,long CreatedAt);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    readonly TargetJournalDirectory directory;
    readonly FileStream stream;
    readonly RevisionJournal journal;
    readonly Dictionary<string,Stored> items=new(StringComparer.Ordinal);
    int total;
    byte[] digest=[];
    long confirmedLength;
    bool blocked;
    static bool Id(string? id)=>id is {Length:32}&&id.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')&&Guid.TryParseExact(id,"N",out var value)&&value!=Guid.Empty;
    static bool Hash(string? hash)=>hash is {Length:64}&&hash.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static string Encode(byte[] bytes)=>Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_');
    static byte[]? Bytes(Item? item)
    {
        if(item is null||!Id(item.Id)||item.Name is not {Length:>=1 and <=180}||item.Name!=item.Name.Trim()||
            item.Name is "." or ".."||item.Name.Any(c=>c is '/' or '\\'||char.IsControl(c))||
            item.Type is not {Length:<=128}||item.Type.Any(char.IsControl)||item.Size is <0 or >FileLimit||
            item.ModifiedAt is <0 or >9007199254740991||!Hash(item.Hash)||item.Data is null||item.Data.Length>((FileLimit+2)/3)*4)return null;
        try
        {
            var bytes=Convert.FromBase64String(item.Data.Replace('-','+').Replace('_','/'));
            return bytes.Length==item.Size&&Encode(bytes)==item.Data&&
                Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==item.Hash?bytes:null;
        }
        catch(FormatException){return null;}
    }
    static Stored? Parse(JsonElement value)
    {
        try
        {
            var item=value.Deserialize<Stored>(Web);
            return item is not null&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(item,Web))&&
                Bytes(item.Item) is not null&&Id(item.Command)&&item.Basis>=0&&item.CreatedAt is >0 and <=3155378975999999999L?item:null;
        }
        catch(JsonException){return null;}
    }
    static bool Shape(RevisionTarget target,JsonElement value)=>target.ObjectId=="resource"&&Parse(value) is { } row&&row.Item.Id==target.FieldId;
    bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        commit.Author=="owner"&&commit.WorkerOrigin is null&&commit.Changes is [var change]&&
        change.BaseVersion==0&&!state.ContainsKey(change.Target)&&Shape(change.Target,change.Value)&&
        Parse(change.Value) is { } item&&item.Command==commit.Id.ToString("N")&&item.Basis==commit.Revision-1&&
        items.Count<CountLimit&&total+item.Item.Size<=TotalLimit;
    void Apply(RevisionCommit commit)
    {
        var row=Parse(commit.Changes[0].Value)!;items.Add(row.Item.Id,row);total+=row.Item.Size;
    }
    internal ManagedResourceLedger(TargetJournalDirectory directory,bool create,string scope)
    {
        this.directory=directory;stream=directory.OpenJournal(create,Name);
        try
        {
            journal=new RevisionJournal(stream,create,"managed-resource-copy-v1/"+scope,new Dictionary<RevisionTarget,RevisionValue>(),
                Shape,()=>directory.VerifyJournal(stream,Name),recoverIncompleteTail:false,validateCommit:Validate,createTarget:Shape,onApplied:Apply);
            digest=PhysicalDigest();confirmedLength=stream.Length;
            if(create)directory.CompleteInitialization();
        }
        catch{stream.Dispose();throw;}
    }
    byte[] PhysicalDigest(long? prefixLength=null,byte[]? prefixDigest=null)
    {
        directory.VerifyJournal(stream,Name);
        long position=stream.Position,length=stream.Length;
        if(length>8*1024*1024||prefixLength>length)throw new IOException("Resource journal exceeds bound or lost its accepted prefix");
        try
        {
            stream.Position=0;var bytes=new byte[(int)length];stream.ReadExactly(bytes);
            if(stream.Length!=length||stream.Position!=length)throw new IOException("Resource journal changed");
            directory.VerifyJournal(stream,Name);
            if(prefixLength is { } old&&prefixDigest is not null&&!SHA256.HashData(bytes.AsSpan(0,(int)old)).AsSpan().SequenceEqual(prefixDigest))
                throw new IOException("Resource journal accepted prefix changed");
            return SHA256.HashData(bytes);
        }
        finally{stream.Position=position;}
    }
    void Verify()
    {
        if(blocked||journal.IsUncertain)throw new IOException("Resource journal requires inspection");
        try{if(!PhysicalDigest().AsSpan().SequenceEqual(digest))throw new IOException("Resource journal changed");}
        catch{blocked=true;throw;}
    }
    static object Metadata(Stored row)=>new {row.Item.Id,row.Item.Name,row.Item.Type,row.Item.Size,row.Item.Hash,row.Item.ModifiedAt,createdAt=new DateTime(row.CreatedAt,DateTimeKind.Utc)};
    static object Limits()=>new{fileBytes=FileLimit,totalBytes=TotalLimit,count=CountLimit,previewBytes=PreviewLimit};
    internal static object Empty()=>new{revision=0,totalBytes=0,items=Array.Empty<object>(),limits=Limits()};
    internal object Load(){Verify();return new{revision=journal.Revision,totalBytes=total,items=items.Values.Select(Metadata).ToArray(),limits=Limits()};}
    internal static bool ValidRequest(ImportRequest request)=>request.Revision>=0&&Id(request.Command)&&Bytes(request.Item) is not null;
    internal object Import(ImportRequest request)
    {
        Verify();
        if(!ValidRequest(request))throw new InvalidOperationException("Exact bounded resource copy required");
        Guid command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            var previous=Parse(prior.Changes[0].Value)!;
            if(previous.Basis!=request.Revision||previous.Item!=request.Item)throw new InvalidOperationException("Resource command already used");
            return new{revision=journal.Revision,item=Metadata(previous),replayed=true};
        }
        if(request.Revision!=journal.Revision||items.ContainsKey(request.Item.Id)||items.Count>=CountLimit||total+request.Item.Size>TotalLimit)
            throw new InvalidOperationException("Stale resource revision, duplicate ID or storage budget");
        var row=new Stored(request.Item,request.Revision,request.Command,DateTime.UtcNow.Ticks);
        journal.Commit(command,"owner",[new(new("resource",request.Item.Id),0,JsonSerializer.SerializeToElement(row,Web))]);
        try{digest=PhysicalDigest(confirmedLength,digest);confirmedLength=stream.Length;}catch{blocked=true;throw;}
        return new{revision=journal.Revision,item=Metadata(row),replayed=false};
    }
    internal object Read(ReadRequest request)
    {
        Verify();
        if(!Id(request.Resource)||!Hash(request.Hash)||!items.TryGetValue(request.Resource,out var row)||row.Item.Hash!=request.Hash)
            throw new InvalidOperationException("Exact current resource identity required");
        string? preview=null;var bytes=Bytes(row.Item)!;
        if(bytes.Length<=PreviewLimit)
        {
            try{string text=new UTF8Encoding(false,true).GetString(bytes);if(!text.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')))preview=text;}
            catch(DecoderFallbackException){}
        }
        return new{item=Metadata(row),data=row.Item.Data,encoding="base64url",preview};
    }
    public void Dispose()=>stream.Dispose();
}
