using System.Text.Json;

internal sealed partial class FunctionCreation
{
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
        bool pictures=PictureSurface;
        foreach(var page in docs){
            string root=Root(page);
            string[] ids=PageButtons(page).Select(b=>Control(page,b)).ToArray();
            roots.Add(root);
            controls.Add("new string[]{"+string.Join(",",ids.Select(id=>JsonSerializer.Serialize(id)))+"}");
            numbers.AddRange(ids.Select(id=>read(id,"Id").GetInt32()));
            // Reuse the ordinary layout declarations and their confirmed
            // fields. An image belongs to one canvas and never owns a call.
            var leaves=pictures?WidgetSchemas.Where(pair=>pair.Value==WidgetLayouts.Image&&
                read(pair.Key,"ParentId").GetInt32()==read(root,"Id").GetInt32()).Select(p=>p.Key).Order(StringComparer.Ordinal):Enumerable.Empty<string>();
            string payload=JsonSerializer.Serialize(ids.Prepend(root).Concat(leaves).Select<string,object>(id=>{
                if(WidgetSchemas[id]==WidgetLayouts.Image){
                    var data=referenceTypes!.ProjectImage(id,read);
                    return new{id,typedData=data,typedDataContracts=new{Id=new{origin=WidgetLayouts.Image}}};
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
        return $$"""
        int initialWidth={{Axis("Width")}},initialHeight={{Axis("Height")}};
        string[] roots={ {{string.Join(",",roots.Select(id=>JsonSerializer.Serialize(id)))}} };
        string[][] controls={ {{string.Join(",",controls)}} };
        int[] numbers={ {{string.Join(",",numbers)}} };
        string[] scenes={ {{string.Join(",",layouts)}} };
        {{(pictures?PictureRenderer:"")}}
        int lastPage=-1,lastWidth=0,lastHeight=0;
        string snapshot="";
        int Index(int number){
            for(int i=0;i<numbers.Length;i++)if(owners[i]==page&&numbers[i]==number)return i;
            return -1;
        }
        int Hit(int x,int y){
            var target=calls.Hit.Invoke(snapshot,x,y);
            int i=target[2]==0?Index(target[1]):-1;
            return {{(guarded?"i>=0&&ButtonEnabled(i)?i:-1":"i")}};
        }
        void Paint(string text,int left,int top,int width,bool center,int x,int y,int right,int bottom){
            if(text.Length>160)text=text.Substring(0,char.IsHighSurrogate(text[159])?159:160);
            var chars=text.ToCharArray();
            for(int k=0;k<chars.Length;k++)if(char.IsControl(chars[k])||chars[k]=='\u2028'||chars[k]=='\u2029')chars[k]=' ';
            var alpha=Convert.FromBase64String(calls.Label.Invoke(new string(chars),width,center));
            var pixels=System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.MemoryExtensions.AsSpan(scratch));
            for(int row=Math.Max(y,top);row<Math.Min(bottom,top+24);row++)
            for(int col=Math.Max(x,left);col<Math.Min(right,left+width);col++){
                int a=alpha[(row-top)*width+col-left],pos=(row*w+col)*4;
                for(int c=0;c<3;c++)pixels[pos+c]+=(byte)((255-pixels[pos+c])*a/255);
            }
        }
        void Draw(){
            if(page!=lastPage||w!=lastWidth||h!=lastHeight){
                snapshot=calls.Arrange.Invoke(scenes[page],new[]{w,h},new[]{roots[page]},controls[page]);
                lastPage=page;lastWidth=w;lastHeight=h;
            }
            if(scratch.Length!=checked(w*h))scratch=new int[w*h];
            Array.Fill(scratch,unchecked((int)0xff312412));
            using var frame=System.Text.Json.JsonDocument.Parse(snapshot);
            foreach(var window in frame.RootElement.GetProperty("windows").EnumerateArray())
            foreach(var control in window.GetProperty("controls").EnumerateArray()){
                int i=Index(control.GetProperty("id").GetInt32());
                {{(pictures?"bool decoration=!control.GetProperty(\"input\").GetBoolean();if(decoration!=(i<0))":"if(i<0)")}}throw new InvalidOperationException("Unlinked control");
                var bounds=control.GetProperty("bounds");
                int left=bounds[0].GetInt32(),top=bounds[1].GetInt32(),width=bounds[2].GetInt32(),height=bounds[3].GetInt32();
                {{(pictures?PictureBounds:"")}}
                var regions=control.GetProperty("regions");
                for(int n=0;n<regions.GetArrayLength();n+=4){
                    int x=regions[n].GetInt32(),y=regions[n+1].GetInt32(),length=regions[n+2].GetInt32(),bottom=y+regions[n+3].GetInt32();
                    {{(pictures?"if(!decoration){":"")}}
                    int color=unchecked((int)0xff78542b);
                    {{(guarded?"if(!ButtonEnabled(i))color=unchecked((int)0xff524941);":"")}}
                    for(int r=y;r<bottom;r++)Array.Fill(scratch,color,r*w+x,length);
                    {{(pictures?"}"+PaintPicture:"")}}
                    Paint({{label}},left,top+(height-24)/2,width,true,x,y,x+length,bottom);
                }
            }
            {{(status.Length==0?"":"void Status(string text,int x,int y,int width)=>Paint(text,x,y,width,false,0,0,w,h);"+status)}}
        }
        """;
    }
}
