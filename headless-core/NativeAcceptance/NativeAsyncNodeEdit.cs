using System.Text.Json.Nodes;
using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    async Task AsyncLeafHome()
    {
        string source=Path.Combine(tools.Root,"async-leaf-home"),store=source+"-store",config=source+".json";
        await tools.Emit(source,"--emit-overlay-native-async-fixture");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("StartBody");
        const string model="editors.get('shared')";
        string Row(string id)=>"windows.get("+J(id)+")";
        string Card(string id)=>Row(id)+"?.card";
        string primary=Card(graph);
        string Part(string card,string css)=>In(card+"?.querySelector("+J(css)+")");
        string Tab(string card,string key)=>Part(card,"[data-document-section="+key+"]");
        string Body(string card)=>Part(card,".panel-body");
        string Browse(string id)=>E("[data-browse-id='"+id+"']");
        async Task Enter(HomeHost host,Page p)
        {
            await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        }
        async Task<Page> Open(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Viewport(2200,1160);await Enter(host,p);return p;
        }
        async Task Find(Page p,string id)
        {
            await p.Fill(E("#catalog-search"),id.Split("::")[1]);await p.Click(Browse(id));
            await p.Wait(Tab(Card(id),"flow"));
        }
        async Task Select(Page p,string row,string key)
        {
            await p.Click(Tab(row,key));await p.Wait(Body(row)+".dataset.functionPage==="+J(key));
        }
        async Task<string> BuildAt(HomeHost host,Page p,int revision)
        {
            await p.Click(Q("#build"));
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,120);var jobId=(await p.Eval(pending+".id")).S();var review=await host.Review(jobId);
            That(review["revision"].I()==revision,"Build received wrong revision");
            await host.Command("approve "+jobId+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(jobId)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Build failed "+host.FailureReason(jobId));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(jobId),"reconstruction-receipt.json")));
            return Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll");
        }
        const string marker="$async-node:complete_a",target="node:complete_a",wire="$route:complete_a:completion";
        const string sync="Console.WriteLine(\"completion-a\"); return;";
        const string changed="Console.WriteLine(\"leaf-start\");\nawait global::System.Threading.Tasks.Task.Delay(12);\nConsole.WriteLine(\"leaf-done\"); return;";
        string State(string key)=>In(Page.State(graph,key));
        string f=State(marker),body=State(target),other=State("node:continuation"),route=State(wire),flow=State("$graph")+".saved.graph";
        string Area(string k,string id="complete_a")=>Part(primary,"[data-async-leaf="+id+"] [data-leaf-"+k+"]");
        string toggle=Area("toggle"),code=Area("body"),apply=Area("apply"),cancel=Area("cancel"),note=Area("note");
        string initial="";
        async Task Show(Page p)
        {
            await Find(p,graph);await Select(p,primary,"flow");
            string details=Part(primary,"details[data-blueprint-advanced=complete_a]");
            await p.Wait(details+"?.offsetParent");
            if(!(await p.Eval(details+".open"))!.GetValue<bool>())await p.Click(details+".querySelector('summary')");
            await p.Wait(toggle+"?.offsetParent");
            Console.WriteLine("LEAF Home "+(await p.Eval(note+".textContent")).S());
        }
        async Task Confirm(Page p,int revision,bool enabled)
        {
            await p.Wait(model+".info.revision==="+revision+"&&!"+f+".dirty&&!"+f+".pending&&"+body+".saved.value==="+J(enabled?changed:sync)+
                "&&JSON.parse("+f+".saved.value).enabled==="+J(enabled)+"&&"+toggle+".checked==="+J(enabled));
            var entries=Frames(store);var changes=entries.Last().Commit["Changes"]!.AsArray();
            That(entries.Count==revision&&changes.Count==2&&changes.All(v=>v!["Target"]!["ObjectId"].S()==graph)
                &&changes.Select(v=>v!["Target"]!["FieldId"].S()).ToHashSet().SetEquals([marker,target]),"Wrong Task group");
            var expected=Parse(initial);
            if(enabled){
                var leaf=expected["nodes"]!.AsArray().Single(n=>n!["id"].S()=="complete_a")!;
                leaf["async"]=true;leaf["waitMilliseconds"]=800;leaf["asyncRepeat"]=new JsonObject{["count"]=2,["intervalMilliseconds"]=300};
            }
            var actual=Parse((await p.Eval("JSON.stringify("+flow+")")).S());
            That(JsonNode.DeepEquals(expected,actual),"Graph differs beyond the selected leaf");
            Console.WriteLine("LEAF exact graph and body pair r"+revision+" async="+enabled);
        }
        async Task Execute(HomeHost host,Page p,int revision,bool enabled)
        {
            string dll=await BuildAt(host,p,revision);
            if(enabled)
            {
                foreach(int stop in new[]{0,1,2}){
                    using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(tools.Dotnet){
                        ArgumentList={dll},UseShellExecute=false,RedirectStandardOutput=true,WorkingDirectory=tools.Root
                    })!;
                    try{
                        async Task<string?> Line()=>await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10));
                        That(await Line()=="async-before"&&await Line()=="async-after","Original async prefix");
                        var timer=System.Diagnostics.Stopwatch.StartNew();
                        if(stop==1){
                            await Task.Delay(75);process.Kill(true);
                            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                            That(await Line()==null,"Unexpected continuation on process stop");
                            Console.WriteLine("LEAF process stopped during delay, no continuation");
                        }else{
                            That(await Line()=="leaf-start"&&timer.ElapsedMilliseconds>=700,"Wait missing");
                            Console.WriteLine("LEAF delay observed "+timer.ElapsedMilliseconds+"ms");
                            That(await Line()=="leaf-done","First call incomplete");timer.Restart();
                            if(stop==2){
                                await Task.Delay(50);process.Kill(true);
                                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
                                That(await Line()==null,"Unexpected continuation after stop");
                                Console.WriteLine("LEAF process stopped between iterations, no continuation");
                                continue;
                            }
                            That(await Line()=="leaf-start"&&timer.ElapsedMilliseconds>=240,"Missing interval");
                            Console.WriteLine("LEAF gap "+timer.ElapsedMilliseconds+"ms");
                            That(await Line()=="leaf-done"&&await Line()=="async-continuation"&&await Line()==null,"Wrong order");
                            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));That(process.ExitCode==0,"Execution error");
                        }
                    }finally{if(!process.HasExited)process.Kill(true);}
                }
            }
            var proof=await tools.Command(tools.Dotnet,[dll],30,useTemp:true);
            string expected="async-before\nasync-after\n"+(enabled?"leaf-start\nleaf-done\nleaf-start\nleaf-done":"completion-a")+"\nasync-continuation";
            That(proof.Code==0&&proof.Out.Trim().ReplaceLineEndings("\n")==expected,proof.Out+proof.Err);
            Console.WriteLine("LEAF approved r"+revision+" "+expected.Replace("\n"," → "));
        }
        async Task Route(Page p,string to,int revision)
        {
            await p.Wait(route+"?.input.offsetParent");
            await p.Fill(route+".input",to);await p.Click(route+".save");
            await p.Wait(model+".info.revision==="+revision+"&&"+route+".saved.value==="+J(to)+"&&!"+route+".pending");
            Console.WriteLine("LEAF explicit completion r"+revision+" "+to);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            initial=(await p.Eval("JSON.stringify("+flow+")")).S();
            await p.Wait("!"+toggle+".disabled&&!"+toggle+".checked&&!"+Area("toggle","task")+"&&!"+State("$async-node:task"));
            await p.Fill(other+".input","// keep continuation");
            await p.Fill(body+".input","// same leaf draft");
            await p.Wait(toggle+".disabled&&"+note+".textContent.includes('겹치')");
            await p.Click(body+".reset");await p.Click(toggle);
            await p.Wait(code+".value==="+J(sync));
            await p.Fill(code,new string('한',22000));await p.Wait(apply+".disabled&&"+note+".textContent.includes('64 KiB')");
            await p.Click(cancel);
            await p.Wait("!"+toggle+".checked&&!"+f+".dirty&&"+body+".input.value==="+J(sync));
            await p.Click(toggle);await p.Fill(code,"// apply only");await p.Click(apply);
            await p.Wait(f+".dirty&&!"+f+".save.disabled&&"+body+".input.value==="+J(sync));
            await p.Click(f+".reset");await p.Wait("!"+f+".dirty&&!"+toggle+".checked&&"+other+".dirty");
            That(Frames(store).Count==0&&host.Results==0,"Canceled Task persisted");
            Console.WriteLine("LEAF typed task excluded, overlapping draft blocked, size and both cancels r0");
            var view=await host.ParticipantReply("invite shared LeafViewer viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            string read=Page.State(graph,marker);
            await reader.Wait(read+"?.input.disabled&&"+read+".save.disabled&&"+read+".section.querySelector('[data-leaf-toggle]').disabled");
            await p.Click(toggle);await p.Fill(code,changed);
            foreach(string badWait in new[]{"-1","0.0001","2147483.648"}){
                await p.Fill(Area("wait"),badWait);await p.Wait(apply+".disabled");
            }
            await p.Fill(Area("wait"),"0.8");
            await p.Fill(Area("repeat"),"256");await p.Wait(apply+".disabled");
            await p.Fill(Area("repeat"),"2");await p.Fill(Area("gap"),"-1");await p.Wait(apply+".disabled");
            await p.Fill(Area("gap"),"0.3");
            await p.Wait("!"+f+".dirty&&"+f+".save.disabled&&!"+apply+".disabled&&"+body+".saved.value==="+J(sync));
            await p.Click(apply);
            await p.Wait(f+".dirty&&!"+f+".save.disabled&&"+body+".input.value==="+J(sync)+"&&!JSON.parse("+f+".saved.value).enabled");
            await reader.Wait("!JSON.parse("+read+".saved.value).enabled");
            That(Frames(store).Count==0&&host.Results==0,"Apply wrote a revision or built");
            await p.Click(f+".save");await Confirm(p,1,true);
            await reader.Wait("JSON.parse("+read+".saved.value).enabled");
            await p.Wait(toggle+".disabled&&"+other+".dirty&&"+other+".input.value==='// keep continuation'");
            That(host.Results==0,"Save built the project");
            await Execute(host,p,1,true);
            await p.Wait(route+"?.input.options&&![..."+route+".input.options].some(o=>o.value==='continuation'||o.value==='complete_b')");
            await Route(p,"return:complete_a",2);
            await p.Wait(f+".dataUndo.disabled&&"+note+".textContent.includes('완료 연결')");
            That(Frames(store).Count==2,"Connected inverse attempted");
            await Execute(host,p,2,true);
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Show(p);
            await p.Wait(toggle+".checked&&"+f+".dataUndo.disabled&&"+body+".saved.value==="+J(changed));
            await Route(p,"$unconnected",3);await p.Wait("!"+f+".dataUndo.disabled");
            await p.Click(f+".dataUndo");await Confirm(p,4,false);
            await Execute(host,p,4,false);
            await p.Wait("!"+f+".dataUndo.disabled");await p.Click(toggle);
            await p.Wait(f+".dataUndo.disabled");await p.Click(toggle);
            await p.Wait("!"+f+".dataUndo.disabled&&!"+f+".dirty");
            That(Frames(store).Count==4,"Reverted choice wrote an inverse");
            var invite=await host.ParticipantReply("invite shared LeafPeer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            await p.Click(toggle);await p.Fill(code,"// unsent");
            await p.Eval(In("window.oldApply=document.querySelector('[data-async-leaf=complete_a] [data-leaf-apply]');true"));
            const string newer="Console.WriteLine(\"peer\"); return;";
            await peer.Wait(Page.State(graph,target)+".input");await peer.Save(graph,target,newer,newer);
            await p.Wait(body+".saved.value==="+J(newer)+"&&"+apply+".disabled&&"+code+".value==='// unsent'&&"+f+".dataUndo.disabled");
            await p.Click(cancel);await p.Eval(In("oldApply.click();true"));
            await p.Wait("!"+f+".dirty&&!"+toggle+".checked&&"+body+".input.value==="+J(newer));
            That(Frames(store).Count==5,"Obsolete Apply wrote the old source");
            Console.WriteLine("LEAF connected inverse blocked after restart, exact Undo, stale private plan retained then canceled");
        }
        Same(source,original);
        pass("Home async leaf Apply then Save, isolated draft, linked inverse guard, restart, approved completion and continuation");
        await Navigation();

        async Task Navigation()
        {
            string root=source+"-routes",journal=root+"-store",settings=root+".json";
            await tools.Emit(root,"--emit-overlay-native-async-routes-fixture");
            var originalRoutes=Snapshot(root);var (approved,_)=await tools.Inspect(root,journal);
            File.WriteAllText(settings,J(new{projects=new[]{new{id="shared",label="Routes",root,store=journal,projectFile=Path.Combine(root,"project.cproj"),approval=approved,collaborationOwnerHash=hash}}}));
            await using var host=await StartHome(settings,traceLinux:false);
            await using var p=await Open(host);await Find(p,graph);await Select(p,primary,"flow");
            string PartOf(string selector)=>Part(primary,selector);
            string Nav(string key,string selector)=>PartOf("[data-async-routes='"+key+"'] "+selector);
            string Go(string key,string port="completion")=>Nav(key,"[data-route-go="+port+"]");
            string Port(string key,string port)=>Nav(key,"[data-route-tab="+port+"]");
            string Cell(string key)=>PartOf("[data-cell-select='"+key+"']");
            string Fold(string key)=>PartOf("[data-cell-collapse='"+key+"']");
            string Closed(string key)=>Fold(key)+".getAttribute('aria-expanded')==='false'";
            string back=PartOf("[data-route-back]"),from=State("node:task"),draft=from+".input",
                line=State("$route:task:completion"),panel=Body(primary);
            const string text="// unsaved task body";
            async Task Visit(string key,string port,string to)
            {
                await p.Click(Port(key,port));
                await p.Wait(Go(key,port)+".dataset.routeTarget==="+J(to));
                await p.Click(Go(key,port));
                await p.Wait(back+"?.offsetParent&&"+Cell(to)+".matches(':focus')&&"+Cell(to)+".getAttribute('aria-pressed')==='true'");
            }
            await p.Wait(Go("task")+"?.offsetParent&&"+Go("nested_done")+".disabled&&!"+PartOf("[data-async-routes=continuation]"));
            await p.Click(Cell("task"));await p.Click(Fold("complete_a"));await p.Click(Fold("complete_b"));
            await p.Fill(draft,text);await p.Fill(line+".input","complete_b");
            await p.Wait(Go("task")+".dataset.routeTarget==='complete_a'&&"+Nav("task","[data-route-panel=completion]")+".textContent.includes('초안')");
            await p.Eval("(()=>{const e="+draft+";e.focus();e.setSelectionRange(3,10,'backward');"+panel+".scrollTop=92})()");
            var top=(await p.Eval(panel+".scrollTop")).D();
            await p.Click(Go("task"));
            await p.Wait(Cell("complete_a")+".matches(':focus')&&! ("+Closed("complete_a")+")&&"+Closed("complete_b"));
            await p.Click(back);
            await p.Wait(Closed("complete_a")+"&&"+Closed("complete_b")+"&&"+Cell("task")+".getAttribute('aria-pressed')==='true'&&"+
                draft+".matches(':focus')&&"+draft+".selectionStart===3&&"+draft+".selectionEnd===10&&"+draft+".selectionDirection==='backward'&&"+
                "Math.abs("+panel+".scrollTop-"+J(top)+")<2&&"+line+".input.value==='complete_b'&&"+line+".dirty");
            await p.Click(line+".reset");await Visit("task","next","continuation");await p.Click(back);
            await p.Wait(Port("task","next")+".getAttribute('aria-selected')==='true'&&"+Closed("complete_b"));
            await p.Click(Fold("complete_a"));
            await p.Wait(Cell("nested_done")+".textContent==="+Cell("complete_a")+".textContent&&"+
                Cell("continuation")+".textContent==="+Cell("nested_next")+".textContent");
            await p.Click(Cell("complete_a"));await p.Click(Fold("nested_done"));
            await Visit("complete_a","completion","nested_done");await p.Click(back);
            await p.Wait(Closed("nested_done")+"&&"+Cell("complete_a")+".getAttribute('aria-pressed')==='true'");
            await Visit("complete_a","next","nested_next");await p.Click(back);
            await p.Wait(Go("nested_done","next")+".disabled&&"+Go("nested_done","next")+".textContent.includes('return:complete_a')");
            await p.Click(Port("task","completion"));
            await p.Wait(Closed("nested_done")+"&&"+Closed("complete_b")+"&&"+from+".dirty");
            That(Frames(journal).Count==0&&host.Results==0,"Route navigation persisted or built");
            Console.WriteLine("ROUTES root and nested branch twins, completion vs next, confirmed over draft, range 3..10 and scroll "+top+", folds, zero writes");
            var view=await host.ParticipantReply("invite shared RouteViewer viewer",true);
            await using var reader=await browser.NewPage(host.Url+"project/shared/");
            await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
            string readGo=Q("[data-async-routes=task] [data-route-go=completion]");
            await reader.Wait(Page.State(graph,"$route:task:completion")+".input.disabled");
            await reader.Click(readGo);await reader.Wait(Q("[data-cell-select=complete_a]")+".matches(':focus')");
            await reader.Click(Q("[data-route-back]"));
            await reader.Eval("window.oldRoute="+readGo+";true");
            await host.ParticipantReply("participant shared "+(await reader.Eval("chatParticipant")).S()+" revoke",true);
            await reader.Wait("!connected");await reader.Eval("oldRoute.click()");
            await reader.Wait("!"+Q("[data-route-back]")+"&&!"+Q("[data-async-routes=task]:not([hidden])"));
            await p.Eval(In("window.oldRoute=document.querySelector('[data-async-routes=task] [data-route-go=completion]');true"));
            var before=await tools.Command(tools.Dotnet,[await BuildAt(host,p,0)],30,useTemp:true);
            That(before.Code==0&&before.Out.Trim().ReplaceLineEndings("\n")=="async-before\nasync-after\ncompletion-a\nnested_done\nnested_next\nasync-continuation",before.Out+before.Err);
            Console.WriteLine("ROUTES approved r0 async-before → async-after → completion-a → nested_done → nested_next → async-continuation");
            var writer=await host.ParticipantReply("invite shared RoutePeer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),writer["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            const string path="$route:task:completion";
            await peer.Input(graph,path,"$unconnected");await peer.Button(graph,path);await peer.Confirm(graph,path,"$unconnected");
            await p.Wait(line+".saved.value==='$unconnected'&&"+Go("task")+".disabled&&!"+Go("task")+".dataset.routeTarget");
            await p.Eval(In("oldRoute.click();true"));await p.Wait("!"+back);
            await p.Fill(line+".input","complete_b");await p.Wait(Go("task")+".disabled");await p.Click(line+".reset");
            await peer.Input(graph,path,"complete_b");await peer.Button(graph,path);await peer.Confirm(graph,path,"complete_b");
            await p.Wait(Go("task")+".dataset.routeTarget==='complete_b'");
            await p.Eval(In("oldRoute.click();true"));await p.Wait("!"+back);
            await Visit("task","completion","complete_b");await p.Click(back);
            await p.Wait(from+".dirty&&"+draft+".value==="+J(text));
            That(Frames(journal).Count==2&&host.Results==1,"Unexpected route revision");
            // The document stream can publish the new graph before Home has
            // polled the matching build revision. Do not request a stale job.
            Console.WriteLine("ROUTES peer r2 confirmed, Home at r"+await p.Eval(model+".info.revision"));
            await p.Wait(model+".info.revision===2");
            var proof=await tools.Command(tools.Dotnet,[await BuildAt(host,p,2)],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Trim().ReplaceLineEndings("\n")=="async-before\nasync-after\ncompletion-b\nasync-continuation",proof.Out+proof.Err);
            Same(root,originalRoutes);
            Console.WriteLine("ROUTES viewer read then revoked, obsolete action inert, unconnected draft excluded, approved r2 async-before → async-after → completion-b → async-continuation");
            pass("Home confirmed async destination tabs, scoped round trip, peer rewire and approved ordered execution");
        }
    }

    public async Task NativeAsyncNodeEdit()
    {
        await AsyncLeafHome();
        string source=Path.Combine(tools.Root,"native-async-node-edit"),store=source+"-store",graph=Id("StartBody");
        const string marker="$async-node:continuation",body="node:continuation";
        const string beforeBody="Console.WriteLine(\"async-continuation\"); return;",
            nextBody="Console.WriteLine(\"selected-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"selected-after\"); return;";
        await tools.Emit(source,"--emit-overlay-native-async-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task<JsonObject> Current(Page p)=>Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
        string node=Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='continuation')";
        async Task WaitAsync(Page p,bool enabled)=>await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).enabled==="+(enabled?"true":"false")+
            "&&Boolean("+node+".async)==="+(enabled?"true":"false")+"&&!"+Page.State(graph,marker)+".pending&&!"+Page.State(graph,marker)+".dirty");
        async Task Run(bool enabled)
        {
            var result=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=result["stdout"].S();
                That(output.Contains("async-after",StringComparison.Ordinal), "Original async root did not run");
                if(enabled)That(output.IndexOf("selected-before",StringComparison.Ordinal)>output.IndexOf("async-after",StringComparison.Ordinal)&&
                    output.IndexOf("selected-after",StringComparison.Ordinal)>output.IndexOf("selected-before",StringComparison.Ordinal)&&!output.Contains("async-continuation",StringComparison.Ordinal),"Explicit selected Task did not await in order: "+output);
                else That(output.Contains("async-continuation",StringComparison.Ordinal)&&!output.Contains("selected-after",StringComparison.Ordinal),"Native prior body not restored: "+output);
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await ExpandNativeContract(p,graph,marker);await p.Confirm(graph,body,beforeBody);await WaitAsync(p,false);await r.Wait(Page.State(graph,marker)+".input.disabled");
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            var change=await Current(p);change["enabled"]=true;change["source"]=nextBody;
            await p.Input(graph,marker,change.ToJsonString());await q.Input(graph,body,"Console.WriteLine(\"peer draft\"); return;");
            await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,body,"초안 취소");
            var invalid=change.DeepClone().AsObject();invalid["sourceHash"]=new string('0',64);
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Invalid field value");
            foreach(string bad in new[]{"\"true\"","1","false"})
            {
                var wrong=change.DeepClone().AsObject();wrong["enabled"]=JsonNode.Parse(bad);
                await RejectSubmit(p,graph,marker,wrong.ToJsonString(),store,"Invalid field value");
            }
            int before=Frames(store).Count;await p.Input(graph,marker,change.ToJsonString());await p.Button(graph,marker);
            await WaitAsync(p,true);await WaitAsync(r,true);await p.Confirm(graph,body,nextBody);
            That(Frames(store).Count==before+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Selected Task and body not one receipt");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Node Task Save opened source or invoked compiler/project DLL");
        }
        Directory.Move(source,source+"-offline");await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await WaitAsync(p,true);
            var fabricated=await Current(p);
            fabricated["enabled"]=false;fabricated["source"]="return;";
            await p.Input(graph,marker,fabricated.ToJsonString());
            await RejectSubmit(p,graph,marker,fabricated.ToJsonString(),store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");
            Console.WriteLine("LEAF invalid types, unchanged mode, stale hash and non-original inverse refused");
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitAsync(p,false);await p.Confirm(graph,body,beforeBody);
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitAsync(p,true);await p.Confirm(graph,body,nextBody);
        }
        await Run(true);Same(source+"-offline",original);
        pass("native explicit selected ordinary leaf Task transition in already async root, authored body and exact definition, target-only rebuttal/stale refusal, grouped Undo/redo, source-offline replay and actual ordered Task Build/Run");
    }
}
