using System.Text;
using static Check;

sealed partial class Scenarios
{
    // Use the same filtered catalog and contextual command as an editor.
    async Task BrowseView(Page page,string id,bool separate=true,Func<string,string>? inside=null)
    {
        string Frame(string expression)=>inside?.Invoke(expression)??expression;
        string Element(string selector)=>Frame("document.querySelector("+J(selector)+")");
        if(inside is not null&&(await page.Eval(Element("#catalog-group")+".value")).S()!="")
            await page.Click(Element("#finder-areas [data-area='']"));
        await page.Fill(Element("#catalog-search"),id);
        if(inside is null)await page.PointerContextMenu(Element("[data-browse-id='"+id+"']"));
        else await page.Click(Element("[data-context-for='"+id+"']"));
        string item=Element("#context-menu [data-"+(separate?"view-instance":"project-view")+"='"+id+"']");
        await page.Wait(item+"!=null");
        if(inside is null){
            if(!separate&&!File.Exists(Path.Combine(tools.Evidence,"view-menu.png")))
                await page.Capture(Path.Combine(tools.Evidence,"view-menu.png"));
            await page.PointerClick(item);
        }
        else await page.Click(item);
        await page.Fill(Element("#catalog-search"),"");
    }

    public async Task ProjectViews()
    {
        string source=Path.Combine(tools.Root,"project-views"),store=source+"-store",other=source+"-other",otherStore=other+"-store";
        string dashboard=Id("Dashboard"),card=Id("Cardview"),details=Id("Details"),detailsObject=Id("Other"),obj=Id("Anchorone"),independent=Id("Anchortwo");
        const string external="Integrated.Lib::External",packView="Integrated.Lib::Externalview",template="Integrated.Lib::Tabletemplate";
        async Task Fixture(string root,string title,bool ambiguous)
        {
            await tools.Emit(root);
            Append(root,"project.cproj","""
                element Dashboard view "dashboard.celem";
                element Cardview view "cardview.celem";
                element Details view "details.celem";
                element Unsupportedview view "unsupportedview.celem";
                """);
            Append(root,"lib/pack.cpack","""
                element Tabletemplate view "tabletemplate.celem";
                element Externalview view "externalview.celem";
                element Viewcaption function "viewcaption.celem";
                element Viewcaptionbody implementation "viewcaptionbody.celem";
                """);
            Write(root,"lib/tabletemplate.celem",$"view {template} {{ value editorName = \"Reusable table\"; value editorWindow = \"element-view-table\"; }}");
            Write(root,"lib/externalview.celem",$"view {packView} {{ use object {external}; value editorName = \"Pack data\"; value editorWindow = \"element-view-card\"; }}");
            Write(root,"dashboard.celem",$"view {dashboard} extends {template} {{ use object {obj}; value editorName = {J(title)}; // retained native comment\n value editorMain = \"element-view-card\"; }}");
            Write(root,"cardview.celem",$"view {card} {{ use object {obj}; value editorName = \"Other presentation\"; value editorWindow = \"element-view-card\";{(ambiguous?" value editorMain = \"element-view-table\";":"")} }}");
            Write(root,"details.celem",$"view {details} extends {template} {{ use object {detailsObject}; value editorName = \"Independent details\"; }}");
            Write(root,"unsupportedview.celem",$"view {Id("Unsupportedview")} {{ use object {obj}; value editorName = \"Unsupported script\"; value editorWindow = \"external-script\"; }}");
            Write(root,"lib/viewcaption.celem","function Integrated.Lib::Viewcaption () -> string { provide Integrated.Lib::Viewcaption with Integrated.Lib::Viewcaptionbody; }");
            Write(root,"lib/viewcaptionbody.celem","implementation Integrated.Lib::Viewcaptionbody for Integrated.Lib::Viewcaption () -> string { body common \"viewcaption.csbody\"; }");
            Write(root,"lib/viewcaption.csbody","return \"pack-view-caption\";");
            Append(root,"start.celem",$"use view {dashboard};");
            Append(root,"start-body.celem","import Integrated.Lib::Viewcaption as Viewcaption () -> string;");
            var body=File.ReadAllText(Path.Combine(root,"start.csbody"));
            Write(root,"start.csbody",body.Replace("return 0;","Console.WriteLine(calls.Viewcaption.Invoke()); return 0;",StringComparison.Ordinal));
        }
        await Fixture(source,"Project dashboard 한글",false);await Fixture(other,"Different project",true);
        var original=Snapshot(source);var otherOriginal=Snapshot(other);
        var (digest,_)=await tools.Inspect(source,store);var (otherDigest,_)=await tools.Inspect(other,otherStore);
        string Mode(string id)=>"windows.get("+J(id)+")?.properties.dataset.viewLayout";
        Task Menu(Page page,string id)=>BrowseView(page,id,false);
        int port;await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            await p.Wait(Mode(obj)+"==='element-view-card'");await q.Wait(Mode(obj)+"==='element-view-card'");await r.Wait(Mode(obj)+"==='element-view-card'");
            That((await p.Eval("windows.get("+J(obj)+").viewToolbar.textContent.includes('Project dashboard 한글')"))!.GetValue<bool>(),"Inherited native View opening title lost");
            That((await limited.Eval("!document.querySelector('[data-project-view],[data-view-instance]')&&availableProjectViews().length===0&&projectViews.length===0"))!.GetValue<bool>(),"Unauthorized View/target metadata granted");
            That((await p.Eval("availableProjectViews().some(v=>v.id==="+J(dashboard)+"&&v.template==="+J(template)+")&&!availableProjectViews().some(v=>v.id==="+J(Id("Unsupportedview"))+")"))!.GetValue<bool>(),"Pack template or unsupported renderer boundary");
            await p.Open(independent);await p.Input(independent,"Count","89");await p.Input(obj,"Count","15");
            await p.Eval("window.retainedViewInput="+Page.State(obj,"Count")+".input");
            await Monitor(p);
            await p.Fill("document.querySelector('#catalog-search')","Project dashboard 한글");
            await p.Wait("!!document.querySelector('[data-context-for="+J(dashboard)+"]')");
            That((await p.Eval("!document.querySelector('#project-views,#project-view-menu')"))!.GetValue<bool>(),"Duplicate menu");
            await Menu(p,dashboard);await p.Wait(Mode(obj)+"==='element-view-table'");
            That((await p.Eval(Page.State(obj,"Count")+".input===window.retainedViewInput&&window.retainedViewInput.value==='15'&&"+Page.State(obj,"Count")+".dirty&&recorded.length===0"))!.GetValue<bool>(),"View layout switch replaced draft or sent server state");
            // A second instance of the same pack layout borrows another
            // object's independently versioned native controls.
            await Menu(p,details);await q.Open(detailsObject);await p.Wait(Mode(detailsObject)+"==='element-view-table'");
            await p.Save(detailsObject,"Name","프로젝트별 View","프로젝트별 View");
            await q.Confirm(detailsObject,"Name","프로젝트별 View");
            await p.Save(detailsObject,"Flag","true",true);await q.Confirm(detailsObject,"Flag",true);
            That((await p.Eval(Page.State(obj,"Count")+".input===window.retainedViewInput&&"+Page.State(obj,"Count")+".dirty&&"+Page.State(independent,"Count")+".dirty"))!.GetValue<bool>(),"Independent View instance lost unrelated drafts");
            await q.Input(obj,"Count","17");await Rebut(p,q,obj,"Count",obj,"Count",store);
            That((await p.Eval(Page.State(obj,"Count")+".dirty&&"+Page.State(independent,"Count")+".dirty"))!.GetValue<bool>(),"Rebut lost View/independent draft");
            await q.Button(obj,"Count","초안 취소");
            await Menu(p,card);await p.Wait(Mode(obj)+"==='element-view-card'");
            await p.Click("windows.get("+J(obj)+").viewToolbar.querySelector('[data-universal-view]')");
            That((await p.Eval("!"+Mode(obj)+"&&"+Page.State(obj,"Count")+".input===window.retainedViewInput&&window.retainedViewInput.value==='15'"))!.GetValue<bool>(),"Universal fallback replaced draft");
            await Menu(p,dashboard);await p.Wait(Mode(obj)+"==='element-view-table'");
            await p.Button(obj,"Count");await p.Confirm(obj,"Count",15);await q.Confirm(obj,"Count",15);await r.Confirm(obj,"Count",15);
            That((await r.Eval(Page.State(obj,"Count")+".input.disabled"))!.GetValue<bool>(),"Reader could edit through View");
            await Menu(r,packView);await r.Wait(Mode(external)+"==='element-view-card'");
            That((await r.Eval("[...windows.get("+J(external)+").fields.values()].every(f=>!f.canWrite)"))!.GetValue<bool>(),"Dependency View became writable");
            await p.Click("windows.get("+J(obj)+").viewToolbar.querySelector('button')");
            await p.Wait("windows.has("+J(dashboard)+")");
            That((await p.Eval(Page.State(dashboard,"$definition")+".input.disabled"))!.GetValue<bool>(),"Native View declaration bypassed readonly admission");
            // Two independent presentation instances edit exactly the same
            // canonical object using one local draft, even with Universal closed.
            async Task<string> NewInstance(string view)
            {
                var before=(await p.Eval("[...viewInstances.keys()]"))!.AsArray().Select(x=>x.S()).ToHashSet();
                await BrowseView(p,view);
                await p.Wait("viewInstances.size==="+(before.Count+1));
                return (await p.Eval("[...viewInstances.keys()].find(id=>!"+J(before.ToArray())+".includes(id))")).S();
            }
            int beforeInstances=(await p.Eval("recorded.length")).I();
            string first=await NewInstance(dashboard),second=await NewInstance(card);
            That((await p.Eval("recorded.length==="+beforeInstances))!.GetValue<bool>(),"Opening cached independent Views sent server state");
            string Mirror(string instance,string field)=>"viewInstances.get("+J(instance)+").mirrors.get("+J(field)+")";
            await p.Fill(Mirror(first,"Count")+".input","28");
            That((await p.Eval(Mirror(second,"Count")+".input.value==='28'&&"+Page.State(obj,"Count")+".input===window.retainedViewInput"))!.GetValue<bool>(),"Independent presentations did not share exact draft");
            await p.Click("[...windows.get("+J(obj)+").header.querySelectorAll('button')].find(button=>button.textContent==='닫기')");
            await p.Wait("!windows.has("+J(obj)+")");
            await q.Input(obj,"Count","31");await q.Button(obj,"Count");
            await p.Wait("!"+Mirror(second,"Count")+".actions.get('deny').hidden");
            var beforeRebut=Frames(store).Count;await p.Click(Mirror(second,"Count")+".actions.get('deny')");
            await q.Wait("!"+Page.State(obj,"Count")+".pending");That(Frames(store).Count==beforeRebut,"Alias rebut unexpectedly committed data");
            await q.Button(obj,"Count","초안 취소");
            await p.Click(Mirror(first,"Count")+".actions.get('save')");
            await q.Confirm(obj,"Count",28);
            await p.Wait(Mirror(second,"Count")+".input.value==='28'&&!documents.get("+J(obj)+").fields.get('Count').dirty");
            // The same declared View setting is a native, versioned grouped
            // edit; menu and alias title change only after durable confirmation.
            const string settings="$view-settings";
            await q.Open(dashboard);await r.Open(dashboard);
            string Settings(Page page,string id,string part)=>Page.Field(id,settings)+".querySelector('[data-part="+J(part)+"]')";
            await p.Fill(Settings(p,dashboard,"view-name"),"Renamed dashboard 한글");
            await p.Fill(Settings(p,dashboard,"view-menu"),"element-view-card");
            That((await q.Eval("availableProjectViews().some(v=>v.title==='Project dashboard 한글')"))!.GetValue<bool>(),"Unsaved View metadata leaked");
            await q.Fill(Settings(q,dashboard,"view-name"),"Peer unsaved metadata");await Rebut(p,q,dashboard,settings,dashboard,settings,store);
            That((await p.Eval(Page.State(dashboard,settings)+".dirty"))!.GetValue<bool>(),"View settings rebut lost draft");
            await q.Button(dashboard,settings,"초안 취소");
            await p.Button(dashboard,settings);await p.Wait("!"+Page.State(dashboard,settings)+".pending&&!"+Page.State(dashboard,settings)+".dirty");
            await q.Wait("availableProjectViews().some(v=>v.title==='Renamed dashboard 한글'&&v.renderer==='element-view-card')");
            await p.Wait("viewInstances.get("+J(first)+").title.textContent.includes('Renamed dashboard 한글')&&viewInstances.get("+J(first)+").properties.dataset.viewLayout==='element-view-card'");
            That((await r.Eval(Page.State(dashboard,settings)+".input.disabled"))!.GetValue<bool>(),"Reader can author View settings");
            await p.Open(details);
            await p.Fill(Settings(p,details,"view-main"),"element-view-table");
            await p.Button(details,settings);await p.Wait("!"+Page.State(details,settings)+".pending&&"+Page.State(details,settings)+".dirty");
            That(Frames(store).Count==5,"Competing opening View silently replaced the current assignment");
            await p.Button(details,settings,"초안 취소");
            await p.Fill(Settings(p,dashboard,"view-main"),"@inherit");await p.Button(dashboard,settings);
            await p.Wait("!"+Page.State(dashboard,settings)+".pending&&!"+Page.State(dashboard,settings)+".dirty");
            await p.Fill(Settings(p,details,"view-main"),"element-view-table");await p.Button(details,settings);
            await p.Wait("!"+Page.State(details,settings)+".pending&&!"+Page.State(details,settings)+".dirty");
            await q.Wait("availableProjectViews().some(v=>v.id==="+J(details)+"&&v.opening==='element-view-table')");
            await using(var fresh=await Login(server,"reader"))await fresh.Wait(Mode(detailsObject)+"==='element-view-table'");
            // Reopen Universal alongside the aliases; they remain separate
            // geometry and presentation, but still one source row.
            await p.Open(obj);await p.Wait(Page.State(obj,"Count")+".saved.value===28");
            await p.Open(card);await p.Fill(Settings(p,card,"view-menu"),"@none");await p.Button(card,settings);
            await p.Wait("!"+Page.State(card,settings)+".pending&&!"+Page.State(card,settings)+".dirty");
            await p.Wait("!availableProjectViews().some(v=>v.id==="+J(card)+")&&viewInstances.get("+J(second)+").mirrors.size===0");
            That((await p.Eval("viewInstances.get("+J(second)+").instanceStatus.textContent.includes('Universal')&&"+Page.State(obj,"Count")+".input===window.retainedViewInput"))!.GetValue<bool>(),"Disabled View did not safely fall back with canonical draft intact");
            await p.Fill(Settings(p,card,"view-menu"),"element-view-card");await p.Button(card,settings);
            await p.Wait("!"+Page.State(card,settings)+".pending&&!"+Page.State(card,settings)+".dirty");
            await p.Wait(Mirror(second,"Count")+"?.input.value==='28'");
            await p.Button(independent,"Count","초안 취소");await TargetOnly(p);
            That(Frames(store).Count==9,"Presentation or rebuttal committed additional values");Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal)&&
                    !log.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"View/menu/Save compiled or reopened original files");
            }
            await p.Click("document.querySelector('#disconnect')");await p.Wait("document.querySelector('#workspace').hidden");
        }
        await using(var server=await tools.Server(source,store,digest,resume:true,port:port))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("viewInstances.size===2&&openingIds.size===0&&windows.has("+J(obj)+")");
            await p.Confirm(obj,"Count",28);
            That((await p.Eval("[...viewInstances.values()].every(instance=>instance.source===documents.get("+J(obj)+")&&instance.mirrors.get('Count').field.saved.value===28)"))!.GetValue<bool>(),"Restored aliases diverged from confirmed canonical document");await p.Confirm(detailsObject,"Name","프로젝트별 View");await p.Confirm(detailsObject,"Flag",true);
        }
        await using(var server=await tools.Server(other,otherStore,otherDigest))
        {
            await using var fresh=await Login(server,"writerA");
            await fresh.Wait("openingIds.size===0");
            That((await fresh.Eval("windows.size===0&&projectViews.every(view=>!view.opening)&&availableProjectViews().some(view=>view.title==='Different project')"))!.GetValue<bool>(),"Ambiguous opening not Universal or project identities mixed");
            await Monitor(fresh);
            await fresh.Eval("Promise.all([openViewInstance("+J(dashboard)+"),openViewInstance("+J(card)+")])");
            await fresh.Wait("viewInstances.size===2");
            That((await fresh.Eval("[...viewInstances.values()].every(instance=>instance.source===documents.get("+J(obj)+"))&&recorded.filter(r=>r.path==='/api/read').length===1"))!.GetValue<bool>(),"Concurrent same-object View openings duplicated model/read");
            await Menu(fresh,dashboard);await fresh.Wait(Mode(obj)+"==='element-view-table'");await fresh.Confirm(obj,"Count",3);Same(other,otherOriginal);
        }
        // Run is still a separate, exact operator-approved execution. The
        // original pack compiler/linker consumes the native View reachability
        // and reusable pack function on the isolated confirmed source tree.
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="views",label="Project views",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        await using(var host=await StartHome(config))
        await using(var home=await browser.NewPage(host.Url))
        {
            await home.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
            await home.Fill("document.querySelector('#home-token')",host.Token);await home.Click("document.querySelector('#home-connect')");
            await home.Wait("!document.querySelector('#catalog').hidden");await home.Click("document.querySelector('[data-open-project=views]')");
            await home.Wait("editors.get('views')?.ready===true");
            await home.Click("document.querySelector('#run')");
            await home.Wait("editors.get(selected).jobs.some(j=>j.state==='awaiting-approval')");
            string job=(await home.Eval("editors.get(selected).jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(review["revision"].I()==9&&host.Results==0,"View executed before explicit approval");
            await host.Command("approve "+job+" "+review["approval"].S());
            await home.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",120);
            var outcome=await home.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(job)+")");
            That(outcome?["state"].S()=="completed","Native View project Build failed: "+outcome?.ToJsonString());
            await home.Wait("jobLogs.get("+J(job)+")?.includes('pack-view-caption')");
        }
        var receipt=await Build(store,9,digest,"portable");
        try
        {
            string output=receipt["output"].S();
            string native=File.ReadAllText(Path.Combine(output,"dashboard.celem"));
            That(native.Contains("Renamed dashboard",StringComparison.Ordinal)&&native.Contains("element-view-card",StringComparison.Ordinal)&&!native.Contains("editorMain",StringComparison.Ordinal)&&native.Contains("// retained native comment",StringComparison.Ordinal),"Native View name/menu/clear not materialized");
            That(File.ReadAllText(Path.Combine(output,"details.celem")).Contains("editorMain = \"element-view-table\";",StringComparison.Ordinal),"Native opening assignment not materialized");
            That(File.ReadAllBytes(Path.Combine(source,"lib/tabletemplate.celem")).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(output,"lib/tabletemplate.celem"))),"Dependency template changed");
        }finally{DeleteBuild(receipt,tools.BuildTemp);}
        Same(source,original);That(Frames(store).Count==9,"Run changed confirmed data");
        pass("native project View template and revisioned declaration settings, independent same-object presentation instances sharing one draft, peer rebut/Save, current menu and opening assignment, readonly/project isolation, restart and explicit pack Build/Run");
    }
}
