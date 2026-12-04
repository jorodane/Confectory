using System.Text;
using static Check;

sealed partial class Scenarios
{
    async Task<string> StageFixture(string source,bool interactive=false)
    {
        await LegacyFixture(source,closed:true);
        var packs=new[]{("stage","Confectory.Stage"),("runtime-base","Confectory.RuntimeBase"),("realtime-update","Confectory.RealTimeUpdate"),
            ("project-execution","Confectory.ProjectExecution"),("file-stream","Confectory.FileStream")};
        foreach(var (folder,ns) in packs)
        {
            var destination=Path.Combine(source,"runtime",folder);Directory.CreateDirectory(destination);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)))
                HostTools.WriteFixture(Path.Combine(destination,Path.GetFileName(file)),File.ReadAllBytes(file));
            Append(source,"project.cproj",$"registry {ns} \"runtime/{folder}/pack.cpack\"; dependency {ns} version \"0.1.0\";");
        }
        string definition=W("StageDefinition");
        Append(source,"project.cproj",$"""
            element StageDefinition stage "stage.celem"; always {definition};
            """);
        // The original StageLab explicitly selects these providers in its
        // consumer scope. Reuse that native declaration mapping; no new
        // fallback or artificial default provider in the runtime core.
        var providers=File.ReadAllLines(Path.Combine(tools.Repo,"examples","stage-lab","Main.celem"))
            .Where(line=>packs.Any(pack=>line.StartsWith("provide "+pack.Item2+"::",StringComparison.Ordinal)&&line.Contains(" with "+pack.Item2+"::",StringComparison.Ordinal)));
        Write(source,"main.celem","function "+W("Main")+" () -> int { provide "+W("Main")+" with "+W("MainBody")+";\n"+string.Join("\n",providers)+"\n}");
        Write(source,"stage.celem",$"stage {definition} {{ description \"Approved native composition metadata\"; contain object {Settings}; }}");
        Write(source,"main-body.celem",$$"""
            implementation {{W("MainBody")}} for {{W("Main")}} () -> int {
            import Confectory.Stage::Create as Create (string,string) -> string;
            import Confectory.Stage::Enter as Enter (string) -> bool;
            import Confectory.Stage::Epoch as Epoch (string) -> long;
            import Confectory.Stage::Write as Write (string,long,long) -> bool;
            import Confectory.Stage::Read as Read (string) -> long[];
            import Confectory.Stage::Stop as Stop (string) -> string;
            import Confectory.Stage::Close as Close (string) -> string;
            import Confectory.Stage::Snapshot as Snapshot (string) -> string;
            body common "main.csbody";
            }
            """);
        Write(source,"main.csbody","""
            using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
            int count=-1;
            foreach(var row in catalog.RootElement.GetProperty("elements").EnumerateArray())
                if(row.GetProperty("id").GetString()=="Sample.Warehouse::Settings")count=row.GetProperty("typedData").GetProperty("Count").GetProperty("scalar").GetInt32();
            void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
            string a="",b="";
            try {
              a=calls.Create.Invoke("Sample.Warehouse::StageDefinition",System.Text.Json.JsonSerializer.Serialize(new{initialValue=count,returnPolicy="preserve"}));
              b=calls.Create.Invoke("independent","{\"initialValue\":5,\"returnPolicy\":\"preserve\"}");
              Check(a!=b&&calls.Enter.Invoke(a)&&calls.Enter.Invoke(b),"independent stage creation");
              long old=calls.Epoch.Invoke(a),other=calls.Epoch.Invoke(b);
              Check(calls.Read.Invoke(a)[0]==count&&calls.Read.Invoke(b)[0]==5,"confirmed instance inputs");
              Check(calls.Write.Invoke(a,old,count+1)&&calls.Read.Invoke(b)[0]==5,"independent model");
              _=calls.Stop.Invoke(a);
              Check(!calls.Write.Invoke(a,old,99)&&calls.Write.Invoke(b,other,6),"stop and stale epoch");
              Check(calls.Enter.Invoke(a)&&calls.Epoch.Invoke(a)!=old&&calls.Read.Invoke(a)[0]==count+1,"preserved return");
              _=calls.Close.Invoke(a);
              Check(calls.Epoch.Invoke(a)==0&&!calls.Write.Invoke(a,old,99)&&calls.Read.Invoke(b)[0]==6,"close isolation");
              Console.WriteLine("stage-confirmed="+count+"; kept="+(count+1)+"; independent="+calls.Read.Invoke(b)[0]);
            } finally { if(a!="")_=calls.Close.Invoke(a);if(b!="")_=calls.Close.Invoke(b); }
            return 0;
            """);
        if(interactive)
        {
            Write(source,"main-body.celem","implementation "+W("MainBody")+" for "+W("Main")+" () -> int {\n"+
                StageInteractiveAdapter.ImportStatements()+"\nbody common \"main.csbody\";\n}");
            Write(source,"main.csbody",StageInteractiveAdapter.Source);
        }
        return definition;
    }
    public async Task StageLifecycle()
    {
        string source=Path.Combine(tools.Root,"stage-native"),store=source+"-store",config=source+"-home.json";
        string definition=await StageFixture(source);
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="stage",label="Native stage",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        string Inside(string expression)=>"document.querySelector('iframe[data-project=stage]').contentWindow.eval("+J(expression)+")";
        await using var p=await browser.NewPage("about:blank");await using var host=await StartHome(config);
        await p.Navigate(host.Url);await p.Wait("typeof document.querySelector('#home-connect')?.onclick==='function'");
        await p.Fill("document.querySelector('#home-token')",host.Token);await p.Click("document.querySelector('#home-connect')");
        await p.Wait("!document.querySelector('#catalog').hidden");await p.Click("document.querySelector('#project-list [data-open-project=stage]')");
        await p.Wait("editors.get('stage')?.ready===true");
        await p.Eval(Inside("openObject("+J(definition)+")"));await p.Wait(Inside("windows.has("+J(definition)+")"));
        That((await p.Eval(Inside("catalogEntries.get("+J(definition)+").kind==='stage'&&!catalogEntries.get("+J(definition)+").canWrite")))!.GetValue<bool>(),"Native stage read-only catalog not admitted");
        await p.Eval(Inside("openObject("+J(Settings)+")"));await p.Wait(Inside("windows.has("+J(Settings)+")"));
        long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
        await p.Fill(Inside(Page.State(Settings,"Count")+".input"),"17");
        await p.Click(Inside(Page.State(Settings,"Count")+".save"));
        await p.Wait(Inside(Page.State(Settings,"Count")+".saved.value===17&&!"+Page.State(Settings,"Count")+".dirty"));
        await p.Wait("editors.get(selected).info.revision===1");
        if(host.Trace is { } trace)
        {
            string text=Encoding.UTF8.GetString(File.ReadAllBytes(trace).AsSpan((int)offset));
            That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains("csc.dll",StringComparison.Ordinal)&&!text.Contains(source+"/",StringComparison.Ordinal)&&!text.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+"/",StringComparison.Ordinal)),"Ordinary stage data edit compiled or reread source");
        }
        await p.Click("document.querySelector('#run')");
        await p.Wait("editors.get(selected).jobs.some(job=>job.state==='awaiting-approval')");
        string id=(await p.Eval("editors.get(selected).jobs.find(job=>job.state==='awaiting-approval').id")).S();
        var review=await host.Review(id);That(review["revision"].I()==1&&host.Results==0,"Native Stage ran before exact host approval");
        await host.Command("approve "+id+" "+review["approval"].S());
        await p.Wait("editors.get(selected).jobs.some(job=>job.id==="+J(id)+"&&['completed','failed','cancelled'].includes(job.state))",120);
        var final=(await p.Eval("editors.get(selected).jobs.find(job=>job.id==="+J(id)+")"))!;
        That(final["state"].S()=="completed","Native Stage explicit run failed: "+final["message"].S());
        await p.Wait("jobLogs.get("+J(id)+")?.includes('stage-confirmed=17; kept=18; independent=6')");
        var artifact=await host.Artifact(id);That(File.ReadAllText(Path.Combine(artifact,"project.cproj")).Contains("element StageDefinition stage",StringComparison.Ordinal),"Native stage registration lost");
        Same(source,original);That(Frames(store).Count==1,"Stage execution modified confirmed editor journal");
        pass("native Stage declaration read-only admission and actual unchanged Stage/RuntimeBase pack lifecycle, two independent instances, stale epoch/Stop/preserved return/Close, confirmed data and explicit host-approved Build/Run");
    }
}
