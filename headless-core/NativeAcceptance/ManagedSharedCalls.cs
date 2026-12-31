using static Check;

sealed partial class Scenarios
{
    public async Task ManagedSharedCalls()
    {
        string source=Path.Combine(tools.Root,"managed-shared-calls"),store=source+"-store",caller=Id("StartBody"),root=Id("Calc_Body");
        const string ns="Integrated.Lib",feature=ns+"::Reorderable",impl=feature+"_Body",helper=ns+"::Helper_Body",variant=helper+"#blueprint-windows",presence="$target-graph-presence",
            slot="insert:result:exit:return",reorder="$contract-reorder",initial="(int n, int bonus) -> int",swapped="(int bonus, int n) -> int";
        await tools.Emit(source);Write(source,"start.csbody","return 0;");Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable;");
        var original=Snapshot(source);string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var(digest,_)=await tools.Inspect(source,store,scope);
        string rootNode="",helperNode="",variantNode="";
        string next=J(new{parameters=new[]{new{name="bonus",type="int"},new{name="n",type="int"}},returns="int"}),
            prior=J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"}},returns="int"});
        async Task Ready(Page p)=>await p.Wait("!"+Page.State(caller,"function:new")+".pending&&!"+Page.State(caller,"function:new")+".dirty");
        // Reader acknowledgement is not the author's completed graph
        // projection. A later event can still lock/rebuild the binding
        // control. Wait for the exact author receipt, graph and cursor,
        // including the newly inserted producer's typed choice.
        async Task SaveReturn(Page author,string id,string insertion,object insertValue,int graphRevision,string node)
        {
            await author.Confirm(id,insertion,insertValue);
            var graph=await Graph(author,id,"$graph",graphRevision);
            That(graph["nodes"]!.AsArray().Any(n=>n?["id"].S()==node),"Author graph does not contain the confirmed return producer");
            string state=Page.State(id,"$return-binding"),insertState=Page.State(id,insertion);
            await author.Wait(state+"?.canWrite===true&&!"+state+".pending&&!"+state+".incoming&&!"+state+".row.reloading&&"+
                "("+state+".row.lastEventCursor??0)>=("+state+".row.projectionWait??0)&&!"+insertState+".pending&&!"+insertState+".dirty&&"+
                "!"+state+".bindingForm.choice.disabled&&[..."+state+".bindingForm.choice.options].some(o=>o.value==="+J("node:"+node)+")");
            await BindingSave(author,id,"$return-binding",new{node});
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=function-pack]')",ns);await p.Fill(form+".querySelector('[data-part=function-kind]')","unbound");
            await TypedFunction(p,caller,"Reorderable",[("n","int"),("bonus","int")],"int","return n * 10 + bonus;");
            await p.Button(caller,"function:new");await r.Open(feature);await Ready(p);
            await p.Fill(form+".querySelector('[data-part=function-pack]')",ns);
            await TypedFunction(p,caller,"Helper",[],"int","return 0;",true);
            await p.Button(caller,"function:new");await r.Open(helper);await Ready(p);
            await DraftFunction(p,caller,"Calc","return 0;",blueprint:true);await p.Button(caller,"function:new");await r.Open(root);
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{feature,impl,helper,root})await page.Open(id);
            var a=await CallDraft(p,root,slot,feature,new(){{"n",new{constant=5}},{"bonus",new{constant=7}}});a["signature"]=initial;
            await p.Button(root,slot);await r.Confirm(root,slot,a);
            rootNode=ByKind(await Graph(r,root,"$graph",2),"call")["id"].S();
            var b=await CallDraft(q,helper,slot,feature,new(){{"n",new{constant=3}},{"bonus",new{constant=4}}});b["signature"]=initial;
            await q.Button(helper,slot);await r.Confirm(helper,slot,b);
            helperNode=ByKind(await Graph(r,helper,"$graph",2),"call")["id"].S();
            await SaveReturn(q,helper,slot,b,2,helperNode);
            await p.Input(helper,"blueprint:windows","return 0;");await p.Button(helper,"blueprint:windows");
            foreach(var page in new[]{p,q,r})await page.Open(variant);
            var archived=await CallDraft(p,variant,slot,feature,new(){{"n",new{constant=9}},{"bonus",new{constant=1}}});archived["signature"]=initial;
            await p.Button(variant,slot);await r.Confirm(variant,slot,archived);
            variantNode=ByKind(await Graph(r,variant,"$graph",2),"call")["id"].S();
            await SaveReturn(p,variant,slot,archived,2,variantNode);
            await p.Save(variant,presence,"false",false);await r.Confirm(variant,presence,false);
            string tail="insert:"+rootNode+":exit:return";
            var c=await CallDraft(p,root,tail,ns+"::Helper",new());c["signature"]=(await p.Eval("documents.get("+J(root)+").callCatalog.find(x=>x.id==="+J(ns+"::Helper")+").signature")).S();
            await p.Button(root,tail);await r.Confirm(root,tail,c);
            string helperCall=(await r.Eval(Page.State(root,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(ns+"::Helper")+").id")).S();
            await SaveReturn(p,root,tail,c,3,helperCall);
            const string main="global::System.Console.WriteLine(calls.Calc.Invoke(0)); return 0;";
            await p.Save(caller,"body:common",main,main);
            await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            string arg="arg:"+helperNode+":n";
            await BindingDraft(q,helper,arg,new{constant=8});await q.Wait(Page.State(helper,arg)+".dirty");await p.Input(feature,reorder,next);
            try{await Rebut(p,q,feature,reorder,feature,reorder,store);}
            catch(TimeoutException error){throw new TimeoutException("Managed shared proposal: author="+(await p.Eval(Page.State(feature,reorder)+"?.state.textContent"))+
                " peer="+(await q.Eval(Page.State(feature,reorder)+"?.state.textContent"))+
                " notices="+(await q.Eval("notices.filter(x=>x.kind==='proposal'&&x.field==="+J(reorder)+").map(x=>({id:x.id,field:x.field,affected:x.affected}))")),error);}
            await q.Button(helper,arg,"초안 취소");await p.Button(feature,reorder);await r.Confirm(feature,"$contract",swapped);
            await r.Wait(Page.State(root,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Wait(Page.State(helper,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Confirm(helper,arg,new{constant=3});await r.Confirm(variant,"arg:"+variantNode+":n",new{constant=9});await r.Confirm(root,"arg:"+rootNode+":n",new{constant=5});
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        async Task Result(string target,int expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);
            try{That(receipt["stdout"].S().Trim()==expected.ToString(),"Native managed caller result differs: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Result("portable",34);await Result("windows",34);Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(helper);await p.Open(root);await p.Open(variant);
            await p.Confirm(feature,"$contract",swapped);await p.Save(variant,presence,"true",true);await p.Input(feature,reorder,prior);await p.Button(feature,reorder);
            await p.Confirm(feature,"$contract",initial);await p.Confirm(helper,"arg:"+helperNode+":n",new{constant=3});
        }
        await Result("portable",34);await Result("windows",91);Same(source+"-offline",original);
        pass("closed-source managed C# shared native root and same-owner Blueprint call contract migration, exact named binding and target-only peer rebuttal, grouped inverse and offline actual Build/Run");
    }
}
