using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigKeyNavigation()
    {
        const string rig="Example.RigAsset::Rig";
        const double middle=.137369, last=middle+1.187654;
        string source=Path.Combine(tools.Root,"key-nav"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string pose=calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),"Open",.06,false);
            Console.WriteLine("POSE_PROOF "+pose);
            return 0;
            """);
        // An uneven clip with a held tail and duplicate labels. Only the disposable fixture is authored.
        var path=Path.Combine(source,"Rig.celem");
        string text=File.ReadAllText(path);
        var model=Parse(Parse(text.Split("document = ")[1].Split(';')[0]).S());
        var open=model["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
        open["deltas"]![0]!["duration"]=middle;open["deltas"]![1]!["duration"]=1.187654;
        open["duration"]=2;
        foreach(var j in model["joints"]!.AsArray())
            if(j!["id"].S() is "tower" or "boom")j["name"]="Twin";
        File.WriteAllText(path,text.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Motion keys",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string T(string part)=>C("[data-part=track-"+part+"]");
        string f=Page.State(rig,"document"),views=f+".rigEditor.views",item=C("[data-visual-source='"+rig+"']");
        string prev=T("previous-key"),next=T("next-key"),edit=T("edit-key");
        string start=T("interval-start"),end=T("interval-end"),info=T("interval-info");
        string baseline="",edited="";
        JsonNode? priorSample=null;
        string z=T("local-translation-2"),sx=T("local-scale-0"),rx=T("local-degrees-0");
        for(int step=0;step<3;step++)
        {
            await using var host=await StartHome(config,traceLinux:false);
            await host.ParticipantReply("owner rig "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=rig]"));await p.Wait("editors.get('rig')?.ready");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Click(C("#finder-areas [data-area=visual]"));
            if(step==0){
                await p.Fill(C("#visual-kind"),"BoneVariant");
                await p.Click(C("[data-part=variant-source]"));
                await p.Wait(C("#visual-kind")+".value==='Bone'");await p.Click(item);
                await p.Wait(K("mode")+"?.value==='bind'");
                await p.Fill(K("joint"),"tower");
                string before=await Draft();
                await p.Fill(K("bind-translation-0"),"8.5");
                string privateBind=await Draft();
                That(before!=privateBind,"Missing private bind");
                string V(string key)=>C("dialog[data-rig-variant][open] [data-part="+key+"]");
                string joint=V("variant-joint"),x=V("rig-bind-translation-0"),scale=V("rig-bind-scale-0");
                string summary=V("variant-summary"),keep=V("variant-keep");
                string canvas=C("dialog[data-rig-variant] [data-authored-plane=front]");
                await p.Click(K("variant"));
                await p.Wait(joint+"?.value==='tower'&&"+x+".value==='0'");
                await p.Wait(joint+".textContent.includes('Twin · tower')&&"+joint+".textContent.includes('Twin · boom')");
                var first=(await p.Eval(canvas+".toDataURL()")).S();
                await p.Fill(scale,"0");await p.Wait(keep+".disabled&&"+scale+".getAttribute('aria-invalid')==='true'");
                await p.Fill(scale,"2");await p.Fill(V("rig-degrees-2"),"90");
                await p.Fill(x,"2");await p.Fill(x,"3");await p.Fill(x,"2");
                await p.Wait(summary+".textContent.includes('변형 1 / 5')");
                That((await p.Eval(canvas+".toDataURL()")).S()!=first,"Unchanged transform projection");
                await p.Eval(E("window.staleVariant=document.querySelector('dialog[data-rig-variant] [data-part=rig-bind-translation-0]');true"));
                await p.Fill(joint,"boom");
                await p.Eval(E("staleVariant.value=19;staleVariant.dispatchEvent(new Event('change'));true"));
                // Parent tower (2,1.2,0), scaled twice and rotated 90 about Z, plus base (-1,-1,0).
                await p.Wait(summary+".textContent.includes('1, 2.2, 0')&&"+x+".value==='1'");
                await p.Fill(V("rig-bind-translation-2"),"3.125");
                await p.Wait(summary+".textContent.includes('1, 2.2, 3.125')&&"+summary+".textContent.includes('변형 2 / 5')");
                await p.Click(V("variant-reset"));await p.Wait(summary+".textContent.includes('변형 1 / 5')");
                await p.Fill(joint,"tower");await p.Wait(x+".value==='2'");
                await p.Click(keep);await p.Wait("!"+joint);
                await p.Click(K("variant"));await p.Wait(x+"?.value==='2'");
                await p.Fill(x,"4");await p.Click(V("variant-cancel"));await p.Wait("!"+joint);
                await p.Click(K("variant"));await p.Wait(x+"?.value==='2'");
                await p.Click(V("variant-reset"));await p.Wait(summary+".textContent.includes('변형 0 / 5')");
                That((await p.Eval(canvas+".toDataURL()")).S()==first,"Reset did not restore exact base projection");
                await p.Escape();await p.Wait("!"+joint);
                That(await Draft()==privateBind&&Frames(store).Count==0&&host.Results==0,"Variant touched source or saved");
                await p.Click(E(f+".reset"));await p.Wait(E("!"+f+".dirty"));
                That(await Draft()==before,"Variant leaked into base after reset");
                Console.WriteLine("VARIANT Home Twin tower and boom, confirmed base vs private 8.5, parent XYZ, scale, rotation, child world 1/2.2/3.125, invalid scale, detached field, reset pixels, retain/cancel/Esc, no Save");
            }
            await p.Fill(C("#visual-kind"),"Motion");
            await p.Click(item);await p.Wait(E(f+"?.rigEditor?.navigator"));
            await p.Fill(K("action"),"Open");await p.Fill(K("pose"),"Closed");await p.Fill(K("joint"),"boom");
            async Task<string> Draft()=>(await p.Eval(E(f+".input.value"))).S();
            async Task At(double time,string? id=null,string action="Open")
            {
                await p.Wait(E(views+".every(v=>!v.busy&&v.value?.pose?.time==="+J(time)+"&&v.value.action==="+J(action)+")"));
                if(id!=null){
                    await p.Wait(E(views+".every(v=>v.value.keyPose==="+J(id)+")"));
                    await p.Wait(C("[data-key-joint=boom][data-key-pose="+id+"]")+".getAttribute('aria-pressed')==='true'");
                }
            }
            async Task Save()
            {
                await p.Wait(E(f+".dirty&&!"+f+".pending"));await p.Click(E(f+".save"));
                await p.Wait(E("!"+f+".dirty&&!"+f+".pending"));That(Frames(store).Count==step+1,"Unexpected journal");
            }
            await p.Wait(start+".disabled&&"+end+".disabled");
            await p.Click(T("load"));await p.Wait(T("time")+".max==='2'");
            await p.Wait(prev+".disabled&&"+next+".disabled"); // Independent view is still on Idle.
            await p.Fill(T("seconds"),"0");await At(0,"Closed");
            await p.Wait(prev+".disabled&&!"+next+".disabled");
            if(step==0){
                baseline=await Draft();
                await p.Fill(T("seconds"),"0.06");await At(.06);
                await p.Fill(K("key-id"),"Inserted");await p.Click(K("promote"));
                await p.Wait(K("delta")+".value==='Closed→Inserted'&&"+start+".disabled&&"+end+".disabled&&"+info+".textContent.includes('연속')");
                await p.Fill(K("delta"),"Inserted→Opened");await p.Wait(start+".disabled&&"+end+".disabled");
                await p.Click(E(f+".reset"));await p.Wait(E("!"+f+".dirty"));
                await p.Fill(K("pose"),"Closed");await p.Fill(K("delta"),"Closed→Opened");
                await p.Fill(T("seconds"),"0");await At(0,"Closed");
                That(await Draft()==baseline&&Frames(store).Count==0,"Promoted draft persisted");
                Console.WriteLine("No approved endpoints before load or on either side of unsaved Inserted. Reset retained baseline.");
                await p.Fill(K("translation-2"),"3.25");await p.Wait(E(f+".dirty"));edited=await Draft();
                await p.Fill(T("zoom"),"8");
                await p.Click(K("free-toggle"));await p.Fill(K("free-source"),"sample");
                await p.Eval(E("window.staleEdge=document.querySelector('[data-part=track-interval-end]');true"));
                await p.Fill(K("delta"),"Opened→ClosedAgain");
                await p.Wait(info+".textContent.includes("+J(last.ToString("R",System.Globalization.CultureInfo.InvariantCulture))+")");
                await p.Eval(E("staleEdge.click()"));await At(0,"Closed");
                await p.Click(end);await At(last,"ClosedAgain");
                await p.Wait(K("free-pose")+".textContent.includes('확정 · Open · '+ "+J(last)+" +'초')");
                await p.Click(start);await At(middle,"Opened");
                await p.Wait(K("pose")+".value==='Closed'&&"+K("delta")+".value==='Opened→ClosedAgain'");
                That(await Draft()==edited&&Frames(store).Count==0,"Interval navigation edited the selected key");
                await p.Fill(K("delta"),"Closed→Opened");await p.Fill(K("duration"),"0.25");
                string changedTime=await Draft();
                await p.Wait(info+".textContent.includes('초안 시간')");
                await p.Click(start);await At(0,"Closed");
                await p.Click(end);await At(middle,"Opened");
                await p.Wait("!"+z);
                That(await Draft()==changedTime&&Frames(store).Count==0,"Interval seek applied the draft time");
                await p.Fill(K("duration"),J(middle));await p.Click(start);await At(0,"Closed");
                That(await Draft()==edited,"Duration restore lost the joint draft");
                Console.WriteLine($"Confirmed interval end {last:R} from zero, start {middle:R}, private 0.25 ignored, free/front/side, edited pose unchanged");
                await p.Click(next);await At(middle,"Opened");
                await p.Wait(K("free-pose")+".textContent.includes('확정 · Open · '+ "+J(middle)+" +'초')");
                await p.Click(next);await At(last,"ClosedAgain");await p.Wait(next+".disabled&&!"+prev+".disabled");
                await p.Wait(T("ruler")+".closest('[role=tree]').scrollLeft>0");
                await p.Fill(T("seconds"),"2");await At(2);
                await p.Wait(next+".disabled&&"+edit+".disabled&&"+T("sample")+".textContent.includes('마지막 자세 유지')");
                await p.Click(prev);await At(last,"ClosedAgain");
                await p.Fill(T("plane"),"side");
                await p.Fill(T("seconds"),"0.13737");await At(.13737);await p.Click(prev);await At(middle,"Opened");
                await p.Fill(T("seconds"),"0.137368");await At(.137368);await p.Click(next);await At(middle,"Opened");
                await p.Wait(K("pose")+".value==='Closed'&&"+K("translation-2")+".value==='3.25'");
                That(await Draft()==edited&&Frames(store).Count==0,"Preview wrote or retimed keys");
                await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
                await p.Wait(E("!windows.has("+J(rig)+")"));await p.Click(item);await At(middle,"Opened");
                await p.Wait(K("joint")+".value==='boom'&&"+T("plane")+".value==='side'&&"+T("zoom")+".value==='8'");
                await p.Click(start);await At(0,"Closed");await p.Click(end);await At(middle,"Opened");
                // The cursor is on Opened, but the independent inspector and its dirty Z still belong to Closed.
                await p.Wait(z+"&&"+K("pose")+".value==='Closed'");
                await p.Eval(E("window.oldZ=document.querySelector('[data-part=track-local-translation-2]');true"));
                await p.Fill(T("seconds"),"0.06");await At(.06);await p.Wait("!"+z);
                priorSample=await p.Eval(E(views+"[1].value.pose"));
                await p.Eval(E("oldZ.value=42;oldZ.dispatchEvent(new Event('change'));true"));
                That(await Draft()==edited,"Stale key applied at a sample");
                await p.Click(next);await At(middle,"Opened");
                await p.Fill(sx,"0");await p.Wait(sx+".getAttribute('aria-invalid')==='true'");
                await p.Eval(sx+".focus()");await p.Escape();
                await p.Wait("!"+sx+".hasAttribute('aria-invalid')");
                That(await Draft()==edited,"Invalid scale applied");
                var expected=Parse(edited);
                JsonNode Target(JsonNode doc)=>doc["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!["keyPoses"]![1]!["transforms"]!["boom"]!;
                var target=Target(expected);
                await p.Fill(z,"3.625");target["translation"]![2]=3.625;
                await p.Wait(z+".value==='3.625'");await p.Fill(sx,"1.625");target["scale"]![0]=1.625;
                await p.Fill(rx,"23.75");await p.Wait(rx+".value==='23.75'");
                var q=Target(Parse(await Draft()))["rotation"]!;
                That(!JsonNode.DeepEquals(q,target["rotation"]),"Rotation unchanged");
                target["rotation"]=q.DeepClone();edited=await Draft();
                That(JsonNode.DeepEquals(expected,Parse(edited)),"Unexpected change outside Open/Opened/boom");
                await p.Wait(K("pose")+".value==='Closed'&&"+K("translation-2")+".value==='3.25'");
                await p.Fill(T("seconds"),"0.06");await At(.06);
                That(JsonNode.DeepEquals(priorSample,await p.Eval(E(views+"[1].value.pose"))),"Draft leaked into preview");
                await p.Click(next);await At(middle,"Opened");
                await p.Click(edit);await p.Wait(K("pose")+".value==='Opened'&&"+K("joint")+".value==='boom'");
                That(await Draft()==edited&&Frames(store).Count==0,"Reopened target overwrote draft");
                Console.WriteLine($"Open 0 → {middle:R} → {last:R} → held 2 → {last:R}, ±1µs, 8x, side/free, closed dirty key preserved");
                var invite=await host.ParticipantReply("invite rig Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/rig/")){
                    string G(string name)=>Q("[data-part="+name+"]");
                    await guest.Fill(Q("#token"),invite["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected");
                    await guest.Open(rig);await guest.Fill(G("rig-action"),"Open");await guest.Click(G("track-load"));
                    await guest.Wait(G("track-time")+".max==='2'");await guest.Fill(G("track-seconds"),"0");
                    await guest.Click(G("track-next-key"));
                    await guest.Wait(views+".every(v=>!v.busy&&v.value?.pose?.time==="+J(middle)+")&&"+G("track-edit-key")+".disabled&&"+f+".input.value==="+J(baseline));
                    await guest.Fill(G("rig-delta"),"Opened→ClosedAgain");await guest.Click(G("track-interval-end"));
                    await guest.Wait(views+".every(v=>!v.busy&&v.value?.pose?.time==="+J(last)+")&&"+G("track-edit-key")+".disabled&&"+f+".input.value==="+J(baseline));
                    await guest.Wait("!"+G("track-local-translation-2"));
                    await guest.Fill(G("rig-mode"),"bind");
                    await guest.Wait(G("rig-variant")+"?.disabled");
                    await guest.Eval(G("rig-variant")+".click()");
                    await guest.Wait("!"+Q("dialog[data-rig-variant]")+"&&!"+f+".dirty");
                    Console.WriteLine("Viewer inspected second interval without editing or receiving owner draft. Variant editor disabled.");

                }
                var editorInvite=await host.ParticipantReply("invite rig Artist editor",true);
                await using(var peer=await browser.NewPage(host.Url+"project/rig/")){
                    await peer.Fill(Q("#token"),editorInvite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
                    await peer.Open(rig);await peer.Fill(Q("[data-part=rig-mode]"),"bind");
                    await peer.Click(Q("[data-part=rig-variant]"));
                    await peer.Fill(Q("dialog[data-rig-variant] [data-part=rig-bind-scale-0]"),"1.75");
                    await peer.Wait("!"+f+".dirty&&"+f+".input.value==="+J(baseline));
                    await peer.Eval("window.oldKeep=document.querySelector('[data-part=variant-keep]');true");
                    await Save();
                    await peer.Wait("!"+Q("dialog[data-rig-variant]")+"&&"+f+".saved.version>0");
                    await peer.Eval("oldKeep.click()");
                    await peer.Wait("!"+f+".dirty&&!"+f+".rigEditor.variant");
                    That(Frames(store).Count==1&&JsonNode.DeepEquals(Parse(await Draft()),Parse(edited)),"Variant merged into key save");
                    Console.WriteLine("VARIANT Peer overlay invalidated on owner save. No retained preview from detached controls or edits outside existing Motion draft.");
                }
            }else{
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(step==1?edited:baseline)),"Restart mismatch");
                await p.Wait(E("!"+f+".rigEditor.variant"));
                await p.Click(next);await At(middle,"Opened");await p.Click(prev);await At(0,"Closed");
                await p.Fill(T("seconds"),"0.06");await At(.06);
                var sample=await p.Eval(E(views+"[1].value.pose"));
                That(JsonNode.DeepEquals(priorSample,sample)==(step==2),"Restarted interpolation or Undo mismatch");
                if(step==1){
                    That(host.Results==0,"Unexpected automatic Build");
                    string target=OperatingSystem.IsLinux()?"linux":"windows";
                    await p.Fill("document.querySelector('#run-target')",target);await p.Click("document.querySelector('#run')");
                    await p.Wait("editors.get('rig').jobs.some(j=>j.state==='awaiting-approval')",120);
                    string id=(await p.Eval("editors.get('rig').jobs.find(j=>j.state==='awaiting-approval').id")).S();
                    var review=await host.Review(id);That(review["revision"].I()==1,"Exact confirmed asset revision not selected");
                    await host.Command("approve "+id+" "+review["approval"].S());
                    string job="editors.get('rig').jobs.find(j=>j.id==="+J(id)+")";
                    await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                    That((await p.Eval(job+".state")).S()=="completed","Actual native Build/Run failed: "+(await p.Eval(job+".message")).S());
                    string artifact=await host.Artifact(id);
                    var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
                    string result=receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("POSE_PROOF ",StringComparison.Ordinal))[11..];
                    That(JsonNode.DeepEquals(Parse(result),sample),"Standalone evaluation differs from saved sample");
                    Console.WriteLine("POSE_PROOF revision 1 explicit Run equals Home at 0.06s. Open/Opened/boom only, Closed draft retained.");
                    await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                    That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==1,"Undo wrote or changed key data");
                    await Save();
                }else{
                    await p.Fill(K("action"),"Idle");await p.Wait(next+".disabled&&"+prev+".disabled");
                    await p.Fill(T("seconds"),"0");await At(0,"StillA","Idle");
                    await p.Click(next);await At(1,"StillB","Idle");await p.Wait(next+".disabled");
                    await p.Click(start);await At(0,"StillA","Idle");await p.Click(end);await At(1,"StillB","Idle");
                    That(Frames(store).Count==2,"Unexpected revision");
                }
            }
            if(step!=1)That(host.Results==0,"Unexpected Build");Same(source,original);
        }
        pass("Home adjacent confirmed pose keys, irregular seconds, endpoint and hold, viewer, explicit edit, draft reopen, save, Undo and restart");
    }
    public async Task IndependentJointKeys()
    {
        const string rig="Example.RigAsset::Rig";
        const double middle=.137369;
        string source=Path.Combine(tools.Root,"joint-nav"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        Append(source,"MainBody.celem","import Confectory.RigMotion::Command as Command (string, string, string) -> string;");
        Write(source,"MainBody.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            string Read(string id)=>System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
            string pose=calls.Evaluate.Invoke(Read("Example.RigAsset::Rig"),"Open",.2,false);
            var doc=System.Text.Json.Nodes.JsonNode.Parse(Read("Example.RigAsset::Rig"))!;
            var clip=System.Linq.Enumerable.Single(doc["actions"]!.AsArray(),x=>x!["id"]!.ToString()=="Open")!;
            if(clip["jointTracksV1"]?["boom"] is {} lane){
                double X(double time,bool loop){
                    string sample=calls.Evaluate.Invoke(doc.ToJsonString(),"Open",time,loop);
                    var joints=System.Text.Json.Nodes.JsonNode.Parse(sample)!["joints"]!.AsArray();
                    return System.Linq.Enumerable.Single(joints,j=>j!["id"]!.ToString()=="boom")!["local"]!["translation"]![0]!.GetValue<double>();
                }
                var last=lane["keys"]![1]!;
                double end=last["translation"]![0]!.GetValue<double>();
                if(X(2,false)!=end||X(2,true)!=2)throw new InvalidOperationException("Endpoint or loop mismatch");
                bool loop=clip["loop"]!.GetValue<bool>();
                string sample=calls.Command.Invoke("evaluate",doc.ToJsonString(),System.Text.Json.JsonSerializer.Serialize(new{action="Open",time=2.2}));
                double sampleTime=System.Text.Json.Nodes.JsonNode.Parse(sample)!["time"]!.GetValue<double>();
                if(Math.Abs(sampleTime-(loop ? .2 : 2))>1e-6)throw new InvalidOperationException("Default playback mismatch");
                Console.WriteLine("DEFAULT_PROOF "+sampleTime);
                clip["duration"]=1.99;
                last["frame"]=(int)Math.Floor(1.99*lane["frameRate"]!.GetValue<int>()+.5);
                if(X(1.99,false)!=end)throw new InvalidOperationException("Fractional last frame missed");
                lane["keys"]![0]!["frame"]=3;
                if(X(.01,false)!=2)throw new InvalidOperationException("Early endpoint missed");
                Console.WriteLine("ENDPOINT_PROOF");
            }
            Console.WriteLine("POSE_PROOF "+pose);
            return 0;
            """);
        // An uneven clip with a held tail and duplicate labels. Only the disposable fixture is authored.
        var path=Path.Combine(source,"Rig.celem");
        string text=File.ReadAllText(path);
        var model=Parse(Parse(text.Split("document = ")[1].Split(';')[0]).S());
        var open=model["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
        open["deltas"]![0]!["duration"]=middle;open["deltas"]![1]!["duration"]=1.187654;
        open["duration"]=2;
        foreach(var j in model["joints"]!.AsArray())
            if(j!["id"].S() is "tower" or "boom")j["name"]="Twin";
        File.WriteAllText(path,text.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        string instances=source+"-instances";
        var environment=McpEnvironment();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id="rig",label="Motion keys",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string T(string part)=>C("[data-part=track-"+part+"]");
        string f=Page.State(rig,"document"),views=f+".rigEditor.views",item=C("[data-visual-source='"+rig+"']");
        string Jt(string part)=>C("[data-part=joint-"+part+"]");
        string baseline="",edited="",code="";
        JsonNode Track(string data,string joint)=>Parse(data)["actions"]!.AsArray().Single(x=>x!["id"].S()=="Open")!["jointTracksV1"]![joint]!["keys"]!;
        JsonNode Joint(JsonNode pose,string id)=>pose["joints"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonNode? previous=null;
        for(int step=0;step<4;step++)
        {
            await using var host=await StartHome(config,traceLinux:false,environment:environment);
            await host.ParticipantReply("owner rig "+secret,true);
            string ticket=Convert.ToHexStringLower(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24));
            await host.Command("owner-pair rig "+ticket);
            _=await host.ParticipantReply("participants rig",true);
            await using var p=await browser.NewPage(host.Url+"#launch="+ticket);
            await p.Viewport(1440,960);
            await p.Wait("editors.get('rig')?.ready");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Click(C("#finder-areas [data-area=visual]"));await p.Fill(C("#visual-kind"),"Motion");
            await p.Click(item);await p.Wait(E(f+"?.rigEditor?.navigator"));
            await p.Fill(K("action"),"Open");await p.Fill(K("joint"),"boom");
            async Task<string> Draft()=>(await p.Eval(E(f+".input.value"))).S();
            async Task Save(int rev){
                await p.Wait(E(f+".dirty&&!"+f+".pending"));await p.Click(E(f+".save"));
                await p.Wait(E("!"+f+".dirty&&!"+f+".pending"));That(Frames(store).Count==rev,"Unexpected journal");
            }
            async Task Hit(string element){
                await p.Wait(element+"&&!"+element+".disabled");
                await p.Eval(element+".scrollIntoView({block:'center',inline:'nearest'})");
                var point=await p.Eval("(()=>{let el="+element+",r=el.getBoundingClientRect(),b=el.ownerDocument.defaultView.frameElement.getBoundingClientRect(),x=r.left+r.width/2,y=r.top+r.height/2;return {x:b.left+x,y:b.top+y,hit:el.contains(el.ownerDocument.elementFromPoint(x,y))}})()");
                That(point!["hit"]!.GetValue<bool>(),"Occluded "+element);
                await p.PointerClickAt(point["x"].D(),point["y"].D());
            }
            async Task<JsonNode> Run(int revision){
                var observed=await p.Eval("editors.get('rig').info.revision");
                Console.WriteLine($"Request r{revision}, Home before target selection r{observed}");
                await p.Wait("editors.get('rig').info.revision==="+revision);
                await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
                await p.Click(Q("#run"));
                string job="editors.get('rig').jobs.find(j=>j.revision==="+revision+")";
                await p.Wait(job+"!=null",60);
                string id=(await p.Eval(job+".id")).S();
                await p.Wait("['awaiting-approval','completed','failed','cancelled'].includes("+job+".state)",120);
                if((await p.Eval(job+".state")).S()=="awaiting-approval"){
                    var review=await host.Review(id);await host.Command("approve "+id+" "+review["approval"].S());
                }
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Native Run failed "+host.FailureReason(id));
                string artifact=await host.Artifact(id);
                var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
                var hashes=Directory.GetFiles(artifact,"*.dll",SearchOption.AllDirectories).Order().Select(file=>Path.GetFileName(file)+"="+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))).ToArray();
                string stamp=string.Join(",",hashes);
                That(hashes.Length>0&&(code==""||code==stamp),"DLL mismatch");code=stamp;
                File.WriteAllText(Path.Combine(tools.Evidence,"joint-"+revision+".json"),J(new{hashes,metrics=await p.Eval(job+".diagnostics.cost"),keys=receipt.AsObject().Select(x=>x.Key).ToArray()}));
                var cost=await p.Eval(job+".diagnostics.cost");
                if(revision>0)Console.WriteLine(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("DEFAULT_PROOF ",StringComparison.Ordinal)));
                if(revision>0)That(receipt["stdout"].S().Contains("ENDPOINT_PROOF"),"Endpoint proof missing");
                if(revision>0)That(new[]{"contracts","links","packs","compiledUnits"}.All(k=>cost![k].I()==0),"Motion triggered compilation");
                Console.WriteLine($"revision {revision}, {hashes.Length} DLL, "+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(code))));
                return Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("POSE_PROOF ",StringComparison.Ordinal))[11..]);
            }
            if(step==3){
                var clip=Parse(await Draft())["actions"]!.AsArray().Single(x=>x!["id"].S()=="Open")!;
                That(clip["loop"]!.GetValue<bool>()&&clip["frameRate"].I()==60&&clip["jointTracksV1"]!.AsObject().All(k=>k.Value!["frameRate"].I()==60),"Lost action or lane timing");
                await Hit(Jt("open"));await p.Wait(Jt("rate")+"?.value==='60'&&"+Jt("loop")+"?.checked");
                await Run(5);continue;
            }
            if(step==2){
                const string projectId="rig",home="editors.get('rig')";
                string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
                await using var c=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment));
                await c.Initialize();
                string instanceId=(await c.Tool("confectory_instances",new{}))["instances"]![0]!["instanceId"].S();
                await c.Tool("confectory_connect",new{instanceId});
                await p.Click(Q("#mcp-toggle"));await p.Wait(home+".mcpState!=null");
                await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));
                await p.Wait(home+".mcpState.active&&!"+home+".mcpState.readOnly");
                string scopeId=(await c.Tool("confectory_status",new{}))["scope"]!["id"].S();
                var query=new{projectId,scopeId,motion=true,motionId=rig};
                var discovered=await c.Tool("workspace_list",query);
                var entry=discovered["rigs"]!.AsArray().Single()!;
                var action=entry["actions"]!.AsArray().Single(a=>a!["field"].S()=="Open")!;
                That(entry["canStage"]!.GetValue<bool>()&&!action["loop"]!.GetValue<bool>()&&!discovered.ToJsonString().Contains("translation"),"Scope or projection");
                object Proposal(int rate,int rev)=>new{scopeId,projectId,motion=true,revision=rev,changes=new[]{new{id=entry["id"].S(),field=action["field"].S(),version=entry["version"].I(),value=new{frameRate=rate,loop=true}}}};
                await c.Tool("workspace_stage",Proposal(0,4),error:true);
                await c.Tool("workspace_stage",Proposal(60,3),error:true);
                string task=(await c.Tool("workspace_stage",Proposal(60,4)))["task"].S();
                await p.Wait("!"+home+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+home+".mcpSending&&"+home+".mcpState.proposals.some(x=>x.task==="+J(task)+")");
                await p.Fill(Q("#mcp-proposals"),task);await p.Wait("!"+Q("#mcp-review-open")+".disabled");
                await p.Click(Q("#mcp-review-open"));
                await p.Wait(home+".workerReview?.task==="+J(task)+"&&!"+Q("#worker-review")+".hidden");
                That(Frames(store).Count==4,"Unapproved change");
                var review=(await p.Eval(Q("#worker-group-review")+".textContent")).S();
                That(review.Contains("30 fps")&&review.Contains("60 fps")&&!review.Contains("jointTracksV1"),"Expected action summary");
                await p.Capture(Path.Combine(tools.Evidence,"joint-proposal.png"));
                await p.Click(Q("#worker-approve"));await p.Wait(home+".info.revision===5");
                That((await c.Tool("workspace_list",query))["revision"].I()==5,"Stale motion");
                await p.Click(Q("#mcp-revoke"));await p.Wait("!"+home+".mcpState.active");
                await c.Tool("workspace_list",query,error:true);
                Console.WriteLine("MCP motion settings, invalid/stale rejection, Home review r5 and revoke");continue;
            }
            if(step==0){
                baseline=await Draft();
                previous=await Run(0);
                await Hit(Jt("open"));await Hit(Jt("loop"));await Hit(Jt("add"));
                await p.Fill(Jt("translation-0"),"2");await p.Fill(Jt("degrees-2"),"170");
                await p.Fill(Jt("frame"),"6");await Hit(Jt("add"));await p.Fill(Jt("translation-0"),"8");
                await p.Fill(Jt("degrees-2"),"-170");await p.Fill(Jt("move"),"12");
                await p.Fill(Jt("move"),"0");
                That(Track(await Draft(),"boom")[1]!["frame"].I()==12,"Occupied key overwritten");
                await p.Fill(Jt("frame"),"6");await p.Wait(Jt("translation-0")+".value==='5'");
                await Hit(Jt("add"));await Hit(Jt("remove"));
                await p.Wait(Jt("add")+"!=null");
                await p.Fill(K("joint"),"base");await Hit(Jt("add"));await p.Fill(Jt("translation-1"),"3");
                await p.Fill(K("joint"),"tower");await Hit(Jt("add"));await Hit(Jt("remove"));
                await p.Fill(K("joint"),"boom");await p.Click(Jt("at-12"));
                await p.Capture(Path.Combine(tools.Evidence,"joint-keys.png"));
                edited=await Draft();var restored=Parse(edited);
                That(restored["actions"]!.AsArray().Single(x=>x!["id"].S()=="Open")!.AsObject().Remove("loop"),"Loop did not persist");
                restored["actions"]!.AsArray().Single(x=>x!["id"].S()=="Open")!.AsObject().Remove("jointTracksV1");
                That(JsonNode.DeepEquals(restored,Parse(baseline))&&Frames(store).Count==0,"Leak or source changed");
                await Save(1);
                string good=await Draft();
                foreach(string bad in new[]{good.Replace("\"boom\":{\"frameRate\"","\"absent\":{\"frameRate\""),good.Replace("\"frame\":12,","\"frame\":0,"),good.Replace("\"frame\":12,","\"frame\":61,")}){
                    That(bad!=good,"Invalid test");await p.Fill(E(f+".input"),bad);
                    await p.Click(E(f+".save"));await p.Wait(E("!"+f+".pending&&"+f+".dirty"));
                    That(Frames(store).Count==1,"Invalid frame committed");await p.Click(E(f+".reset"));
                }
                Console.WriteLine("Saved 3 lanes, insert/move/remove + invalid joint, duplicate and outside clip rejected");
            }else{
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(edited)),"Restart");
                await p.Click(T("load"));await p.Wait(T("time")+".max==='2'");
                await p.Fill(T("seconds"),"0.2");await p.Wait(E(views+".every(v=>!v.busy&&v.value?.pose?.time===0.2)"));
                var sample=await p.Eval(E(views+"[1].value.pose"));
                var actual=await Run(1);
                That(JsonNode.DeepEquals(sample,actual),"Independent runtime vs Home");
                var boom=Joint(actual,"boom");
                That(boom["local"]!["translation"]![0].D()==5&&Math.Abs(boom["local"]!["rotation"]![2].D()-1)<1e-5,"Interpolation");
                That(Math.Abs(boom["worldPosition"]![1].D()-4.2)<1e-5&&Math.Abs(boom["worldPosition"]![0].D()-4)<1e-5,"Hierarchy");
                foreach(var id in new[]{"clamp","counterweight"})
                    That(JsonNode.DeepEquals(Joint(previous!,id)["local"],Joint(actual,id)["local"]),"Other local affected");
                Console.WriteLine("Home = runtime: boom local X=5 / rotation 180 / world (4,4.2) / sibling and descendant local unchanged");
                await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline)),"Undo failed");
                await Save(2);await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(edited)),"Redo failed");await Save(3);
                await PeerChecks();
                var changed=await Run(4);That(Joint(changed,"boom")["local"]!["translation"]![0].D()==5.5,"Unpublished key");
            }
            Same(source,original);
            async Task PeerChecks(){
                string G(string name)=>Q("[data-part=joint-"+name+"]");
                async Task<Page> Join(string role){
                    var invite=await host.ParticipantReply("invite rig "+role+"Name "+role,true);
                    var other=await browser.NewPage(host.Url+"project/rig/");
                    await other.Fill(Q("#token"),invite["invitation"].S());await other.Click(Q("#join"));
                    await other.Wait("connected");await other.Open(rig);await other.Fill(Q("[data-part=rig-action]"),"Open");
                    await other.Fill(Q("[data-part=rig-joint]"),"boom");return other;
                }
                await using(var viewer=await Join("viewer")){
                    await viewer.Wait(G("translation-0")+".disabled&&!"+f+".canWrite");
                }
                await using var peer=await Join("editor");
                await peer.Fill(G("translation-0"),"21");
                int oldVersion=(await peer.Eval(f+".saved.version")).I();
                await p.Click(Jt("at-12"));await p.Fill(Jt("translation-0"),"9");
                await Save(4);
                await peer.Wait(f+".dirty&&"+f+".base==="+f+".saved.version&&"+f+".base==="+(oldVersion+1));
                var result=Track((await peer.Eval(f+".input.value")).S(),"boom");
                That(result[0]!["translation"]![0].D()==21&&result[1]!["translation"]![0].D()==9,"Independent merge failed");
                That(Track(await Draft(),"boom")[0]!["translation"]![0].D()==2,"Draft leaked");
                await p.Click(Jt("at-0"));await p.Fill(Jt("translation-0"),"33");await p.Click(E(f+".save"));
                await peer.Wait(f+".incoming!=null");await peer.Click(f+".deny");
                await p.Wait(E(f+".dirty&&!"+f+".pending"));That(Frames(store).Count==4,"Overlapping key committed");
                Console.WriteLine("Reader denied, independent same-joint key merged, same-key denial preserved both drafts; undo/redo r2-r3");
            }
        }
        pass("Joint timeline, interpolation, independent runtime, isolated drafts, journal and permissions");
    }
}
