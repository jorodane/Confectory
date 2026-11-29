using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal static class LegacySmoke
{
    private const string Parent = "Fixture.App::Parent";
    private const string Child = "Fixture.App::Child";
    private const string Function = "Fixture.Library::Increment";
    private const string Provider = "Fixture.Library::IncrementBody";

    public static void Run(string directory)
    {
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new InvalidOperationException("Smoke requires a new or empty directory");
        string source = Path.Combine(directory, "source"), workspacePath = Path.Combine(directory, "workspace");
        string app = Path.Combine(source, "project"), library = Path.Combine(source, "library"), tools = Path.Combine(source, "tool");
        Directory.CreateDirectory(app); Directory.CreateDirectory(library); Directory.CreateDirectory(tools);
        string manifest = Path.Combine(app, "project.cproj");
        string manifestText = """
            project Fixture.App version "1" {
              standalone true;
              entry Fixture.App::Main;
              registry Fixture.Library "../library/pack.cpack";
              registry Fixture.Tool "../tool/pack.cpack";
              dependency Fixture.Library version "1";
              dependency Fixture.Tool version "1";
              target portable Fixture.Tool::Tool;
              target linux Fixture.Tool::Tool;
              element Settings schema "settings.celem";
              element Parent object "parent.celem";
              element Child object "child.celem";
              element Main function "main.celem";
              element MainBody implementation "main-body.celem";
            }
            """;
        Write(manifest, manifestText);
        Write(Path.Combine(app, "legacy.cpack"), manifestText);
        Write(Path.Combine(app, "settings.celem"), """
            schema Fixture.App::Settings {
              field Count single general long;
              field Note single general string;
              field Flags multiple general bool;
              field Link single reference Fixture.App::Settings;
            }
            """);
        string parentPath = Path.Combine(app, "parent.celem");
        string parentText = """
            object Fixture.App::Parent {
              // Keep this note and the exact layout. 한글
              use schema Fixture.App::Settings;
              data Count  = 7 ; // count explanation
              data Note = "data Count = 7; // not a statement"; data Flags = [true, false];
              value editorName = "표시명";
            }
            """.Replace("\n", "\r\n", StringComparison.Ordinal) + "\r\n";
        File.WriteAllText(parentPath, parentText, new UTF8Encoding(true));
        Write(Path.Combine(app, "child.celem"), """
            object Fixture.App::Child extends Fixture.App::Parent {
              data Note = "child";
              data Link = Fixture.App::Parent;
            }
            """);
        Write(Path.Combine(app, "main.celem"), "function Fixture.App::Main () -> int { provide Fixture.App::Main with Fixture.App::MainBody; }");
        Write(Path.Combine(app, "main-body.celem"), "implementation Fixture.App::MainBody for Fixture.App::Main () -> int { body common \"main.csbody\"; }");
        Write(Path.Combine(app, "main.csbody"), "return 0;");
        string libraryManifest = Path.Combine(library, "pack.cpack");
        Write(libraryManifest, """
            pack Fixture.Library version "1" {
              standalone false;
              element Increment function "inc.celem";
              element IncrementBody implementation "inc-body.celem";
              element ForeignSchema schema "foreign-schema.celem";
              element Foreign object "foreign.celem";
            }
            """);
        Write(Path.Combine(library, "inc.celem"), $"function {Function} (long amount) -> long {{ provide {Function} with {Provider}; }}");
        Write(Path.Combine(library, "inc-body.celem"), $"implementation {Provider} for {Function} (long input) -> long {{ body common \"inc.csbody\"; body linux \"linux.csbody\"; }}");
        string commonBody = Path.Combine(library, "inc.csbody");
        Write(commonBody, "return input + 1;");
        Write(Path.Combine(library, "linux.csbody"), "return input * 2;");
        Write(Path.Combine(library, "foreign-schema.celem"), "schema Fixture.Library::ForeignSchema { field Count single general long; }");
        Write(Path.Combine(library, "foreign.celem"), "object Fixture.Library::Foreign { use schema Fixture.Library::ForeignSchema; data Count = 45; }");
        Write(Path.Combine(tools, "pack.cpack"), "pack Fixture.Tool version \"1\" { element Tool buildtarget \"tool.celem\"; }");
        // Deliberately no legacy tool executable. Inspect, Save and supported
        // explicit compile use the parser/metadata and the new compiler seam.
        Write(Path.Combine(tools, "tool.celem"), "buildtarget Fixture.Tool::Tool { tool \"not-executed.dll\"; }");
        var originals = Capture(source);
        var baseline = LegacyWorkspace.InspectSource(manifest);
        Check(baseline.Kind == "project" && baseline.Packs.Length == 3 && baseline.Elements.Length == 10,
            "actual existing project, registered packs and all registered declarations parsed");
        var legacy = LegacyWorkspace.InspectSource(Path.Combine(app, "legacy.cpack"));
        Check(legacy.Kind == "project" && legacy.Elements.Length == baseline.Elements.Length, "legacy ProjectPack extension recognized");
        var plain = LegacyWorkspace.InspectSource(libraryManifest);
        Check(plain.Kind == "pack" && !plain.SupportsOverlayEdits && plain.Elements.Length == 4, "plain pack inspected read-only");
        Check(Same(originals, source), "read-only opens leave source tree byte-identical and create no caches");
        ExpectFailure(() => new LegacyWorkspace(libraryManifest, workspacePath), "Standalone pack inspection only");
        ExpectFailure(() => new LegacyWorkspace(manifest, Path.Combine(app, "workspace")), "disjoint");

        LegacyArtifact portable, linux;
        string expectedText = parentText.Replace("data Count  = 7 ;", "data Count  = 9 ;", StringComparison.Ordinal);
        using (var workspace = new LegacyWorkspace(manifest, workspacePath))
        {
            var before = workspace.Inspect();
            Check(workspace.ReadScalar(Parent, "Count").GetInt64() == 7 &&
                workspace.ReadScalar(Child, "Count").GetInt64() == 7, "actual inherited value resolution");
            var edited = workspace.SaveScalar(Parent, "Count", Value(9L), before.Revision);
            Check(workspace.ReadScalar(Parent, "Count").GetInt64() == 9 &&
                workspace.ReadScalar(Child, "Count").GetInt64() == 9, "overlay value and inherited effective value changed");
            byte[] candidate = File.ReadAllBytes(workspace.ExportCandidate(Parent));
            byte[] expected = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(expectedText)).ToArray();
            Check(candidate.SequenceEqual(expected), "candidate replaces exactly one token; BOM, CRLF, comments and other data preserved");
            Check(!Directory.Exists(Path.Combine(workspacePath, "execution")) && Same(originals, source),
                "ordinary Save and export create no compiler workspace and do not write original sources");
            ExpectFailure(() => workspace.SaveScalar(Child, "Count", Value(3), edited.Revision), "directly declared");
            ExpectFailure(() => workspace.SaveScalar(Parent, "Flags", Value(true), edited.Revision), "directly declared");
            ExpectFailure(() => workspace.SaveScalar("Fixture.Library::Foreign", "Count", Value(3), edited.Revision), "read-only");
            ExpectFailure(() => workspace.SaveScalar(Parent, "Count", Value("bad"), edited.Revision), "declared type");
            ExpectFailure(() => workspace.SaveScalar(Parent, "Count", Value(11), before.Revision), "Stale");
            ExpectFailure(() => workspace.Compile("Fixture.App::Main", "Fixture.App::MainBody", "portable"), "Unsupported");
            ExpectFailure(() => workspace.Compile(Function, Provider, "windows"), "Target is not declared");
            Check(!Directory.Exists(Path.Combine(workspacePath, "execution")) && workspace.Inspect().Revision == edited.Revision,
                "unsupported paths fail before compile/Save and retain prior overlay");
        }
        using (var workspace = new LegacyWorkspace(manifest, workspacePath))
        {
            Check(workspace.ReadScalar(Parent, "Count").GetInt64() == 9 && Same(originals, source),
                "reopened existing format overlay retains exact value and source remains unchanged");
            portable = Build(workspace, "portable");
            linux = Build(workspace, "linux");
            Check(portable.BodyTarget == "common" && linux.BodyTarget == "linux", "target/common selection");
            Check(workspace.RunFromObject(portable.Artifact.Id, Parent, "Count").Value == 10 &&
                workspace.RunFromObject(linux.Artifact.Id, Parent, "Count").Value == 18, "explicit compiled body receives current saved integral input");
            var next = workspace.SaveScalar(Parent, "Count", Value(10L), workspace.Inspect().Revision);
            Check(workspace.RunFromObject(portable.Artifact.Id, Parent, "Count").Value == 11 &&
                workspace.RunFromObject(linux.Artifact.Id, Parent, "Count").Value == 20,
                "same compiled artifacts run with updated data");
            string note = "escaped \"quote\" and newline\n한글";
            workspace.SaveScalar(Parent, "Note", Value(note), next.Revision);
            Check(workspace.ReadScalar(Parent, "Note").GetString() == note, "second scalar token and escaped text retained");
            byte[] preserved = File.ReadAllBytes(commonBody);
            try
            {
                Write(commonBody, "return invalid C#;");
                var failed = workspace.Compile(Function, Provider, "portable");
                Check(!failed.Success && failed.CompilerInvocations == 1 && failed.Diagnostics.Contains("error CS") &&
                    workspace.RunFromObject(portable.Artifact.Id, Parent, "Count").Value == 11,
                    "failed explicit body compilation preserves earlier receipt and artifact");
            }
            finally { File.WriteAllBytes(commonBody, preserved); }
            var declaration = File.ReadAllBytes(parentPath);
            try
            {
                File.AppendAllText(parentPath, " // external edit");
                ExpectFailure(() => workspace.Inspect(), "changed");
            }
            finally { File.WriteAllBytes(parentPath, declaration); }
            Check(Same(originals, source), "write attempts and explicit compilation preserved all original files");
        }
        using (var workspace = new LegacyWorkspace(manifest, workspacePath))
        {
            Check(workspace.ReadScalar(Parent, "Count").GetInt64() == 10 &&
                  workspace.RunFromObject(linux.Artifact.Id, Child, "Count").Value == 20, "reopened data and explicit artifact receipts");
        }
        string overlayPath = Path.Combine(workspacePath, "legacy-overlay.json");
        byte[] exactOverlay = File.ReadAllBytes(overlayPath);
        try
        {
            var tampered = System.Text.Json.Nodes.JsonNode.Parse(exactOverlay)!;
            var changedBytes = Convert.FromBase64String(tampered["Edits"]![parentPath]!.GetValue<string>());
            var changedText = Encoding.UTF8.GetString(changedBytes).Replace("count explanation", "changed comment", StringComparison.Ordinal);
            tampered["Edits"]![parentPath] = Convert.ToBase64String(Encoding.UTF8.GetBytes(changedText));
            File.WriteAllText(overlayPath, tampered.ToJsonString());
            ExpectFailure(() => new LegacyWorkspace(manifest, workspacePath), "outside supported scalar tokens");
        }
        finally { File.WriteAllBytes(overlayPath, exactOverlay); }
        Check(Same(originals, source), "unsupported overlay edit refused on reopen");
        string corrupt = Path.Combine(directory, "unsupported.cpack");
        Write(corrupt, "pack Fixture.Bad version \"1\" { invented syntax; }");
        ExpectFailure(() => LegacyWorkspace.InspectSource(corrupt), "Unknown manifest statement");
        Check(Same(originals, source), "complete original source tree preserved");
        Console.WriteLine("PASS complete existing-format smoke");
    }

    private static LegacyArtifact Build(LegacyWorkspace workspace, string target)
    {
        var result = workspace.Compile(Function, Provider, target);
        if (!result.Success) throw new Exception(result.Diagnostics);
        Check(result.CompilerInvocations == 1, $"explicit {target} compile invoked Roslyn once");
        return result.Artifact!;
    }

    private static void Write(string path, string text) => File.WriteAllText(path, text, new UTF8Encoding(false));
    private static JsonElement Value<T>(T value) => JsonSerializer.SerializeToElement(value);
    private static Dictionary<string, byte[]> Capture(string root) => Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
        .ToDictionary(path => Path.GetRelativePath(root, path), File.ReadAllBytes, StringComparer.Ordinal);
    private static bool Same(Dictionary<string, byte[]> before, string root)
    {
        var after = Capture(root);
        return after.Count == before.Count && before.All(row => after.TryGetValue(row.Key, out var bytes) && bytes.SequenceEqual(row.Value));
    }

    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception("FAIL " + label);
        Console.WriteLine("PASS " + label);
    }
    private static void ExpectFailure(Action action, string message)
    {
        try { action(); }
        catch (Exception error) when (error.Message.Contains(message, StringComparison.OrdinalIgnoreCase)) { return; }
        throw new Exception("Expected refusal: " + message);
    }
}
