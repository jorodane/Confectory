using System.Text.Json;
using System.Text;
using Confectory.Core;
using Confectory.Headless.Legacy;
using Confectory.Headless.Core;

// Explicit host CLI proof. No source path or executable text is accepted.
internal static class OverlayBuild
{
    const string FunctionId = "Probe.Overlay::Evaluate";
    const string Source = """
        using Confectory.Headless.Contracts;
        public static class FunctionBody
        {
            public static long Invoke(IReadOnlyData data, long argument) =>
                checked(data.GetInt64("Value") * 2);
        }
        """;

    static T ReadExact<T>(string store, long revision,
        Func<TargetProjectBaseline, string, RevisionJournal, IReadOnlyDictionary<RevisionTarget, TargetProjectField>, T> read)
    {
        // Hold the same exclusive writer boundary as the server while verifying
        // and replaying. Reject incomplete tails rather than repairing in a build.
        using (var directory = TargetJournalDirectory.Open(store, create: false))
        {
            var (baseline, scope, verify) = TargetProjectBaseline.Open(directory, null);
            var descriptors = baseline.Objects.SelectMany(item => item.Fields.Select(field =>
                (Target: new RevisionTarget(item.Id, field.Name), Field: field)))
                .ToDictionary(pair => pair.Target, pair => pair.Field);
            using var file = directory.OpenJournal(create: false);
            var journal = new RevisionJournal(file, false, scope,
                descriptors.ToDictionary(pair => pair.Key, pair => new RevisionValue(1, pair.Value.Value)),
                (target, data) => descriptors.TryGetValue(target, out var field) && field.Writable &&
                    TargetProjectBaseline.AdmissibleEdit(field.Type, data),
                () => { directory.VerifyJournal(file); verify(); }, recoverIncompleteTail: false);
            if (journal.Revision != revision)
                throw new InvalidOperationException("Exact current confirmed overlay revision required");
            return read(baseline, scope, journal, descriptors);
        }
    }

