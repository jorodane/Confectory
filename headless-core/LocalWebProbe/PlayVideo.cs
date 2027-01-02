using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
#if !CONFECTORY_PLAYER
using System.Net.WebSockets;
#endif
using System.Text.Json;
using System.Text.Json.Nodes;

internal sealed partial class OwnedFrameControl
{
    // Only for a separately approved Play session. The watch shares the
    // existing launch pipe and capability, but never owns input or lease ACKs.
    bool watching;
    int minimumVideoResize;
#if !CONFECTORY_PLAYER
    internal Task Watch(WebSocket socket,CancellationToken cancel,Action? onFirstAck=null)
    {
        var header=new byte[4];var acknowledgement=new byte[2];
        return WatchFrames(async (safe,pixels)=>{
            var json=JsonSerializer.SerializeToUtf8Bytes(safe);
            BinaryPrimitives.WriteInt32LittleEndian(header,json.Length);
            await socket.SendAsync(header.AsMemory(0,4),WebSocketMessageType.Binary,false,cancel);
            await socket.SendAsync(json.AsMemory(),WebSocketMessageType.Binary,false,cancel);
            await socket.SendAsync(pixels.AsMemory(),WebSocketMessageType.Binary,true,cancel);
            var response=await socket.ReceiveAsync(acknowledgement.AsMemory(),cancel);
            if(!response.EndOfMessage||response.MessageType!=WebSocketMessageType.Binary||
               response.Count!=1||acknowledgement[0]!=1)return false;
            onFirstAck?.Invoke();
            onFirstAck=null;return true;
        },cancel);
    }
#endif
    internal async Task WatchFrames(Func<JsonObject,byte[],Task<bool>> present,CancellationToken cancel)
    {
        using var stream=new NamedPipeClientStream(".",pipe,PipeDirection.InOut,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
        string nonce=Guid.NewGuid().ToString("N"),epoch;
        lock(gate)
        {
            if(watching||disposed||!attached||!Id(runtime)||latest?["video"]?.GetValue<bool>()!=true)
                throw new InvalidOperationException("No native Play stream");
            watching=true;
            epoch=runtime;
        }
        var request=JsonSerializer.SerializeToUtf8Bytes(new{version=1,handle,secret,runtime=epoch,request=nonce,sequence=0,operation="watch"});
        var header=new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(header,request.Length);
        using(var limit=CancellationTokenSource.CreateLinkedTokenSource(cancel))
        {
            limit.CancelAfter(1000);
            await stream.ConnectAsync(limit.Token);
            await stream.WriteAsync(header.AsMemory(0,4),limit.Token);
            await stream.WriteAsync(request,limit.Token);
        }
        byte[] credit=[1];
        while(!cancel.IsCancellationRequested)
        {
            await stream.ReadExactlyAsync(header,cancel);
            int size=BinaryPrimitives.ReadInt32LittleEndian(header),count=BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if(size is <1 or >8192||count is <4 or >35389440)throw new InvalidDataException("Video packet budget");
            var meta=new byte[size];var pixels=new byte[count];
            await stream.ReadExactlyAsync(meta,cancel);
            await stream.ReadExactlyAsync(pixels,cancel);
            var source=JsonNode.Parse(meta)?.AsObject()??throw new InvalidDataException("Video metadata");
            if(source["version"]?.GetValue<int>()!=1||source["request"]?.ToString()!=nonce||
               source["handle"]?.ToString()!=handle||source["frameRuntime"]?.ToString()!=epoch||
               source["encoding"]?.ToString()!="rgba8-binary-v1"||source["pixels"]!=null||
               source["unchanged"]?.GetValue<bool>()!=false)throw new InvalidDataException("Unowned video");
            JsonObject? safe=null;
            lock(gate)
            {
                if(disposed||!attached||runtime!=epoch)return;
                // An in-flight old image cannot acknowledge a later resize.
                bool superseded=source["runtime"]?.ToString()==surface.Publisher&&
                    long.TryParse(source["revision"]?.ToString(),out var revision)&&revision<=surface.Revision;
                if(!superseded&&(source["resize"]?["sequence"]?.GetValue<int>()??0)>=minimumVideoResize)
                {
                    long io=0;
                    safe=ValidateSurface(source,"",cancel,ref io,Stopwatch.GetTimestamp(),pixels);
                    if(safe["available"]?.GetValue<bool>()!=true)throw new InvalidDataException("Missing video");
                }
            }
            if(safe!=null)
            {
                if(!await present(safe,pixels))return;
            }
            await stream.WriteAsync(credit,cancel);
        }
    }
}
