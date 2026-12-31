using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task ResourcePreview()
    {
        string root=Path.Combine(tools.Root,"resource-preview-example");
        var prepared=await tools.Probe("--prepare-local-editor-example",root);
        string store=prepared["store"].S(),source=Path.GetDirectoryName(prepared["project"].S())!,config=prepared["catalog"].S();
        var original=Snapshot(source);
        var other=await tools.Probe("--prepare-local-editor-example",Path.Combine(tools.Root,"other-preview"));
        string otherSource=Path.GetDirectoryName(other["project"].S())!;
        var otherOriginal=Snapshot(otherSource);
        var catalog=Parse(File.ReadAllText(config));
        var slot=Parse(File.ReadAllText(other["catalog"].S()))["projects"]![0]!.DeepClone();
        slot["id"]="other";slot["label"]="Independent preview";catalog["projects"]!.AsArray().Add(slot);
        File.WriteAllText(config,catalog.ToJsonString());
        string png=Path.Combine(tools.Root,"raster.png"),wrong=Path.Combine(tools.Root,"not-raster.png");
        File.WriteAllBytes(png,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQnHkXAAJGAYgWjYpbAAAAAElFTkSuQmCC"));
        HostTools.WriteFixtureText(wrong,"<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>");
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('counter')";
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=counter]')");await p.Wait(model+"?.ready===true");
        await p.Click(E("resource-toggle"));await p.Wait(model+".resources!=null");
        async Task<string> Import(string path,int revision)
        {
            await p.ChooseFile("#resource-file",path);await p.Wait(model+".resourceDraft!=null");
            string id=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(E("resource-import"));await p.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");return id;
        }
        string image=await Import(png,1),nonimage=await Import(wrong,2);
        await p.Click("document.querySelector('[data-resource-id="+J(image)+"]')");
        await p.Wait("!"+E("resource-image-preview")+".hidden&&"+E("resource-image-preview")+".naturalWidth===1");
        var metadata=await p.Eval(model+".resourceRead.item");
        await using var unauth=await browser.NewPage(host.Url);
        var denied=await unauth.Eval("(async()=> (await fetch('/home/resources/read',{method:'POST',headers:{'Content-Type':'application/json'},body:"+J(J(new{id="counter",resource=image,hash=metadata!["hash"].S()}))+"})).status)()");
        That(denied.I()==401||denied.I()==403,"Resource bytes exposed without host permission");
        await p.Click("document.querySelector('[data-resource-id="+J(nonimage)+"]')");
        await p.Wait(model+".resourceRead?.item.id==="+J(nonimage)+"&&"+E("resource-image-preview")+".hidden&&!"+E("resource-image-preview")+".hasAttribute('src')");
        await p.Click("document.querySelector('[data-resource-id="+J(image)+"]')");await p.Wait("!"+E("resource-image-preview")+".hidden");
        await p.Click(E("resource-close"));await p.Wait(E("resource-image-preview")+".hidden&&!"+E("resource-image-preview")+".hasAttribute('src')");
        string audio=Path.Combine(tools.Root,"sample.wav"),invalid=Path.Combine(tools.Root,"invalid.wav");
        using(var output=new BinaryWriter(File.Create(audio)))
        {
            output.Write("RIFF"u8);output.Write(3236);output.Write("WAVEfmt "u8);output.Write(16);
            output.Write((short)1);output.Write((short)1);output.Write(16000);output.Write(32000);output.Write((short)2);output.Write((short)16);
            output.Write("data"u8);output.Write(3200);for(int i=0;i<1600;i++)output.Write((short)(4000*Math.Sin(i*2*Math.PI*440/16000)));
        }
        HostTools.WriteFixtureText(invalid,"invalid waveform");
        await p.Click(E("resource-toggle"));await p.Wait(model+".resources!=null");
        string sound=await Import(audio,3),fake=await Import(invalid,4);
        await p.Fill(E("resource-filter"),"sound");await p.Wait(E("resource-list")+".children.length===2");
        string player=E("resource-audio-preview");
        await p.Click("document.querySelector('[data-resource-id="+J(sound)+"]')");
        await p.Wait("!"+player+".hidden&&"+player+".paused&&Math.abs("+player+".duration-.1)<.001");
        await p.Click("document.querySelector('[data-resource-id="+J(fake)+"]')");
        await p.Wait(model+".resourceRead?.item.id==="+J(fake)+"&&"+player+".hidden&&!"+player+".hasAttribute('src')");
        await p.Click("document.querySelector('[data-resource-id="+J(sound)+"]')");await p.Wait(player+".readyState>=1");
        await p.Click(E("resource-duplicate"));await p.Click(E("resource-layout-confirm"));
        await p.Wait(model+".resources.revision===5&&!"+model+".resourceSending");
        string twin=(await p.Eval(model+".resourceMarks[0]")).S();
        That(twin!=sound,"Audio copy reused source");
        await p.Click("document.querySelector('[data-resource-id="+J(twin)+"]')");
        await p.Wait(model+".resourceRead?.item.id==="+J(twin)+"&&!"+player+".hidden&&"+player+".paused&&Math.abs("+player+".duration-.1)<.001&&"+E("resource-content-edit")+".disabled");
        await p.Click(E("resource-close"));await p.Wait("!"+player+".hasAttribute('src')&&"+E("resource-sound")+".hidden");
        // Separate editor draft and file-staging selection, neither is a document edit.
        const string obj="Project.CounterStudio::Counter";
        string Inside(string js)=>model+".frame.contentWindow.eval("+J(js)+")";
        string field=Page.State(obj,"Count");
        string Pick(string id)=>"document.querySelector('[data-resource-id="+J(id)+"]')";
        string Tab(string id)=>"document.querySelector('[data-resource-tab="+J(id)+"]')";
        const string photo="document.querySelector('#resource-doc-media img')",wave="document.querySelector('#resource-doc-media audio')";
        await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside(field+".saved.value===3"));
        await p.Fill(Inside(field+".input"),"17");await p.Eval(Inside(field+".input.focus()"));
        await p.Wait(Inside(field+".dirty&&document.activeElement==="+field+".input"));
        await p.PointerClick(E("resource-toggle"));await p.Fill(E("resource-filter"),"");
        await p.Fill(E("resource-layout-name"),"Art");await p.Click(E("resource-new-folder"));await p.Click(E("resource-layout-confirm"));
        await p.Wait(model+".resources.revision===6&&!"+model+".resourceSending");
        string folder=(await p.Eval(model+".resources.folders[0].id")).S();
        await p.Fill(E("resource-folder"),folder);
        string nested=Path.Combine(tools.Root,"second","raster.png");
        Directory.CreateDirectory(Path.GetDirectoryName(nested)!);HostTools.WriteFixture(nested,PicturePng(0,0,255));
        string blue=await Import(nested,7);
        await p.Wait("!"+model+".resourceSending");
        await p.Fill(E("resource-search"),"rast");await p.Fill(E("resource-filter"),"image");
        await p.PointerDoubleClick(Pick(blue));await p.Wait(photo+"?.naturalWidth===2&&!"+photo+".hidden");
        await p.Escape();
        await p.Wait(model+".resourceRead?.item.id==="+J(blue)+"&&document.activeElement==="+Pick(blue)+"&&"+E("resource-search")+".value==='rast'&&"+E("resource-filter")+".value==='image'");
        await p.PointerClick(E("resource-doc-open"));await p.Wait(photo+"?.naturalWidth===2");
        await p.PointerClick(E("resource-doc-editor"));
        await p.Wait(Inside("document.activeElement==="+field+".input&&"+field+".dirty&&"+field+".input.value==='17'"));
        await p.PointerClick(E("resource-toggle"));await p.Click(E("resource-up"));
        await p.PointerClick(Pick(image));await p.Wait("!"+E("resource-doc-open")+".disabled");
        await p.PointerClick(E("resource-doc-open"));await p.Wait(photo+"?.naturalWidth===1");
        await p.PointerClick(Tab(blue));await p.Wait(photo+"?.naturalWidth===2&&document.querySelectorAll('[data-resource-tab]').length===2");
        await p.PointerClick(E("resource-doc-back"));
        await p.Wait(model+".resourceRead?.item.id==="+J(image)+"&&document.activeElement==="+Pick(image)+"&&"+E("resource-search")+".value==='rast'");
        await p.PointerClick(Tab(blue));await p.Wait(photo+"?.naturalWidth===2");
        await p.PointerClick(E("resource-doc-parent"));
        await p.Wait(model+".resourceFolder==="+J(folder)+"&&"+model+".resourceRead?.item.id==="+J(blue)+"&&document.activeElement==="+Pick(blue)+"&&!"+E("resource-search")+".value");
        await p.Click(E("resource-up"));
        await p.PointerClick(Pick(sound));await p.Wait(model+".resourceRead?.item.id==="+J(sound)+"&&!"+E("resource-doc-open")+".disabled");
        await p.ChooseFile("#resource-file",invalid);await p.Wait(model+".resourceDraft?.file.name==='invalid.wav'");
        string staged=(await p.Eval(model+".resourceDraft.id")).S();
        await p.PointerClick(E("resource-doc-open"));await p.Wait(wave+"?.readyState>=1&&Math.abs("+wave+".duration-.1)<.001&&"+wave+".paused");
        await p.Eval("(async()=>{window.tabPlayer="+wave+";tabPlayer.loop=true;await tabPlayer.play()})()");
        await p.Wait("!tabPlayer.paused&&tabPlayer.played.length>0");
        await p.PointerClick(Tab(image));await p.Wait("tabPlayer.paused&&!tabPlayer.hasAttribute('src')&&"+photo+"?.naturalWidth===1");
        await p.PointerClick(E("home-button"));await p.Click("document.querySelector('#project-list [data-open-project=other]')");
        await p.Wait("selected==='other'&&editors.get('other')?.ready&&"+E("resource-tabs")+".hidden&&!"+photo);
        await p.Click(E("resource-toggle"));await p.Wait("editors.get('other').resources?.revision===0");
        await p.ChooseFile("#resource-file",nested);await p.Wait("!!editors.get('other').resourceDraft");
        string otherImage=(await p.Eval("editors.get('other').resourceDraft.id")).S();
        await p.Click(E("resource-import"));await p.Wait("editors.get('other').resources.revision===1&&!editors.get('other').resourceSending");
        await p.PointerDoubleClick(Pick(otherImage));await p.Wait(photo+"?.naturalWidth===2&&!!"+Tab(otherImage)+"&&!"+Tab(image));
        await p.Click("document.querySelector('#project-tabs [data-editor=counter]')");
        await p.Wait("selected==='counter'&&!"+Tab(otherImage)+"&&!!"+Tab(blue)+"&&!!"+Tab(image)+"&&!"+photo);
        That(Frames(other["store"].S()).Count==0,"Other resource tab edited project");
        Same(otherSource,otherOriginal);
        await p.PointerClick(Tab(sound));await p.Wait(wave+"?.readyState>=1&&"+wave+".paused");
        await p.PointerClick(E("resource-doc-close"));
        await p.Wait("!"+Tab(sound)+"&&"+model+".resourceDraft.id==="+J(staged)+"&&"+model+".resources.revision===7");
        await p.PointerClick(Tab(blue));await p.Wait(photo+"?.naturalWidth===2");
        await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(blue));
        await p.Click(E("resource-cancel"));await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));
        await p.Wait(model+".resources.revision===8&&!"+model+".resourceSending&&!"+Tab(blue)+"&&!!"+Tab(image)+"&&!"+photo);
        await p.Click(E("resource-close"));
        // Send a real denied read on reactivation. Do not fake a result or modify host roles.
        await p.Eval("window.originalFetch=fetch;window.fetch=async(path,o)=>{if(path!=='/home/resources/read')return originalFetch(path,o);window.fetch=originalFetch;delete o.headers.Authorization;const reply=await originalFetch(path,o);window.tabDenied=reply.status;return reply}");
        await p.PointerClick(Tab(image));await p.Wait("[401,403].includes(window.tabDenied)&&!"+Tab(image)+"&&!"+photo+"&&"+E("resource-document")+".hidden");
        await p.Wait(Inside(field+".saved.value===3&&"+field+".dirty&&"+field+".input.value==='17'"));
        That((await p.Eval(model+".resources.revision")).I()==8,"Unexpected write on document visit");
        pass("Home resource tabs: two projects, same-name 1/2 px PNG, exact parent and filtered Escape focus, staged import, verified PCM16 100ms playback/teardown, missing and denied reads, Count 17 draft over 3 preserved");
        async Task ImageNavigation()
        {
            // Use identical name and bytes in two projects. Camera state must
            // never be keyed by a name or by a content hash alone.
            const int W=1699,H=591;
            var rows=new byte[(W*3+1)*H];
            for(int y=0,i=0;y<H;y++){
                i++;
                for(int x=0;x<W;x++){
                    rows[i++]=(byte)(x<W/3?224:24);
                    rows[i++]=(byte)(y<H/2?80:155);
                    rows[i++]=(byte)(x==W/2?255:54);
                }
            }
            var bytes=EncodePng(W,H,2,rows);
            string file=Path.Combine(tools.Root,"wide.png");
            HostTools.WriteFixture(file,bytes);
            string stage="document.querySelector('#resource-doc-media .picture-viewport')";
            string Tool(string key)=>"document.querySelector('[data-picture-tool="+key+"]')";
            async Task Flush()=>_ = await p.Eval("new Promise(done=>requestAnimationFrame(()=>requestAnimationFrame(()=>done(true))))");
            async Task<(double cx,double cy,double scale,double x,double y,double fit)> Bounds(string label){
                await Flush();
                var data=await p.Eval("(()=>{const r="+stage+".getBoundingClientRect(),a="+photo+".getBoundingClientRect();"+
                    "return {cx:r.left+r.width/2,cy:r.top+r.height/2,w:a.width,h:a.height,x:a.left+(a.width-r.width)/2-r.left,y:a.top+(a.height-r.height)/2-r.top,fit:Math.min((r.width-36)/1699,(r.height-36)/591),left:a.left,top:a.top}})()");
                Console.WriteLine("PNG "+label+" "+data!.ToJsonString());
                double scale=data["w"].D()/W;
                That(scale>0&&Math.Abs(data["h"].D()-scale*H)<.04,"PNG aspect ratio "+label);
                if(label=="actual")That(Math.Abs(data["left"].D()-Math.Round(data["left"].D()))<.02&&
                    Math.Abs(data["top"].D()-Math.Round(data["top"].D()))<.02,"Original pixel grid misaligned");
                return (data["cx"].D(),data["cy"].D(),scale,data["x"].D(),data["y"].D(),data["fit"].D());
            }
            async Task Match(string label,double? scale=null,double x=0,double y=0){
                var b=await Bounds(label);
                That(Math.Abs(b.scale-(scale??b.fit))<.0001&&Math.Abs(b.x-x)<.06&&Math.Abs(b.y-y)<.06,"PNG position or scale differs: "+label);
            }
            async Task Ready(string id)=>await p.Wait(Tab(id)+"?.getAttribute('aria-pressed')==='true'&&"+stage+"&&"+photo+"?.naturalWidth===1699");
            await p.Viewport(1440,980);
            await p.Eval(Inside(field+".input.focus()"));await p.PointerClick(E("resource-toggle"));
            await p.Fill(E("resource-folder"),"");await p.Fill(E("resource-filter"),"");
            string wide=await Import(file,9);await p.Wait("!"+model+".resourceSending");
            var ledger=ReadObservedBytes(Path.Combine(store,"resources.journal"));
            await p.Fill(E("resource-search"),"wide");await p.PointerDoubleClick(Pick(wide));await Ready(wide);
            await Match("fit");await p.Capture(Path.Combine(tools.Evidence,"picture-fit.png"));
            await p.PointerClick(Tool("actual"));var a=await Bounds("actual");
            That(a.scale==1&&(await p.Eval(Tool("actual")+".textContent")).S()=="100%","Original pixels not 1:1");
            await p.Capture(Path.Combine(tools.Evidence,"picture-actual.png"));
            await p.PointerClick(Tool("reset"));await Match("center",1);
            await p.PointerDrag(stage,68,-37);await Match("drag",1,68,-37);
            double wx=Math.Round(a.cx+152),wy=Math.Round(a.cy+58);
            await p.WheelAt(wx,wy,-240);await p.Wait(photo+".getBoundingClientRect().width>1800");
            var b=await Bounds("wheel");
            That(Math.Abs(b.scale-Math.Exp(.36))<.0001&&
                Math.Abs((wx-b.cx-b.x)/b.scale-(wx-a.cx-68))<.06&&Math.Abs((wy-b.cy-b.y)/b.scale-(wy-a.cy+37))<.06,"Wheel moved source pixel");
            await p.KeyPress("Home","Home",36);await Match("home");
            await p.Viewport(1024,770);await Match("compact");var c=await Bounds("compact start");
            That(c.fit<a.fit,"Viewport did not shrink");
            await p.PointerClick(Tool("in"));await Match("zoom in",c.fit*1.2);
            await p.PointerClick(Tool("out"));await Match("zoom out");
            await p.PointerClick(stage);await p.KeyPress("=","Equal",187);await Match("keyboard",c.fit*1.2);
            await p.KeyPress("-","Minus",189);await Match("minus");
            await p.TouchMode(true);
            try{
                await p.TouchPoints("touchStart",(1,c.cx-50,c.cy),(2,c.cx+50,c.cy));
                await p.TouchPoints("touchMove",(1,c.cx-90,c.cy+10),(2,c.cx+90,c.cy+10));await Flush();
                await p.TouchPoints("touchEnd");await Flush();
                var pinch=await Bounds("pinch");
                That(Math.Abs(pinch.scale/c.fit-1.8)<.02&&Math.Abs(pinch.y-10)<1,"Pinch did not follow contacts");
            }finally{await p.TouchMode(false);}
            await p.PointerClick(Tool("fit"));await Match("fit again");
            await p.PointerClick(Tool("in"));await p.PointerDrag(stage,34,21);
            await p.Viewport(1440,980);await Match("resize",a.fit*1.2,34,21);
            await p.Escape();await p.Wait("document.activeElement==="+Pick(wide)+"&&"+E("resource-search")+".value==='wide'&&!"+photo);
            await p.PointerClick(E("resource-doc-open"));await Ready(wide);await Match("list return",a.fit*1.2,34,21);
            await p.PointerClick(E("resource-doc-editor"));await p.Wait(Inside("document.activeElement==="+field+".input&&"+field+".dirty&&"+field+".input.value==='17'"));
            await p.PointerClick(Tab(wide));await Ready(wide);await Match("editor return",a.fit*1.2,34,21);
            await p.Click("document.querySelector('#project-tabs [data-editor=other]')");
            await p.Wait("selected==='other'&&!"+photo+"&&!"+Tab(wide));
            await p.PointerClick(E("resource-toggle"));await p.Wait("editors.get('other').resourceOpen");
            await p.ChooseFile("#resource-file",file);await p.Wait("!!editors.get('other').resourceDraft");
            string peer=(await p.Eval("editors.get('other').resourceDraft.id")).S();
            await p.Click(E("resource-import"));await p.Wait("editors.get('other').resources.revision===2&&!editors.get('other').resourceSending");
            string peerStore=Path.Combine(other["store"].S(),"resources.journal");
            var peerLedger=ReadObservedBytes(peerStore);
            await p.PointerDoubleClick(Pick(peer));await Ready(peer);await Match("other fit");
            await p.PointerClick(Tool("actual"));await p.PointerClick(Tool("reset"));await p.PointerDrag(stage,-45,18);await Match("other",1,-45,18);
            await p.PointerClick(Tab(otherImage));await p.Wait(photo+"?.naturalWidth===2&&!!"+stage);
            await p.PointerClick(Tab(peer));await Ready(peer);await Match("sibling return",1,-45,18);
            await p.PointerClick(E("resource-doc-close"));await p.Wait("!"+Tab(peer)+"&&!"+photo);
            await p.PointerDoubleClick(Pick(peer));await Ready(peer);await Match("closed reset");
            await p.Click("document.querySelector('#project-tabs [data-editor=counter]')");
            await p.Wait("selected==='counter'&&!"+photo+"&&!!"+Tab(wide));
            await p.PointerClick(Tab(wide));await Ready(wide);await Match("project return",a.fit*1.2,34,21);
            await p.PointerClick(E("resource-doc-editor"));
            await p.Eval("window.fetch=async(path,o)=>{if(path!=='/home/resources/read')return originalFetch(path,o);window.fetch=originalFetch;delete o.headers.Authorization;const reply=await originalFetch(path,o);window.pictureDenied=reply.status;return reply}");
            await p.PointerClick(Tab(wide));await p.Wait("[401,403].includes(window.pictureDenied)&&!"+Tab(wide)+"&&!"+stage+"&&!"+photo+"&&!"+model+".picturePositions.has("+J(wide)+")");
            await p.Wait(Inside(field+".saved.value===3&&"+field+".dirty&&"+field+".input.value==='17'"));
            That(ledger.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"resources.journal")))&&
                peerLedger.AsSpan().SequenceEqual(ReadObservedBytes(peerStore))&&File.ReadAllBytes(file).AsSpan().SequenceEqual(bytes)&&
                Frames(other["store"].S()).Count==0,"Image navigation wrote source, resource or project data");
            Same(otherSource,otherOriginal);
            pass("PNG document viewport: 1699x591 fit, 1:1 pixel alignment, off-center wheel anchor, pan, buttons/keys, pinch, resize, Esc, editor and sibling return, two projects with same bytes, close resets, denied reread forgets camera, two exact ledgers and Count draft preserved");
        }
        await ImageNavigation();
        // Exercise the actual embedded Finder, not the sidebar or file input.
        await p.Viewport(2400,1100);
        var unchanged=ReadObservedBytes(Path.Combine(store,"resources.journal"));
        await p.Eval("window.finderImports=0;window.fetch=(path,o)=>{if(path==='/home/resources/import')window.finderImports++;return originalFetch(path,o)}");
        await p.DropFinderFiles("counter",0,wrong);
        await p.Wait(E("resource-local-info")+".textContent.includes('확인 실패')&&"+E("resource-import")+".disabled");
        await p.Click(E("resource-cancel"));await p.Click(E("resource-close"));
        string Search(int index)=>Inside("document.querySelectorAll('[data-finder-window]')["+index+"].querySelector('input[type=search]')");
        await p.Fill(Search(0),"Counter");
        await p.DropFinderFiles("counter",1,png,invalid);
        await p.Wait(E("resource-local-info")+".textContent.includes('invalid.wav')&&"+E("resource-import")+".disabled");
        await p.Click(E("resource-cancel"));await p.Click(E("resource-close"));
        await p.Fill(Search(1),"second");
        await p.DropFinderFiles("counter",1,png,audio);
        string local=E("resource-local-wave");
        await p.Wait(E("resource-local-picture")+".naturalWidth===1&&!"+E("resource-import")+".disabled&&"+model+".resourceDraft.parent===null");
        await p.Fill(E("resource-local-files"),"1");
        await p.Wait(local+".paused&&Math.abs("+local+".duration-.1)<.001&&"+E("resource-local-info")+".textContent.includes('16000 Hz')");
        string held=(await p.Eval(model+".resourceDraft.id")).S();
        await p.Click(E("resource-close"));await p.Wait("!"+local+".hasAttribute('src')");
        await p.DropFinderFiles("counter",1,nested);
        await p.Wait(model+".resourceStatus.includes('기존 선택 보존')&&"+model+".resourceDraft.id==="+J(held));
        await p.Click("document.querySelector('#project-tabs [data-editor=other]')");
        await p.Wait("selected==='other'&&!"+local+".hasAttribute('src')&&!editors.get('other').resourceDraft");
        await p.Click("document.querySelector('#project-tabs [data-editor=counter]')");
        await p.Wait(model+".resourceDraft.id==="+J(held)+"&&"+local+".paused&&"+local+".readyState>=1");
        await p.Click(E("resource-cancel"));await p.Wait("!"+local+".hasAttribute('src')&&"+E("resource-local")+".hidden");
        await p.Click(E("resource-close"));
        await p.Wait(Search(0)+".value==='Counter'&&"+Search(1)+".value==='second'&&"+Inside(field+".dirty&&"+field+".input.value==='17'"));
        // The resource viewer can inspect more PCM WAVs than WidgetLayouts can bind.
        var slowBytes=File.ReadAllBytes(audio);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slowBytes.AsSpan(24),8000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(slowBytes.AsSpan(28),16000);
        string slow=Path.Combine(tools.Root,"preview-only.wav");HostTools.WriteFixture(slow,slowBytes);
        await p.DropFinderFiles("counter",1,slow);
        await p.Wait(local+".paused&&Math.abs("+local+".duration-.2)<.001&&"+E("resource-local-info")+".textContent.includes('자료 열람용')");
        await p.Click(E("resource-cancel"));await p.Click(E("resource-close"));
        await p.DropFinderFiles("counter",1,png);
        await p.Wait(E("resource-local-picture")+".naturalWidth===1&&!"+E("resource-import")+".disabled");
        await p.Eval(Inside("call('/api/disconnect',{})"));await p.Wait(Inside("!connected"));
        await p.Eval(E("resource-import")+".click()");
        await p.Wait(E("resource-import")+".disabled&&"+model+".resourceDraft.file.name==='raster.png'");
        await p.Click(E("resource-cancel"));
        Console.WriteLine("PASS Finder files: 8 kHz preview-only audio and disconnected project blocked before storage");
        That((await p.Eval("finderImports")).I()==0&&unchanged.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"resources.journal"))),"Preview sent or stored a file");
        Console.WriteLine("PASS Finder files: Chromium drag to two windows, PNG and PCM16 100ms, malformed image and mixed invalid batch blocked, pending choice, project isolation, no import, Count 17 retained");
        That(Frames(store).Count==0,"Asset previews touched revision journal");
        Same(source,original);
        pass("native managed owner-only verified PNG and paused PCM WAV metadata preview and independent paused copy, mismatched SVG/WAV not rendered, actual browser raster decode and scope-close URL disposal; zero project commits");
    }
}
