using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigIntervals()
    {
        const string rig="Example.RigAsset::Rig";
        string source=Path.Combine(tools.Root,"rig-intervals"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        // A seven-interval action exercises the pack's sum limit separately
        // from an optional playback end. Only the disposable fixture changes.
        var path=Path.Combine(source,"Rig.celem");
        string text=File.ReadAllText(path);
        var model=Parse(Parse(text.Split("document = ")[1].Split(';')[0]).S());
        var actions=model["actions"]!.AsArray();
        var longAction=actions[0]!.DeepClone();
        longAction["id"]="Long";
        var poses=longAction["keyPoses"]!.AsArray();
        var deltas=longAction["deltas"]!.AsArray();
        var pose=poses[0]!.DeepClone();
        var delta=deltas[0]!.DeepClone();
        poses.Clear();deltas.Clear();
        for(int i=0;i<=7;i++){
            pose["id"]="P"+i;poses.Add(pose.DeepClone());
            if(i==0)continue;
            delta["from"]="P"+(i-1);delta["to"]="P"+i;
            delta["duration"]=i==7?1:i==1?598:600;
            deltas.Add(delta.DeepClone());
        }
        actions.Add(longAction);
        File.WriteAllText(path,text.Split("document = ")[0]+"document = "+J(model.ToJsonString())+"; }");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Motion intervals",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string f=Page.State(rig,"document"),view=f+".rigEditor.views[0]";
        JsonNode Open(JsonNode doc)=>doc["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!;
        JsonNode? initial=null,changed=null;
        string baseline="",saved="",zero="";
        for(int step=0;step<5;step++)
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
            async Task Invalid(string part,string value,string message)
            {
                string before=await Draft(),q=K(part);
                await p.Fill(q,value);
                await p.Wait(q+".getAttribute('aria-invalid')==='true'&&"+K(part+"-note")+".textContent.includes("+J(message)+")");
                That(before==await Draft()&&Frames(store).Count==0,"Rejected input overwrote a draft: "+part+" "+value);
            }
            async Task Escape(string part,double expected)
            {
                string q=K(part);
                await p.Eval(q+".focus()");await p.Escape();
                await p.Wait("!"+q+".hasAttribute('aria-invalid')&&"+q+".valueAsNumber==="+J(expected)+"&&"+K(part+"-note")+".hidden");
            }
            async Task<JsonNode> Sample()
            {
                await p.Click(E(view+".refresh"));await p.Wait(E("!"+view+".busy&&"+view+".value?.revision==="+Frames(store).Count));
                await p.Fill(E(view+".action"),"Open");await p.Fill(E(view+".time"),"0.75");
                await p.Wait(E("!"+view+".busy&&"+view+".value?.pose?.action==='Open'&&"+view+".value.pose.time===0.75"));
                return Parse((await p.Eval(E("JSON.stringify("+view+".value.pose)"))).S());
            }
            const string time="duration",x1="bezier-0",y1="bezier-1",x2="bezier-2",y2="bezier-3";
            await p.Fill(K("action"),"Open");await p.Fill(K("delta"),"Closed→Opened");
            if(step==0){
                baseline=await Draft();initial=await Sample();
                await Invalid(time,"","숫자");await Escape(time,1);
                await Invalid(time,"1e999","숫자");await Escape(time,1);
                await Invalid(time,"0.000999","0.001");await Escape(time,1);
                await Invalid(time,"600.00001","600");await Escape(time,1);
                await Invalid(x1,"0.650001","x2");await Escape(x1,.35);
                await Invalid(x2,"0.349999","x1");await Escape(x2,.65);
                await Invalid(x1,"-0.0001","0 이상");await Escape(x1,.35);
                await Invalid(x2,"1.0001","1 이하");await Escape(x2,.65);
                await Invalid(y1,"","숫자");await Escape(y1,0);
                await Invalid(y2,"-4.0001","-4");await Escape(y2,1);
                That(await Draft()==baseline&&(await p.Eval(E(f+".save.disabled")))!.GetValue<bool>(),"Invalid number dirtied a clean document");
                // Equality and the extrema are legal. No endpoint snapping.
                foreach(double n in new[]{.001,600,1.123456789012345,1}){
                    await p.Fill(K(time),J(n));
                    That(Open(Parse(await Draft()))["deltas"]![0]!["duration"]!.D()==n,"Duration precision");
                }
                await p.Fill(K(x1),"0");await p.Fill(K(x2),"0");
                await p.Fill(K(y1),"-4");await p.Fill(K(y2),"4");
                That(JsonNode.DeepEquals(Open(Parse(await Draft()))["deltas"]![0]!["easing"],Parse("[0,-4,0,4]")),"Bezier edges refused");
                await p.Fill(K(x2),"1");await p.Fill(K(x1),"1");
                That(Open(Parse(await Draft()))["deltas"]![0]!["easing"]![0].D()==1,"x1=x2=1");
                await p.Click(E(f+".reset"));await p.Wait(E("!"+f+".dirty"));
                await p.Fill(K("action"),"Long");await p.Fill(K("delta"),"P0→P1");
                await p.Fill(K(time),"599");
                That(Parse(await Draft())["actions"]!.AsArray().Last()!["deltas"]![0]!["duration"]!.D()==599,"3600s sum refused");
                await Invalid(time,"599.000001","3,600");await Escape(time,599);
                await p.Fill(K(time),"598");
                That(await Draft()==baseline,"Long action did not restore");
                Console.WriteLine("0.001/600, exact 3600 sum, equal X controls, signed Y extrema, non-finite/empty, clean rejection and reset");
                await p.Fill(K("action"),"Open");await p.Fill(K("delta"),"Closed→Opened");
                await p.Fill(K("playback-seconds"),"2.5");
                await Invalid(time,"1.5000001","넘습니다");await Escape(time,1);
                await p.Fill(K(time),"1.5");await p.Fill(K(x1),".25");await p.Fill(K(x2),".75");
                await p.Fill(K(y1),".25");
                await Invalid(y1,"","숫자");await Escape(y1,.25);
                await Invalid(y2,"4.001","4 이하");
                await p.Click(E(f+".save"));
                await p.Wait(E("document.activeElement.dataset.part==='rig-bezier-3'"));
                That(Frames(store).Count==0,"Invalid curve saved");
                await p.Eval("(()=>{const el="+K(y2)+";el.focus();el.value='0.25'})()");
                await p.KeyPress("Enter","Enter",13);
                await p.Wait(K(y2)+".valueAsNumber===0.25&&!"+K(y2)+".hasAttribute('aria-invalid')");
                saved=await Draft();
                var expected=Parse(baseline);
                var open=Open(expected);open["duration"]=2.5;
                open["deltas"]![0]!["duration"]=1.5;
                open["deltas"]![0]!["easing"]=Parse("[0.25,0.25,0.75,0.25]");
                That(JsonNode.DeepEquals(Parse(saved),expected),"Another interval, pose or action changed");
                await p.Eval(E("window.oldCurve=document.querySelector('[data-part=rig-bezier-0]');true"));
                await p.Fill(K("delta"),"Opened→ClosedAgain");
                await p.Eval(E("oldCurve.value='0.5';oldCurve.dispatchEvent(new Event('change'))"));
                That(await Draft()==saved&&JsonNode.DeepEquals(initial,await Sample()),"Stale selection or draft leaked into the confirmed sample");
                await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
                await p.Wait(E("!windows.has("+J(rig)+")"));await p.Click(C("[data-visual-source='"+rig+"']"));
                await p.Wait(K("delta")+"?.value==='Opened→ClosedAgain'");
                await p.Fill(K("delta"),"Closed→Opened");
                await p.Wait(K(time)+".valueAsNumber===1.5&&"+K(y2)+".valueAsNumber===.25");
                That(await Draft()==saved&&Frames(store).Count==0,"Closed draft lost or auto-saved");
                await Save();changed=await Sample();
                // At t=.75 of a 1.5 s segment, symmetric X places u at .5.
                // Cubic Y controls (.25,.25) give .3125. Compare the actual host.
                That(Math.Abs(changed["fraction"].D()-.3125)<1e-10&&changed["duration"].D()==2.5&&
                    !JsonNode.DeepEquals(initial["joints"],changed["joints"]),"Host curve not updated");
                Console.WriteLine($"Open 0.75s native blend {initial["fraction"]} -> {changed["fraction"]}, ordered keys, stale event, private draft, reopen, one Save");
            }else if(step==1){
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(saved))&&JsonNode.DeepEquals(changed,await Sample()),"Saved interval restart");
                await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==1,"Undo touched journal or missed a field");
                That(JsonNode.DeepEquals(changed,await Sample()),"Pending inverse leaked into confirmed state");
                await Save();
            }else if(step==2){
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==2,"Undo restart");
                That(JsonNode.DeepEquals(initial,await Sample()),"Undo failed to restore exact native sample");
                // Delete a nonzero user value, then type a literal zero into the same field.
                await p.Fill(K(x1),"0.2");
                var privateCurve=await Draft();
                That(Open(Parse(privateCurve))["deltas"]![0]!["easing"]![0].D()==.2,"Missing private x1");
                await p.Eval(K(x1)+".focus()");await p.Eval(K(x1)+".select()");
                await p.KeyPress("Backspace","Backspace",8);
                await p.Wait(K(x1)+".value===''&&"+K(x1)+".getAttribute('aria-invalid')==='true'");
                await p.Click(E(f+".save"));
                await p.Wait(E("document.activeElement.dataset.part==='rig-bezier-0'"));
                That(await Draft()==privateCurve&&Frames(store).Count==2,"Blank x1 committed zero or lost the last valid curve");
                await Escape(x1,.2);
                await p.Eval(K(x1)+".select()");await p.CommitText("0");await p.KeyPress("Enter","Enter",13);
                await p.Wait(K(x1)+".value==='0'&&!"+K(x1)+".hasAttribute('aria-invalid')");
                var expected=Parse(baseline);Open(expected)["deltas"]![0]!["easing"]![0]=0;
                zero=await Draft();
                That(JsonNode.DeepEquals(Parse(zero),expected)&&JsonNode.DeepEquals(initial,await Sample()),"Zero changed more than x1 or leaked");
                await Save();
                await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
                await p.Wait(E("!windows.has("+J(rig)+")"));await p.Click(C("[data-visual-source='"+rig+"']"));
                await p.Wait(K("delta")+"?.value==='Closed→Opened'&&"+K(x1)+".value==='0'");
                That(JsonNode.DeepEquals(Parse(await Draft()),expected),"Reopened zero became a default");
                Console.WriteLine("Backspace x1 0.2 -> blank kept draft, Save blocked at r2, Esc 0.2, numeric 0 saved r3 and reopened");
            }else if(step==3){
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(zero))&&Frames(store).Count==3,"Stored zero restart");
                await p.Wait(K(x1)+".value==='0'");
                That(!JsonNode.DeepEquals(initial,await Sample()),"Zero did not affect the confirmed curve");
                await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==3,"Undo of zero failed");
                await Save();
            }else{
                await p.Wait(K(x1)+".valueAsNumber===.35");
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==4&&
                    JsonNode.DeepEquals(initial,await Sample()),"Restored x1 or sample differs after restart");
                Console.WriteLine("Saved zero survived restart. Undo + Save r4 restored x1 0.35 and exact initial sample across restart.");
            }
            That((await p.Eval(E("window.rigError"))).S()==""&&host.Results==0,"Browser error or unexpected Build");
            Same(source,original);
        }
        pass("Home Motion interval and Bezier bounds, correction, cancellation, isolated samples, Save, Undo and host restarts");
    }
}
