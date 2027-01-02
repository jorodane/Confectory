internal sealed partial class FunctionCreation
{
    // One immutable attachment per approved resource. The runtime never
    // resolves an editor path or reads from the project's resource ledger.
    const string PictureRenderer="""
        var rasters=new System.Collections.Generic.Dictionary<string,(int W,int H,byte[] Pixels)>(StringComparer.Ordinal);
        var artwork=new System.Collections.Generic.Dictionary<(int Page,int Id),(string Source,string Fit,int[] Size,double Scale)>();
        void LoadPictures(){
            System.Text.Json.JsonDocument? manifest=null;
            try{
                for(int n=0;n<scenes.Length;n++){
                    using var scene=System.Text.Json.JsonDocument.Parse(scenes[n]);
                    var panels=new System.Collections.Generic.List<string>();
                    var leaves=new System.Collections.Generic.List<string>();
                    foreach(var row in scene.RootElement.EnumerateArray()){
                        var data=row.GetProperty("typedData");
                        if(!data.TryGetProperty("Image",out var slot)){
                            panels.Add(row.GetProperty("id").GetString()!);
                            continue;
                        }
                        leaves.Add(row.GetProperty("id").GetString()!);
                        string raw=slot.GetProperty("scalar").GetString()!;
                        if(raw.Length==0)continue;
                        using var descriptor=System.Text.Json.JsonDocument.Parse(raw);
                        string id=descriptor.RootElement.GetProperty("id").GetString()!;
                        string hash=descriptor.RootElement.GetProperty("hash").GetString()!;
                        if(!System.Text.RegularExpressions.Regex.IsMatch(id,@"\A[a-f0-9]{32}\z"))throw new InvalidOperationException("Managed picture required");
                        manifest??=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"web-resources.json")));
                        var file=manifest.RootElement.GetProperty("assets/"+id);
                        if(file.GetProperty("file").GetString()!="assets/"+id||file.GetProperty("sha256").GetString()!=hash)
                            throw new InvalidOperationException("Picture attachment changed");
                        if(!rasters.ContainsKey(id)){
                            string path=System.IO.Path.Combine(AppContext.BaseDirectory,"assets",id);
                            if(new System.IO.FileInfo(path).Length>524288)throw new InvalidOperationException("Picture budget exceeded");
                            string bytes=Convert.ToBase64String(System.IO.File.ReadAllBytes(path));
                            using var raster=System.Text.Json.JsonDocument.Parse(calls.Render.Invoke("raster",bytes,System.Text.Json.JsonSerializer.Serialize(new{hash})));
                            var pixels=raster.RootElement;
                            rasters.Add(id,(pixels.GetProperty("width").GetInt32(),pixels.GetProperty("height").GetInt32(),pixels.GetProperty("rgba").GetBytesFromBase64()));
                        }
                        System.Text.Json.JsonElement Scalar(string name)=>data.GetProperty(name).GetProperty("scalar");
                        bool leaf=row.TryGetProperty("typedDataContracts",out _);
                        string fit=leaf?Scalar("ImageFit").GetString()!:"contain";
                        double scale=!leaf||fit!="fixed"&&Scalar("SizeToContent").GetBoolean()?1:Scalar("ImageScale").GetDouble();
                        int[] size=leaf?new[]{Scalar("ImageDisplayWidth").GetInt32(),Scalar("ImageDisplayHeight").GetInt32()}:new[]{1,1};
                        artwork.Add((n,Scalar("Id").GetInt32()),(id,fit,size,scale));
                    }
                    panelsByPage[n]=panels.ToArray();
                    controls[n]=leaves.ToArray();
                }
            }finally{manifest?.Dispose();}
        }
        LoadPictures();
        """;
    const string PictureBounds="""
        int[]? area=null;
        (int W,int H,byte[] Pixels) bitmap=default;
        if(artwork.TryGetValue((page,control.GetProperty("id").GetInt32()),out var picture)){
            bitmap=rasters[picture.Source];
            area=calls.ImageBounds.Invoke(new[]{left,top,width,height},new[]{bitmap.W,bitmap.H},picture.Fit,picture.Size,picture.Scale);
        }
        """;
    const string PaintPicture="""
        if(area!=null){
            var bytes=System.Runtime.InteropServices.MemoryMarshal.AsBytes(System.MemoryExtensions.AsSpan(scratch));
            int right=Math.Min(x+length,area[0]+area[2]),end=Math.Min(bottom,area[1]+area[3]);
            for(int r=Math.Max(y,area[1]);r<end;r++)
            for(int col=Math.Max(x,area[0]);col<right;col++){
                int src=((r-area[1])*bitmap.H/area[3]*bitmap.W+(col-area[0])*bitmap.W/area[2])*4,dst=(r*w+col)*4;
                int a=bitmap.Pixels![src+3];
                for(int ch=0;ch<3;ch++)bytes[dst+ch]=(byte)((bitmap.Pixels[src+ch]*a+bytes[dst+ch]*(255-a)+127)/255);
            }
        }
        if(decoration)continue;
        """;
}
