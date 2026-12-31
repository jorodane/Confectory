using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertySchemaMigration()
    {
        const string graph="Integrated.Property::EvaluateBody",owner="Integrated.Property::Monster",other="Integrated.Property::Other",schema="Integrated.Property::Vitals",
            main="Integrated.Property::MainBody",binding="$property-binding:read:target",insert="$property-insert:write:consume",consumer="$property-consumer:consume:snapshot";
        string source=Path.Combine(tools.Root,"native-property-schema-migration"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-fixture");
        // A distinct captured project with a positively closed authored
        // source profile, unlike the original opaque runtime fixture.
        Write(source,"main.csbody","return 0;");
        Append(source,"project.cproj",$"always {owner}; always {other};");
        var consume=Parse(File.ReadAllText(Path.Combine(source,"consume.node.json")));
        consume["source"]="return snapshot;";Write(source,"consume.node.json",consume.ToJsonString());
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        int revision,removedRevision;
        async Task Rename(Page page,string from,string to)
        {
            await FormMode(page,owner,"rename","Vitals");
            await page.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')",from);
            await page.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"1\"]')",to);
            await page.Button(owner,"object:new");await FormReady(page,owner);
        }
        async Task FieldLife(Page page,string mode,string field)
        {
            await FormMode(page,owner,mode,"Vitals");
            await page.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')",field);
            await page.Button(owner,"object:new");await FormReady(page,owner);
        }
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");await using var r=await Login(server,"reader");
            await p.Open(owner);await p.Open(graph);await q.Open(graph);await r.Open(graph);await Monitor(p);await Monitor(q);
            string originalGraph=(await p.Eval("JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)")).S();
            var graphRevision=(await p.Eval(Page.State(graph,"$graph")+".saved.graphRevision")).I();
            await FormMode(p,owner,"field","Vitals");await Define(p,owner,0,"bonus","int","44");
            await q.Input(graph,binding,J(new{input="alternate"}));
            try{await Rebut(p,q,owner,"object:new",graph,binding,store);}
            catch(TimeoutException error){throw new InvalidOperationException("Property schema proposal: "+(await p.Eval(Page.State(owner,"object:new")+".state.textContent")).S(),error);}
            await q.Open(owner);
            await q.Close(graph);
            int before=Frames(store).Count;
            int submitted=(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I();
            await p.Button(owner,"object:new");await q.Wait("document.querySelector('#closed-drafts').textContent.includes('반박')");
            await q.Click("[...document.querySelectorAll('#closed-drafts button')].find(b=>b.textContent==='반박')");await p.Wait(Pending(owner,"object:new"));
            That(Frames(store).Count==before&&(await p.Eval("recorded.filter(r=>r.path==='/api/submit').length")).I()==submitted,"Closed graph draft not protected");
            await q.Open(graph);That((await q.Eval(Page.State(graph,binding)+".input.value")).S()==J(new{input="alternate"}),"Closed graph draft lost");
            await q.Button(graph,binding,"초안 취소");
            await p.Button(owner,"object:new");await FormReady(p,owner);
            await p.Confirm(owner,"bonus",44);await q.Open(other);await q.Confirm(other,"bonus",44);
            await q.Wait(Page.State(graph,"$graph")+".saved.graphRevision>"+graphRevision);
            That((await q.Eval("JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)==="+J(originalGraph)))!.GetValue<bool>(),"Existing graph changed for additive native contract");
            string bonusChoice="[..."+Page.State(graph,insert)+".input.options].some(o=>o.value.startsWith('{')&&JSON.parse(o.value).field==='bonus')";
            await q.Wait(bonusChoice);
            That(Frames(store).Count==1,"Property schema/consumer/graph contract not one confirmed frame");
            await p.Save(owner,"health","1001",1001);
            await Rename(p,"health","vitality");
            await p.Confirm(owner,"vitality",1001);await q.Confirm(other,"vitality",777);
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.filter(n=>n.kind.startsWith('property')).every(n=>n.field==='vitality')");
            string currentGraph=(await q.Eval("JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)")).S();
            var beforeGraph=Parse(originalGraph);var afterGraph=Parse(currentGraph);
            That(J(beforeGraph["edges"])==J(afterGraph["edges"])&&
                afterGraph["nodes"]!.AsArray().Where(n=>n!["kind"].S().StartsWith("property",StringComparison.Ordinal))
                    .All(n=>beforeGraph["nodes"]!.AsArray().Single(old=>old!["id"].S()==n!["id"].S())!["fieldContractHash"].S()!=n!["fieldContractHash"].S()),"Native field rename lost edge or failed to rebind hash");
            // Rebind the lexical definition to the new descriptor. Only
            // active uses block schema migration, never mere availability.
            async Task Sequence(string op,string first,string last,string destination){
                string value=await RelocationChoice(q,graph,op,first,last,destination);
                await q.Save(graph,"$cell-relocate",value,value);
            }
            await Sequence("extract","read","consume","Local_1");
            await Sequence("invoke","Local_1","consume","exit:done");
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.filter(n=>n.kind==='property').length>=2");
            await Sequence("undo","","","");
            await Sequence("undo","","","");
            await q.Wait("JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)==="+J(currentGraph));
            Console.WriteLine("REGION renamed property contract reused and exact original route restored");
            int schemaVersion=(await p.Eval("windows.get("+J(owner)+").schemas.get('Vitals').version")).I();
            await ProposeRefusal(p,owner,"schema:remove:Vitals:vitality",schemaVersion,409,"property_contract_migration_required");
            await q.Save(other,"bonus","45",45);
            await FieldLife(p,"remove","bonus");await q.Wait("!"+Page.State(other,"bonus"));
            removedRevision=Frames(store).Count;
            await TargetOnly(p);
            await q.Wait("notices.some(n=>n.kind==='proposal')");
            That((await q.Eval("notices.filter(n=>n.kind==='proposal').every(n=>Object.keys(n).every(k=>['kind','proposal','id','field','version','participant','vote','affected'].includes(k))&&(n.affected??[]).every(a=>Object.keys(a).sort().join(',')==='field,id,version'))"))!.GetValue<bool>(),"Peer property migration notice leaked values");
            Same(source,original);
            if(server.Trace is { } trace)
            {
                var warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Ordinary property contract Save accessed source/compiler/project DLL");
            }
        }
        Directory.Move(source,source+"-offline");
        var removed=await Build(store,removedRevision,digest,"portable");
        try{That(Element(removed,owner)["typedData"]!["bonus"] is null&&Element(removed,owner)["typedData"]!["vitality"]!["scalar"].I()==1001,"Native removed revision differs");}
        finally{DeleteBuild(removed,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(owner);await q.Open(other);await q.Open(graph);
            await FieldLife(p,"restore","bonus");await p.Confirm(owner,"bonus",44);await q.Confirm(other,"bonus",45);
            await Rename(p,"vitality","health");await p.Confirm(owner,"health",1001);
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.filter(n=>n.kind.startsWith('property')).every(n=>n.field==='health')");
            await Rename(p,"health","vitality");await p.Confirm(owner,"vitality",1001);await q.Confirm(other,"vitality",777);
            revision=Frames(store).Count;
        }
        var receipt=await Build(store,revision,digest,"portable");
        string contract;
        try
        {
            string root=receipt["output"].S();
            That(Element(receipt,owner)["typedData"]!["bonus"]!["scalar"].I()==44&&Element(receipt,other)["typedData"]!["bonus"]!["scalar"].I()==45,"Native schema/consumer values differ");
            That(File.ReadAllText(Path.Combine(root,"consume.node.json"))==File.ReadAllText(Path.Combine(source+"-offline","consume.node.json")),"Unchanged authored node was rewritten");
            var built=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(built.Code==0,"Native property descriptor harness failed");
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            var described=await tools.Command(tools.Dotnet,[legacy,"describe-property-contract",Path.Combine(root,"project.cproj"),owner],useTemp:true);
            That(described.Code==0,"Native descriptor read failed "+described.Err);
            contract=described.Out.Trim();
            That(Parse(contract)["fields"]!.AsArray().Any(row=>row!["id"].S()==schema+"/field:bonus"),"Native property descriptor lacks added field");
        }
        finally{DeleteBuild(receipt,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(graph);await q.Open(graph);await p.Open(owner);await p.Confirm(owner,"bonus",44);await Monitor(p);
            await p.Wait(Page.State(graph,insert)+"?.input.options.length>1");
            string spec=(await p.Eval("[..."+Page.State(graph,insert)+".input.options].map(o=>o.value).find(v=>v.startsWith('{')&&JSON.parse(v).kind==='property'&&JSON.parse(v).field==='bonus'&&JSON.parse(v).arguments.target.input==='target')"))!.S();
            string node=Parse(spec)["id"].S();
            await p.Save(graph,insert,spec,spec);await q.Confirm(graph,insert,spec);
            string argument=J(new{node});
            await p.Wait(Page.State(graph,consumer)+"?.input.options.length>1");
            await p.Save(graph,consumer,argument,argument);await q.Confirm(graph,consumer,argument);
            // Revalidate the current, changed native graph while retaining
            // all previous route revisions and the selected insertion byte
            // record. An unrelated field rename may not erase that receipt.
            string shape="JSON.stringify("+Page.State(graph,"$graph")+".saved.graph)";
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='consume').arguments.snapshot.node==="+J(node));
            string exact=(await q.Eval(shape)).S();
            string graphRevision=Page.State(graph,"$graph")+".saved.graphRevision";
            var beforeRebind=(await q.Eval(graphRevision)).I();
            await FormMode(p,owner,"field","Vitals");await Define(p,owner,0,"spare","bool","true");
            await p.Button(owner,"object:new");await FormReady(p,owner);await p.Confirm(owner,"spare",true);
            foreach(var page in new[]{p,q})await page.Wait(graphRevision+">"+beforeRebind+"&&"+shape+"==="+J(exact));
            await p.Confirm(graph,insert,spec);await p.Confirm(graph,consumer,argument);
            beforeRebind=(await q.Eval(graphRevision)).I();
            await Rename(p,"vitality","health");await p.Confirm(owner,"health",1001);
            foreach(var page in new[]{p,q})await page.Wait(graphRevision+">"+beforeRebind+"&&"+Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='read').field==='health'");
            beforeRebind=(await q.Eval(graphRevision)).I();
            await Rename(p,"health","vitality");await p.Confirm(owner,"vitality",1001);
            foreach(var page in new[]{p,q})await page.Wait(graphRevision+">"+beforeRebind+"&&"+shape+"==="+J(exact));
            var addVersion=(await p.Eval("windows.get("+J(owner)+").schemas.get('Vitals').version")).I();
            await ProposeRefusal(p,owner,"schema:remove:Vitals:bonus",addVersion,409,"property_contract_migration_required");
            // Retired insertion receipts still refer to their exact field.
            try{await p.Save(graph,consumer,J(new{node="read"}),J(new{node="read"}));}
            catch(TimeoutException error){throw new InvalidOperationException("Rebound consumer: "+(await p.Eval("JSON.stringify({state:"+Page.State(graph,consumer)+".state.textContent,choices:[..."+Page.State(graph,consumer)+".input.options].map(o=>o.value),recorded:recorded.slice(-4)})")).S(),error);}
            await p.Save(graph,insert,"$unconnected","$unconnected");
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.every(n=>n.id!=="+J(node)+")");
            await ProposeRefusal(p,owner,"schema:remove:Vitals:bonus",addVersion,409,"property_contract_migration_required");
            await FieldLife(p,"remove","spare");await p.Wait("!"+Page.State(owner,"spare"));
            await p.Save(graph,insert,spec,spec);await p.Save(graph,consumer,argument,argument);
            await q.Wait(shape+"==="+J(exact));
            // Explicitly authored runtime fixture using the actual rebuilt
            // descriptor. This edit is separate from schema migration.
            await p.Open(main);
            string vitalityHash=Parse(contract)["fields"]!.AsArray().Single(row=>row!["name"].S()=="vitality")!["hash"].S();
            string body=$"object instance=calls.Create.Invoke({J(contract)},new[]{{{J(schema+"/field:vitality")},{J(schema+"/field:bonus")}}},new object[]{{10,44}}); Console.WriteLine(\"bonus=\"+calls.Evaluate.Invoke(instance,instance,true,30)); Console.WriteLine(\"vitality=\"+calls.Read.Invoke(instance,{J(owner)},{J(schema+"/field:vitality")},{J(vitalityHash)})); return 0;";
            await p.Save(main,"body:common",body,body);
        }
        var executed=await Build(store,Frames(store).Count,digest,"portable");
        try{That(executed["stdout"].S().Contains("bonus=44",StringComparison.Ordinal)&&executed["stdout"].S().Contains("vitality=20",StringComparison.Ordinal),"Actual rebuilt graph did not read added runtime field: "+executed["stdout"].S());}
        finally{DeleteBuild(executed,tools.BuildTemp);}
        Same(source+"-offline",original);
        string nestedSource=Path.Combine(tools.Root,"native-property-schema-nested"),nestedStore=nestedSource+"-store";
        await tools.Emit(nestedSource,"--emit-overlay-native-property-nested-fixture");
        Write(nestedSource,"main.csbody","return 0;");
        Append(nestedSource,"project.cproj",$"always {owner}; always {other};");
        var nestedConsume=Parse(File.ReadAllText(Path.Combine(nestedSource,"consume.node.json")));nestedConsume["source"]="return snapshot;";
        Write(nestedSource,"consume.node.json",nestedConsume.ToJsonString());
        var nestedOriginal=Snapshot(nestedSource);var(nestedDigest,_)=await tools.Inspect(nestedSource,nestedStore);
        await using(var server=await tools.Server(nestedSource,nestedStore,nestedDigest))
        {
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(owner);await q.Open(graph);
            await Rename(p,"health","vitality");
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes[0].graph.nodes.filter(n=>n.kind.startsWith('property')).every(n=>n.field==='vitality')");
        }
        var nestedReceipt=await Build(nestedStore,Frames(nestedStore).Count,nestedDigest,"portable");
        string nestedContract;
        try
        {
            string root=nestedReceipt["output"].S();
            That(Element(nestedReceipt,owner)["typedData"]!["vitality"]!["scalar"].I()==999,"Nested property schema value differs");
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            var described=await tools.Command(tools.Dotnet,[legacy,"describe-property-contract",Path.Combine(root,"project.cproj"),owner],useTemp:true);
            That(described.Code==0,"Nested native descriptor read failed");nestedContract=described.Out.Trim();
        }
        finally{DeleteBuild(nestedReceipt,tools.BuildTemp);}
        Directory.Move(nestedSource,nestedSource+"-offline");
        await using(var server=await tools.Server(nestedSource,nestedStore,nestedDigest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(graph);await p.Open(main);
            await p.Wait(Page.State(graph,"$graph")+".saved.graph.nodes[0].graph.nodes.filter(n=>n.kind.startsWith('property')).every(n=>n.field==='vitality')");
            string hash=Parse(nestedContract)["fields"]!.AsArray().Single(row=>row!["name"].S()=="vitality")!["hash"].S();
            string body=$"object instance=calls.Create.Invoke({J(nestedContract)},new[]{{{J(schema+"/field:vitality")}}},new object[]{{10}}); Console.WriteLine(\"nested=\"+calls.Evaluate.Invoke(instance,instance,true,30)); Console.WriteLine(\"vitality=\"+calls.Read.Invoke(instance,{J(owner)},{J(schema+"/field:vitality")},{J(hash)})); return 0;";
            await p.Save(main,"body:common",body,body);
        }
        var nestedRun=await Build(nestedStore,Frames(nestedStore).Count,nestedDigest,"portable");
        try{That(nestedRun["stdout"].S().Contains("nested=10",StringComparison.Ordinal)&&nestedRun["stdout"].S().Contains("vitality=20",StringComparison.Ordinal),"Nested native property migration runtime differs");}
        finally{DeleteBuild(nestedRun,tools.BuildTemp);}
        Same(nestedSource+"-offline",nestedOriginal);
        pass("native property schema add/rename/remove/restore and exact used-field contract migration with target-only graph consent, exact current native descriptor, unchanged authored records, new property insertion and actual runtime read, source-offline replay, revalidated current topology with retained selection/archive and exact restore, nested native property rename and actual execution, zero ordinary source/compiler");
    }
}
