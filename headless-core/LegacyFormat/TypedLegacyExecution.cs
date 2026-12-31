using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Confectory.Core;
using NewCore = global::Confectory.Headless.Core;

namespace Confectory.Headless.Legacy;

public sealed record TypedLegacyArtifact(string Id, string Function, string Provider, string Target, string BodyTarget,
    string BodyHash, string Fingerprint, string AssemblyHash, string[] Parameters, string ReturnType);
public sealed record TypedLegacyCompilation(bool Success, string Diagnostics, TypedLegacyArtifact? Artifact, int CompilerInvocations);
public sealed record TypedLegacyResult(string ArtifactId, JsonElement Value);

public sealed partial class LegacyWorkspace
{
    // Separate from the original long-only ABI; artifacts from either API remain usable.
    public TypedLegacyCompilation CompileTyped(string function, string provider, string target)
    {
        lock (gate)
        {
            var read = Read();
            var registry = read.Registry!;
            string source = registry.Project.Namespace + "::<project>";
            if (!registry.Project.Targets.TryGetValue(target, out var targetReference))
                throw new InvalidOperationException("Target is not declared by the source ProjectPack");
            _ = registry.Get(targetReference.Id, "buildtarget", source, targetReference.Loc);
            var fn = registry.Get(function, "function", source);
            var impl = registry.Get(provider, "implementation", source);
            _ = registry.Implementation(function, provider, source, impl.Loc);
            if (fn.Provides.TryGetValue(function, out var binding) && binding.Id != provider)
                throw new InvalidOperationException("Explicit provider differs from declared provider");
            if (!Direct(fn) || !Direct(impl) || fn.Provides.Keys.Any(id => id != function) || impl.Provides.Count != 0)
                throw new InvalidOperationException("Unsupported legacy function semantics: direct synchronous body without imports, inheritance, structural bindings or metadata required");
            var signature = impl.Signature!;
            if (signature.Args.Any(p => p.Mode is not null) || signature.Args.Count > 32)
                throw new InvalidOperationException("Unsupported parameter mode or count");
            string bodyTarget = impl.Bodies.ContainsKey(target) ? target : "common";
            if (!impl.Bodies.TryGetValue(bodyTarget, out var body) || body.SourceKind != "csharp")
                throw new InvalidOperationException("Selected C# body required");
            string bodyPath = PackPaths.Owned(Path.GetDirectoryName(registry.Paths[PackPaths.Namespace(body.Origin)])!, body.Path, body.Loc);
            byte[] bodyBytes = read.Read(bodyPath);
            var sources = new Dictionary<string,string>(StringComparer.Ordinal);
            var definitions = new Dictionary<string,InformationStructs.Definition>(StringComparer.Ordinal);
            foreach (string type in signature.Args.Select(p => p.Type).Append(signature.Return).Distinct(StringComparer.Ordinal))
            {
                if (Primitive(type) || type == "void" && signature.Return == type) continue;
                if (type.EndsWith("[]", StringComparison.Ordinal) || !InformationStructs.IsType(type) || InformationReferences.IsType(type))
                    throw new InvalidOperationException("Unsupported typed legacy contract: " + type);
                foreach (string origin in new[] { fn.Id, impl.Id })
                {
                    var closure = InformationStructs.ResolveAll(registry, type, origin);
                    if (closure.Any(definition => definition.Kind is not ("schema" or "enum") ||
                        definition.PublicContracts?.Count > 0 ||
                        definition.Fields.Any(f => !Primitive(f.Type) &&
                            !closure.Any(child => child.ClrType == f.Type && child.Kind is "schema" or "enum"))))
                        throw new InvalidOperationException("Only closed primitive/compound information values and kind enums are supported; not live references, arrays or functions");
                    foreach(var definition in closure)definitions[definition.ClrType]=definition;
                }
            }
            foreach (var definition in definitions.Values)
                sources.Add(Generation.Symbol(definition.Id) + ".cs", definition.Source);
            string parameters = string.Join(", ", signature.Args.Select(p => p.Type + " @" + p.Name));
            string mapping = JsonSerializer.Serialize(ActionLocation(body.Origin,body.Path,bodyPath));
            sources.Add("Body.cs", $$"""
                using System;
                public static class TypedLegacyEntry
                {
                    public static {{signature.Return}} Invoke({{parameters}})
                    {
                #line 1 {{mapping}}
                {{LegacyRead.Decode(bodyBytes)}}
                #line default
                    }
                }
                """);
            var compiler = new NewCore.RoslynCompiler();
            string fingerprint = compiler.Fingerprint();
            string bodyHash = JsonData.HashBytes(bodyBytes);
            string id = JsonData.Digest(new { profile = "legacy-typed-v1", function, provider, target, bodyTarget, fingerprint, bodyHash,
                sources = sources.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray() });
            string directory = TypedDirectory();
            string path = Path.Combine(directory, id + ".dll");
            RequireUnlinked(path);
            read.VerifySources();
            if (state.TypedArtifacts.TryGetValue(id, out var prior) && File.Exists(path) &&
                JsonData.HashBytes(File.ReadAllBytes(path)) == prior.AssemblyHash)
                return new(true, "", prior, 0);
            var result = PrivateUnits?.Lookup(id) is {} priorBytes
                ? new NewCore.RoslynCompiler.Output(true,"",fingerprint,priorBytes)
                : compiler.CompileLibrary(sources, "TypedLegacy", [], directory, fingerprint,PrivateUnits?.Local);
            compiler.VerifyBatch(fingerprint);
            if (!result.Success) return new(false, result.Diagnostics, null, compiler.Invocations);
            read.VerifySources();
            var bytes = result.Assembly!;
            PrivateUnits?.Record(id,bytes);
            var receipt = new TypedLegacyArtifact(id, function, provider, target, bodyTarget, bodyHash, fingerprint,
                JsonData.HashBytes(bytes), signature.Args.Select(p => p.Type).ToArray(), signature.Return);
            // The immutable receipt is published only after the full explicit compile succeeds.
            string temp = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { stream.Write(bytes); stream.Flush(true); }
                File.Move(temp, path, overwrite: true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
            var next = Clone();
            next.TypedArtifacts[id] = receipt;
            Persist(next);
            return new(true, result.Diagnostics, receipt, compiler.Invocations);
        }
    }

    private static bool Direct(Element e) => e.Signature is not null && e.Parent is null &&
        e.Modules.Count == 0 && e.Includes.Count == 0 && e.Uses.Count == 0 && e.Contains.Count == 0 &&
        e.Values.Count == 0 && e.Imports.Count == 0 && e.Requires.Count == 0 && e.Defaults.Count == 0;
    private static bool Primitive(string name) => name is "bool" or "int" or "long" or "float" or "double" or "string";

    private string TypedDirectory()
    {
        string directory = Path.Combine(root, "typed-execution");
        RequireUnlinked(directory);
        Directory.CreateDirectory(directory);
        return directory;
    }

    public TypedLegacyResult RunTyped(string artifactId,JsonElement arguments)=>RunTyped(artifactId,arguments,null);

    public TypedLegacyResult RunTyped(string artifactId, JsonElement arguments,TypedLegacyArtifact? expected)
    {
        lock (gate)
        {
            _ = Read();
            if (!state.TypedArtifacts.TryGetValue(artifactId, out var receipt) || artifactId.Length != 64 ||
                artifactId.Any(c => !char.IsAsciiHexDigit(c)))
                throw new InvalidOperationException("Explicit successful typed compilation receipt required");
            if(expected is not null&&JsonData.Digest(expected)!=JsonData.Digest(receipt))throw new InvalidDataException("Exact approved typed artifact receipt differs");
            if (arguments.ValueKind != JsonValueKind.Array || arguments.GetArrayLength() != receipt.Parameters.Length)
                throw new ArgumentException("Exact positional JSON argument array required");
            string path = Path.Combine(TypedDirectory(), artifactId + ".dll");
            RequireUnlinked(path);
            byte[] bytes = File.ReadAllBytes(path);
            if (JsonData.HashBytes(bytes) != receipt.AssemblyHash) throw new InvalidDataException("Artifact integrity failure");
            return InvokeTyped(receipt, bytes, arguments);
        }
    }

    private static TypedLegacyResult InvokeTyped(TypedLegacyArtifact receipt, byte[] bytes, JsonElement args)
    {
        var context = new AssemblyLoadContext("TypedLegacy", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            var assembly = context.LoadFromStream(stream);
            var method = assembly.GetType("TypedLegacyEntry", throwOnError: true)!.GetMethod("Invoke", BindingFlags.Public | BindingFlags.Static)!;
            var types = method.GetParameters().Select(p => p.ParameterType).ToArray();
            if (!types.Select(TypeName).SequenceEqual(receipt.Parameters) || TypeName(method.ReturnType) != receipt.ReturnType)
                throw new InvalidDataException("Artifact signature mismatch");
            var values = types.Select((type, index) => DecodeArgument(type, args[index])).ToArray();
            object? result = method.Invoke(null, values);
            return new(receipt.Id, EncodeResult(method.ReturnType, result));
        }
        finally { context.Unload(); }
    }

    private static string TypeName(Type t) => t == typeof(bool) ? "bool" : t == typeof(int) ? "int" :
        t == typeof(long) ? "long" : t == typeof(float) ? "float" : t == typeof(double) ? "double" :
        t == typeof(string) ? "string" : t == typeof(void) ? "void" : t.FullName!;

    private static object DecodeArgument(Type type, JsonElement value)
    {
        if (type == typeof(bool)) return value.GetBoolean();
        if (type == typeof(int)) return value.GetInt32();
        if (type == typeof(long)) return value.GetInt64();
        if (type == typeof(float)) { float n = value.GetSingle(); return float.IsFinite(n) ? n : throw new ArgumentException("Finite float required"); }
        if (type == typeof(double)) { double n = value.GetDouble(); return double.IsFinite(n) ? n : throw new ArgumentException("Finite double required"); }
        if (type == typeof(string)) return value.GetString() ?? throw new ArgumentException("Non-null string required");
        if (type.IsEnum)
            return type.Assembly.GetType(type.FullName + "Ids", true)!.GetMethod("FromId")!.Invoke(null,
                [value.GetString() ?? throw new ArgumentException("Enum member ID required")])!;
        if (!type.IsValueType || value.ValueKind != JsonValueKind.Object) throw new ArgumentException("Information object required");
        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
        var properties = value.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal);
        if (fields.Length != properties.Count || fields.Any(f => !properties.ContainsKey(f.Name)))
            throw new ArgumentException("Exact information field names required");
        object boxed = Activator.CreateInstance(type)!;
        foreach (var f in fields) f.SetValue(boxed, DecodeArgument(f.FieldType, properties[f.Name]));
        return boxed;
    }

    private static JsonElement EncodeResult(Type type, object? result)
    {
        if (type == typeof(void)) return JsonSerializer.SerializeToElement<object?>(null);
        if (result is null) throw new InvalidDataException("Unexpected null result");
        if (Primitive(TypeName(type))) return type == typeof(string) ? JsonSerializer.SerializeToElement((string)result) :
            JsonSerializer.SerializeToElement(result, type);
        if (type.IsEnum)
            return JsonSerializer.SerializeToElement((string)type.Assembly.GetType(type.FullName + "Ids", true)!.GetMethod("ToId")!.Invoke(null, [result])!);
        var fields = type.GetFields(BindingFlags.Instance | BindingFlags.Public);
        return JsonSerializer.SerializeToElement(fields.ToDictionary(f => f.Name, f => EncodeResult(f.FieldType, f.GetValue(result)), StringComparer.Ordinal));
    }
}
