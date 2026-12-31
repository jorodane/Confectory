using System.Text;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task PhysicsExperiment()
    {
        string source=Path.Combine(tools.Root,"physics-experiment"),store=source+"-store",config=source+"-home.json";
        string sample=Path.Combine(tools.Repo,"examples","physics-lab","experiment");Directory.CreateDirectory(source);
        foreach(string file in Directory.GetFiles(sample).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody"))
            HostTools.WriteFixture(Path.Combine(source,Path.GetFileName(file)),File.ReadAllBytes(file));
        foreach(string folder in new[]{"physics-2d","runtime-base","frame-control","run-surface"})
        {
            string dest=Path.Combine(source,"packs",folder);Directory.CreateDirectory(dest);
            foreach(string file in Directory.GetFiles(Path.Combine(tools.Repo,"packs",folder)).Where(file=>Path.GetExtension(file) is ".celem" or ".csbody" or ".cpack"))
                HostTools.WriteFixture(Path.Combine(dest,Path.GetFileName(file)),File.ReadAllBytes(file));
        }
        Directory.CreateDirectory(Path.Combine(source,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(source,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        Write(source,"project.cproj",File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal));
        var original=Snapshot(source);var(approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="physics",label="Native physics experiment",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,frameRuntime=true}}}));
        const string model="editors.get('physics')",a="Example.PhysicsExperiment::CaseA",b="Example.PhysicsExperiment::CaseB";
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=physics]').contentWindow.eval("+J(expression)+")";
        string target=OperatingSystem.IsLinux()?"linux":"windows";
        string buildRoot="";
        await using(var host=await StartHome(config))
        await using(var p=await browser.NewPage(host.Url))
        {
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=physics]')");await p.Wait(model+"?.ready===true");
            await p.Fill(E("run-target"),target);
            await p.Eval(Inside(Page.OpenAction(a)));await p.Eval(Inside(Page.OpenAction(b)));
            await p.Wait(Inside(Page.State(a,"Gravity")+"?.saved.value==='-2'&&"+Page.State(b,"Gravity")+"?.saved.value==='-4'"));
            async Task Save(string who,string field,string text,double value,int revision)
            {
                string state=Page.State(who,field);
                long offset=host.Trace is null?0:new FileInfo(host.Trace).Length;
                await p.Fill(Inside(state+".input"),text);await p.Click(Inside(state+".save"));
                await p.Wait(Inside(state+".saved.value==="+J(text)+"&&!"+state+".dirty"));
                await p.Wait(model+".info.revision==="+revision);
                if(host.Trace is { } trace)
                {
                    string s=Encoding.UTF8.GetString(ReadObservedBytes(trace).AsSpan((int)offset));
                    That(!s.Contains("execve(",StringComparison.Ordinal)&&!s.Contains("csc.dll",StringComparison.Ordinal)&&!s.Contains(source+Path.DirectorySeparatorChar,StringComparison.Ordinal)&&
                        !s.Split('\n').Any(line=>line.Contains(".dll",StringComparison.OrdinalIgnoreCase)&&line.Contains(tools.Root+Path.DirectorySeparatorChar,StringComparison.Ordinal)),"Physics field Save accessed compiler or original");
                }
            }
            await Save(a,"Gravity","-3",-3,1);
            async Task<string> Request(bool run,int revision)
            {
                await p.Click(E(run?"run":"build"));await p.Wait(model+".jobs.some(j=>j.state==='awaiting-approval')",120);
                string id=(await p.Eval(model+".jobs.find(j=>j.state==='awaiting-approval').id")).S();var review=await host.Review(id);
                That(review["revision"].I()==revision&&review["frameRuntime"]!.GetValue<bool>()==run&&review["target"].S()==target,"Physics job exact revision/target");
                if((await p.Eval(E("include-resources")+".checked"))!.GetValue<bool>())
                    That(review["resourceRevision"].I()==0&&review["includeResources"]!.GetValue<bool>(),"Explicit resource-bound frame snapshot not approved");
                await host.Command("approve "+id+" "+review["approval"].S());return id;
            }
            string Job(string id)=>model+".jobs.find(j=>j.id==="+J(id)+")";
            async Task<string> Log(string id)=>(await p.Eval("(async()=> (await request('/home/log?job='+encodeURIComponent("+J(id)+"))).output||'')()")).S();
            async Task<JsonNode> Actual(string id,Func<JsonNode,bool> predicate,int seconds=35)
            {
                for(int i=0;i<seconds*5;i++)
                {
                    foreach(string line in (await Log(id)).Split('\n').Where(line=>line.StartsWith("PHYSICS_EXPERIMENT ",StringComparison.Ordinal)))
                    {var row=Parse(line[19..]);if(predicate(row))return row;}
                    await Task.Delay(200);
                }
                throw new InvalidOperationException("Actual physics telemetry missing: "+await Log(id));
            }
            async Task Running(string id)
            {
                await p.Wait("['running','failed','cancelled'].includes("+Job(id)+".state)",180);
                That((await p.Eval(Job(id)+".state")).S()=="running","Physics frame Run failed: "+(await p.Eval(Job(id)+".message")).S());
                await p.Wait(Job(id)+".frame?.connected&&runOutput?.job==="+J(id)+"&&runOutput.surfaceCursor&&"+E("run-surface")+".width===160",60);
                await p.Wait("(()=>{const d="+E("run-surface")+".getContext('2d').getImageData(0,0,160,80).data;let a=false,b=false;for(let i=0;i<d.length;i+=4){if(d[i]===255&&d[i+1]===75&&d[i+2]===62)a=true;if(d[i]===52&&d[i+1]===168&&d[i+2]===255)b=true}return a&&b})()",30);
            }
            string id=await Request(true,1);await Running(id);
            var initial=await Actual(id,row=>row["tick"].I()==0);
            That(initial["worldA"].S()!=initial["worldB"].S()&&initial["gravityA"]!.GetValue<double>()==-3&&initial["gravityB"]!.GetValue<double>()==-4,"Confirmed gravity or independent world differs");
            var moved=await Actual(id,row=>row["tick"].I()>=20&&row["ya"]!.GetValue<double>()!=row["yb"]!.GetValue<double>());
            That(moved["ya"]!.GetValue<double>()>moved["yb"]!.GetValue<double>(),"Different gravity did not affect actual poses");
            async Task Control(string op,string mode)
            {
                string receipt=Job(id)+".frame",before=(await p.Eval(receipt+".frame")).S();int ack=(await p.Eval(receipt+".ack")).I();
                await p.Click(E("frame-"+op));await p.Wait(receipt+".connected&&!"+receipt+".pending&&"+receipt+".ack==="+(ack+1)+"&&"+receipt+".mode==="+J(mode));
                if(op=="step")That(long.Parse((await p.Eval(receipt+".frame")).S())==long.Parse(before)+1,"Not one shared fixed frame");
            }
            await Control("pause","paused");string stopped=(await p.Eval(Job(id)+".frame.frame")).S();
            await Task.Delay(500);That((await p.Eval(Job(id)+".frame.frame")).S()==stopped,"Paused case advanced");
            await Control("step","paused");
            // Save new placement/physics values while the old world is paused.
            await Save(a,"Gravity","-1",-1,2);
            await Save(a,"InitialX","2",2,3);
            That((await p.Eval(Job(id)+".revision===1"))!.GetValue<bool>(),"Editing silently rebound the running world");
            await Control("resume","running");
            var contact=await Actual(id,row=>row["hitA"]?.GetValue<bool>()==true&&row["hitB"]?.GetValue<bool>()==true,60);
            That(contact["gravityA"]!.GetValue<double>()==-3&&contact["gravityB"]!.GetValue<double>()==-4,"Old confirmed runtime changed during Save");
            await p.Click(E("stop"));await p.Wait(Job(id)+".state==='cancelled'",120);
            await p.Click(E("include-resources"));
            id=await Request(true,3);await Running(id);initial=await Actual(id,row=>row["tick"].I()==0);
            That(initial["gravityA"]!.GetValue<double>()==-1&&initial["xA"]!.GetValue<double>()==2&&initial["gravityB"]!.GetValue<double>()==-4&&initial["xB"]!.GetValue<double>()==3,"New confirmed scene did not reconstruct or affected other case");
            await p.Click(E("stop"));await p.Wait(Job(id)+".state==='cancelled'",120);
            string build=await Request(false,3);await p.Wait(Job(build)+".state==='completed'",180);
            buildRoot=await host.Artifact(build);
        }
        var receipt=Parse(File.ReadAllText(Path.Combine(buildRoot,"reconstruction-receipt.json")));
        That(!receipt["executed"]!.GetValue<bool>()&&receipt["report"]!["includedPacks"]!.AsArray().Any(row=>row.S()=="Confectory.Physics2D"),"Actual native Physics pack not built");
        string? prior=Environment.GetEnvironmentVariable("CONFECTORY_PHYSICS_EXPERIMENT_VERIFY");
        try
        {
            Environment.SetEnvironmentVariable("CONFECTORY_PHYSICS_EXPERIMENT_VERIFY","1");
            var run=await tools.Command(tools.Dotnet,[Path.Combine(receipt["report"]!["output"].S(),"Confectory.App.dll")],useTemp:true);
            That(run.Code==0&&run.Out.Contains("Physics experiment independent worlds and fixed contact PASS",StringComparison.Ordinal)&&run.Out.Contains("Physics experiment cleanup complete",StringComparison.Ordinal),"Finite physics execution/owner cleanup failed: "+run.Err);
        }
        finally{Environment.SetEnvironmentVariable("CONFECTORY_PHYSICS_EXPERIMENT_VERIFY",prior);}
        That(Frames(store).Count==3,"Physics Run wrote project revision");Same(source,original);
        pass("Actual optional native Physics2D project scene/typed gravity and placement Save, independently owned A/B worlds and real RunSurface pixels/contact, shared fixed Pause/Step/Resume, separate confirmed running revision and new Run, finite native owner cleanup");
    }
}
