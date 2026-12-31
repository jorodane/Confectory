using static Check;

sealed partial class Scenarios
{
    public async Task WidgetTree()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"tree"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string collaborationOwnerHash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="screens",label="UI",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true,collaborationOwnerHash}}}));
        string Inside(string expr)=>"document.querySelector('iframe[data-project=screens]').contentWindow.eval("+J(expr)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string C(string css)=>Inside(Q(css));
        string Move(string key)=>C("[data-widget-move='"+ns+key+"']");
        string Select(string key)=>C("[data-layout-select='"+ns+key+"']");
        string Field(string key,string name)=>C("[data-layout-properties='"+ns+key+"'] [data-layout-field='"+name+"']");
        string Box(string key)=>C("#layout-canvas [data-layout-id='"+ns+key+"']");
        string Changes(int count)=>C("#layout-canvas")+".dataset.dirty==='"+count+"'";
        string Siblings(string owner,string keys)=>Inside("uiCatalog.family().list("+J(ns+owner)+").map(shortName).join(',')==="+J(keys));
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(1500,1150);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Fill(C("#catalog-search"),ns+"Left");await p.Click(C("[data-select-id='"+ns+"Left']"));
            await p.Click(C("#layout-open"));await p.Wait(Move("Start")+"?.draggable&&"+Move("Back")+"?.draggable");
            await p.Fill(C("#layout-screen"),ns+"Compact");
            return p;
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){
            async Task Drag(string a,string b,int part=50,bool cancel=false){
                await p.Eval(C("#layout-tree")+".scrollIntoView({block:'center'})");
                await p.ProjectPointer(Move(a),Move(b),cancel,part);
                await p.Wait(Inside("!layoutState.scheduled")+"&&!"+C("#layout-tree [data-tree-drop],#layout-tree .tree-moving,#layout-tree [data-widget-rename]"));
                Console.WriteLine("Tree "+a+" -> "+b+" "+part+(cancel?" Esc":"")+" "+J(await p.Eval(Inside("[...uiCatalog.family().parents.keys()].map(id=>[shortName(id),shortName(uiCatalog.family().parents.get(id)||'root'),layoutValue(id,'Order')])"))));
            }
            await Drag("Left","Inset");await Drag("Back","Start");await Drag("Back","Left",10);
            await Drag("Back","Left",50,true);
            await p.Wait(Changes(0)+"&&"+Siblings("Right","Back"));
            await Drag("Right","Left",10);
            await p.Wait(Field("Right","Order")+"?.value==='1'&&"+Field("Left","Order")+".value==='2'");
            await Drag("Right","Left",90);
            await p.Wait(Changes(0));
            await Drag("Inset","Right");
            await p.Wait(Siblings("Right","Back,Inset"));
            await Drag("Inset","Start",10);
            await p.Wait(Siblings("Left","Inset,Start"));
            if(!(await p.Eval(Select("Back")+".checked"))!.GetValue<bool>())await p.Click(Select("Back"));
            await p.Fill(Field("Back","Name"),"Start");
            await p.Wait(Move("Back")+".textContent==="+Move("Start")+".textContent");
            await Drag("Back","Start",10);
            await p.Wait(Siblings("Left","Inset,Back,Start")+"&&"+C("#layout-save")+".disabled");
            await p.Fill(Field("Back","Name"),"Back");
            await p.Fill(Field("Back","X"),"10");
            await p.Wait(Field("Back","Panel")+".value==="+J(ns+"Left")+"&&"+Box("Back")+".offsetLeft===45&&"+Box("Start")+".offsetLeft===35");
            await p.Fill(Field("Left","Layout"),"row");
            await p.Wait(Box("Back")+".offsetLeft===36");
            var offset=await p.Eval(Box("Back")+".offsetLeft");
            await Drag("Back","Start",90);
            await p.Wait(Siblings("Left","Inset,Start,Back")+"&&"+Box("Back")+".offsetLeft==="+(offset.I()+50));
            await Drag("Back","Start",10);
            await p.Wait(Siblings("Left","Inset,Back,Start")+"&&"+Box("Back")+".offsetLeft==="+offset.I());
            await p.Fill(Field("Left","Layout"),"canvas");
            await p.Wait(Box("Back")+".offsetLeft===45&&"+Box("Start")+".offsetLeft===35");
            await p.Click(Select("Start"));await p.Wait(C("#layout-save")+".disabled");
            await Drag("Back","Start",90);
            await p.Wait(Siblings("Left","Inset,Back,Start")+"&&"+C("#layout-save")+".disabled");
            await p.Click(Select("Start"));await p.Wait("!"+C("#layout-save")+".disabled");
            That(Frames(store).Count==0,"Tree drag saved before confirmation");
            await p.Capture(Path.Combine(tools.Evidence,"widget-tree.png"));
            var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
            await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                await guest.Fill(Q("#token"),ticket["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                if((await guest.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await guest.Click(Q("#finder-toggle"));
                await guest.Fill(Q("#catalog-search"),ns+"Left");await guest.Click(Q("[data-select-id='"+ns+"Left']"));await guest.Click(Q("#layout-open"));
                await guest.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+ns+"Back']")+"?.draggable===false&&layoutValue('Sample.Screens::Back','Panel')==='Sample.Screens::Right'");
                That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Back",field="Panel",version=0})==403,"Viewer changed parent");
            }
            Console.WriteLine("Tree viewer refused, drag and draft private");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===1&&!"+C("#layout-undo")+".disabled");
            await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===2&&"+Siblings("Right","Back")+"&&"+Changes(0));
            await p.Wait(Field("Back","X")+".value==='0'&&"+Field("Inset","Order")+".value==='0'");
            await Drag("Back","Start",10);
            await p.Fill(Field("Back","X"),"10");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===3&&"+Changes(0));
            Console.WriteLine("Tree order, panel and X r1, Undo r2, confirmed again r3");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(Siblings("Left","Inset,Back,Start")+"&&"+Box("Back")+".offsetLeft===45&&"+Box("Start")+".offsetLeft===35");
            await CheckTextPlay(p,host,3,ns+"Back",row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+"Left"&&v["Order"]!["scalar"].I()==1&&v["Id"]!["scalar"].I()==2&&v["Action"]!["reference"].S()==ns+"ActivateBody","Reparent damaged linkage");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");
                async Task Hit(int x,int seq,int left,int right){
                    await game.PointerClickAt(box!["x"].D()+x*box["s"].D(),box["y"].D()+90*box["s"].D());
                    const string read="""
                      (()=>{const ctx=canvas.getContext('2d'),green=x=>ctx.getImageData(x,90,1,1).data[1];
                        let ticks=0;
                        while(ticks<300&&ctx.getImageData(ticks,0,1,1).data[1]===208)ticks++;
                        return {ack:job.frame.inputAck,left:green(40),overlap:green(60),right:green(90),ticks}})()
                      """;
                    string expected=J(new{ack=seq,left,overlap=left,right,ticks=seq==1?1:7});
                    try{await game.Wait("JSON.stringify("+read+")==="+J(expected),10);}
                    finally{Console.WriteLine("Play x="+x+" expected="+expected+" actual="+J(await game.Eval(read)));}
                }
                await Hit(60,1,208,120);await Hit(90,2,120,208);await Hit(240,3,120,208);
                await game.Capture(Path.Combine(tools.Evidence,"tree-hit.png"));
            });
            That(Frames(store).Count==3,"Unexpected save");
        }
        Same(source,original);
        pass("Home widget tree drop, identity, cycle, escape, viewer, flow, group Undo, restart and approved Play hit order");
    }
}
