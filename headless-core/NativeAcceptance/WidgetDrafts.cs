using static Check;

sealed partial class Scenarios
{
    static async Task SaveNewWidget(Page page,Func<string,string> inside)
    {
        await page.Wait(inside("!layoutState.scheduled&&!document.querySelector('dialog[open]')"));
        // Older placement profiles have no CanvasLayout authoring grant.
        if((await page.Eval(inside("copyEnabled&&layoutState.pictureOwner&&layoutState.documentAuthoring")))!.GetValue<bool>())
        {
            await page.Click(inside("document.querySelector('#layout-save')"));
            // A local child already satisfies a family lookup before the
            // save receipt and the authorized hierarchy have been applied.
            await page.Wait(inside("!pendingWidgets.size&&!widgetRequest&&!tableGroup&&!layoutState.loading&&"+
                "layoutState.opening!==layoutState.serial&&!layoutState.scheduled&&!layoutState.createdPending.size"));
        }
    }

    public async Task WidgetDrafts()
    {
        const string ns="Sample.Screens::",model="editors.get('screens')";
        string source=Path.Combine(tools.Root,"widget-drafts"),store=source+"-store",config=source+"-home.json";
        CopyWidgetProject(source);
        string[] boxes=new string[3],buttons=new string[3],labels=["One","Two","Three"];
        var original=Snapshot(source);
        string[] before=[];
        static string[] OutputHashes(string artifact){
            var receipt=Parse(File.ReadAllText(Path.Combine(artifact,"reconstruction-receipt.json")));
            return Hashes(receipt["report"]!["output"].S());
        }
        static string[] Hashes(string dir)=>Directory.GetFiles(dir,"*.dll",SearchOption.AllDirectories)
            .Select(f=>Path.GetFileName(f)+"="+Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f)))).Order().ToArray();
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
            string Search(string name)=>Inside("[...layoutState.ids].find(id=>widgetTitle(id)==="+J(name)+")");
            async Task<string> Find(string name){
                await p.Wait("!!"+Search(name),8);
                return (await p.Eval(Search(name))).S()[ns.Length..];
            }
            async Task Add(string kind,string name){
                await p.Wait(Inside("!layoutState.loading&&!layoutState.scheduled"));
                await p.Click(C("#layout-add"));await p.Click(C("[data-widget-choice="+kind+"]"));
                string type=kind=="button"?"button":"panel";
                await p.Fill(C("[data-"+type+"-name]"),name);
                if(type=="button"){
                    await p.Fill(C("[data-button-action]"),ns+"ActivateBody");
                    await p.Fill(C("[data-text-value]"),"One");
                }
                await p.Click(C("[data-"+type+"-create]"));
            }
            var ticket=await host.ParticipantReply("invite screens Editor editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/screens/");
            await peer.Fill(Q("#token"),ticket["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");
            That(await Api(peer,"/project/screens/api/finder/copy-plan",new{ids=new[]{ns+"Left"},widget=true,declarations=new[]{new{parent=ns+"Left",name="Fake",schema="CanvasLayout"}}})==403,"Peer staged an unauthorized layout");
            if((await p.Eval(Select("Left")+".checked"))!.GetValue<bool>())await p.Click(Select("Left"));
            await p.Click(Select("Left"));await Add("column","Stack");
            boxes[0]=await Find("Stack");
            await p.Fill(Field(boxes[0],"Width"),"34");await p.Fill(Field(boxes[0],"Height"),"44");
            await p.Fill(Field(boxes[0],"X"),"-38");
            await Add("button","Tap");buttons[0]=await Find("Tap");
            await p.ProjectPointer(Move(boxes[0]));
            string copy=C("[data-widget-command=copy]");
            await p.Wait(copy+"?.isConnected");await p.ProjectPointer(copy,copy);
            for(int i=1;i<3;i++){
                boxes[i]=await Find("Stack "+(i+1));buttons[i]=await Find("Tap "+(i+1));
                await p.Wait(Field(buttons[i],"Text")+"?.value==="+J(labels[i-1]));
                await p.Fill(Field(boxes[i],"X"),((i-1)*38).ToString());
                await p.Fill(Field(buttons[i],"Text"),labels[i]);
                if(i==1){
                    await p.Wait(Inside("!layoutState.scheduled"));
                    await p.ProjectPointer(Move(boxes[i]));await p.Wait(copy+"?.isConnected");await p.KeyPress("Escape","Escape",27);
                    await p.KeyPress("d","KeyD",68,2);
                }
            }
            for(int i=0;i<3;i++){
                await p.Wait(Field(buttons[i],"Panel")+".value==="+J(ns+boxes[i])+"&&"+Field(buttons[i],"Text")+".value==="+J(labels[i]));
                await p.Wait(Box(boxes[i])+".offsetLeft==="+(5+38*i));
            }
            await p.Wait(Inside("new Set([...pendingWidgets.keys()].map(id=>layoutValue(id,'Id'))).size===6"));
            await p.ProjectPointer(Move(boxes[2]));await p.Wait(copy+"?.isConnected");await p.KeyPress("Escape","Escape",27);
            await p.KeyPress("d","KeyD",68,2);
            string spare=await Find("Stack 4"),child=await Find("Tap 4");
            await p.Click(Select(spare));await p.Wait("!"+Select(child)+".checked");
            await p.Click(Select(boxes[2]));await p.Click(Select(boxes[2]));
            await p.Click(C("#layout-close"));await p.Click(C("#layout-open"));
            await p.Wait(Inside("!layoutState.loading&&pendingWidgets.size===8"));
            foreach(string name in boxes)await p.Click(Select(name));
            await p.Wait("!"+C("#layout-save")+".disabled");
            await p.Fill(C("#layout-screen"),ns+"Compact");
            await p.Wait(Inside("!layoutState.scheduled"));
            await p.Capture(Path.Combine(tools.Evidence,"drafts.png"));
            That(Frames(store).Count==0,"Published local creation");
            foreach(string name in boxes.Concat(buttons))
                That(!(await peer.Eval("catalogEntries.has("+J(ns+name)+")"))!.GetValue<bool>(),"Peer read draft");
            Console.WriteLine("Three private column/button pairs. Context menu and Ctrl+D retain independent text and parents.");
            async Task Step(string command,int rev){
                await p.Click(C(command));
                try{await p.Wait(model+".info.revision==="+rev+"&&"+Inside("!layoutState.loading&&!tableGroup"),12);}
                finally{Console.WriteLine("r"+rev+" "+J(await p.Eval(Inside("[$('widget-message').textContent,$('layout-status').textContent,pendingWidgets.size]"))));}
                That(Frames(store).Count==rev,"Expected one journal commit");
            }
            const string independent=ns+"Start";
            await peer.Open(independent);await peer.Input(independent,"Name","Local only");
            await peer.Wait(Page.State(independent,"Name")+".dirty");await peer.Close(independent);
            await Step("#layout-save",1);
            await p.Wait(Inside("pendingWidgets.size===2&&layoutState.selected.size===6"));
            await p.Wait(Inside("layoutValue('Sample.Screens::Start','Name')==='Start'"));
            await peer.Open(independent);
            await peer.Wait(Page.State(independent,"Name")+".input.value==='Local only'");
            await peer.Input(independent,"Name","Start");await peer.Close(independent);
            string affected=ns+buttons[1];
            await peer.Open(affected);await peer.Input(affected,"Name","Peer pending");
            await peer.Wait(Page.State(affected,"Name")+".dirty");await peer.Close(affected);
            await p.Click(C("#widget-undo"));
            await peer.Wait("$('closed-drafts').textContent.includes('반박')",12);
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside("tableGroup===null"));That(Frames(store).Count==1,"Peer rebuttal committed");
            await peer.Open(affected);await peer.Wait(Page.State(affected,"Name")+".input.value==='Peer pending'");
            await peer.Input(affected,"Name","Tap 2");await peer.Wait("!"+Page.State(affected,"Name")+".dirty");await peer.Close(affected);
            Console.WriteLine("Peer unrelated draft retained, child conflict rebutted whole Undo at r1, child draft intact");
            await Step("#widget-undo",2);
            foreach(string name in boxes.Concat(buttons))await p.Wait("!"+Move(name));
            await Step("#widget-remove-undo",3);
            foreach(string name in boxes.Concat(buttons))await p.Wait(Select(name)+"?.checked");
            async Task<string> BuildLayout(int revision){
                await p.Click(Q("#build"));
                string job=model+".jobs.find(j=>j.kind==='build'&&j.revision==="+revision+")";
                await p.Wait(job+"?.state==='awaiting-approval'",120);
                string key=(await p.Eval(job+".id")).S();
                var review=await host.Review(key);
                That(review["revision"].I()==revision,"Expected confirmed tree");
                await host.Command("approve "+key+" "+review["approval"].S());
                await p.Wait(job+".state==='completed'",180);
                return await host.Artifact(key);
            }
            before=OutputHashes(await BuildLayout(3));
            await p.Fill(Field(buttons[2],"Text"),"Last");labels[2]="Last";
            await Step("#layout-save",4);
            var updated=await BuildLayout(4);
            var hashes=OutputHashes(updated);
            var metrics=Parse(File.ReadAllText(Path.Combine(updated,"reconstruction-receipt.json")))["buildCost"];
            File.WriteAllText(Path.Combine(tools.Evidence,"widget-data.json"),J(new{before,hashes,metrics}));
            That(before.Length>0&&hashes.SequenceEqual(before),"Widget data changed executable DLLs");
            That(new[]{"compiledUnits","packs","links","contracts"}.All(k=>metrics![k].I()==0),"Widget data triggered a compiler or linker");
            Console.WriteLine($"Layout r3->4 {hashes.Length} unchanged DLLs, compile/link 0");
            That(!(await peer.Eval("catalogEntries.has("+J(ns+spare)+")"))!.GetValue<bool>(),"Unselected child published");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host)){
            for(int i=0;i<buttons.Length;i++){
                await p.Wait(Inside("layoutValue("+J(ns+buttons[i])+",'Text')==="+J(labels[i])+"&&layoutValue("+J(ns+buttons[i])+",'Panel')==="+J(ns+boxes[i])));
            }
            await p.Wait(Inside("![...layoutState.ids].some(id=>widgetTitle(id)==='Stack 4')"));
            await CheckTextPlay(p,host,4,ns+buttons[2],row=>{
                var v=row["typedData"]!;
                That(v["Panel"]!["reference"].S()==ns+boxes[2]&&v["Action"]!["reference"].S()==ns+"ActivateBody","Parent or external action lost");
            },async game=>{
                await game.Wait("!window.opener&&runOutput?.tapImage?.width===300&&runOutput.tapImage.height===180&&job.frame.inputEnabled&&runOutput.tapSend");
                var box=await game.Eval("(()=>{const r=canvas.getBoundingClientRect(),s=Math.min(r.width/canvas.width,r.height/canvas.height);return {x:r.left+(r.width-canvas.width*s)/2,y:r.top+(r.height-canvas.height*s)/2,s}})()");
                for(int i=0;i<3;i++){
                    await game.PointerClickAt(box!["x"].D()+(22+i*38)*box["s"].D(),box["y"].D()+90*box["s"].D());
                    const string read="""
                      (()=>{const ctx=canvas.getContext('2d'),green=x=>ctx.getImageData(x,74,1,1).data[1];
                        let ticks=0;
                        while(ticks<300&&ctx.getImageData(ticks,0,1,1).data[1]===208)ticks++;
                        return {ack:job.frame.inputAck,green:[22,60,98].map(green),ticks}})()
                      """;
                    int[] green=[120,120,120];green[i]=208;
                    string expected=J(new{ack=i+1,green,ticks=1+i*6});
                    try{await game.Wait("JSON.stringify("+read+")==="+J(expected),10);}
                    finally{Console.WriteLine("Play expected="+expected+" actual="+J(await game.Eval(read)));}
                }
                await game.Capture(Path.Combine(tools.Evidence,"draft-hit.png"));
            });
        }
        Same(source,original);
        pass("Unregistered widget authoring, local copies, selection, Undo/Redo, restart and independent hits");
    }
}
