using static Check;
sealed partial class Scenarios
{
    public async Task HomeCards()
    {
        string root=Path.Combine(tools.Root,"host-home-cards"),config=Path.Combine(tools.Root,"host-home-cards.json");
        string a=Path.Combine(tools.Root,"card-source-a"),b=Path.Combine(tools.Root,"card-source-b"),locked=Path.Combine(tools.Root,"card-source-locked");
        Write(tools.Root,Path.GetFileName(config),J(new{homeCards=root,projects=new object[]{
            new{id="first",label="First project",root=a,store=a+"-store",templateName="First"},
            new{id="second",label="Second project",root=b,store=b+"-store",templateName="Second"},
            new{id="locked",label="Locked project",root=locked,store=locked+"-store",templateName="Locked",collaborationOwnerHash=new string('1',64)}}}));
        byte[] configOriginal=File.ReadAllBytes(config);
        string icon=Path.Combine(tools.Root,"host-card.png");
        HostTools.WriteFixture(icon,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGMQnHkXAAJGAYgWjYpbAAAAAElFTkSuQmCC"));
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Card(string id)=>"document.querySelector("+J("#project-list [data-project-id='"+id+"']")+")";
        async Task LoginHome(Page page,HomeHost host)
        {
            await page.Navigate(host.Url);await page.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await page.Fill(E("home-token"),host.Token);await page.Click(E("home-connect"));await page.Wait("!"+E("catalog")+".hidden&&hostCards?.has('first')");
        }
        async Task Draft(Page p,string name)
        {
            await p.Click(Card("first")+".querySelector('[data-card-settings]')");await p.Fill(E("home-card-name"),name);
        }
        async Task<int> Status(Page p,object body,bool authorized=true)=>(await p.Eval("(async()=> (await fetch('/home/cards/edit',{method:'POST',headers:{'Content-Type':'application/json'"+(authorized?",Authorization:'Bearer '+homeToken":"")+"},body:"+J(J(body))+"})).status)()")).I();
        object Request(string id,long version,string name)=>new{id,version,command=Guid.NewGuid().ToString("N"),value=new{name,description="",icon=(string?)null,favorite=false}};
        int port;await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await LoginHome(p,host);await using var q=await browser.NewPage(host.Url);await LoginHome(q,host);
            That(!Directory.Exists(root)&&(await p.Eval("!hostCards.has('locked')&&"+Card("locked")+".querySelector('[data-card-settings]').disabled"))!.GetValue<bool>(),"Read created Home store or exposed locked card");
            That(await Status(p,Request("locked",0,"no"))==403&&await Status(p,Request("missing",0,"no"))==404&&await Status(p,Request("first",0,"no"),false)==401&&!Directory.Exists(root),"Unauthorized Home card edit created storage");
            await Draft(q,"Stale card");await Draft(p,"공유 카드");
            await p.Fill(E("home-card-description"),"호스트의 설명");await p.Click(E("home-card-favorite"));await p.ChooseFile("#home-card-file",icon);
            await p.Wait("cardSettings?.icon&&!cardSettings.pending");
            await p.Eval("(()=>{const f=window.fetch;window.fetch=async(path,options)=>{if(path==='/home/cards/edit')window.cardCommand=JSON.parse(options.body);return f(path,options)}})()");
            await p.Click(E("home-card-save"));await p.Wait("cardSettings===null&&hostCards.get('first').version===1&&"+Card("first")+".querySelector('img')?.naturalWidth===1&&!"+Card("first")+".querySelector('img').hidden");
            That(Frames(root).Count==1&&!Directory.Exists(a)&&!Directory.Exists(b)&&!Directory.Exists(locked),"Card Save created a project or wrote multiple revisions");
            byte[] before=ReadObservedBytes(Path.Combine(root,"confirmed.journal"));
            var replay=await p.Eval("(async()=>{const r=await fetch('/home/cards/edit',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:JSON.stringify(cardCommand)});return r.ok?await r.json():null})()");
            That(replay?["replayed"]?.GetValue<bool>()==true&&before.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(root,"confirmed.journal"))),"Home card command replay wrote twice");
            await q.Click(E("home-card-save"));await q.Wait("cardSettings?.name==='Stale card'&&!cardSettings.sending&&"+E("home-card-status")+".textContent.includes('유지')");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(root,"confirmed.journal"))),"Stale card overwrote shared data");
            await q.Click(E("home-card-cancel"));await q.Click(E("home-card-refresh"));await q.Wait("hostCards.get('first')?.version===1&&"+Card("first")+".querySelector('strong').textContent==='공유 카드'&&"+Card("first")+".dataset.favorite==='true'");
            That((await q.Eval(Card("first")+".querySelector('p').textContent==='호스트의 설명'"))!.GetValue<bool>(),"Shared card description missing");
            That(await Status(p,new{id="first",version=1,command=Guid.NewGuid().ToString("N"),value=new{name="bad",description="",icon="not-a-png",favorite=false}})==400&&before.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(root,"confirmed.journal"))),"Invalid icon accepted");
        }
        await using(var host=await StartHome(config,port))
        {
            await LoginHome(p,host);await p.Wait("hostCards.get('first').version===1&&"+Card("first")+".querySelector('strong').textContent==='공유 카드'&&"+Card("first")+".querySelector('img')?.naturalWidth===1");
            await p.Click(Card("first")+".querySelector('[data-card-settings]')");await p.Click(E("home-card-reset"));await p.Wait("cardSettings===null&&hostCards.get('first').version===2&&"+Card("first")+".querySelector('strong').textContent==='First project'");
            That(Frames(root).Count==2&&!Directory.Exists(a)&&!Directory.Exists(b)&&File.ReadAllBytes(config).AsSpan().SequenceEqual(configOriginal),"Reset changed original catalog or project paths");
        }
        pass("actual host-owned shared Home card name, description, PNG and favorite, exact card revision/duplicate/stale, locked and unauthorized boundary, no project creation, source independent restart/reset");
    }
}
