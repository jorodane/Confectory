using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpLifetime()=>PanelScenario(true,screensOnly:true,packLinks:true,buttons:true,lifetime:true);
    public Task LocalMcpRestoreState()=>PanelScenario(true,screensOnly:true,packLinks:true,buttons:true,lifetime:true,restoreState:true);
    static async Task DraftBlocksRemoval(Page p)
    {
        string id=BoardId+"__Extra";
        var pick=LifeElement("[data-layout-select='"+id+"']");
        await p.Wait(pick);
        if(!(await p.Eval(pick+".checked"))!.GetValue<bool>())await p.Click(pick);
        await p.Click(LifeElement("[data-call-edit='"+id+"']"));
        var enabled=LifeElement("#widget-call-enabled");
        await p.Wait(enabled+"?.value==="+J(OnId));await p.Fill(enabled,TwinId);
        await p.Click(LifeElement("#widget-call-apply"));
        await p.Wait("!"+LifeElement("#layout-save")+".disabled");
        await MembershipDialog(p,TwinId,true);
        string reason=(await p.Eval(LifeElement("#membership-editor output")+".textContent")).S();
        That(reason.Contains(id)&&reason.Contains("enabledWhen"),"Draft location missing "+reason);
        await p.Click(LifeElement("#membership-cancel"));
        await p.Click(LifeElement("[data-call-edit='"+id+"']"));
        await p.Wait(enabled+"?.value==="+J(TwinId));await p.Click(LifeElement("#widget-call-cancel"));
        Console.WriteLine("LIFE restored Twin by MCP approval r24, local enabledWhen draft blocks removal and survives cancel");
    }
    const string MoreExtra=MoreId+"__Extra";
    static string LifeElement(string selector)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J("document.querySelector("+J(selector)+")")+")";
    static async Task MembershipDialog(Page p,string id,bool blocked=false)
    {
        await p.Wait(LifeElement("#layout-membership")+"?.hidden===false");
        await p.Click(LifeElement("#layout-membership"));
        var input=LifeElement("#membership-editor select");
        await p.Wait(input);await p.Fill(input,id);
        await p.Wait(input+".value==="+J(id)+"&&"+LifeElement("#membership-save")+".disabled==="+(blocked?"true":"false"));
    }
    async Task ReviewLifetime(NativeMcpClient client,Page p,string scopeId,string store,Func<string,Task> open,
        Func<string,int,Task> accept,string draft)
    {
        const string projectId="shared",tool="workspace_stage_membership",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        Task<JsonNode> Stage(string id,int revision,string operation="remove",bool error=true,string project="shared")=>
            client.Tool(tool,new{scopeId,projectId=project,revision,id,operation},error);
        JsonNode Member(string id)=>spec["membership"]!["items"]!.AsArray().Single(r=>r!["id"].S()==id)!;
        JsonNode Button(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        var state=await client.Tool("workspace_stage_state",new{scopeId,projectId,revision=18,
            root=spec["createState"]!["root"].S(),id="Twin",label="허용",type="bool",initial=false});
        await accept(state["task"].S(),19);
        spec=await Widget();
        That(Member(OnId)["uses"]!.AsArray().Count==4&&Member(TwinId)["block"]==null&&Member(OnId)["label"].S()==Member(TwinId)["label"].S(),"Usage mismatch");
        await Stage(OnId,19);await Stage(TwinId,18);await Stage(BoardId,19);await Stage(BoardId+"__Left",19);
        await Stage(TwinId,19,"restore");await Stage(TwinId,19,project:"other");await Stage("허용",19);
        var stale=(await Stage(TwinId,19,error:false))["task"].S();
        object Move(string id,string target){
            var value=Button(id)["binding"]!.DeepClone();value["enabledWhen"]=target;
            return new{id,field="Action",version=Button(id)["version"].I(),value};
        }
        Task<JsonNode> Batch(string next,bool error)=>client.Tool("workspace_stage",new{scopeId,projectId,revision=19,
            changes=new[]{Move(MoreExtra,TwinId),Move(BoardId+"__Extra",next)}},error);
        await Batch(BoardId,true);That(Frames(store).Count==19,"Partial replacement");
        await accept((await Batch(TwinId,false))["task"].S(),20);
        spec=await Widget();await Stage(TwinId,20);
        That(Member(TwinId)["uses"]!.AsArray().Count==2&&!(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale removal");
        await p.Click(LifeElement("#history-toggle"));await p.Wait(LifeElement("[data-call-undo='20']"));await p.Click(LifeElement("[data-call-undo='20']"));
        await p.Wait(model+".info.revision===21");await p.Click(LifeElement("#history-toggle"));
        spec=await Widget();
        That(Member(TwinId)["uses"]!.AsArray().Count==0&&Member(OnId)["uses"]!.AsArray().Count==4,"Incomplete Undo");
        Console.WriteLine("LIFE r19..21 same labels, uses, cross-screen replacement, atomic mismatch, stale review and Undo");
        await open(MoreId);
        await MembershipDialog(p,OnId,true);
        That((await p.Eval(LifeElement("#membership-editor pre")+".textContent")).S().Contains("nextWhen"),"Missing condition");
        await p.Click(LifeElement("#membership-cancel"));
        await MembershipDialog(p,TwinId);await p.Click(LifeElement("#membership-cancel"));
        That(Frames(store).Count==21,"Cancel wrote state");
        await MembershipDialog(p,TwinId);await p.Click(LifeElement("#membership-save"));
        await p.Wait(model+".info.revision===22");
        That(Frames(store).Last().Commit["WorkerOrigin"]==null,"Ordinary Save became Review");
        await p.Click(LifeElement("#layout-close"));
        await accept((await Stage(MoreExtra,22,error:false))["task"].S(),23);
        spec=await Widget();
        That(!Member(TwinId)["active"]!.GetValue<bool>()&&!Member(MoreExtra)["active"]!.GetValue<bool>()&&
            spec["controls"]!.AsArray().All(x=>x!["id"].S()!=MoreExtra)&&Button(BoardId+"__Extra")["action"].S()==MathId&&
            Member(OnId)["uses"]!.AsArray().Any(x=>!x!["active"]!.GetValue<bool>())&&
            (await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Removal changed sibling or draft");
        await Stage(OnId,23);await Stage(TwinId,23);
        Console.WriteLine("LIFE r22 ordinary removal of unused Twin; r23 approved removal of More.Extra, dormant refs and private draft retained");
    }
}
