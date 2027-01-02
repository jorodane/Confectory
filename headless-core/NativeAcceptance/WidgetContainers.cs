using static Check;

sealed partial class Scenarios
{
    public Task WidgetContainers()=>TestWidgetContainers(false);
    public Task WidgetGridOverlay()=>TestWidgetContainers(true);

    public Task WidgetScrollPicker()=>TestWidgetContainers(false,scrolling:true);

    public async Task WidgetButtonPicker()
    {
        await TestWidgetContainers(false,buttonsOnly:true,empty:true);
        await TestWidgetContainers(false,buttonsOnly:true);
    }

    async Task TestWidgetContainers(bool layered,bool scrolling=false,bool buttonsOnly=false,bool empty=false)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",left=ns+"Left",start=ns+"Start";
        string picture="",canvas="",column="",row="",first="",second="",grid="",overlay="";
        const string back=ns+"Back";
        string[] modes=["scroll-x","scroll-y","scroll-free"],titles=["가로 스크롤","세로 스크롤","자유 스크롤"];
        string[] panels=new string[3],buttons=[start,back,ns+"Extra"];
        string source=Path.Combine(tools.Root,empty?"first-button":buttonsOnly?"widget-button-picker":scrolling?"widget-scroll-picker":layered?"widget-grid-overlay":"widget-containers"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string project=Path.Combine(source,"project.cproj");
        if(empty){
            // Keep the project's explicit Activate import but start with no
            // ButtonLayout or PressedBinding instances. The original sample's
            // entry expects named key bindings, so Play uses the intact case.
            var lines=File.ReadAllLines(project).Where(line=>!new[]{"Start","Back","Primary","Secondary"}
                .Any(id=>line.StartsWith("element "+id+" ",StringComparison.Ordinal)));
            Write(source,"project.cproj",string.Join("\n",lines)+"\n");
        }
        if(scrolling){
            // Give each viewport an existing button. Keep the game and both
            // original action bindings intact, with no scroll panels prebuilt.
            Write(source,"Extra.celem",File.ReadAllText(Path.Combine(source,"Start.celem"))
                .Replace("Start","Extra").Replace("data Id = 1;","data Id = 3;"));
            Write(source,"project.cproj",File.ReadAllText(project).TrimEnd()[..^1]+
                "\nelement Extra object \"Extra.celem\"; always Sample.Screens::Extra;\n}\n");
        }
        string file=source+".png";
        HostTools.WriteFixture(file,EncodePng(12,4,2,Enumerable.Range(0,4).SelectMany(_=>new byte[]{0}.Concat(Enumerable.Repeat(new byte[]{255,0,0},12).SelectMany(pixel=>pixel))).ToArray()));
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=project,approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Select(string id)=>C("[data-layout-select='"+id+"']");
        string Field(string id,string key)=>C($"[data-layout-properties='{id}'] [data-layout-field='{key}']");
        async Task<Page> Open(HomeHost host,bool import=false){
            await host.ParticipantReply("owner screens "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("[data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(import){
                await page.Click(Q("#resource-toggle"));await page.Wait(model+".resources!=null");
                await page.ChooseFile("#resource-file",file);await page.Wait(model+".resourceDraft!=null");
                await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
                await page.Click(Q("#resource-close"));
            }
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            await page.Fill(C("#catalog-search"),left);await page.Click(C("[data-select-id='"+left+"']"));
            await page.Click(C("#layout-open"));await page.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Viewport(1450,1150);return page;
        }

        string plus=C("#layout-add"),search=C("#layout-picker input");
        async Task Press(Page page,string el){
            await page.Wait(el+"?.isConnected&&!"+el+".disabled");
            var pt=await page.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,b=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:b.left+f.clientLeft+r.left+r.width/2,y:b.top+f.clientTop+r.top+r.height/2}})("+el+")");
            await page.PointerClickAt(pt!["x"].D(),pt["y"].D());
        }
        async Task Pick(Page page){
            await page.Wait(Inside("!layoutState.loading&&!layoutState.scheduled"));
            await page.Eval(plus+".scrollIntoView({block:'center'})");
            await Press(page,plus);await page.Wait(search+".matches(':focus')");
        }

        async Task Slot(Page page,string id,int x,int y,int width,int height){
            var el=C("#layout-canvas [data-layout-id='"+id+"']");
            string rect="(n=>n&&[n.offsetLeft,n.offsetTop,n.offsetWidth,n.offsetHeight].join(','))("+el+")";
            try{await page.Wait(rect+"==="+J($"{x},{y},{width},{height}"),5);}
            catch{Console.WriteLine("Unexpected geometry "+id+" "+J(await page.Eval(rect)));throw;}
        }
        async Task Expect(Page page,string id,string key,string value)=>
            await page.Wait(Field(id,key)+"?.value==="+J(value));
        await using(var host=await StartHome(config))
        await using(var page=await Open(host,!scrolling)){
            var invite=await host.ParticipantReply("invite screens Editor editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/screens/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected===true");
                if((await peer.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await peer.Click(Q("#finder-toggle"));
                await peer.Fill(Q("#catalog-search"),left);await peer.Click(Q("[data-select-id='"+left+"']"));await peer.Click(Q("#layout-open"));
                await peer.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+(empty?left:start)+"']")+"&&$('layout-add-bar').hidden&&$('layout-add').disabled");
                string anchor=(await page.Eval(Inside("schemaEditBootstrap.get(documentLayoutSchema).owner"))).S();
                That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/EmbeddedLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.embedAuthoring)"))!.GetValue<bool>(),"Participant allowed to embed");
                That((await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.uiDocuments.length)"))!.I()==0,"Guest document catalog");
                That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/CanvasLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.documentAuthoring)"))!.GetValue<bool>(),"Participant created a UI document");

                if(buttonsOnly)That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/ButtonLayout:Other",version=0})==403&&
                    (await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.buttonActions.length)"))!.I()==0,"Guest button privilege");
                Console.WriteLine("Guest menu hidden and creation denied");
            }
            async Task Begin(string term){
                await Pick(page);await page.Fill(search,term);await page.Enter();
            }
            await page.Fill(Field(left,"X"),"9");
            foreach(var term in scrolling?titles:layered?new[]{"그리드","겹치기"}:new[]{"캔버스"}){
                await Begin(term);await page.Fill(C("[data-panel-name]"),"Discard");
                await page.Click(C("[data-panel-cancel]"));await page.Wait(plus+".matches(':focus')");
                await Expect(page,left,"X","9");That(Frames(store).Count==0,"Cancel wrote a revision");
            }
            await page.Fill(Field(left,"X"),"0");
            async Task<string> Add(string term,string kind,string parent,string name,int revision){
                await Begin(term);
                string type=kind=="image"?"image":"panel";
                string title=C("[data-"+type+"-name]"),create=C("[data-"+type+"-create]");
                if(revision==1){
                    await page.Fill(title,"Left");await page.Click(create);
                    await page.Wait(C("[data-layout-panel-dialog] p:last-of-type")+"?.textContent.includes('이미 사용')");
                    That(Frames(store).Count==0,"Duplicate panel accepted");
                }
                await page.Fill(title,name);
                if(kind=="image"){
                    var sourceField=C("[data-image-source]");
                    await page.Fill(sourceField,(await page.Eval("[..."+sourceField+".options].find(o=>o.textContent.endsWith('12×4')).value")).S());
                }
                await page.Click(create);
                await SaveNewWidget(page,Inside);
                string find=Inside("[...layoutState.selected].find(id=>layoutValue(id,'Name')==="+J(name)+")");
                try{await page.Wait(model+".info.revision==="+revision+"&&!!"+find,10);}
                catch{
                    Console.WriteLine("Add failed "+name+" "+J(await page.Eval(Inside("({msg:$('layout-status').textContent,dialog:document.querySelector('dialog[open]')?.innerText,object:documents.get(schemaEditBootstrap.get(documentLayoutSchema).owner)?.fields.get('object:new')?.section?.innerText?.slice(-280)})"))));
                    throw;
                }
                string id=(await page.Eval(find)).S();
                await page.Wait(Inside("layoutState.referenceId==="+J(id)+"&&uiCatalog.family().parents.get("+J(id)+")==="+J(parent)+"&&!documents.get("+J(id)+").fields.has('DocumentTitle')"));
                if(kind!="image")await Expect(page,id,"Layout",kind);
                That(Frames(store).Count==revision,"Expected one creation");
                Console.WriteLine("I02 r"+revision+" "+kind+" "+id+" under "+parent);
                return id;
            }
            Task Set(string id,string field,string value)=>field=="Image"?PickWidgetSource(page,Field(id,field),value):page.Fill(Field(id,field),value);
            if(buttonsOnly){
                canvas=await Add("캔버스","canvas",left,"Pad",1);
                string action=C("[data-button-action]"),image=C("[data-image-source]"),create=C("[data-button-create]");
                await Set(canvas,"Width","100");
                await Begin("버튼");
                await page.Wait(C("[data-button-name]")+".value==='버튼'&&"+action+".value===''&&"+image+".value===''&&"+C("[data-text-value]")+".value===''");
                await page.Click(create);await page.Wait(action+".matches(':focus')");
                await page.Fill(action,ns+"ActivateBody");await page.Click(C("[data-button-cancel]"));
                await page.Wait(plus+".matches(':focus')");await Expect(page,canvas,"Width","100");
                That(Frames(store).Count==1,"Button cancel changed revision");
                await Set(canvas,"Width","480");await Begin("버튼");
                await page.Wait(action+".value===''");
                await page.Fill(action,ns+"ActivateBody");
                if(empty)await page.Capture(Path.Combine(tools.Evidence,"first-button-create.png"));
                await page.Click(create);
                await SaveNewWidget(page,Inside);
                string find=Inside("[...layoutState.selected].find(id=>layoutValue(id,'Name')==='버튼')");
                try{await page.Wait(model+".info.revision===2&&!!"+find,10);}
                catch{
                    Console.WriteLine("Button failed "+J(await page.Eval(Inside("({msg:$('layout-status').textContent,dlg:document.querySelector('dialog[open]')?.innerText,body:documents.get(schemaEditBootstrap.get(buttonLayoutSchema).owner)?.fields.get('object:new')?.section?.innerText?.slice(-320)})"))));
                    throw;
                }
                first=(await page.Eval(find)).S();
                Console.WriteLine("I02 r2 "+first+" in "+canvas+" after empty fields, missing action refused and cancel");
                await Slot(page,first,156,126,168,48);
                foreach(var id in new[]{canvas,first})
                    if(!(await page.Eval(Select(id)+".checked"))!.GetValue<bool>())await page.Click(Select(id));
                await Expect(page,first,"Action",ns+"ActivateBody");await Expect(page,first,"Panel",canvas);
                picture=await ManagedPicture(page,Field(first,"Image"),12,4);
                for(int i=0;i<2;i++){
                    await Expect(page,first,"Text","");await Expect(page,first,"Image","");
                    await Set(canvas,"Width","100");await Set(canvas,"Height","80");
                    await Set(first,"Width","80");await Set(first,"Height","40");
                    await Set(first,"Text","GO");await Set(first,"Image",picture);
                    await Slot(page,first,10,20,80,40);
                    await page.Wait(C("#layout-canvas [data-layout-id='"+first+"'] [data-button-literal]")+"?.textContent==='GO'");
                    That(Frames(store).Count==2+i*2,"Automatic button save");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(3+i*2)+"&&!"+C("#layout-undo")+".disabled");
                    if(i==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===4");
                        await Slot(page,first,156,126,168,48);await Expect(page,canvas,"Width","480");
                    }
                }
                Console.WriteLine("I02 r3/r4/r5 grouped save, Undo and save of panel, geometry, GO, PNG");
            }else if(scrolling){
                int[] widths=[480,320,480],heights=[240,400,320];
                for(int i=0;i<3;i++){
                    if(i>0){
                        if((await page.Eval(Select(left)+".checked"))!.GetValue<bool>())await page.Click(Select(left));
                        await page.Click(Select(left));await page.Wait(Inside("layoutState.referenceId")+"==="+J(left));
                    }
                    panels[i]=await Add(titles[i],modes[i],left,"Viewport "+i,i+1);
                    await Slot(page,panels[i],60-widths[i]/2,50-heights[i]/2,widths[i],heights[i]);
                }
                foreach(var id in panels.Concat(buttons).Append(left))
                    if(!(await page.Eval(Select(id)+".checked"))!.GetValue<bool>())await page.Click(Select(id));
                for(int step=0;step<2;step++){
                    await Set(left,"Width","168");
                    for(int i=0;i<3;i++){
                        string panel=panels[i],button=buttons[i];
                        foreach(string size in new[]{"Width","Height"}){
                            string input=Field(panel,"ScrollContent"+size),hidden=J(size=="Width"?i==1:i==0);
                            await page.Wait(input+".disabled==="+hidden+"&&"+input+".closest('label').hidden==="+hidden);
                        }
                        await Set(panel,"Width","48");await Set(panel,"Height","60");await Set(panel,"X",((i-1)*56).ToString());
                        if(i!=1)await Set(panel,"ScrollContentWidth","80");
                        if(i!=0)await Set(panel,"ScrollContentHeight","92");
                        await Set(button,"Panel",panel);await Set(button,"Width","24");await Set(button,"Height","24");
                        await Set(button,"X",i==0?"40":i==1?"0":"12");await Set(button,"Y",i==0?"0":i==1?"52":"18");
                        await Slot(page,panel,4+56*i,20,48,60);
                        await Slot(page,button,i==1?12:40,i==0?18:52,24,24);
                    }
                    That(Frames(store).Count==3+step*2,"Scroll geometry auto-saved");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(4+step*2)+"&&!"+C("#layout-undo")+".disabled");
                    if(step==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===5");
                        for(int i=0;i<3;i++){
                            await Slot(page,panels[i],60-widths[i]/2,50-heights[i]/2,widths[i],heights[i]);
                            await Expect(page,buttons[i],"Panel",i==1?ns+"Right":left);
                            await Expect(page,panels[i],"ScrollContentWidth","0");await Expect(page,panels[i],"ScrollContentHeight","0");
                        }
                    }
                }
                Console.WriteLine("I02 scroll r4 Save, r5 Undo restores all three panels and parents, r6 Save");
            }else if(layered){
                grid=await Add("그리드","grid",left,"Board",1);
                await Slot(page,grid,-180,-110,480,320);
                overlay=await Add("겹치기","overlay",grid,"Stack",2);
                await Slot(page,overlay,0,0,236,320);
                if((await page.Eval(Select(grid)+".checked"))!.GetValue<bool>())await page.Click(Select(grid));
                await page.Click(Select(grid));await page.Wait(Inside("layoutState.referenceId")+"==="+J(grid));
                first=await Add("이미지","image",grid,"Tile A",3);
                second=await Add("이미지","image",grid,"Tile B",4);
                await Slot(page,overlay,0,0,236,156);await Slot(page,first,244,0,236,156);await Slot(page,second,0,164,236,156);
                foreach(var id in new[]{left,grid,overlay,first,second,start,back})
                    if(!(await page.Eval(Select(id)+".checked"))!.GetValue<bool>())await page.Click(Select(id));
                for(int i=0;i<2;i++){
                    await Set(left,"AnchorMaxX","50");
                    await Set(grid,"Height","92");await Set(grid,"AnchorX","0");await Set(grid,"AnchorMaxX","100");
                    await Set(grid,"MarginLeft","4");await Set(grid,"MarginRight","4");
                    await Set(first,"ImageFit","stretch");await Set(second,"ImageFit","stretch");
                    await Set(grid,"GridColumns","3");await Slot(page,second,100,0,42,92);
                    await Set(grid,"GridColumns","2");await Slot(page,second,0,50,67,42);
                    await page.Click(C("[data-layout-swap='"+overlay+"'][data-direction=right]"));
                    await Slot(page,overlay,75,0,67,42);await Slot(page,first,0,0,67,42);
                    foreach(var id in new[]{start,back}){
                        await Set(id,"Panel",overlay);await Set(id,"X",id==start?"-10":"10");
                        await Set(id,"Width","60");await Set(id,"Height","24");
                    }
                    await Slot(page,start,-6,9,60,24);await Slot(page,back,14,9,60,24);
                    That(Frames(store).Count==4+i*2,"Geometry auto-saved");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(5+2*i)+"&&!"+C("#layout-undo")+".disabled");
                    if(i==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===6");
                        await Slot(page,overlay,0,0,236,156);await Expect(page,start,"Panel",left);await Expect(page,back,"Panel",ns+"Right");
                    }
                }
                await page.Capture(Path.Combine(tools.Evidence,"grid-overlay.png"));
                Console.WriteLine("I02 r5 grouped save, r6 Undo, r7 confirmed; 3/2 columns, slot swap, stacked buttons");
            }else{
                canvas=await Add("캔버스","canvas",left,"Container",1);
                await Slot(page,canvas,-180,-100,480,300);
                column=await Add("세로","column",canvas,"Vertical",2);
                await Slot(page,column,80,10,320,280);
                first=await Add("이미지","image",column,"Before",3);
                row=await Add("가로","row",column,"Horizontal",4);
                await Expect(page,row,"Width","480");await Expect(page,row,"Height","96");
                await Slot(page,row,0,168,320,112);
                second=await Add("이미지","image",row,"Inside",5);
                await page.Wait(Inside("uiCatalog.family().list("+J(column)+").join(',')")+"==="+J(first+","+row));
                for(int i=0;i<2;i++){
                    await Set(canvas,"Width","100");await Set(canvas,"Height","90");
                    await Set(column,"Width","80");await Set(column,"Height","76");
                    await Set(first,"SizeToContent","true");await Set(second,"SizeToContent","true");
                    await Slot(page,first,0,0,12,4);await Slot(page,row,0,12,80,64);
                    // Content-sized descendants feed the same parent measurement.
                    // A property change must invalidate both allocation caches.
                    if(i==0){
                        await Set(row,"Sizing","content");await Slot(page,row,34,12,12,4);
                        await Set(column,"Sizing","content");await Slot(page,column,44,37,12,16);
                        await Set(first,"ImageScale","2");await Slot(page,column,38,35,24,20);
                        await Slot(page,row,6,16,12,4);
                        await Set(row,"Sizing","anchor");await Slot(page,column,-190,-11,480,112);
                        await Set(column,"Sizing","anchor");await Slot(page,column,10,7,80,76);
                        Console.WriteLine("Created nested content 12x16 -> 24x20, row 12x4; restored anchor mode without Save");
                    }
                    await Set(first,"ImageScale","2");await Slot(page,first,0,0,24,8);
                    await Slot(page,row,0,16,80,60);await Slot(page,second,0,0,12,4);
                    await Slot(page,canvas,10,5,100,90);await Slot(page,column,10,7,80,76);
                    That(Frames(store).Count==5+2*i,"Geometry auto-saved");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(6+2*i)+"&&!"+C("#layout-undo")+".disabled");
                    if(i==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===7");
                        await Slot(page,canvas,-180,-100,480,300);await Slot(page,column,80,10,320,280);
                        await Slot(page,row,0,168,320,112);await Expect(page,first,"SizeToContent","false");
                        await Expect(page,second,"SizeToContent","false");
                    }
                }
                await page.Capture(Path.Combine(tools.Evidence,"containers.png"));
                Console.WriteLine("I02 r6 grouped save, r7 Undo, r8 confirmed; image growth moved row from 12 to 16");
            }
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host)){
            if(buttonsOnly){
                await page.Click(Select(first));
                await Expect(page,first,"Panel",canvas);await Expect(page,first,"Action",ns+"ActivateBody");
                await Expect(page,first,"Image",picture);await Expect(page,first,"Text","GO");
                if(empty){
                    // The real picker must initialize both optional contribution
                    // fields. Exercise a numeric pivot on the new button as well.
                    if(!(await page.Eval(Select(canvas)+".checked"))!.GetValue<bool>())await page.Click(Select(canvas));
                    await page.Fill(Field(canvas,"Sizing"),"content");
                    await page.Fill(Field(first,"X"),"-15.25");
                    await Slot(page,canvas,5,30,111,40);
                    await page.Eval(Field(first,"AnchorX")+".focus()");
                    await page.Wait(Inside("layoutState.referenceId==="+J(first)));
                    await page.Click(C("[data-layout-preset=anchor]"));
                    await page.Click(C("#layout-anchor-menu [data-reference-option='4']"));
                    await page.Escape();await Expect(page,first,"X","40.25");
                    await page.Fill(Field(first,"PivotX"),"0");await Expect(page,first,"X","0.25");
                    await Slot(page,canvas,5,30,111,40);
                    await page.Fill(Field(first,"X"),"1.25");await Slot(page,canvas,19,30,82,40);
                    That(Frames(store).Count==5,"Picker fit preview wrote the project");
                    Console.WriteLine("Picker canvas/button: preserved 111, direct edit recomputed 82");
                    Same(source,original);
                    pass("First ButtonLayout using the explicitly scoped module provider, zero initial controls, Home restart and grouped Undo");
                    return;
                }
                await page.Fill(Field(first,"Text"),"i");await PickWidgetSource(page,Field(first,"Image"),"");
                await CheckTextPlay(page,host,5,first,entry=>{
                    var data=entry["typedData"]!;
                    That(data["Panel"]!["reference"].S()==canvas&&data["Action"]!["reference"].S()==ns+"ActivateBody"&&
                        data["Image"]!["scalar"].S()==picture&&data["Text"]!["scalar"].S()=="GO","Wrong created button references");
                },async game=>{
                    int ack=0;
                    async Task Read(int width,int height){
                        await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
                        var px=await game.Eval("(()=>{const p=canvas.getContext('2d').getImageData(20,canvas.height/2-20,80,40).data;let red=0,lit=0,wrong=0;"+
                            "for(let i=0;i<p.length;i+=4){const y=Math.floor(i/320);if((p[i]===255)!==(y>=6&&y<33))wrong++;if(p[i]===255&&p[i+1]<5&&p[i+2]<5)red++;if(p[i]>200&&p[i+1]>140&&p[i+2]>140)lit++}return {red,lit,wrong}})()");
                        Console.WriteLine("I02 Play "+width+"x"+height+" "+px!.ToJsonString());
                        // Contain 12:4 inside 80x40. R stays 255 across the 80x27 picture including white glyphs.
                        That(px["wrong"].I()==0&&px["red"].I()>1900&&px["lit"].I()>45,"Button lost image or glyphs");
                        var box=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+r.height/2,s}})(canvas.getBoundingClientRect())");
                        foreach(int x in new[]{28,60,width-60}){
                            await game.PointerClickAt(box!["x"].D()+x*box["s"].D(),box["y"].D());ack++;
                            await game.Wait("job.frame.inputAck==="+ack+"&&job.frame.inputSequence==="+ack+"&&canvas.getContext('2d').getImageData("+(ack-1)*6+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
                            Console.WriteLine("I02 click x="+x+" ack=seq=counter="+ack);
                        }
                    }
                    await Read(300,180);await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
                    await game.Click(Q("#run-resize"));await game.Wait("canvas.width===640&&canvas.height===360");await game.Click(Q("[data-run-developer]"));
                    await Read(640,360);await game.Capture(Path.Combine(tools.Evidence,"button-picker-play.png"));
                });
                await Expect(page,first,"Text","i");await Expect(page,first,"Image","");
                That(Frames(store).Count==5,"Play mutated button");
            }else if(scrolling){
                await page.Eval(C("#layout-canvas")+".scrollIntoView({block:'center',inline:'center'})");
                for(int i=0;i<3;i++){
                    var id=panels[i];
                    if(!(await page.Eval(Select(id)+".checked"))!.GetValue<bool>())await page.Click(Select(id));
                    await Expect(page,id,"Layout",modes[i]);await Slot(page,id,4+56*i,20,48,60);
                    string el=C("#layout-canvas [data-layout-id='"+id+"']");
                    var pt=await page.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,b=f.getBoundingClientRect(),r=e.getBoundingClientRect();return [b.x+f.clientLeft+r.x+r.width/2,b.y+f.clientTop+r.y+r.height/2]})("+el+")");
                    await page.WheelAt(pt![0].D(),pt[1].D(),200);
                    await page.Wait(el+".dataset.scrollOffset==="+J(i==0?"32,0":"0,32"));
                    Console.WriteLine("I02 editor wheel "+modes[i]+" "+(await page.Eval(el+".dataset.scrollOffset")).S());
                }
                await page.Fill(Field(panels[2],"ScrollContentWidth"),"140");await Slot(page,buttons[2],70,52,24,24);
                That(Frames(store).Count==6,"Preview wrote a revision");
                Console.WriteLine("I02 preview-only width=140 versus r6 width=80");
                await page.Capture(Path.Combine(tools.Evidence,"scroll-picker.png"));
                await CheckTextPlay(page,host,6,panels[2],entry=>{
                    var data=entry["typedData"]!;
                    That(data["Layout"]!["scalar"].S()=="scroll-free"&&data["ScrollContentWidth"]!["scalar"].I()==80,"Build used preview draft");
                },CheckCreatedScrolls);
                await Expect(page,panels[2],"ScrollContentWidth","140");
                That(Frames(store).Count==6,"Play wrote a revision");
            }else if(layered){
                await Slot(page,overlay,75,0,67,42);await Slot(page,first,0,0,67,42);
                await page.Click(Select(grid));await Expect(page,grid,"Layout","grid");
                await page.Fill(Field(grid,"GridColumns"),"1");await Slot(page,overlay,0,33,142,26);
                await CheckTextPlay(page,host,7,overlay,entry=>{
                    var data=entry["typedData"]!;
                    That(data["DocumentTitle"]==null&&data["Layout"]!["scalar"].S()=="overlay","Wrong overlay Build");
                },async game=>{
                    int ack=0;
                    async Task Read(int width,int height){
                        await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
                        int cell=(width/2-16)/2,mid=4+cell+8+(cell+1)/2,y=height/2-25;
                        var px=await game.Eval("(()=>{const top=canvas.height/2-46,p=canvas.getContext('2d').getImageData(0,0,canvas.width,canvas.height).data;let reds=0,wrong=0;"+
                            "for(let y=0;y<canvas.height;y++)for(let x=0;x<canvas.width;x++){const k=(y*canvas.width+x)*4,r=p[k]===255&&p[k+1]===0&&p[k+2]===0,h=y-top;"+
                            "if(r)reds++;if(r!==(x>=4&&x<"+(4+cell)+"&&((h>=0&&h<42)||(h>=50&&h<92))))wrong++}return [reds,wrong].join(',')})()");
                        Console.WriteLine("I02 Play "+width+"x"+height+" red,mismatch "+px.S());
                        That(px.S()==(84*cell)+",0","Grid placement or draft isolation");
                        var box=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})(canvas.getBoundingClientRect())");
                        async Task Hit(int x,bool front){
                            await game.PointerClickAt(box!["x"].D()+(x+.5)*box["s"].D(),box["y"].D()+(y+.5)*box["s"].D());ack++;
                            string sample="(()=>{const c=canvas.getContext('2d'),pixel=(x,y)=>c.getImageData(x,y,1,1).data[1];let ticks=0;while(ticks<canvas.width&&pixel(ticks,0)===208)ticks++;"+
                                "return [job.frame.inputAck,job.frame.inputSequence,ticks,...[-24,0,24].map(dx=>pixel("+mid+"+dx,"+y+"))].join(',')})()";
                            try{await game.Wait(sample+"==="+J(ack+","+ack+","+(1+6*(ack-1))+(front?",120,208,208":",208,120,120")),8);}
                            finally{Console.WriteLine("I02 "+(front?"overlap":"exposed")+" ack,seq,counter width,left,center,right "+(await game.Eval(sample)).S());}
                        }
                        await Hit(mid,true);await Hit(mid-24,false);
                    }
                    await Read(300,180);await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
                    await game.Click(Q("#run-resize"));await game.Wait("canvas.width===640&&canvas.height===360");await game.Click(Q("[data-run-developer]"));
                    await Read(640,360);await game.Capture(Path.Combine(tools.Evidence,"grid-overlay-play.png"));
                });
                await Slot(page,overlay,0,33,142,26);That(Frames(store).Count==7,"Build changed the project");
            }else{
                await Slot(page,row,0,16,80,60);await Slot(page,first,0,0,24,8);
                await page.Click(Select(column));await Expect(page,column,"Layout","column");
                await page.Fill(Field(column,"Gap"),"16");await Slot(page,row,0,24,80,52);
                await CheckTextPlay(page,host,8,column,entry=>{
                    var data=entry["typedData"]!;
                    That(data["DocumentTitle"]==null&&data["Layout"]!["scalar"].S()=="column"&&data["Gap"]!["scalar"].I()==8,"Wrong panel or draft in Build");
                },async game=>{
                    async Task Read(int width,int height){
                        await game.Wait("!window.opener&&runOutput?.surfaceCursor&&canvas.width==="+width+"&&canvas.height==="+height);
                        var px=await game.Eval("(()=>{const top=canvas.height/2-50+12,p=canvas.getContext('2d').getImageData(0,0,canvas.width,canvas.height).data;let reds=0,wrong=0;"+
                            "for(let y=0;y<canvas.height;y++)for(let x=0;x<canvas.width;x++){const k=(y*canvas.width+x)*4,r=p[k]===255&&p[k+1]===0&&p[k+2]===0,h=y-top;"+
                            "if(r)reds++;if(r!==(x>=20&&((x<44&&h>=0&&h<8)||(x<32&&h>=16&&h<20))))wrong++}return [reds,wrong].join(',')})()");
                        Console.WriteLine("I02 Play "+width+"x"+height+" red,mismatch "+px.S());
                        That(px.S()=="240,0","Incorrect stacked images");
                    }
                    await Read(300,180);await game.Click(Q("[data-run-developer]"));
                    await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");await game.Click(Q("#run-resize"));
                    await Read(640,360);await game.Capture(Path.Combine(tools.Evidence,"containers-play.png"));
                });
                await Slot(page,row,0,24,80,52);
                That(Frames(store).Count==8,"Build changed the project");
            }
        }
        Same(source,original);
        pass(buttonsOnly?"Home hierarchy button, blank references, cancel and grants, explicit action, nested parent, grouped Undo, restart, draft isolation and two-size single hits":
            scrolling?"Home hierarchy plus, X/Y/free scroll, cancel and grants, grouped Undo, restart, draft isolation, clipping, swipe and single hits at two Play sizes":
            layered?"Home hierarchy grid and overlay, slots, front and rear hits, cancel and grants, grouped Undo, restart, draft isolation and two-size Play":
            "Home hierarchy plus, child canvas/column/row, sibling order, empty and nested panels, image sizing, cancel and grants, grouped Undo, restart and two-size Play");
    }

    async Task CheckCreatedScrolls(Page game)
    {
        int ack=0,count=0,active=-1;
        string Q(string css)=>"document.querySelector("+J(css)+")";
        async Task Exercise(int width,int height){
            await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+
                "&&job.frame.inputEnabled&&runOutput.scrollEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
            var box=await game.Eval("(r=>{const s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})(canvas.getBoundingClientRect())");
            double X(int i,int x)=>box!["x"].D()+(4+56*i+x+.5)*box["s"].D();
            double Y(int y)=>box!["y"].D()+(height/2-30+y+.5)*box["s"].D();
            async Task Observe(int moved,string label){
                // Compare every button pixel, including those which would be
                // visible beyond the clip. Swipe both axes past the limit.
                string read="((moved,active)=>"+"""
                    {
                      const w=canvas.width,h=canvas.height,p=canvas.getContext('2d').getImageData(0,0,w,h).data;
                      const rgb=(x,y)=>{const k=4*(y*w+x);return p[k]*65536+p[k+1]*256+p[k+2]};
                      let ticks=0,miss=0;
                      while(ticks<w&&rgb(ticks,0)===0x20d070)ticks++;
                      for(let y=6;y<h;y++)for(let x=0;x<w;x++){
                        const i=Math.floor((x-4)/56),u=x-4-56*i,v=y-h/2+30;
                        const l=i===1?12:i===moved?8:40,t=i===0?18:i===moved?20:52;
                        const inside=i>=0&&i<3&&u>=l&&u<Math.min(48,l+24)&&v>=t&&v<Math.min(60,t+24);
                        const c=rgb(x,y);
                        if(inside?c!==(active===i?0x20d070:0x50789a):c===0x50789a||c===0x20d070)miss++;
                      }
                      return [job.frame.inputAck,job.frame.inputSequence,ticks,miss].join(',');
                    }
                    """+")("+moved+","+active+")";
                string expected=ack+","+ack+","+(count==0?0:1+(count-1)*6)+",0";
                try{await game.Wait(read+"==="+J(expected),10);}
                finally{Console.WriteLine($"I02 {width}x{height} {label} active={active} ack,seq,counter width,wrong pixels "+(await game.Eval(read)).S());}
            }
            await Observe(-1,"initial");
            for(int i=0;i<3;i++){
                // Press the clipped part, then move diagonally, click the
                // newly exposed area and restore the original viewport.
                await game.PointerClickAt(X(i,i==1?20:51),Y(i==0?30:i==1?64:55));ack++;
                await Observe(-1,"clip "+i);
                await game.TouchSwipe(X(i,44),Y(56),X(i,4),Y(16));ack++;
                await Observe(i,"scroll "+i);
                await game.PointerClickAt(X(i,18),Y(30));ack++;count++;active=i;
                await Observe(i,"click "+i);
                await game.TouchSwipe(X(i,4),Y(16),X(i,44),Y(56));ack++;
                await Observe(-1,"reset "+i);
            }
        }
        await Exercise(300,180);await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
        await game.Click(Q("#run-resize"));await game.Wait("canvas.width===640&&canvas.height===360");await game.Click(Q("[data-run-developer]"));
        await Exercise(640,360);await game.Capture(Path.Combine(tools.Evidence,"scroll-picker-play.png"));
    }
}
