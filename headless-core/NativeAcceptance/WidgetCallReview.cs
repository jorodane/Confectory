using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    // Exercise the same protocol used by a connected Helper. No direct
    // project writes, mutation endpoints or fabricated approval receipts.
    async Task ReviewWidgetCalls(NativeMcpClient client,Page page,string scopeId,string store,
        Func<string,bool,Task> review,Func<string,Task<JsonNode>> status,string draft,Func<Task> openScreen)
    {
        const string ns="Blank.Panel::",root=ns+"Widget__Board",left=root+"__Left",right=root+"__Right",
            flag=root+"__Toggle",word=root+"__Say",projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string UI(string id)=>"document.querySelector("+J("#"+id)+")";
        Task<JsonNode> Declare(string name="Adjust",bool error=false,string expression="active ? points - step : points + step")=>
            client.Tool("workspace_stage_function",new{scopeId,projectId,site=root,revision=8,name,type="int",expression,
                parameters=new[]{new{name="points",type="int"},new{name="active",type="bool"},new{name="step",type="int"}}},error);
        async Task Approve(string task,int revision){
            await review(task,true);
            await page.Click(UI("worker-approve"));await page.Wait(model+".info.revision==="+revision);
        }
        await Declare("Triple",true);await Declare(error:true,expression:"active + points");
        await Approve((await Declare())["task"].S(),9);
        That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==4,"Unexpected function changes");
        Console.WriteLine("ROUTES r9 imported Adjust without writing buttons");
        async Task<JsonNode> Widget()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var widget=await Widget();
        JsonNode Function(string name)=>widget["functions"]!.AsArray().Single(x=>x!["id"].S()==ns+name)!;
        JsonNode Control(string id)=>widget["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        string sig=Function("Adjust")["signature"].S();
        That(sig=="(int points, bool active, int step) -> int"&&Function("Adjust")["inputs"]!.AsArray().Count==3,"Named inputs missing "+sig);
        object Row(string id,string name,object[] arguments,string result,string? signature=null)=>new{
            id,field="Action",version=Control(id)["version"].I(),
            value=new Dictionary<string,object>{{"$ref",ns+name},{"signature",signature??Function(name)["signature"].S()},
                {"arguments",arguments},{"result",result}}};
        object Adjust(object? step=null,string? signature=null,string result=root,string input=flag)=>Row(left,"Adjust",
            [new{name="points",source=root},new{name="active",source=input},new{name="step",literal=step??4}],result,signature);
        object Toggle(string result=flag)=>Row(right,"Flip",[new{name="ready",source=flag}],result);
        Task<JsonNode> Route(int revision,object[] changes,bool error=false)=>client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},error);
        await Route(8,[Adjust()],true);
        await Route(9,[Adjust(false)],true);
        await Route(9,[Adjust(signature:sig+" ")],true);
        await Route(9,[Adjust(input:word)],true);
        await Route(9,[Adjust(input:root+"__Missing")],true);
        await Route(9,[Adjust(result:flag)],true);
        await Route(9,[Adjust(),Toggle(root)],true);
        await Route(9,[Adjust(),Adjust()],true);
        await Route(9,[Row(left,"Adjust",[new{name="points",source=root}],root)],true);
        var cancelled=(await Route(9,[Adjust(),Toggle()]))["task"].S();
        await review(cancelled,true);await page.Click(UI("worker-reject"));
        await page.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancelled)+"&&x.rejected)");
        That(Frames(store).Count==9,"Partial or cancelled changes");
        var stale=(await Route(9,[Adjust(7)]))["task"].S();
        await Approve((await Route(9,[Adjust(),Toggle()]))["task"].S(),10);
        That(!(await status(stale))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale action accepted");
        var changes=Frames(store).Last().Commit["Changes"]!.AsArray();
        That(changes.Count==2&&changes.All(c=>c!["Target"]!["FieldId"].S()=="Action"),"Changed something besides actions");
        Console.WriteLine("ROUTES r10 two calls, exact signed parameters, mismatches and atomic cancellation passed");
        await page.Click(Inside(UI("history-toggle")));
        var undo=Inside("document.querySelector('[data-call-undo=\"10\"]')");
        await page.Wait(undo+"!=null");await page.Click(undo);await page.Wait(model+".info.revision===11");
        await page.Click(Inside(UI("history-toggle")));
        widget=await Widget();
        That(Control(left)["action"].S()==ns+"Boost"&&Control(right)["action"].S()==ns+"Triple","Group Undo changed the wrong buttons");
        await Approve((await Route(11,[Adjust(),Toggle()]))["task"].S(),12);
        widget=await Widget();
        That(Control(left)["binding"]!["arguments"]![1]!["source"].S()==flag&&Control(right)["binding"]!["result"].S()==flag&&
            Control(flag)["action"].S()==ns+"Flip"&&Control(word)["action"].S()==ns+"Answer"&&
            (await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Other action or draft touched");
        Console.WriteLine("ROUTES r11 history Undo restored Boost and Triple, r12 shared flag and multi-input routes, original draft preserved");

        await openScreen();
        string Find(string query)=>Inside("document.querySelector("+J(query)+")");
        string edit=Find("[data-call-edit='"+left+"']"),picker=Find("#widget-call-function"),
            step=Find("[data-call-literal=step]"),apply=Find("#widget-call-apply");
        async Task Edit(){
            await page.Click(edit);await page.Wait(picker+"?.value==="+J(ns+"Adjust"));
            await page.Wait(Find("[data-call-input=active]")+".value==="+J(flag)+"&&"+
                Find("[data-call-input=points]")+".value==="+J(root)+"&&"+
                Find("#widget-call-result")+".value==="+J(root));
        }
        var basis=new{id=left,field="Action",version=Control(left)["version"].I()};
        var expired=new{basis.id,basis.field,basis.version,saveGroup=new[]{basis},widgetRevision=11};
        That((await page.Eval(Inside("call('/api/propose',"+J(expired)+").then(()=>false,e=>e.status===409&&e.code==='stale_revision')")))!.GetValue<bool>(),"Stale owner connection not blocked");
        await Edit();
        That((await page.Eval(Inside("['active','points'].every(n=>document.querySelector('[data-call-input='+n+']').options.length===3)&&$('widget-call-result').options.length===2&&$('widget-call-editor').textContent.includes("+J(left)+")")))!.GetValue<bool>(),"Wrong available states");
        foreach(string bad in new[]{"","2147483648","-2147483649","1.0"}){
            await page.Fill(step,bad);await page.Click(apply);
            await page.Wait(Find("#widget-call-editor output")+".textContent.includes('32')");
        }
        await page.Fill(picker,ns+"Flip");
        await page.Fill(Find("[data-call-input=ready]"),"literal");
        await page.Fill(Find("[data-call-literal=ready]"),"false");
        await page.Fill(Find("#widget-call-result"),flag);
        await page.Click(Find("#widget-call-cancel"));
        await page.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));
        Console.WriteLine("WIDGET exact source and result types, invalid int and alternate bool cancelled");
        async Task ChangeStep(int revision){
            await Edit();await page.Wait(step+".value==='4'");
            await page.Fill(step,"5");await page.Click(apply);
            await page.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled&&draftCandidate(layoutDirty()[0]).arguments[2].literal===5"));
            widget=await Widget();
            That(Control(left)["binding"]!["arguments"]![2]!["literal"].I()==4&&Frames(store).Count==revision-1,"Auto Save");
            if(revision==13){
                var conflict=(await Route(12,[Adjust(7)]))["task"].S();
                await review(conflict,true);await page.Click(UI("worker-approve"));
                await page.Wait(UI("worker-review-status")+".textContent.includes('미저장 초안')");
                await page.Click(UI("worker-reject"));
                await page.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(conflict)+"&&x.rejected)");
                That(Frames(store).Count==12,"Conflicting approval replaced owner draft");
            }
            Console.WriteLine("WIDGET saving Action r"+revision);
            await page.Click(Inside(UI("layout-save")));
            await page.Wait(Inside("!tableGroup"));
            Console.WriteLine("WIDGET Action status "+(await page.Eval(Inside("$('layout-status').textContent"))).S());
            await page.Wait(model+".info.revision==="+revision+"&&!"+Inside(UI("layout-undo"))+".disabled");
            var saved=Frames(store).Last().Commit;
            That(saved["WorkerOrigin"]==null&&saved["Changes"]!.AsArray().Count==1&&
                saved["Changes"]![0]!["Target"]!["ObjectId"].S()==left&&saved["Changes"]![0]!["Target"]!["FieldId"].S()=="Action","Save escaped Action");
        }
        await ChangeStep(13);
        await page.Click(Inside(UI("layout-undo")));
        await page.Wait(model+".info.revision===14&&"+Inside("!layoutDirty().length"));
        await ChangeStep(15);
        await page.Click(Inside(UI("layout-close")));
        widget=await Widget();
        var updated=Control(left)["binding"]!.DeepClone();
        int actual=updated["arguments"]![2]!["literal"].I();
        That(actual==5&&Control(right)["binding"]!["result"].S()==flag,"MCP did not read user Save");
        updated["arguments"]![2]!["literal"]=actual+1;
        var next=new{id=left,field="Action",version=Control(left)["version"].I(),value=updated};
        await Route(12,[next],true);
        await Approve((await Route(15,[next]))["task"].S(),16);
        widget=await Widget();
        That(JsonNode.DeepEquals(updated,Control(left)["binding"])&&
             (await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Follow-up lost draft");
        Console.WriteLine("WIDGET r13 owner step 5 only, conflict held, Undo r14 step 4, r15 step 5 read via MCP, approved r16 step 6");
    }
}
