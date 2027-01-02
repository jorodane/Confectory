using static Check;

sealed partial class Scenarios
{
    public Task WidgetEmbed()=>WidgetReference(false);
    public Task WidgetDocuments()=>WidgetReference(true);
    public Task WidgetInstances()=>WidgetReference(true,true);
    public Task WidgetInstanceScroll()=>WidgetReference(true,true,true);
    public Task WidgetDocumentCreate()=>WidgetReference(true,true,true,true);
    async Task WidgetReference(bool docs,bool instances=false,bool scrolling=false,bool author=false)
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",left=ns+"Left",right=ns+"Right";
        string middle=ns+"Middle",twin=ns+"Twin";
        string source=Path.Combine(tools.Root,"widget-embed"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string project=Path.Combine(source,"project.cproj");
        if(!author){
            Write(source,"Middle.celem",File.ReadAllText(Path.Combine(source,"Right.celem")).Replace("::Right","::Middle").Replace("\"Right\"","\"Middle\"")
                .Replace("Id = 2","Id = 4").Replace("X = 0;","X = 1000;"));
            File.WriteAllText(project,File.ReadAllText(project).Replace("element Right object", "element Middle object \"Middle.celem\"; always Sample.Screens::Middle;\nelement Right object"));
            if(docs){
                // Two actual declarations with the same document title and dimensions.
                // Their authored origin overlaps the visible play area if painted twice.
                string sheet=File.ReadAllText(Path.Combine(source,"Middle.celem")).Replace("X = 1000;","X = 0;")
                    .Replace("X = 100;","X = 0;").Replace("data Name", "data DocumentTitle = \"Sheet\";\n  data Name");
                Write(source,"Middle.celem",sheet);
                Write(source,"Twin.celem",sheet.Replace("Middle","Twin").Replace("Id = 4;","Id = 5;"));
                File.WriteAllText(project,File.ReadAllText(project).Replace("element Right object","element Twin object \"Twin.celem\"; always Sample.Screens::Twin;\nelement Right object"));
            }
        }
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=project,approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Add(string id)=>C("[data-add-layout-embed='"+id+"']");
        string Select(string id)=>C("[data-layout-select='"+id+"']");
        string Field(string id,string key)=>C($"[data-layout-properties='{id}'] [data-layout-field='{key}']");
        string Jump(string id)=>C("[data-open-layout-source='"+id+"']");
        string list=C("#layout-document-list"),go=C("#layout-document-open"),back=C("#layout-document-back");
        string inner="",outer="",second="";
        int shift=author?2:0,confirmed=shift+(scrolling?9:instances?7:docs?5:7);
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
            await page.Click(C("#layout-compare"));await page.Fill(C(".layout-comparison select"),"1920x1080");
            return page;
        }
        async Task Preview(Page page,int x){
            foreach(string pane in new[]{"#layout-canvas",".layout-comparison"}){
                string art=pane+" [data-layout-id='"+outer+"'] [data-embedded-ui='"+middle+"']";
                await page.Wait("(a=>{if(!a)return false;const m=new DOMMatrix(getComputedStyle(a).transform);return m.a===0.5&&m.d===0.8&&a.offsetWidth===120&&a.offsetHeight===100&&a.parentElement.offsetLeft===-10&&a.parentElement.offsetTop===-35&&getComputedStyle(a.parentElement.parentElement).overflow==='hidden'})("+C(art)+")&&"+C(art+" [data-embedded-ui='"+right+"'] [data-embedded-id='"+ns+"Back']")+"?.style.left==='"+x+"px'");
            }
        }
        await using(var host=await StartHome(config))
        await using(var page=await Open(host)){
            if(author){
                var add=C("#layout-document-new");
                await page.Wait("!"+add+".hidden&&!"+add+".disabled");
                string xField=Field(left,"X");
                string xBefore=(await page.Eval(xField+".value")).S();
                await page.Fill(xField,"17");
                await page.Click(add);
                await page.Wait(C("[data-ui-width]")+".value==='1920'&&"+C("[data-ui-height]")+".value==='1080'");
                await page.Fill(C("[data-ui-title]"),"Sheet");await page.Fill(C("[data-ui-width]"),"8193");
                await page.Click(C("[data-ui-create]"));await page.Wait(C("[data-ui-document-dialog]")+".open");
                await page.Fill(C("[data-ui-width]"),"120");await page.Fill(C("[data-ui-height]"),"100");
                await page.Click(C("[data-ui-cancel]"));await page.Wait("!"+C("[data-ui-document-dialog]"));
                That(Frames(store).Count==0,"Canceled document persisted");
                async Task<string> NewSheet(int revision,string previous){
                    await page.Click(add);
                    await page.Fill(C("[data-ui-title]"),"Sheet");
                    await page.Fill(C("[data-ui-width]"),"120");await page.Fill(C("[data-ui-height]"),"100");
                    if(revision==1)await page.Capture(Path.Combine(tools.Evidence,"create-document.png"));
                    await page.Click(C("[data-ui-create]"));
                    try{await page.Wait(model+".info.revision==="+revision+"&&"+list+".selectedOptions[0]?.textContent.includes('Sheet')&&"+list+".value!=="+J(previous),12);}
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
                Console.WriteLine("I02 rejected oversized width, canceled valid form r0, kept caller draft, Sheet documents r1/r2 "+middle+" and "+twin);
            }
            var invite=await host.ParticipantReply("invite screens Editor editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/screens/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected===true");
                string anchor=(await page.Eval(Inside("schemaEditBootstrap.get(embedLayoutSchema).owner"))).S();
                That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/EmbeddedLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.embedAuthoring)"))!.GetValue<bool>(),"Participant allowed to embed");
                That((await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.uiDocuments.length)"))!.I()==0,"Guest document catalog");
                if(author)That(await Api(peer,"/project/screens/api/propose",new{id=anchor,field="reuse:create:Confectory.UIOrder/CanvasLayout:Other",version=0})==403&&
                    !(await peer.Eval("call('/api/layout-hierarchy',{panels:["+J(left)+"]}).then(r=>r.documentAuthoring)"))!.GetValue<bool>(),"Participant created a UI document");
                if(docs)That(await Api(peer,"/project/screens/api/propose",new{id=middle,field="DocumentTitle",version=0})==403,"Unauthorized document rename");
                Console.WriteLine("I02 editor guest has no authoring capability and cannot propose a reference");
            }
            if(docs){
                await page.Fill(C("#layout-document-filter"),"Sheet");
                await page.Wait(list+".length===2&&new Set([..."+list+".options].map(o=>o.text)).size===2");
                await page.Fill(list,twin);await page.Click(go);
                await page.Wait(Field(twin,"DocumentTitle")+"?.value==='Sheet'&&!"+Select(left));
                if(author)await page.Wait("!"+C("#layout-canvas [data-layout-id]")+"&&"+C("#layout-canvas")+".dataset.viewport==='120x100'");
                await page.Click(back);await page.Wait(list+".value==="+J(twin));
            }
            await page.Click(Add(left));
            if(docs){
                await page.Fill(C("[data-embed-search]"),"Sheet");
                await page.Wait(C("[data-embed-source]")+".length===2");
                if(author){
                    await page.Fill(C("[data-embed-source]"),middle);
                    await page.Wait(C("[data-embed-source]")+".value==="+J(middle));
                }
                else await page.Fill(C("[data-embed-search]"),"Middle");
            }
            if(!author)That((await page.Eval("[..."+C("[data-embed-source]")+".options].map(o=>o.value).sort().join(',')")).S()==(docs?middle:middle+","+right),"Self or nested source");
            await page.Click(C("[data-embed-cancel]"));That(Frames(store).Count==shift,"Cancel saved");
            async Task<string> Create(string parent,string target,string name,int rev){
                await page.Click(Add(parent));await page.Fill(C("[data-embed-source]"),target);
                await page.Fill(C("[data-embed-name]"),name);await page.Click(C("[data-embed-create]"));
                await SaveNewWidget(page,Inside);
                string find=Inside("[...layoutState.selected].find(id=>isLayoutEmbed(id)&&layoutValue(id,'Name')==="+J(name)+")");
                await page.Wait(model+".info.revision==="+(rev+shift)+"&&!!"+find);
                var id=(await page.Eval(find)).S();
                await page.Wait(Field(id,"SourceUI")+"?.value==="+J(target));
                return id;
            }
            if(docs){await page.Fill(list,middle);await page.Click(go);}
            inner=await Create(middle,right,"Content",1);
            if(docs)await page.Click(back);
            outer=await Create(left,middle,"Instance",2);
            if(docs){
                await page.Click(Add(right));
                await page.Wait(C("[data-embed-source]")+".length===1&&"+C("[data-embed-source]")+".value==="+J(twin));
                await page.Click(C("[data-embed-cancel]"));
            }else await page.Wait(Add(right)+".disabled");
            Console.WriteLine("I02 created Left -> Middle -> Right "+outer+" / "+inner);
            foreach(string invalid in new[]{middle,left,ns+"Inset",ns+"Missing"}){
                string value=J("{\"$ref\":"+J(invalid)+"}");
                var blocked=await page.Eval(Inside("(async()=>{const f=documents.get("+J(inner)+").fields.get('SourceUI'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+value+"});return false}catch(e){return true}})()"));
                That(blocked!.GetValue<bool>()&&Frames(store).Count==2+shift,"Accepted "+invalid);
            }
            Console.WriteLine("I02 direct and indirect cycles, non-root, missing target refused");
            if(docs){
                var denied=await page.Eval(Inside("""
                    (async()=>{
                      const anchor=schemaEditBootstrap.get(embedLayoutSchema).owner;
                      const request={id:anchor,field:'object:presence:Confectory.UIOrder/CanvasLayout:Middle',version:0};
                      const r=await fetch(apiBase+'/api/propose',{headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},method:'POST',body:JSON.stringify(request)});
                      return r.status;
                    })()
                    """.Replace("CanvasLayout:Middle","CanvasLayout:"+middle.Split("::")[1])));
                That(denied.I() is 403 or 409&&Frames(store).Count==2+shift,"Referenced source deletion accepted");
                Console.WriteLine("I02 linked source removal proposal refused HTTP "+denied.I());
                await page.Fill(Field(outer,"SizeToContent"),"false");
                await page.Fill(Field(outer,"Width"),"60");await page.Fill(Field(outer,"Height"),"80");
                await page.Fill(Field(outer,"X"),"-40");await page.Fill(Field(outer,"Y"),"-45");
                await Preview(page,35);
                await page.Wait("!"+C("#layout-canvas [data-layout-id='"+middle+"']"));
                await page.Click(Jump(outer));
                await page.Wait(Field(middle,"DocumentTitle")+"?.value==='Sheet'&&"+C("#layout-canvas")+".dataset.viewport==='120x100'&&!"+Select(outer));
                await page.Click(Select(inner));await page.Click(Jump(inner));
                await page.Wait(Field(right,"Name")+"?.value==='Right'");
                await page.Click(Select(ns+"Back"));await page.Fill(Field(ns+"Back","X"),"10");
                await page.Click(back);
                await page.Wait(Field(inner,"SourceUI")+"?.value==="+J(right));
                await page.Fill(Field(middle,"DocumentTitle"),"Reused");
                await page.Fill(Field(middle,"Width"),"144");
                await page.Wait(C("#layout-canvas")+".dataset.viewport==='144x100'&&"+C("#layout-canvas")+".dataset.dirty==='2'");
                await page.Eval(C("#layout-documents")+".scrollIntoView({block:'start'})");
                await page.Capture(Path.Combine(tools.Evidence,"ui-documents.png"));
                That(Frames(store).Count==2+shift,"Navigation saved");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(shift+3)+"&&!"+C("#layout-undo")+".disabled");
                await page.Click(back);await page.Click(Jump(outer));
                await page.Wait(Field(middle,"DocumentTitle")+".value==='Reused'&&!"+C("#layout-undo")+".disabled");
                await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision==="+(shift+4)+"&&"+Field(middle,"DocumentTitle")+".value==='Sheet'&&"+Field(middle,"Width")+".value==='120'");
                await page.Click(back);await Preview(page,45);
                await page.Wait(Field(outer,"X")+".value==='-40'&&"+C("#layout-canvas")+".dataset.dirty==='5'&&"+C(".layout-comparison select")+".value==='1920x1080'");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(shift+5));
                Console.WriteLine("I02 twin search/cancel, nested open and return, independent drafts, source title/width Undo, saved placement");
                if(instances){
                    second=await Create(left,middle,"Front",6);
                    That(second!=outer,"Two placements need distinct identities");
                    await page.Fill(Field(second,"SizeToContent"),"false");
                    await page.Fill(Field(second,"Width"),"48");await page.Fill(Field(second,"Height"),"80");
                    await page.Fill(Field(second,"X"),"-22");await page.Fill(Field(second,"Y"),"-45");
                    await page.Wait(C("#layout-canvas")+".dataset.dirty==='5'");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(shift+7));
                    Console.WriteLine("I02 two sibling placements of one nested source saved");
                    if(scrolling){
                        async Task SetScroll(string id,int height){
                            if(!(await page.Eval(Select(id)+".checked"))!.GetValue<bool>())await page.Click(Select(id));
                            await page.Fill(Field(id,"Layout"),"scroll-free");
                            await page.Wait("!"+Field(id,"ScrollContentHeight")+".disabled");
                            await page.Fill(Field(id,"ScrollContentHeight"),height.ToString());
                        }
                        await SetScroll(right,140);
                        await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(shift+8));
                        if(!(await page.Eval(Select(outer)+".checked"))!.GetValue<bool>())await page.Click(Select(outer));
                        await page.Click(Jump(outer));
                        await SetScroll(middle,120);
                        await page.Click(Select(inner));
                        foreach(string key in new[]{"AnchorY","PivotY","Y"})await page.Fill(Field(inner,key),key=="Y"?"-10":"0");
                        await page.Wait(C("#layout-canvas")+".dataset.dirty==='5'");
                        await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(shift+9));
                        Console.WriteLine("I02 Right scroll-free 140, Middle scroll-free 120 with child anchored -10");
                    }
                }
            }else{
                await page.Click(Select(middle));
                // Intrinsic size is computed from the live source. It must not
                // dirty the instance or require a second save.
                await page.Fill(Field(middle,"Width"),"144");
                await page.Wait(Field(outer,"Width")+".disabled&&"+Field(outer,"Width")+".value==='144'&&"+
                    Inside("layoutDirty().every(f=>f.row.id==="+J(middle)+")"));
                await page.Fill(Field(middle,"Width"),"120");
                for(int i=0;i<2;i++){
                    await page.Fill(Field(middle,"Name"),"Reused");
                    await page.Fill(Field(outer,"SizeToContent"),"false");
                    await page.Fill(Field(outer,"Width"),"60");await page.Fill(Field(outer,"Height"),"80");
                    await page.Fill(Field(outer,"X"),"-40");await page.Fill(Field(outer,"Y"),"-45");
                    await Preview(page,35);
                    That(Frames(store).Count==2+i*2,"Preview saved");
                    await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(3+2*i)+"&&!"+C("#layout-undo")+".disabled");
                    if(i==0){
                        await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===4");
                        await page.Wait(Field(middle,"Name")+".value==='Middle'&&"+Field(outer,"Width")+".disabled&&"+Field(outer,"Width")+".value==='120'&&"+Field(outer,"X")+".value==='0'");
                    }
                }
                // Explicit retargeting and placement are one transaction.
                await page.Fill(Field(outer,"SourceUI"),right);
                await page.Fill(Field(outer,"X"),"-36");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision===6&&!"+C("#layout-undo")+".disabled");
                await page.Wait(Field(outer,"SourceUI")+".value==="+J(right));
                await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===7&&"+Field(outer,"SourceUI")+".value==="+J(middle));
                await Preview(page,35);
                Console.WriteLine("I02 native size reflow, rename, group r3 Undo r4, r5, rebind r6 Undo r7");
            }
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host)){
            await Preview(page,35);
            await page.Click(Select(outer));
            if(docs){
                await page.Click(Jump(outer));
                await page.Wait(Field(middle,"DocumentTitle")+"?.value==='Sheet'&&"+Select(inner)+"&&!"+Select(twin));
                await page.Fill(Field(middle,"Width"),"144");
                await page.Click(back);
                await page.Wait(Field(outer,"SourceUI")+".value==="+J(middle));
                await page.Click(Jump(outer));await page.Wait(Field(middle,"Width")+".value==='144'");
                await page.Fill(Field(middle,"Width"),"120");await page.Click(back);
                Console.WriteLine("I02 restart reopened exact source and preserved private width across return");
            }else await page.Wait(Field(outer,"SourceUI")+".selectedOptions[0].textContent.includes('Reused')");
            if(scrolling){
                string Art(string placement,string id,string pane="#layout-canvas")=>
                    C(pane+" [data-layout-id='"+placement+"'] [data-embedded-ui='"+id+"']");
                string editorFrame="document.querySelector('iframe[data-project=screens]')";
                await page.Eval(C("#layout-canvas")+".scrollIntoView({block:'center',inline:'center'})");
                async Task Wheel(int x,int y){
                    string root=C("#layout-canvas [data-layout-id='"+left+"']");
                    var pos=await page.Eval("(()=>{const f="+editorFrame+",b=f.getBoundingClientRect(),r="+root+".getBoundingClientRect();return [b.x+f.clientLeft+r.x,b.y+f.clientTop+r.y]})()");
                    await page.WheelAt(pos![0].D()+x,pos[1].D()+y,240);
                }
                await Wheel(29,15);
                await page.Wait(Art(second,right)+".dataset.scrollOffset==='0,40'&&"+Art(second,middle)+".dataset.scrollOffset==='0,0'");
                await Wheel(10,40);
                await page.Wait(Art(outer,middle)+".dataset.scrollOffset==='0,20'&&"+Art(outer,right)+".dataset.scrollOffset==='0,0'&&"+
                    Art(second,right,".layout-comparison")+".dataset.scrollOffset==='0,0'&&"+C("#layout-canvas [data-layout-id='"+right+"']")+".dataset.scrollOffset==='0,0'");
                That(Frames(store).Count==confirmed,"Preview scroll wrote journal");
                Console.WriteLine("I02 Home wheel B.inner=40, A.outer=20, A.inner/B.outer/original/comparison=0");
            }
            await page.Click(Select(ns+"Back"));await page.Fill(Field(ns+"Back","X"),"10");await Preview(page,45);
            if(instances){
                await page.Click(Select(second));
                await page.Wait(Field(second,"SourceUI")+".value==="+J(middle));
                await page.Fill(Field(second,"X"),"28");
                string front="#layout-canvas [data-layout-id='"+second+"']";
                await page.Wait(C(front)+".offsetLeft===64&&"+C(front+" [data-embedded-id='"+ns+"Back']")+".style.left==='45px'");
                That(Frames(store).Count==confirmed,"Preview submitted instance edits");
            }
            await CheckTextPlay(page,host,confirmed,outer,entry=>{
                var data=entry["typedData"]!;
                That(data["SourceUI"]!["reference"].S()==middle&&data["Width"]!["scalar"].I()==60,"Bad source");
            },async game=>{
                if(scrolling){await InstanceScroll(game);return;}
                if(instances){await InstanceTaps(game);return;}
                async Task Read(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&canvas.width==="+width+"&&canvas.height==="+height);
                    var pixels=await game.Eval("(()=>{let n=0,m=0;const p=canvas.getContext('2d').getImageData(0,canvas.height/2-70,35,120).data;for(let y=0;y<120;y++)for(let x=0;x<35;x++){let i=4*(35*y+x),a=p[i]===80&&p[i+1]===120&&p[i+2]===154;if(a)n++;if(a!==(x>=7&&x<32&&y>=20&&y<45)||y<20&&(p[i]!==22||p[i+1]!==33||p[i+2]!==45))m++}return [n,m].join(',')})()");
                    Console.WriteLine("I02 nested "+width+"x"+height+" Back pixels,mismatch "+pixels.S());
                    That(pixels.S()=="625,0","Nested native resolution, clip, or draft isolation");
                }
                await Read(300,180);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
                await game.Click(Q("#run-resize"));await Read(640,360);
            });
            await Preview(page,45);That(Frames(store).Count==confirmed,"Build submitted draft");
            if(docs){
                await page.Click(Jump(outer));await page.Fill(Field(middle,"DocumentTitle"),"Private");
                await page.Click(C("#layout-close"));
                await page.Click(C("#selection-clear"));await page.Fill(C("#catalog-search"),middle);
                await page.Click(C("[data-select-id='"+middle+"']"));await page.Click(C("#layout-open"));
                await page.Wait(Field(middle,"DocumentTitle")+"?.value==='Private'&&"+Select(inner)+"&&!"+Select(outer));
                That(Frames(store).Count==confirmed,"Finder reopened with a save");
                Console.WriteLine("I02 direct Finder reopen of parked source draft, no commit");
            }
        }
        Same(source,original);
        pass(author?"Home create empty UI documents, title twins, nested references, Undo, restart, isolated scroll and two-size Play":scrolling?"Home nested per-instance scroll, inner and outer offsets, clipped overlap, single actions and independent top-level Play at two sizes":instances?"Home UI instance paths, overlap, capture, clipping, independent action highlights and top-level input after resize":docs?"Home UI documents, authorized roots, same-title selection, isolated source edits, return, Undo/restart and Play":"Home UI reference nesting, guard, grouped Undo, restart, private edits and approved two-size Play");
    }

    async Task InstanceTaps(Page game)
    {
        int ack=0,count=0;
        string Q(string css)=>"document.querySelector("+J(css)+")";
        async Task Exercise(int width,int height){
            await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
            var box=await game.Eval("""
                (()=>{
                  const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);
                  return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s};
                })()
                """);
            double X(int x)=>box!["x"].D()+(x+.5)*box["s"].D();
            double Y(int y)=>box!["y"].D()+(height/2-50+y+.5)*box["s"].D();
            // Both slots start 35 px above the parent. A (-10..50) is
            // clipped by B (14..62). B's button covers the overlap at 28..32.
            // Check every pixel of both visible strips and the runtime counter.
            async Task State(string label,string active){
                string expected=J(active),pixels=J(count==0?0:1+(count-1)%32*6);
                const string observed="""
                    (()=>{
                      const w=canvas.width,h=canvas.height,top=h/2-50;
                      const data=canvas.getContext('2d').getImageData(0,0,w,h).data;
                      function color(x,y){const i=(y*w+x)*4;return data[i]*65536+data[i+1]*256+data[i+2]}
                      let ticks=0,miss=0,a=0,b=0;
                      while(ticks<w&&color(ticks,0)===0x20d070)ticks++;
                      for(let y=-10;y<25;y++)for(let x=0;x<62;x++){
                        const rgb=color(x,top+y);
                        if(y<0){if(rgb!==0x16212d)miss++;continue}
                        const id=x>=7&&x<14?'A':x>=28&&x<48?'B':'';
                        if(id==='A'&&rgb===0x20d070)a++;
                        if(id==='B'&&rgb===0x20d070)b++;
                        if(id?rgb!==0x50789a&&rgb!==0x20d070:rgb!==0x314c68)miss++;
                      }
                      const states=[a===175,b===500,color(w-60,h/2)===0x20d070,color(65,top+60)===0x20d070];
                      return {ack:job.frame.inputAck,seq:job.frame.inputSequence,ticks,miss,a,b,active:['A','B','Back','Start'].filter((_,i)=>states[i]).join(',')};
                    })()
                    """;
                string check="(v=>v.ack==="+ack+"&&v.seq==="+ack+"&&v.ticks==="+pixels+"&&v.miss===0&&v.active==="+expected+
                    "&&v.a==="+(active=="A"?175:0)+"&&v.b==="+(active=="B"?500:0)+")("+observed+")";
                try{await game.Wait(check,10);}
                finally{Console.WriteLine("I02 "+width+"x"+height+" "+label+" count="+count+" "+J(await game.Eval(observed)));}
            }
            async Task Click(int x,int y,string label,string active,bool fire=true){
                await game.PointerClickAt(X(x),Y(y));ack++;if(fire)count++;await State(label,active);
            }
            await State("ready",count==0?"":"Start");
            await Click(10,10,"rear","A");
            await Click(30,-5,"parent-clip","A",false);
            await Click(19,10,"opaque-front-background","A",false);
            await game.MouseContact(X(10),Y(10),true);
            await game.MouseContact(X(41),Y(10),false);ack++;
            await State("release-over-other-instance","A");
            await Click(29,10,"overlap","B");
            await game.TouchContact(X(10),Y(10));ack++;count++;await State("touch-rear","A");
            await Click(43,10,"front","B");
            await game.Capture(Path.Combine(tools.Evidence,"instance-"+width+".png"));
            await Click(width-60,50,"original","Back");
            await Click(65,60,"top-level","Start");
        }
        await Exercise(300,180);
        await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
        await game.Click(Q("#run-resize"));await game.Wait("canvas.width===640&&canvas.height===360");
        await game.Click(Q("[data-run-developer]"));await Exercise(640,360);
    }

    async Task InstanceScroll(Page game)
    {
        int ack=0,count=0,a=33,b=33,original=45;
        string active="";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        async Task Exercise(int width,int height){
            await game.Wait("!window.opener&&runOutput?.tapImage?.width==="+width+"&&runOutput.tapImage.height==="+height+"&&job.frame.inputEnabled&&runOutput.scrollEnabled&&runOutput.tapSend&&!runOutput.resizeSending");
            var box=await game.Eval("""
                (()=>{
                  const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);
                  return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s};
                })()
                """);
            double X(int x)=>box!["x"].D()+(x+.5)*box["s"].D();
            double Y(int y)=>box!["y"].D()+(height/2-50+y+.5)*box["s"].D();
            async Task State(string label){
                // A/B are clipped to the parent's top. At zero scroll their
                // bottom pixel boundary is -35 + (95 - 10) * 0.8 = 33.
                string expected=J(new{ack,seq=ack,ticks=count==0?0:1+(count-1)*6,a,b,original,active,unplaced=0x16212d});
                const string read="""
                    (()=>{
                      const w=canvas.width,h=canvas.height,top=h/2-50;
                      const data=canvas.getContext('2d').getImageData(0,0,w,h).data;
                      function color(x,y){const i=(y*w+x)*4;return data[i]*65536+data[i+1]*256+data[i+2]}
                      let ticks=0,active='';
                      while(ticks<w&&color(ticks,0)===0x20d070)ticks++;
                      function strip(x,name,start=false){
                        let n=0;
                        for(let y=0;y<100;y++){
                            const rgb=color(x,top+y);
                            if(rgb!==0x50789a&&rgb!==0x20d070)continue;
                            if(rgb===0x20d070&&!active.includes(name))active+=name;
                            if(start)return y;
                            n++;
                        }
                        return n;
                      }
                      return {ack:job.frame.inputAck,seq:job.frame.inputSequence,ticks,
                        a:strip(10,'A'),b:strip(29,'B'),original:strip(w-60,'R',true),active,unplaced:color(65,15)};
                    })()
                    """;
                try{await game.Wait("JSON.stringify("+read+")==="+J(expected),10);}
                finally{Console.WriteLine("I02 "+width+"x"+height+" "+label+" expected="+expected+" actual="+J(await game.Eval(read)));}
            }
            async Task Wheel(int x,int y,int delta,string label){
                await game.WheelAt(X(x),Y(y),delta);ack++;await State(label);
            }
            async Task Click(int x,int y,string label,string? hit=null){
                await game.PointerClickAt(X(x),Y(y));ack++;
                if(hit!=null){active=hit;count++;}
                await State(label);
            }
            await State("ready");
            if(ack!=0){
                original=45;await Wheel(width-60,20,-240,"reset-original");
                b=33;await Wheel(29,10,-240,"reset-front");
                a=33;await Wheel(10,10,-240,"reset-rear");
            }
            await Wheel(29,-5,240,"parent-clip");
            await game.TouchSwipe(X(10),Y(20),X(10),Y(12));ack++;a=25;await State("8px-drag-10px-inner");
            await Click(10,29,"old-rear-position");
            await Click(10,14,"rear-click","A");
            b=1;await Wheel(29,10,240,"overlap-front-only");
            await Click(29,14,"front-background-covers-rear");
            await Wheel(29,10,240,"inner-limit");
            b=33;await Wheel(29,15,-240,"front-reset");
            b=17;await Wheel(29,40,240,"outer-only");
            await Click(29,14,"moved-front-click","B");
            original=5;await Wheel(width-60,70,240,"original-only");
            await Click(width-60,10,"moved-original-click","R");
            await game.Capture(Path.Combine(tools.Evidence,"scroll-instance-"+width+".png"));
            b=33;await Wheel(29,40,-240,"outer-reset");
            b=1;await Wheel(29,15,240,"front-only");
        }
        await Exercise(300,180);
        await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"640");await game.Fill(Q("#run-height"),"360");
        await game.Click(Q("#run-resize"));await game.Wait("canvas.width===640&&canvas.height===360");
        await game.Click(Q("[data-run-developer]"));await Exercise(640,360);
    }
}
