using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WorkerFields()
    {
        string source=Path.Combine(tools.Root,"worker-fields"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        await tools.Emit(source);
        string id=Id("Selected"),schema=Id("Fields");
        Append(source,"project.cproj","""
            element Fields schema "fields.celem";
            element Selected object "selected.celem";
            element Another object "another.celem";
            """);
        Write(source,"fields.celem","schema Integrated.App::Fields { field Count single general int; field Name single general string; field Note single general string; field Flag single general bool; }");
        foreach(var (file,key) in new[]{("selected",id),("another",Id("Another"))})
            Write(source,file+".celem",$$"""object {{key}} { use schema Integrated.App::Fields; data Count = 3; data Name = "same"; data Note = "start"; data Flag = false; }""");
        var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id="shared",label="Worker",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash,localSupervision=true}}}));
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var environment=McpEnvironment();
        const string editor="editors.get('shared')",state=editor+".helperState",channel=editor+".channel";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(expression)+")";
        string E(string selector)=>"document.querySelector("+J(selector)+")";
        string UI(string id)=>E("#"+id);
        foreach(bool restart in new[]{false,true})
        {
            await using var host=await StartHome(config,environment:environment);
            await host.ParticipantReply("owner shared "+secret,true);
            await using var p=await browser.NewPage(host.Url);
            await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));await p.Wait("!"+UI("catalog")+".hidden");
            await p.Click(E("#project-list [data-open-project=shared]"));await p.Wait(editor+"?.ready===true");
            string F(string field)=>Page.State(id,field);
            await p.Eval(Inside(Page.OpenAction(id)));
            await p.Wait(Inside(F("Count")+"?.saved.value===3"));
            if(restart){
                That(Frames(store).Count==4&&(await p.Eval(Inside(F("Name")+".saved.value==='owner'&&"+F("Note")+".saved.value==='human'&&"+F("Flag")+".saved.value===false")))!.GetValue<bool>(),"Restart mismatch");
                pass("FIELDS restart exact group undo, independent Save retained");
                break;
            }
            await p.Fill(Inside(F("Note")+".input"),"human");
            await p.Click(UI("helper-toggle"));await p.Click(UI("helper-start"));
            await p.Wait(state+"?.state==='ready'&&"+state+".pending===null&&"+editor+".helperSelected==='chief'",120);
            await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment));
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(UI("channel")+".querySelector('summary')");
            await p.Click(UI("channel-write"));await p.Click(UI("channel-open"));await p.Wait(channel+"?.version>0");
            string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            const string projectId="shared",bridge="workspace_helper";
            string code=(await client.Tool(bridge,new{scopeId,projectId,operation="pair"}))["code"].S();
            await p.Fill(UI("channel-code"),code);await p.Click(UI("channel-bind"));await p.Wait(channel+"?.bound");
            string turn="";
            const string assign="workspace_stage_assignment";
            async Task Begin(){
                await p.Fill(UI("helper-chat-input"),"Selected의 Count와 Name, Flag만 한 번에 변경해 줘");
                await p.Click(UI("helper-chat-send"));await p.Wait(channel+".turn!=="+J(turn)+"&&"+channel+".turn!=null");
                turn=(await client.Tool(bridge,new{scopeId,projectId,operation="receive"}))["turn"].S();
                var hits=await client.Tool("workspace_list",new{scopeId,projectId,turn,objectName="Selected"});
                That(hits["matches"]!.AsArray().Single()!["id"].S()==id,"Object discovery failed "+hits);
                var spec=await client.Tool("workspace_inspect",new{scopeId,projectId,turn,id});
                That(spec["schemaId"].S()==schema,"No schema");
            }
            async Task<int> Read(string field)=>(await client.Tool("workspace_read",new{scopeId,projectId,turn,id,field}))["version"].I();
            object Pin(string field,int version,object value)=>new{field,version,value};
            object Request(params object[] fields)=>new{scopeId,projectId,turn,id,schema,fields};
            await Begin();
            var count=Pin("Count",await Read("Count"),5);
            await client.Tool(assign,Request(count,Pin("Name",0,"new")),true);
            var name=Pin("Name",await Read("Name"),"new");
            var flag=Pin("Flag",await Read("Flag"),true);
            await client.Tool(assign,Request(count,count),true);
            await client.Tool(assign,Request(name,Pin("Count",await Read("Count"),"5")),true);
            await client.Tool(assign,new{scopeId,projectId,turn,id,schema="other",fields=new[]{count}},true);
            var offer=await client.Tool(assign,Request(count,name,flag));
            var key=offer["assignment"].S();
            await p.Wait(channel+".assignment?.fields?.length===3");
            async Task Save(string field){
                await p.Click(Inside("[..."+Page.Field(id,field)+".querySelectorAll('button')].find(b=>b.textContent==='저장')"));
                await p.Wait(Inside("!"+F(field)+".dirty"));
            }
            await Save("Note");
            await p.Fill(Inside(F("Note")+".input"),"retained-private");
            await p.Click(UI("assign-work"));await p.Click(UI("stage-work"));
            await p.Wait(channel+".tasks.includes("+J(key)+")");
            var task=Parse(File.ReadAllText(Path.Combine(store,"supervision","tasks","tasks.json")))["tasks"]![key]!;
            That(!task["executionRequest"].S().Contains("Note")&&!task["executionRequest"].S().Contains("retained-private")&&
                Parse(task["progress"].S()).AsArray().Count==3&&Frames(store).Count==1,"Unexpected Worker input/output or project change");
            await p.Click(UI("channel-review"));await p.Wait(editor+".mcpState?.proposals.some(q=>q.task==="+J(key)+")&&!"+editor+".mcpSending");
            await p.Fill(UI("mcp-proposals"),key);await OpenFreshReview(p,"mcp-review-open",key,editor+".workerReview.atomic");
            That((await p.Eval("request('/home/mcp/review',{id:'shared',task:"+J(key)+",approve:true,selected:[0]}).then(()=>false,e=>[400,409].includes(e.status))"))!.GetValue<bool>(),"Partial review allowed");
            await p.Click(UI("worker-approve"));await p.Wait(Inside(F("Count")+".saved.value===5&&"+F("Name")+".saved.value==='new'&&"+F("Flag")+".saved.value===true"));
            That(Frames(store).Count==2&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==3,"Not a single change group");
            pass("FIELDS selected schema, read-before-offer, wrong type, duplicate and partial refusal, independent user Save and private draft, 3 typed changes r2");
            await p.Click(Inside(UI("history-toggle")));await p.Click(Inside(E("[data-field-undo='2']")));
            await p.Wait(Inside(F("Count")+".saved.value===3&&"+F("Name")+".saved.value==='same'&&"+F("Flag")+".saved.value===false"));
            That(Frames(store).Count==3&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==3&&
                (await p.Eval(Inside(F("Note")+".dirty&&"+F("Note")+".input.value==='retained-private'")))!.GetValue<bool>(),"Undo touched unrelated field");
            await p.Click(UI("helper-toggle"));
            await client.Tool(bridge,new{scopeId,projectId,operation="reply",turn,text="완료"});await p.Wait(channel+".reply!=null");
            await Begin();
            await client.Tool(assign,Request(Pin("Name",await Read("Name"),"late"),Pin("Count",await Read("Count"),42)));
            await p.Wait(channel+".assignment?.phase==='offered'");
            await p.Fill(Inside(F("Name")+".input"),"owner");await Save("Name");
            await p.Click(UI("assign-work"));await p.Wait(channel+".assignment?.phase==='stale'");
            That(Frames(store).Count==4&&(await p.Eval(state+".runtime.tasks.length")).I()==1,"Stale plan accepted");
            pass("FIELDS group Undo r3, identical field change stops dispatch, no second Worker");
        }
    }
}
