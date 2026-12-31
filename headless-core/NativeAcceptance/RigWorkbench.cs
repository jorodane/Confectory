using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    void WriteRigFixture(string source)
    {
        string sample=Path.Combine(tools.Repo,"examples","rig-lab","asset-project");
        Directory.CreateDirectory(source);
        foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(path)),File.ReadAllBytes(path));
        foreach(string pack in new[]{"rig-motion","render-authoring"})
        {
            string destination=Path.Combine(source,"packs",pack);Directory.CreateDirectory(destination);
            foreach(string path in Directory.GetFiles(Path.Combine(tools.Repo,"packs",pack)).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(path)),File.ReadAllBytes(path));
        }
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string name in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",name),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",name)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal).Replace("target android Confectory.Build.DotNet::Portable;","",StringComparison.Ordinal));
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render";
        Append(source,"project.cproj",$"always {rig}; always {render};");
        Append(source,"Main.celem",File.ReadAllText(Path.Combine(tools.Repo,"examples","rig-lab","provider-bindings.txt")));
        Append(source,"MainBody.celem","import Confectory.RigMotion::Evaluate as Evaluate (string, string, double, bool) -> string; import Confectory.RigMotion::Project as Project (string, string) -> string; import Confectory.RenderAuthoring::Resolve as Resolve (string) -> string;");
    }
    public async Task RigWorkbench()
    {
        string source=Path.Combine(tools.Root,"rig-asset"),store=source+"-store";
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render",field="document";
        WriteRigFixture(source);
        // Optional exact legacy provider, supplied by git show d8d3885a:packs/rig-motion/Command.csbody.
        string? legacy=Environment.GetEnvironmentVariable("CONFECTORY_TEST_LEGACY_RIG");
        bool durationOnly=false;
        if(!string.IsNullOrEmpty(legacy))
        {
            byte[] bytes=File.ReadAllBytes(legacy);
            var legacyDigest=Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
            durationOnly=legacyDigest=="2ae8e18c68e79a8010d25c90310cbdbd2a5928e4d011dc4d69e43821d93c52e1";
            That(durationOnly||legacyDigest==
                 "a88102493bccdcf25b6f3d58c416d8a9233180f62d11204a3d2ecbb1afe39c10","Unexpected legacy RigMotion fixture");
            File.WriteAllBytes(Path.Combine(source,"packs","rig-motion","Command.csbody"),bytes);
        }
        // This is a test consumer of the original pack ABI, not a shadow rig interpreter.
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string pose=calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),"Open",1.5,false);
            var projected=System.Text.Json.Nodes.JsonNode.Parse(calls.Project.Invoke(pose,"side"))!;
            var resolved=System.Text.Json.Nodes.JsonNode.Parse(calls.Resolve.Invoke(Read("Example.RigAsset::Render")))!;
            var p=System.Text.Json.Nodes.JsonNode.Parse(pose)!;
            Console.WriteLine("RIG_RESULT "+new System.Text.Json.Nodes.JsonObject{["concept"]=resolved["concept"]!.DeepClone(),["duration"]=p["duration"]!.DeepClone(),["projection"]=projected,["layers"]=resolved["layers"]!.DeepClone()}.ToJsonString());
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string rs=Page.State(rig,field),ds=Page.State(render,field);
        string Controls(string state,string part)=>state+".rigEditor.controls.querySelector('[data-part="+J(part)+"]')";
        string View(int index)=>rs+".rigEditor.views["+index+"]";
        string committedRig="",committedRender="";JsonNode? confirmedProjection=null;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");
            await p.Open(render);
            await p.Click(ds+".rigEditor.panel.querySelector('[data-part=concept-motion]')");
            await p.Wait("windows.has("+J(rig)+")");
            await p.Wait(rs+"?.rigEditor&&"+ds+"?.rigEditor");
            That((await p.Eval(rs+".type==='rig-document'&&"+ds+".type==='render-document'&&"+rs+".canWrite&&"+ds+".canWrite"))!.GetValue<bool>(),"Exact existing native document projection unavailable");
            await p.Click(View(0)+".refresh");await p.Wait(View(0)+".value?.revision===0");
            await p.Click(View(1)+".refresh");await p.Wait(View(1)+".value?.revision===0");
            await p.Fill(View(0)+".action","Open");await p.Fill(View(1)+".action","Open");
            await p.Fill(View(0)+".time","0.5");await p.Wait(View(0)+".value?.projected.time===0.5");
            await p.Fill(View(1)+".time","1");await p.Wait(View(1)+".value?.projected.time===1");
            That((await p.Eval(View(0)+".value.projected.plane==='front'&&"+View(1)+".value.projected.plane==='side'&&"+View(0)+".value.projected.time===0.5"))!.GetValue<bool>(),"Independent native projection time/plane lost");
            await p.Click(View(0)+".play");await p.Wait("Number("+View(0)+".time.value)>0.5");await p.Click(View(0)+".play");
            That((await p.Eval("Number("+View(1)+".time.value)===1&&"+View(0)+".canvas.getContext('2d').getImageData(0,0,320,220).data.some((n,i)=>i%4!==3&&n>100)"))!.GetValue<bool>(),"Actual geometric output/playback missing");
            await p.Open(rig);
            await Monitor(p);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string Import(string key)=>rs+".rigEditor.panel.querySelector('[data-part=motion-"+key+"]')";
            await p.Click(Import("file")+".closest('details').querySelector('summary')");
            string native=(await p.Eval(rs+".input.value")).S(),file=source+"-motion.json";
            var incoming=Parse(native);
            incoming["joints"]![1]!["bind"]!["translation"]![1]=99;
            File.WriteAllText(file,incoming.ToJsonString());
            await p.ChooseFile("[data-part=motion-file]",file);
            await p.Wait(Import("status")+".textContent.includes('RigMotion v1')");
            That((await p.Eval(rs+".input.value")).S()==native,"Different bind changed local rig");
            incoming=Parse(native);
            var sparse=incoming["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
            That(sparse["keyPoses"]!.AsArray().Single(k=>k!["id"].S()=="Opened")!["transforms"]!.AsObject().Remove("boom"),"Missing boom fixture");
            File.WriteAllText(file,incoming.ToJsonString());
            await p.ChooseFile("[data-part=motion-file]",file);
            await p.Wait(Import("action")+".options.length===2");
            That((await p.Eval(Import("action")+".options[1].value")).S()=="Idle"&&(await p.Eval(rs+".input.value")).S()==native,
                "Partial key offered or import modified the source");
            incoming=Parse(native);
            incoming["actions"]![1]!["deltas"]![0]!["duration"]=2;
            incoming["actions"]![0]!["deltas"]![0]!["duration"]=88;
            File.WriteAllText(file,incoming.ToJsonString());
            await p.ChooseFile("[data-part=motion-file]",file);
            await p.Wait(Import("action")+".options.length===3");
            await p.Fill(Import("action"),"Open");
            That((await p.Eval(rs+".input.value")).S()==native,"File selection applied an Action without confirmation");
            await p.Click(Import("apply"));
            var imported=Parse((await p.Eval(rs+".input.value")).S());
            That(JsonNode.DeepEquals(imported["actions"]![0],Parse(native)["actions"]![0])&&
                JsonNode.DeepEquals(imported["actions"]![1],incoming["actions"]![1]),"Motion import touched unselected Action or dropped poses");
            File.Delete(file);
            await p.Fill(Controls(rs,"rig-joint"),"boom");
            await p.Fill(Controls(rs,"rig-parent"),"base");
            await p.Fill(Controls(rs,"rig-action"),"Open");await p.Fill(Controls(rs,"rig-pose"),"Opened");
            await p.Fill(Controls(rs,"rig-translation-2"),"2.5");
            That((await p.Eval(Controls(rs,"rig-duration")+".value")).S()=="2","Selected native duration missing");
            await p.Fill(Controls(rs,"rig-bezier-1"),"0.2");
            That((await p.Eval(rs+".dirty&&recorded.length===0"))!.GetValue<bool>(),"Local native authoring sent draft content");
            committedRig=(await p.Eval(rs+".input.value")).S();
            await p.Click(View(0)+".refresh");await p.Wait("recorded.some(r=>r.path==='/api/rig/preview')&&"+View(0)+".value?.revision===0");
            That((await p.Eval("recorded.every(r=>r.path==='/api/rig/preview'&&Object.keys(r.body).every(k=>['id','action','time','plane','loop'].includes(k)))"))!.GetValue<bool>(),
                "Confirmed native preview disclosed the local draft");
            var actualRig=Parse(committedRig);
            var actualOpen=actualRig["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
            That(actualRig["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["parent"].S()=="base"&&
                actualOpen["keyPoses"]!.AsArray().Single(k=>k!["id"].S()=="Opened")!["transforms"]!["boom"]!["translation"]![2]!.GetValue<double>()==2.5&&
                actualOpen["deltas"]![0]!["duration"]!.GetValue<double>()==2&&actualOpen["deltas"]![0]!["easing"]![1]!.GetValue<double>()==0.2,
                "Structured UI did not change the exact native semantic values");
            await p.Button(rig,field);await p.Confirm(rig,field,committedRig);await TargetOnly(p);
            That(Frames(store).Count==1,"Rig document was not one confirmed semantic target");
            // The native composition policy rejects hierarchy cycles and
            // incompatible layers at the ordinary final write boundary.
            if(!string.IsNullOrEmpty(legacy))
            {
                await p.Wait("!"+Controls(rs,"rig-joint-name")+"&&"+Controls(rs,"rig-playback-seconds")+".disabled==="+(durationOnly?"false":"true"));
                var named=Parse(committedRig);named["joints"]![1]!["name"]="거부";
                await p.Input(rig,field,named.ToJsonString());await p.Button(rig,field);
                await p.Wait("!"+rs+".pending&&"+rs+".dirty");
                That(Frames(store).Count==1,"Legacy pack accepted unsupported label");
                await p.Button(rig,field,"초안 취소");await p.Confirm(rig,field,committedRig);
                Console.WriteLine("Earlier native pack retained prior duration support and rejected joint labels.");
            }
            if(!string.IsNullOrEmpty(legacy)&&!durationOnly)
            {
                var extended=Parse(committedRig);extended["actions"]![1]!["duration"]=4;
                await p.Input(rig,field,extended.ToJsonString());await p.Button(rig,field);
                await p.Wait("!"+rs+".pending&&"+rs+".dirty");
                That(Frames(store).Count==1,"Legacy pack accepted unsupported playback end");
                await p.Button(rig,field,"초안 취소");await p.Confirm(rig,field,committedRig);
                Console.WriteLine("Exact legacy provider accepted original edits and rejected explicit playback end.");
            }
            var incomplete=Parse(committedRig);
            incomplete["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!["keyPoses"]!.AsArray()
                .Single(k=>k!["id"].S()=="Opened")!["transforms"]!.AsObject().Remove("boom");
            // Bypass the chooser only in this negative test of the normal commit boundary.
            await p.Input(rig,field,incomplete.ToJsonString());await p.Button(rig,field);
            await p.Wait("!"+rs+".pending&&"+rs+".dirty");
            That(Frames(store).Count==1&&(await p.Eval(rs+".saved.value")).S()==committedRig,"Incomplete native pose persisted");
            await p.Button(rig,field,"초안 취소");await p.Confirm(rig,field,committedRig);
            Console.WriteLine("RigMotion v1 missing Open/Opened/boom excluded from import, Idle retained. Final write rejected sparse pose. Complete Rig unchanged.");
            var bad=Parse(committedRig);
            bad["joints"]!.AsArray().Single(j=>j!["id"].S()=="base")!["parent"]="boom";
            await p.Input(rig,field,bad.ToJsonString());await p.Button(rig,field);await p.Wait("!"+rs+".pending&&"+rs+".dirty");
            That(Frames(store).Count==1,"Cyclic native Rig persisted");await p.Button(rig,field,"초안 취소");
            await p.Open(render);await p.Fill(Controls(ds,"rig-layer-owner"),"Compartment");await p.Fill(Controls(ds,"rig-layer"),"tool");
            await p.Fill(Controls(ds,"rig-layer-visible"),"false");await p.Fill(Controls(ds,"rig-layer-order"),"3");
            string Concept(string key)=>ds+".rigEditor.panel.querySelector('[data-part=concept-"+key+"]')";
            await p.Click(Concept("expression")+".closest('details').querySelector('summary')");
            await p.Fill(Concept("expression"),"Opening arm");await p.Fill(Concept("left"),"Hinge on the left");
            committedRender=(await p.Eval(ds+".input.value")).S();await p.Button(render,field);await p.Confirm(render,field,committedRender);
            That(Frames(store).Count==2,"Layer document did not persist exactly once");
            var badRender=Parse(committedRender);badRender["categories"]!.AsArray().Single(c=>c!["id"].S()=="Compartment")!["layers"]![0]!["bones"]![0]="nonexistent";
            await p.Input(render,field,badRender.ToJsonString());await p.Button(render,field);await p.Wait("!"+ds+".pending&&"+ds+".dirty");
            That(Frames(store).Count==2,"Invalid cross-document reference persisted");await p.Button(render,field,"초안 취소");
            if(server.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary Rig Save accessed original source, compiler or project DLL");
            }
            // Confirmed preview is a stateless native computation, not a
            // draft upload. A separate authorized participant sees the
            // same exact revision; a restricted role has no pair access.
            await using var q=await Login(server,"writerB");await q.Open(rig);await q.Open(render);
            await q.Confirm(rig,field,committedRig);await q.Confirm(render,field,committedRender);
            await q.Click(View(1)+".refresh");await q.Wait(View(1)+".value?.revision===2");
            await q.Fill(View(1)+".action","Open");await q.Fill(View(1)+".time","1.5");await q.Wait(View(1)+".value?.pose.duration===3&&"+View(1)+".value?.projected.time===1.5");
            confirmedProjection=(await q.Eval(View(1)+".value.projected"))!.DeepClone();
            That((await q.Eval(View(1)+".value.layers.some(l=>l.id==='tool'&&!l.visible&&l.order===3)"))!.GetValue<bool>(),"Confirmed layer projection differs");
            var pDraft=Parse(committedRig);pDraft["actions"]![1]!["deltas"]![0]!["duration"]=2.5;
            var qDraft=Parse(committedRig);qDraft["actions"]![1]!["deltas"]![0]!["duration"]=3;
            await p.Input(rig,field,pDraft.ToJsonString());await q.Input(rig,field,qDraft.ToJsonString());
            await Rebut(p,q,rig,field,rig,field,store);
            That(Frames(store).Count==2,"Same document rebuttal changed confirmed state");
            await p.Button(rig,field,"초안 취소");await q.Button(rig,field,"초안 취소");
            await using var limited=await Login(server,"limited");
            That((await limited.Eval("(async()=>{try{await call('/api/rig/preview',{id:"+J(rig)+",action:'Open',time:0,plane:'front',loop:false});return false}catch{return true}})()"))!.GetValue<bool>(),"Restricted participant obtained Rig preview");
        }
        Same(source,original);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        await using(var p=await Login(server,"writerA"))
        {
            await p.Open(rig);await p.Open(render);
            await p.Confirm(rig,field,committedRig);await p.Confirm(render,field,committedRender);
            await p.Click(View(1)+".refresh");await p.Wait(View(1)+".value?.revision===2");
        }
        // The actual local editor Home entry consumes the same confirmed store.
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Native Rig asset",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage("about:blank"))
        {
            await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=rig]')");
            await p.Wait("editors.get('rig')?.ready===true");
            string Inside(string expression)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(expression)+")";
            await p.Eval(Inside("openObject("+J(rig)+")"));await p.Wait(Inside(rs+"?.rigEditor"));
            await p.Click(Inside(View(0)+".refresh"));await p.Wait(Inside(View(0)+".value?.revision===2"));
            string target=OperatingSystem.IsLinux()?"linux":"windows";
            await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
            await p.Wait("editors.get('rig').jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval("editors.get('rig').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);That(review["revision"].I()==2,"Exact confirmed asset revision not selected");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job="editors.get('rig').jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Actual native Build/Run failed: "+(await p.Eval(job+".message")).S());
            string artifact=await host.Artifact(id);
            var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
            string result=receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("RIG_RESULT ",StringComparison.Ordinal))[11..];
            var row=Parse(result);
            var actualProjection=row["projection"]!;
            That(confirmedProjection is not null&&new[]{"rig","action","plane"}.All(key=>actualProjection[key].S()==confirmedProjection[key].S())&&
                actualProjection["time"]!.GetValue<double>()==confirmedProjection["time"]!.GetValue<double>(),
                "Build and browser preview selected different native pose/time");
            var expectedJoints=confirmedProjection!["joints"]!.AsArray();var actualJoints=actualProjection["joints"]!.AsArray();
            bool same=expectedJoints.Count==actualJoints.Count&&expectedJoints.Zip(actualJoints).All(pair=>pair.First!["id"].S()==pair.Second!["id"].S()&&
                JsonNode.DeepEquals(pair.First["parent"],pair.Second["parent"])&&new[]{"x","y","depth"}.All(key=>
                    Math.Abs(pair.First[key]!.GetValue<double>()-pair.Second[key]!.GetValue<double>())<1e-9));
            That(row["concept"]!["expression"].S()=="Opening arm"&&row["concept"]!["harness"]!["left"].S()=="Hinge on the left"&&
                row["concept"]!["references"]![0].S()=="local geometric fixture"&&row["duration"]!.GetValue<double>()==3&&same&&
                row["layers"]!.AsArray().Any(l=>l!["id"].S()=="tool"&&!l["visible"]!.GetValue<bool>()&&l["order"].I()==3),"Real explicit native Build/Run did not consume confirmed asset revision");
        }
        Same(source,original);
        pass("native Render Concept and harness through Resolve, exact RigMotion Action import without retargeting, inherited Rig/Render document authoring, hierarchy/keypose/duration/Bezier/layer edits, actual independent native front/side projection/playback, local draft/validity/permission guards, original bytes/restart and explicit native Build/Run; ordinary Save no compiler/DLL/source");
    }
}
