using static Check;

sealed partial class Scenarios
{
    public async Task FunctionEvolution()
    {
        string source=Path.Combine(tools.Root,"function-evolution"),store=source+"-store",caller=Id("StartBody"),feature=Id("Evolving"),
            implementation=Id("Evolving_Body"),graph=Id("FirstBody"),slot="insert:after:exit:return",edit="$contract-edit";
        await tools.Emit(source);
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string originalBody="return n + 1;",body="Console.WriteLine(\"evolution=\"+(n+bonus)); return n+bonus;",
            firstSignature="(int n) -> int",nextSignature="(int n, int bonus) -> int",
            changed=J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"}},returns="int"});
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(caller);await page.Open(graph);}
            await Monitor(p);await Monitor(q);
            await DraftFunction(p,caller,"Evolving",originalBody);
            await p.Fill(Page.Field(caller,"function:new")+".querySelector('[data-part=\"function-kind\"]')","unbound");
            await p.Button(caller,"function:new");await r.Wait(Listed(feature));
            foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(implementation);}
            await p.Confirm(feature,"$contract",firstSignature);
            That((await p.Eval("!windows.get("+J(caller)+").fields.has('import:Evolving')"))!.GetValue<bool>(),"Unbound creation silently registered an entry import");
            await q.Wait("windows.get("+J(graph)+").callCatalog.some(c=>c.id==="+J(feature)+"&&c.signature==="+J(firstSignature)+")");
            var stale=await CallDraft(q,graph,slot,feature,new(){{"n",new{constant=5}}});stale["signature"]=firstSignature;
            await q.Input(implementation,"body:common","return n-1;");
            await p.Input(feature,edit,changed);
            await Rebut(p,q,feature,edit,feature,edit,store);await q.Button(implementation,"body:common","초안 취소");
            await p.Button(feature,edit);await r.Confirm(feature,edit,changed);await r.Confirm(feature,"$contract",nextSignature);
            await r.Confirm(implementation,"body:common",originalBody);
            await q.Wait(Page.State(graph,slot)+".callContractChanged===true&&"+Page.State(graph,slot)+".dirty");
            That((await q.Eval(Page.State(graph,slot)+".compoundForm.bindings.some(b=>b.arg.name==='n'&&b.value.value==='5')"))!.GetValue<bool>(),"Changed call contract discarded draft input");
            await q.Button(graph,slot,"초안 취소");
            await p.Save(implementation,"body:common",body,body);await r.Confirm(implementation,"body:common",body);
            var call=await CallDraft(q,graph,slot,feature,new(){{"n",new{constant=5}},{"bonus",new{constant=7}}});call["signature"]=nextSignature;
            await RejectSubmit(q,graph,slot,stale,store,"Call contract changed; preserve draft and select current contract",expectedStatus:409);
            await q.Button(graph,slot);await r.Confirm(graph,slot,call);
            await p.Wait(Page.State(feature,edit)+".input.disabled");
            await ProposeRefusal(p,feature,edit,1,403);
            await ProposeRefusal(p,feature,"$contract-reorder",0,403);
            await r.Wait(Page.State(graph,"group")+".saved.graph.nodes.some(n=>n.feature==="+J(feature)+")");
            string node=(await r.Eval(Page.State(graph,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            string presence="cell:presence:"+node;
            await p.Wait(Page.State(graph,presence)+"!==undefined");
            await Toggle(p,graph,presence,false,compound:false);await r.Confirm(graph,presence,false);
            await ProposeRefusal(p,feature,edit,1,403); // archived calls also retain the ABI
            await Toggle(p,graph,presence,true,compound:false);await r.Confirm(graph,presence,true);
            string entry="Console.WriteLine(\"first=\"+calls.First.Invoke()); return 0;";
            await p.Save(caller,"body:common",entry,entry);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Confirm(feature,"$contract",nextSignature);
            await p.Wait(Page.State(feature,edit)+".input.disabled");await ProposeRefusal(p,feature,edit,1,403);
            await p.Open(implementation);await p.Confirm(implementation,"body:common",body);
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            That(receipt["stdout"].S().Contains("evolution=12",StringComparison.Ordinal),"Updated native signature invocation did not run");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("unbound native function signature revision, exact target-only body conflict and preserved call draft, stale-signature refusal, first confirmed call locks ABI, replay and actual typed invocation");
    }
}
