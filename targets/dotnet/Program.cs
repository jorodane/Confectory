using System.Diagnostics;
using static DotNetToolEnvironment;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Compiler and packaging decisions belong to this target pack. The core only
// exchanges protocol-1 JSON requests with this executable.
try
{
    if(args is ["--compile-session"])
    {
        Console.InputEncoding=Console.OutputEncoding=new UTF8Encoding(false);
        Target.Session=true;
        while(Console.ReadLine() is {} line)
        {
            var item=JsonNode.Parse(line)?.AsObject()??throw new InvalidDataException("Expected compile request");
            if(item["operation"]?.ToString() is not ("compile-contract" or "compile-pack" or "fingerprint"))throw new InvalidOperationException("Expected library compilation or identity check");
            Console.WriteLine(Target.Run(item).ToJsonString());
        }
        return 0;
    }
    var request = JsonNode.Parse(Console.In.ReadToEnd())?.AsObject() ?? throw new InvalidOperationException("Expected a JSON request");
    Console.WriteLine(Target.Run(request).ToJsonString()); return 0;
}
catch (Exception ex)
{
    Console.WriteLine(JsonSerializer.Serialize(new { protocol = 1, ok = false, error = ex.Message })); return 1;
}

internal static class Target
{
    private const string FixedLayout = "dotnet-fixed-application-v1";
    private static string Required(JsonObject request, string key) => request[key]?.GetValue<string>() ?? throw new InvalidOperationException($"Missing {key}");
    private static string[] Strings(JsonObject request, string key) => request[key]?.AsArray().Select(x => x!.GetValue<string>()).ToArray() ?? [];
    public static JsonObject Run(JsonObject request)
    {
        if (request["protocol"]?.GetValue<int>() != 1) throw new InvalidOperationException("Unsupported target-tool protocol");
        var sdk = FindSdk(); string operation = Required(request, "operation"), mode = request["options"]?["mode"]?.GetValue<string>() ?? "portable";
        if (operation == "fingerprint")
        {
            var toolchain=Stamp(sdk);
            var identity = new
            {
                toolchain, options = request["options"], flags = "C#12/deterministic/nullable/warnings-as-errors", host = mode == "linux" ? Environment.OSVersion.Platform.ToString() : "portable"
            };
            string fingerprint = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(identity))).ToLowerInvariant();
            return JsonSerializer.SerializeToNode(new { protocol = 1, ok = true, fingerprint, toolchain, compileSession="json-lines-v1", fingerprintSession="fresh-v1", sdk = Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(sdk.Compiler)))), framework = "net10.0", blueprintProfile = "sync-acyclic-v1", blueprintProfiles = new[]{"sync-acyclic-v1","sync-acyclic-implicit-v1","sync-acyclic-implicit-out-v1","sync-acyclic-locals-v1","sync-acyclic-ref-nodes-v1","sync-acyclic-ref-v1","sync-acyclic-alias-locals-v1","sync-acyclic-nested-v1","sync-acyclic-property-v1","sync-acyclic-methods-v1","sync-acyclic-switch-v1","sync-acyclic-property-set-v1","sync-acyclic-property-ref-v1","async-acyclic-switch-v1","frame-dispatch-v1"}, compiler = sdk.Compiler, mode, dotnet = sdk.DotNet, fixedLayout = FixedLayout, linkReuse = "dotnet-relocatable-v1" })!.AsObject();
        }
        if (operation is not ("compile-contract" or "compile-pack" or "link")) throw new InvalidOperationException($"Unknown tool operation {operation}");
        return Compile(request, sdk, mode);
    }
    internal static bool Session;
    private static Dictionary<string,PortableExecutableReference>? framework;
    // Same generated response, language, diagnostics and refout contract as
    // the CLI. Only immutable SDK references live across requests. Project
    // references and syntax trees are local to each library compilation.
    private static void CompileLibrary(Sdk sdk,string responsePath,string assembly,string reference)
    {
        var parsed=CSharpCommandLineParser.Default.Parse(new[]{"@"+responsePath},Environment.CurrentDirectory,null,null);
        if(parsed.Errors.Any(e=>e.Severity==DiagnosticSeverity.Error)||parsed.CompilationOptions.OutputKind!=OutputKind.DynamicallyLinkedLibrary||
            parsed.OutputRefFilePath!=reference||parsed.OutputFileName!=Path.GetFileName(assembly))
            throw new InvalidDataException("Invalid compiler response: "+string.Join("\n",parsed.Errors));
        framework??=sdk.Framework.ToDictionary(p=>p,p=>MetadataReference.CreateFromFile(p),StringComparer.Ordinal);
        var refs=parsed.MetadataReferences.Select(r=>framework.TryGetValue(r.Reference,out var shared)
            ?shared:MetadataReference.CreateFromFile(r.Reference,r.Properties));
        var trees=parsed.SourceFiles.Select(f=>CSharpSyntaxTree.ParseText(File.ReadAllText(f.Path),parsed.ParseOptions,f.Path,Encoding.UTF8));
        var library=CSharpCompilation.Create(parsed.CompilationName,trees,refs,parsed.CompilationOptions);
        using var output=new FileStream(assembly,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        using var metadata=new FileStream(reference,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        var emitted=library.Emit(output,metadataPEStream:metadata,options:parsed.EmitOptions.WithIncludePrivateMembers(false));
        if(!emitted.Success)throw new InvalidOperationException(string.Join("\n",emitted.Diagnostics.Where(e=>e.Severity==DiagnosticSeverity.Error)));
    }
    private static JsonObject Compile(JsonObject request, Sdk sdk, string mode)
    {
        if(request["blueprintNodes"] is JsonArray nodes)
        foreach(var node in nodes)
        {
            string id=node!["id"]!.GetValue<string>(), body=node["source"]!.GetValue<string>(), subject=node["marker"]?.GetValue<string>()??"node:"+id;
            var block=SyntaxFactory.ParseStatement("{\n"+body+"\n}", options:new CSharpParseOptions(LanguageVersion.CSharp12), consumeFullText:true);
            if(block is not BlockSyntax || block.ContainsDiagnostics)
            {
                string details=string.Join("\n",block.GetDiagnostics().Select(d=>{var at=d.Location.GetLineSpan().StartLinePosition;return subject+"("+Math.Max(1,at.Line)+","+(at.Character+1)+"): "+d.Id+": "+d.GetMessage();}));
                throw new InvalidOperationException(subject+": NODE_SYNTAX: one complete node function body required\n"+details);
            }
            if(node["preserveImplementationContext"]?.GetValue<bool>()!=true && block.DescendantTokens().Any(t=>t.IsKind(SyntaxKind.IdentifierToken)&&t.ValueText.StartsWith("__fg_",StringComparison.Ordinal))) throw new InvalidOperationException(subject+": NODE_RESERVED_NAME");
            if(node["preserveImplementationContext"]?.GetValue<bool>()!=true && block.DescendantTrivia(descendIntoTrivia:true).Any(t=>t.IsDirective&&(t.IsKind(SyntaxKind.LineDirectiveTrivia)||t.IsKind(SyntaxKind.PragmaChecksumDirectiveTrivia)))) throw new InvalidOperationException(subject+": NODE_MAPPING_DIRECTIVE");
            string helpers = node["helpers"]?.GetValue<string>() ?? "";
            if(helpers.Length > 0)
            {
                var unit = SyntaxFactory.ParseCompilationUnit("class __Check {\n"+helpers+"\n}", options:new CSharpParseOptions(LanguageVersion.CSharp12));
                if(unit.ContainsDiagnostics || unit.Members.Count!=1 || unit.Members[0] is not ClassDeclarationSyntax owner ||
                    owner.Identifier.ValueText!="__Check" ||
                    owner.Members.Any(member=>member is not MethodDeclarationSyntax method ||
                        !method.Modifiers.Any(SyntaxKind.StaticKeyword) || method.AttributeLists.Count>0 ||
                        method.Modifiers.Any(t=>!t.IsKind(SyntaxKind.StaticKeyword)&&!t.IsKind(SyntaxKind.PrivateKeyword)&&!t.IsKind(SyntaxKind.PublicKeyword)) ||
                        method.Body is null && method.ExpressionBody is null))
                    throw new InvalidOperationException(subject+"/helpers: NODE_HELPERS_STATIC_METHODS: only static method declarations with bodies are supported");
                if(unit.DescendantTokens().Any(t=>t.IsKind(SyntaxKind.IdentifierToken)&&t.ValueText.StartsWith("__fg_",StringComparison.Ordinal))) throw new InvalidOperationException(subject+"/helpers: NODE_RESERVED_NAME");
                if(unit.DescendantTrivia(descendIntoTrivia:true).Any(t=>t.IsDirective)) throw new InvalidOperationException(subject+"/helpers: NODE_MAPPING_DIRECTIVE");
            }
        }
        string output = Path.GetFullPath(Required(request, "output")); Directory.CreateDirectory(output);
        string name = Required(request, "name"), assembly = Path.Combine(output, name + ".dll"), reference = Path.Combine(output, name + ".ref.dll");
        bool final = Required(request, "operation") == "link";
        string[] references = Strings(request, "references");
        var compilerArguments = new List<string> { "-nologo", "-nostdlib+", "-langversion:12", "-deterministic+", "-optimize+", "-nullable:enable", "-warnaserror+", final ? "-target:exe" : "-target:library", "-out:" + assembly };
        if (!final) compilerArguments.Add("-refout:" + reference);
        foreach (string path in sdk.Framework.Concat(references)) compilerArguments.Add("-reference:" + path);
        foreach (string source in Strings(request, "sources")) compilerArguments.Add(source);
        // A fixed link includes the exact public object data inside the app as
        // well as the usual public sidecar. Keep the original modular ABI.
        bool bake = request["fixedLayout"] is not null;
        string? resourceBase = null;
        if (bake)
        {
            if (!final || request["fixedLayout"]!.ToString() != FixedLayout || references.Length != 0)
                throw new InvalidOperationException("A fixed link requires all pack definitions as source");
            var catalog = request["resources"]!.AsArray().Single(r => r?["name"]?.ToString() == "public-linkage.json");
            string path = Path.GetFullPath(catalog!["path"]!.GetValue<string>());
            if (path != Path.Combine(output, "sources", "public-linkage.json"))
                throw new InvalidOperationException("Missing fixed catalog in the approved link input");
            // The hash-named link directory can exceed the Windows process
            // working-directory limit. Keep it out of CreateProcess. Roslyn
            // treats commas as resource delimiters even inside a quoted arg.
            string resource = path;
            if (path.Contains(','))
            {
                resource = Path.GetRelativePath(Environment.CurrentDirectory, path);
                if (resource.Contains(','))
                {
                    // A separate target pack can be outside the comma-bearing
                    // tree. Use only the necessary ancestor as the base.
                    int split = path.IndexOf(Path.DirectorySeparatorChar, path.LastIndexOf(','));
                    resourceBase = path[..split];
                    resource = path[(split + 1)..];
                }
                if (Path.GetFullPath(resource, resourceBase ?? Environment.CurrentDirectory) != path)
                    throw new InvalidOperationException("Fixed catalog resource path differs");
            }
            compilerArguments.Add("-resource:" + resource + ",public-linkage.json");
        }
        // Unlike the legacy public catalogue sidecar, this optional generated
        // read model is authenticated by being part of the linked application.
        // A path that cannot be represented in Roslyn's resource argument
        // merely retains the ordinary authoring fallback.
        if (final)
            foreach (var resource in request["resources"]?.AsArray() ?? [])
                if (resource?["name"]?.ToString() == "connection-preview-v1.json")
                {
                    string path = Path.GetFullPath(resource["path"]!.GetValue<string>());
                    if (!path.Contains(',')) compilerArguments.Add("-resource:" + path + ",connection-preview-v1.json");
                }
        // Provider JSON already travels on stdin. Roslyn's reference-heavy argv
        // previously exceeded Windows CreateProcess's command-line limit.
        // Keep -noconfig outside the response file (Roslyn ignores it inside).
        string responsePath = Path.Combine(output, ".csc-" + Guid.NewGuid().ToString("N") + ".rsp");
        string QuoteResponse(string argument)
        {
            if (argument.IndexOfAny(new[] { '\r', '\n', '\0', '"' }) >= 0 || argument.EndsWith("\\", StringComparison.Ordinal))
                throw new ArgumentException("Compiler argument contains unsupported quote/newline/trailing slash; no response-file injection allowed");
            return "\"" + argument + "\"";
        }
        int expandedCharacters = sdk.DotNet.Length + sdk.Compiler.Length + 16 + compilerArguments.Sum(argument => argument.Length + 3);
        int launchCharacters = sdk.DotNet.Length + sdk.Compiler.Length + responsePath.Length + 24;
        try
        {
            File.WriteAllLines(responsePath, compilerArguments.Select(QuoteResponse), new UTF8Encoding(false));
            if(Session)CompileLibrary(sdk,responsePath,assembly,reference);
            else
            {
            var start = new ProcessStartInfo(sdk.DotNet) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            if (resourceBase is not null) start.WorkingDirectory = resourceBase;
            start.ArgumentList.Add(sdk.Compiler); start.ArgumentList.Add("-noconfig"); start.ArgumentList.Add("@" + responsePath);
            using var compiler = Process.Start(start) ?? throw new IOException("Could not start C# compiler");
            var stdout = compiler.StandardOutput.ReadToEndAsync(); var stderr = compiler.StandardError.ReadToEndAsync();
            if (!compiler.WaitForExit(90_000)) { compiler.Kill(true); compiler.WaitForExit(); throw new TimeoutException("C# compilation exceeded 90s"); }
            string compilerOutput = stdout.GetAwaiter().GetResult(), compilerError = stderr.GetAwaiter().GetResult();
            if (compiler.ExitCode != 0) throw new InvalidOperationException(compilerOutput.Trim() + "\n" + compilerError.Trim());
            }
        }
        finally { if (File.Exists(responsePath)) File.Delete(responsePath); }
        var artifacts = new JsonObject();
        if (final) artifacts["application"] = assembly; else { artifacts["assembly"] = assembly; artifacts["reference"] = reference; }
        var result = new JsonObject { ["protocol"] = 1, ["ok"] = true, ["artifacts"] = artifacts, ["compilerTransport"] = new JsonObject { ["mode"] = "response-file", ["arguments"] = compilerArguments.Count, ["frameworkReferences"] = sdk.Framework.Length, ["projectReferences"] = references.Length, ["sources"] = Strings(request,"sources").Length, ["expandedCommandCharacters"] = expandedCharacters, ["launchCommandCharacters"] = launchCharacters, ["responseRemoved"] = !File.Exists(responsePath) } };
        if (bake) result["fixedLayout"] = FixedLayout;
        if (!final) return result;
        foreach (string dependency in references)
        {
            string destination = Path.Combine(output, Path.GetFileName(dependency));
            if (File.Exists(destination) && Hash(destination) != Hash(dependency)) throw new InvalidOperationException($"Conflicting package artifact {Path.GetFileName(dependency)}");
            File.Copy(dependency, destination, true);
        }
        string config = Path.Combine(output, name + ".runtimeconfig.json");
        File.WriteAllText(config, JsonSerializer.Serialize(new { runtimeOptions = new { tfm = "net10.0", framework = new { name = "Microsoft.NETCore.App", version = "10.0.0" }, rollForward = "LatestPatch" } }, new JsonSerializerOptions { WriteIndented = true }) + "\n", new UTF8Encoding(false));
        artifacts["runtimeconfig"] = config;
        foreach (var resource in request["resources"]?.AsArray() ?? [])
        {
            string source = resource!["path"]!.GetValue<string>(), resourceName = resource["name"]!.GetValue<string>(), destination = Path.Combine(output, resourceName);
            if (source != destination) File.Copy(source, destination, true);
            if (resourceName == "public-linkage.json") artifacts["publicCatalog"] = destination;
        }
        result["run"] = new JsonArray(sdk.DotNet, assembly);
        if (mode == "linux")
        {
            if (!OperatingSystem.IsLinux()) throw new InvalidOperationException("The Linux launcher profile requires a Linux build host in this first tool pack");
            string launcher = Path.Combine(output, "run");
            File.WriteAllText(launcher, "#!/bin/sh\nexec \"${CONFECTORY_DOTNET:-dotnet}\" \"$(dirname \"$0\")/Confectory.App.dll\" \"$@\"\n", new UTF8Encoding(false));
            File.SetUnixFileMode(launcher, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            artifacts["launcher"] = launcher; result["run"] = new JsonArray(launcher);
        }
        else if (mode != "portable") throw new InvalidOperationException($"Unsupported packaging mode {mode}");
        return result;
    }
}
