using static Check;

sealed partial class Scenarios
{
    public async Task ManagedInheritedImplementations()
    {
        string source=Path.Combine(tools.Root,"managed-inherited-implementations"),store=source+"-store",caller=Id("StartBody");
        const string ns="Integrated.Lib",feature=ns+"::Managedgraph",parent=feature+"Body",child=feature+"Child",leaf=feature+"Leaf",
            fn=ns+"::Externalfn",cs=ns+"::ExternalBody",csChild=ns+"::ExternalChild",csLeaf=ns+"::ExternalLeaf";
        await tools.Emit(source);await tools.Emit(Path.Combine(source,"lib"),"--emit-overlay-managed-blueprint-fixture");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        Append(source,"lib/pack.cpack","element Managedgraph function \"graph/pair.celem\"; element ManagedgraphBody implementation \"graph/pair-body.celem\"; element ManagedgraphChild implementation \"child.celem\"; element ManagedgraphLeaf implementation \"leaf.celem\"; element ExternalChild implementation \"external-child.celem\"; element ExternalLeaf implementation \"external-leaf.celem\";");
        Write(source,"lib/graph/pair.celem",File.ReadAllText(Path.Combine(source,"lib/graph/pair.celem")).Replace("with "+parent+";","with "+leaf+";",StringComparison.Ordinal));
        Write(source,"lib/child.celem",$"implementation {child} for {feature} () -> int extends {parent} {{ }}");
        Write(source,"lib/leaf.celem",$"implementation {leaf} for {feature} () -> int extends {child} {{ }}");
        Write(source,"lib/function.celem",File.ReadAllText(Path.Combine(source,"lib/function.celem")).Replace("with "+cs+";","with "+csLeaf+";",StringComparison.Ordinal));
        Write(source,"lib/external-child.celem",$"implementation {csChild} for {fn} () -> int extends {cs} {{ }}");
        Write(source,"lib/external-leaf.celem",$"implementation {csLeaf} for {fn} () -> int extends {csChild} {{ }}");
        Append(source,"start-body.celem",$"import {feature} as Managedgraph () -> int;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        const string target="body:windows",presence="$body-presence:windows",inner="node:group/inner",node="node:before";
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{parent,child,leaf,cs,csChild,csLeaf,caller})await page.Open(id);
            await Monitor(p);await Monitor(q);
            await p.Save(parent,node,"return 57;","return 57;");
            await q.Input(parent,inner,LogBody("managed inherited child"));await p.Input(parent,"group","false");
            await Rebut(p,q,parent,"group",parent,"group",store,"복합 셀 삭제 저장");
            await p.Button(parent,"group","초안 취소");await q.Button(parent,inner);
            // The observer can receive a confirmed child delta before the
            // next author does. Wait for the actual proposing browser's
            // exact local dependency basis, not an unrelated reader's
            // arrival or a delay. A stale group request must remain refused.
            await q.Confirm(parent,inner,LogBody("managed inherited child"));
            await q.Wait("!"+Page.State(parent,inner)+".dirty&&!"+Page.State(parent,inner)+".pending");
            await r.Confirm(parent,inner,LogBody("managed inherited child"));await p.Confirm(parent,inner,LogBody("managed inherited child"));
            string groupState=Page.State(parent,"group");
            await p.Wait("!"+groupState+".dirty&&!"+groupState+".pending&&JSON.stringify("+groupState+".baseBasis)===JSON.stringify(currentBasis("+groupState+"))");
            await Toggle(p,parent,"group",false);
            try{await p.Confirm(parent,"group",false);await r.Confirm(parent,"group",false);}
            catch(TimeoutException error){throw new InvalidOperationException("Group delete projection: "+await p.Eval("({status:"+groupState+".state.textContent,pending:!!"+groupState+".pending,dirty:"+groupState+".dirty,base:"+groupState+".base,basisCurrent:JSON.stringify("+groupState+".baseBasis)===JSON.stringify(currentBasis("+groupState+"))})"),error);}
            await p.Save(child,target,"return 67;","return 67;");
            await q.Save(leaf,"body:linux","return 77;","return 77;");
            await p.Save(cs,"body:common","return 18;","return 18;");
            await p.Save(csChild,target,"return 28;","return 28;");
            await p.Save(csChild,presence,"false",false);await r.Confirm(csChild,presence,false);
            const string main="Console.WriteLine(\"graph=\"+calls.Managedgraph.Invoke()); Console.WriteLine(\"external=\"+calls.Externalfn.Invoke()); return 0;";
            await p.Save(caller,"body:common",main,main);await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        async Task Result(string target,int g,int c)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);
            try{string output=receipt["stdout"].S();That(output.Contains("graph="+g)&&output.Contains("external="+c),"Managed native inherited target differs: "+output);}
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await Result("portable",57,18);await Result("windows",67,18);
        if(OperatingSystem.IsLinux())await Result("linux",77,18);
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(parent);await p.Open(csChild);
            await p.Confirm(parent,"group",false);await Toggle(p,parent,"group",true);await p.Confirm(parent,inner,LogBody("managed inherited child"));
            await p.Confirm(csChild,presence,false);await p.Save(csChild,presence,"true",true);await p.Confirm(csChild,target,"return 28;");
        }
        await Result("windows",67,28);await Result("portable",57,18);Same(source+"-offline",original);
        pass("same-owner managed multilevel native C# and Blueprint inheritance, declaring source ownership, target fallback and independent specialization, grouped Undo/rebuttal, offline replay and actual Build/Run");
    }
}
