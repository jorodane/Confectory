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
            int checks = 0;
            var journal = new RevisionJournal(file, true, "group-smoke", initial, Valid, () =>
            {
                if (++checks == 4) throw new IOException("Simulated lost acknowledgment after durable append");
            });
            long before = file.Length;
            try
            {
                journal.Commit(Guid.NewGuid(), "writer", [new(parent, 1, removed), new(child, 2, removed)]);
                throw new Exception("Stale compound transaction accepted");
            }
            catch (InvalidOperationException) { }
            if (file.Length != before || !journal.Get(parent).Value.GetBoolean() || !journal.Get(child).Value.GetBoolean())
                throw new Exception("Rejected transaction was partially applied");
            try
            {
                journal.Commit(id, "writer", changes);
                throw new Exception("Expected simulated acknowledgment loss");
            }
            catch (IOException) when (journal.IsUncertain) { }
            if (!journal.Get(parent).Value.GetBoolean() || !journal.Get(child).Value.GetBoolean())
                throw new Exception("Unacknowledged state was published");
        }
        using (var file = new FileStream(path, FileMode.Open, FileAccess.ReadWrite))
        {
            var journal = new RevisionJournal(file, false, "group-smoke", initial, Valid, () => { });
            long before = file.Length;
            if (journal.Get(parent).Value.GetBoolean() || journal.Get(child).Value.GetBoolean() ||
                journal.Commit(id, "writer", changes).Revision != 1 || file.Length != before)
                throw new Exception("Reopen or replay did not recover the entire group exactly once");
        }
        Console.WriteLine("PASS compound transaction validation, durable group recovery and idempotent retry");
    }
}
