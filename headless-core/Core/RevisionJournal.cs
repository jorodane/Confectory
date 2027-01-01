using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Confectory.Headless.Core;

public sealed record RevisionTarget(string ObjectId, string FieldId);
public sealed record RevisionValue(long Version, JsonElement Value);
public sealed record RevisionChange(RevisionTarget Target, long BaseVersion, JsonElement Value);
public sealed record RevisionWorkerDependency(RevisionTarget Target,long Version);
public sealed record RevisionWorkerOrigin(string Task,string Worker,string Helper,string Review,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] JsonElement? Projection=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] RevisionWorkerDependency[]? Dependencies=null,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] RevisionTarget[]? HumanSupport=null);
public sealed record RevisionCommit(Guid Id, string Author, long Revision, RevisionChange[] Changes,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] RevisionWorkerOrigin? WorkerOrigin=null);
public sealed record RevisionHistoryChange(RevisionTarget Target, RevisionValue? Before, RevisionValue After);
public sealed record RevisionHistoryEntry(long Revision, string Author, RevisionHistoryChange[] Changes,RevisionWorkerOrigin? WorkerOrigin=null);
// A caller supplying a checkpoint is the trusted local writer/authority.
// The authentication key must remain outside client/project-source access.
public sealed record RevisionCheckpointInput(byte[] Envelope, byte[] Key, string ValidationIdentity,long ExpectedRevision);
public sealed record RevisionReplayInfo(string Status,long PrefixRevision,long ValidatedFrames,long FastFrames,double Milliseconds);
public sealed class RevisionCheckpointRestoreException(Exception inner):IOException("Checkpoint replay refused; replay original journal in a fresh context",inner);
public sealed class RevisionFrameLimitException() : InvalidOperationException("Commit exceeds journal frame limit");

/// <summary>Single-writer confirmed-delta journal. The host owns path admission and the writer lease.</summary>
public sealed class RevisionJournal
{
    const int FrameHeader = 8;
    readonly int maxFrame;
    public const int MaxCheckpointBytes=64*1024*1024;
    const int MaxObservedPrefix=32*1024*1024;
    static readonly byte[] CheckpointMagic=Encoding.ASCII.GetBytes("CFCT-CHECKPOINT-1\n");
    sealed record CheckpointPayload(string Header,string ValidationIdentity,long PrefixLength,string PrefixHash,long Revision,string StateDigest,RevisionCommit[] Commits);
    readonly FileStream stream;
    readonly byte[] header;
    readonly Action verifyFile;
    readonly Func<RevisionTarget, JsonElement, bool> validate;
    readonly Func<RevisionCommit, IReadOnlyDictionary<RevisionTarget, RevisionValue>, bool>? validateCommit;
    readonly Func<RevisionTarget, JsonElement, bool>? createTarget;
    readonly Func<RevisionCommit,RevisionChange?>? declarationDefault;
    readonly Action<RevisionCommit>? onApplied;
    readonly Func<RevisionCommit,IReadOnlyDictionary<RevisionTarget,RevisionValue>,bool>? projectedContract;
    // Larger native declarations must also satisfy exactWorkerBundle and validateCommit.
    public const int MaxDeclarationRows=144;
    readonly Func<RevisionCommit,bool>? expandedDeclaration;
    readonly Func<RevisionCommit,IReadOnlyDictionary<RevisionTarget,RevisionValue>,bool>? exactWorkerBundle;
    readonly Func<RevisionCommit,RevisionTarget,bool>? allowGroupedTouch;
    readonly Func<RevisionCommit,RevisionWorkerDependency,bool>? validateUnmaterializedWorkerDependency;
    readonly Dictionary<string, List<RevisionTarget>> targetsByObject = new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget, RevisionValue> state;
    // Derived from confirmed frames, including checkpoint replay. Unlike the
    // recent history queue this index also covers long-lived declarations.
    readonly Dictionary<RevisionTarget,long> lastWrite=[];
    readonly Dictionary<Guid, RevisionCommit> commits = [];
    readonly Dictionary<string,RevisionCommit> workerCommits=new(StringComparer.Ordinal),latestWorker=new(StringComparer.Ordinal);
    const int RecentHistoryCapacity = 256;
    readonly Queue<RevisionHistoryEntry>? history;
    long end, revision;
    bool uncertain;
    public RevisionReplayInfo Replay {get;private set;}=new("absent",0,0,0,0);

