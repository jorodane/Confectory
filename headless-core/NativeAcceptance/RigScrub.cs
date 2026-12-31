using static Check;

sealed partial class Scenarios
{
    public async Task RigScrub()
    {
        const string rig="Example.RigAsset::Rig";
        string source=Path.Combine(tools.Root,"scrub"),store=source+"-store",config=source+"-home.json";
        WriteRigFixture(source);
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="rig",label="Motion scrub",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string js)=>"document.querySelector('iframe[data-project=rig]').contentWindow.eval("+J(js)+")";
        string C(string css)=>E(Q(css));
        string Control(string name)=>C("[data-part=rig-"+name+"]");
        string f=Page.State(rig,"document"),selection=f+".rigEditor.selection";
        async Task<string> Data(Page p,string js)=>(await p.Eval(E("JSON.stringify("+js+")"))).S();
        await using var host=await StartHome(config);
        await using var p=await browser.NewPage(host.Url);
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
        await p.Click(Q("[data-open-project=rig]"));await p.Wait("editors.get('rig')?.ready");
        if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
        await p.Click(C("#finder-areas [data-area=visual]"));await p.Fill(C("#visual-kind"),"Motion");
        await p.Click(C("[data-visual-source='"+rig+"']"));
        await p.Wait(E(f+"?.rigEditor?.navigator"));
        string T(string name)=>C("[data-part=track-"+name+"]");
        string views=f+".rigEditor.views", slider=T("time"), ruler=T("ruler"), readout=T("sample");
        await p.Fill(Control("action"),"Open");await p.Fill(Control("pose"),"Opened");await p.Fill(Control("joint"),"boom");
        await p.Fill(Control("degrees-2"),"35");
        await p.Wait(E(f+".dirty"));
        string record="["+f+".input.value,"+f+".saved.value,"+selection+"]",draft=await Data(p,record);
        await p.Click(T("load"));await p.Wait(slider+".max==='2'");
        await p.Fill(T("seconds"),"1");
        Task At(double time)=>p.Wait(E(views+".every(v=>!v.busy&&v.value?.pose?.time==="+J(time)+"&&v.value.action==='Open')"));
        await At(1);
        await p.Click(Control("free-toggle"));await p.Fill(Control("free-source"),"sample");
        string free=Control("free-pose");
        await p.Wait(free+".textContent.includes('확정 · Open · 1초')");
        // The private 35° key must not be the interpolation source.
        await p.Wait(readout+".textContent.includes('0.7071')");
        string images="["+T("projection")+".toDataURL(),"+Control("free")+".toDataURL()]";
        async Task<string> Photos()=>(await p.Eval("JSON.stringify("+images+")")).S();
        async Task<(double X,double Y,double W)> Point(string node)
        {
            var pos=await p.Eval("""
            (r=>{
              r.scrollIntoView({block:'center',inline:'nearest'});
              const d=r.ownerDocument,f=d.defaultView.frameElement,b=f.getBoundingClientRect(),q=r.getBoundingClientRect(),
               x=q.left+q.width/2,y=q.top+q.height/2;
              return [Math.round(b.left+f.clientLeft+x),Math.round(b.top+f.clientTop+y),q.width,d.elementFromPoint(x,y)===r]})
            """+"("+node+")");
            That(pos![3]!.GetValue<bool>(),"Obscured timeline "+pos);
            return (pos[0].D(),pos[1].D(),pos[2].D());
        }
        async Task<double> Held(string direction)
        {
            // Chromium serializes a range value to fewer digits than the ruler's
            // JS pointer ratio. Use the exact seconds field, also check the range.
            var time=(await p.Eval(T("seconds")+".valueAsNumber")).D();
            double thumb=(await p.Eval(slider+".valueAsNumber")).D();
            That(Math.Abs(thumb-time)<1e-12,"Slider and pointer time disagree");
            Console.WriteLine($"Pointer seconds={time:R}, range={thumb:R}");
            That(time>0&&time<2&&Math.Abs(time-1)>.03,"Expected intermediate sample "+time);
            await p.Wait(free+".textContent.includes('확정 · Open · '+"+J(time)+"+'초')&&"+
                readout+".textContent.includes('"+direction+"')&&"+readout+".textContent.includes('중간 자세')");
            That((await p.Eval(T("edit-key")+".disabled&&"+T("inspect")+".disabled"))!.GetValue<bool>(),"Transient pose was editable");
            await At(1);
            Console.WriteLine($"Held {direction} {time:F6}s, confirmed free view and timeline, independent planes at 1s");
            return time;
        }
        // Exercise each standalone plane through Chromium, including the real
        // number input's change on blur. No sample should be sent for blank.
        string PlaneTime(int i)=>C("[data-rig-plane="+(i==0?"front":"side")+"] [data-part=rig-time]");
        string samples=views+".map(v=>[v.time.value,v.value.pose.time,v.serial])";
        async Task Settled()=>await p.Wait(E(views+".every(v=>!v.busy&&!v.queued&&v.value?.pose?.action==='Open')"));
        async Task Erase(string input){
            await p.Eval(input+".focus()");await p.Eval(input+".select()");
            await p.KeyPress("Backspace","Backspace",8);await p.Wait(input+".value===''");
        }
        double[] stamps=[.437125,1.612875];
        for(int i=0;i<2;i++){
            await p.Fill(PlaneTime(i),J(stamps[i]));await Settled();
        }
        await p.Wait(E(views+".every((v,i)=>v.value.pose.time==="+J(stamps)+"[i])"));
        string beforeBlank=await Data(p,samples),beforePhotos=await Photos();
        for(int i=0;i<2;i++){
            string input=PlaneTime(i);
            await Erase(input);
            await p.KeyPress("Tab","Tab",9);
            await p.Wait("("+input+").ownerDocument.activeElement!=="+input);
            await Settled();
            Console.WriteLine($"Plane {i} Backspace + Tab: initial {beforeBlank}, now {await Data(p,samples)}");
        }
        That(await Data(p,samples)==beforeBlank&&await Photos()==beforePhotos,"Blank plane time moved a preview or resampled");
        That(await Data(p,record)==draft&&Frames(store).Count==0,"Blank plane time modified the private key or selection");
        for(int i=0;i<2;i++){
            string input=PlaneTime(i);
            await Erase(input);await p.Escape();
            await p.Wait(input+".valueAsNumber==="+J(stamps[i]));
            That(await Data(p,samples)==beforeBlank,"Escape changed a plane");
            await p.Eval(input+".select()");await p.CommitText("0");await p.KeyPress("Tab","Tab",9);
            await p.Wait(E(views+".every((v,i)=>!v.busy&&v.value.pose.time===(i==="+i+"?0:"+J(stamps)+"[i]))"));
            await p.Fill(input,J(stamps[i]));await Settled();
            await p.Wait(E(views+".every((v,i)=>v.value.pose.time==="+J(stamps)+"[i])"));
            beforeBlank=await Data(p,samples);
            Console.WriteLine($"Plane {i} Esc restored, explicit 0 sought only this plane, precise sample restored {beforeBlank}");
        }
        That(await Data(p,record)==draft&&Frames(store).Count==0,"Plane navigation changed draft or selection");
        await p.Fill(T("seconds"),"1");await At(1);
        var start=await Photos();
        var s=await Point(slider);
        await p.MouseContact(s.X,s.Y,true);await p.MoveHeld(s.X-s.W*.25,s.Y);
        await Held("정면");
        That(await Photos()!=start,"Static preview during range drag");
        await p.Escape();await p.MoveHeld(s.X+s.W*.18,s.Y);await p.MouseContact(s.X+s.W*.18,s.Y,false);
        await At(1);await p.Wait(slider+".valueAsNumber===1&&"+free+".textContent.includes('1초')");
        That(await Photos()==start,"Cancel changed the original pose");
        await p.Fill(T("plane"),"side");await p.Fill(T("zoom"),"4");
        var r=await Point(ruler);
        await p.MouseContact(r.X,r.Y,true);await p.MoveHeld(r.X+43,r.Y);
        var tick=await Held("측면");That(Math.Abs((tick-1)*r.W/2-43)<1,"Zoom coordinate");await p.Escape();await p.MouseContact(r.X+43,r.Y,false);
        await At(1);await p.Wait(slider+".valueAsNumber===1");
        await p.MouseContact(r.X,r.Y,true);
        for(int i=1;i<=7;i++)await p.MoveHeld(r.X-8*i,r.Y);
        double target=await Held("측면");var photo=await Photos();
        await p.MouseContact(r.X-56,r.Y,false);await At(target);
        That(Math.Abs((1-target)*r.W/2-56)<1,"Release coordinate");
        That(await Photos()==photo,"Released sample does not match the preview");
        await p.Fill(T("seconds"),"1");await At(1);
        s=await Point(slider);
        await p.MouseContact(s.X,s.Y,true);await p.MoveHeld(s.X+s.W*.25,s.Y);
        target=await Held("측면");await p.MouseContact(s.X+s.W*.25,s.Y,false);await At(target);
        await p.Fill(slider,"0.5");await At(.5);await p.Wait(readout+".textContent.includes('0.3827')");
        await p.Fill(slider,"2");await At(2);
        var atEnd=await Data(p,samples);
        await Erase(PlaneTime(1));await p.KeyPress("Tab","Tab",9);await Settled();
        That(await Data(p,samples)==atEnd,"Blank at the endpoint wrapped or changed the last pose");
        await p.Click(E(views+"[1].refresh"));await At(2);
        Console.WriteLine("Side last pose stayed at 2 s on clear and explicit refresh with loop enabled");
        // Open a confirmed source while a different key is dirty. A trip to
        // another time must not turn an exact endpoint into a looping seek.
        bool restored=true;
        foreach(var (i,repeat,away) in new[]{(1,true,false),(0,false,true),(0,true,true),(1,true,true)}){
            var side=i==1?"side":"front";
            var view=views+"["+i+"]";
            var other=views+"["+(1-i)+"]";
            await p.Fill(T("plane"),side);
            await p.Fill(T("seconds"),"1");await At(1);
            foreach(var toggle in new[]{T("repeat"),E(view+".loop")}){
                if((await p.Eval(toggle+".checked"))!.GetValue<bool>()!=repeat)await p.Click(toggle);
            }
            await Settled();
            await p.Click(T("next-key"));await At(2);
            await p.Wait(E(view+".value.keyPose==='ClosedAgain'"));
            var pose=await Data(p,view+".value.pose");
            var otherBefore=await Data(p,"["+other+".serial,"+other+".value.pose]");
            var photos=await Photos();
            await p.Click(T("inspect"));
            await p.Wait(Control("pose")+".value==='ClosedAgain'&&"+C("[data-part=motion-return]")+".isConnected");
            if(away){
                await p.Fill(PlaneTime(i),"0.5");await Settled();
                await p.Wait(E(view+".value.pose.time===0.5"));
            }
            await p.Click(C("[data-part=motion-return]"));await Settled();
            await p.Wait(E("document.activeElement==="+view+".time"));
            var returned=await Data(p,"["+view+".time.value,"+view+".value.pose.time,"+view+".value.keyPose,"+view+".loop.checked]");
            bool same=await Data(p,view+".value.pose")==pose&&await Photos()==photos;
            Console.WriteLine($"Source return {side} repeat={repeat} away={away} expected 2/ClosedAgain, [input,pose,key,loop]={returned} pose+projection={same}");
            That(await Data(p,record)==draft&&Frames(store).Count==0,"Source return changed draft, selection or journal");
            That(await Data(p,"["+other+".serial,"+other+".value.pose]")==otherBefore,"Source return replaced other comparison");
            That((await p.Eval(T("repeat")+".checked"))!.GetValue<bool>()==repeat&&
                (await p.Eval(E(view+".loop.checked")))!.GetValue<bool>()==repeat,"Return changed repeat");
            restored &= same&&(await p.Eval(slider+".valueAsNumber===2&&"+E(view+".value.keyPose==='ClosedAgain'&&"+view+".time.valueAsNumber===2")))!.GetValue<bool>();
        }
        That(restored,"Source return lost exact endpoint");
        await p.Click(T("play"));await p.Wait(E(views+".some(v=>v.playing&&v.value.pose.time<2)"));
        await p.Click(T("play"));await p.Wait(E(views+".every(v=>!v.playing&&!v.busy)"));
        await p.Fill(T("seconds"),"1");await At(1);
        That(await Data(p,record)==draft&&host.Results==0&&Frames(store).Count==0,"Navigation changed draft, selection or journal");
        Same(source,original);
        pass("Home live Motion scrub, confirmed front/side/free, cancelled slider and zoomed ruler, release, endpoint replay, private key unchanged");
    }
}
