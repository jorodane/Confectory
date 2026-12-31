using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task RegionHome(string source,string store,string config,string graph,Func<HomeHost,Task<Page>> open,
        Func<Page,string,Task> find,Func<HomeHost,Page,int,int,Task> run)
    {
        const string projectId="shared",model="editors.get('shared')",marker="$cell-relocate";
        string In(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Q(string css)=>"document.querySelector("+J(css)+")";
        string Item(string id)=>In(Q("[data-region='"+id+"']"));
        string command=In(Page.State(graph,marker));
        string state=In(Page.State(graph,"$graph"));
        string seed=In(Page.State(graph,"node:seed"));
        string adapter=Path.Combine(tools.Repo,"targets/mcp-host/bin/Release/net10.0/Confectory.Mcp.dll");
        await using(var host=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await open(host)){
            await find(p,graph);
            async Task Saved(int n,int count){
                try{await p.Wait(model+".info.revision==="+n+"&&!"+command+".pending&&"+state+".saved.graph.nodes.length==="+count,12);}
                catch{Console.WriteLine("REGION state "+await p.Eval("["+model+".info.revision,"+command+"?.state.textContent,"+command+"?.input.value,"+state+"?.saved.graph.nodes.length]"));throw;}
                That(Frames(store).Count==n&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1,"Region receipt split");
            }
            await p.Wait(Item("extract")+"&&!"+Item("extract")+".hidden");
            await FlowPointer(p,Item("extract"),"extract in function document");
            await p.Fill(Item("source"),"seed");await p.Fill(Item("end"),"0");
            await p.Fill(Item("name"),"Twice");
            await p.Capture(Path.Combine(tools.Evidence,"region.png"));
            await FlowPointer(p,Item("save"),"save region");await Saved(1,4);
            await p.Wait("!"+Item("invoke")+".hidden");
            await FlowPointer(p,Item("invoke"),"reuse region");await p.Fill(Item("end"),"1");
            await FlowPointer(p,Item("save"),"pass return");await Saved(2,6);
            await run(host,p,2,7);
            await FlowPointer(p,Item("undo"),"undo invocation");await Saved(3,4);
            await FlowPointer(p,Item("undo"),"undo extraction");await Saved(4,4);
            Console.WriteLine("REGION direct declaration, chained invocation, 7 and atomic Undo");
            await using var client=new NativeMcpClient(tools.Start(tools.Dotnet,[adapter,"--instances",source+"-instances"],useTemp:true,interactive:true,environment:McpEnvironment()));
            await client.Initialize();var engines=await client.Tool("confectory_instances",new{});
            await client.Tool("confectory_connect",new{instanceId=engines["instances"]![0]!["instanceId"].S()});
            await p.Click(Q("#mcp-toggle"));await p.Wait(model+".mcpState!==null");
            await p.Click(Q("#mcp-readonly"));await p.Click(Q("#mcp-grant"));await p.Wait(model+".mcpState.active");
            string scopeId=(await client.Tool("confectory_status",new{}))["scope"]!["id"].S();
            async Task Review(int rev,string query){
                var list=await client.Tool("workspace_list",new{scopeId,projectId,wiring="region FirstBody "+query});
                var hit=list["matches"]!.AsArray().FirstOrDefault(x=>x!["kind"].S()=="region")??throw new InvalidOperationException("Missing region "+list);
                That(hit["contract"].S().Contains("seed(int x)")&&!hit.ToJsonString().Contains("return x"),"Expected contract only");
                var changes=hit["proposal"]!["changes"]!;
                Task<JsonNode> Stage(int revision,JsonNode changes,bool bad=false)=>client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},bad);
                var invalid=changes.DeepClone();invalid[0]!["value"]=changes[0]!["value"].S().Replace("seed","notPresent");
                await Stage(rev,invalid,true);
                string task=(await Stage(rev,changes))["task"].S();
                await p.Wait("!"+model+".mcpSending");await p.Click(Q("#mcp-refresh"));
                await p.Wait("!"+model+".mcpSending&&"+model+".mcpState.proposals.some(q=>q.task==="+J(task)+")");
                await p.Fill(Q("#mcp-proposals"),task);await OpenFreshReview(p,"mcp-review-open",task,model+".workerReview.native");
                That(Frames(store).Count==rev,"Review committed before owner approval");
                await p.PointerClick(Q("#worker-approve"));await Saved(rev+1,rev==4?4:6);
                await Stage(rev,changes,true);
            }
            await Review(4,"extract seed follow");await Review(5,"invoke seed.x follow assign");
            await ReviewPanel(p,false);
            await p.Fill(seed+".input","return x + 2;");await p.Click(seed+".save");await Saved(7,6);
            await run(host,p,7,9);
            Console.WriteLine("REGION approved twice, definition edit updated both invocations, ref/out retained");
        }
        await using(var again=await StartHome(config,traceLinux:false,environment:McpEnvironment()))
        await using(var p=await open(again)){
            await find(p,graph);
            await p.Wait(state+"?.saved.graph.nodes.length===6");
            await run(again,p,7,9);
        }
        pass("Home document extraction, return chaining, one-frame Undo, MCP region author/reuse, shared source and restart");
    }

    public async Task RegionContracts()
    {
        await RegionRun("receiver","--emit-overlay-native-property-fixture","Integrated.Property::EvaluateBody",
            "read","consume","exit:done","skip=-1\nfirst=2121\nfirst-live=21\nsecond-live=70\nwrong-owner-refused");
        await RegionRun("outputs","--emit-overlay-imported-call-fixture",Id("StartBody"),
            "invoke","display","exit:return","8/7\n8/7");
        await RegionRun("variant","--emit-overlay-local-serial-variants",Id("StartBody")+"#blueprint-linux",
            "result","","exit:return","linux-original\nregion variant\nlinux-original\nregion variant");
        pass("Local extraction keeps guarded receiver, live reference, imported named output and target-specific provider");
    }

    Task RegionAsync()
    {
        const string once="async-before\nasync-after\ncompletion-a\nasync-continuation";
        return RegionRun("async","--emit-overlay-native-async-fixture",Id("StartBody"),
            "task","continuation","exit:return",once+"\n"+once);
    }
    async Task RegionRun(string kind,string fixture,string graph,string start,string end,string exit,string expected)
    {
        string source=Path.Combine(tools.Root,"region-"+kind),store=source+"-store";
        bool variant=kind=="variant";
        if(variant)await tools.Emit(source);
        await tools.Emit(source,fixture);
        if(variant)Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        var original=Snapshot(source);var (digest,_)=await tools.Inspect(source,store);
        const string marker="$cell-relocate";
        await using(var server=await tools.Server(source,store,digest)){
            await using var p=await Login(server,"writerA");await p.Open(graph);
            if(variant){
                const string slot="insert:result:exit:return";
                var text=LogBody("region variant");
                await p.Save(graph,slot,text,text);
                string current=Page.State(graph,"$graph")+".saved.graph";
                await p.Wait(current+".nodes.length===2");
                end=Order((await p.Eval(current))!).Last();
            }
            string declaration=await RelocationChoice(p,graph,"extract",start,end,"Local_1");
            if(kind=="receiver"){
                await using var q=await Login(server,"writerB");await q.Open(graph);
                await q.Input(graph,"node:consume","return snapshot;");
                await p.Input(graph,marker,declaration);await Rebut(p,q,graph,marker,graph,marker,store);
                That((await q.Eval(Page.State(graph,"node:consume")+".dirty"))!.GetValue<bool>()&&Frames(store).Count==0,"Overlapping draft lost");
                await q.Button(graph,"node:consume","초안 취소");await p.Button(graph,marker);
                await p.Confirm(graph,marker,declaration);
            }else await p.Save(graph,marker,declaration,declaration);
            var invoke=await RelocationChoice(p,graph,"invoke","Local_1",end,exit);
            await p.Save(graph,marker,invoke,invoke);
        }
        Same(source,original);
        async Task Result(string target,string text){
            var result=await Build(store,variant?3:2,digest,target);
            try{
                var lines=result["stdout"].S().Trim().ReplaceLineEndings("\n");
                That(lines.Contains(text,StringComparison.Ordinal),"Region "+kind+" changed "+lines);
                Console.WriteLine("REGION "+kind+" "+target+" "+lines.Replace("\n"," → "));
            }finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await Result(variant?"linux":"portable",expected);
        if(variant)await Result("portable","common-original");
        if(kind=="async")pass("Native async region retained owned completion lane and continuation in both calls");
    }
}
