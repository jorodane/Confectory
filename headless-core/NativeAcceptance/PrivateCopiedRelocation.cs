using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateCopiedRelocation()
    {
        string source=Path.Combine(tools.Root,"private-copied-relocation"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,marker="$cell-relocate",leaf="node:group/inner";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("private-relocation="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),clone="";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            string move=await RelocationChoice(p,copy,"move","group","after","exit:return");
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Input(copy,marker,move);await q.Input(copy,leaf,LogBody("peer unsaved"));await q.Close(copy);
            int before=Frames(store).Count;await p.Button(copy,marker);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(leaf)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,leaf,"반박");await p.Wait(Page.State(copy,marker)+".dirty&&!"+Page.State(copy,marker)+".pending");
            That(Frames(store).Count==before,"Rebutted private move partly committed");
            await q.Button(copy,leaf,"초안 취소");await p.Button(copy,marker);await r.Confirm(copy,marker,move);
            var graph=await Graph(r,copy,"$graph",2);
            That(Order(graph).SequenceEqual(new[]{"before","after","group"})&&Order(Node(graph,"group")["graph"]!).SequenceEqual(new[]{"inner","tail"}),"Move did not preserve qualified IDs");
            string cross=await CrossCopyChoice(p,copy,"group/inner","","before","after");
            await p.Save(copy,marker,cross,cross);graph=await Graph(r,copy,"$graph",3);
            clone=Order(graph)[1];That(clone!="inner"&&clone.StartsWith("r_",StringComparison.Ordinal),"Cross-private copy did not get new identity");
            await p.Save(copy,"node:"+clone,LogBody("private-relocated-new"),LogBody("private-relocated-new"));
            await r.Confirm(copy,"node:"+clone,LogBody("private-relocated-new"));
            await q.Save(copy,leaf,LogBody("private-relocated-original"),LogBody("private-relocated-original"));
            await p.Confirm(copy,leaf,LogBody("private-relocated-original"));await r.Confirm(copy,leaf,LogBody("private-relocated-original"));
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Copied relocation accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool moved)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains("private-relocation=7",StringComparison.Ordinal)&&output.Contains("private-relocated-original",StringComparison.Ordinal)&&
                    output.Contains("private-relocated-new",StringComparison.Ordinal)==moved,"Copied private relocation runtime differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==copy),"Private slot changed");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(true);
        // Retire the complete slot after the relocation stack has been
        // persisted; its new copied source record must not be materialized
        // while retired, and must return after another cold restart.
        async Task ToggleSlot(Page p,string expected)
        {
            await p.Open(feature);await p.Open(owner);
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
            await p.Button(feature,form);await p.Confirm(owner,slot,expected);
        }
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await ToggleSlot(p,"");
        }
        var retired=await Build(store,Frames(store).Count,digest,"portable");
        try
        {
            That(!retired["stdout"].S().Contains("private-relocated-",StringComparison.Ordinal)&&retired["stdout"].S().Contains("private-relocation=7",StringComparison.Ordinal)&&
                retired["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==donor),"Retired relocation records were materialized");
        }
        finally{DeleteBuild(retired,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await ToggleSlot(p,copy);await p.Open(copy);
            await p.Confirm(copy,"node:"+clone,LogBody("private-relocated-new"));
            int graphVersion=(await p.Eval(Page.State(copy,"$graph")+".saved.graphRevision")).I();
            string undo=await RelocationChoice(p,copy,"undo","","","");
            await p.Save(copy,marker,undo,undo);await Graph(p,copy,"$graph",graphVersion+1);
            undo=await RelocationChoice(p,copy,"undo","","","");
            await p.Save(copy,marker,undo,undo);
            var graph=await Graph(p,copy,"$graph",graphVersion+2);
            That(Order(graph).SequenceEqual(new[]{"before","group","after"})&&Order(Node(graph,"group")["graph"]!).SequenceEqual(new[]{"inner","tail"}),"Relocation Undo did not restore exact original topology");
            await p.Confirm(copy,leaf,LogBody("private-relocated-original"));
        }
        await Run(false);Same(source+"-offline",original);
        pass("copied private same-scope compound move and cross-scope independent copy, actual qualified identity, closed child rebuttal, cold structural Undo and latest original body, native Build/Run");
    }
}
