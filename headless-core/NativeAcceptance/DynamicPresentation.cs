using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task DynamicPresentation()
    {
        string source=Path.Combine(tools.Root,"dynamic-presentation"),store=source+"-store",
            anchor=Id("Anchorone"),caller=Id("StartBody"),category=Id("Icongroup"),concept=Id("Iconconcept"),
            fn=Id("Iconwork"),graph=Id("Iconwork_Body");
        const string icon="$editor-icon",marker="$cell-relocate",view="$graph";
        string NodeIcon(string key)=>"$node-icon:"+key;
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string compound="",tail="",copy="",copiedFirst="",copiedSecond="";
        int revision;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            await p.Open(anchor);await p.Open(caller);
            await DraftSemantic(p,anchor,"category","Icongroup","Group icon");await p.Button(anchor,"semantic:new");await p.Wait(Listed(category));
            await DraftSemantic(p,anchor,"concept","Iconconcept","Concept icon");await p.Button(anchor,"semantic:new");await p.Wait(Listed(concept));
            await TypedFunction(p,caller,"Iconwork",[],"void",LogBody("native result"),true);await p.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{category,concept,fn,graph})await page.Open(id);
            await p.Save(category,icon,"★","★");await r.Confirm(category,icon,"★");
            await p.Save(concept,icon,"◆","◆");await r.Confirm(concept,icon,"◆");
            await p.Save(fn,icon,"🌿","🌿");await r.Confirm(fn,icon,"🌿");
            That((await r.Eval(Page.State(fn,icon)+".input.disabled"))!.GetValue<bool>(),"Reader may edit new declaration");
            await p.Save(graph,NodeIcon("result"),"⚙","⚙");await r.Confirm(graph,NodeIcon("result"),"⚙");
            string slot="insert:result:exit:return";
            await CompoundDraft(p,graph,slot,LogBody("one"),LogBody("two"));await p.Button(graph,slot);await r.Confirm(graph,slot,CompoundValue(LogBody("one"),LogBody("two")));
            compound=Order(await Graph(r,graph,view,2))[1];
            string after="insert:"+compound+":exit:return";
            await p.Save(graph,after,LogBody("tail"),LogBody("tail"));tail=Order(await Graph(r,graph,view,3))[2];
            await p.Save(graph,NodeIcon(compound),"◎","◎");
            await p.Save(graph,NodeIcon(compound+"/first"),"●","●");
            await p.Save(graph,NodeIcon(compound+"/second"),"◆","◆");
            await q.Confirm(graph,NodeIcon(compound+"/first"),"●");
            await p.Save(graph,NodeIcon(compound+"/second"),"","");
            await r.Confirm(graph,NodeIcon(compound+"/second"),"");
            string move=await RelocationChoice(p,graph,"move",compound,tail,"exit:return");
            await q.Fill(Page.State(graph,NodeIcon(compound+"/first"))+".input","✦");
            await p.Input(graph,marker,move);await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,NodeIcon(compound+"/first"),"초안 취소");
            await p.Button(graph,marker);await r.Confirm(graph,marker,move);
            That(Order(await Graph(r,graph,view,4)).SequenceEqual(["result",tail,compound]),"Move changed native IDs/order");
            await r.Confirm(graph,NodeIcon(compound+"/first"),"●");
            string duplicate=await RelocationChoice(p,graph,"copy",compound,"result",tail);
            int before=Frames(store).Count;
            await p.Save(graph,marker,duplicate,duplicate);
            var copied=await Graph(r,graph,view,5);copy=Order(copied)[1];
            That(copy!=compound&&Order(copied)[^1]==compound&&Frames(store).Count==before+1,"Copy was not one independent native subtree receipt");
            var leaves=Order(Node(copied,copy)["graph"]!);copiedFirst=copy+"/"+leaves[0];copiedSecond=copy+"/"+leaves[1];
            That(!leaves.Contains("first")&&!leaves.Contains("second"),"Copy reused private leaf identities");
            await r.Confirm(graph,NodeIcon(copy),"◎");await r.Confirm(graph,NodeIcon(copiedFirst),"●");await r.Confirm(graph,NodeIcon(copiedSecond),"");
            await p.Save(graph,NodeIcon(copiedFirst),"★","★");await q.Confirm(graph,NodeIcon(copiedFirst),"★");
            await q.Save(graph,NodeIcon(compound+"/first"),"🌿","🌿");await p.Confirm(graph,NodeIcon(compound+"/first"),"🌿");
            await p.Wait("windows.get("+J(graph)+").card.querySelector('[data-cell-icon='+CSS.escape("+J(copiedFirst)+")+']')?.textContent==='★'");
            await TargetOnly(p);await TargetOnly(q);
            const string main="calls.Iconwork.Invoke(); return 0;";
            await p.Save(caller,"body:common",main,main);
            revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Presentation Save accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            string output=built["output"].S();
            var model=JsonNode.Parse(File.ReadAllText(Path.Combine(output,"overlay-function-Iconwork.graph.json")))!;
            That(Node(model,copy)["icon"]!.S()=="◎"&&Node(Node(model,copy)["graph"]!,copiedFirst.Split('/')[^1])["icon"]!.S()=="★"&&
                Node(Node(model,compound)["graph"]!,"first")["icon"]!.S()=="🌿"&&Node(Node(model,copy)["graph"]!,copiedSecond.Split('/')[^1])["icon"] is null,"Exact materialized copy identity/icons differ");
            That(built["stdout"].S().Replace("\r","").Contains("native result\none\ntwo\ntail\none\ntwo"),"Copied native execution order differs");
            That(File.ReadAllText(Path.Combine(output,"overlay-declaration-Icongroup.celem")).Contains("editorIcon",StringComparison.Ordinal),"Dynamic declaration icon missing");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await p.Open(fn);await p.Confirm(fn,icon,"🌿");
            await p.Confirm(graph,NodeIcon(copiedFirst),"★");await p.Confirm(graph,NodeIcon(compound+"/first"),"🌿");
            await q.Fill(Page.State(graph,NodeIcon(copiedFirst))+".input","✦");
            string undo=await RelocationChoice(p,graph,"undo","","","");
            await p.Input(graph,marker,undo);await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,NodeIcon(copiedFirst),"초안 취소");await p.Button(graph,marker);await p.Confirm(graph,marker,undo);
            That(!Order(await Graph(p,graph,view,6)).Contains(copy),"Copy Undo did not retire subtree");
            await ProposeRefusal(p,graph,NodeIcon(copiedFirst),1,403);
            await p.Wait(Page.State(graph,NodeIcon(copiedFirst))+".input.disabled");
            await p.Confirm(graph,NodeIcon(compound+"/first"),"🌿");
            undo=await RelocationChoice(p,graph,"undo","","","");await p.Save(graph,marker,undo,undo);
            That(Order(await Graph(p,graph,view,7)).SequenceEqual(["result",compound,tail]),"Move Undo changed original identity");
            await p.Confirm(graph,NodeIcon(compound+"/first"),"🌿");
        }
        var restored=await Build(store,revision+2,digest,"portable",execute:true);
        try{That(restored["stdout"].S().Replace("\r","").Contains("native result\none\ntwo\ntail")&&!restored["stdout"].S().Replace("\r","").Contains("tail\none"),"Undo execution differs");}
        finally{DeleteBuild(restored,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native dynamic Category/Concept/Function and generated action icons, exact stable move identity, compound clone confirmed icon snapshot and new independent child IDs, peer rebuttal and grouped Undo, restart and real Build/Run");
    }
}
