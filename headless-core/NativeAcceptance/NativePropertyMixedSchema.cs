using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task NativePropertyMixedSchema()
    {
        const string n="Integrated.Values::",owner=n+"Monster",other=n+"Other",schema=n+"Vitals",
            graph=n+"EvaluateBody",main=n+"MainBody";
        string source=Path.Combine(tools.Root,"native-property-mixed-schema"),store=source+"-store";
        await tools.Emit(source,"--emit-overlay-native-property-value-migration-fixture");
        var original=Snapshot(source);var(digest,_)=await tools.Inspect(source,store);
        async Task Rename(Page page,string from,string to)
        {
            await FormMode(page,owner,"rename","Vitals");
            await page.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')",from);
            await page.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"1\"]')",to);
            await page.Button(owner,"object:new");await FormReady(page,owner);
        }
        async Task<string> Describe(JsonNode receipt)
        {
            string root=receipt["output"].S();
            var built=await tools.Command(tools.Dotnet,["build","headless-core/LegacyDemo","-c","Release","--nologo"],useTemp:true);
            That(built.Code==0,"Native descriptor test helper failed");
            string legacy=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(tools.Dll)!,"../../../../LegacyDemo/bin/Release/net10.0/LegacyDemo.dll"));
            var described=await tools.Command(tools.Dotnet,[legacy,"describe-property-contract",Path.Combine(root,"project.cproj"),owner],useTemp:true);
            That(described.Code==0,"Native mixed descriptor failed: "+described.Err);
            return described.Out.Trim();
        }
        string priorContract;
        await using(var server=await tools.Server(source,store,digest,trace:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);
            await p.Confirm(owner,"$path:detail/n",Datum(true,"5"));
        }
        var prior=await Build(store,Frames(store).Count,digest,"portable");
        try{priorContract=await Describe(prior);}
        finally{DeleteBuild(prior,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true,trace:true))
        {
            long offset=server.Trace is null?0:new FileInfo(server.Trace).Length;
            await using var p=await Login(server,"writerA");await using var q=await Login(server,"writerB");
            await p.Open(owner);await q.Open(graph);await q.Open(other);
            await p.Save(owner,"$path:detail/n","123",Datum(true,"123"));
            await p.Confirm(owner,"$path:detail/n",Datum(true,"123"));
            await p.Save(owner,"$data:samples","[88,89]",Datum(true,"[88,89]"));
            await p.Save(owner,"mood","done","done");
            await q.Save(other,"$path:detail/n","321",Datum(true,"321"));
            await Rename(p,"health","vitality");await p.Confirm(owner,"vitality",999);await q.Confirm(other,"vitality",777);
            await q.Wait(Page.State(graph,"$graph")+".saved.graph.nodes.find(n=>n.id==='read_health').field==='vitality'");
            await FormMode(p,owner,"field","Vitals");await Define(p,owner,0,"bonus","int","44");
            await p.Button(owner,"object:new");await FormReady(p,owner);await p.Confirm(owner,"bonus",44);
            await q.Confirm(other,"bonus",44);
            await q.Save(other,"bonus","45",45);
            await FormMode(p,owner,"remove","Vitals");await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')","bonus");
            await p.Button(owner,"object:new");await FormReady(p,owner);await q.Wait("!"+Page.State(other,"bonus"));
            await FormMode(p,owner,"restore","Vitals");await p.Fill(Page.Field(owner,"object:new")+".querySelector('[data-field-name=\"0\"]')","bonus");
            await p.Button(owner,"object:new");await FormReady(p,owner);await q.Confirm(other,"bonus",45);
            await q.Confirm(other,"$path:detail/n",Datum(true,"321"));
            await p.Confirm(owner,"$path:detail/n",Datum(true,"123"));await p.Confirm(owner,"mood","done");
            // Nominal layout/member identity and compound dependency
            // shape cannot be changed by this primitive lifecycle.
            var version=(await p.Eval("windows.get("+J(owner)+").schemas.get('Vitals').version")).I();
            await ProposeRefusal(p,owner,"schema:remove:Vitals:detail",version,409,"property_contract_migration_required");
            Same(source,original);
            if(server.Trace is { } trace)
            {
                string warm=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
                That(!warm.Contains("execve(",StringComparison.Ordinal)&&!warm.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                    !warm.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),
                    "Mixed schema ordinary Save accessed source/compiler/project DLL");
            }
        }
        Directory.Move(source,source+"-offline");
        var revised=await Build(store,Frames(store).Count,digest,"portable");string descriptor;
        try
        {
            descriptor=await Describe(revised);
            var before=Parse(priorContract)["fields"]!.AsArray().ToDictionary(row=>row!["name"].S());
            var after=Parse(descriptor)["fields"]!.AsArray().ToDictionary(row=>row!["name"].S());
            foreach(string name in new[]{"samples","detail","details","mood"})
                That(JsonNode.DeepEquals(before[name],after[name]),"Unchanged native nominal contract changed: "+name);
            That(after["vitality"]!["id"].S()==schema+"/field:vitality"&&after.ContainsKey("bonus"),"Mixed schema native migration missing");
            That(Parse(descriptor)["dependencies"]!.AsArray().Any(row=>row.S()==n+"InfoBase"),"Inherited compound dependency omitted");
        }
        finally{DeleteBuild(revised,tools.BuildTemp);}
        await using(var server=await tools.Server(source,store,digest,resume:true))
        {
            await using var p=await Login(server,"writerA");await p.Open(owner);await p.Open(other);await p.Open(graph);await p.Open(main);
            await p.Confirm(other,"bonus",45);await p.Confirm(other,"$path:detail/n",Datum(true,"321"));
            await p.Confirm(owner,"$path:detail/n",Datum(true,"123"));await p.Confirm(owner,"mood","done");await p.Confirm(owner,"vitality",999);
            var fields=Parse(descriptor)["fields"]!.AsArray().ToDictionary(row=>row!["name"].S());
            string type=fields["detail"]!["clrType"].S(),kind=fields["mood"]!["clrType"].S();
            string member=fields["mood"]!["nativeEnum"]!["members"]!.AsArray().Single(row=>row!["id"].S()=="done")!["clrMember"].S();
            string F(string name)=>J(fields[name]!["id"].S());
            string H(string name)=>J(fields[name]!["hash"].S());
            // The existing target's authored Main is replaced only after
            // the migration. All CLR type names come from the native contract.
            string body=$$"""
                object x=calls.Create.Invoke({{J(descriptor)}},new[]{ {{F("vitality")}},{{F("samples")}},{{F("detail")}},{{F("details")}},{{F("mood")}} },new object[]{10,new int[]{1},new {{type}}{n=3},new {{type}}[]{new {{type}}{n=4} },{{kind}}.{{member}} });
                Console.WriteLine("result="+calls.Evaluate.Invoke(x,new int[]{12},new {{type}}{n=7},new {{type}}[]{new {{type}}{n=11} },default));
                Console.WriteLine("detail="+(({{type}})calls.Read.Invoke(x,{{J(owner)}},{{F("detail")}},{{H("detail")}})).n);
                Console.WriteLine("kind="+(int)({{kind}})calls.Read.Invoke(x,{{J(owner)}},{{F("mood")}},{{H("mood")}}));
                return 0;
                """;
            await p.Save(main,"body:common",body,body);
        }
        var run=await Build(store,Frames(store).Count,digest,"portable");
        try{That(run["stdout"].S().Contains("result=10",StringComparison.Ordinal)&&run["stdout"].S().Contains("detail=7",StringComparison.Ordinal)&&run["stdout"].S().Contains("kind=23",StringComparison.Ordinal),"Mixed native runtime result: "+run["stdout"].S());}
        finally{DeleteBuild(run,tools.BuildTemp);}
        Same(source+"-offline",original);
        pass("mixed native property schema primitive lifecycle preserves inherited distinct Information struct, arrays and Kind enum contracts, independent typed data, grouped field remove/restore and restart, exact native descriptor, actual Build/Run and zero ordinary source/compiler");
    }
}
