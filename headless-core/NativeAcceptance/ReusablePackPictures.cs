using System.Security.Cryptography;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusablePackPictures()
    {
        const string pack="Reuse.Pictures",native="Confectory.RenderAuthoring",render=pack+"::Render";
        string root=Path.Combine(tools.Root,"pack-pictures"),store=root+"-store",package=root+"-export";
        string id=Guid.NewGuid().ToString("N");
        byte[] png=PicturePng(255,0,0),other=PicturePng(0,0,255);
        string hash=Convert.ToHexString(SHA256.HashData(png)).ToLowerInvariant();
        string input=root+"-red.png",unrelated=root+"-blue.png";
        HostTools.WriteFixture(input,png);HostTools.WriteFixture(unrelated,other);
        string document=J(new{schemaVersion=1,categories=new[]{new{id="Pictures",baseActions=new[]{new{id="Flip",meaning="Finished images"}}}},@object=new{id="Art",category="Pictures",expression="Completed artwork",picture=new{id,hash}}});
        void Copy(string from,string to)
        {
            foreach(string file in Directory.EnumerateFiles(from,"*",SearchOption.AllDirectories))
            {string dest=Path.Combine(to,Path.GetRelativePath(from,file));Directory.CreateDirectory(Path.GetDirectoryName(dest)!);HostTools.WriteFixture(dest,File.ReadAllBytes(file));}
        }
        async Task Project(string source,string packSource)
        {
            await tools.Emit(source);Copy(Path.Combine(tools.Repo,"packs","render-authoring"),Path.Combine(source,"native-render"));Copy(packSource,Path.Combine(source,"pictures"));
            Append(source,"project.cproj",$"registry {native} \"native-render/pack.cpack\"; dependency {native} version \"0.1.0\"; registry {pack} \"pictures/pack.cpack\"; dependency {pack} version \"1\"; always {render};");
            // Explicit actual native render contract evaluation, separate from export.
            Append(source,"start.celem",$"provide {native}::Resolve with {native}::ResolveBody; provide {native}::Command with {native}::CommandBody;");
            Append(source,"start-body.celem",$"import {native}::Resolve as Resolve (string) -> string;");
            Write(source,"start.csbody",$$"""
                using var catalog=System.Text.Json.JsonDocument.Parse(System.IO.File.ReadAllBytes(System.IO.Path.Combine(AppContext.BaseDirectory,"public-linkage.json")));
                string doc=System.Linq.Enumerable.Single(catalog.RootElement.GetProperty("elements").EnumerateArray(),e=>e.GetProperty("id").GetString()=={{J(render)}}).GetProperty("metadataValues").GetProperty("document").GetProperty("value").GetString()!;
                Console.WriteLine(calls.Resolve.Invoke(doc)); return 0;
                """);
        }
        string packSource=root+"-source";Directory.CreateDirectory(packSource);
        Write(packSource,"pack.cpack",$"pack {pack} version \"1\" {{ dependency {native} version \"0.1.0\"; element Render object \"render.celem\"; element SettingsSchema schema \"schema.celem\"; element Settings object \"settings.celem\"; }}");
        Write(packSource,"render.celem",$"object {render} extends {native}::RenderDefinitionDocument {{ value document = {J(document)}; }}");
        Write(packSource,"schema.celem",$"schema {pack}::SettingsSchema {{ field Count single general int; }}");
        Write(packSource,"settings.celem",$"object {pack}::Settings {{ use schema {pack}::SettingsSchema; data Count=1; }}");
        await Project(root,packSource);
        var original=Snapshot(root);
        string[] scope=["--integrated","--managed-packs="+pack,"--managed-authoring"];
        var(digest,_)=await tools.Inspect(root,store,scope);
        async Task Import(string source,string targetStore,string approval,bool managed,string bytesPath,bool includeOther)
        {
            string config=source+"-home.json";
            Write(Path.GetDirectoryName(config)!,Path.GetFileName(config),J(new{projects=new[]{new{id="pictures",label="Pack pictures",root=source,store=targetStore,projectFile=Path.Combine(source,"project.cproj"),approval,managedPacks=managed?pack:null,managedAuthoring=managed}}}));
            await using var host=await StartHome(config);
            await using var p=await browser.NewPage(host.Url);
            string E(string name)=>"document.querySelector("+J("#"+name)+")";
            const string model="editors.get('pictures')";
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=pictures]')");await p.Wait(model+"?.ready===true");
            await p.Click(E("resource-toggle"));await p.Wait(model+".resources?.revision===0");
            async Task Add(string file,int revision,string? existingId)
            {
                await p.ChooseFile("#resource-file",file);await p.Wait(model+".resourceDraft!==null");
                // Existing native resource import accepts explicit identity.
                // Fixture preserves the pack's reference ID rather than
                // generating a new one; the ordinary resource API does
                // its normal bounds/hash/revision validation and commit.
                if(existingId is not null)await p.Eval(model+".resourceDraft.id="+J(existingId));
                await p.Click(E("resource-import"));await p.Wait(model+".resources.revision==="+revision+"&&"+model+".resourceDraft===null");
            }
            await Add(bytesPath,1,id);
            if(includeOther)await Add(unrelated,2,null);
        }
        await Import(root,store,digest,true,input,true);
        var stored=Snapshot(store);
        await tools.Refuse("--export-reusable-native-pack",store,"0",digest,"-",pack,package);
        await tools.Refuse("--export-reusable-native-pack-resources",store,"0","1",digest,"-",pack,package);
        That(!Directory.Exists(package),"Refused resource export published output");
        var exported=await tools.Probe("--export-reusable-native-pack-resources",store,"0","2",digest,"-",pack,package);
        var receipt=Parse(File.ReadAllText(Path.Combine(package,"reusable-pack.json")));
        var assets=receipt["assets"]!.AsArray();
        That(assets.Count==1&&assets[0]!["id"].S()==id&&assets[0]!["hash"].S()==hash&&assets[0]!["size"].I()==png.Length&&
             receipt["resourceRevision"]!.I()==2&&!exported["compiled"]!.GetValue<bool>()&&!exported["executed"]!.GetValue<bool>(),"Reusable asset receipt mismatch");
        string image=Path.Combine(package,"resources",id+".png");
        That(File.ReadAllBytes(image).AsSpan().SequenceEqual(png)&&Directory.EnumerateFiles(Path.Combine(package,"resources")).Count()==1,"Unrelated resource leaked");
        Same(root,original);Same(store,stored);
        var packageBefore=Snapshot(package);
        string consumer=root+"-consumer",consumerStore=consumer+"-store";
        await Project(consumer,Path.Combine(package,"packs",pack));
        var consumerOriginal=Snapshot(consumer);
        var(consumerApproval,_)=await tools.Inspect(consumer,consumerStore);
        await using(var server=await tools.Server(consumer,consumerStore,consumerApproval)){}
        string receiptDigest=exported["digest"].S();
        var unimported=Snapshot(consumerStore);
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,new string('0',64),"0");
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"1");
        HostTools.WriteFixture(image,other);
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"0");
        HostTools.WriteFixture(image,png);
        Same(consumerStore,unimported);
        var imported=await tools.Probe("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"0");
        That(imported["resources"]!["revision"].I()==1&&imported["resources"]!["imported"].I()==1&&!imported["compiled"]!.GetValue<bool>()&&!imported["executed"]!.GetValue<bool>(),"Exact stable identity import failed");
        var consumerBefore=Snapshot(consumerStore);
        var repeated=await tools.Probe("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"1");
        That(repeated["resources"]!["imported"].I()==0&&repeated["resources"]!["reused"].I()==1,"Identical existing resource was rewritten");
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"0");
        Same(consumerStore,consumerBefore);
        await tools.Refuse("--verify-reusable-native-registration",consumerStore,consumerApproval,package,receiptDigest);
        await tools.Refuse("--verify-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"0");
        var verified=await tools.Probe("--verify-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"1");
        That(verified["verified"]!.GetValue<bool>()&&!verified["compiled"]!.GetValue<bool>()&&!verified["executed"]!.GetValue<bool>(),"Resource registration not proved");
        HostTools.WriteFixture(image,other);
        await tools.Refuse("--verify-reusable-native-registration-resources",consumerStore,consumerApproval,package,receiptDigest,"1");
        HostTools.WriteFixture(image,png);
        Same(consumerStore,consumerBefore);Same(package,packageBefore);
        var run=await Build(consumerStore,0,consumerApproval,"portable");
        try{That(run["stdout"].S().Contains(hash,StringComparison.Ordinal)&&run["stdout"].S().Contains(id,StringComparison.Ordinal),"Native resolved picture reference differs");}
        finally{DeleteBuild(run,tools.BuildTemp);}
        Same(consumer,consumerOriginal);Same(root,original);Same(store,stored);
        pass("exact native RenderAuthoring reusable PNG dependency closure at explicit resource revision, unrelated resource excluded, verified host same-ID import, no-op exact replay, independent consumer registration and native Resolve Build/Run, stale/missing/tampered resource refusal, no export compile or source writes");
    }
}
