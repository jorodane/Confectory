using static Check;

sealed partial class Scenarios
{
    public async Task HomeFavoriteOrder()
    {
        string root=Path.Combine(tools.Root,"home-favorites"),store=root+"-cards",config=root+".json";
        var ids=new[]{"first","second","third"};
        var projects=new List<object>();
        foreach(string id in ids)
        {
            string source=root+"-"+id;await tools.Emit(source);
            var (approval,_)=await tools.Inspect(source,source+"-store");
            projects.Add(new{id,label=id,root=source,store=source+"-store",projectFile=Path.Combine(source,"project.cproj"),approval});
        }
        projects.Add(new{id="locked",label="Locked",root=root+"-locked",store=root+"-locked-store",templateName="Locked",collaborationOwnerHash=new string('1',64)});
        projects.Add(new{id="fresh",label="Fresh",root=root+"-fresh",store=root+"-fresh-store",templateName="Fresh"});
        Write(tools.Root,Path.GetFileName(config),J(new{homeCards=store,projects}));
        byte[] original=File.ReadAllBytes(config);
        var snapshots=ids.ToDictionary(id=>id,id=>Snapshot(root+"-"+id));
        string E(string id)=>"document.getElementById("+J(id)+")";
        string Card(string id)=>"document.querySelector("+J("#project-list [data-project-id='"+id+"']")+")";
        const string ordered="JSON.stringify([...document.querySelectorAll('#home-favorite-list [data-project-id]')].map(e=>e.dataset.projectId))";
        async Task LoginHome(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof "+E("home-connect")+".onclick==='function'");
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden&&hostCards?.has('first')");
        }
        async Task<int> Request(Page page,string path,object body,bool authorized=true)=>
            (await page.Eval("(async()=> (await fetch("+J(path)+",{method:'POST',headers:{'Content-Type':'application/json'"+
            (authorized?",Authorization:'Bearer '+homeToken":"")+"},body:"+J(J(body))+"})).status)()")).I();
        int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config,environment:new Dictionary<string,string>{{"DISPLAY",""},{"WAYLAND_DISPLAY",""}}))
        {
            port=host.Port;await LoginHome(p,host);await using var q=await browser.NewPage(host.Url);await LoginHome(q,host);
            foreach(string id in ids)
            {
                await p.Click(Card(id)+".querySelector('[data-card-favorite]')");
                await p.Click(E("home-card-save"));await p.Wait("cardSettings===null&&hostCards.get("+J(id)+").value.favorite===true");
            }
            await q.Click(E("home-card-refresh"));await q.Wait("favoriteBasis().length===3");
            await p.Click(E("home-favorite-toggle"));await p.Wait(E("home-favorite-list")+".hidden");
            That((await q.Eval("!"+E("home-favorite-list")+".hidden"))!.GetValue<bool>(), "Collapse leaked to peer");
            That((await p.Eval(Card("fresh")+".getBoundingClientRect().height>0"))!.GetValue<bool>(),"Collapsed favorites hid new project");
            await p.Click(E("home-favorite-toggle"));await p.Wait("!"+E("home-favorite-list")+".hidden");
            await p.PointerDragTo(Card("third")+".querySelector('.card-head')",Card("first")+".querySelector('.card-head')");
            await p.Wait("favoriteOrderVersion===1&&"+ordered+"==="+J(J(new[]{"third","first","second"})));
            That(Frames(store).Count==4,"Favorite movement not a single separate receipt");
            byte[] before=ReadObservedBytes(Path.Combine(store,"confirmed.journal"));
            That(await Request(q,"/home/cards/move",new{source="second",target="first",basis=ids,version=0})==409,"Stale order accepted");
            That(await Request(q,"/home/cards/move",new{source="locked",target="first",basis=ids,version=1})==403,"Locked favorite order accepted");
            That(await Request(p,"/home/reveal-folder",new{id="first"},false)==401&&await Request(p,"/home/reveal-folder",new{id="locked"})==403&&
                await Request(p,"/home/reveal-folder",new{id="../first"})==404&&await Request(p,"/home/reveal-folder",new{id="fresh"})==409&&
                await Request(p,"/home/reveal-folder",new{id="first",path=root})==400,"Invalid folder reveal accepted");
            if(OperatingSystem.IsLinux())
            {
                await p.Click(Card("first")+".querySelector('[data-reveal-folder]')");
                await p.Wait(E("status")+".textContent.includes('로컬 폴더 열기 거부')");
            }
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(store,"confirmed.journal"))),"Refused requests changed order journal");
            await q.Click(E("home-card-refresh"));await q.Wait("favoriteOrderVersion===1");
            await q.Fill(E("home-card-search"),"first");await q.Wait(ordered+"==="+J("[\"first\"]"));
            await q.Click(E("home-card-search-clear"));await q.Wait(ordered+"==="+J(J(new[]{"third","first","second"})));
            await p.Click(E("home-favorite-toggle"));await p.Wait(E("home-favorite-list")+".hidden");
            That(host.Results==0&&ids.All(id=>!Directory.Exists(root+"-"+id+"-store")),"Display operations created project store or built");
        }
        await using(var host=await StartHome(config,port))
        {
            await LoginHome(p,host);await p.Wait(E("home-favorite-list")+".hidden&&favoriteOrderVersion===1");
            await p.Click(E("home-favorite-toggle"));await p.Wait(ordered+"==="+J(J(new[]{"third","first","second"})));
            That(Frames(store).Count==4&&original.AsSpan().SequenceEqual(File.ReadAllBytes(config)),"Restart changed order/catalog");
            foreach(var id in ids)Same(root+"-"+id,snapshots[id]);
        }
        pass("native Home local favorite collapse, actual drag and shared order CAS, search/restart, locked and invalid folder requests refused, source and confirmed project unchanged; headless Linux desktop refusal");
    }
}
