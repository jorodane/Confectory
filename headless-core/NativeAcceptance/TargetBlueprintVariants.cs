using static Check;

sealed partial class Scenarios
{
    public async Task TargetBlueprintVariants()
    {
        string source=Path.Combine(tools.Root,"target-graphs"),store=source+"-store";
        await tools.Emit(source);await tools.Emit(source,"--emit-overlay-local-serial-variants");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string common=Id("StartBody"),windows=common+"#blueprint-windows",linux=common+"#blueprint-linux",feature=Id("Start");
        const string slot="insert:result:exit:return",node="node:result";
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        string group;
        async Task Result(string target,params string[] expected)
        {
            int revision=Frames(store).Count;
            var result=await Build(store,revision,digest,target);
            try
            {
                string output=result["stdout"].S();
                That(expected.All(line=>output.Contains(line,StringComparison.Ordinal))&&
                    new[]{"common-original","windows-original","linux-original","win edited","lin edited","win group renewed","win group second"}.Except(expected).All(line=>!output.Contains(line,StringComparison.Ordinal)),
                    "Wrong specialized native execution: "+output);
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await p.Open(feature);
            await p.Click($"windows.get({J(feature)}).functionDocument.querySelector('[data-open-implementation=windows]')");
            await p.Wait($"windows.has({J(windows)})");
            foreach(var id in new[]{common,windows,linux}){await p.Open(id);await q.Open(id);await r.Open(id);}
            await Monitor(p);await Monitor(q);
            await ProposeRefusal(r,windows,node,0,403);
            await q.Input(linux,node,"Console.WriteLine(\"lin edited\"); return 0;");
            await p.Save(windows,node,"Console.WriteLine(\"win edited\"); return 0;","Console.WriteLine(\"win edited\"); return 0;");
            await q.Button(linux,node);await r.Confirm(linux,node,"Console.WriteLine(\"lin edited\"); return 0;");
            await CompoundDraft(p,windows,slot,LogBody("win group first"),LogBody("win group second"));
            await p.Button(windows,slot);await r.Confirm(windows,slot,CompoundValue(LogBody("win group first"),LogBody("win group second")));
            group=ByKind(await Graph(r,windows,"$graph",2),"graph")["id"].S();
            async Task<string> Project(string target)
            {
                var value=await r.Eval("(async()=>await call('/api/public-projection',"+J(new{id=feature,implementation=common,variant=target})+"))()");
                That(value?["artifact"]?["kind"].S()=="blueprint","Variant public projection unavailable");
                return value!["artifact"]!.ToJsonString();
            }
            string winProjection=await Project("windows"),commonProjection=await Project("common");
            That(winProjection.Contains("compound sequence",StringComparison.Ordinal)&&!commonProjection.Contains("compound sequence",StringComparison.Ordinal)&&
                !winProjection.Contains("win group first",StringComparison.Ordinal),"Public projection selected wrong graph or exposed source");
            string first="node:"+group+"/first",presence="cell:presence:"+group;
            await q.Input(windows,first,LogBody("win group renewed"));
            await p.Input(windows,presence,"false");
            await Rebut(p,q,windows,presence,windows,presence,store,"복합 셀 삭제 저장");
            await p.Button(windows,presence,"초안 취소");await q.Button(windows,first);
            foreach(var page in new[]{p,q,r})await page.Confirm(windows,first,LogBody("win group renewed"));
            await Toggle(p,windows,presence,false);await r.Confirm(windows,presence,false);await p.Confirm(windows,presence,false);
            await TargetOnly(p);await TargetOnly(q);
            Same(source,original);
        }
        await Result("windows","win edited");
        await Result("portable","common-original");
        if(OperatingSystem.IsLinux())await Result("linux","lin edited");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(windows);await p.Open(common);await p.Open(linux);
            string presence="cell:presence:"+group;
            await p.Confirm(windows,presence,false);
            await Toggle(p,windows,presence,true);await p.Confirm(windows,presence,true);
            await p.Confirm(windows,"node:"+group+"/first",LogBody("win group renewed"));
            await p.Confirm(common,node,"Console.WriteLine(\"common-original\"); return 0;");
            await p.Confirm(linux,node,"Console.WriteLine(\"lin edited\"); return 0;");
        }
        await Result("windows","win edited","win group renewed","win group second");
        Same(source+"-offline",original);
        pass("independent target-owned Blueprint scopes and native definition contexts, function-document selection, target-only peer drafts, compound insert/delete/rebut/group Undo across restart, actual target Build/Run and unchanged original");
    }
}
