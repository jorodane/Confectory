using System.Security.Cryptography;
using System.Text.Json;
using Confectory.Headless.Core;

// Owner-private, bounded incident observations and explicit dispositions.
// This journal is never a Build input, and does not restore voting grants.
internal sealed class LocalIncidentLedger : IDisposable
{
    internal const string Name="incidents.journal";
    const int MaxRecords=256,MaxFrames=1024,PhysicalLimit=8*1024*1024;
    internal sealed record Job(string Id,long Revision,string Target,string Kind,string[] Diagnostics,long ObservedAt,string Disposition="open");
    internal sealed record Case(string Id,string Author,string Responder,TargetCollaborationProbe.TargetBasis[] Targets,
        TargetCollaborationProbe.TargetBasis[] Basis,string[] Participants,long ObservedAt,string? Continuation=null,string? Winner=null);
    readonly TargetJournalDirectory directory;
    readonly FileStream stream;
    readonly RevisionJournal journal;
    readonly Dictionary<string,Job> jobs=new(StringComparer.Ordinal);
    readonly Dictionary<string,Case> cases=new(StringComparer.Ordinal);
    byte[] digest;
    long confirmedLength;
    static readonly JsonSerializerOptions Web=new(JsonSerializerDefaults.Web);
    static bool Hex(string? value,int length)=>value?.Length==length&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static bool GuidId(string? value)=>Hex(value,32)&&Guid.TryParseExact(value,"N",out var id)&&id!=Guid.Empty;
    static bool Participant(string? value)=>value is {Length:>0 and <=64}&&value.All(c=>char.IsLetterOrDigit(c)||c is '-' or '_');
    static bool Stamp(long stamp)=>stamp is >0 and <=253402300799999; // UTC ms, DateTimeOffset range
    static bool Key(string? value)=>value is {Length:>0 and <=512}&&!value.Any(char.IsControl);
    static bool Targets(TargetCollaborationProbe.TargetBasis[]? targets,TargetCollaborationProbe.TargetBasis[]? basis)=>
        targets is {Length:>0 and <=64}&&basis is not null&&targets.Length+basis.Length<=64&&
        targets.Concat(basis).All(t=>t is not null&&Key(t.Id)&&Key(t.Field)&&t.Version>=0)&&
        targets.Concat(basis).Select(t=>(t.Id,t.Field)).Distinct().Count()==targets.Length+basis.Length;
    static bool JobShape(Job? j)=>j is not null&&Hex(j.Id,48)&&j.Revision>=0&&j.Target is "portable" or "windows" or "linux" or "browser"&&
        j.Kind is "build" or "run" or "export" or "context" or "stage"&&Stamp(j.ObservedAt)&&
        j.Diagnostics is {Length:<=10}&&j.Diagnostics.Distinct(StringComparer.Ordinal).Count()==j.Diagnostics.Length&&
        j.Diagnostics.All(d=>d is {Length:6}&&d.StartsWith("CS",StringComparison.Ordinal)&&d[2..].All(char.IsAsciiDigit))&&
        j.Disposition is "open" or "resolved" or "ignored";
    static bool CaseShape(Case? c)=>c is not null&&GuidId(c.Id)&&Participant(c.Author)&&Participant(c.Responder)&&c.Author!=c.Responder&&
        Targets(c.Targets,c.Basis)&&Stamp(c.ObservedAt)&&c.Participants is {Length:>=2 and <=64}&&c.Participants.All(Participant)&&
        c.Participants.Distinct(StringComparer.Ordinal).Count()==c.Participants.Length&&c.Participants.Contains(c.Author)&&c.Participants.Contains(c.Responder)&&
        (c.Continuation is null?c.Winner is null:GuidId(c.Continuation)&&c.Continuation!=c.Id&&c.Winner is not null&&c.Participants.Contains(c.Winner));
    static T? Exact<T>(JsonElement value) where T:class
    {
        try{var parsed=value.Deserialize<T>(Web);return parsed is not null&&JsonElement.DeepEquals(value,JsonSerializer.SerializeToElement(parsed,Web))?parsed:null;}
        catch(JsonException){return null;}
    }
    bool Shape(RevisionTarget key,JsonElement value)=>key.ObjectId switch
    {
        "job"=>Exact<Job>(value) is { } j&&JobShape(j)&&key.FieldId==j.Id,
        "case"=>Exact<Case>(value) is { } c&&CaseShape(c)&&key.FieldId==c.Id,
        _=>false
    };
    bool Validate(RevisionCommit commit,IReadOnlyDictionary<RevisionTarget,RevisionValue> _)
    {
        if(commit.Author!="owner"||commit.Revision>MaxFrames||commit.Changes is not [var change])return false;
        if(change.Target.ObjectId=="job")
        {
            var next=Exact<Job>(change.Value)!;
            if(!jobs.TryGetValue(next.Id,out var prior))return jobs.Count+cases.Count<MaxRecords&&next.Disposition=="open";
            return prior.Disposition!=next.Disposition&&(prior.Disposition=="open"||next.Disposition=="open")&&JsonElement.DeepEquals(JsonSerializer.SerializeToElement(prior with{Disposition=next.Disposition},Web),change.Value);
        }
        var row=Exact<Case>(change.Value)!;
        if(!cases.TryGetValue(row.Id,out var old))return jobs.Count+cases.Count<MaxRecords&&row.Continuation is null;
        return old.Continuation is null&&row.Participants.Take(old.Participants.Length).SequenceEqual(old.Participants)&&
            (row.Participants.Length>old.Participants.Length||row.Continuation is not null)&&
            JsonElement.DeepEquals(JsonSerializer.SerializeToElement(old with{Participants=row.Participants,Continuation=row.Continuation,Winner=row.Winner},Web),change.Value);
    }
    void Apply(RevisionCommit commit)
    {
        var c=commit.Changes[0];
        if(c.Target.ObjectId=="job"){var j=Exact<Job>(c.Value)!;jobs[j.Id]=j;}
        else{var row=Exact<Case>(c.Value)!;cases[row.Id]=row;}
    }
    internal LocalIncidentLedger(TargetJournalDirectory directory,bool create,string scope)
    {
        this.directory=directory;stream=directory.OpenJournal(create,Name);
        try
        {
            journal=new RevisionJournal(stream,create,"owner-incident-v1/"+scope,new Dictionary<RevisionTarget,RevisionValue>(),
                Shape,()=>directory.VerifyJournal(stream,Name),recoverIncompleteTail:false,validateCommit:Validate,createTarget:Shape,onApplied:Apply);
            digest=PhysicalDigest();confirmedLength=stream.Length;
            if(create)directory.CompleteInitialization();
        }
        catch{stream.Dispose();throw;}
    }
    byte[] PhysicalDigest(long? prefixLength=null,byte[]? prefix=null)
    {
        directory.VerifyJournal(stream,Name);
        long position=stream.Position,length=stream.Length;
        if(length>PhysicalLimit||prefixLength>length)throw new IOException("Incident journal bound or accepted prefix lost");
        try
        {
            stream.Position=0;var bytes=new byte[(int)length];stream.ReadExactly(bytes);
            if(stream.Length!=length)throw new IOException("Incident journal changed");
            directory.VerifyJournal(stream,Name);
            if(prefixLength is { } n&&prefix is not null&&!SHA256.HashData(bytes.AsSpan(0,(int)n)).AsSpan().SequenceEqual(prefix))
                throw new IOException("Incident accepted prefix changed");
            return SHA256.HashData(bytes);
        }
        finally{stream.Position=position;}
    }
    internal void Verify()
    {
        if(journal.IsUncertain||stream.Length!=confirmedLength||!PhysicalDigest().AsSpan().SequenceEqual(digest))
            throw new IOException("Incident archive uncertain");
    }
    void Write<T>(RevisionTarget key,T value)
    {
        Verify();
        if(stream.Length>PhysicalLimit-128*1024||journal.Revision>=MaxFrames)throw new InvalidOperationException("Incident archive limit");
        journal.Commit(Guid.NewGuid(),"owner",[new(key,journal.Contains(key)?journal.Get(key).Version:0,JsonSerializer.SerializeToElement(value,Web))]);
        digest=PhysicalDigest(confirmedLength,digest);confirmedLength=stream.Length;
    }
    internal void RecordJob(Job job)
    {
        Verify();if(jobs.TryGetValue(job.Id,out var existing))
        {
            if(!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(existing with{Disposition="open"},Web),JsonSerializer.SerializeToElement(job,Web)))
                throw new InvalidOperationException("Job incident identity differs");
            return;
        }
        Write(new("job",job.Id),job);
    }
    internal void Disposition(string id,long version,string expected,string next)
    {
        Verify();var key=new RevisionTarget("job",id);
        if(!jobs.TryGetValue(id,out var job)||journal.Get(key).Version!=version||job.Disposition!=expected||
            next is not ("open" or "resolved" or "ignored")||next==expected||
            (expected!="open"&&next!="open"))throw new InvalidOperationException("Exact current incident disposition required");
        Write(key,job with{Disposition=next});
    }
    internal object[] Jobs(){Verify();return jobs.Values.OrderByDescending(j=>j.ObservedAt).Select(j=>(object)new{
        j.Id,j.Revision,j.Target,j.Kind,j.Diagnostics,j.ObservedAt,j.Disposition,version=journal.Get(new("job",j.Id)).Version}).ToArray();}
    internal Case[] Cases(){Verify();return cases.Values.OrderByDescending(c=>c.ObservedAt).ToArray();}
    internal Case? FindCase(string id){Verify();return cases.GetValueOrDefault(id);}
    internal void RecordCase(Case row)
    {
        Verify();if(cases.TryGetValue(row.Id,out var existing)&&JsonElement.DeepEquals(JsonSerializer.SerializeToElement(existing,Web),JsonSerializer.SerializeToElement(row,Web)))return;
        Write(new("case",row.Id),row);
    }
    public void Dispose()=>stream.Dispose();
}
