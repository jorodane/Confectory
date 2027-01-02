using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task WidgetFlow()=>TestLayout(false);
    public Task WidgetScroll()=>TestLayout(true);
    public Task WidgetSnap()=>TestLayout(true,snap:true);
    public Task WidgetHandles()=>TestLayout(true,handles:true);
    public Task WidgetReferences()=>TestLayout(true,references:true);
    public Task WidgetPresets()=>TestLayout(true,presets:true);
    public Task WidgetFractions()=>TestLayout(true,presets:true,fractions:true);
    public Task WidgetOffsets()=>TestLayout(true,presets:true,fractions:true,offsetTest:true);
    public Task WidgetInteger()=>TestLayout(true,presets:true,legacy:true);
    async Task TestLayout(bool scroll,bool fractions=false,bool legacy=false,bool snap=false,bool handles=false,bool references=false,bool presets=false,bool offsetTest=false)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,scroll?"scroll":"flow"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        if(legacy){
            string pack=Path.Combine(source,"packs","ui-order");
            foreach(string layout in new[]{"Canvas","Button","Image","Text","Embedded"}){
                string file=layout+"Layout.celem";
                Write(pack,file,System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(Path.Combine(pack,file)),
                    @"(field (?:(?:Anchor(?:Max)?|Pivot)?[XY]|Margin(?:Left|Right|Top|Bottom)) single general )double;", "$1int;"));
            }
        }
        // Plain linked CanvasLayout declarations, using the unmodified sample game.
        string manifest=File.ReadAllText(Path.Combine(source,"project.cproj")).TrimEnd()[..^1];
        void Panel(string name,int id,int parent,int order,int w,int h)
        {
            string template=File.ReadAllText(Path.Combine(source,"Left.celem"));
            foreach(var (key,value) in new[]{("Id",id),("ParentId",parent),("Order",order),("Width",w),("Height",h),("AnchorY",0),("PivotY",0)})
                template=System.Text.RegularExpressions.Regex.Replace(template,"data "+key+@" = \d+;","data "+key+" = "+value+";");
            Write(source,name+".celem",template.Replace("Sample.Screens::Left",ns+name).Replace("\"Left\"",J(name)));
            manifest+=$"\nelement {name} object \"{name}.celem\"; always {ns+name};";
        }
        Panel("Rail",4,scroll?2:1,3,32,28);Panel("Header",5,2,3,36,24);
        Panel("Tile",6,scroll?5:3,3,26,20);Panel("Tail",7,scroll?5:3,4,26,20);
        Write(source,"project.cproj",manifest+"\n}\n");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string? secret=presets?Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant():null;
        string? collaborationOwnerHash=secret is null?null:Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="Flow",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string id,string name)=>C($"[data-layout-properties='{ns+id}'] [data-layout-field='{name}']");
        string Arrow(string id,string direction)=>C($"[data-layout-swap='{ns+id}'][data-direction='{direction}']");
        async Task Preview(Page page){
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            foreach(string n in new[]{"Compact","Start","Back","Left","Right","Inset","Rail","Header","Tile","Tail"}){
                await page.Fill(C("#catalog-search"),ns+n);
                string select=C("[data-select-id='"+ns+n+"']");
                await page.Wait(select+"!=null");
                if(!(await page.Eval(select+".checked"))!.GetValue<bool>())await page.Click(select);
            }
            await page.Fill(C("#catalog-search"),"");
            await page.Click(C("#layout-open"));
            await page.Wait(Inside("!layoutState.loading&&layoutState.ids.size===13&&layoutState.screens.length===2"));
        }
        async Task<Page> Owner(HomeHost host){
            if(secret!=null)await host.ParticipantReply("owner screens "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("#project-list [data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            if(!presets)await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            await Preview(page);return page;
        }
        async Task Resolutions(Page page,bool reopen){
            const string main="#layout-resolution",a=".layout-comparison:first-child",b=".layout-comparison:last-child";
            string Row(string key)=>"[data-resolution-row='"+key+"']";
            async Task Choose(string selector,string key){
                await page.Wait(C(selector)+".querySelector('option[value=\""+key+"\"]')");
                await page.Fill(C(selector),key);
            }
            async Task Add(string name,int w,int h){
                await page.Fill(Q("#resolution-name"),name);await page.Fill(Q("#resolution-width"),w.ToString());
                await page.Fill(Q("#resolution-height"),h.ToString());await page.Click(Q("#resolution-add"));
            }
            async Task Settings(){
                await Choose(main,"add");await page.Wait("!"+Q("#project-settings")+".hidden&&!"+Q("#resolution-save")+".closest('section').hidden");
            }
            await page.Fill(C("#layout-screen"),ns+"Compact");
            if(!reopen){
                await Settings();
                await page.Wait(Q(Row("1920x1080"))+"!=null");
                await Add("Test",320,180);await Add("Test",480,270);await Add("Portrait",180,320);
                await Add("Duplicate",320,180);
                await page.Wait(Q("#resolution-status")+".textContent.includes('이미')");
                await page.Fill(Q("#resolution-preset"),"720x1280");
                That((await page.Eval("!"+C(main)+".querySelector('[value=\"320x180\"]')"))!.GetValue<bool>()&&Frames(store).Count==3,"Unconfirmed project list leaked");
                await page.Click(Q("#resolution-reset"));await page.Wait("!"+Q(Row("320x180")));
                await Add("Test",320,180);await Add("Test",480,270);await Add("Portrait",180,320);
                await page.Click(Q("#resolution-save"));await page.Wait(model+".info.revision===4&&!"+Q("#resolution-undo")+".disabled");
                await page.Click(Q("#resolution-close"));
            }
            await Choose(main,"320x180");
            await page.Click(C("#layout-compare"));await page.Click(C("#layout-compare"));
            await Choose(a+" select","480x270");await Choose(b+" select","180x320");
            const string canvas=".layout-comparison-canvas";
            string View(string pane)=>C(pane+" "+canvas);
            await page.Wait(View(a)+".dataset.viewport==='480x270'&&"+View(b)+".dataset.viewport==='180x320'");
            string read="(()=>{return [$('layout-canvas'),...document.querySelectorAll('.layout-comparison-canvas')].map(c=>{"+
                "const rect=e=>e.getBoundingClientRect(),r=rect(c),s=r.width/c.offsetWidth,find=n=>c.querySelector('[data-layout-id=\"Sample.Screens::'+n+'\"]'),"+
                "left=rect(find('Left')),start=rect(find('Start'));return [c.dataset.viewport,Math.round((left.y-r.y)/s)-c.clientTop,Math.round(left.height/s),"+
                "Math.round((start.x-r.x)/s)-c.clientLeft,Math.round((start.y-r.y)/s)-c.clientTop,getComputedStyle(find('Left')).overflow]})})()";
            var geometry=await page.Eval(Inside(read));
            That(geometry!.ToJsonString()==J(new object[]{new object[]{"320x180",40,100,35,110,"hidden"},new object[]{"480x270",40,190,35,110,"hidden"},
                new object[]{"180x320",40,240,35,110,"hidden"}}),"Resolution, anchors or pivot differ: "+geometry);
            File.WriteAllText(Path.Combine(tools.Evidence,reopen?"reopened-resolutions.json":"resolutions.json"),geometry.ToJsonString());
            await Choose(b+" select","1920x1080");
            await page.Wait(View(b)+".dataset.viewport==='1920x1080'&&Math.abs("+View(b)+".getBoundingClientRect().width/"+View(b)+".getBoundingClientRect().height-16/9)<0.001");
            await Choose(b+" select","180x320");
            if(reopen){
                await page.Wait(C(a+" select")+".selectedOptions[0].textContent.includes('Test')");
                That(Frames(store).Count==6,"Preview created extra revisions");
                Console.WriteLine("I01 repeated landscape and portrait geometry after host restart, full-HD fit");
                return;
            }
            await page.Fill(Field("Left","Gap"),"12");
            await Settings();await page.Fill(Q(Row("320x180")+" input"),"Renamed");
            await page.Click(Q(Row("480x270")+" button"));
            await page.Click(Q("#resolution-save"));await page.Wait(model+".info.revision===5");
            await page.Wait(C(main)+".selectedOptions[0].textContent.includes('Renamed')&&"+View(a)+".dataset.viewport==='320x180'&&"+View(b)+".dataset.viewport==='180x320'");
            That((await page.Eval(C("#layout-screen")+".options.length===2&&"+Field("Left","Gap")+".value==='12'"))!.GetValue<bool>(),"Preset removal mutated ScreenLayout or pending UI data");
            await page.Click(Q("#resolution-undo"));await page.Wait(model+".info.revision===6&&"+Q(Row("480x270"))+"!=null");
            await page.Wait(C(main)+".selectedOptions[0].textContent.includes('Test')&&"+View(a)+".dataset.viewport==='320x180'");
            string Post(int v,int w)=>"fetch('/home/resolutions',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(new{id="screens",version=v,undo=false,items=new[]{new{width=w,height=180,name="x"}}}))+"}).then(r=>r.status)";
            That((await page.Eval(Post(1,999))).I()==409&&(await page.Eval(Post(3,8193))).I()==400&&Frames(store).Count==6,"Stale/invalid list wrote to journal");
            await page.Click(Q("#resolution-close"));
            await page.Fill(Field("Left","Gap"),"10");
            await page.Wait(Inside("!layoutDirty().length"));
            Console.WriteLine("I01 duplicate refusal, cancel, exact pair rename, isolated removal, grouped Undo, stale + invalid refusal");
        }
        async Task Arrange(Page page){
            Task Edit(string name,string field,string value)=>page.Fill(Field(name,field),value);
            await Edit("Compact","Width","320");
            if(scroll){
                await Edit("Left","Layout","scroll-y");await Edit("Left","Gap","10");
                await Edit("Left","ScrollContentHeight","240");
                await Edit("Left","AnchorY","0");await Edit("Left","AnchorMaxY","100");
                await Edit("Left","MarginTop","40");await Edit("Left","MarginBottom","40");
                await Edit("Inset","Height","60");await Edit("Inset","X","0");
                await Edit("Back","Panel",ns+"Left");
                await Edit("Right","Layout","scroll-free");await Edit("Right","ScrollContentWidth","260");
                await Edit("Header","Layout","scroll-x");
                await page.Wait("!"+C("#layout-save")+".disabled");
                return;
            }
            await Edit("Right","ParentId","1");await Edit("Inset","ParentId","2");
            await Edit("Start","Panel",ns+"Inset");await Edit("Back","Panel",ns+"Inset");
            foreach(var (name,mode) in new[]{("Left","row"),("Right","column"),("Inset","grid")}){
                await Edit(name,"Layout",mode);await Edit(name,"Gap","8");
                if(name!="Left")await Edit(name,"AnchorX","0");
                await Edit(name,"AnchorMaxX","100");await Edit(name,"AnchorY","0");await Edit(name,"AnchorMaxY","100");
            }
            foreach(string side in new[]{"Left","Right","Top","Bottom"})await Edit("Left","Padding"+side,"8");
            await Edit("Inset","GridColumns","0");
            await page.Wait(C("#layout-canvas")+".dataset.invalid!=='0'&&"+C("#layout-save")+".disabled");
            await Edit("Inset","GridColumns","2");
            async Task Exchange(string id,string direction){
                string cmd=C("#layout-scroll [data-preview-order='"+direction+"']");
                await page.Click(C("[data-widget-move='"+ns+id+"']"));
                await page.Wait(cmd+"?.offsetWidth>0&&!"+cmd+".disabled&&"+Inside("layoutState.referenceId==="+J(ns+id)));
                await page.ProjectPointer(cmd,cmd);
            }
            await Exchange("Right","right");await page.Wait(Field("Rail","Order")+".value==='2'");
            await Exchange("Inset","down");await page.Wait(Field("Header","Order")+".value==='0'");
            await page.Wait(Arrow("Back","right")+".disabled");
            await page.Click(C("[data-widget-move='"+ns+"Back']"));
            await page.Wait(C(".layout-order [data-preview-order=right]")+".disabled");
            await Exchange("Start","down");
            await page.Wait(Inside("layoutState.referenceId==='Sample.Screens::Start'&&document.activeElement===$('layout-canvas')"));
            await page.Capture(Path.Combine(tools.Evidence,"camera-grid.png"));
            await page.Wait(Inside("layoutValue('Sample.Screens::Start','Order')===3&&layoutValue('Sample.Screens::Tile','Order')===1&&layoutValue('Sample.Screens::Back','Order')===2&&!$('layout-save').disabled"));
        }
        async Task<(double x,double y)> Point(Page page,string element,int dx,int dy){
            var r=await page.Eval("(n=>{n.parentElement.scrollIntoView({block:'center'});const f=n.ownerDocument.defaultView.frameElement,"+
                "b=f.getBoundingClientRect(),r=n.getBoundingClientRect();return {x:r.left+b.left+f.clientLeft,y:r.top+b.top+f.clientTop}})("+element+")");
            return (r!["x"].D()+dx,r["y"].D()+dy);
        }
        async Task Geometry(Page page){
            if(scroll){
                await page.Fill(C("#layout-screen"),ns+"Compact");
                string left=C("[data-layout-id='Sample.Screens::Left']");
                await page.Wait(Field("Left","ScrollContentHeight")+".value==='240'&&"+left+".dataset.scrollOffset==='0,0'");
                string start=C("[data-layout-id='Sample.Screens::Start']");
                string top=start+".getBoundingClientRect().top-"+left+".getBoundingClientRect().top";
                await page.Wait(top+"===70");
                await page.Eval(Field("Start","AnchorX")+".focus({preventScroll:true})");
                var markers=Inside("""
                  (()=>{const panel=$('layout-canvas').querySelector('[data-layout-id="Sample.Screens::Left"]'),
                    layer=panel.querySelector('[data-reference-for="Sample.Screens::Start"]');
                    if(!layer||getComputedStyle(panel).overflow!=='hidden')return '';
                    return ['[data-anchor-part=point]','[data-layout-pivot]'].map(key=>
                      Math.round(layer.querySelector(key).getScreenCTM().f-panel.getBoundingClientRect().top)).join(',');
                  })()
                  """);
                await page.Wait(markers+"==='95,95'");
                await page.Eval(left+".dispatchEvent(new WheelEvent('wheel',{bubbles:true,cancelable:true,deltaY:60}))");
                await page.Wait(left+".dataset.scrollOffset==='0,60'&&"+top+"===10");
                await page.Wait(markers+"==='35,35'");
                await page.Wait(Inside("layoutPreviews.main.scale===1"));
                var (wx,wy)=await Point(page,C("#layout-canvas"),60,75);
                await page.WheelAt(wx,wy,100);
                await page.Wait(left+".dataset.scrollOffset==='0,140'&&"+Inside("layoutPreviews.main.scale===1"));
                await page.Eval(left+".dispatchEvent(new WheelEvent('wheel',{bubbles:true,cancelable:true,deltaY:-100,ctrlKey:true}))");
                await page.Wait(left+".dataset.scrollOffset==='0,140'&&"+Inside("layoutPreviews.main.scale===1.25"));
                await page.Click(C("#layout-scroll .layout-fit"));
                await page.Click(C("[data-widget-move='Sample.Screens::Start']"));
                await page.Wait(left+".dataset.scrollOffset==='0,70'&&"+top+"===0");
                Console.WriteLine("I02 clipped column scroll, anchor and pivot y 95 → 35");
                foreach(var (name,expected) in new[]{("Right","140,0"),("Header","16,0")}){
                    string node=C("[data-layout-id='"+ns+name+"']");
                    await page.Eval(node+".dispatchEvent(new WheelEvent('wheel',{bubbles:true,cancelable:true,deltaX:300}))");
                    await page.Wait(node+".dataset.scrollOffset==="+J(expected));
                }
                await page.Click(C("[data-widget-move='Sample.Screens::Tile']"));
                await page.Wait(Inside("['Header','Right'].every(k=>layoutPreviews.main.references.get('Sample.Screens::'+k).node.dataset.scrollOffset==='0,0')"));
                Console.WriteLine("I02 wheel content 60→140, Ctrl wheel 100→125%, reveal Start 70 and Tile through two scroll ancestors");
                return;
            }
            foreach(int w in new[]{320,480}){
                await page.Fill(C("#layout-screen"),ns+(w==320?"Compact":"Wide"));
                // A 480px screen may fit at less than 100% in a narrow editor.
                // Prove the transformed hit rectangle, then repeat the original 1:1 check.
                await page.Wait(C("#layout-canvas")+".dataset.viewport.startsWith('"+w+"x')");
                string scale=Inside("layoutPreviews.main.scale");
                var scaled=await page.Eval(Inside("""
                  (()=>{const c=$('layout-canvas'),r=c.getBoundingClientRect(),b=c.querySelector('[data-layout-id="Sample.Screens::Start"]').getBoundingClientRect();
                    return {scale:r.width/c.offsetWidth,x:(b.left+b.width/2-r.left)*c.offsetWidth/r.width,y:(b.top+b.height/2-r.top)*c.offsetHeight/r.height}})()
                  """));
                That(Math.Abs(scaled!["x"].D()-(w==320?112:152))<.01&&Math.Abs(scaled["y"].D()-(w==320?141:209))<.01,"Scaled grid mismatch "+scaled);
                Console.WriteLine($"I02 order width={w} fitted={scaled}");
                await page.Click(C("#layout-scroll .layout-fit"));
                for(int n=0;n<20&&(await page.Eval(scale)).D()<1;n++)await page.KeyPress("=","Equal",187);
                await page.Wait(scale+"===1");
                string expected=J(w==320?new[]{48,8,264,164,48,40,264,132,112,141,248,71}:new[]{48,8,424,254,48,40,424,222,152,209,368,94});
                await page.Wait(Inside("(()=>{const r=name=>document.querySelector('[data-layout-id=\"Sample.Screens::'+name+'\"]').getBoundingClientRect(),c=$('layout-canvas'),base=c.getBoundingClientRect(),pos=(name,center=false)=>{const b=r(name),x=b.left-base.left-c.clientLeft,y=b.top-base.top-c.clientTop;return center?[x+b.width/2,y+b.height/2]:[x,y,b.width,b.height]};return JSON.stringify([...pos('Right'),...pos('Inset'),...pos('Start',true),...pos('Back',true)])==='"+expected+"'})()"));
            }
        }
        if(presets){
            const string main="#layout-canvas",other=".layout-comparison-canvas";
            string Menu(string k)=>C("#layout-"+k+"-menu");
            string Toggle(string k)=>C("[data-layout-preset="+k+"]");
            string Choice(string k,int i)=>C("#layout-"+k+"-menu [data-reference-option='"+i+"']");
            string Read(string id,params string[] keys)=>Inside(J(keys)+".map(k=>layoutValue("+J(ns+id)+",k)).join(',')");
            string Rect(string view,string id)=>"(n=>[n.offsetLeft,n.offsetTop,n.offsetWidth,n.offsetHeight].join(','))("+C(view+" [data-layout-id='"+ns+id+"']")+")";
            string State()=>Read("Start","Id","AnchorX","AnchorMaxX","AnchorY","AnchorMaxY","PivotX","PivotY","X","Y","Width","Height","MarginLeft","MarginRight","MarginTop","MarginBottom");
            string initial="1,50,-1,50,-1,50,50,0,0,50,50,0,0,0,0",saved="";
            async Task Focus(Page page,string id){
                await page.Eval(Field(id,"AnchorX")+".focus({preventScroll:true})");
                await page.Wait(C(main+" [data-reference-for='"+ns+id+"']")+"!=null");
            }
            await using(var host=await StartHome(config))
            await using(var page=await Owner(host)){
                async Task Set(string id,string key,int val){
                    await page.Fill(Field(id,key),val.ToString());
                    await page.Wait(Inside("!layoutState.scheduled"));
                }
                async Task Press(string target,bool scrollTo=false){
                    var point=await page.Eval("(e=>{"+(scrollTo?"e.scrollIntoView({block:'center',inline:'nearest'});":"")+
                       "const f=e.ownerDocument.defaultView.frameElement,o=f.getBoundingClientRect(),r=e.getBoundingClientRect(),x=r.x+r.width/2,y=r.y+r.height/2;"+
                       "return {x:o.left+f.clientLeft+x,y:o.top+f.clientTop+y,hit:e.contains(e.ownerDocument.elementFromPoint(x,y))}})("+target+")");
                    That(point!["hit"]!.GetValue<bool>(),"Preset obscured: "+target);
                    await page.PointerClickAt(point["x"].D(),point["y"].D());
                }
                async Task Open(string kind){
                    await Press(Toggle(kind),true);
                    await page.Wait(Menu(kind)+".matches(':popover-open')&&"+Menu(kind)+".style.top!==''");
                }
                async Task Pick(string kind,int i){
                    if((await page.Eval(Choice(kind,i)+".hidden"))!.GetValue<bool>())await Press(Menu(kind)+".querySelector('[data-reference-manual]')");
                    await Press(Choice(kind,i));
                    await page.Wait(Menu(kind)+".matches(':popover-open')&&"+Choice(kind,i)+".getAttribute('aria-pressed')==='true'");
                }
                async Task Close(string kind){
                    await page.Escape();await page.Wait("!"+Menu(kind)+".matches(':popover-open')");
                }
                string Handle(string k,string part)=>Menu(k)+".querySelector('[data-reference-handle="+part+"]')";
                async Task Manual(string k){
                    await Open(k);
                    var toggle=Menu(k)+".querySelector('[data-reference-manual]')";
                    if(!(await page.Eval(toggle+".checked"))!.GetValue<bool>())await Press(toggle);
                    await page.Wait(Handle(k,"move")+".offsetWidth>0");
                }
                async Task Drag(string k,string part,int x,int y,string expected,bool cancel=false,bool capture=false,bool lose=false){
                    var before=(await page.Eval(State())).S();
                    var plot=Menu(k)+".querySelector('[data-reference-plot]')";
                    if(lose)await page.Eval(plot+".addEventListener('gotpointercapture',e=>e.target.dataset.activeId=e.pointerId,{once:true})");
                    int dx=(int)Math.Round((await page.Eval(plot+".offsetWidth")).D()*x/100);
                    int dy=(int)Math.Round((await page.Eval(plot+".offsetHeight")).D()*y/100);
                    await page.ProjectDragOffset(Handle(k,part),dx,dy,cancel,false,async ()=>{
                        That((await page.Eval(Inside("!!layoutState.gesture")+"&&"+State()+"==="+J(before)+"&&("+expected+")"))!.GetValue<bool>(),
                             "Incorrect live projection "+part+" "+(await page.Eval(Menu(k)+".querySelector('output').textContent+' '+ "+Rect(main,"Start")+"+' '+ "+State())).S());
                        if(capture){
                            That((await page.Eval(Handle(k,part)+".offsetHeight===18&&"+Handle(k,"move")+".offsetHeight===14"))!.GetValue<bool>(),"Diagram handle height");
                            await page.Capture(Path.Combine(tools.Evidence,"diagram.png"));
                        }
                        if(lose)await page.Eval("(p=>p.releasePointerCapture(Number(p.dataset.activeId)))("+plot+")");
                    });
                    await page.Wait(Inside("!layoutState.gesture&&!layoutState.scheduled")+"&&"+Menu(k)+".matches(':popover-open')");
                    if(cancel||lose)That((await page.Eval(State())).S()==before,"Cancellation changed draft "+part);
                }
                That((await page.Eval(Inside("fractionalReference('"+ns+"Start')")))!.GetValue<bool>()==!legacy,"Wrong numeric layout profile");
                if(fractions){
                    async Task Author(){
                        await page.Fill(C("#layout-screen"),ns+"Compact");
                        await page.Fill(C("#layout-resolution"),"");
                        await Set("Left","AnchorMaxX",100);
                        await Set("Right","X",1000);
                        await Focus(page,"Start");
                        await Manual("anchor");
                        string Guide(string fraction,string field,string n)=>Menu("anchor")+".querySelector('[data-reference-fractions]').textContent==='X "+fraction+"'&&Number("+Field("Start",field)+".value)==="+n;
                        await Drag("anchor","min",-17,0,Guide("1/3","AnchorX","100/3"),true);
                        await page.Wait(Field("Start","AnchorX")+".value==='50'&&"+State()+"==="+J(initial));
                        await Close("anchor");await Manual("pivot");
                        await Drag("pivot","move",12,17,Menu("pivot")+".querySelector('[data-reference-fractions]').textContent==='Y 2/3'&&"+
                            Rect(main,"Start")+"==='125,25,50,50'&&Number("+Field("Start","PivotY")+".value)===200/3");
                        await page.Wait(Read("Start","PivotX","PivotY")+"===[62.2,200/3].join(',')&&"+Rect(main,"Start")+"==='125,25,50,50'");
                        if(offsetTest)await page.Wait(Read("Start","X","Y")+"==='6.1,8.33'");
                        await Close("pivot");await Manual("anchor");
                        await Drag("anchor","min",-17,0,Guide("1/3","AnchorX","100/3"));
                        await Drag("anchor","max",17,0,Guide("2/3","AnchorMaxX","200/3"),capture:true);
                        string thirds=Read("Start","AnchorX","AnchorMaxX")+"===[100/3,200/3].join(',')";
                        await page.Wait(thirds);
                        await Press(Handle("anchor","move"));
                        for(int i=0;i<5;i++){
                            await page.KeyPress("ArrowRight","ArrowRight",39,0);
                            await page.Wait(Rect(main,"Start")+"==='103,25,100,50'");
                            await page.KeyPress("ArrowLeft","ArrowLeft",37,0);
                            await page.Wait(thirds+"&&"+Rect(main,"Start")+"==='100,25,100,50'");
                        }
                        await Close("anchor");
                        await page.Fill(Field("Start","AnchorY"),"10.5");
                        await page.Wait(Inside("!layoutState.scheduled"));
                        await page.Fill(Field("Start","AnchorMaxY"),"87.5");
                        await page.Wait(Rect(main,"Start")+"==='100,11,100,77'");
                        await page.Fill(C("#layout-screen"),ns+"Wide");
                        await page.Wait(Rect(main,"Start")+"==='160,11,160,77'&&"+thirds);
                        await page.Fill(C("#layout-resolution"),"1920x1080");
                        await page.Wait(Rect(main,"Start")+"==='640,11,640,77'&&"+thirds);
                        await page.Fill(C("#layout-resolution"),"");await page.Fill(C("#layout-screen"),ns+"Compact");
                        await page.Wait(Rect(main,"Start")+"==='100,11,100,77'");
                        Console.WriteLine("I02 5 round trips, local X/W at 300:100/100 480:160/160 1920:640/640, Y/H=11/77 "+(await page.Eval(State())).S());
                        if(!offsetTest)return;
                        async Task WriteField(string id,string key,string value){
                            await page.Fill(Field(id,key),value);
                            await page.Wait(Inside("!layoutState.scheduled")+"&&"+Field(id,key)+".value==="+J(value));
                        }
                        string Mode(string key)=>C("[data-layout-properties='"+ns+"Left'] [data-padding-mode='"+key+"']");
                        await Focus(page,"Left");
                        await WriteField("Left","Layout","grid");
                        await WriteField("Left","Y","0.65");
                        await page.Click(Mode("outer"));
                        await WriteField("Left","MarginLeft","0.51");
                        await WriteField("Left","MarginRight","-0.76");
                        string margin=Field("Left","MarginLeft");
                        await page.Fill(margin,"0.515");
                        await page.Wait(margin+".value==='0.51'");
                        await page.Eval("(el=>{el.focus();el.value='30.25'} )("+margin+")");
                        await page.Escape();
                        await page.Wait(margin+".value==='0.51'&&"+Read("Left","MarginLeft")+"==='0.51'");
                        await page.Wait(Field("Left","MarginTop")+".offsetParent===null");
                        await page.Click(Mode("inner"));
                        await page.Wait(Field("Left","MarginLeft")+".offsetParent===null&&"+Field("Left","PaddingTop")+".offsetParent!==null");
                        await WriteField("Left","PaddingLeft","5");
                        await WriteField("Left","PaddingRight","7");
                        for(int i=0;i<5;i++){
                            await page.Click(Mode("outer"));
                            await page.Wait(Field("Left","MarginLeft")+".value==='0.51'&&"+Field("Left","MarginRight")+".value==='-0.76'");
                            await page.Click(Mode("inner"));
                            await page.Wait(Field("Left","PaddingLeft")+".value==='5'&&"+Field("Left","PaddingRight")+".value==='7'");
                        }
                        await WriteField("Inset","X","-9.34");
                        await Focus(page,"Start");
                        await WriteField("Start","MarginLeft","1.25");
                        await WriteField("Start","MarginRight","0.6");
                        await WriteField("Start","MarginTop","0.51");
                        await WriteField("Start","MarginBottom","0.6");
                        await page.Wait(Rect(main,"Left")+"==='1,41,300,100'&&"+Rect(main,"Start")+"==='198,11,46,76'");
                        await page.Click(C("#layout-compare"));
                        await page.Fill(C(".layout-comparison select"),"1920x1080");
                        await page.Fill(C("#layout-screen"),ns+"Wide");
                        await page.Wait(Rect(main,"Left")+"==='1,86,480,100'&&"+Rect(main,"Start")+"==='318,11,76,76'&&"+Rect(other,"Start")+"==='1278,11,316,76'");
                        await page.Fill(C("#layout-screen"),ns+"Compact");
                        await page.Click(C(".layout-comparison button"));
                        await page.Wait(Rect(main,"Start")+"==='198,11,46,76'");
                        Console.WriteLine("I02 hundredths grid compact and wide, 5 inner/outer switches, "+(await page.Eval(State())).S());
                    }
                    await Author();saved=(await page.Eval(State())).S();
                    await page.Click(C("#layout-close"));await Preview(page);await Focus(page,"Start");
                    await page.Wait(State()+"==="+J(saved));
                    That(Frames(store).Count==0,"Fraction gesture committed");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===2&&"+State()+"==="+J(initial));
                    await Author();
                    That((await page.Eval(State())).S()==saved,"Drift after Undo");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===3&&!"+C("#layout-undo")+".disabled");
                }else{
                    await page.Fill(C("#layout-screen"),ns+"Compact");await page.Click(C("#layout-compare"));
                    await page.Fill(C(".layout-comparison select"),"");await page.Fill(C("#layout-resolution"),"1920x1080");
                    await page.Wait(C(main)+".dataset.viewport==='1920x1080'&&"+C(other)+".dataset.viewport==='300x180'");
                    await Focus(page,"Left");await Open("anchor");await Pick("anchor",6);
                    await page.Wait(Rect(main,"Left")+"==='0,490,120,100'&&"+Rect(other,"Left")+"==='-1620,40,120,100'");
                    await Pick("anchor",4);await Close("anchor");
                    await page.Wait(Inside("!layoutDirty().length"));
                    await Set("Left","X",-1040384);await Open("anchor");await Press(Choice("anchor",6));
                    await page.Wait(Menu("anchor")+".querySelector('[role=status]').textContent.includes('유지')");
                    That((await page.Eval(Read("Left","X","AnchorX"))).S()=="-1040384,0","Offset overflow partially applied");
                    await Close("anchor");await Set("Left","X",0);
                    Console.WriteLine("I02 main 1920x1080 preserved, comparison 300x180 derived independently, rejected offset overflow intact");
                    foreach(var (side,n) in new[]{("Left",10),("Right",10),("Top",5),("Bottom",15)})
                        await Set("Left","Padding"+side,n);
                    await Set("Start","AnchorX",25);await Set("Start","PivotX",20);await Set("Start","PivotY",80);
                    await Set("Start","X",3);await Set("Start","Y",-5);
                    await Focus(page,"Start");
                    string manual=(await page.Eval(State())).S();
                    string originalRect=Rect(main,"Start")+"==='28,0,50,50'&&"+Rect(other,"Start")+"==='28,0,50,50'";
                    await page.Wait(originalRect);
                    foreach(var kind in new[]{"anchor","pivot"}){
                        await Open(kind);
                        That((await page.Eval(Toggle(kind)+".title.includes('직접 입력')&&!"+Menu(kind)+".querySelector('[aria-pressed=true]')"))!.GetValue<bool>(),"Manual coordinates lost");
                        await Close(kind);
                        That((await page.Eval(State())).S()==manual,"Opening or dismissal overwrote custom coordinates");
                    }
                    await Manual("anchor");
                    await Drag("anchor","max",48,26,Rect(main,"Start")+"==='35,45,50,20'&&"+Rect(other,"Start")+"==='35,45,50,20'&&"+
                        Menu("anchor")+".querySelectorAll('[data-reference-guide]:not([hidden])').length===2",true,true);
                    await page.Wait(originalRect);
                    That((await page.Eval(State())).S()==manual,"Esc lost the custom offsets");
                    await Close("anchor");await Manual("pivot");
                    await Drag("pivot","move",30,-30,originalRect+"&&"+Menu("pivot")+".querySelector('output').textContent.includes('50%, 50%')",true);
                    await Drag("pivot","move",30,-30,originalRect);
                    await page.Wait(Read("Start","PivotX","PivotY")+"==='50,50'&&"+originalRect);
                    Console.WriteLine("I02 manual max snap projected 35,45,50,20 on both previews, Esc restored dirty 28,0,50,50. Pivot drag retained position.");
                    for(int i=0;i<9;i++){
                        await Pick("pivot",i);
                        That((await page.Eval(Read("Start","PivotX","PivotY"))).S()==$"{i%3*50},{i/3*50}","Wrong pivot "+i);
                        That((await page.Eval(originalRect))!.GetValue<bool>(),"Pivot displaced button "+i);
                    }
                    await Pick("pivot",4);await Close("pivot");await Open("anchor");
                    foreach(int i in new[]{0,1,2,4,5,6,8,9,10,3,7,11,12,13,14,15}){
                        await Pick("anchor",i);
                        string Range(int n)=>n==3?"0,100":$"{n*50},-1";
                        That((await page.Eval(Read("Start","AnchorX","AnchorMaxX","AnchorY","AnchorMaxY"))).S()==Range(i%4)+","+Range(i/4),"Wrong anchor "+i);
                        if(i%4<3&&i<12)That((await page.Eval(originalRect))!.GetValue<bool>(),"Fixed preset displaced button "+i);
                    }
                    await page.Wait(Rect(main,"Start")+"==='10,5,100,80'&&"+C(main+" [data-anchor-region=both]")+"!=null");
                    await page.Capture(Path.Combine(tools.Evidence,"presets.png"));
                    await Pick("anchor",5);
                    That((await page.Eval(originalRect))!.GetValue<bool>(),"Intermediate stretches accumulated fixed offset drift");
                    await Pick("anchor",15);
                    await Close("anchor");
                    foreach(var (side,n) in new[]{("Left",7),("Right",13),("Top",3),("Bottom",9)})
                        await Set("Start","Margin"+side,n);
                    await page.Wait(Rect(main,"Start")+"==='17,8,80,68'");
                    await Open("anchor");await Pick("anchor",5);await Pick("anchor",15);await Close("anchor");
                    saved=(await page.Eval(State())).S();
                    That(saved.StartsWith("1,0,100,0,100,50,50,")&&saved.EndsWith(",50,50,7,13,3,9"),"Stretch metadata changed "+saved);
                    That((await page.Eval(Rect(main,"Start"))).S()=="17,8,80,68","Margins lost");
                    Console.WriteLine("I02 all 16 anchors and 9 pivots via pointer, manual "+manual+" → "+saved);
                    await page.Click(C("#layout-close"));await Preview(page);await Focus(page,"Start");
                    await page.Wait(State()+"==="+J(saved)+"&&"+Rect(main,"Start")+"==='17,8,80,68'");
                    That(Frames(store).Count==0,"Preset or dismissal committed");
                    var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
                    await using(var reader=await browser.NewPage(host.Url+"project/screens/")){
                        await reader.Fill(Q("#token"),ticket["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected&&!canWrite");
                        if((await reader.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await reader.Click(Q("#finder-toggle"));
                        foreach(var n in new[]{"Compact","Left","Start"}){
                            await reader.Fill(Q("#catalog-search"),ns+n);
                            await reader.Click(Q("[data-select-id='"+ns+n+"']"));
                        }
                        await reader.Click(Q("#layout-open"));
                        string start=Q("[data-layout-select='"+ns+"Start']");
                        await reader.Wait("!layoutState.loading&&layoutState.open&&"+start+"?.checked");
                        await reader.Click(start);await reader.Click(start);
                        await reader.Wait(Q("#layout-canvas [data-reference-for='"+ns+"Start']")+"!=null");
                        await reader.Wait("document.querySelectorAll('#layout-presets [data-reference-option]:disabled').length===25");
                        That((await reader.Eval("layoutValue('"+ns+"Start','AnchorMaxX')===-1&&!layoutDirty().length"))!.GetValue<bool>(),"Shared draft leak");
                        await reader.Wait("document.querySelectorAll('#layout-presets [data-reference-handle]:disabled').length===4");
                        Console.WriteLine("I02 viewer sees confirmed anchor, 25 disabled choices and 4 disabled handles");
                    }
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===2&&"+State()+"==="+J(initial));
                    await Focus(page,"Start");await Manual("anchor");
                    string ranges=Read("Start","AnchorX","AnchorMaxX","AnchorY","AnchorMaxY");
                    await Drag("anchor","min",-24,-27,Rect(main,"Start")+"==='30,25,30,25'");
                    await page.Wait(ranges+"==='25,50,25,50'");
                    await Drag("anchor","max",24,26,Rect(main,"Start")+"==='30,25,60,50'");
                    await page.Wait(ranges+"==='25,75,25,75'");
                    await Drag("anchor","move",80,-80,Rect(main,"Start")+"==='60,0,60,50'");
                    await page.Wait(ranges+"==='50,100,0,50'");
                    await Drag("anchor","min",80,80,Menu("anchor")+".querySelector('output').textContent.includes('100, 50')",true);
                    await Drag("anchor","max",-90,-90,Menu("anchor")+".querySelector('output').textContent.includes('50, 0')",true);
                    await Drag("anchor","move",-25,25,Rect(main,"Start")+"==='30,25,60,50'",lose:true);
                    await page.Wait(ranges+"==='50,100,0,50'&&"+Rect(main,"Start")+"==='60,0,60,50'");
                    await Press(Handle("anchor","move"));
                    await page.KeyPress("ArrowLeft","ArrowLeft",37,0);
                    await page.KeyPress("ArrowDown","ArrowDown",40,8);
                    await page.Wait(ranges+"==='49,99,10,60'");
                    await Close("anchor");
                    await page.Click(C("#layout-close"));await Preview(page);await Focus(page,"Start");
                    await page.Wait(ranges+"==='49,99,10,60'&&"+Rect(main,"Start")+"==='59,10,60,50'");
                    That(Frames(store).Count==2,"Manual gesture committed implicitly");
                    Console.WriteLine("I02 min/max 25..75, translate clamped X 50..100 Y 0..50, crossed bounds Esc, capture loss restored, arrows 1/10, reopened draft 49..99 10..60, r2");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===3&&!"+C("#layout-undo")+".disabled");
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===4&&"+State()+"==="+J(initial));
                    await Focus(page,"Start");await Manual("anchor");
                    await Drag("anchor","min",-70,-70,Rect(main,"Start")+"==='0,0,60,50'");
                    await Drag("anchor","max",70,70,Rect(main,"Start")+"==='0,0,120,100'");
                    await Close("anchor");
                    saved=(await page.Eval(State())).S();
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===5&&!"+C("#layout-undo")+".disabled");
                }
            }
            await using(var host=await StartHome(config,traceLinux:false))
            await using(var page=await Owner(host)){
                await Focus(page,"Start");
                if(fractions){
                    await page.Fill(C("#layout-screen"),ns+"Compact");
                    await page.Wait(State()+"==="+J(saved)+"&&"+Rect(main,"Start")+"==="+J(offsetTest?"198,11,46,76":"100,11,100,77"));
                    if(offsetTest)await page.Wait(Read("Left","Y","MarginLeft","MarginRight","PaddingLeft","PaddingRight")+"==='0.65,0.51,-0.76,5,7'&&"+Read("Inset","X")+"==='-9.34'");
                    await page.Fill(Field("Start","AnchorX"),"25.125");
                    await page.Wait(Rect(main,"Start")+"==="+J(offsetTest?"186,11,58,76":"75,11,125,77"));
                    await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
                    await CheckTextPlay(page,host,3,ns+"Start",entry=>{
                        double N(string name)=>entry["typedData"]![name]!["scalar"].D();
                        double[] coordinates=[N("AnchorX"),N("AnchorMaxX"),N("AnchorY"),N("AnchorMaxY"),N("PivotX"),N("PivotY")];
                        Console.WriteLine("I02 confirmed linkage "+J(coordinates));
                        if(offsetTest)That(N("MarginLeft")==1.25&&N("MarginRight")==.6&&N("MarginTop")==.51&&N("MarginBottom")==.6,"Fractional edges in Build");
                        That(coordinates.SequenceEqual(new[]{100d/3,200d/3,10.5,87.5,62.2,200d/3}),"Rounded or unconfirmed coordinates in Build");
                    },async game=>{
                        await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+"&&runOutput?.surfaceCursor&&video?.readyState===1&&canvas.width===300&&job.frame.inputEnabled",45);
                        async Task Pixels(int w,int h,int left,int right,int top){
                            await game.Wait($"canvas.width==={w}&&canvas.height==={h}&&runOutput?.surfaceCursor",30);
                            const string scan="(()=>{const {width:w,height:h}=canvas,buf=canvas.getContext('2d').getImageData(0,0,w,h).data;let xs=[],ys=[];"+
                                "for(let i=0;i<buf.length;i+=4)if(buf[i]===80&&buf[i+1]===120&&buf[i+2]===154){xs.push((i/4)%w);ys.push(Math.floor(i/4/w))}"+
                                "return [Math.min(...xs),Math.max(...xs)+1,Math.min(...ys),Math.max(...ys)+1,xs.length]})()";
                            var box=await game.Eval(scan);Console.WriteLine($"I02 actual Play r3 {w}x{h} exclusive edges and painted area "+box!.ToJsonString());
                            That(box.ToJsonString()==J(new[]{left,right,top,top+(offsetTest?76:77),(right-left)*(offsetTest?76:77)}),"Independent pixel mismatch");
                        }
                        if(offsetTest)await Pixels(300,180,199,245,52);else await Pixels(300,180,100,200,51);
                        await game.Click(Q("[data-run-developer]"));await game.Wait("!"+Q("#run-size-controls")+".hidden");
                        await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");await game.Click(Q("#run-resize"));
                        if(!offsetTest)await Pixels(480,270,160,320,96);
                        else{
                            await Pixels(480,270,319,395,97);
                            var point=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/480,r.height/270);return [r.left+r.width/2-240*s,r.top+r.height/2,s]})()");
                            async Task Click(double x,int ack,int green){
                                await game.PointerClickAt(point![0].D()+x*point[2].D(),point[1].D());
                                await game.Wait($"job.frame.inputAck==={ack}&&canvas.getContext('2d').getImageData(320,135,1,1).data[1]==={green}");
                            }
                            await Click(395.5,1,120);
                            await Click(394.5,2,208);
                            Console.WriteLine("Wide exclusive right edge 395 miss, last pixel 394 hit");
                        }
                    });
                    That(Frames(store).Count==3&&(await page.Eval(Read("Start","AnchorX"))).S()=="25.125","Play touched draft");
                }else{
                    await page.Wait(State()+"==="+J(saved)+"&&"+Rect(main,"Start")+"==='0,0,120,100'");
                    await page.Wait(Toggle("anchor")+".title.includes('전체 늘리기')");
                    That(Frames(store).Count==5,"Unexpected preset commits");
                    Console.WriteLine("I02 restarted same Start ID, r5 "+saved);
                }
            }
            Same(source,original);
            pass(offsetTest?"Home grid decimal offsets, inner/outer padding, fractions, draft, Undo, restart and Play edges":fractions?"Home Finder fractional anchors and decimal edges, cancellation, Undo, restart, confirmed independent Play at two sizes":(legacy?"Legacy int ":"")+"Home Finder 16 anchor and 9 pivot presets, reference diagram drag, clamp, keyboard, offset rebase, cancel, stretch, viewer, grouped Save/Undo and restart");return;
        }
        if(references){
            await using var host=await StartHome(config);
            await using var page=await Owner(host);
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Click(C("#layout-compare"));
            await page.Fill(C(".layout-comparison select"),"");
            await page.Fill(C("#layout-resolution"),"1920x1080");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='1920x1080'&&"+C(".layout-comparison-canvas")+".dataset.viewport==='300x180'");
            string select=C("[data-layout-select='"+ns+"Start']");
            async Task Change(string id,string key,string value){
                await page.Fill(Field(id,key),value);
                await page.Wait(Inside("!layoutState.scheduled"));
            }
            Task Set(string k,int v)=>Change("Start",k,v.ToString());
            async Task FocusStart(){
                await page.Eval(Field("Start","AnchorX")+".focus()");
                await page.Wait(C("#layout-canvas .layout-references")+".dataset.referenceFor==="+J(ns+"Start"));
            }
            async Task Marks(string region,double x,double y,double right,double bottom,double px,double py){
                // Measure browser-transformed glyph origins, including scroll, zoom and parent offsets.
                var actual=await page.Eval(Inside("""
                [$('layout-canvas'),document.querySelector('.layout-comparison-canvas')].map(c=>{
                  const r=c.getBoundingClientRect(),s=r.width/c.offsetWidth,layer=c.querySelector('.layout-references');
                  const at=el=>{const m=el.getScreenCTM();return [(m.e-r.left)/s,(m.f-r.top)/s].map(v=>Math.round(v*100)/100)};
                  const parts=[...layer.querySelectorAll('[data-anchor-part]')],pivot=layer.querySelector('[data-layout-pivot]');
                  const band=layer.querySelector('[data-anchor-region]');
                  return [layer.dataset.referenceFor,band?.dataset.anchorRegion||'point',
                    parts.map(a=>a.dataset.anchorPart).join(','),...at(parts[0]),...at(parts.at(-1)),...at(pivot),
                    Math.round(pivot.getBoundingClientRect().width),[layer,...layer.querySelectorAll('*')].every(el=>getComputedStyle(el).pointerEvents==='none'),
                    c.querySelectorAll('.layout-references').length,getComputedStyle(layer).overflow,
                    band?Math.round(band.getBoundingClientRect().width/s*100)/100:0,
                    band?Math.round(band.getBoundingClientRect().height/s*100)/100:0];
                })
                """));
                Console.WriteLine("I02 markers "+actual!.ToJsonString());
                object[] Expected(int dy)=>[ns+"Start",region,region=="point"?"point":"nw,ne,sw,se",x,y+dy,right,bottom+dy,px,py+dy,6,true,1,"hidden",right-x,bottom-y];
                That(actual.ToJsonString()==J(new[]{Expected(450),Expected(0)}),"Marker geometry differs "+J(new[]{Expected(450),Expected(0)}));
            }
            await FocusStart();await Marks("point",60,90,60,90,60,90);
            await page.Click(select);
            await page.Wait("!"+C(".layout-references[data-reference-for='"+ns+"Start']"));
            await page.Click(select);await Marks("point",60,90,60,90,60,90);
            That(Frames(store).Count==0&&(await page.Eval(C("#layout-save")+".disabled"))!.GetValue<bool>(),"Selection changed layout");
            foreach(var (key,n) in new[]{("Left",10),("Right",10),("Top",5),("Bottom",15)})
                await Change("Left","Padding"+key,n.ToString());
            await Set("AnchorX",25);await Set("PivotX",20);await Set("PivotY",80);await Set("X",3);await Set("Y",-5);
            await Marks("point",35,85,35,85,38,80);
            await Set("AnchorMaxX",85);await Set("MarginLeft",5);await Set("MarginRight",5);
            await Marks("x",35,85,95,85,50,80);
            await Set("AnchorMaxY",100);await Set("MarginTop",3);await Set("MarginBottom",7);
            await Marks("both",35,85,95,125,50,112);
            await page.Eval(C(".layout-comparison-canvas")+".scrollIntoView({block:'center',inline:'nearest'})");
            await page.Capture(Path.Combine(tools.Evidence,"reference-panes.png"));
            await Change("Left","Layout","grid");await FocusStart();
            await Marks("both",72.5,85,102.5,125,82,112);
            await Change("Left","Layout","canvas");await Set("AnchorMaxX",-1);
            await Marks("y",35,85,35,125,38,112);
            That(Frames(store).Count==0,"Reference preview saved a draft");
            await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
            await FocusStart();await Marks("y",35,85,35,125,38,112);
            await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===2&&"+Field("Start","AnchorX")+".value==='50'");
            await FocusStart();await Marks("point",60,90,60,90,60,90);
            That(Frames(store).Count==2,"Markers produced unexpected revisions");
            Same(source,original);
            pass("Home Finder anchor point, single/both-axis spans, pivot, padded grid, zoomed and comparison panes, pointer transparency, Save and group Undo");
            return;
        }
        if(handles){
            await using var host=await StartHome(config);
            await using var page=await Owner(host);
            const string left="Sample.Screens::Left";
            const string node="[data-layout-id='"+left+"']";
            string panel=C("#layout-canvas "+node),compare=C(".layout-comparison-canvas "+node);
            string Rect(string element)=>"(n=>n&&[n.offsetLeft,n.offsetTop,n.offsetWidth,n.offsetHeight].join(','))("+element+")";
            string Values(params string[] keys)=>Inside(J(keys)+".map(k=>layoutValue('"+left+"',k)).join(',')");
            string grip="[data-layout-resize='"+left+"']";
            string State()=>Values("X","Y","Width","Height","AnchorX","AnchorY","PivotX","PivotY");
            async Task Set(string field,int value)=>await page.Fill(Field("Left",field),value.ToString());
            async Task Drag(string edge,int dx,int dy,string live,string? restore=null,string? guide=null){
                string handle=C("#layout-canvas "+grip+"[data-layout-edge='"+edge+"']");
                string before=(await page.Eval(State())).S();
                int zoom=(await page.Eval(Inside("layoutPreviews.main.scale"))).D()==2?2:1;
                await page.ProjectDragOffset(handle,dx*zoom,dy*zoom,restore!=null,guide==null,async()=>{
                    var shown=(await page.Eval(Rect(panel))).S();
                    That(shown==live,"Live "+edge+" "+shown+" expected "+live);
                    string aligned="""
                        (()=>{const c=$('layout-canvas'),n=c.querySelector('[data-layout-id="Sample.Screens::Left"]'),
                          pivot=c.querySelector('[data-reference-for="Sample.Screens::Left"] [data-layout-pivot]'),
                          r=n.getBoundingClientRect(),p=pivot?.getBoundingClientRect();
                          return !!p&&Math.abs(p.x+p.width/2-r.x-r.width*Number(document.querySelector('[data-layout-properties="Sample.Screens::Left"] [data-layout-field=PivotX]').value)/100)<.05&&
                            Math.abs(p.y+p.height/2-r.y-r.height*Number(document.querySelector('[data-layout-properties="Sample.Screens::Left"] [data-layout-field=PivotY]').value)/100)<.05})()
                        """;
                    That((await page.Eval(Inside(aligned)))!.GetValue<bool>(),"Pivot lost during "+edge);
                    var guides=(await page.Eval(Inside("[...$('layout-canvas').querySelectorAll('[data-layout-guide][data-snapped]:not([hidden])')].map(g=>g.dataset.layoutGuide+':'+g.dataset.snapped).join(',')"))).S();
                    var active=string.Join(",",new[]{"x","y"}.Where(axis=>edge.IndexOfAny((axis=="x"?"ew":"ns").ToCharArray())>=0)
                        .Select(axis=>axis+":"+(guide==null?"false":"true")));
                    That(guides==active,"Wrong guide axes "+guides+" expected "+active);
                    if(guide!=null)That((await page.Eval(C("[data-layout-guide=x]")+".style.left")).S()==guide,"Leading edge guide");
                    That((await page.Eval(State())).S()==before,"Pointermove wrote a draft");
                });
                await page.Wait("!"+C("[data-layout-guide]")+"&&"+Rect(panel)+"==="+J(restore??live));
                if(restore!=null)That((await page.Eval(State())).S()==before,"Escape lost original draft");
                Console.WriteLine($"I02 edge {edge} zoomFactor={zoom} delta={dx},{dy} live={live} final={restore??live} guide={guide??"Alt"}");
            }
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Click(C("#layout-compare"));
            await page.Wait(Inside("$('layout-canvas').querySelectorAll("+J(grip)+").length===8")+"&&!"+C(".layout-comparison "+grip));
            await page.Fill(C("#layout-resolution"),"1920x1080");
            await Set("X",530);
            await page.Wait(Rect(panel)+"==='530,490,120,100'");
            double scale=(await page.Eval(Inside("layoutPreviews.main.scale"))).D();
            That(scale<1,"Expected zoomed-out editing");
            await page.Wait(Inside("Math.abs(layoutPreviews.main.scale-Math.min(($('layout-canvas').parentElement.clientWidth-24)/1920,356/1080))<1e-7"));
            Console.WriteLine("I02 preview scale "+scale);
            await Drag("w",1-(int)Math.Round(50*scale),7,"480,490,170,100",guide:"480px");
            await page.Wait(compare+".offsetWidth===170");
            await page.Fill(C("#layout-resolution"),"");
            await Set("Width",120);await Set("AnchorX",33);await Set("PivotX",37);await Set("PivotY",63);
            await Set("X",-23);await Set("Y",8);
            await page.Wait(Rect(panel)+"==='32,35,120,100'");
            string camera=Inside("layoutPreviews.main.scale"),canvas=C("#layout-canvas");
            string comparison=compare+".closest('.layout-comparison-canvas').style.transform";
            string other=(await page.Eval(comparison)).S(),untouched=(await page.Eval(State())).S();
            await page.Wait(camera+"===1");
            var (x,y)=await Point(page,canvas,90,85);
            await page.WheelAt(x,y,-400);
            await page.Wait(camera+"===2");
            var (ax,ay)=await Point(page,canvas,180,170);
            That(Math.Abs(x-ax)<=1&&Math.Abs(y-ay)<=1,"Zoom target moved");
            await page.PointerClickAt(x,y);
            await page.Wait(Inside("layoutState.referenceId==='Sample.Screens::Start'"));
            await page.PanAt(x,y,42,18,"right");
            var (bx,by)=await Point(page,canvas,180,170);
            That(Math.Abs(bx-ax-42)<.1&&Math.Abs(by-ay-18)<.1,"Right pan lost");
            await page.PanAt(bx,by,-42,-18,"middle");
            var (cx,cy)=await Point(page,canvas,180,170);
            That(Math.Abs(cx-ax)<.1&&Math.Abs(cy-ay)<.1,"Middle pan lost");
            await page.KeyPress("Home","Home",36);await page.Wait(camera+"===1");
            await page.KeyPress("=","Equal",187);await page.Wait(camera+"===1.25");
            await page.KeyPress("0","Digit0",48);await page.Wait(camera+"===1");
            await page.WheelAt(x,y,-400);await page.Wait(camera+"===2");
            await page.PanAt(x,y,-850,0,"right");
            await page.Wait(Inside("layoutPreviews.main.x < -400"));
            await page.Click(C("[data-widget-move='"+left+"']"));
            await page.Wait(Inside("layoutPreviews.main.x>=-65&&layoutState.referenceId==='Sample.Screens::Left'"));
            await page.Click(C("#layout-scroll .layout-fit"));await page.Wait(camera+"===1");
            await page.WheelAt(x,y,-400);await page.Wait(camera+"===2");
            That((await page.Eval(comparison)).S()==other&&(await page.Eval(State())).S()==untouched&&Frames(store).Count==0,"Navigation mutated sibling pane or draft");
            await page.Capture(Path.Combine(tools.Evidence,"camera-200.png"));
            Console.WriteLine($"I02 camera 100→200% wheel error={Math.Abs(ax-x):F2},{Math.Abs(ay-y):F2} right/middle, Home/= /0, tree reveal; comparison unchanged");
            // Hold the opposite corners in logical pixels, including asymmetric
            // rounding at non-central pivots. Side drags include cross-axis noise.
            await Drag("nw",11,7,"43,42,109,93");
            await Drag("ne",9,-5,"43,37,118,98");
            await Drag("e",-6,9,"43,37,112,98");
            await Drag("se",5,8,"43,37,117,106");
            await Drag("s",14,-9,"43,37,117,97");
            await Drag("sw",-10,7,"33,37,127,104");
            await Drag("w",8,-11,"41,37,119,104");
            await Drag("n",10,-8,"41,29,119,112");
            await Drag("nw",16,13,"57,42,103,99",restore:"41,29,119,112");
            await Drag("nw",132,130,"159,140,1,1",restore:"41,29,119,112");
            await Drag("w",32,0,"75,29,85,112",guide:"75px");
            string draft=(await page.Eval(State())).S();
            That(draft.EndsWith(",85,112,33,50,37,63"),"Anchor or pivot changed "+draft);
            await page.Click(C("#layout-close"));await Preview(page);await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Wait(Rect(panel)+"==='75,29,85,112'&&"+State()+"==="+J(draft));
            await page.Wait(camera+"===2");
            await page.Click(C("#layout-scroll .layout-fit"));await page.Wait(camera+"===1");
            That(Frames(store).Count==0,"Handle gesture or close saved implicitly");
            await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
            await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===2&&"+State()+"==='0,0,120,100,0,50,0,50'");
            await Set("AnchorY",25);await Set("AnchorMaxY",75);await Set("AnchorMaxX",50);
            await Set("MarginLeft",25);await Set("MarginRight",15);await Set("MarginTop",10);await Set("MarginBottom",8);
            await page.Wait(Rect(panel)+"==='25,55,110,72'");
            await Drag("nw",9,-5,"34,50,101,77");
            await Drag("sw",-60,-4,"-15,50,150,73");
            await page.Wait(Values("MarginLeft","MarginTop","MarginRight","MarginBottom","Width","Height")+"==='-15,5,15,12,120,100'");
            That(Frames(store).Count==2,"Stretch changed confirmed data");
            await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===3&&!"+C("#layout-undo")+".disabled");
            await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===4&&"+Rect(panel)+"==='0,40,120,100'");
            That(Frames(store).Count==4,"Unexpected journal size");
            Same(source,original);
            pass("Home Finder eight free layout handles, zoom, fixed opposite edges, pivots, stretched insets, min, guides, Alt/Escape, reopen draft and two grouped Undo");
            return;
        }
        if(snap){
            await using var host=await StartHome(config);
            await using var page=await Owner(host);
            string panel=C("#layout-canvas [data-layout-id='"+ns+"Left']");
            string values=Inside("['X','Y','Width','Height'].map(k=>layoutValue('Sample.Screens::Left',k)).join(',')");
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='300x180'");
            await page.Click(C("#layout-compare"));
            await page.Wait(C(".layout-comparison-canvas [data-layout-id='"+ns+"Left']")+"!=null");
            async Task Drag(bool resize,int x,int y,bool cancel=false,bool alt=false){
                var handle=C("#layout-canvas [data-layout-"+(resize?"resize":"drag")+"='"+ns+"Left']");
                await page.ProjectDragOffset(handle,x,y,cancel,alt,async()=>{
                    var result=await page.Eval(Inside("(()=>{const n=$('layout-canvas').querySelector('[data-layout-id=\"Sample.Screens::Left\"]'),"+
                        "g=$('layout-canvas').querySelector('[data-layout-guide=x]');return [g?.dataset.snapped,n.style.left,n.style.top,n.style.width,n.style.height,g?.style.left]})()"));
                    Console.WriteLine($"I02 resize={resize} cancel={cancel} alt={alt} {result!.ToJsonString()}");
                    That(result[0].S()==(alt?"false":"true"),"Guide missing or snap mode differs");
                    if(cancel)That(result[1].S()=="86px"&&result[5].S()=="206px","Drag did not begin at existing draft");
                    if(resize)That(result[5].S()=="225px","Incorrect three-quarter guide");
                });
                await page.Wait("!"+C("[data-layout-guide]")+"&&"+panel+"!=null");
            }
            await page.Fill(C("#layout-resolution"),"1920x1080");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='1920x1080'");
            double scale=(await page.Eval(Inside("layoutPreviews.main.scale"))).D();
            That(scale<1,"Expected a scaled viewport");
            await Drag(false,(int)Math.Round(360*scale)-2,0);
            await page.Wait(values+"==='360,0,120,100'");
            await page.Fill(Field("Left","X"),"0");
            await page.Fill(C("#layout-resolution"),"");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='300x180'");
            await page.Fill(Field("Compact","Width"),"301");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='301x180'");
            for(int round=0;round<3;round++){
                await Drag(false,99,0);
                await page.Wait(values+"==='100.33,0,120,100'&&"+panel+".style.left==='100px'");
                await Drag(false,-99,0);
                await page.Wait(values+"==='0,0,120,100'");
            }
            Console.WriteLine("301px guide 1/3 → 100.33 → 0 three times without drift");
            await page.Fill(Field("Compact","Width"),"300");
            await page.Wait(C("#layout-canvas")+".dataset.viewport==='300x180'");
            await Drag(false,58,0,alt:true);
            await page.Wait(values+"==='58,0,120,100'&&"+panel+".style.left==='58px'");
            await Drag(false,29,0,cancel:true);
            await page.Wait(values+"==='58,0,120,100'&&"+panel+".style.left==='58px'");
            await page.Fill(Field("Left","X"),"0");await page.Wait(panel+".style.left==='0px'");
            await Drag(false,58,0);
            await page.Wait(values+"==='60,0,120,100'&&"+panel+".style.left==='60px'");
            await Drag(true,43,38);
            await page.Wait(values+"==='60,20,165,140'&&"+panel+".style.top==='40px'");
            await page.Wait(C(".layout-comparison-canvas [data-layout-id='"+ns+"Left']")+".style.width==='165px'");
            That(Frames(store).Count==0,"Pointer activity committed");
            await page.Click(C("#layout-save"));
            await page.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
            await page.Click(C("#layout-undo"));
            await page.Wait(model+".info.revision===2&&"+values+"==='0,0,120,100'");
            That(Frames(store).Count==2,"Gesture changes split across journal frames");
            // At 200% 118 physical pixels put the leading edge at logical
            // x=59. The trailing edge should still snap to the sibling at 180.
            var (px,py)=await Point(page,C("#layout-canvas"),60,60);
            await page.WheelAt(px,py,-400);
            await page.Wait(Inside("layoutPreviews.main.scale===2"));
            await Drag(false,118,0);
            await page.Wait(values+"==='60,0,120,100'");
            await page.KeyPress("-","Minus",189);
            await page.Wait(Inside("layoutPreviews.main.scale===1.75"));
            await page.Click(C("#layout-scroll .layout-fit"));
            // Two scroll ports, a row wider than either port and a second
            // pane that shares the row order but not either scroll offset.
            foreach(var (name,key,value) in new[]{
                ("Right","Layout","scroll-free"),("Right","ScrollContentWidth","260"),
                ("Rail","Layout","scroll-free"),("Rail","X","80"),("Rail","Width","80"),("Rail","ScrollContentWidth","180"),
                ("Header","ParentId","4"),("Header","Width","180"),("Header","Layout","row"),("Header","Gap","104")})
                await page.Fill(Field(name,key),value);
            await page.Click(C("[data-widget-move='Sample.Screens::Tile']"));
            string cmd=C(".layout-order [data-preview-order=right]");
            await page.Wait(cmd+"?.offsetWidth>0&&!"+cmd+".disabled");
            await page.ProjectPointer(cmd,cmd);
            const string offsets="p=>['Rail','Right'].map(k=>p.references.get('Sample.Screens::'+k).node.dataset.scrollOffset).join('|')";
            var after=Inside("(()=>{const read="+offsets+";return [read(layoutPreviews.main),read([...layoutPreviews.others][0]),layoutState.referenceId,document.activeElement.id].join(';')})()");
            await page.Wait(after+"==='76,0|40,0;0,0|0,0;Sample.Screens::Tile;layout-canvas'");
            That(Frames(store).Count==2,"Reveal or swap saved without confirmation");
            Console.WriteLine("I02 200% move x=60; nested row exchange "+(await page.Eval(after)).S());
            Same(source,original);
            pass("Home Finder free move/resize guides, scaled coordinates, Alt, Escape preserves draft, shared comparison, explicit save and group Undo");
            return;
        }
        await using(var host=await StartHome(config))
        await using(var page=await Owner(host)){
            foreach(var (key,value) in new[]{("ScrollContentHeight","8193"),("GridColumns","65"),("Layout",J("unknown")),("PaddingRight","-1")}){
                var blocked=await page.Eval(Inside("(async()=>{const f=documents.get('Sample.Screens::Left').fields.get("+J(key)+"),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+value+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(blocked!.GetValue<bool>()&&Frames(store).Count==0,"Invalid container accepted "+key);
            }
            await Arrange(page);await page.Click(C("#layout-close"));await Preview(page);await Geometry(page);
            if(!scroll){
                string tile=C("[data-layout-select='Sample.Screens::Tile']");
                await page.Click(tile);
                await page.Wait(C("#layout-save")+".disabled&&"+C("#layout-status")+".textContent.includes('순서를 교환')");
                await page.Click(tile);
                await page.Wait("!"+C("#layout-save")+".disabled");
            }
            That(Frames(store).Count==0,"Order or preview leaked before Save");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            async Task Save(int rev){
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+rev+"&&!"+C("#layout-undo")+".disabled");
            }
            await Save(1);await page.Click(C("#layout-undo"));
            await page.Wait(model+".info.revision===2&&"+Field("Inset","ParentId")+".value==='1'&&"+Field("Left","Layout")+".value==='canvas'&&"+Field("Rail","Order")+".value==='3'&&"+Field("Start","Order")+".value==='1'&&"+Field("Back","Panel")+".value==="+J(ns+"Right"));
            await Arrange(page);await Save(3);
            That(Frames(store).Count==3,"Flow changes split across journal frames");
            if(scroll)await Resolutions(page,false);
            if(host.Trace is {} trace){
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(source+Path.DirectorySeparatorChar)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Source, compiler or project assembly used for layout Save");
            }
        }
        string detached=Path.Combine(tools.Root,scroll?"scroll-detached":"flow-detached");
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Owner(host)){
            if(scroll)await Resolutions(page,true);
            await Geometry(page);
            if(scroll)await page.Fill(Field("Left","ScrollContentHeight"),"500");
            else await page.Fill(Field("Inset","GridColumns"),"1");
            await page.Fill(Field("Left","Gap"),"32");
            await page.Wait(Inside("layoutDirty().length===2"));
            async Task<string> Start(bool run,bool separate=false){
                if(separate)await page.PointerClick(Q("#run"));else
                await page.Click(Q(run?"#run-preview":"#build"));
                await page.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await page.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["playerWindow"]!.GetValue<bool>()==separate&&review["revision"].I()==(scroll?6:3),"Wrong layout revision");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")",state=run?"running":"completed";
                await page.Wait("['"+state+"','failed','cancelled'].includes("+job+".state)",180);
                That((await page.Eval(job+".state")).S()==state,"Flow job failed "+host.FailureReason(id));
                return id;
            }
            string build=await Start(false);
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories)){
                string copy=Path.Combine(detached,Path.GetRelativePath(output,file));
                Directory.CreateDirectory(Path.GetDirectoryName(copy)!);HostTools.WriteFixture(copy,File.ReadAllBytes(file));
            }
            string run=await Start(true),job=model+".jobs.find(j=>j.id==="+J(run)+")";
            const string canvas="document.querySelector('#run-surface')";
            async Task Tap(int w,int h,int x,int y,int ack,int value,bool touch){
                await page.Wait("runOutput?.tapSend!=null&&runOutput.tapImage?.width==="+w+"&&runOutput.tapImage.height==="+h,60);
                var r=await page.Eval("(()=>{const c="+canvas+";c.style.cssText='width:"+w+"px;height:"+h+"px';c.scrollIntoView({block:'center'});const r=c.getBoundingClientRect();return {x:r.left,y:r.top}})()");
                double px=r!["x"].D()+x,py=r["y"].D()+y;
                if(touch)await page.TouchContact(px,py);else await page.PointerClickAt(px,py);
                string mark=value==0?"49,76,104,255":"32,208,112,255";
                await page.Wait(job+".frame.inputAck==="+ack+"&&"+canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.join(',')==="+J(mark));
                if(value>0)await page.Wait(canvas+".getContext('2d').getImageData("+((value-1)*6)+",0,1,1).data[1]===208&&"+canvas+".getContext('2d').getImageData("+((value-1)*6+1)+",0,1,1).data[1]!==208");
            }
            if(scroll)await CheckScrollInput(page,job,model);
            else{
                await Tap(320,180,112,71,1,0,false); // old cell now contains a panel
                await Tap(320,180,112,141,2,1,true);await Tap(320,180,248,71,3,2,false);
                await page.Click("document.querySelector('[data-run-developer]')");
                await page.Fill(Q("[data-run-resolution]"),"custom");await page.Fill(Q("#run-width"),"480");await page.Fill(Q("#run-height"),"270");await page.Click(Q("#run-resize"));
                await Tap(480,270,152,209,4,3,false);await Tap(480,270,368,94,5,4,true);
            }
            await page.Click(Q("#stop"));await page.Wait(job+".state==='cancelled'",120);
            if(scroll){
                // Deliberately keep a temporary portrait viewport while the approved
                // player uses the confirmed landscape screen and its own input.
                await page.Fill(C("#layout-resolution"),"180x320");
                await page.Wait(C("#layout-canvas")+".dataset.viewport==='180x320'");
                var (sx,sy)=await Point(page,C("#layout-canvas"),90,160);
                await page.PanAt(sx,sy,64,16,"middle");
                await page.KeyPress("=","Equal",187);
                await page.Wait(Inside("layoutPreviews.main.scale===1.25&&layoutDirty().length===2"));
                That(Frames(store).Count==6,"Camera created a revision");
                Console.WriteLine("I02 portrait preview panned at 125%, two pending edits; separate landscape Play revision 6");
                string play=await Start(true,true),playerJob=model+".jobs.find(j=>j.id==="+J(play)+")";
                string? target=null;
                for(int i=0;i<100&&target is null;i++){
                    var targets=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
                    target=targets.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                        row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
                    if(target is null)await Task.Delay(100);
                }
                That(target is not null,"No separate player window after approved Run");
                var session=(await browser.Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
                await using var game=new Page(browser,session,null);
                await browser.Send("Page.bringToFront",session:session);
                await game.Wait("!window.opener&&location.origin!=="+J(new Uri(host.Url).GetLeftPart(UriPartial.Authority))+
                    "&&runOutput?.surfaceCursor&&runOutput.video&&video?.readyState===1&&canvas.width===320&&job.frame.inputEnabled&&!listen.disabled");
                That((await game.Eval("!document.querySelector('.layout-references')"))!.GetValue<bool>(),"Editor markers in Play");
                const string pixels="(()=>{const g=canvas.getContext('2d'),rgb=(x,y)=>g.getImageData(x,y,1,1).data.slice(0,3).join(',');"+
                    "return {width:canvas.width,height:canvas.height,ack:job.frame.inputAck,count:[0,6].filter(x=>rgb(x,0)==='32,208,112').length,inside:rgb(60,125),outside:rgb(60,145)}})()";
                var pos=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/320,r.height/180);return {x:r.left+r.width/2-100*s,top:r.top+(r.height-180*s)/2,scale:s}})()");
                async Task ClickAt(int y,int ack,int count,string inside){
                    await game.PointerClickAt(pos!["x"].D(),pos["top"].D()+y*pos["scale"].D());
                    await game.Wait("JSON.stringify("+pixels+")==="+J(J(new{width=320,height=180,ack,count,inside,outside="22,33,45"})));
                }
                await ClickAt(145,1,0,"80,120,154");
                var miss=await game.Eval(pixels);
                await ClickAt(125,2,1,"32,208,112");
                File.WriteAllText(Path.Combine(tools.Evidence,"play-clip.json"),J(new{miss,hit=await game.Eval(pixels)}));
                await browser.Send("Target.closeTarget",new{targetId=target});
                await page.Wait(playerJob+".state==='completed'",35);
                await page.Wait(C("#layout-canvas")+".dataset.viewport==='180x320'&&"+Inside("layoutDirty().length===2"));
                Console.WriteLine("I02 independent Play confirmed landscape clipping and click while portrait preview and drafts stay private");
            }
        }
        Same(source,original);Directory.Move(source,source+"-offline");
        var proof=await tools.Command(tools.Dotnet,[Path.Combine(detached,"Confectory.App.dll"),"--check-widgets"],30,useTemp:true);
        if(scroll){
            File.WriteAllText(Path.Combine(tools.Evidence,"widget-scroll.txt"),proof.Out);
            That(proof.Code==0&&proof.Out.Contains("width=480 control=1,2 center=60,195 rgb=80,120,154 hit=1,2")
                &&proof.Out.Contains("width=320 control=1,1 center=60,135 rgb=80,120,154 hit=1,1"),"Detached scroll geometry "+proof.Out+proof.Err);
            pass("UIOrder scroll-y/free/x editor drafts, Save/Undo and restart, native clipping, drag, wheel, mouse and touch with resize clamping and detached game");
            return;
        }
        File.WriteAllText(Path.Combine(tools.Evidence,"widget-flow.txt"),proof.Out);
        foreach(var (width,button,x,y) in new[]{(320,1,112,141),(320,2,248,71),(480,1,152,209),(480,2,368,94)})
            That(proof.Code==0&&proof.Out.Contains($"width={width} control=3,{button} center={x},{y} rgb=80,120,154 hit=3,{button}"),"Detached flow geometry differs "+proof.Out+proof.Err);
        pass("UIOrder row / column / grid sibling exchange, typed guards, local drafts, atomic Save and Undo, independent restart, two sizes in preview and linked game, mouse and touch and detached hits");
    }
}
