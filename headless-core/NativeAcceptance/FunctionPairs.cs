using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task FunctionPairs()
    {
        string source=Path.Combine(tools.Root,"function-pairs"),store=source+"-store",config=source+".json",instances=source+"-instances";
        const string projectId="shared",model="editors.get('shared')";
        string native=OperatingSystem.IsLinux()?"linux":"windows",function=Id("Bonus"),provider=Id("BonusBody"),owner=Id("Actionowner");
        await tools.Emit(source);
        Append(source,"project.cproj","target "+native+" Confectory.Build.DotNet::"+(native=="linux"?"Linux":"Portable")+"; element Actionowner object \"owner.celem\"; always "+owner+";");
        Write(source,"owner.celem",$"object {owner} {{ use schema {Id("OtherSchema")}; data Name = \"Tool\"; data Flag = false; value editorContextMenu = true; provide {function} with {provider}; }}");
        Write(source,"bonus.celem",$"function {function} (int units) -> int {{ provide {function} with {provider}; }}");
        Write(source,"bonus-body.celem",$"implementation {provider} for {function} (int units) -> int {{ body common \"bonus.csbody\"; body {native} \"special.csbody\"; }}");
        Write(source,"bonus.csbody","return units+1;");Write(source,"special.csbody","return units+4;");
        Write(source,"start-body.celem",File.ReadAllText(Path.Combine(source,"start-body.celem")).Replace("as Bonus ()","as Bonus (int)"));
        Write(source,"start.csbody","Console.WriteLine(\"entry only\");return 0;");
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        string secret=Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string hash=Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(secret))).ToLowerInvariant();
        File.WriteAllText(config,J(new{mcpInstances=instances,projects=new[]{new{id=projectId,label="Function results",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,collaborationOwnerHash=hash}}}));
        var env=McpEnvironment();
        await using var host=await StartHome(config,traceLinux:false,environment:env);
        await host.ParticipantReply("owner shared "+secret,true);
        await using var p=await browser.NewPage(host.Url);await p.Viewport(2050,1140);
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string E(string css)=>In(Q(css));
        await p.Fill(Q("#home-token"),host.Token);await p.Click(Q("#home-connect"));await p.Wait("!document.querySelector('#catalog').hidden");
        await p.Click(Q("[data-open-project=shared]"));await p.Wait(model+"?.ready===true");
        if((await p.Eval(E("#finder")+".hidden"))!.GetValue<bool>())await p.Click(E("#finder-toggle"));
        await p.Fill(E("#catalog-search"),"BonusBody");await p.Click(E("[data-browse-id='"+provider+"']"));
        await p.Click(E("[data-document-section=settings]"));
        async Task Run(string target,bool helper,bool build=false){
            string pending=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(pending,65);var job=(await p.Eval(pending+".id")).S();var review=await host.Review(job);
            That(review["target"].S()==target&&review["helperAction"]!.GetValue<bool>()==helper&&
                (build?review["context"]==null:review["context"]!["function"].S()==function),"Wrong review");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait("finalJobLogs.has("+J(job)+")",130);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Function failed "+host.FailureReason(job));
        }
        async Task Call(string target,int value){
            await p.Fill(Q("#run-target"),target);
            await p.Click(E("[data-build-body="+target+"] [data-function-inputs]"));
            await p.Fill(E("[data-context-input=units]"),value.ToString());await p.Click(E("#context-invoke"));
            await Run(target,false);
        }
        await Call("portable",7);await Call(native,3);
        await p.Click(E("[data-function-results]"));
        await p.Wait(Q("#function-results")+"?.querySelectorAll('[data-function-target]').length===1");
        await p.Click(Q("#function-results button"));
        await Call(native,7);
        await FlowPointer(p,E("[data-function-results]"),"compare typed calls");
        await p.Wait(Q("#function-results")+"?.textContent.includes('반환값이 다릅니다')");
        foreach(var (key,body,value) in new[]{("portable","공통","8"),(native,"전용","11")}){
            var area=Q("[data-function-target="+key+"]");
            That((await p.Eval(area+".querySelector('pre').textContent")).S()==value&&(await p.Eval(area+".textContent")).S().Contains(body),"Wrong selected body or typed return");
        }
        await p.Capture(Path.Combine(tools.Evidence,"function-pair.png"));await p.Click(Q("#function-results button"));
        Console.WriteLine("PAIR owner same inputs only, common 8 / dedicated 11");
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",instances],useTemp:true,interactive:true,environment:env));
        await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
        await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
        await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!==null");
        foreach(string key in new[]{"readonly","share-status","actions","context-list"})await p.Click(Q("#mcp-"+key));
        await p.Wait(Q("#mcp-context")+".options.length===2",8);
        await p.Fill(Q("#mcp-context"),"0");await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
        string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
        var loan=await client.Tool("workspace_changes",new{scopeId,projectId,contextAction=true});
        Task<JsonNode> Stage(object action)=>client.Tool("workspace_stage",new{scopeId,projectId,action});
        async Task<(string Action,string Call)> Invoke(string target,int value){
            await p.Fill(Q("#run-target"),target);await p.Click(Q("#build"));await Run(target,false,true);
            string actionId=(await Stage(new{operation="registerContext",owner,function,provider,signature=loan["signature"].S(),revision=0,target}))["actionId"].S();
            string requestId=(await Stage(new{operation="invoke",actionId,inputs=new{units=value}}))["requestId"].S();
            That((await client.Tool("workspace_changes",new{scopeId,projectId,actionId,requestId}))["status"].S()=="pending","Skipped helper approval");
            await p.Click(Q("#mcp-invocations [data-action-request='"+requestId+"'] [data-accept=true]"));
            await Run(target,true);return(actionId,requestId);
        }
        var left=await Invoke("portable",7);var right=await Invoke(native,7);
        Task<JsonNode> Compare(string id,bool error=false)=>client.Tool("workspace_changes",new{scopeId,projectId,actionId=left.Action,requestId=left.Call,compareRequestId=id},error);
        await Compare(left.Call,true);
        var result=await Compare(right.Call);
        That(!result["equal"]!.GetValue<bool>()&&result["left"]!["value"].I()==8&&result["right"]!["value"].I()==11&&
            result["right"]!["selectedBody"].S()==native&&result["left"]!["selectedBody"].S()=="common","Wrong MCP comparison");
        await p.Click(Q("#mcp-revoke"));await p.Wait("!"+model+".mcpState.active");await Compare(right.Call,true);
        Same(source,original);That(Frames(store).Count==0,"Function comparison wrote a revision");
        pass("Owner and granted MCP typed function results by selected body, matching calls only, revoke");
    }
}
