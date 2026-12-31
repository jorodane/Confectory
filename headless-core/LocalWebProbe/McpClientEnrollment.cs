using System.Diagnostics;
using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class LocalMcpBridge
{
    // Path strings come from the host, never from a browser or an MCP peer.
    // Constructing these choices does not probe the paths or open an account.
    sealed record Location(string Id,string Path);
    sealed class Enrollment(Location[] installations,Location[] profiles)
    {
        public readonly Location[] Installations=installations,Profiles=profiles;
        public string Status="select";
        public string? Version;
        public AgentOfflineProbe.Installation? Installation;
        public Location? Profile;
        public string[] Models=[];
        public DateTimeOffset Until;
        public object Info()=>new{Installations,Profiles,Status,Version,expected=AgentConnectionDeclarations.SupportedCodexVersion,
            installation=Installation?.Id,profile=Profile?.Id,sha256=Installation?.Sha256,Models};
    }
    Enrollment Options(SavedClient? prior)
    {
        string user=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string file=OperatingSystem.IsWindows()?"codex.exe":"codex";
        string local=OperatingSystem.IsWindows()?Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData):Path.Combine(user,".local","share");
        Location[] Choices(params (string Id,string? Path)[] items)=>items.Where(i=>i.Path is {Length:>0 and <=4096} path&&
            Path.IsPathFullyQualified(path)&&!path.Any(char.IsControl)&&!path.StartsWith("//")&&!path.StartsWith(@"\\")&&
            Path.GetFileName(path)!=""&&Path.GetFullPath(path)==path&&independentPath(path))
            .Select(i=>new Location(i.Id,i.Path!)).DistinctBy(x=>x.Path).ToArray();
        return new(Choices(("dedicated",Environment.GetEnvironmentVariable("CONFECTORY_CODEX")),
            ("managed",Path.Combine(local,"Confectory","Codex",file)),
            ("local",Path.Combine(user,".local","bin",file)),("previous",prior?.Installation.Executable)),
            Choices(("selected",Environment.GetEnvironmentVariable("CODEX_HOME")),
                ("personal",Path.Combine(user,".codex")),("previous",prior?.ManagedHome)));
    }

    // Same exclusive owner journal contract as personal tools. No session,
    // grant, challenge, login data, transcript, or provider responses.
    (long Version,SavedClient? Client) PrivateClient(HelperChannel h,string project,SavedClient? update=null)
    {
        PrivateDirectory(instances,false);
        string root=Path.Combine(instances,"client-v1-"+h.Owner);
        bool create=!Directory.Exists(root)&&!File.Exists(root)&&new DirectoryInfo(root).LinkTarget is null;
        if(create&&update==null)return (0,null);
        var key=new RevisionTarget("personal","client");
        bool Valid(RevisionTarget target,JsonElement value)
        {
            if(target!=key)return false;
            if(value.ValueKind==JsonValueKind.Null)return true;
            var item=value.Deserialize<SavedClient>(Web)!;
            item.Validate();
            return item.Project==project&&item.Helper==h.Actor&&independentPath(item.Installation.Executable)&&independentPath(item.ManagedHome);
        }
        using var dir=TargetJournalDirectory.Open(root,create);
        var marker=JsonSerializer.SerializeToUtf8Bytes(new{schema=1,purpose="codex-client",owner=h.Owner},Web);
        var (bytes,verify)=dir.OpenBaseline(create?marker:null);
        if(!bytes.AsSpan().SequenceEqual(marker))throw new InvalidDataException("Private client owner changed");
        using var file=dir.OpenJournal(create);
        if(file.Length>16*1024*1024)throw new InvalidDataException("Private client journal limit");
        var journal=new RevisionJournal(file,create,"personal-codex-client-v1/"+h.Owner,
            new Dictionary<RevisionTarget,RevisionValue>{{key,new(0,JsonSerializer.SerializeToElement<SavedClient?>(null,Web))}},
            Valid,()=>{dir.VerifyJournal(file);verify();},recoverIncompleteTail:false,
            validateCommit:(c,_)=>c.Author=="owner"&&c.WorkerOrigin is null&&c.Changes.Length==1&&c.Revision<=256);
        if(create)dir.CompleteInitialization();
        var stored=journal.Get(key);
        if(update==null)return (stored.Version,stored.Value.Deserialize<SavedClient>(Web));
        var value=JsonSerializer.SerializeToElement(update,Web);
        if(stored.Version!=h.SavedVersion||stored.Version>=256||!Valid(key,value)||file.Length+value.GetRawText().Length*4L+4096>16*1024*1024)
            throw new InvalidOperationException("Stale client profile");
        journal.Commit(Guid.NewGuid(),"owner",[new(key,stored.Version,value)]);
        return (stored.Version+1,update);
    }

    bool Configure(Scope s,HelperChannel h,ChannelRequest r)
    {
        if(h.Configured||h.Client!=null||h.Turn!=null||h.Binding!=r.Binding||h.Version!=r.Since)return false;
        if(r.Operation=="enrol-cancel"&&h.Setup!=null)
        {
            h.LaunchStop?.Cancel();h.Setup=null;h.Pulse();return true;
        }
        if(h.LaunchStop!=null||!launcher.IsCompleted||cleanupUncertain)return false;
        if(r.Operation=="enrol"&&h.Setup==null)
        {
            h.Setup=Options(h.Saved);h.Pulse();return true;
        }
        if(h.Setup is not {} form)return false;
        var cli=form.Installations.SingleOrDefault(x=>x.Id==r.Installation);
        var home=form.Profiles.SingleOrDefault(x=>x.Id==r.Profile);
        if(cli==null||home==null)return false;
        if(r.Operation!="enrol-pin"&&(form.Installation?.Id!=cli.Id||form.Profile!=home))return false;
        switch(r.Operation)
        {
            case "enrol-pin" when form.Status=="select":form.Status="identifying";break;
            case "enrol-check" when form.Status=="identified":form.Status="checking";break;
            case "enrol-account" when form.Status=="compatible":form.Status="checking-account";break;
            case "enrol-save" when form.Status=="models"&&form.Models.Contains(r.Model)&&DateTimeOffset.UtcNow<form.Until:
                form.Status="saving";break;
            default:return false;
        }
        h.LaunchStop=new();h.Pulse();
        launcher=Task.Run(()=>Enroll(s,h,form,r,cli,home));return true;
    }

    async Task Enroll(Scope s,HelperChannel h,Enrollment form,ChannelRequest r,Location cli,Location home)
    {
        using var stopCheck=h.LaunchStop!;
        var token=stopCheck.Token;
        string status="failed";
        string[] models=[];
        string? version=null;
        var item=form.Installation;
        try
        {
            token.ThrowIfCancellationRequested();
            if(r.Operation=="enrol-pin")
            {
                status="missing";
                item=AgentOfflineProbe.Identify(cli.Id,"Codex · "+cli.Id,cli.Path);
                status="identified";return;
            }
            status="changed";
            using var pin=AgentOfflineProbe.Open(item!);
            if(r.Operation=="enrol-check")
            {
                var report=await AgentOfflineProbe.Check(item!,token);
                version=report.Version;
                status=report.State=="installation-compatible"?"compatible":report.State;return;
            }
            status="no-home";CheckProfileDirectory(home.Path);
            token.ThrowIfCancellationRequested();
            if(r.Operation=="enrol-account")
            {
                status="failed";
                using var deadline=CancellationTokenSource.CreateLinkedTokenSource(token);
                deadline.CancelAfter(TimeSpan.FromSeconds(100));
                using var process=StartAdapter("--codex-catalogue",cli.Path,home.Path,item!.Sha256);
                try
                {
                    _=process.StandardError.BaseStream.CopyToAsync(Stream.Null);
                    var output=await process.StandardOutput.ReadLineAsync(deadline.Token);
                    await process.WaitForExitAsync(deadline.Token);
                    if(process.ExitCode!=0)
                    {
                        status=process.ExitCode switch{4=>"login",5=>"auth-mode",6=>"unsupported-version",_=>"failed"};return;
                    }
                    models=JsonSerializer.Deserialize<string[]>(output!)!;
                    if(models is not {Length:>0 and <=800})throw new InvalidDataException();
                    using var current=AgentOfflineProbe.Open(item);
                    status="models";
                }
                finally
                {
                    if(!process.HasExited)
                    {
                        status="cleanup-uncertain";
                        process.StandardInput.Close();
                        try{await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8));}
                        catch(TimeoutException)
                        {
                            if(!process.HasExited)process.Kill(entireProcessTree:true);
                            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
                        }
                        status="failed";
                    }
                }
                return;
            }
            var saved=new SavedClient(s.Project,h.Actor,item!,home.Path,r.Model!);
            saved.Validate();
            status="conflict";
            lock(gate)
            {
                Expire();
                if(scope!=s||h.Setup!=form||token.IsCancellationRequested||DateTimeOffset.UtcNow>=form.Until)return;
                (h.SavedVersion,h.Saved)=PrivateClient(h,s.Project,saved);
                h.Setup=null;h.LaunchStatus="available";h.VersionSeen=null;
            }
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or OperationCanceledException or JsonException or
            System.ComponentModel.Win32Exception or TimeoutException or Confectory.Core.BuildError){}
        finally
        {
            lock(gate)
            {
                cleanupUncertain|=status=="cleanup-uncertain";
                form.Status=status;form.Version??=version;form.Installation=item;form.Profile=home;
                if(status=="models"){form.Models=models;form.Until=DateTimeOffset.UtcNow.AddMinutes(10);}
                h.LaunchStop=null;h.Pulse();
            }
        }
    }
}
