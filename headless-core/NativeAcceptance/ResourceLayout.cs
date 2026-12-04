using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ResourceLayout()
    {
        string root=Path.Combine(tools.Root,"resource-layout-example");
        var prepared=await tools.Probe("--prepare-local-editor-example",root);
        string store=prepared["store"].S(),source=Path.GetDirectoryName(prepared["project"].S())!,config=prepared["catalog"].S(),journal=Path.Combine(store,"resources.journal");
        var original=Snapshot(source);
        string file=Path.Combine(tools.Root,"layout note.txt"),text="asset\n"+new string('A',30000);
        HostTools.WriteFixtureText(file,text);
        string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file))).ToLowerInvariant();
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('counter')",data=model+".resources";
        string Selector(string attribute,string id)=>"document.querySelector("+J("["+attribute+"=\""+id+"\"]")+")";
        async Task<Page> Owner(HomeHost host,string id="counter")
        {
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project="+id+"]')");
            string selectedModel="editors.get("+J(id)+")";
            await p.Wait(selectedModel+"?.ready===true");await p.Click(E("resource-toggle"));await p.Wait(selectedModel+".resources!=null");return p;
        }
        async Task<string> Stage(Page p,string control,int revision)
        {
            await p.Click(E(control));await p.Wait(model+".resourceLayoutDraft?.revision==="+(revision-1)+"&&!"+E("resource-layout-confirm")+".disabled");
            return (await p.Eval(model+".resourceLayoutDraft.command")).S();
        }
        async Task Confirm(Page p,int revision)
        {
            await p.Click(E("resource-layout-confirm"));
            try{await p.Wait(data+".revision==="+revision+"&&"+model+".resourceLayoutDraft===null&&!"+model+".resourceSending");}
            catch(TimeoutException error){throw new InvalidOperationException("Resource layout receipt: "+(await p.Eval(E("resource-status")+".textContent")),error);}
        }
        async Task<(string Id,string Command)> Folder(Page p,string name,int revision)
        {
            await p.Fill(E("resource-layout-name"),name);string command=await Stage(p,"resource-new-folder",revision);
            string id=(await p.Eval(model+".resourceLayoutDraft.resource")).S();await Confirm(p,revision);return(id,command);
        }
        async Task SelectFolder(Page p,string id)=>await p.Fill(E("resource-folder"),id);
        async Task<int> Direct(Page p,object body,string path="/home/resources/layout")=>(await p.Eval("(async()=> (await fetch("+J(path)+",{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(body))+"})).status)()")).I();
        static string Command()=>Guid.NewGuid().ToString("N");
        string outer="",inner="",asset="",removeCommand="";
        const string obj="Project.CounterStudio::Counter";
        string Inside(string id,string expression)=>"document.querySelector('iframe[data-project='+ "+J(id)+" +']').contentWindow.eval("+J(expression)+")";
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            That(!File.Exists(journal),"Empty resource layout created on read");
            var first=await Folder(p,"자료",1);outer=first.Id;
            await SelectFolder(p,outer);
            var nested=await Folder(p,"하위",2);inner=nested.Id;
            byte[] before=ReadObservedBytes(journal);
            That(await Direct(p,new{id="counter",revision=2,command=Command(),operation="move",resource=outer,parent=inner})==409,"Folder cycle accepted");
            That(await Direct(p,new{id="counter",revision=2,command=Command(),operation="undo",resource=outer,undoOf=first.Command})==409&&before.AsSpan().SequenceEqual(ReadObservedBytes(journal)),"Undo creation orphaned children");
            await SelectFolder(p,inner);await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft?.parent==="+J(inner));
            await p.Eval("(()=>{const f=window.fetch;window.fetch=async(path,options)=>{if(path==='/home/resources/import')window.fixtureLayoutImport=JSON.parse(options.body);return f(path,options)}})()");
            await p.Click(E("resource-import"));await p.Wait(data+".revision===3&&"+model+".resourceDraft===null");
            asset=(await p.Eval(data+".items[0].id")).S();
            That((await p.Eval(data+".items[0].parent==="+J(inner)+"&&"+data+".items[0].hash==="+J(hash)))!.GetValue<bool>(),"Import did not retain destination/hash");
            await p.Click(Selector("data-resource-id",asset));await p.Wait(model+".resourceRead?.preview==="+J(text));
            long priorLength=new FileInfo(journal).Length;
            await p.Fill(E("resource-layout-name"),"새 이름.txt");string rename=await Stage(p,"resource-rename",4);await Confirm(p,4);
            That((await p.Eval(data+".items[0].name==='새 이름.txt'&&"+data+".items[0].hash==="+J(hash)))!.GetValue<bool>()&&new FileInfo(journal).Length-priorLength<5000,"Rename rewrote bytes or changed hash");
            await p.Fill(E("resource-move-parent"),"");string move=await Stage(p,"resource-move",5);await Confirm(p,5);
            That((await p.Eval(data+".items[0].parent===null"))!.GetValue<bool>(),"Move did not use stable root");
            await p.Fill(E("resource-undo-choice"),move);await Stage(p,"resource-undo",6);await Confirm(p,6);
            That((await p.Eval(data+".items[0].parent==="+J(inner)))!.GetValue<bool>(),"Move undo failed");
            // Same-value-away-and-back is not exact mutation authority.
            That(await Direct(p,new{id="counter",revision=6,command=Command(),operation="undo",resource=asset,undoOf=rename})==409,"Old rename undo crossed newer mutation");
            await SelectFolder(p,"");await p.Click(Selector("data-resource-folder-id",outer));
            removeCommand=await Stage(p,"resource-remove",7);
            That((await p.Eval(E("resource-layout-preview")+".textContent.includes('3개')&&"+data+".items.length===1"))!.GetValue<bool>(),"Subtree preview silently removed descendants");
            await Confirm(p,7);
            That((await p.Eval(data+".items.length===0&&"+data+".folders.length===0"))!.GetValue<bool>(),"Grouped removal not atomic");
            That(await Direct(p,new{id="counter",resource=asset,hash},"/home/resources/read")==409,"Removed copy remained accessible");
            var replay=await p.Eval("(async()=>{const r=await fetch('/home/resources/import',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify(fixtureLayoutImport)});return r.ok?await r.json():null})()");
            That(replay?["replayed"]?.GetValue<bool>()==true&&replay["item"]?["present"]?.GetValue<bool>()==false&&replay["revision"].I()==7,"Old import replay resurrected removed copy");
            var unrelated=await Folder(p,"독립",8);
            await p.Fill(E("resource-undo-choice"),removeCommand);await Stage(p,"resource-undo",9);await Confirm(p,9);
            That((await p.Eval(data+".folders.some(x=>x.id==="+J(unrelated.Id)+")&&"+data+".folders.some(x=>x.id==="+J(inner)+"&&x.parent==="+J(outer)+")&&"+data+".items[0].parent==="+J(inner)+"&&"+data+".items[0].hash==="+J(hash)))!.GetValue<bool>(),"Grouped undo lost unrelated folder or original identities");
            // Actual competing owner Home tabs: local preview retains
            // its revision when another confirms, never silently rebase.
            await using(var peer=await Owner(host))
            {
                await SelectFolder(peer,outer);await peer.Click(Selector("data-resource-folder-id",inner));
                await peer.Fill(E("resource-layout-name"),"오래된 이름");await Stage(peer,"resource-rename",10);
                await SelectFolder(p,outer);await p.Click(Selector("data-resource-folder-id",inner));await p.Fill(E("resource-layout-name"),"현재 이름");
                await Stage(p,"resource-rename",10);await Confirm(p,10);
                before=ReadObservedBytes(journal);
                await peer.Click(E("resource-layout-confirm"));await peer.Wait(model+".resourceLayoutDraft?.revision===9&&!"+model+".resourceSending&&"+E("resource-status")+".textContent.includes('유지')");
                That(before.AsSpan().SequenceEqual(ReadObservedBytes(journal)),"Stale layout overwrote current metadata");
                await peer.Click(E("resource-layout-cancel"));await peer.Click(E("project-close"));await peer.Wait("!editors.has('counter')");
            }
            That(Frames(store).Count==0,"Asset layout changed project declaration history");Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            That((await p.Eval(data+".revision===10&&"+data+".folders.some(x=>x.id==="+J(inner)+"&&x.name==='현재 이름'&&x.parent==="+J(outer)+")"))!.GetValue<bool>(),"Folder topology/revision lost after restart");
            await SelectFolder(p,inner);await p.Click(Selector("data-resource-id",asset));await p.Wait(model+".resourceRead?.preview==="+J(text));
            That((await p.Eval(model+".resourceRead.item.hash==="+J(hash)))!.GetValue<bool>()&&Frames(store).Count==0,"Resource restart changed bytes or project revisions");
            await p.Click(E("resource-close"));
            await p.Eval(Inside("counter",Page.OpenAction(obj)));await p.Wait(Inside("counter",Page.State(obj,"Count")+".saved.value===3"));
            await p.Fill(Inside("counter",Page.State(obj,"Count")+".input"),"7");await p.Click(Inside("counter",Page.State(obj,"Count")+".save"));
            await p.Wait(Inside("counter",Page.State(obj,"Count")+".saved.value===7"));await p.Wait(model+".info.revision===1");
            Same(source+"-offline",original);
        }
        pass("native managed asset logical folder hierarchy, exact destination, rename/move and grouped subtree remove/Undo, immutable bytes, cycle/ABA/stale/old replay guards, independent owner tabs, source-offline replay and zero declaration commits during layout");
        string package=Path.Combine(tools.Root,"native-editor-package"),restore=Path.Combine(tools.Root,"restored-editor-package"),wrong=Path.Combine(tools.Root,"wrong-package");
        string approval=prepared["approval"].S();
        await tools.Refuse("--export-local-editor-package",store,"0","10",approval,"-",wrong);
        await tools.Refuse("--export-local-editor-package",store,"1","9",approval,"-",wrong);
        That(!Directory.Exists(wrong),"Stale export created output");
        var exported=await tools.Probe("--export-local-editor-package",store,"1","10",approval,"-",package);
        That(exported["compiled"]!.GetValue<bool>()==false&&exported["executed"]!.GetValue<bool>()==false,"Export implicitly compiled or executed");
        That(File.ReadAllBytes(Path.Combine(package,"assets",asset+".bin")).AsSpan().SequenceEqual(File.ReadAllBytes(file)),"Export asset bytes differ");
        var packageBytes=Snapshot(package);
        await tools.Refuse("--export-local-editor-package",store,"1","10",approval,"-",package);
        await tools.Refuse("--restore-local-editor-package",package,new string('0',64),wrong);
        That(!Directory.Exists(wrong),"Wrong digest created output");
        string tampered=Path.Combine(tools.Root,"tampered-package");
        foreach(string originalPath in Directory.EnumerateFiles(package,"*",SearchOption.AllDirectories))
        {
            string copy=Path.Combine(tampered,Path.GetRelativePath(package,originalPath));Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            HostTools.WriteFixture(copy,File.ReadAllBytes(originalPath));
        }
        string changedAsset=Path.Combine(tampered,"assets",asset+".bin");
        var altered=File.ReadAllBytes(changedAsset);altered[^1]^=1;File.WriteAllBytes(changedAsset,altered);
        var alteredPackage=Snapshot(tampered);
        await tools.Refuse("--restore-local-editor-package",tampered,exported["digest"].S(),wrong);
        That(!Directory.Exists(wrong),"Changed asset with original receipt created output");Same(tampered,alteredPackage);
        var restored=await tools.Probe("--restore-local-editor-package",package,exported["digest"].S(),restore);
        That(restored["compiled"]!.GetValue<bool>()==false&&restored["executed"]!.GetValue<bool>()==false,"Restore implicitly compiled or executed");
        await tools.Refuse("--restore-local-editor-package",package,exported["digest"].S(),restore);
        Same(package,packageBytes);Same(source+"-offline",original);
        await using(var host=await StartHome(restored["catalog"].S()))
        {
            await using var p=await Owner(host,"restored");
            const string restoredModel="editors.get('restored')";
            That((await p.Eval(restoredModel+".resources.folders.some(x=>x.id==="+J(inner)+"&&x.name==='현재 이름'&&x.parent==="+J(outer)+")&&"+restoredModel+".resources.items[0].name==='새 이름.txt'&&"+restoredModel+".resources.items[0].id==="+J(asset)))!.GetValue<bool>(),"Restored asset layout differs");
            await SelectFolder(p,inner);await p.Click(Selector("data-resource-id",asset));await p.Wait(restoredModel+".resourceRead?.preview==="+J(text));
            That((await p.Eval(restoredModel+".resourceRead.item.hash==="+J(hash)))!.GetValue<bool>(),"Restored asset hash differs");
            await p.Click(E("resource-close"));await p.Eval(Inside("restored",Page.OpenAction(obj)));await p.Wait(Inside("restored",Page.State(obj,"Count")+".saved.value===7"));
            That(Frames(restored["store"].S()).Count==0,"Restored native source unexpectedly retained history");
            await p.Click(E("run"));await p.Wait(restoredModel+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(restoredModel+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(host.Results==0,"Restore ran before explicit approval");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(restoredModel+".jobs.some(j=>j.id==="+J(job)+"&&j.state==='completed')",120);
            await p.Wait("jobLogs.get("+J(job)+")?.includes('Counter: 7')");
        }
        Same(package,packageBytes);Same(source+"-offline",original);
        pass("native exact confirmed project and resource package export, stale/digest/tampered-byte/no-overwrite refusal, restoration to separate source and managed store, stable assets and explicit approved restored Build/Run");
    }
}
