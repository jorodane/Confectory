using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static IReadOnlyDictionary<string,string>? McpEnvironment()
    {
        if(!OperatingSystem.IsLinux())return null;
        string path=Path.GetTempPath();
        if(Encoding.UTF8.GetByteCount(path)>32)path="/tmp";
        return new Dictionary<string,string>{{"TMPDIR",path},{"TEMP",path},{"TMP",path}};
    }
    public async Task LocalMcpReview()
    {
        string source=Path.Combine(tools.Root,"mcp-source"),store=source+"-store",config=source+"-home.json",instances=source+"-instances";
        await tools.Emit(source);
        string folderA=Id("Foldera"),folderB=Id("Folderb"),edge="$contain:"+folderB;
        Append(source,"project.cproj","""element Foldera category "foldera.celem"; element Folderb category "folderb.celem"; always Integrated.App::Foldera;""");
        Write(source,"foldera.celem",$$"""category {{folderA}} { description "Alpha folder"; contain category {{folderB}}; }""");
        Write(source,"folderb.celem",$$"""category {{folderB}} { description "Beta folder"; }""");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(),hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id="shared",label="MCP review",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        var adapterBuild=await tools.Command(tools.Dotnet,["build","targets/mcp-host/Confectory.Mcp.csproj","-c","Release","--disable-build-servers"]);
        That(adapterBuild.Code==0,"Existing MCP adapter build failed: "+adapterBuild.Err);
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        // Existing protocol derives the Unix IPC pathname from the temp
        // root; keep Windows native path, use the configured short temporary root on Linux.
        var environment=McpEnvironment();
        const string project="shared";string one=Id("Anchorone"),two=Id("Anchortwo"),other=Id("Other"),body=Id("BonusBody"),graph=Id("FirstBody");
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Model="editors.get('shared')";
        async Task<Page> Owner(HomeHost host)
        {
            await host.ParticipantReply("owner shared "+secret,true);
            var p=await browser.NewPage(host.Url);await p.Fill(UI("home-token"),host.Token);await p.Click(UI("home-connect"));
            await p.Wait("!"+UI("catalog")+".hidden");await p.Click("document.querySelector('#project-list [data-open-project=shared]')");
            await p.Wait(Model+"?.ready===true");await p.Click(UI("mcp-toggle"));await p.Wait(Model+".mcpState!==null");return p;
        }
        await using(var host=await StartHome(config,environment:environment))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment)))
        {
            await client.Initialize();
            var engines=await client.Tool("confectory_instances",new{});
            That(engines["instances"]!.AsArray().Count==1&&engines["instances"]![0]!["scope"] is null,"Discovery granted project access");
            string engine=engines["instances"]![0]!["instanceId"].S();
            var connected=await client.Tool("confectory_connect",new{instanceId=engine});That(connected["scope"] is null,"Connection granted project access");
            That(!(await client.Names()).Contains("workspace_read"),"Project tool exposed before grant");
            await client.Tool("workspace_read",new{scopeId=new string('0',32),projectId=project,id=one,field="Count"},error:true);
            await using var p=await Owner(host);
            That((await p.Eval("!"+UI("mcp-panel")+".hidden&&"+UI("mcp-readonly")+".checked&&!"+Model+".localSupervision"))!.GetValue<bool>(),"AI-free read-only default MCP panel missing");
            await p.Click(UI("mcp-grant"));await p.Wait(Model+".mcpState.active&&"+Model+".mcpState.readOnly");
            string scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            That(!(await client.Names()).Contains("workspace_stage"),"Read-only scope advertised proposal");
            var first=await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=one,field="Count"});
            int before=first["value"].I(),version=first["version"].I();
            await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=one,field="Count",version,value=42}}},error:true);
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+Model+".mcpState.active");
            await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=one,field="Count"},error:true);
            await p.Click(UI("mcp-readonly"));await p.Click(UI("mcp-grant"));await p.Wait(Model+".mcpState.active&&!"+Model+".mcpState.readOnly");
            string previousScope=scope;scope=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();That(scope!=previousScope,"Scope identity reused");
            var names=await client.Names();That(names.Contains("workspace_stage")&&!names.Contains("workspace_create")&&!names.Any(n=>n.Contains("run")||n.Contains("confirm")),"Unsupported tool advertised");
            var list=await client.Tool("workspace_list",new{scopeId=scope,projectId=project});
            That(list["rows"]!.AsArray().Any(row=>row!["id"].S()==one),"Confirmed catalogue missing");
            var inspect=await client.Tool("workspace_inspect",new{scopeId=scope,projectId=project,id=one});
            That(inspect["fields"]!.AsArray().Any(row=>row!["field"].S()=="Count"&&row["proposalKind"].S()=="scalar"),"Exact typed proposal contract missing");
            var invite=await host.ParticipantReply("invite shared Peer editor",true);
            await using var peer=await browser.NewPage(host.Url+"project/shared/");
            await peer.Fill("document.querySelector('#token')",invite["invitation"].S());await peer.Click("document.querySelector('#join')");await peer.Wait("connected");
            async Task Open(string id){await p.Eval(Inside(Page.OpenAction(id)));await p.Wait(Inside("windows.has("+J(id)+")"));}
            await Open(one);await Open(two);await peer.Open(one);await peer.Open(two);
            string f1=Page.State(one,"Count"),f2=Page.State(two,"Count");int version2=(await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=two,field="Count"}))["version"].I();
            await p.Fill(Inside(f1+".input"),"99");
            That((await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=one,field="Count"}))["value"].I()==before,"MCP read browser draft");
            long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
            await p.PointerClick(UI("mcp-panel-close"));
            var stage=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=one,field="Count",version,value=42},new{id=two,field="Count",version=version2,value=43}}});
            string task=stage["task"].S();That(stage["reviewRequired"]!.GetValue<bool>()&&Frames(store).Count==0,"Stage committed project");
            await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=one,field="Count",version,value="wrong"}}},error:true);
            async Task Review(string id)
            {
                // Refresh also rechecks the previously displayed Review.
                // A list entry may exist before that request completes.
                await p.Wait("!"+Model+".mcpSending");await p.Click(UI("mcp-refresh"));
                await p.Wait("!"+Model+".mcpSending&&"+Model+".mcpState.proposals.some(x=>x.task==="+J(id)+")");
                await p.Fill(UI("mcp-proposals"),id);
                await p.Wait(UI("mcp-proposals")+".value==="+J(id)+"&&!"+UI("mcp-review-open")+".disabled");
                await OpenFreshReview(p,"mcp-review-open",id,Model+".workerReview.mcp");
            }
            // Closed Review: no extra Helper process or private chat. Search
            // the confirmed target and return to the owner's actual draft.
            string At(string css)=>Inside("document.querySelector("+J(css)+")");
            const string assigned="[data-assigned-helper=local-mcp] button";
            string badge="windows.get("+J(one)+").titleElement.querySelector("+J(assigned)+")";
            await p.Wait(Inside("helperAssignments.size===2&&!!"+badge));
            That((await peer.Eval("!helperAssignments.size&&!document.querySelector("+J(assigned)+")"))!.GetValue<bool>(),"Owner proposal exposed to peer");
            await FlowPointer(p,At("#find-placement"),"worker search");
            await p.Fill(At(".find-placement select"),"workers");
            await p.Fill(At(".find-placement input"),"Anchorone");
            await p.Wait(Inside("document.querySelectorAll('.find-placement div button').length===1&&document.querySelector('.find-placement div strong').textContent==='MCP'"));
            await p.Capture(Path.Combine(tools.Evidence,"location-search.png"));
            await p.Enter();
            await p.Wait(Inside("document.activeElement==="+f1+".input&&"+f1+".input.value==='99'"));
            await p.Capture(Path.Combine(tools.Evidence,"location-owner.png"));
            await FlowPointer(p,Inside(badge),"existing document to MCP Review");
            await p.Wait(Model+".mcpOpen&&"+Model+".workerReview?.task==="+J(task)+"&&"+UI("mcp-proposals")+".value==="+J(task));
            That(Frames(store).Count==0,"Navigation approved work");
            await p.Capture(Path.Combine(tools.Evidence,"location-review.png"));
            That((await p.Eval(UI("worker-review-title")+".textContent.includes('MCP')&&"+UI("worker-group-review")+".textContent.includes('Anchorone / Count')&&"+UI("worker-group-review")+".textContent.includes('42')"))!.GetValue<bool>(),"Readable MCP group review missing");
            await p.Click(UI("worker-approve"));await p.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
            That((await p.Eval(Inside(f1+".dirty&&"+f1+".input.value==='99'")))!.GetValue<bool>()&&Frames(store).Count==0,"Review overwrote local draft");
            await p.Click(Inside(f1+".reset"));await peer.Input(one,"Count","88");await peer.Close(one);
            await peer.Eval("(()=>{window.mcpNotices=[];const original=window.fetch;window.fetch=async(path,options)=>{const r=await original(path,options);if(path.startsWith(apiBase+'/api/events')&&r.ok)r.clone().json().then(x=>mcpNotices.push(...x.events));return r}})()");
            await p.Click(UI("worker-approve"));
            await peer.Wait("documents.get("+J(one)+").fields.get('Count').incoming?.needsDecision===true");
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");
            That(Frames(store).Count==0,"Peer rebuttal partially committed proposal");
            That((await peer.Eval("mcpNotices.filter(n=>n.kind==='proposal').every(n=>!('value' in n)&&!('after' in n)&&(n.affected??[]).every(t=>Object.keys(t).every(k=>['id','field','version'].includes(k))))"))!.GetValue<bool>(),"MCP preflight disclosed candidate values");
            await peer.Open(one);await peer.Click(Page.State(one,"Count")+".reset");
            await Review(task);await p.Click(UI("worker-approve"));
            await p.Wait(Inside(f1+".saved.value===42&&"+f2+".saved.value===43"));
            await peer.Confirm(one,"Count",42);await peer.Confirm(two,"Count",43);
            await p.Wait(Inside("!helperAssignments.size&&!"+badge));
            var group=Frames(store).Single().Commit;That(group["Changes"]!.AsArray().Count==2&&group["WorkerOrigin"]!["Helper"].S()=="local-mcp","MCP group provenance or atomicity differs");
            // One ordinary owner edit invalidates the entire pending basis,
            // including locations in documents whose own version did not move.
            var title=await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=other,field="Name"});
            await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new object[]{
                new{id=other,field="Name",version=title["version"].I(),value="pending title"},
                new{id=two,field="Count",version=version2+1,value=48}}});
            await p.Wait(Inside("helperAssignments.has("+J(other)+")&&helperAssignments.has("+J(two)+")"));
            await Open(other);string human=Page.State(other,"Name");
            await p.Fill(Inside(human+".input"),"ordinary human");await p.Click(Inside(human+".save"));await p.Wait(Inside(human+".saved.value==='ordinary human'"));
            await p.Wait(Inside("!helperAssignments.size&&"+f2+".saved.value===43"));
            That(Frames(store).Count==2&&Frames(store).Last().Commit["WorkerOrigin"] is null,"Human Save acquired review provenance");
            var sourceRead=await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=body,field="body:common"});
            That(sourceRead["proposalKind"].S()=="literal-source"&&sourceRead["value"].S()=="return 2;","Literal source contract missing");
            await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=body,field="body:common",version=sourceRead["version"].I(),value="return 99;"}}},error:true);
            var sourceStage=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=body,field="body:common",version=sourceRead["version"].I(),value="return 3;"}}});
            string sourceTask=sourceStage["task"].S();await Review(sourceTask);
            That((await p.Eval(Model+".workerReview.projection.tree.children[0].kind==='return'&&"+UI("worker-group-review")+".textContent.includes('정확한 이전/이후 함수 본문')"))!.GetValue<bool>(),"MCP source review omitted semantic projection or exact body detail");
            await p.Click(UI("worker-approve"));await p.Wait(Inside(Page.State(body,"body:common")+".saved.value==='return 3;'"));
            That(Frames(store).Count==3&&Frames(store).Last().Commit["WorkerOrigin"]!["Projection"] is not null,"Confirmed source projection missing");
            var compound=await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=graph,field="group"});
            That(compound["proposalKind"].S()=="compound-remove","Native compound proposal contract missing");
            var compoundStage=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=graph,field="group",version=compound["version"].I(),value=false}}});
            await Review(compoundStage["task"].S());That((await p.Eval(Model+".workerReview.coupled&&"+UI("worker-group-review")+".textContent.includes('의존 변경은 반드시 함께')"))!.GetValue<bool>(),"Compound native dependency review not shown");
            await p.Click(UI("worker-approve"));await p.Wait(Inside(Page.State(graph,"group")+".saved.value===false"));
            That(Frames(store).Count==4&&Frames(store).Last().Commit["WorkerOrigin"]!["Dependencies"]!.AsArray().Count>=2,"MCP compound did not use existing grouped dependency contract");
            var relation=await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=folderA,field=edge});
            That(relation["proposalKind"].S()=="existing-relation"&&relation["value"]!.GetValue<bool>(),"Existing native relationship not admitted");
            var edgeStage=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=folderA,field=edge,version=relation["version"].I(),value=false}}});
            await Review(edgeStage["task"].S());
            That((await p.Eval(UI("worker-review-title")+".textContent.includes('포함 → Folderb')"))!.GetValue<bool>(),"MCP relation review not friendly");
            await p.Click(UI("worker-approve"));await p.Wait(Inside(Page.State(folderA,edge)+".saved.value===false"));
            That(Frames(store).Count==5,"Relation proposal not confirmed once");
            var reject=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=one,field="Count",version=version+1,value=44}}});
            await p.PointerClick(UI("mcp-panel-close"));await p.Viewport(1360,880);
            await p.Fill(At("#catalog-search"),"Anchorone");
            string fromList=At("[data-browse-id='"+one+"']")+"?.parentElement.querySelector('"+assigned+"')";
            await p.Wait("!!("+fromList+")");
            await p.Capture(Path.Combine(tools.Evidence,"location-browser.png"));
            await FlowPointer(p,fromList,"browser to pending Review");
            await p.Wait(Model+".workerReview?.task==="+J(reject["task"].S()));
            await p.Click(UI("worker-reject"));await p.Wait(Model+".mcpState.proposals.some(x=>x.task==="+J(reject["task"].S())+"&&x.rejected)");
            await p.Wait(Inside("!helperAssignments.size")+"&&!("+fromList+")");
            That(Frames(store).Count==5,"Rejected MCP changed project");
            // A pending choice is not a committed receipt. Switching to
            // another proposal cannot leave the previous approval active.
            var partial=await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{
                new{id=one,field="Count",version=version+1,value=46},new{id=two,field="Count",version=version2+1,value=47}}});
            await Review(partial["task"].S());
            await p.Fill(UI("mcp-proposals"),reject["task"].S());
            await p.Wait(UI("worker-review")+".hidden&&"+UI("worker-approve")+".disabled&&!"+Model+".workerReview");
            That(Frames(store).Count==5,"Changing selection wrote a delta");
            await Review(partial["task"].S());
            string choice="document.querySelector('#worker-group-review input[data-worker-index]')";
            await p.PointerClick(choice);
            await p.Wait("!"+choice+".checked");
            await peer.Open(two);await peer.Input(two,"Count","89");await peer.Close(two);
            await p.PointerClick(UI("worker-approve"));
            string overlap="documents.get("+J(two)+").fields.get('Count')";
            await peer.Wait(overlap+".incoming?.needsDecision===true");
            string veto=(await peer.Eval(overlap+".incoming.id")).S();
            await peer.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");
            await p.Wait(UI("worker-review-status")+".textContent.includes('반박')");
            await p.PointerClick(UI("mcp-panel-close"));
            await FlowPointer(p,At("#conflict-toggle"),"owner rebuttal log");
            string card=At("[data-negotiation-id='"+veto+"']");
            await InspectConflict(p,card,true);
            await p.Wait(card+".textContent.includes('확정 검토')&&!"+card+".textContent.includes('89')");
            await p.Capture(Path.Combine(tools.Evidence,"conflict-mcp.png"));
            await FlowPointer(p,card+".querySelector('[data-change-target]')","rebutted subset to MCP Review");
            await p.Wait(Model+".mcpOpen&&"+Model+".workerReview?.task==="+J(partial["task"].S())+
                "&&!"+choice+".checked&&document.querySelectorAll('#worker-group-review input:checked').length===1");
            That(Frames(store).Count==5,"Entering vetoed review committed project");
            await p.Capture(Path.Combine(tools.Evidence,"conflict-review.png"));
            await peer.Open(two);await peer.Click(Page.State(two,"Count")+".reset");
            Console.WriteLine("CONFLICT exact MCP task reopened, prior omission retained, peer value private");
            await p.PointerClick(UI("worker-approve"));
            await p.Wait(Model+".workerReview?.confirmedRevision===6&&"+Inside(f1+".saved.value===42&&"+f2+".saved.value===47"));
            await peer.Confirm(two,"Count",47);
            var accepted=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(accepted.Count==1&&accepted.Single()!["Value"].I()==47,"Unselected field entered journal");
            await p.Wait("document.querySelectorAll('#worker-group-review [data-review-document]').length===1&&document.querySelector('#worker-group-review [data-review-document]').dataset.reviewDocument==="+J(two));
            await p.Capture(Path.Combine(tools.Evidence,"review-subset.png"));
            Console.WriteLine("REVIEW partial single delta 43 -> 47, skipped 42 retained, only adopted target linked");
            await client.Tool("workspace_stage",new{scopeId=scope,projectId=project,changes=new[]{new{id=one,field="Count",version=version+1,value=45}}});
            await p.Wait(Inside("!!"+badge));
            await p.Eval(Inside("window.oldLocation="+badge+";true"));
            await p.Click(UI("mcp-revoke"));await p.Wait("!"+Model+".mcpState.active");
            await client.Tool("workspace_read",new{scopeId=scope,projectId=project,id=one,field="Count"},error:true);
            await p.Wait(Inside("!helperAssignments.size&&!"+badge));
            await p.Eval(Inside("oldLocation.click()"));
            That((await p.Eval("!"+Model+".workerReview"))!.GetValue<bool>()&&Frames(store).Count==6,"Stale location retained review");
            if(host.Trace is { } trace)
            {
                string activity=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!activity.Contains("execve(",StringComparison.Ordinal)&&!activity.Contains("csc.dll",StringComparison.Ordinal)&&!activity.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal),"Review or ordinary Save compiled or reread original");
            }
            await host.GracefulQuit();
        }
        That(!Directory.EnumerateFiles(instances,"*.json").Any(),"MCP descriptor leaked after owned shutdown");
        await using(var host=await StartHome(config,environment:environment))
        await using(var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:environment)))
        {
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});That(engines["instances"]![0]!["scope"] is null,"MCP scope or pending approval survived restart");
            await using var p=await Owner(host);await p.Eval(Inside(Page.OpenAction(one)));await p.Wait(Inside(Page.State(one,"Count")+".saved.value===42"));
            await p.Eval(Inside(Page.OpenAction(two)));await p.Wait(Inside(Page.State(two,"Count")+".saved.value===47"));await host.GracefulQuit();
        }
        Same(source,original);That(Frames(store).Count==6,"MCP or normal Save revision count grew");
        pass("actual existing stdio MCP adapter, same-user owner grant/read-only/revoke/restart, confirmed typed scalar group Review, closed-peer rebuttal and target-only preflight, ordinary human Save, literal source projection and coupled Blueprint removal, no compiler/original writes");
    }
}

