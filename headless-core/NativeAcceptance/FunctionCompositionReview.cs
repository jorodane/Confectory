using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string ChainId="Blank.Panel::Combine";
    public Task LocalMcpCompose()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,compose:true);
    static string ChainInside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
    static async Task CheckCombined(Page p,string value)
    {
        string obj=ChainId+"_Body";
        await p.Eval(ChainInside(Page.OpenAction(obj)));
        await p.Wait(ChainInside(Page.State(obj,"node:result")+"?.saved.value==="+J(value)));
        string graph=Page.State(obj,"$graph")+".saved.graph";
        await p.Wait(ChainInside(graph+"?.nodes?.some(n=>n.feature==="+J(MathId)+")&&"+graph+".nodes.some(n=>n.feature==='Blank.Panel::Boost')"));
    }
    async Task ComposeFunctions(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review,string draft)
    {
        const string projectId="shared",model="editors.get('shared')",local="Blank.Panel::Boost";
        string UI(string name)=>"document.getElementById("+J(name)+")";
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        JsonNode Fn(string id)=>spec["functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        async Task Accept(JsonNode proposal,int rev){
            await review(proposal["task"].S(),true);await p.Click(UI("worker-approve"));
            await p.Wait(model+".info.revision==="+rev+"||"+UI("worker-review-status")+".textContent.includes('거부')");
            That(Frames(store).Count==rev,"Approval failed "+(await p.Eval(UI("worker-review-status")+".textContent")).S());
        }
        string site=spec["compose"]!["site"].S();
        Task<JsonNode> Declare(bool reject=true,string name="Combine",string input="n",string pack=MathId,string version="1",string type="int",int revision=1,string project="shared")=>
            client.Tool("workspace_stage_function",new{scopeId,projectId=project,revision,site,name,type,
                calls=new object[]{new{id=local,signature=Fn(local)["signature"].S()},
                    new{id=pack,signature=Fn(pack==FlipId?FlipId:MathId)["signature"].S(),packVersion=version,input}}},reject);
        await Declare(name:"Boost");await Declare(input:"absent");await Declare(version:"2");await Declare(type:"bool");
        await Declare(project:"other");await Declare(pack:"Test.Idle::Boost");await Declare(input:"prior",pack:FlipId,type:"bool");
        await Declare(revision:0);
        Console.WriteLine("COMPOSE rejected duplicate, missing input, wrong pack version, type, foreign scope and stale");
        var cancelled=await Declare(false);
        await review(cancelled["task"].S(),true);await p.Click(UI("worker-reject"));
        await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancelled["task"].S())+"&&x.rejected)");
        That(Frames(store).Count==1,"Cancelled composition saved");
        var stale=await Declare(false,name:"Former");
        await Accept(await Declare(false),2);
        That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==5&&
            !(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale["task"].S()}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale proposal or partial commit");
        spec=await Widget();
        That(Fn(ChainId)["calls"]![1]!["input"].S()=="n"&&Fn(ChainId)["inputs"]![1]!["name"].S()=="b0","Missing chain");
        var impact=await client.Tool("workspace_list",new{scopeId,projectId,packs=true,pack="Test.Numeric",usage=true});
        That(impact["compositions"]!.AsArray().Any(x=>x!["caller"].S()==ChainId&&x["cell"].S()=="second"&&
            x["function"].S()==MathId),"Missing exact composed call "+impact);
        Console.WriteLine("IMPACT confirmed Test.Numeric public call in second cell of Combine");
        Console.WriteLine("COMPOSE approved r2 and read back two native calls");
        await CheckCombined(p,"return value;");
        string cell=Page.State(ChainId+"_Body","node:result");
        await p.Fill(ChainInside(cell+".input"),"return value + 1;");
        await p.Click(ChainInside(cell+".save"));
        await p.Wait(model+".info.revision===3&&"+ChainInside("!"+cell+".dirty"));
        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"User Save was reviewed");
        Console.WriteLine("COMPOSE owner Save result cell r3");
        await Accept(await client.Tool("workspace_stage_state",new{scopeId,projectId,revision=3,
            root=spec["createState"]!["root"].S(),id="Flag",label="조건",type="bool",initial=false}),4);
        async Task Wire(int revision){
            spec=await Widget();
            object Edit(string suffix,JsonObject value){
                string id=BoardId+"__"+suffix;
                return new{id,field="Action",version=spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!["version"].I(),value};
            }
            var chain=new JsonObject{["$ref"]=ChainId,["signature"]=Fn(ChainId)["signature"].S(),["result"]=BoardId,["enabledWhen"]=FlagId,
                ["arguments"]=new JsonArray(new JsonObject{["name"]="a0",["source"]=BoardId},new JsonObject{["name"]="b0",["literal"]=1})};
            var flip=new JsonObject{["$ref"]=FlipId,["signature"]=Fn(FlipId)["signature"].S(),["packVersion"]="1",["result"]=FlagId,
                ["arguments"]=new JsonArray(new JsonObject{["name"]="prior",["source"]=FlagId})};
            await Accept(await client.Tool("workspace_stage",new{scopeId,projectId,revision,changes=new[]{Edit("Left",chain),Edit("Right",flip)}}),revision+1);
        }
        await Wire(4);
        await p.Click(ChainInside(UI("history-toggle")));
        var undo=ChainInside("document.querySelector('[data-call-undo=\"5\"]')");
        await p.Wait(undo);await p.Click(undo);
        await p.Wait(model+".info.revision===6");await p.Click(ChainInside(UI("history-toggle")));
        spec=await Widget();
        That(spec["controls"]![0]!["action"].S()==local&&spec["controls"]![1]!["action"].S()=="Blank.Panel::Triple","Undo incomplete");
        await Wire(6);
        That((await p.Eval(ChainInside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Draft lost");
        Console.WriteLine("COMPOSE two Actions approved r5, grouped Undo r6, approved r7, unrelated draft retained");
    }
}
