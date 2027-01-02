using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // The client is a protocol driver, not a claim about a model or provider login.
    async Task HelperTurn(HomeHost host,Page p,NativeMcpClient client,NativeMcpClient peer,string store,
        Func<HomeHost,Page,string,Task<string>> job,Func<HomeHost,Page,int,Task> play,Action advanced)
    {
        const string model="editors.get('shared')",projectId="shared",bridge="workspace_helper",stage="workspace_stage_widget",
            prompt="점수 2로 시작해서 Enter로 2점 더하고 Space로 세 배로 만드는 화면을 만들어 줘.";
        string UI(string id)=>"document.getElementById("+J(id)+")";
        string Tile(string name)=>"document.querySelector('[data-helper-id="+name+"]')";
        string channel=model+".channel",state=model+".helperState";
        await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
        await p.Wait(state+"?.state==='ready'&&"+state+".pending===null&&"+model+".helperSelected==='chief'",120);
        await p.Click("document.querySelector('#helper-operations>summary')");
        foreach(var (name,value) in new[]{("action","recruit"),("team","layout"),("text","careful"),("extra","layout")})await p.Fill(UI("helper-"+name),value);
        await p.Click(UI("helper-send"));await p.Wait(Tile("layout")+"!==null&&"+state+".pending===null");
        await p.Eval(UI("helper-operations")+".open=false");
        string scopeId="",turn="",code="";
        string Pin(string css)=>"document.querySelector("+J(".helper-sd-companion "+css)+")";
        string compose=Pin(".sd-compose textarea"),send=Pin(".sd-compose button"),answerText=Pin(".sd-answer");
        Task<JsonNode> Wait(int after=0,bool error=false,int seconds=90)=>
            client.Tool(bridge,new{scopeId,projectId,operation="wait",after,seconds},error,105);
        async Task Pair(bool write,bool expire=false)
        {
            await p.Click(UI("channel")+".querySelector('summary')");
            await p.Wait("!"+UI("channel-open")+".disabled");
            if(expire)await p.Fill(UI("channel-minutes"),"1");
            if(write)await p.Click(UI("channel-write"));
            await p.Click(UI("channel-open"));await p.Wait(channel+"?.version>0");
            scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            var names=await client.Names();
            That(names.Contains("workspace_stage_assignment")==write,"Assignment tool leaked across grant");
            That(names.Contains(bridge)&&names.Contains("workspace_list")&&names.Contains(stage)==write&&
                names.Contains("workspace_request_proposal")==!write&&names.Contains("workspace_stage_function")==write&&!names.Contains("workspace_stage_panel"),"Wrong discovery");
            var pair=new{scopeId,projectId,operation="pair"};
            code=(await client.Tool(bridge,pair))["code"].S();
            That((await peer.Tool(bridge,pair))["code"].S()!=code,"Adapter identity reused");
            await client.Tool(bridge,new{scopeId,projectId,operation="receive"},true);
            await p.Fill(UI("channel-code"),"BROKEN");await p.Click(UI("channel-bind"));await p.Wait(model+".channelNotice!=null&&!"+model+".channelBusy");
            await p.Fill(UI("channel-code"),code);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
            That((await p.Eval(UI("channel-code")+".value===''&&!"+UI("channel-result")+".textContent"))!.GetValue<bool>(),"Pair data in chat");
            if(expire)
            {
                var expiring=Wait(error:true);
                await p.Wait(channel+".waiting");
                await p.Wait(channel+"===null",75);
                await expiring;
                pass("TURN one minute grant expires during open wait");
                return;
            }
            await peer.Tool(bridge,new{scopeId,projectId,operation="wait",after=0},true);
            await client.Tool(bridge,new{scopeId,projectId,operation="wait",after=1},true);
            if(!write){
                That((await Wait(seconds:1))["kind"].S()=="idle","Timeout consumed a message");
                var cancelled=Wait(error:true);
                await p.Wait(channel+".waiting");
                await client.CancelLatest();await cancelled;
                await p.Wait("!"+channel+".waiting");
            }
            var incoming=Wait();
            await p.Wait(channel+".waiting&&"+UI("channel-status")+".textContent.includes('자동 수신')");
            await p.Fill(UI("helper-chat-input"),"미전송 비공개 메모");
            await peer.Tool(bridge,new{scopeId,projectId,operation="receive"},true);
            That(!incoming.IsCompleted,"Wait resolved on unsent input");
            if(write){
                await p.PointerDoubleClick(Tile("chief"));
                await p.Wait(Pin(".sd-character")+"!=null");
                await p.PointerClick(Tile("layout"));await p.Wait(model+".helperSelected==='layout'&&"+state+".pending===null");
                await p.Fill(UI("helper-chat-input"),"private layout");
                await p.PointerClick(Pin(".sd-character"));
                await p.Wait(compose+".value==='미전송 비공개 메모'&&"+send+".textContent.includes('MCP')");
                await p.Fill(compose,prompt);await p.PointerClick(send);
                await p.Wait(channel+".turn!=null&&!"+compose+".value&&"+UI("helper-chat-input")+".value==='private layout'");
                await p.Fill(compose,"later");await p.Wait(send+".disabled");
                await p.Fill(compose,"");
                await p.PointerClick(Pin(".sd-unpin"));
                await p.PointerClick(Tile("chief"));await p.Wait(model+".helperSelected==='chief'&&"+state+".pending===null");
                pass("PIN scoped MCP send while another Helper is selected, private draft and single-flight guard");
            }else{
                await p.Fill(UI("helper-chat-input"),prompt);await p.Click(UI("helper-chat-send"));await p.Wait(channel+".turn!=null");
            }
            await peer.Tool(bridge,new{scopeId,projectId,operation="receive"},true);
            var message=await incoming;
            That(message["kind"].S()=="message"&&message["projectId"].S()==projectId&&message["helper"].S()=="chief"&&
                message["sequence"].I()==1&&message["turn"].S()==(await p.Eval(channel+".turn")).S()&&
                message["message"].S()==prompt&&message.AsObject().Count==7,"Prompt isolation");
            await Wait(error:true);await client.Tool(bridge,new{scopeId,projectId,operation="receive"},true);
            turn=message["turn"].S();
            await peer.Tool("workspace_list",new{scopeId,projectId,turn},true);
            await client.Tool("workspace_list",new{scopeId,projectId="other",turn},true);
            await client.Tool("workspace_list",new{scopeId,projectId,turn="stale"},true);
            await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text=code},true);
            await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text=scopeId},true);
            await client.Tool("workspace_stage",new{scopeId,projectId,turn,action=new{operation="invoke"}},true);
        }
        await ExternalHelper(p,client,store);
        await Pair(false);
        var rights=(await client.Tool("workspace_list",new{scopeId,projectId,turn,goal=prompt}))["access"]!;
        string ask=rights["requestProposal"].S();
        That(ask=="workspace_request_proposal"&&!rights["personalActions"]!.GetValue<bool>(),"Incorrect read-only capabilities");
        await peer.Tool(ask,new{scopeId,projectId,turn},true);
        await client.Tool(ask,new{scopeId,projectId,turn="stale"},true);
        await client.Tool(ask,new{scopeId,projectId,turn,execute=true},true);
        await client.Tool(ask,new{scopeId,projectId="other",turn},true);
        var answer=await client.Tool(ask,new{scopeId,projectId,turn});
        That(!answer["granted"]!.GetValue<bool>()&&answer["reconnectRequired"]!.GetValue<bool>(),"In-place escalation");
        await p.Wait("!"+UI("channel-permission-request")+".hidden&&"+channel+".readOnly");
        await client.Tool(ask,new{scopeId,projectId,turn},true);
        await client.Tool(stage,new{scopeId,projectId,turn},true);
        pass("TURN scoped owner notification without changing permissions, no duplicate, foreign or stale client");
        await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text="읽기 전용"});
        var revoked=Wait(1,true);await p.Wait(channel+".waiting");
        await p.Click(UI("channel-close"));await p.Wait(channel+"===null");
        await revoked;await client.Tool("workspace_list",new{scopeId,projectId,turn},true);
        pass("TURN idle timeout, MCP cancellation, rearm, peer denial and owner revoke during wait");
        await p.Eval(UI("channel")+".open=false");
        await Pair(true);
        await p.Wait(UI("channel-permission-request")+".hidden");
        await client.Tool(ask,new{scopeId,projectId,turn},true);
        var hint=await client.Tool("workspace_list",new{scopeId,projectId,turn,goal=prompt});
        That(hint["next"].S()==stage&&hint["matches"]!.AsArray().Count==0,"Blank project discovery");
        await p.Click(Tile("layout"));await p.Wait(model+".helperSelected==='layout'&&"+state+".pending===null");
        That((await p.Eval(UI("channel-result")+".textContent===''&&"+UI("helper-chat-input")+".value==='private layout'"))!.GetValue<bool>(),"Other Helper saw prompt");
        That((await p.Eval("request('/home/mcp/helper',{id:'shared',actor:'layout',operation:'status',version:"+channel+".version}).then(()=>false,e=>e.status===409)"))!.GetValue<bool>(),"Wrong actor");
        await p.Click(Tile("chief"));await p.Wait(model+".helperSelected==='chief'&&"+state+".pending===null");
        string entry=hint["entry"].S();
        var read=await client.Tool("workspace_read",new{scopeId,projectId,turn,id=entry,field="body:common"});
        That(read["value"].S().Trim()=="return 0;","Blank template");
        Task<JsonNode> Stage(int revision,bool error=false)=>client.Tool(stage,new{scopeId,projectId,turn,revision,entry,screen="Board",state="Points",type="int",initial=2,
            buttons=new object[]{new{id="Left",key="Enter",label="획득",function="Boost",input="amount",expression="amount + step",literals=new[]{new{name="step",literal=2}}},
                new{id="Right",key="Space",label="세 배",function="Triple",input="n",expression="n * 3"}}},error);
        await Stage(1,true);
        string task=(await Stage(0))["task"].S();
        await Stage(0,true);
        await p.Wait(UI("channel-result")+".textContent.includes('workspace_stage_widget ✓')");
        That(Frames(store).Count==0&&(await p.Eval(model+".jobs.length")).I()==0,"Automatic approval or build");
        await p.Click(UI("channel-review"));await p.Wait(model+".mcpState?.proposals.some(q=>q.task==="+J(task)+")&&!"+model+".mcpSending");
        await p.Fill(UI("mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
        Task<JsonNode> Change(int after)=>client.Tool(bridge,new{scopeId,projectId,operation="wait",turn,task,after,seconds=90},timeout:105);
        var approval=Change(0);
        await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r1')");
        await p.Wait(model+".info.revision===1&&!"+UI("build")+".disabled");
        var confirmation=await approval;
        That(confirmation["confirmedRevision"].I()==1&&confirmation["task"].S()==task&&confirmation["turn"].S()==turn,"Approval signal");
        async Task<JsonNode> Receipt()=> (await client.Tool("workspace_changes",new{scopeId,projectId,turn,task}))[0]!;
        That((await Receipt())["confirmedRevision"].I()==1&&Frames(store).Count==1,"Proposal not confirmed");
        pass("TURN client pairing, read-only, cancellation, cross-project, peer and Helper isolation, scope discovery, stale rejection, widget Review r1");
        var built=Change(confirmation["change"].I());
        await p.Click(UI("build"));
        string artifact=await host.Artifact(await job(host,p,"build"));
        string output=Path.GetDirectoryName(Directory.GetFiles(artifact,"Confectory.App.dll",SearchOption.AllDirectories).Single())!;
        var markers=new[]{code,prompt,scopeId,turn,host.Token,"private layout","미전송 비공개 메모","workspace_helper","personal-helper-tools-v1"};
        foreach(string file in Directory.GetFiles(output,"*",SearchOption.AllDirectories))
        {
            var bytes=File.ReadAllBytes(file);
            foreach(string marker in markers)
                That(bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(marker))<0&&bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(marker))<0,
                    "Unexpected channel marker in game");
        }
        string journal=Frames(store).Single().Commit.ToJsonString();
        That(!markers.Any(m=>journal.Contains(m,StringComparison.Ordinal)),"Channel marker in confirmed frame");
        pass("TURN approved output and confirmed frame exclude private markers");
        int CheckReceipt(JsonNode notice,string operation)
        {
            var result=notice["approvedResult"]!;
            That(notice["kind"].S()=="update"&&notice["task"].S()==task&&notice["turn"].S()==turn&&
                result["operation"].S()==operation&&result["status"].S()=="completed"&&result["revision"].I()==1&&
                result.AsObject().Count==4,"No "+operation+" receipt");
            return notice["change"].I();
        }
        int builtVersion=CheckReceipt(await built,"build");
        var played=Change(builtVersion);
        await play(host,p,2);That(CheckReceipt(await played,"run")>builtVersion,"Receipt order");
        pass("TURN approval, build, separate Play completion wake exact task without polling");
        await p.Click(UI("helper-toggle"));await p.Wait(channel+"?.bound");
        await p.Fill(UI("helper-chat-input"),"전송하지 않는 내용");
        string former=scopeId;
        await p.Click(UI("channel-detach"));await p.Wait(channel+"?.detached");
        scopeId=(await peer.Tool("confectory_status",new{}))["scope"]!["id"].S();
        That(former!=scopeId,"Stale grant reused");
        code=(await peer.Tool(bridge,new{scopeId,projectId,operation="pair"}))["code"].S();
        await p.Fill(UI("channel-code"),code);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
        await client.Tool(bridge,new{scopeId=former,projectId,operation="reply",turn,text="late"},true);
        await client.Tool(bridge,new{scopeId,projectId,operation="session"},true);
        (client,peer)=(peer,client);
        var resumed=await client.Tool(bridge,new{scopeId,projectId,operation="session"});
        That(resumed["phase"].S()=="interrupted"&&resumed["turn"].S()==turn&&resumed["tasks"]!.AsArray().Count==1&&
            resumed["tasks"]![0]!["build"]!["status"].S()=="completed"&&resumed["tasks"]![0]!["build"]!["revision"].I()==1&&
            resumed["tasks"]![0]!["confirmedRevision"].I()==1&&resumed["tasks"]![0]!["approvedResult"]!["operation"].S()=="run"&&
            !resumed.ToJsonString().Contains("prompt")&&(await p.Eval(UI("helper-chat-input")+".value")).S()=="전송하지 않는 내용","Lost committed task or leaked draft");
        await Stage(0,true);await Wait(0,true);
        await client.Tool("workspace_list",new{scopeId,projectId,turn},true);
        pass("TURN manual detach, old client denied, fresh binding sees same turn, committed r1 and completed Play only, no restage");
        await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text="Play 종료 확인 <b>r1</b>"});
        await client.Tool("workspace_list",new{scopeId,projectId,turn},true);
        await p.Wait(UI("channel-result")+".textContent.includes('<b>r1</b>')&&!"+UI("channel-result")+".children.length");
        await p.Click(UI("app-language"));await p.PointerClick("document.querySelector('.shortcut-settings summary')");
        await p.PointerClick("document.querySelector('[name=chatSendMode][value=mod-enter]')");
        await p.PointerClick("document.querySelector('#language-preferences button')");
        await p.PointerClick(UI("helper-chat-pin"));await p.PointerClick(Pin(".sd-character"));
        await p.Wait(answerText+".textContent.includes('<b>r1</b>')&&!"+answerText+".children.length&&"+compose+".value==='전송하지 않는 내용'");
        await p.Fill(compose,"private note");await p.PointerClick(compose);await p.Enter();
        await p.Wait(compose+".value==='private note\\n'&&"+channel+".reply!==null");
        await p.Fill(compose,GainRequest);await p.KeyPress("Enter","Enter",13,2);
        await p.Wait(channel+".reply===null&&!"+compose+".value&&!"+UI("helper-chat-input")+".value");
        await Wait(0,true);
        var following=await Wait(1);
        string next=following["turn"].S();
        That(following["sequence"].I()==2&&following["message"].S()==GainRequest&&next!=turn,"Second request order");
        await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text="stale"},true);
        That((await client.Tool("workspace_changes",new{scopeId,projectId,turn=next})).AsArray().Count==0&&
            (await client.Tool("workspace_changes",new{scopeId,projectId,turn=next,task}))[0]!["approvedResult"]!["operation"].S()=="run",
            "Incorrect follow-up scope");
        int count=client.Requests;
        var found=await client.Tool("workspace_list",new{scopeId,projectId,turn=next,goal=following["message"].S()});
        string control=found["matches"]!.AsArray().Single()!["id"].S();
        int basis=found["revision"].I();
        var spec=await client.Tool(found["next"].S(),new{scopeId,projectId,turn=next,id=control,bindingRevision=basis});
        That(client.Requests-count==2&&control==gainId&&spec["inputs"]![1]!["type"].S()=="int"&&
            spec["binding"]!["arguments"]![1]!["literal"].I()==2,"Follow-up discovery");
        var check=new{scopeId,projectId,turn=next,id=control,bindingRevision=basis,preview=new{name="step",literal=3}};
        await peer.Tool("workspace_inspect",check,true);
        var trial=await client.Tool("workspace_inspect",check);
        That(trial["proposal"]!["changes"]![0]!["value"]!["arguments"]![1]!["literal"].I()==3&&Frames(store).Count==1,
            "Preview changed a confirmed value");
        pass("TURN Home Korean follow-up, two scoped calls, preview only, prior client denied");
        const string assign="workspace_stage_assignment";
        object Order(string id,string name,object literal,int revision)=>new{scopeId,projectId,turn=next,id,bindingRevision=revision,name,literal};
        var order=Order(control,"step",3,1);
        await peer.Tool(assign,order,true);
        await client.Tool(assign,Order(control,"step","3",1),true);
        await client.Tool(assign,Order(control,"amount",3,1),true);
        await client.Tool(assign,Order(control,"step",3,0),true);
        await client.Tool(assign,Order("other","step",3,1),true);
        var request=await client.Tool(assign,order);
        string assigned=request["assignment"].S();
        async Task<JsonNode> Assignment()=>await client.Tool("workspace_changes",new{scopeId,projectId,turn=next,assignment=assigned});
        await client.Tool(assign,order,true);
        await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn=next,text="unapproved"},true);
        await p.Wait(UI("work-plan")+".textContent.includes('획득 · step (int)')&&"+UI("work-plan")+".textContent.includes('2 → 3')");
        That((await Assignment())["phase"].S()=="offered"&&Frames(store).Count==1&&
            (await p.Eval(state+".runtime.tasks.length")).I()==0,"Assignment ran without user consent");
        await peer.Tool("workspace_changes",new{scopeId,projectId,turn=next,assignment=assigned},true);
        await client.Tool("workspace_changes",new{scopeId,projectId,turn=next,assignment=assigned,workerIndex=true},true);
        string Decision(string actor,string op,string serial)=>"request('/home/mcp/helper',{id:'shared',actor:"+J(actor)+",operation:"+J(op)+",version:"+channel+".version,previous:"+channel+".turn,binding:"+channel+".binding,since:"+channel+".serial"+serial+",decision:"+J(assigned)+"}).then(()=>false,e=>e.status===409)";
        foreach(string denied in new[]{Decision("layout","assign-work",""),Decision("chief","assign-work","-1"),Decision("chief","stage-work","")})
            That((await p.Eval(denied))!.GetValue<bool>(),"Invalid dispatch or early stage");
        await p.Click(UI("assign-work"));
        await p.Wait(channel+".assignment?.phase==='sent'&&"+state+".runtime.tasks.some(t=>t.task==="+J(assigned)+"&&t.status==='completed')");
        var assignedTasks=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")))["tasks"]!.AsObject();
        var work=assignedTasks[assigned]!;
        var actual=Parse(work["executionRequest"].S());
        That(assignedTasks.Count==1&&actual["ownerHelper"].S()=="chief"&&actual["input"]!.AsObject().Count==1&&
            actual["input"]!["bindingEdit"]!["name"].S()=="step"&&actual["input"]!["bindingEdit"]!["literal"].I()==3&&
            !actual.ToJsonString().Contains("private layout")&&!actual.ToJsonString().Contains(scopeId)&&
            Parse(work["progress"].S())["value"]!["arguments"]![1]!["literal"].I()==3&&
            Frames(store).Count==1&&(await client.Tool("workspace_changes",new{scopeId,projectId,turn=next})).AsArray().Count==0,
            "Worker scope or output incorrect");
        That((await p.Eval(Decision("chief","assign-work","")))!.GetValue<bool>(),"Repeated assignment dispatched");
        await p.Click(UI("stage-work"));await p.Wait(channel+".tasks.includes("+J(assigned)+")");
        That((await Assignment())["task"].S()==assigned&&Frames(store).Count==1,"Assignment bypassed Review");
        await p.Click(UI("channel-review"));await p.Wait(model+".mcpState?.proposals.some(q=>q.task==="+J(assigned)+")&&!"+model+".mcpSending");
        await p.Fill(UI("mcp-proposals"),assigned);await OpenFreshReview(p,"mcp-review-open",assigned,model+".workerReview.native");
        await p.Wait(UI("worker-group-review")+".textContent.includes('step')");
        await p.Click(UI("worker-approve"));await p.Wait(model+".info.revision===2&&!"+UI("build")+".disabled");
        var frame=Frames(store).Last().Commit;
        That(frame["WorkerOrigin"]!["Worker"].S()==work["worker"].S()&&frame["WorkerOrigin"]!["Task"].S()==assigned&&
            frame["Changes"]!.AsArray().Single()!["Target"]!["ObjectId"].S()==control,"Wrong Worker provenance or unrelated change");
        pass("ASSIGN real scoped Worker, typed single literal, no copy of chat or prepared chunks, no direct write, duplicate denied, native owner Review r2");
        advanced();await p.Click(UI("build"));await job(host,p,"build");await play(host,p,2);
        await p.Click(UI("helper-toggle"));await p.Wait(channel+"?.bound");
        var receipt=(await client.Tool("workspace_changes",new{scopeId,projectId,turn=next,task=assigned}))[0]!;
        That(receipt["confirmedRevision"].I()==2&&receipt["approvedResult"]!["operation"].S()=="run","Worker Play receipt missing");
        var ledger=(await client.Tool(bridge,new{scopeId,projectId,operation="worklog"}))["work"]!.AsArray().Single()!;
        That(ledger["adoption"]!["revision"].I()==2&&ledger["adoption"]!["fields"].I()==1&&ledger["task"].S()==assigned&&
            ledger["verified"]!.GetValue<bool>()&&!ledger.ToJsonString().Contains("literal"),"Worker verification and adoption receipts differ");
        pass("ASSIGN approved separate Play 2 -> 5 -> 15 -> 18 with keyboard and click, completed receipt");
        await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn=next,text="입력 변경 실행 확인"});
        await p.Wait(channel+".reply!=null&&"+answerText+".textContent==='입력 변경 실행 확인'");
        // As in v923, moving into the bubble reveals the question above
        // the paging controls. Hit-test after that change in layout.
        await p.Hover(Pin(".sd-character"));
        await p.Wait("!"+Pin(".sd-question")+".hidden&&!"+Pin(".sd-actions button")+".disabled");
        await p.Capture(Path.Combine(tools.Evidence,"chat.png"));
        await p.PointerClick(Pin(".sd-actions button"));
        await p.Wait(answerText+".textContent.includes('<b>r1</b>')");
        await p.PointerClick(Pin(".sd-actions button:last-child"));
        await p.Wait(answerText+".textContent==='입력 변경 실행 확인'&&"+Pin(".sd-question")+".textContent==="+J(GainRequest));
        pass("PIN confirmed Play replies, previous/next, literal text, keyboard send and sidebar draft sync");
        await p.Fill(UI("helper-chat-input"),"받기 호환");
        await p.Click(UI("helper-chat-send"));await p.Wait(channel+".reply===null");
        var manual=await client.Tool(bridge,new{scopeId,projectId,operation="receive"});
        That(manual["message"].S()=="받기 호환"&&manual.AsObject().Count==3,"Manual receive");
        next=manual["turn"].S();
        await client.Tool(assign,Order(control,"step",4,2),true);
        await client.Tool("workspace_inspect",new{scopeId,projectId,turn=next,id=control,bindingRevision=2});
        assigned=(await client.Tool(assign,Order(control,"step",4,2)))["assignment"].S();
        await p.Click(UI("discard-work"));await p.Wait(channel+".assignment.phase==='discarded'");
        That((await Assignment())["phase"].S()=="discarded"&&(await p.Eval(state+".runtime.tasks.length")).I()==1,"Cancelled work executed");
        That((await p.Eval(Decision("chief","assign-work","")))!.GetValue<bool>(),"Cancelled assignment reused");
        pass("ASSIGN peer, wrong Helper, stale decision, wrong type, state input, early stage, prior turn and replay refused; cancel leaves one Worker");
        string previous=scopeId;
        await client.Tool("confectory_disconnect",new{});await p.Wait(channel+"?.detached");
        await p.Wait(Pin(".sd-compose")+".hidden&&"+send+".disabled&&!"+answerText+".textContent.includes('입력 변경')");
        await p.PointerClick(Pin(".sd-unpin"));
        await p.Click(UI("channel-close"));await p.Wait(channel+"===null");
        var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await Wait(2,true);
        await p.Eval(UI("channel")+".open=false");
        await Pair(false,true);
        That(scopeId!=previous,"Reused old grant");
        await p.Click(Tile("layout"));await p.Wait(UI("helper-chat-input")+".value==='private layout'");
        That(Frames(store).Count==2,"Unexpected write");
        pass("TURN project-only build and separate Play completed receipts, reply as plain text, stale turn, disconnect, private draft preserved");
    }
}
