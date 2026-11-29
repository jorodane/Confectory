using System.Text.Json;
using Confectory.Headless.Core;

internal static class CompositionSmoke
{
    private const string Function = "Demo.Api::Calculate";
    private const string Other = "Demo.Other::Calculate";
    private const string Provider = "Demo.Provider::CalculateBody";
    private const string OtherProvider = "Demo.Other::Body";
    private const string Alpha = "Demo.Types::Alpha";
    private const string Beta = "Demo.Types::Beta";
    private const string Mode = "Demo.Types::Mode";
    private const string Module = "Demo.Modules::Counter";

    public static void Run(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("Smoke requires a new or empty directory");
        LinkArtifact portable, linux, changed, updated, other;
        using (var project = Project.Open(directory))
        {
            void Pack(string name, params string[] dependencies) =>
                project.RegisterPack(new(name, "1", dependencies.ToDictionary(id => id, _ => "1")), project.Revision);
            Pack("Demo.App", "Demo.Api", "Demo.Provider", "Demo.Other", "Demo.Bad");
            Pack("Demo.Api");
            Pack("Demo.Other");
            Pack("Demo.Types");
            Pack("Demo.Modules", "Demo.Types");
            Pack("Demo.Provider", "Demo.Api", "Demo.Modules", "Demo.Types");
            Pack("Demo.Bad"); // registered, but no dependency on Demo.Api
            project.DeclareFunction(Function, project.Revision);
            project.DeclareFunction(Other, project.Revision);
            project.DeclareFunction("Demo.Other::Empty", project.Revision);
            project.DeclareFunction("Demo.Other::Unbound", project.Revision);
            project.DeclareImplementation("Demo.Other::EmptyBody", "Demo.Other::Empty", [], project.Revision);
            project.DeclareImplementation(Provider, Function, [Module, Alpha, Beta, Mode], project.Revision);
            project.DeclareImplementation(OtherProvider, Other, [], project.Revision);
            project.DeclareImplementation("Demo.Bad::Body", Function, [], project.Revision);
            project.SaveNominal(new(Alpha, "information", [new("Count", "long")], [], []), project.Revision);
            project.SaveNominal(new(Beta, "information", [new("Count", "long")], [], []), project.Revision);
            project.SaveNominal(new(Mode, "kind", [], [new("Add", 1), new("Subtract", -1)], []), project.Revision);
            project.SaveNominal(new(Module, "module", [], [], [new("Adjust", "long", [new("info", Alpha), new("mode", Mode)])]), project.Revision);
            project.SaveBody(Provider, "common", Body(0), project.Revision);
            project.SaveBody(Provider, "linux", Body(100), project.Revision);
            project.SaveBody(OtherProvider, "common", SimpleBody("data.GetInt64(\"Count\") - argument"), project.Revision);
            project.SaveBody("Demo.Bad::Body", "common", SimpleBody("argument"), project.Revision);
            var selection = new ProjectSelection("Demo.App", ["portable", "linux", "windows"], new()
                { [Function] = Provider, [Other] = OtherProvider, ["Demo.Other::Empty"] = "Demo.Other::EmptyBody" }, Function);
            project.SelectProject(selection, project.Revision);
            project.AddField("Count", FieldType.Int64, JsonSerializer.SerializeToElement(0L), project.Revision);
            project.CreateInstance("A", project.Revision);
            project.CreateInstance("B", project.Revision);
            project.SaveValue("A", "Count", JsonSerializer.SerializeToElement(7L), project.Revision);
            project.SaveValue("B", "Count", JsonSerializer.SerializeToElement(20L), project.Revision);
            project.AddOwnedField("A", "Property", FieldType.String, JsonSerializer.SerializeToElement("32"), project.Revision);
            project.AddOwnedField("B", "Property", FieldType.Boolean, JsonSerializer.SerializeToElement(true), project.Revision);
            project.SaveValue("A", "Property", JsonSerializer.SerializeToElement("33"), project.Revision);
            Check(project.ReadData("A").GetString("Property") == "33" && project.ReadData("B").GetBoolean("Property"),
                "same field name with distinct owner and type, local definition and save preserve peer");
            Check(project.Counters == new Metrics(0, 0), "ordinary declaration, source and data edits do not compile or load");

            var before = project.Revision;
            ExpectFailure(() => project.DeclareFunction(Function, project.Revision), "Duplicate");
            Check(project.Revision == before, "duplicate qualified ID rejection preserves state");
            var invalidSelection = selection with { Providers = new() { [Function] = "Demo.Bad::Body" } };
            project.SelectProject(invalidSelection, project.Revision);
            ExpectFailure(() => project.CompileLink(Function, "linux", project.Revision), "Missing direct dependency");
            project.SelectProject(selection, project.Revision);
            ExpectFailure(() => project.CompileLink(Function, "undeclared", project.Revision), "Target not declared");
            ExpectFailure(() => project.CompileLink("Demo.Other::Empty", "portable", project.Revision), "Missing target and common body");
            ExpectFailure(() => project.CompileLink("Demo.Other::Unbound", "portable", project.Revision), "Missing explicit provider");
            Check(project.Counters == new Metrics(0, 0), "dependency, provider, target and fallback checks before compiler or loader");

            portable = Build(project, Function, "portable", 4);
            Check(portable.BodyTarget == "common" && portable.Contracts.Length == 3, "target fallback and one selected contract DLL per pack");
            Check(project.Counters.DynamicAssemblyLoads == 0, "explicit compilation does not load contract or implementation DLLs");
            Check(project.RunEntry("portable", portable.Id, "A", 3).Value == 10 &&
                  project.RunLink(Function, "portable", portable.Id, "B", 3).Value == 23,
                "actual typed nominal module, distinct information structs and kind enum run in both data instances");

            linux = Build(project, Function, "linux", 1);
            Check(linux.BodyTarget == "linux" && project.RunLink(Function, "linux", linux.Id, "A", 3).Value == 110,
                "target body wins over common; contract packs reused");
            other = Build(project, Other, "portable", 2);
            Check(project.RunLink(Other, "portable", other.Id, "A", 3).Value == 4, "same local ID in another namespace is independent");
            Check(Build(project, Function, "portable", 0).Id == portable.Id, "repeat compile has exact reuse");
            var counts = project.Counters;
            project.SaveValue("A", "Count", JsonSerializer.SerializeToElement(9L), project.Revision);
            project.AddField("Flag", FieldType.Boolean, JsonSerializer.SerializeToElement(true), project.Revision);
            Check(project.Counters == counts && Build(project, Function, "portable", 0).Id == portable.Id,
                "data-only edits do not invalidate selected compilation");

            project.SaveBody(Provider, "common", Body(10), project.Revision);
            Check(project.GetLatestLink(Function, "portable")!.Id == portable.Id &&
                  project.RunLink(Function, "portable", portable.Id, "A", 3).Value == 12, "source edits keep prior artifact and execute current data");
            changed = Build(project, Function, "portable", 1);
            Check(project.RunLink(Function, "portable", changed.Id, "A", 3).Value == 22 &&
                  Build(project, Other, "portable", 0).Id == other.Id &&
                  Build(project, Function, "linux", 0).Id == linux.Id, "only affected implementation changed; target and unrelated pack preserved");

            project.SaveBody(Provider, "linux", "bad syntax", project.Revision);
            var failed = project.CompileLink(Function, "linux", project.Revision);
            Check(!failed.Success && failed.CompilerInvocations == 1 && failed.Diagnostics.Contains("error CS") &&
                  project.GetLatestLink(Function, "linux")!.Id == linux.Id &&
                  project.RunLink(Function, "linux", linux.Id, "A", 3).Value == 112,
                "invalid selected target body does not fall back; prior artifact remains runnable");

            var previousContracts = changed.Contracts.ToDictionary(row => row.Pack);
            project.SaveNominal(new(Alpha, "information", [new("Count", "long"), new("Enabled", "bool")], [], []), project.Revision);
            updated = Build(project, Function, "portable", 3);
            var currentContracts = updated.Contracts.ToDictionary(row => row.Pack);
            Check(previousContracts["Demo.Types"].Key != currentContracts["Demo.Types"].Key &&
                  previousContracts["Demo.Modules"].Key != currentContracts["Demo.Modules"].Key &&
                  previousContracts["Demo.Api"].Key == currentContracts["Demo.Api"].Key &&
                  Build(project, Other, "portable", 0).Id == other.Id,
                "nominal shape invalidates type pack, dependent module contract and implementation only");
            Check(project.RunLink(Function, "portable", updated.Id, "A", 3).Value == 22 &&
                  project.RunLink(Function, "portable", portable.Id, "A", 3).Value == 12,
                "older contract shape remains available for explicitly selected historical artifact");
            var catalog = project.GetLinkCatalog(updated.Id);
            Check(catalog.Function == Function && catalog.Provider == Provider && !catalog.CoreProvidesRuntimeModLoader &&
                  catalog.Types[Alpha] != catalog.Types[Beta] && catalog.Types[Function] == NominalSource.FunctionTypeName(Function) &&
                  catalog.Contracts.SelectMany(value => value.Types).Contains(Module),
                "versioned public catalog binds stable IDs, CLR identities, actual provider and contract artifacts");
            // Returned arrays must not mutate the saved proof.
            updated.Contracts[0].Types[0] = "corrupted result";
            Check(!project.GetLinkCatalog(updated.Id).Types.Values.Contains("corrupted result") &&
                  !project.GetLinkCatalog(updated.Id).Types.ContainsKey("corrupted result"), "detached receipt result");
            updated = project.GetLatestLink(Function, "portable")!;
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            Check(project.PendingUnloads == 0, "collectible execution contexts released");
            Console.WriteLine("COUNTERS " + JsonSerializer.Serialize(project.Counters));
        }

        using (var project = Project.Open(directory))
        {
            Check(project.Counters == new Metrics(0, 0) &&
                  project.ReadData("A").GetInt64("Count") == 9 && project.ReadData("A").GetBoolean("Flag") &&
                  project.ReadData("A").GetString("Property") == "33" && project.ReadData("B").GetBoolean("Property"),
                "reopen data and declarations without compiler/loader");
            Check(project.GetLatestLink(Function, "portable")!.Id == updated.Id &&
                  project.GetLatestLink(Function, "linux")!.Id == linux.Id && Build(project, Function, "portable", 0).Id == updated.Id,
                "reopen linked receipts and exact cache reuse");
            Check(project.RunLink(Function, "portable", updated.Id, "A", 3).Value == 22, "reopened explicit Run");
            string path = Path.Combine(directory, "artifacts", updated.AssemblyHash + ".dll");
            byte[] previous = File.ReadAllBytes(path);
            File.WriteAllBytes(path, [1, 2, 3]);
            int loads = project.Counters.DynamicAssemblyLoads;
            try
            {
                ExpectFailure(() => project.RunLink(Function, "portable", updated.Id, "A", 3), "integrity");
                Check(project.Counters.DynamicAssemblyLoads == loads, "corrupt implementation rejected before load");
                var repaired = Build(project, Function, "portable", 1);
                Check(project.RunLink(Function, "portable", repaired.Id, "B", 3).Value == 33 &&
                      project.RunLink(Other, "portable", other.Id, "B", 3).Value == 17,
                    "cache corruption rebuilds only affected implementation; other link survives");
            }
            finally
            {
                if (!File.ReadAllBytes(path).SequenceEqual(previous)) File.WriteAllBytes(path, previous);
            }
        }
        Console.WriteLine("PASS complete composition smoke");
    }

