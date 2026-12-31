using System.Diagnostics;
using System.Text.Json.Serialization;
using Confectory.Core;
using Confectory.Headless.Legacy;

internal sealed partial class LocalMcpBridge
{
    // The private operator catalog is the allow-list. Neither a web request
    // nor a paired MCP peer can provide a path, model, command or environment.
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record SavedClient(string Project,string Helper,AgentOfflineProbe.Installation Installation,
        string ManagedHome,string Model)
    {
        internal void Validate()
        {
            AgentOfflineProbe.Validate(Installation);
            static bool Local(string path)=>path is {Length:>0 and <=4096}&&!path.Any(char.IsControl)&&
                !path.StartsWith("//")&&!path.StartsWith(@"\\")&&Path.IsPathFullyQualified(path)&&
                path==Path.GetFullPath(path)&&path!=Path.GetPathRoot(path);
            if(Installation.FixtureMode!=null||!Local(Installation.Executable)||!Local(ManagedHome)||
                !AgentConnectionDeclarations.Identity(Helper)||Model is not {Length:>0 and <=96}||
                !Model.All(c=>char.IsAsciiLetterOrDigit(c)||c is '.' or '-' or '_'))
                throw new InvalidDataException("Invalid saved Codex profile");
        }
    }
    Task launcher=Task.CompletedTask;
    bool cleanupUncertain;
    static Process StartAdapter(params string[] arguments)
    {
        var dotnet=Processes.DotNet();
        var start=new ProcessStartInfo(dotnet){UseShellExecute=false,CreateNoWindow=true,
            WorkingDirectory=OperatingSystem.IsWindows()?Environment.SystemDirectory:AppContext.BaseDirectory,RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true};
        start.Environment.Clear();
        foreach(var name in new[]{"HOME","USERPROFILE","TMPDIR","TMP","TEMP","SystemRoot","DOTNET_ROOT"})
            if(Environment.GetEnvironmentVariable(name) is {} value)start.Environment[name]=value;
        foreach(var arg in new[]{"exec","--runtimeconfig",Path.Combine(AppContext.BaseDirectory,"LocalWebProbe.runtimeconfig.json"),
            Path.Combine(AppContext.BaseDirectory,"Confectory.Mcp.dll")}.Concat(arguments))start.ArgumentList.Add(arg);
        return Process.Start(start)??throw new IOException("Dedicated client unavailable");
    }
    static void CheckProfileDirectory(string home)
    {
        for(var dir=new DirectoryInfo(home);dir!=null;dir=dir.Parent)
            if(!dir.Exists||(dir.Attributes&FileAttributes.ReparsePoint)!=0)throw new UnauthorizedAccessException();
        if(OperatingSystem.IsLinux())_=LinuxSourceFiles.ObserveOwnedDirectory(home);
        if(OperatingSystem.IsWindows())
        {
            using var current=System.Security.Principal.WindowsIdentity.GetCurrent();
            var owner=new DirectoryInfo(WindowsLocalPath.Native(home)).GetAccessControl().GetOwner(typeof(System.Security.Principal.SecurityIdentifier));
            if(current.User==null||!Equals(owner,current.User))throw new UnauthorizedAccessException();
        }
    }
    async Task Launch(Scope s,HelperChannel h,SavedClient saved,bool connect)
    {
        using var cancel=h.LaunchStop!;
        var token=cancel.Token;
        Process? child=null;
        string status="refused";
        bool uncertain=false;
        try
        {
            token.ThrowIfCancellationRequested();
            if(!h.Configured&&PrivateClient(h,s.Project)!=(h.SavedVersion,saved)){status="stale";return;}
            if(!File.Exists(saved.Installation.Executable)){status="missing";return;}
            status="changed";
            using var pin=AgentOfflineProbe.Open(saved.Installation);
            status="refused";
            if(!connect)
            {
                var result=await AgentOfflineProbe.Check(saved.Installation,token);
                status=result.State;uncertain=status=="cleanup-uncertain";
                lock(gate)h.VersionSeen=result.Version;
                return;
            }
            status="no-home";
            CheckProfileDirectory(saved.ManagedHome);
            status="failed";
            lock(gate)
            {
                Expire();token.ThrowIfCancellationRequested();
                if(scope!=s||s.Channel!=h||h.Client!=null)return;
                child=StartAdapter("--codex-saved",instances,instance,saved.Project,saved.Helper,
                    saved.Installation.Executable,saved.ManagedHome,saved.Model,saved.Installation.Sha256);
            }
            // Only the owned child's one-use pairing code is consumed. No
            // stdout, paths, account or conversation data go to logs.
            using var start=CancellationTokenSource.CreateLinkedTokenSource(token);
            start.CancelAfter(TimeSpan.FromSeconds(15));
            _=child.StandardError.BaseStream.CopyToAsync(Stream.Null);
            _=await child.StandardOutput.ReadLineAsync(start.Token);
            string? pair=await child.StandardOutput.ReadLineAsync(start.Token);
            if(pair is not {Length:21}||!pair.StartsWith("PAIR ",StringComparison.Ordinal))return;
            _=child.StandardOutput.BaseStream.CopyToAsync(Stream.Null);
            lock(gate)
            {
                Expire();token.ThrowIfCancellationRequested();
                if(scope!=s||h.Client!=null||child.HasExited)return;
                var client=h.Pending.Single(p=>p.Value==pair[5..]).Key;
                if(h.Candidates[client].Model!=saved.Model)return;
                h.LaunchStatus="connected";Bind(h,client);
            }
            status="exited";
            await child.WaitForExitAsync(token);
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidOperationException or
            OperationCanceledException or System.ComponentModel.Win32Exception or BuildError or ArgumentException or KeyNotFoundException){}
        finally
        {
            if(child!=null)
            {
                try
                {
                    if(!child.HasExited)
                    {
                        child.StandardInput.Close();
                        try{await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));}
                        catch(TimeoutException)
                        {
                            if(!child.HasExited)child.Kill(entireProcessTree:true);
                            await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                        }
                    }
                }
                catch(Exception e) when(e is IOException or InvalidOperationException or System.ComponentModel.Win32Exception or TimeoutException)
                {uncertain=!child.HasExited;}
                child.Dispose();
            }
            lock(gate)
            {
                var cancelled=token.IsCancellationRequested;
                if(scope==s&&h.Client!=null)Detach(s,h);
                cleanupUncertain|=uncertain;
                h.LaunchStatus=uncertain?"cleanup-uncertain":cancelled?"stopped":status;
                h.LaunchStop=null;h.Pulse();
            }
        }
    }
}
