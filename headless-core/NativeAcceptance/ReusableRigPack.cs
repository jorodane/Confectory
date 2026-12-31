using System.Security.Cryptography;
using System.Text.Json.Nodes;
using static Check;

sealed partial class Scenarios
{
    public async Task ReusableRigPack()
    {
        const string pictures="Reuse.Pictures",motion="Reuse.Motion",
            render=pictures+"::Render",rig=motion+"::Rig",renderNative="Confectory.RenderAuthoring",rigNative="Confectory.RigMotion";
        string root=Path.Combine(tools.Root,"reusable-rig"),producer=root+"-producer",producerStore=producer+"-store",
            sample=Path.Combine(tools.Repo,"examples","rig-lab","picture-runtime"),packRoot=root+"-packs",package=root+"-export";
        Directory.CreateDirectory(root);
        byte[] red=PicturePng(255,0,0),blue=PicturePng(0,0,255,3),green=PicturePng(0,255,0,6);
        string redId=Guid.NewGuid().ToString("N"),blueId=Guid.NewGuid().ToString("N");
        string Hash(byte[] data)=>Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();
        string redHash=Hash(red),blueHash=Hash(blue);
        string Red=Path.Combine(root,"red.png"),Blue=Path.Combine(root,"blue.png"),Green=Path.Combine(root,"unrelated.png");
        HostTools.WriteFixture(Red,red);HostTools.WriteFixture(Blue,blue);HostTools.WriteFixture(Green,green);
        string Doc(string file)
        {
            string source=File.ReadAllText(Path.Combine(sample,file)),key="value document = ";
            string literal=source[(source.IndexOf(key,StringComparison.Ordinal)+key.Length)..].Trim();
            return Parse(literal[..literal.LastIndexOf(';')].Trim()).S();
        }
        string rigDoc=Doc("Rig.celem");var model=Parse(rigDoc);
        var renderDoc=Parse(Doc("Render.celem"));
        var poses=model["actions"]!.AsArray().Single(action=>action!["id"].S()=="Open")!["keyPoses"]!.AsArray();
        var frames=new JsonArray();
        for(int i=0;i<poses.Count;i++)frames.Add(new JsonObject{["id"]="frame"+i,["keyPose"]=poses[i]!["id"].S(),
            ["picture"]=new JsonObject{["id"]=i%2==0?redId:blueId,["hash"]=i%2==0?redHash:blueHash}});
        That(poses.Count>=2,"Native sample has no alternate KeyPose");
        renderDoc["object"]!["pictureTracks"]=new JsonArray(new JsonObject{["action"]="Open",["mode"]="poses",["frames"]=frames});
        Directory.CreateDirectory(Path.Combine(packRoot,"motion"));Directory.CreateDirectory(Path.Combine(packRoot,"pictures"));
        Write(packRoot,"motion/pack.cpack",$"pack {motion} version \"1\" {{ dependency {rigNative} version \"0.1.0\"; element Rig object \"rig.celem\"; }}");
        Write(packRoot,"motion/rig.celem",$"object {rig} extends {rigNative}::RigDocument {{ value document = {J(rigDoc)}; }}");
        Write(packRoot,"pictures/pack.cpack",$"pack {pictures} version \"1\" {{ dependency {renderNative} version \"0.1.0\"; dependency {motion} version \"1\"; element Render object \"render.celem\"; element SettingsSchema schema \"schema.celem\"; element Settings object \"settings.celem\"; }}");
        Write(packRoot,"pictures/render.celem",$"object {render} extends {renderNative}::RenderDefinitionDocument {{ value document = {J(renderDoc.ToJsonString())}; }}");
        Write(packRoot,"pictures/schema.celem",$"schema {pictures}::SettingsSchema {{ field Count single general int; }}");
        Write(packRoot,"pictures/settings.celem",$"object {pictures}::Settings {{ use schema {pictures}::SettingsSchema; data Count=1; }}");
        void Copy(string from,string to,bool native=false)
        {
            foreach(string file in Directory.EnumerateFiles(from,"*",SearchOption.AllDirectories))
            {
                if(native&&Path.GetExtension(file) is not (".celem" or ".csbody" or ".cpack"))continue;
                string path=Path.Combine(to,Path.GetRelativePath(from,file));Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                HostTools.WriteFixture(path,File.ReadAllBytes(file));
            }
        }
        string registration=$"registry {motion} \"reused/motion/pack.cpack\"; dependency {motion} version \"1\"; registry {pictures} \"reused/pictures/pack.cpack\"; dependency {pictures} version \"1\"; always {rig}; always {render};";
        await tools.Emit(producer);
        foreach(var folder in new[]{"rig-motion","render-authoring"})Copy(Path.Combine(tools.Repo,"packs",folder),Path.Combine(producer,"packs",folder),true);
        Copy(packRoot,Path.Combine(producer,"reused"));
        Append(producer,"project.cproj",$"registry {rigNative} \"packs/rig-motion/pack.cpack\"; dependency {rigNative} version \"0.1.0\"; registry {renderNative} \"packs/render-authoring/pack.cpack\"; dependency {renderNative} version \"0.1.0\"; "+registration);
        var producerOriginal=Snapshot(producer);
        var(approval,_)=await tools.Inspect(producer,producerStore,["--integrated","--managed-packs="+pictures,"--managed-authoring"]);
        string Config(string source,string store,string approval,bool managed=false,bool runtime=false)
        {
            string path=store+"-home.json";
            HostTools.WriteFixtureText(path,J(new{projects=new[]{new{id="pack",label="Reusable native rig",root=source,store,projectFile=Path.Combine(source,"project.cproj"),approval,
                managedPacks=managed?pictures:null,managedAuthoring=managed,frameRuntime=runtime}}}));
            return path;
        }
        string E(string id)=>"document.querySelector("+J("#"+id)+")";
        const string state="editors.get('pack')";
        async Task<Page> Open(HomeHost host)
        {
            var p=await browser.NewPage(host.Url);
            await p.Fill(E("home-token"),host.Token);await p.Click(E("home-connect"));await p.Wait("!"+E("catalog")+".hidden");
            await p.Click("document.querySelector('#project-list [data-open-project=pack]')");await p.Wait(state+"?.ready===true");
            return p;
        }
        async Task Resources(Page p,int revision)
        {
            if(!(await p.Eval("!!"+state+".resourceOpen"))!.GetValue<bool>())await p.Click(E("resource-toggle"));
            await p.Wait(state+".resources?.revision==="+revision);
        }
        async Task<int> Direct(Page p,object request,string path="/home/resources/layout")
            =>(await p.Eval("(async()=> (await fetch("+J(path)+",{method:'POST',headers:{Authorization:'Bearer '+homeToken,'Content-Type':'application/json'},body:"+J(J(request))+"})).status)()")).I();
        async Task Add(Page p,string path,string? id,int revision)
        {
            await p.ChooseFile("#resource-file",path);await p.Wait(state+".resourceDraft!==null");
            if(id is not null)await p.Eval(state+".resourceDraft.id="+J(id));
            await p.Click(E("resource-import"));await p.Wait(state+".resources.revision==="+revision+"&&"+state+".resourceDraft===null");
        }
        await using(var host=await StartHome(Config(producer,producerStore,approval,managed:true)))
        await using(var p=await Open(host))
        {
            await Resources(p,0);await Add(p,Red,redId,1);await Add(p,Blue,blueId,2);await Add(p,Green,null,3);
        }
        var producerBefore=Snapshot(producerStore);
        var exported=await tools.Probe("--export-reusable-native-pack-resources",producerStore,"0","3",approval,"-",pictures,package);
        string digest=exported["digest"].S();var receipt=Parse(File.ReadAllText(Path.Combine(package,"reusable-pack.json")));
        That(receipt["packs"]!.AsArray().Select(row=>row!["namespace"].S()).ToHashSet().SetEquals([motion,pictures])&&
            receipt["requiredNative"]!.AsArray().Select(row=>row!["namespace"].S()).ToHashSet().SetEquals([rigNative,renderNative])&&
            receipt["assets"]!.AsArray().Select(row=>row!["id"].S()).ToHashSet().SetEquals([redId,blueId]),"Exact Rig/render dependency closure differs");
        string redCopy=Path.Combine(package,"resources",redId+".png"),blueCopy=Path.Combine(package,"resources",blueId+".png");
        That(File.ReadAllBytes(redCopy).AsSpan().SequenceEqual(red)&&File.ReadAllBytes(blueCopy).AsSpan().SequenceEqual(blue),"Exported picture bytes differ");
        var packageBefore=Snapshot(package);
        string consumer=root+"-consumer",consumerStore=consumer+"-store";
        Directory.CreateDirectory(consumer);
        foreach(string path in Directory.GetFiles(sample).Where(path=>Path.GetExtension(path) is ".celem" or ".csbody"))
        {
            if(Path.GetFileName(path) is "Render.celem" or "Rig.celem")continue;
            string text=File.ReadAllText(path).Replace("Example.RigAsset::Render",render,StringComparison.Ordinal).Replace("Example.RigAsset::Rig",rig,StringComparison.Ordinal);
            Write(consumer,Path.GetFileName(path),text);
        }
        foreach(string folder in new[]{"rig-motion","render-authoring","frame-control","run-surface","web-ui","runtime-base"})
            Copy(Path.Combine(tools.Repo,"packs",folder),Path.Combine(consumer,"packs",folder),true);
        Directory.CreateDirectory(Path.Combine(consumer,"target"));
        foreach(string file in new[]{"pack.cpack","portable.celem","linux.celem"})
            HostTools.WriteFixture(Path.Combine(consumer,"target",file),File.ReadAllBytes(Path.Combine(tools.Repo,"targets","dotnet",file)));
        string manifest=File.ReadAllText(Path.Combine(sample,"project.cpack")).Replace("../../../packs/","packs/",StringComparison.Ordinal)
            .Replace("../../../targets/dotnet/","target/",StringComparison.Ordinal)
            .Replace("element Rig object \"Rig.celem\"; element Render object \"Render.celem\";","",StringComparison.Ordinal)
            .Replace("always Example.RigAsset::Rig; always Example.RigAsset::Render;","",StringComparison.Ordinal);
        Write(consumer,"project.cproj",manifest);
        Copy(Path.Combine(package,"packs",motion),Path.Combine(consumer,"reused","motion"));
        Copy(Path.Combine(package,"packs",pictures),Path.Combine(consumer,"reused","pictures"));
        Append(consumer,"project.cproj",registration);
        var consumerOriginal=Snapshot(consumer);
        var(consumerApproval,_)=await tools.Inspect(consumer,consumerStore);
        string config=Config(consumer,consumerStore,consumerApproval,runtime:true);
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await Resources(p,0);
            await p.Click(E("resource-close"));await p.Fill(E("run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            // Missing asset dependencies prevent even approval of a runnable snapshot.
            await p.Click(E("run"));
            await p.Wait(state+".jobs.some(j=>j.state==='failed')",120);
            That(!(await p.Eval(state+".jobs.some(j=>j.state==='awaiting-approval'||j.state==='running')"))!.GetValue<bool>(),"Missing resources allowed runtime approval");
        }
        var before=Snapshot(consumerStore);
        HostTools.WriteFixture(blueCopy,green);
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,digest,"0");
        HostTools.WriteFixture(blueCopy,blue);Same(consumerStore,before);
        var imported=await tools.Probe("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,digest,"0");
        That(imported["resources"]!["revision"].I()==1&&imported["resources"]!["imported"].I()==2&&Frames(consumerStore).Count==0,"Two resources not atomically imported");
        var reused=await tools.Probe("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,digest,"1");
        That(reused["resources"]!["imported"].I()==0&&reused["resources"]!["reused"].I()==2,"Exact resource replay wrote a new revision");
        var verified=await tools.Probe("--verify-reusable-native-registration-resources",consumerStore,consumerApproval,package,digest,"1");
        That(verified["verified"]!.GetValue<bool>(),"Registered native Rig pack bytes not verified");
        var importedBefore=Snapshot(consumerStore);
        await tools.Refuse("--import-reusable-native-registration-resources",consumerStore,consumerApproval,package,digest,"0");
        Same(consumerStore,importedBefore);
        await using(var host=await StartHome(config))
        await using(var p=await Open(host))
        {
            await Resources(p,1);
            That((await p.Eval(state+".resources.items.map(item=>item.id).sort().join(',')")).S()==string.Join(",",new[]{redId,blueId}.Order(StringComparer.Ordinal)),"Reopen did not preserve asset IDs");
            That(await Direct(p,new{id="pack",revision=1,command=Guid.NewGuid().ToString("N"),operation="remove",resource=redId})==409,"Registered picture dependency was deletable");
            await p.Click(E("resource-close"));await p.Fill(E("run-target"),OperatingSystem.IsLinux()?"linux":"windows");
            await p.Click(E("run"));await p.Wait(state+".jobs.some(j=>j.state==='awaiting-approval')",120);
            string job=(await p.Eval(state+".jobs.find(j=>j.state==='awaiting-approval').id")).S();
            var review=await host.Review(job);
            That(review["revision"].I()==0&&review["resourceRevision"].I()==1&&review["resourceDigest"].S().Length==64,"Run missing detached resource closure");
            await host.Command("approve "+job+" "+review["approval"].S());
            string j=state+".jobs.find(item=>item.id==="+J(job)+")";
            await p.Wait("['running','cancelled','failed'].includes("+j+".state)",180);
            That((await p.Eval(j+".state")).S()=="running","Native reusable pack runtime failed: "+(await p.Eval(j+".message")).S());
            const string canvas="document.querySelector('#run-surface')";
            await p.Wait(j+".frame?.connected&&runOutput?.job==="+J(job)+"&&runOutput.surfaceCursor&&"+canvas+".width===160",60);
            string pixel=canvas+".getContext('2d').getImageData(40,40,1,1).data.join(',')";
            await p.Wait(pixel+"==='255,0,0,255'",20);await p.Wait(pixel+"==='0,0,255,255'",20);
            That((await p.Eval("(()=>{const d="+canvas+".getContext('2d').getImageData(80,0,80,80).data;return Array.from({length:d.length/4},(_,i)=>i*4).some(i=>d[i]===59&&d[i+1]===170&&d[i+2]===245||d[i]===241&&d[i+1]===194&&d[i+2]===50)})()"))!.GetValue<bool>(),"Native Rig skeleton absent");
            await p.Click(E("stop"));await p.Wait(j+".state==='cancelled'",120);
        }
        Same(consumerStore,importedBefore);Same(consumer,consumerOriginal);Same(producer,producerOriginal);Same(producerStore,producerBefore);Same(package,packageBefore);
        // A different existing identity kind is refused without importing
        // the otherwise valid second asset (not a partial group).
        string collision=consumerStore+"-collision";
        var(collisionApproval,_)=await tools.Inspect(consumer,collision);
        await using(var host=await StartHome(Config(consumer,collision,collisionApproval)))
        await using(var p=await Open(host))
        {
            await Resources(p,0);
            That(await Direct(p,new{id="pack",revision=0,command=Guid.NewGuid().ToString("N"),operation="folder",resource=redId,name="Existing folder"})==200,"Collision fixture could not create folder");
        }
        var collisionBefore=Snapshot(collision);
        await tools.Refuse("--import-reusable-native-registration-resources",collision,collisionApproval,package,digest,"1");
        Same(collision,collisionBefore);
        // A project-level sibling registration is not a dependency of
        // the render document's owning pack. Exact Rig identity alone is
        // insufficient if the owner cannot reach it.
        string bad=consumer+"-unreachable",badStore=bad+"-store";
        Copy(consumer,bad);
        string manifestPath=Path.Combine(bad,"reused","pictures","pack.cpack");
        HostTools.WriteFixtureText(manifestPath,File.ReadAllText(manifestPath).Replace($"dependency {motion} version \"1\";","",StringComparison.Ordinal));
        var(badApproval,_)=await tools.Inspect(bad,badStore);
        int port;using(var listener=new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback,0))
        {listener.Start();port=((System.Net.IPEndPoint)listener.LocalEndpoint).Port;}
        var refused=await tools.Command(tools.Dotnet,[tools.Dll,"--project-overlay-approved-test",bad,Path.Combine(bad,"project.cproj"),badStore,badApproval,port.ToString(),"--integrated"],timeout:30,useTemp:true);
        That(refused.Code!=0&&refused.Err.Contains("Exact unique native Rig and ordered KeyPose closure required",StringComparison.Ordinal)&&
            !File.Exists(Path.Combine(badStore,"resources.journal")),"Unreachable sibling rig refusal differed: "+refused.Err);
        pass("cross-pack native Rig and exact KeyPose resource closure, two stable resource IDs in one confirmed frame, collision/tamper/stale refusal, no-op reimport, missing runtime resource gate, dependency delete refusal/restart and actual native raster/pose RunSurface pixels");
    }
}
