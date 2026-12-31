using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string BoardId="Blank.Panel::Widget__Board",MoreId="Blank.Panel::Widget__More",OnId="Blank.Panel::Widget__State___On";
    public Task LocalMcpButton()=>PanelScenario(true,screensOnly:true,packLinks:true,buttons:true);

    async Task ReviewButtons(NativeMcpClient client,Page p,string scopeId,string store,Func<string,Task> open,
        Func<string,int,Task> accept,Func<string,bool,Task> review,string draft)
    {
        const string projectId="shared",model="editors.get('shared')",tool="workspace_stage_button";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        var state=await client.Tool("workspace_stage_state",new{scopeId,projectId,revision=11,
            root=spec["createState"]!["root"].S(),id="On",label="허용",type="bool",initial=true});
        await accept(state["task"].S(),12);
        spec=await Widget();
        var initial=spec.DeepClone();
        JsonNode Control(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonNode Screen(string id)=>spec["screens"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        JsonNode Fn(string id)=>spec["functions"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        var add=Screen(MoreId)["addButton"]!;
        That((await client.Names()).Contains(tool)&&add["tool"].S()==tool&&add["screen"].S()==MoreId&&
            add["keys"]!.AsArray().Select(x=>x.S()).SequenceEqual(new[]{"KeyA","KeyB"})&&
            add["freeY"]!.AsArray().Any(y=>y.I()==150)&&add["freeY"]!.AsArray().Any(y=>y.I()==260),"Missing placement options");
        JsonObject Binding(string screen,string id,int delta=0){
            var fn=Fn(id);var args=new JsonArray(new JsonObject{["name"]=fn["inputs"]![0]!["name"].S(),["source"]=screen});
            var value=new JsonObject{["$ref"]=id,["signature"]=fn["signature"].S(),["arguments"]=args,["result"]=screen,["enabledWhen"]=OnId};
            if(fn["origin"].S()=="pack"){
                value["packVersion"]=fn["packVersion"].S();
                args.Add(new JsonObject{["name"]=fn["inputs"]![1]!["name"].S(),["literal"]=delta});
            }
            return value;
        }
        Task<JsonNode> Stage(JsonObject binding,int revision=12,string screen=MoreId,string id="Extra",string key="KeyA",int y=150,
            bool error=true,string project="shared")=>client.Tool(tool,new{scopeId,projectId=project,revision,screen,id,label="같은 버튼",key,y,binding},error);
        const string triple="Blank.Panel::Triple";
        var first=Binding(MoreId,triple);
        await Stage(first,revision:11);await Stage(first,project:"other");await Stage(first,screen:"Board");
        await Stage(first,screen:"Other::Widget__More");await Stage(first,id:"Left");
        await Stage(first,key:"Enter");await Stage(first,key:"KeyC");await Stage(first,y:143);await Stage(first,y:265);
        foreach(string bad in new[]{"Boost","Test.Idle::Boost","Test.Wrong::Boost","Test.Partial::Boost","Test.Numeric::Missing","Blank.Panel::Boost"}){
            var denied=Binding(MoreId,MathId);denied["$ref"]=bad;await Stage(denied);
        }
        foreach(string key in new[]{"result","enabledWhen","next","packVersion"}){
            var denied=Binding(MoreId,MathId);denied[key]=key=="result"?OnId:key=="packVersion"?"0":MoreId;await Stage(denied);
        }
        var mismatch=Binding(MoreId,MathId);mismatch["arguments"]![1]!["literal"]=true;await Stage(mismatch);
        var cancel=(await Stage(first,error:false))["task"].S();
        await review(cancel,true);await p.Click("document.getElementById('worker-reject')");
        await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel)+"&&x.rejected)");
        That(Frames(store).Count==12,"Rejected direct button saved");
        var old=(await Stage(first,id:"Stale",error:false))["task"].S();
        void Created(string id){
            var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(changes[0]!["Target"]!["FieldId"].S().StartsWith("$widget-button-v1:",StringComparison.Ordinal)&&
                changes.Skip(1).All(c=>c!["Target"]!["ObjectId"].S()==id&&c["BaseVersion"]!.GetValue<long>()==0)&&
                changes.Count(c=>c!["Target"]!["FieldId"].S()=="Action")==1,"Touched existing objects or created a function");
        }
        await accept((await Stage(first,error:false))["task"].S(),13);Created(MoreId+"__Extra");
        That(!(await client.Tool("workspace_changes",new{scopeId,projectId,task=old}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale button accepted");
        spec=await Widget();
        That(Screen(MoreId)["addButton"]!["keys"]!.AsArray().Single().S()=="KeyB"&&
            Screen(BoardId)["addButton"]!["keys"]!.AsArray().Count==2,"Key leaked across screens");
        await Stage(first,13,key:"KeyB",y:260);await Stage(first,13,id:"Other",key:"KeyB",y:155);
        var second=Binding(MoreId,MathId);second["next"]=BoardId;second["nextWhen"]=OnId;
        await accept((await Stage(second,13,id:"Back",key:"KeyB",y:260,error:false))["task"].S(),14);
        const string back=MoreId+"__Back";
        Created(back);spec=await Widget();
        That(Screen(MoreId)["addButton"]==null&&Control(back)["binding"]!["next"].S()==BoardId,"Incomplete direct call");
        Console.WriteLine("BUTTON r13/r14 exact local and pack calls, bounded keys and y, duplicate/stale/wrong pack/type/foreign/cancel refused");
        await open(MoreId);
        var pick=Find("[data-layout-select='"+back+"']");
        if(!(await p.Eval(pick+".checked"))!.GetValue<bool>())await p.Click(pick);
        async Task Edit(int rev){
            await p.Click(Find("[data-call-edit='"+back+"']"));
            var delta=Find("[data-call-literal=delta]");
            await p.Wait(delta+"?.value==='0'&&"+Find("#widget-call-next")+".value==="+J(BoardId));
            await p.Fill(delta,"2");await p.Click(Find("#widget-call-apply"));
            await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            await p.Click(Inside("$('layout-save')"));
            await p.Wait(model+".info.revision==="+rev+"&&"+Inside("!layoutDirty().length&&!$('layout-undo').disabled"));
            var c=Frames(store).Last().Commit;
            That(c["WorkerOrigin"]==null&&c["Changes"]!.AsArray().Count==1&&c["Changes"]![0]!["Target"]!["ObjectId"].S()==back,"Wrong Save");
        }
        await Edit(15);await p.Click(Inside("$('layout-undo')"));
        await p.Wait(model+".info.revision===16&&"+Inside("!layoutDirty().length"));
        spec=await Widget();That(JsonNode.DeepEquals(Control(back)["binding"],second),"Undo changed binding");
        await Edit(17);await p.Click(Inside("$('layout-close')"));
        spec=await Widget();
        That(Control(back)["binding"]!["arguments"]![1]!["literal"].I()==2,"MCP did not see edit");
        await accept((await Stage(Binding(BoardId,MathId,1),17,screen:BoardId,y:160,error:false))["task"].S(),18);
        Created(BoardId+"__Extra");spec=await Widget();
        That(initial["controls"]!.AsArray().All(b=>JsonNode.DeepEquals(b,Control(b!["id"].S())))&&
            JsonNode.DeepEquals(spec["functions"],initial["functions"])&&JsonNode.DeepEquals(spec["states"],initial["states"])&&
            Control(MoreId+"__Extra")["action"].S()==triple&&Control(BoardId+"__Extra")["action"].S()==MathId&&
            (await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Crossed functions, controls, states or draft");
        Console.WriteLine("BUTTON owner delta Save/Undo/re-save r15..17, readback, r18 same key/id on Board, older calls, state and private draft retained");
    }

    static async Task ReopenButtons(Page p)
    {
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        await p.Eval(Inside("finderSelection.clear();finderSelection.add("+J(MoreId)+");renderSelection()"));
        await p.Click(Inside("$('layout-open')"));
        await p.Wait(Inside("uiCatalog.root==="+J(MoreId)+"&&layoutState.ids.has("+J(MoreId+"__Back")+")"));
        foreach(var (id,fn) in new[]{(MoreId+"__Extra","Blank.Panel::Triple"),(MoreId+"__Back",MathId)}){
            var select=Find("[data-layout-select='"+id+"']");
            if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
            await p.Click(Find("[data-call-edit='"+id+"']"));
            await p.Wait(Find("#widget-call-function")+"?.value==="+J(fn)+"&&"+Find("#widget-call-enabled")+".value==="+J(OnId));
            if(fn==MathId)await p.Wait(Find("[data-call-literal=delta]")+".value==='2'&&"+Find("#widget-call-when")+".value==="+J(OnId));
            await p.Click(Find("#widget-call-cancel"));
        }
        await p.Click(Inside("$('layout-close')"));
        Console.WriteLine("BUTTON restart two added controls reopened in sibling Widget editor");
    }

    static async Task PlayButtons(Page game,Func<int,int,Task> state)
    {
        await game.KeyPress("b","KeyB",66);await state(1,2);
        await game.KeyPress("a","KeyA",65);await state(2,4);
        await game.KeyPress("Enter","Enter",13);await state(3,5);
        await game.KeyPress("a","KeyA",65);await state(4,15);
        await game.Wait("runOutput.tapImage");
        var rect=await game.Eval("(()=>{let r=canvas.getBoundingClientRect();return {x:r.left+r.width/2,y:r.top+r.height/2+128*Math.min(r.width/480,r.height/300)}})()");
        double x=rect!["x"].D(),y=rect["y"].D();
        await game.MouseContact(x,y,true,"left",0);await game.MouseContact(x,y,false,"left",0);await state(5,7);
        await game.KeyPress("Enter","Enter",13);await state(6,18);
        Console.WriteLine("BUTTON Play inactive screen B ignored, A Boost/Triple and click Boost, gauges 2 2 4 5 15 7 18");
    }
}
