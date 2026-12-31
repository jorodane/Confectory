using System.Security.Cryptography;
using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusableAsyncPackExport()
    {
        const string ns="Reuse.Flows",native="Confectory.BaseUI",runtime="Confectory.RuntimeBase",
            graph=ns+"::RunBody",owner=ns+"::Counter",feature=ns+"::Run";
        string source=Path.Combine(tools.Root,"reusable-async-author"),store=source+"-store",package=source+"-export";
        void Copy(string from,string to)
        {
            foreach(string file in Directory.EnumerateFiles(from,"*",SearchOption.AllDirectories))
            {string path=Path.Combine(to,Path.GetRelativePath(from,file));Directory.CreateDirectory(Path.GetDirectoryName(path)!);HostTools.WriteFixture(path,File.ReadAllBytes(file));}
        }
        void Native(string root)
        {
            Copy(Path.Combine(tools.Repo,"packs","base-ui"),Path.Combine(root,"native-ui"));
            Copy(Path.Combine(tools.Repo,"packs","runtime-base"),Path.Combine(root,"native-runtime"));
            // RuntimeBase is a transitive requirement, not an independent
            // direct dependency of the reusable application pack.
            Append(root,"project.cproj",$"registry {native} \"native-ui/pack.cpack\"; dependency {native} version \"0.1.0\"; registry {runtime} \"native-runtime/pack.cpack\";");
        }
        void Targets(string root)=>Append(root,"project.cproj","target windows Confectory.Build.DotNet::Portable; target linux Confectory.Build.DotNet::Linux;");
        await tools.Emit(source);
        Native(source);Targets(source);
        await tools.Emit(Path.Combine(source,"flows"),"--emit-overlay-reusable-async-variants");
        Write(source,"flows/pack.cpack",$$"""
            pack {{ns}} version "1" {
              dependency {{native}} version "0.1.0";
              element Run function "run.celem"; element RunBody implementation "run-body.celem";
              element CounterSchema schema "counter-schema.celem"; element Counter object "counter.celem";
              element Layout function "layout.celem"; element LayoutBody implementation "layout-body.celem";
            }
            """);
        Write(source,"flows/counter-schema.celem",$"schema {ns}::CounterSchema {{ field Count single general int; }}");
        Write(source,"flows/counter.celem",$"object {owner} {{ use schema {ns}::CounterSchema; data Count=3; }}");
        Write(source,"flows/layout.celem",$"function {ns}::Layout (bool bottom) -> int[] {{ provide {ns}::Layout with {ns}::LayoutBody; }}");
        Write(source,"flows/layout-body.celem",$"implementation {ns}::LayoutBody for {ns}::Layout (bool bottom) -> int[] {{ import {native}::AnchorPanel as Anchor (int[],int[],int[],int,int) -> int[]; body common \"layout.csbody\"; }}");
        Write(source,"flows/layout.csbody","return calls.Anchor.Invoke(new[]{0,0,320,240},new[]{100,bottom?210:100,20,20},new[]{60,40},5,1);");
        Append(source,"project.cproj",$"registry {ns} \"flows/pack.cpack\"; dependency {ns} version \"1\"; always {owner};");
        // Data-only ownership must not gain source authority. Reusable
        // native export separately requires an explicitly managed
        // authoring approval, which now grants proven target scopes.
        string[] dataScope=["--integrated","--managed-packs="+ns];
        string dataStore=source+"-data-only-store";
        var original=Snapshot(source);
        var(dataDigest,_)=await tools.Inspect(source,dataStore,dataScope);
        string[] graphIds=[graph,graph+"#blueprint-windows",graph+"#blueprint-linux"];
        await using(var server=await tools.Server(source,dataStore,dataDigest,scope:dataScope))
        {
            await using var p=await Login(server,"writerA");
            await p.Open(owner);
            foreach(string id in graphIds)
            {
                // The data-only catalog may omit specialized scope rows.
                // If a row is projected, it must not expose authoring.
                if(id==graph||(await p.Eval("catalogEntries.has("+J(id)+")"))!.GetValue<bool>())
                {
                    await p.Open(id);
                    That((await p.Eval("![...windows.get("+J(id)+").fields.keys()].some(k=>k.startsWith('node:')||k.startsWith('body:'))"))!.GetValue<bool>(),
                        "Data-only owner received editable external variant source: "+id);
                }
                await ProposeRefusal(p,id,"node:task",0,403);
            }
            await p.Save(owner,"Count","4",4);await p.Confirm(owner,"Count",4);
        }
        await tools.Refuse("--export-reusable-native-pack",dataStore,"1",dataDigest,"-",ns,package);
        That(!Directory.Exists(package),"Data-only export created output");
        Same(source,original);
        string[] scope=["--integrated","--managed-packs="+ns,"--managed-authoring"];
        var(digest,_)=await tools.Inspect(source,store,scope);
        await using(var server=await tools.Server(source,store,digest,scope:scope,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await p.Open(owner);await q.Open(owner);
            foreach(string id in graphIds)
            {
                await p.Open(id);await r.Open(id);
                That((await p.Eval(Page.State(id,"node:task")+".canWrite"))!.GetValue<bool>(),"Approved managed target source unavailable: "+id);
                await ProposeRefusal(r,id,"node:task",0,403);
            }
            await p.Save(owner,"Count","12",12);await q.Confirm(owner,"Count",12);
            await p.Input(owner,"Count","99");That(Frames(store).Count==1,"Private draft was published");
        }
        int revision=Frames(store).Count;
        That((await tools.Probe("--inspect-overlay-authored",store,revision.ToString(),digest))["sourceApproval"] is null,"Scalar-only edit should not create source approval");
        const string approval="-";
        var stored=Snapshot(store);Directory.Move(source,source+"-offline");
        await tools.Refuse("--export-reusable-native-pack",store,revision.ToString(),new string('0',64),approval,ns,package);
        await tools.Refuse("--export-reusable-native-pack",store,(revision-1).ToString(),digest,approval,ns,package);
        That(!Directory.Exists(package),"Refused export published output");
        var exported=await tools.Probe("--export-reusable-native-pack",store,revision.ToString(),digest,approval,ns,package);
        string receiptDigest=exported["digest"].S();
        var receipt=Parse(File.ReadAllText(Path.Combine(package,"reusable-pack.json")));
        var nativeRequirements=receipt["requiredNative"]!.AsArray();
        That(nativeRequirements.Select(row=>row!["namespace"].S()).SequenceEqual(new[]{native,runtime})&&
            nativeRequirements[0]!["dependencies"]!.AsArray().Single().S()==runtime&&nativeRequirements[1]!["dependencies"] is null,
            "Native transitive requirement closure differs");
        foreach(var requirement in nativeRequirements)
        foreach(var file in requirement!["files"]!.AsArray())
        {
            string folder=requirement["namespace"].S()==native?"native-ui":"native-runtime";
            byte[] bytes=File.ReadAllBytes(Path.Combine(source+"-offline",folder,file!["path"].S()));
            That(bytes.Length==file["size"].I()&&Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant()==file["hash"].S(),"Native requirement hash differs");
        }
        That(receipt["packs"]!.AsArray().Single()!["namespace"].S()==ns&&Directory.EnumerateDirectories(Path.Combine(package,"packs")).Count()==1&&
            !exported["compiled"]!.GetValue<bool>()&&!exported["executed"]!.GetValue<bool>(),"Native dependency was copied or export compiled");
        string exportedPack=Path.Combine(package,"packs",ns);
        foreach(string target in new[]{"common","windows","linux"})
        foreach(string file in new[]{"graph.json","task.node.json","complete_a.node.json","complete_b.node.json","continuation.node.json"})
            That(File.ReadAllBytes(Path.Combine(exportedPack,target,file)).AsSpan().SequenceEqual(File.ReadAllBytes(Path.Combine(source+"-offline","flows",target,file))),"Target-owned graph record differs");
        That(File.ReadAllText(Path.Combine(exportedPack,"counter.celem")).Contains("12",StringComparison.Ordinal)&&
            !File.ReadAllText(Path.Combine(exportedPack,"counter.celem")).Contains("99",StringComparison.Ordinal),"Confirmed export value differs");
        Same(store,stored);Same(source+"-offline",original);var packageBefore=Snapshot(package);

        async Task<(string Source,string Store,string Approval)> Consumer(string tag,bool async)
        {
            string root=source+"-"+tag,managed=root+"-store";
            await tools.Emit(root);Native(root);Targets(root);
            Copy(exportedPack,Path.Combine(root,"registered"));
            Append(root,"project.cproj",$"registry {ns} \"registered/pack.cpack\"; dependency {ns} version \"1\"; always {owner};");
            if(async)Write(root,"project.cproj",File.ReadAllText(Path.Combine(root,"project.cproj")).Replace("entry "+Id("Start")+";","entry "+feature+";",StringComparison.Ordinal));
            else
            {
                Append(root,"start-body.celem",$"import {ns}::Layout as Layout (bool) -> int[];");
                Write(root,"start.csbody","Console.WriteLine(\"layout=\"+string.Join(\",\",calls.Layout.Invoke(false))); Console.WriteLine(\"fallback=\"+string.Join(\",\",calls.Layout.Invoke(true))); return 0;");
            }
            var(consumerDigest,_)=await tools.Inspect(root,managed);
            await using(var server=await tools.Server(root,managed,consumerDigest))
            {
                await using var p=await Login(server,"reader");await p.Open(owner);await p.Confirm(owner,"Count",12);
            }
            var state=Snapshot(managed);
            var verified=await tools.Probe("--verify-reusable-native-registration",managed,consumerDigest,package,receiptDigest);
            That(verified["verified"]!.GetValue<bool>()&&!verified["compiled"]!.GetValue<bool>()&&!verified["executed"]!.GetValue<bool>(),"Consumer registration not proved");
            Same(managed,state);
            return(root,managed,consumerDigest);
        }
        var asyncConsumer=await Consumer("async-consumer",true);var asyncBefore=Snapshot(asyncConsumer.Source);
        foreach(string target in OperatingSystem.IsLinux()?new[]{"portable","windows","linux"}:new[]{"portable","windows"})
        {
            string chosen=target=="portable"?"common":target;
            var built=await Build(asyncConsumer.Store,0,asyncConsumer.Approval,target);
            try
            {
                string output=built["stdout"].S();
                That(output.IndexOf(chosen+"-before",StringComparison.Ordinal)>=0&&output.IndexOf(chosen+"-before",StringComparison.Ordinal)<output.IndexOf(chosen+"-after",StringComparison.Ordinal)&&
                    output.Contains("completion-a",StringComparison.Ordinal)&&output.Contains("async-continuation",StringComparison.Ordinal)&&
                    new[]{"common","windows","linux"}.Where(name=>name!=chosen).All(name=>!output.Contains(name+"-before",StringComparison.Ordinal)),
                    "Async target selection/completion differs: "+output);
            }
            finally{DeleteBuild(built,tools.BuildTemp);}
        }
        Same(asyncConsumer.Source,asyncBefore);
        var ui=await Consumer("ui-consumer",false);var uiBefore=Snapshot(ui.Source);
        var run=await Build(ui.Store,0,ui.Approval,"portable");
        try{That(run["stdout"].S().Contains("layout=60,125,60,40,1",StringComparison.Ordinal)&&run["stdout"].S().Contains("fallback=60,165,60,40,0",StringComparison.Ordinal),"Native BaseUI layout differs: "+run["stdout"].S());}
        finally{DeleteBuild(run,tools.BuildTemp);}
        Same(ui.Source,uiBefore);Same(package,packageBefore);Same(source+"-offline",original);

        // A same-version native requirement mutation is never accepted
        // as the original receipt, including a transitive requirement.
        foreach(string folder in new[]{"native-ui","native-runtime"})
        {
            string tampered=source+"-"+folder+"-tampered",tamperedStore=tampered+"-store";Copy(ui.Source,tampered);
            string name=folder=="native-ui"?"AnchorPanel.csbody":"ReadDeclaredLong.csbody";
            Write(tampered,folder+"/"+name,File.ReadAllText(Path.Combine(tampered,folder,name))+"\n// changed native requirement\n");
            var(tamperedDigest,_)=await tools.Inspect(tampered,tamperedStore);
            await using(var server=await tools.Server(tampered,tamperedStore,tamperedDigest)){}
            await tools.Refuse("--verify-reusable-native-registration",tamperedStore,tamperedDigest,package,receiptDigest);
        }
        string bad=source+"-stale-variant";Copy(asyncConsumer.Source,bad);
        var stale=Parse(File.ReadAllText(Path.Combine(bad,"registered/windows/task.node.json")));stale["definitionHash"]=new string('0',64);
        Write(bad,"registered/windows/task.node.json",stale.ToJsonString());
        await tools.Refuse("--inspect-overlay-reconstruction",bad,Path.Combine(bad,"project.cproj"),bad+"-store","--integrated");
        That(!Directory.Exists(bad+"-store"),"Stale inactive target graph admitted");
        pass("data-only vs explicit managed async target source authority, reusable exact BaseUI to RuntimeBase native transitive requirements, owned async common/windows/linux graphs and node records, target fallback/completion and independent consumer native layout execution, stale variant/native bytes refusal, no export compile or original writes");
    }
}