sealed class NativeMcpClient(Process process) : IAsyncDisposable
{
    int sequence;
    public int Requests=>sequence;
    public int ReplyBytes{get;private set;}
    public int PayloadBytes{get;private set;}
    readonly Task<string> errors=process.StandardError.ReadToEndAsync();
    public async Task CancelLatest()
    {
        await process.StandardInput.WriteLineAsync(Check.J(new{jsonrpc="2.0",method="notifications/cancelled",@params=new{requestId=sequence}}));
        await process.StandardInput.FlushAsync();
    }
    async Task<JsonNode> Call(string method,object args,int timeout=20)
    {
        int id=++sequence;
        await process.StandardInput.WriteLineAsync(Check.J(new{jsonrpc="2.0",id,method,@params=args}));await process.StandardInput.FlushAsync();
        for(int i=0;i<20;i++)
        {
            string? line=await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(timeout));
            if(line is null)throw new IOException("MCP adapter exited: "+await errors);
            var reply=Check.Parse(line);if(reply["id"] is not { } observed||observed.GetValue<int>()!=id)continue;
            ReplyBytes=System.Text.Encoding.UTF8.GetByteCount(line);
            if(reply["error"] is not null)throw new InvalidOperationException("MCP protocol failure: "+reply);
            return reply["result"]??throw new InvalidOperationException("MCP result missing");
        }
        throw new TimeoutException("MCP reply unavailable");
    }
    public async Task Initialize()
    {
        _=await Call("initialize",new{protocolVersion="2025-06-18",capabilities=new{},clientInfo=new{name="native-acceptance",version="1"}});
        await process.StandardInput.WriteLineAsync(Check.J(new{jsonrpc="2.0",method="notifications/initialized"}));await process.StandardInput.FlushAsync();
    }
    public async Task<JsonNode> Descriptor(string name)=>(await Call("tools/list",new{}))["tools"]!.AsArray().Single(t=>t!["name"].S()==name)!;
    public async Task<HashSet<string>> Names()=> (await Call("tools/list",new{}))["tools"]!.AsArray().Select(row=>row!["name"]!.GetValue<string>()).ToHashSet(StringComparer.Ordinal);
    public async Task<JsonNode> Tool(string name,object args,bool error=false,int timeout=20)
    {
        var result=await Call("tools/call",new{name,arguments=args},timeout);
        Check.That(result["isError"]!.GetValue<bool>()==error,"Unexpected MCP outcome for "+name+": "+result);
        string payload=result["content"]![0]!["text"]!.GetValue<string>();
        PayloadBytes=System.Text.Encoding.UTF8.GetByteCount(payload);
        return Check.Parse(payload);
    }
    public async ValueTask DisposeAsync()
    {
        try{process.StandardInput.Close();await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));}
        catch{await OwnedProcesses.Stop(process);}
        await errors;process.Dispose();
    }
}
