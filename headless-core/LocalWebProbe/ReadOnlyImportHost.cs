using System.Net;
using System.Security.Cryptography;
using Confectory.Headless.Legacy;

[System.Runtime.Versioning.SupportedOSPlatform("linux")]
static class ReadOnlyImportHost
{
    public static async Task Run(string root, string file, int port)
    {
        if (!OperatingSystem.IsLinux()) throw new PlatformNotSupportedException("Read-only import is Linux-only");
        using var project = new ReadOnlyProjectImport(root, file);
        byte[] credential = RandomNumberGenerator.GetBytes(32);
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = [], ContentRootPath = AppContext.BaseDirectory
        });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(listener => listener.Listen(IPAddress.Loopback, port));
        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            var client = context.Connection.RemoteIpAddress;
            if (client is null || !IPAddress.IsLoopback(client) ||
                context.Request.Host.Host is not ("localhost" or "127.0.0.1"))
            {
                context.Response.StatusCode = 403;
                return;
            }
            context.Response.Headers.CacheControl = "no-store";
            await next();
        });
        object gate = new();
        IResult Read(HttpContext context, Func<IResult> projection)
        {
            string header = context.Request.Headers.Authorization.ToString();
            if (!header.StartsWith("Bearer ", StringComparison.Ordinal) || header.Length != 71 ||
                !CryptographicOperations.FixedTimeEquals(
                    System.Text.Encoding.ASCII.GetBytes(header[7..]),
                    System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(credential))))
                return Results.Unauthorized();
            lock (gate)
            {
                try { project.VerifyCurrent(); return projection(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"Import blocked: {error.Message}");
                    return Results.Conflict(new { error = "원본 또는 작업 복사본이 변경됐습니다. 운영자가 다시 가져와야 합니다." });
                }
            }
        }

        app.MapGet("/", () => Results.File(Path.Combine(AppContext.BaseDirectory, "wwwroot", "import.html"), "text/html"));
        app.MapGet("/api/import", (HttpContext context) => Read(context, () => Results.Json(new
        {
            project.Name, project.Namespace, project.Schemas, project.ObjectIds
        })));
        app.MapGet("/api/import/object/{id}", (HttpContext context, string id) => Read(context, () =>
            project.ReadObject(id) is { } value ? Results.Json(value) : Results.NotFound()));
        Console.WriteLine("READY " + System.Text.Json.JsonSerializer.Serialize(new
        {
            port, token = Convert.ToHexString(credential)
        }));
        await app.RunAsync();
    }
}
