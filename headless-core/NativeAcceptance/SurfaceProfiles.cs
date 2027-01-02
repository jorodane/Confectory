using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task SurfaceProfiles()=>SurfaceProfilesCore(false);
    public Task SurfaceProfilesLarge()=>SurfaceProfilesCore(true);
    async Task SurfaceProfilesCore(bool large)
    {
        var profiles=new[]{
            (Name:"resizable-output",Axis:640,Pixels:262144,Width:640,Height:400),
            (Name:"hd-output",Axis:1280,Pixels:921600,Width:1280,Height:720),
            (Name:"fhd-output",Axis:1920,Pixels:2073600,Width:1920,Height:1080),
            (Name:"qhd-output",Axis:2560,Pixels:3686400,Width:2560,Height:1440),
            (Name:"4k-output",Axis:4096,Pixels:8847360,Width:4096,Height:2160),
            (Name:"custom-axis-output",Axis:8192,Pixels:8847360,Width:8192,Height:1080)
        }.Where(profile=>(profile.Axis>=4096)==large).ToArray();
        string config=Path.Combine(tools.Root,"surface-profiles-home.json");
        var projects=new List<object>();
        var snapshots=new Dictionary<string,Dictionary<string,string>>();
        foreach(var profile in profiles)
        {
            string sample=Path.Combine(tools.Repo,"examples",profile.Name),
                source=Path.Combine(tools.Root,profile.Name),store=source+"-store";
            Directory.CreateDirectory(source);
            foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
                HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
            foreach(string pack in new[]{"frame-control","run-surface"})
            {
                string destination=Path.Combine(source,"runtime",pack);Directory.CreateDirectory(destination);
                foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",pack)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                    HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(path)),File.ReadAllBytes(path));
            }
            Directory.CreateDirectory(Path.Combine(source,"target"));
            foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})
                HostTools.WriteFixture(Path.Combine(source,"target",name),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",name)));
            Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../packs/","runtime/",StringComparison.Ordinal)
                .Replace("../../targets/dotnet/","target/",StringComparison.Ordinal));
            snapshots[profile.Name]=Snapshot(source);
            var(approval,_)=await tools.Inspect(source,store);
            projects.Add(new{id="profile-"+profile.Name,label=profile.Name,root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true});
        }
        File.WriteAllText(config,J(new{projects}));
        // Like the existing 4K/custom profile run, observe real native
        // output without syscall tracing. The original bounded 300ms
        // pipe/validation deadline must not be changed to accommodate
        // the observer; this section makes no syscall-trace assertion.
        // Ordinary Save/source/compiler trace coverage remains in the
        // dedicated run-output, frame-runtime and editing scenarios.
        await using var host=await StartHome(config,traceLinux:false);
        await using var p=await browser.NewPage("about:blank");
        await p.Navigate(host.Url);
        await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'&&typeof syncRunOutput==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        foreach(var profile in profiles)
        {
            string project="profile-"+profile.Name;
            await p.Click("document.querySelector('#project-list [data-open-project="+project+"]')");
            await p.Wait("editors.get("+J(project)+")?.ready===true");
            await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
            await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='frame'&&j.state==='awaiting-approval')",120);
            string id=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='frame'&&j.state==='awaiting-approval').id")).S();
            string job="editors.get("+J(project)+").jobs.find(j=>j.id==="+J(id)+")",receipt=job+".frame";
            var review=await host.Review(id);await host.Command("approve "+id+" "+review["approval"].S());
            await p.Wait(receipt+"?.connected&&runOutput?.resize?.max==="+profile.Axis+"&&runOutput?.resize?.maxPixels==="+profile.Pixels+"&&runOutput.surfaceCursor",180);
            const string canvas="document.querySelector('#run-surface')";
            That((await p.Eval(canvas+".width===64&&"+canvas+".height===36"))!.GetValue<bool>(),project+" initial native size differs");
            async Task Control(string operation,string mode)
            {
                int before=(await p.Eval(receipt+".ack")).I();
                await p.Click("document.querySelector('#frame-"+operation+"')");
                await p.Wait(receipt+".connected&&!"+receipt+".pending&&"+receipt+".ack==="+(before+1)+"&&"+receipt+".mode==="+J(mode),30);
            }
            await Control("pause","paused");string paused=(await p.Eval(receipt+".frame")).S();
            string epoch=(await p.Eval(receipt+".epoch")).S(),publisher=(await p.Eval("runOutput.resize.publisher")).S();
            string command=Guid.NewGuid().ToString("N");
            string Body(int sequence,int width,int height)=>J(new{job=id,epoch,publisher,command,sequence,width,height});
            string post="(async()=>{const r=await fetch('/home/surface/resize',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:";
            var invalid=await p.Eval(post+J(Body(0,profile.Axis+1,240))+"});return r.status})()");
            That(invalid.I()==400,project+" native size cap bypassed");
            string writer="document.querySelector('iframe[data-project="+project+"]').contentWindow.eval('token')";
            var unauthorized=await p.Eval(post.Replace("homeToken",writer,StringComparison.Ordinal)+J(Body(0,profile.Width,profile.Height))+"});return r.status})()");
            That(unauthorized.I()==401,project+" project writer got native size control");
            await p.Click("document.querySelector('[data-run-developer]')");
            await p.Fill("document.querySelector('[data-run-resolution]')","custom");await p.Fill("document.querySelector('#run-width')",profile.Width.ToString());await p.Fill("document.querySelector('#run-height')",profile.Height.ToString());
            await p.Click("document.querySelector('#run-resize')");
            await p.Wait("runOutput?.resize?.sequence===1&&runOutput.resize.ack===0",30);
            That((await p.Eval(canvas+".width===64&&"+canvas+".height===36&&"+receipt+".frame==="+J(paused)))!.GetValue<bool>(),project+" pending resize claimed applied");
            var stale=await p.Eval(post+J(Body(0,profile.Width,profile.Height))+"});return r.status})()");
            That(stale.I()==409,project+" stale resize accepted");
            await Control("step","paused");
            int parts=(profile.Width*profile.Height*4+786431)/786432;
            if(profile.Width*profile.Height*4<=1048576)parts=1;
            try{await p.Wait("runOutput?.resize?.ack===1&&"+canvas+".width==="+profile.Width+"&&"+canvas+".height==="+profile.Height+"&&runOutput.displayedParts==="+parts,90);}
            catch(TimeoutException)
            {
                var diagnostic=await p.Eval("({status:document.querySelector('#run-surface-status').textContent,resize:runOutput?.resize,frame:"+receipt+",width:"+canvas+".width,height:"+canvas+".height,parts:runOutput?.displayedParts})");
                throw new InvalidOperationException("Native output not displayed: "+diagnostic?.ToJsonString());
            }
            That(long.Parse((await p.Eval(receipt+".frame")).S())==long.Parse(paused)+1,project+" resize advanced an extra frame");
            int x=profile.Width-1,y=profile.Height-1;
            string expected=$"{(x*4)%256},{(y*7)%256},255";
            That((await p.Eval(canvas+".getContext('2d').getImageData("+x+","+y+",1,1).data.slice(1).join(',')==="+J(expected)))!.GetValue<bool>(),project+" far native RGBA pixel differs");
            string cursor=(await p.Eval("runOutput.surfaceCursor")).S();
            if(parts>1)
            {
                var wrong=await p.Eval("(async()=>{const r=await fetch('/home/surface?job="+id+"&epoch="+epoch+"&cursor=slice:"+new string('0',32)+":1',{headers:{Authorization:'Bearer '+homeToken}});return (await r.json()).available})()");
                That(wrong?.GetValue<bool>()==false,project+" foreign transfer accepted");
            }
            await Task.Delay(500);
            That((await p.Eval("runOutput.surfaceCursor==="+J(cursor)+"&&"+receipt+".mode==='paused'"))!.GetValue<bool>(),project+" output advanced without Step");
            await p.Click("document.querySelector('#run-output-toggle')");await p.Wait("runOutput===null&&"+canvas+".width===0");
            await p.Click("document.querySelector('#run-output-toggle')");await p.Wait("runOutput?.surfaceCursor==="+J(cursor)+"&&"+canvas+".width==="+profile.Width,90);
            await p.Click("document.querySelector('#stop')");await p.Wait(job+".state==='cancelled'",120);
            That(Frames(Path.Combine(tools.Root,profile.Name)+"-store").Count==0,project+" output touched project journal");
            Same(Path.Combine(tools.Root,profile.Name),snapshots[profile.Name]);
            await p.Click("document.querySelector('#home-button')");await p.Wait("!document.querySelector('#catalog').hidden");
            pass(project+": native exact profile resize/ack and one Step, "+profile.Width+"x"+profile.Height+" verified canvas ("+parts+" part(s)), stale/cap refusal, hide/reobserve and owned Stop");
        }
    }
}
