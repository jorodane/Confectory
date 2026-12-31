using static Check;

sealed partial class Scenarios
{
    public Task WidgetPreviewKeys()=>PreviewNavigation(false);
    public Task WidgetInspector()=>PreviewNavigation(true);
    async Task PreviewNavigation(bool inspector)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widget-preview-keys"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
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
            return p;
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){

            const string main="#layout-canvas",compare=".layout-comparison-canvas";
            string Current(string id)=>C("[data-widget-row='"+ns+id+"']")+"?.getAttribute('aria-current')==='true'";
            string Box(string pane,string key)=>C(pane+" [data-layout-id='"+ns+key+"']");
            string Focused(string pane,string id)=>C(pane)+".matches(':focus')&&"+Current(id)+"&&"+Box(pane,id)+"?.hasAttribute('data-preview-current')";
            string Hidden()=>C("#widget-confirm")+".hidden";
            async Task Pick(string pane,string key,string? expected=null){
                var el=Box(pane,key);
                await p.Wait(el+"?.isConnected&&"+Inside("!layoutState.loading&&!layoutState.scheduled"));
                await p.Eval(el+".scrollIntoView({block:'center',inline:'center'})");
                var pt=await p.Eval("(e=>{const f=e.ownerDocument.defaultView.frameElement,b=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:b.left+f.clientLeft+r.left+r.width/2,y:b.top+f.clientTop+r.top+r.height/2}})("+el+")");
                await p.PointerClickAt(pt!["x"].D(),pt["y"].D());
                await p.Wait(Focused(pane,expected??key),4);
            }
            async Task Copy()=>await p.KeyPress("d","KeyD",68,2);
            async Task Delete()=>await p.KeyPress("Delete","Delete",46);
            async Task Plan(string key,bool remove=false){
                if(remove)await Delete();else await Copy();
                await p.Wait("!"+Hidden()+"&&"+Inside("widgetRequest?.id==="+J(ns+key)+"&&widgetRequest.remove==="+J(remove)),6);
            }
            async Task Step(int revision,string command,string pane,string key){
                await p.Click(C(command));
                try{await p.Wait(model+".info.revision==="+revision+"&&"+Inside("!layoutState.loading&&!tableGroup")+"&&"+Focused(pane,key),10);}
                finally{Console.WriteLine("r"+revision+" "+J(await p.Eval(Inside("[layoutState.referenceId,[...layoutState.createdPending.keys()],[...layoutState.selected],document.activeElement.id||document.activeElement.className,$('widget-message').textContent]"))));}
            }
            var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
            await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                await guest.Fill(Q("#token"),ticket["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                if((await guest.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await guest.Click(Q("#finder-toggle"));
                await guest.Fill(Q("#catalog-search"),ns+"Left");await guest.Click(Q("[data-select-id='"+ns+"Left']"));await guest.Click(Q("#layout-open"));
                await guest.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+ns+"Back']")+"?.draggable===false&&layoutValue('Sample.Screens::Back','Panel')==='Sample.Screens::Right'");



                if(inspector){
                    await guest.Click(Q("[data-widget-move='Sample.Screens::Back']"));
                    await guest.Wait("$('layout-details').querySelector('[data-inspected]')?.dataset.layoutProperties==='Sample.Screens::Back'&&$('layout-details').querySelector('[data-inspected] [data-layout-field=X]').disabled&&!$('layout-tree').querySelector('[data-layout-select=\"Sample.Screens::Back\"]').checked");
                    Console.WriteLine("I02 viewer inspects unchecked Back read only");
                }
                var stage=Q("#layout-canvas");
                await guest.Eval(stage+".focus()");await guest.KeyPress("d","KeyD",68,2);await guest.KeyPress("Delete","Delete",46);
                That((await guest.Eval("!widgetRequest&&$('widget-confirm').hidden&&"+stage+".matches(':focus')"))!.GetValue<bool>(),"Viewer command enabled");
                That(await Api(guest,"/project/screens/api/finder/copy-plan",new{ids=new[]{ns+"Left"},widget=true})==403,"Viewer copied");
                That(await Api(guest,"/project/screens/api/layout-remove-plan",new{ids=new[]{ns+"Left"}})==403,"Viewer removed");
            }
            await p.Click(C("#layout-compare"));await p.Fill(C(".layout-comparison select"),"");
            await p.Wait(C(compare)+".dataset.viewport==='300x180'");
            if(inspector){
                string Active(string id)=>C("#layout-details [data-inspected]")+"?.dataset.layoutProperties==="+J(ns+id);
                string Fold(string name)=>C("[data-inspected] [data-layout-fold='"+name+"']");
                string size=Inside("[$('layout-side').offsetWidth,$('layout-hierarchy').offsetHeight].join(',')");
                string sidebar=C("#layout-side"),hierarchy=C("#layout-hierarchy");
                string width=C("#layout-width"),height=C("#layout-height");
                string layout=Inside("layoutPreviews.main.scale");
                await p.Wait(width+".offsetWidth>0&&"+Active("Left"));
                await p.Click(Fold("layout"));
                await p.Wait(Fold("layout")+".getAttribute('aria-expanded')==='false'");
                await Pick(compare,"Back");
                await p.Wait(Active("Back")+"&&!"+Select("Back")+".checked&&"+Fold("image")+".offsetWidth>0");
                await p.Fill(Field("Back","X"),"-25");
                await p.Wait(Changes(0)+"&&"+Field("Back","X")+".value==='-25'&&"+C("#layout-save")+".disabled");
                await p.Click(Fold("image"));
                await p.Wait(Fold("image")+".getAttribute('aria-expanded')==='false'");
                await Pick(main,"Start");
                await p.Wait(Active("Start")+"&&"+Fold("image")+".getAttribute('aria-expanded')==='false'&&!"+Select("Start")+".checked");
                await p.Click(Select("Start"));
                await p.Fill(Field("Start","Width"),"64");await p.Fill(Field("Start","Height"),"52");
                await p.Wait(Changes(2)+"&&"+Box(main,"Start")+".offsetWidth===64&&"+Box(compare,"Start")+".offsetHeight===52");
                await p.Click(Fold("transform"));
                await p.Wait(Field("Start","Width")+".offsetParent===null");
                await p.Click(Fold("transform"));
                await p.Wait(Field("Start","Width")+".offsetWidth>0");
                int w=(await p.Eval(sidebar+".offsetWidth")).I(),h=(await p.Eval(hierarchy+".offsetHeight")).I();
                async Task Drag(string bar,int dx,int dy,int wide,int high,bool cancel=false){
                    await p.ProjectDragOffset(bar,dx,dy,cancel,false,async()=>{
                        string actual=(await p.Eval(size)).S();
                        That(actual==wide+","+high,"Divider geometry "+actual+" vs "+wide+","+high);
                    });
                }
                await Drag(width,-48,0,w+48,h);
                await Drag(height,0,30,w+48,h+30);
                await Drag(width,25,0,w+23,h+30,true);
                await p.Wait(size+"==="+J((w+48)+","+(h+30)));
                await p.Eval(width+".focus()");
                await p.KeyPress("ArrowLeft","ArrowLeft",37);
                await p.Wait(sidebar+".offsetWidth==="+(w+64));
                await p.Eval(height+".focus()");await p.KeyPress("Home","Home",36);
                await p.Wait(hierarchy+".offsetHeight===76");
                await p.KeyPress("ArrowDown","ArrowDown",40);
                await p.Wait(hierarchy+".offsetHeight===92");
                await p.Eval(height+".focus()");await p.KeyPress("End","End",35);
                await p.Wait(C("#layout-inspection")+".offsetHeight===76");
                await p.KeyPress("Home","Home",36);
                await Drag(height,0,195,w+64,271);
                await p.Eval(C(main)+".focus()");
                await p.KeyPress("=","Equal",187);await p.Wait(layout+"===1.25");
                await Pick(compare,"Back");
                await p.Wait(Active("Back")+"&&"+Field("Back","X")+".value==='-25'&&!"+Select("Back")+".checked&&"+Changes(2));
                await p.Eval(C("#layout-scroll")+".scrollIntoView({block:'center'})");
                await p.Capture(Path.Combine(tools.Evidence,"inspector.png"));
                await p.Click(Q("#home-button"));await p.Click(Q("#project-tabs [data-editor=screens]"));
                await p.Wait(Active("Back")+"&&"+size+"==="+J((w+64)+",271")+"&&"+layout+"===1.25");
                await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));await p.Wait(Inside("!layoutState.loading"));
                await p.Fill(C("#layout-screen"),ns+"Compact");
                await p.Click(Move("Back"));
                await p.Wait(Active("Back")+"&&"+Field("Back","X")+".value==='-25'&&"+size+"==="+J((w+64)+",271")+"&&"+Fold("image")+".getAttribute('aria-expanded')==='false'");
                await p.Viewport(770,930);await p.Wait(width+".offsetWidth===0&&"+height+".offsetWidth>0");
                await p.Click(Move("Left"));await p.Wait(Active("Left")+"&&"+Fold("layout")+".getAttribute('aria-expanded')==='false'");
                await p.Click(Fold("layout"));
                await p.Viewport(1500,1150);
                await p.Wait(size+"==="+J((w+64)+",271"));
                if(!(await p.Eval(Select("Start")+".checked"))!.GetValue<bool>())await p.Click(Select("Start"));
                await p.Click(Move("Start"));
                await p.Wait(Active("Start")+"&&"+Changes(2)+"&&!"+Select("Back")+".checked&&"+Field("Start","Width")+".value==='64'");
                That(Frames(store).Count==0,"Inspector navigation wrote a revision");
                Console.WriteLine($"I02 inspector {w}x{h} → {w+64}x271, narrow layout, Home tabs, reopen and comparison at 125%, no revisions");
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
                await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===2&&"+Field("Start","Width")+".value==='50'&&"+Field("Start","Height")+".value==='50'");
                await p.Click(Move("Back"));await p.Wait(Active("Back")+"&&"+Field("Back","X")+".value==='-25'&&!"+Select("Back")+".checked");
                That(Frames(store).Count==2,"Unchecked edit crossed save boundary");
                await CheckTextPlay(p,host,2,ns+"Back",row=>{
                    That(row["typedData"]!["X"]!["scalar"].I()==0,"Unchecked position got into published layout");
                },async game=>{
                    await game.Wait("canvas.width===300&&canvas.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                    var point=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/300,r.height/180);return [r.left+r.width/2+110*s,r.top+r.height/2]})()");
                    await game.PointerClickAt(point![0].D(),point[1].D());
                    await game.Wait("job.frame.inputAck===1&&canvas.getContext('2d').getImageData(260,90,1,1).data[1]===208");
                    Console.WriteLine("I02 approved Play r2: Back X=0 click x260 hit once; unchecked X=-25 remains local");
                });
                Same(source,original);pass("Home UI inspector, local folds and pane resizing, preview, checked Save, Undo, viewer and independent Play");
                return;
            }
            if(!(await p.Eval(Select("Back")+".checked"))!.GetValue<bool>())await p.Click(Select("Back"));
            await p.Fill(Field("Back","Name"),"Start");
            await p.Wait(Move("Back")+".textContent==='Start'&&"+C("#layout-save")+".disabled");
            await p.Eval(Field("Back","Name")+".focus()");await Copy();await Delete();
            That((await p.Eval(Hidden()+"&&"+Inside("!widgetRequest")))!.GetValue<bool>(),"Field shortcut leaked");
            await Pick(compare,"Back");await Plan("Back");
            await p.Wait(C("#widget-message")+".textContent.includes('Back')");
            await p.Escape();await p.Wait(Hidden()+"&&"+Focused(compare,"Back")+"&&"+Field("Back","Name")+".value==='Start'");
            await p.Fill(Field("Back","Name"),"Back");await p.Wait(Changes(0));
            // Between the two panels there is empty canvas. No checked fallback.
            var blank=await p.Eval("(e=>{e.scrollIntoView({block:'center'});const f=e.ownerDocument.defaultView.frameElement,b=f.getBoundingClientRect(),r=e.getBoundingClientRect();return {x:b.left+f.clientLeft+r.left+r.width/2,y:b.top+f.clientTop+r.top+r.height/2}})("+C(main)+")");
            await p.PointerClickAt(blank!["x"].D(),blank["y"].D());
            await p.Wait(C(main)+".matches(':focus')&&!"+C("[data-widget-row][aria-current]"));
            await Delete();
            That((await p.Eval(Inside("!widgetRequest")))!.GetValue<bool>(),"Blank picked a checked widget");
            await p.ProjectPointer(Move("Start"));
            await p.Wait(C("[data-widget-menu='"+ns+"Start']")+"?.matches(':popover-open')");
            await p.Escape();
            await p.Wait("!"+C("[data-widget-menu]")+"&&"+Current("Start"));
            Console.WriteLine("Blank clears selection, no fallback Delete, tree context target retained");
            await Pick(main,"Start");
            await p.PhysicalKey(true,"d","KeyD",68,2,true);await p.PhysicalKey(false,"d","KeyD",68,2);
            That((await p.Eval(Hidden()+"&&"+Inside("!widgetRequest")))!.GetValue<bool>(),"Repeat started plan");
            await Delete();await p.Wait(C("#widget-message")+".textContent.includes('보호')&&"+Hidden());
            await Plan("Start");await p.Click(C("#widget-cancel"));await p.Wait(Focused(main,"Start"));
            That(Frames(store).Count==0,"Cancel or viewer wrote a frame");
            Console.WriteLine("Viewer 403, input and repeat isolation, same label Back, Escape and protected Start, no Save");
            await Plan("Start");await Step(1,"#widget-save",main,"Startcopy");
            await p.Click(C("#widget-undo"));await p.Wait(model+".info.revision===2&&!"+Move("Startcopy")+"&&"+Focused(main,"Start"));
            Console.WriteLine("r2 single copy Undo, focus on original");
            await Pick(compare,"Start");await Plan("Start");await Step(3,"#widget-save",compare,"Startcopy2");
            await Pick(compare,"Startcopy2");await Pick(compare,"Startcopy2","Start");
            await Pick(compare,"Startcopy2","Left");await Pick(compare,"Startcopy2");
            await Plan("Startcopy2",true);await p.Escape();await p.Wait(Hidden()+"&&"+Focused(compare,"Startcopy2"));
            await p.Capture(Path.Combine(tools.Evidence,"widget-preview-keys.png"));
            await Plan("Startcopy2",true);await Step(4,"#widget-save",compare,"Left");
            await p.Wait("!"+Move("Startcopy2")+"&&"+Select("Left")+".checked");
            await Step(5,"#widget-remove-undo",compare,"Startcopy2");
            await p.Wait(Move("Startcopy2")+"?.textContent==='Start 2'");
            That(Frames(store).Count==5,"Unexpected journal count");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(Move("Startcopy2")+"?.textContent==='Start 2'&&"+Move("Back")+".textContent==='Back'");
            await CheckTextPlay(p,host,5,ns+"Startcopy2",row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+"Left"&&v["Name"]!["scalar"].S()=="Start 2"&&v["Text"]!["scalar"].S()==""&&v["Id"]!["scalar"].I()!=1&&v["Action"]!["reference"].S()==ns+"ActivateBody","Restored widget lost its links");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                await game.Eval("canvas.focus()");
                await game.KeyPress("d","KeyD",68,2);await game.KeyPress("Delete","Delete",46);
                That((await p.Eval(C("#widget-confirm")+".hidden&&"+model+".info.revision===5"))!.GetValue<bool>(),"Game shortcut leaked");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");

                await game.PointerClickAt(box!["x"].D()+60*box["s"].D(),box["y"].D()+90*box["s"].D());
                const string read="(()=>{const ctx=canvas.getContext('2d'),green=x=>ctx.getImageData(x,90,1,1).data[1];return [job.frame.inputAck,green(60),green(240)]})()";
                try{await game.Wait("JSON.stringify("+read+")==='[1,208,120]'",10);}
                finally{Console.WriteLine("Play r5 [ack,Copy G,Back G] "+J(await game.Eval(read)));}
                await game.Capture(Path.Combine(tools.Evidence,"preview-hit.png"));
            });
            That(Frames(store).Count==5,"Unexpected save");
        }
        Same(source,original);
        pass("Home widget preview keys, row identity, comparison, focus, viewer, cancellation, Undo, restart and independent Play");
    }
}
