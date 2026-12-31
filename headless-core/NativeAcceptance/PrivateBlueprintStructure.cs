using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateBlueprintStructure()
    {
        string source=Path.Combine(tools.Root,"private-blueprint-structure"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,insert="insert:group/inner:group/tail",root="insert:after:exit:return";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("private-structure="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),group="",leaf="",presence="";
        async Task UndoCopy(Page p)
        {
            await p.Wait(state+".saved.privateCopies.some(r=>r.owner==="+J(owner)+"&&r.name==='Copied')");
            await p.Fill(control+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(control+".querySelector('[data-provider-undo]')");
        }
        async Task Run(bool active,bool included)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains("private-structure=7",StringComparison.Ordinal)&&
                    output.Contains("private-root",StringComparison.Ordinal)==active&&
                    output.Contains("private-child-latest",StringComparison.Ordinal)==(active&&included)&&
                    output.Contains("private-first",StringComparison.Ordinal)==(active&&included)&&
                    output.Contains("private-second",StringComparison.Ordinal)==(active&&included),
                    "Private native structural execution differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==(active?copy:donor)),"Exact provider slot not retained");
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
            await p.Wait(Page.State(copy,insert)+"?.canWrite===true");
            That((await r.Eval("!"+Page.State(copy,insert)+".canWrite"))!.GetValue<bool>(),"Reader gained private topology write permission");
            await ProposeRefusal(p,copy,"$graph",1,403);
            await q.Input(copy,insert,"return;");
            await CompoundDraft(p,copy,insert,LogBody("private-first"),LogBody("private-second"));
            await Rebut(p,q,copy,insert,copy,insert,store);await q.Button(copy,insert,"초안 취소");
            await p.Button(copy,insert);await r.Confirm(copy,insert,CompoundValue(LogBody("private-first"),LogBody("private-second")));
            var graph=await Graph(r,copy,"$graph",2);
            // The later private relocation slice intentionally supports
            // bounded moves of eligible original/copied cells. Keep the
            // actual negative boundary rather than the obsolete blanket
            // absence assertion: an entry cell cannot be moved off entry.
            const string relocate="$cell-relocate";
            await p.Wait(Page.State(copy,relocate)+"?.canWrite===true");
            await r.Wait(Page.State(copy,relocate)+"?.canWrite===false");
            string permitted=await RelocationChoice(p,copy,"move","group","after","exit:return");
            var badMove=Parse(permitted);badMove["source"]="before";
            string invalidMove=badMove.ToJsonString();
            That((await p.Eval("[..."+Page.State(copy,relocate)+".input.options].map(o=>o.value).every(v=>{try{const c=JSON.parse(v);return c.op!=='move'||c.source!=='before'}catch{return true}})"))!.GetValue<bool>(),
                "Entry move must not be advertised");
            await p.Input(copy,relocate,permitted);
            await RejectSubmit(p,copy,relocate,invalidMove,store,
                "Native movement/copy dependency or exact source/destination is incompatible; draft retained",409);
            await p.Button(copy,relocate,"초안 취소");
            group="group/"+ByKind(Node(graph,"group")["graph"]!,"graph")["id"].S();presence="cell:presence:"+group;
            await p.Save(copy,"insert:"+group+"/first:"+group+"/second",LogBody("private-child"),LogBody("private-child"));
            graph=await Graph(r,copy,"$graph",3);
            leaf="node:"+group+"/"+Order(Node(Node(graph,"group")["graph"]!,group[(group.LastIndexOf('/')+1)..])["graph"]!)[1];
            await q.Save(copy,leaf,LogBody("private-child-latest"),LogBody("private-child-latest"));
            await p.Save(copy,root,LogBody("private-root"),LogBody("private-root"));
            await q.Save(owner,"Name","independent","independent");
            await q.Input(copy,leaf,LogBody("local unconfirmed"));await q.Close(copy);
            await p.Input(copy,presence,"false");
            int before=Frames(store).Count;await p.Button(copy,presence,"복합 셀 삭제 저장");
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(leaf)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,leaf,"반박");await p.Wait(Page.State(copy,presence)+".dirty&&!"+Page.State(copy,presence)+".pending");
            That(Frames(store).Count==before,"Closed descendant did not rebut compound deletion");
            await q.Button(copy,leaf,"초안 취소");
            await p.Button(copy,presence,"복합 셀 삭제 저장");await r.Confirm(copy,presence,false);
            await ProposeRefusal(p,copy,leaf,2,409,"cell_unavailable");
            That((await r.Eval("!"+Page.State(copy,"$graph")+".saved.graph.nodes.find(n=>n.id==='group').graph.nodes.some(n=>n.id==="+J(group.Split('/')[^1])+")"))!.GetValue<bool>(),"Removed group still visible");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Private structural Save accessed source or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await Run(true,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await p.Open(copy);await q.Open(copy);await p.Open(feature);await p.Open(owner);
            await p.Confirm(copy,presence,false);await p.Confirm(copy,leaf,LogBody("private-child-latest"));
            await Toggle(p,copy,presence,true);await p.Confirm(copy,presence,true);
            await q.Input(copy,leaf,LogBody("closed copy draft"));await q.Close(copy);
            await UndoCopy(p);int before=Frames(store).Count;await p.Button(feature,form);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(leaf)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,leaf,"반박");await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Private Undo did not include newly inserted child");
            await q.Button(copy,leaf,"초안 취소");await p.Button(feature,form);await p.Confirm(owner,slot,"");
            await p.Confirm(owner,"Name","independent");
        }
        await Run(false,false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await UndoCopy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);await p.Open(copy);
            await p.Confirm(copy,presence,true);await p.Confirm(copy,leaf,LogBody("private-child-latest"));await p.Confirm(owner,"Name","independent");
            That((await p.Eval(Page.State(copy,"$graph")+".saved.graph.nodes.find(n=>n.id==='group').graph.nodes.some(n=>n.id==="+J(group.Split('/')[^1])+")"))!.GetValue<bool>(),"Restored private structure missing");
        }
        await Run(true,true);Same(source+"-offline",original);
        pass("native copied private serial/qualified compound insertion, independent body edits, closed descendant rebuttal, deletion and private-slot inverse, source-offline restart and actual Build/Run");
    }
}
