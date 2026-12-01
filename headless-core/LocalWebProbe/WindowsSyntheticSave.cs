using System.Runtime.Versioning;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;
using Microsoft.Win32.SafeHandles;
using static SaveTiming.Phase;
using static WindowsFixtureFiles;

// Explicit Windows acceptance candidate. Only a fresh server-created synthetic
// fixture is admitted. No arbitrary project or persistent import is supported.
[SupportedOSPlatform("windows")]
internal sealed class WindowsSyntheticSave : IDisposable
{
    const string Evidence = ".confectory-windows-evidence";
    readonly string root, manifest;
    readonly List<SafeFileHandle> directories = [];
    readonly Dictionary<string, Fact> accepted = new(StringComparer.Ordinal);
    int writes;
    bool blocked;
    public LegacyLoadedProject View { get; private set; } = null!;

    public WindowsSyntheticSave(string root, IReadOnlyDictionary<string, string> sources)
    {
        this.root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        manifest = Path.Combine(this.root, "project.cproj");
        try
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(this.root),
                @"^confectory-win-test-[a-f0-9]{32}$"))
                throw new IOException("Use a fresh confectory-win-test-<guid> directory");
            PinNtfsParent(this.root, directories);
            CreateFreshDirectory(this.root);
            directories.Add(Open(this.root, true));
            string evidence = Path.Combine(this.root, Evidence);
            CreateFreshDirectory(evidence);
            directories.Add(Open(evidence, true));
            foreach (var (name, source) in sources)
            {
                if (Path.GetFileName(name) != name || !name.EndsWith(".celem") && name != "project.cproj")
                    throw new IOException("Only flat synthetic declaration filenames are supported");
                string path = Path.Combine(this.root, name);
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    file.Write(System.Text.Encoding.UTF8.GetBytes(source));
                    file.Flush(true);
                }
                accepted.Add(path, CapturePath(path));
            }
            using var locked = Observe(null);
            View = new LegacyLoadedProject(Read(locked.Facts));
        }
        catch { Dispose(); throw; }
    }

    sealed class Observation : IDisposable
    {
        public Dictionary<string, Fact> Facts { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, FileStream> Handles { get; } = new(StringComparer.Ordinal);
        public void Dispose() { foreach (var stream in Handles.Values) stream.Dispose(); }
    }

    Observation Observe(string? destination, SaveTiming? timing = null)
    {
        using var measured = SaveTiming.Measure(timing, InitialObservation);
        var observation = new Observation();
        try
        {
            var expected = accepted.Keys.Append(Path.Combine(root, Evidence)).Order(StringComparer.Ordinal);
            if (!System.IO.Directory.GetFileSystemEntries(root).Order(StringComparer.Ordinal).SequenceEqual(expected))
                throw new IOException("Unexpected Windows fixture inventory");
            foreach (var (path, prior) in accepted)
            {
                var stream = ReadHandle(path, path == destination, timing);
                observation.Handles.Add(path, stream);
                var fact = Capture(stream, timing);
                if (!Same(prior, fact, timing)) throw new IOException("Windows fixture source changed; input retained");
                observation.Facts.Add(path, fact);
            }
            return observation;
        }
        catch { observation.Dispose(); throw; }
    }

    LegacyRead Read(Dictionary<string, Fact> facts, IReadOnlyDictionary<string, byte[]>? edits = null,
        SaveTiming? timing = null, SaveTiming.Phase phase = RegistryBaseline, ExactDocumentReadMemo? memo = null)
    {
        using var measured = SaveTiming.Measure(timing, phase);
        var read = new LegacyRead(manifest, edits, path => facts.TryGetValue(path, out var fact) ? fact.Bytes :
            throw new IOException("Unregistered Windows fixture input"),
            memo: memo, hashTiming: timing is null ? null : timing.AddHash,
            readTiming: timing is null ? null : timing.AddRegistryPhase);
        timing?.AddParsedDocuments(read.Registry!.Statistics.ParsedDocuments.Count);
        return read;
    }

    public LoadedDataSaveResult Save(string owner, string field, JsonElement input, SaveTiming? timing = null)
    {
        if (blocked) throw new IOException("Windows fixture blocked; inspect evidence");
        if (writes >= 32) throw new IOException("Windows fixture evidence limit reached");
        try
        {
            // Transaction-local memo only. Candidate still observes the exact
            // current bytes; the independently reopened final registry is unmemoized.
            var memo = new ExactDocumentReadMemo();
            var read = Read(accepted, timing: timing, memo: memo);
            if (read.Snapshot.Revision != View.Revision) throw new IOException("Stale fixture revision");
            string path;
            byte[] bytes;
            using (SaveTiming.Measure(timing, SemanticPrepare))
            {
                (path, bytes) = LegacyDirectDataEdit.Prepare(read, owner, field, input);
                DirectScalarSave.VerifyDestination(read, owner, path, "object");
            }
            using (Open(path, false, requireWrite: true, timing: timing)) { }
            using var observation = Observe(path, timing);
            var original = observation.Facts[path];
            var candidate = Read(observation.Facts, new Dictionary<string, byte[]> { [path] = bytes }, timing, RegistryCandidate, memo);
            timing?.AddMemoReuse(memo.Reused);
            using (SaveTiming.Measure(timing, SemanticCandidate))
                LegacyDirectDataEdit.Verify(read, candidate, owner, field, input, path, bytes);
            string beforeHash, afterHash;
            using (SaveTiming.Measure(timing, HashAndDigest)) beforeHash = JsonData.HashBytes(original.Bytes);
            using (SaveTiming.Measure(timing, HashAndDigest)) afterHash = JsonData.HashBytes(bytes);
            if (beforeHash == afterHash)
            {
                using (SaveTiming.Measure(timing, PreReplaceObservation))
                    foreach (var (source, prior) in observation.Facts)
                        if (!Same(prior, CapturePath(source, source == path, timing), timing))
                            throw new IOException("Windows fixture changed before no-op acknowledgement");
                return new(new(owner, field, false, beforeHash, afterHash, View.Revision), View, 2,
                    observation.Facts.Count * 2, read.Registry!.Statistics.ParsedDocuments.Count +
                    candidate.Registry!.Statistics.ParsedDocuments.Count, 0, 0, 0, 0);
            }

            string folder = Path.Combine(root, Evidence, Guid.NewGuid().ToString("N"));
            CreateFreshDirectory(folder);
            using var pin = Open(folder, true, timing: timing);
            string stage = Path.Combine(folder, "candidate.tmp"), backup = Path.Combine(folder, "previous.tmp");
            using (SaveTiming.Measure(timing, StageWriteFlush))
            using (var file = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                file.Write(bytes);
                file.Flush(true);
            }
            Fact staged;
            using (SaveTiming.Measure(timing, PreReplaceObservation))
            {
                staged = CapturePath(stage, timing: timing);
                if (!staged.Bytes.AsSpan().SequenceEqual(bytes)) throw new IOException("Windows staged bytes changed");
                foreach (var (source, prior) in observation.Facts)
                    if (!Same(prior, CapturePath(source, source == path, timing), timing))
                        throw new IOException("Windows fixture changed before Save");
                if (!Same(staged, CapturePath(stage, timing: timing), timing)) throw new IOException("Windows stage changed before Save");
            }

            // Windows ReplaceFile preserves destination ACL metadata when merge
            // errors are not ignored. Keep the backup even after success.
            // Any failed call or uncertain postcondition blocks subsequent writes.
            try
            {
                using (SaveTiming.Measure(timing, Replace))
                    File.Replace(stage, path, backup, ignoreMetadataErrors: false);
                Fact previous;
                using (SaveTiming.Measure(timing, ReplacementEvidence))
                    previous = CapturePath(backup, allowDelete: true, timing: timing);
                using var actualHandle = ReadHandle(path, timing: timing);
                Fact actual;
                using (SaveTiming.Measure(timing, ReplacementEvidence))
                {
                    actual = Capture(actualHandle, timing);
                    VerifyReplacement(original, staged, previous, actual, bytes, timing);
                }
                var finalFacts = new Dictionary<string, Fact>(StringComparer.Ordinal);
                using (SaveTiming.Measure(timing, PostReplaceObservation))
                foreach (var (source, prior) in observation.Facts)
                {
                    var current = source == path ? actual : CapturePath(source, timing: timing);
                    if (source != path && !Same(prior, current, timing)) throw new IOException("Unrelated Windows source changed");
                    finalFacts.Add(source, current);
                }
                var final = Read(finalFacts, timing: timing, phase: RegistryFinal);
                using (SaveTiming.Measure(timing, SemanticFinal))
                {
                    DirectScalarSave.VerifyDestination(final, owner, path, "object");
                    if (!DirectScalarSave.SameProjection(candidate.Snapshot, final.Snapshot))
                        throw new IOException("Windows final projection differs from admitted candidate");
                    View = new LegacyLoadedProject(final);
                }
                accepted[path] = actual;
                writes++;
                return new(new(owner, field, true, beforeHash, afterHash, View.Revision), View, 3,
                    observation.Facts.Count * 3 + 3, read.Registry!.Statistics.ParsedDocuments.Count +
                    candidate.Registry!.Statistics.ParsedDocuments.Count + final.Registry!.Statistics.ParsedDocuments.Count, 0, 0, 0, 0);
            }
            catch (Exception error)
            {
                throw new DirectSaveOutcomeException("Uncertain Windows replacement; preserve fixture evidence", error);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        { blocked = true; throw; }
    }

    public void Dispose()
    {
        foreach (var handle in directories.AsEnumerable().Reverse()) handle.Dispose();
        directories.Clear();
    }
}
