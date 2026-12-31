using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task MixedPrivateGraphOwner()
    {
        string source=Path.Combine(tools.Root,"mixed-private-graph-owner"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::GraphDonor",copy=ns+"::Copied_Body",module=ns+"::Rules",
            form="provider:new",slot="$module-override:"+feature,insert="insert:group/inner:group/tail";
        await tools.Emit(source,"--emit-overlay-scoped-nested-copy-fixture");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("mixed-graph-owner="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string control=Page.Field(feature,form),state=Page.State(feature,form),oldName="",presence="",leaf="";
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,module})await page.Open(id);
            oldName=(await p.Eval(Page.State(owner,"Name")+".saved.value")).S();
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(control+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Fill(control+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(control+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(control+".querySelector('[data-provider-owner]')",owner);
            await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await CompoundDraft(p,copy,insert,LogBody("mixed-cell-first"),LogBody("mixed-cell-second"));
            await p.Input(owner,"Name","atomic-cell-owner");
            await q.Input(owner,"Name","local-peer");await q.Close(owner);
            int before=Frames(store).Count;await MixedChoose(p,(copy,insert),(owner,"Name"));await MixedClick(p);
            try{await q.Wait("documents.get("+J(owner)+").fields.get('Name').incoming?.needsDecision");}
            catch(TimeoutException error){throw new TimeoutException("Private graph owner group preflight: "+(await p.Eval(MixedStatus)).S(),error);}
            await q.Open(owner);await q.Button(owner,"Name","반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Private graph owner rebut partly committed");
            await q.Button(owner,"Name","초안 취소");
            await MixedChoose(p,(copy,insert),(owner,"Name"));await MixedClick(p);await MixedDone(p,before+1);
            await r.Confirm(owner,"Name","atomic-cell-owner");
            var receipt=Frames(store).Last().Commit["Changes"]!.AsArray();
            That(receipt.Count==4&&receipt.Last()!["Target"]!["FieldId"].S()=="Name","Compound and owner edits not one exact frame");
            var graph=await Graph(r,copy,"$graph",2);string nested="group/"+ByKind(Node(graph,"group")["graph"]!,"graph")["id"].S();
            presence="cell:presence:"+nested;leaf="node:"+nested+"/first";
            await r.Confirm(copy,leaf,LogBody("mixed-cell-first"));await r.Confirm(copy,presence,true);
            revision=Frames(store).Count;
            var replay=await p.Eval("""
                (async()=>{const request=recorded.filter(r=>r.path==='/api/submit'&&r.body.saveGroup).at(-1).body;
                const saved=await call('/api/submit',request);return saved.changes.length===2&&saved.confirmations.length===2})()
                """);
            That(replay!.GetValue<bool>()&&Frames(store).Count==revision,"Insertion confirmation replay was not exact");
            await q.Save(copy,leaf,LogBody("mixed-cell-latest"),LogBody("mixed-cell-latest"));
            await p.Confirm(copy,leaf,LogBody("mixed-cell-latest"));
            await MixedTargetOnly(p);
            Same(source,original);
            if(server.Trace is {} trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Private graph group accessed original/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(bool visible)
        {
            var built=await Build(store,Frames(store).Count,digest,"portable");try
            {
                string output=built["stdout"].S();
                That(output.Contains("mixed-graph-owner=7",StringComparison.Ordinal)&&output.Contains("mixed-cell-latest",StringComparison.Ordinal)==visible&&output.Contains("mixed-cell-second",StringComparison.Ordinal)==visible,"Actual private graph owner runtime differs: "+output);
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["implementation"].S()==copy),"Native slot changed");
                That(Element(built,owner)["typedData"]!["Name"]!["scalar"].S()==(visible?"atomic-cell-owner":oldName),"Owner data differs");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(true);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await p.Open(copy);await p.Open(owner);await q.Open(copy);
            await q.Input(copy,leaf,LogBody("dirty child"));await q.Close(copy);
            int before=Frames(store).Count;await MixedUndoClick(p,revision);
            await q.Wait("documents.get("+J(copy)+").fields.get("+J(leaf)+").incoming?.needsDecision");
            await q.Open(copy);await q.Button(copy,leaf,"반박");await p.Wait("tableGroup===null&&"+MixedStatus+".includes('반박')");
            That(Frames(store).Count==before,"Rejected inverse changed graph and owner");
            await q.Button(copy,leaf,"초안 취소");await p.Button(copy,presence,"초안 취소");await p.Button(owner,"Name","초안 취소");
            await MixedUndoClick(p,revision);await MixedDone(p,before+1);
            await p.Confirm(copy,presence,false);await p.Confirm(owner,"Name",oldName);revision=before+1;
        }
        await Run(false);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(copy);await p.Open(owner);
            await MixedUndoClick(p,revision);await MixedDone(p,revision+1);
            await p.Confirm(copy,presence,true);await p.Confirm(copy,leaf,LogBody("mixed-cell-latest"));await p.Confirm(owner,"Name","atomic-cell-owner");
        }
        await Run(true);Same(source+"-offline",original);
        pass("native private compound creation and its actual owner scalar in one frame, cold child rebuttal, grouped inverse and restored latest descendant, detached native execution");
    }
}
