using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Confectory.Headless.Core;

// Separate owner-private journal: participant authority and shared chat
// are not project declarations, edits, or Build inputs.
internal sealed partial class LocalCollaborationLedger : IDisposable
{
    internal sealed record Member(string Id,string CredentialHash,string Mode,string? Object,bool Revoked=false);
    internal sealed record Attachment(string Name,byte[] Bytes);
    internal sealed record Message(string Id,string Author,long UtcTicks,string Text,Attachment? File);
    const string Members="member",Chat="chat",Yogi="yogi";
    const int MaxMembers=128,MaxMessages=256,MaxYogi=64;
    internal string ProjectIdentity{get;}
    readonly FileStream stream;
    readonly RevisionJournal journal;
    // Closing admission invalidates all credentials issued before this journal
    // boundary. It does not alter the membership, ACL or project revision.
    static readonly RevisionTarget ClosedRoom=new("room","closed");
    readonly HashSet<string> retiredKeys=new(StringComparer.Ordinal);
    internal bool RetiredKey(string key)=>retiredKeys.Contains(key);
    internal void RetireRoom()
    {
        if(members.Values.All(m=>m.Revoked||RetiredKey(m.CredentialHash)))return;
        // Each retirement covers a new set of credentials. A second literal
        // true would be an empty delta, rejected by the revision journal.
        var previous=journal.Contains(ClosedRoom)?journal.Get(ClosedRoom).Version:0;
        journal.Commit(Guid.NewGuid(),"owner",[new(ClosedRoom,previous,
            JsonSerializer.SerializeToElement(checked(previous+1)))]);
    }
    readonly Dictionary<string,Member> members=new(StringComparer.Ordinal);
    readonly Dictionary<string,Message> messages=new(StringComparer.Ordinal);
    readonly List<string> order=[];
    readonly Dictionary<string,NativeYogiDelivery.Record> yogis=new(StringComparer.Ordinal);
    readonly List<string> yogiOrder=[];
    readonly List<(long Revision,string Id,string Mode,bool Revoked)> memberAudit=[];
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    internal static string Hash(string token)=>Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(token)));
    static bool Hex(string? text,int length)=>text?.Length==length&&text.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    static bool Participant(string? id)=>id is {Length:>0 and <=61}&&id.All(c=>char.IsLetterOrDigit(c)||c is '-' or '_');
    static bool MemberShape(Member? member)=>member is not null&&Participant(member.Id)&&Hex(member.CredentialHash,64)&&
        member.Mode is "editor" or "viewer" or "scoped-viewer"&&
        (member.Mode=="scoped-viewer"?member.Object is {Length:>0 and <=512}:member.Object is null);
    static bool AttachmentShape(Attachment? file)=>file is null||file.Name is {Length:>0 and <=128}&&file.Name is not ("." or "..")&&
        file.Name.All(c=>!char.IsControl(c)&&c is not ('/' or '\\' or ':' or '"' or '\r' or '\n'))&&
        file.Bytes is {Length:>0 and <=49152};
    static bool MessageShape(Message? message)=>message is not null&&Guid.TryParseExact(message.Id,"N",out _)&&
        (message.Author=="owner"||Participant(message.Author))&&message.UtcTicks is >0 and <=3155378975999999999L&&
        message.Text is {Length:<=2048}&&(!string.IsNullOrWhiteSpace(message.Text)||message.File is not null)&&AttachmentShape(message.File);
    static T? Exact<T>(JsonElement value) where T:class
    {
        try{var parsed=value.Deserialize<T>(Web);return parsed is not null&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(parsed,Web))?parsed:null;}
        catch(JsonException){return null;}
    }
    internal LocalCollaborationLedger(TargetJournalDirectory directory,bool create,string scope)
    {
        ProjectIdentity=NativeYogiDelivery.Hash(scope);
        stream=directory.OpenJournal(create,"collaboration.journal");
        try
        {
            journal=new RevisionJournal(stream,create,"local-collaboration-v1/"+scope,
                new Dictionary<RevisionTarget,RevisionValue>(),Shape,()=>directory.VerifyJournal(stream,"collaboration.journal"),
                recoverIncompleteTail:false,validateCommit:Validate,createTarget:Shape,onApplied:Apply);
        }
        catch{stream.Dispose();throw;}
    }
    bool Shape(RevisionTarget target,JsonElement value)=>target.ObjectId switch
    {
        "room"=>target==ClosedRoom&&(value.ValueKind==JsonValueKind.True||
            value.ValueKind==JsonValueKind.Number&&value.TryGetInt64(out var marker)&&marker>0),
        "content-policy"=>target==ContentTarget&&ValidContent(Exact<Content>(value)),
        DirectoryPolicy=>target==AudienceTarget&&ValidDirectory(value),
        Members=>Exact<Member>(value) is { } member&&MemberShape(member)&&member.Id==target.FieldId,
        Chat=>Exact<Message>(value) is { } message&&MessageShape(message)&&message.Id==target.FieldId,
        Yogi=>Exact<NativeYogiDelivery.Record>(value) is { } yogi&&NativeYogiDelivery.Valid(yogi,ProjectIdentity)&&yogi.Id==target.FieldId,
        _=>false
    };
    bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> state)
    {
        if(commit.Revision>2048||commit.Changes is not [var change])return false;
        if(change.Target==ClosedRoom)return commit.Author=="owner"&&
            (change.Value.ValueKind==JsonValueKind.True // old journal
             ||change.Value.ValueKind==JsonValueKind.Number&&change.Value.GetInt64()==change.BaseVersion+1);
        if(change.Target==ContentTarget)return commit.Author=="owner"&&ValidContent(Exact<Content>(change.Value));
        if(change.Target==AudienceTarget)return ReadDirectory(change.Value) is {} next&&(commit.Author=="owner"||PermittedEdge(commit.Author,next));
        if(change.Target.ObjectId==Members)
        {
            var member=Exact<Member>(change.Value)!;
            if(commit.Author!="owner")return false;
            if(!members.TryGetValue(member.Id,out var previous))
                return members.Count<MaxMembers&&!member.Revoked&&members.Values.All(item=>item.CredentialHash!=member.CredentialHash);
            return !previous.Revoked&&previous.CredentialHash==member.CredentialHash&&previous.Object==member.Object&&
                (member.Revoked?member.Mode==previous.Mode:previous.Mode!="scoped-viewer"&&member.Mode!="scoped-viewer");
        }
        bool Eligible(string id)=>id=="owner"||members.TryGetValue(id,out var member)&&!member.Revoked&&member.Mode!="scoped-viewer";
        if(change.Target.ObjectId==Yogi)
        {
            var record=Exact<NativeYogiDelivery.Record>(change.Value)!;
            return change.BaseVersion==0&&yogis.Count<MaxYogi&&record.Author==commit.Author&&Eligible(record.Author)&&Eligible(record.Recipient)&&Directory.Sees(record.Author,record.Recipient);
        }
        if(change.Target.ObjectId!=Chat||change.BaseVersion!=0||messages.Count>=MaxMessages)return false;
        var message=Exact<Message>(change.Value)!;
        return message.Author==commit.Author&&
            (message.Author=="owner"||members.TryGetValue(message.Author,out var m)&&!m.Revoked&&m.Mode!="scoped-viewer");
    }
    void Apply(RevisionCommit commit)
    {
        var change=commit.Changes[0];
        if(change.Target==ClosedRoom){
            foreach(var member in members.Values)retiredKeys.Add(member.CredentialHash);
            return;
        }
        if(change.Target==ContentTarget){Policy=Exact<Content>(change.Value)!;return;}
        if(change.Target==AudienceTarget){Directory=ReadDirectory(change.Value)!;return;}
        if(change.Target.ObjectId==Members){var member=Exact<Member>(change.Value)!;members[member.Id]=member;memberAudit.Add((commit.Revision,member.Id,member.Mode,member.Revoked));}
        else if(change.Target.ObjectId==Yogi){var yogi=Exact<NativeYogiDelivery.Record>(change.Value)!;yogis.Add(yogi.Id,yogi);yogiOrder.Add(yogi.Id);}
        else{var message=Exact<Message>(change.Value)!;messages.Add(message.Id,message);order.Add(message.Id);}
    }
    internal IEnumerable<Member> MembersList=>members.Values;
    internal object[] MemberAudit()=>memberAudit.TakeLast(50).Select(m=>(object)new{m.Revision,m.Id,m.Mode,m.Revoked}).ToArray();
    internal bool Available=>!journal.IsUncertain;
    internal void SetMember(Member member)
    {
        var target=new RevisionTarget(Members,member.Id);
        journal.Commit(Guid.NewGuid(),"owner",[new(target,journal.Contains(target)?journal.Get(target).Version:0,JsonSerializer.SerializeToElement(member,Web))]);
    }
    internal Member? FindMember(string id)=>members.GetValueOrDefault(id);
    internal long MemberVersion(string id)=>journal.Contains(new RevisionTarget(Members,id))?journal.Get(new RevisionTarget(Members,id)).Version:0;
    internal Message Append(string author,string id,string text,Attachment? attachment,out bool fresh)
    {
        if(!Guid.TryParseExact(id,"N",out Guid guid)||guid==Guid.Empty)throw new InvalidOperationException("Exact chat request ID required");
        if(messages.TryGetValue(id,out var old))
        {
            if(old.Author!=author||old.Text!=text||old.File?.Name!=attachment?.Name||
                !(old.File?.Bytes??[]).AsSpan().SequenceEqual(attachment?.Bytes??[]))throw new InvalidOperationException("Chat request already used");
            fresh=false;return old;
        }
        var message=new Message(id,author,DateTime.UtcNow.Ticks,text,attachment);
        if(!MessageShape(message)||messages.Count>=MaxMessages)throw new InvalidOperationException("Bounded chat message required or archive full");
        journal.Commit(guid,author,[new(new(Chat,id),0,JsonSerializer.SerializeToElement(message,Web))]);
        fresh=true;return message;
    }
    internal NativeYogiDelivery.Record? FindYogi(string id)=>yogis.GetValueOrDefault(id);
    internal void AppendYogi(NativeYogiDelivery.Record record)
    {
        if(!NativeYogiDelivery.Valid(record,ProjectIdentity)||yogis.Count>=MaxYogi||!Guid.TryParseExact(record.Id,"N",out var id)||id==Guid.Empty)
            throw new InvalidOperationException("Native Yogi delivery refused");
        journal.Commit(id,record.Author,[new(new(Yogi,record.Id),0,JsonSerializer.SerializeToElement(record,Web))]);
    }
    internal NativeYogiDelivery.Record[] OwnerYogis()=>yogiOrder.Select(id=>yogis[id]).Where(record=>record.Author=="owner"||record.Recipient=="owner").TakeLast(50).ToArray();
    internal Message? FindMessage(string id)=>messages.GetValueOrDefault(id);
    internal object History(int? before)
    {
        int end=before??order.Count;
        if(end<0||end>order.Count)throw new ArgumentException("Bounded archive page required");
        int start=Math.Max(0,end-50);
        var rows=order.Skip(start).Take(end-start).Select(id=>Projection(messages[id])).ToArray();
        return new{messages=rows,next=start>0?(int?)start:null};
    }
    internal static object Projection(Message message)=>new{id=message.Id,author=message.Author,utc=new DateTime(message.UtcTicks,DateTimeKind.Utc),text=message.Text,
        attachment=message.File is null?null:new{name=message.File.Name,bytes=message.File.Bytes.Length}};
    public void Dispose()=>stream.Dispose();
}
