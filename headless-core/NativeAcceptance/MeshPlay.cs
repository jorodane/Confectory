using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task MeshPlay()=>RootRig(true,true,true,true,true,play:true);

    // Supply an ordinary UIOrder View and pressed binding to the empty
    // visual project. All Rig / Part / Motion content is authored in Home.
    void LinkMeshView(string source,bool character)
    {
        foreach(var (folder,ns) in new[]{("runtime-base","RuntimeBase"),("base-ui","BaseUI"),
            ("window-placement","WindowPlacement"),("ui-order","UIOrder"),
            ("frame-control","FrameControl"),("run-surface","RunSurface")}){
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(path)),File.ReadAllBytes(path));
            Append(source,"project.cproj",$"""registry Confectory.{ns} "packs/{folder}/pack.cpack"; dependency Confectory.{ns} version "0.1.0";""");
        }
        string sample=Path.Combine(tools.Repo,"examples","widget-screens");
        foreach(string name in new[]{"Compact","Left","Start","Primary","Input","Context","ActivateBody","Activate"}){
            string file=name+(name=="Activate"?".csbody":".celem");
            string body=File.ReadAllText(Path.Combine(sample,file)).Replace("Sample.Screens::","Example.RigAsset::");
            if(name=="Compact")body=body.Replace("Width = 300","Width = 480").Replace("Height = 180","Height = 300");
            if(name=="Left")body=body.Replace("Width = 120","Width = 480").Replace("Height = 100","Height = 300");
            if(name=="Start")body=body.Replace("Width = 50;","Width = 400;").Replace("Height = 50;","Height = 252;");
            Write(source,file,body);
            if(name=="Activate")continue;
            string kind=name switch{"Input"=>"module","ActivateBody"=>"implementation",_=>"object"};
            Append(source,"project.cproj",$"""element {name} {kind} "{file}";"""+(kind=="object"&&name!="Context"?" always Example.RigAsset::"+name+";":""));
        }
        Append(source,"MainBody.celem","""
            import Confectory.MeshAuthoring::Draw as Draw (string,string,double[],double,int[],int[],int[],int[]) -> int[];
            import Confectory.UIOrder::Arrange as Arrange (string,int[],string[],string[]) -> string;
            import Confectory.UIOrder::Hit as Hit (string,int,int) -> int[];
            import Confectory.UIOrder::Activate as Activate (int) -> int in Example.RigAsset::Context;
            import Confectory.FrameControl::Open as Open () -> string;
            import Confectory.FrameControl::Begin as Begin (string) -> int;
            import Confectory.FrameControl::Complete as Complete (string) -> void;
            import Confectory.FrameControl::Close as Close (string) -> void;
            import Confectory.FrameControl::EnableInput as EnableInput (string,string[]) -> void;
            import Confectory.FrameControl::EnableTap as EnableTap (string) -> void;
            import Confectory.FrameControl::WaitInput as WaitInput (string,int) -> void;
            import Confectory.FrameControl::TakeInput as TakeInput (string) -> string;
            import Confectory.RunSurface::OpenCustom as Surface (string) -> string;
            import Confectory.RunSurface::ConfigureSize as Configure (string,int,int) -> void;
            import Confectory.RunSurface::RequestedSize as Size (string) -> int[];
            import Confectory.RunSurface::PresentWords as Present (string,int,int,int[],string,long) -> long;
            import Confectory.RunSurface::Close as Detach (string) -> void;
            """);
        string mainBody=Path.Combine(source,"MainBody.csbody");
        string program=File.ReadAllText(mainBody);
        Write(source,"MainBody.csbody",program.Insert(program.IndexOf("}finally{R(instance",StringComparison.Ordinal),"""
            var elements=catalog.RootElement.GetProperty("elements");
            System.Text.Json.JsonElement Field(string name,string field)=>System.Linq.Enumerable.Single(elements.EnumerateArray(),
                e=>e.GetProperty("id").GetString()=="Example.RigAsset::"+name).GetProperty("typedData").GetProperty(field).GetProperty("scalar");
            string trigger=Field("Primary","KeyCode").GetString()!;
            string rig=Read(owner);
            var action=System.Text.Json.Nodes.JsonNode.Parse(rig)!["actions"]![0]!;
            string motion=action["id"]!.ToString();
            var closing=System.Threading.Tasks.Task.Factory.StartNew(()=>{
                try{using var reader=Console.OpenStandardInput();reader.ReadByte();}catch(System.IO.IOException){}
            },System.Threading.CancellationToken.None,System.Threading.Tasks.TaskCreationOptions.LongRunning,System.Threading.Tasks.TaskScheduler.Default);
            string loop=calls.Open.Invoke(),surface="";
            try{
                calls.EnableInput.Invoke(loop,new[]{trigger});calls.EnableTap.Invoke(loop);
                surface=calls.Surface.Invoke(loop);
                calls.Configure.Invoke(surface,Field("Compact","Width").GetInt32(),Field("Compact","Height").GetInt32());
                int width=0,height=0,serial=0;
                int[] bounds={},regions={},background={};
                string snapshot="",layout="";
                long basis=0;
                var clock=new System.Diagnostics.Stopwatch();
                bool playing=false;
                while(!closing.IsCompleted){
                    calls.WaitInput.Invoke(loop,16);
                    if(calls.Begin.Invoke(loop)==0)continue;
                    var size=calls.Size.Invoke(surface);
                    using var input=System.Text.Json.JsonDocument.Parse(calls.TakeInput.Invoke(loop));
                    bool resized=size[0]!=width||size[1]!=height;
                    bool start=input.RootElement.TryGetProperty("key",out var pressed)&&pressed.GetString()==trigger;
                    if(!resized&&input.RootElement.TryGetProperty("tap",out var tap)&&tap.GetProperty("layout").GetString()==layout){
                        bool Hit(string x,string y){
                            var pair=calls.Hit.Invoke(snapshot,tap.GetProperty(x).GetInt32(),tap.GetProperty(y).GetInt32());
                            return pair[2]==0&&pair[0]==Field("Left","Id").GetInt32()&&pair[1]==Field("Start","Id").GetInt32();
                        }
                        start=Hit("x","y")&&Hit("upX","upY");
                    }
                    if(start){serial=calls.Activate.Invoke(serial);clock.Restart();playing=true;}
                    if(resized){
                        width=size[0];height=size[1];
                        background=new int[width*height];Array.Fill(background,unchecked((int)0xff2d2314));
                        snapshot=calls.Arrange.Invoke(elements.GetRawText(),size,new[]{"Example.RigAsset::Left"},new[]{"Example.RigAsset::Start"});
                        using var tree=System.Text.Json.JsonDocument.Parse(snapshot);
                        var slot=tree.RootElement.GetProperty("windows")[0].GetProperty("controls")[0];
                        bounds=System.Text.Json.JsonSerializer.Deserialize<int[]>(slot.GetProperty("bounds"))!;
                        regions=System.Text.Json.JsonSerializer.Deserialize<int[]>(slot.GetProperty("regions"))!;
                        layout=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(snapshot)));
                    }
                    int[] pixels=Array.Empty<int>();
                    if(resized||playing){
                        double seconds=clock.Elapsed.TotalSeconds;
                        string pose=calls.Evaluate.Invoke(rig,motion,seconds,false);
                        using var sample=System.Text.Json.JsonDocument.Parse(pose);
                        if(seconds>=sample.RootElement.GetProperty("duration").GetDouble()){clock.Stop();playing=false;}
                        var mesh=calls.Assemble.Invoke(doc,pose,filesJson);
                        pixels=calls.Draw.Invoke(mesh,CAMERA,size,bounds,regions,background);
                        basis=0;
                    }
                    basis=calls.Present.Invoke(surface,width,height,pixels,layout,basis);
                    calls.Complete.Invoke(loop);
                }
            }finally{if(surface.Length!=0)calls.Detach.Invoke(surface);calls.Close.Invoke(loop);}
            """.Replace("CAMERA",character?""" "top",new double[]{.2,0,1},116d """:""" "front",new double[]{3.5,1.5,0},60d """)));
    }

    async Task CheckMeshPlay(HomeHost host,Page page,string job,string parts,bool character,int revision)
    {
        string state="editors.get('assembly').jobs.find(j=>j.id==="+J(job)+").state";
        await page.Wait(state+"==='running'||"+state+"==='failed'||"+state+"==='completed'",180);
        That((await page.Eval(state)).S()=="running","Mesh Play failed "+host.FailureReason(job));
        // Reference pixels come from the existing editor renderer, at a
        // fixed world scale. Neither the model nor the game reads this canvas.
        async Task<string> Reference(double time){
            var code="""
                (async()=>{
                    const source=await call('/api/rig/preview',{parts:true,id:PART,action:'Open',time:TIME,plane:'front',loop:false});
                    const {drawMotionLayer}=await import('./rig-attachment.js');
                    const out=document.createElement('canvas');out.width=480;out.height=300;
                    const ctx=out.getContext('2d');ctx.fillStyle='#14232d';ctx.fillRect(0,0,480,300);
                    const slot=document.createElement('canvas');slot.width=400;slot.height=252;
                    drawMotionLayer(slot,{motionAttachment:source.attachment,projected:{plane:PLANE}},p=>[200+(p.x-CX)*SCALE,126-(p.y-CY)*SCALE]);
                    ctx.drawImage(slot,40,24);
                    return Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',ctx.getImageData(0,0,480,300).data)),x=>x.toString(16).padStart(2,'0')).join('');
                })()
                """.Replace("PART",J(parts)).Replace("TIME",J(time)).Replace("PLANE",J(character?"top":"front"))
                .Replace("CX",character?".2":"3.5").Replace("CY",character?"1":"1.5").Replace("SCALE",character?"116":"60");
            return (await page.Eval("document.querySelector('iframe[data-project=assembly]').contentWindow.eval("+J(code)+")")).S();
        }
        var first=await Reference(0);var last=await Reference(1);
        That(first!=last,"Reference frames did not change");
        string? player=null;
        for(int i=0;i<100&&player is null;i++){
            var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
            player=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
            if(player is null)await Task.Delay(100);
        }
        That(player!=null,"Missing detached player after Run");
        var session=(await browser.Send("Target.attachToTarget",new{targetId=player,flatten=true}))["sessionId"].S();
        await using var game=new Page(browser,session,null);
        await browser.Send("Page.bringToFront",session:session);
        // The window title can arrive before Chromium has installed the
        // document's execution context. Observe the main frame before
        // evaluating readiness. Never replay a game input.
        string main=(await browser.Send("Page.getFrameTree",session:session))["frameTree"]!["frame"]!["id"].S();
        bool ready=false;
        void Context(JsonNode message){
            if(message["method"].S()=="Runtime.executionContextCreated"&&
                message["params"]!["context"]!["auxData"] is {} info&&
                info["isDefault"]?.GetValue<bool>()==true&&info["frameId"].S()==main)ready=true;
        }
        await browser.Send("Runtime.enable",session:session,observe:Context);
        var timer=System.Diagnostics.Stopwatch.StartNew();
        while(!ready&&timer.Elapsed.TotalSeconds<20){
            await Task.Delay(50);
            await browser.Send("Page.getFrameTree",session:session,observe:Context);
        }
        await browser.Send("Runtime.disable",session:session);
        That(ready,"Missing Play document execution context");
        await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
            "&&document.readyState==='complete'&&typeof runOutput!=='undefined'&&runOutput?.surfaceCursor&&canvas.width===480&&canvas.height===300",60);
        const string digest="Array.from(new Uint8Array(await crypto.subtle.digest('SHA-256',canvas.getContext('2d').getImageData(0,0,480,300).data)),x=>x.toString(16).padStart(2,'0')).join('')";
        async Task Compare(string expected,string label){
            string actual=(await game.Eval("(async()=>"+digest+")()")).S();
            await game.Capture(Path.Combine(tools.Evidence,$"mesh-{revision}-{label}.png"));
            That(expected==actual,$"Mesh {label} expected {expected} actual {actual}");
            Console.WriteLine($"Mesh Play r{revision} {label} RGBA {actual}");
        }
        await Compare(first,"start");
        const string size="document.querySelector('[data-run-resolution]')";
        await game.PointerClick("document.querySelector('[data-run-developer]')");
        await game.Wait("runOutput?.view?.presets!==undefined&&runOutput.resize&&"+
            "runOutput.sizeReady===runOutput.resize.publisher&&!"+size+".disabled");
        That((await game.Eval(size+".value")).S()=="auto","A previous Play changed the new window");
        if(revision==9){
            await game.Fill(size,"custom");
            await game.Fill("document.querySelector('[data-run-preset-name]')","  Model <A>  ");
            await game.PointerClick("document.querySelector('[data-run-preset-save]')");
            await game.Wait(size+".value.startsWith('preset:')&&!runOutput.editingPreset");
        }
        string preset=(await game.Eval(size+".querySelector('optgroup[label=\"등록한 해상도\"] option')?.value")).S();
        That(preset.StartsWith("preset:",StringComparison.Ordinal),"Private preset did not survive detached Play");
        await game.Fill(size,"640x360");
        await game.Wait("runOutput?.resize?.ack===1&&canvas.width===640&&canvas.height===360");
        await game.Capture(Path.Combine(tools.Evidence,$"mesh-{revision}-wide.png"));
        await game.Fill(size,preset);
        await game.Wait("runOutput?.resize?.ack===2&&canvas.width===480&&canvas.height===300");
        await game.PointerClick("document.querySelector('#run-development>div button')");
        await Compare(first,"restored");
        Console.WriteLine($"PRESET mesh r{revision} 480x300 -> 640x360 -> 480x300");

        // The surface stream can arrive before the control socket delivers
        // the key routes, pointer binding and focus. Issue exactly one input.
        await game.Wait("document.hasFocus()&&document.activeElement===canvas&&runInputEnabled(player,job)"+
            "&&canvas.onkeydown&&job.gameKeys.includes('Enter')&&runOutput.tapSend&&!runOutput.resizeSending",30);
        var previous=(await game.Eval("runOutput.tapImage.sha256")).S();
        if(revision==9)await game.KeyPress("Enter","Enter",13);
        else{
            var box=await game.Eval("canvas.getBoundingClientRect().toJSON()");
            await game.PointerClickAt(box!["x"].D()+box["width"].D()/2,box["y"].D()+box["height"].D()/2);
        }
        await game.Wait("job.frame.inputAck===1",30);
        await game.Wait("runOutput.tapImage?.sha256!=="+J(previous),30);
        await game.Wait("runOutput.tapImage?.sha256==="+J(last),30);
        await Compare(last,"end");
        try{await game.PointerClick("document.getElementById('quit')");}
        catch(Browser.TargetDetached){}
        await page.Wait(state+"==='completed'||"+state+"==='failed'",60);
        That((await page.Eval(state)).S()=="completed","Game close failed "+host.FailureReason(job));
        That(!(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray().Any(t=>t!["targetId"].S()==player),"Stale Play window");
    }
}
