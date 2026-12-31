using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task WholeNativeGraphCopy()=>WholeNativeGraphCopyCore(false);
    public Task WholeNativeGraphBindings()=>WholeNativeGraphCopyCore(true);
    async Task WholeNativeGraphCopyCore(bool editBindings)
    {
        string source=Path.Combine(tools.Root,editBindings?"whole-native-bindings":"whole-native-graph"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",node="node:seed",last="node:result",attachment="$module-attachment",slot="$module-override:"+feature;
        const string edited="return v + 3;",later="return result + extra + 10;",arg="arg:invoke:provided",consumer="arg:result:extra";
        await tools.Emit(source,"--emit-overlay-scoped-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("native-graph="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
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
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,attachment,module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===3)");
            await FillCopy(p);await q.Save(donor,node,edited,edited);
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"One changed donor leaf did not invalidate whole-graph snapshot");
            await p.Button(feature,form,"초안 취소");await p.Click(control+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===4)");
            await FillCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,node,edited);await r.Confirm(copy,last,"return result + extra;");
            var copiedGraph=Parse((await p.Eval(Page.State(copy,"$graph")+".saved.value")).S());
            That(copiedGraph["copySource"]!["implementation"].S()==donor&&copiedGraph["copySource"]!["sourceKind"].S()=="blueprint"&&
                copiedGraph["nodes"]!.AsArray().Count==3&&copiedGraph["nodes"]![1]!["feature"].S()==ns+"::Scale"&&
                copiedGraph["nodes"]![2]!["arguments"]!["extra"]!["output"].S()=="reported"&&
                copiedGraph["nodes"]![0]!["implementation"].S()!="work-seed.node.json","Native graph source paths or call slots changed");
            var frame=Frames(store).Last();That(frame.Commit["Changes"]!.AsArray().Count==5,"Whole native graph + slot was not one receipt");
            if(editBindings)
            {
                await p.Wait(Page.State(copy,arg)+".bindingForm.options.some(o=>o.key==='node:seed')&&"+Page.State(copy,arg)+".bindingForm.options.some(o=>o.key==='input:value')");
                await BindingDraft(p,copy,arg,new{input="value"});await BindingDraft(q,copy,consumer,new{input="value"});
                await p.Button(copy,arg);await r.Confirm(copy,arg,new{input="value"});
                That((await q.Eval(Page.State(copy,consumer)+".dirty"))!.GetValue<bool>(),"Independent private input draft lost");
                await q.Button(copy,consumer);await r.Confirm(copy,consumer,new{input="value"});
                await BindingDraft(p,copy,arg,new{constant=8});
                await RejectSubmit(p,copy,arg,new{node="result"},store,"Invalid field value");
                await p.Wait(Page.State(copy,"$graph")+".saved.graph.nodes.find(n=>n.id==='invoke').arguments.provided.input==='value'");
                await p.Button(copy,arg,"초안 취소");
            }
            await p.Save(copy,last,later,later);await q.Confirm(copy,last,later);await q.Confirm(donor,last,"return result + extra;");
            await q.Save(owner,"Name","independent","independent");
            await Undo(p);
            string dirtyField=editBindings?arg:node;
            if(editBindings)await BindingDraft(q,copy,arg,new{constant=9});else await q.Input(copy,node,"return v + 100;");
            await q.Close(copy);
            before=Frames(store).Count;await p.Button(feature,form);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(dirtyField)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,dirtyField,"반박");await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Closed copied leaf did not block grouped Undo");
            await q.Button(copy,dirtyField,"초안 취소");await p.Button(feature,form);await p.Confirm(owner,slot,"");
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Whole-copy Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string implementation,int result)
        {
            var built=await Build(store,revision,digest,"portable");try
            {
                That(built["stdout"].S().Contains("native-graph="+result,StringComparison.Ordinal),"Actual typed call result differs: "+built["stdout"].S());
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==implementation),"Actual native slot wrong");
                That(File.Exists(Path.Combine(built["output"].S(),"lib","overlay-function-Copied-body.celem"))==(implementation==copy),"Retired copied graph still emitted");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(donor,25);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);await Undo(p);await p.Button(feature,form);
            await p.Confirm(owner,slot,copy);await p.Open(copy);await p.Confirm(copy,last,later);await p.Confirm(copy,node,edited);
            if(editBindings){await p.Confirm(copy,arg,new{input="value"});await p.Confirm(copy,consumer,new{input="value"});}
            revision=Frames(store).Count;
        }
        await Run(copy,editBindings?21:35);Same(source+"-offline",original);
        pass((editBindings?"native private typed pin editing, disjoint draft merge and forward-edge refusal; ":"")+"native exact multi-cell graph copy, independently re-homed code leaves, typed call return/out links, aggregate stale basis, closed-draft grouped Undo and source-offline native slot execution");
    }
}
