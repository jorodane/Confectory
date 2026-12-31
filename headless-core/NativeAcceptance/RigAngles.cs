using System.Numerics;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigAngles()
    {
        const string rig="Example.RigAsset::Rig";
        string source=Path.Combine(tools.Root,"angles"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Joint angles",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string D(int i)=>K("degrees-"+i);
        string f=Page.State(rig,"document"),view=f+".rigEditor.views[0]";
        JsonNode Key(JsonNode doc)=>doc["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!["keyPoses"]!.AsArray()
            .Single(k=>k!["id"].S()=="Opened")!["transforms"]!["boom"]!;
        JsonNode Bind(JsonNode doc)=>doc["joints"]!.AsArray().Single(x=>x!["id"].S()=="tower")!["bind"]!;
        void CheckRotation(JsonNode t,float x,float y,float z,bool sample=false)
        {
            var q=t["rotation"]!.AsArray().Select(v=>v.D()).ToArray();
            var k=MathF.PI/180;
            var oracle=Quaternion.CreateFromAxisAngle(Vector3.UnitX,x*k)*Quaternion.CreateFromAxisAngle(Vector3.UnitY,y*k)
                *Quaternion.CreateFromAxisAngle(Vector3.UnitZ,z*k);
            // Command.csbody samples via System.Numerics.Quaternion.Slerp (float).
            // Authoring uses doubles. Check the norm and all four components, allowing q and -q.
            var expected=new[]{oracle.X,oracle.Y,oracle.Z,oracle.W};
            double sign=q.Zip(expected,(n,m)=>n*m).Sum()<0?-1:1;
            That(Math.Abs(q.Sum(n=>n*n)-1)<(sample?4e-7:1e-12)&&q.Length==4&&
                 q.Zip(expected,(n,m)=>Math.Abs(n-sign*m)).Max()<2e-7,"Wrong local XYZ "+t);
        }
        string baseline="",saved="";
        for(int step=0;step<3;step++)
        {
            await using var host=await StartHome(config,traceLinux:false);
            await host.ParticipantReply("owner rig "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=rig]"));await p.Wait("editors.get('rig')?.ready");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Click(C("#finder-areas [data-area=visual]"));await p.Fill(C("#visual-kind"),"Motion");
            await p.Click(C("[data-visual-source='"+rig+"']"));await p.Wait(E(f+"?.rigEditor?.navigator"));
            await p.Eval(E("window.rigError='';window.addEventListener('error',e=>window.rigError=e.message);window.addEventListener('unhandledrejection',e=>window.rigError=String(e.reason))"));
            async Task<string> Draft()=>(await p.Eval(E(f+".input.value"))).S();
            async Task Save(){
                await p.Wait(E(f+".dirty&&!"+f+".pending"));await p.Click(E(f+".save"));
                await p.Wait(E("!"+f+".dirty&&!"+f+".pending"));That(Frames(store).Count==step+1,"Unexpected journal");
            }
            async Task Sample(float x,float y,float z){
                await p.Click(E(view+".refresh"));await p.Wait(E("!"+view+".busy&&"+view+".value?.revision==="+Frames(store).Count));
                await p.Fill(E(view+".action"),"Open");await p.Fill(E(view+".time"),"1");
                await p.Wait(E("!"+view+".busy&&"+view+".value?.pose?.action==='Open'&&"+view+".value.pose.time===1"));
                var doc=Parse((await p.Eval(E("JSON.stringify("+view+".value.pose)"))).S());
                CheckRotation(doc["joints"]!.AsArray().Single(j=>j!["id"].S()=="boom")!["local"]!,x,y,z,true);
            }
            await p.Fill(K("action"),"Open");await p.Fill(K("pose"),"Opened");await p.Fill(K("joint"),"boom");
            await p.Wait(D(2)+"?.valueAsNumber==="+(step==1?"35":"90"));
            if(step==0){
                baseline=await Draft();
                await p.Fill(D(2),"90");await p.Fill(D(2),"450");await p.Fill(D(0),"100001");
                await p.Wait(D(0)+".getAttribute('aria-invalid')==='true'");
                await p.Eval(D(0)+".focus()");await p.Escape();await p.Wait(D(0)+".value==='0'");
                That(await Draft()==baseline&&Frames(store).Count==0,"Navigation, no-op or invalid input wrote the document");
                await p.Eval(E("window.staleAngle=document.querySelector('[data-part=rig-degrees-0]');true"));
                await p.Fill(K("mode"),"bind");await p.Fill(K("joint"),"tower");
                await p.Eval(E("staleAngle.value=75;staleAngle.dispatchEvent(new Event('change'))"));
                That(await Draft()==baseline,"Detached control wrote a new selection");
                await p.Fill(D(0),"12.375");await p.Fill(D(1),"90");await p.Fill(D(2),"-24");
                CheckRotation(Bind(Parse(await Draft())),12.375f,90,-24);
                await p.Click(K("transform-restore"));That(await Draft()==baseline,"Bind restore");
                await p.Fill(D(1),"-30");
                await p.Fill(K("mode"),"key");await p.Fill(K("joint"),"boom");
                await p.Click(K("free-toggle"));await p.Wait(K("free")+".offsetWidth>0");
                async Task<string> Photo(string selector)=>(await p.Eval(selector+".toDataURL()")).S();
                string front=C("[data-authored-plane=front]"),side=C("[data-authored-plane=side]"),free=K("free");
                var a=await Photo(front);var b=await Photo(side);var c=await Photo(free);
                await p.Eval("(()=>{const el="+D(0)+";el.focus();el.value='20'})()");
                await p.KeyPress("Enter","Enter",13);await p.Wait(D(0)+".value==='20'&&"+K("rotation-0")+".valueAsNumber!==0");
                await p.Fill(D(1),"-15");await p.Fill(D(2),"35");
                That(a!=await Photo(front)&&b!=await Photo(side)&&c!=await Photo(free),"Stale authored poses");
                saved=await Draft();var changed=Parse(saved);var old=Parse(baseline);
                CheckRotation(Bind(changed),0,-30,0);CheckRotation(Key(changed),20,-15,35);
                foreach(var get in new Func<JsonNode,JsonNode>[]{Bind,Key})get(changed)["rotation"]=get(old)["rotation"]!.DeepClone();
                That(JsonNode.DeepEquals(changed,old)&&Frames(store).Count==0,"Other joints, keys or fields changed");
                await Sample(0,0,90);
                var invite=await host.ParticipantReply("invite rig Reader viewer",true);
                await using(var guest=await browser.NewPage(host.Url+"project/rig/")){
                    await guest.Fill(Q("#token"),invite["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected");
                    await guest.Open(rig);await guest.Wait(Q("[data-part=rig-degrees-0]")+"?.disabled&&"+f+".input.value==="+J(baseline));
                }
                That(await Draft()==saved,"Reader or confirmed sample changed the draft");
                await Save();await Sample(20,-15,35);
                Console.WriteLine("Home local XYZ bind and existing key, pole, restore, viewer, three projections, confirmed r0/r1");
            }else if(step==1){
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(saved)),"Reopened pose differs");
                await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==1,"Undo should be a draft");
                await Sample(20,-15,35);await Save();
            }else{
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==2,"Undo restart");
                await Sample(0,0,90);
            }
            That((await p.Eval(E("window.rigError"))).S()==""&&host.Results==0,"Browser error or unexpected Build");
            Same(source,original);
        }
        pass("Home Motion local XYZ degrees, unit quaternion, unchanged siblings, confirmed native pose, private draft, Undo and restart");
    }
}
