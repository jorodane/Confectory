using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task RunOutput()
    {
        string source=Path.Combine(tools.Root,"run-output"),store=source+"-store",config=source+"-home.json";
        string sample=Path.Combine(tools.Repo,"examples","audio-output");
        Directory.CreateDirectory(source);
        foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
        foreach(string pack in new[]{"frame-control","run-surface","run-audio"})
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
        const string data="Example.AudioOutput::EditorData";
        Append(source,"project.cproj","element EditorSchema schema \"editor-schema.celem\"; element EditorData object \"editor-data.celem\"; always Example.AudioOutput::EditorData;");
        Write(source,"editor-schema.celem","schema Example.AudioOutput::EditorSchema { field Count single general int; }");
        Write(source,"editor-data.celem","object Example.AudioOutput::EditorData { use schema Example.AudioOutput::EditorSchema; data Count = 7; }");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="output",label="Native software/audio output",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage("about:blank");
        await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'&&typeof syncRunOutput==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=output]')");
        await p.Wait("editors.get('output')?.ready===true");
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
        await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='frame'&&j.state==='awaiting-approval')",120);
        string id=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='frame'&&j.state==='awaiting-approval').id")).S();
        string Job()=>"editors.get('output').jobs.find(j=>j.id==="+J(id)+")";
        string Receipt()=>Job()+".frame";
        var review=await host.Review(id);
        That(review["frameRuntime"]!.GetValue<bool>()&&review["revision"].I()==0,"Native output approval missing");
        var refused=await p.Eval("(async()=>{const r=await fetch('/home/surface?job="+id+"&epoch=invalid',{headers:{Authorization:'Bearer '+homeToken}});return r.status})()");
        That(refused.I()==409,"Output available before approval");
        await host.Command("approve "+id+" "+review["approval"].S());
        await p.Wait("['running','failed','cancelled'].includes("+Job()+".state)",180);
        That((await p.Eval(Job()+".state")).S()=="running","Actual output run failed: "+(await p.Eval(Job()+".message")).S());
        await p.Wait(Receipt()+"?.connected&&runOutput?.surfaceCursor&&runOutput.audioAvailable&&document.querySelector('#run-surface').width===64",60);
        const string canvas="document.querySelector('#run-surface')";
        That((await p.Eval(canvas+".height===36&&"+canvas+".getContext('2d').getImageData(17,12,1,1).data.slice(1).join(',')==='68,84,255'"))!.GetValue<bool>(),"Actual pack RGBA pixels differ");
        That((await p.Eval("runOutput.context===null&&runOutput.samplesScheduled===0"))!.GetValue<bool>(),"Audio activated without a gesture");
        // Observe actual WebAudio buffer and original start; do not replace playback.
        await p.Eval("window.startedAudio=[];const oldAudioStart=AudioBufferSourceNode.prototype.start;AudioBufferSourceNode.prototype.start=function(...args){const b=this.buffer,d=b.getChannelData(0);window.startedAudio.push({rate:b.sampleRate,length:b.length,min:Math.min(...d),max:Math.max(...d)});return oldAudioStart.apply(this,args)}");
        await p.PointerClick("document.querySelector('#run-audio-toggle')");
        await p.Wait("runOutput?.context?.state==='running'&&runOutput.samplesScheduled>1600&&window.startedAudio.length>1",30);
        That((await p.Eval("window.startedAudio.every(b=>b.rate===16000&&b.length>0&&b.length<=1600&&b.min>=-.25&&b.max<=.25)&&window.startedAudio.some(b=>b.min<-.2&&b.max>.2)"))!.GetValue<bool>(),"Actual native PCM sine samples not scheduled");
        async Task Control(string operation,string mode)
        {
            int before=(await p.Eval(Receipt()+".ack")).I();
            await p.Click("document.querySelector('#frame-"+operation+"')");
            await p.Wait(Receipt()+".connected&&!"+Receipt()+".pending&&"+Receipt()+".ack==="+(before+1)+"&&"+Receipt()+".mode==="+J(mode));
        }
        await Control("pause","paused");await Task.Delay(600);
        string paused=(await p.Eval(Receipt()+".frame")).S(),cursor=(await p.Eval("runOutput.surfaceCursor")).S();
        int scheduled=(await p.Eval("runOutput.samplesScheduled")).I();
        await Task.Delay(600);
        That((await p.Eval("runOutput.surfaceCursor==="+J(cursor)+"&&runOutput.samplesScheduled==="+scheduled))!.GetValue<bool>(),"Paused output replayed or advanced");
        await Control("step","paused");
        await p.Wait("runOutput.surfaceCursor!=="+J(cursor)+"&&runOutput.samplesScheduled>"+scheduled);
        That(long.Parse((await p.Eval(Receipt()+".frame")).S())==long.Parse(paused)+1,"Step did not produce one actual frame");
        string epoch=(await p.Eval(Receipt()+".epoch")).S();
        string Inside(string expression)=>"document.querySelector('iframe[data-project=output]').contentWindow.eval("+J(expression)+")";
        That((await p.Eval("(async()=>{const r=await fetch('/home/audio?job="+id+"&epoch="+epoch+"',{headers:{Authorization:'Bearer '+"+Inside("token")+"}});return r.status})()")).I()==401,"Project writer obtained output");
        That((await p.Eval("(async()=>{const r=await fetch('/home/surface?job="+id+"&epoch=invalid',{headers:{Authorization:'Bearer '+homeToken}});return (await r.json()).available})()"))!.GetValue<bool>()==false,"Foreign frame epoch accepted");
        await p.Eval(Inside("openObject("+J(data)+")"));await p.Wait(Inside("windows.has("+J(data)+")"));
        long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await p.Fill(Inside(Page.State(data,"Count")+".input"),"17");await p.Click(Inside(Page.State(data,"Count")+".save"));
        await p.Wait(Inside(Page.State(data,"Count")+".saved.value===17"));await p.Wait("editors.get('output').info.revision===1");
        That((await p.Eval(Job()+".revision===0"))!.GetValue<bool>(),"Save rebound output runtime");
        if(host.Trace is { } trace)
        {
            string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary Save accessed compiler, original source or project DLL");
        }
        await p.Click("document.querySelector('#run-output-toggle')");await p.Wait("runOutput===null&&"+canvas+".hidden&&"+canvas+".width===0");
        await p.Click("document.querySelector('#run-output-toggle')");await p.Wait("runOutput?.surfaceCursor&&runOutput.audioAvailable");
        That((await p.Eval("runOutput.context===null&&runOutput.samplesScheduled===0"))!.GetValue<bool>(),"Hidden audio replayed");
        await Control("resume","running");
        await p.Click("document.querySelector('#home-button')");await p.Wait("runOutput===null&&"+canvas+".hidden");
        await p.Click("document.querySelector('#project-list [data-open-project=output]')");await p.Wait("runOutput?.surfaceCursor&&runOutput.audioAvailable");
        That((await p.Eval("runOutput.context===null"))!.GetValue<bool>(),"Project navigation silently enabled audio");
        await p.Click("document.querySelector('#stop')");await p.Wait("runOutput===null&&"+canvas+".hidden");await p.Wait(Job()+".state==='cancelled'",120);
        string oldId=id;
        await p.Click("document.querySelector('#run')");
        await p.Wait("editors.get(selected).jobs.some(j=>j.kind==='frame'&&j.state==='awaiting-approval')",120);
        id=(await p.Eval("editors.get(selected).jobs.find(j=>j.kind==='frame'&&j.state==='awaiting-approval').id")).S();
        review=await host.Review(id);That(review["revision"].I()==1,"New Run did not use confirmed revision");
        await host.Command("approve "+id+" "+review["approval"].S());
        await p.Wait(Receipt()+"?.connected&&runOutput?.job==="+J(id)+"&&runOutput.surfaceCursor&&runOutput.audioAvailable",180);
        That((await p.Eval("runOutput.epoch!=="+J(epoch)+"&&runOutput.context===null&&runOutput.samplesScheduled===0"))!.GetValue<bool>(),"New runtime inherited old output");
        That((await p.Eval("(async()=>{const r=await fetch('/home/surface?job="+oldId+"&epoch="+epoch+"',{headers:{Authorization:'Bearer '+homeToken}});return r.status})()")).I()==409,"Ended runtime retained an output capability");
        await p.Click("document.querySelector('#stop')");await p.Wait(Job()+".state==='cancelled'",120);
        That(Frames(store).Count==1,"Output wrote extra project deltas");Same(source,original);
        pass("actual native RunSurface RGBA canvas and RunAudio PCM WebAudio buffer, explicit audio gesture/baseline, Pause/Step/Resume, owner/epoch refusal, hidden/navigation/Stop teardown, revision-isolated Save (physical audibility not asserted)");
    }
}
