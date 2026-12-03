using static Check;
sealed partial class Scenarios
{
    public async Task LegacyAuthored()
    {
        string source=Path.Combine(tools.Root,"authored-scope"),store=source+"-store";await LegacyFixture(source);
        // A Windows checkout may also emit CRLF in the authored source
        // baseline. Test this exact case rather than rewriting imported
        // content to LF before approval.
        string crlfMain=TextareaValue(File.ReadAllText(Path.Combine(source,"main.csbody"))).Replace("\n","\r\n",StringComparison.Ordinal);
        Write(source,"main.csbody",crlfMain);
        string[] scope=[Pair,"group","--authored","--compound-children"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        var wrong=await tools.Command(tools.Dotnet,[tools.Dll,"--project-overlay-approved-test",source,Path.Combine(source,"project.cproj"),store,digest,"8765",Pair,"group"],timeout:30,useTemp:true);
        That(wrong.Code!=0&&wrong.Err.Contains("approval digest differs",StringComparison.Ordinal)&&!Directory.Exists(store),"Scope mismatch accepted");
        string impl=W("MainBody"),main=File.ReadAllText(Path.Combine(source,"main.csbody")),edited=main.Replace("; label=","; code=");
        const string child="node:group/tail",latest="Console.WriteLine(\"latest child\"); return;";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r}){await page.Open(impl);await page.Open(Pair);}
            That((await r.Eval(Page.State(impl,"body:common")+".input.disabled&&"+Page.State(Pair,child)+".input.disabled"))!.GetValue<bool>(),"Reader authored write");
            That(!(await p.Eval(Listed("Sample.Math::DoubleBody")))!.GetValue<bool>(),"External body exposed");
            await p.Confirm(impl,"body:common",main);
            That((await p.Eval(Page.State(impl,"body:common")+".input.value")).S()==TextareaValue(main),"CRLF import displayed incorrectly");
            await Monitor(p);await Monitor(q);
            await p.Input(impl,"body:common",edited);await p.Input(impl,"body:common",main);
            That((await p.Eval("!"+Page.State(impl,"body:common")+".dirty&&recorded.length===0"))!.GetValue<bool>(),"Authored net revert sent data");
            await p.Input(impl,"body:common",edited);await q.Input(impl,"body:common","return 0;");
            await Rebut(p,q,impl,"body:common",impl,"body:common",store);await Consent(p,q,impl,"body:common",impl,"body:common");
            await r.Confirm(impl,"body:common",TextareaValue(edited));await p.Confirm(impl,"body:common",TextareaValue(edited));
            await q.Button(impl,"body:common");await q.Wait(Page.State(impl,"body:common")+".state.textContent.includes('stale_revision')");await q.Button(impl,"body:common","초안 취소");
            await p.Save(Pair,child,latest,latest);await r.Confirm(Pair,child,latest);await q.Confirm(Pair,child,latest);
            await q.Input(Pair,child,"return;");
            await p.Input(Pair,"group","false");
            await Rebut(p,q,Pair,"group",Pair,"group",store,"복합 셀 삭제 저장");
            await Consent(p,q,Pair,"group",Pair,"group","복합 셀 삭제 저장");
            await r.Confirm(Pair,"group",false);
            That((await q.Eval(Page.State(Pair,child)+".input.disabled&&"+Page.State(Pair,child)+".input.value==='return;'"))!.GetValue<bool>(),"Legacy hidden child draft lost");
            await ProposeRefusal(p,Pair,child,1,409);await TargetOnly(p);Same(source,original);
        }
        var frames=Frames(store);
        var sourceCommit=frames.SelectMany(x=>x.Commit["Changes"]!.AsArray()).Single(c=>c!["Target"]!["ObjectId"].S()==impl&&c["Target"]!["FieldId"].S()=="body:common");
        That(sourceCommit!["Value"].S()==TextareaValue(edited),"Edited CRLF baseline did not persist the exact textarea value");
        int rev=frames.Count;Directory.Move(source,source+"-offline");
        var removed=await Build(store,rev,digest,"portable");
        try{That(removed["stdout"].S().Contains("; code=initial",StringComparison.Ordinal)&&!removed["stdout"].S().Contains("latest child",StringComparison.Ordinal),"Legacy authored build with removed group");}
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(Pair);await p.Confirm(Pair,child,latest);await Toggle(p,Pair,"group",true);await p.Confirm(Pair,"group",true);
        }
        var valid=await Build(store,rev+1,digest,"portable");
        try
        {
            That(valid["stdout"].S().Contains("latest child",StringComparison.Ordinal),"Legacy restored latest child did not execute");
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(impl);await p.Save(impl,"body:common","return DefinitelyMissingSymbol;","return DefinitelyMissingSymbol;");
            }
            var reviewed=await tools.Probe("--inspect-overlay-authored",store,(rev+2).ToString(),digest);
            var invalid=await tools.Command(tools.Dotnet,[tools.Dll,"--run-overlay-approved-test",store,(rev+2).ToString(),digest,"portable",reviewed["sourceApproval"].S()],useTemp:true);
            That(invalid.Code!=0&&invalid.Err.Contains("error CS",StringComparison.Ordinal),"Invalid legacy saved code executed");
            var command=valid["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
            var rerun=await tools.Command(command[0],command.Skip(1),useTemp:true);
            That(rerun.Code==0&&rerun.Out==valid["stdout"].S(),"Legacy previous artifact lost");
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(valid,tools.BuildTemp);}
        pass("restricted authored scope approval, net revert, text-only same-target conflict, descendant rebuttal and parked draft, restart and retained grouped child, previous compiled artifact on invalid source");
    }
}
