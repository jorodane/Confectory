using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task DeclareStates(NativeMcpClient client,Page page,string scopeId,string store,string entry,Func<string,bool,Task> review)
    {
        const string tool="workspace_stage_state",projectId="shared",model="editors.get('shared')";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        async Task<JsonNode> List()=>await client.Tool("workspace_list",new{scopeId,projectId});
        Task<JsonNode> Add(string id,int revision,object initial,bool error=false,string? anchor=null,string owner=projectId)=>
            client.Tool(tool,new{scopeId,projectId=owner,revision,root=anchor??entry,id,label="값",type="int",initial},error);
        async Task Approve(string task,int revision){
            await review(task,true);await page.Click(UI("worker-approve"));
            await page.Wait(model+".info.revision==="+revision+"||"+UI("worker-review-status")+".textContent.includes('거부')");
            That(Frames(store).Count==revision,"State approval failed "+(await page.Eval(UI("worker-review-status")+".textContent")).S());
        }
        var spec=(await List())["blankPanel"]!["createState"]!;
        That((await client.Names()).Contains(tool)&&spec["tool"].S()==tool&&spec["root"].S()==entry,"No independent creation");
        await Add("One",0,false,true);await Add("One",0,2147483648L,true);
        await Add("One",0,2,true,entry+"x");await Add("One",0,2,true,owner:"other");
        await Add("One!",0,2,true);
        var cancel=(await Add("One",0,0))["task"].S();
        await review(cancel,true);await page.Click(UI("worker-reject"));
        await page.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel)+"&&x.rejected)");
        That(Frames(store).Count==0,"Creation on cancel");
        var stale=(await Add("Two",0,10))["task"].S();
        Console.WriteLine("INSTANCE before any screen or button, invalid type, range, scope, id and cancellation rejected");
        await Approve((await Add("One",0,0))["task"].S(),1);
        That(!(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale declaration");
        await Add("One",1,11,true);
        await Approve((await Add("Two",1,10))["task"].S(),2);
        var empty=await List();
        That(empty["blankPanel"]!=null&&empty["widget"]==null&&
            Frames(store).All(f=>f.Commit["Changes"]!.AsArray().Count==4&&
            f.Commit["Changes"]!.AsArray().All(c=>!new[]{"Action","KeyCode","body:common"}.Contains(c!["Target"]!["FieldId"].S()))),"State created UI or code");
        Console.WriteLine("INSTANCE r1/r2 independent exact four-field receipts with duplicate labels, blank entry retained");
    }

    async Task BindStates(NativeMcpClient client,Page page,string scopeId,string store,Func<string,bool,Task> review,string draft,bool batch=false)
    {
        const string projectId="shared",model="editors.get('shared')",ns="Blank.Panel::",root=ns+"Widget__Board";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        async Task<JsonNode> List()=>await client.Tool("workspace_list",new{scopeId,projectId});
        var spec=await List();
        JsonNode Slot(string id)=>spec["widget"]!["states"]!.AsArray().Single(x=>x!["id"].S().EndsWith("___"+id,StringComparison.Ordinal))!;
        string one=Slot("One")["id"].S(),two=Slot("Two")["id"].S();
        That(one!=two&&Slot("One")["initial"].I()==(batch?6:0)&&Slot("Two")["initial"].I()==(batch?12:10)&&
            Slot("One")["name"].S()==Slot("Two")["name"].S()&&Slot("One")["independent"]!.GetValue<bool>(),"State identity");
        if(!batch){
        var initial=Page.State(one,"Initial");
        await page.Wait(Inside("catalogEntries.has("+J(one)+")&&catalogEntries.has("+J(two)+")"));
        await page.Eval(Inside(Page.OpenAction(one)));
        await page.Wait(Inside(initial+"?.saved.value===0"));
        await page.Fill(Inside(initial+".input"),"3");
        That(Frames(store).Count==3,"Editing initial saved before click");
        await page.Click(Inside(initial+".save"));await page.Wait(model+".info.revision===4");
        var delta=Frames(store).Last().Commit;
        That(delta["WorkerOrigin"]==null&&delta["Changes"]!.AsArray().Count==1&&
            delta["Changes"]![0]!["Target"]!["ObjectId"].S()==one,"Save drift");
        spec=await List();
        That(Slot("One")["initial"].I()==3&&Slot("Two")["initial"].I()==10,"State values not independent");
        Console.WriteLine("INSTANCE r4 ordinary owner Save One = 3 only; MCP read Two = 10");
        }
        object Route(string button,string id){
            var ctrl=spec["widget"]!["controls"]!.AsArray().Single(c=>c!["id"].S()==root+"__"+button)!;
            var fn=spec["widget"]!["functions"]!.AsArray().Single(c=>c!["id"].S()==ns+"Boost")!;
            return new{id=ctrl["id"].S(),field="Action",version=ctrl["version"].I(),value=new Dictionary<string,object>{
                {"$ref",fn["id"].S()},{"signature",fn["signature"].S()},
                {"arguments",new[]{new{name=fn["inputs"]![0]!["name"].S(),source=id}}},{"result",id}}};
        }
        Task<JsonNode> Propose(string second,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,
            revision=spec["revision"].I(),changes=new[]{Route("Left",one),Route("Right",second)}},error);
        await Propose("값",true);await Propose(two+"missing",true);
        async Task Connect(int revision){
            var task=(await Propose(two))["task"].S();await review(task,true);
            await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision==="+revision);
            spec=await List();
            var controls=spec["widget"]!["controls"]!.AsArray();
            That(controls.Count==2&&controls.All(c=>c!["action"].S()==ns+"Boost")&&controls[0]!["result"].S()==one&&
                controls[1]!["result"].S()==two&&(await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Bindings or sibling draft changed");
        }
        int start=batch?6:5;await Connect(start);await page.Click(Inside(UI("history-toggle")));
        await page.Click(Inside("document.querySelector('[data-call-undo=\""+start+"\"]')"));await page.Wait(model+".info.revision==="+(start+1));
        await page.Click(Inside(UI("history-toggle")));
        spec=await List();
        That(spec["widget"]!["controls"]![1]!["action"].S()==ns+"Triple"&&Slot("Two")["initial"].I()==(batch?12:10),"Undo touched state");
        await Connect(start+2);
        Console.WriteLine(batch?"BATCH same public Function reused for two independently initialized states. Undo and approve routes r8":"INSTANCE r5 two calls of Boost, Undo r6, approved r7 with private draft retained");
    }
}
