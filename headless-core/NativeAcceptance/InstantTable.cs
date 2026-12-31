using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task InstantTable()
    {
        string source=Path.Combine(tools.Root,"instant-table"),store=source+"-store",one=Id("Anchorone"),two=Id("Anchortwo");
        await tools.Emit(source);
        Append(source,"project.cproj","element TablePayload schema \"table-payload.celem\";");
        Write(source,"table-payload.celem",$"schema {Id("TablePayload")} {{ field Label single general string; field Flag single general bool; field Link single reference {Id("BaseSchema")}; }}");
        Append(source,"pair-schema.celem",$"field Wide single general long; field Link single reference {Id("BaseSchema")}; field Payload single compound {Id("TablePayload")}; field Labels multiple general string;");
        Append(source,"anchorone.celem",$"data Link = {Id("Base")}; data Payload = {{ Label = \"initial-one\"; Flag = false; Link = {Id("Base")}; }};");
        Append(source,"anchortwo.celem",$"data Link = {Id("Child")}; data Payload = {{ Label = \"initial-two\"; Flag = false; Link = {Id("Child")}; }};");
        Append(source,"anchorone.celem","data Wide = 9007199254740993; data Labels = [\"한글\", \"one\"];");
        Append(source,"anchortwo.celem","data Wide = 9007199254740992; data Labels = [\"다른\", \"two\"];");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Row(string id)=>"document.querySelector("+J("[data-table-row='"+id+"']")+")";
        string Cell(string id,string field)=>Row(id)+".querySelector("+J("[data-table-field='"+field+"']")+")";
        string Input(string id,string field)=>Cell(id,field)+".querySelector('input,select')";
        string Action(string id,string field,string action)=>Cell(id,field)+".querySelector("+J("[data-table-action='"+action+"']")+")";
        async Task OpenTable(Page p)
        {
            await p.Fill(E("catalog-search"),"Anchor");
            foreach(var id in new[]{one,two})
            {
                string mark="document.querySelector("+J("[data-select-id='"+id+"']")+")";
                await p.Click(mark);
            }
            await p.Click(E("table-open"));
            await p.Wait("tableState.open&&!tableState.loading&&tableState.ids.length===2&&"+Row(one)+"!==null&&"+Row(two)+"!==null");
        }
        string keyCount="",keyWide="";
        async Task<string> Column(Page p,string name)
        {
            var key=(await p.Eval("tableOptions().find(item=>item.name==="+J(name)+").key")).S();
            await p.Fill(E("table-column"),key);await p.Click(E("table-add-column"));await p.Wait("tableState.columns.some(c=>c.key==="+J(key)+")");return key;
        }
        string Sort(string key)=>"document.querySelector("+J("[data-table-sort='"+key.Replace("'","\\'")+"']")+")";
        async Task SelectRows(Page p){foreach(var id in new[]{one,two})await p.Click(Row(id)+".querySelector('input[type=checkbox]')");}
        async Task Prepare(Page p,string key,string value)
        {
            await p.Fill(E("table-fill-column"),key);await p.Click(E("table-fill-prepare"));await p.Wait("tableState.fill?.key==="+J(key));
            await p.Fill(E("table-fill-input"),value);
        }
        async Task SaveCell(Page p,Page peer,string id,string field,object expected)
        {
            await p.Click(Action(id,field,"save"));await peer.Confirm(id,field,expected);
            await p.Wait("JSON.stringify(documents.get("+J(id)+").fields.get("+J(field)+").saved.value)===JSON.stringify("+J(expected)+")&&!documents.get("+J(id)+").fields.get("+J(field)+").pending");
        }
        bool native=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null&&Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST") is not null;
        string NativeCell(string id,params string[] path)=>"nativeInstantTable?.snapshot?.rows.find(row=>row.id==="+J(id)+")?.cellInfo["+J("data:"+J(path))+"]";
        async Task ExactNative(Page page,string id,string raw,params string[] path)
        {
            if(native)await page.Wait(NativeCell(id,path)+"?.valueJson==="+J(raw)+"&&"+NativeCell(id,path)+".state==='present'",120);
        }
        int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var id in new[]{one,two}){await q.Open(id);await r.Open(id);}
            await OpenTable(p);
            That((await p.Eval("windows.size===0&&documents.has("+J(one)+")&&documents.has("+J(two)+")"))!.GetValue<bool>(),"Table opened object windows instead of borrowing documents");
            keyCount=await Column(p,"Count");keyWide=await Column(p,"Wide");
            if(native)
            {
                await ExactNative(p,one,"9007199254740993","Wide");await ExactNative(p,two,"9007199254740992","Wide");
                await p.Wait(Cell(one,"Wide")+".dataset.nativeTableCell==='present'&&"+Cell(one,"Wide")+".querySelector('.table-confirmed').textContent.includes('9007199254740993')");
                That((await p.Eval("nativeInstantTable.snapshot.rows.length===2&&nativeViewCall('stats').tableActive&&!"+E("table-value-filter")+".disabled"))!.GetValue<bool>(),"Actual native table projection was not installed");
            }
            await p.Click(Sort(keyWide));await p.Wait(E("table-body")+".firstElementChild.dataset.tableRow==="+J(two));
            await p.Click(Sort(keyWide));await p.Wait(E("table-body")+".firstElementChild.dataset.tableRow==="+J(one));
            That((await p.Eval(Input(one,"Wide")+".value==='9007199254740993'&&"+Input(two,"Wide")+".value==='9007199254740992'"))!.GetValue<bool>(),"Wide numeric table value rounded");
            await p.Fill(E("table-config-column"),keyWide);await p.Fill(E("table-column-width"),"240");await p.Click(E("table-column-left"));
            await p.Wait("tableState.columns[0].key==="+J(keyWide)+"&&tableState.columns[0].width===240");
            await Monitor(p);await Monitor(q);
            long traceOffset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            if(native)
            {
                int snapshots=(await p.Eval("nativeViewCall('stats').tableSnapshots")).I();
                await p.Click(E("table-value-filter"));await p.Fill(E("table-query"),"9007199254740993");
                await p.Wait(E("table-body")+".children.length===1&&"+E("table-body")+".firstElementChild.dataset.tableRow==="+J(one));
                That((await p.Eval("recorded.length===0&&nativeViewCall('stats').tableSnapshots==="+snapshots))!.GetValue<bool>(),"Confirmed value filter reopened or recomputed the native table");
                await p.Fill(E("table-query"),"");await p.Click(E("table-value-filter"));
            }
            await p.Eval("(()=>{window.groupReceipts=[];const original=fetch;window.fetch=async(path,opt)=>{const response=await original(path,opt);if(path==='/api/submit'&&opt?.body&&JSON.parse(opt.body).saveGroup)groupReceipts.push(await response.clone().json());return response}})()");
            int before=Frames(store).Count;
            await p.Fill(Input(one,"Count"),"17");await p.Wait("documents.get("+J(one)+").fields.get('Count').dirty");
            That(Frames(store).Count==before&&(await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Table typing transmitted or committed values");
            await p.Open(one);await p.Wait(Page.State(one,"Count")+".input.value==='17'");
            await p.Fill(Page.State(one,"Count")+".input","18");await p.Wait(Input(one,"Count")+".value==='18'");
            await SaveCell(p,r,one,"Count",18);
            await SelectRows(p);
            await p.Fill(E("table-query"),"Anchorone");await p.Wait(E("table-selection")+".textContent.includes('숨은 선택 1')");
            await Prepare(p,keyCount,"21");
            await q.Save(two,"Count","8",8);await r.Confirm(two,"Count",8);
            await p.Wait("documents.get("+J(two)+").fields.get('Count').saved.value===8");
            before=Frames(store).Count;
            await p.Click(E("table-fill-apply"));await p.Wait(E("table-status")+".textContent.includes('거부')");
            That((await p.Eval("tableState.fill.raw==='21'&&tableState.selected.size===2&&!documents.get("+J(one)+").fields.get('Count').dirty&&!documents.get("+J(two)+").fields.get('Count').dirty"))!.GetValue<bool>()&&Frames(store).Count==before,"One stale row partially staged a fill");
            await p.Click(E("table-fill-cancel"));await Prepare(p,keyCount,"invalid");await p.Click(E("table-fill-apply"));await p.Wait(E("table-status")+".textContent.includes('거부')");
            That(Frames(store).Count==before,"Invalid fill committed");
            await p.Fill(E("table-fill-input"),"21");await p.Click(E("table-fill-apply"));
            await p.Wait("tableState.fill===null&&documents.get("+J(one)+").fields.get('Count').dirty&&documents.get("+J(two)+").fields.get('Count').dirty");
            That(Frames(store).Count==before,"Fill implicitly committed");
            // Canonical table drafts negotiate the ordinary target-only
            // proposal even when the other row has no object window.
            await q.Input(one,"Count","22");await q.Button(one,"Count");
            await p.Wait("!"+Action(one,"Count","deny")+".hidden");
            await p.Click(Action(one,"Count","deny"));await q.Wait("!"+Page.State(one,"Count")+".pending");
            await q.Button(one,"Count","초안 취소");
            That(Frames(store).Count==before&&(await p.Eval("documents.get("+J(one)+").fields.get('Count').input.value==='21'&&documents.get("+J(two)+").fields.get('Count').input.value==='21'"))!.GetValue<bool>(),
                "Table rebuttal lost grouped local drafts");
            await p.Fill(E("table-query"),"");
            That((await p.Eval(Input(one,"Count")+".value==='21'&&"+Input(two,"Count")+".value==='21'&&"+Page.State(one,"Count")+".input.value==='21'"))!.GetValue<bool>(),"Fill not staged in shared canonical drafts");
            // The table can close with both canonical drafts retained.
            await p.Click(E("table-close"));await p.Wait(E("instant-table")+".hidden");
            if(native)await p.Wait("nativeInstantTable===null&&!nativeViewCall('stats').tableActive&&nativeViewCall('stats').tableRows===0");
            await p.Click(E("table-reopen"));await p.Wait("!"+E("instant-table")+".hidden&&"+Input(two,"Count")+".value==='21'");
            // One conflict in either member must reject the whole confirmation.
            await q.Input(two,"Count","23");await q.Wait(Page.State(two,"Count")+".dirty");
            await p.Wait("tableState.ids.every(id=>independentTableDraft(documents.get(id).fields.get('Count')))");
            await p.Click(E("table-save-selected"));await q.Wait("!"+Page.State(two,"Count")+".deny.hidden");
            That(Frames(store).Count==before&&(await p.Eval("!recorded.some(x=>x.path==='/api/submit'&&x.body.saveGroup)"))!.GetValue<bool>(),"Unapproved group transmitted values");
            await q.Button(two,"Count","반박");await p.Wait("tableGroup===null");
            That(Frames(store).Count==before&&(await p.Eval(Input(one,"Count")+".value==='21'&&"+Input(two,"Count")+".value==='21'"))!.GetValue<bool>(),"Rebuttal partially saved or lost a draft");
            // A separately approved peer change makes only that captured
            // member stale; attempting the group must not persist the other.
            await q.Button(two,"Count");await p.Wait("!"+Action(two,"Count","approve")+".hidden");
            await p.Click(Action(two,"Count","approve"));await r.Confirm(two,"Count",23);
            await p.Wait("documents.get("+J(two)+").fields.get('Count').saved.value===23");
            before=Frames(store).Count;
            await p.Click(E("table-save-selected"));await p.Wait(E("table-status")+".textContent.includes('현재 변경 초안')");
            That(Frames(store).Count==before&&(await p.Eval(Input(one,"Count")+".value==='21'&&"+Input(two,"Count")+".value==='21'"))!.GetValue<bool>(),"Stale member partially committed");
            await p.Click(Action(two,"Count","reset"));await p.Fill(Input(two,"Count"),"21");
            await q.Input(two,"Wide","9007199254740994");
            await p.Click(E("table-save-selected"));await q.Button(two,"Wide");await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 확정 저장')");
            await r.Confirm(one,"Count",21);await r.Confirm(two,"Count",21);
            await r.Confirm(two,"Wide","9007199254740994");
            await p.Wait("documents.get("+J(two)+").fields.get('Wide').saved.value==='9007199254740994'");
            var grouped=Frames(store);
            That(grouped.Count==before+2&&grouped.Skip(before).Count(frame=>frame.Commit["Changes"]!.AsArray().Count==2)==1,"Selected rows not a single confirmed transaction or independent save lost");
            await Prepare(p,keyWide,"9223372036854775807");await p.Click(E("table-fill-apply"));
            await p.Wait("tableState.fill===null&&"+Input(one,"Wide")+".value==='9223372036854775807'&&"+Input(two,"Wide")+".value==='9223372036854775807'");
            before=Frames(store).Count;
            await p.Click(E("table-save-selected"));await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 확정 저장')");
            await r.Confirm(one,"Wide","9223372036854775807");await r.Confirm(two,"Wide","9223372036854775807");
            That(Frames(store).Count==before+1,"Wide group was not atomic");
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&tableState.lastGroupRevision==="+(before+2));
            await r.Confirm(one,"Wide","9007199254740993");await r.Confirm(two,"Wide","9007199254740994");
            That(Frames(store).Count==before+2,"Wide inverse was not atomic");
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&tableState.lastGroupRevision==="+(before+3));
            await r.Confirm(one,"Wide","9223372036854775807");await r.Confirm(two,"Wide","9223372036854775807");
            if(native){await ExactNative(p,one,"9223372036854775807","Wide");await ExactNative(p,two,"9223372036854775807","Wide");}
            var link=await Column(p,"Link");
            await ExactNative(p,one,J(Ref(Id("Base"))),"Link");
            await p.Fill(Input(one,"Link"),Id("Child"));await SaveCell(p,r,one,"Link",Ref(Id("Child")));
            await p.Wait(Input(one,"Link")+".value==="+J(Id("Child")));
            await Prepare(p,link,Id("Base"));await p.Click(E("table-fill-apply"));
            await p.Wait("tableState.fill===null&&"+Input(one,"Link")+".value==="+J(Id("Base"))+"&&"+Input(two,"Link")+".value==="+J(Id("Base")));
            before=Frames(store).Count;
            await p.Click(E("table-save-selected"));await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 확정 저장')");
            await r.Confirm(one,"Link",Ref(Id("Base")));await r.Confirm(two,"Link",Ref(Id("Base")));
            That(Frames(store).Count==before+1,"Reference group was not atomic");
            var nestedLabel=await Column(p,"$path:Payload/Label");
            await p.Click(Sort(nestedLabel)+".closest('th').querySelector('.table-definition')");
            await p.Click("document.querySelector("+J("#window-popup [data-definition-owner='"+Id("TablePayload")+"']")+")");
            await p.Wait("activePanel==="+J(Id("TablePayload"))+"&&document.activeElement.dataset.definitionField==='Label'");
            await ExactNative(p,one,J("initial-one"),"Payload","Label");
            string leaf=Cell(one,"$path:Payload/Label")+".querySelector('[data-typed-path]')";
            await p.Fill(leaf,"edited-one");await p.Wait(Page.State(one,"$path:Payload/Label")+".dirty");
            // Independent member edits still go through native leaf targets.
            await q.Input(one,"$path:Payload/Flag","true");
            await p.Click(Action(one,"$path:Payload/Label","save"));await q.Button(one,"$path:Payload/Flag");
            await r.Confirm(one,"$path:Payload/Label",Datum(true,J("edited-one")));
            await r.Confirm(one,"$path:Payload/Flag",Datum(true,"true"));
            await p.Wait("!"+Page.State(one,"$path:Payload/Label")+".dirty&&"+Page.State(one,"$path:Payload/Flag")+".saved.value.text==='true'");
            await p.Wait("!"+Page.State(one,"$data:Payload")+".dirty&&"+Page.State(one,"$data:Payload")+".saved.value.text.includes('true')&&!staleBasis("+Page.State(one,"$data:Payload")+")");
            var root=await Column(p,"$data:Payload");
            if(native)
            {
                await ExactNative(p,one,J("edited-one"),"Payload","Label");
                await p.Wait(NativeCell(one,"Payload")+"?.valueJson.includes('edited-one')&&"+NativeCell(one,"Payload")+".valueJson.includes('$ref')");
            }
            // Structural compound drafts remain one native root target, not
            // a multi-row scalar write. Shared typed visual edits and a
            // granular leaf update both reach the explicit build.
            string rootCell=Cell(two,"$data:Payload");
            // Select by actual stable path without relying on CSS escaping.
            string rootLabel="[..."+rootCell+".querySelectorAll('[data-typed-path]')].find(e=>e.dataset.typedPath===JSON.stringify(['Label']))";
            await p.Fill(rootLabel,"edited-two");await p.Wait("documents.get("+J(two)+").fields.get('$data:Payload').dirty");
            await p.Fill(E("table-fill-column"),root);before=Frames(store).Count;
            await p.Click(E("table-save-selected"));await p.Wait(E("table-status")+".textContent.includes('복합/구조')");
            That(Frames(store).Count==before,"Unsupported compound group partially committed");
            // Distinct selected owners may contribute different native
            // plans. A captured scalar and a complete compound root are
            // one confirmed journal frame, not two sequential saves.
            await p.Fill(Input(one,"Count"),"22");await p.Wait(Page.State(one,"Count")+".dirty");
            await q.Input(two,"$path:Payload/Flag","true");await q.Wait(Page.State(two,"$path:Payload/Flag")+".dirty");
            int mixedBefore=Frames(store).Count;
            await p.Click(E("table-save-across"));await q.Wait("!"+Page.State(two,"$path:Payload/Flag")+".deny.hidden");
            await q.Button(two,"$path:Payload/Flag","반박");await p.Wait("tableGroup===null");
            That(Frames(store).Count==mixedBefore&&(await p.Eval(Page.State(one,"Count")+".dirty&&documents.get("+J(two)+").fields.get('$data:Payload').dirty"))!.GetValue<bool>(),"Mixed group partially committed after rebuttal");
            await q.Input(two,"$path:Payload/Flag","false");await q.Wait("!"+Page.State(two,"$path:Payload/Flag")+".dirty");
            string mixedText=(await p.Eval(rootCell+".querySelector('textarea').value")).S();
            await p.Fill(rootCell+".querySelector('textarea')","{invalid");
            await p.Click(E("table-save-across"));await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('Invalid')");
            That(Frames(store).Count==mixedBefore,"Mixed invalid root wrote scalar");
            await p.Fill(rootCell+".querySelector('textarea')",mixedText);
            await p.Click(E("table-save-across"));await p.Wait("tableGroup===null&&tableState.lastGroupRevision==="+(mixedBefore+1));
            await r.Confirm(one,"Count",22);await r.Confirm(two,"$path:Payload/Label",Datum(true,J("edited-two")));
            That(Frames(store).Count==mixedBefore+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==3,"Mixed native group not one frame");
            await p.Wait("tableState.ids.every(id=>(documents.get(id).projectionWait??0)<=(documents.get(id).lastEventCursor??0))");
            await p.Click(E("table-undo-group"));await p.Wait("tableGroup===null&&!tableState.undoLoading&&tableState.lastGroupRevision==="+(mixedBefore+2));
            await r.Confirm(one,"Count",21);await r.Confirm(two,"$path:Payload/Label",Datum(true,J("initial-two")));
            That(Frames(store).Count==mixedBefore+2,"Mixed inverse not one frame");
            await p.Wait("tableState.ids.every(id=>(documents.get(id).projectionWait??0)<=(documents.get(id).lastEventCursor??0))");
            await p.Fill(rootLabel,"edited-two");await p.Wait("documents.get("+J(two)+").fields.get('$data:Payload').dirty");
            before=Frames(store).Count;
            // Both root values are now prepared, each with its own complete
            // native dependency basis. A peer member draft must rebut the
            // whole multi-root transaction.
            string firstRoot=Cell(one,"$data:Payload");
            string firstLabel="[..."+firstRoot+".querySelectorAll('[data-typed-path]')].find(e=>e.dataset.typedPath===JSON.stringify(['Label']))";
            await p.Fill(firstLabel,"grouped-one");await p.Wait("documents.get("+J(one)+").fields.get('$data:Payload').dirty");
            await q.Input(two,"$path:Payload/Flag","true");await q.Wait(Page.State(two,"$path:Payload/Flag")+".dirty");
            await p.Wait("tableState.ids.every(id=>independentTableDraft(documents.get(id).fields.get('$data:Payload')))");
            await p.Click(E("table-save-selected"));
            try{await q.Wait("!"+Page.State(two,"$path:Payload/Flag")+".deny.hidden");}
            catch(Exception error){throw new InvalidOperationException("Root group author: "+(await p.Eval("JSON.stringify({status:document.querySelector('#table-status').textContent,group:!!tableGroup,rows:tableState.ids.map(id=>{const f=documents.get(id).fields.get('$data:Payload');return {id,dirty:f.dirty,group:f.isTypedGroup,type:f.type,base:f.base,version:f.saved.version,basis:f.baseBasis,current:currentBasis(f),blocked:f.save.disabled,related:relatedFields(f).map(x=>[x.name,x.dirty,!!x.pending,!!x.incoming])}}),last:recorded.slice(-3)})")).S()+" peer: "+(await q.Eval("JSON.stringify(notices.slice(-3))")).S(),error);}
            await q.Button(two,"$path:Payload/Flag","반박");await p.Wait("tableGroup===null");
            That(Frames(store).Count==before&&(await p.Eval("documents.get("+J(one)+").fields.get('$data:Payload').dirty&&documents.get("+J(two)+").fields.get('$data:Payload').dirty"))!.GetValue<bool>(),"Dependency group partially committed or erased roots");
            await q.Button(two,"$path:Payload/Flag");
            await p.Wait("!"+Action(two,"$data:Payload","approve")+".hidden");
            await p.Click(Action(two,"$data:Payload","approve"));await r.Confirm(two,"$path:Payload/Flag",Datum(true,"true"));
            await p.Wait("documents.get("+J(two)+").fields.get('$path:Payload/Flag').saved.value.text==='true'");
            before=Frames(store).Count;
            await p.Click(E("table-save-selected"));await p.Wait(E("table-status")+".textContent.includes('현재 변경 초안')");
            That(Frames(store).Count==before&&(await p.Eval("documents.get("+J(one)+").fields.get('$data:Payload').dirty&&documents.get("+J(two)+").fields.get('$data:Payload').dirty"))!.GetValue<bool>(),"Stale child basis partially committed roots");
            await p.Click(Action(two,"$data:Payload","reset"));await p.Fill(rootLabel,"edited-two");
            // Invalid native data in the second root cannot publish a valid
            // first root. Restore the exact text after refusal.
            string secondText=(await p.Eval(rootCell+".querySelector('textarea').value")).S();
            await p.Fill(rootCell+".querySelector('textarea')","{invalid");
            await p.Click(E("table-save-selected"));await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('Invalid')");
            That(Frames(store).Count==before,"Invalid multi-root plan partially committed");
            await p.Fill(rootCell+".querySelector('textarea')",secondText);
            await p.Click(E("table-save-selected"));
            try{await p.Wait("tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 확정 저장')");}
            catch(Exception error){throw new InvalidOperationException("Root receipt author status: "+(await p.Eval("JSON.stringify({status:document.querySelector('#table-status').textContent,group:!!tableGroup,rows:tableState.ids.map(id=>{const f=documents.get(id).fields.get('$data:Payload');return {id,dirty:f.dirty,base:f.base,version:f.saved.version,saved:f.saved.value,state:f.state.textContent,wait:f.row.projectionWait,last:f.row.lastEventCursor}}),last:recorded.slice(-2),receipts:groupReceipts.slice(-2),notices:notices.slice(-6)})")).S(),error);}
            await r.Confirm(one,"$path:Payload/Label",Datum(true,J("grouped-one")));await r.Confirm(two,"$path:Payload/Label",Datum(true,J("edited-two")));await r.Confirm(two,"$path:Payload/Flag",Datum(true,"true"));
            var rootFrames=Frames(store);
            That(rootFrames.Count==before+1&&rootFrames[^1].Commit["Changes"]!.AsArray().Count==4,"Native root/member plans did not form one revision");
            await p.Wait("!documents.get("+J(one)+").fields.get('$data:Payload').dirty&&!documents.get("+J(two)+").fields.get('$data:Payload').dirty&&"+Action(two,"$data:Payload","dataUndo")+".disabled===false");
            int rootRevision=Frames(store).Count;
            That(await Api(r,"/api/table-undo?revision="+rootRevision,null)==403&&await Api(q,"/api/table-undo?revision="+rootRevision,null)==409,"Undo history authority widened");
            // A disjoint confirmed field must survive the bounded native
            // history-derived inverse, even with a newer journal revision.
            await q.Save(one,"Count","24",24);await r.Confirm(one,"Count",24);await p.Confirm(one,"Count",24);
            int undoBefore=Frames(store).Count;
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 Undo 확정 저장')");
            await r.Confirm(one,"$path:Payload/Label",Datum(true,J("edited-one")));await r.Confirm(two,"$path:Payload/Label",Datum(true,J("initial-two")));
            await r.Confirm(two,"$path:Payload/Flag",Datum(true,"true"));await r.Confirm(one,"Count",24);
            That(Frames(store).Count==undoBefore+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==4,"Group inverse not one exact native revision");
            await p.Wait("tableState.ids.every(id=>!documents.get(id).fields.get('$data:Payload').dirty&&(documents.get(id).projectionWait??0)<=(documents.get(id).lastEventCursor??0))");
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 Undo 확정 저장')");
            await r.Confirm(one,"$path:Payload/Label",Datum(true,J("grouped-one")));await r.Confirm(two,"$path:Payload/Label",Datum(true,J("edited-two")));
            That(Frames(store).Count==undoBefore+2,"Group inverse-of-inverse lost atomicity");
            await p.Click(E("map-open"));await p.Wait("mapState.snapshot!==null&&!mapState.loading");
            That((await p.Eval("mapState.snapshot.edges.some(e=>e.source==="+J(one)+"&&e.target==="+J(Id("Base"))+"&&e.relation==='data'&&e.field==='Payload')"))!.GetValue<bool>(),"Map missed compound reference");
            await p.Click(E("map-close"));
            await OpenTable(r);await Column(r,"Count");
            if(native)await r.Wait(NativeCell(one,"Count")+"?.writable===false");
            That((await r.Eval(Input(one,"Count")+".disabled&&"+E("table-fill-prepare")+".disabled&&"+E("table-save-selected")+".disabled&&"+E("table-undo-group")+".disabled"))!.GetValue<bool>(),"Reader could edit table");
            That((await p.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','basis','saveGroup','undoRevision'].includes(k))&&(r.body.saveGroup??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version')&&(r.body.basis??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Group proposal contained values");
            await q.Wait("notices.some(n=>n.kind==='proposal'&&n.group)");
            That((await q.Eval("notices.filter(n=>n.kind==='proposal'&&n.group).every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','group','affected'].includes(k))&&n.affected.every(t=>Object.keys(t).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Group peer notification contained values");
            if(server.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Ordinary InstantTable edit/Save reached original source/compiler/project DLL");
            }
            Same(source,original);
            await p.Click(E("disconnect"));await p.Wait(E("workspace")+".hidden");
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("tableState.open&&!tableState.loading&&"+Input(one,"Wide")+".value==='9223372036854775807'&&"+Input(two,"Count")+".value==='21'");
            if(native){await ExactNative(p,one,"9223372036854775807","Wide");await ExactNative(p,two,J("edited-two"),"Payload","Label");}
            That((await p.Eval("tableState.columns.length===5&&tableState.columns[0].key==="+J(keyWide)+"&&tableState.columns[0].width===240&&tableState.selected.size===2"))!.GetValue<bool>(),"Table personal definition/selection not restored");
            // The browser restores only a revision number. Past values
            // are re-derived by the actual source-offline journal.
            await p.Wait("tableState.lastGroupRevision==="+revision+"&&!"+E("table-undo-group")+".disabled");
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 Undo 확정 저장')");
            await p.Wait("documents.get("+J(one)+").fields.get('$path:Payload/Label').saved.value.text==="+J(J("edited-one"))+"&&documents.get("+J(two)+").fields.get('$path:Payload/Label').saved.value.text==="+J(J("initial-two")));
            await p.Wait("tableState.ids.every(id=>(documents.get(id).projectionWait??0)<=(documents.get(id).lastEventCursor??0))");
            await p.Click(E("table-undo-group"));await p.Wait("!tableState.undoLoading&&tableGroup===null&&"+E("table-status")+".textContent.includes('묶음 Undo 확정 저장')");
            await p.Wait("tableState.ids.every(id=>(documents.get(id).projectionWait??0)<=(documents.get(id).lastEventCursor??0))");
            That(Frames(store).Count==revision+2,"Source-offline inverse replay not atomic");
            await p.Open(one);await p.Save(one,"$path:Payload/Flag","false",Datum(true,"false"));
            int staleBefore=Frames(store).Count;
            await p.Click(E("table-undo-group"));await p.Wait(E("table-status")+".textContent.includes('undo_stale')");
            That(Frames(store).Count==staleBefore&&(await p.Eval("tableState.ids.every(id=>!documents.get(id).fields.get('$data:Payload').dirty)"))!.GetValue<bool>(),"Stale member history generated partial inverse drafts");
            await p.Save(one,"$path:Payload/Flag","true",Datum(true,"true"));
        }
        if(native)
        {
            await p.Wait("!connected");
            // Same real multi-object table, now a heterogeneous schema row
            // and an atomic array. The native projection must preserve the
            // exact path and mark a missing field unavailable, not invent it.
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
            {
                await p.Login(server.Token("writerA"));await p.Wait("tableState.open&&!tableState.loading&&nativeInstantTable?.handle",120);
                await p.Click(E("table-close"));if((await p.Eval("finderSelection.size")).I()>0)await p.Click(E("selection-clear"));
                string other=Id("Other");
                foreach(var id in new[]{one,other})
                {
                    await p.Fill(E("catalog-search"),id.Split("::")[1]);
                    await p.Click("document.querySelector("+J("[data-select-id='"+id+"']")+")");
                }
                await p.Click(E("table-open"));
                await p.Wait("tableState.open&&!tableState.loading&&tableState.ids.includes("+J(one)+")&&tableState.ids.includes("+J(other)+")");
                await Column(p,"$data:Labels");
                await p.Wait(NativeCell(one,"Labels")+"?.state==='present'&&sameTypedText("+NativeCell(one,"Labels")+".valueJson,"+J(J(new[]{"한글","one"}))+")");
                await p.Wait(NativeCell(other,"Count")+"?.state==='field-unavailable'&&"+NativeCell(other,"Count")+".writable===false");
                await p.Click(E("table-value-filter"));await p.Fill(E("table-query"),"한글");
                await p.Wait(E("table-body")+".children.length===1&&"+E("table-body")+".firstElementChild.dataset.tableRow==="+J(one));
                await p.Fill(E("table-query"),"");await p.Click(E("table-value-filter"));
            }
            await p.Wait("!connected");
            string bundle=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE")!;
            Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",null);
            ProbeServer without;
            try{without=await tools.Server(source,store,digest,resume:true,trace:true,port:port);}
            finally{Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",bundle);}
            await using(without)
            {
                await p.Login(without.Token("writerA"));
                await p.Wait("tableState.open&&!tableState.loading&&nativeInstantTable===null&&!nativeElementViewRuntime&&"+E("table-value-filter")+".disabled&&"+Input(one,"Wide")+".value==='9223372036854775807'");
            }
        }
        revision=Frames(store).Count;
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var catalog=Parse(File.ReadAllText(receipt["report"]?["publicCatalog"].S()??throw new InvalidDataException("Missing native catalog")));
            foreach(var id in new[]{one,two})
            {
                var element=catalog["elements"]!.AsArray().Single(e=>e?["id"].S()==id)!;
                That(element["typedData"]?["Count"]?["scalar"]?.GetValue<int>()==(id==one?24:21)&&element["typedData"]?["Wide"]?["scalar"]?.GetValue<long>()==long.MaxValue,"Native build data differs");
                That(element["typedData"]?["Link"]?["reference"].S()==Id("Base"),"Native reference group build differs");
                That(element["typedData"]?["Payload"]?["members"]?["Label"]?["scalar"].S()==(id==one?"grouped-one":"edited-two"),"Native compound value build differs");
                That(element["typedData"]?["Payload"]?["members"]?["Flag"]?["scalar"]?.GetValue<bool>()==true,"Approved independent flag edit was overwritten");
            }
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        if(native)pass("actual approved InstantTable native Create/Definition/Poll/SnapshotVersioned/Close: exact confirmed wide values, nominal reference, compound paths, atomic array and missing incompatible column, Unicode value filtering without reads, readonly and approval withdrawal, same grouped journal and source-offline restore");
        pass("native borrowed InstantTable explicit rows and typed columns, exact long sorting, same object drafts, stale/invalid atomic local fill and target-only rebuttal, hidden selection, atomic multi-row scalar/reference and complete native root/member plans, dependency rebuttal/invalid group refusal, authoritative atomic group inverse with disjoint edit and source-offline replay/stale rejection, typed reference and independent compound leaf edits, reader denial, local reopen/restart and native Build");
    }
}
