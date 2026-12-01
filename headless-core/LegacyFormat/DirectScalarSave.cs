using System.Text.Json;
using System.Diagnostics;
using Confectory.Core;

namespace Confectory.Headless.Legacy;

public sealed record DirectScalarSaveResult(string Owner, string Field, bool Changed, string BeforeHash, string AfterHash, string Revision);

// A failure after the atomic replacement is a distinct outcome. The caller
// must inspect current sources, never retry an uncertain write automatically.
public sealed class DirectSaveOutcomeException(string message, Exception inner) : IOException(message, inner);

// Deliberately separate from the overlay workspace and the old editor. This
// Save has one destination, no implicit registration and no compiler entry.
public static class DirectScalarSave
{
    public static DirectScalarSaveResult Save(string source, string owner, string field, JsonElement value, string expectedRevision) =>
        SaveCore(source, owner, field, value, expectedRevision, extended: false);

    internal static DirectScalarSaveResult SaveCore(string source, string owner, string field, JsonElement value,
        string expectedRevision, bool extended) =>
        SaveCoreVerified(source, owner, field, value, expectedRevision, extended).Receipt;

    internal sealed record VerifiedSave(DirectScalarSaveResult Receipt, LegacyRead Verified, int RegistryLoads, int ObservedSourceReads, int ParsedDocuments, double ObservationMs, double SourceReadMs, double ValidationMs, int EquivalentCheckpoints);

    internal static VerifiedSave SaveCoreVerified(string source, string owner, string field, JsonElement value,
        string expectedRevision, bool extended) =>
        SaveTransactionVerified(source, owner, field, expectedRevision, "object",
            read => extended ? LegacyDirectDataEdit.Prepare(read, owner, field, value) : LegacyScalarEdit.Prepare(read, owner, field, value),
            (read, candidate, path, bytes) =>
            {
                if (extended)
                    LegacyDirectDataEdit.Verify(read, candidate, owner, field, value, path, bytes);
                else
                {
                    LegacyScalarEdit.VerifyEdits(candidate, new(StringComparer.Ordinal) { [path] = bytes });
                    var changed = candidate.Registry!.Get(owner, "object").Data[field];
                    if (changed.Scalar is null || !JsonElement.DeepEquals(changed.Scalar.Value, value))
                        throw new InvalidDataException("Candidate value differs from requested scalar");
                }
            });

    // Internal transaction seam, not a public arbitrary file writer. Each
    // command owns its exact candidate construction and semantic proof.
    internal static DirectScalarSaveResult SaveTransaction(string source, string owner, string field,
        string expectedRevision, string kind, Func<LegacyRead, (string Path, byte[] Bytes)> prepare,
        Action<LegacyRead, LegacyRead, string, byte[]> verify) =>
        SaveTransactionVerified(source, owner, field, expectedRevision, kind, prepare, verify).Receipt;

    private static VerifiedSave SaveTransactionVerified(string source, string owner, string field,
        string expectedRevision, string kind, Func<LegacyRead, (string Path, byte[] Bytes)> prepare,
        Action<LegacyRead, LegacyRead, string, byte[]> verify)
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Direct source Save is currently Linux-only; use the overlay/export path");
        string manifest = Path.GetFullPath(source);
        if (!StringComparer.Ordinal.Equals(PackPaths.Resolve(manifest), manifest))
            throw new IOException("Project manifest may not be linked");
        string root = Path.GetDirectoryName(manifest)!;
        LinuxSourceFiles.RequireDirectories(root);

        // Same cooperative lease as existing FileStream.Commit/CommitPlan.
        // Creating the coordination directory does not change any declaration.
        string metadata = Path.Combine(root, ".confectory");
        if (new DirectoryInfo(metadata).LinkTarget is not null) throw new IOException("Source lease directory may not be linked");
        Directory.CreateDirectory(metadata);
        LinuxSourceFiles.RequireDirectories(metadata);
        string leasePath = Path.Combine(metadata, "source-transaction.lock");
        using var lease = LinuxSourceFiles.AcquireLease(leasePath);

