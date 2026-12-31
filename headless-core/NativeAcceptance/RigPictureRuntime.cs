using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task RigPictureRuntime()=>RigPictureRuntime(false);
    public Task SpriteMotion()=>RigPictureRuntime(true);
    async Task RigPictureRuntime(bool spriteMotion)
    {
        const string render="Example.RigAsset::Render",field="document";
        string config=Path.Combine(tools.Root,"picture-runtime-home.json");
        string sample=Path.Combine(tools.Repo,"examples","rig-lab","picture-runtime");
        async Task<(string Source,string Store,string Approval,Dictionary<string,string> Original)> Fixture(string name,bool paired)
        {
            string source=Path.Combine(tools.Root,name),store=source+"-store";Directory.CreateDirectory(source);
            foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
                if(paired||Path.GetFileName(path)!="Rig.celem")
                    HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
            foreach(string pack in new[]{"rig-motion","render-authoring","frame-control","run-surface","web-ui","runtime-base"}.Where(pack=>paired||pack!="rig-motion"))
            {
                string destination=Path.Combine(source,"packs",pack);Directory.CreateDirectory(destination);
                foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",pack)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                    HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(path)),File.ReadAllBytes(path));
            }
            Directory.CreateDirectory(Path.Combine(source,"target"));
            foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
                HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
            string manifest=File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
                .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal);
            if(!paired)
            {
                manifest=manifest.Replace("registry Confectory.RigMotion \"packs/rig-motion/pack.cpack\"; dependency Confectory.RigMotion version \"0.1.0\";","",StringComparison.Ordinal);
                Write(source,"Main.celem",File.ReadAllText(Path.Combine(sample,"Main.celem")).Replace("provide Confectory.RigMotion::Command with Confectory.RigMotion::CommandBody;","",StringComparison.Ordinal));
                Write(source,"SamplePoseBody.celem","implementation Example.RigAsset::SamplePoseBody for Example.RigAsset::SamplePose (string rig,string motion,double time) -> string { body common \"SamplePoseBody.csbody\"; }");
                Write(source,"SamplePoseBody.csbody","throw new InvalidOperationException(\"This picture-only project has no Rig provider\");");
                manifest=manifest.Replace("element Rig object \"Rig.celem\"; ","",StringComparison.Ordinal).Replace("always Example.RigAsset::Rig; ","",StringComparison.Ordinal);
                string doc=J(new{schemaVersion=1,categories=new[]{new{id="Pictures",baseActions=new[]{new{id="Flip",meaning="Finished images"}}}},@object=new{id="Art",category="Pictures",expression="Completed artwork"}});
                Write(source,"Render.celem",$"object {render} extends Confectory.RenderAuthoring::RenderDefinitionDocument {{ value document = {J(doc)}; }}");
            }
            Write(source,"project.cproj",manifest);
            var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);return(source,store,approval,original);
        }
        var pair=await Fixture("runtime-paired",true);var plain=await Fixture("runtime-picture-only",false);
        File.WriteAllText(config,J(new{projects=new[]{new{id="paired",label="Rig runtime",root=pair.Source,store=pair.Store,projectFile=Path.Combine(pair.Source,"project.cproj"),approval=pair.Approval,frameRuntime=true},
            new{id="plain",label="Picture-only runtime",root=plain.Source,store=plain.Store,projectFile=Path.Combine(plain.Source,"project.cproj"),approval=plain.Approval,frameRuntime=true}}}));
        string redPath=Path.Combine(tools.Root,"runtime-red.png"),bluePath=Path.Combine(tools.Root,"runtime-blue.png"),greenPath=Path.Combine(tools.Root,"runtime-green.png");
        foreach(var (path,bytes) in new[]{(redPath,PicturePng(255,0,0)),(bluePath,PicturePng(0,0,255,3)),(greenPath,PicturePng(0,255,0,6))})
            HostTools.WriteFixture(path,bytes);
        string Inside(string project,string expression)=>"document.querySelector('iframe[data-project="+project+"]').contentWindow.eval("+J(expression)+")";
        string Model(string slot)=>"editors.get("+J(slot)+")";
        string State()=>Page.State(render,field);
        string Control(string part)=>State()+".rigEditor.picturePanel.holder.querySelector('[data-part="+J(part)+"]')";
        const string canvas="document.querySelector('#run-surface')";
        string Pixel(int x=40,int y=40)=>canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.join(',')";
        async Task<Page> Owner(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");return p;
        }
        async Task Open(Page p,string slot)
        {
            await p.Click("document.querySelector('#project-list [data-open-project="+slot+"]')");await p.Wait(Model(slot)+"?.ready===true");
            await p.Fill("document.querySelector('#run-target')",OperatingSystem.IsLinux()?"linux":"windows");
        }
        async Task<string> Import(Page p,string slot,string path,int rev)
        {
            if(!(await p.Eval("!!"+Model(slot)+".resourceOpen"))!.GetValue<bool>())await p.Click("document.querySelector('#resource-toggle')");
            await p.Wait(Model(slot)+".resources!=null");await p.ChooseFile("#resource-file",path);await p.Wait(Model(slot)+".resourceDraft!=null");
            string id=(await p.Eval(Model(slot)+".resourceDraft.id")).S();await p.Click("document.querySelector('#resource-import')");
            await p.Wait(Model(slot)+".resources.revision==="+rev+"&&"+Model(slot)+".resourceDraft===null");return id;
        }
        async Task OpenRender(Page p,string slot)
        {await p.Eval(Inside(slot,"openObject("+J(render)+")"));await p.Wait(Inside(slot,State()+"?.rigEditor?.picturePanel"));}
        async Task Save(Page p,string slot)
        {
            string draft=(await p.Eval(Inside(slot,State()+".input.value"))).S();
            await p.Click(Inside(slot,State()+".save"));await p.Wait(Inside(slot,State()+".saved.value==="+J(draft)+"&&!"+State()+".dirty"));
        }
        async Task<(string Red,string Blue,string Green)> Prepare(Page p,string slot,bool paired)
        {
            string red=await Import(p,slot,redPath,1),blue=await Import(p,slot,bluePath,2),green=await Import(p,slot,greenPath,3);
            await p.Click("document.querySelector('#resource-close')");await OpenRender(p,slot);
            await p.Click(Inside(slot,Control("picture-load")));await p.Wait(Inside(slot,State()+".rigEditor.pictureChoices?.resources.length===3"));
            await p.Fill(Inside(slot,Control("picture-action")),paired?"Open":"Flip");
            await p.Fill(Inside(slot,Control("picture-initial")),red);await p.Click(Inside(slot,Control("picture-add-track")));
            if(paired)
            {
                await p.Fill(Inside(slot,Control("picture-frame-1")),blue);
                await p.Fill(Inside(slot,Control("picture-frame-2")),red);
            }
            else {await p.Fill(Inside(slot,Control("picture-initial")),blue);await p.Click(Inside(slot,Control("picture-add-frame")));}
            await Save(p,slot);await p.Wait(Model(slot)+".info.revision===1");
            return(red,blue,green);
        }
        string Job(string slot,string id)=>Model(slot)+".jobs.find(j=>j.id==="+J(id)+")";
        async Task<(string Id,JsonNode Review)> Request(HomeHost host,Page p,string slot,bool run,int revision,int resourceRevision=3)
        {
            await p.Click("document.querySelector('#"+(run?"run":"build")+"')");
            await p.Wait(Model(slot)+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval(Model(slot)+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["revision"].I()==revision&&review["resourceRevision"].I()==resourceRevision&&review["resourceDigest"].S().Length==64,"Exact project/resource approval missing");
            return(id,review);
        }
        async Task Approve(HomeHost host,string id,JsonNode review)=>await host.Command("approve "+id+" "+review["approval"].S());
        async Task Running(Page p,string slot,string id)
        {
            await p.Wait("['running','failed','cancelled'].includes("+Job(slot,id)+".state)",180);
            That((await p.Eval(Job(slot,id)+".state")).S()=="running","Native picture Run failed: "+(await p.Eval(Job(slot,id)+".message")).S());
            await p.Wait(Job(slot,id)+".frame?.connected&&runOutput?.job==="+J(id)+"&&runOutput.surfaceCursor&&"+canvas+".width===160&&"+canvas+".height===80",60);
        }
        async Task Pixels(Page p,string color,bool paired)
        {
            // Sample actual native RunSurface output, not the editor's PNG preview widget.
            await p.Wait("runOutput?.surfaceCursor&&"+Pixel()+"==="+J(color),20);
            if(paired)That((await p.Eval("(()=>{const data="+canvas+".getContext('2d').getImageData(80,0,80,80).data;return Array.from({length:data.length/4},(_,i)=>i*4).some(i=>data[i]===59&&data[i+1]===170&&data[i+2]===245||data[i]===241&&data[i+1]===194&&data[i+2]===50)})()"))!.GetValue<bool>(),"Native projected skeleton missing beside raster");
        }
        async Task Stop(Page p,string slot,string id)
        {await p.Click("document.querySelector('#stop')");await p.Wait(Job(slot,id)+".state==='cancelled'",120);}
        async Task Home(Page p){await p.Click("document.querySelector('#home-button')");await p.Wait("!document.querySelector('#catalog').hidden");}
        if(spriteMotion)
        {
            string atlas=Path.Combine(tools.Root,"frames.png");
            var original=SpriteAtlas();HostTools.WriteFixture(atlas,original);
            foreach(bool useRig in new[]{true,false}){
                string slot=useRig?"paired":"plain",action=useRig?"Open":"Flip";
                var project=useRig?pair:plain;
                string E(string expression)=>Inside(slot,expression);
                string C(string part)=>E(Control(part));
                string Q(string css)=>E("document.querySelector("+J(css)+")");
                string asset="",a="",b="",prior="",saved="";
                string[] Ids(string text)=>Parse(text)["object"]!["pictureTracks"]![0]!["frames"]!.AsArray().Select(f=>f!["id"].S()).ToArray();
                await using(var host=await StartHome(config))
                await using(var p=await Owner(host)){
                    await Open(p,slot);
                    asset=await Import(p,slot,atlas,1);await p.Click("document.querySelector('#resource-close')");
                    await p.Click(Q("#sprite-open"));await p.Wait(E("layoutState.spritesOnly&&!layoutState.loading&&layoutState.pictures.length===1"));
                    async Task<string> Create(bool first){
                        string name=first?"첫 그림":"다음 그림";
                        await p.Click(Q("[data-sprite-new]"));await p.Fill(Q("[data-sprite-source]"),asset);
                        await p.Wait(Q("[data-sprite-dialog] img")+".naturalWidth===32");
                        await p.Fill(Q("[data-sprite-name]"),name);await p.Click(Q("[data-sprite-confirm]"));
                        int rev=first?1:3;
                        await p.Wait(Model(slot)+".info.revision==="+rev+"&&"+E("!layoutState.loading&&layoutState.sprites.some(id=>widgetTitle(id)==="+J(name)+")"));
                        string id=(await p.Eval(E("layoutState.sprites.find(id=>widgetTitle(id)==="+J(name)+")"))).S();
                        string F(string key)=>Q($"[data-layout-properties='{id}'] [data-layout-field='{key}']");
                        await p.Wait(F("Width")+"?.value==='32'&&"+F("PixelsPerUnit")+"?.value==='100'");
                        if(first)await p.Fill(F("PixelsPerUnit"),"12.5");
                        await p.Fill(F("Width"),"12");await p.Fill(F("Height"),first?"8":"10");
                        await p.Fill(F("X"),first?"2":"16");await p.Fill(F("Y"),first?"2":"4");
                        await p.Fill(F("PivotX"),first?"0.25":"0.75");if(first)await p.Fill(F("PivotY"),"0.25");
                        await p.Click(Q("#layout-save"));await p.Wait(Model(slot)+".info.revision==="+(rev+1)+"&&!"+Q("#layout-undo")+".disabled");
                        return id;
                    }
                    a=await Create(true);b=await Create(false);
                    await p.Click(Q("#layout-close"));await OpenRender(p,slot);
                    await p.Click(C("picture-load"));await p.Wait(E(State()+".rigEditor.pictureChoices?.sprites.length===2"));
                    await p.Fill(C("picture-action"),action);
                    await p.Fill(C("picture-initial"),"sprite:"+a);await p.Click(C("picture-add-track"));
                    if(!useRig){
                        await p.Click(C("picture-add-frame"));
                        await p.Fill(C("picture-duration-0"),"0.4");await p.Fill(C("picture-duration-1"),"0.6");
                    }
                    await Save(p,slot);await p.Wait(Model(slot)+".info.revision===5");
                    prior=(await p.Eval(E(State()+".saved.value"))).S();
                    var ids=Ids(prior);That(ids.Length==(useRig?3:2)&&ids.Distinct().Count()==ids.Length,"Unique frame IDs required");
                    long offset=host.Trace==null?0:new FileInfo(host.Trace).Length;
                    await p.Fill(C("picture-frame-1"),"sprite:"+b);await Save(p,slot);await p.Wait(Model(slot)+".info.revision===6");
                    saved=(await p.Eval(E(State()+".saved.value"))).S();
                    That(Ids(saved).SequenceEqual(ids)&&!saved.Contains(asset)&&saved.Contains(a)&&saved.Contains(b),"Link lost frame identity or duplicated PNG reference");
                    await p.Click(C("picture-undo"));await p.Wait(E(State()+".dirty&&"+State()+".input.value==="+J(prior)));
                    That(Frames(project.Store).Count==6,"Undo draft auto-committed");
                    await Save(p,slot);await p.Wait(Model(slot)+".info.revision===7");
                    await p.Click(C("picture-undo"));await p.Wait(E(State()+".dirty&&"+State()+".input.value==="+J(saved)));
                    await Save(p,slot);await p.Wait(Model(slot)+".info.revision===8");
                    if(host.Trace is {} trace){
                        string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                        That(!text.Contains("execve(")&&!text.Contains("csc.dll")&&!text.Contains(project.Source+Path.DirectorySeparatorChar)&&
                            !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar)),"Frame save accessed original/compiler/DLL");
                    }
                    string attempt="(async()=>{const f="+State()+",t=target(f,f.saved.version),r=await call('/api/propose',t);"+
                        "try{await call('/api/submit',{...t,proposal:r.proposal,value:f.saved.value.replace("+J(b)+",'Other.Project::Missing')});return false}catch(e){return e.message.includes('스프라이트')}})()";
                    That((await p.Eval(E(attempt)))!.GetValue<bool>()&&Frames(project.Store).Count==8,"Unknown Sprite accepted");
                }
                await using(var host=await StartHome(config))
                await using(var p=await Owner(host)){
                    await Open(p,slot);
                    await p.Click(Q("#sprite-open"));await p.Wait(E("layoutState.spritesOnly&&!layoutState.loading"));
                    await p.Click(Q($"[data-layout-select='{a}']"));
                    string density=Q($"[data-layout-properties='{a}'] [data-layout-field=PixelsPerUnit]");
                    await p.Wait(density+"?.value==='12.5'");
                    await p.Wait(Q($"[data-sprite-fixed='{a}']")+".disabled");
                    await p.Click(Q($"[data-sprite-uses='{a}']"));
                    await p.Wait(Q("#reference-uses [data-consumer]")+"?.innerText.includes('프레임')");
                    await p.Click(Q("#reference-uses [data-cancel]"));
                    var clear="(async()=>{const f=documents.get("+J(a)+").fields.get('SourceImage'),t=target(f,f.saved.version),r=await call('/api/propose',t);"+
                        "try{await call('/api/submit',{...t,proposal:r.proposal,replacePicture:"+J(asset)+",value:''});return false}catch(e){return e.message.includes('고정')}})()";
                    That((await p.Eval(E(clear)))!.GetValue<bool>()&&Frames(project.Store).Count==8,"Frame Sprite source cleared");
                    Console.WriteLine(slot+" r8 frame location opens. Explicit source removal denied, confirmed journal intact.");
                    await p.Fill(density,"25");
                    await p.Wait(Q($"[data-sprite-units='{a}']")+".textContent.includes('0.48 × 0.32')");
                    await p.Click(Q("#layout-close"));await OpenRender(p,slot);
                    await p.Wait(E(State()+".saved.value==="+J(saved)));
                    await p.Click(C("picture-load"));await p.Wait(E(State()+".rigEditor.pictureChoices?.sprites.length===2"));
                    await p.Fill(C("picture-action"),action);
                    await p.Fill(C("picture-frame-1"),"sprite:"+a);
                    await p.Wait(E(State()+".dirty&&"+State()+".input.value==="+J(prior)));
                    string viewId=useRig?"Example.RigAsset::Rig":render;
                    string v=Page.State(viewId,field)+".rigEditor.views[0]";
                    if(useRig)await p.Eval(E("openObject("+J(viewId)+")"));
                    await p.Wait(E(Page.State(viewId,field)+"?.rigEditor?.views.length"));
                    await p.Click(E(v+".refresh"));await p.Wait(E(v+".value"));
                    await p.Fill(E(v+".action"),action);
                    async Task Preview(string at,string id,string color){
                        await p.Fill(E(v+".time"),at);
                        await p.Wait(E("(()=>{const v="+v+";return !v.busy&&!v.crop.hidden&&v.value.picture.sprite==="+J(id)+
                            "&&v.crop.getContext('2d').getImageData(0,0,1,1).data.join(',')==="+J(color)+"})()"));
                    }
                    await Preview(useRig?"1":"0.4",b,"26,34,190,255");
                    await Preview(useRig?"2":"1",a,"12,32,150,255");
                    await p.Wait(E(v+".value.picture.pixelsPerUnit===12.5&&!"+v+".busy"));
                    That(Frames(project.Store).Count==8,"Inspecting density saved a draft");
                    if(!useRig){
                        await Preview("1.4",b,"26,34,190,255");
                        await Preview("1",a,"12,32,150,255");
                        await p.Click(E(v+".loop"));
                        await p.Wait(E(v+".value.picture.sprite==="+J(b)+"&&!"+v+".busy"));
                    }
                    var build=await Request(host,p,slot,false,8,1);await Approve(host,build.Id,build.Review);
                    string job=Job(slot,build.Id);
                    await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                    That((await p.Eval(job+".state")).S()=="completed","Sprite Build failed "+(await p.Eval(job+".message")).S());
                    var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(build.Id),"reconstruction-receipt.json")));
                    string output=receipt["report"]!["output"].S();
                    That(Directory.GetFiles(Path.Combine(output,"assets")).Length==1&&File.ReadAllBytes(Path.Combine(output,"assets",asset)).SequenceEqual(original),"Shared atlas changed or duplicated");
                    var run=await Request(host,p,slot,true,8,1);await Approve(host,run.Id,run.Review);
                    await Running(p,slot,run.Id);
                    string receiptJs=Job(slot,run.Id)+".frame";
                    async Task Step(string command){
                        int ack=(await p.Eval(receiptJs+".ack")).I();
                        await p.Click("document.querySelector('#frame-"+command+"')");
                        await p.Wait(receiptJs+".mode==='paused'&&!"+receiptJs+".pending&&"+receiptJs+".ack==="+(ack+1));
                    }
                    await Step("pause");
                    string log=(await p.Eval("(async()=> (await request('/home/log?job='+encodeURIComponent("+J(run.Id)+"))).output)()")).S();
                    var metrics=log.Split('\n').Where(line=>line.StartsWith("SPRITE ",StringComparison.Ordinal)).Select(line=>Parse(line[7..])).ToArray();
                    That(metrics.Length==2,"Two runtime Sprite measurements expected: "+log);
                    foreach(var item in metrics){
                        double ppu=item["pixelsPerUnit"].D();
                        bool first=ppu==12.5;
                        That((first||ppu==100)&&item["unitWidth"].D()==12/ppu&&item["unitHeight"].D()==(first?8:10)/ppu&&
                            Math.Abs(item["pivotUnitsX"].D()-(first?3:9)/ppu)<1e-12&&Math.Abs(item["pivotUnitsY"].D()-(first?2:5)/ppu)<1e-12,"Local Sprite extents/pivot");
                        Console.WriteLine(slot+" native "+item.ToJsonString());
                    }
                    That(metrics.Select(item=>item["pixelsPerUnit"].D()).Distinct().Count()==2,"Density leaked across Sprites");
                    int period=useRig?20:10,center=useRig?40:80;
                    long stopped=long.Parse((await p.Eval(receiptJs+".frame")).S());
                    var checks=new List<object>();
                    // Cover at least two timed loops and one full Rig cycle.
                    for(int i=1;i<=21;i++){
                        await Step("step");
                        long frame=long.Parse((await p.Eval(receiptJs+".frame")).S());
                        That(frame==stopped+i,"Unexpected runtime step");
                        int tick=(int)((frame-1)%period);
                        bool first=tick<(useRig?10:4);
                        int x=center-(first?3:9),y=first?34:35,height=first?8:10;
                        string rgb=first?"15,38,150,255":"35,39,190,255";
                        await p.Wait("runOutput.surfaceCursor.endsWith(':"+frame+"')&&"+Pixel(center,40)+"==="+J(rgb),10);
                        var rgba=(await p.Eval($"Array.from({canvas}.getContext('2d').getImageData({x-1},{y-1},14,{height+2}).data)"))!.AsArray().Select(n=>(byte)n.I()).ToArray();
                        var expected=new List<byte>();
                        for(int dy=-1;dy<=height;dy++)for(int dx=-1;dx<=12;dx++)
                            if(dy<0||dy==height||dx<0||dx==12)expected.AddRange([23,33,43,255]);
                            else expected.AddRange([(byte)((first?12:26)+dx),(byte)((first?32:34)+dy),(byte)(first?150:190),255]);
                        That(rgba.SequenceEqual(expected),"Wrong region or pivot on frame "+frame);
                        checks.Add(new{frame,tick,x,y,height,rgb,rgba=Convert.ToBase64String(rgba)});
                    }
                    File.WriteAllText(Path.Combine(tools.Evidence,"motion-"+slot+".json"),J(new{asset,hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(original)),a,b,saved,prior,stopped,metrics,checks}));
                    await Stop(p,slot,run.Id);
                }
                Same(project.Source,project.Original);
                That(Frames(project.Store).Count==8&&File.ReadAllBytes(atlas).SequenceEqual(original),"Unconfirmed change or edited PNG");
                pass("New Sprite IDs on "+(useRig?"RigMotion native KeyPoses":"independent picture durations")+"; immutable atlas, stable frame IDs, Undo, restart, unconfirmed draft exclusion and full loop of stepped native RunSurface pixels");
            }
            return;
        }
        string red="",blue="",green="";
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await Open(p,"paired");(red,blue,green)=await Prepare(p,"paired",true);
            var build=await Request(host,p,"paired",false,1);await Approve(host,build.Id,build.Review);
            await p.Wait("['completed','failed','cancelled'].includes("+Job("paired",build.Id)+".state)",180);
            That((await p.Eval(Job("paired",build.Id)+".state")).S()=="completed","Native picture Build failed");
            string artifact=await host.Artifact(build.Id);var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
            string output=receipt["report"]!["output"].S();
            var assetRows=Parse(File.ReadAllText(Path.Combine(output,"web-resources.json"))).AsObject();
            That(assetRows.Count==2&&assetRows.ContainsKey("assets/"+red)&&assetRows.ContainsKey("assets/"+blue)&&!File.Exists(Path.Combine(output,"assets",green))&&
                receipt["resourceDigest"].S()==build.Review["resourceDigest"].S(),"Build exposed unrelated resources or different snapshot");
            That(File.ReadAllBytes(Path.Combine(output,"assets",red)).SequenceEqual(File.ReadAllBytes(redPath))&&File.ReadAllBytes(Path.Combine(output,"assets",blue)).SequenceEqual(File.ReadAllBytes(bluePath)),"Built picture bytes differ");
            // Tamper only a separate disposable copy of the independent artifact.
            string damaged=Path.Combine(tools.Root,"tampered-picture-runtime");Directory.CreateDirectory(damaged);
            foreach(string path in Directory.GetFiles(output,"*",SearchOption.AllDirectories))
            {
                string destination=Path.Combine(damaged,Path.GetRelativePath(output,path));Directory.CreateDirectory(Path.GetDirectoryName(destination)!);File.Copy(path,destination);
            }
            File.WriteAllBytes(Path.Combine(damaged,"assets",blue),File.ReadAllBytes(greenPath));
            var denied=await tools.Command(tools.Dotnet,[Path.Combine(damaged,"Confectory.App.dll")],30,useTemp:true);
            That(denied.Code!=0&&!denied.Out.Contains("HOME_FRAME_STARTED",StringComparison.Ordinal),"Tampered independent artifact executed");
            var run=await Request(host,p,"paired",true,1);
            That(run.Review["resourceDigest"].S()==build.Review["resourceDigest"].S(),"Same confirmed snapshot differs between Build and Run");
            await Approve(host,run.Id,run.Review);await Running(p,"paired",run.Id);
            await Pixels(p,"255,0,0,255",true);await Pixels(p,"0,0,255,255",true);
            await p.Click("document.querySelector('#frame-pause')");
            await p.Wait(Job("paired",run.Id)+".frame?.mode==='paused'&&!"+Job("paired",run.Id)+".frame.pending");
            await OpenRender(p,"paired");
            // Regular direct Save changes only the native document journal;
            // the live process owns its earlier detached bytes and revision.
            await p.Fill(Inside("paired",Control("picture-frame-1")),green);
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Save(p,"paired");await p.Wait(Model("paired")+".info.revision===2");
            That((await p.Eval(Job("paired",run.Id)+".revision===1"))!.GetValue<bool>(),"Ordinary Save rebound runtime revision");
            if(host.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(pair.Source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary Save accessed original source/compiler/project DLL");
            }
            // The old image is no longer referenced in the newly confirmed
            // document. Retiring it in the current ledger cannot alter the
            // already approved artifact or live native resource snapshot.
            string remove=J(new{id="paired",revision=3,command=Guid.NewGuid().ToString("N"),operation="remove",resource=blue});
            var removed=await p.Eval("(async()=>{const r=await fetch('/home/resources/layout',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(remove)+"});return r.status})()");
            That(removed.I()==200,"Unlinked resource could not be retired");
            await p.Click("document.querySelector('#frame-resume')");
            await p.Wait(Job("paired",run.Id)+".frame?.mode==='running'");
            await Pixels(p,"0,0,255,255",true);await Pixels(p,"255,0,0,255",true);
            await Stop(p,"paired",run.Id);await Home(p);
            await Open(p,"plain");await Prepare(p,"plain",false);
            var plainRun=await Request(host,p,"plain",true,1);await Approve(host,plainRun.Id,plainRun.Review);await Running(p,"plain",plainRun.Id);
            await p.Wait(Pixel(60)+"==='255,0,0,255'",20);
            await p.Wait(Pixel(60)+"==='0,0,255,255'",20);
            // Image-only native presentation has no separate skeleton viewport.
            That((await p.Eval(Pixel(100)+"==="+Pixel(60)))!.GetValue<bool>(),"Rig-free image-only output differs");
            await Stop(p,"plain",plainRun.Id);await Home(p);
        }
        Same(pair.Source,pair.Original);Same(plain.Source,plain.Original);
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await Open(p,"paired");await p.Wait(Model("paired")+".info.revision===2");
            var run=await Request(host,p,"paired",true,2,4);await Approve(host,run.Id,run.Review);await Running(p,"paired",run.Id);
            await Pixels(p,"0,255,0,255",true);
            await p.Wait(Pixel()+"==='0,255,0,255'&&"+Pixel(10,10)+"==='11,144,21,255'",20);
            await Pixels(p,"255,0,0,255",true);await Stop(p,"paired",run.Id);
        }
        That(Frames(pair.Store).Count==2&&Frames(plain.Store).Count==1,"Runtime wrote additional project revisions");
        Same(pair.Source,pair.Original);Same(plain.Source,plain.Original);
        pass("actual independent native RenderAuthoring raster + WebUI approved resource lookup + RunSurface picture/KeyPose frame pixels, Rig-free runtime, exact Build asset subset and tamper refusal, Save/restart run revision isolation");
    }
}
