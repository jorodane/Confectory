using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static async Task<string> TransferChoice(Page page,string graph,string op,string source="",string lane="",string from="")
    {
        string state=Page.State(graph,"$scope-transfer");
        string select="[..."+state+".input.options].map(o=>o.value).find(v=>{try{const c=JSON.parse(v);return c.op==="+J(op)+"&&c.source==="+J(source)+"&&c.lane==="+J(lane)+"&&c.from==="+J(from)+"&&c.version==="+state+".saved.version}catch{return false}})";
        await page.Wait(select+"!==undefined");return (await page.Eval(select)).S();
    }
    public async Task BranchTransfer()
    {
        string source=Path.Combine(tools.Root,"branch-transfer"),store=source+"-store",graph=Id("FirstBody"),marker="$scope-transfer";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string cell="windows.get("+J(graph)+").card.querySelector('[data-cell-id=yes] [data-cell-drag=move]')";
        string dest="windows.get("+J(graph)+").card.querySelector('[data-edge-from=after][data-edge-to=\"exit:return\"][data-port=next]')";
        async Task Run(bool caseFirst,bool yes)
        {
            var compiled=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                var native=JsonNode.Parse(File.ReadAllText(Path.Combine(compiled["output"].S(),"alpha","graph.json")))!;
                That(Node(native,"yes")["icon"]!.S()=="★","Stable native branch move icon lost in reconstruction");
                string output=compiled["stdout"].S();int a=output.IndexOf("switch-after",StringComparison.Ordinal),b=output.IndexOf("switch-yes",StringComparison.Ordinal);
                That(a>=0&&!output.Contains("switch-no",StringComparison.Ordinal)&&(yes?(caseFirst?b>=0&&b<a:b>a):b<0),"Native transferred lane output: "+output);
            }
            finally{DeleteBuild(compiled,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await p.Viewport(1900,2600);
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await p.Fill("document.querySelector('#workspace-mode')","grid");
            await p.Save(graph,"$node-icon:yes","★","★");await r.Confirm(graph,"$node-icon:yes","★");
            await Monitor(p);await Monitor(q);
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string move=await TransferChoice(p,graph,"move","yes","root-after","after");
            await p.Wait(cell+"?.hidden===false&&"+dest+"!==null");
            int before=Frames(store).Count;
            await p.PointerDragTo(cell,dest);
            await p.Wait(Page.State(graph,marker)+".dirty&&"+Page.State(graph,marker)+".input.value==="+J(move));
            That(Frames(store).Count==before&&(await p.Eval("recorded.length===0"))!.GetValue<bool>(),"Drag sent data or committed");
            await q.Fill(Page.State(graph,"$node-icon:yes")+".input","◆");
            await Rebut(p,q,graph,marker,graph,marker,store);await q.Button(graph,"$node-icon:yes","초안 취소");
            await q.Input(graph,"node:yes",LogBody("private peer"));
            await Rebut(p,q,graph,marker,graph,marker,store);await q.Button(graph,"node:yes","초안 취소");
            var invalid=Parse(move).AsObject();invalid["source"]="choose";
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Native scope transfer is incompatible; draft retained",409);
            await p.Button(graph,marker);await r.Confirm(graph,marker,move);
            var native=await Graph(r,graph,"$graph",2);
            await r.Confirm(graph,"$node-icon:yes","★");
            That(Node(native,"yes")["branchOwner"] is null&&native["edges"]!.AsArray().Any(e=>e?["from"].S()=="after"&&e["to"].S()=="yes"),"Root transfer lost original identity or exact execution edge");
            await ProposeRefusal(p,graph,marker,0,409);
            await p.Wait(Page.State(graph,"$route:choose:case:yes")+".input.disabled");
            await ProposeRefusal(p,graph,"$route:choose:case:yes",0,409,"mixed_topology_active");
            await p.Save(graph,"node:yes",LogBody("switch-yes")+" // latest",LogBody("switch-yes")+" // latest");
            await TargetOnly(p);Same(source,original);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Scope transfer Save used original/compiler/DLL");
            }
        }
        Directory.Move(source,source+"-offline");await Run(false,true);
        var lowered=await tools.Probe("--lower-overlay-blueprint-test",store,Frames(store).Count.ToString(),graph);
        That(lowered["nodes"]!.AsArray().Any(node=>node.S()=="yes"),"Native lowered transfer omitted original identity");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,"node:yes",LogBody("switch-yes")+" // latest");
            string back=await TransferChoice(p,graph,"move","yes","case:yes","choose");
            await p.Save(graph,marker,back,back);
            That(Node(await Graph(p,graph,"$graph",3),"yes")["branchOwner"].S()=="choose","Root to case identity");
            string undo=await TransferChoice(p,graph,"undo");await p.Save(graph,marker,undo,undo);
            undo=await TransferChoice(p,graph,"undo");await p.Save(graph,marker,undo,undo);
            await p.Wait(Page.State(graph,"$route:choose:case:yes")+".input.disabled===false");
            string other=await TransferChoice(p,graph,"move","yes","case:no","choose");
            await p.Viewport(1900,2600);await p.Fill("document.querySelector('#workspace-mode')","grid");
            string row="windows.get("+J(graph)+").card";
            string tab=row+".querySelector('[data-branch-port=\"case:no\"]')";
            string otherDest=row+".querySelector('[data-edge-from=choose][data-edge-to=no][data-port=\"case:no\"]')";
            await p.Wait(cell+"?.hidden===false&&"+tab+"!==null");
            await p.PointerDragViaTab(cell,tab,otherDest);
            await p.Wait(Page.State(graph,marker)+".dirty&&"+Page.State(graph,marker)+".input.value==="+J(other));
            await p.Button(graph,marker);await p.Confirm(graph,marker,other);
            That(Node(await Graph(p,graph,"$graph",6),"yes")["branchOwner"].S()=="choose","Case transfer lost ownership");
        }
        await Run(false,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            string undo=await TransferChoice(p,graph,"undo");await p.Save(graph,marker,undo,undo);
            await p.Confirm(graph,"node:yes",LogBody("switch-yes")+" // latest");
        }
        await Run(true,true);Same(source+"-offline",original);
        That(Frames(store).Where(frame=>frame.Commit["Changes"]![0]!["Target"]!["FieldId"].S()==marker).All(frame=>frame.Commit["Changes"]!.AsArray().Count==1),"Scope transfers and grouped Undo are single receipts");
        pass("native root/case and case/case transfers, actual pointer drag local draft, stable body and icon identity, dependency-authorized native rebind, peer rebuttal/stale and source-offline grouped Undo and Build");
    }
}
