using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task PictureKeyPair()=>PictureInsertion(false);
    public Task PictureKeyAdjust()=>PictureInsertion(true);
    public Task MotionCreate()=>PictureInsertion(false,true);
    public Task MultiMotion()=>PictureInsertion(false,true,true);
    async Task PictureInsertion(bool adjust,bool create=false,bool multi=false)
    {
        const string rig="Example.RigAsset::Rig",render="Example.RigAsset::Render",editor="editors.get('pair')";
        string source=Path.Combine(tools.Root,multi?"multiple-motions":create?"new-motion":adjust?"adjust":"keypair"),config=source+".json";
        var fixture=await PictureFixture(source,true,verifyEnd:true,alias:!create,sameNames:adjust||create,create:create,multi:multi);
        File.WriteAllText(config,J(new{projects=new[]{new{id="pair",label="Picture Key",root=source,store=fixture.Store,projectFile=Path.Combine(source,"project.cproj"),approval=fixture.Approval}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>Q("iframe[data-project=pair]")+".contentWindow.eval("+J(js)+")";
        string F(string css)=>E(Q(css));
        string C(string part)=>F("[data-part="+part+"]");
        string a=Page.State(rig,"document"),b=Page.State(render,"document"),v=a+".rigEditor.views[0]";
        string red="",blue="",before="",art="",after="",mapped="";
        var samples=new List<JsonNode>();
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        var collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config+".shared",J(new{projects=new[]{new{id="pair",label="Shared",root=source,store=fixture.Store+"-shared",projectFile=Path.Combine(source,"project.cproj"),approval=fixture.Approval,collaborationOwnerHash}}}));
        await using(var shared=await StartHome(config+".shared")){
            await shared.ParticipantReply("owner pair "+secret,true);
            var invite=await shared.ParticipantReply("invite pair Reader viewer",true);
            await using var viewer=await browser.NewPage(shared.Url+"project/pair/");
            await viewer.Fill(Q("#token"),invite["invitation"].S());await viewer.Click(Q("#join"));await viewer.Wait("connected");
            if(multi)That(await Api(viewer,"/project/pair/api/rig/motion-owners")==403&&
                await Api(viewer,"/project/pair/api/rig/key-pair?undo=false&source="+rig)==403,"Viewer obtained owner assets");
            var first=new{id=rig,field="document",version=1};
            That(await Api(viewer,"/project/pair/api/rig/key-pair?undo=false")==403&&
                await Api(viewer,"/project/pair/api/rig/key-pair?undo=true")==403&&
                await Api(viewer,"/project/pair/api/propose",new{first.id,first.field,first.version,saveGroup=new[]{first,new{id=render,field="document",version=1}}})==403,
                "Viewer could inspect/prepare a paired change");
            Console.WriteLine("Pair viewer plan, undo and proposal denied");
        }
        var clip=new NewMotionChecks(multi);
        for(int passIndex=0;passIndex<(create?4:3);passIndex++){
            await using var host=await StartHome(config);
            await using var p=await browser.NewPage(host.Url);
            await p.Viewport(1440,1000);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!"+Q("#catalog")+".hidden");
            await p.Click(Q("[data-open-project=pair]"));await p.Wait(editor+"?.ready");
            async Task Open(string id){
                if((await p.Eval(F("#finder")+".hidden"))!.GetValue<bool>())await p.Click(F("#finder-toggle"));
                await p.Click(F("#finder-areas [data-area=visual]"));await p.Fill(F("#visual-kind"),"Motion");
                await p.Click(F("[data-visual-source='"+id+"']"));
                await p.Wait(E(Page.State(id,"document")+"?.rigEditor"));
            }
            async Task<string> Read(string f)=>(await p.Eval(E(f+".saved.value"))).S();
            async Task<JsonNode> Sample(string action,string seconds,string resource){
                await p.Click(E(v+".refresh"));await p.Wait(E("!"+v+".busy&&"+v+".value"));
                await p.Fill(E(v+".action"),action);await p.Fill(E(v+".time"),seconds);
                await p.Wait(E("!"+v+".busy&&"+v+".value?.action==="+J(action)+"&&"+v+".value.pose.time==="+seconds+"&&"+v+".value.picture.picture.id==="+J(resource)+"&&!"+v+".image.hidden&&"+v+".image.naturalWidth===2"));
                return (await p.Eval(E(v+".value")))!;
            }
            async Task Promote(string key){
                await p.Fill(C("rig-key-id"),key);await p.Click(C("rig-promote"));
            }
            async Task Choose(string action,string resource){
                var button=F("[data-key-track="+action+"]");
                await p.Click(button);await p.Click(F("[data-source-id='"+resource+"']"));
                await p.Click(F("[data-source-apply]"));await p.Wait(button+".title==="+J(resource));
            }
            async Task Confirm(int revision){
                await p.Click(C("key-pair-save"));
                await p.Wait("!"+F("[data-key-pair]")+"||"+C("key-pair-cancel")+"?.disabled===false");
                if((await p.Eval("!!"+F("[data-key-pair]")))!.GetValue<bool>())
                    throw new InvalidOperationException("Pair save failed "+(await p.Eval(F("[data-key-pair] small")+".textContent")).S());
                await p.Wait(E(a+".saved.revision==="+revision+"&&"+b+".saved.revision==="+revision));
                That(Frames(fixture.Store).Count==revision,"Unexpected journal count");
            }
            if(passIndex==0){
                async Task<string> Import(int revision,byte r,byte z){
                    string folder=Path.Combine(tools.Root,"color"+revision);Directory.CreateDirectory(folder);
                    string path=Path.Combine(folder,"Twin.png");File.WriteAllBytes(path,PicturePng(r,0,z));
                    await p.ChooseFile("#resource-file",path);await p.Wait(editor+".resourceDraft!=null");
                    string id=(await p.Eval(editor+".resourceDraft.id")).S();
                    await p.Click(Q("#resource-import"));await p.Wait(editor+".resources.revision==="+revision+"&&!"+editor+".resourceDraft");return id;
                }
                await p.Click(Q("#resource-toggle"));await p.Wait(editor+".resources");
                red=await Import(1,255,0);blue=await Import(2,0,255);
                That(red!=blue,"Duplicate fixture ID");await p.Click(Q("#resource-close"));
                await Open(render);await p.Click(C("picture-load"));await p.Wait(C("picture-still")+"?.options.length===3");
                That((await p.Eval(E(b+".rigEditor.pictureChoices.resources.filter(item=>item.name==='Twin.png').length"))).I()==2,"Expected same-name managed pictures");
                foreach(string action in create?new[]{"Open"}:new[]{"Open","Twin","Idle"}){
                    await p.Fill(C("picture-action"),action);await p.Fill(C("picture-initial"),action=="Twin"?blue:red);
                    await p.Click(C("picture-add-track"));
                }
                await p.Click(E(b+".save"));await p.Wait(E("!"+b+".dirty&&!"+b+".pending"));art=await Read(b);
                That(Parse(art)["object"]!["pictureTracks"]!.AsArray().Count==(create?1:3),"Missing alias");
                await Open(rig);before=await Read(a);
                var unauthorized=await p.Eval("fetch('/project/pair/api/rig/key-pair?undo=false').then(r=>r.status)");
                That(unauthorized.I() is 401 or 403,"Anonymous group access");
                if(create){
                    if(multi){await Open("Example.RigAsset::Art");await Open("Example.RigAsset::Other");}
                    await clip.Create(p,a,b,before,art,red,blue,fixture.Store,host,Confirm,Read);
                    Same(source,fixture.Original);continue;
                }
                await p.Fill(C("rig-action"),"Open");
                await Sample("Open","1",red);await Promote("Boundary");
                await p.Wait(E(a+".rigEditor.keyStatus.textContent.includes('키 사이')"));
                foreach(string time in new[]{"0.25","0.5","0.75","1"})samples.Add(await Sample("Open",time,red));
                await Sample("Open","0.5",red);await Promote("Opened");
                await p.Wait(E(a+".rigEditor.keyStatus.textContent.includes('고유')"));
                await p.Fill(C("picture-action"),"Open");await p.Fill(C("picture-frame-0"),blue);
                var dirty=(await p.Eval(E(b+".input.value"))).S();
                await Promote("Half");await p.Wait(F("[data-key-pair] small")+".textContent.includes('초안')");
                await p.Click(C("key-pair-cancel"));That((await p.Eval(E(b+".input.value"))).S()==dirty&&dirty!=art,"Other draft lost");
                await p.Click(E(b+".reset"));await p.Wait(E("!"+b+".dirty"));
                await Promote("Half");await Choose("Open",blue);
                if(adjust){
                    await p.Fill(C("key-joint"),"tower");await p.Fill(C("key-translation-2"),"5.5");
                    await p.Wait(C("key-joint")+".disabled");
                }
                That((await p.Eval(C("key-pair-save")+".disabled&&!"+F("[data-key-track=Idle]")))!.GetValue<bool>(),"Partial selection accepted");
                await p.Click(C("key-pair-cancel"));
                That(Frames(fixture.Store).Count==1&&await Read(a)==before&&await Read(b)==art&&host.Results==0,"Cancel saved or ran");
                Console.WriteLine("Pair r1 three tracks, anonymous denial, endpoint and duplicate rejected, dirty Render preserved, missing Twin blocks Save, cancel clean");
                await Promote("Half");await Choose("Open",blue);await Choose("Twin",red);
                if(adjust){
                    string select=C("key-joint"),canvas=F("[data-key-pair] [data-authored-plane=front]");
                    await p.Wait(select+".textContent.includes('Twin · boom')&&"+select+".textContent.includes('Twin · tower')");
                    await p.Fill(select,"boom");
                    async Task<string> Image()=>(await p.Eval(canvas+".toDataURL()")).S();
                    var original=await Image();
                    await p.Fill(C("key-translation-0"),"2.75");
                    That(await Image()!=original,"Translation did not repaint");
                    await p.Fill(C("key-rotation-2"),"30");await p.Fill(C("key-scale-0"),"1.25");
                    await p.Click(C("key-reset"));
                    That(await Image()==original&&(await p.Eval(select+".disabled===false&&"+C("key-translation-0")+".valueAsNumber===1&&"+C("key-scale-0")+".valueAsNumber===1"))!.GetValue<bool>(),"Reset changed sampled pose");
                    foreach(var (key,n) in new[]{("translation-0","10001"),("rotation-2","100001"),("scale-0","0"),("scale-0","")}){
                        string axis=C("key-"+key);
                        await p.Fill(axis,n);await p.Wait(C("key-pair-save")+".disabled&&"+axis+".getAttribute('aria-invalid')==='true'");
                        That(await Image()==original,"Invalid adjustment repainted");
                        await p.Eval(axis+".focus()");await p.Escape();
                        await p.Wait("!"+C("key-pair-save")+".disabled");
                    }
                    await p.Fill(C("key-translation-0"),"2.75");
                    var moved=await Image();await p.Fill(C("key-rotation-2"),"30");
                    var rotated=await Image();await p.Fill(C("key-scale-0"),"1.25");
                    That(moved!=original&&rotated!=moved&&await Image()!=rotated&&await Read(a)==before&&await Read(b)==art&&
                        (await p.Eval(E("!"+a+".dirty&&!"+b+".dirty")))!.GetValue<bool>()&&Frames(fixture.Store).Count==1&&host.Results==0,"Preview wrote or failed to update");
                    Console.WriteLine("Adjust private boom among Twin joints, dialog reset, invalid TRS and blank rejected, XYZ preview changed, no Save or Run");
                }
                await Confirm(2);after=await Read(a);mapped=await Read(b);
                string half=F("[data-picture-frame='"+Parse(mapped)["object"]!["pictureTracks"]![0]!["frames"]![1]!["id"].S()+"']");
                await p.Wait(half+"?.textContent.includes('Half · 0.5s')");
                await p.Click(half+".querySelector('[data-part=picture-pose]')");
                await p.Wait(C("rig-pose")+".value==='Half'");
                await p.Click(C("picture-return"));
                await p.Wait(E("document.activeElement==="+Q("[data-part=picture-frame-1]")));
                Console.WriteLine("Pair open Render list updated at 0.5 s, Half round trip to frame with focus, two managed Twin.png");
                var changed=Parse(after);var poses=changed["actions"]![1]!["keyPoses"]!.AsArray();
                That(poses[1]!["id"].S()=="Half","Wrong inserted key");
                foreach(var j in samples[1]["pose"]!["joints"]!.AsArray()){
                    var actual=poses[1]!["transforms"]![j!["id"].S()]!;
                    if(adjust&&j["id"].S()=="boom"){
                        var q=actual["rotation"]!.AsArray();
                        That(actual["translation"]![0].D()==2.75&&actual["scale"]![0].D()==1.25&&
                             Math.Abs(q[2].D()-Math.Sin(Math.PI/12))<1e-10&&Math.Abs(q[3].D()-Math.Cos(Math.PI/12))<1e-10,
                             "Wrong selected joint transform");
                    }else That(JsonNode.DeepEquals(j["local"],actual),"Wrong captured transform");
                }
                poses.RemoveAt(1);changed["actions"]![1]!["deltas"]=Parse(before)["actions"]![1]!["deltas"]!.DeepClone();
                That(JsonNode.DeepEquals(changed,Parse(before)),"Old Rig changed");
                var images=Parse(mapped);
                foreach(var track in images["object"]!["pictureTracks"]!.AsArray().Take(2)){
                    var frames=track!["frames"]!.AsArray();
                    That(frames[1]!["keyPose"].S()=="Half"&&frames[1]!["picture"]!["id"].S()==(track["action"].S()=="Open"?blue:red),"Picture swapped");
                    frames.RemoveAt(1);
                }
                That(JsonNode.DeepEquals(images,Parse(art)),"Old frame or Idle changed");
                var stale=await p.Eval(E("(async()=>{const d=await call('/api/rig/key-pair?undo=false');d.targets[1].version--;return call('/api/propose',{...d.targets[0],saveGroup:d.targets}).then(()=>0,e=>e.status)})()"));
                That(stale.I()==409&&Frames(fixture.Store).Count==2,"Stale pair accepted");
                Console.WriteLine("Pair r2 exact Half, Open blue + Twin red, previous frames and Idle retained, stale Render version 409");
            }else{
                await Open(render);await Open(rig);
                if(create){
                    await clip.Reopen(passIndex,p,a,b,red,blue,host,Confirm,Read,Sample,Promote,Choose);
                    Same(source,fixture.Original);continue;
                }
                if(passIndex==2){
                    That(await Read(a)==before&&await Read(b)==art&&Frames(fixture.Store).Count==3,"Pair Undo restart");
                    await Sample("Open","0.5",red);await Sample("Twin","0.5",blue);
                    Console.WriteLine("Pair restart r3 exact original bytes and previous held pictures");
                    // Submit through the real group protocol against the restored
                    // basis. Neither a partial alias nor an unrelated change fits.
                    var refused=await p.Eval(E($$"""
                        (async()=>{
                          const {targets}=await call('/api/rig/key-pair?undo=false');
                          const attempts=[
                            (r,d)=>d.object.pictureTracks[1].frames.splice(1,1),
                            (r,d)=>d.object.pictureTracks[0].frames[1].picture.hash='0'.repeat(64),
                            (r,d)=>d.object.pictureTracks[0].frames[1].id=d.object.pictureTracks[1].frames[1].id,
                            (r,d)=>r.actions[1].deltas[0].easing[1]=0.3,
                            (r,d)=>r.actions[1].keyPoses[1].transforms.tower.translation[0]=42,
                            (r,d)=>r.actions[1].keyPoses[1].transforms.boom.scale[0]=0,
                            (r,d)=>r.actions[1].keyPoses[1].transforms.boom.rotation=[0,0,0,0],
                            (r,d)=>r.actions[0].keyPoses[0].transforms.boom.scale[0]=2
                          ];
                          const adjustment={{J(adjust)}};
                          if(adjustment)attempts.push(()=>{},()=>{},()=>{});
                          for(const [i,corrupt] of attempts.entries()){
                            const rig=JSON.parse({{J(after)}}),render=JSON.parse({{J(mapped)}});
                            corrupt(rig,render);
                            const {proposal}=await call('/api/propose',{...targets[0],saveGroup:targets});
                            const saveGroup=targets.map((t,i)=>({...t,value:JSON.stringify(i?render:rig)}));
                            const poseJoint=adjustment?(i<attempts.length-3?'boom':[undefined,'tower','unknown'][i-attempts.length+3]):undefined;
                            const code=await call('/api/submit',{...saveGroup[0],saveGroup,proposal,poseJoint}).then(()=>0,e=>e.status);
                            if(code!==409)return false;
                          }
                          return true;
                        })()
                        """));
                    That(refused!.GetValue<bool>()&&Frames(fixture.Store).Count==3,"Corrupt pair partially saved");
                    await p.Click(C("rig-pair-undo"));await p.Wait("!"+C("key-pair-save")+".disabled");await Confirm(4);
                    That(await Read(a)==after&&await Read(b)==mapped,"Redo bytes");
                    await p.Click(C("rig-pair-undo"));await p.Wait("!"+C("key-pair-save")+".disabled");await Confirm(5);
                    That(await Read(a)==before&&await Read(b)==art,"Undo bytes");
                    Console.WriteLine("Pair incomplete alias, wrong hash, duplicate frame, changed easing, wrong new pose and unrelated key rejected. r4 redo and r5 undo exact.");
                    continue;
                }
                That(await Read(a)==after&&await Read(b)==mapped,"Pair restart");
                var displayed=new List<JsonNode>();
                double max=0;int i=0;
                foreach(string time in new[]{"0.25","0.5","0.75","1"}){
                    bool middle=i is 1 or 2;
                    var open=await Sample("Open",time,middle?blue:red);
                    var twin=await Sample("Twin",time,middle?red:blue);
                    That(JsonNode.DeepEquals(open["pose"],twin["pose"]),"Alias drift");
                    var joints=open["pose"]!["joints"]!.AsArray();
                    for(int k=0;k<joints.Count;k++){
                        var joint=joints[k]!;
                        if(adjust&&i<3&&(joint["id"].S() is "boom" or "clamp")){
                            if(joint["id"].S()=="boom"){
                                double x=joint["local"]!["translation"]![0].D();
                                That(i==1?x==2.75:x>1&&x<2.75,"Expected interpolation into and out of the adjusted key");
                            }
                            continue;
                        }
                        for(int n=0;n<16;n++)max=Math.Max(max,Math.Abs(joint["worldMatrix"]![n].D()-samples[i]["pose"]!["joints"]![k]!["worldMatrix"]![n].D()));
                    }
                    displayed.Add(open);displayed.Add(twin);i++;
                }
                That(max<.00001,"Curve or pose drift "+max);
                await p.Fill(C("rig-mode"),"bind");await p.Fill(C("rig-joint"),"boom");await p.Fill(C("rig-bind-translation-0"),"9.25");
                await p.Wait(E(a+".dirty"));await p.Click(C("rig-pair-undo"));await p.Wait(F("[data-key-pair] small")+".textContent.includes('초안')");
                await p.Click(C("key-pair-cancel"));await p.Wait(E(a+".dirty"));
                await p.Click(Q("#run"));await p.Wait(editor+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string job=(await p.Eval(editor+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var receipt=await host.Review(job);That(receipt["revision"].I()==2,"Approval scope");
                await host.Command("approve "+job+" "+receipt["approval"].S());
                await p.Wait(editor+".jobs.some(j=>j.state==='completed')",180);
                var output=Parse(File.ReadAllText(Path.Combine(await host.Artifact(job),"reconstruction-receipt.json")))["stdout"].S().Split('\n');
                var runtime=output.Where(x=>x.StartsWith("MOTION_SAMPLE ")).Select(x=>Parse(x[14..])).ToArray();
                var frames=output.Where(x=>x.StartsWith("MOTION_FRAME ")).Select(x=>Parse(x[13..])).ToArray();
                That(runtime.Length==4&&frames.Length==8,"Missing runtime samples");
                for(i=0;i<8;i++)That(JsonNode.DeepEquals(frames[i],displayed[i]["picture"])&&JsonNode.DeepEquals(runtime[i/2],displayed[i]["pose"]),"Runtime sample "+i);
                Console.WriteLine($"Pair approved r2 4 poses / 8 images equal Home, private 9.25 excluded, max preserved matrix difference {max}");
                await p.Click(E(a+".reset"));await p.Wait(E("!"+a+".dirty"));await p.Click(C("rig-pair-undo"));
                await p.Wait("!"+C("key-pair-save")+".disabled");await Confirm(3);
            }
            Same(source,fixture.Original);
        }
        Same(source,fixture.Original);
        pass(multi?"Two explicit approved Rig and Render owners, targeted Motion Save/Undo and execution":create?"New Motion on admitted Rig, paired creation, middle key, restart and approved Play":(adjust?"Adjusted joint and protected siblings. ":"")+"Home paired pose insertion, aliases, verified PNGs, confirmed Run, undo and restarts");
    }
}
