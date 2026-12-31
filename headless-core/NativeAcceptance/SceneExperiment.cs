using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task SceneExperiment()
    {
        string source=Path.Combine(tools.Root,"scene-experiment"),store=source+"-store",config=source+"-home.json",exports=source+"-exports";
        string sample=Path.Combine(tools.Repo,"examples","physics-lab","experiment");Directory.CreateDirectory(source);Directory.CreateDirectory(exports);
        foreach(string file in Directory.GetFiles(sample).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(file)),File.ReadAllBytes(file));
        foreach(string folder in new[]{"physics-2d","runtime-base","frame-control","run-surface"})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
        }
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal));
        // B has an independent declared schema pack. The Planner may
        // omit that pack when the experiment selects only A, but retains
        // it when B is selected. No string/source-reference guessing.
        string optional=Path.Combine(source,"packs","scene-optional");Directory.CreateDirectory(optional);
        Write(optional,"pack.cpack","pack Example.SceneOptional version \"0.1.0\" { standalone false; element Scene schema \"Scene.celem\"; }");
        Write(optional,"Scene.celem",File.ReadAllText(Path.Combine(source,"Scene.celem")).Replace("Example.PhysicsExperiment::Scene","Example.SceneOptional::Scene",StringComparison.Ordinal));
        Write(source,"CaseB.celem",File.ReadAllText(Path.Combine(source,"CaseB.celem")).Replace("Example.PhysicsExperiment::Scene","Example.SceneOptional::Scene",StringComparison.Ordinal));
        var manifest=File.ReadAllText(Path.Combine(source,"project.cproj"));
        Write(source,"project.cproj",manifest.Insert(manifest.LastIndexOf('}'),"registry Example.SceneOptional \"packs/scene-optional/pack.cpack\"; dependency Example.SceneOptional version \"0.1.0\";\n"));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        const string a="Example.PhysicsExperiment::CaseA",b="Example.PhysicsExperiment::CaseB",model="editors.get('scene')";
        var experiment=new{objects=new[]{a,b},fields=new[]{"Gravity","InitialX","InitialY","Radius","Restitution"},xField="InitialX",yField="InitialY",minX=.6,maxX=5.4,minY=1,maxY=3,keys=new[]{"ArrowLeft","ArrowRight"},collectDependencies=true};
        File.WriteAllText(config,J(new{projects=new[]{new{id="scene",label="Scene experiment",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,runtimeExportRoot=exports,experiment}}}));
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string F(string c,string name)=>"document.querySelector('#scene-case-"+c+" [data-scene-field="+name+"]')";
        string target=OperatingSystem.IsLinux()?"linux":"windows",package="";
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url))
        {
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=scene]')");await p.Wait(model+"?.ready===true");
            await p.Fill(E("run-target"),target);await p.Click(E("scene-experiment-toggle"));
            await p.Wait(model+".scenePlan?.revision===0&&document.querySelector('#scene-case-a')!==null");
            await p.PointerClick(E("scene-preview-a"));await p.Wait("Number("+F("a","InitialY")+".value)<2.2");
            // Both independent placements use the same selected confirmed
            // object. No project field/draft is written.
            await p.Fill(F("a","InitialX"),"2");await p.Fill(F("a","InitialY"),"2.5");
            await p.Fill(E("scene-object-b"),a);await p.Fill(F("b","InitialX"),"4");await p.Fill(F("b","InitialY"),"2.5");
            await p.Fill(E("scene-experiment-ticks"),"320");
            await p.Fill(E("scene-input-tick"),"20");await p.Fill(E("scene-input-key"),"ArrowRight");await p.Click(E("scene-input-add"));
            await p.Fill(E("scene-input-tick"),"40");await p.Fill(E("scene-input-key"),"ArrowLeft");await p.Click(E("scene-input-add"));
            That(Frames(store).Count==0&&host.Results==0,"Local scene placement saved or executed");
            async Task<(string Id,JsonNode Review)> Request(string action)
            {
                await p.Click(E(action));
                await p.Wait(model+".jobs.some(j=>j.sceneExperiment&&j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.sceneExperiment&&j.state==='awaiting-approval').id")).S();
                return(id,await host.Review(id));
            }
            var run=await Request("scene-experiment-run");var scene=run.Review["scene"]!;
            That(scene["a"]!["objectId"].S()==a&&scene["b"]!["objectId"].S()==a&&scene["a"]!["values"]!["InitialX"].S()=="2"&&scene["b"]!["values"]!["InitialX"].S()=="4"&&scene["inputs"]!.AsArray().Count==2,"Exact local scene or shared input not approved");
            var invalid=scene.DeepClone();invalid["inputs"]![0]!["key"]="InvalidInput";
            string payload=J(new{id="scene",revision=0,target,execute=true,scene=invalid});
            var rejected=await p.Eval("(async()=> (await fetch('/home/run',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(payload)+"})).status)()");
            That(rejected.I()>=400&&rejected.I()<500,"Unapproved logical key accepted");
            await host.Command("approve "+run.Id+" "+run.Review["approval"].S());
            string Job(string id)=>model+".jobs.find(j=>j.id==="+J(id)+")";
            string job=Job(run.Id);
            await p.Wait("['running','failed','completed'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="running","Scene runtime failed: "+(await p.Eval(job+".message")).S());
            await p.Wait(job+".frame?.connected&&runOutput?.job==="+J(run.Id)+"&&runOutput.surfaceCursor&&"+E("run-surface")+".width===160",60);
            await p.Wait("(()=>{const d="+E("run-surface")+".getContext('2d').getImageData(0,0,160,80).data;let a=false,b=false;for(let i=0;i<d.length;i+=4){if(d[i]===255&&d[i+1]===75&&d[i+2]===62)a=true;if(d[i]===52&&d[i+1]===168&&d[i+2]===255)b=true}return a&&b})()",30);
            await p.Click(E("frame-pause"));await p.Wait(job+".frame?.mode==='paused'&&!"+job+".frame.pending");
            await p.Wait(job+".frame.inputEnabled&&!"+E("scene-live-input")+".hidden");
            // Real focused browser logical key; while paused it queues but
            // may not mutate either runtime until one actual Step completes.
            string paused=(await p.Eval(job+".frame.frame")).S();
            await p.Eval(E("scene-live-input")+".focus()");await p.KeyPress("ArrowRight","ArrowRight",39);
            await p.Wait(job+".frame.inputPending&&"+job+".frame.inputSequence===1");
            That((await p.Eval(job+".frame.frame")).S()==paused,"Pending input advanced paused runtime");
            async Task<int> InputStatus(string key,int sequence,int ack,string epoch,string auth)
            {
                return (await p.Eval("(async()=> (await fetch('/home/scene-input',{method:'POST',headers:{Authorization:'Bearer '+"+auth+",'Content-Type':'application/json'},body:"+J(J(new{job=run.Id,key,sequence,ack,epoch}))+"})).status)()")).I();
            }
            string epoch=(await p.Eval(job+".frame.epoch")).S();
            That(await InputStatus("ArrowLeft",0,0,epoch,"homeToken")==409,"Stale input was accepted");
            That(await InputStatus("InvalidInput",1,0,epoch,"homeToken")==400,"Unapproved live key accepted");
            That(await InputStatus("ArrowLeft",1,0,new string('0',32),"homeToken")==409,"Foreign runtime input accepted");
            That(await InputStatus("ArrowLeft",1,0,epoch,J("not-authorized"))==401,"Unauthenticated runtime input accepted");
            await p.Click(E("frame-step"));
            await p.Wait(job+".frame?.mode==='paused'&&!"+job+".frame.pending&&"+job+".frame.frame!=="+J(paused));
            That(long.Parse((await p.Eval(job+".frame.frame")).S())==long.Parse(paused)+1,"Shared scene Step was not one frame");
            await p.Wait(job+".frame.inputAck===1&&!"+job+".frame.inputPending&&"+job+".frame.inputOutcome==='applied'");
            string frame1=(await p.Eval(job+".frame.inputFrame")).S();
            That(long.Parse(frame1)==long.Parse(paused)+1,"Input acknowledged before actual frame");
            // Second key returns each world to its original x offset.
            await p.Click("document.querySelector('[data-scene-live-key=ArrowLeft]')");
            await p.Wait(job+".frame.inputSequence===2&&"+job+".frame.inputPending");
            await p.Click(E("frame-step"));
            await p.Wait(job+".frame.inputAck===2&&!"+job+".frame.pending&&"+job+".frame.inputOutcome==='applied'");
            string frame2=(await p.Eval(job+".frame.inputFrame")).S();
            That(long.Parse(frame2)==long.Parse(frame1)+1,"Second shared input was not single frame");
            // Third key is queued but never consumed. Detaching during
            // pause must interrupt it at the existing lease boundary.
            await p.Click("document.querySelector('[data-scene-live-key=ArrowRight]')");
            await p.Wait(job+".frame.inputSequence===3&&"+job+".frame.inputPending");
            await p.Click(E("frame-disconnect"));await p.Wait("!"+job+".frame.connected");
            await Task.Delay(2300);
            await p.Click(E("frame-reconnect"));
            await p.Wait(job+".frame.connected&&"+job+".frame.inputAck===3&&"+job+".frame.inputOutcome==='interrupted'&&"+job+".frame.mode==='paused'");
            That((await p.Eval(job+".frame.frame")).S()==frame2,"Detached pending key advanced runtime");
            await p.Click(E("frame-resume"));await p.Wait(job+".frame.mode==='running'&&!"+job+".frame.pending");
            await p.Eval(E("scene-live-input")+".focus()");await p.KeyPress("ArrowRight","ArrowRight",39);
            await p.Wait(job+".frame.inputAck===4&&"+job+".frame.inputOutcome==='applied'");
            string frame4=(await p.Eval(job+".frame.inputFrame")).S();
            await p.KeyPress("ArrowLeft","ArrowLeft",37);
            await p.Wait(job+".frame.inputAck===5&&"+job+".frame.inputOutcome==='applied'");
            string frame5=(await p.Eval(job+".frame.inputFrame")).S();
            That(long.Parse(frame4)>long.Parse(frame2)&&long.Parse(frame5)>long.Parse(frame4),"Running key pulses did not reach actual distinct frames");
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",120);
            That((await p.Eval(job+".state")).S()=="completed","Scene completion failed: "+host.FailureReason(run.Id));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(run.Id),"reconstruction-receipt.json")));
            void CheckInput(string log,bool liveRun=false)
            {
                var input=log.Split('\n').Where(line=>line.StartsWith("PHYSICS_INPUT ",StringComparison.Ordinal)).Select(line=>Parse(line[14..])).ToArray();
                That(input.Length==2&&input[0]["tick"].I()==20&&input[1]["tick"].I()==40&&input[0]["key"].S()=="ArrowRight"&&input[1]["key"].S()=="ArrowLeft"&&
                    input[0]["worldA"].S()!=input[0]["worldB"].S()&&(liveRun||input[0]["xA"]!.GetValue<double>()==2.25&&input[0]["xB"]!.GetValue<double>()==4.25&&
                    input[1]["xA"]!.GetValue<double>()==2&&input[1]["xB"]!.GetValue<double>()==4)&&log.Contains("detached plan and shared logical input PASS",StringComparison.Ordinal),
                    "Actual native placement or shared input sequence differs");
            }
            var live=receipt["stdout"].S().Split('\n').Where(line=>line.StartsWith("PHYSICS_LIVE_INPUT ",StringComparison.Ordinal)).Select(line=>Parse(line["PHYSICS_LIVE_INPUT ".Length..])).ToArray();
            That(live.Length==4&&live.Select(row=>row["sequence"].I()).SequenceEqual(new[]{1,2,4,5})&&
                live.Select(row=>row["tick"]!.ToString()).SequenceEqual(new[]{frame1,frame2,frame4,frame5})&&
                live.Select(row=>row["key"].S()).SequenceEqual(new[]{"ArrowRight","ArrowLeft","ArrowRight","ArrowLeft"})&&
                live[0]["worldA"].S()!=live[0]["worldB"].S()&&
                live.All(row=>row["xB"]!.GetValue<double>()-row["xA"]!.GetValue<double>()==2),"Exact shared real-time input differs");
            CheckInput(receipt["stdout"].S(),true);
            That(!receipt["sceneArtifactReused"]!.GetValue<bool>(), "First scene Run unexpectedly reused an artifact");
            That(scene["omittedRoots"]!.AsArray().Single().S()==b&&
                receipt["report"]!["excludedPacks"]!.AsArray().Any(row=>row.S()=="Example.SceneOptional")&&
                !receipt["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Example.SceneOptional"),
                "Unselected scene-only native dependency was not omitted");
            string artifact=receipt["sceneCache"]!["artifactId"].S();
            // Change placement and run the same confirmed native artifact.
            await p.Fill(F("a","InitialX"),"1.5");await p.Fill(E("scene-experiment-ticks"),"60");
            var again=await Request("scene-experiment-run");
            That(again.Review["sceneReuseArtifact"].S()==artifact,"Consecutive local scene edit lost compiled artifact");
            long traceOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await host.Command("approve "+again.Id+" "+again.Review["approval"].S());
            await p.Wait("['completed','failed','cancelled'].includes("+Job(again.Id)+".state)",120);
            That((await p.Eval(Job(again.Id)+".state")).S()=="completed","Second detached scene failed: "+host.FailureReason(again.Id));
            var repeated=Parse(File.ReadAllText(Path.Combine(await host.Artifact(again.Id),"reconstruction-receipt.json")));
            That(repeated["sceneArtifactReused"]!.GetValue<bool>()&&repeated["sceneCache"]!["artifactId"].S()==artifact,"Native scene reuse receipt differs");
            var repeatInput=Parse(repeated["stdout"].S().Split('\n').First(line=>line.StartsWith("PHYSICS_INPUT ",StringComparison.Ordinal))[14..]);
            That(repeatInput["xA"]!.GetValue<double>()==1.75&&repeatInput["xB"]!.GetValue<double>()==4.25,"New placement did not reach exact reused artifact");
            if(host.Trace is { } trace)
            {
                string observed=System.Text.Encoding.UTF8.GetString(ReadObservedBytes(trace).AsSpan((int)traceOffset));
                That(!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains("MSBuild.dll",StringComparison.Ordinal),"Repeated scene Run invoked compiler");
            }
            await p.Fill(F("a","InitialX"),"2");await p.Fill(E("scene-experiment-ticks"),"320");
            var export=await Request("scene-experiment-export");
            That(export.Review["scene"]!.ToJsonString()==scene.ToJsonString()&&export.Review["execute"]!.GetValue<bool>()==false,"Export differs from approved local experiment");
            await host.Command("approve "+export.Id+" "+export.Review["approval"].S());
            await p.Wait("['completed','failed','cancelled'].includes("+Job(export.Id)+".state)",180);
            That((await p.Eval(Job(export.Id)+".state")).S()=="completed","Scene package failed: "+(await p.Eval(Job(export.Id)+".message")).S());
            package=await host.Artifact(export.Id);
            var exportedPlan=Parse(File.ReadAllText(Path.Combine(package,"experiment-plan.json")));
            That(exportedPlan.ToJsonString()==scene.ToJsonString(),"Exported plan not exact");
            await p.Fill(F("a","InitialX"),"1");
            await p.ChooseFile("#scene-experiment-import",Path.Combine(package,"experiment-plan.json"));
            await p.Wait(F("a","InitialX")+".value==='2'&&"+model+".scenePlan.inputs.length===2");
            That(Frames(store).Count==0,"Reopen experiment saved project");
            var result=await tools.Command(tools.Dotnet,[Path.Combine(package,"Confectory.App.dll")],useTemp:true);
            That(result.Code==0,"Independent exported native experiment failed: "+result.Err);CheckInput(result.Out);
            await p.Fill(E("scene-object-b"),b);await p.Fill(E("scene-experiment-ticks"),"60");
            var wider=await Request("scene-experiment-run");
            That(wider.Review["sceneReuseArtifact"] is null&&wider.Review["scene"]!["omittedRoots"]!.AsArray().Count==0,
                "Different scene dependency roots reused an earlier artifact");
            await p.Click(E("stop"));await p.Wait(Job(wider.Id)+".state==='cancelled'",120);
            // Restore the same approved selection and keep cache refusal proof.
            await p.Fill(E("scene-object-b"),a);await p.Fill(F("b","InitialX"),"4");await p.Fill(F("b","InitialY"),"2.5");
            // Only a disposable private cache is modified. Same-size byte
            // change must never launch a different cached assembly.
            string cached=Path.Combine(receipt["sceneCache"]!["root"].S(),"Confectory.App.dll");
            byte[] changed=File.ReadAllBytes(cached);changed[^1]^=1;File.WriteAllBytes(cached,changed);
            var bad=await Request("scene-experiment-run");
            That(bad.Review["sceneReuseArtifact"].S()==artifact,"Tamper test did not reach reuse path");
            await host.Command("approve "+bad.Id+" "+bad.Review["approval"].S());
            await p.Wait(Job(bad.Id)+".state==='failed'",120);
            That(host.FailureReason(bad.Id).Contains("Scene artifact bytes differ",StringComparison.Ordinal),"Tampered cache did not fail exact-byte guard");
            await p.Fill(E("scene-object-b"),b);
            var larger=await Request("scene-experiment-run");
            That(larger.Review["sceneReuseArtifact"] is null&&larger.Review["scene"]!["omittedRoots"]!.AsArray().Count==0,"Distinct dependency selection differs");
            await host.Command("approve "+larger.Id+" "+larger.Review["approval"].S());
            await p.Wait("['completed','failed','cancelled'].includes("+Job(larger.Id)+".state)",180);
            That((await p.Eval(Job(larger.Id)+".state")).S()=="completed","Selected pack runtime failed: "+host.FailureReason(larger.Id));
            var expanded=Parse(File.ReadAllText(Path.Combine(await host.Artifact(larger.Id),"reconstruction-receipt.json")));
            That(expanded["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Example.SceneOptional")&&!expanded["sceneArtifactReused"]!.GetValue<bool>(),
                "Selected native dependency not collected by Planner");


        }
        Same(source,original);That(Frames(store).Count==0,"Independent scene execution wrote project state");
        pass("Host-admitted native scene A/B visual placement, same object independent copies, identical scripted and focused live logical inputs on actual Physics2D worlds, detached pending input interruption, minimal native dependency closure, RunSurface Pause/Step/Resume, exact artifact reuse with changed placement and zero compiler, cache byte refusal, standalone native experiment export and plan reopen, no source/journal writes");
    }
}
