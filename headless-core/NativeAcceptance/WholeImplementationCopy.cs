using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task WholeImplementationCopy()
    {
        string source=Path.Combine(tools.Root,"whole-implementation-copy"),store=source+"-store",caller=Id("StartBody"),anchor=Id("Anchorone"),owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=feature+"_Body",copy=ns+"::Cloned_Body",module=ns+"::Rules",
            form="provider:new",overrideField="$module-override:"+feature,attachment="$module-attachment",body="body:common",node="node:result";
        await tools.Emit(source);
        // The real final Builder, not the deliberately narrower shared
        // independent Module compiler, must link the selected owner slot.
        // This fixture-only entry invokes the exact generated binding
        // symbol derived by the existing Generation.BindingSymbol rule.
        Append(source,"project.cproj",$"always {owner};");
        string binding="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var assembly=System.Reflection.Assembly.GetEntryAssembly()!;
            var type=assembly.GetType("{{binding}}",true)!;
            var instance=System.Activator.CreateInstance(type,true)!;
            System.Console.WriteLine("private-copy="+type.GetMethod("Invoke")!.Invoke(instance,new object[] { 5 }));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{caller,anchor,owner})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string f=Page.Field(caller,"function:new");
            await p.Fill(f+".querySelector('[data-part=function-pack]')",ns);await p.Fill(f+".querySelector('[data-part=function-kind]')","module-provider");
            await TypedFunction(p,caller,"Workslot",[("value","int")],"int","return value + 10;");
            await p.Button(caller,"function:new");foreach(var page in new[]{p,q,r}){await page.Open(feature);await page.Open(donor);}
            string mf=Page.Field(anchor,"contract:new");
            await p.Fill(mf+".querySelector('[data-part=contract-pack]')",ns);
            await p.Fill(mf+".querySelector('[data-part=contract-kind]')","module");
            await p.Fill(mf+".querySelector('[data-part=contract-name]')","Rules");
            await p.Fill(mf+".querySelector('[data-part=contract-definition]')",J(new[]{new{function=feature,provider=donor}}));
            await p.Button(anchor,"contract:new");foreach(var page in new[]{p,q,r})await page.Open(module);
            await p.Save(owner,attachment,module,module);
            string controls=Page.Field(feature,form);
            async Task Form(Page page)
            {
                await page.Fill(controls+".querySelector('[data-provider-donor]')",donor);
                await page.Fill(controls+".querySelector('[data-provider-name]')","Cloned");
            }
            int sent=(await p.Eval("recorded.length")).I();
            await Form(p);That((await p.Eval("recorded.length")).I()==sent,"Whole implementation draft transmitted");
            await q.Save(donor,body,"return this is object ? value + 20 : -1;","return this is object ? value + 20 : -1;");
            int before=Frames(store).Count;
            await p.Button(feature,form);await p.Wait(Page.State(feature,form)+".dirty&&!"+Page.State(feature,form)+".pending");
            That(Frames(store).Count==before,"Stale donor revision was copied");
            await p.Button(feature,form,"초안 취소");
            await p.Click(controls+".querySelector('[data-provider-refresh]')");await p.Wait("!windows.get("+J(feature)+").reloading");
            await Form(p);await q.Input(feature,form,J(new{name="Cloned",source="return value + 99;"}));
            await Rebut(p,q,feature,form,feature,form,store);await q.Button(feature,form,"초안 취소");
            await p.Button(feature,form);foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,node,"return this is object ? value + 20 : -1;");
            var graphText=(await p.Eval(Page.State(copy,"$graph")+".saved.value")).S();
            var graph=Parse(graphText);var context=graph["nodes"]![0]!["implementationContext"]!;
            That(graph["copySource"]!["implementation"].S()==donor&&graph["copySource"]!["bodyOrigin"].S()==donor&&graph["copySource"]!["target"].S()=="common"&&context["implementation"].S()==copy&&
                graph["nodes"]![0]!["sourceIdentity"]!.S().EndsWith("overlay-function-Workslot.csbody"),"Whole native donor/context provenance differs");
            await p.Input(copy,node,"return this is object ? value + 30 : -1;");await p.Button(copy,node);
            await p.Wait("!"+Page.State(copy,node)+".pending");
            That((await p.Eval(Page.State(copy,node)+".saved.value")).S()=="return this is object ? value + 30 : -1;",
                "Copied node Save: "+(await p.Eval(Page.State(copy,node)+".state.textContent")).S());
            await q.Confirm(copy,node,"return this is object ? value + 30 : -1;");
            await q.Confirm(donor,body,"return this is object ? value + 20 : -1;");
            await p.Wait("[..."+Page.State(owner,overrideField)+".input.options].some(o=>o.value==="+J(copy)+")");
            await p.Save(owner,overrideField,copy,copy);await r.Confirm(owner,overrideField,copy);
            await ProposeRefusal(r,feature,"provider:create:Forbidden",0,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            revision=Frames(store).Count;
            var receipt=Frames(store).Single(frame=>frame.Commit["Changes"]!.AsArray().Any(c=>c!["Target"]!["FieldId"].S()=="provider:create:Cloned"));
            That(receipt.Commit["Changes"]!.AsArray().Count==3,"Native implementation copy was not indivisible");
            if(server.Trace is { } trace)
            {
                var log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"Copy Save accessed source/compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");foreach(string id in new[]{copy,owner,donor})await p.Open(id);
            await p.Confirm(copy,node,"return this is object ? value + 30 : -1;");await p.Confirm(owner,overrideField,copy);await p.Confirm(donor,body,"return this is object ? value + 20 : -1;");
        }
        var result=await Build(store,revision,digest,"portable");
        try
        {
            var bindings=result["report"]!["bindings"]!.AsArray();
            That(bindings.Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==copy),"Final native link did not choose the private copied implementation");
            That(result["stdout"].S().Contains("private-copy=35",StringComparison.Ordinal),"Native copied implementation result: "+result["stdout"].S());
        }
        finally{DeleteBuild(result,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("native confirmed selected C# whole implementation copied to independent method-context Blueprint, stale donor refusal, local target-only rebuttal, edited copy private Module slot, source-offline replay and actual final native module slot Build/Run");
    }
}
