using static Check;

sealed partial class Scenarios
{
    public async Task WidgetCopy()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widget-copy"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string png=source+".png",image="";
        HostTools.WriteFixture(png,EncodePng(12,4,2,Enumerable.Range(0,4).SelectMany(_=>new byte[]{0}.Concat(Enumerable.Repeat(new byte[]{255,0,0},12).SelectMany(pixel=>pixel))).ToArray()));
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
        string Copy(string id)=>C("[data-widget-copy='"+ns+id+"']");
        string Siblings(string owner,string keys)=>Inside("uiCatalog.family().list("+J(ns+owner)+").map(shortName).join(',')==="+J(keys));
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner screens "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(1500,1150);
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));
            await p.Click(Q("[data-open-project=screens]"));await p.Wait(model+"?.ready===true");
            await p.Fill(Q("#run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            if(image==""){
                await p.Click(Q("#resource-toggle"));await p.Wait(model+".resources!=null");
                await p.ChooseFile("#resource-file",png);await p.Wait(model+".resourceDraft!=null");
                await p.Click(Q("#resource-import"));await p.Wait(model+".resources.revision===1&&"+model+".resourceDraft===null");
                await p.Click(Q("#resource-close"));
            }
            if((await p.Eval(C("#finder")+".hidden"))!.GetValue<bool>())await p.Click(C("#finder-toggle"));
            await p.Fill(C("#catalog-search"),ns+"Left");await p.Click(C("[data-select-id='"+ns+"Left']"));
            await p.Click(C("#layout-open"));await p.Wait(Move("Start")+"?.draggable&&"+Move("Back")+"?.draggable");
            await p.Fill(C("#layout-screen"),ns+"Compact");
            return p;
        }
        await using(var host=await StartHome(config))
        await using(var p=await Open(host)){
            var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
            await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                await guest.Fill(Q("#token"),ticket["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                if((await guest.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await guest.Click(Q("#finder-toggle"));
                await guest.Fill(Q("#catalog-search"),ns+"Left");await guest.Click(Q("[data-select-id='"+ns+"Left']"));await guest.Click(Q("#layout-open"));
                await guest.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+ns+"Back']")+"?.draggable===false&&layoutValue('Sample.Screens::Back','Panel')==='Sample.Screens::Right'");
                That(await Api(guest,"/project/screens/api/finder/copy-plan",new{ids=new[]{ns+"Left"},widget=true})==403,"Viewer copied panel");
                That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Back",field="Panel",version=0})==403,"Viewer changed parent");
            }

            async Task Plan(string key){
                await p.Click(Copy(key));
                try{await p.Wait("!"+C("#widget-confirm")+".hidden",4);}
                finally{Console.WriteLine("plan "+key+" "+J(await p.Eval(C("#widget-message")+".textContent")));}
            }
            async Task Commit(int revision,bool undo=false){
                await p.Click(C(undo?"#widget-undo":"#widget-save"));
                try{await p.Wait(model+".info.revision==="+revision,7);}
                finally{Console.WriteLine("step "+revision+" "+J(await p.Eval(C("#widget-message")+".textContent"))+" "+J(await p.Eval(Inside("[...layoutState.ids].map(shortName)"))));}
            }
            if(!(await p.Eval(Select("Start")+".checked"))!.GetValue<bool>())await p.Click(Select("Start"));
            image=(await p.Eval(Field("Start","Image")+".options[1].value")).S();
            await p.Fill(Field("Start","Image"),image);await p.Click(C("#layout-save"));
            await p.Wait(model+".info.revision===1");
            await p.Click(C("[data-add-layout-embed='"+ns+"Inset']"));
            await p.Fill(C("[data-embed-source]"),ns+"Right");await p.Fill(C("[data-embed-name]"),"Shared");
            await p.Click(C("[data-embed-create]"));
            await p.Wait(model+".info.revision===2&&"+Inside("!layoutState.loading&&uiCatalog.family().list('Sample.Screens::Inset').length===1"));
            if(!(await p.Eval(Select("Start")+".checked"))!.GetValue<bool>())await p.Click(Select("Start"));
            await p.Fill(Field("Start","Text"),"original draft");
            await Plan("Left");await p.Click(C("#widget-cancel"));
            That(Frames(store).Count==2,"Cancel wrote journal");
            await Plan("Start");await Commit(3);
            await p.Wait(Field("Startcopy","Text")+"?.value===''&&"+Inside("layoutValue('Sample.Screens::Start','Text')==='original draft'")+"&&"+Siblings("Left","Inset,Start,Startcopy"));
            await p.Eval(Move("Start")+".focus()");
            await p.KeyPress("d","KeyD",68,2);await p.Wait("!"+C("#widget-confirm")+".hidden");
            await p.KeyPress("Escape","Escape",27);await p.Wait(C("#widget-confirm")+".hidden");
            await p.Fill(Field("Startcopy","Name"),"Pending");
            await p.Click(C("#widget-undo"));await p.Wait(C("#widget-message")+".textContent.includes('미저장')");
            That(Frames(store).Count==3,"Dirty copy lost on Undo");
            await p.Fill(Field("Startcopy","Name"),"Start 2");
            Console.WriteLine("Repeated plan via Ctrl+D, Escape, dirty destination blocks Undo");
            await Commit(4,true);await p.Wait("!"+Copy("Startcopy")+"&&"+Siblings("Left","Inset,Start"));
            await Plan("Left");await Commit(5);
            await p.Wait(Siblings("Leftcopy","Insetcopy,Startcopy2"));
            await Commit(6,true);await p.Wait("!"+Copy("Leftcopy")+"&&!"+Copy("Insetcopy")+"&&!"+Copy("Startcopy2"));
            await Plan("Left");await Commit(7);
            await p.Wait(Siblings("Leftcopy2","Insetcopy2,Startcopy3"));
            await p.Wait(Field("Startcopy3","Text")+"?.value===''&&"+Field("Startcopy3","Image")+".value==="+J(image)+"&&!"+Select("Start")+".checked");
            await p.Wait(Inside("layoutValue('Sample.Screens::Start','Text')==='original draft'&&layoutValue('Sample.Screens::Startcopy3','Name')==='Start 2'"));
            await p.Wait(Inside("(()=>{let f=uiCatalog.family(),a=f.list('Sample.Screens::Inset')[0],b=f.list('Sample.Screens::Insetcopy2')[0];return a!==b&&layoutValue(a,'SourceUI')==='Sample.Screens::Right'&&layoutValue(b,'SourceUI')===layoutValue(a,'SourceUI')&&layoutValue(a,'Id')!==layoutValue(b,'Id')})()"));
            Console.WriteLine("Shared Right retained across new Inset + embedded child IDs, same PNG, no original draft in copy");
            await p.Fill(Field("Leftcopy2","X"),"112");
            await p.Fill(Field("Startcopy3","Name"),"Independent");
            await p.Wait("!"+C("#layout-save")+".disabled");
            await p.Capture(Path.Combine(tools.Evidence,"widget-copy.png"));
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===8");
            await p.Click(Select("Start"));await p.Wait(Field("Start","Text")+".value==='original draft'");
            Console.WriteLine("viewer 403; cancelled; image r1 + instance r2; single r3 Undo r4; tree r5 Undo r6; repeat r7 independent edits r8");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(Siblings("Leftcopy2","Insetcopy2,Startcopy3")+"&&"+Box("Leftcopy2")+".offsetLeft===112");
            await CheckTextPlay(p,host,8,ns+"Startcopy3",row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+"Leftcopy2"&&v["Text"]!["scalar"].S()==""&&v["Image"]!["scalar"].S()==image&&v["Name"]!["scalar"].S()=="Independent"&&v["Id"]!["scalar"].I()!=1&&v["Action"]!["reference"].S()==ns+"ActivateBody","Copy damaged linkage");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");
                async Task Hit(int x,int seq,int left,int right){
                    await game.PointerClickAt(box!["x"].D()+x*box["s"].D(),box["y"].D()+90*box["s"].D());
                    const string read="""
                      (()=>{const ctx=canvas.getContext('2d'),green=x=>ctx.getImageData(x,70,1,1).data[1];
                        let ticks=0;
                        while(ticks<300&&ctx.getImageData(ticks,0,1,1).data[1]===208)ticks++;
                        return {ack:job.frame.inputAck,left:green(60),red:ctx.getImageData(170,90,1,1).data[0],right:green(170),ticks}})()
                      """;
                    string expected=J(new{ack=seq,left,red=255,right,ticks=seq==1?1:7});
                    try{await game.Wait("JSON.stringify("+read+")==="+J(expected),10);}
                    finally{Console.WriteLine("Play x="+x+" expected="+expected+" actual="+J(await game.Eval(read)));}
                }

                await Hit(170,1,120,208);await Hit(60,2,208,120);
                await game.Capture(Path.Combine(tools.Evidence,"copy-hit.png"));
            });
            That(Frames(store).Count==8,"Unexpected save");
        }
        Same(source,original);
        pass("Home widget copy, ownership, viewer, cancel, independent edit, group Undo, restart and Play");
    }
}
