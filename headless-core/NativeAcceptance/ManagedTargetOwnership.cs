using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedTargetOwnership()
    {
        string source=Path.Combine(tools.Root,"managed-target-ownership"),store=source+"-store";
        const string ns="Integrated.Lib",variant=ns+"::Variant",common=variant+"Body",windows=common+"#blueprint-windows",linux=common+"#blueprint-linux",
            external=ns+"::ExternalBody",created=ns+"::Compose_Body",scoped=ns+"::Workslot",provider=scoped+"_Body",module=ns+"::Workrules",
            node="node:result",slot="insert:result:exit:return",win="body:windows",presence="$body-presence:windows",attachment="$module-attachment";
        string anchor=Id("Anchorone"),caller=Id("StartBody"),owner=Id("Other"),outer=Id("Invokecompose_Body");
        await tools.Emit(source);await tools.Emit(Path.Combine(source,"lib"),"--emit-overlay-managed-serial-variants");
        Append(source,"lib/pack.cpack","element Variant function \"variant.celem\"; element VariantBody implementation \"variant-body.celem\";");
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        Append(source,"start-body.celem",$"import {variant} as Variant () -> int;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string group="";
        async Task Create(Page p,Page r,string name,string mode,string sourceText,bool param=false)
        {
            string form=Page.Field(caller,"function:new");
            await p.Fill(form+".querySelector('[data-part=function-pack]')",ns);
            await p.Fill(form+".querySelector('[data-part=function-kind]')",mode);
            await p.Fill(form+".querySelector('[data-part=function-name]')",name);
            if(param)await p.Fill(form+".querySelector('[data-parameter-name=\"0\"]')","value");
            await p.Fill(form+".querySelector('[data-part=function-source]')",sourceText);
            await p.Button(caller,"function:new");await r.Open(ns+"::"+name+"_Body");
            await p.Wait("!"+Page.State(caller,"function:new")+".pending&&!"+Page.State(caller,"function:new")+".dirty");
        }
        async Task Run(string target,params string[] lines)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);
            try
            {
                string output=receipt["stdout"].S();
                That(lines.All(line=>output.Contains(line,StringComparison.Ordinal)),"Native target result: "+output);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{anchor,caller,owner,common,windows,linux,external})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Open(variant);await p.Click($"windows.get({J(variant)}).functionDocument.querySelector('[data-open-implementation=windows]')");
            await p.Wait("windows.has("+J(windows)+")");
            const string winBody="Console.WriteLine(\"managed windows\"); return 0;",linBody="Console.WriteLine(\"managed linux\"); return 0;";
            await p.Save(windows,node,winBody,winBody);await r.Confirm(windows,node,winBody);
            await q.Save(linux,node,linBody,linBody);await r.Confirm(linux,node,linBody);
            await CompoundDraft(p,windows,slot,LogBody("managed child one"),LogBody("managed child two"));await p.Button(windows,slot);
            await r.Confirm(windows,slot,CompoundValue(LogBody("managed child one"),LogBody("managed child two")));
            group=ByKind(await Graph(r,windows,"$graph",2),"graph")["id"].S();
            string child="node:"+group+"/first",groupPresence="cell:presence:"+group;
            await q.Input(windows,child,LogBody("managed child updated"));await p.Input(windows,groupPresence,"false");
            await Rebut(p,q,windows,groupPresence,windows,groupPresence,store,"복합 셀 삭제 저장");
            await p.Button(windows,groupPresence,"초안 취소");await q.Button(windows,child);
            // Polling order is independent. A reader seeing the child commit does
            // not establish the dependency versions held by the deleting writer.
            foreach(var page in new[]{q,r,p})await page.Confirm(windows,child,LogBody("managed child updated"));
            string childState=Page.State(windows,child),presenceState=Page.State(windows,groupPresence);
            await q.Wait("!"+childState+".dirty&&!"+childState+".pending");
            await p.Wait("!"+presenceState+".dirty&&!"+presenceState+".pending&&!staleBasis("+presenceState+")");
            await Toggle(p,windows,groupPresence,false);
            await p.Confirm(windows,groupPresence,false);await r.Confirm(windows,groupPresence,false);
            // C# target specialization on a captured managed function.
            await p.Save(external,win,"return 81;","return 81;");await r.Confirm(external,win,"return 81;");
            await p.Save(external,presence,"false",false);await r.Confirm(external,presence,false);
            // A newly created managed Blueprint can own an independent C#
            // specialization with its native common graph as fallback.
            await Create(p,r,"Compose","blueprint","return 21;");
            await p.Open(created);await p.Save(created,win,"return 31;","return 31;");await r.Confirm(created,win,"return 31;");
            // An explicit module-scoped function has no global default and
            // only its true native provider is added to the same owner.
            await Create(p,r,"Workslot","module-provider","return value + 10;",true);
            await p.Open(provider);await p.Save(provider,win,"return value + 20;","return value + 20;");await r.Confirm(provider,win,"return value + 20;");
            await p.Wait("moduleChoices.some(c=>c.function==="+J(scoped)+"&&c.providers.includes("+J(provider)+"))");
            string mf=Page.Field(anchor,"contract:new");
            await p.Fill(mf+".querySelector('[data-part=contract-pack]')",ns);
            await p.Fill(mf+".querySelector('[data-part=contract-kind]')","module");
            await p.Fill(mf+".querySelector('[data-part=contract-name]')","Workrules");
            await p.Fill(mf+".querySelector('[data-part=contract-definition]')",J(new[]{new{function=scoped,provider}}));
            await p.Button(anchor,"contract:new");await r.Open(module);
            await r.Confirm(module,"$module-default:"+scoped,provider);
            await p.Wait("[..."+Page.State(owner,attachment)+".input.options].some(o=>o.value==="+J(module)+")");
            await p.Save(owner,attachment,module,module);await r.Confirm(owner,attachment,module);
            // A scoped provider must never appear as a direct call candidate.
            await p.Open(caller);await TypedFunction(p,caller,"Invokecompose",[],"int","return 0;",true);
            await p.Button(caller,"function:new");await p.Open(outer);await r.Open(outer);
            await p.Wait("documents.get("+J(outer)+").callCatalog.some(c=>c.id==="+J(ns+"::Compose")+")");
            That(!(await p.Eval("documents.get("+J(outer)+").callCatalog.some(c=>c.id==="+J(scoped)+")"))!.GetValue<bool>(),"Scoped module function exposed as public direct call");
            var call=await CallDraft(p,outer,slot,ns+"::Compose",new());
            call["signature"]=(await p.Eval("documents.get("+J(outer)+").callCatalog.find(c=>c.id==="+J(ns+"::Compose")+").signature")).S();
            await p.Button(outer,slot);await r.Confirm(outer,slot,call);
            string result=ByKind(await Graph(r,outer,"$graph",2),"call")["id"].S();await BindingSave(p,outer,"$return-binding",new{node=result});
            const string main="Console.WriteLine(\"variant=\"+calls.Variant.Invoke()); Console.WriteLine(\"external=\"+calls.Externalfn.Invoke()); Console.WriteLine(\"compose=\"+calls.Invokecompose.Invoke()); return 0;";
            await p.Save(caller,"body:common",main,main);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),
                    "Ordinary managed authoring read source or launched compiler");
            }
        }
        await Run("portable","common-original","compose=21");await Run("windows","managed windows","compose=31");
        if(OperatingSystem.IsLinux())await Run("linux","managed linux","compose=21");
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");foreach(string id in new[]{windows,external,created,provider,module,owner})await p.Open(id);
            string groupPresence="cell:presence:"+group;
            await p.Confirm(windows,groupPresence,false);await Toggle(p,windows,groupPresence,true);await p.Confirm(windows,groupPresence,true);
            await p.Confirm(windows,"node:"+group+"/first",LogBody("managed child updated"));
            await p.Confirm(external,presence,false);await p.Save(external,presence,"true",true);await p.Confirm(external,win,"return 81;");
            await p.Confirm(created,win,"return 31;");await p.Confirm(provider,win,"return value + 20;");
            await p.Confirm(module,"$module-default:"+scoped,provider);await p.Confirm(owner,attachment,module);
        }
        var receipt=await Build(store,Frames(store).Count,digest,"windows");
        try
        {
            string output=receipt["stdout"].S();That(output.Contains("managed child updated")&&output.Contains("managed child two")&&output.Contains("external=81")&&output.Contains("compose=31"),"Restored native execution: "+output);
            string reconstruction=receipt["output"].S();
            That(File.ReadAllText(Path.Combine(reconstruction,"lib","overlay-function-Workslot.celem")).TrimEnd().EndsWith("{ }",StringComparison.Ordinal),"Scoped function gained a global default");
            var built=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);That(built.Code==0,"Native module harness build");
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            string workspace=Path.Combine(tools.Root,"managed module execution");
            foreach(var (target,expected) in new[]{("portable",15),("windows",25)})
            {
                var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(reconstruction,"project.cproj"),workspace,owner,module,target],useTemp:true);
                That(compiled.Code==0,"Native module compile failed: "+compiled.Err+" "+compiled.Out);
                var closure=Parse(compiled.Out)["Closure"]!;
                That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==scoped&&row["Implementation"].S()==provider),"Wrong native scoped provider");
                var run=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(reconstruction,"project.cproj"),workspace,closure["Id"].S(),scoped,"[5]"],useTemp:true);
                That(run.Code==0&&Parse(run.Out)["Value"].I()==expected,"Actual native module dispatch: "+run.Out+" "+run.Err);
            }
            Same(source+"-offline",original);
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        pass("managed captured target Blueprint topology and grouped Undo, captured/new managed target C# specialization and presence, actual module-scoped provider/attachment, no public default, peer draft preservation, restart and native target Build/Run/dispatch");
    }
}
