using System.Text;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task NativeRootPublic()
    {
        await BranchTripHome(true);
        await BranchTripHome(false);
        string source=Path.Combine(tools.Root,"native-root-public"),store=source+"-store",id=Id("First"),graph=Id("FirstBody"),caller=Id("StartBody");
        const string marker="$root-branches:action",body="node:action",callerBody="body:common";
        await tools.Emit(source,"--emit-overlay-native-public-closed-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Run(int expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Trim().Replace("\r\n","\n")==($"public-branch={expected};data=17\nordinary=17"),"Native public branches differ: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        async Task Mode(Page page,string branch,int count)
        {
            await page.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).branch==="+J(branch)+"&&!"+Page.State(graph,marker)+".pending");
            await page.Wait(Page.State(graph,"$graph")+".saved.graph.exits.done.executionBranch==="+J(branch));
            await page.Wait("catalogEntries.get("+J(id)+").document.publicBranches.length==="+count);
        }
        await using(var initial=await tools.Server(source,store,digest)){}
        await Run(7);
        string? trace=null;long offset=0;
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string target in new[]{graph,id,caller})await page.Open(target);
            await ExpandNativeContract(p,graph,marker);await Mode(p,"success",2);await r.Wait(Page.State(graph,marker)+".input.disabled");
            var change=Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
            change["members"]!.AsArray().Add(new JsonObject{["id"]="retry",["name"]="재시도",["value"]=21});change["branch"]="retry";string next=change.ToJsonString();
            await Monitor(p);trace=server.Trace;if(trace is not null)offset=new FileInfo(trace).Length;
            await p.Input(graph,marker,next);await q.Input(caller,callerBody,"return 1;");await q.Close(caller);await q.Close(graph);await q.Close(id);
            That((await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Public branch draft sent");
            await p.Button(graph,marker);await q.Wait("documents.get("+J(caller)+").fields.get("+J(callerBody)+").incoming?.needsDecision");
            await q.Open(caller);await q.Button(caller,callerBody,"반박");await p.Wait(Pending(graph,marker));
            That(Frames(store).Count==0,"Rebutted public branch partly saved");await q.Button(caller,callerBody,"초안 취소");
            var wrong=change.DeepClone().AsObject();wrong["members"]!.AsArray()[0]!["value"]=99;
            await RejectSubmit(p,graph,marker,wrong.ToJsonString(),store,"Invalid field value");
            await p.Input(graph,marker,next);await p.Button(graph,marker);await Mode(p,"retry",3);await Mode(r,"retry",3);await r.Confirm(graph,body,"return;");
            That(Frames(store).Count==1&&Frames(store).Single().Commit["Changes"]!.AsArray().Count==2,"Public contract and action not one receipt");
            await TargetOnly(p);Same(source,original);
        }
        if(trace is not null)
        {
            string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Public branch Save accessed source/compiler");
        }
        Directory.Move(source,source+"-offline");await Run(21);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Open(id);await ExpandNativeContract(p,graph,marker);await Mode(p,"retry",3);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await Mode(p,"success",2);
        }
        await Run(7);
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await ExpandNativeContract(p,graph,marker);await Mode(p,"success",2);
            await p.Button(graph,marker,"값 그룹 Undo 저장");await Mode(p,"retry",3);
        }
        await Run(21);Same(source+"-offline",original);
        pass("captured native public branch declaration and explicit return selection, exact existing ordinary/IExecutionInvoke consumer, stable prior values, target-only closed consumer rebuttal, wrong member refusal, one receipt, restart, grouped Undo/redo and real Build/Run");
    }

    async Task BranchTripHome(bool closed)
    {
        string source=Path.Combine(tools.Root,closed?"home-public-contract":"home-public-return"),store=source+"-store",config=source+".json";
        await tools.Emit(source,closed?"--emit-overlay-native-public-closed-fixture":"--emit-overlay-native-public-return-fixture");

        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Functions",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string E(string css)=>In(Q(css));
        string graph=Id("FirstBody");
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
            That(proof.Code==0&&proof.Out.Contains("public-branch="+expected+";data=17")&&proof.Out.Contains("ordinary=17"),"Runtime used wrong source "+proof.Out+proof.Err);
            Console.WriteLine("Approved r"+revision+" "+proof.Out.Trim());
            Same(source,original);That(Frames(store).Count==revision,"Build wrote a revision");
        }
        string marker=closed?"$root-branches:action":"$public-return:done";
        string f=In(Page.State(graph,marker));
        string link=Part(primary,"[data-branch-follow=done]"),back=Part(primary,"[data-branch-back=done]");
        string edit=Part(primary,"[data-branch-edit=done]"),picker=Part(primary,"[data-branch-compose]");
        string selected=In(Page.State(graph,"$graph")+".saved.graph.exits.done");
        string Form(string name)=>E("dialog[data-branch-form] [data-branch-"+name+"]");
        async Task Visit(Page p,string id)
        {
            await p.Wait(link+"?.dataset.branchId==="+J(id));
            await p.Click(link);
            await p.Wait(Part(primary,"[data-branch-origin='"+id+"']")+"?.matches(':focus')");
        }
        async Task Edit(Page p)
        {
            await p.Click(edit);await p.Wait((closed?picker:f+".input")+".matches(':focus')");
        }
        async Task Check(Page p,int revision,string branch)
        {
            await p.Wait(model+".info.revision==="+revision+"&&!"+f+".pending&&!"+f+".dirty&&"+selected+".executionBranch==="+J(branch)+"&&"+selected+".value.constant===17");
            That(Frames(store).Count==revision&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==(closed?2:1),"Wrong branch group");
            Console.WriteLine("BRANCH r"+revision+" "+marker+" -> "+branch+" targets="+(closed?2:1));
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");
            var action=In(Page.State(graph,"node:action"));
            await p.Fill(action+".input","return; // personal");
            await Visit(p,"success");await p.Click(Part(primary,"[data-branch-return=done]"));
            await p.Wait(action+".dirty&&"+action+".input.value==='return; // personal'");
            await p.Click(action+".reset");
            await p.Wait(link+".matches(':focus')");
            That(Frames(store).Count==0&&host.Results==0,"Navigation caused write or build");
            var view=await host.ParticipantReply("invite shared BranchViewer viewer",true);
            await using(var reader=await browser.NewPage(host.Url+"project/shared/"))
            {
                await reader.Fill(Q("#token"),view["invitation"].S());await reader.Click(Q("#join"));await reader.Wait("connected");await reader.Open(graph);
                await reader.Wait(Page.State(graph,marker)+".input.disabled");
                That((await ApiResult(reader,"/project/shared/api/propose",new{id=graph,field=marker,version=0}))[0].I()==403,"Viewer proposed branch edit");
                Console.WriteLine("BRANCH viewer locked and 403 "+marker);
            }
            await Visit(p,"success");await p.Eval(In("window.oldBranch=document.querySelector('[data-branch-edit]');true"));await Edit(p);
            if(closed)
            {
                await p.Click(picker);await p.Fill(Form("id"),"success");await p.Fill(Form("name"),"재시도");await p.Fill(Form("number"),"21");
                await p.Wait(Form("apply")+".disabled");await p.Fill(Form("id"),"retry");
                await p.Fill(Form("name"),"완료");await p.Wait(Form("apply")+".disabled");
                await p.Fill(Form("name"),"재시도");await p.Fill(Form("number"),"13");await p.Wait(Form("apply")+".disabled");
                await p.Fill(Form("number"),"2147483648");await p.Wait(Form("apply")+".disabled");
                await p.KeyPress("Escape","Escape",27,0);await p.Wait("!"+f+".dirty&&!"+Form("id"));
                await p.Click(picker);await p.Fill(Form("id"),"retry");await p.Fill(Form("name"),"재시도");await p.Fill(Form("number"),"21");
                await p.Click(Form("apply"));await p.Wait(f+".dirty&&JSON.parse("+f+".input.value).branch==='retry'");
                Console.WriteLine("BRANCH duplicate ID/name/value and overflow blocked, Escape clean, retry private");
            }
            else
            {
                await p.Wait("!"+picker+"&&!"+In(Page.State(graph,"$root-branches:action")));
                await p.Fill(f+".input","none");await p.Click(f+".reset");
                await p.Wait(f+".input.value==='success'");await p.Fill(f+".input","failure");
                Console.WriteLine("BRANCH route only, no public declaration mutation, none cancelled");
            }
            await p.Click(back);await p.Wait(link+".dataset.branchId==='success'&&"+f+".dirty");
            await Visit(p,"success");await Edit(p);
            That(Frames(store).Count==0&&host.Results==0,"Private branch edit leaked");
            await p.Click(f+".save");await Check(p,1,closed?"retry":"failure");
            await p.Click(back);await p.Wait(link+".matches(':focus')");
            await p.Eval(In("oldBranch.click()"));await p.Wait(Body(primary)+".dataset.functionPage==='flow'&&!"+back);
            await Run(host,p,1,closed?"21":"13");
        }
        await using(var host=await StartHome(config,traceLinux:false))
        await using(var p=await Open(host))
        {
            await Find(p,graph);await Select(p,primary,"flow");await Visit(p,closed?"retry":"failure");await Edit(p);
            if(closed)
            {
                await p.Click(picker);await p.Fill(Form("mode"),"retry");
                await p.Wait("![..."+Form("choice")+".options].some(o=>o.value==='retry')");
                await p.Fill(Form("choice"),"success");await p.Click(Form("apply"));
                await p.Wait(f+".dirty&&JSON.parse("+f+".input.value).members.length===2");
                await p.Click(f+".reset");
                await p.Wait("!"+f+".dirty&&JSON.parse("+f+".input.value).branch==='retry'");
                That(Frames(store).Count==1,"Remove preview escaped cancel");
                Console.WriteLine("BRANCH remove preview excludes removed ID, cancel preserves retry");
            }
            await p.Click(f+".dataUndo");await Check(p,2,"success");await p.Click(back);
            await Run(host,p,2,"7");
            await Visit(p,"success");await p.Eval(In("window.staleBranch=document.querySelector('[data-branch-edit]');true"));
            var invite=await host.ParticipantReply("invite shared BranchAuthor editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(Q("#token"),invite["invitation"].S());await peer.Click(Q("#join"));await peer.Wait("connected");await peer.Open(graph);
            if(closed)await ExpandNativeContract(peer,graph,marker);
            await peer.Button(graph,marker,"값 그룹 Undo 저장");await Check(p,3,closed?"retry":"failure");
            await p.Wait(In("!staleBranch.isConnected"));
            await p.Eval(In("staleBranch.click()"));await p.Wait(Body(primary)+".dataset.functionPage==='branches'&&!"+edit);
            That(Frames(store).Count==3&&host.Results==1,"Stale branch navigation changed state");
            Console.WriteLine("BRANCH peer redo invalidated open declaration, retained old button inert");
            if(closed)
            {
                await Select(p,primary,"flow");await Visit(p,"retry");await Edit(p);
                await peer.Open(Id("StartBody"));await peer.Save(Id("StartBody"),"body:common","return 1;","return 1;");
                await p.Wait(model+".info.revision===4");
                await p.Click(picker);await p.Fill(Form("mode"),"retry");await p.Fill(Form("choice"),"success");
                await p.Click(Form("apply"));await p.Click(f+".save");
                await p.Wait("!"+f+".pending&&"+f+".dirty&&"+f+".state.textContent.includes('public_branch_unverified')&&"+selected+".executionBranch==='retry'");
                That(Frames(store).Count==4,"Unverified caller allowed contract change");
                Console.WriteLine("BRANCH changed caller refused after r4, graph retained retry and draft kept");
            }
        }
    }
}
