using static Check;

sealed partial class Scenarios
{
    public async Task RuntimeMultiplay()
    {
        string source=Path.Combine(tools.Root,"multiplay-lab"),store=source+"-store",config=source+"-home.json";
        string sample=Path.Combine(tools.Repo,"examples","multiplay-lab");Directory.CreateDirectory(source);
        foreach(string file in Directory.GetFiles(sample).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(file)),File.ReadAllBytes(file));
        string dest=Path.Combine(source,"packs","multiplay");Directory.CreateDirectory(dest);
        foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs","multiplay")).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
            HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../targets/dotnet/","target/",StringComparison.Ordinal));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="multiplay",label="Optional local MultiPlay",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string model="editors.get('multiplay')",room="Example.MultiPlayLab::Room";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=multiplay]').contentWindow.eval("+J(expression)+")";
        string previous="";
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url))
        {
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=multiplay]')");await p.Wait(model+"?.ready===true");
            await p.Fill(E("run-target"),"portable");
            await p.Eval(Inside(Page.OpenAction(room)));string field=Page.State(room,"StepSize");
            await p.Wait(Inside(field+"?.saved.value===2"));
            async Task Run(int revision,int step)
            {
                await p.Click(E("run"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);That(review["revision"].I()==revision,"Exact current room revision required");
                await host.Command("approve "+id+" "+review["approval"].S());
                string job=model+".jobs.find(j=>j.id==="+J(id)+")";
                await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
                That((await p.Eval(job+".state")).S()=="completed","Local MultiPlay runtime failed: "+host.FailureReason(id));
                var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(id),"reconstruction-receipt.json")));
                That(receipt["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.MultiPlay"),"Native MultiPlay closure absent");
                var row=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("MULTIPLAY_LAB ",StringComparison.Ordinal))[14..]);
                That(row["step"].I()==step&&row["a"].I()==step&&row["b"].I()==0&&row["rejoined"]!.GetValue<bool>()&&row["closed"]!.GetValue<bool>()&&row["room"].S()!=previous,"Actual room lifecycle differs");
                previous=row["room"].S();
            }
            await Run(0,2);
            await p.Fill(Inside(field+".input"),"3");await p.Click(Inside(field+".save"));
            await p.Wait(Inside(field+".saved.value===3&&!"+field+".dirty"));await p.Wait(model+".info.revision===1");
            await Run(1,3);
        }
        Same(source,original);That(Frames(store).Count==1,"Runtime room state leaked to authoring journal");
        pass("Optional MultiPlay existing loopback TCP transport: two actual client sessions in one native process, independent inputs/shared authoritative room, disconnect/rejoin/new room, confirmed editor settings independent of runtime state");
    }
}
