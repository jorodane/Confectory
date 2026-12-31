using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task LocalMcpModuleEditor()
    {
        const string projectId="shared",m="editors.get('shared')",pack="Integrated.Lib",function=pack+"::Workslot",
            common=function+"_Body",alternate=pack+"::Alternate_Body",module=pack+"::Rules",attachment="$module-attachment",
            provider="$module-default:"+function,implementation="$module-override:"+function;
        string owner=Id("Other"),source=Path.Combine(tools.Root,"module-editor"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        await tools.Emit(source);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        var original=Snapshot(source);
        var(approval,_)=await tools.Inspect(source,store,["--integrated","--managed-packs="+pack,"--managed-authoring"]);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="모듈",root=source,store,
            projectFile=Path.Combine(source,"project.cproj"),approval,managedPacks=pack,managedAuthoring=true,collaborationOwnerHash=hash,localSupervision=true}}}));
        var build=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers","-m:1"]);
        That(build.Code==0,"MCP build");
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        var env=McpEnvironment();
        string Q(string s)=>"document.querySelector("+J(s)+")";
        string Inner(string js)=>Q("iframe[data-project=shared]")+".contentWindow.eval("+J(js)+")";
        await using var host=await StartHome(config,environment:env);
        await host.ParticipantReply("owner shared "+secret,true);
        await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await using var p=await browser.NewPage(host.Url);
        await p.Viewport(1780,1100);
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!"+Q("#catalog")+".hidden");
        await p.Click(Q("#project-list [data-open-project=shared]"));await p.Wait(m+"?.ready===true");
        await ReviewPanel(p,true);await p.Wait(m+".mcpState!==null");
        async Task<string> Grant(){
            await p.Click(Q("#mcp-grant"));await p.Wait(m+".mcpState.active");
            return (await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
        }
        await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-share-status"));await p.Click(Q("#mcp-actions"));
        string scopeId=await Grant();
        var sites=(await client.Tool("workspace_list",new{scopeId,projectId}))["methodAuthoring"]!;
        string caller=sites["declarationSite"].S(),anchor=sites["moduleSite"].S();
        async Task Approve(int revision,object command){
            await ReviewPanel(p,true);
            string task=(await client.Tool("workspace_stage_method",command))["task"].S();
            await p.Wait("!"+m+".mcpSending");await p.Click(Q("#mcp-refresh"));
            await p.Wait("!"+m+".mcpSending&&"+m+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            That(Frames(store).Count==revision,"Proposal applied before approval");
            await p.Fill(Q("#mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,m+".workerReview.native");
            await p.Click(Q("#worker-approve"));await p.Wait(m+".info.revision==="+(revision+1));
            Console.WriteLine("Approved method r"+(revision+1));
        }
        await Approve(0,new{scopeId,projectId,revision=0,site=caller,operation="declare",pack,name="Workslot",
            parameters=new[]{new{name="value",type="int"}},type="int",expression="value + 10"});
        var signature=(await client.Tool("workspace_inspect",new{scopeId,projectId,id=function}))["methodScope"]!["signature"].S();
        await Approve(1,new{scopeId,projectId,revision=1,site=function,operation="provider",function,signature,name="Alternate",expression="value + 30"});
        await Approve(2,new{scopeId,projectId,revision=2,site=alternate,operation="target",function,signature,variant="windows",expression="value + 40"});
        await ReviewPanel(p,false);
        async Task<string> Open(string id,string key){
            await p.Wait(Inner("catalogIds().has("+J(id)+")"));await p.Eval(Inner(Page.OpenAction(id)));
            string f=Page.State(id,key);await p.Wait(Inner("!!"+f+"?.input?.isConnected"));return f;
        }
        async Task Save(string f,int revision){
            That(Frames(store).Count==revision-1,"Unsaved draft committed");
            await p.Wait(Inner(f+".dirty&&!"+f+".save.disabled"));
            await FlowPointer(p,Inner(f+".save"),"save r"+revision);await p.Wait(m+".info.revision==="+revision);
        }
        string form=await Open(anchor,"contract:new");
        Task Fill(string selector,string value)=>p.Fill(Inner(form+".section.querySelector("+J(selector)+")"),value);
        await Fill("[data-part=contract-name]","Stats");
        await FlowPointer(p,Inner(form+".section.querySelector('[data-add-part-field]')"),"add part field");
        await Fill("[data-part-name]","Amount");await Fill("[data-part-type]","long");
        await p.Wait(Inner("!"+form+".save.disabled&&"+form+".contractForm.definition.parentElement.hidden"));
        await p.Capture(Path.Combine(tools.Evidence,"part.png"));
        await FlowPointer(p,Inner(form+".reset"),"cancel part draft");
        await p.Wait(Inner("!"+form+".dirty&&"+form+".contractForm.definition.value==='[]'"));
        await Fill("[data-part=contract-pack]",pack);await Fill("[data-part=contract-kind]","module");
        await Fill("[data-part=contract-name]","Rules");await Fill("[data-add-requirement]",function);
        await Fill("[data-requirement]",common);
        await p.Eval(Inner(form+".contractRows.scrollIntoView({block:'center'})"));
        await p.Capture(Path.Combine(tools.Evidence,"definition.png"));
        await Save(form,4);
        Task<JsonNode> Search(string id,int revision,bool deny=false)=>client.Tool("workspace_inspect",new{scopeId,projectId,id,methodSearch="Alternate",methodRevision=revision},deny);
        var choice=(await Search(module,4))["items"]![0]!;
        That(choice["command"]!["operation"].S()=="default"&&choice["targets"]!["windows"].S()=="windows"&&choice["targets"]!["linux"].S()=="common","Provider targets "+choice);
        async Task Choose(string id,string key,string query,string value,int revision,string shot){
            string f=await Open(id,key),dialog=Q("dialog[data-method-picker][open]");
            await FlowPointer(p,Inner(f+".methodButton"),"choose "+key);
            await p.Fill(Inner(dialog+".querySelector('input')"),query);
            string option=Inner(Q("[data-method-choice='"+value+"']"));
            await p.Wait(option);
            await p.Capture(Path.Combine(tools.Evidence,shot+".png"));
            await FlowPointer(p,option,"select "+value);
            await p.Wait(Inner(f+".input.value==="+J(value=="inherit"?"":value)));
            await Save(f,revision);
        }
        await Choose(module,provider,"Alternate",alternate,5,"default");
        await Search(module,4,true);
        await Choose(owner,attachment,"Rules",module,6,"attach");
        await Choose(owner,implementation,"Workslot_Body",common,7,"override");
        var inherit=(await Search(owner,7))["items"]![0]!["command"]!;
        That(inherit["operation"].S()=="inherit","Lost default on receiver");
        await client.Tool("workspace_stage_method",new{scopeId,projectId,revision=7,site=owner,operation="inherit",function,signature="wrong"},true);
        await Approve(7,new{scopeId,projectId,revision=7,site=owner,operation="inherit",function,signature});
        await p.Click(Q("#mcp-revoke"));await p.Wait("!"+m+".mcpState.active");
        await p.Click(Q("#mcp-readonly"));scopeId=await Grant();
        var selected=(await Search(module,8))["items"]![0]!;
        That(selected["effective"]!.GetValue<bool>()&&selected["command"]==null,"Read-only default");
        var receiver=(await Search(owner,8))["items"]![0]!;
        That(receiver["effective"]!.GetValue<bool>()&&receiver["inherited"]!.GetValue<bool>(),"Lost inherited provider");
        var read=await client.Tool("workspace_inspect",new{scopeId,projectId,id=module,methodSearch="Workslot_Body"});
        That(read["items"]!.AsArray().Count>0&&read["items"]![0]!["command"]==null,"Read-only assignment leaked");
        Same(source,original);
        pass("Module UI and MCP r8, default windows dedicated, linux common, approved inherit, stale and wrong signature refused");
    }
}
