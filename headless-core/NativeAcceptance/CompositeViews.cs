using static Check;
sealed partial class Scenarios
{
    public async Task CompositeViews()
    {
        string source=Path.Combine(tools.Root,"composite-views"),store=source+"-store";
        await tools.Emit(source);
        string one=Id("Anchorone"),two=Id("Anchortwo"),left=Id("Leftview"),right=Id("Rightview"),root=Id("Compositeview"),unsupported=Id("Unsupportedview");
        const string module="Confectory.BaseUI::Controls",field="$view-composition";
        foreach(var folder in new[]{"base-ui","runtime-base"})
        {
            string pack=Path.Combine(tools.Repo,"packs",folder);
            foreach(string file in Directory.GetFiles(pack).Where(file=>Path.GetExtension(file) is ".cpack" or ".celem" or ".csbody"))
            {
                string dst=Path.Combine(source,folder,Path.GetFileName(file));Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
                HostTools.WriteFixture(dst,File.ReadAllBytes(file));
            }
        }
        Append(source,"project.cproj",$"""
            registry Confectory.BaseUI "base-ui/pack.cpack"; dependency Confectory.BaseUI version "0.1.0";
            registry Confectory.RuntimeBase "runtime-base/pack.cpack"; dependency Confectory.RuntimeBase version "0.1.0";
            element Leftview view "left-view.celem"; element Rightview view "right-view.celem";
            element Compositeview view "composite.celem"; element Unsupportedview view "unsupported.celem"; always {root};
            """);
        Write(source,"left-view.celem",$"view {left} {{ use object {one}; value editorName = \"Left\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"right-view.celem",$"view {right} {{ use object {two}; value editorName = \"Right\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"composite.celem",$"view {root} {{ module {module}; contain view {left}; contain view {right}; value editorName = \"Composite\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"unsupported.celem",$"view {unsupported} {{ module Confectory.RuntimeBase::ScalarModels; contain view {left}; contain view {right}; value editorName = \"Unsupported role\"; value editorWindow = \"base-ui-stack\"; }}");
        Append(source,"start-body.celem",$"import Confectory.BaseUI::CreateView as ViewCreate (int,int) -> long[] in {root}; import Confectory.BaseUI::Layout as ViewLayout (long[]) -> int[] in {root};");
        Write(source,"start.csbody","""var state=calls.ViewCreate.Invoke(320,240); var layout=calls.ViewLayout.Invoke(state); Console.WriteLine("module-layout="+layout[2]+"x"+layout[3]); return 0;""");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string State="windows.get("+J(root)+").compositionView";
        string Selector(string part)=>Page.Field(root,field)+".querySelector('[data-part="+J("composition-"+part)+"]')";
        string Mirror(string child)=>State+".slots.get("+J(child)+").mirrors.get('Count')";
        async Task Open(Page p)
        {
            await p.Open(root);await p.Wait(State+"?.slots.size===2&&!!"+Mirror(left)+"&&!!"+Mirror(right));
        }
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Open(p);await Open(q);await Open(r);
            bool compiled=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null&&
                Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST") is not null;
            if(compiled)
            {
                await p.Wait("nativeElementViews.get("+State+".slots.get("+J(left)+"))?.handle!=null&&nativeFormViews.get("+State+".slots.get("+J(right)+"))?.result!=null&&nativeFormViews.get("+State+".layout)?.result!=null",60);
                That((await p.Eval("nativeViewCall('stats').views===1"))!.GetValue<bool>(),"Compiled composition child ownership");
            }
            await p.Open(unsupported);
            That((await p.Eval("!documents.get("+J(unsupported)+").fields.has("+J(field)+")&&!availableProjectViews().some(v=>v.id==="+J(unsupported)+")"))!.GetValue<bool>(),"Unrecognized Module offered renderer execution");
            That((await r.Eval(Selector("name")+".disabled&&"+Mirror(left)+".input.disabled"))!.GetValue<bool>(),"Reader composition write grant");
            await p.Wait("availableProjectViews().some(v=>v.id==="+J(root)+"&&v.module==="+J(module)+")");
            await Monitor(p);await Monitor(q);
            await p.Fill(Mirror(left)+".input","31");
            That((await p.Eval("documents.get("+J(one)+").fields.get('Count').input.value==='31'"))!.GetValue<bool>(),"Composite copied object draft");
            int beforeClose=(await p.Eval("recorded.length")).I();
            await p.Close(root);
            if(compiled)await p.Wait("nativeViewCall('stats').views===0");
            await Open(p);That((await p.Eval(Mirror(left)+".input.value==='31'"))!.GetValue<bool>(),"Composite close discarded local draft");
            That((await p.Eval("recorded.length")).I()==beforeClose,"Cached composite close/open sent server state");
            await p.Click(Mirror(left)+".actions.get('save')");await q.Wait(Mirror(left)+".input.value==='31'");
            // Removing only a presentation edge does not retire or alter
            // the underlying object's independent local draft.
            await q.Fill(Mirror(right)+".input","43");await p.Fill(Selector("children"),left);await p.Button(root,field);
            await q.Wait(State+".slots.size===1&&documents.get("+J(two)+").fields.get('Count').dirty");
            await p.Button(root,field,"합성 View Undo 저장");await q.Wait(State+".slots.size===2&&"+Mirror(right)+".input.value==='43'");
            await q.Click(Mirror(right)+".actions.get('reset')");
            int before=Frames(store).Count;
            await p.Fill(Selector("children"),left+"\n"+left);await p.Button(root,field);
            await p.Wait("!"+Page.State(root,field)+".pending&&"+Page.State(root,field)+".state.textContent.includes('Invalid View')");
            That(Frames(store).Count==before,"Duplicate native child accepted");
            await p.Button(root,field,"초안 취소");
            await p.Fill(Selector("main"),"base-ui-stack");await p.Fill(Selector("name"),"Changed composition");await p.Fill(Selector("layout"),"base-ui-grid");await p.Fill(Selector("children"),right+"\n"+left);
            await q.Fill(Selector("name"),"Peer local");await Rebut(p,q,root,field,root,field,store);
            await q.Button(root,field,"초안 취소");
            await p.Button(root,field);
            await q.Wait(State+".header.textContent.includes('Changed composition')&&"+State+".grid.querySelector('.composite-child').dataset.compositeChild==="+J(right));
            await q.Wait("projectViews.some(v=>v.id==="+J(root)+"&&v.opening==='base-ui-stack'&&v.renderer==='base-ui-grid')");
            await p.Fill(Mirror(right)+".input","42");await p.Click(Mirror(right)+".actions.get('save')");await q.Wait(Mirror(right)+".input.value==='42'");
            await q.Button(root,field,"합성 View Undo 저장");await p.Wait(State+".header.textContent.startsWith('Composite ·')&&"+State+".grid.querySelector('.composite-child').dataset.compositeChild==="+J(left));
            await p.Wait("!projectViews.some(v=>v.opening)&&"+Selector("main")+".value===''");
            revision=Frames(store).Count;That(revision==6,"Composite edit or inverse split or lost");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            await p.Wait(Mirror(left)+".input.value==='31'&&"+Mirror(right)+".input.value==='42'");
            await p.Button(root,field,"합성 View Undo 저장");await p.Wait(State+".header.textContent.startsWith('Changed composition')");
            await p.Fill(Selector("name"),"Final composition");await p.Button(root,field);
            await p.Wait(State+".header.textContent.startsWith('Final composition')");
            // A private workspace already containing the declaration must
            // not gain a duplicate startup instance on reconnect.
            await p.Wait("projectViews.some(v=>v.id==="+J(root)+"&&v.opening==='base-ui-stack')");
            await p.Navigate(server.Url);await p.Login(server.Token("writerA"));
            await p.Wait("windows.has("+J(root)+")&&!restoring&&"+State+"?.slots.size===2");
            That((await p.Eval("viewInstances.size===0"))!.GetValue<bool>(),"Opening composition displaced the restored workspace");
            await using var fresh=await Login(server,"writerB");
            await fresh.Wait("[...viewInstances.values()].some(row=>row.openingInstance&&row.instanceView==="+J(root)+"&&row.compositionView?.slots.size===2)");
            That(Frames(store).Count==revision+2,"Opening a composition mutated the project");
        }
        var result=await Build(store,revision+2,digest,"portable");
        try
        {
            string text=File.ReadAllText(Path.Combine(result["output"].S(),"composite.celem"));
            That(result["stdout"].S().Contains("module-layout=320x240",StringComparison.Ordinal),"Native scoped Module provider did not execute");
            That(text.Contains("module "+module+";")&&text.IndexOf("contain view "+right,StringComparison.Ordinal)<text.IndexOf("contain view "+left,StringComparison.Ordinal)&&text.Contains("Final composition")&&text.Contains("editorMain = \"base-ui-stack\";"),"Native composed order/module not materialized");
            Same(source+"-offline",original);
        }finally{DeleteBuild(result,tools.BuildTemp);}
        pass("native composed View role and ordered child mirrors, shared canonical Save, close/reopen, target-only composition rebuttal and inverse, offline restart and native Build");
    }
}