        // Memo is transaction-local, has no authority over any physical
        // source observation, and copies every cached parsed element.
        var memo = kind == "object" ? new ExactDocumentReadMemo() : null;
        int loads = 0, reads = 0, parsed = 0, equivalent = 0;
        double observationMs = 0, sourceReadMs = 0, validationMs = 0;
        LegacyRead Observe(IReadOnlyDictionary<string, byte[]>? edits = null, bool retainAsView = false)
        {
            if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException();
            long start = Stopwatch.GetTimestamp();
            var observed = new LegacyRead(manifest, edits, LinuxSourceFiles.ReadSnapshot, candidateKind: edits is null ? "object" : kind, memo: retainAsView ? null : memo);
            observationMs += Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            loads++;
            return observed;
        }
        void CountObservation(LegacyRead observed)
        {
            reads += observed.SourceReads;
            sourceReadMs += observed.SourceReadMilliseconds;
            parsed += observed.Registry!.Statistics.ParsedDocuments.Count;
        }
        VerifiedSave Result(DirectScalarSaveResult receipt, LegacyRead verified) =>
            new(receipt, verified, loads, reads, parsed, observationMs, sourceReadMs, validationMs, equivalent);
        var read = Observe();
        if (read.Registry is null) throw new InvalidOperationException("ProjectPack required for direct source Save");
        if (read.Snapshot.Revision != expectedRevision)
            throw new InvalidOperationException("Stale source revision; input retained");
        var (path, bytes) = prepare(read);
        VerifyDestination(read, owner, path, kind);
        var original = LinuxSourceFiles.Capture(path);
        if (!original.Bytes.AsSpan().SequenceEqual(read.Original(path)))
            throw new IOException("Source changed while reading direct save input");

