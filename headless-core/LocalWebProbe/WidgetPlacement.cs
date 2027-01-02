using System.Text.Json;

internal sealed partial class FunctionCreation
{
    // Use the very same regions consumed by Draw, including the case
    // where a source bitmap is reused for a second embedded occurrence.
    // Map half-open source edges through the inverse pixel-centre sampler
    // in DrawReference at each level, then intersect with the parent clip.
    const string PlacementBounds="""
        bool reportBounds=Environment.GetEnvironmentVariable("CONFECTORY_FRAME_BOUNDS")=="rgba8-pixels-v1";
        int[] visibleBounds=Array.Empty<int>();
        static int[] PaintBounds(System.Text.Json.JsonElement frame,System.Text.Json.JsonElement layers){
            static int Edge(int origin,int extent,int value,int source)=>
                origin+(int)((2L*value*extent+source-1)/(2L*source));
            System.Collections.Generic.List<int> Project(System.Text.Json.JsonElement rows){
                var result=new System.Collections.Generic.List<int>();
                void Add(int x,int y,int right,int bottom){
                    if(x>=right||y>=bottom||result.Count>=1024)return;
                    result.Add(x);result.Add(y);result.Add(right-x);result.Add(bottom-y);
                }
                foreach(var window in rows.EnumerateArray())
                foreach(var item in window.GetProperty("controls").EnumerateArray()){
                    var clips=item.GetProperty("regions");
                    if(clips.GetArrayLength()==0)continue;
                    for(int k=0;k<clips.GetArrayLength();k+=4){
                        if(result.Count>=1024)return result;
                        int x=clips[k].GetInt32(),y=clips[k+1].GetInt32();
                        int r=x+clips[k+2].GetInt32(),d=y+clips[k+3].GetInt32();
                        Add(x,y,r,d);
                        if(!item.TryGetProperty("sourcePanel",out var panel))continue;
                        var key=item.TryGetProperty("surface",out var variant)?variant:panel;
                        var source=frame.GetProperty("sources").GetProperty(key.GetRawText());
                        var b=item.GetProperty("bounds");
                        int X(int v)=>Edge(b[0].GetInt32(),b[2].GetInt32(),v,source.GetProperty("w").GetInt32());
                        int Y(int v)=>Edge(b[1].GetInt32(),b[3].GetInt32(),v,source.GetProperty("h").GetInt32());
                        var child=Project(source.GetProperty("layers"));
                        for(int j=0;j<child.Count;j+=4){
                            int l=child[j],t=child[j+1];
                            Add(Math.Max(x,X(l)),Math.Max(y,Y(t)),Math.Min(r,X(l+child[j+2])),Math.Min(d,Y(t+child[j+3])));
                        }
                    }
                }
                return result;
            }
            return Project(layers).ToArray();
        }
        """;

