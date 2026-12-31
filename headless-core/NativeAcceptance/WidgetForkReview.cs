using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public Task LocalMcpFork()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,fork:true);

    async Task ReviewFork(NativeMcpClient client,Page p,string scopeId,string store,Func<string,Task> open,
        Func<string,int,Task> accept,string draft)
    {
        const string root="Blank.Panel::Widget__Board",yes="Blank.Panel::Widget__More",no="Blank.Panel::Widget__Alternate",
            right=root+"__Right",projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        JsonNode Control(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonObject Call(string id)=>Control(id)["binding"]!.DeepClone().AsObject();
        object Change(string id,JsonObject value)=>new{id,field="Action",version=Control(id)["version"].I(),value};
        Task<JsonNode> Stage(int revision,object[] changes,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},error);
        That(spec["conditions"]?["nextElse"]!=null&&spec["screens"]!.AsArray().Count(x=>x!["title"].S()=="Board")==3&&
            Call(right)["$ref"].S()==FlipId&&Call(right)["signature"].S()=="(bool prior) -> bool","Missing fork contract");
        var route=Call(right);
        route["arguments"]![0]!["source"]=TwinId;
        route["next"]=no;route["nextWhen"]="$result";route["nextElse"]=yes;
        var valid=Change(right,route);
        var invalid=Call(root+"__Left");
        invalid["nextElse"]=no;
        await Stage(19,[valid,Change(root+"__Left",invalid)],true);
        invalid["nextWhen"]="$result";
        await Stage(19,[valid,Change(root+"__Left",invalid)],true);
        foreach(string bad in new[]{"","Board",root,no,FlagId,"Else.Project::Widget__More","Blank.Panel::Widget__Missing"}){
            invalid=route.DeepClone().AsObject();invalid["nextElse"]=bad;
            await Stage(19,[Change(right,invalid)],true);
        }
        foreach(string remove in new[]{"next","nextWhen"}){
            invalid=route.DeepClone().AsObject();invalid.Remove(remove);
            await Stage(19,[Change(right,invalid)],true);
        }
        invalid=route.DeepClone().AsObject();invalid["nextElse"]=false;
        await Stage(19,[Change(right,invalid)],true);
        That(Frames(store).Count==19,"Partially applied malformed branch");
        await accept((await Stage(19,[valid]))["task"].S(),20);
        spec=await Widget();
        var alternate=Call(right);alternate["arguments"]![0]!["source"]=FlagId;
        string race=(await Stage(20,[Change(right,alternate)]))["task"].S();
        Console.WriteLine("FORK r20 approved. Invalid return, foreign, same, self, missing and malformed destinations rejected as a group");

        await open(root);
        var select=Find("[data-layout-select='"+right+"']");
        if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
        string first=Find("#widget-call-next"),other=Find("#widget-call-else"),input=Find("[data-call-input=prior]");
        async Task Edit(bool cancel,int revision){
            await p.Click(Find("[data-call-edit='"+right+"']"));
            await p.Wait(first+"?.value==="+J(no)+"&&"+other+"?.value==="+J(yes)+"&&"+input+"?.value==="+J(TwinId));
            await p.Fill(input,FlagId);await p.Fill(first,yes);
            await p.Click(Find("#widget-call-apply"));
            await p.Wait(Find("#widget-call-editor output")+".textContent.includes('서로 다른')");
            await p.Fill(other,no);
            if(cancel){
                await p.Fill(Find("#widget-call-when"),FlagId);
                await p.Click(Find("#widget-call-apply"));
                await p.Wait(Find("#widget-call-editor output")+".textContent.includes('거짓 목적지')");
                await p.Click(Find("#widget-call-cancel"));
                await p.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));
                That(Frames(store).Count==20,"Cancelled branch wrote");return;
            }
            await p.Click(Find("#widget-call-apply"));
            await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            await p.Click(Inside("$('layout-save')"));
            await p.Wait(model+".info.revision==="+revision+"&&"+Inside("!layoutDirty().length&&!$('layout-undo').disabled"));
            var commit=Frames(store).Last().Commit;
            That(commit["WorkerOrigin"]==null&&commit["Changes"]!.AsArray().Count==1&&
                commit["Changes"]![0]!["Target"]!["ObjectId"].S()==right,"Branch Save scope");
        }
        await Edit(true,20);await Edit(false,21);
        await p.Click(Inside("$('layout-undo')"));
        await p.Wait(model+".info.revision===22&&"+Inside("!layoutDirty().length"));
        spec=await Widget();
        That(JsonNode.DeepEquals(Call(right),route),"Undo lost destinations or input");
        var stale=await client.Tool("workspace_changes",new{scopeId,projectId,task=race});
        That(!stale[0]!["review"]!["current"]!.GetValue<bool>(),"Old branch proposal still current");
        await Edit(false,23);await p.Click(Inside("$('layout-close')"));
        spec=await Widget();
        That(Call(right)["next"].S()==yes&&Call(right)["nextElse"].S()==no&&Call(right)["arguments"]![0]!["source"].S()==FlagId,"Wrong fork");
        var back=Call(yes+"__Left");back["next"]=root;
        var boost=spec["functions"]!.AsArray().Single(f=>f!["id"].S()==Call(no+"__Left")["$ref"].S())!;
        var second=new JsonObject{["$ref"]=boost["id"].S(),["signature"]=boost["signature"].S(),
            ["arguments"]=new JsonArray(new JsonObject{["name"]=boost["inputs"]![0]!["name"].S(),["source"]=no}),["result"]=no,["next"]=root};
        object[] links=[Change(yes+"__Left",back),Change(no+"__Left",second)];
        await Stage(20,links,true);
        await accept((await Stage(23,links))["task"].S(),24);
        That((await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Draft lost");
        Console.WriteLine("FORK owner cancel, input and both targets Save/Undo/re-save, stale review, MCP re-read and r24 return links");
    }

    static async Task PlayFork(Page game,Func<int,int,Task> state)
    {
        async Task Tap(int yOffset){
            await game.Wait("runOutput.tapImage");
            var rect=await game.Eval("(()=>{let r=canvas.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2+("+yOffset+")*Math.min(r.width/480,r.height/300)}})()");
            double x=rect!["x"].D(),y=rect["y"].D();
            await game.MouseContact(x,y,true,"left",0);await game.MouseContact(x,y,false,"left",0);
        }
        async Task Enter(int seq){await game.KeyPress("Enter","Enter",13);await state(seq,2);}
        await Enter(1);await Tap(-24);await state(2,2);
        await game.KeyPress(" ","Space",32);await state(3,5);
        await Enter(4);await Tap(77);await state(5,7);
        await Enter(6);await game.KeyPress(" ","Space",32);await state(7,10);
        await Enter(8);await game.KeyPress(" ","Space",32);await state(9,9);
        Console.WriteLine("FORK Play 2 2 2 5 2 7 2 10 2 9, same title, true/false/true/false with independent retained state");
    }
}
