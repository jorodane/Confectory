using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Confectory.Core;
using Confectory.Headless.Legacy;

sealed partial class TrustedProject
{
    const string ObjectFile = "item0.celem";
    const string Entry = "Probe.App::Evaluate";
    const string Implementation = "Probe.App::EvaluateBody";
    const string BodyFile = "evaluate.csbody";
    const string ResourcePrefix = "LocalWebProbe.TrustedSample.";
    static readonly string[] Files =
    [
        "project.cproj", "public.celem", ObjectFile, "library/pack.cpack",
        "library/tool.celem", "evaluate.celem", "evaluate-body.celem", BodyFile
    ];

    readonly Dictionary<string, byte[]> approved;
    public bool IsBlueprint { get; }
    readonly string root;
    (string Project, string Body, string Hash)? approval;

    public DirectBodySnapshot InspectBody() => DirectBodySave.Inspect(Manifest, Implementation, "common");

    public DirectBodySnapshot SaveBody(string text, string revision)
    {
        var result = DirectBodySave.Save(Manifest, Implementation, "common", text, revision);
        if (result.Changed) approval = null;
        return result.Body;
    }

    bool Original(DirectBodySnapshot body) =>
        Encoding.UTF8.GetBytes(body.Text).AsSpan().SequenceEqual(approved[BodyFile]) && !body.HasBom;

    public bool Approve(string project, string revision, string hash)
    {
        if (IsBlueprint)
        {
            var node = InspectNode();
            if (node.Text is not ("return checked(value * 3);" or "return + ;") ||
                node.Revision != revision || node.RecordHash != hash)
                return false;
            approval = (project, revision, hash);
            return true;
        }
        var body = InspectBody();
        // These two exact snippets exercise changed output and compiler diagnostics.
        if (body.HasBom || body.Text is not ("return count * 3;\n" or "return ;\n") ||
            body.Revision != revision || body.BodyHash != hash)
            return false;
        approval = (project, revision, hash);
        return true;
    }

    public bool CanRun(string project, DirectBodySnapshot body) =>
        Original(body) || approval == (project, body.Revision, body.BodyHash);
    public string Manifest => Path.Combine(root, "project.cproj");

    public TrustedProject(string directory, bool blueprint = false)
    {
        IsBlueprint = blueprint;
        approved = blueprint ? BlueprintFiles() : Files.ToDictionary(path => path, Embedded);
        root = Path.GetFullPath(directory);
        if (!OperatingSystem.IsLinux() || PackPaths.Resolve(root) != root)
            throw new IOException("An unlinked Linux copy of TrustedSample is required");
        string marker = Path.Combine(root, ".confectory-web-disposable");
        if (!File.Exists(marker) || PackPaths.Resolve(marker) != marker)
            throw new IOException("Mark the disposable sample copy with .confectory-web-disposable");
        Verify(ReadCount());
    }

    static byte[] Embedded(string path) => Resource(ResourcePrefix + path.Replace('/', '.'));

    static byte[] Resource(string name)
    {
        using Stream source = typeof(TrustedProject).Assembly.GetManifestResourceStream(
            name) ?? throw new InvalidOperationException("Missing embedded sample file");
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
        foreach (string path in approved.Keys)
        {
            if (path is BodyFile or NodeFile) continue;
            byte[] expected = path == ObjectFile ? ExpectedObject(count) : approved[path];
            if (!Read(path).AsSpan().SequenceEqual(expected))
                throw new IOException($"Sample source differs from the approved snapshot ({path})");
        }
    }

    public IResult Run(string revision, int count, DirectBodySnapshot? body, DirectNodeSnapshot? node)
    {
        // The caller captured an approved body. All declarations are embedded.
        // The single dynamic invocation argument is the confirmed integer.
        string bodyRevision = IsBlueprint ? node!.Revision : body!.Revision;
        DirectoryInfo? run = null;
        try
        {
            run = Directory.CreateTempSubdirectory("confectory-web-run-");
            string source = Path.Combine(run.FullName, "source");
            foreach (string path in approved.Keys)
            {
                string destination = Path.Combine(source, path);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                byte[] bytes = path == BodyFile ? Encoding.UTF8.GetBytes(body!.Text) :
                    path == NodeFile ? NodeRecord(node!.Text) :
                    path == ObjectFile ? ExpectedObject(count) : approved[path];
                File.WriteAllBytes(destination, bytes);
            }
            if (IsBlueprint) InstallTarget(source);
            using var workspace = new LegacyWorkspace(Path.Combine(source, "project.cproj"), Path.Combine(run.FullName, "build"));
            var compilation = workspace.CompileShared(Entry, "portable");
            if (!compilation.Success || compilation.Closure is null)
                return Results.Json(new { revision, bodyRevision, error = "Compile failed", detail = compilation.Diagnostics }, statusCode: 422);
            bool enabled = count >= 0;
            var arguments = IsBlueprint ? new object[] { count, enabled } : new object[] { count };
            var result = workspace.RunShared(compilation.Closure.Id, JsonSerializer.SerializeToElement(arguments));
            return Results.Json(new { revision, bodyRevision, count, value = result.Value,
                graphRevision = IsBlueprint ? GraphRevision : null,
                branch = IsBlueprint ? (enabled ? "true" : "false") : null });
        }
        catch (TargetInvocationException exception)
        {
            return Results.Json(new { revision, bodyRevision, error = "Run failed", detail = exception.InnerException?.Message ?? exception.Message }, statusCode: 422);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException or BuildError)
        {
            return Results.Json(new { revision, bodyRevision, error = "Compile/Run failed", detail = exception.Message }, statusCode: 422);
        }
        finally
        {
            run?.Delete(recursive: true);
        }
    }
}
