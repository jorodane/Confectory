using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

try
{
    if (args.Length == 2 && args[0] == "validation-scope-smoke")
    {
        ValidationScopeSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 4 && args[0] == "loaded-save")
    {
        LoadedSaveSmoke.Run(args[1], int.Parse(args[2]), args[3]);
        return 0;
    }
    if (args.Length == 4 && args[0] == "loaded-read")
    {
        LoadedReadSmoke.Run(args[1], int.Parse(args[2]), args[3]);
        return 0;
    }
    if (args.Length > 0 && args[0] == "smoke")
    {
        string directory = args.Length == 2 ? args[1] : Path.Combine(Path.GetTempPath(), "headless-legacy-" + Guid.NewGuid().ToString("N"));
        LegacySmoke.Run(directory);
        Console.WriteLine("PROJECT " + Path.GetFullPath(directory));
        return 0;
    }
    if (args.Length == 3 && args[0] == "describe-property-contract")
    {
        // Read-only native acceptance helper; no execution or source writes.
        var stats=new BuildStatistics();
        var registry=new Registry(Path.GetFullPath(args[1]),new Documents("",stats,File.ReadAllBytes),stats);
        Print(RuntimeObjectContracts.Describe(registry,args[2]));
        return 0;
    }
    if (args.Length == 4 && args[0] == "build-final")
    {
        Print(LegacyFinalBuild.Build(args[1], args[2], args[3]));
        return 0;
    }
    if (args.Length == 4 && args[0] == "shared-property-smoke")
    {
        SharedPropertySmoke.Run(args[1], args[2], args[3]);
        return 0;
    }
    if (args.Length == 3 && args[0] == "shared-composite-smoke")
    {
        SharedCompositeSmoke.Run(args[1], args[2]);
        return 0;
    }
    if (args.Length == 3 && args[0] == "shared-blueprint-smoke")
    {
        SharedBlueprintSmoke.Run(args[1], args[2]);
        return 0;
    }
    if (args.Length == 4 && args[0] == "blueprint-smoke")
    {
        BlueprintBuildSmoke.Run(args[1], args[2], args[3]);
        return 0;
    }
    if(args.Length==3&&args[0]=="development-build-smoke")
    {
        DevelopmentBuildSmoke.Run(args[1],args[2]);
        return 0;
    }
    if (args.Length == 3 && args[0] == "final-smoke")
    {
        FinalBuildSmoke.Run(args[1], args[2]);
        return 0;
    }
    if (args.Length == 3 && args[0] == "direct-schema-smoke")
    {
        DirectSchemaSmoke.Run(args[1], args[2]);
        return 0;
    }
    if (args.Length == 6 && args[0] == "direct-schema-add")
    {
        Print(DirectSchemaSave.AddField(args[1], args[2], args[3], args[4], args[5]));
        return 0;
    }
    if (args.Length == 5 && args[0] == "direct-schema-remove")
    {
        DirectSchemaSave.RemoveField(args[1], args[2], args[3], args[4]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "create-object-smoke")
    {
        CopyObjectSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 6 && args[0] == "create-object-copy")
    {
        Print(CopyObjectCreate.Create(args[1], args[2], args[3], args[4] == "-" ? null : args[4], args[5]));
        return 0;
    }
    if (args.Length == 2 && args[0] == "direct-body-smoke")
    {
        DirectBodySmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 5 && args[0] == "inspect-node")
    {
        Print(DirectNodeSave.Inspect(args[1], args[2], args[3], args[4]));
        return 0;
    }
    if (args.Length == 7 && args[0] == "direct-node-save")
    {
        Print(DirectNodeSave.Save(args[1], args[2], args[3], args[4], ReadBodyText(args[5]), args[6]));
        return 0;
    }
    if (args.Length == 4 && args[0] == "inspect-body")
    {
        Print(DirectBodySave.Inspect(args[1], args[2], args[3]));
        return 0;
    }
    if (args.Length == 6 && args[0] == "direct-body-save")
    {
        Print(DirectBodySave.Save(args[1], args[2], args[3], ReadBodyText(args[4]), args[5]));
        return 0;
    }
    if (args.Length == 6 && args[0] == "direct-data-save")
    {
        using var value = JsonDocument.Parse(args[4]);
        Print(DirectDataSave.Save(args[1], args[2], args[3], value.RootElement, args[5]));
        return 0;
    }
    if (args.Length == 6 && args[0] == "direct-save")
    {
        using var value = JsonDocument.Parse(args[4]);
        Print(DirectScalarSave.Save(args[1], args[2], args[3], value.RootElement, args[5]));
        return 0;
    }
    if (args.Length == 2 && args[0] == "module-smoke")
    {
        ModuleSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "shared-smoke")
    {
        SharedSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "typed-smoke")
    {
        TypedSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "direct-data-smoke")
    {
        DirectDataSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "direct-smoke")
    {
        DirectSaveSmoke.Run(args[1]);
        return 0;
    }
    if (args.Length == 2 && args[0] == "inspect-source")
    {
        Print(LegacyWorkspace.InspectSource(args[1]));
        return 0;
    }
    if (args.Length < 3) throw new ArgumentException("Usage: command source-manifest workspace [arguments]");
    using var workspace = new LegacyWorkspace(args[1], args[2]);
    switch (args[0])
    {
        case "inspect" when args.Length == 3:
            Print(workspace.Inspect()); break;
        case "save-scalar" when args.Length == 7:
            using (var value = JsonDocument.Parse(args[5]))
                Print(workspace.SaveScalar(args[3], args[4], value.RootElement, args[6]));
            break;
        case "export-candidate" when args.Length == 4:
            Console.WriteLine(workspace.ExportCandidate(args[3])); break;
        case "compile" when args.Length == 6:
            var compiled = workspace.Compile(args[3], args[4], args[5]);
            Print(compiled);
            if (!compiled.Success) return 2;
            break;
        case "read-reference" when args.Length == 5:
            Print(workspace.ReadReference(args[3], args[4])); break;
        case "compile-module" when args.Length == 6:
            var module = workspace.CompileModule(args[3], args[4], args[5]);
            Print(module);
            if (!module.Success) return 2;
            break;
        case "run-module" when args.Length == 6:
            using (var input = JsonDocument.Parse(args[5]))
                Print(workspace.RunModule(args[3], args[4], input.RootElement));
            break;
        case "compile-shared" when args.Length == 5:
            var shared = workspace.CompileShared(args[3], args[4]);
            Print(shared);
            if (!shared.Success) return 2;
            break;
        case "run-shared" when args.Length == 5:
            using (var input = JsonDocument.Parse(args[4]))
                Print(workspace.RunShared(args[3], input.RootElement));
            break;
        case "compile-typed" when args.Length == 6:
            var typed = workspace.CompileTyped(args[3], args[4], args[5]);
            Print(typed);
            if (!typed.Success) return 2;
            break;
        case "run-typed" when args.Length == 5:
            using (var input = JsonDocument.Parse(args[4]))
                Print(workspace.RunTyped(args[3], input.RootElement));
            break;
        case "run" when args.Length == 5:
            Print(workspace.Run(args[3], long.Parse(args[4], System.Globalization.CultureInfo.InvariantCulture))); break;
        case "run-from-object" when args.Length == 6:
            Print(workspace.RunFromObject(args[3], args[4], args[5])); break;
        default: throw new ArgumentException("Unsupported command or arguments");
    }
    return 0;
}
catch (BuildError error) { Console.Error.WriteLine(error); return 1; }
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }

static void Print<T>(T value) => Console.WriteLine(JsonSerializer.Serialize(value));

static string ReadBodyText(string path)
{
    byte[] bytes = File.ReadAllBytes(path);
    int offset = bytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? 3 : 0;
    return new System.Text.UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset);
}
