using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Tap=OwnedFrameControl.Tap;

internal sealed partial class Display : IDisposable
{
    readonly Dictionary<string,string> routes;
    readonly Dictionary<string,string> held=new();
    readonly Queue<(string? Key,Tap? Tap)> queue=new();
    readonly object gate=new();
    (JsonObject Info,byte[] Pixels,TaskCompletionSource<bool> Ack)? waiting;
    Tap? image,down;
    bool dragged,focused=true,closed,exposed;
    int button;
    nint window,renderer,texture;
    uint device;
    bool audioAttempted;
    public bool Visible=>image!=null;
    public bool Pending=>queue.Count>0;
    public (string? Key,Tap? Tap) Take()=>queue.Dequeue();

    internal Display(Dictionary<string,string> routes)
    {
        this.routes=routes;
        NativeLibrary.SetDllImportResolver(typeof(Display).Assembly,(name,_,_)=>name=="SDL2"?
            NativeLibrary.Load(OperatingSystem.IsLinux()?"libSDL2-2.0.so.0":Path.Combine(AppContext.BaseDirectory,"SDL2.dll")):0);
        SDL_SetMainReady();
        Check(SDL_Init(0x20));
    }
    static void Check(int result)
    {
        if(result<0)throw new IOException(Marshal.PtrToStringUTF8(SDL_GetError()));
    }
    // One validated publication in flight. Only the window thread owns SDL.
    internal Task<bool> Stage(JsonObject info,byte[] pixels)
    {
        lock(gate)
        {
            if(closed)return Task.FromResult(false);
            var ack=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            waiting=(info,pixels,ack);
            return ack.Task;
        }
    }
    public void Release()
    {
        lock(gate){closed=true;waiting?.Ack.TrySetResult(false);waiting=null;}
    }
    public bool Draw()
    {
        (JsonObject Info,byte[] Pixels,TaskCompletionSource<bool> Ack)? item;
        lock(gate)item=waiting;
        if(item is {} frame)
        {
            var info=frame.Info;
            int w=info["width"]!.GetValue<int>(),h=info["height"]!.GetValue<int>();
            if(window==0)
            {
                const int centered=0x2fff0000;
                window=SDL_CreateWindow("Confectory",centered,centered,w,h,0x24);
                if(window==0)Check(-1);
                renderer=SDL_CreateRenderer(window,-1,1);
                if(renderer==0)Check(-1);
            }
            if(image?.Width!=w||image.Height!=h)
            {
                if(texture!=0)SDL_DestroyTexture(texture);
                // SDL_PIXELFORMAT_ABGR8888 in little-endian byte order.
                texture=SDL_CreateTexture(renderer,0x16762004,1,w,h);
                if(texture==0)Check(-1);
                Check(SDL_RenderSetLogicalSize(renderer,w,h));
            }
            Check(SDL_UpdateTexture(texture,0,frame.Pixels,w*4));
            image=new Tap(info["runtime"]!.ToString(),info["sha256"]!.ToString(),
                info["resize"]?["ack"]?.GetValue<int>()??0,w,h,0,0,0,0,Layout:info["inputLayout"]?.ToString());
            exposed=true;
        }
        if(exposed&&texture!=0)
        {
            Check(SDL_RenderClear(renderer));Check(SDL_RenderCopy(renderer,texture,0,0));
            SDL_RenderPresent(renderer);exposed=false;
        }
        if(item==null)return false;
        lock(gate){waiting=null;item.Value.Ack.TrySetResult(true);}
        return true;
    }

    public void Play(JsonObject packet)
    {
        if(!audioAttempted)
        {
            audioAttempted=true;
            var spec=new AudioSpec{Rate=16000,Format=0x8010,Channels=1,Samples=512};
            if(SDL_InitSubSystem(0x10)==0)device=SDL_OpenAudioDevice(0,0,ref spec,0,0);
            if(device!=0)SDL_PauseAudioDevice(device,0);
        }
        if(device==0)return; // a machine without an audio device can still play
        if(packet["reset"]!.GetValue<bool>())SDL_ClearQueuedAudio(device);
        foreach(var entry in packet["chunks"]!.AsArray())
        {
            if(entry!["replace"]!=null||SDL_GetQueuedAudioSize(device)>64000)SDL_ClearQueuedAudio(device);
            string pcm=entry["pcm"]!.GetValue<string>().Replace('-','+').Replace('_','/');
            byte[] bytes=Convert.FromBase64String(pcm.PadRight((pcm.Length+3)/4*4,'='));
            Check(SDL_QueueAudio(device,bytes,(uint)bytes.Length));
        }
    }

    public void Dispose()
    {
        if(device!=0)SDL_CloseAudioDevice(device);
        if(texture!=0)SDL_DestroyTexture(texture);
        if(renderer!=0)SDL_DestroyRenderer(renderer);
        if(window!=0)SDL_DestroyWindow(window);
        SDL_Quit();
    }
}
