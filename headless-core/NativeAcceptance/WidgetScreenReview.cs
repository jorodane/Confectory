using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task ReviewWidgetScreens(NativeMcpClient client,Page p,string scopeId,string store,Func<string,bool,Task> review,string text,bool packLinks,bool gates,bool fork,bool buttons,bool lifetime,bool outputs=false,bool multi=false,Func<string,Task>? created=null)
    {
        const string ns="Blank.Panel::",root=ns+"Widget__Board",other=ns+"Widget__More",projectId="shared",
            tool="workspace_stage_screen",model="editors.get('shared')";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        string Prop(string id,string field)=>Find("[data-layout-properties='"+id+"'] [data-layout-field='"+field+"']");
        async Task<JsonNode> Widget()=>(await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        That((await client.Names()).Contains(tool)&&spec["addScreen"]!["root"].S()==root,"Missing page creation");
        Task<JsonNode> Add(string name,int revision,bool fail=true,string? from=null,string? action=null,string key="Space")=>
            client.Tool(tool,new{scopeId,projectId,revision,root=from??root,id=name,title="Board",initial=7,
                buttons=new[]{new{id="Left",key="Enter",label="안쪽",function=action??ns+"Boost"},
                    new{id="Right",key,label="돌아가기",function=ns+"Triple"}}},fail);
        await Add("Board",1);await Add("More",1,from:"Board");await Add("More",1,action:"Boost");
        await Add("More",1,key:"Enter");await Add("More",0);
        var cancel=(await Add("More",1,false))["task"].S();
        await review(cancel,true);await p.Click(UI("worker-reject"));
        await p.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel)+"&&x.rejected)");
        That(Frames(store).Count==1,"Rejected screen persisted");
        async Task Accept(string task,int revision){
            await review(task,true);await p.Click(UI("worker-approve"));
            await p.Wait(model+".info.revision==="+revision+"||"+UI("worker-review-status")+".textContent.includes('거부')");
            That(Frames(store).Count==revision,"Screen approval failed "+(await p.Eval(UI("worker-review-status")+".textContent")).S());
        }
        var stale=(await Add("Spare",1,false))["task"].S();
        await Accept((await Add("More",1,false))["task"].S(),2);
        await Add("More",2);
        That(!(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale screen");
        spec=await Widget();
        That(spec["screens"]!.AsArray().Count==2&&spec["screens"]!.AsArray().All(s=>s!["title"].S()=="Board")&&
            spec["controls"]!.AsArray().Count==4,"Distinct roots missing");
        Console.WriteLine("SCREENS r2 approved new document with repeated titles, key names and functions. Duplicate ID, invalid function, stale, cancel rejected");
        async Task Open(string target){
            string a=target+"__Left";
            await p.Wait(Inside("catalogEntries.has("+J(a)+")"));
            await p.Eval(Inside("finderSelection.clear();finderSelection.add("+J(target)+");renderSelection()"));
            await p.Click(Inside(UI("layout-open")));
            await p.Wait(Inside("uiCatalog.root==="+J(target)+"&&layoutState.ids.has("+J(a)+")"));
            var select=Find("[data-layout-select='"+a+"']");
            if(!(await p.Eval(select+".checked"))!.GetValue<bool>())await p.Click(select);
            await p.Wait(Prop(a,"Text")+"&&"+Prop(target,"Initial"));
        }
        await Open(other);
        await p.Fill(Prop(other,"Initial"),"5");
        await p.Fill(Prop(other+"__Left","Text"),"더하기");
        await p.Fill(Prop(other+"__Left","Y"),"90");
        await p.Wait(Inside("layoutDirty().length===3&&!$('layout-save').disabled"));
        await p.Click(Inside(UI("layout-save")));await p.Wait(model+".info.revision===3&&"+Inside("!layoutDirty().length"));
        var saved=Frames(store).Last().Commit;
        That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==3&&
            saved["Changes"]!.AsArray().All(x=>x!["Target"]!["ObjectId"].S().StartsWith(other,StringComparison.Ordinal)),"Sibling save");
        await p.Click(Inside(UI("layout-close")));
        spec=await Widget();
        JsonNode Control(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        That(Control(other+"__Left")["label"].S()=="더하기"&&Control(other+"__Left")["y"].I()==90&&
            Control(root+"__Left")["y"].I()==100,"Position drift");
        Console.WriteLine("SCREENS r3 owner Save limited to second screen. MCP reads label and positions 100/90");
        await Open(root);
        string launch=Find("[data-call-edit='"+root+"__Left']");
        await p.Click(launch);await p.Wait(Find("#widget-call-next")+"?.options.length===2");
        await p.Fill(Find("#widget-call-next"),other);
        await p.Click(Find("#widget-call-cancel"));await p.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));
        await p.Click(launch);await p.Wait(Find("#widget-call-next")+"?.options.length===2");await p.Fill(Find("#widget-call-next"),other);
        await p.Click(Find("#widget-call-apply"));await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
        await p.Click(Inside(UI("layout-save")));await p.Wait(model+".info.revision===4&&"+Inside("!layoutDirty().length"));
        await p.Click(Inside(UI("layout-close")));
        spec=await Widget();
        That(Control(root+"__Left")["binding"]!["next"].S()==other,"Transition not saved");
        Console.WriteLine("SCREENS r4 owner transition read back");
        Task<JsonNode> Link(string next,int revision,bool error=false){
            var row=Control(other+"__Right");
            var fn=spec["functions"]!.AsArray().Single(x=>x!["id"].S()==row["action"].S())!;
            return client.Tool("workspace_stage",new{scopeId,projectId,revision,changes=new[]{
                new{id=row["id"].S(),field="Action",version=row["version"].I(),value=new Dictionary<string,object>{
                    {"$ref",fn["id"].S()},{"signature",fn["signature"].S()},{"arguments",new[]{new{name="n",source=root}}},
                    {"result",root},{"next",next}}}}},error);
        }
        await Link("Board",4,true);await Link(other,4,true);await Link(root,3,true);
        await Accept((await Link(root,4))["task"].S(),5);
        await p.Click(Inside(UI("history-toggle")));await p.Wait(Find("[data-call-undo='5']"));await p.Click(Find("[data-call-undo='5']"));await p.Wait(model+".info.revision===6");
        await p.Click(Inside(UI("history-toggle")));
        spec=await Widget();
        That(Control(other+"__Right")["binding"]!["next"]==null&&Control(root+"__Left")["binding"]!["next"].S()==other,"Undo changed sibling");
        await Accept((await Link(root,6))["task"].S(),7);
        That((await p.Eval(Inside(text+".dirty&&"+text+".input.value==='return 987654;'")))!.GetValue<bool>(),"Private draft lost");
        Console.WriteLine("SCREENS r4 Home forward, r5 MCP return and shared state, Undo r6/rebind r7, unrelated draft retained");
        if(packLinks)await ReviewPackCalls(client,p,scopeId,store,Open,Accept,review,text,gates,multi);
        if(buttons)await ReviewButtons(client,p,scopeId,store,Open,Accept,review,text);
        if(lifetime)await ReviewLifetime(client,p,scopeId,store,Open,Accept,text);
        if(gates)await ReviewGuards(client,p,scopeId,store,Open,Accept,text);
        if(outputs)await ReviewOutputs(client,p,scopeId,store,Open,Accept,text);
        if(multi)await ReviewMulti(client,p,scopeId,store,Accept,text,created);
        if(fork){
            await Accept((await Add("Alternate",18,false))["task"].S(),19);
            await ReviewFork(client,p,scopeId,store,Open,Accept,text);
        }
    }
}
