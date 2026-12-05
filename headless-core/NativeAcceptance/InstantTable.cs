using static Check;

sealed partial class Scenarios
{
    public async Task InstantTable()
    {
        string source=Path.Combine(tools.Root,"instant-table"),store=source+"-store",one=Id("Anchorone"),two=Id("Anchortwo");
        await tools.Emit(source);
        Append(source,"pair-schema.celem","field Wide single general long;");
        Append(source,"anchorone.celem","data Wide = 9007199254740993;");
        Append(source,"anchortwo.celem","data Wide = 9007199254740992;");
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
            await p.Wait("documents.get("+J(id)+").fields.get("+J(field)+").saved.value==="+J(expected)+"&&!documents.get("+J(id)+").fields.get("+J(field)+").pending");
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
            await p.Click(Sort(keyWide));await p.Wait(E("table-body")+".firstElementChild.dataset.tableRow==="+J(two));
            await p.Click(Sort(keyWide));await p.Wait(E("table-body")+".firstElementChild.dataset.tableRow==="+J(one));
            That((await p.Eval(Input(one,"Wide")+".value==='9007199254740993'&&"+Input(two,"Wide")+".value==='9007199254740992'"))!.GetValue<bool>(),"Wide numeric table value rounded");
            await p.Fill(E("table-config-column"),keyWide);await p.Fill(E("table-column-width"),"240");await p.Click(E("table-column-left"));
            await p.Wait("tableState.columns[0].key==="+J(keyWide)+"&&tableState.columns[0].width===240");
            await Monitor(p);int before=Frames(store).Count;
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
            await p.Click(E("table-reopen"));await p.Wait("!"+E("instant-table")+".hidden&&"+Input(two,"Count")+".value==='21'");
            await SaveCell(p,r,one,"Count",21);await SaveCell(p,r,two,"Count",21);
            await Prepare(p,keyWide,"9223372036854775807");await p.Click(E("table-fill-apply"));
            await p.Wait("tableState.fill===null&&"+Input(one,"Wide")+".value==='9223372036854775807'&&"+Input(two,"Wide")+".value==='9223372036854775807'");
            await SaveCell(p,r,one,"Wide","9223372036854775807");await SaveCell(p,r,two,"Wide","9223372036854775807");
            await OpenTable(r);await Column(r,"Count");
            That((await r.Eval(Input(one,"Count")+".disabled&&"+E("table-fill-prepare")+".disabled"))!.GetValue<bool>(),"Reader could edit table");
            await TargetOnly(p);Same(source,original);
            await p.Click(E("disconnect"));await p.Wait(E("workspace")+".hidden");
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("tableState.open&&!tableState.loading&&"+Input(one,"Wide")+".value==='9223372036854775807'&&"+Input(two,"Count")+".value==='21'");
            That((await p.Eval("tableState.columns.length===2&&tableState.columns[0].key==="+J(keyWide)+"&&tableState.columns[0].width===240&&tableState.selected.size===2"))!.GetValue<bool>(),"Table personal definition/selection not restored");
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            var catalog=Parse(File.ReadAllText(receipt["report"]?["publicCatalog"].S()??throw new InvalidDataException("Missing native catalog")));
            foreach(var id in new[]{one,two})
            {
                var element=catalog["elements"]!.AsArray().Single(e=>e?["id"].S()==id)!;
                That(element["typedData"]?["Count"]?["scalar"]?.GetValue<int>()==21&&element["typedData"]?["Wide"]?["scalar"]?.GetValue<long>()==long.MaxValue,"Native build data differs");
            }
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native borrowed InstantTable explicit rows and typed columns, exact long sorting, same object drafts, stale/invalid atomic local fill and target-only rebuttal, hidden selection, explicit per-cell Save, reader denial, local reopen/restart and native Build");
    }
}
