using System.Runtime.InteropServices;

internal sealed partial class Display
{
    [StructLayout(LayoutKind.Explicit,Size=56)]
    struct Event
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(12)] public byte Detail;
        [FieldOffset(12)] public uint MouseId;
        [FieldOffset(16)] public int WheelX;
        [FieldOffset(20)] public int WheelY;
        [FieldOffset(24)] public uint Direction;
        [FieldOffset(8)] public long Touch;
        [FieldOffset(16)] public long Finger;
        [FieldOffset(24)] public float TouchX;
        [FieldOffset(28)] public float TouchY;
        [FieldOffset(13)] public byte Repeat;
        [FieldOffset(16)] public int Scan;
        [FieldOffset(24)] public ushort Modifiers;
        [FieldOffset(16)] public byte Button;
        [FieldOffset(20)] public int X;
        [FieldOffset(24)] public int Y;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct AudioSpec
    {
        public int Rate;
        public ushort Format;
        public byte Channels,Silence;
        public ushort Samples,Padding;
        public uint Size;
        public nint Callback,User;
    }
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_SetMainReady();
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_Init(uint flags);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_InitSubSystem(uint flags);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern nint SDL_GetError();
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern nint SDL_CreateWindow([MarshalAs(UnmanagedType.LPUTF8Str)] string title,int x,int y,int width,int height,uint flags);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern nint SDL_CreateRenderer(nint window,int index,uint flags);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_RenderSetLogicalSize(nint renderer,int width,int height);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern nint SDL_CreateTexture(nint renderer,uint format,int access,int width,int height);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_UpdateTexture(nint texture,nint rect,byte[] pixels,int pitch);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_RenderClear(nint renderer);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_RenderCopy(nint renderer,nint texture,nint src,nint dst);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_RenderPresent(nint renderer);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_PollEvent(out Event value);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_GetModState();
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern uint SDL_OpenAudioDevice(nint device,int capture,ref AudioSpec spec,nint obtained,int allowed);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_PauseAudioDevice(uint device,int pause);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_ClearQueuedAudio(uint device);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern uint SDL_GetQueuedAudioSize(uint device);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_QueueAudio(uint device,byte[] data,uint length);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_CloseAudioDevice(uint device);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_DestroyTexture(nint texture);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_DestroyRenderer(nint renderer);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_DestroyWindow(nint window);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_Quit();
    [StructLayout(LayoutKind.Sequential)]
    struct Rect {public int X,Y,W,H;}
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_SetHint(string name,string value);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern uint SDL_GetMouseState(out int x,out int y);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_RenderWindowToLogical(nint renderer,int windowX,int windowY,out float x,out float y);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_NumJoysticks();
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_IsGameController(int index);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern nint SDL_GameControllerOpen(int index);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern void SDL_GameControllerClose(nint pad);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_GameControllerGetAttached(nint pad);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern byte SDL_GameControllerGetButton(nint pad,int button);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern short SDL_GameControllerGetAxis(nint pad,int axis);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_RenderCopy(nint renderer,nint texture,nint src,ref Rect dst);
    [DllImport("SDL2",CallingConvention=CallingConvention.Cdecl,ExactSpelling=true)]
    static extern int SDL_SetTextureBlendMode(nint texture,int mode);
}
