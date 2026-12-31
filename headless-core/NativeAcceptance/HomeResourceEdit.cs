using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task HomeResourceEdit()
    {
        string source=Path.Combine(tools.Root,"home-edit-source"),store=Path.Combine(tools.Root,"home-edit-store"),config=Path.Combine(tools.Root,"home-edit-config.json");
        string fresh=Path.Combine(tools.Root,"home-edit-fresh"),other=Path.Combine(tools.Root,"home-edit-other");
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        Write(tools.Root,Path.GetFileName(config),J(new{projects=new object[]{
            new{id="existing",label="Original project",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest},
            new{id="fresh",label="Z New",root=fresh,store=fresh+"-store",templateName="Fresh"},
            new{id="another",label="A New",root=other,store=other+"-store",templateName="Another"}}}));
        string image=Path.Combine(tools.Root,"home-card.png"),note=Path.Combine(tools.Root,"notes.txt");
        HostTools.WriteFixture(image,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQnHkXAAJGAYgWjYpbAAAAAElFTkSuQmCC"));
        const string initial="원본\r\nline\n",changed="수정된 값\nnext\n",changedExact="수정된 값\r\nnext\r\n";
        HostTools.WriteFixtureText(note,initial);
        string utf16=Path.Combine(tools.Root,"utf16.txt");
        const string initial16="\uFEFF한글\r\nline",edited16="\uFEFF새 값\r\nnext";
        HostTools.WriteFixture(utf16,Encoding.BigEndianUnicode.GetBytes(initial16));
        string hash16=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(utf16))).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(note))).ToLowerInvariant(),ledger=Path.Combine(store,"resources.journal");
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Card(string id)=>"document.querySelector("+J("#project-list [data-project-id='"+id+"']")+")";
        const string model="editors.get('existing')",resources=model+".resources";
        string Resource(string id)=>"document.querySelector("+J("[data-resource-id='"+id+"']")+")";
        async Task LoginHome(Page page,HomeHost host)
        {
            await page.Navigate(host.Url);await page.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await page.Fill(E("home-token"),host.Token);await page.Click(E("home-connect"));await page.Wait("!"+E("catalog")+".hidden");
        }
        async Task Open(Page page)
        {
            await page.Click(Card("existing")+".querySelector('[data-open-project]')");await page.Wait(model+"?.ready===true");
            await page.Click(E("resource-toggle"));await page.Wait(resources+"!=null");
        }
        async Task Select(Page p,string id,string expected)
        {
            await p.Click(Resource(id));await p.Wait(model+".resourceRead?.item.id==="+J(id)+"&&"+model+".resourceRead?.preview==="+J(expected));
        }
        async Task Edit(Page p,string text)
        {
            await p.Click(E("resource-content-edit"));await p.Wait(model+".resourceContentDraft!=null");
            await p.Fill(E("resource-content-text"),text);
        }
        async Task Confirm(Page p,int revision,string text)
        {
            await p.Click(E("resource-content-save"));
            try{await p.Wait(resources+".revision==="+revision+"&&"+model+".resourceContentDraft===null&&!"+model+".resourceSending&&"+model+".resourceRead?.preview==="+J(text));}
            catch(TimeoutException error){throw new InvalidOperationException("Content receipt: "+(await p.Eval(E("resource-status")+".textContent")),error);}
        }
        async Task<int> RequestStatus(Page p,string path,object body,bool authorized=true)=>(await p.Eval("(async()=> (await fetch("+J(path)+",{method:'POST',headers:{'Content-Type':'application/json'"+(authorized?",Authorization:'Bearer '+homeToken":"")+"},body:"+J(J(body))+"})).status)()")).I();
        const string preview="document.querySelector('#resource-doc-media pre')";
        string Tab(string id)=>"document.querySelector("+J("[data-resource-tab='"+id+"']")+")";
        async Task Document(Page page,string id,string value)
        {
            await page.PointerDoubleClick(Resource(id));
            await page.Wait(Tab(id)+"?.getAttribute('aria-pressed')==='true'&&"+preview+"?.textContent==="+J(value));
        }
        async Task TypeInTab(Page page,string value)
        {
            await page.PointerClick(E("resource-doc-edit"));
            await page.Wait("document.activeElement==="+E("resource-content-text")+"&&"+E("resource-document")+".contains(document.activeElement)");
            await page.Fill(E("resource-content-text"),value);
        }
        async Task SaveTab(Page page,int revision,string value)
        {
            // Keep the actual post-save list response in flight across a Home repaint.
            if(revision==12)await page.Eval("(()=>{const send=fetch;window.fetch=async(path,o)=>{const reply=await send(path,o);if(path.startsWith('/home/resources?id=')){window.fetch=send;await new Promise(resolve=>window.releaseList=resolve)}return reply}})()");
            await page.PointerClick(E("resource-content-save"));
            if(revision==12){
                await page.Wait("!!window.releaseList");
                await page.Click(E("logs-toggle"));await page.Click(E("logs-toggle"));
                bool open=(await page.Eval("!"+E("resource-document")+".hidden&&!!document.querySelector('[data-resource-tab][aria-pressed=true]')"))!.GetValue<bool>();
                await page.Eval("window.releaseList()");
                That(open,"Saved tab disappeared on Home repaint before list refresh");
            }
            await page.Wait(resources+".revision==="+revision+"&&!"+model+".resourceContentDraft&&!"+model+".resourceSending&&"+preview+"?.textContent==="+J(value));
        }
        string asset="",asset16="",changedHash="",command="";int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginHome(p,host);
            // The restored Home has dedicated new, favorites and regular groups.
            // Preserve the configured first-new and name-sort checks against
            // actual cards, not their shared container.
            const string newCards="[...document.querySelectorAll('#home-new-tiles [data-project-id]')]";
            const string regularCards="[...document.querySelectorAll('#home-regular-list [data-project-id]')]";
            string NewOrder(string first,string second)=>newCards+".every(card=>card.dataset.cardKind==='new')&&JSON.stringify("+newCards+".map(card=>card.dataset.projectId))==="+J(J(new[]{first,second}));
            string existingOnly=regularCards+".length===1&&"+regularCards+"[0].dataset.projectId==='existing'&&"+regularCards+"[0].dataset.cardKind==='existing'&&document.querySelector('#home-favorite-list').children.length===0";
            That((await p.Eval(NewOrder("fresh","another")+"&&"+existingOnly))!.GetValue<bool>(),"New project cards not distinguished or configured order changed");
            await p.Eval("(()=>{window.cardWrites=0;const f=window.fetch;window.fetch=(path,options)=>{if(options?.method==='POST')cardWrites++;return f(path,options)}})()");
            await p.Click(Card("existing")+".querySelector('[data-card-settings]')");
            await p.Fill(E("home-card-name"),"개인 프로젝트");await p.ChooseFile("#home-card-file",image);
            await p.Wait("cardSettings?.icon&&!cardSettings.pending");await p.Click(E("home-card-save"));
            await p.Wait(Card("existing")+".querySelector('strong').textContent==='개인 프로젝트'&&"+Card("existing")+".querySelector('img')?.naturalWidth===1&&!"+Card("existing")+".querySelector('img').hidden");
            await p.Fill(E("home-card-sort"),"name");
            That((await p.Eval(NewOrder("another","fresh")+"&&"+existingOnly+"&&cardWrites===0"))!.GetValue<bool>()&&!Directory.Exists(store)&&!Directory.Exists(fresh)&&!Directory.Exists(other),"Personal card sorting/grouping or no-server-write boundary changed");
            await using var q=await browser.NewPage(host.Url);await LoginHome(q,host);
            That((await q.Eval(Card("existing")+".querySelector('strong').textContent==='Original project'&&!"+Card("existing")+".querySelector('img')"))!.GetValue<bool>(),"Personal card crossed browser identity");
            await Open(p);
            await p.ChooseFile("#resource-file",note);await p.Wait(model+".resourceDraft!=null");
            await p.Click(E("resource-import"));await p.Wait(resources+".revision===1&&"+model+".resourceDraft===null");
            asset=(await p.Eval(resources+".items[0].id")).S();
            await Select(p,asset,initial);await Open(q);await Select(q,asset,initial);
            await Document(q,asset,"원본\nline\n");await TypeInTab(q,"stale draft");
            byte[] before=ReadObservedBytes(ledger);
            await Edit(p,changed);
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger))&&(await p.Eval(model+".resourceRead.preview==="+J(initial)))!.GetValue<bool>(),"Text typing wrote confirmed resource");
            await p.Click(E("home-button"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click(Card("existing")+".querySelector('[data-open-project]')");
            await p.Wait(E("resource-content-text")+".value==="+J(changed)+"&&"+model+".resourceContentDraft.text==="+J(changed));
            await p.Eval("(()=>{const f=window.fetch;window.fetch=async(path,options)=>{if(path==='/home/resources/content')window.resourceCommand=JSON.parse(options.body);return f(path,options)}})()");
            await Confirm(p,2,changedExact);
            changedHash=(await p.Eval(resources+".items[0].hash")).S();command=(await p.Eval("resourceCommand.command")).S();
            That(changedHash!=hash&&(await p.Eval(resources+".items[0].id==="+J(asset)+"&&"+resources+".contentUndo[0].previousHash==="+J(hash)))!.GetValue<bool>(),"Content edit replaced identity or lost prior bytes");
            before=ReadObservedBytes(ledger);
            var replay=await p.Eval("(async()=>{const r=await fetch('/home/resources/content',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify(resourceCommand)});return r.ok?await r.json():null})()");
            That(replay?["replayed"]?.GetValue<bool>()==true&&before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Duplicate command appended a second content record");
            await q.Click(E("resource-content-save"));
            await q.Wait(model+".resourceContentDraft?.text==='stale draft'&&!"+model+".resourceSending&&"+E("resource-doc-status")+".textContent.includes('유지')&&"+E("resource-content-text")+".value==='stale draft'");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Stale content changed confirmed bytes");
            await q.Click(E("resource-content-cancel"));await q.Wait(resources+".revision===2&&!"+Tab(asset)+"&&!"+preview);
            await q.Click(E("resource-toggle"));await q.Wait(model+".resourceOpen");
            await Select(q,asset,changedExact);
            var denied=await RequestStatus(p,"/home/resources/content",new{id="existing",revision=2,command=Guid.NewGuid().ToString("N"),resource=asset,hash=changedHash,text="bad\0text"},false);
            That(denied==401||denied==403,"Unauthorized content edit");
            That(await RequestStatus(p,"/home/resources/read",new{id="existing",resource=asset,hash})==409,"Old hash was silently read as current content");
            That(await RequestStatus(p,"/home/resources/content",new{id="existing",revision=2,command=Guid.NewGuid().ToString("N"),resource=asset,hash=changedHash,text="bad\0text"})==409,"Control-character content accepted");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Rejected content changed ledger");
            await p.Fill(E("resource-layout-name"),"renamed.txt");await p.Click(E("resource-rename"));await p.Click(E("resource-layout-confirm"));await p.Wait(resources+".revision===3&&"+model+".resourceLayoutDraft===null");
            await Select(p,asset,changedExact);await p.Click(E("resource-content-undo"));await p.Wait(model+".resourceContentDraft?.undoOf==="+J(command));
            await Confirm(p,4,initial);
            That((await p.Eval(resources+".items[0].name==='renamed.txt'&&"+resources+".items[0].hash==="+J(hash)+"&&"+resources+".contentUndo.length===0"))!.GetValue<bool>(),"Content inverse changed metadata or failed to restore original bytes");
            await p.ChooseFile("#resource-file",utf16);await p.Wait(model+".resourceDraft!=null");
            asset16=(await p.Eval(model+".resourceDraft.id")).S();await p.Click(E("resource-import"));await p.Wait(resources+".revision===5&&"+model+".resourceDraft===null");
            await Select(p,asset16,initial16);That((await p.Eval(model+".resourceRead.textEncoding==='utf-16be'&&"+model+".resourceRead.editorText==='한글\\nline'"))!.GetValue<bool>(),"Native BOM/encoding not retained");
            await Document(p,asset16,"한글\nline");await TypeInTab(p,"새 값\nnext");await SaveTab(p,6,"새 값\nnext");
            await p.PointerClick(E("resource-doc-back"));await p.Wait(model+".resourceRead?.preview==="+J(edited16));
            That((await p.Eval(model+".resourceRead.textEncoding==='utf-16be'&&"+model+".resourceRead.item.hash!=="+J(hash16)))!.GetValue<bool>(),"UTF-16 text edit changed encoding");
            await p.Click(E("resource-content-undo"));await Confirm(p,7,initial16);
            That((await p.Eval(model+".resourceRead.item.hash==="+J(hash16)))!.GetValue<bool>(),"UTF-16 inverse did not restore original bytes");
            That(Frames(store).Count==0&&File.ReadAllBytes(note).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(initial)),"Resource edits wrote source/declaration history");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var host=await StartHome(config,port))
        {
            await LoginHome(p,host);await p.Wait(Card("existing")+".querySelector('strong').textContent==='개인 프로젝트'&&"+Card("existing")+".querySelector('img')?.naturalWidth===1&&"+E("home-card-sort")+".value==='name'");
            await Open(p);await p.Wait(resources+".revision===7");await Select(p,asset,initial);
            That((await p.Eval(model+".resourceRead.item.hash==="+J(hash)+"&&"+model+".resourceRead.item.name==='renamed.txt'"))!.GetValue<bool>()&&Frames(store).Count==0,"Resource edit replay differs");
        }
        Same(source+"-offline",original);
        string package=Path.Combine(tools.Root,"content-edited-package");
        var exported=await tools.Probe("--export-local-editor-package",store,"0","7",digest,"-",package);
        That(exported["compiled"]!.GetValue<bool>()==false&&exported["executed"]!.GetValue<bool>()==false&&File.ReadAllBytes(Path.Combine(package,"assets",asset+".bin")).AsSpan().SequenceEqual(File.ReadAllBytes(note))&&File.ReadAllBytes(Path.Combine(package,"assets",asset16+".bin")).AsSpan().SequenceEqual(File.ReadAllBytes(utf16)),"Package did not consume exact restored resource bytes");
        // The independent package above exercises revision 7 before additional test imports.
        await using(var host=await StartHome(config,port))
        {
            await LoginHome(p,host);await Open(p);await p.Wait(resources+".revision===7");
            await p.Fill(E("resource-layout-name"),"Twin");await p.Click(E("resource-new-folder"));await p.Click(E("resource-layout-confirm"));
            await p.Wait(resources+".revision===8&&!"+model+".resourceSending");
            string folder=(await p.Eval(resources+".folders[0].id")).S();
            await p.Fill(E("resource-folder"),folder);
            async Task<string> Import(string name,string value,int revision)
            {
                string file=Path.Combine(tools.Root,name);HostTools.WriteFixtureText(file,value);
                await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft?.parent==="+J(folder));
                var id=(await p.Eval(model+".resourceDraft.id")).S();
                await p.Click(E("resource-import"));await p.Wait(resources+".revision==="+revision+"&&!"+model+".resourceSending");
                return id;
            }
            const string literal="<img src=x onerror='throw 1'>한글",edited="개인 초안 123";
            string twin=await Import("renamed.txt",literal,9),log=await Import("sample.log",literal,10);
            var before=ReadObservedBytes(ledger);
            await Document(p,log,literal);
            That((await p.Eval(E("resource-doc-edit")+".hidden&&"+E("resource-doc-undo")+".hidden&&!"+preview+".children.length"))!.GetValue<bool>(),"Read-only literal executed or writable");
            await p.Escape();await p.Wait("document.activeElement==="+Resource(log));
            await p.Fill(E("resource-search"),"renam");
            await Document(p,twin,literal);
            await TypeInTab(p,edited);
            await p.Eval(E("resource-content-text")+".setSelectionRange(2,5)");
            await p.PointerClick(Tab(log));await p.Wait(preview+"?.textContent==="+J(literal)+"&&"+E("resource-doc-edit")+".hidden");
            await p.PointerClick(Tab(twin));await p.Wait("document.activeElement==="+E("resource-content-text")+"&&document.activeElement.selectionStart===2&&document.activeElement.selectionEnd===5&&document.activeElement.value==="+J(edited));
            await p.Escape();await p.Wait("!"+model+".resourceContentDraft&&"+preview+"?.textContent==="+J(literal));
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Preview, navigation or cancel wrote a revision");
            await TypeInTab(p,edited);await SaveTab(p,11,edited);
            await p.PointerClick(E("resource-doc-back"));
            await p.Wait("document.activeElement==="+Resource(twin)+"&&"+E("resource-search")+".value==='renam'&&"+model+".resourceRead?.preview==="+J(edited));
            await p.Click(E("resource-up"));await Document(p,asset,"원본\nline\n");
            await p.PointerClick(Tab(twin));await p.Wait(preview+"?.textContent==="+J(edited));
            await p.PointerClick(E("resource-doc-undo"));await p.Wait("!!"+model+".resourceContentDraft?.undoOf");
            before=ReadObservedBytes(ledger);await p.PointerClick(E("resource-content-cancel"));
            await p.Wait("!"+model+".resourceContentDraft&&"+preview+"?.textContent==="+J(edited));
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger)),"Cancel restore wrote a revision");
            await p.PointerClick(E("resource-doc-undo"));await p.Wait("!!"+model+".resourceContentDraft?.undoOf");await SaveTab(p,12,literal);
            await p.PointerClick(E("resource-doc-parent"));await p.Wait(model+".resourceRead?.item.id==="+J(twin)+"&&"+model+".resourceFolder==="+J(folder));
            await p.Click(E("resource-remove"));await p.Click(E("resource-layout-confirm"));await p.Wait(resources+".revision===13&&!"+model+".resourceSending&&!"+Tab(twin)+"&&!!"+Tab(asset));
            before=ReadObservedBytes(ledger);
            That((await p.Eval(E("resource-panel")+".getBoundingClientRect().top>="+E("resource-tabs")+".getBoundingClientRect().bottom"))!.GetValue<bool>(),"Resource panel overlaps document tabs");
            await p.PointerClick(Tab(asset));await p.Wait(preview+"?.textContent==='원본\\nline\\n'");
            await p.Eval("window.fetch=(()=>{const f=fetch;return async(path,o)=>{if(path!=='/home/resources/read')return f(path,o);window.fetch=f;delete o.headers.Authorization;const r=await f(path,o);window.deniedRead=r.status;return r}})()");
            await p.PointerClick(E("resource-doc-edit"));await p.Wait("[401,403].includes(window.deniedRead)&&!"+Tab(asset)+"&&!"+model+".resourceContentDraft&&!"+preview);
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(ledger))&&Frames(store).Count==0,"Denied edit or selection wrote data");
            pass("Text tabs: exact same-name folder/ID, inert markup and read-only .log, caret 2..5, draft switch, Escape, Save, restore cancel/commit, deletion and real denied re-read; no declaration writes");
        }
        pass("Home personal card PNG/name/sort, new/authorized existing boundary, no server writes and browser isolation/reopen; managed UTF-8/UTF-16 BOM and newline-preserving text edit exact revision/ID/hash, stale and duplicate refusal, unchanged original, rename-independent inverse, source-offline restart and package");
    }
}
