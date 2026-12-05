using static Check;

sealed partial class Scenarios
{
    public async Task NativeBranch()
    {
        string source=Path.Combine(tools.Root,"native-branch"),store=source+"-store",graph=Id("FirstBody"),caller=Id("StartBody"),slot="insert:after:exit:return";
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);string node="";
        string Branch(string port)=>"windows.get("+J(graph)+").card.querySelector("+J("[data-branch-scope='"+node+"'] [data-branch-port='"+port+"']")+")";
        string BranchPane(string port)=>"windows.get("+J(graph)+").card.querySelector("+J("[data-branch-scope='"+node+"'] [data-branch-panel='"+port+"']")+")";
        string yes=LogBody("branch-yes"),no=LogBody("branch-no"),yesEdited=LogBody("branch-yes-edited"),noEdited=LogBody("branch-no-edited");
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(graph);await page.Open(caller);}
            await Monitor(p);await Monitor(q);
            string form=Page.Field(graph,slot);
            await p.Fill(form+".querySelector('[data-part=\"insert-kind\"]')","branch");
            await p.Fill(form+".querySelector('[data-part=\"compound-first\"]')","return true;");
            await p.Fill(form+".querySelector('[data-part=\"compound-second\"]')",yes);
            await p.Fill(form+".querySelector('[data-part=\"branch-false\"]')",no);
            await p.Button(graph,slot);await r.Confirm(graph,slot,new{kind="branch",children=new[]{"return true;",yes,no}});
            await r.Wait(Page.State(graph,"group")+".saved.graph.nodes.some(n=>n.graph?.entry==='condition')");
            node=(await r.Eval(Page.State(graph,"group")+".saved.graph.nodes.find(n=>n.graph?.entry==='condition').id")).S();
            await r.Confirm(graph,"node:"+node+"/condition","return true;");
            string root="windows.get("+J(graph)+").card";
            await r.Wait(root+".querySelector("+J("[data-cell-id='"+node+"/condition']")+")!==null");
            That((await r.Eval(Page.State(graph,"node:"+node+"/yes")+".section.closest('.blueprint-cell').dataset.cellId==="+J(node+"/yes")+
                "&&"+root+".querySelector("+J("[data-from='"+node+"/condition'][data-port=true][data-to='"+node+"/yes']")+")!==null"+
                "&&"+root+".querySelector("+J("[data-from='"+node+"/condition'][data-port=false][data-to='"+node+"/no']")+")!==null"))!.GetValue<bool>(),"Visual branch paths not bound to native child IDs/ports");
            await q.Wait(Branch("true")+"!==null&&"+Branch("true")+".getAttribute('aria-selected')==='true'");
            int beforeTabs=Frames(store).Count;
            await q.Input(graph,"node:"+node+"/yes",yesEdited);
            await q.Eval("window.heldBranchDraft="+Page.State(graph,"node:"+node+"/yes")+".input");
            await q.Click(Branch("false"));await q.Wait(BranchPane("true")+".hidden&&!"+BranchPane("false")+".hidden");
            await q.Wait(Branch("true")+".dataset.dirty==='true'");
            await q.Click("windows.get("+J(graph)+").blueprintUI.native");await q.Click("windows.get("+J(graph)+").blueprintUI.cells");
            await q.Wait(BranchPane("true")+".hidden&&!"+BranchPane("false")+".hidden");
            That((await q.Eval(Branch("false")+".textContent==='거짓 (false)'&&"+Branch("true")+".textContent==='참 (true)'&&"+
                Page.State(graph,"node:"+node+"/yes")+".input===heldBranchDraft&&heldBranchDraft.value==="+J(yesEdited)))!.GetValue<bool>()&&Frames(store).Count==beforeTabs,
                "Branch tab changed authority or discarded hidden draft");
            await q.Click(Branch("true"));await q.Wait("!"+BranchPane("true")+".hidden");
            var pins=await q.Eval("(()=>{const cell=windows.get("+J(graph)+").card.querySelector("+J("[data-cell-id='"+node+"/condition']")+");const a=cell.querySelector('.blueprint-inputs').getBoundingClientRect(),b=cell.querySelector('.blueprint-outputs').getBoundingClientRect();return a.left<b.left&&cell.querySelector('.blueprint-outputs').textContent.includes('bool')})()");
            That(pins!.GetValue<bool>(),"Condition typed input/output hierarchy differs");
            await q.Save(graph,"node:"+node+"/yes",yesEdited,yesEdited);await r.Confirm(graph,"node:"+node+"/yes",yesEdited);
            string entry="Console.WriteLine(\"first=\"+calls.First.Invoke()); return 0;";
            await p.Save(caller,"body:common",entry,entry);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        async Task VerifyRun(int rev,string present,string absent)
        {
            var receipt=await Build(store,rev,digest,"portable");
            try
            {
                string output=receipt["stdout"].S();
                That((present.Length==0||output.Contains(present,StringComparison.Ordinal))&&!output.Contains(absent,StringComparison.Ordinal),"Native branch selection differs: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await VerifyRun(revision,"branch-yes-edited","branch-no");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await p.Save(graph,"node:"+node+"/condition","return false;","return false;");await r.Confirm(graph,"node:"+node+"/condition","return false;");
            await q.Wait(Branch("false")+"!==null");await q.Click(Branch("false"));
            await q.Save(graph,"node:"+node+"/no",noEdited,noEdited);await p.Confirm(graph,"node:"+node+"/no",noEdited);
            await q.Input(graph,"node:"+node+"/no",LogBody("uncertain draft"));
            string presence="cell:presence:"+node;
            await p.Input(graph,presence,"false");
            await Rebut(p,q,graph,presence,graph,presence,store,"복합 셀 삭제 저장");await q.Button(graph,"node:"+node+"/no","초안 취소");
            await p.Button(graph,presence,"복합 셀 삭제 저장");await r.Confirm(graph,presence,false);
            await r.Confirm(graph,"node:"+node+"/no",noEdited);
        }
        revision=Frames(store).Count;await VerifyRun(revision,"","branch-");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,"node:"+node+"/condition","return false;");
            await p.Confirm(graph,"node:"+node+"/yes",yesEdited);
            await p.Confirm(graph,"node:"+node+"/no",noEdited);
            await Toggle(p,graph,"cell:presence:"+node,true);await p.Confirm(graph,"cell:presence:"+node,true);
        }
        revision=Frames(store).Count;await VerifyRun(revision,"branch-no-edited","branch-yes");
        Same(source+"-offline",original);
        pass("native bool branch cell with exclusive true/false bodies, independent authored child Save, grouped removal/rebuttal/Undo and restart, actual exclusive execution and v821 condition tab/left-right typed pin projection");
    }
}
