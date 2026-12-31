using System.Text.Json.Nodes;
using static Check;
sealed partial class Scenarios
{
    public async Task FloatingBlueprint()
    {
        string source=Path.Combine(tools.Root,"floating-blueprint"),store=source+"-store";
        await tools.Emit(source);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string obj=Id("Anchorone"),other=Id("Anchortwo"),graph=Id("FirstBody"),insert="insert:after:exit:return";
        string Row(string id)=>"windows.get("+J(id)+")";
        string Tab(string id)=>"document.querySelector("+J("#window-bar [data-panel-id=\""+id+"\"]")+")";
        string Cell(string path)=>Row(graph)+".card.querySelector("+J("[data-cell-id=\""+path+"\"]")+")";
        string VisualField(string name)=>Page.State(graph,name)+".section.closest('.blueprint-cell,.blueprint-edge')";
        string Tool(string mode)=>Row(graph)+".blueprintUI."+mode;
        string Header(string id)=>Row(id)+".header.querySelector('h3')";
        string? savedGeometry=null;double graphScroll=0;int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);await p.Viewport(1600,1000);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await q.Viewport(1600,1000);
            const string surface="document.querySelector('#workspace-surface')";
            // Fresh participants can start in the 3D room when its pack is installed.
            foreach(var page in new[]{p,q,r}){
                if((await page.Eval(surface+".hidden"))!.GetValue<bool>())
                    await page.PointerClick("document.querySelector('#office-panels')");
                await page.Wait("!"+surface+".hidden");
            }
            string entry="document.querySelector("+J("[data-browse-id=\""+obj+"\"]")+")";
            await q.Fill("document.querySelector('#catalog-search')","Anchorone");
            await q.Wait(entry+"!==null");
            await q.PointerDragTo(entry,surface);
            await q.Wait(Row(obj)+"?.card.isConnected",5);
            That((await q.Eval(Row(obj)+".geometry.x>350&&"+Row(obj)+".geometry.y>100"))!.GetValue<bool>(),"Drop ignored pointer position");
            await q.Input(obj,"Count","39");await q.Eval("window.dragDraft="+Page.State(obj,"Count")+".input");
            await Monitor(q);
            await q.PointerDrag(Header(obj),-120,-60);
            var shiftedX=(await q.Eval(Row(obj)+".geometry.x")).I();
            await q.PointerDragTo(entry,surface);
            That((await q.Eval(Row(obj)+".geometry.x")).I()>shiftedX&&
                (await q.Eval("windows.size===1&&"+Page.State(obj,"Count")+".input===dragDraft"))!.GetValue<bool>(),"Repositioning cloned or ignored an open object");
            await q.Close(obj);
            await q.PointerDragTo(entry,"document.querySelector('#catalog-search')");
            That((await q.Eval("!windows.has("+J(obj)+")"))!.GetValue<bool>(),"Drop outside workspace opened panel");
            await q.PointerDragTo(entry,surface);
            await q.Wait(Row(obj)+"?.card.isConnected",5);
            That((await q.Eval("recorded.length===0&&"+Page.State(obj,"Count")+".input===dragDraft&&dragDraft.value==='39'"))!.GetValue<bool>(),"Reopening by drag lost draft or notified server");
            await q.Button(obj,"Count","초안 취소");
            await q.Close(obj);await q.PointerClick(entry);await q.Wait(Row(obj)+"?.card.isConnected",5);
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{obj,other,graph})await page.Open(id);
            await p.Wait("workspaceMode==='floating'&&"+Cell("before")+"!==null&&"+Cell("group")+"!==null&&"+Cell("after")+"!==null");
            That((await p.Eval(VisualField("node:before")+"?.dataset.cellId==='before'&&"+VisualField(insert)+"?.dataset.from==='after'"))!.GetValue<bool>(),"Real controls not attached to native cell/edge");
            await p.Input(other,"Count","78");await p.Eval("window.retainedOther="+Page.State(other,"Count")+".input");
            await Monitor(p);
            await p.PointerClick(Tab(obj));
            var before=Parse((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S());
            await p.PointerDrag(Header(obj),140,65);
            var moved=Parse((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S());
            That(moved["x"].I()>before["x"].I()&&moved["y"].I()>before["y"].I(),"Actual pointer did not move window");
            await p.Eval("document.querySelector('#workspace-surface').scrollLeft=0");
            int neighbor=(await p.Eval(Row(other)+".geometry.x")).I()-moved["width"].I()-8;
            await p.PointerDrag(Header(obj),neighbor-1-moved["x"].I(),0);
            var adjacent=Parse((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S());
            That(adjacent["x"].I()==neighbor,"Window did not snap to adjacent 8px gap: "+adjacent);
            await p.PointerDrag(Header(obj),9-adjacent["x"].I(),0);
            var snapped=Parse((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S());
            That(snapped["x"].I()==8+(await p.Eval("document.querySelector('#workspace-surface').scrollLeft")).I(),"Window did not snap to visible left margin: "+snapped);
            await p.PointerDrag(Row(obj)+".resize",95,80);
            var resized=Parse((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S());
            That(resized["width"].I()>moved["width"].I()&&resized["height"].I()>moved["height"].I(),"Actual pointer did not resize window");
            That((await p.Eval(Row(obj)+".z>"+Row(graph)+".z&&"+Row(obj)+".card.style.left==="+Row(obj)+".geometry.x+'px'"))!.GetValue<bool>(),"Window focus/position not applied");
            await p.PointerClick(Row(obj)+".menu");
            await p.Wait("!document.querySelector('#window-popup').hidden&&popupOwner?.id==="+J(obj));
            That((await p.Eval("(()=>{const e=document.querySelector('#window-popup'),b=e.getBoundingClientRect();return e.contains(document.elementFromPoint(b.left+10,b.top+10))})()"))!.GetValue<bool>(),"Popup obscured by active panel");
            await p.Escape();await p.Wait("document.querySelector('#window-popup').hidden");
            await p.PointerClick(Row(obj)+".collapse");
            await p.Wait(Row(obj)+".collapsed&&document.querySelector('#window-popup').hidden");
            await p.PointerClick(Tab(obj));await p.Wait("!"+Row(obj)+".collapsed");
            savedGeometry=(await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S();
            // Move/reopen/arrangement switches cannot send requests or
            // recreate a different document's input.
            await p.Close(other);await p.Open(other);
            await p.Fill("document.querySelector('#workspace-mode')","grid");
            await p.Fill("document.querySelector('#workspace-mode')","floating");
            That((await p.Eval("recorded.length===0&&"+Page.State(other,"Count")+".input===window.retainedOther&&window.retainedOther.value==='78'"))!.GetValue<bool>(),"Local window interaction sent request or lost draft");
            await p.PointerClick(Tab(graph));
            string inner=Page.State(graph,"node:group/inner"),group=Cell("group");
            int beforeCellUi=Frames(store).Count;
            await p.Input(graph,"node:group/inner",LogBody("nested draft"));
            await p.Eval("window.nestedDraft="+inner+".input");
            await p.Click(group+".querySelector('[data-cell-select=group]')");
            await p.Click(group+".querySelector('[data-cell-collapse=group]')");
            await p.Wait(group+".dataset.collapsed==='true'&&"+group+".dataset.selected==='true'");
            await p.Click(Tool("native"));await p.Wait(Row(graph)+".blueprintUI.documentView.hidden");
            That((await p.Eval(inner+".input===nestedDraft&&nestedDraft.value==="+J(LogBody("nested draft"))))!.GetValue<bool>(),"Collapsed child draft was cloned by the existing view");
            await p.Click(Tool("cells"));await p.Wait(group+".dataset.collapsed==='true'");
            That((await p.Eval(inner+".input===nestedDraft&&"+inner+".dirty&&recorded.length===0"))!.GetValue<bool>()&&Frames(store).Count==beforeCellUi,
                "Nested presentation changed confirmed data or lost draft");
            await p.Click(group+".querySelector('[data-cell-collapse=group]')");await p.Button(graph,"node:group/inner","초안 취소");
            // Existing source editor is moved, not cloned, when the view switches.
            await p.Input(graph,"node:after",LogBody("visual after"));
            await p.Eval("window.retainedCell="+Page.State(graph,"node:after")+".input");
            await p.PointerClick(Tool("native"));await p.Wait(Row(graph)+".blueprintUI.documentView.hidden");
            await p.PointerClick(Tool("cells"));await p.Wait("!"+Row(graph)+".blueprintUI.documentView.hidden");
            That((await p.Eval(Page.State(graph,"node:after")+".input===window.retainedCell&&window.retainedCell.value==="+J(LogBody("visual after"))))!.GetValue<bool>(),"View switch cloned or dropped authored draft");
            await p.PointerClick(Page.State(graph,"node:after")+".save");await r.Confirm(graph,"node:after",LogBody("visual after"));
            await p.Wait("!"+Page.State(graph,"node:after")+".pending");
            await p.Capture(Path.Combine(tools.Evidence,"floating-blueprint.png"));
            // Use existing typed insertion form on the actual visible edge.
            await p.Input(graph,"node:before","return 12;");
            await p.Eval("window.beforeDraft="+Page.State(graph,"node:before")+".input;window.beforeDraft.focus();window.beforeDraft.setSelectionRange(2,5)");
            await q.Input(graph,insert,LogBody("visual insertion"));await q.Button(graph,insert);
            await r.Confirm(graph,insert,LogBody("visual insertion"));
            var projected=await Graph(r,graph,"group",2);
            string inserted=Order(projected).Last();That(inserted!="after","No inserted cell");
            await p.Wait(Cell(inserted)+"!==null&&"+VisualField("node:"+inserted)+"?.dataset.cellId==="+J(inserted));
            That((await p.Eval(Page.State(graph,"node:before")+".input===window.beforeDraft&&window.beforeDraft.value==='return 12;'&&document.activeElement===window.beforeDraft&&window.beforeDraft.selectionStart===2&&window.beforeDraft.selectionEnd===5"))!.GetValue<bool>(),"Peer graph projection replaced focused draft or caret");
            await p.Button(graph,"node:before","초안 취소");
            await p.Save(graph,"node:"+inserted,LogBody("visual final"),LogBody("visual final"));
            await r.Confirm(graph,"node:"+inserted,LogBody("visual final"));
            // Delete through the visual presence control; it remains
            // available in the fallback section for exact grouped Undo.
            await Toggle(p,graph,"cell:presence:"+inserted,false,false);
            await p.Wait(Cell(inserted)+"===null");await Toggle(p,graph,"cell:presence:"+inserted,true,false);
            await p.Wait(Cell(inserted)+"!==null");await r.Confirm(graph,"node:"+inserted,LogBody("visual final"));
            That((await p.Eval(Page.State(other,"Count")+".dirty&&window.retainedOther.value==='78'"))!.GetValue<bool>(),"Graph changes altered separate object draft");
            await p.Button(other,"Count","초안 취소");await TargetOnly(p);await TargetOnly(q);
            await p.Click(group+".querySelector('[data-cell-select=group]')");await p.Click(group+".querySelector('[data-cell-collapse=group]')");
            await p.Eval(Row(graph)+".body.scrollTop=150");graphScroll=(await p.Eval(Row(graph)+".body.scrollTop")).D();
            await p.PointerClick(Tab(obj));await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Viewport(1600,1000);await p.Login(server.Token("writerA"));
            await p.Wait("openingIds.size===0&&"+Row(obj)+"&&"+Row(graph)+"&&activePanel==="+J(obj));
            That((await p.Eval("JSON.stringify("+Row(obj)+".geometry)")).S()==savedGeometry,"Floating coordinates did not restore");
            await p.Wait(Cell("after")+"!==null&&"+VisualField("node:after")+"?.dataset.cellId==='after'");
            That((await p.Eval(Cell("group")+".dataset.collapsed==='true'&&"+Cell("group")+".dataset.selected==='true'"))!.GetValue<bool>(),"Nested collapse/selection did not restore");
            That(Math.Abs((await p.Eval(Row(graph)+".body.scrollTop")).D()-graphScroll)<=1,"Panel scroll did not restore");
            await p.Confirm(graph,"node:after",LogBody("visual after"));
        }
        var receipt=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            string stdout=receipt["stdout"].S();
            // The project executes First through its trusted fixed entry.
            That(stdout.Contains("visual after",StringComparison.Ordinal)&&stdout.Contains("visual final",StringComparison.Ordinal),"Native execution did not consume edited cells: "+stdout);
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("Finder object drop, reposition and closed draft reopen, floating workspace real pointer drag/resize/focus stack, topmost popup/escape, local geometry and draft DOM lifecycle, native vertical cell/edge editing, grouped nested collapse/selection and shared view switch, delete/Undo/restart and real Build/Run");
    }
}
