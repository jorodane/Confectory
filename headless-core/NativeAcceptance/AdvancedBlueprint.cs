using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    static string LogBody(string label)=>"Console.WriteLine("+J(label)+"); return;";
    static async Task<JsonNode> Graph(Page page,string id,string view,int revision)
    {
        string state=Page.State(id,view);
        await page.Wait(state+".saved.graphRevision==="+revision);
        return (await page.Eval(state+".saved.graph"))!;
    }
    static JsonNode Node(JsonNode graph,string id)=>graph["nodes"]!.AsArray().Single(x=>x?["id"].S()==id)!;
    static JsonNode ByKind(JsonNode graph,string kind)=>graph["nodes"]!.AsArray().Single(x=>x?["kind"].S()==kind)!;
    static string[] Order(JsonNode graph)
    {
        var edge=graph["edges"]!.AsArray().ToDictionary(x=>x!["from"].S(),x=>x!["to"].S());
        var result=new List<string>();string current=graph["entry"].S();
        while(current!="exit:return"){That(!result.Contains(current),"Cycle in projected graph");result.Add(current);current=edge[current];}
        return result.ToArray();
    }
    static async Task CompoundDraft(Page page,string id,string slot,string a,string b)
    {
        var form=Page.Field(id,slot);
        await page.Fill(form+"?.querySelector('[data-part=\"insert-kind\"]')","compound");
        await page.Fill(form+"?.querySelector('[data-part=\"compound-first\"]')",a);
        await page.Fill(form+"?.querySelector('[data-part=\"compound-second\"]')",b);
    }
    static object CompoundValue(string a,string b)=>new{kind="compound",children=new[]{a,b}};
    static async Task Toggle(Page p,string id,string field,bool present,bool compound=true)
    {await p.Input(id,field,present?"true":"false");await p.Button(id,field,present?(compound?"그룹 Undo 저장":"셀 Undo 저장"):(compound?"복합 셀 삭제 저장":"셀 삭제 저장"));}

    public async Task NestedCompound()
    {
        string source=Path.Combine(tools.Root,"recursive-compound"),store=source+"-store";
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string caller=Id("StartBody"),created=Id("Compose_Body"),imported=Id("FirstBody"),other=Id("SecondBody");
        string group="",nested="",leaf="",outside="";JsonNode? oldBasis=null;
        const string slot="insert:result:exit:return";
        const string main="Console.WriteLine(\"compose=\" + calls.Compose.Invoke(10)); Console.WriteLine(\"first=\" + calls.First.Invoke()); return 0;";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(caller);await page.Open(imported);await page.Open(other);}
            var independent=await Graph(r,other,"group",1);
            await DraftFunction(p,caller,"Compose","return value + 1;",blueprint:true);await p.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})await page.Open(created);
            await Monitor(p);await Monitor(q);
            await CompoundDraft(p,created,slot,LogBody("A"),LogBody("B"));await q.Input(created,slot,"return;");
            await Rebut(p,q,created,slot,created,slot,store);await q.Button(created,slot,"초안 취소");
            await p.Button(created,slot);await r.Confirm(created,slot,CompoundValue(LogBody("A"),LogBody("B")));
            var cg=await Graph(r,created,"$graph",2);group=ByKind(cg,"graph")["id"].S();
            That(Order(ByKind(cg,"graph")["graph"]!).SequenceEqual(["first","second"]),"Native compound order");
            await p.Save(created,"node:"+group+"/first",LogBody("A edited"),LogBody("A edited"));
            await q.Save(created,"node:"+group+"/second",LogBody("B edited"),LogBody("B edited"));
            string mid="insert:"+group+"/first:"+group+"/second";
            await CompoundDraft(p,created,mid,LogBody("inner A"),LogBody("inner B"));await p.Button(created,mid);
            await r.Confirm(created,mid,CompoundValue(LogBody("inner A"),LogBody("inner B")));
            cg=await Graph(r,created,"$graph",3);
            string nestedLocal=ByKind(Node(cg,group)["graph"]!,"graph")["id"].S();nested=group+"/"+nestedLocal;
            string leafSlot="insert:"+nested+"/first:"+nested+"/second";
            await p.Save(created,leafSlot,LogBody("leaf"),LogBody("leaf"));
            cg=await Graph(r,created,"$graph",4);
            leaf=nested+"/"+Order(Node(Node(cg,group)["graph"]!,nestedLocal)["graph"]!)[1];
            await q.Save(created,"node:"+leaf,LogBody("leaf edited"),LogBody("leaf edited"));
            await p.Save(created,"insert:"+group+":exit:return",LogBody("outside"),LogBody("outside"));
            cg=await Graph(r,created,"$graph",5);outside=Order(cg)[^1];
            await Toggle(p,created,"cell:presence:"+nested,false);await r.Confirm(created,"cell:presence:"+nested,false);
            That((await p.Eval(Page.State(created,"node:"+leaf)+".input.disabled"))!.GetValue<bool>(),"Nested descendant remained editable");
            await Toggle(p,created,"cell:presence:"+nested,true);await r.Confirm(created,"cell:presence:"+nested,true);
            await r.Confirm(created,"node:"+leaf,LogBody("leaf edited"));
            // The same operation on an admitted imported graph.
            await CompoundDraft(q,imported,"insert:after:exit:return",LogBody("import A"),LogBody("import B"));
            await q.Button(imported,"insert:after:exit:return");await r.Confirm(imported,"insert:after:exit:return",CompoundValue(LogBody("import A"),LogBody("import B")));
            var ig=await Graph(r,imported,"group",2);string importGroup=Order(ig)[^1];
            await q.Save(imported,"insert:"+importGroup+"/first:"+importGroup+"/second",LogBody("import mid"),LogBody("import mid"));
            await p.Save(caller,"body:common",main,main);
            await q.Input(created,"node:"+leaf,"return;");
            oldBasis=await q.Eval("(()=>{const f="+Page.State(created,"node:"+leaf)+";return {id:"+J(created)+",field:"+J("node:"+leaf)+",version:f.saved.version,basis:currentBasis(f)}})()");
            await p.Input(created,"cell:presence:"+group,"false");
            await Rebut(p,q,created,"cell:presence:"+group,created,"cell:presence:"+group,store,"복합 셀 삭제 저장");
            await Consent(p,q,created,"cell:presence:"+group,created,"cell:presence:"+group,"복합 셀 삭제 저장");
            await r.Confirm(created,"cell:presence:"+group,false);
            That((await q.Eval(Page.State(created,"node:"+leaf)+".input.disabled&&"+Page.State(created,"node:"+leaf)+".input.value==='return;'"))!.GetValue<bool>(),"Deep draft not parked");
            That(await Api(p,"/api/propose",new{id=created,field="node:"+leaf,version=2})==409,"Hidden descendant write accepted");
            That(JsonNode.DeepEquals(await Graph(r,other,"group",1),independent),"Unrelated graph changed");
            await TargetOnly(p);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        var removed=await Build(store,revision,digest,"portable");
        try
        {
            string output=removed["stdout"].S();
            That(output.Contains("outside",StringComparison.Ordinal)&&output.Contains("compose=11",StringComparison.Ordinal)&&!output.Contains("leaf edited",StringComparison.Ordinal)&&output.Contains("import mid",StringComparison.Ordinal),"Removed subtree still executed");
        }
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(created);
            await p.Confirm(created,"node:"+leaf,LogBody("leaf edited"));await p.Confirm(created,"cell:presence:"+group,false);
            await Toggle(p,created,"cell:presence:"+group,true);await p.Confirm(created,"cell:presence:"+group,true);
            await p.Confirm(created,"node:"+leaf,LogBody("leaf edited"));
            var stale=await ApiResult(p,"/api/propose",oldBasis!);That(stale[0].I()==409,"Old descendant basis accepted");
        }
        var restored=await Build(store,revision+1,digest,"portable");
        try
        {
            string output=restored["stdout"].S();
            That(output.IndexOf("A edited",StringComparison.Ordinal)<output.IndexOf("inner A",StringComparison.Ordinal)&&output.Contains("leaf edited",StringComparison.Ordinal)&&output.Contains("B edited",StringComparison.Ordinal)&&output.Contains("outside",StringComparison.Ordinal),"Restored nested order/values");
            var lower=await tools.Probe("--lower-overlay-blueprint-test",store,(revision+1).ToString(),created);
            That(lower["nodes"]!.AsArray().Any(x=>x.S()==leaf),"Established lowering omitted restored deep node");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(restored,tools.BuildTemp);}
        pass("native nested compound creation, private edge insertion, descendant guards, parked deep draft and subtree Undo, imported compound and actual lowering/Build");
    }

    static async Task<JsonNode> CallDraft(Page p,string id,string slot,string feature,Dictionary<string,object> args)
    {
        string form=Page.Field(id,slot);
        await p.Fill(form+"?.querySelector('[data-part=\"insert-kind\"]')","call");
        await p.Fill(form+"?.querySelector('[data-part=\"call-feature\"]')",feature);
        foreach(var (name,binding) in args)
        {
            var node=Parse(J(binding));
            if(node["local"] is { } local)await p.Fill(form+"?.querySelector("+J("[data-arg-binding=\""+name+"\"]")+")","local:"+local.S());
            else if(node["input"] is { } input)await p.Fill(form+"?.querySelector("+J("[data-arg-binding=\""+name+"\"]")+")","input:"+input.S());
            else if(node["node"] is { } reference)await p.Fill(form+"?.querySelector("+J("[data-arg-binding=\""+name+"\"]")+")","node:"+reference.S()+(node["output"] is { } output?":"+output.S():""));
            else
            {
                var value=node["constant"]!;string text=value is JsonValue json&&json.TryGetValue<string>(out var str)?str:value.ToJsonString();
                await p.Fill(form+"?.querySelector("+J("[data-arg-value=\""+name+"\"]")+")",text);
            }
        }
        return Parse(J(new{kind="call",feature,arguments=args}));
    }
    static async Task BindingDraft(Page p,string id,string field,object binding)
    {
        var node=Parse(J(binding));string form=Page.Field(id,field);
        string choice=node["local"] is { } local?"local:"+local.S():node["node"] is { } reference?"node:"+reference.S()+(node["output"] is { } output?":"+output.S():""):node["input"] is { } input?"input:"+input.S():"constant";
        await p.Fill(form+"?.querySelector('[data-part=\"binding-choice\"]')",choice);
        if(choice=="constant")
        {
            var value=node["constant"]!;string text=value is JsonValue json&&json.TryGetValue<string>(out var str)?str:value.ToJsonString();
            await p.Fill(form+"?.querySelector('[data-part=\"binding-value\"]')",text);
        }
    }
    static async Task BindingSave(Page p,string id,string field,object binding)
    {await BindingDraft(p,id,field,binding);await p.Button(id,field);await p.Confirm(id,field,binding);}
    static async Task RejectSubmit(Page p,string id,string field,object invalid,string store,string expected,int expectedStatus=400)
    {
        var before=Snapshot(store);
        // Wait for the actual targeted submission and capture its response.
        // An unrelated live event may overwrite the status text afterwards;
        // an earlier status string by itself is not rejection evidence.
        await p.Eval("(()=>{const original=window.fetch;window.nativeInvalidResponse=null;window.fetch=async(path,options)=>{if(path==='/api/submit'){const body=JSON.parse(options.body);if(body.id==="+J(id)+"&&body.field==="+J(field)+"){body.value="+J(invalid)+";options={...options,body:JSON.stringify(body)};window.fetch=original;const response=await original(path,options);window.nativeInvalidResponse={status:response.status,body:await response.clone().json()};return response}}return original(path,options)}})()");
        await p.Button(id,field);
        try{await p.Wait("window.nativeInvalidResponse!==null");}
        catch(TimeoutException error)
        {
            var state=await p.Eval("({status:"+Page.State(id,field)+"?.state.textContent,pending:Boolean("+Page.State(id,field)+"?.pending)})");
            throw new TimeoutException("Expected invalid submission was not delivered: "+state,error);
        }
        var response=(await p.Eval("window.nativeInvalidResponse"))!;
        That(response["status"].I()==expectedStatus&&response["body"]!["error"].S()==expected,"Wrong invalid submission response: "+response);
        await p.Wait("!"+Page.State(id,field)+".pending&&"+Page.State(id,field)+".dirty");Same(store,before);
    }

    public async Task TypedCalls()
    {
        string source=Path.Combine(tools.Root,"typed-calls"),store=source+"-store";
        await tools.Emit(source);
        string bonus=Id("Bonus"),external="Integrated.Lib::Externalfn",caller=Id("StartBody"),created=Id("Compose_Body"),imported=Id("FirstBody");
        Write(source,"bonus.celem",$"function {bonus} (int n) -> int {{ provide {bonus} with {Id("BonusBody")}; }}");
        Write(source,"bonus-body.celem",$"implementation {Id("BonusBody")} for {bonus} (int n) -> int {{ body common \"bonus.csbody\"; }}");
        Write(source,"bonus.csbody","Console.WriteLine(\"bonus=\" + n); return n + 2;");
        Write(source,"lib/function.celem",$"function {external} (string label, bool ready, int n) -> int {{ provide {external} with Integrated.Lib::ExternalBody; }}");
        Write(source,"lib/body.celem",$"implementation Integrated.Lib::ExternalBody for {external} (string label, bool ready, int n) -> int {{ body common \"external.csbody\"; }}");
        Write(source,"lib/external.csbody","Console.WriteLine(\"external:\" + label + \":\" + ready + \":\" + n); return n;");
        Write(source,"start-body.celem",File.ReadAllText(Path.Combine(source,"start-body.celem")).Replace("as Bonus ()","as Bonus (int)").Replace("as Externalfn ()","as Externalfn (string, bool, int)"));
        Write(source,"start.csbody","return calls.Bonus.Invoke(2) + calls.Externalfn.Invoke(\"initial\", false, 0);");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string callOne="",callTwo="";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(caller);await page.Open(imported);}
            var value=await CallDraft(p,imported,"insert:after:exit:return",bonus,new(){{"n",new{constant=4}}});
            await p.Button(imported,"insert:after:exit:return");await r.Confirm(imported,"insert:after:exit:return",value);
            await Toggle(p,imported,"group",false);await r.Confirm(imported,"group",false);
            await Toggle(p,imported,"group",true);await r.Confirm(imported,"group",true);
            await DraftFunction(p,caller,"Compose","return value + 1;",blueprint:true);await p.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})await page.Open(created);
            await Monitor(p);await Monitor(q);
            const string rootSlot="insert:result:exit:return";
            await p.Save(created,rootSlot,LogBody("anchor"),LogBody("anchor"));var cg=await Graph(r,created,"$graph",2);
            string anchor=Order(cg)[^1],left="insert:result:"+anchor,right="insert:"+anchor+":exit:return";
            var first=await CallDraft(p,created,left,bonus,new(){{"n",new{input="value"}}});
            var second=await CallDraft(q,created,right,external,new(){{"label",new{constant="한글"}},{"ready",new{constant=true}},{"n",new{constant=7}}});
            await RejectSubmit(p,created,left,new{kind="call",feature=bonus,arguments=new{n=new{constant="wrong"}}},store,"Invalid field value");
            await RejectSubmit(p,created,left,new{kind="call",feature=bonus,arguments=new{n=new{input="missing"}}},store,"Invalid field value");
            await p.Button(created,left);await q.Button(created,right);await r.Confirm(created,left,first);await r.Confirm(created,right,second);
            cg=await Graph(r,created,"$graph",4);
            await Graph(p,created,"$graph",4);await Graph(q,created,"$graph",4);
            var calls=cg["nodes"]!.AsArray().Where(n=>n?["kind"].S()=="call").ToArray();
            callOne=calls.Single(n=>n!["feature"].S()==bonus)!["id"].S();callTwo=calls.Single(n=>n!["feature"].S()==external)!["id"].S();
            That(calls.All(x=>x!["implementation"] is null),"Native calls unexpectedly have code records");
            string firstN="arg:"+callOne+":n",secondN="arg:"+callTwo+":n",label="arg:"+callTwo+":label";
            await BindingDraft(p,created,secondN,new{constant=99});await RejectSubmit(p,created,secondN,new{node=callTwo},store,"Invalid field value");
            await p.Button(created,secondN,"초안 취소");
            string Cell(string id)=>"windows.get("+J(created)+").card.querySelector("+J("[data-cell-id='"+id+"']")+")";
            string Output(string id)=>Cell(id)+".querySelector('[data-output-pin=return]')";
            string Target(string name)=>"document.querySelector("+J("#window-popup [data-binding-field='"+name+"']")+")";
            int beforePins=Frames(store).Count;
            await p.Click(Cell(callOne)+".querySelector('[data-input-pin=n]')");
            That((await p.Eval("document.activeElement==="+Page.State(created,firstN)+".bindingForm.choice"))!.GetValue<bool>(),"Input pin did not focus shared binding field");
            await p.PointerClick(Output("result"));
            try{await p.Wait(Target(firstN)+"!==null");}catch(TimeoutException error){throw new InvalidOperationException("First output pin choices: "+(await p.Eval("JSON.stringify({popup:document.querySelector('#window-popup').textContent,hidden:document.querySelector('#window-popup').hidden,options:"+Page.State(created,firstN)+".bindingForm.options,disabled:"+Page.State(created,firstN)+".bindingForm.choice.disabled})")),error);}
            await p.Wait(Target(firstN)+"?.disabled===false");await p.PointerClick(Target(firstN));
            That((await p.Eval(Page.State(created,firstN)+".dirty&&"+Page.State(created,firstN)+".bindingForm.choice.value==='node:result'"))!.GetValue<bool>()&&Frames(store).Count==beforePins,
                "Output pin implicitly confirmed or did not set native draft");
            await p.Button(created,firstN);await p.Confirm(created,firstN,new{node="result"});
            await p.PointerClick(Output(callOne));
            try{await p.Wait(Target(secondN)+"!==null");}catch(TimeoutException error){throw new InvalidOperationException("Output pin choices: "+(await p.Eval("JSON.stringify({popup:document.querySelector('#window-popup').textContent,hidden:document.querySelector('#window-popup').hidden,options:"+Page.State(created,secondN)+".bindingForm.options,disabled:"+Page.State(created,secondN)+".bindingForm.choice.disabled})")),error);}
            That((await p.Eval(Target(firstN)+"===null&&"+Target(label)+"===null"))!.GetValue<bool>(),"Output picker admitted incompatible or self target");
            await p.Wait(Target(secondN)+"?.disabled===false");await p.PointerClick(Target(secondN));await p.Wait(Page.State(created,secondN)+".dirty&&"+Page.State(created,secondN)+".bindingForm.choice.value==="+J("node:"+callOne));
            await BindingDraft(q,created,label,new{constant="최종"});
            await p.Button(created,secondN);await q.Button(created,label);await r.Confirm(created,secondN,new{node=callOne});await r.Confirm(created,label,new{constant="최종"});
            await BindingSave(p,created,"arg:"+callTwo+":ready",new{constant=false});
            await BindingSave(p,created,"$return-binding",new{node=callTwo});
            // The document and public layout editors share operand controls.
            // The pin remains one delta, including its nested producer.
            var expression=new{binary=new{@operator="+",operands=new object[]{new{node=callOne},new{constant=2}}}};
            await p.Click(Cell(callTwo)+".querySelector('[data-input-pin=n]')");
            string target=Page.State(created,secondN);
            await p.Wait("!"+target+".bindingForm.edit.disabled && "+target+".bindingForm.choice.value==="+J("node:"+callOne));
            // A graph update can recycle the pin row between mouse-down and mouse-up.
            // Observe the actual hit, then require a stable button for dispatch.
            await p.Eval("new Promise(resolve=>requestAnimationFrame(()=>requestAnimationFrame(()=>resolve(true))))");
            await p.PointerClick(target+".bindingForm.edit");
            await p.PointerClick("document.getElementById('linear-expression-document')");
            await p.Fill("document.getElementById('linear-source-document-1')","constant");
            await p.Fill("document.getElementById('linear-value-document-1')","2");
            await p.PointerClick("document.querySelector('dialog[data-binding-editor] > button')");
            await p.Wait(Page.State(created,secondN)+".dirty");
            await p.Button(created,secondN);await p.Confirm(created,secondN,expression);
            await r.Confirm(created,secondN,expression);
            await BindingDraft(p,created,secondN,new{constant=1});
            await RejectSubmit(p,created,secondN,new{binary=new{@operator="+",operands=new object[]{new{node=callTwo},new{constant=2}}}},store,"Invalid field value");
            await p.Button(created,secondN,"초안 취소");
            // A live dependent prevents deleting its producer.
            await p.Input(created,"cell:presence:"+callOne,"false");await p.Button(created,"cell:presence:"+callOne,"셀 삭제 저장");
            await p.Wait(Page.State(created,"cell:presence:"+callOne)+".state.textContent.includes('graph_dependency')");
            await p.Button(created,"cell:presence:"+callOne,"초안 취소");
            const string main="Console.WriteLine(\"compose=\" + calls.Compose.Invoke(10)); Console.WriteLine(\"first=\" + calls.First.Invoke()); return 0;";
            await p.Save(caller,"body:common",main,main);await TargetOnly(p);Same(source,original);
        }
        int revision=Frames(store).Count;Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var r=await Login(server,"reader");await r.Open(created);
            await r.Confirm(created,"arg:"+callTwo+":n",new{binary=new{@operator="+",operands=new object[]{new{node=callOne},new{constant=2}}}});await r.Confirm(created,"$return-binding",new{node=callTwo});
        }
        var receipt=await Build(store,revision,digest,"portable");
        try
        {
            string output=receipt["stdout"].S();
            That(output.Contains("bonus=11",StringComparison.Ordinal)&&output.Contains("external:최종:False:15",StringComparison.Ordinal)&&output.Contains("compose=15",StringComparison.Ordinal),"Actual chained call output: "+output);
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("native typed same/dependency-pack calls, independent argument and prior-output/return binding, invalid/self binding refusal, dependent deletion guard, replay and actual chained execution with native typed pin interactions and exact local draft");
    }
}
