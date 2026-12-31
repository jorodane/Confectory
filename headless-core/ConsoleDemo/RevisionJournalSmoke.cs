using System.Text.Json;
using Confectory.Headless.Core;

internal static class RevisionJournalSmoke
{
    public static void Run(string directory)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "group.journal");
        RevisionTarget parent = new("Composite", "Present"), child = new("Child", "Present");
        var initial = new Dictionary<RevisionTarget, RevisionValue>
        {
            [parent] = new(1, JsonSerializer.SerializeToElement(true)),
            [child] = new(1, JsonSerializer.SerializeToElement(true))
        };
        var removed = JsonSerializer.SerializeToElement(false);
        var changes = new RevisionChange[] { new(parent, 1, removed), new(child, 1, removed) };
        static bool Valid(RevisionTarget _, JsonElement value) => value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        Guid id = Guid.NewGuid();
        using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite))
        {
            int checks = 0, applied = 0;
            var journal = new RevisionJournal(file, true, "group-smoke", initial, Valid, () =>
            {
                if (++checks == 4) throw new IOException("Simulated lost acknowledgment after durable append");
            }, onApplied: _ => applied++);
            long before = file.Length;
            try
            {
                journal.Commit(Guid.NewGuid(), "writer", [new(parent, 1, removed), new(child, 2, removed)]);
                throw new Exception("Stale compound transaction accepted");
            }
            catch (InvalidOperationException) { }
            if (applied != 0 || file.Length != before || !journal.Get(parent).Value.GetBoolean() || !journal.Get(child).Value.GetBoolean())
                throw new Exception("Rejected transaction was partially applied");
            try
            {
                journal.Commit(id, "writer", changes);
                throw new Exception("Expected simulated acknowledgment loss");
            }
            catch (IOException) when (journal.IsUncertain) { }
            if (applied != 0 || !journal.Get(parent).Value.GetBoolean() || !journal.Get(child).Value.GetBoolean())
                throw new Exception("Unacknowledged state was published");
        }
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite))
        {
            int applied = 0;
            var journal = new RevisionJournal(file, false, "group-smoke", initial, Valid, () => { }, onApplied: _ => applied++);
            long before = file.Length;
            if (journal.Get(parent).Value.GetBoolean() || journal.Get(child).Value.GetBoolean() ||
                journal.Commit(id, "writer", changes).Revision != 1 || file.Length != before || applied != 1)
                throw new Exception("Reopen or replay did not recover the entire group exactly once");
        }
        using (var file=new FileStream(Path.Combine(directory,"limit.journal"),FileMode.CreateNew,FileAccess.ReadWrite))
        {
            int applied=0;
            var journal=new RevisionJournal(file,true,"limit-smoke",initial,(_,_)=>true,()=>{},onApplied:_=>applied++);
            long before=file.Length;
            try
            {
                journal.Commit(Guid.NewGuid(),"writer",[new(parent,1,JsonSerializer.SerializeToElement(new string('x',1024*1024)))]);
                throw new Exception("Oversize frame accepted");
            }
            catch(RevisionFrameLimitException){}
            if(applied!=0||file.Length!=before||journal.Revision!=0||journal.IsUncertain)
                throw new Exception("Oversize frame changed state or dependency observer");
            journal.Commit(Guid.NewGuid(),"writer",changes);
            if(applied!=1||journal.Revision!=1)throw new Exception("Valid retry did not update observer");
        }
        // Journal dependencies remain state-backed by default. Only a host
        // proof for an exact absent, version-zero target may substitute; a
        // materialized value always uses its actual version.
        string virtualPath=Path.Combine(directory,"worker-virtual-dependency.journal");
        RevisionTarget icon=new(parent.ObjectId,"Icon"),unknown=new(parent.ObjectId,"Unknown");
        bool Virtual(RevisionCommit commit,RevisionWorkerDependency dependency)=>
            commit.Changes is [var change]&&change.Target==parent&&!change.Value.GetBoolean()&&
            dependency.Target==icon&&dependency.Version==0;
        RevisionWorkerOrigin Worker(RevisionTarget target,long version)=>new("task",Guid.NewGuid().ToString("N"),"helper",Guid.NewGuid().ToString("N"),Dependencies:[new(target,version)]);
        void Refuse(RevisionJournal journal,FileStream file,long revision,RevisionWorkerOrigin origin)
        {
            long before=file.Length;
            try{journal.Commit(Guid.NewGuid(),"owner",[new(parent,journal.Get(parent).Version,removed)],origin);throw new Exception("Invalid Worker dependency accepted");}
            catch(InvalidOperationException){}
            if(file.Length!=before||journal.Revision!=revision||journal.IsUncertain)throw new Exception("Rejected Worker dependency changed journal");
        }
        using(var file=new FileStream(virtualPath,FileMode.CreateNew,FileAccess.ReadWrite))
        {
            var journal=new RevisionJournal(file,true,"virtual-worker-smoke",initial,Valid,()=>{},
                createTarget:(target,value)=>target==icon&&Valid(target,value),validateUnmaterializedWorkerDependency:Virtual);
            Refuse(journal,file,0,Worker(unknown,0));Refuse(journal,file,0,Worker(icon,1));
            journal.Commit(Guid.NewGuid(),"owner",[new(parent,1,removed)],Worker(icon,0));
            if(journal.Contains(icon)||journal.Revision!=1)throw new Exception("Virtual dependency created an extra write");
            journal.Commit(Guid.NewGuid(),"owner",[new(parent,2,JsonSerializer.SerializeToElement(true))]);
            journal.Commit(Guid.NewGuid(),"owner",[new(icon,0,JsonSerializer.SerializeToElement(true))]);
            Refuse(journal,file,3,Worker(icon,0));
            journal.Commit(Guid.NewGuid(),"owner",[new(parent,3,removed)],Worker(icon,1));
        }
        using(var file=new FileStream(virtualPath,FileMode.Open,FileAccess.ReadWrite))
        {
            var journal=new RevisionJournal(file,false,"virtual-worker-smoke",initial,Valid,()=>{},
                createTarget:(target,value)=>target==icon&&Valid(target,value),validateUnmaterializedWorkerDependency:Virtual);
            if(journal.Revision!=4||journal.Get(parent).Value.GetBoolean()||journal.Get(icon).Version!=1)throw new Exception("Exact Worker dependency replay differs");
        }
        using(var file=new FileStream(virtualPath,FileMode.Open,FileAccess.ReadWrite))
        {
            long before=file.Length;
            try{_=new RevisionJournal(file,false,"virtual-worker-smoke",initial,Valid,()=>{});throw new Exception("Unproved virtual dependency replay accepted");}
            catch(InvalidDataException){}
            if(file.Length!=before)throw new Exception("Refused replay changed existing journal");
        }
        Console.WriteLine("PASS compound transaction validation, durable group recovery, idempotent retry, applied index callback and atomic frame limit; exact virtual Worker dependency, default/unknown/stale refusal and materialized-version replay");
    }
}
