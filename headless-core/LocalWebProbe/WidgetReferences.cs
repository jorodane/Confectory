internal sealed partial class FunctionCreation
{
    // UIOrder owns clipping, the placement identity and coordinate transforms.
    // The key contains the complete ordered path, never a title or a raster ID.
    const string ReferenceHit="""
        (int Button,string Path) ResolveTap(System.Text.Json.JsonElement tap){
            int[] At(string x,string y)=>calls.@HitPath.Invoke(snapshot,tap.GetProperty(x).GetInt32(),tap.GetProperty(y).GetInt32());
            var hit=At("x","y");
            if(hit[2]!=0||hit[1]<=0||!System.Linq.Enumerable.SequenceEqual(hit,At("upX","upY")))return (-1,"");
            string path="";
            for(int i=3;i<hit.Length;i+=2)path+=hit[i]+"/"+hit[i+1]+"/";
            return (Index(hit[0],hit[1]),path);
        }
        """;

    // Page state is local to the occurrence. Explicit bindings to other game
    // objects still refer to their actual instances. Only the frame thread
    // enters this scope, including while publishing a completed invocation.
    string ViewScopes(Panel[] docs,bool guarded)
    {
        var cases=new System.Text.StringBuilder();
        var seeds=new System.Text.StringBuilder();
        for(int n=0;n<docs.Length;n++){
            var page=docs[n];
            if(!page.HasState){cases.AppendLine($"case {n}:return null;");continue;}
            var state="state_"+DefaultSymbol(page);
            string Copy(string value)=>page.Type.EndsWith("[]",StringComparison.Ordinal)?
                "("+page.Type+")"+value+".Clone()":value;
            seeds.AppendLine($"var seed{n}={Copy(state)};");
            cases.AppendLine($$"""
                case {{n}}:{
                    var previous={{state}};
                    {{state}}=localValues.TryGetValue(path,out var saved)?({{page.Type}})saved:{{Copy("seed"+n)}};
                    return commit=>{
                        if(commit)localValues[path]={{state}};
                        {{state}}=previous;
                    };
                }
                """);
        }
        return $$"""
        {{seeds}}
        var localValues=new System.Collections.Generic.Dictionary<string,object>(StringComparer.Ordinal);
        string activePath="";
        Action<bool>? EnterView(int index,string path){
            if(path.Length==0)return null;
            switch(owners[index]){
                {{cases}}
                default:throw new InvalidOperationException("Unknown View");
            }
        }
        bool Available(int index,int screen,string path){
            if(index<0||screen!=page||path.Length==0&&owners[index]!=page)return false;
            {{(guarded?"var restore=EnterView(index,path);bool allowed=ButtonEnabled(index);restore?.Invoke(false);return allowed;":"return true;")}}
        }
        """;
    }

    // One common painter for the screen and its child surfaces. Identical,
    // untouched occurrences can share pixels for the duration of this draw.
    const string BeginComposition="""
        long cacheBudget=8847360;
        var surfaces=new System.Collections.Generic.Dictionary<int,int[]>();
        Layers(layers,"");
        void Layers(System.Text.Json.JsonElement sheet,string path){
        """;
    const string DrawReference="""
        if(control.TryGetProperty("sourcePanel",out var sourcePanel)){
            int key=control.TryGetProperty("surface",out var variant)?variant.GetInt32():sourcePanel.GetInt32();
            var source=frame.RootElement.GetProperty("sources").GetProperty(key.ToString(System.Globalization.CultureInfo.InvariantCulture));
            int sw=source.GetProperty("w").GetInt32(),sh=source.GetProperty("h").GetInt32();
            string child=path+panel+"/"+number+"/";
            bool shared=!activePath.StartsWith(child,StringComparison.Ordinal)&&
                !System.Linq.Enumerable.Any(localValues.Keys,p=>p.StartsWith(child,StringComparison.Ordinal));
            if(!surfaces.TryGetValue(key,out var pixels)||!shared){
                var outer=scratch;int stride=w;
                pixels=scratch=new int[checked(sw*sh)];w=sw;
                Array.Fill(scratch,unchecked((int)0xff312412));
                Layers(source.GetProperty("layers"),child);
                scratch=outer;w=stride;
                if(shared&&pixels.Length<=cacheBudget){
                    cacheBudget-=pixels.Length;
                    surfaces.Add(key,pixels);
                }
            }
            var b=control.GetProperty("bounds");
            int ox=b[0].GetInt32(),oy=b[1].GetInt32(),dw=b[2].GetInt32(),dh=b[3].GetInt32();
            var clip=control.GetProperty("regions");
            for(int k=0;k<clip.GetArrayLength();k+=4){
                int l=clip[k].GetInt32(),t=clip[k+1].GetInt32(),r=l+clip[k+2].GetInt32(),end=t+clip[k+3].GetInt32();
                for(int row=t;row<end;row++){
                    int v=(int)((2L*(row-oy)+1)*sh/(2L*dh));
                    for(int col=l;col<r;col++){
                        int u=(int)((2L*(col-ox)+1)*sw/(2L*dw));
                        scratch[row*w+col]=pixels[v*sw+u];
                    }
                }
            }
            continue;
        }
        """;
}
