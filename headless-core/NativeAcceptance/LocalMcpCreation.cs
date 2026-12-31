using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpCreation()
    {
        string source=Path.Combine(tools.Root,"mcp-creation"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        string schema=W("Sharedschema"),seed=W("Seed"),first=W("First"),second=W("Second"),root=W("Bundle"),child=W("Bundlechild");
        const string project="shared",desc="$description";
        await LegacyFixture(source,closed:true);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store,["--integrated-data-only"]);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=project,label="Native creation",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,closedDataOnly=true,collaborationOwnerHash=hash}}}));
        var adapterBuild=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers"]);
        That(adapterBuild.Code==0,"Existing MCP adapter build failed: "+adapterBuild.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var environment=McpEnvironment();
        string Model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));
            await p.Wait("!"+UI("catalog")+".hidden");await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(Model+"?.ready===true");await p.Click(UI("mcp-toggle"));await p.Wait(Model+".mcpState!==null");return p;
        }
        async Task Open(Page p,string id)
        {
            await p.Wait(Inside(Listed(id)));await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));
        }
        async Task Review(Page p,string task)
        {
            await p.Wait("!"+Model+".mcpSending");await p.Click(UI("mcp-refresh"));
            await p.Wait("!"+Model+".mcpSending&&"+Model+".mcpState.proposals.some(x=>x.task==="+J(task)+")");
            await p.Fill(UI("mcp-proposals"),task);
            await p.Wait(UI("mcp-proposals")+".value==="+J(task)+"&&!"+UI("mcp-review-open")+".disabled");
            await OpenFreshReview(p,"mcp-review-open",task,Model+".workerReview.native");
            That((await p.Eval(UI("worker-group-review")+".textContent.includes('부분 선택 불가')&&!"+UI("worker-group-review")+".querySelector('input')"))!.GetValue<bool>(),"Dependent Review permits partial selection");
        }
        async Task Accept(Page p,string task,int revision)
        {
            await Review(p,task);await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('구조 확정 r"+revision+"')");
            That(Frames(store).Count==revision,"Expected exactly one confirmed native frame");
            await Review(p,task);That((await p.Eval(Model+".workerReview.confirmedRevision==="+revision+"&&"+UI("worker-approve")+".disabled"))!.GetValue<bool>(),"Reviewed receipt unavailable");
        }
        int committed;
        await using(var host=await StartHome(config,environment:environment))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment)))
        {
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await using var p=await Owner(host);await p.Click(UI("mcp-grant"));await p.Wait(Model+".mcpState.active&&"+Model+".mcpState.readOnly");
            string scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            That(!(await client.Names()).Contains("workspace_stage_object"),"Read-only advertised object creation");
            await client.Tool("workspace_stage_object",new{scopeId=scope,projectId=project,revision=0,schema,name="First",values=new{Count=3}},error:true);
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+Model+".mcpState.active");await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-grant"));
            await p.Wait(Model+".mcpState.active&&!"+Model+".mcpState.readOnly");scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            That((await client.Names()).IsSupersetOf(["workspace_stage_object","workspace_stage_declaration_group"]),"Existing adapter omitted bounded creation tools");
            var invitation=await host.ParticipantReply("invite shared Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill(UI("token"),invitation["invitation"].S());await peer.Click(UI("join"));await peer.Wait("connected");
            await Open(p,Settings);await peer.Open(Settings);
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            string objectForm=Page.Field(Settings,"object:new");
            // The owner creates a primitive native schema through the
            // unchanged human form, not through the new MCP operation.
            await p.Fill(Inside(objectForm+".querySelector('[data-part=schema-name]')"),"Sharedschema");
            await p.Fill(Inside(objectForm+".querySelector('[data-part=name]')"),"Seed");
            foreach(var row in new[]{(Name:"Count",Type:"int",Value:"7"),(Name:"Label",Type:"string",Value:"seed"),(Name:"Enabled",Type:"bool",Value:"false")}.Select((v,i)=>(v,i)))
            {
                await p.Fill(Inside(objectForm+".querySelector('[data-field-name=\""+row.i+"\"]')"),row.v.Name);
                await p.Fill(Inside(objectForm+".querySelector('[data-field-type=\""+row.i+"\"]')"),row.v.Type);
                await p.Fill(Inside(objectForm+".querySelector('[data-field-value=\""+row.i+"\"]')"),row.v.Value);
            }
            await p.Click(Inside(Page.State(Settings,"object:new")+".save"));await Open(p,seed);await peer.Wait(Listed(seed));
            That(Frames(store).Count==1&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Ordinary schema Save acquired review");
            var inspect=await client.Tool("workspace_inspect",new{scopeId=scope,projectId=project,id=schema});
            That(inspect["objectCreation"]?["fieldTypes"]?["Count"].S()=="int"&&inspect["objectCreation"]?["fieldTypes"]?["Label"].S()=="string"&&
                inspect["objectCreation"]?["fieldTypes"]?["Enabled"].S()=="bool"&&inspect["objectCreation"]!["version"].I()==0,"Exact confirmed schema field contract unavailable");
            async Task<JsonNode> StageObject(string name,object values,bool error=false,int? revision=null,string? selectedSchema=null)=>
                await client.Tool("workspace_stage_object",new{scopeId=scope,projectId=project,revision=revision??Frames(store).Count,
                    schema=selectedSchema??schema,name,values},error);
            async Task<JsonNode> StageGroup(string category,string concept,bool error=false)=>
                await client.Tool("workspace_stage_declaration_group",new{scopeId=scope,projectId=project,revision=Frames(store).Count,root=category,
                    description="Bundled category",child=concept,childDescription="Bundled concept"},error);
            await StageObject("First",new{Count="3",Label="wrong",Enabled=true},true);
            await StageObject("First",new{Count=3,Label="missing"},true);
            await StageObject("First",new{Count=3,Label="extra",Enabled=true,Other=4},true);
            await StageObject("First",new{Count=3,Label="stale",Enabled=true},true,0);
            await StageObject("First",new{Count=3,Label="unknown",Enabled=true},true,selectedSchema:W("Missing"));
            await StageObject("First",new{Count=3,Label="imported",Enabled=true},true,selectedSchema:W("SettingsSchema"));
            string objectTask=(await StageObject("First",new{Count=3,Label="first",Enabled=true}))["task"].S();
            string stale=(await StageObject("Second",new{Count=4,Label="old basis",Enabled=false}))["task"].S();
            await Review(p,objectTask);
            That((await p.Eval(UI("worker-review-title")+".textContent.includes('First')&&"+UI("worker-review-title")+".textContent.includes('Sharedschema')&&"+UI("worker-group-review")+".textContent.includes('first')"))!.GetValue<bool>(),"Typed object review missing");
            // A peer has a private same-name draft based on the same
            // schema. Pure target/claim preflight catches a closed panel.
            await FormMode(peer,Settings,"reuse","Sharedschema","First");
            await Initial(peer,Settings,"Count","99");await peer.Close(Settings);
            await p.Click(UI("worker-approve"));await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");That(Frames(store).Count==1,"Object rebuttal partially saved");
            await peer.Open(Settings);That((await peer.Eval(objectForm+".querySelector('[data-initial-field=Count]').value")).S()=="99","Peer object draft lost");
            await peer.Click(Page.State(Settings,"object:new")+".reset");
            await Accept(p,objectTask,2);await Open(p,first);await peer.Open(first);
            await peer.Confirm(first,"Count",3);await peer.Confirm(first,"Label","first");await peer.Confirm(first,"Enabled",true);
            var firstFrame=Frames(store).Last().Commit;
            That(firstFrame["Changes"]!.AsArray().Count==6&&firstFrame["WorkerOrigin"]!["Helper"].S()=="local-mcp","Object not exact primitive schema reuse frame");
            await Review(p,stale);That((await p.Eval("!"+Model+".workerReview.current&&"+UI("worker-approve")+".disabled"))!.GetValue<bool>(),"Stale schema state admitted");
            string secondTask=(await StageObject("Second",new{Count=4,Label="second",Enabled=false}))["task"].S();
            // Independently confirmed scalar does not change the shared
            // schema state; preserve it while the reviewed object commits.
            await peer.Open(seed);await peer.Save(seed,"Count","8",8);
            await Review(p,secondTask);That((await p.Eval(Model+".workerReview.targets[0].version===1"))!.GetValue<bool>(),"Logical schema version not captured");
            await p.Eval(Inside("""
                (()=>{const original=window.fetch;window.fetch=async(path,options)=>{
                    if(path.endsWith('/api/submit')&&options.body){const body=JSON.parse(options.body);
                      if(body.version!==1)return original(path,options);
                      window.nativeObjectExact=body;window.fetch=original;
                      const response=await original(path,options);window.nativeObjectReceipt=await response.clone().json();return response;
                    }return original(path,options)
                }})()
                """));
            await Accept(p,secondTask,4);await Open(p,second);await peer.Open(second);
            var replay=await p.Eval(Inside("""
                (async()=>{const r=await fetch(apiBase+'/api/submit',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify(nativeObjectExact)});return [r.status,await r.json(),nativeObjectReceipt]})()
                """));
            That(replay![0].I()==200&&replay[1]!["revision"].I()==4&&replay[1]!["version"].I()==replay[2]!["version"].I()&&Frames(store).Count==4,"Object exact retry receipt differed");
            await peer.Confirm(second,"Count",4);await peer.Confirm(second,"Label","second");
            That(Frames(store).Last().Commit["Changes"]!.AsArray()[0]!["BaseVersion"].I()==0&&Frames(store).Last().Commit["Changes"]!.AsArray()[^1]!["BaseVersion"].I()==1,"Marker and schema basis conflated");
            await StageObject("Second",new{Count=4,Label="duplicate",Enabled=false},true);
            await StageGroup("Bundle","Bundle",true);
            await StageGroup("Bundle","First",true);
            var stage=await StageGroup("Bundle","Bundlechild");string group=stage["task"].S();
            That(stage["count"].I()==8&&Frames(store).Count==4,"Stage created partial native declarations");
            await Review(p,group);
            That((await p.Eval(UI("worker-group-review")+".textContent.includes('Bundlechild')&&"+UI("worker-group-review")+".textContent.includes('포함')"))!.GetValue<bool>(),"Friendly bundled relation Review omitted");
            That(!(await p.Eval("(async()=>{try{await request('/home/mcp/review',{id:'shared',task:"+J(group)+",approve:true,selected:[0]});return true}catch{return false}})()"))!.GetValue<bool>(),"Partial declaration Review approved");
            var unreviewed=await p.Eval(Inside("(async()=>{const r=await fetch(apiBase+'/api/propose',{method:'POST',headers:{Authorization:'Bearer '+token,'X-Target-Session':session,'Content-Type':'application/json'},body:JSON.stringify({id:"+J(Settings)+",field:'semantic:create:category:Bundle:Bundlechild',version:0})});return r.status})()"));
            That(unreviewed.I()==409,"Unreviewed bundle admitted");
            await DraftSemantic(peer,Settings,"concept","Bundlechild","Peer child draft");await peer.Close(Settings);
            await p.Click(UI("worker-approve"));await peer.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");That(Frames(store).Count==4,"Bundled child rebuttal partially created parent");
            await peer.Open(Settings);await peer.Click(Page.State(Settings,"semantic:new")+".reset");
            await Accept(p,group,5);committed=Frames(store).Count;
            await Open(p,root);await Open(p,child);await peer.Open(root);await peer.Open(child);
            await peer.Confirm(root,"$contain:"+child,true);await peer.Confirm(child,desc,"Bundled concept");
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==8&&Frames(store).Last().Commit["WorkerOrigin"]!["Helper"].S()=="local-mcp","Bundled creation not one reviewed native frame");
            if(host.Trace is { } trace)
            {
                string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!activity.Contains("execve(",StringComparison.Ordinal)&&!activity.Contains("csc.dll",StringComparison.Ordinal)&&!activity.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !activity.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Native creation Save accessed compiler/original/project DLL");
            }
            Same(source,original);await host.GracefulQuit();
        }
        var built=await Build(store,committed,approval,"portable",authored:false);
        try
        {
            string path=built["output"].S();
            That(File.ReadAllText(Path.Combine(path,"overlay-declaration-Bundle.celem")).Contains("contain concept "+child)&&
                File.ReadAllText(Path.Combine(path,"overlay-declaration-Bundlechild.celem")).Contains("Bundled concept")&&
                File.ReadAllText(Path.Combine(path,"overlay-object-Second.celem")).Contains("data Label = \"second\""),"Actual Build lost declaration/typed object");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        await using(var host=await StartHome(config,environment:environment))
        {
            await using var p=await Owner(host);
            await Open(p,first);await Open(p,second);await Open(p,root);await Open(p,child);
            await p.Wait(Inside(Page.State(second,"Count")+".saved.value===4&&"+Page.State(root,"$contain:"+child)+".saved.value===true"));
            string controls="windows.get("+J(root)+").semanticGroup";
            await p.Wait(Inside(controls+"!=null"));await p.Click(Inside(controls+".plan"));await p.Wait(Inside(controls+".receipt?.targets.length===3"));
            await p.Click(Inside(controls+".confirm"));await p.Wait(Inside(controls+".status.textContent.includes('그룹 삭제 확정 r')"));
            await p.Click(Inside(controls+".plan"));await p.Wait(Inside(controls+".receipt?.undoRevision==="+(committed+1)));
            await p.Click(Inside(controls+".confirm"));await p.Wait(Inside(controls+".status.textContent.includes('그룹 Undo 확정 r')"));
            That(Frames(store).Count==committed+2&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Direct group Undo no longer ordinary native Save");
            await p.Wait(Inside(Page.State(child,desc)+".saved.value==='Bundled concept'"));await host.GracefulQuit();
        }
        Same(source,original);
        pass("actual MCP typed existing schema object creation and atomic Category/Concept/containment bundle, logical schema-state and stale/type rejection, closed-peer claim rebuttal, exact review receipts, native Build/Run/restart and direct group Undo");
    }
}
