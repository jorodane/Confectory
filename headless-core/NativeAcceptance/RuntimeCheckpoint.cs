using System.Text;
using static Check;

sealed partial class Scenarios
{
    public async Task RuntimeCheckpoint()
    {
        string source=Path.Combine(tools.Root,"runtime-checkpoint-lab"),store=source+"-store",config=source+"-home.json",storage=source+"-runtime-data";
        string sample=Path.Combine(tools.Repo,"examples","runtime-checkpoint-lab");Directory.CreateDirectory(source);Directory.CreateDirectory(storage);
        foreach(string file in Directory.GetFiles(sample).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(file)),File.ReadAllBytes(file));
        foreach(string folder in new[]{"runtime-checkpoint","stage","runtime-base","realtime-update","project-execution","file-stream"})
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
        object Catalog(string checkpointRoot)=>new{projects=new[]{new{id="checkpoint",label="Optional runtime checkpoint",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,runtimeCheckpointRoot=checkpointRoot}}};
        File.WriteAllText(config,J(Catalog(source)));
        var refused=await tools.Command(tools.Dotnet,[tools.Dll,"--local-project-home",config,"8765"],timeout:10,useTemp:true);
        That(refused.Code!=0&&refused.Err.Contains("Runtime checkpoint storage must be disjoint",StringComparison.Ordinal),"Source-overlapping checkpoint root was not refused by the actual policy");
        File.WriteAllText(config,J(Catalog(storage)));
        const string model="editors.get('checkpoint')",configuration="Example.RuntimeCheckpointLab::Configuration";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=checkpoint]').contentWindow.eval("+J(expression)+")";
        string filePath=Path.Combine(storage,"slot-stage-a.json"),otherPath=Path.Combine(storage,"slot-stage-b.json"),owner="",identity="";
        byte[]? independentBytes=null;
        async Task Test(long revision,int increment,long prior,int generation,bool edit,bool invalid=false,bool replaceRoot=false)
        {
            await using var host=await StartHome(config);await using var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=checkpoint]')");await p.Wait(model+"?.ready===true");
            await p.Fill(E("run-target"),"portable");
            await p.Eval(Inside(Page.OpenAction(configuration)));string field=Page.State(configuration,"Increment");
            await p.Wait(Inside(field+"?.saved.value==="+(edit?3:increment)));
            if(edit)
            {
                byte[] before=File.ReadAllBytes(filePath);
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                await p.Fill(Inside(field+".input"),increment.ToString(System.Globalization.CultureInfo.InvariantCulture));await p.Click(Inside(field+".save"));
                await p.Wait(Inside(field+".saved.value==="+increment+"&&!"+field+".dirty"));await p.Wait(model+".info.revision==="+revision);
                That(File.ReadAllBytes(filePath).AsSpan().SequenceEqual(before)&&File.ReadAllBytes(otherPath).AsSpan().SequenceEqual(independentBytes!),"Editor Save mutated runtime checkpoint");
                if(host.Trace is { } trace)
                {
                    string observed=Encoding.UTF8.GetString(ReadObservedBytes(trace).AsSpan((int)offset));
                    That(!observed.Contains(storage+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&!observed.Contains("execve(",StringComparison.Ordinal)&&!observed.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal),"Ordinary editor Save accessed runtime or original");
                }
            }
            async Task<string> Request(bool execute)
            {
                await p.Click(E(execute?"run":"build"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
                var review=await host.Review(id);
                That(review["revision"].I()==revision,"Checkpoint job revision differs");
                if(execute)
                {
                    string scope=review["checkpointScope"].S();That(scope.Length==64&&review["checkpointBinding"].S().Length==64&&(identity==""||scope==identity),"Explicit stable runtime storage identity differs");
                    identity=scope;
                }
                else That(review["checkpointScope"] is null,"Ordinary Build was granted runtime storage");
                if(execute&&replaceRoot)
                {
                    Directory.Move(storage,storage+"-moved");Directory.CreateDirectory(storage);
                }
                await host.Command("approve "+id+" "+review["approval"].S());return id;
            }
            string Job(string id)=>model+".jobs.find(j=>j.id==="+J(id)+")";
            if(generation==1)
            {
                string build=await Request(false);await p.Wait("['completed','failed','cancelled'].includes("+Job(build)+".state)",180);
                That((await p.Eval(Job(build)+".state")).S()=="completed","Native checkpoint Build failed: "+host.FailureReason(build));
                That(!Directory.EnumerateFileSystemEntries(storage).Any(),"Build initialized runtime data");
            }
            byte[]? priorBytes=File.Exists(filePath)?File.ReadAllBytes(filePath):null;
            string run=await Request(true);await p.Wait("['completed','failed','cancelled'].includes("+Job(run)+".state)",180);
            if(replaceRoot)
            {
                try{That((await p.Eval(Job(run)+".state")).S()=="failed"&&
                    host.FailureReason(run).Contains("directory identity changed",StringComparison.Ordinal)&&
                    !Directory.EnumerateFileSystemEntries(storage).Any(),"Replacement directory was granted approved runtime access");}
                finally{Directory.Delete(storage);Directory.Move(storage+"-moved",storage);}
                That(File.ReadAllBytes(filePath).AsSpan().SequenceEqual(priorBytes!)&&File.ReadAllBytes(otherPath).AsSpan().SequenceEqual(independentBytes!),"Original runtime data changed");
                return;
            }
            if(invalid)
            {
                That((await p.Eval(Job(run)+".state")).S()=="failed"&&File.ReadAllBytes(filePath).AsSpan().SequenceEqual(priorBytes!)&&File.ReadAllBytes(otherPath).AsSpan().SequenceEqual(independentBytes!),"Corrupt or foreign checkpoint overwritten");
                return;
            }
            That((await p.Eval(Job(run)+".state")).S()=="completed","Native checkpoint run failed: "+host.FailureReason(run));
            var receipt=Parse(File.ReadAllText(Path.Combine(await host.Artifact(run),"reconstruction-receipt.json")));
            var report=receipt["report"]!;
            That(report["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.RuntimeCheckpoint")&&report["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.Stage"),"Actual optional pack closure missing");
            var row=Parse(receipt["stdout"].S().Split('\n').Single(line=>line.StartsWith("RUNTIME_CHECKPOINT ",StringComparison.Ordinal))["RUNTIME_CHECKPOINT ".Length..]);
            var saved=Parse(File.ReadAllText(filePath));
            That(row["prior"]!.GetValue<long>()==prior&&row["saved"]!.GetValue<long>()==prior+increment&&row["increment"].I()==increment&&row["generation"].I()==generation&&
                row["owner"].S()!=owner&&row["independent"].I()==6&&row["closed"]!.GetValue<bool>()&&
                saved["project"].S()==identity&&saved["generation"].I()==generation&&saved["payload"]!["value"]!.GetValue<long>()==prior+increment&&
                row["hash"].S()==Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(filePath))).ToLowerInvariant(),"Exact runtime checkpoint, independent Stage or process differs");
            owner=row["owner"].S();
            byte[] otherBytes=File.ReadAllBytes(otherPath);var other=Parse(Encoding.UTF8.GetString(otherBytes));
            That(other["generation"].I()==1&&other["payload"]!["value"].I()==6&&(independentBytes is null||otherBytes.AsSpan().SequenceEqual(independentBytes)),"Independent runtime slot not preserved");
            independentBytes=otherBytes;
        }
        await Test(0,3,0,1,false);await Test(1,4,3,2,true);await Test(1,4,7,3,false);
        await Test(1,4,11,4,false,replaceRoot:true);
        var valid=File.ReadAllBytes(filePath);var foreign=Parse(Encoding.UTF8.GetString(valid));foreign["project"]=new string('0',64);
        HostTools.WriteFixtureText(filePath,foreign.ToJsonString());
        await Test(1,4,11,4,false,invalid:true);
        HostTools.WriteFixture(filePath,valid);
        Same(source,original);That(Frames(store).Count==1,"Independent runtime checkpoint mutated project authoring journal");
        pass("Optional native RuntimeCheckpoint and Stage: explicit host-disjoint runtime root, actual native stage transitions/epoch fencing and fresh owners, exact single-slot CAS and contract check, actual persistence across Home restarts with changed confirmed settings, Build and ordinary Save independent, foreign data refusal");
    }
}
