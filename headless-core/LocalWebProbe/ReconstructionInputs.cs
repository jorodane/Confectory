using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Explicitly approved, exact-byte executable fixture. No caller-authored code
// or arbitrary target/tool is admitted to this executable reconstruction mode.
internal sealed partial record ReconstructionInputs(Dictionary<string, byte[]> Files, Dictionary<string, string> ToolHashes, ApprovedProjectSelection? Selection = null, string? Approval = null)
{
    public const string ProjectFile = "project.cproj";
    public const string ObjectId = "Sample.Warehouse::Settings";
    public const string Implementation = "Sample.Warehouse::PairBody";
    public const string Cell = "group";
    static readonly string[] ToolNames =
    [
        "Confectory.Build.DotNet.dll", "Confectory.Build.DotNet.deps.json",
        "Confectory.Build.DotNet.runtimeconfig.json", "Microsoft.CodeAnalysis.dll",
        "Microsoft.CodeAnalysis.CSharp.dll"
    ];

    static byte[] Resource(string name)
    {
        using var stream = typeof(ReconstructionInputs).Assembly.GetManifestResourceStream("ProbeTarget." + name)
            ?? throw new InvalidOperationException("Missing approved target resource");
        using var output = new MemoryStream();
        stream.CopyTo(output);
        return output.ToArray();
    }

