using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedTargetGraphCreation()
    {
        string source=Path.Combine(tools.Root,"managed-target-graph-creation"),store=source+"-store",caller=Id("StartBody"),outer=Id("Invokevariant_Body");
        const string ns="Integrated.Lib",feature=ns+"::Compose",common=feature+"_Body",windows=common+"#blueprint-windows",
            linux=common+"#blueprint-linux",presence="$target-graph-presence",slot="insert:result:exit:return",node="node:result";
        await tools.Emit(source);Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string child="";
        async Task Run(string target,int result,params string[] extra)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);
            try
            {
                string output=receipt["stdout"].S();
                That(output.Contains("variant-result="+result,StringComparison.Ordinal)&&extra.All(line=>output.Contains(line,StringComparison.Ordinal)),"Wrong actual native variant result: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})await page.Open(caller);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=function-pack]')",ns);
            await p.Fill(form+".querySelector('[data-part=function-kind]')","unbound");
            await TypedFunction(p,caller,"Extra",[],"int","return 35;");
            await p.Button(caller,"function:new");await r.Open(ns+"::Extra_Body");
            await p.Wait("!"+Page.State(caller,"function:new")+".pending&&!"+Page.State(caller,"function:new")+".dirty");
            await p.Fill(form+".querySelector('[data-part=function-pack]')",ns);
            await TypedFunction(p,caller,"Compose",[],"int","return 21;",true);
            await p.Button(caller,"function:new");foreach(var page in new[]{p,q,r})await page.Open(common);
            // A canonical common call must be retained when a new target
            // body is declared on the same native implementation.
            var same=await CallDraft(p,common,slot,ns+"::Externalfn",new());
            await p.Button(common,slot);await r.Confirm(common,slot,same);
            await p.Input(common,"blueprint:windows","return 31;");await p.Button(common,"blueprint:windows");
            try{await p.Wait("catalogEntries.has("+J(windows)+")");}
            catch(TimeoutException error){throw new TimeoutException("Target graph creation: "+(await p.Eval(Page.State(common,"blueprint:windows")+"?.state.textContent")),error);}
            foreach(var page in new[]{p,q,r})await page.Open(windows);
            await r.Confirm(windows,node,"return 31;");await r.Confirm(windows,presence,true);
            await p.Open(feature);await p.Click("windows.get("+J(feature)+").functionDocument.querySelector('[data-open-implementation=windows]')");
            await p.Wait("windows.has("+J(windows)+")");
            await p.Input(common,"blueprint:linux","return 41;");await p.Button(common,"blueprint:linux");
            foreach(var page in new[]{p,q,r})await page.Open(linux);
            await r.Confirm(linux,node,"return 41;");
            await ProposeRefusal(p,common,"body:windows",0,403);
            await p.Save(windows,node,"return 32;","return 32;");
            await q.Save(linux,node,"return 42;","return 42;");
            var variantCall=await CallDraft(p,windows,slot,ns+"::Extra",new());
            variantCall["signature"]=(await p.Eval("documents.get("+J(windows)+").callCatalog.find(c=>c.id==="+J(ns+"::Extra")+").signature")).S();
            await p.Button(windows,slot);await r.Confirm(windows,slot,variantCall);
            string callId=ByKind(await Graph(r,windows,"$graph",2),"call")["id"].S();
            await BindingSave(p,windows,"$return-binding",new{node=callId});
            string tail="insert:"+callId+":exit:return";
            await CompoundDraft(p,windows,tail,LogBody("target child old"),LogBody("target child second"));
            await p.Button(windows,tail);await r.Confirm(windows,tail,CompoundValue(LogBody("target child old"),LogBody("target child second")));
            await r.Wait(Page.State(windows,"$graph")+".saved.graph.nodes.some(n=>n.kind==='graph')");
            child="node:"+(await r.Eval(Page.State(windows,"$graph")+".saved.graph.nodes.find(n=>n.kind==='graph').id")).S()+"/first";
            await q.Input(windows,child,LogBody("target child new"));await p.Input(windows,presence,"false");
            await Rebut(p,q,windows,presence,windows,presence,store);
            await p.Button(windows,presence,"초안 취소");await q.Button(windows,child);await r.Confirm(windows,child,LogBody("target child new"));
            await p.Save(windows,presence,"false",false);await r.Confirm(windows,presence,false);
            await p.Wait("!"+Page.State(windows,child)+".canWrite");await ProposeRefusal(p,windows,child,2,403);
            await p.Open(caller);await p.Wait("!"+Page.State(caller,"function:new")+".pending");
            await TypedFunction(p,caller,"Invokevariant",[],"int","return 0;",true);await p.Button(caller,"function:new");
            foreach(var page in new[]{p,q,r})await page.Open(outer);
            var composed=await CallDraft(p,outer,slot,feature,new());
            composed["signature"]=(await p.Eval("documents.get("+J(outer)+").callCatalog.find(c=>c.id==="+J(feature)+").signature")).S();
            await p.Button(outer,slot);await r.Confirm(outer,slot,composed);
            string result=ByKind(await Graph(r,outer,"$graph",2),"call")["id"].S();await BindingSave(p,outer,"$return-binding",new{node=result});
            const string main="Console.WriteLine(\"variant-result=\"+calls.Invokevariant.Invoke()); return 0;";
            await p.Save(caller,"body:common",main,main);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Ordinary target graph Save accessed source or compiler");
            }
        }
        await Run("portable",21);await Run("windows",21);if(OperatingSystem.IsLinux())await Run("linux",42);
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(windows);await p.Open(linux);await p.Open(common);
            await p.Confirm(windows,presence,false);await p.Save(windows,presence,"true",true);
            await p.Confirm(windows,child,LogBody("target child new"));await p.Confirm(windows,node,"return 32;");
            await p.Confirm(linux,node,"return 42;");await p.Confirm(common,node,"return 21;");
        }
        await Run("windows",35,"target child new","target child second");
        Same(source+"-offline",original);
        pass("new managed target Blueprint declarations, independent graph scopes and exact shared canonical common/target import union, grouped presence/Undo and peer draft rebut, target reservation, source-offline replay and actual target Build/Run");
    }
}
