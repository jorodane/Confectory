using static Check;

sealed partial class Scenarios
{
    public async Task RuntimeInventory()
    {
        string source=Path.Combine(tools.Root,"inventory-lab"),store=source+"-store",config=source+"-home.json";
        string sample=Path.Combine(tools.Repo,"examples","inventory-lab");Directory.CreateDirectory(source);
        foreach(string file in Directory.GetFiles(sample).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(file)),File.ReadAllBytes(file));
        foreach(string folder in new[]{"inventory","harvest","recipe"})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
        }
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../targets/dotnet/","target/",StringComparison.Ordinal));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="inventory",label="Optional inventory example",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval}}}));
        const string model="editors.get('inventory')",plant="Example.InventoryLab::Plant",formula="Example.InventoryLab::Formula";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=inventory]').contentWindow.eval("+J(expression)+")";
        string instance="";
        async Task Run(int revision,int harvest,int output,bool change)
        {
            await using var host=await StartHome(config);await using var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=inventory]')");await p.Wait(model+"?.ready===true");
            await p.Fill(E("run-target"),"portable");
            await p.Eval(Inside(Page.OpenAction(plant)));await p.Eval(Inside(Page.OpenAction(formula)));
            await p.Wait(Inside(Page.State(plant,"Amount")+"?.saved.value===" +(change?3:harvest)+"&&"+Page.State(formula,"Amount")+"?.saved.value===2"));
            if(change)
            {
                var state=Page.State(plant,"Amount");
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                await p.Fill(Inside(state+".input"),harvest.ToString(System.Globalization.CultureInfo.InvariantCulture));await p.Click(Inside(state+".save"));
                await p.Wait(Inside(state+".saved.value==="+harvest+"&&!"+state+".dirty"));await p.Wait(model+".info.revision==="+revision);
                if(host.Trace is { } trace)
                {
                    string text=System.Text.Encoding.UTF8.GetString(ReadObservedBytes(trace).AsSpan((int)offset));
                    That(!text.Contains("execve(",StringComparison.Ordinal)&&!text.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal),"Ordinary inventory configuration Save accessed runtime or source");
                }
            }
            await p.Click(E("run"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(id);That(review["revision"].I()==revision,"Exact inventory configuration revision expected");
            await host.Command("approve "+id+" "+review["approval"].S());
            string job=model+".jobs.find(j=>j.id==="+J(id)+")";
            await p.Wait("['completed','failed','cancelled'].includes("+job+".state)",180);
            That((await p.Eval(job+".state")).S()=="completed","Native inventory run failed: "+(await p.Eval(job+".message")).S());
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(id),"reconstruction-receipt.json")));
            var report=receipt["report"]!;var included=report["includedPacks"]!.AsArray().Select(row=>row.S()).ToArray();
            That(new[]{"Confectory.Inventory","Confectory.Harvest","Confectory.Recipe"}.All(included.Contains),"Actual optional native pack closure differs");
            var row=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("INVENTORY_LAB ",StringComparison.Ordinal))[14..]);
            That(row["harvest"].I()==harvest&&row["output"].I()==output&&row["fruit"].I()==2*harvest-2&&row["jam"].I()==output&&row["revision"].I()==3&&row["independent"].I()==0&&row["instance"].S()!=instance,"Native state, independent instances or confirmed inputs differ");
            instance=row["instance"].S();
        }
        await Run(0,3,2,false);await Run(1,5,2,true);await Run(1,5,2,false);
        Same(source,original);That(Frames(store).Count==1,"Runtime state leaked to authoring journal");
        pass("Optional native Inventory/Harvest/Recipe packs: actual approved Build/Run, atomic insufficient-stock refusal, regrow, isolated inventories, exact new confirmed configuration and restart; runtime state never saved to project");
    }
}