        var edits = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [path] = bytes };
        var candidate = Observe(edits);
        if (candidate.Snapshot.SourceDigest != read.Snapshot.SourceDigest) throw new IOException("Source changed while validating direct Save");
        long validating = Stopwatch.GetTimestamp();
        verify(read, candidate, path, bytes);
        validationMs = Stopwatch.GetElapsedTime(validating).TotalMilliseconds;
        CountObservation(read); CountObservation(candidate);
        string beforeHash = JsonData.HashBytes(original.Bytes), afterHash = JsonData.HashBytes(bytes);

        // Independently re-resolve registration paths and observe all current
        // declaration bytes before admitting the single destination.
        LegacyRead CheckCurrent(bool retainAsView = false)
        {
            LinuxSourceFiles.VerifyLease(leasePath, lease);
            if (kind == "object" && !retainAsView)
            {
                int beforeReads = read.SourceReads;
                double beforeMs = read.SourceReadMilliseconds;
                long started = Stopwatch.GetTimestamp();
                if (read.ProveIntermediateEquivalent())
                {
                    observationMs += Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                    reads += read.SourceReads - beforeReads;
                    sourceReadMs += read.SourceReadMilliseconds - beforeMs;
                    equivalent++;
                    VerifyDestination(read, owner, path, kind);
                    if (!LinuxSourceFiles.Same(original, LinuxSourceFiles.Capture(path)))
                        throw new IOException("Source identity or bytes changed before direct Save; input retained");
                    return read;
                }
            }
            var fresh = Observe(retainAsView: retainAsView);
            if (fresh.Snapshot.Revision != expectedRevision) throw new IOException("Source changed before direct Save; input retained");
            VerifyDestination(fresh, owner, path, kind);
            if (!LinuxSourceFiles.Same(original, LinuxSourceFiles.Capture(path)))
                throw new IOException("Source identity or bytes changed before direct Save; input retained");
            CountObservation(fresh);
            return fresh;
        }

        if (beforeHash == afterHash)
        {
            var fresh = CheckCurrent(retainAsView: true);
            return Result(new(owner, field, false, beforeHash, afterHash, expectedRevision), fresh);
        }

        string directory = Path.GetDirectoryName(path)!;
        string temporary = Path.Combine(directory, ".headless-save-" + Guid.NewGuid().ToString("N") + ".tmp");
        bool replaced = false, created = false;
        try
        {
            // Stage bytes privately, then match ordinary source metadata.
            using (var stream = new FileStream(temporary, new FileStreamOptions
            {
                Access = FileAccess.Write, Mode = FileMode.CreateNew, Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
            }))
            {
                created = true;
                stream.Write(bytes);
                File.SetUnixFileMode(temporary, (UnixFileMode)(original.Stat.Mode & 0x1ff));
                stream.Flush(true);
            }
            var staged = LinuxSourceFiles.Capture(temporary);
            if (staged.Stat.Mode != original.Stat.Mode || staged.Stat.Uid != original.Stat.Uid ||
                staged.Stat.Gid != original.Stat.Gid || !staged.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Cannot preserve ordinary source ownership/mode and exact candidate bytes");

            LinuxSourceFiles.FlushDirectory(directory);
            CheckCurrent();
            if (!LinuxSourceFiles.Same(staged, LinuxSourceFiles.Capture(temporary)))
                throw new IOException("Staged source changed before direct Save");
            LinuxSourceFiles.Replace(temporary, path);
            replaced = true;
            LinuxSourceFiles.FlushDirectory(directory);

            var actual = LinuxSourceFiles.Capture(path);
            if (!LinuxSourceFiles.SameIdentity(staged.Stat, actual.Stat) || actual.Stat.Mode != staged.Stat.Mode ||
                actual.Stat.Uid != staged.Stat.Uid || actual.Stat.Gid != staged.Stat.Gid ||
                !actual.Bytes.AsSpan().SequenceEqual(bytes))
                throw new IOException("Replaced source no longer matches the admitted candidate");
            // The published view must not retain the transaction memo.
            var reopened = Observe(retainAsView: true);
            VerifyDestination(reopened, owner, path, kind);
            if (!SameProjection(candidate.Snapshot, reopened.Snapshot))
                throw new IOException("Registration or source changed before Save acknowledgement");
            CountObservation(reopened);
            return Result(new(owner, field, true, beforeHash, afterHash, reopened.Snapshot.Revision), reopened);
        }
        catch (Exception error) when (replaced)
        {
            throw new DirectSaveOutcomeException("Source was replaced but the final state could not be verified; inspect before retrying", error);
        }
        finally
        {
            // Only our private temporary pathname, never the destination.
            if (created && !replaced && File.Exists(temporary)) File.Delete(temporary);
        }
    }

    internal static void VerifyDestination(LegacyRead read, string owner, string path, string kind)
    {
        var registry = read.Registry ?? throw new InvalidOperationException("ProjectPack required");
        if (PackPaths.Namespace(owner) != registry.Project.Namespace) throw new InvalidOperationException("Registered pack is read-only");
        string local = owner[(owner.IndexOf("::", StringComparison.Ordinal) + 2)..];
        var locator = registry.Project.Elements[local];
        string root = Path.GetDirectoryName(read.Source)!;
        string lexical = Path.GetFullPath(Path.Combine(root, locator.Path));
        string relative = Path.GetRelativePath(root, lexical);
        if (locator.Kind != kind || Path.IsPathRooted(locator.Path) || Path.IsPathRooted(relative) ||
            relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            relative.StartsWith(".confectory" + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !lexical.EndsWith(".celem", StringComparison.Ordinal) ||
            !StringComparer.Ordinal.Equals(lexical, path) ||
            !StringComparer.Ordinal.Equals(PackPaths.Resolve(lexical), lexical) ||
            !StringComparer.Ordinal.Equals(read.ElementPath(owner), path))
            throw new IOException("Direct Save requires one unlinked project-owned .celem locator");
    }

    internal static bool SameProjection(LegacySnapshot expected, LegacySnapshot actual) =>
        expected.Kind == actual.Kind && expected.Namespace == actual.Namespace &&
        expected.Packs.Select(row => (row.Path, row.SourceHash)).SequenceEqual(actual.Packs.Select(row => (row.Path, row.SourceHash))) &&
        expected.Elements.Select(row => (row.Declaration.Id, row.Path, row.SourceHash))
            .SequenceEqual(actual.Elements.Select(row => (row.Declaration.Id, row.Path, row.SourceHash)));
}
