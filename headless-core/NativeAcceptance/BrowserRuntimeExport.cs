using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task UiOrderLayout()=>BrowserRuntimeExport(false);
    public Task BrowserRuntimeExport()=>BrowserRuntimeExport(true);
    public Task UiOrderHierarchy()=>BrowserRuntimeExport(false,true);
    async Task BrowserRuntimeExport(bool export,bool hierarchy=false)
    {
        // Existing native target workload is optional: no auto installation.
        string sdk=Path.GetDirectoryName(Path.GetFullPath(tools.Dotnet))!;
        if(export&&!Directory.Exists(Path.Combine(sdk,"packs","Microsoft.NET.Runtime.WebAssembly.Sdk")))
            throw new PlatformNotSupportedException("BrowserWasm acceptance needs the already installed .NET WASM tools workload");
        const string ns="Layout.Sample",panel=ns+"::Panel",control=ns+"::Control",plus=ns+"::Plus",minus=ns+"::Minus";
        string source=Path.Combine(tools.Root,export?"browser-layout":hierarchy?"ui-order-hierarchy":"ui-order-layout"),store=source+"-store",config=source+"-home.json",outRoot=source+"-exports";
        Directory.CreateDirectory(source);Directory.CreateDirectory(outRoot);
        string[] packs=["ui-order","base-ui","window-placement","runtime-base","window","render-input","host-loop"];
        string[] names=["UIOrder","BaseUI","WindowPlacement","RuntimeBase","Window","RenderInput","HostLoop"];
        void CopyPack(string from,string to)
        {
            Directory.CreateDirectory(to);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,from)).Where(file=>Path.GetExtension(file) is ".cpack" or ".celem" or ".csbody"))
                HostTools.WriteFixture(Path.Combine(to,Path.GetFileName(file)),File.ReadAllBytes(file));
        }
        foreach(string pack in packs)CopyPack("packs/"+pack,Path.Combine(source,"packs",pack));
        CopyPack("targets/dotnet",Path.Combine(source,"dotnet"));CopyPack("targets/browser-wasm",Path.Combine(source,"browser"));
        Write(source,"project.cproj",$$"""
            project {{ns}} version "1" {
              standalone true; entry {{ns}}::Main;
              registry Confectory.Build.DotNet "dotnet/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              registry Confectory.Build.BrowserWasm "browser/pack.cpack"; dependency Confectory.Build.BrowserWasm version "0.1.0";
              target portable Confectory.Build.DotNet::Portable; target browser Confectory.Build.BrowserWasm::Platform;
              {{string.Join("\n",packs.Zip(names,(pack,name)=>$"registry Confectory.{name} \"packs/{pack}/pack.cpack\"; dependency Confectory.{name} version \"0.1.0\";"))}}
              element Main function "main.celem"; element MainBody implementation "main-body.celem";
              element Panel object "panel.celem"; element Control object "control.celem"; always {{panel}}; always {{control}};
              element Input module "input.celem"; element Plus implementation "plus.celem"; element Minus implementation "minus.celem";
              element PlusContext object "plus-context.celem"; element MinusContext object "minus-context.celem";
            }
            """);
        Write(source,"panel.celem",$"object {panel} {{ use schema Confectory.UIOrder::PanelLayout; data Id = 1; data X = 20; data Y = 20; data Width = 240; data Height = 140; data Order = 1; }}");
        Write(source,"control.celem",$"object {control} {{ use schema Confectory.UIOrder::ControlLayout; data Id = 1; data Panel = {panel}; data X = 20; data Y = 30; data Width = 80; data Height = 40; data Action = {plus}; }}");
        Write(source,"input.celem",$"module {ns}::Input {{ require Confectory.UIOrder::Activate (int) -> int; }}");
        Write(source,"plus-context.celem",$"object {ns}::PlusContext {{ module {ns}::Input; provide Confectory.UIOrder::Activate with {plus}; }}");
        Write(source,"minus-context.celem",$"object {ns}::MinusContext {{ module {ns}::Input; provide Confectory.UIOrder::Activate with {minus}; }}");
        Write(source,"plus.celem",$"implementation {plus} for Confectory.UIOrder::Activate (int value) -> int {{ body common \"plus.csbody\"; }}");
        Write(source,"minus.celem",$"implementation {minus} for Confectory.UIOrder::Activate (int value) -> int {{ body common \"minus.csbody\"; }}");
        Write(source,"plus.csbody","return value+1;");Write(source,"minus.csbody","return value-1;");
        Write(source,"main.celem",$$"""
            function {{ns}}::Main () -> int {
              provide {{ns}}::Main with {{ns}}::MainBody;
              provide Confectory.Window::CreateSurfaces with Confectory.Window::CreateSurfacesBody;
              provide Confectory.Window::Close with Confectory.Window::CloseBody;
              provide Confectory.RenderInput::Draw with Confectory.Window::DrawBody;
              provide Confectory.RenderInput::Pump with Confectory.Window::PumpBody;
            }
            """);
        Write(source,"main-body.celem",$$"""
            implementation {{ns}}::MainBody for {{ns}}::Main () -> int {
              import Confectory.UIOrder::Create as Create () -> string;
              import Confectory.UIOrder::Update as Update (string,string,string) -> string;
              import Confectory.UIOrder::Compose as Compose (string,int[]) -> string;
              import Confectory.UIOrder::Hit as Hit (string,int,int) -> int[];
              import Confectory.Window::CreateSurfaces as Open (string[],int,int) -> long[];
              import Confectory.Window::Close as Close (long[],int) -> void;
              import Confectory.RenderInput::Draw as Draw (long[],int,int[],string[]) -> void;
              import Confectory.RenderInput::Pump as Pump (long[]) -> int[];
              import Confectory.HostLoop::Run as Run (string) -> int;
              import Confectory.UIOrder::Activate as Plus (int) -> int in {{ns}}::PlusContext;
              import Confectory.UIOrder::Activate as Minus (int) -> int in {{ns}}::MinusContext;
              body common "main.csbody";
            }
            """);
        Write(source,"main.csbody",$$$$"""
            var linked=System.Linq.Enumerable.Single(AppDomain.CurrentDomain.GetAssemblies(),a=>System.Linq.Enumerable.Contains(a.GetManifestResourceNames(),"public-linkage.json",StringComparer.Ordinal));
            using var stream=linked.GetManifestResourceStream("public-linkage.json")??throw new InvalidOperationException("Linked layout catalog unavailable");
            using var catalog=System.Text.Json.JsonDocument.Parse(stream);
            System.Text.Json.JsonElement Data(string id)=>System.Linq.Enumerable.First(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("typedData");
            var panel=Data("{{{{panel}}}}");var control=Data("{{{{control}}}}");
            int Read(System.Text.Json.JsonElement e,string name)=>e.GetProperty(name).GetProperty("scalar").GetInt32();
            int[] Bounds(System.Text.Json.JsonElement e)=>new[]{Read(e,"X"),Read(e,"Y"),Read(e,"Width"),Read(e,"Height")};
            string action=control.GetProperty("Action").GetProperty("reference").GetString()!;
            if(control.GetProperty("Panel").GetProperty("reference").GetString()!="{{{{panel}}}}")throw new InvalidOperationException("Unsupported explicit layout binding");
            int pId=Read(panel,"Id"),cId=Read(control,"Id"),value=0;
            string state=calls.Create.Invoke();
            state=calls.Update.Invoke(state,"open",System.Text.Json.JsonSerializer.Serialize(new{id=pId,bounds=Bounds(panel),order=Read(panel,"Order"),controls=new[]{new{id=cId,bounds=Bounds(control)}}}));
            string frame=calls.Compose.Invoke(state,new[]{0,0,640,360});
            using var parsed=System.Text.Json.JsonDocument.Parse(frame);
            var row=parsed.RootElement.GetProperty("windows")[0];int[] pb=System.Text.Json.JsonSerializer.Deserialize<int[]>(row.GetProperty("bounds"))!,cb=System.Text.Json.JsonSerializer.Deserialize<int[]>(row.GetProperty("controls")[0].GetProperty("bounds"))!;
            if(!OperatingSystem.IsBrowser()){Console.WriteLine("layout "+pb[0]+","+pb[1]+" action="+(action=="{{{{plus}}}}"?calls.Plus.Invoke(0):calls.Minus.Invoke(0)));return 0;}
            long[] surfaces=calls.Open.Invoke(new[]{"Layout"},640,360);string token=Guid.NewGuid().ToString("N");
            bool stop=false,closed=false;int[] capture=new int[3];
            void Draw(){calls.Draw.Invoke(surfaces,0,new[]{0,0,640,360,0x101820,pb[0],pb[1],pb[2],pb[3],0x314c68,cb[0],cb[1],cb[2],cb[3],value<0?0xe04030:value>0?0x30e040:0x50789a},new[]{"","Panel","Button"});}
            bool Step(){if(stop)return false;var events=calls.Pump.Invoke(surfaces);for(int i=0;i<events.Length;i+=6){int type=events[i+1];if(type==1)capture=calls.Hit.Invoke(frame,events[i+2],events[i+3]);if(type==2){var hit=calls.Hit.Invoke(frame,events[i+2],events[i+3]);if(capture[0]==pId&&capture[1]==cId&&capture[2]==0&&hit[0]==pId&&hit[1]==cId&&hit[2]==0)value=action=="{{{{plus}}}}"?calls.Plus.Invoke(value):action=="{{{{minus}}}}"?calls.Minus.Invoke(value):throw new InvalidOperationException("Unknown approved event provider");capture=new int[3];}}Draw();return true;}
            void Close(){if(closed)return;calls.Close.Invoke(surfaces,-1);closed=true;}
            AppContext.SetData("Confectory.HostLoop."+token,new object[]{(Func<bool>)Step,(Action)Close,(Action)(()=>stop=true),(Func<bool>)(()=>closed)});
            Draw();return calls.Run.Invoke(token);
            """);
        if(hierarchy)
        {
            // A second native run uses all newly authored layout objects
            // through the existing pack contract, never an editor-only model.
            Write(source,"main.csbody",$$$$"""
                using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
                System.Text.Json.JsonElement Data(string id)=>System.Linq.Enumerable.First(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()==id).GetProperty("typedData");
                var panel=Data("{{{{ns}}}}::Secondpanel");var control=Data("{{{{ns}}}}::Secondcontrol");
                int Read(System.Text.Json.JsonElement e,string name)=>e.GetProperty(name).GetProperty("scalar").GetInt32();
                int[] Bounds(System.Text.Json.JsonElement e)=>new[]{Read(e,"X"),Read(e,"Y"),Read(e,"Width"),Read(e,"Height")};
                if(control.GetProperty("Panel").GetProperty("reference").GetString()!="{{{{ns}}}}::Secondpanel"||control.GetProperty("Action").GetProperty("reference").GetString()!="{{{{minus}}}}")throw new InvalidOperationException("Incorrect layout binding");
                string state=calls.Create.Invoke();
                state=calls.Update.Invoke(state,"open",System.Text.Json.JsonSerializer.Serialize(new{id=Read(panel,"Id"),bounds=Bounds(panel),order=Read(panel,"Order"),controls=new[]{new{id=Read(control,"Id"),bounds=Bounds(control)}}}));
                string frame=calls.Compose.Invoke(state,new[]{0,0,640,360});
                int[] hit=calls.Hit.Invoke(frame,120,75);
                Console.WriteLine("new layout="+hit[0]+","+hit[1]+" action="+calls.Minus.Invoke(0));
                return hit[0]==2&&hit[1]==2?0:1;
                """);
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        // The normal local editor is used before the independent export.
        await using(var server=await tools.Server(source,store,approval,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            if(hierarchy)
            {
                string panel2=ns+"::Secondpanel",control2=ns+"::Secondcontrol";
                long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
                await Monitor(p);await Monitor(q);
                await p.Eval("finderSelection.add("+J(panel)+");renderSelection()");
                await p.Click("document.querySelector('#layout-open')");
                string Query(string css)=>"document.querySelector("+J(css)+")";
                await p.Wait(Query($"[data-layout-panel='{panel}'] [data-layout-select='{control}']")+"!==null");
                That(!(await p.Eval(Query($"[data-layout-select='{control}']")+".checked"))!.GetValue<bool>(),"Hierarchy refresh selected another user's field");
                await p.Click(Query("#layout-new-panel"));
                async Task Create(string schema,string name,string id,(string Field,string Value)[] values)
                {
                    string lookup="schemaEditBootstrap.get("+J("Confectory.UIOrder/"+schema)+")?.owner";
                    await p.Wait(lookup+"&&documents.get("+lookup+")?.fields.get('object:new')?.objectForm.schemaName.value==="+J("Confectory.UIOrder/"+schema));
                    string anchor=(await p.Eval(lookup)).S(),f=Page.Field(anchor,"object:new");
                    await p.Fill(f+".querySelector('[data-part=name]')",name);
                    foreach(var (field,value) in values)await p.Fill(f+".querySelector("+J("[data-initial-field='"+field+"']")+")",value);
                    await p.Click(Page.State(anchor,"object:new")+".save");
                    await p.Wait("catalogEntries.has("+J(id)+")&&layoutState.ids.has("+J(id)+")");
                }
                await Create("PanelLayout","Secondpanel",panel2,[("Id","2"),("X","100"),("Y","50"),("Width","200"),("Height","120"),("Order","2")]);
                await p.Wait("!layoutState.loading&&layoutState.panels.includes("+J(panel2)+")");
                await p.Click(Query($"[data-layout-new-control='{panel2}']"));
                await Create("ControlLayout","Secondcontrol",control2,[("Id","2"),("X","10"),("Y","10"),("Width","70"),("Height","40"),("Action",J(Ref(minus)))]);
                await p.Wait(Query($"[data-layout-panel='{panel2}'] [data-layout-select='{control2}']")+"!==null");
                await q.Open(control2);await q.Confirm(control2,"Panel",J(Ref(panel2)));
                await q.Confirm(control2,"Action",J(Ref(minus)));
                string prop=Query($"[data-layout-properties='{control2}'] [data-layout-field=Panel]");
                await p.Fill(prop,panel);
                await p.Wait("layoutValue("+J(control2)+",'Panel')==="+J(panel));
                await p.Fill(Query($"[data-layout-properties='{control2}'] [data-layout-field=X]"),"25");
                await p.Wait("layoutDirty().length===2&&!document.querySelector('#layout-save').disabled");
                await q.Input(control2,"X","31");await q.Wait(Page.State(control2,"X")+".dirty");
                await p.Click(Query("#layout-save"));await q.Button(control2,"X","반박");await p.Wait("tableGroup===null");
                That(Frames(store).Count==2&&(await p.Eval("layoutDirty().length===2"))!.GetValue<bool>(),"Rebuttal partially changed a new control's hierarchy");
                await q.Click(Page.State(control2,"X")+".reset");await q.Wait("!"+Page.State(control2,"X")+".dirty");
                await p.Click(Query("#layout-save"));await q.Confirm(control2,"Panel",J(Ref(panel)));await q.Confirm(control2,"X","25");
                await p.Wait("!document.querySelector('#layout-undo').disabled");
                That(Frames(store).Count==3,"Hierarchy grouped reparent was not atomic");
                await p.Click(Query("#layout-undo"));await q.Confirm(control2,"Panel",J(Ref(panel2)));await q.Confirm(control2,"X","10");
                That(Frames(store).Count==4,"Hierarchy grouped Undo was not atomic");
                await p.Wait("recorded.some(r=>r.path==='/api/propose'&&r.body.saveGroup)");
                That((await p.Eval("recorded.filter(r=>r.path==='/api/propose').every(r=>Object.keys(r.body).every(k=>['id','field','version','basis','saveGroup','undoRevision'].includes(k))&&(r.body.saveGroup??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version')&&(r.body.basis??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Layout proposals disclosed proposed values");
                await q.Wait("notices.some(n=>n.kind==='proposal'&&n.group)");
                That((await q.Eval("notices.filter(n=>n.kind==='proposal').every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','group','affected'].includes(k))&&(n.affected??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Layout proposal notices disclosed draft values");
                if(server.Trace is { } trace)
                {
                    string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                    That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&
                        !observed.Contains(source+"/",StringComparison.Ordinal)&&!observed.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Hierarchy Save accessed source/compiler");
                }
                Same(source,original);
            }
            else
            {
            await p.Open(panel);await p.Open(control);await q.Open(panel);await q.Open(control);
            await p.Eval("finderSelection.add("+J(panel)+");finderSelection.add("+J(control)+");renderSelection()");
            await p.Click("document.querySelector('#layout-open')");
            string Query(string css)=>"document.querySelector("+J(css)+")";
            string drag=Query($"[data-layout-drag='{panel}']");
            string actionInput=Query($"[data-layout-properties='{control}'] [data-layout-field=Action]");
            await p.Wait("document.querySelector('#layout-canvas').dataset.invalid==='0'&&"+Query($"#layout-canvas [data-layout-id='{panel}'] [data-layout-id='{control}']")+"!==null");
            string field=Page.State(panel,"X");
            await p.PointerDrag(drag,60,40);
            await p.Wait(field+".dirty&&"+field+".input.value==='80'&&"+Page.State(panel,"Y")+".input.value==='60'");
            await q.Confirm(panel,"X",20);
            await p.Fill(actionInput,minus);
            await p.Wait(Page.State(control,"Action")+".dirty");
            if(!export)
            {
                await q.Input(panel,"X","31");await q.Wait(Page.State(panel,"X")+".dirty");
                await p.Click("document.querySelector('#layout-save')");
                await q.Button(panel,"X","반박");await p.Wait("tableGroup===null");
                That(Frames(store).Count==0&& (await p.Eval(field+".dirty&&"+Page.State(control,"Action")+".dirty"))!.GetValue<bool>(),"Rebuttal partially changed the layout");
                await q.Click(Page.State(panel,"X")+".reset");await q.Wait("!"+Page.State(panel,"X")+".dirty");
                await using var r=await Login(server,"reader");await r.Open(panel);await r.Open(control);
                await r.Eval("finderSelection.add("+J(panel)+");finderSelection.add("+J(control)+");renderSelection()");
                await r.Click("document.querySelector('#layout-open')");
                await r.Wait("document.querySelector('#layout-canvas').dataset.invalid==='0'");
                That((await r.Eval("document.querySelector('#layout-save').disabled&&[...document.querySelectorAll('#layout-properties input,#layout-properties select')].every(x=>x.disabled)"))!.GetValue<bool>(),"Read-only layout could mutate data");
            }
            await p.Click("document.querySelector('#layout-save')");
            await p.Confirm(panel,"X",80);await p.Confirm(panel,"Y",60);await p.Confirm(control,"Action",Ref(minus));
            await q.Confirm(panel,"X",80);await q.Confirm(control,"Action",Ref(minus));
            await p.Wait("!document.querySelector('#layout-undo').disabled");
            That(Frames(store).Count==1,"Layout group did not commit once");
            await p.Click("document.querySelector('#layout-undo')");await p.Confirm(panel,"X",20);await p.Confirm(panel,"Y",20);await p.Confirm(control,"Action",Ref(plus));
            // A later confirmation of the same value is not proof that
            // the peer has observed the inverse and following commit.
            await q.Confirm(panel,"X",20);await q.Confirm(panel,"Y",20);await q.Confirm(control,"Action",Ref(plus));
            await p.Wait("tableGroup===null&&document.querySelector('#layout-save').disabled");
            That(Frames(store).Count==2,"Layout Undo did not commit once");
            if(!export)
            {
                string resize=Query($"[data-layout-resize='{panel}']");
                await p.Wait("document.querySelector('#layout-save').disabled&&"+Query($"[data-layout-id='{panel}']")+".style.width==='240px'");
                await p.PointerDrag(resize,30,20);
                await p.Wait(Page.State(panel,"Width")+".input.value==='270'&&"+Page.State(panel,"Height")+".input.value==='160'");
                await p.Fill(Query($"[data-layout-properties='{panel}'] [data-layout-field=Order]"),"3");
                await p.Click("document.querySelector('#layout-save')");
                await q.Confirm(panel,"Width",270);await q.Confirm(panel,"Height",160);await q.Confirm(panel,"Order",3);
                await p.Wait("!document.querySelector('#layout-undo').disabled");
                That(Frames(store).Count==3,"Resize/order saved partially");
                await p.Click("document.querySelector('#layout-undo')");await p.Confirm(panel,"Width",240);await p.Confirm(panel,"Height",140);await p.Confirm(panel,"Order",1);
                That(Frames(store).Count==4,"Resize/order Undo saved partially");
            }
            await p.PointerDrag(drag,60,40);
            await p.Wait(field+".dirty&&"+field+".input.value==='80'&&"+Page.State(panel,"Y")+".input.value==='60'");
            await p.Fill(actionInput,minus);
            await p.Wait(Page.State(control,"Action")+".dirty&&!document.querySelector('#layout-save').disabled");
            await p.Click("document.querySelector('#layout-save')");
            foreach(var page in new[]{p,q})
            {
                await page.Confirm(panel,"X",80);await page.Confirm(panel,"Y",60);await page.Confirm(control,"Action",Ref(minus));
            }
            await p.Wait("tableGroup===null&&document.querySelector('#layout-save').disabled");
            That(Frames(store).Count==(export?3:5),"Final layout Save did not commit once");
            }
        }
        if(hierarchy)
        {
            await using(var server=await tools.Server(source,store,approval,resume:true))
            {
                await using var p=await Login(server,"reader");
                await p.Open(ns+"::Secondpanel");await p.Open(ns+"::Secondcontrol");
                await p.Confirm(ns+"::Secondcontrol","Panel",J(Ref(ns+"::Secondpanel")));
                await p.Confirm(ns+"::Secondcontrol","X","10");
                await p.Eval("finderSelection.add("+J(ns+"::Secondpanel")+");renderSelection()");
                await p.Click("document.querySelector('#layout-open')");
                await p.Wait("document.querySelector("+J($"[data-layout-panel='{ns}::Secondpanel'] [data-layout-select='{ns}::Secondcontrol']")+")!==null&&document.querySelector('#layout-new-panel').hidden");
            }
            var hierarchyReceipt=await Build(store,4,approval,"portable");
            try{That(hierarchyReceipt["stdout"].S().Contains("new layout=2,2 action=-1"),"Native layout composition/hit differs: "+hierarchyReceipt.ToJsonString());}
            finally{DeleteBuild(hierarchyReceipt,tools.BuildTemp);}
            Same(source,original);
            pass("native UIOrder selected panel discovers actual children, typed panel/control creation, reference reparent plus grouped geometry Save/Undo, peer deltas, and native runtime Compose/Hit and Function invocation");
            return;
        }
        Same(source,original);That(Frames(store).Count==(export?3:5),"Unexpected layout commit history");
        pass("native UIOrder panel/control geometry and exact Function association shared drafts, actual drag and grouped Save/Undo, peer deltas and source/compiler isolation");
        if(!export)return;
        File.WriteAllText(config,J(new{projects=new[]{new{id="layout",label="Layout runtime",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,runtimeExportRoot=outRoot}}}));
        string package,assetId;
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('[data-open-project=layout]')");
            await p.Wait("editors.get('layout')?.ready===true");
            string asset=Path.Combine(tools.Root,"browser-export-asset.txt");HostTools.WriteFixtureText(asset,"confirmed independent browser resource");
            await p.Click("document.querySelector('#resource-toggle')");await p.Wait("editors.get('layout').resources?.revision===0");
            await p.ChooseFile("#resource-file",asset);await p.Wait("editors.get('layout').resourceDraft?.file.name==='browser-export-asset.txt'");
            await p.Click("document.querySelector('#resource-import')");await p.Wait("editors.get('layout').resources?.revision===1&&editors.get('layout').resourceDraft===null");
            assetId=(await p.Eval("editors.get('layout').resources.items[0].id")).S();await p.Click("document.querySelector('#resource-close')");
            await p.Fill("document.querySelector('#run-target')","browser");
            That((await p.Eval("document.querySelector('#run').disabled&&document.querySelector('#build').disabled&&!document.querySelector('#runtime-export').disabled"))!.GetValue<bool>(),"BrowserWasm export not isolated from normal Run");
            await p.Click("document.querySelector('#runtime-export')");
            await p.Wait("editors.get(selected).jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval("editors.get(selected).jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);That(review["target"].S()=="browser"&&review["revision"].I()==3&&review["resourceRevision"].I()==1&&review["execute"]!.GetValue<bool>()==false,"Exact browser export approval differs");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait("editors.get(selected).jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",600);
            That((await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Browser export failed: "+await p.Eval("editors.get(selected).jobs.find(j=>j.id==="+J(job)+").message"));
            package=await host.Artifact(job);
        }
        var receipt=Parse(File.ReadAllText(Path.Combine(package,"runtime-package.json")));
        That(receipt["target"].S()=="browser"&&receipt["revision"].I()==3&&receipt["resourceRevision"].I()==1&&!receipt["executed"]!.GetValue<bool>()&&!receipt["backendRequired"]!.GetValue<bool>(),"Independent package receipt differs");
        // Test-only static server, with no editor, API or authenticated session.
        await using(var site=new StaticRuntimeSite(package))
        await using(var p=await browser.NewPage("about:blank"))
        {
            await p.Viewport(900,650);await p.NavigateStatic(site.Url);
            await p.Wait("globalThis.confectoryPlatform?.presented>2",60);
            That((await p.Eval("(async()=>await (await fetch("+J("assets/"+assetId)+")).text())()")).S()=="confirmed independent browser resource","Confirmed resource bytes not in static package");
            string Pixel(int x,int y)=>$"Array.from(confectoryPlatform.canvas.getContext('2d').getImageData({x},{y},1,1).data).slice(0,3).join(',')";
            await p.Wait(Pixel(105,95)+"==='80,120,154'");
            var pos=(await p.Eval("(()=>{const r=confectoryPlatform.canvas.getBoundingClientRect();return [r.x+110,r.y+100]})()"))!.AsArray();
            await p.PointerClickAt(pos[0]!.GetValue<double>(),pos[1]!.GetValue<double>());
            await p.Wait(Pixel(105,95)+"==='224,64,48'");
            That((await p.Eval(Pixel(45,55))).S()=="16,24,32","Old unconfirmed geometry rendered");
            That(await p.Eval("confectoryPlatform.bridge.Close()") is { } closed&&closed.GetValue<bool>(),"Browser runtime cleanup failed");
        }
        Same(source,original);That(Frames(store).Count==3,"Independent runtime mutated editor journal");
        pass("exact confirmed BrowserWasm export via Home approval, actual static-only Chromium native UIOrder Compose/Hit and typed Module event provider, no editor server and no original mutation");
    }
}

// Bounded static-only test origin. No request can reach the editor or
// access any path outside the actual exported receipt file map.
sealed class StaticRuntimeSite : IAsyncDisposable
{
    readonly TcpListener listener=new(IPAddress.Loopback,0);
    readonly CancellationTokenSource stop=new();
    readonly Dictionary<string,string> files;
    readonly Task loop;
    readonly List<Task> requests=[];
    public string Url {get;}
    public StaticRuntimeSite(string root)
    {
        files=Directory.GetFiles(root,"*",SearchOption.AllDirectories).ToDictionary(path=>"/"+Path.GetRelativePath(root,path).Replace('\\','/'),StringComparer.Ordinal);
        files.Add("/",files["/index.html"]);listener.Start();Url="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/";loop=Accept();
    }
    async Task Accept()
    {
        try{while(!stop.IsCancellationRequested){var client=await listener.AcceptTcpClientAsync(stop.Token);requests.RemoveAll(task=>task.IsCompleted);requests.Add(Serve(client));}}
        catch(OperationCanceledException){}catch(SocketException) when(stop.IsCancellationRequested){}
    }
    async Task Serve(TcpClient c)
    {
        using(c)try
        {
            using var s=c.GetStream();using var timeout=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var header=new byte[16384];int n=0;
            while(n<header.Length){int read=await s.ReadAsync(header.AsMemory(n,header.Length-n),timeout.Token);if(read<=0)return;n+=read;if(Encoding.ASCII.GetString(header,0,n).Contains("\r\n\r\n"))break;}
            string[] line=Encoding.ASCII.GetString(header,0,n).Split("\r\n")[0].Split(' ');
            if(line.Length!=3||line[0]!="GET"||!files.TryGetValue(Uri.UnescapeDataString(line[1].Split('?')[0]),out string? path)){await s.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(),timeout.Token);return;}
            string mime=Path.GetExtension(path) switch{".html"=>"text/html",".js" or ".mjs"=>"text/javascript",".css"=>"text/css",".json"=>"application/json",".wasm"=>"application/wasm",_=>"application/octet-stream"};
            using var data=File.OpenRead(path);await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {mime}\r\nContent-Length: {data.Length}\r\nConnection: close\r\n\r\n"),timeout.Token);await data.CopyToAsync(s,timeout.Token);
        }catch(Exception e) when(e is IOException or SocketException or OperationCanceledException or ObjectDisposedException){}
    }
    public async ValueTask DisposeAsync(){stop.Cancel();listener.Stop();await loop;await Task.WhenAll(requests);stop.Dispose();}
}
