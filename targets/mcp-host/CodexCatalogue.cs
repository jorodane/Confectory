using System.Text.Json;
using System.Text.Json.Nodes;

internal static partial class CodexSession
{
    // Dedicated child, no Adapter, project, tool grants, account identity or turn.
    internal static async Task<int> Catalogue(string[] args)
    {
        if(args is not [_,var executable,var managedHome,var digest]||!Console.IsInputRedirected||
           !Path.IsPathFullyQualified(executable)||!Path.IsPathFullyQualified(managedHome)||digest.Length!=64)return 2;
        pinned=digest;_=Task.Run(ParentLease);
        config=JsonSerializer.Serialize(new{provider="codex",protocol="app-server-stdio",model="",
            credentialReference="codex:managed",executable,managedHome});
        try
        {
            CheckInstallation();
            Verification(config,"catalogue-start",JsonSerializer.Serialize(new{checkProcessApproved=true,
                checkAccountApproved=true,checkConfigurationApproved=true,checkStorageApproved=true}));
            while(true)
            {
                await Task.Delay(50,Stop.Token);
                var result=JsonNode.Parse(Verification(config,"status","{}"))!;
                if(result["state"]?.ToString()=="checking")continue;
                if(result["state"]?.ToString()=="models-found"&&result["accountMetadataVerified"]?.GetValue<bool>()==true)
                {
                    CheckInstallation();
                    var models=result["models"]!.AsArray().Select(x=>Str(x!,"model")).Where(m=>
                        m is {Length:>0 and <=96}&&m.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_'))
                        .Distinct(StringComparer.Ordinal).Take(800).ToArray();
                    if(models.Length==0)return 3;
                    Console.WriteLine(JsonSerializer.Serialize(models));return 0;
                }
                return result["code"]?.ToString() switch{
                    "provider-auth-required"=>4,"provider-auth-mode-unsupported"=>5,
                    "provider-version-unverified" or "provider-protocol-unsupported"=>6,_=>7};
            }
        }
        catch{return 7;}
        finally{try{Verification(config,"close","{}");}catch{}}
    }
}
