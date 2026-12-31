using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Confectory.Core;

// Only for trusted, host-built Home exports. Approval is pinned out of band by the
// operator to HOME_RESULT.digest, never sourced from the directory being imported.
internal static class BundledProjects
{
    private sealed record Input(string Project, string Entry, long Revision, long ResourceRevision, string Digest, string Resources,
        Dictionary<string, byte[]> Files);

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidDataException(message);
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static byte[] Read(string root, string path, long limit)
    {
        string full = root;
        foreach (string part in path.Split('/'))
        {
            Require(part.Length != 0 && part != "." && part != ".." && !part.Contains('\\') &&
                !part.Contains(':') && !part.EndsWith(' ') && !part.EndsWith('.'), "Noncanonical Android input");
            full = Path.Combine(full, part);
            Require(!File.GetAttributes(full).HasFlag(FileAttributes.ReparsePoint), "Linked Android input");
        }
        using var input = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read);
        Require(input.Length > 0 && input.Length <= limit, "Android input length differs");
        byte[] bytes = new byte[(int)input.Length];
        input.ReadExactly(bytes);
        Require(input.ReadByte() == -1, "Android input changed");
        return bytes;
    }

    private static Input Capture(string root, string pin, ref long remaining)
    {
        Require(Digest(pin) && !File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint), "Explicit Home receipt pin and directory required");
        byte[] bytes = Read(root, "runtime-package.json", 1024 * 1024);
        Require(JsonData.HashBytes(bytes) == pin, "Host-approved receipt digest differs");
        var receipt = JsonNode.Parse(bytes)!.AsObject();
        long revision = receipt["revision"]!.GetValue<long>();
        Require(receipt["format"]?.ToString() == "confectory-android-source-package-v1" &&
            receipt["target"]?.ToString() == "android" && revision >= 0 &&
            receipt["resourceRevision"]!.GetValue<long>() >= 0 &&
            Digest(receipt["approval"]?.ToString()) && Digest(receipt["sourceApproval"]?.ToString()) &&
            receipt["compiled"]!.GetValue<bool>() && receipt["managedCompiled"]!.GetValue<bool>() &&
            !receipt["androidAppCompiled"]!.GetValue<bool>() && !receipt["apkProduced"]!.GetValue<bool>() &&
            !receipt["executed"]!.GetValue<bool>(), "Expected an approved Android source export");

        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var records = receipt["files"]!.AsArray();
        Require(records.Count is > 0 and <= 2048, "Android input budget exceeded");
        foreach (var row in records)
        {
            string name = row!["path"]!.GetValue<string>();
            Require(name is "MainActivity.cs" or "NativeFieldHost.cs" or "MetadataAuthoring.cs" or "AndroidDocumentImport.cs"
                or "AndroidManifest.xml" or "bundle-config.json" or "Resources/values/NativeFieldStyle.xml"
                or "Confectory.Android.csproj" or "export-report.json" or "public-linkage.json"
                or "Generated/Bindings.cs" or "Generated/PackEntry.cs" or "Managed/Confectory.Core.dll"
                || AndroidLinkedAssets.PathAllowed(name) || Regex.IsMatch(name, @"\AManaged/(Pack|Contracts)_E[0-9a-f]{24}\.dll\z"), "Unsupported bundled input");
            byte[] content = Read(root, name, Math.Min(64L << 20, remaining));
            remaining -= content.Length;
            Require(content.Length == row["size"]!.GetValue<long>() && JsonData.HashBytes(content) == row["sha256"]?.ToString()
                && files.TryAdd(name, content), "Approved Android file changed or duplicated");
        }

        var report = JsonNode.Parse(files["export-report.json"])!.AsObject();
        var catalog = JsonNode.Parse(files["public-linkage.json"])!.AsObject();
        string project = report["project"]!.GetValue<string>(), entry = report["entry"]!.GetValue<string>();
        Require(report["kind"]?.ToString() == "android-source-export" && report["managedCompiled"]!.GetValue<bool>() &&
            !report["androidAppCompiled"]!.GetValue<bool>() && !report["apkProduced"]!.GetValue<bool>() &&
            catalog["abi"]?.ToString() == Generation.Abi && catalog["target"]?.ToString() == "android" &&
            catalog["project"]?.ToString() == project && catalog["entry"]?.ToString() == entry &&
            Regex.IsMatch(project, @"\A[A-Za-z_][A-Za-z_0-9]*(\.[A-Za-z_][A-Za-z_0-9]*)*\z") &&
            entry.StartsWith(project + "::", StringComparison.Ordinal) &&
            Regex.IsMatch(entry[(project.Length+2)..], @"\A[A-Za-z_][A-Za-z_0-9]*\z") &&
            report["contracts"]!.AsArray().Any(c => c?.ToString() == entry), "ProjectPack entry or ABI differs");
        string call = $"new {Generation.BindingSymbol(new(entry,entry))}().Invoke()";
        string bridge = Encoding.UTF8.GetString(files["Generated/PackEntry.cs"]);
        const string header = "namespace Confectory.Android;\npublic static class PackEntry { public static int Run() { ";
        Require(bridge == header+"return "+call+"; } }\n" || bridge == header+call+"; return 0; } }\n",
            "Unsupported ProjectPack entry bridge");
        var names = catalog["packs"]!.AsArray().Select(x => Generation.Symbol(x!["namespace"]!.GetValue<string>())).ToHashSet();
        Require(files.ContainsKey("Managed/Confectory.Core.dll") && files.ContainsKey("Managed/Pack_"+Generation.Symbol(project)+".dll"),
            "ProjectPack managed implementation missing");
        foreach (var (path, data) in Managed(files))
        {
            string assembly = Path.GetFileNameWithoutExtension(path);
            Require(assembly == "Confectory.Core" || names.Contains(assembly.Split('_')[1]), "Unregistered managed assembly");
            using var pe = new PEReader(new MemoryStream(data, false));
            var metadata = pe.GetMetadataReader();
            Require(metadata.IsAssembly && metadata.GetString(metadata.GetAssemblyDefinition().Name) == assembly,
                "Managed assembly identity differs");
        }
        long resources=receipt["resourceRevision"]!.GetValue<long>();
        return new(project, entry, revision, resources, pin, AndroidLinkedAssets.Items(catalog,resources,files), files);
    }

    private static IEnumerable<KeyValuePair<string, byte[]>> Managed(Dictionary<string, byte[]> files)
        => files.Where(x => x.Key.StartsWith("Managed/",StringComparison.Ordinal));

    public static int Build(string[] args)
    {
        bool package = args[^1] == "--package";
        int end = args.Length - (package ? 1 : 0);
        if (end < 6 || end > 34 || end % 2 != 0)
            throw new ArgumentException("Usage: --bundle NEW_OUTPUT SOURCE_DIR HOME_RESULT_DIGEST SOURCE_DIR HOME_RESULT_DIGEST ... [--package]");
        string destination = Path.GetFullPath(args[1]);
        Require(!Directory.Exists(destination) && !File.Exists(destination), "New bundle destination required");
        long remaining = 256L << 20;
        var projects = new List<Input>();
        var libraries = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        for (int i = 2; i < end; i += 2)
        {
            string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[i]));
            Require(!destination.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase),
                "Bundle cannot overwrite an approved input");
            var input = Capture(root, args[i+1], ref remaining);
            Require(!projects.Any(p => string.Equals(p.Project, input.Project, StringComparison.OrdinalIgnoreCase)),
                "Select one approved revision per ProjectPack");
            foreach (var (path, data) in Managed(input.Files))
                Require(libraries.TryAdd(path, data) || libraries[path].AsSpan().SequenceEqual(data),
                    "Conflicting managed assembly. Rebuild with identical dependencies.");
            projects.Add(input);
        }

        var settings = new ExportSettings("org.confectory.bundled", "Confectory", "0.1", 1, "apk");
        string templates = Path.Combine(AppContext.BaseDirectory,"templates");
        string template = File.ReadAllText(Path.Combine(templates,"App.csproj.template"));
        string defaults = new ExportSettings("org.confectory.checkpoint","Confectory BaseUI","0.1",1,"apk").Apply(template);
        foreach (var input in projects)
        {
            // Never evaluate the project's MSBuild file, targets, or extra directory contents.
            string original = Encoding.UTF8.GetString(input.Files["Confectory.Android.csproj"]);
            Require(original.StartsWith(defaults[..defaults.IndexOf("</Project>", StringComparison.Ordinal)],StringComparison.Ordinal),
                "Bundling currently requires the standard Home Android APK profile");
        }

        string stage = destination + ".staging-" + Guid.NewGuid().ToString("N");
        try
        {
            Directory.CreateDirectory(stage);
            foreach (var (path, data) in libraries)
            {
                Directory.CreateDirectory(Path.Combine(stage,"Managed"));
                File.WriteAllBytes(Path.Combine(stage,path),data);
            }
            var references = new StringBuilder();
            foreach (var name in libraries.Keys)
                references.AppendLine($"<Reference Include=\"{Path.GetFileNameWithoutExtension(name)}\"><HintPath>{name}</HintPath></Reference>");
            var catalog = new StringBuilder("namespace Confectory.Android;\ninternal static class BundledProjects\n{\n");
            var activities = new StringBuilder("namespace Confectory.Android;\n");
            var items = new List<string>();
            var calls = new List<string>();
            var routes = new List<string>();
            for (int i = 0; i < projects.Count; i++)
            {
                var p = projects[i];
                string id = "P"+i;
                string directory = Path.Combine(stage,"Projects",id);
                Directory.CreateDirectory(directory);
                foreach (string file in new[]{"Generated/Bindings.cs","Generated/PackEntry.cs","public-linkage.json"})
                    File.WriteAllBytes(Path.Combine(directory,Path.GetFileName(file)),p.Files[file]);
                foreach(var (path,bytes) in p.Files.Where(pair=>AndroidLinkedAssets.PathAllowed(pair.Key)))
                {
                    string file=Path.Combine(directory,path);
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllBytes(file,bytes);
                }
                // Each binding graph gets its own statically referenced assembly and linkage resource.
                string refs = string.Join("\n",Managed(p.Files).Select(x =>
                    $"<Reference Include=\"{Path.GetFileNameWithoutExtension(x.Key)}\"><HintPath>../../{x.Key}</HintPath></Reference>"));
                File.WriteAllText(Path.Combine(directory,id+".csproj"),$$"""
                    <Project Sdk="Microsoft.NET.Sdk">
                      <PropertyGroup>
                        <TargetFramework>net10.0</TargetFramework>
                        <ImplicitUsings>enable</ImplicitUsings>
                        <Nullable>enable</Nullable>
                        <AssemblyName>Confectory.Project.{{id}}</AssemblyName>
                        <!-- The APK host alone selects the Android runtime. -->
                        <RuntimeIdentifiers />
                      </PropertyGroup>
                      <ItemGroup>
                        <EmbeddedResource Include="public-linkage.json" LogicalName="public-linkage.json" />
                        {{p.Resources}}
                        {{refs}}
                      </ItemGroup>
                    </Project>
                    """);
                File.WriteAllText(Path.Combine(directory,"Entry.cs"),$$"""
                    namespace Confectory.Bundled;
                    public static class {{id}}
                    {
                        public static int Run()
                        {
                            var entry = typeof({{id}}).Assembly;
                            System.Reflection.Assembly.SetEntryAssembly(entry);
                            if (System.Reflection.Assembly.GetEntryAssembly() != entry)
                                throw new InvalidOperationException("ProjectPack linkage unavailable");
                            return global::Confectory.Android.PackEntry.Run();
                        }
                    }
                    """);
                references.AppendLine($"<ProjectReference Include=\"Projects/{id}/{id}.csproj\" />");
                items.Add($"new Project(\"{p.Project}\", \"{p.Entry}\", {p.Revision}L, \"{p.Digest}\")");
                calls.Add($"{i} => global::Confectory.Bundled.{id}.Run(),");
                routes.Add($"{i} => typeof({id}Activity),");
                activities.AppendLine($$"""
                    [global::Android.App.Activity(Exported=false, Process=":project{{i}}", LaunchMode=global::Android.Content.PM.LaunchMode.SingleTop)]
                    public sealed class {{id}}Activity : ProjectActivity { protected override int Slot => {{i}}; }
                    """);
            }
            catalog.AppendLine($$"""
                internal sealed record Project(string Id, string Entry, long Revision, string Digest);
                private static readonly Project[] Items = [{{string.Join(",\n",items)}}];
                internal static int Count => Items.Length;
                internal static Project Get(int slot) => Items[slot];
                internal static int Run(int slot) => slot switch
                {
                    {{string.Join("\n", calls)}}
                    _ => throw new ArgumentOutOfRangeException(nameof(slot))
                };
                #if ANDROID
                internal static Type Activity(int slot) => slot switch
                {
                    {{string.Join("\n", routes)}}
                    _ => throw new ArgumentOutOfRangeException(nameof(slot))
                };
                #endif
                }
                """);
            File.WriteAllText(Path.Combine(stage,"Catalog.cs"),catalog.ToString());
            File.WriteAllText(Path.Combine(stage,"Activities.cs"),activities.ToString());
            foreach (string name in new[]{"GenericActivity.cs","BundledLauncher.cs","AndroidDocumentImport.cs","NativeFieldHost.cs","MetadataAuthoring.cs"})
                File.Copy(Path.Combine(templates,name),Path.Combine(stage,name));
            foreach (string name in new[]{"AndroidManifest.xml","bundle-config.json","Resources/values/NativeFieldStyle.xml"})
            {
                string path = Path.Combine(stage,name);
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                var data=projects[0].Files[name];
                Require(projects.All(p=>p.Files[name].AsSpan().SequenceEqual(data)), "Android platform profiles differ");
                File.WriteAllBytes(path,data);
            }
            string app = settings.Apply(template).Replace("</Project>",$$"""
                <PropertyGroup>
                 <DefineConstants>$(DefineConstants);CONFECTORY_BUNDLE</DefineConstants>
                 <ShouldUnsetParentConfigurationAndPlatform>false</ShouldUnsetParentConfigurationAndPlatform>
                </PropertyGroup>
                <!-- The unsigned Package target uses IDE mode, which normally expects the
                     IDE to have built project references before resolving them. -->
                <Target Name="BuildBundledEntries" BeforeTargets="ResolveProjectReferences"
                        Condition="'$(BuildingInsideVisualStudio)' == 'true' and '$(DesignTimeBuild)' != 'true'">
                 <MSBuild Projects="@(ProjectReference)" Targets="Build" Properties="Configuration=$(Configuration)"
                          RemoveProperties="BuildingInsideVisualStudio;RuntimeIdentifiers;RuntimeIdentifier" />
                </Target>
                <ItemGroup>
                 <Compile Remove="Projects/**/*.cs" />
                 {{references}}
                </ItemGroup>
                </Project>
                """,StringComparison.Ordinal);
            File.WriteAllText(Path.Combine(stage,"Confectory.Android.csproj"),app);
            File.WriteAllText(Path.Combine(stage,"bundle-projects.json"),JsonSerializer.Serialize(
                projects.Select((p,i)=>new {slot=i,project=p.Project,entry=p.Entry,revision=p.Revision,resourceRevision=p.ResourceRevision,digest=p.Digest}), JsonData.Options));
            Directory.Move(stage,destination);
        }
        finally { if(Directory.Exists(stage)) Directory.Delete(stage,true); }
        if (package) return UnsignedPackage.Build(destination, settings);
        Console.WriteLine(JsonSerializer.Serialize(new { output=destination,projects=projects.Count,apkProduced=false }));
        return 0;
    }
}
