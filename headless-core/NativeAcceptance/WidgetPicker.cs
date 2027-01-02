using static Check;

sealed partial class Scenarios
{
    public async Task WidgetPicker()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",left=ns+"Left",start=ns+"Start";
        string middle,twin,outer,text;
        string source=Path.Combine(tools.Root,"widget-picker"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string project=Path.Combine(source,"project.cproj");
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
        string Jump(string id)=>C("[data-open-layout-source='"+id+"']");
        string list=C("#layout-document-list"),go=C("#layout-document-open"),back=C("#layout-document-back");
        async Task<Page> Open(HomeHost host){
            await host.ParticipantReply("owner screens "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("[data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            await page.Fill(C("#catalog-search"),left);await page.Click(C("[data-select-id='"+left+"']"));
            await page.Click(C("#layout-open"));await page.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Viewport(1450,1150);return page;
        }

        string plus=C("#layout-add"),search=C("#layout-picker input"),standard=C("#layout-picker-basic"),uis=C("#layout-picker-ui");
        string option(string kind)=>C("[data-widget-choice="+kind+"]");
        string doc(string id)=>C("[data-widget-choice=ui][data-source-ui='"+id+"']");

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
        await using(var host=await StartHome(config))
        await using(var page=await Open(host)){
            string add=C("#layout-document-new"),xField=Field(left,"X");
            string xBefore=(await page.Eval(xField+".value")).S();
            await page.Fill(xField,"17");
            await page.Wait(Inside("layoutState.referenceId")+"==="+J(left));
            await Pick(page);
            await page.Fill(search,"nothing-here");
            await page.Enter();
            await page.Wait(C("#layout-picker [role=status]")+"?.textContent.includes('검색 결과')&&"+search+".matches(':focus')");
            await page.Fill(search,"");
            foreach(string type in new[]{"canvas","column","row","overlay","grid","scroll-x","scroll-y","scroll-free","text","button"}){
                await page.KeyPress("ArrowDown","ArrowDown",40);await page.Wait(option(type)+".matches(':focus')");
            }
            await page.KeyPress("ArrowDown","ArrowDown",40);await page.Wait(option("image")+".matches(':focus')");
            await page.KeyPress("ArrowDown","ArrowDown",40);await page.Wait(search+".matches(':focus')");
            await page.KeyPress("ArrowUp","ArrowUp",38);await page.Enter();
            await page.Wait(C("[data-image-name]")+"?.matches(':focus')");
            await page.Escape();
            await page.Wait(plus+".matches(':focus')&&"+xField+".value==='17'");
            That(Frames(store).Count==0,"Empty search or image cancellation wrote a change");
            async Task<string> NewSheet(int revision,string previous){
                await page.Click(add);
                await page.Fill(C("[data-ui-title]"),"텍스트");
                await page.Fill(C("[data-ui-width]"),"120");await page.Fill(C("[data-ui-height]"),"100");
                await page.Click(C("[data-ui-create]"));
                try{await page.Wait(model+".info.revision==="+revision+"&&"+list+".selectedOptions[0]?.textContent.includes('텍스트')&&"+list+".value!=="+J(previous),12);}
                catch{
                    Console.WriteLine("New document "+J(await page.Eval(Inside("({status:$('layout-status').textContent,msg:document.querySelector('[data-ui-document-dialog] p')?.textContent,field:documents.get(schemaEditBootstrap.get(documentLayoutSchema)?.owner)?.fields.get('object:new')?.section?.innerText?.slice(-240),opts:[...$('layout-document-list').options].map(o=>o.text)})"))));
                    throw;
                }
                return (await page.Eval(list+".value")).S();
            }
            middle=await NewSheet(1,"");twin=await NewSheet(2,middle);
            That(middle!=twin&&Frames(store).Count==2,"Same title alias");
            await page.Wait(xField+".value==='17'&&"+C("#layout-canvas")+".dataset.dirty==='1'");
            await page.Fill(xField,xBefore);
            await page.Wait(C("#layout-canvas")+".dataset.dirty==='0'");
            var invite=await host.ParticipantReply("invite screens Editor editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/screens/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected===true");
                if((await peer.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await peer.Click(Q("#finder-toggle"));
                await peer.Fill(Q("#catalog-search"),left);await peer.Click(Q("[data-select-id='"+left+"']"));await peer.Click(Q("#layout-open"));
                await peer.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+start+"']")+"&&$('layout-add-bar').hidden&&$('layout-add').disabled");
                string anchor=(await page.Eval(Inside("schemaEditBootstrap.get(embedLayoutSchema).owner"))).S();
                That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/EmbeddedLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.embedAuthoring)"))!.GetValue<bool>(),"Participant allowed to embed");
                That((await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.uiDocuments.length)"))!.I()==0,"Guest document catalog");
                That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/CanvasLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.documentAuthoring)"))!.GetValue<bool>(),"Participant created a UI document");
                That(await Api(peer,"/project/screens/api/propose",new{id=middle,field="DocumentTitle",version=0})==403,"Unauthorized document rename");
                Console.WriteLine("I02 editor guest has no authoring capability and cannot propose a reference");
            }

            await page.Fill(list,twin);await page.Click(go);
            await page.Wait(Field(twin,"DocumentTitle")+"?.value==='텍스트'&&!"+Select(left));
            await Pick(page);await page.Fill(search,"텍스트");await page.Enter();
            await page.Fill(C("[data-text-name]"),"Score");await page.Fill(C("[data-text-value]"),"Scoreboard");
            await page.Click(C("[data-text-create]"));
            await SaveNewWidget(page,Inside);
            async Task<string> Created(string expr,int revision){
                string find=Inside("[...layoutState.selected].find(id=>"+expr+")");
                await page.Wait(model+".info.revision==="+revision+"&&!!"+find);
                return (await page.Eval(find)).S();
            }
            text=await Created("isLayoutText(id)&&layoutValue(id,'Name')==='Score'",3);
            await page.Wait(Inside("uiCatalog.family().parents.get("+J(text)+")")+"==="+J(twin));
            await page.Click(back);
            await page.Click(Select(start));
            await page.Wait(Inside("layoutState.referenceId")+"==="+J(start));
            await Pick(page);await page.Fill(search,"텍스트");
            await page.Wait(standard+".querySelector('span').textContent==='1'&&"+uis+".querySelector('span').textContent==='2'");
            await page.Eval(standard+".focus()");await page.KeyPress("ArrowRight","ArrowRight",39);
            await page.Wait(doc(twin)+"?.innerText!=="+doc(middle)+"?.innerText&&"+uis+".matches(':focus')");
            await page.KeyPress("Home","Home",36);await page.Wait(standard+".matches(':focus')&&"+option("text"));
            await page.KeyPress("End","End",35);await page.Wait(uis+".matches(':focus')&&"+doc(middle));
            await page.Capture(Path.Combine(tools.Evidence,"widget-picker.png"));
            await page.Fill(search,"");await page.Wait("!"+doc(left));
            await Press(page,doc(middle));await page.Wait(C("[data-embed-source]")+".value==="+J(middle));
            await page.Click(C("[data-embed-cancel]"));await page.Wait(plus+".matches(':focus')");
            That(Frames(store).Count==3,"Canceled placement was saved");
            await Pick(page);await Press(page,uis);await Press(page,doc(twin));
            await page.Wait(C("[data-embed-source]")+".value==="+J(twin));
            await page.Fill(C("[data-embed-name]"),"Instance");await page.Click(C("[data-embed-create]"));
            await SaveNewWidget(page,Inside);
            outer=await Created("isLayoutEmbed(id)&&layoutValue(id,'Name')==='Instance'",4);
            await page.Wait(Inside("uiCatalog.family().parents.get("+J(outer)+")")+"==="+J(left));
            Console.WriteLine("I02 duplicate titles "+middle+" / "+twin+"; text "+text+" placed via "+outer+" in "+left);
            await page.Click(Jump(outer));await page.Wait(Field(twin,"DocumentTitle")+"?.value==='텍스트'");
            await Pick(page);await Press(page,uis);await page.Wait(doc(middle)+"&&!"+doc(left)+"&&!"+doc(twin));
            await page.Escape();await page.Wait(plus+".matches(':focus')");await page.Click(back);
            string reference=Field(outer,"SourceUI"),x=Field(outer,"X");
            await page.Wait(reference+"?.value==="+J(twin));
            await page.Fill(reference,middle);await page.Fill(x,"7");
            That(Frames(store).Count==4,"Draft wrote journal");
            await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===5&&!"+C("#layout-undo")+".disabled");
            await page.Wait(reference+".value==="+J(middle)+"&&"+x+".value==='7'");
            await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===6&&"+reference+".value==="+J(twin)+"&&"+x+".value==='0'");
            That(Frames(store).Count==6,"Expected one save and one undo");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host)){
            await page.Wait(C("#layout-canvas [data-embedded-ui='"+twin+"'] [data-layout-literal='"+text+"']")+"?.textContent==='Scoreboard'");
            await CheckTextPlay(page,host,6,outer,row=>{
                That(row["typedData"]!["SourceUI"]!["reference"].S()==twin&&row["typedData"]!["ParentId"]!["scalar"].I()==1,"Placement link lost");
            },async game=>{
                async Task<string> Capture(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&canvas.width==="+width+"&&canvas.height==="+height);
                    var pixels=await game.Eval("(()=>{const top=(canvas.height-100)/2,p=canvas.getContext('2d').getImageData(0,top,120,40).data;"+
                        "const lit=[];for(let i=0;i<p.length;i+=4)if(p[i]>145&&p[i+1]>145&&p[i+2]>145)lit.push(i/4);"+
                        "return {top,count:lit.length,left:Math.min(...lit.map(i=>i%120)),right:Math.max(...lit.map(i=>i%120)),mask:lit.join(',')}})()");
                    string mask=pixels!["mask"].S();
                    pixels.AsObject().Remove("mask");
                    Console.WriteLine("I02 Play "+width+"x"+height+" "+pixels.ToJsonString());
                    That(pixels["count"].I()>60&&pixels["left"].I()>=4&&pixels["right"].I()>45&&pixels["right"].I()<104,"Expected the chosen document's text pixels");
                    return mask;
                }
                string first=await Capture(300,180);
                await game.Click(Q("[data-run-developer]"));
                await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");await game.Click(Q("#run-resize"));
                That(first==await Capture(480,270),"Glyph coverage shifted relative to its panel");
                await game.Click(Q("[data-run-developer]"));

                await game.Capture(Path.Combine(tools.Evidence,"picker-play.png"));
            });
            That(Frames(store).Count==6,"Play wrote a revision");
        }
        Same(source,original);
        pass("Home Finder hierarchy picker, keyboard and cancel, grants, exact parent, duplicate UI titles, cycle filter, grouped Undo, restart and two-size independent Play");
    }
}
