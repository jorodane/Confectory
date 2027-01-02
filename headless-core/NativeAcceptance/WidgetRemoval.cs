using static Check;

sealed partial class Scenarios
{
    public async Task WidgetRemoval()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widget-remove"),store=source+"-store",config=source+"-home.json";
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
        string Remove(string id)=>C("[data-widget-remove='"+ns+id+"']");
        string Undo()=>C("#widget-remove-undo");
        async Task Step(Page p,int revision,bool undo=false){
            await p.Click(undo?Undo():C("#widget-save"));
            try{await p.Wait(model+".info.revision==="+revision+"&&!"+Inside("layoutState.loading||!!tableGroup"),10);}
            finally{Console.WriteLine("removal step "+revision+" "+J(await p.Eval(C("#widget-message")+".textContent"))+" "+J(await p.Eval(Inside("[...layoutState.ids].map(shortName)"))));}
        }
        async Task Preview(Page p,string id){
            await p.Click(Remove(id));
            try{await p.Wait("!"+C("#widget-confirm")+".hidden",5);}
            finally{Console.WriteLine("plan "+id+" "+J(await p.Eval(C("#widget-message")+".textContent")));}
        }
        async Task Play(Page p,HomeHost host,int revision,bool exists){
            await CheckTextPlay(p,host,revision,ns+(exists?"Startcopy":"Start"),row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+(exists?"Leftcopy":"Left")&&v["Text"]!["scalar"].S()==(exists?"original draft":"")&&v["Image"]!["scalar"].S()==image&&v["Action"]!["reference"].S()==ns+"ActivateBody","Missing action or image");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");
                const string read="(()=>{const ctx=canvas.getContext('2d'),red=x=>ctx.getImageData(x,90,1,1).data[0],green=x=>ctx.getImageData(x,70,1,1).data[1];return [red(60),red(170),green(60),green(170)]})()";
                int x=exists?170:60;
                await game.PointerClickAt(box!["x"].D()+x*box["s"].D(),box["y"].D()+90*box["s"].D());
                try{await game.Wait("job.frame.inputAck===1&&("+read+")[0]===255&&("+read+")["+(exists?3:2)+"]===208&&("+read+")[1]"+(exists?"===":"!==")+"255",10);}
                finally{Console.WriteLine("Play r"+revision+" [original R,copy R,original G,copy G] "+J(await game.Eval(read)));}
                await game.Capture(Path.Combine(tools.Evidence,"remove-r"+revision+".png"));
            });
        }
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
                That(await Api(guest,"/project/screens/api/layout-remove-plan",new{ids=new[]{ns+"Left"},widget=true})==403,"Viewer removed panel");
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
            image=await ManagedPicture(p,Field("Start","Image"));
            await PickWidgetSource(p,Field("Start","Image"),image);await p.Click(C("#layout-save"));
            await p.Wait(model+".info.revision===1");
            await p.Click(C("[data-add-layout-embed='"+ns+"Inset']"));
            await p.Fill(C("[data-embed-source]"),ns+"Right");await p.Fill(C("[data-embed-name]"),"Shared");
            await p.Click(C("[data-embed-create]"));
            await SaveNewWidget(p,Inside);
            await p.Wait(model+".info.revision===2&&"+Inside("!layoutState.loading&&uiCatalog.family().list('Sample.Screens::Inset').length===1"));
            if(!(await p.Eval(Select("Start")+".checked"))!.GetValue<bool>())await p.Click(Select("Start"));
            await p.Fill(Field("Start","Text"),"original draft");
            await Plan("Left");await Commit(3);
            await p.Wait(Siblings("Leftcopy","Insetcopy,Startcopy"));
            await p.Fill(Field("Leftcopy","X"),"112");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===4");
            await p.Click(Remove("Right"));await p.Wait(C("#widget-message")+".textContent.includes('보호')");
            await p.Wait("!"+Move("Insetcopy")+".disabled");
            await p.Eval(Move("Insetcopy")+".focus()");
            await p.KeyPress("Delete","Delete",46);try{await p.Wait("!"+C("#widget-confirm")+".hidden",5);}finally{Console.WriteLine("Del "+(await p.Eval(C("#widget-message")+".textContent")).S());}
            await p.Wait(C("#widget-message")+".textContent.includes('2개')&&"+C("#widget-message")+".textContent.includes('Shared')");
            string selected=Inside("[...layoutState.selected].join(',')");
            var before=(await p.Eval(selected)).S();
            await p.KeyPress("Escape","Escape",27);
            await p.Wait(C("#widget-confirm")+".hidden&&"+selected+"==="+J(before)+"&&"+Inside("layoutValue('Sample.Screens::Start','Text')==='original draft'"));
            That(Frames(store).Count==4,"Cancel wrote journal");
            await Preview(p,"Insetcopy");await Step(p,5);
            await p.Wait(Siblings("Leftcopy","Startcopy")+"&&"+Select("Leftcopy")+".checked&&!"+Remove("Insetcopy"));
            await Step(p,6,true);await p.Wait(Siblings("Leftcopy","Insetcopy,Startcopy"));
            await p.Wait(Inside("uiCatalog.family().list('Sample.Screens::Insetcopy').length===1"));
            if(!(await p.Eval(Select("Startcopy")+".checked"))!.GetValue<bool>())await p.Click(Select("Startcopy"));
            await p.Fill(Field("Startcopy","Text"),"pending child");
            await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
            await p.Wait(Remove("Leftcopy")+"&&!"+Inside("layoutState.loading"));
            await Preview(p,"Leftcopy");await p.Click(C("#widget-save"));await p.Wait(C("#widget-message")+".textContent.includes('미저장')");
            That(Frames(store).Count==6,"Dirty child bypass");
            if(!(await p.Eval(Select("Startcopy")+".checked"))!.GetValue<bool>())await p.Click(Select("Startcopy"));
            await p.Wait(Field("Startcopy","Text")+".value==='pending child'");
            await p.Fill(Field("Startcopy","Text"),"original draft");
            var invite=await host.ParticipantReply("invite screens Peer editor",true);
            await using(var peer=await browser.NewPage(host.Url+"project/screens/")){
                await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
                const string id=ns+"Startcopy";
                That(await Api(peer,"/project/screens/api/layout-remove-plan",new{ids=new[]{id}})==403,"Participant removed button");
                await peer.Open(id);await peer.Input(id,"Name","Peer pending");await peer.Wait(Page.State(id,"Name")+".dirty");await peer.Close(id);
                await Preview(p,"Startcopy");await p.Click(C("#widget-save"));
                await peer.Wait("$('closed-drafts').textContent.includes('반박')",10);
                await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                await p.Wait(Inside("tableGroup===null"));That(Frames(store).Count==6,"Peer rebuttal committed");
                await peer.Open(id);await peer.Wait(Page.State(id,"Name")+".input.value==='Peer pending'");
                Console.WriteLine("Editor 403 for deletion. Closed peer draft rebutted removal and reopened unchanged at r6.");
            }
            await Preview(p,"Leftcopy");await p.Wait(C("#widget-message")+".textContent.includes('4개')");
            await p.Capture(Path.Combine(tools.Evidence,"widget-remove.png"));
            await Play(p,host,6,true);
            await Step(p,7);
            await p.Wait("!"+Remove("Leftcopy")+"&&!"+Remove("Startcopy")+"&&"+Inside("layoutValue('Sample.Screens::Start','Text')==='original draft'&&uiCatalog.family().list('Sample.Screens::Inset').length===1"));
            That(Frames(store).Count==7,"Unexpected extra save");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait("!"+Remove("Leftcopy")+"&&!"+Undo()+".hidden");
            await Play(p,host,7,false);
            await Step(p,8,true);await p.Wait(Siblings("Leftcopy","Insetcopy,Startcopy"));
            await p.Wait(Inside("layoutValue(uiCatalog.family().list('Sample.Screens::Insetcopy')[0],'SourceUI')==='Sample.Screens::Right'"));
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(Siblings("Leftcopy","Insetcopy,Startcopy")+"&&"+Box("Leftcopy")+".offsetLeft===112");
            await Play(p,host,8,true);
            That(Frames(store).Count==8,"Unexpected save after restore");
            string instance=(await p.Eval(Inside("shortName(uiCatalog.family().list('Sample.Screens::Inset')[0])"))).S();
            await p.Click(Select(instance));
            await p.Fill(Field(instance,"SourceUI"),ns+"Leftcopy");
            await Preview(p,"Leftcopy");await p.Click(C("#widget-save"));
            await p.Wait(C("#widget-message")+".textContent.includes('미저장')");
            That(Frames(store).Count==8,"Uncommitted incoming reference lost");
            await p.Click(C("#layout-save"));await p.Wait(model+".info.revision===9");
            await p.Click(Remove("Leftcopy"));await p.Wait(C("#widget-message")+".textContent.includes('보호')");
            That(Frames(store).Count==9,"Deleted active instance source");
            Console.WriteLine("Draft and confirmed inbound SourceUI protect Leftcopy r8/r9.");
            await Preview(p,instance);await Step(p,10);
            await p.Wait(Select("Inset")+".checked&&!"+Remove(instance)+"&&"+Remove("Leftcopy"));
            await Step(p,11,true);
            await p.Wait(Inside("layoutValue("+J(ns+instance)+",'SourceUI')==='Sample.Screens::Leftcopy'")+"&&"+Remove(instance));
            That(Frames(store).Count==11,"Single instance removal/Undo");
        }
        Same(source,original);
        pass("Home widget removal, owner closure, viewer, cancel, drafts, parent, atomic Undo, restart and Play");
    }
}
