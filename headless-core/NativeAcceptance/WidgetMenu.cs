using static Check;

sealed partial class Scenarios
{
    public async Task WidgetMenu()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widget-menu"),store=source+"-store",config=source+"-home.json";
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
        string Changes(int count)=>C("#layout-canvas")+".dataset.dirty==='"+count+"'";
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

            string Name(string key)=>C("[data-widget-rename='"+ns+key+"']");
            string Options(string key)=>C("[data-widget-options='"+ns+key+"']");
            string Command(string command)=>C("[data-widget-command='"+command+"']");
            string Undo(string key)=>C("[data-widget-name-undo='"+ns+key+"']");
            string Menu(string key)=>C("[data-widget-menu='"+ns+key+"']");
            async Task Focus(string el){await p.Eval("("+el+").focus()");await p.Wait("("+el+").matches(':focus')");}
            string Label(string key)=>C("[data-widget-label='"+ns+key+"']");
            async Task TapLabel(string key){
                await p.Wait(Inside("!layoutState.scheduled")+"&&"+Label(key)+"?.isConnected");
                await p.ProjectPointer(Label(key),Label(key));
            }
            async Task SelectLabel(string key){
                string checkedIds=Inside("JSON.stringify([...layoutState.selected])");
                var before=(await p.Eval(checkedIds)).S();
                await TapLabel(key);
                await p.Wait(Move(key)+"?.matches(':focus')&&"+Move(key)+".parentElement.getAttribute('aria-current')==='true'&&"+
                    C("#layout-canvas [data-preview-current]")+"?.dataset.layoutId==="+J(ns+key)+"&&!"+Name(key));
                That((await p.Eval(checkedIds)).S()==before,"Tree selection changed the save group");
            }
            async Task EditLabel(string key){
                await TapLabel(key);await p.Wait(Name(key)+"?.matches(':focus')",4);
            }
            async Task Rename(string key,string text){
                await Focus(Move(key));await p.KeyPress("F2","F2",113);
                await p.Wait(Name(key)+"?.matches(':focus')",4);
                await p.Fill(Name(key),text);await p.KeyPress("Enter","Enter",13);
                await p.Wait(Move(key)+"?.textContent==="+J(text.Trim()),5);
            }
            async Task Save(int revision){
                await p.Click(C("#layout-save"));await p.Wait(model+".info.revision==="+revision+"&&"+Changes(0));
            }
            await p.Wait(Inside("!layoutState.scheduled"));
            await SelectLabel("Back");await SelectLabel("Start");
            await p.KeyPress("Enter","Enter",13);await p.Wait("!"+Name("Start"));
            await p.ProjectPointer(Label("Start"),Move("Left"),true);
            await p.Wait("!"+Name("Start")+"&&"+Changes(0)+"&&"+Inside("!widgetTreeDrag.active"));
            await SelectLabel("Back");await EditLabel("Back");
            await p.Fill(Name("Back"),"Ignored");await p.KeyPress("Escape","Escape",27);
            await p.Wait(Move("Back")+"?.matches(':focus')&&"+Label("Back")+".textContent==='Back'&&"+Changes(0));
            await p.ProjectPointer(Options("Back"),Options("Back"));
            await p.Wait(Menu("Back")+"?.isConnected&&!"+Name("Back"));
            await p.KeyPress("Escape","Escape",27);
            That(Frames(store).Count==0,"Selection, drag or cancel auto-saved");
            Console.WriteLine("I02 pointer first selection matches preview, no check changes, Enter and drag do not rename, label reselect, Esc and options focus");
            await p.ProjectPointer(Move("Start"));
            await p.Wait(Menu("Start")+"?.matches(':popover-open')&&"+Command("rename")+".matches(':focus')",5);
            await p.Wait(Inside("(()=>{const m=document.querySelector('[data-widget-menu]').getBoundingClientRect(),r=document.querySelector('[data-widget-move=\"Sample.Screens::Start\"]').getBoundingClientRect();return m.left>=7&&m.top>=7&&m.right<=innerWidth-7&&m.bottom<=innerHeight-7&&Math.abs(m.left-Math.min(r.left+r.width/2,innerWidth-m.width-8))<2&&Math.abs(m.top-Math.min(r.top+r.height/2,innerHeight-m.height-8))<2})()"));
            await p.Capture(Path.Combine(tools.Evidence,"widget-menu.png"));
            await p.KeyPress("Escape","Escape",27);
            await p.Wait("!"+Menu("Start")+"&&"+Options("Start")+".matches(':focus')");
            await p.KeyPress("F10","F10",121,8);await p.Wait(Menu("Start")+"?.isConnected");
            await p.Click(Command("rename"));await p.Wait(Name("Start")+"?.value==='Start'");
            await p.Fill(Name("Start"),"  ＢＡＣＫ  ");await p.KeyPress("Enter","Enter",13);
            await p.Wait(Name("Start")+"?.getAttribute('aria-invalid')==='true'");
            await p.KeyPress("F2","F2",113);await p.KeyPress("Delete","Delete",46);await p.KeyPress("d","KeyD",68,2);
            await p.Wait(Name("Start")+"?.isConnected&&"+C("#widget-confirm")+".hidden");
            await p.KeyPress("Escape","Escape",27);await p.Wait(Move("Start")+"?.textContent==='Start'&&"+Changes(0));
            await p.ProjectPointer(Move("Back"));await p.Wait(Menu("Back")+"?.isConnected");
            await p.ProjectPointer(Move("Left"));await p.Wait("!"+Menu("Back")+"&&"+Menu("Left")+"?.isConnected");
            // Left's popover can cover its child row. Dismiss it before
            // pointing at Start, after verifying Back -> Left replacement.
            await p.KeyPress("Escape","Escape",27);await p.Wait("!"+Menu("Left")+"&&"+Options("Left")+".matches(':focus')");
            await p.ProjectPointer(Move("Start"));await p.Wait(Menu("Start")+"?.isConnected");
            await p.Click(Command("copy"));await p.Wait("!"+C("#widget-confirm")+".hidden&&"+C("#widget-message")+".textContent.includes('Start')");
            await p.Click(C("#widget-cancel"));
            await p.Click(Options("Start"));await p.Click(Command("remove"));
            await p.Wait(C("#widget-confirm")+".hidden&&"+C("#widget-message")+".textContent.includes('보호')");
            await p.Click(Options("Left"));await p.Wait(Menu("Left")+"?.isConnected");
            await p.ProjectPointer(C("#layout-status"));await p.Wait("!"+Menu("Left"));
            if(!(await p.Eval(Select("Left")+".checked"))!.GetValue<bool>())await p.Click(Select("Left"));
            await p.Fill(Field("Left","Layout"),"row");await p.Wait(Field("Left","Layout")+".value==='row'&&"+Changes(1));
            await p.Click(Options("Left"));await p.Click(Command("Gap"));
            await p.Fill(C("[data-widget-edit=Gap]"),"8");await p.KeyPress("Escape","Escape",27);
            await p.Wait("!"+C("[data-widget-property]")+"&&"+Field("Left","Gap")+".value==='0'&&"+Changes(1));
            await p.Click(Options("Left"));await p.Click(Command("Gap"));
            await p.Fill(C("[data-widget-edit=Gap]"),"8");await p.Click(C("[data-widget-property] button[type=submit]"));
            await p.Wait(Field("Left","Gap")+".value==='8'&&"+Changes(2));
            await p.Fill(Field("Left","Gap"),"0");await p.Wait(Changes(1));
            await p.Fill(Field("Left","Layout"),"canvas");await p.Wait(Changes(0));
            Console.WriteLine("Outside dismiss, row Gap dialog Escape retained 0, Apply staged 8, reset without saving");
            if(!(await p.Eval(Select("Back")+".checked"))!.GetValue<bool>())await p.Click(Select("Back"));
            await p.Fill(Field("Back","Name"),"Start");await p.Wait(Move("Back")+".textContent==='Start'&&"+C("#layout-save")+".disabled");
            await SelectLabel("Start");await SelectLabel("Back");await EditLabel("Back");
            await p.Fill(Name("Back"),"ＳＴＡＲＴ");await p.Enter();
            await p.Wait(Name("Back")+"?.getAttribute('aria-invalid')==='true'&&!"+Name("Start"));
            await p.KeyPress("Escape","Escape",27);await p.Wait(Field("Back","Name")+".value==='Start'&&"+Changes(1));
            await EditLabel("Back");await p.Fill(Name("Back"),"  Return  ");
            await p.Capture(Path.Combine(tools.Evidence,"widget-label.png"));
            await p.Enter();
            Console.WriteLine("I02 same title Start, duplicate rejected, Esc preserved Back draft, reselect edits Back only");
            await p.Wait(Move("Start")+".textContent==='Start'&&"+Field("Back","Name")+".value==='Return'");
            await Focus(Move("Back"));await p.KeyPress("F2","F2",113);await p.Fill(Name("Back"),"Discard");
            await p.KeyPress("Escape","Escape",27);await p.Wait(Move("Back")+"?.textContent==='Return'");
            await Focus(Field("Back","Name"));await p.KeyPress("F2","F2",113);
            await p.KeyPress("F10","F10",121,8);await p.KeyPress("Delete","Delete",46);
            await p.Wait("!"+Menu("Back")+"&&!"+Name("Back")+"&&"+C("#widget-confirm")+".hidden");
            await p.Fill(Field("Back","Name"),"Back");await p.Wait(Changes(0));
            That(Frames(store).Count==0,"Menu changed confirmed data");
            Console.WriteLine("Right click bounds, keyboard menu, normalized duplicates, exact row, Escape, field keys, protected source and copy cancel");
            var ticket=await host.ParticipantReply("invite screens Reader viewer",true);
            await using(var guest=await browser.NewPage(host.Url+"project/screens/")){
                await guest.Fill(Q("#token"),ticket["invitation"].S());await guest.Click(Q("#join"));await guest.Wait("connected&&!canWrite");
                if((await guest.Eval(Q("#finder")+".hidden"))!.GetValue<bool>())await guest.Click(Q("#finder-toggle"));
                await guest.Fill(Q("#catalog-search"),ns+"Left");await guest.Click(Q("[data-select-id='"+ns+"Left']"));await guest.Click(Q("#layout-open"));
                await guest.Wait("!layoutState.loading&&"+Q("[data-widget-move='"+ns+"Back']")+"?.draggable===false&&layoutValue('Sample.Screens::Back','Panel')==='Sample.Screens::Right'");

                string row=Q("[data-widget-move='"+ns+"Back']");
                var label=Q("[data-widget-label='"+ns+"Back']");
                await guest.PointerClick(label);await guest.PointerClick(label);
                await guest.Wait(row+".parentElement.getAttribute('aria-current')==='true'&&!document.querySelector('[data-widget-rename]')");
                await guest.Eval(row+".focus()");await guest.KeyPress("F2","F2",113);
                await guest.Eval(row+".scrollIntoView({block:'center',inline:'nearest'})");
                Console.WriteLine("Reader after reselect and F2 "+J(await guest.Eval("(e=>{const r=e.getBoundingClientRect();return [e.textContent,r.top,r.bottom,document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)?.outerHTML.slice(0,140)]})("+row+")")));
                await guest.PointerContextMenu(row);
                That((await guest.Eval("!document.querySelector('[data-widget-options],[data-widget-rename],[data-widget-menu]')"))!.GetValue<bool>(),"Viewer menu enabled");
                That(await Api(guest,"/project/screens/api/propose",new{id=ns+"Back",field="Name",version=0})==403,"Viewer renamed");
            }
            await SelectLabel("Start");await EditLabel("Start");
            await p.Fill(Name("Start")," Launch ");await p.Eval(Name("Start")+".blur()");
            await p.Wait(Move("Start")+"?.textContent==='Launch'&&"+Changes(1));
            That(Frames(store).Count==0,"Blur saved automatically");await Save(1);
            await p.Wait(Undo("Start")+"?.disabled===false",6);
            await p.Click(Undo("Start"));await p.Wait(Changes(1)+"&&"+Move("Start")+".textContent==='Start'");
            That(Frames(store).Count==1,"Undo silently saved");await Save(2);
            await p.Click(Options("Start"));await p.Click(Command("Text"));
            await p.Fill(C("[data-widget-edit=Text]"),"  GO  ");
            await p.Click(C("[data-widget-property] button[type=submit]"));
            await p.Wait(Field("Start","Text")+".value==='GO'&&"+Move("Start")+".textContent==='Start'");
            await Rename("Start","Launch");await Save(3);
            await p.Click(Undo("Start"));await p.Wait(C("#layout-status")+".textContent.includes('독립적으로')");
            await p.Click(C("#layout-undo"));await p.Wait(model+".info.revision===4&&"+Changes(0)+"&&"+Move("Start")+".textContent==='Start'&&"+Field("Start","Text")+".value===''");
            await SelectLabel("Back");await SelectLabel("Start");await EditLabel("Start");
            await p.Fill(Name("Start"),"Launch");await p.Enter();
            await p.Wait(Changes(1)+"&&"+Label("Start")+"?.textContent==='Launch'");
            That(Frames(store).Count==4,"Label Enter implicitly saved");
            await Save(5);
            Console.WriteLine("Viewer refused. Single name r1 inverse draft saved r2, Name and Text r3 refuse partial inverse, group Undo r4, Launch r5");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            await p.Wait(Move("Start")+"?.textContent==='Launch'&&"+Move("Back")+".textContent==='Back'");
            await CheckTextPlay(p,host,5,ns+"Start",row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+"Left"&&v["Name"]!["scalar"].S()=="Launch"&&v["Text"]!["scalar"].S()==""&&v["Id"]!["scalar"].I()==1&&v["Action"]!["reference"].S()==ns+"ActivateBody","Rename damaged linkage");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");

                await game.PointerClickAt(box!["x"].D()+60*box["s"].D(),box["y"].D()+90*box["s"].D());
                const string read="(()=>{const ctx=canvas.getContext('2d'),green=x=>ctx.getImageData(x,90,1,1).data[1];return [job.frame.inputAck,green(60),green(240)]})()";
                try{await game.Wait("JSON.stringify("+read+")==='[1,208,120]'",10);}
                finally{Console.WriteLine("Play r5 [ack,Launch G,Back G] "+J(await game.Eval(read)));}
                await game.Capture(Path.Combine(tools.Evidence,"menu-hit.png"));
            });
            That(Frames(store).Count==5,"Unexpected save");
        }
        Same(source,original);
        pass("Home widget menu, label reselect and keyboard rename, exact identity, viewer, cancel, Undo, restart and approved Play");
    }
}
