using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    const string SplitId="Test.Numeric::Split";
    public Task LocalMcpOutputs()=>PanelScenario(true,screensOnly:true,packLinks:true,gates:true,outputs:true);

    static void OutputPack(string source)
    {
        string folder=Path.Combine(source,"packs","Numeric");
        string doc=File.ReadAllText(Path.Combine(folder,"pack.cpack"));
        string sig="(int n, out int bonus, int delta, out bool active) -> int";
        HostTools.WriteFixtureText(Path.Combine(folder,"pack.cpack"),doc.Insert(doc.LastIndexOf('}'),
            "element Split function \"Split.celem\"; element Divide implementation \"Divide.celem\"; "));
        Write(folder,"Split.celem","function "+SplitId+" "+sig+" { provide "+SplitId+" with Test.Numeric::Divide; }");
        Write(folder,"Divide.celem","implementation Test.Numeric::Divide for "+SplitId+" "+sig+" { body common \"Divide.csbody\"; body linux \"LinuxDivide.csbody\"; }");
        const string body="""
            bonus=n+7;
            active=n<5;
            System.Console.WriteLine("Split "+n+" "+bonus+" "+active);
            if(n==8)throw new System.InvalidOperationException("Deliberate failure after outputs");
            return n+delta;
            """;
        Write(folder,"LinuxDivide.csbody",body);
        Write(folder,"Divide.csbody",body.Replace("return n+delta;","return delta==-5 ? 1000 : n+delta;"));
    }

    async Task ReviewOutputs(NativeMcpClient client,Page p,string scopeId,string store,Func<string,Task> open,
        Func<string,int,Task> accept,string draft)
    {
        const string root="Blank.Panel::Widget__Board",other="Blank.Panel::Widget__More",left=root+"__Left",
            projectId="shared",model="editors.get('shared')";
        string Inside(string js)=>"document.querySelector('iframe[data-project=shared]').contentWindow.eval("+J(js)+")";
        string Find(string selector)=>Inside("document.querySelector("+J(selector)+")");
        async Task<JsonNode> Read()=> (await client.Tool("workspace_list",new{scopeId,projectId}))["widget"]!;
        var spec=await Read();
        var f=spec["outputFunctions"]!.AsArray().Single(x=>x!["id"].S()==SplitId)!;
        That(!spec["functions"]!.AsArray().Any(x=>x!["id"].S()==SplitId)&&f["inputs"]![1]!["name"].S()=="delta"&&
            f["outputs"]![0]!["name"].S()=="bonus"&&f["outputs"]![1]!["type"].S()=="bool","Incorrect output discovery");
        JsonNode Row(string id)=>spec["controls"]!.AsArray().Single(x=>x!["id"].S()==id)!;
        var before=Row(other+"__Left").DeepClone();
        JsonObject Route()=>new(){
            ["$ref"]=SplitId,["packVersion"]=f["packVersion"].S(),["signature"]=f["signature"].S(),
            ["arguments"]=new JsonArray(new JsonObject{["name"]="n",["source"]=root},new JsonObject{["name"]="delta",["literal"]=1}),
            ["result"]=root,["outputs"]=new JsonArray(new JsonObject{["name"]="bonus",["state"]=other},
                new JsonObject{["name"]="active",["state"]=TwinId}),
            ["enabledWhen"]=FlagId,["next"]=other,["nextWhen"]=FlagId};
        object Change(string id,JsonObject value)=>new{id,field="Action",version=Row(id)["version"].I(),value};
        Task<JsonNode> Stage(int revision,JsonObject value,bool error=false){
            var sibling=before["binding"]!.DeepClone().AsObject();
            sibling["arguments"]![1]!["literal"]=8;
            object[] changes=error?[Change(other+"__Left",sibling),Change(left,value)]:[Change(left,value)];
            return client.Tool("workspace_stage",new{scopeId,projectId,revision,changes},error);
        }
        foreach(string bad in new[]{root,FlagId,"Board","Unknown::Widget__More",""}){
            var a=Route();a["outputs"]![0]!["state"]=bad;await Stage(18,a,true);
        }
        var b=Route();b.Remove("outputs");await Stage(18,b,true);
        b=Route();b["outputs"]!.AsArray().RemoveAt(1);await Stage(18,b,true);
        b=Route();b["outputs"]![1]!["name"]="bonus";await Stage(18,b,true);
        b=Route();b["packVersion"]="2";await Stage(18,b,true);
        b=Route();b["signature"]="(int n) -> int";await Stage(18,b,true);
        b=Route();b["arguments"]![1]!["literal"]=false;await Stage(18,b,true);
        That(Frames(store).Count==18,"Invalid output route partly applied");
        await accept((await Stage(18,Route()))["task"].S(),19);
        spec=await Read();
        bool Used(string id)=>spec["membership"]!["items"]!.AsArray().Single(x=>x!["id"].S()==id)!["uses"]!.AsArray()
            .Any(x=>x!["button"].S()==left&&x["slot"].S()=="out/active");
        That(Used(TwinId)&&!Used(FlagId),"Missing output dependency");
        Task<JsonNode> Destination(string name,string state,bool fail=false)=>client.Tool("workspace_inspect",
            new{scopeId,projectId,id=left,bindingRevision=19,preview=new{name,state}},fail);
        await Destination("bonus",root,true);
        await Destination("return",other,true);
        await Destination("active",other,true);
        var preview=await Destination("active",FlagId);
        var routed=Route();routed["outputs"]![1]!["state"]=FlagId;
        That(JsonNode.DeepEquals(preview["proposal"]!["changes"]![0]!["value"],routed)&&
            !preview["outputs"]![0]!["states"]!.AsArray().Any(s=>s!["id"].S()==root)&&Frames(store).Count==19,"Output preview changed another port");
        b=Route();b["arguments"]![1]!["literal"]=7;
        string stale=(await Stage(19,b))["task"].S();
        await open(root);
        var launch=Find("[data-call-edit='"+left+"']");var bonus=Find("[data-call-output=bonus]");var active=Find("[data-call-output=active]");
        async Task Edit(int revision){
            await p.Click(launch);
            await p.Wait(bonus+"?.value==="+J(other)+"&&"+active+"?.value==="+J(TwinId));
            await p.Fill(bonus,root);await p.Click(Find("#widget-call-apply"));
            await p.Wait(Inside("$('widget-call-editor').querySelector('output').textContent.includes('같은 상태')&&!layoutDirty().length"));
            if(revision==0){
                await p.Click(Find("#widget-call-cancel"));await p.Wait(Inside("!$('widget-call-editor')&&!layoutDirty().length"));return;
            }
            await p.Fill(bonus,other);await p.Fill(active,FlagId);
            await p.Click(Find("#widget-call-apply"));await p.Wait(Inside("layoutDirty().length===1&&!$('layout-save').disabled"));
            That(Frames(store).Count==revision-1,"Draft auto saved");
            await p.Click(Inside("$('layout-save')"));
            await p.Wait(model+".info.revision==="+revision+"&&"+Inside("!layoutDirty().length&&!$('layout-undo').disabled"));
            var c=Frames(store).Last().Commit;
            That(c["WorkerOrigin"]==null&&c["Changes"]!.AsArray().Count==1&&c["Changes"]![0]!["Target"]!["ObjectId"].S()==left,"Owner Save wrong scope");
        }
        await Edit(0);await Edit(20);
        await p.Click(Inside("$('layout-undo')"));await p.Wait(model+".info.revision===21&&"+Inside("!layoutDirty().length"));
        spec=await Read();That(Used(TwinId)&&!Used(FlagId)&&JsonNode.DeepEquals(Row(left)["binding"],Route()),"Output Undo");
        That(!(await client.Tool("workspace_changes",new{scopeId,projectId,task=stale}))[0]!["review"]!["current"]!.GetValue<bool>(),"Stale proposal");
        await Edit(22);await p.Click(Inside("$('layout-close')"));
        spec=await Read();That(!Used(TwinId)&&Used(FlagId),"Dependency after Save");
        var final=Row(left)["binding"]!.DeepClone().AsObject();final["arguments"]![1]!["literal"]=3;
        await Stage(19,final,true);
        packTask=(await Stage(22,final))["task"].S();await accept(packTask,23);
        spec=await Read();
        That(JsonNode.DeepEquals(Row(other+"__Left"),before)&&JsonNode.DeepEquals(Row(left)["binding"],final)&&
            (await p.Eval(Inside(draft+".dirty&&"+draft+".input.value==='return 987654;'")))!.GetValue<bool>(),"Unrelated control or draft changed");
        Console.WriteLine("OUTPUTS r19 return + int/bool out, duplicate/missing/type/ID rejected, cancel, ordinary Save r20 Undo r21 Save r22 stale, MCP readback + approval r23");
    }
}
