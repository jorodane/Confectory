using static Check;

sealed partial class Scenarios
{
    public async Task ImportedControlFlow()
    {
        foreach(bool async in new[]{false,true})
        {
            string source=Path.Combine(tools.Root,async?"imported-async":"imported-switch"),store=source+"-store",
                graph=Id(async?"StartBody":"FirstBody"),field=async?"node:task":"node:choose";
            await tools.Emit(source,async?"--emit-overlay-native-async-fixture":"--emit-overlay-native-switch-fixture");
            var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
            string prior=async?"Console.WriteLine(\"async-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"async-after\"); return 0;":"return Result.Yes;",
                changed=async?"Console.WriteLine(\"async-before\"); await global::System.Threading.Tasks.Task.Delay(10); Console.WriteLine(\"async-edited\"); return 0;":"return Result.No;";
            async Task Run(bool edited)
            {
                var receipt=await Build(store,Frames(store).Count,digest,"portable");
                try
                {
                    string stdout=receipt["stdout"].S();
                    string first=async?"async-before":edited?"switch-no":"switch-yes",
                        after=async?(edited?"async-edited":"async-after"):"switch-after",
                        absent=async?(edited?"async-after":"async-edited"):(edited?"switch-yes":"switch-no");
                    That(stdout.IndexOf(first,StringComparison.Ordinal)>=0&&stdout.IndexOf(first,StringComparison.Ordinal)<stdout.IndexOf(after,StringComparison.Ordinal)&&
                        stdout.Split(first,StringSplitOptions.None).Length==2&&stdout.Split(after,StringSplitOptions.None).Length==2&&!stdout.Contains(absent,StringComparison.Ordinal),
                        "Native execution route/order differs: "+stdout);
                }
                finally{DeleteBuild(receipt,tools.BuildTemp);}
            }
            await using(var server=await tools.Server(source,store,digest,trace:true))
            {
                await using var p=await Login(server,"writerA");await using var r=await Login(server,"reader");
                await p.Open(graph);await r.Open(graph);
                await p.Confirm(graph,field,prior);
                await r.Wait(Page.State(graph,"$graph")+".saved.graph.profile==="+J(async?"async-acyclic-switch-v1":"sync-acyclic-switch-v1"));
                await p.Wait(Page.State(graph,"$graph")+".input.disabled&&!"+Page.State(graph,field)+".input.disabled");
                That((await p.Eval("[...windows.get("+J(graph)+").fields.keys()].every(key=>!key.startsWith('insert:'))"))!.GetValue<bool>(),
                    "Nonserial graph unexpectedly exposes serial editing");
                if(!async)
                {
                    string card="windows.get("+J(graph)+").card";
                    string Selector(string css)=>card+".querySelector("+J(css)+")";
                    string tab=Selector("[data-branch-port='case:no']"),yes=Selector("[data-branch-panel='case:yes']"),no=Selector("[data-branch-panel='case:no']");
                    await p.Wait(tab+"!==null&&"+yes+"!==null&&"+no+"!==null");
                    That((await p.Eval(Selector("[data-branch-port='case:yes']")+".textContent==='Yes'&&"+tab+".textContent==='No'&&"+
                        Selector("[data-cell-id=after]")+".closest('.blueprint-branches')===null"))!.GetValue<bool>(),"Switch continuation or condition labels differ");
                    await Monitor(p);int frames=Frames(store).Count;
                    await p.Click(tab);await p.Wait(yes+".hidden&&!"+no+".hidden");
                    await p.Eval(tab+".focus()");
                    await p.KeyPress("ArrowLeft","ArrowLeft",37);await p.Wait("!"+yes+".hidden&&"+no+".hidden");
                    await p.KeyPress("ArrowRight","ArrowRight",39);await p.Wait(yes+".hidden&&!"+no+".hidden");
                    await p.Input(graph,"node:no",LogBody("switch draft"));
                    await p.Eval("window.switchDraft="+Page.State(graph,"node:no")+".input");
                    await p.Click("windows.get("+J(graph)+").blueprintUI.native");
                    await p.Click("windows.get("+J(graph)+").blueprintUI.cells");
                    await p.Wait("!"+no+".hidden");
                    That((await p.Eval(Page.State(graph,"node:no")+".input===switchDraft&&"+Page.State(graph,"node:no")+".dirty&&recorded.length===0"))!.GetValue<bool>()&&Frames(store).Count==frames,"Switch tab/view lost draft or changed project");
                    await p.Button(graph,"node:no","초안 취소");
                }
            }
            await Run(false);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
                foreach(var page in new[]{p,q,r})await page.Open(graph);
                await Monitor(p);
                await q.Input(graph,field,prior+" // peer draft");await p.Input(graph,field,changed);
                await Rebut(p,q,graph,field,graph,field,store);
                await q.Button(graph,field,"초안 취소");await p.Button(graph,field);await r.Confirm(graph,field,changed);await p.Confirm(graph,field,changed);
                await TargetOnly(p);Same(source,original);
            }
            Directory.Move(source,source+"-offline");await Run(true);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var r=await Login(server,"reader");await r.Open(graph);await r.Confirm(graph,field,changed);
                await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(node=>node.id==="+J(async?"task":"choose")+
                    (async?"&&node.async===true)":"&&node.executionEnum.members.length===3)"));
            }
            Same(source+"-offline",original);
        }
        pass("native imported execution enum case/continuation and explicit async Task await, protected topology and source-only edits, target-only conflict, restart and actual exclusive/ordered Build/Run and explicit switch condition/continuation presentation");
    }
}
