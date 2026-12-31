using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    async Task AndroidBundle(string first,string firstPin)
    {
        string source=Path.Combine(tools.Root,"second-android"),store=source+"-store",config=source+"-home.json",output=source+"-exports";
        // Reuse the approved target pack only. This second application has
        // its own namespace, contract graph and entry.
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(output);
        string target=Path.Combine(source,"target");
        Directory.CreateDirectory(target);
        foreach(string path in Directory.GetFiles(Path.Combine(tools.Root,"android-source","target")))
            HostTools.WriteFixtureText(Path.Combine(target,Path.GetFileName(path)),File.ReadAllText(path));
        Write(source,"project.cproj","""
            project Second.App version "1" {
              standalone true; entry Second.App::Begin;
              registry Confectory.Build.DotNet "target/pack.cpack"; dependency Confectory.Build.DotNet version "0.1.0";
              target portable Confectory.Build.DotNet::Portable;
              target android Confectory.Build.DotNet::Portable;
              element Begin function "start.celem"; element BeginBody implementation "start-body.celem";
              element Bonus function "bonus.celem"; element BonusBody implementation "bonus-body.celem";
            }
            """);
        Write(source,"start.celem","function Second.App::Begin () -> int { provide Second.App::Begin with Second.App::BeginBody; }");
        Write(source,"start-body.celem","""implementation Second.App::BeginBody for Second.App::Begin () -> int { import Second.App::Bonus as Bonus () -> int; body common "start.csbody"; }""");
        Write(source,"start.csbody","return 0;");
        Write(source,"bonus.celem","function Second.App::Bonus () -> int { provide Second.App::Bonus with Second.App::BonusBody; }");
        Write(source,"bonus-body.celem","""implementation Second.App::BonusBody for Second.App::Bonus () -> int { body common "bonus.csbody"; body android "bonus-android.csbody"; }""");
        Write(source,"bonus.csbody","return -1;");
        Write(source,"bonus-android.csbody","return 93;");
        AndroidResourceFixture(source,"Second.App");
        var original=Snapshot(source);
        var (approval,_)=await tools.Inspect(source,store);
        File.WriteAllText(config,J(new{projects=new[]{new{id="second",label="Second",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,runtimeExportRoot=output}}}));
        const string model="editors.get('second')",body="Second.App::BeginBody";
        string Inside(string expression)=>"document.querySelector('iframe[data-project=second]').contentWindow.eval("+J(expression)+")";
        string field=Page.State(body,"body:common"),second,pin;
        await using(var host=await StartHome(config))
        {
            await using var p=await browser.NewPage(host.Url);
            await p.Fill("document.querySelector('#home-token')",host.Token);
            await p.Click("document.querySelector('#home-connect')");
            await p.Wait("!document.querySelector('#catalog').hidden");
            await p.Click("document.querySelector('[data-open-project=second]')");
            await p.Wait(model+"?.ready===true");
            await p.Fill("document.querySelector('#run-target')","android");
            await p.Eval(Inside(Page.OpenAction(body)));
            await p.Wait(Inside(field+"?.saved"));
            for(int revision=1;revision<=2;revision++)
            {
                string code=AndroidRead(false)+"Console.WriteLine(\"second-r"+revision+"=\" + calls.Bonus.Invoke()); return 0;";
                await p.Fill(Inside(field+".input"),code);
                await p.Click(Inside(field+".save"));
                await p.Wait(Inside(field+".saved.value==="+J(code)));
                await p.Wait(model+".info.revision==="+revision);
            }
            await p.Fill(Inside(field+".input"),"return 12345;");
            await AndroidAssetDraft(p,"second","Second.App",false);
            await p.Click("document.querySelector('#runtime-export')");
            await p.Wait(model+".jobs.some(j=>j.kind==='export'&&j.state==='awaiting-approval')",120);
            string job=(await p.Eval(model+".jobs.find(j=>j.kind==='export').id")).S();
            var review=await host.Review(job);
            That(review["revision"].I()==3&&review["resourceRevision"].I()==3&&review["target"].S()=="android","Second approval scope differs");
            await host.Command("approve "+job+" "+review["approval"].S());
            await p.Wait(model+".jobs.some(j=>j.id==="+J(job)+"&&['completed','failed'].includes(j.state))",180);
            That((await p.Eval(model+".jobs.find(j=>j.id==="+J(job)+").state")).S()=="completed","Second Android export failed");
            var artifact=await host.Result(job);
            second=artifact["artifact"].S();pin=artifact["digest"].S();
            That((await p.Eval(Inside(field+".dirty&&"+field+".input.value==='return 12345;'")))!.GetValue<bool>()&&Frames(store).Count==3,"Bundle changed source/draft");
        }
        Same(source,original);AndroidAssetPackage(second,false);
        string exporter=Path.Combine(tools.Repo,"targets","android-export","bin","Release","net10.0","Confectory.AndroidExport.dll");
        string destination=Path.Combine(tools.Root,"bundled-android");
        var a=Snapshot(first);var b=Snapshot(second);
        async Task Bundle(string other,string approvalPin,bool accept)
        {
            var result=await tools.Command(tools.Dotnet,[exporter,"--bundle",destination,first,firstPin,other,approvalPin]);
            That(accept ? result.Code==0 : result.Code!=0&&!Directory.Exists(destination),
                "Unexpected bundle decision "+result.Err);
        }
        await Bundle(first,firstPin,false);
        await Bundle(second,firstPin,false);
        string changed=Path.Combine(tools.Root,"modified-copy");
        foreach(var name in b.Keys)
        {
            string path=Path.Combine(changed,name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.Copy(Path.Combine(second,name),path);
        }
        string asset=Path.Combine("ProjectData","assets",AndroidImage);
        File.Copy(Path.Combine(first,asset),Path.Combine(changed,asset),true);
        await Bundle(changed,pin,false);
        File.Copy(Path.Combine(second,asset),Path.Combine(changed,asset),true);
        File.AppendAllText(Path.Combine(changed,"Generated","Bindings.cs"),"// changed");
        await Bundle(changed,pin,false);
        await Bundle(second,pin,true);
        var entries=Parse(File.ReadAllText(Path.Combine(destination,"bundle-projects.json"))).AsArray();
        That(entries.Count==2&&entries[0]!["entry"].S()=="Integrated.App::Start"&&entries[0]!["revision"].I()==2&&entries[0]!["resourceRevision"].I()==2&&entries[0]!["digest"].S()==firstPin&&
            entries[1]!["entry"].S()=="Second.App::Begin"&&entries[1]!["revision"].I()==3&&entries[1]!["resourceRevision"].I()==3&&entries[1]!["digest"].S()==pin,"Bundled entry identity differs");

        AndroidAssetPackage(Path.Combine(destination,"Projects","P0"),true);
        AndroidAssetPackage(Path.Combine(destination,"Projects","P1"),false);
        // Compile the same generated static dispatch and ProjectReferences with a desktop-only
        // test driver. It cannot select a file, type or method supplied by its caller.
        string driver=Path.Combine(tools.Root,"bundle-test");Directory.CreateDirectory(driver);
        Write(driver,"NuGet.Config","<configuration><packageSources><clear /></packageSources></configuration>");
        Write(driver,"Driver.csproj","""
            <Project Sdk="Microsoft.NET.Sdk">
             <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
             <ItemGroup>
              <Compile Include="../bundled-android/Catalog.cs" />
              <ProjectReference Include="../bundled-android/Projects/P0/P0.csproj" />
              <ProjectReference Include="../bundled-android/Projects/P1/P1.csproj" />
             </ItemGroup>
            </Project>
            """);
        Write(driver,"Program.cs","""
            using Confectory.Android;
            int slot=int.Parse(args[0]);
            if(slot<0){try{BundledProjects.Run(slot);}catch(ArgumentOutOfRangeException){return 0;}return 1;}
            var item=BundledProjects.Get(slot);
            if(BundledProjects.Run(slot)!=0)return 2;
            using var stream=System.Reflection.Assembly.GetEntryAssembly()!.GetManifestResourceStream("public-linkage.json")!;
            var data=System.Text.Json.Nodes.JsonNode.Parse(stream)!;
            if(data["project"]!.ToString()!=item.Id||data["entry"]!.ToString()!=item.Entry)return 3;
            Console.WriteLine(item.Entry+"@"+item.Revision);
            return 0;
            """);
        var build=await tools.Command(tools.Dotnet,["build",Path.Combine(driver,"Driver.csproj"),"-c","Release","--disable-build-servers","--configfile",Path.Combine(driver,"NuGet.Config")]);
        That(build.Code==0,build.Out+build.Err);
        string isolated=Path.Combine(tools.Root,"relocated");
        Directory.Move(Path.Combine(driver,"bin","Release","net10.0"),isolated);
        Same(first,a);Same(second,b);Same(source,original);
        foreach(var path in new[]{source,store,Path.Combine(tools.Root,"android-source"),Path.Combine(tools.Root,"android-source-store"),first,second,destination,
            Path.Combine(tools.Root,"inputs-android"),Path.Combine(tools.Root,"inputs-second")})Directory.Move(path,path+"-offline");
        foreach(int index in new[]{0,1,-1,0})
        {
            var run=await tools.Command(tools.Dotnet,[Path.Combine(isolated,"Driver.dll"),index.ToString()]);
            string expected=index switch {0=>"asset="+AndroidImage+" "+AndroidHash(true)+"\nandroid-confirmed=77\nIntegrated.App::Start@2",1=>"asset="+AndroidImage+" "+AndroidHash(false)+"\nsecond-r2=93\nSecond.App::Begin@3",_=>""};
            That(run.Code==0&&run.Out.ReplaceLineEndings("\n").Trim()==expected,"ProjectPack dispatch differs "+run.Out+run.Err);
        }
        Same(first+"-offline",a);Same(second+"-offline",b);Same(source+"-offline",original);
        pass("Two Home-approved Android exports, revisions 2/3, exact linked images with same ID and different bytes, offline A/B/A typed reads and cross-hash refusal, static ProjectPack entries and metadata, wrong pin/duplicate/tamper/unknown slot refused, real managed dispatch without device execution");
    }
}
