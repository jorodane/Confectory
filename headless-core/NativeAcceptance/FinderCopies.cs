using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task FinderCopies()=>FinderCopies(false);
    public Task FinderCategories()=>FinderCopies(true);
    async Task FinderCopies(bool tree)
    {
        string source=Path.Combine(tools.Root,tree?"finder-tree-source":"finder-copies-source"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        Append(source,"project.cproj","""
            element Itemtype schema "item.celem";
            element Holdertype schema "holder.celem";
            element External object "local.celem";
            element Spare object "spare.celem";
            element Holder object "row.celem";
            element Simpletype schema "simple.celem";
            element Solo object "solo.celem";
            always Integrated.App::Solo;
            always Integrated.App::External;
            always Integrated.App::Spare;
            always Integrated.App::Holder;
            """);
        Write(source,"simple.celem","schema Integrated.App::Simpletype { field Enabled single general bool; }");
        Write(source,"solo.celem","object Integrated.App::Solo { use schema Integrated.App::Simpletype; data Enabled = true; }");
        Write(source,"item.celem","schema Integrated.App::Itemtype { field Count single general int; field Scores multiple general int; }");
        Write(source,"holder.celem","schema Integrated.App::Holdertype { field Item single reference Integrated.App::Itemtype; field Outside single reference Integrated.App::Itemtype; field Plain single reference Integrated.App::Simpletype; field Title single general string; }");
        Write(source,"local.celem","object Integrated.App::External { use schema Integrated.App::Itemtype; data Count = 123; data Scores = [1,2]; }");
        Write(source,"spare.celem","object Integrated.App::Spare { use schema Integrated.App::Itemtype; data Count = 456; data Scores = [3,4]; }");
        Write(source,"row.celem","object Integrated.App::Holder { use schema Integrated.App::Holdertype; data Item = Integrated.App::External; data Outside = Integrated.App::Spare; data Plain = Integrated.App::Solo; data Title = \"Integrated.App::External\"; }");
        if(tree)
        {
            Append(source,"project.cproj","""
                element Shelf category "shelf.celem";
                element Inner category "inner.celem";
                element Baseconcept concept "baseconcept.celem";
                element Member concept "member.celem";
                element Outside concept "outside.celem";
                element Variant concept "variant.celem";
                element Invalid category "invalid.celem";
                element Opaque concept "opaque.celem";
                always Integrated.App::Shelf;
                always Integrated.App::Inner;
                always Integrated.App::Variant;
                """);
            Write(source,"shelf.celem","""category Integrated.App::Shelf { description "묶음"; contain concept Integrated.App::Member; use concept Integrated.App::Outside; }""");
            Write(source,"inner.celem","""category Integrated.App::Inner { value editorFolder = "Integrated.App::Shelf"; }""");
            Write(source,"baseconcept.celem","""concept Integrated.App::Baseconcept { description "Base"; value editorFolder = "Integrated.App::Inner"; }""");
            Write(source,"member.celem","""concept Integrated.App::Member extends Integrated.App::Baseconcept { description "Member"; value editorFolder = "Integrated.App::Shelf"; }""");
            Write(source,"outside.celem","""concept Integrated.App::Outside { description "Outside"; }""");
            Write(source,"variant.celem","""concept Integrated.App::Variant extends Integrated.App::Outside { description "Variant"; value editorFolder = "Integrated.App::Inner"; }""");
            Write(source,"invalid.celem","category Integrated.App::Invalid {}");
            Write(source,"opaque.celem","""concept Integrated.App::Opaque { value editorFolder = "Integrated.App::Invalid"; value unknown = "blocked"; }""");
            Append(source,"local.celem","""value editorFolder = "Integrated.App::Inner";""");
            Append(source,"row.celem","""value editorFolder = "Integrated.App::Shelf";""");
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Finder",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string Local(string css)=>Inside("document.querySelector("+J(css)+")");
        string obj=Id("External"),holder=Id("Holder"),copy=Id("Externalcopy"),other=Id("Holdercopy");
        string count=Page.State(obj,"Count"),root=tree?Id("Shelf"):obj;
        const string projected="""
            (()=>{
              const entry=name=>catalogEntries.get('Integrated.App::'+name);
              const link=(name,key,to)=>entry(name)?.[key]==='Integrated.App::'+to;
              return link('Innercopy','folder','Shelfcopy')&&link('Baseconceptcopy','folder','Innercopy')&&
                link('Membercopy','folder','Shelfcopy')&&link('Membercopy','parent','Baseconceptcopy')&&
                link('Variantcopy','folder','Innercopy')&&link('Variantcopy','parent','Outside')&&
                link('Holdercopy','folder','Shelfcopy')&&link('Externalcopy','folder','Innercopy')&&
                !entry('Outsidecopy')&&!entry('Sparecopy')&&link('Member','parent','Baseconcept')&&link('External','folder','Inner');
            })()
            """;

        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var page=await browser.NewPage(host.Url);
            await page.Viewport(1400,960);await page.Fill("document.querySelector('#home-token')",host.Token);await page.Click("document.querySelector('#home-connect')");
            await page.Wait("!document.querySelector('#catalog').hidden");
            await page.Click("document.querySelector('#project-list [data-open-project=shared]')");await page.Wait("editors.get('shared')?.ready===true");
            if((await page.Eval(Local("#finder")+".hidden"))!.GetValue<bool>())await page.Click(Local("#finder-toggle"));
            return page;
        }
        async Task Pick(Page page,string id)
        {
            await page.Fill(Local("#catalog-search"),id.Split("::")[1]);
            await page.Click(Local("[data-select-id='"+id+"']"));
        }
        async Task CheckRows(Page page,string first,string second)
        {
            await page.Wait(Inside("tableState.open&&!tableState.loading&&tableState.ids.length===2&&"+
                "tableState.rows.get("+J(first)+")?.tr.isConnected&&tableState.rows.get("+J(second)+")?.tr.isConnected"));
            await page.Click(Local("#table-close"));
            await page.Wait(Inside("!tableState.open"));
        }
        async Task Status(Page page,string expected)
        {
            try{await page.Wait(Inside("!tableGroup&&$('copy-status').textContent.includes("+J(expected)+")"));}
            catch(TimeoutException ex){throw new InvalidOperationException("Copy status "+(await page.Eval(Local("#copy-status")+".textContent")).S(),ex);}
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            var invite=await host.ParticipantReply("invite shared Reader viewer",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
            That((await peer.Eval("!copyEnabled&&$('selection-copy').hidden&&call('/api/finder/copy-plan',{ids:["+J(root)+"]}).then(()=>false,e=>e.message.includes('403'))"))!.GetValue<bool>(),"Reader gained copy rights");
            await Pick(p,"Integrated.Lib::External");
            That((await p.Eval(Local("#selection-copy")+".hidden"))!.GetValue<bool>(),"Read-only pack offered copy");
            await p.Click(Local("#selection-clear"));
            await Pick(p,obj);
            await Pick(p,Id("Child"));await p.Click(Local("#selection-copy"));await Status(p,"복제할 수 없는");
            That(Frames(store).Count==0,"Inherited source partially copied");
            await p.Click(Local("#selection-clear"));await Pick(p,obj);await p.Click(Local("#selection-open"));await p.Wait(Inside(count+"?.saved.value===123"));
            await p.Fill(Inside(count+".input"),"987");await p.Wait(Inside(count+".dirty"));
            await p.Click(Inside("[...windows.get("+J(obj)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            if(tree)
            {
                await p.Click(Local("#selection-clear"));await Pick(p,root);await Pick(p,Id("Invalid"));
                await p.Click(Local("#selection-copy"));await Status(p,"복제할 수 없는");
                That(Frames(store).Count==0,"Hidden unsupported child omitted");
                await p.Click(Local("#selection-clear"));await Pick(p,root);
                await p.Click(Local("[data-context-for='"+root+"']"));
                await p.Click(Inside("[...$('context-menu').querySelectorAll('button')].find(b=>b.textContent==='하위 데이터 표 열기')"));
                await CheckRows(p,obj,holder);
                That(Frames(store).Count==0,"Opening category table saved a draft");
            }
            else await Pick(p,holder);
            await p.Eval(Local("[data-browse-id='"+(tree?root:holder)+"']")+".focus()");
            await p.KeyPress("d","KeyD",68,2);await Status(p,"확정값만");
            if(tree)That((await p.Eval(Inside("document.querySelectorAll('[data-copy-source]').length===7&&$('copy-list').textContent.includes('상속')")))!.GetValue<bool>(),"Incomplete tree preview");
            await p.Click(Local("#copy-cancel"));That(Frames(store).Count==0,"Cancelled copy wrote data");
            // An invalid second operation cannot publish even the first member.
            bool refused=(await p.Eval(Inside("""
                (async()=>{
                  const plan=await call('/api/finder/copy-plan',{ids:['Integrated.App::External','Integrated.App::Holder']});
                  const first=plan.targets[0],offer=await call('/api/propose',{...first,saveGroup:plan.targets,basis:plan.basis});
                  if(!offer.ready)return false;
                  return call('/api/submit',{...first,value:true,proposal:offer.proposal,
                    saveGroup:plan.targets.map((target,i)=>({...target,value:i===0}))}).then(()=>false,error=>error.message.includes('전체 복제'));
                })()
                """)))!.GetValue<bool>();
            That(refused&&Frames(store).Count==0,"Invalid second operation partially published");
            if(tree)
            {
                await p.Click(Local("[data-context-for='"+root+"']"));
                await p.Click(Inside("[...$('context-menu').querySelectorAll('button')].find(b=>b.textContent==='선택 복제')"));
            }
            else await p.Click(Local("#selection-copy"));
            await Status(p,"확정값만");
            if(tree)
            {
                bool partial=(await p.Eval(Inside("""
                    (async()=>{
                      const {targets,basis}=copyPreview.plan;
                      return call('/api/propose',{...targets[0],saveGroup:targets.slice(0,-1),basis:basis.slice(0,-2)})
                        .then(()=>false,e=>e.code==='stale_revision');
                    })()
                    """)))!.GetValue<bool>();
                That(partial&&Frames(store).Count==0,"Truncated category accepted");
                // Force the valid ordering where the local receipt arrives before
                // the independent event stream advertises the copied category.
                await p.Eval(Inside("""
                    (()=>{
                      const original=window.fetch;
                      const hold=new Promise(resolve=>window.releaseCopyCatalog=()=>{window.fetch=original;resolve()});
                      window.fetch=async(...args)=>{
                        const stream=String(args[0]).includes('/api/events?');
                        if(stream)window.copyStreamArmed=true;
                        const response=await original(...args);
                        if(stream&&response.ok&&(await response.clone().json()).events.some(e=>e.kind==='catalog-entry'&&e.id==='Integrated.App::Shelfcopy')){
                          window.copyCatalogHeld=true;
                          await hold;
                        }
                        return response;
                      };
                    })()
                    """));
                await p.Wait(Inside("window.copyStreamArmed===true"));
            }
            await p.Click(Local("#copy-confirm"));await Status(p,tree?"7개 객체 복제 저장":"2개 객체 복제 저장");
            if(tree){
                await p.Wait(Inside("window.copyCatalogHeld&&finderSelection.has('Integrated.App::Shelfcopy')"));
                That((await p.Eval(Inside("!catalogEntries.has('Integrated.App::Shelfcopy')&&$('table-open').disabled")))!.GetValue<bool>(),"Unannounced copy selectable");
                await p.Eval(Inside("releaseCopyCatalog()"));
                await p.Wait(Inside(projected+"&&finderSelection.size===1&&finderSelection.has('Integrated.App::Shelfcopy')"));
                await peer.Wait(projected);
                That((await p.Eval(Inside("!$('table-open').disabled")))!.GetValue<bool>(),"Catalog arrived after receipt but table selection remained disabled");
                await p.Click(Local("#table-open"));
                await CheckRows(p,copy,other);
            }
            await peer.Wait("catalogEntries.has("+J(other)+")&&catalogEntries.has("+J(copy)+")");
            await peer.Open(other);await peer.Confirm(other,"Item","{\"$ref\":"+J(copy)+"}");
            await peer.Confirm(other,"Outside","{\"$ref\":"+J(Id("Spare"))+"}");
            await peer.Confirm(other,"Title",J(obj));await peer.Open(copy);await peer.Confirm(copy,"Count","123");await peer.Confirm(copy,"Scores","[1,2]");
            await p.Eval(Inside(Page.OpenAction(obj)));await p.Wait(Inside(count+"?.input.value==='987'&&"+count+".dirty&&"+count+".saved.value===123"));
            That(Frames(store).Count==1,"Split copy revision");
            if(tree)
            {
                const string model="editors.get('shared')";
                // The outer Home polls separately from the project iframe. Submit only
                // once the same confirmed copy revision is advertised by the Build UI.
                await p.Wait(model+".info.revision===1");
                await p.Click("document.querySelector('#build')");
                await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string job=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(job);
                That(review["revision"].I()==1&&!review["execute"]!.GetValue<bool>(),"Wrong Home Build snapshot");
                await host.Command("approve "+job+" "+review["approval"].S());
                string jobState=model+".jobs.find(j=>j.id==="+J(job)+").state";
                await p.Wait("['completed','failed','cancelled'].includes("+jobState+")",180);
                That((await p.Eval(jobState)).S()=="completed","Home subtree Build failed "+host.FailureReason(job));
                var artifact=await host.Artifact(job);
                string body=File.ReadAllText(Path.Combine(artifact,"overlay-object-Externalcopy.celem"));
                That(body.Contains("Integrated.App::Innercopy")&&body.Contains("123")&&!body.Contains("987"),"Home snapshot lost classification or used local draft");
                That(Frames(store).Count==1,"Home Build wrote an implicit revision");
            }
        }
        var receipt=await Build(store,1,approval,"portable");
        try
        {
            if(tree){
                string Declaration(string key)=>File.ReadAllText(Path.Combine(receipt["output"].S(),"overlay-declaration-"+key+".celem"));
                string shelf=Declaration("Shelfcopy");
                That(shelf.Contains("contain concept Integrated.App::Membercopy;")&&shelf.Contains("use concept Integrated.App::Outside;")&&
                    Declaration("Membercopy").Contains("extends Integrated.App::Baseconceptcopy")&&
                    Declaration("Variantcopy").Contains("extends Integrated.App::Outside"),"Native tree relationships changed");
            }
            var data=Element(receipt,other)["typedData"]!;
            That(data["Item"]!["reference"].S()==copy&&data["Outside"]!["reference"].S()==Id("Spare")&&Element(receipt,copy)["typedData"]!["Count"]!["scalar"].I()==123,"Build lost copied values");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            await p.Wait(Inside("catalogEntries.has("+J(copy)+")&&catalogEntries.has("+J(other)+")"));
            if(tree)await p.Wait(Inside(projected));
            var invitation=await host.ParticipantReply("invite shared Author editor",true);
            await using var q=await browser.NewPage(host.Url+"project/shared/");
            await q.Fill("document.querySelector('#token')",invitation["invitation"].S());await q.Click("document.querySelector('#join')");await q.Wait("connected");
            await q.Open(copy);await q.Input(copy,"Count","777");await q.Wait(Page.State(copy,"Count")+".dirty");await q.Close(copy);
            await p.Click(Local("#copy-undo"));await q.Wait("$('closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside("tableGroup===null"));That(Frames(store).Count==1,"Rebutted undo retired a member");
            await q.Open(copy);await q.Wait(Page.State(copy,"Count")+".input.value==='777'");
            await q.Input(copy,"Count","123");await q.Wait("!"+Page.State(copy,"Count")+".dirty");
            if(tree)
            {
                await p.Viewport(2700,1080);
                await p.Click(Local("#finder-new"));
                await p.Fill(Local("[data-finder-area]"),"concept");
                await p.Fill(Local("[data-finder-kind]"),"object");
                await p.Fill(Local("[data-finder-sort]"),"name-desc");
                await p.Wait(Local("[data-finder-area]")+".value==='concept'&&"+Local("[data-finder-kind]")+".value==='object'");
                await p.Click(Local("[data-finder-hierarchy]"));
                await p.Wait("!!"+Local("[data-finder-folder='Integrated.App::Shelfcopy']")+"&&"+Local("[data-finder-folder='Integrated.App::Innercopy']"));
                await p.Wait("!!"+Local("[data-finder-node='Integrated.App::Membercopy']"));
                await p.Eval(Inside("window.oldMember=document.querySelector(\"[data-finder-node='Integrated.App::Membercopy']\");void 0"));
                await p.Fill(Local("[data-finder-window] input[type=search]"),"Shelfcopy");
                await p.Eval("("+Local("[data-finder-open='Integrated.App::Shelfcopy']")+").dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}))");
                await p.Click(Local("#window-popup [data-finder-child=open]"));
                await p.Wait(Inside("document.querySelectorAll('[data-finder-window]').length===2"));
                await p.Eval(Inside("window.childBrowser=document.querySelectorAll('[data-finder-window]')[1];void 0"));
                await p.Wait(Inside("!!childBrowser.querySelector(\"[data-finder-open='Integrated.App::Holdercopy']\")"));
                await p.Eval("("+Local("[data-finder-open='Integrated.App::Shelfcopy']")+").dispatchEvent(new MouseEvent('contextmenu',{bubbles:true}))");
                await p.Eval(Inside("window.oldAction=document.querySelector('#window-popup [data-finder-child=place]');void 0"));
                await p.Escape();
                await p.Click(Local("[data-finder-open='Integrated.App::Shelfcopy']"));
                await p.Click(Local("[data-finder-select='Integrated.App::Holdercopy']"));
                await p.Wait(Local("[data-finder-select='Integrated.App::Holdercopy']")+".checked");
                await p.Click(Local("#sheet-new"));
                string destination=Local("[data-sheet] [role=status]");
                await p.Wait("!!"+destination);
                const string members="[...document.querySelectorAll('[data-sheet] [data-sheet-object]')].map(el=>el.dataset.sheetObject).join(',')";
                var prior=(await p.Eval(Inside(members))).S();
                await p.ProjectPointer(Local("[data-finder-open='Integrated.App::Holdercopy']"),destination,beforeRelease:async()=>{
                    await p.Click(Local("[data-sheet-lookup]"));await p.Fill(Local("[data-sheet-query]"),"Holdercopy");
                    await p.Wait("!!"+Local("[data-sheet-candidate='Integrated.App::Holdercopy']"));
                    await p.Eval(Inside("window.retiredChoice=document.querySelector('[data-sheet-candidate]');void 0"));
                    await p.Click(Local("#copy-undo"));await Status(p,"복제 되돌림");
                    await p.Wait(Inside("!catalogEntries.has("+J(other)+")"));
                    await p.Wait("!"+Local("[data-sheet-candidate]"));
                    await p.Eval(Inside("retiredChoice.click();void 0"));
                    await p.Wait(Inside("!document.querySelector('[data-sheet-candidate]')&&!catalogEntries.has(retiredChoice.dataset.sheetCandidate)"));
                    Console.WriteLine("PASS Sheet lookup: confirmed deletion retired the search result and detached activation");
                });
                That((await p.Eval(Inside(members))).S()==prior,"Retired drag source added a row");
                Console.WriteLine("PASS Finder drop: release after source removed by confirmed copy Undo preserved membership");
            }else{
                await p.Click(Local("#copy-undo"));await Status(p,"복제 되돌림");
            }
            if(tree)
            {
                await p.Wait(Local("[data-finder-window] input[type=search]")+".disabled&&"+
                    Local("[data-finder-table]")+".disabled&&!"+Local("[data-finder-open]")+"&&"+
                    Local("[data-finder-window] h3")+".textContent.includes('확인 필요')");
                await p.Wait("!"+Local("[data-finder-folder='Integrated.App::Shelfcopy']")+"&&!"+Local("[data-finder-folder='Integrated.App::Innercopy']")+"&&"+
                    Local("[data-finder-folder='Integrated.App::Shelf']")+"&&!"+Local("[data-finder-folder][aria-current=location]"));
                await p.Wait(Local("[data-finder-kind]")+".disabled&&"+Local("[data-finder-sort]")+".disabled");
                await p.Wait("!"+Local("[data-finder-node='Integrated.App::Membercopy']")+"&&"+Local("[data-finder-node='Integrated.App::Member']"));
                await p.Wait(Inside("childBrowser.querySelector('input[type=search]').disabled&&childBrowser.querySelector('[data-finder-root]').disabled&&!childBrowser.querySelector('[data-finder-open]')"));
                await p.Eval(Inside("oldAction.click();void 0"));
                await p.Wait(Inside("document.querySelectorAll('[data-finder-window]').length===2"));
                await p.Eval(Inside("oldMember.dispatchEvent(new MouseEvent('dblclick'));void 0"));
                await p.Wait(Inside("!windows.has('Integrated.App::Membercopy')&&!windows.has('Integrated.App::Member')"));
                await p.Click(Local("[data-finder-root]"));
                await p.Wait(Local("[data-finder-kind]")+".value==='object'&&"+Local("[data-finder-sort]")+".value==='name-desc'");
                await p.Fill(Local("[data-finder-window] input[type=search]"),"Shelf");
                await p.Wait("!!"+Local("[data-finder-open='Integrated.App::Shelf']")+"&&!"+Local("[data-finder-open='Integrated.App::Shelfcopy']"));
                pass("Home Finder removed category: selected child gone, no fallback before explicit root, original intact");
            }
            await q.Wait("!catalogEntries.has("+J(copy)+")&&!catalogEntries.has("+J(other)+")");
            await p.Wait(Inside("!catalogEntries.has("+J(copy)+")&&!catalogEntries.has("+J(other)+")&&finderSelection.has("+J(root)+")"));
            That(Frames(store).Count==2,"Split undo");
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await Open(host);
            That((await p.Eval(Inside("!catalogEntries.has("+J(copy)+")&&!catalogEntries.has("+J(other)+")&&catalogEntries.has("+J(obj)+")&&catalogEntries.has("+J(holder)+")")))!.GetValue<bool>(),"Removed copies resurrected");
            if(tree)
            {
                That((await p.Eval(Inside("!catalogEntries.has('Integrated.App::Shelfcopy')&&!catalogEntries.has('Integrated.App::Membercopy')&&catalogEntries.get('Integrated.App::Member').parent==='Integrated.App::Baseconcept'")))!.GetValue<bool>(),"Tree resurrected or source modified");
            }
            else
            {
                if((await p.Eval(Inside("finderSelection.size>0")))!.GetValue<bool>())await p.Click(Local("#selection-clear"));
                await Pick(p,holder);await Pick(p,obj);await Pick(p,Id("Spare"));await Pick(p,Id("Solo"));
                await p.Click(Local("#selection-copy"));await Status(p,"확정값만");await p.Click(Local("#copy-confirm"));await Status(p,"4개 객체 복제 저장");
                await p.Wait(Inside("catalogEntries.has("+J(Id("Holdercopy2"))+")&&finderSelection.size===4"));
                That(Frames(store).Count==3,"Repeated destination or schema group split");
            }
        }
        if(tree)
        {
            var restored=await Build(store,2,approval,"portable");
            try{
                foreach(string name in new[]{"Shelf","Inner","Member","Baseconcept","Variant"})
                    That(!File.Exists(Path.Combine(restored["output"].S(),"overlay-declaration-"+name+"copy.celem")),"Undo Build resurrected "+name);
                That(Element(restored,holder)["typedData"]!["Item"]!["reference"].S()==obj,"Undo Build changed original");
            }
            finally{DeleteBuild(restored,tools.BuildTemp);}
            Same(source,original);
            pass("Home Finder nested category closure, native classification vs inheritance and use/contain, exact data references, sibling pack, denial, truncated/opaque atomic refusal, closed drafts and grouped Undo across restarts and Builds");
            return;
        }
        var second=await Build(store,3,approval,"portable");
        try
        {
            var data=Element(second,Id("Holdercopy2"))["typedData"]!;
            That(data["Item"]!["reference"].S()==Id("Externalcopy2")&&data["Outside"]!["reference"].S()==Id("Sparecopy")&&
                data["Plain"]!["reference"].S()==Id("Solocopy"),"Forward and shared-schema reference map");
        }
        finally{DeleteBuild(second,tools.BuildTemp);}
        Same(source,original);
        pass("Home Finder confirmed data copies, exact internal/external IDs, Ctrl+D, cancel, viewer denial, invalid group atomicity, closed draft rebuttal, restart grouped Undo, two native Builds incl. forward and same-schema targets");
    }
}
