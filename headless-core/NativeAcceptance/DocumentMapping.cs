using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task MappingFixture(string source){
        await tools.Emit(source,"--emit-overlay-imported-call-fixture");
        var graph=Parse(File.ReadAllText(Path.Combine(source,"call.graph.json")));
        foreach(string id in new[]{"second","first"}){
            var node=graph["nodes"]![0]!.DeepClone();node["id"]=id;
            node["arguments"]!["provided"]!["constant"]=id=="first"?2:3;
            graph["nodes"]!.AsArray().Insert(0,node);
            graph["edges"]!.AsArray().Insert(0,new JsonObject{["from"]=id,["port"]="next",["to"]=graph["entry"]!.DeepClone()});
            graph["entry"]=id;
        }
        Write(source,"call.graph.json",graph.ToJsonString());
        string native=OperatingSystem.IsLinux()?"linux":"windows";
        Append(source,"project.cproj","target "+native+" Confectory.Build.DotNet::"+(native=="linux"?"Linux":"Portable")+";");
        Append(source,"bonus-body.celem","body "+native+" \"special.csbody\";");
        Write(source,"special.csbody","count=amount+10; return amount+2;");
    }

    async Task MappingHome(string source,string store,string config,Func<HomeHost,Task<Page>> open,Func<Page,string,Task> find)
    {
        const string projectId="shared",model="editors.get('shared')";
        string graph=Id("StartBody"),provider=Id("BonusBody"),native=OperatingSystem.IsLinux()?"linux":"windows";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Item(string id)=>In(Q("[data-region='"+id+"']"));
        string Pin(string key)=>In(Q("[data-region-pin][data-port='"+key+"']"));
        string Setting(string css)=>In("windows.get("+J(provider)+")?.card.querySelector("+J(css)+")");
        async Task Run(HomeHost host,Page p,string target,string expected){
            await p.Wait(model+".target==="+J(target)+"&&!"+Q("#run")+".disabled");
            await p.Click(Q("#run"));
            var job=model+".jobs.find(j=>j.state==='awaiting-approval')";
            await p.Wait(job,90);
            string id=(await p.Eval(job+".id")).S();var review=await host.Review(id);
            That(review["target"].S()==target&&review["revision"].I()==4,"Stale target");
            await host.Command("approve "+id+" "+review["approval"].S());
            await p.Wait("finalJobLogs.has("+J(id)+")",120);
            string output=(await p.Eval("jobLogs.get("+J(id)+")")).S().Trim();
            That(output==expected,"Expected "+expected+" got "+output+" "+host.FailureReason(id));
            Console.WriteLine("MAPPING "+target+" "+output);
        }
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await open(host)){
            await find(p,graph);
            var marker=In(Page.State(graph,BlueprintMarker));
            async Task Saved(int n,int size){
                try{await p.Wait(model+".info.revision==="+n+"&&!"+marker+".pending&&"+In(Page.State(graph,"$graph"))+".saved.graph.nodes.length==="+size,12);}
                catch{Console.WriteLine("MAPPING state "+await p.Eval("["+model+".info.revision,"+marker+"?.state.textContent,"+marker+"?.input.value]"));throw;}
                That(Frames(store).Count==n&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1,"Split change");
            }
            await p.Wait(Item("extract")+"&&!"+Item("extract")+".hidden");
            await FlowPointer(p,Item("extract"),"declare");
            await p.Fill(Item("source"),"first");await p.Fill(Item("end"),"0");
            await p.Fill(Item("name"),"Score");
            await FlowPointer(p,Item("save"),"save region");await Saved(1,4);
            await p.Wait("!"+Item("replace")+".hidden");await FlowPointer(p,Item("replace"),"replace");
            try{await p.Wait(Pin("first.provided"),4);}
            catch{Console.WriteLine("Mapping dialog "+await p.Eval(In("document.querySelector('[data-region-editor]')?.outerHTML"))+" field "+await p.Eval(marker+".saved.replacements"));throw;}
            await p.Fill(Pin("first.provided"),"invoke.provided");
            await p.Fill(Pin("second.provided"),"first");
            await p.Fill(Pin("invoke"),"second");await p.Fill(Pin("invoke.reported"),"second");
            await p.Click(Item("save"));
            await p.Wait(In(Q("[data-region-editor] output"))+".textContent.includes('서로 다른')");
            That(Frames(store).Count==1,"Partial mapping saved");
            await p.Fill(Pin("invoke.reported"),"first.reported");
            await p.Capture(Path.Combine(tools.Evidence,"mapping.png"));
            await FlowPointer(p,Item("save"),"save replacement");await Saved(2,5);
            var committed=Parse(Frames(store).Last().Commit["Changes"]![0]!["Value"].S());
            await FlowPointer(p,Item("undo"),"undo replacement");await Saved(3,4);
            Console.WriteLine("MAPPING owner replace + atomic undo");
            string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
            await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",source+"-instances"],useTemp:true,interactive:true,environment:McpEnvironment()));
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!==null");
            await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
            string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            var list=await client.Tool("workspace_list",new{scopeId,projectId,wiring="region replace Score invoke"});
            var hit=list["matches"]!.AsArray().First(x=>x!["ports"]?["cell"].S()=="invoke")!;
            That(hit["ports"]!["inputs"]!.AsArray().Count==2&&hit["ports"]!["outputs"]!.AsArray().Count==2,"Missing port metadata");
            var changes=hit["proposal"]!["changes"]!;
            committed["version"]=Parse(changes[0]!["value"].S())["version"]!.DeepClone();
            Task<JsonNode> Stage(int revision,bool bad)=>client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},bad);
            var wrong=committed.DeepClone();wrong["inputs"]![0]="display";
            changes[0]!["value"]=wrong.ToJsonString();await Stage(3,true);
            wrong=committed.DeepClone();wrong["outputs"]![1]="first.nonexistent";
            changes[0]!["value"]=wrong.ToJsonString();await Stage(3,true);
            changes[0]!["value"]=committed.ToJsonString();
            string task=(await Stage(3,false))["task"].S();
            await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
            await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
            await p.Fill(Q("#mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
            That(Frames(store).Count==3,"Premature write");
            await p.PointerClick(Q("#worker-approve"));await Saved(4,5);await Stage(3,true);
            await ReviewPanel(p,false);
            Console.WriteLine("MAPPING MCP approval + stale, forward and unknown port rejection");
        }
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await open(host)){
            await find(p,provider);
            await p.Fill(Q("#run-target"),"portable");
            await p.Click(Setting("[data-document-section=settings]"));
            try{await p.Wait(Setting("[data-build-body=portable] [data-switch-target]"),6);}
            catch{
                Console.WriteLine("Target state "+await p.Eval(In("[homeBodyTarget,homeBodyOptions,document.querySelector('[data-build-body]')?.outerHTML]")));
                Console.WriteLine("Home target "+await p.Eval("["+model+".target,"+model+".info.runnableTargets]"));
                throw;
            }
            await Run(host,p,"portable","4/7");
            await p.Fill(Setting("[data-document-target]"),native);
            await FlowPointer(p,Setting("[data-switch-target]"),"switch implementation");
            await p.Wait(Setting("[data-build-body="+native+"] [data-build-region=selected]"));
            await Run(host,p,native,"6/17");
            await FlowPointer(p,Setting("[data-compare-targets]"),"compare");
            await p.Wait(Q("#target-results")+"?.textContent.includes('처음 다른 줄')");
            var visible=(await p.Eval(Q("#target-results")+".textContent")).S();
            That(visible.Contains("4/7")&&visible.Contains("6/17")&&Frames(store).Count==4,"Missing execution comparison");
            await p.Capture(Path.Combine(tools.Evidence,"comparison.png"));
        }
        pass("Home mapped replacement, named output, MCP approval, Undo, restart, target comparison");
    }
    const string BlueprintMarker="$cell-relocate";
}
