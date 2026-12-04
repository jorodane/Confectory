// Owned version-only executable fixture. No account, tools, network,
// content, settings discovery or model request.
if(args is not ["--version"])return 2;
string? home=Environment.GetEnvironmentVariable("CODEX_HOME");
if(home is null||home!=Environment.GetEnvironmentVariable("HOME")||home!=Environment.GetEnvironmentVariable("USERPROFILE")||
    !string.Equals(Path.GetFullPath(home),Path.Combine(Environment.CurrentDirectory,"empty-home"),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||!Directory.Exists(home)||
    Directory.EnumerateFileSystemEntries(home).Any())return 3;
Console.WriteLine("codex-cli 0.159.0-alpha.3");
return 0;
