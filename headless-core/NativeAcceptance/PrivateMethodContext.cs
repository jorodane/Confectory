using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task PrivateMethodContext()
    {
        string source=Path.Combine(tools.Root,"private-method-context"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",donor=ns+"::WorkProvider",helper=ns+"::PartnerSlot",helperBody=ns+"::PartnerProvider",module=ns+"::Rules",copy=ns+"::Copied_Body",form="provider:new",node="node:result",slot="$module-override:"+feature;
        string Text(int add)=>"return calls.Partner.Invoke(value) + "+add+";";
        await tools.Emit(source);
        Append(source,"lib/pack.cpack","""
            element Workslot function "work.celem";
            element WorkProvider implementation "work-provider.celem";
            element PartnerSlot function "partner.celem";
            element PartnerProvider implementation "partner-provider.celem";
            element Rules module "rules.celem";
            """);
        Write(source,"lib/work.celem",$"function {feature} (int value) -> int {{ }}");
        Write(source,"lib/work-provider.celem",$"implementation {donor} for {feature} (int value) -> int {{ import {helper} as Partner (int) -> int; body common \"work.csbody\"; }}");
        Write(source,"lib/partner.celem",$"function {helper} (int n) -> int {{ }}");
        Write(source,"lib/partner-provider.celem",$"implementation {helperBody} for {helper} (int n) -> int {{ body common \"partner.csbody\"; }}");
        Write(source,"lib/rules.celem",$"module {module} {{ require {feature} (int) -> int; default {feature} with {donor}; require {helper} (int) -> int; default {helper} with {helperBody}; }}");
        Write(source,"lib/work.csbody",Text(1));Write(source,"lib/partner.csbody","return n * 2;");
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            System.Console.WriteLine("method-context="+type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),new object[]{5}));
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string f=Page.Field(feature,form),state=Page.State(feature,form);
        async Task Copy(Page p)
        {
            await p.Fill(f+".querySelector('[data-provider-donor]')",donor);
            await p.Fill(f+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(f+".querySelector('[data-provider-owner]')",owner);
        }
        async Task Undo(Page p)
        {
            await p.Fill(f+".querySelector('[data-provider-history]')",owner+"|Copied");
            await p.Click(f+".querySelector('[data-provider-undo]')");await p.Button(feature,form);
        }
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,donor,helper,helperBody,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(f+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===1)");
            await Copy(p);await q.Save(donor,"body:common",Text(3),Text(3));
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Stale same-module method source accepted");
            await p.Button(feature,form,"초안 취소");await p.Click(f+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(donor)+"&&c.version===2)");
            await Copy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,node,Text(3));
            var graph=Parse((await p.Eval(Page.State(copy,"$graph")+".saved.value")).S());
            var context=graph["nodes"]![0]!["implementationContext"]!;
            That(context["implementation"].S()==copy&&context["imports"]!["Partner"]!["feature"].S()==helper&&
                context["imports"]!["Partner"]!["scope"] is null,"Native method alias or owner context lost");
            await p.Save(copy,node,Text(10),Text(10));await q.Confirm(donor,"body:common",Text(3));
            await q.Save(owner,"Name","unrelated","unrelated");await TargetOnly(p);await TargetOnly(q);
            revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Native context copy Save accessed original or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string provider,int expected)
        {
            var built=await Build(store,revision,digest,"portable");try
            {
                That(built["stdout"].S().Contains("method-context="+expected,StringComparison.Ordinal),"Actual native same-module call differs: "+built["stdout"].S());
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==provider)&&
                    built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==helper&&row["implementation"].S()==helperBody),"Exact native owner slot bindings differ");
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(copy,20);
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);await Undo(p);await p.Confirm(owner,slot,"");
            revision=Frames(store).Count;
        }
        await Run(donor,13);Same(source+"-offline",original);
        pass("native exact direct same-Module method alias and internal required slot import preserved by private copy, stale source refusal, atomic inverse and actual source-offline Build/Run");
    }
}