    // Same entry, version and portable/windows/linux declarations as the
    // existing ProjectManager creation template; local exact target metadata
    // follows the approved reconstruction boundary. No tool DLL is written.
    internal static Dictionary<string,byte[]> InitialProjectFiles(string ns)
    {
        var declarations=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            [ProjectFile]=$$"""
                project {{ns}} version "0.1.0" {
                  standalone true; entry {{ns}}::Main;
                  registry Confectory.Build.DotNet "build/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
                  target portable Confectory.Build.DotNet::Portable;
                  target windows Confectory.Build.DotNet::Portable;
                  target linux Confectory.Build.DotNet::Linux;
                  element Main function "main.celem";
                  element MainBody implementation "main_body.celem";
                }
                """,
            ["main.celem"]=$"function {ns}::Main () -> int {{ provide {ns}::Main with {ns}::MainBody; }}\n",
            ["main_body.celem"]=$"implementation {ns}::MainBody for {ns}::Main () -> int {{ body common \"main.csbody\"; }}\n",
            ["main.csbody"]="return 0;\n"
        };
        var files=declarations.ToDictionary(pair=>pair.Key,pair=>Encoding.UTF8.GetBytes(pair.Value),StringComparer.Ordinal);
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})files.Add("build/"+name,Resource(name));
        return files;
    }

    internal static Dictionary<string,byte[]> EditorExampleFiles(string ns)
    {
        var files=InitialProjectFiles(ns);
        var manifest=Encoding.UTF8.GetString(files[ProjectFile]);
        int end=manifest.LastIndexOf('}');
        manifest=manifest.Insert(end,$"  element CounterSchema schema \"counter_schema.celem\";\n  element Counter object \"counter.celem\";\n  always {ns}::Counter;\n");
        files[ProjectFile]=Encoding.UTF8.GetBytes(manifest);
        files["counter_schema.celem"]=Encoding.UTF8.GetBytes($"schema {ns}::CounterSchema {{ field Count single general int; }}\n");
        files["counter.celem"]=Encoding.UTF8.GetBytes($"object {ns}::Counter {{ use schema {ns}::CounterSchema; data Count = 3; }}\n");
        files["main.csbody"]=Encoding.UTF8.GetBytes($$"""
            using var catalog = System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(
                System.IO.Path.Combine(System.AppContext.BaseDirectory, "public-linkage.json")));
            foreach (var item in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if (item.GetProperty("id").GetString() == "{{ns}}::Counter")
                    Console.WriteLine("Counter: " + item.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32());
            return 0;
            """);
        return files;
    }

    static Dictionary<string, byte[]> ApprovedFiles(bool expanded=false,bool relocationTyped=false)
    {
        var files = DeclaredBlueprintFixture.Files(expanded,relocationTyped:relocationTyped);
        files.Add(ProjectFile, """
            project Sample.Warehouse version "1" {
              standalone true; entry Sample.Warehouse::Main;
              registry Sample.Math "math/pack.cpack"; dependency Sample.Math version "1";
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element SettingsSchema schema "settings-schema.celem"; element Settings object "settings.celem";
              always Sample.Warehouse::Settings;
              element Main function "main.celem"; element MainBody implementation "main-body.celem";
              element Pair function "pair.celem"; element PairBody implementation "pair-body.celem";
            }
            """);
        files.Add("settings-schema.celem", "schema Sample.Warehouse::SettingsSchema { field Count single general int; }");
        files.Add("settings.celem", "object Sample.Warehouse::Settings { use schema Sample.Warehouse::SettingsSchema; data Count = 7; }");
        files.Add("main.celem", "function Sample.Warehouse::Main () -> int { provide Sample.Warehouse::Main with Sample.Warehouse::MainBody; }");
        files.Add("main-body.celem", """
            implementation Sample.Warehouse::MainBody for Sample.Warehouse::Main () -> int {
              import Sample.Math::Double as Double (int) -> int;
              import Sample.Warehouse::Pair as Pair () -> int;
              body common "main.csbody";
            }
            """);
        // Read the existing linked catalog, which is packaged by the original
        // target. This proves the reconstructed declaration reaches the real app.
        files.Add("main.csbody", """
            using var catalog = System.Text.Json.JsonDocument.Parse(
                System.IO.File.ReadAllBytes(System.IO.Path.Combine(System.AppContext.BaseDirectory, "public-linkage.json")));
            int count = -1;
            foreach (var element in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if (element.GetProperty("id").GetString() == "Sample.Warehouse::Settings")
                    count = element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32();
            Console.WriteLine("count=" + calls.Double.Invoke(count) + "; pair=" + calls.Pair.Invoke());
            return 0;
            """);
        files.Add("math/pack.cpack", "pack Sample.Math version \"1\" { element Double function \"double.celem\"; element DoubleBody implementation \"double-body.celem\"; }");
        files.Add("math/double.celem", "function Sample.Math::Double (int n) -> int { provide Sample.Math::Double with Sample.Math::DoubleBody; }");
        files.Add("math/double-body.celem", "implementation Sample.Math::DoubleBody for Sample.Math::Double (int n) -> int { body common \"double.csbody\"; }");
        files.Add("math/double.csbody", "return checked(n * 2);");
        // An observable marker from a genuinely compiled authored child.
        var child = JsonNode.Parse(files["other-inner.node.json"])!.AsObject();
        child["source"] = "Console.WriteLine(\"compound child\"); return;";
        files["other-inner.node.json"] = child.ToJsonString();

        var bytes = files.ToDictionary(pair => pair.Key, pair => Encoding.UTF8.GetBytes(pair.Value), StringComparer.Ordinal);
        foreach (string name in new[] { "pack.cpack", "portable.celem", "linux.celem" })
            bytes.Add("target/" + name, Resource(name));
        return bytes;
    }

    public static void EmitIntegratedFixture(bool plainIo=false,bool switchFlow=false,bool asyncFlow=false)
    {
        var files=plainIo?DeclaredBlueprintFixture.PlainIo():switchFlow?DeclaredBlueprintFixture.NativeSwitch():DeclaredBlueprintFixture.Files(false,"Integrated.App","First","FirstBody","alpha");
        foreach(var pair in DeclaredBlueprintFixture.Files(false,"Integrated.App","Second","SecondBody","beta"))files.Add(pair.Key,pair.Value);
        files.Add(ProjectFile, """
            project Integrated.App version "1" {
              standalone true; entry Integrated.App::Start;
              registry Integrated.Lib "lib/pack.cpack"; dependency Integrated.Lib version "1";
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              element BaseSchema schema "base-schema.celem"; element Base object "base.celem"; element Child object "child.celem";
              element PairSchema schema "pair-schema.celem"; element Anchorone object "anchorone.celem"; element Anchortwo object "anchortwo.celem";
              element OtherSchema schema "other-schema.celem"; element Other object "other.celem";
              always Integrated.App::Base; always Integrated.App::Child; always Integrated.App::Anchorone;
              always Integrated.App::Anchortwo; always Integrated.App::Other; always Integrated.Lib::External;
              element Start function "start.celem"; element StartBody implementation "start-body.celem";
              element Bonus function "bonus.celem"; element BonusBody implementation "bonus-body.celem";
              element First function "alpha/pair.celem"; element FirstBody implementation "alpha/pair-body.celem";
              element Second function "beta/pair.celem"; element SecondBody implementation "beta/pair-body.celem";
            }
            """);
        files.Add("base-schema.celem","schema Integrated.App::BaseSchema { field Count single general int; }");
        files.Add("base.celem","object Integrated.App::Base { use schema Integrated.App::BaseSchema; data Count = 5; }");
        files.Add("child.celem","object Integrated.App::Child extends Integrated.App::Base { data Count = 6; }");
        files.Add("pair-schema.celem","schema Integrated.App::PairSchema { field Count single general int; }");
        files.Add("anchorone.celem","object Integrated.App::Anchorone { use schema Integrated.App::PairSchema; data Count = 3; }");
        files.Add("anchortwo.celem","object Integrated.App::Anchortwo { use schema Integrated.App::PairSchema; data Count = 4; }");
        files.Add("other-schema.celem","schema Integrated.App::OtherSchema { field Name single general string; field Flag single general bool; }");
        files.Add("other.celem","object Integrated.App::Other { use schema Integrated.App::OtherSchema; data Name = \"initial\"; data Flag = false; }");
        files.Add("bonus.celem","function Integrated.App::Bonus () -> int { provide Integrated.App::Bonus with Integrated.App::BonusBody; }");
        files.Add("bonus-body.celem","implementation Integrated.App::BonusBody for Integrated.App::Bonus () -> int { body common \"bonus.csbody\"; }");
        files.Add("bonus.csbody","return 2;");
        files.Add("start.celem","function Integrated.App::Start () -> int { provide Integrated.App::Start with Integrated.App::StartBody; }");
        files.Add("start-body.celem", """
            implementation Integrated.App::StartBody for Integrated.App::Start () -> int {
              import Integrated.App::First as First () -> int;
              import Integrated.App::Second as Second () -> int;
              import Integrated.App::Bonus as Bonus () -> int;
              import Integrated.Lib::Externalfn as Externalfn () -> int;
              body common "start.csbody";
            }
            """);
        files.Add("start.csbody", """
            Console.WriteLine("first=" + calls.First.Invoke() + "; second=" + calls.Second.Invoke() + "; bonus=" + calls.Bonus.Invoke() + "; external=" + calls.Externalfn.Invoke()); return 0;
            """);
        files.Add("lib/pack.cpack","pack Integrated.Lib version \"1\" { element ExternalSchema schema \"schema.celem\"; element External object \"object.celem\"; element Externalfn function \"function.celem\"; element ExternalBody implementation \"body.celem\"; }");
        files.Add("lib/schema.celem","schema Integrated.Lib::ExternalSchema { field Count single general int; }");
        files.Add("lib/object.celem","object Integrated.Lib::External { use schema Integrated.Lib::ExternalSchema; data Count = 9; }");
        files.Add("lib/function.celem","function Integrated.Lib::Externalfn () -> int { provide Integrated.Lib::Externalfn with Integrated.Lib::ExternalBody; }");
        files.Add("lib/body.celem","implementation Integrated.Lib::ExternalBody for Integrated.Lib::Externalfn () -> int { body common \"external.csbody\"; }");
        files.Add("lib/external.csbody","return 30;");
        if(plainIo)
        {
            files["start-body.celem"]=files["start-body.celem"].Replace("as First ()","as First (ref int, out int)",StringComparison.Ordinal);
            files["start.csbody"]="int n=5; int result=calls.First.Invoke(ref n,out int total); Console.WriteLine($\"plain={n},{result},{total}\"); n=5; result=calls.First.Invoke(ref n,out total); Console.WriteLine($\"again={n},{result},{total}\"); return 0;";
        }
        if(asyncFlow)
        {
            files.Remove("start.csbody");
            foreach(var row in DeclaredBlueprintFixture.NativeAsync())files[row.Key]=row.Value;
        }
        var bytes=files.ToDictionary(pair=>pair.Key,pair=>Encoding.UTF8.GetBytes(pair.Value),StringComparer.Ordinal);
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})bytes.Add("target/"+name,Resource(name));
        Console.WriteLine(JsonSerializer.Serialize(bytes));
    }

    public static void EmitRelocationFixture()=>Console.WriteLine(JsonSerializer.Serialize(ApprovedFiles(true,true)));

    public static void EmitFixture(bool expanded=false) =>
        Console.WriteLine(JsonSerializer.Serialize(ApprovedFiles(expanded)));

    public static (DeclarationInventory Inventory, ReconstructionInputs Inputs) Admit(Func<string, byte[]> observe)
    {
        var approved = ApprovedFiles();
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (path, bytes) in approved)
        {
            byte[] actual = observe(path.Replace('/', Path.DirectorySeparatorChar));
            if (!actual.AsSpan().SequenceEqual(bytes))
                throw new InvalidDataException("Executable reconstruction requires exact approved fixture inputs");
            files.Add(path, actual);
        }
        var result = new ReconstructionInputs(files, ToolNames.ToDictionary(name => name, name => JsonData.HashBytes(Resource(name)), StringComparer.Ordinal));
        var graph = ObservedBlueprint.ParseObject(files["graph.json"]);
        var sources = BlueprintTree.Nodes(graph).Where(node => node.Node["kind"]?.ToString() == "code")
            .ToDictionary(node => node.Key, node => files[node.Node["implementation"]!.GetValue<string>()]);
        var blueprint = new ObservedBlueprint(Implementation, Cell, LegacyRead.Decode(files["pair.celem"]),
            LegacyRead.Decode(files["pair-body.celem"]), files["graph.json"], sources);
        blueprint.Verify();
        return (new(ProjectFile, "Approved reconstruction fixture", [ObjectId], ["Sample.Warehouse::SettingsSchema"], blueprint), result);
    }

    public void VerifySources()
    {
        if (Selection is not null)
        {
            VerifyApprovedSources();
            return;
        }
        var approved = ApprovedFiles();
        if (Files.Count != approved.Count || approved.Any(pair =>
            !Files.TryGetValue(pair.Key, out var bytes) || !bytes.AsSpan().SequenceEqual(pair.Value)) ||
            ToolHashes.Count != ToolNames.Length || ToolNames.Any(name => !ToolHashes.TryGetValue(name, out var hash) || hash.Length != 64))
            throw new InvalidDataException("Reconstruction baseline does not match the approved executable fixture");
    }

    public Dictionary<string, byte[]> MaterializeTool()
    {
        var tool = ToolNames.ToDictionary(name => name, Resource, StringComparer.Ordinal);
        if (tool.Any(pair => JsonData.HashBytes(pair.Value) != ToolHashes[pair.Key]))
            throw new InvalidDataException("Approved embedded target changed since import");
        string directory = Selection?.TargetDirectory ?? "target";
        return tool.ToDictionary(pair => directory + "/bin/Release/net10.0/" + pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }
}
