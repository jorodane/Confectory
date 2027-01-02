using static Check;

sealed partial class Scenarios
{
    public Task WidgetResponsive()=>WidgetResponsive(false);
    public Task WidgetFit()=>WidgetResponsive(true);
    async Task WidgetResponsive(bool fit)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,fit?"widget-fit":"widget-responsive"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        // Native authored fields only. No tailored game loop or substitute renderer.
        foreach(string id in new[]{"Left","Inset","Right","Start","Back"}){
            string value=File.ReadAllText(Path.Combine(source,id+".celem")).TrimEnd()[..^1];
            if(!fit&&id=="Right")value=value.Replace("ParentId = 0","ParentId = 3");
            if(!fit&&id=="Back")value=value.Replace("Panel = Sample.Screens::Right","Panel = Sample.Screens::Left");
            if(fit)value+="  data CanvasFitWidth = -1;\n  data CanvasFitHeight = -1;\n";
            Write(source,id+".celem",value+"  data Sizing = \"anchor\";\n  data FillWidth = 100;\n  data FillHeight = 100;\n}\n");
        }
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Move(string key)=>C("[data-widget-move='"+ns+key+"']");
        string Select(string key)=>C("[data-layout-select='"+ns+key+"']");
        string Field(string key,string name)=>C("[data-layout-properties='"+ns+key+"'] [data-layout-field='"+name+"']");
        string Changes(int count)=>C("#layout-canvas")+".dataset.dirty==='"+count+"'";
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(1500,1150);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Fill(C("#catalog-search"),ns+"Left");await p.Click(C("[data-select-id='"+ns+"Left']"));
            await p.Click(C("#layout-open"));await p.Wait(Move("Start")+"?.draggable&&"+Move("Back")+"?.draggable");
            await p.Fill(C("#layout-screen"),ns+"Compact");
            foreach(string id in new[]{"Left","Inset","Right","Start","Back"}){
                if(!(await p.Eval(Select(id)+".checked"))!.GetValue<bool>())await p.Click(Select(id));
            }
            await Ready(p);return p;
        }
        Task Ready(Page p)=>p.Wait(Inside("!layoutState.loading&&!layoutState.scheduled&&!tableGroup"));
        async Task Set(Page p,string id,string name,string value){
            await Ready(p);
            await p.Fill(Field(id,name),value);await Ready(p);
            That((await p.Eval(Field(id,name)+".value")).S()==value,"Field mismatch "+id+" "+name+" "+value);
        }
        async Task Box(Page p,string id,int x,int y,int w,int h){
            var actual=await p.Eval("(n=>[n.offsetLeft,n.offsetTop,n.offsetWidth,n.offsetHeight])("+C("#layout-canvas [data-layout-id='"+ns+id+"']")+")");
            string expected=J(new[]{x,y,w,h});
            That(J(actual)==expected,id+" expected "+expected+" actual "+J(actual));
        }
        if(fit){
            async Task Pick(Page p,string id,string kind,int index){
                await Ready(p);await p.Eval(Field(id,"AnchorX")+".focus({preventScroll:true})");
                await p.Wait(C("#layout-canvas [data-reference-for='"+ns+id+"']")+"!=null");
                string menu=C("#layout-"+kind+"-menu");
                await p.Click(C("[data-layout-preset="+kind+"]"));await p.Wait(menu+".matches(':popover-open')");
                var option=C($"#layout-{kind}-menu [data-reference-option='{index}']");
                await p.Click(option);await p.Wait(option+".getAttribute('aria-pressed')==='true'");
                await p.Escape();await p.Wait("!"+menu+".matches(':popover-open')");await Ready(p);
            }
            async Task<string> Extents(Page p,string step){
                var value=(await p.Eval("["+C("#layout-canvas [data-layout-id='"+ns+"Left']")+".offsetWidth,"+C("#layout-canvas [data-layout-id='"+ns+"Right'] [data-scroll-content]")+".offsetWidth].join(',')")).S();
                Console.WriteLine(step+" content canvas and scroll width "+value);return value;
            }
            async Task Create(Page p){
                await Set(p,"Left","Sizing","content");await Set(p,"Start","X","-35.25");
                await Set(p,"Right","Layout","scroll-free");await Set(p,"Back","X","65.25");
                That(await Extents(p,"Before")=="121,181","Unexpected starting extents");
                await Pick(p,"Start","anchor",4);await Pick(p,"Back","anchor",6);
                That(await Extents(p,"Rebased")=="121,181","Reference edit changed content size");
            }
            string Node(string id)=>C("#layout-canvas [data-layout-id='"+ns+id+"']");
            async Task Check(Page p,bool wide){
                await p.Fill(C("#layout-screen"),ns+(wide?"Wide":"Compact"));await Ready(p);
                await Box(p,"Left",0,wide?95:50,121,81);
                await Box(p,"Start",0,0,50,50);
                await Box(p,"Back",131,111,50,50);
                var layer=Node("Back")+".parentElement";
                await p.Wait(layer+".offsetWidth===181&&"+layer+".offsetHeight===161");
                await p.Eval(Node("Right")+".dispatchEvent(new WheelEvent('wheel',{bubbles:true,deltaX:300,deltaY:300}))");
                await p.Wait(Node("Right")+".dataset.scrollOffset==='21,61'");
                Console.WriteLine("Preview "+(wide?"480x270":"300x180")+" canvas 121x81, scroll 181x161, limit 21,61");
            }
            async Task AuthorFit(Page p){
                await Create(p);
                await Set(p,"Right","Width","160");
                await Set(p,"Start","Y","-15.25");await Set(p,"Back","Y","55.25");
                await Pick(p,"Start","anchor",0);await Pick(p,"Back","anchor",10);
                for(int round=0;round<3;round++){
                    await Pick(p,"Start","pivot",0);await Pick(p,"Start","anchor",5);
                    await Pick(p,"Start","pivot",4);await Pick(p,"Start","anchor",0);
                    That(await Extents(p,"Round "+round)=="121,181","Repeated fit drift");
                }
                await Pick(p,"Start","pivot",0);
                await p.Wait(Field("Start","X")+".value==='0.25'&&"+Field("Start","Y")+".value==='0.25'");
                await Check(p,true);await Check(p,false);
            }
            await using(var host=await StartHome(config))
            await using(var p=await Open(host)){
                await AuthorFit(p);
                That(Frames(store).Count==0,"Auto-save during fit");
                await Save(p,1);await p.Click(C("#layout-undo"));
                await p.Wait(model+".info.revision===2&&"+Changes(0));await Ready(p);
                await p.Wait(Field("Left","Sizing")+".value==='anchor'&&"+Field("Right","Layout")+".value==='canvas'");
                await p.Wait(Inside("['Start','Back'].every(k=>['Width','Height'].every(n=>layoutValue('Sample.Screens::'+k,'CanvasFit'+n)===-1))"));
                await AuthorFit(p);await Save(p,3);
            }
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var p=await Open(host)){
                await Check(p,true);await Check(p,false);
                await p.Capture(Path.Combine(tools.Evidence,"fit.png"));
                await Set(p,"Start","X","1.25");await Box(p,"Left",0,50,88,81);
                await Set(p,"Start","Height","34");await Box(p,"Left",0,73,88,35);
                await Set(p,"Back","Panel",ns+"Left");
                await p.Wait(Inside("['Width','Height'].every(n=>layoutValue('Sample.Screens::Back','CanvasFit'+n)===-1)"));
                Console.WriteLine("Reset by X only, height only and parent change; uncommitted");
                await CheckTextPlay(p,host,3,ns+"Back",row=>{
                    var v=row["typedData"]!;
                    That(v["CanvasFitWidth"]!["scalar"].I()==181&&v["CanvasFitHeight"]!["scalar"].I()==161&&
                        v["Panel"]!["reference"].S()==ns+"Right","Fit or confirmed parent lost");
                },async game=>{
                    int ack=0,hits=0;
                    async Task Pixels(int width,int height){
                        await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.scrollEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
                        var b=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})(canvas.getBoundingClientRect())");
                        double X(int x)=>b!["x"].D()+(x+.5)*b["s"].D();
                        double Y(int y)=>b!["y"].D()+(y+.5)*b["s"].D();
                        int cy=height/2;
                        async Task Scroll(int delta){
                            await game.WheelAt(X(width-40),Y(cy),delta);
                            await game.Wait("job.frame.inputAck==="+(++ack));
                        }
                        if(width!=300)await Scroll(-300);
                        await Scroll(300);
                        var count=await game.Eval("""
                            (()=>{const w=canvas.width,h=canvas.height,c=h/2,p=canvas.getContext('2d').getImageData(0,0,w,h).data;
                              let n=0,m=0;
                              for(let y=6;y<h;y++)for(let x=0;x<w;x++){
                                const g=p[(y*w+x)*4+1],lit=g===120||g===208;
                                if(lit)n++;
                                if(lit!==(x<50&&y>=c-40&&y<c+10||x>=w-29&&y>=c&&y<c+50))m++;
                              }
                              return [n,m]})()
                            """);
                        Console.WriteLine($"Play {width}x{height} pixels and mismatches {J(count)}");
                        That(count![0].I()==3950&&count[1].I()==0,"Fit pixels or scroll clamp changed");
                        foreach(int edge in new[]{width-30,width-29}){
                            await game.PointerClickAt(X(edge),Y(cy+1));ack++;
                            if(edge==width-29)hits++;
                            int ticks=hits==0?0:1+6*(hits-1);
                            await game.Wait("job.frame.inputAck==="+ack+"&&job.frame.inputSequence==="+ack+"&&(()=>{const p=canvas.getContext('2d').getImageData(0,0,32,1).data;let n=0;while(n<32&&p[n*4+1]===208)n++;return n==="+ticks+"})()");
                            Console.WriteLine($"x={edge} ack={ack} hits={hits}");
                        }
                    }
                    await Pixels(300,180);
                    await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");
                    await game.Click(Q("#run-resize"));await game.Wait("canvas.width===480&&canvas.height===270");await game.Click(Q("[data-run-developer]"));
                    await Pixels(480,270);await game.Capture(Path.Combine(tools.Evidence,"fit-play.png"));
                });
                That(Frames(store).Count==3,"Unconfirmed fit edits saved");
            }
            Same(source,original);
            pass("Home canvas fit, scroll, reference rebase, dimension and parent reset, Undo, restart and confirmed two-size Play");
            return;
        }
        async Task Author(Page p){
            await Set(p,"Left","Sizing","fill");
            await Set(p,"Left","FillWidth","100");await Set(p,"Left","FillHeight","50");
            await Set(p,"Left","MarginLeft","10");await Set(p,"Left","MarginRight","20");
            await Set(p,"Left","MarginTop","4");await Set(p,"Left","MarginBottom","6");
            await Set(p,"Left","Layout","row");await Set(p,"Left","Gap","7");
            await Set(p,"Inset","Layout","column");await Set(p,"Inset","X","0");
            foreach(string side in new[]{"Left","Right","Top","Bottom"})await Set(p,"Inset","Padding"+side,"2");
            await Set(p,"Right","Sizing","fixed");
            await Set(p,"Right","Width","22");await Set(p,"Right","Height","10");
            await Set(p,"Inset","Sizing","content");
            foreach(string id in new[]{"Start","Back"}){
                await Set(p,id,"Sizing","fill");await Set(p,id,"FillWidth",id=="Start"?"40":"80");
                await Set(p,id,"MarginTop","2");await Set(p,id,"MarginBottom","2");
            }
        }
        async Task Verify(Page p,bool wide){
            await p.Fill(C("#layout-screen"),ns+(wide?"Wide":"Compact"));await Ready(p);
            int y=wide?69:47,h=wide?130:85,first=wide?137:77;
            await Box(p,"Left",10,y,wide?450:270,h);
            await Box(p,"Inset",0,wide?58:36,26,14);await Box(p,"Right",2,2,22,10);
            await Box(p,"Start",33,2,first,h-4);await Box(p,"Back",40+first,2,wide?273:153,h-4);
            Console.WriteLine("Preview "+(wide?"480x270":"300x180")+" content 26x14, Start width "+first+", Back width "+(wide?273:153));
        }
        async Task Save(Page p,int r){
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+r+"&&!"+C("#layout-undo")+".disabled");
            await Ready(p);
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){
            await Set(p,"Left","Sizing","fill");await Set(p,"Left","FillWidth","25");
            await Set(p,"Left","MarginLeft","-12");await Set(p,"Left","MarginRight","4");
            await Box(p,"Left",-12,0,77,180);
            await Set(p,"Left","Sizing","fixed");await Box(p,"Left",-12,0,77,180);
            await p.Fill(C("#layout-screen"),ns+"Wide");await Ready(p);await Box(p,"Left",-12,45,77,180);
            Console.WriteLine("Free fill to fixed captured 77x180, signed inset preserved");
            await Author(p);
            await Verify(p,false);await Verify(p,true);
            await Set(p,"Right","Width","34");await Box(p,"Inset",0,58,38,14);
            await Set(p,"Right","Width","22");
            await Set(p,"Start","FillWidth","101");await p.Wait(C("#layout-save")+".disabled");
            await Set(p,"Start","FillWidth","40");
            That(Frames(store).Count==0,"Layout auto-saved");
            await Save(p,1);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision===2&&"+Changes(0));await Ready(p);
            foreach(string id in new[]{"Left","Inset","Right","Start","Back"})await p.Wait(Field(id,"Sizing")+".value==='anchor'");
            await p.Wait(Field("Left","MarginLeft")+".value==='0'&&"+Field("Right","Width")+".value==='120'&&"+Field("Back","FillWidth")+".value==='100'");
            Console.WriteLine("r1 grouped, r2 Undo restored all sizing profiles and margins");
            await Author(p);await Verify(p,false);await Save(p,3);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await Verify(p,true);await Verify(p,false);
            await p.Capture(Path.Combine(tools.Evidence,"sizing.png"));
            await Set(p,"Start","FillWidth","0");await Box(p,"Start",33,2,0,81);
            await CheckTextPlay(p,host,3,ns+"Start",row=>{
                var v=row["typedData"]!;
                That(v["Sizing"]!["scalar"].S()=="fill"&&v["FillWidth"]!["scalar"].D()==40,"Unconfirmed ratio reached Build");
            },async game=>{
                int ack=0;
                async Task Pixels(int width,int height,int top,int h,int boundary){
                    await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
                    // The actual game overlays a six-row counter above the panels.
                    // Verify those pixels too, independently of the layout.
                    int counter=ack==0?0:1+6*(ack-1);
                    var pixels=await game.Eval("(()=>{const w=canvas.width,c="+counter+",b="+boundary+",t="+top+",h="+h+",p=canvas.getContext('2d').getImageData(0,0,w,canvas.height).data;let wrong=0,count=0,ticks=0;"+
                        "for(let i=0;i<p.length;i+=4){const x=i/4%w,y=Math.floor(i/4/w),on=p[i+1]===120||p[i+1]===208;if(y<6&&x<c){if(p[i+1]!==208)wrong++;ticks++;continue;}"+
                        "const expected=y>=t&&y<t+h&&(x>=43&&x<b||x>=b+7&&x<w-20);if(on!==expected)wrong++;if(on)count++}return {wrong,count,ticks}})()");
                    Console.WriteLine("Play "+width+"x"+height+" "+pixels!.ToJsonString());
                    That(pixels["wrong"].I()==0&&pixels["ticks"].I()==6*counter&&pixels["count"].I()==(width-70)*h,"Rendered bounds differ from expected pixels");
                    var box=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})(canvas.getBoundingClientRect())");
                    foreach(int x in new[]{boundary-1,boundary+7}){
                        await game.PointerClickAt(box!["x"].D()+(x+.5)*box["s"].D(),box["y"].D()+(top+5.5)*box["s"].D());ack++;
                        await game.Wait("job.frame.inputAck==="+ack+"&&job.frame.inputSequence==="+ack+"&&canvas.getContext('2d').getImageData("+x+","+(top+5)+",1,1).data[1]===208");
                        await game.Wait("canvas.getContext('2d').getImageData("+(ack-1)*6+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
                        Console.WriteLine("Button edge "+x+" active, ack="+ack);
                    }
                }
                await Pixels(300,180,49,81,120);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");
                await game.Click(Q("#run-resize"));await game.Wait("canvas.width===480&&canvas.height===270");await game.Click(Q("[data-run-developer]"));
                await Pixels(480,270,71,126,180);
                await game.Capture(Path.Combine(tools.Evidence,"sizing-play.png"));
            });
            await p.Wait(Changes(1)+"&&"+Field("Start","FillWidth")+".value==='0'");
            That(Frames(store).Count==3,"Unexpected save");
        }
        Same(source,original);
        pass("Home responsive widgets, fixed capture, signed margins, intrinsic child, weighted row, draft isolation, Undo, restart, Play pixels and hit testing");
    }
}
