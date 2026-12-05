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
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] RevisionWorkerDependency[]? Dependencies=null);
public sealed record RevisionCommit(Guid Id, string Author, long Revision, RevisionChange[] Changes,
    [property:System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] RevisionWorkerOrigin? WorkerOrigin=null);
public sealed record RevisionHistoryChange(RevisionTarget Target, RevisionValue? Before, RevisionValue After);
public sealed record RevisionHistoryEntry(long Revision, string Author, RevisionHistoryChange[] Changes,RevisionWorkerOrigin? WorkerOrigin=null);
public sealed class RevisionFrameLimitException() : InvalidOperationException("Commit exceeds journal frame limit");

/// <summary>Single-writer confirmed-delta journal. The host owns path admission and the writer lease.</summary>
public sealed class RevisionJournal
{
    const int FrameHeader = 8;
    const int MaxFrame = 1024 * 1024;
    readonly FileStream stream;
    readonly byte[] header;
    readonly Action verifyFile;
    readonly Func<RevisionTarget, JsonElement, bool> validate;
    readonly Func<RevisionCommit, IReadOnlyDictionary<RevisionTarget, RevisionValue>, bool>? validateCommit;
    readonly Func<RevisionTarget, JsonElement, bool>? createTarget;
    readonly Action<RevisionCommit>? onApplied;
    readonly Func<RevisionCommit,RevisionTarget,bool>? allowGroupedTouch;
    readonly Dictionary<string, List<RevisionTarget>> targetsByObject = new(StringComparer.Ordinal);
    readonly Dictionary<RevisionTarget, RevisionValue> state;
    readonly Dictionary<Guid, RevisionCommit> commits = [];
    readonly Dictionary<string,RevisionCommit> workerCommits=new(StringComparer.Ordinal),latestWorker=new(StringComparer.Ordinal);
    const int RecentHistoryCapacity = 256;
    readonly Queue<RevisionHistoryEntry>? history;
    long end, revision;
    bool uncertain;

