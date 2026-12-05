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
    internal const int FileLimit=512*1024,TotalLimit=4*1024*1024,CountLimit=64,PreviewLimit=64*1024,FolderLimit=64,LayoutLimit=256;
    const int PhysicalLimit=16*1024*1024;
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record Item([property:JsonRequired]string Id,[property:JsonRequired]string Name,[property:JsonRequired]string Type,
        [property:JsonRequired]int Size,[property:JsonRequired]string Hash,[property:JsonRequired]long ModifiedAt,[property:JsonRequired]string Data);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ImportRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,[property:JsonRequired]string Command,[property:JsonRequired]Item Item,string? Parent=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ReadRequest([property:JsonRequired]string Id,[property:JsonRequired]string Resource,[property:JsonRequired]string Hash);
    sealed record Stored(Item Item,long Basis,string Command,long CreatedAt,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Parent=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record LayoutRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,
        [property:JsonRequired]string Command,[property:JsonRequired]string Operation,[property:JsonRequired]string Resource,
        string? Parent=null,string? Name=null,string? UndoOf=null);
    sealed record Node(string Id,string Kind,string Name,string? Parent,bool Present);
    sealed record Mutation(Node? Before,Node After);
    sealed record Layout(string Command,long Basis,string Operation,string Resource,string? Parent,string? Name,string? UndoOf,Mutation[] Changes);
    readonly Dictionary<string,Node> nodes=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> nodeTouched=new(StringComparer.Ordinal);
    readonly Dictionary<string,Layout> layouts=new(StringComparer.Ordinal);
    readonly HashSet<string> undone=new(StringComparer.Ordinal);
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    readonly TargetJournalDirectory directory;
    readonly FileStream stream;
    readonly RevisionJournal journal;
    readonly Dictionary<string,Stored> items=new(StringComparer.Ordinal);
    int total;
    byte[] digest=[];
    long confirmedLength;
    bool blocked;
    internal static bool Id(string? id)=>id is {Length:32}&&id.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f')&&Guid.TryParseExact(id,"N",out var value)&&value!=Guid.Empty;
    static bool Hash(string? hash)=>hash is {Length:64}&&hash.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static string Encode(byte[] bytes)=>Convert.ToBase64String(bytes).Replace('+','-').Replace('/','_');
    internal static bool SafeName(string? name)=>name is {Length:>=1 and <=180}&&name==name.Trim()&&name is not ("." or "..")&&
        !name.Any(c=>c is '/' or '\\'||char.IsControl(c));
    bool ParentAvailable(string? parent)=>parent is null||nodes.TryGetValue(parent,out var node)&&node is {Kind:"folder",Present:true};
    static byte[]? Bytes(Item? item)
    {
        if(item is null||!Id(item.Id)||!SafeName(item.Name)||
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
                Bytes(item.Item) is not null&&Id(item.Command)&&(item.Parent is null||Id(item.Parent))&&item.Basis>=0&&item.CreatedAt is >0 and <=3155378975999999999L?item:null;
        }
        catch(JsonException){return null;}
    }
    static Layout? ParseLayout(JsonElement value)
    {
        try
        {
            var row=value.Deserialize<Layout>(Web);
            return row is not null&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(row,Web))&&
                Id(row.Command)&&row.Basis>=0&&Id(row.Resource)&&row.Changes is {Length:>0 and <=CountLimit+FolderLimit}?row:null;
        }
        catch(JsonException){return null;}
    }
    static bool Shape(RevisionTarget target,JsonElement value)=>target.ObjectId switch
    {
        "resource"=>Parse(value) is { } row&&row.Item.Id==target.FieldId,
        "layout"=>ParseLayout(value) is { } layout&&layout.Command==target.FieldId,
        _=>false
    };
    IEnumerable<Node> Descendants(string id)
    {
        var pending=new Queue<string>();pending.Enqueue(id);var seen=new HashSet<string>(StringComparer.Ordinal);
        while(pending.TryDequeue(out var parent))
        {
            if(!seen.Add(parent))throw new InvalidOperationException("Resource folder cycle");
            foreach(var node in nodes.Values.Where(node=>node.Present&&node.Parent==parent).OrderBy(node=>node.Id,StringComparer.Ordinal))
            {yield return node;pending.Enqueue(node.Id);}
        }
    }
    bool ValidTopology(IEnumerable<Mutation> changes)
    {
        var projected=new Dictionary<string,Node>(nodes,StringComparer.Ordinal);
        foreach(var change in changes)projected[change.After.Id]=change.After;
        foreach(var node in projected.Values.Where(node=>node.Present))
        {
            var seen=new HashSet<string>(StringComparer.Ordinal){node.Id};string? parent=node.Parent;
            while(parent is not null)
            {
                if(!seen.Add(parent)||!projected.TryGetValue(parent,out var ancestor)||ancestor is not {Kind:"folder",Present:true})return false;
                parent=ancestor.Parent;
            }
        }
        return true;
    }
    Layout? Plan(LayoutRequest request)
    {
        if(!Id(request.Command)||!Id(request.Resource)||request.Revision<0||layouts.Count>=LayoutLimit)return null;
        var current=nodes.GetValueOrDefault(request.Resource);
        Mutation[] changes;
        switch(request.Operation)
        {
            case "folder" when current is null&&request.UndoOf is null&&SafeName(request.Name)&&ParentAvailable(request.Parent)&&
                nodes.Values.Count(node=>node.Kind=="folder")<FolderLimit:
                changes=[new(null,new(request.Resource,"folder",request.Name!,request.Parent,true))];break;
            case "rename" when current is {Present:true}&&request.Parent is null&&request.UndoOf is null&&SafeName(request.Name)&&current.Name!=request.Name:
                changes=[new(current,current with{Name=request.Name!})];break;
            case "move" when current is {Present:true}&&request.Name is null&&request.UndoOf is null&&ParentAvailable(request.Parent)&&current.Parent!=request.Parent:
                changes=[new(current,current with{Parent=request.Parent})];break;
            case "remove" when current is {Present:true}&&request.Parent is null&&request.Name is null&&request.UndoOf is null:
                changes=new[]{current}.Concat(current.Kind=="folder"?Descendants(current.Id):[]).Select(node=>new Mutation(node,node with{Present=false})).ToArray();break;
            case "undo" when request.Parent is null&&request.Name is null&&request.UndoOf is { } undo&&layouts.TryGetValue(undo,out var prior)&&
                prior.Operation!="undo"&&prior.Resource==request.Resource&&!undone.Contains(undo)&&prior.Changes.All(change=>nodes.GetValueOrDefault(change.After.Id)==change.After&&nodeTouched.GetValueOrDefault(change.After.Id)==prior.Command):
                // Undo of folder creation is a retirement, never identity
                // reuse. A newly added child makes this plan invalid.
                changes=prior.Changes.Select(change=>new Mutation(change.After,change.Before??change.After with{Present=false})).ToArray();break;
            default:return null;
        }
        if(!ValidTopology(changes))return null;
        return new(request.Command,request.Revision,request.Operation,request.Resource,request.Parent,request.Name,request.UndoOf,changes);
    }
    bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Author!="owner"||commit.WorkerOrigin is not null||commit.Changes is not [var change]||
            change.BaseVersion!=0||state.ContainsKey(change.Target)||!Shape(change.Target,change.Value))return false;
        if(change.Target.ObjectId=="resource")
        {
            var item=Parse(change.Value)!;
            return item.Command==commit.Id.ToString("N")&&item.Basis==commit.Revision-1&&
                !nodes.ContainsKey(item.Item.Id)&&ParentAvailable(item.Parent)&&items.Count<CountLimit&&total+item.Item.Size<=TotalLimit;
        }
        var layout=ParseLayout(change.Value)!;
        if(layout.Command!=commit.Id.ToString("N")||layout.Basis!=commit.Revision-1)return false;
        var plan=Plan(new("",layout.Basis,layout.Command,layout.Operation,layout.Resource,layout.Parent,layout.Name,layout.UndoOf));
        return plan is not null&&JsonElement.DeepEquals(change.Value,JsonSerializer.SerializeToElement(plan,Web));
    }
    void Apply(RevisionCommit commit)
    {
        var change=commit.Changes[0];
        if(change.Target.ObjectId=="resource")
        {
            var row=Parse(change.Value)!;items.Add(row.Item.Id,row);total+=row.Item.Size;
            nodes.Add(row.Item.Id,new(row.Item.Id,"file",row.Item.Name,row.Parent,true));nodeTouched[row.Item.Id]=row.Command;
        }
        else
        {
            var layout=ParseLayout(change.Value)!;
            foreach(var mutation in layout.Changes){nodes[mutation.After.Id]=mutation.After;nodeTouched[mutation.After.Id]=layout.Command;}
            layouts.Add(layout.Command,layout);
            if(layout.UndoOf is { } prior)undone.Add(prior);
        }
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
        if(length>PhysicalLimit||prefixLength>length)throw new IOException("Resource journal exceeds bound or lost its accepted prefix");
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
    object Metadata(Stored row)
    {
        var node=nodes[row.Item.Id];return new {row.Item.Id,name=node.Name,parent=node.Parent,present=node.Present,row.Item.Type,row.Item.Size,row.Item.Hash,row.Item.ModifiedAt,createdAt=new DateTime(row.CreatedAt,DateTimeKind.Utc)};
    }
    static object Limits()=>new{fileBytes=FileLimit,totalBytes=TotalLimit,count=CountLimit,previewBytes=PreviewLimit,folders=FolderLimit,layoutChanges=LayoutLimit};
    internal static object Empty()=>new{revision=0,totalBytes=0,items=Array.Empty<object>(),folders=Array.Empty<object>(),undo=Array.Empty<object>(),limits=Limits()};
    internal object Load()
    {
        Verify();
        return new{revision=journal.Revision,totalBytes=total,items=items.Values.Where(row=>nodes[row.Item.Id].Present).Select(Metadata).ToArray(),
            folders=nodes.Values.Where(node=>node is {Kind:"folder",Present:true}).Select(node=>new{node.Id,node.Name,node.Parent}).ToArray(),
            undo=layouts.Values.Reverse().Where(row=>row.Operation!="undo"&&!undone.Contains(row.Command)&&
                Plan(new("",journal.Revision,Guid.NewGuid().ToString("N"),"undo",row.Resource,UndoOf:row.Command)) is not null)
                .Take(24).Select(row=>new{row.Command,row.Resource,row.Operation,name=row.Changes[0].After.Name,affected=row.Changes.Length}).ToArray(),limits=Limits()};
    }
    internal static bool ValidRequest(ImportRequest request)=>request.Revision>=0&&Id(request.Command)&&Bytes(request.Item) is not null&&(request.Parent is null||Id(request.Parent));
    void Commit(Guid command,RevisionTarget target,JsonElement value)
    {
        // Conservatively reserve framing/commit metadata before writing.
        if(confirmedLength+JsonSerializer.SerializeToUtf8Bytes(value).Length+2048>PhysicalLimit)throw new InvalidOperationException("Resource journal budget reached");
        journal.Commit(command,"owner",[new(target,0,value)]);
        try{digest=PhysicalDigest(confirmedLength,digest);confirmedLength=stream.Length;}catch{blocked=true;throw;}
    }
    internal object Import(ImportRequest request)
    {
        Verify();
        if(!ValidRequest(request))throw new InvalidOperationException("Exact bounded resource copy required");
        Guid command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            var previous=prior.Changes[0].Target.ObjectId=="resource"?Parse(prior.Changes[0].Value):null;
            if(previous is null||previous.Basis!=request.Revision||previous.Item!=request.Item||previous.Parent!=request.Parent)throw new InvalidOperationException("Resource command already used");
            return new{revision=journal.Revision,item=Metadata(previous),replayed=true};
        }
        if(request.Revision!=journal.Revision||nodes.ContainsKey(request.Item.Id)||!ParentAvailable(request.Parent)||items.Count>=CountLimit||total+request.Item.Size>TotalLimit)
            throw new InvalidOperationException("Stale resource revision, duplicate ID, invalid folder or storage budget");
        var row=new Stored(request.Item,request.Revision,request.Command,DateTime.UtcNow.Ticks,request.Parent);
        Commit(command,new("resource",request.Item.Id),JsonSerializer.SerializeToElement(row,Web));
        return new{revision=journal.Revision,item=Metadata(row),replayed=false};
    }
    internal static bool ValidInitialLayout(LayoutRequest request)=>request.Revision==0&&request.Operation=="folder"&&request.Parent is null&&request.UndoOf is null&&SafeName(request.Name)&&Id(request.Resource)&&Id(request.Command);
    internal object ChangeLayout(LayoutRequest request,IReadOnlySet<string>? protectedPictures=null)
    {
        Verify();
        if(!Id(request.Command))throw new InvalidOperationException("Exact resource command required");
        var command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            var stored=prior.Changes[0].Target.ObjectId=="layout"?ParseLayout(prior.Changes[0].Value):null;
            if(stored is null||stored.Basis!=request.Revision||stored.Operation!=request.Operation||stored.Resource!=request.Resource||
                stored.Parent!=request.Parent||stored.Name!=request.Name||stored.UndoOf!=request.UndoOf)throw new InvalidOperationException("Resource command already used");
            return new{revision=journal.Revision,replayed=true,affected=stored.Changes.Length};
        }
        if(request.Revision!=journal.Revision||Plan(request) is not { } plan)throw new InvalidOperationException("Stale or invalid resource layout, dependency or budget");
        if(protectedPictures is not null&&plan.Changes.Any(change=>!change.After.Present&&protectedPictures.Contains(change.After.Id)))
            throw new InvalidOperationException("Confirmed picture frame references this resource; unlink before removal");
        Commit(command,new("layout",request.Command),JsonSerializer.SerializeToElement(plan,Web));
        return new{revision=journal.Revision,replayed=false,affected=plan.Changes.Length};
    }
    internal sealed record PictureChoice(string Id,string Name,string Hash,int Size,int Width,int Height);
    PictureChoice? Picture(Stored row)
    {
        if(!nodes[row.Item.Id].Present||Bytes(row.Item) is not { } bytes||ManagedPicture.Inspect(bytes) is not { } image)return null;
        return new(row.Item.Id,nodes[row.Item.Id].Name,row.Item.Hash,row.Item.Size,image.Width,image.Height);
    }
    internal PictureChoice[] Pictures()
    {
        Verify();return items.Values.Select(Picture).OfType<PictureChoice>().ToArray();
    }
    internal bool VerifyPictures(IEnumerable<RigAssetCatalog.PictureRef> references)
    {
        Verify();
        return references.All(reference=>items.TryGetValue(reference.Id,out var row)&&row.Item.Hash==reference.Hash&&Picture(row) is not null);
    }
    internal object ReadPicture(RigAssetCatalog.PictureRef reference)
    {
        Verify();
        if(!items.TryGetValue(reference.Id,out var row)||row.Item.Hash!=reference.Hash||Picture(row) is not { } picture)
            throw new InvalidOperationException("Current verified managed picture required");
        return new{picture,data=row.Item.Data,encoding="base64url"};
    }
    internal object Read(ReadRequest request)
    {
        Verify();
        if(!Id(request.Resource)||!Hash(request.Hash)||!items.TryGetValue(request.Resource,out var row)||!nodes[request.Resource].Present||row.Item.Hash!=request.Hash)
            throw new InvalidOperationException("Exact current resource identity required");
        string? preview=null;var bytes=Bytes(row.Item)!;
        if(bytes.Length<=PreviewLimit)
        {
            try{string text=new UTF8Encoding(false,true).GetString(bytes);if(!text.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t')))preview=text;}
            catch(DecoderFallbackException){}
        }
        return new{item=Metadata(row),data=row.Item.Data,encoding="base64url",preview};
    }
    internal static bool VerifyExportPictures(ExportCopy copy,IEnumerable<RigAssetCatalog.PictureRef> references)=>
        references.All(reference=>copy.Files.SingleOrDefault(file=>file.Item.Id==reference.Id) is { } row&&
            row.Item.Hash==reference.Hash&&Bytes(row.Item) is { } bytes&&ManagedPicture.Inspect(bytes) is not null);
    internal sealed record FolderCopy(string Id,string Name,string? Parent);
    internal sealed record FileCopy(Item Item,string Name,string? Parent);
    internal sealed record ExportCopy(long Revision,FolderCopy[] Folders,FileCopy[] Files);
    internal ExportCopy Export(long revision)
    {
        Verify();if(revision!=journal.Revision)throw new InvalidOperationException("Exact current resource revision required");
        return new(revision,nodes.Values.Where(node=>node is {Kind:"folder",Present:true}).OrderBy(node=>node.Id,StringComparer.Ordinal)
            .Select(node=>new FolderCopy(node.Id,node.Name,node.Parent)).ToArray(),
            items.Values.Where(row=>nodes[row.Item.Id].Present).OrderBy(row=>row.Item.Id,StringComparer.Ordinal)
                .Select(row=>new FileCopy(row.Item,nodes[row.Item.Id].Name,nodes[row.Item.Id].Parent)).ToArray());
    }
    internal ExportCopy CapturePictures(RigAssetCatalog.PictureRef[] references)
    {
        Verify();
        if(!VerifyPictures(references))throw new InvalidDataException("Confirmed picture resource snapshot differs");
        var ids=references.Select(reference=>reference.Id).ToHashSet(StringComparer.Ordinal);
        return new(journal.Revision,[],items.Values.Where(row=>ids.Contains(row.Item.Id)&&nodes[row.Item.Id].Present)
            .OrderBy(row=>row.Item.Id,StringComparer.Ordinal).Select(row=>new FileCopy(row.Item,nodes[row.Item.Id].Name,null)).ToArray());
    }
    public void Dispose()=>stream.Dispose();
}
