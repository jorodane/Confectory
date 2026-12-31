using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string FlipId="Test.Numeric::Flip",FlagId="Blank.Panel::Widget__State___Flag",TwinId="Blank.Panel::Widget__State___Twin";
    public Task LocalMcpBool()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true);

    async Task ReviewGuards(NativeMcpClient client,Page page,string scopeId,string store,Func<string,Task> open,
        Func<string,int,Task> accept,string draft)
    {
        const string root="Blank.Panel::Widget__Board",other="Blank.Panel::Widget__More",left=root+"__Left",
            projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        async Task<JsonNode> Widget()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        foreach(var (id,initial,revision) in new[]{("Flag",false,11),("Twin",true,12)}){
            var state=await client.Tool("workspace_stage_state",new{scopeId,projectId,revision,
                root=spec["createState"]!["root"].S(),id,label="조건",type="bool",initial});
            await accept(state["task"].S(),revision+1);
        }
        spec=await Widget();
        var flip=spec["functions"]!.AsArray().Single(x=>x!["id"].S()==FlipId)!;
        That(flip["result"].S()=="bool"&&spec["conditions"]!=null&&
             spec["states"]!.AsArray().Count(x=>x!["name"].S()=="조건")==2,"Condition contract missing");
        JsonNode Button(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        object Change(string id,JsonObject value)=>new{id,field="Action",version=Button(id)["version"].I(),value};
        JsonObject Active(string id,string state){
            var call=Button(id)["binding"]!.DeepClone().AsObject();
            call["enabledWhen"]=state;
            return call;
        }
        JsonObject Toggle()=>new(){
            ["$ref"]=FlipId,["packVersion"]=flip["packVersion"].S(),["signature"]=flip["signature"].S(),
            ["arguments"]=new JsonArray(new JsonObject{["name"]="prior",["source"]=FlagId}),["result"]=FlagId};
        Task<JsonNode> Stage(int revision,object[] changes,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},error);
        var valid=Change(root+"__Right",Toggle());
        foreach(string invalid in new[]{"조건",root,"Different.Project::Widget__State___Flag",FlipId,"$result",""})
            await Stage(13,[valid,Change(left,Active(left,invalid))],true);
        foreach(string invalid in new[]{"$result",root,"missing"}){
            var test=Active(left,FlagId);test["nextWhen"]=invalid;
            await Stage(13,[valid,Change(left,test)],true);
        }
        var bad=Toggle();bad["nextWhen"]="$result";
        await Stage(13,[Change(root+"__Right",bad)],true);
        bad=Toggle();bad["packVersion"]="99";
        await Stage(13,[Change(root+"__Right",bad)],true);
        That(Frames(store).Count==13,"Partial approval");
        await accept((await Stage(13,[valid,Change(left,Active(left,TwinId)),Change(other+"__Left",Active(other+"__Left",TwinId)),
            Change(other+"__Right",Toggle())]))["task"].S(),14);
        spec=await Widget();
        Console.WriteLine("GUARD r14 two same-label boolean slots, wrong IDs/types, missing destination and mismatched pack rejected");
        var race=(await Stage(14,[Change(left,Active(left,FlagId))]))["task"].S();
        await open(root);
        string launch=Find("[data-call-edit='"+left+"']"),enable=Find("#widget-call-enabled"),testField=Find("#widget-call-when");
        async Task Select(bool cancel,int revision){
            await page.Click(launch);
            await page.Wait(enable+"?.value==="+J(TwinId)+"&&"+testField+"?.value===''&&"+testField+".options.length===3");
            await page.Fill(enable,FlagId);await page.Fill(testField,FlagId);
            await page.Click(Find(cancel?"#widget-call-cancel":"#widget-call-apply"));
            if(cancel){
                await page.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));
                That(Frames(store).Count==14,"Cancel wrote conditions");return;
            }
            await page.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            await page.Click(Inside("$('layout-save')"));
            await page.Wait(model+".info.revision==="+revision+"&&"+Inside("!layoutDirty().length&&!$('layout-undo').disabled"));
            var commit=Frames(store).Last().Commit;
            That(commit["WorkerOrigin"]==null&&commit["Changes"]!.AsArray().Count==1&&
                commit["Changes"]![0]!["Target"]!["ObjectId"].S()==left,"Condition Save scope");
        }
        await Select(true,14);await Select(false,15);
        await page.Click(Inside("$('layout-undo')"));
        await page.Wait(model+".info.revision===16&&"+Inside("!layoutDirty().length"));
        var stale=await client.Tool("workspace_changes",new{scopeId,projectId,task=race});
        That(!stale[0]!["review"]!["current"]!.GetValue<bool>(),"Expired proposal after Undo");
        await Select(false,17);
        await page.Click(Inside("$('layout-close')"));
        spec=await Widget();
        var first=Button(left)["binding"]!;
        That(first["enabledWhen"].S()==FlagId&&first["nextWhen"].S()==FlagId&&
            Button(other+"__Left")["binding"]!["enabledWhen"].S()==TwinId,"Wrong owner or sibling");
        string back=other+"__Right";
        var follow=Button(back)["binding"]!.DeepClone().AsObject();
        follow["next"]=root;follow["nextWhen"]="$result";
        await Stage(14,[Change(back,follow)],true);
        await accept((await Stage(17,[Change(back,follow)]))["task"].S(),18);
        That((await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Draft lost");
        Console.WriteLine("GUARD edit cancel, ordinary Save, Undo, stale, re-save and readback. Follow-up approved r18, private draft retained");
    }

    static async Task PlayGuards(Page game,Func<int,int,Task> state,bool outputs=false)
    {
        async Task Tap(){
            await game.Wait("runOutput.tapImage");
            var rect=await game.Eval("(()=>{let r=canvas.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2-24*Math.min(r.width/480,r.height/300)}})()");
            double x=rect!["x"].D(),y=rect["y"].D();
            await game.MouseContact(x,y,true,"left",0);await game.MouseContact(x,y,false,"left",0);
        }
        const string rgb="Array.from(canvas.getContext('2d').getImageData(24,102,1,1).data).slice(0,3).join(',')";
        await game.Wait(rgb+"==='65,73,82'");
        await game.KeyPress("Enter","Enter",13);await state(1,2);
        await Tap();await state(2,2);
        await game.KeyPress(" ","Space",32);await state(3,2);
        await game.Wait(rgb+"==='24,89,119'");
        if(outputs){
            await Tap();await state(4,9);
            await game.KeyPress("Enter","Enter",13);await state(5,14);
            await game.KeyPress(" ","Space",32);await state(6,14);
            await game.KeyPress("Enter","Enter",13);await state(7,19);
            await game.KeyPress(" ","Space",32);await state(8,5);
            await game.KeyPress("Enter","Enter",13);await state(9,8);
            await game.Wait(rgb+"==='65,73,82'");
            Console.WriteLine("OUTPUTS Play two blocked, toggle, click writes 5/9/true, return, key writes 8/12/false, stays disabled");return;
        }
        await Tap();await state(4,5);
        await game.KeyPress("Enter","Enter",13);await state(5,10);
        await game.KeyPress(" ","Space",32);await state(6,10);
        await game.KeyPress("Enter","Enter",13);await state(7,15);
        await game.KeyPress(" ","Space",32);await state(8,5);
        await game.KeyPress("Enter","Enter",13);await state(9,15);
        Console.WriteLine("GUARD Play keyboard + mouse blocked then enabled, false stays, true returns; 2 2 2 2 5 10 10 15 5 15");
    }
}
