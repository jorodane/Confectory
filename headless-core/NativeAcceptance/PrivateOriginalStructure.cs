using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateOriginalStructure()
    {
        string source=Path.Combine(tools.Root,"private-original-structure"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",form="provider:new",
            slot="$module-override:"+feature,tailPresence="cell:presence:group/tail",groupPresence="cell:presence:group",tail="node:group/tail",inner="node:group/inner",
            insert="insert:group/inner:group/tail";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("original-private="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),nested="",leaf="";
        async Task UndoCopy(Page p)
        {
            await p.Wait(state+".saved.privateCopies.some(r=>r.owner==="+J(owner)+"&&r.name==='Copied')");
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
        }
        async Task Run(bool active,bool group)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains("original-private=7",StringComparison.Ordinal)&&
                    output.Contains("inner-old",StringComparison.Ordinal)==(!active||group)&&
                    output.Contains("tail-old",StringComparison.Ordinal)==!active&&
                    output.Contains("copied-tail-latest",StringComparison.Ordinal)==(active&&group)&&
                    output.Contains("copied-insert-latest",StringComparison.Ordinal)==(active&&group)&&
                    output.Contains("copied-insert-two",StringComparison.Ordinal)==(active&&group),"Original copied graph deletion/restore differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==(active?copy:donor)),"Wrong private provider binding");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await p.Confirm(copy,tailPresence,true);await p.Confirm(copy,groupPresence,true);
            await p.Save(copy,tail,LogBody("copied-tail-latest"),LogBody("copied-tail-latest"));
            await Toggle(p,copy,tailPresence,false,false);await r.Confirm(copy,tailPresence,false);
            var graph=await Graph(r,copy,"$graph",2);
            That(Order(Node(graph,"group")["graph"]!).SequenceEqual(["inner"]),"Original qualified ordinary cell did not reconnect");
            await ProposeRefusal(p,copy,tail,2,409,"cell_unavailable");
            await Toggle(p,copy,tailPresence,true,false);await r.Confirm(copy,tailPresence,true);
            await r.Confirm(copy,tail,LogBody("copied-tail-latest"));
            await CompoundDraft(p,copy,insert,LogBody("copied-insert-one"),LogBody("copied-insert-two"));
            await p.Button(copy,insert);await r.Confirm(copy,insert,CompoundValue(LogBody("copied-insert-one"),LogBody("copied-insert-two")));
            graph=await Graph(r,copy,"$graph",4);nested="group/"+ByKind(Node(graph,"group")["graph"]!,"graph")["id"].S();leaf="node:"+nested+"/first";
            await q.Save(copy,leaf,LogBody("copied-insert-latest"),LogBody("copied-insert-latest"));
            await p.Confirm(copy,leaf,LogBody("copied-insert-latest"));
            // A confirmed incident insertion is not guessed away.
            await ProposeRefusal(p,copy,tailPresence,2,409,"cell_unavailable");
            await q.Input(copy,inner,LogBody("hidden original draft"));await q.Close(copy);
            await p.Input(copy,groupPresence,"false");
            int before=Frames(store).Count;await p.Button(copy,groupPresence,"복합 셀 삭제 저장");
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(inner)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,inner,"반박");await p.Wait(Page.State(copy,groupPresence)+".dirty&&!"+Page.State(copy,groupPresence)+".pending");
            That(Frames(store).Count==before,"Original nested child did not block outer removal");
            await q.Button(copy,inner,"초안 취소");await q.Input(copy,leaf,LogBody("hidden inserted draft"));await q.Close(copy);
            await p.Button(copy,groupPresence,"복합 셀 삭제 저장");
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(leaf)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,leaf,"반박");await p.Wait(Page.State(copy,groupPresence)+".dirty&&!"+Page.State(copy,groupPresence)+".pending");
            That(Frames(store).Count==before,"Inserted descendant omitted from original group closure");
            await q.Button(copy,leaf,"초안 취소");await p.Button(copy,groupPresence,"복합 셀 삭제 저장");await r.Confirm(copy,groupPresence,false);
            await ProposeRefusal(p,copy,inner,1,409,"cell_unavailable");await ProposeRefusal(p,copy,leaf,2,409,"cell_unavailable");
            That(Order(await Graph(r,copy,"$graph",5)).SequenceEqual(["before","after"]),"Original compound reconnection not exact");
            await q.Save(owner,"Name","independent","independent");await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Original private structural Save accessed source or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await Run(true,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(copy);await p.Open(owner);await p.Open(feature);
            await p.Confirm(copy,groupPresence,false);await p.Confirm(copy,tail,LogBody("copied-tail-latest"));await p.Confirm(copy,leaf,LogBody("copied-insert-latest"));
            await UndoCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,"");
        }
        await Run(false,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await UndoCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);await p.Open(copy);
            await p.Confirm(copy,groupPresence,false);
            await Toggle(p,copy,groupPresence,true);await p.Confirm(copy,groupPresence,true);
            await p.Confirm(copy,tail,LogBody("copied-tail-latest"));await p.Confirm(copy,leaf,LogBody("copied-insert-latest"));await p.Confirm(owner,"Name","independent");
        }
        await Run(true,true);Same(source+"-offline",original);
        pass("native removal and grouped restoration of original copied ordinary and compound cells, original and inserted descendant conflict closure, incident edge refusal, whole-slot inverse and actual detached Build/Run");
    }
}