    public RevisionJournal(FileStream stream, bool create, string schemaIdentity,
        IReadOnlyDictionary<RevisionTarget, RevisionValue> initial,
        Func<RevisionTarget, JsonElement, bool> validate, Action verifyFile, bool recoverIncompleteTail = true,
        Func<RevisionCommit, IReadOnlyDictionary<RevisionTarget, RevisionValue>, bool>? validateCommit = null,
        Func<RevisionTarget, JsonElement, bool>? createTarget = null, Action<RevisionCommit>? onApplied = null, bool retainHistory = false,
        Func<RevisionCommit,RevisionTarget,bool>? allowGroupedTouch = null)
    {
        this.stream = stream;
        this.validate = validate;
        this.validateCommit = validateCommit;
        this.createTarget = createTarget;
        this.onApplied = onApplied;
        this.allowGroupedTouch = allowGroupedTouch;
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
        while (stream.Position < length)
        {
            long start = stream.Position;
            if (length - start < FrameHeader) { if (!recoverIncompleteTail) throw new InvalidDataException("Incomplete journal; resume required"); RecoverTail(start); break; }
            byte[] frameHeader = Read(FrameHeader);
            int size = BinaryPrimitives.ReadInt32LittleEndian(frameHeader);
            if (size is <= 0 or > MaxFrame || BinaryPrimitives.ReadInt32LittleEndian(frameHeader.AsSpan(4)) != ~size)
                throw new InvalidDataException("Invalid journal frame header");
            if (length - stream.Position < size + 32L) { if (!recoverIncompleteTail) throw new InvalidDataException("Incomplete journal; resume required"); RecoverTail(start); break; }
            byte[] payload = Read(size);
            if (!Read(32).AsSpan().SequenceEqual(SHA256.HashData(payload)))
                throw new InvalidDataException("Journal checksum mismatch");
            var commit = JsonSerializer.Deserialize<RevisionCommit>(payload) ??
                throw new InvalidDataException("Missing journal commit");
            if (!Valid(commit)) throw new InvalidDataException("Invalid journal revision or change");
            Apply(commit);
        }
        end = stream.Position;
        verifyFile();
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
        if(end>32L*1024*1024||destination.Length!=0)throw new IOException("Explicit snapshot byte limit or destination conflict");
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
            destination.Write(physicalHeader);
            foreach(var accepted in commits.Values.OrderBy(commit=>commit.Revision))
            {
                byte[] frameHeader=ReadSource(FrameHeader);
                int size=BinaryPrimitives.ReadInt32LittleEndian(frameHeader);
                RequireSource(size is >0 and <=MaxFrame&&BinaryPrimitives.ReadInt32LittleEndian(frameHeader.AsSpan(4))==~size,"Invalid snapshot frame");
                byte[] payload=ReadSource(size),hash=ReadSource(32);
                RequireSource(hash.AsSpan().SequenceEqual(SHA256.HashData(payload))&&
                    payload.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(accepted)),"Physical journal differs from the confirmed live revision");
                destination.Write(frameHeader);destination.Write(payload);destination.Write(hash);
            }
            RequireSource(stream.Position==end&&stream.Length==end,"Journal changed during explicit snapshot");
            VerifySource();destination.Flush(true);
        }
        finally{stream.Position=end;}
    }

    public long Revision => revision;
    public bool IsUncertain => uncertain;
    public RevisionValue Get(RevisionTarget target) => state[target];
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
    bool Valid(RevisionCommit commit)
    {
        if (commit.Id == Guid.Empty || string.IsNullOrEmpty(commit.Author) || commits.ContainsKey(commit.Id) ||
            revision == long.MaxValue || commit.Revision != revision + 1 || commit.Changes is not { Length: > 0 }) return false;
        if(commit.WorkerOrigin is { } origin&&
            (commit.Author!="owner"||commit.Changes.Length>8||!Identity(origin.Task)||!Identity(origin.Helper)||
                !Guid.TryParseExact(origin.Worker,"N",out _)||!Guid.TryParseExact(origin.Review,"N",out _)||workerCommits.ContainsKey(origin.Worker)))return false;
        if(commit.WorkerOrigin is { } authored)
        {
            if(authored.Projection is { } artifact&&(commit.Changes.Length!=1||commit.Changes[0]?.Target?.FieldId.StartsWith("body:",StringComparison.Ordinal)!=true||
                artifact.ValueKind!=JsonValueKind.Object||artifact.GetRawText().Length>240000||authored.Dependencies is not null))return false;
            if(authored.Dependencies is { } dependencies&&(commit.Changes.Length!=1||dependencies.Length is <1 or >32||dependencies.Any(d=>d?.Target is null||d.Target.ObjectId!=commit.Changes[0]?.Target?.ObjectId||d.Target==commit.Changes[0]?.Target||!state.TryGetValue(d.Target,out var current)||current.Version!=d.Version)||
                dependencies.Select(d=>d.Target).Distinct().Count()!=dependencies.Length))return false;
        }
        var targets = new HashSet<RevisionTarget>();
        foreach (var change in commit.Changes)
        {
            if (change?.Target is null || !targets.Add(change.Target)) return false;
            if (!state.TryGetValue(change.Target, out var prior))
            {
                if (change.BaseVersion != 0 || createTarget?.Invoke(change.Target, change.Value) != true) return false;
            }
            else if (prior.Version == long.MaxValue || prior.Version != change.BaseVersion ||
                !validate(change.Target, change.Value) || JsonElement.DeepEquals(prior.Value, change.Value)&&
                !(commit.Changes.Length>1&&validateCommit is not null&&allowGroupedTouch?.Invoke(commit,change.Target)==true)) return false;
        }
        return validateCommit?.Invoke(commit, state) ?? true;
    }

    void Apply(RevisionCommit commit)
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
        }
        commits.Add(commit.Id, commit);
        if(commit.WorkerOrigin is { } origin){workerCommits.Add(origin.Worker,commit);foreach(var change in commit.Changes)latestWorker[change.Target.ObjectId]=commit;}
        revision = commit.Revision;
        try { onApplied?.Invoke(commit); }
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
        (left.Dependencies??[]).SequenceEqual(right.Dependencies??[]);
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
        if (payload.Length > MaxFrame) throw new RevisionFrameLimitException();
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