    public static void Reconstruct(string store, long revision)
    {
        var (identity, inputs, count, graph) = ReadExact(store, revision, (baseline, scope, journal, _) =>
        {
            var captured = baseline.Reconstruction ?? throw new InvalidOperationException("Approved reconstruction baseline required");
            var compound = baseline.Compound;
            if (compound?.Imported is not { } imported || compound.ObjectId != ReconstructionInputs.Implementation ||
                compound.TargetCell != ReconstructionInputs.Cell ||
                !imported.GraphBytes.AsSpan().SequenceEqual(captured.Files["graph.json"]))
                throw new InvalidDataException("Reconstruction graph is not bound to the approved source");
            var value = journal.Get(new(ReconstructionInputs.ObjectId, "Count")).Value.Clone();
            bool present = journal.Get(new(compound.ObjectId, compound.TargetCell)).Value.GetBoolean();
            return (scope, captured, value, compound.View(present));
        });
        // Only this explicit command reconstructs files. The original source
        // is never opened. The target comes from exact embedded bytes admitted
        // at import, never from a project-specified DLL or path.
        var tool = inputs.MaterializeTool();
        string root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "confectory-reconstruction-" + Guid.NewGuid().ToString("N")));
        string manifest = Path.Combine(root, ReconstructionInputs.ProjectFile);
        string Destination(string relative) => Path.GetFullPath(Path.Combine(root, relative));
        var files = inputs.Files.ToDictionary(pair => Destination(pair.Key), pair => pair.Value,
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (var pair in tool) files.Add(Destination(pair.Key), pair.Value);
        using (var workspace = TargetJournalDirectory.Open(root, create: true))
        {
            foreach (var (path, bytes) in files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                using var stream = new FileStream(path, FileMode.CreateNew);
                stream.Write(bytes);
            }
            byte[] ReadCaptured(string path) => files.TryGetValue(path, out var bytes)
                ? bytes : throw new IOException("Unapproved reconstruction input");
            var read = new LegacyRead(manifest, rawReader: ReadCaptured);
            var (objectPath, objectBytes) = LegacyScalarEdit.Prepare(read, ReconstructionInputs.ObjectId, "Count", count);
            var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal) { [objectPath] = objectBytes };
            var candidate = new LegacyRead(manifest, changes, ReadCaptured);
            LegacyScalarEdit.VerifyEdits(candidate, changes);
            File.WriteAllBytes(objectPath, objectBytes);
            files[objectPath] = objectBytes;
            string graphPath = Path.Combine(root, "graph.json");
            byte[] graphBytes = Encoding.UTF8.GetBytes(graph.ToJsonString());
            File.WriteAllBytes(graphPath, graphBytes);
            files[graphPath] = graphBytes;

            void VerifyFiles()
            {
                workspace.VerifyDirectory();
                foreach (var (path, bytes) in files)
                    if (!string.Equals(PackPaths.Resolve(path), path, OperatingSystem.IsWindows() ?
                        StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                        new FileInfo(path).LinkTarget is not null || !File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes))
                        throw new IOException("Reconstructed source changed");
            }
            VerifyFiles();
            var snapshot = new LegacyRead(manifest, rawReader: ReadCaptured);
            if (!JsonElement.DeepEquals(snapshot.Registry!.Get(ReconstructionInputs.ObjectId, "object").Data["Count"].Scalar!.Value, count))
                throw new InvalidDataException("Reconstructed scalar does not match confirmed revision");
            RegistryValidation.Validate(snapshot.Registry, "portable");
            // Actual old pack planner / compiler / linker. The isolated
            // temporary project is the sole source and build destination.
            var report = new Builder(manifest, "portable").Build("");
            VerifyFiles();
            var command = report["run"]!.AsArray().Select(node => node!.GetValue<string>()).ToArray();
            var run = Processes.Run(command);
            if (run.ExitCode != 0) throw new InvalidOperationException("Reconstructed fixture execution failed");
            VerifyFiles();
            var receipt = new { identity, revision, count, stdout = run.Stdout, output = root,
                report = report.DeepClone(), reconstructedSourceRevision = snapshot.Snapshot.Revision };
            string json = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            File.WriteAllText(Path.Combine(root, "reconstruction-receipt.json"), json);
            Console.WriteLine(json);
        }
    }

    public static void LowerBlueprint(string store, long revision, string implementation)
    {
        var (identity, blueprint, graph) = ReadExact(store, revision, (baseline, scope, journal, _) =>
        {
            var compound = baseline.Compound;
            if (compound?.Imported is not { } imported || implementation != compound.ObjectId)
                throw new InvalidOperationException("Selected declared Blueprint required");
            return (scope, imported, compound.View(journal.Get(new(compound.ObjectId, compound.TargetCell)).Value.GetBoolean()));
        });
        var receipt = blueprint.Lower(graph);
        Console.WriteLine(JsonSerializer.Serialize(new { identity, revision, implementation, receipt.BodyHash, receipt.Nodes },
            new JsonSerializerOptions(JsonSerializerDefaults.Web)));
    }

    public static void Run(string store, long revision, string objectId, string fieldId)
    {
        var (identity, value) = ReadExact(store, revision, (_, scope, journal, descriptors) =>
        {
            var target = new RevisionTarget(objectId, fieldId);
            if (!descriptors.TryGetValue(target, out var selected) || selected.Type != "int")
                throw new InvalidOperationException("Existing integer overlay field required");
            return (scope, journal.Get(target).Value.Clone());
        });

        // The snapshot is detached and immutable with respect to subsequent saves.
        // Keep artifacts in a new host-managed output directory, never in the overlay.
        var output = Directory.CreateTempSubdirectory("confectory-overlay-build-");
        using var project = Project.Open(output.FullName);
        project.AddField("Value", FieldType.Int64, value, project.Revision);
        project.CreateInstance("Selected", project.Revision);
        project.SaveFunction(FunctionId, Source, project.Revision);
        var compilation = project.Compile(FunctionId, project.Revision);
        if (!compilation.Success || compilation.Artifact is null)
            throw new InvalidOperationException("Explicit overlay fixture compile failed: " + compilation.Diagnostics);
        var execution = project.Execute(FunctionId, compilation.Artifact.Id, "Selected", 0);
        var receipt = new { identity, revision, objectId, fieldId, value, result = execution.Value,
            artifact = execution.ArtifactId, output = output.FullName, counters = project.Counters };
        string json = JsonSerializer.Serialize(receipt, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        File.WriteAllText(Path.Combine(output.FullName, "overlay-build-receipt.json"), json);
        Console.WriteLine(json);
    }
}