    private static LinkArtifact Build(Project project, string id, string target, int expected)
    {
        var result = project.CompileLink(id, target, project.Revision);
        if (!result.Success) throw new Exception(result.Diagnostics);
        Check(result.CompilerInvocations == expected, $"compile {id}/{target}: {expected} compiler invocations");
        return result.Artifact!;
    }

    private static void ExpectFailure(Action action, string text)
    {
        try { action(); }
        catch (Exception e) when (e.Message.Contains(text, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception("Expected refusal: " + text);
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception("FAIL " + label);
        Console.WriteLine("PASS " + label);
    }

    private static string SimpleBody(string expression) => $$"""
        using Confectory.Headless.Contracts;
        public static class FunctionBody
        {
            public static long Invoke(IReadOnlyData data, long argument) => {{expression}};
        }
        """;

    private static string Body(int extra)
    {
        string a = NominalSource.TypeName(Alpha), b = NominalSource.TypeName(Beta),
            mode = NominalSource.TypeName(Mode), module = NominalSource.TypeName(Module);
        return $$"""
            using Confectory.Headless.Contracts;
            public sealed class CounterModule : {{module}}
            {
                public long Adjust({{a}} info, {{mode}} mode) => info.Count * (long)mode;
            }
            public static class FunctionBody
            {
                public static long Invoke(IReadOnlyData data, long argument)
                {
                    if (typeof({{a}}) == typeof({{b}}) || !typeof({{a}}).IsValueType ||
                        !typeof({{b}}).IsValueType || !typeof({{mode}}).IsEnum || !typeof({{module}}).IsInterface)
                        throw new System.InvalidOperationException("Nominal CLR identity");
                    {{module}} behavior = new CounterModule();
                    var input = new {{a}} { Count = data.GetInt64("Count") };
                    return behavior.Adjust(input, {{mode}}.Add) + argument + {{extra}};
                }
            }
            """;
    }
}
