using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ExecutionEnumLifecycle()
    {
        string source=Path.Combine(tools.Root,"enum-definition"),store=source+"-store",graph=Id("FirstBody");
        const string marker="$execution-enum:choose",body="node:choose",route="$route:choose:case:extra";
        await tools.Emit(source,"--emit-overlay-native-switch-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task<JsonObject> Current(Page p)=>Parse((await p.Eval(Page.State(graph,marker)+".saved.value")).S()).AsObject();
        async Task WaitMember(Page p,bool present)=>await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='extra')==="+(present?"true":"false")+"&&!"+Page.State(graph,marker)+".dirty&&!"+Page.State(graph,marker)+".pending");
        async Task Run(string output)
        {
            var receipt=await Build(store,Frames(store).Count,digest,"portable");
            try
            {
                string stdout=receipt["stdout"].S();
                That(stdout.Contains(output,StringComparison.Ordinal)&&stdout.Contains("switch-after",StringComparison.Ordinal),"Native enum reapplication output: "+stdout);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        string? ordinaryTrace=null;long traceOffset=0;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(graph);
            await r.Wait(Page.State(graph,marker)+".input.disabled");
            await Monitor(p);await Monitor(q);
            ordinaryTrace=server.Trace;if(ordinaryTrace is not null)traceOffset=new FileInfo(ordinaryTrace).Length;
            var add=await Current(p);
            add["members"]!.AsArray().Add(new JsonObject{["id"]="extra",["name"]="Extra",["value"]=3});
            add["source"]="return Result.Extra;";
            string value=add.ToJsonString();
            await p.Input(graph,marker,value);await q.Input(graph,body,"return Result.No;");
            await Rebut(p,q,graph,marker,graph,marker,store);
            await q.Button(graph,body,"초안 취소");
            var invalid=add.DeepClone().AsObject();invalid["sourceHash"]=new string('0',64);
            await RejectSubmit(p,graph,marker,invalid.ToJsonString(),store,"Invalid field value");
            int before=Frames(store).Count;
            await q.Input(graph,body,"return Result.No;");
            await Consent(p,q,graph,marker,graph,marker);await WaitMember(p,true);await WaitMember(r,true);
            await q.Wait(Page.State(graph,body)+".dirty&&"+Page.State(graph,body)+".input.value==='return Result.No;'&&"+Page.State(graph,body)+".saved.value==='return Result.Extra;'");
            await q.Button(graph,body,"초안 취소");
            await r.Confirm(graph,body,"return Result.Extra;");
            That(Frames(store).Count==before+1,"Enum/body was not one transaction");
            await p.Confirm(graph,route,"$unconnected");
            await p.Input(graph,route,"no");await p.Button(graph,route);await p.Confirm(graph,route,"no");
            var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(3);remove["source"]="return Result.Yes;";
            await p.Input(graph,marker,remove.ToJsonString());await RejectSubmit(p,graph,marker,remove.ToJsonString(),store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");
            await TargetOnly(p);Same(source,original);
        }
        if(ordinaryTrace is not null)
        {
            var lines=System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(ordinaryTrace).AsSpan((int)traceOffset)).Split('\n');
            That(!lines.Any(line=>line.Contains(source+"/",StringComparison.Ordinal)||line.Contains(source+"\"",StringComparison.Ordinal)||
                line.Contains("execve(",StringComparison.Ordinal)||line.Contains("csc.dll",StringComparison.Ordinal)||
                line.Contains(".dll",StringComparison.Ordinal)&&line.Contains(tools.Root,StringComparison.Ordinal)),"Enum ordinary Save opened source or invoked compiler/project DLL");
        }
        await Run("switch-no");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            await p.Input(graph,route,"$unconnected");await p.Button(graph,route);await p.Confirm(graph,route,"$unconnected");
            var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(3);remove["source"]="return Result.Yes;";
            await p.Input(graph,marker,remove.ToJsonString());await p.Button(graph,marker);await WaitMember(p,false);
            await p.Confirm(graph,body,"return Result.Yes;");
            await p.Wait("!"+Page.State(graph,route));
        }
        await Run("switch-yes");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            var changed=await Current(p);
            changed["members"]!.AsArray().Add(new JsonObject{["id"]="extra",["name"]="Different",["value"]=3});
            await p.Input(graph,marker,changed.ToJsonString());await RejectSubmit(p,graph,marker,changed.ToJsonString(),store,"Invalid field value");
            await p.Button(graph,marker,"초안 취소");
            await p.Button(graph,marker,"값 그룹 Undo 저장");await WaitMember(p,true);
            await p.Confirm(graph,body,"return Result.Extra;");await p.Confirm(graph,route,"$unconnected");
            await p.Input(graph,route,"no");await p.Button(graph,route);await p.Confirm(graph,route,"no");
            // Later source edits must invalidate the old body-restoring Undo.
            await p.Input(graph,body,"return Result.No;");await p.Button(graph,body);await p.Confirm(graph,body,"return Result.No;");
            await p.Wait(Page.State(graph,marker)+".dataUndo.disabled");
        }
        // Same-body reapplication is an explicit grouped touch, not an
        // inferred rebind. The native compiler is only invoked on Build.
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);
            var add=await Current(p);
            add["members"]!.AsArray().Add(new JsonObject{["id"]="spare",["name"]="Spare",["value"]=4});
            int before=Frames(store).Count;
            await p.Input(graph,marker,add.ToJsonString());await p.Button(graph,marker);
            await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
            That(Frames(store).Count==before+1,"Explicit unchanged-body touch not committed");
            await p.Confirm(graph,body,"return Result.No;");
        }
        int goodRevision=Frames(store).Count;
        var good=await Build(store,goodRevision,digest,"portable");
        try
        {
            var goodFiles=Snapshot(good["output"].S());
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(graph);
                var remove=await Current(p);remove["members"]!.AsArray().RemoveAt(4);remove["source"]="return Result.Spare;";
                await p.Input(graph,marker,remove.ToJsonString());await p.Button(graph,marker);
                await p.Wait("!JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
                await p.Confirm(graph,body,"return Result.Spare;");
            }
            int revision=Frames(store).Count;
            var inspection=await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest);
            That(inspection["executionEnums"]!.AsArray().Count==1,"Exact authored inspection omitted enum");
            var before=Snapshot(store);
            await tools.Refuse("--build-overlay-approved-test",store,revision.ToString(),digest,"portable");
            var failed=await tools.Command(tools.Dotnet,[tools.Dll,"--build-overlay-approved-test",store,revision.ToString(),digest,"portable",inspection["sourceApproval"].S()],timeout:180,useTemp:true);
            That(failed.Code!=0&&failed.Err.Contains("CS0117",StringComparison.Ordinal),"Removed member did not get native compiler diagnostic: "+failed.Err);
            Same(store,before);Same(good["output"].S(),goodFiles);
            await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
            {
                await using var p=await Login(server,"writerA");await p.Open(graph);
                await p.Button(graph,marker,"값 그룹 Undo 저장");
                await p.Wait("JSON.parse("+Page.State(graph,marker)+".saved.value).members.some(x=>x.id==='spare')&&!"+Page.State(graph,marker)+".pending");
                await p.Confirm(graph,body,"return Result.No;");
            }
        }
        finally{DeleteBuild(good,tools.BuildTemp);}
        await Run("switch-no");Same(source,original);
        pass("native execution enum stable member add/remove, explicit definition hash and authored body reapplication, connected removal and stale/member identity refusal, target-only draft rebuttal, grouped Undo after restart, actual Build/Run");
    }
}
