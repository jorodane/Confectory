using System.Globalization;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    sealed class NewMotionChecks(bool multi)
    {
        const string rig="Example.RigAsset::Rig";
        string created="",linked="",extended="",mapped="";
        static string Q(string css)=>"document.querySelector("+J(css)+")";
        static string E(string js)=>Q("iframe[data-project=pair]")+".contentWindow.eval("+J(js)+")";
        static string F(string css)=>E(Q(css));
        static string C(string part)=>F("[data-part="+part+"]");
        static string N(string part)=>C("new-motion-"+part);
        static string End(string part)=>F("[data-endpoint=End] [data-part=key-"+part+"]");

        public async Task Create(Page p,string a,string b,string before,string art,string red,string blue,string store,
            HomeHost host,Func<int,Task> confirm,Func<string,Task<string>> read)
        {
            string Target(string part)=>E(a+".rigEditor.panel.querySelector('[data-part="+part+"]')");
            var make=Target("rig-create-motion");var save=C("key-pair-save");
            string Drawing(string part)=>E(b+".rigEditor.panel.querySelector('[data-part="+part+"]')");
            await p.Fill(Drawing("picture-action"),"Open");await p.Fill(Drawing("picture-frame-0"),blue);
            var pending=await p.Eval(E(b+".input.value"));
            string other=Page.State("Example.RigAsset::Other","document"),otherArt=Page.State("Example.RigAsset::Art","document");
            string otherRig="",otherFrames="",privateText="";
            string Other(string part)=>E(other+".rigEditor.panel.querySelector('[data-part="+part+"]')");
            async Task Start(){
                if(!multi){await p.Click(make);return;}
                await p.Click(Other("rig-create-motion"));await p.Wait(C("motion-owner")+"?.options.length===3");
                await p.Fill(C("motion-owner"),rig);await p.Click(C("motion-owner-open"));
            }
            if(multi){
                otherRig=await read(other);otherFrames=await read(otherArt);
                await p.Click(Other("rig-create-motion"));await p.Wait(C("motion-owner")+"?.options.length===3");
                That((await p.Eval(C("motion-owner")+".textContent.split('Twin').length")).I()==3,"Duplicate display descriptions");
                await p.Fill(C("motion-owner"),"Example.RigAsset::Other");await p.Click(C("motion-owner-open"));
                await p.Wait(N("rig")+"?.value==='Example.RigAsset::Other'");
                await p.Click(C("key-pair-cancel"));
                await p.Fill(Other("rig-mode"),"bind");await p.Fill(Other("rig-joint"),"tower");
                await p.Fill(Other("rig-bind-translation-0"),"6");await p.Wait(E(other+".dirty"));
                privateText=(await p.Eval(E(other+".input.value"))).S();
                var scoped=await p.Eval(E("""
                    (async()=>{
                        const url='/api/rig/key-pair?undo=false';
                        for(const suffix of ['','&source=foreign::Rig','&source=Example.RigAsset::Art'])
                            if(await call(url+suffix).then(()=>0,e=>e.status)!==403)return false;
                        const one=await call(url+'&source=Example.RigAsset::Rig');
                        const two=await call(url+'&source=Example.RigAsset::Other');
                        if(two.targets[1].id!=='Example.RigAsset::Art'||one.targets[1].id!=='Example.RigAsset::Render')return false;
                        const mixed=[one.targets[0],two.targets[1]];
                        if(!await call('/api/propose',{...mixed[0],saveGroup:mixed}).then(()=>false,e=>[400,403,409].includes(e.status)))return false;
                        const pose=await call('/api/rig/preview',{id:two.targets[0].id,action:'Open',time:0,loop:false,plane:'front'});
                        return pose.pose.rig==='Second'&&pose.pose.joints.find(j=>j.id==='boom').local.translation[0]===7;
                    })()
                    """));
                That(scoped!.GetValue<bool>(),"Owner mismatch or ambiguous lookup");
                Console.WriteLine("Multi both Twin targets, Other/Art Open X7, cancel and cross-pair denial");
            }
            await Start();await p.Wait(F("[data-key-pair] small")+".textContent.includes('초안')");
            await p.Click(C("key-pair-cancel"));
            That((await p.Eval(E(b+".input.value"))).S()==pending.S()&&pending.S()!=art,"Render draft");
            await p.Click(E(b+".reset"));await p.Wait(E("!"+b+".dirty"));
            async Task SetUp(){
                await Start();await p.Wait(N("rig")+"?.options.length===2");
                if(multi)await p.Wait(N("rig")+".disabled&&"+N("rig")+".value==="+J(rig));
                else await p.Fill(N("rig"),rig);
                await p.Fill(N("id"),"Rise");
                await p.Fill(N("name"),"access compartment"); // identical to Open
                await p.Fill(N("duration"),"2");
                await p.Fill(N("Start"),"Open/Closed");await p.Fill(N("End"),"Open/Opened");
                await p.Fill(End("joint"),"boom");await p.Fill(End("translation-0"),"3");
                foreach(var (key,id) in new[]{("Start",red),("End",blue)}){
                    That((await p.Eval(save+".disabled"))!.GetValue<bool>(),"Incomplete pictures");
                    string pick=F("[data-endpoint-picture="+key+"]");
                    await p.Click(pick);await p.Click(F("[data-source-id='"+id+"']"));await p.Click(F("[data-source-apply]"));
                    await p.Wait(pick+".title==="+J(id));
                }
                await p.Wait("!"+save+".disabled");
            }
            await SetUp();
            foreach(var (part,value) in new[]{("duration",""),("duration","0.009"),("duration","601"),("id","Open"),("id","Bad ID"),("name"," ")}){
                await p.Fill(N(part),value);
                That((await p.Eval(save+".disabled"))!.GetValue<bool>(),"Invalid "+part);
                await p.Fill(N(part),part=="id"?"Rise":part=="name"?"access compartment":"2");
            }
            await p.Click(C("key-pair-cancel"));
            That(await read(a)==before&&await read(b)==art&&host.Results==0&&Frames(store).Count==1,"Cancel mutated");
            await SetUp();await confirm(2);
            created=await read(a);linked=await read(b);
            await p.Wait(Target("rig-action")+".value==='Rise'&&"+Target("rig-pose")+".value==='Start'");
            var model=Parse(created);var list=model["actions"]!.AsArray();var action=list.Last()!;
            list.RemoveAt(list.Count-1);
            var obj=Parse(linked);var visual=obj["object"]!;
            var frames=visual["pictureTracks"]!.AsArray().Last()!["frames"]!.AsArray();
            var link=visual["actions"]!.AsArray().Single()!;
            That(link["id"].S()=="Rise"&&link["motion"].S()=="Rise"&&action["id"].S()=="Rise"&&
                action["meaning"].S()==model["actions"]![1]!["meaning"].S()&&action["deltas"]![0]!["duration"].D()==2&&
                frames[0]!["picture"]!["id"].S()==red&&frames[1]!["picture"]!["id"].S()==blue,"Motion identity or links");
            visual.AsObject().Remove("actions");visual["pictureTracks"]!.AsArray().RemoveAt(1);
            That(JsonNode.DeepEquals(model,Parse(before))&&JsonNode.DeepEquals(obj,Parse(art)),"Old Motion, skeleton or track changed");
            var ends=action["keyPoses"]!;var old=model["actions"]![1]!["keyPoses"]!;
            That(ends[1]!["transforms"]!["boom"]!["translation"]![0].D()==3,"Endpoint edit");
            ends[1]!["transforms"]!["boom"]!["translation"]![0]=1;
            for(int i=0;i<2;i++)That(JsonNode.DeepEquals(ends[i]!["transforms"],old[i]!["transforms"]),"Wrong pose origin");
            await p.Click(Target("rig-pair-undo"));await p.Wait(F("[data-key-pair]")+".textContent.includes('제거 Rise')");
            await confirm(3);That(await read(a)==before&&await read(b)==art,"Creation Undo");
            Console.WriteLine("Create r2 Rise same meaning as Open, selected full endpoints and Twin.png, duration/id guards, draft/cancel intact, exact r3 Undo");
            var safe=await p.Eval(E($$"""
                (async()=>{
                    const {targets}=await call('/api/rig/key-pair?undo=false&source=Example.RigAsset::Rig');
                    const stale=structuredClone(targets);stale[1].version--;
                    if(await call('/api/propose',{...stale[0],saveGroup:stale}).then(()=>0,e=>e.status)!==409)return false;
                    for(const change of [
                      (r,o,p)=>p.owner='Example.RigAsset::Other',
                      (r,o,p)=>p.rig='Second',
                      (r,o,p)=>p.start.key='Absent',
                      (r,o,p)=>p.end.joint='tower',
                      (r,o)=>r.actions[0].meaning='overwritten',
                      (r,o)=>r.actions.at(-1).deltas[0].duration=.005,
                      (r,o)=>o.pictureTracks.at(-1).frames[0].picture.hash='0'.repeat(64),
                      (r,o)=>o.pictureTracks.at(-1).frames[1].keyPose='Absent',
                      (r,o)=>{r.actions.at(-1).id=o.actions[0].id=o.actions[0].motion=o.pictureTracks.at(-1).action='Open';}
                    ]){
                        const r=JSON.parse({{J(created)}}),d=JSON.parse({{J(linked)}});
                        const createMotion={owner:targets[0].id,rig:r.id,start:{action:'Open',key:'Closed'},end:{action:'Open',key:'Opened',joint:'boom'} };
                        change(r,d.object,createMotion);
                        const {proposal}=await call('/api/propose',{...targets[0],saveGroup:targets});
                        const saveGroup=targets.map((x,i)=>({...x,value:JSON.stringify(i?d:r)}));
                        if(await call('/api/submit',{...saveGroup[0],proposal,saveGroup,createMotion}).then(()=>0,e=>e.status)!==409)return false;
                    }
                    return true;
                })()
                """));
            That(safe!.GetValue<bool>()&&Frames(store).Count==3,"Partial or invalid creation");
            await p.Click(Target("rig-pair-undo"));await confirm(4);
            That(await read(a)==created&&await read(b)==linked&&host.Results==0,"Restored IDs or unexpected run");
            if(multi){
                That(otherRig==await read(other)&&otherFrames==await read(otherArt)&&
                    privateText==(await p.Eval(E(other+".input.value"))).S(),"Other rig, render or draft changed");
                Console.WriteLine("Multi Other/Art originals and local bind draft retained after Save/Undo/restore");
            }
            Console.WriteLine("Create stale and nine invalid submissions rejected, exact r4 restore including stable frame IDs");
        }

        public async Task Reopen(int step,Page p,string a,string b,string red,string blue,HomeHost host,Func<int,Task> confirm,
            Func<string,Task<string>> read,Func<string,string,string,Task<JsonNode>> sample,Func<string,Task> promote,Func<string,string,Task> choose)
        {
            That(await read(a)==(step==2?extended:created)&&await read(b)==(step==2?mapped:linked),"Restart documents");
            await p.Fill(C("rig-action"),"Rise");
            string v=a+".rigEditor.views[0]";
            if((await p.Eval(E(v+".loop.checked")))!.GetValue<bool>())await p.Click(E(v+".loop"));
            await p.Wait(E("!"+v+".busy"));
            static double X(JsonNode value)=>value["pose"]!["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["local"]!["translation"]![0].D();
            if(step!=2){
                That(X(await sample("Rise","0",red))==1&&X(await sample("Rise","2",blue))==3&&
                    Math.Abs(X(await sample("Rise","1",red))-2)<1e-5,"Missing linear middle");
                if(step==3){
                    Console.WriteLine("Create r6 middle key Undo kept new action and endpoint picture IDs after restart");
                    return;
                }
                await promote("Peak");
                await p.Fill(C("key-joint"),"boom");await p.Fill(C("key-translation-0"),"2.5");
                await choose("Rise",blue);await confirm(5);extended=await read(a);mapped=await read(b);
                var frames=Parse(mapped)["object"]!["pictureTracks"]![1]!["frames"]!.AsArray();
                That(frames[1]!["keyPose"].S()=="Peak","Middle key");frames.RemoveAt(1);
                That(JsonNode.DeepEquals(frames,Parse(linked)["object"]!["pictureTracks"]![1]!["frames"]),"Endpoint frames changed");
                Console.WriteLine("Create restart r4 copied keys X 1/2/3, r5 Peak X 2.5 + blue, old frame IDs intact");
                return;
            }
            var views=new List<JsonNode>();
            foreach(double time in new[]{0,.5,1,1.5,2}){
                var current=await sample("Rise",time.ToString(CultureInfo.InvariantCulture),time<1?red:blue);
                double x=time<1?1+time*1.5:2.5+(time-1)*.5;
                That(Math.Abs(X(current)-x)<1e-5,"Wrong new motion sample "+time);views.Add(current);
            }
            await p.Fill(C("rig-mode"),"bind");await p.Fill(C("rig-joint"),"tower");await p.Fill(C("rig-bind-translation-0"),"8");
            await p.Wait(E(a+".dirty"));await p.Click(C("rig-create-motion"));
            if(multi){await p.Wait(C("motion-owner")+"?.options.length===3");await p.Fill(C("motion-owner"),rig);await p.Click(C("motion-owner-open"));}
            await p.Wait(F("[data-key-pair] small")+".textContent.includes('초안')");
            await p.Click(C("key-pair-cancel"));await p.Wait(E(a+".dirty"));
            const string jobs="editors.get('pair').jobs";
            await p.Click(Q("#run"));await p.Wait(jobs+".some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(jobs+".find(j=>j.state==='awaiting-approval').id")).S();
            var receipt=await host.Review(job);That(receipt["revision"].I()==5,"Unexpected approval");
            await host.Command("approve "+job+" "+receipt["approval"].S());
            await p.Wait(jobs+".some(j=>j.state==='completed')",180);
            var output=Parse(File.ReadAllText(Path.Combine(await host.Artifact(job),"reconstruction-receipt.json")))["stdout"].S().Split('\n');
            var poses=output.Where(x=>x.StartsWith("MOTION_SAMPLE ")).Select(x=>Parse(x[14..])).ToArray();
            var art=output.Where(x=>x.StartsWith("MOTION_FRAME ")).Select(x=>Parse(x[13..])).ToArray();
            if(multi){
                var second=Parse(output.Single(x=>x.StartsWith("OTHER_RIG "))[10..]);
                That(second["rig"].S()=="Second"&&second["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["local"]!["translation"]![0].D()==7,"Other runtime");
                Console.WriteLine("Multi approved independent Other Open X7 preserved");
            }
            That(poses.Length==5&&art.Length==5,"Missing standalone output");
            for(int i=0;i<5;i++)That(JsonNode.DeepEquals(poses[i],views[i]["pose"])&&JsonNode.DeepEquals(art[i],views[i]["picture"]),"Different pose or frame "+i);
            Console.WriteLine("Create approved r5 Rise matches Home 0/.5/1/1.5/2 s X 1/1.75/2.5/2.75/3 red/red/blue/blue/blue, bind draft excluded");
            await p.Click(E(a+".reset"));await p.Wait(E("!"+a+".dirty"));
            await p.Click(C("rig-pair-undo"));await confirm(6);
            That(await read(a)==created&&await read(b)==linked,"Wrong insertion Undo");
        }
    }
}
