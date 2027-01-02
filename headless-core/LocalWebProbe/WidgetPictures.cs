internal sealed partial class FunctionCreation
{
    // One immutable attachment per approved resource. The runtime never
    // resolves an editor path or reads from the project's resource ledger.
    string PictureRenderer()=>$$"""
        // Text and pictures share the leaf list, but only buttons own an input.
        // Cache one mask per actual panel/control pair, replacing it on resize.
        var literals=new System.Collections.Generic.Dictionary<(int Panel,int Id),(string Text,int Width,byte[]? Mask)>();
        var rasters=new System.Collections.Generic.Dictionary<string,(int W,int H,byte[] Pixels)>(StringComparer.Ordinal);
        var panelOwners=new System.Collections.Generic.Dictionary<int,int>();
        var artwork=new System.Collections.Generic.Dictionary<(int Page,int Id),(string Source,string Fit,int[] Size,double Scale)>();
        void LoadPictures(){
            System.Text.Json.JsonDocument? manifest=null;
            try{
                var links=Array.ConvertAll(roots,_=>new System.Collections.Generic.HashSet<int>());
                for(int n=0;n<scenes.Length;n++){
                    using var scene=System.Text.Json.JsonDocument.Parse(scenes[n]);
                    var panels=new System.Collections.Generic.List<string>();
                    var leaves=new System.Collections.Generic.List<string>();
                    System.Text.Json.Nodes.JsonArray? measured=null;
                    int position=-1;
                    foreach(var row in scene.RootElement.EnumerateArray()){
                        position++;
                        var data=row.GetProperty("typedData");
                        if(!data.TryGetProperty("Image",out var slot)){
                            if(data.TryGetProperty("Text",out var line)){
                                var key=(data.GetProperty("ParentId").GetProperty("scalar").GetInt32(),data.GetProperty("Id").GetProperty("scalar").GetInt32());
                                string text=line.GetProperty("scalar").GetString()!;
                                literals.Add(key,(text,0,null));
                                leaves.Add(row.GetProperty("id").GetString()!);
                                if(data.TryGetProperty("Sizing",out var sizing)&&sizing.GetProperty("scalar").GetString()=="content"){
                                    measured??=System.Text.Json.Nodes.JsonNode.Parse(scenes[n])!.AsArray();
                                    {{(TextSurface?"measured[position]![\"labelPixels\"]=System.Text.Json.JsonSerializer.SerializeToNode(calls."+PackAlias(MeasureText)+".Invoke(text,Array.Empty<int>()));":"throw new InvalidOperationException();")}}
                                }
                                continue;
                            }
                            if(data.TryGetProperty("SourceUI",out var edge)){
                                int source=Array.IndexOf(roots,edge.GetProperty("reference").GetString());
                                if(source<0||source==n)throw new InvalidOperationException("Unlinked UI document");
                                links[n].Add(source);
                                leaves.Add(row.GetProperty("id").GetString()!);
                                continue;
                            }
                            panelOwners.Add(data.GetProperty("Id").GetProperty("scalar").GetInt32(),n);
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
                    if(measured!=null)scenes[n]=measured.ToJsonString();
                    panelsByPage[n]=panels.ToArray();
                    controls[n]=leaves.ToArray();
                }
                // Produce each reachable declaration once, regardless of the number
                // of occurrences. Only the active root is a top-level window.
                var original=(string[])scenes.Clone();
                var panelIds=(string[][])panelsByPage.Clone();
                var leafIds=(string[][])controls.Clone();
                for(int n=0;n<scenes.Length;n++){
                    if(links[n].Count==0)continue;
                    var seen=new System.Collections.Generic.HashSet<int>{n};
                    var panels=new System.Collections.Generic.List<string>(panelIds[n]);
                    var leaves=new System.Collections.Generic.List<string>(leafIds[n]);
                    var rows=System.Text.Json.Nodes.JsonNode.Parse(original[n])!.AsArray();
                    void Include(int child){
                        if(child==n)throw new InvalidOperationException("Recursive UI document");
                        if(!seen.Add(child))return;
                        panels.AddRange(panelIds[child]);leaves.AddRange(leafIds[child]);
                        foreach(var row in System.Text.Json.Nodes.JsonNode.Parse(original[child])!.AsArray()){
                            var copy=row!.DeepClone();
                            if(copy["id"]!.GetValue<string>()==roots[child])
                                copy["typedData"]!["DocumentTitle"]=new System.Text.Json.Nodes.JsonObject{["scalar"]=roots[child]};
                            rows.Add(copy);
                        }
                        foreach(int nested in links[child])Include(nested);
                    }
                    foreach(int child in links[n])Include(child);
                    panelsByPage[n]=panels.ToArray();controls[n]=leaves.ToArray();scenes[n]=rows.ToJsonString();
                }
            }finally{manifest?.Dispose();}
        }
        LoadPictures();
        """;
    const string PaintLiteral="""
        if(literals.TryGetValue((panel,number),out var line)){
            if(control.GetProperty("input").GetBoolean())throw new InvalidOperationException("Unexpected text input");
            if(line.Text.Length==0||regions.GetArrayLength()==0)continue;
            var rect=control.GetProperty("bounds");
            int span=rect[2].GetInt32();
            if(span<=8)continue;
            var mask=line.Mask;
            if(mask==null||span!=line.Width){
                mask=Convert.FromBase64String(calls.Label.Invoke(line.Text,span,false));
                literals[(panel,number)]=(line.Text,span,mask);
            }
            int baseline=rect[1].GetInt32()+(rect[3].GetInt32()-24)/2;
            for(int k=0;k<regions.GetArrayLength();k+=4){
                int l=regions[k].GetInt32(),t=regions[k+1].GetInt32();
                BlendLabel(mask,rect[0].GetInt32(),baseline,span,l,t,l+regions[k+2].GetInt32(),t+regions[k+3].GetInt32());
            }
            continue;
        }
        """;
    const string PictureBounds="""
        int[]? area=null;
        (int W,int H,byte[] Pixels) bitmap=default;
        if(artwork.TryGetValue((panelOwners[panel],number),out var picture)){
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
