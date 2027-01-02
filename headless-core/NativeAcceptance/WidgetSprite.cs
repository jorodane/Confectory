using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task<string> ManagedPicture(Page page,string field,int width=0,int height=0)
    {
        string match=width==0?"true":$"item.width==={width}&&item.height==={height}";
        return (await page.Eval("("+field+").ownerDocument.defaultView.eval("+J("JSON.stringify(pictureRef(layoutState.pictures.find(item=>"+match+")))")+")")).S();
    }

    async Task PickWidgetSource(Page page,string field,string value,string? search=null,bool checkAtlas=false)
    {
        string Dialog(string q="")=>"("+field+").ownerDocument.querySelector("+J(".picture-source-dialog[open]"+q)+")";
        await page.Wait(field+"?.matches('button[aria-haspopup=dialog]')===true");
        if((await page.Eval(field+".value")).S()==value)return;
        await page.Click(field);
        if(value.Length==0)await page.Click(Dialog(" [data-source-clear]"));
        else{
            bool sprite=value.StartsWith("sprite:",StringComparison.Ordinal);
            string key=sprite?value:Parse(value)["id"].S();
            if(search!=null){
                await page.Fill(Dialog(" input[type=search]"),search);
                await page.Wait(Dialog()+".querySelectorAll('[data-source-id]').length===1");
            }
            await page.Click(Dialog(" [data-source-id='"+key+"']"));
            await page.Wait(Dialog(" [data-source-apply]")+"?.disabled===false");
            if(sprite)await page.Wait(Dialog(" canvas")+"?.hidden===false");
            if(search!=null){
                if(checkAtlas)await page.Wait("((c)=>c.width===12&&c.height===8&&Array.from(c.getContext('2d').getImageData(0,0,1,1).data).join() === '12,32,150,255')("+Dialog(" canvas")+")");
                await page.Capture(Path.Combine(tools.Evidence,"visual-source.png"));
            }
            await page.Click(Dialog(" [data-source-apply]"));
        }
        await page.Wait("!"+Dialog());
    }

    static async Task BrowseLayout(Page page,Func<string,string> find,string ns,params string[] names)
    {
        if((await page.Eval(find("#finder")+".hidden"))!.GetValue<bool>())await page.Click(find("#finder-toggle"));
        await page.Click(find("#finder-areas [data-area='']"));
        foreach(var name in names){
            await page.Fill(find("#catalog-search"),ns+name);
            var select=find($"[data-select-id='{ns+name}']");
            await page.Wait(select+"!=null");
            if(!(await page.Eval(select+".checked"))!.GetValue<bool>())await page.Click(select);
        }
        await page.Fill(find("#catalog-search"),"");
        await page.Click(find("#layout-open"));
    }

    static async Task BrowseSprite(Page page,Func<string,string> find,string? name=null,bool pointer=false)
    {
        Task Click(string selector)=>pointer?FlowPointer(page,find(selector),selector):page.Click(find(selector));
        if((await page.Eval(find("#finder")+".hidden"))!.GetValue<bool>())await Click("#finder-toggle");
        await Click("#finder-areas [data-area=visual]");
        await page.Fill(find("#visual-kind"),"Sprite");
        if(name==null){
            await Click("#finder-create");
            await Click("[data-sprite-new]");
            await page.Wait(find("[data-sprite-source]")+"?.disabled===false");
            return;
        }
        await page.Fill(find("#catalog-search"),name);
        await page.Wait(find("[data-visual-source]")+"?.innerText.includes("+J(name)+")");
        await Click("[data-visual-source]");
        await page.Wait(find("[data-sprite-stage], [data-layout-properties]")+"?.isConnected");
    }

    static byte[] SpriteAtlas(){
        // Coordinate-encoded RGB makes even a one-pixel shift observable.
        var rows=new List<byte>();
        for(int y=0;y<16;y++){
            rows.Add(0);
            for(int x=0;x<32;x++)rows.AddRange([(byte)(10+x),(byte)(30+y),(byte)(x<16?150:190)]);
        }
        return EncodePng(32,16,2,rows.ToArray());
    }
    public async Task SpriteViewport()
    {
        const string id="Sample.Screens::SpriteA",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"large-atlas"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Atlas",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        const int W=1536,H=640;
        var rows=new byte[(3*W+1)*H];
        for(int y=0,i=0;y<H;y++){
            i++;
            for(int x=0;x<W;x++){rows[i++]=(byte)(x>=640&&x<896?x%64:0);rows[i++]=(byte)(y%64);rows[i++]=(byte)(x/256*32+y/256);}
        }
        byte[] png=EncodePng(W,H,2,rows);
        string file=source+"-sheet.png",asset="";
        HostTools.WriteFixture(file,png);
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string F(string key)=>C("[data-layout-properties='"+id+"'] [data-layout-field="+key+"]");
        string Tool(string name)=>C("[data-sprite-tool="+name+"]");
        string Handle(string name)=>C("[data-sprite-region-handle="+name+"]");
        string art=C("[data-sprite-stage='"+id+"']"),view=C(".sprite-viewport"),item=C("[data-visual-source='"+id+"']");
        string values=E("[...document.querySelectorAll('[data-layout-properties=\""+id+"\"] input[type=number]:not([data-layout-field=PixelsPerUnit])')].map(el=>el.value).join(',')");
        string units=C("[data-sprite-units]"),density=F("PixelsPerUnit"),restore=C("[data-sprite-density-undo]");
        async Task Measure(Page p,string number,string result)=>
            await p.Wait(density+"?.value==="+J(number)+"&&"+units+"?.textContent.endsWith("+J(result+" 단위")+")");
        async Task<Page> Owner(HomeHost host){
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(1440,1000);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready");
            return p;
        }
        async Task Open(Page p){
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Click(C("#finder-areas [data-area=visual]"));await p.Fill(C("#visual-kind"),"Sprite");
            await p.Fill(C("#catalog-search"),"SpriteA");await p.Click(item);
            await p.Wait(F("Name")+"?.value==='SpriteA'");
        }
        async Task<(double x,double y)> Point(Page p,double x,double y){
            var r=await p.Eval("(async()=>{const stage="+view+";stage.scrollIntoView({block:'center',inline:'center'});await new Promise(requestAnimationFrame);"+
                "const a="+art+",f=a.ownerDocument.defaultView.frameElement,r=a.getBoundingClientRect(),s=f.getBoundingClientRect();"+
                "return {x:s.x+f.clientLeft+r.x+r.width*"+J(x)+"/1536,y:s.y+f.clientTop+r.y+r.height*"+J(y)+"/640}})()");
            return (r!["x"].D(),r["y"].D());
        }
        async Task Draw(Page p,int x,int y,int w,int h){
            var a=await Point(p,x,y);var b=await Point(p,x+w,y+h);
            await p.MouseContact(a.x,a.y,true);await p.MouseContact(b.x,b.y,false);
            await p.Wait(values+"==="+J($"{x},{y},{w},{h},0.5,0.5")+"&&"+E("!layoutState.scheduled"));
        }
        async Task Region(Page p,string key,string text,string result){
            await p.Fill(F(key),text);
            await p.Wait(E("!layoutState.scheduled"));
            var shown=(await p.Eval(values)).S();
            Console.WriteLine($"Sprite {key}={text} → {shown}");
            That(shown==result,"Unexpected normalized crop: "+shown);
        }
        async Task Pivot(Page p){
            await Ready(p);await p.Click(Tool("actual"));await p.Click(Tool("in"));
            await p.Wait(art+".offsetWidth>1536");
            await p.Click(Tool("view"));
            async Task Select(double x,double y,string expected){
                await Ready(p);
                var pt=await Point(p,x,y);
                await p.PointerClickAt(pt.x,pt.y);
                await p.Wait(E("!layoutState.scheduled"));
                string shown=(await p.Eval(values)).S();
                Console.WriteLine($"Sprite pointer ({x},{y}) → {shown}");
                That(shown=="708,290,110,90,"+expected,"Unexpected region pivot: "+shown);
            }
            await Select(700,285,"0,1");
            await Select(825,381,"1,0");
            await Select(735.5,312.5,"0.25,0.75");
            await p.Wait(C("[data-sprite-pivot]")+".style.left==='25%'&&"+C("[data-sprite-pivot]")+".style.top==='25%'");
        }
        async Task Ready(Page p)=>await p.Wait(art+"?.querySelector('img')?.naturalWidth===1536&&"+art+".offsetWidth>0");
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host)){
            await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
            await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft!=null");
            asset=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(Q("#resource-import"));
            await p.Wait(model+".resources.revision===1");await p.Click(Q("#resource-close"));await Open(p);
            await p.Fill(F("SourceImage"),J(new{id=asset,hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)).ToLowerInvariant()}));
            await Ready(p);
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===1&&"+C("#layout-save")+".disabled");
            await Ready(p);
            async Task Clean(){
                That(Frames(store).Count==1&&(await p.Eval(E("layoutDirty().length===0")))!.GetValue<bool>(),"Navigation changed the source");
            }
            try{
                await Measure(p,"100","15.36 × 6.4");
                await p.Click(Tool("fit"));await p.Wait(art+".offsetWidth<1536");
                var a=await Point(p,768,320);
                double fit=(await p.Eval(art+".offsetWidth")).D();
                await p.WheelAt(a.x,a.y,-300);await p.Wait(art+".offsetWidth>"+J(fit));
                await p.Click(Tool("actual"));await p.Wait(art+".offsetWidth===1536");
                await p.PanAt(a.x,a.y,60,24,"left");
                var b=await Point(p,768,320);
                That(Math.Abs(b.x-a.x-60)<1.2&&Math.Abs(b.y-a.y-24)<1.2,"Pan not applied");
                await p.Click(Tool("reset"));await p.Wait(art+".offsetWidth===1536");
                await p.Click(Tool("out"));await p.Wait(art+".offsetWidth===1280");
                await p.Click(Tool("fit"));await p.Click(Tool("region"));await Clean();
                await Region(p,"X","608","608,0,928,640,0.5,0.5");
                await Region(p,"Y","160","608,160,928,480,0.5,0.5");
                await Region(p,"Width","1200","608,160,928,480,0.5,0.5");
                await Region(p,"Height","320","608,160,928,320,0.5,0.5");
                await Region(p,"X","1535","1535,160,1,320,0.5,0.5");
                await Region(p,"Y","639","1535,639,1,1,0.5,0.5");
                await Region(p,"X","1536","1535,639,1,1,0.5,0.5");
                await Region(p,"Height","0","1535,639,1,1,0.5,0.5");
                await p.Click(Tool("whole"));await p.Wait(E("!layoutState.scheduled"));await Clean();
                await Ready(p);
                await Draw(p,608,160,320,320);await Measure(p,"100","3.2 × 3.2");
                Console.WriteLine("fit width "+fit+" px → source 608,160 320×320");
                await p.Click(Tool("actual"));await p.Click(Tool("in"));await p.Wait(art+".offsetWidth>1536");
                await Draw(p,718,280,100,80);
                await p.ProjectDragOffset(Handle("se"),12,12,true,false,async()=>{
                    await p.Wait(values+"==='718,280,110,90,0.5,0.5'");
                    await p.Capture(Path.Combine(tools.Evidence,"sprite-cancel.png"));
                });
                await p.Wait(values+"==='718,280,100,80,0.5,0.5'");
                await p.ProjectDragOffset(Handle("se"),12,12,false,false,()=>Task.CompletedTask);
                await p.Wait(values+"==='718,280,110,90,0.5,0.5'");
                await p.Wait(E("!layoutState.scheduled&&Number(layoutValue("+J(id)+",'Width'))===110"));
                await p.ProjectDragOffset(Handle("move"),-12,12,false,false,async()=>Console.WriteLine("moving overlay: "+(await p.Eval(values)).S()));
                await p.Wait(values+"==='708,290,110,90,0.5,0.5'");
                await p.Wait(E("Array.from(document.querySelector('[data-sprite-result]').getContext('2d').getImageData(0,0,1,1).data).join(',')==='4,34,65,255'"));
                await Measure(p,"100","1.1 × 0.9");
                await p.Fill(density,"62.5");await Measure(p,"62.5","1.76 × 1.44");
                await p.Click(restore);await Measure(p,"100","1.1 × 0.9");
                await p.Fill(density,"62.5");await Measure(p,"62.5","1.76 × 1.44");
                var pos=await Point(p,768,320);
                await p.PanAt(pos.x,pos.y,-30,-10,"right");
                var shifted=await Point(p,768,320);
                That(Math.Abs(shifted.x-pos.x+30)<1,"Region right-pan lost");
                await p.Click(C("[data-visual-return]"));
                await p.Wait(item+".getAttribute('aria-current')==='true'&&"+C("#catalog-search")+".value==='SpriteA'");
                await p.Click(item);await Ready(p);
                await p.Wait(values+"==='708,290,110,90,0.5,0.5'&&"+art+".offsetWidth>1536&&"+Tool("region")+".getAttribute('aria-pressed')==='true'");
                await Measure(p,"62.5","1.76 × 1.44");
                var after=await Point(p,768,320);
                That(Math.Abs(after.x-shifted.x)<1&&Math.Abs(after.y-shifted.y)<1&&Frames(store).Count==1,"View or private selection lost");
                await p.Capture(Path.Combine(tools.Evidence,"sprite-return.png"));
                await Pivot(p);
                That(Frames(store).Count==1&&(await p.Eval(E("documents.get("+J(id)+").fields.get('PivotX').saved.value===500")))!.GetValue<bool>(),
                    "Pivot leaked before Save");
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===2&&!"+C("#layout-undo")+".disabled");
                await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===3&&"+values+"==='0,0,1536,640,0.5,0.5'");
                await Ready(p);await Measure(p,"100","15.36 × 6.4");
                await p.Click(Tool("actual"));await p.Click(Tool("region"));await Draw(p,708,290,110,90);
                await p.Fill(density,"62.5");await Measure(p,"62.5","1.76 × 1.44");
                await Pivot(p);
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===4&&"+C("#layout-save")+".disabled");
            }catch{
                Console.WriteLine("viewport at failure: "+await p.Eval("JSON.stringify(["+values+","+art+"?.getBoundingClientRect(),"+C("#layout-status")+".textContent])"));
                await p.Capture(Path.Combine(tools.Evidence,"sprite-error.png"));throw;
            }
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host)){
            await Open(p);await Ready(p);
            await p.Wait(model+".info.revision===4&&"+values+"==='708,290,110,90,0.25,0.75'&&"+C("#layout-save")+".disabled");
            await Measure(p,"62.5","1.76 × 1.44");
            await p.Click(Tool("fit"));await Measure(p,"62.5","1.76 × 1.44");
            await p.Click(Tool("actual"));await Measure(p,"62.5","1.76 × 1.44");
            await p.Click(restore);
            await p.Wait(C("#layout-status")+".textContent.includes('독립적으로')");
            Console.WriteLine("1536×640 atlas, crop 110×90. Draft density 62.5 -> 1.76×1.44 retained on return. r2 grouped save, r3 full Undo, r4 restart fit and 1:1. Partial restore refused.");
            That((await p.Eval(F("SourceImage")+".value")).S().Contains(asset)&&Frames(store).Count==4,"Source or revision changed after restart");
            await p.Fill(density,"0.001");await Measure(p,"0.001","110000 × 90000");
            await p.Fill(density,"100000");await Measure(p,"100000","0.0011 × 0.0009");
            await p.Fill(density,"25");await Measure(p,"25","4.4 × 3.6");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===5&&"+C("#layout-save")+".disabled");
            await p.Click(restore);await Measure(p,"62.5","1.76 × 1.44");
            That(Frames(store).Count==5,"Standalone inverse auto-saved");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===6&&"+C("#layout-save")+".disabled");
            await Measure(p,"62.5","1.76 × 1.44");
            var invalid=await p.Eval(E("(async()=>{const f=documents.get("+J(id)+").fields.get('PixelsPerUnit'),t=target(f,f.saved.version),r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:'100001'});return false}catch(e){return e.message.includes('위젯')}})()"));
            That(invalid!.GetValue<bool>()&&Frames(store).Count==6,"Out of range density committed");
            Console.WriteLine("Density endpoints 0.001 and 100000, r5 single save, r6 retained inverse, rejected 100001");
            await Region(p,"X","1500","1500,290,36,90,0.25,0.75");
            await Region(p,"Y","632","1500,632,36,8,0.25,0.75");
            await Measure(p,"62.5","0.576 × 0.128");
            That(Frames(store).Count==6&&(await p.Eval(E("layoutDirty().map(f=>f.name).sort().join(',')==='Height,Width,X,Y'")))!.GetValue<bool>(),
                "Numeric edge adjustment was not one private four-field edit");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===7&&!"+C("#layout-undo")+".disabled");
            await p.Wait(values+"==='1500,632,36,8,0.25,0.75'");
            await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===8&&"+values+"==='708,290,110,90,0.25,0.75'");
            await Measure(p,"62.5","1.76 × 1.44");
            Console.WriteLine("r6 private X/Y plus width/height, r7 grouped Save, r8 single Undo. Pivot, density and source retained.");
            var invite=await host.ParticipantReply("invite screens Reader viewer",true);
            await using var peer=await browser.NewPage(host.Url+"project/screens/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
            await peer.Wait("!visualFinder.spriteOwner");
            That(await Api(peer,"/project/screens/api/layout-hierarchy",new{panels=Array.Empty<string>(),spritesOnly=true})==403&&
                Frames(store).Count==8&&(await p.Eval(F("SourceImage")+".value")).S().Contains(asset),"Viewer access or source change");
            Console.WriteLine("Viewer Sprite tool hidden, Sprite hierarchy 403. Pivot and crop restored after restart.");
        }
        Same(source,original);That(File.ReadAllBytes(file).SequenceEqual(png),"Source PNG mutated");
        pass("Home visual Sprite viewport 1536×640, fit/actual/wheel/pan, integer crop, Esc, resize/move, exact RGBA, draft return, Save/Undo and restart");
    }
    public Task WidgetSprite()=>WidgetSprite(false);
    public Task SpriteAuthoring()=>WidgetSprite(true);
    async Task WidgetSprite(bool author)
    {
        const string ns="Sample.Screens::",slot="screens",model="editors.get('screens')";
        int created=author?1:0;
        string sprite="SpriteA";
        string source=Path.Combine(tools.Root,author?"sprite-authoring":"widgets"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        if(!author){
            // Pre-density 0.1 declarations. Only change the disposable test input before approval.
            foreach(string name in new[]{"packs/render-authoring/Sprite.celem","SpriteA.celem","SpriteB.celem"}){
                string file=Path.Combine(source,name);
                File.WriteAllLines(file,File.ReadAllLines(file).Where(line=>!line.Contains("PixelsPerUnit")));
            }
        }
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store);
        var projects=new List<object>{new{id=slot,label="Widget screens",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}};
        if(author){
            string other=source+"-other";CopyWidgetProject(other);
            var (approval2,_)=await tools.Inspect(other,other+"-store");
            projects.Add(new{id="other",label="Isolated project",root=other,store=other+"-store",projectFile=Path.Combine(other,"project.cproj"),approval=approval2,frameRuntime=true});
        }
        File.WriteAllText(config,J(new{projects}));
        string evidence=author?Path.Combine(tools.Evidence,"sprite-authoring"):tools.Evidence;
        Directory.CreateDirectory(evidence);
        string path=source+"-atlas.png",asset="",image="",detached=source+"-game";
        var png=SpriteAtlas();
        string hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png)).ToLowerInvariant();
        HostTools.WriteFixture(path,png);
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string name,string field)=>C($"[data-layout-properties='{ns+name}'] [data-layout-field='{field}']");
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click(Q("#project-list [data-open-project=screens]"));
            await p.Wait(model+"?.ready===true");await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");return p;
        }
        async Task Preview(Page p)
        {
            await BrowseLayout(p,C,ns,"Start","Back","Compact");
            await p.Wait(Inside("!layoutState.loading&&layoutState.sprites.length==="+(2+created)));
            foreach(var id in new[]{sprite,"SpriteB"})await p.Click(C($"[data-layout-select='{ns+id}']"));
        }
        string Link(string suffix)=>"sprite:"+ns+(suffix=="A"?sprite:"SpriteB");
        async Task Crop(Page p,bool gesture=false){
            await p.Fill(Field("Compact","Width"),"320");
            foreach(var id in new[]{sprite,"SpriteB"}){
                bool a=id==sprite;
                if(!author||!a)await p.Fill(Field(id,"SourceImage"),image);
                else await p.Wait(Field(id,"SourceImage")+".value==="+J(image));
                await p.Wait(Field(id,"Width")+".value==='32'&&"+Field(id,"Height")+".value==='16'");
                await p.Wait(Field(id,"PixelsPerUnit")+".value==='100'&&"+Field(id,"PixelsPerUnit")+".disabled==="+(author?"false":"true"));
                if(author&&a)await p.Fill(Field(id,"PixelsPerUnit"),"12.5");
                if(gesture&&a){
                    // Drive the actual Home iframe and source viewport. Map PNG
                    // coordinates through the rendered bounds at this zoom.
                    string stage=C($"[data-sprite-stage='{ns+id}']");
                    await p.Wait(stage+"?.querySelector('img')?.naturalWidth===32");
                    async Task<(double X,double Y)> Point(int x,int y){
                        var pos=await p.Eval("(async()=>{const frame=document.querySelector('iframe[data-project=screens]'),stage="+stage+
                            ";stage.scrollIntoView({block:'center',inline:'center'});await new Promise(requestAnimationFrame);"+
                            "const r=frame.getBoundingClientRect(),s=stage.getBoundingClientRect();return {x:r.left+frame.clientLeft+s.left+s.width*"+x+"/32,y:r.top+frame.clientTop+s.top+s.height*"+y+"/16}})()");
                        return(pos!["x"].D(),pos["y"].D());
                    }
                    await p.Click(C($"[data-layout-properties='{ns+id}'] [data-sprite-tool=region]"));
                    var start=await Point(2,2);var end=await Point(14,10);
                    await p.MouseContact(start.X,start.Y,true);await p.MouseContact(end.X,end.Y,false);
                    await p.Wait(Field(id,"Width")+".value==='12'&&"+Field(id,"Height")+".value==='8'&&"+Field(id,"X")+".value==='2'&&"+Field(id,"Y")+".value==='2'");
                    await p.Click(C($"[data-layout-properties='{ns+id}'] [data-sprite-tool=view]"));
                    var pivot=await Point(5,8);
                    await p.PointerClickAt(pivot.X,pivot.Y);
                    await p.Wait(Field(id,"PivotX")+".value==='0.25'&&"+Field(id,"PivotY")+".value==='0.25'");
                    continue;
                }
                await p.Fill(Field(id,"Width"),"12");
                await p.Fill(Field(id,"Height"),a?"8":"10");
                await p.Fill(Field(id,"X"),a?"2":"16");
                await p.Fill(Field(id,"Y"),a?"2":"4");
                await p.Fill(Field(id,"PivotX"),a?"0.25":"0.75");
                await p.Fill(Field(id,"PivotY"),a?"0.25":"0.5");
            }
            await PickWidgetSource(p,Field("Start","Image"),Link("A"),author?"등불":null,checkAtlas:author);await PickWidgetSource(p,Field("Back","Image"),Link("B"));
            if(author){
                await p.Fill(Field(sprite,"Name"),"푸른 빛");
                await p.Wait(Field("Start","Image")+".textContent.includes('푸른 빛')&&"+Field("Start","Image")+".value==="+J(Link("A")));
            }
            await Check(p);
        }
        async Task Check(Page p){
            foreach(var (name,suffix,left,top,x,y) in new[]{("Start","A",22,19,2,2),("Back","B",16,20,16,4)}){
                string clip=C($"[data-layout-id='{ns+name}'] [data-sprite='{ns+(suffix=="A"?sprite:"SpriteB")}']");
                await p.Wait("(()=>{const c="+clip+",i=c?.querySelector('img');return i?.naturalWidth===32&&c.style.left==='"+left+"px'&&c.style.top==='"+top+"px'&&i.style.left==='-"+x+"px'&&i.style.top==='-"+y+"px'})()");
            }
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            if(author){
                await BrowseSprite(p,C,pointer:true);
                That((await p.Eval(Inside("!layoutState.open&&!layoutState.sprites.length&&!layoutState.contentIds.size")))!.GetValue<bool>(),"Creation opened an unrelated inspector");
                await FlowPointer(p,C("[data-sprite-dialog] button:first-of-type"),"import through project resources");
                await p.Wait(model+".resources!=null");
                await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
                await p.Click(Q("#resource-cancel"));await p.Wait(model+".resourceDraft===null&&"+model+".resources.revision===0");
                That(Frames(store).Count==0,"Temporary atlas selection became persistent");
            }else{await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");}
            await p.ChooseFile("#resource-file",path);
            await p.Wait(model+".resourceDraft!=null");asset=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
            await p.Click(Q("#resource-close"));
            image=J(new{id=asset,hash});
            if(author){
                const string form="documents.get(schemaEditBootstrap.get('Confectory.RenderAuthoring/Sprite')?.owner)?.fields.get('object:new')";
                try{
                    foreach(bool cancel in new[]{true,false}){
                        if(!cancel)await BrowseSprite(p,C,pointer:true);
                        await p.Wait("[..."+C("[data-sprite-source]")+".options].some(o=>o.value==="+J(asset)+")");
                        await p.Fill(C("[data-sprite-source]"),asset);
                        await p.Wait(C("[data-sprite-dialog] img")+".naturalWidth===32");
                        await p.Fill(C("[data-sprite-name]"),"ＳｐｒｉｔｅＡ");await p.Wait(C("[data-sprite-confirm]")+".disabled");
                        await p.Fill(C("[data-sprite-name]"),"등불");
                        if(!cancel)await p.Capture(Path.Combine(tools.Evidence,"visual-create.png"));
                        await FlowPointer(p,C(cancel?"[data-sprite-cancel]":"[data-sprite-confirm]"),cancel?"cancel":"create");
                        await p.Wait(C("[data-sprite-dialog]")+"===null");
                        if(cancel)That(Frames(store).Count==0&&(await p.Eval(Inside("!layoutState.open&&!layoutState.contentIds.size")))!.GetValue<bool>(),"Cancelled sprite left a declaration or a second resource");
                    }
                    await p.Wait(Inside("layoutState.sprites.length===3&&layoutState.selected.size===1"));
                    string id=(await p.Eval(Inside("[...layoutState.selected][0]"))).S();
                    That(id.StartsWith(ns+"Sprite")&&id.Length>ns.Length+10,"Wrong owning namespace");
                    sprite=id[ns.Length..];
                    await p.Wait(Field(sprite,"SourceImage")+".disabled&&"+Field(sprite,"SourceImage")+".options.length===1");
                    await p.Wait(Field(sprite,"Name")+".value==='등불'&&"+Field(sprite,"SourceImage")+".value==="+J(image));
                    await p.Capture(Path.Combine(tools.Evidence,"visual-open.png"));
                    await p.Click(C("#layout-close"));
                    await BrowseSprite(p,C,"등불",true);
                    await p.Wait(Field(sprite,"Name")+"?.value==='등불'");
                    await p.Capture(Path.Combine(tools.Evidence,"visual-return.png"));
                    That(Frames(store).Count==1,"Sprite creation split across revisions");
                    await p.Click(C("#layout-close"));
                }catch{
                    File.WriteAllText(Path.Combine(evidence,"creation-failure.json"),J(await p.Eval(Inside("({status:$('layout-status').textContent,schemas:[...schemaEditBootstrap.keys()],ids:layoutState.sprites,selected:[...layoutState.selected],state:"+form+"?.state.textContent})"))));throw;
                }
            }
            await Preview(p);await Crop(p);
            await PickWidgetSource(p,Field("Back","Image"),Link("A"));
            await p.Fill(Field(sprite,"X"),"5");
            await p.Wait(Inside("[...$('layout-canvas').querySelectorAll('[data-sprite] img')].filter(i=>i.style.left==='-5px').length===2"));
            await PickWidgetSource(p,Field("Back","Image"),image);
            await p.Wait(C("[data-layout-id='Sample.Screens::Back'] img")+".style.width==='100%'");
            await p.Fill(Field(sprite,"X"),"2");await PickWidgetSource(p,Field("Back","Image"),Link("B"));
            await p.Click(C("#layout-close"));await Preview(p);await Check(p);
            That(Frames(store).Count==created,"Crop leaked before Save");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            async Task Save(int rev){
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+rev+"&&!"+C("#layout-undo")+".disabled");
            }
            await Save(created+1);await p.Click(C("#layout-undo"));
            await p.Wait(model+".info.revision==="+(created+2)+"&&"+Field("Start","Image")+".value===''&&"+Field("SpriteB","SourceImage")+".value===''&&"+Field(sprite,"PivotX")+".value==='0.5'");
            if(author)await p.Wait(Field(sprite,"Name")+".value==='등불'&&"+Field(sprite,"SourceImage")+".value==="+J(image));
            await Crop(p,gesture:true);await Save(created+3);
            var blocked=await p.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::SpriteB').fields.get('X'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:21});return false}catch(e){return e.message.includes('위젯')}})()"));
            That(blocked!.GetValue<bool>()&&Frames(store).Count==created+3,"Out-of-bounds sprite escaped confirmed validation");
            string remove=J(new{id=slot,revision=1,command=Guid.NewGuid().ToString("N"),operation="remove",resource=asset});
            var status=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
            That(status.I() is 400 or 409,"Referenced widget PNG was not protected: "+status);
            if(host.Trace is { } trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Ordinary Save accessed original source/compiler/project DLL");
            }
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Owner(host)){
            await Preview(p);await Check(p);
            if(author){
                await p.Wait(Field(sprite,"Name")+".value==='푸른 빛'&&"+Field("Start","Image")+".value==="+J(Link("A")));
                That((await p.Eval(Inside("layoutValue('Sample.Screens::SpriteA','SourceImage')===''&&layoutValue('Sample.Screens::SpriteA','Name')==='SpriteA'")))!.GetValue<bool>(),"Sibling sprite changed");
            }
            await p.Wait(Field(sprite,"PixelsPerUnit")+".value==="+J(author?"12.5":"100"));
            Console.WriteLine(author?"Created Sprite with density 12.5 restored after restart":"Legacy schema and data: read-only density 100, no migration");
            if(author){
                await p.Wait(Field(sprite,"SourceImage")+".disabled&&"+Field("SpriteB","SourceImage")+".disabled");
                await p.Click(C($"[data-sprite-uses='{ns+sprite}']"));
                await p.Wait(C("#reference-uses [data-consumer='Sample.Screens::Start']"));
                That((await p.Eval(C("#reference-uses option[value='sprite:Sample.Screens::SpriteA']")+"===null&&"+
                    C("#reference-uses option[value='Sample.Screens::SpriteA']")+"===null&&!!"+C("#reference-uses option[value='Sample.Screens::SpriteB']")))!.GetValue<bool>(),"An empty Sprite was offered as a replacement");
                await p.Click(C("#reference-uses [data-cancel]"));
                string lookup="(async()=>{const u=await call('/api/reference-uses?kind=picture&source="+asset+"');"+
                    "return u.uses.some(t=>t.id==="+J(ns+sprite)+"&&t.binding==='fixedSprite'&&!t.writable&&!t.options.length)&&u.uses.some(t=>t.id==='Sample.Screens::SpriteB'&&t.writable)})()";
                That((await p.Eval(Inside(lookup)))!.GetValue<bool>(),"Fixed and legacy shared sources confused after restart");
                Console.WriteLine("Stable created Sprite source and legacy SpriteB share one PNG. Confirmed Start usage opens. Only legacy assignment admits D01.");
            }
            await p.Fill(Field(sprite,"X"),"7");
            await p.Wait(Inside("layoutDirty().length===1"));
            async Task<string> Job(bool run){
                await p.Click(Q(run?"#run-preview":"#build"));
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["revision"].I()==created+3&&review["resourceRevision"].I()==1,"Draft leaked into approval");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=run?"running":"completed";
                await p.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()==state,"Widget job failed: "+(await p.Eval(job+".message")).S()+" "+host.FailureReason(id));
                return id;
            }
            string build=await Job(false);var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            That(File.ReadAllBytes(Path.Combine(output,"assets",asset)).SequenceEqual(File.ReadAllBytes(path)),"Packaged image differs");
            That(Directory.GetFiles(Path.Combine(output,"assets")).Length==1,"Atlas was duplicated");
            foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(detached,Path.GetRelativePath(output,file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
            string run=await Job(true);
            const string canvas="document.querySelector('#run-surface')";
            var captures=new List<object>();
            foreach(int w in new[]{320,480}){
                int h=w==320?180:270;
                if(w==480){
                    await p.Click("document.querySelector('[data-run-developer]')");
                    await p.Fill(Q("[data-run-resolution]"),"custom");await p.Fill(Q("#run-width"),"480");await p.Fill(Q("#run-height"),"270");await p.Click(Q("#run-resize"));
                }
                await p.Wait($"runOutput?.surfaceCursor&&{canvas}.width==={w}&&{canvas}.height==={h}&&{canvas}.getContext('2d').getImageData(60,{h/2},1,1).data[2]===150",60);
                foreach(bool a in new[]{true,false}){
                    int left=a?57:w-60-9,top=h/2-(a?6:5),n=a?8:10;
                    var actual=(await p.Eval($"Array.from({canvas}.getContext('2d').getImageData({left-1},{top-1},14,{n+2}).data)"))!.AsArray().Select(v=>(byte)v.I()).ToArray();
                    var expected=new List<byte>();
                    for(int y=-1;y<=n;y++)for(int x=-1;x<=12;x++){
                        if(y<0||y>=n||x<0||x>=12)expected.AddRange([80,120,154,255]);
                        else expected.AddRange([(byte)(10+x+(a?2:16)),(byte)(30+y+(a?2:4)),(byte)(a?150:190),255]);
                    }
                    That(actual.SequenceEqual(expected),"RunSurface crop or pivot mismatch at "+left+","+top);
                    captures.Add(new{w,h,left,top,width=12,height=n,rgbaIncludingBorder=Convert.ToBase64String(actual)});
                }
            }
            File.WriteAllText(Path.Combine(evidence,"sprite-frames.json"),J(new{hash,asset,sprite,captures}));
            await p.Click(Q("#stop"));await p.Wait(model+".jobs.find(j=>j.id==="+J(run)+").state==='cancelled'",120);
            if(author){
                // A second, genuinely compatible PNG cannot be substituted for
                // the creation source, even through an explicit D01 request.
                var otherBytes=EncodePng(32,16,2,new byte[16*97]);
                string otherPng=source+"-alternative.png";
                HostTools.WriteFixture(otherPng,otherBytes);
                await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources?.revision===1");
                await p.ChooseFile("#resource-file",otherPng);await p.Wait(model+".resourceDraft!=null");
                var alt=(await p.Eval(model+".resourceDraft.id")).S();
                await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision===2&&"+model+".resourceDraft===null");
                await p.Click(Q("#resource-close"));
                string candidate=J(new{id=alt,hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(otherBytes)).ToLowerInvariant()});
                string replace="(async()=>{const f=documents.get("+J(ns+sprite)+").fields.get('SourceImage'),t=target(f,f.saved.version),r=await call('/api/propose',t);"+
                    "try{await call('/api/submit',{...t,proposal:r.proposal,replacePicture:"+J(asset)+",value:"+J(candidate)+"});return false}catch(e){return e.message.includes('고정')}})()";
                That((await p.Eval(Inside(replace)))!.GetValue<bool>()&&Frames(store).Count==4,"Fixed Sprite accepted same-size alternate PNG");
                await p.Wait(Inside("layoutValue("+J(ns+sprite)+",'X')===7&&layoutDirty().length===1"));
                Console.WriteLine("Compatible 32x16 candidate refused for fixed Sprite at r4. Unsaved crop X=7 preserved, unbound SpriteA absent from the replacement list.");
                await p.Click(Q("#home-button"));await p.Wait("!document.querySelector('#catalog').hidden");
                await p.Click(Q("#project-list [data-open-project=other]"));await p.Wait("editors.get('other')?.ready");
                const string other="document.querySelector('iframe[data-project=other]').contentWindow";
                await BrowseSprite(p,css=>other+".document.querySelector("+J(css)+")","SpriteA");
                await p.Wait(other+".eval("+J("layoutState.spritesOnly&&!layoutState.loading&&layoutState.sprites.length===2&&layoutState.pictures.length===0&&!catalogEntries.has('"+ns+sprite+"')")+")");
                string denied="(async()=>{const t={id:schemaEditBootstrap.get('Confectory.RenderAuthoring/Sprite').owner,field:'reuse:create:Confectory.RenderAuthoring/Sprite:Foreign',version:0};"+
                    "const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:{Name:'Foreign',SourceImage:"+J(image)+",X:0,Y:0,Width:32,Height:16,PivotX:500,PivotY:500,PixelsPerUnit:'100'}});return 'accepted'}catch(e){return e.message}})()";
                var refusal=(await p.Eval(other+".eval("+J(denied)+")"))!.GetValue<string>();
                Console.WriteLine("Foreign PNG submission: "+refusal);
                That(refusal.Contains("소유자 승인 그림")&&Frames(source+"-other-store").Count==0,"Unexpected foreign PNG submission result: "+refusal);
                pass("Visual browser, import and create cancellation, native Sprite creation, search and stable rename, scoped second project and foreign PNG refusal");
            }
        }
        Same(source,original);
        Directory.Move(source,source+"-offline");
        That(File.ReadAllBytes(path).SequenceEqual(png),"Original image changed");
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--check-widgets"],30,useTemp:true);
        foreach(int w in new[]{320,480}){
            int h=w==320?180:270;
            That(proof.Code==0&&proof.Out.Contains($"width={w} control=1,1 center=60,{h/2} rgb=15,38,150 hit=1,1")&&
                proof.Out.Contains($"width={w} control=2,2 center={w-60},{h/2} rgb=35,39,190 hit=2,2"),"Detached game: "+proof.Out+proof.Err);
        }
        File.WriteAllText(Path.Combine(evidence,"sprite-detached.txt"),proof.Out);
        pass("Native RenderAuthoring sprites, numeric and pointer selection, shared and direct references, isolated crop and pivot, grouped Undo, restart, one immutable PNG, exact two-size RunSurface and detached game");
    }
}
