using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WorkerSourceGraph()
    {
        string source=Path.Combine(tools.Root,"worker-source-graph"),store=source+"-store",config=source+"-home.json";
        await tools.Emit(source);
        string nodeFile=Path.Combine(source,"alpha","other-inner.node.json");
        var node=Parse(File.ReadAllText(nodeFile));node["source"]="Console.WriteLine(\"GROUP_ORIGINAL\"); return;";File.WriteAllText(nodeFile,node.ToJsonString());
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
            await p.Click("document.querySelector('#helper-toggle')");await p.Click("document.querySelector('#helper-start')");await p.Eval("document.querySelector('#helper-diagnostics').open=true");
            await p.Wait(State+"&&['ready','failed'].includes("+State+".state)",120);
            That((await p.Eval(State+".state==='ready'"))!.GetValue<bool>(),"Native Worker process unavailable");return p;
        }
        async Task Command(Page p,string action,string task="",string target="",string property="")
        {
            await p.Wait(State+".state==='ready'&&"+State+".pending===null");
            int sequence=(await p.Eval(State+".sequence")).I()+1;
            foreach(var (name,value) in new[]{("action",action),("actor","chief"),("team","chief"),("task",task),("target",target),("field",property),("epoch","1"),("text","Propose an exact selected semantic change")})
                await p.Fill("document.querySelector('#helper-"+name+"')",value);
            await p.Click("document.querySelector('#helper-send')");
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
        async Task Review(Page p,string task)
        {
            await p.Fill("document.querySelector('#helper-task')",task);
            await p.Click("document.querySelector('#worker-review-diagnostic')");
            await p.Wait("editors.get('shared').workerReview?.task==="+J(task)+"&&!document.querySelector('#worker-review').hidden");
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
            await Complete(p,"assign-source","source",body,"body:common");await Review(p,"source");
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
            await p.Fill(Inside(child+".input"),confirmedChild);await p.Click(Inside(child+".save"));await p.Wait(Inside(child+".saved.value==="+J(confirmedChild)));
            await Complete(p,"assign-compound","stalecompound",graph,"group");await Review(p,"stalecompound");
            string intermediate=confirmedChild+" // latest";
            await p.Fill(Inside(child+".input"),intermediate);await p.Click(Inside(child+".save"));await p.Wait(Inside(child+".saved.value==="+J(intermediate)));
            await Review(p,"stalecompound");await p.Wait("editors.get('shared').workerReview.current===false");
            That((await p.Eval("document.querySelector('#worker-approve').disabled"))!.GetValue<bool>(),"Changed dependency still allowed old coupled proposal");
            await Complete(p,"assign-compound","compound",graph,"group");await Review(p,"compound");
            That((await p.Eval("editors.get('shared').workerReview.coupled&&editors.get('shared').workerReview.dependencies.some(d=>d.field==='node:group/inner')&&document.querySelector('#worker-group-review').textContent.includes('부분 선택 불가')"))!.GetValue<bool>(),"Coupled removal lacks child dependency review");
            await peer.Input(graph,"node:group/inner","return; // peer draft");await peer.Close(graph);
            await p.Click("document.querySelector('#worker-approve')");
            await peer.Wait("documents.get("+J(graph)+").fields.get('node:group/inner').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(Inside(group+".dirty&&!"+group+".pending"));That(Frames(store).Count==3,"Rebutted compound partially removed");
            await p.Click(Inside(group+".save"));
            await peer.Wait("documents.get("+J(graph)+").fields.get('node:group/inner').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='승인')");
            await p.Wait(Inside(group+".saved.value===false&&!"+group+".pending"));
            var removed=Frames(store).Last().Commit;
            That(Frames(store).Count==4&&removed["WorkerOrigin"]?["Dependencies"]!.AsArray().Count>=2&&removed["Changes"]!.AsArray().Count==1,"Compound receipt lacks atomic dependency proof");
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
            await Command(p,"close");Same(source,original);
            await host.Checkpoint("checkpoint shared 4",true);
            That(Frames(store).Count==4,"Worker source checkpoint altered authoritative journal");
        }
        var built=await Build(store,4,approval,"portable");
        try{That(built["stdout"].S().Contains("bonus=3")&&!built["stdout"].S().Contains("GROUP_CONFIRMED"),"Explicit Build did not consume confirmed Worker graph/source");}
        finally{DeleteBuild(built,tools.BuildTemp);}
        await using(var host=await StartHome(config))
        {
            await using var p=await Owner(host);
            await p.Wait("editors.get('shared').info.checkpointReplay?.status==='restored'");
            That((await p.Eval("editors.get('shared').info.checkpointReplay.prefixRevision===4&&editors.get('shared').info.checkpointReplay.validatedFrames===4&&editors.get('shared').info.checkpointReplay.fastFrames===0"))!.GetValue<bool>(),"Source/graph Worker proof bypassed full validation");
            await Open(p,graph);await Open(p,body);
            var sourceProjection=await Projection(p,SourceQuery);
            That(sourceProjection["status"].S()=="current"&&sourceProjection["sourceRevision"].I()==1&&
                (await p.Eval(Task("source")+".status==='completed'&&"+Task("compound")+".status==='completed'"))!.GetValue<bool>(),"Worker source/public projection lineage lost on restart");
            await p.Fill(Inside(group+".input"),"true");await p.Click(Inside(group+".save"));
            await p.Wait(Inside(group+".saved.value===true"));
            var restored=await Projection(p,GraphQuery);
            That(Nodes(restored["artifact"]!).SequenceEqual(originalNodes)&&
                (await p.Eval(Inside(child+".saved.value==="+J(confirmedChild+" // latest"))))!.GetValue<bool>(),"Grouped Undo did not restore stable subtree and last confirmed child");
            That(Frames(store).Count==5&&Frames(store).Last().Commit["WorkerOrigin"] is null&&!File.Exists(cache),"Ordinary Undo acquired Worker review or projection callback");
            await Command(p,"close");Same(source,original);
        }
        var rebound=await Build(store,5,approval,"portable");
        try{That(rebound["stdout"].S().Contains("bonus=3")&&rebound["stdout"].S().Contains("GROUP_CONFIRMED"),"Explicit restored Build lost confirmed child");}
        finally{DeleteBuild(rebound,tools.BuildTemp);}
        pass("native Worker source + same-task source-free outline and exact atomic receipt, no duplicate callback, typed native Blueprint scoped identities and source-free edges, dependency-coupled removal/rebuttal/Undo, durable restart and actual Build/Run");
    }
    static Task TaskDelay()=>System.Threading.Tasks.Task.Delay(500);
}
