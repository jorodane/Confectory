using static Check;
sealed partial class Scenarios
{
    public async Task TableReferences()
    {
        string source=Path.Combine(tools.Root,"table-references"),store=source+"-store";
        string one=Id("Monsterone"),two=Id("Monstertwo"),item=Id("Itemone"),other=Id("Itemtwo");
        await tools.Emit(source);
        Append(source,"project.cproj",$"""
            element MonsterSchema schema "monster-schema.celem";
            element ItemSchema schema "item-schema.celem";
            element Monsterone object "monster-one.celem";
            element Monstertwo object "monster-two.celem";
            element Itemone object "item-one.celem";
            element Itemtwo object "item-two.celem";
            always {one}; always {two}; always {item}; always {other};
            """);
        Write(source,"monster-schema.celem",$"schema {Id("MonsterSchema")} {{ field Drop single reference {Id("ItemSchema")}; field Health single general int; }}");
        Write(source,"item-schema.celem",$"schema {Id("ItemSchema")} {{ field Price single general int; }}");
        Write(source,"monster-one.celem",$"object {one} {{ use schema {Id("MonsterSchema")}; data Drop = {item}; data Health = 1; }}");
        Write(source,"monster-two.celem",$"object {two} {{ use schema {Id("MonsterSchema")}; data Drop = {item}; data Health = 2; }}");
        Write(source,"item-one.celem",$"object {item} {{ use schema {Id("ItemSchema")}; data Price = 10; }}");
        Write(source,"item-two.celem",$"object {other} {{ use schema {Id("ItemSchema")}; data Price = 20; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Row(string id)=>"document.querySelector("+J("[data-table-row='"+id+"']")+")";
        string Cell(string id)=>Row(id)+".querySelector('[data-table-field=Price]')";
        string Input(string id)=>Cell(id)+".querySelector('input')";
        string Save(string id)=>Cell(id)+".querySelector('[data-table-action=save]')";
        string Field(string id)=>"documents.get("+J(id)+").fields.get('Price')";
        bool native=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null;
        string key="";
        async Task OpenTable(Page p)
        {
            foreach(string id in new[]{one,two})
            {
                await p.Fill(E("catalog-search"),id.Split("::")[1]);
                await p.Click("document.querySelector("+J("[data-select-id='"+id+"']")+")");
            }
            await p.Click(E("table-open"));await p.Wait("tableState.open&&!tableState.loading&&tableState.ids.length===2");
            That((await p.Eval("!documents.has("+J(item)+")&&!tableState.references"))!.GetValue<bool>(),"Reference rows loaded before explicit projection");
            await p.Click(E("table-references"));
            await p.Wait("!tableState.relatedLoading&&tableOptions().some(c=>c.name==='Price'&&tableRelation(c.key))");
            key=(await p.Eval("tableOptions().find(c=>c.name==='Price'&&tableRelation(c.key)).key")).S();
            await p.Fill(E("table-column"),key);await p.Click(E("table-add-column"));await p.Wait(Cell(one)+"!==null&&"+Cell(two)+"!==null");
        }
        int revision=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await OpenTable(p);
            await using(var reader=await Login(server,"reader")){await OpenTable(reader);That((await reader.Eval(Input(one)+".disabled&&"+Input(two)+".disabled&&"+Save(one)+".disabled"))!.GetValue<bool>(),"Reader obtained related write access");}
            That((await p.Eval("windows.size===0&&tableField("+J(one)+","+J(key)+")==="+Field(item)+"&&tableField("+J(two)+","+J(key)+")==="+Field(item)))!.GetValue<bool>(),"Reference projection copied or opened item");
            await p.Open(item);await q.Open(item);await q.Open(two);
            await Monitor(p);await Monitor(q);
            if(native)
            {
                string n(string id)=>"nativeInstantTable?.cells.get("+J(id+"\n"+key)+")";
                await p.Wait(n(one)+"?.cell.valueJson==='10'&&"+n(two)+"?.cell.valueJson==='10'",120);
                That((await p.Eval(n(one)+"==="+n(two)+"&&nativeInstantTable.snapshot.rows.filter(r=>r.id==="+J(item)+").length===1"))!.GetValue<bool>(),"Native owner projected twice");
            }
            await p.Fill(Input(one),"17");
            await p.Wait(Input(two)+".value==='17'&&"+Field(item)+".input.value==='17'&&"+Field(item)+".dirty");
            That((await p.Eval("recorded.length===0&&"+Field(item)+".saved.value===10"))!.GetValue<bool>()&&Frames(store).Count==0,"Reference typing sent/committed a draft");
            await p.Click(Save(two));await q.Confirm(item,"Price",17);await p.Confirm(item,"Price",17);
            await p.Wait("!"+Field(item)+".pending&&!"+Field(item)+".dirty");
            That(Frames(store).Count==1&&(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length===1&&recorded.filter(r=>r.path==='/api/submit')[0].body.id==="+J(item)))!.GetValue<bool>(),"Shared aliases saved more than one canonical target");
            foreach(string id in new[]{one,two})await p.Click(Row(id)+".querySelector('input[type=checkbox]')");
            await p.Fill(E("table-fill-column"),key);await p.Click(E("table-fill-prepare"));await p.Fill(E("table-fill-input"),"19");await p.Click(E("table-fill-apply"));
            await p.Wait(Input(one)+".value==='19'&&"+Input(two)+".value==='19'&&"+Field(item)+".dirty");
            await p.Click(E("table-save-selected"));await q.Confirm(item,"Price",19);await p.Confirm(item,"Price",19);
            That(Frames(store).Count==2&&(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length===2"))!.GetValue<bool>(),"Duplicate selected aliases generated a second write");
            // Confirmed retarget changes only that row; the unconfirmed item
            // draft belongs to the original owner and remains there.
            await p.Fill(Input(one),"21");await q.Save(two,"Drop",other,new Dictionary<string,string>{{"$ref",other}});
            await p.Wait("tableField("+J(two)+","+J(key)+")?.row.id==="+J(other)+"&&"+Input(two)+".value==='20'&&"+Input(one)+".value==='21'");
            That((await p.Eval(Field(item)+".dirty&&"+Field(item)+".saved.value===19&&"+Cell(two)+".dataset.tableOwner==="+J(other)))!.GetValue<bool>(),"Retarget silently moved draft");
            await p.Click(Save(one));await q.Confirm(item,"Price",21);await p.Confirm(item,"Price",21);
            revision=Frames(store).Count;That(revision==4,"Expected three Price commits and one reference commit");
            await TargetOnly(p);await TargetOnly(q);
            // Distinct referenced owners use the ordinary native group
            // transaction, and its exact inverse follows canonical aliases.
            await q.Open(other);
            await p.Fill(Input(one),"31");await p.Fill(Input(two),"32");await p.Click(E("table-save-selected"));
            await q.Confirm(item,"Price",31);await q.Confirm(other,"Price",32);
            await p.Wait("tableState.lastGroupRevision===5&&tableGroup===null");
            That(Frames(store).Count==5&&Frames(store)[4].Commit["Changes"]!.AsArray().Count==2,"Distinct owners did not commit as one group");
            await p.Click(E("table-undo-group"));await q.Confirm(item,"Price",21);await q.Confirm(other,"Price",20);
            await p.Wait("tableState.lastGroupRevision===6&&tableGroup===null");
            revision=Frames(store).Count;That(revision==6&&Frames(store)[5].Commit["Changes"]!.AsArray().Count==2,"Related group inverse was not atomic");
            Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await OpenTable(p);
            await p.Wait(Input(one)+".value==='21'&&"+Input(two)+".value==='20'");
            That((await p.Eval(Cell(one)+".dataset.tableOwner==="+J(item)+"&&"+Cell(two)+".dataset.tableOwner==="+J(other)))!.GetValue<bool>()&&Frames(store).Count==revision,"Reference alias replay differs");
        }
        Same(source+"-offline",original);
        pass(native?"actual InstantTable confirmed reference aliases, one native owner projection, shared canonical draft, deduplicated commit/fill, related group inverse, reader boundary, retarget and restart":"InstantTable confirmed reference aliases, shared canonical draft, deduplicated commit/fill, related group inverse, reader boundary, retarget and restart");
    }
}