    public RevisionJournal(FileStream stream, bool create, string schemaIdentity,
        IReadOnlyDictionary<RevisionTarget, RevisionValue> initial,
        Func<RevisionTarget, JsonElement, bool> validate, Action verifyFile, bool recoverIncompleteTail = true,
        Func<RevisionCommit, IReadOnlyDictionary<RevisionTarget, RevisionValue>, bool>? validateCommit = null,
        Func<RevisionTarget, JsonElement, bool>? createTarget = null, Action<RevisionCommit>? onApplied = null, bool retainHistory = false,
        Func<RevisionCommit,RevisionTarget,bool>? allowGroupedTouch = null,
        RevisionCheckpointInput? checkpoint=null,Func<RevisionCommit,IReadOnlyDictionary<RevisionTarget,RevisionValue>,bool>? fastCheckpointReceipt=null,
        Action<RevisionCommit>? fastCheckpointApplied=null,string checkpointStatus="absent",
        Func<RevisionCommit,RevisionWorkerDependency,bool>? validateUnmaterializedWorkerDependency=null,
        Func<RevisionCommit,IReadOnlyDictionary<RevisionTarget,RevisionValue>,bool>? exactWorkerBundle=null,
        Func<RevisionCommit,RevisionChange?>? declarationDefault=null,
        Func<RevisionCommit,IReadOnlyDictionary<RevisionTarget,RevisionValue>,bool>? projectedContract=null,
        Func<RevisionCommit,bool>? expandedDeclaration=null,bool managedResourceFrames=false)
    {
        // Only the managed asset journal accepts a 4 MiB base64url payload.
        // Project edits, references and checkpoint frames retain their cap.
        if(managedResourceFrames&&!schemaIdentity.StartsWith("managed-resource-copy-v1/",StringComparison.Ordinal))
            throw new ArgumentException(nameof(managedResourceFrames));
        maxFrame=(managedResourceFrames?6:1)*1024*1024;
        this.projectedContract=projectedContract;
        this.expandedDeclaration=expandedDeclaration;
        this.stream = stream;
        this.validate = validate;
        this.validateCommit = validateCommit;
        this.createTarget = createTarget;
        this.onApplied = onApplied;
        this.declarationDefault=declarationDefault;
        this.allowGroupedTouch = allowGroupedTouch;
        this.exactWorkerBundle=exactWorkerBundle;
        this.validateUnmaterializedWorkerDependency=validateUnmaterializedWorkerDependency;
        history = retainHistory ? new() : null;
        this.verifyFile = verifyFile;
        state = initial.ToDictionary(pair => pair.Key, pair => new RevisionValue(pair.Value.Version, pair.Value.Value.Clone()));
        foreach (var target in state.Keys) Index(target);
        header = Encoding.ASCII.GetBytes("CFCT-DELTA-1\n").Concat(
            SHA256.HashData(Encoding.UTF8.GetBytes(schemaIdentity))).ToArray();
        verifyFile();
        if (create)
        {
            if (stream.Length != 0) throw new IOException("Expected a new journal");
            stream.Write(header);
            stream.Flush(true);
        }
        stream.Position = 0;
        byte[] actual = new byte[header.Length];
        stream.ReadExactly(actual);
        if (!actual.AsSpan().SequenceEqual(header)) throw new InvalidDataException("Journal schema or format mismatch");

        long length = stream.Length;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        long validated=0,fast=0,prefixRevision=0;
        CheckpointPayload? accepted=null;
        if(!create&&checkpoint is not null)
        {
            accepted=ReadCheckpoint(checkpoint,length);
            checkpointStatus=accepted is null?"invalid":"restored";
        }
        try
        {
            if(accepted is not null)
            {
                // Rebuild all existing semantic indexes in the original
                // order. Structural and Worker validation is never skipped:
                // several validators prepare state consumed by onApplied.
                foreach(var commit in accepted.Commits)
                {
                    bool shortcut=commit.WorkerOrigin is null&&commit.Changes is [var change]&&state.ContainsKey(change.Target)&&
                        fastCheckpointReceipt?.Invoke(commit,state)==true;
                    if(!Valid(commit,shortcut))throw new InvalidDataException("Checkpoint commit differs from current replay");
                    if(shortcut)fast++;else validated++;
                    Apply(commit,shortcut?fastCheckpointApplied:null);
                }
                if(revision!=accepted.Revision||StateDigest()!=accepted.StateDigest)
                    throw new InvalidDataException("Checkpoint restored state differs");
                prefixRevision=revision;stream.Position=accepted.PrefixLength;
            }
            else stream.Position=header.Length;
            while (stream.Position < length)
            {
                long start = stream.Position;
                if (length - start < FrameHeader) { if (!recoverIncompleteTail) throw new InvalidDataException("Incomplete journal; resume required"); RecoverTail(start); break; }
                byte[] frameHeader = Read(FrameHeader);
                int size = BinaryPrimitives.ReadInt32LittleEndian(frameHeader);
                if (size<=0||size>maxFrame || BinaryPrimitives.ReadInt32LittleEndian(frameHeader.AsSpan(4)) != ~size)
                    throw new InvalidDataException("Invalid journal frame header");
                if (length - stream.Position < size + 32L) { if (!recoverIncompleteTail) throw new InvalidDataException("Incomplete journal; resume required"); RecoverTail(start); break; }
                byte[] payload = Read(size);
                if (!Read(32).AsSpan().SequenceEqual(SHA256.HashData(payload)))
                    throw new InvalidDataException("Journal checksum mismatch");
                var commit = JsonSerializer.Deserialize<RevisionCommit>(payload) ??
                    throw new InvalidDataException("Missing journal commit");
                if (!Valid(commit)) throw new InvalidDataException("Invalid journal revision or change");
                validated++;Apply(commit);
            }
            end = stream.Position;
            verifyFile();
        }
        catch(Exception error) when(accepted is not null&&error is IOException or InvalidDataException or InvalidOperationException or ArgumentException or JsonException or OverflowException or KeyNotFoundException or NullReferenceException or IndexOutOfRangeException or FormatException or InvalidCastException)
        {
            // Never retry with partially applied dynamic indexes. The host
            // disposes this context and reconstructs the original baseline.
            throw new RevisionCheckpointRestoreException(error);
        }
        Replay=new(checkpointStatus,prefixRevision,validated,fast,watch.Elapsed.TotalMilliseconds);
    }

