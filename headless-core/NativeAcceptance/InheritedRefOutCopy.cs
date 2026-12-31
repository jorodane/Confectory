using System.Text;
using static Check;

sealed partial class Scenarios
{
    public Task InheritedRefOutCopy()=>InheritedRefOutCopyCore(false);
    public Task SelectedTargetCopy()=>InheritedRefOutCopyCore(true);
    async Task InheritedRefOutCopyCore(bool specialized)
    {
        string source=Path.Combine(tools.Root,specialized?"selected-target-copy":"inherited-ref-out-copy"),store=source+"-store",owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Storage",parent=ns+"::StorageParent",child=ns+"::StorageChild",leaf=ns+"::StorageLeaf",copy=ns+"::Copied_Body",module=ns+"::StorageRules",form="provider:new",node="node:result";
        const string signature="(ref int value, out int extra) -> int";
        const string originalBody="value += 2; extra = value * 3; return value + extra;";
        const string revisedBody="value += 3; extra = value * 3; return value + extra;";
        const string copyBody="value += 4; extra = value * 3; return value + extra;";
        await tools.Emit(source);
        string selectedTarget=specialized?"portable":"common",bodyField="body:"+selectedTarget,selectedFile=specialized?"storage-target.csbody":"storage.csbody";
        Append(source,"lib/pack.cpack","""
            element Storage function "storage.celem";
            element StorageParent implementation "storage-parent.celem";
            element StorageChild implementation "storage-child.celem";
            element StorageLeaf implementation "storage-leaf.celem";
            element StorageRules module "storage-rules.celem";
            """);
        Write(source,"lib/storage.celem",$"function {feature} {signature} {{ }}");
        Write(source,"lib/storage-parent.celem",$"implementation {parent} for {feature} {signature} {{ body common \"storage.csbody\"; "+(specialized?"body portable \"storage-target.csbody\"; ":"")+"}");
        Write(source,"lib/storage-child.celem",$"implementation {child} for {feature} {signature} extends {parent} {{ }}");
        Write(source,"lib/storage-leaf.celem",$"implementation {leaf} for {feature} {signature} extends {child} {{ }}");
        Write(source,"lib/storage-rules.celem",$"module {module} {{ require {feature} (ref int, out int) -> int; default {feature} with {parent}; }}");
        Write(source,"lib/storage.csbody",specialized?"value += 100; extra = value; return value;":originalBody);
        if(specialized)Write(source,"lib/storage-target.csbody",originalBody);
        Append(source,"project.cproj",$"always {owner};");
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
        string f=Page.Field(feature,form),state=Page.State(feature,form),overrideField="$module-override:"+feature;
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
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{owner,feature,parent,leaf,module})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await p.Wait(state+"?.saved.copyChoices.some(c=>c.id==="+J(leaf)+"&&c.bodyOrigin==="+J(parent)+"&&c.target==="+J(selectedTarget)+")");
            await p.Save(owner,"$module-attachment",module,module);
            await p.Click(f+".querySelector('[data-provider-refresh]')");await p.Wait(state+".saved.privateOwners.includes("+J(owner)+")");
            await Copy(p);await q.Save(parent,bodyField,revisedBody,revisedBody);
            int before=Frames(store).Count;await p.Button(feature,form);await p.Wait(state+".dirty&&!"+state+".pending");
            That(Frames(store).Count==before,"Inherited copy used a stale declaring-body version");
            await p.Button(feature,form,"초안 취소");await p.Click(f+".querySelector('[data-provider-refresh]')");
            await p.Wait(state+".saved.copyChoices.some(c=>c.id==="+J(leaf)+"&&c.version===2)");await Copy(p);await p.Button(feature,form);
            await p.Confirm(owner,overrideField,copy);
            foreach(var page in new[]{p,q,r})await page.Open(copy);
            await r.Confirm(copy,node,revisedBody);
            var graph=Parse((await p.Eval(Page.State(copy,"$graph")+".saved.value")).S());
            That(graph["copySource"]!["implementation"].S()==leaf&&graph["copySource"]!["bodyOrigin"].S()==parent&&graph["copySource"]!["target"].S()==selectedTarget&&
                graph["nodes"]![0]!["implementationContext"]!["implementation"].S()==copy&&graph["nodes"]![0]!["sourceIdentity"].S().EndsWith("lib/"+selectedFile),"Inherited selected/declaring identity lost");
            await p.Save(copy,node,copyBody,copyBody);await r.Confirm(copy,node,copyBody);await q.Confirm(parent,bodyField,revisedBody);
            await TargetOnly(p);await TargetOnly(q);revision=Frames(store).Count;Same(source,original);
            if(server.Trace is { } trace)
            {
                string log=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!log.Contains("execve(",StringComparison.Ordinal)&&!log.Contains("csc.dll",StringComparison.Ordinal)&&!log.Contains(source+"/",StringComparison.Ordinal),"Inherited storage copy Save accessed compiler/source");
            }
        }
        Directory.Move(source,source+"-offline");
        async Task Run(string provider,string expected)
        {
            var built=await Build(store,revision,digest,"portable");try
            {
                That(built["report"]!["bindings"]!.AsArray().Any(row=>row!["owner"].S()==owner&&row["function"].S()==feature&&row["implementation"].S()==provider),"Native copied inherited slot differs");
                That(built["stdout"].S().Contains("storage="+expected,StringComparison.Ordinal),"Actual ref/out caller storage differs: "+built["stdout"].S());
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        await Run(copy,"9,27,36");
        await using(var server=await tools.Server(source,store,digest,resume:true,scope:scope))
        {
            await using var p=await Login(server,"writerA");await p.Open(feature);await p.Open(copy);await p.Open(owner);
            await p.Confirm(copy,node,copyBody);await p.Confirm(owner,overrideField,copy);
            await p.Fill(f+".querySelector('[data-provider-history]')",owner+"|Copied");await p.Click(f+".querySelector('[data-provider-undo]')");await p.Button(feature,form);
            await p.Confirm(owner,overrideField,"");revision=Frames(store).Count;
        }
        await Run(parent,"8,24,32");Same(source+"-offline",original);
        pass((specialized?"native selected portable target and no common fallback: ":"")+"native same-owner inherited selected implementation and exact declaring revision, copied method ref/out caller storage, private slot atomic inverse and actual native Build/Run");
    }
}
