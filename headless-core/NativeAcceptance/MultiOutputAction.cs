using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    string? multiTask,packTask;
    const string GraphViewId="Blank.Panel::Distribution";
    static async Task GraphViewContract(NativeMcpClient client,string scopeId,string target)
    {
        var state=await client.Tool("workspace_inspect",new{scopeId,projectId="shared",id=GraphViewId});
        var view=state["projectView"]!;
        That(view["target"].S()=="Blank.Panel::Example"&&view["renderer"].S()=="element-view-card"&&
            view["binding"] is {} binding&&binding["function"].S()==MultiId&&binding["target"].S()==target&&
            binding["resultSource"].S()=="bonus"&&binding["output"].S()=="Count"&&
            binding["inputs"]!.AsArray().Single(x=>x!["name"].S()=="n")!["field"].S()=="Count"&&
            !view.ToJsonString().Contains("18427"),"Lost graph contract "+view);
    }

    async Task GraphViewPeer(Page page,NativeMcpClient author,string instances,string scopeId,string actionId,
        string target,Func<Task> execute)
    {
        const string projectId="shared",example="Blank.Panel::Example";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var peer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
        await peer.Initialize();var engines=await peer.Tool("confectory_instances",new{});
        await peer.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await GraphViewContract(peer,scopeId,target);
        Task<JsonNode> Stage(NativeMcpClient c,object action,bool error=false)=>c.Tool("workspace_stage",new{scopeId,projectId,action},error);
        async Task<JsonArray> Find()=>(await peer.Tool("workspace_changes",new{scopeId,projectId,example,query="Distribute"}))["workshop"]!.AsArray();
        var offer=new{operation="requestWorkshop",actionId,projectView=GraphViewId};
        await Stage(peer,offer,true);
        await Stage(author,offer);
        await page.Wait(Q("[data-workshop-approve]"));
        That((await Find()).Count==0,"Unapproved command leaked");
        await page.Fill(Q("[data-audience]"),"helpers");
        await page.PointerClick(Q("[data-workshop-approve]"));
        await page.Wait(Q("[data-workshop-withdraw]"));
        var registration=(await Find()).Single()!["registration"]!;
        var copy=await Stage(peer,registration);
        var key=new{scopeId,projectId,actionId=copy["actionId"].S(),viewId=copy["viewId"].S(),example};
        await author.Tool("workspace_changes",key,true);
        var invoke=(await peer.Tool("workspace_changes",key))["action"]!;
        invoke["inputs"]!["delta"]=-5;
        var requestId=(await Stage(peer,invoke))["requestId"].S();
        string accept=Q("[data-action-request='"+requestId+"'] [data-accept=true]");
        await page.Wait(accept);await page.PointerClick(accept);await execute();
        var receipt=await peer.Tool("workspace_changes",new{scopeId,projectId,key.actionId,requestId});
        That(receipt["value"].I()==5&&receipt["outputs"]!["bonus"].I()==9&&receipt["outputs"]!["active"]!.GetValue<bool>(),
            "Incorrect graph results");
        await page.PointerClick(Q("[data-workshop-withdraw]"));await page.Wait("!"+Q("[data-workshop-withdraw]"));
        await Stage(peer,invoke,true);await Stage(peer,registration,true);
        Console.WriteLine("GRAPH VIEW reload and second helper confirmed Count=2, results 5/9/true, withdrawal rejected replay");
    }
    async Task<string> MultiOutputAction(Page page,NativeMcpClient client,string scopeId,string target,Func<bool,Task> execute,bool restore,bool pack)
    {
        const string projectId="shared",m="editors.get('shared')",example="Blank.Panel::Example";
        string Q(string sel)=>"document.querySelector("+J(sel)+")";
        string Shelf(string key)=>Q("[data-shelf="+key+"]");
        string Inner(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        Task<JsonNode> Send(object action,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},error);
        async Task Helper(){
            if((await page.Eval(m+".mcpOpen"))!.GetValue<bool>())await page.Click(Q("#mcp-toggle"));
            await page.Click(Q("#helper-toggle"));await page.Click(Q("#helper-start"));
            await page.Wait(m+".helperState?.state==='ready'&&"+m+".helperState.pending===null&&"+m+".helperSelected==='chief'",120);
        }
        int revision=pack?23:restore?32:31;
        string actionId;
        Task<JsonNode> Inspect(string action)=>client.Tool("workspace_changes",new{scopeId,projectId,actionId=action});
        async Task<JsonNode> CheckPlan(string id,object preview,bool valid=true){
            var answer=await client.Tool("workspace_changes",new{scopeId,projectId,actionId=id,preview});
            That(answer["valid"]!.GetValue<bool>()==valid&&!answer["staged"]!.GetValue<bool>()&&
                !answer["executed"]!.GetValue<bool>()&&!answer["granted"]!.GetValue<bool>()&&
                (valid||answer["next"].S().Length>0),"Preview issue: "+answer);
            return answer;
        }
        if(restore)
        {
            var pairCode=(await Send(new{operation="requestPair"}))["pairCode"].S();
            await Helper();
            await page.Click(Shelf("open"));await page.Wait(Shelf("pick")+"?.options.length===2");
            await page.Fill(Shelf("pick"),(await page.Eval(Shelf("pick")+".options[1].value")).S());
            await page.Fill(Shelf("code"),pairCode);await page.Click(Shelf("restore"));await page.Click(Shelf("confirm"));
            await page.Wait(Q("[data-chat-field=n]"));
            var tool=(await client.Tool("workspace_changes",new{scopeId,projectId,pairCode}))["tools"]!.AsArray().Single()!;
            actionId=tool["actionId"].S();
            var info=await Inspect(actionId);
            That(info["chat"]!["snapshot"]==null&&info["chat"]!["panel"]!["resultSource"].S()=="active"&&
                info["views"]!.AsArray().Single()!["resultSource"].S()=="bonus","Restored private values or wrong pins");
            Console.WriteLine("MULTI ACTION fresh grant + build + pair, no private values, exact saved pins");
        }
        else
        {
            var task=(pack?packTask:multiTask)!;
            JsonNode data;
            if(pack){
                var option=(await client.Tool("workspace_changes",new{scopeId,projectId,task}))[0]!["actionOptions"]!.AsArray().Single()!;
                var signature=option["signature"].S();
                const string owner="Blank.Panel::Widget__Board__Left",provider="Test.Numeric::Divide";
                That(option["owner"].S()==owner&&option["function"].S()==SplitId&&option["provider"].S()==provider&&
                    option["packBody"].S()==target&&option["packVersion"].S()=="1"&&option["revision"].I()==revision,"Wrong pack contract");
                object Register(string version="1",string? sig=null,string source=provider,string button=owner,int rev=23,string platform="linux")=>
                    new{operation="register",task,revision=rev,target=platform,owner=button,function=SplitId,provider=source,packVersion=version,signature=sig??signature};
                await Send(Register("2"),true);await Send(Register(sig: "int"),true);
                await Send(Register(source:"Test.Numeric::Compute"),true);await Send(Register(button:"Blank.Panel::Widget__More__Left"),true);
                await Send(Register(rev:22),true);await Send(Register(platform:"windows"),true);
                await Send(new{operation="register",task,revision,target,owner,function=SplitId,provider},true);
                data=await Send(Register());
                That((await Send(Register()))["actionId"].S()==data["actionId"].S(),"Duplicate pack grant");
                Console.WriteLine("PACK ACTION Split v1 Test.Numeric::Divide linux, stale signature/version/provider/button/revision/target refused");
            }else data=await Send(new{operation="register",task,revision,target,owner=MultiId,function=MultiId,provider=MultiId+"_Body"});
            actionId=data["actionId"].S();
            var spec=(await Inspect(actionId))["spec"]!;
            That(spec["inputs"]!.AsArray().Count==2&&spec["outputs"]!.AsArray().Count==2&&
                spec["outputsSchema"]!["properties"]!["active"]!["type"].S()=="boolean","Action pin schema");
            await Send(new{operation="invoke",actionId,inputs=new{n=2,delta=true}},true);
            await Send(new{operation="invoke",actionId,inputs=new{n=2,delta=-5,active=true}},true);
            await Send(new{operation="invoke",actionId,inputs=new{n=2}},true);
            var before=(await page.Eval(m+".jobs.length")).I();
            await CheckPlan(actionId,new{operation="invoke",actionId,inputs=new{n=2,delta=true}},false);
            var callPlan=await CheckPlan(actionId,new{operation="invoke",actionId,inputs=new{n=2,delta=-5}});
            That(callPlan["impact"]!["requires"]!.AsArray().Count==2&&
                (await page.Eval(m+".jobs.length")).I()==before,"Preview invoked function");
            async Task<JsonNode> Run(int n){
                var requestId=(await Send(new{operation="invoke",actionId,inputs=new{n,delta=-5}}))["requestId"].S();
                string item=Q("[data-action-request='"+requestId+"'] [data-accept=true]");
                await page.Wait(item);await page.Click(item);await execute(n==8);
                return await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId});
            }
            var ok=await Run(2);
            That(ok["value"].I()==(pack?-3:5)&&ok["outputs"]!["bonus"].I()==9&&ok["outputs"]!["active"]!.GetValue<bool>(),"Wrong named results");
            var bad=await Run(8);
            That(bad["status"].S()=="failed"&&bad["outputs"]==null&&bad["value"]==null,"Partial output on failure");
            Console.WriteLine("MULTI ACTION (2,-5) -> "+(pack?-3:5)+", bonus 9, active true; (8,-5) failed with no results");
            var descriptor=await client.Descriptor("workspace_changes");
            That(descriptor.ToJsonString().Contains("example"),"No view discovery in granted descriptor");
            var unavailable=await client.Tool("workspace_changes",new{scopeId,projectId,actionId,example="Blank.Panel::ExampleSchema"},true);
            That(unavailable["code"].S()=="direct_view_unavailable","No actionable object guidance");
            var query=new{scopeId,projectId,actionId,example};
            var plan=(await client.Tool("workspace_changes",query))["bindings"]!;
            var typed=plan["fieldsByType"]!;
            var count=typed["int"]!.AsArray().Single(k=>k.S()=="Count").S();
            var schemaId=plan["schema"].S();
            var pins=plan["inputs"]!.AsArray();
            var results=plan["results"]!.AsArray();
            string Source(string name,string type)=>results.Single(k=>k!["source"].S()==name&&k["type"].S()==type)!["source"].S();
            string extraResult=Source("bonus","int"),statusResult=Source("active","bool"),primary=Source("$return","int");
            That(typed["bool"]!.AsArray().Single().S()=="Enabled"&&pins.Count==2&&plan["reason"]==null&&
                pins.All(pin=>pin!["type"].S()=="int"&&pin["chat"]!["kind"].S()=="integer"),"Mismatched input choices");
            var controls=pins.Select(pin=>pin!["editor"]!.DeepClone()).ToArray();
            controls.Single(c=>c["name"].S()=="n")["field"]=count;
            var chats=pins.Select(pin=>pin!["chat"]!.DeepClone()).ToArray();
            JsonObject View(string? resultSource,string? previous=null){
                var v=System.Text.Json.JsonSerializer.SerializeToNode(new{operation="registerView",actionId,example,schema=schemaId,
                    title=previous==null?"초기 검사":"출력 검사",layout="element-view-card",button="계산",output=count,resultSource,controls})!.AsObject();
                if(previous!=null)v["replaceViewId"]=previous;
                return v;
            }
            await Send(View(null),true);await Send(View(statusResult),true);
            await CheckPlan(actionId,View(statusResult),false);
            var create=await CheckPlan(actionId,View(primary));
            That(create["impact"]!["requires"]!.AsArray().Count==0&&
                (await Inspect(actionId))["views"]!.AsArray().Count==0,"Preview installed a view");
            var old=(await Send(View(primary)))["viewId"].S();
            var once=new{operation="requestChat",actionId,title="검사 한 번",button="확인",result="판정",resultSource=statusResult,controls=chats};
            var planOnce=await CheckPlan(actionId,once);
            That(planOnce["impact"]!["requires"]!.AsArray().Single().S()=="owner_install_exact_panel"&&
                (await Inspect(actionId))["chatRequest"]==null,"Preview sent a permission request");
            var sent=await Send(once);
            That(!sent["granted"]!.GetValue<bool>()&&(await Inspect(actionId))["chat"]==null,"Self-grant");
            await Send(once,true);
            await Helper();
            await page.Wait(Q("[data-panel-impact]")+"?.textContent.includes('active (bool)')");
            var instance=(await page.Eval(m+".chatTool.instance")).S();
            var digest=(await page.Eval(m+".chatTool.actions.find(a=>a.actionId==="+J(actionId)+").request.digest")).S();
            async Task RejectDecision(string proof){
                string post=J(new{id=projectId,actor="chief",operation="approve-panel",instance,actionId,digest=proof});
                That((await page.Eval("request('/home/mcp/chat',"+post+").then(()=>200,e=>e.status)")).I()==409,"Wrong panel approved");
            }
            await RejectDecision("expired");
            await page.Click(Q("[data-chat-command=approve-panel]"));await page.Wait(m+".chatTool?.chat?.fixedPanel===true");
            await RejectDecision(digest);
            var fixedChat=(await Inspect(actionId))["chat"]!;
            var mutate=new{operation="removeChat",actionId,binding=fixedChat["binding"].S(),version=fixedChat["version"].I()};
            That((await CheckPlan(actionId,mutate,false))["reason"].S()=="panel_locked","Fixed panel editable");
            await Send(mutate,true);
            await page.Fill(Q("[data-chat-field=n]"),"0");await page.Fill(Q("[data-chat-field=delta]"),"-5");
            await page.Click(Q("[data-chat-command=publish]"));await page.Wait(m+".chatTool.chat.snapshot?.inputs.n===0");
            That((await Inspect(actionId))["chat"]!["snapshot"]!["inputs"]!["delta"].I()==-5&&
                (await page.Eval(m+".jobs.length")).I()==before+2,"Publish ran an extra operation");
            await page.Click(Q("[data-chat-command=revoke]"));await page.Wait(Q("[data-chat-command=bind]")+"!==null");
            That((await Inspect(actionId))["chat"]==null,"Revoke retained snapshot");
            Console.WriteLine("IMPACT zero writes, exact owner panel only, invalid digest and replay refused, fixed declaration locked, explicit publish, revoke");
            await page.Click(Q("[data-chat-command=bind]"));await page.Wait(m+".chatTool?.chat?.actor==='chief'");
            string binding=(await Inspect(actionId))["chat"]!["binding"].S();
            object Chat(string? resultSource,int version=0)=>new{operation="setChat",actionId,binding,version,
                title=version==0?"계산":"판정 검사",button="확인",result="판정",resultSource,controls=chats};
            await Send(Chat(null),true);await Send(Chat("Active"),true);await Send(Chat(primary));
            await page.Wait(Q("[data-chat-field=n]"));
            await page.Click(Shelf("open"));await page.Fill(Shelf("name"),"두 출력");await page.Fill(Shelf("editor"),old);
            await page.Click(Shelf("store"));await page.Click(Shelf("confirm"));await page.Wait(Shelf("pick")+"?.options.length===2");
            var toolId=(await page.Eval(Shelf("pick")+".options[1].value")).S();
            await page.Fill(Q("[data-chat-field=n]"),"18427");
            await Send(View(statusResult,old),true);
            That((await Inspect(actionId))["views"]!.AsArray().Single()!["viewId"].S()==old,"Invalid edit removed current view");
            object Link(string source,string field)=>new{operation="rebindView",actionId,viewId=old,links=new[]{new{port="$result",source,field}}};
            await Send(Link("Bonus",count),true);
            await Send(Link(statusResult,count),true);
            var named=await CheckPlan(actionId,Link(statusResult,"Enabled"));
            That(named["impact"]!["resultType"].S()=="bool","Did not check named result contract");
            var temporary=await Send(Link(statusResult,"Enabled"));
            That(temporary["resultSource"].S()==statusResult&&temporary["output"].S()=="Enabled","Named bool handoff");
            old=temporary["viewId"].S();
            old=(await Send(Link(primary,count)))["viewId"].S();
            Console.WriteLine("RELINK named active bool → Enabled, explicit primary → Count; wrong spelling/type rejected");
            var impact=(await CheckPlan(actionId,View(extraResult,old)))["impact"]!;
            That(impact["previous"]!["resultSource"].S()==primary&&impact["proposed"]!["resultSource"].S()==extraResult&&
                !impact["chatChanged"]!.GetValue<bool>()&&!impact.ToJsonString().Contains("18427"),"Incorrect replacement impact");
            var viewId=(await Send(Link(extraResult,count)))["viewId"].S();
            var stale=await Send(View(primary,old),true);
            That(viewId!=old&&stale["code"].S()=="view_changed_or_busy"&&
                (await Inspect(actionId))["views"]!.AsArray().Single()!["viewId"].S()==viewId,"Stale replace");
            await CheckPlan(actionId,View(primary,old),false);
            var chatImpact=(await CheckPlan(actionId,Chat(statusResult,1)))["impact"]!;
            That(chatImpact["previous"]!["resultSource"].S()==primary&&chatImpact["proposed"]!["resultSource"].S()==statusResult&&
                (await Inspect(actionId))["chat"]!["version"].I()==1,"Chat preview changed the binding");
            await Send(Chat(statusResult,1));await Send(Chat(primary,1),true);
            await page.Wait(Q("#chat-tool")+".textContent.includes('판정 검사')&&"+Q("[data-chat-field=n]")+".value==='18427'");
            That(!(await Inspect(actionId)).ToJsonString().Contains("18427")&&
                JsonNode.DeepEquals((await client.Tool("workspace_changes",query))["bindings"],plan),"Private data in discovery");
            await page.Click(Shelf("open"));await page.Wait(Shelf("pick")+"?.options.length===2");
            await page.Fill(Shelf("pick"),toolId);await page.Fill(Shelf("editor"),viewId);
            await page.Click(Shelf("replace"));await page.Click(Shelf("cancel"));
            await page.Click(Shelf("replace"));await page.Click(Shelf("confirm"));
            await page.Wait(Q("#tool-library")+".textContent.includes('교체 완료')");
            That((await page.Eval(Shelf("pick")+".options[1].value")).S()==toolId&&
                (await page.Eval(m+".info.revision")).I()==revision,"Unexpected tool or project revision");
            Console.WriteLine("VIEWS live typed discovery, invalid object and wrong source refused, compose, update, stale ids, local unpublished input, owner cancel then replace same shelf ID");
            return actionId;
        }
        await page.Fill(Q("[data-chat-field=n]"),"5");await page.Fill(Q("[data-chat-field=delta]"),"-5");
        await page.Click(Q("[data-chat-command=invoke]"));await execute(false);
        await page.Wait(Q("[data-chat-result]")+"?.textContent.includes('[active] false')");
        var invocation=(await Inspect(actionId))["chat"]!["snapshot"]!["invocation"]!;
        That(invocation["outputs"]==null&&!invocation["value"]!.GetValue<bool>()&&invocation["returnType"].S()=="bool","Unselected chat values");
        await page.Click(Q("#helper-panel-close"));await page.Click(Q("#mcp-toggle"));
        await page.Wait(Q("[data-helper-mapping]")+"?.textContent.includes('bonus (int) → Count')");
        await page.Fill(Q("[data-helper-view]"),example);await page.Click(Q("[data-open-helper]"));
        string obj=Q("[data-helper-object='"+example+"']");
        await page.Wait(Inner(obj+"!=null"));
        await page.Fill(Inner(obj+".querySelector('[data-helper-input=delta]')"),"-5");
        await page.Click(Inner(obj+".querySelector('[data-helper-run]')"));await execute(false);
        await page.Wait(Inner(obj+".textContent.includes('bonus · 반환값 9')"));
        await page.Click(Inner(obj+".querySelector('[data-helper-apply]')"));
        await page.Wait(Inner("documents.get("+J(example)+").fields.get('Count').dirty&&documents.get("+J(example)+").fields.get('Count').input.value==='9'"));
        That((await page.Eval(m+".info.revision")).I()==revision,"View implicitly saved");
        Console.WriteLine("MULTI ACTION chat only active=false; object only bonus=9 applied to draft, unchanged r"+revision);
        // The browser result remains a private draft. Reuse only a new approved
        // headless invocation for the independent object proposal.
        await page.Click(Q("#mcp-toggle"));
        await page.Wait(m+".mcpOpen");
        var request=(await Send(new{operation="invoke",actionId,inputs=new{n=2,delta=-5}}))["requestId"].S();
        var schema=(await client.Tool("workspace_inspect",new{scopeId,projectId,id=example}))["schemaId"].S();
        async Task<int> Version(string field)=>(await client.Tool("workspace_read",new{scopeId,projectId,id=example,field}))["version"].I();
        int extra=await Version("Extra"),enabled=await Version("Enabled");
        object Pin(string source,string field,int version)=>new{source,field,version};
        object Map(string requestId,params object[] fields)=>new{operation="stageOutputs",actionId,requestId,id=example,schema,fields};
        var a=Pin("bonus","Extra",extra);
        var b=Pin("active","Enabled",enabled);
        await Send(Map(request,a,b),true);
        await Send(Map(invocation["requestId"].S(),a,b),true);
        await page.Click(Q("[data-action-request='"+request+"'] [data-accept=true]"));await execute(false);
        await Send(Map(request,a,a),true);
        await Send(Map(request,a,Pin("bonus","Enabled",enabled)),true);
        await Send(Map(request,a,Pin("active","Enabled",enabled+1)),true);
        await Send(Map(request,a,Pin("Active","Enabled",enabled)),true);
        await CheckPlan(actionId,Map(request,a,a),false);
        var publish=(await CheckPlan(actionId,Map(request,a,b)))["impact"]!;
        That(publish["requires"]!.AsArray().Single().S()=="project_review"&&
            publish["invalidateOnCommit"].S()=="all_current_revision_actions_and_views"&&
            publish["fields"]!.AsArray().All(f=>f!["value"]==null&&f["before"]==null),"Bad project impact");
        Console.WriteLine("IMPACT proposal needs separate Review, field IDs only, revision invalidation disclosed; no implicit submission");
        object Group(string second)=>new{operation="stageOutputs",actionId,bindings=new[]{
            new{actionId,requestId=request,id=example,schema,field="Extra",version=extra,source="bonus"},
            new{actionId,requestId=request,id=example,schema,field="Enabled",version=enabled,source=second}}};
        That((await CheckPlan(actionId,Group("bonus"),false))["reason"].S()=="result_type","Wrong destination type");
        var group=(await CheckPlan(actionId,Group("active")))["impact"]!;
        That(group["calls"].I()==1&&group["fields"]![1]!["type"].S()=="bool","Incorrect named output group "+group);
        Console.WriteLine("BATCH pack direct schema, named int + bool reuse one receipt, wrong type refused");
        string taskId=(await Send(Map(request,a,b)))["task"].S();
        await Send(Map(request,a,b),true);
        await page.Wait(m+".mcpState.proposals.some(t=>t.task==="+J(taskId)+")&&!"+m+".mcpSending");
        await page.Fill(Q("#mcp-proposals"),taskId);
        await OpenFreshReview(page,"mcp-review-open",taskId,m+".workerReview.atomic");
        That((await page.Eval(m+".info.revision")).I()==revision,"Implicit result save");
        await page.Click(Q("#worker-approve"));
        string State(string field)=>Page.State(example,field);
        await page.Wait(Inner(State("Extra")+".saved.value===9&&"+State("Enabled")+".saved.value===true"));
        await page.Wait(m+".info.revision==="+(revision+1));
        await Send(new{operation="invoke",actionId,inputs=new{n=2,delta=-5}},true);
        await client.Tool("workspace_changes",new{scopeId,projectId,actionId,example},true);
        if(!(await page.Eval(Inner("!document.getElementById('history').hidden")))!.GetValue<bool>())
            await page.Click(Inner(Q("#history-toggle")));
        await page.Click(Inner(Q("[data-field-undo='"+(revision+1)+"']")));
        await page.Wait(Inner(State("Extra")+".saved.value===0&&"+State("Enabled")+".saved.value===false&&"+State("Count")+".dirty&&"+State("Count")+".input.value==='9'"));
        await page.Wait(m+".info.revision==="+(revision+2));
        Console.WriteLine("OUTPUTS restored headless tool -> approved group Extra=9, Enabled=true -> Undo both; Count View draft retained, chat/pending/duplicate/stale/wrong types refused");
        return actionId;
    }
}
