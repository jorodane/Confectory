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
    internal const int ModelLimit=TotalLimit;
    static bool ModelName(string name)=>name.EndsWith(".glb",StringComparison.OrdinalIgnoreCase)||name.EndsWith(".fbx",StringComparison.OrdinalIgnoreCase);
    static int ByteLimit(Item item)=>ModelName(item.Name)&&LegacyResourceSnapshot.Kind(item.Name,item.Type)=="mesh"?ModelLimit:FileLimit;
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
        string? Parent=null,string? Name=null,string? UndoOf=null,string[]? Sources=null);
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record ContentRequest([property:JsonRequired]string Id,[property:JsonRequired]long Revision,[property:JsonRequired]string Command,
        [property:JsonRequired]string Resource,[property:JsonRequired]string Hash,string? Text=null,string? UndoOf=null,string? Archive=null);
    sealed record Content(string Command,long Basis,string Resource,string PriorHash,Item Item,string? UndoOf,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? Input=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string? OfficeFormat=null);
    sealed record Node(string Id,string Kind,string Name,string? Parent,bool Present);
    sealed record Mutation(Node? Before,Node After);
    sealed record Layout(string Command,long Basis,string Operation,string Resource,string? Parent,string? Name,string? UndoOf,Mutation[] Changes,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] CopyBatch? Copy=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] string[]? Removed=null)
    {
        internal string[]? Selection=>Copy?.Selected??Removed;
    }
    readonly Dictionary<string,Node> nodes=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> nodeTouched=new(StringComparer.Ordinal);
    readonly Dictionary<string,Layout> layouts=new(StringComparer.Ordinal);
    readonly HashSet<string> undone=new(StringComparer.Ordinal);
    readonly Dictionary<string,(Content Change,Item Before)> contentEdits=new(StringComparer.Ordinal);
    readonly Dictionary<string,string> contentTouched=new(StringComparer.Ordinal);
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
    internal long CurrentRevision=>journal.Revision;
    internal sealed record GrantNode(string Id,string Name,string? Parent,bool Folder,string? Hash,string? Type,bool Text);
    internal GrantNode[] ShareCatalog()
    {
        Verify();
        return nodes.Values.Where(n=>n.Present).Select(n=>new GrantNode(n.Id,n.Name,n.Parent,n.Kind=="folder",
            items.GetValueOrDefault(n.Id)?.Item.Hash,items.GetValueOrDefault(n.Id)?.Item.Type,TextEditable(n.Id))).ToArray();
    }
    bool ParentAvailable(string? parent)=>parent is null||nodes.TryGetValue(parent,out var node)&&node is {Kind:"folder",Present:true};
    internal static byte[]? Bytes(Item? item)
    {
        if(item is null||!Id(item.Id)||!SafeName(item.Name)||
            item.Type is not {Length:<=128}||item.Type.Any(char.IsControl)||item.Size<0||item.Size>ByteLimit(item)||
            item.ModifiedAt is <0 or >9007199254740991||!Hash(item.Hash)||item.Data is null||item.Data.Length>((item.Size+2)/3)*4)return null;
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
    sealed record TextInfo(string Raw,string Editor,string EncodingName,Encoding Codec,byte[] Bom,string Newline)
    {
        public byte[] Encode(string text)=>[..Bom,..Codec.GetBytes(NormalizeText(text).Replace("\n",Newline,StringComparison.Ordinal))];
    }
    static string NormalizeText(string text)=>text.Replace("\r\n","\n",StringComparison.Ordinal).Replace('\r','\n');
    // Same original document codec semantics as the legacy content editor:
    // retain the BOM, native UTF encoding and original newline convention.
    static TextInfo? InspectText(Item item)
    {
        if(item.Size>PreviewLimit||Bytes(item) is not { } bytes)return null;
        try
        {
            byte[] bom=[];Encoding codec=new UTF8Encoding(false,true);string name="utf-8";
            if(bytes.AsSpan().StartsWith(new byte[]{255,254})){bom=[255,254];codec=new UnicodeEncoding(false,false,true);name="utf-16le";}
            else if(bytes.AsSpan().StartsWith(new byte[]{254,255})){bom=[254,255];codec=new UnicodeEncoding(true,false,true);name="utf-16be";}
            else if(bytes.AsSpan().StartsWith(new byte[]{239,187,191}))bom=[239,187,191];
            string text=codec.GetString(bytes.AsSpan(bom.Length));
            if(!ValidText(text))return null;
            return new((bom.Length>0?"\uFEFF":"")+text,NormalizeText(text),name,codec,bom,
                text.Contains("\r\n",StringComparison.Ordinal)?"\r\n":text.Contains('\r')?"\r":"\n");
        }
        catch(DecoderFallbackException){return null;}
    }
    static string? TextPreview(Item item)=>InspectText(item)?.Raw;
    static bool ValidText(string text)=>!text.Any(c=>char.IsControl(c)&&c is not ('\r' or '\n' or '\t'));
    static bool TextFormat(string name)=>Path.GetExtension(name).ToLowerInvariant() is ".txt" or ".md" or ".csv" or ".json" or ".xml";
    bool TextEditable(string id)=>nodes.TryGetValue(id,out var node)&&node is {Kind:"file",Present:true}&&TextFormat(node.Name)&&
        items.TryGetValue(id,out var row)&&TextPreview(row.Item) is not null;
    string? OfficeFormat(string id)=>nodes.TryGetValue(id,out var node)&&node is {Kind:"file",Present:true}&&
        items.TryGetValue(id,out var row)&&Bytes(row.Item) is { } bytes?ManagedOffice.Format(node.Name,row.Item.Type,bytes):null;
    bool ContentEditable(string id)=>TextEditable(id)||OfficeFormat(id) is not null;
    static Content? ParseContent(JsonElement value)
    {
        try
        {
            var row=value.Deserialize<Content>(Web);
            return row is not null&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(row,Web))&&
                Id(row.Command)&&Id(row.Resource)&&row.Basis>=0&&Hash(row.PriorHash)&&
                Bytes(row.Item) is not null&&row.Item.Id==row.Resource&&(row.UndoOf is null||Id(row.UndoOf))?row:null;
        }
        catch(JsonException){return null;}
    }
    bool ContentValid(Content row)
    {
        if(!items.TryGetValue(row.Resource,out var previous)||previous.Item.Hash!=row.PriorHash||
            row.Item.Id!=row.Resource||row.Item.Name!=previous.Item.Name||row.Item.Type!=previous.Item.Type||
            row.Item.Hash==row.PriorHash||total+row.Item.Size>TotalLimit||contentEdits.Count>=LayoutLimit)
            return false;
        if(row.OfficeFormat is not null)
        {
            if(row.Input is not null||OfficeFormat(row.Resource)!=row.OfficeFormat||ManagedOffice.Format(nodes[row.Resource].Name,row.Item.Type,Bytes(row.Item)!)!=row.OfficeFormat)return false;
            if(row.UndoOf is null)return ManagedOffice.CanReplace(Bytes(previous.Item)!,Bytes(row.Item)!,row.OfficeFormat);
        }
        else if(!TextEditable(row.Resource)||TextPreview(row.Item) is null)return false;
        if(row.UndoOf is null)
        {
            // Older confirmed records lack Input; their exact stored
            // bytes remain valid history. New edits carry the normalized
            // UI text and rederive the same format-preserving bytes.
            if(row.Input is null)return true;
            var old=InspectText(previous.Item)!;
            if(row.Input.Length>PreviewLimit||row.Input!=NormalizeText(row.Input)||!ValidText(row.Input)||row.Input==old.Editor)return false;
            try{return Encode(old.Encode(row.Input))==row.Item.Data;}catch(EncoderFallbackException){return false;}
        }
        if(row.Input is not null)return false;
        return contentEdits.TryGetValue(row.UndoOf,out var prior)&&prior.Change.Resource==row.Resource&&prior.Change.UndoOf is null&&
            contentTouched.GetValueOrDefault(row.Resource)==row.UndoOf&&prior.Change.OfficeFormat==row.OfficeFormat&&prior.Change.Item==previous.Item&&row.Item==prior.Before;
    }
    static bool Shape(RevisionTarget target,JsonElement value)=>target.ObjectId switch
    {
        "resource"=>Parse(value) is { } row&&row.Item.Id==target.FieldId,
        "layout"=>ParseLayout(value) is { } layout&&layout.Command==target.FieldId,
        "content"=>ParseContent(value) is { } content&&content.Command==target.FieldId,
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
    // A duplicate stores only the ordered source identities at this exact
    // earlier revision. Replay materializes independent immutable Item records
    // before any later edits to the sources. No second upload or file lookup.
    sealed record CopyBatch(string[] Selected,string[] Origins,long CreatedAt);

    static string? AvailableCopyName(Node original,HashSet<string> taken)
    {
        if(taken.Add(original.Name))return original.Name;
        string stem=original.Name,extension="";
        int dot=stem.LastIndexOf('.');
        if(original.Kind=="file"&&dot>0&&dot<stem.Length-1&&!stem[(dot+1)..].Any(char.IsWhiteSpace))
        {extension=stem[dot..];stem=stem[..dot];}
        int end=stem.Length;
        while(end>0&&char.IsAsciiDigit(stem[end-1]))end--;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        var number=end==stem.Length?2:System.Numerics.BigInteger.Parse(stem[end..],culture)+1;
        string prefix=end==stem.Length?stem+" ":stem[..end];
        for(int i=0;i<=CountLimit+FolderLimit;i++,number++)
        {
            string tail=number.ToString(culture)+extension;
            int length=Math.Min(prefix.Length,180-tail.Length);
            if(length<0)return null;
            if(length>0&&char.IsHighSurrogate(prefix[length-1]))length--;
            string name=prefix[..length]+tail;
            if(SafeName(name)&&taken.Add(name))return name;
        }
        return null;
    }
    bool ValidSelection(LayoutRequest request,string[] selected)=>
        selected.Length is >0 and <=CountLimit+FolderLimit&&selected[0]==request.Resource&&
        selected.Distinct(StringComparer.Ordinal).Count()==selected.Length&&
        selected.All(id=>Id(id)&&nodes.GetValueOrDefault(id) is {Present:true});
    IEnumerable<Node> SelectionClosure(string[] ids)=>ids.SelectMany(id=>new[]{nodes[id]}.Concat(Descendants(id))).DistinctBy(n=>n.Id);
    Layout? Duplicate(LayoutRequest request,long createdAt)
    {
        if(request.Parent!=null||request.Name!=null||request.UndoOf!=null||
           createdAt is <=0 or >3155378975999999999L||
           request.Sources is not {} selected||!ValidSelection(request,selected))return null;
        // Parent-first, stable and de-duplicated even for overlapping selections.
        var order=SelectionClosure(selected).OrderBy(Depth).ToArray();
        int Depth(Node node)
        {
            int depth=0;
            while(node.Parent!=null){node=nodes[node.Parent];depth++;}
            return depth;
        }
        int folders=order.Count(n=>n.Kind=="folder");
        if(nodes.Count-items.Count+folders>FolderLimit||items.Count+order.Length-folders>CountLimit)return null;
        long bytes=total;
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        foreach(var node in order)
        {
            if(node.Kind=="file")
            {
                if(!items.TryGetValue(node.Id,out var stored)||Bytes(stored.Item)==null)return null;
                bytes+=stored.Item.Size;
                if(bytes>TotalLimit)return null;
            }
            string id=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(request.Command+":"+node.Id)).AsSpan(0,16)).ToLowerInvariant();
            if(!Id(id)||nodes.ContainsKey(id)||map.ContainsValue(id))return null;
            map.Add(node.Id,id);
        }
        var changes=new List<Mutation>();
        var names=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
        foreach(var node in order)
        {
            string? parent=node.Parent==null?null:map.GetValueOrDefault(node.Parent,node.Parent);
            if(!names.TryGetValue(parent??"",out var taken))
                names.Add(parent??"",taken=nodes.Values.Where(n=>n.Present&&n.Parent==parent).Select(n=>n.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
            if(AvailableCopyName(node,taken) is not {} name)return null;
            changes.Add(new(null,node with{Id=map[node.Id],Parent=parent,Name=name}));
        }
        if(!ValidTopology(changes))return null;
        return new(request.Command,request.Revision,"duplicate",request.Resource,null,null,null,changes.ToArray(),
            new(selected,order.Select(n=>n.Id).ToArray(),createdAt));
    }
    object LayoutReceipt(Layout layout,bool replayed)
    {
        var selection=layout.Copy is {} batch?
            batch.Selected.Select(id=>layout.Changes[Array.IndexOf(batch.Origins,id)].After.Id).ToArray():
            layout.UndoOf is {} command?layouts[command].Selection:null;
        return new{revision=journal.Revision,replayed,affected=layout.Changes.Length,selection};
    }
    Layout? Plan(LayoutRequest request,long? createdAt=null)
    {
        if(!Id(request.Command)||!Id(request.Resource)||request.Revision<0||layouts.Count>=LayoutLimit)return null;
        // Leave one restoration entry for every retired reference, including this one.
        if(journalName==ReferenceName&&request.Operation=="remove"&&
            layouts.Count+nodes.Values.Count(n=>!n.Present)+2>LayoutLimit)return null;
        if(request.Operation=="duplicate")return Duplicate(request,createdAt??DateTime.UtcNow.Ticks);
        if((request.Sources!=null&&request.Operation!="remove")||createdAt!=null)return null;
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
                if(request.Sources is {} group&&!ValidSelection(request,group))return null;
                changes=SelectionClosure(request.Sources??[current.Id]).Select(node=>new Mutation(node,node with{Present=false})).ToArray();break;
            case "undo" when request.Parent is null&&request.Name is null&&request.UndoOf is { } undo&&layouts.TryGetValue(undo,out var prior)&&
                prior.Operation!="undo"&&(prior.Copy==null||prior.Changes.All(c=>!contentTouched.ContainsKey(c.After.Id)))&&
                prior.Resource==request.Resource&&!undone.Contains(undo)&&prior.Changes.All(change=>nodes.GetValueOrDefault(change.After.Id)==change.After&&nodeTouched.GetValueOrDefault(change.After.Id)==prior.Command):
                // Undo of folder creation is a retirement, never identity
                // reuse. A newly added child makes this plan invalid.
                changes=prior.Changes.Select(change=>new Mutation(change.After,change.Before??change.After with{Present=false})).ToArray();break;
            default:return null;
        }
        if(!ValidTopology(changes))return null;
        return new(request.Command,request.Revision,request.Operation,request.Resource,request.Parent,request.Name,request.UndoOf,changes,Removed:request.Sources);
    }
    bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        // A reusable resource closure is one frame. Replay independently
        // validates every new identity and the aggregate budgets, rather
        // than accepting a partially applied sequence of imports.
        if(journalName==ReferenceName&&commit.Changes.Length!=1)return false;
        if(commit.Changes.Length>1)
        {
            if(commit.Author!="owner"||commit.WorkerOrigin is not null||commit.Changes.Length>CountLimit||
                commit.Changes.Any(change=>change.Target.ObjectId!="resource"||change.BaseVersion!=0||state.ContainsKey(change.Target)||!Shape(change.Target,change.Value)))return false;
            var rows=commit.Changes.Select(change=>Parse(change.Value)!).ToArray();
            return rows.Select(row=>row.Item.Id).Distinct(StringComparer.Ordinal).Count()==rows.Length&&
                rows.All(row=>row.Command==commit.Id.ToString("N")&&row.Basis==commit.Revision-1&&row.Parent is null&&!nodes.ContainsKey(row.Item.Id))&&
                items.Count+rows.Length<=CountLimit&&total+rows.Sum(row=>(long)row.Item.Size)<=TotalLimit;
        }
        if(commit.Author!="owner"||commit.WorkerOrigin is not null||commit.Changes is not [var change]||
            change.BaseVersion!=0||state.ContainsKey(change.Target)||!Shape(change.Target,change.Value))return false;
        if(change.Target.ObjectId=="resource")
        {
            var item=Parse(change.Value)!;
            if(journalName==ReferenceName&&(item.Parent!=null||!ReferencePng(item.Item)))return false;
            return item.Command==commit.Id.ToString("N")&&item.Basis==commit.Revision-1&&
                !nodes.ContainsKey(item.Item.Id)&&ParentAvailable(item.Parent)&&items.Count<CountLimit&&total+item.Item.Size<=TotalLimit;
        }
        if(change.Target.ObjectId=="content")
        {
            if(journalName==ReferenceName)return false;
            var content=ParseContent(change.Value)!;
            return content.Command==commit.Id.ToString("N")&&content.Basis==commit.Revision-1&&ContentValid(content);
        }
        var layout=ParseLayout(change.Value)!;
        if(journalName==ReferenceName&&(layout.Operation is not ("remove" or "undo")||layout.Selection!=null))return false;
        if(layout.Command!=commit.Id.ToString("N")||layout.Basis!=commit.Revision-1)return false;
        var plan=Plan(new("",layout.Basis,layout.Command,layout.Operation,layout.Resource,layout.Parent,layout.Name,layout.UndoOf,layout.Selection),layout.Copy?.CreatedAt);
        return plan is not null&&JsonElement.DeepEquals(change.Value,JsonSerializer.SerializeToElement(plan,Web));
    }
    void Apply(RevisionCommit commit)
    {
        var change=commit.Changes[0];
        if(change.Target.ObjectId=="resource")
        {
            foreach(var resource in commit.Changes)
            {
                var row=Parse(resource.Value)!;items.Add(row.Item.Id,row);total+=row.Item.Size;
                nodes.Add(row.Item.Id,new(row.Item.Id,"file",row.Item.Name,row.Parent,true));nodeTouched[row.Item.Id]=row.Command;
            }
        }
        else if(change.Target.ObjectId=="content")
        {
            var row=ParseContent(change.Value)!;var previous=items[row.Resource];
            contentEdits.Add(row.Command,(row,previous.Item));contentTouched[row.Resource]=row.Command;
            items[row.Resource]=previous with{Item=row.Item};total+=row.Item.Size;
        }
        else
        {
            var layout=ParseLayout(change.Value)!;
            if(layout.Copy is {} copy)
                for(int i=0;i<layout.Changes.Length;i++)
                {
                    var node=layout.Changes[i].After;
                    if(node.Kind!="file")continue;
                    // Keep the original import-format contract even if the display name changed.
                    var item=items[copy.Origins[i]].Item with{Id=node.Id};
                    items.Add(node.Id,new(item,layout.Basis,layout.Command,copy.CreatedAt,node.Parent));
                    total+=item.Size;
                }
            foreach(var mutation in layout.Changes){nodes[mutation.After.Id]=mutation.After;nodeTouched[mutation.After.Id]=layout.Command;}
            layouts.Add(layout.Command,layout);
            if(layout.UndoOf is { } prior)undone.Add(prior);
        }
    }
    // Project artwork is a separate Home-only collection. Neither resource
    // exports nor picture selectors see its identities or payloads.
    internal const string ReferenceName="project-references.journal";
    readonly string journalName;
    internal static bool ReferencePng(Item? item)=>item is {Type:"image/png"}&&Bytes(item) is { } data&&
        item.Name.EndsWith(".png",StringComparison.OrdinalIgnoreCase)&&ManagedPicture.Inspect(data) is not null;
    internal ManagedResourceLedger(TargetJournalDirectory directory,bool create,string scope,bool references=false)
    {
        journalName=references?ReferenceName:Name;
        this.directory=directory;stream=directory.OpenJournal(create,journalName);
        try
        {
            journal=new RevisionJournal(stream,create,(references?"project-reference-copy-v1/":"managed-resource-copy-v1/")+scope,new Dictionary<RevisionTarget,RevisionValue>(),
                Shape,()=>directory.VerifyJournal(stream,journalName),recoverIncompleteTail:false,validateCommit:Validate,createTarget:Shape,onApplied:Apply,managedResourceFrames:!references);
            digest=PhysicalDigest();confirmedLength=stream.Length;
            if(create)directory.CompleteInitialization();
        }
        catch{stream.Dispose();throw;}
    }
    byte[] PhysicalDigest(long? prefixLength=null,byte[]? prefixDigest=null)
    {
        directory.VerifyJournal(stream,journalName);
        long position=stream.Position,length=stream.Length;
        if(length>PhysicalLimit||prefixLength>length)throw new IOException("Resource journal exceeds bound or lost its accepted prefix");
        try
        {
            // Check the same bytes and prefix without copying the whole
            // resource history into a new buffer on every motion sample.
            stream.Position=0;
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer=new byte[65536];
            void Append(long end){
                while(stream.Position<end){
                    int n=(int)Math.Min(buffer.Length,end-stream.Position);
                    stream.ReadExactly(buffer.AsSpan(0,n));
                    hash.AppendData(buffer,0,n);
                }
            }
            if(prefixLength is {} old&&prefixDigest is not null){
                Append(old);
                if(!hash.GetCurrentHash().AsSpan().SequenceEqual(prefixDigest))
                    throw new IOException("Resource journal accepted prefix changed");
            }
            Append(length);
            if(stream.Length!=length||stream.Position!=length)throw new IOException("Resource journal changed");
            directory.VerifyJournal(stream,journalName);
            return hash.GetHashAndReset();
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
        var node=nodes[row.Item.Id];return new {row.Item.Id,name=node.Name,parent=node.Parent,present=node.Present,kind=LegacyResourceSnapshot.Kind(row.Item.Name,row.Item.Type),row.Item.Type,row.Item.Size,row.Item.Hash,row.Item.ModifiedAt,createdAt=new DateTime(row.CreatedAt,DateTimeKind.Utc)};
    }
    static object Limits()=>new{fileBytes=FileLimit,modelBytes=ModelLimit,totalBytes=TotalLimit,count=CountLimit,previewBytes=PreviewLimit,folders=FolderLimit,layoutChanges=LayoutLimit};
    internal static object Empty()=>new{revision=0,totalBytes=0,items=Array.Empty<object>(),folders=Array.Empty<object>(),undo=Array.Empty<object>(),contentUndo=Array.Empty<object>(),limits=Limits()};
    internal bool HasIdentity(string id){Verify();return nodes.ContainsKey(id);}
    internal long ConfirmedRevision=>journal.Revision;
    internal ExportCopy CurrentExport()=>Export(journal.Revision);
    internal static object ImportedMetadata(Item item)=>new{item.Id,item.Name,parent=(string?)null,present=true,kind="image",item.Type,item.Size,item.Hash,item.ModifiedAt,
        createdAt=DateTime.UnixEpoch,imported=true};
    internal static object ImportedRead(Item item)=>new{item=ImportedMetadata(item),data=item.Data,encoding="base64url",preview=(string?)null,editable=false};
    internal static PictureChoice ImportedPicture(Item item)
    {
        var image=ManagedPicture.Inspect(Bytes(item)??throw new InvalidDataException("Invalid imported picture"))??throw new InvalidDataException("Invalid imported picture");
        return new(item.Id,item.Name,item.Hash,item.Size,image.Width,image.Height);
    }
    internal static ExportCopy MergeImported(ExportCopy copy,IEnumerable<Item> imported)
    {
        var files=copy.Files.ToDictionary(row=>row.Item.Id,StringComparer.Ordinal);
        foreach(var item in imported)
            if(files.TryGetValue(item.Id,out var prior))
            {
                if(prior.Item.Hash!=item.Hash||prior.Item.Data!=item.Data)throw new InvalidDataException("Conflicting imported resource identity");
            }
            else files.Add(item.Id,new(item,item.Name,null));
        return new(copy.Revision,copy.Folders,files.Values.OrderBy(row=>row.Item.Id,StringComparer.Ordinal).ToArray());
    }
    internal object Load()
    {
        Verify();
        return new{revision=journal.Revision,totalBytes=total,items=items.Values.Where(row=>nodes[row.Item.Id].Present).Select(Metadata).ToArray(),
            folders=nodes.Values.Where(node=>node is {Kind:"folder",Present:true}).Select(node=>new{node.Id,node.Name,node.Parent}).ToArray(),
            undo=layouts.Values.Reverse().Where(row=>row.Operation!="undo"&&!undone.Contains(row.Command)&&
                Plan(new("",journal.Revision,Guid.NewGuid().ToString("N"),"undo",row.Resource,UndoOf:row.Command)) is not null)
                .Take(journalName==ReferenceName?CountLimit:24).Select(row=>new{row.Command,row.Resource,row.Operation,name=row.Changes[0].After.Name,affected=row.Changes.Length}).ToArray(),
            contentUndo=contentEdits.Values.Reverse().Where(row=>row.Change.UndoOf is null&&contentTouched.GetValueOrDefault(row.Change.Resource)==row.Change.Command&&ContentEditable(row.Change.Resource)&&total+row.Before.Size<=TotalLimit&&contentEdits.Count<LayoutLimit).Take(24).Select(row=>new{row.Change.Command,row.Change.Resource,hash=row.Change.Item.Hash,previousHash=row.Before.Hash,previousSize=row.Before.Size}).ToArray(),limits=Limits()};
    }
    internal static bool ValidRequest(ImportRequest request)=>request.Revision>=0&&Id(request.Command)&&Bytes(request.Item) is not null&&(request.Parent is null||Id(request.Parent));
    void Commit(Guid command,RevisionTarget target,JsonElement value)
    {
        // Conservatively reserve framing/commit metadata before writing.
        if(confirmedLength+JsonSerializer.SerializeToUtf8Bytes(value).Length+2048>PhysicalLimit)throw new InvalidOperationException("Resource journal budget reached");
        journal.Commit(command,"owner",[new(target,0,value)]);
        try{digest=PhysicalDigest(confirmedLength,digest);confirmedLength=stream.Length;}catch{blocked=true;throw;}
    }
    internal static void ValidateClosureInput(Item[] incoming)
    {
        if(incoming is not {Length:>0 and <=CountLimit}||incoming.Any(item=>Bytes(item) is null)||
            incoming.Select(item=>item.Id).Distinct(StringComparer.Ordinal).Count()!=incoming.Length||
            incoming.Sum(item=>(long)item.Size)>TotalLimit)
            throw new InvalidDataException("Exact bounded reusable resource closure required");
    }
    static RevisionChange[] ClosureChanges(Item[] items,long revision,Guid command)=>items.Select(item=>
        new RevisionChange(new("resource",item.Id),0,JsonSerializer.SerializeToElement(new Stored(item,revision,command.ToString("N"),DateTime.UtcNow.Ticks),Web))).ToArray();
    static long ClosureFrameBytes(RevisionChange[] changes)=>JsonSerializer.SerializeToUtf8Bytes(changes).LongLength+4096;
    internal static void ValidateFreshClosure(Item[] incoming)
    {
        ValidateClosureInput(incoming);
        if(ClosureFrameBytes(ClosureChanges(incoming,0,Guid.NewGuid()))>900*1024)
            throw new InvalidOperationException("Reusable resource closure exceeds one atomic frame");
    }
    internal object ImportClosure(long revision,Item[] incoming)
    {
        Verify();ValidateClosureInput(incoming);
        if(revision!=journal.Revision)throw new InvalidOperationException("Exact current resource revision required");
        var missing=new List<Item>();
        foreach(var item in incoming)
        {
            if(!nodes.TryGetValue(item.Id,out var node)){missing.Add(item);continue;}
            if(node is not {Kind:"file",Present:true}||!items.TryGetValue(item.Id,out var prior)||
                prior.Item.Hash!=item.Hash||prior.Item.Size!=item.Size||prior.Item.Data!=item.Data)
                throw new InvalidOperationException("Reusable resource identity already belongs to different or retired data");
        }
        if(missing.Count==0)return new{revision=journal.Revision,imported=0,reused=incoming.Length};
        if(items.Count+missing.Count>CountLimit||total+missing.Sum(item=>(long)item.Size)>TotalLimit)
            throw new InvalidOperationException("Reusable resource closure exceeds storage budget");
        var command=Guid.NewGuid();var changes=ClosureChanges(missing.ToArray(),revision,command);
        long frame=ClosureFrameBytes(changes);
        if(frame>900*1024||confirmedLength+frame>PhysicalLimit)
            throw new InvalidOperationException("Reusable resource closure exceeds one atomic frame");
        journal.Commit(command,"owner",changes);
        try{digest=PhysicalDigest(confirmedLength,digest);confirmedLength=stream.Length;}catch{blocked=true;throw;}
        return new{revision=journal.Revision,imported=missing.Count,reused=incoming.Length-missing.Count};
    }
    internal object Import(ImportRequest request)
    {
        Verify();
        if(!ValidRequest(request))throw new InvalidOperationException("Exact bounded resource copy required");
        Guid command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            var previous=prior.Changes is [var change]&&change.Target.ObjectId=="resource"?Parse(change.Value):null;
            if(previous is null||previous.Basis!=request.Revision||previous.Item!=request.Item||previous.Parent!=request.Parent)throw new InvalidOperationException("Resource command already used");
            return new{revision=journal.Revision,item=Metadata(previous),replayed=true};
        }
        if(request.Revision!=journal.Revision||nodes.ContainsKey(request.Item.Id)||!ParentAvailable(request.Parent)||items.Count>=CountLimit||total+request.Item.Size>TotalLimit)
            throw new InvalidOperationException("Stale resource revision, duplicate ID, invalid folder or storage budget");
        var row=new Stored(request.Item,request.Revision,request.Command,DateTime.UtcNow.Ticks,request.Parent);
        Commit(command,new("resource",request.Item.Id),JsonSerializer.SerializeToElement(row,Web));
        return new{revision=journal.Revision,item=Metadata(row),replayed=false};
    }
    internal static bool ValidInitialLayout(LayoutRequest request)=>request.Sources==null&&request.Revision==0&&request.Operation=="folder"&&request.Parent is null&&request.UndoOf is null&&SafeName(request.Name)&&Id(request.Resource)&&Id(request.Command);
    internal object ChangeLayout(LayoutRequest request,IReadOnlySet<string>? protectedPictures=null,Func<string,bool>? reserved=null)
    {
        Verify();
        if(!Id(request.Command))throw new InvalidOperationException("Exact resource command required");
        var command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } prior)
        {
            var stored=prior.Changes[0].Target.ObjectId=="layout"?ParseLayout(prior.Changes[0].Value):null;
            if(stored is null||stored.Basis!=request.Revision||stored.Operation!=request.Operation||stored.Resource!=request.Resource||
                stored.Parent!=request.Parent||stored.Name!=request.Name||stored.UndoOf!=request.UndoOf||
                (stored.Selection is {} replay?request.Sources==null||!replay.SequenceEqual(request.Sources):request.Sources!=null))throw new InvalidOperationException("Resource command already used");
            return LayoutReceipt(stored,true);
        }
        if(request.Revision!=journal.Revision||Plan(request) is not { } plan)throw new InvalidOperationException("Stale or invalid resource layout, dependency or budget");
        if(plan.Copy is {} copy&&(copy.Origins.Any(id=>reserved?.Invoke(id)==true)||
            plan.Changes.Any(c=>reserved?.Invoke(c.After.Id)==true||protectedPictures?.Contains(c.After.Id)==true)))
            throw new InvalidOperationException("Pack resource identity is reserved");
        if(protectedPictures is not null&&plan.Changes.Any(change=>!change.After.Present&&protectedPictures.Contains(change.After.Id)))
            throw new InvalidOperationException("Confirmed picture frame references this resource; unlink before removal");
        Commit(command,new("layout",request.Command),JsonSerializer.SerializeToElement(plan,Web));
        return LayoutReceipt(plan,false);
    }
    internal object ChangeContent(ContentRequest request,IReadOnlySet<string>? protectedPictures=null)
    {
        Verify();
        if(!Id(request.Command)||!Id(request.Resource)||!Hash(request.Hash)||request.Revision<0||
            (request.Text is null?0:1)+(request.UndoOf is null?0:1)+(request.Archive is null?0:1)!=1||request.UndoOf is not null&&!Id(request.UndoOf))
            throw new InvalidOperationException("Exact bounded text edit or inverse required");
        Guid command=Guid.ParseExact(request.Command,"N");
        if(journal.Find(command) is { } existing)
        {
            var prior=existing.Changes[0].Target.ObjectId=="content"?ParseContent(existing.Changes[0].Value):null;
            if(prior is null||prior.Basis!=request.Revision||prior.Resource!=request.Resource||prior.PriorHash!=request.Hash||
                prior.UndoOf!=request.UndoOf||request.Text is not null&&(prior.OfficeFormat is not null||(prior.Input??TextPreview(prior.Item))!=request.Text)||
                request.Archive is not null&&(prior.OfficeFormat is null||prior.Item.Data!=request.Archive))
                throw new InvalidOperationException("Resource command already used");
            return new{revision=journal.Revision,item=Metadata(items[request.Resource]),replayed=true};
        }
        if(request.Revision!=journal.Revision||!ContentEditable(request.Resource)||!items.TryGetValue(request.Resource,out var current)||
            current.Item.Hash!=request.Hash||protectedPictures?.Contains(request.Resource)==true)
            throw new InvalidOperationException("Stale resource revision, unsupported text or referenced picture");
        string? office=null;Item next;
        if(request.UndoOf is { } undo)
        {
            if(!contentEdits.TryGetValue(undo,out var prior))throw new InvalidOperationException("Exact prior text edit required");
            next=prior.Before;office=prior.Change.OfficeFormat;
        }
        else if(request.Archive is { } archive)
        {
            office=OfficeFormat(request.Resource);
            if(office is null||archive.Length>((FileLimit+2)/3)*4)throw new InvalidOperationException("Bounded editable Office archive required");
            byte[] bytes;
            try{bytes=Convert.FromBase64String(archive.Replace('-','+').Replace('_','/'));}catch(FormatException){throw new InvalidOperationException("Office archive encoding differs");}
            if(bytes.Length>FileLimit||Encode(bytes)!=archive)throw new InvalidOperationException("Office archive budget or encoding differs");
            next=current.Item with{Data=archive,Size=bytes.Length,Hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),ModifiedAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
        }
        else
        {
            if(!TextEditable(request.Resource))throw new InvalidOperationException("Text asset required");
            string text=request.Text!;
            if(text.Length>PreviewLimit||text!=NormalizeText(text)||!ValidText(text))throw new InvalidOperationException("Bounded UTF-8 text required");
            byte[] bytes;
            try{bytes=InspectText(current.Item)!.Encode(text);}catch(EncoderFallbackException){throw new InvalidOperationException("Bounded UTF-8 text required");}
            if(bytes.Length>PreviewLimit)throw new InvalidOperationException("Text byte budget exceeded");
            next=current.Item with{Data=Encode(bytes),Size=bytes.Length,Hash=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),ModifiedAt=DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()};
        }
        var row=new Content(request.Command,request.Revision,request.Resource,request.Hash,next,request.UndoOf,request.Text,office);
        if(!ContentValid(row))throw new InvalidOperationException("Stale, unchanged, invalid text/inverse or storage budget");
        Commit(command,new("content",request.Command),JsonSerializer.SerializeToElement(row,Web));
        return new{revision=journal.Revision,item=Metadata(items[request.Resource]),replayed=false};
    }
    bool Obj(Stored row)=>nodes[row.Item.Id].Present&&row.Item.Size is >0 and <=131072&&
        row.Item.Name.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)&&LegacyResourceSnapshot.Kind(row.Item.Name,row.Item.Type)=="mesh";
    bool BinaryModel(Stored row,string extension)=>nodes[row.Item.Id].Present&&row.Item.Size is >0 and <=ModelLimit&&
        row.Item.Name.EndsWith(extension,StringComparison.OrdinalIgnoreCase)&&LegacyResourceSnapshot.Kind(row.Item.Name,row.Item.Type)=="mesh";
    bool SkinSource(Stored row,bool expanded)=>BinaryModel(row,".glb")&&(expanded||row.Item.Size<=FileLimit)||
        expanded&&BinaryModel(row,".fbx");
    internal object[] Skins(bool expanded){
        Verify();
        return items.Values.Where(row=>SkinSource(row,expanded)).Select(row=>(object)new{row.Item.Id,row.Item.Hash,row.Item.Size,name=nodes[row.Item.Id].Name,folder=FolderOf(row.Item.Id)}).ToArray();
    }
    internal object[] Models(string extension){
        Verify();
        return items.Values.Where(row=>BinaryModel(row,extension)).Select(row=>(object)new{row.Item.Id,row.Item.Hash,row.Item.Size,name=nodes[row.Item.Id].Name,folder=FolderOf(row.Item.Id)}).ToArray();
    }
    internal object FbxJoints(string id,string hash,int jointLimit){
        Verify();
        if(!Id(id)||!Hash(hash)||!items.TryGetValue(id,out var row)||!BinaryModel(row,".fbx")||row.Item.Hash!=hash||Bytes(row.Item) is not {} bytes)
            throw new InvalidOperationException();
        return FbxSkeleton.Extract(bytes,jointLimit);
    }
    internal string ReadSkin(string id,string hash,bool expanded){
        Verify();
        if(!Id(id)||!Hash(hash)||!items.TryGetValue(id,out var row)||!SkinSource(row,expanded)||row.Item.Hash!=hash||Bytes(row.Item) is not {} bytes)
            throw new InvalidOperationException("관리 모델의 ID 또는 해시가 변경되었습니다.");
        return Convert.ToBase64String(bytes);
    }
    internal object[] Meshes()
    {
        Verify();
        return items.Values.Where(Obj).Select(row=>(object)new{row.Item.Id,row.Item.Hash,row.Item.Size,name=nodes[row.Item.Id].Name,folder=FolderOf(row.Item.Id)}).ToArray();
    }
    internal string ReadMeshes(IEnumerable<RigAssetCatalog.PictureRef> references)
    {
        Verify();
        var sources=new Dictionary<string,string>(StringComparer.Ordinal);
        var encoding=new UTF8Encoding(false,true);
        foreach(var source in references)
        {
            if(items.TryGetValue(source.Id,out var item)&&SkinSource(item,true)){
                if(sources.Count!=0||references.Count()!=1)throw new InvalidOperationException("Single skin required");
                if(item.Item.Hash!=source.Hash||Bytes(item.Item) is not {} model)throw new InvalidOperationException("Exact managed model required");
                sources.Add(source.Id,Convert.ToBase64String(model));continue;
            }
            if(!items.TryGetValue(source.Id,out var row)||!Obj(row)||row.Item.Hash!=source.Hash||Bytes(row.Item) is not { } bytes)
                throw new InvalidOperationException("Exact managed OBJ required");
            sources.Add(source.Id,encoding.GetString(bytes));
        }
        return System.Text.Json.JsonSerializer.Serialize(sources);
    }
    internal string ReadMesh(RigAssetCatalog.Attachment request)=>ReadMesh(request.Id,request.Hash);
    internal string ReadMesh(string id,string hash)
    {
        Verify();
        if(!Id(id)||!Hash(hash)||!items.TryGetValue(id,out var row)||!Obj(row)||
           row.Item.Hash!=hash||Bytes(row.Item) is not { } bytes)
            throw new InvalidOperationException("Exact managed OBJ required");
        return new UTF8Encoding(false,true).GetString(bytes);
    }
    internal sealed record PictureChoice(string Id,string Name,string Hash,int Size,int Width,int Height,string? Folder=null);
    PictureChoice? Picture(Stored row)
    {
        if(!nodes[row.Item.Id].Present||Bytes(row.Item) is not { } bytes||ManagedPicture.Inspect(bytes) is not { } image)return null;
        var node=nodes[row.Item.Id];
        return new(row.Item.Id,node.Name,row.Item.Hash,row.Item.Size,image.Width,image.Height,FolderOf(row.Item.Id));
    }
    string FolderOf(string resource)
    {
        var folders=new Stack<string>();
        for(string? id=nodes[resource].Parent;id is not null;id=nodes[id].Parent)
            folders.Push(nodes[id].Name);
        return string.Join(" / ",folders);
    }
    // Match RunAudio.DecodeWave at admission, commit and detached reconstruction.
    static bool CanonicalWave(Item item)
    {
        if(Bytes(item) is not {Length:>=46 and <=FileLimit} bytes||bytes.Length%2!=0)return false;
        int Read(int i)=>System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(i,4));
        return bytes.AsSpan(0,4).SequenceEqual("RIFF"u8)&&Read(4)==bytes.Length-8&&bytes.AsSpan(8,8).SequenceEqual("WAVEfmt "u8)&&
            Read(16)==16&&Read(20)==0x00010001&&Read(24)==16000&&Read(28)==32000&&Read(32)==0x00100002&&
            bytes.AsSpan(36,4).SequenceEqual("data"u8)&&Read(40)==bytes.Length-44;
    }
    internal sealed record WaveChoice(string Id,string Hash,string Name,int Samples,string? Folder=null);
    internal WaveChoice[] Waves()
    {
        Verify();
        return items.Values.Where(row=>nodes[row.Item.Id].Present&&CanonicalWave(row.Item))
            .Select(row=>new WaveChoice(row.Item.Id,row.Item.Hash,nodes[row.Item.Id].Name,(row.Item.Size-44)/2,FolderOf(row.Item.Id))).ToArray();
    }
    internal int WaveSamples(WidgetLayouts.WaveRef wave)=>
        items.TryGetValue(wave.Id,out var row)&&nodes[wave.Id].Present&&row.Item.Hash==wave.Hash?(row.Item.Size-44)/2:0;
    internal object ReadWave(WidgetLayouts.WaveRef wave)
    {
        if(!Id(wave.Id)||!VerifyWave(wave))throw new InvalidOperationException("Current verified managed WAV required");
        return new{wave.Id,wave.Hash,data=items[wave.Id].Item.Data,encoding="base64url"};
    }
    internal bool VerifyReference(Confectory.Core.ManagedReference r)=>
        r.Valid()&&items.TryGetValue(r.Id,out var row)&&LegacyResourceSnapshot.Kind(row.Item.Name,row.Item.Type)==r.Kind&&
        (r.Format switch{"png"=>VerifyPictures([new(r.Id,r.Hash)]),"wav"=>VerifyWave(new(r.Id,r.Hash)),_=>false});

    internal bool VerifyWave(WidgetLayouts.WaveRef wave)
    {
        Verify();
        return items.TryGetValue(wave.Id,out var row)&&nodes[wave.Id].Present&&row.Item.Hash==wave.Hash&&CanonicalWave(row.Item);
    }
    internal static bool VerifyExportWaves(ExportCopy copy,IEnumerable<WidgetLayouts.WaveRef> waves)=>
        waves.All(wave=>copy.Files.SingleOrDefault(f=>f.Item.Id==wave.Id) is {} row&&row.Item.Hash==wave.Hash&&CanonicalWave(row.Item));
    internal PictureChoice[] Pictures()
    {
        Verify();return items.Values.Select(Picture).OfType<PictureChoice>().ToArray();
    }
    internal PictureChoice? SpriteSource(RigAssetCatalog.PictureRef reference)
    {
        Verify();
        return items.TryGetValue(reference.Id,out var row)&&row.Item.Hash==reference.Hash?Picture(row):null;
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
        var text=InspectText(row.Item);
        return new{item=Metadata(row),data=row.Item.Data,encoding="base64url",preview=text?.Raw,textEncoding=text?.EncodingName,
            editorText=text?.Editor,editable=TextEditable(request.Resource),officeFormat=OfficeFormat(request.Resource)};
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
    // Projection is by the committed binding IDs. Verify the journal even
    // on a miss, but never enumerate or copy unrelated attachment payloads.
    internal ExportCopy SelectBindings(IReadOnlySet<string> ids)
    {
        Verify();
        var files=new List<FileCopy>();
        foreach(string id in ids.Order(StringComparer.Ordinal))
            if(items.TryGetValue(id,out var row)&&nodes[id].Present)
                files.Add(new(row.Item,nodes[id].Name,null));
        return new(journal.Revision,[],files.ToArray());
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
