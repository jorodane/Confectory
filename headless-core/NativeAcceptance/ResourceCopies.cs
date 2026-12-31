using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ResourceCopies()
    {
        string source=Path.Combine(tools.Root,"resource-copies-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Finder",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string journal=Path.Combine(store,"resources.journal");
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string model="editors.get('shared')",data=model+".resources";
        string Selector(string attribute,string id)=>"document.querySelector("+J("["+attribute+"=\""+id+"\"]")+")";
        async Task<Page> Owner(HomeHost host,string id="shared")
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project="+id+"]')");
            string selectedModel="editors.get("+J(id)+")";
            await p.Wait(selectedModel+"?.ready===true");
            string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
            if((await p.Eval(Inside("$('finder').hidden")))!.GetValue<bool>())await p.Click(Inside("$('finder-toggle')"));
            await p.Click(Inside("[...$('finder-areas').querySelectorAll('button')].find(b=>b.textContent==='자료')"));
            await p.Wait(selectedModel+".resources!=null");return p;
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
        async Task Select(Page p,string id,string expected)
        {
            await p.Click(Selector("data-resource-id",id));await p.Wait(model+".resourceRead?.item.id==="+J(id)+"&&"+model+".resourceRead?.preview==="+J(expected));
        }
        async Task Edit(Page p,string text)
        {
            await p.Click(E("resource-content-edit"));await p.Wait(model+".resourceContentDraft!=null");
            await p.Fill(E("resource-content-text"),text);
        }
        async Task<string> Import(Page p,string text,int revision)
        {
            var file=Path.Combine(Directory.CreateDirectory(Path.Combine(tools.Root,Command())).FullName,"note.txt");
            HostTools.WriteFixtureText(file,text);
            await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft?.id");
            string id=(await p.Eval(model+".resourceDraft.id")).S();
            await p.Click(E("resource-import"));await p.Wait(data+".revision==="+revision+"&&!"+model+".resourceSending");
            return id;
        }
        async Task Save(Page p,int revision)
        {
            await p.Click(E("resource-content-save"));await p.Wait(data+".revision==="+revision+"&&!"+model+".resourceSending&&!"+model+".resourceContentDraft");
        }
        string first,second,left,right,group,outer,inner,nested;
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            first=await Import(p,"alpha",1);second=await Import(p,"beta",2);
            await Select(p,first,"alpha");await Edit(p,"unsaved");
            That((await p.Eval(E("resource-duplicate")+".disabled&&"+model+".resourceContentDraft.text==='unsaved'"))!.GetValue<bool>(),"Copy stole private draft");
            await p.Click(E("resource-content-cancel"));
            await p.Click(Selector("data-resource-mark",second));
            var before=ReadObservedBytes(journal);
            await p.PointerContextMenu(Selector("data-resource-id",second));
            try{await p.PointerClick(Selector("data-resource-action","resource-duplicate"));}
            catch(Exception error){
                throw new InvalidOperationException("Resource menu hit test "+(await p.Eval("(()=>{const m=$('resource-menu'),r=m.getBoundingClientRect();return JSON.stringify([m.matches(':popover-open'),r.toJSON(),document.elementFromPoint(r.x+r.width/2,r.y+r.height/2)?.tagName,innerWidth,innerHeight])})()")).S(),error);
            }
            await p.Wait(model+".resourceLayoutDraft?.sources?.length===2&&"+E("resource-layout-preview")+".textContent.includes('note.txt (2/2)')");
            await p.Click(E("resource-layout-cancel"));
            object Request(string command,string other)=>new{id="shared",revision=2,command,operation="duplicate",resource=first,sources=new[]{first,other}};
            That(await Direct(p,Request(Command(),Command()))==409&&await Direct(p,Request(Command(),first))==409&&before.SequenceEqual(ReadObservedBytes(journal)),"Cancelled/invalid selection changed stored assets");
            await p.Eval(Selector("data-resource-id",first)+".focus()");await p.KeyPress("d","KeyD",68,2);
            await p.Wait(model+".resourceLayoutDraft?.sources?.length===2");
            string command=(await p.Eval(model+".resourceLayoutDraft.command")).S();await Confirm(p,3);
            left=(await p.Eval(model+".resourceMarks[0]")).S();right=(await p.Eval(model+".resourceMarks[1]")).S();
            That(new[]{first,second,left,right}.Distinct().Count()==4&&
                 (await p.Eval(data+".items.map(x=>x.name).join('|')==='note.txt|note.txt|note 2.txt|note 3.txt'"))!.GetValue<bool>(),"Copy identities or sibling names");
            before=ReadObservedBytes(journal);
            That(await Direct(p,Request(command,second))==200&&await Direct(p,Request(Command(),second))==409&&before.SequenceEqual(ReadObservedBytes(journal)),"Replay or stale copy wrote again");
            await Select(p,right,"beta");await Select(p,left,"alpha");await Edit(p,"copy only");await Save(p,4);
            await Select(p,first,"alpha");await Select(p,second,"beta");await Edit(p,"source only");await Save(p,5);
            await Select(p,right,"beta");
            That(await Direct(p,new{id="shared",revision=5,command=Command(),operation="undo",resource=first,undoOf=command})==409,"Copy undo destroyed later edits");
            outer=(await Folder(p,"자료",6)).Id;await SelectFolder(p,outer);
            inner=(await Folder(p,"하위",7)).Id;await SelectFolder(p,inner);
            nested=await Import(p,"deep",8);await SelectFolder(p,"");
            await p.Click(Selector("data-resource-folder-id",outer));await p.Click(Selector("data-resource-mark",right));
            group=await Stage(p,"resource-duplicate",9);await Confirm(p,9);
            await p.Wait(data+".undo.some(x=>x.command==="+J(group)+"&&x.affected===4)");
            string root=(await p.Eval(model+".resourceMarks[0]")).S();
            string child=(await p.Eval(data+".folders.find(n=>n.parent==="+J(root)+").id")).S();
            await SelectFolder(p,child);await Select(p,(await p.Eval(data+".items.find(n=>n.parent==="+J(child)+").id")).S(),"deep");
        }
        await using(var host=await StartHome(config))
        await using(var p=await Owner(host))
        {
            await Select(p,left,"copy only");await Select(p,right,"beta");await Select(p,second,"source only");
            await p.Fill(E("resource-undo-choice"),group);await Stage(p,"resource-undo",10);await Confirm(p,10);
            await p.Wait(data+".folders.length===2&&"+data+".items.length===5");
            await SelectFolder(p,inner);await Select(p,nested,"deep");await SelectFolder(p,"");
            await Select(p,left,"copy only");await p.Click(Selector("data-resource-mark",right));
            string remove=await Stage(p,"resource-remove",11);await Confirm(p,11);
            That((await p.Eval(data+".items.length===3&&!"+Selector("data-resource-id",left)+"&&!"+Selector("data-resource-id",right)))!.GetValue<bool>(),"Incomplete group removal");
            await Select(p,first,"alpha");await p.Fill(E("resource-undo-choice"),remove);await Stage(p,"resource-undo",12);await Confirm(p,12);
            await Select(p,left,"copy only");await Select(p,right,"beta");
        }
        Same(source,original);That(Frames(store).Count==0,"Resource copy wrote project revisions");
        pass("Home same-name multi-copy and folder closure, context menu/Ctrl+D, private draft/cancel, stale/invalid atomicity, independent text snapshots, protected Undo, restart and removal recovery");
    }
}
