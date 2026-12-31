using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task BranchCallCards()
    {
        string source=Path.Combine(tools.Root,"branch-call-cards"),store=source+"-store";
        string graph=Id("FirstBody"),caller=Id("StartBody"),bonus=Id("Bonus"),slot="insert:after:exit:return";
        await tools.Emit(source);
        Write(source,"bonus.celem",$"function {bonus} (int n) -> int {{ provide {bonus} with {Id("BonusBody")}; }}");
        Write(source,"bonus-body.celem",$"implementation {Id("BonusBody")} for {bonus} (int n) -> int {{ body common \"bonus.csbody\"; }}");
        Write(source,"bonus.csbody","Console.WriteLine(\"card=\" + n); return n + 2;");
        Write(source,"start-body.celem",File.ReadAllText(Path.Combine(source,"start-body.celem")).Replace("as Bonus ()","as Bonus (int)"));
        Write(source,"start.csbody","Console.WriteLine(\"first=\"+calls.First.Invoke()); return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string scope="",one="",two="",other="",before=LogBody("taken-true"),alternate=LogBody("taken-false");
        string row="windows.get("+J(graph)+")", root=Page.State(graph,"group")+".saved.graph";
        string Tab(string port)=>row+".card.querySelector("+J("[data-branch-scope='"+scope+"'] [data-branch-port='"+port+"']")+")";
        string Nested()=>root+".nodes.find(n=>n.id==="+J(scope)+").graph";
        string Tail(string id)=>"insert:"+scope+"/"+id+":"+scope+"/exit:return";
        string Next(string id)=>Nested()+".edges.find(e=>e.from==="+J(id)+"&&e.port==='next').to";
        string Part(string name,string selector)=>Page.Field(graph,name)+"?.querySelector("+J(selector)+")";
        string Pick(string name)=>Part(name,"[data-pick-call]");
        string search="document.querySelector('#window-popup [data-function-query]')";
        string option="document.querySelector("+J("#window-popup [data-call-candidate='"+bonus+"']")+")";
        async Task Choose(Page page,string name,int value)
        {
            await page.PointerClick(Pick(name));
            await page.Fill(search,"unknown function");await page.Wait(option+"===null");
            await page.Fill(search,"bOnUs");
            await page.Wait(option+"?.textContent.includes('int n')&&"+option+".textContent.includes('→ int')");
            await page.PointerClick(option);
            await page.Fill(Part(name,"[data-arg-value=n]"),value.ToString());
            await page.Wait(Page.State(graph,name)+".dirty&&"+Pick(name)+".disabled");
        }
        object Call(int value)=>new{kind="call",feature=bonus,arguments=new{n=new{constant=value}}};
        string Arg(string id)=>"arg:"+scope+"/"+id+":n";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await Monitor(p);await Monitor(q);
            await p.Fill(Part(slot,"[data-part=insert-kind]"),"branch");
            await p.Fill(Part(slot,"[data-part=compound-first]"),"return true;");
            await p.Fill(Part(slot,"[data-part=compound-second]"),before);
            await p.Fill(Part(slot,"[data-part=branch-false]"),alternate);
            await p.Button(graph,slot);await r.Confirm(graph,slot,new{kind="branch",children=new[]{"return true;",before,alternate}});
            await r.Wait(root+".nodes.some(n=>n.graph?.entry==='condition')");
            scope=(await r.Eval(root+".nodes.find(n=>n.graph?.entry==='condition').id")).S();
            string yes=Tail("yes"),no=Tail("no");
            await r.Wait(Page.State(graph,yes)+"?.input.disabled&&"+Pick(yes)+"===null");
            await q.Click(Tab("false"));
            await p.PointerClick(Pick(yes));await p.Fill(search,"bonus");
            await p.Click("document.querySelector('#window-popup > button')");
            await p.Wait("!"+Page.State(graph,yes)+".dirty");
            await Choose(p,yes,4);await Choose(q,no,90);
            await p.Click(Tab("false"));await p.Wait(Tab("true")+".dataset.dirty==='true'");
            await p.Click(row+".blueprintUI.native");await p.Click(row+".blueprintUI.cells");
            await p.Close(graph);
            That(Frames(store).Count==1&&(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length"))!.I()==1,
                "Picking a function, typing or closing submitted a private draft");
            await q.Button(graph,no);await r.Confirm(graph,no,Call(90));
            await r.Wait(Next("no")+"!=='exit:return'");
            other=(await r.Eval(Next("no"))).S();
            That((await r.Eval(Next("yes"))).S()=="exit:return","Peer observed unconfirmed true arm");
            await p.Open(graph);await p.Click(Tab("true"));
            await p.Wait("!"+Page.State(graph,yes)+".input.disabled&&"+Page.State(graph,yes)+".dirty&&"+Part(yes,"[data-arg-value=n]")+".value==='4'");
            await p.Button(graph,yes);await r.Confirm(graph,yes,Call(4));
            await r.Wait(Next("yes")+"!=='exit:return'");one=(await r.Eval(Next("yes"))).S();
            string next=Tail(one);
            await Choose(p,next,17);await p.Button(graph,next);await r.Confirm(graph,next,Call(17));
            await r.Wait(Next(one)+"!=='exit:return'");two=(await r.Eval(Next(one))).S();
            That(new[]{one,two,other}.Distinct().Count()==3,"Call IDs collided");
            await p.Wait(Page.State(graph,Arg(two))+"?.bindingForm.options.some(o=>o.sourceCell==="+J(scope+"/"+one)+")");
            await BindingDraft(p,graph,Arg(two),new{constant=18});
            await RejectSubmit(p,graph,Arg(two),new{node=other},store,"Invalid field value");
            await RejectSubmit(p,graph,Arg(two),new{constant="wrong"},store,"Invalid field value");
            await p.Button(graph,Arg(two),"초안 취소");
            string pin=row+".card.querySelector("+J("[data-cell-id='"+scope+"/"+one+"'] [data-output-pin=return]")+")";
            string Target(string id)=>"document.querySelector("+J("#window-popup [data-binding-field='"+Arg(id)+"']")+")";
            await p.PointerClick(pin);await p.Wait(Target(two)+"!==null&&"+Target(other)+"===null&&"+Target(one)+"===null");
            await p.PointerClick(Target(two));await p.Wait(Page.State(graph,Arg(two))+".dirty");
            await p.Button(graph,Arg(two));await r.Confirm(graph,Arg(two),new{node=one});
            await q.Confirm(graph,Arg(two),new{node=one});
            string presence="cell:presence:"+scope;
            await BindingDraft(q,graph,Arg(other),new{constant=91});
            await p.Input(graph,presence,"false");
            await Rebut(p,q,graph,presence,graph,presence,store,"복합 셀 삭제 저장");
            await q.Wait(Page.State(graph,Arg(other))+".dirty&&"+Page.State(graph,Arg(other))+".input.value==='91'");
            await q.Button(graph,Arg(other),"초안 취소");
            await p.Button(graph,presence,"초안 취소");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool selected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string output=receipt["stdout"].S().ReplaceLineEndings("\n");
                var lines=output.Split('\n').Where(s=>s.StartsWith("card=")||s.StartsWith("taken-")).ToArray();
                That(lines.SequenceEqual(selected?["taken-true","card=4","card=6"]:new[]{"taken-false","card=90"}),"Unexpected branch or call order: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,Arg(two),new{node=one});
            await p.Wait(Next("yes")+"==="+J(one)+"&&"+Next(one)+"==="+J(two)+"&&"+Next("no")+"==="+J(other));
            string presence="cell:presence:"+scope;
            await Toggle(p,graph,presence,false);await p.Confirm(graph,presence,false);
            await p.Wait("!"+root+".nodes.some(n=>n.id==="+J(scope)+")");
            await Toggle(p,graph,presence,true);await p.Confirm(graph,presence,true);
            // The receipt for the presence target may precede its graph projection.
            await p.Wait(root+".nodes.some(n=>n.id==="+J(scope)+")&&"+Next("yes")+"==="+J(one)+"&&"+Next(one)+"==="+J(two)+"&&"+Next("no")+"==="+J(other));
            await p.Confirm(graph,Arg(two),new{node=one});
            That(Frames(store).Count==7,"Group removal and Undo each require one revision");
            await p.Save(graph,"node:"+scope+"/condition","return false;","return false;");
        }
        await Run(false);Same(source+"-offline",original);
        pass("v923 native branch call cards, scoped search and cancellation, hidden local draft, disjoint peer and descendant rebuttal, typed output chain and sibling refusal, stable replay, grouped Undo and both Build/Run paths");
    }
}
