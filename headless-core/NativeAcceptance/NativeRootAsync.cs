using System.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeRootAsync()
    {
        string source=Path.Combine(tools.Root,"native-root-async"),store=source+"-store",id=Id("Start"),graph=Id("StartBody");
        const string marker="$root-async:action",body="node:action",oldBody="return 0;";
        const string nextBody="Console.WriteLine(\"entry-before\"); await global::System.Threading.Tasks.Task.Delay(5); Console.WriteLine(\"entry-after\"); return 0;";
        await tools.Emit(source,"--emit-overlay-native-entry-sync-fixture");
        // An actual captured native direct caller is outside the entry
        // transition's dependency closure, even when its body is simple.
        string called=source+"-with-caller",calledStore=called+"-store";
        await tools.Emit(called,"--emit-overlay-native-entry-sync-fixture");
        Append(called,"project.cproj","element Caller function \"caller.celem\"; element CallerBody implementation \"caller-body.celem\";");
        Write(called,"caller.celem",$"function {Id("Caller")} () -> int {{ provide {Id("Caller")} with {Id("CallerBody")}; }}");
        Write(called,"caller-body.celem",$"implementation {Id("CallerBody")} for {Id("Caller")} () -> int {{ import {id} as Entry () -> int; body common \"caller.csbody\"; }}");
        Write(called,"caller.csbody","return calls.Entry.Invoke();");
        await EntrySettingsHome(called,true,nextBody);
        await EntrySettingsHome(source,false,nextBody);
        var closedCaller=Snapshot(called);var(calledDigest,_)=await tools.Inspect(called,calledStore);
        await using(var server=await tools.Server(called,calledStore,calledDigest))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            That((await p.Eval("!windows.get("+J(graph)+").fields.has("+J(marker)+")"))!.GetValue<bool>(),"Captured synchronous caller did not block root transition");
            That(Frames(calledStore).Count==0,"Refused root transition changed state");
        }
        Same(called,closedCaller);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(string expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Trim().Replace("\r\n","\n")==expected,"Native entry async execution differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        async Task Mode(Page page,bool enabled)
        {
            await page.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).enabled==="+(enabled?"true":"false")+"&&!"+Page.State(graph,marker)+".pending");
            await page.Wait(Page.State(graph,"$graph")+".saved.graph.profile==="+J(enabled?"async-acyclic-switch-v1":"sync-acyclic-switch-v1"));
            await page.Wait(enabled?"catalogEntries.get("+J(id)+").document.asyncCompletion==='completion'":"!catalogEntries.get("+J(id)+").document.asyncCompletion");
        }
        await using(var initial=await tools.Server(source,store,digest)){}
        await Run("");
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(graph);await page.Open(id);}
            await ExpandNativeContract(p,graph,marker);await Mode(p,false);await r.Wait(Page.State(graph,marker)+".input.disabled");
            var change=Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
            change["enabled"]=true;change["source"]=nextBody;string next=change.ToJsonString();
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(graph,marker,next);await q.Input(graph,body,"return 1;");await q.Close(graph);await q.Close(id);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Entry contract draft sent");
            await p.Button(graph,marker);await q.Wait("documents.get("+J(graph)+").fields.get("+J(body)+").incoming?.needsDecision");
            await q.Open(graph);await q.Button(graph,body,"반박");await p.Wait(Pending(graph,marker));
            That(Frames(store).Count==0,"Rebutted entry contract partly saved");await q.Button(graph,body,"초안 취소");
            var wrong=change.DeepClone().AsObject();wrong["completion"]="none";
            await RejectSubmit(p,graph,marker,wrong.ToJsonString(),store,"Invalid field value");
            await p.Input(graph,marker,next);await p.Button(graph,marker);await Mode(p,true);await Mode(r,true);await r.Confirm(graph,body,nextBody);
            That(Frames(store).Count==1&&Frames(store).Single().Commit["Changes"]!.AsArray().Count==2,"Entry contract/body not one receipt");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Root contract Save accessed source/compiler");
        }
        Directory.Move(source,source+"-offline");await Run("entry-before\nentry-after");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Open(id);await ExpandNativeContract(p,graph,marker);await Mode(p,true);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await Mode(p,false);await p.Confirm(graph,body,oldBody);
        }
        await Run("");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await Mode(p,false);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await Mode(p,true);await p.Confirm(graph,body,nextBody);
        }
        await Run("entry-before\nentry-after");Same(source+"-offline",original);
        pass("direct standalone captured root explicit sync/async entry contract and selected Task body, exact closed dependency, target-only rebuttal, invalid completion refusal, one receipt, source-offline restart, grouped Undo/redo and actual native Build/Run");
    }

    async Task EntrySettingsHome(string source,bool called,string nextBody)
    {
        string store=source+"-home-store",config=source+"-home.json";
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
        async Task Run(HomeHost host,Page p,int revision,string expected)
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
            string output=receipt["report"]!["output"].S();
            var proof=await tools.Command(tools.Dotnet,[Path.Combine(output,"Confectory.App.dll")],30,useTemp:true);
            That(proof.Code==0&&proof.Out.Trim().Replace("\r\n","\n")==expected,"Entry program output "+proof.Out+proof.Err);
            Console.WriteLine("ENTRY approved r"+revision+" "+(expected==""?"sync":expected.Replace("\n"," / ")));
            Same(source,original);That(Frames(store).Count==revision,"Build wrote a revision");
        }
        const string marker="$root-async:action";
        string f=In(Page.State(graph,marker)),body=In(Page.State(graph,"node:action"));
        string Control(string name)=>Part(primary,"[data-function-"+name+"]");
        string toggle=Control("async"),apply=Control("settings-apply"),reset=Control("settings-revert"),text=Control("settings-source");
        async Task Settings(Page p,bool enabled)
        {
            await Select(p,primary,"settings");
            await p.Wait(toggle+"?.checked==="+(enabled?"true":"false")+"&&!"+toggle+".disabled&&"+apply+".disabled");
        }
        async Task Confirm(Page p,int revision,bool enabled)
        {
            await p.Wait(model+".info.revision==="+revision+"&&!"+f+".dirty&&!"+f+".pending&&JSON.parse("+f+".saved.value).enabled==="+(enabled?"true":"false")+
                "&&"+body+".saved.value==="+J(enabled?nextBody:"return 0;")+"&&"+In(Page.State(graph,"$graph"))+".saved.graph.profile==="+J(enabled?"async-acyclic-switch-v1":"sync-acyclic-switch-v1"));
            That(Frames(store).Count==revision&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Entry/body split");
            Console.WriteLine("ENTRY confirmed r"+revision+" async="+enabled+" targets=2");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");
            if(called)
            {
                await Select(p,primary,"settings");await p.Wait("!"+f+"&&!"+toggle);
                That(Frames(store).Count==0&&host.Results==0,"Caller contract changed");
                Same(source,original);Console.WriteLine("ENTRY caller present, no transition");return;
            }
            await p.Fill(body+".input","return 1; // private");
            await Select(p,primary,"settings");
            await p.Wait(toggle+"?.disabled&&"+apply+".disabled");
            await Select(p,primary,"flow");await p.Wait(body+".dirty&&"+body+".input.value==='return 1; // private'");
            await p.Click(body+".reset");
            var viewer=await host.ParticipantReply("invite shared AsyncViewer viewer",true);
            await using(var reader=await browser.NewPage(host.Url+"project/shared/"))
            {
                await reader.Fill(Q("#token"),viewer["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
                await reader.Wait(Page.State(graph,marker)+".input.disabled");
                That((await ApiResult(reader,"/project/shared/api/propose",new{id=graph,field=marker,version=0}))[0].I()==403,"Viewer proposed transition");
            }
            Console.WriteLine("ENTRY overlapping draft retained, viewer locked + 403");
            await Settings(p,false);await p.Click(toggle);
            await p.Wait(Control("settings-count")+".textContent.includes('1개')&&!"+apply+".disabled");
            await p.Fill(text,new string('가',22000));await p.Wait(apply+".disabled");
            await p.Fill(text,nextBody);await Select(p,primary,"flow");await Select(p,primary,"settings");
            await p.Wait(toggle+".checked&&"+text+".value==="+J(nextBody));
            await p.Click(reset);await p.Wait(toggle+".matches(':focus')&&!"+toggle+".checked&&"+apply+".disabled&&!"+f+".dirty");
            await p.Click(toggle);await p.Wait(text+".value==='return 0;'");await p.Click(apply);
            await p.Wait(f+".dirty&&JSON.parse("+f+".input.value).source==='return 0;'");
            await p.Click(f+".reset");
            string icon=In(Page.State(graph,"$node-icon:action"));
            await p.Fill(icon+".input","★");
            await p.Click(In(Row(graph)+".blueprintUI.native"));await Settings(p,false);
            await p.Click(toggle);await p.Fill(text,nextBody);await p.Click(apply);
            await p.Wait(f+".dirty&&JSON.parse("+f+".input.value).source==="+J(nextBody)+"&&"+body+".saved.value==='return 0;'");
            That(Frames(store).Count==0&&host.Results==0,"Preview or Apply persisted or ran");
            Console.WriteLine("ENTRY tab retains selection, revert, apply/reset, private apply zero saves/builds");
            await p.Click(f+".save");await Confirm(p,1,true);
            await p.Wait(icon+".dirty&&"+icon+".input.value==='★'&&"+icon+".saved.value!=='★'");
            await Run(host,p,1,"entry-before\nentry-after");
            await p.Wait(icon+".dirty&&"+icon+".input.value==='★'");
            Console.WriteLine("ENTRY size limit, native view, separate icon draft survived save and Build");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Confirm(p,1,true);await Settings(p,true);
            await p.Click(toggle);await p.Wait(text+".readOnly&&"+text+".value==='return 0;'");
            await p.Click(apply);await p.Wait(f+".dirty&&!JSON.parse("+f+".input.value).enabled");
            await p.Click(f+".save");await Confirm(p,2,false);await Run(host,p,2,"");
            await p.Click(f+".dataUndo");await Confirm(p,3,true);await Run(host,p,3,"entry-before\nentry-after");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Confirm(p,3,true);await Settings(p,true);await p.Click(toggle);
            await p.Eval(In("window.oldApply=document.querySelector('[data-function-settings-apply]');true"));
            var invite=await host.ParticipantReply("invite shared AsyncAuthor editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            await ExpandNativeContract(peer,graph,marker);await peer.Button(graph,marker,"값 그룹 Undo 저장");
            await Confirm(p,4,false);await p.Wait(In("!oldApply.isConnected"));
            await p.Eval(In("oldApply.click()"));await p.Wait("!"+f+".dirty&&!"+toggle+".checked&&"+apply+".disabled");
            That(Frames(store).Count==4&&host.Results==0,"Stale selection persisted");
            Same(source,original);Console.WriteLine("ENTRY restart + peer Undo invalidated staged switch, no implicit saves/builds");
        }
        pass("Home entry settings, caller protection, cancel, explicit async/sync, group Undo, restart, stale peer, approved execution");
    }
}
