using Tap=OwnedFrameControl.Tap;

internal sealed partial class Display
{
    static string Chord(string code,int mods)=>
        ((mods&192)!=0?"Ctrl+":"")+((mods&768)!=0?"Alt+":"")+
        ((mods&3)!=0?"Shift+":"")+((mods&3072)!=0?"Meta+":"")+code;
    static readonly string[] Codes=("Enter Escape Backspace Tab Space Minus Equal BracketLeft BracketRight Backslash IntlHash "+
        "Semicolon Quote Backquote Comma Period Slash CapsLock F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 F11 F12 PrintScreen ScrollLock "+
        "Pause Insert Home PageUp Delete End PageDown ArrowRight ArrowLeft ArrowDown ArrowUp NumLock NumpadDivide NumpadMultiply "+
        "NumpadSubtract NumpadAdd NumpadEnter Numpad1 Numpad2 Numpad3 Numpad4 Numpad5 Numpad6 Numpad7 Numpad8 Numpad9 Numpad0 "+
        "NumpadDecimal IntlBackslash ContextMenu").Split(' ');
    static string? Code(int scan)=>scan switch
    {
        >=4 and <=29=>"Key"+(char)('A'+scan-4),
        >=30 and <=39=>"Digit"+((scan-29)%10),
        >=40 and <=101=>Codes[scan-40],
        135=>"IntlRo",136=>"KanaMode",137=>"IntlYen",138=>"Convert",139=>"NonConvert",
        144=>"Lang1",145=>"Lang2",_=>null
    };
    void Enqueue(string? key,Tap? tap=null)
    {
        if(queue.Count<32)queue.Enqueue((key,tap));
    }
    bool Press(string code,int mods)
    {
        string chord=Chord(code,mods);
        if(held.ContainsKey(code))return true;
        if(routes.TryGetValue(chord,out var key))Enqueue(key);
        else if(!routes.ContainsKey("held:"+chord)&&!routes.ContainsKey("released:"+chord))return false;
        held.Add(code,chord);
        return true;
    }
    void Up(string code,bool activate=true)
    {
        if(held.Remove(code,out var chord)&&activate&&routes.TryGetValue("released:"+chord,out var key))Enqueue(key);
    }
    bool Inside(int x,int y)=>image!=null&&x>=0&&x<image.Width&&y>=0&&y<image.Height;
    bool Same(Tap a)=>image is {} b&&b.Publisher==a.Publisher&&a.Layout==b.Layout&&
        a.Resize==b.Resize&&a.Width==b.Width&&a.Height==b.Height&&(a.Layout!=null||a.Sha256==b.Sha256);
    bool Moved(int x,int y)=>down is {} a&&(!Same(a)||Math.Pow(a.X-x,2)+Math.Pow(a.Y-y,2)>=25);
    long nextHeld;

    internal bool Poll()
    {
        for(int i=0;i<256&&SDL_PollEvent(out var e)!=0;i++)
        {
            if(e.Type==0x100||e.Type==0x200&&e.Detail==14)return false;
            if(e.Type==0x200)
            {
                if(e.Detail is 3 or 5 or 6 or 9)exposed=true;
                if(e.Detail==12)focused=true;
                if(e.Detail==13){focused=false;down=null;held.Clear();queue.Clear();}
            }
            if(!focused||!Visible)continue;
            if(e.Type is 0x300 or 0x301&&Code(e.Scan) is {} code)
            {
                if(e.Type==0x301)Up(code);
                else if(e.Repeat==0)Press(code,e.Modifiers);
            }
            if(e.Type==0x400&&down!=null)dragged|=Moved(e.X,e.Y);
            if(e.Type==0x401&&down==null&&e.Button is >=1 and <=5&&Inside(e.X,e.Y))
            {
                button=e.Button;dragged=false;
                bool bound=Press("Mouse"+(button-1),SDL_GetModState());
                if(bound||button==1)down=image! with{X=e.X,Y=e.Y};
            }
            if(e.Type==0x402&&e.Button==button&&down is {} start)
            {
                string mouse="Mouse"+(button-1);
                bool valid=Inside(e.X,e.Y)&&Same(start);
                if(held.ContainsKey(mouse))Up(mouse,valid&&!dragged&&!Moved(e.X,e.Y));
                else if(valid&&button==1&&(!dragged||Moved(e.X,e.Y)))Enqueue(null,start with{UpX=e.X,UpY=e.Y});
                down=null;
            }
        }
        if(Environment.TickCount64>=nextHeld&&queue.Count==0)
        {
            foreach(var chord in held.Values)
                if(routes.TryGetValue("held:"+chord,out var key))Enqueue(key);
            nextHeld=Environment.TickCount64+33;
        }
        return true;
    }
}
