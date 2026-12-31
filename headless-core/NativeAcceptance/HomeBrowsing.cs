using static Check;

sealed partial class Scenarios
{
    public async Task HomeBrowsing()
    {
        string root=Path.Combine(tools.Root,"home-browsing"),a=root+"-a",b=root+"-b",sa=a+"-store",sb=b+"-store",cards=root+"-cards",config=root+".json";
        await tools.Emit(a);await tools.Emit(b);
        var (aa,_)=await tools.Inspect(a,sa);var (ab,_)=await tools.Inspect(b,sb);
        var oa=Snapshot(a);var ob=Snapshot(b);string fresh=root+"-fresh",locked=root+"-locked";
        Write(tools.Root,Path.GetFileName(config),J(new{homeCards=cards,projects=new object[]{
            new{id="first",label="First native project",root=a,store=sa,projectFile=Path.Combine(a,"project.cproj"),approval=aa},
            new{id="second",label="Second native project",root=b,store=sb,projectFile=Path.Combine(b,"project.cproj"),approval=ab},
            new{id="fresh",label="New native project",root=fresh,store=fresh+"-store",templateName="Fresh"},
            new{id="locked",label="Locked",root=locked,store=locked+"-store",templateName="Locked",collaborationOwnerHash=new string('1',64)}}}));
        var originalConfig=File.ReadAllBytes(config);
        string D(string selector)=>"document.querySelector("+J(selector)+")";
        string E(string id)=>D("#"+id);
        string Card(string id)=>D("#project-list [data-project-id='"+id+"']");
        string Hidden(string id)=>D("[data-hidden-project='"+id+"']");
        string Frame(string id)=>D("iframe[data-project='"+id+"']");
        string Inside(string id,string expr)=>Frame(id)+".contentWindow.eval("+J(expr)+")";
        string field=Page.State(Id("Anchorone"),"Count");
        async Task Login(Page page,HomeHost host)
        {
            await page.Navigate(host.Url);await page.Wait("typeof "+E("home-connect")+".onclick==='function'");
            await page.Fill(E("home-token"),host.Token);await page.Click(E("home-connect"));await page.Wait("!"+E("catalog")+".hidden&&hostCards?.has('first')");
        }
        async Task Open(Page page,string id)
        {
            await page.Click(Card(id)+".querySelector('[data-open-project]')");await page.Wait("editors.get("+J(id)+")?.ready===true&&selected==="+J(id));
        }
        async Task Input(Page page,string id,string value)
        {
            await page.Eval(Inside(id,Page.OpenAction(Id("Anchorone"))));await page.Wait(Inside(id,field+"?.input!==undefined"));
            await page.Fill(Inside(id,field+".input"),value);await page.Wait(Inside(id,field+".dirty&&"+field+".input.value==="+J(value)));
        }
        async Task<int> CardRequest(Page page,string id,long version,string icon,bool omitted=false)=>(await page.Eval("(async()=> (await fetch('/home/cards/edit',{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(new{id,version,command=Guid.NewGuid().ToString("N"),value=new{name="",description="",icon,favorite=false,omitted}}))+"})).status)()")).I();
        async Task ConfirmCard(Page page,int revision,string value)
        {
            await page.Wait("cardSettings===null&&hostCards.get('first')?.version==="+revision+"&&hostCards.get('first').value.icon==="+J(value));
        }
        int port;
        await using var p=await browser.NewPage("about:blank");
        await using(var host=await StartHome(config))
        {
            port=host.Port;await Login(p,host);await using var q=await browser.NewPage(host.Url);await Login(q,host);
            // Search only the effective title and description, never an
            // ID/path or another browser's local visibility state.
            await p.Eval("(()=>{const f=window.fetch;window.homeCalls=[];window.fetch=(path,o)=>{homeCalls.push(String(path));return f(path,o)}})()");
            await p.Fill(E("home-card-search"),"sEcOnD");
            await p.Wait(Card("second")+"!==null&&"+Card("first")+"===null");
            That((await q.Eval(Card("first")+"!==null&&"+Card("second")+"!==null"))!.GetValue<bool>(), "Personal search leaked to another browser");
            await p.Fill(E("home-card-search"),"no such project");await p.Wait("!"+E("home-card-empty")+".hidden");
            That((await p.Eval("homeCalls.length===0"))!.GetValue<bool>()&&!Directory.Exists(cards),"Search made a server request or card write");
            await p.Click(E("home-card-search-clear"));await p.Wait(Card("first")+"!==null");
            await p.Click(Card("first")+".querySelector('[data-card-settings]')");
            await p.Fill(E("home-card-name"),"별의 공장");await p.Fill(E("home-card-description"),"Crystal workshop");
            await p.Fill(E("home-card-glyph"),"AB");await p.Click(E("home-card-save"));
            await p.Wait(E("home-card-status")+".textContent.includes('하나')&&cardSettings!==null");
            That(!Directory.Exists(cards),"Invalid draft icon created shared storage");
            await p.Click(D("#home-card-icons [aria-label='👑 아이콘']"));
            await p.Click(E("home-card-save"));await ConfirmCard(p,1,"👑");
            await p.Wait(Card("first")+".querySelector('.card-glyph').textContent==='👑'");
            var before=ReadObservedBytes(Path.Combine(cards,"confirmed.journal"));
            foreach(string invalid in new[]{"AB","<","\u0001","data:image/svg+xml;base64,PHN2Zz4="})
                That(await CardRequest(p,"first",1,invalid)==400,"Invalid arbitrary icon accepted");
            That(await CardRequest(p,"fresh",0,"👑",true)==400&&await CardRequest(p,"locked",0,"👑",true)==403,"Uncreated or locked listing removal accepted");
            That(before.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(cards,"confirmed.journal"))),"Refused icon/listing command changed journal");
            await q.Click(E("home-card-refresh"));await q.Wait("hostCards.get('first')?.version===1");
            await q.Fill(E("home-card-search"),"crYSTAL");await q.Wait(Card("first")+"!==null&&"+Card("second")+"===null");
            await q.Click(E("home-card-search-clear"));
            // The previous native picker allowed JPG/WebP. Normalize the
            // chosen real local raster to the same 128x128 WebP contract;
            // confirm actual decoded pixels/dimensions in the receiving UI.
            string jpeg=Path.Combine(tools.Root,"home-browser-icon.jpg");
            var data=(await p.Eval("(()=>{const c=document.createElement('canvas');c.width=42;c.height=28;const g=c.getContext('2d');g.fillStyle='#2390ad';g.fillRect(0,0,42,28);return c.toDataURL('image/jpeg',.9).split(',')[1]})()")).S();
            HostTools.WriteFixture(jpeg,Convert.FromBase64String(data));
            await p.Click(Card("first")+".querySelector('[data-card-settings]')");await p.ChooseFile("#home-card-file",jpeg);
            await p.Wait("cardSettings?.icon?.startsWith('data:image/webp;base64,')&&!cardSettings.pending");
            string rendered=(await p.Eval("cardSettings.icon")).S();await p.Click(E("home-card-save"));await ConfirmCard(p,2,rendered);
            await p.Wait(Card("first")+".querySelector('img')?.naturalWidth===128&&!"+Card("first")+".querySelector('img').hidden");
            await q.Click(E("home-card-refresh"));await q.Wait("hostCards.get('first')?.version===2&&"+Card("first")+".querySelector('img')?.naturalHeight===128");
            await Open(p,"first");await p.Wait(E("project-title")+".textContent==='별의 공장'&&"+E("project-title-icon")+".querySelector('img')?.naturalWidth===128");
            await Input(p,"first","81");await p.Eval("window.heldFirstFrame="+Frame("first")+";"+Inside("first","window.heldHomeCount="+field+".input"));
            // Explicit Build only, then hide while the host approval is
            // outstanding. The hidden row is derived from the live editor.
            await p.Click(E("build"));await p.Wait("editors.get('first').jobs.some(j=>j.state==='awaiting-approval')");
            string job=(await p.Eval("editors.get('first').jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(review["revision"].I()==0,"Private draft entered confirmed build");
            await p.Click(E("project-hide"));await p.Wait("selected===null&&!"+E("hidden-projects")+".hidden&&"+Hidden("first")+".textContent.includes('awaiting-approval')");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(Hidden("first")+".textContent.includes('completed')",120);
            await Open(p,"second");await Input(p,"second","82");await p.Click(E("project-hide"));
            await p.Wait(E("hidden-project-count")+".textContent==='(2)'&&"+Hidden("first")+"!==null&&"+Hidden("second")+"!==null");
            // Listing-only removal must be explicit, reversible and leave
            // the already opened project, drafts and jobs untouched.
            await p.Click(Card("first")+".querySelector('[data-card-listing]')");await p.Click(E("home-listing-cancel"));
            That(Frames(cards).Count==2,"Cancelled listing removal committed");
            await q.Click(Card("first")+".querySelector('[data-card-listing]')");
            await p.Click(Card("first")+".querySelector('[data-card-listing]')");await p.Click(E("home-listing-apply"));
            await p.Wait("cardSettings===null&&hostCards.get('first').value.omitted===true&&"+Card("first")+"===null&&"+Hidden("first")+"!==null");
            byte[] afterOmit=ReadObservedBytes(Path.Combine(cards,"confirmed.journal"));
            await q.Click(E("home-listing-apply"));await q.Wait("cardSettings?.omitted===true&&!cardSettings.sending&&"+E("home-card-status")+".textContent.includes('유지')");
            That(afterOmit.AsSpan().SequenceEqual(ReadObservedBytes(Path.Combine(cards,"confirmed.journal"))),"Stale listing proposal wrote another receipt");
            await q.Click(E("home-listing-cancel"));
            await q.Click(E("home-card-refresh"));await q.Wait("hostCards.get('first').value.omitted===true&&"+Card("first")+"===null&&"+E("home-omitted-count")+".textContent==='(1)'");
            await p.Click(Hidden("first"));await p.Wait("selected==='first'&&"+Frame("first")+"===heldFirstFrame");
            That((await p.Eval(Inside("first",field+".dirty&&"+field+".input===window.heldHomeCount&&"+field+".input.value==='81'")))!.GetValue<bool>(),"Hidden project reopened or lost draft");
            await p.Click(E("project-hide"));await p.Click(Hidden("second"));await p.Wait("selected==='second'&&"+Inside("second",field+".dirty&&"+field+".input.value==='82'"));
            await p.Click(E("project-hide"));
            That(Frames(sa).Count==0&&Frames(sb).Count==0,"Hide/listing operations changed confirmed project history");
            // Restore the card without touching the live editor or the
            // confirmed project revision.
            await q.Click(D("#home-omitted summary"));await q.Click(D("[data-restore-listing='first']"));await q.Click(E("home-listing-apply"));
            await q.Wait("cardSettings===null&&hostCards.get('first').version===4&&"+Card("first")+"!==null&&"+E("home-omitted")+".hidden");
            await p.Click(E("home-card-refresh"));await p.Wait("hostCards.get('first').version===4&&"+Card("first")+"!==null");
            // Explicit close only after cancelling each private field.
            foreach(string id in new[]{"first","second"})
            {
                await p.Click(Hidden(id));await p.Click(Inside(id,field+".reset"));await p.Wait(Inside(id,"!"+field+".dirty"));
                await p.Click(E("project-close"));await p.Wait("!editors.has("+J(id)+")");
            }
            await p.Wait(E("hidden-projects")+".hidden");await p.Fill(E("home-card-search"),"crystal");
            await p.Wait(Card("first")+"!==null&&"+Card("second")+"===null");
            That(Frames(cards).Count==4&&Frames(sa).Count==0&&Frames(sb).Count==0&&host.Results==1,"Unexpected confirmed Home or project changes");
            Same(a,oa);Same(b,ob);That(originalConfig.AsSpan().SequenceEqual(File.ReadAllBytes(config))&&!Directory.Exists(fresh)&&!Directory.Exists(locked),"Home changed original catalog or uncreated project");
        }
        await using(var host=await StartHome(config,port))
        {
            await Login(p,host);
            await p.Wait(E("home-card-search")+".value==='crystal'&&"+Card("first")+"!==null&&"+Card("second")+"===null");
            await p.Wait(Card("first")+".querySelector('img')?.naturalWidth===128&&"+E("home-omitted")+".hidden");
            That(host.Results==0&&Frames(cards).Count==4&&Frames(sa).Count==0&&Frames(sb).Count==0,"Restart unexpectedly wrote or built");
            Same(a,oa);Same(b,ob);
        }
        pass("actual Home title/description search and local persistence, native glyph and normalized JPEG icon, shared exact card authority, listing-only removal/cancel/restore and independent live hidden projects with confirmed Build and retained private drafts");
    }
}
