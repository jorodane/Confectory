using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

string repo=AppContext.BaseDirectory;
while(!File.Exists(Path.Combine(repo,"headless-core","LocalWebProbe","LocalWebProbe.csproj"))){repo=Path.GetDirectoryName(repo.TrimEnd(Path.DirectorySeparatorChar))??throw new IOException("Repository not found");}
string evidence=Path.Combine(Path.GetTempPath(),"confectory-native-approved-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(evidence);
string work=Path.Combine(evidence,"work");Directory.CreateDirectory(work);
string dotnet=Environment.GetEnvironmentVariable("CONFECTORY_DOTNET")??Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")??"dotnet";
var tools=new HostTools(repo,work,evidence,dotnet);Directory.CreateDirectory(tools.BuildTemp);
Console.WriteLine("Evidence directory: "+evidence);
var clock=Stopwatch.StartNew();int passes=0;bool success=false;string phase="build";string? error=null;int reaped=0;
using var log=new StreamWriter(Path.Combine(evidence,"acceptance.log")){AutoFlush=true};
void Record(string line){Console.WriteLine(line);log.WriteLine(line);}
void Pass(string message){passes++;Record("PASS "+message);}
try
{
    if(!OperatingSystem.IsLinux()&&!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Native Windows/Linux required");
    OwnedProcesses.Enable();
    var build=await tools.Command(dotnet,["build","headless-core/LocalWebProbe","-c","Release","--nologo","--disable-build-servers"]);
    File.WriteAllText(Path.Combine(evidence,"build.log"),build.Out+build.Err);
    Check.That(build.Code==0,"Release build failed; see build.log");
    phase="browser";Record("Browser: "+Browser.Executable());
    await using(var browser=await Browser.Launch(tools))
    {
        var tests=new Scenarios(tools,browser,Pass);
        phase="new-project";await tests.NewProject();
        phase="integrated";await tests.Integrated();
        phase="nominal";await tests.Nominal();
        // Performance acceptance runs separately from explicit Build.
        phase="performance";await tests.Performance(Record);
    }
    phase="cleanup";reaped=await OwnedProcesses.Reap();
    success=true;phase="complete";
}
catch(Exception e){error=e.ToString();Record("FAIL "+phase+": "+error);try{reaped+=await OwnedProcesses.Reap();}catch(Exception cleanup){Record("Cleanup: "+cleanup.Message);}}
finally
{
    if(success)
    {
        try{Directory.Delete(work,true);}
        catch(Exception cleanup) when(cleanup is IOException or UnauthorizedAccessException)
        {success=false;phase="cleanup";error=cleanup.Message;Record("FAIL cleanup: "+error);}
    }
    var status=new{success,phase,passes,elapsed_seconds=clock.Elapsed.TotalSeconds,host=Environment.OSVersion.Platform.ToString(),linux_reaped=OperatingSystem.IsLinux()?reaped:(int?)null,linux_remaining=OperatingSystem.IsLinux()&&success?0:(int?)null,error,
        coverage="native C# acceptance subset; not the full historical Python matrix"};
    File.WriteAllText(Path.Combine(evidence,"status.json"),JsonSerializer.Serialize(status,new JsonSerializerOptions{WriteIndented=true}));
    Record((success?"COMPLETE":"FAILED")+$": {passes} PASS lines; {clock.Elapsed.TotalSeconds:F1} seconds; evidence {evidence}");
    if(success)Record("Performance report: "+Path.Combine(evidence,"integrated-performance.json"));
}
return success?0:1;
