using static Check;

sealed partial class Scenarios
{
    public async Task WidgetLabelSize()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",start=ns+"Start",back=ns+"Back";
        string source=Path.Combine(tools.Root,"widget-label-size"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        foreach(string name in new[]{"Start","Back"}){
            string body=File.ReadAllText(Path.Combine(source,name+".celem")).TrimEnd()[..^1];
            Write(source,name+".celem",body+"  data Sizing = \"anchor\";\n  data FillWidth = 100;\n  data FillHeight = 100;\n}\n");
        }
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string id,string key)=>C($"[data-layout-properties='{id}'] [data-layout-field='{key}']");
        string Slot(string id)=>C($"#layout-canvas [data-layout-id='{id}']");
        string label="",small="",big="";
        Task Ready(Page p)=>p.Wait(Inside("!layoutState.scheduled&&!layoutState.loading&&!tableGroup"));
        async Task Set(Page p,string id,string key,string value){
            await Ready(p);if(key=="Image")await PickWidgetSource(p,Field(id,key),value);else await p.Fill(Field(id,key),value);await Ready(p);
            await p.Wait(Field(id,key)+".value==="+J(value));
        }
        async Task<Page> Open(HomeHost host,bool create){
            var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Click(Q("#project-list [data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(create){
                await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
                foreach(int w in new[]{12,48}){
                    int h=w*2/3;
                    string path=source+w+".png";
                    HostTools.WriteFixture(path,EncodePng(w,h,2,Enumerable.Range(0,h).SelectMany(_=>new byte[]{0}.Concat(Enumerable.Repeat(new byte[]{255,0,0},w).SelectMany(pixel=>pixel))).ToArray()));
                    await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                    await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision==="+(w==12?1:2)+"&&"+model+".resourceDraft===null");
                }
                await p.Click(Q("#resource-close"));
            }
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Fill(C("#catalog-search"),ns+"Left");await p.Click(C("[data-select-id='"+ns+"Left']"));
            await p.Click(C("#layout-open"));await p.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await p.Fill(C("#layout-screen"),ns+"Compact");
            if(create){
                await p.Click(C("[data-add-layout-text='"+ns+"Right']"));
                await p.Fill(C("[data-text-name]"),"Title");await p.Fill(C("[data-text-value]"),"First");
                await p.Click(C("[data-text-create]"));
                await SaveNewWidget(p,Inside);
                string text=C("#layout-canvas [data-layout-literal]");
                await p.Wait(model+".info.revision===1&&"+text+"!=null");
                label=(await p.Eval(text+".dataset.layoutLiteral")).S();
            }
            await Ready(p);
            foreach(string id in new[]{ns+"Left",ns+"Right",start,back,label}){
                string sel=C("[data-layout-select='"+id+"']");
                if(!(await p.Eval(sel+".checked"))!.GetValue<bool>())await p.Click(sel);
            }
            await Ready(p);return p;
        }
        async Task Size(Page p,string id,int width,int height){
            string actual=J(await p.Eval("(n=>[n.offsetWidth,n.offsetHeight])("+Slot(id)+")"));
            That(actual==J(new[]{width,height}),id+" size "+actual+" expected "+width+"x"+height);
        }
        async Task<int> Width(Page p,string id)=>(await p.Eval(Slot(id)+".offsetWidth")).I();
        async Task Author(Page p){
            await Set(p,ns+"Left","Layout","grid");await Set(p,ns+"Right","Layout","scroll-x");await Set(p,ns+"Right","Width","72");
            foreach(var id in new[]{label,start,back})await Set(p,id,"Sizing","content");
            await Set(p,label,"Text","");await Size(p,label,1,1);
            await Set(p,label,"Text","i");int narrow=await Width(p,label);
            await Set(p,label,"Text","WWW");int wide=await Width(p,label);
            That(narrow>8&&wide>narrow,"Measured literal did not grow");
            await Size(p,start,1,1);
            await Set(p,start,"Image",small);await Size(p,start,12,8);
            await Set(p,start,"Text","GO");int go=await Width(p,start);
            That(go>12&&go<48,"Button fails to fit GO");await Size(p,start,go,24);
            await Set(p,start,"Image",big);await Size(p,start,48,32);
            await Set(p,start,"Text","WWWWWWWWW");await Size(p,start,60,32);
            await Set(p,start,"Text","GO");await Size(p,start,48,32);
            await Set(p,back,"Text","GO");await Size(p,back,go,24);
            Console.WriteLine($"Preview empty 1x1, i {narrow}, WWW {wide}, GO {go}, PNG 12x8 then 48x32, grid clamped 60, scroll-x");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host,true)){
            string image=Field(start,"Image");
            small=await ManagedPicture(p,image,12,8);
            big=await ManagedPicture(p,image,48,32);
            for(int r=2;r<=4;r+=2){
                await Author(p);That(Frames(store).Count==r-1,"Automatic save");
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+r+"&&!"+C("#layout-undo")+".disabled");
                if(r==2){
                    await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===3");
                    await p.Wait(Field(start,"Sizing")+".value==='anchor'&&"+Field(label,"Text")+".value==='First'&&"+image+".value===''");
                    await Ready(p);await Size(p,start,50,50);await Size(p,label,240,40);
                }
            }
            Console.WriteLine("Create r1, grouped Save r2, Undo r3, grouped Save r4");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host,false)){
            await Size(p,start,48,32);
            await p.Fill(C("#layout-screen"),ns+"Wide");await Ready(p);await Size(p,start,48,32);
            var right=Slot(ns+"Right");
            await p.Eval(C("#layout-canvas")+".scrollIntoView({block:'center',inline:'center'})");
            var pt=await p.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,b=f.getBoundingClientRect(),r=e.getBoundingClientRect();return [b.x+f.clientLeft+r.x+r.width/2,b.y+f.clientTop+r.y+r.height/2]})("+right+")");
            int limit=await Width(p,back)+await Width(p,label)-72;
            That(limit>0,"Scroll fixture must overflow");
            await p.WheelAt(pt![0].D(),pt[1].D(),200);
            await p.Wait(right+".dataset.scrollOffset==="+J(limit+",0"));
            Console.WriteLine("Preview measured scroll limit "+limit);
            await p.Capture(Path.Combine(tools.Evidence,"label-size.png"));
            await Set(p,label,"Text","");await Set(p,start,"Text","");await Set(p,start,"Image",small);
            await Size(p,start,12,8);await Size(p,label,1,1);
            await CheckTextPlay(p,host,4,start,row=>{
                var data=row["typedData"]!;
                That(data["Text"]!["scalar"].S()=="GO"&&data["Image"]!["scalar"].S()==big&&
                    data["Sizing"]!["scalar"].S()=="content"&&data["Width"]!["scalar"].I()==50,"Draft or derived width leaked");
            },async game=>{
                int ack=0,hits=0;
                async Task Screen(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
                    var values=await game.Eval("""
                    (()=>{
                      const w=canvas.width,h=canvas.height,p=canvas.getContext('2d').getImageData(0,0,w,h).data;
                      let mismatch=0,caption=0,standalone=0,back=0;
                      for(let i=0;i<p.length;i+=4){
                        const x=i/4%w,y=Math.floor(i/4/w),red=p[i]===255,white=red&&p[i+1]>160&&p[i+2]>160;
                        if(x<120){
                          const inside=x>=66&&x<114&&y>=h/2-16&&y<h/2+16;
                          if(red!==inside)mismatch++;
                          if(inside&&white)caption++;
                        }
                        if(x>=w-72&&p[i]>175&&p[i+1]>175&&p[i+2]>175&&y>=h/2-50&&y<h/2-26)standalone++;
                        if(x>=w-120&&y===h/2-12&&p[i+1]===120)back++;
                      }
                      return {mismatch,caption,standalone,back};
                    })()
                    """);
                    Console.WriteLine($"Play {width}x{height} {values}");
                    That(values!["mismatch"].I()==0&&values["caption"].I()>20&&values["standalone"].I()>15&&values["back"].I() is >12 and <48,"Missing native text or wrong image extent");
                    var box=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})(canvas.getBoundingClientRect())");
                    foreach(int x in new[]{65,66,113,114}){
                        await game.PointerClickAt(box!["x"].D()+(x+.5)*box["s"].D(),box["y"].D()+(height/2+.5)*box["s"].D());ack++;
                        if(x==66||x==113)hits++;
                        int ticks=hits==0?0:1+(hits-1)*6;
                        await game.Wait("job.frame.inputAck==="+ack+"&&job.frame.inputSequence==="+ack+"&&(()=>{const p=canvas.getContext('2d').getImageData(0,0,32,1).data;let n=0;while(n<32&&p[4*n+1]===208)n++;return n==="+ticks+"})()");
                        Console.WriteLine($"x={x} ack={ack} hits={hits}");
                    }
                    if(width==480){
                        await game.WheelAt(box!["x"].D()+(width-36)*box["s"].D(),box["y"].D()+height/2*box["s"].D(),200);
                        ack++;
                        string span="(()=>{const row=canvas.getContext('2d').getImageData(canvas.width-72,canvas.height/2-12,72,1).data;let n=0;while(n<72&&row[4*n+1]===120)n++;return n})()";
                        await game.Wait("job.frame.inputAck==="+ack+"&&"+span+"<"+values["back"].I());
                        int visible=(await game.Eval(span)).I();
                        That(visible>0,"Button scrolled entirely outside the viewport");
                        Console.WriteLine($"Play measured scroll limit {values["back"].I()-visible}, visible button width {visible}");
                        foreach(int edge in new[]{visible,visible-1}){
                            await game.PointerClickAt(box["x"].D()+(width-72+edge+.5)*box["s"].D(),box["y"].D()+(height/2+.5)*box["s"].D());ack++;
                            if(edge<visible)hits++;
                            await game.Wait("job.frame.inputAck==="+ack+"&&canvas.getContext('2d').getImageData("+(hits-1)*6+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
                            Console.WriteLine($"Scrolled edge {edge} ack={ack} hits={hits}");
                        }
                    }
                }
                await Screen(300,180);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");
                await game.Click(Q("#run-resize"));await game.Wait("canvas.width===480&&canvas.height===270");await game.Click(Q("[data-run-developer]"));
                await Screen(480,270);await game.Capture(Path.Combine(tools.Evidence,"label-play.png"));
            });
            await Size(p,start,12,8);await Size(p,label,1,1);That(Frames(store).Count==4,"Play saved a draft");
        }
        Same(source,original);
        pass("Home intrinsic button + literal, grid, scroll, empty, PNG, draft isolation, grouped Undo, restart, approved Play pixels and edges");
    }
}
