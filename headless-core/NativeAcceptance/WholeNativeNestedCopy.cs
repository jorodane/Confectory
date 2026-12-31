using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task WholeNativeNestedCopy()
    {
        string source=Path.Combine(tools.Root,"whole-native-nested"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",inner="node:group/inner",tail="node:group/tail",slot="$module-override:"+feature;
        const string changed="Console.WriteLine(\"inner-edited\"); return;",copied="Console.WriteLine(\"tail-copied\"); return;";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("nested-copy="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form);
        async Task FillCopy(Page p)
        {
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
        }
        async Task Undo(Page p)
        {
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
        }
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===5)");
            await FillCopy(p);await q.Save(donor,inner,changed,changed);
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Changed nested source did not stale complete copy");
            await p.Button(feature,form,"초안 취소");await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===6)");
            await FillCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==7,"Complete compound children not copied in atomic receipt");
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,inner,changed);await r.Confirm(copy,tail,"Console.WriteLine(\"tail-old\"); return;");
            var graph=Parse((await p.Eval(Page.State(copy,"$graph")+".saved.value")).S());
            That(graph["nodes"]![1]!["id"].S()=="group"&&graph["nodes"]![1]!["graph"]!["nodes"]![0]!["id"].S()=="inner"&&
                graph["nodes"]![1]!["graph"]!["nodes"]![0]!["implementation"].S()!="other-inner.node.json","Nested native node identity or owned record path wrong");
            await p.Save(copy,tail,copied,copied);await q.Save(owner,"Name","independent","independent");
            await Undo(p);await q.Input(copy,inner,"return;");await q.Close(copy);
            before=Frames(store).Count;await p.Button(feature,form);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(inner)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,inner,"반박");await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Closed nested child draft did not rebut complete copy inverse");
            await q.Button(copy,inner,"초안 취소");await p.Button(feature,form);await p.Confirm(owner,slot,"");
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Nested copy Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string provider,string expected)
        {
            var built=await Build(store,revision,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains("inner-edited",StringComparison.Ordinal)&&output.Contains(expected,StringComparison.Ordinal)&&output.Contains("nested-copy=7",StringComparison.Ordinal),"Actual nested execution differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==provider),"Native nested copy slot differs");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(donor,"tail-old");
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);await Undo(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            await p.Open(copy);await p.Confirm(copy,inner,changed);await p.Confirm(copy,tail,copied);revision=Frames(store).Count;
        }
        await Run(copy,"tail-copied");Same(source+"-offline",original);
        pass("native entire qualified compound descendant copy with independent re-homed node records, closed child draft rebut, atomic inverse and actual offline native Build/Run");
    }
}
