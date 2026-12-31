using static Check;

sealed partial class Scenarios
{
    public async Task FunctionalWorkspace()
    {
        string source=Path.Combine(tools.Root,"functional-workspace"),store=source+"-store";
        await tools.Emit(source);
        string root=Id("Research"),other=Id("Archive"),parent=Id("Parentconcept"),child=Id("Childconcept"),obj=Id("Anchorone"),obj2=Id("Anchortwo"),function=Id("FirstBody");
        Append(source,"project.cproj","""
            element Research category "research.celem";
            element Archive category "archive.celem";
            element Parentconcept concept "parentconcept.celem";
            element Childconcept concept "childconcept.celem";
            always Integrated.App::Research; always Integrated.App::Archive; always Integrated.App::Childconcept;
            """);
        Write(source,"research.celem",$"category {root} {{ value editorBrowserGroup = \"concept\"; contain concept {child}; }}");
        Write(source,"archive.celem",$"category {other} {{ value editorBrowserGroup = \"concept\"; }}");
        Write(source,"parentconcept.celem",$"concept {parent} {{ description \"Parent concept\"; }}");
        Write(source,"childconcept.celem",$"concept {child} extends {parent} {{ value editorFolder = {J(root)}; }}");
        Append(source,"anchorone.celem",$"value editorFolder = {J(root)};");Append(source,"anchortwo.celem",$"value editorFolder = {J(root)};");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string ButtonFor(string id)=>"document.querySelector("+J("#browse-list [data-browse-id=\""+id+"\"]")+")";
        string Into(string id)=>"document.querySelector("+J("#browse-list [data-browse-into=\""+id+"\"]")+")";
        string Header(string id,string label)=>"[...windows.get("+J(id)+").header.querySelectorAll('button')].find(b=>b.textContent==="+J(label)+")";
        string Tab(string id)=>"document.querySelector("+J("#window-bar [data-panel-id=\""+id+"\"]")+")";
        async Task Browse(Page page,string mode,string group="")
        {
            await page.Fill("document.querySelector('#catalog-search')","");
            await page.Fill("document.querySelector('#catalog-group')",group);
            await page.Fill("document.querySelector('#browse-mode')",mode);
            await page.Wait("!browserScheduled");
        }
        int port;string? restoredOrder=null;
        await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"writerB");await using var reader=await Login(server,"reader");await using var limited=await Login(server,"limited");
            // Source Pack comes from the admitted catalog, including a
            // registered dependency. It is not the classification path.
            await Browse(q,"all");await q.Fill("document.querySelector('#catalog-kind')","object");
            await q.Fill("document.querySelector('#browse-density')","data");
            await q.Wait("!finderData.loading&&document.querySelector('[data-finder-row=\"Integrated.Lib::External\"] [data-source-pack]')?.textContent==='Integrated.Lib'");
            string packCell="document.querySelector("+J("[data-finder-row='"+obj+"'] [data-source-pack]")+")";
            That((await q.Eval(packCell+".textContent")).S()=="Integrated.App","Source Pack did not match admitted owner");
            await q.Click("document.querySelector("+J("[data-select-id='"+obj+"']")+")");
            await Monitor(q);var beforeSort=Snapshot(store);
            await q.Fill("document.querySelector('#browse-sort')","source-pack");
            await q.Wait("!browserScheduled&&!finderData.loading");
            That((await q.Eval("(()=>{const rows=[...document.querySelectorAll('[data-finder-row]')];const owners=rows.map(row=>row.querySelector('[data-source-pack]').textContent);return owners.includes('Integrated.Lib')&&owners.includes('Integrated.App')&&owners.every((owner,i)=>i===0||owners[i-1].localeCompare(owner)<=0)&&finderSelection.has("+J(obj)+")&&windows.size===0&&recorded.length===0})()"))!.GetValue<bool>(),"Source Pack sort changed local selection, opened panels, posted or did not group owners");
            Same(store,beforeSort);
            await limited.Fill("document.querySelector('#browse-density')","data");await limited.Wait("!finderData.loading&&!browserScheduled");
            That((await limited.Eval("![...document.querySelectorAll('[data-source-pack]')].some(cell=>cell.textContent==='Integrated.Lib')&&!catalogEntries.has('Integrated.Lib::External')"))!.GetValue<bool>(),"Source Pack view leaked inaccessible dependency");
            await q.Fill("document.querySelector('#browse-density')","compact");await q.Fill("document.querySelector('#browse-sort')","name");
            await p.Fill("document.querySelector('#browse-sort')","source-pack");
            await Browse(p,"folder","concept");await p.Wait(Into(root)+"!==null");
            await p.Click(Into(root));await p.Wait(ButtonFor(child)+"!==null");
            That((await p.Eval(ButtonFor(parent)+"===null"))!.GetValue<bool>(),"Inheritance conflated with classification");
            // Same category and selection across all three densities.
            await p.Click("document.querySelector("+J("[data-select-id=\""+obj+"\"]")+")");
            await p.Fill("document.querySelector('#browse-density')","preview");
            await p.Wait("document.querySelector('#browse-list').dataset.density==='preview'&&"+ButtonFor(obj)+"?.querySelector('.semantic-icon')!==null");
            That((await p.Eval("browserRoot==="+J(root)+"&&finderSelection.has("+J(obj)+")&&windows.size===0"))!.GetValue<bool>(),"Preview lost category selection or opened panels");
            await p.Fill("document.querySelector('#browse-density')","data");
            string cell="document.querySelector("+J("[data-finder-row=\""+obj+"\"] [data-table-field=Count]")+")";
            await p.Wait(cell+"?.querySelector('input')!==null&&finderData.loading===false");
            That((await p.Eval("!tableState.open&&browserRoot==="+J(root)+"&&finderSelection.has("+J(obj)+")&&windows.size===0"))!.GetValue<bool>(),"Data density opened InstantTable or changed folder");
            await Monitor(p);
            var scroll=(await p.Eval("(()=>{const list=document.querySelector('#browse-list');list.scrollLeft=80;return list.scrollLeft})()")).D();
            await p.Fill(cell+".querySelector('input')","27");
            await p.Wait("documents.get("+J(obj)+").fields.get('Count').dirty");
            await p.Fill("document.querySelector('#browse-sort')","name");await p.Wait("!browserScheduled&&"+cell+"?.querySelector('input').value==='27'");
            await p.Fill("document.querySelector('#browse-sort')","source-pack");await p.Wait("!browserScheduled&&"+cell+"?.querySelector('input').value==='27'");
            That((await p.Eval("browserRoot==="+J(root)+"&&finderSelection.has("+J(obj)+")&&recorded.length===0"))!.GetValue<bool>(),"Source Pack sort lost selected category or private draft");
            await p.Eval("document.querySelector('#browse-list').scrollLeft="+scroll.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await p.Fill("document.querySelector('#browse-density')","compact");await p.Wait("document.querySelector('#browse-list').dataset.density==='compact'");
            await p.Fill("document.querySelector('#browse-density')","data");
            await p.Wait(cell+"?.querySelector('input').value==='27'");
            That((await p.Eval("document.querySelector('#browse-list').scrollLeft==="+scroll.ToString(System.Globalization.CultureInfo.InvariantCulture)+"&&recorded.length===0"))!.GetValue<bool>(),"Density switch changed scroll or sent request/draft");
            await q.Open(obj);await q.Input(obj,"Count","28");
            await p.Click(cell+".querySelector('[data-table-action=save]')");await q.Wait("!"+Page.State(obj,"Count")+".deny.hidden");
            await q.Button(obj,"Count","반박");await p.Wait("documents.get("+J(obj)+").fields.get('Count').dirty&&!documents.get("+J(obj)+").fields.get('Count').pending");
            await q.Wait("!"+Page.State(obj,"Count")+".incoming&&!"+Page.State(obj,"Count")+".pending");await q.Click(Page.State(obj,"Count")+".reset");await q.Wait("!"+Page.State(obj,"Count")+".dirty");
            await p.Click(cell+".querySelector('[data-table-action=save]')");await q.Confirm(obj,"Count",27);
            await p.Wait(cell+".querySelector('input').value==='27'&&!documents.get("+J(obj)+").fields.get('Count').dirty");
            await p.Fill("document.querySelector('#browse-density')","compact");await p.Wait("!browserScheduled");
            That((await p.Eval("browserRoot==="+J(root)+"&&finderSelection.has("+J(obj)+")&&!tableState.open"))!.GetValue<bool>(),"Density transition reset selected category");
            await p.Click(ButtonFor(child));await p.Wait("windows.has("+J(child)+")");
            await p.Wait(Nav(child,"extends",parent)+"!==null");
            await Browse(p,"parent","concept");await p.Click(Into(parent));await p.Wait(ButtonFor(child)+"!==null");
            await p.Click("document.querySelector('#browse-root')");await p.Wait("browserRoot===''");
            await Browse(p,"namespace");await p.Click("document.querySelector('[data-namespace=\"Integrated.App\"]')");
            await p.Fill("document.querySelector('#catalog-search')","Anchorone");
            await p.Fill("document.querySelector('#browse-density')","data");
            await p.Wait(ButtonFor(obj)+"?.innerText.includes('Count')");
            await p.Click(ButtonFor(obj));await p.Wait("windows.has("+J(obj)+")");
            That((await p.Eval("windows.get("+J(obj)+").schemaPreview.querySelector('.schema-table')!==null&&"+Page.State(obj,"Count")+".section.closest('.property-grid')!==null"))!.GetValue<bool>(),"Default schema/property table missing");
            await p.Fill("document.querySelector('#catalog-search')","Anchortwo");await p.Click(ButtonFor(obj2));await p.Wait("windows.has("+J(obj2)+")");
            await p.Fill("document.querySelector('#catalog-search')","FirstBody");await p.Click(ButtonFor(function));await p.Wait("windows.has("+J(function)+")");
            await reader.Open(obj);await q.Open(obj);await q.Open(child);
            That((await limited.Eval("!catalogEntries.has("+J(root)+")&&![...catalogEntries.values()].some(e=>e.folder==="+J(root)+"||e.parent==="+J(parent)+")"))!.GetValue<bool>(),"Finder leaked inaccessible relationship");
            // Catalog moves reach a client whose classification pane is
            // not open; no extra source or per-window registration.
            await Browse(reader,"folder","concept");await reader.Click(Into(root));await reader.Wait(ButtonFor(child)+"!==null");
            await q.Save(child,"$editor-folder",other,other);await reader.Wait(ButtonFor(child)+"===null");
            await reader.Click("document.querySelector('#browse-root')");await reader.Click(Into(other));await reader.Wait(ButtonFor(child)+"!==null");
            await Monitor(p);
            await p.Input(obj2,"Count","41");
            await p.Eval("window.heldDraft="+Page.State(obj2,"Count")+".input");
            await p.Click(Header(obj2,"접기"));await p.Wait("windows.get("+J(obj2)+").body.hidden");
            await p.Click(Header(obj2,"앞으로"));
            That((await p.Eval("windows.get("+J(obj2)+").order<windows.get("+J(obj)+").order"))!.GetValue<bool>(),"Panel order action did not move panel");
            await p.Click(Header(function,"뒤로"));
            await p.Click(Tab(obj2));await p.Wait("!windows.get("+J(obj2)+").body.hidden&&"+Page.State(obj2,"Count")+".dirty");
            await p.Close(obj2);await p.Wait("dirtyObjects.has("+J(obj2)+")");
            // Reopen via the visible Finder; same field DOM and draft.
            await p.Fill("document.querySelector('#catalog-search')","Anchortwo");await p.Click(ButtonFor(obj2));await p.Wait("windows.has("+J(obj2)+")");
            That((await p.Eval("recorded.length===0&&"+Page.State(obj2,"Count")+".input===window.heldDraft&&window.heldDraft.value==='41'"))!.GetValue<bool>(),"Local layout/open/close sent a request or lost draft");
            await p.Save(obj,"Count","25",25);await reader.Confirm(obj,"Count",25);
            That((await p.Eval("document.querySelector('dialog[open]')===null&&document.querySelector('#history').hidden&&!"+Page.State(obj,"Count")+".dirty&&"+Page.State(obj2,"Count")+".dirty&&windows.get("+J(obj2)+").panelState.textContent.includes('미저장')"))!.GetValue<bool>(),"Save failed independent workspace");
            await p.Button(obj2,"Count","초안 취소");await p.Click(Header(function,"넓게"));await p.Click(Header(function,"접기"));await p.Click(Tab(obj));
            await p.Wait("activePanel==="+J(obj));
            restoredOrder=(await p.Eval("JSON.stringify(orderedPanels().map(row=>row.id))")).S();
            await TargetOnly(p);
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("openingIds.size===0&&windows.has("+J(obj)+")&&windows.has("+J(function)+")&&windows.get("+J(function)+").collapsed&&windows.get("+J(function)+").wide&&activePanel==="+J(obj));
            That((await p.Eval("JSON.stringify(orderedPanels().map(row=>row.id))")).S()==restoredOrder,"Panel order did not restore");
            await p.Confirm(obj,"Count",25);await Browse(p,"folder","concept");await p.Click(Into(other));await p.Wait(ButtonFor(child)+"!==null");
        }
        var receipt=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            That(File.ReadAllText(Path.Combine(receipt["output"].S(),"anchorone.celem")).Contains("Count = 25",StringComparison.Ordinal),"Confirmed object value missing from actual build");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("functional semantic Finder admitted Source Pack column and local sorting, classification/inheritance/namespace, compact/preview/data density with borrowed canonical editable fields, default schema property editor, local panel focus/order/collapse/close and dirty retention, peer move and direct Save, restart and explicit Build/Run");
    }
}
