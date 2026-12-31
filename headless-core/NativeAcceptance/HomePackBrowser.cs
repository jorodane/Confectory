using static Check;

sealed partial class Scenarios
{
    public async Task HomePackBrowser()
    {
        const string ns="Integrated.Lib",body=ns+"::ExternalBody",key="body:common";
        string config=Path.Combine(tools.Root,"pack-browser.json"),candidate=Path.Combine(tools.Root,"local-input");
        Directory.CreateDirectory(candidate);
        Write(candidate,"pack.cpack","pack Local.Other version \"1\" {}");
        var projects=new List<object>();
        string Root(string id)=>Path.Combine(tools.Root,"pack-"+id);
        string Store(string id)=>Root(id)+"-store";
        foreach(string id in new[]{"origin","alpha","beta"})
        {
            string root=Root(id),store=Store(id);
            await tools.Emit(root);
            Directory.CreateDirectory(Path.Combine(root,"idle"));
            Append(root,"project.cproj","registry Idle.Lib \"idle/pack.cpack\";");
            string version=id=="origin"?"2":id=="alpha"?"10":"1";
            Write(root,"idle/pack.cpack","pack Idle.Lib version \""+version+"\" { element Start function \"start.celem\"; element StartBody implementation \"body.celem\"; }");
            Write(root,"idle/start.celem","function Idle.Lib::Start () -> int { provide Idle.Lib::Start with Idle.Lib::StartBody; }");
            Write(root,"idle/body.celem","implementation Idle.Lib::StartBody for Idle.Lib::Start () -> int { body common \"start.csbody\"; }");
            Write(root,"idle/start.csbody","return 0;");
            bool managed=id!="origin",authoring=id=="beta";
            var(approval,_)=authoring?await tools.Inspect(root,store,["--integrated","--managed-packs="+ns,"--managed-authoring"]):
                managed?await tools.Inspect(root,store,["--integrated","--managed-packs="+ns]):await tools.Inspect(root,store);
            projects.Add(new{id,label="Twin",root,store,projectFile=Path.Combine(root,"project.cproj"),approval,
                managedPacks=managed?ns:null,managedAuthoring=authoring,configurationPack=managed?null:"Local.Other",
                localPacks=managed?null:new[]{new{id="local-preview",root=candidate,packFile=Path.Combine(candidate,"pack.cpack")}}});
        }
        File.WriteAllText(config,J(new{projects}));
        var sources=new[]{"origin","alpha","beta"}.ToDictionary(Root,id=>Snapshot(Root(id)));
        var input=Snapshot(candidate);
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Inside(string id,string expr)=>Q("iframe[data-project="+id+"]")+".contentWindow.eval("+J(expr)+")";
        string Beta(string expr)=>Inside("beta",expr);
        string Item(string id,string name=ns)=>Q("[data-pack-project='"+id+"'][data-pack-name='"+name+"']");
        string field=Page.State(body,key),other=Id("Anchorone"),draft=Page.State(other,"Count");
        async Task Search(Page p,string text)
        {
            await p.Fill(Q("#home-pack-search"),text);await p.Click(Q("#home-pack-submit"));
        }
        async Task CheckView(Page p,string condition,string message)=>That((await p.Eval(condition))!.GetValue<bool>(),message);
        string picked=Item("beta")+"?.getAttribute('aria-pressed')==='true'";
        const string localPage="$('home-pack-local').getAttribute('aria-pressed')==='true'&&$('home-pack-page').textContent==='2 / 2'&&$('home-pack-sort').value==='name'&&$('home-pack-search').value==='pending'&&$('home-pack-status').textContent.includes('Twin')";
        const string favoriteTab="$('home-pack-favorite').getAttribute('aria-pressed')==='true'";
        const string marked="$('home-pack-star')?.getAttribute('aria-pressed')==='true'";
        async Task Star(Page p,string project,string name=ns)
        {
            await p.Click(Item(project,name));await CheckView(p,"$('home-pack-star')?.getAttribute('aria-pressed')==='false'","Wrong favorite before add");
            await p.Click(Q("#home-pack-star"));await p.Wait(marked);
        }
        async Task Login(Page p,HomeHost host)
        {
            await p.Navigate(host.Url);await p.Wait("typeof $('home-connect')?.onclick==='function'");
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!$('catalog').hidden");
        }
        async Task Connect(Page p,string id)
        {
            await p.Click(Q("[data-pack-connect="+id+"]"));await p.Wait("editors.get("+J(id)+")?.ready&&selected==="+J(id));
            await p.Click(Q("#home-pack-return"));await p.Wait(Item(id)+"!==null");
        }
        async Task Edit(Page p)
        {
            await p.Click(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await p.Click(Q("#home-pack-edit"));await p.Wait("selected==='beta'&&"+Beta("activePanel==="+J(body)+"&&!"+field+".input.disabled"));
        }
        async Task Save(Page p,int revision,string value)
        {
            await p.Click(Beta(field+".save"));
            await p.Wait(Beta(field+".saved.value==="+J(value)+"&&!"+field+".dirty&&!"+field+".pending"));
            var frames=Frames(Store("beta"));
            var changes=frames.Last().Commit["Changes"]!.AsArray();
            That(frames.Count==revision&&changes.Count==1&&changes[0]!["Target"]!["ObjectId"].S()==body&&
                changes[0]!["Target"]!["FieldId"].S()==key&&changes[0]!["Value"].S()==value,"Expected exact managed declaration delta");
        }
        string original;
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");
            await Login(p,host);
            await p.Click(Q("#home-packs-tab"));await Search(p,ns);
            That((await p.Eval("editors.size===0&&!$('home-pack-list').children.length&&(async()=> (await fetch('/home/pack-list?id=alpha')).status===401&& (await fetch('/home/pack-list?id=alpha',{headers:{Authorization:'Bearer '+homeToken}})).status===404)()"))!.GetValue<bool>()&&
                !Directory.Exists(Store("alpha")),"Cold pack search initialized an editor or disclosed a protected slot");
            await p.Click(Q("#home-projects-tab"));await p.Click(Q("#project-list [data-open-project=origin]"));
            await p.Wait("editors.get('origin')?.ready");
            if((await p.Eval(Inside("origin","$('finder').hidden")))!.GetValue<bool>())
                await FlowPointer(p,Inside("origin","$('finder-toggle')"),"open Finder");
            string parked=Id("Anchortwo"),parkedField=Page.State(parked,"Count");
            await p.Fill(Inside("origin",Q("#catalog-search")),"Anchortwo");
            await p.Click(Inside("origin",Q("[data-browse-id='"+parked+"']")));
            await p.Fill(Inside("origin",parkedField+".input"),"82");
            await p.Click(Inside("origin",Q("[data-id='"+parked+"'] .panel-actions button:last-child")));
            await p.Wait(Inside("origin","!windows.has("+J(parked)+")&&documents.get("+J(parked)+").fields.get('Count').dirty"));
            await p.Fill(Inside("origin",Q("#catalog-search")),"Anchorone");
            await p.Click(Inside("origin",Q("[data-browse-id='"+other+"']")));
            await p.Wait(Inside("origin","activePanel==="+J(other)));
            await p.Fill(Inside("origin",draft+".input"),"81");
            await p.Click(Q("#home-button"));await p.Click(Q("#home-packs-tab"));await p.Wait(Item("origin")+"!==null");
            await p.Click(Item("origin"));
            That((await p.Eval("!$('home-pack-edit')&&$('home-pack-detail').innerText.includes('읽기 전용')"))!.GetValue<bool>(),"External dependency exposed edit");
            await Search(p,"Idle.Lib");await p.Click(Item("origin","Idle.Lib"));
            That((await p.Eval("!$('home-pack-edit')&&$('home-pack-detail').innerText.includes('등록만')"))!.GetValue<bool>(),"Idle registry exposed edit");
            await Search(p,"local-preview");await p.Click(Item("origin","local-preview"));
            That((await p.Eval("!$('home-pack-edit')&&$('home-pack-detail').innerText.includes('가져오기 후보')&&(async()=>!JSON.stringify(await request('/home/pack-list?id=origin')).includes('pack.cpack'))()"))!.GetValue<bool>(),"Candidate exposed write or source path");
            await CheckView(p,"!$('home-pack-star')","Import candidate treated as a registered pack");
            await Search(p,ns);
            await Connect(p,"alpha");await Connect(p,"beta");
            await Search(p,"");
            await p.Click(Q("#home-pack-next"));await p.Wait("$('home-pack-page').textContent==='2 / 2'");
            await p.Click(Q("#home-pack-prev"));await Search(p,ns);
            await Star(p,"beta");
            await p.Click(Item("alpha"));await CheckView(p,"!("+marked+")","Same-name alpha inherited beta star");
            await p.Click(Q("#home-pack-favorite"));
            await CheckView(p,picked+"&&$('home-pack-list').children.length===1&&!"+Item("alpha"),"Star included a namesake");
            await p.Click(Q("#home-pack-star"));await p.Wait("!$('home-pack-list').children.length&&$('home-pack-detail').hidden");
            await p.Click(Q("#home-pack-local"));
            foreach(string project in new[]{"origin","alpha","beta"})await Star(p,project);
            foreach(string pack in new[]{"Idle.Lib","Confectory.Build.DotNet"}){
                await Search(p,pack);
                foreach(string project in new[]{"origin","alpha","beta"})await Star(p,project,pack);
            }
            await p.Click(Q("#home-pack-favorite"));await Search(p,"Twin");await p.Fill(Q("#home-pack-sort"),"name");
            await p.Click(Item("origin","Idle.Lib"));
            await CheckView(p,"!$('home-pack-edit')&&$('home-pack-detail').innerText.includes('등록만')","Star exposed registry write");
            await p.Click(Q("#home-pack-next"));await p.Click(Item("origin"));
            await CheckView(p,"!$('home-pack-edit')&&$('home-pack-list').children.length===3","External favorite writable or wrong page");
            await p.Click(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await p.Fill(Q("#home-pack-search"),"favorite pending");
            string favoritePage=favoriteTab+"&&"+picked+"&&"+marked+"&&$('home-pack-page').textContent==='2 / 2'&&$('home-pack-declaration').value==="+J(body)+"&&$('home-pack-search').value==='favorite pending'&&$('home-pack-status').textContent.includes('Twin')&&$('home-pack-sort').value==='name'";
            await p.Click(Q("#home-pack-edit"));await p.Wait("selected==='beta'&&"+Beta("activePanel==="+J(body)));
            // Settings borrows the same browser, with no other open project's
            // same-name rows or unapplied Home search and no implicit writes.
            await p.PointerClick(Q("#project-title"));await p.PointerClick(Q("#settings-toggle"));
            await p.PointerClick(Q("#settings-packs"));
            await p.Wait(Item("beta")+"&&$('home-pack-installed').getAttribute('aria-pressed')==='true'");
            await CheckView(p,"$('project-pack-browser').contains($('home-packs'))&&!"+Item("origin")+"&&!"+Item("alpha")+"&&!"+Item("beta","Idle.Lib")+"&&!$('home-pack-search').value","Installed list crossed scopes");
            await p.PointerClick(Q("#home-pack-local"));await p.Wait(Item("beta","Idle.Lib")+"!==null");
            await p.PointerClick(Item("beta","Idle.Lib"));
            await CheckView(p,"!$('home-pack-edit')","Unused pack became editable");
            await p.PointerClick(Q("#home-pack-favorite"));await Search(p,ns);
            await p.PointerClick(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await p.Capture(Path.Combine(tools.Evidence,"pack-settings.png"));
            await p.Eval(Beta("window.managedInput="+field+".input"));
            await p.PointerClick(Q("#home-pack-edit"));
            await p.Wait("$('project-settings').hidden&&"+Beta("activePanel==="+J(body)+"&&managedInput==="+field+".input"));
            await p.Capture(Path.Combine(tools.Evidence,"pack-document.png"));
            Console.WriteLine("PACK one browser, project-only installed/unused/favorite, live managed document retained");
            await p.Click(Q("#home-pack-return"));await p.Wait(picked);
            await CheckView(p,favoritePage+"&&document.activeElement==="+Item("beta"),"Favorite did not return to exact pack, declaration and page");
            await p.Click(Q("#home-projects-tab"));await p.Click(Q("#home-packs-tab"));await p.Wait(picked);
            await CheckView(p,favoritePage,"Favorite state lost on reopen");
            await p.Click(Q("#home-pack-star"));await p.Wait("!"+Item("beta")+"&&$('home-pack-detail').hidden");
            await CheckView(p,Item("alpha")+"!==null&&!$('home-pack-edit')&&!$('home-pack-list').querySelector('[aria-pressed=true]')","Unstar opened a namesake");
            await p.Click(Q("#home-pack-local"));await Search(p,ns);await Star(p,"beta");
            That(Frames(Store("beta")).Count==0&&Frames(Store("alpha")).Count==0&&Frames(Store("origin")).Count==0,"Stars wrote project history");
            await Search(p,"NotPresent");await CheckView(p,"!$('home-pack-list').children.length&&$('home-pack-detail').hidden&&$('home-pack-prev').disabled&&$('home-pack-next').disabled","Empty search retained an action");
            await Search(p,"Twin");
            string order="[...$('home-pack-list').children].map(b=>b.dataset.packProject+'/'+b.dataset.packName).join(',')";
            string configured=(await p.Eval(order)).S();
            await p.Fill(Q("#home-pack-sort"),"version");
            await CheckView(p,order+".startsWith('alpha/Idle.Lib,origin/Idle.Lib,')","Versions 10 and 2 were not sorted numerically");
            await p.Fill(Q("#home-pack-sort"),"default");
            await CheckView(p,order+"==="+J(configured),"Changed host order");
            await p.Fill(Q("#home-pack-sort"),"name");
            await CheckView(p,order+".startsWith('origin/Confectory.Build.DotNet,alpha/Confectory.Build.DotNet,beta/Confectory.Build.DotNet,origin/Idle.Lib,')","Name sort or tie order incorrect");
            await p.Click(Q("#home-pack-next"));await p.Click(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await p.Fill(Q("#home-pack-search"),"pending");
            await CheckView(p,localPage+"&&"+picked,"Typing applied an unfinished search");
            await p.Eval("$('home-pack-local').focus()");await p.KeyPress("ArrowRight","ArrowRight",39);
            await CheckView(p,"document.activeElement===$('home-pack-favorite')&&"+favoriteTab,"Keyboard skipped favorite tab");
            await p.KeyPress("ArrowRight","ArrowRight",39);
            await CheckView(p,"document.activeElement===$('home-pack-mine')&&!$('home-pack-star')&&!$('home-pack-search').value&&$('home-pack-sort').value==='default'","Keyboard tab or independent defaults lost");
            await Search(p,"integrated.lib");await p.Fill(Q("#home-pack-sort"),"version");
            That((await p.Eval("!"+Item("origin")+"&&$('home-pack-list').children.length===2&&"+Item("alpha")+".textContent!=="+Item("beta")+".textContent"))!.GetValue<bool>(),"Ambiguous managed projection");
            await p.Click(Item("alpha"));
            That((await p.Eval("[...$('home-pack-declaration').options].some(o=>o.value==='Integrated.Lib::External')&&! [...$('home-pack-declaration').options].some(o=>o.value==="+J(body)+")"))!.GetValue<bool>(),"Managed data-only pack gained body editing");
            await p.Eval("$('home-pack-mine').focus()");await p.KeyPress("ArrowLeft","ArrowLeft",37);
            await CheckView(p,"document.activeElement===$('home-pack-favorite')","Reverse tab order");
            await p.KeyPress("ArrowLeft","ArrowLeft",37);
            await CheckView(p,localPage+"&&"+picked+"&&$('home-pack-declaration').value==="+J(body),"Tab switch lost exact local declaration");
            await p.Click(Q("#home-pack-edit"));await p.Wait("selected==='beta'&&"+Beta("activePanel==="+J(body)+"&&!"+field+".input.disabled"));
            original=(await p.Eval(Beta(field+".saved.value"))).S();
            await p.Fill(Beta(field+".input"),"return 71;");
            await p.Click(Q("#home-pack-return"));await p.Wait(Item("beta")+"?.getAttribute('aria-pressed')==='true'");
            await CheckView(p,localPage+"&&document.activeElement==="+Item("beta")+"&&$('home-pack-declaration').value==="+J(body),"Lost second page or focus on draft return");
            await p.Click(Q("#home-projects-tab"));await p.Click(Q("#home-packs-tab"));await p.Wait(picked);
            await CheckView(p,localPage+"&&$('home-pack-declaration').value==="+J(body),"Lost local list on reopen");
            await p.Click(Q("#home-pack-mine"));
            await CheckView(p,"$('home-pack-sort').value==='version'&&$('home-pack-search').value==='integrated.lib'&&"+Item("alpha")+".getAttribute('aria-pressed')==='true'","Managed view was overwritten");
            await Edit(p);await p.Click(Q("#home-pack-return"));await p.Wait(picked);
            That((await p.Eval("$('home-pack-search').value==='integrated.lib'&&$('home-pack-declaration').value==="+J(body)+"&&document.activeElement==="+Item("beta")))!.GetValue<bool>()&&Frames(Store("beta")).Count==0,"Return lost pack focus/query/selection or saved draft");
            await p.Click(Q("#home-pack-favorite"));await p.Click(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await p.Click(Q("#home-pack-edit"));await p.Wait("selected==='beta'&&"+Beta(field+".dirty&&"+field+".input.value==='return 71;'"));
            await Save(p,1,"return 71;");
            await p.Click(Q("#home-pack-return"));await p.Wait(picked);
            await CheckView(p,favoritePage,"Explicit Save lost favorite context");await Edit(p);
            await p.Click(Beta(field+".bodyUndo"));
            await p.Wait(Beta(field+".dirty&&"+field+".input.value==="+J(TextareaValue(original))));
            That(Frames(Store("beta")).Count==1,"Undo committed before Save");
            await Save(p,2,original);
            await p.Click(Q("#home-pack-return"));await p.Wait(Item("alpha")+"!==null");
            await CheckView(p,favoritePage,"Undo return lost favorite selection");
            await p.Click(Q("#home-pack-mine"));await p.Click(Item("alpha"));await p.Click(Q("#home-pack-favorite"));
            await Search(p,ns);await p.Click(Item("alpha"));await p.Eval(Inside("alpha","$('disconnect').onclick()"));
            await p.Click(Q("#home-pack-edit"));await p.Wait("$('home-pack-status').textContent.includes('편집 권한')");
            That((await p.Eval("selected===null&&!$('home-pack-edit')&&"+Item("beta")+"!==null"))!.GetValue<bool>(),"Expired editor redirected to same-name pack");
            await p.Click(Q("#home-pack-refresh"));await p.Wait(Item("beta")+"!==null");
            await CheckView(p,"!$('home-pack-edit')&&!$('home-pack-list').querySelector('[aria-pressed=true]')&&!"+Item("alpha"),"Refresh selected namesake after permission loss");
            await CheckView(p,favoriteTab+"&&"+Item("origin")+"!==null","Authority test left the favorites tab");
            await p.Click(Q("#home-pack-mine"));await CheckView(p,"!"+Item("alpha")+"&&!$('home-pack-edit')","Expired managed selection still present");
            await p.Click(Q("#home-pack-local"));await p.Wait(picked);
            await CheckView(p,localPage.Replace("2 / 2","1 / 2")+"&&$('home-pack-declaration').value==="+J(body)+"&&!"+Item("alpha"),"Local selection did not track remaining packs");
            await p.Click(Q("#home-pack-favorite"));await p.Click(Item("beta"));
            await p.Click(Q("#home-projects-tab"));await p.Click(Q("[data-card-listing=beta]"));await p.Click(Q("#home-listing-apply"));
            await p.Click(Q("#home-packs-tab"));await p.Wait(Item("origin")+"!==null");
            await CheckView(p,"!"+Item("beta")+"&&$('home-pack-detail').hidden&&!$('home-pack-edit')","Hidden project leaked into favorites");
            await p.Click(Q("#home-projects-tab"));await p.Click(Q("#home-omitted summary"));await p.Click(Q("[data-restore-listing=beta]"));await p.Click(Q("#home-listing-apply"));
            await p.Click(Q("#home-packs-tab"));await p.Wait(Item("beta")+"!==null");
            await CheckView(p,"$('home-pack-detail').hidden","Restored project stole selection");await p.Click(Item("beta"));
            await p.Click(Q("[data-editor=beta]"));await p.Click(Q("#project-close"));await p.Wait("!editors.has('beta')&&!$('catalog').hidden");
            await p.Click(Q("#home-packs-tab"));await p.Wait("$('home-pack-status').textContent.includes('이전 선택')");
            await CheckView(p,"!$('home-pack-edit')&&!$('home-pack-list').querySelector('[aria-pressed=true]')&&$('home-pack-detail').hidden","Closed project redirected to different pack");
            await CheckView(p,favoriteTab+"&&!"+Item("beta"),"Closed project still in favorites");
            await p.Click(Q("#home-pack-local"));await Search(p,ns);await CheckView(p,Item("origin")+"!==null&&!"+Item("beta")+"&&$('home-pack-page').textContent==='1 / 1'","Page did not reset on explicit submit");
            await p.Click(Q("[data-editor=origin]"));
            await p.Wait(Inside("origin","activePanel==="+J(other)+"&&"+draft+".dirty&&"+draft+".input.value==='81'&&$('catalog-search').value==='Anchorone'"));
            That(Frames(Store("origin")).Count==0&&Frames(Store("alpha")).Count==0,"Navigation wrote to unrelated project");
            await p.Click(Inside("origin",draft+".reset"));
            await p.Fill(Inside("origin",Q("#catalog-search")),"Anchortwo");
            await p.Click(Inside("origin",Q("[data-browse-id='"+parked+"']")));
            await p.Wait(Inside("origin",parkedField+".dirty&&"+parkedField+".input.value==='82'"));
            await p.Click(Inside("origin",parkedField+".reset"));
        }
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage("about:blank");await Login(p,host);
            await p.Click(Q("#home-packs-tab"));await Connect(p,"beta");await Edit(p);
            await p.Wait(Beta(field+".saved.value==="+J(original)+"&&!"+field+".dirty"));
            await p.Click(Q("#home-pack-return"));await p.Wait(picked);
            await p.Click(Q("#home-pack-mine"));await Search(p,"integrated.lib");await p.Fill(Q("#home-pack-sort"),"version");
            await p.Fill(Q("#home-pack-declaration"),body);await p.Fill(Q("#home-pack-search"),"unapplied");
            await p.Click(Q("[data-editor=beta]"));await p.Click(Q("#project-close"));await p.Wait("!editors.size");
            await Login(p,host);await p.Click(Q("#home-packs-tab"));
            await CheckView(p,"$('home-pack-mine').getAttribute('aria-pressed')==='true'&&$('home-pack-sort').value==='version'&&$('home-pack-search').value==='unapplied'&&$('home-pack-status').textContent.includes('integrated.lib')&&!editors.size&&!$('home-pack-edit')","Reload applied pending query or reopened a project");
            await Connect(p,"beta");await CheckView(p,"!$('home-pack-edit')&&$('home-pack-detail').hidden","Dropped selection came back on reconnect");
            await p.Click(Item("beta"));await p.Fill(Q("#home-pack-declaration"),body);
            await Login(p,host);await p.Click(Q("#home-packs-tab"));
            await CheckView(p,"!editors.size&&!$('home-pack-edit')&&$('home-pack-detail').hidden","Reload restored an unauthorized editor");
            await Connect(p,"alpha");
            await CheckView(p,"!$('home-pack-edit')&&$('home-pack-detail').hidden&&!$('home-pack-list').querySelector('[aria-pressed=true]')","A cold connection selected the namesake");
            await Connect(p,"beta");
            await CheckView(p,picked+"&&$('home-pack-declaration').value==="+J(body)+"&&$('home-pack-search').value==='unapplied'&&$('home-pack-sort').value==='version'","Explicit reconnection lost eligible pack or declaration");
            await p.Click(Q("#home-pack-local"));await Search(p,ns);await Star(p,"beta");
            await p.Click(Q("#home-pack-favorite"));await p.Fill(Q("#home-pack-declaration"),body);
            await Login(p,host);await p.Click(Q("#home-packs-tab"));
            await CheckView(p,favoriteTab+"&&!editors.size&&!$('home-pack-list').children.length&&$('home-pack-detail').hidden","Cold favorites exposed saved data");
            await p.Click(Q("[data-pack-connect=alpha]"));await p.Wait("editors.get('alpha')?.ready");
            await p.Click(Q("#home-pack-return"));await p.Wait("!$('home-pack-status').textContent.includes('확인 중')");
            await CheckView(p,"!$('home-pack-list').children.length&&!$('home-pack-edit')","Reconnected namesake appeared as a favorite");
            await Connect(p,"beta");await CheckView(p,picked+"&&"+marked+"&&$('home-pack-declaration').value==="+J(body),"Star or declaration lost on reload");
            That(Frames(Store("beta")).Count==2,"Reopen changed journal");
        }
        foreach(var entry in sources)Same(entry.Key,entry.Value);
        Same(candidate,input);
        pass("Home favorite add/remove, namesake isolation, missing authority, hidden/closed project and explicit reload, favorite page-two draft/Save/Undo return, Home pack search, cold slot isolation, registered-only/import/external read-only, identical project and pack names, six-row pages, numeric version/name/default sorts, pending and applied search, keyboard tabs, page-two edit return, reload and closed-project invalidation, cold namesake rejection then exact declaration reconnect, data-only vs authored editor, retained selection and open/closed drafts, exact Save and Undo deltas, expired session rejection, host restart and immutable sources");
    }
}
