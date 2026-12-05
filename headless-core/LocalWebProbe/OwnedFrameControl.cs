using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

// Adapter for the existing FrameControl v1 named-pipe contract. This is
// not a renderer, scheduler, game model, or device-specific pack. The
// explicit approved runtime decides whether it participates at all.
internal sealed partial class OwnedFrameControl : IDisposable
{
    [DllImport("libc",EntryPoint="mkdtemp",SetLastError=true)]
    static extern IntPtr CreatePrivateDirectory([In,Out] byte[] template);
    readonly object gate=new();
    readonly string handle=Guid.NewGuid().ToString("N"),secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    readonly string pipe;
    readonly string? directory;
    readonly FileIdentity? directoryIdentity;
    [StructLayout(LayoutKind.Explicit,Size=256)]
    struct FileIdentity
    {
        [FieldOffset(0)] public uint Mask;
        [FieldOffset(16)] public uint Links;
        [FieldOffset(20)] public uint Uid;
        [FieldOffset(28)] public ushort Mode;
        [FieldOffset(32)] public ulong Inode;
        [FieldOffset(136)] public uint DeviceMajor;
        [FieldOffset(140)] public uint DeviceMinor;
    }
    [DllImport("libc",EntryPoint="statx")] static extern int Stat(int fd,string path,int flags,uint mask,out FileIdentity result);
    [DllImport("libc",EntryPoint="geteuid")] static extern uint EffectiveUid();
    static FileIdentity ObserveIdentity(string path)
    {
        if(Stat(-100,path,0x100,0x7ff,out var status)!=0||(status.Mask&0x10f)!=0x10f||status.Uid!=EffectiveUid())
            throw new IOException("Unexpected frame IPC owner or identity");
        return status;
    }
    string runtime="",sentAction="";
    long frame,requestedFrame;
    int sent,ack;
    bool attached=true,disposed;
    JsonObject? latest;
    string reason="Awaiting an actual cooperative frame owner";
    public OwnedFrameControl()
    {
        pipe="confectory-frame-"+Guid.NewGuid().ToString("N");
        if(OperatingSystem.IsLinux())
        {
            // Same short, private pathname boundary as native
            // ProjectExecution.LaunchConfigured. Never use a public TCP
            // service or a user-supplied path/capability.
            const string root="/tmp";
            var info=new DirectoryInfo(root);
            var mode=File.GetUnixFileMode(root);
            const UnixFileMode shared=UnixFileMode.GroupWrite|UnixFileMode.OtherWrite;
            if(info.LinkTarget is not null||((mode&shared)!=0&&(mode&UnixFileMode.StickyBit)==0))
                throw new IOException("Private frame IPC directory unavailable");
            byte[] template=Encoding.UTF8.GetBytes(root+"/cf-frame-XXXXXX\0");
            if(CreatePrivateDirectory(template)==IntPtr.Zero)throw new IOException("Private frame IPC directory creation failed");
            directory=Encoding.UTF8.GetString(template,0,template.Length-1);pipe=Path.Combine(directory,"control");directoryIdentity=ObserveIdentity(directory);
        }
        else if(!OperatingSystem.IsWindows())throw new PlatformNotSupportedException("Native desktop frame ownership required");
    }
    public void Apply(ProcessStartInfo start)
    {
        start.Environment["CONFECTORY_FRAME_PIPE"]=pipe;
        start.Environment["CONFECTORY_FRAME_SECRET"]=secret;
        start.Environment["CONFECTORY_FRAME_HANDLE"]=handle;
    }
    public static void RemoveAmbient(ProcessStartInfo start)
    {
        foreach(string key in start.Environment.Keys.Where(key=>key.StartsWith("CONFECTORY_FRAME_",OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)).ToArray())
            start.Environment.Remove(key);
    }
    // The approved builder never needs a runtime capability. Consume
    // the three host-owned values in the isolated build child, remove
    // ambient launch state, and pass them only to the actual executable.
    public static Dictionary<string,string> TakeLaunchEnvironment()
    {
        var names=new[]{"CONFECTORY_FRAME_PIPE","CONFECTORY_FRAME_SECRET","CONFECTORY_FRAME_HANDLE"};
        var result=names.ToDictionary(key=>key,key=>Environment.GetEnvironmentVariable(key)??"",StringComparer.Ordinal);
        foreach(string key in Environment.GetEnvironmentVariables().Keys.Cast<string>().Where(key=>key.StartsWith("CONFECTORY_FRAME_",OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)).ToArray())
            Environment.SetEnvironmentVariable(key,null);
        if(result[names[0]].Length is <1 or >100||result[names[1]].Length!=64||!result[names[1]].All(Uri.IsHexDigit)||!Id(result[names[2]]))
            throw new InvalidDataException("Explicit native frame launch capability required");
        return result;
    }
    static bool Id(string value)=>value.Length==32&&value.All(Uri.IsHexDigit);
    object StatusLocked()=>new{available=latest is not null,connected=!disposed&&attached&&reason==""&&latest?["connected"]?.GetValue<bool>()==true,
        epoch=runtime==""?null:runtime,frame=frame.ToString(CultureInfo.InvariantCulture),sequence=sent,ack,pending=sent!=ack,
        mode=latest?["mode"]?.ToString()??"unavailable",outcome=latest?["outcome"]?.ToString()??"",reason};
    public object Status(){lock(gate)return StatusLocked();}
    public void Observe(CancellationToken cancel){lock(gate){if(surface.Transfer is { } transfer&&Stopwatch.GetElapsedTime(transfer.Started)>TimeSpan.FromSeconds(5))surface.Transfer=null;if(!disposed&&attached&&!cancel.IsCancellationRequested)Exchange("observe",cancel);}}
    public object Control(string operation,string? epoch,int sequence,int expectedAck,CancellationToken cancel)
    {
        lock(gate)
        {
            if(disposed||cancel.IsCancellationRequested)throw new InvalidOperationException("Frame job is no longer active");
            if(operation is not ("pause" or "resume" or "step" or "disconnect" or "reconnect"))throw new ArgumentException("Unknown frame operation");
            if(epoch!=(runtime==""?null:runtime)||sequence!=sent||expectedAck!=ack)throw new InvalidOperationException("Stale frame observation");
            if(operation=="disconnect"){surface.Transfer=null;attached=false;reason="Control detached; runtime lease pauses at its next cooperative boundary";return StatusLocked();}
            if(operation=="reconnect"){attached=true;Exchange("observe",cancel);return StatusLocked();}
            if(!attached||runtime==""||reason!=""||latest?["connected"]?.GetValue<bool>()!=true||sent!=ack)
                throw new InvalidOperationException("Observe the current frame owner before another command");
            if(operation=="step"&&latest?["mode"]?.ToString()!="paused")throw new InvalidOperationException("Pause before stepping");
            Exchange(operation,cancel);return StatusLocked();
        }
    }
    void Exchange(string operation,CancellationToken cancel)
    {
        bool command=operation!="observe";int sequence=command?checked(sent+1):0;string nonce=Guid.NewGuid().ToString("N");
        try
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);deadline.CancelAfter(300);
            using var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            client.ConnectAsync(deadline.Token).GetAwaiter().GetResult();
            var request=new JsonObject{["version"]=1,["handle"]=handle,["secret"]=secret,["runtime"]=runtime,["request"]=nonce,
                ["sequence"]=sequence,["operation"]=operation};
            byte[] bytes=Encoding.UTF8.GetBytes(request.ToJsonString()),header=new byte[4];BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);
            // Reserve before sending. A lost acknowledgement leaves an
            // uncertain pending command, never an automatic replay.
            if(command){sent=sequence;sentAction=operation;requestedFrame=frame;}
            client.WriteAsync(header,deadline.Token).AsTask().GetAwaiter().GetResult();client.WriteAsync(bytes,deadline.Token).AsTask().GetAwaiter().GetResult();
            client.FlushAsync(deadline.Token).GetAwaiter().GetResult();
            client.ReadExactlyAsync(header,deadline.Token).AsTask().GetAwaiter().GetResult();
            int length=BinaryPrimitives.ReadInt32LittleEndian(header);
            if(length is <1 or >4096)throw new InvalidDataException("Frame reply bound");
            bytes=new byte[length];client.ReadExactlyAsync(bytes,deadline.Token).AsTask().GetAwaiter().GetResult();
            var reply=JsonNode.Parse(new UTF8Encoding(false,true).GetString(bytes)) as JsonObject??throw new InvalidDataException("Frame object required");
            string epoch=reply["runtime"]?.ToString()??"";
            int nextAck=reply["ack"]?.GetValue<int>()??-1,pending=reply["pending"]?.GetValue<int>()??-1;
            string completed=reply["frame"]?.GetValue<string>()??"";
            if(!long.TryParse(completed,NumberStyles.None,CultureInfo.InvariantCulture,out long nextFrame)||nextFrame.ToString(CultureInfo.InvariantCulture)!=completed||
                reply["version"]?.GetValue<int>()!=1||reply["request"]?.ToString()!=nonce||reply["handle"]?.ToString()!=handle||
                !Id(epoch)||runtime!=""&&runtime!=epoch||nextAck<ack||nextAck>sent||nextFrame<frame||pending!=0&&(pending!=sent||pending<=nextAck)||
                reply["mode"]?.ToString() is not ("running" or "paused")||reply["connected"]?.GetValue<bool>()!=true||
                pending!=0&&reply["action"]?.ToString()!=sentAction||
                nextAck>ack&&(reply["action"]?.ToString()!=sentAction||reply["outcome"]?.ToString() is not ("applied" or "interrupted"))||
                nextAck>ack&&sentAction=="step"&&reply["outcome"]?.ToString()=="applied"&&(nextFrame!=requestedFrame+1||reply["mode"]?.ToString()!="paused"))
                throw new InvalidDataException("Stale or foreign frame reply");
            if(!command&&pending==0&&nextAck<sent){sent=nextAck;reply["outcome"]="not-accepted";}
            runtime=epoch;frame=nextFrame;ack=nextAck;latest=reply;reason="";
        }
        catch(Exception error) when(error is IOException or OperationCanceledException or JsonException or InvalidOperationException or ArgumentException or FormatException or OverflowException)
        {reason="Frame observation uncertain; no command replay ("+error.GetType().Name+")";}
    }
    public void Dispose()
    {
        lock(gate)
        {
            if(disposed)return;surface.Transfer=null;disposed=true;attached=false;reason="Owned runtime ended";
            if(directory is not null)
            {
                // Only our exclusively created directory/socket. Do not
                // broadly remove an unknown occupant or a changed link.
                if(!Directory.Exists(directory))return;
                var observed=ObserveIdentity(directory);
                if(directoryIdentity is not { } original||observed.Inode!=original.Inode||observed.DeviceMajor!=original.DeviceMajor||
                    observed.DeviceMinor!=original.DeviceMinor||(observed.Mode&0xf000)!=0x4000||(observed.Mode&0x3f)!=0)
                    throw new IOException("Private frame IPC directory identity changed");
                var entries=Directory.GetFileSystemEntries(directory);
                if(entries.Length>1||entries.Any(path=>path!=pipe))throw new IOException("Unexpected private frame IPC occupant");
                if(entries.Length!=0)
                {
                    var socket=ObserveIdentity(pipe);
                    if((socket.Mode&0xf000)!=0xc000||socket.Links!=1)throw new IOException("Unexpected frame IPC socket identity");
                    File.Delete(pipe);
                }
                Directory.Delete(directory);
            }
        }
    }
}
