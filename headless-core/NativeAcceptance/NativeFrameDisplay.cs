using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using static Check;

// Actual owned native surfaces. Linux uses a private, authenticated X11
// display (Xorg dummy driver, no TCP); Windows uses the real owned HWND
// and posted window-local input messages, never arbitrary desktop input.
sealed class NativeFrameDisplay : IAsyncDisposable
{
    Process? server;
    Task? output,error;
    IntPtr display;
    string? oldDisplay,oldAuth;
    bool environmentSet;
    readonly HashSet<nint> owned=[];
    [DllImport("libX11.so.6")] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport("libX11.so.6")] static extern int XCloseDisplay(IntPtr d);
    [DllImport("libX11.so.6")] static extern nuint XDefaultRootWindow(IntPtr d);
    [DllImport("libX11.so.6")] static extern int XQueryTree(IntPtr d,nuint w,out nuint root,out nuint parent,out IntPtr children,out uint count);
    [DllImport("libX11.so.6")] static extern int XFetchName(IntPtr d,nuint w,out IntPtr name);
    [DllImport("libX11.so.6")] static extern int XFree(IntPtr memory);
    [DllImport("libX11.so.6")] static extern int XSync(IntPtr d,int discard);
    [DllImport("libX11.so.6")] static extern int XTranslateCoordinates(IntPtr d,nuint source,nuint destination,int x,int y,out int dx,out int dy,out nuint child);
    [DllImport("libX11.so.6")] static extern int XSetInputFocus(IntPtr d,nuint w,int revert,nuint time);
    [DllImport("libX11.so.6")] static extern IntPtr XGetImage(IntPtr d,nuint drawable,int x,int y,uint width,uint height,nuint mask,int format);
    [DllImport("libX11.so.6")] static extern nuint XGetPixel(IntPtr image,int x,int y);
    [DllImport("libX11.so.6")] static extern int XDestroyImage(IntPtr image);
    [DllImport("libX11.so.6",CharSet=CharSet.Ansi)] static extern nuint XInternAtom(IntPtr d,string name,int onlyIfExists);
    [DllImport("libX11.so.6")] static extern int XSendEvent(IntPtr d,nuint w,int propagate,nint mask,IntPtr message);
    [DllImport("libXtst.so.6")] static extern int XTestFakeMotionEvent(IntPtr d,int screen,int x,int y,nuint delay);
    [DllImport("libXtst.so.6")] static extern int XTestFakeButtonEvent(IntPtr d,uint button,int down,nuint delay);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern IntPtr FindWindowW(string? titleClass,string title);
    [DllImport("user32.dll")] static extern bool IsWindow(IntPtr window);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window,out uint pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window,IntPtr dc);
    [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc,int x,int y);
    [DllImport("user32.dll",CharSet=CharSet.Unicode)] static extern bool PostMessageW(IntPtr window,uint message,nuint wparam,nint lparam);
    public static async Task<NativeFrameDisplay> Start(HostTools tools)
    {
        var result=new NativeFrameDisplay();
        if(OperatingSystem.IsWindows())return result;
        try
        {
            string root=Path.Combine(tools.Root,"owned-x11");Directory.CreateDirectory(root);
            string conf=Path.Combine(root,"xorg.conf"),auth=Path.Combine(root,"authority");
            File.WriteAllText(conf,"""
                Section "Device"
                    Identifier "Dummy"
                    Driver "dummy"
                    VideoRam 256000
                EndSection
                Section "Monitor"
                    Identifier "Monitor"
                    HorizSync 5.0-1000.0
                    VertRefresh 5.0-200.0
                    Modeline "1280x720" 74.50 1280 1344 1472 1664 720 723 728 748
                EndSection
                Section "Screen"
                    Identifier "Screen"
                    Device "Dummy"
                    Monitor "Monitor"
                    DefaultDepth 24
                    SubSection "Display"
                        Depth 24
                        Modes "1280x720"
                    EndSubSection
                EndSection
                """);
            int number;
            do{number=RandomNumberGenerator.GetInt32(100,1000);}while(File.Exists("/tmp/.X"+number+"-lock")||File.Exists("/tmp/.X11-unix/X"+number));
            string name=":"+number;
            File.WriteAllBytes(auth,[]);File.SetUnixFileMode(auth,UnixFileMode.UserRead|UnixFileMode.UserWrite);
            var credential=await tools.Command("xauth",["-f",auth,"add",name,"MIT-MAGIC-COOKIE-1",Convert.ToHexString(RandomNumberGenerator.GetBytes(16))]);
            That(credential.Code==0,"Private X11 authorization unavailable");
            result.server=tools.Start("Xorg",[name,"-auth",auth,"-noreset","-nolisten","tcp","-config",conf,"-logfile",Path.Combine(tools.Evidence,"native-frame-xorg.log")]);
            result.output=result.server.StandardOutput.ReadToEndAsync();result.error=result.server.StandardError.ReadToEndAsync();
            result.oldDisplay=Environment.GetEnvironmentVariable("DISPLAY");result.oldAuth=Environment.GetEnvironmentVariable("XAUTHORITY");
            Environment.SetEnvironmentVariable("DISPLAY",name);Environment.SetEnvironmentVariable("XAUTHORITY",auth);result.environmentSet=true;
            // Managed SetEnvironmentVariable does not reliably change the
            // C library's process environment on every Unix runtime. Pass
            // display explicitly; Xlib still obtains XAUTHORITY through
            // its native environment, so set the native values for this
            // test process only and restore them at disposal.
            SetNative("DISPLAY",name);SetNative("XAUTHORITY",auth);
            for(int i=0;i<100;i++)
            {
                if(result.server.HasExited)throw new InvalidOperationException("Isolated Xorg failed; see native-frame-xorg.log");
                result.display=XOpenDisplay(IntPtr.Zero);if(result.display!=IntPtr.Zero)return result;
                await Task.Delay(50);
            }
            throw new TimeoutException("Native X11 display not ready");
        }
        catch{await result.DisposeAsync();throw;}
    }
    [DllImport("libc",CharSet=CharSet.Ansi)] static extern int setenv(string name,string value,int overwrite);
    [DllImport("libc",CharSet=CharSet.Ansi)] static extern int unsetenv(string name);
    static void SetNative(string name,string? value){if(value is null)unsetenv(name);else setenv(name,value,1);}
    nint Find(string title)
    {
        if(OperatingSystem.IsWindows()){var w=FindWindowW(null,title);return w!=IntPtr.Zero&&IsWindowVisible(w)?w:0;}
        That(XQueryTree(display,XDefaultRootWindow(display),out _,out _,out IntPtr children,out uint count)!=0,"Native tree query failed");
        try
        {
            for(int i=0;i<count;i++)
            {
                nint w=Marshal.ReadIntPtr(children,i*IntPtr.Size);XFetchName(display,(nuint)w,out IntPtr name);
                try{if(name!=IntPtr.Zero&&Marshal.PtrToStringUTF8(name)==title)return w;}
                finally{if(name!=IntPtr.Zero)XFree(name);}
            }
            return 0;
        }
        finally{if(children!=IntPtr.Zero)XFree(children);}
    }
    public async Task<nint> Window(string title,int pid)
    {
        var clock=Stopwatch.StartNew();
        while(clock.Elapsed.TotalSeconds<20){var w=Find(title);if(w!=0){if(OperatingSystem.IsWindows()){That(GetWindowThreadProcessId(w,out uint actual)!=0&&actual==pid,"Native HWND is not the owned runtime process");}owned.Add(w);return w;}await Task.Delay(50);}
        throw new TimeoutException("Exact native test window unavailable: "+title);
    }
    public async Task Closed(string title)
    {
        for(int i=0;i<200;i++){if(Find(title)==0)return;await Task.Delay(50);}
        throw new TimeoutException("Owned native window remained: "+title);
    }
    public uint Pixel(nint window,int x,int y)
    {
        That(owned.Contains(window),"Unknown native test window");
        if(OperatingSystem.IsWindows())
        {
            That(IsWindow(window),"Owned HWND disappeared");
            var dc=GetDC(window);That(dc!=IntPtr.Zero,"Native DC unavailable");
            try{uint color=GetPixel(dc,x,y);return ((color&255)<<16)|(color&0xff00)|((color>>16)&255);}
            finally{ReleaseDC(window,dc);}
        }
        var bitmap=XGetImage(display,(nuint)window,x,y,1,1,nuint.MaxValue,2);That(bitmap!=IntPtr.Zero,"Native drawable unavailable");
        try{return (uint)(XGetPixel(bitmap,0,0)&0xffffff);}
        finally{XDestroyImage(bitmap);}
    }
    public async Task Paint(nint window,uint color)
    {
        for(int i=0;i<200;i++){if(Pixel(window,25,75)==color)return;await Task.Delay(25);}
        throw new InvalidOperationException("Actual native button paint differs: "+Pixel(window,25,75).ToString("x6"));
    }
    public void Mouse(nint window,bool down,int x=30,int y=80)
    {
        That(owned.Contains(window),"Unknown native input owner");
        if(OperatingSystem.IsWindows()){That(IsWindow(window)&&PostMessageW(window,down?0x201u:0x202u,down?1u:0u,(nint)((y<<16)|x)),"Native HWND input failed");return;}
        if(down){XSetInputFocus(display,(nuint)window,1,0);XSync(display,0);}
        That(XTranslateCoordinates(display,(nuint)window,XDefaultRootWindow(display),x,y,out int rx,out int ry,out _)!=0,"Native input coordinates unavailable");
        That(XTestFakeMotionEvent(display,-1,rx,ry,0)!=0&&XTestFakeButtonEvent(display,1,down?1:0,0)!=0,"Actual X11 input injection failed");XSync(display,0);
    }
    public void Close(nint window)
    {
        That(owned.Contains(window),"Unknown native close owner");
        if(OperatingSystem.IsWindows()){That(IsWindow(window)&&PostMessageW(window,0x10,0,0),"Native close failed");return;}
        // Same 64-bit XClientMessageEvent layout as original WindowTests.
        var buffer=Marshal.AllocHGlobal(24*IntPtr.Size);
        try
        {
            for(int i=0;i<24*IntPtr.Size;i++)Marshal.WriteByte(buffer,i,0);
            Marshal.WriteInt32(buffer,0,33);Marshal.WriteIntPtr(buffer,24,display);Marshal.WriteIntPtr(buffer,32,window);
            Marshal.WriteIntPtr(buffer,40,(nint)XInternAtom(display,"WM_PROTOCOLS",0));Marshal.WriteInt32(buffer,48,32);
            Marshal.WriteIntPtr(buffer,56,(nint)XInternAtom(display,"WM_DELETE_WINDOW",0));
            That(XSendEvent(display,(nuint)window,0,0,buffer)!=0,"Native close event refused");XSync(display,0);
        }
        finally{Marshal.FreeHGlobal(buffer);}
    }
    public async ValueTask DisposeAsync()
    {
        if(display!=IntPtr.Zero){XCloseDisplay(display);display=IntPtr.Zero;}
        if(server is not null){await OwnedProcesses.Stop(server);await Task.WhenAll(output!,error!);server.Dispose();server=null;}
        if(environmentSet)
        {
            Environment.SetEnvironmentVariable("DISPLAY",oldDisplay);Environment.SetEnvironmentVariable("XAUTHORITY",oldAuth);
            SetNative("DISPLAY",oldDisplay);SetNative("XAUTHORITY",oldAuth);environmentSet=false;
        }
    }
}
