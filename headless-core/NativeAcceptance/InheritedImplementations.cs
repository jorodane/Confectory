using static Check;

sealed partial class Scenarios
{
    public async Task InheritedImplementations()
    {
        string source=Path.Combine(tools.Root,"inherited-implementations"),store=source+"-store";
        await tools.Emit(source);
        string root=Id("BonusBody"),child=Id("BonusChild"),leaf=Id("BonusLeaf"),graph=Id("FirstBody"),graphChild=Id("FirstChild");
        string common="body:common",windows="body:windows",presence="$body-presence:windows",node="node:before",nested="node:group/tail";
        const string nestedBody="Console.WriteLine(\"inherited-nested\"); return;";
        Append(source,"project.cproj","""
            target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;
            element BonusChild implementation "bonus-child.celem"; element BonusLeaf implementation "bonus-leaf.celem";
            element FirstChild implementation "first-child.celem";
            element BaseContract function "base-contract.celem";
            """);
        Write(source,"base-contract.celem",$"function {Id("BaseContract")} () -> int {{ }}");
        Write(source,"bonus.celem",$"function {Id("Bonus")} () -> int extends {Id("BaseContract")} {{ provide {Id("Bonus")} with {leaf}; }}");
        Append(source,"bonus-body.celem","body windows \"bonus-windows.csbody\";");
        Write(source,"bonus-windows.csbody","return 6;");
        Write(source,"bonus-child.celem",$"implementation {child} for {Id("Bonus")} () -> int extends {root} {{ }}");
        Write(source,"bonus-leaf.celem",$"implementation {leaf} for {Id("Bonus")} () -> int extends {child} {{ }}");
        Write(source,"alpha/pair.celem",File.ReadAllText(Path.Combine(source,"alpha/pair.celem")).Replace("with "+graph+";","with "+graphChild+";",StringComparison.Ordinal).Replace("() -> int {","() -> int extends "+Id("BaseContract")+" {",StringComparison.Ordinal));
        Write(source,"first-child.celem",$"implementation {graphChild} for {Id("First")} () -> int extends {graph} {{ }}");
        var original=Snapshot(source);
        string unsupported=source+"-unsupported",unsupportedStore=unsupported+"-store";
        foreach(string file in Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories))
        {
            string copy=Path.Combine(unsupported,Path.GetRelativePath(source,file));Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            HostTools.WriteFixture(copy,File.ReadAllBytes(file));
        }
        Append(unsupported,"first-child.celem",$"import {Id("Second")} as Second () -> int;");
        var unsupportedBytes=Snapshot(unsupported);
        var refused=await tools.Command(tools.Dotnet,[tools.Dll,"--inspect-overlay-reconstruction",unsupported,Path.Combine(unsupported,"project.cproj"),unsupportedStore,"--integrated"],useTemp:true);
        That(refused.Code!=0&&(refused.Err.Contains("exact local inherited implementation",StringComparison.Ordinal)||refused.Err.Contains("Direct single-function common Blueprint required",StringComparison.Ordinal))&&!Directory.Exists(unsupportedStore),"Ambiguous inherited context refusal boundary: "+refused.Err);
        Same(unsupported,unsupportedBytes);
        var(digest,_)=await tools.Inspect(source,store);
        async Task Result(int revision,string target,int bonus,int first)
        {
            var result=await Build(store,revision,digest,target);
            try{
                string output=result["stdout"].S();
                That(output.Contains($"first={first}; second=11; bonus={bonus}; external=30",StringComparison.Ordinal),"Native inherited result: "+output);
                That(output.Contains("inherited-nested",StringComparison.Ordinal)==(first!=100),"Native nested owner or target fallback differed: "+output);
            }
            finally{DeleteBuild(result,tools.BuildTemp);}
        }
        async Task Owner(Page page,string id,string target,string owner)
        {
            await page.Wait( $"windows.get({J(id)})?.entry?.document?.variants?.some(v=>v.target==={J(target)}&&v.owner==={J(owner)})");
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");await using var limited=await Login(server,"limited");
            foreach(var page in new[]{p,q,r})foreach(var id in new[]{root,child,leaf,graph,graphChild})await page.Open(id);
            await Monitor(p);await Monitor(q);
            That(await Api(limited,"/api/read",new{id=root})==403,"Limited role inherited body access");
            await ProposeRefusal(r,root,presence,0,403);
            await Owner(p,leaf,"common",root);await Owner(p,leaf,"windows",root);await Owner(p,graphChild,"common",graph);
            await p.Close(graph);
            await p.Click($"windows.get({J(graphChild)}).functionDocument.querySelector('[data-open-implementation=common]')");
            await p.Wait($"windows.has({J(graph)})");
            await p.Confirm(root,common,"return 2;");await p.Confirm(root,windows,"return 6;");await p.Confirm(root,presence,true);
            That((await p.Eval($"!windows.get({J(leaf)}).fields.has({J(common)})&&!windows.get({J(graphChild)}).fields.has({J(node)})"))!.GetValue<bool>(),"Inherited source was copied to child");
            await p.Save(root,common,"return 9;","return 9;");
            await q.Save(graph,node,"return 19;","return 19;");
            await q.Input(graph,nested,nestedBody);await p.Input(graph,"group","false");
            await Rebut(p,q,graph,"group",graph,"group",store,"복합 셀 삭제 저장");
            await p.Button(graph,"group","초안 취소");
            await q.Button(graph,nested);
            // A reader observing a commit does not prove the writer has
            // consumed its receipt or the next proposing peer has its
            // updated descendant basis. Wait for both actual UI states.
            foreach(var page in new[]{p,q,r})await page.Confirm(graph,nested,nestedBody);
            await q.Wait("!"+Page.State(graph,nested)+".dirty&&!"+Page.State(graph,nested)+".pending");
            await p.Wait("!"+Page.State(graph,"group")+".pending&&!"+Page.State(graph,"group")+".incoming");
            await Toggle(p,graph,"group",false);
            try{await p.Confirm(graph,"group",false);}
            catch(TimeoutException error)
            {
                async Task<string> Observe(Page page,string field)
                {
                    var value=await page.Eval("(()=>{const f="+Page.State(graph,field)+";return f?{version:f.saved?.version,dirty:f.dirty,pending:!!f.pending,incoming:!!f.incoming,decision:!!f.incoming?.needsDecision,disabled:f.save?.disabled,status:f.state?.textContent}:null})()");
                    return value?.ToJsonString()??"null";
                }
                throw new TimeoutException("Compound removal not confirmed; author="+await Observe(p,"group")+
                    "; peer group="+await Observe(q,"group")+"; peer descendant="+await Observe(q,nested),error);
            }
            await r.Confirm(graph,"group",false);
            await Toggle(p,graph,"group",true);await p.Confirm(graph,"group",true);await r.Confirm(graph,"group",true);
            await r.Confirm(graph,nested,nestedBody);
            await p.Save(child,windows,"return 12;","return 12;");
            await p.Save(graphChild,windows,"return 100;","return 100;");
            await Owner(q,leaf,"windows",child);await Owner(q,graphChild,"windows",graphChild);
            await q.Save(root,windows,"return 16;","return 16;");await r.Confirm(root,windows,"return 16;");
            await q.Input(root,windows,"return 8;");
            await p.Input(root,presence,"false");
            await Rebut(p,q,root,presence,root,presence,store);
            That((await q.Eval(Page.State(root,windows)+".dirty"))!.GetValue<bool>(),"Rebut lost owning body draft");
            await q.Button(root,windows,"초안 취소");
            await p.Button(root,presence);await r.Confirm(root,presence,false);
            await p.Save(child,presence,"false",false);await p.Save(graphChild,presence,"false",false);
            await q.Wait($"!windows.get({J(leaf)}).entry.document.variants.some(v=>v.target==='windows')");
            await q.Wait($"!windows.get({J(graphChild)}).entry.document.variants.some(v=>v.target==='windows')");
            await q.Wait(Page.State(root,windows)+".input.disabled");
            await ProposeRefusal(p,root,windows,1,403);await ProposeRefusal(p,root,presence,0,409,"stale_revision");
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
        }
        int revision=Frames(store).Count;
        Directory.Move(source,source+"-offline");
        await Result(revision,"portable",9,19);
        await Result(revision,"windows",9,19);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");
            foreach(var id in new[]{root,child,leaf,graph,graphChild})await p.Open(id);
            await p.Confirm(root,presence,false);await p.Confirm(child,presence,false);await p.Confirm(graphChild,presence,false);
            await p.Confirm(root,windows,"return 16;");await p.Confirm(child,windows,"return 12;");await p.Confirm(graph,node,"return 19;");await p.Confirm(graph,nested,nestedBody);
            await p.Save(root,presence,"true",true);
            await Owner(p,leaf,"windows",root);
        }
        await Result(revision+1,"windows",16,19);
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(child);await p.Open(graphChild);
            await p.Save(child,presence,"true",true);await p.Save(graphChild,presence,"true",true);
        }
        await Result(revision+3,"windows",12,100);
        await Result(revision+3,"portable",9,19);
        Same(source+"-offline",original);
        pass("inherited native Function/Blueprint actual owner, independent child specialization, target-only owner/subtree rebuttal and group Undo, captured and new implementation removal/Undo, multilevel target fallback, restart and actual Build/Run");
    }
}