    static string Hex(byte[] bytes)=>Convert.ToHexString(bytes).ToLowerInvariant();
    static bool Digest(string? value)=>value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');

    CheckpointPayload? ReadCheckpoint(RevisionCheckpointInput candidate,long length)
    {
        byte[] bytes=candidate.Envelope;
        if(candidate.Key.Length!=32||bytes.Length<=CheckpointMagic.Length+32||bytes.Length>MaxCheckpointBytes||
            !bytes.AsSpan(0,CheckpointMagic.Length).SequenceEqual(CheckpointMagic)||
            !CryptographicOperations.FixedTimeEquals(bytes.AsSpan(bytes.Length-32),HMACSHA256.HashData(candidate.Key,bytes.AsSpan(0,bytes.Length-32))))
            return null;
        CheckpointPayload? decoded;
        try
        {
            decoded=JsonSerializer.Deserialize<CheckpointPayload>(bytes.AsSpan(CheckpointMagic.Length,bytes.Length-CheckpointMagic.Length-32));
            if(decoded is null||decoded.Header!=Hex(SHA256.HashData(header))||
                decoded.ValidationIdentity!=candidate.ValidationIdentity||decoded.PrefixLength<header.Length||
                decoded.PrefixLength>length||decoded.PrefixLength>MaxObservedPrefix||!Digest(decoded.PrefixHash)||!Digest(decoded.StateDigest)||
                decoded.Revision<=0||decoded.Revision!=candidate.ExpectedRevision||decoded.Commits is null||decoded.Revision!=decoded.Commits.LongLength||
                decoded.Commits.Where((commit,i)=>commit is null||commit.Revision!=i+1L||commit.Changes is not {Length:>0}||commit.Changes.Any(change=>change is null||change.Target is null)).Any())
                return null;
        }
        catch(Exception error) when(error is JsonException or InvalidOperationException or ArgumentException or OverflowException){return null;}
        // Authenticate exact physical prefix bytes, not mtime, a filename
        // or only the reconstructed values. Journal remains authoritative.
        verifyFile();
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        stream.Position=0;
        byte[] buffer=new byte[65536];long remaining=decoded.PrefixLength;
        while(remaining>0)
        {
            int count=(int)Math.Min(buffer.Length,remaining);
            stream.ReadExactly(buffer.AsSpan(0,count));hash.AppendData(buffer.AsSpan(0,count));remaining-=count;
        }
        verifyFile();
        if(stream.Length!=length||Hex(hash.GetHashAndReset())!=decoded.PrefixHash)return null;
        return decoded;
    }

