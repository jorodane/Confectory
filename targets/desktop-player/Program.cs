using System.Diagnostics;
using System.Text.Json.Nodes;
using System.Security.Cryptography;

// Only the public game folder is needed. The package cannot nominate an
// executable, supply startup switches or reattach an editor session.
internal static class Program
{
    static int Main(string[] args)
    {
        try { return Run(args); }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            Console.Error.WriteLine("Cannot start the game: "+e.Message);
            return 1;
        }
    }

    static int Run(string[] args)
    {
        string root=Path.GetFullPath("..",AppContext.BaseDirectory);
        var package=JsonNode.Parse(File.ReadAllBytes(Path.Combine(root,"runtime-package.json")))!;
        string target=OperatingSystem.IsLinux()?"linux":OperatingSystem.IsWindows()?"windows":"";
        if(target==""||package["target"]?.ToString()!=target||package["modsEnabled"]?.GetValue<bool>()!=false||
            package["format"]?.ToString()!="confectory-native-runtime-package-v1"||
            package["player"]?["routes"] is not JsonObject map||map.Count>32)
            throw new InvalidDataException("Expected a local desktop game.");
        var routes=map.ToDictionary(x=>x.Key,x=>x.Value!.GetValue<string>(),StringComparer.Ordinal);
        if(routes.Any(pair=>pair.Key.Length is <1 or >64||pair.Value.Length is <1 or >64||
            pair.Key.Any(char.IsControl)||pair.Value.Any(char.IsControl)||routes.GetValueOrDefault(pair.Value)!=pair.Value))
            throw new InvalidDataException("Invalid input map.");
        // A receipt checks consistency of a trusted export, not publisher identity.
        // Check pack DLLs and media too, before starting the game process.
        var names=new HashSet<string>(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        foreach(var file in package["files"]!.AsArray())
        {
            string name=file!["path"]!.GetValue<string>();
            string[] parts=name.Split('/');
            if(!names.Add(name)||parts.Length>2||parts.Length==2&&parts[0] is not ("player" or "assets")||
                parts.Any(p=>p is "" or "." or ".."||p.Contains('\\')||p.Contains(':')||p.Any(char.IsControl)))
                throw new InvalidDataException("Invalid game inventory.");
            var path=Path.Combine(root,name);
            if(new FileInfo(path).LinkTarget!=null||parts.Length==2&&new DirectoryInfo(Path.Combine(root,parts[0])).LinkTarget!=null)
                throw new InvalidDataException("Linked game files are not supported.");
            using var stream=File.OpenRead(path);
            if(stream.Length!=file["size"]!.GetValue<long>()||
                Convert.ToHexStringLower(SHA256.HashData(stream))!=file["sha256"]?.ToString())
                throw new InvalidDataException("Game and data revisions differ.");
        }
        if(!names.IsSupersetOf(["Confectory.App.dll","Confectory.App.runtimeconfig.json","public-linkage.json",
            "player/Confectory.Player.dll","player/Confectory.Player.runtimeconfig.json"])||
            Directory.EnumerateFiles(root,"*.dll").Any(path=>!names.Contains(Path.GetFileName(path))))
            throw new InvalidDataException("Game files differ from the export.");

        string mode="both";
        bool muted=false;
        foreach(string arg in args)
        {
            if(arg=="--mute")muted=true;
            else if(arg is "--captions=standard" or "--captions=closed" or "--captions=both" or "--captions=off")
                mode=arg["--captions=".Length..];
            else throw new ArgumentException("Unknown player option.");
        }
        using var display=new Display(routes,mode,muted);
        using var owner=new OwnedFrameControl();
        // A native apphost is bound to the player. Re-launching ProcessPath
        // would recursively open windows. Use the same installed .NET root.
        string host=Path.GetFullPath("../../../"+(OperatingSystem.IsWindows()?"dotnet.exe":"dotnet"),
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory());
        var start=new ProcessStartInfo(host){
            WorkingDirectory=root,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        start.ArgumentList.Add(Path.Combine(root,"Confectory.App.dll"));
        OwnedFrameControl.RemoveAmbient(start);
        owner.Apply(start);
        start.Environment["CONFECTORY_FRAME_STREAM"]="rgba8-v1";
        start.Environment["CONFECTORY_FRAME_SHUTDOWN"]="stdin-eof-v1";
        using var stop=new CancellationTokenSource();
        using var game=Process.Start(start)??throw new IOException("No game process.");
        Task? video=null;
        try
        {
            // Development output can be large. Drain it without a terminal,
            // an in-memory log or back pressure on the frame producer.
            _=game.StandardOutput.BaseStream.CopyToAsync(Stream.Null,stop.Token);
            _=game.StandardError.BaseStream.CopyToAsync(Stream.Null,stop.Token);
            long first=Environment.TickCount64,observe=0,audio=0;
            string cursor="";
            while(!game.HasExited)
            {
                if(!display.Poll())break;
                long now=Environment.TickCount64;
                if(now>=observe)
                {
                    owner.Observe(stop.Token);
                    observe=now+100;
                }
                if(video==null&&owner.Ready)
                    video=owner.WatchFrames(display.Stage,stop.Token);
                if(video?.IsCompleted==true)
                {
                    video.GetAwaiter().GetResult();
                    throw new IOException("Game video ended.");
                }
                if(display.Draw())first=now;
                if(!display.Visible&&now-first>30000)throw new TimeoutException("No game surface.");
                if(display.Visible)
                {
                    if(display.Pending&&owner.Available)
                    {
                        var input=display.Take();
                        owner.Send(input.Key,input.Tap,stop.Token);
                        observe=0;
                    }
                    if(now>=audio)
                    {
                        var packet=owner.Sound(cursor,stop.Token);
                        if(packet?["available"]?.GetValue<bool>()==true)
                        {
                            display.Play(packet);
                            cursor=packet["cursor"]!.GetValue<string>();
                        }
                        else if(packet?["reason"]?.ToString()!="busy")display.StopAudio();
                        audio=now+25;
                    }
                }
                Thread.Sleep(4);
            }
        }
        finally
        {
            stop.Cancel();
            display.Release();
            game.StandardInput.Close();
            if(!game.WaitForExit(2500)){game.Kill(entireProcessTree:true);game.WaitForExit();}
            try{video?.GetAwaiter().GetResult();}
            catch(Exception e) when(e is OperationCanceledException or IOException or ObjectDisposedException){}
        }
        return game.ExitCode;
    }
}

internal sealed partial class OwnedFrameControl
{
    internal bool Ready {get{lock(gate)return reason==""&&latest?["video"]?.GetValue<bool>()==true;}}
    internal bool Available {get{lock(gate)return Ready&&inputSent==inputAck;}}
    internal JsonObject? Sound(string cursor,CancellationToken stop)=>Output("audio",runtime,cursor,stop);
    internal void Send(string? key,Tap? tap,CancellationToken stop)
    {
        // Input checks the last validated layout again under the same lock.
        // If a publication superseded it, discard that gesture, never replay it.
        if(tap!=null&&(tap.WheelX!=0||tap.WheelY!=0))
            lock(gate)if(latest?["scrollEnabled"]?.GetValue<bool>()!=true)return;
        try { Input(runtime,inputSent,inputAck,key,stop,tap); }
        catch(InvalidOperationException) { }
    }
}
