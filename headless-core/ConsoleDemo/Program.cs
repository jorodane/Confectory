using System.Diagnostics;
using System.Text.Json;
using Confectory.Headless.Core;
using Confectory.Headless.ExamplePack;

static JsonElement Value<T>(T value) => JsonSerializer.SerializeToElement(value);
static void Check(bool condition, string test)
{
    if (!condition) throw new Exception("FAIL " + test);
    Console.WriteLine("PASS " + test);
}
static string Body(string expression) => $$"""
    using Confectory.Headless.Contracts;
    public static class FunctionBody
    {
        public static long Invoke(IReadOnlyData data, long argument) => {{expression}};
    }
    """;
static Artifact Compile(Project project, string id)
{
    var clock = Stopwatch.StartNew();
    var result = project.Compile(id, project.Revision);
    if (!result.Success) throw new Exception("Compile failed: " + result.Diagnostics);
    Console.WriteLine($"COMPILE {id} revision={result.Artifact!.SourceRevision} ms={clock.Elapsed.TotalMilliseconds:F1} id={result.Artifact.Id}");
    return result.Artifact;
}
static void Smoke(string directory)
{
    if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
        throw new InvalidOperationException("Smoke requires a new or empty directory");
    const string function = "Toy.Counter::Calculate";
    const string other = "Toy.Counter::Other";
    var pack = new CounterPack();
    Artifact first, second, otherArtifact, third;
    string invalidSource = "not valid C#";
    string wrongAbi = "using Confectory.Headless.Contracts; public static class FunctionBody { public static string Invoke(IReadOnlyData data, long argument) => \"wrong\"; }";
    using (var project = Project.Open(directory))
    {
        project.AddField("Count", FieldType.Int64, Value(0L), project.Revision);
        project.CreateInstance("A", project.Revision);
        project.CreateInstance("B", project.Revision);
        project.SaveValue("A", "Count", Value(7L), project.Revision);
        project.SaveValue("B", "Count", Value(20L), project.Revision);
        project.SaveFunction(function, Body("data.GetInt64(\"Count\") + argument"), project.Revision);
        project.SaveFunction(other, Body("data.GetInt64(\"Count\") - argument"), project.Revision);
        Check(project.Counters == new Metrics(0, 0), "data, schema and source save have zero compiler and dynamic DLL loads");
        Check(project.ExecutePrecompiled(pack, "A", 1) == 8 &&
            project.ExecutePrecompiled(pack, "B", 1) == 21, "same precompiled pack consumes two independent instance snapshots");

        first = Compile(project, function);
        otherArtifact = Compile(project, other);
        Check(project.Counters == new Metrics(2, 0), "explicit compiler processes, no execution/load during compilation");
        Check(project.Execute(function, first.Id, "A", 1).Value == 8, "first artifact runs");
        Check(project.Execute(function, first.Id, "B", 1).Value == 21, "first artifact consumes B");
        Check(project.Execute(other, otherArtifact.Id, "A", 1).Value == 6, "other function runs");

        var before = project.Counters;
        var timer = Stopwatch.StartNew();
        project.SaveValue("A", "Count", Value(9L), project.Revision);
        Console.WriteLine($"SAVE value ms={timer.Elapsed.TotalMilliseconds:F2}");
        timer.Restart();
        project.AddField("Enabled", FieldType.Boolean, Value(true), project.Revision);
        Console.WriteLine($"SAVE field ms={timer.Elapsed.TotalMilliseconds:F2}");
        project.AddField("Note", FieldType.String, Value("default"), project.Revision);
        project.SaveValue("B", "Note", Value("second"), project.Revision);
        Check(project.ReadData("A").GetInt64("Count") == 9 && project.ReadData("B").GetInt64("Count") == 20 &&
            project.ReadData("A").GetBoolean("Enabled") && project.ReadData("B").GetString("Note") == "second",
            "new fields and one changed value preserve the other instance");
        Check(project.Counters == before, "ordinary save and field addition do not compile/load");

        project.SaveFunction(function, Body("data.GetInt64(\"Count\") * argument"), project.Revision);
        Check(project.Counters == before && project.GetLatestArtifact(function) == first, "source editing does not select or compile new artifact");
        Check(project.Execute(function, first.Id, "A", 3).Value == 12, "old compiled behavior still executes edited data");
        before = project.Counters;
        second = Compile(project, function);
        Check(project.Counters.CompilerInvocations == before.CompilerInvocations + 1 &&
            project.Counters.DynamicAssemblyLoads == before.DynamicAssemblyLoads &&
            first.Id != second.Id && project.GetLatestArtifact(other) == otherArtifact,
            "only selected function recompiled, other artifact and runtime loads unchanged");
        Check(project.Execute(function, first.Id, "A", 3).Value == 12 &&
            project.Execute(function, second.Id, "A", 3).Value == 27 &&
            project.Execute(other, otherArtifact.Id, "A", 3).Value == 6 &&
            project.ExecutePrecompiled(pack, "A", 3) == 12,
            "caller chooses old/new artifact at explicit execution; unrelated behavior unchanged");

        project.SaveFunction(function, invalidSource, project.Revision);
        before = project.Counters;
        var failed = project.Compile(function, project.Revision);
        Check(!failed.Success && failed.Artifact is null && failed.Diagnostics.Contains("error CS") &&
            project.Counters.CompilerInvocations == before.CompilerInvocations + 1 &&
            project.Counters.DynamicAssemblyLoads == before.DynamicAssemblyLoads &&
            project.GetLatestArtifact(function) == second, "invalid source retains previous artifact");
        Console.WriteLine("DIAGNOSTIC " + failed.Diagnostics.Split('\n')[0]);

        project.SaveFunction(function, wrongAbi, project.Revision);
        failed = project.Compile(function, project.Revision);
        Check(!failed.Success && failed.Diagnostics.Contains("error CS") &&
            project.GetLatestArtifact(function) == second, "wrong signature rejected by typed compiler adapter");
        Console.WriteLine("DIAGNOSTIC " + failed.Diagnostics.Split('\n')[0]);
        Check(project.Execute(function, second.Id, "B", 3).Value == 60, "last good artifact executes after failed compile");

        project.SaveFunction(function, Body("data.GetInt64(\"Count\") - argument"), project.Revision);
        third = Compile(project, function);
        Check(project.Execute(function, third.Id, "A", 3).Value == 6 &&
            project.GetLatestArtifact(other) == otherArtifact, "second replacement and unchanged unrelated implementation");

        long revision = project.Revision;
        try { project.SaveValue("A", "Count", Value(99L), revision - 1); throw new Exception("stale save accepted"); }
        catch (InvalidOperationException e) when (e.Message.StartsWith("Stale project revision")) { }
        try { project.SaveValue("A", "Count", Value("wrong"), revision); throw new Exception("wrong type accepted"); }
        catch (ArgumentException) { }
        Check(project.Revision == revision && project.ReadData("A").GetInt64("Count") == 9, "stale and wrong-type edits preserve state");
        try { using var duplicate = Project.Open(directory); throw new Exception("second writer accepted"); }
        catch (IOException) { }
        Check(project.Revision == revision, "second writer refused");
        for (int i = 0; i < 8; i++) Check(project.Execute(function, third.Id, "B", i).Value == 20 - i, "repeat execution " + i);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Console.WriteLine($"UNLOAD pending={project.PendingUnloads}");
        Check(project.PendingUnloads == 0, "all sample collectible contexts released");
        Console.WriteLine("COUNTERS " + JsonSerializer.Serialize(project.Counters));
    }
    using (var project = Project.Open(directory))
    {
        Check(project.Counters == new Metrics(0, 0) && project.ReadData("A").GetInt64("Count") == 9 &&
            project.ReadData("A").GetBoolean("Enabled") && project.ReadData("B").GetString("Note") == "second",
            "restart reads data without compilation or artifact loading");
        Check(project.GetLatestArtifact(function) == third && project.GetLatestArtifact(other) == otherArtifact,
            "restart preserves compiled receipts");
        Check(project.Execute(function, second.Id, "B", 3).Value == 60 &&
            project.Execute(function, third.Id, "B", 3).Value == 17, "explicit previous and current artifacts survive reopen");
        string artifactFile = Path.Combine(directory, "artifacts", third.Id + ".dll");
        var bytes = File.ReadAllBytes(artifactFile);
        File.WriteAllBytes(artifactFile, [1, 2, 3]);
        var counters = project.Counters;
        try { project.Execute(function, third.Id, "A", 1); throw new Exception("damaged DLL accepted"); }
        catch (InvalidDataException) { }
        finally { File.WriteAllBytes(artifactFile, bytes); }
        Check(project.Counters == counters && project.Execute(function, second.Id, "A", 3).Value == 27,
            "artifact integrity failure rejects load; earlier artifact remains usable");
    }
    Console.WriteLine("PASS complete isolated core smoke");
}