    string StateDigest()=>Hex(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
    {
        revision,
        values=state.OrderBy(p=>p.Key.ObjectId,StringComparer.Ordinal).ThenBy(p=>p.Key.FieldId,StringComparer.Ordinal).Select(p=>new{target=p.Key,value=p.Value}),
        index=targetsByObject.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new{owner=p.Key,targets=p.Value}),
        ids=commits.Values.OrderBy(c=>c.Revision).Select(c=>new{c.Id,c.Revision}),
        workers=workerCommits.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new{worker=p.Key,id=p.Value.Id}),
        latest=latestWorker.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>new{owner=p.Key,id=p.Value.Id}),
        history=history?.ToArray()
    })));

    public byte[] CaptureCheckpoint(byte[] key,string validationIdentity)
    {
        if(key.Length!=32||string.IsNullOrWhiteSpace(validationIdentity)||revision<=0)
            throw new InvalidOperationException("Exact local checkpoint authority and confirmed revision required");
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        ObserveConfirmed(bytes=>hash.AppendData(bytes));
        var payload=new CheckpointPayload(Hex(SHA256.HashData(header)),validationIdentity,end,Hex(hash.GetHashAndReset()),
            revision,StateDigest(),commits.Values.OrderBy(c=>c.Revision).ToArray());
        byte[] json=JsonSerializer.SerializeToUtf8Bytes(payload);
        if(json.Length>MaxCheckpointBytes-CheckpointMagic.Length-32)throw new IOException("Checkpoint byte budget exceeded");
        var envelope=new byte[CheckpointMagic.Length+json.Length+32];
        CheckpointMagic.CopyTo(envelope,0);json.CopyTo(envelope,CheckpointMagic.Length);
        HMACSHA256.HashData(key,envelope.AsSpan(0,envelope.Length-32)).CopyTo(envelope,envelope.Length-32);
        return envelope;
    }

    byte[] Read(int length)
    {
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    void RecoverTail(long start)
    {
        verifyFile();
        stream.SetLength(start);
        stream.Position = start;
        stream.Flush(true);
    }

    // Host snapshot only: compare the independently observed file against
    // live accepted bytes. A known external change blocks further commits.
    public void BlockForExternalChange()=>uncertain=true;
    public void CopyConfirmedTo(FileStream destination)
    {
        if(uncertain||stream.Length!=end){uncertain=true;throw new IOException("Journal requires restart before snapshot");}
        if(destination.Length!=0)throw new IOException("Explicit snapshot destination conflict");
        ObserveConfirmed(bytes=>destination.Write(bytes));destination.Flush(true);
    }
    void ObserveConfirmed(Action<byte[]> output)
    {
        if(uncertain||stream.Length!=end){uncertain=true;throw new IOException("Journal requires restart before snapshot");}
        if(end>MaxObservedPrefix)throw new IOException("Explicit snapshot byte limit");
        void VerifySource()
        {
            try{verifyFile();}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException){uncertain=true;throw;}
        }
        byte[] ReadSource(int length)
        {
            try{return Read(length);}
            catch(IOException){uncertain=true;throw;}
        }
        void RequireSource(bool condition,string message)
        {if(!condition){uncertain=true;throw new InvalidDataException(message);}}
        VerifySource();
        try
        {
            stream.Position=0;
            byte[] physicalHeader=ReadSource(header.Length);
            RequireSource(physicalHeader.AsSpan().SequenceEqual(header),"Physical journal header differs");
            output(physicalHeader);
            foreach(var accepted in commits.Values.OrderBy(commit=>commit.Revision))
            {
                byte[] frameHeader=ReadSource(FrameHeader);
                int size=BinaryPrimitives.ReadInt32LittleEndian(frameHeader);
                RequireSource(size>0&&size<=maxFrame&&BinaryPrimitives.ReadInt32LittleEndian(frameHeader.AsSpan(4))==~size,"Invalid snapshot frame");
                byte[] payload=ReadSource(size),hash=ReadSource(32);
                RequireSource(hash.AsSpan().SequenceEqual(SHA256.HashData(payload))&&
                    payload.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(accepted)),"Physical journal differs from the confirmed live revision");
                output(frameHeader);output(payload);output(hash);
            }
            RequireSource(stream.Position==end&&stream.Length==end,"Journal changed during explicit snapshot");
            VerifySource();
        }
        finally{stream.Position=end;}
    }

    public long Revision => revision;
    public bool IsUncertain => uncertain;
    public RevisionValue Get(RevisionTarget target) => state[target];
    public long LastWriteRevision(RevisionTarget target)=>lastWrite.GetValueOrDefault(target);
    public bool Contains(RevisionTarget target) => state.ContainsKey(target);
    public RevisionTarget[] Targets(string objectId) => targetsByObject.TryGetValue(objectId, out var targets) ? targets.ToArray() : [];
    public RevisionTarget[] Targets() => state.Keys.ToArray();

    void Index(RevisionTarget target)
    {
        if (!targetsByObject.TryGetValue(target.ObjectId, out var targets))
            targetsByObject.Add(target.ObjectId, targets = []);
        targets.Add(target);
    }
    public RevisionCommit? Find(Guid id) => commits.TryGetValue(id, out var commit)
        ? commit with { Changes = (RevisionChange[])commit.Changes.Clone() } : null;

    public RevisionCommit? FindWorker(string worker)=>workerCommits.TryGetValue(worker,out var commit)?Find(commit.Id):null;
    public (long Revision,RevisionWorkerOrigin Origin)? LatestWorker(string objectId)=>latestWorker.TryGetValue(objectId,out var commit)?(commit.Revision,commit.WorkerOrigin!):null;

    // Bounded confirmed history derived from the same validated baseline
    // and frames as current state. No new disk format or source observation.
    public long? OldestHistoryRevision => history is { Count: > 0 } ? history.Peek().Revision : null;
    public RevisionHistoryEntry[] RecentHistory(long? before, int limit) =>
        history?.Reverse().Where(entry => before is null || entry.Revision < before.Value).Take(Math.Clamp(limit, 1, 20))
            .Select(entry => entry with { Changes = (RevisionHistoryChange[])entry.Changes.Clone() }).ToArray() ?? [];

    // Internal consumers of an exact inverse need the complete retained
    // interval, not the public paged history projection. If its first
    // revision was evicted, there is no proof of intervening changes.
    public RevisionHistoryEntry[]? RetainedHistorySince(long from)
    {
        if(history is not {Count:>0}||from<history.Peek().Revision||from>revision)return null;
        return history.Where(entry=>entry.Revision>=from)
            .Select(entry=>entry with {Changes=(RevisionHistoryChange[])entry.Changes.Clone()}).ToArray();
    }

    static bool Identity(string? id)=>id is {Length:>0 and <=64}&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    bool Valid(RevisionCommit commit,bool skipGroupValidation=false)
    {
        if (commit.Id == Guid.Empty || string.IsNullOrEmpty(commit.Author) || commits.ContainsKey(commit.Id) ||
            revision == long.MaxValue || commit.Revision != revision + 1 || commit.Changes is not { Length: > 0 }) return false;
        if(commit.WorkerOrigin is { } origin&&
            (commit.Author!="owner"||commit.Changes.Length>MaxDeclarationRows||!Identity(origin.Task)||!Identity(origin.Helper)||
                !Guid.TryParseExact(origin.Worker,"N",out _)||!Guid.TryParseExact(origin.Review,"N",out _)||workerCommits.ContainsKey(origin.Worker)))return false;
        // Existing dependencies always use their actual committed version.
        // An absent version-zero dependency is invalid unless the host has
        // registered an exact semantic proof (also used during replay).
        if(commit.WorkerOrigin is { } authored)
        {
            // Supporting declaration edits belong to the human reviewer.
            // Their exact dependency and native shape require a host validator.
            if(authored.HumanSupport is { } support&&(validateCommit is null||support.Length==0||
                authored.Projection is not null||authored.Dependencies is not null||
                !commit.Changes.Skip(1).Select(c=>c?.Target).SequenceEqual(support)))return false;
            if(authored.Projection is { } artifact&&(commit.Changes.Length!=1||commit.Changes[0]?.Target?.FieldId.StartsWith("body:",StringComparison.Ordinal)!=true||
                artifact.ValueKind!=JsonValueKind.Object||artifact.GetRawText().Length>240000||authored.Dependencies is not null))return false;
            if(authored.Dependencies is { } dependencies&&(commit.Changes.Length!=1||dependencies.Length is <1 or >32||dependencies.Any(d=>d?.Target is null||d.Target.ObjectId!=commit.Changes[0]?.Target?.ObjectId||d.Target==commit.Changes[0]?.Target||(state.TryGetValue(d.Target,out var current)?current.Version!=d.Version:
                    d.Version!=0||validateUnmaterializedWorkerDependency?.Invoke(commit,d)!=true))||
                dependencies.Select(d=>d.Target).Distinct().Count()!=dependencies.Length))return false;
        }
        bool? projected=null;
        var targets = new HashSet<RevisionTarget>();
        foreach (var change in commit.Changes)
        {
            if (change?.Target is null || !targets.Add(change.Target)) return false;
            if (!state.TryGetValue(change.Target, out var prior))
            {
                if (change.BaseVersion != 0 || createTarget?.Invoke(change.Target, change.Value) != true) return false;
            }
            else if (prior.Version == long.MaxValue || prior.Version != change.BaseVersion ||
                (!validate(change.Target, change.Value) &&
                 (skipGroupValidation||validateCommit==null||commit.WorkerOrigin==null||
                  !(projected??=projectedContract?.Invoke(commit,state)==true))) || JsonElement.DeepEquals(prior.Value, change.Value)&&
                !(commit.Changes.Length>1&&validateCommit is not null&&allowGroupedTouch?.Invoke(commit,change.Target)==true)) return false;
        }
        if(commit.WorkerOrigin!=null&&commit.Changes.Length>64&&expandedDeclaration?.Invoke(commit)!=true)return false;
        // Ordinary worker submissions remain capped at eight. A larger
        // signed-off native recipe needs exact reconstruction on every replay.
        if(commit.WorkerOrigin!=null&&commit.Changes.Length>8&&
           (skipGroupValidation||validateCommit is null||exactWorkerBundle?.Invoke(commit,state)!=true))return false;
        return skipGroupValidation||(validateCommit?.Invoke(commit, state) ?? true);
    }

    // An alternate observer is allowed only for a host-proven no-op
    // scalar replay receipt. Core state/version/idempotence/history
    // updates remain identical, and default/ordinary commit observers
    // are never changed.
    void Apply(RevisionCommit commit,Action<RevisionCommit>? checkpointObserver=null)
    {
        // A null Before means no stored prior target; a virtual/default
        // value is not guessed. JsonElements reference already owned values.
        var observed = history is null ? null : new RevisionHistoryEntry(commit.Revision, commit.Author,
            commit.Changes.Select(change => new RevisionHistoryChange(change.Target, state.GetValueOrDefault(change.Target),
                new RevisionValue(checked(change.BaseVersion + 1), change.Value))).ToArray(),commit.WorkerOrigin);
        foreach (var change in commit.Changes)
        {
            if (!state.ContainsKey(change.Target)) Index(change.Target);
            state[change.Target] = new(checked(change.BaseVersion + 1), change.Value);
            lastWrite[change.Target]=commit.Revision;
        }
        commits.Add(commit.Id, commit);
        if(commit.WorkerOrigin is { } origin){workerCommits.Add(origin.Worker,commit);foreach(var change in commit.Changes)if(origin.HumanSupport?.Contains(change.Target)!=true)latestWorker[change.Target.ObjectId]=commit;}
        revision = commit.Revision;
        try {
            (checkpointObserver??onApplied)?.Invoke(commit);
            // A host may provide an optional schema field on a newly validated
            // declaration. Never overwrite history or materialize an unrelated ID.
            if(declarationDefault?.Invoke(commit) is {} field){
                if(field.BaseVersion!=0||!commit.Changes.Any(c=>c.BaseVersion==0&&c.Target.ObjectId==field.Target.ObjectId)||
                   state.ContainsKey(field.Target))throw new InvalidDataException("Invalid declaration default");
                Index(field.Target);
                state.Add(field.Target,new(0,field.Value.Clone()));
                lastWrite[field.Target]=commit.Revision;
            }
        }
        catch { uncertain = true; throw; }
        if (observed is not null)
        {
            if (history!.Count == RecentHistoryCapacity) history.Dequeue();
            history.Enqueue(observed);
        }
    }

    static bool SameOrigin(RevisionWorkerOrigin? left,RevisionWorkerOrigin? right)=>
        left is null?right is null:right is not null&&left.Task==right.Task&&left.Worker==right.Worker&&left.Helper==right.Helper&&left.Review==right.Review&&
        (left.Projection is null?right.Projection is null:right.Projection is { } artifact&&JsonElement.DeepEquals(left.Projection.Value,artifact))&&
        (left.Dependencies??[]).SequenceEqual(right.Dependencies??[])&&(left.HumanSupport??[]).SequenceEqual(right.HumanSupport??[]);
    // The caller serializes access. Authorization and proposal negotiation take place before this boundary.
    public RevisionCommit Commit(Guid id, string author, IReadOnlyList<RevisionChange> changes,RevisionWorkerOrigin? workerOrigin=null)
    {
        if (uncertain) throw new IOException("Journal requires restart");
        if (commits.TryGetValue(id, out var existing))
        {
            if (existing.Author != author || !SameOrigin(existing.WorkerOrigin,workerOrigin) || existing.Changes.Length != changes.Count ||
                !existing.Changes.Zip(changes).All(pair => pair.First.Target == pair.Second.Target &&
                    pair.First.BaseVersion == pair.Second.BaseVersion &&
                    JsonElement.DeepEquals(pair.First.Value, pair.Second.Value)))
                throw new InvalidOperationException("Commit ID already used");
            return Find(id)!;
        }
        var commit = new RevisionCommit(id, author, checked(revision + 1), changes.Select(change =>
            change with { Value = change.Value.Clone() }).ToArray(),workerOrigin);
        if (!Valid(commit)) throw new InvalidOperationException("Stale or invalid change");
        byte[] payload = JsonSerializer.SerializeToUtf8Bytes(commit);
        if (payload.Length > maxFrame) throw new RevisionFrameLimitException();
        byte[] frame = new byte[FrameHeader + payload.Length + 32];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        BinaryPrimitives.WriteInt32LittleEndian(frame.AsSpan(4), ~payload.Length);
        payload.CopyTo(frame, FrameHeader);
        SHA256.HashData(payload).CopyTo(frame, FrameHeader + payload.Length);
        try
        {
            verifyFile();
            if (stream.Length != end) throw new IOException("Journal length changed externally");
            stream.Position = end;
            stream.Write(frame);
            stream.Flush(true);
            stream.Position = end;
            if (!Read(frame.Length).AsSpan().SequenceEqual(frame) || stream.Length != end + frame.Length)
                throw new IOException("Journal append verification failed");
            verifyFile();
            end = stream.Position;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            uncertain = true;
            throw;
        }
        Apply(commit);
        return Find(id)!;
    }
}
