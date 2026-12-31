using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpRewire()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true,rewire:true);
    async Task RestoreFirst(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review,string draft,string actionId)
    {
        const string projectId="shared";
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        JsonNode Link(JsonNode w)=>w["compositions"]!.AsArray().Single(x=>x!["id"].S()==ChainId)!;
        var before=await Widget();
        var link=Link(before);
        async Task<bool> Current()=>(await client.Tool("workspace_changes",new{scopeId,projectId,actionId}))["current"]!.GetValue<bool>();
        That(await Current()&&link["uses"]!.AsArray().Count==2,"Missing live Action and callers");
        var proposal=await client.Tool("workspace_stage_function",new{scopeId,projectId,revision=12,site=BoardId,name="Combine",function=ChainId,
            signature=link["signature"].S(),type="int",calls=link["previous"]!.DeepClone()});
        await review(proposal["task"].S(),true);
        That(await Current()&&Frames(store).Count==12,"Proposal invalidated active action");
        await p.Click("document.getElementById('worker-approve')");
        await p.Wait("editors.get('shared').info.revision===13");
        var after=await Widget();
        That(!await Current()&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==2&&
            JsonNode.DeepEquals(before["controls"],after["controls"])&&JsonNode.DeepEquals(link["previous"],Link(after)["calls"])&&
            Link(after)["signature"].S()==link["signature"].S()&&
            (await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Revision isolation");
        Console.WriteLine("REWIRE r13 reviewed Boost replaces Triple, two callers intact, old execution grant stale");
    }
    async Task<string> EditCalls(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review,string draft)
    {
        const string projectId="shared",model="editors.get('shared')",other="Blank.Panel::Widget__More",triple="Blank.Panel::Triple";
        string UI(string id)=>"document.getElementById("+J(id)+")";
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        JsonNode Fn(string id)=>spec["functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonNode Control(string screen)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==screen+"__Left")!;
        JsonNode Connection()=>spec["compositions"]!.AsArray().Single(x=>x!["id"].S()==ChainId)!;
        async Task Accept(JsonNode proposal,int rev){
            await review(proposal["task"].S(),true);await p.Click(UI("worker-approve"));
            try{await p.Wait(model+".info.revision==="+rev);}
            catch{Console.WriteLine("REWIRE approval "+await p.Eval(UI("worker-review-status")+".textContent"));throw;}
            That(Frames(store).Count==rev,"Wrong group");
        }
        await Accept(await client.Tool("workspace_stage_screen",new{scopeId,projectId,revision=7,root=BoardId,id="More",title="Board",initial=8,
            buttons=new[]{new{id="Left",key="Enter",label="안쪽",function="Blank.Panel::Boost"},
                new{id="Right",key="Space",label="돌아가기",function=triple}}}),8);
        spec=await Widget();
        object Link(string page,string dest){
            var call=Control(BoardId)["binding"]!.DeepClone();call["next"]=dest;
            return new{id=page+"__Left",field="Action",version=Control(page)["version"].I(),value=call};
        }
        await Accept(await client.Tool("workspace_stage",new{scopeId,projectId,revision=8,changes=new[]{Link(BoardId,other),Link(other,BoardId)}}),9);
        spec=await Widget();
        var sig=Fn(ChainId)["signature"].S();
        var before=spec["controls"]!.DeepClone();
        That(Connection()["uses"]!.AsArray().Count==2&&Connection()["cells"]![1]!["pins"]!["n"]!["node"].S()=="first","Missing confirmed consumers");
        Task<JsonNode> Stage(int revision,bool reject=true,string pack=MathId,string version="1",string pin="n",string? abi=null,string project="shared")=>
            client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision,site=BoardId,name="Combine",function=ChainId,signature=abi??sig,type="int",
                calls=new object[]{new{id=triple,signature=Fn(triple)["signature"].S()},new{id=pack,signature=Fn(MathId)["signature"].S(),packVersion=version,input=pin}}},reject);
        await Stage(8);await Stage(9,pack:"Test.Idle::Boost");await Stage(9,version:"2");await Stage(9,abi:"(bool a0) -> int");
        await Stage(9,pin:"missing");await Stage(9,project:"elsewhere");await Stage(9,pack:FlipId);
        var cancel=await Stage(9,false);
        await review(cancel["task"].S(),true);await p.Click(UI("worker-reject"));await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel["task"].S())+"&&x.rejected)");
        var stale=await Stage(9,false);
        Console.WriteLine("REWIRE confirmed two independent callers, rejected ABI, target, pin, pack, project, expired and cancel");
        string cell=Page.State(ChainId+"_Body","$graph");
        string button=ChainInside(cell+".row.blueprintUI.chain");
        async Task Dialog(){
            await p.Click(button);
            try{await p.Wait(ChainInside("$('chain-input')?.value"));}
            catch{Console.WriteLine("REWIRE dialog "+await p.Eval(ChainInside("$('chain-editor')?.innerText")));throw;}
        }
        await Dialog();await p.Fill(ChainInside(UI("chain-first")),triple);await p.Click(ChainInside(UI("chain-cancel")));
        That(Frames(store).Count==9,"Cancelled owner draft saved");
        async Task Save(string id,int rev){
            await p.Click(ChainInside(UI(id)));
            try{await p.Wait(model+".info.revision==="+rev+"&&"+ChainInside("!$('chain-editor')&&"+cell+".saved.version==="+(rev-8)));}
            catch{Console.WriteLine("REWIRE save "+await p.Eval(ChainInside("[$('chain-editor')?.innerText,"+cell+".saved.version]")));throw;}
            var commit=Frames(store).Last().Commit;
            That(commit["WorkerOrigin"]==null&&commit["Changes"]!.AsArray().Count==2,"Owner edit not atomic");
        }
        await Dialog();await p.Fill(ChainInside(UI("chain-input")),"delta");await Save("chain-save",10);
        spec=await Widget();
        That(Connection()["cells"]![1]!["pins"]!["delta"]!["node"].S()=="first"&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale edit or pin not changed");
        await Dialog();await Save("chain-undo",11);
        spec=await Widget();
        That(Connection()["calls"]![1]!["input"].S()=="n","Inverse lost original pin");
        var accepted=await Stage(11,false);
        await Accept(accepted,12);
        spec=await Widget();
        That(Connection()["cells"]![0]!["function"].S()==triple&&Fn(ChainId)["signature"].S()==sig&&JsonNode.DeepEquals(before,spec["controls"])&&
            (await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Caller, signature or draft changed");
        Console.WriteLine("REWIRE pin delta Save r10, stale, Undo r11, reviewed Triple r12; exact callers, ABI and private draft retained");
        return accepted["task"].S();
    }
}
