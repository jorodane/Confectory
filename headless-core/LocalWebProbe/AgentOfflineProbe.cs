using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;
using Confectory.Headless.Legacy;

// Explicitly selected, host-approved executable only. No home/account
// discovery, login, credential retrieval, tool or model request.
// Noncooperating same-account processes are not isolated by these checks.
internal static class AgentOfflineProbe
{
    internal sealed record Installation(string Id,string Label,string Executable,string Sha256,string? FixtureMode=null);
    internal sealed record Result(string State,string Detail,string? Version=null,bool FixtureProtocol=false);
    sealed class CleanupUncertainException() : IOException("Owned offline process cleanup uncertain");
    static readonly HashSet<string> FixtureModes=new(["ready","mcp-enabled","unsupported-version","hang","bad-protocol"],StringComparer.Ordinal);
    static bool Hash(string? value)=>value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    static bool Unlinked(string path)
    {
        if(!Path.IsPathFullyQualified(path)||path.StartsWith("//",StringComparison.Ordinal)||path.StartsWith(@"\\",StringComparison.Ordinal))return false;
        var file=new FileInfo(path);
        if(!file.Exists||file.LinkTarget is not null||(file.Attributes&FileAttributes.ReparsePoint)!=0)return false;
        for(var parent=file.Directory;parent is not null;parent=parent.Parent)
            if(!parent.Exists||parent.LinkTarget is not null||(parent.Attributes&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal static void Validate(Installation item)
    {
        if(!AgentConnectionDeclarations.Identity(item.Id)||item.Label is not {Length:>0 and <=80}||item.Label.Any(char.IsControl)||
            item.Executable is not {Length:>0 and <=4096}||!Path.IsPathFullyQualified(item.Executable)||!Hash(item.Sha256))
            throw new InvalidDataException("Exact host installation identity required");
        string path=Path.GetFullPath(item.Executable);
        if(item.FixtureMode is { } mode)
        {
            if(!FixtureModes.Contains(mode)||!string.Equals(path,typeof(AgentOfflineProbe).Assembly.Location,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
                throw new InvalidDataException("Only fixed current host protocol fixture allowed");
        }
        else if(!string.Equals(Path.GetFileName(path),OperatingSystem.IsWindows()?"codex.exe":"codex",OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            throw new InvalidDataException("Explicit native Codex executable required");
    }
    static FileStream Open(Installation item)
    {
        if(!Unlinked(item.Executable))throw new IOException("Installation path unavailable");
        // Windows sharing denies cooperating replacement/writes while checked;
        // Linux exact bytes before/after are checked. Not a sandbox.
        var stream=new FileStream(item.Executable,FileMode.Open,FileAccess.Read,FileShare.Read);
        try
        {
            if(stream.Length is <=0 or >536870912||Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant()!=item.Sha256||!Unlinked(item.Executable))
                throw new IOException("Installation bytes changed");
            if(item.FixtureMode is null&&OperatingSystem.IsLinux()&&(File.GetUnixFileMode(item.Executable)&(UnixFileMode.UserExecute|UnixFileMode.GroupExecute|UnixFileMode.OtherExecute))==0)
                throw new IOException("Installation is not executable");
            return stream;
        }
        catch{stream.Dispose();throw;}
    }
    static async Task<string> ReadBounded(StreamReader reader,CancellationToken token,int max=4096,bool line=false)
    {
        var text=new StringBuilder();var buffer=new char[line?1:512];
        while(true)
        {
            int got=await reader.ReadAsync(buffer.AsMemory(),token);
            if(got==0)break;
            if(line&&buffer[0]=='\n')break;
            text.Append(buffer,0,got);
            if(text.Length>max)throw new InvalidDataException("Offline response exceeds bound");
        }
        return text.ToString().Trim();
    }
    static Process Start(Installation item,string work,string home,string action)
    {
        string dotnet=Processes.DotNet();
        string executable=item.FixtureMode is null?item.Executable:dotnet;
        var start=new ProcessStartInfo(executable){WorkingDirectory=work,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        if(item.FixtureMode is { } mode)
        {
            foreach(string arg in new[]{typeof(AgentOfflineProbe).Assembly.Location,"--agent-offline-fixture",mode,action})start.ArgumentList.Add(arg);
        }
        else
        {
            if(action!="--version")throw new InvalidOperationException("Real provider protocol is not authorized in this offline scope");
            start.ArgumentList.Add("--version");
        }
        string? systemRoot=OperatingSystem.IsWindows()?Environment.GetEnvironmentVariable("SystemRoot"):null;
        start.Environment.Clear();
        start.Environment["HOME"]=home;start.Environment["USERPROFILE"]=home;start.Environment["CODEX_HOME"]=home;
        start.Environment["TEMP"]=work;start.Environment["TMP"]=work;start.Environment["TMPDIR"]=work;start.Environment["DOTNET_CLI_HOME"]=home;
        if(systemRoot is not null)start.Environment["SystemRoot"]=systemRoot;
        start.Environment["DOTNET_ROOT"]=Path.GetDirectoryName(dotnet)!;
        return Process.Start(start)??throw new IOException("Owned offline check unavailable");
    }
    static async Task<T> Run<T>(Installation item,string work,string home,string action,Func<Process,CancellationToken,Task<T>> check,CancellationToken token)
    {
        using var process=Start(item,work,home,action);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(8));
        var ct=timeout.Token;
        var stderr=ReadBounded(process.StandardError,ct);
        try
        {
            T result=await check(process,ct);process.StandardInput.Close();
            await process.WaitForExitAsync(ct);
            _=await stderr; // never expose captured output
            if(process.ExitCode!=0)throw new InvalidDataException("Offline process refused");
            return result;
        }
        finally
        {
            if(!process.HasExited)
            {
                try
                {
                    try{process.Kill(entireProcessTree:true);}catch(InvalidOperationException) when(process.HasExited){}
                    await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                }
                catch(Exception error) when(error is InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                {if(!process.HasExited)throw new CleanupUncertainException();}
            }
            try{_=await stderr;}catch(Exception error) when(error is IOException or InvalidDataException or OperationCanceledException){}
        }
    }
    internal static async Task<Result> Check(Installation item,CancellationToken token)
    {
        // The profile never supplies a command, path, home or arguments.
        string work=Path.Combine(Path.GetTempPath(),"confectory-agent-offline-"+Guid.NewGuid().ToString("N"));
        TargetJournalDirectory? privateDirectory=null;bool cleanupUncertain=false;
        try
        {
            using var pinned=Open(item);
            privateDirectory=TargetJournalDirectory.Open(work,true);
            string home=Path.Combine(work,"empty-home");Directory.CreateDirectory(home);
            string version=await Run(item,work,home,"--version",async(process,ct)=>await ReadBounded(process.StandardOutput,ct),token);
            if(version!="codex-cli "+AgentConnectionDeclarations.SupportedCodexVersion)
                return new("unsupported-version","Installed version does not match the recorded supported profile");
            using(var current=Open(item)){}
            if(item.FixtureMode is null)
                return new("installation-compatible","Version only; account, model, app-server policy, MCP and live authorization are not checked",AgentConnectionDeclarations.SupportedCodexVersion);
            bool compatible=await Run(item,work,home,"protocol",async(process,ct)=>
            {
                async Task Send(object value){await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(value).AsMemory(),ct);await process.StandardInput.FlushAsync(ct);}
                async Task<JsonNode> Receive(int id)
                {
                    var doc=JsonNode.Parse(await ReadBounded(process.StandardOutput,ct,line:true))!;
                    if(doc["id"]?.GetValue<int>()!=id||doc["error"] is not null||doc["result"] is null)throw new InvalidDataException("Unexpected offline protocol response");
                    return doc["result"]!;
                }
                await Send(new{id=1,method="initialize",@params=new{clientInfo=new{name="confectory-offline-fixture",version="1"}}});
                var initialized=await Receive(1);
                bool versionMatches=initialized["userAgent"]?.ToString()=="codex-cli/"+AgentConnectionDeclarations.SupportedCodexVersion;
                await Send(new{method="initialized"});
                await Send(new{id=2,method="config/read",@params=new{includeLayers=false}});
                var config=(await Receive(2))["config"];
                return versionMatches&&config?["mcp_servers"] is JsonObject mcp&&mcp.Count==0&&config["plugins"] is JsonObject plugins&&plugins.Count==0;
            },token);
            using(var current=Open(item)){}
            return compatible?new("fixture-protocol-verified","Owned fixture only; no account, model turn, live tools or service",AgentConnectionDeclarations.SupportedCodexVersion,true):
                new("fixture-policy-refused","Fixture contains unsupported protocol or tool configuration");
        }
        catch(CleanupUncertainException){cleanupUncertain=true;return new("cleanup-uncertain","Owned process exit could not be proven; further checks refused");}
        catch(OperationCanceledException){return token.IsCancellationRequested?new("cancelled","Owned offline check cancelled"):new("timeout","Owned offline check timed out");}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException or System.ComponentModel.Win32Exception or BuildError or TimeoutException)
        {return new("refused","Installation evidence or bounded offline process unavailable");}
        finally
        {
            privateDirectory?.Dispose();
            if(!cleanupUncertain&&Directory.Exists(work))try{Directory.Delete(work,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    // Only the already-owned deterministic fixture may exercise the
    // synthetic device authorization exchange. No device URL/code, token,
    // account home or real provider process participates.
    internal static async Task<bool> AuthenticateFixture(Installation item,CancellationToken token)
    {
        if(item.FixtureMode!="ready")return false;
        string work=Path.Combine(Path.GetTempPath(),"confectory-agent-auth-"+Guid.NewGuid().ToString("N"));
        TargetJournalDirectory? directory=null;bool uncertain=false;
        try
        {
            using var pinned=Open(item);directory=TargetJournalDirectory.Open(work,true);
            string home=Path.Combine(work,"empty-home");Directory.CreateDirectory(home);
            bool accepted=await Run(item,work,home,"auth",async(process,ct)=>
            {
                async Task<JsonNode> Exchange(object request,int id)
                {
                    await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(),ct);
                    await process.StandardInput.FlushAsync(ct);
                    var reply=JsonNode.Parse(await ReadBounded(process.StandardOutput,ct,line:true))!;
                    if(reply["id"]?.GetValue<int>()!=id||reply["error"] is not null||reply["result"] is not { } result)
                        throw new InvalidDataException("Unexpected fixture auth reply");
                    return result;
                }
                var start=await Exchange(new{id=1,method="account/login/start",@params=new{type="fixture-device"}},1);
                if(start["state"]?.ToString()!="pending-fixture")return false;
                var login=await Exchange(new{id=2,method="fixture/device-consent",@params=new{approve=true}},2);
                if(login["state"]?.ToString()!="approved-fixture")return false;
                var account=await Exchange(new{id=3,method="account/read",@params=new{refreshToken=false}},3);
                return account["account"]?.ToString()=="owned-fixture-account"&&account["live"]?.GetValue<bool>()==false;
            },token);
            using(var current=Open(item)){}
            return accepted;
        }
        catch(CleanupUncertainException){uncertain=true;throw;}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or JsonException or System.ComponentModel.Win32Exception or OperationCanceledException or TimeoutException or BuildError){return false;}
        finally
        {
            directory?.Dispose();
            if(!uncertain&&Directory.Exists(work))try{Directory.Delete(work,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
    // Real process fixture with strict request sequence. Never accepts a
    // turn, account read, tool, project input, network destination or credential.
    internal static async Task Fixture(string mode,string action)
    {
        if(!FixtureModes.Contains(mode))throw new ArgumentException("Unknown owned fixture");
        if(action=="--version")
        {
            if(mode=="hang")await Task.Delay(TimeSpan.FromSeconds(30));
            Console.WriteLine("codex-cli "+(mode=="unsupported-version"?"0.0.1":AgentConnectionDeclarations.SupportedCodexVersion));return;
        }

        async Task<JsonNode> Next(string method)
        {
            var doc=JsonNode.Parse(await Console.In.ReadLineAsync()??"")!;
            if(doc["method"]?.ToString()!=method)throw new InvalidDataException("Unexpected offline method");
            return doc;
        }
        if(action=="auth"&&mode=="ready")
        {
            var begin=await Next("account/login/start");
            if(begin["params"]?["type"]?.ToString()!="fixture-device")throw new InvalidDataException("Only synthetic device exchange");
            Console.WriteLine(JsonSerializer.Serialize(new{id=begin["id"],result=new{state="pending-fixture"}}));
            var consent=await Next("fixture/device-consent");
            if(consent["params"]?["approve"]?.GetValue<bool>()!=true)throw new InvalidDataException("Fixture consent required");
            Console.WriteLine(JsonSerializer.Serialize(new{id=consent["id"],result=new{state="approved-fixture"}}));
            var account=await Next("account/read");
            if(account["params"]?["refreshToken"]?.GetValue<bool>()!=false)throw new InvalidDataException("No refresh");
            Console.WriteLine(JsonSerializer.Serialize(new{id=account["id"],result=new{account="owned-fixture-account",live=false}}));
            if(await Console.In.ReadLineAsync() is not null)throw new InvalidDataException("Unexpected extra offline request");
            return;
        }
        if(action!="protocol")throw new ArgumentException("Only fixed offline protocol fixture");
        var initialize=await Next("initialize");
        Console.WriteLine(JsonSerializer.Serialize(new{id=initialize["id"],result=new{userAgent=mode=="bad-protocol"?"unexpected":"codex-cli/"+AgentConnectionDeclarations.SupportedCodexVersion}}));
        await Next("initialized");
        var config=await Next("config/read");
        object mcp=mode=="mcp-enabled"?new{fixture=new{enabled=true}}:new{};
        Console.WriteLine(JsonSerializer.Serialize(new{id=config["id"],result=new{config=new{mcp_servers=mcp,plugins=new{}}}}));
        if(await Console.In.ReadLineAsync() is not null)throw new InvalidDataException("Unexpected extra offline request");
    }
}
