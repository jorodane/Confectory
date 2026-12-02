using static Check;
sealed partial class Scenarios
{
    public async Task HistoryWorkspace()
    {
        string source=Path.Combine(tools.Root,"history-workspace"),store=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string obj=Id("Anchorone"),other=Id("Other"),func=Id("BonusBody"),graph=Id("FirstBody"),newId=Id("Historyitem");
        string? key=null;int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q})foreach(var id in new[]{obj,other,func,graph})await page.Open(id);
            That(await Api(limited,"/api/history")==403&&await Api(p,"/api/history?limit=21")==400,"History limits/permission");
            await p.Input(other,"Name","local-only-draft");
            await p.Eval("(()=>{const original=window.fetch;window.fetch=async(path,options)=>{const response=await original(path,options);if(path.startsWith('/api/history?')){window.historyHeld=true;await new Promise(resolve=>window.releaseHistory=resolve);window.fetch=original}return response}})()");
            await p.Click("document.querySelector('#history-toggle')");await p.Wait("historyBusy&&window.historyHeld===true");
            await p.Save(obj,"Count","4",4);await q.Confirm(obj,"Count",4);
            That((await p.Eval("historyBusy&&"+Page.State(other,"Name")+".input.value==='local-only-draft'"))!.GetValue<bool>(),"Pending history blocked independent Save");
            await p.Eval("window.releaseHistory()");await p.Wait("!historyBusy");
            await Toggle(p,graph,"group",false);await q.Confirm(graph,"group",false);
            await Toggle(p,graph,"group",true);await q.Confirm(graph,"group",true);
            await DraftObject(p,obj,"Historykind","Historyitem","Score","7");await p.Button(obj,"object:new");await q.Wait(Listed(newId));
            await q.Click("document.querySelector('#history-toggle')");await q.Wait("!historyBusy");
            string history=(await q.Eval("document.querySelector('#history').innerText")).S();
            That(history.Contains("이전 값 미기록",StringComparison.Ordinal)&&history.Contains("Historykind / Historyitem",StringComparison.Ordinal)&&!history.Contains("local-only-draft",StringComparison.Ordinal),"History absent-prior/draft isolation");
            await p.Button(other,"Name","초안 취소");await p.Close(other);
            key=(await p.Eval("layoutKey")).S();
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");
            await p.Login(server.Token("limited"));
            await p.Wait("openingIds.size===0");
            That((await p.Eval("!windows.has("+J(graph)+")&&layoutKey!=="+J(key)))!.GetValue<bool>(),"Role layout leaked");
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");
            await p.Login(server.Token("writerA"));
            await p.Wait("openingIds.size===0&&windows.has("+J(obj)+")&&windows.has("+J(graph)+")&&windows.has("+J(func)+")&&layoutKey==="+J(key));
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");Same(source,original);
        }
        // Same browser context and origin, new server process, source unavailable.
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("openingIds.size===0&&windows.has("+J(obj)+")&&windows.has("+J(graph)+")&&windows.has("+J(func)+")&&layoutKey==="+J(key));
            await p.Confirm(obj,"Count",4);await p.Confirm(graph,"group",true);Same(source+"-offline",original);
            await p.Click("document.querySelector('#history-toggle')");await p.Wait("!historyBusy");
            That((await p.Eval("document.querySelector('#history').innerText")).S().Contains("이전 값 미기록",StringComparison.Ordinal),"History did not replay");
        }
        string second=source+"-another";await tools.Emit(second);var(digest2,_)=await tools.Inspect(second,store+"2");
        await using(var server=await tools.Server(second,store+"2",digest2,trace:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("openingIds.size===0");
            That((await p.Eval("windows.size===0&&layoutKey!=="+J(key)))!.GetValue<bool>(),"Separate store leaked workspace");
        }
        pass("passive history held response does not block Save, exact absent prior values and role denial, role/store scoped workspace restoration across server restart");
    }
}
