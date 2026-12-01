using System.Diagnostics;
using System.Text.Json;

// One request-local report with fixed labels and numeric values only.
// Inclusive phases and nested counters are intentionally reported separately.
internal sealed class SaveTiming
{
    internal enum Phase
    {
        HttpTotal, StateCall, GateWait, Storage, ViewPublication,
        RegistryBaseline, RegistryCandidate, RegistryFinal, SemanticPrepare,
        SemanticCandidate, SemanticFinal, HashAndDigest,
        InitialObservation, PreReplaceObservation, PostReplaceObservation,
        StageWriteFlush, Replace, ReplacementEvidence,
        FileOpen, FileIdentity, FileCapture, FileRead, FileAcl, FactCompare
    }

    readonly long[] ticks = new long[Enum.GetValues<Phase>().Length];
    readonly int[] calls = new int[Enum.GetValues<Phase>().Length];
    public int ParsedDocuments { get; private set; }

    internal readonly struct Scope(SaveTiming? owner, Phase phase) : IDisposable
    {
        readonly long started = owner is null ? 0 : Stopwatch.GetTimestamp();
        public void Dispose()
        {
            if (owner is not null) owner.Add(phase, Stopwatch.GetTimestamp() - started);
        }
    }

    public static Scope Measure(SaveTiming? timing, Phase phase) => new(timing, phase);

    internal void Add(Phase phase, long elapsedTicks)
    {
        ticks[(int)phase] += elapsedTicks;
        calls[(int)phase]++;
    }

    public void AddHash(long elapsedTicks) => Add(Phase.HashAndDigest, elapsedTicks);
    public void AddParsedDocuments(int count) => ParsedDocuments += count;

    public string Report(int status)
    {
        var phases = Enum.GetValues<Phase>().Where(phase => calls[(int)phase] != 0)
            .ToDictionary(phase => phase.ToString(), phase => new
            {
                ms = Math.Round(ticks[(int)phase] * 1000.0 / Stopwatch.Frequency, 3),
                calls = calls[(int)phase]
            });
        return JsonSerializer.Serialize(new { status, parsedDocuments = ParsedDocuments, phases });
    }
}
