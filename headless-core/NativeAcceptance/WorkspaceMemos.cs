using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WorkspaceMemos()
    {
        string source=Path.Combine(tools.Root,"memo-search"),store=source+"-store",profile=source+"-browser";
        string other=Id("Other"),body=Id("StartBody"),marker="FinderConfirmedUnique",draft="FinderDraftUnique",privateNote="PersonalMemoUnique";
        await tools.Emit(source);
        Write(source,"other.celem",$"object {other} {{ use schema {Id("OtherSchema")}; data Name = \"{marker}\"; data Flag = false; }}");
        Write(source,"start.csbody","return calls.Bonus.Invoke(); // FinderBodyUnique");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        int port;string noteId="";
        async Task<Page> Persistent(Browser b,ProbeServer server,string role)
        {var p=await b.NewPersistentPage(server.Url);await p.Login(server.Token(role));await p.Wait("memoWorkspace&&!document.querySelector('#memo-toggle').hidden");return p;}
        async Task Search(Page p,string query)
        {
            await p.Fill("document.querySelector('#catalog-search-mode')","content");await p.Fill("document.querySelector('#catalog-search')",query);
            await p.Click("document.querySelector('#content-search-run')");await p.Wait("!finderSearch.busy&&finderSearch.query==="+J(query)+"&&finderSearch.revision!==null");
        }
        await using(var server=await tools.Server(source,store,approval,trace:true))
        {
            port=server.Port;await using var persistent=await Browser.Launch(tools,persistentProfile:profile);
            await using var p=await Persistent(persistent,server,"writerA");
            await p.Open(other);await p.Open(body);
            await Search(p,marker);That((await p.Eval("finderSearch.rows.has("+J(other)+")&&document.querySelector('[data-content-match=Name]')?.textContent.includes("+J(marker)+")"))!.GetValue<bool>(),"Confirmed object search missing");
            await Search(p,"FinderBodyUnique");That((await p.Eval("finderSearch.rows.has("+J(body)+")"))!.GetValue<bool>(),"Confirmed authored body search missing");
            await p.Input(other,"Name",draft);await Search(p,draft);That((await p.Eval("finderSearch.rows.size===0"))!.GetValue<bool>(),"Unsubmitted draft leaked into Finder");
            await Search(p,marker);That((await p.Eval("finderSearch.rows.has("+J(other)+")"))!.GetValue<bool>(),"Draft replaced confirmed search");
            await using var limited=await Login(server,"limited");
            // Scope is the original limited role object, not the owner catalogue.
            var visible=(await limited.Eval("call('/api/finder/search',{query:'FinderBodyUnique'})"))!;
            That(visible["rows"]!.AsArray().All(row=>row!["id"].S()!=body),"Unauthorized source result disclosed");
            await p.Button(other,"Name");await p.Confirm(other,"Name",draft);
            await p.Wait("finderSearch.revision===null");
            await Search(p,draft);That((await p.Eval("finderSearch.rows.has("+J(other)+")&&finderSearch.revision===1"))!.GetValue<bool>(),"Confirmed changed value absent from search");
            int baseline=Frames(store).Count;
            await Monitor(p);int traffic=(await p.Eval("recorded.length")).I();
            await p.Click("document.querySelector('#memo-toggle')");await p.Click("document.querySelector('#memo-new')");
            noteId=(await p.Eval("memoWorkspace.state.active")).S();
            await p.Fill("document.querySelector('[data-memo-title]')","Private title");
            await p.Eval("(()=>{const ed=document.querySelector('[data-note-editor]');ed.focus();ed.textContent="+J(privateNote)+";ed.dispatchEvent(new Event('input',{bubbles:true}));const sel=getSelection(),r=document.createRange();r.selectNodeContents(ed);sel.removeAllRanges();sel.addRange(r);ed.dispatchEvent(new MouseEvent('mouseup',{bubbles:true}))})()");
            await p.Click("document.querySelector('[data-note-command=bold]')");
            await p.Wait("memoWorkspace.state.notes[0].text.includes("+J(privateNote)+")&&!memoWorkspace.failed");
            That((await p.Eval("memoWorkspace.state.notes[0].richText.includes('font-weight')||memoWorkspace.state.notes[0].richText.includes('<b>')"))!.GetValue<bool>(),"Native rich note format not preserved");
            await p.Click("document.querySelector('[data-memo-tab-close]')");await p.Wait("memoWorkspace.state.tabs.length===0");
            await p.Fill("document.querySelector('#memo-list')",noteId);await p.Click("document.querySelector('#memo-open')");
            await p.Wait("document.querySelector('[data-note-editor]')?.textContent.includes("+J(privateNote)+")");
            That((await p.Eval("recorded.length==="+traffic))!.GetValue<bool>()&&Frames(store).Count==baseline,"Private memo mutated project or sent proposal");
            await using(var peer=await Persistent(persistent,server,"writerB"))
            {await peer.Click("document.querySelector('#memo-toggle')");That((await peer.Eval("memoWorkspace.state.notes.length===0"))!.GetValue<bool>(),"Participant memo leaked");}
            await using(var twin=await Persistent(persistent,server,"writerA"))
            {await twin.Click("document.querySelector('#memo-toggle')");That((await twin.Eval("memoWorkspace.state.notes.length===1&&!memoWorkspace.writable&&document.querySelector('#memo-new').disabled"))!.GetValue<bool>(),"Competing memo owner not read-only");}
            Same(source,original);
        }
        await using(var server=await tools.Server(source,store,approval,resume:true,trace:true,port:port))
        {
            await using var persistent=await Browser.Launch(tools,persistentProfile:profile);await using var p=await Persistent(persistent,server,"writerA");
            await p.Click("document.querySelector('#memo-toggle')");await p.Wait("memoWorkspace.state.active==="+J(noteId)+"&&document.querySelector('[data-note-editor]')?.textContent.includes("+J(privateNote)+")");
            await Search(p,privateNote);That((await p.Eval("finderSearch.rows.size===0"))!.GetValue<bool>(),"Private note searchable from server");
            await Search(p,draft);That((await p.Eval("finderSearch.rows.has("+J(other)+")"))!.GetValue<bool>(),"Confirmed search lost after restart");
        }
        Same(source,original);That(Frames(store).Count==1,"Unexpected project history from private note/search");
        pass("native Finder confirmed object/body content search, local drafts and scoped permission, confirmed delta/restart, private rich memo tabs, full browser reopen, competing tab and participant isolation, no project source/compiler access");
    }
}
