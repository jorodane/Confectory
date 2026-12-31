using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ExplicitReturnMigration()
    {
        string source=Path.Combine(tools.Root,"explicit-return-migration"),store=source+"-store",entry=Id("StartBody"),
            feature=Id("Returnable"),body=Id("Returnable_Body"),first=Id("Firstcaller_Body"),second=Id("Secondcaller_Body");
        const string migration="$contract-reorder",output="$return-binding",slot="insert:result:exit:return",common="body:common",
            beforeBody="count = 38; flag = true; return n;",afterBody="count = 42; flag = false; return true;",
            prior="(int n, out int count, out bool flag) -> int",next="(int n, out int count, out bool flag) -> bool";
        const string firstRun="global::System.Console.WriteLine(calls.Firstcaller.Invoke(0)); return 0;",
            secondRun="global::System.Console.WriteLine(calls.Secondcaller.Invoke(0)); return 0;";
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        object[] parameters=[new{name="n",type="int"},new{name="count",type="int",mode="out"},new{name="flag",type="bool",mode="out"}];
        string Plan(string selected="count",bool incomplete=false,string? text=null)=>J(new{parameters,returns="bool",body=text??afterBody,
            outputs=new[]{first,second}.Take(incomplete?1:2).Select(id=>new{objectId=id,fieldId=output,output=selected}).ToArray()});
        string S(string id,string field)=>Page.State(id,field);
        string FindNode(string id)=>S(id,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+")";
        string firstNode="",secondNode="";
        async Task Open(Page p){foreach(string id in new[]{feature,body,first,second,entry})await p.Open(id);}
        async Task BuildRun(string expected)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");
            try{That(built["stdout"].S().Trim()==expected,"Explicit return correspondence executed a different result: "+built["stdout"].S());}
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(entry);
            string form=Page.Field(entry,"function:new");
            await p.Fill(form+".querySelector('[data-part=function-kind]')","unbound");
            await TypedFunction(p,entry,"Returnable",[("n","int"),("count","int"),("flag","bool")],"int",beforeBody);
            await p.Fill(form+".querySelector('[data-parameter-mode=\"1\"]')","out");
            await p.Fill(form+".querySelector('[data-parameter-mode=\"2\"]')","out");
            await p.Button(entry,"function:new");await r.Wait(Listed(feature));await FormFunctionReady(p,entry);
            foreach(string name in new[]{"Firstcaller","Secondcaller"})
            {
                await DraftFunction(p,entry,name,"return 0;",blueprint:true);await p.Button(entry,"function:new");
                await r.Wait(Listed(Id(name+"_Body")));await FormFunctionReady(p,entry);
            }
            foreach(var page in new[]{p,q,r})await Open(page);
            await p.Confirm(feature,"$contract",prior);await p.Confirm(body,common,beforeBody);
            foreach(var (id,n) in new[]{(first,7),(second,9)})
            {
                var call=await CallDraft(p,id,slot,feature,new(){{"n",new{constant=n}}});call["signature"]=prior;
                await p.Button(id,slot);await p.Confirm(id,slot,call);await p.Wait(FindNode(id)+"!==undefined");
                string node=(await p.Eval(FindNode(id)+".id")).S();
                if(id==first)firstNode=node;else secondNode=node;
                await p.Wait(S(id,output)+".bindingForm?.options.some(o=>o.key==="+J("node:"+node)+")");
                await BindingSave(p,id,output,new{node});await r.Confirm(id,output,new{node});
            }
            await p.Save(entry,common,firstRun,firstRun);
            await p.Wait(S(feature,migration)+".canWrite&&"+S(feature,migration)+".saved.returnConsumers?.length===2");
            That((await p.Eval(S(feature,migration)+".saved.returnConsumers.every(row=>row.outputs.length===1&&row.outputs[0]==='count'&&row.type==='int')"))!.GetValue<bool>(),
                "Explicit compatible native output choices differ");
            await r.Wait(S(feature,migration)+".canWrite===false");
            Same(source,original);
        }
        await BuildRun("7");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await Open(page);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Input(feature,migration,Plan());await BindingDraft(q,second,output,new{constant=99});await q.Close(second);await q.Close(feature);
            int before=Frames(store).Count;await p.Button(feature,migration);
            try{await q.Wait("documents.get("+J(second)+").fields.get("+J(output)+").incoming?.needsDecision===true");}
            catch(TimeoutException error){throw new TimeoutException("Return proposal: "+(await p.Eval(S(feature,migration)+".state.textContent")).S()+
                " / affected: "+(await q.Eval("JSON.stringify(notices.filter(n=>n.kind==='proposal').map(n=>n.affected))")).S(),error);}
            await q.Open(second);await q.Button(second,output,"반박");await p.Wait(S(feature,migration)+".dirty&&!"+S(feature,migration)+".pending");
            That(Frames(store).Count==before&&(await q.Eval(S(second,output)+".dirty"))!.GetValue<bool>(),"Closed consumer rebuttal committed or lost a draft");
            await q.Button(second,output,"초안 취소");
            const string invalid="Invalid native return migration: provide an exact typed replacement body and one explicit compatible existing out for each current return consumer";
            await RejectSubmit(p,feature,migration,Plan("flag"),store,invalid);
            await RejectSubmit(p,feature,migration,Plan(incomplete:true),store,invalid);
            await RejectSubmit(p,feature,migration,Plan(text:beforeBody),store,invalid);
            await p.Eval("(()=>{const f=window.fetch;window.nativeReturnReceipt=null;window.fetch=async(path,options)=>{const reply=await f(path,options);if(path==='/api/submit'){window.nativeReturnReceipt={status:reply.status,body:await reply.clone().json().catch(()=>({}))};window.fetch=f}return reply}})()");
            await p.Button(feature,migration);await p.Wait("window.nativeReturnReceipt!==null");
            var response=await p.Eval("window.nativeReturnReceipt");
            That(response?["status"]?.I()==200,"Explicit return receipt refused: "+response);
            await p.Confirm(feature,"$contract",next);await p.Confirm(body,common,afterBody);
            await r.Confirm(first,output,new{node=firstNode,output="count"});await r.Confirm(second,output,new{node=secondNode,output="count"});
            await r.Wait(FindNode(first)+".signature.return==='bool'&&"+FindNode(second)+".signature.return==='bool'");
            var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(Frames(store).Count==before+1&&changes.Count==7&&changes.Count(c=>c!["Target"]!["FieldId"].S()==output)==2,
                "Return contract, explicit text and both consumer mappings did not share one exact frame");
            await ProposeRefusal(p,feature,migration,0,409,"stale_revision");
            await TargetOnly(p);
            That((await q.Eval("notices.some(n=>n.kind==='proposal'&&n.affected?.some(t=>t.id==="+J(second)+"&&t.field==="+J(output)+"))&&"+
                "notices.filter(n=>n.kind==='proposal').every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','affected'].includes(k))&&(n.affected??[]).every(t=>Object.keys(t).sort().join(',')==='field,id,version'))&&"+
                "recorded.every(r=>r.path!=='/api/submit'&&r.path!=='/api/propose')"))!.GetValue<bool>(),
                "Explicit consumer notice leaked values or missing target; peer must only vote");
            await p.Wait(S(first,output)+".bindingForm.options.every(o=>o.key!=="+J("node:"+firstNode)+")");
            await p.Wait(S(second,output)+".bindingForm.options.some(o=>o.key==="+J("node:"+secondNode+":count")+")");
            if(server.Trace is {} trace)
            {
                string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!activity.Contains("execve(",StringComparison.Ordinal)&&!activity.Contains("csc.dll",StringComparison.Ordinal)&&!activity.Contains(source+"/",StringComparison.Ordinal),"Return migration compiled or read original");
            }
        }
        await BuildRun("42");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            await p.Confirm(feature,"$contract",next);await p.Confirm(first,output,new{node=firstNode,output="count"});await p.Confirm(second,output,new{node=secondNode,output="count"});
            await p.Save(entry,common,secondRun,secondRun);
        }
        await BuildRun("42");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            int before=Frames(store).Count;
            await p.Button(feature,migration,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",prior);
            await p.Confirm(body,common,beforeBody);await p.Confirm(first,output,new{node=firstNode});await p.Confirm(second,output,new{node=secondNode});
            await p.Confirm(entry,common,secondRun);
            That(Frames(store).Count==before+1&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==7,"Return inverse was not atomic");
        }
        await BuildRun("9");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await Open(p);
            await p.Button(feature,migration,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",next);
            await p.Confirm(second,output,new{node=secondNode,output="count"});
            await BindingSave(p,second,output,new{constant=17});
            int before=Frames(store).Count;
            await p.Button(feature,migration,"값 그룹 Undo 저장");
            await p.Wait(S(feature,migration)+".dirty&&!"+S(feature,migration)+".pending");
            That(Frames(store).Count==before,"Stale inverse overwrote a later consumer binding");
            await p.Confirm(feature,"$contract",next);await p.Confirm(second,output,new{constant=17});
        }
        await BuildRun("17");Same(source+"-offline",original);
        pass("native explicit int-to-bool return replacement with unchanged out contracts and two exact existing consumer correspondences, body text, target-only closed draft rebuttal, missing/wrong mapping and body refusal, one confirmed frame, restart, independent caller edit, grouped inverse/redo, stale inverse refusal and real Build/Run");
    }
}
