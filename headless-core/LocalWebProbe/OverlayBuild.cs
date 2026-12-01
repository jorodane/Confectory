using System.Text.Json;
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
