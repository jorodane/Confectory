using static Check;

sealed partial class Scenarios
{
    public async Task FlowRoutes()
    {
        foreach(bool async in new[]{false,true})
        {
            string source=Path.Combine(tools.Root,async?"async-route":"enum-route"),store=source+"-store",graph=Id(async?"StartBody":"FirstBody"),
                route=async?"$route:task:completion":"$route:choose:case:yes",prior=async?"complete_a":"yes",next=async?"complete_b":"return:choose",
                body=async?"node:task":"node:no";
            await tools.Emit(source,async?"--emit-overlay-native-async-fixture":"--emit-overlay-native-switch-fixture");
            var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
            async Task Run(bool changed)
            {
                var receipt=await Build(store,Frames(store).Count,digest,"portable");
                try
                {
                    string stdout=receipt["stdout"].S();
                    if(async)
                    {
                        string selected=changed?"completion-b":"completion-a",absent=changed?"completion-a":"completion-b";
                        That(stdout.IndexOf("async-before",StringComparison.Ordinal)>=0&&stdout.IndexOf("async-after",StringComparison.Ordinal)>stdout.IndexOf("async-before",StringComparison.Ordinal)&&
                            stdout.IndexOf(selected,StringComparison.Ordinal)>stdout.IndexOf("async-after",StringComparison.Ordinal)&&
                            stdout.IndexOf("async-continuation",StringComparison.Ordinal)>stdout.IndexOf(selected,StringComparison.Ordinal)&&
                            !stdout.Contains(absent,StringComparison.Ordinal)&&stdout.Split(selected,StringSplitOptions.None).Length==2,"Async native completion order: "+stdout);
                    }
                    else That(stdout.Contains("switch-after",StringComparison.Ordinal)&&!stdout.Contains("switch-no",StringComparison.Ordinal)&&
                        stdout.Contains("switch-yes",StringComparison.Ordinal)!=changed,"Native explicit empty case: "+stdout);
                }
                finally{DeleteBuild(receipt,tools.BuildTemp);}
            }
            await using(var server=await tools.Server(source,store,digest,trace:true))
            {
                await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
                foreach(var page in new[]{p,q,r})await page.Open(graph);
                await r.Confirm(graph,route,prior);
                await r.Wait(Page.State(graph,route)+".input.disabled");
                await p.Wait(Page.State(graph,route)+".input.querySelector('option[value="+J(next)+"]')!==null");
            }
            await Run(false);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
                foreach(var page in new[]{p,q,r})await page.Open(graph);
                await Monitor(p);await Monitor(q);
                await p.Input(graph,route,next);await q.Input(graph,route,next);
                await Rebut(p,q,graph,route,graph,route,store);await q.Button(graph,route,"초안 취소");
                await RejectSubmit(p,graph,route,"missing",store,"Invalid field value");
                string local=(await q.Eval(Page.State(graph,body)+".input.value")).S()+" // independent draft";
                await q.Input(graph,body,local);
                int before=Frames(store).Count;
                await p.Button(graph,route);await r.Confirm(graph,route,next);await p.Confirm(graph,route,next);
                That(Frames(store).Count==before+1,"Route change was not atomic");
                That((await q.Eval(Page.State(graph,body)+".input.value")).S()==local,"Unrelated source draft lost");
                await q.Button(graph,body,"초안 취소");
                await ProposeRefusal(p,graph,route,0,409);
                await TargetOnly(p);Same(source,original);
            }
            Directory.Move(source,source+"-offline");await Run(true);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(graph);await p.Confirm(graph,route,next);
                await p.Button(graph,route,"값 그룹 Undo 저장");await p.Confirm(graph,route,prior);
            }
            await Run(false);Same(source+"-offline",original);
        }
        pass("existing native enum case and async completion destination edit, exact port identity and lowerer proof, target-only rebuttal, stale and invalid route refusal, independent draft, grouped Undo and real ordered execution after restart");
    }
}
