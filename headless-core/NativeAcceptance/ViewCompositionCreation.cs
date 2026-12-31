using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ViewCompositionCreation()
    {
        string source=Path.Combine(tools.Root,"view-composition-create"),store=source+"-store",anchor=Id("Anchorone"),other=Id("Anchortwo"),
            originalView=Id("Originalview"),newLeaf=Id("Newleaf"),root=Id("Newcomposed");
        const string module="Confectory.BaseUI::Controls",field="$view-composition";
        await tools.Emit(source);
        foreach(var folder in new[]{"base-ui","runtime-base"})
        foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".cpack" or ".celem" or ".csbody"))
        {
            string dst=Path.Combine(source,folder,Path.GetFileName(file));Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            HostTools.WriteFixture(dst,File.ReadAllBytes(file));
        }
        Append(source,"project.cproj",$"""
            registry Confectory.BaseUI "base-ui/pack.cpack"; dependency Confectory.BaseUI version "0.1.0";
            registry Confectory.RuntimeBase "runtime-base/pack.cpack"; dependency Confectory.RuntimeBase version "0.1.0";
            element Originalview view "original-view.celem"; always {originalView};
            """);
        Write(source,"original-view.celem",$"view {originalView} {{ use object {anchor}; value editorName = \"First panel\"; value editorWindow = \"element-view-card\"; }}");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string selector(string id,string form,string part)=>Page.Field(id,form)+".querySelector('[data-part="+J(part)+"]')";
        string Create(string part)=>selector(anchor,"view:new",part);
        string Edit(string id,string part)=>selector(id,field,part);
        string state="windows.get("+J(root)+")?.compositionView";
        string mirror(string child)=>state+"?.slots.get("+J(child)+")?.mirrors.get('Count')";
        async Task Add(Page page,string id,string form,string child)
        {
            await page.Fill(selector(id,form,"composition-child-choice"),child);await page.Click(selector(id,form,"composition-child-add"));
        }
        async Task Leaf(Page p,string id,string name)
        {
            await p.Fill(Create("view-id"),id);await p.Fill(Create("view-name"),name);await p.Fill(Create("view-target"),other);await p.Fill(Create("view-menu"),"base-ui-stack");
        }
        string viewSettings(string id,string part)=>selector(id,"$view-settings",part);
        async Task Refused(Page p,string id,string form,int before)
        {
            await p.Button(id,form);await p.Wait("!"+Page.State(id,form)+".pending&&"+Page.State(id,form)+".dirty&&"+Page.State(id,form)+".state.textContent.includes('Invalid View')");
            That(Frames(store).Count==before,"Invalid composition edit committed");
            await p.Button(id,form,"초안 취소");
        }
        bool compiled=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null&&Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE_DIGEST") is not null;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(anchor);
            await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            That((await r.Eval(Page.State(anchor,"view:new")+".input.disabled"))!.GetValue<bool>(),"Reader acquired composition creation authority");
            await Leaf(q,"Newleaf","Second confirmed panel");await q.Button(anchor,"view:new");await p.Open(newLeaf);
            await p.Wait("projectViews.some(v=>v.id==="+J(newLeaf)+")");
            await p.Fill(Create("view-mode"),"composition");await p.Fill(Create("view-id"),"Newcomposed");await p.Fill(Create("view-name"),"Both panels");
            await p.Fill(Create("view-module"),module);
            await Add(p,anchor,"view:new",originalView);await Add(p,anchor,"view:new",newLeaf);
            That((await p.Eval(Create("composition-child-list")+".textContent.includes('First panel')&&"+Create("composition-child-list")+".textContent.includes('Second confirmed panel')"))!.GetValue<bool>(),"Native child choices do not show titles");
            await q.Wait("!"+Page.State(anchor,"view:new")+".pending");await Leaf(q,"Newcomposed","Competing name");
            await Rebut(p,q,anchor,"view:new",anchor,"view:new",store);await q.Button(anchor,"view:new","초안 취소");
            await p.Button(anchor,"view:new");
            foreach(var page in new[]{p,q,r}){await page.Open(root);await page.Wait(state+"?.slots.size===2&&!!"+mirror(originalView)+"&&!!"+mirror(newLeaf));}
            That(Frames(store).Count==2,"New composition did not create one exact semantic receipt");
            if(compiled)await p.Wait("nativeFormViews.get("+state+".layout)?.result!=null",60);
            That((await r.Eval(Edit(root,"composition-child-choice")+".disabled&&"+mirror(newLeaf)+"?.input.disabled"))!.GetValue<bool>(),"Reader can edit composed controls");
            await q.Fill(mirror(newLeaf)+"?.input","63");
            await p.Click(Edit(root,"composition-child-list")+".querySelector('[data-composition-child-id="+J(newLeaf)+"] [data-part=composition-child-up]')");
            await q.Fill(Edit(root,"composition-name"),"Conflicting composition");
            await Rebut(p,q,root,field,root,field,store);await q.Button(root,field,"초안 취소");
            await p.Button(root,field);
            await q.Wait(state+".grid.querySelector('.composite-child').dataset.compositeChild==="+J(newLeaf));
            That((await q.Eval(mirror(newLeaf)+"?.input.value==='63'&&documents.get("+J(other)+").fields.get('Count').dirty"))!.GetValue<bool>(),"Composition moved or lost canonical child draft");
            // A referenced leaf cannot silently disappear by removing
            // its renderer. Removing the containment edge is explicit.
            await p.Open(newLeaf);await p.Fill(viewSettings(newLeaf,"view-menu"),"@none");await Refused(p,newLeaf,"$view-settings",3);
            await p.Fill(Edit(root,"composition-children"),root);await Refused(p,root,field,3);
            await p.Click(Edit(root,"composition-child-list")+".querySelector('[data-composition-child-id="+J(newLeaf)+"] [data-part=composition-child-remove]')");
            await p.Button(root,field);await q.Wait(state+".slots.size===1&&documents.get("+J(other)+").fields.get('Count').dirty");
            await p.Fill(viewSettings(newLeaf,"view-menu"),"@none");await p.Button(newLeaf,"$view-settings");
            await q.Wait("!projectViews.some(v=>v.id==="+J(newLeaf)+")");
            await p.Button(root,field,"합성 View Undo 저장");await p.Wait("!"+Page.State(root,field)+".pending&&"+Page.State(root,field)+".dirty&&"+Page.State(root,field)+".state.textContent.includes('Invalid View')");
            That(Frames(store).Count==5,"Undo restored unavailable renderer");
            await p.Button(root,field,"초안 취소");
            await p.Fill(viewSettings(newLeaf,"view-menu"),"base-ui-stack");await p.Button(newLeaf,"$view-settings");await q.Wait("projectViews.some(v=>v.id==="+J(newLeaf)+")");
            await p.Button(root,field,"합성 View Undo 저장");await q.Wait(state+"?.slots.size===2&&"+mirror(newLeaf)+"?.input.value==='63'");
            await q.Close(root);await q.Open(root);await q.Wait(mirror(newLeaf)+"?.input.value==='63'");
            await p.Wait(state+"?.slots.size===2&&!!"+mirror(newLeaf));
            await q.Click(mirror(newLeaf)+"?.actions.get('save')");await p.Wait(mirror(newLeaf)+"?.input.value==='63'&&documents.get("+J(other)+").fields.get('Count').saved.value===63");
            That(Frames(store).Count==8,"Unexpected composition/child receipt count");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"View ordinary Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(root);
            await p.Wait(state+"?.slots.size===2&&"+mirror(newLeaf)+"?.input.value==='63'");
            That((await p.Eval(state+".grid.querySelector('.composite-child').dataset.compositeChild==="+J(newLeaf)))!.GetValue<bool>(),"Native composition order lost on replay");
        }
        var result=await Build(store,8,digest,"portable");
        try
        {
            string output=result["output"].S(),declaration=File.ReadAllText(Path.Combine(output,"overlay-view-Newcomposed.celem"));
            That(File.ReadAllText(Path.Combine(output,"project.cproj")).Contains("element Newcomposed view",StringComparison.Ordinal)&&
                declaration.Contains("module "+module+";")&&declaration.IndexOf("contain view "+newLeaf,StringComparison.Ordinal)<declaration.IndexOf("contain view "+originalView,StringComparison.Ordinal)&&
                File.ReadAllText(Path.Combine(output,"overlay-view-Newleaf.celem")).Contains("use object "+other,StringComparison.Ordinal),"Confirmed native composition declaration not reconstructed");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(result,tools.BuildTemp);}
        if(Environment.GetEnvironmentVariable("CONFECTORY_TEST_PREVIOUS_VIEW_REPO") is { Length:>0 } prior)
            await PriorCompositionReplay(prior);
        pass("native new composed View declaration and live newly authored leaf choices, exact Module and child order, local shared child drafts, target-only new ID and composition rebuttal, referenced renderer guard and safe inverse, compiled native layout, restart and actual Build/Run");
    }
    // Optional development migration proof against an actual independently
    // compiled prior host. The normal cumulative runner does not require a
    // second checkout or expand the current project admission.
    async Task PriorCompositionReplay(string prior)
    {
        var old=new HostTools(prior,tools.Root,tools.Evidence,tools.Dotnet){BuildTemp=tools.BuildTemp};
        string source=Path.Combine(tools.Root,"prior-composition-author"),store=source+"-store",one=Id("Anchorone"),
            leaf=Id("Oldleaf"),other=Id("Oldother"),root=Id("Oldcomposition");
        await old.Emit(source);
        Append(source,"project.cproj",$"element Oldleaf view \"oldleaf.celem\"; element Oldother view \"oldother.celem\"; element Oldcomposition view \"oldcomposition.celem\"; always {root};");
        Write(source,"oldleaf.celem",$"view {leaf} {{ use object {one}; value editorName = \"Old leaf\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"oldother.celem",$"view {other} {{ use object {Id("Anchortwo")}; value editorName = \"Other leaf\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"oldcomposition.celem",$"view {root} {{ contain view {leaf}; contain view {other}; value editorName = \"Old composition\"; value editorWindow = \"base-ui-stack\"; }}");
        var original=Snapshot(source);var(digest,_)=await old.Inspect(source,store);
        string menu=Page.Field(leaf,"$view-settings")+".querySelector('[data-part=view-menu]')";
        string available="projectViews.some(v=>v.id==="+J(root)+")";
        await using(var server=await old.Server(source,store,digest))
        {
            await using var p=await Login(server,"writerA");await p.Open(leaf);await p.Wait(available);
            await p.Fill(menu,"@none");await p.Button(leaf,"$view-settings");
            await p.Wait("!"+available+"&&!"+Page.State(leaf,"$view-settings")+".pending");
            That(Frames(store).Count==1,"Actual prior host did not accept its historical renderer change");
        }
        var persisted=Snapshot(store);Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(root);await p.Open(leaf);
            That((await p.Eval("!"+available+"&&"+menu+".value==='@none'"))!.GetValue<bool>(),"Legacy unavailable composition was silently rewritten");
            Same(store,persisted);
            await p.Fill(menu,"element-view-card");await p.Button(leaf,"$view-settings");await p.Wait(available);
            await p.Fill(menu,"@none");await p.Button(leaf,"$view-settings");
            await p.Wait("!"+Page.State(leaf,"$view-settings")+".pending&&"+Page.State(leaf,"$view-settings")+".state.textContent.includes('Invalid View')");
            That(Frames(store).Count==2,"New live renderer removal bypassed composition dependency guard");
        }
        // Replaying and repairing a declaration does not silently approve
        // a different embedded Builder. Independently compiled binaries
        // may carry different tool bytes, despite unchanged tool sources.
        string[] buildArgs=["--run-overlay-approved-test",store,"2",digest,"portable"];
        var beforeBuild=Snapshot(store);
        var currentBuild=await tools.Command(tools.Dotnet,new[]{tools.Dll}.Concat(buildArgs),useTemp:true);
        if(currentBuild.Code==0)
        {
            var current=Parse(currentBuild.Out);
            try{That(current["revision"].I()==2&&current["executed"]!.GetValue<bool>(),"Current exact tool execution receipt");}
            finally{DeleteBuild(current,tools.BuildTemp);}
        }
        else That(currentBuild.Err.Contains("Approved embedded target changed since import",StringComparison.Ordinal),"Unexpected current tool refusal");
        Same(store,beforeBuild);
        // Explicitly exercise the original captured tool on the repaired
        // receipt; no production fallback and no reapproval shortcut.
        var result=await old.Probe(buildArgs);
        try{That(result["revision"].I()==2&&result["executed"]!.GetValue<bool>()&&
            File.ReadAllText(Path.Combine(result["output"].S(),"oldleaf.celem")).Contains("element-view-card",StringComparison.Ordinal),"Historical repaired native view was not reconstructed");}
        finally{DeleteBuild(result,tools.BuildTemp);}
        Same(store,beforeBuild);Same(source+"-offline",original);
        Console.WriteLine("COMPAT actual prior host historical unavailable renderer replay/repair, strict new Save, exact prior Build; current tool "+(currentBuild.Code==0?"matched":"correctly refused different approval bytes"));
    }

}
