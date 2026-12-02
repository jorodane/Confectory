using System.Text.Json.Nodes;
using static Check;
sealed partial class Scenarios
{
    static async Task TypedFunction(Page p,string caller,string name,(string Name,string Type)[] args,string returns,string body,bool blueprint=false)
    {
        string f=Page.Field(caller,"function:new");
        if(blueprint)await p.Fill(f+"?.querySelector('[data-part=\"function-kind\"]')","blueprint");
        await p.Fill(f+"?.querySelector('[data-part=\"function-name\"]')",name);
        await p.Fill(f+"?.querySelector('[data-part=\"return-type\"]')",returns);
        for(int i=0;i<args.Length;i++)
        {
            await p.Fill(f+"?.querySelector('[data-parameter-name=\""+i+"\"]')",args[i].Name);
            await p.Fill(f+"?.querySelector('[data-parameter-type=\""+i+"\"]')",args[i].Type);
        }
        await p.Fill(f+"?.querySelector('[data-part=\"function-source\"]')",body);
    }
    public async Task FunctionVariants()
    {
        string source=Path.Combine(tools.Root,"function-variants"),store=source+"-store";
        await LegacyFixture(source);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        var original=Snapshot(source);string[] scope=[Pair,"group","--authored"];
        var(digest,_)=await tools.Inspect(source,store,scope);
        string caller=W("MainBody"),adjust=W("Adjust_Body"),choose=W("Choose_Body");
        const string add="return value + amount;",mul="return value * amount;",win="return value + amount + 10;",lin="return value + amount + 20;";
        const string chooseBody="return flag ? name : \"no\";";
        const string main="Console.WriteLine(calls.Adjust.Invoke(4, 3)); Console.WriteLine(calls.Choose.Invoke(true, \"hello\")); return 0;";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);
            await TypedFunction(p,caller,"Adjust",[("value","int"),("amount","int")],"int",add);
            await TypedFunction(q,caller,"Adjust",[("value","int"),("amount","int")],"int",mul);
            await Rebut(p,q,caller,"function:new",caller,"function:new",store);
            await q.Button(caller,"function:new","초안 취소");
            await TypedFunction(q,caller,"Choose",[("flag","bool"),("name","string")],"string",chooseBody);
            await p.Button(caller,"function:new");await q.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r}){await page.Open(adjust);await page.Open(choose);}
            await r.Confirm(adjust,"body:common",add);await r.Confirm(choose,"body:common",chooseBody);
            await p.Save(adjust,"body:common",mul,mul);
            await p.Save(caller,"body:common",main,main);
            await p.Input(adjust,"body:windows",win);await q.Input(adjust,"body:windows","return 0;");
            await Rebut(p,q,adjust,"body:windows",adjust,"body:windows",store);
            await Consent(p,q,adjust,"body:windows",adjust,"body:windows");
            await r.Confirm(adjust,"body:windows",win);
            await q.Button(adjust,"body:windows");await q.Wait(Page.State(adjust,"body:windows")+".state.textContent.includes('stale_revision')");
            await q.Button(adjust,"body:windows","초안 취소");
            await q.Input(adjust,"body:linux",lin);
            string windowsMain="Console.WriteLine(\"windows entry\"); "+main;
            await p.Input(caller,"body:windows",windowsMain);
            await q.Button(adjust,"body:linux");await p.Button(caller,"body:windows");
            await r.Confirm(adjust,"body:linux",lin);await r.Confirm(caller,"body:windows",windowsMain);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;
        Directory.Move(source,source+"-offline");
        var review=await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest);
        That(review["functionDeclarations"]!.AsArray().Any(x=>x!["signature"].S()=="(int value, int amount) -> int")&&review["functionDeclarations"]!.AsArray().Any(x=>x!["signature"].S()=="(bool flag, string name) -> string"),"Actual native signatures");
        var previous=await Build(store,revision,digest,"windows");
        try
        {
            That(previous["stdout"].S().Trim().Replace("\r","")=="windows entry\n17\nhello","Windows variant");
            foreach(var target in OperatingSystem.IsWindows()?new[]{"portable"}:new[]{"portable","linux"})
            {
                var result=await Build(store,revision,digest,target);
                try{That(result["stdout"].S().Trim().Replace("\r","")== (target=="portable"?"12\nhello":"27\nhello"),"Target selection "+target);}
                finally{DeleteBuild(result,tools.BuildTemp);}
            }
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true,scope:scope))
            {
                await using var p=await Login(server,"writerA");await p.Open(adjust);await p.Confirm(adjust,"body:common",mul);await p.Confirm(adjust,"body:windows",win);await p.Confirm(adjust,"body:linux",lin);
                await p.Save(adjust,"body:windows","return DefinitelyMissingSymbol;","return DefinitelyMissingSymbol;");
            }
            var bad=await tools.Probe("--inspect-overlay-authored",store,(revision+1).ToString(),digest);
            var command=await tools.Command(tools.Dotnet,[tools.Dll,"--build-overlay-approved-test",store,(revision+1).ToString(),digest,"windows",bad["sourceApproval"].S()],timeout:180,useTemp:true);
            That(command.Code!=0&&command.Err.Contains("error CS",StringComparison.Ordinal),"Invalid specialized body fell back");
            var run=previous["report"]!["run"]!.AsArray().Select(x=>x.S()).ToArray();
            var retained=await tools.Command(run[0],run.Skip(1),timeout:30,useTemp:true);
            That(retained.Code==0&&retained.Out==previous["stdout"].S(),"Previous specialized artifact lost");
            var portable=await Build(store,revision+1,digest,"portable");
            try{That(portable["stdout"].S().Trim().Replace("\r","")=="12\nhello","Invalid Windows variant affected common");}
            finally{DeleteBuild(portable,tools.BuildTemp);}
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(adjust);
                await p.Save(adjust,"body:windows",win,win);
            }
            var corrected=await Build(store,revision+2,digest,"windows");
            try{That(corrected["stdout"].S()==previous["stdout"].S(),"Corrected specialized build");}
            finally{DeleteBuild(corrected,tools.BuildTemp);}
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(previous,tools.BuildTemp);}
        pass("typed multi-argument native function declaration and independent import, same-ID conflict, typed body edit, target variants overlap/stale, restart and actual portable/windows/Linux selection, invalid specialized body without fallback");
    }
}
