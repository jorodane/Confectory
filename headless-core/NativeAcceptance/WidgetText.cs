using static Check;
sealed partial class Scenarios
{
    public async Task WidgetText()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')",initial="First",saved="WIN <b>&",draft="ii";
        string source=Path.Combine(tools.Root,"widget-text"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        // The previous screen contract has no button label. Exercise that
        // exact schema and those instances alongside the new standalone text.
        foreach(string file in new[]{"Start.celem","Back.celem","packs/ui-order/ButtonLayout.celem"})
            Write(source,file,File.ReadAllText(Path.Combine(source,file)).Replace("  data Text = \"\";","").Replace("  field Text single general string;",""));
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string id="";
        string Field(string name)=>C($"[data-layout-properties='{id}'] [data-layout-field='{name}']");
        string Literal(string pane="#layout-canvas")=>C($"{pane} [data-layout-literal]");
        async Task<Page> Open(HomeHost host){
            var page=await browser.NewPage(host.Url);
            await page.Fill(Q("#home-token"),host.Token);await page.Click(Q("#home-connect"));
            await page.Click(Q("#project-list [data-open-project=screens]"));await page.Wait(model+"?.ready===true");
            await page.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if((await page.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await page.Click(C("#finder-toggle"));
            await page.Fill(C("#catalog-search"),ns+"Left");await page.Click(C("[data-select-id='"+ns+"Left']"));
            await page.Click(C("#layout-open"));await page.Wait(Inside("!layoutState.loading&&layoutState.screens.length===2"));
            await page.Fill(C("#layout-screen"),ns+"Compact");
            return page;
        }
        async Task Expect(Page p,string value,int width){
            await p.Wait(Literal()+"?.textContent==="+J(value)+"&&"+Literal()+".children.length===0&&"+Literal()+".dataset.layoutLiteral==="+J(id)+
                "&&"+Literal()+".parentElement.style.width==='"+width+"px'");
        }
        await using(var host=await StartHome(config))
        await using(var page=await Open(host)){
            string add=C("[data-add-layout-text='"+ns+"Left']");
            await page.Click(add);await page.Fill(C("[data-text-name]"),"Cancelled");await page.Click(C("[data-text-cancel]"));
            That(Frames(store).Count==0,"Cancel created a text declaration");
            await page.Click(add);await page.Fill(C("[data-text-name]"),"Left");await page.Click(C("[data-text-create]"));
            await page.Wait(C("[data-layout-text-dialog] p")+".textContent.includes('이미')");
            That(Frames(store).Count==0,"Duplicate name created a text declaration");
            await page.Fill(C("[data-text-name]"),"Score");await page.Fill(C("[data-text-value]"),initial);
            await page.Click(C("[data-text-create]"));
            await SaveNewWidget(page,Inside);
            await page.Wait(model+".info.revision===1&&"+Literal()+"!=null");
            id=(await page.Eval(Literal()+".dataset.layoutLiteral")).S();
            await Expect(page,initial,240);
            Console.WriteLine("I02 created "+id);
            foreach(var (name,value) in new[]{("Text",J(new string('x',161))),("ParentId","999999")}){
                var blocked=await page.Eval(Inside("(async()=>{const f=documents.get("+J(id)+").fields.get("+J(name)+"),t=target(f,f.saved.version);const r=await call('/api/propose',t);try{await call('/api/submit',{...t,proposal:r.proposal,value:"+value+"});return false}catch(e){return e.message.includes('위젯')}})()"));
                That(blocked!.GetValue<bool>()&&Frames(store).Count==1,"Invalid text widget field reached journal "+name);
            }
            Console.WriteLine("I02 cancelled creation, duplicate name, invalid length and missing parent rejected");
            await page.Click(C("#layout-compare"));
            await page.Fill(C(".layout-comparison select"),"1920x1080");
            for(int i=0;i<2;i++){
                await page.Fill(Field("Text"),saved);await page.Wait(Literal()+".textContent==="+J(saved));
                await page.Fill(Field("Width"),"104");await Expect(page,saved,104);
                string compare=Literal(".layout-comparison");
                await page.Wait(compare+".textContent==="+J(saved)+"&&"+compare+".parentElement.style.width==='104px'&&"+
                    C(".layout-comparison-canvas")+".dataset.viewport==='1920x1080'");
                That(Frames(store).Count==1+2*i,"Comparison or draft wrote journal");
                await page.Click(C("#layout-save"));await page.Wait(model+".info.revision==="+(2+2*i)+"&&!"+C("#layout-undo")+".disabled");
                if(i==0){
                    await page.Click(C("#layout-undo"));await page.Wait(model+".info.revision===3");
                    await Expect(page,initial,240);
                }
            }
            That(Frames(store).Count==4,"Expected one journal entry per grouped Save and Undo");
            Console.WriteLine("I02 literal escaping, two viewports, same ID and grouped Undo");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var page=await Open(host)){
            await Expect(page,saved,104);
            await page.Click(C("[data-layout-select='"+id+"']"));
            await page.Fill(Field("Text"),draft);await Expect(page,draft,104);
            Console.WriteLine("I02 same text identity after host restart, preview has different draft");
            await CheckTextPlay(page,host,4,id,entry=>{
                That(entry?["typedData"]?["Text"]?["scalar"].S()==saved&&entry["typedData"]!["Width"]!["scalar"].I()==104,"Text linkage lost or draft leaked");
                Console.WriteLine("I02 linkage r4 "+id+" = "+saved);
            },async game=>{
                async Task<string> Capture(int width,int height){
                    await game.Wait("!window.opener&&runOutput?.surfaceCursor&&canvas.width==="+width+"&&canvas.height==="+height);
                    var pixels=await game.Eval("(()=>{const top=(canvas.height-100)/2,p=canvas.getContext('2d').getImageData(0,top,120,40).data;"+
                        "const lit=[];for(let i=0;i<p.length;i+=4)if(p[i]>145&&p[i+1]>145&&p[i+2]>145)lit.push(i/4);"+
                        "return {top,count:lit.length,left:Math.min(...lit.map(i=>i%120)),right:Math.max(...lit.map(i=>i%120)),mask:lit.join(',')}})()");
                    string mask=pixels!["mask"].S();
                    pixels.AsObject().Remove("mask");
                    Console.WriteLine("I02 Play "+width+"x"+height+" "+pixels.ToJsonString());
                    That(pixels["count"].I()>60&&pixels["left"].I()>=4&&pixels["right"].I()>45&&pixels["right"].I()<104,"Expected confirmed literal pixels; short draft must not paint");
                    return mask;
                }
                string first=await Capture(300,180);
                await game.Click(Q("[data-run-developer]"));
                await game.Fill(Q("[data-run-resolution]"),"custom");await game.Fill(Q("#run-width"),"480");await game.Fill(Q("#run-height"),"270");await game.Click(Q("#run-resize"));
                That(first==await Capture(480,270),"Glyph coverage shifted relative to its panel");
                await game.Click(Q("[data-run-developer]"));
                var point=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/480,r.height/270);return {x:r.left+r.width/2-180*s,y:r.top+r.height/2-17*s}})()");
                await game.PointerClickAt(point!["x"].D(),point["y"].D());
                await game.Wait("job.frame.inputAck===1&&canvas.getContext('2d').getImageData(0,0,1,1).data.join(',')==='32,208,112,255'");
                Console.WriteLine("I02 click at (60,118) through noninteractive text reached underlying Start once");
            });
            await Expect(page,draft,104);
            That(Frames(store).Count==4,"Build or Play submitted text draft");
        }
        Same(source,original);
        pass("Home Finder text creation, grouped edits/Undo, host restart, confirmed-only linkage and independent two-size Play");
    }

    async Task CheckTextPlay(Page page,HomeHost host,int revision,string id,
        Action<System.Text.Json.Nodes.JsonNode> linkage,Func<Page,Task> check)
    {
        const string model="editors.get('screens')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        async Task<string> Job(bool run){
            if(run)await page.PointerClick(Q("#run"));else await page.Click(Q("#build"));
            await page.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string key=(await page.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(key);
            That(review["revision"].I()==revision&&review["playerWindow"]!.GetValue<bool>()==run,"Not the approved text revision");
            await host.Command("approve "+key+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(key)+")";
            await page.Wait("['running','completed','failed','cancelled'].includes("+job+".state)",180);
            That((await page.Eval(job+".state")).S()==(run?"running":"completed"),"Text build / run failed "+host.FailureReason(key));
            return key;
        }
        var build=await Job(false);
        var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build),"reconstruction-receipt.json")));
        var link=Parse(File.ReadAllText(Path.Combine(receipt["report"]!["output"].S(),"public-linkage.json")));
        var entry=link["elements"]!.AsArray().SingleOrDefault(x=>x!["id"].S()==id);
        linkage(entry??throw new InvalidOperationException("Missing confirmed control "+id));
        string play=await Job(true);
        string? target=null;
        for(int i=0;i<100&&target is null;i++){
            var tabs=(await browser.Send("Target.getTargets"))["targetInfos"]!.AsArray();
            target=tabs.SingleOrDefault(row=>row!["type"].S()=="page"&&row["title"].S()=="Confectory · Play"&&
                row["url"].S().StartsWith("http://127.0.0.1:",StringComparison.Ordinal)&&!row["url"].S().Contains('#'))?["targetId"].S();
            if(target is null)await Task.Delay(100);
        }
        That(target!=null,"Expected separate Play "+host.FailureReason(play));
        var session=(await browser.Send("Target.attachToTarget",new{targetId=target,flatten=true}))["sessionId"].S();
        await using var game=new Page(browser,session,null);
        await browser.Send("Page.bringToFront",session:session);
        await check(game);
        await browser.Send("Target.closeTarget",new{targetId=target});
        await page.Wait(model+".jobs.find(j=>j.id==="+J(play)+").state==='completed'",35);
    }
}
