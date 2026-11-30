using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

sealed class TrustedProject
{
    const string ObjectFile = "item0.celem";
    const string Entry = "Probe.Library::Evaluate";
    const string ResourcePrefix = "LocalWebProbe.TrustedSample.";
    static readonly string[] Files =
    [
        "project.cproj", "public.celem", ObjectFile, "library/pack.cpack",
        "library/tool.celem", "library/evaluate.celem", "library/evaluate-body.celem", "library/evaluate.csbody"
    ];

    readonly Dictionary<string, byte[]> approved = Files.ToDictionary(path => path, Embedded);
    readonly string root;
    public string Manifest => Path.Combine(root, "project.cproj");

    public TrustedProject(string directory)
    {
        root = Path.GetFullPath(directory);
        if (!OperatingSystem.IsLinux() || PackPaths.Resolve(root) != root)
            throw new IOException("An unlinked Linux copy of TrustedSample is required");
        string marker = Path.Combine(root, ".confectory-web-disposable");
        if (!File.Exists(marker) || PackPaths.Resolve(marker) != marker)
            throw new IOException("Mark the disposable sample copy with .confectory-web-disposable");
        Verify(ReadCount());
    }

    static byte[] Embedded(string path)
    {
        using Stream source = typeof(TrustedProject).Assembly.GetManifestResourceStream(
            ResourcePrefix + path.Replace('/', '.')) ?? throw new InvalidOperationException("Missing embedded sample file");
        using var bytes = new MemoryStream();
        source.CopyTo(bytes);
        return bytes.ToArray();
    }

    byte[] ExpectedObject(int count) => Encoding.UTF8.GetBytes(
        Encoding.UTF8.GetString(approved[ObjectFile]).Replace("Count = 7;",
            $"Count = {count.ToString(CultureInfo.InvariantCulture)};", StringComparison.Ordinal));

    byte[] Read(string path)
    {
        string selected = Path.Combine(root, path);
        if (PackPaths.Resolve(selected) != selected || new FileInfo(selected).Length > 4096)
            throw new IOException("Sample input must be an unlinked, small file");
        return File.ReadAllBytes(selected);
    }

    int ReadCount()
    {
        string text = Encoding.UTF8.GetString(Read(ObjectFile));
        const string marker = "Count = ";
        int start = text.IndexOf(marker, StringComparison.Ordinal);
        if (start < 0) throw new IOException("Sample count missing");
        start += marker.Length;
        int end = text.IndexOf(';', start);
        if (end < 0 || !int.TryParse(text.AsSpan(start, end - start),
            NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int count))
            throw new IOException("Sample count must be an integer");
        return count;
    }

    public void Verify(int count)
    {
        foreach (string path in Files)
        {
            byte[] expected = path == ObjectFile ? ExpectedObject(count) : approved[path];
            if (!Read(path).AsSpan().SequenceEqual(expected))
                throw new IOException($"Sample source differs from the approved snapshot ({path})");
        }
    }

    public IResult Run(string revision, int count)
    {
        // Only embedded approved declarations and body reach the compiler.
        // The single dynamic input is the confirmed integer.
        DirectoryInfo? run = null;
        try
        {
            run = Directory.CreateTempSubdirectory("confectory-web-run-");
            string source = Path.Combine(run.FullName, "source");
            foreach (string path in Files)
            {
                string destination = Path.Combine(source, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.WriteAllBytes(destination, path == ObjectFile ? ExpectedObject(count) : approved[path]);
            }
            using var workspace = new LegacyWorkspace(Path.Combine(source, "project.cproj"), Path.Combine(run.FullName, "build"));
            var compilation = workspace.CompileShared(Entry, "portable");
            if (!compilation.Success || compilation.Closure is null)
                return Results.Json(new { revision, error = "Compile failed", detail = compilation.Diagnostics }, statusCode: 422);
            var result = workspace.RunShared(compilation.Closure.Id, JsonSerializer.SerializeToElement(new[] { count }));
            return Results.Json(new { revision, count, value = result.Value });
        }
        catch (TargetInvocationException exception)
        {
            return Results.Json(new { revision, error = "Run failed", detail = exception.InnerException?.Message ?? exception.Message }, statusCode: 422);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException or BuildError)
        {
            return Results.Json(new { revision, error = "Compile/Run failed", detail = exception.Message }, statusCode: 422);
        }
        finally
        {
            run?.Delete(recursive: true);
        }
    }
}
