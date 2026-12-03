using static Check;

sealed partial class Scenarios
{
    public async Task ConnectedContractMigration()
    {
        string source=Path.Combine(tools.Root,"connected-contract"),store=source+"-store",caller=Id("StartBody"),feature=Id("Reorderable"),impl=Id("Reorderable_Body"),
            graph=Id("Calc_Body"),other=Id("FirstBody"),slot="insert:result:exit:return",otherSlot="insert:after:exit:return",reorder="$contract-reorder";
        string initial="(int n, int bonus) -> int",swapped="(int bonus, int n) -> int",body="return n * 10 + bonus;",
            next=J(new{parameters=new[]{new{name="bonus",type="int"},new{name="n",type="int"}},returns="int"}),
            prior=J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"}},returns="int"});
        await tools.Emit(source);
        // An actual closed positive source proof, not an exception for
        // fixture IDs. Other project fixtures intentionally remain opaque.
        Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string node="",otherNode="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await DraftFunction(p,caller,"Reorderable",body,twoParams:true);
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=\"function-kind\"]')","unbound");
            await p.Fill(form+".querySelector('[data-parameter-name=\"1\"]')","bonus");
            await p.Fill(form+".querySelector('[data-parameter-type=\"1\"]')","int");
            await p.Button(caller,"function:new");await r.Wait(Listed(feature));await FormFunctionReady(p,caller);
            await DraftFunction(p,caller,"Calc","return 0;",blueprint:true);await p.Button(caller,"function:new");await r.Wait(Listed(graph));
            foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(impl);await page.Open(graph);await page.Open(other);}
            await p.Confirm(feature,"$contract",initial);await p.Confirm(impl,"body:common",body);
            var first=await CallDraft(p,graph,slot,feature,new(){{"n",new{constant=5}},{"bonus",new{constant=7}}});first["signature"]=initial;
            await p.Button(graph,slot);await r.Confirm(graph,slot,first);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.feature==="+J(feature)+")");
            node=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            await BindingSave(p,graph,"$return-binding",new{node});
            await q.Wait(Page.State(graph,"arg:"+node+":bonus")+"!==undefined");
            await BindingSave(q,graph,"arg:"+node+":bonus",new{constant=8});await r.Confirm(graph,"arg:"+node+":bonus",new{constant=8});
            var second=await CallDraft(p,other,otherSlot,feature,new(){{"n",new{constant=3}},{"bonus",new{constant=4}}});second["signature"]=initial;
            await p.Button(other,otherSlot);await r.Confirm(other,otherSlot,second);
            await r.Wait(Page.State(other,"group")+".saved.graph.nodes.some(n=>n.feature==="+J(feature)+")");
            otherNode=(await r.Eval(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            await Toggle(p,other,"cell:presence:"+otherNode,false,compound:false);await r.Confirm(other,"cell:presence:"+otherNode,false);
            await p.Save(caller,"body:common","global::System.Console.WriteLine(calls.Calc.Invoke(0)); return 0;","global::System.Console.WriteLine(calls.Calc.Invoke(0)); return 0;");
            await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            Same(source,original);
        }
        int revision=Frames(store).Count;
        async Task CheckRun(int rev)
        {
            var receipt=await Build(store,rev,digest,"portable");
            try{That(receipt["stdout"].S().Contains("58",StringComparison.Ordinal),"Named binding behavior changed: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        Directory.Move(source,source+"-offline");await CheckRun(revision);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(graph);await page.Open(other);}
            await Monitor(p);await Monitor(q);
            string argument="arg:"+node+":n";
            await q.Confirm(graph,argument,new{constant=5});
            await BindingDraft(q,graph,argument,new{constant=6});
            await p.Input(feature,reorder,next);
            await Rebut(p,q,feature,reorder,feature,reorder,store);await q.Button(graph,argument,"초안 취소");
            string wrong=J(new{parameters=new[]{new{name="bonus",type="int"},new{name="renamed",type="int"}},returns="int"});
            await RejectSubmit(p,feature,reorder,wrong,store,"Invalid field value");
            await BindingDraft(q,graph,argument,new{constant=6});
            int before=Frames(store).Count;
            await Consent(p,q,feature,reorder,feature,reorder);await r.Confirm(feature,reorder,next);await r.Confirm(feature,"$contract",swapped);
            var frames=Frames(store);
            That(frames.Count==before+1&&frames[^1].Commit["Changes"]!.AsArray().Count==4,"Migration was not one exact contract and two-call frame");
            await q.Wait(Page.State(graph,argument)+".dirty&&"+Page.State(graph,argument)+".input.value==='6'");
            await q.Button(graph,argument,"초안 취소");
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Confirm(graph,"arg:"+node+":bonus",new{constant=8});
            await r.Confirm(other,"cell:presence:"+otherNode,false);
            await Toggle(p,other,"cell:presence:"+otherNode,true,compound:false);await r.Confirm(other,"cell:presence:"+otherNode,true);
            await r.Wait(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Confirm(other,"arg:"+otherNode+":n",new{constant=3});
            await ProposeRefusal(p,feature,reorder,0,409,"stale_revision");
            await BindingSave(q,other,"arg:"+otherNode+":bonus",new{constant=9});await r.Confirm(other,"arg:"+otherNode+":bonus",new{constant=9});
            await TargetOnly(p);await TargetOnly(q);
        }
        revision=Frames(store).Count;await CheckRun(revision);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(caller);await p.Open(other);
            await p.Confirm(feature,"$contract",swapped);
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",initial);
            await p.Confirm(feature,reorder,prior);await p.Confirm(other,"arg:"+otherNode+":bonus",new{constant=9});
            // No inference from arbitrary C# source: even an otherwise
            // valid but unrecognized body permanently closes migration.
            await p.Save(caller,"body:common","Console.WriteLine(calls.Calc.Invoke(0)); return 0;","Console.WriteLine(calls.Calc.Invoke(0)); return 0;");
            await p.Wait(Page.State(feature,reorder)+".input.disabled");
            await ProposeRefusal(p,feature,reorder,2,403);
        }
        revision=Frames(store).Count;await CheckRun(revision);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);
            await p.Confirm(feature,"$contract",initial);await p.Wait(Page.State(feature,reorder)+".input.disabled");
            await ProposeRefusal(p,feature,reorder,2,403);
        }
        Same(source+"-offline",original);
        pass("closed-source connected function parameter reorder/Undo across active and archived native call sites, exact named binding identity, target-only conflicts, stale/opaque proof refusal, restart and unchanged actual execution");
    }
    static async Task FormFunctionReady(Page page,string caller)=>await page.Wait("!"+Page.State(caller,"function:new")+".pending&&!"+Page.State(caller,"function:new")+".dirty");
}