    // Project only confirmed fields, never an author-supplied arrangement or hit map.
    // DocumentTitle marks a reusable source in UIOrder. Here each page is its
    // live root instance, so only geometry and the actual parent edge travel.
    string EmitPlacement(Panel[] docs,Func<string,string,JsonElement> read,
        Func<string,string,JsonElement,string>? publish,string label,bool guarded,string status,ref string spec)
    {
        string Data(string id,string type,JsonElement value)=>publish?.Invoke(id,type,value)??JsonSerializer.Serialize(value);
        string viewport=Root(docs[0])+"__Viewport";
        string Axis(string field)=>Data(viewport+"#layout:"+field,"int",read(viewport,field));
        var layouts=new List<string>();
        var roots=new List<string>();
        var controls=new List<string>();
        var numbers=new List<int>();
        bool pictures=PictureSurface,hasScroll=false;
        bool sceneInput=ScrollSurface&&deviceCalls.Any(c=>c.Id==InputActive);
        foreach(var page in docs){
            string root=Root(page);
            string[] ids=PageButtons(page).Select(b=>Control(page,b)).ToArray();
            roots.Add(root);
            controls.Add("new string[]{"+string.Join(",",ids.Select(id=>JsonSerializer.Serialize(id)))+"}");
            numbers.AddRange(ids.Select(id=>read(id,"Id").GetInt32()));
            // Project the active screen's ownership tree, never the other
            // pages, viewport, archived rows or reusable source documents.
            var panels=new HashSet<string>(StringComparer.Ordinal){root};
            if(GameWidgets?.NestedOnly==true)
                foreach(var child in GameWidgets.ButtonParents)
                    if(GameWidgets.ScreenRoot(child,t=>read(t.ObjectId,t.FieldId))==root)panels.Add(child);
            hasScroll|=panels.Any(id=>id!=root&&read(id,"Layout").GetString() is "scroll-x" or "scroll-y" or "scroll-free");
            var parentIds=panels.Select(id=>read(id,"Id").GetInt32()).ToHashSet();
            var leaves=pictures?WidgetSchemas.Where(pair=>pair.Value is WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed&&
                parentIds.Contains(read(pair.Key,"ParentId").GetInt32())).Select(p=>p.Key):Enumerable.Empty<string>();
            if(ids.Any(id=>!panels.Contains(read(id,"Panel").GetProperty("$ref").GetString()!)))
                throw new InvalidDataException("Button placement escaped its screen");
            string payload=JsonSerializer.Serialize(panels.Order(StringComparer.Ordinal).Concat(ids).Concat(leaves.Order(StringComparer.Ordinal)).Select<string,object>(id=>{
                if(id!=root&&WidgetSchemas[id]==WidgetLayouts.Panel)
                    return new{id,typedData=referenceTypes!.ProjectContainer(id,read)};
                if(WidgetSchemas[id] is WidgetLayouts.Text or WidgetLayouts.Image or WidgetLayouts.Embed){
                    if(WidgetSchemas[id]==WidgetLayouts.Text&&!TextSurface)
                        throw new InvalidDataException("UIOrder MeasureLabel required for text");
                    if(WidgetSchemas[id]==WidgetLayouts.Embed&&!ReferenceSurface)
                        throw new InvalidDataException("UIOrder HitPath required for linked Views");
                    var data=referenceTypes!.ProjectDecoration(id,read);
                    return new{id,typedData=data,typedDataContracts=new{Id=new{origin=WidgetSchemas[id]}}};
                }
                string[] fields=["Id","Order","Width","Height","X","Y","AnchorX","AnchorY","PivotX","PivotY"];
                var typedData=fields.ToDictionary(f=>f,f=>(object)new{scalar=read(id,f).GetInt32()});
                if(id==root)typedData.Add("ParentId",new{scalar=read(id,"ParentId").GetInt32()});
                else typedData.Add("Panel",new{reference=read(id,"Panel").GetProperty("$ref").GetString()});
                if(pictures&&id!=root)typedData.Add("Image",new{scalar=read(id,"Image").GetString()});
                return new{id,typedData};
            }));
            layouts.Add(Data(root+"#placement","layout",JsonSerializer.SerializeToElement(payload)));
            spec+=WorkerSourceRecipe.Hash(payload);
        }
        if(hasScroll&&!ScrollSurface)throw new InvalidDataException("UIOrder and FrameControl scroll contracts required");
        string arrange=ScrollSurface?"calls."+PackAlias(ScrollArrange)+".Invoke(scenes[page],new[]{w,h},panelsByPage[page],controls[page],offsets[page])":
            "calls.Arrange.Invoke(scenes[page],new[]{w,h},panelsByPage[page],controls[page])";
        string scrolling=ScrollSurface?$$"""
        bool allowScroll={{Data("#scroll","bool",JsonSerializer.SerializeToElement(hasScroll))}};
        int[][] offsets=Array.ConvertAll(roots,_=>Array.Empty<int>());
        long scrollRevision=0;
        bool ScrollGesture(System.Text.Json.JsonElement tap,out bool moved){
            moved=false;
            int N(string name)=>tap.TryGetProperty(name,out var field)?field.GetInt32():0;
            int x=N("x"),y=N("y"),dx=N("wheelX"),dy=N("wheelY");
            bool wheel=dx!=0||dy!=0;
            if(!wheel){
                dx=x-N("upX");dy=y-N("upY");
                if(dx*dx+dy*dy<25)return false;
            }
            // Wheel never means tap. UIOrder resolves the nearest scroll
            // owner in the displayed frame, even when clamped at its edge.
            if(!allowScroll)return wheel;
            var next=calls.{{PackAlias(ScrollInput)}}.Invoke(snapshot,x,y,dx,dy,wheel);
            if(next.Length==0)return wheel;
            if(!System.Linq.Enumerable.SequenceEqual(offsets[page],next)){
                offsets[page]=next;lastPage=-1;scrollRevision++;moved=true;
            }
            return true;
        }
        """:"";
        string clamp=ScrollSurface?"""
                if(frame.RootElement.TryGetProperty("scroll",out var rows)){
                    var normalized=new System.Collections.Generic.List<int>();
                    foreach(var row in rows.EnumerateArray()){
                        normalized.Add(row.GetProperty("id").GetInt32());
                        normalized.Add(row.GetProperty("x").GetInt32());
                        normalized.Add(row.GetProperty("y").GetInt32());
                    }
                    offsets[page]=normalized.ToArray();
                }
        """:"";
        return $$"""
        int initialWidth={{Axis("Width")}},initialHeight={{Axis("Height")}};
        string[] roots={ {{string.Join(",",roots.Select(id=>JsonSerializer.Serialize(id)))}} };
        string[][] controls={ {{string.Join(",",controls)}} };
        int[] numbers={ {{string.Join(",",numbers)}} };
        string[] scenes={ {{string.Join(",",layouts)}} };
        var panelsByPage=Array.ConvertAll(roots,root=>new[]{root});
        {{(pictures?PictureRenderer():"")}}
        int lastPage=-1,lastWidth=0,lastHeight=0;
        string snapshot="";
        {{(LayoutBounds?PlacementBounds:"")}}
        {{scrolling}}
        int Index(int panel,int number){
            for(int i=0;i<numbers.Length;i++)if({{(pictures?"panelOwners[panel]":"page")}}==owners[i]&&numbers[i]==number)return i;
            return -1;
        }
        {{(ReferenceSurface?ReferenceHit.Replace("@HitPath",PackAlias(PathHit),StringComparison.Ordinal):"""
        int Hit(int x,int y){
            var target=calls.Hit.Invoke(snapshot,x,y);
            int i=target[2]==0&&target[1]>0?Index(target[0],target[1]):-1;
            return {{(guarded?"i>=0&&ButtonEnabled(i)?i:-1":"i")}};
        }
        """)}}
        void Paint(string text,int left,int top,int width,bool center,int x,int y,int right,int bottom){
            if(text.Length>160)text=text.Substring(0,char.IsHighSurrogate(text[159])?159:160);
            var chars=text.ToCharArray();
            for(int k=0;k<chars.Length;k++)if(char.IsControl(chars[k])||chars[k]=='\u2028'||chars[k]=='\u2029')chars[k]=' ';
            var alpha=Convert.FromBase64String(calls.Label.Invoke(new string(chars),width,center));
            BlendLabel(alpha,left,top,width,x,y,right,bottom);
        }
        void BlendLabel(byte[] alpha,int left,int top,int width,int x,int y,int right,int bottom){
            var pixels=System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.MemoryExtensions.AsSpan(scratch));
            for(int row=Math.Max(y,top);row<Math.Min(bottom,top+24);row++)
            for(int col=Math.Max(x,left);col<Math.Min(right,left+width);col++){
                int a=alpha[(row-top)*width+col-left],pos=(row*w+col)*4;
                for(int c=0;c<3;c++)pixels[pos+c]+=(byte)((255-pixels[pos+c])*a/255);
            }
        }
        void Draw(){
            bool changed=page!=lastPage||w!=lastWidth||h!=lastHeight;
            if(changed){
                snapshot={{arrange}};
                lastPage=page;lastWidth=w;lastHeight=h;
            }
            if(scratch.Length!=checked(w*h))scratch=new int[w*h];
            Array.Fill(scratch,unchecked((int)0xff312412));
            using var frame=System.Text.Json.JsonDocument.Parse(snapshot);
            {{(ScrollSurface?"if(changed){"+clamp+"}":"")}}
            // Transparent artwork follows UIOrder's paint order. Hit keeps
            // its own clipped window masks, including higher siblings.
            var layers=frame.RootElement.TryGetProperty("paint",out var paint)?paint:frame.RootElement.GetProperty("windows");
            {{(LayoutBounds?"if(reportBounds&&changed)visibleBounds=PaintBounds(frame.RootElement,layers);":"")}}
            {{(sceneInput?"bool hasInput=offsets[page].Length!=0||controls[page].Length!=0;":"")}}
            {{(ReferenceSurface?BeginComposition:"")}}
            foreach(var window in {{(ReferenceSurface?"sheet":"layers")}}.EnumerateArray())
            foreach(var control in window.GetProperty("controls").EnumerateArray()){
                int panel=window.GetProperty("id").GetInt32();
                int number=control.GetProperty("id").GetInt32();
                {{(ReferenceSurface?DrawReference:"")}}
                var regions=control.GetProperty("regions");
                {{(pictures?PaintLiteral:"")}}
                int i={{(pictures?"control.GetProperty(\"input\").GetBoolean()?Index(panel,number):-1":"Index(panel,number)")}};
                {{(pictures?"bool decoration=!control.GetProperty(\"input\").GetBoolean();if(decoration!=(i<0))":"if(i<0)")}}throw new InvalidOperationException("Unlinked control");
                {{(sceneInput&&ReferenceSurface?"if(i>=0&&regions.GetArrayLength()>0)hasInput=true;":"")}}
                var bounds=control.GetProperty("bounds");
                int left=bounds[0].GetInt32(),top=bounds[1].GetInt32(),width=bounds[2].GetInt32(),height=bounds[3].GetInt32();
                {{(pictures?PictureBounds:"")}}
                {{(ReferenceSurface?"var restore=i>=0?EnterView(i,path):null;":"")}}
                for(int n=0;n<regions.GetArrayLength();n+=4){
                    int x=regions[n].GetInt32(),y=regions[n+1].GetInt32(),length=regions[n+2].GetInt32(),bottom=y+regions[n+3].GetInt32();
                    {{(pictures?"if(!decoration){":"")}}
                    int color=unchecked((int)0xff78542b);
                    {{(guarded?"if(!ButtonEnabled(i))color=unchecked((int)0xff524941);":"")}}
                    for(int r=y;r<bottom;r++)Array.Fill(scratch,color,r*w+x,length);
                    {{(pictures?"}"+PaintPicture:"")}}
                    Paint({{label}},left,top+(height-24)/2,width,true,x,y,x+length,bottom);
                }
                {{(ReferenceSurface?"restore?.Invoke(false);":"")}}
            }
            {{(ReferenceSurface?"}":"")}}
            {{(sceneInput?"if(changed)calls."+PackAlias(InputActive)+".Invoke(loop,hasInput);":"")}}
            {{(status.Length==0?"":"void Status(string text,int x,int y,int width)=>Paint(text,x,y,width,false,0,0,w,h);"+status)}}
        }
        """;
    }
}
