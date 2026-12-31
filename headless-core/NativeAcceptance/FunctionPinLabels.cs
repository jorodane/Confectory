using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task FunctionPinLabels()
    {
        string source=Path.Combine(tools.Root,"function-pin-labels"),store=source+"-store",
            callee=Id("Bonus"),caller=Id("StartBody"),graph=Id("Pincaller_Body"),fresh=Id("Labelnew");
        const string amount="$argument-label:amount",delta="$argument-label:delta",count="$argument-label:count",returns="$return-label",slot="insert:result:exit:return";
        await tools.Emit(source);
        // Existing native metadata, not a parallel display model. Actual
        // registered C# contract and caller import use these exact names.
        Write(source,"bonus.celem",$"function {callee} (int amount, int delta, out int count) -> int {{ provide {callee} with {Id("BonusBody")}; value editorArgumentNames = {J(J(new{amount="supplied",count="출력 수량"}))}; value editorReturnName = \"합계\"; }}");
        Write(source,"bonus-body.celem",$"implementation {Id("BonusBody")} for {callee} (int amount, int delta, out int count) -> int {{ body common \"bonus.csbody\"; }}");
        Write(source,"bonus.csbody","count=amount; return amount + delta;");
        Write(source,"start-body.celem",File.ReadAllText(Path.Combine(source,"start-body.celem")).Replace("as Bonus ()","as Bonus (int, int, out int)"));
        Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string node="";int revision;
        string Input(string name)=>"windows.get("+J(graph)+").card.querySelector("+J("[data-cell-id='"+node+"'] [data-input-pin='"+name+"']")+")";
        string Output(string name="return")=>"windows.get("+J(graph)+").card.querySelector("+J("[data-cell-id='"+node+"'] [data-output-pin='"+name+"']")+")";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await Monitor(p);await Monitor(q);
            foreach(var page in new[]{p,q,r})await page.Open(callee);
            await p.Confirm(callee,amount,"supplied");await p.Confirm(callee,returns,"합계");await p.Confirm(callee,delta,"delta");
            That((await r.Eval(Page.State(callee,amount)+".input.disabled"))!.GetValue<bool>(),"Reader may edit label");
            await p.Open(caller);
            await TypedFunction(p,caller,"Pincaller",[("seed","int")],"int","return seed;",true);await p.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            var call=await CallDraft(p,graph,slot,callee,new(){{"amount",new{constant=7}},{"delta",new{constant=3}}});
            await p.Button(graph,slot);await r.Confirm(graph,slot,call);
            var native=await Graph(r,graph,"$graph",2);
            node=Order(native)[^1];
            await p.Wait(Input("amount")+"?.textContent==='supplied : int'&&"+Output()+"?.textContent==='합계 : int'");
            await p.Confirm(callee,count,"출력 수량");
            await p.Wait(Output("count")+"?.textContent==='출력 수량 : int'");
            string pinTarget="arg:"+node+":amount";
            That((await p.Eval(Input("amount")+".dataset.bindingTarget")).S()==pinTarget,"Alias changed native binding ID");
            // Apply the exact position rule to the observed live node with
            // a distinct caller parameter name; exercise mismatch and
            // alias collision fallback without writing any fake graph.
            That((await p.Eval("(()=>{const call=structuredClone("+Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==="+J(node)+"));call.signature.args[0].name='provided';call.signature.args[1].name='other';call.signature.args[2].name='savedCount';const a=callPinPresentation(call);const correct=a?.names.get('provided')==='supplied'&&!a.names.has('other')&&a.names.get('savedCount')==='출력 수량';call.signature.args[1].name='supplied';const ambiguous=callPinPresentation(call)===null;call.signature.args[1].name='other';call.signature.args[1].type='bool';return correct&&ambiguous&&callPinPresentation(call)===null})()"))!.GetValue<bool>(),"Native positional label projection differs");
            await q.Fill(Page.State(callee,delta)+".input","보정 값");
            await BindingDraft(q,graph,pinTarget,new{constant=8});
            await p.Save(callee,amount,"입력 수량","입력 수량");
            await p.Wait(Input("amount")+"?.textContent==='입력 수량 : int'&&"+Input("delta")+"?.textContent==='delta : int'");
            That((await q.Eval(Page.State(graph,pinTarget)+".dirty&&"+Page.State(graph,pinTarget)+".input.value==='8'"))!.GetValue<bool>(),"Label publication discarded independent caller binding draft");
            await q.Button(graph,pinTarget,"초안 취소");
            await q.Button(callee,delta);await r.Confirm(callee,delta,"보정 값");
            await p.Wait(Input("delta")+"?.textContent==='보정 값 : int'");
            await q.Save(callee,count,"출력값","출력값");await p.Wait(Output("count")+"?.textContent==='출력값 : int'");
            // Same display name on opposite sides is legal.
            await p.Save(callee,amount,"출력값","출력값");await r.Confirm(callee,amount,"출력값");
            await q.Fill(Page.State(callee,amount)+".input","개인 초안");
            await p.Fill(Page.State(callee,amount)+".input","실제 수량");
            await Rebut(p,q,callee,amount,callee,amount,store);
            await q.Button(callee,amount,"초안 취소");await p.Button(callee,amount);await r.Confirm(callee,amount,"실제 수량");
            await p.Wait(Input("amount")+"?.textContent==='실제 수량 : int'");
            await p.Fill(Page.State(callee,amount)+".input","보정 값");
            await RejectSubmit(p,callee,amount,"보정 값",store,"Native pin display names must be distinct on each input/output side",409);
            await p.Button(callee,amount,"초안 취소");
            await p.Save(callee,returns,"최종 결과","최종 결과");
            await q.Wait(Output()+"?.textContent==='최종 결과 : int'");
            await p.Click(Page.State(callee,amount)+".labelReset");await p.Button(callee,amount);await r.Confirm(callee,amount,"amount");
            await p.Wait(Input("amount")+"?.textContent==='amount : int'");
            // The actual binding UI operates on the original pin ID,
            // not its human label. The actual invocation must become 12.
            await p.Click(Input("amount"));
            That((await p.Eval("document.activeElement==="+Page.State(graph,pinTarget)+".bindingForm.choice"))!.GetValue<bool>(),"Labeled pin did not focus canonical binding");
            await BindingSave(p,graph,pinTarget,new{constant=9});await r.Confirm(graph,pinTarget,new{constant=9});
            await BindingSave(p,graph,"$return-binding",new{node});
            const string main="Console.WriteLine(calls.Pincaller.Invoke(0)); return 0;";
            await p.Save(caller,"body:common",main,main);
            // Newly authored function label identity and native contract
            // evolution. Refuse dropping an already confirmed label on an
            // unrelated native-name edit until explicitly reset.
            await DraftFunction(p,caller,"Labelnew","return n + 1;");
            await p.Fill(Page.Field(caller,"function:new")+".querySelector('[data-part=function-kind]')","unbound");
            await p.Button(caller,"function:new");await p.Open(fresh);
            const string labelN="$argument-label:n";
            await p.Save(fresh,labelN,"기준 수량","기준 수량");
            string rename=J(new{parameters=new[]{new{name="units",type="int"}},returns="int"});
            await p.Fill(Page.State(fresh,"$contract-edit")+".input",rename);
            await RejectSubmit(p,fresh,"$contract-edit",rename,store,"Clear an incompatible or removed argument display name before changing its native contract",409);
            await p.Button(fresh,"$contract-edit","초안 취소");
            string add=J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"}},returns="int"});
            await p.Save(fresh,"$contract-edit",add,add);
            await p.Confirm(fresh,labelN,"기준 수량");
            await p.Save(fresh,"$argument-label:bonus","추가 수량","추가 수량");
            await TargetOnly(p);await TargetOnly(q);
            if(server.Trace is { } trace)
            {
                string observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Pin label Save accessed original/compiler");
            }
            revision=Frames(store).Count;Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"reader");
            await p.Open(callee);await p.Open(graph);await p.Open(fresh);
            await p.Confirm(callee,amount,"amount");await p.Confirm(callee,delta,"보정 값");await p.Confirm(callee,returns,"최종 결과");
            await p.Confirm(callee,count,"출력값");await p.Wait(Output("count")+"?.textContent==='출력값 : int'");
            await p.Wait(Input("delta")+"?.textContent==='보정 값 : int'&&"+Output()+"?.textContent==='최종 결과 : int'");
            await p.Confirm(fresh,"$argument-label:n","기준 수량");await p.Confirm(fresh,"$argument-label:bonus","추가 수량");
        }
        var built=await Build(store,revision,digest,"portable",execute:true);
        try
        {
            string output=built["output"].S(),text=File.ReadAllText(Path.Combine(output,"bonus.celem"));
            That(built["stdout"].S().Trim()=="12","Actual labeled native invocation differs");
            That(text.Contains("(int amount, int delta, out int count) -> int",StringComparison.Ordinal)&&text.Contains("editorArgumentNames",StringComparison.Ordinal)&&text.Contains("editorReturnName",StringComparison.Ordinal),"Native contract or presentation map lost");
            var native=JsonNode.Parse(File.ReadAllText(Path.Combine(output,"overlay-function-Pincaller.graph.json")))!;
            var call=Node(native,node);
            That(call["arguments"]!["amount"]!["constant"].I()==9&&call["signature"]!["args"]![0]!["name"].S()=="amount"&&call["signature"]!["args"]![1]!["name"].S()=="delta"&&call["signature"]!["args"]![2]!["name"].S()=="count"&&call["signature"]!["args"]![2]!["mode"].S()=="out","Presentation changed caller ABI or binding");
            That(File.ReadAllText(Path.Combine(output,"overlay-function-Labelnew.celem")).Contains("editorArgumentNames",StringComparison.Ordinal),"New function native metadata missing");
        }
        finally{DeleteBuild(built,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native existing/new function argument and return display labels, confirmed positional caller projection with exact ABI fallback, independent and overlapping drafts, alias collision/invalid contract refusal, new native argument and existing binding, restart and actual Build/Run");
    }
}
