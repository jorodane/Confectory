using System.Globalization;
using System.Text.Json.Nodes;

internal sealed partial class Display
{
    readonly string captionMode;
    readonly bool muted;
    const int Rate=16000;
    // Positions in the output queue are independent of the clip's origin.
    // RunAudio has already resolved the speaker, localization, pitch and trim.
    sealed record Block(long End,int Count,int Offset,int Frames,JsonArray Lines);
    readonly Queue<Block> blocks=new();
    long submitted,silentStart;
    Block? current;
    long nextChange;
    string visibleLine="";
    nint subtitles;
    Rect captionBox;
    int viewWidth,viewHeight;

    long Played=>device!=0?submitted-SDL_GetQueuedAudioSize(device)/2:
        Math.Min(submitted,(Environment.TickCount64-silentStart)*(Rate/1000));

    public void StopAudio()
    {
        if(device!=0)SDL_ClearQueuedAudio(device);
        submitted=0;silentStart=Environment.TickCount64;
        blocks.Clear();
    }

    public void Play(JsonObject packet)
    {
        if(!audioAttempted)
        {
            audioAttempted=true;
            var spec=new AudioSpec{Rate=Rate,Format=0x8010,Channels=1,Samples=512};
            if(!muted&&SDL_InitSubSystem(0x10)==0)device=SDL_OpenAudioDevice(0,0,ref spec,0,0);
            if(device!=0)SDL_PauseAudioDevice(device,0);
        }
        if(packet["reset"]!.GetValue<bool>()){StopAudio();return;}
        var chunks=packet["chunks"]!.AsArray();
        if(chunks.Count==0)return;
        int first=0,total=0;
        for(int i=0;i<chunks.Count;i++)
        {
            if(chunks[i]!["replace"]!=null){first=i;total=0;StopAudio();}
            total+=chunks[i]!["samples"]!.GetValue<int>();
        }
        // Same bound as Play. A silent replacement also retires its text.
        if(submitted-Played+total>12000){StopAudio();return;}
        if(device==0&&Played==submitted)StopAudio();
        var meta=packet["captions"];
        for(int i=first;i<chunks.Count;i++)
        {
            var entry=chunks[i]!;
            int count=entry["samples"]!.GetValue<int>();
            if(device!=0)
            {
                string pcm=entry["pcm"]!.GetValue<string>().Replace('-','+').Replace('_','/');
                byte[] bytes=Convert.FromBase64String(pcm.PadRight((pcm.Length+3)/4*4,'='));
                Check(SDL_QueueAudio(device,bytes,(uint)bytes.Length));
            }
            submitted+=count;
            if(meta==null||captionMode=="off")continue;
            long start=long.Parse(entry["start"]!.ToString(),CultureInfo.InvariantCulture);
            long origin=long.Parse(meta["origin"]!.ToString(),CultureInfo.InvariantCulture);
            int frames=meta["frames"]!.GetValue<int>();
            blocks.Enqueue(new(submitted,count,(int)((start-origin)%frames),frames,meta["lines"]!.AsArray()));
        }
    }

    void UpdateCaptions(int width,int height)
    {
        long played=Played;
        while(blocks.TryPeek(out var old)&&old.End<=played)blocks.Dequeue();
        blocks.TryPeek(out var block);
        if(current==block&&viewWidth==width&&viewHeight==height&&(block==null||played<nextChange))return;
        current=block;
        string text="";
        if(block!=null&&played>=block.End-block.Count)
        {
            int index=(int)((played-block.End+block.Count+block.Offset)%block.Frames);
            nextChange=Math.Min(block.End,played+block.Frames-index);
            var active=new List<string>();
            foreach(var line in block.Lines)
            {
                if(captionMode!="both"&&captionMode!=line!["track"]!.ToString())continue;
                int start=line!["start"]!.GetValue<int>(),end=line["end"]!.GetValue<int>();
                if(index<start)nextChange=Math.Min(nextChange,played+start-index);
                else if(index<end)
                {
                    active.Add(line["text"]!.GetValue<string>());
                    nextChange=Math.Min(nextChange,played+end-index);
                }
            }
            text=string.Join(" · ",active);
        }
        else if(block!=null)nextChange=block.End-block.Count;
        if(text==visibleLine&&viewWidth==width&&viewHeight==height)return;
        visibleLine=text;viewWidth=width;viewHeight=height;
        if(subtitles!=0){SDL_DestroyTexture(subtitles);subtitles=0;exposed=true;}
        if(text.Length==0||width<24||height<28)return;
        int maxWidth=width*9/10;
        var rows=Wrap(text,maxWidth,Math.Max(1,height*9/240));
        if(rows.Count==0)return;
        int w=Math.Min(maxWidth,rows.Max(r=>PlayerLabels.MeasureLabel(r,[])[0])+8),h=rows.Count*24;
        byte[] pixels=new byte[w*h*4];
        for(int i=0;i<rows.Count;i++)
        {
            byte[] mask=Convert.FromBase64String(PlayerLabels.AlignedTextMask(rows[i],w,true));
            for(int j=0;j<mask.Length;j++)
            {
                int k=(i*mask.Length+j)*4;
                pixels[k]=pixels[k+1]=pixels[k+2]=mask[j];
                pixels[k+3]=(byte)(192+mask[j]*63/255);
            }
        }
        captionBox=new(){X=(width-w)/2,Y=height-height*6/100-h,W=w,H=h};
        subtitles=SDL_CreateTexture(renderer,0x16762004,1,w,h);
        if(subtitles==0)Check(-1);
        Check(SDL_SetTextureBlendMode(subtitles,1));
        Check(SDL_UpdateTexture(subtitles,0,pixels,w*4));
        exposed=true;
    }

    static List<string> Wrap(string text,int width,int limit)
    {
        var rows=new List<string>();
        foreach(string paragraph in text.ReplaceLineEndings("\n").Split('\n'))
        {
            string line=new string(paragraph.Select(c=>char.IsControl(c)?' ':c).ToArray()).Trim();
            while(line.Length>0&&rows.Count<limit)
            {
                int low=0,high=Math.Min(line.Length,160);
                while(low<high)
                {
                    int n=(low+high+1)/2;
                    if(PlayerLabels.MeasureLabel(line[..n],[])[0]<=width)low=n;
                    else high=n-1;
                }
                int take=Math.Max(1,low);
                if(take<line.Length)
                {
                    int word=line.LastIndexOf(' ',take);
                    if(word>0)take=word;
                    if(char.IsHighSurrogate(line[take-1]))take=take==1?2:take-1;
                }
                rows.Add(line[..take]);line=line[take..].TrimStart();
            }
            if(rows.Count==limit)break;
        }
        return rows;
    }
}
