using static Check;

sealed partial class Scenarios
{
    public async Task LocalLifecycle()
    {
        string source=Path.Combine(tools.Root,"local-lifecycle"),store=source+"-store",graph=Id("FirstBody"),form="$local-new",
            fresh="$local-binding:fresh",freshPresence="$local-presence:fresh",alias="$local-binding:shared",aliasPresence="$local-presence:shared",
            ret="$return-binding",output="$output-binding:total";
        await tools.Emit(source,"--emit-overlay-plain-io-fixture");var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string freshDraft=J(new{id="fresh",name="Fresh",type="int",initial=new{constant=9}}),aliasDraft=J(new{id="shared",name="Shared",type="int",source=new{input="n"}});
        async Task ToggleLocal(Page p,string field,bool present)
        {
            await p.Input(graph,field,present?"true":"false");await p.Button(graph,field,present?"로컬 Undo 저장":"로컬 삭제 저장");await p.Confirm(graph,field,present);
        }
        async Task RefuseDelete(Page p,string field)
        {
            var before=Snapshot(store);await p.Input(graph,field,"false");await p.Button(graph,field,"로컬 삭제 저장");
            await p.Wait(Page.State(graph,field)+".state.textContent.includes('graph_dependency')");Same(store,before);
            await p.Button(graph,field,"초안 취소");
        }
        async Task Run(string value)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Contains("plain="+value,StringComparison.Ordinal)&&receipt["stdout"].S().Contains("again="+value,StringComparison.Ordinal),"Local lifecycle native output: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await Monitor(p);await Monitor(q);
            // Same declaration ID conflicts on the local draft alone.
            await p.Input(graph,form,freshDraft);await q.Input(graph,form,J(new{id="fresh",name="Peer",type="int",initial=new{constant=77}}));
            await Rebut(p,q,graph,form,graph,form,store);await q.Button(graph,form,"초안 취소");
            // Independent IDs merge; no whole graph submission.
            await q.Input(graph,form,aliasDraft);
            await p.Button(graph,form);await q.Button(graph,form);
            await r.Confirm(graph,fresh,new{constant=9});await r.Confirm(graph,alias,new{input="n"});
            await p.Confirm(graph,freshPresence,true);await q.Confirm(graph,aliasPresence,true);
            await p.Wait("!"+Page.State(graph,form)+".dirty&&!"+Page.State(graph,form)+".pending");
            await ProposeRefusal(p,graph,"$local-create:fresh",0,409);
            // Live original local reference prevents deletion.
            await RefuseDelete(p,"$local-presence:counter");
            await BindingSave(p,graph,fresh,new{constant=12});await r.Confirm(graph,fresh,new{constant=12});
            await BindingSave(p,graph,ret,new{local="fresh"});await r.Confirm(graph,ret,new{local="fresh"});
            await RefuseDelete(p,freshPresence);
            await BindingSave(q,graph,alias,new{node="seed"});await r.Confirm(graph,alias,new{node="seed"});
            await BindingSave(q,graph,output,new{local="shared"});await r.Confirm(graph,output,new{local="shared"});
            await RefuseDelete(q,aliasPresence);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        await Run("8,12,3");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await BindingSave(p,graph,ret,new{node="seed"});await r.Confirm(graph,ret,new{node="seed"});
            await BindingSave(p,graph,output,new{local="borrowed"});await r.Confirm(graph,output,new{local="borrowed"});
            await q.Confirm(graph,fresh,new{constant=12});
            await BindingDraft(q,graph,fresh,new{constant=99});
            await p.Input(graph,freshPresence,"false");
            await Rebut(p,q,graph,freshPresence,graph,freshPresence,store,"로컬 삭제 저장");
            await q.Button(graph,fresh,"초안 취소");
            int before=Frames(store).Count;await p.Button(graph,freshPresence,"로컬 삭제 저장");await r.Confirm(graph,freshPresence,false);
            That(Frames(store).Count==before+1,"Local removal not atomic");
            await p.Wait(Page.State(graph,fresh)+".input.disabled");
            await ToggleLocal(p,aliasPresence,false);await r.Confirm(graph,aliasPresence,false);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.locals.every(local=>!['fresh','shared'].includes(local.id))");
        }
        await Run("8,3,8");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,freshPresence,false);await p.Confirm(graph,aliasPresence,false);
            await p.Confirm(graph,fresh,new{constant=12});await p.Confirm(graph,alias,new{node="seed"});
            await ToggleLocal(p,freshPresence,true);await ToggleLocal(p,aliasPresence,true);
            await BindingSave(p,graph,ret,new{local="fresh"});await BindingSave(p,graph,output,new{local="shared"});
        }
        await Run("8,12,3");Same(source+"-offline",original);
        pass("native local/alias independent creation, stable same-ID conflict, used storage deletion refusal, atomic tombstone Undo with latest initializer and alias source, target-only rebuttal, restart and actual native execution");
    }
}
