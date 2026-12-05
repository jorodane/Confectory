using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigPictureRuntime()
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
