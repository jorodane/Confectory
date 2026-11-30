using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Confectory.Core;
using State = Confectory.Core.DurableLocalEditState;

bool compound = args is ["--compound"] || Environment.GetEnvironmentVariable("CONFECTORY_PROBE_COMPOUND") == "1";
string relative = compound ? "compound-snapshot.celem" : "object.celem";
byte[] original = Encoding.UTF8.GetBytes(compound
    ? """{"graph":{"cells":["before","other","after"],"children":["other/inner","other/tail"],"edges":["before>other","other>after"]},"undo":[]}"""
    : "{\"value\":1,\"label\":\"한글\"}\n");
byte[] candidate = Encoding.UTF8.GetBytes(compound
    ? """{"graph":{"cells":["before","after"],"children":[],"edges":["before>after"]},"undo":[{"group":"other","children":["other/inner","other/tail"],"edges":["before>other","other>after"]}]}"""
    : "{\"value\":2,\"label\":\"한글\"}\n");
var retained = new Dictionary<string, string>
{
    ["inner.node.json"] = "{\"source\":\"return;\"}\r\n",
    ["tail.node.json"] = "{\"source\":\"return;\"}\n"
};
string Hash(string s) => JsonData.HashBytes(Encoding.UTF8.GetBytes(s));
string Recovery(string root) => Path.Combine(root, ".confectory", "probe");
DurableLocalDataExchange Exchange(string root) => new(root, relative, Recovery(root), Hash("project"), Hash("owner"));
string Source(string root) => Path.Combine(root, relative);
string Stage(string root, DirectDataSaveIntent i) => Path.Combine(Recovery(root), "operations", i.OperationId, "exchange.stage");
void Check(bool ok, string message) { if (!ok) throw new Exception(message); }
void Expect(State actual, State expected) => Check(actual == expected, $"Expected {expected}, got {actual}");
void Bytes(string path, byte[] expected) => Check(File.ReadAllBytes(path).SequenceEqual(expected), "Incorrect bytes: " + path);
void Replace(string path, byte[] bytes) { File.WriteAllBytes(path + ".new", bytes); File.Move(path + ".new", path, true); }
DirectDataSaveIntent Setup(string root)
{
    foreach (var dir in new[] { Recovery(root), Path.Combine(Recovery(root), "journal"), Path.Combine(Recovery(root), "operations") })
    {
        Directory.CreateDirectory(dir);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(dir, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }
    File.WriteAllBytes(Source(root), original);
    if (compound) foreach (var (path, text) in retained) File.WriteAllText(Path.Combine(root, path), text);
    File.WriteAllText(Path.Combine(root, "peer.celem"), "independent draft");
    var captured = Exchange(root).Capture();
    return new(Guid.NewGuid().ToString("N"), Hash("project"), Hash("owner"), captured.SourceIdentity,
        captured.BeforeHash, JsonData.HashBytes(candidate), compound ? JsonData.Digest(retained) : Hash("checkpoint"), Hash("request"));
}
Process Worker(string root, DirectDataSaveIntent i, string action, string cut = "")
{
    var p = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet") p.ArgumentList.Add(typeof(Program).Assembly.Location);
    if (compound) p.Environment["CONFECTORY_PROBE_COMPOUND"] = "1";
    foreach (var arg in new[] { root, JsonSerializer.Serialize(i), action, cut }) p.ArgumentList.Add(arg);
    return Process.Start(p)!;
}
string Line(Process p) => p.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult() ?? throw new Exception(p.StandardError.ReadToEnd());
State Child(string root, DirectDataSaveIntent i, string action)
{
    using var p = Worker(root, i, action);
    string line = Line(p);
    Check(p.WaitForExit(20000) && p.ExitCode == 0, "Worker failed: " + p.StandardError.ReadToEnd());
    return Enum.Parse<State>(line);
}
void KillAt(string root, DirectDataSaveIntent i, string cut, string action = "commit")
{
    using var p = Worker(root, i, action, cut);
    try { Check(Line(p) == "CUT " + cut, "Missing requested cut"); }
    finally { if (!p.HasExited) p.Kill(true); }
    Check(p.WaitForExit(20000) && p.ExitCode != 0, "Not killed");
}
if (!OperatingSystem.IsLinux()) { Console.WriteLine("SKIP: Linux-only primitive"); return; }
if (args.Length == 4)
{
    var i = JsonSerializer.Deserialize<DirectDataSaveIntent>(args[1])!;
    var x = Exchange(args[0]);
    void Cut(string stage)
    {
        if (stage != args[3]) return;
        Console.WriteLine("CUT " + stage);
        Console.Out.Flush();
        Thread.Sleep(Timeout.Infinite);
    }
    if (compound && args[2] is "publish" or "seal" or "seal-cut" or "commit")
    {
        bool dependenciesMatch = i.CheckpointFingerprint == JsonData.Digest(retained) &&
            retained.All(pair => File.ReadAllBytes(Path.Combine(args[0], pair.Key)).AsSpan()
                .SequenceEqual(Encoding.UTF8.GetBytes(pair.Value)));
        if (!dependenciesMatch)
        {
            Console.WriteLine(args[2] == "publish" ? "blocked" : State.RecoveryRequired.ToString());
            return;
        }
    }
    if (args[2] == "publish")
    {
        var visible = x.ReadPublishedForProbe(i);
        Console.WriteLine(visible is null ? "blocked" : Convert.ToBase64String(visible));
        return;
    }
    Console.WriteLine(args[2] switch {
        "inspect" => x.Inspect(i), "seal" => x.SealWitnessed(i),
        "seal-cut" => x.SealWitnessedForProbe(i, Cut),
        "release" => x.ReleasePinForProbe(i, stage => {
            if (stage != args[3]) return;
            Console.WriteLine("CUT " + stage); Console.Out.Flush(); Thread.Sleep(Timeout.Infinite);
        }),
        "gated-commit" => x.CommitForProbe(i, candidate, stage => {
            if (stage != args[3]) return;
            Console.WriteLine("CUT " + stage); Console.Out.Flush();
            var clock = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(args[0], "continue"))) {
                if (clock.Elapsed > TimeSpan.FromSeconds(20)) throw new TimeoutException("External writer gate");
                Thread.Sleep(5);
            }
        }),
        "commit" => x.CommitForProbe(i, candidate, stage => {
            if (stage != args[3]) return;
            Console.WriteLine("CUT " + stage); Console.Out.Flush(); Thread.Sleep(Timeout.Infinite);
        }), _ => throw new Exception("Unknown worker")
    });
    return;
}
string tmp = Path.Combine(Path.GetTempPath(), "local-exchange-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(tmp);
try
{
    if (compound)
    {
        string Encode(byte[] bytes) => Convert.ToBase64String(bytes);
        string Publish(string root, DirectDataSaveIntent intent)
        {
            using var worker = Worker(root, intent, "publish");
            string result = Line(worker);
            Check(worker.WaitForExit(20000) && worker.ExitCode == 0, "Publication worker failed");
            return result;
        }
        var cuts = new (string Cut, State State, bool New)[]
        {
            ("before-intent", State.NoIntent, false),
            ("before-intent-rename", State.NoIntent, false),
            ("after-intent-rename", State.PendingUncertain, false),
            ("after-intent", State.PendingUncertain, false),
            ("after-original-witness", State.PendingUncertain, false),
            ("after-candidate-write", State.PendingUncertain, false),
            ("after-stage", State.PendingUncertain, false),
            ("before-prepared-rename", State.PendingUncertain, false),
            ("after-prepared-rename", State.PreparedNotExchanged, false),
            ("after-prepared", State.PreparedNotExchanged, false),
            ("before-exchange", State.PreparedNotExchanged, false),
            ("after-exchange", State.WitnessedExchange, true),
            ("after-directory-sync", State.WitnessedExchange, true),
            ("before-completion-rename", State.WitnessedExchange, true),
            ("after-completion-rename", State.CompletedHistorical, true),
            ("after-receipt", State.CompletedHistorical, true)
        };
        foreach (var cut in cuts)
        {
            string root = Path.Combine(tmp, cut.Cut);
            var intent = Setup(root);
            KillAt(root, intent, cut.Cut);
            Expect(Child(root, intent, "inspect"), cut.State);
            Bytes(Source(root), cut.New ? candidate : original);
            var expected = cut.State switch
            {
                State.NoIntent or State.PreparedNotExchanged => Encode(original),
                State.CompletedHistorical => Encode(candidate),
                _ => "blocked"
            };
            Check(Publish(root, intent) == expected, "Incorrect initial publication at " + cut.Cut);
            if (cut.State == State.WitnessedExchange)
            {
                Expect(Child(root, intent, "seal"), State.CompletedHistorical);
                Check(Publish(root, intent) == Encode(candidate), "Incorrect recovered publication");
            }
            if (cut.State == State.PendingUncertain)
                Expect(Child(root, intent, "commit"), State.PendingUncertain);
            foreach (var (path, text) in retained)
                Bytes(Path.Combine(root, path), Encoding.UTF8.GetBytes(text));
            Console.WriteLine("PASS compound crash " + cut.Cut + " " + cut.State);
        }
        foreach (string cut in new[] { "after-directory-sync", "before-completion-rename", "after-completion-rename", "after-receipt" })
        {
            string root = Path.Combine(tmp, "recovery-" + cut);
            var intent = Setup(root);
            KillAt(root, intent, "after-exchange");
            KillAt(root, intent, cut, "seal-cut");
            Expect(Child(root, intent, "seal"), State.CompletedHistorical);
            Expect(Child(root, intent, "seal"), State.CompletedHistorical);
            Check(Publish(root, intent) == Encode(candidate), "Recovery did not converge");
            Bytes(Stage(root, intent), original);
            Console.WriteLine("PASS compound interrupted recovery " + cut);
        }
        foreach (string kind in new[] { "same-byte-bundle", "changed-bundle", "permission", "prepared", "retained-child" })
        {
            string root = Path.Combine(tmp, "external-" + kind);
            var intent = Setup(root);
            Expect(Child(root, intent, "commit"), State.CompletedHistorical);
            string source = Source(root);
            switch (kind)
            {
                case "same-byte-bundle": Replace(source, candidate); break;
                case "changed-bundle": Replace(source, Encoding.UTF8.GetBytes("external")); break;
                case "permission": File.SetUnixFileMode(source, UnixFileMode.UserRead); break;
                case "prepared": File.WriteAllText(Path.Combine(Path.GetDirectoryName(Stage(root, intent))!, "prepared.json"), "{"); break;
                case "retained-child": File.AppendAllText(Path.Combine(root, "inner.node.json"), "external"); break;
            }
            var evidence = Directory.GetFiles(root, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
            Check(Publish(root, intent) == "blocked", "Untrusted current state published: " + kind);
            // Replaying the old request is observational and may return its
            // historical receipt; it must never overwrite the live source.
            _ = Child(root, intent, "commit");
            Check(Directory.GetFiles(root, "*", SearchOption.AllDirectories).Length == evidence.Count, "Evidence changed");
            foreach (var (path, bytes) in evidence) Bytes(path, bytes);
            Console.WriteLine("PASS compound external evidence " + kind);
        }
        {
            string root = Path.Combine(tmp, "compound-external-final-check");
            var intent = Setup(root);
            byte[] displaced = Encoding.UTF8.GetBytes("outside the cooperative lease");
            using var worker = Worker(root, intent, "gated-commit", "before-exchange");
            try
            {
                Check(Line(worker) == "CUT before-exchange", "Missing final comparison cut");
                Replace(Source(root), displaced);
                File.WriteAllText(Path.Combine(root, "continue"), "");
                Check(Line(worker) == State.RecoveryRequired.ToString(), "Race incorrectly certified");
                Check(worker.WaitForExit(20000) && worker.ExitCode == 0, "Race worker failed");
            }
            finally { if (!worker.HasExited) { worker.Kill(true); worker.WaitForExit(20000); } }
            Check(Publish(root, intent) == "blocked", "Displacement was published");
            Expect(Child(root, intent, "seal"), State.RecoveryRequired);
            Bytes(Stage(root, intent), displaced);
            Bytes(Source(root), candidate);
            Console.WriteLine("PASS compound authority boundary: outside writer displaced but retained; publication blocked");
        }
        return;
    }
    foreach (var (cut, expected, exchanged) in new[] {
        ("before-intent", State.NoIntent, false), ("after-intent", State.PendingUncertain, false),
        ("after-stage", State.PendingUncertain, false), ("after-prepared", State.PreparedNotExchanged, false),
        ("before-exchange", State.PreparedNotExchanged, false), ("after-exchange", State.WitnessedExchange, true),
        ("after-directory-sync", State.WitnessedExchange, true), ("after-receipt", State.CompletedHistorical, true)
    })
    {
        string root = Path.Combine(tmp, cut); var i = Setup(root);
        KillAt(root, i, cut);
        Expect(Child(root, i, "inspect"), expected);
        Bytes(Source(root), exchanged ? candidate : original);
        if (exchanged) Bytes(Stage(root, i), original);
        else if (expected != State.NoIntent) Expect(Child(root, i, "commit"), expected);
        if (expected == State.WitnessedExchange) Expect(Child(root, i, "seal"), State.CompletedHistorical);
        else Expect(Child(root, i, "seal"), expected);
        if (exchanged) Expect(Child(root, i, "commit"), State.CompletedHistorical);
        Check(File.ReadAllText(Path.Combine(root, "peer.celem")) == "independent draft", "Peer lost");
        Console.WriteLine("PASS crash " + cut);
    }
    {
        string root = Path.Combine(tmp, "conflict"); var i = Setup(root);
        Replace(Source(root), original);
        Expect(Child(root, i, "commit"), State.SourceConflict);
        Expect(Child(root, i, "inspect"), State.NoIntent);
        Bytes(Source(root), original);
    }
    foreach (string stage in new[] { "after-prepared", "before-exchange" })
    {
        string root = Path.Combine(tmp, "external-" + stage); var i = Setup(root);
        byte[] external = Encoding.UTF8.GetBytes("external edit");
        Expect(Exchange(root).CommitForProbe(i, candidate, s => { if (s == stage) Replace(Source(root), external); }), State.RecoveryRequired);
        if (stage == "before-exchange") { Bytes(Source(root), candidate); Bytes(Stage(root, i), external); }
        else Bytes(Source(root), external);
        Expect(Child(root, i, "seal"), State.RecoveryRequired);
        Console.WriteLine("PASS external " + stage);
    }
    foreach (byte[] replacement in new[] { original, candidate })
    {
        string root = Path.Combine(tmp, Guid.NewGuid().ToString("N")); var i = Setup(root);
        KillAt(root, i, "after-exchange");
        Replace(Source(root), replacement);
        Expect(Child(root, i, "inspect"), State.RecoveryRequired);
        Expect(Child(root, i, "seal"), State.RecoveryRequired);
        Bytes(Source(root), replacement); Bytes(Stage(root, i), original);
        Console.WriteLine("PASS same-byte/ABA replacement");
    }
    {
        string root = Path.Combine(tmp, "concurrent"); var i = Setup(root);
        using var p = Worker(root, i, "commit", "after-prepared");
        Check(Line(p) == "CUT after-prepared", "Missing concurrent gate");
        using var q = Worker(root, i, "commit");
        Thread.Sleep(200);
        Check(!q.HasExited, "Lease not held");
        p.Kill(true); p.WaitForExit();
        Check(Line(q) == State.PreparedNotExchanged.ToString(), "Duplicate replay");
        Check(q.WaitForExit(20000) && q.ExitCode == 0, "Duplicate worker failed");
        Bytes(Source(root), original);
        Console.WriteLine("PASS concurrent duplicate without replay");
    }
    {
        string root = Path.Combine(tmp, "history"); var i = Setup(root);
        Expect(Child(root, i, "commit"), State.CompletedHistorical);
        Expect(Child(root, i, "inspect"), State.CompletedHistorical);
        Replace(Source(root), original);
        Expect(Child(root, i, "commit"), State.CompletedHistorical);
        Bytes(Source(root), original);
        Expect(Child(root, i with { RequestFingerprint = Hash("different request") }, "inspect"), State.ConflictingIdentity);
        Console.WriteLine("PASS historical identity");
    }
    {
        string root = Path.Combine(tmp, "permission"); var i = Setup(root);
        if (OperatingSystem.IsLinux()) File.SetUnixFileMode(Source(root), UnixFileMode.UserRead);
        Expect(Child(root, i, "commit"), State.RecoveryRequired);
        Expect(Child(root, i, "inspect"), State.NoIntent);
        Bytes(Source(root), original);
        Console.WriteLine("PASS permission changed");
    }
    foreach (string corrupt in new[] { "prepared.json", "candidate.witness", "original.witness" })
    {
        string root = Path.Combine(tmp, "corrupt-" + corrupt); var i = Setup(root);
        KillAt(root, i, "after-exchange");
        string path = Path.Combine(Recovery(root), "operations", i.OperationId, corrupt);
        File.Delete(path);
        if (corrupt == "prepared.json") File.WriteAllText(path, "{invalid");
        Expect(Child(root, i, "inspect"), State.RecoveryRequired);
        Expect(Child(root, i, "seal"), State.RecoveryRequired);
        Bytes(Source(root), candidate); Bytes(Stage(root, i), original);
        Console.WriteLine("PASS corrupt " + corrupt);
    }
    foreach (string cut in new[] { "after-archive", "after-unpin" })
    {
        string root = Path.Combine(tmp, "release-" + cut); var i = Setup(root);
        Expect(Child(root, i, "commit"), State.CompletedHistorical);
        KillAt(root, i, cut, "release");
        Expect(Child(root, i, "inspect"), State.CompletedHistorical);
        Expect(Child(root, i, "release"), State.CandidatePinReleased);
        string op = Path.GetDirectoryName(Stage(root, i))!;
        Bytes(Path.Combine(op, "candidate.archive"), candidate);
        Bytes(Stage(root, i), original);
        Bytes(Source(root), candidate);
        Check(!File.Exists(Path.Combine(op, "candidate.witness")), "Pin remained");
        var captured = Exchange(root).Capture();
        var next = i with { OperationId = Guid.NewGuid().ToString("N"), SourceIdentity = captured.SourceIdentity,
            BeforeHash = captured.BeforeHash, CandidateHash = JsonData.HashBytes(original), RequestFingerprint = Hash("next") };
        Expect(Exchange(root).Commit(next, original), State.CompletedHistorical);
        Expect(Child(root, i, "inspect"), State.CompletedHistorical);
        Bytes(Source(root), original); Bytes(Path.Combine(op, "candidate.archive"), candidate);
        Console.WriteLine("PASS release crash " + cut + " and subsequent operation");
    }
    {
        string root = Path.Combine(tmp, "release-pending"); var i = Setup(root);
        KillAt(root, i, "after-exchange");
        Expect(Child(root, i, "release"), State.WitnessedExchange);
        Check(File.Exists(Path.Combine(Path.GetDirectoryName(Stage(root, i))!, "candidate.witness")), "Pending pin removed");
        Console.WriteLine("PASS pending pin retention");
    }
    {
        string root = Path.Combine(tmp, "release-external"); var i = Setup(root);
        Expect(Child(root, i, "commit"), State.CompletedHistorical);
        File.WriteAllText(Source(root), "external in-place edit");
        Expect(Child(root, i, "release"), State.RecoveryRequired);
        Check(File.ReadAllText(Source(root)) == "external in-place edit", "External edit lost");
        Check(File.Exists(Path.Combine(Path.GetDirectoryName(Stage(root, i))!, "candidate.witness")), "Changed pin removed");
        Console.WriteLine("PASS changed candidate retention");
    }
    {
        string root = Path.Combine(tmp, "external-process-race"); var i = Setup(root);
        using var p = Worker(root, i, "gated-commit", "before-exchange");
        Check(Line(p) == "CUT before-exchange", "No final comparison gate");
        byte[] external = Encoding.UTF8.GetBytes("separate process external writer");
        Replace(Source(root), external);
        File.WriteAllText(Path.Combine(root, "continue"), "");
        Check(Line(p) == State.RecoveryRequired.ToString(), "External conflict incorrectly completed");
        Check(p.WaitForExit(20000) && p.ExitCode == 0, "Gated worker failed");
        Bytes(Stage(root, i), external); Bytes(Source(root), candidate);
        Expect(Child(root, i, "inspect"), State.RecoveryRequired);
        Expect(Child(root, i, "seal"), State.RecoveryRequired);
        Expect(Child(root, i, "release"), State.RecoveryRequired);
        Bytes(Stage(root, i), external); Bytes(Source(root), candidate);
        Console.WriteLine("PASS external process final comparison race: displaced bytes retained without completion");
    }
    Console.WriteLine("ALL durable exchange cases passed");
}
finally { Directory.Delete(tmp, true); }
