using System.Text.Json;
using Confectory.Headless.Core;

internal sealed partial class FunctionCreation
{
    internal const string DisplayField="StatusLabels";
    // The original v1 screen receipt did not create this optional field. Its
    // empty default is a schema value at version zero, on replay and live.
    internal RevisionChange? DisplayDefault(RevisionCommit c)
    {
        if(installed is null||(!UsesExistingAction(c)&&!IsScreenMarker(c.Changes[0].Target)&&!InitialTemplate(c)&&c.WorkerOrigin?.Helper!="local-mcp")||
           !IsScreenMarker(c.Changes[0].Target)&&!c.Changes.Any(r=>r.Target.FieldId==WidgetMarker))return null;
        var root=c.Changes.FirstOrDefault(r=>r.Target.FieldId=="DocumentTitle"&&r.BaseVersion==0)?.Target.ObjectId;
        return root!=null&&IsGameRoot(root)?new(new(root,DisplayField),0,JsonSerializer.SerializeToElement("[]")):null;
    }

    internal string? Navigation(JsonElement v)=>Shape(v,"$ref","navigate")&&
        v.GetProperty("navigate").ValueKind==JsonValueKind.True&&StringAt(v,"$ref") is {} screen&&IsGameRoot(screen)?screen:null;
    bool BoundAction(JsonElement v)=>Navigation(v)!=null||ResolveCall(v)!=null;
    sealed record Display(string Id,string State,string Type,int X,int Y,int Width,string Format);
    Display[]? Displays(JsonElement value)
    {
        if(value.ValueKind!=JsonValueKind.String||value.GetString() is not {Length:<=4096} text)return null;
        try{
            using var doc=JsonDocument.Parse(text,new(){MaxDepth=3});
            if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.GetArrayLength()>6)return null;
            var items=new List<Display>();
            foreach(var row in doc.RootElement.EnumerateArray()){
                if(!Shape(row,"id","state","type","x","y","width","format")||
                   StringAt(row,"id") is not {} id||!ScreenName(id)||
                   StringAt(row,"state") is not {} source||!StateTypes.Contains(StringAt(row,"type"))||
                   StateName(source,StringAt(row,"type")!)==null||
                   StringAt(row,"format") is not {} fmt||!SafeLabel(fmt)||fmt.Split("{value}").Length!=2||
                   fmt.Replace("{value}","").IndexOfAny(['{','}'])>=0)return null;
                int Pos(string name)=>row.GetProperty(name).ValueKind==JsonValueKind.Number&&row.GetProperty(name).TryGetInt32(out int n)?n:-1;
                int x=Pos("x"),y=Pos("y"),w=Pos("width");
                if(LayoutSurface?x is <0 or >=8192||y is <0 or >=8192||w is <1 or >8192:x is <0 or >416||w<64||w>480-x||y is <5 or >276||
                    items.Any(d=>id==d.Id||x<d.X+d.Width&&x+w>d.X&&Math.Abs(d.Y-y)<24))return null;
                items.Add(new(id,source,ValueType(source),x,y,w,fmt));
            }
            return items.ToArray();
        }catch(Exception ex) when(ex is JsonException or InvalidOperationException){return null;}
    }
    static bool Fits(Display[] list,int y,int height)=>!list.Any(d=>d.Y<y+height&&d.Y+24>y);
    bool DisplaySpace(Panel p,JsonElement labels,int[] tops)=>Displays(labels) is {} list&&
        (LayoutSurface||tops.Select((y,i)=>Fits(list,y,Height(p,i))).All(fits=>fits));
    internal bool CanDisplay(string root,JsonElement value,RevisionJournal journal)=>
        AllPages().FirstOrDefault(p=>Root(p)==root) is {} page&&DisplaySpace(page,value,
            PageButtons(page).Select(b=>journal.Get(new(Control(page,b),"Y")).Value.GetInt32()).ToArray());

    // The same value formatter feeds the terminal and the UIOrder text mask.
    // Each row is a read only overlay. Hit testing never includes text.
    (string Render,string Extra) DisplayCode(Panel[] docs,Func<string,string,JsonElement> read,Func<string,string,JsonElement,string>? publish)
    {
        static string Q(string s)=>JsonSerializer.Serialize(s);
        var render=new List<string>();var captions=new List<string>();
        for(int n=0;n<docs.Length;n++){
            var p=docs[n];
            var items=Displays(read(Root(p),DisplayField))??throw new InvalidDataException("Missing display state");
            if(items.Length==0)continue;
            var draw=new List<string>();var words=new List<string>();
            foreach(var d in items){
                var symbol=StateName(d.State,d.Type)!;
                string v=StateText("state_"+symbol,d.Type);
                var parts=d.Format.Split("{value}");
                string Data(string field,object value)=>publish?.Invoke(Root(p)+"#label:"+draw.Count+":"+field,value is int?"int":"string",JsonSerializer.SerializeToElement(value))??JsonSerializer.Serialize(value);
                string word=Data("prefix",parts[0])+"+("+v+")+"+Data("suffix",parts[1]);
                words.Add(word);
                draw.Add($"Status({word},{Data("x",d.X)},{Data("y",d.Y)},{Data("width",d.Width)});");
            }
            render.Add($"case {n}: {string.Join(" ",draw)} break;");
            captions.Add(n+" => "+Q(" / ")+"+"+string.Join("+"+Q(" / ")+"+",words));
        }
        if(LayoutSurface)return (render.Count==0?"":"switch(page){"+string.Join(" ",render)+"}",
            captions.Count==0?"":"+(page switch {"+string.Join(",",captions)+",_=>\"\"})");
        if(render.Count==0)return ("Text(Caption(),h/6-12);","");
        return ("""
        void Status(string text,int x,int y,int width){
            x=x*w/480;y=y*(h-24)/276;width=Math.Clamp(width*w/480,1,w-x);
            // Dynamic strings can come from approved functions. Bound and
            // sanitize only the raster preview, never the underlying value.
            if(text.Length>160)text=text.Substring(0,char.IsHighSurrogate(text[159])?159:160);
            var chars=text.ToCharArray();
            for(int k=0;k<chars.Length;k++)if(char.IsControl(chars[k])||chars[k]=='\u2028'||chars[k]=='\u2029')chars[k]=' ';
            var alpha=Convert.FromBase64String(calls.Label.Invoke(new string(chars),width,false));
            for(int i=0;i<alpha.Length;i++){
                int pos=((y+i/width)*w+x+i%width)*4;
                for(int c=0;c<3;c++)pixels[pos+c]+=(byte)((255-pixels[pos+c])*alpha[i]/255);
            }
        }
        switch(page){
        """+string.Join(" ",render)+"default: Text(Caption(),h/6-12);break;}",
        "+(page switch {"+string.Join(",",captions)+",_=>\"\"})");
    }
}
