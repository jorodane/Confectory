using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // Exercise actual mounted controls and the native pack when approved.
    // The ephemeral identity must never enter project or workspace metadata.
    static async Task CheckBoundView(Page page,Func<string,string> frame,string node,string id,string layout)
    {
        string expression="viewInstances.get("+node+".closest('.window').dataset.id)";
        string inspect="(r=>r&&r.source===documents.get("+J(id)+")&&r.sessionView.presentation.target===r.source.id&&"+
            "r.properties.dataset.viewLayout==="+J(layout)+"&&r.properties.contains("+node+".querySelector('output'))&&"+
            "r.mirrors.size===1&&r.mirrors.has(r.sessionView.output)&&!r.propertyPlacement&&"+
            "!projectViews.some(v=>v.id===r.instanceView)&&!sessionStorage.getItem(layoutKey)?.includes(r.instanceView))("+expression+")";
        await page.Wait(frame(inspect));
        bool native=Environment.GetEnvironmentVariable("CONFECTORY_ELEMENTVIEW_BUNDLE")!=null;
        if(native){
            string check=layout.StartsWith("base-ui-",StringComparison.Ordinal)?
                "nativeFormViews.get(r)?.result?.provider==='Confectory.BaseUI'&&r.properties.dataset.nativeForm==="+J(layout[8..])+
                "&&nativeFormViews.get(r).result.count===r.properties.querySelectorAll(':scope>.field').length":
                "nativeElementViews.get(r)?.handle&&nativeElementViews.get(r).projection===r.id&&nativeElementViews.get(r).output===r.sessionView.output";
            await page.Wait(frame("(r=>"+check+")("+expression+")"),120);
        }
        Console.WriteLine("VIEW shared declaration, single output, private placement "+layout+" native="+native);
    }
    async Task ReopenWorkshop(HomeHost host,Page p,Func<HomeHost,Page,string,Task<string>> job,string instances,
        string projectView,string function,string example,string target,string old,int revision=4,int count=2)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
        await client.Initialize();
        var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await p.Viewport(1440,1020);
        await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!=null");
        That(!(await p.Eval(model+".mcpState.active"))!.GetValue<bool>(),"Grant restored on restart");
        foreach(var box in new[]{"mcp-readonly","mcp-share-status","mcp-actions","mcp-context-list"})await p.PointerClick(Q("#"+box));
        await p.Wait(model+".contextChoices?.some(c=>c.function==="+J(function)+")");
        int index=(await p.Eval(model+".contextChoices.findIndex(c=>c.function==="+J(function)+")")).I();
        await p.Fill(Q("#mcp-context"),index.ToString());
        await p.PointerClick(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
        string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
        Task<JsonNode> Stage(object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},fail);
        async Task<JsonArray> Find()=>(await client.Tool("workspace_changes",new{scopeId,projectId,example,query="Measure"}))["workshop"]!.AsArray();
        var leaf=(await client.Tool("workspace_inspect",new{scopeId,projectId,id=projectView}))["projectView"]!;
        That(leaf["renderer"].S()=="base-ui-grid"&&leaf["target"].S()==example&&leaf["binding"]?["output"].S()=="Count"&&
            leaf["binding"]!["resultSource"].S()=="bonus"&&leaf["binding"]!["readouts"]![0].S()=="$return"&&(await Find()).Count==0,
            "Project binding or lifetime changed "+leaf);
        var spec=leaf["binding"]!;
        var request=new{operation="requestWorkshop",actionId=old,projectView};
        await Stage(request,true);
        await p.Click(Q("#build"));await job(host,p,"build");
        var grant=await Stage(new{operation="registerContext",owner=spec["owner"].S(),function=spec["function"].S(),
            provider=spec["provider"].S(),signature=spec["signature"].S(),target,revision});
        var offer=request with{actionId=grant["actionId"].S()};
        await Stage(offer with{projectView=example},true);
        await Stage(offer);await p.Wait(Q("[data-workshop-approve]"));
        That((await Find()).Count==0,"Published without audience approval");
        await p.Fill(Q("[data-audience]"),"helpers");
        await p.PointerClick(Q("[data-workshop-approve]"));await p.Wait(Q("[data-workshop-withdraw]"));
        var copy=await Stage((await Find()).Single()!["registration"]!);
        string actionId=copy["actionId"].S(),viewId=copy["viewId"].S();
        var command=(await client.Tool("workspace_changes",new{scopeId,projectId,example,actionId,viewId}))["action"]!;
        command["inputs"]!["delta"]=-1;
        string requestId=(await Stage(command))["requestId"].S();
        string accept=Q("[data-action-request='"+requestId+"'] [data-accept=true]");
        await p.Wait(accept);await p.PointerClick(accept);await job(host,p,"context");
        var receipt=await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId});
        That(receipt["value"].I()==count-1&&receipt["outputs"]!["bonus"].I()==2*count+1,"Restored command read a draft");
        await p.PointerClick(Q("[data-workshop-withdraw]"));await p.Wait("!"+Q("[data-workshop-withdraw]"));
        await Stage(command,true);
        Console.WriteLine($"WORKSHOP restart: no grant, inspect + approved context, audience, invoke {count} -> {count-1}/{2*count+1}, withdrawal");
    }

    async Task Workshop(HomeHost host,Page p,Func<HomeHost,Page,string,Task<string>> job,NativeMcpClient author,
        string instances,string scopeId,string tool,string editor,string example,string store)
    {
        const string projectId="shared",model="editors.get('shared')";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Frame(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var peer=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:McpEnvironment()));
        await peer.Initialize();var engines=await peer.Tool("confectory_instances",new{});
        await peer.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        Task<JsonNode> Stage(NativeMcpClient client,object action,bool fail=false)=>client.Tool("workspace_stage",new{scopeId,projectId,action},fail);
        async Task<JsonArray> Find(NativeMcpClient client,string query="작업실")=>
            (await client.Tool("workspace_changes",new{scopeId,projectId,example,query}))["workshop"]!.AsArray();
        var proposal=new{operation="requestWorkshop",actionId=tool,viewId=editor,label="작업실 합산"};
        var preview=await author.Tool("workspace_changes",new{scopeId,projectId,actionId=tool,preview=proposal});
        That(preview["valid"]!.GetValue<bool>()&&(await Find(peer)).Count==0,"Preview published a command");
        await Stage(peer,proposal,true);
        if(!(await p.Eval(model+".mcpOpen"))!.GetValue<bool>())await p.Click(Q("#mcp-toggle"));
        string approve=Q("[data-workshop-approve]"),remove=Q("[data-workshop-withdraw]");
        await Stage(author,proposal);await p.Wait(approve);
        await Stage(author,proposal,true);
        await p.PointerClick(Q("[data-workshop-decline]"));await p.Wait("!"+approve);
        That((await Find(peer)).Count==0,"Rejected command visible");
        await Stage(author,proposal);await p.Wait(approve);
        await p.PointerClick(approve);await p.Wait(remove);
        That((await Find(peer)).Count==0,"Owner-only command visible");
        await p.PointerClick(remove);await p.Wait("!"+remove);
        var code=(await Stage(peer,new{operation="requestPair"}))["pairCode"].S();
        await Stage(author,proposal);await p.Wait(approve);
        await p.Fill(Q("[data-audience]"),"one");
        await p.Fill(Q("[data-recipient]"),code);
        await p.Wait("!"+approve+".disabled");
        await p.PointerClick(approve);await p.Wait(remove);
        await p.Fill(Q("#workshop-filter"),"other");await p.Wait(Q("#workshop-list article")+".hidden");
        await p.Fill(Q("#workshop-filter"),"Measure Count");await p.Wait("!"+Q("#workshop-list article")+".hidden");
        await p.Hover(remove);await p.Capture(Path.Combine(tools.Evidence,"workshop-review.png"));
        var catalog=await Find(peer,"Measure Count");
        That(catalog.Count==1&&(await Find(author)).Count==0&&(await Find(peer,"absent")).Count==0,"Audience or search mismatch");
        var row=catalog.Single()!;
        That(row["declaration"]!["layout"].S()=="base-ui-grid","Shared layout lost");
        That(row["registration"]!["example"].S()==example&&row["declaration"]!["example"]==null,"Unexpected object exposure");
        foreach(var hidden in new[]{editor,tool,"기본값","계산","987654",code})
            That(!catalog.ToJsonString(System.Text.Json.JsonSerializerOptions.Web).Contains(hidden),"Private editor data disclosed");
        var install=row["registration"]!.AsObject();
        await Stage(author,install,true);
        var stale=install.DeepClone();stale["revision"]=2;await Stage(peer,stale,true);
        var copy=await Stage(peer,install);
        string actionId=copy["actionId"].S(),viewId=copy["viewId"].S();
        That(actionId!=tool&&viewId!=editor,"Borrowed a private handle");
        await author.Tool("workspace_changes",new{scopeId,projectId,actionId},true);
        await Stage(peer,proposal with{actionId=actionId,viewId=viewId},true);
        var chat=copy["chatProposal"]!;
        That(!(await Stage(peer,chat))["installed"]!.GetValue<bool>(),"Panel auto-installed");
        await p.Click(Q("#mcp-panel-close"));await p.Click(Q("#helper-toggle"));await p.Click(Q("#helper-start"));
        var panel=Q("[data-chat-command=approve-panel]");
        await p.Wait(panel,120);await p.PointerClick(panel);await p.Wait(Q("[data-chat-field=n]"));
        await p.Fill(Q("[data-chat-field=n]"),"987654");
        await p.Click(Q("#helper-panel-close"));
        Console.WriteLine("WORKSHOP separate recipient, private form and approved chat, owner-only excluded");
        await p.Fill(Frame(Q("#catalog-search")),example);
        string button=Q("[data-context-for='"+example+"']");
        await p.Wait(Frame("!!"+button));await p.Click(Frame(button));
        var menu=Q("[data-workshop-menu]");
        await p.Wait(Frame(menu+"?.textContent.includes('작업실 합산')"));
        await p.Capture(Path.Combine(tools.Evidence,"workshop-finder.png"));
        await FlowPointer(p,Frame(menu),"workshop command");
        var obj=Q("[data-helper-object='"+example+"']");
        await p.Wait(Frame(obj+"!=null"));
        That(!(await p.Eval(Frame("!!"+obj+".querySelector('[data-review-chat]')")))!.GetValue<bool>(),"Leaked cross-chat handoff");
        await CheckBoundView(p,Frame,obj,example,"base-ui-grid");
        string delta=Frame(obj+".querySelector('[data-helper-input=delta]')");
        await p.PointerClick(Q("#logs-toggle"));
        if((await p.Eval("$('logs').hidden"))!.GetValue<bool>())await FlowPointer(p,Frame(Q("#tab-logs")),"workshop Logs");
        await p.Wait("$('logs').hidden&&"+Frame("$('tab-logs').getAttribute('aria-pressed')==='true'&&$('chat-preview').offsetHeight>0&&$('chat-preview').textContent.length>0"));
        await FlowPointer(p,delta,"bound input next to folded Logs");
        await p.Fill(delta,"-5");
        await p.Capture(Path.Combine(tools.Evidence,"workshop-short.png"));
        await p.Viewport(1380,940);
        await p.Wait("!$('logs').hidden&&$('job-list').childElementCount>0&&"+Frame("$('chat-preview').hidden&&"+obj+".clientHeight>120"));
        await p.Eval(Frame(obj+".scrollTop=0"));
        await p.Capture(Path.Combine(tools.Evidence,"workshop-grid.png"));
        await FlowPointer(p,Frame(obj+".querySelector('[data-helper-run]')"),"invoke workshop function");await job(host,p,"context");
        await p.Wait(Frame(obj+".textContent.includes('bonus · 반환값 9')"));
        await FlowPointer(p,Frame(obj+".querySelector('[data-helper-apply]')"),"apply reviewed output");
        string count="documents.get("+J(example)+").fields.get('Count')";
        await p.Wait(Frame(count+".dirty&&"+count+".input.value==='9'"));
        var matches=(await peer.Tool("workspace_list",new{scopeId,projectId,objectName=example.Split("::").Last()}))["matches"]!.AsArray();
        var destination=matches.Single(row=>row!["id"].S()==example)!["id"].S();
        await VisitDocument(peer,scopeId,destination);
        await VisitDocument(peer,scopeId,destination);
        await p.Wait(Frame("windows.has("+J(example)+")&&"+count+".dirty&&"+count+".input.value==='9'"));
        That((await p.Eval(Frame("document.querySelectorAll('[data-helper-object=\""+example+"\"]').length"))).I()==1,
            "Opening a document duplicated the private editor");
        await p.Capture(Path.Combine(tools.Evidence,"document-draft.png"));
        Console.WriteLine("DOCUMENT scoped search and return to dirty object, no private editor duplication");
        var cmd=(await peer.Tool("workspace_changes",new{scopeId,projectId,actionId,viewId,example}))["action"]!;
        cmd["inputs"]!["delta"]=-1;
        var call=(await Stage(peer,cmd))["requestId"].S();
        Task<JsonNode> Receipt()=>peer.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId=call});
        That((await Receipt())["status"].S()=="pending","Skipped operator review");
        await p.Click(Q("#mcp-toggle"));
        var accept=Q("[data-action-request='"+call+"'] [data-accept=true]");
        await p.Wait(accept);await p.PointerClick(accept);await job(host,p,"context");
        var result=await Receipt();
        That(result["value"].I()==1&&result["outputs"]!["bonus"].I()==5&&result["inputs"]![0]!["value"].I()==2,"Draft read by peer");
        await p.Wait(remove);await p.PointerClick(remove);await p.Wait("!"+remove);
        await Stage(peer,cmd,true);await Stage(peer,install,true);
        await peer.Tool("workspace_changes",new{scopeId,projectId,actionId},true);
        That((await Find(peer)).Count==0,"Revoked editor stayed live");
        That((await p.Eval(Frame(count+".dirty&&"+count+".input.value==='9'")))!.GetValue<bool>()&&Frames(store).Count==3,"Lost draft or wrote project");
        Console.WriteLine("WORKSHOP Finder bonus=9 draft, peer confirmed 2 -> 1/5, grant withdrawn, no revision");
    }
}
