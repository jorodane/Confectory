using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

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
    int sent,ack,inputSent,inputAck;
    bool attached=true,disposed;
    JsonObject? latest;
    string reason="Awaiting an actual cooperative frame owner";
    // Home allocates and later cleans up the private endpoint. Only the
    // approved player child exchanges frames on it in separate-window mode.
    readonly bool playerWindow;
    internal OwnedFrameControl(IReadOnlyDictionary<string,string> launch)
    {
        playerWindow=true;
        pipe=launch["CONFECTORY_FRAME_PIPE"];
        secret=launch["CONFECTORY_FRAME_SECRET"];
        handle=launch["CONFECTORY_FRAME_HANDLE"];
    }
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
    // A passive scene does not revoke the launch capability or reset the
    // input sequence. Older adapters have only the launch-level flag.
    bool ActiveInput=>latest?["inputActive"]?.GetValue<bool>()!=false;
    object StatusLocked()=>new{privateTransfer=latest?["privateTransfer"]?.GetValue<bool>()==true,video=latest?["video"]?.GetValue<bool>()==true,available=latest is not null,connected=!disposed&&attached&&reason==""&&latest?["connected"]?.GetValue<bool>()==true,
        epoch=runtime==""?null:runtime,frame=frame.ToString(CultureInfo.InvariantCulture),sequence=sent,ack,pending=sent!=ack,
        mode=latest?["mode"]?.ToString()??"unavailable",outcome=latest?["outcome"]?.ToString()??"",reason,
        scrollEnabled=ActiveInput&&latest?["scrollEnabled"]?.GetValue<bool>()==true,tapEnabled=ActiveInput&&latest?["tapEnabled"]?.GetValue<bool>()==true,inputEnabled=ActiveInput&&latest?["inputEnabled"]?.GetValue<bool>()==true,inputSequence=inputSent,inputAck,inputPending=inputSent!=inputAck,
        inputOutcome=latest?["inputOutcome"]?.ToString()??"",inputFrame=latest?["inputFrame"]?.ToString()??"0"};
    public object Status(){lock(gate)return StatusLocked();}
    public void Observe(CancellationToken cancel){lock(gate){if(surface.Transfer is { } transfer&&Stopwatch.GetElapsedTime(transfer.Started)>TimeSpan.FromSeconds(5))surface.Transfer=null;if(!disposed&&attached&&!cancel.IsCancellationRequested)Exchange("observe",cancel);}}
#if !CONFECTORY_PLAYER
    // Step in a running viewport means pause at a real boundary first.
    // Never translate a timeout, a lost lease or a competing command into
    // permission for the second operation. Wait without holding the pipe.
    internal async Task<object> PlayControl(LocalProjectHome.FrameRequest request,CancellationToken cancel)
    {
        int boundary;
        lock(gate)
        {
            if(!playerWindow||latest?["privateTransfer"]?.GetValue<bool>()==true||inputSent!=inputAck||
                request.Operation is not ("pause" or "resume" or "step"))
                throw new InvalidOperationException("Current local frame owner required");
            bool runningStep=request.Operation=="step"&&latest?["mode"]?.ToString()=="running";
            var receipt=Control(runningStep?"pause":request.Operation,request.Epoch,request.Sequence,request.Ack,cancel);
            if(!runningStep||reason!=""||sent<=request.Sequence)return receipt;
            boundary=sent;
        }
        long start=Stopwatch.GetTimestamp();
        while(true)
        {
            lock(gate)
            {
                if(disposed||cancel.IsCancellationRequested||!attached||runtime!=request.Epoch||
                    reason!=""||sent!=boundary||sentAction!="pause"||inputSent!=inputAck||
                    latest?["privateTransfer"]?.GetValue<bool>()==true||Stopwatch.GetElapsedTime(start).TotalSeconds>=1)
                    throw new InvalidOperationException("Unconfirmed pause boundary");
                if(ack==boundary)
                {
                    if(latest?["outcome"]?.ToString()!="applied")throw new InvalidOperationException("Pause interrupted");
                    return Control("step",runtime,boundary,boundary,cancel);
                }
            }
            await Task.Delay(16,cancel);
            Observe(cancel);
        }
    }
    public object Control(string operation,string? epoch,int sequence,int expectedAck,CancellationToken cancel)
    {
        lock(gate)
        {
            if(disposed||cancel.IsCancellationRequested)throw new InvalidOperationException("Frame job is no longer active");
            if(operation is not ("pause" or "resume" or "step" or "disconnect" or "reconnect"))throw new ArgumentException("Unknown frame operation");
            if(epoch!=(runtime==""?null:runtime)||sequence!=sent||expectedAck!=ack)throw new InvalidOperationException("Stale frame observation");
            if(operation=="disconnect"){surface.Transfer=null;attached=false;reason="Control detached; runtime lease pauses at its next cooperative boundary";return StatusLocked();}
            if(operation=="reconnect"){attached=true;Exchange("observe",cancel);return StatusLocked();}
            // A heartbeat may have failed between the displayed receipt and
            // the user's explicit click (e.g. during a concurrent Save).
            // Re-observe once BEFORE sending, never replay a command. A
            // different epoch/sequence/ack or changed operation basis still
            // requires a new explicit click with the current receipt.
            if(attached&&runtime!=""&&reason!=""&&sent==ack)
            {
                string? previousMode=latest?["mode"]?.ToString();
                Exchange("observe",cancel);
                if(epoch!=runtime||sequence!=sent||expectedAck!=ack||previousMode!=latest?["mode"]?.ToString())
                    throw new InvalidOperationException("Frame state changed; inspect the current receipt before another command");
            }
            if(!attached||runtime==""||reason!=""||latest?["connected"]?.GetValue<bool>()!=true||sent!=ack)
                throw new InvalidOperationException("Observe the current frame owner before another command");
            if((operation is "step" or "resume")&&latest?["mode"]?.ToString()!="paused")throw new InvalidOperationException("Pause before stepping or resuming");
            if(operation=="pause"&&latest?["mode"]?.ToString()!="running")throw new InvalidOperationException("Frame owner is not running");
            Exchange(operation,cancel);return StatusLocked();
        }
    }
    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
