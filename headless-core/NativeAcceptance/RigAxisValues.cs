using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task RigAxisValues()
    {
        const string rig="Example.RigAsset::Rig";
        string source=Path.Combine(tools.Root,"rig-axis-values"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Position and scale",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string K(string part)=>C("[data-part=rig-"+part+"]");
        string f=Page.State(rig,"document"),view=f+".rigEditor.views[0]";
        JsonNode Key(JsonNode doc)=>doc["actions"]!.AsArray().Single(a=>a!["id"].S()=="Open")!["keyPoses"]!.AsArray()
            .Single(k=>k!["id"].S()=="Opened")!["transforms"]!["boom"]!;
        JsonNode Bind(JsonNode doc)=>doc["joints"]!.AsArray().Single(x=>x!["id"].S()=="tower")!["bind"]!;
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
            async Task Opened()
            {
                await p.Fill(K("action"),"Open");await p.Fill(K("pose"),"Opened");await p.Fill(K("joint"),"boom");
            }
            async Task Sample(double z,double scale)
            {
                await p.Click(E(view+".refresh"));await p.Wait(E("!"+view+".busy&&"+view+".value?.revision==="+Frames(store).Count));
                await p.Fill(E(view+".action"),"Open");await p.Fill(E(view+".time"),"1");
                await p.Wait(E("!"+view+".busy&&"+view+".value?.pose?.action==='Open'&&"+view+".value.pose.time===1"));
                var local=Parse((await p.Eval(E("JSON.stringify("+view+".value.pose.joints.find(j=>j.id==='boom').local)"))).S());
                That(local["translation"]![2].D()==z&&local["scale"]![1].D()==scale,"Confirmed pose leaked a draft or lost precision: "+local);
            }
            const double position=2.123456789012345,stretch=1.23456789123456;
            await Opened();
            if(step==0){
                baseline=await Draft();
                double originalZ=Key(Parse(baseline))["translation"]![2].D();
                await p.Fill(K("mode"),"bind");await p.Fill(K("joint"),"tower");
                const string x="bind-translation-0",scale="bind-scale-0";
                await Invalid(scale,"0","0.001");await Escape(scale,1);
                await Invalid(x,"","숫자");await Escape(x,0);
                await Invalid(x,"1e999","숫자");await Escape(x,0);
                That(await Draft()==baseline&&(await p.Eval(E(f+".save.disabled")))!.GetValue<bool>(),"Clean draft was dirtied");
                foreach(var edge in new[]{-10000,10000}){
                    await p.Fill(K(x),J(edge));
                    That(Bind(Parse(await Draft()))["translation"]![0].D()==edge,"Exact position boundary");
                    await Invalid(x,J(edge+Math.Sign(edge)*.00001),"10000");await Escape(x,edge);
                }
                foreach(var edge in new[]{.001,100}){
                    await p.Fill(K(scale),J(edge));
                    That(Bind(Parse(await Draft()))["scale"]![0].D()==edge,"Exact scale boundary");
                    await Invalid(scale,edge==100?"100.000001":"0.000999","0.001");await Escape(scale,edge);
                }
                await p.Click(K("transform-restore"));That(await Draft()==baseline,"Restore at edges");
                // A locally legal number can still exceed the composed transform limit.
                await p.Fill(K(scale),"100");await p.Fill(K("joint"),"base");await p.Fill(K(scale),"100");
                await p.Fill(K("joint"),"boom");
                await Invalid(x,"1001","합친 결과");await Escape(x,1);
                await p.Fill(K("joint"),"base");await p.Click(K("transform-restore"));
                await p.Fill(K("joint"),"tower");await p.Click(K("transform-restore"));
                That(await Draft()==baseline,"Parent scale restoration");
                await p.Fill(K("bind-translation-2"),"0.123456789012345");
                await p.Fill(K(scale),"1.25");
                string bindDraft=await Draft(),status=(await p.Eval(E(f+".state.textContent"))).S();
                await Invalid(scale,"-1","0.001");
                await p.Click(E(f+".save"));await p.Wait(E("document.activeElement.dataset.part==='rig-bind-scale-0'"));
                That(Frames(store).Count==0&&await Draft()==bindDraft,"Invalid pending number allowed Save");
                await Escape(scale,1.25);
                That((await p.Eval(E(f+".state.textContent"))).S()==status,"Stale validation error after Escape");
                await p.Eval(E("window.oldAxis=document.querySelector('[data-part=rig-bind-scale-0]');true"));
                await Opened();
                await p.Eval(E("oldAxis.value='8';oldAxis.dispatchEvent(new Event('change'))"));
                That(await Draft()==bindDraft,"Detached editor changed another target");
                await p.Fill(K("translation-2"),J(position));await Invalid("translation-2","-10000.01","10000");
                await Escape("translation-2",position);
                await Invalid("scale-1","0.0001","0.001");
                await p.Eval("(()=>{const el="+K("scale-1")+";el.focus();el.value="+J(J(stretch))+"})()");
                await p.KeyPress("Enter","Enter",13);await p.Wait(K("scale-1")+".valueAsNumber==="+J(stretch)+"&&!"+K("scale-1")+".hasAttribute('aria-invalid')");
                saved=await Draft();
                var expected=Parse(baseline);
                Bind(expected)["translation"]![2]=.123456789012345;Bind(expected)["scale"]![0]=1.25;
                Key(expected)["translation"]![2]=position;Key(expected)["scale"]![1]=stretch;
                That(JsonNode.DeepEquals(Parse(saved),expected),"Wrong axis, precision, sibling key or binding changed");
                await Sample(originalZ,1);
                await p.Click(E("[...windows.get("+J(rig)+").header.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
                await p.Wait(E("!windows.has("+J(rig)+")"));await p.Click(C("[data-visual-source='"+rig+"']"));
                await p.Wait(K("translation-2")+"?.valueAsNumber==="+J(position));
                That(await Draft()==saved&&Frames(store).Count==0,"Close lost or persisted the draft");
                await Save();await Sample(position,stretch);
                Console.WriteLine("Exact ±10000, .001 and 100, invalid/empty/overflow, Escape, Enter, stale axis, closed draft, r0/r1 exact sample");
            }else if(step==1){
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(saved)),"Saved axis restart");
                await p.Click(K("undo"));await p.Wait(E(f+".dirty"));
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==1,"Undo lost original or wrote early");
                await Sample(position,stretch);await Save();
            }else{
                That(JsonNode.DeepEquals(Parse(await Draft()),Parse(baseline))&&Frames(store).Count==2,"Undo restart");
                await Sample(Key(Parse(baseline))["translation"]![2].D(),1);
            }
            That((await p.Eval(E("window.rigError"))).S()==""&&host.Results==0,"Browser error or unexpected Build");
            Same(source,original);
        }
        pass("Home exact bind and key XYZ axis input, rejection before draft, save protection, preserved siblings, confirmed host, Undo and restart");
    }
}
