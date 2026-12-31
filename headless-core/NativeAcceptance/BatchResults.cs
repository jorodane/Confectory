using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task BatchResults(NativeMcpClient client,Page page,string scopeId,string store,Func<string,bool,Task> review,
        string actionId,string requestId,JsonArray actions,string task,Func<Task<string>> job,string draft,NativeMcpClient observer,bool changeSource)
    {
        const string projectId="shared",m="editors.get('shared')";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        Task<JsonNode> Send(object action,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},error);
        Task<JsonNode> Preview(object preview)=>client.Tool("workspace_changes",new{scopeId,projectId,actionId,preview});
        Task<JsonNode> Info(string key)=>client.Tool("workspace_changes",new{scopeId,projectId,task=key});
        var second=actions.Single(a=>a!["function"].S().EndsWith("::Triple"))!;
        var other=(await Send(new{operation="register",task,revision=second["revision"]!.I(),target=second["target"].S(),
            owner=second["owner"].S(),function=second["function"].S(),provider=second["provider"].S()}))["actionId"].S();
        That(other!=actionId,"Action identity collapsed");
        var widget=(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var states=widget["states"]!.AsArray().Where(x=>x!["independent"]?.GetValue<bool>()==true).ToArray();
        var one=states.Single(x=>x!["initial"].I()==0)!["id"].S();
        var two=states.Single(x=>x!["initial"].I()==10)!["id"].S();
        async Task<object> Pin(string id,string a,string r){
            var info=await client.Tool("workspace_inspect",new{scopeId,projectId,id});
            var state=info["resultState"]??throw new IOException("No result state "+info);
            string field=state["field"].S();
            var value=await client.Tool("workspace_read",new{scopeId,projectId,id,field});
            return new{actionId=a,requestId=r,source="$return",id,field,version=value["version"].I()};
        }
        async Task<JsonNode> Contract(string id,string a){
            var row=System.Text.Json.JsonSerializer.SerializeToNode(await Pin(id,a,""))!.AsObject();
            row.Remove("requestId");return row;
        }
        var inspect=new{operation="stageOutputs",actionId,bindings=new[]{await Contract(one,actionId),await Contract(two,other)}};
        var before=(await page.Eval(m+".jobs.length")).I();
        var plan=(await Preview(inspect))["impact"]!;
        That(plan["effect"].S()=="contracts_only"&&plan["actions"]!.AsArray().Count==2&&
             plan["actions"]![1]!["inputs"]![0]!["name"].S()=="n"&&plan["requires"]!.AsArray().Count==3&&
             !plan.ToJsonString().Contains("987654"),"Incomplete contract preview "+plan);
        await Send(inspect,true);
        await observer.Tool("workspace_changes",new{scopeId,projectId,actionId,preview=inspect},true);
        That((await page.Eval(m+".jobs.length")).I()==before,"Preflight started a job");
        Console.WriteLine("BATCH typed preflight before second invocation, no grant or job, other client denied");
        var call=(await Send(new{operation="invoke",actionId=other,inputs=new{n=4}}))["requestId"].S();
        string receipt="document.querySelector('#mcp-invocations [data-action-request=\""+call+"\"]')";
        await page.Wait(receipt);await page.Click(receipt+".querySelector('[data-accept=true]')");
        await job();await page.Wait(receipt+".textContent.includes('반환값 12')");
        var x=await Pin(one,actionId,requestId);var y=await Pin(two,other,call);
        object Batch(object last)=>new{operation="stageOutputs",actionId,bindings=new[]{x,last}};
        object Change(string key,JsonNode value){
            var pin=System.Text.Json.JsonSerializer.SerializeToNode(y)!;pin[key]=value;return pin;
        }
        foreach(var (pin,code) in new (object,string)[]{
            (x,"duplicate_destination"),(Change("source","other"),"result_type"),
            (Change("field","Type"),"result_destination"),(Change("version",0),"field_conflict"),
            (Change("requestId",requestId),"result_unavailable"),(Change("schema","foreign"),"result_destination")}){
            var bad=Batch(pin);
            That((await Preview(bad))["reason"].S()==code,"Wrong refusal "+code);
            await Send(bad,true);
        }
        var valid=Batch(y);
        var check=await Preview(valid);
        That(check["valid"]?.GetValue<bool>()==true&&check["impact"]!["calls"].I()==2&&
            !check.ToJsonString().Contains("987654")&&Frames(store).Count==3,"Preview mutated project "+check);
        var pending=(await Send(valid))["task"].S();
        await Send(valid,true);
        Console.WriteLine("BATCH bound Boost(4)=6 and Triple(4)=12, duplicate destination, source, permission, version, receipt, schema and replay refused");
        That((await observer.Tool("workspace_changes",new{scopeId,projectId,task=pending})).AsArray().Count==0,"Peer saw private proposal");
        if(changeSource){
            var repeat=(await Send(new{operation="invoke",actionId,inputs=new{amount=4}}))["requestId"].S();
            string tile="document.querySelector('[data-action-request=\""+repeat+"\"]')";
            await page.Wait(tile);await page.Click(tile+".querySelector('[data-accept=true]')");
            await job();await page.Wait(tile+".textContent.includes('반환값 6')");
            var reuse=new{operation="stageOutputs",actionId,bindings=new[]{await Pin(one,actionId,repeat),await Pin(two,actionId,repeat)}};
            var sibling=(await Send(reuse))["task"].S();
            await page.Click(Inside(draft+".save"));await page.Wait(m+".info.revision===4");
            var stale=(await Info(pending))[0]!["review"]!;
            That(stale["resultBlocker"].S()=="result_contract"&&!stale["current"]!.GetValue<bool>()&&
                (await Info(sibling))[0]!["review"]!["current"]!.GetValue<bool>(),"Provider changed but dependency scope was lost "+stale);
            await review(pending,false);
            That((await page.Eval(UI("worker-approve")+".disabled"))!.GetValue<bool>(),"Stale provider allowed");
            await page.Eval(Inside(Page.OpenAction(two)));
            var state=Page.State(two,"Initial");
            await page.Wait(Inside(state+"?.saved.value===10"));await page.Fill(Inside(state+".input"),"17");
            await page.Click(Inside(state+".save"));await page.Wait(m+".info.revision===5");
            var overlap=(await Info(sibling))[0]!["review"]!;
            That(overlap["resultBlocker"].S()=="field_conflict"&&!overlap["current"]!.GetValue<bool>()&&
                Frames(store).Count==5&&Frames(store).Skip(3).All(f=>f.Commit["WorkerOrigin"]==null),"Wrong overlap blocker");
            Console.WriteLine("BATCH changed provider blocked dependent pair only; unrelated result blocked later on same Initial; no partial commits");
            return;
        }
        var label=widget["controls"]![0]!["id"].S();
        await page.Eval(Inside(Page.OpenAction(label)));
        string caption=Page.State(label,"Text");
        await page.Wait(Inside(caption+"?.saved!=null"));await page.Fill(Inside(caption+".input"),"직접 변경");
        await page.Click(Inside(caption+".save"));await page.Wait(m+".info.revision===4");
        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"User Save reviewed");
        var merged=(await Info(pending))[0]!["review"]!;
        That(merged["current"]!.GetValue<bool>()&&merged["atomic"]!.GetValue<bool>(),"Unrelated edit invalidated proposal "+merged);
        await review(pending,false);
        string display=(await page.Eval(UI("worker-group-review")+".textContent")).S();
        That(display.Contains(one)&&display.Contains(two)&&display.Contains("Boost")&&display.Contains("Triple")&&!display.Contains("987654"),"Incomplete owner review "+display);
        await page.Eval(Inside(Page.OpenAction(two)));
        string b=Page.State(two,"Initial");
        await page.Wait(Inside(b+"?.saved.value===10"));await page.Fill(Inside(b+".input"),"77");
        await page.Click(UI("worker-approve"));await page.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
        That(Frames(store).Count==4,"Partial commit");
        await page.Click(Inside(b+".reset"));await page.Click(UI("worker-approve"));
        await page.Wait(m+".info.revision===5||"+UI("worker-review-status")+".textContent.includes('거부')");
        var frame=Frames(store).Last().Commit;
        That(frame["Changes"]!.AsArray().Count==2&&frame["WorkerOrigin"]!["Task"].S()==pending&&
            (await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Bundle altered another draft");
        That((await Info(pending))[0]!["review"]!["confirmedRevision"].I()==5,"Missing receipt");
        Console.WriteLine("BATCH unrelated owner Save r4 retained, second destination draft blocked both; reviewed exact results r5, source draft unchanged");
    }
}
