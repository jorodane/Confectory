using static Check;

sealed partial class Scenarios
{
    public async Task WidgetButtonText()
    {
        const string ns="Sample.Screens::",id=ns+"Start",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"button-text"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        // A legacy button without a local value must still dispatch.
        Write(source,"Back.celem",File.ReadAllText(Path.Combine(source,"Back.celem")).Replace("  data Text = \"\";",""));
        string file=source+".png";
        HostTools.WriteFixture(file,PicturePng(255,0,0));
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Field(string field)=>C($"[data-layout-properties='{id}'] [data-layout-field='{field}']");
        string Button(string pane)=>C($"{pane} [data-layout-id='{id}']");
        string asset="",image="";
        async Task<Page> Open(HomeHost host,bool import){
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("#project-list [data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(import){
                await page.Click(Q("#resource-toggle"));await page.Wait(model+".resources!=null");
                await page.ChooseFile("#resource-file",file);await page.Wait(model+".resourceDraft!=null");
                asset=(await page.Eval(model+".resourceDraft.id")).S();
                await page.Click(Q("#resource-import"));await page.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
                await page.Click(Q("#resource-close"));
            }
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            await page.Fill(C("#catalog-search"),ns+"Left");await page.Click(C("[data-select-id='"+ns+"Left']"));
            await page.Click(C("#layout-open"));await page.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await page.Fill(C("#layout-screen"),ns+"Compact");
            await page.Click(C("[data-layout-select='"+id+"']"));
            await page.Wait(Field("Text")+"?.maxLength===160");
            await page.Click(C("#layout-compare"));await page.Fill(C(".layout-comparison select"),"1920x1080");
            return page;
        }
        async Task Preview(Page page,string text,bool picture){
            foreach(string pane in new[]{"#layout-canvas",".layout-comparison"}){
                await page.Wait("(n=>{const s=n?.querySelector('[data-button-literal]'),i=n?.querySelector('img');return s?.textContent==="+J(text)+
                    "&&s.children.length===0&&getComputedStyle(s).textAlign==='center'&&getComputedStyle(s).pointerEvents==='none'&&"+
                    (picture?"i?.complete&&i.naturalWidth===2":"!i")+"})("+Button(pane)+")");
            }
            await page.Wait(Field("Name")+".value==='Start'&&"+Field("Image")+".value==="+J(picture?image:"")+
                "&&"+Field("Action")+".value==="+J(ns+"ActivateBody"));
        }
        await using(var host=await StartHome(config))
        await using(var page=await Open(host,true)){
            await Preview(page,"",false);
            image=await ManagedPicture(page,Field("Image"));
            That(Parse(image)["id"].S()==asset,"Incorrect image choice");
            foreach(var bad in new[]{"a\nb",new string('x',161)}){
                var rejected=await page.Eval(Inside("(async()=>{const f=documents.get("+J(id)+").fields.get('Text'),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+J(bad)+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(rejected!.GetValue<bool>()&&Frames(store).Count==0,"Invalid button text admitted");
            }
            Console.WriteLine("I02 blank display, stable name and action, long and multiline values rejected");
            await page.Fill(Field("Text"),"<b>&");await Preview(page,"<b>&",false);
            for(int i=0;i<2;i++){
                await page.Fill(Field("Text"),"GO");
                if(i==0){
                    await page.Click(C("[data-widget-picture-source='"+id+"']"));
                    await page.Click(C(".picture-source-dialog [data-source-id='"+asset+"']"));
                    await page.Wait(C(".picture-source-dialog img")+".naturalWidth===2");
                    await Preview(page,"GO",false);
                    await page.Click(C("[data-source-apply]"));
                    await page.Wait("!"+C(".picture-source-dialog"));
                    Console.WriteLine("PNG_PICKER button text and Action held through preview and apply PASS");
                }else await PickWidgetSource(page,Field("Image"),image);
                await Preview(page,"GO",true);
                That(Frames(store).Count==2*i,"Draft submitted");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(1+2*i)+"&&!"+C("#layout-undo")+".disabled");
                if(i==0){
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===2");
                    await Preview(page,"",false);
                }
            }
            Console.WriteLine("I02 two previews, literal text, image + text r1, grouped Undo r2, reapply r3");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host,false)){
            await Preview(page,"GO",true);
            await page.Fill(Field("Text"),"i");await PickWidgetSource(page,Field("Image"),"");await Preview(page,"i",false);
            await CheckTextPlay(page,host,3,id,entry=>{
                var data=entry["typedData"]!;
                That(data["Text"]!["scalar"].S()=="GO"&&data["Image"]!["scalar"].S()==image&&data["Name"]!["scalar"].S()=="Start"&&
                    data["Action"]!["reference"].S()==ns+"ActivateBody","Button identity, action or confirmed content changed");
                Console.WriteLine("I02 linkage r3 Start / GO / approved PNG / ActivateBody, private draft i without PNG");
            },async game=>{
                async Task<string> Read(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&job.frame.inputEnabled&&canvas.width==="+width+"&&canvas.height==="+height);
                    var px=await game.Eval("(()=>{const ctx=canvas.getContext('2d'),p=ctx.getImageData(35,canvas.height/2-25,50,50).data,"+
                        "b=ctx.getImageData(canvas.width-85,canvas.height/2-25,50,50).data,lit=[];let red=0,other=0;"+
                        "for(let i=0;i<p.length;i+=4){if(p[i]===255&&p[i+1]<5&&p[i+2]<5)red++;if(p[i]>200&&p[i+1]>140&&p[i+2]>140)lit.push(i/4);"+
                        "if(b[i]>170&&b[i+1]>170&&b[i+2]>170)other++}return {red,other,lit:lit.length,left:Math.min(...lit.map(i=>i%50)),right:Math.max(...lit.map(i=>i%50)),mask:lit.join(',')}})()");
                    string mask=px!["mask"].S();px.AsObject().Remove("mask");
                    Console.WriteLine("I02 Play "+width+"x"+height+" "+px.ToJsonString());
                    That(px["red"].I()>1900&&px["other"].I()==0&&px["lit"].I()>45&&px["right"].I()-px["left"].I()>15&&
                        Math.Abs(px["left"].I()+px["right"].I()-49)<=4,"Expected centered GO over red image and unlabelled Back");
                    return mask;
                }
                async Task Activate(int x,int n){
                    var point=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+r.width/2+("+x+"-canvas.width/2)*s,y:r.top+r.height/2}})()");
                    await game.PointerClickAt(point!["x"].D(),point["y"].D());
                    await game.Wait("job.frame.inputAck==="+n+"&&canvas.getContext('2d').getImageData("+(n-1)*6+",0,2,1).data.join(',')==='32,208,112,255,22,33,45,255'");
                    Console.WriteLine("I02 click x="+x+" ack="+n+" counter="+n);
                }
                string mask=await Read(300,180);await Activate(60,1);
                await game.Click(Q("[data-run-developer]"));await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");
                await game.Click(Q("#run-resize"));
                That(mask==await Read(480,270),"Button glyphs moved inside their control");
                await game.Click(Q("[data-run-developer]"));
                await Activate(60,2);await Activate(420,3);
                await game.Wait("job.frame.inputSequence===3&&job.frame.inputAck===3");
            });
            await Preview(page,"i",false);
            That(Frames(store).Count==3,"Build or Play wrote a draft");
        }
        Same(source,original);
        pass("Home Finder button label + PNG, Undo, restart, draft isolation and one action per independent Play click including legacy button");
    }
}