try
{
    if (args is ["revision-journal-smoke", var journalDirectory])
    {
        RevisionJournalSmoke.Run(journalDirectory);
        return 0;
    }
    if (args.Length > 0 && args[0] == "composition-smoke")
    {
        string directory = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "confectory-composition-" + Guid.NewGuid().ToString("N"));
        CompositionSmoke.Run(directory);
        Console.WriteLine("PROJECT " + Path.GetFullPath(directory));
        return 0;
    }
    if (args.Length == 0 || args[0] == "smoke")
    {
        string root = args.Length > 1 ? args[1] : Path.Combine(Path.GetTempPath(), "confectory-headless-" + Guid.NewGuid().ToString("N"));
        Smoke(root);
        Console.WriteLine("PROJECT " + Path.GetFullPath(root));
        return 0;
    }
    // Stateless console adapter. Calls use the same public API as the smoke.
    if (args.Length < 2) throw new ArgumentException("Usage: command project-directory [arguments]");
    using var project = Project.Open(args[1]);
    T ReadModel<T>(string path) => JsonSerializer.Deserialize<T>(File.ReadAllText(path),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? throw new InvalidDataException("Missing model");
    switch (args[0])
    {
        case "pack" when args.Length == 3:
            project.RegisterPack(ReadModel<PackDefinition>(args[2]), project.Revision);
            break;
        case "declare-function" when args.Length == 3:
            project.DeclareFunction(args[2], project.Revision);
            break;
        case "declare-provider" when args.Length >= 4:
            project.DeclareImplementation(args[2], args[3], args.Skip(4).ToArray(), project.Revision);
            break;
        case "nominal" when args.Length == 3:
            project.SaveNominal(ReadModel<NominalDeclaration>(args[2]), project.Revision);
            break;
        case "body" when args.Length == 5:
            project.SaveBody(args[2], args[3], File.ReadAllText(args[4]), project.Revision);
            break;
        case "selection" when args.Length == 3:
            project.SelectProject(ReadModel<ProjectSelection>(args[2]), project.Revision);
            break;
        case "compile-link" when args.Length == 4:
            var link = project.CompileLink(args[2], args[3], project.Revision);
            Console.WriteLine(JsonSerializer.Serialize(link));
            if (!link.Success) return 2;
            break;
        case "latest-link" when args.Length == 4:
            Console.WriteLine(JsonSerializer.Serialize(project.GetLatestLink(args[2], args[3])));
            break;
        case "run-entry" when args.Length == 6:
            Console.WriteLine(JsonSerializer.Serialize(project.RunEntry(args[2], args[3], args[4],
                long.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture))));
            break;
        case "catalog" when args.Length == 3:
            Console.WriteLine(JsonSerializer.Serialize(project.GetLinkCatalog(args[2])));
            break;
        case "field" when args.Length == 5:
            project.AddField(args[2], Enum.Parse<FieldType>(args[3], true), JsonDocument.Parse(args[4]).RootElement, project.Revision);
            break;
        case "instance" when args.Length == 3:
            project.CreateInstance(args[2], project.Revision);
            break;
        case "owned-field" when args.Length == 6:
            project.AddOwnedField(args[2], args[3], Enum.Parse<FieldType>(args[4], true), JsonDocument.Parse(args[5]).RootElement, project.Revision);
            break;
        case "value" when args.Length == 5:
            project.SaveValue(args[2], args[3], JsonDocument.Parse(args[4]).RootElement, project.Revision);
            break;
        case "source" when args.Length == 4:
            project.SaveFunction(args[2], File.ReadAllText(args[3]), project.Revision);
            break;
        case "compile" when args.Length == 3:
            var artifact = project.Compile(args[2], project.Revision);
            Console.WriteLine(JsonSerializer.Serialize(artifact));
            if (!artifact.Success) return 2;
            break;
        case "execute" when args.Length == 6:
            Console.WriteLine(JsonSerializer.Serialize(project.Execute(args[2], args[3], args[4], long.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture))));
            break;
        case "latest" when args.Length == 3:
            Console.WriteLine(JsonSerializer.Serialize(project.GetLatestArtifact(args[2])));
            break;
        default:
            throw new ArgumentException("Unknown command or arguments");
    }
    Console.WriteLine("COUNTERS " + JsonSerializer.Serialize(project.Counters));
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}
