using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string MathId="Test.Numeric::Boost";
    public Task LocalMcpLink()=>PanelScenario(true,screensOnly:true,packLinks:true);

    static string AddWidgetPacks(string source,string project,bool gates,bool fork)
    {
        string declarations="";
        foreach(var name in new[]{"Numeric","Second","Idle","Wrong","Partial","Long"}){
            string ns="Test."+name,dir=Path.Combine(source,"packs",name);
            Directory.CreateDirectory(dir);
            declarations+=$"registry {ns} \"packs/{name}/pack.cpack\";\n";
            if(name!="Idle")declarations+=$"dependency {ns} version \"{(name=="Wrong"?"2":"1")}\";\n";
            string flag="";
            if(gates&&name=="Numeric"){
                flag="element Flip function \"Flip.celem\"; element Invert implementation \"Invert.celem\";";
                Write(dir,"Flip.celem","function Test.Numeric::Flip (bool prior) -> bool { provide Test.Numeric::Flip with Test.Numeric::Invert; }");
                Write(dir,"Invert.celem","implementation Test.Numeric::Invert for Test.Numeric::Flip (bool prior) -> bool { body common \"Invert.csbody\"; }");
                // Count actual provider calls, including any accidental render-time
                // dispatch. Both player processes must start with a clean counter.
                Write(dir,"Invert.csbody",fork?"""
                    var domain=System.AppDomain.CurrentDomain;
                    int count=(int)(domain.GetData("test.flip.count")??0);
                    if(count>=4||prior!=(count%2==1))throw new System.InvalidOperationException("Unexpected Flip call");
                    domain.SetData("test.flip.count",++count);
                    System.Console.WriteLine("Flip#"+count);
                    return !prior;
                    """:"return !prior;");
            }
            Write(dir,"pack.cpack",$$"""
                pack {{ns}} version "1" {
                  standalone false;
                  element Boost function "Boost.celem";
                  element Compute implementation "Compute.celem";{{flag}}
                }
                """);
            string sig="(int n, int delta) -> "+(name=="Long"?"long":"int");
            Write(dir,"Boost.celem",$"function {ns}::Boost {sig} {{ provide {ns}::Boost with {ns}::Compute; }}");
            string bodies=name=="Partial"?"body windows \"Common.csbody\";":"body common \"Common.csbody\";";
            Write(dir,"Common.csbody","return n - delta;");
            if(name=="Numeric"){
                bodies+=" body linux \"Linux.csbody\"; body windows \"Windows.csbody\";";
                Write(dir,"Linux.csbody","return n + delta + 1;");
                Write(dir,"Windows.csbody","return delta + 1 + n;");
            }
            Write(dir,"Compute.celem",$"implementation {ns}::Compute for {ns}::Boost {sig} {{ {bodies} }}");
        }
        return project.Insert(project.LastIndexOf('}'),declarations);
    }

    async Task ReviewPackCalls(NativeMcpClient client,Page page,string scopeId,string store,
        Func<string,Task> open,Func<string,int,Task> accept,Func<string,bool,Task> review,string draft,bool gates,bool multi=false)
    {
        const string root="Blank.Panel::Widget__Board",other="Blank.Panel::Widget__More",projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        async Task<JsonNode> Widget()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Widget();
        var list=spec["functions"]!.AsArray();
        Console.WriteLine("PACK options "+list.ToJsonString());
        var fn=list.Single(x=>x!["id"].S()==MathId)!;
        var hit=list.Single(x=>x!["id"].S()=="Confectory.BaseUI::RoundedHit")!;
        That(hit["signature"].S()=="(int[] bounds, int radius, int x, int y) -> bool"&&
            new[]{"linux","portable","windows"}.All(k=>hit["targets"]![k].S()=="common"),"BaseUI array provider mismatch");
        That(fn["packVersion"].S()=="1"&&fn["targets"]!["linux"].S()=="linux"&&fn["targets"]!["portable"].S()=="common"&&
            list.Any(x=>x!["id"].S()=="Blank.Panel::Boost"&&x["origin"].S()=="project")&&
            list.Where(x=>x!["origin"].S()=="pack"&&(!multi||x["id"].S()!=CheckId)&&(!gates||x["id"].S()!=FlipId)).Select(x=>x!["id"].S()).Order(StringComparer.Ordinal).SequenceEqual(
                new[]{"Confectory.BaseUI::CreateText","Confectory.BaseUI::RoundedHit","Confectory.BaseUI::TextInput","Confectory.WindowPlacement::Create","Confectory.WindowPlacement::Update",MathId,"Test.Second::Boost"}),"Unusable declaration exposed");
        JsonNode Left(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id+"__Left")!;
        object Route(string owner,string id=MathId,string version="1",object? literal=null,string? signature=null){
            var call=new Dictionary<string,object>{
                {"$ref",id},{"signature",signature??fn["signature"].S()},{"packVersion",version},
                {"arguments",new object[]{new{name="n",source=owner},new{name="delta",literal=literal??(owner==root?0:4)}}},{"result",owner}};
            if(owner==root)call["next"]=other;
            return new{id=Left(owner)["id"].S(),field="Action",version=Left(owner)["version"].I(),value=call};
        }
        Task<JsonNode> Stage(object second,bool error=true,int revision=7)=>client.Tool("workspace_stage",new{
            scopeId,projectId,revision,changes=new[]{Route(root),second}},error);
        foreach(var id in new[]{"Boost","Blank.Panel::Boost","Test.Idle::Boost","Test.Wrong::Boost","Test.Numeric::Removed","Test.Partial::Boost","Test.Long::Boost"})
            await Stage(Route(other,id));
        await Stage(Route(other,version:"2"));await Stage(Route(other,literal:true));
        await Stage(Route(other,signature:"(int n) -> int"));await Stage(Route(other),revision:6);
        var cancel=(await Stage(Route(other),false))["task"].S();
        await review(cancel,true);await page.Click("document.getElementById('worker-reject')");
        await page.Wait(model+".mcpState.proposals.some(x=>x.task==="+J(cancel)+"&&x.rejected)");
        That(Frames(store).Count==7,"Invalid or cancelled route saved");
        await accept((await Stage(Route(other),false))["task"].S(),8);
        That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==2,"Pack added declarations");
        await page.Click(Inside("$('history-toggle')"));await page.Wait(Find("[data-call-undo='8']"));
        await page.Click(Find("[data-call-undo='8']"));await page.Wait(model+".info.revision===9");
        await page.Click(Inside("$('history-toggle')"));spec=await Widget();
        That(new[]{root,other}.All(id=>Left(id)["action"].S()=="Blank.Panel::Boost"),"Partial undo");
        await accept((await Stage(Route(other),false,9))["task"].S(),10);
        Console.WriteLine("PACK valid pair only, rejection and grouped Undo 8/9/10");
        await open(root);
        await page.Click(Find("[data-call-edit='"+root+"__Left']"));
        var input=Find("[data-call-literal=delta]");
        await page.Wait(Find("#widget-call-function")+"?.value==="+J(MathId)+"&&"+input+"?.value==='0'");
        await page.Fill(input,"2");await page.Click(Find("#widget-call-apply"));
        await page.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
        await page.Click(Inside("$('layout-save')"));await page.Wait(model+".info.revision===11&&"+Inside("!layoutDirty().length"));
        spec=await Widget();
        That(Frames(store).Last().Commit["WorkerOrigin"]==null&&Frames(store).Last().Commit["Changes"]!.AsArray().Count==1&&
            Left(root)["binding"]!["arguments"]![1]!["literal"].I()==2&&Left(other)["binding"]!["arguments"]![1]!["literal"].I()==4&&
            (await page.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Owner Save or isolation");
        await page.Click(Inside("$('layout-close')"));
        Console.WriteLine("PACK r11 Home Save one literal, MCP readback other=4, entry private draft retained");
    }
}
