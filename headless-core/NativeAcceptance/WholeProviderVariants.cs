using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task WholeProviderVariants()
    {
        string source=Path.Combine(tools.Root,"whole-provider-variants"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",seed="node:seed",result="node:result",slot="$module-override:"+feature;
        string Variant(string implementation,string target)=>target=="common"?implementation:implementation+"#blueprint-"+target;
        string[] variants=["common","windows","linux"];
        await tools.Emit(source,"--emit-overlay-scoped-variant-copy-fixture");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("native-variant="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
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
            await p.Wait(state+".saved.privateCopies.some(r=>r.owner==="+J(owner)+"&&r.name==='Copied')");
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
        }
        string CopyBody(int number)=>"return result + extra + "+number+";";
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})
                foreach(string id in new[]{owner,feature,module}.Concat(variants.Select(v=>Variant(donor,v))))await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===9&&c.target.includes('windows')&&c.target.includes('linux'))");
            await FillCopy(p);await q.Save(Variant(donor,"windows"),seed,"return v + 11;","return v + 11;");
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Changed specialized body did not invalidate whole-target copy");
            await p.Button(feature,form,"초안 취소");await p.Click(control+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===10)");
            await FillCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==11,"Provider body set is not one exact transaction");
            foreach(var page in new[]{p,q,r})
                foreach(string v in variants)await page.Open(Variant(copy,v));
            foreach(var (v,add) in new[]{("common",2),("windows",11),("linux",20)})
            {
                string id=Variant(copy,v);
                await r.Confirm(id,seed,$"return v + {add};");
                var graph=Parse((await p.Eval(Page.State(id,"$graph")+".saved.value")).S());
                That(graph["copySource"]!["implementation"].S()==donor&&graph["copySource"]!["target"].S()==v&&
                    graph["copySource"]!["sourceKind"].S()=="blueprint"&&graph["nodes"]!.AsArray().Count==3,"Exact copied target provenance missing");
            }
            await p.Input(copy,result,CopyBody(100));await q.Input(Variant(copy,"windows"),result,CopyBody(200));
            await p.Button(copy,result);await r.Confirm(copy,result,CopyBody(100));
            That((await q.Eval(Page.State(Variant(copy,"windows"),result)+".dirty"))!.GetValue<bool>(),"Independent target draft lost");
            await q.Button(Variant(copy,"windows"),result);await r.Confirm(Variant(copy,"windows"),result,CopyBody(200));
            await p.Save(Variant(copy,"linux"),result,CopyBody(300),CopyBody(300));
            await q.Save(owner,"Name","unrelated","unrelated");
            await Undo(p);await q.Input(Variant(copy,"linux"),result,"return result;");await q.Close(Variant(copy,"linux"));
            before=Frames(store).Count;await p.Button(feature,form);
            await q.Wait("documents.get("+J(Variant(copy,"linux"))+").fields.get("+J(result)+").incoming?.needsDecision");
            await q.Open(Variant(copy,"linux"));await q.Button(Variant(copy,"linux"),result,"반박");await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Closed specialized draft did not rebut entire body set");
            await q.Button(Variant(copy,"linux"),result,"초안 취소");await p.Button(feature,form);await p.Confirm(owner,slot,"");
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==11,"Body set inverse not atomic");
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Variant copy Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string target,string implementation,int expected)
        {
            var built=await Build(store,revision,digest,target);try
            {
                That(built["stdout"].S().Contains("native-variant="+expected,StringComparison.Ordinal),"Actual selected target result differs: "+built["stdout"].S());
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==implementation),"Wrong native slot");
                string declaration=Path.Combine(built["output"].S(),"lib","overlay-function-Copied-body.celem");
                That(File.Exists(declaration)==(implementation==copy),"Retired provider body set still emitted");
                if(implementation==copy)
                {
                    string text=File.ReadAllText(declaration);
                    That(variants.All(v=>text.Contains("blueprint "+v+" ",StringComparison.Ordinal)),"Physical native declaration lost specialized bodies");
                }
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run("windows",donor,49);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);await Undo(p);await p.Button(feature,form);
            await p.Confirm(owner,slot,copy);
            foreach(var (v,add) in new[]{("common",100),("windows",200),("linux",300)})
            {await p.Open(Variant(copy,v));await p.Confirm(Variant(copy,v),result,CopyBody(add));}
            revision=Frames(store).Count;
        }
        await Run("portable",copy,122);
        await Run("windows",copy,249);
        if(OperatingSystem.IsLinux())await Run("linux",copy,376);
        Same(source+"-offline",original);
        pass("native exact common/windows/linux provider body set copy, distinct graph scopes and typed calls, stale specialized basis, disjoint drafts and atomic closed-variant Undo/replay/actual target Build/Run");
    }
}
