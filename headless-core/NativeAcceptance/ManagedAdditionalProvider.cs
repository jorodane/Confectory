using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ManagedAdditionalProvider()
    {
        string source=Path.Combine(tools.Root,"managed-additional-provider"),store=source+"-store",caller=Id("StartBody"),anchor=Id("Anchorone"),owner=Id("Other");
        const string ns="Integrated.Lib",feature=ns+"::Workslot",originalProvider=feature+"_Body",alternate=ns+"::Alternate_Body",module=ns+"::Rules",
            form="provider:new",defaultField="$module-default:"+feature,overrideField="$module-override:"+feature,attachment="$module-attachment";
        await tools.Emit(source);Append(source,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        string[] scope=["--integrated","--managed-packs=Integrated.Lib","--managed-authoring"];
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store,scope);
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            foreach(var page in new[]{p,q,r})foreach(string id in new[]{caller,anchor,owner})await page.Open(id);
            await Monitor(p);await Monitor(q);long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            string f=Page.Field(caller,"function:new");
            await p.Fill(f+".querySelector('[data-part=function-pack]')",ns);await p.Fill(f+".querySelector('[data-part=function-kind]')","module-provider");
            await TypedFunction(p,caller,"Workslot",[("value","int")],"int","return value + 10;");
            await p.Button(caller,"function:new");foreach(var page in new[]{p,q,r})await page.Open(feature);
            string mf=Page.Field(anchor,"contract:new");
            await p.Fill(mf+".querySelector('[data-part=contract-pack]')",ns);
            await p.Fill(mf+".querySelector('[data-part=contract-kind]')","module");
            await p.Fill(mf+".querySelector('[data-part=contract-name]')","Rules");
            await p.Fill(mf+".querySelector('[data-add-requirement]')",feature);
            await p.Wait(mf+".querySelector('[data-requirement]').value==="+J(originalProvider));
            await p.Button(anchor,"contract:new");foreach(var page in new[]{p,q,r})await page.Open(module);
            await p.Save(owner,attachment,module,module);await r.Confirm(owner,attachment,module);
            await p.Input(feature,form,J(new{name="Alternate",source="return value + 30;"}));
            await q.Input(feature,form,J(new{name="Alternate",source="return value + 99;"}));
            await Rebut(p,q,feature,form,feature,form,store);await q.Button(feature,form,"초안 취소");
            await p.Button(feature,form);foreach(var page in new[]{p,q,r})await page.Open(alternate);
            await r.Confirm(alternate,"body:common","return value + 30;");
            await p.Wait("[..."+Page.State(module,defaultField)+".input.options].some(o=>o.value==="+J(alternate)+")");
            await q.Save(alternate,"body:windows","return value + 40;","return value + 40;");
            await p.Save(module,defaultField,alternate,alternate);await r.Confirm(module,defaultField,alternate);
            await ProposeRefusal(r,feature,"provider:create:Invalid",0,403);
            await TargetOnly(p);await TargetOnly(q);Same(source,original);
            if(server.Trace is { } trace)
            {
                var observed=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains("csc.dll",StringComparison.Ordinal)&&!observed.Contains(source+"/",StringComparison.Ordinal),"Provider Save accessed source/compiler");
            }
        }
        string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
        var built=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);That(built.Code==0,"Native module harness build");
        async Task RunModule(string target,string provider,int expected)
        {
            var receipt=await Build(store,Frames(store).Count,digest,target);
            try
            {
                string workspace=Path.Combine(tools.Root,"provider-dispatch-"+Guid.NewGuid().ToString("N"));
                var compiled=await tools.Command(tools.Dotnet,[legacy,"compile-module",Path.Combine(receipt["output"].S(),"project.cproj"),workspace,owner,module,target],useTemp:true);
                That(compiled.Code==0,"Module compile: "+compiled.Err+" "+compiled.Out);
                var closure=Parse(compiled.Out)["Closure"]!;
                That(closure["Slots"]!.AsArray().Any(row=>row!["Function"].S()==feature&&row["Implementation"].S()==provider),"Wrong native provider");
                var result=await tools.Command(tools.Dotnet,[legacy,"run-module",Path.Combine(receipt["output"].S(),"project.cproj"),workspace,closure["Id"].S(),feature,"[5]"],useTemp:true);
                That(result.Code==0&&Parse(result.Out)["Value"].I()==expected,"Module invocation: "+result.Out+" "+result.Err);
            }
            finally{DeleteBuild(receipt,tools.BuildTemp);}
        }
        await RunModule("portable",alternate,35);await RunModule("windows",alternate,45);
        Directory.Move(source,source+"-offline");
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(module);await p.Open(owner);await p.Open(alternate);
            await p.Confirm(module,defaultField,alternate);await p.Confirm(alternate,"body:windows","return value + 40;");
            await p.Save(owner,overrideField,originalProvider,originalProvider);
        }
        await RunModule("portable",originalProvider,15);Same(source+"-offline",original);
        pass("managed fixed Module contract additional native provider, same-name rebut and target-only choices, default/owner override and target-specific dispatch, source-offline replay and Build/Run");
    }
}
