using static Check;

sealed partial class Scenarios
{
    public async Task ImportedStorage()
    {
        string source=Path.Combine(tools.Root,"imported-storage"),store=source+"-store",graph=Id("FirstBody"),caller=Id("StartBody"),other=Id("SecondBody"),
            counter="$local-binding:counter",alias="$local-binding:borrowed",set="$set-binding:assign",output="$output-binding:total",ret="$return-binding";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        // A genuinely invalid captured local source must fail before any
        // store is created; never repair an imported graph on admission.
        string broken=source+"-bad",badStore=broken+"-store";
        await tools.Emit(broken,"--emit-overlay-plain-io-fixture");
        var bad=Parse(File.ReadAllText(Path.Combine(broken,"alpha/graph.json")));
        bad["locals"]![1]!["source"]=Parse(J(new{node="missing"}));
        Write(broken,"alpha/graph.json",bad.ToJsonString());var badBytes=Snapshot(broken);
        await tools.Refuse("--inspect-overlay-reconstruction",broken,Path.Combine(broken,"project.cproj"),badStore,"--integrated");
        That(!Directory.Exists(badStore),"Invalid graph created a store");Same(broken,badBytes);
        string node="";
        async Task Run(string expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Contains(expected,StringComparison.Ordinal)&&receipt["stdout"].S().Contains(expected.Replace("plain=","again=",StringComparison.Ordinal),StringComparison.Ordinal),"Native existing storage differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(graph);await page.Open(other);await page.Open(caller);}
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.length===3&&"+Page.State(graph,"$graph")+".input.disabled");
            await r.Wait(Page.State(graph,counter)+".input.disabled");
            await r.Confirm(graph,counter,new{constant=3});await r.Confirm(graph,alias,new{input="n"});
            await r.Confirm(graph,set,new{constant=8});await r.Confirm(graph,output,new{local="borrowed"});await r.Confirm(graph,ret,new{node="seed"});
            await r.Confirm(other,"group",true);
            await Monitor(p);await Monitor(q);
        }
        await Run("plain=8,3,8");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(graph);await page.Open(caller);}
            await Monitor(p);await Monitor(q);
            await BindingDraft(q,graph,alias,new{node="seed"});
            // Separate local value and alias source have distinct identities.
            await BindingSave(p,graph,counter,new{constant=10});await r.Confirm(graph,counter,new{constant=10});
            await q.Wait(Page.State(graph,alias)+".dirty");
            await BindingDraft(p,graph,alias,new{node="seed"});
            await Rebut(p,q,graph,alias,graph,alias,store);
            await q.Button(graph,alias,"초안 취소");await p.Button(graph,alias,"초안 취소");
            await BindingDraft(p,graph,alias,new{node="seed"});
            await RejectSubmit(p,graph,alias,new{constant=9},store,"Invalid field value");
            await RejectSubmit(p,graph,alias,new{local="counter"},store,"Invalid field value");
            await p.Button(graph,alias,"초안 취소");
            await BindingSave(q,graph,set,new{constant=7});await r.Confirm(graph,set,new{constant=7});
            await DraftFunction(p,caller,"Advance","n += 2; return n;");
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-parameter-mode=\"0\"]')","ref");
            await p.Button(caller,"function:new");await r.Wait(Listed(Id("Advance")));await FormFunctionReady(p,caller);
            // Opening again fetches the current bound-function catalogue.
            await p.Close(graph);await p.Open(graph);
            // A fresh session also proves the existing graph's local catalog
            // does not depend on a previously created editor panel.
            await using var s=await Login(server,"writerA");await s.Open(graph);
            const string slot="insert:assign:out_total";
            var proposed=await CallDraft(s,graph,slot,Id("Advance"),new(){{"n",new{local="borrowed"}}});
            await s.Button(graph,slot);await r.Confirm(graph,slot,proposed);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.feature==="+J(Id("Advance"))+")");
            node=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(Id("Advance"))+").id")).S();
            await r.Confirm(graph,"arg:"+node+":n",new{local="borrowed"});
            await p.Wait(Page.State(graph,alias)+".bindingForm.options.some(option=>option.key==="+J("node:"+node)+")");
            await BindingDraft(p,graph,alias,new{node="seed"});
            // The selected result is a real slot but its producer comes
            // after an existing set and uses this alias itself.
            await RejectSubmit(p,graph,alias,new{node},store,"Invalid field value");await p.Button(graph,alias,"초안 취소");
            await BindingSave(q,graph,output,new{node});await r.Confirm(graph,output,new{node});
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        Directory.Move(source,source+"-offline");await Run("plain=9,10,9");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,counter,new{constant=10});await p.Confirm(graph,alias,new{input="n"});
            await p.Confirm(graph,"arg:"+node+":n",new{local="borrowed"});
            await BindingSave(p,graph,alias,new{node="seed"});
            await p.Confirm(graph,output,new{node});
        }
        await Run("plain=5,9,9");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,alias,new{node="seed"});
            await BindingSave(p,graph,output,new{local="borrowed"});
            await Toggle(p,graph,"cell:presence:"+node,false,compound:false);await p.Confirm(graph,"cell:presence:"+node,false);
        }
        await Run("plain=5,7,7");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await Toggle(p,graph,"cell:presence:"+node,true,compound:false);await p.Confirm(graph,"cell:presence:"+node,true);
            await p.Confirm(graph,"arg:"+node+":n",new{local="borrowed"});
            await BindingSave(p,graph,alias,new{input="n"});
            await BindingSave(p,graph,counter,new{constant=12});
        }
        await Run("plain=9,12,9");Same(source+"-offline",original);
        pass("native imported non-compound root admission, fixed local/alias and set/output editing, actual ref storage and per-invocation initial value, target-only peer rebuttal, grouped call Undo, replay and CLR Build/Run");
    }
}
