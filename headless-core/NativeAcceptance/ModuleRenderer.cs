using static Check;
sealed partial class Scenarios
{
    public async Task ModuleRenderer()
    {
        string source=Path.Combine(tools.Root,"module-renderer"),store=source+"-store",pack=Path.Combine(source,"renderer"),bundle=source+"-bundle";
        string root=Id("Composed"),left=Id("Leftview"),right=Id("Rightview"),newRoot=Id("Customnew"),anchor=Id("Anchorone");
        const string module="Custom.Layout::Renderer";
        await tools.Emit(source);
        foreach(var folder in new[]{"base-ui","runtime-base"})
        foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".cpack" or ".celem" or ".csbody"))
        {
            string dst=Path.Combine(source,folder,Path.GetFileName(file));Directory.CreateDirectory(Path.GetDirectoryName(dst)!);
            HostTools.WriteFixture(dst,File.ReadAllBytes(file));
        }
        Directory.CreateDirectory(pack);
        Write(pack,"pack.cpack","""
            pack Custom.Layout version "1" {
                dependency Confectory.BaseUI version "0.1.0";
                element Renderer module "renderer.celem";
                element GridBody implementation "grid.celem";
                element StackBody implementation "stack.celem";
            }
            """);
        Write(pack,"renderer.celem","""
            module Custom.Layout::Renderer {
                require Confectory.BaseUI::Grid (int[],int,int,int,int,int) -> int[];
                default Confectory.BaseUI::Grid with Custom.Layout::GridBody;
                require Confectory.BaseUI::Stack (int[],int,int,int[]) -> int[];
                default Confectory.BaseUI::Stack with Custom.Layout::StackBody;
            }
            """);
        Write(pack,"grid.celem","implementation Custom.Layout::GridBody for Confectory.BaseUI::Grid (int[] bounds,int columns,int gap,int rowHeight,int count,int scrollY) -> int[] { body common \"grid.csbody\"; }");
        Write(pack,"stack.celem","implementation Custom.Layout::StackBody for Confectory.BaseUI::Stack (int[] bounds,int axis,int gap,int[] extents) -> int[] { body common \"stack.csbody\"; }");
        const string body="var result=new int[n*4]; for(int i=0;i<n;i++){result[4*i]=0;result[4*i+1]=(n-i-1)*20;result[4*i+2]=bounds[2];result[4*i+3]=1;}return result;";
        Write(pack,"grid.csbody","int n=count;"+body);
        Write(pack,"stack.csbody","int n=extents.Length;"+body);
        Append(source,"project.cproj",$"""
            registry Confectory.BaseUI "base-ui/pack.cpack"; dependency Confectory.BaseUI version "0.1.0";
            registry Confectory.RuntimeBase "runtime-base/pack.cpack"; dependency Confectory.RuntimeBase version "0.1.0";
            registry Custom.Layout "renderer/pack.cpack"; dependency Custom.Layout version "1";
            element Leftview view "left.celem"; element Rightview view "right.celem"; element Composed view "composed.celem"; always {root};
            element Incomplete view "incomplete.celem";
            """);
        Write(source,"left.celem",$"view {left} {{ use object {Id("Anchorone")}; value editorName = \"Left\"; value editorWindow = \"element-view-card\"; }}");
        Write(source,"right.celem",$"view {right} {{ use object {Id("Anchortwo")}; value editorName = \"Right\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"incomplete.celem",$"view {Id("Incomplete")} {{ module {module}; provide Confectory.BaseUI::Grid with Custom.Layout::GridBody; contain view {left}; value editorName = \"Partial\"; value editorWindow = \"base-ui-stack\"; }}");
        Write(source,"composed.celem",$"view {root} {{ module {module}; provide Confectory.BaseUI::Grid with Custom.Layout::GridBody; provide Confectory.BaseUI::Stack with Custom.Layout::StackBody; contain view {left}; contain view {right}; value editorName = \"Custom\"; value editorWindow = \"base-ui-stack\"; }}");
        Append(source,"start-body.celem",$"import Confectory.BaseUI::Grid as Layout (int[],int,int,int,int,int) -> int[] in {root};");
        Write(source,"start.csbody","""
            var layout=calls.Layout.Invoke(new[]{0,0,320,100},2,6,1,2,0);
            Console.WriteLine("custom-grid="+layout[1]+","+layout[5]);
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(
                System.IO.Path.Combine(System.AppContext.BaseDirectory,"public-linkage.json")));
            foreach(var element in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(element.GetProperty("id").GetString()=="Integrated.App::Anchorone")
                    Console.WriteLine("composition-value="+element.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32());
            return 0;
            """);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string manifest=Path.Combine(pack,"pack.cpack");
        var inspected=await tools.Probe("--inspect-module-renderer",manifest,module);
        That(inspected["inputs"].I()==6,"Incomplete module input approval");
        await tools.Refuse("--prepare-module-renderer",manifest,module,new string('0',64),bundle);
        bool compiled=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE") is not null;
        string? priorPath=Environment.GetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_BUNDLE"),priorDigest=Environment.GetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_DIGEST");
        string state="windows.get("+J(root)+").compositionView",newState="windows.get("+J(newRoot)+")?.compositionView";
        try
        {
            if(compiled)
            {
                // A previously built fixture can be reused only if the host
                // supplied both its immutable bundle and digest; the server
                // independently checks the captured fixture's exact input.
                if(priorPath is null||priorDigest is null)
                {
                    var receipt=await tools.Probe("--prepare-module-renderer",manifest,module,inspected["inputDigest"].S(),bundle);
                    Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_BUNDLE",bundle);
                    Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_DIGEST",receipt["digest"].S());
                }
                else
                {
                    var prior=Parse(File.ReadAllText(Path.Combine(priorPath,"element-view-bundle.json")));
                    That(prior["module"]?["inputDigest"].S()==inspected["inputDigest"].S(),"Prebuilt test renderer source differs");
                }
            }
            await using(var server=await tools.Server(source,store,digest,trace:true))
            {
                await using var p=await Login(server,"writerA");
                await using var q=await Login(server,"writerB");
                await p.Open(root);await q.Open(root);
                await p.Wait(state+"?.slots.size===2");
                That((await p.Eval(Page.State(root,"$view-composition-module")+".input.disabled&&!projectViews.some(v=>v.id==="+J(Id("Incomplete"))+")"))!.GetValue<bool>(),"Explicit scope was mutable or half a provider pair was accepted");
                if(compiled)
                {
                    await p.Wait(state+"?.grid.dataset.moduleRenderer==="+J(module),120);
                    That((await p.Eval(state+".module.frame.contentDocument===null&&"+state+".module.frame.sandbox.value==='allow-scripts'"))!.GetValue<bool>(),"Renderer not isolated");
                    That((await p.Eval(state+".module.result.layout[1]>"+state+".module.result.layout[5]"))!.GetValue<bool>(),"Custom native provider did not reverse layout");
                    await p.Eval("window.retiredTestModuleFrame="+state+".module.frame");
                    await p.Close(root);
                    That((await p.Eval("!window.retiredTestModuleFrame.isConnected"))!.GetValue<bool>(),"Closed renderer frame still alive");
                    await p.Open(root);
                    await p.Wait(state+"?.grid.dataset.moduleRenderer==="+J(module),120);
                }
                await Monitor(p);await Monitor(q);
                await p.Fill(Page.Field(root,"$view-composition")+".querySelector('[data-part=composition-name]')","Custom confirmed");
                await p.Button(root,"$view-composition");await q.Wait(state+".header.textContent.startsWith('Custom confirmed')");
                // Create a native new composition selecting the same
                // exact admitted custom role; do not rebuild a renderer.
                await p.Open(anchor);
                string create(string part)=>Page.Field(anchor,"view:new")+".querySelector('[data-part="+J(part)+"]')";
                await p.Fill(create("view-mode"),"composition");await p.Fill(create("view-id"),"Customnew");await p.Fill(create("view-name"),"New custom");
                await p.Fill(create("view-module"),module);await p.Fill(create("composition-main"),"base-ui-grid");
                foreach(string child in new[]{left,right})
                {await p.Fill(create("composition-child-choice"),child);await p.Click(create("composition-child-add"));}
                await p.Button(anchor,"view:new");await p.Open(newRoot);await q.Open(newRoot);
                await p.Wait(newState+"?.slots.size===2");
                if(compiled)
                {
                    await p.Wait(newState+"?.grid.dataset.moduleRenderer==="+J(module),120);
                    That((await p.Eval(newState+".module.frame!=="+state+".module.frame&&"+newState+".module.result.layout[1]>"+newState+".module.result.layout[5]"))!.GetValue<bool>(),"New composition did not create independent approved native renderer");
                }
                // Menu and startup are independent. A leaf and a second
                // composition cannot displace the confirmed opening root.
                await q.Wait("projectViews.some(v=>v.id==="+J(newRoot)+"&&v.opening==='base-ui-grid'&&v.renderer==='base-ui-stack')");
                async Task RefusedOpening(string id,string field,string part,string value)
                {
                    await p.Open(id);
                    await p.Fill(Page.Field(id,field)+".querySelector('[data-part="+part+"]')",value);
                    await p.Button(id,field);
                    string model=Page.State(id,field);
                    await p.Wait(model+".dirty&&!"+model+".pending&&"+model+".state.textContent.includes('Invalid View')");
                    That(Frames(store).Count==2,"Duplicate opening overwrote an existing View");
                    await p.Button(id,field,"초안 취소");
                }
                await RefusedOpening(left,"$view-settings","view-main","element-view-card");
                await RefusedOpening(root,"$view-composition","composition-main","base-ui-stack");
                // Role rebinding uses the same native declaration and does
                // not execute a new or unapproved module.
                await p.Save(newRoot,"$view-composition-module","","");
                await p.Wait("!"+newState+"?.module&&availableProjectViews().some(v=>v.id==="+J(newRoot)+"&&!v.module)");
                await p.Save(newRoot,"$view-composition-module",module,module);
                if(compiled)await p.Wait(newState+"?.grid.dataset.moduleRenderer==="+J(module),120);
                await TargetOnly(p);Same(source,original);
            }
            await HomeComposition(source,store,digest,compiled,anchor,newRoot,left,module);
            Same(source,original);
            Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_BUNDLE",null);
            Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_DIGEST",null);
            Directory.Move(source,source+"-offline");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(root);
                await p.Wait(state+"?.slots.size===2&&"+state+".header.textContent.startsWith('Custom confirmed')");
                await p.Wait("[...viewInstances.values()].some(v=>v.instanceView==="+J(newRoot)+"&&v.openingInstance&&v.compositionView?.slots.get("+J(left)+")?.mirrors.get('Count')?.input.value==='52'&&!v.compositionView.module)");
                if(compiled)await p.Wait("[...viewInstances.values()].some(v=>nativeFormViews.get(v.compositionView?.layout)?.result?.mode==='grid')",90);
                await p.Open(newRoot);await p.Wait(newState+"?.slots.size===2");
                That((await p.Eval("!"+state+".module&&!"+newState+".module"))!.GetValue<bool>(),"Revoked renderer still executes");
            }
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                That(result["stdout"].S().Contains("composition-value=52")&&result["stdout"].S().Contains("custom-grid=20,0"),"Detached replay did not use the new confirmed data and native scoped Grid provider");
                string rebuilt=File.ReadAllText(Path.Combine(result["output"].S(),"composed.celem"));
                string created=File.ReadAllText(Path.Combine(result["output"].S(),"overlay-view-Customnew.celem"));
                That(rebuilt.Contains("provide Confectory.BaseUI::Grid with Custom.Layout::GridBody;")&&
                    rebuilt.Contains("provide Confectory.BaseUI::Stack with Custom.Layout::StackBody;")&&!created.Contains("provide "),
                    "Explicit provider was lost or an implicit role became a runtime override");
                That(rebuilt.Contains("module "+module+";")&&rebuilt.Contains("Custom confirmed")&&created.Contains("module "+module+";")&&created.Contains("New custom")&&created.Contains("editorMain = \"base-ui-grid\";"),"Native composed Module declaration not reconstructed");
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
            Same(source+"-offline",original);
            pass(compiled?"approved custom native Module layout in Home and standalone isolated BrowserWasm, startup grid/menu stack, independent captured Run and shared edits, native new composition and independent renderer lifetimes, canonical Save and approval withdrawal/restart":"Home composition opening with captured Run, custom Module declaration approval identity, composition Save and unapproved fallback");
        }
        finally
        {
            Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_BUNDLE",priorPath);
            Environment.SetEnvironmentVariable("CONFECTORY_MODULE_RENDERER_DIGEST",priorDigest);
        }
    }
    async Task HomeComposition(string source,string store,string digest,bool compiled,string anchor,string root,string left,string module)
    {
        string config=source+"-home.json";
        File.WriteAllText(config,J(new{projects=new[]{new{id="views",label="Project views",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval=digest}}}));
        await using var host=await StartHome(config);
        await using var page=await browser.NewPage(host.Url);
        string Inside(string expression)=>"document.querySelector('iframe[data-project=views]').contentWindow.eval("+J(expression)+")";
        string Opening="[...viewInstances.values()].find(v=>v.openingInstance&&v.instanceView==="+J(root)+")?.compositionView";
        string Menu="[...viewInstances.values()].find(v=>!v.openingInstance&&v.instanceView==="+J(root)+")?.compositionView";
        string Mirror(string state)=>state+"?.slots.get("+J(left)+")?.mirrors.get('Count')";
        string confirmed="documents.get("+J(anchor)+")?.fields.get('Count')";
        await page.Fill("document.querySelector('#home-token')",host.Token);await page.Click("document.querySelector('#home-connect')");
        await page.Wait("!document.querySelector('#catalog').hidden");await page.Click("document.querySelector('[data-open-project=views]')");
        await page.Wait("editors.get('views')?.ready===true");
        await page.Wait(Inside(Mirror(Opening)+"?.input.value==='3'"));
        long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await page.Click(Inside("document.querySelector('#project-views')"));
        await page.Click(Inside("document.querySelector('[data-view-instance="+J(root)+"]')"));
        await page.Wait(Inside(Mirror(Menu)+"?.input.value==='3'"));
        if(compiled)
        {
            await page.Wait(Inside(Opening+"?.module?.result?.mode==='grid'&&"+Menu+"?.module?.result?.mode==='stack'"),100);
            That((await page.Eval(Inside(Opening+".grid.dataset.moduleRenderer==="+J(module)+"&&"+Opening+".module.frame.contentDocument===null&&"+Opening+".module.frame!=="+Menu+".module.frame&&"+Opening+".module.result.layout[1]>"+Opening+".module.result.layout[5]")))!.GetValue<bool>(),"Home did not run the approved sandboxed pack");
            await page.Eval(Inside("window.approvedOpeningFrame="+Opening+".module.frame;true"));
        }
        await page.Fill(Inside(Mirror(Opening)+".input"),"51");
        await page.Wait(Inside(Mirror(Menu)+".input.value==='51'&&"+confirmed+".dirty"));
        That(Frames(store).Count==4&&host.Results==0,"Presentation or draft invoked a build or commit");
        await page.Click(Inside(Mirror(Menu)+".actions.get('save')"));
        await page.Wait("editors.get('views').info.revision===5&&"+Inside(confirmed+".saved.value===51&&!"+confirmed+".pending"));
        if(host.Trace is { } trace)
        {
            var log=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains("execve(")&&!log.Contains("csc.dll")&&!log.Contains(source+"/")&&
                !log.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/")),
                "Home composition open or Save accessed project inputs, a project DLL or compiler");
        }
        await page.Fill(Inside(Mirror(Menu)+".input"),"52");
        await page.Click("document.querySelector('#run')");
        await page.Wait("editors.get(selected).jobs.some(j=>j.state==='awaiting-approval')");
        string job=(await page.Eval("editors.get(selected).jobs.find(j=>j.state==='awaiting-approval').id")).S();
        var review=await host.Review(job);
        That(review["revision"].I()==5&&host.Results==0,"Unexpected run before approval");
        await page.Click(Inside(Mirror(Opening)+".actions.get('save')"));
        await page.Wait("editors.get('views').info.revision===6&&"+Inside(confirmed+".saved.value===52&&!"+confirmed+".pending"));
        await page.Fill(Inside(Mirror(Opening)+".input"),"53");
        await host.Command("approve "+job+" "+review["approval"].S());
        await page.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",150);
        That((await page.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Approved Home composition Run failed");
        await page.Wait("jobLogs.get("+J(job)+")?.includes('composition-value=51')");
        That((await page.Eval("jobLogs.get("+J(job)+").includes('custom-grid=20,0')"))!.GetValue<bool>(),"Native scoped Grid did not use the explicit provider");
        That((await page.Eval(Inside(Mirror(Menu)+".input.value==='53'&&"+confirmed+".saved.value===52&&"+confirmed+".dirty"+
            (compiled?"&&window.approvedOpeningFrame==="+Opening+".module.frame":""))))!.GetValue<bool>()&&Frames(store).Count==6,
            "Run changed presentation, confirmed revision or draft");
    }
}
