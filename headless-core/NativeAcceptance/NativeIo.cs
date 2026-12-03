using static Check;

sealed partial class Scenarios
{
    public async Task NativeIo()
    {
        string source=Path.Combine(tools.Root,"native-io"),store=source+"-store",caller=Id("StartBody"),
            calc=Id("Calculate"),step=Id("Advance"),graph=Id("Flow_Body"),feature=Id("Flow");
        await tools.Emit(source);var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        const string validBody="left += 2; right *= 3; amount = left + right; ready = true; return left;";
        string first="",second="",left="",total="$output-binding:total",flag="$output-binding:flag";
        string entry="int value=4; int result=calls.Flow.Invoke(ref value,out int total,out bool flag); Console.WriteLine($\"io={value},{result},{total},{flag}\"); return 0;";
        async Task Create(Page p,Page r,string name,string body,(string Name,string Type,string Mode)[] args,bool blueprint=false)
        {
            await DraftFunction(p,caller,name,body,blueprint:blueprint);
            string form=Page.Field(caller,"function:new");
            for(int i=0;i<args.Length;i++)
            {
                await p.Fill(form+".querySelector('[data-parameter-name="+J(i.ToString())+"]')",args[i].Name);
                await p.Fill(form+".querySelector('[data-parameter-type="+J(i.ToString())+"]')",args[i].Type);
                await p.Fill(form+".querySelector('[data-parameter-mode="+J(i.ToString())+"]')",args[i].Mode);
            }
            await p.Button(caller,"function:new");await r.Wait(Listed(Id(name)));await FormFunctionReady(p,caller);
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);
            await Create(p,r,"Calculate",validBody,
                [("left","int","ref"),("right","int","ref"),("amount","int","out"),("ready","bool","out")]);
            await Create(p,r,"Advance","x += 10; return x;",[("x","int","ref")]);
            await Create(p,r,"Flow","value += 1; total = 0; flag = false; return value;",
                [("value","int","ref"),("total","int","out"),("flag","bool","out")],blueprint:true);
            foreach(var page in new[]{p,q,r}){await page.Open(graph);await page.Open(feature);}
            await p.Confirm(feature,"$contract","(ref int value, out int total, out bool flag) -> int");
            await r.Confirm(graph,total,new{node="result",output="total"});
            await r.Confirm(graph,flag,new{node="result",output="flag"});
            string slot="insert:result:export_total";
            var proposed=await CallDraft(p,graph,slot,calc,new(){{"left",new{input="value"}},{"right",new{input="value"}}});
            await RejectSubmit(p,graph,slot,new{kind="call",feature=calc,arguments=new{left=new{constant=4},right=new{input="value"}}},store,"Invalid field value");
            await p.Button(graph,slot);await r.Confirm(graph,slot,proposed);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.feature==="+J(calc)+")");
            first=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(calc)+").id")).S();
            left="arg:"+first+":left";
            await q.Confirm(graph,left,new{input="value"});
            await BindingDraft(q,graph,left,new{node="result"});
            await BindingDraft(p,graph,left,new{node="result"});
            await Rebut(p,q,graph,left,graph,left,store);
            await q.Button(graph,left,"초안 취소");await p.Button(graph,left,"초안 취소");
            await BindingDraft(p,graph,left,new{node="result"});
            await RejectSubmit(p,graph,left,new{constant=1},store,"Invalid field value");
            await p.Button(graph,left,"초안 취소");
            string next="insert:"+first+":export_total";
            var advancing=await CallDraft(p,graph,next,step,new(){{"x",new{node=first,output="amount"}}});
            await p.Button(graph,next);await r.Confirm(graph,next,advancing);
            await r.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.some(n=>n.feature==="+J(step)+")");
            second=(await r.Eval(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.feature==="+J(step)+").id")).S();
            await BindingDraft(p,graph,total,new{node=first,output="amount"});
            await RejectSubmit(p,graph,total,new{node=first,output="ready"},store,"Invalid field value");
            await p.Button(graph,total);await r.Confirm(graph,total,new{node=first,output="amount"});
            await q.Wait(Page.State(graph,flag)+".bindingForm.options.some(option=>option.key==="+J("node:"+first+":ready")+")");
            await BindingSave(q,graph,flag,new{node=first,output="ready"});await r.Confirm(graph,flag,new{node=first,output="ready"});
            await BindingSave(p,graph,"$return-binding",new{node=second});await r.Confirm(graph,"$return-binding",new{node=second});
            await p.Save(caller,"body:common",entry,entry);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try{That(receipt["stdout"].S().Contains(expected,StringComparison.Ordinal),"Native ref/out values differ: "+receipt["stdout"].S());}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        // Two ref args share the same real caller slot: ((4+1)+2)*3.
        // The named out slot is itself a real subsequent ref argument.
        await Run("io=21,52,52,True");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Confirm(graph,left,new{input="value"});
            await p.Confirm(graph,total,new{node=first,output="amount"});
            await p.Confirm(graph,flag,new{node=first,output="ready"});
            await p.Confirm(graph,"arg:"+second+":x",new{node=first,output="amount"});
            // A live dependent makes removing its producer invalid. No
            // implicit replacement of its reference or synthesized value.
            string presence="cell:presence:"+first;
            var before=Snapshot(store);
            await p.Input(graph,presence,"false");await p.Button(graph,presence,"셀 삭제 저장");
            await p.Wait(Page.State(graph,presence)+".state.textContent.includes('graph_dependency')");Same(store,before);
            await p.Button(graph,presence,"초안 취소");
            await BindingSave(p,graph,"$return-binding",new{node=first,output="amount"});
            await Toggle(p,graph,"cell:presence:"+second,false,compound:false);await p.Confirm(graph,"cell:presence:"+second,false);
        }
        await Run("io=21,42,42,True");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await Toggle(p,graph,"cell:presence:"+second,true,compound:false);await p.Confirm(graph,"cell:presence:"+second,true);
            await p.Confirm(graph,"arg:"+second+":x",new{node=first,output="amount"});
            await BindingSave(p,graph,"$return-binding",new{node=second});
        }
        await Run("io=21,52,52,True");
        // An out body without definite assignment is still saved as text,
        // but explicit native compilation must reject it, not silently
        // supply a value or execute the preceding artifact.
        var previous=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            string impl=Id("Calculate_Body"),invalid="left += 2; right *= 3; amount = left + right; return left;";
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(impl);await p.Save(impl,"body:common",invalid,invalid);
            }
            int revision=Frames(store).Count;
            var review=await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest);
            var refused=await tools.Command(tools.Dotnet,[tools.Dll,"--build-overlay-approved-test",store,revision.ToString(),digest,"portable",review["sourceApproval"].S()],timeout:180,useTemp:true);
            That(refused.Code!=0&&refused.Err.Contains("CS0177",StringComparison.Ordinal),"Missing out assignment did not get native C# diagnostic: "+refused.Err);
            var run=previous["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
            var retained=await tools.Command(run[0],run.Skip(1),timeout:30,useTemp:true);
            That(retained.Code==0&&retained.Out==previous["stdout"].S(),"Previous successful executable was not retained");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(impl);await p.Confirm(impl,"body:common",invalid);
                await p.Save(impl,"body:common",validBody,validBody);
            }
            await Run("io=21,52,52,True");
        }
        finally{DeleteBuild(previous,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native ref/out C# and Blueprint contracts, exact shared ref storage, named out snapshots and typed exports, target-only conflicts and invalid-storage/dependent refusal, grouped cell undo, restart, missing-out diagnostic with retained artifact and real CLR execution");
    }
}
