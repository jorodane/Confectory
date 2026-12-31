using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task WorkerSourceGraph()=>WorkerSourceGraph(false);
    public Task WorkerNodeImplementation()=>WorkerSourceGraph(true);
    public Task WorkerNodeSupport()=>WorkerSourceGraph(true,true);
    async Task WorkerSourceGraph(bool implementation,bool support=false)
    {
        string source=Path.Combine(tools.Root,support?"worker-node-support":implementation?"worker-node-implementation":"worker-source-graph"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        string nodeFile=Path.Combine(source,"alpha","other-inner.node.json");
        var node=Parse(File.ReadAllText(nodeFile));node["source"]="Console.WriteLine(\"GROUP_ORIGINAL\"); return;";File.WriteAllText(nodeFile,node.ToJsonString());
        if(support)
        {
            // Keep the same real registered leaf. A direct serial return
            // starts at a constant so Run proves the human graph change.
            string path=Path.Combine(source,"alpha","graph.json");
            var native=Parse(File.ReadAllText(path));
            native["nodes"]!.AsArray().RemoveAt(1);
            native["edges"]!.AsArray().RemoveAt(1);native["edges"]![0]!["to"]="after";
            native["exits"]!["return"]=new JsonObject{["constant"]=7};
            File.WriteAllText(path,native.ToJsonString());
        }
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{projects=new[]{new{id="shared",label="Worker source and graph",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true,projectionMaintenance=true}}}));
        string State="editors.get('shared').helperState",Runtime=State+".runtime",body=Id("BonusBody"),func=Id("Bonus"),graph=Id("FirstBody"),feature=Id("First");
        string field=Page.State(body,"body:common"),group=Page.State(graph,"group"),child=Page.State(graph,"node:group/inner");
        string Inside(string exp)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(exp)+")";
        string Task(string id)=>Runtime+".tasks.find(t=>t.task==="+J(id)+")";
        string SourceQuery=J(new{id=func,implementation=body,variant="common"}),GraphQuery=J(new{id=feature,implementation=graph,variant="common"});
        string cache=Path.Combine(store,"projection.journal");
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=shared]')");await p.Wait("editors.get('shared')?.ready===true");
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");
            // A clean native sidecar compiles its approved local packs.
            // Wait for the observable terminal startup transition, with a
            // bounded cold-build budget (not a delay or a simulated ready).
            await p.Wait(State+"&&['ready','failed'].includes("+State+".state)",240);
            await p.Click("document.querySelector('#helper-operations>summary')");
            That((await p.Eval(State+".state==='ready'"))!.GetValue<bool>(),"Native Worker process unavailable");
            // Observe the real command response, not just the later sidecar
            // sequence. A rejected request must identify its failed guard.
            await p.Eval("(()=>{const fetcher=window.fetch;window.nativeCommandReceipt=null;window.fetch=async(path,options)=>{const reply=await fetcher(path,options);if(path==='/home/supervision/command'){const value=await reply.clone().json().catch(()=>({}));window.nativeCommandReceipt={status:reply.status,error:value.error??null,sequence:value.sequence??null}}return reply}})()");
            return p;
        }
        async Task Command(Page p,string action,string task="",string target="",string property="")
        {
            await p.Wait(State+".state==='ready'&&"+State+".pending===null");
            int sequence=(await p.Eval(State+".sequence")).I()+1;
            await p.Eval("window.nativeCommandReceipt=null");
            await SupervisionFixture(p,new{action,task,actor="chief",team="chief",target,field=property,epoch=1,text="Propose an exact selected semantic change"});
            await p.Wait("window.nativeCommandReceipt!==null",45);
            var receipt=await p.Eval("window.nativeCommandReceipt");
            That(receipt?["status"]?.I()==200&&receipt?["sequence"]?.I()==sequence,
                "Worker command HTTP receipt refused: "+action+" / status "+(receipt?["status"])+" / "+(receipt?["error"]));
            if(action=="close"){await p.Wait(State+".state==='closed'");return;}
            await p.Wait(State+".sequence==="+sequence+"&&"+State+".pending===null",45);
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),"Worker command refused: "+action+" "+(await p.Eval(Runtime+".reason")).S());
        }
        async Task Complete(Page p,string action,string task,string target,string property)
        {
            await Command(p,action,task,target,property);await Command(p,"start",task);await Command(p,"release",task);
            for(int i=0;i<20;i++)
            {
                if((await p.Eval(Task(task)+".status==='awaiting-verification'"))!.GetValue<bool>())return;
                await Command(p,"refresh",task);
            }
            throw new TimeoutException("Native Worker proposal unavailable");
        }
        async Task Open(Page p,string id)
        {await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
        async Task<JsonNode> Projection(Page p,string query)=>(await p.Eval(Inside("(async()=>await call('/api/public-projection',"+query+"))()")))!;
        string[] Nodes(JsonNode artifact)
        {
            var ids=new List<string>();
            void Walk(JsonNode n){ids.Add(n["nodeID"].S());foreach(var c in n["children"]!.AsArray())Walk(c!);}
            Walk(artifact["tree"]!);return ids.ToArray();
        }
        async Task NodeButton(Page p,string selector,bool accept=true)
        {
            await p.Wait(State+".pending===null&&!document.querySelector("+J(selector)+").disabled");
            int next=(await p.Eval(State+".sequence")).I()+1;
            await p.Eval("window.nativeCommandReceipt=null");
            await p.Click("document.querySelector("+J(selector)+")");
            await p.Wait("window.nativeCommandReceipt!==null");
            var receipt=await p.Eval("window.nativeCommandReceipt");
            That(receipt?["status"].I()==200,"Node inspection HTTP refusal "+receipt);
            await p.Wait(State+".sequence==="+next+"&&"+State+".pending===null");
            That((await p.Eval(Runtime+".accepted"))!.GetValue<bool>()==accept,"Unexpected node action "+selector+" "+(await p.Eval(Runtime+".reason")).S());
        }
        async Task RefuseNode(Page p,string action,string task,string id,string actor,string confirmation)
        {
            int prior=(await p.Eval(State+".sequence")).I();
            var cmd=new{id="shared",action,actor,task,target=id,field="node:group/inner",other=confirmation,expectedSequence=prior,text="Scope check"};
            await p.Eval("request('/home/supervision/command',"+J(cmd)+")");
            await p.Wait(State+".sequence==="+(prior+1)+"&&"+State+".pending===null");
            That(!(await p.Eval(Runtime+".accepted"))!.GetValue<bool>(),"Unexpected node command accepted "+action);
        }
        string nodeTask=Runtime+".tasks.find(t=>t.specification.kind==='blueprint-node')";
        if(implementation)
        {
            const string prop="node:before";
            string selected=Page.State(graph,prop),taskId="",other=Id("SecondBody");
            string Control(string name)=>"[data-augment-task='"+taskId+"'] [data-implementation='"+name+"']";
            async Task Refuse(Page owner,string action,string stamp,string target)
            {
                var cmd=new{id="shared",action,task=taskId,actor="chief",epoch=1,other=stamp,target,field=prop};
                string post="request('/home/supervision/command',{..."+J(cmd)+",expectedSequence:"+State+".sequence})";
                That((await owner.Eval(post+".then(()=>false,()=>true)"))!.GetValue<bool>()&&
                    (await owner.Eval("window.nativeCommandReceipt.status"))!.GetValue<int>()==409,"Missing exact node refusal "+action);
            }
            await using(var host=await StartHome(config,environment:new Dictionary<string,string>{{"CONFECTORY_TEST_LITERAL_WORKER","1"}}))
            {
                await using var p=await Owner(host);
                var invite=await host.ParticipantReply("invite shared Peer editor",true);
                await using var peer=await browser.NewPage(host.Url+"project/shared/");
                await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
                await Open(p,graph);await Open(p,other);await peer.Open(graph);
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                await p.Fill(Inside(selected+".input"),"return 31;");await p.Click(Inside(selected+".save"));
                await p.Wait(Inside(selected+".saved.value==='return 31;'&&!"+selected+".pending"));
                That((await p.Eval("!editors.get('shared').workerReview"))!.GetValue<bool>()&&Frames(store).Single().Commit["WorkerOrigin"] is null,
                    "Direct human edit acquired a review or Worker origin");
                await peer.Confirm(graph,prop,"return 31;");
                if(support)
                {
                    await Open(p,feature);await peer.Open(feature);
                    await peer.Input(feature,"$return-label","Peer label");await peer.Close(feature);
                    await p.Fill(Inside(Page.State(feature,"$return-label")+".input"),"Reviewed result");
                    string binding=Page.State(graph,"$return-binding");
                    That((await p.Eval(Inside("!!"+binding+"?.bindingForm")))!.GetValue<bool>(),"No serial return control");
                    await p.Fill(Inside(binding+".bindingForm.choice"),"node:before");
                    await p.Wait(Inside(binding+".dirty"));
                }
                else {await peer.Input(graph,prop,"return 71;");await peer.Close(graph);}
                await p.Fill(Inside(Page.State(other,prop)+".input"),"return 9001;");
                string choice=J(new[]{graph,prop});
                await p.Wait("[...document.querySelector('#augment-scope').options].some(o=>o.value==="+J(choice)+")");
                await p.Fill("document.querySelector('#augment-scope')",choice);
                await NodeButton(p,"#augment-open");
                string stamp=(await p.Eval(Runtime+".nodePlan.before.assignmentHash")).S();
                await p.Fill("document.querySelector('#node-reason')","Increment this confirmed literal");
                await NodeButton(p,"#node-assign");
                taskId=(await p.Eval(nodeTask+".task")).S();
                await Refuse(p,"node-work",stamp,other);
                await Refuse(p,"node-work",new string('0',64),graph);
                await SupervisionFixture(p,new{action="node-work",actor="chief",task=taskId,epoch=1,target=graph,field=prop,other=stamp});
                await p.Wait(nodeTask+".status==='running'&&"+State+".pending===null");
                await Command(p,"release",taskId);
                for(int i=0;i<20&&(await p.Eval(nodeTask+".status")).S()=="running";i++)await Command(p,"refresh",taskId);
                var pending=(await p.Eval(nodeTask))!;
                That(pending["status"].S()=="awaiting-verification"&&pending["task"].S()==taskId&&
                    !pending.ToJsonString().Contains("9001;")&&!pending.ToJsonString().Contains("71;")&&
                    !pending.ToJsonString().Contains("GROUP_ORIGINAL")&&Frames(store).Count==1,"Unexpected Worker scope or unreviewed change");
                await p.Click("document.querySelector("+J(Control("review"))+")");
                await p.Wait("editors.get('shared').workerReview?.after==='return 32;'&&!document.querySelector('#worker-review').hidden");
                var review=(await p.Eval("editors.get('shared').workerReview"))!;
                That(review["target"].S()==graph&&review["field"].S()==prop&&review["before"].S()=="return 31;"&&
                    review["task"].S()==taskId&&review["fieldLabel"].S().Contains("Fixture before"),"Review has wrong cell or task");
                if(support)
                {
                    That(review["nodeSupport"]?.AsArray().Count==2&&!pending.ToJsonString().Contains("Reviewed result"),
                        "Expected direct binding and owned return declaration "+review);
                    foreach(var rejected in new[]{new{id=other,field="$return-label",version=0},new{id=feature,field="$return-label",version=0},
                        new{id=graph,field="$return-binding",version=17}})
                        That((await p.Eval("request('/home/supervision/review',"+J(new{id="shared",task=taskId,approve=true,supporting=new[]{rejected}})+").then(()=>false,()=>true)"))!.GetValue<bool>(),"Unrelated, incomplete or stale support accepted");
                    foreach(string name in new[]{"$return-binding","$return-label"})
                        await p.Click("document.querySelector("+J("[data-node-support='"+name+"']")+")");
                    That((await p.Eval("document.querySelector('#worker-group-review').textContent.includes('Reviewed result')"))!.GetValue<bool>(),
                        "Human output draft absent from review "+(await p.Eval("editors.get('shared').workerReviewMessage")));
                    await peer.Eval("window.nodeNotices=[];window.captureNodeNotices=handleProposal;handleProposal=e=>{nodeNotices.push(e);captureNodeNotices(e)}");
                }
                await p.Click("document.querySelector('#worker-approve')");
                string conflict="documents.get("+J(support?feature:graph)+").fields.get("+J(support?"$return-label":prop)+").incoming?.needsDecision===true";
                await peer.Wait(conflict);
                await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
                if(support)
                {
                    await p.Wait("editors.get('shared').workerReviewMessage.includes('반박')");
                    var notice=(await peer.Eval("nodeNotices.at(-1)"))!.ToJsonString();
                    That(notice.Contains("$return-label")&&notice.Contains("$return-binding")&&notice.Contains(prop)&&
                        !notice.Contains("Reviewed result")&&!notice.Contains("return 32")&&!notice.Contains("after")&&!notice.Contains("value"),
                        "Proposal exposed contents or missed targets "+notice);
                    await p.Wait(Inside(Page.State(feature,"$return-label")+".dirty&&"+Page.State(graph,"$return-binding")+".dirty"));
                }
                else await p.Wait(Inside(selected+".dirty&&!"+selected+".pending"));
                That(Frames(store).Count==1,"Rebutted node was published");
                await p.Click(support?"document.querySelector('#worker-approve')":Inside(selected+".save"));await peer.Wait(conflict);
                await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
                await p.Wait(Inside(selected+".saved.value==='return 32;'&&!"+selected+".pending"));
                var commit=Frames(store).Last().Commit;
                That(Frames(store).Count==2&&commit["WorkerOrigin"]?["Task"].S()==taskId&&commit["WorkerOrigin"]?["Worker"].S()==pending["worker"].S()&&
                    commit["Changes"]!.AsArray().Count==(support?3:1)&&(!support||commit["WorkerOrigin"]?["HumanSupport"]?.AsArray().Count==2)&&(await p.Eval(Inside(Page.State(other,prop)+".input.value==='return 9001;'")))!.GetValue<bool>(),
                    "Lost exact Worker origin or unrelated draft");
                await Refuse(p,"verify-proposal",stamp,graph);
                if(host.Trace is { } trace)
                {
                    string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                    That(!activity.Contains("execve(")&&!activity.Contains("csc.dll")&&!activity.Contains(source+"/"),"Node review or Save started compiler or read original");
                }
                await p.Click("document.querySelector("+J(Control("review"))+")");
                await p.Wait("editors.get('shared').workerReview?.confirmedRevision===2&&editors.get('shared').info.revision===2");
                await p.Click("document.querySelector("+J(Control("node-check"))+")");
                string job="editors.get('shared').jobs.find(j=>j.nodeTask==="+J(taskId)+")";
                await p.Wait(job+"?.state==='awaiting-approval'",90);
                string id=(await p.Eval(job+".id")).S();var request=await host.Review(id);
                That(request["nodeCheck"]?["assignmentHash"].S()==stamp&&request["nodeCheck"]?["field"].S()==prop&&!request["execute"]!.GetValue<bool>(),"Approval did not cover exact independent check");
                await Refuse(p,"verify-proposal",stamp,graph);
                await host.Command("approve "+id+" "+request["approval"].S());
                await p.Wait("['completed','failed'].includes("+job+".state)",150);
                That((await p.Eval(job+".state")).S()=="completed","Native check failed "+host.FailureReason(id));
                await p.Wait("!!document.querySelector("+J(Control("verify-proposal"))+")");
                await NodeButton(p,Control("verify-proposal"));
                That((await p.Eval(nodeTask+".status")).S()=="completed"&&Frames(store).Count==2,"Completion wrote project data");
                await Command(p,"close");Same(source,original);
            }
            await using(var host=await StartHome(config))
            {
                await using var p=await Owner(host);await Open(p,graph);
                var restoredTask=(await p.Eval(Task(taskId)))!;
                var proof=Parse(restoredTask["verification"].S());
                That(restoredTask["status"].S()=="completed"&&proof["check"]?["task"].S()==taskId&&proof["check"]?["field"].S()==prop&&
                    proof["check"]?["confirmedRevision"].I()==2&&proof["mode"].S()=="independent-node"&&!proof["executed"]!.GetValue<bool>()&&
                    proof["artifactKey"].S().Length==64&&proof["assemblySha256"].S().Length==64&&proof["referenceSha256"].S().Length==64,
                    "Restart lost independent node evidence");
                await p.Wait(Inside(selected+".saved.value==='return 32;'"));
                await Command(p,"close");Same(source,original);
            }
            var run=await Build(store,2,approval,"portable");
            try{That(run["stdout"].S().Contains("first=32; second="),"Replayed cell not executed "+run["stdout"]);}
            finally{DeleteBuild(run,tools.BuildTemp);}
            if(support)
            {
                await using(var undoHost=await StartHome(config))
                {
                    await using var p=await Owner(undoHost);await Open(p,feature);await Open(p,graph);
                    await p.Wait(Inside(Page.State(feature,"$return-label")+".saved.value==='Reviewed result'"));
                    await Open(p,other);
                    var sibling=Page.State(other,prop);
                    await p.Fill(Inside(sibling+".input"),"return 41;");await p.Click(Inside(sibling+".save"));
                    await p.Wait(Inside(sibling+".saved.value==='return 41;'&&!"+sibling+".pending"));
                    await p.Click(Inside("document.querySelector('#history-toggle')"));
                    await p.Wait(Inside("!historyBusy"));
                    That((await p.Eval(Inside("document.querySelectorAll('[data-revision=\"2\"] .history-change strong').length===3&&document.getElementById('history-entries').textContent.includes('사용자')")))!.GetValue<bool>(),"Missing human support attribution");
                    await p.Click(Inside("document.querySelector('[data-node-undo]')"));
                    await p.Wait(Inside(selected+".saved.value==='return 31;'&&"+Page.State(graph,"$return-binding")+".saved.value.constant===7&&"+
                        Page.State(feature,"$return-label")+".saved.value!=='Reviewed result'"));
                    var frames=Frames(store);
                    That(frames.Count==4&&frames.Last().Commit["WorkerOrigin"] is null&&frames.Last().Commit["Changes"]!.AsArray().Count==3,"Partial group Undo");
                    That((await p.Eval(Inside("call('/api/table-undo?revision=2').then(()=>false,()=>true)")))!.GetValue<bool>(),"Stale Undo accepted");
                    await Command(p,"close");
                }
                var restored=await Build(store,4,approval,"portable");
                try{That(restored["stdout"].S().Contains("first=7; second=41;"),"Undo failed to restore original return binding");}
                finally{DeleteBuild(restored,tools.BuildTemp);}
                Same(source,original);
                pass("assigned node and explicit owner return link + declaration in one review, scoped rejection, target-only closed-peer rebut, atomic adoption, independent proof, restart, Run 32, grouped Undo and Run 7");
                return;
            }
            Same(source,original);
            pass("same Blueprint Task and exact node through local consent, Worker Review, closed-peer rebut/retry, confirmed revision, approved independent compiler proof, goal acceptance, restart and separate Build/Run");
            return;
        }
        string[] originalNodes=[];
        const string confirmedChild="Console.WriteLine(\"GROUP_CONFIRMED\"); return;";
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            var invitation=await host.ParticipantReply("invite shared Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill("document.querySelector('#token')",invitation["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
            await Open(p,body);await Open(p,func);await peer.Open(body);
            long traceOffset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await Complete(p,"assign-source","source",body,"body:common");await OpenPendingWorkerReview(p,"source");
            That((await p.Eval("editors.get('shared').workerReview.before==='return 2;'&&editors.get('shared').workerReview.after==='return 3;'&&editors.get('shared').workerReview.projection.tree.children[0].kind==='return'"))!.GetValue<bool>(),"Worker did not submit matching source and public outline");
            That(Frames(store).Count==0&&!File.Exists(cache),"Unreviewed Worker changed project or projection");
            await peer.Input(body,"body:common","return 91;");await peer.Close(body);
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(body)+").fields.get('body:common').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside(field+".dirty&&!"+field+".pending"));That(Frames(store).Count==0,"Rebutted source proposal committed");
            await p.Click(Inside(field+".save"));
            await peer.Wait("documents.get("+J(body)+").fields.get('body:common').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Inside(field+".saved.value==='return 3;'&&!"+field+".pending"));
            var frame=Frames(store).Single().Commit;
            That(frame["WorkerOrigin"]?["Projection"]?["tree"]?["children"]?[0]?["kind"].S()=="return","One confirmed frame lacks Worker projection");
            var publicSource=await Projection(p,SourceQuery);
            That(publicSource["status"].S()=="current"&&publicSource["sourceRevision"].I()==1&&!publicSource.ToJsonString().Contains("return 3;"),"Public Worker artifact not current or exposed body");
            await TaskDelay();That(!File.Exists(cache),"Worker-origin source triggered duplicate maintenance");
            await Command(p,"verify-proposal","source");
            await peer.Open(body);That((await peer.Eval(field+".dirty&&"+field+".input.value==='return 91;'"))!.GetValue<bool>(),"Peer draft lost");
            await peer.Button(body,"body:common","초안 취소");await peer.Close(body);

            await Open(p,feature);await Open(p,graph);await peer.Open(graph);
            await p.Click(Inside("[...windows.get("+J(feature)+").functionDocument.querySelectorAll('button')].find(b=>b.textContent==='공개 알고리즘 · common')"));
            await p.Wait(Inside("windows.get("+J(feature)+").functionDocument.querySelector('.public-projection').textContent.includes('native Blueprint')"));
            var graphProjection=await Projection(p,GraphQuery);var artifact=graphProjection["artifact"]!;
            originalNodes=Nodes(artifact);
            That(artifact["kind"].S()=="blueprint"&&originalNodes.Contains(graph+"/node:group/node:inner")&&
                artifact["tree"]?["children"]?[0]?["return"].S()=="int"&&artifact["edges"]!.AsArray().Count>=5&&
                artifact["scopes"]?[0]?["entry"].S()==graph+"/node:before"&&artifact["outputs"]!.AsArray().Any(output=>output?["binding"]?["source"].S()==graph+"/node:before")&&
                !artifact.ToJsonString().Contains("GROUP_ORIGINAL")&&!artifact.ToJsonString().Contains(".node.json"),"Blueprint typed projection not source-free or stable");
            var other=await Projection(p,J(new{id=Id("Second"),implementation=Id("SecondBody"),variant="common"}));
            That(!Nodes(other["artifact"]!).Intersect(originalNodes).Any(),"Graph node identity leaked across implementations");
            await Open(p,Id("SecondBody"));
            const string otherDraft="return; // UNRELATED_PRIVATE",localDraft="return; // PARKED_PRIVATE";
            string sibling=Page.State(Id("SecondBody"),"node:group/inner");
            await p.Fill(Inside(sibling+".input"),otherDraft);
            await p.Fill(Inside(child+".input"),localDraft);
            string choice=J(new[]{graph,"node:group/inner"});
            // Both graphs have group/inner. Enter from an independent
            // placement while both canonical documents contain private text.
            await p.Viewport(2200,1160);
            const string toggle="document.querySelector('#helper-toggle')",panel="document.querySelector('#helper-panel')";
            await p.Click(toggle);
            string E(string css)=>Inside("document.querySelector("+J(css)+")");
            if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
            await p.Fill(E("#catalog-search"),"FirstBody");
            await p.ProjectPointer(E("[data-browse-id='"+graph+"']"),E("#workspace-surface"));
            const string card="[data-property-placement]",link="[data-cell-task='group/inner']";
            string copy=E(card+" [data-mirror-field='node:group/inner'] textarea");
            string NodeLink(string id)=>Inside("windows.get("+J(id)+").card.querySelector("+J(link)+")");
            await p.Wait(copy+"?.value==="+J(localDraft));
            string peerCheck="(async()=>{const r=await fetch(apiBase+'/api/node-location',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify("+J(new{id=graph,field="node:group/inner"})+")});return r.status})()";
            That((await peer.Eval(peerCheck)).I()==403&&
                (await peer.Eval("!document.querySelector("+J(link)+")?.offsetParent"))!.GetValue<bool>(),"Peer accessed owner cell navigation");
            int initial=(await p.Eval(State+".sequence")).I();
            await p.Click(E(card+" "+link));
            await p.Wait("!"+panel+".hidden&&document.querySelector('#augment-scope').value==="+J(choice));
            await p.Click("document.querySelector('#node-return')");
            await p.Wait(panel+".hidden&&"+Inside("document.activeElement===document.querySelector("+J(card+" [data-mirror-field='node:group/inner'] textarea")+")"));
            That((await p.Eval(State+".sequence")).I()==initial&&Frames(store).Count==1,"Navigation dispatched a Helper command or saved");
            Console.WriteLine("C04 owner-only card returned to exact mirror, no command or Save");
            await p.Click(E(card+" "+link));
            await NodeButton(p,"#augment-open");
            var inspected=(await p.Eval(Runtime+".nodePlan.before"))!;
            string stamp=inspected["assignmentHash"].S();
            That(inspected["assignment"]?["id"].S()==graph+"/body:common/node:group/node:inner"&&
                inspected["assignment"]?["sourceHash"].S()==Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(nodeFile)))&&
                stamp.Length==64&&(await p.Eval("document.querySelector('#node-hash').textContent")).S()==stamp,
                "Not the exact native nested assignment or confirmed source");
            await RefuseNode(p,"node-assign","",Id("SecondBody"),"chief",stamp);
            await RefuseNode(p,"node-assign","",graph,"foreman",stamp);
            await p.Fill("document.querySelector('#node-reason')","Check one nested cell");
            await p.Fill(Inside(child+".input"),confirmedChild);await p.Click(Inside(child+".save"));await p.Wait(Inside(child+".saved.value==="+J(confirmedChild)));
            await NodeButton(p,"#node-assign",false);
            That((await p.Eval("!"+nodeTask+"&&document.querySelector('#node-reason').value==='Check one nested cell'"))!.GetValue<bool>(),"Stale inspection assigned or lost the reason");
            await NodeButton(p,"#augment-open");
            string current=(await p.Eval(Runtime+".nodePlan.before.assignmentHash")).S();
            That(current!=stamp,"Changed source did not fence the inspected assignment");
            await p.Click("document.querySelector('#node-return')");
            await p.Wait("document.querySelector('#node-navigation-status').textContent.includes('변경')&& !"+panel+".hidden");
            await p.Fill(Inside(child+".input"),localDraft);
            await NodeButton(p,"#node-assign");
            string taskId=(await p.Eval(nodeTask+".task")).S();
            var spec=(await p.Eval(nodeTask+".specification"))!;
            That(spec["blueprintNode"]?["assignmentHash"].S()==current&&spec["location"]?["id"].S()==graph&&
                spec["location"]?["field"].S()=="node:group/inner"&&spec["rationale"].S()=="Check one nested cell"&&
                !spec.ToJsonString().Contains("GROUP_")&&!spec.ToJsonString().Contains("PRIVATE")&&!spec.ToJsonString().Contains("SecondBody"),
                "Node planning captured unrelated state or code");
            var literal=new{id="shared",action="node-work",task=taskId,actor="chief",epoch=1,other=current,target=graph,field="node:group/inner"};
            That((await p.Eval("request('/home/supervision/command',{..."+J(literal)+",expectedSequence:"+State+".sequence}).then(()=>false,()=>true)"))!.GetValue<bool>()&&
                (await p.Eval("window.nativeCommandReceipt.status")).I()==404,"Production Home exposed the literal test recipe");
            await RefuseNode(p,"start",taskId,graph,"chief",current);
            await RefuseNode(p,"node-cancel",taskId,graph,"chief",stamp);
            await p.Click(toggle);
            string taskRow="[data-augment-task='"+taskId+"']";
            string RowButton(string css)=>"document.querySelector("+J(taskRow+" "+css)+")";
            await p.Click(E(card+" "+link));
            await p.Wait("document.activeElement.dataset.augmentTask==="+J(taskId));
            int beforeReturn=(await p.Eval(State+".sequence")).I();
            await p.Click(E(card+" [data-cell-collapse=group]"));
            await p.Click(RowButton("[data-plan-field]"));
            await p.Wait(panel+".hidden&&"+Inside("document.activeElement===document.querySelector("+J(card+" [data-mirror-field='node:group/inner'] textarea")+")"));
            That((await p.Eval(State+".sequence")).I()==beforeReturn&&
                (await p.Eval(copy+".value==="+J(localDraft)))!.GetValue<bool>(),"Task navigation dispatched or replaced the draft");
            await p.Hover("document.querySelector('[data-helper-id=chief]')");
            await p.Hover("document.querySelector('#helper-profile-hover button[data-worker-task="+taskId+"]')");
            await p.PointerClick("document.querySelector('.worker-hover-detail [data-worker-target-id] button')");
            await p.Wait(panel+".hidden&&"+E(card+" [data-mirror-field='node:group/inner']")+".classList.contains('desk-match')");
            await p.Click(E("#desk-find-hit button:last-child"));
            await p.Click(E("#find-placement"));
            await p.Fill(E(".find-placement select"),"workers");
            await p.Fill(E(".find-placement input"),"FirstBody");
            await p.Wait(Inside("document.querySelectorAll('.find-placement div button').length===1"));
            await p.Click(E(".find-placement div button"));
            await p.Wait(E(card+" [data-mirror-field='node:group/inner']")+".classList.contains('desk-match')");
            await p.Click(E("#desk-find-hit button:last-child"));
            That((await p.Eval(State+".sequence")).I()==beforeReturn,"Workspace search dispatched a command");
            Console.WriteLine("C04 task search returned to the nested mirror without dispatch");
            await p.Click(Inside("[...document.querySelector('[data-property-placement]').querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            await p.Click(NodeLink(Id("SecondBody")));
            await p.Wait("document.querySelector('#augment-scope').value==="+J(J(new[]{Id("SecondBody"),"node:group/inner"})));
            await NodeButton(p,"#augment-open");
            await p.Fill("document.querySelector('#node-reason')","Separate cell in second implementation");
            await NodeButton(p,"#node-assign");
            string otherTask=(await p.Eval(Runtime+".tasks.find(t=>t.specification.location?.id==="+J(Id("SecondBody"))+").task")).S();
            That(otherTask!=taskId,"Aliased equal cell paths");
            await p.Click(Inside("[...windows.get("+J(graph)+").card.querySelectorAll('button')].find(b=>b.textContent==='닫기')"));
            await p.Wait(Inside("!windows.has("+J(graph)+")&&helperAssignments.has("+J(graph)+")"));
            await p.Click(RowButton("[data-plan-field]"));
            await p.Wait(Inside(child+"?.dirty&&"+child+".input.value==="+J(localDraft)+"&&document.activeElement==="+child+".input&&blueprintPresentation("+child+".row).selected==='group/inner'"));
            await p.Click(NodeLink(graph));
            await p.Wait("document.activeElement.dataset.augmentTask==="+J(taskId));
            await NodeButton(p,taskRow+" [data-cancel-plan]");
            That((await p.Eval(Task(taskId)+".status==='cancelled'&&"+Task(otherTask)+".status==='ready'&&"+Inside(sibling+".dirty&&"+sibling+".input.value==="+J(otherDraft))))!.GetValue<bool>()&&Frames(store).Count==2,
                "Assignment changed confirmed state or another graph draft");
            await NodeButton(p,"[data-cancel-plan='"+otherTask+"']");
            Console.WriteLine("C04 stale return refused; collapsed mirror and closed document restored; same-path Tasks cancelled independently");
            await p.Click(Inside(child+".reset"));await p.Click(Inside(sibling+".reset"));
            const string innerIcon="$node-icon:group/inner",tailIcon="$node-icon:group/tail";
            string icon=Page.State(graph,innerIcon);
            await Complete(p,"assign-compound","staleicon",graph,"group");await OpenPendingWorkerReview(p,"staleicon");
            That((await p.Eval("editors.get('shared').workerReview.dependencies.some(d=>d.field==="+J(innerIcon)+"&&d.version===0)"))!.GetValue<bool>(),
                "Unmaterialized descendant icon omitted from exact Worker dependency proof");
            await p.Fill(Inside(icon+".input"),"★");await p.Click(Inside(icon+".save"));
            await p.Wait(Inside(icon+".saved.value==='★'&&"+icon+".saved.version===1&&!"+icon+".pending"));
            await OpenPendingWorkerReview(p,"staleicon");await p.Wait("editors.get('shared').workerReview.current===false");
            That((await p.Eval("document.querySelector('#worker-approve').disabled"))!.GetValue<bool>(),"First confirmed icon change did not invalidate captured version-zero proof");
            await Complete(p,"assign-compound","stalecompound",graph,"group");await OpenPendingWorkerReview(p,"stalecompound");
            string intermediate=confirmedChild+" // latest";
            await p.Fill(Inside(child+".input"),intermediate);await p.Click(Inside(child+".save"));await p.Wait(Inside(child+".saved.value==="+J(intermediate)));
            await OpenPendingWorkerReview(p,"stalecompound");await p.Wait("editors.get('shared').workerReview.current===false");
            That((await p.Eval("document.querySelector('#worker-approve').disabled"))!.GetValue<bool>(),"Changed dependency still allowed old coupled proposal");
            await p.Click(NodeLink(graph));await NodeButton(p,"#augment-open");
            await p.Fill("document.querySelector('#node-reason')","Removal boundary");await NodeButton(p,"#node-assign");
            string removedTask=(await p.Eval(Runtime+".tasks.find(t=>t.specification.blueprintNode&&t.status==='ready').task")).S();
            await Complete(p,"assign-compound","compound",graph,"group");
            await p.Hover("document.querySelector('[data-helper-id=chief]')");
            await p.Hover("document.querySelector('#helper-profile-hover button[data-worker-task=compound]')");
            await p.Wait("document.querySelectorAll('.worker-hover-detail [data-worker-target-id]').length===1&&"+
                "[...document.querySelectorAll('.worker-hover-detail [data-worker-dependency]')].some(item=>item.dataset.workerDependency==="+J(innerIcon)+")");
            int dependencyCount=(await p.Eval("document.querySelectorAll('.worker-hover-detail [data-worker-dependency]').length")).I();
            await p.PointerClick("document.querySelector('[data-worker-review=compound]')");
            await p.Wait("editors.get('shared').workerReview?.task==='compound'&&!document.querySelector('#worker-review').hidden");
            That((await p.Eval("editors.get('shared').workerReview.dependencies.length==="+dependencyCount))!.GetValue<bool>(),"Worker card dependency count differs from Review");
            That((await p.Eval("editors.get('shared').workerReview.coupled&&editors.get('shared').workerReview.dependencies.some(d=>d.field==='node:group/inner')&&document.querySelector('#worker-group-review').textContent.includes('부분 선택 불가')"))!.GetValue<bool>(),"Coupled removal lacks child dependency review");
            // A closed peer's *only* draft is an unmaterialized icon.
            // Its version-zero target participates in the same target-only
            // conflict decision, with no extra journal frame or lost draft.
            await peer.Input(graph,tailIcon,"◆");await peer.Close(graph);
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(graph)+").fields.get("+J(tailIcon)+").incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside(group+".dirty&&!"+group+".pending"));That(Frames(store).Count==4,"Rebutted icon-dependent compound partially removed");
            await peer.Open(graph);
            That((await peer.Eval(Page.State(graph,tailIcon)+".dirty&&"+Page.State(graph,tailIcon)+".input.value==='◆'"))!.GetValue<bool>(),"Closed peer icon draft lost");
            await peer.Button(graph,tailIcon,"초안 취소");
            await peer.Input(graph,"node:group/inner","return; // peer draft");await peer.Close(graph);
            await p.Click(Inside(group+".save"));
            await peer.Wait("documents.get("+J(graph)+").fields.get('node:group/inner').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Inside(group+".saved.value===false&&!"+group+".pending"));
            int deletedSequence=(await p.Eval(State+".sequence")).I();
            await p.Click("document.querySelector("+J("[data-augment-task='"+removedTask+"'] [data-plan-field]")+")");
            await p.Wait("document.querySelector('#node-navigation-status').textContent.includes('삭제')&& !"+panel+".hidden");
            That((await p.Eval(State+".sequence")).I()==deletedSequence,"Removed cell dispatched a command");
            await NodeButton(p,"[data-cancel-plan='"+removedTask+"']");
            Console.WriteLine("C04 removed cell refused without redirect, stale Task released explicitly");
            var removed=Frames(store).Last().Commit;
            var dependencies=removed["WorkerOrigin"]?["Dependencies"]?.AsArray();
            bool Proven(string fieldName,int version)=>dependencies?.Any(dep=>dep?["Target"]?["FieldId"].S()==fieldName&&dep?["Version"].I()==version)==true;
            That(Frames(store).Count==5&&dependencies?.Count>=5&&Proven(innerIcon,1)&&Proven(tailIcon,0)&&removed["Changes"]!.AsArray().Count==1,
                "Compound receipt lacks exact materialized/virtual dependency proof");
            var removedProjection=await Projection(p,GraphQuery);
            That(!Nodes(removedProjection["artifact"]!).Any(id=>id.Contains("/node:group"))&&
                Nodes(removedProjection["artifact"]!).Contains(graph+"/node:before"),"Removed public graph still contains compound");
            await Command(p,"verify-proposal","compound");
            That(!File.Exists(cache),"Blueprint cell or Worker source unnecessarily scheduled C# projection");
            if(host.Trace is { } trace)
            {
                string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)traceOffset));
                That(!activity.Contains("execve(",StringComparison.Ordinal)&&!activity.Contains("csc.dll",StringComparison.Ordinal)&&!activity.Contains(source+"/",StringComparison.Ordinal),"Worker approval or graph projection compiled/reopened original source");
            }
            // Downgrade a connected editor using the real creator panel. A
            // reconnect must not acquire Task authority or discard parked text.
            await peer.Open(Id("SecondBody"));await peer.Input(Id("SecondBody"),"node:group/inner",otherDraft);
            await peer.Close(Id("SecondBody"));
            await p.Click("document.querySelector('#participants-toggle')");
            await p.Click("document.querySelector("+J("[data-participant-id='"+invitation["participant"].S()+"']")+")");
            await p.Fill("document.querySelector('#participant-action')","viewer");
            await p.Click("document.querySelector('#participant-preview')");
            await p.Click("document.querySelector('#participant-confirm')");
            await peer.Wait("!connected");
            string changed=peerCheck.Replace("return r.status","return r.status===403&&(await r.json()).code==='content_scope_changed'");
            That((await peer.Eval(changed))!.GetValue<bool>(),"Old session was not fenced by the changed scope");
            await peer.Click("document.querySelector('#connect')");await peer.Wait("connected&&!canWrite");
            await peer.Open(Id("SecondBody"));await peer.Wait(sibling+".dirty&&!"+sibling+".canWrite&&"+sibling+".input.value==="+J(otherDraft));
            That((await peer.Eval(peerCheck)).I()==403&&(await peer.Eval("!document.querySelector("+J(link)+")?.offsetParent"))!.GetValue<bool>(),
                "Viewer acquired a Task location on reconnect");
            await p.Click(toggle);
            Console.WriteLine("C04 peer editor 403 -> content_scope_changed 403 -> viewer 403, closed peer cell draft retained");
            await Command(p,"close");Same(source,original);
            await host.Checkpoint("checkpoint shared 5",true);
            That(Frames(store).Count==5,"Worker source checkpoint altered authoritative journal");
        }
        var built=await Build(store,5,approval,"portable");
        try{That(built["stdout"].S().Contains("bonus=3")&&!built["stdout"].S().Contains("GROUP_CONFIRMED"),"Explicit Build did not consume confirmed Worker graph/source");}
        finally{DeleteBuild(built,tools.BuildTemp);}
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Wait("editors.get('shared').info.checkpointReplay?.status==='restored'");
            That((await p.Eval("editors.get('shared').info.checkpointReplay.prefixRevision===5&&editors.get('shared').info.checkpointReplay.validatedFrames===5&&editors.get('shared').info.checkpointReplay.fastFrames===0"))!.GetValue<bool>(),"Source/graph Worker proof bypassed full validation");
            That((await p.Eval(Runtime+".tasks.filter(t=>t.specification.blueprintNode&&t.status==='cancelled').length===3&&"+Runtime+".nodePlan===null"))!.GetValue<bool>(),"Node cancellation or ephemeral inspection lifecycle changed on restart");
            await Open(p,graph);await Open(p,body);
            var sourceProjection=await Projection(p,SourceQuery);
            That(sourceProjection["status"].S()=="current"&&sourceProjection["sourceRevision"].I()==1&&
                (await p.Eval(Task("source")+".status==='completed'&&"+Task("compound")+".status==='completed'"))!.GetValue<bool>(),"Worker source/public projection lineage lost on restart");
            await p.Fill(Inside(group+".input"),"true");await p.Click(Inside(group+".save"));
            await p.Wait(Inside(group+".saved.value===true"));
            var restored=await Projection(p,GraphQuery);
            That(Nodes(restored["artifact"]!).SequenceEqual(originalNodes)&&
                (await p.Eval(Inside(child+".saved.value==="+J(confirmedChild+" // latest"))))!.GetValue<bool>(),"Grouped Undo did not restore stable subtree and last confirmed child");
            That((await p.Eval(Inside(Page.State(graph,"$node-icon:group/inner")+".saved.value==='★'")))!.GetValue<bool>(),
                "Grouped Undo did not restore the last confirmed icon");
            That(Frames(store).Count==6&&Frames(store).Last().Commit["WorkerOrigin"] is null&&!File.Exists(cache),"Ordinary Undo acquired Worker review or projection callback");
            await Command(p,"close");Same(source,original);
        }
        var rebound=await Build(store,6,approval,"portable");
        try{That(rebound["stdout"].S().Contains("bonus=3")&&rebound["stdout"].S().Contains("GROUP_CONFIRMED"),"Explicit restored Build lost confirmed child");}
        finally{DeleteBuild(rebound,tools.BuildTemp);}
        pass("native nested node inspect, stale/foreign refusal, ready-only assignment, parked-draft return and durable cancellation, Worker source + same-task source-free outline and exact atomic receipt, no duplicate callback, typed native Blueprint scoped identities and source-free edges, dependency-coupled removal with version-zero and confirmed icon proof, stale first write, closed icon/body rebuttal/Undo, durable restart and actual Build/Run");
    }
    static Task TaskDelay()=>System.Threading.Tasks.Task.Delay(500);
}
