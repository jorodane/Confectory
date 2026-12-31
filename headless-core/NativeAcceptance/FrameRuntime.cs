using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task FrameRuntimeFixture(string source,string a,string b)
    {
        string sample=Path.Combine(tools.Repo,"examples","button-game");
        Directory.CreateDirectory(source);
        foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
        foreach(string pack in new[]{"frame-control","base-ui","ui-navigation","runtime-base","realtime-update","window","render-input","web-ui","browser-host","host-loop"})
        {
            string destination=Path.Combine(source,"runtime",pack);Directory.CreateDirectory(destination);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",pack)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(path)),File.ReadAllBytes(path));
        }
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",name),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",name)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../packs/","runtime/",StringComparison.Ordinal)
            .Replace("../../targets/dotnet/","target/",StringComparison.Ordinal).Replace(" target android Confectory.Build.DotNet::Portable;","",StringComparison.Ordinal));
        Append(source,"project.cproj","element EditorSchema schema \"editor-schema.celem\"; element EditorData object \"editor-data.celem\"; always Example.ButtonGame::EditorData;");
        Write(source,"editor-schema.celem","schema Example.ButtonGame::EditorSchema { field Count single general int; }");
        Write(source,"editor-data.celem","object Example.ButtonGame::EditorData { use schema Example.ButtonGame::EditorSchema; data Count = 7; }");
        // Exact original sample and pack logic, only unique test windows
        // and independent project editing fixture added.
        Write(source,"main.csbody",File.ReadAllText(Path.Combine(sample,"main.csbody")).Replace("Confectory Button Game A",a,StringComparison.Ordinal).Replace("Confectory Button Game B",b,StringComparison.Ordinal));
        await Task.CompletedTask;
    }
    public async Task FrameRuntime()
    {
        string source=Path.Combine(tools.Root,"frame-runtime"),store=source+"-store",config=source+"-home.json";
        string suffix=Guid.NewGuid().ToString("N")[..12],a="Confectory Native Frame A "+suffix,b="Confectory Native Frame B "+suffix;
        string target=OperatingSystem.IsLinux()?"linux":"windows",data="Example.ButtonGame::EditorData";
        await FrameRuntimeFixture(source,a,b);var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="frame",label="Native desktop runtime",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        await using var native=await NativeFrameDisplay.Start(tools);
        var environment=new Dictionary<string,string>{{"CONFECTORY_BUTTON_GAME_GUI","1"},{"CONFECTORY_BUTTON_GAME_TRACE","1"},{"CONFECTORY_BUTTON_GAME_TRACE_FRAME","1"},{"CONFECTORY_UI",""}};
        if(OperatingSystem.IsLinux()){environment["DISPLAY"]=Environment.GetEnvironmentVariable("DISPLAY")!;environment["XAUTHORITY"]=Environment.GetEnvironmentVariable("XAUTHORITY")!;}
        await using var host=await StartHome(config,environment:environment);
        await using var p=await browser.NewPage("about:blank");
        await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=frame]')");
        await p.Wait("editors.get('frame')?.ready===true");
        string Inside(string expression)=>"document.querySelector('iframe[data-project=frame]').contentWindow.eval("+J(expression)+")";
        await p.Fill("document.querySelector('#run-target')",target);
        // Explicit Build on the same opt-in slot must not launch a runtime
        // or allocate a frame owner/permission. Its artifact is real.
        await p.Click("document.querySelector('#build')");
        await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='build'&&j.state==='awaiting-approval')",120);
        string buildId=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='build'&&j.state==='awaiting-approval').id")).S();
        var buildReview=await host.Review(buildId);
        That(!buildReview["frameRuntime"]!.GetValue<bool>()&&!buildReview["execute"]!.GetValue<bool>()&&buildReview["target"].S()==target,"Build was coupled to native Run");
        await host.Command("approve "+buildId+" "+buildReview["approval"].S());
        await p.Wait("editors.get(selected).jobs.find(j=>j.id==="+J(buildId)+").state==='completed'",180);
        await native.Closed(a);await native.Closed(b);
        var buildReceipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(buildId),"reconstruction-receipt.json")));
        That(!buildReceipt["executed"]!.GetValue<bool>()&&buildReceipt["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.FrameControl"),"Explicit Build artifact was not native pack closure");
        async Task<string> Prepare(int revision)
        {
            await p.Click("document.querySelector('#run')");
            await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='frame'&&j.state==='awaiting-approval')",120);
            string id=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='frame'&&j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);
            That(review["frameRuntime"]!.GetValue<bool>()&&review["revision"].I()==revision&&review["target"].S()==target,"Exact native frame approval missing");
            That((await p.Eval("(async()=>{const r=await fetch('/home/frame',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",operation:'pause',epoch:null,sequence:0,ack:0})});return r.status})()")).I()==409,"Frame control before approval");
            await host.Command("approve "+id+" "+review["approval"].S());return id;
        }
        await p.Eval("""
            (()=>{window.frameEvidence=[];const original=window.fetch;window.fetch=async function(path,options){
              if(path!=='/home/frame')return original(path,options);
              const req=JSON.parse(options.body||'{}'),row={operation:req.operation,sequence:req.sequence,ack:req.ack,start:performance.now()};
              frameEvidence.push(row);if(frameEvidence.length>16)frameEvidence.shift();
              if(window.frameStaleNext&&req.operation==='resume'){window.frameStaleNext=false;options={...options,body:JSON.stringify({...req,sequence:0,ack:0})};row.staleTest=true;}
              try{const response=await original(path,options);row.status=response.status;
                const r=await response.clone().json().catch(()=>null);if(r)row.reply={sequence:r.sequence,ack:r.ack,mode:r.mode,connected:r.connected,pending:r.pending,outcome:r.outcome,reason:r.reason,error:r.error};return response
              }catch(e){row.error=e.message;throw e}
            }})()
            """);
        string id=await Prepare(0);
        string Job()=>"editors.get('frame').jobs.find(j=>j.id==="+J(id)+")";
        string Receipt()=>Job()+".frame";
        async Task Ready()
        {
            await p.Wait("['running','failed','cancelled'].includes("+Job()+".state)",180);
            That((await p.Eval(Job()+".state")).S()=="running","Actual native desktop Run failed: "+(await p.Eval(Job()+".message")).S());
            await p.Wait(Receipt()+"?.connected&&BigInt("+Receipt()+".frame)>0n",60);
            await p.Wait("!document.querySelector('#frame-controls').hidden");
        }
        await Ready();
        await p.Wait("runOutput&&document.querySelector('#run-surface-status').textContent==='no-frame'&&document.querySelector('#run-audio-status').textContent==='no-audio'");
        That((await p.Eval("document.querySelector('#run-surface').hidden&&runOutput.context===null&&document.querySelector('#run-audio-toggle').disabled"))!.GetValue<bool>(),"Unattached output was simulated");
        int pid=await host.FrameProcess(id);nint wa=await native.Window(a,pid),wb=await native.Window(b,pid);
        await native.Paint(wa,0x28465D);await native.Paint(wb,0x28465D);
        async Task<string> Log()=> (await p.Eval("(async()=>{const r=await request('/home/log?job='+encodeURIComponent("+J(id)+"));return r.output||''})()")).S();
        async Task<JsonNode> Actual(string prefix,Func<JsonNode,bool> predicate)
        {
            for(int i=0;i<100;i++)
            {
                foreach(string line in (await Log()).Split('\n').Reverse())
                    if(line.StartsWith(prefix,StringComparison.Ordinal))
                    {
                        JsonNode row;try{row=Parse(line[prefix.Length..]);}catch(System.Text.Json.JsonException){continue;}
                        if(predicate(row))return row;
                    }
                await Task.Delay(50);
            }
            throw new InvalidOperationException("Expected actual runtime telemetry was not observed: "+prefix);
        }
        Task<JsonNode> Score(int view,long score,long after=0)=>Actual("BUTTON_GAME_UI ",row=>row["view"].I()==view&&row["score"]!.GetValue<long>()==score&&row["frames"]!.GetValue<long>()>=after);
        native.Mouse(wa,true);await native.Paint(wa,0x1A3447);native.Mouse(wa,false);
        var clicked=await Score(0,1);await Score(1,0,clicked["frames"]!.GetValue<long>());
        async Task Control(string op,string mode)
        {
            string old=(await p.Eval(Receipt()+".frame")).S();int before=(await p.Eval(Receipt()+".ack")).I();
            await p.Click("document.querySelector('#frame-"+op+"')");
            try{await p.Wait(Receipt()+".connected&&!"+Receipt()+".pending&&"+Receipt()+".ack==="+(before+1)+"&&"+Receipt()+".mode==="+J(mode));}
            catch(TimeoutException error)
            {
                var evidence=await p.Eval("({receipt:"+Receipt()+",calls:frameEvidence,frameStatus:document.querySelector('#frame-status').textContent})");
                throw new InvalidOperationException("Actual frame command receipt after "+op+": "+evidence,error);
            }
            if(op=="step")That(long.Parse((await p.Eval(Receipt()+".frame")).S())==long.Parse(old)+1,"Step was not one completed frame");
        }
        await Control("pause","paused");
        string paused=(await p.Eval(Receipt()+".frame")).S();
        await Task.Delay(1100);That((await p.Eval(Receipt()+".frame")).S()==paused,"Paused runtime advanced");
        // Native input pump remains alive but no paused simulation input.
        native.Mouse(wb,true);native.Mouse(wb,false);await Task.Delay(250);
        await Control("step","paused");
        string stepped=(await p.Eval(Receipt()+".frame")).S();
        await Actual("BUTTON_GAME_FRAME ",row=>row["frame"].S()==stepped&&row["drawnViews"].I()==2);
        await Task.Delay(1000);That((await p.Eval(Receipt()+".frame")).S()==stepped,"Step resumed ordinary frames");
        var stale=await p.Eval("(async()=>{const r=await fetch('/home/frame',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",operation:'step',epoch:"+Receipt()+".epoch,sequence:0,ack:0})});return r.status})()");
        That(stale.I()==409,"Stale frame command accepted");
        var denied=await p.Eval("(async()=>{const r=await fetch('/home/frame',{method:'POST',headers:{Authorization:'Bearer '+"+Inside("token")+",'Content-Type':'application/json'},body:JSON.stringify({job:"+J(id)+",operation:'resume',epoch:"+Receipt()+".epoch,sequence:"+Receipt()+".sequence,ack:"+Receipt()+".ack})});return r.status})()");
        That(denied.I()==401,"Project writer obtained host runtime control");
        // Ordinary persisted property changes while the exact native
        // artifact and paused frame owner remain unchanged.
        await p.Eval(Inside("openObject("+J(data)+")"));await p.Wait(Inside("windows.has("+J(data)+")"));
        long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await p.Fill(Inside(Page.State(data,"Count")+".input"),"17");await p.Click(Inside(Page.State(data,"Count")+".save"));
        await p.Wait(Inside(Page.State(data,"Count")+".saved.value===17"));await p.Wait("editors.get('frame').info.revision===1");
        That((await p.Eval(Job()+".revision===0&&"+Receipt()+".frame==="+J(stepped)))!.GetValue<bool>(),"Save rebound native runtime");
        if(host.Trace is { } trace)
        {
            string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary Save accessed compiler, source or project DLL");
        }
        // Exercise a stale observation at the real Resume button, not just
        // the HTTP endpoint. Rejection must remain visible across status
        // polling; no second command is sent before another explicit click.
        int resumeBasis=(await p.Eval(Receipt()+".ack")).I();
        await p.Eval("window.frameStaleNext=true");
        await p.Click("document.querySelector('#frame-resume')");
        await p.Wait("frameEvidence.some(row=>row.staleTest&&row.status===409)&&!editors.get('frame').frameSending&&document.querySelector('#frame-status').textContent.includes('Stale frame observation')");
        await Task.Delay(1000);
        That((await p.Eval(Receipt()+".ack==="+resumeBasis+"&&"+Receipt()+".mode==='paused'&&frameEvidence.filter(row=>row.operation==='resume'&&!row.staleTest&&row.status!==401).length===0&&document.querySelector('#frame-status').textContent.includes('Stale frame observation')"))!.GetValue<bool>(),"Rejected Resume was hidden/replayed");
        await Control("resume","running");
        await Score(1,0,long.Parse(stepped));
        native.Mouse(wb,true);await native.Paint(wb,0x1A3447);native.Mouse(wb,false);var clickedB=await Score(1,1,long.Parse(stepped));await Score(0,1,clickedB["frames"]!.GetValue<long>());
        await p.Click("document.querySelector('#frame-disconnect')");await p.Wait("!"+Receipt()+".connected");
        await Task.Delay(2600);await p.Click("document.querySelector('#frame-reconnect')");await p.Wait(Receipt()+".connected&&"+Receipt()+".mode==='paused'");
        await Control("step","paused");string one=(await p.Eval(Receipt()+".frame")).S();
        await Actual("BUTTON_GAME_FRAME ",row=>row["frame"].S()==one&&row["drawnViews"].I()==2);
        native.Close(wa);await native.Closed(a);
        await Control("step","paused");string single=(await p.Eval(Receipt()+".frame")).S();
        await Actual("BUTTON_GAME_FRAME ",row=>row["frame"].S()==single&&row["drawnViews"].I()==1);
        native.Close(wb);await native.Closed(b);await p.Wait(Job()+".state==='completed'",120);
        That((await Log()).Contains("control/owner/native cleanup complete",StringComparison.Ordinal),"Native graceful cleanup not observed");
        string artifact=await host.Artifact(id);
        var confirm=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
        That(confirm["revision"].I()==0&&confirm["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.RenderInput")&&
            confirm["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.BaseUI")&&confirm["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.FrameControl"),"Native executable closure changed");
        string oldId=id;id=await Prepare(1);await Ready();pid=await host.FrameProcess(id);await native.Window(a,pid);await native.Window(b,pid);
        var old=await p.Eval("(async()=>{const r=await fetch('/home/frame',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify({job:"+J(oldId)+",operation:'pause',epoch:null,sequence:0,ack:0})});return r.status})()");
        That(old.I()==409,"Old native job regained control");
        await p.Click("document.querySelector('#stop')");await p.Wait(Job()+".state==='cancelled'",120);await native.Closed(a);await native.Closed(b);
        That(Frames(store).Count==1&&host.Results==2,"Frame control wrote project data or stopped run claimed success");
        Same(source,original);
        pass("actual approved native FrameControl/RenderInput/BaseUI desktop Build/Run, rendered button and independent native input, real Pause/Step/Resume and lease reconnect, revision-isolated Save, graceful native window close and owned Stop");
    }
}