#endif
    internal sealed record Tap([property:JsonRequired]string Publisher,[property:JsonRequired]string Sha256,
        [property:JsonRequired]int Resize,[property:JsonRequired]int Width,[property:JsonRequired]int Height,
        [property:JsonRequired]int X,[property:JsonRequired]int Y,[property:JsonRequired]int UpX,[property:JsonRequired]int UpY,
        int WheelX=0,int WheelY=0,string? Layout=null);

#if CONFECTORY_PLAYER
    // The authenticated game pipe uses Int32 sequences. Editor requests
    // keep their separate per-session budget.
    const int InputLimit=int.MaxValue;
#else
    const int InputLimit=1024;
#endif
    public object Input(string epoch,int sequence,int expectedAck,string? key,CancellationToken cancel,Tap? tap=null)
    {
        lock(gate)
        {
            if(disposed||cancel.IsCancellationRequested||!attached||runtime!=epoch||reason!=""||
                latest?["connected"]?.GetValue<bool>()!=true||!ActiveInput||latest?["inputEnabled"]?.GetValue<bool>()!=true||
                playerWindow&&latest?["mode"]?.ToString()!="running"||
                sent!=ack||sequence!=inputSent||expectedAck!=inputAck||inputSent!=inputAck||inputSent>=InputLimit)
                throw new InvalidOperationException("Observe exact current logical input receipt");
            if(tap is not null)
            {
                // Present may repeat identical pixels. Bind to the publisher, acknowledged
                // viewport and verified image, not the polling cadence or a DOM target.
                if(key is not null||latest["tapEnabled"]?.GetValue<bool>()!=true||latest["mode"]?.ToString()!="running"||
                    surface.Transfer is not null||surface.ResizeUnobserved||surface.Publisher!=tap.Publisher||
                    tap.Layout is not null&&(tap.Layout.Length!=64||tap.Layout!=surface.Layout)||
                    surface.Hash!=tap.Sha256&&(tap.Layout is null||!surface.RecentPaint.Contains(tap.Sha256))||
                    surface.Width!=tap.Width||surface.Height!=tap.Height||
                    (surface.Resize?["sequence"]?.GetValue<int>()??0)!=tap.Resize||
                    (surface.Resize?["ack"]?.GetValue<int>()??0)!=tap.Resize)
                    throw new InvalidOperationException("Observe the current enabled surface before a tap");
                if((tap.WheelX!=0||tap.WheelY!=0)&&(latest["scrollEnabled"]?.GetValue<bool>()!=true||
                    tap.WheelX is < -16384 or >16384||tap.WheelY is < -16384 or >16384||
                    tap.UpX!=tap.X||tap.UpY!=tap.Y))throw new ArgumentException("Invalid wheel input");
                if(tap.X<0||tap.X>=tap.Width||tap.Y<0||tap.Y>=tap.Height||
                    tap.UpX<0||tap.UpX>=tap.Width||tap.UpY<0||tap.UpY>=tap.Height)
                    throw new ArgumentException("Tap outside displayed pixels");
            }
            else if(key is null||key.Length is <1 or >64||key.Any(char.IsControl))throw new ArgumentException("Bounded logical key required");
            Exchange(tap is null?"input":"tap",cancel,key,tap);return StatusLocked();
        }
    }
    // Wait for the owner to complete the actual frame, not for the next
    // general Home refresh. No lock across waits and never replay an input.
    public async Task<object> InputReceipt(string epoch,int expected,CancellationToken cancel,CancellationToken client)
    {
        long started=Stopwatch.GetTimestamp();
        while(true)
        {
            lock(gate)
            {
                if(disposed||!attached||cancel.IsCancellationRequested||client.IsCancellationRequested||
                    runtime!=epoch||reason!=""||sent!=ack||inputSent!=expected||inputAck>=expected||
                    latest?["mode"]?.ToString()!="running"||Stopwatch.GetElapsedTime(started).TotalMilliseconds>=750)
                    return StatusLocked();
            }
            await Task.Delay(15,client);
            lock(gate)
            {
                if(!disposed&&attached&&!cancel.IsCancellationRequested&&runtime==epoch&&reason==""&&inputAck<expected&&inputSent==expected)
                    Exchange("observe",cancel);
            }
        }
    }
    public JsonNode Transfer(string epoch,string verb,string data,CancellationToken cancel)
    {
        lock(gate)
        {
            if(epoch!=runtime||runtime==""||disposed||!attached||reason!=""||latest?["privateTransfer"]?.GetValue<bool>()!=true)
                throw new InvalidOperationException("No live player");
            JsonNode? answer=null;
            Exchange("private-transfer",cancel,reply=>answer=reply,verb,data);
            return answer??throw new InvalidOperationException("Check transfer status");
        }
    }
    void Exchange(string operation,CancellationToken cancel,Action<JsonNode> receive,string verb,string data)
        =>Exchange(operation,cancel,null,null,receive,verb,data);
    void Exchange(string operation,CancellationToken cancel,string? inputKey=null,Tap? tap=null,Action<JsonNode>? receive=null,string? verb=null,string? data=null)
    {
        bool input=operation is "input" or "tap",command=operation!="observe"&&!input&&receive==null;int sequence=input?checked(inputSent+1):command?checked(sent+1):0;string nonce=Guid.NewGuid().ToString("N");
        try
        {
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancel);deadline.CancelAfter(300);
            using var client=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            client.ConnectAsync(deadline.Token).GetAwaiter().GetResult();
            var request=new JsonObject{["version"]=1,["handle"]=handle,["secret"]=secret,["runtime"]=runtime,["request"]=nonce,
                ["sequence"]=sequence,["operation"]=operation};
            if(receive!=null){request["verb"]=verb;request["data"]=data;}
            if(input&&watching)request["receipt"]=true;
            if(tap is not null)request["tap"]=JsonSerializer.SerializeToNode(tap,JsonSerializerOptions.Web);
            else if(input)request["key"]=inputKey;
            byte[] bytes=Encoding.UTF8.GetBytes(request.ToJsonString()),header=new byte[4];BinaryPrimitives.WriteInt32LittleEndian(header,bytes.Length);
            // Reserve before sending. A lost acknowledgement leaves an
            // uncertain pending command, never an automatic replay.
            if(command){sent=sequence;sentAction=operation;requestedFrame=frame;}
            if(input)inputSent=sequence;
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
            // The additive input receipt is independent of Step/control.
            // Older owners advertise no input capability and remain valid.
            bool enabled=reply["inputEnabled"]?.GetValue<bool>()==true;
            int nextInputAck=reply["inputAck"]?.GetValue<int>()??0,
                nextInputPending=reply["inputPending"]?.GetValue<int>()??0;
            string inputOutcome=reply["inputOutcome"]?.GetValue<string>()??"",inputAt=reply["inputFrame"]?.GetValue<string>()??"0";
            if(!long.TryParse(inputAt,NumberStyles.None,CultureInfo.InvariantCulture,out long inputAtFrame)||inputAtFrame>nextFrame||
                nextInputAck<inputAck||nextInputAck>inputSent||nextInputPending!=0&&(nextInputPending!=inputSent||nextInputPending<=nextInputAck)||
                nextInputAck>inputAck&&inputOutcome is not ("applied" or "interrupted")||
                !enabled&&(inputSent!=0||nextInputPending!=0||nextInputAck!=0))
                throw new InvalidDataException("Stale or foreign logical input receipt");
            if(!input&&nextInputPending==0&&nextInputAck<inputSent){inputSent=nextInputAck;reply["inputOutcome"]="not-accepted";}
            if(reply.Remove("privateReply",out var item)&&item!=null)receive?.Invoke(item);
            runtime=epoch;frame=nextFrame;ack=nextAck;inputAck=nextInputAck;latest=reply;reason="";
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
