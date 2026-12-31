using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Confectory.Headless.Core;

// Host-owned Home display data. This is a separate private journal, not
// project source, a project revision or an authority to open a new path.
internal sealed class HomeCardLedger : IDisposable
{
    const int PhysicalLimit=16*1024*1024,ChangeLimit=256,IconLimit=64*1024;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Card([property:JsonRequired]string Name,[property:JsonRequired]string Description,string? Icon,[property:JsonRequired]bool Favorite,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)]bool Omitted=false);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record EditRequest([property:JsonRequired]string Id,[property:JsonRequired]long Version,[property:JsonRequired]string Command,[property:JsonRequired]Card Value);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record MoveRequest([property:JsonRequired]string Source,[property:JsonRequired]string Target,[property:JsonRequired]string[] Basis,[property:JsonRequired]long Version);
    static readonly RevisionTarget OrderTarget=new("favorites","order");
    static readonly Card Default=new("","",null,false);
    readonly TargetJournalDirectory directory;
    readonly FileStream stream;
    readonly RevisionJournal journal;
    readonly Action verifyBaseline;
    readonly HashSet<string> ids;
    byte[] digest=[];
    long length;
    bool blocked;
    static RevisionTarget Target(string id)=>new("card",id);
    static bool ValidIcon(string? icon)
    {
        if(icon is null)return true;
        // Preserve the original Home picker contract (one Unicode symbol
        // or a locally normalized 128x128 static WebP), alongside the
        // existing exact bounded PNG payload from earlier ledgers.
        if(icon.Length is >0 and <=64&&icon==icon.Trim()&&
            System.Globalization.StringInfo.ParseCombiningCharacters(icon).Length==1&&
            !icon.Any(c=>char.IsControl(c)||c is '<' or '>' or '&'))return true;
        if(Confectory.Core.RasterIcon.IsImage(icon))return true;
        if(icon.Length>((IconLimit+2)/3)*4)return false;
        try
        {
            byte[] bytes=Convert.FromBase64String(icon.Replace('-','+').Replace('_','/'));
            return bytes.Length<=IconLimit&&Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_')==icon&&
                ManagedPicture.Inspect(bytes) is {Width:<=512,Height:<=512};
        }
        catch(FormatException){return false;}
    }
    static bool Valid(Card? card)=>card is not null&&card.Name is {Length:<=100}&&card.Name==card.Name.Trim()&&!card.Name.Any(char.IsControl)&&
        card.Description is {Length:<=1000}&&!card.Description.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t'))&&ValidIcon(card.Icon);
    internal static bool ValidRequest(EditRequest request)=>request.Id is {Length:>0 and <=32}&&request.Version>=0&&ManagedResourceLedger.Id(request.Command)&&Valid(request.Value);
    internal static bool InitialRequest(EditRequest request)=>ValidRequest(request)&&request.Version==0&&request.Value!=Default;
    bool Shape(RevisionTarget target,JsonElement value)
    {
        if(target==OrderTarget)
        {
            if(value.ValueKind!=JsonValueKind.Array||value.GetArrayLength()!=ids.Count)return false;
            var values=value.EnumerateArray().ToArray();
            return values.All(item=>item.ValueKind==JsonValueKind.String)&&
                ids.SetEquals(values.Select(item=>item.GetString()!));
        }
        if(target.ObjectId!="card"||!ids.Contains(target.FieldId))return false;
        try
        {
            var card=value.Deserialize<Card>(Web);
            return Valid(card)&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(card,Web));
        }
        catch(JsonException){return false;}
    }
    bool ValidCommit(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)=>
        commit.Author=="owner"&&commit.WorkerOrigin is null&&commit.Revision<=ChangeLimit&&commit.Changes is [var change]&&
        state.TryGetValue(change.Target,out var before)&&!JsonElement.DeepEquals(before.Value,change.Value);
    internal HomeCardLedger(string root,bool create,string catalogKey,IEnumerable<string> projectIds)
    {
        ids=projectIds.ToHashSet(StringComparer.Ordinal);
        byte[] marker=JsonSerializer.SerializeToUtf8Bytes(new{schema=1,purpose="host-home-cards",catalogKey,ids=ids.Order(StringComparer.Ordinal)},Web);
        directory=TargetJournalDirectory.Open(root,create);
        try
        {
            var (bytes,check)=directory.OpenBaseline(create?marker:null);
            if(!bytes.AsSpan().SequenceEqual(marker))throw new InvalidDataException("Home card catalog identity differs");
            verifyBaseline=check;stream=directory.OpenJournal(create);
            try
            {
                var initial=ids.ToDictionary(Target,_=>new RevisionValue(0,JsonSerializer.SerializeToElement(Default,Web)));
                initial.Add(OrderTarget,new(0,JsonSerializer.SerializeToElement(ids.Order(StringComparer.Ordinal).ToArray())));
                journal=new RevisionJournal(stream,create,"host-home-cards-v1/"+catalogKey,initial,Shape,()=>directory.VerifyJournal(stream),recoverIncompleteTail:false,validateCommit:ValidCommit);
                digest=PhysicalDigest();length=stream.Length;if(create)directory.CompleteInitialization();
            }
            catch{stream.Dispose();throw;}
        }
        catch{directory.Dispose();throw;}
    }
    byte[] PhysicalDigest(long? prefix=null)
    {
        directory.VerifyJournal(stream);verifyBaseline();
        long position=stream.Position,size=stream.Length;
        if(size>PhysicalLimit||prefix>size)throw new IOException("Home card journal bound or accepted prefix differs");
        try
        {
            stream.Position=0;var bytes=new byte[(int)size];stream.ReadExactly(bytes);
            if(stream.Length!=size||stream.Position!=size)throw new IOException("Home card journal changed");
            directory.VerifyJournal(stream);
            if(prefix is { } old&&!SHA256.HashData(bytes.AsSpan(0,(int)old)).AsSpan().SequenceEqual(digest))
                throw new IOException("Home card journal prefix changed");
            return SHA256.HashData(bytes);
        }
        finally{stream.Position=position;}
    }
    void Verify()
    {
        if(blocked||journal.IsUncertain)throw new IOException("Home card journal requires inspection");
        try{if(!PhysicalDigest().AsSpan().SequenceEqual(digest))throw new IOException("Home card journal changed");}
        catch{blocked=true;throw;}
    }
    internal static object Empty(IEnumerable<string> visible)=>new{cards=visible.Select(id=>new{id,version=0,value=Default}).ToArray(),favoriteOrder=Array.Empty<string>(),orderVersion=0};
    internal object Load(IEnumerable<string> visible)
    {
        Verify();
        var list=visible.Where(ids.Contains).ToHashSet(StringComparer.Ordinal);
        return new{cards=list.Select(id=>{var stored=journal.Get(Target(id));return new{id,version=stored.Version,value=stored.Value};}).ToArray(),
            favoriteOrder=Favorites(list),orderVersion=journal.Get(OrderTarget).Version};
    }
    string[] OrderedIds()=>journal.Get(OrderTarget).Value.Deserialize<string[]>()!;
    string[] Favorites(HashSet<string> visible)=>OrderedIds().Where(id=>visible.Contains(id)&&
        journal.Get(Target(id)).Value.Deserialize<Card>(Web) is {Favorite:true,Omitted:false}).ToArray();
    internal object Move(MoveRequest request,IEnumerable<string> visible)
    {
        Verify();
        var basis=Favorites(visible.ToHashSet(StringComparer.Ordinal));
        var current=journal.Get(OrderTarget);
        if(request.Basis is null||request.Basis.Length>ids.Count||request.Version!=current.Version||
            !basis.SequenceEqual(request.Basis)||!basis.Contains(request.Source)||!basis.Contains(request.Target)||
            request.Source==request.Target||journal.Revision>=ChangeLimit||length+4096>PhysicalLimit)
            throw new InvalidOperationException("Stale or unavailable favorite order");
        var moved=basis.Where(id=>id!=request.Source).ToList();
        moved.Insert(moved.IndexOf(request.Target),request.Source);
        if(basis.SequenceEqual(moved))return new{version=current.Version};
        var allowed=basis.ToHashSet(StringComparer.Ordinal);
        int next=0;
        var complete=OrderedIds().Select(id=>allowed.Contains(id)?moved[next++]:id).ToArray();
        journal.Commit(Guid.NewGuid(),"owner",[new(OrderTarget,current.Version,JsonSerializer.SerializeToElement(complete))]);
        try{digest=PhysicalDigest(length);length=stream.Length;}catch{blocked=true;throw;}
        return new{version=journal.Get(OrderTarget).Version};
    }
    internal object Edit(EditRequest request)
    {
        Verify();
        if(!ValidRequest(request)||!ids.Contains(request.Id))throw new InvalidOperationException("Exact Home card required");
        var target=Target(request.Id);var value=JsonSerializer.SerializeToElement(request.Value,Web);Guid command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            if(prior.Changes is not [var change]||change.Target!=target||change.BaseVersion!=request.Version||!JsonElement.DeepEquals(change.Value,value))
                throw new InvalidOperationException("Home card command already used");
            return new{replayed=true,version=journal.Get(target).Version};
        }
        var current=journal.Get(target);
        if(current.Version!=request.Version||JsonElement.DeepEquals(current.Value,value)||journal.Revision>=ChangeLimit||
            length+JsonSerializer.SerializeToUtf8Bytes(value).Length+2048>PhysicalLimit)
            throw new InvalidOperationException("Stale, unchanged or over-budget Home card");
        journal.Commit(command,"owner",[new(target,request.Version,value)]);
        try{digest=PhysicalDigest(length);length=stream.Length;}catch{blocked=true;throw;}
        return new{replayed=false,version=journal.Get(target).Version};
    }
    public void Dispose(){stream.Dispose();directory.Dispose();}
}
