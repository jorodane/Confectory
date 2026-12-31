using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task WholeMethodVariants()
    {
        string source=Path.Combine(tools.Root,"whole-method-variants"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Storage",parent=ns+"::ParentBody",child=ns+"::ChildBody",leaf=ns+"::LeafBody",module=ns+"::Rules",copy=ns+"::Copied_Body",
            signature="(ref int value, out int extra) -> int",form="provider:new",node="node:result",slot="$module-override:"+feature;
        string Text(int increment)=>$"value += {increment}; extra = value * 3; return value + extra;";
        string Variant(string impl,string target)=>target=="common"?impl:impl+"#blueprint-"+target;
        await tools.Emit(source);
        Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        Append(source,"lib/pack.cpack","""
            element Storage function "storage.celem";
            element ParentBody implementation "storage-parent.celem";
            element ChildBody implementation "storage-child.celem";
            element LeafBody implementation "storage-leaf.celem";
            element Rules module "storage-rules.celem";
            """);
        Write(source,"lib/storage.celem",$"function {feature} {signature} {{ }}");
        Write(source,"lib/storage-parent.celem",$"implementation {parent} for {feature} {signature} {{ body common \"storage-common.csbody\"; }}");
        Write(source,"lib/storage-child.celem",$"implementation {child} for {feature} {signature} extends {parent} {{ body windows \"storage-windows.csbody\"; }}");
        Write(source,"lib/storage-leaf.celem",$"implementation {leaf} for {feature} {signature} extends {child} {{ body linux \"storage-linux.csbody\"; }}");
        Write(source,"lib/storage-rules.celem",$"module {module} {{ require {feature} (ref int, out int) -> int; default {feature} with {parent}; }}");
        Write(source,"lib/storage-common.csbody",Text(2));Write(source,"lib/storage-windows.csbody",Text(10));Write(source,"lib/storage-linux.csbody",Text(20));
        string symbol="B"+Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(J(new[]{owner,feature}))))[..24].ToLowerInvariant();
        Write(source,"start.csbody",$$"""
            var type=System.Reflection.Assembly.GetEntryAssembly()!.GetType("{{symbol}}",true)!;
            object[] a={5,0};
            var result=type.GetMethod("Invoke")!.Invoke(System.Activator.CreateInstance(type,true),a);
            System.Console.WriteLine("storage="+a[0]+","+a[1]+","+result);
            return 0;
            """);
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        string f=Page.Field(feature,form),state=Page.State(feature,form);
        async Task Copy(Page p)
        {
            await p.Fill(f+".querySelector('[data-provider-donor]')",leaf);
            await p.Fill(f+".querySelector('[data-provider-name]')","Copied");
            await p.Fill(f+".querySelector('[data-provider-owner]')",owner);
        }
        int revision;
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,parent,child,leaf,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(f+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(leaf)+"&&c.version===3&&c.target.includes('windows')&&c.origins.length===3)");
            await Copy(p);await q.Save(child,"body:windows",Text(11),Text(11));
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Inherited specialized edit failed to stale complete method set");
            await p.Button(feature,form,"초안 취소");await p.Click(f+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(leaf)+"&&c.version===4)");
            await Copy(p);await p.Button(feature,form);await p.Confirm(owner,slot,copy);
            That(Frames(store).Last().Commit["Changes"]!.AsArray().Count==8,"Complete method set not one receipt");
            foreach(var (target,origin,added) in new[]{("common",parent,2),("windows",child,11),("linux",leaf,20)})
            {
                string id=Variant(copy,target);
                foreach(var page in new[]{p,q,r})await page.Open(id);
                await r.Confirm(id,node,Text(added));
                var graph=Parse((await p.Eval(Page.State(id,"$graph")+".saved.value")).S());
                That(graph["copySource"]!["implementation"].S()==leaf&&graph["copySource"]!["bodyOrigin"].S()==origin&&graph["copySource"]!["target"].S()==target,
                    "Inherited declaring body identity differs");
            }
            await p.Save(copy,node,Text(4),Text(4));await q.Save(Variant(copy,"windows"),node,Text(12),Text(12));
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains(source+"/",StringComparison.Ordinal)&&!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal),"Method variant Save accessed source or compiler");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string target,string provider,string expected)
        {
            var built=await Build(store,revision,digest,target);try
            {
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==provider),"Native method set slot differs");
                That(built["stdout"].S().Contains("storage="+expected,StringComparison.Ordinal),"Actual inherited ref/out storage differs: "+built["stdout"].S());
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run("portable",copy,"9,27,36");await Run("windows",copy,"17,51,68");
        if(OperatingSystem.IsLinux())await Run("linux",copy,"25,75,100");
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(owner);
            await p.Fill(f+".querySelector('[data-provider-history]')",owner+"|Copied");await p.Click(f+".querySelector('[data-provider-undo]')");await p.Button(feature,form);
            await p.Confirm(owner,slot,"");revision=Frames(store).Count;
        }
        await Run("windows",parent,"7,21,28");Same(source+"-offline",original);
        pass("native complete inherited C# common/windows/linux method set with exact declaring origins, ref/out caller storage, stale specialized version and atomic offline inverse");
    }
}
