using System.Text;
using static Check;

sealed partial class Scenarios
{
    async Task CompiledPackForms()
    {
        string source=Path.Combine(tools.Root,"compiled-pack-forms"),store=source+"-store",obj=Id("Anchorone"),other=Id("Anchortwo"),
            grid=Id("Gridform"),stack=Id("Stackform"),card=Id("Cardform"),independent=Id("Otherform"),
            template="Integrated.Lib::Gridtemplate",unsupported=Id("Unknowndraw");
        await tools.Emit(source);
        Append(source,"pair-schema.celem","field Name single general string; field Flag single general bool;");
        Append(source,"anchorone.celem","data Name = \"Original\"; data Flag = false;");
        Append(source,"anchortwo.celem","data Name = \"Independent\"; data Flag = false;");
        Append(source,"lib/pack.cpack","element Gridtemplate view \"gridtemplate.celem\";");
        Write(source,"lib/gridtemplate.celem",$"view {template} {{ value editorName = \"Reusable BaseUI form\"; value editorWindow = \"base-ui-grid\"; }}");
        Append(source,"project.cproj","""
            element Gridform view "grid.celem"; element Stackform view "stack.celem";
            element Cardform view "card.celem"; element Otherform view "other-form.celem";
            element Unknowndraw view "unknown-view.celem";
            """);
        Write(source,"grid.celem",$"view {grid} extends {template} {{ use object {obj}; value editorName = \"Pack grid\"; }}");
        Write(source,"stack.celem",$"view {stack} {{ use object {obj}; value editorName = \"Stack form\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"card.celem",$"view {card} {{ use object {obj}; value editorName = \"ElementView card\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"other-form.celem",$"view {independent} {{ use object {other}; value editorName = \"Independent form\"; value editorWindow = \"base-ui-grid\"; }}");
        Write(source,"unknown-view.celem",$"view {unsupported} {{ use object {obj}; value editorName = \"Unapproved function\"; value editorWindow = \"Confectory.BaseUI::Input\"; }}");
        Append(source,"start.celem",$"use view {grid}; use view {stack};");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string Row(string id)=>"viewInstances.get("+J(id)+")";
        string Form(string id)=>"nativeFormViews.get("+Row(id)+")";
        string Card(string id)=>"nativeElementViews.get("+Row(id)+")";
        string Mirror(string id,string field)=>Row(id)+".mirrors.get("+J(field)+")";
        async Task<string> Open(Page page,string view,bool form=true)
        {
            var before=(await page.Eval("[...viewInstances.keys()]"))!.AsArray().Select(x=>x.S()).ToArray();
            await page.Click("document.querySelector('#project-views')");
            await page.Click("document.querySelector('[data-view-instance="+J(view)+"]')");
            await page.Wait("viewInstances.size==="+(before.Length+1));
            string id=(await page.Eval("[...viewInstances.keys()].find(id=>!"+J(before)+".includes(id))")).S();
            await page.Wait(form?Form(id)+"?.result?.provider==='Confectory.BaseUI'":Card(id)+"?.handle",120);
            return id;
        }
        async Task Close(Page page,string id)
        {
            await page.Click("[..."+Row(id)+".header.querySelectorAll('button')].find(b=>b.textContent==='닫기')");
            await page.Wait("!viewInstances.has("+J(id)+")");
        }
        int port;string g,s,c,isolated;
        await using var p=await browser.NewPage("about:blank");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            port=server.Port;await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await using var limited=await Login(server,"limited");
            await p.Wait("nativeElementViewRuntime",120);
            That((await p.Eval("availableProjectViews().some(v=>v.id==="+J(grid)+"&&v.template==="+J(template)+")&&!availableProjectViews().some(v=>v.id==="+J(unsupported)+")"))!.GetValue<bool>(),"Native pack template or arbitrary renderer boundary differs");
            That((await limited.Eval("nativeFormViews.size===0&&!nativeElementViewRuntime&&projectViews.length===0"))!.GetValue<bool>(),"Scoped client admitted hidden View execution");
            await p.Open(obj);await q.Open(obj);await r.Open(obj);await p.Open(other);
            string canonical="windows.get("+J(obj)+")",primary="nativeFormViews.get("+canonical+")";
            await p.Eval("window.originalPackField="+Page.State(obj,"Count")+".input");
            await p.Click("document.querySelector('#project-views')");
            await p.Click("document.querySelector('[data-project-view="+J(grid)+"]')");
            await p.Wait(primary+"?.result?.provider==='Confectory.BaseUI'");
            That((await p.Eval(Page.State(obj,"Count")+".input===window.originalPackField"))!.GetValue<bool>(),"Primary pack form replaced canonical controls");
            await p.Click(canonical+".viewToolbar.querySelector('[data-universal-view]')");
            await p.Wait("!"+primary+"&&!"+canonical+".properties.dataset.nativeForm&&"+Page.State(obj,"Count")+".input===window.originalPackField");
            await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            int before=(await p.Eval("recorded.length")).I();
            g=await Open(p,grid);s=await Open(p,stack);c=await Open(p,card,false);isolated=await Open(p,independent);
            string rg=await Open(r,grid);
            That((await p.Eval("recorded.length==="+before+"&&nativeFormViews.size===3&&nativeViewCall('stats').views===1"))!.GetValue<bool>(),"Opening cached pack windows sent server state or duplicated native handles");
            await p.Click(Row(g)+".width");
            await p.Wait(Form(g)+".result.layout.some((x,i)=>i%4===0&&x>0)");
            That((await p.Eval("(()=>{const state="+Form(g)+",a=state.fields[0].getBoundingClientRect(),b=state.fields[1].getBoundingClientRect();return b.left>a.left&&Math.abs(a.top-b.top)<1&&Math.abs((b.left-a.left)-state.result.layout[4])<2})()"))!.GetValue<bool>(),"Actual typed field placement did not use native Grid lanes");
            That((await p.Eval(Form(s)+".result.layout.every((x,i)=>i%4!==0||x===0)"))!.GetValue<bool>(),"Native Stack did not choose a single lane");
            int layoutCalls=(await p.Eval("nativeViewCall('stats').forms")).I();
            await p.Fill(Mirror(g,"Count")+".input","42");await p.Fill(Mirror(s,"Name")+".input","Local name");
            await p.Wait(Mirror(s,"Count")+".input.value==='42'&&"+Mirror(g,"Name")+".input.value==='Local name'&&"+Card(c)+".panel.textContent.includes('Count = 42')");
            That((await p.Eval("recorded.length==="+before+"&&nativeViewCall('stats').forms==="+layoutCalls+"&&"+Mirror(isolated,"Count")+".input.value==='4'"))!.GetValue<bool>(),"Layout recompared values, sent a draft or merged independent documents");
            await r.Wait(Mirror(rg,"Count")+".input.disabled&&"+Mirror(rg,"Count")+".input.value==='3'");
            await q.Save(obj,"Flag","true",true);await p.Wait(Mirror(g,"Flag")+".input.value==='true'");
            await p.Wait(Mirror(g,"Count")+".field.dirty&&"+Mirror(s,"Name")+".field.dirty");
            // Switching layout uses the ordinary declaration Save and
            // updates only placement, never the existing object draft.
            const string settings="$view-settings";
            await p.Open(grid);await q.Open(grid);
            await p.Wait(Page.State(grid,settings)+"?.input");
            await p.Fill(Page.Field(grid,settings)+".querySelector('[data-part=\"view-menu\"]')","base-ui-stack");
            await p.Button(grid,settings);
            await q.Wait("projectViews.some(v=>v.id==="+J(grid)+"&&v.renderer==='base-ui-stack')");
            await p.Wait(Form(g)+".result.mode==='stack'&&"+Mirror(g,"Count")+".input.value==='42'");
            await p.Eval("window.closedPackForm="+Form(g));
            await Close(p,g);
            That((await p.Eval("!window.closedPackForm.root.dataset.nativeForm&&window.closedPackForm.styles.size===0&&"+Mirror(s,"Count")+".field.dirty"))!.GetValue<bool>(),"Closing pack layout lost draft or left stale placement");
            g=await Open(p,grid);await p.Wait(Form(g)+".result.mode==='stack'&&"+Mirror(g,"Count")+".input.value==='42'");
            await p.Click(Mirror(g,"Count")+".actions.get('save')");await q.Confirm(obj,"Count",42);
            await p.Click(Mirror(s,"Name")+".actions.get('save')");await q.Confirm(obj,"Name","Local name");
            await p.Wait(Mirror(g,"Count")+".field.saved.value===42&&!"+Mirror(g,"Count")+".field.dirty&&"+Mirror(s,"Name")+".field.saved.value==='Local name'");
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Native form opening or ordinary Save read source/compiler/project DLL");
            }
            await p.Eval("rememberLayout()");
        }
        Same(source,original);That(Frames(store).Count==4,"Unexpected pack form confirmation history");
        await p.Wait("!connected");
        await using(var server=await tools.Server(source,store,digest,resume:true,port:port,trace:true))
        {
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("viewInstances.size===4&&nativeFormViews.size===3&&nativeElementViews.size===1&&"+Form(g)+"?.result?.mode==='stack'",120);
            await p.Wait(Mirror(g,"Count")+".input.value==='42'&&"+Mirror(s,"Name")+".input.value==='Local name'&&"+Mirror(isolated,"Count")+".input.value==='4'");
            That((await p.Eval(Row(g)+".source==="+Row(s)+".source&&"+Row(s)+".source==="+Row(c)+".source"))!.GetValue<bool>(),"Restored pack views duplicated a canonical model");
        }
        // Withdrawal of the host's exact executable approval must clear
        // the BaseUI placement as well as ElementView handles, preserving
        // the confirmed canonical controls and restored window instances.
        await p.Wait("!connected");
        string bundle=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE")!,
            rendererDigest=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST")!;
        Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",null);
        ProbeServer without;
        try{without=await tools.Server(source,store,digest,resume:true,port:port,trace:true);}
        finally{Environment.SetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE",bundle);}
        await using(without)
        {
            await p.Login(without.Token("writerA"));
            await p.Wait("viewInstances.size===4&&!nativeElementViewRuntime&&nativeFormViews.size===0&&nativeElementViews.size===0");
            await p.Wait(Mirror(g,"Count")+".input.value==='42'&&!"+Row(g)+".properties.dataset.nativeForm&&!"+Mirror(g,"Count")+".input.disabled");
            That((await p.Eval("(async()=>{const result=await fetch('/renderer/elementview/"+rendererDigest+"/app.js');return result.status})()")).I()==404,"Withdrawn native renderer was still served");
        }
        var receipt=await Build(store,4,digest,"portable");
        try{That(receipt["executed"]!.GetValue<bool>(),"Explicit confirmed project Build/Run did not consume native View metadata");}
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        Same(source,original);
        pass("actual approved ElementView and BaseUI Grid/Stack packs: inherited renderer selection, real native layout of shared typed controls, local close/restore, peer and readonly boundaries, ordinary Save isolation and explicit native Build/Run");
    }
}
