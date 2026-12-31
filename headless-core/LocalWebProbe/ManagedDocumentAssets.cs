using System.Reflection;

// Exact existing authored modules and the pinned PDF renderer. No
// arbitrary file route, remote fetch, or client-supplied source path.
internal static class ManagedDocumentAssets
{
    const string Prefix="ManagedDocument.";
    static readonly Assembly Assembly=typeof(ManagedDocumentAssets).Assembly;
    static readonly Dictionary<string,string> Files=Assembly.GetManifestResourceNames()
        .Where(n=>n.StartsWith(Prefix,StringComparison.Ordinal))
        .ToDictionary(n=>n[Prefix.Length..].Replace('\\','/'),StringComparer.Ordinal);
    internal static IResult Get(string? name)
    {
        if(name is null||!Files.TryGetValue(name,out var resource))return Results.NotFound();
        var stream=Assembly.GetManifestResourceStream(resource)??throw new InvalidOperationException("Missing embedded document module");
        string media=Path.GetExtension(name) switch {".js" or ".mjs"=>"text/javascript",".ttf"=>"font/ttf", ".txt"=>"text/plain",_=>"application/octet-stream"};
        return Results.Stream(stream,media);
    }
}
