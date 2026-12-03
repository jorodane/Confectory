using static Check;

sealed partial class Scenarios
{
    public async Task SetCells()
    {
        string source=Path.Combine(tools.Root,"set-cells"),store=source+"-store",graph=Id("FirstBody"),
            local="$local-binding:fresh",presence="$local-presence:fresh",ret="$return-binding";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string first="",second="";
        async Task SetDraft(Page p,string slot,string id,object value)
        {
            string form=Page.Field(graph,slot);
            await p.Fill(form+".querySelector('[data-part=\"insert-kind\"]')","set");
            await p.Fill(form+".querySelector('[data-part=\"set-local\"]')",id);
            await p.Input(graph,slot,J(value));
        }
        async Task Run(string value)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Contains("plain="+value,StringComparison.Ordinal)&&receipt["stdout"].S().Contains("again="+value,StringComparison.Ordinal),"Native set execution: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await Monitor(p);await Monitor(q);
            await p.Input(graph,"$local-new",J(new{id="fresh",name="Fresh",type="int",initial=new{constant=3}}));await p.Button(graph,"$local-new");
            await r.Confirm(graph,local,new{constant=3});await p.Wait("!"+Page.State(graph,"$local-new")+".dirty");
            await BindingSave(p,graph,ret,new{local="fresh"});await r.Confirm(graph,ret,new{local="fresh"});
            const string slot="insert:assign:out_total";
            await SetDraft(p,slot,"fresh",new{constant=12});
            await RejectSubmit(p,graph,slot,new{kind="set",local="fresh",value=new{constant=true}},store,"Invalid field value");
            await RejectSubmit(p,graph,slot,new{kind="set",local="missing",value=new{constant=12}},store,"Invalid field value");
            int before=Frames(store).Count;await p.Button(graph,slot);await r.Confirm(graph,slot,new{kind="set",local="fresh",value=new{constant=12}});
            That(Frames(store).Count==before+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==1,"Native set did not commit as one structural record");
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.kind==='set'&&n.local==='fresh')");
            first=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.kind==='set'&&n.local==='fresh').id")).S();
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==="+J(first)+").implementation===undefined");
            string arg="arg:"+first+":value";
            await q.Confirm(graph,arg,new{constant=12});
            await BindingSave(q,graph,arg,new{constant=20});await r.Confirm(graph,arg,new{constant=20});
            string next="insert:"+first+":out_total";
            await SetDraft(p,next,"borrowed",new{local="fresh"});
            await p.Button(graph,next);await r.Confirm(graph,next,new{kind="set",local="borrowed",value=new{local="fresh"}});
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.kind==='set'&&n.local==='borrowed'&&n.id!=='assign')");
            second=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.kind==='set'&&n.local==='borrowed'&&n.id!=='assign').id")).S();
            await q.Confirm(graph,"arg:"+second+":value",new{local="fresh"});
            await BindingDraft(q,graph,"arg:"+second+":value",new{constant=99});
            string cell="cell:presence:"+second;
            await p.Input(graph,cell,"false");await Rebut(p,q,graph,cell,graph,cell,store,"셀 삭제 저장");
            await q.Button(graph,"arg:"+second+":value","초안 취소");await p.Button(graph,cell,"초안 취소");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        await Run("20,20,20");Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,"arg:"+first+":value",new{constant=20});
            await Toggle(p,graph,"cell:presence:"+second,false,compound:false);await p.Confirm(graph,"cell:presence:"+second,false);
        }
        await Run("8,20,8");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await Toggle(p,graph,"cell:presence:"+second,true,compound:false);await p.Confirm(graph,"cell:presence:"+second,true);
            await p.Confirm(graph,"arg:"+second+":value",new{local="fresh"});
            await BindingSave(p,graph,ret,new{node="seed"});
            await Toggle(p,graph,"cell:presence:"+second,false,compound:false);await p.Confirm(graph,"cell:presence:"+second,false);
            await Toggle(p,graph,"cell:presence:"+first,false,compound:false);await p.Confirm(graph,"cell:presence:"+first,false);
            var before=Snapshot(store);
            await p.Input(graph,presence,"false");await p.Button(graph,presence,"로컬 삭제 저장");
            await p.Wait(Page.State(graph,presence)+".state.textContent.includes('graph_dependency')");Same(store,before);
            await p.Button(graph,presence,"초안 취소");
            await Toggle(p,graph,"cell:presence:"+first,true,compound:false);await p.Confirm(graph,"cell:presence:"+first,true);
            await Toggle(p,graph,"cell:presence:"+second,true,compound:false);await p.Confirm(graph,"cell:presence:"+second,true);
            await BindingSave(p,graph,ret,new{local="fresh"});
        }
        await Run("20,20,20");Same(source+"-offline",original);
        pass("native typed value-setting cell creation and independent binding edit, actual local/alias write, no C# record, peer rebuttal and grouped removal/Undo, archived storage dependency guard, replay and Build/Run");
    }
}
