using static Check;

sealed partial class Scenarios
{
    public Task WidgetImage()=>TestWidgetImage(false);
    public Task WidgetImageContent()=>TestWidgetImage(true);
    async Task TestWidgetImage(bool content)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,content?"widget-image-content":"widget-image"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string file=source+".png";
        HostTools.WriteFixture(file,EncodePng(12,4,2,Enumerable.Range(0,4).SelectMany(_=>new byte[]{0}.Concat(Enumerable.Repeat(new byte[]{255,0,0},12).SelectMany(pixel=>pixel))).ToArray()));
        string other=Path.Combine(source+"-variant",Path.GetFileName(file)),blue="",gone="",invalid="";
        if(content){
            Directory.CreateDirectory(source+"-variant");
            HostTools.WriteFixture(source+"-gone.png",PicturePng(0,255,0));
            HostTools.WriteFixture(source+"-invalid.png",new byte[]{137,80,78,71,13,10,26,10});
        }
        if(content)HostTools.WriteFixture(other,EncodePng(10,8,2,Enumerable.Range(0,8).SelectMany(_=>new byte[]{0}.Concat(Enumerable.Repeat(new byte[]{0,0,255},10).SelectMany(pixel=>pixel))).ToArray()));
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string? collaborationOwnerHash=content?Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant():null;
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string[] ids=["","","",ns+"Left",ns+"Inset"];
        string Field(int n,string field)=>C($"[data-layout-properties='{ids[n]}'] [data-layout-field='{field}']");
        string Node(int n,string pane="#layout-canvas")=>C($"{pane} [data-layout-id='{ids[n]}']");
        string asset="",image="";
        async Task<Page> Open(HomeHost host,bool import){
            if(content)await host.ParticipantReply("owner screens "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("#project-list [data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(import){
                await page.Click(Q("#resource-toggle"));await page.Wait(model+".resources!=null");
                await page.ChooseFile("#resource-file",file);await page.Wait(model+".resourceDraft!=null");
                asset=(await page.Eval(model+".resourceDraft.id")).S();
                await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
                if(content){
                    async Task<string> Import(string path,int rev){
                        await page.ChooseFile("#resource-file",path);await page.Wait(model+".resourceDraft!=null");
                        string id=(await page.Eval(model+".resourceDraft.id")).S();
                        await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision==="+rev+"&&!"+model+".resourceSending");
                        return id;
                    }
                    invalid=await Import(source+"-invalid.png",2);
                    gone=await Import(source+"-gone.png",3);
                    await page.Fill(Q("#resource-layout-name"),"Variants");await page.Click(Q("#resource-new-folder"));await page.Click(Q("#resource-layout-confirm"));
                    await page.Wait(model+".resources.revision===4&&!"+model+".resourceSending");
                    await page.Fill(Q("#resource-folder"),(await page.Eval(model+".resources.folders[0].id")).S());
                    await Import(other,5);
                }
                await page.Click(Q("#resource-close"));
            }
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            await page.Fill(C("#catalog-search"),ns+"Left");await page.Click(C("[data-select-id='"+ns+"Left']"));
            await page.Click(C("#layout-open"));await page.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Click(C("#layout-compare"));await page.Fill(C(".layout-comparison select"),"1920x1080");
            return page;
        }
        async Task Preview(Page page,bool original=false){
            string[] rect={"10px,4px,60px,20px","0px,0px,80px,40px","16px,-7px,48px,48px"};
            foreach(string pane in new[]{"#layout-canvas",".layout-comparison"})
            for(int n=0;n<3;n++){
                var expected=original?"0px,40px,240px,80px":rect[n];
                await page.Wait("(n=>{const i=n?.querySelector('img');return i?.naturalWidth===12&&i.naturalHeight===4&&"+
                    "[i.style.left,i.style.top,i.style.width,i.style.height].join(',')==="+J(expected)+
                    "&&getComputedStyle(n).overflow==='hidden'})("+Node(n,pane)+")");
            }
        }
        await using(var host=await StartHome(config))
        await using(var page=await Open(host,true)){
            string add=C("[data-add-layout-image='"+ns+"Left']");
            await page.Click(add);await page.Fill(C("[data-image-name]"),"Discard");await page.Click(C("[data-image-cancel]"));
            That(Frames(store).Count==0,"Cancel added a decoration");
            for(int n=0;n<3;n++){
                if(content)add=C("[data-add-layout-image='"+ids[n==2?3:4]+"']");
                string name="Artwork "+n;
                await page.Click(add);await page.Fill(C("[data-image-name]"),name);
                string Option(string pixels)=>"[..."+C("[data-image-source]")+".options].find(o=>o.textContent.endsWith('"+pixels+"')).value";
                image=(await page.Eval(Option("12×4"))).S();
                if(content)blue=(await page.Eval(Option("10×8"))).S();
                That(Parse(image)["id"].S()==asset,"Incorrect image choice");
                await page.Fill(C("[data-image-source]"),image);await page.Click(C("[data-image-create]"));
                await SaveNewWidget(page,Inside);
                string find=Inside("[...layoutState.selected].find(id=>isLayoutImage(id)&&layoutValue(id,'Name')==="+J(name)+")");
                await page.Wait(model+".info.revision==="+(n+1)+"&&!!"+find);
                ids[n]=(await page.Eval(find)).S();
                await page.Wait(Field(n,"ImageFit")+"?.value==='contain'");
                Console.WriteLine("I02 created "+ids[n]);
            }
            if(content){
                var invite=await host.ParticipantReply("invite screens Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                    await guest.Fill(Q("#token"),invite["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                    That(await Api(guest,"/project/screens/api/widget-picture",Parse(blue))==403&&
                        await Api(guest,"/project/screens/api/linked-pictures")==403,"Viewer read a PNG or a connection");
                }
                string hash=(await page.Eval(model+".resources.items.find(x=>x.id==="+J(invalid)+").hash")).S();
                That((await page.Eval(Inside("call('/api/widget-picture',"+J(new{id=invalid,hash})+").then(()=>false,()=>true)")))!.GetValue<bool>(),"Bad PNG decoded");
                Console.WriteLine("PNG_PICKER viewer 403 and truncated PNG refused PASS");
                await StackAndGrid(page);
            }
            else{
                await Preview(page,true);
                foreach(var (name,value) in new[]{("ImageFit","cover"),("ImageScale","17"),("Image",image.Replace(Parse(image)["hash"].S(),new string('0',64)))}){
                    var blocked=await page.Eval(Inside("(async()=>{const f=documents.get("+J(ids[0])+").fields.get("+J(name)+"),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(value)+"});return false}catch(e){return true}})()"));
                    That(blocked!.GetValue<bool>()&&Frames(store).Count==3,"Invalid "+name+" admitted");
                }
                Console.WriteLine("I02 rejected unsupported fit, out-of-range scale and unapproved hash");
                for(int i=0;i<2;i++){
                    for(int n=0;n<3;n++){
                        await page.Fill(Field(n,"X"),"20");await page.Fill(Field(n,"Y"),new[]{"0","30","72"}[n]);
                        await page.Fill(Field(n,"Width"),"80");await page.Fill(Field(n,"Height"),new[]{"28","40","34"}[n]);
                    }
                    await page.Fill(Field(0,"ImageScale"),"0.75");
                    await page.Fill(Field(1,"ImageFit"),"stretch");
                    await page.Fill(Field(2,"ImageFit"),"fixed");
                    await page.Wait(Field(2,"ImageDisplayWidth")+".closest('label').hidden===false");
                    await page.Fill(Field(2,"ImageDisplayWidth"),"32");await page.Fill(Field(2,"ImageDisplayHeight"),"32");
                    await page.Fill(Field(2,"ImageScale"),"1.5");
                    await Preview(page);
                    That(Frames(store).Count==3+2*i,"Draft submitted");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(4+2*i)+"&&!"+C("#layout-undo")+".disabled");
                    if(i==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===5");
                        await Preview(page,true);
                    }
                }
                Console.WriteLine("I02 contain .75 / stretch / fixed 32x32 x1.5 in both previews, grouped r4, Undo r5 and r6");
            }
        }
        if(content){
            await ContentPlay();
            Same(source,original);
            pass("Home image content sizing, nested row/grid, PNG change, scale once, Undo, restart, two-size independent Play and draft isolation");
            return;
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host,false)){
            await Preview(page);
            await page.Click(C("[data-layout-select='"+ids[1]+"']"));
            await PickWidgetSource(page,Field(1,"Image"),"");await page.Wait(Node(1)+".querySelector('img')===null");
            await CheckTextPlay(page,host,6,ids[1],entry=>{
                var data=entry["typedData"]!;
                That(data["ImageFit"]!["scalar"].S()=="stretch"&&data["Image"]!["scalar"].S()==image,"Draft leaked into build");
                Console.WriteLine("I02 restart, approved r6 linkage keeps PNG despite draft removal");
            },async game=>{
                async Task Read(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&canvas.width==="+width+"&&canvas.height==="+height);
                    // All pixels, including the strip below the parent and the space above the fixed image.
                    var px=await game.Eval("(()=>{const top=canvas.height/2-50,p=canvas.getContext('2d').getImageData(0,0,canvas.width,canvas.height).data,c=[0,0,0,0];"+
                        "for(let y=0;y<canvas.height;y++)for(let x=0;x<canvas.width;x++){let j=(y*canvas.width+x)*4,r=p[j]===255&&p[j+1]===0&&p[j+2]===0,h=y-top,"+
                        "n=x>=30&&x<90&&h>=4&&h<24?0:x>=20&&x<100&&h>=30&&h<70?1:x>=36&&x<84&&h>=72&&h<100?2:-1;"+
                        "if(r!==(n>=0))c[3]++;if(r&&n>=0)c[n]++}return c.join(',')})()");
                    Console.WriteLine("I02 Play "+width+"x"+height+" contain,stretch,fixed,mismatch "+px.S());
                    That(px.S()=="1200,3200,1344,0","Unexpected image bounds or clipping");
                }
                async Task Activate(int x,int n){
                    var point=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+r.width/2+("+x+"-canvas.width/2)*s,y:r.top+r.height/2}})()");
                    await game.PointerClickAt(point!["x"].D(),point["y"].D());
                    await game.Wait("job.frame.inputAck==="+n+"&&canvas.getContext('2d').getImageData("+(n-1)*6+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
                    Console.WriteLine("I02 click x="+x+" ack="+n+" counter="+n);
                }
                await Read(300,180);await Activate(60,1);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
                await game.Click(Q("#run-resize"));await Read(640,360);await game.Click(Q("[data-run-developer]"));
                await Activate(60,2);await Activate(580,3);
                await game.Wait("job.frame.inputSequence===3&&job.frame.inputAck===3");
            });
            await page.Wait(Node(1)+".querySelector('img')===null");
            That(Frames(store).Count==6,"Build or Play wrote a draft");
        }
        Same(source,original);
        pass("Home Finder independent images, fit/scale, group Undo, restart, draft isolation, exact clipped pixels and click through in Play");

        async Task Slot(Page page,int n,int x,int y,int w,int h,string pane="#layout-canvas"){
            string expected=$"{x},{y},{w},{h}";
            await page.Wait("(e=>e&&[e.offsetLeft,e.offsetTop,e.offsetWidth,e.offsetHeight].join(',')==="+J(expected)+")("+Node(n,pane)+")");
        }
        async Task CheckGrid(Page page){
            await Slot(page,4,0,0,75,24);
            await Slot(page,0,0,0,20,16);
            await Slot(page,1,24,0,72,30);
            await Slot(page,2,20,60,36,12);
            await Slot(page,4,0,0,480,24,".layout-comparison");
            await Slot(page,2,222,60,36,12,".layout-comparison");
            for(int n=0;n<3;n++)
                await page.Wait("(e=>{const i=e.querySelector('img');return i?.naturalWidth==="+(n==0?10:12)+
                    "&&i.offsetWidth===e.offsetWidth&&i.offsetHeight===e.offsetHeight&&!e.querySelector('[data-layout-resize]')})("+Node(n)+")");
        }
        string Dialog(string selector)=>C(".picture-source-dialog "+selector);
        string Trigger()=>C("[data-widget-picture-source='"+ids[0]+"']");
        string Tile(string id)=>Dialog("[data-source-id='"+id+"']");
        async Task PickPng(Page page,bool first){
            string target=Parse(blue)["id"].S(),apply=Dialog("[data-source-apply]");
            async Task Start(){
                await page.Click(Trigger());
                await page.Wait(Tile(target)+"&&"+Tile(asset)+"&&!"+Tile(invalid)+"&&"+apply+".disabled");
            }
            async Task NoChange(){
                await page.Wait(Field(0,"Image")+".value==="+J(image)+"&&"+Field(0,"ImageScale")+".value==='2'&&"+Field(1,"Image")+".value==="+J(image));
                await Slot(page,0,0,0,24,8);
                That(Frames(store).Count==(first?3:5),"Picture browsing changed widget journal");
            }
            if(first){
                await Start();
                await page.Wait(Tile(gone)+".querySelector('canvas')!=null");
                await page.Click(Tile(gone));await page.Wait("!"+apply+".disabled&&"+Dialog("img")+".naturalWidth===2");
                await page.Click(Q("#resource-toggle"));await page.Fill(Q("#resource-folder"),"");
                await page.Click(Q("[data-resource-id='"+gone+"']"));await page.Wait(model+".resourceRead?.item.id==="+J(gone));
                await page.Click(Q("#resource-remove"));await page.Click(Q("#resource-layout-confirm"));
                await page.Wait(model+".resources.revision===6&&!"+model+".resourceSending");
                await page.Click(Q("#resource-close"));
                await page.Wait(Inside("!layoutState.loading&&!layoutState.pictures.some(x=>x.id==="+J(gone)+")"));
                await page.Click(apply);await page.Wait(apply+".disabled&&"+Dialog("small")+".textContent.includes('유지')");
                await page.Wait(Tile(gone)+".querySelector('[data-state=error]')&&!"+Tile(gone)+".querySelector('canvas')");
                await page.Click(Dialog("[data-source-cancel]"));await NoChange();
                Console.WriteLine("PNG_PICKER retired preview cannot replace prior draft PASS");
                await Start();
                await page.Fill(Dialog("input"),"missing-xyz");
                await page.Wait(Dialog(".source-options")+".childElementCount===0&&"+apply+".disabled");
                await page.Fill(Dialog("input"),Path.GetFileName(file));
                await page.Wait(Dialog(".source-options")+".childElementCount===2&&"+Tile(asset)+".textContent.includes('현재')&&"+Tile(target)+".textContent.includes('Variants')");
                string Color(string key,string rgba)=>"(c=>c&&c.getContext('2d').getImageData(64,48,1,1).data.join(',')==="+J(rgba)+")("+Tile(key)+".querySelector('canvas'))";
                await page.Wait(Color(asset,"255,0,0,255")+"&&"+Color(target,"0,0,255,255")+"&&"+apply+".disabled");
                await NoChange();
                Console.WriteLine("PNG_PICKER same-name widget thumbnails red and blue, selected image and draft unchanged PASS");
                await page.Click(Tile(target));await page.Wait("!"+apply+".disabled&&"+Dialog("img")+".naturalWidth===10");
                await NoChange();await page.Escape();
                await page.Wait("!"+C(".picture-source-dialog")+"&&"+Inside("document.activeElement")+"==="+Trigger());
                await NoChange();
                Console.WriteLine("PNG_PICKER same file name, empty result, Esc and focus with unrelated grid drafts PASS");
            }
            await Start();
            await page.Fill(Dialog("input"),"ＶＡＲＩＡＮＴＳ");
            await page.Wait(Dialog(".source-options")+".childElementCount===1&&!!"+Tile(target));
            await page.KeyPress("ArrowDown","ArrowDown",40);
            await page.Wait(Inside("document.activeElement")+"==="+Tile(target));
            await page.KeyPress("Enter","Enter",13);
            await page.Wait("!"+apply+".disabled&&"+Dialog("img")+".naturalWidth===10&&"+Dialog("img")+".naturalHeight===8");
            await page.Wait(Inside("(()=>{const c=document.createElement('canvas').getContext('2d');c.drawImage(document.querySelector('.picture-source-dialog img'),0,0);return c.getImageData(0,0,1,1).data.join(',')==='0,0,255,255'})()"));
            await NoChange();await page.Click(apply);
            await page.Wait("!"+C(".picture-source-dialog")+"&&"+Field(0,"Image")+".value==="+J(blue));
            await Slot(page,0,0,0,20,16);
            await page.Wait(Inside("document.activeElement")+"==="+Trigger()+"&&"+Field(1,"Image")+".value==="+J(image));
            Console.WriteLine("PNG_PICKER exact blue pixels, draft apply, auto dimensions and restored focus PASS");
        }
        async Task StackAndGrid(Page page){
            await page.Click(C("[data-layout-select='"+ids[4]+"']"));
            Task Set(int n,string key,string value)=>key=="Image"?PickWidgetSource(page,Field(n,key),value):page.Fill(Field(n,key),value);
            for(int i=0;i<2;i++){
                await Set(3,"Layout","grid");await Set(3,"Height","120");await Set(3,"AnchorMaxX","50");
                await Set(4,"Layout","row");await Set(4,"Gap","4");
                await Set(4,"AnchorX","0");await Set(4,"AnchorY","0");await Set(4,"PivotY","0");
                await Set(4,"Y","0");await Set(4,"Height","24");await Set(4,"AnchorMaxX","100");
                await Set(2,"AnchorMaxX","100");
                for(int n=0;n<3;n++)await Set(n,"SizeToContent","true");
                await Set(2,"PivotX","50");
                await page.Wait(Field(0,"Width")+".disabled&&"+Field(0,"Height")+".disabled");
                await Slot(page,0,0,0,12,4);await Slot(page,1,16,0,12,4);
                await Set(0,"ImageScale","2");await Slot(page,1,28,0,12,4);
                await Set(0,"Image","");await Slot(page,0,0,0,24,8);await Slot(page,1,28,0,12,4);
                await Set(0,"Image",image);await PickPng(page,i==0);await Slot(page,0,0,0,20,16);await Slot(page,1,24,0,12,4);
                await Set(1,"ImageFit","fixed");await Set(1,"ImageDisplayWidth","48");
                await Set(1,"ImageDisplayHeight","20");await Set(1,"ImageScale","1.5");
                await Set(2,"ImageFit","stretch");await Set(2,"ImageScale","3");
                await CheckGrid(page);
                await Set(3,"Height","140");await Slot(page,2,20,70,36,12);
                await Set(3,"AnchorMaxX","60");await Slot(page,2,27,70,36,12);
                await Set(3,"Height","120");await Set(3,"AnchorMaxX","50");await CheckGrid(page);
                That(Frames(store).Count==3+2*i,"Sizing or reflow wrote a revision");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(4+2*i)+"&&!"+C("#layout-undo")+".disabled");
                Console.WriteLine("I02 content nested row, grid, source exchange, no image fallback, parent resize, group r"+(4+2*i));
                if(i==0){
                    await page.Click(Q("#settings-toggle"));await page.Click(Q("#settings-images"));
                    await page.Wait(Q("#linked-rows")+".children.length===2&&!"+Link(gone));
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===5");
                    await page.Wait(Q("#linked-rows")+".children.length===1&&"+Link(asset)+"&&!"+Link(Parse(blue)["id"].S()));
                    await page.Click(Q("#settings-toggle"));
                    Console.WriteLine("LINKED_PNG r4 distinct direct bindings, removed file excluded, r5 Undo invalidates old link PASS");
                    for(int n=0;n<3;n++)await page.Wait(Field(n,"SizeToContent")+".value==='false'&&"+Field(n,"Width")+".value==='240'&&"+Field(n,"Image")+".value==="+J(image));
                    await page.Wait(Field(3,"Layout")+".value==='canvas'&&"+Field(4,"Layout")+".value==='canvas'");
                }
            }
        }
        string Link(string id)=>Q("#linked-rows [data-link^='"+id+":']");
        async Task CheckSettings(Page page){
            string ledger=Path.Combine(store,"resources.journal"),journal=Path.Combine(store,"confirmed.journal");
            byte[] initialResources=ReadObservedBytes(ledger),initialProject=ReadObservedBytes(journal);
            string target=Parse(blue)["id"].S(),rows=Q("#linked-rows"),dialog=Q("#linked-view"),img=Q("#linked-image");
            await page.Click(Q("#settings-toggle"));
            await page.Wait(model+".settings&&"+model+".resolutions&&!"+Q("#resolution-form")+".disabled");
            await page.Fill(Q("#resolution-name"),"Private");await page.Fill(Q("#resolution-width"),"321");
            await page.Fill(Q("#resolution-height"),"183");await page.Click(Q("#resolution-add"));
            await page.Wait(model+".resolutionDraft?.items.some(r=>r.width===321&&r.height===183)");
            string viewport=Q("#settings-content"),entry=Q("#resolution-name");
            async Task Nav(string key,int code,string tab){
                await page.KeyPress(key,key,code);
                await page.Wait("document.activeElement==="+Q("#settings-"+tab)+"&&"+Q("#settings-"+tab)+".getAttribute('aria-selected')==='true'&&[...document.querySelectorAll('#settings-tabs button')].filter(b=>b.tabIndex===0).length===1&&document.querySelectorAll('#settings-content [role=tabpanel]:not([hidden])').length===1");
            }
            for(int n=0;n<9;n++){
                await page.Fill(entry,"Local "+n);await page.Fill(Q("#resolution-width"),(411+n).ToString());
                await page.Fill(Q("#resolution-height"),"177");await page.Click(Q("#resolution-add"));
            }
            var draft=(await page.Eval("JSON.stringify("+model+".resolutionDraft)")).S();
            await page.Fill(entry,"Unsubmitted");
            await page.Eval(entry+".focus();void 0");
            await page.KeyPress("Home","Home",36);await page.KeyPress("ArrowRight","ArrowRight",39);
            await page.Wait("document.activeElement==="+entry+"&&"+entry+".selectionStart===1&&!"+Q("#settings-main")+".hidden");
            await page.Click(Q("#settings-general"));
            await page.Eval(viewport+".scrollTop=101;void 0");
            await page.Wait(viewport+".scrollTop===101");
            await Nav("ArrowLeft",37,"build");await page.Wait(viewport+".scrollTop===0");
            await Nav("ArrowRight",39,"general");await page.Wait(viewport+".scrollTop===101");
            await Nav("End",35,"build");await Nav("ArrowLeft",37,"packs");await Nav("Home",36,"general");
            await page.Escape();await page.Wait(Q("#project-settings")+".hidden&&!document.querySelector('#project-menu:popover-open')&&document.activeElement==="+Q("#project-title"));
            await page.Click(Q("#settings-toggle"));
            await page.Wait(viewport+".scrollTop===101&&"+entry+".value==='Unsubmitted'");
            await Nav("ArrowRight",39,"images");
            Console.WriteLine("SETTINGS_TABS five tabs, roving focus, wrap and Home/End, input caret, Esc, 101px scroll and unsubmitted form PASS");
            await page.Wait(rows+".children.length===2&&"+Link(target)+".textContent.includes('Variants')&&"+Link(asset));
            await page.Fill(Q("#linked-search"),"Variants");await page.Wait(rows+".children.length===1&&"+Link(target));
            await page.Fill(Q("#linked-search"),Path.GetFileName(file));await page.Wait(rows+".children.length===2");
            foreach(var (id,rgb) in new[]{(asset,"255,0,0,255"),(target,"0,0,255,255")}){
                await page.Eval(Link(id)+".focus();void 0");await page.Click(Link(id));
                await page.Wait(dialog+".open&&!"+img+".hidden");
                That((await page.Eval("(()=>{const c=document.createElement('canvas').getContext('2d');c.drawImage("+img+",0,0);return c.getImageData(0,0,1,1).data.join(',')})()")).S()==rgb,"Wrong confirmed PNG");
                await page.Click(Q("#linked-size"));await page.Wait("getComputedStyle("+img+").maxWidth==='none'&&"+img+".width==="+img+".naturalWidth");
                await page.Click(Q("#linked-size"));await page.Wait("getComputedStyle("+img+").maxWidth==='100%'");
                if(id==asset)await page.Click(Q("#linked-close"));else await page.Escape();
                await page.Wait("!"+dialog+".open&&!"+img+".hasAttribute('src')&&document.activeElement==="+Link(id)+"&&"+Link(id)+".getAttribute('aria-pressed')==='true'&&"+Q("#linked-search")+".value==="+J(Path.GetFileName(file)));
            }
            await page.Click(Q("#settings-images"));
            await Nav("ArrowRight",39,"languages");await Nav("ArrowRight",39,"packs");
            await Nav("ArrowLeft",37,"languages");await Nav("ArrowLeft",37,"images");
            await page.Wait(Link(target)+"?.getAttribute('aria-pressed')==='true'&&"+Q("#linked-search")+".value==="+J(Path.GetFileName(file)));
            await page.Escape();await page.Wait(Q("#project-settings")+".hidden");await page.Click(Q("#settings-toggle"));
            await page.Wait("document.activeElement==="+Q("#settings-images"));
            await page.Wait(Link(target)+"?.getAttribute('aria-pressed')==='true'&&"+Q("#linked-search")+".value==="+J(Path.GetFileName(file)));
            // Withhold authorization for just this real Home read after the list loaded.
            await page.Eval("window.savedLinkedFetch=window.fetch;window.fetch=async(path,o)=>{if(path==='/home/resources/read'){delete o.headers.Authorization;const r=await savedLinkedFetch(path,o);window.linkDenied=r.status;return r}return savedLinkedFetch(path,o)};void 0");
            await page.Click(Link(target));await page.Wait("window.linkDenied===401&&!"+dialog+".open&&!"+img+".hasAttribute('src')&&!"+rows+".children.length&&"+Q("#linked-status")+".textContent.includes('권한')");
            await page.Eval("window.fetch=savedLinkedFetch;void 0");
            await page.Click(Q("#linked-refresh"));await page.Wait(rows+".children.length===2&&!"+Q("#linked-rows [aria-pressed=true]"));
            await page.Click(Link(asset));await page.Wait(dialog+".open&&!"+img+".hidden");
            await page.Eval("window.fetch=async(path,o)=>{if(path.startsWith('/home/status?')){delete o.headers.Authorization;const r=await savedLinkedFetch(path,o);window.statusDenied=r.status;return r}return savedLinkedFetch(path,o)};void 0");
            await page.Wait("window.statusDenied===401&&!"+dialog+".open&&!"+img+".hasAttribute('src')&&!"+rows+".children.length&&"+Q("#project-settings")+".hidden&&!"+Q("#resolution-rows")+".children.length&&!"+Q("#settings-pack-list")+".children.length&&"+model+".settings===null");
            await page.Eval("window.fetch=savedLinkedFetch;void 0");
            await page.Click(Q("#settings-toggle"));
            await page.Wait("!"+Q("#project-settings")+".hidden&&"+model+".settings&&"+rows+".children.length===2&&!"+Q("#linked-rows [aria-pressed=true]")+"&&"+Q("#linked-search")+".value===''");
            await page.Click(Q("#settings-general"));await page.Wait(entry+".value==='Unsubmitted'&&"+viewport+".scrollTop===101");
            Console.WriteLine("SETTINGS_TABS 401 clears panels and selected image, fresh read restores local resolution entry and position PASS");
            That(initialResources.AsSpan().SequenceEqual(ReadObservedBytes(ledger))&&initialProject.AsSpan().SequenceEqual(ReadObservedBytes(journal)),"Settings browsing wrote a journal");
            Console.WriteLine("LINKED_PNG status 401 during open viewer clears pixels, resource and confirmed journal bytes unchanged PASS");
            That((await page.Eval("JSON.stringify("+model+".resolutionDraft)==="+J(draft)+"&&"+Field(0,"Image")+".value==="+J(image)+"&&"+model+".info.revision===6&&!"+model+".resourceSending"))!.GetValue<bool>()&&Frames(store).Count==6,"Settings replaced a draft");
            await page.Click(Q("#settings-build"));await page.Click(Q("#resolution-close"));
            await page.Eval(C("#layout-resolution")+".focus();void 0");
            await page.Fill(C("#layout-resolution"),"add");
            await page.Wait("!"+Q("#project-settings")+".hidden&&!"+Q("#settings-main")+".hidden&&document.activeElement==="+Q("#resolution-preset")+"&&"+entry+".value==='Unsubmitted'");
            await page.Click(Q("#resolution-reset"));await page.Click(Q("#resolution-close"));
            await page.Wait(Inside("document.activeElement===$('layout-resolution')"));
            Console.WriteLine("SETTINGS_TABS resolution shortcut forces general from build and returns to initiating editor PASS");
            Console.WriteLine("LINKED_PNG host restart, same-name two IDs and RGB, fit/original, filter, Esc and button focus, reopen, Home 401 and refresh, resolution and private image drafts PASS");
        }
        async Task ContentPlay(){
            await using var host=await StartHome(config,traceLinux:false);
            await using var page=await Open(host,false);
            await CheckGrid(page);
            await page.Click(C("[data-layout-select='"+ids[0]+"']"));
            var blocked=await page.Eval(Inside("(async()=>{const f=documents.get("+J(ids[0])+").fields.get('Width'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:21});return false}catch(e){return e.message.includes('위젯')}})()"));
            That(blocked!.GetValue<bool>()&&Frames(store).Count==6,"Inconsistent width admitted");
            await PickWidgetSource(page,Field(0,"Image"),image);await Slot(page,0,0,0,24,8);await Slot(page,1,28,0,72,30);
            await CheckSettings(page);
            await CheckTextPlay(page,host,6,ids[0],entry=>{
                var data=entry["typedData"]!;
                That(data["SizeToContent"]!["scalar"]!.GetValue<bool>()&&data["Width"]!["scalar"].I()==20&&data["Image"]!["scalar"].S()==blue,"Draft leaked into build");
                Console.WriteLine("I02 r6 restart, inconsistent width rejected, linkage 20x16 blue, private draft 24x8 red");
            },async game=>{
                async Task Read(int width,int height,int expectedRed){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&canvas.width==="+width+"&&canvas.height==="+height);
                    var px=await game.Eval("(()=>{const top=canvas.height/2-60,p=canvas.getContext('2d').getImageData(0,0,canvas.width,canvas.height).data,c=[0,0,0],cell=canvas.width/4,start=Math.round((cell-36)/2);"+
                        "for(let y=0;y<canvas.height;y++)for(let x=0;x<canvas.width;x++){let j=(y*canvas.width+x)*4,h=y-top,"+
                        "r=p[j]===255&&p[j+1]===0&&p[j+2]===0,b=p[j]===0&&p[j+1]===0&&p[j+2]===255;"+
                        "if(r)c[0]++;if(b)c[1]++;if(b!==(x<20&&h>=0&&h<16)||r!==((x>=24&&x<Math.min(cell,96)&&h>=0&&h<24)||(x>=start&&x<start+36&&h>=60&&h<72)))c[2]++}return c.join(',')})()");
                    Console.WriteLine("I02 content "+width+"x"+height+" red,blue,mismatch "+px.S());
                    That(px.S()==expectedRed+",320,0","Content image resized or clipped incorrectly");
                }
                await Read(300,180,1656);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
                await game.Click(Q("#run-resize"));await Read(640,360,2160);
            });
            await Slot(page,0,0,0,24,8);That(Frames(store).Count==6,"Build submitted the private edit");
        }
    }
}
