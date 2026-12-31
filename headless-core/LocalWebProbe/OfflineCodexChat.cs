using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Confectory.Core;

// Only this host's explicitly pinned test installation may reach the native
// Codex adapter. No real executable, account directory or tool may be supplied.
internal static partial class OfflineCodexChat
{
    internal const string Model="owned-protocol-fixture";
    static string NoTools(string _) => throw new UnauthorizedAccessException();
    static Process FixtureOnly(ProcessStartInfo start)
    {
        string dll=typeof(OfflineCodexChat).Assembly.Location;
        if(start.FileName!=dll||start.ArgumentList is not ["app-server","--stdio",..])
            throw new UnauthorizedAccessException();
        start.FileName=Processes.DotNet();
        start.ArgumentList.Insert(0,"--owned-codex-chat-peer");
        start.ArgumentList.Insert(0,dll);
        return new Process{StartInfo=start};
    }

    internal static async Task<string> Run(AgentOfflineProbe.Installation item,string project,string helper,string text,Action received,CancellationToken token)
    {
        if(item.FixtureMode!="helper-chat"||!string.Equals(item.Executable,typeof(OfflineCodexChat).Assembly.Location,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            throw new UnauthorizedAccessException();
        using var pinned=AgentOfflineProbe.Open(item);
        var home=Directory.CreateTempSubdirectory("cfx-chat-fixture-");
        string config=JsonSerializer.Serialize(new{provider="codex",protocol="app-server-stdio",model=Model,
            credentialReference="codex:managed",executable=typeof(OfflineCodexChat).Assembly.Location,managedHome=home.FullName});
        string execution=Guid.NewGuid().ToString("N");
        bool opened=false;
        try
        {
            token.ThrowIfCancellationRequested();
            // Synthetic answers to the pack's preflight and usage contract
            // apply only to this isolated, tool-less local protocol double.
            Verification(config,"start",JsonSerializer.Serialize(new{checkProcessApproved=true,checkAccountApproved=true,
                checkConfigurationApproved=true,checkStorageApproved=true}));
            while(true)
            {
                await Task.Delay(15,token);
                var status=JsonNode.Parse(Verification(config,"status","{}"))!;
                if(status["state"]?.ToString()=="verified")break;
                if(status["state"]?.ToString()!="checking")throw new InvalidOperationException("Owned preflight refused");
            }
            var authorization=JsonNode.Parse(Authorize(Permission(config),project,JsonSerializer.Serialize(new{
                contentApproved=true,usageApproved=true,processApproved=true,managedCredentialApproved=true,
                managedConfigurationApproved=true,managedStorageApproved=true})));
            token.ThrowIfCancellationRequested();
            opened=true;
            Provider(config,execution,"open",JsonSerializer.Serialize(new{kind="helper-chat",message=text,
                context=new{projectId=project,profile=new{helper}},authorization}));
            var reply=new System.Text.StringBuilder();
            while(true)
            {
                token.ThrowIfCancellationRequested();
                var update=JsonNode.Parse(Provider(config,execution,"next",""))!;
                switch(update["kind"]?.ToString())
                {
                    case "wait": await Task.Delay(15,token);break;
                    case "delta": received();reply.Append(update["text"]!.GetValue<string>());break;
                    case "completed" when reply.Length>0:
                        using(var current=AgentOfflineProbe.Open(item))return reply.ToString();
                    default: throw new InvalidOperationException("Owned adapter refused turn");
                }
            }
        }
        finally
        {
            try
            {
                if(opened)
                {
                    if(token.IsCancellationRequested)Provider(config,execution,"cancel","");
                    Provider(config,execution,"close","");
                }
                Verification(config,"close","{}");
                home.Delete();
            }
            catch{throw new AgentOfflineProbe.CleanupUncertainException();}
        }
    }
}
