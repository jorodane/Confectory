using static Check;

sealed partial class Scenarios
{
    public async Task ConnectedContractMigration()
    {
        string source=Path.Combine(tools.Root,"connected-contract"),store=source+"-store",caller=Id("StartBody"),feature=Id("Reorderable"),impl=Id("Reorderable_Body"),
            graph=Id("Calc_Body"),other=Id("FirstBody"),slot="insert:result:exit:return",otherSlot="insert:after:exit:return",reorder="$contract-reorder";
        string initial="(int n, int bonus) -> int",swapped="(int bonus, int n) -> int",body="return n * 10 + bonus;",
            next=J(new{parameters=new[]{new{name="bonus",type="int"},new{name="n",type="int"}},returns="int"}),
            renamed=J(new{parameters=new[]{new{name="units",type="int"},new{name="bonus",type="int"}},returns="int"}),
            renamedSignature="(int units, int bonus) -> int",renamedBody="return units * 10 + bonus;",
            prior=J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"}},returns="int"});
        await tools.Emit(source);
        // An actual closed positive source proof, not an exception for
        // fixture IDs. Other project fixtures intentionally remain opaque.
        Write(source,"start.csbody","return 0;");
        // Existing registered implementations with exact primitive arguments
        // used to close the proof even when their bodies could not reference
        // any other ABI. Capture two representative forms, not fixture IDs.
        string project=File.ReadAllText(Path.Combine(source,"project.cproj"));
        int end=project.LastIndexOf('}');
        Write(source,"project.cproj",project[..end]+"""
            element Captured function "captured.celem";
            element CapturedBody implementation "captured-body.celem";
            element Echo function "echo.celem";
            element EchoBody implementation "echo-body.celem";
            }
            """);
        Write(source,"captured.celem",$"function {Id("Captured")} (int n) -> int {{ provide {Id("Captured")} with {Id("CapturedBody")}; }}");
        Write(source,"captured-body.celem",$"implementation {Id("CapturedBody")} for {Id("Captured")} (int n) -> int {{ body common \"captured.csbody\"; }}");
        Write(source,"captured.csbody","return n + 1;");
        Write(source,"echo.celem",$"function {Id("Echo")} (string text) -> string {{ provide {Id("Echo")} with {Id("EchoBody")}; }}");
        Write(source,"echo-body.celem",$"implementation {Id("EchoBody")} for {Id("Echo")} (string text) -> string {{ body common \"echo.csbody\"; }}");
        Write(source,"echo.csbody","return text;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string node="",otherNode="",spare="",otherSpare="",boolSpare="";int arityBase=0;
        string Extra(string type,object firstValue,object secondValue)=>J(new{
            parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"},new{name="spare",type}},
            returns="int",bindings=new[]{new{objectId=graph,fieldId=slot,value=firstValue},new{objectId=other,fieldId=otherSlot,value=secondValue}}});
        string addInt=Extra("int",new{input="value"},new{constant=22});
        string addBool=Extra("bool",new{constant=true},new{constant=false});
        string FindArg(string id,string key,string name)=>"[...windows.get("+J(id)+").fields.values()].find(f=>!f.removed&&f.bindingOwner==="+J(key)+"&&f.bindingName==="+J(name)+")";
        const string invalidMigration="Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call";
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await DraftFunction(p,caller,"Reorderable",body,twoParams:true);
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=\"function-kind\"]')","unbound");
            await p.Fill(form+".querySelector('[data-parameter-name=\"1\"]')","bonus");
            await p.Fill(form+".querySelector('[data-parameter-type=\"1\"]')","int");
            await p.Button(caller,"function:new");await r.Wait(Listed(feature));await FormFunctionReady(p,caller);
            await DraftFunction(p,caller,"Calc","return 0;",blueprint:true);await p.Button(caller,"function:new");await r.Wait(Listed(graph));
            foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(impl);await page.Open(graph);await page.Open(other);}
            await p.Confirm(feature,"$contract",initial);await p.Confirm(impl,"body:common",body);
            var first=await CallDraft(p,graph,slot,feature,new(){{"n",new{constant=5}},{"bonus",new{constant=7}}});first["signature"]=initial;
            await p.Button(graph,slot);await r.Confirm(graph,slot,first);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.feature==="+J(feature)+")");
            node=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            await BindingSave(p,graph,"$return-binding",new{node});
            await q.Wait(Page.State(graph,"arg:"+node+":bonus")+"!==undefined");
            await BindingSave(q,graph,"arg:"+node+":bonus",new{constant=8});await r.Confirm(graph,"arg:"+node+":bonus",new{constant=8});
            var second=await CallDraft(p,other,otherSlot,feature,new(){{"n",new{constant=3}},{"bonus",new{constant=4}}});second["signature"]=initial;
            await p.Button(other,otherSlot);await r.Confirm(other,otherSlot,second);
            await r.Wait(Page.State(other,"group")+".saved.graph.nodes.some(n=>n.feature==="+J(feature)+")");
            otherNode=(await r.Eval(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            await Toggle(p,other,"cell:presence:"+otherNode,false,compound:false);await r.Confirm(other,"cell:presence:"+otherNode,false);
            await p.Save(caller,"body:common","global::System.Console.WriteLine(calls.Calc.Invoke(0)); return 0;","global::System.Console.WriteLine(calls.Calc.Invoke(0)); return 0;");
            await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            await p.Open(Id("CapturedBody"));
            await p.Save(Id("CapturedBody"),"body:common","return n + 2;","return n + 2;");
            await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            Same(source,original);
        }
        int revision=Frames(store).Count;
        async Task CheckRun(int rev,string expected="58")
        {
            var receipt=await Build(store,rev,digest,"portable");
            try{That(receipt["stdout"].S().Contains(expected,StringComparison.Ordinal),"Named binding behavior changed: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        Directory.Move(source,source+"-offline");await CheckRun(revision);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(graph);await page.Open(other);}
            await Monitor(p);await Monitor(q);
            string argument="arg:"+node+":n";
            await q.Confirm(graph,argument,new{constant=5});
            await BindingDraft(q,graph,argument,new{constant=6});
            await p.Input(feature,reorder,next);
            await Rebut(p,q,feature,reorder,feature,reorder,store);await q.Button(graph,argument,"초안 취소");
            string wrong=J(new{parameters=new[]{new{name="bonus",type="int"},new{name="renamed",type="int"}},returns="int"});
            await RejectSubmit(p,feature,reorder,wrong,store,"Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call");
            await BindingDraft(q,graph,argument,new{constant=6});
            int before=Frames(store).Count;
            await Consent(p,q,feature,reorder,feature,reorder);await r.Confirm(feature,reorder,next);await r.Confirm(feature,"$contract",swapped);
            var frames=Frames(store);
            That(frames.Count==before+1&&frames[^1].Commit["Changes"]!.AsArray().Count==4,"Migration was not one exact contract and two-call frame");
            await q.Wait(Page.State(graph,argument)+".dirty&&"+Page.State(graph,argument)+".input.value==='6'");
            await q.Button(graph,argument,"초안 취소");
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Confirm(graph,"arg:"+node+":bonus",new{constant=8});
            await r.Confirm(other,"cell:presence:"+otherNode,false);
            await Toggle(p,other,"cell:presence:"+otherNode,true,compound:false);await r.Confirm(other,"cell:presence:"+otherNode,true);
            await r.Wait(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").signature.args[0].name==='bonus'");
            await r.Confirm(other,"arg:"+otherNode+":n",new{constant=3});
            await ProposeRefusal(p,feature,reorder,0,409,"stale_revision");
            await BindingSave(q,other,"arg:"+otherNode+":bonus",new{constant=9});await r.Confirm(other,"arg:"+otherNode+":bonus",new{constant=9});
            await TargetOnly(p);await TargetOnly(q);
        }
        revision=Frames(store).Count;await CheckRun(revision);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(caller);await p.Open(other);
            await p.Confirm(feature,"$contract",swapped);
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",initial);
            await p.Confirm(feature,reorder,prior);await p.Confirm(other,"arg:"+otherNode+":bonus",new{constant=9});
            await using var q=await Login(server,"writerB");await q.Open(graph);
            await p.Open(impl);await p.Open(graph);
            await Toggle(p,other,"cell:presence:"+otherNode,false,compound:false);
            await p.Confirm(other,"cell:presence:"+otherNode,false);
            string argument="arg:"+node+":n";
            await Monitor(p);await Monitor(q);
            const string label="$argument-label:n";
            await p.Save(feature,label,"수량","수량");
            await q.Open(feature);await q.Confirm(feature,label,"수량");
            await q.Fill(Page.State(feature,label)+".input","로컬 표시명");
            await p.Input(feature,reorder,renamed);
            await Rebut(p,q,feature,reorder,feature,reorder,store);
            That((await q.Eval(Page.State(feature,label)+".dirty&&"+Page.State(feature,label)+".input.value==='로컬 표시명'"))!.GetValue<bool>(),"Rename rebuttal lost the local display draft");
            await q.Button(feature,label,"초안 취소");await q.Close(feature);
            await BindingDraft(q,graph,argument,new{constant=6});
            await p.Input(feature,reorder,renamed);
            await Rebut(p,q,feature,reorder,graph,argument,store);
            int before=Frames(store).Count;
            await Consent(p,q,feature,reorder,graph,argument);
            await p.Confirm(feature,"$contract",renamedSignature);await p.Confirm(impl,"body:common",renamedBody);
            await q.Open(feature);await q.Confirm(feature,label,"수량");
            await q.Wait(Page.State(feature,label)+".saved.labelDefault==='units'");
            await q.Wait("windows.get("+J(graph)+").card.querySelector('[data-input-pin=units]')?.textContent==='수량 : int'");
            await q.Wait(Page.State(graph,argument)+".dirty&&"+Page.State(graph,argument)+".input.value==='6'&&"+Page.State(graph,argument)+".bindingName==='units'");
            await q.Wait("[...windows.get("+J(graph)+").card.querySelectorAll('[data-input-pin]')].some(pin=>pin.dataset.inputPin==='units'&&pin.dataset.bindingTarget==="+J(argument)+")");
            That(Frames(store).Count==before+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==5,
                "Rename, body and two consumers were not one exact frame");
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+")?.arguments.units?.constant===5");
            await q.Button(graph,argument,"초안 취소");await BindingSave(q,graph,argument,new{constant=6});
            await p.Confirm(graph,argument,new{constant=6});
            await TargetOnly(p);await TargetOnly(q);
        }
        revision=Frames(store).Count;await CheckRun(revision,"68");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(caller);await p.Open(impl);await p.Open(graph);await p.Open(other);
            await p.Confirm(feature,"$contract",renamedSignature);await p.Confirm(impl,"body:common",renamedBody);
            await p.Confirm(feature,"$argument-label:n","수량");
            await p.Wait(Page.State(feature,"$argument-label:n")+".saved.labelDefault==='units'");
            await p.Wait(Page.State(graph,"arg:"+node+":n")+".bindingName==='units'");
            await Toggle(p,other,"cell:presence:"+otherNode,true,compound:false);
            await p.Confirm(other,"cell:presence:"+otherNode,true);
            await p.Wait(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+")?.arguments.units?.constant===3");
            await p.Confirm(other,"arg:"+otherNode+":bonus",new{constant=9});
            int beforeUndo=Frames(store).Count;
            await p.Button(feature,reorder,"값 그룹 Undo 저장");
            await p.Confirm(feature,"$contract",initial);await p.Confirm(impl,"body:common",body);
            That(Frames(store).Count==beforeUndo+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==5,
                "Grouped inverse split the contract, body or consumers");
            await p.Confirm(graph,"arg:"+node+":n",new{constant=6});
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+")?.arguments.n?.constant===6");
            await p.Wait(Page.State(graph,"arg:"+node+":n")+".bindingName==='n'");
            await p.Confirm(feature,"$argument-label:n","수량");
            await p.Wait(Page.State(feature,"$argument-label:n")+".saved.labelDefault==='n'");
            // An explicitly chosen alias can become the next native
            // name without losing its identity on inverse rename.
            await p.Save(feature,"$argument-label:n","units","units");
            await p.Save(feature,reorder,renamed,renamed);await p.Confirm(feature,"$contract",renamedSignature);
            await p.Confirm(feature,"$argument-label:n","units");
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",initial);
            await p.Confirm(feature,"$argument-label:n","units");
            await p.Wait("windows.get("+J(graph)+").card.querySelector('[data-input-pin=n]')?.textContent==='units : int'");
            await p.Save(feature,"$argument-label:n","수량","수량");
            await ProposeRefusal(p,feature,reorder,0,409,"stale_revision");
            pass("single positional parameter rename with proven C# expression, stable named binding targets and active/archived native consumers, overlap/rebut, grouped inverse and replay");
            // Arity migration starts from two tracked sites, one archived.
            arityBase=(await p.Eval(Page.State(feature,reorder)+".saved.version")).I();
            await Toggle(p,other,"cell:presence:"+otherNode,false,compound:false);await p.Confirm(other,"cell:presence:"+otherNode,false);
            await using var q=await Login(server,"writerB");await q.Open(graph);
            await Monitor(p);await Monitor(q);
            await p.Input(feature,reorder,addInt);
            await RejectSubmit(p,feature,reorder,J(new{parameters=new[]{new{name="n",type="int"},new{name="bonus",type="int"},new{name="spare",type="int"}},returns="int"}),store,invalidMigration);
            await RejectSubmit(p,feature,reorder,Extra("int",new{constant=true},new{constant=22}),store,invalidMigration);
            await BindingDraft(q,graph,"arg:"+node+":n",new{constant=7});
            await Rebut(p,q,feature,reorder,graph,"arg:"+node+":n",store);
            await q.Button(graph,"arg:"+node+":n","초안 취소");
            int beforeAdd=Frames(store).Count;
            await p.Button(feature,reorder);await p.Confirm(feature,"$contract","(int n, int bonus, int spare) -> int");
            await p.Wait(FindArg(graph,node,"spare")+"!==undefined");await p.Wait(FindArg(other,otherNode,"spare")+"!==undefined");
            spare=(await p.Eval(FindArg(graph,node,"spare")+".name")).S();
            otherSpare=(await p.Eval(FindArg(other,otherNode,"spare")+".name")).S();
            await p.Confirm(graph,spare,new{input="value"});await p.Confirm(other,otherSpare,new{constant=22});
            That(Frames(store).Count==beforeAdd+1&&Frames(store)[^1].Commit["Changes"]!.AsArray().Count==4,"Arity insertion not one exact frame");
            await BindingSave(q,graph,spare,new{constant=11});await p.Confirm(graph,spare,new{constant=11});
            await BindingSave(q,graph,spare,new{constant=12});await p.Confirm(graph,spare,new{constant=12});
            // A used argument cannot be removed or retyped, even with a
            // syntactically valid call-binding plan.
            await p.Input(feature,reorder,addBool);
            await RejectSubmit(p,feature,reorder,J(new{parameters=new[]{new{name="bonus",type="int"},new{name="spare",type="int"}},returns="int"}),store,invalidMigration);
            await p.Button(feature,reorder);await p.Confirm(feature,"$contract","(int n, int bonus, bool spare) -> int");
            await p.Wait(FindArg(graph,node,"spare")+"?.bindingForm.type==='bool'");
            boolSpare=(await p.Eval(FindArg(graph,node,"spare")+".name")).S();
            That(boolSpare!=spare,"Retyped binding reused incompatible identity");
            await p.Confirm(graph,boolSpare,new{constant=true});
            await p.Wait("!windows.get("+J(graph)+").fields.has("+J(spare)+")");
            await ProposeRefusal(p,graph,spare,2,403);
            await TargetOnly(p);await TargetOnly(q);
        }
        revision=Frames(store).Count;await CheckRun(revision,"68");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            foreach(var page in new[]{p,q}){await page.Open(feature);await page.Open(graph);await page.Open(other);}
            await p.Open(caller);
            await p.Confirm(graph,boolSpare,new{constant=true});
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract","(int n, int bonus, int spare) -> int");
            await p.Confirm(graph,spare,new{constant=12});await p.Confirm(other,otherSpare,new{constant=22});
            await Toggle(p,other,"cell:presence:"+otherNode,true,compound:false);await p.Confirm(other,"cell:presence:"+otherNode,true);
            await p.Wait(Page.State(other,"group")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+")?.arguments.spare?.constant===22");
            // When the contract window is open the existing conflict UI
            // locates its control there; close it to exercise the actual
            // affected binding's conflict control.
            await q.Close(feature);
            await Monitor(p);await Monitor(q);
            await BindingSave(q,graph,spare,new{constant=14});await p.Confirm(graph,spare,new{constant=14});
            await q.Wait("!"+Page.State(graph,spare)+".pending&&!"+Page.State(graph,spare)+".dirty");
            await BindingDraft(q,graph,spare,new{constant=13});await q.Wait(Page.State(graph,spare)+".dirty");
            await p.Input(feature,reorder,prior);
            await Rebut(p,q,feature,reorder,graph,spare,store);
            await Consent(p,q,feature,reorder,graph,spare);
            await p.Confirm(feature,"$contract",initial);await q.Wait(Page.State(graph,spare)+".removed&&"+Page.State(graph,spare)+".dirty");
            await q.Button(graph,spare,"초안 취소");
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract","(int n, int bonus, int spare) -> int");
            await p.Confirm(graph,spare,new{constant=14});await p.Confirm(other,otherSpare,new{constant=22});
            await p.Input(feature,reorder,prior);await p.Button(feature,reorder);await p.Confirm(feature,"$contract",initial);
            await TargetOnly(p);await TargetOnly(q);
            var arityFrames=Frames(store).Select(frame=>frame.Commit["Changes"]!.AsArray())
                .Where(changes=>changes[0]!["Target"]!["FieldId"].S()==reorder&&changes[0]!["BaseVersion"].I()>=arityBase).ToArray();
            That(arityFrames.Length==6&&arityFrames.All(changes=>changes.Count==4&&
                changes.Any(change=>change!["Target"]!["ObjectId"].S()==graph&&change["Target"]!["FieldId"].S()==slot)&&
                changes.Any(change=>change!["Target"]!["ObjectId"].S()==other&&change["Target"]!["FieldId"].S()==otherSlot)),
                "Arity/type forward and inverse must each be one exact two-consumer frame");
            pass("connected unused parameter addition/removal and exact typed per-site replacement, active/archived consumers, preserved binding identity on inverse, target-only overlap, replay and actual execution");
            // No inference from arbitrary C# source: even an otherwise
            // valid but unrecognized body permanently closes migration.
            await p.Save(caller,"body:common","Console.WriteLine(calls.Calc.Invoke(0)); return 0;","Console.WriteLine(calls.Calc.Invoke(0)); return 0;");
            await p.Wait(Page.State(feature,reorder)+".input.disabled");
            await p.Wait(Page.State(feature,reorder)+".availability.textContent.includes('outside the supported closed-source proof')");
            await ProposeRefusal(p,feature,reorder,arityBase+6,403);
        }
        revision=Frames(store).Count;await CheckRun(revision,"68");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);
            await p.Confirm(feature,"$contract",initial);await p.Wait(Page.State(feature,reorder)+".input.disabled");
            await ProposeRefusal(p,feature,reorder,arityBase+6,403);
        }
        Same(source+"-offline",original);
        pass("closed-source connected function parameter reorder/Undo across active and archived native call sites, exact named binding identity, target-only conflicts, stale/opaque proof refusal, restart and unchanged actual execution");
        await ConnectedIdentityMigration();
    }
    async Task ConnectedIdentityMigration()
    {
        string source=Path.Combine(tools.Root,"connected-identity"),store=source+"-store",caller=Id("StartBody"),
            feature=Id("Decision"),graph=Id("Decidegraph_Body"),slot="insert:result:exit:return",reorder="$contract-reorder";
        string initial="(bool flag, int number) -> bool",swapped="(int number, bool flag) -> bool",
            next=J(new{parameters=new[]{new{name="number",type="int"},new{name="flag",type="bool"}},returns="bool"});
        await tools.Emit(source);Write(source,"start.csbody","return 0;");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(caller);
            string form=Page.Field(caller,"function:new");
            await TypedFunction(p,caller,"Decision",[("flag","bool"),("number","int")],"bool","return flag;");
            await p.Fill(form+".querySelector('[data-part=\"function-kind\"]')","unbound");
            await p.Button(caller,"function:new");await q.Wait(Listed(feature));await FormFunctionReady(p,caller);
            await TypedFunction(p,caller,"Decidegraph",[("value","int")],"bool","return false;",blueprint:true);
            // Clear the prior function's second parameter slot if the
            // form retained it rather than resetting after confirmation.
            await p.Fill(form+".querySelector('[data-parameter-name=\"1\"]')","");
            await p.Button(caller,"function:new");await q.Wait(Listed(graph));
            foreach(var page in new[]{p,q}){await page.Open(feature);await page.Open(graph);}
            var call=await CallDraft(p,graph,slot,feature,new(){{"flag",new{constant=true}},{"number",new{constant=7}}});
            call["signature"]=initial;
            await p.Button(graph,slot);await q.Confirm(graph,slot,call);
            string node=(await q.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(feature)+").id")).S();
            await BindingSave(p,graph,"$return-binding",new{node});
            await p.Save(caller,"body:common","global::System.Console.WriteLine(calls.Decidegraph.Invoke(0)); return 0;","global::System.Console.WriteLine(calls.Decidegraph.Invoke(0)); return 0;");
            await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            await p.Input(feature,reorder,next);
            string wrong=J(new{parameters=new[]{new{name="number",type="bool"},new{name="flag",type="int"}},returns="bool"});
            await RejectSubmit(p,feature,reorder,wrong,store,"Invalid field value: migration must preserve return contract and proven body, change one parameter or reorder, and supply exact typed bindings for every affected native call");
            await p.Button(feature,reorder);await q.Confirm(feature,"$contract",swapped);
            await q.Confirm(graph,"arg:"+node+":flag",new{constant=true});
            await q.Confirm(graph,"arg:"+node+":number",new{constant=7});
        }
        int revision=Frames(store).Count;
        Directory.Move(source,source+"-offline");
        var receipt=await Build(store,revision,digest,"portable");
        try{That(receipt["stdout"].S().Trim()=="True","Mixed exact-type return changed after migration: "+receipt["stdout"].S());}
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);
            await p.Confirm(feature,"$contract",swapped);await p.Wait("!"+Page.State(feature,reorder)+".input.disabled");
            await p.Button(feature,reorder,"값 그룹 Undo 저장");await p.Confirm(feature,"$contract",initial);
        }
        receipt=await Build(store,Frames(store).Count,digest,"portable");
        try{That(receipt["stdout"].S().Trim()=="True","Mixed exact-type inverse changed return");}
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("exact primitive identity-return connected migration preserves mixed bool/int argument types, rejects type substitution, replays and compiles native call/Undo with unchanged true result");
    }
    static async Task FormFunctionReady(Page page,string caller)=>await page.Wait("!"+Page.State(caller,"function:new")+".pending&&!"+Page.State(caller,"function:new")+".dirty");
}
